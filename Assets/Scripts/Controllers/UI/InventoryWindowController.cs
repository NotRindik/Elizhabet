using System.Collections.Generic;
using Controllers;
using Systems;
using UnityEngine;
using UnityEngine.EventSystems;

public abstract class InventoryWindowController : UIController
{
    private static readonly HashSet<InventoryWindowController> OpenWindows = new();
    public static bool AnyOpen => OpenWindows.Count > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetOpenWindows() => OpenWindows.Clear();

    public InventorySlotsComponent inventorySlotsComponent;
    public InventoryViewComponent InventoryViewComponent = new InventoryViewComponent();

    public PlayerStatsView playerStats = new PlayerStatsView();

    public IInputProvider InputProvider;
    protected InventoryComponent _inventoryComponent;
    protected HealthComponent _healthComponent;
    protected ProtectionComponent _protectionComponent;
    private HealthComponent _statsHealth;
    private ProtectionComponent _statsProtection;
    protected InventorySystem _inventorySystem;
    protected InventorySlotsSystem _inventorySlotSystem;
    public bool isInited;

    private readonly List<ISystem> _borrowedSystems = new();
    private bool _listensPlayerChange;

    public bool IsOpen { get; private set; }
    public virtual bool UsesBookStyle => false;

    [SerializeField] private float dropZonePadding = 16f;

    public static bool IsOverOpenWindow(Vector2 screenPosition, List<RaycastResult> hits)
    {
        foreach (var window in OpenWindows)
        {
            var slots = window.inventorySlotsComponent?.AllSlots;
            if (slots != null)
                foreach (var slot in slots)
                    if (slot != null && slot.transform is RectTransform slotRect && ZoneContains(slotRect, screenPosition, window.dropZonePadding))
                        return true;

            var canvas = window.GetComponentInParent<Canvas>();
            var scope = canvas != null ? canvas.transform : window.transform;
            foreach (var hit in hits)
            {
                var go = hit.gameObject;
                if (go == null || !go.transform.IsChildOf(scope))
                    continue;
                if (!IsFullScreen(go.transform as RectTransform))
                    return true;
            }
        }
        return false;
    }

    private static bool IsFullScreen(RectTransform rect)
    {
        if (rect == null)
            return true;
        var canvas = rect.GetComponentInParent<Canvas>();
        if (canvas == null)
            return false;
        var root = canvas.rootCanvas.transform as RectTransform;
        Vector2 size = Vector2.Scale(rect.rect.size, rect.lossyScale);
        Vector2 rootSize = Vector2.Scale(root.rect.size, root.lossyScale);
        return size.x >= rootSize.x * 0.9f && size.y >= rootSize.y * 0.9f;
    }

    private static bool ZoneContains(RectTransform zone, Vector2 screenPosition, float padding)
    {
        if (!zone.gameObject.activeInHierarchy)
            return false;

        var canvas = zone.GetComponentInParent<Canvas>();
        var cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(zone, screenPosition, cam, out var local))
            return false;

        var rect = zone.rect;
        rect.xMin -= padding;
        rect.yMin -= padding;
        rect.xMax += padding;
        rect.yMax += padding;
        return rect.Contains(local);
    }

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

        UnbindStats();

        _inventoryComponent = player.GetControllerComponent<InventoryComponent>();
        _inventorySystem = player.GetControllerSystem<InventorySystem>();
        InputProvider = player.GetControllerSystem<IInputProvider>();
        _healthComponent = player.GetControllerComponent<HealthComponent>();
        _protectionComponent = player.GetControllerComponent<ProtectionComponent>();

        AddControllerComponent(_inventoryComponent);
        AddControllerComponent(_healthComponent);
        AddControllerComponent(_protectionComponent);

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

        BindStats();
        isInited = true;
    }

    public virtual void DeInit()
    {
        UnbindStats();
    }

    private void BindStats()
    {
        UnbindStats();

        _statsHealth = _healthComponent;
        _statsProtection = _protectionComponent;

        if (_statsHealth != null)
        {
            _statsHealth.OnMaxHealthDataChanged += SetHealthText;
            _statsHealth.OnCurrHealthDataChanged += SetHealthText;
            SetHealthText(0f);
        }

        if (_statsProtection != null)
        {
            _statsProtection.OnProtectionChange += SetProtectionText;
            SetProtectionText(_statsProtection.Protection);
        }
    }

    private void UnbindStats()
    {
        if (_statsHealth != null)
        {
            _statsHealth.OnMaxHealthDataChanged -= SetHealthText;
            _statsHealth.OnCurrHealthDataChanged -= SetHealthText;
        }
        if (_statsProtection != null)
            _statsProtection.OnProtectionChange -= SetProtectionText;

        _statsHealth = null;
        _statsProtection = null;
    }

    private void SetHealthText(float _)
    {
        if (playerStats.health != null && _statsHealth != null)
            playerStats.health.text = $"{Mathf.CeilToInt(_statsHealth.currHealth)}/{Mathf.CeilToInt(_statsHealth.maxHealth)}";
    }

    private void SetProtectionText(float value)
    {
        if (playerStats.protecton != null)
            playerStats.protecton.text = $"{value}";
    }

    protected abstract void SubscribeInput();
    protected abstract void UnsubscribeInput();
    protected abstract void OnOpenChanged(bool open);

    public bool SetOpen(bool open)
    {
        if (IsOpen == open)
            return true;

        if (open && (OpenWindows.Count > 0 || TimeManager.IsFrozen))
            return false;

        if (!open)
            DragableItem.ResolveAll();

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
        state.ThrowAlt.Enabled = enabled;
        state.ThrowHold.Enabled = enabled;
        state.Move.Enabled = enabled;
        state.Jump.Enabled = enabled;
        state.GrablingHook.Enabled = enabled;
        state.Crouch.Enabled = enabled;
        state.Slide.Enabled = enabled;
        state.Dash.Enabled = enabled;

        if (enabled && InputManager.inputActions != null)
        {
            var move = InputManager.inputActions.Player.Move.ReadValue<Vector2>();
            state.Move.Update(move != Vector2.zero, move);
        }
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
