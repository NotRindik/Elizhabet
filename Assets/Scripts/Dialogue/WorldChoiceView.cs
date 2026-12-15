using System;
using System.Collections.Generic;
using DIALOGUE;
using UnityEngine;

public class WorldChoiceView : IChoiceView
{
    private const string ChoiceKey = "dialogueChoice";

    private readonly DialogueBubbleStack _stack;
    private readonly float _fadeIn;
    private readonly float _fadeOut;

    private DialogueBubble _panel;
    private DialogueChoiceList _list;
    private Action<int> _onSelected;
    private int _selected;
    private int _openFrame;

    public bool IsOpen => _onSelected != null;

    public event Action<DialogueSpeaker> Opened;

    public WorldChoiceView(DialogueBubbleStack stack, float fadeIn, float fadeOut)
    {
        _stack = stack;
        _fadeIn = fadeIn;
        _fadeOut = fadeOut;
    }

    public void ShowChoice(string title, IReadOnlyList<string> options, Action<int> onSelected)
    {
        Close();

        var context = ContextManager.Instance;
        var player = context != null ? context.dialogueSpeakers.Player : null;
        if (!player || options.Count == 0)
        {
            Debug.LogWarning("[Dialogue] Choice: нет Элизы на сцене или вариантов, выбран первый");
            onSelected(0);
            return;
        }

        _panel = Spawn(player);
        _list = _panel.GetComponent<DialogueChoiceList>();
        if (!_list)
        {
            Debug.LogWarning("[Dialogue] Choice: на префабе выбора нет DialogueChoiceList, выбран первый");
            Close();
            onSelected(0);
            return;
        }

        Opened?.Invoke(player);

        _panel.ShowInstant(title ?? string.Empty, null);
        _list.SetOptions(options);

        _onSelected = onSelected;
        _openFrame = Time.frameCount;
        Select(0);
    }

    public void Move(int direction)
    {
        if (!IsOpen) return;
        Select((_selected + direction + _list.Count) % _list.Count);
    }

    public void Confirm()
    {
        if (!IsOpen || Time.frameCount <= _openFrame) return;

        var onSelected = _onSelected;
        int selected = _selected;
        if (_list) _list.PlayConfirm();
        Close();
        onSelected(selected);
    }

    public void Point(Vector2 screenPosition, bool click)
    {
        if (!IsOpen) return;

        int index = IndexAt(screenPosition);
        if (index < 0) return;

        Select(index);
        if (click) Confirm();
    }

    public void Close()
    {
        if (_panel && _panel.isActiveAndEnabled)
        {
            _stack.Remove(_panel);
            _panel.Element.Hide(_fadeOut);
        }

        _panel = null;
        _list = null;
        _onSelected = null;
    }

    private void Select(int index)
    {
        _selected = index;
        _list.Select(index);
    }

    private int IndexAt(Vector2 screenPosition)
    {
        var camera = ContextManager.Instance ? ContextManager.Instance.mainCamera : null;
        if (!camera || !_panel) return -1;

        var canvas = _panel.GetComponent<WorldUITracker>()._canvasRect;
        if (!canvas) return -1;

        Vector2 viewport = camera.ScreenToViewportPoint(screenPosition);
        var point = new Vector2((viewport.x - 0.5f) * canvas.sizeDelta.x, (viewport.y - 0.5f) * canvas.sizeDelta.y);
        return _list.IndexAt(point, canvas);
    }

    private DialogueBubble Spawn(DialogueSpeaker anchor)
    {
        var element = WorldUIManager.Instance
            .Spawn(ChoiceKey, anchor.HeadAnchor)
            .FadeIn(_fadeIn)
            .FromBelow(20f)
            .MoveUp(20f)
            .Keep()
            .Play();

        element.SetTarget(anchor.HeadAnchor, anchor.AnchorOffset);

        var bubble = element.GetComponent<DialogueBubble>();
        _stack.Add(bubble, DialogueBubblePriority.Choice);
        return bubble;
    }
}
