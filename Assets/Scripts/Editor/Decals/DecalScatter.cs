using UnityEditor;
using UnityEngine;

public static class DecalScatter
{
    private const float MinCoverage = 0.4f;

    public static bool Ready(DecalLayer layer) => Ready(layer, layer ? layer.set : null);

    public static bool Ready(DecalLayer layer, DecalSet set)
    {
        return layer && set && set.sprites.Length > 0 && layer.surface && layer.GetComponentInParent<Grid>();
    }

    public static bool TryPlace(DecalLayer layer, Vector2 center, float radius) => TryPlace(layer, layer.set, center, radius);

    public static bool TryPlace(DecalLayer layer, DecalSet set, Vector2 center, float radius)
    {
        return Ready(layer, set) && TryPlace(layer, set, set.sprites[Random.Range(0, set.sprites.Length)], center, radius);
    }

    public static bool TryPlace(DecalLayer layer, DecalSet set, Sprite sprite, Vector2 center, float radius)
    {
        if (!Ready(layer, set) || !sprite) return false;

        var point = layer.WorldToPixel(center + Random.insideUnitCircle * radius);
        var decal = new Decal
        {
            sprite = sprite,
            flipX = set.flipX && Random.value < 0.5f,
            flipY = set.flipY && Random.value < 0.5f,
            color = set.tint.Evaluate(Random.value)
        };
        if (!TryPosition(layer, set, ref decal, point, radius, true)) return false;
        if (!Visible(layer, decal.Rect) || !Free(layer, set, decal.Rect)) return false;
        layer.Decals.Add(decal);
        return true;
    }

    public static Decal Stamp(DecalLayer layer, DecalSet set, Sprite sprite, Vector2 center, bool flipX, bool flipY, Color32 color, bool stick)
    {
        var decal = new Decal { sprite = sprite, flipX = flipX, flipY = flipY, color = color };
        var point = layer.WorldToPixel(center);
        if (!stick || !TryPosition(layer, set, ref decal, point, 1f, false)) decal.pixel = point - decal.Size / 2;
        return decal;
    }

    private static bool TryPosition(DecalLayer layer, DecalSet set, ref Decal decal, Vector2Int point, float radius, bool strict)
    {
        var size = decal.Size;
        int shift = strict ? Random.Range(set.shift.x, set.shift.y + 1) : set.shift.x;
        if (set.anchor == DecalAnchor.Anywhere)
        {
            decal.pixel = point - size / 2;
        }
        else
        {
            int reach = Mathf.CeilToInt(radius * 2f * layer.PixelsPerUnit / layer.CellPixels) + 1;
            bool top = set.anchor == DecalAnchor.UnderTop;
            if (!TryFindEdge(layer, point, reach, top, out int edge)) return false;
            decal.pixel = new Vector2Int(point.x - size.x / 2, top ? edge - shift - size.y : edge + shift);
            if (strict && !Along(layer, decal.Rect, edge, top)) return false;
        }
        return true;
    }

    public static int Erase(DecalLayer layer, Vector2 center, float radius)
    {
        var point = layer.WorldToPixel(center);
        float reach = radius * layer.PixelsPerUnit;
        return layer.Decals.RemoveAll(decal =>
        {
            var rect = decal.Rect;
            var nearest = new Vector2(Mathf.Clamp(point.x, rect.xMin, rect.xMax), Mathf.Clamp(point.y, rect.yMin, rect.yMax));
            return Vector2.Distance(nearest, point) <= reach;
        });
    }

    private static bool Solid(DecalLayer layer, int x, int y)
    {
        return layer.surface.HasTile(new Vector3Int(x, y, 0));
    }

    private static bool Covered(DecalLayer layer, int x, int y)
    {
        return layer.cover && layer.cover.HasTile(layer.cover.WorldToCell(layer.surface.GetCellCenterWorld(new Vector3Int(x, y, 0))));
    }

    private static bool TryFindEdge(DecalLayer layer, Vector2Int point, int reach, bool top, out int edge)
    {
        int cell = layer.CellPixels;
        int x = DecalLayer.FloorDiv(point.x, cell);
        int y = DecalLayer.FloorDiv(point.y, cell);
        int step = top ? 1 : -1;
        edge = 0;
        for (int i = 0; i <= reach; i++)
        for (int sign = 1; sign >= -1; sign -= 2)
        {
            int row = y + i * sign;
            if (!Solid(layer, x, row) || Solid(layer, x, row + step)) continue;
            edge = (top ? row + 1 : row) * cell;
            return true;
        }
        return false;
    }

    private static bool Along(DecalLayer layer, RectInt rect, int edge, bool top)
    {
        int cell = layer.CellPixels;
        int inside = DecalLayer.FloorDiv(top ? edge - 1 : edge, cell);
        int outside = inside + (top ? 1 : -1);
        int last = DecalLayer.FloorDiv(rect.xMax - 1, cell);
        for (int x = DecalLayer.FloorDiv(rect.xMin, cell); x <= last; x++)
            if (!Solid(layer, x, inside) || Solid(layer, x, outside))
                return false;
        return true;
    }

    private static bool Visible(DecalLayer layer, RectInt rect)
    {
        int cell = layer.CellPixels;
        int total = 0;
        int seen = 0;
        int x1 = DecalLayer.FloorDiv(rect.xMax - 1, cell);
        int y1 = DecalLayer.FloorDiv(rect.yMax - 1, cell);
        for (int y = DecalLayer.FloorDiv(rect.yMin, cell); y <= y1; y++)
        for (int x = DecalLayer.FloorDiv(rect.xMin, cell); x <= x1; x++)
        {
            total++;
            if (Solid(layer, x, y) && !Covered(layer, x, y)) seen++;
        }
        return seen >= total * MinCoverage;
    }

    private static bool Free(DecalLayer layer, DecalSet set, RectInt rect)
    {
        int gap = set.gap;
        foreach (var decal in layer.Decals)
        {
            var other = decal.Rect;
            if (rect.xMin < other.xMax + gap && rect.xMax > other.xMin - gap &&
                rect.yMin < other.yMax + gap && rect.yMax > other.yMin - gap)
                return false;
        }
        return true;
    }
}
