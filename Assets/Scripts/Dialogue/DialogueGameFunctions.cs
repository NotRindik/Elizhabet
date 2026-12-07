using System;
using System.Globalization;
using System.Linq;
using Controllers;
using DIALOGUE;
using Systems;

public static class DialogueGameFunctions
{
    public static void Register(DialogueSystem system)
    {
        system.RegisterValueFunction("HasItem", args => ItemCount(Text(args, 0)) >= Number(args, 1, 1));
        system.RegisterValueFunction("ItemCount", args => (double)ItemCount(Text(args, 0)));
        system.RegisterValueFunction("HasAbility", args => HasAbility(Text(args, 0)));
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
