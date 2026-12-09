using System;
using Controllers;
using UnityEngine;

namespace Systems
{
    public class CarrySystem : BaseSystem, IDisposable
    {
        private static readonly string[] Pivots = { "LeftPivot", "RightPivot" };

        private CarryComponent _carry;
        private HandsRotatoningSystem _hands;
        private AnimationComponentsComposer _composer;
        private AttackComponent _attack;
        private MoveComponent _move;
        private HealthComponent _health;
        private ControllersBaseFields _baseFields;
        private IInputProvider _input;
        private InteractionHandleSystem _interaction;
        private bool _interactionWasActive;

        private Action<InputContext> _onAttackStarted;
        private Action<InputContext> _onAttackCanceled;
        private Action<HitInfo> _onTakeHit;

        private Vector2 _aimDir = Vector2.right;
        private Vector2 _boxPos;
        private Vector2 _placeFrom;
        private Vector2 _placeTo;
        private float _phaseTime;
        private bool _handsTaken;
        private float _speedScale = 1f;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _carry = owner.GetControllerComponent<CarryComponent>();
            _hands = owner.GetControllerSystem<HandsRotatoningSystem>();
            _composer = owner.GetControllerComponent<AnimationComponentsComposer>();
            _attack = owner.GetControllerComponent<AttackComponent>();
            _move = owner.GetControllerComponent<MoveComponent>();
            _health = owner.GetControllerComponent<HealthComponent>();
            _baseFields = owner.GetControllerComponent<ControllersBaseFields>();
            _input = owner.GetControllerSystem<IInputProvider>();
            _interaction = owner.GetControllerSystem<InteractionHandleSystem>();

            _onAttackStarted = _ => OnAttackStarted();
            _onAttackCanceled = _ => OnAttackCanceled();
            _onTakeHit = OnTakeHit;

            var state = _input.GetState();
            state.Attack.started += _onAttackStarted;
            state.Attack.canceled += _onAttackCanceled;
            if (_health != null) _health.OnTakeHit += _onTakeHit;

            owner.OnLateUpdate += Update;
        }

        public bool CanPickUp(Carryable target) =>
            IsActive && target && _carry.held == null && _carry.phase == CarryPhase.None;

        public void PickUp(Carryable target)
        {
            if (!CanPickUp(target)) return;

            _carry.held = target;
            _carry.phase = CarryPhase.Reach;
            _carry.isCharging = false;
            _phaseTime = 0f;
            _aimDir = new Vector2(transform.FacingSign(), 0f);
            _boxPos = target.transform.position;

            target.Grab(owner);
            TakeHands();
            _speedScale = target.speedMultiplier;
            _move.speedMultiplierDynamic *= _speedScale;
        }

        public void Drop(Vector2 velocity, float angularVelocity = 0f, bool thrown = false)
        {
            var target = _carry.held;
            if (ReferenceEquals(target, null)) return;

            _carry.held = null;
            _carry.phase = CarryPhase.None;
            _carry.isCharging = false;

            if (target) target.Release(velocity, angularVelocity, thrown ? owner : null);
            _move.speedMultiplierDynamic /= _speedScale;
            _speedScale = 1f;
            ReleaseHands();
        }

        public override void OnUpdate()
        {
            var target = _carry.held;
            if (ReferenceEquals(target, null))
                return;

            if (!target || !target.isActiveAndEnabled)
            {
                Drop(Vector2.zero);
                return;
            }

            _phaseTime += Time.deltaTime;
            UpdateAim();

            switch (_carry.phase)
            {
                case CarryPhase.Reach:
                    Reach(target);
                    break;
                case CarryPhase.Hold:
                    Hold(target);
                    break;
                case CarryPhase.Place:
                    Place(target);
                    break;
            }
        }

        private void Reach(Carryable target)
        {
            float t = Mathf.Clamp01(_phaseTime / _carry.reachTime);
            float lift = t * t * (3f - 2f * t);
            var hold = HoldPoint(target);
            _boxPos = Vector2.Lerp(target.GrabbedFrom, hold, lift);
            target.MoveTo(_boxPos);

            var grips = target.Grips(ShoulderCenter());
            RotateHand(Side.Left, Vector2.Lerp(Shoulder(Side.Left) + _carry.restOffset, grips.left, Mathf.Clamp01(t * 2f)));
            RotateHand(Side.Right, Vector2.Lerp(Shoulder(Side.Right) + _carry.restOffset, grips.right, Mathf.Clamp01(t * 2f)));

            if (t >= 1f)
            {
                _carry.phase = CarryPhase.Hold;
                _phaseTime = 0f;
            }
        }

        private void Hold(Carryable target)
        {
            var desired = HoldPoint(target);
            var k = 1f - Mathf.Exp(-_carry.followSharpness * Time.deltaTime);
            var next = Vector2.Lerp(_boxPos, desired, k);
            if (!target.Blocked(next)) _boxPos = next;
            target.MoveTo(_boxPos);
            GripHands(target);
        }

        private void Place(Carryable target)
        {
            float t = Mathf.Clamp01(_phaseTime / _carry.placeTime);
            float s = t * t * (3f - 2f * t);
            _boxPos = Vector2.Lerp(_placeFrom, _placeTo, s);
            target.MoveTo(_boxPos);
            GripHands(target);

            if (t >= 1f)
                Drop(Vector2.zero);
        }

        private void GripHands(Carryable target)
        {
            var grips = target.Grips(ShoulderCenter());
            RotateHand(Side.Left, grips.left);
            RotateHand(Side.Right, grips.right);
        }

        private void UpdateAim()
        {
            var cam = ContextManager.Instance.mainCamera;
            if (!cam) return;
            Vector2 world = cam.ScreenToWorldPoint(_input.GetState().Point.ReadValue<Vector2>());
            var raw = world - ShoulderCenter();
            if (raw.sqrMagnitude < 0.0001f) return;
            var k = 1f - Mathf.Exp(-_carry.aimSharpness * Time.deltaTime);
            _aimDir = Vector2.Lerp(_aimDir, raw.normalized, k).normalized;
        }

        private Vector2 HoldPoint(Carryable target)
        {
            float extent = target.ExtentAlong(_aimDir);
            float dist = _carry.holdDistance + extent;
            if (_carry.isCharging)
            {
                float c = Mathf.Clamp01((Time.time - _carry.chargeStart) / _carry.chargeTime);
                dist = Mathf.Lerp(dist, _carry.chargeDistance + extent, c);
            }
            return ShoulderCenter() + _carry.holdOffset + _aimDir * dist;
        }

        private void OnAttackStarted()
        {
            if (_carry.phase != CarryPhase.Hold) return;
            _carry.isCharging = true;
            _carry.chargeStart = Time.time;
        }

        private void OnAttackCanceled()
        {
            if (!_carry.isCharging) return;
            _carry.isCharging = false;

            var target = _carry.held;
            if (target == null || _carry.phase != CarryPhase.Hold) return;

            float held = Time.time - _carry.chargeStart;
            if (held < _carry.tapTime)
            {
                BeginPlace(target);
                return;
            }

            float power = Mathf.Lerp(_carry.minThrow, _carry.maxThrow, Mathf.Clamp01(held / _carry.chargeTime)) * target.throwMultiplier;
            var velocity = _aimDir * power;
            if (_baseFields?.rb) velocity += _baseFields.rb.linearVelocity * 0.5f;
            Drop(velocity, -Mathf.Sign(_aimDir.x) * _carry.throwSpin, true);
        }

        private void BeginPlace(Carryable target)
        {
            _placeFrom = _boxPos;
            float side = Mathf.Abs(_boxPos.x - transform.position.x) > 0.05f ? Mathf.Sign(_boxPos.x - transform.position.x) : transform.FacingSign();
            _placeTo = target.FindPlace(transform.position, side, _carry.placeDistance);
            _carry.phase = CarryPhase.Place;
            _phaseTime = 0f;
        }

        private void OnTakeHit(HitInfo info)
        {
            if (ReferenceEquals(_carry.held, null) || _carry.phase == CarryPhase.None) return;
            var dir = info.AttackVelocity.sqrMagnitude > 0.0001f ? info.AttackVelocity.normalized : new Vector2(transform.FacingSign(), 0f);
            Drop((dir + Vector2.up) * _carry.knockOut, UnityEngine.Random.Range(-_carry.throwSpin, _carry.throwSpin));
        }

        private void TakeHands()
        {
            if (_handsTaken) return;
            _handsTaken = true;
            _attack?.SetPlayersTakeControl(true);
            if (_interaction != null)
            {
                _interactionWasActive = _interaction.IsActive;
                _interaction.IsActive = false;
            }
            if (_composer == null) return;
            foreach (var p in Pivots)
                if (_composer.animations.TryGetValue(p, out var anim) && anim.animator)
                    anim.animator.enabled = false;
            _composer.TakeControl(Pivots);
        }

        private void ReleaseHands()
        {
            if (!_handsTaken) return;
            _handsTaken = false;
            if (_composer != null)
            {
                foreach (var p in Pivots)
                    if (_composer.animations.TryGetValue(p, out var anim) && anim.animator)
                        anim.animator.enabled = true;
                _composer.ReleaseControl(Pivots);
            }
            _attack?.SetPlayersTakeControl(false);
            if (_interaction != null) _interaction.IsActive = _interactionWasActive;
        }

        private void RotateHand(Side side, Vector2 pos) => _hands?.RotateHand(side, pos);

        private Vector2 Shoulder(Side side) => _hands != null ? _hands.GetShoulderPos(side) : (Vector2)transform.position;

        private Vector2 ShoulderCenter() => (Shoulder(Side.Left) + Shoulder(Side.Right)) * 0.5f;

        public override void OnDisable()
        {
            base.OnDisable();
            if (WasInitialized && _carry != null && !ReferenceEquals(_carry.held, null)) Drop(Vector2.zero);
        }

        public void Dispose()
        {
            owner.OnLateUpdate -= Update;
            var state = _input?.GetState();
            if (state != null)
            {
                state.Attack.started -= _onAttackStarted;
                state.Attack.canceled -= _onAttackCanceled;
            }
            if (_health != null) _health.OnTakeHit -= _onTakeHit;
        }
    }

    public enum CarryPhase
    {
        None,
        Reach,
        Hold,
        Place
    }

    [Serializable]
    public class CarryComponent : IComponent
    {
        [Header("Hold")]
        public float reachTime = 0.18f;
        public float holdDistance = 0.25f;
        public Vector2 holdOffset = new(0f, -0.2f);
        public Vector2 restOffset = new(0f, -0.4f);
        public float followSharpness = 18f;
        public float aimSharpness = 12f;

        [Header("Throw")]
        public float tapTime = 0.2f;
        public float chargeTime = 0.8f;
        public float chargeDistance = 0.05f;
        public float minThrow = 4f;
        public float maxThrow = 14f;
        public float throwSpin = 90f;

        [Header("Place")]
        public float placeTime = 0.2f;
        public float placeDistance = 0.25f;

        [Header("Hit")]
        public float knockOut = 3f;

        [NonSerialized] public Carryable held;
        [NonSerialized] public CarryPhase phase;
        [NonSerialized] public bool isCharging;
        [NonSerialized] public float chargeStart;

        public bool IsCarrying => held != null;
    }
}
