using System;
using System.Collections.Generic;
using UnityEngine;

public class DustDisturber : MonoBehaviour
{
    private const float Pixel = 1f / 32f;
    private const string DustKeyword = "_DUST_ON";

    public float width = 0.3f;
    public float stepDistance = 0.3f;
    [Range(0f, 1f)] public float stepStrength = 0.35f;
    [Range(0f, 1f)] public float landStrength = 0.7f;
    public float minLandSpeed = 4f;
    public float landWidthPerSpeed = 0.04f;
    public LayerMask groundMask;
    public float probe = 0.1f;

    public event Action<Vector2, float, float> OnDisturb;

    private Collider2D _collider;
    private Rigidbody2D _body;
    private bool _grounded;
    private float _travel;
    private float _lastX;
    private float _fallSpeed;
    private ContactFilter2D _filter;
    private readonly List<RaycastHit2D> _hits = new();
    private readonly Dictionary<Collider2D, bool> _dusty = new();
    private DustField _field;

    private void Reset()
    {
        groundMask = LayerMask.GetMask("Ground", "Platform");
    }

    private void Awake()
    {
        if (groundMask.value == 0) groundMask = LayerMask.GetMask("Ground", "Platform");
        _collider = GetComponent<Collider2D>();
        _body = GetComponent<Rigidbody2D>();
        _filter = new ContactFilter2D { useLayerMask = true, layerMask = groundMask, useTriggers = false };
    }

    private void OnEnable()
    {
        _grounded = false;
        _travel = 0f;
        _fallSpeed = 0f;
        _lastX = transform.position.x;
    }

    private void FixedUpdate()
    {
        var field = ContextManager.Instance ? ContextManager.Instance.DustField : null;
        if (field != _field)
        {
            _field = field;
            _dusty.Clear();
        }
        if (!field || !_collider) return;
        if (_body && _body.IsSleeping())
        {
            _lastX = transform.position.x;
            return;
        }

        var bounds = _collider.bounds;
        var from = new Vector2(bounds.center.x, bounds.min.y + 0.05f);
        var hit = Ground(from);
        bool grounded = hit.collider;
        float x = transform.position.x;

        if (grounded)
        {
            if (!_grounded && _fallSpeed >= minLandSpeed)
            {
                Disturb(field, hit, width + _fallSpeed * landWidthPerSpeed, landStrength);
                _travel = 0f;
            }

            _travel += Mathf.Abs(x - _lastX);
            if (_travel >= stepDistance)
            {
                _travel = 0f;
                Disturb(field, hit, width, stepStrength);
            }
            _fallSpeed = 0f;
        }
        else if (_body)
        {
            _fallSpeed = Mathf.Max(0f, -_body.linearVelocity.y);
        }

        _grounded = grounded;
        _lastX = x;
    }

    private RaycastHit2D Ground(Vector2 from)
    {
        _hits.Clear();
        Physics2D.Raycast(from, Vector2.down, _filter, _hits, 0.05f + probe);
        foreach (var h in _hits)
            if (h.collider && !h.collider.transform.IsChildOf(transform))
                return h;
        return default;
    }

    private void Disturb(DustField field, RaycastHit2D hit, float stampWidth, float strength)
    {
        var coat = hit.collider.GetComponentInParent<DustCoat>();
        if (coat)
        {
            float shaken = coat.Shake(strength * 0.25f);
            OnDisturb?.Invoke(hit.point, stampWidth, shaken);
            return;
        }
        var center = new Vector2(hit.point.x, hit.point.y - Pixel * 1.5f);
        float removed = field.Stamp(center, new Vector2(stampWidth, Pixel * 5f), strength);
        if (!IsDusty(hit.collider)) removed = 0f;
        field.Puff(hit.point, stampWidth, removed);
        OnDisturb?.Invoke(hit.point, stampWidth, removed);
    }

    private bool IsDusty(Collider2D col)
    {
        if (_dusty.TryGetValue(col, out var dusty)) return dusty;
        var r = col.GetComponent<Renderer>();
        if (!r) r = col.GetComponentInParent<Renderer>();
        dusty = r && r.sharedMaterial && r.sharedMaterial.IsKeywordEnabled(DustKeyword);
        _dusty[col] = dusty;
        return dusty;
    }
}
