using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public sealed class EventInstance : ISoundContext
{
    private sealed class Grain
    {
        public AudioSource source;
        public Vector3 offset;
        public float volume;
        public float pitch;
        public float pan;
    }

    private sealed class Voice
    {
        public int sheet;
        public int track;
        public Instrument instrument;
        public AudioSource source;
        public EventInstance child;
        public int seed;
        public float age;
        public float delay;
        public float stopAge = -1f;
        public float tail;
        public bool started;
        public int entry = -1;
        public float entryVolume = 1f;
        public float entryPitch = 1f;
        public List<Grain> grains;
        public float nextGrain;
        public int grainCount;
    }

    public EventSound Sound { get; }
    public bool IsStarted { get; private set; }
    public bool IsDone { get; private set; }
    public bool IsRejected { get; private set; }
    public bool IsStopping => _stopAge >= 0f;
    public bool IsPaused => _pausedByTime || Paused;
    public bool Paused { get; set; }
    public float Age { get; private set; }
    public float VolumeScale { get; set; } = 1f;
    public float PitchScale { get; set; } = 1f;
    public int VoiceCount => _voices.Count;
    public Vector3 Position => _hasPosition ? _position : Vector3.zero;
    public event Action<EventInstance> Finished;

    public bool IsSustaining
    {
        get
        {
            foreach (var h in _held)
                if (h)
                    return true;
            return false;
        }
    }

    public AudioSource FirstSource
    {
        get
        {
            foreach (var v in _voices)
                if (v.source != null)
                    return v.source;
            return null;
        }
    }

    public float CurrentVolume
    {
        get
        {
            float max = 0f;
            foreach (var v in _voices)
            {
                if (v.source != null)
                    max = Mathf.Max(max, v.source.volume);
                if (v.child != null)
                    max = Mathf.Max(max, v.child.CurrentVolume);
            }
            return max;
        }
    }

    private readonly ISoundHost _host;
    private readonly float[] _values;
    private readonly float[] _targets;
    private readonly float[] _playheads;
    private readonly bool[] _held;
    private readonly float[] _released;
    private readonly List<Voice> _voices = new();
    private readonly HashSet<Instrument> _latched = new();
    private Dictionary<Type, ISoundData> _data;
    private AudioParams _params = AudioParams.Default;
    private bool _follows;
    private bool _pausedByTime;
    private bool _sourcesPaused;
    private Transform _follow;
    private Vector3 _position;
    private bool _hasPosition;
    private Vector3 _prevPosition;
    private bool _hasPrev;
    private float _speed;
    private float _stopAge = -1f;
    private float _stopFade;
    private bool _keyOff;
    private bool _pendingStop;
    private readonly int _seed;
    private readonly bool _persistent;

    public EventInstance(EventSound sound, ISoundHost host)
    {
        Sound = sound;
        _host = host;
        int pc = sound.parameters?.Count ?? 0;
        _values = new float[pc];
        _targets = new float[pc];
        for (int i = 0; i < pc; i++)
            _values[i] = _targets[i] = sound.parameters[i].Default;
        int sc = sound.sheets?.Count ?? 0;
        _playheads = new float[sc];
        _held = new bool[sc];
        _released = new float[sc];
        for (int i = 0; i < sc; i++)
            _released[i] = float.NaN;
        _seed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);
        _persistent = sound.stopManually || sound.HasLoopingParameterInstrument;
        ReadGlobals(true);
    }

    public float Playhead(int sheet) => sheet >= 0 && sheet < _playheads.Length ? _playheads[sheet] : 0f;
    public bool IsHeld(int sheet) => sheet >= 0 && sheet < _held.Length && _held[sheet];

    public void SetData<T>(T data) where T : ISoundData => SetData(typeof(T), data);

    public void SetData(Type type, ISoundData data)
    {
        _data ??= new Dictionary<Type, ISoundData>();
        _data[type] = data;
        if (data is MaterialData md)
            ApplyMaterial(md.material);
    }

    public void ApplyMaterial(ObjectAudioMaterial material)
    {
        var ps = Sound.parameters;
        for (int i = 0; i < ps.Count && i < _values.Length; i++)
            if (ps[i].fromMaterial && ps[i].Discrete)
                _values[i] = _targets[i] = ps[i].ValueOf(material);
    }

    public bool TryGetData<T>(out T data) where T : ISoundData
    {
        if (_data != null && _data.TryGetValue(typeof(T), out var d))
        {
            data = (T)d;
            return true;
        }
        data = default;
        return false;
    }

    public PlaylistState Playlist(Instrument instrument) => _host.Playlist(instrument);

    public float GetParameter(string name)
    {
        int i = Sound.ParameterIndex(name);
        return i >= 0 && i < _values.Length ? _values[i] : 0f;
    }

    public void SetParameter(string name, string label)
    {
        var p = Sound.FindParameter(name);
        if (p == null || !p.Discrete)
            return;
        SetParameter(name, p.ValueOf(label), true);
    }

    public void SetParameter(string name, float value, bool instant = false)
    {
        int i = Sound.ParameterIndex(name);
        if (i < 0 || i >= _values.Length)
            return;
        var p = Sound.parameters[i];
        if (p.scope == ParameterScope.Global || p.builtin != BuiltinParameter.None)
            return;
        if (p.holdValue && IsStarted)
            return;
        _targets[i] = p.Clamp(value);
        if (instant || p.seekSpeed <= 0f || p.Discrete)
            _values[i] = _targets[i];
    }

    public void ForceParameter(string name, float value)
    {
        int i = Sound.ParameterIndex(name);
        if (i < 0 || i >= _values.Length)
            return;
        _values[i] = _targets[i] = Sound.parameters[i].Clamp(value);
    }

    public void Seek(int sheet, float time)
    {
        if (sheet < 0 || sheet >= _playheads.Length || sheet >= Sound.sheets.Count)
            return;
        JumpTo(sheet, Mathf.Max(0f, time), true);
    }

    public void KeyOff()
    {
        bool released = false;
        for (int s = 0; s < _held.Length; s++)
            if (_held[s])
            {
                _held[s] = false;
                _released[s] = _playheads[s];
                released = true;
            }
        if (!released)
            _keyOff = true;
    }

    public EventInstance Follow(Transform target)
    {
        _follow = target;
        _hasPosition = target != null;
        if (target != null)
            _position = target.position;
        return this;
    }

    public EventInstance SetPosition(Vector3 position)
    {
        _follow = null;
        _position = position;
        _hasPosition = true;
        return this;
    }

    public EventInstance Start() => Start(AudioParams.Default);

    public EventInstance Start(AudioParams p)
    {
        if (IsStarted)
            return this;
        Begin(p);
        if (!_host.Admit(this))
        {
            IsRejected = true;
            IsDone = true;
            Finished?.Invoke(this);
            return this;
        }
        _host.Attach(this);
        Step(0f, _follows ? Time.timeScale : 1f);
        return this;
    }

    private void Begin(AudioParams p)
    {
        if (p.pitch == 0f)
            p.pitch = 1f;
        _params = p;
        var reaction = p.timeScale != TimeScaleReaction.Default ? p.timeScale : Sound.timeScale;
        _follows = AudioManager.Follows(reaction, true);
        IsStarted = true;
    }

    public void Stop(float fade = 0f)
    {
        if (IsDone || IsStopping)
            return;
        _stopAge = 0f;
        _stopFade = Mathf.Max(0f, fade);
        for (int i = _voices.Count - 1; i >= 0; i--)
            if (i < _voices.Count)
                BeginVoiceStop(_voices[i], _stopFade);
        if (!IsStarted || _voices.Count == 0)
            Finish();
    }

    public void StopImmediate()
    {
        if (IsDone)
            return;
        for (int i = _voices.Count - 1; i >= 0; i--)
            Kill(i);
        Finish();
    }

    public bool Tick(float unscaledDt, float timeScale)
    {
        if (IsDone)
            return false;
        bool timePause = _follows && timeScale <= 0f;
        _pausedByTime = timePause;
        if (timePause || Paused)
        {
            SetSourcesPaused(true);
            return true;
        }
        SetSourcesPaused(false);
        float factor = _follows ? timeScale : 1f;
        Step(unscaledDt * factor, factor);
        return !IsDone;
    }

    private void SetSourcesPaused(bool paused)
    {
        if (_sourcesPaused == paused)
            return;
        _sourcesPaused = paused;
        foreach (var v in _voices)
        {
            if (v.started && v.source != null)
            {
                if (paused)
                    v.source.Pause();
                else
                    v.source.UnPause();
            }
            if (v.grains != null)
                foreach (var g in v.grains)
                    if (g.source != null)
                    {
                        if (paused)
                            g.source.Pause();
                        else
                            g.source.UnPause();
                    }
            if (v.child != null)
            {
                v.child.Paused = paused;
                v.child.SetSourcesPaused(paused);
            }
        }
    }

    public void GetVoices(List<VoiceView> into)
    {
        foreach (var v in _voices)
        {
            if (v.source != null && v.source.clip != null)
                into.Add(new VoiceView
                {
                    instrument = v.instrument,
                    sheet = v.sheet,
                    track = v.track,
                    source = v.source,
                    entry = v.entry,
                    progress = v.started ? Mathf.Clamp01(v.source.time / v.source.clip.length) : 0f
                });
            if (v.grains != null)
                foreach (var g in v.grains)
                    if (g.source != null && g.source.clip != null)
                        into.Add(new VoiceView
                        {
                            instrument = v.instrument,
                            sheet = v.sheet,
                            track = v.track,
                            source = g.source,
                            entry = -1,
                            progress = Mathf.Clamp01(g.source.time / g.source.clip.length)
                        });
            if (v.child != null && !v.child.IsDone)
                into.Add(new VoiceView { instrument = v.instrument, sheet = v.sheet, track = v.track, entry = -1, progress = v.child.Age / Mathf.Max(0.01f, v.instrument.length) });
        }
    }

    private void ReadGlobals(bool instant)
    {
        var ps = Sound.parameters;
        if (ps == null)
            return;
        for (int i = 0; i < ps.Count && i < _values.Length; i++)
            if (ps[i].scope == ParameterScope.Global && _host.TryGetGlobal(ps[i].name, out var g))
            {
                _targets[i] = ps[i].Clamp(g);
                if (instant || ps[i].Discrete || ps[i].seekSpeed <= 0f)
                    _values[i] = _targets[i];
            }
    }

    private void ReadBuiltins(float dt)
    {
        var ps = Sound.parameters;
        var pos = Position;
        if (dt > 0f && _hasPrev)
        {
            float speed = (pos - _prevPosition).magnitude / dt;
            _speed = Mathf.Lerp(_speed, speed, 1f - Mathf.Exp(-dt * 12f));
        }
        _prevPosition = pos;
        _hasPrev = true;
        bool listener = _host.TryGetListener(out var lp);
        var d = pos - lp;
        for (int i = 0; i < ps.Count && i < _values.Length; i++)
        {
            var p = ps[i];
            if (p.builtin == BuiltinParameter.None)
                continue;
            float value = p.builtin switch
            {
                BuiltinParameter.Distance => listener && _hasPosition ? d.magnitude : 0f,
                BuiltinParameter.Speed => _speed,
                BuiltinParameter.Direction => listener && _hasPosition && d.sqrMagnitude > 0.0001f ? Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg : 0f,
                _ => listener && _hasPosition ? d.y : 0f
            };
            _targets[i] = p.Clamp(value);
            if (p.seekSpeed <= 0f || !IsStarted)
                _values[i] = _targets[i];
        }
    }

    private void Step(float dt, float timeFactor)
    {
        if (IsDone)
            return;
        Age += dt;
        if (IsStopping)
            _stopAge += dt;

        if (_follow != null)
            _position = _follow.position;

        ReadGlobals(false);
        ReadBuiltins(dt);
        for (int i = 0; i < _values.Length && i < Sound.parameters.Count; i++)
        {
            var p = Sound.parameters[i];
            _values[i] = p.seekSpeed > 0f && !p.Discrete ? Mathf.MoveTowards(_values[i], _targets[i], p.seekSpeed * dt) : _targets[i];
        }

        var sheets = Sound.sheets;
        for (int s = 0; s < sheets.Count && s < _playheads.Length; s++)
        {
            var sheet = sheets[s];
            float axis;
            if (sheet.axis == SheetAxis.Timeline)
            {
                if (!IsStopping)
                    Advance(s, sheet, dt);
                axis = _playheads[s];
            }
            else
                axis = GetParameter(sheet.parameter);

            var param = sheet.axis == SheetAxis.Parameter ? Sound.FindParameter(sheet.parameter) : null;
            bool fallback = param != null && param.Discrete && param.fallbackSlot;
            for (int k = 0; k < sheet.tracks.Count; k++)
            {
                var track = sheet.tracks[k];
                bool covered = fallback && Covered(track, axis);
                foreach (var inst in track.instruments)
                {
                    if (inst == null)
                        continue;
                    bool inside = Inside(inst, axis, fallback, covered);
                    int vi = FindVoice(inst);
                    if (inside)
                    {
                        if (vi < 0 && !IsStopping && _latched.Add(inst))
                            Trigger(s, k, inst, axis, sheet.axis == SheetAxis.Timeline);
                    }
                    else
                    {
                        _latched.Remove(inst);
                        if (vi >= 0 && !inst.playToEnd && _voices[vi].stopAge < 0f)
                            BeginVoiceStop(_voices[vi], 0f);
                    }
                }
            }
        }

        for (int i = _voices.Count - 1; i >= 0; i--)
            if (i < _voices.Count)
                UpdateVoice(i, dt, timeFactor);

        if (_pendingStop)
        {
            _pendingStop = false;
            Stop();
        }

        if (!IsDone && _voices.Count == 0 && (IsStopping || !Alive()))
            Finish();
    }

    private static bool Covered(EventTrack track, float axis)
    {
        foreach (var i in track.instruments)
            if (i != null && i.start >= 0f && axis >= i.start && axis < i.End)
                return true;
        return false;
    }

    private static bool Inside(Instrument inst, float axis, bool fallback, bool covered)
    {
        if (axis >= inst.start && axis < inst.End)
            return true;
        return fallback && !covered && axis >= 0f && inst.End <= 0.001f;
    }

    private bool Inside(Voice v, float axis)
    {
        var sheet = Sound.sheets[v.sheet];
        if (sheet.axis == SheetAxis.Timeline)
            return Inside(v.instrument, axis, false, false);
        var param = Sound.FindParameter(sheet.parameter);
        bool fallback = param != null && param.Discrete && param.fallbackSlot;
        return Inside(v.instrument, axis, fallback, fallback && Covered(sheet.tracks[v.track], axis));
    }

    private void Advance(int s, EventSheet sheet, float dt)
    {
        float from = _playheads[s];
        if (TryRegionJump(s, sheet, from))
            return;
        if (_held[s] || dt <= 0f)
            return;
        float to = from + dt;

        LogicMarker first = null;
        if (sheet.markers != null)
            foreach (var m in sheet.markers)
            {
                if (m == null || m.position < from || m.position >= to)
                    continue;
                if (m.kind != MarkerKind.Sustain && m.kind != MarkerKind.Transition)
                    continue;
                if (m.kind == MarkerKind.Sustain && Mathf.Abs(m.position - _released[s]) < 0.0001f)
                    continue;
                if (first != null && m.position >= first.position)
                    continue;
                if (m.kind == MarkerKind.Transition && (!Pass(m) || sheet.FindDestination(m.destination) == null))
                    continue;
                first = m;
            }

        if (first != null && first.kind == MarkerKind.Sustain)
        {
            if (_keyOff)
                _keyOff = false;
            else
            {
                _playheads[s] = first.position;
                _held[s] = true;
                return;
            }
        }
        else if (first != null)
        {
            var dest = sheet.FindDestination(first.destination);
            JumpTo(s, dest.position + (to - first.position), false);
            return;
        }

        _released[s] = float.NaN;
        float loopEnd = sheet.LoopEnd;
        if (sheet.loop && loopEnd > sheet.loopStart && from < loopEnd && to >= loopEnd)
        {
            JumpTo(s, sheet.loopStart + Mathf.Repeat(to - loopEnd, loopEnd - sheet.loopStart), false);
            return;
        }
        _playheads[s] = to;
        TryRegionJump(s, sheet, to);
    }

    private bool TryRegionJump(int s, EventSheet sheet, float at)
    {
        if (sheet.markers == null)
            return false;
        foreach (var m in sheet.markers)
        {
            if (m == null || m.kind != MarkerKind.TransitionRegion || at < m.position || at >= m.End)
                continue;
            var dest = sheet.FindDestination(m.destination);
            if (dest == null || dest.position >= m.position && dest.position < m.End)
                continue;
            if (!Pass(m))
                continue;
            JumpTo(s, dest.position, false);
            return true;
        }
        return false;
    }

    private bool Pass(LogicMarker m)
    {
        if (m.chance < 1f && UnityEngine.Random.value > m.chance)
            return false;
        if (string.IsNullOrEmpty(m.conditionParameter))
            return true;
        float v = GetParameter(m.conditionParameter);
        return v >= Mathf.Min(m.conditionMin, m.conditionMax) && v <= Mathf.Max(m.conditionMin, m.conditionMax);
    }

    private void JumpTo(int s, float time, bool hard)
    {
        for (int i = _voices.Count - 1; i >= 0; i--)
            if (_voices[i].sheet == s && (hard || !_voices[i].instrument.playToEnd))
                Kill(i);
        foreach (var track in Sound.sheets[s].tracks)
            foreach (var inst in track.instruments)
                _latched.Remove(inst);
        _playheads[s] = time;
        _held[s] = false;
        _released[s] = float.NaN;
    }

    private bool Alive()
    {
        if (_persistent)
            return true;
        var sheets = Sound.sheets;
        for (int s = 0; s < sheets.Count && s < _playheads.Length; s++)
        {
            var sheet = sheets[s];
            if (sheet.axis != SheetAxis.Timeline)
                continue;
            if (_held[s])
                return true;
            if (sheet.loop && sheet.LoopEnd > sheet.loopStart)
                return true;
            if (_playheads[s] < sheet.Length)
                return true;
        }
        return false;
    }

    private int FindVoice(Instrument inst)
    {
        for (int i = 0; i < _voices.Count; i++)
            if (_voices[i].instrument == inst)
                return i;
        return -1;
    }

    private SoundValues Evaluate(Voice v)
    {
        var values = SoundValues.Identity;
        var sheet = Sound.sheets[v.sheet];
        var c = new ModContext { context = this, age = Age, stopAge = _stopAge, seed = _seed, timeline = sheet.axis == SheetAxis.Timeline ? _playheads[v.sheet] : 0f };
        ModContext.Apply(Sound.eventMods, c, ref values, 0);
        c.seed = unchecked(_seed + (v.sheet * 64 + v.track + 1) * 7919);
        ModContext.Apply(sheet.tracks[v.track].mods, c, ref values, 1);
        c.age = v.age;
        c.stopAge = v.stopAge;
        c.seed = v.seed;
        ModContext.Apply(v.instrument.mods, c, ref values, 2);
        return values;
    }

    private float ChainTail(Voice v) =>
        Mathf.Max(ModContext.Tail(Sound.eventMods), ModContext.Tail(Sound.sheets[v.sheet].tracks[v.track].mods), ModContext.Tail(v.instrument.mods));

    private void Trigger(int sheet, int track, Instrument inst, float axis, bool timeline)
    {
        if (inst.chance < 1f && UnityEngine.Random.value > inst.chance)
            return;

        if (inst is CommandInstrument command)
        {
            Execute(command);
            return;
        }

        var v = new Voice
        {
            sheet = sheet,
            track = track,
            instrument = inst,
            seed = UnityEngine.Random.Range(int.MinValue, int.MaxValue)
        };
        v.delay = Evaluate(v).delay;

        switch (inst)
        {
            case NestedEventInstrument nested:
                if (nested.sound == null || nested.sound == Sound || !nested.sound.IsModern)
                    return;
                v.child = new EventInstance(nested.sound, _host);
                if (_data != null)
                    foreach (var kv in _data)
                        v.child.SetData(kv.Key, kv.Value);
                if (_hasPosition)
                    v.child.SetPosition(_position);
                _voices.Add(v);
                return;
            case SnapshotInstrument:
                _voices.Add(v);
                return;
            case ScattererInstrument:
                v.grains = new List<Grain>();
                _voices.Add(v);
                return;
        }

        var pick = inst.Pick(this);
        if (!pick.Valid)
            return;
        var clip = pick.clip;
        float offset = inst.ClipOffset + (timeline ? Mathf.Max(0f, axis - inst.start) : 0f);
        if (offset >= clip.length)
        {
            if (!inst.loop)
                return;
            offset = Mathf.Repeat(offset, clip.length);
        }

        var src = _host.Rent();
        src.clip = clip;
        src.loop = inst.loop;
        src.volume = 0f;
        src.pitch = 1f;
        src.panStereo = 0f;
        src.outputAudioMixerGroup = Output(Sound.sheets[sheet].tracks[track]);
        Sound.spatial.Apply(src);
        src.transform.position = _hasPosition ? _position : src.transform.parent != null ? src.transform.parent.position : Vector3.zero;
        src.time = Mathf.Min(offset, Mathf.Max(0f, clip.length - 0.001f));
        v.source = src;
        v.entry = pick.index;
        v.entryVolume = pick.volume;
        v.entryPitch = pick.pitch;
        _voices.Add(v);
    }

    private void Execute(CommandInstrument command)
    {
        switch (command.command)
        {
            case CommandKind.StopEvent:
                _pendingStop = true;
                break;
            case CommandKind.KeyOff:
                KeyOff();
                break;
            case CommandKind.SetParameter:
                int i = Sound.ParameterIndex(command.parameter);
                if (i >= 0 && i < _values.Length)
                    _values[i] = _targets[i] = Sound.parameters[i].Clamp(command.value);
                break;
            case CommandKind.SetGlobalParameter:
                if (!string.IsNullOrEmpty(command.parameter))
                    _host.SetGlobal(command.parameter, command.value);
                break;
        }
    }

    private AudioMixerGroup Output(EventTrack track)
    {
        if (track.output != null)
            return track.output;
        if (_params.mixer != null)
            return _params.mixer;
        if (Sound.output != null)
            return Sound.output;
        return _host.DefaultOutput;
    }

    private void UpdateVoice(int index, float dt, float timeFactor)
    {
        var v = _voices[index];
        if (v.sheet >= Sound.sheets.Count || v.track >= Sound.sheets[v.sheet].tracks.Count || !Sound.sheets[v.sheet].tracks[v.track].instruments.Contains(v.instrument))
        {
            Kill(index);
            return;
        }
        v.age += dt;
        if (v.stopAge >= 0f)
        {
            v.stopAge += dt;
            if (v.stopAge >= v.tail)
            {
                Kill(index);
                return;
            }
        }

        var sheet = Sound.sheets[v.sheet];
        var track = sheet.tracks[v.track];
        var values = Evaluate(v);

        float axis = sheet.axis == SheetAxis.Timeline ? _playheads[v.sheet] : GetParameter(sheet.parameter);
        bool inside = Inside(v, axis);
        float edge = inside ? v.instrument.EdgeFade(axis) : v.instrument.playToEnd ? 1f : 0f;
        float stopFade = v.stopAge >= 0f && v.tail > 0f ? 1f - Mathf.Clamp01(v.stopAge / v.tail) : 1f;
        bool audible = !track.mute && (!sheet.AnySolo || track.solo);

        float volume = values.volume * v.instrument.volume * v.entryVolume * track.volume * Sound.volume * _params.volume * VolumeScale * edge * stopFade * (audible ? 1f : 0f);
        float pitch = values.pitch * v.instrument.pitch * v.entryPitch * Sound.pitch * _params.pitch * PitchScale;

        if (v.instrument is SnapshotInstrument snap)
        {
            float weight = inside || v.stopAge >= 0f ? snap.intensity * values.volume * v.instrument.volume * edge * stopFade * VolumeScale : 0f;
            _host.SetSnapshot(v, snap.snapshot, weight);
            if (!inside && v.stopAge < 0f)
                Kill(index);
            return;
        }

        if (v.child != null)
        {
            v.child.VolumeScale = volume;
            v.child.PitchScale = pitch;
            if (_hasPosition)
                v.child.SetPosition(_position);
            if (!v.started)
            {
                if (v.age < v.delay)
                    return;
                v.started = true;
                v.child.Begin(_params);
                v.child._follows = _follows;
            }
            v.child.Step(dt, timeFactor);
            if (v.child.IsDone)
                Kill(index);
            return;
        }

        if (v.grains != null)
        {
            UpdateScatter(v, inside, volume, pitch, timeFactor, values);
            if (v.grains.Count == 0 && (!inside || v.stopAge >= 0f || IsStopping || ((ScattererInstrument)v.instrument).total > 0 && v.grainCount >= ((ScattererInstrument)v.instrument).total))
                Kill(index);
            return;
        }

        var src = v.source;
        if (src == null)
        {
            Kill(index);
            return;
        }
        src.volume = Mathf.Clamp01(volume);
        src.pitch = pitch * timeFactor;
        src.panStereo = Mathf.Clamp(values.pan, -1f, 1f);
        if (_hasPosition)
            src.transform.position = _position;
        SetFilters(src, values.lowPass, values.highPass);

        if (!v.started)
        {
            if (v.age < v.delay)
                return;
            v.started = true;
            src.Play();
            return;
        }
        if (!src.isPlaying && !_sourcesPaused)
            Kill(index);
    }

    private void UpdateScatter(Voice v, bool inside, float volume, float pitch, float timeFactor, SoundValues values)
    {
        var sc = (ScattererInstrument)v.instrument;
        for (int g = v.grains.Count - 1; g >= 0; g--)
        {
            var grain = v.grains[g];
            if (grain.source == null || !grain.source.isPlaying && !_sourcesPaused)
            {
                if (grain.source != null)
                    ReturnSource(grain.source);
                v.grains.RemoveAt(g);
                continue;
            }
            grain.source.volume = Mathf.Clamp01(volume * grain.volume);
            grain.source.pitch = pitch * grain.pitch * timeFactor;
            grain.source.panStereo = Mathf.Clamp(values.pan + grain.pan, -1f, 1f);
            grain.source.transform.position = Position + grain.offset;
            SetFilters(grain.source, values.lowPass, values.highPass);
        }

        bool canSpawn = inside && v.stopAge < 0f && !IsStopping && v.age >= v.delay && (sc.total <= 0 || v.grainCount < sc.total) && v.grains.Count < sc.polyphony;
        if (!canSpawn || v.age < v.nextGrain)
            return;
        v.nextGrain = v.age + Mathf.Max(0.01f, UnityEngine.Random.Range(Mathf.Min(sc.interval.x, sc.interval.y), Mathf.Max(sc.interval.x, sc.interval.y)));
        var pick = sc.Pick(this);
        if (!pick.Valid)
            return;
        float dist = UnityEngine.Random.Range(Mathf.Min(sc.distance.x, sc.distance.y), Mathf.Max(sc.distance.x, sc.distance.y));
        var dir = UnityEngine.Random.insideUnitCircle.normalized;
        var grainNew = new Grain
        {
            offset = new Vector3(dir.x, dir.y, 0f) * dist,
            volume = pick.volume * UnityEngine.Random.Range(sc.volumeRange.x, sc.volumeRange.y),
            pitch = pick.pitch * UnityEngine.Random.Range(sc.pitchRange.x, sc.pitchRange.y),
            pan = Sound.spatial.mode == SpatialMode.TwoD && Sound.spatial.maxDistance > 0f ? Mathf.Clamp(dir.x * dist / Sound.spatial.maxDistance, -1f, 1f) : 0f
        };
        var src = _host.Rent();
        src.clip = pick.clip;
        src.loop = false;
        src.outputAudioMixerGroup = Output(Sound.sheets[v.sheet].tracks[v.track]);
        Sound.spatial.Apply(src);
        src.transform.position = Position + grainNew.offset;
        src.volume = Mathf.Clamp01(volume * grainNew.volume);
        src.pitch = pitch * grainNew.pitch * timeFactor;
        src.panStereo = Mathf.Clamp(values.pan + grainNew.pan, -1f, 1f);
        src.time = 0f;
        src.Play();
        grainNew.source = src;
        v.grains.Add(grainNew);
        v.grainCount++;
        v.started = true;
    }

    private static void SetFilters(AudioSource src, float lowPass, float highPass)
    {
        bool lp = lowPass < SoundValues.NoLowPass - 1f;
        var low = src.GetComponent<AudioLowPassFilter>();
        if (lp && low == null)
            low = src.gameObject.AddComponent<AudioLowPassFilter>();
        if (low != null)
        {
            low.enabled = lp;
            if (lp)
                low.cutoffFrequency = lowPass;
        }

        bool hp = highPass > SoundValues.NoHighPass + 1f;
        var high = src.GetComponent<AudioHighPassFilter>();
        if (hp && high == null)
            high = src.gameObject.AddComponent<AudioHighPassFilter>();
        if (high != null)
        {
            high.enabled = hp;
            if (hp)
                high.cutoffFrequency = highPass;
        }
    }

    private void BeginVoiceStop(Voice v, float fade)
    {
        if (v.stopAge >= 0f)
            return;
        v.tail = Mathf.Max(fade, ChainTail(v));
        if (v.tail <= 0f || !v.started && !(v.instrument is SnapshotInstrument))
        {
            int i = _voices.IndexOf(v);
            if (i >= 0)
                Kill(i);
            return;
        }
        v.stopAge = 0f;
        v.child?.Stop(v.tail);
    }

    private void ReturnSource(AudioSource src)
    {
        src.Stop();
        SetFilters(src, SoundValues.NoLowPass, SoundValues.NoHighPass);
        _host.Return(src);
    }

    private void Kill(int index)
    {
        var v = _voices[index];
        if (v.source != null)
        {
            ReturnSource(v.source);
            v.source = null;
        }
        if (v.grains != null)
        {
            foreach (var g in v.grains)
                if (g.source != null)
                    ReturnSource(g.source);
            v.grains.Clear();
        }
        if (v.instrument is SnapshotInstrument)
            _host.SetSnapshot(v, null, 0f);
        v.child?.StopImmediate();
        _voices.RemoveAt(index);
    }

    private void Finish()
    {
        if (IsDone)
            return;
        IsDone = true;
        for (int i = _voices.Count - 1; i >= 0; i--)
            Kill(i);
        Finished?.Invoke(this);
    }
}
