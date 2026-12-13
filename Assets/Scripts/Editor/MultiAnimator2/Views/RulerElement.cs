using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace MultiAnimator2
{
    public sealed class RulerElement : VisualElement
    {
        private const float BandHeight = 5f;
        private const float EdgeGrab = 5f;

        private enum Drag { Scrub, Loop, WindowStart, WindowEnd, End }

        private readonly MultiAnimatorContext _ctx;
        private Drag _drag;
        private float _loopAnchor;

        public RulerElement(MultiAnimatorContext ctx)
        {
            _ctx = ctx;
            AddToClassList("ma-ruler");
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<WheelEvent>(OnWheel);
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            var r = contentRect;
            var session = _ctx.Session;
            var axis = _ctx.Axis;

            Paint.Rect(p, r, Palette.Ruler);
            Paint.HLine(p, r.height - 0.5f, 0f, r.width, Palette.RowLine);

            if (!session.HasContent)
                return;

            float fps = session.FrameRate;
            float framePx = axis.PixelsPerSecond / fps;
            int labelStep = FrameGrid.LabelStep(framePx);
            int minorStep = FrameGrid.MinorStep(framePx, labelStep);

            int first = Mathf.Max(0, Mathf.FloorToInt(axis.X2T(0f) * fps));
            first -= first % minorStep;
            int last = Mathf.CeilToInt(axis.X2T(r.width) * fps);

            for (int f = first; f <= last; f += minorStep)
            {
                float x = axis.T2X(f / fps);
                bool major = f % labelStep == 0;
                float h = major ? r.height * 0.55f : r.height * 0.22f;
                Paint.VLine(p, x, r.height - h, r.height, Palette.RulerTick);
                if (major)
                    mgc.DrawText(f.ToString(), new Vector2(x + 3f, 2f), 10f, Palette.RulerText);
            }

            float endX = axis.T2X(session.Length);
            if (endX >= 0f && endX <= r.width)
            {
                if (session.HasExplicitEnd)
                {
                    Paint.Rect(p, new Rect(endX - 1f, 0f, 2f, r.height), Palette.StateEnd);
                    p.fillColor = Palette.StateEnd;
                    p.BeginPath();
                    p.MoveTo(new Vector2(endX, 0f));
                    p.LineTo(new Vector2(endX + 7f, 0f));
                    p.LineTo(new Vector2(endX, 7f));
                    p.ClosePath();
                    p.Fill();
                }
                else
                    Paint.VLine(p, endX, 0f, r.height, Palette.EndMarker);
            }

            var preview = _ctx.Preview;
            if (preview.HasLoopRange)
            {
                float x0 = axis.T2X(preview.LoopStart);
                float x1 = axis.T2X(preview.LoopEnd);
                Paint.Rect(p, new Rect(x0, 0f, x1 - x0, BandHeight - 1f), Palette.LoopRange);
            }

            if (_ctx.TryGetDamageWindow(out var w0, out var w1))
            {
                float x0 = axis.T2X(w0);
                float x1 = axis.T2X(w1);
                Paint.Rect(p, new Rect(x0, r.height - BandHeight, x1 - x0, BandHeight), Palette.DamageWindow);
                Paint.Rect(p, new Rect(x0 - 1f, r.height - BandHeight - 4f, 2f, BandHeight + 4f), Palette.DamageWindow);
                Paint.Rect(p, new Rect(x1 - 1f, r.height - BandHeight - 4f, 2f, BandHeight + 4f), Palette.DamageWindow);
            }

            float px = axis.T2X(session.Time);
            if (px >= -6f && px <= r.width + 6f)
            {
                p.fillColor = Palette.Playhead;
                p.BeginPath();
                p.MoveTo(new Vector2(px - 6f, 2f));
                p.LineTo(new Vector2(px + 6f, 2f));
                p.LineTo(new Vector2(px + 6f, r.height - 8f));
                p.LineTo(new Vector2(px, r.height - 1f));
                p.LineTo(new Vector2(px - 6f, r.height - 8f));
                p.ClosePath();
                p.Fill();
            }
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (!_ctx.Session.HasContent)
                return;

            Vector2 pos = evt.localPosition;
            float time = _ctx.Session.Snap(_ctx.Axis.X2T(pos.x));

            if (evt.button == 1)
            {
                ShowMenu(time);
                evt.StopPropagation();
                return;
            }

            if (evt.button != 0)
                return;

            if (evt.shiftKey)
            {
                _drag = Drag.Loop;
                _loopAnchor = time;
                _ctx.Preview.ClearLoopRange();
            }
            else if (_ctx.Session.HasExplicitEnd && pos.y < contentRect.height - BandHeight - 6f
                     && Mathf.Abs(_ctx.Axis.T2X(_ctx.Session.Length) - pos.x) <= EdgeGrab)
            {
                _drag = Drag.End;
                Undo.IncrementCurrentGroup();
            }
            else if (pos.y >= contentRect.height - BandHeight - 6f && _ctx.TryGetDamageWindow(out var w0, out var w1)
                     && (Mathf.Abs(_ctx.Axis.T2X(w0) - pos.x) <= EdgeGrab || Mathf.Abs(_ctx.Axis.T2X(w1) - pos.x) <= EdgeGrab))
            {
                _drag = Mathf.Abs(_ctx.Axis.T2X(w0) - pos.x) <= Mathf.Abs(_ctx.Axis.T2X(w1) - pos.x)
                    ? Drag.WindowStart
                    : Drag.WindowEnd;
                Undo.IncrementCurrentGroup();
            }
            else
            {
                _drag = Drag.Scrub;
                _ctx.Preview.Pause();
                _ctx.Session.SetTime(_ctx.Axis.X2T(pos.x));
            }

            this.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (!this.HasPointerCapture(evt.pointerId))
                return;

            float time = _ctx.Session.Snap(_ctx.Axis.X2T(evt.localPosition.x));
            switch (_drag)
            {
                case Drag.Scrub:
                    _ctx.Session.SetTime(_ctx.Axis.X2T(evt.localPosition.x));
                    break;
                case Drag.Loop:
                    if (!Mathf.Approximately(time, _loopAnchor))
                        _ctx.Preview.SetLoopRange(_loopAnchor, time);
                    MarkDirtyRepaint();
                    break;
                case Drag.End:
                    _ctx.SetStateEnd(time);
                    MarkDirtyRepaint();
                    break;
                case Drag.WindowStart:
                case Drag.WindowEnd:
                    if (_ctx.TryGetDamageWindow(out var w0, out var w1))
                    {
                        float frame = 1f / Mathf.Max(1f, _ctx.Session.FrameRate);
                        if (_drag == Drag.WindowStart)
                            _ctx.SetDamageWindow(Mathf.Clamp(time, 0f, w1 - frame), w1);
                        else
                            _ctx.SetDamageWindow(w0, Mathf.Clamp(time, w0 + frame, _ctx.Session.Length));
                        MarkDirtyRepaint();
                    }
                    break;
            }
            evt.StopPropagation();
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (!this.HasPointerCapture(evt.pointerId))
                return;
            if (_drag is Drag.WindowStart or Drag.WindowEnd or Drag.End)
                Undo.CollapseUndoOperations(Undo.GetCurrentGroup());
            _drag = Drag.Scrub;
            this.ReleasePointer(evt.pointerId);
            MarkDirtyRepaint();
            evt.StopPropagation();
        }

        private void ShowMenu(float time)
        {
            var session = _ctx.Session;
            var menu = new GenericMenu();
            int frame = Mathf.RoundToInt(time * session.FrameRate);

            if (_ctx.CanEditEnd)
            {
                menu.AddItem(new GUIContent($"Конец стейта здесь (кадр {frame})"), false, () => _ctx.SetStateEnd(time));
                if (session.HasExplicitEnd)
                    menu.AddItem(new GUIContent("Сбросить конец стейта"), false, _ctx.ClearStateEnd);
                else
                    menu.AddDisabledItem(new GUIContent("Сбросить конец стейта"));
            }

            if (_ctx.Preview.HasLoopRange)
                menu.AddItem(new GUIContent("Убрать петлю"), false, () =>
                {
                    _ctx.Preview.ClearLoopRange();
                    MarkDirtyRepaint();
                });

            if (menu.GetItemCount() > 0)
                menu.ShowAsContext();
        }

        private void OnWheel(WheelEvent evt)
        {
            if (evt.shiftKey)
                _ctx.Axis.Pan(evt.delta.y * 20f);
            else
                _ctx.Axis.ZoomAt(Mathf.Pow(1.1f, -evt.delta.y), evt.localMousePosition.x);
            evt.StopPropagation();
        }
    }
}
