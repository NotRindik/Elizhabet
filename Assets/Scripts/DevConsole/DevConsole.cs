using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

public class DevConsole : MonoBehaviour
{
    private const string PausePref = "DevConsole.Pause";

    [SerializeField] private PanelSettings panelSettings;
    [SerializeField] private StyleSheet styles;

    private PanelSettings _panel;
    private DevConsoleView _view;
    private UIDocumentBlit _blit;
    private DevCommandRegistry _registry;
    private InputAction _toggle;
    private IDisposable _escape;
    private bool _froze;

    public DevErrorLog ErrorLog { get; private set; }
    public DevBinds Binds { get; private set; }
    public DevHistory History { get; private set; }
    public bool IsOpen { get; private set; }
    public DevCommandRegistry Registry => _registry ??= new DevCommandRegistry(this);

    public bool PausesGame
    {
        get => PlayerPrefs.GetInt(PausePref, 0) == 1;
        set
        {
            PlayerPrefs.SetInt(PausePref, value ? 1 : 0);
            Freeze(IsOpen && value);
        }
    }

    private void Awake()
    {
        if (!Debug.isDebugBuild)
        {
            enabled = false;
            Destroy(gameObject);
            return;
        }

        ErrorLog = new DevErrorLog();
        Binds = DevBinds.Load();
        History = new DevHistory();

        _panel = Instantiate(panelSettings);
        _panel.sortingOrder = short.MaxValue;
        var document = gameObject.AddComponent<UIDocument>();
        document.panelSettings = _panel;
        document.rootVisualElement.styleSheets.Add(styles);
        _view = new DevConsoleView(this, document.rootVisualElement);
        _blit = gameObject.AddComponent<UIDocumentBlit>();

        _toggle = new InputAction("DevConsole", InputActionType.Button, "<Keyboard>/backquote");
        _toggle.performed += OnToggle;
        _toggle.Enable();
    }

    private void OnDestroy()
    {
        if (ErrorLog == null) return;

        _toggle.performed -= OnToggle;
        _toggle.Dispose();
        ErrorLog.Dispose();
        if (IsOpen) Close();
        _registry?.Dispose();
        Destroy(_panel);
    }

    private void Update()
    {
        ErrorLog.Pump();
        if (IsOpen) return;

        string line = Binds.Pressed();
        if (line != null)
            _view.Toast(Run(line));
    }

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        BlockGameInput(true);
        if (InputManager.Instance)
            _escape = InputManager.Instance.Escape.Push(Close);
        Freeze(PausesGame);
        _blit.BringToFront();
        _view.Show();
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _view.Hide();
        Freeze(false);
        _escape?.Dispose();
        _escape = null;
        BlockGameInput(false);
    }

    public void Submit(string line)
    {
        line = line.Trim();
        if (line.Length == 0) return;
        History.Add(line);
        Run(line);
    }

    public void Print(string text, DevTextStyle style = DevTextStyle.Normal) => _view.Print(text, style);

    public void ClearOutput() => _view.ClearOutput();

    private string Run(string text)
    {
        Print("> " + text, DevTextStyle.Echo);
        var line = new DevLine(Registry, text);
        if (line.Error != null)
            return Failed(line.Command == null ? line.Error : $"{line.Error}\n{line.Command.Usage}");

        try
        {
            string answer = line.Command.Invoke(line.Values);
            if (!string.IsNullOrEmpty(answer))
                Print(answer);
            if (line.Command.Closes)
                Close();
            return string.IsNullOrEmpty(answer) ? text : answer;
        }
        catch (DevCommandException e)
        {
            return Failed(e.Message);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            return Failed($"{e.GetType().Name}: {e.Message}\nThe stack is in Errors");
        }
    }

    private string Failed(string error)
    {
        Print(error, DevTextStyle.Error);
        return error;
    }

    private void OnToggle(InputAction.CallbackContext ctx)
    {
        if (IsOpen) Close();
        else Open();
    }

    private void Freeze(bool freeze)
    {
        if (_froze == freeze) return;
        _froze = freeze;
        TimeManager.FreezeUnFreeze(freeze);
    }

    private static void BlockGameInput(bool block)
    {
        var actions = InputManager.inputActions;
        if (actions == null || !actions.asset) return;
        actions.bindingMask = block ? new InputBinding { action = actions.UI.Settings.name } : null;
    }
}
