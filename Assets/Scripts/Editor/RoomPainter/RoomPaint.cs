using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;
using UnityEngine.Tilemaps;

public enum RoomTab
{
    Props,
    Plants,
    Lights,
    Effects,
    Walls,
    Cables,
    Edges,
    Layers
}

public enum RoomMode
{
    Hand,
    Brush,
    Eraser
}

public class RoomRecent
{
    public PropSet set;
    public PropEntry entry;
}

public class RoomPick
{
    public PropSet set;
    public PropEntry entry;
    public DecalSet decals;
    public Sprite sprite;

    public string Name => entry != null ? RoomArt.Name(entry) : sprite ? sprite.name : "";

    public bool Fits(RoomTab tab)
    {
        return tab == RoomTab.Walls
            ? decals && sprite && Array.IndexOf(decals.sprites, sprite) >= 0
            : set && (RoomTab)(int)set.tab == tab && set.entries.Contains(entry);
    }

    public bool Same(RoomPick other) => set == other.set && entry == other.entry && decals == other.decals && sprite == other.sprite;
}

public static class RoomPaint
{
    private const string Prefs = "RoomPainter.";
    public const float MaxRadius = 6f;
    private const int MaxRecent = 8;

    private static readonly List<RoomPick> _mix = new();
    private static RoomPick _anchor;
    private static PropSet[] _propSets;
    private static DecalSet[] _decalSets;
    private static CableSet[] _cableSets;
    private static HashSet<string> _paths;

    public static event Action Changed;
    public static event Action SetsChanged;

    public static PropSet Set { get; private set; }
    public static PropEntry Entry { get; private set; }
    public static bool Beam { get; private set; }
    public static DecalSet Decals { get; private set; }
    public static Sprite DecalSprite { get; private set; }
    public static Tilemap WallTarget { get; private set; }
    public static CableSet Cables { get; private set; }
    public static int CableKind { get; private set; }
    public static EdgeDresser Dresser { get; set; }
    public static bool FlipX { get; set; }
    public static bool FlipY { get; set; }
    public static List<RoomRecent> Recent { get; } = new();

    public static RoomTab Tab
    {
        get => (RoomTab)SessionState.GetInt(Prefs + "Tab", 0);
        set
        {
            if (Tab == value) return;
            SessionState.SetInt(Prefs + "Tab", (int)value);
            SyncMix();
            if (Mode == RoomMode.Brush && !HasBrush) Mode = RoomMode.Hand;
            Notify();
        }
    }

    public static RoomMode Mode
    {
        get => (RoomMode)SessionState.GetInt(Prefs + "Mode", 0);
        set
        {
            SessionState.SetInt(Prefs + "Mode", (int)value);
            Notify();
        }
    }

    public static float Radius
    {
        get => EditorPrefs.GetFloat(Prefs + "Radius", 1f);
        set
        {
            EditorPrefs.SetFloat(Prefs + "Radius", Mathf.Clamp(value, 0.25f, MaxRadius));
            Notify();
        }
    }

    public static int Density
    {
        get => EditorPrefs.GetInt(Prefs + "Density", 2);
        set => EditorPrefs.SetInt(Prefs + "Density", Mathf.Clamp(value, 1, 10));
    }

    public static bool Magnet
    {
        get => EditorPrefs.GetBool(Prefs + "Magnet", true);
        set
        {
            EditorPrefs.SetBool(Prefs + "Magnet", value);
            Notify();
        }
    }

    public static bool ShowFrame
    {
        get => EditorPrefs.GetBool(Prefs + "Frame", false);
        set
        {
            EditorPrefs.SetBool(Prefs + "Frame", value);
            Notify();
        }
    }

    public static float EdgePower
    {
        get => EditorPrefs.GetFloat(Prefs + "EdgePower", 1f);
        set => EditorPrefs.SetFloat(Prefs + "EdgePower", Mathf.Clamp01(value));
    }

    public static float Slack
    {
        get => EditorPrefs.GetFloat(Prefs + "Slack", 1.15f);
        set => EditorPrefs.SetFloat(Prefs + "Slack", Mathf.Clamp(value, 1f, 3f));
    }

    public static bool FreeEnd
    {
        get => EditorPrefs.GetBool(Prefs + "FreeEnd", false);
        set => EditorPrefs.SetBool(Prefs + "FreeEnd", value);
    }

    public static bool IsObjects => Tab <= RoomTab.Effects;
    public static PropTab PropTab => (PropTab)(int)Tab;
    public static bool Active => ToolManager.activeToolType == typeof(RoomPaintTool);
    public static bool Scatter => IsObjects ? Set && Entry == null && !Beam : Tab == RoomTab.Walls && !DecalSprite;

    public static bool HasBrush => Tab switch
    {
        <= RoomTab.Walls when Mixing => Mix.Count > 0,
        RoomTab.Walls => Decals,
        RoomTab.Cables => Cables,
        RoomTab.Edges => true,
        RoomTab.Layers => false,
        RoomTab.Lights when Beam => true,
        _ => Set && Set.tab == PropTab
    };

    public static PropSet[] PropSets => _propSets ??= Load<PropSet>().OrderBy(set => set.Label).ToArray();
    public static DecalSet[] DecalSets => _decalSets ??= Load<DecalSet>().OrderBy(set => set.Label).ToArray();
    public static CableSet[] CableSets => _cableSets ??= Load<CableSet>().ToArray();

    public static bool Uses(string path)
    {
        if (Paths.Contains(path)) return true;
        if (!path.EndsWith(".asset")) return false;
        var type = AssetDatabase.GetMainAssetTypeAtPath(path);
        return type == typeof(PropSet) || type == typeof(DecalSet) || type == typeof(CableSet) || type == typeof(EdgeSet);
    }

    private static HashSet<string> Paths => _paths ??= (_propSets ?? Array.Empty<PropSet>()).Where(set => set)
        .SelectMany(set => set.entries.Select(entry => entry.prefab ? (UnityEngine.Object)entry.prefab : entry.sprite).Append(set))
        .Concat((_decalSets ?? Array.Empty<DecalSet>()).Where(set => set).SelectMany(set => set.sprites.Append<UnityEngine.Object>(set)))
        .Concat((_cableSets ?? Array.Empty<CableSet>()).Where(set => set).SelectMany(set => set.kinds.Select(kind => (UnityEngine.Object)kind.prefab).Append(set)))
        .Where(asset => asset)
        .Select(AssetDatabase.GetAssetPath)
        .ToHashSet();

    public static void ReloadSets()
    {
        Forget();
        RoomStamp.Forget();
        RoomArt.Forget();
        SetsChanged?.Invoke();
        Notify();
    }

    public static void Forget()
    {
        _propSets = null;
        _decalSets = null;
        _cableSets = null;
        _paths = null;
    }

    public static void Notify()
    {
        Changed?.Invoke();
        SceneView.RepaintAll();
    }

    public static void Activate(RoomMode mode)
    {
        if (!Application.isPlaying && !Active) ToolManager.SetActiveTool<RoomPaintTool>();
        Mode = mode;
    }

    public static bool CanMix => Tab <= RoomTab.Walls;
    public static bool Mixing { get; private set; }
    public static List<RoomPick> Mix => Mixing && CanMix ? _mix.FindAll(pick => pick.Fits(Tab)) : new List<RoomPick>();

    public static void SetMixing(bool value)
    {
        if (Mixing == value) return;
        if (value)
        {
            Remember();
            UseMix();
            return;
        }
        Mixing = false;
        Set = null;
        Decals = null;
        Mode = RoomMode.Hand;
    }

    public static bool Mixed(RoomPick pick) => Mixing && _mix.Exists(pick.Same);

    public static void Toggle(RoomPick pick)
    {
        Remember();
        if (_mix.RemoveAll(pick.Same) == 0) _mix.Add(pick);
        _anchor = pick;
        UseMix();
    }

    public static void Extend(List<RoomPick> group, RoomPick pick)
    {
        Remember();
        int to = group.FindIndex(pick.Same);
        int from = _anchor == null ? -1 : group.FindIndex(_anchor.Same);
        if (from < 0) from = to;
        for (int i = Mathf.Min(from, to); i <= Mathf.Max(from, to); i++)
            if (!_mix.Exists(group[i].Same))
                _mix.Add(group[i]);
        _anchor = pick;
        UseMix();
    }

    public static void ClearMix()
    {
        _mix.RemoveAll(pick => pick.Fits(Tab));
        _anchor = null;
        UseMix();
    }

    public static RoomPick RandomPick()
    {
        var mix = Mix;
        float left = UnityEngine.Random.value * mix.Sum(Weight);
        foreach (var pick in mix)
        {
            left -= Weight(pick);
            if (left < 0f) return pick;
        }
        return mix.Count > 0 ? mix[^1] : null;
    }

    private static float Weight(RoomPick pick) => pick.entry != null && pick.entry.weight > 0f ? pick.entry.weight : 1f;

    private static void Remember()
    {
        if (Mixing) return;
        Mixing = true;
        if (Mode != RoomMode.Brush || Beam) return;
        var current = Tab == RoomTab.Walls ? new RoomPick { decals = Decals, sprite = DecalSprite } : new RoomPick { set = Set, entry = Entry };
        if (!current.Fits(Tab)) return;
        _mix.RemoveAll(pick => pick.Fits(Tab));
        _mix.Add(current);
        _anchor = current;
    }

    private static void UseMix()
    {
        SyncMix();
        Activate(Mix.Count > 0 ? RoomMode.Brush : RoomMode.Hand);
    }

    private static void SyncMix()
    {
        if (!Mixing || !CanMix) return;
        var last = Mix.LastOrDefault();
        Beam = false;
        Entry = null;
        DecalSprite = null;
        if (Tab == RoomTab.Walls) Decals = last?.decals;
        else Set = last?.set;
    }

    private static void LeaveMix(RoomPick anchor)
    {
        Mixing = false;
        _anchor = anchor;
    }

    public static void Pick(PropSet set, PropEntry entry)
    {
        LeaveMix(new RoomPick { set = set, entry = entry });
        Beam = false;
        Set = set;
        Entry = entry;
        SessionState.SetInt(Prefs + "Tab", (int)set.tab);
        if (entry != null) Remember(set, entry);
        Activate(RoomMode.Brush);
    }

    public static void PickBeam()
    {
        LeaveMix(null);
        Beam = true;
        Set = null;
        Entry = null;
        Activate(RoomMode.Brush);
    }

    public static void Pick(DecalSet set, Sprite sprite)
    {
        LeaveMix(new RoomPick { decals = set, sprite = sprite });
        Decals = set;
        DecalSprite = sprite;
        SessionState.SetInt(Prefs + "Tab", (int)RoomTab.Walls);
        Activate(RoomMode.Brush);
    }

    public static void Pick(CableSet set, int kind)
    {
        Cables = set;
        CableKind = kind;
        Activate(RoomMode.Brush);
    }

    public static void Target(Tilemap wall)
    {
        WallTarget = wall;
        Notify();
    }

    private static void Remember(PropSet set, PropEntry entry)
    {
        Recent.RemoveAll(item => item.entry == entry || !item.set);
        Recent.Insert(0, new RoomRecent { set = set, entry = entry });
        if (Recent.Count > MaxRecent) Recent.RemoveAt(MaxRecent);
    }

    private static IEnumerable<T> Load<T>() where T : ScriptableObject
    {
        _paths = null;
        return AssetDatabase.FindAssets("t:" + typeof(T).Name)
            .Select(guid => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(asset => asset);
    }
}
