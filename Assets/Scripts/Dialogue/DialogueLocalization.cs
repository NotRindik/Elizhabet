using System;
using DIALOGUE;
using DIALOGUE.Lang;
using UnityEngine.Localization;
using UnityEngine.Localization.Metadata;
using UnityEngine.Localization.Settings;

public static class DialogueLocalization
{
    public const string TableName = "Dialogue";
    public const string SourceLocale = "ru";

    public static void Register(DialogueSystem system, DialogueOverridesSO overrides)
    {
        system.LineTranslator = Translate;
        system.FileResolver = file => overrides ? overrides.Find(file, SelectedLocale()) : null;
    }

    public static string CurrentLocale =>
        LocalizationSettings.HasSettings && LocalizationSettings.SelectedLocale != null ? LocalizationSettings.SelectedLocale.Identifier.Code : SourceLocale;

    public static string Translation(string id, string locale)
    {
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(locale) || locale == SourceLocale || !LocalizationSettings.HasSettings) return null;

        var found = LocalizationSettings.AvailableLocales.GetLocale(new LocaleIdentifier(locale));
        if (found == null) return null;

        var table = LocalizationSettings.StringDatabase.GetTable(TableName, found);
        var entry = table != null ? table.GetEntry(id) : null;
        return entry == null || string.IsNullOrEmpty(entry.Value) ? null : entry.Value;
    }

    public static string TextLocale(LineTags tags)
    {
        string overrideLocale = OverrideLocale(tags?.Source);
        if (overrideLocale != null) return overrideLocale;
        return tags?.Id != null && Translate(tags) != null ? LocalizationSettings.SelectedLocale.Identifier.Code : SourceLocale;
    }

    public static string OverrideLocale(string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return null;
        int dot = fileName.LastIndexOf('.');
        if (dot <= 0 || dot == fileName.Length - 1) return null;

        string code = fileName.Substring(dot + 1);
        if (code == SourceLocale || !LocalizationSettings.HasSettings) return null;
        return LocalizationSettings.AvailableLocales.GetLocale(new LocaleIdentifier(code)) != null ? code : null;
    }

    private static string SelectedLocale()
    {
        if (!LocalizationSettings.HasSettings) return null;
        var locale = LocalizationSettings.SelectedLocale;
        return locale != null && locale.Identifier.Code != SourceLocale ? locale.Identifier.Code : null;
    }

    private static string Translate(LineTags tags)
    {
        if (!LocalizationSettings.HasSettings || OverrideLocale(tags.Source) != null) return null;

        return Translation(tags.Id, CurrentLocale);
    }
}

[Serializable]
[Metadata(AllowedTypes = MetadataType.StringTableEntry)]
public class DialogueSourceHash : IMetadata
{
    public string sourceHash;
    public string flaggedHash;
}
