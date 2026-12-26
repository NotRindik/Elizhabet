using Systems;
using UnityEngine;

public class ManaSlot : SlotBase
{
    public ManaSlotType slotType;
    public RectTransform burnFill;

    private float _lastFill = -1f;

    private static ManaFurnaceComponent Furnace => ContextManager.Instance.player.GetControllerComponent<ManaFurnaceComponent>();

    public override bool CanAccept(DragableItem item) => item != null;

    public override SlotRef GetSlotRef()
    {
        var furnace = Furnace;
        return new SlotRef(slotType == ManaSlotType.Burning ? furnace.burning : furnace.reserve, Index);
    }

    public override void DropToWorld(DragableItem item)
    {
        if (item == null)
            return;

        var furnace = Furnace;
        var stack = item.itemData.Item;
        if (!furnace.burning.RemoveAndSetDefault(stack))
            furnace.reserve.RemoveAndSetDefault(stack);
        base.DropToWorld(item);
    }

    public override void OnItemClick()
    {
        base.OnItemClick();

        var input = Owner.GetControllerSystem<IInputProvider>();
        if (!input.GetState().FastPress.IsPressed) return;

        var visual = ItemVisual;
        if (visual == null) return;

        if (InventoryComponent.IsStorageUnlocked &&
            TryFastMove(InventorySlotsComponent.storageSlots, visual))
            return;

        TryFastMove(InventorySlotsComponent.hotSlots, visual);
    }

    private void Update()
    {
        if (burnFill == null)
            return;

        var fill = BurnLeft();
        if (fill == _lastFill)
            return;

        _lastFill = fill;
        burnFill.parent.gameObject.SetActive(fill > 0f);
        burnFill.anchorMax = new Vector2(fill, 1f);
    }

    private float BurnLeft()
    {
        if (ItemVisual == null)
            return 0f;

        var stack = ItemVisual.itemData.Item;
        if (stack == null || stack.Count == 0)
            return 0f;

        var health = stack.GetItemComponent<HealthComponent>();
        return health != null && health.maxHealth > 0f ? health.currHealth / health.maxHealth : 1f;
    }
}

public enum ManaSlotType
{
    Burning,
    Reserve
}
