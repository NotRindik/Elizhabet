using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Systems;
using UnityEngine;


public interface KVPSaves
{
    public bool Exist(string key);
}

public readonly struct SaveFile
{
    public readonly string Name;
    public readonly byte[] Data;

    public SaveFile(string name, byte[] data)
    {
        Name = name;
        Data = data;
    }
}

public class SaveCorruptedException : Exception
{
    public string FilePath { get; }

    public SaveCorruptedException(string filePath, Exception inner)
        : base($"Save file corrupted: {filePath}", inner)
    {
        FilePath = filePath;
    }
}

public readonly struct SaveLoadError
{
    public readonly ISaveModule Module;
    public readonly string FilePath;
    public readonly Exception Exception;

    public SaveLoadError(ISaveModule module, string filePath, Exception exception)
    {
        Module = module;
        FilePath = filePath;
        Exception = exception;
    }
}

public interface ISaveModule
{
    string Key { get; }
    System.Type DataType { get; }

    public SaveFile Capture();
    public void Load(string slotPath);
    public void Reset(string slotPath);
    public void ClearData();
}

public abstract class JsonSaveModule : ISaveModule
{
    public abstract string Key { get; }

    public Type DataType => GetType();

    private static JsonSerializerSettings BuildSettings() => new()
    {
        ContractResolver = new ComponentSaveContractResolver(),
        TypeNameHandling = TypeNameHandling.Auto,
        ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
    };

    public abstract SaveFile Capture();
    public abstract void Load(string path);
    public abstract void ClearData();

    public T DeserializeOrDefault<T>(string path) where T : new()
    {
        string file = $"{path}{Key}.json";

        if (!File.Exists(file))
            return new T();

        try
        {
            var json = File.ReadAllText(file);
            var result = JsonConvert.DeserializeObject<T>(json, BuildSettings());
            return result == null ? new T() : result;
        }
        catch (Exception e)
        {
            throw new SaveCorruptedException(file, e);
        }
    }

    public SaveFile ToFile<T>(T data)
    {
        var json = JsonConvert.SerializeObject(data, Formatting.Indented, BuildSettings());
        return new SaveFile($"{Key}.json", Encoding.UTF8.GetBytes(json));
    }

    public void Reset(string slotPath)
    {
        string finalFile = $"{slotPath}{Key}.json";
        if (File.Exists(finalFile))
            File.Delete(finalFile);
    }
}

public abstract class XMLSaveModule : ISaveModule
{
    public abstract string Key { get; }

    public Type DataType => GetType();

    public abstract SaveFile Capture();
    public abstract void Load(string path);
    public abstract void ClearData();

    public T DeserializeOrDefault<T>(string path) where T : new()
    {
        string file = $"{path}{Key}.xml";
        if (!File.Exists(file))
            return new();

        try
        {
            var serializer = new XmlSerializer(typeof(T));
            using var fs = File.OpenRead(file);
            var result = serializer.Deserialize(fs);
            return result == null ? new T() : (T)result;
        }
        catch (Exception e)
        {
            throw new SaveCorruptedException(file, e);
        }
    }

    public SaveFile ToFile<T>(T data)
    {
        var serializer = new XmlSerializer(typeof(T));
        using var ms = new MemoryStream();
        serializer.Serialize(ms, data);
        return new SaveFile($"{Key}.xml", ms.ToArray());
    }

    public void Reset(string slotPath)
    {
        string finalFile = $"{slotPath}{Key}.xml";
        if (File.Exists(finalFile))
            File.Delete(finalFile);
    }
}

[Serializable]
public class ItemInstanceSave
{
    public Dictionary<Type, ISaveSerialize> SerializedComponent = new();
}

[Serializable]
public class ItemStackSave
{
    public string itemName;
    public List<ItemInstanceSave> instances = new();
}

[Serializable]
public class InventorySave
{
    public List<ItemStackSave> hotBar = new();
    public List<ItemStackSave> storage = new();
    public List<ItemStackSave> armor = new();
    public List<ItemStackSave> accessories = new();
    public List<ItemStackSave> manaBurning = new();
    public List<ItemStackSave> manaReserve = new();
}

[Serializable]
public class PlayerSaveData
{
    public InventorySave inventory = new();
    public HashSet<AbilityType> openedAbility = new();
    public bool hasAbilities;
    public bool hasMana;
    public float mana;
    public string lastSaveCapsuleId;
    public string lastSaveScene;
    public bool hasPosition;
    public float positionX;
    public float positionY;
    public Dictionary<string, string> pickedUpItems = new();
    public bool inventoryOpenedOnce;
}

public class PlayerSave : JsonSaveModule
{
    public override string Key => "Player";

    public PlayerSaveData Data { get; private set; } = new();

    public override void Load(string path) => Data = DeserializeOrDefault<PlayerSaveData>(path);
    public override SaveFile Capture() => ToFile(Data);
    public override void ClearData() => Data = new();
}

public struct SaveManifestData
{
    public int saveFormatVersion;
    public string gameVersion;
    public DateTime dateTime;
    public float currPlaySec;
    public string sceneName;
    public string saveName;

    public string screenshotName;
}

public class SaveManifest : XMLSaveModule
{
    public override string Key => "SaveManifest";

    public SaveManifestData Data { get; private set; }

    public void SetData(SaveManifestData data) => Data = data;

    public override SaveFile Capture() => ToFile(Data);

    public override void Load(string path)
    {
        Data = DeserializeOrDefault<SaveManifestData>(path);
    }

    public override void ClearData() => Data = default;

    public SaveManifestData GetData(string path)
    {
        return DeserializeOrDefault<SaveManifestData>(path);
    }

    public bool TryGetData(string path, out SaveManifestData data)
    {
        try
        {
            data = DeserializeOrDefault<SaveManifestData>(path);
            return true;
        }
        catch (SaveCorruptedException e)
        {
            Debug.LogError(e.ToString());
            data = default;
            return false;
        }
    }
}

public class GlobalSaves : JsonSaveModule, KVPSaves
{
    public Dictionary<string, string> globalStates = new Dictionary<string, string>();
    public Action<string, string> onGlobalStateChange;

    public override string Key => "GlobalState";

    public SaveManager SetData(string key, string value)
    {
        globalStates[key] = value;
        onGlobalStateChange?.Invoke(key, value);

        return SaveManager.Instance;
    }

    public SaveManager DeleteData(string key)
    {
        globalStates.Remove(key);

        return SaveManager.Instance;
    }

    public bool Exist(string key)
    {
        return globalStates.ContainsKey(key);
    }

    public string GetData(string key)
    {
        return globalStates[key];
    }

    public bool TryGetData(string key, out string data)
    {
        return globalStates.TryGetValue(key, out data);
    }

    public override void Load(string path)
    {
        globalStates = DeserializeOrDefault<Dictionary<string, string>>(path);
    }

    public override SaveFile Capture() => ToFile(globalStates);

    public override void ClearData() => globalStates = new Dictionary<string, string>();
}

public class WorldStateData
{
    public HashSet<string> flags = new();
    public Dictionary<string, int> counters = new();
    public Dictionary<string, bool> states = new();
    public Dictionary<string, string> stringState = new();
    public Dictionary<string, float> timers = new();
}

public class WorldScope : JsonSaveModule, KVPSaves
{
    public WorldStateData Data { get; private set; } = new();

    public override string Key => "WORLD SAVES";

    public bool HasFlag(string key) => Data.flags.Contains(key);
    public void SetFlag(string key) => Data.flags.Add(key);
    public void ClearFlag(string key) => Data.flags.Remove(key);

    public bool HasFlag(Component owner, string localKey)
    {
        var key = WorldKeyBuilder.Build(owner, localKey);
        if (Data.flags.Contains(key))
            return true;
        var legacy = WorldKeyBuilder.BuildLegacy(owner, localKey);
        if (legacy == key || !Data.flags.Contains(legacy))
            return false;
        Data.flags.Add(key);
        return true;
    }

    public void SetFlag(Component owner, string localKey) => Data.flags.Add(WorldKeyBuilder.Build(owner, localKey));

    public void ClearFlag(Component owner, string localKey)
    {
        Data.flags.Remove(WorldKeyBuilder.Build(owner, localKey));
        Data.flags.Remove(WorldKeyBuilder.BuildLegacy(owner, localKey));
    }

    public int GetCounter(string key) => Data.counters.TryGetValue(key, out var v) ? v : 0;
    public void SetCounter(string key, int value) => Data.counters[key] = value;

    public bool GetState(string key, bool fallback = false) => Data.states.TryGetValue(key, out var v) ? v : fallback;
    public void SetState(string key, bool value) => Data.states[key] = value;

    public string GetStringState(string key, string fallback = "") => Data.stringState.TryGetValue(key, out var v) ? v : fallback;
    public void SetStringState(string key, string value) => Data.stringState[key] = value;

    public void SetTimer(Component owner, string localKey, float endTime) => Data.timers[WorldKeyBuilder.Build(owner, localKey)] = endTime;

    public bool IsTimerRunning(Component owner, string localKey, float now)
    {
        var key = WorldKeyBuilder.Build(owner, localKey);
        if (!Data.timers.ContainsKey(key))
            key = WorldKeyBuilder.BuildLegacy(owner, localKey);
        if (!Data.timers.TryGetValue(key, out var endTime))
            return false;
        if (now < endTime)
            return true;
        Data.timers.Remove(key);
        return false;
    }

    public override SaveFile Capture() => ToFile(Data);

    public override void Load(string path)
    {
        Data = DeserializeOrDefault<WorldStateData>(path) ?? new WorldStateData();
    }

    public override void ClearData() => Data = new WorldStateData();

    public bool Exist(string key)
    {
        return Data.flags.Contains(key) || Data.states.ContainsKey(key) || Data.counters.ContainsKey(key) || Data.stringState.ContainsKey(key) || Data.timers.ContainsKey(key);
    }
}

public static class WorldKeyBuilder
{
    public const string IdPrefix = "#";

    public static string Build(Component c, string localKey)
    {
        return $"{c.gameObject.scene.name}/" +
               $"{ObjectPart(c)}/" +
               $"{localKey}";
    }

    public static string BuildLegacy(Component c, string localKey)
    {
        return $"{c.gameObject.scene.name}/" +
               $"{c.gameObject.name}/" +
               $"{localKey}";
    }

    private static string ObjectPart(Component c)
    {
        return c.TryGetComponent(out SaveId saveId) && saveId.HasId
            ? IdPrefix + saveId.Id
            : c.gameObject.name;
    }
}

public class SaveManager
{
    static SaveManager _instance;
    public static SaveManager Instance =>
        _instance ??= new SaveManager();

    private ISaveModule[] _modules;
    public ISaveModule[] Modules
    {
        get => _modules;
        set
        {
            modulesTemp.Clear();
            _modules = value;
            for (int i = 0; i < _modules.Length; i++)
            {
                modulesTemp.Add(_modules[i].DataType, _modules[i]);
            }
        }
    }

    private Dictionary<Type, ISaveModule> modulesTemp { get; set; } = new();

    public T GetModule<T>()
        => (T)modulesTemp[typeof(T)];

    public T GetModule<T>(T type)
        => (T)modulesTemp[type.GetType()];

    static readonly string BasePath =
        Application.persistentDataPath + "/saves/";

    public string SlotRoot => GetSlotRoot(CurrSlot);

    public string SlotPath => GetSlotPath(CurrSlot);

    public int CurrSlot;

    private readonly object _lock = new();
    private readonly SynchronizationContext _mainContext;
    private Task _tail = Task.CompletedTask;
    private int _pending;

    public bool IsWriting => Volatile.Read(ref _pending) > 0;

    public event Action<bool> Saved;

    private readonly List<SaveLoadError> _loadErrors = new();
    public IReadOnlyList<SaveLoadError> LoadErrors => _loadErrors;
    public bool IsCorrupted => _loadErrors.Count > 0;
    public event Action<IReadOnlyList<SaveLoadError>> LoadFailed;

    private SaveManager()
    {
        _mainContext = SynchronizationContext.Current;
        Directory.CreateDirectory(BasePath);
    }

    public string GetSlotRoot(int slot = 0) => $"{BasePath}slot_{slot}/";

    public string GetSlotPath(int slot = 0) => SaveHistory.ActivePath(GetSlotRoot(slot));

    public string GetSnapshotPath(int slot, string id) => SaveHistory.SnapshotPath(GetSlotRoot(slot), id);

    public IReadOnlyList<SaveSnapshotInfo> GetHistory(int slot) => SaveHistory.ReadIndex(GetSlotRoot(slot)).Snapshots;

    public IReadOnlyList<SaveSnapshotInfo> GetHistory() => GetHistory(CurrSlot);

    public string GetActiveSnapshot(int slot) => SaveHistory.ReadIndex(GetSlotRoot(slot)).Active;

    public string GetActiveSnapshot() => GetActiveSnapshot(CurrSlot);

    public bool LoadSnapshot(string id)
    {
        Flush();
        try
        {
            if (!SaveHistory.SetActive(SlotRoot, id))
                return false;
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to switch snapshot {id}: {e}");
            return false;
        }
        return Load();
    }

    public bool DeleteSnapshot(int slot, string id)
    {
        Flush();
        try
        {
            return SaveHistory.Delete(GetSlotRoot(slot), id);
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to delete snapshot {id}: {e}");
            return false;
        }
    }

    private SaveFile[] CaptureAll()
    {
        var files = new SaveFile[_modules.Length];
        for (int i = 0; i < _modules.Length; i++)
            files[i] = _modules[i].Capture();
        return files;
    }

    public void SaveAsync(Action<bool> onComplete = null)
    {
        var files = CaptureAll();
        int slot = CurrSlot;

        Interlocked.Increment(ref _pending);

        lock (_lock)
        {
            _tail = _tail.ContinueWith(_ =>
            {
                bool ok = WriteSlot(slot, files);
                Interlocked.Decrement(ref _pending);
                Notify(result =>
                {
                    onComplete?.Invoke(result);
                    Saved?.Invoke(result);
                }, ok);
            }, TaskScheduler.Default);
        }
    }

    public bool Save()
    {
        var files = CaptureAll();
        Flush();
        var ok = WriteSlot(CurrSlot, files);
        Saved?.Invoke(ok);
        return ok;
    }

    public void SaveModule<T>() where T : ISaveModule
    {
        var file = GetModule<T>().Capture();
        Flush();
        var ok = WriteSlot(CurrSlot, new[] { file });
        Saved?.Invoke(ok);
    }

    public void Flush()
    {
        Task tail;
        lock (_lock)
        {
            tail = _tail;
        }
        tail.Wait();
    }

    private void Notify(Action<bool> callback, bool ok)
    {
        if (_mainContext != null)
            _mainContext.Post(_ => callback(ok), null);
        else
            callback(ok);
    }

    private static bool WriteSlot(int slot, SaveFile[] files)
    {
        Debug.Log("SAVE PERFORMED");
        return SaveHistory.Write($"{BasePath}slot_{slot}/", files);
    }

    public void Recover(int slot)
    {
        string slotDir = $"{BasePath}slot_{slot}";
        string staging = $"{slotDir}_staging";
        string backup = $"{slotDir}_old";

        try
        {
            if (!Directory.Exists(slotDir) && Directory.Exists(backup))
                Directory.Move(backup, slotDir);
            if (Directory.Exists(staging))
                Directory.Delete(staging, true);
            if (Directory.Exists(backup) && Directory.Exists(slotDir))
                Directory.Delete(backup, true);
            SaveHistory.Recover(GetSlotRoot(slot));
        }
        catch (Exception e)
        {
            Debug.LogError($"Save recover failed: {e}");
        }
    }

    public void Reset(int slot)
    {
        Flush();

        var root = GetSlotRoot(slot);
        try
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
        catch (Exception e)
        {
            Debug.LogError($"Failed to reset slot {slot}: {e}");
        }

        if (slot == CurrSlot)
        {
            foreach (var m in _modules)
                m.ClearData();
            ClearLoadErrors();
        }
    }

    public void Reset()
    {
        Reset(CurrSlot);
    }

    public bool Load()
    {
        Flush();
        Recover(CurrSlot);

        var slotPath = SlotPath;
        _loadErrors.Clear();

        foreach (var m in _modules)
        {
            try
            {
                m.Load(slotPath);
            }
            catch (SaveCorruptedException e)
            {
                AddLoadError(m, e.FilePath, e.InnerException ?? e);
            }
            catch (Exception e)
            {
                AddLoadError(m, null, e);
            }
        }

        if (_loadErrors.Count == 0)
        {
            SaveGate.Unblock(this);
            Debug.Log($"Save Loaded from slot {CurrSlot}");
            return true;
        }

        SaveGate.Block(this);
        LoadFailed?.Invoke(_loadErrors);
        return false;
    }

    public bool DiscardCorrupted()
    {
        if (!IsCorrupted)
            return true;

        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        foreach (var error in _loadErrors)
        {
            if (string.IsNullOrEmpty(error.FilePath) || !File.Exists(error.FilePath))
                continue;

            try
            {
                File.Move(error.FilePath, $"{error.FilePath}.{stamp}.corrupt");
            }
            catch (Exception e)
            {
                Debug.LogError($"Failed to move corrupted save {error.FilePath}: {e}");
                return false;
            }
        }

        return Load();
    }

    private void AddLoadError(ISaveModule module, string filePath, Exception e)
    {
        _loadErrors.Add(new SaveLoadError(module, filePath, e));
        Debug.LogError($"Save module {module.Key} failed to load from slot {CurrSlot}: {e}");
    }

    private void ClearLoadErrors()
    {
        _loadErrors.Clear();
        SaveGate.Unblock(this);
    }
}

public static class SaveGate
{
    private static readonly HashSet<object> blockers = new();

    public static bool CanSave => blockers.Count == 0;
    public static event Action Unblocked;

    public static void Block(object source) => blockers.Add(source);

    public static void Unblock(object source)
    {
        if (blockers.Remove(source) && blockers.Count == 0)
            Unblocked?.Invoke();
    }

    public static void Clear()
    {
        blockers.Clear();
    }
}

public enum SaveReason { Auto, Manual, Request }

public class SaveService
{
    static SaveService _instance;
    public static SaveService Instance => _instance ??= new SaveService();

    private bool autoPending;

    public event Action BeforeSave;
    public event Action<SaveReason, bool> Saved;

    private SaveService()
    {
        SaveGate.Unblocked += OnUnblocked;
    }

    public Func<bool> ExtraCanSave;

    public bool CanSave => CanSaveFor(SaveReason.Auto);

    public bool HasPending => autoPending;

    public bool CanSaveFor(SaveReason reason)
    {
        if (!SaveGate.CanSave || GameModeManager.Instance.CurrMode is not StoryMode)
            return false;

        return reason == SaveReason.Manual || ExtraCanSave == null || ExtraCanSave();
    }

    public void RequestSave() => TrySave(SaveReason.Request);

    public bool TrySave(SaveReason reason)
    {
        if (!CanSaveFor(reason))
        {
            if (reason != SaveReason.Manual)
                autoPending = true;
            return false;
        }

        autoPending = false;
        BeforeSave?.Invoke();
        SaveManager.Instance.SaveAsync(ok => Saved?.Invoke(reason, ok));
        return true;
    }

    public bool SaveNowBlocking()
    {
        if (!CanSaveFor(SaveReason.Manual))
            return false;

        autoPending = false;
        BeforeSave?.Invoke();
        return SaveManager.Instance.Save();
    }

    private void OnUnblocked()
    {
        if (autoPending)
            TrySave(SaveReason.Auto);
    }
}

[AttributeUsage(AttributeTargets.Field)]
public class SaveFieldAttribute : Attribute { }

public class ComponentSaveContractResolver : DefaultContractResolver
{
    protected override List<MemberInfo> GetSerializableMembers(Type objectType)
    {
        if (!typeof(ISaveSerialize).IsAssignableFrom(objectType))
            return base.GetSerializableMembers(objectType);

        return objectType
            .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Cast<MemberInfo>()
            .ToList();
    }

    protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization serialization)
    {
        var prop = base.CreateProperty(member, serialization);

        if (member is FieldInfo field && typeof(ISaveSerialize).IsAssignableFrom(field.DeclaringType))
        {
            bool hasSaveField = field.GetCustomAttribute<SaveFieldAttribute>() != null;
            prop.Ignored = !hasSaveField;

            if (hasSaveField)
            {
                prop.Readable = true;
                prop.Writable = true;
                prop.ValueProvider = new ReflectionValueProvider(field);
            }
        }

        return prop;
    }
}