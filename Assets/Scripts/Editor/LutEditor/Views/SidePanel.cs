using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace LutEditor
{
    using Button = UnityEngine.UIElements.Button;

    public sealed class SidePanel : VisualElement
    {
        private static readonly List<string> ModeNames = new() { "Результат", "Weights", "UV", "Референс" };
        private static readonly List<string> TextureNames = new() { "Карта", "Текстура" };

        private readonly LutSession _session;
        private readonly Label _source;
        private readonly ObjectField _base;
        private readonly ObjectField _map;
        private readonly DropdownField _textureMode;
        private readonly VisualElement _layers;
        private readonly DropdownField _mode;
        private readonly Slider _opacity;
        private readonly Label _coverage;
        private readonly Button _suggest;
        private readonly System.Action<string> _notify;

        public ToolsPanel Tools { get; }

        public SidePanel(LutSession session, System.Action<string> notify)
        {
            _session = session;
            _notify = notify;
            AddToClassList("lut-side");

            Add(Header("Кадры"));
            _source = new Label("Перетащи клип, папку или спрайты в окно");
            _source.AddToClassList("lut-dim");
            _source.AddToClassList("lut-wrap");
            Add(_source);
            Add(new Button(() => _session.Load(Selection.objects)) { text = "Загрузить выделенное", tooltip = "Клип, папка с кадрами, текстуры или спрайты из Project" });

            Add(Header("Инструменты"));
            Tools = new ToolsPanel(session, notify);
            Add(Tools);

            Add(Header("Текстура"));
            _map = new ObjectField("Карта") { objectType = typeof(Texture2D), allowSceneObjects = false, tooltip = "Палитра координат (clone.map.png): у каждого текселя свой цвет, им рисуются weights-кадры. Находится сама по префиксу имени кадра, как в TexturePostprocessor" };
            _map.RegisterValueChangedCallback(e => _session.SetMap(e.newValue as Texture2D));
            Add(_map);
            _textureMode = new DropdownField("Справа", TextureNames, 0) { tooltip = "Карта — цвета для рисования weights. Текстура — основа с одеждой, как в игре" };
            _textureMode.RegisterValueChangedCallback(_ => _session.SetTextureView((TextureViewMode)_textureMode.index));
            Add(_textureMode);
            _base = new ObjectField("Основа") { objectType = typeof(Texture2D), allowSceneObjects = false, tooltip = "Текстура части 128×86 (Clone_Nude_*). Запоминается для папки кадров" };
            _base.RegisterValueChangedCallback(e =>
            {
                if (_session.Layers.Count > 0 && _session.Layers[0].Dirty && !Discard(_session.LayerName(0)))
                {
                    _base.SetValueWithoutNotify(e.previousValue);
                    return;
                }
                _session.SetBase(e.newValue as Texture2D);
            });
            Add(_base);
            _coverage = new Label();
            _coverage.AddToClassList("lut-wrap");
            _coverage.style.color = new Color(1f, 0.75f, 0.3f);
            Add(_coverage);
            _suggest = new Button(SuggestBase) { text = "Подобрать основу", tooltip = "Найти текстуру 128×86 рядом с основой и картой, которая покрывает больше всего текселей этих кадров" };
            Add(_suggest);
            _layers = new VisualElement();
            Add(_layers);
            var add = new ObjectField("+ Одежда") { objectType = typeof(Texture2D), allowSceneObjects = false, tooltip = "Слой поверх основы, как у ArmorSystem: порядок сверху вниз" };
            add.RegisterValueChangedCallback(e =>
            {
                if (e.newValue is Texture2D t)
                    _session.AddLayer(t);
                add.SetValueWithoutNotify(null);
            });
            Add(add);
            Add(new Button(() =>
            {
                if (!_session.AnyLayerDirty || Discard("текстуры"))
                    _session.ReloadLayers();
            }) { text = "Перечитать текстуры", tooltip = "Если поменяла PNG снаружи" });

            Add(Header("Якоря"));
            Add(new AnchorsPanel(session, notify));

            Add(Header("Вид кадра"));
            _mode = new DropdownField("Показывать", ModeNames, 0);
            _mode.RegisterValueChangedCallback(_ => _session.SetViewMode((FrameViewMode)_mode.index));
            Add(_mode);
            _opacity = new Slider("Рисунок поверх", 0f, 1f) { value = _session.ReferenceOpacity, tooltip = "В режиме Референс: прозрачность результата поверх цветного рисунка (имя.ref.png рядом с кадром)" };
            _opacity.RegisterValueChangedCallback(e => _session.SetReferenceOpacity(e.newValue));
            Add(_opacity);
            var grid = new Toggle("Сетка") { value = _session.Grid };
            grid.RegisterValueChangedCallback(e => _session.SetGrid(e.newValue));
            Add(grid);

            Add(Header("Превью"));
            Add(new PreviewView(session));

            _session.Changed += OnChanged;
            Refresh();
        }

        private static bool Discard(string what) =>
            EditorUtility.DisplayDialog("Несохранённые правки", $"В «{what}» есть несохранённое рисование. Выбросить его?", "Выбросить", "Отмена");

        private void SuggestBase()
        {
            var best = _session.SuggestBase(out int covered, out int total);
            if (best == null)
            {
                _notify?.Invoke("Не нашла текстуру, которая покрывает тексели этих кадров");
                return;
            }
            if (_session.Layers.Count > 0 && _session.Layers[0].Texture == best)
            {
                _notify?.Invoke($"Текущая основа уже лучшая: {covered}/{total}");
                return;
            }
            if (!EditorUtility.DisplayDialog("Подобрать основу", $"{best.name} покрывает {covered} из {total} текселей. Поставить основой?", "Поставить", "Отмена"))
                return;
            if (_session.Layers.Count > 0 && _session.Layers[0].Dirty && !Discard(_session.LayerName(0)))
                return;
            _session.SetBase(best);
        }

        private void RefreshCoverage()
        {
            var (covered, total) = _session.BaseCoverage();
            bool show = total > 0 && covered < total * 0.9f;
            _coverage.text = show ? $"⚠ Основа покрывает {covered} из {total} текселей ({covered * 100 / total}%) — остальное будет розовым" : "";
            _coverage.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            _suggest.style.display = _session.Frames.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static Label Header(string text)
        {
            var l = new Label(text);
            l.AddToClassList("lut-header");
            return l;
        }

        private void OnChanged(LutChange change)
        {
            if ((change & (LutChange.Frames | LutChange.Layers | LutChange.View)) != 0)
                Refresh();
        }

        private void Refresh()
        {
            int refs = 0, weights = 0;
            foreach (var f in _session.Frames)
            {
                if (f.Reference != null)
                    refs++;
                if (f.HasWeightsFile)
                    weights++;
            }
            _source.text = _session.Frames.Count == 0
                ? "Перетащи клип, папку или спрайты в окно"
                : $"{_session.SourceName}: {_session.Frames.Count} кадр(ов), weights-файлов {weights}, референсов {refs}";

            _base.SetValueWithoutNotify(_session.Layers.Count > 0 ? _session.Layers[0].Texture : null);
            RefreshCoverage();
            _map.SetValueWithoutNotify(string.IsNullOrEmpty(_session.MapPath) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(_session.MapPath));
            _textureMode.SetValueWithoutNotify(TextureNames[(int)_session.TextureView]);

            _layers.Clear();
            for (int i = 1; i < _session.Layers.Count; i++)
            {
                int index = i;
                var layer = _session.Layers[i];
                var row = new VisualElement();
                row.AddToClassList("lut-row");
                var vis = new Toggle { value = layer.Visible, tooltip = "Показывать слой" };
                vis.RegisterValueChangedCallback(e => _session.SetLayerVisible(index, e.newValue));
                row.Add(vis);
                var name = new Label(layer.Texture != null ? layer.Texture.name : "—");
                name.AddToClassList("lut-grow");
                row.Add(name);
                row.Add(new Button(() =>
                {
                    if (!layer.Dirty || Discard(_session.LayerName(index)))
                        _session.RemoveLayer(index);
                }) { text = "×", tooltip = "Убрать слой" });
                _layers.Add(row);
            }

            _mode.SetValueWithoutNotify(ModeNames[(int)_session.ViewMode]);
            _opacity.SetEnabled(_session.ViewMode == FrameViewMode.Reference);
            _opacity.SetValueWithoutNotify(_session.ReferenceOpacity);
        }
    }
}
