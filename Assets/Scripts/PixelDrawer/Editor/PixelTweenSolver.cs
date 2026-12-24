#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

public static class PixelTweenSolver
{
    const int MaxFitPoints = 1200;
    const int MaxUpscaledCells = 40000000;
    const double AngleCost = 0.05;
    const double ColorCost = 4;
    const double HintBonus = 0.35;

    public class Image
    {
        public int[] ids;
        public int width;
        public int height;
        public Vector2Int origin;
        public readonly List<Color32> colors;
        public readonly List<byte> glows;

        int[] scaled;
        int factor;

        public Image() : this(new List<Color32> { default(Color32) }, new List<byte> { 0 })
        {
        }

        public Image(List<Color32> colors, List<byte> glows)
        {
            this.colors = colors;
            this.glows = glows;
        }

        public int Factor
        {
            get
            {
                Upscale();
                return factor;
            }
        }

        public int[] Scaled
        {
            get
            {
                Upscale();
                return scaled;
            }
        }

        public Vector2 Center
        {
            get
            {
                double x = 0, y = 0;
                var n = 0;
                for(var i = 0; i < ids.Length; i++)
                {
                    if(ids[i] == 0) continue;
                    x += i % width + 0.5;
                    y += i / width + 0.5;
                    n++;
                }
                return new Vector2((float)(x / n) + origin.x, (float)(y / n) + origin.y);
            }
        }

        void Upscale()
        {
            if(scaled != null) return;
            scaled = ids;
            factor = 1;
            var w = width;
            var h = height;
            for(var pass = 0; pass < 2; pass++)
            {
                if((long)w * h * 9 > MaxUpscaledCells) break;
                scaled = Scale3(scaled, w, h);
                w *= 3;
                h *= 3;
                factor *= 3;
            }
        }
    }

    public struct Motion
    {
        public double pivotX, pivotY, angle, shiftX, shiftY;

        public void Forward(double s, double x, double y, out double ox, out double oy)
        {
            var c = Math.Cos(angle * s);
            var n = Math.Sin(angle * s);
            x -= pivotX;
            y -= pivotY;
            ox = pivotX + x * c - y * n + shiftX * s;
            oy = pivotY + x * n + y * c + shiftY * s;
        }

        public void Inverse(double s, double x, double y, out double ox, out double oy)
        {
            var c = Math.Cos(angle * s);
            var n = Math.Sin(angle * s);
            x -= pivotX + shiftX * s;
            y -= pivotY + shiftY * s;
            ox = pivotX + x * c + y * n;
            oy = pivotY - x * n + y * c;
        }
    }

    class Features
    {
        public int[] nearest;
        public int x0, y0, w, h;
        public Image image;
        public double[] px, py;
        public int[] pid;
    }

    public static Image Read(PixelData data)
    {
        if(data.pixels == null || data.width == 0 || data.height == 0) return null;
        int minX = data.width, minY = data.height, maxX = -1, maxY = -1;
        for(var y = 0; y < data.height; y++)
        {
            for(var x = 0; x < data.width; x++)
            {
                if(data.pixels[y * data.width + x].a == 0) continue;
                if(x < minX) minX = x;
                if(x > maxX) maxX = x;
                if(y < minY) minY = y;
                if(y > maxY) maxY = y;
            }
        }
        if(maxX < 0) return null;

        var image = new Image
        {
            width = maxX - minX + 1,
            height = maxY - minY + 1,
            origin = data.origin + new Vector2Int(minX, minY)
        };
        image.ids = new int[image.width * image.height];
        var lookup = new Dictionary<long, int>();
        for(var y = 0; y < image.height; y++)
        {
            for(var x = 0; x < image.width; x++)
            {
                var from = (y + minY) * data.width + x + minX;
                var c = data.pixels[from];
                if(c.a == 0) continue;
                var glow = data.emission != null ? data.emission[from] : (byte)0;
                var key = c.r | (long)c.g << 8 | (long)c.b << 16 | (long)c.a << 24 | (long)glow << 32;
                int id;
                if(!lookup.TryGetValue(key, out id))
                {
                    id = image.colors.Count;
                    lookup[key] = id;
                    image.colors.Add(c);
                    image.glows.Add(glow);
                }
                image.ids[y * image.width + x] = id;
            }
        }
        return image;
    }

    public static Motion Solve(Image a, Image b, PixelTween tween)
    {
        double angle, dx, dy;
        Fit(a, b, tween.overrideAngle ? tween.angle * Mathf.Deg2Rad : (double?)null, tween.hasHint ? tween.hintAngle * Mathf.Deg2Rad : (double?)null, out angle, out dx, out dy);

        var center = a.Center;
        var motion = new Motion { pivotX = center.x, pivotY = center.y, angle = angle, shiftX = dx, shiftY = dy };
        if(angle == 0) return motion;

        if(tween.overridePivot)
        {
            double tx, ty;
            motion.Forward(1, tween.pivot.x, tween.pivot.y, out tx, out ty);
            motion.pivotX = tween.pivot.x;
            motion.pivotY = tween.pivot.y;
            motion.shiftX = tx - tween.pivot.x;
            motion.shiftY = ty - tween.pivot.y;
            return motion;
        }

        var half = Math.Sin(angle * 0.5);
        if(tween.path == PixelTweenPath.Straight || Math.Abs(half) < 0.0025) return motion;
        var cot = Math.Cos(angle * 0.5) / half;
        motion.pivotX = center.x + (dx - cot * dy) * 0.5;
        motion.pivotY = center.y + (cot * dx + dy) * 0.5;
        motion.shiftX = 0;
        motion.shiftY = 0;
        return motion;
    }

    public static PixelData Render(Image a, Image b, Motion motion, double s, int maxSize)
    {
        var useA = s < 0.5;
        var image = useA ? a : b;
        if(motion.angle == 0) return Shifted(image, motion, s, useA);

        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        for(var i = 0; i < 4; i++)
        {
            double x = image.origin.x + (i % 2 == 0 ? 0 : image.width);
            double y = image.origin.y + (i < 2 ? 0 : image.height);
            if(!useA) motion.Inverse(1, x, y, out x, out y);
            motion.Forward(s, x, y, out x, out y);
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        var data = new PixelData();
        data.origin = new Vector2Int((int)Math.Floor(minX) - 1, (int)Math.Floor(minY) - 1);
        data.width = Mathf.Min(maxSize, (int)Math.Ceiling(maxX) + 1 - data.origin.x);
        data.height = Mathf.Min(maxSize, (int)Math.Ceiling(maxY) + 1 - data.origin.y);
        data.pixels = new Color32[data.width * data.height];
        data.emission = new byte[data.pixels.Length];

        double ox, oy, ux, uy, vx, vy;
        Source(motion, s, useA, 0, 0, out ox, out oy);
        Source(motion, s, useA, 1, 0, out ux, out uy);
        Source(motion, s, useA, 0, 1, out vx, out vy);
        ux -= ox;
        uy -= oy;
        vx -= ox;
        vy -= oy;
        ox -= image.origin.x;
        oy -= image.origin.y;

        var votes = new int[9];
        for(var y = 0; y < data.height; y++)
        {
            for(var x = 0; x < data.width; x++)
            {
                var qx = data.origin.x + x + 0.5;
                var qy = data.origin.y + y + 0.5;
                var px = ox + ux * qx + vx * qy;
                var py = oy + uy * qx + vy * qy;
                if(px < -1 || py < -1 || px > image.width + 1 || py > image.height + 1) continue;
                var id = Sample(image, px, py);
                if(id == 0)
                {
                    var count = 0;
                    for(var k = 0; k < 9; k++)
                    {
                        var sx = (k % 3 - 1) / 3.0;
                        var sy = (k / 3 - 1) / 3.0;
                        var vote = Sample(image, px + ux * sx + vx * sy, py + uy * sx + vy * sy);
                        if(vote != 0) votes[count++] = vote;
                    }
                    if(count >= 5) id = Majority(votes, count);
                }
                if(id == 0) continue;
                var index = y * data.width + x;
                data.pixels[index] = image.colors[id];
                data.emission[index] = image.glows[id];
            }
        }
        return Crop(data);
    }

    static void Source(Motion motion, double s, bool useA, double x, double y, out double ox, out double oy)
    {
        motion.Inverse(s, x, y, out ox, out oy);
        if(!useA) motion.Forward(1, ox, oy, out ox, out oy);
    }

    static int Sample(Image image, double x, double y)
    {
        var f = image.Factor;
        var ix = (int)Math.Floor(x * f);
        var iy = (int)Math.Floor(y * f);
        if(ix < 0 || iy < 0 || ix >= image.width * f || iy >= image.height * f) return 0;
        return image.Scaled[iy * image.width * f + ix];
    }

    static int Majority(int[] votes, int count)
    {
        var best = 0;
        var bestCount = 0;
        for(var i = 0; i < count; i++)
        {
            var n = 0;
            for(var k = 0; k < count; k++)
                if(votes[k] == votes[i]) n++;
            if(n <= bestCount) continue;
            bestCount = n;
            best = votes[i];
        }
        return best;
    }

    static PixelData Shifted(Image image, Motion motion, double s, bool useA)
    {
        var shift = new Vector2Int(Round(motion.shiftX * s), Round(motion.shiftY * s));
        if(!useA) shift -= new Vector2Int(Round(motion.shiftX), Round(motion.shiftY));
        var data = new PixelData
        {
            width = image.width,
            height = image.height,
            origin = image.origin + shift,
            pixels = new Color32[image.ids.Length],
            emission = new byte[image.ids.Length]
        };
        for(var i = 0; i < image.ids.Length; i++)
        {
            data.pixels[i] = image.colors[image.ids[i]];
            data.emission[i] = image.glows[image.ids[i]];
        }
        return data;
    }

    static int Round(double v)
    {
        return (int)Math.Floor(v + 0.5);
    }

    static PixelData Crop(PixelData data)
    {
        int minX = data.width, minY = data.height, maxX = -1, maxY = -1;
        for(var i = 0; i < data.pixels.Length; i++)
        {
            if(data.pixels[i].a == 0) continue;
            var x = i % data.width;
            var y = i / data.width;
            if(x < minX) minX = x;
            if(x > maxX) maxX = x;
            if(y < minY) minY = y;
            if(y > maxY) maxY = y;
        }
        if(maxX < 0) return default(PixelData);
        var result = new PixelData
        {
            width = maxX - minX + 1,
            height = maxY - minY + 1,
            origin = data.origin + new Vector2Int(minX, minY)
        };
        result.pixels = new Color32[result.width * result.height];
        result.emission = new byte[result.pixels.Length];
        for(var y = 0; y < result.height; y++)
        {
            Array.Copy(data.pixels, (y + minY) * data.width + minX, result.pixels, y * result.width, result.width);
            Array.Copy(data.emission, (y + minY) * data.width + minX, result.emission, y * result.width, result.width);
        }
        return result;
    }

    static int[] Scale3(int[] src, int w, int h)
    {
        var dst = new int[w * h * 9];
        var stride = w * 3;
        for(var y = 0; y < h; y++)
        {
            for(var x = 0; x < w; x++)
            {
                var e = src[y * w + x];
                var b = At(src, w, h, x, y + 1);
                var d = At(src, w, h, x - 1, y);
                var f = At(src, w, h, x + 1, y);
                var n = At(src, w, h, x, y - 1);
                var o = y * 3 * stride + x * 3;
                int tl = e, t = e, tr = e, l = e, r = e, bl = e, bt = e, br = e;
                if(b != n && d != f)
                {
                    var a = At(src, w, h, x - 1, y + 1);
                    var c = At(src, w, h, x + 1, y + 1);
                    var g = At(src, w, h, x - 1, y - 1);
                    var i = At(src, w, h, x + 1, y - 1);
                    if(d == b) tl = d;
                    if((d == b && e != c) || (b == f && e != a)) t = b;
                    if(b == f) tr = f;
                    if((d == b && e != g) || (d == n && e != a)) l = d;
                    if((b == f && e != i) || (n == f && e != c)) r = f;
                    if(d == n) bl = d;
                    if((d == n && e != i) || (n == f && e != g)) bt = n;
                    if(n == f) br = f;
                }
                dst[o] = bl;
                dst[o + 1] = bt;
                dst[o + 2] = br;
                dst[o + stride] = l;
                dst[o + stride + 1] = e;
                dst[o + stride + 2] = r;
                dst[o + stride * 2] = tl;
                dst[o + stride * 2 + 1] = t;
                dst[o + stride * 2 + 2] = tr;
            }
        }
        return dst;
    }

    static int At(int[] src, int w, int h, int x, int y)
    {
        return x < 0 || y < 0 || x >= w || y >= h ? 0 : src[y * w + x];
    }

    static void Fit(Image a, Image b, double? fixedAngle, double? hint, out double angle, out double dx, out double dy)
    {
        var fa = Build(a);
        var fb = Build(b);
        var ca = a.Center;
        var cb = b.Center;
        double baseX = cb.x - ca.x;
        double baseY = cb.y - ca.y;
        var cap = Math.Max(8, 0.25 * Math.Sqrt(b.width * b.width + b.height * b.height));
        cap *= cap;

        var starts = new List<double[]>();
        if(fixedAngle.HasValue)
        {
            starts.Add(new[] { fixedAngle.Value, baseX, baseY, 0 });
        }
        else
        {
            for(var i = -36; i < 36; i++)
            {
                var t = i * Math.PI / 36;
                starts.Add(new[] { t, baseX, baseY, Cost(fa, fb, ca, t, baseX, baseY, cap) });
            }
            starts.Sort((l, r) => l[3].CompareTo(r[3]));
            if(starts.Count > 6) starts.RemoveRange(6, starts.Count - 6);
            starts.Add(new[] { 0, baseX, baseY, 0 });
        }

        var best = double.MaxValue;
        angle = 0;
        dx = baseX;
        dy = baseY;
        for(var i = 0; i < starts.Count; i++)
        {
            var p = starts[i];
            var cost = Refine(fa, fb, ca, p, cap, fixedAngle.HasValue);
            if(cost >= best) continue;
            best = cost;
            angle = p[0];
            dx = p[1];
            dy = p[2];
        }

        if(!fixedAngle.HasValue && hint.HasValue)
        {
            var p = new[] { hint.Value, baseX, baseY, 0 };
            var cost = Refine(fa, fb, ca, p, cap, true) - HintBonus;
            if(cost < best)
            {
                best = cost;
                angle = p[0];
                dx = p[1];
                dy = p[2];
            }
        }

        if(fixedAngle.HasValue && fixedAngle.Value != 0) return;
        for(var oy = -1; oy <= 1; oy++)
        {
            for(var ox = -1; ox <= 1; ox++)
            {
                double x = Round(baseX) + ox;
                double y = Round(baseY) + oy;
                var cost = Cost(fa, fb, ca, 0, x, y, cap);
                if(cost > best + 0.02) continue;
                best = Math.Min(best, cost) - 0.02;
                angle = 0;
                dx = x;
                dy = y;
            }
        }
    }

    static double Refine(Features a, Features b, Vector2 center, double[] p, double cap, bool lockAngle)
    {
        var best = Cost(a, b, center, p[0], p[1], p[2], cap);
        var step = 1.0;
        for(var guard = 0; guard < 200 && step > 0.01; guard++)
        {
            var improved = false;
            for(var axis = lockAngle ? 1 : 0; axis < 3; axis++)
            {
                var size = step * (axis == 0 ? 4 * Math.PI / 180 : 2);
                for(var sign = -1; sign <= 1; sign += 2)
                {
                    var old = p[axis];
                    p[axis] = old + size * sign;
                    var cost = Cost(a, b, center, p[0], p[1], p[2], cap);
                    if(cost < best - 1e-9)
                    {
                        best = cost;
                        improved = true;
                        break;
                    }
                    p[axis] = old;
                }
            }
            if(!improved) step *= 0.5;
        }
        return best;
    }

    static double Cost(Features a, Features b, Vector2 center, double angle, double dx, double dy, double cap)
    {
        var c = Math.Cos(angle);
        var s = Math.Sin(angle);
        double forward = 0;
        for(var i = 0; i < a.px.Length; i++)
        {
            var x = a.px[i] - center.x;
            var y = a.py[i] - center.y;
            forward += Distance(b, center.x + x * c - y * s + dx, center.y + x * s + y * c + dy, a.image.colors[a.pid[i]], cap);
        }
        double backward = 0;
        for(var i = 0; i < b.px.Length; i++)
        {
            var x = b.px[i] - center.x - dx;
            var y = b.py[i] - center.y - dy;
            backward += Distance(a, center.x + x * c + y * s, center.y - x * s + y * c, b.image.colors[b.pid[i]], cap);
        }
        return forward / a.px.Length + backward / b.px.Length + Math.Abs(angle) * AngleCost;
    }

    static double Distance(Features f, double x, double y, Color32 color, double cap)
    {
        var gx = Math.Min(f.w - 1, Math.Max(0, (int)Math.Floor(x) - f.x0));
        var gy = Math.Min(f.h - 1, Math.Max(0, (int)Math.Floor(y) - f.y0));
        var cell = f.nearest[gy * f.w + gx];
        var ix = cell % f.w;
        var iy = cell / f.w;
        var dx = x - (f.x0 + ix + 0.5);
        var dy = y - (f.y0 + iy + 0.5);
        var other = f.image.colors[f.image.ids[(iy + f.y0 - f.image.origin.y) * f.image.width + ix + f.x0 - f.image.origin.x]];
        var diff = (Math.Abs(color.r - other.r) + Math.Abs(color.g - other.g) + Math.Abs(color.b - other.b)) / 765.0;
        return Math.Min(dx * dx + dy * dy, cap) + diff * ColorCost;
    }

    static Features Build(Image image)
    {
        var pad = Mathf.Clamp(Mathf.Max(image.width, image.height) / 2, 4, 64);
        var f = new Features
        {
            image = image,
            x0 = image.origin.x - pad,
            y0 = image.origin.y - pad,
            w = image.width + pad * 2,
            h = image.height + pad * 2
        };
        f.nearest = new int[f.w * f.h];
        var total = 0;
        for(var i = 0; i < f.nearest.Length; i++) f.nearest[i] = -1;
        for(var y = 0; y < image.height; y++)
        {
            for(var x = 0; x < image.width; x++)
            {
                if(image.ids[y * image.width + x] == 0) continue;
                var cell = (y + pad) * f.w + x + pad;
                f.nearest[cell] = cell;
                total++;
            }
        }
        for(var pass = 0; pass < 2; pass++)
        {
            for(var y = 0; y < f.h; y++)
            {
                for(var x = 0; x < f.w; x++) Spread(f, x, y, -1, -1);
                for(var x = f.w - 1; x >= 0; x--) Spread(f, x, y, 1, -1);
            }
            for(var y = f.h - 1; y >= 0; y--)
            {
                for(var x = 0; x < f.w; x++) Spread(f, x, y, -1, 1);
                for(var x = f.w - 1; x >= 0; x--) Spread(f, x, y, 1, 1);
            }
        }

        var count = Mathf.Min(total, MaxFitPoints);
        f.px = new double[count];
        f.py = new double[count];
        f.pid = new int[count];
        var seen = 0;
        var taken = 0;
        for(var i = 0; i < image.ids.Length; i++)
        {
            if(image.ids[i] == 0) continue;
            if(taken < count && (long)seen * count >= (long)taken * total)
            {
                f.px[taken] = image.origin.x + i % image.width + 0.5;
                f.py[taken] = image.origin.y + i / image.width + 0.5;
                f.pid[taken] = image.ids[i];
                taken++;
            }
            seen++;
        }
        return f;
    }

    static void Spread(Features f, int x, int y, int sx, int sy)
    {
        Take(f, x, y, x + sx, y);
        Take(f, x, y, x, y + sy);
        Take(f, x, y, x + sx, y + sy);
    }

    static void Take(Features f, int x, int y, int nx, int ny)
    {
        if(nx < 0 || ny < 0 || nx >= f.w || ny >= f.h) return;
        var candidate = f.nearest[ny * f.w + nx];
        if(candidate < 0) return;
        var index = y * f.w + x;
        var current = f.nearest[index];
        if(current < 0 || Squared(candidate, f.w, x, y) < Squared(current, f.w, x, y)) f.nearest[index] = candidate;
    }

    static int Squared(int cell, int w, int x, int y)
    {
        var dx = cell % w - x;
        var dy = cell / w - y;
        return dx * dx + dy * dy;
    }
}
#endif
