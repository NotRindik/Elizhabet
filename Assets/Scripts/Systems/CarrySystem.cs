using System;
using Controllers;
using UnityEngine;

namespace Systems
{
    public class CarrySystem : BaseSystem, IDisposable
    {
        private static readonly string[] Pivots = { "LeftPivot", "RightPivot" };
        private static readonly string[] RightPivots = { "RightPivot" };
        private static readonly string[] LeftPivots = { "LeftPivot" };

        private CarryComponent _carry;
        private HandsRotatoningSystem _hands;
        private HandsRotatoningComponent _handsComponent;
        private AnimationComponentsComposer _composer;
        private AttackComponent _attack;
        private MoveComponent _move;
        private HealthComponent _health;
        private ControllersBaseFields _baseFields;
        private InventoryComponent _inventory;
        private IInputProvider _input;
        private InteractionHandleSystem _interaction;
        private bool _interactionWasActive;

        private Action<InputContext> _onAttackStarted;
        private Action<InputContext> _onAttackCanceled;
        private Action<HitInfo> _onTakeHit;

        private Vector2 _aimDir = Vector2.right;
        private Vector2 _validDir = Vector2.right;
        private Vector2 _boxPos;
        private Vector2 _boxLocal;
        private float _side = 1f;
        private float _boxAngle;
        private float _placeAngle;
        private Vector2 _placeFrom;
        private Vector2 _placeTo;
        private float _phaseTime;
        private bool _handsTaken;
        private bool _oneHand;
        private Side _handSide = Side.Right;
        private string[] HeldPivots => !_oneHand ? Pivots : _handSide == Side.Right ? RightPivots : LeftPivots;
        private readonly WorldProgressBar _bar = new();
        private ThrowTrajectoryPreview _preview;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _carry = owner.GetControllerComponent<CarryComponent>();
            _hands = owner.GetControllerSystem<HandsRotatoningSystem>();
            _handsComponent = owner.GetControllerComponent<HandsRotatoningComponent>();
            _composer = owner.GetControllerComponent<AnimationComponentsComposer>();
            _attack = owner.GetControllerComponent<AttackComponent>();
            _move = owner.GetControllerComponent<MoveComponent>();
            _health = owner.GetControllerComponent<HealthComponent>();
            _baseFields = owner.GetControllerComponent<ControllersBaseFields>();
            _inventory = owner.GetControllerComponent<InventoryComponent>();
            _input = owner.GetControllerSystem<IInputProvider>();
            _interaction = owner.GetControllerSystem<InteractionHandleSystem>();
            var throwSettings = owner.GetControllerComponent<ItemThrowComponent>();
            if (throwSettings != null)
                _preview = new ThrowTrajectoryPreview(throwSettings);

            _onAttackStarted = _ => OnAttackStarted();
            _onAttackCanceled = _ => OnAttackCanceled();
            _onTakeHit = OnTakeHit;

            var state = _input.GetState();
            state.Attack.started += _onAttackStarted;
            state.Attack.canceled += _onAttackCanceled;
            state.ThrowAlt.started += _onAttackStarted;
            state.ThrowAlt.canceled += _onAttackCanceled;
            state.ThrowHold.started += _onAttackStarted;
            state.ThrowHold.canceled += _onAttackCanceled;
            if (_health != null) _health.OnTakeHit += _onTakeHit;

            owner.OnLateUpdate += Update;
        }

        public bool CanPickUp(Carryable target) =>
            IsActive && target && _carry.held == null && _carry.phase == CarryPhase.None && !target.IsStoodOnBy(owner);

        public void PickUp(Carryable target)
        {
            if (!CanPickUp(target)) return;

            _carry.held = target;
            _oneHand = target.grip == CarryGrip.OneHand;
            _handSide = FreeHand();
            _carry.phase = CarryPhase.Reach;
            _carry.isCharging = false;
            _phaseTime = 0f;
            _aimDir = new Vector2(transform.FacingSign(), 0f);
            _validDir = _aimDir;
            _boxPos = target.transform.position;
            _boxLocal = _boxPos - (Vector2)transform.position;
            _boxAngle = 0f;
            _side = _boxPos.x >= ShoulderCenter().x ? 1f : -1f;

            target.Grab(owner);
            target.FaceSide(_side);
            ShowBetweenArms(target);
            TakeHands();
            if (!_oneHand) _move.SetSpeedMultiplier("Carry", target.speedMultiplier);
        }

        public void Drop(Vector2 velocity, float angularVelocity = 0f, bool thrown = false)
        {
            var target = _carry.held;
            if (ReferenceEquals(target, null)) return;

            _carry.held = null;
            _carry.phase = CarryPhase.None;
            _carry.isCharging = false;
            _bar.Hide();
            _preview?.Hide();

            if (target) target.Release(velocity, angularVelocity, thrown ? owner : null);
            _move.RemoveSpeedMultiplier("Carry");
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
                case CarryPhase.Lift:
                    Lift(target);
                    break;
                case CarryPhase.Hold:
                    SwitchHand();
                    Hold(target);
                    break;
                case CarryPhase.Place:
                    Place(target);
                    break;
            }
        }

        private Side FreeHand() => _inventory?.ActiveItem ? Side.Left : Side.Right;

        private void SwitchHand()
        {
            if (!_oneHand) return;
            var hand = FreeHand();
            if (hand == _handSide) return;
            ReleaseHands();
            _handSide = hand;
            TakeHands();
        }

        private void Reach(Carryable target)
        {
            float t = Smooth(_phaseTime / _carry.reachTime);
            var grips = target.Grips(ShoulderCenter());
            RotateHand(Side.Left, Vector2.Lerp(Shoulder(Side.Left) + _carry.restOffset, grips.left, t));
            RotateHand(Side.Right, Vector2.Lerp(Shoulder(Side.Right) + _carry.restOffset, grips.right, t));

            if (_phaseTime >= _carry.reachTime)
                NextPhase(CarryPhase.Lift);
        }

        private void Lift(Carryable target)
        {
            float t = Smooth(_phaseTime / _carry.liftTime);
            UpdateSide(_validDir);
            _boxPos = Vector2.Lerp(target.GrabbedFrom, HoldCenter(target, _validDir), t);
            _boxAngle = Mathf.Lerp(0f, HoldAngle(target, _validDir), t);
            _boxLocal = _boxPos - (Vector2)transform.position;
            target.MoveTo(_boxPos, _boxAngle);
            GripHands(target, _boxPos);

            if (_phaseTime >= _carry.liftTime)
                NextPhase(CarryPhase.Hold);
        }

        private void Hold(Carryable target)
        {
            var pos = HoldCenter(target, _aimDir);
            if (target.Blocked(pos, HoldAngle(target, _aimDir)))
                pos = HoldCenter(target, _validDir);
            else
                _validDir = _aimDir;
            UpdateSide(_validDir);
            pos = HoldCenter(target, _validDir);

            var body = (Vector2)transform.position;
            var k = 1f - Mathf.Exp(-_carry.followSharpness * Time.deltaTime);
            _boxLocal = Vector2.Lerp(_boxLocal, pos - body, k);
            _boxPos = body + _boxLocal;
            _boxAngle = Mathf.Lerp(_boxAngle, HoldAngle(target, _validDir), k);
            target.MoveTo(_boxPos, _boxAngle);
            GripHands(target, _boxPos);
            UpdateBar(target);
        }

        private void UpdateBar(Carryable target)
        {
            if (!_carry.isCharging) return;
            float held = Time.time - _carry.chargeStart;
            if (held < _carry.tapTime) return;
            if (!_bar.IsShown) _bar.Show(target.transform, new Vector3(0f, target.HalfSize.y + _carry.barHeight, 0f));
            _bar.Set(held / _carry.chargeTime);
            UpdatePreview(target, held);
        }

        private void UpdatePreview(Carryable target, float held)
        {
            if (_preview == null) return;
            if (!_carry.showTrajectory)
            {
                _preview.Hide();
                return;
            }
            var body = target.GetComponent<Rigidbody2D>();
            float radius = Mathf.Min(target.HalfSize.x, target.HalfSize.y) * _carry.trajectoryRadiusScale;
            _preview.ShowVelocity(body, target.transform.position, ThrowVelocity(target, held), radius);
        }

        private Vector2 ThrowVelocity(Carryable target, float held)
        {
            float power = Mathf.Lerp(_carry.minThrow, _carry.maxThrow, Mathf.Clamp01(held / _carry.chargeTime)) * target.throwMultiplier;
            var velocity = _aimDir * power;
            if (_baseFields?.rb) velocity += _baseFields.rb.linearVelocity * 0.5f;
            return velocity;
        }

        private void Place(Carryable target)
        {
            float t = Smooth(_phaseTime / _carry.placeTime);
            _boxPos = Vector2.Lerp(_placeFrom, _placeTo, t);
            _boxAngle = Mathf.Lerp(_placeAngle, 0f, t);
            target.MoveTo(_boxPos, _boxAngle);
            GripHands(target, _boxPos);

            if (_phaseTime >= _carry.placeTime)
                Drop(Vector2.zero);
        }

        private Vector2 HoldCenter(Carryable target, Vector2 dir)
        {
            float reach = _carry.holdReach;
            if (_carry.isCharging)
                reach = Mathf.Lerp(reach, _carry.chargeReach, Mathf.Clamp01((Time.time - _carry.chargeStart) / _carry.chargeTime));

            var shoulder = ShoulderCenter();
            float arm = _oneHand ? ArmLength(_handSide) : (ArmLength(Side.Left) + ArmLength(Side.Right)) * 0.5f;
            var anchor = shoulder + dir * (arm * reach);
            var offsets = target.GripOffsets(_side, HoldAngle(target, dir));
            return anchor - (offsets.left + offsets.right) * 0.5f;
        }

        private float HoldAngle(Carryable target, Vector2 dir)
        {
            if (!target.rotateWithHand) return 0f;
            float angle = Mathf.Atan2(dir.y, Mathf.Abs(dir.x)) * Mathf.Rad2Deg;
            return Mathf.Clamp(angle, -target.maxHoldAngle, target.maxHoldAngle) * _side;
        }

        private void UpdateSide(Vector2 dir)
        {
            float goal = dir.x > _carry.sideDeadzone ? 1f : dir.x < -_carry.sideDeadzone ? -1f : Mathf.Sign(_side);
            _side = _carry.sideSwapTime > 0f ? Mathf.MoveTowards(_side, goal, Time.deltaTime / _carry.sideSwapTime) : goal;
        }

        private void GripHands(Carryable target, Vector2 center)
        {
            target.FaceSide(_side);
            var offsets = target.GripOffsets(_side, _boxAngle);
            RotateHand(Side.Left, center + offsets.left);
            RotateHand(Side.Right, center + offsets.right);
        }

        private static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private void NextPhase(CarryPhase phase)
        {
            _carry.phase = phase;
            _phaseTime = 0f;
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
            _bar.Hide();
            _preview?.Hide();

            var target = _carry.held;
            if (target == null || _carry.phase != CarryPhase.Hold) return;

            float held = Time.time - _carry.chargeStart;
            if (held < _carry.tapTime)
            {
                BeginPlace(target);
                return;
            }

            Drop(ThrowVelocity(target, held), -Mathf.Sign(_aimDir.x) * _carry.throwSpin, true);
        }

        private void BeginPlace(Carryable target)
        {
            _placeFrom = _boxPos;
            _placeAngle = _boxAngle;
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
            foreach (var p in HeldPivots)
                if (_composer.animations.TryGetValue(p, out var anim) && anim.animator)
                    anim.animator.enabled = false;
            _composer.TakeControl(HeldPivots);
        }

        private void ReleaseHands()
        {
            if (!_handsTaken) return;
            _handsTaken = false;
            if (_composer != null)
            {
                foreach (var p in HeldPivots)
                    if (_composer.animations.TryGetValue(p, out var anim) && anim.animator)
                        anim.animator.enabled = true;
                _composer.ReleaseControl(HeldPivots);
            }
            _attack?.SetPlayersTakeControl(false);
            if (_interaction != null) _interaction.IsActive = _interactionWasActive;
        }

        private void RotateHand(Side side, Vector2 pos)
        {
            if (_oneHand && side != _handSide) return;
            _hands?.RotateHand(side, pos);
        }

        private void ShowBetweenArms(Carryable target)
        {
            if (_handsComponent == null) return;
            SpriteRenderer front = null;
            int frontMin = int.MinValue;
            foreach (var arm in _handsComponent.handRotatoning.Values)
            {
                if (!arm) continue;
                int min = int.MaxValue;
                SpriteRenderer any = null;
                foreach (var sr in arm.shoulderPivot.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    any ??= sr;
                    min = Mathf.Min(min, sr.sortingOrder);
                }
                if (any == null || min <= frontMin) continue;
                frontMin = min;
                front = any;
            }
            if (front == null) return;
            var group = mono.GetComponentInParent<UnityEngine.Rendering.SortingGroup>();
            target.ShowBetween(group ? group.transform : transform, front.sortingLayerID, frontMin - _carry.sortingOffset);
        }

        private HandRotatoning Arm(Side side) => _handsComponent?.handRotatoning[side];

        private float ArmLength(Side side)
        {
            var arm = Arm(side);
            if (!arm) return 0.5f;
            return Vector2.Distance(arm.shoulderPivot.position, arm.elbowPivot.position) + Vector2.Distance(arm.elbowPivot.position, arm.handTip.position);
        }

        private Vector2 Shoulder(Side side) => _hands != null ? _hands.GetShoulderPos(side) : (Vector2)transform.position;

        private Vector2 ShoulderCenter() => _oneHand ? Shoulder(_handSide) : (Shoulder(Side.Left) + Shoulder(Side.Right)) * 0.5f;

        public override void OnDisable()
        {
            base.OnDisable();
            if (WasInitialized && _carry != null && !ReferenceEquals(_carry.held, null)) Drop(Vector2.zero);
        }

        public void Dispose()
        {
            _move?.RemoveSpeedMultiplier("Carry");
            _bar.Hide();
            _preview?.Destroy();
            owner.OnLateUpdate -= Update;
            var state = _input?.GetState();
            if (state != null)
            {
                state.Attack.started -= _onAttackStarted;
                state.Attack.canceled -= _onAttackCanceled;
                state.ThrowAlt.started -= _onAttackStarted;
                state.ThrowAlt.canceled -= _onAttackCanceled;
                state.ThrowHold.started -= _onAttackStarted;
                state.ThrowHold.canceled -= _onAttackCanceled;
            }
            if (_health != null) _health.OnTakeHit -= _onTakeHit;
        }
    }

    public enum CarryPhase
    {
        None,
        Reach,
        Lift,
        Hold,
        Place
    }

    [Serializable]
    public class CarryComponent : IComponent
    {
        [Header("Hold")]
        public float reachTime = 0.18f;
        public float liftTime = 0.25f;
        [Range(0.2f, 1f)] public float holdReach = 0.85f;
        public Vector2 restOffset = new(0f, -0.4f);
        public float aimSharpness = 12f;
        public float followSharpness = 25f;
        [Range(0f, 0.9f)] public float sideDeadzone = 0.25f;
        public float sideSwapTime = 0.2f;

        [Header("Throw")]
        public float tapTime = 0.2f;
        public float chargeTime = 0.8f;
        [Range(0.2f, 1f)] public float chargeReach = 0.45f;
        public float minThrow = 4f;
        public float maxThrow = 14f;
        public float throwSpin = 90f;
        public float barHeight = 0.15f;
        public bool showTrajectory = true;
        [Range(0f, 1f)] public float trajectoryRadiusScale = 0.8f;

        [Header("Place")]
        public float placeTime = 0.2f;
        public float placeDistance = 0.25f;

        [Header("Hit")]
        public float knockOut = 3f;

        [Header("Render")]
        public int sortingOffset = 1;

        [NonSerialized] public Carryable held;
        [NonSerialized] public CarryPhase phase;
        [NonSerialized] public bool isCharging;
        [NonSerialized] public float chargeStart;

        public bool IsCarrying => held != null;
    }
}
