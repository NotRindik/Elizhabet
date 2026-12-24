using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace WorldMapEditor
{
    public class WorldMap : ScriptableObject
    {
        public const string Folder = "Assets/Scripts/Editor/WorldConfigurator/Data";
        const string CatalogPath = "Assets/Resources/SO/Configs/LocationCatalog.asset";
        const string AssetPath = Folder + "/WorldMap.asset";

        [Serializable]
        public class ExitPoint
        {
            public string name;
            public Vector2 position;
            public bool hasSpawn;
        }

        public enum LevelStatus { None, Draft, Art, Done }

        [Serializable]
        public class Level
        {
            public SceneHandle handle;
            public Vector2 offset;
            public bool placed;
            public Rect bounds;
            public Texture2D preview;
            public LevelStatus status;
            public string note = "";
            public List<ExitPoint> points = new();

            public bool IsScanned => bounds.width > 0;
            public string Name => handle != null ? handle.sceneAsset : "Missing";
            public Rect Area => IsScanned ? bounds : new Rect(0, 0, 40, 20);
            public Rect MapArea => new(Area.position + offset, Area.size);

            public ExitPoint Point(string exit)
            {
                return points.Find(p => p.name == exit);
            }

            public Vector2 MapPoint(string exit)
            {
                var point = Point(exit);
                return (point != null ? point.position : Area.center) + offset;
            }
        }

        [Serializable]
        public class Frame
        {
            public LocationGroup group;
            public Rect area;

            public bool Holds(Level level)
            {
                return area.Contains(level.MapArea.center);
            }

            public void Include(Level level)
            {
                var other = Around(level);
                area = Rect.MinMaxRect(Mathf.Min(area.xMin, other.xMin), Mathf.Min(area.yMin, other.yMin), Mathf.Max(area.xMax, other.xMax), Mathf.Max(area.yMax, other.yMax));
            }

            public static Rect Around(Level level)
            {
                var area = level.MapArea;
                return Rect.MinMaxRect(area.xMin - 6, area.yMin - 6, area.xMax + 6, area.yMax + 18);
            }
        }

        public LocationCatalog catalog;
        public List<Level> levels = new();
        public List<Frame> frames = new();

        public static event Action Updated;

        public static WorldMap Load(bool create)
        {
            var map = AssetDatabase.LoadAssetAtPath<WorldMap>(AssetPath);
            if(map != null || !create) return map;
            Directory.CreateDirectory(Folder);
            map = CreateInstance<WorldMap>();
            AssetDatabase.CreateAsset(map, AssetPath);
            return map;
        }

        public static void RaiseUpdated()
        {
            Updated?.Invoke();
        }

        public Level Find(SceneHandle handle)
        {
            return handle == null ? null : levels.Find(l => l.handle == handle);
        }

        public Level FindScene(string sceneName)
        {
            return levels.Find(l => l.handle != null && l.handle.sceneAsset == sceneName);
        }

        public void Sync()
        {
            var changed = levels.RemoveAll(l => l.handle == null) > 0;
            foreach(var guid in AssetDatabase.FindAssets("t:SceneHandle"))
            {
                var handle = AssetDatabase.LoadAssetAtPath<SceneHandle>(AssetDatabase.GUIDToAssetPath(guid));
                if(handle == null || Find(handle) != null) continue;
                levels.Add(new Level { handle = handle });
                changed = true;
            }
            if(catalog == null)
            {
                catalog = AssetDatabase.LoadAssetAtPath<LocationCatalog>(CatalogPath);
                if(catalog == null)
                {
                    catalog = CreateInstance<LocationCatalog>();
                    AssetDatabase.CreateAsset(catalog, CatalogPath);
                }
                changed = true;
            }
            var handles = levels.ConvertAll(l => l.handle);
            if(catalog.groups.RemoveAll(g => g == null) > 0 || !catalog.levels.SequenceEqual(handles))
            {
                catalog.levels = handles;
                EditorUtility.SetDirty(catalog);
            }
            if(frames.RemoveAll(f => f.group == null) > 0) changed = true;
            foreach(var group in catalog.groups)
            {
                if(frames.Exists(f => f.group == group)) continue;
                frames.Add(new Frame { group = group });
                FitFrame(frames[^1]);
                changed = true;
            }
            if(changed) MarkChanged();
        }

        public Frame FrameAt(Level level)
        {
            Frame best = null;
            foreach(var frame in frames)
            {
                if(frame.group == null || !frame.Holds(level)) continue;
                if(best == null || frame.area.width * frame.area.height < best.area.width * best.area.height) best = frame;
            }
            return best;
        }

        public Frame FrameOf(LocationGroup group)
        {
            return group == null ? null : frames.Find(f => f.group == group);
        }

        public void FitFrame(Frame frame)
        {
            var members = levels.FindAll(l => l.handle != null && l.handle.group == frame.group);
            if(members.Count > 0) frame.area = Frame.Around(members[0]);
            else if(frame.area.width < 1) frame.area = new Rect(0, 0, 80, 50);
            foreach(var level in members) frame.Include(level);
        }

        public void MarkChanged()
        {
            EditorUtility.SetDirty(this);
        }
    }
}
