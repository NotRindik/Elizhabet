using System;
using UnityEngine;
using UnityEngine.InputSystem;

public static class InputDevices
{
    public static bool UsingGamepad { get; private set; }
    public static event Action<bool> OnSchemeChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Init()
    {
        InputSystem.onActionChange -= OnActionChange;
        InputSystem.onActionChange += OnActionChange;
        UsingGamepad = false;
        OnSchemeChanged = null;
    }

    private static void OnActionChange(object obj, InputActionChange change)
    {
        if (change != InputActionChange.ActionStarted && change != InputActionChange.ActionPerformed)
            return;
        if (obj is not InputAction action)
            return;

        var device = action.activeControl?.device;
        if (device is Gamepad || device is Joystick)
            Set(true);
        else if (device is Keyboard || device is Mouse || device is Pen)
            Set(false);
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
