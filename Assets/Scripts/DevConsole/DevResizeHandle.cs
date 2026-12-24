using System;
using UnityEngine;
using UnityEngine.UIElements;

public class DevResizeHandle : VisualElement
{
    private readonly Action<Vector2> _onDrag;
    private readonly Action _onReset;
    private readonly Action _onEnd;

    public DevResizeHandle(string style, Action<Vector2> onDrag, Action onReset, Action onEnd)
    {
        _onDrag = onDrag;
        _onReset = onReset;
        _onEnd = onEnd;
        AddToClassList("dev-resize");
        AddToClassList(style);
        RegisterCallback<PointerDownEvent>(OnDown);
        RegisterCallback<PointerMoveEvent>(OnMove);
        RegisterCallback<PointerUpEvent>(OnUp);
        RegisterCallback<PointerCaptureOutEvent>(_ => Finish());
    }

    private void OnDown(PointerDownEvent evt)
    {
        if (evt.button != 0) return;
        evt.StopPropagation();
        if (evt.clickCount == 2)
        {
            _onReset();
            _onEnd();
            return;
        }
        this.CapturePointer(evt.pointerId);
        AddToClassList("dev-resize--active");
    }

    private void OnMove(PointerMoveEvent evt)
    {
        if (this.HasPointerCapture(evt.pointerId))
            _onDrag(evt.position);
    }

    private void OnUp(PointerUpEvent evt)
    {
        if (this.HasPointerCapture(evt.pointerId))
            this.ReleasePointer(evt.pointerId);
    }

    private void Finish()
    {
        RemoveFromClassList("dev-resize--active");
        _onEnd();
    }
}
