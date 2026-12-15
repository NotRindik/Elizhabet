using System;
using UnityEngine;

public class MenuBackGuard
{
    private int _lastFrame = -1;
    private IDisposable _escape;

    public bool TryConsume()
    {
        if (_lastFrame == Time.frameCount)
            return false;
        _lastFrame = Time.frameCount;
        return true;
    }

    public void Hold(Action onBack)
    {
        if (_escape != null || InputManager.Instance == null)
            return;
        _escape = InputManager.Instance.Escape.Push(() =>
        {
            UISound.Play(UISound.Back);
            onBack?.Invoke();
        });
    }

    public void Release()
    {
        _escape?.Dispose();
        _escape = null;
    }
}
