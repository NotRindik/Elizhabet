using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

public class RoomPainterWindow : EditorWindow
{
    private const string StylePath = "Assets/Scripts/Editor/RoomPainter/RoomPainter.uss";

    private static readonly (RoomTab tab, string title, string tooltip)[] Tabs =
    {
        (RoomTab.Props, "Предметы", "Мусор, коробки, бутылки, мебель"),
        (RoomTab.Plants, "Растения", "Грибы и жучки"),
        (RoomTab.Lights, "Свет", "Лампы, светящиеся грибы и лучи из окон"),
        (RoomTab.Effects, "Эффекты", "Пыль, пар, пепел, туман"),
        (RoomTab.Walls, "Стены", "Трещины, пятна, трубы и детали поверх тайлов"),
        (RoomTab.Cables, "Провода", "Провода, цепи и шланги"),
        (RoomTab.Edges, "Края", "Трава и рваный металл по краю тайлов"),
        (RoomTab.Layers, "Слои", "Все слои комнаты: скрыть, закрыть замком, открыть для рисования")
    };

    private readonly Dictionary<RoomTab, Button> _tabs = new();
    private VisualElement _options;
    private VisualElement _off;
    private RoomGallery _gallery;
    private RoomCard _card;
    private ToolbarSearchField _search;
    private Button _hand;
    private Button _brush;
    private Button _eraser;
    private Button _magnet;
    private Button _mix;
    private Button _flip;
    private Button _lighting;
    private Button _frame;
    private Slider _radius;
    private RoomTab _shown;
    private string _optionsKey;
    private bool _cardQueued;

    public bool Typing => rootVisualElement.focusController?.focusedElement is VisualElement focused && PixelUI.IsTextInput(focused);

    [MenuItem("Window/Room Painter")]
    public static void Open()
    {
        var window = GetWindow<RoomPainterWindow>("Room Painter");
        window.minSize = new Vector2(300f, 380f);
    }

    private void OnEnable()
    {
        RoomPaint.Changed += UpdateState;
        Selection.selectionChanged += QueueCard;
        Undo.undoRedoPerformed += OnUndo;
        EditorApplication.projectChanged += Reload;
        EditorApplication.hierarchyChanged += OnHierarchy;
        UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode += OnScene;
        EditorApplication.playModeStateChanged += OnPlay;
    }

    private void OnDisable()
    {
        RoomPaint.Changed -= UpdateState;
        Selection.selectionChanged -= QueueCard;
        Undo.undoRedoPerformed -= OnUndo;
        EditorApplication.projectChanged -= Reload;
        EditorApplication.hierarchyChanged -= OnHierarchy;
        UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode -= OnScene;
        EditorApplication.playModeStateChanged -= OnPlay;
    }

    private void OnScene(UnityEngine.SceneManagement.Scene from, UnityEngine.SceneManagement.Scene to) => Reload();

    private void OnPlay(PlayModeStateChange state) => Reload();

    private void OnHierarchy()
    {
        if (RoomPaint.Tab is RoomTab.Layers or RoomTab.Edges) Reload();
    }

    private void OnUndo()
    {
        QueueCard();
        SceneView.RepaintAll();
    }

    private void Reload()
    {
        rootVisualElement.schedule.Execute(() =>
        {
            _gallery?.Rebuild();
            UpdateState();
        });
    }

    private void CreateGUI()
    {
        var root = rootVisualElement;
        PixelUI.Setup(root);
        root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath));

        var tabs = new VisualElement();
        tabs.AddToClassList("rp-tabs");
        foreach (var (tab, title, tooltip) in Tabs)
        {
            var button = new Button(() => RoomPaint.Tab = tab) { text = title, tooltip = tooltip, focusable = false };
            button.AddToClassList("rp-tab");
            _tabs[tab] = button;
            tabs.Add(button);
        }
        root.Add(tabs);

        var bar = new VisualElement();
        bar.AddToClassList("pd-bar");
        bar.AddToClassList("pd-bar--wrap");
        bar.Add(PixelUI.Group(
            _hand = PixelUI.IconButton("move", "Рука: выбрать и двигать (V)", () => RoomPaint.Activate(RoomMode.Hand)),
            _brush = PixelUI.IconButton("brush", "Кисть: ставить выбранное (B)", () => RoomPaint.Activate(RoomMode.Brush)),
            _eraser = PixelUI.IconButton("eraser", "Ластик (E). С кистью в руке — зажать Ctrl", () => RoomPaint.Activate(RoomMode.Eraser))));
        bar.Add(PixelUI.Group(
            _mix = PixelUI.TextButton("Своя россыпь", "Режим: отметь картинки кликами, и кисть будет сыпать только их (R)", () => RoomPaint.SetMixing(!RoomPaint.Mixing))));
        bar.Add(PixelUI.Group(
            _flip = PixelUI.IconButton("mirror_x", "Отразить следующий предмет (X)", () =>
            {
                RoomPaint.FlipX = !RoomPaint.FlipX;
                RoomPaint.Notify();
            }),
            _magnet = PixelUI.TextButton("Магнит", "Предметы прилипают к полу, потолку или стене. Shift — временно наоборот", () => RoomPaint.Magnet = !RoomPaint.Magnet)));
        bar.Add(PixelUI.Spacer());
        bar.Add(PixelUI.Group(
            _lighting = PixelUI.TextButton("Свет", "Показывать сцену с игровым светом или ярко, без теней", ToggleLighting),
            _frame = PixelUI.TextButton("Экран", "Рамка: сколько видно в игре за раз", () => RoomPaint.ShowFrame = !RoomPaint.ShowFrame)));
        root.Add(bar);

        _off = new VisualElement();
        _off.AddToClassList("pd-banner");
        _off.Add(new Label("Сейчас в руках другой инструмент Unity"));
        _off.Add(PixelUI.TextButton("Вернуться к рисованию", "", () => RoomPaint.Activate(RoomPaint.Mode)));
        root.Add(_off);

        _options = new VisualElement();
        _options.AddToClassList("rp-options");
        root.Add(_options);

        _search = new ToolbarSearchField { tooltip = "Искать по названию" };
        _search.AddToClassList("rp-search");
        _search.RegisterValueChangedCallback(e => _gallery.Search = e.newValue);
        root.Add(_search);

        var scroll = new ScrollView(ScrollViewMode.Vertical);
        scroll.AddToClassList("pd-scroll");
        _gallery = new RoomGallery();
        scroll.Add(_gallery);
        root.Add(scroll);

        _card = new RoomCard();
        root.Add(_card);

        _shown = RoomPaint.Tab;
        _gallery.Rebuild();
        UpdateState();
        root.schedule.Execute(UpdateButtons).Every(300);
    }

    private void UpdateState()
    {
        if (_gallery == null) return;
        if (_shown != RoomPaint.Tab)
        {
            _shown = RoomPaint.Tab;
            _search.SetValueWithoutNotify("");
            _gallery.Search = "";
        }
        else _gallery.UpdateState();
        BuildOptions();
        UpdateButtons();
        QueueCard();
    }

    private void UpdateButtons()
    {
        bool active = RoomPaint.Active;
        foreach (var (tab, button) in _tabs) PixelUI.SetOn(button, RoomPaint.Tab == tab);
        PixelUI.SetOn(_hand, active && RoomPaint.Mode == RoomMode.Hand);
        PixelUI.SetOn(_brush, active && RoomPaint.Mode == RoomMode.Brush);
        PixelUI.SetOn(_eraser, active && RoomPaint.Mode == RoomMode.Eraser);
        _brush.SetEnabled(RoomPaint.HasBrush);
        PixelUI.SetOn(_mix, RoomPaint.Mixing && RoomPaint.CanMix);
        _mix.SetEnabled(RoomPaint.CanMix);
        PixelUI.SetOn(_flip, RoomPaint.FlipX);
        PixelUI.SetOn(_magnet, RoomPaint.Magnet);
        PixelUI.SetOn(_frame, RoomPaint.ShowFrame);
        var view = SceneView.lastActiveSceneView;
        PixelUI.SetOn(_lighting, view && view.sceneLighting);
        _off.style.display = active || Application.isPlaying || RoomPaint.Tab == RoomTab.Layers ? DisplayStyle.None : DisplayStyle.Flex;
        _search.style.display = RoomPaint.Tab is RoomTab.Layers or RoomTab.Edges ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private void BuildOptions()
    {
        bool sized = RoomPaint.Mode == RoomMode.Eraser && RoomPaint.Tab != RoomTab.Cables
                     || RoomPaint.Mode == RoomMode.Brush && (RoomPaint.Scatter || RoomPaint.Tab == RoomTab.Edges);
        bool dense = RoomPaint.Mode == RoomMode.Brush && RoomPaint.Scatter;
        int mixed = RoomPaint.Mixing && RoomPaint.CanMix ? RoomPaint.Mix.Count : -1;
        var marked = RoomPaint.Mix;
        string key = string.Join(",", marked.Select(pick => pick.Name)) + "|" + RoomPaint.Tab + "|" + sized + "|" + dense + "|" + mixed;
        if (_optionsKey == key)
        {
            _radius?.SetValueWithoutNotify(RoomPaint.Radius);
            return;
        }
        _optionsKey = key;
        _options.Clear();
        _radius = null;
        if (mixed == 0) _options.Add(PixelUI.Label("Отметь картинки, из которых сыпать. Shift — сразу несколько подряд", "pd-hint"));
        if (mixed > 0)
        {
            _options.Add(PixelUI.Row(PixelUI.Label("Отмечено: " + mixed, "rp-set__name"), PixelUI.TextButton("Сбросить", "Снять отметки на этой вкладке", RoomPaint.ClearMix)));
            _options.Add(BuildMarked(marked));
        }
        if (sized)
        {
            _radius = new Slider("Размер", 0.25f, RoomPaint.MaxRadius) { value = RoomPaint.Radius, showInputField = true, tooltip = "Клавиши [ и ]" };
            _radius.RegisterValueChangedCallback(e => RoomPaint.Radius = e.newValue);
            _options.Add(_radius);
        }
        if (dense)
        {
            var density = new SliderInt("Густота", 1, 10) { value = RoomPaint.Density, showInputField = true };
            density.RegisterValueChangedCallback(e => RoomPaint.Density = e.newValue);
            _options.Add(density);
        }
        if (RoomPaint.Tab == RoomTab.Edges)
        {
            var power = new Slider("Сила", 0f, 1f) { value = RoomPaint.EdgePower, showInputField = true };
            power.RegisterValueChangedCallback(e => RoomPaint.EdgePower = e.newValue);
            _options.Add(power);
        }
        if (RoomPaint.Tab == RoomTab.Cables)
        {
            var slack = new Slider("Провисание", 1f, 3f) { value = RoomPaint.Slack, showInputField = true };
            slack.RegisterValueChangedCallback(e => RoomPaint.Slack = e.newValue);
            _options.Add(slack);
            var free = new Toggle("Конец висит") { value = RoomPaint.FreeEnd, tooltip = "Второй конец не закреплён, провод свисает вниз" };
            free.RegisterValueChangedCallback(e => RoomPaint.FreeEnd = e.newValue);
            _options.Add(free);
        }
        _options.style.display = _options.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private static VisualElement BuildMarked(List<RoomPick> marked)
    {
        var grid = new VisualElement();
        grid.AddToClassList("rp-grid");
        foreach (var pick in marked)
        {
            string tooltip = pick.Name + "\nКлик — убрать из россыпи";
            var thumb = pick.entry != null ? RoomArt.Thumb(pick.entry, tooltip, 26f) : RoomArt.Thumb(pick.sprite, pick.Name, tooltip);
            thumb.AddToClassList("rp-thumb--small");
            thumb.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 0) RoomPaint.Toggle(pick);
            });
            grid.Add(thumb);
        }
        return grid;
    }

    private void QueueCard()
    {
        if (_cardQueued || _card == null) return;
        _cardQueued = true;
        rootVisualElement.schedule.Execute(() =>
        {
            _cardQueued = false;
            _card.Rebuild();
        });
    }

    private static void ToggleLighting()
    {
        foreach (SceneView view in SceneView.sceneViews)
        {
            view.sceneLighting = !view.sceneLighting;
            view.Repaint();
        }
    }
}
