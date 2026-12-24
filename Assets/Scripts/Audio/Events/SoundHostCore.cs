using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public class SoundHostCore
{
    private readonly List<EventInstanceData> _instances = new();
    private readonly Stack<EventInstanceData> _pool = new();
    private readonly Dictionary<Instrument, PlaylistState> _playlists = new();
    private readonly Dictionary<EventSound, float> _lastStart = new();
    private readonly Dictionary<string, float> _globals = new();
    private readonly Dictionary<(object owner, int id), (AudioMixerSnapshot snapshot, float weight)> _snapshots = new();
    private readonly HashSet<AudioMixer> _touchedMixers = new();
    private readonly Dictionary<AudioMixer, Dictionary<AudioMixerSnapshot, float>> _byMixer = new();
    private readonly Stack<Dictionary<AudioMixerSnapshot, float>> _mapPool = new();
    private readonly List<AudioMixerSnapshot> _snaps = new();
    private readonly List<float> _weights = new();
    private readonly Dictionary<int, AudioMixerSnapshot[]> _snapArrays = new();
    private readonly Dictionary<int, float[]> _weightArrays = new();
    private bool _snapshotsDirty;
    private AudioParameterBank _bank;
    private bool _bankLoaded;

    public IReadOnlyList<EventInstanceData> Instances => _instances;

    public EventInstanceData Rent(EventSound sound, ISoundHost host)
    {
        var instance = _pool.Count > 0 ? _pool.Pop() : new EventInstanceData();
        instance.Setup(sound, host);
        return instance;
    }

    public void Release(EventInstanceData instance)
    {
        if (instance == null)
            return;
        instance.Release();
        _pool.Push(instance);
    }

    public AudioParameterBank Bank
    {
        get
        {
            if (_bank == null && !_bankLoaded)
            {
                _bankLoaded = true;
                _bank = AudioParameterBank.Load();
            }
            return _bank;
        }
        set => _bank = value;
    }

    public PlaylistState Playlist(Instrument instrument)
    {
        if (!_playlists.TryGetValue(instrument, out var state))
            _playlists[instrument] = state = new PlaylistState();
        return state;
    }

    public void Attach(EventInstanceData instance)
    {
        if (!_instances.Contains(instance))
            _instances.Add(instance);
    }

    public bool Admit(EventInstanceData instance, float now, Vector3? listener)
    {
        var sound = instance.Sound;
        if (sound == null)
            return false;
        if (sound.cooldown > 0f && _lastStart.TryGetValue(sound, out var last) && now - last < sound.cooldown)
            return false;
        if (sound.maxInstances > 0)
        {
            int count = 0;
            EventInstanceData victim = null;
            float best = float.NegativeInfinity;
            foreach (var other in _instances)
            {
                if (other == instance || other.Sound != sound || other.IsDone || other.IsStopping)
                    continue;
                count++;
                float score = sound.stealing switch
                {
                    StealMode.Oldest => other.Age,
                    StealMode.Quietest => -other.CurrentVolume,
                    StealMode.Furthest => listener.HasValue ? Vector3.Distance(listener.Value, other.Position) : other.Age,
                    _ => 0f
                };
                if (score > best)
                {
                    best = score;
                    victim = other;
                }
            }
            if (count >= sound.maxInstances)
            {
                if (sound.stealing == StealMode.None || victim == null)
                    return false;
                victim.Stop(0.03f);
            }
        }
        _lastStart[sound] = now;
        return true;
    }

    public void Tick(float unscaledDt, float timeScale)
    {
        for (int i = _instances.Count - 1; i >= 0; i--)
            if (i < _instances.Count && !_instances[i].Tick(unscaledDt, timeScale))
            {
                var done = _instances[i];
                _instances.RemoveAt(i);
                Release(done);
            }
        if (_snapshotsDirty)
            ApplySnapshots();
    }

    public void StopAll()
    {
        for (int i = _instances.Count - 1; i >= 0; i--)
        {
            var instance = _instances[i];
            if (instance.SurvivesStopAll)
                continue;
            instance.StopImmediate();
            _instances.RemoveAt(i);
            Release(instance);
        }
        if (_snapshots.Count > 0)
        {
            _snapshots.Clear();
            _snapshotsDirty = true;
            ApplySnapshots();
        }
    }

    public bool TryGetGlobal(string parameterName, out float value)
    {
        if (_globals.TryGetValue(parameterName, out value))
            return true;
        var def = Bank != null ? Bank.Find(parameterName) : null;
        if (def != null && def.scope == ParameterScope.Global)
        {
            value = def.Default;
            return true;
        }
        return false;
    }

    public void SetGlobal(string parameterName, float value)
    {
        var def = Bank != null ? Bank.Find(parameterName) : null;
        _globals[parameterName] = def != null ? def.Clamp(value) : value;
    }

    public bool SetGlobal(string parameterName, string label)
    {
        var def = Bank != null ? Bank.Find(parameterName) : null;
        if (def == null || !def.Discrete)
            return false;
        _globals[parameterName] = def.ValueOf(label);
        return true;
    }

    public void SetSnapshot(object owner, int id, AudioMixerSnapshot snapshot, float weight)
    {
        var key = (owner, id);
        if (snapshot == null || weight <= 0.001f)
        {
            if (_snapshots.Remove(key))
                _snapshotsDirty = true;
            return;
        }
        if (_snapshots.TryGetValue(key, out var old) && old.snapshot == snapshot && Mathf.Abs(old.weight - weight) < 0.01f)
            return;
        _snapshots[key] = (snapshot, weight);
        _snapshotsDirty = true;
    }

    private void ApplySnapshots()
    {
        _snapshotsDirty = false;
        var byMixer = _byMixer;
        foreach (var map in byMixer.Values)
        {
            map.Clear();
            _mapPool.Push(map);
        }
        byMixer.Clear();
        foreach (var kv in _snapshots.Values)
        {
            var mixer = kv.snapshot.audioMixer;
            if (mixer == null)
                continue;
            if (!byMixer.TryGetValue(mixer, out var map))
                byMixer[mixer] = map = RentMap();
            map.TryGetValue(kv.snapshot, out var w);
            map[kv.snapshot] = Mathf.Max(w, kv.weight);
        }
        foreach (var mixer in _touchedMixers)
            if (mixer != null && !byMixer.ContainsKey(mixer))
                byMixer[mixer] = RentMap();
        _touchedMixers.Clear();
        foreach (var kv in byMixer)
        {
            var mixer = kv.Key;
            var baseSnapshot = mixer.FindSnapshot("Snapshot");
            var snaps = _snaps;
            var weights = _weights;
            snaps.Clear();
            weights.Clear();
            float sum = 0f;
            foreach (var s in kv.Value)
            {
                if (s.Key == baseSnapshot)
                    continue;
                snaps.Add(s.Key);
                weights.Add(s.Value);
                sum += s.Value;
            }
            if (baseSnapshot != null)
            {
                snaps.Add(baseSnapshot);
                weights.Add(Mathf.Max(0f, 1f - sum));
            }
            if (snaps.Count == 0)
                continue;
            if (!_snapArrays.TryGetValue(snaps.Count, out var snapArray))
                _snapArrays[snaps.Count] = snapArray = new AudioMixerSnapshot[snaps.Count];
            if (!_weightArrays.TryGetValue(weights.Count, out var weightArray))
                _weightArrays[weights.Count] = weightArray = new float[weights.Count];
            snaps.CopyTo(snapArray);
            weights.CopyTo(weightArray);
            mixer.TransitionToSnapshots(snapArray, weightArray, 0f);
            if (kv.Value.Count > 0)
                _touchedMixers.Add(mixer);
        }
    }

    private Dictionary<AudioMixerSnapshot, float> RentMap() => _mapPool.Count > 0 ? _mapPool.Pop() : new Dictionary<AudioMixerSnapshot, float>();
}
