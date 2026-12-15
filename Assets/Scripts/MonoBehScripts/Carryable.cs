using System.Collections.Generic;
using Systems;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class Carryable : MonoBehaviour
{
    [Header("Grip")]
    public Transform gripUpper;
    public Transform gripLower;
    [Range(0f, 1f)] public float gripSpread = 0.8f;
    public float gripInset = 0.03f;

    [Header("Carry")]
    [Range(0.1f, 1f)] public float speedMultiplier = 0.75f;
    public float throwMultiplier = 1f;
    public LayerMask blockMask;

    [Header("Interact")]
    public float handlePadding = 0.1f;
    public float standTolerance = 0.1f;
    public Material outlineMaterial;
    public SpriteRenderer outlineRenderer;

    [Header("Impact")]
    public LayerMask damageMask;
    public float minImpactSpeed = 5f;
    public float damagePerSpeed = 1f;
    public float selfDamagePerSpeed = 0.25f;
    public float selfDamageCooldown = 0.25f;
    public float thrownTime = 2f;

    [Header("Sound")]
    public EventSound grabSound;
    public EventSound releaseSound;
    public EventSound throwSound;
    public EventSound impactSound;
    public float minSoundSpeed = 2f;

    private Rigidbody2D _body;
    private Collider2D _collider;
    private Collider2D[] _solids = { };
    private AbstractEntity _entity;
    private RigidbodyType2D _bodyType;
    private RigidbodyInterpolation2D _interpolation;
    private OutLine _outline;
    private SpriteRenderer _renderer;
    private SpriteRenderer _visual;
    private MaterialPropertyBlock _block;
    private CollisionDetectionMode2D _detection;
    private Collider2D[] _carrierColliders = { };
    private AbstractEntity _thrower;
    private float _thrownUntil;
    private float _nextSelfDamage;
    private Vector2 _lastVelocity;
    private readonly HashSet<AbstractEntity> _hitThisFlight = new();
    private readonly List<Collider2D> _overlaps = new();
    private readonly List<RaycastHit2D> _hits = new();
    private ContactFilter2D _damageFilter;

    public Vector2 GrabbedFrom { get; private set; }
    public bool IsHeld { get; private set; }
    public Vector2 HalfSize => _collider ? (Vector2)_collider.bounds.extents : Vector2.one * 0.25f;

    private void Reset()
    {
        blockMask = LayerMask.GetMask("Ground", "Platform");
        damageMask = LayerMask.GetMask("Enemy", "Prop", "PropEnemy", "PlayerNoInteract");
    }

    private void Awake()
    {
        _body = GetComponent<Rigidbody2D>();
        _collider = GetComponent<Collider2D>();
        _entity = GetComponent<AbstractEntity>();
        _solids = System.Array.FindAll(GetComponentsInChildren<Collider2D>(true), c => !c.isTrigger);
        if (blockMask.value == 0) blockMask = LayerMask.GetMask("Ground", "Platform");
        if (damageMask.value == 0) damageMask = LayerMask.GetMask("Enemy", "Prop", "PropEnemy", "PlayerNoInteract");
        _renderer = outlineRenderer ? outlineRenderer : GetComponentInChildren<SpriteRenderer>();
        _damageFilter = new ContactFilter2D { useLayerMask = true, layerMask = damageMask, useTriggers = false };
        CreateHandle();
    }

    private void CreateHandle()
    {
        if (!_collider) return;
        var go = new GameObject("CarryHandle") { layer = LayerMask.NameToLayer("Interactable") };
        go.transform.SetParent(transform, false);
        var box = go.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
        var local = (Vector2)transform.InverseTransformVector(_collider.bounds.size);
        box.size = new Vector2(Mathf.Abs(local.x), Mathf.Abs(local.y)) + Vector2.one * handlePadding;
        box.offset = transform.InverseTransformPoint(_collider.bounds.center);
        go.AddComponent<CarryHandle>().target = this;

        var source = GetComponent<OutLine>();
        if (!outlineRenderer) outlineRenderer = GetComponentInChildren<SpriteRenderer>();
        if (!outlineMaterial) outlineMaterial = Resources.Load<Material>("Shaders/Material/OutLineMaterial");
        if (!source && (!outlineRenderer || !outlineMaterial)) return;
        go.SetActive(false);
        _outline = go.AddComponent<OutLine>();
        if (source) _outline.CopyFrom(source);
        else _outline.Setup(outlineRenderer, outlineMaterial);
        go.SetActive(true);
    }

    public bool CanBeTaken(AbstractEntity by)
    {
        if (IsHeld || !isActiveAndEnabled || IsStoodOnBy(by)) return false;
        var carry = by.GetControllerSystem<CarrySystem>();
        return carry != null && carry.CanPickUp(this);
    }

    public bool IsStoodOnBy(AbstractEntity by)
    {
        if (by == null || _solids.Length == 0) return false;
        var feet = by.mono.GetComponent<Collider2D>();
        if (!feet) return false;
        var f = feet.bounds;
        foreach (var c in _solids)
        {
            if (!c || !c.enabled) continue;
            var b = c.bounds;
            if (f.max.x <= b.min.x || f.min.x >= b.max.x) continue;
            if (f.min.y >= b.max.y - standTolerance && f.min.y <= b.max.y + standTolerance) return true;
        }
        return false;
    }

    public void Grab(AbstractEntity by)
    {
        IsHeld = true;
        GrabbedFrom = transform.position;
        _thrower = null;
        _bodyType = _body.bodyType;
        _detection = _body.collisionDetectionMode;
        _interpolation = _body.interpolation;
        _body.interpolation = RigidbodyInterpolation2D.None;
        _body.bodyType = RigidbodyType2D.Kinematic;
        if (_outline) _outline.Disable();
        _body.linearVelocity = Vector2.zero;
        _body.angularVelocity = 0f;
        _body.rotation = 0f;
        transform.rotation = Quaternion.identity;
        _carrierColliders = by.GetComponentsInChildren<Collider2D>();
        SetIgnore(true);
        PlaySound(grabSound);
    }

    private void PlaySound(EventSound sound)
    {
        if (sound != null && AudioManager.instance != null)
            AudioManager.instance.PlayEvent(sound, AudioParams.Default, transform.position);
    }

    public void MoveTo(Vector2 pos)
    {
        _body.position = pos;
        transform.position = new Vector3(pos.x, pos.y, transform.position.z);
        SyncVisual();
    }

    public void ShowBetween(Transform parent, int sortingLayerId, int sortingOrder)
    {
        HideVisual();
        if (!_renderer || !parent) return;
        var go = new GameObject(name + "_Carried");
        go.transform.SetParent(parent, false);
        _visual = go.AddComponent<SpriteRenderer>();
        _visual.sprite = _renderer.sprite;
        _visual.sharedMaterial = _renderer.sharedMaterial;
        _visual.color = _renderer.color;
        _visual.flipX = _renderer.flipX;
        _visual.flipY = _renderer.flipY;
        _visual.sortingLayerID = sortingLayerId;
        _visual.sortingOrder = sortingOrder;
        _block ??= new MaterialPropertyBlock();
        _renderer.GetPropertyBlock(_block);
        _visual.SetPropertyBlock(_block);
        _renderer.enabled = false;
        SyncVisual();
    }

    public void HideVisual()
    {
        if (_visual) Destroy(_visual.gameObject);
        _visual = null;
        if (_renderer) _renderer.enabled = true;
    }

    private void SyncVisual()
    {
        if (!_visual) return;
        var t = _visual.transform;
        var src = _renderer.transform;
        t.SetPositionAndRotation(src.position, src.rotation);
        var parentScale = t.parent ? t.parent.lossyScale : Vector3.one;
        var s = src.lossyScale;
        t.localScale = new Vector3(s.x / Safe(parentScale.x), s.y / Safe(parentScale.y), 1f);
        _visual.sprite = _renderer.sprite;
    }

    private static float Safe(float v) => Mathf.Abs(v) < 0.0001f ? 1f : Mathf.Abs(v);

    public void Release(Vector2 velocity, float angularVelocity, AbstractEntity thrower)
    {
        IsHeld = false;
        _body.bodyType = _bodyType;
        _body.interpolation = _interpolation;
        _body.collisionDetectionMode = thrower ? CollisionDetectionMode2D.Continuous : _detection;
        _body.linearVelocity = velocity;
        _body.angularVelocity = angularVelocity;
        _thrower = thrower;
        _thrownUntil = thrower ? Time.time + thrownTime : 0f;
        _hitThisFlight.Clear();
        _lastVelocity = velocity;
        HideVisual();
        SetIgnore(false);
        PlaySound(thrower ? throwSound : releaseSound);
    }

    private void SetIgnore(bool ignore)
    {
        foreach (var own in _solids)
        {
            if (!own) continue;
            foreach (var c in _carrierColliders)
                if (c && c != own)
                    Physics2D.IgnoreCollision(own, c, ignore);
        }
        if (!ignore) _carrierColliders = System.Array.Empty<Collider2D>();
    }

    public (Vector2 left, Vector2 right) Grips(Vector2 from)
    {
        var offsets = GripOffsets(from, transform.position);
        var center = (Vector2)transform.position;
        return (center + offsets.left, center + offsets.right);
    }

    public (Vector2 left, Vector2 right) GripOffsets(Vector2 from, Vector2 center) =>
        GripOffsets(from.x < center.x ? 1f : -1f);

    public (Vector2 left, Vector2 right) GripOffsets(float boxSide)
    {
        var half = HalfSize;
        Vector2 upper = gripUpper ? (Vector2)(gripUpper.position - transform.position) : new Vector2(gripInset - half.x, half.y * gripSpread);
        Vector2 lower = gripLower ? (Vector2)(gripLower.position - transform.position) : new Vector2(gripInset - half.x, -half.y * gripSpread);
        upper.x *= boxSide;
        lower.x *= boxSide;
        return (lower, upper);
    }

    public float ExtentAlong(Vector2 dir)
    {
        var half = HalfSize;
        return Mathf.Abs(dir.x) * half.x + Mathf.Abs(dir.y) * half.y;
    }

    public bool Blocked(Vector2 pos)
    {
        if (blockMask.value == 0) return false;
        var size = HalfSize * 1.9f;
        var filter = new ContactFilter2D { useLayerMask = true, layerMask = blockMask, useTriggers = false };
        _overlaps.Clear();
        Physics2D.OverlapBox(pos, size, 0f, filter, _overlaps);
        foreach (var col in _overlaps)
            if (col && !col.transform.IsChildOf(transform))
                return true;
        return false;
    }

    public Vector2 FindPlace(Vector2 carrierPos, float facing, float gap)
    {
        var half = HalfSize;
        var x = carrierPos.x + facing * (gap + half.x);
        var from = new Vector2(x, carrierPos.y + half.y * 2f);
        var filter = new ContactFilter2D { useLayerMask = true, layerMask = blockMask, useTriggers = false };
        _hits.Clear();
        Physics2D.Raycast(from, Vector2.down, filter, _hits, half.y * 2f + 3f);
        float? floor = null;
        foreach (var h in _hits)
            if (h.collider && !h.collider.transform.IsChildOf(transform) && (floor == null || h.point.y > floor))
                floor = h.point.y;
        var pos = floor.HasValue ? new Vector2(x, floor.Value + half.y + 0.01f) : new Vector2(x, carrierPos.y + half.y);
        return Blocked(pos) ? (Vector2)transform.position : pos;
    }

    private void FixedUpdate()
    {
        if (IsHeld) return;
        var v = _body.linearVelocity;
        if (_thrower && Time.time < _thrownUntil && v.magnitude >= minImpactSpeed)
            HitOverlaps(v);
        _lastVelocity = v;
    }

    private void HitOverlaps(Vector2 velocity)
    {
        if (!_collider) return;
        _overlaps.Clear();
        _collider.Overlap(_damageFilter, _overlaps);
        foreach (var col in _overlaps)
        {
            var target = col.GetComponentInParent<AbstractEntity>();
            if (target == null || target == _entity || target == _thrower || _hitThisFlight.Contains(target)) continue;
            _hitThisFlight.Add(target);
            Damage(target, velocity, col.ClosestPoint(transform.position), damagePerSpeed);
            SelfDamage(velocity, transform.position);
        }
    }

    private void OnCollisionEnter2D(Collision2D other)
    {
        if (IsHeld) return;
        float speed = _lastVelocity.magnitude;
        if (speed >= minSoundSpeed) PlaySound(impactSound);
        if (speed < minImpactSpeed) return;

        var target = other.collider.GetComponentInParent<AbstractEntity>();
        var point = other.contactCount > 0 ? other.GetContact(0).point : (Vector2)transform.position;
        if (target != null && target != _entity && target != _thrower && !_hitThisFlight.Contains(target))
        {
            _hitThisFlight.Add(target);
            Damage(target, _lastVelocity, point, damagePerSpeed);
        }
        SelfDamage(_lastVelocity, point);
    }

    private void SelfDamage(Vector2 velocity, Vector2 point)
    {
        if (Time.time < _nextSelfDamage) return;
        _nextSelfDamage = Time.time + selfDamageCooldown;
        Damage(_entity, velocity, point, selfDamagePerSpeed);
    }

    private void Damage(AbstractEntity target, Vector2 velocity, Vector2 point, float perSpeed)
    {
        if (target == null || perSpeed <= 0f) return;
        var hs = target.GetControllerSystem<HealthSystem>();
        if (hs == null || !hs.IsActive) return;
        float dmg = (velocity.magnitude - minImpactSpeed + 1f) * perSpeed;
        if (dmg <= 0f) return;
        var info = new HitInfo
        {
            Attacker = _thrower ? _thrower : _entity ? _entity : target,
            Target = target,
            hitPosition = point,
            AttackVelocity = velocity.normalized,
            finalDmg = dmg
        };
        hs.TakeHit(in info);
    }

    private void OnDisable()
    {
        if (IsHeld) SetIgnore(false);
        HideVisual();
    }
}

public class CarryHandle : MonoBehaviour, IInteractable
{
    public Carryable target;

    public void Interact(AbstractEntity interactor)
    {
        var carry = interactor.GetControllerSystem<CarrySystem>();
        carry?.PickUp(target);
    }

    public bool CanInteract(AbstractEntity entity) => target && target.CanBeTaken(entity);
}
