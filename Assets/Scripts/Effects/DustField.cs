using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class DustField : MonoBehaviour
{
    private static readonly int TexId = Shader.PropertyToID("_DustDisturbTex");
    private static readonly int RectId = Shader.PropertyToID("_DustFieldRect");
    private static readonly int MatrixId = Shader.PropertyToID("_StampMatrix");

    [SerializeField] private Vector2 size = new(64f, 16f);
    [SerializeField] private float pixelsPerUnit = 32f;
    [SerializeField] private int cellsPerUnit = 8;
    [SerializeField] private Shader stampShader;

    [Header("Puffs")]
    [SerializeField] private ParticleSystem puffPrefab;
    [SerializeField] private float puffsPerUnit = 5f;
    [SerializeField] private int maxPuffs = 10;
    [SerializeField] private Vector2 puffSpeed = new(0.9f, 1.3f);
    [SerializeField] private float puffHeight = 0.15f;

    private ParticleSystem _puffs;

    private RenderTexture _texture;
    private Material _material;
    private Mesh _mesh;
    private CommandBuffer _cmd;
    private float[] _cells = { };
    private int _cellsW;
    private int _cellsH;
    private readonly List<Vector3> _vertices = new();
    private readonly List<Color> _colors = new();
    private readonly List<int> _indices = new();

    public Rect Area => new((Vector2)transform.position - size * 0.5f, size);

    private void OnEnable()
    {
        if (!stampShader) stampShader = Shader.Find("Hidden/Eliza/DustStamp");
        var area = Area;
        int w = Mathf.Clamp(Mathf.CeilToInt(area.width * pixelsPerUnit), 1, 16384);
        int h = Mathf.Clamp(Mathf.CeilToInt(area.height * pixelsPerUnit), 1, 16384);
        _texture = new RenderTexture(w, h, 0, RenderTextureFormat.R8)
        {
            name = "DustDisturb",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false
        };
        _texture.Create();
        _material = new Material(stampShader) { hideFlags = HideFlags.HideAndDontSave };
        _mesh = new Mesh { name = "DustStamps", hideFlags = HideFlags.HideAndDontSave };
        _mesh.MarkDynamic();
        _cmd = new CommandBuffer { name = "DustStamps" };

        _cellsW = Mathf.Max(1, Mathf.CeilToInt(area.width * cellsPerUnit));
        _cellsH = Mathf.Max(1, Mathf.CeilToInt(area.height * cellsPerUnit));
        _cells = new float[_cellsW * _cellsH];

        _cmd.SetRenderTarget(_texture);
        _cmd.ClearRenderTarget(false, true, Color.clear);
        Graphics.ExecuteCommandBuffer(_cmd);
        _cmd.Clear();

        if (puffPrefab && !_puffs) _puffs = Instantiate(puffPrefab, transform);

        Shader.SetGlobalTexture(TexId, _texture);
        Shader.SetGlobalVector(RectId, new Vector4(area.xMin, area.yMin, 1f / area.width, 1f / area.height));
        Register();
    }

    private void Start()
    {
        Register();
        CoatProps();
    }

    private void CoatProps()
    {
        foreach (var r in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
        {
            var m = r.sharedMaterial;
            if (!m || !m.IsKeywordEnabled("_DUST_ON") || !m.HasFloat("_DustTracks") || m.GetFloat("_DustTracks") > 0.5f) continue;
            var entity = r.GetComponentInParent<AbstractEntity>();
            var owner = entity ? entity.gameObject : r.gameObject;
            if (!owner.GetComponentInParent<DustCoat>()) owner.AddComponent<DustCoat>();
        }
    }

    private void Register()
    {
        if (ContextManager.Instance)
            ContextManager.Instance.RegisterDustField(this);
    }

    private void OnDisable()
    {
        if (ContextManager.Instance && ContextManager.Instance.DustField == this)
            ContextManager.Instance.RegisterDustField(null);
        Shader.SetGlobalVector(RectId, Vector4.zero);
        _cmd?.Release();
        _cmd = null;
        if (_texture) _texture.Release();
        Destroy(_texture);
        Destroy(_material);
        Destroy(_mesh);
        _vertices.Clear();
        _colors.Clear();
        _indices.Clear();
    }

    public float Stamp(Vector2 center, Vector2 stampSize, float strength)
    {
        if (!_texture || strength <= 0f) return 0f;
        var half = stampSize * 0.5f;
        var min = center - half;
        var max = center + half;

        int start = _vertices.Count;
        var color = new Color(strength, strength, strength, strength);
        _vertices.Add(new Vector3(min.x, min.y));
        _vertices.Add(new Vector3(min.x, max.y));
        _vertices.Add(new Vector3(max.x, max.y));
        _vertices.Add(new Vector3(max.x, min.y));
        for (int i = 0; i < 4; i++) _colors.Add(color);
        _indices.Add(start);
        _indices.Add(start + 1);
        _indices.Add(start + 2);
        _indices.Add(start);
        _indices.Add(start + 2);
        _indices.Add(start + 3);

        return StampCells(min, max, strength);
    }

    public void Puff(Vector2 point, float width, float amount)
    {
        if (!_puffs || amount <= 0f) return;
        int count = Mathf.Clamp(Mathf.CeilToInt(width * puffsPerUnit * amount), 1, maxPuffs);
        var emit = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            float side = Random.Range(-0.5f, 0.5f);
            emit.position = new Vector3(point.x + side * width, point.y + Random.Range(0f, puffHeight), 0f);
            emit.velocity = new Vector3(side * 2f * puffSpeed.x + Random.Range(-0.15f, 0.15f), Random.Range(0.3f, 1f) * puffSpeed.y, 0f) * (0.5f + amount);
            _puffs.Emit(emit, 1);
        }
    }

    private float StampCells(Vector2 min, Vector2 max, float strength)
    {
        var area = Area;
        int x0 = Mathf.Clamp(Mathf.FloorToInt((min.x - area.xMin) * cellsPerUnit), 0, _cellsW - 1);
        int x1 = Mathf.Clamp(Mathf.CeilToInt((max.x - area.xMin) * cellsPerUnit) - 1, 0, _cellsW - 1);
        int y0 = Mathf.Clamp(Mathf.FloorToInt((min.y - area.yMin) * cellsPerUnit), 0, _cellsH - 1);
        int y1 = Mathf.Clamp(Mathf.CeilToInt((max.y - area.yMin) * cellsPerUnit) - 1, 0, _cellsH - 1);
        if (max.x < area.xMin || min.x > area.xMax || max.y < area.yMin || min.y > area.yMax) return 0f;

        float removed = 0f;
        int count = 0;
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            int i = y * _cellsW + x;
            float old = _cells[i];
            float next = Mathf.Min(1f, old + strength);
            removed += next - old;
            _cells[i] = next;
            count++;
        }
        return count > 0 ? removed / count : 0f;
    }

    private void LateUpdate()
    {
        if (_vertices.Count == 0 || !_texture) return;

        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        _mesh.SetColors(_colors);
        _mesh.SetTriangles(_indices, 0);
        _vertices.Clear();
        _colors.Clear();
        _indices.Clear();

        var area = Area;
        var projection = Matrix4x4.Ortho(area.xMin, area.xMax, area.yMin, area.yMax, -1f, 1f);
        _material.SetMatrix(MatrixId, GL.GetGPUProjectionMatrix(projection, true));

        _cmd.Clear();
        _cmd.SetRenderTarget(_texture);
        _cmd.DrawMesh(_mesh, Matrix4x4.identity, _material, 0, 0);
        Graphics.ExecuteCommandBuffer(_cmd);
    }

    private void OnDrawGizmosSelected()
    {
        var area = Area;
        Gizmos.color = new Color(0.8f, 0.7f, 0.5f, 1f);
        Gizmos.DrawWireCube(area.center, area.size);
    }
}
