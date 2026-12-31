using System;
using System.Globalization;
using System.Linq;
using Controllers;
using DIALOGUE;
using Systems;
using UnityEngine;
using Object = UnityEngine.Object;

public static class DialogueGameFunctions
{
    public static void Register(DialogueSystem system)
    {
        system.RegisterValueFunction("Event", _ => string.Empty);
        system.RegisterValueFunction("HasItem", args => ItemCount(Text(args, 0)) >= Number(args, 1, 1));
        system.RegisterValueFunction("ItemCount", args => (double)ItemCount(Text(args, 0)));
        system.RegisterValueFunction("HasAbility", args => HasAbility(Text(args, 0)));
        system.RegisterValueFunction("GiveItem", args => (double)GiveItem(Text(args, 0), (int)Number(args, 1, 1)));
        system.RegisterValueFunction("TakeItem", args => (double)TakeItem(Text(args, 0), (int)Number(args, 1, 1)));
    }

    private static PlayerController Player => ContextManager.Instance ? ContextManager.Instance.player : null;

    private static int ItemCount(string itemName)
    {
        var player = Player;
        if (!player || string.IsNullOrEmpty(itemName)) return 0;

        var inventory = player.GetControllerComponent<InventoryComponent>();
        if (inventory == null) return 0;

        return inventory.AllSlotsFlat()
            .Where(stack => stack != null && string.Equals(stack.itemName, itemName, StringComparison.OrdinalIgnoreCase))
            .Sum(stack => stack.Count);
    }

    private static int GiveItem(string itemName, int amount)
    {
        var player = Player;
        if (!player || string.IsNullOrEmpty(itemName) || amount <= 0) return 0;

        var prefab = GameResourcesManager.Instance ? GameResourcesManager.Instance.ItemsDataBase.Get(itemName) : null;
        if (!prefab)
        {
            Debug.LogWarning($"[Dialogue] GiveItem: no item '{itemName}' in ItemsDataBase.");
            return 0;
        }

        var inventory = player.GetControllerSystem<InventorySystem>();
        if (inventory == null) return 0;

        for (int i = 0; i < amount; i++)
            inventory.SetItem(Object.Instantiate(prefab, player.transform.position, Quaternion.identity));
        return amount;
    }

    private static int TakeItem(string itemName, int amount)
    {
        var player = Player;
        if (!player) return 0;
        var inventory = player.GetControllerSystem<InventorySystem>();
        return inventory != null ? inventory.TakeItems(itemName, amount) : 0;
    }

    private static bool HasAbility(string abilityName)
    {
        var player = Player;
        if (!player || !Enum.TryParse(abilityName, true, out AbilityType ability)) return false;
        return player.abilitieContainer.Raw.Contains(ability);
    }

    private static string Text(object[] args, int index) =>
        args != null && index < args.Length && args[index] != null ? args[index].ToString() : string.Empty;

    private static double Number(object[] args, int index, double fallback) =>
        args != null && index < args.Length && args[index] != null
            ? Convert.ToDouble(args[index], CultureInfo.InvariantCulture)
            : fallback;
}
