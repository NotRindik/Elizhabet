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

    private const int FocusMs = 50;

    private void OnEnable()
    {
        _root = GetComponent<UIDocument>().rootVisualElement;
        _main = _root.Q("page-main");
        _settingsPage = _root.Q("page-settings");

        var list = _root.Q("main-list");
        list.Clear();
        list.Add(MenuWidgets.MenuButton("Continue", () => ShowHide(false)));
        list.Add(MenuWidgets.MenuButton("Options", OpenSettings, 1));
        list.Add(MenuWidgets.MenuButton("Main Menu", MainMenu, 2));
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
        MenuWidgets.ShowPage(_main, false);
        MenuWidgets.ShowPage(_settingsPage, true);
        _root.schedule.Execute(_settings.Open).ExecuteLater(FocusMs);
    }

    private void CloseSettings()
    {
        _inSettings = false;
        MenuWidgets.ShowPage(_settingsPage, false);
        MenuWidgets.ShowPage(_main, true);
        var buttons = _main.Query<Button>().ToList();
        if (buttons.Count > 1)
            _root.schedule.Execute(buttons[1].Focus).ExecuteLater(FocusMs);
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
            MenuWidgets.ShowPage(_settingsPage, false);
            _main.RemoveFromClassList("page--active");
            _root.schedule.Execute(() => MenuWidgets.ShowPage(_main, _isShown && !_inSettings)).ExecuteLater(FocusMs);
            _root.style.display = DisplayStyle.Flex;
            _back.Hold(Back);
            input.Player.Disable();
            input.Dialogue.Disable();
            _root.schedule.Execute(() => MenuWidgets.FocusFirst(_main)).ExecuteLater(FocusMs * 2);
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
