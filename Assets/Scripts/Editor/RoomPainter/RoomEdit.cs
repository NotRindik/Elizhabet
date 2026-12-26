using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class RoomEdit
{
    private static readonly List<GameObject> _picked = new();

    public static event Action Picked;

    [InitializeOnLoadMethod]
    private static void Init()
    {
        Selection.selectionChanged += () =>
        {
            if (Selection.objects.Length > 0) _picked.Clear();
        };
    }

    public static void Pick(params GameObject[] units)
    {
        _picked.Clear();
        _picked.AddRange(units);
        if (Selection.objects.Length > 0) Selection.objects = Array.Empty<Object>();
        Picked?.Invoke();
    }

    public static List<GameObject> Selected()
    {
        bool cables = RoomPaint.Tab == RoomTab.Cables;
        if (Selection.objects.Length == 0) return _picked.Where(go => go && cables == (bool)go.GetComponent<WireRope>()).ToList();
        return Selection.gameObjects.Where(go => go.scene.IsValid() && (cables ? go.GetComponent<WireRope>() : RoomScene.IsUnit(go))).ToList();
    }

    public static bool Frame()
    {
        if (Selection.objects.Length > 0 || !SceneView.lastActiveSceneView) return false;
        var boxes = new List<Bounds>();
        foreach (var unit in Selected())
        {
            RoomScene.TryBox(unit, out var box);
            boxes.Add(box);
        }
        if (boxes.Count == 0) return false;
        var area = boxes[0];
        foreach (var box in boxes) area.Encapsulate(box);
        SceneView.lastActiveSceneView.Frame(area, false);
        return true;
    }

    public static void Shift(GameObject unit, Vector2 delta)
    {
        var wire = RoomPaint.Magnet ? PropScatter.Wire(unit) : null;
        bool hangs = wire && RoomStamp.Hangs(wire);
        Undo.RecordObject(unit.transform, "Move");
        unit.transform.position += (Vector3)delta;
        Keep(unit.transform);
        if (hangs) RoomStamp.Rehang(wire);
        if (unit.TryGetComponent<WireRope>(out var cable)) cable.Build();
        if (!unit.TryGetComponent<ParallaxLayer>(out var parallax)) return;
        Undo.RecordObject(parallax, "Move");
        parallax._startPos += (Vector3)delta;
        Keep(parallax);
    }

    public static void Flip(GameObject unit)
    {
        if (unit.GetComponent<WireRope>()) return;
        bool sized = PropScatter.TryBounds(unit, out var before);
        Undo.RecordObject(unit.transform, "Flip");
        var scale = unit.transform.localScale;
        scale.x = -scale.x;
        unit.transform.localScale = scale;
        Keep(unit.transform);
        if (sized && PropScatter.TryBounds(unit, out var after))
            Shift(unit, PropScatter.Snap(new Vector2(before.min.x - after.min.x, 0f)));
    }

    public static void Order(GameObject unit, int step)
    {
        if (unit.TryGetComponent<WireRope>(out var cable))
        {
            Undo.RecordObject(cable, "Change Depth");
            cable.sortingOrder += step;
            Keep(cable);
            cable.Build();
            return;
        }
        foreach (var renderer in unit.GetComponentsInChildren<Renderer>(true))
        {
            if ((renderer.gameObject.hideFlags & HideFlags.DontSave) != 0) continue;
            Undo.RecordObject(renderer, "Change Depth");
            renderer.sortingOrder += step;
            Keep(renderer);
        }
    }

    public static void Duplicate(List<GameObject> units)
    {
        if (units.Count == 0) return;
        var copies = GameObjectUtility.DuplicateGameObjects(units.ToArray());
        foreach (var copy in copies) Shift(copy, new Vector2(0.5f, 0f));
        Pick(copies);
        SeparateDepths();
    }

    public static void Delete(IEnumerable<GameObject> units)
    {
        Undo.SetCurrentGroupName("Delete");
        foreach (var unit in units.ToList())
            if (unit)
                Undo.DestroyObjectImmediate(unit);
        Picked?.Invoke();
    }

    public static void SeparateDepths()
    {
        foreach (PropTab tab in Enum.GetValues(typeof(PropTab)))
        {
            var layer = RoomScene.Layer(tab, false);
            if (layer) PropScatter.SeparateDepths(layer);
        }
    }

    public static bool PickUp(GameObject unit)
    {
        var prefab = PrefabUtility.GetCorrespondingObjectFromSource(unit);
        var sprite = unit.TryGetComponent<SpriteRenderer>(out var renderer) ? renderer.sprite : null;
        foreach (var set in RoomPaint.PropSets.OrderByDescending(s => s.tab == RoomPaint.PropTab))
        foreach (var entry in set.entries)
        {
            if (prefab ? entry.prefab != prefab : entry.prefab || !sprite || entry.sprite != sprite) continue;
            RoomPaint.FlipX = unit.transform.localScale.x < 0f;
            RoomPaint.Pick(set, entry);
            return true;
        }
        return false;
    }

    public static bool PickUp(WireRope cable)
    {
        var source = PrefabUtility.GetCorrespondingObjectFromSource(cable);
        foreach (var set in RoomPaint.CableSets)
        {
            int kind = set.kinds.FindIndex(k => k.prefab == source);
            if (kind < 0) continue;
            RoomPaint.Slack = cable.slack;
            RoomPaint.FreeEnd = !cable.end;
            RoomPaint.Pick(set, kind);
            return true;
        }
        return false;
    }

    public static bool PickUp(Decal decal)
    {
        foreach (var set in RoomPaint.DecalSets)
        {
            if (!set.sprites.Contains(decal.sprite)) continue;
            RoomPaint.FlipX = decal.flipX;
            RoomPaint.FlipY = decal.flipY;
            RoomPaint.Pick(set, decal.sprite);
            return true;
        }
        return false;
    }

    public static void Keep(Object target)
    {
        EditorUtility.SetDirty(target);
        if (PrefabUtility.IsPartOfPrefabInstance(target)) PrefabUtility.RecordPrefabInstancePropertyModifications(target);
    }
}
