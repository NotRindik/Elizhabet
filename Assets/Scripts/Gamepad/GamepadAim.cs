using System;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class GamepadAim : IDisposable
{
    public static float Radius = 4f;
    public static float Deadzone = 0.25f;

    public static bool AssistEnabled = true;
    public static float AssistRange = 7f;
    public static float AssistAngle = 25f;
    public static float AssistStrength = 0.75f;

    public static Vector2 Stick { get; private set; }
    public static Vector2 RightStick { get; private set; }
    public static Vector2 LeftStick { get; private set; }
    public static Vector2 Direction { get; private set; } = Vector2.right;
    public static Transform AssistTarget { get; private set; }

    private static readonly Collider2D[] Hits = new Collider2D[32];

    private readonly InputActionState _point;
    private readonly Transform _owner;
    private readonly int _targetMask;
    private readonly int _obstacleMask;

    public GamepadAim(InputActionState point, Transform owner)
    {
        _point = point;
        _owner = owner;
        _targetMask = LayerMask.GetMask("Enemy", "PropEnemy");
        _obstacleMask = LayerMask.GetMask("Ground");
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
            Stick = RightStick = LeftStick = Vector2.zero;
            AssistTarget = null;
            return;
        }

        var pad = Gamepad.current;
        if (pad == null)
            return;

        var right = pad.rightStick.ReadValue();
        var left = pad.leftStick.ReadValue();
        RightStick = right.magnitude > Deadzone ? right : Vector2.zero;
        LeftStick = left.magnitude > Deadzone ? left : Vector2.zero;
        Stick = RightStick != Vector2.zero ? RightStick : LeftStick;

        var dir = Stick != Vector2.zero ? Stick.normalized : new Vector2(_owner.FacingSign(), 0f);
        Direction = AssistEnabled ? Assist(dir) : dir;

        var cam = ContextManager.Instance != null ? ContextManager.Instance.mainCamera : Camera.main;
        if (cam == null)
            return;

        var world = (Vector2)_owner.position + Direction * Radius;
        Vector2 screen = cam.WorldToScreenPoint(world);
        _point.Update(true, screen);
    }

    private Vector2 Assist(Vector2 dir)
    {
        AssistTarget = null;
        Vector2 origin = _owner.position;
        var filter = new ContactFilter2D { useTriggers = true, useLayerMask = true, layerMask = _targetMask };
        int count = Physics2D.OverlapCircle(origin, AssistRange, filter, Hits);
        float bestScore = float.MaxValue;
        Vector2 bestDir = dir;

        for (int i = 0; i < count; i++)
        {
            var col = Hits[i];
            if (col == null || !col.enabled || col.transform.IsChildOf(_owner))
                continue;

            Vector2 to = (Vector2)col.bounds.center - origin;
            float dist = to.magnitude;
            if (dist < 0.01f)
                continue;

            float angle = Vector2.Angle(dir, to);
            if (angle > AssistAngle)
                continue;

            if (Physics2D.Linecast(origin, col.bounds.center, _obstacleMask))
                continue;

            float score = angle / AssistAngle + dist / AssistRange;
            if (score < bestScore)
            {
                bestScore = score;
                bestDir = to / dist;
                AssistTarget = col.transform;
            }
        }

        if (AssistTarget == null)
            return dir;
        return Vector3.Slerp(dir, bestDir, AssistStrength).normalized;
    }
}
