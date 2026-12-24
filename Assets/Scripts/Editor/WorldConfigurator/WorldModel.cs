using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WorldMapEditor
{
    public enum LinkDirection { Both, Forward, Backward }

    public class WorldLink
    {
        public WorldMap.Level from;
        public WorldMap.Level to;
        public SceneExitData exit;
        public SceneExitData entry;
        public LinkDirection direction;
    }

    public class WorldProblem
    {
        public string text;
        public WorldMap.Level level;
        public string exit;
    }

    public class WorldModel
    {
        const float Gap = 14;

        readonly HashSet<string> scenes = new();

        public WorldMap Map { get; private set; }
        public List<WorldLink> Links { get; } = new();
        public List<WorldProblem> Problems { get; } = new();
        public WorldMap.Level Level { get; private set; }
        public string Exit { get; private set; }
        public WorldLink Link { get; private set; }
        public LocationGroup Group { get; private set; }
        public List<WorldMap.Level> Picked { get; } = new();

        public event Action Changed;
        public event Action Selected;
        public event Action SettingChanged;

        public void Reload()
        {
            Map = WorldMap.Load(true);
            Map.Sync();
            FindScenes();
            PlaceNew();
            Rebuild();
        }

        void FindScenes()
        {
            scenes.Clear();
            foreach(var guid in AssetDatabase.FindAssets("t:Scene")) scenes.Add(Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(guid)));
        }

        public void Rebuild()
        {
            var exit = Link?.exit;
            var entry = Link?.entry;
            CollectLinks();
            CollectProblems();
            if(Level != null && !Map.levels.Contains(Level)) Level = Map.Find(Level.handle);
            var picked = Picked.ConvertAll(l => l.handle);
            Picked.Clear();
            Picked.AddRange(Map.levels.FindAll(l => l.handle != null && picked.Contains(l.handle)));
            Link = Links.Find(l => (l.exit == exit && l.entry == entry) || (l.exit == entry && l.entry == exit));
            if(Link != null && Link.exit != exit) Flip(Link);
            Changed?.Invoke();
        }

        static void Flip(WorldLink link)
        {
            (link.from, link.to) = (link.to, link.from);
            (link.exit, link.entry) = (link.entry, link.exit);
            if(link.direction == LinkDirection.Forward) link.direction = LinkDirection.Backward;
            else if(link.direction == LinkDirection.Backward) link.direction = LinkDirection.Forward;
        }

        public void Select(WorldMap.Level level, string exit, WorldLink link)
        {
            Level = level;
            Exit = exit;
            Link = link;
            Group = null;
            Picked.Clear();
            if(level != null) Picked.Add(level);
            Selected?.Invoke();
        }

        public void Pick(IEnumerable<WorldMap.Level> levels)
        {
            var picked = levels.Distinct().ToList();
            Select(picked.Count == 1 ? picked[0] : null, null, null);
            if(picked.Count < 2) return;
            Picked.AddRange(picked);
            Selected?.Invoke();
        }

        public void Toggle(WorldMap.Level level)
        {
            Pick(Picked.Contains(level) ? Picked.Where(l => l != level) : Picked.Append(level));
        }

        public void SelectGroup(LocationGroup group)
        {
            Level = null;
            Exit = null;
            Link = null;
            Group = group;
            Picked.Clear();
            Selected?.Invoke();
        }

        public bool Matches(WorldMap.Level level, string search)
        {
            if(string.IsNullOrWhiteSpace(search)) return true;
            var handle = level.handle;
            return Contains(level.Name, search) || Contains(level.note, search) || (level.status != WorldMap.LevelStatus.None && Contains(level.status.ToString(), search)) || Contains(handle.Title, search) || (handle.group != null && Contains(handle.group.name, search)) || Plays(handle.Music, search) || Plays(handle.Ambience, search)
                || handle.exits.Exists(e => e != null && Contains(e.exit, search)) || level.points.Exists(p => Contains(p.name, search));
        }

        static bool Plays(LocationTheme theme, string search)
        {
            return theme != null && theme.sound != null && Contains(theme.sound.name, search);
        }

        static bool Contains(string text, string search)
        {
            return text != null && text.IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public LocationGroup CreateGroup(WorldMap.Level level, Vector2 center)
        {
            var group = ScriptableObject.CreateInstance<LocationGroup>();
            var number = Map.catalog.groups.Count;
            group.name = "Group " + (number + 1);
            group.color = Color.HSVToRGB(Mathf.Repeat(0.55f + number * 0.38f, 1), 0.5f, 0.85f);
            Edit("Create Group", () =>
            {
                AssetDatabase.AddObjectToAsset(group, Map.catalog);
                Undo.RegisterCreatedObjectUndo(group, "Create Group");
                Undo.RegisterCompleteObjectUndo(Map, "Create Group");
                Undo.RegisterCompleteObjectUndo(Map.catalog, "Create Group");
                Map.catalog.groups.Add(group);
                if(level != null) Assign(level, group);
                var frame = new WorldMap.Frame { group = group, area = new Rect(center - new Vector2(40, 25), new Vector2(80, 50)) };
                Map.FitFrame(frame);
                Map.frames.Add(frame);
                MatchLevels(frame, frame.area);
                EditorUtility.SetDirty(Map);
                EditorUtility.SetDirty(Map.catalog);
            });
            SelectGroup(group);
            return group;
        }

        public void FitGroup(WorldMap.Frame frame)
        {
            Undo.RegisterCompleteObjectUndo(Map, "Fit Group");
            Map.FitFrame(frame);
            Map.MarkChanged();
            Changed?.Invoke();
        }

        public void Refresh(WorldMap.Level level)
        {
            if(!LevelScanner.Scan(level)) return;
            Map.MarkChanged();
            WorldMap.RaiseUpdated();
        }

        public WorldMap.Level Nearest(Vector2 point)
        {
            return Map.levels.OrderBy(l => (l.MapArea.center - point).sqrMagnitude).FirstOrDefault();
        }

        public List<string> FreeScenes()
        {
            return AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Map.FindScene(Path.GetFileNameWithoutExtension(p)) == null).ToList();
        }

        public void AddLevel(string scenePath, Vector2 center)
        {
            var handle = LevelFactory.CreateHandle(scenePath);
            Map.Sync();
            FindScenes();
            var level = Map.Find(handle);
            LevelScanner.Scan(level);
            level.offset = center - level.Area.center;
            level.placed = true;
            foreach(var point in level.points)
                if(!string.IsNullOrEmpty(point.name) && FindExit(level, point.name) == null) AppendExit(level, point.name);
            var frame = Map.FrameAt(level);
            if(frame != null)
            {
                frame.Include(level);
                handle.group = frame.group;
            }
            EditorUtility.SetDirty(handle);
            EditorUtility.SetDirty(Map);
            SaveChanges();
            Rebuild();
            Select(level, null, null);
        }

        public void AddExit(WorldMap.Level level, string exit)
        {
            Edit("Add Exit", () => AppendExit(level, exit));
            Select(level, exit, null);
        }

        public void CreateExit(WorldMap.Level level, string exit, Vector2 point)
        {
            if(level.Point(exit) != null || FindExit(level, exit) != null)
            {
                EditorUtility.DisplayDialog("New Exit", level.Name + " already has an exit named " + exit + ".", "OK");
                return;
            }
            LevelScanner.Open(level, null);
            var scene = SceneManager.GetSceneByPath(LevelScanner.ScenePath(level.handle.sceneAsset) ?? "");
            if(!scene.isLoaded) return;
            Edit("Create Exit", () =>
            {
                Undo.RegisterCompleteObjectUndo(Map, "Create Exit");
                level.points.Add(new WorldMap.ExitPoint { name = exit, position = point - level.offset, hasSpawn = true });
                EditorUtility.SetDirty(Map);
                AppendExit(level, exit);
                LevelFactory.CreatePassage(scene, level.handle, exit, point - level.offset, SideOf(level, exit));
            });
            Select(level, exit, null);
        }

        static void AppendExit(WorldMap.Level level, string name)
        {
            var handle = level.handle;
            var exit = ScriptableObject.CreateInstance<SceneExitData>();
            exit.name = "subasset_" + handle.exits.Count;
            exit.exit = name;
            AssetDatabase.AddObjectToAsset(exit, handle);
            Undo.RegisterCreatedObjectUndo(exit, "Add Exit");
            Undo.RegisterCompleteObjectUndo(handle, "Add Exit");
            handle.exits.Add(exit);
            EditorUtility.SetDirty(handle);
        }

        public void DeleteGroup(LocationGroup group)
        {
            SelectGroup(null);
            Edit("Delete Group", () =>
            {
                Undo.RegisterCompleteObjectUndo(Map, "Delete Group");
                Undo.RegisterCompleteObjectUndo(Map.catalog, "Delete Group");
                foreach(var level in Members(group)) Assign(level, null);
                Map.frames.RemoveAll(f => f.group == group);
                Map.catalog.groups.Remove(group);
                Undo.DestroyObjectImmediate(group);
                EditorUtility.SetDirty(Map);
                EditorUtility.SetDirty(Map.catalog);
            });
        }

        public List<WorldMap.Level> Members(LocationGroup group)
        {
            return Map.levels.FindAll(l => l.handle != null && l.handle.group == group);
        }

        public void SetGroup(WorldMap.Level level, LocationGroup group)
        {
            Edit("Change Group", () => Assign(level, group));
        }

        public void SetGroups(IReadOnlyList<(WorldMap.Level level, LocationGroup group)> changes)
        {
            Edit("Change Group", () =>
            {
                foreach(var (level, group) in changes) Assign(level, group);
            });
        }

        public void SetGroups(IEnumerable<WorldMap.Level> levels, LocationGroup group)
        {
            SetGroups(levels.Select(l => (l, group)).ToList());
        }

        public void FrameChanged(WorldMap.Frame frame, Rect before)
        {
            Edit("Change Group Frame", () =>
            {
                MatchLevels(frame, before);
                Map.MarkChanged();
            });
        }

        void MatchLevels(WorldMap.Frame frame, Rect before)
        {
            foreach(var level in Map.levels)
            {
                if(level.handle == null) continue;
                var member = level.handle.group == frame.group;
                var target = Map.FrameAt(level);
                if(target == frame && !member) Assign(level, frame.group);
                else if(target != frame && member && before.Contains(level.MapArea.center)) Assign(level, target?.group);
            }
        }

        static void Assign(WorldMap.Level level, LocationGroup group)
        {
            Undo.RecordObject(level.handle, "Change Group");
            level.handle.group = group;
            EditorUtility.SetDirty(level.handle);
        }

        public void SetStatus(IReadOnlyList<WorldMap.Level> levels, WorldMap.LevelStatus status)
        {
            Undo.RecordObject(Map, "Level Status");
            foreach(var level in levels) level.status = status;
            Map.MarkChanged();
            Rebuild();
        }

        public void EditLevels(IEnumerable<WorldMap.Level> levels, Action<SceneHandle> action)
        {
            var handles = levels.Select(l => l.handle).ToArray();
            Undo.RecordObjects(handles, "World Setting");
            foreach(var handle in handles)
            {
                action(handle);
                EditorUtility.SetDirty(handle);
            }
            SettingChanged?.Invoke();
        }

        public void EditSetting(UnityEngine.Object target, Action action)
        {
            Undo.RecordObject(target, "World Setting");
            action();
            EditorUtility.SetDirty(target);
            SettingChanged?.Invoke();
        }

        public bool HasProblem(WorldMap.Level level, string exit)
        {
            return Problems.Exists(p => p.level == level && (exit == null || p.exit == exit));
        }

        public SceneExitData FindExit(WorldMap.Level level, string exit)
        {
            return level?.handle == null ? null : level.handle.exits.Find(e => e != null && e.exit == exit);
        }

        public WorldLink LinkOf(SceneExitData exit)
        {
            return Links.Find(l => l.exit == exit) ?? Links.Find(l => l.entry == exit);
        }

        void CollectLinks()
        {
            Links.Clear();
            foreach(var level in Map.levels)
            {
                foreach(var exit in level.handle.exits)
                {
                    if(exit == null) continue;
                    var target = Map.Find(exit.asset);
                    var entry = FindExit(target, exit.Enter);
                    if(entry == null) continue;
                    var twoWay = Leads(entry, level.handle, exit.exit);
                    if(twoWay && Links.Exists(l => l.exit == entry && l.entry == exit)) continue;
                    Links.Add(new WorldLink { from = level, to = target, exit = exit, entry = entry, direction = twoWay ? LinkDirection.Both : LinkDirection.Forward });
                }
            }
        }

        static bool Leads(SceneExitData exit, SceneHandle handle, string entry)
        {
            return exit.asset == handle && exit.Enter == entry;
        }

        void CollectProblems()
        {
            Problems.Clear();
            foreach(var level in Map.levels)
            {
                if(!scenes.Contains(level.handle.sceneAsset)) Add(level, null, "Scene file not found");
                if(level.handle.music.mode == LocationThemeMode.Own && level.handle.music.sound == null) Add(level, null, "Own music is chosen but no theme is set");
                if(level.handle.ambience.mode == LocationThemeMode.Own && level.handle.ambience.sound == null) Add(level, null, "Own ambience is chosen but no sound is set");
                foreach(var exit in level.handle.exits)
                {
                    if(exit == null) continue;
                    var entered = Links.Exists(l => (l.entry == exit && l.direction != LinkDirection.Backward) || (l.exit == exit && l.direction != LinkDirection.Forward));
                    if(exit.asset == null && !entered) Add(level, exit.exit, "Leads nowhere");
                    if(exit.asset != null && FindExit(Map.Find(exit.asset), exit.Enter) == null) Add(level, exit.exit, "Target exit '" + exit.Enter + "' does not exist in " + exit.asset.sceneAsset);
                    if(!level.IsScanned) continue;
                    var point = level.Point(exit.exit);
                    if(point == null) Add(level, exit.exit, "No passage with this name in the scene");
                    else if(entered && !point.hasSpawn) Add(level, exit.exit, "Spawn Pos is empty, the player cannot arrive here");
                }
                foreach(var point in level.points)
                    if(FindExit(level, point.name) == null) Add(level, point.name, "Passage in the scene is missing in the Scene Handle");
            }
        }

        void Add(WorldMap.Level level, string exit, string text)
        {
            Problems.Add(new WorldProblem { level = level, exit = exit, text = text });
        }

        public void Connect(WorldMap.Level a, SceneExitData exit, WorldMap.Level b, SceneExitData entry)
        {
            Edit("Connect Levels", () =>
            {
                Release(exit);
                Release(entry);
                Aim(exit, b.handle, entry.exit);
                Aim(entry, a.handle, exit.exit);
            });
            Select(null, null, LinkOf(exit));
        }

        public void SetDirection(WorldLink link, LinkDirection direction)
        {
            Edit("Link Direction", () =>
            {
                if(direction == LinkDirection.Backward) Aim(link.exit, null, "");
                else Aim(link.exit, link.to.handle, link.entry.exit);
                if(direction == LinkDirection.Forward) Aim(link.entry, null, "");
                else Aim(link.entry, link.from.handle, link.exit.exit);
            });
        }

        public void Disconnect(WorldLink link)
        {
            Edit("Disconnect Levels", () =>
            {
                if(Leads(link.entry, link.from.handle, link.exit.exit)) Aim(link.entry, null, "");
                if(Leads(link.exit, link.to.handle, link.entry.exit)) Aim(link.exit, null, "");
            });
            Select(null, null, null);
        }

        void Release(SceneExitData exit)
        {
            foreach(var link in Links)
            {
                if(link.direction != LinkDirection.Both) continue;
                if(link.exit == exit) Aim(link.entry, null, "");
                if(link.entry == exit) Aim(link.exit, null, "");
            }
        }

        static void Aim(SceneExitData exit, SceneHandle handle, string entry)
        {
            Undo.RecordObject(exit, "World Link");
            exit.asset = handle;
            exit.Enter = entry;
            EditorUtility.SetDirty(exit);
        }

        void Edit(string title, Action action)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(title);
            action();
            Undo.IncrementCurrentGroup();
            Rebuild();
        }

        public void SaveChanges()
        {
            if(Map == null) return;
            AssetDatabase.StartAssetEditing();
            try
            {
                AssetDatabase.SaveAssetIfDirty(Map);
                if(Map.catalog != null) AssetDatabase.SaveAssetIfDirty(Map.catalog);
                foreach(var level in Map.levels)
                    if(level.handle != null) AssetDatabase.SaveAssetIfDirty(level.handle);
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        public void Arrange()
        {
            Undo.RecordObject(Map, "Arrange Levels");
            foreach(var level in Map.levels) level.placed = false;
            PlaceNew();
            foreach(var frame in Map.frames) Map.FitFrame(frame);
            Map.MarkChanged();
            Changed?.Invoke();
        }

        public void PlaceNew()
        {
            if(!Map.levels.Exists(l => !l.placed && l.IsScanned)) return;
            CollectLinks();
            var queue = new Queue<WorldMap.Level>(Map.levels.FindAll(l => l.placed));
            while(true)
            {
                while(queue.Count > 0)
                {
                    var level = queue.Dequeue();
                    foreach(var link in Links)
                    {
                        if(link.from == level && !link.to.placed && link.to.IsScanned) queue.Enqueue(PlaceNear(level, link.exit.exit, link.to, link.entry.exit));
                        if(link.to == level && !link.from.placed && link.from.IsScanned) queue.Enqueue(PlaceNear(level, link.entry.exit, link.from, link.exit.exit));
                    }
                }
                var next = Map.levels.Find(l => !l.placed && l.IsScanned);
                if(next == null) break;
                var right = 0f;
                foreach(var level in Map.levels)
                    if(level.placed) right = Mathf.Max(right, level.MapArea.xMax + Gap);
                next.offset = new Vector2(right, 0) - next.Area.min;
                next.placed = true;
                queue.Enqueue(next);
            }
            Map.MarkChanged();
        }

        WorldMap.Level PlaceNear(WorldMap.Level level, string exit, WorldMap.Level other, string entry)
        {
            var side = SideOf(level, exit);
            other.offset = level.MapPoint(exit) + side * Gap - (other.MapPoint(entry) - other.offset);
            for(var i = 0; i < 200 && Overlaps(other); i++) other.offset += side * 4;
            other.placed = true;
            return other;
        }

        bool Overlaps(WorldMap.Level level)
        {
            var area = level.MapArea;
            area.min -= Vector2.one * 5;
            area.max += Vector2.one * 5;
            return Map.levels.Exists(l => l != level && l.placed && l.MapArea.Overlaps(area));
        }

        public static Vector2 SideOf(WorldMap.Level level, string exit)
        {
            var area = level.MapArea;
            var point = level.MapPoint(exit);
            var left = point.x - area.xMin;
            var right = area.xMax - point.x;
            var bottom = point.y - area.yMin;
            var top = area.yMax - point.y;
            var min = Mathf.Min(Mathf.Min(left, right), Mathf.Min(bottom, top));
            if(min == left) return Vector2.left;
            if(min == right) return Vector2.right;
            return min == bottom ? Vector2.down : Vector2.up;
        }
    }
}
