using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorldMapEditor
{
    public class WorldInspector : VisualElement
    {
        static readonly HashSet<string> hidden = new() { "m_Script", "sceneAsset", "exits", "group", "title", "music", "ambience", "reverb", "look", "serializationData" };

        readonly WorldModel model;
        readonly Label title = new();
        readonly ScrollView content = new(ScrollViewMode.Vertical);

        public WorldInspector(WorldModel model)
        {
            this.model = model;
            AddToClassList("wc-inspector");
            title.AddToClassList("wc-inspector__title");
            content.style.flexGrow = 1;
            Add(title);
            Add(content);
        }

        public void Rebuild()
        {
            content.Clear();
            if(model.Map == null) return;
            if(model.Link != null) BuildLink(model.Link);
            else if(model.Picked.Count > 1) BuildLevels(model.Picked.ToArray());
            else if(model.Level != null) BuildLevel(model.Level);
            else if(model.Group != null) BuildGroup(model.Group);
            else BuildWorld();
        }

        void BuildWorld()
        {
            title.text = "World";
            content.Add(Line("Levels", model.Map.levels.Count.ToString()));
            content.Add(Line("Links", model.Links.Count.ToString()));
            if(model.Map.catalog.groups.Count > 0) Header("Groups");
            foreach(var group in model.Map.catalog.groups)
            {
                var item = Item(group.name, GroupInfo(group), () => model.SelectGroup(group));
                item.style.borderLeftWidth = 3;
                item.style.borderLeftColor = group.color;
                content.Add(item);
            }
            Header("Problems");
            if(model.Problems.Count == 0) Hint("Everything is connected.");
            foreach(var problem in model.Problems) AddProblem(problem, true);
            Header("Controls");
            Hint("Right click: create levels, groups and exits, and actions for what is under the cursor\nRight click on a level → Play from here: start the game at that point\nShift or Ctrl + click, Shift + drag, Ctrl+A: select several levels\nDrag from an exit to an exit: connect\nDrop a level into a group frame: add it to the group\nDrag any side or corner of a group: resize it\nCtrl+F: search\nClick an arrow: link settings\nDouble click a level or an exit: open the scene there\nDrag empty space: move the view, wheel: zoom, F: fit");
        }

        void BuildLevel(WorldMap.Level level)
        {
            title.text = level.Name;
            var play = Button("▶ Play level", () => EditorApplication.delayCall += () => LevelLauncher.Play(level));
            play.tooltip = "Start the game in this level. Right click on the map: start from that very point";
            play.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
            content.Add(play);
            content.Add(Row(
                Button("Open scene", () => EditorApplication.delayCall += () => LevelScanner.Open(level, null)),
                Button("Refresh preview", () => EditorApplication.delayCall += () => model.Refresh(level)),
                Button("Asset", () => EditorGUIUtility.PingObject(level.handle))));
            if(level.IsScanned) content.Add(Line("Size", Mathf.RoundToInt(level.bounds.width) + " x " + Mathf.RoundToInt(level.bounds.height) + " units"));

            BuildStatus(new[] { level });
            var note = new TextField { value = level.note, multiline = true, isDelayed = true, tooltip = "Note for yourself. The game does not see it" };
            note.AddToClassList("wc-note-field");
            note.RegisterValueChangedCallback(e => model.EditSetting(model.Map, () => level.note = e.newValue));
            content.Add(note);

            Header("Group");
            var picker = Button(level.handle.group != null ? level.handle.group.name : "No group", () => ShowGroups(level));
            content.Add(picker);
            var own = level.handle.title;
            AddTitle(level.handle, own, value => level.handle.title = value);
            if(string.IsNullOrEmpty(own)) Hint(string.IsNullOrEmpty(level.handle.Title) ? "No title: nothing appears on entry" : "From the group: " + level.handle.Title);
            BuildLevelTheme(level, h => h.music, level.handle.group != null ? level.handle.group.music : null, ThemeFactory.Music);
            BuildLevelTheme(level, h => h.ambience, level.handle.group != null ? level.handle.group.ambience : null, ThemeFactory.Ambience);
            var group = level.handle.group;
            BuildModes("Reverb", new[] { level }, h => h.reverb);
            if(level.handle.reverb.mode == LocationThemeMode.Own) content.Add(new ReverbEditor(model, level.handle, level.handle.reverb));
            if(level.handle.reverb.mode == LocationThemeMode.Inherit) Inherited(level.handle, group != null && group.reverb.preset != AudioReverbPreset.Off ? group.reverb.preset.ToString() : null);
            BuildModes("Look", new[] { level }, h => h.look);
            if(level.handle.look.mode == LocationThemeMode.Own) content.Add(new LookEditor(model, level.handle, level.handle.look, level.Name));
            if(level.handle.look.mode == LocationThemeMode.Inherit) Inherited(level.handle, group != null && group.look.profile != null ? group.look.profile.name : null);

            Header("Exits");
            foreach(var exit in level.handle.exits)
            {
                if(exit == null) continue;
                var link = model.LinkOf(exit);
                var other = link == null ? "not connected" : link.exit == exit ? link.to.Name + " / " + link.entry.exit : link.from.Name + " / " + link.exit.exit;
                var row = new VisualElement();
                row.AddToClassList("wc-item");
                row.EnableInClassList("wc-item--on", model.Exit == exit.exit);
                row.Add(Text(exit.exit, "wc-item__name"));
                row.Add(Text(other, "wc-dim"));
                row.RegisterCallback<PointerDownEvent>(_ =>
                {
                    if(link != null) model.Select(null, null, link);
                    else model.Select(level, exit.exit, null);
                });
                content.Add(row);
            }

            var problems = model.Problems.FindAll(p => p.level == level);
            if(problems.Count > 0) Header("Problems");
            foreach(var problem in problems) AddProblem(problem, false);
            BuildSettings(level.handle);
        }

        void AddTitle(UnityEngine.Object owner, string value, Action<string> set)
        {
            var field = new TextField("Title") { value = value, isDelayed = true, tooltip = "Name the player sees on entry and in the save slot" };
            field.AddToClassList("wc-setting");
            field.RegisterValueChangedCallback(e =>
            {
                model.EditSetting(owner, () => set(e.newValue.Trim()));
                model.Rebuild();
            });
            content.Add(field);
        }

        void BuildLevelTheme(WorldMap.Level level, Func<SceneHandle, LocationTheme> get, LocationTheme inherited, ThemeFactory factory)
        {
            var theme = get(level.handle);
            BuildModes(factory.Name, new[] { level }, get);
            if(theme.mode == LocationThemeMode.Own) content.Add(new ThemeEditor(model, level.handle, theme, factory));
            if(theme.mode != LocationThemeMode.Inherit) return;
            Inherited(level.handle, inherited?.sound != null ? inherited.sound.name : null);
            if(inherited?.sound != null) content.Add(Row(new ListenButton(inherited)));
        }

        void Inherited(SceneHandle handle, string value)
        {
            if(handle.group == null) Hint("No group, so nothing");
            else if(value == null) Hint(handle.group.name + " has nothing set");
            else Hint(handle.group.name + " → " + value);
        }

        void BuildModes(string name, IReadOnlyList<WorldMap.Level> levels, Func<SceneHandle, LocationSetting> get)
        {
            Header(name);
            content.Add(Row(
                Mode(levels, get, LocationThemeMode.Inherit, "Inherit", "Take it from the group"),
                Mode(levels, get, LocationThemeMode.Own, "Own", "Separate from the group"),
                Mode(levels, get, LocationThemeMode.None, "None", "Nothing, even if the group has it")));
        }

        Button Mode(IReadOnlyList<WorldMap.Level> levels, Func<SceneHandle, LocationSetting> get, LocationThemeMode mode, string text, string tip)
        {
            var button = Button(text, () =>
            {
                model.EditLevels(levels, h => get(h).mode = mode);
                model.Rebuild();
            });
            button.tooltip = tip;
            button.style.flexGrow = 1;
            button.EnableInClassList("wc-on", levels.All(l => get(l.handle).mode == mode));
            return button;
        }

        void BuildStatus(WorldMap.Level[] levels)
        {
            Header("Status");
            var row = Row();
            foreach(WorldMap.LevelStatus status in Enum.GetValues(typeof(WorldMap.LevelStatus)))
            {
                var button = Button(status.ToString(), () => model.SetStatus(levels, status));
                button.style.flexGrow = 1;
                button.EnableInClassList("wc-on", levels.All(l => l.status == status));
                row.Add(button);
            }
            content.Add(row);
        }

        void BuildLevels(WorldMap.Level[] levels)
        {
            title.text = levels.Length + " levels";
            Header("Group");
            var group = levels[0].handle.group;
            var same = levels.All(l => l.handle.group == group);
            content.Add(Button(!same ? "Different groups" : group != null ? group.name : "No group", () => ShowGroups(levels)));
            BuildStatus(levels);
            BuildSharedTheme(levels, h => h.music, ThemeFactory.Music);
            BuildSharedTheme(levels, h => h.ambience, ThemeFactory.Ambience);
            BuildModes("Reverb", levels, h => h.reverb);
            BuildModes("Look", levels, h => h.look);
            Header("Levels");
            foreach(var level in levels) content.Add(Item(level.Name, level.handle.group != null ? level.handle.group.name : "No group", () => model.Select(level, null, null)));
        }

        void BuildSharedTheme(WorldMap.Level[] levels, Func<SceneHandle, LocationTheme> get, ThemeFactory factory)
        {
            BuildModes(factory.Name, levels, get);
            if(!levels.All(l => get(l.handle).mode == LocationThemeMode.Own)) return;
            var sound = get(levels[0].handle).sound;
            var field = new ObjectField { objectType = typeof(EventSound), allowSceneObjects = false, value = sound };
            field.showMixedValue = !levels.All(l => get(l.handle).sound == sound);
            field.tooltip = "One theme for all selected levels";
            field.AddToClassList("wc-theme-field");
            field.RegisterValueChangedCallback(e =>
            {
                model.EditLevels(levels, h => get(h).sound = e.newValue as EventSound);
                model.Rebuild();
            });
            content.Add(field);
        }

        void ShowGroups(params WorldMap.Level[] levels)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("No group"), levels.All(l => l.handle.group == null), () => model.SetGroups(levels, null));
            foreach(var group in model.Map.catalog.groups)
                menu.AddItem(new GUIContent(group.name), levels.All(l => l.handle.group == group), () => model.SetGroups(levels, group));
            menu.ShowAsContext();
        }

        void BuildGroup(LocationGroup group)
        {
            title.text = "Group";
            var label = new TextField("Name") { value = group.name, isDelayed = true };
            label.AddToClassList("wc-setting");
            label.RegisterValueChangedCallback(e =>
            {
                if(string.IsNullOrWhiteSpace(e.newValue)) return;
                model.EditSetting(group, () => group.name = e.newValue.Trim());
            });
            content.Add(label);
            var color = new ColorField("Color") { value = group.color, showAlpha = false };
            color.AddToClassList("wc-setting");
            color.RegisterValueChangedCallback(e => model.EditSetting(group, () => group.color = e.newValue));
            content.Add(color);

            AddTitle(group, group.title, value => group.title = value);

            Header("Music");
            content.Add(new ThemeEditor(model, group, group.music, ThemeFactory.Music));
            Header("Ambience");
            content.Add(new ThemeEditor(model, group, group.ambience, ThemeFactory.Ambience));
            Header("Reverb");
            content.Add(new ReverbEditor(model, group, group.reverb));
            Header("Look");
            content.Add(new LookEditor(model, group, group.look, group.name));

            Header("Levels");
            var members = model.Members(group);
            if(members.Count == 0) Hint("Empty. Drop levels into the frame on the map.");
            foreach(var level in members) content.Add(Item(level.Name, MusicInfo(level.handle), () => model.Select(level, null, null)));
            content.Add(Row(Button("Delete group", () => EditorApplication.delayCall += () => model.DeleteGroup(group))));
        }

        string GroupInfo(LocationGroup group)
        {
            return model.Members(group).Count + " levels" + (group.music.sound != null ? " · " + group.music.sound.name : " · no theme");
        }

        static string MusicInfo(SceneHandle handle)
        {
            if(handle.music.mode == LocationThemeMode.None) return "no music";
            if(handle.music.mode == LocationThemeMode.Inherit) return "inherits";
            return handle.music.sound != null ? "own: " + handle.music.sound.name : "own: empty";
        }

        static VisualElement Item(string name, string info, Action click)
        {
            var row = new VisualElement();
            row.AddToClassList("wc-item");
            row.Add(Text(name, "wc-item__name"));
            row.Add(Text(info, "wc-dim"));
            row.RegisterCallback<PointerDownEvent>(_ => click());
            return row;
        }

        void BuildSettings(SceneHandle handle)
        {
            var serialized = new SerializedObject(handle);
            var property = serialized.GetIterator();
            var first = true;
            for(var enter = true; property.NextVisible(enter); enter = false)
            {
                if(hidden.Contains(property.name)) continue;
                if(first) Header("Settings");
                first = false;
                content.Add(new PropertyField(property.Copy()));
            }
            if(!first) content.Bind(serialized);
        }

        void BuildLink(WorldLink link)
        {
            title.text = "Link";
            AddEnd(link.from, link.exit);
            content.Add(Row(
                Direction(link, LinkDirection.Both, "↓↑", "Both ways"),
                Direction(link, LinkDirection.Forward, "↓", "One way: from " + link.from.Name + " to " + link.to.Name),
                Direction(link, LinkDirection.Backward, "↑", "One way: from " + link.to.Name + " to " + link.from.Name)));
            AddEnd(link.to, link.entry);
            var last = link.direction == LinkDirection.Forward ? link.to : link.from;
            if(link.direction != LinkDirection.Both) Hint("One way: the passage in " + last.Name + " only receives the player and does not lead back.");
            content.Add(Row(Button("Disconnect", () => model.Disconnect(link))));
            foreach(var problem in model.Problems)
                if((problem.level == link.from && problem.exit == link.exit.exit) || (problem.level == link.to && problem.exit == link.entry.exit)) AddProblem(problem, true);
        }

        void AddEnd(WorldMap.Level level, SceneExitData exit)
        {
            var row = new VisualElement();
            row.AddToClassList("wc-item");
            row.Add(Text(level.Name, "wc-item__name"));
            row.Add(Text(exit.exit, "wc-dim"));
            row.RegisterCallback<PointerDownEvent>(_ => model.Select(level, exit.exit, null));
            content.Add(row);
        }

        Button Direction(WorldLink link, LinkDirection direction, string text, string tip)
        {
            var button = Button(text, () => model.SetDirection(link, direction));
            button.tooltip = tip;
            button.AddToClassList("wc-direction");
            button.EnableInClassList("wc-on", link.direction == direction);
            return button;
        }

        void AddProblem(WorldProblem problem, bool withLevel)
        {
            var row = new VisualElement();
            row.AddToClassList("wc-item");
            row.AddToClassList("wc-item--problem");
            var place = withLevel ? problem.level.Name + (problem.exit != null ? " / " + problem.exit : "") : problem.exit ?? problem.level.Name;
            row.Add(Text(place, "wc-item__name"));
            row.Add(Text(problem.text, "wc-dim"));
            row.RegisterCallback<PointerDownEvent>(_ => model.Select(problem.level, problem.exit, null));
            content.Add(row);
        }

        void Header(string text)
        {
            content.Add(Text(text, "wc-header"));
        }

        void Hint(string text)
        {
            content.Add(Text(text, "wc-dim"));
        }

        static VisualElement Line(string name, string value)
        {
            var row = Row(Text(name, "wc-dim"), Text(value, "wc-value"));
            row.AddToClassList("wc-line");
            return row;
        }

        static Label Text(string text, string className)
        {
            var label = new Label(text);
            label.AddToClassList(className);
            return label;
        }

        static VisualElement Row(params VisualElement[] children)
        {
            var row = new VisualElement();
            row.AddToClassList("wc-row");
            foreach(var child in children) row.Add(child);
            return row;
        }

        public static Button Button(string text, Action click)
        {
            var button = new Button(click) { text = text };
            button.AddToClassList("wc-button");
            return button;
        }
    }
}
