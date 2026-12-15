using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

public class SettingsView
{
    private enum Tab { Audio, Video, Controls }

    private const string VSyncKey = "VSync";
    private const string RumbleKey = "Rumble";

    private static readonly (string label, string action)[] Bindable =
    {
        ("Attack", "Player/Attack"),
        ("Jump", "Player/Jump"),
        ("Dash", "Player/Dash"),
        ("Slide", "Player/Slide"),
        ("Hook", "Player/GrablingHook"),
        ("Interact", "Player/Interact"),
        ("Aim throw", "Player/ThrowItem"),
        ("Throw", "Player/ThrowAlt"),
        ("Hold throw", "Player/ThrowHold"),
        ("Drop item", "Player/OnDrop"),
        ("Previous item", "Player/Previous"),
        ("Next item", "Player/Next"),
        ("Book", "UI/BookOpen"),
        ("Quick inventory", "UI/QuickInventory"),
    };

    private readonly VisualElement _root;
    private readonly VisualElement _tabs;
    private readonly ScrollView _body;
    private readonly VisualElement _footer;
    private readonly AudioMixer _mixer;
    private readonly Action _onBack;
    private readonly Dictionary<Tab, Button> _tabButtons = new();
    private readonly List<(Button button, InputAction action, int index, bool gamepad)> _bindButtons = new();
    private Tab _tab;
    private bool _waiting;

    public bool IsWaitingForKey => _waiting;

    public SettingsView(VisualElement container, VisualTreeAsset template, AudioMixer mixer, Action onBack)
    {
        _mixer = mixer;
        _onBack = onBack;
        container.Clear();
        template.CloneTree(container);
        _root = container.Q("settings");
        _tabs = container.Q("tabs");
        _body = container.Q<ScrollView>("body");
        _footer = container.Q("footer");

        AddTab(Tab.Audio, "Audio");
        AddTab(Tab.Video, "General");
        AddTab(Tab.Controls, "Controls");

        _footer.Add(MenuWidgets.MenuButton("Back", Back));

        InputManager.OnRebindComplete += RefreshBindings;
        ApplySavedSettings(mixer);
    }

    public void Dispose()
    {
        InputManager.OnRebindComplete -= RefreshBindings;
        InputManager.Cleanup();
    }

    public void Open()
    {
        Show(Tab.Audio);
        _tabButtons[Tab.Audio].Focus();
    }

    public bool HandleBack()
    {
        if (_waiting)
            return true;
        Back();
        return true;
    }

    public static void ApplySavedSettings(AudioMixer mixer)
    {
        if (mixer)
        {
            mixer.SetFloat(SettingsManager.Master, ToDb(PlayerPrefs.GetFloat(SettingsManager.Master, 1f)));
            mixer.SetFloat(SettingsManager.Music, ToDb(PlayerPrefs.GetFloat(SettingsManager.Music, 0.5f)));
            mixer.SetFloat(SettingsManager.Sfx, ToDb(PlayerPrefs.GetFloat(SettingsManager.Sfx, 0.5f)));
        }
        QualitySettings.vSyncCount = PlayerPrefs.GetInt(VSyncKey, QualitySettings.vSyncCount);
        GamepadRumble.Enabled = PlayerPrefs.GetInt(RumbleKey, 1) == 1;
    }

    private void Back()
    {
        if (_waiting)
            return;
        PlayerPrefs.Save();
        _onBack?.Invoke();
    }

    private void AddTab(Tab tab, string text)
    {
        var button = new Button(() => Show(tab)) { text = text };
        button.AddToClassList("tab");
        button.RegisterCallback<FocusInEvent>(_ => Show(tab));
        _tabs.Add(button);
        _tabButtons[tab] = button;
    }

    private void Show(Tab tab)
    {
        if (_waiting)
            return;
        bool changed = _tab != tab || _body.contentContainer.childCount == 0;
        _tab = tab;
        foreach (var pair in _tabButtons)
            pair.Value.EnableInClassList("tab--active", pair.Key == tab);
        if (!changed)
            return;

        _body.Clear();
        _bindButtons.Clear();
        switch (tab)
        {
            case Tab.Audio: BuildAudio(); break;
            case Tab.Video: BuildVideo(); break;
            case Tab.Controls: BuildControls(); break;
        }
        _body.scrollOffset = Vector2.zero;
    }

    private void BuildAudio()
    {
        AddVolume("Master", SettingsManager.Master, 1f);
        AddVolume("Music", SettingsManager.Music, 0.5f);
        AddVolume("Effects", SettingsManager.Sfx, 0.5f);
    }

    private void AddVolume(string label, string key, float fallback)
    {
        var row = MenuWidgets.Row(label);
        var slider = new Slider(0f, 1f) { value = PlayerPrefs.GetFloat(key, fallback) };
        slider.AddToClassList("setting-row__slider");
        var value = new Label(Percent(slider.value));
        value.AddToClassList("setting-row__value");
        slider.RegisterValueChangedCallback(e =>
        {
            value.text = Percent(e.newValue);
            SetVolume(key, e.newValue);
            UISound.Play(UISound.Slider);
        });
        MenuWidgets.HoverSound(slider);
        row.Add(slider);
        row.Add(value);
        _body.Add(row);
    }

    private void SetVolume(string key, float vol)
    {
        if (_mixer)
            _mixer.SetFloat(key, ToDb(vol));
        PlayerPrefs.SetFloat(key, vol);
    }

    private static float ToDb(float vol)
    {
        float db = vol <= 0.0001f ? -80f : Mathf.Log10(vol) * 20f;
        return db < -30f ? -80f : db;
    }

    private static string Percent(float v) => Mathf.RoundToInt(v * 100f) + "%";

    private void BuildVideo()
    {
        AddToggle("Fullscreen", () => Screen.fullScreen, v => Screen.fullScreen = v);
        AddToggle("VSync", () => QualitySettings.vSyncCount > 0, v =>
        {
            QualitySettings.vSyncCount = v ? 1 : 0;
            PlayerPrefs.SetInt(VSyncKey, QualitySettings.vSyncCount);
        });
        AddToggle("Gamepad vibration", () => GamepadRumble.Enabled, v =>
        {
            GamepadRumble.Enabled = v;
            PlayerPrefs.SetInt(RumbleKey, v ? 1 : 0);
            if (v)
                GamepadRumble.Pulse(0.3f, 0.5f, 0.15f);
        });
    }

    private void AddToggle(string label, Func<bool> get, Action<bool> set)
    {
        var row = MenuWidgets.Row(label);
        Button button = null;
        button = new Button(() =>
        {
            bool next = !get();
            set(next);
            button.text = next ? "On" : "Off";
            UISound.Play(UISound.Toggle);
        }) { text = get() ? "On" : "Off" };
        MenuWidgets.HoverSound(button);
        button.AddToClassList("bind-button");
        row.Add(button);
        _body.Add(row);
    }

    private void BuildControls()
    {
        var header = new VisualElement();
        header.AddToClassList("bind-header");
        foreach (var title in new[] { "Keyboard", "Gamepad" })
        {
            var l = new Label(title);
            l.AddToClassList("bind-header__label");
            header.Add(l);
        }
        _body.Add(header);

        var asset = InputManager.inputActions?.asset;
        if (asset == null)
            return;

        foreach (var (label, path) in Bindable)
        {
            var action = asset.FindAction(path);
            if (action == null)
                continue;
            var row = MenuWidgets.Row(label);
            row.Add(BindButton(action, false));
            row.Add(BindButton(action, true));
            _body.Add(row);
        }

        var resetRow = new VisualElement();
        resetRow.AddToClassList("settings-footer");
        resetRow.Add(MenuWidgets.SmallButton("Reset to defaults", () =>
        {
            if (_waiting)
                return;
            InputManager.ResetRebinds();
        }, "icon-button--danger"));
        _body.Add(resetRow);
    }

    private Button BindButton(InputAction action, bool gamepad)
    {
        int index = FindBinding(action, gamepad);
        var button = new Button();
        button.AddToClassList("bind-button");
        if (index < 0)
        {
            button.text = "-";
            button.SetEnabled(false);
            return button;
        }

        button.clicked += () => StartRebind(button, action, index, gamepad);
        _bindButtons.Add((button, action, index, gamepad));
        button.text = BindingText(action, index, gamepad);
        return button;
    }

    private void StartRebind(Button button, InputAction action, int index, bool gamepad)
    {
        if (_waiting)
            return;
        _waiting = true;
        button.text = gamepad ? "Press... (Start cancels)" : "Press... (Esc cancels)";
        button.AddToClassList("bind-button--waiting");
        button.schedule.Execute(() =>
            InputManager.Rebind(action, index, gamepad, _ =>
            {
                button.schedule.Execute(() =>
                {
                    _waiting = false;
                    button.RemoveFromClassList("bind-button--waiting");
                    RefreshBindings();
                    button.Focus();
                }).ExecuteLater(100);
            })).ExecuteLater(150);
    }

    private void RefreshBindings()
    {
        foreach (var (button, action, index, gamepad) in _bindButtons)
            if (!button.ClassListContains("bind-button--waiting"))
                button.text = BindingText(action, index, gamepad);
    }

    private static int FindBinding(InputAction action, bool gamepad)
    {
        var bindings = action.bindings;
        for (int i = 0; i < bindings.Count; i++)
        {
            var b = bindings[i];
            if (b.isComposite || b.isPartOfComposite || string.IsNullOrEmpty(b.path))
                continue;
            bool pad = b.path.StartsWith("<Gamepad>");
            bool kb = b.path.StartsWith("<Keyboard>") || b.path.StartsWith("<Mouse>");
            if (gamepad ? pad : kb)
                return i;
        }
        return -1;
    }

    private static string BindingText(InputAction action, int index, bool gamepad)
    {
        var path = action.bindings[index].effectivePath;
        if (string.IsNullOrEmpty(path))
            return "-";
        if (gamepad)
        {
            int slash = path.IndexOf('/');
            var control = slash >= 0 ? path.Substring(slash + 1) : path;
            var pad = InputHints.PadButton(control);
            if (!string.IsNullOrEmpty(pad))
                return pad;
        }
        return InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
    }
}
