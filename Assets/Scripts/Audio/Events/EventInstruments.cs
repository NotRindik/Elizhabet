using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public enum PlaylistMode
{
    Random,
    Shuffle,
    Sequential
}

public enum ClipSource
{
    List,
    Material
}

public enum CommandKind
{
    StopEvent,
    KeyOff,
    SetParameter,
    SetGlobalParameter
}

[Serializable]
public abstract class Instrument
{
    public string name;
    public float start;
    [Min(0.01f)] public float length = 1f;
    [Min(0f)] public float fadeIn;
    [Min(0f)] public float fadeOut;
    [Range(0f, 2f)] public float volume = 1f;
    public float pitch = 1f;
    [Range(0f, 1f)] public float chance = 1f;
    public bool loop;
    public bool playToEnd;
    [SerializeReference] public List<SoundMod> mods = new();

    public float End => start + length;
    public virtual float ClipOffset => 0f;
    public virtual string Kind => GetType().Name.Replace("Instrument", "");
    public virtual string Label => string.IsNullOrEmpty(name) ? Kind + " Instrument" : name;
    public virtual bool Audible => true;

    public abstract ClipPick Pick(ISoundContext context);
    public virtual float NaturalLength => 1f;

    public float EdgeFade(float axis)
    {
        float f = 1f;
        if (fadeIn > 0f)
            f = Mathf.Min(f, (axis - start) / fadeIn);
        if (fadeOut > 0f)
            f = Mathf.Min(f, (End - axis) / fadeOut);
        return Mathf.Clamp01(f);
    }

    protected static float LongestClip(IReadOnlyList<PlaylistEntry> entries)
    {
        float max = 0.01f;
        if (entries != null)
            foreach (var e in entries)
                if (e?.clip != null)
                    max = Mathf.Max(max, e.clip.length / Mathf.Max(0.01f, e.pitch));
        return max;
    }
}

[Serializable]
public class SingleInstrument : Instrument
{
    public AudioClip clip;
    [Min(0f)] public float offset;

    public override float ClipOffset => offset;
    public override string Label => !string.IsNullOrEmpty(name) ? name : clip != null ? clip.name : "Single Instrument";
    public override ClipPick Pick(ISoundContext context) => ClipPick.Of(clip);
    public override float NaturalLength => clip != null ? Mathf.Max(0.01f, clip.length - offset) : 1f;
}

[Serializable]
public class MultiInstrument : Instrument, IPlaylistSettings
{
    public ClipSource source;
    public List<PlaylistEntry> playlist = new();
    public string interaction;
    public PlaylistMode mode;
    public bool avoidRepeat = true;
    [Min(0)] public int startIndex;

    [NonSerialized] private Dictionary<AudioClip[], List<PlaylistEntry>> _materialCache;

    public PlaylistMode Mode => mode;
    public bool AvoidRepeat => avoidRepeat;
    public int StartIndex => startIndex;

    public override string Label => !string.IsNullOrEmpty(name) ? name : source == ClipSource.Material ? "Multi (material)" : "Multi Instrument";

    public List<PlaylistEntry> Entries => playlist ??= new List<PlaylistEntry>();

    public IReadOnlyList<PlaylistEntry> Resolve(ISoundContext context)
    {
        if (source == ClipSource.Material && context != null && context.TryGetData(out MaterialData md) && md.material != null)
        {
            var key = string.IsNullOrEmpty(md.interaction) ? interaction : md.interaction;
            if (md.material.TryGetSequence(key, out var seq))
            {
                _materialCache ??= new Dictionary<AudioClip[], List<PlaylistEntry>>();
                if (!_materialCache.TryGetValue(seq, out var list))
                {
                    list = new List<PlaylistEntry>();
                    foreach (var c in seq)
                        list.Add(new PlaylistEntry(c));
                    _materialCache[seq] = list;
                }
                return list;
            }
        }
        return Entries;
    }

    public override ClipPick Pick(ISoundContext context)
    {
        var list = Resolve(context);
        if (list.Count == 0)
            return default;
        var state = context?.Playlist(this);
        int i = state != null ? state.Next(this, list) : UnityEngine.Random.Range(0, list.Count);
        if (i < 0 || list[i] == null)
            return default;
        return ClipPick.Of(list[i].clip, i, list[i].volume, list[i].pitch);
    }

    public override float NaturalLength => LongestClip(Entries);
}

[Serializable]
public class NestedEventInstrument : Instrument
{
    public EventSound sound;

    public override string Kind => "Event";
    public override string Label => !string.IsNullOrEmpty(name) ? name : sound != null ? sound.name : "Event Instrument";
    public override ClipPick Pick(ISoundContext context) => default;

    public override float NaturalLength
    {
        get
        {
            if (sound == null || sound.sheets == null)
                return 1f;
            float max = 0.01f;
            foreach (var s in sound.sheets)
                if (s.axis == SheetAxis.Timeline)
                    max = Mathf.Max(max, s.Length);
            return max;
        }
    }
}

[Serializable]
public class ScattererInstrument : Instrument, IPlaylistSettings
{
    public List<PlaylistEntry> playlist = new();
    public PlaylistMode mode;
    public bool avoidRepeat = true;
    public Vector2 interval = new(0.5f, 2f);
    public Vector2 distance = new(0f, 5f);
    [Min(1)] public int polyphony = 4;
    [Min(0)] public int total;
    public Vector2 volumeRange = new(0.8f, 1f);
    public Vector2 pitchRange = new(0.95f, 1.05f);

    public PlaylistMode Mode => mode;
    public bool AvoidRepeat => avoidRepeat;
    public int StartIndex => 0;

    public override string Label => !string.IsNullOrEmpty(name) ? name : "Scatterer Instrument";

    public override ClipPick Pick(ISoundContext context)
    {
        if (playlist == null || playlist.Count == 0)
            return default;
        var state = context?.Playlist(this);
        int i = state != null ? state.Next(this, playlist) : UnityEngine.Random.Range(0, playlist.Count);
        if (i < 0 || playlist[i] == null)
            return default;
        return ClipPick.Of(playlist[i].clip, i, playlist[i].volume, playlist[i].pitch);
    }

    public override float NaturalLength => 4f;
}

[Serializable]
public class CommandInstrument : Instrument
{
    public CommandKind command;
    [AudioParameter] public string parameter;
    public float value;

    public override string Kind => "Command";
    public override bool Audible => false;
    public override string Label => !string.IsNullOrEmpty(name) ? name : command switch
    {
        CommandKind.StopEvent => "Stop Event",
        CommandKind.KeyOff => "Key Off",
        CommandKind.SetParameter => $"Set {parameter} = {value:0.##}",
        _ => $"Set global {parameter} = {value:0.##}"
    };

    public override ClipPick Pick(ISoundContext context) => default;
    public override float NaturalLength => 0.1f;
}

[Serializable]
public class SnapshotInstrument : Instrument
{
    public AudioMixerSnapshot snapshot;
    [Range(0f, 1f)] public float intensity = 1f;

    public override string Kind => "Snapshot";
    public override bool Audible => false;
    public override string Label => !string.IsNullOrEmpty(name) ? name : snapshot != null ? "Snapshot " + snapshot.name : "Snapshot";
    public override ClipPick Pick(ISoundContext context) => default;
}
