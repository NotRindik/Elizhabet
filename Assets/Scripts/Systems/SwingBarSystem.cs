using System;
using System.Collections.Generic;
using Assets.Scripts;
using Controllers;
using DG.Tweening;
using States;
using UnityEngine;

namespace Systems
{
    public class SwingBarSystem : BaseSystem, IDisposable
    {
        private SwingBarComponent _swing;
        private MoveComponent _move;
        private GroundingComponent _grounding;
        private DashComponent _dash;
        private JumpComponent _jump;
        private WallRunComponent _wallRun;
        private InventoryComponent _inventory;
        private ControllersBaseFields _baseFields;
        private PivotsComponent _pivots;
        private SprintSystem _sprintSystem;

        private readonly List<Collider2D> _hits = new(8);
        private ContactFilter2D _filter;
        private Action<InputContext> _jumpHandler;
        private IInputProvider _input;
        private SwingBar _found;
        private SwingBar _bar;
        private SwingBar _lastBar;
        private Item _hiddenItem;
        private Vector2 _grip;
        private Vector2 _target;
        private float _angle;
        private float _speed;
        private float _length;
        private float _cooldown;

        private Vector2 Hands => _baseFields.rb.position + Vector2.up * _swing.armLength;
        private Vector2 Tangent => new(Mathf.Cos(_angle), Mathf.Sin(_angle));

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _swing = owner.GetControllerComponent<SwingBarComponent>();
            _move = owner.GetControllerComponent<MoveComponent>();
            _grounding = owner.GetControllerComponent<GroundingComponent>();
            _dash = owner.GetControllerComponent<DashComponent>();
            _jump = owner.GetControllerComponent<JumpComponent>();
            _wallRun = owner.GetControllerComponent<WallRunComponent>();
            _inventory = owner.GetControllerComponent<InventoryComponent>();
            _baseFields = owner.GetControllerComponent<ControllersBaseFields>();
            _pivots = owner.GetControllerComponent<PivotsComponent>();
            _sprintSystem = owner.GetControllerSystem<SprintSystem>();
            _input = owner.GetControllerSystem<IInputProvider>();
            _filter = new ContactFilter2D { useTriggers = true };
            _filter.SetLayerMask(Physics2D.AllLayers);

            _jumpHandler = c => JumpOff();
            _input.GetState().Jump.started += _jumpHandler;
            owner.OnFixedUpdate += Timers;
        }

        private bool IsDown => _input.GetState().Move.IsValid() && _input.GetState().Move.ReadValue<Vector2>().y < -0.5f;

        public bool CanGrab() => IsActive && !_swing.isHanging && _found && !_grounding.isGround && !IsDown;

        public void Begin()
        {
            var rb = _baseFields.rb;
            _bar = _found;
            _grip = _bar.GetGrip(Hands);
            _swing.isHanging = true;
            _dash.allowDash = true;
            _jump.coyotTime = 0f;
            _jump.isJumpCuted = false;

            Vector2 offset = rb.position - _grip;
            _length = Mathf.Max(0.3f, offset.magnitude);
            _angle = Mathf.Clamp(Mathf.Atan2(offset.x, -offset.y), -1.4f, 1.4f);
            _speed = Mathf.Clamp(Vector2.Dot(rb.linearVelocity, Tangent) / _swing.armLength, -_swing.maxSpeed, _swing.maxSpeed);
            _target = rb.position;
            rb.gravityScale = 0f;
            _pivots.mainPivot.DOKill();
            owner.PlaySound(EntitySoundKeys.LedgeGrab);

            _hiddenItem = _inventory.ActiveItem;
            if (_hiddenItem)
                _hiddenItem.SetVisible(false);
        }

        public void Swing()
        {
            if (!_swing.isHanging)
            {
                if (CanGrab())
                    Begin();
                return;
            }
            if (!_bar || !_bar.isActiveAndEnabled || IsDown)
            {
                Drop();
                return;
            }

            var rb = _baseFields.rb;
            float dt = Time.fixedDeltaTime;
            float shift = Vector2.Distance(rb.position, _target);
            if (shift > 1f)
            {
                End();
                rb.linearVelocity = Vector2.zero;
                return;
            }
            if (shift > 0.12f)
            {
                Vector2 offset = rb.position - _grip;
                _angle = Mathf.Atan2(offset.x, -offset.y);
                _speed *= -0.35f;
            }

            float input = _move.direction.x;
            bool along = Mathf.Abs(_speed) < 0.8f || Mathf.Approximately(Mathf.Sign(_speed), input);
            float force = -_swing.gravity / _swing.armLength * Mathf.Sin(_angle) - _speed * _swing.damping;
            if (input != 0f && along && Mathf.Abs(_angle) < _swing.maxAngle * Mathf.Deg2Rad)
                force += input * _swing.pump;

            _speed = Mathf.Clamp(_speed + force * dt, -_swing.maxSpeed, _swing.maxSpeed);
            _angle += _speed * dt;
            _length = Mathf.MoveTowards(_length, _swing.armLength, 4f * dt);

            _target = _grip + new Vector2(Mathf.Sin(_angle), -Mathf.Cos(_angle)) * _length;
            rb.gravityScale = 0f;
            rb.linearVelocity = (_target - rb.position) / dt;
        }

        public void Look()
        {
            if (!_swing.isHanging)
                return;
            float angle = Vector2.SignedAngle(Vector2.up, _grip - (Vector2)transform.position);
            _pivots.mainPivot.localRotation = Quaternion.Euler(0f, 0f, angle * transform.FacingSign());
        }

        private void JumpOff()
        {
            if (!_swing.isHanging)
                return;

            Vector2 velocity = Tangent * (_speed * _swing.armLength * _swing.launch);
            End();
            velocity.y = Mathf.Max(velocity.y, 0f) * 0.5f + _swing.jumpUp;
            _baseFields.rb.linearVelocity = velocity;
            _wallRun.canWallRun = true;
            if (Mathf.Abs(velocity.x) > _move.speed * 0.8f)
                _sprintSystem.Fly(Mathf.Sign(velocity.x));
            owner.PlaySound(EntitySoundKeys.Jump);
        }

        private void Drop()
        {
            Vector2 velocity = Tangent * (_speed * _swing.armLength);
            End();
            _baseFields.rb.linearVelocity = velocity;
        }

        public void End()
        {
            if (!_swing.isHanging)
                return;

            _swing.isHanging = false;
            _lastBar = _bar;
            _bar = null;
            _found = null;
            _cooldown = _swing.cooldown;
            _baseFields.rb.gravityScale = 1f;
            _pivots.mainPivot.DOKill();
            _pivots.mainPivot.DOLocalRotate(Vector3.zero, 0.2f).SetEase(Ease.OutSine);
            if (_hiddenItem)
                _hiddenItem.SetVisible(true);
            _hiddenItem = null;
        }

        private void Timers()
        {
            if (!IsActive || _swing.isHanging)
                return;

            _cooldown -= Time.fixedDeltaTime;
            if (_grounding.isGround)
            {
                _found = null;
                return;
            }

            var near = FindBar();
            if (near)
                _found = near;
            else if (_found && Vector2.Distance(_found.GetGrip(Hands), Hands) > 1f)
                _found = null;
        }

        private SwingBar FindBar()
        {
            int count = Physics2D.OverlapCircle(Hands, _swing.grabRadius, _filter, _hits);
            for (int i = 0; i < count; i++)
                if (_hits[i].TryGetComponent<SwingBar>(out var bar) && (bar != _lastBar || _cooldown <= 0f))
                    return bar;
            return null;
        }

        public void Dispose()
        {
            ((PlayerController)owner).input.GetState().Jump.started -= _jumpHandler;
            owner.OnFixedUpdate -= Timers;
        }
    }

    [System.Serializable]
    public class SwingBarComponent : IComponent
    {
        public float armLength = 0.7f;
        public float grabRadius = 0.3f;
        public float gravity = 11f;
        public float pump = 6f;
        public float damping = 0.35f;
        public float maxSpeed = 8f;
        public float maxAngle = 100f;
        public float launch = 1.7f;
        public float jumpUp = 6.5f;
        public float cooldown = 0.35f;

        [NonSerialized] public bool isHanging;
    }
}
