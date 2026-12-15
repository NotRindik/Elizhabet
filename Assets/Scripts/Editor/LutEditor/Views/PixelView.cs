using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace LutEditor
{
    public sealed class PixelView : VisualElement
    {
        private readonly struct Layer
        {
            public readonly Texture2D Texture;
            public readonly Color Tint;

            public Layer(Texture2D texture, Color tint)
            {
                Texture = texture;
                Tint = tint;
            }
        }

        private readonly List<Layer> _layers = new();
        private readonly List<(Vector2Int pixel, Color color)> _marks = new();
        private readonly List<(Vector2Int pixel, Color color)> _xMarks = new();
        private readonly List<AnchorTrack> _anchors = new();
        private readonly List<(Vector2Int a, Vector2Int b)> _outline = new();
        private readonly List<Vector2Int> _path = new();
        private readonly List<(Vector2Int a, Vector2Int b)> _hint = new();
        private readonly bool _interactive;
        private readonly VisualElement _overlay;

        private int _width;
        private int _height;
        private float _zoom = 8f;
        private Vector2 _offset;
        private bool _fitted;
        private bool _panning;
        private Vector2 _panStart;
        private Vector2 _offsetStart;
        private Vector2Int? _hover;
        private Vector2Int? _cross;
        private int _dragButton = -1;
        private Texture2D _ghost;
        private RectInt _ghostRect;
        private float _ghostOpacity;
        private RectInt? _selection;

        public bool ShowGrid = true;
        public bool FlipX;

        public event Action<Vector2Int?> Hovered;
        public event Action<Vector2Int, int> Pressed;
        public event Action<Vector2Int> Dragged;
        public event Action Released;
        public Func<Vector2, int, bool> PressInterceptor;
        public event Action<Vector2> DraggedPrecise;
        public event Action ReleasedPrecise;

        private bool _precise;
        private Vector2[] _box;
        private Vector2 _boxPivot;

        public float Zoom => _zoom;
        public EventModifiers Modifiers { get; private set; }

        public PixelView(bool interactive)
        {
            _interactive = interactive;
            AddToClassList("lut-pixelview");
            generateVisualContent += Draw;
            pickingMode = PickingMode.Position;
            _overlay = new VisualElement { pickingMode = PickingMode.Ignore };
            _overlay.style.position = Position.Absolute;
            _overlay.style.left = 0;
            _overlay.style.top = 0;
            _overlay.style.right = 0;
            _overlay.style.bottom = 0;
            _overlay.generateVisualContent += DrawOverlay;
            Add(_overlay);

            if (!interactive)
                return;

            focusable = true;
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<PointerLeaveEvent>(_ => SetHover(null));
            RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (!_fitted)
                    Fit();
            });
        }

        public void SetImage(int width, int height)
        {
            bool sizeChanged = width != _width || height != _height;
            _width = width;
            _height = height;
            if (sizeChanged)
                _fitted = false;
            if (!_fitted && _interactive)
                Fit();
            RepaintAll();
        }

        public void ClearLayers()
        {
            _layers.Clear();
            RepaintAll();
        }

        public void AddLayer(Texture2D texture, float opacity = 1f) => AddLayer(texture, new Color(1f, 1f, 1f, opacity));

        public void AddLayer(Texture2D texture, Color tint)
        {
            if (texture != null && tint.a > 0f)
                _layers.Add(new Layer(texture, tint));
            RepaintAll();
        }

        public void SetHint(IEnumerable<(Vector2Int a, Vector2Int b)> edges)
        {
            _hint.Clear();
            if (edges != null)
                _hint.AddRange(edges);
            _overlay.MarkDirtyRepaint();
        }

        public void CenterOn(Vector2Int pixel)
        {
            var size = contentRect.size;
            if (_width <= 0 || size.x < 4f)
                return;
            float px = (FlipX ? _width - 1 - pixel.x : pixel.x) + 0.5f;
            float py = _height - pixel.y - 0.5f;
            _offset = new Vector2(Mathf.Round(size.x * 0.5f - px * _zoom), Mathf.Round(size.y * 0.5f - py * _zoom));
            RepaintAll();
        }

        public void SetMarks(IEnumerable<Vector2Int> pixels, Color color)
        {
            _marks.Clear();
            if (pixels != null)
                foreach (var p in pixels)
                    _marks.Add((p, color));
            _overlay.MarkDirtyRepaint();
        }

        public readonly struct AnchorTrack
        {
            public readonly List<Vector2Int> Pixels;
            public readonly Color Color;
            public readonly bool Selected;
            public readonly int Highlight;

            public AnchorTrack(List<Vector2Int> pixels, Color color, bool selected, int highlight)
            {
                Pixels = pixels;
                Color = color;
                Selected = selected;
                Highlight = highlight;
            }
        }

        public void SetAnchors(IEnumerable<AnchorTrack> tracks)
        {
            _anchors.Clear();
            if (tracks != null)
                _anchors.AddRange(tracks);
            _overlay.MarkDirtyRepaint();
        }

        private void DrawAnchors(Painter2D p)
        {
            foreach (var track in _anchors)
            {
                if (!track.Selected)
                    DrawTrack(p, track);
            }
            foreach (var track in _anchors)
            {
                if (track.Selected)
                    DrawTrack(p, track);
            }
        }

        private void DrawTrack(Painter2D p, AnchorTrack track)
        {
            var color = track.Selected ? track.Color : new Color(track.Color.r, track.Color.g, track.Color.b, 0.55f);
            float width = track.Selected ? Mathf.Clamp(_zoom * 0.2f, 1.5f, 3f) : Mathf.Clamp(_zoom * 0.1f, 1f, 2f);

            p.strokeColor = color;
            p.lineWidth = width;
            p.BeginPath();
            bool open = false;
            foreach (var px in track.Pixels)
            {
                if (px.x < 0)
                    continue;
                var c = PixelRect(px.x, px.y).center;
                if (!open)
                    p.MoveTo(c);
                else
                    p.LineTo(c);
                open = true;
            }
            if (open)
                p.Stroke();

            bool first = true;
            for (int i = 0; i < track.Pixels.Count; i++)
            {
                var px = track.Pixels[i];
                if (px.x < 0)
                    continue;
                var r = PixelRect(px.x, px.y);
                if (first)
                {
                    float inset = r.width * 0.25f;
                    FillRect(p, new Rect(r.x + inset, r.y + inset, r.width - inset * 2f, r.height - inset * 2f), color);
                    first = false;
                }
                StrokeRect(p, r, color, width);
                if (track.Selected || _zoom >= 16f)
                    DrawNumber(p, r, i + 1, track.Selected ? Color.white : color);
                if (track.Selected && i == track.Highlight)
                {
                    float grow = Mathf.Max(2f, _zoom * 0.25f);
                    StrokeRect(p, new Rect(r.x - grow, r.y - grow, r.width + grow * 2f, r.height + grow * 2f), Color.white, 2f);
                }
            }
        }

        private static readonly int[] Segments = { 0b1111110, 0b0110000, 0b1101101, 0b1111001, 0b0110011, 0b1011011, 0b1011111, 0b1110000, 0b1111111, 0b1111011 };

        private void DrawNumber(Painter2D p, Rect cell, int number, Color color)
        {
            var text = number.ToString();
            float h = Mathf.Clamp(_zoom * 0.7f, 7f, 14f);
            float w = h * 0.5f;
            float gap = h * 0.25f;
            var origin = new Vector2(cell.xMax + 1f, cell.yMin - h * 0.6f);
            for (int pass = 0; pass < 2; pass++)
            {
                p.strokeColor = pass == 0 ? new Color(0f, 0f, 0f, 0.85f) : color;
                p.lineWidth = pass == 0 ? 3.5f : 1.5f;
                p.lineCap = LineCap.Round;
                p.BeginPath();
                for (int d = 0; d < text.Length; d++)
                {
                    var o = origin + new Vector2(d * (w + gap), 0f);
                    int mask = Segments[text[d] - '0'];
                    var tl = o;
                    var tr = o + new Vector2(w, 0f);
                    var ml = o + new Vector2(0f, h * 0.5f);
                    var mr = o + new Vector2(w, h * 0.5f);
                    var bl = o + new Vector2(0f, h);
                    var br = o + new Vector2(w, h);
                    if ((mask & 0b1000000) != 0) Seg(p, tl, tr);
                    if ((mask & 0b0100000) != 0) Seg(p, tr, mr);
                    if ((mask & 0b0010000) != 0) Seg(p, mr, br);
                    if ((mask & 0b0001000) != 0) Seg(p, bl, br);
                    if ((mask & 0b0000100) != 0) Seg(p, ml, bl);
                    if ((mask & 0b0000010) != 0) Seg(p, tl, ml);
                    if ((mask & 0b0000001) != 0) Seg(p, ml, mr);
                }
                p.Stroke();
            }
            p.lineCap = LineCap.Butt;
        }

        private static void Seg(Painter2D p, Vector2 a, Vector2 b)
        {
            p.MoveTo(a);
            p.LineTo(b);
        }

        public void SetXMarks(IEnumerable<(Vector2Int pixel, Color color)> marks)
        {
            _xMarks.Clear();
            if (marks != null)
                _xMarks.AddRange(marks);
            _overlay.MarkDirtyRepaint();
        }

        public Vector2 ToImage(Vector2 local) =>
            new(((FlipX ? -1f : 1f) * (local.x - _offset.x) / _zoom) + (FlipX ? _width : 0f), _height - (local.y - _offset.y) / _zoom);

        private Vector2 FromImage(Vector2 image) =>
            new(_offset.x + (FlipX ? _width - image.x : image.x) * _zoom, _offset.y + (_height - image.y) * _zoom);

        public float HandleRadius => 7f / _zoom;

        public void SetTransformBox(Vector2[] corners, Vector2 pivot)
        {
            _box = corners;
            _boxPivot = pivot;
            _overlay.MarkDirtyRepaint();
        }

        private void DrawBox(Painter2D p)
        {
            if (_box == null || _box.Length != 4)
                return;
            var pts = new Vector2[4];
            for (int i = 0; i < 4; i++)
                pts[i] = FromImage(_box[i]);
            for (int pass = 0; pass < 2; pass++)
            {
                p.strokeColor = pass == 0 ? new Color(0f, 0f, 0f, 0.9f) : new Color(0.4f, 0.85f, 1f, 1f);
                p.lineWidth = pass == 0 ? 3f : 1f;
                p.BeginPath();
                p.MoveTo(pts[0]);
                for (int i = 1; i < 4; i++)
                    p.LineTo(pts[i]);
                p.ClosePath();
                p.Stroke();
            }
            for (int i = 0; i < 4; i++)
            {
                DrawHandle(p, pts[i]);
                DrawHandle(p, (pts[i] + pts[(i + 1) % 4]) * 0.5f);
            }
            var c = FromImage(_boxPivot);
            p.strokeColor = Color.black;
            p.lineWidth = 3f;
            p.BeginPath();
            p.Arc(c, 4f, 0f, 360f);
            p.Stroke();
            p.strokeColor = Color.white;
            p.lineWidth = 1.5f;
            p.BeginPath();
            p.Arc(c, 4f, 0f, 360f);
            p.Stroke();
        }

        private static void DrawHandle(Painter2D p, Vector2 c)
        {
            var r = new Rect(c.x - 3.5f, c.y - 3.5f, 7f, 7f);
            FillRect(p, r, Color.white);
            StrokeRect(p, r, Color.black, 1f);
        }

        public void SetOutline(IEnumerable<(Vector2Int a, Vector2Int b)> edges)
        {
            _outline.Clear();
            if (edges != null)
                _outline.AddRange(edges);
            _overlay.MarkDirtyRepaint();
        }

        public void SetPath(IEnumerable<Vector2Int> points)
        {
            _path.Clear();
            if (points != null)
                _path.AddRange(points);
            _overlay.MarkDirtyRepaint();
        }

        private Vector2 Corner(Vector2Int c) =>
            new(_offset.x + (FlipX ? _width - c.x : c.x) * _zoom, _offset.y + (_height - c.y) * _zoom);

        private Vector2 Center(Vector2Int p) =>
            new(_offset.x + ((FlipX ? _width - 1 - p.x : p.x) + 0.5f) * _zoom, _offset.y + (_height - p.y - 0.5f) * _zoom);

        private void DrawHint(Painter2D p)
        {
            if (_hint.Count == 0)
                return;
            p.strokeColor = new Color(1f, 0.85f, 0.2f, 0.95f);
            p.lineWidth = 1.5f;
            p.BeginPath();
            foreach (var (a, b) in _hint)
            {
                p.MoveTo(Corner(a));
                p.LineTo(Corner(b));
            }
            p.Stroke();
        }

        private void DrawOutline(Painter2D p)
        {
            if (_outline.Count == 0)
                return;
            for (int pass = 0; pass < 2; pass++)
            {
                p.strokeColor = pass == 0 ? new Color(0f, 0f, 0f, 0.9f) : Color.white;
                p.lineWidth = pass == 0 ? 3f : 1f;
                p.BeginPath();
                foreach (var (a, b) in _outline)
                {
                    p.MoveTo(Corner(a));
                    p.LineTo(Corner(b));
                }
                p.Stroke();
            }
        }

        private void DrawPath(Painter2D p)
        {
            if (_path.Count < 2)
                return;
            p.strokeColor = new Color(0.4f, 0.85f, 1f, 1f);
            p.lineWidth = 1.5f;
            p.BeginPath();
            p.MoveTo(Center(_path[0]));
            for (int i = 1; i < _path.Count; i++)
                p.LineTo(Center(_path[i]));
            p.Stroke();
        }

        public void SetCross(Vector2Int? pixel)
        {
            if (_cross == pixel)
                return;
            _cross = pixel;
            _overlay.MarkDirtyRepaint();
        }

        public void SetGhost(Texture2D texture, RectInt rect, float opacity)
        {
            _ghost = texture;
            _ghostRect = rect;
            _ghostOpacity = opacity;
            _overlay.MarkDirtyRepaint();
        }

        public void ClearGhost()
        {
            if (_ghost == null)
                return;
            _ghost = null;
            _overlay.MarkDirtyRepaint();
        }

        public void SetSelection(RectInt? rect)
        {
            _selection = rect;
            _overlay.MarkDirtyRepaint();
        }

        public void Fit()
        {
            var size = contentRect.size;
            if (_width <= 0 || _height <= 0 || size.x < 4f || size.y < 4f)
                return;
            _zoom = Mathf.Max(1f, Mathf.Floor(Mathf.Min((size.x - 16f) / _width, (size.y - 16f) / _height)));
            _offset = new Vector2(Mathf.Round((size.x - _width * _zoom) * 0.5f), Mathf.Round((size.y - _height * _zoom) * 0.5f));
            _fitted = true;
            RepaintAll();
        }

        public void SetFixedZoom(float zoom)
        {
            _zoom = zoom;
            _offset = Vector2.zero;
            style.width = _width * zoom;
            style.height = _height * zoom;
            RepaintAll();
        }

        private Rect PixelRect(int x, int y)
        {
            int sx = FlipX ? _width - 1 - x : x;
            return new Rect(_offset.x + sx * _zoom, _offset.y + (_height - 1 - y) * _zoom, _zoom, _zoom);
        }

        private Vector2Int RawPixel(Vector2 local)
        {
            int x = Mathf.FloorToInt((local.x - _offset.x) / _zoom);
            int y = _height - 1 - Mathf.FloorToInt((local.y - _offset.y) / _zoom);
            if (FlipX)
                x = _width - 1 - x;
            return new Vector2Int(x, y);
        }

        private Vector2Int? PixelAt(Vector2 local)
        {
            if (_width <= 0)
                return null;
            var p = RawPixel(local);
            if (p.x < 0 || p.y < 0 || p.x >= _width || p.y >= _height)
                return null;
            return p;
        }

        private Vector2Int ClampedPixel(Vector2 local)
        {
            var p = RawPixel(local);
            return new Vector2Int(Mathf.Clamp(p.x, 0, Mathf.Max(0, _width - 1)), Mathf.Clamp(p.y, 0, Mathf.Max(0, _height - 1)));
        }

        private Rect AreaRect(RectInt r) =>
            new(_offset.x + r.x * _zoom, _offset.y + (_height - r.yMax) * _zoom, r.width * _zoom, r.height * _zoom);

        private void SetHover(Vector2Int? p)
        {
            if (_hover == p)
                return;
            _hover = p;
            Hovered?.Invoke(p);
            _overlay.MarkDirtyRepaint();
        }

        private void OnWheel(WheelEvent evt)
        {
            float old = _zoom;
            float step = old >= 8f ? 2f : 1f;
            _zoom = Mathf.Clamp(evt.delta.y < 0 ? old + step : old - step, 1f, 64f);
            if (Mathf.Approximately(old, _zoom))
                return;
            var local = evt.localMousePosition;
            _offset = local - (local - _offset) * (_zoom / old);
            _offset = new Vector2(Mathf.Round(_offset.x), Mathf.Round(_offset.y));
            RepaintAll();
            evt.StopPropagation();
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button == 2 || (evt.button == 0 && evt.altKey))
            {
                _panning = true;
                _panStart = evt.localPosition;
                _offsetStart = _offset;
                this.CapturePointer(evt.pointerId);
                evt.StopPropagation();
                return;
            }
            if (PressInterceptor != null && _width > 0 && PressInterceptor(ToImage(evt.localPosition), evt.button))
            {
                _precise = true;
                Modifiers = evt.modifiers;
                this.CapturePointer(evt.pointerId);
                Focus();
                evt.StopPropagation();
                return;
            }
            if (evt.button == 0 || evt.button == 1)
            {
                var p = PixelAt(evt.localPosition);
                if (!p.HasValue)
                    return;
                _dragButton = evt.button;
                Modifiers = evt.modifiers;
                this.CapturePointer(evt.pointerId);
                Focus();
                Pressed?.Invoke(p.Value, evt.button);
                evt.StopPropagation();
            }
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (_panning)
            {
                _offset = _offsetStart + ((Vector2)evt.localPosition - _panStart);
                _offset = new Vector2(Mathf.Round(_offset.x), Mathf.Round(_offset.y));
                RepaintAll();
                return;
            }
            SetHover(PixelAt(evt.localPosition));
            if (_precise)
            {
                Modifiers = evt.modifiers;
                DraggedPrecise?.Invoke(ToImage(evt.localPosition));
                return;
            }
            if (_dragButton >= 0)
                Dragged?.Invoke(ClampedPixel(evt.localPosition));
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (_precise)
            {
                _precise = false;
                this.ReleasePointer(evt.pointerId);
                ReleasedPrecise?.Invoke();
                return;
            }
            if (_dragButton >= 0)
            {
                _dragButton = -1;
                this.ReleasePointer(evt.pointerId);
                Released?.Invoke();
                return;
            }
            if (!_panning)
                return;
            _panning = false;
            this.ReleasePointer(evt.pointerId);
        }

        private void Draw(MeshGenerationContext mgc)
        {
            if (_width <= 0 || _height <= 0)
                return;

            var bounds = new Rect(_offset.x, _offset.y, _width * _zoom, _height * _zoom);
            var p = mgc.painter2D;
            FillRect(p, bounds, new Color(0.22f, 0.22f, 0.22f));

            foreach (var layer in _layers)
                DrawTexture(mgc, layer.Texture, bounds, layer.Tint);

            if (ShowGrid && _zoom >= 6f)
                DrawGrid(p, bounds);

            StrokeRect(p, bounds, new Color(0f, 0f, 0f, 0.6f), 1f);
        }

        public void RepaintAll()
        {
            MarkDirtyRepaint();
            _overlay.MarkDirtyRepaint();
        }

        private void DrawOverlay(MeshGenerationContext mgc)
        {
            if (_width <= 0 || _height <= 0)
                return;
            var bounds = new Rect(_offset.x, _offset.y, _width * _zoom, _height * _zoom);
            var p = mgc.painter2D;

            foreach (var (pixel, color) in _xMarks)
                DrawX(p, PixelRect(pixel.x, pixel.y), color);

            foreach (var (pixel, color) in _marks)
                StrokeRect(p, PixelRect(pixel.x, pixel.y), color, Mathf.Clamp(_zoom * 0.15f, 1f, 2f));

            DrawAnchors(p);

            if (_ghost != null)
            {
                var g = AreaRect(_ghostRect);
                DrawTexture(mgc, _ghost, g, _ghostOpacity);
                StrokeRect(p, g, new Color(0.4f, 0.85f, 1f, 0.9f), 1f);
            }

            DrawHint(p);
            DrawOutline(p);
            DrawPath(p);
            DrawBox(p);

            if (_selection.HasValue)
                StrokeRect(p, AreaRect(_selection.Value), new Color(0.4f, 0.85f, 1f, 1f), 2f);

            if (_cross.HasValue)
                DrawCross(p, bounds, PixelRect(_cross.Value.x, _cross.Value.y));

            if (_hover.HasValue && _interactive)
                StrokeRect(p, PixelRect(_hover.Value.x, _hover.Value.y), new Color(1f, 1f, 1f, 0.8f), 1f);
        }

        private void DrawGrid(Painter2D p, Rect bounds)
        {
            p.strokeColor = new Color(1f, 1f, 1f, 0.06f);
            p.lineWidth = 1f;
            p.BeginPath();
            for (int x = 1; x < _width; x++)
            {
                float sx = bounds.xMin + x * _zoom;
                p.MoveTo(new Vector2(sx, bounds.yMin));
                p.LineTo(new Vector2(sx, bounds.yMax));
            }
            for (int y = 1; y < _height; y++)
            {
                float sy = bounds.yMin + y * _zoom;
                p.MoveTo(new Vector2(bounds.xMin, sy));
                p.LineTo(new Vector2(bounds.xMax, sy));
            }
            p.Stroke();
        }

        private static void DrawCross(Painter2D p, Rect bounds, Rect cell)
        {
            var c = new Color(1f, 0.85f, 0.2f, 0.55f);
            p.strokeColor = c;
            p.lineWidth = 1f;
            p.BeginPath();
            p.MoveTo(new Vector2(cell.center.x, bounds.yMin));
            p.LineTo(new Vector2(cell.center.x, cell.yMin));
            p.MoveTo(new Vector2(cell.center.x, cell.yMax));
            p.LineTo(new Vector2(cell.center.x, bounds.yMax));
            p.MoveTo(new Vector2(bounds.xMin, cell.center.y));
            p.LineTo(new Vector2(cell.xMin, cell.center.y));
            p.MoveTo(new Vector2(cell.xMax, cell.center.y));
            p.LineTo(new Vector2(bounds.xMax, cell.center.y));
            p.Stroke();
            StrokeRect(p, cell, new Color(1f, 0.85f, 0.2f, 1f), 2f);
        }

        private void DrawTexture(MeshGenerationContext mgc, Texture2D tex, Rect r, float opacity) =>
            DrawTexture(mgc, tex, r, new Color(1f, 1f, 1f, opacity));

        private void DrawTexture(MeshGenerationContext mgc, Texture2D tex, Rect r, Color tint)
        {
            var mesh = mgc.Allocate(4, 6, tex);
            float u0 = FlipX ? 1f : 0f;
            float u1 = FlipX ? 0f : 1f;
            Vector2 Uv(float u, float v) => new(u, v);
            mesh.SetNextVertex(new Vertex { position = new Vector3(r.xMin, r.yMin, Vertex.nearZ), tint = tint, uv = Uv(u0, 1f) });
            mesh.SetNextVertex(new Vertex { position = new Vector3(r.xMax, r.yMin, Vertex.nearZ), tint = tint, uv = Uv(u1, 1f) });
            mesh.SetNextVertex(new Vertex { position = new Vector3(r.xMax, r.yMax, Vertex.nearZ), tint = tint, uv = Uv(u1, 0f) });
            mesh.SetNextVertex(new Vertex { position = new Vector3(r.xMin, r.yMax, Vertex.nearZ), tint = tint, uv = Uv(u0, 0f) });
            mesh.SetNextIndex(0);
            mesh.SetNextIndex(1);
            mesh.SetNextIndex(2);
            mesh.SetNextIndex(0);
            mesh.SetNextIndex(2);
            mesh.SetNextIndex(3);
        }

        private void DrawX(Painter2D p, Rect r, Color color)
        {
            float inset = r.width * 0.2f;
            var a = new Rect(r.x + inset, r.y + inset, r.width - inset * 2f, r.height - inset * 2f);
            float width = Mathf.Clamp(_zoom * 0.12f, 1f, 3f);
            for (int pass = 0; pass < 2; pass++)
            {
                p.strokeColor = pass == 0 ? new Color(0f, 0f, 0f, 0.8f) : color;
                p.lineWidth = pass == 0 ? width + 2f : width;
                p.BeginPath();
                p.MoveTo(new Vector2(a.xMin, a.yMin));
                p.LineTo(new Vector2(a.xMax, a.yMax));
                p.MoveTo(new Vector2(a.xMax, a.yMin));
                p.LineTo(new Vector2(a.xMin, a.yMax));
                p.Stroke();
            }
        }

        private static void FillRect(Painter2D p, Rect r, Color color)
        {
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMax));
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
            p.Fill();
        }

        private static void StrokeRect(Painter2D p, Rect r, Color color, float width)
        {
            p.strokeColor = color;
            p.lineWidth = width;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMax));
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
            p.Stroke();
        }
    }
}
