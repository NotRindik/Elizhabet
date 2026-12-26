using System;
using Controllers;
using Init;
using Systems;
using UnityEngine;
using UnityEngine.EventSystems;
public abstract class SlotBase : MonoBehaviour,IInitializable<(int,AbstractEntity)>,IDropHandler
{
    protected virtual bool IsBeltSlot => false;
    public bool UsesBeltVisual => IsBeltSlot || !(Owner is InventoryWindowController window && window.UsesBookStyle);

    protected DragableItem _itemVisual;
    protected DragableItem ItemVisual
    {
        get => _itemVisual;
        set
        {
            if (_itemVisual != null)
                _itemVisual.OnClick -= OnItemClick;

            if (value != null)
                value.OnClick += OnItemClick;

            _itemVisual = value;
        }
    }
    
    protected Controller Owner;
    protected InventorySystem InventorySystem;
    protected InventoryComponent InventoryComponent;
    protected InventorySlotsComponent InventorySlotsComponent;
    public int currPage;
    public virtual int Index { get; protected set; }

    public Action<SlotBase, DragableItem> OnDropAction;
    public Action OnDropCompleted;
    public Action<DragableItem> OnDropFailed;
    public GameObject container;
    public abstract bool CanAccept(DragableItem item);
    
    public virtual void SetData(InventoryItemData item)
    {
        ItemVisual = DrawItem(item);
        if (ItemVisual) ItemVisual.SetVisualContext(UsesBeltVisual);
    }
    public virtual bool TrySetItem(DragableItem item)
    {
        if (CanAccept(item))
        {
            ItemVisual = item;
            ItemVisual.parentAfterDrag = container.transform;
            ItemVisual.sourceSlot = this;
            ItemVisual.transform.SetAsLastSibling();
            
            item.slotIndex = Index;
            UpdateItemData(item);
            ItemVisual.SetVisualContext(UsesBeltVisual);
            return true;
        }
        return false;
    }
    public DragableItem GetItem() => ItemVisual;
    public virtual void DestroyVisual()
    {
        if (ItemVisual)
        {
            Destroy(ItemVisual.gameObject);
        }
        ItemVisual = null;
    }
    public virtual void Clear()
    {
        ItemVisual = null;
    }

    public bool IsEmpty => GetItem() == null;

    protected DragableItem DrawItem(InventoryItemData item)
    {
        foreach (Transform child in container.transform)
        {
            if (child.TryGetComponent<DragableItem>(out var drag) && drag.parentAfterDrag != transform)
                continue;
            
            Destroy(child.gameObject);
        }

        if (item?.Item == null || item?.Item?.Count == 0)
            return null;

        var instance = Instantiate(
            Owner.GetControllerComponent<InventorySlotsComponent>().itemPrefab,
            container.transform,
            false
        );
        instance.slotIndex = Index;

        instance.itemData = item;
        UpdateItemData(instance);

        var itemComponent = item.Item.GetItemComponentFromConfig<ItemComponent>();
        
        instance.image.sprite = itemComponent?.itemIcon;
        instance.image.color = Color.white;

        instance.parentAfterDrag = container.transform;
        
        instance.sourceSlot = this;
        instance.SetVisualContext(UsesBeltVisual);
        
        return instance;
    }

    private void UpdateItemData(DragableItem instance)
    {
        instance.itemData.SlotIndex = Index;
        instance.itemData.PageIndex = currPage;
    }

    public virtual void Init((int ,AbstractEntity) param)
    {
        Index = param.Item1;
        Owner = (Controller)param.Item2;
        if (container == null)
            container = gameObject;
        
        OnInitialized();
    }
    public virtual void OnInitialized()
    {
        InventorySystem = Owner.GetControllerSystem<InventorySystem>();
        InventoryComponent = Owner.GetControllerComponent<InventoryComponent>();
        InventorySlotsComponent = Owner.GetControllerComponent<InventorySlotsComponent>();
    }

    public virtual void OnItemClick()
    {
        if (ItemVisual == null || !InventoryWindowController.AnyOpen)
            return;

        var input = Owner.GetControllerSystem<IInputProvider>();
        if (input != null && input.GetState().DropItem.IsPressed)
            DropToWorld(ItemVisual);
    }

    public virtual void DropToWorld(DragableItem item)
    {
        if (item == null || InventorySystem == null)
            return;

        var stack = item.itemData.Item;
        if (ReferenceEquals(ItemVisual, item))
            DestroyVisual();
        else
            Destroy(item.gameObject);

        InventorySystem.DropStack(stack);
    }
    
    public virtual void OnDrop(PointerEventData eventData)
    {
        var dropped = eventData.pointerDrag;
        if (dropped == null) return;
        var dragItem = dropped.GetComponent<DragableItem>();
        if (dragItem == null || !dragItem.IsDragging) return;
        SwapItems(dragItem);
    }

    public virtual void SwapItems(DragableItem dragItem)
    {
        if (dragItem.sourceSlot == this)
        {
            OnDropFailed?.Invoke(dragItem);
            return;
        }


        var trysetFirstItem = true;
        var isSetedItem = false;

        if (!IsEmpty && CanAccept(dragItem))
        {
            trysetFirstItem = dragItem.sourceSlot.TrySetItem(ItemVisual);
            isSetedItem = true;
        }

        if (trysetFirstItem)
        {
            var sourceSlotTemp = dragItem.sourceSlot;
            if (!TrySetItem(dragItem))
            {
                OnDropFailed?.Invoke(dragItem);
                return;
            }
            
            if (!isSetedItem)
                sourceSlotTemp.Clear();
            
            DropLogic(ItemVisual, sourceSlotTemp);
        }
        
        OnDropCompleted?.Invoke();
        dragItem.sourceSlot.OldSlotFinilaizer();
    }

    public virtual void OldSlotFinilaizer()
    {
    }
    
    protected bool TryFastMove(SlotBase[] slots, DragableItem visual)
    {
        if (visual.IsAnimating) return false;
        if (slots == null || slots.Length == 0) return false;

        foreach (var slot in slots)
        {
            if (!slot.IsEmpty) continue;
            if (!slot.CanAccept(visual)) continue;

            visual.transform.SetParent(visual.transform.root);
            visual.transform.SetAsLastSibling();
            slot.SwapItems(visual);
            
            if (ReferenceEquals(ItemVisual, visual))
            {
                visual.StartDragAnimation();
                return false;
            }

            return true;
        }

        return false;
    }
    
    public virtual void DropLogic(DragableItem visualElement,SlotBase sourceSlot)
    {
        InventorySystem.SwapOrMoveItems(sourceSlot.GetSlotRef(), GetSlotRef());
        var item = sourceSlot.GetItem();
        if (item != null)
        {
            item.parentAfterDrag = sourceSlot.container.transform;
            
            item.sourceSlot = sourceSlot;
        }

        OnDropAction?.Invoke(this,visualElement);
    }

    public virtual SlotRef GetSlotRef()
    {
        return InventoryComponent.GetSlotRef(Index);
    }
}

namespace Init
{
    public interface IInitializable<in T>
    {
        void Init(T param);
    }   
}