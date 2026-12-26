using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class RoomEdit
{
    public static List<GameObject> Selected()
    {
        bool cables = RoomPaint.Tab == RoomTab.Cables;
        return Selection.gameObjects.Where(go => go.scene.IsValid() && (cables ? go.GetComponent<WireRope>() : RoomScene.IsUnit(go))).ToList();
    }

    public static void Shift(GameObject unit, Vector2 delta)
    {
        Undo.RecordObject(unit.transform, "Move");
        unit.transform.position += (Vector3)delta;
        Keep(unit.transform);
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
        Selection.objects = units.ToArray<Object>();
        Unsupported.DuplicateGameObjectsUsingPasteboard();
        foreach (var copy in Selection.gameObjects) Shift(copy, new Vector2(0.5f, 0f));
        SeparateDepths();
    }

    public static void Delete(IEnumerable<GameObject> units)
    {
        Undo.SetCurrentGroupName("Delete");
        foreach (var unit in units.ToList())
            if (unit)
                Undo.DestroyObjectImmediate(unit);
    }

    public static void SeparateDepths()
    {
        foreach (PropTab tab in System.Enum.GetValues(typeof(PropTab)))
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
