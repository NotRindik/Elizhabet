using System;
using UnityEngine.UIElements;

public static class MenuWidgets
{
    public const string Ornament = "•";

    public static Button MenuButton(string text, Action onClick)
    {
        var button = new Button(Clicked(onClick)) { text = string.Empty };
        button.AddToClassList("menu-button");
        HoverSound(button);
        button.Add(OrnamentLabel());
        var label = new Label(text) { pickingMode = PickingMode.Ignore };
        label.AddToClassList("menu-button__label");
        button.Add(label);
        button.Add(OrnamentLabel());
        return button;
    }

    public static void SetMenuButtonText(Button button, string text)
    {
        var label = button.Q<Label>(className: "menu-button__label");
        if (label != null)
            label.text = text;
    }

    public static Button SmallButton(string text, Action onClick, string extraClass = null)
    {
        var button = new Button(Clicked(onClick)) { text = text };
        button.AddToClassList("icon-button");
        HoverSound(button);
        if (!string.IsNullOrEmpty(extraClass))
            button.AddToClassList(extraClass);
        return button;
    }

    public static VisualElement Row(string label)
    {
        var row = new VisualElement();
        row.AddToClassList("setting-row");
        var text = new Label(label) { pickingMode = PickingMode.Ignore };
        text.AddToClassList("setting-row__label");
        row.Add(text);
        row.RegisterCallback<FocusInEvent>(_ => row.AddToClassList("setting-row--focused"));
        row.RegisterCallback<FocusOutEvent>(_ => row.RemoveFromClassList("setting-row--focused"));
        return row;
    }

    public static void FocusFirst(VisualElement container)
    {
        var first = container.Query<VisualElement>().Where(e => e.focusable && e.canGrabFocus && e.enabledInHierarchy).First();
        first?.Focus();
    }

    public static Action Clicked(Action onClick, string sound = UISound.Click) => () =>
    {
        UISound.Play(sound);
        onClick?.Invoke();
    };

    public static void HoverSound(VisualElement element)
    {
        element.RegisterCallback<PointerEnterEvent>(_ =>
        {
            if (element.enabledInHierarchy && element.focusController?.focusedElement != element)
                UISound.Play(UISound.Hover);
        });
        element.RegisterCallback<FocusInEvent>(_ => UISound.Play(UISound.Hover));
    }

    private static Label OrnamentLabel()
    {
        var label = new Label(Ornament) { pickingMode = PickingMode.Ignore };
        label.AddToClassList("menu-button__ornament");
        return label;
    }
}
