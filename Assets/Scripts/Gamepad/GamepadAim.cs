using System;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class GamepadAim : IDisposable
{
    public static float Radius = 4f;
    public static float Deadzone = 0.25f;

    public static Vector2 Stick { get; private set; }
    public static Vector2 Direction { get; private set; } = Vector2.right;

    private readonly InputActionState _point;
    private readonly Transform _owner;

    public GamepadAim(InputActionState point, Transform owner)
    {
        _point = point;
        _owner = owner;
        InputSystem.onAfterUpdate += Tick;
    }

    public void Dispose()
    {
        InputSystem.onAfterUpdate -= Tick;
    }

    private void Tick()
    {
        if (!Application.isPlaying || _owner == null)
            return;
        if (!InputDevices.UsingGamepad)
        {
            Stick = Vector2.zero;
            return;
        }

        var pad = Gamepad.current;
        if (pad == null)
            return;

        var stick = pad.rightStick.ReadValue();
        Stick = stick.magnitude > Deadzone ? stick : Vector2.zero;
        Direction = Stick != Vector2.zero ? Stick.normalized : new Vector2(_owner.FacingSign(), 0f);

        var cam = ContextManager.Instance != null ? ContextManager.Instance.mainCamera : Camera.main;
        if (cam == null)
            return;

        var world = (Vector2)_owner.position + Direction * Radius;
        Vector2 screen = cam.WorldToScreenPoint(world);
        _point.Update(true, screen);
    }
}
