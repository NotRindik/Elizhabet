using System;
using UnityEngine;
using UnityEngine.Tilemaps;

[ExecuteAlways]
[DisallowMultipleComponent]
[DefaultExecutionOrder(50)]
public class LightWalls : MonoBehaviour
{
    private const int Max = 3;

    private static readonly int[] MapIds = { Shader.PropertyToID("_WallA"), Shader.PropertyToID("_WallB"), Shader.PropertyToID("_WallC") };
    private static readonly int[] RectIds = { Shader.PropertyToID("_WallRectA"), Shader.PropertyToID("_WallRectB"), Shader.PropertyToID("_WallRectC") };

    [Tooltip("Стены, которые закрывают небо, до трёх штук. Луч светит только там, где дыра есть во всех сразу. Могут двигаться параллаксом")]
    [SerializeField] private Tilemap[] walls = { };

    private readonly Texture2D[] _maps = new Texture2D[Max];
    private readonly Vector4[] _rects = new Vector4[Max];
    private readonly Vector3[] _positions = new Vector3[Max];
    private bool _dirty = true;

    public int Version { get; private set; }

    private int Count => Mathf.Min(walls.Length, Max);

    private void OnEnable()
    {
        Tilemap.tilemapTileChanged += OnTilesChanged;
        _dirty = true;
        Refresh();
    }

    private void OnDisable()
    {
        Tilemap.tilemapTileChanged -= OnTilesChanged;
        for (int i = 0; i < Max; i++) Release(i);
        Version++;
    }

    private void OnValidate() => _dirty = true;

    private void LateUpdate() => Refresh();

    private void OnTilesChanged(Tilemap map, Tilemap.SyncTile[] tiles)
    {
        if (Array.IndexOf(walls, map) >= 0) _dirty = true;
    }

    public void Refresh()
    {
        bool moved = _dirty;
        for (int i = 0; i < Count && !moved; i++)
            moved = walls[i] && walls[i].transform.position != _positions[i];
        if (!moved) return;

        for (int i = 0; i < Max; i++)
        {
            bool used = i < Count && walls[i];
            if (!used)
            {
                Release(i);
                continue;
            }
            if (_dirty) Bake(i);
            Place(i);
        }
        _dirty = false;
        Version++;
    }

    public void Apply(MaterialPropertyBlock block)
    {
        for (int i = 0; i < Max; i++)
        {
            block.SetVector(RectIds[i], _maps[i] ? _rects[i] : Vector4.zero);
            block.SetTexture(MapIds[i], _maps[i] ? _maps[i] : Texture2D.blackTexture);
        }
    }

    private void Bake(int index)
    {
        Release(index);
        var bounds = walls[index].cellBounds;
        int width = bounds.size.x;
        int height = bounds.size.y;
        if (width == 0 || height == 0) return;

        var tiles = walls[index].GetTilesBlock(new BoundsInt(bounds.xMin, bounds.yMin, 0, width, height, 1));
        var map = new Texture2D(width, height, TextureFormat.R8, false, true)
        {
            name = "LightWall",
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var data = map.GetPixelData<byte>(0);
        for (int i = 0; i < tiles.Length; i++) data[i] = tiles[i] ? byte.MaxValue : (byte)0;
        map.Apply(false);
        _maps[index] = map;
    }

    private void Place(int index)
    {
        var wall = walls[index];
        var bounds = wall.cellBounds;
        Vector2 min = wall.CellToWorld(bounds.min);
        Vector2 max = wall.CellToWorld(bounds.max);
        var size = max - min;
        _positions[index] = wall.transform.position;
        _rects[index] = new Vector4(min.x, min.y, 1f / Mathf.Max(size.x, 0.001f), 1f / Mathf.Max(size.y, 0.001f));
    }

    private void Release(int index)
    {
        if (!_maps[index]) return;
        if (Application.isPlaying) Destroy(_maps[index]);
        else DestroyImmediate(_maps[index]);
        _maps[index] = null;
    }
}
