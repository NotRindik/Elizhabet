using System.Linq;
using CHARACTERS;
using UnityEditor;
using UnityEngine;

public class CharacterConfigSync : AssetPostprocessor
{
    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (!imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(p => p.EndsWith(".asset")))
            return;

        foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(CharacterConfigSO)))
        {
            var config = AssetDatabase.LoadAssetAtPath<CharacterConfigSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (config) Refresh(config);
        }
    }

    [MenuItem("Tools/Dialogue/Refresh Character Configs")]
    private static void RefreshAll()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(CharacterConfigSO)))
        {
            var config = AssetDatabase.LoadAssetAtPath<CharacterConfigSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (config) Refresh(config);
        }
    }

    public static void Refresh(CharacterConfigSO config)
    {
        var folder = config.charactersFolder;
        if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder))
        {
            Debug.LogWarning($"[CharacterConfig] Папка '{folder}' не найдена", config);
            return;
        }

        var found = AssetDatabase.FindAssets("t:" + nameof(CharacterSO), new[] { folder })
            .Select(g => AssetDatabase.LoadAssetAtPath<CharacterSO>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(c => c)
            .OrderBy(c => c.CharacterName)
            .ToArray();

        foreach (var dup in found.GroupBy(c => (string.IsNullOrEmpty(c.alias) ? c.CharacterName : c.alias).ToLower()).Where(g => g.Count() > 1))
            Debug.LogWarning($"[CharacterConfig] Несколько персонажей с именем '{dup.Key}'", config);

        if (config.characters != null && config.characters.SequenceEqual(found))
            return;

        config.characters = found;
        EditorUtility.SetDirty(config);
        AssetDatabase.SaveAssetIfDirty(config);
    }
}
