#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class PixelTweens
{
    struct Target
    {
        public PixelArtAsset art;
        public PixelTween tween;
    }

    static readonly HashSet<PixelArtAsset> suspended = new HashSet<PixelArtAsset>();

    public static PixelTween Find(PixelArtAsset art, int frame)
    {
        if(art == null) return null;
        PixelTween ending = null;
        for(var i = 0; i < art.tweens.Count; i++)
        {
            var t = art.tweens[i];
            if(!t.Contains(frame)) continue;
            if(t.end != frame) return t;
            ending = t;
        }
        return ending;
    }

    public static PixelTween FindInner(PixelArtAsset art, int frame)
    {
        if(art == null) return null;
        for(var i = 0; i < art.tweens.Count; i++)
            if(art.tweens[i].IsInner(frame)) return art.tweens[i];
        return null;
    }

    public static bool Touches(List<PixelArtAsset> arts, int frame)
    {
        for(var i = 0; i < arts.Count; i++)
            if(Find(arts[i], frame) != null) return true;
        return false;
    }

    public static float Duration(PixelCanvas canvas, PixelTween tween)
    {
        var total = 0f;
        for(var i = tween.start; i < tween.end; i++) total += canvas.FrameDuration(i);
        return total;
    }

    public static bool Create(PixelCanvas canvas, PixelLayer layer, int from, int to, int between)
    {
        if(canvas == null) return false;
        if(layer == null) return Refuse("Select the layer with the key frames first.");
        PixelArtOps.Flush();
        if(layer.art == null) return Refuse("Smart frames need a Pixel Art asset layer. Draw something on the layer or convert its PNG first.");
        if(from < 0 || to >= canvas.FrameCount || to <= from) return Refuse("Pick two different key frames: 'From' has to be before 'To'.");
        var gap = to - from - 1;
        between = Mathf.Max(gap, between);
        if(between < 1) return Refuse("Set at least one frame between the keys.");

        var whole = canvas.smartFrames == PixelCanvas.SmartFrameScope.Canvas;
        var before = PixelTimeline.Capture(canvas);
        var arts = PixelArtOps.Arts(canvas);
        for(var i = 0; i < arts.Count; i++) AssetPixelStore.Materialize(arts[i], canvas.FrameCount);

        var targets = new List<PixelArtAsset>();
        for(var i = 0; i < arts.Count; i++)
        {
            if(whole ? arts[i].HasPixels(arts[i].frames[from]) || arts[i].HasPixels(arts[i].frames[to]) : arts[i] == layer.art) targets.Add(arts[i]);
        }
        if(targets.Count == 0) return Refuse("Both key frames are empty.");

        var drawn = false;
        for(var i = 0; i < targets.Count; i++)
        {
            var art = targets[i];
            if(!whole && (!art.HasPixels(art.frames[from]) || !art.HasPixels(art.frames[to]))) return Refuse("Both key frames need pixels on this layer.");
            for(var k = 0; k < art.tweens.Count; k++)
                if(art.tweens[k].start < to && art.tweens[k].end > from) return Refuse("There are already smart frames in this range.");
            for(var f = from + 1; f < to; f++)
                if(art.HasPixels(art.frames[f]) && !AssetPixelStore.SameData(art.frames[f], art.frames[from])) drawn = true;
        }
        if(drawn && !EditorUtility.DisplayDialog("Pixel Art", "Frames between " + (from + 1) + " and " + (to + 1) + " already have pixels. Replace them with smart frames?", "Replace", "Cancel")) return false;

        var changed = new List<Target>();
        Insert(canvas, arts, to, between - gap, changed);
        var end = from + between + 1;
        for(var i = 0; i < targets.Count; i++)
        {
            var tween = new PixelTween { start = from, end = end, wholeCanvas = whole };
            targets[i].tweens.Add(tween);
            Mark(changed, targets[i], tween);
        }
        Finish(canvas, arts, changed);
        PixelHistory.RecordTimeline(canvas, before);
        return true;
    }

    public static void SetBetween(PixelCanvas canvas, PixelArtAsset art, PixelTween tween, int between)
    {
        PixelArtOps.Flush();
        if(!art.tweens.Contains(tween)) return;
        between = Mathf.Max(1, between);
        var diff = between - tween.Between;
        if(diff == 0) return;
        var before = PixelTimeline.Capture(canvas);
        var arts = PixelArtOps.Arts(canvas);
        for(var i = 0; i < arts.Count; i++) AssetPixelStore.Materialize(arts[i], canvas.FrameCount);
        var total = Duration(canvas, tween);
        var changed = new List<Target>();
        if(diff > 0)
        {
            Insert(canvas, arts, tween.end, diff, changed);
        }
        else
        {
            var first = tween.end + diff;
            if(LosesPixels(arts, first, tween.end) &&
               !EditorUtility.DisplayDialog("Pixel Art", "Frames " + (first + 1) + " - " + tween.end + " will be deleted on ALL layers, and some layers have their own drawings there.", "Delete", "Cancel")) return;
            for(var i = tween.end - 1; i >= first; i--) Remove(canvas, arts, i, changed);
        }
        Spread(canvas, tween, total);
        Finish(canvas, arts, changed);
        PixelHistory.RecordTimeline(canvas, before);
    }

    public static void SetDuration(PixelCanvas canvas, PixelTween tween, float seconds)
    {
        PixelArtOps.Flush();
        var before = PixelTimeline.Capture(canvas);
        Spread(canvas, tween, seconds);
        PixelArtOps.SetCanvasFrame(canvas, canvas.frame, true);
        PixelHistory.RecordTimeline(canvas, before);
    }

    public static void Change(PixelCanvas canvas, PixelArtAsset art, PixelTween tween, bool shared, System.Action<PixelTween> change)
    {
        PixelArtOps.Flush();
        if(!art.tweens.Contains(tween)) return;
        var before = PixelTimeline.Capture(canvas);
        var changed = new List<Target>();
        var group = Group(canvas, art, tween);
        for(var i = 0; i < group.Count; i++)
        {
            if(!shared && group[i].tween != tween) continue;
            change(group[i].tween);
            changed.Add(group[i]);
        }
        Finish(canvas, new List<PixelArtAsset>(), changed);
        PixelHistory.RecordTimeline(canvas, before);
    }

    public static void Dissolve(PixelCanvas canvas, PixelArtAsset art, PixelTween tween)
    {
        PixelArtOps.Flush();
        if(!art.tweens.Contains(tween)) return;
        var before = PixelTimeline.Capture(canvas);
        var group = Group(canvas, art, tween);
        for(var i = 0; i < group.Count; i++)
        {
            group[i].art.tweens.Remove(group[i].tween);
            PixelArtOps.Save(group[i].art);
        }
        PixelArtOps.SetCanvasFrame(canvas, canvas.frame, true);
        PixelHistory.RecordTimeline(canvas, before);
    }

    public static bool IsHidden(List<PixelArtAsset> arts, int frame)
    {
        for(var i = 0; i < arts.Count; i++)
        {
            var tween = FindInner(arts[i], frame);
            if(tween != null && tween.collapsed) return true;
        }
        return false;
    }

    public static void SetCollapsed(List<PixelArtAsset> arts, int first, int last, bool collapsed)
    {
        for(var i = 0; i < arts.Count; i++)
        {
            var changed = false;
            for(var k = 0; k < arts[i].tweens.Count; k++)
            {
                var t = arts[i].tweens[k];
                if(t.start >= last || t.end <= first || t.collapsed == collapsed) continue;
                t.collapsed = collapsed;
                changed = true;
            }
            if(changed) PixelArtOps.Save(arts[i]);
        }
    }

    public static void RestoreStroke(PixelTimelineState state)
    {
        for(var i = 0; i < state.arts.Count; i++) suspended.Add(state.arts[i].art);
        PixelCanvasEditing.SaveAll();
        suspended.Clear();
        PixelTimeline.Restore(state);
    }

    public static PixelTimelineState SplitForStroke(PixelCanvas canvas, PixelArtAsset art, int index)
    {
        var inner = FindInner(art, index);
        if(inner != null)
        {
            var group = Group(canvas, art, inner);
            var state = PixelTimeline.Capture(canvas, group.ConvertAll(g => g.art));
            for(var i = 0; i < group.Count; i++)
            {
                Split(group[i].art, group[i].tween, index);
                EditorUtility.SetDirty(group[i].art);
            }
            return state;
        }

        if(Find(art, index) != null)
        {
            var empty = index < art.frames.Count && !art.HasPixels(art.frames[index]);
            return empty ? PixelTimeline.Capture(canvas, new List<PixelArtAsset> { art }) : null;
        }
        var shared = FindShared(canvas, art, index);
        if(shared == null || !CanAdopt(art, shared, index)) return null;
        var before = PixelTimeline.Capture(canvas, new List<PixelArtAsset> { art });
        var tween = shared.Clone();
        tween.overrideAngle = false;
        tween.overridePivot = false;
        tween.hasHint = false;
        art.tweens.Add(tween);
        EditorUtility.SetDirty(art);
        return before;
    }

    public static void RemoveFrames(PixelCanvas canvas, List<PixelArtAsset> arts, List<int> frames)
    {
        var changed = new List<Target>();
        for(var i = frames.Count - 1; i >= 0; i--) Remove(canvas, arts, frames[i], changed);
        Regenerate(canvas, changed);
    }

    public static void Shift(PixelArtAsset art, int index, int count)
    {
        ShiftInsert(art, index, count, new List<Target>());
    }

    public static void FrameRemoved(PixelCanvas canvas, List<PixelArtAsset> arts, int index)
    {
        var changed = new List<Target>();
        for(var i = 0; i < arts.Count; i++) ShiftRemove(arts[i], index, changed);
        Regenerate(canvas, changed);
        for(var i = 0; i < arts.Count; i++) PixelArtOps.Save(arts[i]);
    }

    public static bool WillChange(PixelCanvas canvas, PixelArtAsset art, int index, PixelData data)
    {
        if(suspended.Contains(art)) return false;
        var touched = FindShared(canvas, art, index) != null;
        var frames = LinkedFrames(art, index);
        for(var i = 0; i < frames.Count; i++) touched |= Find(art, frames[i]) != null;
        if(!touched) return false;
        return !SameContent(Read(art, index), data);
    }

    public static void FrameSaved(PixelCanvas canvas, PixelArtAsset art, int index)
    {
        var changed = new List<Target>();
        SplitForStroke(canvas, art, index);
        MarkKeys(art, LinkedFrames(art, index), changed);
        Regenerate(canvas, changed);
    }

    public static void KeysChanged(PixelCanvas canvas, PixelArtAsset art, List<int> frames)
    {
        var changed = new List<Target>();
        MarkKeys(art, frames, changed);
        Regenerate(canvas, changed);
    }

    public static void Rebuild(PixelCanvas canvas, PixelArtAsset art, List<PixelTween> tweens)
    {
        var changed = new List<Target>();
        for(var i = 0; i < tweens.Count; i++) Mark(changed, art, tweens[i]);
        Regenerate(canvas, changed);
    }

    static void MarkKeys(PixelArtAsset art, List<int> frames, List<Target> changed)
    {
        for(var i = 0; i < art.tweens.Count; i++)
            if(frames.Contains(art.tweens[i].start) || frames.Contains(art.tweens[i].end)) Mark(changed, art, art.tweens[i]);
    }

    static List<int> LinkedFrames(PixelArtAsset art, int index)
    {
        var frames = new List<int> { index };
        if(index >= art.frames.Count || art.frames[index].link == 0) return frames;
        for(var i = 0; i < art.frames.Count; i++)
            if(i != index && art.frames[i].link == art.frames[index].link) frames.Add(i);
        return frames;
    }

    public static bool SpansCanvas(PixelArtAsset art, int frame)
    {
        var tween = Find(art, frame);
        return tween != null && tween.wholeCanvas;
    }

    public static void InsertKey(PixelArtAsset art, int index)
    {
        var inner = FindInner(art, index - 1);
        if(inner != null) Split(art, inner, index - 1);
        ShiftInsert(art, index, 1, new List<Target>());
        for(var i = 0; i < art.tweens.Count; i++)
            if(art.tweens[i].start == index - 1) art.tweens[i].start = index;
    }

    public static void InsertInside(PixelCanvas canvas, PixelArtAsset art, int index)
    {
        var changed = new List<Target>();
        ShiftInsert(art, index, 1, changed);
        Regenerate(canvas, changed);
    }

    public static AnimationCurve CutCurve(AnimationCurve curve, float a, float b)
    {
        if(curve == null || curve.length == 0) return AnimationCurve.Linear(0, 0, 1, 1);
        var from = curve.Evaluate(a);
        var range = curve.Evaluate(b) - from;
        if(Mathf.Abs(range) < 0.001f) return AnimationCurve.Linear(0, 0, 1, 1);
        var scale = (b - a) / range;
        var keys = new List<Keyframe>();
        keys.Add(CutKey(curve, a, a, b, from, range, scale));
        var source = curve.keys;
        for(var i = 0; i < source.Length; i++)
        {
            var k = source[i];
            if(k.time <= a + 0.0005f || k.time >= b - 0.0005f) continue;
            keys.Add(new Keyframe((k.time - a) / (b - a), (k.value - from) / range, k.inTangent * scale, k.outTangent * scale));
        }
        keys.Add(CutKey(curve, b, a, b, from, range, scale));
        return new AnimationCurve(keys.ToArray());
    }

    static Keyframe CutKey(AnimationCurve curve, float time, float a, float b, float from, float range, float scale)
    {
        const float Step = 0.0005f;
        var left = Mathf.Max(a, time - Step);
        var right = Mathf.Min(b, time + Step);
        var slope = (curve.Evaluate(right) - curve.Evaluate(left)) / (right - left) * scale;
        return new Keyframe((time - a) / (b - a), (curve.Evaluate(time) - from) / range, slope, slope);
    }

    static void Split(PixelArtAsset art, PixelTween tween, int index)
    {
        var at = (index - tween.start) / (float)(tween.end - tween.start);
        var part = tween.Evaluate(at);
        double? angle = null;
        if(!tween.overrideAngle)
        {
            var plan = PlanOf(art, tween);
            if(plan != null) angle = plan.MainAngle * Mathf.Rad2Deg;
        }
        var right = tween.Clone();
        right.start = index;
        right.hasHint = angle.HasValue;
        right.hintAngle = (float)((angle ?? 0) * (1 - part));
        right.curve = CutCurve(tween.curve, at, 1);
        right.angle = tween.angle * (1 - part);
        tween.end = index;
        tween.curve = CutCurve(tween.curve, 0, at);
        tween.angle *= part;
        tween.hasHint = angle.HasValue;
        tween.hintAngle = (float)((angle ?? 0) * part);
        if(right.Between > 0) art.tweens.Add(right);
        if(tween.Between <= 0) art.tweens.Remove(tween);
    }

    static bool CanAdopt(PixelArtAsset art, PixelTween shared, int index)
    {
        if(index != shared.start && index != shared.end) return false;
        if(art.frames.Count <= shared.end) return false;
        for(var i = 0; i < art.tweens.Count; i++)
            if(art.tweens[i].start < shared.end && art.tweens[i].end > shared.start) return false;
        for(var f = shared.start + 1; f < shared.end; f++)
            if(art.HasPixels(art.frames[f])) return false;
        return true;
    }

    static PixelTween FindShared(PixelCanvas canvas, PixelArtAsset art, int index)
    {
        var layers = canvas.GetComponentsInChildren<PixelLayer>(true);
        for(var i = 0; i < layers.Length; i++)
        {
            if(layers[i].art == null || layers[i].art == art) continue;
            var tween = Find(layers[i].art, index);
            if(tween != null && tween.wholeCanvas) return tween;
        }
        return null;
    }

    static List<Target> Group(PixelCanvas canvas, PixelArtAsset art, PixelTween tween)
    {
        var group = new List<Target>();
        Mark(group, art, tween);
        if(!tween.wholeCanvas) return group;
        var layers = canvas.GetComponentsInChildren<PixelLayer>(true);
        for(var i = 0; i < layers.Length; i++)
        {
            var other = layers[i].art;
            if(other == null || other == art) continue;
            for(var k = 0; k < other.tweens.Count; k++)
            {
                var t = other.tweens[k];
                if(t.wholeCanvas && t.start == tween.start && t.end == tween.end) Mark(group, other, t);
            }
        }
        return group;
    }

    static void Insert(PixelCanvas canvas, List<PixelArtAsset> arts, int index, int count, List<Target> changed)
    {
        if(count <= 0) return;
        for(var i = 0; i < arts.Count; i++)
        {
            for(var k = 0; k < count; k++) arts[i].frames.Insert(index, AssetPixelStore.Link(arts[i].frames[index - 1]));
            ShiftInsert(arts[i], index, count, changed);
        }
        var duration = canvas.FrameDuration(index - 1);
        for(var k = 0; k < count; k++) canvas.frameDurations.Insert(index, duration);
    }

    static void Remove(PixelCanvas canvas, List<PixelArtAsset> arts, int index, List<Target> changed)
    {
        for(var i = 0; i < arts.Count; i++)
        {
            AssetPixelStore.ReleaseFrame(arts[i], arts[i].frames[index]);
            arts[i].frames.RemoveAt(index);
            ShiftRemove(arts[i], index, changed);
        }
        canvas.frameDurations.RemoveAt(index);
    }

    static void ShiftInsert(PixelArtAsset art, int index, int count, List<Target> changed)
    {
        for(var i = 0; i < art.tweens.Count; i++)
        {
            var t = art.tweens[i];
            if(index > t.end) continue;
            t.end += count;
            if(index <= t.start) t.start += count;
            else Mark(changed, art, t);
        }
    }

    static void ShiftRemove(PixelArtAsset art, int index, List<Target> changed)
    {
        for(var i = art.tweens.Count - 1; i >= 0; i--)
        {
            var t = art.tweens[i];
            if(index > t.end) continue;
            var key = index == t.start || index == t.end;
            var inner = t.IsInner(index);
            t.end--;
            if(index < t.start) t.start--;
            if(key || t.Between < 1) art.tweens.RemoveAt(i);
            else if(inner) Mark(changed, art, t);
        }
    }

    static bool LosesPixels(List<PixelArtAsset> arts, int from, int to)
    {
        for(var i = 0; i < arts.Count; i++)
        {
            var art = arts[i];
            for(var f = from; f < to; f++)
            {
                if(!art.HasPixels(art.frames[f]) || FindInner(art, f) != null) continue;
                if(!AssetPixelStore.SameData(art.frames[f], art.frames[from - 1])) return true;
            }
        }
        return false;
    }

    static void Spread(PixelCanvas canvas, PixelTween tween, float seconds)
    {
        var each = Mathf.Max(0.01f, seconds / (tween.end - tween.start));
        while(canvas.frameDurations.Count < tween.end) canvas.frameDurations.Add(0.1f);
        for(var i = tween.start; i < tween.end; i++) canvas.frameDurations[i] = each;
    }

    static void Mark(List<Target> list, PixelArtAsset art, PixelTween tween)
    {
        for(var i = 0; i < list.Count; i++)
            if(list[i].tween == tween) return;
        list.Add(new Target { art = art, tween = tween });
    }

    static void Finish(PixelCanvas canvas, List<PixelArtAsset> arts, List<Target> changed)
    {
        Regenerate(canvas, changed);
        for(var i = 0; i < arts.Count; i++) PixelArtOps.Save(arts[i]);
        PixelArtOps.SetCanvasFrame(canvas, canvas.frame, true);
    }

    static void Regenerate(PixelCanvas canvas, List<Target> targets)
    {
        for(var i = 0; i < targets.Count; i++)
        {
            var art = targets[i].art;
            if(!art.tweens.Contains(targets[i].tween)) continue;
            Generate(canvas, art, targets[i].tween);
            PixelArtOps.Save(art);
            Present(art);
        }
    }

    static void Generate(PixelCanvas canvas, PixelArtAsset art, PixelTween tween)
    {
        AssetPixelStore.Materialize(art, tween.end + 1);
        var plan = PlanOf(art, tween);
        var still = plan == null ? Read(art, tween.start) : default(PixelData);
        for(var f = tween.start + 1; f < tween.end; f++)
        {
            art.frames[f].link = 0;
            var s = tween.Evaluate((f - tween.start) / (float)(tween.end - tween.start));
            AssetPixelStore.Put(art, f, plan == null ? still : plan.Render(s, canvas.EffectiveMaxSize));
        }
    }

    class CachedPlan
    {
        public PixelArtAsset.FrameData from;
        public PixelArtAsset.FrameData to;
        public Vector2Int fromOrigin;
        public Vector2Int toOrigin;
        public PixelTween settings;
        public PixelTweenPlan plan;
    }

    static readonly List<CachedPlan> plans = new List<CachedPlan>();

    static PixelTweenPlan PlanOf(PixelArtAsset art, PixelTween tween)
    {
        if(tween.end >= art.frames.Count) return null;
        var first = art.frames[tween.start];
        var last = art.frames[tween.end];
        var from = art.DataOf(first);
        var to = art.DataOf(last);
        for(var i = 0; i < plans.Count; i++)
        {
            var cached = plans[i];
            if(from == null || cached.from != from || cached.to != to || cached.fromOrigin != first.origin || cached.toOrigin != last.origin) continue;
            if(SameSettings(cached.settings, tween)) return cached.plan;
        }
        var a = PixelTweenSolver.Read(Read(art, tween.start));
        var b = PixelTweenSolver.Read(Read(art, tween.end));
        if(a == null || b == null) return null;
        var plan = new PixelTweenPlan(a, b, tween);
        if(plans.Count >= 12) plans.RemoveAt(0);
        plans.Add(new CachedPlan { from = from, to = to, fromOrigin = first.origin, toOrigin = last.origin, settings = tween.Clone(), plan = plan });
        return plan;
    }

    static bool SameSettings(PixelTween l, PixelTween r)
    {
        return l.path == r.path && l.overrideAngle == r.overrideAngle && l.angle == r.angle && l.overridePivot == r.overridePivot
               && l.pivot == r.pivot && l.hasHint == r.hasHint && l.hintAngle == r.hintAngle;
    }

    public static void Present(PixelArtAsset art)
    {
        var layers = PixelCanvasSync.Layers();
        for(var i = 0; i < layers.Count; i++)
        {
            var layer = layers[i];
            if(layer == null || layer.art != art) continue;
            if(PixelLayer.IsBeingEdited != null && PixelLayer.IsBeingEdited(layer)) continue;
            layer.Present();
        }
    }

    public static PixelData Read(PixelArtAsset art, int index)
    {
        var data = new PixelData();
        if(index >= art.frames.Count) return data;
        var f = art.frames[index];
        if(!art.HasPixels(f)) return data;
        var size = art.SizeOf(f);
        data.width = size.x;
        data.height = size.y;
        data.origin = f.origin;
        data.pixels = AssetPixelStore.ReadPixels(art, f);
        data.emission = AssetPixelStore.ReadGlow(art, f);
        return data;
    }

    static bool SameContent(PixelData a, PixelData b)
    {
        return Covers(a, b) && Covers(b, a);
    }

    static bool Covers(PixelData a, PixelData b)
    {
        for(var y = 0; y < a.height; y++)
        {
            for(var x = 0; x < a.width; x++)
            {
                var i = y * a.width + x;
                var c = a.pixels[i];
                if(c.a == 0) continue;
                var bx = x + a.origin.x - b.origin.x;
                var by = y + a.origin.y - b.origin.y;
                if(bx < 0 || by < 0 || bx >= b.width || by >= b.height) return false;
                var k = by * b.width + bx;
                var o = b.pixels[k];
                if(c.r != o.r || c.g != o.g || c.b != o.b || c.a != o.a) return false;
                if((a.emission != null ? a.emission[i] : 0) != (b.emission != null ? b.emission[k] : 0)) return false;
            }
        }
        return true;
    }

    static bool Refuse(string message)
    {
        EditorUtility.DisplayDialog("Smart Frames", message, "OK");
        return false;
    }
}
#endif
