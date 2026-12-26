using System;
using System.Collections.Generic;
using System.Linq;
using Controllers;
using std;
using Systems;
using Unity.VisualScripting;
using UnityEngine;

public class PlayerSaveLoadManager : MonoBehaviour
{
    public PlayerController playerController;

    public PlayerSave PlayerSave;

    public bool isInited;
    
    private Action _isPlayerLoadReady;
    private string _capsuleId;

    public event Action IsPlayerLoadReady
    {
        add
        {
            _isPlayerLoadReady += value;
            
            if(isInited)
                value?.Invoke();

        }
        remove => _isPlayerLoadReady -= value;
    }

    private void Awake()
    {
        PlayerSave = SaveManager.Instance.GetModule<PlayerSave>();
        SaveService.Instance.BeforeSave += CaptureState;
    }

    private void OnDestroy()
    {
        SaveService.Instance.BeforeSave -= CaptureState;
    }

    private void Start()
    {
        SetToNullSlots();
        RestoreAbilities();
        RestoreMana();
        if(SceneLoader.startPoint == null && string.IsNullOrEmpty(SceneLoader.pendingEntry) && PlayerSave.Data.lastSaveScene == ContextManager.Instance.LevelName)
            PlacePlayerToCorrectPos();
        
        
        _isPlayerLoadReady?.Invoke();
        isInited = true;
    }

    public void SetLastCapsule(SaveCapsule saveCapsule)
    {
        _capsuleId = saveCapsule.ID;
    }

    private void CaptureState()
    {
        if (!isInited)
            return;

        CapturePlace();

        PlayerSave.Data.openedAbility = LinqUtility.ToHashSet(playerController.abilitieContainer.Raw);
        PlayerSave.Data.hasAbilities = true;
        PlayerSave.Data.mana = playerController.manaComponent.CurrMana;
        PlayerSave.Data.hasMana = true;

        var saveInventory = PlayerSave.Data.inventory;

        var inv = playerController.GetControllerComponent<InventoryComponent>();
        
        saveInventory.hotBar = inv.hotBar.Raw.Select(InventorySaveUtility.Capture).ToList();
        saveInventory.storage = inv.storage.Raw.Select(InventorySaveUtility.Capture).ToList();
        saveInventory.armor = inv.armor.Raw.Select(InventorySaveUtility.Capture).ToList();
        saveInventory.accessories = inv.accessories.Raw.Select(InventorySaveUtility.Capture).ToList();

        var furnace = playerController.GetControllerComponent<ManaFurnaceComponent>();
        if (furnace != null)
        {
            furnace.EnsureSlots();
            saveInventory.manaBurning = furnace.burning.Raw.Select(InventorySaveUtility.Capture).ToList();
            saveInventory.manaReserve = furnace.reserve.Raw.Select(InventorySaveUtility.Capture).ToList();
        }
    }

    private void RestoreAbilities()
    {
        var data = PlayerSave.Data;
        if (!data.hasAbilities)
            return;

        var abilities = playerController.abilitieContainer;
        foreach (var ability in abilities.Raw.Where(a => !data.openedAbility.Contains(a)).ToList())
            abilities.Remove(ability);
        foreach (var ability in data.openedAbility)
            if (!abilities.Raw.Contains(ability))
                abilities.Add(ability);
    }

    private void RestoreMana()
    {
        var data = PlayerSave.Data;
        if (!data.hasMana)
            return;

        var mana = playerController.manaComponent;
        mana.CurrMana = Mathf.Clamp(data.mana, 0f, mana.MaxMana);
    }

    private void CapturePlace()
    {
        if (ContextManager.Instance.player != playerController)
            return;

        var data = PlayerSave.Data;
        var position = playerController.transform.position;

        data.lastSaveScene = ContextManager.Instance.LevelName;
        data.lastSaveCapsuleId = _capsuleId;
        data.hasPosition = true;
        data.positionX = position.x;
        data.positionY = position.y;
        _capsuleId = null;
    }

    public void SetToNullSlots()
    {
        var data = PlayerSave.Data;
        var inv = playerController.GetControllerComponent<InventoryComponent>();
        var saveInventory = data.inventory;

        InsertIntoNullSlots(inv.hotBar.Raw, saveInventory.hotBar, inv);
        InsertIntoNullSlots(inv.armor.Raw, saveInventory.armor, inv);
        InsertIntoNullSlots(inv.accessories.Raw, saveInventory.accessories, inv);

        var furnace = playerController.GetControllerComponent<ManaFurnaceComponent>();
        if (furnace != null)
        {
            furnace.EnsureSlots();
            InsertIntoNullSlots(furnace.burning.Raw, saveInventory.manaBurning ?? new List<ItemStackSave>(), inv);
            InsertIntoNullSlots(furnace.reserve.Raw, saveInventory.manaReserve ?? new List<ItemStackSave>(), inv);
        }
        
        inv.storage.Clear();
        foreach (var stack in saveInventory.storage)
        {
            inv.storage.TryAdd(InventorySaveUtility.Restore(stack, inv));
        }
    }

    private static void InsertIntoNullSlots(List<ItemStack> target, List<ItemStackSave> source, InventoryComponent inventory)
    {
        for (var i = 0; i < target.Count; i++)
            target[i] = i < source.Count ? InventorySaveUtility.Restore(source[i], inventory) : null;
    }

    public void PlacePlayerToCorrectPos()
    {
        var data = PlayerSave.Data;
        if(!string.IsNullOrEmpty(data.lastSaveCapsuleId) && ContextManager.Instance.SaveCapsulesInLevel.TryGetValue(data.lastSaveCapsuleId,out var value))
        {
            value.SpawnInsideNoSave(playerController);
            return;
        }

        if(!data.hasPosition)
            return;

        var rb = playerController.baseFields.rb;
        playerController.transform.position = new Vector3(data.positionX, data.positionY, playerController.transform.position.z);
        rb.position = new Vector2(data.positionX, data.positionY);
        rb.linearVelocity = Vector2.zero;
    }
}

public static class InventorySaveUtility
{
    public static ItemStackSave Capture(ItemStack itemStack)
    {
        if (itemStack == null)
            return null;
        
        var save = new ItemStackSave { itemName = itemStack.itemName };

        foreach (var items in itemStack.items)
        {
            save.instances.Add(
                new ItemInstanceSave
                {
                    SerializedComponent = items.Where(pair => pair.Value is ISaveSerialize)
                        .ToDictionary(
                            pair => pair.Key,
                            pair => (ISaveSerialize)pair.Value
                        )
                }
            );

        }
        return save;
    }
    
    public static ItemStack Restore(ItemStackSave save, InventoryComponent invComponent)
    {
        if (save == null)
            return null;

        var prefabItem = GameResourcesManager.Instance.ItemsDataBase.Get(save.itemName);
        
        var stack = new ItemStack(save.itemName, invComponent, prefabItem.GetControllerComponentDirect<ItemComponent>().stackSize);
        
        foreach (var instance in save.instances)
        {
            foreach (var pair in instance.SerializedComponent)
            {
                var config = GameResourcesManager.Instance.ItemsDataBase.Get(save.itemName);
                if (config != null)
                    pair.Value.ApplyConfig(config);
            }
            stack.AddItem(instance.SerializedComponent);
        }
        
        return stack;
    }
}


