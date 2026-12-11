using System.Collections.Generic;
using UnityEngine;

public enum DialogueBubblePriority
{
    Ambient = 0,
    Conversation = 10,
    Focus = 20,
    Choice = 30
}

public class DialogueBubbleStack
{
    private class Entry
    {
        public DialogueBubble Bubble;
        public DialogueBubblePriority Priority;
        public int Order;
        public float Offset;
        public float Velocity;
        public Rect Base;
    }

    private readonly List<Entry> _entries = new();
    private readonly List<Rect> _placed = new();
    private readonly float _gap;
    private readonly float _smoothTime;

    public DialogueBubbleStack(float gap, float smoothTime)
    {
        _gap = gap;
        _smoothTime = smoothTime;
    }

    public void Add(DialogueBubble bubble, DialogueBubblePriority priority, int order = 0)
    {
        var entry = Find(bubble);
        if (entry == null)
        {
            entry = new Entry { Bubble = bubble };
            _entries.Add(entry);
        }

        entry.Priority = priority;
        entry.Order = order;
        entry.Offset = 0f;
        entry.Velocity = 0f;
        bubble.SetStackOffset(0f);
    }

    public void SetPriority(DialogueBubble bubble, DialogueBubblePriority priority)
    {
        var entry = Find(bubble);
        if (entry != null) entry.Priority = priority;
    }

    public void Remove(DialogueBubble bubble)
    {
        _entries.RemoveAll(e => e.Bubble == bubble);
    }

    public void Update(float deltaTime)
    {
        _entries.RemoveAll(e => !e.Bubble || !e.Bubble.isActiveAndEnabled);
        if (_entries.Count == 0) return;

        foreach (var entry in _entries)
            entry.Base = entry.Bubble.CanvasRect;

        _entries.Sort(Compare);

        _placed.Clear();
        foreach (var entry in _entries)
        {
            float target = FindFreeOffset(entry.Base);
            _placed.Add(Shift(entry.Base, target));

            entry.Offset = Mathf.SmoothDamp(entry.Offset, target, ref entry.Velocity, _smoothTime, Mathf.Infinity, deltaTime);
            entry.Bubble.SetStackOffset(entry.Offset);
        }
    }

    private static int Compare(Entry a, Entry b)
    {
        if (a.Priority != b.Priority) return b.Priority.CompareTo(a.Priority);
        int y = a.Base.yMin.CompareTo(b.Base.yMin);
        return y != 0 ? y : a.Order.CompareTo(b.Order);
    }

    private float FindFreeOffset(Rect rect)
    {
        float offset = 0f;
        bool moved = true;
        while (moved)
        {
            moved = false;
            var shifted = Shift(rect, offset);
            foreach (var placed in _placed)
            {
                if (!Overlaps(shifted, placed)) continue;
                offset = placed.yMax + _gap - rect.yMin;
                shifted = Shift(rect, offset);
                moved = true;
            }
        }
        return offset;
    }

    private bool Overlaps(Rect a, Rect b)
    {
        return a.xMin < b.xMax && a.xMax > b.xMin && a.yMin < b.yMax + _gap && a.yMax + _gap > b.yMin;
    }

    private static Rect Shift(Rect rect, float y) => new(rect.x, rect.y + y, rect.width, rect.height);

    private Entry Find(DialogueBubble bubble) => _entries.Find(e => e.Bubble == bubble);
}
