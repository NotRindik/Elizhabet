using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

[Serializable]
public struct Decal
{
    public Sprite sprite;
    public Vector2Int pixel;
    public bool flipX;
    public bool flipY;
    public Color32 color;

    public Vector2Int Size => sprite ? Vector2Int.RoundToInt(sprite.rect.size) : Vector2Int.zero;
    public RectInt Rect => new(pixel, Size);
}

[ExecuteAlways]
[DisallowMultipleComponent]
public class DecalLayer : MonoBehaviour
{
    private const string ChildName = "__Decals";

    [Tooltip("Имя слоя в окне Room Painter. Пусто — имя объекта")]
    public string title;
    public DecalSet set;
    [Tooltip("Рисунок виден только на тайлах этого тайлмапа")]
    public Tilemap surface;
    [Tooltip("Там, где есть тайлы этого тайлмапа, кисть не рисует: стену всё равно не видно за землёй")]
    public Tilemap cover;
    [SerializeField] private Material material;
    [Tooltip("Порядок относительно тайлмапа surface")]
    [SerializeField] private int orderOffset = 1;
    [SerializeField, HideInInspector] private List<Decal> decals = new();

    private readonly Dictionary<(Sprite, RectInt, Vector2Int), Tile> _pieces = new();
    private readonly Dictionary<Vector2Int, int> _stack = new();
    private readonly List<TileChangeData> _changes = new();
    private Tilemap _output;
    private TilemapRenderer _outputRenderer;
    private TilemapRenderer _surfaceRenderer;
    private bool _dirty;

    public string Title => string.IsNullOrEmpty(title) ? name : title;
    public List<Decal> Decals => decals;
    public int CellPixels => Mathf.Max(1, Mathf.RoundToInt(surface.layoutGrid.cellSize.x * PixelsPerUnit));
    public float PixelsPerUnit => 32f;

    private void OnEnable()
    {
        Tilemap.tilemapTileChanged += OnTilesChanged;
        Rebuild();
    }

    private void OnDisable()
    {
        Tilemap.tilemapTileChanged -= OnTilesChanged;
        if (_outputRenderer) _outputRenderer.enabled = false;
    }

    private void OnDestroy()
    {
        foreach (var tile in _pieces.Values)
        {
            Release(tile.sprite);
            Release(tile);
        }
        _pieces.Clear();
        if (_output) Release(_output.gameObject);
    }

    private void OnValidate() => MarkDirty();

    private void LateUpdate()
    {
        if (_dirty) Rebuild();
    }

    private void OnTilesChanged(Tilemap map, Tilemap.SyncTile[] tiles)
    {
        if (map == surface) MarkDirty();
    }

    public void MarkDirty()
    {
        _dirty = true;
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
#endif
    }

    public void Rebuild()
    {
        _dirty = false;
        if (!GetComponentInParent<Grid>()) return;
        EnsureOutput();
        _output.ClearAllTiles();
        _outputRenderer.enabled = surface;
        if (!surface) return;

        ApplyRenderer();
        _stack.Clear();
        _changes.Clear();
        foreach (var decal in decals)
            if (decal.sprite)
                Cut(decal);
        _output.SetTiles(_changes.ToArray(), true);
    }

    public Vector2Int WorldToPixel(Vector2 world)
    {
        Vector2 local = surface.transform.InverseTransformPoint(world);
        return new Vector2Int(Mathf.RoundToInt(local.x * PixelsPerUnit), Mathf.RoundToInt(local.y * PixelsPerUnit));
    }

    public static int FloorDiv(int value, int by) => value >= 0 ? value / by : -((-value + by - 1) / by);

    private void Cut(Decal decal)
    {
        int cell = CellPixels;
        var rect = decal.Rect;
        int x1 = FloorDiv(rect.xMax - 1, cell);
        int y1 = FloorDiv(rect.yMax - 1, cell);
        for (int y = FloorDiv(rect.yMin, cell); y <= y1; y++)
        for (int x = FloorDiv(rect.xMin, cell); x <= x1; x++)
        {
            if (!surface.HasTile(new Vector3Int(x, y, 0))) continue;
            var part = new RectInt();
            part.SetMinMax(Vector2Int.Max(rect.min, new Vector2Int(x, y) * cell), Vector2Int.Min(rect.max, new Vector2Int(x + 1, y + 1) * cell));
            var pivot = new Vector2Int(x * cell * 2 + cell - part.xMin * 2, y * cell * 2 + cell - part.yMin * 2);
            var source = new RectInt(part.position - rect.position, part.size);
            if (decal.flipX)
            {
                source.x = rect.width - source.xMax;
                pivot.x = part.width * 2 - pivot.x;
            }
            if (decal.flipY)
            {
                source.y = rect.height - source.yMax;
                pivot.y = part.height * 2 - pivot.y;
            }

            var key = new Vector2Int(x, y);
            _stack.TryGetValue(key, out int depth);
            _stack[key] = depth + 1;
            _changes.Add(new TileChangeData
            {
                position = new Vector3Int(x, y, depth),
                tile = Piece(decal.sprite, source, pivot),
                color = decal.color,
                transform = Matrix4x4.Scale(new Vector3(decal.flipX ? -1f : 1f, decal.flipY ? -1f : 1f, 1f))
            });
        }
    }

    private Tile Piece(Sprite sprite, RectInt part, Vector2Int doublePivot)
    {
        var key = (sprite, part, doublePivot);
        if (_pieces.TryGetValue(key, out var tile) && tile) return tile;
        var origin = sprite.textureRect.position - sprite.textureRectOffset;
        var rect = new Rect(origin + part.position, part.size);
        var pivot = new Vector2(doublePivot.x * 0.5f / part.width, doublePivot.y * 0.5f / part.height);
        var piece = Sprite.Create(sprite.texture, rect, pivot, PixelsPerUnit, 0, SpriteMeshType.FullRect);
        piece.hideFlags = HideFlags.HideAndDontSave;
        tile = ScriptableObject.CreateInstance<Tile>();
        tile.hideFlags = HideFlags.HideAndDontSave;
        tile.sprite = piece;
        tile.flags = TileFlags.None;
        tile.colliderType = Tile.ColliderType.None;
        _pieces[key] = tile;
        return tile;
    }

    private void EnsureOutput()
    {
        if (_output) return;
        var child = transform.Find(ChildName);
        if (!child)
        {
            child = new GameObject(ChildName, typeof(Tilemap), typeof(TilemapRenderer)).transform;
            child.SetParent(transform, false);
        }
        child.gameObject.hideFlags = HideFlags.HideAndDontSave;
        _output = child.GetComponent<Tilemap>();
        _outputRenderer = child.GetComponent<TilemapRenderer>();
    }

    private void ApplyRenderer()
    {
        if (!_surfaceRenderer || _surfaceRenderer.gameObject != surface.gameObject) _surfaceRenderer = surface.GetComponent<TilemapRenderer>();
        _output.transform.SetPositionAndRotation(surface.transform.position, surface.transform.rotation);
        _output.gameObject.layer = gameObject.layer;
        _outputRenderer.sharedMaterial = material ? material : _surfaceRenderer.sharedMaterial;
        _outputRenderer.sortingLayerID = _surfaceRenderer.sortingLayerID;
        _outputRenderer.sortingOrder = _surfaceRenderer.sortingOrder + orderOffset;
    }

    private static void Release(UnityEngine.Object target)
    {
        if (!target) return;
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }
}
