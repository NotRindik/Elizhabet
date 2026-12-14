using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace AudioEvents
{
    public sealed class Splitter : VisualElement
    {
        private readonly VisualElement _target;
        private readonly string _key;
        private readonly float _min;
        private readonly float _max;
        private readonly bool _inverse;
        private bool _dragging;
        private float _startMouse;
        private float _startWidth;

        public Splitter(VisualElement target, string key, float initial, float min, float max, bool inverse)
        {
            _target = target;
            _key = key;
            _min = min;
            _max = max;
            _inverse = inverse;
            AddToClassList("ae-splitter");
            _target.style.width = Mathf.Clamp(EditorPrefs.GetFloat(key, initial), min, max);
            _target.style.flexShrink = 0;
            RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0)
                    return;
                _dragging = true;
                _startMouse = e.position.x;
                _startWidth = _target.resolvedStyle.width;
                this.CapturePointer(e.pointerId);
                AddToClassList("ae-splitter-on");
                e.StopPropagation();
            });
            RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!_dragging)
                    return;
                float delta = (e.position.x - _startMouse) * (_inverse ? -1f : 1f);
                _target.style.width = Mathf.Clamp(_startWidth + delta, _min, _max);
            });
            RegisterCallback<PointerUpEvent>(e =>
            {
                if (!_dragging)
                    return;
                _dragging = false;
                this.ReleasePointer(e.pointerId);
                RemoveFromClassList("ae-splitter-on");
                EditorPrefs.SetFloat(_key, _target.resolvedStyle.width);
            });
            RegisterCallback<MouseCaptureOutEvent>(_ =>
            {
                _dragging = false;
                RemoveFromClassList("ae-splitter-on");
            });
            RegisterCallback<MouseEnterEvent>(_ => AddToClassList("ae-splitter-hover"));
            RegisterCallback<MouseLeaveEvent>(_ => RemoveFromClassList("ae-splitter-hover"));
        }
    }
}
