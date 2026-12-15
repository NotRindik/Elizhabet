using System.Collections.Generic;
using Systems;
using UnityEngine;

public class DustCoat : MonoBehaviour
{
    private const string DustKeyword = "_DUST_ON";
    private static readonly int AmountId = Shader.PropertyToID("_DustAmount");

    [Range(0f, 1f)] public float amount = 1f;
    [Range(0f, 1f)] public float hitShake = 0.3f;
    public float puffScale = 1.5f;

    private readonly List<SpriteRenderer> _renderers = new();
    private MaterialPropertyBlock _block;
    private AbstractEntity _entity;

    private void Awake()
    {
        _block = new MaterialPropertyBlock();
        _entity = GetComponentInParent<AbstractEntity>();
    }

    private void OnEnable() => EventBus.OnDamageApplied += OnDamage;

    private void OnDisable() => EventBus.OnDamageApplied -= OnDamage;

    private void Start()
    {
        Collect();
        if (amount < 1f) Apply();
    }

    private void Collect()
    {
        _renderers.Clear();
        foreach (var r in GetComponentsInChildren<SpriteRenderer>(true))
            if (r.sharedMaterial && r.sharedMaterial.IsKeywordEnabled(DustKeyword))
                _renderers.Add(r);
    }

    public float Shake(float fraction)
    {
        float removed = Mathf.Min(amount, Mathf.Max(0f, fraction));
        if (removed <= 0f) return 0f;
        amount -= removed;
        Apply();

        var field = ContextManager.Instance ? ContextManager.Instance.DustField : null;
        if (field && TopEdge(out var point, out var width))
            field.Puff(point, width, removed * puffScale);
        return removed;
    }

    private bool TopEdge(out Vector2 point, out float width)
    {
        point = default;
        width = 0f;
        bool any = false;
        Bounds b = default;
        foreach (var r in _renderers)
        {
            if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!any) b = r.bounds;
            else b.Encapsulate(r.bounds);
            any = true;
        }
        if (!any) return false;
        point = new Vector2(b.center.x, b.max.y);
        width = b.size.x;
        return true;
    }

    private void Apply()
    {
        foreach (var r in _renderers)
        {
            if (!r) continue;
            r.GetPropertyBlock(_block);
            _block.SetFloat(AmountId, amount);
            r.SetPropertyBlock(_block);
        }
    }

    private void OnDamage(HitInfo hit)
    {
        if (_entity == null || hit.Target != _entity) return;
        Shake(hitShake);
    }
}
