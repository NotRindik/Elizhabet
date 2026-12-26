using System.Collections.Generic;
using Systems;
using UnityEngine;

public enum CarryGrip
{
    TwoHands,
    OneHand
}

[RequireComponent(typeof(Rigidbody2D))]
public class Carryable : MonoBehaviour
{
    private const float PlatformTopDot = 0.5f;

    [Header("Grip")]
    public CarryGrip grip = CarryGrip.TwoHands;
    public Transform gripUpper;
    public Transform gripLower;
    [Range(0f, 1f)] public float gripSpread = 0.8f;
    public float gripInset = 0.03f;

    [Header("Carry")]
    [Range(0.1f, 1f)] public float speedMultiplier = 0.75f;
    public float throwMultiplier = 1f;
    public bool rotateWithHand;
    [Range(0f, 90f)] public float maxHoldAngle = 60f;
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
    private AbstractEntity _carrier;
    private bool _separating;
    private DustDisturber _disturber;
    private DustCoat _coat;
    private float _thrownUntil;
    private float _nextSelfDamage;
    private Vector2 _lastVelocity;
    private Vector2 _heldHalf;
    private readonly HashSet<AbstractEntity> _hitThisFlight = new();
    private readonly List<Collider2D> _overlaps = new();
    private readonly List<RaycastHit2D> _hits = new();
    private ContactFilter2D _damageFilter;

    public Vector2 GrabbedFrom { get; private set; }
    public bool IsHeld { get; private set; }
    public Vector2 HalfSize => IsHeld ? _heldHalf : _collider ? (Vector2)SolidBounds().extents : Vector2.one * 0.25f;

    private Bounds SolidBounds()
    {
        var b = _collider.bounds;
        foreach (var c in _solids)
            if (c && c.enabled)
                b.Encapsulate(c.bounds);
        return b;
    }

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
        _disturber = GetComponent<DustDisturber>();
        if (!_disturber)
        {
            _disturber = gameObject.AddComponent<DustDisturber>();
            _disturber.width = HalfSize.x * 2f;
        }
        _coat = GetComponent<DustCoat>();
        if (!_coat) _coat = gameObject.AddComponent<DustCoat>();
    }

    private void CreateHandle()
    {
        if (!_collider) return;
        var go = new GameObject("CarryHandle") { layer = LayerMask.NameToLayer("Interactable") };
        go.transform.SetParent(transform, false);
        var box = go.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
        var bounds = SolidBounds();
        var local = (Vector2)transform.InverseTransformVector(bounds.size);
        box.size = new Vector2(Mathf.Abs(local.x), Mathf.Abs(local.y)) + Vector2.one * handlePadding;
        box.offset = transform.InverseTransformPoint(bounds.center);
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
        Physics2D.SyncTransforms();
        _heldHalf = HalfSize;
        IsHeld = true;
        if (_disturber) _disturber.enabled = false;
        if (_separating) SetIgnore(false);
        _separating = false;
        _carrier = by;
        _carrierColliders = CarrierColliders(by);
        SetIgnore(true);
        PlaySound(grabSound);
        if (_coat) _coat.Shake(0.35f);
    }

    private void PlaySound(EventSound sound)
    {
        if (sound != null && AudioManager.instance != null)
            AudioManager.instance.PlayEvent(sound, AudioParams.Default, transform.position);
    }

    public void MoveTo(Vector2 pos, float angle)
    {
        _body.position = pos;
        _body.rotation = angle;
        transform.SetPositionAndRotation(new Vector3(pos.x, pos.y, transform.position.z), Quaternion.Euler(0f, 0f, angle));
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
        _separating = true;
        if (_disturber) _disturber.enabled = true;
        PlaySound(thrower ? throwSound : releaseSound);
    }

    private static Collider2D[] CarrierColliders(AbstractEntity by)
    {
        var list = new List<Collider2D>(by.mono.GetComponentsInChildren<Collider2D>(true));
        var active = by.GetControllerComponent<InventoryComponent>()?.ActiveItem;
        if (active) list.AddRange(active.GetComponentsInChildren<Collider2D>(true));
        return list.ToArray();
    }

    private bool IsCarrierSide(AbstractEntity e) =>
        e != null && _carrier != null && (e == _carrier || e is Item item && item.itemComponent != null && item.itemComponent.currentOwner == _carrier);

    private bool TouchesCarrier()
    {
        foreach (var own in _solids)
        {
            if (!own || !own.enabled) continue;
            foreach (var c in _carrierColliders)
                if (c && c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy && own.Distance(c).isOverlapped)
                    return true;
        }
        return false;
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

    public (Vector2 left, Vector2 right) GripOffsets(float boxSide, float angle = 0f)
    {
        var half = HalfSize;
        var rotation = Quaternion.Euler(0f, 0f, angle);
        float mirror = Mirror(boxSide);
        if (grip == CarryGrip.OneHand)
        {
            Vector2 hand = gripUpper ? LocalOffset(gripUpper) : new Vector2(gripInset - half.x, 0f);
            hand.x *= mirror;
            hand = rotation * hand;
            return (hand, hand);
        }
        Vector2 upper = gripUpper ? LocalOffset(gripUpper) : new Vector2(gripInset - half.x, half.y * gripSpread);
        Vector2 lower = gripLower ? LocalOffset(gripLower) : new Vector2(gripInset - half.x, -half.y * gripSpread);
        upper.x *= mirror;
        lower.x *= mirror;
        return (rotation * lower, rotation * upper);
    }

    private float Mirror(float boxSide) => gripUpper && LocalOffset(gripUpper).x > 0f ? -boxSide : boxSide;

    public void FaceSide(float boxSide)
    {
        if (!gripUpper) return;
        var scale = transform.localScale;
        float sign = Mirror(boxSide) < 0f ? -1f : 1f;
        if (Mathf.Approximately(Mathf.Sign(scale.x), sign)) return;
        scale.x = Mathf.Abs(scale.x) * sign;
        transform.localScale = scale;
        SyncVisual();
    }

    private Vector2 LocalOffset(Transform point)
    {
        var local = transform.InverseTransformPoint(point.position);
        var scale = transform.lossyScale;
        return new Vector2(local.x * Mathf.Abs(scale.x), local.y * Mathf.Abs(scale.y));
    }

    public float ExtentAlong(Vector2 dir)
    {
        var half = HalfSize;
        return Mathf.Abs(dir.x) * half.x + Mathf.Abs(dir.y) * half.y;
    }

    public bool Blocked(Vector2 pos, float angle = 0f)
    {
        if (blockMask.value == 0) return false;
        var size = HalfSize * 1.9f;
        var filter = new ContactFilter2D { useLayerMask = true, layerMask = blockMask, useTriggers = false };
        _overlaps.Clear();
        Physics2D.OverlapBox(pos, size, angle, filter, _overlaps);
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
        if (_separating && !TouchesCarrier())
        {
            _separating = false;
            SetIgnore(false);
        }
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
            if (target == null || target == _entity || IsCarrierSide(target) || _hitThisFlight.Contains(target)) continue;
            _hitThisFlight.Add(target);
            Damage(target, velocity, col.ClosestPoint(transform.position), damagePerSpeed);
            SelfDamage(velocity, transform.position);
        }
    }

    private void OnCollisionEnter2D(Collision2D other)
    {
        if (IsHeld || FliesThrough(other)) return;
        if (IsCarrierSide(other.collider.GetComponentInParent<AbstractEntity>())) return;
        float speed = _lastVelocity.magnitude;
        if (speed >= minSoundSpeed)
        {
            PlaySound(impactSound);
            if (_coat) _coat.Shake(Mathf.Clamp01(speed / (minImpactSpeed * 2f)) * 0.5f);
        }
        if (speed < minImpactSpeed) return;

        var target = other.collider.GetComponentInParent<AbstractEntity>();
        var point = other.contactCount > 0 ? other.GetContact(0).point : (Vector2)transform.position;
        if (target != null && target != _entity && !IsCarrierSide(target) && !_hitThisFlight.Contains(target))
        {
            _hitThisFlight.Add(target);
            Damage(target, _lastVelocity, point, damagePerSpeed);
        }
        SelfDamage(_lastVelocity, point);
    }

    private bool FliesThrough(Collision2D other)
    {
        if (!other.collider.usedByEffector || !other.collider.TryGetComponent(out PlatformEffector2D platform) || !platform.useOneWay) return false;
        if (other.contactCount == 0) return true;
        var contact = other.GetContact(0);
        Vector2 up = platform.transform.rotation * Quaternion.Euler(0f, 0f, platform.rotationalOffset) * Vector3.up;
        bool landed = contact.enabled && Vector2.Dot(contact.normal, up) >= PlatformTopDot && Vector2.Dot(_lastVelocity, up) < 0f;
        return !landed;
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
        if (IsHeld || _separating) SetIgnore(false);
        _separating = false;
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
