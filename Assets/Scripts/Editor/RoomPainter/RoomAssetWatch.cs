using System.Linq;
using UnityEditor;

public class RoomAssetWatch : AssetPostprocessor
{
    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(RoomPaint.Uses)) RoomPaint.ReloadSets();
    }
}
