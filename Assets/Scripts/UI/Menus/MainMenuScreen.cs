using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class MainMenuScreen : MonoBehaviour
{
    [SerializeField] private VisualTreeAsset settingsTemplate;
    [SerializeField] private AudioMixer mixer;
    [SerializeField, Min(1)] private int slotCount = 3;

    private readonly MenuBackGuard _back = new();
    private readonly Stack<VisualElement> _history = new();
    private VisualElement _root;
    private VisualElement _main, _profiles, _settingsPage;
    private ProfilesView _profilesView;
    private SettingsView _settings;
    private MenuPanorama _panorama;
    private VisualElement _current;
    private bool _starting;

    private const int IntroMs = 200;
    private const int FocusMs = 50;

    private void OnEnable()
    {
        _root = GetComponent<UIDocument>().rootVisualElement;
        _main = _root.Q("page-main");
        _profiles = _root.Q("page-profiles");
        _settingsPage = _root.Q("page-settings");

        var version = _root.Q<Label>("version");
        if (version != null)
            version.text = Application.version;

        var list = _root.Q("main-list");
        list.Clear();
        list.Add(MenuWidgets.MenuButton("Start Game", () => Push(_profiles)));
        list.Add(MenuWidgets.MenuButton("Options", () => Push(_settingsPage), 1));
        list.Add(MenuWidgets.MenuButton("Quit Game", Application.Quit, 2));

        var profilesList = _root.Q("profiles-list");
        profilesList.Clear();
        _profilesView = new ProfilesView(_root.Q("slots"), profilesList, slotCount, StartSlot, Back);

        if (settingsTemplate)
            _settings = new SettingsView(_settingsPage, settingsTemplate, mixer, Back);

        _root.RegisterCallback<NavigationCancelEvent>(OnCancel, TrickleDown.TrickleDown);

        _panorama = new MenuPanorama(_root.Q("panorama"));

        _history.Clear();
        _root.schedule.Execute(() => Show(_main)).ExecuteLater(IntroMs);
        FocusLater(() => MenuWidgets.FocusFirst(_main), IntroMs + FocusMs);
    }

    private void Start()
    {
        SettingsView.ApplySavedSettings(mixer);
    }

    private void OnDisable()
    {
        _root?.UnregisterCallback<NavigationCancelEvent>(OnCancel, TrickleDown.TrickleDown);
        _back.Release();
        _profilesView?.Dispose();
        _settings?.Dispose();
        _panorama?.Dispose();
    }

    private void FocusLater(System.Action focus, int delay = FocusMs) => _root.schedule.Execute(focus).ExecuteLater(delay);

    private void OnCancel(NavigationCancelEvent e)
    {
        Back();
        e.StopPropagation();
    }

    private void Push(VisualElement page)
    {
        if (page == _settingsPage && _settings == null)
            return;
        _history.Push(_current);
        Show(page);
        _back.Hold(Back);

        if (page == _profiles)
            FocusLater(_profilesView.Open);
        else if (page == _settingsPage)
            FocusLater(_settings.Open);
    }

    private void Back()
    {
        if (!_back.TryConsume())
            return;
        if (_current == _settingsPage && _settings != null && _settings.IsWaitingForKey)
            return;
        if (_history.Count == 0)
            return;

        var from = _current;
        Show(_history.Pop());
        if (_history.Count == 0)
            _back.Release();

        var focusTarget = _current == _main ? FindButton(_main, from) : null;
        if (focusTarget != null)
            FocusLater(focusTarget.Focus);
        else
            FocusLater(() => MenuWidgets.FocusFirst(_current));
    }

    private VisualElement FindButton(VisualElement page, VisualElement from)
    {
        var buttons = page.Query<Button>().ToList();
        if (buttons.Count < 2)
            return null;
        return from == _settingsPage ? buttons[1] : buttons[0];
    }

    private void Show(VisualElement page)
    {
        foreach (var p in new[] { _main, _profiles, _settingsPage })
            MenuWidgets.ShowPage(p, p == page);
        _current = page;
    }

    private void StartSlot(int slot)
    {
        if (_starting)
            return;
        _starting = true;
        _back.Release();
        SaveManager.Instance.CurrSlot = slot;
        GameModeManager.Instance.HandleStartRequest(new StoryMode());
    }
}
