using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-900)]
public class LocationAtmosphere : MonoBehaviour
{
    private const float Reach = 1000000f;
    private const int Silence = -10000;

    [SerializeField] private LocationCatalog catalog;
    [SerializeField] private float lookPriority = 2f;

    private readonly List<Volume> _looks = new();
    private AudioReverbZone _zone;
    private LocationReverb _reverb;
    private AudioReverbPreset _preset = AudioReverbPreset.Off;
    private int _room;
    private float _level;
    private float _reverbFade = 1f;
    private VolumeProfile _profile;
    private float _lookFade = 1f;

    private void Awake()
    {
        _zone = gameObject.AddComponent<AudioReverbZone>();
        _zone.minDistance = Reach;
        _zone.maxDistance = Reach * 2f;
        _zone.enabled = false;
        SceneLoader.SceneFlow.Changed += OnSceneChanged;
    }

    private void Start()
    {
        OnSceneChanged(SceneLoader.SceneFlow.CurrentScene);
    }

    private void OnDestroy()
    {
        SceneLoader.SceneFlow.Changed -= OnSceneChanged;
    }

    private void OnSceneChanged(Scene scene)
    {
        var handle = scene.IsValid() && catalog != null ? catalog.Find(scene.name) : null;
        Enter(handle != null ? handle.Reverb : null, handle != null ? handle.Look : null);
    }

    private void Enter(LocationReverb reverb, LocationLook look)
    {
        _reverb = reverb != null && reverb.preset != AudioReverbPreset.Off ? reverb : null;
        if (_reverb != null)
            _reverbFade = _reverb.fade;
        var profile = look != null ? look.profile : null;
        if (look != null)
            _lookFade = look.fade;
        if (profile == _profile)
            return;
        _profile = profile;
        if (profile != null)
            AddLook(profile);
    }

    private void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        TickReverb(dt);
        TickLooks(dt);
    }

    private void TickReverb(float dt)
    {
        bool same = _reverb != null && _reverb.preset == _preset;
        float target = same ? _reverb.amount : 0f;
        _level = Mathf.MoveTowards(_level, target, Step(_reverbFade, dt));
        if (!same && _level <= 0f)
        {
            _preset = _reverb != null ? _reverb.preset : AudioReverbPreset.Off;
            _zone.enabled = _reverb != null;
            if (_reverb == null)
                return;
            _zone.reverbPreset = _preset;
            _room = _zone.room;
            _zone.reverbPreset = AudioReverbPreset.User;
        }
        if (_zone.enabled)
            _zone.room = _level > 0f ? Mathf.Max(Silence, _room + Mathf.RoundToInt(2000f * Mathf.Log10(_level))) : Silence;
    }

    private void AddLook(VolumeProfile profile)
    {
        var look = _looks.Find(v => v.sharedProfile == profile);
        if (look == null)
        {
            var holder = new GameObject(profile.name);
            holder.transform.SetParent(transform, false);
            look = holder.AddComponent<Volume>();
            look.isGlobal = true;
            look.sharedProfile = profile;
            look.weight = 0f;
        }
        _looks.Remove(look);
        _looks.Add(look);
        for (int i = 0; i < _looks.Count; i++)
            _looks[i].priority = lookPriority + i * 0.01f;
    }

    private void TickLooks(float dt)
    {
        float step = Step(_lookFade, dt);
        var top = _looks.Count > 0 && _looks[^1].sharedProfile == _profile ? _looks[^1] : null;
        if (top != null)
            top.weight = Mathf.MoveTowards(top.weight, 1f, step);
        for (int i = _looks.Count - 1; i >= 0; i--)
        {
            var look = _looks[i];
            if (look == top)
                continue;
            if (top == null)
                look.weight = Mathf.MoveTowards(look.weight, 0f, step);
            if (look.weight > 0f && (top == null || top.weight < 1f))
                continue;
            _looks.RemoveAt(i);
            Destroy(look.gameObject);
        }
    }

    private static float Step(float fade, float dt) => fade > 0f ? dt / fade : 1f;
}
