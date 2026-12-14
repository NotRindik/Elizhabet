using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace LutEditor
{
    using Button = UnityEngine.UIElements.Button;

    public sealed class ToolsPanel : VisualElement
    {
        private readonly LutSession _session;
        private readonly Action<string> _notify;
        private readonly Dictionary<LutTool, Button> _tools = new();
        private readonly Label _target;

        private readonly VisualElement _weightsBlock;
        private readonly VisualElement _swatch;
        private readonly Label _brush;
        private readonly Label _stamp;
        private readonly Button _fromUv;
        private readonly Button _fromPrev;
        private readonly Label _selInfo;
        private readonly VisualElement _multi;
        private readonly IntegerField _multiFrom;
        private readonly IntegerField _multiTo;
        private readonly VisualElement _tBlock;
        private readonly FloatField _tAngle;
        private readonly FloatField _tScaleX;
        private readonly FloatField _tScaleY;

        private readonly VisualElement _textureBlock;
        private readonly DropdownField _layer;
        private readonly ColorField _color;
        private readonly VisualElement _recent;
        private readonly Toggle _baseOnly;

        private readonly Toggle _onion;
        private readonly Toggle _onionNext;
        private readonly ObjectField _pin;
        private readonly Label _pinLabel;
        private readonly Label _problemCount;
        private readonly VisualElement _swapA;
        private readonly VisualElement _swapB;
        private readonly Label _swapInfo;
        private readonly VisualElement _newPart;
        private readonly TextField _newPartName;
        private readonly VisualElement _partRow;
        private readonly TextField _partName;
        private int _partIndex = -1;

        public event Action HelpRequested;

        private static readonly List<string> PatternNames = new() { "Градиент", "Случайно" };
        private readonly Toggle _mapEdit;
        private readonly VisualElement _mapGen;
        private readonly ColorField _mapColor;
        private readonly Slider _mapSpread;
        private readonly DropdownField _mapPattern;
        private readonly Label _mapInfo;
        private readonly Button _mapFill;
        private readonly Toggle _problems;
        private readonly Toggle _cloth;
        private readonly Toggle _unused;
        private readonly Button _save;
        private readonly DropdownField _backups;
        private readonly Button _rollback;

        public ToolsPanel(LutSession session, Action<string> notify)
        {
            _session = session;
            _notify = notify;

            var help = new Button(() => HelpRequested?.Invoke()) { text = "? Горячие клавиши (F1)" };
            Add(help);

            _target = new Label();
            _target.AddToClassList("lut-dim");
            _target.AddToClassList("lut-wrap");
            Add(_target);

            var tools = new VisualElement();
            tools.AddToClassList("lut-row");
            tools.AddToClassList("lut-tools");
            AddTool(tools, LutTool.Pencil, "Карандаш", "B — рисовать. ПКМ по кадру или справа — пипетка");
            AddTool(tools, LutTool.Eraser, "Ластик", "E — стереть пиксель");
            AddTool(tools, LutTool.Fill, "Заливка", "G — залить связную область одного цвета");
            AddTool(tools, LutTool.Select, "Выделение", "M — прямоугольник протяжкой по кадру. Shift — добавить, Ctrl — вычесть, клик — снять. Тащи выделенное, чтобы подвинуть");
            AddTool(tools, LutTool.Lasso, "Лассо", "L — обвести произвольную область. Shift — добавить, Ctrl — вычесть");
            AddTool(tools, LutTool.Stamp, "Штамп", "S — только для weights: выдели прямоугольник на карте, клик по кадру ставит кусок, стрелки двигают, Enter — применить, Esc — отмена");
            Add(tools);

            _weightsBlock = new VisualElement();
            var brushRow = new VisualElement();
            brushRow.AddToClassList("lut-row");
            _swatch = new VisualElement();
            _swatch.AddToClassList("lut-swatch");
            brushRow.Add(_swatch);
            _brush = new Label();
            _brush.AddToClassList("lut-dim");
            brushRow.Add(_brush);
            _weightsBlock.Add(brushRow);
            _stamp = new Label();
            _stamp.AddToClassList("lut-dim");
            _weightsBlock.Add(_stamp);
            _selInfo = new Label();
            _selInfo.AddToClassList("lut-dim");
            _selInfo.AddToClassList("lut-wrap");
            _weightsBlock.Add(_selInfo);
            var transforms = new VisualElement();
            transforms.AddToClassList("lut-row");
            AddTransform(transforms, PieceTransform.RotateLeft, "⟲ 90°", "Shift+R — повернуть против часовой");
            AddTransform(transforms, PieceTransform.RotateRight, "⟳ 90°", "R — повернуть по часовой");
            AddTransform(transforms, PieceTransform.FlipX, "⇆", "H — отразить по горизонтали");
            AddTransform(transforms, PieceTransform.FlipY, "⇅", "V — отразить по вертикали");
            _weightsBlock.Add(transforms);
            _weightsBlock.Add(new Button(() =>
            {
                if (!_session.BeginFreeTransform())
                    _notify("Нечего трансформировать");
            }) { text = "Трансформ (Ctrl+T)", tooltip = "Рамка с ручками: внутри — двигать, ручки — масштаб (Shift — пропорции), у углов снаружи — поворот (Shift — по 15°), кружок — центр поворота. Enter — применить, Esc — отмена" });

            _tBlock = new VisualElement();
            _tAngle = new FloatField("Угол °");
            _tAngle.RegisterValueChangedCallback(e => _session.SetTransform(e.newValue, _session.TScale, _session.TOffset));
            _tBlock.Add(_tAngle);
            var scaleRow = new VisualElement();
            scaleRow.AddToClassList("lut-row");
            _tScaleX = new FloatField("Масштаб % X");
            _tScaleX.AddToClassList("lut-grow");
            _tScaleX.RegisterValueChangedCallback(e => _session.SetTransform(_session.TAngle, new Vector2(e.newValue / 100f, _session.TScale.y), _session.TOffset));
            _tScaleY = new FloatField("Y");
            _tScaleY.AddToClassList("lut-multi__to");
            _tScaleY.RegisterValueChangedCallback(e => _session.SetTransform(_session.TAngle, new Vector2(_session.TScale.x, e.newValue / 100f), _session.TOffset));
            scaleRow.Add(_tScaleX);
            scaleRow.Add(_tScaleY);
            _tBlock.Add(scaleRow);
            var applyRow = new VisualElement();
            applyRow.AddToClassList("lut-row");
            var apply = new Button(() => _session.CommitPaste()) { text = "Применить (Enter)" };
            apply.AddToClassList("lut-grow");
            applyRow.Add(apply);
            var cancel = new Button(() => _session.RevertFreeTransform()) { text = "Отмена (Esc)" };
            cancel.AddToClassList("lut-grow");
            applyRow.Add(cancel);
            _tBlock.Add(applyRow);
            _weightsBlock.Add(_tBlock);

            var mapGroup = Group("Правка карты");
            mapGroup.Add(Dim(new Label("Включи, выдели область на карте справа (M — рамка, L — лассо, Shift/Ctrl — добавить/вычесть), выбери опорный цвет и заполни уникальными цветами")));
            _mapEdit = new Toggle("Править карту");
            _mapEdit.RegisterValueChangedCallback(e =>
            {
                _session.SetMapEdit(e.newValue);
                if (e.newValue)
                {
                    _session.SetTextureView(TextureViewMode.Map);
                    if (!_session.IsSelectTool)
                        _session.SetTool(LutTool.Select);
                }
            });
            mapGroup.Add(_mapEdit);
            _mapGen = new VisualElement();
            var colorRow = Row();
            _mapColor = new ColorField("Опорный цвет") { showAlpha = false, hdr = false };
            _mapColor.AddToClassList("lut-grow");
            _mapColor.RegisterValueChangedCallback(e => _session.SetMapGenerator(e.newValue, _session.MapSpread, _session.MapPattern));
            colorRow.Add(_mapColor);
            colorRow.Add(new Button(() =>
            {
                if (_session.HasBrush)
                    _session.SetMapGenerator((Color)_session.BrushColor, _session.MapSpread, _session.MapPattern);
            }) { text = "= кисть", tooltip = "Взять цвет кисти (ПКМ по карте или кадру)" });
            _mapGen.Add(colorRow);
            _mapSpread = new Slider("Разброс", 0.02f, 0.6f) { showInputField = true, tooltip = "Насколько далеко цвета уходят от опорного" };
            _mapSpread.RegisterValueChangedCallback(e => _session.SetMapGenerator(_session.MapBaseColor, e.newValue, _session.MapPattern));
            _mapGen.Add(_mapSpread);
            _mapPattern = new DropdownField("Узор", PatternNames, 0) { tooltip = "Градиент — по X оттенок, по Y яркость. Случайно — каждый пиксель свой разброс" };
            _mapPattern.RegisterValueChangedCallback(_ => _session.SetMapGenerator(_session.MapBaseColor, _session.MapSpread, (MapPattern)_mapPattern.index));
            _mapGen.Add(_mapPattern);
            _mapInfo = Dim(new Label());
            _mapGen.Add(_mapInfo);
            var genRow = Row();
            genRow.Add(Grow(new Button(_session.Reseed) { text = "Другой вариант", tooltip = "Перегенерировать с новым зерном" }));
            _mapFill = Grow(new Button(FillMap) { text = "Заполнить" });
            genRow.Add(_mapFill);
            _mapGen.Add(genRow);
            mapGroup.Add(_mapGen);

            var problems = Group("Проблемы");
            var nav = Row();
            nav.Add(Grow(new Button(() => Problem(true)) { text = "◀ Shift+N", tooltip = "Предыдущий пиксель с крестиком, в любом кадре" }));
            nav.Add(Grow(new Button(() => Problem(false)) { text = "N ▶", tooltip = "Следующий пиксель с крестиком, в любом кадре" }));
            problems.Add(nav);
            _problemCount = Dim(new Label());
            problems.Add(_problemCount);
            problems.Add(new Button(() =>
            {
                int n = _session.TakeFromUvAll(out int frames);
                _notify(n > 0 ? $"Перекрашено {n} пикс. в {frames} кадр(ах)" : "Нечего брать из UV");
            }) { text = "Взять из UV во всех кадрах", tooltip = "Голубые крестики во всех кадрах — одним действием, Ctrl+Z откатит всё сразу" });

            var replace = Group("Замена текселя");
            replace.Add(Dim(new Label("Цвет A заменяется на B. С выделением «в кадре» — только внутри него")));
            _swapA = SwapRow(replace, "A = кисть", c => _session.SetReplaceFrom(c));
            _swapB = SwapRow(replace, "B = кисть", c => _session.SetReplaceTo(c));
            _swapInfo = Dim(new Label());
            replace.Add(_swapInfo);
            var doReplace = Row();
            doReplace.Add(Grow(new Button(() => Replace(false)) { text = "В кадре" }));
            doReplace.Add(Grow(new Button(() => Replace(true)) { text = "Во всех кадрах" }));
            replace.Add(doReplace);

            var frames = Group("Кадры");
            frames.Add(new Button(() =>
            {
                _session.DuplicateFrame(out var message);
                _notify(message);
            }) { text = "Дублировать кадр (Alt+D)", tooltip = "Новый файл с номером после последнего, с настройками импорта как у этого. Weights запишется по Ctrl+S" });
            var swap = Row();
            swap.Add(Grow(new Button(() => Swap(-1)) { text = "◀ Поменять (Alt+←)", tooltip = "Меняет рисунок кадра с предыдущим: файлы и их GUID остаются, анимации увидят новый порядок" }));
            swap.Add(Grow(new Button(() => Swap(1)) { text = "Поменять ▶ (Alt+→)", tooltip = "Меняет рисунок кадра со следующим" }));
            frames.Add(swap);

            var parts = Group("Части карты");
            parts.Add(Dim(new Label("Выделением (M) обведи область на карте справа и дай ей имя. Имя видно при наведении")));
            _newPart = Row();
            _newPartName = new TextField { tooltip = "Например: рука перед" };
            _newPartName.AddToClassList("lut-grow");
            _newPart.Add(_newPartName);
            _newPart.Add(new Button(() =>
            {
                if (_session.AddPart(_newPartName.value))
                    _newPartName.SetValueWithoutNotify("");
            }) { text = "Добавить" });
            parts.Add(_newPart);
            _partRow = Row();
            _partName = new TextField { isDelayed = true, tooltip = "Часть под выбранным цветом кисти. Enter — сохранить имя" };
            _partName.AddToClassList("lut-grow");
            _partName.RegisterValueChangedCallback(e => _session.RenamePart(_partIndex, e.newValue));
            _partRow.Add(_partName);
            _partRow.Add(new Button(() => _session.RemovePart(_partIndex)) { text = "×", tooltip = "Удалить часть" });
            parts.Add(_partRow);
            _multi = new VisualElement();
            _multi.AddToClassList("lut-row");
            _multiFrom = new IntegerField("Кадры с") { tooltip = "Первый кадр для вставки" };
            _multiFrom.AddToClassList("lut-grow");
            _multiTo = new IntegerField("по") { tooltip = "Последний кадр для вставки" };
            _multiTo.AddToClassList("lut-multi__to");
            _multiFrom.RegisterValueChangedCallback(e => _session.SetMultiRange(e.newValue - 1, _session.MultiTo));
            _multiTo.RegisterValueChangedCallback(e => _session.SetMultiRange(_session.MultiFrom, e.newValue - 1));
            _multi.Add(_multiFrom);
            _multi.Add(_multiTo);
            _weightsBlock.Add(_multi);
            _fromPrev = new Button(() =>
            {
                if (!_session.CopyFromPrevious())
                    _notify("Нет предыдущего кадра того же размера");
            }) { text = "Взять из предыдущего кадра", tooltip = "Заменяет weights текущего кадра копией предыдущего (Ctrl+Z вернёт)" };
            _weightsBlock.Add(_fromPrev);
            _fromUv = new Button(() =>
            {
                int n = _session.TakeFromUv();
                _notify(n > 0 ? $"Перекрашено пикселей: {n}" : "Нечего брать из UV");
            }) { tooltip = "Пиксели с голубым крестиком: перекрасить weights так, чтобы после импорта получился текущий UV из игры" };
            _weightsBlock.Add(_fromUv);
            Add(_weightsBlock);

            _textureBlock = new VisualElement();
            _layer = new DropdownField("Слой") { tooltip = "В какую текстуру идёт рисование. Скрытый слой при выборе включается" };
            _layer.RegisterValueChangedCallback(_ => _session.SetActiveLayer(_layer.index));
            _textureBlock.Add(_layer);
            _color = new ColorField("Цвет") { showAlpha = true, hdr = false, value = _session.PaintColor };
            _color.RegisterValueChangedCallback(e => _session.SetPaintColor(e.newValue));
            _textureBlock.Add(_color);
            _recent = new VisualElement();
            _recent.AddToClassList("lut-recent");
            _textureBlock.Add(_recent);
            _baseOnly = new Toggle("Только по основе") { tooltip = "Не рисовать там, где у основы пусто" };
            _baseOnly.RegisterValueChangedCallback(e => _session.SetBaseOnly(e.newValue));
            _textureBlock.Add(_baseOnly);
            _textureBlock.Add(new Button(CreateLayer) { text = "Новая одежда…", tooltip = "Пустой PNG размера основы с её настройками импорта, сразу добавляется слоем" });
            Add(_textureBlock);

            var onion = Row();
            _onion = new Toggle("Onion: пред.") { tooltip = "Предыдущий кадр красноватым под текущим" };
            _onion.RegisterValueChangedCallback(e => _session.SetOnion(e.newValue));
            onion.Add(_onion);
            _onionNext = new Toggle("след.") { tooltip = "Следующий кадр зеленоватым под текущим" };
            _onionNext.AddToClassList("lut-onion-next");
            _onionNext.RegisterValueChangedCallback(e => _session.SetOnionNext(e.newValue));
            onion.Add(_onionNext);
            Add(onion);
            var pin = Row();
            _pin = new ObjectField("Закрепить") { objectType = typeof(Sprite), allowSceneObjects = false, tooltip = "Любой кадр, в том числе из другой анимации, голубоватым под текущим. Удобно для переходов" };
            _pin.AddToClassList("lut-grow");
            _pin.RegisterValueChangedCallback(e => _session.PinSprite(e.newValue as Sprite));
            pin.Add(_pin);
            pin.Add(new Button(_session.PinCurrent) { text = "Этот", tooltip = "Закрепить текущий кадр" });
            pin.Add(new Button(_session.Unpin) { text = "×", tooltip = "Убрать закреплённый" });
            Add(pin);
            _pinLabel = Dim(new Label());
            Add(_pinLabel);
            _problems = new Toggle("Проблемы") { value = _session.ShowProblems, tooltip = "Крестики поверх пикселя: белый — цвет не из карты (при импорте пропадёт), голубой — weights и текущий UV расходятся. Розовый в результате — пустой тексель" };
            _problems.RegisterValueChangedCallback(e => _session.SetShowProblems(e.newValue));
            Add(_problems);
            _unused = new Toggle("Затемнять неиспользуемые") { value = _session.DimUnused, tooltip = "Справа затемнены тексели, на которые не указывает ни один загруженный кадр" };
            _unused.RegisterValueChangedCallback(e => _session.SetDimUnused(e.newValue));
            Add(_unused);
            _cloth = new Toggle("Тексели одежды") { tooltip = "Голубым справа — тексели, которые есть в одежде, но пусты у основы" };
            _cloth.RegisterValueChangedCallback(e => _session.SetShowCloth(e.newValue));
            Add(_cloth);

            _save = new Button(Save) { tooltip = "Ctrl+S. Пишет изменённые weights-кадры и текстуры, прежние файлы копирует в LutBackup~ рядом. UV пересобирает TexturePostprocessor" };
            _save.AddToClassList("lut-save");
            Add(_save);

            var backupRow = new VisualElement();
            backupRow.AddToClassList("lut-row");
            _backups = new DropdownField();
            _backups.AddToClassList("lut-grow");
            backupRow.Add(_backups);
            _rollback = new Button(Rollback) { text = "Откатить", tooltip = "Вернуть файлы из выбранной копии" };
            backupRow.Add(_rollback);
            Add(backupRow);

            _session.Changed += OnChanged;
            Refresh();
            RefreshBackups();
        }

        private void AddTool(VisualElement row, LutTool tool, string text, string tip)
        {
            var b = new Button(() => _session.SetTool(tool)) { text = text, tooltip = tip };
            b.AddToClassList("lut-tool");
            row.Add(b);
            _tools[tool] = b;
        }

        private void AddTransform(VisualElement row, PieceTransform t, string text, string tip)
        {
            var b = new Button(() => _session.TransformPiece(t))
            {
                text = text,
                tooltip = tip + ". Крутится висящий кусок, иначе выделение, иначе весь кадр. Enter — применить, Esc — отмена"
            };
            b.AddToClassList("lut-tool");
            row.Add(b);
        }

        public void Save()
        {
            if (!_session.AnyDirty)
            {
                _notify("Нечего сохранять");
                return;
            }
            _session.Save(out var message);
            _notify(message);
            RefreshBackups();
        }

        private void Rollback()
        {
            var name = _backups.value;
            if (string.IsNullOrEmpty(name) || name == "—")
                return;
            string unsaved = _session.AnyDirty ? "\n\nНесохранённые правки в окне пропадут." : "";
            if (!EditorUtility.DisplayDialog("Откат", $"Вернуть файлы из копии {name}?{unsaved}", "Откатить", "Отмена"))
                return;
            int n = _session.Rollback(name);
            _notify($"Восстановлено файлов: {n}");
        }

        private void CreateLayer()
        {
            var path = EditorUtility.SaveFilePanelInProject("Новая одежда", "NewCloth", "png", "Куда сохранить пустую текстуру", _session.DefaultLayerFolder());
            if (string.IsNullOrEmpty(path))
                return;
            _session.CreateLayer(path, out var message);
            _notify(message);
        }

        private void OnChanged(LutChange change)
        {
            if ((change & (LutChange.Tool | LutChange.Pixels | LutChange.Selection | LutChange.Frames | LutChange.View | LutChange.Layers)) != 0)
                Refresh();
            if ((change & (LutChange.Frames | LutChange.Layers)) != 0)
                RefreshBackups();
        }

        private void RefreshBackups()
        {
            var list = _session.Backups();
            if (list.Count == 0)
                list.Add("—");
            _backups.choices = list;
            _backups.SetValueWithoutNotify(list[0]);
            _rollback.SetEnabled(list[0] != "—");
        }

        private void Refresh()
        {
            bool texture = _session.PaintTexture;
            _target.text = texture
                ? "Рисую по текстуре слоя (справа — Текстура). Видно сразу на всех кадрах"
                : "Рисую weights кадров (справа — Карта)";

            foreach (var (tool, b) in _tools)
                b.EnableInClassList("lut-tool--active", tool == _session.Tool);
            foreach (var (tool, b) in _tools)
                b.SetEnabled(!texture || !LutSession.WeightsOnly(tool));

            _weightsBlock.style.display = texture ? DisplayStyle.None : DisplayStyle.Flex;
            _textureBlock.style.display = texture ? DisplayStyle.Flex : DisplayStyle.None;

            if (texture)
                RefreshTexture();
            else
                RefreshWeights();

            _onion.SetValueWithoutNotify(_session.Onion);
            _onionNext.SetValueWithoutNotify(_session.OnionNext);
            _pin.SetValueWithoutNotify(_session.PinnedSprite);
            _pinLabel.text = _session.PinnedName != null ? "Закреплён: " + _session.PinnedName : "";
            _pinLabel.style.display = _session.PinnedName != null ? DisplayStyle.Flex : DisplayStyle.None;
            _problems.SetValueWithoutNotify(_session.ShowProblems);
            _cloth.SetValueWithoutNotify(_session.ShowCloth);
            _unused.SetValueWithoutNotify(_session.DimUnused);

            int dirty = _session.DirtyCount;
            _save.text = dirty > 0 ? $"Сохранить ({dirty})" : "Сохранить";
            _save.SetEnabled(dirty > 0);
        }

        private static VisualElement Row()
        {
            var r = new VisualElement();
            r.AddToClassList("lut-row");
            return r;
        }

        private static T Grow<T>(T e) where T : VisualElement
        {
            e.AddToClassList("lut-grow");
            return e;
        }

        private static Label Dim(Label l)
        {
            l.AddToClassList("lut-dim");
            l.AddToClassList("lut-wrap");
            return l;
        }

        private Foldout Group(string title)
        {
            var f = new Foldout { text = title, value = false };
            f.AddToClassList("lut-group");
            _weightsBlock.Add(f);
            return f;
        }

        private VisualElement SwapRow(VisualElement parent, string text, Action<Color32?> set)
        {
            var row = Row();
            var swatch = new VisualElement();
            swatch.AddToClassList("lut-swatch");
            row.Add(swatch);
            row.Add(Grow(new Button(() =>
            {
                if (_session.HasBrush)
                    set(_session.BrushColor);
                else
                    _notify("Сначала выбери цвет кистью: клик по карте или ПКМ по кадру");
            }) { text = text }));
            parent.Add(row);
            return swatch;
        }

        private void FillMap()
        {
            bool overwrite = false;
            if (_session.MapSelOccupied > 0)
            {
                int pixels = _session.OccupiedOutsideUsage(out int files);
                string outside = files > 0
                    ? $"\n\nЭти цвета нарисованы ещё в {files} незагруженных weights-файлах ({pixels} пикс.) — там они станут белыми крестиками."
                    : "\n\nВ незагруженных weights-файлах эти цвета не встречаются.";
                int choice = EditorUtility.DisplayDialogComplex("Занятые тексели",
                    $"В области {_session.MapSelOccupied} уже цветных текселей и {_session.MapSelEmpty} пустых.\n\nПерекрасить занятые? В загруженных кадрах старые цвета заменятся на новые сами.{outside}",
                    "Только пустые", "Отмена", "Перекрасить занятые");
                if (choice == 1)
                    return;
                overwrite = choice == 2;
            }
            int n = _session.FillMap(overwrite);
            _notify(n > 0 ? $"Новых цветов: {n}. Ctrl+S запишет карту" : "Нечего заполнять");
        }

        private void Problem(bool back)
        {
            if (_session.NextProblem(back, out int n, out int total))
                _notify($"Проблема {n} из {total}");
            else
                _notify("Проблем нет");
        }

        private void Replace(bool all)
        {
            int n = _session.ReplaceColor(all, out int frames);
            _notify(n > 0 ? $"Заменено {n} пикс. в {frames} кадр(ах)" : "Нечего заменять: выбери разные A и B, и A должен встречаться");
        }

        private void Swap(int dir)
        {
            if (!_session.SwapFrame(dir))
                _notify("Нельзя: нет соседнего кадра того же размера");
        }

        private string ColorNote(Color32? c)
        {
            if (!c.HasValue)
                return "—";
            if (!_session.TryMapTexel(c.Value, out var t))
                return "не из карты";
            var part = _session.PartName(t);
            return $"{t.x},{t.y}" + (part != null ? $" ({part})" : "");
        }

        private void RefreshMapEdit()
        {
            _mapEdit.SetValueWithoutNotify(_session.MapEdit);
            _mapGen.SetEnabled(_session.MapEdit);
            _mapColor.SetValueWithoutNotify(_session.MapBaseColor);
            _mapSpread.SetValueWithoutNotify(_session.MapSpread);
            _mapPattern.SetValueWithoutNotify(PatternNames[(int)_session.MapPattern]);
            _mapInfo.text = _session.MapSel == null
                ? "Область не выделена"
                : $"Выделено {_session.MapSelCount}: пустых {_session.MapSelEmpty}, занятых {_session.MapSelOccupied}";
            _mapFill.SetEnabled(_session.MapSel != null);
        }

        private void RefreshWeights()
        {
            RefreshMapEdit();
            int total = _session.ProblemTotal;
            _problemCount.text = total > 0 ? $"Всего крестиков: {total}" : "Крестиков нет";
            _swapA.style.backgroundColor = _session.ReplaceFrom.HasValue ? (Color)_session.ReplaceFrom.Value : Color.clear;
            _swapB.style.backgroundColor = _session.ReplaceTo.HasValue ? (Color)_session.ReplaceTo.Value : Color.clear;
            string usage = "";
            if (_session.ReplaceFrom.HasValue)
            {
                int n = _session.CountColor(_session.ReplaceFrom.Value, true, out int fr);
                usage = $", A встречается: {n} пикс. в {fr} кадр(ах)";
            }
            _swapInfo.text = $"A: {ColorNote(_session.ReplaceFrom)}  B: {ColorNote(_session.ReplaceTo)}{usage}";
            _newPart.style.display = _session.MapRect.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            _partIndex = _session.BrushTexel(out var bt) ? _session.PartAt(bt) : -1;
            _partRow.style.display = _partIndex >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
            var focused = _partName.focusController?.focusedElement as VisualElement;
            if (_partIndex >= 0 && (focused == null || (focused != _partName && !_partName.Contains(focused))))
                _partName.SetValueWithoutNotify(_session.Parts[_partIndex].name);

            if (_session.HasBrush)
            {
                _swatch.style.backgroundColor = (Color)_session.BrushColor;
                _brush.text = _session.BrushTexel(out var t) ? $"тексель {t.x}, {t.y}" + (_session.PartName(t) is { } part ? $" — {part}" : "") : "цвет не из карты";
            }
            else
            {
                _swatch.style.backgroundColor = Color.clear;
                _brush.text = "цвет не выбран — клик по карте справа или ПКМ по кадру";
            }

            _stamp.style.display = _session.Tool == LutTool.Stamp ? DisplayStyle.Flex : DisplayStyle.None;
            _stamp.text = _session.StampRect.HasValue
                ? $"Кусок {_session.StampRect.Value.width}×{_session.StampRect.Value.height}" + (_session.StampOrigin.HasValue ? " — стрелки двигают, Enter применить" : " — кликни в кадр")
                : "Выдели прямоугольник на карте";

            bool floating = _session.Floating != null;
            _selInfo.text = _session.TransformActive
                ? "Трансформ: внутри рамки — двигать, ручки — масштаб, у углов снаружи — поворот, кружок — центр. Shift — пропорции / шаг 15°. Enter — применить, Esc — отмена"
                : floating
                ? (_session.FloatMulti ? "Кусок висит — двигай мышью или стрелками, Enter вставит во все кадры диапазона, Esc отмена" : "Кусок висит — двигай мышью или стрелками, Enter вставить, Esc отмена")
                : _session.HasSelection ? "Выделено: Ctrl+C копировать, Ctrl+X вырезать, Delete стереть, тащи — подвинуть"
                : _session.Clip != null ? "В буфере кусок: Ctrl+V — в этот кадр, Ctrl+Shift+V — в несколько"
                : "";
            _selInfo.style.display = _selInfo.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _multi.style.display = floating && _session.FloatMulti ? DisplayStyle.Flex : DisplayStyle.None;
            _tBlock.style.display = _session.TransformActive ? DisplayStyle.Flex : DisplayStyle.None;
            if (_session.TransformActive)
            {
                _tAngle.SetValueWithoutNotify(Mathf.Round(_session.TAngle * 10f) / 10f);
                _tScaleX.SetValueWithoutNotify(Mathf.Round(_session.TScale.x * 1000f) / 10f);
                _tScaleY.SetValueWithoutNotify(Mathf.Round(_session.TScale.y * 1000f) / 10f);
            }
            _multiFrom.SetValueWithoutNotify(_session.MultiFrom + 1);
            _multiTo.SetValueWithoutNotify(_session.MultiTo + 1);

            var f = _session.Current;
            _fromUv.text = $"Взять из UV ({f?.Mismatch ?? 0})";
            _fromUv.SetEnabled(f != null && f.Mismatch > 0);
            _fromPrev.SetEnabled(f != null && _session.Selected > 0);
        }

        private void RefreshTexture()
        {
            var names = new List<string>();
            for (int i = 0; i < _session.Layers.Count; i++)
                names.Add(_session.LayerName(i));
            if (names.Count == 0)
                names.Add("— выбери основу —");
            _layer.choices = names;
            _layer.SetValueWithoutNotify(names[Mathf.Clamp(_session.ActiveLayer, 0, names.Count - 1)]);
            _layer.SetEnabled(_session.Layers.Count > 0);

            _color.SetValueWithoutNotify(_session.PaintColor);
            _baseOnly.SetValueWithoutNotify(_session.BaseOnly);

            _recent.Clear();
            foreach (var c in _session.RecentColors)
            {
                var color = c;
                var s = new VisualElement { tooltip = $"{color.r}, {color.g}, {color.b}, {color.a}" };
                s.AddToClassList("lut-recent__item");
                s.style.backgroundColor = (Color)color;
                s.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button == 0)
                        _session.SetPaintColor(color);
                });
                _recent.Add(s);
            }
        }
    }
}
