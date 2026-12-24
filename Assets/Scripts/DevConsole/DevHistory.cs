using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class DevHistory
{
    private const string Pref = "DevConsole.History";
    private const int Limit = 100;

    private readonly List<string> _lines;
    private int _index;

    public bool IsBrowsing => _index < _lines.Count;

    public DevHistory()
    {
        _lines = PlayerPrefs.GetString(Pref, "").Split('\n').Where(l => l.Length > 0).ToList();
        _index = _lines.Count;
    }

    public void Add(string line)
    {
        _lines.Remove(line);
        _lines.Add(line);
        if (_lines.Count > Limit)
            _lines.RemoveAt(0);
        Leave();
        PlayerPrefs.SetString(Pref, string.Join("\n", _lines));
    }

    public void Leave() => _index = _lines.Count;

    public bool TryMove(int step, out string line)
    {
        line = "";
        int next = _index + step;
        if (next < 0 || next > _lines.Count) return false;
        _index = next;
        if (IsBrowsing) line = _lines[_index];
        return true;
    }
}
