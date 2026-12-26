using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

[ExecuteAlways]
[DisallowMultipleComponent]
[DefaultExecutionOrder(60)]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class LightBeam : MonoBehaviour
{
    private const float RayStep = 0.0625f;
    private const string GlowName = "__BeamGlow";

    private static readonly int OriginId = Shader.PropertyToID("_BeamOrigin");
    private static readonly int AxesId = Shader.PropertyToID("_BeamAxes");
    private static readonly int ShapeId = Shader.PropertyToID("_BeamShape");
    private static readonly int ColorId = Shader.PropertyToID("_BeamColor");

    [Header("Shape")]
    [Tooltip("Ширина окна или лампы, из которой идёт луч. Можно взять с запасом: лишнее обрежут стены из LightWalls")]
    [Min(0.1f)] public float width = 3f;
    [Tooltip("Наклон края окна в градусах. 0 — горизонтальный")]
    [Range(-180f, 180f)] public float edgeAngle;
    [Tooltip("Куда светит, в градусах. -90 — прямо вниз")]
    [Range(-180f, 180f)] public float direction = -60f;
    [Min(0.5f)] public float distance = 10f;
    [Tooltip("Насколько луч расширяется на каждый юнит длины")]
    [Range(0f, 1f)] public float spread = 0.06f;
    [Tooltip("Высота проёма вдоль луча: на этом отрезке ищется открытое небо и луч набирает силу")]
    [FormerlySerializedAs("fadeIn")]
    [Range(0.1f, 12f)] public float opening = 3f;

    [Header("Look")]
    public Color color = new(1f, 0.6f, 0.32f, 1f);
    [Tooltip("Яркость самого луча в воздухе")]
    [Range(0f, 1f)] public float strength = 0.3f;
    [Range(0.01f, 1f)] public float softness = 0.35f;

    [Header("Glow")]
    [Tooltip("Насколько луч освещает стены, пол, предметы и персонажей")]
    [Range(0f, 3f)] public float glow = 0.8f;
    [SerializeField] private Material glowMaterial;
    [SerializeField] private int glowOrder = 25;

    [Header("Hit")]
    [Tooltip("Обо что луч останавливается")]
    public LayerMask obstacles;
    [Tooltip("На сколько луч заходит в пол, чтобы осветить его край")]
    [Range(0f, 1f)] public float overshoot = 0.2f;

    private readonly List<Vector3> _vertices = new();
    private readonly List<int> _triangles = new();
    private Mesh _mesh;
    private MeshRenderer _renderer;
    private MeshRenderer _glowRenderer;
    private LightWalls _walls;
    private MaterialPropertyBlock _block;
    private bool _dirty;
    private int _version;

    public Vector2 Edge => Direction(edgeAngle);
    public Vector2 Forward => Direction(direction);

    private void OnEnable()
    {
        _renderer = GetComponent<MeshRenderer>();
        if (!_mesh)
        {
            _mesh = new Mesh { name = "Beam", hideFlags = HideFlags.HideAndDontSave };
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }
        _walls = GetComponentInParent<LightWalls>();
        _renderer.enabled = true;
        EnsureGlow();
        _dirty = true;
        if (!Application.isPlaying) Rebuild();
    }

    private void OnDisable()
    {
        _renderer.enabled = false;
        if (_glowRenderer) _glowRenderer.enabled = false;
    }

    private void OnDestroy()
    {
        Release(_mesh);
        if (_glowRenderer) Release(_glowRenderer.gameObject);
    }

    private void OnTransformParentChanged()
    {
        _walls = GetComponentInParent<LightWalls>();
        _dirty = true;
    }

    private void OnValidate() => _dirty = true;

    private void LateUpdate()
    {
        if (_dirty || transform.hasChanged) Rebuild();
        else if (_walls && _walls.Version != _version) ApplyLook();
    }

    public void Rebuild()
    {
        if (!_mesh) return;
        _dirty = false;
        transform.rotation = Quaternion.identity;
        transform.hasChanged = false;
        Vector2 origin = transform.position;
        var edge = Edge;
        var forward = Forward;
        _mesh.Clear();
        if (Mathf.Abs(edge.x * forward.y - edge.y * forward.x) < 0.05f) return;

        int strips = Mathf.Max(1, Mathf.CeilToInt((width + distance * spread * 2f) / RayStep));
        _vertices.Clear();
        _triangles.Clear();
        for (int i = 0; i <= strips; i++)
        {
            float side = i * 2f / strips - 1f;
            var start = origin + edge * (side * width * 0.5f);
            var ray = forward + edge * (side * spread);
            int v = _vertices.Count;
            _vertices.Add(Local(start));
            _vertices.Add(Local(start + ray * Reach(start, ray)));
            if (i == 0) continue;
            _triangles.Add(v - 2);
            _triangles.Add(v);
            _triangles.Add(v - 1);
            _triangles.Add(v - 1);
            _triangles.Add(v);
            _triangles.Add(v + 1);
        }
        _mesh.SetVertices(_vertices);
        _mesh.SetTriangles(_triangles, 0);
        _mesh.RecalculateBounds();
        ApplyLook();
    }

    private float Reach(Vector2 start, Vector2 ray)
    {
        float unit = ray.magnitude;
        var hit = Physics2D.Raycast(start, ray, distance * unit, obstacles);
        return hit ? Mathf.Min(hit.distance / unit + overshoot, distance) : distance;
    }

    private void ApplyLook()
    {
        Vector2 origin = transform.position;
        var edge = Edge;
        var forward = Forward;
        _block ??= new MaterialPropertyBlock();
        _block.SetVector(OriginId, new Vector4(origin.x, origin.y, width * 0.5f, spread));
        _block.SetVector(AxesId, new Vector4(edge.x, edge.y, forward.x, forward.y));
        _block.SetColor(ColorId, color);
        if (_walls)
        {
            _version = _walls.Version;
            _walls.Apply(_block);
        }
        _block.SetVector(ShapeId, new Vector4(distance, strength, softness, opening));
        _renderer.SetPropertyBlock(_block);

        EnsureGlow();
        _glowRenderer.enabled = glowMaterial && glow > 0f;
        _glowRenderer.sharedMaterial = glowMaterial;
        _glowRenderer.sortingLayerID = _renderer.sortingLayerID;
        _glowRenderer.sortingOrder = glowOrder;
        _block.SetVector(ShapeId, new Vector4(distance, glow, softness, opening));
        _glowRenderer.SetPropertyBlock(_block);
    }

    private void EnsureGlow()
    {
        if (!_glowRenderer)
        {
            var child = transform.Find(GlowName);
            if (!child)
            {
                child = new GameObject(GlowName, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                child.SetParent(transform, false);
            }
            child.gameObject.hideFlags = HideFlags.HideAndDontSave;
            _glowRenderer = child.GetComponent<MeshRenderer>();
        }
        _glowRenderer.GetComponent<MeshFilter>().sharedMesh = _mesh;
    }

    private Vector3 Local(Vector2 world)
    {
        return transform.InverseTransformPoint(new Vector3(world.x, world.y, transform.position.z));
    }

    private static Vector2 Direction(float degrees)
    {
        return new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));
    }

    private static void Release(Object target)
    {
        if (!target) return;
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }
}
