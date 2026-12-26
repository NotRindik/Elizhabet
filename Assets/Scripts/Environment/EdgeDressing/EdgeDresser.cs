using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

[ExecuteAlways]
[DisallowMultipleComponent]
[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(Tilemap), typeof(TilemapRenderer))]
public class EdgeDresser : MonoBehaviour
{
    private const string ChildName = "__EdgeDressing";

    private static readonly int SwayTexId = Shader.PropertyToID("_SwayTex");

    private static readonly EdgeSide[] Sides = { EdgeSide.Top, EdgeSide.Bottom, EdgeSide.Left, EdgeSide.Right };

    [SerializeField] private EdgeSet set;
    [SerializeField] private int seed = 1;
    [Tooltip("Сила там, где кистью ещё не рисовали")]
    [SerializeField, Range(0f, 1f)] private float baseStrength = 1f;
    [SerializeField] private Color tint = Color.white;
    [Tooltip("Порядок относительно самого тайлмапа")]
    [SerializeField] private int orderOffset = 1;
    [Tooltip("Эти тайлы не обвешиваются и считаются пустотой: трубы, решётки")]
    [SerializeField] private TileBase[] ignoredTiles = { };
    [SerializeField, HideInInspector] private EdgeStrength strength = new();

    private readonly Dictionary<Sprite, Tile> _tiles = new();
    private readonly List<TileChangeData> _changes = new();
    private Tilemap _source;
    private TilemapRenderer _sourceRenderer;
    private Tilemap _output;
    private TilemapRenderer _outputRenderer;
    private readonly TilemapSolid _solid = new();
    private SwayAtlas _atlas;
    private MaterialPropertyBlock _block;
    private bool _dirty;
    private bool _solidDirty = true;
    private bool _atlasDirty = true;

    public Tilemap Source => _source ? _source : _source = GetComponent<Tilemap>();
    public float BaseStrength => baseStrength;
    public EdgeStrength Strength => strength;
    public int Count => _changes.Count;

    private void OnEnable()
    {
        EdgeSet.Changed += OnSetChanged;
        Tilemap.tilemapTileChanged += OnTilesChanged;
        _solidDirty = true;
        Rebuild();
    }

    private void OnDisable()
    {
        EdgeSet.Changed -= OnSetChanged;
        Tilemap.tilemapTileChanged -= OnTilesChanged;
        if (_outputRenderer) _outputRenderer.enabled = false;
    }

    private void OnDestroy()
    {
        ReleaseTiles();
        if (_output) Release(_output.gameObject);
    }

    private void OnValidate()
    {
        strength.Refresh();
        _solidDirty = true;
        _atlasDirty = true;
        MarkDirty();
    }

    private void LateUpdate()
    {
        if (_dirty || _outputRenderer.enabled != _sourceRenderer.enabled) Rebuild();
    }

    private void OnSetChanged(EdgeSet changed)
    {
        if (changed != set) return;
        _atlasDirty = true;
        MarkDirty();
    }

    private void OnTilesChanged(Tilemap map, Tilemap.SyncTile[] tiles)
    {
        if (map != Source) return;
        _solidDirty = true;
        MarkDirty();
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
        EnsureOutput();
        _output.ClearAllTiles();
        _changes.Clear();
        if (_atlasDirty) BuildAtlas();
        ApplyRenderer();
        if (!set) return;

        if (_solidDirty)
        {
            _solidDirty = false;
            _solid.Read(Source, ignoredTiles);
        }
        for (int y = 0; y < _solid.Height; y++)
        for (int x = 0; x < _solid.Width; x++)
        {
            if (!_solid.Has(x, y)) continue;
            for (int s = 0; s < Sides.Length; s++)
                if (Exposed(x, y, Sides[s]))
                    Dress(x + _solid.Bounds.xMin, y + _solid.Bounds.yMin, s);
        }
        _output.SetTiles(_changes.ToArray(), true);
    }

    public bool IsEdge(Vector2Int cell, EdgeSide side)
    {
        int x = cell.x - _solid.Bounds.xMin;
        int y = cell.y - _solid.Bounds.yMin;
        return _solid.Has(x, y) && Exposed(x, y, side);
    }

    private void Dress(int x, int y, int sideIndex)
    {
        var side = Sides[sideIndex];
        float power = strength.Get(x, y, baseStrength);
        if (power <= 0f) return;

        bool horizontal = side is EdgeSide.Top or EdgeSide.Bottom;
        for (int i = 0; i < set.layers.Count; i++)
        {
            var layer = set.layers[i];
            if ((layer.sides & side) == 0 || layer.sprites.Length == 0) continue;
            int salt = seed * 31 + i * 7 + sideIndex;
            if (!WinsSpacing(x, y, salt, layer.spacing, horizontal)) continue;

            float chance = layer.density * power * Mathf.Lerp(1f, Patch(x, y, salt, layer.patchSize), layer.patchiness);
            if (Hash(x, y, salt + 101) >= chance) continue;

            var sprite = layer.sprites[(int)(Hash(x, y, salt + 211) * layer.sprites.Length)];
            if (!sprite) continue;
            _changes.Add(new TileChangeData
            {
                position = new Vector3Int(x, y, i * Sides.Length + sideIndex),
                tile = TileFor(sprite),
                color = layer.tint.Evaluate(Hash(x, y, salt + 307)),
                transform = Placement(layer, side, sprite, x, y, salt)
            });
        }
    }

    private Matrix4x4 Placement(EdgeLayer layer, EdgeSide side, Sprite sprite, int x, int y, int salt)
    {
        float pixel = 1f / sprite.pixelsPerUnit;
        Vector2 half = (Vector2)Source.layoutGrid.cellSize * 0.5f;
        float outward = Mathf.RoundToInt(Mathf.Lerp(layer.shift.x, layer.shift.y, Hash(x, y, salt + 401))) * pixel;
        float along = Mathf.RoundToInt(Mathf.Lerp(-layer.jitter, layer.jitter, Hash(x, y, salt + 503))) * pixel;
        float flip = layer.mirror && Hash(x, y, salt + 601) < 0.5f ? -1f : 1f;

        return side switch
        {
            EdgeSide.Top => Matrix4x4.TRS(new Vector3(along, half.y + outward), Quaternion.identity, new Vector3(flip, 1f, 1f)),
            EdgeSide.Bottom => Matrix4x4.TRS(new Vector3(along, -half.y - outward), Quaternion.identity, new Vector3(flip, 1f, 1f)),
            EdgeSide.Left => Matrix4x4.TRS(new Vector3(-half.x - outward, along), Quaternion.identity, new Vector3(-1f, flip, 1f)),
            _ => Matrix4x4.TRS(new Vector3(half.x + outward, along), Quaternion.identity, new Vector3(1f, flip, 1f))
        };
    }

    private bool Exposed(int x, int y, EdgeSide side) => side switch
    {
        EdgeSide.Top => !_solid.Has(x, y + 1),
        EdgeSide.Bottom => !_solid.Has(x, y - 1),
        EdgeSide.Left => !_solid.Has(x - 1, y),
        _ => !_solid.Has(x + 1, y)
    };

    private void EnsureOutput()
    {
        if (!_output)
        {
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
        if (!_sourceRenderer) _sourceRenderer = GetComponent<TilemapRenderer>();
    }

    private void ApplyRenderer()
    {
        _output.gameObject.layer = gameObject.layer;
        _output.color = Source.color * tint;
        _outputRenderer.enabled = _sourceRenderer.enabled;
        _outputRenderer.sharedMaterial = _atlas != null ? set.swayMaterial : _sourceRenderer.sharedMaterial;
        _outputRenderer.sortingLayerID = _sourceRenderer.sortingLayerID;
        _outputRenderer.sortingOrder = _sourceRenderer.sortingOrder + orderOffset;
        if (_atlas == null) return;
        _block ??= new MaterialPropertyBlock();
        _outputRenderer.GetPropertyBlock(_block);
        _block.SetTexture(SwayTexId, _atlas.Map);
        _outputRenderer.SetPropertyBlock(_block);
    }

    private void BuildAtlas()
    {
        _atlasDirty = false;
        ReleaseTiles();
        if (set && set.Sways) _atlas = new SwayAtlas(set);
    }

    private void ReleaseTiles()
    {
        foreach (var tile in _tiles.Values) Release(tile);
        _tiles.Clear();
        _atlas?.Release();
        _atlas = null;
    }

    private Tile TileFor(Sprite sprite)
    {
        if (_tiles.TryGetValue(sprite, out var tile) && tile) return tile;
        tile = ScriptableObject.CreateInstance<Tile>();
        tile.hideFlags = HideFlags.HideAndDontSave;
        tile.sprite = _atlas != null ? _atlas.Resolve(sprite) : sprite;
        tile.flags = TileFlags.None;
        tile.colliderType = Tile.ColliderType.None;
        _tiles[sprite] = tile;
        return tile;
    }

    private static void Release(Object target)
    {
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }

    private static bool WinsSpacing(int x, int y, int salt, int spacing, bool horizontal)
    {
        float own = Hash(x, y, salt);
        for (int i = 1; i <= spacing; i++)
        {
            int dx = horizontal ? i : 0;
            int dy = horizontal ? 0 : i;
            if (Hash(x + dx, y + dy, salt) >= own || Hash(x - dx, y - dy, salt) > own) return false;
        }
        return true;
    }

    private static float Patch(int x, int y, int salt, float size)
    {
        float noise = Mathf.PerlinNoise((x + salt * 17.3f) / size + 1000f, (y + salt * 9.7f) / size + 1000f);
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.65f, noise));
    }

    private static float Hash(int x, int y, int salt)
    {
        unchecked
        {
            uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(salt * 83492791);
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;
            h *= 0xC2B2AE35u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }
}
