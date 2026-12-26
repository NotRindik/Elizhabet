using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

public struct RoomSpot
{
    public Vector2 point;
    public Vector2Int normal;
    public bool flip;
    public float sink;
    public bool hangs;
    public float ceiling;
    public Vector3 wireTop;
}

public static class RoomStamp
{
    private const float Reach = 3f;
    private const float HangReach = 20f;
    private const float MinWire = 0.25f;
    private const float Step = 0.125f;
    private const float Skin = 0.01f;

    private struct Part
    {
        public Sprite sprite;
        public Rect rect;
        public bool flipX;
        public bool flipY;
        public Color color;
        public int order;
    }

    private static readonly List<Part> _parts = new();
    private static Object _source;
    private static Bounds _bounds;

    public static void Forget() => _source = null;

    public static RoomSpot Resolve(PropSet set, PropEntry entry, Vector2 cursor, bool stick)
    {
        var spot = new RoomSpot { point = cursor, flip = RoomPaint.FlipX };
        var wire = entry.prefab ? PropScatter.Wire(entry.prefab) : null;
        if (wire)
        {
            spot.wireTop = wire.start.localPosition;
            spot.hangs = stick && TryCeiling(cursor, out spot.ceiling);
            if (spot.hangs) return spot;
        }
        if (!stick || !TrySurface(set.surface, cursor, out spot.point, out spot.normal)) return spot;
        if (set.surface == PropSurface.Wall) spot.flip = spot.normal.x < 0;
        bool physical = entry.prefab && entry.prefab.GetComponentInChildren<Rigidbody2D>();
        spot.sink = physical ? 0f : set.sink.x / PropScatter.PixelsPerUnit;
        return spot;
    }

    public static GameObject Create(PropLayer layer, PropSet set, PropEntry entry, RoomSpot spot)
    {
        var prop = PropScatter.Create(layer, set, entry, spot.flip);
        Undo.RegisterCreatedObjectUndo(prop, "Place Prop");
        Move(prop, spot);
        return prop;
    }

    public static void Move(GameObject prop, RoomSpot spot)
    {
        var wire = PropScatter.Wire(prop);
        if (wire) wire.start.localPosition = spot.wireTop;
        if (wire && spot.hangs && PropScatter.TryBounds(prop, out var lamp))
        {
            var place = new Vector2(spot.point.x, Mathf.Min(spot.point.y, spot.ceiling - MinWire - lamp.extents.y));
            prop.transform.position += (Vector3)PropScatter.Shift(lamp, Vector2Int.zero, place, 0f);
            PropScatter.Hang(wire, spot.ceiling);
            return;
        }
        if (PropScatter.TryBounds(prop, out var bounds))
        {
            prop.transform.position += (Vector3)PropScatter.Shift(bounds, spot.normal, spot.point, spot.sink);
            return;
        }
        var point = PropScatter.Snap(spot.point);
        prop.transform.position = new Vector3(point.x, point.y, prop.transform.position.z);
    }

    public static bool Drop(GameObject unit)
    {
        if (!PropScatter.TryBounds(unit, out var bounds)) return false;
        if (!TrySurface(PropSurface.Floor, new Vector2(bounds.center.x, bounds.min.y + 0.1f), out var point, out var normal, 20f)) return false;
        RoomEdit.Shift(unit, PropScatter.Shift(bounds, normal, point, 0f));
        return true;
    }

    public static bool Hangs(WireRope wire)
    {
        return Solid((Vector2)wire.start.position + Vector2.up * Step, LayerMask.GetMask("Ground", "Platform"));
    }

    public static void Rehang(WireRope wire)
    {
        if (!TryCeiling(wire.end.position, out float ceiling)) return;
        Undo.RecordObject(wire.start, "Move");
        PropScatter.Hang(wire, Mathf.Max(ceiling, wire.end.position.y + MinWire));
    }

    private static bool TryCeiling(Vector2 from, out float height)
    {
        bool inside = Solid(from, LayerMask.GetMask("Ground", "Platform"));
        bool found = Probe(from, Vector2Int.down, inside ? Reach : HangReach, out var hit);
        height = hit.y;
        return found;
    }

    private static bool TrySurface(PropSurface surface, Vector2 cursor, out Vector2 spot, out Vector2Int normal, float reach = Reach)
    {
        spot = cursor;
        normal = Vector2Int.zero;
        if (surface == PropSurface.Free) return false;
        if (surface != PropSurface.Wall)
        {
            var up = surface == PropSurface.Floor ? Vector2Int.up : Vector2Int.down;
            if (!Probe(cursor, up, reach, out spot)) return false;
            normal = up;
            return true;
        }

        bool right = Probe(cursor, Vector2Int.right, reach, out var toLeft);
        bool left = Probe(cursor, Vector2Int.left, reach, out var toRight);
        if (!right && !left) return false;
        bool useRight = right && (!left || Vector2.Distance(toLeft, cursor) <= Vector2.Distance(toRight, cursor));
        spot = useRight ? toLeft : toRight;
        normal = useRight ? Vector2Int.right : Vector2Int.left;
        return true;
    }

    private static bool Probe(Vector2 from, Vector2Int normal, float reach, out Vector2 spot)
    {
        int mask = LayerMask.GetMask("Ground", "Platform");
        Vector2 outward = normal;
        spot = from;
        for (float walked = 0f; Solid(from, mask); walked += Step)
        {
            if (walked > reach) return false;
            from += outward * Step;
        }
        var hit = Physics2D.Raycast(from, -outward, reach, mask);
        if (!hit) return false;
        spot = hit.point;
        return true;
    }

    private static bool Solid(Vector2 point, int mask)
    {
        var ground = RoomScene.Ground;
        return ground && ground.HasTile(ground.WorldToCell(point)) || Physics2D.OverlapPoint(point, mask);
    }

    public static void Draw(PropSet set, PropEntry entry, RoomSpot spot)
    {
        Read(entry);
        if (_parts.Count == 0)
        {
            Icon(spot.point);
            return;
        }
        float scale = set.scale.x;
        var bounds = _bounds;
        bounds.center = new Vector3(bounds.center.x * (spot.flip ? -scale : scale), bounds.center.y * scale);
        bounds.size *= scale;
        var root = PropScatter.Shift(bounds, spot.normal, spot.point, spot.sink);
        foreach (var part in _parts)
        {
            float x = spot.flip ? -part.rect.xMax : part.rect.x;
            var rect = new Rect(root + new Vector2(x, part.rect.y) * scale, part.rect.size * scale);
            Draw(part.sprite, rect, part.flipX != spot.flip, part.flipY, part.color * new Color(1f, 1f, 1f, 0.75f));
        }
    }

    public static void Draw(Sprite sprite, Rect world, bool flipX, bool flipY, Color color)
    {
        Vector2 min = HandleUtility.WorldToGUIPoint(new Vector2(world.xMin, world.yMax));
        Vector2 max = HandleUtility.WorldToGUIPoint(new Vector2(world.xMax, world.yMin));
        var texture = sprite.texture;
        var source = sprite.rect;
        var uv = new Rect(source.x / texture.width, source.y / texture.height, source.width / texture.width, source.height / texture.height);
        if (flipX) uv = new Rect(uv.xMax, uv.y, -uv.width, uv.height);
        if (flipY) uv = new Rect(uv.x, uv.yMax, uv.width, -uv.height);
        Handles.BeginGUI();
        var before = GUI.color;
        GUI.color = color;
        GUI.DrawTextureWithTexCoords(new Rect(min, max - min), texture, uv);
        GUI.color = before;
        Handles.EndGUI();
    }

    public static void Icon(Vector2 point)
    {
        Handles.color = Color.white;
        float size = HandleUtility.GetHandleSize(point) * 0.15f;
        Handles.DrawWireDisc(point, Vector3.forward, size);
        Handles.DrawLine(point + Vector2.left * size, point + Vector2.right * size);
        Handles.DrawLine(point + Vector2.down * size, point + Vector2.up * size);
    }

    private static void Read(PropEntry entry)
    {
        Object source = entry.prefab ? entry.prefab : entry.sprite;
        if (_source == source) return;
        _source = source;
        _parts.Clear();
        _bounds = default;
        if (!entry.prefab)
        {
            if (!entry.sprite) return;
            _bounds = entry.sprite.bounds;
            _parts.Add(new Part { sprite = entry.sprite, rect = Full(entry.sprite), color = Color.white });
            return;
        }

        Vector2 root = entry.prefab.transform.position;
        foreach (var renderer in entry.prefab.GetComponentsInChildren<SpriteRenderer>())
        {
            if (!renderer.sprite || !renderer.enabled) continue;
            var full = Full(renderer.sprite);
            Vector2 a = (Vector2)renderer.transform.TransformPoint(full.min) - root;
            Vector2 b = (Vector2)renderer.transform.TransformPoint(full.max) - root;
            _parts.Add(new Part
            {
                sprite = renderer.sprite,
                rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)),
                flipX = renderer.flipX != a.x > b.x,
                flipY = renderer.flipY != a.y > b.y,
                color = renderer.color,
                order = renderer.sortingOrder
            });
        }
        _parts.Sort((x, y) => x.order.CompareTo(y.order));
        if (!PropScatter.TryBounds(entry.prefab, out _bounds)) return;
        _bounds.center -= (Vector3)root;
    }

    public static VisualElement Portrait(PropEntry entry, float size)
    {
        Read(entry);
        if (_parts.Count < 2 || _bounds.size.x <= 0f || _bounds.size.y <= 0f) return null;
        float zoom = size / Mathf.Max(_bounds.size.x, _bounds.size.y);
        var frame = new VisualElement { pickingMode = PickingMode.Ignore };
        frame.style.width = _bounds.size.x * zoom;
        frame.style.height = _bounds.size.y * zoom;
        foreach (var part in _parts)
        {
            var image = new Image { sprite = part.sprite, scaleMode = ScaleMode.StretchToFill, tintColor = part.color, pickingMode = PickingMode.Ignore };
            image.style.position = Position.Absolute;
            image.style.left = (part.rect.xMin - _bounds.min.x) * zoom;
            image.style.top = (_bounds.max.y - part.rect.yMax) * zoom;
            image.style.width = part.rect.width * zoom;
            image.style.height = part.rect.height * zoom;
            image.style.scale = new Scale(new Vector2(part.flipX ? -1f : 1f, part.flipY ? -1f : 1f));
            frame.Add(image);
        }
        return frame;
    }

    private static Rect Full(Sprite sprite)
    {
        return new Rect(-sprite.pivot / sprite.pixelsPerUnit, sprite.rect.size / sprite.pixelsPerUnit);
    }
}
