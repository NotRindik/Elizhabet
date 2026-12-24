using System.Collections.Generic;
using UnityEngine;

public class ItemRemains : MonoBehaviour
{
    private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
    private static readonly int DissolveColorId = Shader.PropertyToID("_DissolveColor");
    private static readonly int DissolvePixelId = Shader.PropertyToID("_DissolvePixel");
    private static readonly int SplitPlaneId = Shader.PropertyToID("_SplitPlane");

    private class Copy
    {
        public SpriteRenderer Renderer;
        public Vector4 Split;
    }

    private class Piece
    {
        public Transform Root;
        public Vector2 Velocity;
        public float Spin;
        public readonly List<Copy> Copies = new();
    }

    private const string FallbackMaterialPath = "Shaders/Material/ItemRemains";

    private readonly List<Piece> _pieces = new();
    private MaterialPropertyBlock _block;
    private Material _fallback;
    private float _delay;
    private float _duration;
    private float _gravity;
    private float _noiseCell;
    private Color _edgeColor;
    private float _time;

    public static ItemRemains Create(Item item, float delay, float duration, float gravity, Color edgeColor, float noiseCell)
    {
        if (item == null || MainRenderer(item) == null)
            return null;

        var go = new GameObject(item.IndexName + " Remains");
        var remains = go.AddComponent<ItemRemains>();
        remains._delay = delay;
        remains._duration = Mathf.Max(0.01f, duration);
        remains._gravity = gravity;
        remains._edgeColor = edgeColor;
        remains._noiseCell = noiseCell;
        remains._block = new MaterialPropertyBlock();
        remains._fallback = Resources.Load<Material>(FallbackMaterialPath);
        return remains;
    }

    public static float AwayFrom(Item item, AbstractEntity owner)
    {
        if (owner == null || owner.mono == null)
            return 1f;
        float dx = item.transform.position.x - owner.mono.transform.position.x;
        return dx < 0f ? -1f : 1f;
    }

    public static bool TryCut(Item item, float offset, float angle, out Vector3 plane, out Vector2 worldNormal)
    {
        plane = Vector3.zero;
        worldNormal = Vector2.zero;

        var main = MainRenderer(item);
        if (main == null)
            return false;

        var vertices = main.sprite.vertices;
        if (vertices == null || vertices.Length < 3)
            return false;

        Vector2 center = Vector2.zero;
        foreach (var v in vertices)
            center += v;
        center /= vertices.Length;

        float xx = 0f, yy = 0f, xy = 0f;
        foreach (var v in vertices)
        {
            var d = v - center;
            xx += d.x * d.x;
            yy += d.y * d.y;
            xy += d.x * d.y;
        }

        float axisAngle = 0.5f * Mathf.Atan2(2f * xy, xx - yy) + Random.Range(-angle, angle) * Mathf.Deg2Rad;
        var normal = new Vector2(Mathf.Cos(axisAngle), Mathf.Sin(axisAngle));

        float half = 0f;
        foreach (var v in vertices)
            half = Mathf.Max(half, Mathf.Abs(Vector2.Dot(v - center, normal)));

        var cutPoint = center + normal * (half * Random.Range(-offset, offset));
        plane = new Vector3(normal.x, normal.y, Vector2.Dot(cutPoint, normal));

        var local = new Vector3(main.flipX ? -normal.x : normal.x, main.flipY ? -normal.y : normal.y, 0f);
        worldNormal = ((Vector2)main.transform.TransformDirection(local)).normalized;
        return true;
    }

    public void AddPiece(Item item, Vector4 split, Vector2 velocity, float spin, bool withExtras)
    {
        var main = MainRenderer(item);
        if (main == null)
            return;

        var root = new GameObject("Piece").transform;
        root.SetParent(transform, false);
        root.position = main.bounds.center;

        var piece = new Piece { Root = root, Velocity = velocity, Spin = spin };

        foreach (var source in item.GetComponentsInChildren<SpriteRenderer>(false))
        {
            if (!Supported(source))
                continue;
            bool isMain = source == main;
            if (!isMain && !withExtras)
                continue;
            piece.Copies.Add(new Copy { Renderer = Clone(source, root), Split = isMain ? split : Vector4.zero });
        }

        _pieces.Add(piece);
        Apply(piece, 0f);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        _time += dt;
        float dissolve = Mathf.Clamp01((_time - _delay) / _duration);

        foreach (var piece in _pieces)
        {
            piece.Velocity.y -= _gravity * dt;
            piece.Root.position += (Vector3)(piece.Velocity * dt);
            piece.Root.Rotate(0f, 0f, piece.Spin * dt);
            Apply(piece, dissolve);
        }

        if (_time >= _delay + _duration)
            Destroy(gameObject);
    }

    private void Apply(Piece piece, float dissolve)
    {
        foreach (var copy in piece.Copies)
        {
            if (!copy.Renderer)
                continue;
            copy.Renderer.GetPropertyBlock(_block);
            _block.SetFloat(DissolveId, dissolve);
            _block.SetColor(DissolveColorId, _edgeColor);
            _block.SetFloat(DissolvePixelId, _noiseCell);
            _block.SetVector(SplitPlaneId, copy.Split);
            copy.Renderer.SetPropertyBlock(_block);
        }
    }

    private SpriteRenderer Clone(SpriteRenderer source, Transform parent)
    {
        var go = new GameObject(source.name);
        var t = go.transform;
        t.SetParent(parent, true);
        t.position = source.transform.position;
        t.rotation = source.transform.rotation;
        t.localScale = source.transform.lossyScale;

        var copy = go.AddComponent<SpriteRenderer>();
        copy.sprite = source.sprite;
        copy.color = source.color;
        copy.flipX = source.flipX;
        copy.flipY = source.flipY;
        copy.drawMode = source.drawMode;
        if (source.drawMode != SpriteDrawMode.Simple)
            copy.size = source.size;
        copy.sharedMaterial = source.sharedMaterial != null && source.sharedMaterial.HasProperty(DissolveId) ? source.sharedMaterial : _fallback;
        copy.sortingLayerID = source.sortingLayerID;
        copy.sortingOrder = source.sortingOrder;
        copy.maskInteraction = source.maskInteraction;
        copy.spriteSortPoint = source.spriteSortPoint;
        return copy;
    }

    private static SpriteRenderer MainRenderer(Item item)
    {
        SpriteRenderer best = null;
        float bestArea = 0f;
        foreach (var sr in item.GetComponentsInChildren<SpriteRenderer>(false))
        {
            if (!Supported(sr))
                continue;
            var size = sr.bounds.size;
            float area = size.x * size.y;
            if (best == null || area > bestArea)
            {
                best = sr;
                bestArea = area;
            }
        }
        return best;
    }

    private static bool Supported(SpriteRenderer sr) => sr.enabled && sr.sprite != null;
}
