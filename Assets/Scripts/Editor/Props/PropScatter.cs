using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

public static class PropScatter
{
    public const float PixelsPerUnit = 32f;
    private const float Skin = 0.02f;
    private const float PointGap = 0.5f;
    private const float DepthStep = 0.001f;
    private const float ShortWire = 0.4f;

    public static bool Ready(PropLayer layer) => Ready(layer, layer ? layer.set : null);

    public static bool Ready(PropLayer layer, PropSet set) => layer && set && set.entries.Count > 0 && layer.surface;

    public static GameObject TryPlace(PropLayer layer, Vector2 center, float radius) => TryPlace(layer, layer.set, center, radius);

    public static GameObject TryPlace(PropLayer layer, PropSet set, Vector2 center, float radius)
    {
        return Ready(layer, set) ? TryPlace(layer, set, set.Pick(Random.value), center, radius) : null;
    }

    public static GameObject TryPlace(PropLayer layer, PropSet set, PropEntry entry, Vector2 center, float radius)
    {
        if (!Ready(layer, set)) return null;
        if (entry == null || !entry.sprite && !entry.prefab) return null;
        if (!TryFindSpot(layer, set, center + Random.insideUnitCircle * radius, center, radius, out var spot, out var normal)) return null;

        bool flip = set.surface == PropSurface.Wall ? normal.x < 0 : set.flip && Random.value < 0.5f;
        var prop = Create(layer, set, entry, flip);
        if (!TryBounds(prop, out var bounds))
        {
            var place = Snap(spot);
            prop.transform.position = new Vector3(place.x, place.y, prop.transform.position.z);
            if (Crowded(layer, set, prop))
            {
                Object.DestroyImmediate(prop);
                return null;
            }
            Undo.RegisterCreatedObjectUndo(prop, "Paint Props");
            return prop;
        }

        bool physical = prop.GetComponentInChildren<Collider2D>();
        float sink = physical ? 0f : Random.Range(set.sink.x, set.sink.y + 1) / PixelsPerUnit;
        var wire = normal == Vector2Int.down ? Wire(prop) : null;
        if (wire)
        {
            float length = wire.start.position.y - wire.end.position.y;
            Hang(wire, wire.end.position.y + length * Random.Range(ShortWire, 1f));
            TryHangBounds(prop, out bounds);
        }
        prop.transform.position += (Vector3)Shift(bounds, normal, spot, sink);
        if (wire) Hang(wire, spot.y);
        TryHangBounds(prop, out bounds);
        if (!Fits(layer, set, prop, bounds, normal, sink) || physical && Blocked(layer, prop, bounds))
        {
            Object.DestroyImmediate(prop);
            return null;
        }
        Undo.RegisterCreatedObjectUndo(prop, "Paint Props");
        return prop;
    }

    private static bool Crowded(PropLayer layer, PropSet set, GameObject prop)
    {
        float gap = Mathf.Max(PointGap, set.gap / PixelsPerUnit);
        foreach (Transform child in layer.transform)
            if (child.gameObject != prop && !TryBounds(child.gameObject, out _) && Vector2.Distance(child.position, prop.transform.position) < gap)
                return true;
        return false;
    }

    public static int Erase(PropLayer layer, Vector2 center, float radius)
    {
        int count = 0;
        for (int i = layer.transform.childCount - 1; i >= 0; i--)
        {
            var child = layer.transform.GetChild(i).gameObject;
            if (!TryBounds(child, out var bounds)) continue;
            Vector2 nearest = bounds.ClosestPoint(new Vector3(center.x, center.y, bounds.center.z));
            if (Vector2.Distance(nearest, center) > radius) continue;
            Undo.DestroyObjectImmediate(child);
            count++;
        }
        return count;
    }

    public static int SeparateDepths(PropLayer layer)
    {
        var used = new HashSet<int> { 0 };
        int next = NextDepth(layer, null);
        int moved = 0;
        foreach (Transform child in layer.transform)
        {
            if (used.Add(Depth(layer, child))) continue;
            Undo.RecordObject(child, "Separate Props");
            var position = child.position;
            position.z = layer.transform.position.z - next * DepthStep;
            child.position = position;
            used.Add(next++);
            moved++;
        }
        return moved;
    }

    private static int NextDepth(PropLayer layer, Transform ignore)
    {
        int top = 0;
        foreach (Transform child in layer.transform)
            if (child != ignore) top = Mathf.Max(top, Depth(layer, child));
        return top + 1;
    }

    private static int Depth(PropLayer layer, Transform child)
    {
        return Mathf.RoundToInt((layer.transform.position.z - child.position.z) / DepthStep);
    }

    public static GameObject Create(PropLayer layer, PropSet set, PropEntry entry, bool flip)
    {
        float scale = Random.Range(set.scale.x, set.scale.y);
        GameObject prop;
        if (entry.prefab)
        {
            prop = (GameObject)PrefabUtility.InstantiatePrefab(entry.prefab, layer.transform);
        }
        else
        {
            prop = new GameObject(entry.sprite.name) { layer = layer.gameObject.layer };
            prop.transform.SetParent(layer.transform, false);
            var renderer = prop.AddComponent<SpriteRenderer>();
            renderer.sprite = entry.sprite;
            renderer.color = set.tint.Evaluate(Random.value);
            renderer.sortingOrder = Random.Range(set.orders.x, set.orders.y + 1);
            if (set.material) renderer.sharedMaterial = set.material;
        }
        prop.transform.position = new Vector3(0f, 0f, layer.transform.position.z - NextDepth(layer, prop.transform) * DepthStep);
        var size = prop.transform.localScale * scale;
        if (flip) size.x = -size.x;
        prop.transform.localScale = size;
        return prop;
    }

    private static bool TryFindSpot(PropLayer layer, PropSet set, Vector2 point, Vector2 center, float radius, out Vector2 spot, out Vector2Int normal)
    {
        spot = point;
        normal = Vector2Int.zero;
        var map = layer.surface;
        var cell = map.WorldToCell(point);
        switch (set.surface)
        {
            case PropSurface.Free:
                return !map.HasTile(cell);
            case PropSurface.Floor:
                normal = Vector2Int.up;
                break;
            case PropSurface.Ceiling:
                normal = Vector2Int.down;
                break;
            default:
                normal = Random.value < 0.5f ? Vector2Int.left : Vector2Int.right;
                break;
        }

        var into = new Vector3Int(-normal.x, -normal.y, 0);
        int reach = Mathf.CeilToInt(radius * 2f / map.layoutGrid.cellSize.x) + 1;
        if (map.HasTile(cell))
            for (int i = 0; i < reach && map.HasTile(cell); i++)
                cell -= into;
        if (map.HasTile(cell)) return false;
        for (int i = 0; i < reach; i++)
        {
            if (map.HasTile(cell + into))
            {
                Vector2 middle = map.GetCellCenterWorld(cell);
                Vector2 half = (Vector2)map.layoutGrid.cellSize * 0.5f;
                spot = normal.x == 0
                    ? new Vector2(point.x, middle.y - normal.y * half.y)
                    : new Vector2(middle.x - normal.x * half.x, point.y);
                return Vector2.Distance(spot, center) <= radius + half.x;
            }
            cell += into;
        }
        return false;
    }

    public static Vector2 Shift(Bounds bounds, Vector2Int normal, Vector2 spot, float sink)
    {
        var move = Anchor(bounds, normal, spot, sink);
        var corner = (Vector2)bounds.min + move;
        return move + Snap(corner) - corner;
    }

    private static Vector2 Anchor(Bounds bounds, Vector2Int normal, Vector2 spot, float sink)
    {
        Vector2 from = bounds.center;
        from -= Vector2.Scale(normal, bounds.extents);
        return spot - from - (Vector2)normal * sink;
    }

    private static bool Fits(PropLayer layer, PropSet set, GameObject prop, Bounds bounds, Vector2Int normal, float sink)
    {
        var map = layer.surface;
        Vector2 min = bounds.min;
        Vector2 max = bounds.max;
        if (normal == Vector2Int.up) min.y += sink;
        if (normal == Vector2Int.down) max.y -= sink;
        if (normal == Vector2Int.right) min.x += sink;
        if (normal == Vector2Int.left) max.x -= sink;
        var low = map.WorldToCell(min + Vector2.one * Skin);
        var high = map.WorldToCell(max - Vector2.one * Skin);
        for (int y = low.y; y <= high.y; y++)
        for (int x = low.x; x <= high.x; x++)
            if (map.HasTile(new Vector3Int(x, y, 0)))
                return false;

        if (normal != Vector2Int.zero && !Supported(map, low, high, normal)) return false;

        float gap = set.gap / PixelsPerUnit;
        foreach (Transform child in layer.transform)
        {
            if (child.gameObject == prop || !TryHangBounds(child.gameObject, out var other)) continue;
            if (bounds.min.x < other.max.x + gap && bounds.max.x > other.min.x - gap &&
                bounds.min.y < other.max.y + gap && bounds.max.y > other.min.y - gap)
                return false;
        }
        return true;
    }

    private static bool Blocked(PropLayer layer, GameObject prop, Bounds bounds)
    {
        Physics2D.SyncTransforms();
        Vector2 size = (Vector2)bounds.size - Vector2.one * Skin * 2f;
        foreach (var hit in Physics2D.OverlapBoxAll(bounds.center, size, 0f))
            if (!hit.isTrigger && hit.gameObject.layer != layer.surface.gameObject.layer && !hit.transform.IsChildOf(prop.transform))
                return true;
        return false;
    }

    private static bool Supported(Tilemap map, Vector3Int low, Vector3Int high, Vector2Int normal)
    {
        if (normal.y != 0)
        {
            int y = normal.y > 0 ? low.y - 1 : high.y + 1;
            for (int x = low.x; x <= high.x; x++)
                if (!map.HasTile(new Vector3Int(x, y, 0)))
                    return false;
            return true;
        }
        int side = normal.x > 0 ? low.x - 1 : high.x + 1;
        for (int y = low.y; y <= high.y; y++)
            if (!map.HasTile(new Vector3Int(side, y, 0)))
                return false;
        return true;
    }

    public static WireRope Wire(GameObject target)
    {
        if (target.GetComponent<WireRope>()) return null;
        var wire = target.GetComponentInChildren<WireRope>();
        return wire && wire.start && wire.end && wire.start != target.transform ? wire : null;
    }

    public static void Hang(WireRope wire, float top)
    {
        var start = wire.start;
        start.position = new Vector3(wire.end.position.x, top, start.position.z);
        if (PrefabUtility.IsPartOfPrefabInstance(start)) PrefabUtility.RecordPrefabInstancePropertyModifications(start);
        wire.Build();
    }

    private static bool TryHangBounds(GameObject target, out Bounds bounds)
    {
        if (!TryBounds(target, out bounds)) return false;
        var wire = Wire(target);
        if (wire) bounds.Encapsulate(new Vector3(bounds.center.x, wire.start.position.y, bounds.center.z));
        return true;
    }

    public static bool TryBounds(GameObject target, out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (var renderer in target.GetComponentsInChildren<SpriteRenderer>())
        {
            if (!renderer.sprite) continue;
            if (found) bounds.Encapsulate(renderer.bounds);
            else bounds = renderer.bounds;
            found = true;
        }
        return found;
    }

    public static Vector2 Snap(Vector2 value)
    {
        return new Vector2(Mathf.Round(value.x * PixelsPerUnit), Mathf.Round(value.y * PixelsPerUnit)) / PixelsPerUnit;
    }
}
