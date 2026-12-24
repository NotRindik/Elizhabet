using System.Collections.Generic;
using UnityEngine;

public class LocationCatalog : ScriptableObject
{
    public List<SceneHandle> levels = new();
    public List<LocationGroup> groups = new();

    public static LocationCatalog Load() => Resources.Load<LocationCatalog>("SO/Configs/LocationCatalog");

    public SceneHandle Find(string sceneName)
    {
        return levels.Find(l => l != null && l.sceneAsset == sceneName);
    }
}
