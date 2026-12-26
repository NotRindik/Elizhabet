using Controllers;
using Systems;
using UnityEngine;
using UnityEngine.InputSystem;

public static class GamepadRumble
{
    public static bool Enabled = true;
    public static float Intensity = 1f;

    private static float _low;
    private static float _high;
    private static float _until;
    private static bool _running;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        _low = _high = _until = 0f;
        _running = false;
        EventBus.OnDamageApplied -= OnDamage;
        EventBus.OnDamageApplied += OnDamage;
        InputSystem.onAfterUpdate -= Tick;
        InputSystem.onAfterUpdate += Tick;
        InputDevices.OnSchemeChanged -= OnSchemeChanged;
        InputDevices.OnSchemeChanged += OnSchemeChanged;
        Application.focusChanged -= OnFocusChanged;
        Application.focusChanged += OnFocusChanged;
        Application.quitting -= Stop;
        Application.quitting += Stop;
    }

    public static void Pulse(float low, float high, float duration)
    {
        if (!Enabled || !InputDevices.UsingGamepad || Gamepad.current == null)
            return;
        float now = Time.unscaledTime;
        if (_running && now < _until)
        {
            _low = Mathf.Max(_low, low);
            _high = Mathf.Max(_high, high);
            _until = Mathf.Max(_until, now + duration);
        }
        else
        {
            _low = low;
            _high = high;
            _until = now + duration;
        }
        _running = true;
        Gamepad.current.SetMotorSpeeds(Mathf.Clamp01(_low * Intensity), Mathf.Clamp01(_high * Intensity));
    }

    public static void Stop()
    {
        _running = false;
        _low = _high = 0f;
        var pad = Gamepad.current;
        if (pad != null)
            pad.SetMotorSpeeds(0f, 0f);
    }

    private static void Tick()
    {
        if (_running && Time.unscaledTime >= _until)
            Stop();
    }

    private static void OnDamage(HitInfo info)
    {
        if (info.Target is PlayerController)
        {
            Pulse(0.6f, 0.9f, 0.25f);
            return;
        }
        if (info.Attacker is PlayerController && !HitTarget.IsProp(info))
        {
            if (info.IsCrit)
                Pulse(0.35f, 0.6f, 0.14f);
            else
                Pulse(0.15f, 0.3f, 0.08f);
        }
    }

    private static void OnSchemeChanged(bool gamepad)
    {
        if (!gamepad)
            Stop();
    }

    private static void OnFocusChanged(bool focused)
    {
        if (!focused)
            Stop();
    }
}
