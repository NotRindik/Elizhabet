#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

public class EventPreview : ISoundHost
{
    private static EventPreview _shared;
    public static EventPreview Shared => _shared ??= new EventPreview();

    private readonly SoundHostCore _core = new();
    private readonly Stack<AudioSource> _pool = new();
    private GameObject _root;
    private double _last;
    private bool _hooked;

    public IReadOnlyList<EventInstanceData> Instances => _core.Instances;
    public SoundHostCore Core => _core;
    public AudioMixerGroup DefaultOutput => null;
    public float ReverbMix(AudioMixerGroup output) => 0f;

    public EventInstance Play(EventSound sound)
    {
        return Create(sound).Start(new AudioParams(timeScale: TimeScaleReaction.Ignore));
    }

    public EventInstance Create(EventSound sound) => sound != null ? new EventInstance(_core.Rent(sound, this)) : default;

    public EventInstanceData RentInstance(EventSound sound) => _core.Rent(sound, this);

    public void ReleaseInstance(EventInstanceData instance) => _core.Release(instance);

    public void StopAll() => _core.StopAll();

    public void Attach(EventInstanceData instance)
    {
        _core.Attach(instance);
        if (_hooked)
            return;
        _hooked = true;
        _last = EditorApplication.timeSinceStartup;
        EditorApplication.update += Update;
    }

    public bool Admit(EventInstanceData instance) => _core.Admit(instance, (float)EditorApplication.timeSinceStartup, null);
    public bool TryGetGlobal(string name, out float value) => _core.TryGetGlobal(name, out value);
    public void SetGlobal(string name, float value) => _core.SetGlobal(name, value);

    public bool TryGetListener(out Vector3 position)
    {
        position = Vector3.zero;
        return false;
    }

    public void SetSnapshot(object owner, int id, AudioMixerSnapshot snapshot, float weight) => _core.SetSnapshot(owner, id, snapshot, weight);

    private void Update()
    {
        double now = EditorApplication.timeSinceStartup;
        float dt = (float)(now - _last);
        _last = now;
        _core.Tick(dt, 1f);
        if (_core.Instances.Count > 0)
            return;
        EditorApplication.update -= Update;
        _hooked = false;
    }

    public AudioSource Rent()
    {
        if (_root == null)
        {
            _root = new GameObject("EventPreview") { hideFlags = HideFlags.HideAndDontSave };
            _pool.Clear();
        }
        AudioSource src = null;
        while (_pool.Count > 0 && src == null)
            src = _pool.Pop();
        if (src == null)
        {
            var go = new GameObject("Voice") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(_root.transform);
            src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
        }
        src.gameObject.SetActive(true);
        return src;
    }

    public void Return(AudioSource source)
    {
        if (source == null)
            return;
        source.Stop();
        source.clip = null;
        source.gameObject.SetActive(false);
        _pool.Push(source);
    }

    public PlaylistState Playlist(Instrument instrument) => _core.Playlist(instrument);
}
#endif
