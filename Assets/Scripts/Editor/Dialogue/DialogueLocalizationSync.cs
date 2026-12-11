using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DIALOGUE.EditorTools;
using DIALOGUE.Lang;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Metadata;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

public static class DialogueLocalizationSync
{
    private const string Root = "Assets/Localization";
    private const string StalePrefix = "STALE";
    private static readonly string[] Locales = { "ru", "en" };
    private static readonly Regex Variables = new(@"\$[A-Za-z_][A-Za-z0-9_.]*");
    private static readonly Regex Calls = new(@"([A-Za-z_][A-Za-z0-9_.]*)\s*\(");

    [MenuItem("Tools/Dialogue/Localization/Setup")]
    public static void Setup()
    {
        Directory.CreateDirectory($"{Root}/Locales");
        Directory.CreateDirectory($"{Root}/Tables");

        var settings = LocalizationEditorSettings.ActiveLocalizationSettings;
        if (!settings)
        {
            settings = ScriptableObject.CreateInstance<LocalizationSettings>();
            AssetDatabase.CreateAsset(settings, $"{Root}/Localization Settings.asset");
            LocalizationEditorSettings.ActiveLocalizationSettings = settings;
        }

        foreach (string code in Locales)
        {
            var id = new LocaleIdentifier(code);
            if (LocalizationEditorSettings.GetLocale(id)) continue;

            var locale = Locale.CreateLocale(id);
            locale.name = string.IsNullOrEmpty(locale.LocaleName) ? code : locale.LocaleName;
            AssetDatabase.CreateAsset(locale, $"{Root}/Locales/{locale.name}.asset");
            LocalizationEditorSettings.AddLocale(locale);
        }

        var source = LocalizationEditorSettings.GetLocale(new LocaleIdentifier(DialogueLocalization.SourceLocale));
        if (source) LocalizationSettings.ProjectLocale = source;

        if (LocalizationEditorSettings.GetStringTableCollection(DialogueLocalization.TableName) == null)
            LocalizationEditorSettings.CreateStringTableCollection(DialogueLocalization.TableName, $"{Root}/Tables");

        UseShortBundleNames();
        AssetDatabase.SaveAssets();
        Debug.Log("Dialogue localization: settings, locales ru/en and table 'Dialogue' are ready.");
    }

    private static void UseShortBundleNames()
    {
        var addressables = AddressableAssetSettingsDefaultObject.Settings;
        if (!addressables) return;

        foreach (var group in addressables.groups)
        {
            var schema = group ? group.GetSchema<BundledAssetGroupSchema>() : null;
            if (schema == null || schema.BundleNaming == BundledAssetGroupSchema.BundleNamingStyle.NoHash) continue;
            schema.BundleNaming = BundledAssetGroupSchema.BundleNamingStyle.NoHash;
            EditorUtility.SetDirty(schema);
        }

        foreach (var template in addressables.GroupTemplateObjects.OfType<AddressableAssetGroupTemplate>())
        {
            if (template.GetSchemaByType(typeof(BundledAssetGroupSchema)) is not BundledAssetGroupSchema schema) continue;
            schema.BundleNaming = BundledAssetGroupSchema.BundleNamingStyle.NoHash;
            EditorUtility.SetDirty(schema);
        }
    }

    [MenuItem("Tools/Dialogue/Localization/Sync Dialogue Table")]
    public static void Sync()
    {
        var collection = LocalizationEditorSettings.GetStringTableCollection(DialogueLocalization.TableName);
        if (collection == null)
        {
            Debug.LogWarning("Dialogue localization: no 'Dialogue' table, run Tools/Dialogue/Localization/Setup first.");
            return;
        }

        var source = collection.GetTable(new LocaleIdentifier(DialogueLocalization.SourceLocale)) as StringTable;
        if (!source)
        {
            Debug.LogWarning($"Dialogue localization: table 'Dialogue' has no '{DialogueLocalization.SourceLocale}' locale.");
            return;
        }

        var failed = new List<string>();
        var lines = DlgLineCatalog.CollectProject(failed).Where(l => DialogueOverridesSync.LocaleOf(l.File) == null).ToList();
        var report = new StringBuilder();
        var known = new HashSet<string>();
        int stale = 0, problems = 0;

        foreach (var group in lines.GroupBy(l => l.Id).Where(g => g.Count() > 1))
        {
            report.AppendLine($"Duplicate id @{group.Key}: {string.Join(", ", group.Select(l => $"{l.File}:{l.Line}"))}");
            problems++;
        }

        var shared = collection.SharedData;
        foreach (var line in lines)
        {
            if (!known.Add(line.Id)) continue;

            if (!shared.Contains(line.Id))
                shared.AddKey(line.Id);

            var sourceEntry = source.GetEntry(line.Id) ?? source.AddEntry(line.Id, line.Text);
            sourceEntry.Value = line.Text;
            SetComment(sourceEntry, Context(line));

            string hash = DlgLineCatalog.Hash(line.Text);
            foreach (var table in collection.StringTables)
            {
                if (table == source) continue;
                var entry = table.GetEntry(line.Id);
                if (entry == null || string.IsNullOrEmpty(entry.Value)) continue;

                if (UpdateStale(entry, hash))
                {
                    stale++;
                    report.AppendLine($"[{table.LocaleIdentifier.Code}] @{line.Id} is stale: the source changed ({line.File}:{line.Line})");
                }

                foreach (string issue in Validate(line.Text, entry.Value))
                {
                    problems++;
                    report.AppendLine($"[{table.LocaleIdentifier.Code}] @{line.Id}: {issue} ({line.File}:{line.Line})");
                }

                EditorUtility.SetDirty(table);
            }
        }

        var unused = shared.Entries.Select(e => e.Key).Where(k => !known.Contains(k)).ToList();
        foreach (string key in unused)
            report.AppendLine($"Unused key @{key}: no line has this id any more (not deleted).");

        foreach (string path in failed)
        {
            problems++;
            report.AppendLine($"{path} has errors and was skipped.");
        }

        EditorUtility.SetDirty(source);
        EditorUtility.SetDirty(shared);
        AssetDatabase.SaveAssets();

        string summary = $"Dialogue localization: {known.Count} lines, {stale} stale, {problems} problems, {unused.Count} unused keys.";
        if (report.Length == 0) Debug.Log(summary);
        else Debug.LogWarning($"{summary}\n{report}");
    }

    [MenuItem("Tools/Dialogue/Localization/Remove Unused Keys Without Translations")]
    public static void RemoveUnused()
    {
        var collection = LocalizationEditorSettings.GetStringTableCollection(DialogueLocalization.TableName);
        if (collection == null) return;

        var used = new HashSet<string>(DlgLineCatalog.CollectProject().Select(l => l.Id));
        var sourceId = new LocaleIdentifier(DialogueLocalization.SourceLocale);
        var removed = new List<string>();
        var kept = new List<string>();

        foreach (string key in collection.SharedData.Entries.Select(e => e.Key).Where(k => !used.Contains(k)).ToList())
        {
            bool translated = collection.StringTables.Any(t => t.LocaleIdentifier != sourceId && !string.IsNullOrEmpty(t.GetEntry(key)?.Value));
            if (translated)
            {
                kept.Add(key);
                continue;
            }

            collection.RemoveEntry(key);
            removed.Add(key);
        }

        foreach (var table in collection.StringTables) EditorUtility.SetDirty(table);
        EditorUtility.SetDirty(collection.SharedData);
        AssetDatabase.SaveAssets();

        string keptText = kept.Count == 0 ? string.Empty : $" Kept {kept.Count} with translations: {string.Join(", ", kept)}.";
        Debug.Log($"Dialogue localization: removed {removed.Count} unused keys.{keptText}");
    }

    private static bool UpdateStale(StringTableEntry entry, string hash)
    {
        var meta = entry.GetMetadata<DialogueSourceHash>();
        if (meta == null)
        {
            entry.AddMetadata(new DialogueSourceHash { sourceHash = hash });
            return false;
        }

        if (meta.sourceHash == hash)
            return false;

        var comment = entry.GetMetadata<Comment>();
        bool flagged = comment != null && comment.CommentText != null && comment.CommentText.StartsWith(StalePrefix);
        if (!flagged && meta.flaggedHash == hash)
        {
            meta.sourceHash = hash;
            meta.flaggedHash = null;
            return false;
        }

        meta.flaggedHash = hash;
        if (!flagged)
            SetComment(entry, $"{StalePrefix}: the Russian line changed, check the translation and delete this comment");
        return true;
    }

    private static IEnumerable<string> Validate(string source, string translation)
    {
        string error = null;
        int sourcePlain = 0, translationPlain = 0;
        try
        {
            translationPlain = CountPlain(Parser.ParseText(translation));
            sourcePlain = CountPlain(Parser.ParseText(source));
        }
        catch (System.Exception e) when (e is ParseError || e is LexError)
        {
            error = $"translation doesn't parse: {e.Message}";
        }

        if (error != null)
        {
            yield return error;
            yield break;
        }

        foreach (string name in Names(Variables, source).Except(Names(Variables, translation)))
            yield return $"translation lost {name}";
        foreach (string name in Names(Calls, source, 1).Except(Names(Calls, translation, 1)))
            yield return $"translation lost {name}()";
        if (translationPlain < sourcePlain)
            yield return $"translation has {translationPlain} readable {{=...}} parts, the source has {sourcePlain}";
    }

    private static int CountPlain(object node) => node switch
    {
        MarkExpr mark => (mark.Kind == MarkKind.Plain ? 1 : 0) + CountPlain(mark.Content),
        InterpolatedStringExpr text => text.Parts.Sum(p => CountPlain(p)),
        AlternativesExpr alternatives => alternatives.Options.Count == 0 ? 0 : alternatives.Options.Max(o => CountPlain(o)),
        _ => 0
    };

    private static HashSet<string> Names(Regex regex, string text, int group = 0) =>
        new(regex.Matches(text ?? string.Empty).Select(m => m.Groups[group].Value));

    private static string Context(DlgLineEntry line)
    {
        string who = line.Kind switch
        {
            DlgLineKind.ChoiceTitle => "choice title",
            DlgLineKind.ChoiceOption => "Eliza's answer",
            _ => string.IsNullOrEmpty(line.Speaker) ? "narrator" : line.Speaker
        };
        string plain = line.Tags.Has("plain") ? ", for the player" : string.Empty;
        return $"{who}{plain} — {line.File}:{line.Line}";
    }

    private static void SetComment(StringTableEntry entry, string text)
    {
        var comment = entry.GetMetadata<Comment>();
        if (comment == null)
        {
            comment = new Comment();
            entry.AddMetadata(comment);
        }
        comment.CommentText = text;
    }
}
