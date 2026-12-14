using System.Collections.Generic;
using UnityEngine;

namespace LutEditor
{
    public enum PieceTransform
    {
        RotateRight,
        RotateLeft,
        FlipX,
        FlipY
    }

    public enum SelectOp
    {
        Replace,
        Add,
        Subtract
    }

    public sealed partial class LutSession
    {
        public bool[] SelMask { get; private set; }
        public int SelWidth { get; private set; }
        public int SelHeight { get; private set; }
        public readonly List<(Vector2Int a, Vector2Int b)> Edges = new();
        public readonly List<(Vector2Int a, Vector2Int b)> TexelEdges = new();
        public int SelectedTexelCount { get; private set; }

        public LutImage Clip { get; private set; }
        public Vector2Int ClipOrigin { get; private set; }

        public LutImage Floating { get; private set; }
        public Vector2Int FloatOrigin { get; private set; }
        public Texture2D FloatWeightsTexture { get; private set; }
        public Texture2D FloatResultTexture { get; private set; }
        public bool FloatMulti { get; private set; }
        public int MultiFrom { get; private set; }
        public int MultiTo { get; private set; }

        private bool _floatLifted;
        private int _liftFrame = -1;
        private bool _liftWasDirty;

        public bool HasSelection => SelMask != null;
        public bool IsSelectTool => Tool == LutTool.Select || Tool == LutTool.Lasso;

        private void DisposeSelection()
        {
            Object.DestroyImmediate(FloatWeightsTexture);
            Object.DestroyImmediate(FloatResultTexture);
        }

        private void ResetSelection()
        {
            SelMask = null;
            Floating = null;
            _floatLifted = false;
            _liftFrame = -1;
            Edges.Clear();
        }

        public bool SelectedAt(int x, int y) =>
            SelMask != null && x >= 0 && y >= 0 && x < SelWidth && y < SelHeight && SelMask[y * SelWidth + x];

        public bool FloatingAt(Vector2Int p)
        {
            if (Floating == null)
                return false;
            var q = p - FloatOrigin;
            return Floating.Contains(q.x, q.y) && Floating.Get(q.x, q.y).a > 0;
        }

        private void ApplyMask(bool[] shape, int w, int h, SelectOp op)
        {
            if (op == SelectOp.Replace || SelMask == null || SelWidth != w || SelHeight != h)
            {
                if (op == SelectOp.Subtract)
                    return;
                SelMask = shape;
            }
            else
            {
                for (int i = 0; i < shape.Length; i++)
                    if (shape[i])
                        SelMask[i] = op == SelectOp.Add;
            }
            SelWidth = w;
            SelHeight = h;
            bool any = false;
            foreach (var b in SelMask)
                any |= b;
            if (!any)
                SelMask = null;
            RebuildEdges();
            Raise(LutChange.Tool);
        }

        public void SelectRect(RectInt rect, SelectOp op)
        {
            var f = Current;
            if (f?.Weights == null)
                return;
            int w = f.Weights.Width, h = f.Weights.Height;
            var shape = new bool[w * h];
            for (int y = Mathf.Max(0, rect.yMin); y < Mathf.Min(h, rect.yMax); y++)
            for (int x = Mathf.Max(0, rect.xMin); x < Mathf.Min(w, rect.xMax); x++)
                shape[y * w + x] = true;
            ApplyMask(shape, w, h, op);
        }

        public void SelectLasso(IReadOnlyList<Vector2Int> path, SelectOp op)
        {
            var f = Current;
            if (f?.Weights == null || path.Count == 0)
                return;
            int w = f.Weights.Width, h = f.Weights.Height;
            var shape = new bool[w * h];
            for (int i = 0; i < path.Count; i++)
                foreach (var q in Line(path[i], path[(i + 1) % path.Count]))
                    if (q.x >= 0 && q.y >= 0 && q.x < w && q.y < h)
                        shape[q.y * w + q.x] = true;
            if (path.Count > 2)
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (InPolygon(path, x + 0.5f, y + 0.5f))
                        shape[y * w + x] = true;
            ApplyMask(shape, w, h, op);
        }

        private static bool InPolygon(IReadOnlyList<Vector2Int> poly, float px, float py)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                float xi = poly[i].x + 0.5f, yi = poly[i].y + 0.5f;
                float xj = poly[j].x + 0.5f, yj = poly[j].y + 0.5f;
                if ((yi > py) != (yj > py) && px < (xj - xi) * (py - yi) / (yj - yi) + xi)
                    inside = !inside;
            }
            return inside;
        }

        public void SelectAll()
        {
            var f = Current;
            if (f?.Weights == null)
                return;
            SelectRect(new RectInt(0, 0, f.Weights.Width, f.Weights.Height), SelectOp.Replace);
        }

        public bool Deselect()
        {
            if (SelMask == null)
                return false;
            SelMask = null;
            RebuildEdges();
            Raise(LutChange.Tool);
            return true;
        }

        private void RebuildEdges()
        {
            Edges.Clear();
            if (Floating != null)
                AddEdges(Edges, Floating.Width, Floating.Height, (x, y) => Floating.Get(x, y).a > 0, FloatOrigin);
            else if (SelMask != null)
                AddEdges(Edges, SelWidth, SelHeight, SelectedAt, Vector2Int.zero);
            RebuildTexelEdges();
        }

        private void RebuildTexelEdges()
        {
            TexelEdges.Clear();
            SelectedTexelCount = 0;
            var size = Map ?? Composite;
            if (size == null)
                return;
            int w = size.Width, h = size.Height;
            var set = new bool[w * h];
            void Mark(Vector2Int t)
            {
                if (t.x < 0 || t.y < 0 || t.x >= w || t.y >= h || set[t.y * w + t.x])
                    return;
                set[t.y * w + t.x] = true;
                SelectedTexelCount++;
            }
            if (Floating != null)
            {
                foreach (var c in Floating.Pixels)
                    if (c.a > 0 && TryMapTexel(c, out var t))
                        Mark(t);
            }
            else if (SelectionMatches(Current) && Current.Live != null)
            {
                var live = Current.Live.Pixels;
                for (int i = 0; i < live.Length && i < SelMask.Length; i++)
                    if (SelMask[i] && LutFrame.IsUv(live[i]))
                        Mark(LutFrame.Texel(live[i]));
            }
            if (SelectedTexelCount > 0)
                AddEdges(TexelEdges, w, h, (x, y) => set[y * w + x], Vector2Int.zero);
        }

        private static void AddEdges(List<(Vector2Int a, Vector2Int b)> edges, int w, int h, System.Func<int, int, bool> inside, Vector2Int o)
        {
            bool In(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && inside(x, y);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!In(x, y))
                    continue;
                int ax = x + o.x, ay = y + o.y;
                if (!In(x - 1, y))
                    edges.Add((new Vector2Int(ax, ay), new Vector2Int(ax, ay + 1)));
                if (!In(x + 1, y))
                    edges.Add((new Vector2Int(ax + 1, ay), new Vector2Int(ax + 1, ay + 1)));
                if (!In(x, y - 1))
                    edges.Add((new Vector2Int(ax, ay), new Vector2Int(ax + 1, ay)));
                if (!In(x, y + 1))
                    edges.Add((new Vector2Int(ax, ay + 1), new Vector2Int(ax + 1, ay + 1)));
            }
        }

        private bool SelectionBounds(out RectInt rect)
        {
            rect = default;
            if (SelMask == null)
                return false;
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            for (int y = 0; y < SelHeight; y++)
            for (int x = 0; x < SelWidth; x++)
            {
                if (!SelMask[y * SelWidth + x])
                    continue;
                minX = Mathf.Min(minX, x);
                minY = Mathf.Min(minY, y);
                maxX = Mathf.Max(maxX, x);
                maxY = Mathf.Max(maxY, y);
            }
            if (maxX < 0)
                return false;
            rect = new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
            return true;
        }

        private LutImage CutOut(LutFrame f, RectInt rect, out int count)
        {
            var img = new LutImage(rect.width, rect.height);
            count = 0;
            for (int y = 0; y < rect.height; y++)
            for (int x = 0; x < rect.width; x++)
            {
                int sx = rect.x + x, sy = rect.y + y;
                if (!SelectedAt(sx, sy) || !f.Weights.Contains(sx, sy))
                    continue;
                var c = f.Weights.Get(sx, sy);
                if (c.a == 0)
                    continue;
                img.Set(x, y, c);
                count++;
            }
            return img;
        }

        private bool SelectionMatches(LutFrame f) =>
            SelMask != null && f?.Weights != null && SelWidth == f.Weights.Width && SelHeight == f.Weights.Height;

        public int Copy()
        {
            var f = Current;
            if (Floating != null)
            {
                Clip = Floating.Clone();
                ClipOrigin = FloatOrigin;
                return CountOpaque(Clip);
            }
            if (!SelectionMatches(f) || !SelectionBounds(out var rect))
                return 0;
            var img = CutOut(f, rect, out int count);
            if (count == 0)
                return 0;
            Clip = Trim(img, rect.position, out var origin);
            ClipOrigin = origin;
            Raise(LutChange.Tool);
            return count;
        }

        private static LutImage Trim(LutImage img, Vector2Int at, out Vector2Int origin)
        {
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            for (int y = 0; y < img.Height; y++)
            for (int x = 0; x < img.Width; x++)
            {
                if (img.Get(x, y).a == 0)
                    continue;
                minX = Mathf.Min(minX, x);
                minY = Mathf.Min(minY, y);
                maxX = Mathf.Max(maxX, x);
                maxY = Mathf.Max(maxY, y);
            }
            if (maxX < 0)
            {
                origin = at;
                return img;
            }
            var rect = new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
            origin = at + rect.position;
            return rect.width == img.Width && rect.height == img.Height ? img : img.Crop(rect);
        }

        private static LutImage Transformed(LutImage src, PieceTransform t)
        {
            int w = src.Width, h = src.Height;
            bool swap = t == PieceTransform.RotateRight || t == PieceTransform.RotateLeft;
            var dst = new LutImage(swap ? h : w, swap ? w : h);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var c = src.Get(x, y);
                switch (t)
                {
                    case PieceTransform.RotateRight:
                        dst.Set(y, w - 1 - x, c);
                        break;
                    case PieceTransform.RotateLeft:
                        dst.Set(h - 1 - y, x, c);
                        break;
                    case PieceTransform.FlipX:
                        dst.Set(w - 1 - x, y, c);
                        break;
                    default:
                        dst.Set(x, h - 1 - y, c);
                        break;
                }
            }
            return dst;
        }

        public bool TransformPiece(PieceTransform t)
        {
            if (TransformKey(t))
                return true;
            if (PaintTexture || Current?.Weights == null)
                return false;
            if (Floating == null)
            {
                if (!SelectionMatches(Current))
                    SelectAll();
                if (!Lift())
                    return false;
            }
            var old = Floating;
            var img = Transformed(old, t);
            FloatOrigin += new Vector2Int((old.Width - img.Width) / 2, (old.Height - img.Height) / 2);
            Floating = img;
            if (!IsSelectTool)
                Tool = LutTool.Select;
            RebuildFloating();
            Raise(LutChange.Tool);
            return true;
        }

        private static int CountOpaque(LutImage img)
        {
            int n = 0;
            foreach (var c in img.Pixels)
                if (c.a > 0)
                    n++;
            return n;
        }

        public int DeleteSelected()
        {
            var f = Current;
            if (Floating != null)
            {
                EndTransformState();
                bool lifted = _floatLifted;
                Floating = null;
                _floatLifted = false;
                _liftFrame = -1;
                RebuildEdges();
                if (lifted && f != null)
                {
                    f.Dirty = true;
                    Raise(LutChange.Pixels);
                }
                Raise(LutChange.Tool);
                return 1;
            }
            if (!SelectionMatches(f))
                return 0;
            var snapshot = (Color32[])f.Weights.Pixels.Clone();
            int n = 0;
            for (int i = 0; i < f.Weights.Pixels.Length; i++)
            {
                if (!SelMask[i] || f.Weights.Pixels[i].a == 0)
                    continue;
                f.Weights.Pixels[i] = default;
                n++;
            }
            if (n == 0)
                return 0;
            var e = NewEntry();
            e.Items.Add(new HistoryItem { Frame = f, Pixels = snapshot });
            PushEntry(e);
            Commit(f);
            return n;
        }

        public int Cut()
        {
            int n = Copy();
            if (n > 0)
                DeleteSelected();
            return n;
        }

        public bool Paste(bool multi)
        {
            var f = Current;
            if (Clip == null || f?.Weights == null || PaintTexture)
                return false;
            CommitPaste();
            Floating = Clip.Clone();
            FloatOrigin = ClipOrigin;
            FloatMulti = multi;
            MultiFrom = Selected;
            MultiTo = Frames.Count - 1;
            _floatLifted = false;
            _liftFrame = -1;
            if (!IsSelectTool)
                Tool = LutTool.Select;
            RebuildFloating();
            Raise(LutChange.Tool);
            return true;
        }

        public bool Lift()
        {
            var f = Current;
            if (Floating != null || !SelectionMatches(f) || !SelectionBounds(out var rect))
                return false;
            var img = CutOut(f, rect, out int count);
            if (count == 0)
                return false;
            PushUndo(f);
            for (int i = 0; i < f.Weights.Pixels.Length; i++)
                if (SelMask[i])
                    f.Weights.Pixels[i] = default;
            Floating = Trim(img, rect.position, out var origin);
            FloatOrigin = origin;
            FloatMulti = false;
            _floatLifted = true;
            _liftFrame = Selected;
            _liftWasDirty = f.Dirty;
            f.Dirty = true;
            RebuildFrame(f);
            RebuildFloating();
            Raise(LutChange.Pixels | LutChange.Tool);
            return true;
        }

        public void SetFloatOrigin(Vector2Int origin)
        {
            if (Floating == null || FloatOrigin == origin)
                return;
            if (TransformActive)
            {
                SetTransform(TAngle, TScale, TOffset + (Vector2)(origin - FloatOrigin));
                return;
            }
            FloatOrigin = origin;
            RebuildEdges();
            Raise(LutChange.Tool);
        }

        public void SetMultiRange(int from, int to)
        {
            MultiFrom = Mathf.Clamp(from, 0, Mathf.Max(0, Frames.Count - 1));
            MultiTo = Mathf.Clamp(to, MultiFrom, Mathf.Max(0, Frames.Count - 1));
            Raise(LutChange.Tool);
        }

        private void RebuildFloating()
        {
            if (Floating == null)
            {
                RebuildEdges();
                return;
            }
            FloatWeightsTexture = Floating.ToTexture(FloatWeightsTexture);
            var img = new LutImage(Floating.Width, Floating.Height);
            for (int i = 0; i < img.Pixels.Length; i++)
                if (TryMapTexel(Floating.Pixels[i], out var t))
                    img.Pixels[i] = Resolve(new Color32((byte)t.x, (byte)t.y, 0, 255));
            FloatResultTexture = img.ToTexture(FloatResultTexture);
            RebuildEdges();
        }

        private bool Stamp(LutFrame f, LutImage piece, Vector2Int o)
        {
            bool changed = false;
            for (int y = 0; y < piece.Height; y++)
            for (int x = 0; x < piece.Width; x++)
            {
                var c = piece.Get(x, y);
                if (c.a == 0 || !f.Weights.Contains(o.x + x, o.y + y))
                    continue;
                if (f.Weights.Get(o.x + x, o.y + y).Equals(c))
                    continue;
                f.Weights.Set(o.x + x, o.y + y, c);
                changed = true;
            }
            return changed;
        }

        public int CommitPaste()
        {
            EndTransformState();
            if (Floating == null)
                return 0;
            int n = 0;
            if (FloatMulti)
            {
                var entry = NewEntry();
                for (int i = MultiFrom; i <= MultiTo && i < Frames.Count; i++)
                {
                    var f = Frames[i];
                    if (f.Weights == null)
                        continue;
                    var snapshot = (Color32[])f.Weights.Pixels.Clone();
                    if (!Stamp(f, Floating, FloatOrigin))
                        continue;
                    entry.Items.Add(new HistoryItem { Frame = f, Pixels = snapshot });
                    f.Dirty = true;
                    RebuildFrame(f);
                    n++;
                }
                PushEntry(entry);
                RebuildUnused();
            }
            else
            {
                var f = _floatLifted && _liftFrame >= 0 && _liftFrame < Frames.Count ? Frames[_liftFrame] : Current;
                if (f?.Weights != null)
                {
                    if (!_floatLifted)
                        PushUndo(f);
                    Stamp(f, Floating, FloatOrigin);
                    f.Dirty = true;
                    RebuildFrame(f);
                    RebuildUnused();
                    n = 1;
                    SelectFootprint(f);
                }
            }
            Floating = null;
            _floatLifted = false;
            _liftFrame = -1;
            RebuildEdges();
            Raise(LutChange.Pixels | LutChange.Tool);
            return n;
        }

        private void SelectFootprint(LutFrame f)
        {
            int w = f.Weights.Width, h = f.Weights.Height;
            var mask = new bool[w * h];
            bool any = false;
            for (int y = 0; y < Floating.Height; y++)
            for (int x = 0; x < Floating.Width; x++)
            {
                int tx = FloatOrigin.x + x, ty = FloatOrigin.y + y;
                if (Floating.Get(x, y).a == 0 || tx < 0 || ty < 0 || tx >= w || ty >= h)
                    continue;
                mask[ty * w + tx] = true;
                any = true;
            }
            SelMask = any ? mask : null;
            SelWidth = w;
            SelHeight = h;
        }

        public bool CancelPaste()
        {
            EndTransformState();
            if (Floating == null)
                return false;
            if (_floatLifted && _liftFrame >= 0 && _liftFrame < Frames.Count)
            {
                var f = Frames[_liftFrame];
                RestoreAndDropLast();
                f.Dirty = _liftWasDirty;
            }
            Floating = null;
            _floatLifted = false;
            _liftFrame = -1;
            RebuildEdges();
            Raise(LutChange.Pixels | LutChange.Tool);
            return true;
        }

        public bool MoveFloating(Vector2Int delta)
        {
            if (Floating == null)
                return false;
            SetFloatOrigin(FloatOrigin + delta);
            return true;
        }

        private void OnFrameSwitch(int next)
        {
            if (_floatLifted)
                CommitPaste();
            var f = next >= 0 && next < Frames.Count ? Frames[next] : null;
            if (SelMask != null && (f?.Weights == null || f.Weights.Width != SelWidth || f.Weights.Height != SelHeight))
            {
                SelMask = null;
                RebuildEdges();
            }
        }
    }
}
