using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using DIALOGUE;
using UnityEngine;
using UnityEngine.InputSystem;

public enum DialogueEndReason
{
    Completed,
    Interrupted
}

[DefaultExecutionOrder(1000)]
public class DialogueService : MonoBehaviour, IGameService
{
    [SerializeField] private DialogueSystem dialogueSystem;
    [SerializeField] private LanguageService language;
    [SerializeField] private DialogueOverridesSO overrides;

    [Header("Bubbles")]
    [SerializeField] private float bubbleGap = 8f;
    [SerializeField] private float stackSmoothTime = 0.08f;
    [SerializeField] private float fadeIn = 0.2f;
    [SerializeField] private float fadeOut = 0.15f;

    [Header("Word focus")]
    [SerializeField] private float focusHoldDuration = 1f;

    [Header("Ambient")]
    [SerializeField] private float ambientLineDelay = 1.2f;
    [SerializeField] private float ambientDelayPerChar = 0.04f;

    private bool _inited;
    private int _conversationStartFrame = -1;
    private bool _navigateHeld;
    private bool _navigateXHeld;
    private IDisposable _skipEscape;
    private Action<DialogueEndReason> _onCurrentEnd;
    private bool _interrupted;

    public event Action<DialogueEndReason> ConversationFinished;

    private class AmbientConversation
    {
        public ConversationManager Conversation;
        public WorldDialogueView View;
        public DialogueSpeaker Source;
    }

    private static readonly Regex RichTextTag = new("<[^>]*>");
    private readonly List<AmbientConversation> _ambient = new();

    public DialogueSystem Dialogue => dialogueSystem;
    public LanguageService Language => language;
    public WorldDialogueView View { get; private set; }
    public WorldChoiceView Choice { get; private set; }
    public DialogueBubbleStack BubbleStack { get; private set; }
    public DialogueWordFocus WordFocus { get; private set; }

    private void Awake() => Init();

    public void Init()
    {
        if (_inited) return;
        _inited = true;

        if (!dialogueSystem)
            dialogueSystem = GetComponent<DialogueSystem>();

        BubbleStack = new DialogueBubbleStack(bubbleGap, stackSmoothTime);
        View = new WorldDialogueView(BubbleStack, fadeIn, fadeOut);
        View.SpeakerClaimed += StopAmbientShowing;
        dialogueSystem.SetDialogueView(View);

        Choice = new WorldChoiceView(BubbleStack, fadeIn, fadeOut);
        Choice.Opened += View.Hide;
        WordFocus = new DialogueWordFocus(() => View.Current, () => language, () => dialogueSystem.isRunningConversation && !Choice.IsOpen, focusHoldDuration);
        dialogueSystem.SetChoiceView(Choice);

        DialogueGameFunctions.Register(dialogueSystem);
        DialogueAudioFunctions.Register(dialogueSystem);
        DialogueLocalization.Register(dialogueSystem, overrides);

        if (!language)
            language = GetComponent<LanguageService>();
        if (language)
            language.Init(dialogueSystem);

        dialogueSystem.onConversationStarted += OnConversationStarted;
        dialogueSystem.onConversationEnded += OnConversationEnded;

        if (InputManager.inputActions != null)
        {
            InputManager.inputActions.Dialogue.Next.performed += OnNext;
            InputManager.inputActions.Dialogue.Focus.performed += OnFocus;
            InputManager.inputActions.UI.Navigate.performed += OnNavigate;
            InputManager.inputActions.UI.Navigate.canceled += OnNavigate;
        }
    }

    private void OnDestroy()
    {
        if (dialogueSystem)
        {
            dialogueSystem.onConversationStarted -= OnConversationStarted;
            dialogueSystem.onConversationEnded -= OnConversationEnded;
        }

        if (InputManager.inputActions != null)
        {
            InputManager.inputActions.Dialogue.Next.performed -= OnNext;
            InputManager.inputActions.Dialogue.Focus.performed -= OnFocus;
            InputManager.inputActions.UI.Navigate.performed -= OnNavigate;
            InputManager.inputActions.UI.Navigate.canceled -= OnNavigate;
        }

        ReleaseSkip();

        if (View != null)
            View.SpeakerClaimed -= StopAmbientShowing;
    }

    private void OnConversationStarted()
    {
        _conversationStartFrame = Time.frameCount;
        SetGameplayInput(false);
        if (InputManager.Instance)
            _skipEscape ??= InputManager.Instance.Escape.Push(Skip);
    }

    private void OnConversationEnded()
    {
        WordFocus.Exit();
        Choice.Close();
        ReleaseSkip();
        SetGameplayInput(true);

        var reason = _interrupted ? DialogueEndReason.Interrupted : DialogueEndReason.Completed;
        var onEnd = _onCurrentEnd;
        _interrupted = false;
        _onCurrentEnd = null;

        ConversationFinished?.Invoke(reason);
        onEnd?.Invoke(reason);
    }

    public bool Play(TextAsset dialogue, DialogueSpeaker focus = null, Action<DialogueEndReason> onEnd = null)
    {
        if (!dialogue || dialogueSystem.isRunningConversation)
            return false;

        View.Focus = focus;
        if (focus) StopAmbientShowing(focus);
        _interrupted = false;
        _onCurrentEnd = onEnd;
        dialogueSystem.Say(dialogue);
        return true;
    }

    public void Skip()
    {
        if (!dialogueSystem.isRunningConversation) return;

        _interrupted = true;
        dialogueSystem.StopConversation();
    }

    public bool CanSkip => _skipEscape != null;

    private void ReleaseSkip()
    {
        _skipEscape?.Dispose();
        _skipEscape = null;
    }

    private void OnNext(InputAction.CallbackContext ctx)
    {
        if (!dialogueSystem.isRunningConversation) return;
        if (Time.frameCount <= _conversationStartFrame) return;

        if (Choice.IsOpen)
        {
            Choice.Confirm();
            return;
        }

        if (WordFocus.IsActive) return;

        dialogueSystem.OnUserPrompt_Next();
    }

    private void OnFocus(InputAction.CallbackContext ctx)
    {
        if (!dialogueSystem.isRunningConversation) return;
        WordFocus.Toggle();
    }

    private void OnNavigate(InputAction.CallbackContext ctx)
    {
        float x = ctx.ReadValue<Vector2>().x;
        if (Mathf.Abs(x) < 0.3f) _navigateXHeld = false;
        else if (!_navigateXHeld && Mathf.Abs(x) >= 0.5f && WordFocus.IsActive)
        {
            _navigateXHeld = true;
            WordFocus.Move(x > 0f ? 1 : -1);
        }

        float y = ctx.ReadValue<Vector2>().y;
        if (Mathf.Abs(y) < 0.3f)
        {
            _navigateHeld = false;
            return;
        }

        if (_navigateHeld || Mathf.Abs(y) < 0.5f || !Choice.IsOpen) return;

        _navigateHeld = true;
        Choice.Move(y > 0f ? -1 : 1);
    }

    private static void SetGameplayInput(bool enabled)
    {
        var input = InputManager.inputActions;
        if (input == null) return;

        if (enabled)
        {
            input.Player.Enable();
            input.UI.BookOpen.Enable();
            input.UI.QuickInventory.Enable();
            input.Dialogue.Disable();
        }
        else
        {
            input.Player.Disable();
            input.UI.BookOpen.Disable();
            input.UI.QuickInventory.Disable();
            input.Dialogue.Enable();
        }
    }

    public bool PlayAmbient(TextAsset dialogue, DialogueSpeaker source, Action onEnd = null, string eventName = null)
    {
        if (!dialogue || !source || IsBusy(source))
            return false;

        var view = new WorldDialogueView(BubbleStack, fadeIn, fadeOut, DialogueBubblePriority.Ambient) { Focus = source };
        var entry = new AmbientConversation
        {
            Conversation = dialogueSystem.CreateConversation(view),
            View = view,
            Source = source
        };

        if (eventName != null)
            entry.Conversation.RegisterValueFunction("Event", _ => eventName);

        entry.Conversation.autoAdvance = AmbientDelay;
        entry.Conversation.onEnded += () =>
        {
            _ambient.Remove(entry);
            dialogueSystem.ReleaseConversation(entry.Conversation);
            onEnd?.Invoke();
        };

        _ambient.Add(entry);
        entry.Conversation.Say(dialogue);

        if (_ambient.Contains(entry) && !entry.Conversation.isConversationActive)
        {
            _ambient.Remove(entry);
            dialogueSystem.ReleaseConversation(entry.Conversation);
            return false;
        }

        return true;
    }

    public void StopAmbient(DialogueSpeaker source)
    {
        for (int i = _ambient.Count - 1; i >= 0; i--)
            if (i < _ambient.Count && _ambient[i].Source == source)
                _ambient[i].Conversation.StopConversation();
    }

    public bool IsBusy(DialogueSpeaker speaker)
    {
        if (dialogueSystem.isRunningConversation && (View.Focus == speaker || View.IsShowing(speaker)))
            return true;

        foreach (var entry in _ambient)
            if (entry.Source == speaker || entry.View.IsShowing(speaker))
                return true;

        return false;
    }

    private void StopAmbientShowing(DialogueSpeaker speaker)
    {
        for (int i = _ambient.Count - 1; i >= 0; i--)
        {
            if (i >= _ambient.Count) continue;
            var entry = _ambient[i];
            if (entry.Source == speaker || entry.View.IsShowing(speaker))
                entry.Conversation.StopConversation();
        }
    }

    private float AmbientDelay(string text)
    {
        int length = string.IsNullOrEmpty(text) ? 0 : RichTextTag.Replace(text, string.Empty).Length;
        return ambientLineDelay + length * ambientDelayPerChar;
    }

    private void Update()
    {
        var mouse = InputDevices.UsingGamepad ? null : Mouse.current;
        bool moved = mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.delta.ReadValue().sqrMagnitude > 0f);

        if (Choice.IsOpen)
        {
            if (moved) Choice.Point(mouse.position.ReadValue(), mouse.leftButton.wasPressedThisFrame);
            return;
        }

        if (!WordFocus.IsActive) return;

        if (moved) WordFocus.Point(mouse.position.ReadValue());
        bool holding = (mouse != null && mouse.leftButton.isPressed)
            || (InputManager.inputActions != null && InputManager.inputActions.Dialogue.Next.IsPressed());
        WordFocus.Tick(holding, Time.unscaledDeltaTime);
    }

    private void LateUpdate()
    {
        for (int i = _ambient.Count - 1; i >= 0; i--)
            if (i < _ambient.Count && !_ambient[i].Source)
                _ambient[i].Conversation.StopConversation();

        BubbleStack?.Update(Time.deltaTime);
    }
}
