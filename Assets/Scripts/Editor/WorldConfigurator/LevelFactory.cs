using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace WorldMapEditor
{
    public static class LevelFactory
    {
        const string Prefabs = "Assets/_Main/Prefabs/";
        const string GroundMaterial = "Assets/_Main/Shaders/Material/Environment.mat";
        const string RevealMaterial = "Assets/_Main/Shaders/Material/ForegroundReveal.mat";

        static readonly string[] core = { "Entities/__ Managers", "Entities/& Eizhabethth", "Services/Main Camera", "Services/PlayerCamera", "Envoirment/Lights/GlobalLight" };

        public static string AskPath(string folder)
        {
            var path = EditorUtility.SaveFilePanelInProject("New Level", "New_Level", "unity", "Name of the scene and its folder", folder);
            if(string.IsNullOrEmpty(path)) return null;
            var name = Path.GetFileNameWithoutExtension(path);
            if(File.Exists(path) || LevelScanner.ScenePath(name) != null)
            {
                EditorUtility.DisplayDialog("New Level", "A scene named " + name + " already exists. Levels are found by name, so it has to be unique.", "OK");
                return null;
            }
            for(var i = 0; i < SceneManager.sceneCount; i++)
            {
                if(!string.IsNullOrEmpty(SceneManager.GetSceneAt(i).path)) continue;
                EditorUtility.DisplayDialog("New Level", "Save or close the untitled scene first.", "OK");
                return null;
            }
            return path;
        }

        public static bool CreateScene(string path)
        {
            var active = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                foreach(var name in core)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + name + ".prefab");
                    if(prefab != null) PrefabUtility.InstantiatePrefab(prefab, scene);
                    else Debug.LogWarning("World Configurator: prefab " + name + " not found, the new level is missing it");
                }
                AddGrid(scene);
                if(!EditorSceneManager.SaveScene(scene, path)) return false;
            }
            finally
            {
                if(active.IsValid()) SceneManager.SetActiveScene(active);
                EditorSceneManager.CloseScene(scene, true);
            }
            AddToBuild(path);
            return true;
        }

        static void AddGrid(Scene scene)
        {
            var root = new GameObject("Grid", typeof(Grid));
            SceneManager.MoveGameObjectToScene(root, scene);
            root.GetComponent<Grid>().cellSize = new Vector3(0.25f, 0.25f, 0);
            var ground = AddTilemap(root, "Ground", 0, Color.white);
            ground.layer = LayerMask.NameToLayer("Ground");
            ground.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Static;
            var composite = ground.AddComponent<CompositeCollider2D>();
            composite.geometryType = CompositeCollider2D.GeometryType.Polygons;
            ground.AddComponent<TilemapCollider2D>().compositeOperation = Collider2D.CompositeOperation.Merge;
            AddTilemap(root, "BG (-30)", -30, new Color(0.72f, 0.72f, 0.72f));
            AddTilemap(root, "ForeGround (60)", 60, new Color(0, 0, 0, 0.95f));

            var occluder = new SerializedObject(root.AddComponent<ForegroundOccluder>());
            occluder.FindProperty("revealMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(RevealMaterial);
            occluder.ApplyModifiedPropertiesWithoutUndo();
        }

        static GameObject AddTilemap(GameObject grid, string name, int order, Color color)
        {
            var layer = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
            layer.transform.SetParent(grid.transform, false);
            layer.GetComponent<Tilemap>().color = color;
            var renderer = layer.GetComponent<TilemapRenderer>();
            renderer.sortingOrder = order;
            var material = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterial);
            if(material != null) renderer.sharedMaterial = material;
            return layer;
        }

        static void AddToBuild(string path)
        {
            var scenes = EditorBuildSettings.scenes;
            if(scenes.Any(s => s.path == path)) return;
            EditorBuildSettings.scenes = scenes.Append(new EditorBuildSettingsScene(path, true)).ToArray();
        }

        public static SceneHandle CreateHandle(string scenePath)
        {
            var handle = ScriptableObject.CreateInstance<SceneHandle>();
            handle.sceneAsset = Path.GetFileNameWithoutExtension(scenePath);
            AssetDatabase.CreateAsset(handle, AssetDatabase.GenerateUniqueAssetPath(Path.ChangeExtension(scenePath, null) + "_Handle.asset"));
            AddToBuild(scenePath);
            return handle;
        }

        public static void CreatePassage(Scene scene, SceneHandle handle, string exit, Vector2 position, Vector2 side)
        {
            var passage = new GameObject(exit, typeof(BoxCollider2D), typeof(SceneTrans), typeof(TriggerEvent));
            SceneManager.MoveGameObjectToScene(passage, scene);
            passage.transform.position = position;
            var box = passage.GetComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.size = side.x != 0 ? new Vector2(1.5f, 4) : new Vector2(4, 1.5f);
            var spawn = new GameObject("SpawnPos").transform;
            spawn.SetParent(passage.transform, false);
            spawn.localPosition = -side * 2;
            var trans = passage.GetComponent<SceneTrans>();
            trans.asset = handle;
            trans.Enter = exit;
            trans.spawnPos = spawn;
            var trigger = passage.GetComponent<TriggerEvent>();
            trigger.triggerOnce = false;
            trigger.onTriggerEnter ??= new UnityEngine.Events.UnityEvent();
            UnityEventTools.AddPersistentListener(trigger.onTriggerEnter, trans.Transite);
            Undo.RegisterCreatedObjectUndo(passage, "Create Exit");
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = passage;
        }
    }
}
