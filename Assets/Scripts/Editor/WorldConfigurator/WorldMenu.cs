using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WorldMapEditor
{
    public class WorldMenu
    {
        readonly WorldModel model;
        readonly WorldCanvas canvas;

        public WorldMenu(WorldModel model, WorldCanvas canvas)
        {
            this.model = model;
            this.canvas = canvas;
        }

        public void ShowWorld(Rect at, Vector2 point)
        {
            var menu = new GenericMenu();
            AddCreation(menu, point);
            menu.AddSeparator("");
            Add(menu, "Fit", canvas.Fit);
            Add(menu, "Arrange levels", () =>
            {
                model.Arrange();
                model.Select(null, null, null);
                canvas.Fit();
            });
            Add(menu, "Refresh previews", () => LevelScanner.ScanAll(model.Map));
            menu.DropDown(at);
        }

        public void ShowGroup(Rect at, Vector2 point, WorldMap.Frame frame)
        {
            var menu = new GenericMenu();
            AddCreation(menu, point);
            menu.AddSeparator("");
            Add(menu, "Rename group...", () => canvas.AskName(point, frame.group.name, name =>
            {
                model.EditSetting(frame.group, () => frame.group.name = name);
                model.Rebuild();
            }));
            Add(menu, "Fit frame to levels", () => model.FitGroup(frame));
            Add(menu, "Delete group", () => model.DeleteGroup(frame.group));
            menu.DropDown(at);
        }

        public void ShowLevel(Rect at, Vector2 point, WorldMap.Level level)
        {
            var menu = new GenericMenu();
            var editing = !EditorApplication.isPlayingOrWillChangePlaymode;
            Add(menu, "Play from here", () => LevelLauncher.PlayAt(level, point), editing);
            Add(menu, "Play level", () => LevelLauncher.Play(level), editing);
            menu.AddSeparator("");
            Add(menu, "Open scene", () => LevelScanner.Open(level, null));
            Add(menu, "Refresh preview", () => model.Refresh(level));
            Add(menu, "Show asset", () => EditorGUIUtility.PingObject(level.handle));
            menu.AddSeparator("");
            Add(menu, "New exit here...", () => canvas.AskName(point, "", name => model.CreateExit(level, name, point)), !EditorApplication.isPlaying);
            Add(menu, "Group/New group", () => model.CreateGroup(level, point));
            menu.AddSeparator("Group/");
            menu.AddItem(new GUIContent("Group/No group"), level.handle.group == null, () => model.SetGroup(level, null));
            foreach(var group in model.Map.catalog.groups)
                menu.AddItem(new GUIContent("Group/" + Safe(group.name)), level.handle.group == group, () => model.SetGroup(level, group));
            AddStatus(menu, new[] { level });
            menu.DropDown(at);
        }

        public void ShowLevels(Rect at)
        {
            var menu = new GenericMenu();
            var levels = model.Picked.ToArray();
            menu.AddDisabledItem(new GUIContent(levels.Length + " levels"));
            menu.AddItem(new GUIContent("Group/No group"), false, () => model.SetGroups(levels, null));
            foreach(var group in model.Map.catalog.groups)
                menu.AddItem(new GUIContent("Group/" + Safe(group.name)), Array.TrueForAll(levels, l => l.handle.group == group), () => model.SetGroups(levels, group));
            AddStatus(menu, levels);
            menu.AddSeparator("");
            Add(menu, "Refresh previews", () =>
            {
                foreach(var level in levels) LevelScanner.Scan(level);
                model.Map.MarkChanged();
                model.Rebuild();
            });
            menu.DropDown(at);
        }

        void AddStatus(GenericMenu menu, WorldMap.Level[] levels)
        {
            foreach(WorldMap.LevelStatus status in Enum.GetValues(typeof(WorldMap.LevelStatus)))
                menu.AddItem(new GUIContent("Status/" + status), Array.TrueForAll(levels, l => l.status == status), () => model.SetStatus(levels, status));
        }

        public void ShowExit(Rect at, WorldMap.Level level, string exit)
        {
            var menu = new GenericMenu();
            var point = level.Point(exit);
            Add(menu, "Play from this exit", () => LevelLauncher.PlayAt(level, exit), point != null && point.hasSpawn && !EditorApplication.isPlayingOrWillChangePlaymode);
            menu.AddSeparator("");
            Add(menu, "Go to exit", () => LevelScanner.Open(level, exit));
            var data = model.FindExit(level, exit);
            var link = data != null ? model.LinkOf(data) : null;
            if(data == null) Add(menu, "Add to Scene Handle", () => model.AddExit(level, exit));
            else Add(menu, "Disconnect", () => model.Disconnect(link), link != null);
            menu.DropDown(at);
        }

        public void ShowLink(Rect at, WorldLink link)
        {
            var menu = new GenericMenu();
            AddDirection(menu, link, LinkDirection.Both, "Both ways");
            AddDirection(menu, link, LinkDirection.Forward, "Only " + link.from.Name + " → " + link.to.Name);
            AddDirection(menu, link, LinkDirection.Backward, "Only " + link.to.Name + " → " + link.from.Name);
            menu.AddSeparator("");
            Add(menu, "Disconnect", () => model.Disconnect(link));
            menu.DropDown(at);
        }

        void AddDirection(GenericMenu menu, WorldLink link, LinkDirection direction, string text)
        {
            menu.AddItem(new GUIContent(text), link.direction == direction, () => model.SetDirection(link, direction));
        }

        void AddCreation(GenericMenu menu, Vector2 point)
        {
            var editing = !EditorApplication.isPlaying;
            Add(menu, "New level here...", () => CreateLevel(point), editing);
            var scenes = model.FreeScenes();
            if(scenes.Count == 0) menu.AddDisabledItem(new GUIContent("Add existing scene"));
            foreach(var path in scenes)
                Add(menu, "Add existing scene/" + Path.ChangeExtension(path, null).Substring("Assets/Scenes/".Length), () => model.AddLevel(path, point), editing);
            Add(menu, "New group here", () => model.CreateGroup(null, point));
        }

        void CreateLevel(Vector2 point)
        {
            var near = model.Nearest(point);
            var folder = near != null ? Path.GetDirectoryName(AssetDatabase.GetAssetPath(near.handle)) : "Assets/Scenes/Levels";
            var path = LevelFactory.AskPath(folder);
            if(path != null && LevelFactory.CreateScene(path)) model.AddLevel(path, point);
        }

        static void Add(GenericMenu menu, string text, Action action, bool enabled = true)
        {
            if(enabled) menu.AddItem(new GUIContent(text), false, () => EditorApplication.delayCall += () => action());
            else menu.AddDisabledItem(new GUIContent(text));
        }

        static string Safe(string text)
        {
            return text.Replace('/', '-');
        }
    }
}
