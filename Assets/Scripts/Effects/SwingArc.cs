using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(2000)]
public class SwingArc : MonoBehaviour
{
    private struct Point
    {
        public Vector2 inner;
        public Vector2 outer;
        public float born;
        public float along;
    }

    private const int ThrustParts = 10;

    private readonly List<Point> _points = new();
    private readonly List<Vector3> _vertices = new();
    private readonly List<Color> _colors = new();
    private readonly List<Vector4> _swing = new();
    private readonly List<Vector2> _extra = new();
    private readonly List<int> _triangles = new();
    private Mesh _mesh;
    private Material _material;
    private MeshRenderer _renderer;
    private Transform _anchor;
    private Vector2 _anchorLast;
    private Color _color;
    private float _life;
    private float _seed;
    private bool _thrust;

    public static SwingArc Create(int sortingOrder)
    {
        var arc = new GameObject("SwingArc").AddComponent<SwingArc>();
        DontDestroyOnLoad(arc.gameObject);
        arc._mesh = new Mesh { name = "SwingArc" };
        arc._mesh.MarkDynamic();
        arc.gameObject.AddComponent<MeshFilter>().sharedMesh = arc._mesh;
        arc._material = new Material(Resources.Load<Shader>("Shaders/HLSL/SwingArc"));
        arc._renderer = arc.gameObject.AddComponent<MeshRenderer>();
        arc._renderer.sharedMaterial = arc._material;
        arc._renderer.sortingOrder = sortingOrder;
        arc._renderer.enabled = false;
        return arc;
    }

    public void Begin(Transform anchor, Color color, float life, bool thrust)
    {
        _points.Clear();
        _anchor = anchor;
        _anchorLast = anchor ? anchor.position : Vector2.zero;
        _color = color;
        _life = Mathf.Max(0.02f, life);
        _thrust = thrust;
        _seed = Random.Range(1f, 90f);
    }

    public void Add(Vector2 inner, Vector2 outer, float age)
    {
        float along = _points.Count > 0 ? _points[^1].along + Vector2.Distance(_points[^1].outer, outer) : 0f;
        _points.Add(new Point { inner = inner, outer = outer, born = Time.time - age, along = along });
    }

    public void Finish()
    {
        if (!this)
            return;
        _anchor = null;
        Destroy(gameObject, _life + 0.1f);
    }

    private void LateUpdate()
    {
        FollowAnchor();
        _points.RemoveAll(point => Time.time - point.born >= _life);
        _renderer.enabled = _points.Count > 1;
        if (_points.Count < 2)
            return;

        _vertices.Clear();
        _colors.Clear();
        _swing.Clear();
        _extra.Clear();
        _triangles.Clear();
        if (_thrust)
            BuildThrust();
        else
            BuildArc();

        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        _mesh.SetColors(_colors);
        _mesh.SetUVs(0, _swing);
        _mesh.SetUVs(1, _extra);
        _mesh.SetTriangles(_triangles, 0);
    }

    private void FollowAnchor()
    {
        if (!_anchor)
            return;
        Vector2 position = _anchor.position;
        Vector2 moved = position - _anchorLast;
        _anchorLast = position;
        if (moved == Vector2.zero)
            return;
        for (int i = 0; i < _points.Count; i++)
        {
            var point = _points[i];
            point.inner += moved;
            point.outer += moved;
            _points[i] = point;
        }
    }

    private void BuildArc()
    {
        for (int i = 0; i < _points.Count; i++)
        {
            var point = _points[i];
            float order = i / (_points.Count - 1f);
            float age = (Time.time - point.born) / _life;
            float width = Mathf.SmoothStep(0f, 1f, order * 1.4f) * (1f - age * 0.6f);
            AddPair(Vector2.Lerp(point.outer, point.inner, width), point.outer, age, order, point.along, false);
        }
    }

    private void BuildThrust()
    {
        var far = _points[0];
        foreach (var point in _points)
            if (Vector2.Distance(point.inner, point.outer) + Reach(point) > Vector2.Distance(far.inner, far.outer) + Reach(far))
                far = point;

        float age = (Time.time - _points[^1].born) / _life;
        Vector2 direction = (far.outer - far.inner).normalized;
        Vector2 side = Vector2.Perpendicular(direction);
        float length = Vector2.Distance(far.inner, far.outer);
        Vector2 end = far.outer + direction * 0.25f;
        Vector2 start = far.outer - direction * length * Mathf.Lerp(0.75f, 0.1f, age);
        float size = Mathf.Clamp(length * 0.13f, 0.09f, 0.22f) * (1f - age * 0.7f);
        for (int i = 0; i <= ThrustParts; i++)
        {
            float t = i / (float)ThrustParts;
            float width = size * Mathf.Pow(t, 0.7f) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.7f, 1f, t)));
            Vector2 center = Vector2.Lerp(start, end, t);
            AddPair(center - side * width, center + side * width, age, 0.3f + t * 0.7f, t * length, true);
        }
    }

    private float Reach(in Point point) => Vector2.Dot(point.outer - _points[0].outer, (point.outer - point.inner).normalized);

    private void AddPair(Vector2 inner, Vector2 outer, float age, float order, float along, bool thrust)
    {
        int first = _vertices.Count;
        _vertices.Add(inner);
        _vertices.Add(outer);
        _colors.Add(_color);
        _colors.Add(_color);
        _swing.Add(new Vector4(age, 0f, order, along));
        _swing.Add(new Vector4(age, 1f, order, along));
        var extra = new Vector2(thrust ? 1f : 0f, _seed);
        _extra.Add(extra);
        _extra.Add(extra);
        if (first == 0)
            return;
        _triangles.Add(first - 2);
        _triangles.Add(first - 1);
        _triangles.Add(first);
        _triangles.Add(first);
        _triangles.Add(first - 1);
        _triangles.Add(first + 1);
    }

    private void OnDestroy()
    {
        Destroy(_mesh);
        Destroy(_material);
    }
}
