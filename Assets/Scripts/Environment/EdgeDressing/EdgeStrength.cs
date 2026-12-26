using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class EdgeStrength
{
    private const int Size = 16;

    [Serializable]
    private class Chunk
    {
        public Vector2Int key;
        public byte[] values;
    }

    [SerializeField] private List<Chunk> chunks = new();

    [NonSerialized] private Dictionary<Vector2Int, Chunk> _index;

    public bool IsEmpty => chunks.Count == 0;

    public void Refresh() => _index = null;

    public void Clear()
    {
        chunks.Clear();
        _index = null;
    }

    public float Get(int x, int y, float fallback)
    {
        return Index().TryGetValue(Key(x, y), out var chunk) ? chunk.values[Slot(x, y)] / 255f : fallback;
    }

    public void Set(int x, int y, float value, float fallback)
    {
        var key = Key(x, y);
        if (!Index().TryGetValue(key, out var chunk))
        {
            chunk = new Chunk { key = key, values = new byte[Size * Size] };
            byte fill = ToByte(fallback);
            for (int i = 0; i < chunk.values.Length; i++) chunk.values[i] = fill;
            chunks.Add(chunk);
            _index[key] = chunk;
        }
        chunk.values[Slot(x, y)] = ToByte(value);
    }

    private Dictionary<Vector2Int, Chunk> Index()
    {
        if (_index != null) return _index;
        _index = new Dictionary<Vector2Int, Chunk>();
        foreach (var chunk in chunks) _index[chunk.key] = chunk;
        return _index;
    }

    private static byte ToByte(float value) => (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);

    private static Vector2Int Key(int x, int y) => new(x >> 4, y >> 4);

    private static int Slot(int x, int y) => (y & (Size - 1)) * Size + (x & (Size - 1));
}
