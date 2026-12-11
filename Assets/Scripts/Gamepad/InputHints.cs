using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;

public static class InputHints
{
    public const string KeyboardGroup = "Keyboard&Mouse";
    public const string GamepadGroup = "Gamepad";

    public static event Action OnChanged;

    private static readonly Regex Token = new Regex(@"\{([A-Za-z0-9_]+/[A-Za-z0-9_]+)\}");

    private static readonly Dictionary<string, string> KeyboardNames = new Dictionary<string, string>
    {
        { "LMB", "ЛКМ" },
        { "RMB", "ПКМ" },
        { "MMB", "СКМ" },
        { "Left Button", "ЛКМ" },
        { "Right Button", "ПКМ" },
        { "Middle Button", "СКМ" },
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        OnChanged = null;
        InputDevices.OnSchemeChanged -= OnScheme;
        InputDevices.OnSchemeChanged += OnScheme;
        InputDevices.OnPadChanged -= Raise;
        InputDevices.OnPadChanged += Raise;
        InputManager.OnRebindComplete -= Raise;
        InputManager.OnRebindComplete += Raise;
    }

    private static void OnScheme(bool gamepad) => Raise();

    private static void Raise() => OnChanged?.Invoke();

    public static string Label(string actionPath) => Label(actionPath, InputDevices.UsingGamepad);

    public static string Label(string actionPath, bool gamepad)
    {
        var action = FindAction(actionPath);
        if (action == null)
            return actionPath;
        return gamepad ? GamepadLabel(action) : KeyboardLabel(action);
    }

    public static string Format(string text) => Format(text, InputDevices.UsingGamepad);

    public static string Format(string text, bool gamepad)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0)
            return text;
        return Token.Replace(text, m => Label(m.Groups[1].Value, gamepad));
    }

    private static InputAction FindAction(string actionPath)
    {
        var actions = InputManager.inputActions;
        if (actions == null)
            return null;
        return actions.asset.FindAction(actionPath);
    }

    private static string GamepadLabel(InputAction action)
    {
        var sb = new StringBuilder();
        var bindings = action.bindings;
        for (int i = 0; i < bindings.Count; i++)
        {
            var b = bindings[i];
            if (b.isPartOfComposite || !InGroup(b, GamepadGroup))
                continue;
            string label;
            if (b.isComposite)
                label = action.GetBindingDisplayString(i);
            else
                label = GamepadControlName(b.effectivePath);
            Append(sb, label);
        }
        if (sb.Length == 0)
            return action.GetBindingDisplayString(InputBinding.MaskByGroup(GamepadGroup));
        return sb.ToString();
    }

    private static string KeyboardLabel(InputAction action)
    {
        var sb = new StringBuilder();
        var bindings = action.bindings;
        for (int i = 0; i < bindings.Count; i++)
        {
            var b = bindings[i];
            if (b.isPartOfComposite)
                continue;
            if (b.isComposite)
            {
                if (!CompositeInGroup(bindings, i, KeyboardGroup))
                    continue;
            }
            else if (!InGroup(b, KeyboardGroup))
                continue;
            var label = action.GetBindingDisplayString(i);
            Append(sb, KeyboardNames.TryGetValue(label, out var ru) ? ru : label);
        }
        return sb.ToString();
    }

    private static string GamepadControlName(string path)
    {
        if (string.IsNullOrEmpty(path))
            return string.Empty;
        int slash = path.IndexOf('/');
        var control = slash >= 0 ? path.Substring(slash + 1) : path;
        return PadButton(control) ?? InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
    }

    public static string PadButton(string control) => PadButton(control, InputDevices.Pad);

    public static string PadButton(string control, PadFamily pad) => pad switch
    {
        PadFamily.PlayStation => control switch
        {
            "buttonSouth" => "Cross",
            "buttonEast" => "Circle",
            "buttonWest" => "Square",
            "buttonNorth" => "Triangle",
            "leftShoulder" => "L1",
            "rightShoulder" => "R1",
            "leftTrigger" => "L2",
            "rightTrigger" => "R2",
            "start" => "Options",
            "select" => "Share",
            "leftStickPress" => "L3",
            "rightStickPress" => "R3",
            _ => CommonPadControl(control)
        },
        PadFamily.Switch => control switch
        {
            "buttonSouth" => "B",
            "buttonEast" => "A",
            "buttonWest" => "Y",
            "buttonNorth" => "X",
            "leftShoulder" => "L",
            "rightShoulder" => "R",
            "leftTrigger" => "ZL",
            "rightTrigger" => "ZR",
            "start" => "+",
            "select" => "-",
            "leftStickPress" => "LS",
            "rightStickPress" => "RS",
            _ => CommonPadControl(control)
        },
        _ => control switch
        {
            "buttonSouth" => "A",
            "buttonEast" => "B",
            "buttonWest" => "X",
            "buttonNorth" => "Y",
            "leftShoulder" => "LB",
            "rightShoulder" => "RB",
            "leftTrigger" => "LT",
            "rightTrigger" => "RT",
            "start" => "Start",
            "select" => "Select",
            "leftStickPress" => "LS",
            "rightStickPress" => "RS",
            _ => CommonPadControl(control)
        }
    };

    private static string CommonPadControl(string control) => control switch
    {
        "leftStick" => "Левый стик",
        "rightStick" => "Правый стик",
        "dpad" => "D-pad",
        "dpad/up" => "D-pad ↑",
        "dpad/down" => "D-pad ↓",
        "dpad/left" => "D-pad ←",
        "dpad/right" => "D-pad →",
        _ => null
    };

    private static bool InGroup(InputBinding b, string group)
    {
        if (string.IsNullOrEmpty(b.groups))
            return false;
        foreach (var g in b.groups.Split(InputBinding.Separator))
            if (g == group)
                return true;
        return false;
    }

    private static bool CompositeInGroup(IReadOnlyList<InputBinding> bindings, int compositeIndex, string group)
    {
        for (int i = compositeIndex + 1; i < bindings.Count && bindings[i].isPartOfComposite; i++)
            if (InGroup(bindings[i], group))
                return true;
        return false;
    }

    private static void Append(StringBuilder sb, string label)
    {
        if (string.IsNullOrEmpty(label))
            return;
        if (sb.Length > 0)
        {
            var current = sb.ToString();
            foreach (var part in current.Split('/'))
                if (part == label)
                    return;
            sb.Append('/');
        }
        sb.Append(label);
    }
}
