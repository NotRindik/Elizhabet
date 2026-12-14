using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace LutEditor
{
    public sealed class FrameStrip : VisualElement
    {
        private const float ThumbZoom = 2f;

        private readonly LutSession _session;
        private readonly ScrollView _scroll;
        private readonly List<(VisualElement cell, PixelView view, Label count)> _cells = new();
        private readonly List<Label> _labels = new();
        private readonly List<Vector2Int> _usage = new();

        public FrameStrip(LutSession session)
        {
            _session = session;
            AddToClassList("lut-strip");
            _scroll = new ScrollView(ScrollViewMode.Horizontal);
            _scroll.AddToClassList("lut-strip__scroll");
            Add(_scroll);
            _session.Changed += OnChanged;
            Rebuild();
        }

        private void OnChanged(LutChange change)
        {
            if ((change & LutChange.Frames) != 0)
            {
                Rebuild();
                return;
            }
            if ((change & (LutChange.Pixels | LutChange.Layers)) != 0)
                RefreshImages();
            if ((change & LutChange.Selection) != 0)
                RefreshSelection();
            if ((change & (LutChange.Hover | LutChange.Pixels)) != 0)
                RefreshUsage();
        }

        private void Rebuild()
        {
            _scroll.Clear();
            _cells.Clear();
            _labels.Clear();
            for (int i = 0; i < _session.Frames.Count; i++)
            {
                int index = i;
                var frame = _session.Frames[i];
                var cell = new VisualElement();
                cell.AddToClassList("lut-strip__cell");
                var view = new PixelView(false) { ShowGrid = false };
                view.pickingMode = PickingMode.Ignore;
                view.SetImage(frame.Uv.Width, frame.Uv.Height);
                view.SetFixedZoom(ThumbZoom);
                cell.Add(view);
                var label = new Label($"{i + 1}{(frame.Dirty ? "*" : "")}");
                label.AddToClassList("lut-strip__label");
                cell.Add(label);
                _labels.Add(label);
                var count = new Label();
                count.AddToClassList("lut-strip__count");
                cell.Add(count);
                cell.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button == 0)
                        _session.Select(index);
                });
                cell.tooltip = frame.Name;
                _scroll.Add(cell);
                _cells.Add((cell, view, count));
            }
            RefreshImages();
            RefreshSelection();
            RefreshUsage();
        }

        private void RefreshImages()
        {
            for (int i = 0; i < _cells.Count; i++)
            {
                _labels[i].text = $"{i + 1}{(_session.Frames[i].Dirty ? "*" : "")}";
                var view = _cells[i].view;
                view.ClearLayers();
                view.AddLayer(_session.Frames[i].ResultTexture);
            }
        }

        private void RefreshSelection()
        {
            for (int i = 0; i < _cells.Count; i++)
                _cells[i].cell.EnableInClassList("lut-strip__cell--selected", i == _session.Selected);
            if (_session.Selected >= 0 && _session.Selected < _cells.Count)
                _scroll.ScrollTo(_cells[_session.Selected].cell);
        }

        private void RefreshUsage()
        {
            var texel = _session.HoverTexel;
            for (int i = 0; i < _cells.Count; i++)
            {
                var (_, view, count) = _cells[i];
                if (texel.HasValue)
                {
                    _session.CollectUsage(_session.Frames[i], texel.Value, _usage);
                    view.SetMarks(_usage, new Color(1f, 0.85f, 0.2f));
                    count.text = _usage.Count > 0 ? _usage.Count.ToString() : "";
                }
                else
                {
                    view.SetMarks(null, default);
                    count.text = "";
                }
            }
        }
    }
}
