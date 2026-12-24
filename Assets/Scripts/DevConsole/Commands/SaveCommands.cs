using System.Linq;

public static class SaveCommands
{
    private static GlobalSaves Flags => SaveManager.Instance.GetModule<GlobalSaves>();

    [DevCommand("save", "Save the game now", Group = "Save")]
    private static string Save()
    {
        if (!SaveService.Instance.TrySave(SaveReason.Manual))
            throw new DevCommandException("Saving is not allowed right now");
        return $"Saved to slot {SaveManager.Instance.CurrSlot}";
    }

    [DevCommand("load", "Load the last save of the slot", Group = "Save", Closes = true)]
    private static string Load()
    {
        var modes = GameModeManager.Instance;
        modes.HandleStartRequest(modes.mainMenuMode);
        modes.HandleStartRequest(new StoryMode());
        return $"Loading slot {SaveManager.Instance.CurrSlot}";
    }

    [DevCommand("flags", "List the save flags", Group = "Save")]
    private static string List(string filter = "")
    {
        var found = Flags.globalStates.Where(f => DevMatch.Score(f.Key, filter, out _) >= 0).OrderBy(f => f.Key).ToList();
        return found.Count == 0 ? "No flags" : string.Join("\n", found.Select(f => $"{f.Key} = {f.Value}"));
    }

    [DevCommand("flag", "Show or set a save flag, it reaches the disk with the next save", Group = "Save")]
    private static string Flag([SaveFlags] string key, string value = "")
    {
        if (value != "") Flags.SetData(key, value);
        return Flags.TryGetData(key, out string current) ? $"{key} = {current}" : $"No flag '{key}'";
    }

    [DevCommand("flag_delete", "Delete a save flag", Group = "Save")]
    private static string Delete([SaveFlags] string key)
    {
        if (!Flags.Exist(key))
            throw new DevCommandException($"No flag '{key}'");
        Flags.DeleteData(key);
        return $"Deleted {key}";
    }
}
