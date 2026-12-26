using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WorldMapEditor
{
    [InitializeOnLoad]
    public static class LevelScanner
    {
        const int MaxSide = 2048;
        const float PixelsPerUnit = 16;
        const float ProbePixelsPerUnit = 4;
        const float Padding = 2;
        const string WaitingKey = "WorldConfigurator.Waiting";

        static LevelScanner()
        {
            EditorSceneManager.sceneSaved += OnSceneSaved;
            EditorApplication.playModeStateChanged += _ => EditorApplication.delayCall += ScanSaved;
            EditorApplication.delayCall += ScanSaved;
        }

        static void OnSceneSaved(Scene scene)
        {
            var waiting = Waiting.Split('|').ToList();
            if(!waiting.Contains(scene.name)) waiting.Add(scene.name);
            Waiting = string.Join("|", waiting);
            EditorApplication.delayCall += ScanSaved;
        }

        static string Waiting
        {
            get => EditorUserSettings.GetConfigValue(WaitingKey) ?? "";
            set => EditorUserSettings.SetConfigValue(WaitingKey, value);
        }

        static bool MapShown => Resources.FindObjectsOfTypeAll<WorldConfigurator>().Any(w => w.rootVisualElement.panel != null);

        public static void ScanSaved()
        {
            var waiting = Waiting;
            if(waiting == "" || EditorApplication.isPlayingOrWillChangePlaymode || !MapShown) return;
            Waiting = "";
            var map = WorldMap.Load(false);
            if(map == null) return;
            var changed = false;
            foreach(var sceneName in waiting.Split('|'))
            {
                var level = map.FindScene(sceneName);
                if(level != null && Scan(level)) changed = true;
            }
            if(!changed) return;
            map.MarkChanged();
            WorldMap.RaiseUpdated();
        }

        public static string ScenePath(string sceneName)
        {
            foreach(var guid in AssetDatabase.FindAssets(sceneName + " t:Scene"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if(Path.GetFileNameWithoutExtension(path) == sceneName) return path;
            }
            return null;
        }

        public static void ScanAll(WorldMap map)
        {
            try
            {
                for(var i = 0; i < map.levels.Count; i++)
                {
                    if(EditorUtility.DisplayCancelableProgressBar("World Configurator", map.levels[i].Name, i / (float)map.levels.Count)) break;
                    Scan(map.levels[i]);
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            map.MarkChanged();
            WorldMap.RaiseUpdated();
        }

        public static bool Scan(WorldMap.Level level)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode || level.handle == null) return false;
            var path = ScenePath(level.handle.sceneAsset);
            if(path == null) return false;

            var scene = SceneManager.GetSceneByPath(path);
            var live = scene.IsValid() && scene.isLoaded;
            var logging = Debug.unityLogger.logEnabled;
            try
            {
                Debug.unityLogger.logEnabled = false;
                if(!live) scene = EditorSceneManager.OpenPreviewScene(path);
                foreach(var root in scene.GetRootGameObjects())
                    foreach(var canvas in root.GetComponentsInChildren<PixelCanvas>()) PixelCanvasSync.Sync(canvas);
                Read(level, scene);
            }
            finally
            {
                if(!live && scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
                Debug.unityLogger.logEnabled = logging;
            }
            return true;
        }

        static void Read(WorldMap.Level level, Scene scene)
        {
            level.points.Clear();
            var found = false;
            var area = new Bounds();
            var ground = LayerMask.NameToLayer("Ground");
            foreach(var root in scene.GetRootGameObjects())
            {
                foreach(var collider in root.GetComponentsInChildren<Collider2D>())
                {
                    if(collider.isTrigger || !collider.enabled || collider.gameObject.layer != ground || collider.bounds.size == Vector3.zero) continue;
                    Include(ref area, ref found, collider.bounds);
                }
                foreach(var passage in root.GetComponentsInChildren<SceneTrans>(true))
                {
                    var collider = passage.GetComponentInChildren<Collider2D>();
                    var center = collider != null && collider.bounds.size != Vector3.zero ? collider.bounds.center : passage.transform.position;
                    level.points.Add(new WorldMap.ExitPoint { name = passage.Enter, position = center, hasSpawn = passage.spawnPos != null });
                }
            }
            var grounded = found;
            if(!found)
            {
                foreach(var root in scene.GetRootGameObjects())
                    foreach(var renderer in root.GetComponentsInChildren<SpriteRenderer>())
                        if(renderer.sprite != null) Include(ref area, ref found, renderer.bounds);
            }
            foreach(var point in level.points) Include(ref area, ref found, new Bounds(point.position, Vector3.one * 2));
            if(!found) return;

            var rect = Rect.MinMaxRect(area.min.x - Padding, area.min.y - Padding, area.max.x + Padding, area.max.y + Padding);
            var camera = EditorUtility.CreateGameObjectWithHideFlags("World Preview", HideFlags.HideAndDontSave, typeof(Camera)).GetComponent<Camera>();
            try
            {
                camera.scene = scene;
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.055f, 0.055f, 0.065f);
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 2000;
                level.bounds = Trim(camera, rect, level);
                if(!grounded) level.bounds = AtLeast(level.bounds, new Vector2(32, 18));
                var texture = Render(camera, level.bounds, PixelsPerUnit);
                level.preview = Store(level, texture);
                Object.DestroyImmediate(texture);
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
            }
        }

        static Rect AtLeast(Rect rect, Vector2 size)
        {
            size = Vector2.Max(rect.size, size);
            return new Rect(rect.center - size * 0.5f, size);
        }

        static void Include(ref Bounds area, ref bool found, Bounds bounds)
        {
            if(found) area.Encapsulate(bounds);
            else area = bounds;
            found = true;
        }

        static Rect Trim(Camera camera, Rect rect, WorldMap.Level level)
        {
            var texture = Render(camera, rect, ProbePixelsPerUnit);
            var pixels = texture.GetPixels32();
            var width = texture.width;
            var height = texture.height;
            Object.DestroyImmediate(texture);

            var columns = new int[width];
            var rows = new int[height];
            for(var i = 0; i < pixels.Length; i++)
            {
                if(pixels[i].r + pixels[i].g + pixels[i].b < 110) continue;
                columns[i % width]++;
                rows[i / width]++;
            }
            int left = System.Array.FindIndex(columns, n => n > 2), right = System.Array.FindLastIndex(columns, n => n > 2);
            int bottom = System.Array.FindIndex(rows, n => n > 2), top = System.Array.FindLastIndex(rows, n => n > 2);
            if(left < 0 || bottom < 0) return rect;

            var min = rect.min + new Vector2(left * rect.width / width, bottom * rect.height / height);
            var max = rect.min + new Vector2((right + 1) * rect.width / width, (top + 1) * rect.height / height);
            foreach(var point in level.points)
            {
                min = Vector2.Min(min, point.position);
                max = Vector2.Max(max, point.position);
            }
            min = Vector2.Max(rect.min, min - Vector2.one * Padding);
            max = Vector2.Min(rect.max, max + Vector2.one * Padding);
            return new Rect(min, max - min);
        }

        static Texture2D Render(Camera camera, Rect rect, float pixelsPerUnit)
        {
            var scale = Mathf.Min(pixelsPerUnit, MaxSide / Mathf.Max(rect.width, rect.height));
            var width = Mathf.Max(8, Mathf.RoundToInt(rect.width * scale));
            var height = Mathf.Max(8, Mathf.RoundToInt(rect.height * scale));
            camera.transform.position = new Vector3(rect.center.x, rect.center.y, -500);
            camera.orthographicSize = rect.height * 0.5f;
            camera.aspect = rect.width / rect.height;

            var target = RenderTexture.GetTemporary(width, height, 24);
            var previous = RenderTexture.active;
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(target);
            return texture;
        }

        static Texture2D Store(WorldMap.Level level, Texture2D texture)
        {
            var folder = WorldMap.Folder + "/Previews";
            Directory.CreateDirectory(folder);
            var path = folder + "/" + level.handle.sceneAsset + ".png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if(importer.npotScale != TextureImporterNPOTScale.None || !importer.mipmapEnabled || importer.textureType != TextureImporterType.Default)
            {
                importer.textureType = TextureImporterType.Default;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Trilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = MaxSide;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        public static Vector2? ReadSpawn(WorldMap.Level level, string exit)
        {
            var path = ScenePath(level.handle.sceneAsset);
            if(path == null) return null;
            var scene = SceneManager.GetSceneByPath(path);
            var live = scene.IsValid() && scene.isLoaded;
            var logging = Debug.unityLogger.logEnabled;
            try
            {
                Debug.unityLogger.logEnabled = false;
                if(!live) scene = EditorSceneManager.OpenPreviewScene(path);
                foreach(var root in scene.GetRootGameObjects())
                    foreach(var passage in root.GetComponentsInChildren<SceneTrans>(true))
                        if(passage.Enter == exit && passage.spawnPos != null) return passage.spawnPos.position;
                return null;
            }
            finally
            {
                if(!live && scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
                Debug.unityLogger.logEnabled = logging;
            }
        }

        public static void Open(WorldMap.Level level, string exit)
        {
            var path = ScenePath(level.handle.sceneAsset);
            if(path == null) return;
            var scene = SceneManager.GetSceneByPath(path);
            if(!scene.isLoaded)
            {
                if(EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(path);
            }
            if(string.IsNullOrEmpty(exit)) return;
            foreach(var root in scene.GetRootGameObjects())
            {
                foreach(var passage in root.GetComponentsInChildren<SceneTrans>(true))
                {
                    if(passage.Enter != exit) continue;
                    Selection.activeGameObject = passage.gameObject;
                    if(SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.LookAt(passage.transform.position, Quaternion.identity, 12);
                    return;
                }
            }
        }
    }
}
