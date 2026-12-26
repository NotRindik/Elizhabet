using System;
using UnityEngine;
using UnityEngine.Tilemaps;

public class TilemapSolid
{
    private bool[] _cells = { };

    public BoundsInt Bounds { get; private set; }
    public int Width => Bounds.size.x;
    public int Height => Bounds.size.y;

    public void Read(Tilemap map, TileBase[] ignored)
    {
        Bounds = map.cellBounds;
        if (_cells.Length != Width * Height) _cells = new bool[Width * Height];
        var tiles = map.GetTilesBlock(new BoundsInt(Bounds.xMin, Bounds.yMin, 0, Width, Height, 1));
        for (int i = 0; i < _cells.Length; i++)
            _cells[i] = tiles[i] && Array.IndexOf(ignored, tiles[i]) < 0;
    }

    public bool Has(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && _cells[y * Width + x];

    public void Cover(Tilemap map, TileBase[] ignored)
    {
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            int i = y * Width + x;
            if (_cells[i]) continue;
            var tile = map.GetTile(new Vector3Int(Bounds.xMin + x, Bounds.yMin + y, 0));
            _cells[i] = tile && Array.IndexOf(ignored, tile) < 0;
        }
    }

    public float[] Distances(bool outside = false)
    {
        const float straight = 1f;
        const float diagonal = 1.4142f;
        int w = Width;
        int h = Height;
        var d = new float[w * h];
        for (int i = 0; i < d.Length; i++) d[i] = _cells[i] != outside ? float.MaxValue : 0f;

        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = y * w + x;
            if (d[i] == 0f) continue;
            if (x > 0) d[i] = Mathf.Min(d[i], d[i - 1] + straight);
            if (y == 0) continue;
            d[i] = Mathf.Min(d[i], d[i - w] + straight);
            if (x > 0) d[i] = Mathf.Min(d[i], d[i - w - 1] + diagonal);
            if (x < w - 1) d[i] = Mathf.Min(d[i], d[i - w + 1] + diagonal);
        }

        for (int y = h - 1; y >= 0; y--)
        for (int x = w - 1; x >= 0; x--)
        {
            int i = y * w + x;
            if (d[i] == 0f) continue;
            if (x < w - 1) d[i] = Mathf.Min(d[i], d[i + 1] + straight);
            if (y == h - 1) continue;
            d[i] = Mathf.Min(d[i], d[i + w] + straight);
            if (x < w - 1) d[i] = Mathf.Min(d[i], d[i + w + 1] + diagonal);
            if (x > 0) d[i] = Mathf.Min(d[i], d[i + w - 1] + diagonal);
        }
        return d;
    }
}
