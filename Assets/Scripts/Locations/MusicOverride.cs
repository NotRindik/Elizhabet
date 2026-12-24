using System;
using UnityEngine;

public class MusicOverride : MonoBehaviour
{
    [SerializeField] private EventSound sound;
    [SerializeField, Range(0f, 1f)] private float volume = 1f;
    [SerializeField, Min(0f)] private float fade = 1f;
    [SerializeField] private bool playOnEnable;

    private IDisposable _token;

    private void OnEnable()
    {
        if (playOnEnable)
            Play();
    }

    private void OnDisable()
    {
        Stop();
    }

    public void Play()
    {
        if (_token != null || LocationMusic.Instance == null)
            return;
        _token = LocationMusic.Instance.Override(sound, volume, fade, gameObject.scene);
    }

    public void Stop()
    {
        _token?.Dispose();
        _token = null;
    }
}
