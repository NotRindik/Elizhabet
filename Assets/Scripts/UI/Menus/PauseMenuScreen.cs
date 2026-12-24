using System;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class PauseMenuScreen : MonoBehaviour
{
    [SerializeField] private VisualTreeAsset settingsTemplate;
    [SerializeField] private AudioMixer mixer;

    private readonly MenuBackGuard _back = new();
    private VisualElement _root, _main, _settingsPage;
    private SettingsView _settings;
    private IDisposable _openEscape;
    private bool _isShown;
    private bool _inSettings;

    private void OnEnable()
    {
        _root = GetComponent<UIDocument>().rootVisualElement;
        _main = _root.Q("page-main");
        _settingsPage = _root.Q("page-settings");

        var list = _root.Q("main-list");
        list.Clear();
        list.Add(MenuWidgets.MenuButton("Continue", () => ShowHide(false)));
        list.Add(MenuWidgets.MenuButton("Options", OpenSettings));
        list.Add(MenuWidgets.MenuButton("Main Menu", MainMenu));
        list.Add(MenuWidgets.MenuButton("Quit Game", Application.Quit));

        if (settingsTemplate)
            _settings = new SettingsView(_settingsPage, settingsTemplate, mixer, CloseSettings);

        _root.RegisterCallback<NavigationCancelEvent>(OnCancel, TrickleDown.TrickleDown);
        _root.style.display = DisplayStyle.None;
    }

    private void Start()
    {
        SettingsView.ApplySavedSettings(mixer);
        if (InputManager.Instance != null)
            _openEscape = InputManager.Instance.Escape.PushRoot(() => ShowHide(true));
    }

    private void OnDisable()
    {
        _root?.UnregisterCallback<NavigationCancelEvent>(OnCancel, TrickleDown.TrickleDown);
        _settings?.Dispose();
    }

    private void OnDestroy()
    {
        CameraPointExtension.SetPaused(this, false);
        _openEscape?.Dispose();
        _openEscape = null;
        _back.Release();

        if (_isShown)
        {
            _isShown = false;
            TimeManager.UnFreeze();
            InputManager.inputActions?.Player.Enable();
        }
    }

    private void OnCancel(NavigationCancelEvent e)
    {
        if (!_isShown)
            return;
        Back();
        e.StopPropagation();
    }

    private void Back()
    {
        if (!_back.TryConsume())
            return;
        if (_inSettings)
        {
            if (_settings != null && _settings.IsWaitingForKey)
                return;
            CloseSettings();
            return;
        }
        ShowHide(false);
    }

    private void OpenSettings()
    {
        if (_settings == null)
            return;
        _inSettings = true;
        _main.RemoveFromClassList("page--active");
        _settingsPage.AddToClassList("page--active");
        _settings.Open();
    }

    private void CloseSettings()
    {
        _inSettings = false;
        _settingsPage.RemoveFromClassList("page--active");
        _main.AddToClassList("page--active");
        var buttons = _main.Query<Button>().ToList();
        if (buttons.Count > 1)
            buttons[1].Focus();
    }

    public void MainMenu()
    {
        ShowHide(false);
        GameModeManager.Instance.HandleStartRequest(GameModeManager.Instance.mainMenuMode);
    }

    public void ShowHide(bool show)
    {
        if (_isShown == show)
            return;
        _isShown = show;

        var input = InputManager.inputActions;
        bool inDialogue = DIALOGUE.DialogueSystem.instance != null && DIALOGUE.DialogueSystem.instance.isRunningConversation;

        UISound.Play(show ? UISound.Open : UISound.Close);
        if (show)
        {
            _inSettings = false;
            _settingsPage.RemoveFromClassList("page--active");
            _main.AddToClassList("page--active");
            _root.style.display = DisplayStyle.Flex;
            _back.Hold(Back);
            input.Player.Disable();
            input.Dialogue.Disable();
            _root.schedule.Execute(() => MenuWidgets.FocusFirst(_main)).ExecuteLater(20);
        }
        else
        {
            _back.Release();
            _root.style.display = DisplayStyle.None;
            _root.focusController?.focusedElement?.Blur();
            if (inDialogue)
                input.Dialogue.Enable();
            else
                input.Player.Enable();
        }

        TimeManager.FreezeUnFreeze(show);
        CameraPointExtension.SetPaused(this, show);
    }
}
