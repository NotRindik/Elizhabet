using System;
using System.Collections.Generic;
using UnityEngine;

public class DialogueWordFocus
{
    private readonly Func<DialogueBubble> _bubbleProvider;
    private readonly Func<bool> _allowed;

    private DialogueBubble _bubble;
    private List<LanguageWord> _words = new();
    private int _index = -1;
    private bool _pointer;
    private IDisposable _escape;

    public bool IsActive => _bubble;

    public DialogueWordFocus(Func<DialogueBubble> bubbleProvider, Func<bool> allowed)
    {
        _bubbleProvider = bubbleProvider;
        _allowed = allowed;
    }

    public void Toggle(bool pointer)
    {
        if (IsActive)
        {
            Exit();
            return;
        }

        var bubble = _bubbleProvider();
        if (!bubble || !bubble.CanFocus || !_allowed()) return;

        var words = bubble.FocusableWords();
        if (words.Count == 0) return;

        _bubble = bubble;
        _words = words;
        _pointer = pointer;
        Select(pointer ? -1 : 0);
        if (InputManager.Instance)
            _escape = InputManager.Instance.Escape.Push(Exit);
    }

    public void Exit()
    {
        if (_bubble) _bubble.SetHighlight(null);
        _bubble = null;
        _words.Clear();
        _index = -1;
        _escape?.Dispose();
        _escape = null;
    }

    public void Tick()
    {
        if (!IsActive) return;
        if (_bubble != _bubbleProvider() || !_bubble.CanFocus || !_allowed())
            Exit();
    }

    public void Move(int direction)
    {
        if (!IsActive || _words.Count == 0) return;
        int index = _index < 0 ? 0 : (_index + direction + _words.Count) % _words.Count;
        Select(index);
    }

    public void Point(Vector2 screenPosition, bool click)
    {
        if (!IsActive) return;

        _pointer = true;
        var word = _bubble.FocusableAt(screenPosition, _words);
        Select(word != null ? _words.IndexOf(word) : -1);
        if (click && word != null) Confirm();
    }

    public void Confirm()
    {
        if (!IsActive || _index < 0 || _index >= _words.Count) return;

        int focused = _index;
        _bubble.Focus(_words[_index]);
        _words = _bubble.FocusableWords();
        if (_words.Count == 0)
        {
            Exit();
            return;
        }
        Select(_pointer ? -1 : Mathf.Min(focused, _words.Count - 1));
    }

    private void Select(int index)
    {
        _index = index;
        _bubble.SetHighlight(index >= 0 && index < _words.Count ? _words[index] : null);
    }
}
