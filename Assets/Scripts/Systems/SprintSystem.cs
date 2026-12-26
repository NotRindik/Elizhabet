using System;
using Controllers;
using States;
using UnityEngine;

namespace Systems
{
    public class SprintSystem : BaseSystem, IDisposable, IStopCoroutineSafely
    {
        private const string SpeedSource = "Sprint";

        private SprintComponent _sprint;
        private MoveComponent _move;
        private GroundingComponent _grounding;
        private DashComponent _dash;
        private SlideComponent _slide;
        private WallRunComponent _wallRun;
        private WallEdgeClimbComponent _wallEdge;
        private SurfaceRunComponent _surfaceRun;
        private SwingBarComponent _swingBar;
        private CarryComponent _carry;
        private FsmComponent _fsm;
        private ControllersBaseFields _baseFields;
        private RendererCollection _renderers;

        private float _lostTime;
        private float _blockedTime;
        private bool _hairTinted;

        private bool IsParkour => _wallRun.wallRunProcess != null || _surfaceRun.isRunning || _swingBar.isHanging;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _sprint = owner.GetControllerComponent<SprintComponent>();
            _move = owner.GetControllerComponent<MoveComponent>();
            _grounding = owner.GetControllerComponent<GroundingComponent>();
            _dash = owner.GetControllerComponent<DashComponent>();
            _slide = owner.GetControllerComponent<SlideComponent>();
            _wallRun = owner.GetControllerComponent<WallRunComponent>();
            _wallEdge = owner.GetControllerComponent<WallEdgeClimbComponent>();
            _surfaceRun = owner.GetControllerComponent<SurfaceRunComponent>();
            _swingBar = owner.GetControllerComponent<SwingBarComponent>();
            _carry = owner.GetControllerComponent<CarryComponent>();
            _fsm = owner.GetControllerComponent<FsmComponent>();
            _baseFields = owner.GetControllerComponent<ControllersBaseFields>();
            _renderers = owner.GetControllerComponent<RendererCollection>();

            owner.OnUpdate += UpdateLook;
            owner.OnFixedUpdate += Timers;
        }

        public void StartSprint(float direction)
        {
            _sprint.momentum = _sprint.momentumTime;
            if (!IsActive)
                return;

            _lostTime = 0f;
            _blockedTime = 0f;
            _sprint.direction = direction;
            _sprint.isFlying = false;
            _sprint.isSprint = true;
            _move.SetSpeedMultiplier(SpeedSource, _sprint.speedMultiplier);
            _baseFields.rb.linearVelocityX = direction * _move.speed * _sprint.speedMultiplier;
        }

        public void Fly(float direction)
        {
            _sprint.momentum = _sprint.flyMomentumTime;
            if (!IsActive)
                return;

            _lostTime = 0f;
            _blockedTime = 0f;
            _sprint.direction = direction;
            _sprint.isFlying = true;
            _sprint.isSprint = true;
            _move.SetSpeedMultiplier(SpeedSource, _sprint.speedMultiplier);
        }

        public void StopSprint()
        {
            _sprint.isFlying = false;
            if (!_sprint.isSprint)
                return;

            _sprint.isSprint = false;
            _move.RemoveSpeedMultiplier(SpeedSource);
            _dash.ghostTrail.StopTrail();
        }

        public void StopCoroutineSafely() => StopSprint();

        private void Timers()
        {
            if (!_sprint.isSprint)
            {
                _sprint.momentum = Mathf.Max(0f, _sprint.momentum - Time.fixedDeltaTime);
                return;
            }

            if (!IsActive || _slide.SlideProcess != null || _wallEdge.EdgeStuckProcess != null || _carry.IsCarrying || _fsm.state is TakeHitState)
            {
                StopSprint();
                return;
            }

            _sprint.momentum = Mathf.Max(_sprint.momentum - Time.fixedDeltaTime, _sprint.momentumTime);
            if (IsParkour || _dash.isDash)
            {
                _lostTime = 0f;
                _blockedTime = 0f;
                return;
            }

            float input = _move.direction.x;
            if (_sprint.isFlying)
            {
                if (input != 0f)
                    _sprint.direction = input;
                if (!_grounding.isGround || _baseFields.rb.linearVelocityY > 0.5f)
                    return;
                _sprint.isFlying = false;
            }

            _lostTime = Mathf.Approximately(input, _sprint.direction) ? 0f : _lostTime + Time.fixedDeltaTime;
            bool blocked = _grounding.isGround && Mathf.Abs(_baseFields.rb.linearVelocityX) < 1f;
            _blockedTime = blocked ? _blockedTime + Time.fixedDeltaTime : 0f;

            if (_lostTime > _sprint.releaseTime || _blockedTime > _sprint.blockedTime)
                StopSprint();
        }

        private void UpdateLook()
        {
            if (_wallRun.wallRunProcess != null || _dash.isDash)
                return;

            var hair = _renderers.renderers["Hair"];
            if (_sprint.isSprint)
            {
                _dash.ghostTrail.StartTrail();
                hair.color = Vector4.MoveTowards(hair.color, _sprint.hairColor, _sprint.hairSpeed * Time.deltaTime);
                _hairTinted = true;
            }
            else if (_hairTinted)
            {
                hair.color = Vector4.MoveTowards(hair.color, Color.white, _sprint.hairSpeed * Time.deltaTime);
                _hairTinted = hair.color != Color.white;
            }
        }

        public void Dispose()
        {
            owner.OnUpdate -= UpdateLook;
            owner.OnFixedUpdate -= Timers;
        }
    }

    [System.Serializable]
    public class SprintComponent : IComponent
    {
        public float speedMultiplier = 1.5f;
        public float releaseTime = 0.12f;
        public float blockedTime = 0.15f;
        [Tooltip("Сколько после спринта ещё можно начать бег по стене")]
        public float momentumTime = 0.3f;
        [Tooltip("То же самое после прыжка со стены или турника")]
        public float flyMomentumTime = 1.2f;
        public Color hairColor = new Color(0.25f, 0.8f, 1f);
        public float hairSpeed = 8f;

        [NonSerialized] public bool isSprint;
        [NonSerialized] public bool isFlying;
        [NonSerialized] public float direction;
        [NonSerialized] public float momentum;

        public bool HasMomentum => isSprint || momentum > 0f;
    }
}
