using System.Linq;
using System.Text;
using Systems;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ItemCommands
{
    [DevCommand("give", "Put an item into the inventory", Group = "Items")]
    private static string Give([Items] string item, int count = 1)
    {
        var player = Dev.Player;
        var inventory = player.GetControllerSystem<InventorySystem>();
        for (int i = 0; i < count; i++)
            inventory.SetItem(Create(item, player.transform.position));
        return $"{item} x{count}, now {Count(item)} in the inventory";
    }

    [DevCommand("spawn", "Put an item into the world", Group = "Items", Alias = "spawn_item")]
    private static string Spawn([Items] string item, [Places] string place = "mouse", int count = 1)
    {
        var position = PlacesAttribute.Find(place);
        for (int i = 0; i < count; i++)
            Create(item, position);
        return $"{item} x{count} at {position}";
    }

    [DevCommand("clear_inventory", "Remove every item from the inventory", Group = "Items")]
    private static string ClearInventory()
    {
        var player = Dev.Player;
        var inventory = player.GetControllerSystem<InventorySystem>();
        var slots = player.GetControllerComponent<InventoryComponent>();
        int removed = 0;

        foreach (var worn in slots.armor.Raw.Concat(slots.accessories.Raw).Where(s => s != null).ToList())
        {
            removed += worn.Count;
            slots.RemoveItemAnywhere(worn);
        }
        foreach (var name in slots.HotBarAndStorage().Where(s => s != null).Select(s => s.itemName).Distinct().ToList())
            removed += inventory.TakeItems(name, int.MaxValue);
        return $"Removed {removed} items";
    }

    [DevCommand("storage", "Lock or unlock the storage of the inventory", Group = "Items", Alias = "inventory_enabled")]
    private static string Storage(bool on)
    {
        SaveManager.Instance.GetModule<GlobalSaves>().SetData(InventorySystem.StorageUnlockedKey, on ? "1" : "0");
        SaveService.Instance.RequestSave();
        return $"Storage {Dev.OnOff(on)}";
    }

    [DevCommand("mana_burn", "Move a hotbar slot into the mana furnace, or its reserve if it is full", Group = "Items")]
    private static string ManaBurn(int slot)
    {
        var player = Dev.Player;
        var inventory = player.GetControllerComponent<InventoryComponent>();
        var furnace = player.GetControllerSystem<ManaFurnaceSystem>();
        if (slot < 0 || slot >= inventory.hotBar.Count)
            throw new DevCommandException($"Slots are 0 to {inventory.hotBar.Count - 1}");

        var stack = inventory.hotBar[slot];
        if (stack == null)
            throw new DevCommandException($"Slot {slot} is empty");
        if (stack == inventory.ActiveStack)
            throw new DevCommandException("This slot is equipped, switch to another one first");

        string name = stack.itemName;
        return furnace.TryBurn(stack) || furnace.TryStore(stack) ? $"Moved {name}" : "Nothing moved";
    }

    [DevCommand("mana_status", "Show the mana furnace", Group = "Items")]
    private static string ManaStatus()
    {
        var player = Dev.Player;
        var furnace = player.GetControllerComponent<ManaFurnaceComponent>();
        var system = player.GetControllerSystem<ManaFurnaceSystem>();
        var text = new StringBuilder($"Mana per second: {furnace.ManaPerSecond:F1}");
        for (int i = 0; i < furnace.burning.Raw.Count; i++)
        {
            var stack = furnace.burning.Raw[i];
            text.Append(stack == null ? $"\nburning {i}: empty" : $"\nburning {i}: {stack.itemName} {system.RemainingSeconds(stack):F0}s");
        }
        for (int i = 0; i < furnace.reserve.Raw.Count; i++)
            if (furnace.reserve.Raw[i] != null)
                text.Append($"\nreserve {i}: {furnace.reserve.Raw[i].itemName}");
        return text.ToString();
    }

    private static Item Create(string name, Vector2 position)
    {
        var item = Object.Instantiate(GameResourcesManager.Instance.ItemsDataBase.Get(name), position, Quaternion.identity);
        SceneManager.MoveGameObjectToScene(item.gameObject, SceneLoader.SceneFlow.CurrentScene);
        return item;
    }

    private static int Count(string name) => Dev.Player.GetControllerComponent<InventoryComponent>().AllSlotsFlat()
        .Where(s => s != null && s.itemName == name).Sum(s => s.Count);
}
