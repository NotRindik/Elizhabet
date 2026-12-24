using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public enum DevTextStyle
{
    Normal,
    Echo,
    Error
}

public class DevConsoleView
{
    private const int OutputLimit = 300;
    private const int SuggestionLimit = 60;
    private const long ToastTime = 2500;
    private const string WidthPref = "DevConsole.Width";
    private const string HeightPref = "DevConsole.Height";
    private const float DefaultHeight = 300;
    private const float MinHeight = 130;
    private const float MinWidth = 420;
    private const float ScreenMargin = 60;

    private readonly DevConsole _console;
    private readonly VisualElement _root;
    private readonly VisualElement _panel;
    private readonly VisualElement _window;
    private readonly VisualElement _outputPage;
    private readonly VisualElement _errorsPage;
    private readonly VisualElement _hint;
    private readonly ScrollView _output;
    private readonly ScrollView _errors;
    private readonly ScrollView _suggestions;
    private readonly TextField _field;
    private readonly Button _outputTab;
    private readonly Button _errorsTab;
    private readonly Label _toast;
    private readonly Dictionary<DevLogEntry, DevErrorRow> _rows = new();

    private DevLine _line;
    private int _selected = -1;
    private int _lastCaret = -1;
    private float _width;
    private float _height;
    private IVisualElementScheduledItem _toastHide;

    public DevConsoleView(DevConsole console, VisualElement root)
    {
        _console = console;
        _root = root;
        root.pickingMode = PickingMode.Ignore;
        root.AddToClassList("dev-root");

        _toast = Text("", "dev-toast");
        _toast.pickingMode = PickingMode.Ignore;
        root.Add(_toast);

        _panel = Box("dev-panel", root);
        _window = Box("dev-window", _panel);
        var header = Box("dev-header", _window);
        _outputTab = Tab("Console", () => ShowErrors(false), header);
        _errorsTab = Tab("Errors", () => ShowErrors(true), header);
        Box("dev-space", header);
        header.Add(Switch("Pause game", _console.PausesGame, on => _console.PausesGame = on));

        _outputPage = Box("dev-page", _window);
        _output = Scroll("dev-output", _outputPage);

        _errorsPage = Box("dev-page", _window);
        var tools = Box("dev-tools", _errorsPage);
        tools.Add(Switch("Warnings", false, on => _errors.EnableInClassList("dev-errors--warnings", on)));
        tools.Add(new Button(CopyErrors) { text = "Copy all", focusable = false });
        tools.Add(new Button(_console.ErrorLog.Clear) { text = "Clear", focusable = false });
        _errors = Scroll("dev-errors", _errorsPage);

        var input = Box("dev-input", _window);
        input.Add(Text(">", "dev-prompt"));
        _field = new TextField { name = "dev-field" };
        _field.AddToClassList("dev-field");
        input.Add(_field);

        _hint = Box("dev-hint", _window);
        _suggestions = Scroll("dev-suggestions", _panel);

        AddHandle("dev-resize--bottom", false, true);
        AddHandle("dev-resize--right", true, false);
        AddHandle("dev-resize--corner", true, true);
        SetSize(PlayerPrefs.GetFloat(WidthPref, 0), PlayerPrefs.GetFloat(HeightPref, DefaultHeight));

        _field.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
        _field.RegisterCallback<NavigationMoveEvent>(Swallow, TrickleDown.TrickleDown);
        _field.RegisterCallback<NavigationSubmitEvent>(Swallow, TrickleDown.TrickleDown);
        _field.RegisterCallback<NavigationCancelEvent>(Swallow, TrickleDown.TrickleDown);
        _field.RegisterValueChangedCallback(_ =>
        {
            _console.History.Leave();
            Analyse();
        });
        _field.schedule.Execute(WatchCaret).Every(50);

        _console.ErrorLog.Added += OnErrorAdded;
        _console.ErrorLog.Repeated += OnErrorRepeated;
        _console.ErrorLog.Removed += OnErrorRemoved;

        ShowErrors(false);
        UpdateErrorsTab();
        _panel.style.display = DisplayStyle.None;
        _toast.style.display = DisplayStyle.None;
    }

    public void Show()
    {
        _toast.style.display = DisplayStyle.None;
        _panel.style.display = DisplayStyle.Flex;
        SetText("");
        FocusField();
        ScrollDown();
    }

    public void Hide()
    {
        _field.Blur();
        _panel.style.display = DisplayStyle.None;
    }

    public void Print(string text, DevTextStyle style)
    {
        var line = Text(text, "dev-line");
        line.AddToClassList("dev-line--" + style.ToString().ToLowerInvariant());
        line.selection.isSelectable = true;
        _output.Add(line);
        if (_output.childCount > OutputLimit)
            _output.RemoveAt(0);
        ScrollDown();
    }

    public void ClearOutput() => _output.Clear();

    public void Toast(string text)
    {
        _toast.text = text;
        _toast.style.display = DisplayStyle.Flex;
        _toastHide ??= _toast.schedule.Execute(() => _toast.style.display = DisplayStyle.None);
        _toastHide.ExecuteLater(ToastTime);
    }

    private void AddHandle(string style, bool horizontal, bool vertical) => _window.Add(new DevResizeHandle(style,
        position => SetSize(horizontal ? position.x : _width, vertical ? position.y : _height),
        () => SetSize(horizontal ? 0 : _width, vertical ? DefaultHeight : _height),
        SaveSize));

    private void SetSize(float width, float height)
    {
        Vector2 screen = _root.layout.size;
        if (screen.x > 0)
        {
            bool full = width <= 0 || width > screen.x - ScreenMargin * 0.5f;
            width = full ? 0 : Mathf.Max(width, MinWidth);
            height = Mathf.Clamp(height, MinHeight, screen.y - ScreenMargin);
        }
        _width = width;
        _height = height;
        _panel.style.width = width > 0 ? width : Length.Percent(100);
        _window.style.height = height;
    }

    private void SaveSize()
    {
        PlayerPrefs.SetFloat(WidthPref, _width);
        PlayerPrefs.SetFloat(HeightPref, _height);
        FocusField();
    }

    private void OnKey(KeyDownEvent evt)
    {
        switch (evt.keyCode)
        {
            case KeyCode.Tab:
                Insert(Mathf.Max(_selected, 0));
                break;
            case KeyCode.Return:
            case KeyCode.KeypadEnter:
                if (_selected >= 0) Insert(_selected);
                else Submit();
                break;
            case KeyCode.UpArrow:
                if (_selected >= 0) Select(_selected - 1);
                else Browse(-1);
                break;
            case KeyCode.DownArrow:
                if (_selected < 0 && _console.History.IsBrowsing) Browse(1);
                else Select(_selected + 1);
                break;
            case KeyCode.PageUp:
                _output.verticalScroller.ScrollPageUp();
                break;
            case KeyCode.PageDown:
                _output.verticalScroller.ScrollPageDown();
                break;
            case KeyCode.BackQuote:
            case KeyCode.Escape:
                break;
            default:
                if (evt.character is '`' or '~' or 'ё' or 'Ё' or '\t' or '\n' or '\r') break;
                return;
        }
        Swallow(evt);
    }

    private void Swallow(EventBase evt)
    {
        evt.StopImmediatePropagation();
        _field.focusController?.IgnoreEvent(evt);
    }

    private void Submit()
    {
        string text = _field.value;
        SetText("");
        ShowErrors(false);
        _console.Submit(text);
    }

    private void Browse(int step)
    {
        if (_console.History.TryMove(step, out string line))
            SetText(line);
    }

    private void Insert(int index)
    {
        if (_line == null || index >= _line.Suggestions.Count) return;
        string text = _line.Complete(_line.Suggestions[index], out int caret);
        SetText(text, caret);
    }

    private void SetText(string text, int caret = -1)
    {
        if (caret < 0) caret = text.Length;
        _field.SetValueWithoutNotify(text);
        _field.SelectRange(caret, caret);
        Analyse(caret);
        _field.schedule.Execute(() =>
        {
            if (_field.value == text)
                _field.SelectRange(caret, caret);
        });
    }

    private void WatchCaret()
    {
        if (_console.IsOpen && _field.cursorIndex != _lastCaret)
            Analyse();
    }

    private void Analyse() => Analyse(_field.cursorIndex);

    private void Analyse(int caret)
    {
        string text = _field.value ?? "";
        caret = Mathf.Clamp(caret, 0, text.Length);
        _lastCaret = caret;
        _line = new DevLine(_console.Registry, text, caret);
        _field.EnableInClassList("dev-field--error", _line.ErrorIsVisible);
        ShowHint();
        ShowSuggestions();
    }

    private void ShowHint()
    {
        _hint.Clear();
        var line = _line;
        while (line.Nested?.Command != null)
            line = line.Nested;

        if (line.Command != null)
        {
            _hint.Add(Text(line.Command.Name, "dev-hint__name"));
            for (int i = 0; i < line.Command.Parameters.Count; i++)
            {
                var label = Text(line.Command.Parameters[i].Usage, "dev-hint__param");
                label.EnableInClassList("dev-hint__param--active", i == line.ActiveParameter);
                _hint.Add(label);
            }
            _hint.Add(Text(line.Command.Help, "dev-hint__help"));
        }
        if (_line.ErrorIsVisible)
            _hint.Add(Text(_line.Error, "dev-hint__error"));
    }

    private void ShowSuggestions()
    {
        _selected = -1;
        _suggestions.Clear();
        _suggestions.scrollOffset = Vector2.zero;
        int count = Mathf.Min(_line.Suggestions.Count, SuggestionLimit);
        for (int i = 0; i < count; i++)
        {
            int index = i;
            var row = Box("dev-suggestion", _suggestions);
            row.Add(Text(_line.Suggestions[i], "dev-suggestion__name"));
            if (!string.IsNullOrEmpty(_line.Suggestions[i].Note))
                row.Add(Text(_line.Suggestions[i].Note, "dev-suggestion__note"));
            row.RegisterCallback<PointerDownEvent>(evt =>
            {
                evt.StopPropagation();
                Insert(index);
                FocusField();
            });
        }
        if (_line.Suggestions.Count > count)
            _suggestions.Add(Text($"… {_line.Suggestions.Count - count} more", "dev-suggestion__note"));
        _suggestions.style.display = count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void Select(int index)
    {
        int count = Mathf.Min(_line.Suggestions.Count, SuggestionLimit);
        if (index >= count) return;
        if (_selected >= 0) _suggestions[_selected].RemoveFromClassList("dev-suggestion--selected");
        _selected = index;
        if (index < 0) return;
        _suggestions[index].AddToClassList("dev-suggestion--selected");
        _suggestions.ScrollTo(_suggestions[index]);
    }

    private void ShowErrors(bool errors)
    {
        _errorsPage.style.display = errors ? DisplayStyle.Flex : DisplayStyle.None;
        _outputPage.style.display = errors ? DisplayStyle.None : DisplayStyle.Flex;
        _errorsTab.EnableInClassList("dev-tab--active", errors);
        _outputTab.EnableInClassList("dev-tab--active", !errors);
        FocusField();
    }

    private void OnErrorAdded(DevLogEntry entry)
    {
        var row = new DevErrorRow(entry);
        _rows[entry] = row;
        _errors.Add(row);
        UpdateErrorsTab();
    }

    private void OnErrorRepeated(DevLogEntry entry)
    {
        _rows[entry].Refresh();
        UpdateErrorsTab();
    }

    private void OnErrorRemoved(DevLogEntry entry)
    {
        _rows[entry].RemoveFromHierarchy();
        _rows.Remove(entry);
        UpdateErrorsTab();
    }

    private void UpdateErrorsTab()
    {
        int kinds = _console.ErrorLog.Entries.Count(e => !e.IsWarning);
        _errorsTab.text = kinds == 0 ? "Errors" : $"Errors {kinds}";
        _errorsTab.EnableInClassList("dev-tab--alert", kinds > 0);
    }

    private void CopyErrors() =>
        GUIUtility.systemCopyBuffer = string.Join("\n\n", _console.ErrorLog.Entries.Select(DevErrorRow.Describe));

    private void FocusField() => _field.schedule.Execute(() =>
    {
        if (_console.IsOpen) _field.Focus();
    });

    private void ScrollDown() => _output.schedule.Execute(() =>
        _output.scrollOffset = new Vector2(0, _output.verticalScroller.highValue)).ExecuteLater(20);

    private static Label Text(DevSuggestion suggestion, string style)
    {
        var label = Text(suggestion.Value, style);
        if (suggestion.MatchStart < 0 || suggestion.MatchLength == 0) return label;

        label.enableRichText = true;
        label.text = suggestion.Value
            .Insert(suggestion.MatchStart + suggestion.MatchLength, "</b></u>")
            .Insert(suggestion.MatchStart, "<u><b>");
        return label;
    }

    private static Label Text(string text, string style)
    {
        var label = new Label(text) { enableRichText = false };
        label.AddToClassList(style);
        return label;
    }

    private static VisualElement Box(string style, VisualElement parent)
    {
        var box = new VisualElement();
        box.AddToClassList(style);
        parent.Add(box);
        return box;
    }

    private static ScrollView Scroll(string style, VisualElement parent)
    {
        var scroll = new ScrollView(ScrollViewMode.Vertical) { focusable = false };
        scroll.AddToClassList(style);
        scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        parent.Add(scroll);
        return scroll;
    }

    private static Button Tab(string text, System.Action onClick, VisualElement parent)
    {
        var tab = new Button(onClick) { text = text, focusable = false };
        tab.AddToClassList("dev-tab");
        parent.Add(tab);
        return tab;
    }

    private static Toggle Switch(string text, bool value, System.Action<bool> onChange)
    {
        var toggle = new Toggle { text = text, value = value, focusable = false };
        toggle.AddToClassList("dev-switch");
        toggle.RegisterValueChangedCallback(evt => onChange(evt.newValue));
        return toggle;
    }
}
