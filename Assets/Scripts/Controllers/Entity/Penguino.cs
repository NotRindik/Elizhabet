using Assets.Scripts;
using Controllers;
using DG.Tweening;
using System;
using System.Buffers.Text;
using System.Collections;
using System.Linq;
using Systems;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public class PenguinAttackSystem : AttackSystem
{
    public override bool AllowAttack()
    {
        return true;
    }
}
public interface IPoolAble
{
    public bool isPool { get; set; }
}

[System.Serializable]
public class FolowComponent : IComponent
{
    public Transform folow;
}

public class Penguino : EntityController, IPoolAble
{
    private SpriteFlipSystem _flipSystem = new SpriteFlipSystem();
    private MoveSystem _moveSystem = new MoveSystem();
    private FSMSystem _fasmSystem = new FSMSystem();
    private JumpSystem _jumpSystem = new JumpSystem();
    private GroundingSystem _groundingSystem = new GroundingSystem();
    private PlatformSystem _platformSystem = new PlatformSystem();
    private FrictionSystem _frictionSystem = new FrictionSystem();
    private CustomGravitySystem _customGravitySystem = new CustomGravitySystem();
    private PenguinAttackSystem _attackSystem = new PenguinAttackSystem();
    private ManaSystem _manaSystem = new ManaSystem();

    public SpriteFlipComponent flipComponent;
    public MoveComponent moveComponent;
    public AnimationComponent animationComponent;
    public IInputProvider inputProvider = new PenguinAI();
    public FsmComponent FsmComponent = new FsmComponent();
    public PenguinAIComponent penguin = new PenguinAIComponent();
    public FolowComponent folow = new FolowComponent();
    public JumpComponent jumpComponent = new JumpComponent();
    public GroundingComponent groundingComponent = new GroundingComponent();
    public PlatformComponent platformComponent = new PlatformComponent();
    public CustomGravityComponent customGravityComponent = new CustomGravityComponent();
    public AttackComponent attackComponent = new AttackComponent();
    public ManaComponent manaComponent = new ManaComponent();

    public bool isFly;

    [NonSerialized] private AnimationRules _animationRules;

    private EventSound _jetSound;

    private Coroutine JetSoundProcess;
    private bool _isPool;
    public bool isPool { get => _isPool; set => _isPool = value; }

    public override void OnDie(AbstractEntity controller)
    {
        if(isPool)
            controller.mono.gameObject.SetActive(false);
        else
            base.OnDie(controller);
    }

    public void Start()
    {
        _jetSound = Resources.Load<EventSound>($"{FileManager.Events}Enemies/Penguino/Jet");

        inputProvider.GetState().Move.performed +=  c => {
            var val = c.ReadValue<Vector2>();
            if (val == Vector2.down)
                _platformSystem.Update();

            moveComponent.direction = val;
        };
        inputProvider.GetState().Move.canceled +=  c => moveComponent.direction = c.ReadValue<Vector2>();

        inputProvider.GetState().Look.performed += c => flipComponent.direction = c.ReadValue<Vector2>().x > 0 ? 1 : -1;
        inputProvider.GetState().Jump.performed += c => 
        {
            if (c.ReadValue<bool>() == true)
                _jumpSystem.Jump();
            else
                _jumpSystem.OnJumpUp();
        };
        inputProvider.GetState().Point.performed += c =>
        {
            var direction = c.ReadValue<Vector2>().normalized;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

            int flip = (int)transform.FacingSign();

            if (flip == 1)
                penguin.targetAngle = angle;
            else
                penguin.targetAngle = angle + 180f;

            penguin.currAngle = Mathf.MoveTowardsAngle(
                penguin.currAngle,
                penguin.targetAngle,
                Time.deltaTime * 100f
            );

            // Нормализуем только для эстетики (если надо)
            float finalAngle = penguin.currAngle;
            if (finalAngle < 0) finalAngle += 360f;

            penguin.handRotatingTransform.rotation = Quaternion.Euler(0, 0, finalAngle);
        };



        inputProvider.GetState().Fly.performed += c =>
        {
            isFly = c.ReadValue<bool>();
            var rb = baseFields.rb;

            if (isFly)
            {
                rb.gravityScale = 0;
                rb.linearVelocity = Vector2.zero;
                _customGravitySystem.IsActive = true;

                var multiplier = 100 * Mathf.Max(3, penguin.distanceBetweenFolow.y);

                var dir = penguin.dirToFolow.normalized;

                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

                // текущий угол (в градусах)
                float currentAngle = transform.eulerAngles.z;

                // плавно двигаем угол к целевому
                float smoothAngle = Mathf.MoveTowardsAngle(currentAngle, angle - 90f, 180f * Time.deltaTime);

                // применяем
                transform.SetZRotation(smoothAngle);

                if(JetSoundProcess == null)
                    JetSoundProcess = StartCoroutine(std.Utilities.InvokeRepeatedly(() => AudioManager.instance.PlayEvent(_jetSound),0.07f));

                customGravityComponent.gravityVector = dir;

                customGravityComponent.gravityStrength = multiplier;
                foreach (var col in baseFields.collider)
                {
                    col.enabled = false;
                }
            }
            else
            {
                _customGravitySystem.IsActive = false;
                rb.gravityScale = 1;
                rb.linearVelocityY = 0.5f;
                rb.linearVelocityX = 0;
                transform.SetZRotation(0f);
                StopCoroutine(JetSoundProcess);
                JetSoundProcess = null;
                foreach (var col in baseFields.collider)
                {
                    col.enabled = true;
                }
            }
        };

        _customGravitySystem.IsActive = false ;
    }

    public override void Update()
    {
        base.Update();

        _animationRules ??= new AnimationRules(animationComponent)
            .CrossFade("Jump", 0.1f, () => baseFields.rb.linearVelocityY > 0.4f)
            .CrossFade("Fall", 0.1f, () => baseFields.rb.linearVelocityY < -0.4f || isFly)
            .CrossFade("Idle", 0.1f, () => moveComponent.direction == UnityEngine.Vector2.zero)
            .CrossFade("WalkForward", 0.1f, () => moveComponent.direction.x >= flipComponent.direction)
            .CrossFade("WalkBack", 0.1f, () => moveComponent.direction.x < flipComponent.direction);
        _animationRules.Tick();
    }

    [System.Serializable]
    public class PenguinAIComponent : IComponent
    {
        public Transform target;

        public float distanceBetweenTarget, startFolowDist, idleThinkingTime,startFlyDistance;

        public Vector2 dirToFolow, distanceBetweenFolow;

        public Transform downCheackerPos;

        public Vector2 downCheackerSize;

        public LayerMask groundLayer;

        public ParticleSystem jetpackParticle;

        public bool CheackDown => Physics2D.BoxCast(downCheackerPos.position,downCheackerSize,0,Vector2.zero,0,groundLayer);

        public float attackRaduius;
        public float currAngle;
        public float targetAngle;
        public int lastFlip = 1;

        public Transform handRotatingTransform;

        public System.Action<Collider2D[], int> onHited;

        public LayerMask enemyLayer,enemyRayGroundCheck;
    }

    public class PenguinAI : BaseAI
    {
        private PenguinAIComponent penguinComponent;
        private FolowComponent folowComponent;
        protected FSMSystem FSMSystem;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);

            SetState(new InputState());

            penguinComponent = owner.GetControllerComponent<PenguinAIComponent>();
            folowComponent = owner.GetControllerComponent<FolowComponent>();
            owner.OnUpdate += Update;

            FSMSystem = owner.GetControllerSystem<FSMSystem>();

            InitStates();

            mono.StartCoroutine(SlowUpdate());
        }
        private bool IsFreeAroundPenguin()
        {
            float checkRadius = 0.2f; // радиус проверки вокруг пингвина

            return !Physics2D.OverlapCircle(transform.position, checkRadius, penguinComponent.groundLayer);
        }

        public void InitStates()
        {
            var idleState = new PenguinIdleState(owner);
            var searchState = new PenguinSearchState(owner);
            var flyState = new PenguinFlyState(owner);
            var attackState = new PenguinAttackState(owner);

            bool isFollowing = false;
            bool isFly = false;

            FSMSystem.AddAnyTransition(flyState, () => {

                if (!isFly && (penguinComponent.distanceBetweenFolow.y > penguinComponent.startFlyDistance))
                {
                    // Начинаем следовать
                    isFly = true;
                }
                else if (isFly && penguinComponent.distanceBetweenFolow.y < 1f && penguinComponent.distanceBetweenFolow.x < 1f  && IsFreeAroundPenguin())
                {
                    // Хватит следовать, слишком близко
                    isFly = false;
                }

                return isFly;
            });


            FSMSystem.AddAnyTransition(searchState, () => {

                if (!isFollowing && (penguinComponent.distanceBetweenFolow.x > penguinComponent.startFolowDist || penguinComponent.distanceBetweenFolow.y > 1))
                {
                    // Начинаем следовать
                    isFollowing = true;
                }
                else if (isFollowing && penguinComponent.distanceBetweenFolow.x < penguinComponent.startFolowDist / 4 && Mathf.Abs( penguinComponent.distanceBetweenFolow.y) < 1f )
                {
                    // Хватит следовать, слишком близко
                    isFollowing = false;
                }

                return isFollowing;
            });

            FSMSystem.AddAnyTransition(attackState, () => {
                return penguinComponent.target != null;
            });

            FSMSystem.AddAnyTransition(idleState, () => true);
        }

        public unsafe override void OnUpdate()
        {
            Vector2 delta = folowComponent.folow.position - transform.position;

            // расстояние по X и по Y
            penguinComponent.distanceBetweenFolow.x = Mathf.Abs(delta.x);
            penguinComponent.distanceBetweenFolow.y = Mathf.Abs(delta.y);

            penguinComponent.dirToFolow = (folowComponent.folow.position - transform.position);
        }

        public IEnumerator SlowUpdate()
        {
            penguinComponent.onHited += (cols, count) =>
            {
                Transform best = null;
                float bestDistance = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    var c = cols[i];
                    if (Physics2D.Linecast(transform.position, c.transform.position, penguinComponent.enemyRayGroundCheck))
                        continue;
                    float distance = Vector2.Distance(transform.position, c.transform.position);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = c.transform;
                    }
                }
                penguinComponent.target = best;
            };

            var wait = new WaitForSeconds(0.5f);
            var hits = new Collider2D[16];
            var filter = new ContactFilter2D { useLayerMask = true, layerMask = penguinComponent.enemyLayer, useTriggers = Physics2D.queriesHitTriggers };
            while (true)
            {
                yield return wait;
                int count = Physics2D.OverlapCircle(transform.position, penguinComponent.attackRaduius, filter, hits);
                penguinComponent.onHited.Invoke(hits, count);
            }
        }

        void Dispose()
        {
            GetState().Dispose();
            penguinComponent.onHited = null;
        }
    }

    public class PenguinSearchState : BaseState
    {
        private PenguinAIComponent penguinComponent;
        private IInputProvider inputProvide;
        private MoveComponent moveComponent;
        private AnimationComponent animationComponent;
        private JumpComponent _jumpComponent;
        private GroundingComponent _groundingComponent;
        public PenguinSearchState(AbstractEntity owner) : base(owner)
        {
            penguinComponent = owner.GetControllerComponent<PenguinAIComponent>();
            animationComponent = owner.GetControllerComponent<AnimationComponent>();
            moveComponent = owner.GetControllerComponent<MoveComponent>();
            _jumpComponent = owner.GetControllerComponent<JumpComponent>();
            _groundingComponent = owner.GetControllerComponent<GroundingComponent>();

            inputProvide = owner.GetControllerSystem<IInputProvider>();
        }

        public override void Enter()
        {
        }

        public override void Update()
        {

            inputProvide.GetState().Look.Update(true, penguinComponent.dirToFolow);
            var multiplier = Mathf.Max(1, 1 * penguinComponent.distanceBetweenFolow.x / 2);

            moveComponent.speedMultiplierDynamic = multiplier;
            animationComponent.SetAnimationSpeed(multiplier);

            inputProvide.GetState().Move.Update(true, penguinComponent.dirToFolow.x > 0 ? Vector2.right : Vector2.left);

            if (penguinComponent.dirToFolow.y < -1)
            {
                inputProvide.GetState().Move.Update(true, Vector2.down);
            }
            else if (penguinComponent.dirToFolow.y > 2 && _groundingComponent.isGround)
            {
                inputProvide.GetState().Jump.Update(true, true);
            }
            else if ((_jumpComponent.coyotTime > 0 && !_groundingComponent.isGround))
            {
                inputProvide.GetState().Jump.Update(true, true);
            }

            if (penguinComponent.dirToFolow.y < 0 && !_jumpComponent.isJumpCuted)
            {
                inputProvide.GetState().Jump.Update(true, false);
            }
        }

        public override void Exit()
        {
            moveComponent.speedMultiplierDynamic = 1;
            animationComponent.SetAnimationSpeed(1);
            inputProvide.GetState().Move.Update(true, Vector2.zero);
        }
    }

    public class PenguinAttackState : PenguinIdleState
    {
        private PenguinAIComponent penguinComponent;
        private IInputProvider inputProvide;
        private MoveComponent moveComponent;
        private AnimationComponent animationComponent;
        private JumpComponent _jumpComponent;
        private GroundingComponent _groundingComponent;
        private Coroutine isJumpProcess;
        private Coroutine attackProcess;

        private float thinkTemp = 0;
        public PenguinAttackState(AbstractEntity owner) : base(owner)
        {
            penguinComponent = owner.GetControllerComponent<PenguinAIComponent>();
            animationComponent = owner.GetControllerComponent<AnimationComponent>();
            moveComponent = owner.GetControllerComponent<MoveComponent>();
            _jumpComponent = owner.GetControllerComponent<JumpComponent>();
            _groundingComponent = owner.GetControllerComponent<GroundingComponent>();

            inputProvide = owner.GetControllerSystem<IInputProvider>();
        }

        public override void Enter()
        {
            base.Enter();
            penguinComponent.handRotatingTransform.DOKill();
            thinkTemp = penguinComponent.idleThinkingTime;
            penguinComponent.idleThinkingTime /= 3;
            penguinComponent.startFolowDist *= 1.5f;

            if(attackProcess==null) 
                attackProcess = mono.StartCoroutine(AttackProcess());
        }

        public IEnumerator AttackProcess()
        {
            var aimed = new WaitUntil(() => Mathf.Abs(Mathf.DeltaAngle(penguinComponent.currAngle, penguinComponent.targetAngle)) < 8f);
            var shotDelay = new WaitForSeconds(0.3f);
            var pause = new WaitForSeconds(1f);
            while (true)
            {
                yield return aimed;

                for (int i = 0; i < 3; i++)
                {
                    inputProvide.GetState().Attack.Update(true, true);
                    yield return shotDelay;
                }

                yield return pause;
            }
        }

        public override void Update()
        {
            Vector2 direction = penguinComponent.target.position - mono.transform.position;
            int lookDir = direction.x >= 0 ? 1 : -1;
            inputProvide.GetState().Look.Update(true,new Vector2(lookDir,0));
            inputProvide.GetState().Point.Update(true, direction);
        }

        protected override IEnumerator MoveLoop()
        {
            inputProvide.GetState().Move.Update(true, Vector2.zero);

            int a = UnityEngine.Random.Range(-1, 2);
            yield return new WaitForSeconds(penguinComponent.idleThinkingTime);
            float t = 2;
            while (t >= 0)
            {
                if (!penguinComponent.CheackDown)
                {
                    a *= -1;
                }

                t -= Time.deltaTime;
                if (a != 0)
                {
                    inputProvide.GetState().Move.Update(true, a > 0 ? Vector2.right : Vector2.left);
                }
                yield return null;
            }

            int isJump = UnityEngine.Random.Range(0,2);

            if(isJump == 1 && isJumpProcess == null)
            {
                isJumpProcess = mono.StartCoroutine(JumpProcess());
            }
        }

        public IEnumerator JumpProcess()
        {
            float min = 0.004f;
            float max = 0.4f;
            float bias = 3f; // чем больше — тем чаще низкие значения

            float t = Mathf.Pow(UnityEngine.Random.value, bias);
            float secToStop = Mathf.Lerp(min, max, t);

            inputProvide.GetState().Jump.Update<bool>(true, true);

            yield return new WaitForSeconds(secToStop);

            inputProvide.GetState().Jump.Update<bool>(true, false);
            isJumpProcess = null;
        }



        public override void Exit()
        {
            base.Exit();
            mono.StopCoroutine(attackProcess);
            attackProcess = null;
            penguinComponent.idleThinkingTime *= 3;
            penguinComponent.handRotatingTransform
            .DOLocalRotate(new Vector3(0, 0, 90), 0.3f)
            .SetEase(Ease.OutQuad);
            penguinComponent.startFolowDist /= 1.5f;
        }
    }

    public class PenguinIdleState : BaseState
    {
        private PenguinAIComponent penguinComponent;
        private IInputProvider inputProvide;
        private Coroutine idleProcess;
        public PenguinIdleState(AbstractEntity owner) : base(owner)
        {
            penguinComponent = owner.GetControllerComponent<PenguinAIComponent>();
            inputProvide = owner.GetControllerSystem<IInputProvider>();
        }

        public override void Enter()
        {
            idleProcess = mono.StartCoroutine(IdleProcess());
        }

        public IEnumerator IdleProcess()
        {
            while (true)
            {
                yield return MoveLoop();
            }
        }

        protected virtual IEnumerator MoveLoop()
        {
            inputProvide.GetState().Move.Update(true, Vector2.zero);

            int a = UnityEngine.Random.Range(-1, 2);
            yield return new WaitForSeconds(penguinComponent.idleThinkingTime);
            float t = 2;
            while (t >= 0)
            {
                if (!penguinComponent.CheackDown)
                {
                    a *= -1;
                }

                t -= Time.deltaTime;
                if (a != 0)
                {
                    inputProvide.GetState().Move.Update(true, a > 0 ? Vector2.right : Vector2.left);
                    inputProvide.GetState().Look.Update(true, a > 0 ? Vector2.right : Vector2.left);
                }
                yield return null;
            }
        }

        public override void Exit()
        {
            mono.StopCoroutine(idleProcess);
        }
    }

    public class PenguinFlyState : BaseState
    {
        private PenguinAIComponent penguinComponent;
        private IInputProvider inputProvide;

        private ParticleSystem jetpackParticle;
        public PenguinFlyState(AbstractEntity owner) : base(owner)
        {
            penguinComponent = owner.GetControllerComponent<PenguinAIComponent>();
            inputProvide = owner.GetControllerSystem<IInputProvider>();
            jetpackParticle = penguinComponent.jetpackParticle;
        }

        public override void Enter()
        {
            jetpackParticle.Play();
        }

        public override void Update()
        {

            inputProvide.GetState().Look.Update(true, penguinComponent.dirToFolow);

            inputProvide.GetState().Fly.Update(true,true);
        }
        public override void Exit()
        {
            inputProvide.GetState().Fly.Update(true, false);
            jetpackParticle.Stop();
        }
    }


    

    public class AIMoveInput : BaseAI
    {
        public Transform target; // куда хотим идти
        public float stopDistance = 0.1f; // на каком расстоянии останавливаемся
        public float maxSpeed = 1f; // для нормализации направления

        public override void OnUpdate()
        {
            if (target == null || _inputState == null)
                return;

            Vector3 direction = target.position - transform.position;
            direction.y = 0; // если 3D и хотим только по плоскости XZ
            float distance = direction.magnitude;

            Vector2 moveInput = Vector2.zero;

            if (distance > stopDistance)
            {
                Vector3 dirNormalized = direction.normalized * maxSpeed;
                moveInput = new Vector2(dirNormalized.x, dirNormalized.z); // XZ -> Vector2
            }

            _inputState.Move.Update(true, moveInput); // обновляем Move
        }
    }
}
