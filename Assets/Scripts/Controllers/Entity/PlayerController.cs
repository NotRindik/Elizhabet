using Assets.Scripts.Systems;
using States;
using System;
using System.Collections.Generic;
using System.Linq;
using std;
using Systems;
using UnityEngine;

public enum AbilityType
{
    LedgeClimb,
    Dash,
    Slide,
    SlideDash,
    WallRun,
    Hook,
    Carry,
    Sprint,
    SurfaceRun,
    SwingBar
}


namespace Controllers
{
    [DefaultExecutionOrder(1000)]
    public class PlayerController : EntityController
    {
        [SerializeField] public ObservableList<AbilityType> abilitieContainer = new();

        private Dictionary<AbilityType, BaseSystem> _abilities;

        public ProxyInputState input = new ProxyInputState();
        protected MoveSystem _moveSystem = new();
        private JumpSystem _jumpSystem = new();
        private InventorySystem _inventorySystem = new();
        private SpriteFlipSystem _flipSystem = new();
        private ColorPositioningSystem _colorPositioningSystem = new();
        private LedgeClimbSystem _ledgeClimbSystem = new();
        private FrictionSystem _frictionSystem = new();
        private FSMSystem _fsmSystem = new();
        private DashSystem _dashSystem = new();
        private SlideSystem _slideSystem = new();
        private SlideDashSystem _slideDashSystem = new();
        private WallRunSystem _wallRunSystem = new();
        private HookSystem _hookSystem = new();
        private GroundingSystem _groundingSystem = new();
        private PlatformSystem _platformSystem = new();
        private TextureOverlaySystem _textureOverlaySystem = new();
        private ArmorSystem _armorSystem = new();
        private AnimationComposerSystem animationComposerSystem = new();
        private StickyHandsSystem _stickyHandsSystem = new();
        private HandsRotatoningSystem handsRotatoningSystem = new();
        private ManaSystem _manaSystem = new();
        private ManaFurnaceSystem _manaFurnaceSystem = new();
        private ModificatorsSystem _modsSystem = new();
        private GravityScalerSystem _gravityScalerSystem = new();
        private PlayerTakeDamageSystem _playerTakeDamageSystem = new();
        private StepClimbSystem _stepClimb = new();
        private ItemThrowSystem _itemThrowSystem = new();
        private AnimationEventsUpdater _animationEventUpdaterSys = new();
        private HeadRotSystem _heaRotSystem = new();
        private InteractionHandleSystem _interactionHandleSystem = new();
        private TileDetectionSystem _tileDetectionSystem = new();
        private SurfaceObjectDetectionSystem _surfaceObjectDetectionSystem = new();
        private PrefabViewSystem _prefavViewSystem = new();
        private GroundGravitySystem _groundGravitySystem = new();
        private CarrySystem _carrySystem = new();
        private SprintSystem _sprintSystem = new();
        private SurfaceRunSystem _surfaceRunSystem = new();
        private SwingBarSystem _swingBarSystem = new();

        private IFrameSystem _iFrameSystem = new();

        [Header("Moving")]
        public MoveComponent moveComponent;
        public JumpComponent jumpComponent;
        public AttackComponent attackComponent = new AttackComponent();
        public InventoryComponent inventoryComponent = new InventoryComponent();
        public ColorPositioningComponent colorPositioningComponent = new ColorPositioningComponent();
        public WallEdgeClimbComponent wallEdgeClimbComponent = new WallEdgeClimbComponent();
        public DashComponent dashComponent= new DashComponent();
        public FsmComponent fsmComponent = new FsmComponent();
        public AnimationComponentsComposer animationComponent = new AnimationComponentsComposer();
        public SpriteFlipComponent _flipComponent = new SpriteFlipComponent();
        public SlideComponent slideComponent = new SlideComponent();
        public WallRunComponent wallRunComponent = new WallRunComponent();
        public HookComponent hookComponent = new HookComponent();
        public GroundingComponent groundingComponent;
        public PlatformComponent platformComponent;
        public ParticleComponent particleComponent;
        public StickyHandsComponent stickyHandsComponent = new StickyHandsComponent();
        public HandsRotatoningComponent handsRotatoningComponent = new HandsRotatoningComponent();
        public ManaComponent manaComponent = new ManaComponent();
        public ManaFurnaceComponent manaFurnaceComponent = new ManaFurnaceComponent();
        public ProtectionComponent protectionComponent = new ProtectionComponent();
        public ModificatorsComponent modsComponent = new ModificatorsComponent();
        public GravityScalerComponent gravityScalerComponent = new GravityScalerComponent();
        public RendererCollection spriteSynchronizer = new RendererCollection();
        public PetComponent PetComponent = new PetComponent();
        public StepClimbComponent stepClimb = new();
        private AttackSystem _attackSystem = new AttackSystem();
        public ItemThrowComponent itemThrowComponent = new();
        public HandRotatorsComponent handRotatorsComponent = new HandRotatorsComponent();
        public HeadRotComponent headRotComponent = new HeadRotComponent();
        public PivotsComponent pivotsComponent = new PivotsComponent();
        public InteractionHandleComponent interactionHandleComponent = new InteractionHandleComponent();
        public TileDetectionComponent tileDetectionComponent = new TileDetectionComponent();
        public SurfaceDetectionComponent SurfaceDetectionComponent = new();
        public TextureOverlayComponent TextureOverlayComponent = new();
        public HitBoxesComponent HitBoxesComponent = new HitBoxesComponent();
        public PrefabViewComponent PrefabViewComponent = new PrefabViewComponent();

        public IFrameComponent iframeComponent = new();
        public CarryComponent carryComponent = new();
        public SprintComponent sprintComponent = new();
        public SurfaceRunComponent surfaceRunComponent = new();
        public SwingBarComponent swingBarComponent = new();
        
        private JumpState jumpState;
        private JumpUpState jumpUpState;


        private Vector2 cachedVelocity;
        private Vector2 LateVelocity;

        private bool IsParkour => surfaceRunComponent.isRunning || swingBarComponent.isHanging;

        private Vector2 moveDirection;
        
        private Vector2 MoveDirection
        {
            get
            {
                Vector2 raw = moveDirection;
                Vector2 result = Vector2.zero;

                result.x = Mathf.Abs(raw.x) < 0.2f ? 0f : Mathf.Sign(raw.x);
                result.y = Mathf.Abs(raw.y) < 0.2f ? 0f : Mathf.Sign(raw.y);
                
                _flipComponent.direction = (int)result.x;
                
                return result;
            }
        }

        private Action<InputContext> _onDrop;
        private Action<InputContext> _onAttack;
        private Action<InputContext> _onThrowStarted;
        private Action<InputContext> _onThrowCanceled;
        private Action<InputContext> _onThrowHoldCanceled;

        private Action<InputContext> _onMovePerformed;
        private Action<InputContext> _onMoveCanceled;
        private Action<InputContext> _onMovePlatformCheck;

        private Action<InputContext> _onJumpStarted;
        private Action<InputContext> _onJumpCanceled;

        private Action<InputContext> _onWeaponWheel;
        private readonly Action<InputContext>[] _onSlots = new Action<InputContext>[InputState.SlotCount];
        private int _queuedSlot = -1;
        private Action<InputContext> _onDash;
        private Action<InputContext> _onSlide;
        private Action<InputContext> _onGrablingHook;

        public static PlayerController Instance;
        protected override void Awake()
        {

            if (Instance == null)
            {
                Instance = this;
                
                DontDestroyOnLoad(gameObject);
            }
            else
            {
                Destroy(gameObject);
                gameObject.SetActive(false);
                ContextManager.Instance.player = Instance;
                return;
            }

            inventoryComponent = PlayerInventory.Instance.InventoryComponent;
            
            base.Awake();
            SetUpAbilities();
            
            input.SetProvider(new PlayerSourceInput());
            
            ContextManager.Instance.player = Instance;
        }

        private void SetUpAbilities()
        {
            _abilities = new()
        {
            { AbilityType.LedgeClimb, _ledgeClimbSystem },
            { AbilityType.Dash, _dashSystem },
            { AbilityType.Slide, _slideSystem },
            { AbilityType.SlideDash, _slideDashSystem },
            { AbilityType.WallRun, _wallRunSystem },
            { AbilityType.Hook, _hookSystem },
            { AbilityType.Carry, _carrySystem },
            { AbilityType.Sprint, _sprintSystem },
            { AbilityType.SurfaceRun, _surfaceRunSystem },
            { AbilityType.SwingBar, _swingBarSystem },
        };


            abilitieContainer.OnItemAdded += OnAbility;
            abilitieContainer.OnItemRemoved += OffAbility;
            SyncAll();
        }

        public override void OnEnable()
        {
            SetActiveAllSys(true);
            SyncAll();
        }

        public override void OnDisable()
        {
            SetActiveAllSys(false);
        }

        void SyncAll()
        {
            foreach (var a in _abilities.Values)
                a.IsActive = false;

            foreach (var type in abilitieContainer.Raw)
                _abilities[type].IsActive = true;
        }

        void OnAbility(AbilityType type)
        {
            _abilities[type].IsActive = true;
        }
        void OffAbility(AbilityType type)
        {
            _abilities[type].IsActive = false;
        }

        protected void Start()
        {
            Subscribe();    
            States();
        }

        private void Subscribe()
        {
            if(InputManager.inputActions == null)
                return;
            
            var state = input.GetState();
            
            _onDrop = OnDrop;
            _onAttack = ThrowItemAfterCharge;
            _onThrowStarted = OnThrowStarted;
            _onThrowCanceled = OnThrowCanceled;
            _onThrowHoldCanceled = OnThrowHoldCanceled;

            _onMovePerformed = OnMovePerformed;
            _onMoveCanceled = OnMoveCanceled;
            _onMovePlatformCheck = OnMovePlatformCheck;

            _onJumpStarted = OnJumpStarted;
            _onJumpCanceled = OnJumpCanceled;

            _onWeaponWheel = OnWeaponWheel;
            for (int i = 0; i < _onSlots.Length; i++)
            {
                int slot = i;
                _onSlots[i] = _ => _queuedSlot = slot;
            }
            _onDash = OnDash;
            _onSlide = OnSlide;
            _onGrablingHook = OnGrablingHook;

            state.OnDrop.started += _onDrop;
            state.Attack.started += _onAttack;
            state.ThrowAlt.started += _onAttack;

            state.ThrowItem.started += _onThrowStarted;
            state.ThrowItem.canceled += _onThrowCanceled;
            state.ThrowHold.started += _onThrowStarted;
            state.ThrowHold.canceled += _onThrowHoldCanceled;

            state.Move.performed += _onMovePerformed;
            state.Move.canceled += _onMoveCanceled;
            state.Move.performed += _onMovePlatformCheck;

            state.Jump.started += _onJumpStarted;
            state.Jump.canceled += _onJumpCanceled;

            state.WeaponWheel.started += _onWeaponWheel;
            for (int i = 0; i < _onSlots.Length; i++)
                state.Slots[i].started += _onSlots[i];
            state.Dash.started += _onDash;
            state.Slide.started += _onSlide;
            state.GrablingHook.started += _onGrablingHook;
        }
        private void OnDrop(InputContext c)
        {
            if (!attackComponent.isAttackAnim && fsmComponent.currentState != nameof(TakeHitState) && !carryComponent.IsCarrying)
                _inventorySystem.ThrowItem();
        }

        private void ThrowItemAfterCharge(InputContext c)
        {
            if (itemThrowComponent.isCharging && !itemThrowComponent.isThrowing && fsmComponent.currentState != nameof(TakeHitState) && !carryComponent.IsCarrying)
                _itemThrowSystem.Throw();
        }
        
        private bool _throwPressAccepted;

        private void OnThrowStarted(InputContext c)
        {
            _throwPressAccepted = false;

            if (!attackComponent.isAttackAnim && inventoryComponent.ActiveItem
                                              && fsmComponent.currentState != nameof(TakeHitState)
                                              && !carryComponent.IsCarrying)
            {
                _throwPressAccepted = true;
                attackComponent.SetPlayersTakeControl(true);
                _itemThrowSystem.BeginCharge();
            }
        }

        private void OnThrowCanceled(InputContext c)
        {
            if (!_throwPressAccepted)
                return;

            _throwPressAccepted = false;
            itemThrowComponent.isCharging = false;
            
            if (!attackComponent.isAttackAnim)
                attackComponent.SetPlayersTakeControl(false);
        }

        private void OnThrowHoldCanceled(InputContext c)
        {
            if (!_throwPressAccepted)
                return;

            ThrowItemAfterCharge(c);
            OnThrowCanceled(c);
        }

        private void OnMovePerformed(InputContext c)
        {
            moveDirection = c.ReadValue<Vector2>();
        }

        private void OnMoveCanceled(InputContext c)
        {
            moveDirection = c.ReadValue<Vector2>();
        }

        private void OnMovePlatformCheck(InputContext c)
        {
            if (c.ReadValue<Vector2>().y < -platformComponent.dropThreshold)
                _platformSystem.Update();
        }
        
        
        private void OnJumpStarted(InputContext c)
        {
            if(!_jumpSystem.IsActive)
                return;
            
            if (slideComponent.isCeilOpen &&
                (groundingComponent.isGround || jumpComponent.coyotTime > 0) &&
                wallEdgeClimbComponent.EdgeStuckProcess == null && fsmComponent.currentState != nameof(TakeHitState))
            {
                _fsmSystem.SetState(jumpState);
            }
            else
            {
                _jumpSystem.StartJumpBuffer();
            }
        }

        private void OnJumpCanceled(InputContext c)
        {
            if (!attackComponent.IsPogo && slideComponent.isCeilOpen && wallRunComponent.wallRunProcess == null && !wallRunComponent.isJumped && !IsParkour &&
                wallEdgeClimbComponent.EdgeStuckProcess == null && fsmComponent.currentState != nameof(TakeHitState))
            {
                _fsmSystem.SetState(jumpUpState);
            }
            
            _jumpSystem.CancelJumpBuffer();
        }

        private bool CanSwitchItem => !attackComponent.isAttackAnim && !itemThrowComponent.isCharging && !carryComponent.IsCarrying;

        private void SwitchToQueuedSlot()
        {
            if (_queuedSlot < 0 || !CanSwitchItem)
                return;

            int slot = _queuedSlot;
            _queuedSlot = -1;
            _inventorySystem.SelectSlot(slot);
        }

        private void OnWeaponWheel(InputContext context)
        {
            if (!CanSwitchItem)
                return;

            _queuedSlot = -1;

            float y = context.ReadValue<Vector2>().y;

            if (y > 0)
                _inventorySystem.NextItem();
            else if (y < 0)
                _inventorySystem.PreviousItem();
        }

        private void OnDash(InputContext c)
        {
            if (dashComponent.allowDash && !carryComponent.IsCarrying &&
                dashComponent.DashProcess == null &&
                wallEdgeClimbComponent.EdgeStuckProcess == null &&
                !attackComponent.isAttackAnim && fsmComponent.currentState != nameof(TakeHitState))
            {
                _fsmSystem.SetState(new DashState(this));
            }
        }

        private void OnSlide(InputContext c)
        {
            if (!attackComponent.isAttackAnim && !carryComponent.IsCarrying && !itemThrowComponent.isCharging &&
                wallRunComponent.wallRunProcess == null &&
                wallEdgeClimbComponent.EdgeStuckProcess == null && fsmComponent.currentState != nameof(TakeHitState))
            {
                _fsmSystem.SetState(new SlideState(this));
            }
        }

        private void OnGrablingHook(InputContext c)
        {
            if (carryComponent.IsCarrying)
                return;

            if (!slideComponent.isCeilOpen &&
                slideComponent.SlideProcess != null &&
                attackComponent.isAttackAnim && fsmComponent.currentState != nameof(TakeHitState))
                return;

            _fsmSystem.SetState(new GrablingHookState(this));
        }
        private void Unsubscribe()  
        {
            abilitieContainer.OnItemAdded -= OnAbility;
            abilitieContainer.OnItemRemoved -= OffAbility;

            var state = input.GetState();

            state.OnDrop.started -= _onDrop;
            state.Attack.started -= _onAttack;
            state.ThrowAlt.started -= _onAttack;

            state.ThrowItem.started -= _onThrowStarted;
            state.ThrowItem.canceled -= _onThrowCanceled;
            state.ThrowHold.started -= _onThrowStarted;
            state.ThrowHold.canceled -= _onThrowHoldCanceled;

            state.Move.performed -= _onMovePerformed;
            state.Move.canceled -= _onMoveCanceled;
            state.Move.performed -= _onMovePlatformCheck;

            state.Jump.started -= _onJumpStarted;
            state.Jump.canceled -= _onJumpCanceled;

            state.WeaponWheel.started -= _onWeaponWheel;
            for (int i = 0; i < _onSlots.Length; i++)
                state.Slots[i].started -= _onSlots[i];
            state.Dash.started -= _onDash;
            state.Slide.started -= _onSlide;
            state.GrablingHook.started -= _onGrablingHook;
            input.SetProvider(null);
        }
        private bool _tookHit;
        private Coroutine _tookHitProcess;

        public void Knockback(Vector2 velocity)
        {
            baseFields.rb.bodyType = RigidbodyType2D.Dynamic;
            baseFields.rb.linearVelocity = velocity;
        }

        public void LockMovement(bool isLocked)
        {
            var state = input.GetState();
            if (isLocked)
            {
                if (state.Move.IsPressed)
                    state.Move.Update(false, Vector2.zero);
                Release(state.Jump);
                Release(state.Dash);
                Release(state.Slide);
                Release(state.GrablingHook);
            }

            state.Move.Enabled = !isLocked;
            state.Jump.Enabled = !isLocked;
            state.Dash.Enabled = !isLocked;
            state.Slide.Enabled = !isLocked;
            state.GrablingHook.Enabled = !isLocked;

            if (isLocked || InputManager.inputActions == null)
                return;
            var move = InputManager.inputActions.Player.Move.ReadValue<Vector2>();
            if (move != Vector2.zero)
                state.Move.Update(true, move);
        }

        private static void Release(InputActionState action)
        {
            if (action.IsPressed)
                action.Update(false, false);
        }

        public void CancelHit()
        {
            _tookHit = false;
            if (_tookHitProcess != null)
                StopCoroutine(_tookHitProcess);
            _tookHitProcess = null;
        }

        private void States()
        {

            var idle = new IdleState(this);
            var walk = new WalkState(this);
            var fall = new FallState(this);
            var wallEdge = new WallLeangeClimb(this);
            var wallRun = new WallRunState(this);
            var fallUp = new FallUpState(this);
            var takeHit = new TakeHitState(this);
            var pogoState = new PogoState(this);
            var surfaceRun = new SurfaceRunState(this);
            var swingBar = new SwingBarState(this);

            jumpState = new JumpState(this);
            jumpUpState = new JumpUpState(this);

            Action resetTookHit = () => _tookHit = false;
            
            healthComponent.OnTakeHit += info =>
            {
                if(info.dontPlayHitAnim || !isActiveAndEnabled)
                    return;
                
                _tookHit = true;
                if(_tookHitProcess != null)
                    StopCoroutine(_tookHitProcess);
                _tookHitProcess = StartCoroutine(std.Utilities.Invoke(resetTookHit,0.5f));
            };
            
            _fsmSystem.AddAnyTransition(takeHit, () => _tookHit);
            
            _fsmSystem.AddAnyTransition(pogoState,() => !groundingComponent.IsReallyGrounded && wallRunComponent.wallRunProcess == null && wallEdgeClimbComponent.EdgeStuckProcess == null 
                                                        && !hookComponent.isHooked && slideComponent.SlideProcess == null && !IsParkour && attackComponent.IsPogo);
            
            _fsmSystem.AddAnyTransition(wallRun, () => _wallRunSystem.IsActive && _wallRunSystem.CanStartWallRun() && sprintComponent.HasMomentum && !IsParkour && wallRunComponent.canWallRun && wallRunComponent.wallRunProcess == null 
                                                               && Mathf.Approximately(moveComponent.direction.x, transform.FacingSign()) && attackComponent.isAttackAnim == false && slideComponent.SlideProcess == null  
                                                               && dashComponent.isDash == false && !hookComponent.isHooked&& attackComponent.isAttackAnim == false 
                                                               && wallEdgeClimbComponent.EdgeStuckProcess == null && !carryComponent.IsCarrying);
            
            _fsmSystem.AddAnyTransition(swingBar, () => _swingBarSystem.CanGrab() && !attackComponent.isAttackAnim && slideComponent.SlideProcess == null
                                                        && !dashComponent.isDash && hookComponent.HookGrabProcess == null && wallRunComponent.wallRunProcess == null
                                                        && wallEdgeClimbComponent.EdgeStuckProcess == null && !carryComponent.IsCarrying);

            _fsmSystem.AddAnyTransition(surfaceRun, () => _surfaceRunSystem.CanStart() && !IsParkour && !attackComponent.isAttackAnim && slideComponent.SlideProcess == null
                                                          && !dashComponent.isDash && !hookComponent.isHooked && wallRunComponent.wallRunProcess == null
                                                          && wallEdgeClimbComponent.EdgeStuckProcess == null && !carryComponent.IsCarrying);

            _fsmSystem.AddAnyTransition(fall, () => !groundingComponent.isGround && wallRunComponent.wallRunProcess == null && wallEdgeClimbComponent.EdgeStuckProcess == null 
                                                    && !hookComponent.isHooked && slideComponent.SlideProcess == null && !IsParkour);
            _fsmSystem.AddAnyTransition(fallUp, () => !groundingComponent.isGround && wallRunComponent.wallRunProcess == null && wallEdgeClimbComponent.EdgeStuckProcess == null 
                                                      && !hookComponent.isHooked&& slideComponent.SlideProcess == null && !IsParkour);

            _fsmSystem.AddAnyTransition(walk, () => Mathf.Abs(cachedVelocity.x) > 0.8f && groundingComponent.isGround
                                                   && !dashComponent.isDash && slideComponent.SlideProcess == null && wallRunComponent.wallRunProcess == null && !hookComponent.isHooked && !IsParkour);
            _fsmSystem.AddTransition(fallUp,wallEdge, () => _ledgeClimbSystem.IsActive && !carryComponent.IsCarrying && _ledgeClimbSystem.WantsGrab() && _ledgeClimbSystem.CanGrabLedge() && attackComponent.isAttackAnim == false && slideComponent.SlideProcess == null && hookComponent.HookGrabProcess == null);
            _fsmSystem.AddTransition(fall,wallEdge, () => _ledgeClimbSystem.IsActive && !carryComponent.IsCarrying && _ledgeClimbSystem.WantsGrab() && _ledgeClimbSystem.CanGrabLedge() && attackComponent.isAttackAnim == false && slideComponent.SlideProcess == null && hookComponent.HookGrabProcess == null);

            _fsmSystem.AddAnyTransition(idle, () => Mathf.Abs(cachedVelocity.x) <= 1.5f  && Mathf.Abs(cachedVelocity.y) < 1.5f
                                                                                         && !dashComponent.isDash && wallEdgeClimbComponent.EdgeStuckProcess == null && groundingComponent.isGround 
                                                                                         && slideComponent.SlideProcess == null && wallRunComponent.wallRunProcess == null && dashComponent.DashProcess == null 
                                                                                         && !hookComponent.isHooked && !IsParkour);
            ElizaAnimationRules.Build(this);
            _fsmSystem.SetState(idle);
        }

        [SerializeField, Range(0.05f, 1f)] private float minWalkAnimSpeed = 0.3f;
        [SerializeField, Range(1f, 2f)] private float maxWalkAnimSpeed = 1.2f;
        private float _walkAnimSpeed = -1f;
        private const string WalkSpeedSource = "WalkSpeed";
        private static readonly string[] WalkParts = { "Legs", "Torso", "LeftPivot", "RightPivot", "& Eizhabethth" };
        private static readonly string[] WalkLegsOnly = { "Legs" };
        private bool _walkLegsOnly;

        public override void Update()
        {
            base.Update();
            moveComponent.direction = new Vector2(MoveDirection.x,moveComponent.direction.y);
            if (moveDirection.y < -platformComponent.dropThreshold)
                _platformSystem.Update();
            UpdateWalkAnimSpeed();
            SwitchToQueuedSlot();
        }

        private void UpdateWalkAnimSpeed()
        {
            if (fsmComponent.state is WalkState)
            {
                float fullSpeed = moveComponent.speed * moveComponent.speedMultiplierDynamic;
                float ratio = fullSpeed > 0.01f ? Mathf.Abs(baseFields.rb.linearVelocity.x) / fullSpeed : 1f;
                ratio = Mathf.Clamp(ratio, minWalkAnimSpeed, sprintComponent.isSprint ? sprintComponent.speedMultiplier : maxWalkAnimSpeed);
                ratio = Mathf.Round(ratio * 20f) / 20f;
                bool legsOnly = attackComponent.isAttackAnim;
                if (!Mathf.Approximately(ratio, _walkAnimSpeed) || legsOnly != _walkLegsOnly)
                {
                    _walkAnimSpeed = ratio;
                    _walkLegsOnly = legsOnly;
                    animationComponent.SetSpeed(WalkSpeedSource, ratio, legsOnly ? WalkLegsOnly : WalkParts);
                }
            }
            else if (_walkAnimSpeed >= 0f)
            {
                _walkAnimSpeed = -1f;
                animationComponent.ClearSpeed(WalkSpeedSource);
            }
        }
        public override void FixedUpdate()
        {
            base.FixedUpdate();

            if (wallRunComponent.wallRunProcess == null && slideComponent.SlideProcess == null && !IsParkour)
                _gravityScalerSystem.Update();

            LateVelocity = cachedVelocity;
            cachedVelocity = baseFields.rb.linearVelocity;
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if(Instance == this)
                Unsubscribe();
        }
        
        public void EnterAttackFrame()
        {
            attackComponent.isAttackFrame = true;
            attackComponent.isAttackFrameThisFrame = true;
        }
        
        public void ExitAttackFrame()
        {
            attackComponent.isAttackFrame = false;
        }

        public void LockSpriteFlip(bool isLock = false)
        {
            _flipSystem.IsActive = !isLock;
        }
    }
}