using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public enum SheetAxis
{
    Timeline,
    Parameter
}

public enum SpatialMode
{
    TwoD,
    ThreeD
}

public enum ParameterKind
{
    Continuous,
    Labeled
}

public enum ParameterScope
{
    Local,
    Global
}

public enum BuiltinParameter
{
    None,
    Distance,
    Speed,
    Direction,
    Elevation
}

public enum StealMode
{
    Oldest,
    Quietest,
    Furthest,
    None
}

[Serializable]
public class EventParameter
{
    public const string FallbackLabel = "по умолчанию";

    public string name = "parameter";
    public string preset;
    public ParameterKind kind;
    public ParameterScope scope;
    public BuiltinParameter builtin;
    public float min;
    public float max = 1f;
    public float defaultValue;
    [Min(0f)] public float seekSpeed;
    public bool holdValue;
    public List<string> labels = new();
    public bool fallbackSlot;
    public bool fromMaterial;

    public bool Discrete => kind == ParameterKind.Labeled;
    public int LabelCount => Discrete ? labels.Count : 0;
    public float Min => Discrete ? fallbackSlot ? -1f : 0f : Mathf.Min(min, max);
    public float Max => Discrete ? Mathf.Max(Min + 1f, LabelCount) : Mathf.Max(min, max);
    public float Default => Discrete ? Mathf.Clamp(Mathf.Floor(defaultValue), Min, Max - 1f) + 0.5f : Mathf.Clamp(defaultValue, Min, Max);

    public float Normalize(float value) => Max > Min ? Mathf.Clamp01((value - Min) / (Max - Min)) : 0f;

    public float Clamp(float value)
    {
        if (!Discrete)
            return Mathf.Clamp(value, Min, Max);
        return Mathf.Clamp(Mathf.Floor(value), Min, Max - 1f) + 0.5f;
    }

    public string LabelAt(int index)
    {
        if (index < 0)
            return FallbackLabel;
        return index < labels.Count ? labels[index] : "?";
    }

    public int IndexOf(string label) => string.IsNullOrEmpty(label) ? -1 : labels.IndexOf(label);

    public float ValueOf(string label)
    {
        int i = IndexOf(label);
        if (i < 0)
            i = fallbackSlot ? -1 : 0;
        return i + 0.5f;
    }

    public float ValueOf(ObjectAudioMaterial material) => ValueOf(material != null ? material.name : null);

    public string Describe(float value) => Discrete ? LabelAt(Mathf.FloorToInt(value)) : value.ToString("0.##");

    public void CopyDefinition(EventParameter source)
    {
        kind = source.kind;
        scope = source.scope;
        builtin = source.builtin;
        min = source.min;
        max = source.max;
        defaultValue = source.defaultValue;
        seekSpeed = source.seekSpeed;
        holdValue = source.holdValue;
        labels = new List<string>(source.labels);
        fallbackSlot = source.fallbackSlot;
        fromMaterial = source.fromMaterial;
    }

    public EventParameter Clone()
    {
        var p = new EventParameter { name = name, preset = preset };
        p.CopyDefinition(this);
        return p;
    }
}

public enum MarkerKind
{
    Destination,
    Sustain,
    Transition,
    TransitionRegion
}

[Serializable]
public class LogicMarker
{
    public MarkerKind kind;
    public string name = "A";
    public float position;
    [Min(0f)] public float length = 1f;
    public string destination;
    [AudioParameter] public string conditionParameter;
    public float conditionMin;
    public float conditionMax = 1f;
    [Range(0f, 1f)] public float chance = 1f;

    public float End => kind == MarkerKind.TransitionRegion ? position + length : position;
}

[Serializable]
public class EventTrack
{
    public string name = "Audio 1";
    [Range(0f, 2f)] public float volume = 1f;
    public bool mute;
    public bool solo;
    public AudioMixerGroup output;
    [SerializeReference] public List<SoundMod> mods = new();
    [SerializeReference] public List<Instrument> instruments = new();
}

[Serializable]
public class EventSheet
{
    public string name = "Timeline";
    public SheetAxis axis;
    public string parameter;
    public bool loop;
    public float loopStart;
    public float loopEnd;
    public List<LogicMarker> markers = new();
    public List<EventTrack> tracks = new();

    public float ContentLength
    {
        get
        {
            float end = 0f;
            foreach (var track in tracks)
                foreach (var instrument in track.instruments)
                    if (instrument != null)
                        end = Mathf.Max(end, instrument.End);
            return end;
        }
    }

    public float Length
    {
        get
        {
            float end = ContentLength;
            if (markers != null)
                foreach (var m in markers)
                    if (m != null)
                        end = Mathf.Max(end, m.End);
            return end;
        }
    }

    public float LoopEnd => loopEnd > loopStart ? loopEnd : ContentLength;

    public bool AnySolo
    {
        get
        {
            foreach (var track in tracks)
                if (track.solo)
                    return true;
            return false;
        }
    }

    public LogicMarker FindDestination(string markerName)
    {
        if (markers == null || string.IsNullOrEmpty(markerName))
            return null;
        foreach (var m in markers)
            if (m != null && m.kind == MarkerKind.Destination && m.name == markerName)
                return m;
        return null;
    }

    public bool HasSustain
    {
        get
        {
            if (markers == null)
                return false;
            foreach (var m in markers)
                if (m != null && m.kind == MarkerKind.Sustain)
                    return true;
            return false;
        }
    }
}

[Serializable]
public class SpatialSettings
{
    public SpatialMode mode;
    [Range(0f, 1f)] public float blend = 1f;
    [Min(0f)] public float minDistance = 1f;
    [Min(0.01f)] public float maxDistance = 20f;
    public AudioRolloffMode rolloff = AudioRolloffMode.Linear;
    [Range(0f, 360f)] public float spread;

    public void Apply(AudioSource source)
    {
        source.spatialBlend = mode == SpatialMode.ThreeD ? blend : 0f;
        source.minDistance = minDistance;
        source.maxDistance = Mathf.Max(minDistance + 0.01f, maxDistance);
        source.rolloffMode = rolloff;
        source.spread = spread;
        source.dopplerLevel = 0f;
    }
}

[Serializable]
public class PlaylistEntry
{
    public AudioClip clip;
    [Min(0f)] public float weight = 1f;
    [Range(0f, 2f)] public float volume = 1f;
    public float pitch = 1f;

    public PlaylistEntry()
    {
    }

    public PlaylistEntry(AudioClip clip)
    {
        this.clip = clip;
    }
}

public struct ClipPick
{
    public AudioClip clip;
    public int index;
    public float volume;
    public float pitch;

    public bool Valid => clip != null;

    public static ClipPick Of(AudioClip clip, int index = 0, float volume = 1f, float pitch = 1f) => new() { clip = clip, index = index, volume = volume, pitch = pitch };
}

public interface IPlaylistSettings
{
    PlaylistMode Mode { get; }
    bool AvoidRepeat { get; }
    int StartIndex { get; }
}

public class PlaylistState
{
    private int _index = -1;
    private int _last = -1;
    private readonly List<int> _bag = new();
    private int _bagSize;

    public int Next(IPlaylistSettings m, IReadOnlyList<PlaylistEntry> list)
    {
        int n = list?.Count ?? 0;
        if (n == 0)
            return -1;
        int i;
        if (n == 1)
            i = 0;
        else
            switch (m.Mode)
            {
                case PlaylistMode.Sequential:
                    if (_index < 0)
                        _index = Mathf.Max(0, m.StartIndex);
                    i = _index % n;
                    _index = (i + 1) % n;
                    break;
                case PlaylistMode.Shuffle:
                    if (_bag.Count == 0 || _bagSize != n)
                    {
                        _bag.Clear();
                        _bagSize = n;
                        for (int k = 0; k < n; k++)
                            _bag.Add(k);
                        for (int k = n - 1; k > 0; k--)
                        {
                            int r = UnityEngine.Random.Range(0, k + 1);
                            (_bag[k], _bag[r]) = (_bag[r], _bag[k]);
                        }
                        if (_bag[^1] == _last)
                            (_bag[^1], _bag[0]) = (_bag[0], _bag[^1]);
                    }
                    i = _bag[^1];
                    _bag.RemoveAt(_bag.Count - 1);
                    break;
                default:
                    i = Weighted(list);
                    for (int tries = 0; m.AvoidRepeat && i == _last && tries < 6; tries++)
                        i = Weighted(list);
                    if (m.AvoidRepeat && i == _last)
                        for (int k = 1; k < n; k++)
                        {
                            int j = (i + k) % n;
                            if (list[j] != null && list[j].weight > 0f)
                            {
                                i = j;
                                break;
                            }
                        }
                    break;
            }
        _last = i;
        return i;
    }

    private static int Weighted(IReadOnlyList<PlaylistEntry> list)
    {
        float total = 0f;
        for (int k = 0; k < list.Count; k++)
            total += list[k] != null ? Mathf.Max(0f, list[k].weight) : 0f;
        if (total <= 0f)
            return UnityEngine.Random.Range(0, list.Count);
        float r = UnityEngine.Random.value * total;
        for (int k = 0; k < list.Count; k++)
        {
            float w = list[k] != null ? Mathf.Max(0f, list[k].weight) : 0f;
            if (r < w)
                return k;
            r -= w;
        }
        return list.Count - 1;
    }
}

public struct VoiceView
{
    public Instrument instrument;
    public int sheet;
    public int track;
    public AudioSource source;
    public int entry;
    public float progress;
}

public interface ISoundContext
{
    EventSound Sound { get; }
    bool TryGetData<T>(out T data) where T : ISoundData;
    PlaylistState Playlist(Instrument instrument);
    float GetParameter(string name);
}

public interface ISoundHost
{
    AudioSource Rent();
    void Return(AudioSource source);
    AudioMixerGroup DefaultOutput { get; }
    float ReverbMix(AudioMixerGroup output);
    PlaylistState Playlist(Instrument instrument);
    void Attach(EventInstanceData instance);
    bool Admit(EventInstanceData instance);
    EventInstanceData RentInstance(EventSound sound);
    void ReleaseInstance(EventInstanceData instance);
    bool TryGetGlobal(string name, out float value);
    void SetGlobal(string name, float value);
    bool TryGetListener(out Vector3 position);
    void SetSnapshot(object owner, int id, AudioMixerSnapshot snapshot, float weight);
}
