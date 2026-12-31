using System;
using System.Collections.Generic;
using CHARACTERS;
using DIALOGUE;
using DIALOGUE.Lang;
using UnityEngine;

public class WorldDialogueView : IDialogueView, ILineTagsView
{
    private const string BubbleKey = "dialogue";
    private const string AmbientKey = "dialogueAmbient";

    private readonly DialogueBubbleStack _stack;
    private readonly float _fadeIn;
    private readonly float _fadeOut;
    private readonly DialogueBubblePriority _priority;
    private readonly Dictionary<DialogueSpeaker, DialogueBubble> _bubbles = new();
    private readonly List<DialogueSpeaker> _toHide = new();

    private DialogueBubble _current;
    private LineTags _lineTags;

    public DialogueSpeaker Focus { get; set; }
    public DialogueBubble Current => _current;

    public event Action<DialogueSpeaker> SpeakerClaimed;

    public bool isBuilding => _current && _current.IsBuilding;

    public WorldDialogueView(DialogueBubbleStack stack, float fadeIn, float fadeOut, DialogueBubblePriority priority = DialogueBubblePriority.Conversation)
    {
        _stack = stack;
        _fadeIn = fadeIn;
        _fadeOut = fadeOut;
        _priority = priority;
    }

    public bool IsShowing(DialogueSpeaker speaker) => speaker && _bubbles.ContainsKey(speaker);

    public void Hide(DialogueSpeaker speaker)
    {
        if (!speaker || !_bubbles.TryGetValue(speaker, out var bubble)) return;

        _bubbles.Remove(speaker);
        if (_current == bubble) _current = null;
        if (!bubble || !bubble.isActiveAndEnabled) return;

        _stack.Remove(bubble);
        bubble.HideContinuePrompt();
        bubble.Element.Hide(_fadeOut);
    }

    public void OnConversationStarted()
    {
    }

    public void OnConversationEnded()
    {
        HideAllExcept(null);
        _current = null;
        Focus = null;
    }

    public void SetLineTags(LineTags tags) => _lineTags = tags;

    public void BeginLine(string speakerName, bool isNarrator)
    {
        var speaker = FindSpeaker(speakerName, isNarrator);
        HideAllExcept(speaker);

        if (!speaker)
        {
            _current = null;
            return;
        }

        SpeakerClaimed?.Invoke(speaker);

        if (!_bubbles.TryGetValue(speaker, out var bubble) || !bubble || !bubble.isActiveAndEnabled)
        {
            bubble = Spawn(speaker);
            _bubbles[speaker] = bubble;
        }

        bubble.Setup(isNarrator ? null : speaker.Character);
        if (!isNarrator && !string.IsNullOrEmpty(speaker.NameConcept)) bubble.SetNameConcept(speaker.NameConcept);
        bool plain = _lineTags != null && _lineTags.Has("plain");
        bubble.SetGalactic(!plain && SpeaksGalactic(speaker, isNarrator), DialogueLocalization.TextLocale(_lineTags), _lineTags?.Id, _priority != DialogueBubblePriority.Ambient);
        _lineTags = null;
        _stack.SetPriority(bubble, PriorityOf(speaker));
        _current = bubble;
    }

    public void BuildText(string text, bool append)
    {
        if (_current) _current.Build(text, append);
    }

    public void HurryUp()
    {
        if (_current) _current.HurryUp();
    }

    public void ForceComplete()
    {
        if (_current) _current.ForceComplete();
    }

    public void ShowContinuePrompt()
    {
        if (_current) _current.ShowContinuePrompt();
    }

    public void HideContinuePrompt()
    {
        if (_current) _current.HideContinuePrompt();
    }

    private static bool SpeaksGalactic(DialogueSpeaker speaker, bool isNarrator)
    {
        var character = speaker.Character;
        if (!character || character.language != CharacterLanguage.Galactic) return false;
        return !isNarrator || character.Matches(ConversationManager.NARRATOR_NAME);
    }

    private DialogueSpeaker FindSpeaker(string speakerName, bool isNarrator)
    {
        if (isNarrator)
        {
            if (!Focus)
                Debug.LogWarning("[Dialogue] Narrator без Focus: некому показывать реплику");
            return Focus;
        }

        if (Focus && Focus.Character && Focus.Character.Matches(speakerName))
            return Focus;

        var context = ContextManager.Instance;
        if (context != null && context.dialogueSpeakers.TryGet(speakerName, out var speaker))
            return speaker;

        Debug.LogWarning($"[Dialogue] Говорящий '{speakerName}' не найден в сцене");
        return null;
    }

    private DialogueBubble Spawn(DialogueSpeaker speaker)
    {
        var element = WorldUIManager.Instance
            .Spawn(_priority == DialogueBubblePriority.Ambient ? AmbientKey : BubbleKey, speaker.HeadAnchor)
            .FadeIn(_fadeIn)
            .FromBelow(20f)
            .MoveUp(20f)
            .Keep()
            .Play();

        element.SetTarget(speaker.HeadAnchor, speaker.AnchorOffset);

        var bubble = element.GetComponent<DialogueBubble>();
        _stack.Add(bubble, PriorityOf(speaker));
        return bubble;
    }

    private void HideAllExcept(DialogueSpeaker keep)
    {
        _toHide.Clear();
        foreach (var pair in _bubbles)
            if (pair.Key != keep)
                _toHide.Add(pair.Key);

        foreach (var speaker in _toHide)
        {
            var bubble = _bubbles[speaker];
            _bubbles.Remove(speaker);
            if (!bubble || !bubble.isActiveAndEnabled) continue;

            _stack.Remove(bubble);
            bubble.HideContinuePrompt();
            bubble.Element.Hide(_fadeOut);
        }
    }

    private DialogueBubblePriority PriorityOf(DialogueSpeaker speaker)
    {
        if (_priority == DialogueBubblePriority.Ambient)
            return DialogueBubblePriority.Ambient;
        if (Focus && (speaker == Focus || speaker.IsPlayer))
            return DialogueBubblePriority.Focus;
        return DialogueBubblePriority.Conversation;
    }
}
