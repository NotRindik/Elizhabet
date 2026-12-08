using System;
using DIALOGUE;
using DIALOGUE.Lang;
using UnityEngine.Localization.Metadata;
using UnityEngine.Localization.Settings;

public static class DialogueLocalization
{
    public const string TableName = "Dialogue";
    public const string SourceLocale = "ru";

    public static void Register(DialogueSystem system) => system.LineTranslator = Translate;

    public static string TextLocale(LineTags tags) =>
        tags?.Id != null && Translate(tags) != null ? LocalizationSettings.SelectedLocale.Identifier.Code : SourceLocale;

    private static string Translate(LineTags tags)
    {
        if (!LocalizationSettings.HasSettings) return null;

        var locale = LocalizationSettings.SelectedLocale;
        if (locale == null || locale.Identifier.Code == SourceLocale) return null;

        var table = LocalizationSettings.StringDatabase.GetTable(TableName, locale);
        var entry = table != null ? table.GetEntry(tags.Id) : null;
        return entry == null || string.IsNullOrEmpty(entry.Value) ? null : entry.Value;
    }
}

[Serializable]
[Metadata(AllowedTypes = MetadataType.StringTableEntry)]
public class DialogueSourceHash : IMetadata
{
    public string sourceHash;
    public string flaggedHash;
}
