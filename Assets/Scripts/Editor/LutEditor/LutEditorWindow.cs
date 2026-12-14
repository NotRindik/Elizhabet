using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace LutEditor
{
    public sealed class LutEditorWindow : EditorWindow
    {
        private LutSession _session;
        private Label _status;
        private FrameCanvas _frame;
        private TextureCanvas _texture;
        private SidePanel _side;
        private VisualElement _help;

        private static readonly (string section, (string key, string what)[] rows)[] HelpRows =
        {
            ("Вид", new[]
            {
                ("Колесо", "зум к курсору"),
                ("СКМ / Alt+ЛКМ", "двигать холст"),
                ("F", "вписать оба холста"),
                ("← / →", "кадры (если ничего не висит)"),
                ("Справа «Карта» / «Текстура»", "что рисуешь: weights или слой одежды")
            }),
            ("Рисование", new[]
            {
                ("B", "карандаш"),
                ("E", "ластик"),
                ("G", "заливка"),
                ("ПКМ", "пипетка (только цвета карты для weights)"),
                ("S", "штамп из карты: рамка справа → клик в кадр → стрелки → Enter")
            }),
            ("Выделение", new[]
            {
                ("M / L", "прямоугольник / лассо"),
                ("Shift / Ctrl при выделении", "добавить / вычесть"),
                ("Ctrl+A / Ctrl+D", "выделить всё / снять"),
                ("Ctrl+C / Ctrl+X / Delete", "копировать / вырезать / стереть"),
                ("Ctrl+V", "вставить в этот кадр, на то же место"),
                ("Ctrl+Shift+V", "вставить в диапазон кадров"),
                ("Тащить выделенное", "подвинуть"),
                ("Стрелки", "двигать висящий кусок"),
                ("Enter / Esc", "применить / отменить")
            }),
            ("Трансформ", new[]
            {
                ("Ctrl+T", "рамка: внутри — двигать, ручки — масштаб, у углов — поворот, кружок — центр"),
                ("Shift", "пропорции / шаг 15°"),
                ("R / Shift+R", "повернуть на 90°"),
                ("H / V", "отразить по горизонтали / вертикали")
            }),
            ("Кадры и проверка", new[]
            {
                ("N / Shift+N", "следующая / предыдущая проблема (крестик)"),
                ("Alt+D", "дублировать кадр"),
                ("Alt+← / Alt+→", "поменять кадр с соседним"),
                ("Ctrl+Z / Ctrl+Y", "отмена / повтор, общие на всё окно"),
                ("Ctrl+S", "сохранить, копия прежнего в LutBackup~"),
                ("F1 или ?", "эта шпаргалка")
            }),
            ("Правка карты", new[]
            {
                ("«Править карту»", "в группе «Правка карты»: выделение M/L рисуется по карте справа"),
                ("Shift / Ctrl", "добавить / вычесть область"),
                ("«Заполнить»", "уникальные цвета вокруг опорного; занятые — только с подтверждением"),
                ("Esc", "снять выделение на карте")
            })
        };

        private VisualElement BuildHelp()
        {
            var overlay = new VisualElement();
            overlay.AddToClassList("lut-help");
            overlay.style.display = DisplayStyle.None;
            overlay.RegisterCallback<PointerDownEvent>(_ => ToggleHelp());
            var panel = new ScrollView();
            panel.AddToClassList("lut-help__panel");
            foreach (var (section, rows) in HelpRows)
            {
                var title = new Label(section);
                title.AddToClassList("lut-help__section");
                panel.Add(title);
                foreach (var (key, what) in rows)
                {
                    var row = new VisualElement();
                    row.AddToClassList("lut-help__row");
                    var k = new Label(key);
                    k.AddToClassList("lut-help__key");
                    row.Add(k);
                    var w = new Label(what);
                    w.AddToClassList("lut-wrap");
                    row.Add(w);
                    panel.Add(row);
                }
            }
            overlay.Add(panel);
            return overlay;
        }

        private void ToggleHelp()
        {
            if (_help == null)
                return;
            _help.style.display = _help.resolvedStyle.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private bool HelpOpen => _help != null && _help.resolvedStyle.display != DisplayStyle.None;

        [MenuItem("Window/LUT Editor")]
        public static void Open() => GetWindow<LutEditorWindow>("LUT Editor");

        private void OnEnable()
        {
            _session = new LutSession();
            _session.Changed += OnChanged;
            saveChangesMessage = "В LUT Editor есть несохранённые weights-кадры. Сохранить?";
        }

        public override void SaveChanges()
        {
            _session?.Save(out _);
            base.SaveChanges();
        }

        private void OnDisable()
        {
            if (_session == null)
                return;
            _session.Changed -= OnChanged;
            _session.Dispose();
            _session = null;
        }

        private void CreateGUI()
        {
            var root = rootVisualElement;
            root.AddToClassList("lut-root");
            var sheet = LoadStyleSheet();
            if (sheet != null)
                root.styleSheets.Add(sheet);

            root.focusable = true;
            root.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            root.RegisterCallback<DragUpdatedEvent>(OnDragUpdated);
            root.RegisterCallback<DragPerformEvent>(OnDragPerform);

            var split = new TwoPaneSplitView(0, 270f, TwoPaneSplitViewOrientation.Horizontal);
            split.AddToClassList("lut-grow");
            var side = new ScrollView(ScrollViewMode.Vertical);
            _side = new SidePanel(_session, text => ShowNotification(new GUIContent(text), 2.5));
            side.Add(_side);
            split.Add(side);

            var center = new VisualElement();
            center.AddToClassList("lut-center");
            var canvases = new TwoPaneSplitView(0, 420f, TwoPaneSplitViewOrientation.Horizontal);
            canvases.AddToClassList("lut-grow");
            _frame = new FrameCanvas(_session);
            _texture = new TextureCanvas(_session);
            canvases.Add(_frame);
            canvases.Add(_texture);
            center.Add(canvases);

            _status = new Label();
            _status.AddToClassList("lut-status");
            center.Add(_status);
            center.Add(new FrameStrip(_session));
            split.Add(center);
            root.Add(split);
            _help = BuildHelp();
            root.Add(_help);
            _side.Tools.HelpRequested += ToggleHelp;

            UpdateStatus();
        }

        private static StyleSheet LoadStyleSheet()
        {
            foreach (var guid in AssetDatabase.FindAssets("LutEditor t:StyleSheet"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith("/LutEditor.uss"))
                    return AssetDatabase.LoadAssetAtPath<StyleSheet>(path);
            }
            return null;
        }

        private void OnChanged(LutChange change)
        {
            if ((change & (LutChange.Hover | LutChange.Selection | LutChange.Frames | LutChange.Pixels)) != 0)
                UpdateStatus();
            if ((change & (LutChange.Pixels | LutChange.Frames | LutChange.Layers)) != 0)
                hasUnsavedChanges = _session.AnyDirty;
        }

        private void UpdateStatus()
        {
            if (_status == null)
                return;
            if (_session.Frames.Count == 0)
            {
                _status.text = "Перетащи в окно клип, папку с кадрами или спрайты. Колесо — зум, средняя кнопка или Alt+ЛКМ — двигать, F — вписать, ←/→ — кадры. F1 — все клавиши. B карандаш, E ластик, G заливка, S штамп, M выделение, L лассо, Ctrl+T трансформ, R/Shift+R поворот, H/V отражение (Shift добавить, Ctrl вычесть), Ctrl+C/X/V, Ctrl+Shift+V в несколько кадров, ПКМ пипетка, Ctrl+Z/Y, Ctrl+S. Справа «Карта» — рисуешь weights, «Текстура» — одежду";
                return;
            }
            var px = _session.HoverFramePixel;
            var texel = _session.HoverTexel;
            string text = "";
            if (px.HasValue)
                text += $"Пиксель кадра {px.Value.x}, {px.Value.y}";
            if (texel.HasValue)
            {
                text += (text.Length > 0 ? "  →  " : "") + $"тексель {texel.Value.x}, {texel.Value.y}";
                if (_session.PartName(texel.Value) is { } part)
                    text += $" ({part})";
                var c = _session.TextureView == TextureViewMode.Map ? _session.Map : _session.Composite;
                if (c != null && c.Contains(texel.Value.x, texel.Value.y))
                {
                    var col = c.Get(texel.Value.x, texel.Value.y);
                    text += col.a == 0 ? "  (пусто в текстуре)" : $"  цвет {col.r} {col.g} {col.b} {col.a}";
                }
                else if (c != null)
                    text += "  (вне текстуры)";
                int frames = 0, pixels = 0;
                var usage = new System.Collections.Generic.List<Vector2Int>();
                foreach (var f in _session.Frames)
                {
                    _session.CollectUsage(f, texel.Value, usage);
                    if (usage.Count == 0)
                        continue;
                    frames++;
                    pixels += usage.Count;
                }
                text += $"  |  используется в {frames} кадр(ах), {pixels} пикс.";
            }
            _status.text = text.Length > 0 ? text : " ";
        }

        private void OnDragUpdated(DragUpdatedEvent evt)
        {
            if (DragAndDrop.objectReferences.Length > 0)
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
        }

        private void OnDragPerform(DragPerformEvent evt)
        {
            DragAndDrop.AcceptDrag();
            if (!_session.Load(DragAndDrop.objectReferences))
                ShowNotification(new GUIContent("Не нашла кадров со спрайтами"), 1.5);
        }

        private void Notify(string text) => ShowNotification(new GUIContent(text), 2.5);

        private void OnKeyDown(KeyDownEvent evt)
        {
            var focused = rootVisualElement.focusController?.focusedElement as VisualElement;
            if (focused is TextField || focused is IntegerField || focused is FloatField
                || focused?.GetFirstAncestorOfType<IntegerField>() != null || focused?.GetFirstAncestorOfType<FloatField>() != null)
                return;
            if (evt.keyCode == KeyCode.F1 || (evt.keyCode == KeyCode.Slash && evt.shiftKey) || evt.character == '?')
            {
                ToggleHelp();
                evt.StopPropagation();
                return;
            }
            if (HelpOpen)
            {
                if (evt.keyCode == KeyCode.Escape)
                    ToggleHelp();
                evt.StopPropagation();
                return;
            }
            if (evt.altKey)
            {
                switch (evt.keyCode)
                {
                    case KeyCode.D:
                        _session.DuplicateFrame(out var message);
                        Notify(message);
                        break;
                    case KeyCode.LeftArrow:
                        if (!_session.SwapFrame(-1))
                            Notify("Нельзя: нет соседнего кадра того же размера");
                        break;
                    case KeyCode.RightArrow:
                        if (!_session.SwapFrame(1))
                            Notify("Нельзя: нет соседнего кадра того же размера");
                        break;
                    default:
                        return;
                }
                evt.StopPropagation();
                return;
            }
            if (evt.actionKey)
            {
                switch (evt.keyCode)
                {
                    case KeyCode.S:
                        _side.Tools.Save();
                        break;
                    case KeyCode.Z when evt.shiftKey:
                    case KeyCode.Y:
                        _session.Redo();
                        break;
                    case KeyCode.Z:
                        _session.Undo();
                        break;
                    case KeyCode.C:
                        Notify(_session.Copy() is var c && c > 0 ? $"Скопировано пикселей: {c}" : "Нечего копировать — выдели кусок (M или L)");
                        break;
                    case KeyCode.X:
                        Notify(_session.Cut() is var x && x > 0 ? $"Вырезано пикселей: {x}" : "Нечего вырезать");
                        break;
                    case KeyCode.V:
                        if (!_session.Paste(evt.shiftKey))
                            Notify(_session.Clip == null ? "Буфер пуст — сначала Ctrl+C" : "Вставка работает в режиме «Карта»");
                        else if (evt.shiftKey)
                            Notify("Выбери кадры слева и нажми Enter");
                        break;
                    case KeyCode.A:
                        _session.SelectAll();
                        break;
                    case KeyCode.T:
                        if (!_session.BeginFreeTransform())
                            Notify("Нечего трансформировать");
                        break;
                    case KeyCode.D:
                        _session.CommitPaste();
                        _session.Deselect();
                        break;
                    default:
                        return;
                }
                evt.StopPropagation();
                return;
            }
            switch (evt.keyCode)
            {
                case KeyCode.B:
                    _session.SetTool(LutTool.Pencil);
                    break;
                case KeyCode.E:
                    _session.SetTool(LutTool.Eraser);
                    break;
                case KeyCode.S:
                    _session.SetTool(LutTool.Stamp);
                    break;
                case KeyCode.G:
                    _session.SetTool(LutTool.Fill);
                    break;
                case KeyCode.M:
                    _session.SetTool(LutTool.Select);
                    break;
                case KeyCode.N:
                    if (_session.NextProblem(evt.shiftKey, out int pn, out int pt))
                        Notify($"Проблема {pn} из {pt}");
                    else
                        Notify("Проблем нет");
                    break;
                case KeyCode.R:
                    if (!_session.TransformPiece(evt.shiftKey ? PieceTransform.RotateLeft : PieceTransform.RotateRight))
                        return;
                    break;
                case KeyCode.H:
                    if (!_session.TransformPiece(PieceTransform.FlipX))
                        return;
                    break;
                case KeyCode.V:
                    if (!_session.TransformPiece(PieceTransform.FlipY))
                        return;
                    break;
                case KeyCode.L:
                    _session.SetTool(LutTool.Lasso);
                    break;
                case KeyCode.Delete:
                case KeyCode.Backspace:
                    if (_session.DeleteSelected() == 0)
                        return;
                    break;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    if (_session.Floating != null)
                    {
                        bool multi = _session.FloatMulti;
                        int n = _session.CommitPaste();
                        if (multi)
                            Notify($"Вставлено в кадров: {n}");
                        break;
                    }
                    if (!_session.CommitStamp())
                        return;
                    break;
                case KeyCode.Escape:
                    if (!_session.RevertFreeTransform() && !_session.CancelPaste() && !_session.CancelStamp() && !_session.Deselect() && !_session.ClearMapSelection())
                        return;
                    break;
                case KeyCode.UpArrow:
                    if (!_session.MoveFloating(Vector2Int.up) && !_session.MoveStamp(Vector2Int.up))
                        return;
                    break;
                case KeyCode.DownArrow:
                    if (!_session.MoveFloating(Vector2Int.down) && !_session.MoveStamp(Vector2Int.down))
                        return;
                    break;
                case KeyCode.LeftArrow:
                    if (_session.MoveFloating(Vector2Int.left) || _session.MoveStamp(Vector2Int.left))
                        break;
                    if (_session.Frames.Count > 0)
                        _session.Select((_session.Selected - 1 + _session.Frames.Count) % _session.Frames.Count);
                    break;
                case KeyCode.RightArrow:
                    if (_session.MoveFloating(Vector2Int.right) || _session.MoveStamp(Vector2Int.right))
                        break;
                    if (_session.Frames.Count > 0)
                        _session.Select((_session.Selected + 1) % _session.Frames.Count);
                    break;
                case KeyCode.F:
                    _frame.View.Fit();
                    _texture.View.Fit();
                    break;
                default:
                    return;
            }
            evt.StopPropagation();
        }
    }
}
