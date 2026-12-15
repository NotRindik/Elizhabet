using System;
using System.Collections.Generic;
using System.Linq;
using Systems;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace LutEditor
{
    using Button = UnityEngine.UIElements.Button;

    public sealed class AnchorsPanel : VisualElement
    {
        private readonly LutSession _session;
        private readonly Action<string> _notify;
        private readonly ObjectField _asset;
        private readonly Toggle _placing;
        private readonly Toggle _show;
        private readonly DropdownField _newKey;
        private readonly Button _addKey;
        private readonly VisualElement _list;
        private readonly Label _hint;

        public AnchorsPanel(LutSession session, Action<string> notify)
        {
            _session = session;
            _notify = notify;

            _asset = new ObjectField("Набор") { objectType = typeof(ColorAnchors), allowSceneObjects = false, tooltip = "ColorAnchors: ключи ColorPositioning и порядок их точек. Его же читает Элиза" };
            _asset.RegisterValueChangedCallback(e => _session.SetAnchors(e.newValue as ColorAnchors));
            Add(_asset);

            Add(new Button(() =>
            {
                if (_session.CreateAnchorsFromPlayer(out var message) || !string.IsNullOrEmpty(message))
                    _notify?.Invoke(message);
            }) { text = "Создать из Элизы на сцене", tooltip = "Забрать точки из ColorPositioning у PlayerController, сохранить в ассет и подключить его к Элизе" });

            _show = new Toggle("Показывать") { value = _session.ShowAnchors };
            _show.RegisterValueChangedCallback(e => _session.SetShowAnchors(e.newValue));
            Add(_show);

            _placing = new Toggle("Ставить точки") { tooltip = "ЛКМ в кадре или по текстуре — добавить тексель в выбранный ключ (после выделенной точки), ПКМ — убрать" };
            _placing.RegisterValueChangedCallback(e => _session.SetAnchorPlacing(e.newValue));
            Add(_placing);

            var row = new VisualElement();
            row.AddToClassList("lut-row");
            _newKey = new DropdownField(new List<string>(), 0);
            _newKey.AddToClassList("lut-grow");
            row.Add(_newKey);
            _addKey = new Button(AddKey) { text = "+ ключ" };
            row.Add(_addKey);
            Add(row);

            _list = new VisualElement();
            Add(_list);

            _hint = new Label();
            _hint.AddToClassList("lut-dim");
            _hint.AddToClassList("lut-wrap");
            Add(_hint);

            _session.Changed += OnChanged;
            Refresh();
        }

        private void AddKey()
        {
            if (Enum.TryParse(_newKey.value, out ColorPosNameConst key))
                _session.AddAnchorGroup(key);
        }

        private void OnChanged(LutChange change)
        {
            if ((change & (LutChange.Anchors | LutChange.Frames | LutChange.Selection | LutChange.Pixels)) != 0)
                Refresh();
        }

        private static Button Small(string text, Action click, string tooltip = null)
        {
            var b = new Button(click) { text = text, tooltip = tooltip };
            b.style.minWidth = 22;
            b.style.paddingLeft = 2;
            b.style.paddingRight = 2;
            return b;
        }

        private static VisualElement Swatch(Color color)
        {
            var s = new VisualElement();
            s.style.width = 10;
            s.style.height = 10;
            s.style.marginRight = 4;
            s.style.alignSelf = Align.Center;
            s.style.backgroundColor = color;
            return s;
        }

        private void Refresh()
        {
            var anchors = _session.Anchors;
            _asset.SetValueWithoutNotify(anchors);
            _show.SetValueWithoutNotify(_session.ShowAnchors);
            _placing.SetValueWithoutNotify(_session.AnchorPlacing);
            _placing.SetEnabled(anchors != null);

            var free = Enum.GetValues(typeof(ColorPosNameConst)).Cast<ColorPosNameConst>()
                .Where(k => anchors == null || anchors.Find(k) == null)
                .Select(k => k.ToString()).ToList();
            _newKey.choices = free;
            _newKey.SetValueWithoutNotify(free.Count > 0 ? free[0] : "");
            _newKey.SetEnabled(anchors != null && free.Count > 0);
            _addKey.SetEnabled(anchors != null && free.Count > 0);

            _list.Clear();
            if (anchors == null)
            {
                _hint.text = "Укажи набор или создай его из Элизы";
                return;
            }

            var missing = new HashSet<ColorPosNameConst>();
            if (_session.Current != null)
                foreach (var (key, _, found) in _session.FrameAnchors(_session.Current))
                    if (found == 0)
                        missing.Add(key);

            for (int i = 0; i < anchors.groups.Count; i++)
            {
                int gi = i;
                var g = anchors.groups[i];
                bool selected = i == _session.AnchorGroup;
                var row = new VisualElement();
                row.AddToClassList("lut-row");
                row.Add(Swatch(LutSession.AnchorColor(g.key)));
                var name = new Label($"{g.key}  ({g.points.Count}){(missing.Contains(g.key) ? "  ⚠ нет в кадре" : "")}");
                name.AddToClassList("lut-grow");
                if (selected)
                    name.style.unityFontStyleAndWeight = FontStyle.Bold;
                name.RegisterCallback<PointerDownEvent>(_ => _session.SelectAnchorGroup(gi));
                row.Add(name);
                row.Add(Small("×", () => _session.RemoveAnchorGroup(gi), "Удалить ключ"));
                _list.Add(row);

                if (!selected)
                    continue;

                for (int p = 0; p < g.points.Count; p++)
                {
                    int pi = p;
                    var pt = g.points[p];
                    var prow = new VisualElement();
                    prow.AddToClassList("lut-row");
                    prow.style.paddingLeft = 16;
                    var label = new Label($"{p + 1}.  ({pt.x}, {pt.y}){(p == 0 ? "  начало" : p == g.points.Count - 1 ? "  конец" : "")}");
                    label.AddToClassList("lut-grow");
                    if (p == _session.AnchorPoint)
                        label.style.unityFontStyleAndWeight = FontStyle.Bold;
                    label.RegisterCallback<PointerDownEvent>(_ => _session.SelectAnchorPoint(pi));
                    prow.Add(label);
                    prow.Add(Small("↑", () => _session.MoveAnchorPoint(pi, -1), "Раньше"));
                    prow.Add(Small("↓", () => _session.MoveAnchorPoint(pi, 1), "Позже"));
                    prow.Add(Small("×", () => _session.RemoveAnchorPoint(pi), "Убрать точку"));
                    _list.Add(prow);
                }
                if (g.points.Count > 1)
                {
                    var rev = new Button(_session.ReverseAnchorPoints) { text = "Развернуть порядок" };
                    rev.style.marginLeft = 16;
                    _list.Add(rev);
                }
            }

            _hint.text = (_session.AnchorsDirty ? "Есть несохранённые правки (Ctrl+S). " : "")
                         + "Порядок важен: направление ключа считается от первой точки к последней. Новая точка встаёт после выделенной.";
        }
    }
}
