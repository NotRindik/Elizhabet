using System;
using Controllers;
using Systems;
using TMPro;
using UnityEngine;

public class BookController : InventoryWindowController
{
    private HealthComponent _healthComponent;
    private ProtectionComponent _protectionComponent;

    public GameObject playerView;

    public AnimationComponent animationComponent;

    private Action<InputContext> BookOpenCloseHandler;
    private Action<InputContext> _tabFallbackHandler;

    public PlayerStatsView playerStats = new PlayerStatsView();

    public Action<float> MaxHealthUpdater;
    public Action<float> ProtectionUpdater;

    protected override bool IsWindowEnabled()
    {
        var globalSaves = SaveManager.Instance.GetModule<GlobalSaves>();
        return !(globalSaves.TryGetData("InventoryActive", out string isActive) && isActive == "0");
    }

    protected override void BindPlayer(PlayerController player)
    {
        _healthComponent = player.GetControllerComponent<HealthComponent>();
        _protectionComponent = player.GetControllerComponent<ProtectionComponent>();

        AddControllerComponent(_healthComponent);
        AddControllerComponent(_protectionComponent);
    }

    public override void Init()
    {
        base.Init();

        MaxHealthUpdater = c => playerStats.health.text = $"{c}";
        ProtectionUpdater = c => playerStats.protecton.text = $"{c}";

        MaxHealthUpdater?.Invoke(_healthComponent.maxHealth);
        ProtectionUpdater?.Invoke(_protectionComponent.Protection);

        _healthComponent.OnMaxHealthDataChanged += MaxHealthUpdater;
        _protectionComponent.OnProtectionChange += ProtectionUpdater;
    }

    public override void DeInit()
    {
        if (_healthComponent != null && MaxHealthUpdater != null)
            _healthComponent.OnMaxHealthDataChanged -= MaxHealthUpdater;
        if (_protectionComponent != null && ProtectionUpdater != null)
            _protectionComponent.OnProtectionChange -= ProtectionUpdater;
    }

    public void Toggle()
    {
        if (_inventoryComponent == null)
            return;

        if (!IsOpen && !_inventoryComponent.IsStorageUnlocked)
        {
            NotflicationManager.Instance.Send("Нужен рюкзак");
            return;
        }

        SetOpen(!IsOpen);
    }

    protected override void SubscribeInput()
    {
        BookOpenCloseHandler = _ => Toggle();
        _tabFallbackHandler = _ =>
        {
            if (!QuickInventoryController.Exists)
                Toggle();
        };

        InputProvider.GetState().Book.started += BookOpenCloseHandler;
        InputProvider.GetState().QuickInventory.started += _tabFallbackHandler;
    }

    protected override void UnsubscribeInput()
    {
        if (BookOpenCloseHandler == null)
            return;

        InputProvider.GetState().Book.started -= BookOpenCloseHandler;
        InputProvider.GetState().Back.started -= BookOpenCloseHandler;
        InputProvider.GetState().QuickInventory.started -= _tabFallbackHandler;
        BookOpenCloseHandler = null;
        _tabFallbackHandler = null;
    }

    protected override void OnOpenChanged(bool open)
    {
        if (open)
        {
            animationComponent.CrossFade("Appear", 0.1f);
            InputProvider.GetState().Back.started += BookOpenCloseHandler;
            playerView.gameObject.SetActive(true);
        }
        else
        {
            playerView.gameObject.SetActive(false);
            animationComponent.CrossFade("Disappear", 0.1f);
            InputProvider.GetState().Back.started -= BookOpenCloseHandler;
        }
    }

    public void SetPage(int i)
    {
        _inventorySlotSystem.SetPage(i);
    }

    public void SetFilter(int filter)
    {
        _inventorySlotSystem.SetFilter(InventoryFilters.Filters[(ItemCategory)filter]);
    }

    public void NextPage()
    {
        _inventorySlotSystem.NextPage();
    }
    public void PrevPage()
    {
        _inventorySlotSystem.PrevPage();
    }
}

[System.Serializable]
public struct PlayerStatsView : IComponent
{
    public TextMeshProUGUI health,protecton;
}
