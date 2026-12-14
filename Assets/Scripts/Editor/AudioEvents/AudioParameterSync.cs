using System.Linq;
using UnityEditor;

public sealed class AudioParameterSync : AssetPostprocessor
{
    public static bool Sync(EventSound sound, AudioParameterBank bank)
    {
        if (sound == null || bank == null || sound.parameters == null)
            return false;
        bool changed = false;
        foreach (var p in sound.parameters)
        {
            if (string.IsNullOrEmpty(p.preset))
                continue;
            var preset = bank.Find(p.preset);
            if (preset == null)
                continue;
            if (Same(p, preset))
                continue;
            p.CopyDefinition(preset);
            changed = true;
        }
        return changed;
    }

    public static void SyncAll(AudioParameterBank bank)
    {
        if (bank == null)
            return;
        foreach (var guid in AssetDatabase.FindAssets("t:EventSound"))
        {
            var sound = AssetDatabase.LoadAssetAtPath<EventSound>(AssetDatabase.GUIDToAssetPath(guid));
            if (Sync(sound, bank))
                EditorUtility.SetDirty(sound);
        }
    }

    private static bool Same(EventParameter a, EventParameter b) =>
        a.kind == b.kind && a.scope == b.scope && a.builtin == b.builtin && a.min == b.min && a.max == b.max && a.defaultValue == b.defaultValue &&
        a.seekSpeed == b.seekSpeed && a.holdValue == b.holdValue && a.fallbackSlot == b.fallbackSlot && a.fromMaterial == b.fromMaterial && a.labels.SequenceEqual(b.labels);

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        foreach (var path in imported)
            if (path.EndsWith(".asset") && AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(AudioParameterBank))
                SyncAll(AssetDatabase.LoadAssetAtPath<AudioParameterBank>(path));
    }
}
