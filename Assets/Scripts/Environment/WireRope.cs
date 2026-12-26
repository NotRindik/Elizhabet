using System;
using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class WireRope : MonoBehaviour
{
    [Header("Anchors")]
    public Transform start;
    public Transform end;
    [Min(1f)] public float slack = 1.08f;
    [Tooltip("Длина, если end не задан. 0 — восемь звеньев")]
    [Min(0f)] public float freeLength;

    [Header("Sprites")]
    public Sprite mount;
    public Sprite bareWires;
    [Min(0)] public int bareCount = 1;
    public Sprite sleeve;
    public Sprite body;
    public Sprite endMount;
    public Sprite tornWires;

    [Header("Sprite variants (random, one texture)")]
    public Sprite[] mountVariants = { };
    public Sprite[] bodyVariants = { };
    public Sprite[] endMountVariants = { };
    public int variantSeed;

    [Header("Render")]
    public Material material;
    public string sortingLayer = "Default";
    public int sortingOrder;
    public float overlap = 0.02f;

    [Header("Simulation")]
    public float gravity = 9f;
    [Range(0f, 1f)] public float damping = 0.02f;
    [Min(1)] public int iterations = 16;
    public float wind = 0.15f;
    public float windSpeed = 0.7f;
    public float windDirection = 0f;
    [Tooltip("Насколько провод толкают Элиза и удары (FxForceManager). 0 — не реагирует")]
    [Min(0f)] public float reaction;
    [Tooltip("Не считать, пока провод за кадром")]
    public bool sleepOffscreen;

    [Header("Break")]
    [Range(0f, 1f)] public float defaultBreak = 0.6f;
    [Min(0)] public int minInsulation = 2;

    private static readonly int MainTex = Shader.PropertyToID("_MainTex");

    private readonly List<Vector2> _pos = new();
    private readonly List<Vector2> _prev = new();
    private readonly List<Sprite> _sprites = new();
    private readonly List<Link> _kinds = new();
    private readonly List<bool> _flip = new();
    private readonly List<Vector3> _verts = new();
    private readonly List<Vector2> _uvs = new();
    private readonly List<Color32> _colors = new();
    private readonly List<int> _tris = new();
    private float _segment;
    private int _broken = -1;
    private Mesh _mesh;
    private MeshRenderer _renderer;
    private MaterialPropertyBlock _block;
    private int _shape;

    public bool IsBroken => _broken >= 0;
    public IReadOnlyList<Vector2> Points => _pos;

    private int LinkCount => _sprites.Count;

    private enum Link { None, Mount, Bare, Sleeve, Body, EndMount, Torn }

    private float SegmentLength
    {
        get
        {
            var s = body ? body : bodyVariants is { Length: > 0 } && bodyVariants[0] ? bodyVariants[0] : mount;
            return s ? s.rect.height / s.pixelsPerUnit : 0.25f;
        }
    }

    private void OnEnable()
    {
        _renderer = GetComponent<MeshRenderer>();
        if (!_mesh)
        {
            _mesh = new Mesh { name = "Wire", hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
        }
        GetComponent<MeshFilter>().sharedMesh = _mesh;
        Build();
    }

    private void OnDisable()
    {
        if (!_mesh) return;
        if (Application.isPlaying) Destroy(_mesh);
        else DestroyImmediate(_mesh);
        _mesh = null;
    }

    public void Build()
    {
        if (!start || !_mesh) return;
        _shape = Shape();
        _segment = SegmentLength;
        Vector2 a = start.position;
        Vector2 b = end ? (Vector2)end.position : a + Vector2.down * (freeLength > 0f ? freeLength : _segment * 8f);
        float length = Vector2.Distance(a, b) * (end || freeLength <= 0f ? slack : 1f);
        int count = Mathf.Max(2, Mathf.RoundToInt(length / _segment));
        if (end) _segment = length / count;

        _pos.Clear();
        _prev.Clear();
        for (int i = 0; i <= count; i++)
        {
            var p = Vector2.Lerp(a, b, i / (float)count);
            _pos.Add(p);
            _prev.Add(p);
        }

        _sprites.Clear();
        _kinds.Clear();
        _flip.Clear();
        for (int i = 0; i < count; i++)
        {
            _sprites.Add(null);
            _kinds.Add(Link.None);
            _flip.Add(false);
        }

        if (_broken >= count - 1) _broken = -1;
        ApplyRenderer();
        AssignSprites();
        for (int i = 0; i < iterations * 4; i++) Step(1f / 60f, 0f);
        Render();
    }

    private int Shape()
    {
        var hash = new HashCode();
        hash.Add(start.position);
        hash.Add(end ? end.position : Vector3.zero);
        hash.Add(end);
        hash.Add(transform.localToWorldMatrix);
        hash.Add(slack);
        hash.Add(freeLength);
        hash.Add(bareCount);
        hash.Add(variantSeed);
        hash.Add(material);
        hash.Add(sortingLayer);
        hash.Add(sortingOrder);
        hash.Add(overlap);
        hash.Add(gravity);
        hash.Add(damping);
        hash.Add(iterations);
        hash.Add(wind);
        hash.Add(windSpeed);
        hash.Add(windDirection);
        hash.Add(minInsulation);
        hash.Add(_broken);
        foreach (var sprite in new[] { mount, bareWires, sleeve, body, endMount, tornWires }) hash.Add(sprite);
        foreach (var variants in new[] { mountVariants, bodyVariants, endMountVariants })
        {
            hash.Add(variants?.Length ?? 0);
            if (variants == null) continue;
            foreach (var sprite in variants) hash.Add(sprite);
        }
        return hash.ToHashCode();
    }

    private void ApplyRenderer()
    {
        if (material) _renderer.sharedMaterial = material;
        _renderer.sortingLayerName = sortingLayer;
        _renderer.sortingOrder = sortingOrder;
        var any = body ? body : bodyVariants is { Length: > 0 } && bodyVariants[0] ? bodyVariants[0] : mount;
        var tex = any ? any.texture : null;
        if (!tex) return;
        _block ??= new MaterialPropertyBlock();
        _renderer.GetPropertyBlock(_block);
        _block.SetTexture(MainTex, tex);
        _renderer.SetPropertyBlock(_block);
    }

    private void Update()
    {
        if (!start || !_mesh) return;
        if (!Application.isPlaying)
        {
            if (_shape != Shape()) Build();
            return;
        }
        if (_pos.Count == 0 || sleepOffscreen && !_renderer.isVisible) return;
        Step(Mathf.Min(Time.deltaTime, 1f / 30f), Time.time);
        Render();
    }

    private void Step(float dt, float time)
    {
        int last = _pos.Count - 1;
        var g = new Vector2(windDirection + Mathf.Sin(time * windSpeed) * wind, -gravity) * (dt * dt);
        var forces = reaction > 0f && ContextManager.Instance ? ContextManager.Instance.FxForces : null;
        for (int i = 0; i <= last; i++)
        {
            var p = _pos[i];
            var v = (p - _prev[i]) * (1f - damping);
            if (forces) v += forces.Sample(p) * (reaction * dt * dt);
            _prev[i] = p;
            _pos[i] = p + v + g;
        }

        bool pinned = end;
        Vector2 from = start.position;
        Vector2 to = pinned ? end.position : from;
        for (int k = 0; k < iterations; k++)
        {
            _pos[0] = from;
            if (pinned) _pos[last] = to;
            for (int i = 0; i < last; i++)
            {
                if (i == _broken) continue;
                var d = _pos[i + 1] - _pos[i];
                float len = d.magnitude;
                if (len < 1e-5f) continue;
                var fix = d * ((len - _segment) / len * 0.5f);
                bool pinA = i == 0;
                bool pinB = i + 1 == last && pinned;
                if (pinA && pinB) continue;
                if (pinA) _pos[i + 1] -= fix * 2f;
                else if (pinB) _pos[i] += fix * 2f;
                else
                {
                    _pos[i] += fix;
                    _pos[i + 1] -= fix;
                }
            }
        }

        _pos[0] = from;
        if (pinned) _pos[last] = to;
    }

    private void Render()
    {
        _verts.Clear();
        _uvs.Clear();
        _colors.Clear();
        _tris.Clear();
        var white = new Color32(255, 255, 255, 255);
        for (int i = 0; i < LinkCount; i++)
        {
            var sprite = _sprites[i];
            if (!sprite || i == _broken) continue;
            var a = _pos[i];
            var b = _pos[i + 1];
            var up = a - b;
            float len = up.magnitude;
            up = len < 1e-5f ? Vector2.up : up / len;
            var right = new Vector2(up.y, -up.x);
            var mid = (a + b) * 0.5f;
            float half = (len + overlap) * 0.5f;
            float w = sprite.rect.width / sprite.pixelsPerUnit * 0.5f;

            var tex = sprite.texture;
            var r = sprite.textureRect;
            float u0 = r.xMin / tex.width, u1 = r.xMax / tex.width;
            float v0 = r.yMin / tex.height, v1 = r.yMax / tex.height;
            if (_flip[i]) (v0, v1) = (v1, v0);

            int s = _verts.Count;
            _verts.Add(Local(mid - right * w - up * half));
            _verts.Add(Local(mid + right * w - up * half));
            _verts.Add(Local(mid + right * w + up * half));
            _verts.Add(Local(mid - right * w + up * half));
            _uvs.Add(new Vector2(u0, v0));
            _uvs.Add(new Vector2(u1, v0));
            _uvs.Add(new Vector2(u1, v1));
            _uvs.Add(new Vector2(u0, v1));
            for (int c = 0; c < 4; c++) _colors.Add(white);
            _tris.Add(s); _tris.Add(s + 2); _tris.Add(s + 1);
            _tris.Add(s); _tris.Add(s + 3); _tris.Add(s + 2);
        }

        _mesh.Clear();
        _mesh.SetVertices(_verts);
        _mesh.SetUVs(0, _uvs);
        _mesh.SetColors(_colors);
        _mesh.SetTriangles(_tris, 0);
        _mesh.RecalculateBounds();
    }

    private Vector3 Local(Vector2 world) => transform.InverseTransformPoint(new Vector3(world.x, world.y, transform.position.z));

    private void AssignSprites()
    {
        int n = LinkCount;
        for (int i = 0; i < n; i++)
        {
            _flip[i] = false;
            Set(i, KindFor(i, n));
        }

        if (!IsBroken) return;
        SetTorn(_broken - 1, _broken - 2, true);
        SetTorn(_broken + 1, _broken + 2, false);
    }

    private void SetTorn(int tip, int next, bool hangsDown)
    {
        if (tip >= 0 && tip < LinkCount && tornWires)
        {
            Set(tip, Link.Torn);
            _flip[tip] = hangsDown;
        }
        if (next < 0 || next >= LinkCount) return;

        int dir = next > tip ? 1 : -1;
        int bodies = 0;
        for (int i = next; i >= 0 && i < LinkCount && (_kinds[i] == Link.Body || _kinds[i] == Link.Sleeve); i += dir)
            if (_kinds[i] == Link.Body) bodies++;

        if (bodies < minInsulation && bareWires)
        {
            for (int i = next; i >= 0 && i < LinkCount && (_kinds[i] == Link.Body || _kinds[i] == Link.Sleeve); i += dir)
            {
                Set(i, Link.Bare);
                _flip[i] = false;
            }
            return;
        }

        if (sleeve && _kinds[next] == Link.Body)
        {
            Set(next, Link.Sleeve);
            _flip[next] = hangsDown;
        }
    }

    private void Set(int i, Link kind)
    {
        _kinds[i] = kind;
        _sprites[i] = SpriteOf(kind, i);
    }

    private Sprite SpriteOf(Link kind, int i) => kind switch
    {
        Link.Mount => Pick(mountVariants, mount, i),
        Link.Bare => bareWires,
        Link.Sleeve => sleeve,
        Link.Body => Pick(bodyVariants, body, i),
        Link.EndMount => Pick(endMountVariants, endMount, i),
        Link.Torn => tornWires,
        _ => null
    };

    private Sprite Pick(Sprite[] variants, Sprite fallback, int i)
    {
        if (variants == null || variants.Length == 0)
            return fallback;
        uint h = (uint)(i * 73856093) ^ (uint)(variantSeed * 19349663) ^ 0x9E3779B9u;
        h ^= h >> 16;
        h *= 0x85EBCA6Bu;
        h ^= h >> 13;
        var s = variants[h % (uint)variants.Length];
        return s ? s : fallback;
    }

    private Link KindFor(int i, int n)
    {
        bool hasMount = mount || mountVariants is { Length: > 0 };
        bool hasEnd = endMount || endMountVariants is { Length: > 0 };
        if (i == 0 && hasMount) return Link.Mount;
        if (i == n - 1 && end && hasEnd) return Link.EndMount;
        int offset = hasMount ? 1 : 0;
        if (i - offset < bareCount && bareWires) return Link.Bare;
        if (i - offset == bareCount && sleeve) return Link.Sleeve;
        return Link.Body;
    }

    public void Break() => BreakFraction(defaultBreak);

    public void BreakFraction(float t) => BreakLink(Mathf.Clamp(Mathf.RoundToInt(t * (LinkCount - 1)), 1, LinkCount - 2));

    public void BreakAt(Vector2 worldPoint)
    {
        int best = 1;
        float bestD = float.MaxValue;
        for (int i = 1; i < LinkCount - 1; i++)
        {
            float d = ((_pos[i] + _pos[i + 1]) * 0.5f - worldPoint).sqrMagnitude;
            if (d < bestD)
            {
                bestD = d;
                best = i;
            }
        }
        BreakLink(best);
    }

    public void BreakLink(int index)
    {
        if (IsBroken || index < 1 || index >= LinkCount - 1) return;
        _broken = index;
        AssignSprites();
        Kick(_pos[index], Vector2.down * 2f, 1f);
    }

    public void Kick(Vector2 worldPoint, Vector2 velocity, float radius)
    {
        float dt = 1f / 60f;
        for (int i = 1; i < _pos.Count; i++)
        {
            float d = Vector2.Distance(_pos[i], worldPoint);
            if (d > radius) continue;
            _prev[i] -= velocity * (dt * (1f - d / radius));
        }
    }

    private void OnDrawGizmosSelected()
    {
        if (!start) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(start.position, 0.08f);
        if (end) Gizmos.DrawWireSphere(end.position, 0.08f);
    }
}
