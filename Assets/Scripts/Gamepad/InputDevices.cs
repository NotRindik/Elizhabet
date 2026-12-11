using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.Switch;

public enum PadFamily
{
    Xbox,
    PlayStation,
    Switch
}

public static class InputDevices
{
    public static bool UsingGamepad { get; private set; }
    public static event Action<bool> OnSchemeChanged;
    public static PadFamily Pad { get; private set; }
    public static event Action OnPadChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Init()
    {
        InputSystem.onActionChange -= OnActionChange;
        InputSystem.onActionChange += OnActionChange;
        UsingGamepad = false;
        OnSchemeChanged = null;
        OnPadChanged = null;
        Pad = Gamepad.current != null ? Family(Gamepad.current) : PadFamily.Xbox;
    }

    private static void OnActionChange(object obj, InputActionChange change)
    {
        if (change != InputActionChange.ActionStarted && change != InputActionChange.ActionPerformed)
            return;
        if (obj is not InputAction action)
            return;

        var device = action.activeControl?.device;
        if (device is Gamepad || device is Joystick)
        {
            SetPad(Family(device));
            Set(true);
        }
        else if (device is Keyboard || device is Mouse || device is Pen)
            Set(false);
    }

    private static PadFamily Family(InputDevice device) => device switch
    {
        DualShockGamepad => PadFamily.PlayStation,
        SwitchProControllerHID => PadFamily.Switch,
        _ => PadFamily.Xbox
    };

    private static void SetPad(PadFamily pad)
    {
        if (Pad == pad)
            return;
        Pad = pad;
        OnPadChanged?.Invoke();
    }

    private static void Set(bool gamepad)
    {
        if (UsingGamepad == gamepad)
            return;
        UsingGamepad = gamepad;
        Cursor.visible = !gamepad;
        OnSchemeChanged?.Invoke(gamepad);
    }
}
