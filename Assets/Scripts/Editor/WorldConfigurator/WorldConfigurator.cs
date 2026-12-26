using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorldMapEditor
{
    public class WorldConfigurator : EditorWindow
    {
        const string StylePath = "Assets/Scripts/Editor/WorldConfigurator/WorldConfigurator.uss";

        WorldModel model;
        WorldCanvas canvas;
        WorldInspector inspector;
        Label status;
        ToolbarSearchField search;
        Button paint;
        WorldMap.Level found;
        VisualElement welcome;

        [MenuItem("Window/World Configurator")]
        public static void Open()
        {
            var window = GetWindow<WorldConfigurator>("World Configurator");
            window.minSize = new Vector2(640, 360);
        }

        void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndo;
            EditorApplication.projectChanged += Reload;
            WorldMap.Updated += Reload;
            EditorApplication.focusChanged += OnFocusChanged;
            rootVisualElement.RegisterCallback<AttachToPanelEvent>(OnShown);
        }

        void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndo;
            EditorApplication.projectChanged -= Reload;
            WorldMap.Updated -= Reload;
            EditorApplication.focusChanged -= OnFocusChanged;
            rootVisualElement.UnregisterCallback<AttachToPanelEvent>(OnShown);
        }

        static void OnShown(AttachToPanelEvent e) => EditorApplication.delayCall += LevelScanner.ScanSaved;

        void OnDestroy()
        {
            model?.SaveChanges();
        }

        void OnFocusChanged(bool focused)
        {
            if(!focused) model?.SaveChanges();
        }

        void CreateGUI()
        {
            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if(style != null) rootVisualElement.styleSheets.Add(style);
            rootVisualElement.AddToClassList("wc-root");

            model = new WorldModel();
            canvas = new WorldCanvas(model);
            inspector = new WorldInspector(model);
            status = new Label();
            status.AddToClassList("wc-dim");

            var toolbar = new VisualElement();
            toolbar.AddToClassList("wc-toolbar");
            var refresh = WorldInspector.Button("Refresh previews", ScanAll);
            refresh.tooltip = "Render all levels again. A level also refreshes by itself when you save its scene";
            var arrange = WorldInspector.Button("Arrange", () =>
            {
                model.Arrange();
                model.Select(null, null, null);
                canvas.Fit();
            });
            arrange.tooltip = "Lay the levels out again by their exits. Ctrl+Z returns your layout";
            var fit = WorldInspector.Button("Fit", canvas.Fit);
            fit.tooltip = "Show the selected level or the whole world (F)";
            var group = WorldInspector.Button("New group", () => model.CreateGroup(model.Level, canvas.Center));
            group.tooltip = "Create a group. The selected level goes into it";
            paint = WorldInspector.Button("Paint: " + canvas.Paint, ShowPaint);
            paint.tooltip = "Color the levels by group, music, ambience or problems";
            search = new ToolbarSearchField();
            search.AddToClassList("wc-search");
            search.tooltip = "Levels, exits, groups and themes (Ctrl+F). Enter: next result, Esc: clear";
            search.RegisterValueChangedCallback(e =>
            {
                found = null;
                canvas.Search = e.newValue;
            });
            search.RegisterCallback<KeyDownEvent>(OnSearchKey, TrickleDown.TrickleDown);
            rootVisualElement.RegisterCallback<KeyDownEvent>(e =>
            {
                if(!e.actionKey || e.keyCode != KeyCode.F) return;
                search.Focus();
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            toolbar.Add(refresh);
            toolbar.Add(arrange);
            toolbar.Add(fit);
            toolbar.Add(group);
            toolbar.Add(paint);
            toolbar.Add(spacer);
            toolbar.Add(status);
            toolbar.Add(search);
            rootVisualElement.Add(toolbar);

            var split = new TwoPaneSplitView(1, 290, TwoPaneSplitViewOrientation.Horizontal) { viewDataKey = "wc-split" };
            split.Add(canvas);
            split.Add(inspector);
            rootVisualElement.Add(split);

            welcome = new VisualElement();
            welcome.AddToClassList("wc-welcome");
            welcome.Add(new Label("Levels have no previews yet"));
            welcome.Add(WorldInspector.Button("Render all levels", ScanAll));
            canvas.Add(welcome);

            model.Changed += OnChanged;
            model.Selected += OnSelected;
            model.SettingChanged += canvas.Rebuild;
            model.Reload();
        }

        void OnSearchKey(KeyDownEvent e)
        {
            if(e.keyCode == KeyCode.Escape)
            {
                search.value = "";
                canvas.Focus();
            }
            else if(e.keyCode is KeyCode.Return or KeyCode.KeypadEnter) ShowNext();
            else return;
            e.StopImmediatePropagation();
        }

        void ShowPaint()
        {
            var menu = new GenericMenu();
            foreach(PaintMode mode in System.Enum.GetValues(typeof(PaintMode)))
            {
                menu.AddItem(new GUIContent(mode.ToString()), canvas.Paint == mode, () =>
                {
                    canvas.Paint = mode;
                    paint.text = "Paint: " + mode;
                });
            }
            menu.ShowAsContext();
        }

        void ShowNext()
        {
            if(string.IsNullOrWhiteSpace(search.value)) return;
            var matches = model.Map.levels.FindAll(l => model.Matches(l, search.value));
            if(matches.Count == 0) return;
            found = matches[(matches.IndexOf(found) + 1) % matches.Count];
            model.Select(found, null, null);
            canvas.Fit();
        }

        void ScanAll()
        {
            EditorApplication.delayCall += () =>
            {
                LevelScanner.ScanAll(model.Map);
                canvas.Fit();
            };
        }

        void OnUndo()
        {
            if(model?.Map == null) return;
            model.Rebuild();
        }

        void Reload()
        {
            model?.Reload();
        }

        void OnChanged()
        {
            canvas.Rebuild();
            inspector.Rebuild();
            welcome.style.display = model.Map.levels.Exists(l => l.IsScanned) ? DisplayStyle.None : DisplayStyle.Flex;
            status.text = model.Map.levels.Count + " levels · " + model.Links.Count + " links" + (model.Problems.Count > 0 ? " · " + model.Problems.Count + " problems" : "");
        }

        void OnSelected()
        {
            canvas.UpdateView();
            inspector.Rebuild();
        }
    }
}
