using UnityEngine;
using UnityEngine.Tilemaps;

public enum ShadeMode
{
    Depth,
    Contact
}

[ExecuteAlways]
[RequireComponent(typeof(Tilemap), typeof(TilemapRenderer))]
public class DepthShade : MonoBehaviour
{
    private const string ChildName = "__DepthShade";
    private const float MaxDistance = 64f;

    private static readonly int RectId = Shader.PropertyToID("_ShadeRect");
    private static readonly int ColorId = Shader.PropertyToID("_ShadeColor");
    private static readonly int ShapeId = Shader.PropertyToID("_ShadeShape");
    private static readonly int GrainId = Shader.PropertyToID("_ShadeGrain");
    private static readonly int InvertId = Shader.PropertyToID("_ShadeInvert");

    [Tooltip("Depth — сами тайлы темнеют вглубь. Contact — тень от тайлов на то, что за ними")]
    [SerializeField] private ShadeMode mode;
    [SerializeField] private Material material;
    [SerializeField] private Color color = new(0.05f, 0.04f, 0.07f, 1f);
    [Tooltip("Сколько клеток от края остаются нетронутыми")]
    [SerializeField, Range(0f, 16f)] private float start = 1.25f;
    [Tooltip("За сколько клеток темнеет полностью")]
    [SerializeField, Range(1f, 32f)] private float fade = 4.5f;
    [Tooltip("Количество тонов, между ними дизеринг")]
    [SerializeField, Range(1, 12)] private int steps = 4;
    [Tooltip("Насколько неровная граница, в клетках")]
    [SerializeField, Range(0f, 6f)] private float roughness = 1f;
    [Tooltip("Размер неровностей, в пикселях")]
    [SerializeField, Min(2f)] private float roughnessSize = 18f;
    [Tooltip("Порядок относительно самого тайлмапа")]
    [SerializeField] private int orderOffset = 1;
    [Tooltip("Эти тайлы считаются пустотой: трубы, решётки")]
    [SerializeField] private TileBase[] ignoredTiles = { };
    [Tooltip("Край, закрытый этим тайлмапом, не считается краем: передний план за пределами комнаты")]
    [SerializeField] private Tilemap coveredBy;
    [Tooltip("Для Contact: тень ложится только на тайлы этого тайлмапа")]
    [SerializeField] private Tilemap receiver;

    private readonly TilemapSolid _solid = new();
    private Tilemap _source;
    private TilemapRenderer _sourceRenderer;
    private SpriteRenderer _output;
    private Texture2D _texture;
    private Sprite _sprite;
    private MaterialPropertyBlock _block;
    private bool _dirty;
    private bool _shown;
    private bool _solidDirty = true;

    private void OnEnable()
    {
        Tilemap.tilemapTileChanged += OnTilesChanged;
        _solidDirty = true;
        Rebuild();
    }

    private void OnDisable()
    {
        Tilemap.tilemapTileChanged -= OnTilesChanged;
        if (_output) _output.enabled = false;
    }

    private void OnDestroy()
    {
        Release(_sprite);
        Release(_texture);
        if (_output) Release(_output.gameObject);
    }

    private void OnValidate()
    {
        _solidDirty = true;
        MarkDirty();
    }

    private void LateUpdate()
    {
        if (_dirty || _shown != _sourceRenderer.enabled) Rebuild();
    }

    private void OnTilesChanged(Tilemap map, Tilemap.SyncTile[] tiles)
    {
        if (map != _source && map != coveredBy && map != receiver) return;
        _solidDirty = true;
        MarkDirty();
    }

    private void MarkDirty()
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
        if (_solidDirty) Bake();
        _shown = _sourceRenderer.enabled;
        _output.enabled = _shown && material && _sprite;
        if (_output.enabled) ApplyRenderer();
    }

    private void Bake()
    {
        _solidDirty = false;
        _solid.Read(_source, ignoredTiles);
        if (coveredBy) _solid.Cover(coveredBy, ignoredTiles);
        Release(_sprite);
        _sprite = null;
        int width = _solid.Width;
        int height = _solid.Height;
        if (width == 0 || height == 0) return;

        if (!_texture || _texture.width != width || _texture.height != height)
        {
            Release(_texture);
            _texture = new Texture2D(width, height, TextureFormat.RHalf, false, true)
            {
                name = ChildName,
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
        }

        var distances = _solid.Distances(mode == ShadeMode.Contact);
        if (mode == ShadeMode.Contact && receiver) Mask(distances);
        var data = _texture.GetPixelData<ushort>(0);
        for (int i = 0; i < distances.Length; i++)
            data[i] = Mathf.FloatToHalf(Mathf.Min(distances[i], MaxDistance));
        _texture.Apply(false);

        float cell = _source.layoutGrid.cellSize.x;
        _sprite = Sprite.Create(_texture, new Rect(0, 0, width, height), Vector2.zero, 1f / cell, 0, SpriteMeshType.FullRect);
        _sprite.hideFlags = HideFlags.HideAndDontSave;
    }

    private void Mask(float[] distances)
    {
        var bounds = _solid.Bounds;
        for (int y = 0; y < bounds.size.y; y++)
        for (int x = 0; x < bounds.size.x; x++)
            if (!receiver.HasTile(new Vector3Int(bounds.xMin + x, bounds.yMin + y, 0)))
                distances[y * bounds.size.x + x] = MaxDistance;
    }

    private void EnsureOutput()
    {
        if (!_source) _source = GetComponent<Tilemap>();
        if (!_sourceRenderer) _sourceRenderer = GetComponent<TilemapRenderer>();
        if (_output) return;
        var child = FreeChild();
        if (!child)
        {
            child = new GameObject(ChildName, typeof(SpriteRenderer)).transform;
            child.SetParent(transform, false);
        }
        child.gameObject.hideFlags = HideFlags.HideAndDontSave;
        _output = child.GetComponent<SpriteRenderer>();
    }

    private Transform FreeChild()
    {
        var owners = GetComponents<DepthShade>();
        foreach (Transform child in transform)
            if (child.name == ChildName && !System.Array.Exists(owners, o => o._output && o._output.transform == child))
                return child;
        return null;
    }

    private void ApplyRenderer()
    {
        var bounds = _solid.Bounds;
        Vector2 cell = _source.layoutGrid.cellSize;
        var origin = Vector2.Scale(new Vector2(bounds.xMin, bounds.yMin), cell);
        var size = Vector2.Scale(new Vector2(bounds.size.x, bounds.size.y), cell);

        _output.gameObject.layer = gameObject.layer;
        _output.transform.localPosition = origin;
        _output.sprite = _sprite;
        _output.sharedMaterial = material;
        _output.sortingLayerID = _sourceRenderer.sortingLayerID;
        _output.sortingOrder = _sourceRenderer.sortingOrder + orderOffset;

        _block ??= new MaterialPropertyBlock();
        _output.GetPropertyBlock(_block);
        _block.SetVector(RectId, new Vector4(origin.x, origin.y, size.x, size.y));
        _block.SetColor(ColorId, color);
        _block.SetVector(ShapeId, new Vector4(start, fade, steps, roughness));
        _block.SetFloat(GrainId, roughnessSize);
        _block.SetFloat(InvertId, mode == ShadeMode.Contact ? 1f : 0f);
        _output.SetPropertyBlock(_block);
    }

    private static void Release(Object target)
    {
        if (!target) return;
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }
}
