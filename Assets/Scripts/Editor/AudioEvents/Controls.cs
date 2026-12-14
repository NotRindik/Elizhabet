using System;
using UnityEngine;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace AudioEvents
{
    public enum KnobMode
    {
        Decibel,
        Semitone,
        Percent,
        Plain
    }

    public sealed class Knob : BaseField<float>
    {
        private readonly VisualElement _dial;
        private readonly Label _readout;
        private readonly KnobMode _mode;
        private readonly float _min;
        private readonly float _max;
        private readonly float _reset;
        private bool _drag;
        private float _startNorm;
        private float _startY;

        public Knob(string label, KnobMode mode, float min = 0f, float max = 1f, float reset = 1f) : base(label, new VisualElement())
        {
            _mode = mode;
            _min = min;
            _max = max;
            _reset = reset;
            AddToClassList("ae-knob");
            labelElement.AddToClassList("ae-knob-label");
            var input = this.Q(className: inputUssClassName);
            input.AddToClassList("ae-knob-input");
            _dial = new VisualElement();
            _dial.AddToClassList("ae-knob-dial");
            _dial.generateVisualContent += DrawDial;
            input.Add(_dial);
            _readout = new Label();
            _readout.AddToClassList("ae-knob-value");
            input.Add(_readout);
            _dial.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.clickCount == 2)
                {
                    value = _reset;
                    return;
                }
                _drag = true;
                _startNorm = Normalized(value);
                _startY = e.position.y;
                _dial.CapturePointer(e.pointerId);
                e.StopPropagation();
            });
            _dial.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!_drag)
                    return;
                float speed = e.shiftKey ? 0.0015f : 0.006f;
                value = FromNormalized(Mathf.Clamp01(_startNorm + (_startY - e.position.y) * speed));
            });
            _dial.RegisterCallback<PointerUpEvent>(e =>
            {
                _drag = false;
                _dial.ReleasePointer(e.pointerId);
            });
            UpdateReadout(value);
        }

        public override void SetValueWithoutNotify(float newValue)
        {
            base.SetValueWithoutNotify(newValue);
            UpdateReadout(newValue);
            _dial?.MarkDirtyRepaint();
        }

        private float DisplayMin => _mode switch
        {
            KnobMode.Decibel => -60f,
            KnobMode.Semitone => -24f,
            _ => _min
        };

        private float DisplayMax => _mode switch
        {
            KnobMode.Decibel => 6f,
            KnobMode.Semitone => 24f,
            _ => _max
        };

        private float ToDisplay(float raw) => _mode switch
        {
            KnobMode.Decibel => raw <= 0.001f ? -60f : 20f * Mathf.Log10(raw),
            KnobMode.Semitone => 12f * Mathf.Log(Mathf.Max(0.01f, raw), 2f),
            _ => raw
        };

        private float FromDisplay(float display) => _mode switch
        {
            KnobMode.Decibel => display <= -59.9f ? 0f : Mathf.Pow(10f, display / 20f),
            KnobMode.Semitone => Mathf.Pow(2f, display / 12f),
            _ => display
        };

        private float Normalized(float raw) => Mathf.InverseLerp(DisplayMin, DisplayMax, ToDisplay(raw));
        private float FromNormalized(float n) => FromDisplay(Mathf.Lerp(DisplayMin, DisplayMax, n));

        private void UpdateReadout(float raw)
        {
            if (_readout == null)
                return;
            float d = ToDisplay(raw);
            _readout.text = _mode switch
            {
                KnobMode.Decibel => d <= -59.9f ? "-∞ dB" : $"{d:0.0} dB",
                KnobMode.Semitone => $"{d:0.00} st",
                KnobMode.Percent => $"{raw * 100f:0} %",
                _ => raw.ToString("0.##")
            };
        }

        private void DrawDial(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            var r = _dial.contentRect;
            var c = r.center;
            float radius = Mathf.Min(r.width, r.height) * 0.5f - 3f;
            if (radius <= 2f)
                return;
            p.fillColor = new Color(0.12f, 0.12f, 0.12f);
            p.BeginPath();
            p.Arc(c, radius + 2f, 0f, 360f);
            p.Fill();
            p.lineWidth = 3f;
            p.strokeColor = new Color(0.3f, 0.3f, 0.3f);
            p.BeginPath();
            p.Arc(c, radius, 135f, 405f);
            p.Stroke();
            float n = Normalized(value);
            float zero = _mode == KnobMode.Decibel ? Mathf.InverseLerp(DisplayMin, DisplayMax, 0f) : _mode == KnobMode.Semitone ? 0.5f : 0f;
            float a0 = 135f + 270f * Mathf.Min(zero, n);
            float a1 = 135f + 270f * Mathf.Max(zero, n);
            if (a1 - a0 > 0.5f)
            {
                p.strokeColor = new Color(0.9f, 0.25f, 0.25f);
                p.BeginPath();
                p.Arc(c, radius, a0, a1);
                p.Stroke();
            }
            float ang = (135f + 270f * n) * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            p.strokeColor = new Color(0.92f, 0.92f, 0.92f);
            p.lineWidth = 2f;
            p.BeginPath();
            p.MoveTo(c + dir * radius * 0.25f);
            p.LineTo(c + dir * (radius - 1f));
            p.Stroke();
        }
    }

    public sealed class Meter : VisualElement
    {
        private float _level = -80f;
        private float _peak = -80f;

        public Meter()
        {
            AddToClassList("ae-meter");
            generateVisualContent += Draw;
        }

        public void SetLevel(float db)
        {
            float next = Mathf.Max(db, _level - 1.5f);
            _peak = Mathf.Max(next, _peak - 0.6f);
            if (Mathf.Abs(next - _level) < 0.05f && Mathf.Abs(_peak - next) < 0.05f)
                return;
            _level = next;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            var r = contentRect;
            Gfx.Rect(p, r, new Color(0.08f, 0.08f, 0.08f));
            float n = Mathf.InverseLerp(-60f, 0f, _level);
            float h = r.height * n;
            int segments = Mathf.Max(1, Mathf.FloorToInt(h / 3f));
            for (int i = 0; i < segments; i++)
            {
                float y = r.yMax - (i + 1) * 3f;
                float t = (float)i / Mathf.Max(1, r.height / 3f);
                var col = t > 0.9f ? new Color(0.95f, 0.25f, 0.2f) : t > 0.7f ? new Color(0.95f, 0.8f, 0.2f) : new Color(0.3f, 0.85f, 0.35f);
                Gfx.Rect(p, new Rect(r.x + 1, y + 1, r.width - 2, 2f), col);
            }
            float py = r.yMax - r.height * Mathf.InverseLerp(-60f, 0f, _peak);
            if (_peak > -59f)
                Gfx.Rect(p, new Rect(r.x + 1, py, r.width - 2, 1.5f), new Color(1, 1, 1, 0.7f));
        }

        private static readonly float[] Buffer = new float[256];

        public static float Rms(AudioSource source)
        {
            if (source == null || !source.isPlaying)
                return -80f;
            source.GetOutputData(Buffer, 0);
            float sum = 0f;
            for (int i = 0; i < Buffer.Length; i++)
                sum += Buffer[i] * Buffer[i];
            float rms = Mathf.Sqrt(sum / Buffer.Length);
            return rms <= 0.00001f ? -80f : 20f * Mathf.Log10(rms);
        }
    }

    public static class UI
    {
        public static Button Btn(string text, Action action, params string[] classes)
        {
            var b = new Button(action) { text = text, focusable = false };
            foreach (var c in classes)
                if (!string.IsNullOrEmpty(c))
                    b.AddToClassList(c);
            return b;
        }

        public static Label Lbl(string text, params string[] classes)
        {
            var l = new Label(text);
            foreach (var c in classes)
                if (!string.IsNullOrEmpty(c))
                    l.AddToClassList(c);
            return l;
        }

        public static VisualElement Row(params VisualElement[] children)
        {
            var row = new VisualElement();
            row.AddToClassList("ae-row");
            foreach (var c in children)
                if (c != null)
                    row.Add(c);
            return row;
        }

        public static VisualElement Panel(string title, out VisualElement body, string extraClass = null)
        {
            var panel = new VisualElement();
            panel.AddToClassList("ae-panel");
            if (!string.IsNullOrEmpty(extraClass))
                panel.AddToClassList(extraClass);
            panel.Add(Lbl(title, "ae-panel-head"));
            body = new VisualElement();
            body.AddToClassList("ae-panel-body");
            panel.Add(body);
            return panel;
        }

        public static VisualElement Section(string title)
        {
            var l = Lbl(title, "ae-section");
            return l;
        }
    }
}
