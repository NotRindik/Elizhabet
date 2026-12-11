using System.Collections.Generic;
using System.IO;
using System.Linq;
using DIALOGUE.EditorTools;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;

public class DialogueOverridesSync : AssetPostprocessor
{
    private const string DefaultPath = "Assets/Localization/DialogueOverrides.asset";

    public static string LocaleOf(string path)
    {
        if (string.IsNullOrEmpty(path) || Path.GetExtension(path) != ".dlg") return null;

        string name = Path.GetFileNameWithoutExtension(path);
        int dot = name.LastIndexOf('.');
        if (dot <= 0 || dot == name.Length - 1) return null;

        string code = name.Substring(dot + 1);
        if (code == DialogueLocalization.SourceLocale) return null;
        return LocalizationEditorSettings.GetLocales().Any(l => l.Identifier.Code == code) ? code : null;
    }

    public static string SourcePathOf(string overridePath)
    {
        string name = Path.GetFileNameWithoutExtension(overridePath);
        string directory = Path.GetDirectoryName(overridePath)?.Replace('\\', '/');
        return $"{directory}/{name.Substring(0, name.LastIndexOf('.'))}.dlg";
    }

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(p => p.EndsWith(".dlg")))
            EditorApplication.delayCall += Rebuild;
    }

    [MenuItem("Tools/Dialogue/Localization/Rebuild Dialogue Overrides")]
    public static void Rebuild()
    {
        var entries = new List<DialogueOverridesSO.Entry>();

        foreach (string path in DlgLineIds.DialogueFiles())
        {
            string locale = LocaleOf(path);
            if (locale == null) continue;

            var source = AssetDatabase.LoadAssetAtPath<TextAsset>(SourcePathOf(path));
            if (!source)
            {
                Debug.LogWarning($"Dialogue override {path}: no source file {SourcePathOf(path)} next to it.");
                continue;
            }

            entries.Add(new DialogueOverridesSO.Entry
            {
                source = source,
                locale = locale,
                dialogue = AssetDatabase.LoadAssetAtPath<TextAsset>(path)
            });
        }

        var existing = Find();
        if (!existing && entries.Count == 0) return;

        var overrides = existing ? existing : Create();
        if (Same(overrides.entries, entries)) return;

        overrides.entries = entries;
        EditorUtility.SetDirty(overrides);
        AssetDatabase.SaveAssetIfDirty(overrides);
    }

    private static bool Same(List<DialogueOverridesSO.Entry> a, List<DialogueOverridesSO.Entry> b) =>
        a.Count == b.Count && a.Zip(b, (x, y) => x.source == y.source && x.locale == y.locale && x.dialogue == y.dialogue).All(same => same);

    private static DialogueOverridesSO Find()
    {
        string guid = AssetDatabase.FindAssets($"t:{nameof(DialogueOverridesSO)}").FirstOrDefault();
        return guid != null ? AssetDatabase.LoadAssetAtPath<DialogueOverridesSO>(AssetDatabase.GUIDToAssetPath(guid)) : null;
    }

    private static DialogueOverridesSO Create()
    {
        var created = ScriptableObject.CreateInstance<DialogueOverridesSO>();
        AssetDatabase.CreateAsset(created, DefaultPath);
        return created;
    }
}
