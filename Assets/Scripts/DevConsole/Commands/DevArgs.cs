using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Controllers;
using Systems;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

public class CommandsAttribute : DevArgAttribute
{
    public override IEnumerable<string> Values(DevArgContext context) => context.Registry.Commands.Select(c => c.Name);
}

public class ItemsAttribute : DevArgAttribute
{
    public override IEnumerable<string> Values(DevArgContext context)
    {
        var resources = GameResourcesManager.Instance;
        return resources ? resources.ItemsDataBase.Items.Where(i => i).Select(i => i.name) : Array.Empty<string>();
    }
}

public class LevelsAttribute : DevArgAttribute
{
    public override IEnumerable<string> Values(DevArgContext context) =>
        LocationCatalog.Load().levels.Where(l => l).Select(l => l.sceneAsset);
}

public class ExitsAttribute : DevArgAttribute
{
    public override IEnumerable<string> Values(DevArgContext context)
    {
        var level = context.Previous.Count > 0 ? LocationCatalog.Load().Find(context.Previous[^1]) : null;
        return level ? level.exits.Where(e => e && !string.IsNullOrEmpty(e.exit)).Select(e => e.exit) : Array.Empty<string>();
    }
}

public class ResourceArgAttribute : DevArgAttribute
{
    private readonly string _path;
    private readonly Type _type;
    private List<string> _names;

    protected ResourceArgAttribute(string path, Type type)
    {
        _path = path;
        _type = type;
    }

    public override IEnumerable<string> Values(DevArgContext context) =>
        _names ??= Resources.LoadAll(_path, _type).Where(Fits).Select(a => a.name).Distinct().OrderBy(n => n).ToList();

    protected virtual bool Fits(Object asset) => true;
}

public class EnemiesAttribute : ResourceArgAttribute
{
    public const string Path = "Prefabs/Entities/Enemies";

    public EnemiesAttribute() : base(Path, typeof(GameObject))
    {
    }

    protected override bool Fits(Object asset) => ((GameObject)asset).GetComponent<AbstractEntity>();
}

public class MusicEventsAttribute : ResourceArgAttribute
{
    public const string Path = "Audio/SFX/_EventInst/Music";

    public MusicEventsAttribute() : base(Path, typeof(EventSound))
    {
    }
}

public class DialoguesAttribute : ResourceArgAttribute
{
    public const string Path = "Dialogues";

    public DialoguesAttribute() : base(Path, typeof(TextAsset))
    {
    }
}

public class SaveFlagsAttribute : DevArgAttribute
{
    public override bool Strict => false;

    public override IEnumerable<string> Values(DevArgContext context) =>
        SaveManager.Instance.GetModule<GlobalSaves>().globalStates.Keys.OrderBy(k => k);
}

public class PlacesAttribute : DevArgAttribute
{
    public override bool Strict => false;

    public override IEnumerable<string> Values(DevArgContext context) => new[] { "mouse", "player", "camera" }.Concat(Entrances().Keys);

    public static Vector2 Find(string place)
    {
        switch (place)
        {
            case "player": return Dev.Player.transform.position;
            case "camera": return Camera.main.transform.position;
            case "mouse": return Mouse();
        }

        if (Entrances().TryGetValue(place, out var entrance))
            return entrance;

        var parts = place.Split(',');
        if (parts.Length == 2 && Number(parts[0], out float x) && Number(parts[1], out float y))
            return new Vector2(x, y);
        throw new DevCommandException($"No place '{place}'. mouse, player, camera, an entrance or x,y");
    }

    private static Dictionary<string, Vector2> Entrances()
    {
        var found = new Dictionary<string, Vector2>();
        foreach (var passage in Object.FindObjectsByType<SceneTrans>(FindObjectsSortMode.None))
            if (passage.SpawnPos && !string.IsNullOrEmpty(passage.EntryName))
                found[passage.EntryName] = passage.SpawnPos.position;
        return found;
    }

    private static Vector2 Mouse()
    {
        var camera = Camera.main;
        Vector3 point = Pointer.current != null ? Pointer.current.position.ReadValue() : new Vector2(Screen.width, Screen.height) * 0.5f;
        point.z = Mathf.Abs(camera.transform.position.z);
        return camera.ScreenToWorldPoint(point);
    }

    private static bool Number(string text, out float value) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}

public static class Dev
{
    public static PlayerController Player
    {
        get
        {
            var player = ContextManager.Instance ? ContextManager.Instance.player : null;
            return player ? player : throw new DevCommandException("There is no player here, start a game first");
        }
    }

    public static bool Switch<T>(GameObject target, bool? on) where T : Behaviour
    {
        if (!target.TryGetComponent(out T current))
        {
            if (on == false) return false;
            target.AddComponent<T>();
            return true;
        }

        bool enable = on ?? !current.enabled;
        current.enabled = enable;
        return enable;
    }

    public static string OnOff(bool on) => on ? "on" : "off";
}
