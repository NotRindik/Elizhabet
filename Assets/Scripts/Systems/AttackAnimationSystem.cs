using System;
using Controllers;
using UnityEngine;

namespace Systems
{
    [System.Serializable]
    public class AttackAnimationSystem : BaseSystem, IDisposable
    {
        private AttackAnimationComponent _attackAnim;
        private AttackComponent _attackComponent;
        private MeleeComponent _meleeComponent;
        private AnimationComponentsComposer _animation;
        private MoveComponent _move;
        private GroundingComponent _grounding;

        private const string MoveSource = "Attack";
        private const float AnimEnd = 0.9f;

        private bool _isAttackAnim
        {
            get => _attackAnim.isAttackAnim;
            set
            {
                _attackAnim.isAttackAnim = value;
            }
        }

        public Action OnAnimEnd;
        public Action OnDamageWindowStart;
        public Action<SwingPath, float, float> OnSwing;
        public Action OnDamageWindowEnd;

        private Vector2 _damageWindow;
        private bool _hasDamageWindow;
        private bool _damageOpen;
        private bool _damageDone;

        private const string HoldSource = "LungeHold";
        private readonly System.Collections.Generic.Dictionary<AnimationStateConfig, SwingPath> _paths = new();
        private AbstractEntity _holder;
        private AnimationStateConfig _state;
        private bool _held;
        private bool _waitForLunge;

        public SwingPath Path { get; private set; }
        public Vector2 DamageWindow => _damageWindow;
        public bool HasDamageWindow => _hasDamageWindow;

        public bool IsAttacking => _attackAnim.isAttackAnim;
        public float InputBufferTime => _attackAnim.inputBufferTime;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _attackAnim = owner.GetControllerComponent<AttackAnimationComponent>();
            _meleeComponent = owner.GetControllerComponent<MeleeComponent>();
            
            ((Item)owner).OnTake += HandleEquip;
            ((Item)owner).OnReferenceClean += HandleUnequip;
            owner.OnLateUpdate += Update;
        }


        private void HandleEquip(AbstractEntity playerOwner)
        {
            _holder = playerOwner;
            _paths.Clear();
            _animation = playerOwner.GetControllerComponent<AnimationComponentsComposer>();
            _attackComponent = playerOwner.GetControllerComponent<AttackComponent>();
            _move = playerOwner.GetControllerComponent<MoveComponent>();
            _grounding = playerOwner.GetControllerComponent<GroundingComponent>();
        }

        private void HandleUnequip()
        {
            if (_animation != null && _attackComponent != null && _attackComponent.actionAnimation != null && _isAttackAnim)
                EndAttack();
            ReleaseMove();
            _move = null;
            _grounding = null;
        }

        public override void OnUpdate()
        {
            _attackAnim.Tick(Time.deltaTime);
            
            if (_isAttackAnim)
            {
                if (Path == null && _hasDamageWindow)
                    Path = FindPath(_state);
                var progress = _animation.GetLayerStateProgressRaw("Action", _playingState);
                UpdateDamageWindow(Path != null ? SwingPath.Progress(_animation, _state) : progress);
                if (!_isAttackAnim)
                    return;
                if (progress >= AnimEnd)
                {
                    UpdateDamageWindow(1f);
                    CloseDamageWindow();
                    ReleaseMove();
                    OnAnimEnd?.Invoke();
                    _isAttackAnim = false;
                }
                else
                {
                    SlowMove(progress);
                }
            }
        }

        private string _playingState;

        private void SlowMove(float progress)
        {
            if (_move == null)
                return;

            bool grounded = _grounding == null || _grounding.IsReallyGrounded;
            float multiplier = grounded ? _attackAnim.groundMoveMultiplier : _attackAnim.airMoveMultiplier;

            float from = Mathf.Min(_attackAnim.recoveryFrom, AnimEnd - 0.01f);
            if (progress > from)
                multiplier = Mathf.Lerp(multiplier, 1f, (progress - from) / (AnimEnd - from));

            _move.SetSpeedMultiplier(MoveSource, multiplier);
        }

        private void ReleaseMove() => _move?.RemoveSpeedMultiplier(MoveSource);

        private void UpdateDamageWindow(float progress)
        {
            if (!_hasDamageWindow || _damageDone)
                return;

            if (!_damageOpen)
            {
                if (progress < _damageWindow.x)
                    return;

                HoldForLunge(_waitForLunge && _attackComponent.isLunging);
                if (_held)
                    return;

                _damageOpen = true;
                OnDamageWindowStart?.Invoke();
            }

            if (Path != null)
                OnSwing?.Invoke(Path, Mathf.Min(progress, _damageWindow.y), Path.Duration / Mathf.Max(0.01f, _meleeComponent.attackSpeed));

            if (progress >= _damageWindow.y)
                CloseDamageWindow();
        }

        private void HoldForLunge(bool hold)
        {
            if (_held == hold)
                return;
            _held = hold;
            if (hold)
                _animation.SetSpeed(HoldSource, 0f, SwingParts());
            else
                _animation.ClearSpeed(HoldSource);
        }

        private string[] SwingParts()
        {
            var parts = new System.Collections.Generic.List<string>(_attackAnim.partsToLock);
            var state = _animation.GetLayerStateConfig("Action");
            if (state != null)
                foreach (var part in state.parts)
                    if (!parts.Contains(part.partName))
                        parts.Add(part.partName);
            return parts.ToArray();
        }

        private SwingPath FindPath(AnimationStateConfig state)
        {
            if (_paths.TryGetValue(state, out var path))
                return path;
            var hands = _holder.GetControllerSystem<ColorPositioningSystem>();
            var root = _holder.GetControllerComponent<HandRotatorsComponent>()?.right;
            if (hands == null || !root || !hands.TryGetLocal(ColorPosNameConst.RIGHT_HAND_POS, out var hand, out _, out _))
                return null;
            path = SwingPath.Record(_animation, state, root, hand);
            if (path != null)
                _paths[state] = path;
            return path;
        }

        private void CloseDamageWindow()
        {
            if (_damageOpen)
            {
                _damageOpen = false;
                OnDamageWindowEnd?.Invoke();
            }
            _damageDone = true;
        }

        private void SetupSwing(bool finisher, bool waitForLunge)
        {
            _waitForLunge = waitForLunge;
            var cfg = _animation.GetLayerStateConfig("Action");
            _hasDamageWindow = cfg != null && cfg.stateName == _playingState && cfg.HasDamageWindow;
            _damageWindow = _hasDamageWindow ? cfg.damageWindow : default;
            _damageOpen = false;
            _damageDone = false;
            _state = cfg;
            Path = _hasDamageWindow ? FindPath(cfg) : null;
            _animation.SetSpeed("Attack", _meleeComponent.attackSpeed, SwingParts());
            if (_meleeComponent != null)
                _meleeComponent.isFinisherSwing = finisher;
        }

        public bool BeginAttack()
        {
            if (_attackAnim.CurrentAnimation == null) return false;
            if (_isAttackAnim) return false;

            _playingState = _attackAnim.CurrentAnimation;

            _animation.SetSpeed("Attack", _meleeComponent.attackSpeed, _attackAnim.partsToLock);
            _attackComponent.actionAnimation = _playingState;
            _animation.Tick();
            _isAttackAnim = true;
            _attackComponent.isAttackAnim = true;
            SetupSwing(_attackAnim.IsFinisherStep, true);

            _attackAnim.Advance();
            return true;
        }
        
        public bool BeginPogoAttack()
        {
            if (_attackAnim.pogoAnim == "") return false;
            if (_isAttackAnim) return false;

            _playingState = _attackAnim.pogoAnim;

            _animation.SetSpeed("Attack", _meleeComponent.attackSpeed, _attackAnim.partsToLock);
            _attackComponent.actionAnimation = _playingState;
            _animation.Tick();
            _isAttackAnim = true;
            _attackComponent.isAttackAnim = true;
            SetupSwing(false, false);
            return true;
        }

        public void EndAttack()
        {
            ReleaseMove();
            _hasDamageWindow = false;
            _damageOpen = false;
            if (_meleeComponent != null)
                _meleeComponent.isFinisherSwing = false;
            _isAttackAnim = false;
            if (_animation == null || _attackComponent == null)
                return;
            _held = false;
            _animation.ClearSpeed(HoldSource);
            _animation.ClearSpeed("Attack");
            _attackComponent.actionAnimation = null;
            _animation.Tick();
            _attackComponent.isAttackAnim = false;
            _isAttackAnim = false;
        }

        public void Dispose()
        {
            ReleaseMove();
            owner.OnLateUpdate -= Update;
            ((Item)owner).OnTake -= HandleEquip;
            ((Item)owner).OnReferenceClean -= HandleUnequip;
        }
    }
    
    
    [System.Serializable]
    public class AttackAnimationComponent : IComponent
    {
        public string[] combo;
        public string pogoAnim;
        public float comboResetTime = 0.6f;
        public float inputBufferTime = 0.3f;
        [Range(0f, 1f)] public float groundMoveMultiplier = 0.15f;
        [Range(0f, 1f)] public float airMoveMultiplier = 0.85f;
        [Range(0f, 1f)] public float recoveryFrom = 0.6f;
        public bool lastHitIsFinisher = true;
        public string[] partsToLock = { "LeftPivot", "RightHand", "& Eizhabethth" };
        public bool isAttackAnim;
        private int _index;
        private float _resetTimer;
        private bool _timerActive;

        public string CurrentAnimation =>
            combo != null && combo.Length > 0 ? combo[_index] : null;

        public bool IsFinisherStep =>
            lastHitIsFinisher && combo != null && combo.Length >= 3 && _index == combo.Length - 1;

        public void Advance()
        {
            if (combo == null || combo.Length == 0)
                return;

            _index = (_index + 1) % combo.Length;
            _resetTimer = comboResetTime;
            _timerActive = true;
        }

        public void Tick(float deltaTime)
        {
            if (!_timerActive || isAttackAnim)
                return;

            _resetTimer -= deltaTime;
            if (_resetTimer <= 0f)
                ResetCombo();
        }

        public void ResetCombo()
        {
            _index = 0;
            _timerActive = false;
        }
    }

}

