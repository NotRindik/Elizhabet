using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WorldMapEditor
{
    [InitializeOnLoad]
    public static class LevelLauncher
    {
        const string StartKey = "WorldConfigurator.Start";

        static LevelLauncher()
        {
            var saved = SessionState.GetVector3(StartKey, Vector3.back);
            if(saved != Vector3.back) SceneLoader.startPoint = saved;
            EditorApplication.playModeStateChanged += OnStateChanged;
        }

        static void OnStateChanged(PlayModeStateChange state)
        {
            if(state == PlayModeStateChange.EnteredPlayMode) SessionState.EraseVector3(StartKey);
            if(state != PlayModeStateChange.EnteredEditMode) return;
            EditorSceneManager.playModeStartScene = null;
            SceneLoader.startPoint = null;
        }

        public static void Play(WorldMap.Level level)
        {
            Launch(level, null);
        }

        public static void PlayAt(WorldMap.Level level, Vector2 mapPoint)
        {
            Launch(level, mapPoint - level.offset);
        }

        public static void PlayAt(WorldMap.Level level, string exit)
        {
            var spawn = LevelScanner.ReadSpawn(level, exit);
            if(spawn == null) EditorUtility.DisplayDialog("Play", exit + " has no spawn point.", "OK");
            else Launch(level, spawn);
        }

        static void Launch(WorldMap.Level level, Vector2? point)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return;
            var path = LevelScanner.ScenePath(level.handle.sceneAsset);
            if(path == null || EditorUtility.scriptCompilationFailed)
            {
                EditorUtility.DisplayDialog("Play", path == null ? "Scene file not found." : "Fix the compile errors first.", "OK");
                return;
            }
            var open = SceneManager.sceneCount == 1 && SceneManager.GetActiveScene().path == path;
            EditorSceneManager.playModeStartScene = open ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            SceneLoader.startPoint = point;
            if(point != null) SessionState.SetVector3(StartKey, point.Value);
            else SessionState.EraseVector3(StartKey);
            EditorApplication.EnterPlaymode();
        }
    }
}
