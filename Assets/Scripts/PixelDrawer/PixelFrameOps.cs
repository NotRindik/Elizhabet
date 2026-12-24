#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public enum PixelNewFrame { Copy, Empty, Linked }

public static class PixelFrameOps
{
    public static void Add(PixelCanvas canvas, PixelNewFrame kind)
    {
        if(canvas == null) return;
        List<PixelArtAsset> arts;
        var before = Begin(canvas, out arts);
        var current = Mathf.Clamp(canvas.frame, 0, canvas.FrameCount - 1);
        var index = current + 1;
        var layer = PixelArtOps.SelectedLayer();
        var active = layer != null && layer.Root == canvas ? layer.art : null;
        for(var i = 0; i < arts.Count; i++)
        {
            var art = arts[i];
            var source = art.frames[current];
            var chosen = art == active || active == null || PixelTweens.SpansCanvas(art, current);
            var chained = source.link != 0 && (art != active || kind == PixelNewFrame.Linked);
            var stretched = !chosen && !chained && PixelTweens.Find(art, current) != null && PixelTweens.Find(art, index) != null;
            PixelArtAsset.Frame frame;
            if(chained || (chosen && kind == PixelNewFrame.Linked))
            {
                if(source.link == 0) source.link = NextLink(art);
                frame = AssetPixelStore.Link(source);
            }
            else if(kind == PixelNewFrame.Empty && !stretched)
            {
                frame = new PixelArtAsset.Frame();
            }
            else
            {
                frame = AssetPixelStore.Link(source);
                frame.link = 0;
            }
            if(!stretched) PixelTweens.InsertKey(art, index);
            art.frames.Insert(index, frame);
            if(stretched) PixelTweens.InsertInside(canvas, art, index);
        }
        canvas.frameDurations.Insert(index, canvas.FrameDuration(current));
        End(canvas, arts, before, index);
    }

    public static bool IsChain(PixelArtAsset art, List<int> frames)
    {
        if(art == null || frames[frames.Count - 1] >= art.frames.Count) return false;
        var link = art.frames[frames[0]].link;
        for(var i = 1; i < frames.Count; i++)
            if(art.frames[frames[i]].link != link) return false;
        return link != 0;
    }

    public static bool Link(PixelCanvas canvas, PixelLayer layer, List<int> frames)
    {
        if(layer == null || layer.art == null) return Refuse("Select a Pixel Art layer first: a chain belongs to one layer.");
        if(frames.Count < 2) return Refuse("Select at least two frames: click the first one and Shift+click the last one.");
        List<PixelArtAsset> arts;
        var before = Begin(canvas, out arts);
        var art = layer.art;
        PixelArtAsset.Frame source = null;
        for(var i = 0; i < frames.Count; i++)
        {
            if(PixelTweens.FindInner(art, frames[i]) != null) return Refuse("There are smart frames in the selection. Use 'Make normal' on them first.");
            var frame = art.frames[frames[i]];
            if(source == null && art.HasPixels(frame)) source = frame;
        }
        if(source == null) return Refuse("All selected frames are empty on this layer.");
        if(source.link == 0) source.link = NextLink(art);
        for(var i = 0; i < frames.Count; i++)
        {
            if(art.frames[frames[i]] == source) continue;
            var duration = art.frames[frames[i]].duration;
            art.frames[frames[i]] = AssetPixelStore.Link(source);
            art.frames[frames[i]].duration = duration;
        }
        AssetPixelStore.Compact(art);
        PixelTweens.KeysChanged(canvas, art, frames);
        PixelTweens.Present(art);
        End(canvas, arts, before, canvas.frame);
        return true;
    }

    public static void Unlink(PixelCanvas canvas, PixelLayer layer, List<int> frames)
    {
        if(layer == null || layer.art == null) return;
        List<PixelArtAsset> arts;
        var before = Begin(canvas, out arts);
        for(var i = 0; i < frames.Count; i++) layer.art.frames[frames[i]].link = 0;
        End(canvas, arts, before, canvas.frame);
    }

    static int NextLink(PixelArtAsset art)
    {
        var max = 0;
        for(var i = 0; i < art.frames.Count; i++) max = Mathf.Max(max, art.frames[i].link);
        return max + 1;
    }

    public static List<int> WithSpans(List<PixelArtAsset> arts, List<int> frames)
    {
        var set = new HashSet<int>(frames);
        var grown = true;
        while(grown)
        {
            grown = false;
            for(var i = 0; i < arts.Count; i++)
            {
                for(var k = 0; k < arts[i].tweens.Count; k++)
                {
                    var tween = arts[i].tweens[k];
                    var touched = false;
                    for(var f = tween.start + 1; f < tween.end; f++) touched |= set.Contains(f);
                    if(!touched) continue;
                    for(var f = tween.start; f <= tween.end; f++) grown |= set.Add(f);
                }
            }
        }
        var result = new List<int>(set);
        result.Sort();
        return result;
    }

    public static int SnapGap(List<PixelArtAsset> arts, List<int> moving, int gap, int dir)
    {
        var closed = new List<Vector2Int>();
        for(var i = 0; i < arts.Count; i++)
        {
            for(var k = 0; k < arts[i].tweens.Count; k++)
            {
                var tween = arts[i].tweens[k];
                if(tween.Between > 1 && !moving.Contains(tween.start + 1)) closed.Add(new Vector2Int(tween.start + 2, tween.end - 1));
            }
        }
        closed.Sort((l, r) => l.x.CompareTo(r.x));
        for(var i = 0; i < closed.Count; i++)
        {
            var from = closed[i].x;
            var to = closed[i].y;
            while(i + 1 < closed.Count && closed[i + 1].x <= to + 1)
            {
                i++;
                to = Mathf.Max(to, closed[i].y);
            }
            if(gap < from || gap > to) continue;
            if(dir < 0) return from - 1;
            if(dir > 0) return to + 1;
            return gap - from < to - gap ? from - 1 : to + 1;
        }
        return gap;
    }

    static void Reattach(PixelCanvas canvas, PixelArtAsset art, List<PixelArtAsset.Frame> old, int[] places, bool single)
    {
        var inner = new bool[places.Length];
        var spans = new List<PixelTween>(art.tweens);
        spans.Sort((l, r) => places[l.start + 1].CompareTo(places[r.start + 1]));
        var keys = new List<PixelArtAsset.Frame>();
        var counts = new List<int>();
        for(var i = 0; i < spans.Count; i++)
        {
            var tween = spans[i];
            keys.Add(old[tween.start]);
            keys.Add(old[tween.end]);
            counts.Add(tween.Between);
            var first = places[tween.start + 1];
            var last = places[tween.end - 1];
            if(single && first != tween.start + 1) tween.wholeCanvas = false;
            tween.start = first - 1;
            tween.end = last + 1;
            for(var f = first; f <= last; f++) inner[f] = true;
        }
        for(var i = 0; i < spans.Count; i++)
        {
            if(spans[i].start >= 0 && !inner[spans[i].start]) continue;
            spans[i].start++;
            inner[spans[i].start] = false;
        }
        for(var i = 0; i < spans.Count; i++)
        {
            if(spans[i].end < places.Length && !inner[spans[i].end]) continue;
            spans[i].end--;
            inner[spans[i].end] = false;
        }
        var changed = new List<PixelTween>();
        for(var i = 0; i < spans.Count; i++)
        {
            var tween = spans[i];
            if(tween.Between < 1)
            {
                art.tweens.Remove(tween);
                continue;
            }
            var from = art.frames[tween.start];
            var to = art.frames[tween.end];
            if(from == keys[i * 2] && to == keys[i * 2 + 1] && tween.Between == counts[i]) continue;
            if(single) tween.wholeCanvas = false;
            if(from != keys[i * 2] || to != keys[i * 2 + 1]) tween.hasHint = false;
            if(art.HasPixels(from) && art.HasPixels(to)) changed.Add(tween);
        }
        PixelTweens.Rebuild(canvas, art, changed);
    }

    public static List<int> Move(PixelCanvas canvas, List<int> frames, int dir)
    {
        var arts = PixelArtOps.Arts(canvas);
        frames = WithSpans(arts, frames);
        var gap = dir < 0 ? frames[0] - 1 : frames[frames.Count - 1] + 2;
        if(gap < 0 || gap > canvas.FrameCount) return null;
        return MoveTo(canvas, null, frames, SnapGap(arts, frames, gap, dir));
    }

    public static List<int> MoveTo(PixelCanvas canvas, PixelArtAsset only, List<int> frames, int gap)
    {
        var order = new List<int>();
        for(var f = 0; f < gap; f++)
            if(!frames.Contains(f)) order.Add(f);
        var first = order.Count;
        order.AddRange(frames);
        for(var f = gap; f < canvas.FrameCount; f++)
            if(!frames.Contains(f)) order.Add(f);
        var same = true;
        for(var i = 0; i < order.Count; i++) same &= order[i] == i;
        if(same) return null;

        List<PixelArtAsset> arts;
        var before = Begin(canvas, out arts);
        var places = new int[order.Count];
        for(var i = 0; i < order.Count; i++) places[order[i]] = i;
        for(var i = 0; i < arts.Count; i++)
        {
            var art = arts[i];
            if(only != null && art != only) continue;
            var old = art.frames;
            art.frames = order.ConvertAll(f => old[f]);
            for(var f = order.Count; f < old.Count; f++) art.frames.Add(old[f]);
            Reattach(canvas, art, old, places, only != null);
        }
        if(only == null)
        {
            var durations = canvas.frameDurations;
            canvas.frameDurations = order.ConvertAll(f => durations[f]);
        }
        var current = only == null || frames.Contains(canvas.frame) ? places[canvas.frame] : canvas.frame;
        End(canvas, arts, before, current);
        var result = new List<int>();
        for(var i = 0; i < frames.Count; i++) result.Add(first + i);
        return result;
    }
    public static bool IsContiguous(List<int> frames)
    {
        return frames.Count > 0 && frames[frames.Count - 1] - frames[0] == frames.Count - 1;
    }

    public static bool Delete(PixelCanvas canvas, List<int> frames)
    {
        if(frames.Count >= canvas.FrameCount) return Refuse("A canvas needs at least one frame. Leave one frame unselected.");
        if(!EditorUtility.DisplayDialog("Pixel Art", "Delete " + frames.Count + " frames on ALL layers?", "Delete", "Cancel")) return false;
        DeleteNow(canvas, frames);
        return true;
    }

    public static void DeleteNow(PixelCanvas canvas, List<int> frames)
    {
        List<PixelArtAsset> arts;
        var before = Begin(canvas, out arts);
        PixelTweens.RemoveFrames(canvas, arts, frames);
        End(canvas, arts, before, Mathf.Min(frames[0], canvas.FrameCount - 1));
    }

    public static List<int> Duplicate(PixelCanvas canvas, List<int> frames, bool reversed)
    {
        List<PixelArtAsset> arts;
        var before = Begin(canvas, out arts);
        var last = frames[frames.Count - 1];
        var index = InsertPoint(arts, last + 1);

        var order = new List<int>(frames);
        var places = new Dictionary<int, int>();
        if(reversed)
        {
            order.Reverse();
            if(index == last + 1 && order.Count > 1)
            {
                places[last] = last;
                order.RemoveAt(0);
            }
        }
        for(var i = 0; i < order.Count; i++) places[order[i]] = index + i;

        for(var i = 0; i < arts.Count; i++)
        {
            var art = arts[i];
            var copies = new List<PixelArtAsset.Frame>();
            for(var k = 0; k < order.Count; k++) copies.Add(AssetPixelStore.Link(art.frames[order[k]]));
            var spans = new List<PixelTween>();
            for(var k = 0; k < art.tweens.Count; k++)
            {
                var tween = art.tweens[k];
                if(!Covers(places, tween)) continue;
                var copy = reversed ? Mirror(tween) : tween.Clone();
                copy.start = Mathf.Min(places[tween.start], places[tween.end]);
                copy.end = Mathf.Max(places[tween.start], places[tween.end]);
                spans.Add(copy);
            }
            PixelTweens.Shift(art, index, order.Count);
            art.frames.InsertRange(index, copies);
            art.tweens.AddRange(spans);
        }

        var durations = new List<float>();
        for(var i = 0; i < order.Count; i++) durations.Add(canvas.FrameDuration(reversed ? Mathf.Max(0, order[i] - (index == last + 1 ? 0 : 1)) : order[i]));
        canvas.frameDurations.InsertRange(index, durations);
        End(canvas, arts, before, index);

        var result = new List<int>();
        for(var i = 0; i < order.Count; i++) result.Add(index + i);
        return result;
    }

    public static bool Reverse(PixelCanvas canvas, List<int> frames)
    {
        if(!IsContiguous(frames)) return Refuse("Select frames in a row, without gaps.");
        var first = frames[0];
        var last = frames[frames.Count - 1];
        if(Cuts(PixelArtOps.Arts(canvas), first, last, first, last)) return Refuse("The selection cuts through smart frames. Select them together with both keys.");
        List<PixelArtAsset> arts;
        var before = Begin(canvas, out arts);
        for(var i = 0; i < arts.Count; i++)
        {
            var art = arts[i];
            art.frames.Reverse(first, frames.Count);
            for(var k = 0; k < art.tweens.Count; k++)
            {
                var tween = art.tweens[k];
                if(tween.start < first || tween.end > last) continue;
                var mirrored = Mirror(tween);
                mirrored.start = first + last - tween.end;
                mirrored.end = first + last - tween.start;
                art.tweens[k] = mirrored;
            }
        }
        canvas.frameDurations.Reverse(first, frames.Count - 1);
        End(canvas, arts, before, first + last - Mathf.Clamp(canvas.frame, first, last));
        return true;
    }

    public static void SetDuration(PixelCanvas canvas, List<int> frames, float seconds)
    {
        List<PixelArtAsset> arts;
        var before = Begin(canvas, out arts);
        for(var i = 0; i < frames.Count; i++) canvas.frameDurations[frames[i]] = Mathf.Max(0.01f, seconds);
        End(canvas, arts, before, canvas.frame);
    }

    static PixelTimelineState Begin(PixelCanvas canvas, out List<PixelArtAsset> arts)
    {
        PixelArtOps.Flush();
        var before = PixelTimeline.Capture(canvas);
        arts = PixelArtOps.Arts(canvas);
        for(var i = 0; i < arts.Count; i++) AssetPixelStore.Materialize(arts[i], canvas.FrameCount);
        return before;
    }

    static void End(PixelCanvas canvas, List<PixelArtAsset> arts, PixelTimelineState before, int frame)
    {
        for(var i = 0; i < arts.Count; i++) PixelArtOps.Save(arts[i]);
        PixelArtOps.SetCanvasFrame(canvas, frame, true);
        PixelHistory.RecordTimeline(canvas, before);
    }

    static int InsertPoint(List<PixelArtAsset> arts, int index)
    {
        for(var i = 0; i < arts.Count; i++)
        {
            for(var k = 0; k < arts[i].tweens.Count; k++)
            {
                var tween = arts[i].tweens[k];
                if(index <= tween.start || index > tween.end) continue;
                index = tween.end + 1;
                i = -1;
                break;
            }
        }
        return index;
    }

    static bool Covers(Dictionary<int, int> places, PixelTween tween)
    {
        for(var f = tween.start; f <= tween.end; f++)
            if(!places.ContainsKey(f)) return false;
        return true;
    }

    static bool Cuts(List<PixelArtAsset> arts, int from, int to, int first, int last)
    {
        for(var i = 0; i < arts.Count; i++)
        {
            for(var k = 0; k < arts[i].tweens.Count; k++)
            {
                var tween = arts[i].tweens[k];
                if(tween.end < from || tween.start > to) continue;
                if(tween.start < first || tween.end > last) return true;
            }
        }
        return false;
    }

    static PixelTween Mirror(PixelTween tween)
    {
        var copy = tween.Clone();
        copy.angle = -tween.angle;
        copy.hintAngle = -tween.hintAngle;
        if(tween.curve == null) return copy;
        var source = tween.curve.keys;
        var keys = new Keyframe[source.Length];
        for(var i = 0; i < source.Length; i++)
        {
            var key = source[source.Length - 1 - i];
            keys[i] = new Keyframe(1 - key.time, 1 - key.value, key.outTangent, key.inTangent, key.outWeight, key.inWeight);
            if(key.weightedMode == WeightedMode.Both) keys[i].weightedMode = WeightedMode.Both;
            else if(key.weightedMode == WeightedMode.In) keys[i].weightedMode = WeightedMode.Out;
            else if(key.weightedMode == WeightedMode.Out) keys[i].weightedMode = WeightedMode.In;
            else keys[i].weightedMode = WeightedMode.None;
        }
        copy.curve = new AnimationCurve(keys);
        return copy;
    }

    static bool Refuse(string message)
    {
        EditorUtility.DisplayDialog("Pixel Art", message, "OK");
        return false;
    }
}
#endif
