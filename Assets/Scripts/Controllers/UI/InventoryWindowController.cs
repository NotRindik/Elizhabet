using System.Collections.Generic;
using Controllers;
using Systems;
using UnityEngine;

public abstract class InventoryWindowController : UIController
{
    private static readonly HashSet<InventoryWindowController> OpenWindows = new();
    public static bool AnyOpen => OpenWindows.Count > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOpenWindows() => OpenWindows.Clear();

    public InventorySlotsComponent inventorySlotsComponent;
    public InventoryViewComponent InventoryViewComponent = new InventoryViewComponent();

    public IInputProvider InputProvider;
    protected InventoryComponent _inventoryComponent;
    protected InventorySystem _inventorySystem;
    protected InventorySlotsSystem _inventorySlotSystem;
    public bool isInited;

    private readonly List<ISystem> _borrowedSystems = new();
    private bool _listensPlayerChange;

    public bool IsOpen { get; private set; }

    protected virtual bool IsWindowEnabled() => true;

    protected virtual void Start()
    {
        if (!IsWindowEnabled())
            return;

        EventBus.OnPlayerChange += OnPlayerChange;
        _listensPlayerChange = true;

        var player = ContextManager.Instance.player;
        if (player != null)
            OnPlayerChange(player);
    }

    public virtual void OnPlayerChange(PlayerController player)
    {
        if (InputProvider != null)
            UnsubscribeInput();

        _inventoryComponent = player.GetControllerComponent<InventoryComponent>();
        _inventorySystem = player.GetControllerSystem<InventorySystem>();
        InputProvider = player.GetControllerSystem<IInputProvider>();

        AddControllerComponent(_inventoryComponent);

        _borrowedSystems.Clear();
        if (_inventorySystem != null) _borrowedSystems.Add(_inventorySystem);
        if (InputProvider != null) _borrowedSystems.Add(InputProvider);

        BindPlayer(player);
        SubscribeInput();
        DeInit();
        Init();
    }

    protected virtual void BindPlayer(PlayerController player)
    {
    }

    public virtual void Init()
    {
        if (_inventorySlotSystem == null)
        {
            _inventorySlotSystem = new InventorySlotsSystem();
            _inventorySlotSystem.Initialize(this);
            _inventorySlotSystem.Refresh();
        }
        else
        {
            _inventorySlotSystem.ReInitPlayer();
        }

        isInited = true;
    }

    public virtual void DeInit()
    {
    }

    protected abstract void SubscribeInput();
    protected abstract void UnsubscribeInput();
    protected abstract void OnOpenChanged(bool open);

    public bool SetOpen(bool open)
    {
        if (IsOpen == open)
            return true;

        if (open && OpenWindows.Count > 0)
            return false;

        IsOpen = open;
        if (open) OpenWindows.Add(this);
        else OpenWindows.Remove(this);

        SetGameplayInputEnabled(!open);
        CameraPointExtension.SetPaused(this, open);
        OnOpenChanged(open);
        return true;
    }

    protected virtual void SetGameplayInputEnabled(bool enabled)
    {
        if (InputProvider == null)
            return;

        var state = InputProvider.GetState();
        if (!enabled)
            state.Move.Update(true, Vector2.zero);

        state.Attack.Enabled = enabled;
        state.Move.Enabled = enabled;
        state.Jump.Enabled = enabled;
        state.GrablingHook.Enabled = enabled;
        state.Crouch.Enabled = enabled;
        state.Slide.Enabled = enabled;
        state.Dash.Enabled = enabled;
    }

    public override T GetControllerSystem<T>()
    {
        var own = base.GetControllerSystem<T>();
        if (own != null)
            return own;

        foreach (var system in _borrowedSystems)
        {
            if (system is T match)
                return match;
        }

        return null;
    }

    protected override void ReferenceClean()
    {
        base.ReferenceClean();

        OpenWindows.Remove(this);
        CameraPointExtension.SetPaused(this, false);

        if (_listensPlayerChange)
            EventBus.OnPlayerChange -= OnPlayerChange;

        if (InputProvider != null)
            UnsubscribeInput();

        DeInit();
    }
}
