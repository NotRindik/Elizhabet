#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

public struct PixelMove
{
    public Vector2 from;
    public Vector2 to;
    public float angle;
    public Vector2 scale;

    public bool IsShift
    {
        get { return angle == 0 && scale == Vector2.one; }
    }

    public bool IsIdentity
    {
        get { return IsShift && from == to; }
    }

    public Vector2 Apply(Vector2 point)
    {
        var x = (point.x - from.x) * scale.x;
        var y = (point.y - from.y) * scale.y;
        var cos = Mathf.Cos(angle * Mathf.Deg2Rad);
        var sin = Mathf.Sin(angle * Mathf.Deg2Rad);
        return to + new Vector2(x * cos - y * sin, x * sin + y * cos);
    }

    public PixelData Apply(PixelData data)
    {
        if(data.width == 0 || data.height == 0 || IsIdentity) return data;
        if(IsShift)
        {
            data.origin += Vector2Int.RoundToInt(to - from);
            return data;
        }
        var rect = Cover(new RectInt(data.origin.x, data.origin.y, data.width, data.height));
        var result = new PixelData { origin = rect.min, width = rect.width, height = rect.height, pixels = new Color32[rect.width * rect.height], emission = new byte[rect.width * rect.height] };
        for(var y = 0; y < rect.height; y++)
        {
            for(var x = 0; x < rect.width; x++)
            {
                var p = Source(rect.xMin + x, rect.yMin + y) - data.origin;
                if(p.x < 0 || p.y < 0 || p.x >= data.width || p.y >= data.height) continue;
                var i = p.y * data.width + p.x;
                result.pixels[y * rect.width + x] = data.pixels[i];
                if(data.emission != null) result.emission[y * rect.width + x] = data.emission[i];
            }
        }
        return result;
    }

    public PixelMask Apply(PixelMask mask)
    {
        if(mask == null || mask.outside || IsIdentity) return mask;
        var rect = Cover(mask.Bounds);
        var result = new PixelMask(rect.xMin, rect.yMin, rect.width, rect.height, false);
        for(var y = 0; y < rect.height; y++)
        {
            for(var x = 0; x < rect.width; x++)
            {
                var p = Source(rect.xMin + x, rect.yMin + y);
                result.bits[y * rect.width + x] = mask.Contains(p.x, p.y);
            }
        }
        return result;
    }

    RectInt Cover(RectInt rect)
    {
        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = new Vector2(float.MinValue, float.MinValue);
        for(var k = 0; k < 4; k++)
        {
            var p = Apply(new Vector2((k & 1) == 0 ? rect.xMin : rect.xMax, (k & 2) == 0 ? rect.yMin : rect.yMax));
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }
        var a = Vector2Int.FloorToInt(min + Vector2.one * 0.001f);
        var b = Vector2Int.CeilToInt(max - Vector2.one * 0.001f);
        return new RectInt(a.x, a.y, Mathf.Max(1, b.x - a.x), Mathf.Max(1, b.y - a.y));
    }

    Vector2Int Source(int px, int py)
    {
        var rad = angle * Mathf.Deg2Rad;
        var cos = System.Math.Cos(rad);
        var sin = System.Math.Sin(rad);
        var vx = px + 0.5 - to.x;
        var vy = py + 0.5 - to.y;
        var x = (vx * cos + vy * sin) / scale.x + from.x;
        var y = (-vx * sin + vy * cos) / scale.y + from.y;
        return new Vector2Int((int)System.Math.Floor(x + 1e-4), (int)System.Math.Floor(y + 1e-4));
    }
}

public class PixelClip
{
    public string name;
    public PixelCanvas canvas;
    public int first;
    public int count;
    public RectInt bounds;
    public readonly List<PixelData> pieces = new List<PixelData>();
    public readonly List<Vector2> centers = new List<Vector2>();
    public readonly Dictionary<int, int> cels = new Dictionary<int, int>();
    public readonly List<PixelTween> tweens = new List<PixelTween>();
    public readonly List<float> durations = new List<float>();
    public readonly List<int> links = new List<int>();

    public static PixelClip Capture(PixelLayer layer, List<int> frames, PixelMask mask)
    {
        var art = layer.art;
        var clip = new PixelClip { name = layer.name, canvas = layer.Root, first = frames[0], count = frames[frames.Count - 1] - frames[0] + 1 };
        var groups = Groups(art, frames, null);
        for(var g = 0; g < groups.Count; g++)
        {
            var piece = Part(PixelTweens.Read(art, groups[g][0]), mask, true);
            if(piece.width == 0) continue;
            for(var i = 0; i < groups[g].Count; i++) clip.cels[groups[g][i] - clip.first] = clip.pieces.Count;
            var rect = new RectInt(piece.origin.x, piece.origin.y, piece.width, piece.height);
            if(clip.pieces.Count == 0) clip.bounds = rect;
            else clip.bounds.SetMinMax(Vector2Int.Min(clip.bounds.min, rect.min), Vector2Int.Max(clip.bounds.max, rect.max));
            clip.pieces.Add(piece);
            clip.centers.Add(CenterOf(piece));
        }
        if(clip.pieces.Count == 0) return null;
        for(var f = clip.first; f < clip.first + clip.count; f++)
        {
            clip.durations.Add(layer.Root.FrameDuration(f));
            clip.links.Add(f < art.frames.Count && frames.Contains(f) ? art.frames[f].link : 0);
        }
        for(var i = 0; i < art.tweens.Count; i++)
        {
            if(!frames.Contains(art.tweens[i].start) || !frames.Contains(art.tweens[i].end)) continue;
            var tween = art.tweens[i].Clone();
            tween.start -= clip.first;
            tween.end -= clip.first;
            tween.wholeCanvas = false;
            clip.tweens.Add(tween);
        }
        return clip;
    }

    public bool TryGetPiece(int frame, out PixelData piece)
    {
        int index;
        piece = default(PixelData);
        if(!cels.TryGetValue(frame, out index)) return false;
        piece = pieces[index];
        return true;
    }

    public static void Cut(PixelArtAsset art, List<int> frames, PixelMask mask)
    {
        var groups = Groups(art, frames, null);
        for(var g = 0; g < groups.Count; g++) Put(art, groups[g], Part(PixelTweens.Read(art, groups[g][0]), mask, false));
    }

    public static void Erase(PixelLayer layer, List<int> frames)
    {
        var canvas = layer.Root;
        PixelArtOps.Flush();
        var before = PixelTimeline.Capture(canvas);
        AssetPixelStore.Materialize(layer.art, canvas.FrameCount);
        Cut(layer.art, frames, PixelSelection.For(canvas));
        PixelTweens.KeysChanged(canvas, layer.art, frames);
        Finish(canvas, layer.art);
        PixelHistory.RecordTimeline(canvas, before);
    }

    public void Drop(PixelCanvas target, PixelArtAsset art, List<int> frames, PixelMove move)
    {
        for(var i = 0; i < art.tweens.Count; i++)
        {
            var tween = art.tweens[i];
            if(frames.Contains(tween.start) && frames.Contains(tween.end) && IsMain(art, tween.start)) Adjust(tween, move);
        }
        var groups = Groups(art, frames, this);
        for(var g = 0; g < groups.Count; g++)
        {
            var frame = groups[g][0];
            PixelData piece;
            if(!TryGetPiece(frame - first, out piece) || PixelTweens.FindInner(art, frame) != null) continue;
            Put(art, groups[g], Merge(PixelTweens.Read(art, frame), move.Apply(piece), target.EffectiveMaxSize));
        }
        PixelTweens.KeysChanged(target, art, frames);
        Finish(target, art);
    }

    public void Place(PixelCanvas target, PixelArtAsset art, int start, PixelMove move)
    {
        var made = new Dictionary<int, int>();
        foreach(var pair in cels)
        {
            var frame = start + pair.Key;
            int same;
            if(made.TryGetValue(pair.Value, out same))
            {
                art.frames[frame].dataIndex = art.frames[same].dataIndex;
                art.frames[frame].origin = art.frames[same].origin;
                continue;
            }
            AssetPixelStore.Put(art, frame, Merge(default(PixelData), move.Apply(pieces[pair.Value]), target.EffectiveMaxSize));
            made[pair.Value] = frame;
        }
        for(var i = 0; i < links.Count; i++) art.frames[start + i].link = links[i];
        var added = new List<PixelTween>();
        for(var i = 0; i < tweens.Count; i++)
        {
            var tween = tweens[i].Clone();
            tween.start += start;
            tween.end += start;
            Adjust(tween, move);
            art.tweens.Add(tween);
            added.Add(tween);
        }
        PixelTweens.Rebuild(target, art, added);
        Finish(target, art);
    }

    static void Finish(PixelCanvas canvas, PixelArtAsset art)
    {
        PixelArtOps.Save(art);
        PixelTweens.Present(art);
        PixelArtOps.SetCanvasFrame(canvas, canvas.frame, false);
    }

    bool IsMain(PixelArtAsset art, int frame)
    {
        PixelData piece;
        return TryGetPiece(frame - first, out piece) && Opaque(piece) > Opaque(PixelTweens.Read(art, frame));
    }

    static void Adjust(PixelTween tween, PixelMove move)
    {
        tween.pivot = move.Apply(tween.pivot);
        if(move.scale.x * move.scale.y >= 0) return;
        tween.angle = -tween.angle;
        tween.hintAngle = -tween.hintAngle;
    }

    static List<List<int>> Groups(PixelArtAsset art, List<int> frames, PixelClip clip)
    {
        var groups = new List<List<int>>();
        var known = new Dictionary<string, List<int>>();
        for(var i = 0; i < frames.Count; i++)
        {
            if(frames[i] >= art.frames.Count) continue;
            var f = art.frames[frames[i]];
            var piece = -1;
            if(clip != null && !clip.cels.TryGetValue(frames[i] - clip.first, out piece)) piece = -1;
            var key = f.dataIndex + ":" + f.origin.x + ":" + f.origin.y + ":" + piece;
            List<int> group;
            if(!known.TryGetValue(key, out group))
            {
                group = new List<int>();
                known[key] = group;
                groups.Add(group);
            }
            if(PixelTweens.FindInner(art, frames[i]) != null) group.Add(frames[i]);
            else group.Insert(0, frames[i]);
        }
        return groups;
    }

    static void Put(PixelArtAsset art, List<int> frames, PixelData data)
    {
        AssetPixelStore.Put(art, frames[0], data);
        var source = art.frames[frames[0]];
        for(var i = 1; i < frames.Count; i++)
        {
            art.frames[frames[i]].dataIndex = source.dataIndex;
            art.frames[frames[i]].origin = source.origin;
        }
        AssetPixelStore.Compact(art);
    }

    static PixelData Part(PixelData data, PixelMask mask, bool inside)
    {
        if(data.width == 0) return data;
        var result = data;
        result.pixels = new Color32[data.pixels.Length];
        result.emission = data.emission != null ? new byte[data.emission.Length] : null;
        for(var i = 0; i < data.pixels.Length; i++)
        {
            var taken = mask == null || mask.Contains(data.origin.x + i % data.width, data.origin.y + i / data.width);
            if(taken != inside) continue;
            result.pixels[i] = data.pixels[i];
            if(data.emission != null) result.emission[i] = data.emission[i];
        }
        return Tight(result, int.MaxValue);
    }

    static PixelData Tight(PixelData data, int maxSize)
    {
        int minX = data.width, minY = data.height, maxX = -1, maxY = -1;
        for(var i = 0; i < data.width * data.height; i++)
        {
            if(data.pixels[i].a == 0 && (data.emission == null || data.emission[i] == 0)) continue;
            minX = Mathf.Min(minX, i % data.width);
            maxX = Mathf.Max(maxX, i % data.width);
            minY = Mathf.Min(minY, i / data.width);
            maxY = Mathf.Max(maxY, i / data.width);
        }
        if(maxX < 0) return default(PixelData);
        var w = maxX - minX + 1;
        var h = maxY - minY + 1;
        if(w > maxSize || h > maxSize) PixelCanvasEditing.LimitHit = true;
        w = Mathf.Min(w, maxSize);
        h = Mathf.Min(h, maxSize);
        if(w == data.width && h == data.height) return data;
        var result = new PixelData { origin = data.origin + new Vector2Int(minX, minY), width = w, height = h, pixels = new Color32[w * h] };
        if(data.emission != null) result.emission = new byte[w * h];
        for(var y = 0; y < h; y++)
        {
            System.Array.Copy(data.pixels, (y + minY) * data.width + minX, result.pixels, y * w, w);
            if(data.emission != null) System.Array.Copy(data.emission, (y + minY) * data.width + minX, result.emission, y * w, w);
        }
        return result;
    }

    static PixelData Merge(PixelData below, PixelData above, int maxSize)
    {
        if(above.width == 0) return below;
        if(below.width == 0) return Tight(above, maxSize);
        var min = Vector2Int.Min(below.origin, above.origin);
        var max = Vector2Int.Max(below.origin + new Vector2Int(below.width, below.height), above.origin + new Vector2Int(above.width, above.height));
        var w = max.x - min.x;
        var result = new PixelData { origin = min, width = w, height = max.y - min.y };
        result.pixels = new Color32[w * result.height];
        result.emission = new byte[w * result.height];
        for(var i = 0; i < below.pixels.Length; i++)
        {
            var to = (i / below.width + below.origin.y - min.y) * w + i % below.width + below.origin.x - min.x;
            result.pixels[to] = below.pixels[i];
            if(below.emission != null) result.emission[to] = below.emission[i];
        }
        for(var i = 0; i < above.pixels.Length; i++)
        {
            if(above.pixels[i].a == 0) continue;
            var to = (i / above.width + above.origin.y - min.y) * w + i % above.width + above.origin.x - min.x;
            result.pixels[to] = above.pixels[i].a == 255 ? above.pixels[i] : PixelFloating.Over(above.pixels[i], result.pixels[to]);
            result.emission[to] = above.emission != null ? above.emission[i] : (byte)0;
        }
        return Tight(result, maxSize);
    }

    static int Opaque(PixelData data)
    {
        var n = 0;
        for(var i = 0; i < data.width * data.height; i++)
            if(data.pixels[i].a != 0) n++;
        return n;
    }

    static Vector2 CenterOf(PixelData data)
    {
        var sum = Vector2.zero;
        var n = 0;
        for(var i = 0; i < data.pixels.Length; i++)
        {
            if(data.pixels[i].a == 0) continue;
            sum += new Vector2(i % data.width + 0.5f, i / data.width + 0.5f);
            n++;
        }
        return data.origin + sum / Mathf.Max(1, n);
    }
}
#endif
