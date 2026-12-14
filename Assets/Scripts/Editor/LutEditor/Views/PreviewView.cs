using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace LutEditor
{
    using Button = UnityEngine.UIElements.Button;

    public sealed class PreviewView : VisualElement
    {
        private readonly LutSession _session;
        private readonly PixelView _view;
        private readonly Button _play;
        private readonly Label _info;

        private bool _playing = true;
        private float _speed = 1f;
        private double _lastTime;
        private float _time;
        private int _shown = -1;

        public PreviewView(LutSession session)
        {
            _session = session;
            AddToClassList("lut-preview");

            var header = new VisualElement();
            header.AddToClassList("lut-row");
            _play = new Button(TogglePlay) { text = "Пауза" };
            header.Add(_play);
            var flip = new Toggle("Flip");
            flip.AddToClassList("lut-preview__flip");
            flip.RegisterValueChangedCallback(e =>
            {
                _view.FlipX = e.newValue;
                _view.RepaintAll();
            });
            header.Add(flip);
            var speed = new FloatField { value = 1f, tooltip = "Скорость превью" };
            speed.AddToClassList("lut-preview__speed");
            speed.RegisterValueChangedCallback(e => _speed = Mathf.Max(0f, e.newValue));
            header.Add(speed);
            Add(header);

            _view = new PixelView(true) { ShowGrid = false };
            _view.AddToClassList("lut-preview__view");
            Add(_view);

            _info = new Label();
            _info.AddToClassList("lut-dim");
            Add(_info);

            _session.Changed += OnChanged;
            _lastTime = EditorApplication.timeSinceStartup;
            schedule.Execute(Tick).Every(16);
            Show(0);
        }

        private void TogglePlay()
        {
            _playing = !_playing;
            _play.text = _playing ? "Пауза" : "Играть";
        }

        private void OnChanged(LutChange change)
        {
            if ((change & (LutChange.Frames | LutChange.Pixels | LutChange.Layers)) != 0)
            {
                _shown = -1;
                _time = 0f;
                Show(CurrentStep());
            }
        }

        private float Length()
        {
            float total = 0f;
            foreach (var s in _session.Sequence)
                total += s.duration;
            return total;
        }

        private int CurrentStep()
        {
            var seq = _session.Sequence;
            if (seq.Count == 0)
                return -1;
            float t = _time;
            for (int i = 0; i < seq.Count; i++)
            {
                if (t < seq[i].duration)
                    return i;
                t -= seq[i].duration;
            }
            return seq.Count - 1;
        }

        private void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            float dt = (float)(now - _lastTime);
            _lastTime = now;
            if (!_playing || _session.Sequence.Count == 0)
                return;
            float length = Length();
            if (length <= 0f)
                return;
            _time = Mathf.Repeat(_time + dt * _speed, length);
            Show(CurrentStep());
        }

        private void Show(int step)
        {
            if (step == _shown)
                return;
            _shown = step;
            _view.ClearLayers();
            if (step < 0 || step >= _session.Sequence.Count)
            {
                _view.SetImage(0, 0);
                _info.text = "";
                return;
            }
            var frame = _session.Frames[_session.Sequence[step].frame];
            _view.SetImage(frame.Uv.Width, frame.Uv.Height);
            _view.AddLayer(frame.ResultTexture);
            _info.text = $"{step + 1}/{_session.Sequence.Count}  {frame.Name}  {_session.Fps:0.#} fps";
        }
    }
}
