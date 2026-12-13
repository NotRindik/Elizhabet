using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MultiAnimator2
{
    public sealed class MultiAnimatorContext : IDisposable
    {
        public readonly MultiAnimatorSession Session = new();
        public readonly TimeAxis Axis = new();
        public readonly List<ClipboardEntry> Clipboard = new();
        public readonly PreviewPlayer Preview;
        public readonly KeyRecorder Recorder;

        public event Action<string> Message;
        public event Action FrameAllRequested;

        public MultiAnimatorContext()
        {
            Preview = new PreviewPlayer(Session);
            Recorder = new KeyRecorder(Session, Preview);
            ClipCache.Invalidated += OnClipsInvalidated;
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        public void Dispose()
        {
            ClipCache.Invalidated -= OnClipsInvalidated;
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            Recorder.Dispose();
            Preview.Dispose();
        }

        public void ShowMessage(string text) => Message?.Invoke(text);

        public void RequestFrameAll() => FrameAllRequested?.Invoke();

        public void DeleteSelectedKeys()
        {
            if (Session.Keys.Count == 0)
                return;
            KeyOps.Delete(Session.Keys.ToList());
            Session.Keys.Clear();
            Session.Notify(SessionChange.Data | SessionChange.Selection);
        }

        public void CopySelectedKeys()
        {
            if (Session.Keys.Count == 0)
                return;
            Clipboard.Clear();
            Clipboard.AddRange(KeyOps.Copy(Session.Keys));
            ShowMessage($"Скопировано ключей: {Clipboard.Count}");
        }

        public void Paste() => PasteAt(Session.Time, PasteTarget());

        public void PasteAt(float time, AnimationClip target)
        {
            if (target == null || Clipboard.Count == 0)
                return;
            var pasted = KeyOps.Paste(Clipboard, target, Session.Snap(time));
            Session.Keys.Set(pasted);
            Session.Notify(SessionChange.Data | SessionChange.Selection);
        }

        public void AddKeysAtPlayhead()
        {
            var focused = Session.FocusedEntry;
            var added = new List<KeyRef>();

            if (focused != null && focused.clip != null)
                added.AddRange(KeyOps.AddKeys(focused.clip, ClipCache.Get(focused.clip).Groups, Session.Time));
            else
                foreach (var p in Session.Parts)
                    if (p.clip != null)
                        added.AddRange(KeyOps.AddKeys(p.clip, ClipCache.Get(p.clip).Groups, Session.Time));

            if (added.Count == 0)
                return;
            Session.Keys.Set(added);
            Session.Notify(SessionChange.Data | SessionChange.Selection);
        }

        public void StepFrame(int delta) => Session.SetFrame(Session.Frame + delta);

        public void DuplicateSelectedKeys()
        {
            if (Session.Keys.Count == 0)
                return;
            float min = float.MaxValue, max = float.MinValue;
            foreach (var k in Session.Keys)
            {
                min = Mathf.Min(min, k.Time);
                max = Mathf.Max(max, k.Time);
            }
            float delta = max - min + 1f / Mathf.Max(1f, Session.FrameRate);
            var copies = KeyOps.Duplicate(Session.Keys.ToList(), delta);
            if (copies.Count == 0)
                return;
            Session.Keys.Set(copies);
            Session.Notify(SessionChange.Data | SessionChange.Selection);
        }

        public void SelectAllKeys()
        {
            var all = new List<KeyRef>();
            foreach (var p in Session.Parts)
            {
                var info = ClipCache.Get(p.clip);
                if (info == null)
                    continue;
                foreach (var g in info.Groups)
                    foreach (var t in g.Times)
                        all.AddRange(KeyOps.KeysAt(p.clip, g, t));
            }
            Session.Keys.Set(all);
            Session.Notify(SessionChange.Selection);
        }

        public void SetInterpolation(AnimationUtility.TangentMode mode)
        {
            if (Session.Keys.Count == 0)
                return;
            KeyOps.SetTangents(Session.Keys.ToList(), mode);
            Session.Notify(SessionChange.Data);
        }

        public void ReverseSelectedKeys()
        {
            if (Session.Keys.Count < 2)
                return;
            var reversed = KeyOps.Reverse(Session.Keys.ToList());
            Session.Keys.Set(reversed);
            Session.Notify(SessionChange.Data | SessionChange.Selection);
        }

        public bool CanEditEnd => !Session.ComboMode && Session.State != null;

        public void SetStateEnd(float time)
        {
            var state = Session.State;
            if (!CanEditEnd)
                return;
            float frame = 1f / Mathf.Max(1f, Session.FrameRate);
            time = Mathf.Max(frame, Session.Snap(time));
            if (Mathf.Approximately(time, state.endTime))
                return;
            Undo.RecordObject(state, "State End");
            KeepDamageWindow(state, Session.Length, time);
            state.endTime = time;
            EditorUtility.SetDirty(state);
            if (Session.Time > time)
                Session.SetTime(time);
            Session.Notify(SessionChange.Data | SessionChange.Time);
        }

        public void ClearStateEnd()
        {
            var state = Session.State;
            if (!CanEditEnd || !state.HasEndTime)
                return;
            Undo.RecordObject(state, "State End");
            KeepDamageWindow(state, Session.Length, Session.ClipsLength);
            state.endTime = 0f;
            EditorUtility.SetDirty(state);
            Session.Notify(SessionChange.Data | SessionChange.Time);
        }

        private static void KeepDamageWindow(AnimationStateConfig state, float oldLength, float newLength)
        {
            if (!state.HasDamageWindow || newLength <= 0f)
                return;
            float k = oldLength / newLength;
            state.damageWindow = new Vector2(Mathf.Clamp01(state.damageWindow.x * k), Mathf.Clamp01(state.damageWindow.y * k));
        }

        public bool CanEditDamageWindow => !Session.ComboMode && Session.State != null;

        public bool TryGetDamageWindow(out float start, out float end)
        {
            start = end = 0f;
            var state = Session.State;
            if (!CanEditDamageWindow || !state.HasDamageWindow)
                return false;
            float length = Session.Length;
            start = state.damageWindow.x * length;
            end = state.damageWindow.y * length;
            return true;
        }

        public void SetDamageWindow(float start, float end)
        {
            var state = Session.State;
            if (!CanEditDamageWindow)
                return;
            float length = Mathf.Max(0.0001f, Session.Length);
            var value = new Vector2(Mathf.Clamp01(Mathf.Min(start, end) / length), Mathf.Clamp01(Mathf.Max(start, end) / length));
            if (value == state.damageWindow)
                return;
            Undo.RecordObject(state, "Damage Window");
            state.damageWindow = value;
            EditorUtility.SetDirty(state);
            Session.Notify(SessionChange.Data);
        }

        public void ClearDamageWindow()
        {
            var state = Session.State;
            if (!CanEditDamageWindow || !state.HasDamageWindow)
                return;
            Undo.RecordObject(state, "Damage Window");
            state.damageWindow = Vector2.zero;
            EditorUtility.SetDirty(state);
            Session.Notify(SessionChange.Data);
        }

        public List<(string name, float speed)> WeaponsUsingState()
        {
            var result = new List<(string, float)>();
            var state = Session.State;
            if (state == null)
                return result;

            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Resources/Prefabs/Items" }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (prefab == null)
                    continue;
                foreach (var behaviour in prefab.GetComponents<MonoBehaviour>())
                {
                    if (behaviour == null)
                        continue;
                    float speed = -1f;
                    bool uses = false;
                    var it = new SerializedObject(behaviour).GetIterator();
                    while (it.Next(true))
                    {
                        if (it.propertyType != SerializedPropertyType.ManagedReference)
                            continue;
                        switch (it.managedReferenceValue)
                        {
                            case Controllers.MeleeComponent melee:
                                speed = melee.attackSpeed;
                                break;
                            case Systems.AttackAnimationComponent anim when anim.combo != null:
                                uses |= Array.IndexOf(anim.combo, state.stateName) >= 0 || anim.pogoAnim == state.stateName;
                                break;
                        }
                    }
                    if (uses && speed > 0f)
                        result.Add((prefab.name, speed));
                }
            }
            result.Sort((a, b) => string.CompareOrdinal(a.Item1, b.Item1));
            return result;
        }

        public List<string> StatesUsingClip(AnimationClip clip)
        {
            var result = new List<string>();
            var config = Session.Config;
            if (clip == null || config == null || config.states == null)
                return result;
            foreach (var s in config.states)
            {
                if (s == null || s.parts == null)
                    continue;
                foreach (var p in s.parts)
                {
                    if (p.clip != clip)
                        continue;
                    result.Add(s.stateName);
                    break;
                }
            }
            return result;
        }

        public void StepKey(int direction)
        {
            float now = Session.Time;
            bool found = false;
            float best = direction > 0 ? float.MaxValue : float.MinValue;

            foreach (var p in Session.Parts)
            {
                var info = ClipCache.Get(p.clip);
                if (info == null)
                    continue;
                foreach (var t in info.Times)
                {
                    bool candidate = direction > 0 ? t > now + 0.0005f && t < best : t < now - 0.0005f && t > best;
                    if (!candidate)
                        continue;
                    best = t;
                    found = true;
                }
            }

            if (found)
                Session.SetTime(best);
        }

        public void Save()
        {
            if (Session.Config != null)
                EditorUtility.SetDirty(Session.Config);
            if (Session.State != null)
                EditorUtility.SetDirty(Session.State);
            foreach (var p in Session.Parts)
                if (p.clip != null)
                    EditorUtility.SetDirty(p.clip);
            AssetDatabase.SaveAssets();
            ShowMessage("Сохранено");
        }

        private AnimationClip PasteTarget()
        {
            var focused = Session.FocusedEntry;
            if (focused != null && focused.clip != null)
                return focused.clip;

            foreach (var k in Session.Keys)
                return k.Clip;

            foreach (var p in Session.Parts)
                if (p.clip != null)
                    return p.clip;

            return null;
        }

        private void OnClipsInvalidated() => Session.Notify(SessionChange.Data);

        private void OnUndoRedo()
        {
            Session.ValidateState();
            Session.PruneSelection();
            Session.Notify(SessionChange.State | SessionChange.Data | SessionChange.Selection | SessionChange.Layout);
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingEditMode)
                return;
            Recorder.SetRecording(false);
            Preview.SetPreview(false);
        }
    }
}
