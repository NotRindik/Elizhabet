using System;
using System.Collections.Generic;
using DIALOGUE;
using UnityEngine;

public class WorldChoiceView : IChoiceView
{
    private const string BubbleKey = "dialogueBubble";

    private readonly DialogueBubbleStack _stack;
    private readonly float _fadeIn;
    private readonly float _fadeOut;
    private readonly List<DialogueBubble> _options = new();

    private DialogueBubble _title;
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

        Opened?.Invoke(player);

        for (int i = 0; i < options.Count; i++)
        {
            var bubble = Spawn(player, DialogueBubblePriority.Choice, options.Count - 1 - i);
            bubble.ShowInstant(options[i], player.Character);
            _options.Add(bubble);
        }

        if (!string.IsNullOrEmpty(title))
        {
            _title = Spawn(player, DialogueBubblePriority.Choice, options.Count);
            _title.ShowInstant(title, null);
            _title.SetSelected(false);
        }

        _onSelected = onSelected;
        _openFrame = Time.frameCount;
        Select(0);
    }

    public void Move(int direction)
    {
        if (!IsOpen) return;
        Select((_selected + direction + _options.Count) % _options.Count);
    }

    public void Confirm()
    {
        if (!IsOpen || Time.frameCount <= _openFrame) return;

        var onSelected = _onSelected;
        int selected = _selected;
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
        foreach (var bubble in _options)
            HideBubble(bubble);
        HideBubble(_title);

        _options.Clear();
        _title = null;
        _onSelected = null;
    }

    private void Select(int index)
    {
        _selected = index;
        for (int i = 0; i < _options.Count; i++)
            if (_options[i]) _options[i].SetSelected(i == index);
    }

    private int IndexAt(Vector2 screenPosition)
    {
        var camera = ContextManager.Instance ? ContextManager.Instance.mainCamera : null;
        if (!camera) return -1;

        for (int i = 0; i < _options.Count; i++)
        {
            var bubble = _options[i];
            if (!bubble) continue;

            var canvas = bubble.GetComponent<WorldUITracker>()._canvasRect;
            if (!canvas) continue;

            Vector2 viewport = camera.ScreenToViewportPoint(screenPosition);
            var point = new Vector2((viewport.x - 0.5f) * canvas.sizeDelta.x, (viewport.y - 0.5f) * canvas.sizeDelta.y);
            if (bubble.VisualCanvasRect.Contains(point))
                return i;
        }

        return -1;
    }

    private DialogueBubble Spawn(DialogueSpeaker anchor, DialogueBubblePriority priority, int order)
    {
        var element = WorldUIManager.Instance
            .Spawn(BubbleKey, anchor.HeadAnchor)
            .FadeIn(_fadeIn)
            .FromBelow(20f)
            .MoveUp(20f)
            .Keep()
            .Play();

        element.SetTarget(anchor.HeadAnchor, anchor.AnchorOffset);

        var bubble = element.GetComponent<DialogueBubble>();
        _stack.Add(bubble, priority, order);
        return bubble;
    }

    private void HideBubble(DialogueBubble bubble)
    {
        if (!bubble || !bubble.isActiveAndEnabled) return;

        _stack.Remove(bubble);
        bubble.Element.Hide(_fadeOut);
    }
}
