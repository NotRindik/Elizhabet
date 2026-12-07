using System;
using System.Collections.Generic;

public class EscapeStack
{
    private readonly List<Entry> _entries = new();

    public int Count => _entries.Count;

    public IDisposable Push(Action onEscape) => Add(onEscape, false);

    public IDisposable PushRoot(Action onEscape) => Add(onEscape, true);

    public bool Handle()
    {
        if (_entries.Count == 0) return false;
        _entries[^1].Invoke();
        return true;
    }

    private IDisposable Add(Action onEscape, bool root)
    {
        var entry = new Entry(this, onEscape);
        if (root) _entries.Insert(0, entry);
        else _entries.Add(entry);
        return entry;
    }

    private void Release(Entry entry) => _entries.Remove(entry);

    private sealed class Entry : IDisposable
    {
        private EscapeStack _owner;
        private readonly Action _onEscape;

        public Entry(EscapeStack owner, Action onEscape)
        {
            _owner = owner;
            _onEscape = onEscape;
        }

        public void Invoke() => _onEscape?.Invoke();

        public void Dispose()
        {
            _owner?.Release(this);
            _owner = null;
        }
    }
}
