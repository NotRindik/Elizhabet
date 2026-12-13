using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MultiAnimator2
{
    public static class KeyOps
    {
        private const float Tolerance = 0.0005f;

        public static int FindKey(Keyframe[] keys, float time)
        {
            for (int i = 0; i < keys.Length; i++)
                if (Mathf.Abs(keys[i].time - time) < Tolerance)
                    return i;
            return -1;
        }

        public static int FindKey(ObjectReferenceKeyframe[] keys, float time)
        {
            for (int i = 0; i < keys.Length; i++)
                if (Mathf.Abs(keys[i].time - time) < Tolerance)
                    return i;
            return -1;
        }

        public static List<KeyRef> KeysAt(AnimationClip clip, PropertyGroup group, float time)
        {
            var result = new List<KeyRef>();
            if (clip == null || group == null)
                return result;

            foreach (var b in group.Bindings)
            {
                if (group.IsObject)
                {
                    var keys = AnimationUtility.GetObjectReferenceCurve(clip, b);
                    if (keys == null)
                        continue;
                    int i = FindKey(keys, time);
                    if (i >= 0)
                        result.Add(new KeyRef(clip, b, keys[i].time, true));
                }
                else
                {
                    var curve = AnimationUtility.GetEditorCurve(clip, b);
                    if (curve == null)
                        continue;
                    var keys = curve.keys;
                    int i = FindKey(keys, time);
                    if (i >= 0)
                        result.Add(new KeyRef(clip, b, keys[i].time, false));
                }
            }
            return result;
        }

        public static bool Exists(KeyRef key)
        {
            if (key.Clip == null)
                return false;

            if (key.IsObject)
            {
                var keys = AnimationUtility.GetObjectReferenceCurve(key.Clip, key.Binding);
                return keys != null && FindKey(keys, key.Time) >= 0;
            }

            var curve = AnimationUtility.GetEditorCurve(key.Clip, key.Binding);
            return curve != null && FindKey(curve.keys, key.Time) >= 0;
        }

        public static CurveSnapshot Capture(CurveId id)
        {
            var snapshot = new CurveSnapshot();
            if (id.IsObject)
            {
                snapshot.ObjectKeys = AnimationUtility.GetObjectReferenceCurve(id.Clip, id.Binding)
                                      ?? Array.Empty<ObjectReferenceKeyframe>();
            }
            else
            {
                var curve = AnimationUtility.GetEditorCurve(id.Clip, id.Binding);
                if (curve != null)
                {
                    snapshot.Keys = curve.keys;
                    snapshot.PreWrap = curve.preWrapMode;
                    snapshot.PostWrap = curve.postWrapMode;
                }
            }
            return snapshot;
        }

        public static Dictionary<CurveId, CurveSnapshot> Snapshot(IEnumerable<KeyRef> keys)
        {
            var result = new Dictionary<CurveId, CurveSnapshot>();
            foreach (var k in keys)
            {
                var id = k.Curve;
                if (!result.ContainsKey(id))
                    result[id] = Capture(id);
            }
            return result;
        }

        private static Dictionary<CurveId, HashSet<int>> GroupByCurve(IEnumerable<KeyRef> keys)
        {
            var result = new Dictionary<CurveId, HashSet<int>>();
            foreach (var k in keys)
            {
                if (!result.TryGetValue(k.Curve, out var set))
                    result[k.Curve] = set = new HashSet<int>();
                set.Add(k.TimeKey);
            }
            return result;
        }

        public static List<KeyRef> ApplyMove(Dictionary<CurveId, CurveSnapshot> originals,
            IEnumerable<KeyRef> keys, float delta, string undoName) =>
            ApplyRemap(originals, keys, t => Mathf.Max(0f, t + delta), undoName);

        public static List<KeyRef> ApplyScale(Dictionary<CurveId, CurveSnapshot> originals,
            IEnumerable<KeyRef> keys, float pivot, float scale, Func<float, float> snap, string undoName) =>
            ApplyRemap(originals, keys, t => Mathf.Max(0f, snap(pivot + (t - pivot) * scale)), undoName);

        public static List<KeyRef> Reverse(IReadOnlyCollection<KeyRef> keys)
        {
            float min = float.MaxValue, max = float.MinValue;
            foreach (var k in keys)
            {
                min = Mathf.Min(min, k.Time);
                max = Mathf.Max(max, k.Time);
            }
            if (max - min < 0.0001f)
                return new List<KeyRef>(keys);

            var originals = Snapshot(keys);
            var modes = new Dictionary<(CurveId, int), (AnimationUtility.TangentMode left, AnimationUtility.TangentMode right, bool broken)>();
            foreach (var (id, snapshot) in originals)
            {
                if (id.IsObject || snapshot.Keys == null)
                    continue;
                var curve = new AnimationCurve(snapshot.Keys);
                for (int i = 0; i < curve.length; i++)
                {
                    float mirrored = min + max - curve[i].time;
                    modes[(id, TimeKeys.Of(mirrored))] = (AnimationUtility.GetKeyRightTangentMode(curve, i),
                        AnimationUtility.GetKeyLeftTangentMode(curve, i), AnimationUtility.GetKeyBroken(curve, i));
                }
            }

            var result = ApplyRemap(originals, keys, t => Mathf.Max(0f, min + max - t), "Reverse Keys", k =>
            {
                var r = k;
                r.inTangent = -k.outTangent;
                r.outTangent = -k.inTangent;
                r.inWeight = k.outWeight;
                r.outWeight = k.inWeight;
                r.weightedMode = k.weightedMode switch
                {
                    WeightedMode.In => WeightedMode.Out,
                    WeightedMode.Out => WeightedMode.In,
                    _ => k.weightedMode
                };
                return r;
            });

            var touched = new HashSet<CurveId>();
            foreach (var k in result)
                if (!k.IsObject)
                    touched.Add(k.Curve);

            foreach (var id in touched)
            {
                var curve = AnimationUtility.GetEditorCurve(id.Clip, id.Binding);
                if (curve == null)
                    continue;
                for (int i = 0; i < curve.length; i++)
                {
                    if (!modes.TryGetValue((id, TimeKeys.Of(curve[i].time)), out var m))
                        continue;
                    bool selected = false;
                    foreach (var k in result)
                        if (k.Curve.Equals(id) && k.TimeKey == TimeKeys.Of(curve[i].time))
                        {
                            selected = true;
                            break;
                        }
                    if (!selected)
                        continue;
                    AnimationUtility.SetKeyBroken(curve, i, m.broken);
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, m.left);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, m.right);
                }
                FixReversedSteps(curve, result, id, min, max);
                AnimationUtility.SetEditorCurve(id.Clip, id.Binding, curve);
            }

            return result;
        }

        private static void FixReversedSteps(AnimationCurve curve, List<KeyRef> reversed, CurveId id, float min, float max)
        {
            var selected = new HashSet<int>();
            foreach (var k in reversed)
                if (k.Curve.Equals(id))
                    selected.Add(k.TimeKey);

            float frame = 1f / Mathf.Max(1f, id.Clip.frameRate);
            var constant = AnimationUtility.TangentMode.Constant;

            for (int i = curve.length - 2; i >= 0; i--)
            {
                var a = curve[i];
                var b = curve[i + 1];
                if (!selected.Contains(TimeKeys.Of(a.time)) || !selected.Contains(TimeKeys.Of(b.time)))
                    continue;
                if (AnimationUtility.GetKeyLeftTangentMode(curve, i + 1) != constant &&
                    AnimationUtility.GetKeyRightTangentMode(curve, i) != constant)
                    continue;

                AnimationUtility.SetKeyBroken(curve, i, true);
                AnimationUtility.SetKeyRightTangentMode(curve, i, constant);
                AnimationUtility.SetKeyBroken(curve, i + 1, true);
                AnimationUtility.SetKeyLeftTangentMode(curve, i + 1, AnimationUtility.TangentMode.Linear);

                if (b.time - a.time <= frame + 0.0001f)
                    continue;

                int added = curve.AddKey(new Keyframe(a.time + frame, b.value));
                if (added < 0)
                    continue;
                AnimationUtility.SetKeyBroken(curve, added, true);
                AnimationUtility.SetKeyLeftTangentMode(curve, added, constant);
                AnimationUtility.SetKeyRightTangentMode(curve, added, constant);
                reversed.Add(new KeyRef(id.Clip, id.Binding, a.time + frame, false));
            }
        }

        public static List<KeyRef> ApplyRemap(Dictionary<CurveId, CurveSnapshot> originals,
            IEnumerable<KeyRef> keys, Func<float, float> remap, string undoName, Func<Keyframe, Keyframe> adjust = null)
        {
            var moved = new List<KeyRef>();

            foreach (var (id, times) in GroupByCurve(keys))
            {
                if (!originals.TryGetValue(id, out var snapshot))
                    continue;

                Undo.RecordObject(id.Clip, undoName);

                if (id.IsObject)
                {
                    var keep = new List<ObjectReferenceKeyframe>();
                    var move = new SortedDictionary<int, ObjectReferenceKeyframe>();
                    foreach (var k in snapshot.ObjectKeys)
                    {
                        if (!times.Contains(TimeKeys.Of(k.time)))
                        {
                            keep.Add(k);
                            continue;
                        }
                        var m = k;
                        m.time = remap(k.time);
                        move[TimeKeys.Of(m.time)] = m;
                    }

                    keep.RemoveAll(k => move.ContainsKey(TimeKeys.Of(k.time)));
                    foreach (var m in move.Values)
                    {
                        keep.Add(m);
                        moved.Add(new KeyRef(id.Clip, id.Binding, m.time, true));
                    }
                    keep.Sort((a, b) => a.time.CompareTo(b.time));
                    AnimationUtility.SetObjectReferenceCurve(id.Clip, id.Binding, keep.ToArray());
                }
                else
                {
                    var keep = new List<Keyframe>();
                    var move = new SortedDictionary<int, Keyframe>();
                    foreach (var k in snapshot.Keys)
                    {
                        if (!times.Contains(TimeKeys.Of(k.time)))
                        {
                            keep.Add(k);
                            continue;
                        }
                        var m = adjust != null ? adjust(k) : k;
                        m.time = remap(k.time);
                        move[TimeKeys.Of(m.time)] = m;
                    }

                    keep.RemoveAll(k => move.ContainsKey(TimeKeys.Of(k.time)));
                    foreach (var m in move.Values)
                    {
                        keep.Add(m);
                        moved.Add(new KeyRef(id.Clip, id.Binding, m.time, false));
                    }
                    keep.Sort((a, b) => a.time.CompareTo(b.time));
                    var curve = new AnimationCurve(keep.ToArray())
                    {
                        preWrapMode = snapshot.PreWrap,
                        postWrapMode = snapshot.PostWrap
                    };
                    AnimationUtility.SetEditorCurve(id.Clip, id.Binding, curve);
                }

                EditorUtility.SetDirty(id.Clip);
            }

            return moved;
        }

        public static void SetTangents(IEnumerable<KeyRef> keys, AnimationUtility.TangentMode mode)
        {
            foreach (var (id, times) in GroupByCurve(keys))
            {
                if (id.IsObject)
                    continue;
                var curve = AnimationUtility.GetEditorCurve(id.Clip, id.Binding);
                if (curve == null)
                    continue;

                Undo.RecordObject(id.Clip, "Key Interpolation");
                for (int i = 0; i < curve.length; i++)
                {
                    if (!times.Contains(TimeKeys.Of(curve[i].time)))
                        continue;
                    AnimationUtility.SetKeyBroken(curve, i, mode != AnimationUtility.TangentMode.ClampedAuto);
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, mode);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, mode);
                }
                AnimationUtility.SetEditorCurve(id.Clip, id.Binding, curve);
                EditorUtility.SetDirty(id.Clip);
            }
        }

        public static List<KeyRef> Duplicate(IEnumerable<KeyRef> keys, float delta)
        {
            var result = new List<KeyRef>();
            var byClip = new Dictionary<AnimationClip, List<KeyRef>>();
            foreach (var k in keys)
            {
                if (k.Clip == null)
                    continue;
                if (!byClip.TryGetValue(k.Clip, out var list))
                    byClip[k.Clip] = list = new List<KeyRef>();
                list.Add(k);
            }

            foreach (var (clip, list) in byClip)
            {
                var entries = Copy(list);
                if (entries.Count == 0)
                    continue;
                result.AddRange(Paste(entries, clip, entries[0].Time + delta));
            }
            return result;
        }

        public static void Delete(IEnumerable<KeyRef> keys)
        {
            foreach (var (id, times) in GroupByCurve(keys))
            {
                Undo.RecordObject(id.Clip, "Delete Keys");

                if (id.IsObject)
                {
                    var keysArr = AnimationUtility.GetObjectReferenceCurve(id.Clip, id.Binding);
                    if (keysArr == null)
                        continue;
                    var kept = new List<ObjectReferenceKeyframe>();
                    foreach (var k in keysArr)
                        if (!times.Contains(TimeKeys.Of(k.time)))
                            kept.Add(k);
                    AnimationUtility.SetObjectReferenceCurve(id.Clip, id.Binding, kept.ToArray());
                }
                else
                {
                    var curve = AnimationUtility.GetEditorCurve(id.Clip, id.Binding);
                    if (curve == null)
                        continue;
                    var kept = new List<Keyframe>();
                    foreach (var k in curve.keys)
                        if (!times.Contains(TimeKeys.Of(k.time)))
                            kept.Add(k);
                    curve.keys = kept.ToArray();
                    AnimationUtility.SetEditorCurve(id.Clip, id.Binding, curve);
                }

                EditorUtility.SetDirty(id.Clip);
            }
        }

        public static List<ClipboardEntry> Copy(IEnumerable<KeyRef> keys)
        {
            var result = new List<ClipboardEntry>();
            foreach (var k in keys)
            {
                if (k.IsObject)
                {
                    var arr = AnimationUtility.GetObjectReferenceCurve(k.Clip, k.Binding);
                    if (arr == null)
                        continue;
                    int i = FindKey(arr, k.Time);
                    if (i < 0)
                        continue;
                    result.Add(new ClipboardEntry
                        { Binding = k.Binding, IsObject = true, Value = arr[i].value, Time = arr[i].time });
                }
                else
                {
                    var curve = AnimationUtility.GetEditorCurve(k.Clip, k.Binding);
                    if (curve == null)
                        continue;
                    var arr = curve.keys;
                    int i = FindKey(arr, k.Time);
                    if (i < 0)
                        continue;
                    result.Add(new ClipboardEntry
                        { Binding = k.Binding, IsObject = false, Key = arr[i], Time = arr[i].time });
                }
            }
            result.Sort((a, b) => a.Time.CompareTo(b.Time));
            return result;
        }

        public static List<KeyRef> Paste(IReadOnlyList<ClipboardEntry> entries, AnimationClip target, float time)
        {
            var pasted = new List<KeyRef>();
            if (target == null || entries.Count == 0)
                return pasted;

            Undo.RecordObject(target, "Paste Keys");
            float origin = entries[0].Time;
            var floatCurves = new Dictionary<EditorCurveBinding, AnimationCurve>();
            var objectCurves = new Dictionary<EditorCurveBinding, List<ObjectReferenceKeyframe>>();

            foreach (var e in entries)
            {
                float t = Mathf.Max(0f, time + e.Time - origin);

                if (e.IsObject)
                {
                    if (!objectCurves.TryGetValue(e.Binding, out var list))
                    {
                        var existing = AnimationUtility.GetObjectReferenceCurve(target, e.Binding);
                        objectCurves[e.Binding] = list = existing != null
                            ? new List<ObjectReferenceKeyframe>(existing)
                            : new List<ObjectReferenceKeyframe>();
                    }
                    list.RemoveAll(k => TimeKeys.Of(k.time) == TimeKeys.Of(t));
                    list.Add(new ObjectReferenceKeyframe { time = t, value = e.Value });
                }
                else
                {
                    if (!floatCurves.TryGetValue(e.Binding, out var curve))
                        floatCurves[e.Binding] = curve =
                            AnimationUtility.GetEditorCurve(target, e.Binding) ?? new AnimationCurve();
                    int existingIndex = FindKey(curve.keys, t);
                    if (existingIndex >= 0)
                        curve.RemoveKey(existingIndex);
                    var key = e.Key;
                    key.time = t;
                    curve.AddKey(key);
                }

                pasted.Add(new KeyRef(target, e.Binding, t, e.IsObject));
            }

            foreach (var (binding, curve) in floatCurves)
                AnimationUtility.SetEditorCurve(target, binding, curve);

            foreach (var (binding, list) in objectCurves)
            {
                list.Sort((a, b) => a.time.CompareTo(b.time));
                AnimationUtility.SetObjectReferenceCurve(target, binding, list.ToArray());
            }

            EditorUtility.SetDirty(target);
            return pasted;
        }

        public static List<KeyRef> AddKeys(AnimationClip clip, IEnumerable<PropertyGroup> groups, float time)
        {
            var added = new List<KeyRef>();
            if (clip == null)
                return added;

            Undo.RecordObject(clip, "Add Keys");

            foreach (var g in groups)
            {
                foreach (var b in g.Bindings)
                {
                    if (g.IsObject)
                    {
                        var keys = AnimationUtility.GetObjectReferenceCurve(clip, b);
                        if (keys == null || keys.Length == 0)
                            continue;
                        if (FindKey(keys, time) < 0)
                        {
                            Object value = keys[0].value;
                            foreach (var k in keys)
                                if (k.time <= time)
                                    value = k.value;
                            var list = new List<ObjectReferenceKeyframe>(keys)
                                { new() { time = time, value = value } };
                            list.Sort((x, y) => x.time.CompareTo(y.time));
                            AnimationUtility.SetObjectReferenceCurve(clip, b, list.ToArray());
                        }
                        added.Add(new KeyRef(clip, b, time, true));
                    }
                    else
                    {
                        var curve = AnimationUtility.GetEditorCurve(clip, b);
                        if (curve == null)
                            continue;
                        if (FindKey(curve.keys, time) < 0)
                        {
                            curve.AddKey(new Keyframe(time, curve.Evaluate(time)));
                            AnimationUtility.SetEditorCurve(clip, b, curve);
                        }
                        added.Add(new KeyRef(clip, b, time, false));
                    }
                }
            }

            EditorUtility.SetDirty(clip);
            return added;
        }

        public static bool TryGetFloat(KeyRef key, out float value)
        {
            value = 0f;
            var curve = AnimationUtility.GetEditorCurve(key.Clip, key.Binding);
            if (curve == null)
                return false;
            var keys = curve.keys;
            int i = FindKey(keys, key.Time);
            if (i < 0)
                return false;
            value = keys[i].value;
            return true;
        }

        public static void SetFloat(KeyRef key, float value)
        {
            var curve = AnimationUtility.GetEditorCurve(key.Clip, key.Binding);
            if (curve == null)
                return;
            int i = FindKey(curve.keys, key.Time);
            if (i < 0)
                return;
            Undo.RecordObject(key.Clip, "Change Key Value");
            var k = curve.keys[i];
            k.value = value;
            curve.MoveKey(i, k);
            AnimationUtility.SetEditorCurve(key.Clip, key.Binding, curve);
            EditorUtility.SetDirty(key.Clip);
        }

        public static bool TryGetObject(KeyRef key, out Object value)
        {
            value = null;
            var keys = AnimationUtility.GetObjectReferenceCurve(key.Clip, key.Binding);
            if (keys == null)
                return false;
            int i = FindKey(keys, key.Time);
            if (i < 0)
                return false;
            value = keys[i].value;
            return true;
        }

        public static void SetObject(KeyRef key, Object value)
        {
            var keys = AnimationUtility.GetObjectReferenceCurve(key.Clip, key.Binding);
            if (keys == null)
                return;
            int i = FindKey(keys, key.Time);
            if (i < 0)
                return;
            Undo.RecordObject(key.Clip, "Change Key Value");
            keys[i].value = value;
            AnimationUtility.SetObjectReferenceCurve(key.Clip, key.Binding, keys);
            EditorUtility.SetDirty(key.Clip);
        }
    }
}
