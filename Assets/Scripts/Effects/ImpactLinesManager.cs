using System;
using System.Collections.Generic;
using Systems;
using UnityEngine;
using Random = UnityEngine.Random;

public class ImpactLinesManager : MonoBehaviour
{
    public enum Shape
    {
        Hit,
        Crit,
        Hurt,
        Chips
    }

    [Serializable]
    public struct Flash
    {
        public Shape shape;
        public Color color;
        [Min(0f)] public float size;
        [Min(0.02f)] public float duration;
    }

    private struct Spark
    {
        public Flash flash;
        public Vector2 position;
        public float angle;
        public float seed;
        public int pattern;
        public float born;
    }

    [SerializeField] private Flash enemyHit = new() { shape = Shape.Hit, color = new Color(1f, 0.78f, 0.45f), size = 0.85f, duration = 0.18f };
    [SerializeField] private Flash crit = new() { shape = Shape.Crit, color = new Color(1f, 0.72f, 0.18f), size = 1.25f, duration = 0.26f };
    [SerializeField] private Flash finisher = new() { shape = Shape.Crit, color = new Color(0.55f, 0.85f, 1f), size = 1.15f, duration = 0.24f };
    [SerializeField] private Flash playerHit = new() { shape = Shape.Hurt, color = new Color(1f, 0.93f, 0.95f), size = 5f, duration = 0.34f };
    [SerializeField] private Flash obstacleHit = new() { shape = Shape.Chips, color = new Color(0.85f, 0.72f, 0.55f), size = 0.6f, duration = 0.16f };
    [Tooltip("Сколько раз в секунду меняется картинка вспышки")]
    [SerializeField, Range(8f, 60f)] private float frameRate = 30f;
    [SerializeField] private int sortingOrder = 90;

    private readonly List<Spark> _sparks = new();
    private readonly List<Vector3> _vertices = new();
    private readonly List<Color> _colors = new();
    private readonly List<Vector4> _spots = new();
    private readonly List<Vector4> _states = new();
    private readonly List<int> _triangles = new();
    private const int Patterns = 4;
    private int _pattern;
    private Mesh _mesh;
    private Material _material;
    private MeshRenderer _renderer;

    private void Awake()
    {
        var view = new GameObject("HitFlashes");
        view.transform.SetParent(transform, false);
        view.transform.position = Vector3.zero;
        _mesh = new Mesh { name = "HitFlashes" };
        _mesh.MarkDynamic();
        view.AddComponent<MeshFilter>().sharedMesh = _mesh;
        _material = new Material(Resources.Load<Shader>("Shaders/HLSL/HitFlash"));
        _renderer = view.AddComponent<MeshRenderer>();
        _renderer.sharedMaterial = _material;
        _renderer.sortingOrder = sortingOrder;
        _renderer.enabled = false;
    }

    private void OnEnable() => EventBus.OnDamageApplied += Impact;

    private void OnDisable()
    {
        EventBus.OnDamageApplied -= Impact;
        _sparks.Clear();
        if (_renderer)
            _renderer.enabled = false;
    }

    private void OnDestroy()
    {
        Destroy(_mesh);
        Destroy(_material);
    }

    private void Impact(HitInfo who)
    {
        var kind = HitTarget.Kind(who.Target);
        if (kind == HitTargetKind.Prop)
            return;
        Play(Pick(kind, who), who.GetHitPos(), Angle(who));
    }

    public void Play(Flash flash, Vector2 position, float angle)
    {
        _sparks.Add(new Spark
        {
            flash = flash,
            position = position,
            angle = angle,
            seed = Random.Range(1f, 90f),
            pattern = NextPattern(),
            born = Time.unscaledTime
        });
    }

    private int NextPattern() => _pattern = (_pattern + Random.Range(1, Patterns)) % Patterns;

    private Flash Pick(HitTargetKind kind, in HitInfo who)
    {
        if (kind == HitTargetKind.Player)
            return playerHit;
        if (kind == HitTargetKind.Obstacle)
            return obstacleHit;
        if (who.IsCrit)
            return crit;
        return who.IsFinisher ? finisher : enemyHit;
    }

    private static float Angle(in HitInfo who)
    {
        Vector2 direction = who.AttackVelocity;
        if (direction.sqrMagnitude < 0.0001f && who.Attacker != null)
            direction = who.Target.transform.position - who.Attacker.transform.position;
        return direction.sqrMagnitude < 0.0001f ? Random.Range(0f, Mathf.PI * 2f) : Mathf.Atan2(direction.y, direction.x);
    }

    private void LateUpdate()
    {
        float now = Time.unscaledTime;
        _sparks.RemoveAll(spark => now - spark.born >= spark.flash.duration);
        _renderer.enabled = _sparks.Count > 0;
        if (_sparks.Count == 0)
            return;

        _vertices.Clear();
        _colors.Clear();
        _spots.Clear();
        _states.Clear();
        _triangles.Clear();
        foreach (var spark in _sparks)
            Add(spark, now);

        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        _mesh.SetColors(_colors);
        _mesh.SetUVs(0, _spots);
        _mesh.SetUVs(1, _states);
        _mesh.SetTriangles(_triangles, 0);
    }

    private void Add(in Spark spark, float now)
    {
        float frames = Mathf.Max(1f, Mathf.Round(spark.flash.duration * frameRate));
        float progress = Mathf.Floor((now - spark.born) / spark.flash.duration * frames) / frames;
        float half = spark.flash.size * 1.35f;
        var state = new Vector4(progress, (int)spark.flash.shape, spark.seed, spark.flash.size);
        int first = _vertices.Count;
        for (int i = 0; i < 4; i++)
        {
            var corner = new Vector2(i is 1 or 2 ? half : -half, i > 1 ? half : -half);
            _vertices.Add(_renderer.transform.InverseTransformPoint(spark.position + corner));
            _colors.Add(spark.flash.color);
            _spots.Add(new Vector4(corner.x, corner.y, spark.angle, spark.pattern));
            _states.Add(state);
        }
        _triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
    }
}
