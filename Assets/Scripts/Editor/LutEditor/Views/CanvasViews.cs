using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace LutEditor
{
    public sealed class FrameCanvas : VisualElement
    {
        private readonly LutSession _session;
        private readonly PixelView _view;
        private readonly Label _title;
        private readonly List<Vector2Int> _usage = new();
        private readonly List<(Vector2Int, Color)> _xMarks = new();
        private readonly List<Vector2Int> _path = new();
        private Vector2Int? _selStart;
        private Vector2Int _selEnd;
        private SelectOp _selOp;
        private Vector2Int? _moveStart;
        private Vector2Int _moveOrigin;
        private bool _pendingLift;

        private enum TDrag
        {
            None,
            Move,
            Rotate,
            Scale,
            Pivot
        }

        private static readonly Vector2[] HandleUv =
        {
            new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f),
            new(0.5f, 0f), new(1f, 0.5f), new(0.5f, 1f), new(0f, 0.5f)
        };

        private TDrag _tDrag;
        private Vector2 _tStart;
        private float _tStartAngle;
        private Vector2 _tStartScale;
        private Vector2 _tStartOffset;
        private Vector2 _tHandleUv;
        private Vector2 _tAnchorSrc;
        private Vector2 _tAnchorWorld;
        private Vector2 _tHandleSrc;

        public PixelView View => _view;

        public FrameCanvas(LutSession session)
        {
            _session = session;
            AddToClassList("lut-pane");
            _title = new Label();
            _title.AddToClassList("lut-pane__title");
            Add(_title);
            _view = new PixelView(true);
            _view.AddToClassList("lut-grow");
            _view.Hovered += OnHovered;
            _view.Pressed += OnPressed;
            _view.Dragged += OnDragged;
            _view.Released += OnReleased;
            _view.PressInterceptor = InterceptTransform;
            _view.DraggedPrecise += OnTransformDrag;
            _view.ReleasedPrecise += () => _tDrag = TDrag.None;
            Add(_view);
            _session.Changed += OnChanged;
            Refresh();
        }

        private void OnHovered(Vector2Int? p)
        {
            _session.SetHoverFramePixel(p);
            if (_session.Tool == LutTool.Stamp && !_session.StampOrigin.HasValue)
                _session.SetStampHover(p);
        }

        private void OnPressed(Vector2Int p, int button)
        {
            _session.ClearFocus();
            if (_session.AnchorPlacing)
            {
                if (_session.FrameTexel(p, out var texel))
                {
                    if (button == 1)
                        _session.RemoveAnchorTexel(texel);
                    else if (button == 0)
                        _session.AddAnchorTexel(texel);
                }
                return;
            }
            if (button == 1)
            {
                _session.PickFramePixel(p);
                return;
            }
            if (_session.IsSelectTool && !_session.PaintTexture)
                BeginSelect(p);
            else if (_session.Tool == LutTool.Stamp)
                _session.PlaceStamp(p);
            else if (_session.Tool == LutTool.Fill)
                _session.Fill(p, true);
            else
                _session.BeginStroke(p);
        }

        private static RectInt Span(Vector2Int a, Vector2Int b)
        {
            var min = Vector2Int.Min(a, b);
            var max = Vector2Int.Max(a, b);
            return new RectInt(min, max - min + Vector2Int.one);
        }

        private static bool InsideQuad(Vector2[] q, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = q.Length - 1; i < q.Length; j = i++)
                if ((q[i].y > p.y) != (q[j].y > p.y) && p.x < (q[j].x - q[i].x) * (p.y - q[i].y) / (q[j].y - q[i].y) + q[i].x)
                    inside = !inside;
            return inside;
        }

        private bool InterceptTransform(Vector2 pos, int button)
        {
            if (!_session.TransformActive || button != 0)
                return false;
            var corners = _session.TransformCorners();
            float r = _view.HandleRadius;
            _tStart = pos;
            _tStartAngle = _session.TAngle;
            _tStartScale = _session.TScale;
            _tStartOffset = _session.TOffset;

            if ((pos - _session.PivotWorld).magnitude <= r)
            {
                _tDrag = TDrag.Pivot;
                return true;
            }
            foreach (var uv in HandleUv)
            {
                var world = _session.MapForward(_session.SourcePoint(uv.x, uv.y));
                if ((pos - world).magnitude > r)
                    continue;
                _tDrag = TDrag.Scale;
                _tHandleUv = uv;
                _tHandleSrc = _session.SourcePoint(uv.x, uv.y);
                _tAnchorSrc = _session.SourcePoint(1f - uv.x, 1f - uv.y);
                _tAnchorWorld = _session.MapForward(_tAnchorSrc);
                return true;
            }
            if (InsideQuad(corners, pos))
            {
                _tDrag = TDrag.Move;
                return true;
            }
            foreach (var c in corners)
            {
                if ((pos - c).magnitude > r * 4f)
                    continue;
                _tDrag = TDrag.Rotate;
                return true;
            }
            _session.CommitPaste();
            return false;
        }

        private void OnTransformDrag(Vector2 pos)
        {
            bool shift = (_view.Modifiers & EventModifiers.Shift) != 0;
            switch (_tDrag)
            {
                case TDrag.Move:
                {
                    var d = pos - _tStart;
                    _session.SetTransform(_tStartAngle, _tStartScale, _tStartOffset + new Vector2(Mathf.Round(d.x), Mathf.Round(d.y)));
                    break;
                }
                case TDrag.Rotate:
                {
                    var pivot = _session.PivotWorld;
                    var a0 = _tStart - pivot;
                    var a1 = pos - pivot;
                    float delta = Mathf.DeltaAngle(Mathf.Atan2(a0.y, a0.x) * Mathf.Rad2Deg, Mathf.Atan2(a1.y, a1.x) * Mathf.Rad2Deg);
                    float angle = _tStartAngle + delta;
                    if (shift)
                        angle = Mathf.Round(angle / 15f) * 15f;
                    _session.SetTransform(angle, _tStartScale, _tStartOffset);
                    break;
                }
                case TDrag.Scale:
                {
                    var v = LutSession.Rotate(pos - _tAnchorWorld, -_tStartAngle);
                    var d = _tHandleSrc - _tAnchorSrc;
                    float sx = _tHandleUv.x != 0.5f && Mathf.Abs(d.x) > 1e-4f ? v.x / d.x : _tStartScale.x;
                    float sy = _tHandleUv.y != 0.5f && Mathf.Abs(d.y) > 1e-4f ? v.y / d.y : _tStartScale.y;
                    if (shift)
                    {
                        float fx = sx / _tStartScale.x, fy = sy / _tStartScale.y;
                        float f = _tHandleUv.x == 0.5f ? fy : _tHandleUv.y == 0.5f ? fx : (fx + fy) * 0.5f;
                        sx = _tStartScale.x * f;
                        sy = _tStartScale.y * f;
                    }
                    var scale = new Vector2(sx, sy);
                    _session.SetTransform(_tStartAngle, scale, _session.OffsetKeeping(_tAnchorSrc, _tAnchorWorld, _tStartAngle, scale));
                    break;
                }
                case TDrag.Pivot:
                    _session.SetPivotWorld(pos);
                    break;
            }
        }

        private void BeginSelect(Vector2Int p)
        {
            if (_session.Floating != null)
            {
                if (_session.FloatingAt(p))
                {
                    _moveStart = p;
                    _moveOrigin = _session.FloatOrigin;
                    return;
                }
                _session.CommitPaste();
            }
            var mods = _view.Modifiers;
            _selOp = (mods & EventModifiers.Shift) != 0 ? SelectOp.Add
                : (mods & (EventModifiers.Control | EventModifiers.Command)) != 0 ? SelectOp.Subtract
                : SelectOp.Replace;
            if (_selOp == SelectOp.Replace && _session.SelectedAt(p.x, p.y))
            {
                _pendingLift = true;
                _moveStart = p;
                return;
            }
            _selStart = p;
            _selEnd = p;
            _path.Clear();
            _path.Add(p);
            if (_session.Tool == LutTool.Select)
                _view.SetSelection(Span(p, p));
            else
                _view.SetPath(_path);
        }

        private void OnDragged(Vector2Int p)
        {
            if (_moveStart.HasValue)
            {
                if (_pendingLift)
                {
                    if (p == _moveStart.Value)
                        return;
                    _pendingLift = false;
                    if (!_session.Lift())
                    {
                        _moveStart = null;
                        return;
                    }
                    _moveOrigin = _session.FloatOrigin;
                }
                _session.SetFloatOrigin(_moveOrigin + p - _moveStart.Value);
                return;
            }
            if (_selStart.HasValue)
            {
                _selEnd = p;
                if (_session.Tool == LutTool.Select)
                    _view.SetSelection(Span(_selStart.Value, p));
                else if (_path[^1] != p)
                {
                    _path.Add(p);
                    _view.SetPath(_path);
                }
                return;
            }
            _session.ContinueStroke(p);
        }

        private void OnReleased()
        {
            if (_moveStart.HasValue)
            {
                if (_pendingLift)
                    _session.Deselect();
                _pendingLift = false;
                _moveStart = null;
                return;
            }
            if (_selStart.HasValue)
            {
                var start = _selStart.Value;
                _selStart = null;
                _view.SetSelection(null);
                _view.SetPath(null);
                if (_session.Tool == LutTool.Select)
                {
                    if (start == _selEnd && _selOp == SelectOp.Replace)
                        _session.Deselect();
                    else
                        _session.SelectRect(Span(start, _selEnd), _selOp);
                }
                else if (_path.Count < 3 && _selOp == SelectOp.Replace)
                    _session.Deselect();
                else
                    _session.SelectLasso(_path, _selOp);
                return;
            }
            _session.EndStroke();
        }

        private void OnChanged(LutChange change)
        {
            if ((change & (LutChange.Frames | LutChange.Selection | LutChange.Pixels | LutChange.Layers | LutChange.View | LutChange.Anchors)) != 0)
                Refresh();
            if ((change & (LutChange.Focus | LutChange.Selection)) != 0)
            {
                if (_session.FocusPixel.HasValue)
                    _view.CenterOn(_session.FocusPixel.Value);
                _view.SetCross(_session.FocusPixel);
            }
            if ((change & (LutChange.Tool | LutChange.Selection | LutChange.Pixels | LutChange.Frames)) != 0)
            {
                _view.SetOutline(_session.PaintTexture ? null : _session.Edges);
                _view.SetTransformBox(_session.TransformActive ? _session.TransformCorners() : null, _session.PivotWorld);
            }
            if ((change & (LutChange.Hover | LutChange.Selection | LutChange.Pixels)) != 0)
                RefreshMarks();
            if ((change & (LutChange.Tool | LutChange.View | LutChange.Selection | LutChange.Layers)) != 0)
                RefreshGhost();
        }

        private void AddOnion(LutFrame other, Color tint)
        {
            var tex = _session.ViewMode == FrameViewMode.Reference ? other.ResultTexture : FrameTexture(other);
            if (tex != null && tex.width == _session.Current.Uv.Width && tex.height == _session.Current.Uv.Height)
                _view.AddLayer(tex, tint);
        }

        private Texture2D FrameTexture(LutFrame f) => _session.ViewMode switch
        {
            FrameViewMode.Uv => f.UvTexture,
            FrameViewMode.Weights => f.WeightsTexture,
            _ => f.ResultTexture
        };

        private void Refresh()
        {
            var f = _session.Current;
            _view.ClearLayers();
            _view.ShowGrid = _session.Grid;
            if (f == null)
            {
                _title.text = "Кадр";
                _view.SetXMarks(null);
                _view.SetAnchors(null);
                _view.SetImage(0, 0);
                return;
            }
            _view.SetImage(f.Uv.Width, f.Uv.Height);

            var pinned = _session.PinnedResult;
            if (pinned != null && pinned.width == f.Uv.Width && pinned.height == f.Uv.Height)
                _view.AddLayer(pinned, new Color(0.55f, 0.75f, 1f, 0.4f));
            if (_session.Onion && _session.Selected > 0)
                AddOnion(_session.Frames[_session.Selected - 1], new Color(1f, 0.5f, 0.5f, 0.35f));
            if (_session.OnionNext && _session.Selected < _session.Frames.Count - 1)
                AddOnion(_session.Frames[_session.Selected + 1], new Color(0.5f, 1f, 0.6f, 0.35f));

            string note = "";
            if (_session.ViewMode == FrameViewMode.Reference)
            {
                if (f.ReferenceTexture != null)
                {
                    _view.AddLayer(f.ReferenceTexture);
                    _view.AddLayer(f.ResultTexture, _session.ReferenceOpacity);
                }
                else
                {
                    _view.AddLayer(f.ResultTexture);
                    note = "  (нет .ref.png)";
                }
            }
            else
            {
                _view.AddLayer(FrameTexture(f));
                if (_session.ViewMode == FrameViewMode.Weights && !f.HasWeightsFile)
                    note = "  (weights-файла нет, собрано из UV)";
            }

            if (_session.ShowProblems && _session.ViewMode != FrameViewMode.Uv)
            {
                _xMarks.Clear();
                foreach (var (pixel, unmapped) in f.Problems)
                    _xMarks.Add((pixel, unmapped ? Color.white : Color.cyan));
                _view.SetXMarks(_xMarks);
            }
            else
                _view.SetXMarks(null);

            var problems = new List<string>();
            if (f.Unmapped > 0)
                problems.Add($"не из карты {f.Unmapped}");
            if (f.Mismatch > 0)
                problems.Add($"≠ UV {f.Mismatch}");
            if (f.MissingTexels > 0)
                problems.Add($"пустых текселей {f.MissingTexels}");
            var missing = RefreshAnchors(f);
            if (missing.Count > 0)
                problems.Add("нет якорей: " + string.Join(", ", missing));
            string dirty = f.Dirty ? " *" : "";
            string issues = problems.Count > 0 ? "   ⚠ " + string.Join(", ", problems) : "";
            _title.text = $"Кадр {_session.Selected + 1}/{_session.Frames.Count}: {f.Name}{dirty}{note}{issues}";
        }

        private List<string> RefreshAnchors(LutFrame f)
        {
            var missing = new List<string>();
            if (!_session.AnchorsVisible)
            {
                _view.SetAnchors(null);
                return missing;
            }
            var tracks = new List<PixelView.AnchorTrack>();
            var anchors = _session.FrameAnchors(f);
            for (int i = 0; i < anchors.Count; i++)
            {
                var (key, pixels, found) = anchors[i];
                bool selected = i == _session.AnchorGroup;
                if (found == 0)
                    missing.Add(key.ToString());
                tracks.Add(new PixelView.AnchorTrack(pixels, LutSession.AnchorColor(key), selected, selected ? _session.AnchorPoint : -1));
            }
            _view.SetAnchors(tracks);
            return missing;
        }

        private void RefreshMarks()
        {
            var texel = _session.HoverTexel;
            if (texel.HasValue && !_session.HoverFramePixel.HasValue)
            {
                _session.CollectUsage(_session.Current, texel.Value, _usage);
                _view.SetMarks(_usage, new Color(1f, 0.85f, 0.2f));
            }
            else
                _view.SetMarks(null, default);
        }

        private void RefreshGhost()
        {
            if (_session.Floating != null && !_session.PaintTexture)
            {
                var ftex = _session.ViewMode == FrameViewMode.Weights || _session.ViewMode == FrameViewMode.Uv
                    ? _session.FloatWeightsTexture
                    : _session.FloatResultTexture;
                var fsize = new Vector2Int(_session.Floating.Width, _session.Floating.Height);
                _view.SetGhost(ftex, new RectInt(_session.FloatOrigin, fsize), 0.95f);
                return;
            }
            if (_session.Tool != LutTool.Stamp || _session.StampWeights == null)
            {
                _view.ClearGhost();
                return;
            }
            var origin = _session.StampOrigin ?? _session.StampHover;
            if (!origin.HasValue)
            {
                _view.ClearGhost();
                return;
            }
            var tex = _session.ViewMode == FrameViewMode.Weights || _session.ViewMode == FrameViewMode.Uv
                ? _session.StampWeightsTexture
                : _session.StampResultTexture;
            var size = new Vector2Int(_session.StampWeights.Width, _session.StampWeights.Height);
            _view.SetGhost(tex, new RectInt(origin.Value, size), _session.StampOrigin.HasValue ? 0.95f : 0.5f);
        }
    }

    public sealed class TextureCanvas : VisualElement
    {
        private readonly LutSession _session;
        private readonly PixelView _view;
        private readonly Label _title;
        private Vector2Int? _selectStart;
        private string _baseTitle = "";
        private Vector2Int _selEnd;
        private SelectOp _mapOp;
        private readonly List<Vector2Int> _mapPath = new();

        private bool MapSelecting => _session.MapEdit && _session.TextureView == TextureViewMode.Map && _session.IsSelectTool;

        public PixelView View => _view;

        public TextureCanvas(LutSession session)
        {
            _session = session;
            AddToClassList("lut-pane");
            _title = new Label("Текстура");
            _title.AddToClassList("lut-pane__title");
            Add(_title);
            _view = new PixelView(true);
            _view.AddToClassList("lut-grow");
            _view.Hovered += p => _session.SetHoverTexel(p);
            _view.Pressed += OnPressed;
            _view.Dragged += OnDragged;
            _view.Released += OnReleased;
            Add(_view);
            _session.Changed += OnChanged;
            Refresh();
        }

        private static RectInt Span(Vector2Int a, Vector2Int b)
        {
            var min = Vector2Int.Min(a, b);
            var max = Vector2Int.Max(a, b);
            return new RectInt(min, max - min + Vector2Int.one);
        }

        private void OnPressed(Vector2Int p, int button)
        {
            if (_session.AnchorPlacing)
            {
                if (button == 1)
                    _session.RemoveAnchorTexel(p);
                else if (button == 0)
                    _session.AddAnchorTexel(p);
                return;
            }
            if (_session.PaintTexture)
            {
                if (button == 1)
                    _session.PickTextureColor(p);
                else if (_session.Tool == LutTool.Fill)
                    _session.Fill(p, false);
                else
                    _session.BeginTextureStroke(p);
                return;
            }
            if (button == 0 && (_session.Tool == LutTool.Stamp || _session.IsSelectTool))
            {
                _selectStart = p;
                _selEnd = p;
                var mods = _view.Modifiers;
                _mapOp = (mods & EventModifiers.Shift) != 0 ? SelectOp.Add
                    : (mods & (EventModifiers.Control | EventModifiers.Command)) != 0 ? SelectOp.Subtract
                    : SelectOp.Replace;
                _mapPath.Clear();
                _mapPath.Add(p);
                if (MapSelecting && _session.Tool == LutTool.Lasso)
                    _view.SetPath(_mapPath);
                else
                    _view.SetSelection(Span(p, p));
                return;
            }
            _session.PickTexel(p);
            if (_session.Tool == LutTool.Eraser)
                _session.SetTool(LutTool.Pencil);
        }

        private void OnDragged(Vector2Int p)
        {
            if (_selectStart.HasValue)
            {
                _selEnd = p;
                if (MapSelecting && _session.Tool == LutTool.Lasso)
                {
                    if (_mapPath[^1] != p)
                    {
                        _mapPath.Add(p);
                        _view.SetPath(_mapPath);
                    }
                }
                else
                    _view.SetSelection(Span(_selectStart.Value, p));
            }
            else
                _session.ContinueTextureStroke(p);
        }

        private void OnReleased()
        {
            if (!_selectStart.HasValue)
            {
                _session.EndTextureStroke();
                return;
            }
            var start = _selectStart.Value;
            var rect = Span(start, _selEnd);
            _selectStart = null;
            if (MapSelecting)
            {
                _view.SetSelection(null);
                _view.SetPath(null);
                bool click = start == _selEnd && (_session.Tool == LutTool.Select || _mapPath.Count < 3);
                if (click && _mapOp == SelectOp.Replace)
                    _session.ClearMapSelection();
                else if (_session.Tool == LutTool.Lasso)
                    _session.SelectMapLasso(_mapPath, _mapOp);
                else
                    _session.SelectMapRect(rect, _mapOp);
                return;
            }
            if (_session.IsSelectTool)
                _session.SetMapRect(rect.width * rect.height > 1 ? rect : null);
            else
                _session.SetStampRect(rect);
        }

        private void OnChanged(LutChange change)
        {
            if ((change & (LutChange.Layers | LutChange.Pixels | LutChange.View | LutChange.Frames | LutChange.Tool | LutChange.Selection)) != 0)
                Refresh();
            if ((change & (LutChange.Anchors | LutChange.Layers | LutChange.View | LutChange.Frames)) != 0)
                RefreshAnchors();
            if ((change & (LutChange.Tool | LutChange.Selection | LutChange.Pixels | LutChange.Frames | LutChange.View)) != 0)
                _view.SetOutline(_session.MapEdit && _session.TextureView == TextureViewMode.Map ? _session.MapSelEdges : _session.TexelEdges);
            if ((change & LutChange.Hover) != 0)
            {
                _view.SetCross(_session.HoverFramePixel.HasValue ? _session.HoverTexel : null);
                _view.SetHint(_session.PartEdges);
                RefreshTitle();
            }
            if ((change & (LutChange.Tool | LutChange.View)) != 0)
                RefreshTool();
        }

        private void RefreshTool()
        {
            if (!_selectStart.HasValue)
                _view.SetSelection(_session.Tool == LutTool.Stamp ? _session.StampRect : _session.IsSelectTool && !MapSelecting ? _session.MapRect : null);
            _view.SetHint(_session.PartEdges);
            var marks = !_session.PaintTexture && _session.Tool == LutTool.Pencil && _session.BrushTexel(out var t) ? new[] { t } : null;
            _view.SetMarks(marks, Color.white);
        }

        private void Refresh()
        {
            _view.ClearLayers();
            _view.ShowGrid = _session.Grid;
            RefreshTool();
            if (_session.TextureView == TextureViewMode.Map)
            {
                var map = _session.Map;
                if (map == null)
                {
                    _baseTitle = "";
                    _title.text = "Карта: не найдена, укажи слева";
                    _view.SetImage(0, 0);
                    return;
                }
                _view.SetImage(map.Width, map.Height);
                _view.AddLayer(_session.MapTexture);
                AddOverlays();
                if (_session.MapEdit && _session.MapPreviewTexture != null)
                    _view.AddLayer(_session.MapPreviewTexture);
                _baseTitle = $"Карта {map.Width}×{map.Height}: {System.IO.Path.GetFileName(_session.MapPath)}{(_session.MapDirty ? " *" : "")}{(_session.MapEdit ? "  [правка карты]" : "")}{ClothNote()}";
                RefreshTitle();
                return;
            }
            var c = _session.Composite;
            if (c == null)
            {
                _baseTitle = "";
                _title.text = "Текстура: выбери основу слева";
                _view.SetImage(0, 0);
                return;
            }
            _view.SetImage(c.Width, c.Height);
            _view.AddLayer(_session.CompositeTexture);
            AddOverlays();
            int layers = 0;
            foreach (var l in _session.Layers)
                if (l.Visible)
                    layers++;
            _baseTitle = $"Текстура {c.Width}×{c.Height}, слоёв {layers}, рисую в: {_session.LayerName(_session.ActiveLayer)}{ClothNote()}";
            RefreshTitle();
        }

        private void RefreshAnchors()
        {
            if (!_session.AnchorsVisible)
            {
                _view.SetAnchors(null);
                return;
            }
            var tracks = new List<PixelView.AnchorTrack>();
            var groups = _session.Anchors.groups;
            for (int i = 0; i < groups.Count; i++)
            {
                bool selected = i == _session.AnchorGroup;
                tracks.Add(new PixelView.AnchorTrack(new List<Vector2Int>(groups[i].points), LutSession.AnchorColor(groups[i].key), selected, selected ? _session.AnchorPoint : -1));
            }
            _view.SetAnchors(tracks);
        }

        private void RefreshTitle()
        {
            if (string.IsNullOrEmpty(_baseTitle))
                return;
            int part = _session.HoverPart;
            _title.text = part >= 0 ? $"{_baseTitle}  | часть: {_session.Parts[part].name}" : _baseTitle;
        }

        private void AddOverlays()
        {
            if (_session.DimUnused && _session.UnusedTexture != null)
                _view.AddLayer(_session.UnusedTexture);
            if (_session.ShowCloth && _session.ClothTexture != null)
                _view.AddLayer(_session.ClothTexture, 0.65f);
        }

        private string ClothNote() =>
            (_session.ShowCloth ? $"  | только в одежде: {_session.ClothOnlyCount}" : "")
            + (_session.SelectedTexelCount > 0 ? $"  | выделено текселей: {_session.SelectedTexelCount}" : "");
    }
}
