using Systems;

public static class ItemText
{
    public const string Unknown = "???";

    public static string Name(ItemStack stack) =>
        stack == null ? string.Empty : Name(stack.GetItemComponentFromConfig<ItemComponent>(), stack.itemName);

    public static string Description(ItemStack stack) =>
        stack == null ? string.Empty : Description(stack.GetItemComponentFromConfig<ItemComponent>());

    public static string Name(ItemComponent config, string indexName)
    {
        var full = config != null && !string.IsNullOrWhiteSpace(config.previewName) ? config.previewName : indexName;
        if (config == null || Fluent())
            return full;
        if (string.IsNullOrWhiteSpace(config.simpleDescription))
            return Unknown;
        return string.IsNullOrWhiteSpace(config.simplePreviewName) ? full : config.simplePreviewName;
    }

    public static string Description(ItemComponent config)
    {
        if (config == null)
            return string.Empty;
        if (Fluent())
            return config.description;
        return string.IsNullOrWhiteSpace(config.simpleDescription) ? Unknown : config.simpleDescription;
    }

    private static bool Fluent()
    {
        var service = App.Instance ? App.Instance.GetService<DialogueService>() : null;
        var language = service ? service.Language : null;
        return language == null || language.ReadsItemTexts;
    }
}
