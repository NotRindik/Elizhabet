using System;
using System.Collections.Generic;
using Assets.Scripts;
using Controllers;
using DG.Tweening;
using States;
using UnityEngine;
using UnityEngine.Rendering;

namespace Systems
{
    public class SurfaceRunSystem : BaseSystem, IDisposable
    {
        private SurfaceRunComponent _run;
        private SprintComponent _sprint;
        private MoveComponent _move;
        private GroundingComponent _grounding;
        private DashComponent _dash;
        private JumpComponent _jump;
        private WallRunComponent _wallRun;
        private ControllersBaseFields _baseFields;
        private PivotsComponent _pivots;
        private SprintSystem _sprintSystem;
        private SpriteFlipSystem _flipSystem;
        private SortingGroup _sorting;

        private readonly List<Collider2D> _hits = new(8);
        private ContactFilter2D _filter;
        private Action<InputContext> _jumpHandler;
        private RunSurface _surface;
        private RunSurface _used;
        private float _direction;
        private float _elapsed;
        private float _lostTime;
        private int _oldOrder;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _run = owner.GetControllerComponent<SurfaceRunComponent>();
            _sprint = owner.GetControllerComponent<SprintComponent>();
            _move = owner.GetControllerComponent<MoveComponent>();
            _grounding = owner.GetControllerComponent<GroundingComponent>();
            _dash = owner.GetControllerComponent<DashComponent>();
            _jump = owner.GetControllerComponent<JumpComponent>();
            _wallRun = owner.GetControllerComponent<WallRunComponent>();
            _baseFields = owner.GetControllerComponent<ControllersBaseFields>();
            _pivots = owner.GetControllerComponent<PivotsComponent>();
            _sprintSystem = owner.GetControllerSystem<SprintSystem>();
            _flipSystem = owner.GetControllerSystem<SpriteFlipSystem>();
            _sorting = owner.GetComponent<SortingGroup>();
            _filter = new ContactFilter2D { useTriggers = true };
            _filter.SetLayerMask(Physics2D.AllLayers);

            _jumpHandler = c => JumpOff();
            owner.GetControllerSystem<IInputProvider>().GetState().Jump.started += _jumpHandler;
            owner.OnFixedUpdate += Timers;
        }

        public bool CanStart()
        {
            var rb = _baseFields.rb;
            return IsActive && !_run.isRunning && _surface && _surface != _used && _sprint.HasMomentum
                   && !_grounding.isGround && rb.linearVelocityY < _run.maxStartUp
                   && Mathf.Approximately(_move.direction.x, transform.FacingSign())
                   && !Physics2D.Raycast(rb.position, Vector2.down, _run.minHeight, _grounding.groundLayer)
                   && !IsWallAhead(transform.FacingSign());
        }

        public void Begin()
        {
            var rb = _baseFields.rb;
            _run.isRunning = true;
            _used = _surface;
            _direction = transform.FacingSign();
            _elapsed = 0f;
            _lostTime = 0f;
            rb.gravityScale = 0f;
            _dash.allowDash = true;
            _jump.coyotTime = 0f;
            _flipSystem.IsActive = false;
            owner.PlaySound(EntitySoundKeys.WallGrab);

            bool front = _surface.plane == RunSurface.Plane.Foreground;
            _oldOrder = _sorting.sortingOrder;
            if (front && _surface.TryGetComponent<Renderer>(out var view))
                _sorting.sortingOrder = Mathf.Max(_oldOrder, view.sortingOrder + 2);

            var pivot = _pivots.mainPivot;
            pivot.DOKill();
            pivot.DOLocalRotate(new Vector3(0f, 0f, front ? -_run.lean * 0.5f : -_run.lean), 0.12f).SetEase(Ease.OutSine);
            pivot.DOScale(front ? new Vector3(1.06f, 1.06f, 1f) : new Vector3(0.96f, 0.92f, 1f), 0.12f);
        }

        public void Run()
        {
            if (!_run.isRunning)
            {
                if (CanStart())
                    Begin();
                return;
            }

            _elapsed += Time.fixedDeltaTime;
            _lostTime = _surface ? 0f : _lostTime + Time.fixedDeltaTime;
            float t = _elapsed / _run.duration;
            bool blocked = _elapsed > 0.06f && Mathf.Abs(_baseFields.rb.linearVelocityX) < 1f;
            if (t >= 1f || blocked || _lostTime > 0.06f || _grounding.isGround || !Mathf.Approximately(_move.direction.x, _direction) || IsWallAhead(_direction))
            {
                End();
                return;
            }

            _baseFields.rb.gravityScale = 0f;
            _baseFields.rb.linearVelocity = new Vector2(_direction * _run.speed, Mathf.Lerp(_run.startUp, -_run.endDown, t));
        }

        public void End()
        {
            if (!_run.isRunning)
                return;

            _run.isRunning = false;
            _baseFields.rb.gravityScale = 1f;
            _flipSystem.IsActive = true;
            _sorting.sortingOrder = _oldOrder;
            var pivot = _pivots.mainPivot;
            pivot.DOKill();
            pivot.localScale = Vector3.one;
            pivot.DOLocalRotate(Vector3.zero, 0.15f);
        }

        private void JumpOff()
        {
            if (!_run.isRunning)
                return;

            End();
            _wallRun.canWallRun = true;
            _baseFields.rb.linearVelocity = new Vector2(_direction * _run.speed, _run.jumpUp);
            _sprintSystem.Fly(_direction);
            owner.PlaySound(EntitySoundKeys.WallJump);
        }

        private void Timers()
        {
            if (!IsActive)
                return;

            _surface = FindSurface();
            if (_grounding.isGround || !_run.isRunning && _surface != _used)
                _used = null;
        }

        private RunSurface FindSurface()
        {
            RunSurface found = null;
            int count = Physics2D.OverlapPoint(_baseFields.rb.position, _filter, _hits);
            for (int i = 0; i < count; i++)
            {
                if (!_hits[i].TryGetComponent<RunSurface>(out var surface))
                    continue;
                if (surface != _used || _run.isRunning)
                    return surface;
                found = surface;
            }
            return found;
        }

        private bool IsWallAhead(float direction)
        {
            var bounds = _baseFields.collider[0].bounds;
            return Physics2D.Raycast(bounds.center, Vector2.right * direction, bounds.extents.x + 0.15f, _wallRun.wallLayer);
        }

        public void Dispose()
        {
            ((PlayerController)owner).input.GetState().Jump.started -= _jumpHandler;
            owner.OnFixedUpdate -= Timers;
        }
    }

    [System.Serializable]
    public class SurfaceRunComponent : IComponent
    {
        public float speed = 8f;
        public float duration = 0.9f;
        public float startUp = 1.6f;
        public float endDown = 2.4f;
        public float jumpUp = 7.5f;
        public float maxStartUp = 3f;
        public float minHeight = 1.15f;
        public float lean = 16f;

        [NonSerialized] public bool isRunning;
    }
}
