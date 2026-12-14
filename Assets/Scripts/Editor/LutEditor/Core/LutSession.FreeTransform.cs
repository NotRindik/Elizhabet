using UnityEngine;

namespace LutEditor
{
    public sealed partial class LutSession
    {
        private const int RotSpriteFactor = 8;

        public bool TransformActive { get; private set; }
        public float TAngle { get; private set; }
        public Vector2 TScale { get; private set; } = Vector2.one;
        public Vector2 TPivot { get; private set; }
        public Vector2 TOffset { get; private set; }

        private LutImage _tSource;
        private LutImage _tUp;
        private RectInt _tRect;
        private bool _tLiftedHere;

        public Vector2 PivotWorld => TPivot + TOffset;

        public bool BeginFreeTransform()
        {
            if (TransformActive)
                return true;
            if (PaintTexture || Current?.Weights == null)
                return false;
            _tLiftedHere = false;
            if (Floating == null)
            {
                if (!SelectionMatches(Current))
                    SelectAll();
                if (!Lift())
                    return false;
                _tLiftedHere = true;
            }
            _tSource = Floating.Clone();
            _tUp = null;
            _tRect = new RectInt(FloatOrigin, new Vector2Int(Floating.Width, Floating.Height));
            TAngle = 0f;
            TScale = Vector2.one;
            TPivot = _tRect.center;
            TOffset = Vector2.zero;
            TransformActive = true;
            if (!IsSelectTool)
                Tool = LutTool.Select;
            Raise(LutChange.Tool);
            return true;
        }

        private void EndTransformState()
        {
            TransformActive = false;
            _tSource = null;
            _tUp = null;
        }

        public bool RevertFreeTransform()
        {
            if (!TransformActive)
                return false;
            if (_tLiftedHere)
            {
                Floating = _tSource;
                FloatOrigin = _tRect.position;
                EndTransformState();
                return CancelPaste();
            }
            Floating = _tSource;
            FloatOrigin = _tRect.position;
            EndTransformState();
            RebuildFloating();
            Raise(LutChange.Tool);
            return true;
        }

        public static Vector2 Rotate(Vector2 v, float degrees)
        {
            float r = degrees * Mathf.Deg2Rad;
            float c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        private Vector2 M(Vector2 v) => Rotate(Vector2.Scale(v, TScale), TAngle);

        private Vector2 MInverse(Vector2 v)
        {
            var r = Rotate(v, -TAngle);
            return new Vector2(r.x / TScale.x, r.y / TScale.y);
        }

        public Vector2 MapForward(Vector2 src) => TPivot + TOffset + M(src - TPivot);

        public Vector2 MapInverse(Vector2 dst) => TPivot + MInverse(dst - TPivot - TOffset);

        public Vector2 SourcePoint(float u, float v) => new(_tRect.x + u * _tRect.width, _tRect.y + v * _tRect.height);

        public Vector2[] TransformCorners() => new[]
        {
            MapForward(SourcePoint(0f, 0f)),
            MapForward(SourcePoint(1f, 0f)),
            MapForward(SourcePoint(1f, 1f)),
            MapForward(SourcePoint(0f, 1f))
        };

        public void SetTransform(float angle, Vector2 scale, Vector2 offset)
        {
            if (!TransformActive)
                return;
            float min = 1f / Mathf.Max(1, Mathf.Max(_tRect.width, _tRect.height));
            scale.x = Mathf.Sign(scale.x == 0f ? 1f : scale.x) * Mathf.Max(min, Mathf.Abs(scale.x));
            scale.y = Mathf.Sign(scale.y == 0f ? 1f : scale.y) * Mathf.Max(min, Mathf.Abs(scale.y));
            TAngle = Mathf.Repeat(angle + 180f, 360f) - 180f;
            TScale = scale;
            TOffset = offset;
            ApplyFreeTransform();
            Raise(LutChange.Tool);
        }

        public void SetPivotWorld(Vector2 world)
        {
            if (!TransformActive)
                return;
            var p = TPivot;
            var o = TOffset;
            var pNew = p + MInverse(world - p - o);
            TOffset = p + o - pNew + M(pNew - p);
            TPivot = pNew;
            Raise(LutChange.Tool);
        }

        public Vector2 OffsetKeeping(Vector2 source, Vector2 world, float angle, Vector2 scale) =>
            world - TPivot - Rotate(Vector2.Scale(source - TPivot, scale), angle);

        private static bool RightAngle(float degrees) => Mathf.Abs(Mathf.DeltaAngle(degrees, Mathf.Round(degrees / 90f) * 90f)) < 0.01f;

        private void ApplyFreeTransform()
        {
            var corners = TransformCorners();
            var min = corners[0];
            var max = corners[0];
            foreach (var c in corners)
            {
                min = Vector2.Min(min, c);
                max = Vector2.Max(max, c);
            }
            int x0 = Mathf.FloorToInt(min.x), y0 = Mathf.FloorToInt(min.y);
            int x1 = Mathf.CeilToInt(max.x), y1 = Mathf.CeilToInt(max.y);
            var img = new LutImage(Mathf.Max(1, x1 - x0), Mathf.Max(1, y1 - y0));

            bool smooth = !RightAngle(TAngle);
            if (smooth && _tUp == null)
                _tUp = Scale2x(Scale2x(Scale2x(_tSource)));
            var src = smooth ? _tUp : _tSource;
            float k = smooth ? RotSpriteFactor : 1f;

            for (int y = 0; y < img.Height; y++)
            for (int x = 0; x < img.Width; x++)
            {
                var s = MapInverse(new Vector2(x0 + x + 0.5f, y0 + y + 0.5f)) - (Vector2)_tRect.position;
                if (s.x < 0f || s.y < 0f || s.x >= _tRect.width || s.y >= _tRect.height)
                    continue;
                int sx = Mathf.Clamp(Mathf.FloorToInt(s.x * k), 0, src.Width - 1);
                int sy = Mathf.Clamp(Mathf.FloorToInt(s.y * k), 0, src.Height - 1);
                img.Set(x, y, src.Get(sx, sy));
            }
            Floating = Trim(img, new Vector2Int(x0, y0), out var origin);
            FloatOrigin = origin;
            RebuildFloating();
        }

        private static LutImage Scale2x(LutImage src)
        {
            int w = src.Width, h = src.Height;
            var dst = new LutImage(w * 2, h * 2);
            Color32 At(int x, int y) => x >= 0 && y >= 0 && x < w && y < h ? src.Get(x, y) : default;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = src.Get(x, y);
                var up = At(x, y + 1);
                var down = At(x, y - 1);
                var left = At(x - 1, y);
                var right = At(x + 1, y);
                bool upLeft = left.Equals(up) && !left.Equals(down) && !up.Equals(right);
                bool upRight = up.Equals(right) && !up.Equals(left) && !right.Equals(down);
                bool downLeft = down.Equals(left) && !down.Equals(right) && !left.Equals(up);
                bool downRight = right.Equals(down) && !right.Equals(up) && !down.Equals(left);
                dst.Set(2 * x, 2 * y + 1, upLeft ? up : p);
                dst.Set(2 * x + 1, 2 * y + 1, upRight ? right : p);
                dst.Set(2 * x, 2 * y, downLeft ? left : p);
                dst.Set(2 * x + 1, 2 * y, downRight ? down : p);
            }
            return dst;
        }

        private bool TransformKey(PieceTransform t)
        {
            if (!TransformActive)
                return false;
            switch (t)
            {
                case PieceTransform.RotateRight:
                    SetTransform(TAngle - 90f, TScale, TOffset);
                    break;
                case PieceTransform.RotateLeft:
                    SetTransform(TAngle + 90f, TScale, TOffset);
                    break;
                case PieceTransform.FlipX:
                    SetTransform(TAngle, new Vector2(-TScale.x, TScale.y), TOffset);
                    break;
                default:
                    SetTransform(TAngle, new Vector2(TScale.x, -TScale.y), TOffset);
                    break;
            }
            return true;
        }
    }
}
