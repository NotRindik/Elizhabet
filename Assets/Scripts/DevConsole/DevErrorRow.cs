using UnityEngine;
using UnityEngine.UIElements;

public class DevErrorRow : VisualElement
{
    private readonly DevLogEntry _entry;
    private readonly Label _count;
    private readonly Label _stack;

    public DevErrorRow(DevLogEntry entry)
    {
        _entry = entry;
        AddToClassList("dev-error");
        EnableInClassList("dev-error--warning", entry.IsWarning);

        var head = new VisualElement();
        head.AddToClassList("dev-error__head");
        Add(head);

        _count = Text("dev-error__count");
        head.Add(_count);
        var message = Text("dev-error__message");
        message.text = entry.Message;
        head.Add(message);
        var copy = new Button(() => GUIUtility.systemCopyBuffer = Describe(entry)) { text = "Copy", focusable = false };
        head.Add(copy);

        _stack = Text("dev-error__stack");
        _stack.text = entry.Stack;
        _stack.style.display = DisplayStyle.None;
        Add(_stack);

        message.RegisterCallback<ClickEvent>(_ => _stack.style.display =
            _stack.resolvedStyle.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None);
        Refresh();
    }

    public void Refresh() => _count.text = _entry.Count > 1 ? $"{_entry.Time:HH:mm:ss}  x{_entry.Count}" : $"{_entry.Time:HH:mm:ss}";

    public static string Describe(DevLogEntry entry) => $"[{entry.Time:HH:mm:ss}] x{entry.Count} {entry.Message}\n{entry.Stack}";

    private static Label Text(string style)
    {
        var label = new Label { enableRichText = false };
        label.AddToClassList(style);
        return label;
    }
}
