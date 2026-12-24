using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[Serializable]
public class DevBinds
{
    private const string Pref = "DevConsole.Binds";

    [Serializable]
    public class Bind
    {
        public Key key;
        public string line;
    }

    public List<Bind> binds = new();

    public static DevBinds Load()
    {
        var loaded = new DevBinds();
        JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(Pref, "{}"), loaded);
        return loaded;
    }

    public void Set(Key key, string line)
    {
        binds.RemoveAll(b => b.key == key);
        binds.Add(new Bind { key = key, line = line });
        Save();
    }

    public bool Remove(Key key)
    {
        bool removed = binds.RemoveAll(b => b.key == key) > 0;
        if (removed) Save();
        return removed;
    }

    public string Pressed()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return null;
        foreach (var bind in binds)
            if (bind.key != Key.None && keyboard[bind.key].wasPressedThisFrame)
                return bind.line;
        return null;
    }

    private void Save()
    {
        PlayerPrefs.SetString(Pref, JsonUtility.ToJson(this));
        PlayerPrefs.Save();
    }
}
