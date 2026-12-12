using System.Globalization;
using IngameDebugConsole;
using UnityEngine;

public static class DebugCommands
{
    [ConsoleMethod("spawn_item", "Spawn item", "item", "position")]
    public static void SpawnItem(string itemName, params string[] positionArgs)
    {
        var database = Resources.Load<ItemsDataBase>("ItemsDatabase");

        if (database == null)
        {
            Debug.LogError("ItemsDatabase not found in Resources.");
            return;
        }

        Item item = database.Get(itemName);

        if (item == null)
        {
            Debug.LogError($"Item '{itemName}' not found.");
            return;
        }

        Vector3 position = ParsePosition(positionArgs);

        Object.Instantiate(item.gameObject, position, Quaternion.identity);

        Debug.Log($"Spawned '{item.name}' at {position}");
    }

    [ConsoleMethod("mana_burn", "Move one item from hotbar slot to mana furnace (reserve if furnace full)", "hotbarIndex")]
    public static void ManaBurn(int hotbarIndex)
    {
        var player = ContextManager.Instance ? ContextManager.Instance.player : null;
        if (player == null)
            return;
        var inv = player.GetControllerComponent<Systems.InventoryComponent>();
        var furnace = player.GetControllerSystem<Systems.ManaFurnaceSystem>();
        if (inv == null || furnace == null || hotbarIndex < 0 || hotbarIndex >= inv.hotBar.Count)
            return;
        var stack = inv.hotBar[hotbarIndex];
        if (stack != null && stack == inv.ActiveStack)
        {
            Debug.LogWarning("mana_burn: this slot is equipped, switch to another slot first");
            return;
        }
        bool ok = furnace.TryBurn(stack) || furnace.TryStore(stack);
        Debug.Log(ok ? $"mana_burn: {stack?.itemName}" : "mana_burn: nothing moved");
    }

    [ConsoleMethod("mana_status", "Print mana furnace state")]
    public static void ManaStatus()
    {
        var player = ContextManager.Instance ? ContextManager.Instance.player : null;
        if (player == null)
            return;
        var comp = player.GetControllerComponent<Systems.ManaFurnaceComponent>();
        var sys = player.GetControllerSystem<Systems.ManaFurnaceSystem>();
        if (comp == null || sys == null)
            return;
        var sb = new System.Text.StringBuilder($"mana/s {comp.ManaPerSecond:F1}\n");
        for (int i = 0; i < comp.burning.Raw.Count; i++)
        {
            var s = comp.burning.Raw[i];
            sb.AppendLine(s == null ? $"burn {i}: -" : $"burn {i}: {s.itemName} {sys.RemainingSeconds(s):F0}s");
        }
        for (int i = 0; i < comp.reserve.Raw.Count; i++)
            if (comp.reserve.Raw[i] != null)
                sb.AppendLine($"reserve {i}: {comp.reserve.Raw[i].itemName}");
        Debug.Log(sb.ToString());
    }

    private static Vector3 ParsePosition(string[] args)
    {
        if (args.Length == 0)
            return Vector3.zero;

        switch (args[0].ToLower())
        {
            case "player":
                return ContextManager.Instance.transform.position;

            case "mouse":
            {
                Vector3 pos = InputManager.inputActions.UI.Point.ReadValue<Vector2>();
                pos.z = Mathf.Abs(Camera.main.transform.position.z);
                return Camera.main.ScreenToWorldPoint(pos);
            }

            case "camera":
                return Camera.main.transform.position;
        }

        if (args.Length == 1)
        {
            string[] split = args[0].Split(',');

            if (split.Length == 2)
            {
                return new Vector3(
                    float.Parse(split[0], CultureInfo.InvariantCulture),
                    float.Parse(split[1], CultureInfo.InvariantCulture),
                    0f);
            }

            if (split.Length == 3)
            {
                return new Vector3(
                    float.Parse(split[0], CultureInfo.InvariantCulture),
                    float.Parse(split[1], CultureInfo.InvariantCulture),
                    float.Parse(split[2], CultureInfo.InvariantCulture));
            }
        }

        if (args.Length == 2)
        {
            return new Vector3(
                float.Parse(args[0], CultureInfo.InvariantCulture),
                float.Parse(args[1], CultureInfo.InvariantCulture),
                0f);
        }

        if (args.Length >= 3)
        {
            return new Vector3(
                float.Parse(args[0], CultureInfo.InvariantCulture),
                float.Parse(args[1], CultureInfo.InvariantCulture),
                float.Parse(args[2], CultureInfo.InvariantCulture));
        }

        return Vector3.zero;
    }
}