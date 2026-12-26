using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;

public class ForegroundOccluder : MonoBehaviour
{
    private const string DefaultShader = "Universal Render Pipeline/2D/Sprite-Lit-Default";

    private static readonly int CenterId = Shader.PropertyToID("_RevealCenter");
    private static readonly int AmountId = Shader.PropertyToID("_RevealAmount");
    private static readonly int RadiusId = Shader.PropertyToID("_RevealRadius");
    private static readonly int SoftnessId = Shader.PropertyToID("_RevealSoftness");
    private static readonly int InsideAlphaId = Shader.PropertyToID("_RevealInsideAlpha");
    private static readonly int PixelsId = Shader.PropertyToID("_RevealPixels");

    [SerializeField] private Material revealMaterial;
    [SerializeField] private Transform[] extraRoots = { };
    [SerializeField] private string minSortingLayer = "Default";
    [SerializeField] private int minSortingOrder = 26;
    [SerializeField] private float anticipation = 0.6f;
    [SerializeField] private float feetMargin = 0.2f;
    [SerializeField, Range(1, 25)] private int minCoveredPoints = 1;
    [SerializeField] private float radius = 2.5f;
    [SerializeField] private float softness = 0.75f;
    [SerializeField, Range(0f, 1f)] private float insideAlpha = 0.15f;
    [SerializeField] private float pixelsPerUnit = 32f;
    [SerializeField] private float fadeSpeed = 4f;

    private class Target
    {
        public Renderer Renderer;
        public SpriteRenderer Sprite;
        public Tilemap Tilemap;
        public Target Owner;
        public bool Covered;
        public float Pixels;
        public float Amount;
    }

    private readonly List<Target> _targets = new();
    private readonly Vector3[] _probes = new Vector3[25];
    private MaterialPropertyBlock _block;
    private Collider2D _playerCollider;
    private AbstractEntity _player;

    private void Awake()
    {
        _block = new MaterialPropertyBlock();
        Collect(transform);
        foreach (var root in extraRoots)
            if (root)
                Collect(root);
    }

    private void Collect(Transform root)
    {
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (r is SpriteMask)
                continue;
            if (!Prepare(r))
                continue;
            var sprite = r as SpriteRenderer;
            float pixels = sprite && sprite.sprite ? sprite.sprite.pixelsPerUnit / Mathf.Max(Mathf.Abs(r.transform.lossyScale.x), 0.0001f) : pixelsPerUnit;
            _targets.Add(new Target { Renderer = r, Sprite = sprite, Tilemap = r.GetComponent<Tilemap>(), Owner = FindOwner(r), Pixels = pixels });
        }
    }

    private Target FindOwner(Renderer r)
    {
        var parent = r.transform.parent;
        if (!parent || (r.gameObject.hideFlags & HideFlags.DontSaveInEditor) == 0 || !parent.TryGetComponent<Renderer>(out var source))
            return null;
        return _targets.Find(t => t.Renderer == source);
    }

    private bool IsForeground(Renderer r)
    {
        if (r.GetComponentInParent<AbstractEntity>(true) != null)
            return false;
        if (IsForegroundOrder(r))
            return true;
        for (var t = r.transform.parent; t; t = t.parent)
            if (t.TryGetComponent<Renderer>(out var parent) && IsForegroundOrder(parent))
                return true;
        return false;
    }

    private bool IsForegroundOrder(Renderer r)
    {
        var group = r.GetComponentInParent<SortingGroup>(true);
        int layerId = group ? group.sortingLayerID : r.sortingLayerID;
        int order = group ? group.sortingOrder : r.sortingOrder;
        int layer = SortingLayer.GetLayerValueFromID(layerId);
        int minLayer = SortingLayer.GetLayerValueFromID(SortingLayer.NameToID(minSortingLayer));
        return layer > minLayer || (layer == minLayer && order >= minSortingOrder);
    }

    private bool Prepare(Renderer r)
    {
        if (!IsForeground(r))
            return false;
        var mat = r.sharedMaterial;
        if (mat == null)
            return false;
        if (mat.HasProperty(AmountId))
            return true;
        if (revealMaterial == null || mat.shader.name != DefaultShader)
            return false;
        r.sharedMaterial = revealMaterial;
        return true;
    }

    private void LateUpdate()
    {
        bool hasPlayer = TryPlayerBounds(out var bounds);
        Vector2 center = hasPlayer ? (Vector2)bounds.center : Vector2.zero;
        Bounds area = default;
        if (hasPlayer)
        {
            area = ProbeArea(bounds);
            FillProbes(area);
        }
        float step = fadeSpeed * Time.deltaTime;

        foreach (var t in _targets)
        {
            if (!t.Renderer)
                continue;

            t.Covered = t.Owner is { Covered: true } || (hasPlayer && t.Renderer.enabled && t.Renderer.isVisible && Covers(t, area));
            float amount = Mathf.MoveTowards(t.Amount, t.Covered ? 1f : 0f, step);
            if (amount <= 0f && t.Amount <= 0f)
                continue;

            t.Amount = amount;
            t.Renderer.GetPropertyBlock(_block);
            _block.SetVector(CenterId, center);
            _block.SetFloat(AmountId, amount);
            _block.SetFloat(RadiusId, radius);
            _block.SetFloat(SoftnessId, softness);
            _block.SetFloat(InsideAlphaId, insideAlpha);
            _block.SetFloat(PixelsId, t.Pixels);
            t.Renderer.SetPropertyBlock(_block);
        }
    }

    private bool TryPlayerBounds(out Bounds bounds)
    {
        bounds = default;
        var player = ContextManager.Instance ? ContextManager.Instance.player : null;
        if (player == null)
            return false;

        if (player != _player)
        {
            _player = player;
            _playerCollider = player.GetComponent<Collider2D>();
        }

        if (_playerCollider)
            bounds = _playerCollider.bounds;
        else
            bounds = new Bounds(player.transform.position, Vector3.one);
        return true;
    }

    private Bounds ProbeArea(Bounds body)
    {
        var min = new Vector3(body.min.x - anticipation, Mathf.Min(body.min.y + feetMargin, body.center.y), body.center.z);
        var max = new Vector3(body.max.x + anticipation, body.max.y + anticipation, body.center.z);
        var area = new Bounds();
        area.SetMinMax(min, max);
        return area;
    }

    private void FillProbes(Bounds b)
    {
        int i = 0;
        for (int x = 0; x < 5; x++)
            for (int y = 0; y < 5; y++)
                _probes[i++] = new Vector3(Mathf.Lerp(b.min.x, b.max.x, x * 0.25f), Mathf.Lerp(b.min.y, b.max.y, y * 0.25f), 0f);
    }

    private bool Covers(Target t, Bounds player)
    {
        var rb = t.Renderer.bounds;
        rb.center = new Vector3(rb.center.x, rb.center.y, player.center.z);
        if (!rb.Intersects(player))
            return false;

        int covered = 0;
        foreach (var p in _probes)
        {
            if (ProbeCovered(t, rb, p))
                covered++;
            if (covered >= minCoveredPoints)
                return true;
        }
        return false;
    }

    private static bool ProbeCovered(Target t, Bounds rb, Vector3 p)
    {
        if (t.Tilemap != null)
            return t.Tilemap.HasTile(t.Tilemap.WorldToCell(p));

        p.z = rb.center.z;
        if (!rb.Contains(p))
            return false;

        var sr = t.Sprite;
        if (sr == null)
            return true;
        var sprite = sr.sprite;
        if (sprite == null)
            return false;
        var tex = sprite.texture;
        if (tex == null || !tex.isReadable || sr.drawMode != SpriteDrawMode.Simple)
            return true;

        var local = sr.transform.InverseTransformPoint(p);
        if (sr.flipX) local.x = -local.x;
        if (sr.flipY) local.y = -local.y;
        float ppu = sprite.pixelsPerUnit;
        float px = local.x * ppu + sprite.pivot.x;
        float py = local.y * ppu + sprite.pivot.y;
        if (px < 0 || py < 0 || px >= sprite.rect.width || py >= sprite.rect.height)
            return false;
        var rect = sprite.textureRect;
        return tex.GetPixel((int)(rect.x + px), (int)(rect.y + py)).a > 0.1f;
    }
}
