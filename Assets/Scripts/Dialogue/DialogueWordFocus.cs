using System;
using System.Collections.Generic;
using UnityEngine;

public class DialogueWordFocus
{
    private readonly Func<DialogueBubble> _bubbleProvider;
    private readonly Func<LanguageService> _language;
    private readonly Func<bool> _allowed;
    private readonly float _holdDuration;

    private DialogueBubble _bubble;
    private List<LanguageWord> _words = new();
    private int _index = -1;
    private float _progress;
    private IDisposable _escape;

    public bool IsActive => _bubble;

    public DialogueWordFocus(Func<DialogueBubble> bubbleProvider, Func<LanguageService> language, Func<bool> allowed, float holdDuration)
    {
        _bubbleProvider = bubbleProvider;
        _language = language;
        _allowed = allowed;
        _holdDuration = Mathf.Max(0.05f, holdDuration);
    }

    public bool CanEnter()
    {
        var language = _language();
        var bubble = _bubbleProvider();
        return language && language.LearningPoints > 0 && bubble && bubble.CanFocus && _allowed() && bubble.FocusableWords().Count > 0;
    }

    public void Toggle()
    {
        if (IsActive)
        {
            Exit();
            return;
        }

        if (!CanEnter()) return;

        _bubble = _bubbleProvider();
        _words = _bubble.FocusableWords();
        _bubble.ShowFrames(_words);
        Select(0);
        if (InputManager.Instance)
            _escape = InputManager.Instance.Escape.Push(Exit);
    }

    public void Exit()
    {
        if (_bubble) _bubble.HideFrames();
        _bubble = null;
        _words.Clear();
        _index = -1;
        _progress = 0f;
        _escape?.Dispose();
        _escape = null;
    }

    public void Move(int direction)
    {
        if (!IsActive || _words.Count == 0) return;
        Select(_index < 0 ? 0 : (_index + direction + _words.Count) % _words.Count);
    }

    public void Point(Vector2 screenPosition)
    {
        if (!IsActive) return;
        var word = _bubble.FocusableAt(screenPosition, _words);
        Select(word != null ? _words.IndexOf(word) : -1);
    }

    public void Tick(bool holding, float deltaTime)
    {
        if (!IsActive) return;

        var language = _language();
        if (_bubble != _bubbleProvider() || !_bubble.CanFocus || !_allowed() || !language || language.LearningPoints <= 0)
        {
            Exit();
            return;
        }

        if (_index < 0 || !holding)
        {
            SetProgress(0f);
            return;
        }

        SetProgress(_progress + deltaTime / _holdDuration);
        if (_progress < 1f) return;

        var word = _words[_index];
        if (!language.LearnWord(word))
        {
            SetProgress(0f);
            return;
        }

        _bubble.PlayLearned(word);
        _progress = 0f;
        _words = _bubble.FocusableWords();
        if (_words.Count == 0 || language.LearningPoints <= 0)
        {
            Exit();
            return;
        }

        _bubble.ShowFrames(_words);
        Select(Mathf.Min(_index, _words.Count - 1));
    }

    private void Select(int index)
    {
        if (index != _index) SetProgress(0f);
        _index = index;
        _bubble.SelectFrame(index >= 0 && index < _words.Count ? _words[index] : null);
    }

    private void SetProgress(float progress)
    {
        _progress = Mathf.Clamp01(progress);
        if (_bubble) _bubble.SetFrameProgress(_index >= 0 && _index < _words.Count ? _words[_index] : null, _progress);
    }
}
