using System;
using System.Collections;
using Assets.Scripts;
using Controllers;
using States;
using UnityEngine;

namespace Systems
{
    public class WallRunSystem : BaseSystem, IDisposable, IStopCoroutineSafely
    {
        private WallRunComponent _wallRunComponent;
        private GroundingComponent _groundingComponent;
        private LedgeClimbSystem _wallEdge;
        private WallEdgeClimbComponent _wallEdgeClimbComponent;
        private DashComponent _dashComponent;
        private ControllersBaseFields _baseFields;
        private RendererCollection _spriteSynchronizer;
        private IInputProvider _inputProvider;
        private FSMSystem _fsmSystem;

        private SpriteFlipSystem _spriteFlipSystem;
        private SprintSystem _sprintSystem;
        private Coroutine _defaultColorProcess;
        private Coroutine _coyotoTimeProcess;
        
        private float direction;

        private float elapsed;

        private const float HandHeight = 0.3f;
        private const float LegHeight = -0.35f;
        private float BodyHalfWidth => Mathf.Max(_baseFields.collider[0].bounds.extents.x, _baseFields.collider[1].bounds.extents.x);
        
        private float WallRunDistance => Mathf.Max(0f, _wallRunComponent.wallRunDistance - (_wallRunComponent.punishCoeff+0.2f) * _wallRunComponent.sameWallRunCount);
        private float WallRunDuration => Mathf.Max(0.01f, _wallRunComponent.wallRunDuration - _wallRunComponent.punishCoeff * _wallRunComponent.sameWallRunCount);



        private Color orange = new Color(1.0f, 0.55f, 0.2f);
        private Color red    = new Color(1.0f, 0.0f, 0.0f);
        private Action<InputContext> jumpHandler;
        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);

            _wallRunComponent = owner.GetControllerComponent<WallRunComponent>();
            _groundingComponent = owner.GetControllerComponent<GroundingComponent>();
            _wallEdgeClimbComponent = owner.GetControllerComponent<WallEdgeClimbComponent>();
            _baseFields = owner.GetControllerComponent<ControllersBaseFields>();
            _wallEdge = owner.GetControllerSystem<LedgeClimbSystem>();
            _fsmSystem = owner.GetControllerSystem<FSMSystem>();
            _dashComponent = owner.GetControllerComponent<DashComponent>();
            _spriteSynchronizer = owner.GetControllerComponent<RendererCollection>();
            _inputProvider = owner.GetControllerSystem<IInputProvider>();
            _spriteFlipSystem = owner.GetControllerSystem<SpriteFlipSystem>();
            _sprintSystem = owner.GetControllerSystem<SprintSystem>();

            owner.OnGizmosUpdate += OnGizmosDraw;
            jumpHandler =c =>
            {
                if (_wallRunComponent.wallRunProcess != null || _wallRunComponent.currCoyotoTime > 0)
                {
                    _wallRunComponent.currCoyotoTime = 0;
                    if(_wallRunComponent.wallRunProcess != null)
                        mono.StopCoroutine(_wallRunComponent.wallRunProcess);
                    _wallRunComponent.isJumped = true;
                    owner.PlaySound(EntitySoundKeys.WallJump);
                    _spriteFlipSystem.IsActive = true;
                    _sprintSystem.Fly(-direction);
                    mono.StartCoroutine(FastStop());
                    mono.StartCoroutine(ApplyJumpForceDelayed());

                }
            };
            _inputProvider.GetState().Jump.started += jumpHandler;
            owner.OnUpdate += Timers;
        }
        private IEnumerator ApplyJumpForceDelayed()
        {
            yield return new WaitForFixedUpdate();
            var rb = _baseFields.rb;
            if(_wallRunComponent.oldVelocity != Vector2.zero)
                rb.linearVelocity = _wallRunComponent.oldVelocity;
            _dashComponent.allowDash = true;
            _wallRunComponent.canWallRun = true;
            _dashComponent.ghostTrail.StartTrail();
            rb.gravityScale = 1;
            float t = Mathf.Clamp01(elapsed / WallRunDuration);

            rb.AddForce(new Vector2(-direction * _wallRunComponent.jumpAwayForce, _wallRunComponent.jumpUpForce) * (t), ForceMode2D.Impulse);
        }
        public override void OnUpdate()
        {
            if (_wallRunComponent.wallRunProcess == null)
            {
                _wallRunComponent.canWallRun = false;
                _wallRunComponent.fallAfterRun = false;
                _wallRunComponent.wallRunProcess = mono.StartCoroutine(WallRunProcess());
            }
        }

        public void Timers()
        {
            if (_wallRunComponent.isJumped && _baseFields.rb.linearVelocityY <= 0)
            {
                _dashComponent.ghostTrail.StopTrail();
            }

            if ((_groundingComponent.isGround || _wallEdgeClimbComponent.EdgeStuckProcess != null))
            {
                _wallRunComponent.canWallRun = true;
                _wallRunComponent.isJumped = false;
                direction = 0;
                _wallRunComponent.sameWallRunCount = 0;
            }


            if (_wallRunComponent.wallRunProcess != null && CanGrabLedge())
                GrabLedge();
        }

        private bool CanGrabLedge() => _wallEdge.IsActive && _wallEdge.WantsGrab() && _wallEdge.CanGrabLedge();

        private void GrabLedge()
        {
            StopCoroutineSafely();
            _fsmSystem.SetState(new WallLeangeClimb((EntityController)owner));
        }

        private RaycastHit2D WallHit(float side, float height, float extraDist)
        {
            var origin = _baseFields.rb.position + Vector2.up * height;
            return Physics2D.Raycast(origin, Vector2.right * side, BodyHalfWidth + extraDist, _wallRunComponent.wallLayer);
        }

        private IEnumerator WaitFixed(float time)
        {
            for (float t = 0f; t < time; t += Time.fixedDeltaTime)
                yield return new WaitForFixedUpdate();
        }

        public bool CanStartWallRun()
        {
            float side = transform.FacingSign();
            return !_groundingComponent.isGround && WallHit(side, HandHeight, 0.12f) && WallHit(side, LegHeight, 0.12f);
        }

        private IEnumerator WallRunProcess()
        {
            var rb = _baseFields.rb;
            if(!Mathf.Approximately(direction, transform.FacingSign()))
                direction = transform.FacingSign();
            else
            {
                _wallRunComponent.sameWallRunCount++;
            }
            if (_defaultColorProcess != null)
            {
                mono.StopCoroutine(_defaultColorProcess);
                _defaultColorProcess = null;
            }
            elapsed = 0f;
            owner.PlaySound(EntitySoundKeys.WallGrab);
            rb.gravityScale = 0f;
            rb.linearVelocityY += 4f;
            _wallRunComponent.isJumped = false;
            _spriteFlipSystem.IsActive = false;
            yield return WaitFixed(0.05f);
            _dashComponent.allowDash = false;
            _dashComponent.ghostTrail.StartTrail();
            _wallRunComponent.oldVelocity = Vector2.zero;
            Vector2 startPos = rb.position;
            Vector2 targetPos = startPos + Vector2.up * WallRunDistance;
            _wallRunComponent.currCoyotoTime = _wallRunComponent.coyotoTime;
            while (elapsed < WallRunDuration && !Mathf.Approximately(rb.position.y, targetPos.y))
            {
                if (CanGrabLedge())
                {
                    GrabLedge();
                    yield break;
                }

                _wallRunComponent.isWallValid = WallHit(direction, HandHeight, 0.2f) && WallHit(direction, LegHeight, 0.2f);

                bool isCeiling = Physics2D.Raycast(rb.position + Vector2.up * HandHeight, Vector2.up, 0.4f, _wallRunComponent.wallLayer);
                if (isCeiling || !_wallRunComponent.isWallValid)
                {
                    break;
                }

                float t = elapsed / WallRunDuration;

                if (t >= 0f && t < 0.1f)
                {
                    // t от 0 до 0.2 → нормализуем t к [0..1] делением на 0.2
                    float tNorm = t / 0.1f;
                    _spriteSynchronizer.renderers["Hair"].color = Color.Lerp(Color.white, orange, tNorm);   
                }
                else
                {
                    // t от 0.2 до 1 → нормализуем t к [0..1] относительно [0.2..1]
                    float tNorm = (t - 0.1f) / 0.9f;
                    _spriteSynchronizer.renderers["Hair"].color = Color.Lerp(orange, red, tNorm);   
                }
                
                float curveT = Mathf.Sin(t * Mathf.PI * 0.5f);
                Vector2 newPos = new Vector2(rb.position.x, Mathf.Lerp(startPos.y, targetPos.y, curveT));
                rb.MovePosition(newPos);
                elapsed += Time.fixedDeltaTime;
                yield return new WaitForFixedUpdate();
            }
            _spriteFlipSystem.IsActive = true;
            if (!_wallRunComponent.isJumped)
            {
                _wallRunComponent.oldVelocity = rb.linearVelocity;
                rb.linearVelocity = new Vector2(0, Mathf.Min(rb.linearVelocity.y, 0));
                _dashComponent.ghostTrail.StopTrail();
            }
            _wallRunComponent.isWallValid = false;
            rb.gravityScale = 1f;
            if(_coyotoTimeProcess!= null && _wallRunComponent.sameWallRunCount >= 1)
                mono.StopCoroutine(_coyotoTimeProcess);
            mono.StartCoroutine(StartCoyotoTime());
            yield return FastStop();
        }

        public IEnumerator MoveTowardColorProccess(Color color,float delta)
        {
            while (_spriteSynchronizer.renderers["Hair"].color != color)
            {
                _spriteSynchronizer.renderers["Hair"].color = Vector4.MoveTowards(_spriteSynchronizer.renderers["Hair"].color,color,delta * Time.deltaTime * 60f);
                yield return null;
            }
            _defaultColorProcess = null;
        }

        public IEnumerator StartCoyotoTime()
        {
            var wait = new WaitForFixedUpdate();
            while (_wallRunComponent.currCoyotoTime > 0)
            {
                _wallRunComponent.currCoyotoTime -= Time.fixedDeltaTime;
                yield return wait;
            }
            _wallRunComponent.fallAfterRun = true;
        }

        public IEnumerator FastStop()
        {
            if (_defaultColorProcess == null)
            {
                _defaultColorProcess = mono.StartCoroutine(MoveTowardColorProccess(new Color(1, 1, 1, 1),0.1f));
            }
            else
            {
                mono.StopCoroutine(_defaultColorProcess);
                _defaultColorProcess = mono.StartCoroutine(MoveTowardColorProccess(new Color(1, 1, 1, 1),0.1f));
            }
            yield return WaitFixed(0.04f);
            _wallRunComponent.wallRunProcess = null;
        }


        public void OnGizmosDraw()
        {
            float direction = transform.FacingSign();
            Vector2 dir = Vector2.right * direction * (BodyHalfWidth + 0.2f);
            bool wallValid = WallHit(direction, HandHeight, 0.2f) && WallHit(direction, LegHeight, 0.2f);
            Gizmos.color = wallValid ? Color.green : Color.white;
            Gizmos.DrawRay(_baseFields.rb.position + Vector2.up * HandHeight, dir);
            Gizmos.DrawRay(_baseFields.rb.position + Vector2.up * LegHeight, dir);
            Gizmos.DrawRay(_baseFields.rb.position + Vector2.up * HandHeight, Vector2.up * 0.4f);
        }
        public void Dispose()
        {
            ((PlayerController)owner).input.GetState().Jump.started -= jumpHandler;
            owner.OnUpdate -= Timers;
        }

        public void StopCoroutineSafely()
        {
            if (_wallRunComponent.wallRunProcess != null)
            {
                mono.StopCoroutine(_wallRunComponent.wallRunProcess);
                mono.StartCoroutine(FastStop());
                                    _wallRunComponent.currCoyotoTime = 0;
                _spriteFlipSystem.IsActive = true;
                _wallRunComponent.isWallValid = false;
                _baseFields.rb.gravityScale = 1f;
                _dashComponent.ghostTrail.StopTrail();
            }
        }
    }

    [System.Serializable]
    public class WallRunComponent : IComponent
    {
        public float coyotoTime = 0.2f;
        public float currCoyotoTime = 0;
        [System.NonSerialized] public bool fallAfterRun;
        public Coroutine wallRunProcess;
        public bool canWallRun;
        public float wallRunDistance = 2f;
        public float wallRunDuration = 0.5f;
        public float jumpAwayForce = 5f;
        public float jumpUpForce = 5f;
        public LayerMask wallLayer;
        public bool isWallValid;
        public bool isJumped = false;
        public float jumpDirection;
        public Vector2 oldVelocity;
        public float punishCoeff = 0.4f;
        public int sameWallRunCount;
    }
}