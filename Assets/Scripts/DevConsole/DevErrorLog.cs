using System;
using System.Collections.Generic;
using UnityEngine;

public class DevLogEntry
{
    public string Message;
    public string Stack;
    public bool IsWarning;
    public int Count;
    public DateTime Time;
}

public class DevErrorLog : IDisposable
{
    private const int Limit = 200;

    private readonly Queue<(string message, string stack, bool warning)> _incoming = new();
    private readonly Dictionary<(string, string), DevLogEntry> _known = new();

    public List<DevLogEntry> Entries { get; } = new();
    public int Errors { get; private set; }

    public event Action<DevLogEntry> Added;
    public event Action<DevLogEntry> Repeated;
    public event Action<DevLogEntry> Removed;

    public DevErrorLog() => Application.logMessageReceivedThreaded += OnLog;

    public void Dispose() => Application.logMessageReceivedThreaded -= OnLog;

    public void Clear()
    {
        while (Entries.Count > 0)
            Remove(Entries[0]);
        Errors = 0;
    }

    public void Pump()
    {
        while (true)
        {
            (string message, string stack, bool warning) log;
            lock (_incoming)
            {
                if (_incoming.Count == 0) return;
                log = _incoming.Dequeue();
            }
            Write(log.message, log.stack, log.warning);
        }
    }

    private void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Log) return;
        lock (_incoming)
            if (_incoming.Count < Limit)
                _incoming.Enqueue((message, stack, type == LogType.Warning));
    }

    private void Write(string message, string stack, bool warning)
    {
        if (!warning) Errors++;
        if (_known.TryGetValue((message, stack), out var entry))
        {
            entry.Count++;
            entry.Time = DateTime.Now;
            Repeated?.Invoke(entry);
            return;
        }

        entry = new DevLogEntry { Message = message, Stack = stack, IsWarning = warning, Count = 1, Time = DateTime.Now };
        _known[(message, stack)] = entry;
        Entries.Add(entry);
        Added?.Invoke(entry);
        if (Entries.Count > Limit)
            Remove(Entries[0]);
    }

    private void Remove(DevLogEntry entry)
    {
        Entries.Remove(entry);
        _known.Remove((entry.Message, entry.Stack));
        Removed?.Invoke(entry);
    }
}
