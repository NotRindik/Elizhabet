using System;
using Assets.Scripts;
using Controllers;
using std;
using DG.Tweening;
using Systems;
using UnityEngine;

public class SpikeBug : EntityController
{
    private ContactDamageSystem _contactDamageSystem = new ContactDamageSystem();

    public AnimationComponent animationComponent;
    public BaseAttackComponent mobAttackComponent;
    public ParticleComponent particleComponent;
    public SpikeBotComponent spikeBot;

    public Action<HitInfo> TakeDamageHandler;

    private enum BotState { Patrol, Alert, Chase, Lost, Stun }

    private const string WalkState = "walk";
    private const string AlertState = "Alert";
    private const string StunState = "Stun";
    private const float Skin = 0.02f;
    private const float GroundProbe = 0.12f;

    private BotState _state;
    private int _sign = 1;
    private Vector2 _normal = Vector2.up;
    private bool _attached;
    private float _speed;
    private float _fallSpeed;
    private float _stateUntil;
    private float _pauseUntil;
    private float _lastSeen;
    private float _visualAngle = 90f;

    private bool _wrapping;
    private Vector2 _wrapCorner;
    private float _wrapAngle;
    private float _wrapTarget;

    private Rigidbody2D _rb;
    private Transform _target;
    private Tween _spin;
    private Tween _hop;

    private Vector2 Tangent => new Vector2(_normal.y, -_normal.x) * _sign;
    private float Radius => spikeBot.radius;
    private float WrapRadius => spikeBot.radius + Skin;

    protected override void Awake()
    {
        base.Awake();
        _rb = baseFields.rb;
        _rb.bodyType = RigidbodyType2D.Kinematic;
        _rb.gravityScale = 0f;
        _rb.linearVelocity = Vector2.zero;

        TakeDamageHandler = where =>
        {
            if (particleComponent.hitParticlePrefab)
                Instantiate(particleComponent.hitParticlePrefab, (Vector3)where.GetHitPos(), Quaternion.identity).Emit(5);
            if (particleComponent.bloodParticlePrefab)
                Instantiate(particleComponent.bloodParticlePrefab, (Vector3)where.GetHitPos(), Quaternion.identity).Emit(20);
            Stun();
        };

        healthComponent.OnTakeHit += TakeDamageHandler;
        _contactDamageSystem.OnContactDamage += OnContactDamage;
        OnFixedUpdate += Tick;
        OnLateUpdate += SyncEye;

        _sign = UnityEngine.Random.value < 0.5f ? -1 : 1;
        AttachToNearest();

        if (spikeBot.body)
            _spin = spikeBot.body
                .DOLocalRotate(new Vector3(0f, 0f, -360f), 1f, RotateMode.LocalAxisAdd)
                .SetEase(Ease.Linear)
                .SetLoops(-1, LoopType.Restart)
                .SetLink(gameObject);

        SetState(BotState.Patrol);
    }

    public void OnContactDamage()
    {
        if (_state == BotState.Stun)
            return;
        _pauseUntil = Mathf.Max(_pauseUntil, Time.time + spikeBot.biteWait);
        _speed = 0f;
    }

    private void Stun()
    {
        _speed = 0f;
        SetState(BotState.Stun);
        _stateUntil = Time.time + spikeBot.stunTime;
    }

    private void SetState(BotState state)
    {
        _state = state;
        switch (state)
        {
            case BotState.Alert:
                _speed = 0f;
                _stateUntil = Time.time + spikeBot.alertTime;
                Play(AlertState);
                PlaySound("Alert");
                _hop?.Kill(true);
                if (spikeBot.body)
                    _hop = spikeBot.body.DOPunchPosition(Vector3.up * spikeBot.alertHop, spikeBot.alertTime * 0.6f, 1, 0f).SetLink(gameObject);
                break;
            case BotState.Stun:
                Play(StunState);
                break;
            default:
                Play(WalkState);
                break;
        }
    }

    private void Play(string state)
    {
        var animator = animationComponent.animator;
        if (animator == null || !animator.HasState(0, Animator.StringToHash(state)))
            return;
        if (animationComponent.currentState == state)
            return;
        animationComponent.Play(state);
    }

    private void Tick()
    {
        float dt = Time.fixedDeltaTime;
        _rb.linearVelocity = Vector2.zero;
        UpdateBrain();

        if (!_attached)
        {
            Fall(dt);
            ApplyRotation(dt);
            return;
        }

        float targetSpeed = TargetSpeed();
        float rate = targetSpeed > _speed ? spikeBot.acceleration : spikeBot.deceleration;
        _speed = Mathf.MoveTowards(_speed, targetSpeed, rate * dt);

        if (_speed > 0f)
            Crawl(_speed * dt);
        else
            _rb.MovePosition(_rb.position);

        ApplyRotation(dt);
    }

    private float TargetSpeed()
    {
        if (Time.time < _pauseUntil)
            return 0f;
        switch (_state)
        {
            case BotState.Patrol: return spikeBot.patrolSpeed;
            case BotState.Chase: return spikeBot.chaseSpeed;
            default: return 0f;
        }
    }

    private void UpdateBrain()
    {
        float now = Time.time;
        switch (_state)
        {
            case BotState.Patrol:
                if (_attached && !_wrapping && LookForTarget())
                    SetState(BotState.Alert);
                break;
            case BotState.Alert:
                if (now >= _stateUntil)
                {
                    _lastSeen = now;
                    SetState(BotState.Chase);
                }
                break;
            case BotState.Chase:
                if (!_wrapping && LookForTarget())
                    _lastSeen = now;
                bool behind = _target != null && Vector2.Dot((Vector2)_target.position - _rb.position, Tangent) < -spikeBot.behindTolerance;
                if (behind || _target == null || now - _lastSeen > spikeBot.loseTime)
                {
                    _target = null;
                    _stateUntil = 0f;
                    SetState(BotState.Lost);
                }
                break;
            case BotState.Lost:
                if (_stateUntil <= 0f)
                {
                    if (_speed <= 0.01f)
                        _stateUntil = now + spikeBot.lostPause;
                }
                else if (now >= _stateUntil)
                {
                    _stateUntil = 0f;
                    SetState(BotState.Patrol);
                }
                break;
            case BotState.Stun:
                if (now >= _stateUntil)
                {
                    _target = null;
                    _stateUntil = 0f;
                    SetState(BotState.Patrol);
                }
                break;
        }
    }

    private bool LookForTarget()
    {
        Vector2 dir = Tangent;
        var hit = Physics2D.Raycast(_rb.position + dir * Radius, dir, spikeBot.sightDistance, spikeBot.sightBlockLayer | spikeBot.targetLayer);
        if (hit.collider == null || !spikeBot.targetLayer.Contains(hit.collider.gameObject.layer))
            return false;
        _target = hit.collider.attachedRigidbody ? hit.collider.attachedRigidbody.transform : hit.collider.transform;
        return true;
    }

    private void Crawl(float step)
    {
        Vector2 pos = _rb.position;

        if (_wrapping)
        {
            _wrapAngle = Mathf.MoveTowards(_wrapAngle, _wrapTarget, step / WrapRadius * Mathf.Rad2Deg);
            Vector2 dir = Dir(_wrapAngle);
            pos = _wrapCorner + dir * WrapRadius;
            _visualAngle = _wrapAngle;
            if (Mathf.Approximately(_wrapAngle, _wrapTarget))
            {
                _wrapping = false;
                _normal = Snap(dir);
            }
            _rb.MovePosition(pos);
            return;
        }

        Vector2 forward = Tangent;
        var wall = Physics2D.Raycast(pos, forward, Radius + step + Skin, spikeBot.surfaceLayer);
        if (wall.collider != null && Vector2.Dot(wall.normal, forward) < -0.7f)
        {
            pos += forward * Mathf.Max(0f, wall.distance - Radius - Skin);
            _normal = Snap(wall.normal);
            _rb.MovePosition(pos);
            return;
        }

        pos += forward * step;

        var ground = Physics2D.Raycast(pos, -_normal, Radius + GroundProbe, spikeBot.surfaceLayer);
        if (ground.collider != null)
        {
            pos = ground.point + _normal * (Radius + Skin);
            _rb.MovePosition(pos);
            return;
        }

        Vector2 below = pos - _normal * (Radius + Skin * 2f);
        var edge = Physics2D.Raycast(below, -forward, Radius * 2f + step + Skin, spikeBot.surfaceLayer);
        if (edge.collider != null && Vector2.Dot(edge.normal, forward) > 0.7f)
        {
            Vector2 surfacePoint = pos - _normal * (Radius + Skin);
            _wrapCorner = edge.point + _normal * Vector2.Dot(surfacePoint - edge.point, _normal);
            _wrapping = true;
            float start = Angle(_normal);
            _wrapTarget = start - 90f * _sign;
            float current = Angle(pos - _wrapCorner);
            float progress = Mathf.Clamp(Mathf.DeltaAngle(start, current) * -_sign, 0f, 90f);
            _wrapAngle = start - progress * _sign;
            _visualAngle = _wrapAngle;
            _rb.MovePosition(_wrapCorner + Dir(_wrapAngle) * WrapRadius);
            return;
        }

        Detach();
        _rb.MovePosition(pos);
    }

    private void Fall(float dt)
    {
        _fallSpeed = Mathf.Min(_fallSpeed + spikeBot.gravity * dt, spikeBot.maxFallSpeed);
        Vector2 pos = _rb.position;
        float step = _fallSpeed * dt;
        var ground = Physics2D.Raycast(pos, Vector2.down, Radius + step + Skin, spikeBot.surfaceLayer);
        if (ground.collider != null && ground.normal.y > 0.7f)
        {
            _normal = Vector2.up;
            _attached = true;
            _fallSpeed = 0f;
            _rb.MovePosition(ground.point + Vector2.up * (Radius + Skin));
            return;
        }
        _rb.MovePosition(pos + Vector2.down * step);
    }

    private void Detach()
    {
        _attached = false;
        _wrapping = false;
        _fallSpeed = 0f;
        _normal = Vector2.up;
    }

    private void AttachToNearest()
    {
        Vector2 pos = _rb.position;
        float best = float.MaxValue;
        Vector2[] dirs = { Vector2.down, Vector2.left, Vector2.right, Vector2.up };
        foreach (var d in dirs)
        {
            var hit = Physics2D.Raycast(pos, d, Radius + spikeBot.attachDistance, spikeBot.surfaceLayer);
            if (hit.collider == null || hit.distance >= best)
                continue;
            best = hit.distance;
            _normal = Snap(hit.normal);
        }
        _attached = best < float.MaxValue;
        if (!_attached)
            _normal = Vector2.up;
        _visualAngle = Angle(_normal);
    }

    private void ApplyRotation(float dt)
    {
        if (!_wrapping)
            _visualAngle = Mathf.MoveTowardsAngle(_visualAngle, Angle(_normal), spikeBot.turnDegreesPerSecond * dt);

        Vector2 up = Dir(_visualAngle);
        Vector2 right = new Vector2(up.y, -up.x) * _sign;
        transform.rotation = Quaternion.LookRotation(Vector3.Cross(right, up), up);

        if (_spin != null)
            _spin.timeScale = _attached ? _speed / (2f * Mathf.PI * spikeBot.rollRadius) : 0f;
    }

    private void SyncEye()
    {
        if (spikeBot.eye && spikeBot.body)
            spikeBot.eye.localRotation = Quaternion.Inverse(spikeBot.body.localRotation);
    }

    private static float Angle(Vector2 v) => Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
    private static Vector2 Dir(float degrees) => new Vector2(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad));

    private static Vector2 Snap(Vector2 n)
    {
        return Mathf.Abs(n.x) > Mathf.Abs(n.y)
            ? new Vector2(Mathf.Sign(n.x), 0f)
            : new Vector2(0f, Mathf.Sign(n.y));
    }

    protected override void ReferenceClean()
    {
        base.ReferenceClean();
        healthComponent.OnTakeHit -= TakeDamageHandler;
        _contactDamageSystem.OnContactDamage -= OnContactDamage;
        OnFixedUpdate -= Tick;
        OnLateUpdate -= SyncEye;
        _spin?.Kill();
        _hop?.Kill();
    }

    private void OnDrawGizmosSelected()
    {
        if (spikeBot == null)
            return;
        Vector2 pos = Application.isPlaying && _rb ? _rb.position : (Vector2)transform.position;
        Vector2 dir = Application.isPlaying ? Tangent : (Vector2)transform.right;
        Gizmos.color = Color.red;
        Gizmos.DrawLine(pos, pos + dir * (Radius + spikeBot.sightDistance));
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(pos, Radius);
    }
}

[Serializable]
public class SpikeBotComponent : IComponent
{
    public Transform body;
    public Transform eye;
    public LayerMask surfaceLayer;
    public LayerMask sightBlockLayer;
    public LayerMask targetLayer;
    public float radius = 0.18f;
    public float rollRadius = 0.3f;
    public float attachDistance = 0.3f;
    public float patrolSpeed = 1.5f;
    public float chaseSpeed = 4f;
    public float acceleration = 10f;
    public float deceleration = 14f;
    public float turnDegreesPerSecond = 900f;
    public float gravity = 30f;
    public float maxFallSpeed = 15f;
    public float sightDistance = 6f;
    public float behindTolerance = 0.3f;
    public float loseTime = 0.6f;
    public float alertTime = 0.5f;
    public float alertHop = 0.15f;
    public float lostPause = 0.6f;
    public float stunTime = 0.8f;
    public float biteWait = 0.3f;
}

public class CustomGravitySystem : BaseSystem , IDisposable
{
    private CustomGravityComponent _customGravityComponent;
    private ControllersBaseFields _baseFields;

    private Rigidbody2D Rb => _baseFields.rb;
    
    public override void Initialize(AbstractEntity owner)
    {
        base.Initialize(owner);
        _customGravityComponent = owner.GetControllerComponent<CustomGravityComponent>();
        _baseFields = owner.GetControllerComponent<ControllersBaseFields>();
        if(_customGravityComponent.autoDisableRb)
            Rb.gravityScale = 0;
        base.owner.OnFixedUpdate += UpdateGravity;
    }

    public void UpdateGravity()
    {
        if(!IsActive)
            return;

        Vector3 customGravity = _customGravityComponent.gravityVector * _customGravityComponent.gravityStrength;
        Rb.AddForce(customGravity, ForceMode2D.Force);
    }
    public void Dispose()
    {
        base.owner.OnFixedUpdate -= UpdateGravity;
    }
}

[Serializable]
public class CustomGravityComponent : IComponent
{
    public bool autoDisableRb;

    public Vector3 gravityVector;

    public float gravityStrength;
}
