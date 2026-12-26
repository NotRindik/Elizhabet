using System.Collections.Generic;
using System.Linq;
using Controllers;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

public static class RoomScene
{
    private const float BigSize = 10f;
    private const float PointReach = 0.35f;

    private static bool _fresh;
    private static bool _freshUnits;
    private static Tilemap _ground;
    private static DecalLayer[] _decals = { };
    private static EdgeDresser[] _dressers = { };
    private static PropLayer[] _props = { };
    private static Tilemap[] _maps = { };
    private static readonly List<SpriteRenderer> _sprites = new();
    private static readonly List<GameObject> _points = new();
    private static readonly Dictionary<GameObject, bool> _allowed = new();

    public static Tilemap Ground
    {
        get
        {
            Refresh();
            return _ground;
        }
    }

    public static IReadOnlyList<DecalLayer> DecalLayers
    {
        get
        {
            Refresh();
            return _decals;
        }
    }

    public static IReadOnlyList<EdgeDresser> Dressers
    {
        get
        {
            Refresh();
            return _dressers;
        }
    }

    public static IReadOnlyList<GameObject> Points
    {
        get
        {
            RefreshUnits();
            return _points;
        }
    }

    [InitializeOnLoadMethod]
    private static void Init()
    {
        EditorApplication.hierarchyChanged += Invalidate;
        Undo.undoRedoPerformed += Invalidate;
        EditorSceneManager.activeSceneChangedInEditMode += (_, _) =>
        {
            Invalidate();
            RoomPaint.Dresser = null;
            RoomPaint.Target(null);
        };
    }

    public static IEnumerable<T> Find<T>() where T : Component
    {
        var room = SceneManager.GetActiveScene();
        return Object.FindObjectsByType<T>(FindObjectsSortMode.None).Where(found => found.gameObject.scene == room);
    }

    public static void Invalidate()
    {
        _fresh = false;
        _freshUnits = false;
    }

    private static void Refresh()
    {
        if (_fresh && (_ground || _ground is null) && _decals.All(d => d) && _dressers.All(d => d)) return;
        _fresh = true;
        _ground = Find<TilemapCollider2D>()
            .Select(c => c.GetComponent<Tilemap>())
            .Where(m => m)
            .OrderByDescending(m => m.cellBounds.size.x * m.cellBounds.size.y)
            .FirstOrDefault();
        _decals = Find<DecalLayer>()
            .OrderByDescending(d => d.surface ? d.surface.GetComponent<TilemapRenderer>().sortingOrder : int.MinValue)
            .ToArray();
        _dressers = Find<EdgeDresser>()
            .OrderByDescending(d => d.GetComponent<TilemapRenderer>().sortingOrder)
            .ToArray();
        _props = Find<PropLayer>().ToArray();
        _maps = Maps().ToArray();
    }

    private static void RefreshUnits()
    {
        if (_freshUnits) return;
        _freshUnits = true;
        _sprites.Clear();
        _points.Clear();
        _allowed.Clear();
        foreach (var sprite in Find<SpriteRenderer>())
            if (Allowed(sprite))
                _sprites.Add(sprite);
        AddPoints(Find<LightBeam>());
        AddPoints(Find<CritterNest>());
        AddPoints(Find<ParticleSystem>());
        AddPoints(Find<Light2D>().Where(l => l.lightType != Light2D.LightType.Global));
    }

    private static void AddPoints(IEnumerable<Component> found)
    {
        foreach (var component in found)
        {
            if (!Allowed(component)) continue;
            var unit = Unit(component);
            if (!_points.Contains(unit) && !unit.GetComponentInChildren<SpriteRenderer>()) _points.Add(unit);
        }
    }

    public static GameObject Unit(Component component)
    {
        var root = PrefabUtility.GetOutermostPrefabInstanceRoot(component.gameObject);
        return root ? root : component.gameObject;
    }

    private static bool Allowed(Component component)
    {
        var go = component.gameObject;
        if ((go.hideFlags & HideFlags.HideInHierarchy) != 0 || go.GetComponentInParent<PixelCanvas>()) return false;
        var unit = Unit(component);
        if (_allowed.TryGetValue(unit, out bool known)) return known;
        return _allowed[unit] = AllowedUnit(unit);
    }

    private static bool AllowedUnit(GameObject unit)
    {
        return !unit.GetComponent<Tilemap>()
               && !unit.GetComponentInChildren<EntityController>(true)
               && !unit.GetComponentInChildren<Camera>(true)
               && !unit.GetComponentInChildren<Canvas>(true)
               && !unit.GetComponentInChildren<ExtraRespawnWrapper>(true)
               && !unit.GetComponentInChildren<ExtraCheckPoint>(true)
               && !unit.GetComponentInParent<EntityController>();
    }

    public static bool Blocked(GameObject go)
    {
        var visibility = SceneVisibilityManager.instance;
        return visibility.IsHidden(go) || visibility.IsPickingDisabled(go);
    }

    public static List<GameObject> HitsAt(Vector2 point)
    {
        RefreshUnits();
        var found = new List<(GameObject unit, bool big, int layer, int order, float z)>();
        foreach (var sprite in _sprites)
        {
            if (!sprite || !sprite.enabled || !sprite.sprite || !Contains(sprite, point) || Blocked(sprite.gameObject)) continue;
            var size = sprite.bounds.size;
            var group = sprite.GetComponentInParent<SortingGroup>();
            int layer = SortingLayer.GetLayerValueFromID(group ? group.sortingLayerID : sprite.sortingLayerID);
            found.Add((Unit(sprite), Mathf.Max(size.x, size.y) > BigSize, layer, group ? group.sortingOrder : sprite.sortingOrder, sprite.transform.position.z));
        }
        var hits = found
            .OrderBy(hit => hit.big)
            .ThenByDescending(hit => hit.layer)
            .ThenByDescending(hit => hit.order)
            .ThenBy(hit => hit.z)
            .Select(hit => hit.unit)
            .Distinct()
            .ToList();
        var points = _points
            .Where(unit => unit && !Blocked(unit) && Vector2.Distance(unit.transform.position, point) <= PointReach)
            .OrderBy(unit => Vector2.Distance(unit.transform.position, point));
        hits.InsertRange(0, points);
        return hits;
    }

    public static List<GameObject> UnitsIn(Rect rect)
    {
        RefreshUnits();
        return _sprites.Where(s => s && !Blocked(s.gameObject)).Select(Unit)
            .Concat(_points.Where(p => p && !Blocked(p)))
            .Distinct()
            .Where(unit => TryBox(unit, out var box) && box.size.x < BigSize && box.size.y < BigSize && rect.Contains(box.min) && rect.Contains(box.max))
            .ToList();
    }

    public static bool IsBig(GameObject unit) => PropScatter.TryBounds(unit, out var bounds) && Mathf.Max(bounds.size.x, bounds.size.y) > BigSize;

    public static bool IsUnit(GameObject go)
    {
        RefreshUnits();
        return go && (_points.Contains(go) || _sprites.Any(s => s && s.transform.IsChildOf(go.transform) && Unit(s) == go));
    }

    public static bool TryBox(GameObject unit, out Bounds bounds)
    {
        if (PropScatter.TryBounds(unit, out bounds)) return true;
        bounds = new Bounds(unit.transform.position, Vector3.one * 0.4f);
        return true;
    }

    private static bool Contains(SpriteRenderer renderer, Vector2 point)
    {
        var bounds = renderer.bounds;
        if (point.x < bounds.min.x || point.x > bounds.max.x || point.y < bounds.min.y || point.y > bounds.max.y) return false;
        if (renderer.drawMode != SpriteDrawMode.Simple || bounds.size.x < 0.5f || bounds.size.y < 0.5f) return true;
        Vector2 local = renderer.transform.InverseTransformPoint(new Vector3(point.x, point.y, renderer.transform.position.z));
        if (renderer.flipX) local.x = -local.x;
        if (renderer.flipY) local.y = -local.y;
        var vertices = renderer.sprite.vertices;
        var triangles = renderer.sprite.triangles;
        for (int i = 0; i < triangles.Length; i += 3)
            if (InTriangle(local, vertices[triangles[i]], vertices[triangles[i + 1]], vertices[triangles[i + 2]]))
                return true;
        return false;
    }

    private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float ab = Cross(b - a, p - a);
        float bc = Cross(c - b, p - b);
        float ca = Cross(a - c, p - c);
        return ab >= 0f && bc >= 0f && ca >= 0f || ab <= 0f && bc <= 0f && ca <= 0f;
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    public static PropLayer Layer(PropTab tab, bool create)
    {
        Refresh();
        var layer = _props.FirstOrDefault(l => l && l.tab == tab);
        if (layer || !create) return layer;
        layer = new GameObject(tab.ToString()).AddComponent<PropLayer>();
        layer.tab = tab;
        layer.surface = Ground;
        Undo.RegisterCreatedObjectUndo(layer.gameObject, "Create " + tab);
        _fresh = false;
        return layer;
    }

    public static CableLayer CableLayer(bool create)
    {
        var layer = Find<CableLayer>().FirstOrDefault();
        if (layer || !create) return layer;
        layer = new GameObject("Cables").AddComponent<CableLayer>();
        layer.set = RoomPaint.Cables ? RoomPaint.Cables : RoomPaint.CableSets.FirstOrDefault();
        Undo.RegisterCreatedObjectUndo(layer.gameObject, "Create Cables");
        return layer;
    }

    public static LightWalls Walls(bool create)
    {
        var walls = Find<LightWalls>().FirstOrDefault();
        if (walls || !create) return walls;
        walls = new GameObject("Light Beams").AddComponent<LightWalls>();
        var maps = BackWalls().Take(3).ToArray();
        var list = new SerializedObject(walls);
        var property = list.FindProperty("walls");
        property.arraySize = maps.Length;
        for (int i = 0; i < maps.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = maps[i];
        list.ApplyModifiedPropertiesWithoutUndo();
        Undo.RegisterCreatedObjectUndo(walls.gameObject, "Create Light Beams");
        return walls;
    }

    public static IEnumerable<Tilemap> Maps()
    {
        return Find<Tilemap>()
            .Where(m => m.gameObject.hideFlags == HideFlags.None && m.GetComponent<TilemapRenderer>())
            .OrderByDescending(m => m.GetComponent<TilemapRenderer>().sortingOrder);
    }

    private static IEnumerable<Tilemap> BackWalls()
    {
        return Maps().Where(m => m.GetComponent<TilemapRenderer>().sortingOrder <= -20 && m.cellBounds.size.x * m.cellBounds.size.y > 0);
    }

    public static List<Tilemap> WallMaps => Maps().Where(m => IsWall(m) && m.GetUsedTilesCount() > 0).ToList();

    public static bool IsWall(Tilemap map)
    {
        return map && map.layoutGrid && !Blocked(map.gameObject) && !map.GetComponent<ExtraRespawnWrapper>();
    }

    private static DecalLayer LayerOf(Tilemap map) => DecalLayers.FirstOrDefault(l => l && l.surface == map && !Blocked(l.gameObject));

    public static Tilemap WallAt(Vector2 point)
    {
        var target = RoomPaint.WallTarget;
        if (target) return target.HasTile(target.WorldToCell(point)) ? target : null;
        Refresh();
        var under = _maps.Where(m => IsWall(m) && m.HasTile(m.WorldToCell(point))).ToList();
        var known = under.FirstOrDefault(m => m.GetComponent<TilemapCollider2D>() || LayerOf(m));
        return known ? known : under.FirstOrDefault();
    }

    public static DecalLayer DecalLayerAt(Vector2 point)
    {
        var wall = WallAt(point);
        return wall ? LayerOf(wall) : null;
    }

    public static DecalLayer CreateDecalLayer(Tilemap map)
    {
        if (!map || DecalLayers.Any(l => l && l.surface == map)) return null;
        var layer = new GameObject("Decals " + map.name).AddComponent<DecalLayer>();
        layer.transform.SetParent(map == Ground ? map.layoutGrid.transform : map.transform, false);
        layer.surface = map;
        if (map != Ground) layer.cover = Ground;
        layer.Rebuild();
        Undo.RegisterCreatedObjectUndo(layer.gameObject, "Create Decal Layer");
        _fresh = false;
        return layer;
    }

    public static bool TryDecal(Vector2 point, out DecalLayer layer, out int index)
    {
        foreach (var candidate in DecalLayers)
        {
            if (!candidate || !candidate.surface || Blocked(candidate.gameObject)) continue;
            if (RoomPaint.WallTarget && candidate.surface != RoomPaint.WallTarget) continue;
            if (!candidate.surface.HasTile(candidate.surface.WorldToCell(point))) continue;
            var pixel = candidate.WorldToPixel(point);
            for (int i = candidate.Decals.Count - 1; i >= 0; i--)
            {
                if (!candidate.Decals[i].Rect.Contains(pixel)) continue;
                layer = candidate;
                index = i;
                return true;
            }
        }
        layer = null;
        index = -1;
        return false;
    }

    public static Rect DecalRect(DecalLayer layer, Decal decal)
    {
        var rect = decal.Rect;
        Vector2 min = layer.surface.transform.TransformPoint((Vector2)rect.min / layer.PixelsPerUnit);
        return new Rect(min, (Vector2)rect.size / layer.PixelsPerUnit);
    }
}
