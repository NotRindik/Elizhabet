using System;
using Controllers;
using std;
using Systems;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

[DefaultExecutionOrder(-100)]
public class SaveCapsule : OptimizedController, IInteractable
{
    public string ID => WorldKeyBuilder.Build(this, "Capsule");
    public string LegacyID => WorldKeyBuilder.BuildLegacy(this, "Capsule" + name);
    private bool isOpen = true;

    public Transform setPos;

    private AbstractEntity lastEntity;
    private AbstractEntity guest;
    private Item hiddenItem;
    private int guestLayer;
    private LayerMask guestExclude;

    protected override void Awake()
    {
        base.Awake();
    }
    private void Start()
    {
        ContextManager.Instance.RegisterCapsule(this);
        InputManager.inputActions.Player.Any.performed += TriggerExitAnim;
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        HideItem(null);
        ReleaseGuest();
        InputManager.inputActions.Player.Any.performed -= TriggerExitAnim;
    }

    public void TriggerExitAnim(InputAction.CallbackContext c)
    {
        if (isOpen == true || lastEntity == null)
            return;

        var animC = GetControllerComponent<AnimationComponent>();
        animC.CrossFade("Open", 0.1f);
        PlaySound(EntitySoundKeys.Open);
    }

    public void ReturControllToPlayer()
    {
        ReleaseGuest();
        HideItem(null);
        lastEntity.GetComponent<SortingGroup>().sortingOrder = 15;

        var playerMove = InputManager.inputActions.Player.Move.ReadValue<Vector2>();
        var proxyInput = lastEntity.GetControllerSystem<ProxyInputState>();

        proxyInput.GetState().Move.Update(false, Vector2.zero);

        lastEntity.GetControllerSystem<ProxyInputState>()
            .SetProvider(new PlayerSourceInput());

        proxyInput.GetState().Move.Update(true, playerMove);
        lastEntity = null;
        isOpen = true;
    }

    public void Save()
    {
        if (!SaveService.Instance.CanSaveFor(SaveReason.Manual))
            return;

        lastEntity.GetComponent<PlayerSaveLoadManager>().SetLastCapsule(this);
        App.Instance.GetService<ManifestSaver>().PrepareData();

        SaveService.Instance.TrySave(SaveReason.Manual);
        PlaySound(EntitySoundKeys.Save);
    }
    
    public void Interact(AbstractEntity interactor)
    {
        var animC = GetControllerComponent<AnimationComponent>();
        if (animC.GetProgressRaw() < 1f && animC.currentState != "")
            return;
        if (!isOpen)
            return;

        var proxyInput = interactor.GetControllerSystem<ProxyInputState>();

        var moveAI = new AIMoveInput()
        {
            target = setPos,
            stopDistance = 0.1f,
            maxSpeed = 1
        };
        proxyInput.SetProvider(moveAI);
        
        moveAI.OnTargetReached += () => EnterCapsule(interactor, animC, playAnimation: true, save: true);
    }
    
    public void SpawnInsideNoSave(AbstractEntity interactor)
    {
        var animC = GetControllerComponent<AnimationComponent>();
        interactor.transform.position = setPos.position;
        interactor.GetComponent<SortingGroup>().sortingOrder = 5;
        
        animC.Play("Close", 0, 1f);
        
        animC.SetAllFired();
        
        var moveAI = new AIMoveInput
        {
            target = setPos,
            stopDistance = 0.1f,
            maxSpeed = 1f
        };
        
        var proxyInput = interactor.GetControllerSystem<ProxyInputState>();
        proxyInput.SetProvider(moveAI);
        
        lastEntity = interactor;
        HideGuest(interactor);
        isOpen = false;
    }

    protected override void LateUpdate()
    {
        base.LateUpdate();
        if (guest)
            HideItem(guest.GetControllerComponent<InventoryComponent>()?.ActiveItem);
    }

    private void HideGuest(AbstractEntity entity)
    {
        ReleaseGuest();
        guest = entity;

        var rb = guest.GetControllerComponent<ControllersBaseFields>().rb;
        guestLayer = guest.gameObject.layer;
        guestExclude = rb.excludeLayers;
        guest.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
        rb.excludeLayers = guestExclude | LayerMask.GetMask("Enemy", "PropEnemy", "Projectiles");
        rb.linearVelocity = Vector2.zero;
        SetGuestVulnerable(false);
    }

    private void ReleaseGuest()
    {
        if (guest)
        {
            guest.gameObject.layer = guestLayer;
            guest.GetControllerComponent<ControllersBaseFields>().rb.excludeLayers = guestExclude;
            SetGuestVulnerable(true);
        }
        guest = null;
    }

    private void SetGuestVulnerable(bool value)
    {
        guest.GetControllerSystem<HealthSystem>().IsActive = value;
        var hitBoxes = guest.GetControllerComponent<HitBoxesComponent>();
        if (hitBoxes == null || !hitBoxes.IsHitboxExist)
            return;
        foreach (var hitBox in hitBoxes.Context.Hitboxes)
            hitBox.enabled = value;
    }

    private void HideItem(Item item)
    {
        if (hiddenItem == item)
            return;
        if (hiddenItem)
            hiddenItem.SetVisible(true);
        hiddenItem = item;
        if (hiddenItem)
            hiddenItem.SetVisible(false);
    }

    private void EnterCapsule(AbstractEntity interactor, AnimationComponent animC, bool playAnimation, bool save)
    {
        if (playAnimation)
        {
            animC.CrossFade("Close", 0.1f);
            PlaySound(EntitySoundKeys.Close);
        }

        interactor.transform.position = setPos.position;
        interactor.GetComponent<SortingGroup>().sortingOrder = 5;

        if (save)
        {
            lastEntity = interactor;
            HideGuest(interactor);
            isOpen = false;
        }
    }
    
    public bool CanInteract(AbstractEntity _) => isActiveAndEnabled;
}
public class BaseAI : IInputProvider
{
    public bool isActive = true;

    protected AbstractEntity owner;
    protected MonoBehaviour mono;
    protected InputState _inputState;

    protected Transform transform;
    protected GameObject gameObject;
    
    public virtual InputState GetState()
    {
        return _inputState;
    }

    public virtual void Initialize(AbstractEntity owner)
    {
        this.owner = owner;
        mono = owner;
        
        transform = mono.transform;
        gameObject = mono.gameObject;
    }
    
    public void SetState(InputState state)
    {
        _inputState = state;
    }
    
    public void Update()
    {
        if (!isActive)
            return;

        OnUpdate();
    }
    public virtual void OnUpdate()
    {
    }
}
public class AIMoveInput : BaseAI, IDisposable
{
    public Transform target;
    public float stopDistance = 0.1f;
    public float maxSpeed = 1f;

    private const float MinInput = 0.3f;
    private const float StuckTime = 1.5f;
    private float _startSide;
    private float _stuckTime;
    private float _lastDistance = float.MaxValue;

    public event Action OnTargetReached;
    public event Action OnEmergencyShutdown;

    public override void Initialize(AbstractEntity owner)
    {
        base.Initialize(owner);
        owner.OnUpdate += Update;
    }

    public override void OnUpdate()
    {
        if (target == null || _inputState == null)
            return;

        Vector2 direction = target.position - transform.position;
        direction.y = 0;
        float distance = direction.magnitude;

        Vector2 moveInput = Vector2.zero;
        
        var move = InputManager.inputActions.Player.Move.ReadValue<Vector2>();
        
        if (move.x * direction.x < 0)
        {
            ReturnControl();
            return;
        }

        if (_startSide == 0f)
            _startSide = Mathf.Sign(direction.x);
        bool passed = !Mathf.Approximately(Mathf.Sign(direction.x), _startSide);

        _stuckTime = Mathf.Abs(distance - _lastDistance) < 0.001f ? _stuckTime + Time.deltaTime : 0f;
        _lastDistance = distance;
        if (_stuckTime > StuckTime && distance > stopDistance)
        {
            ReturnControl();
            return;
        }

        if (distance > stopDistance && !passed)
        {
            float speedFactor = Mathf.Max(MinInput / maxSpeed, Mathf.Clamp01(distance));
            Vector3 dir = direction.normalized * maxSpeed * speedFactor;
            moveInput = new Vector2(dir.x, dir.z);
            _inputState.Move.Update(true, moveInput);
        }
        else
        {
            _inputState.Move.Update(false, Vector2.zero);
            OnTargetReached?.Invoke();
            
            isActive = false;
        }
    }

    private void ReturnControl()
    {
        isActive = false;
        var playerMove = InputManager.inputActions.Player.Move.ReadValue<Vector2>();

        _inputState.Move.Update(false, Vector2.zero);
        OnEmergencyShutdown?.Invoke();
        owner.GetControllerSystem<ProxyInputState>()
            .SetProvider(new PlayerSourceInput());

        _inputState.Move.Update(true, playerMove);
    }

    void IDisposable.Dispose()
    {
        OnTargetReached = null;
        OnEmergencyShutdown = null;
        if (owner != null)
            owner.OnUpdate -= Update;
    }
}