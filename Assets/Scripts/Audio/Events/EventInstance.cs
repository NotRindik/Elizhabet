using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public class EventInstanceData : ISoundContext
{
    private struct Grain
    {
        public AudioSource source;
        public Vector3 offset;
        public float volume;
        public float pitch;
        public float pan;
    }

    private struct Voice
    {
        public int id;
        public int sheet;
        public int track;
        public Instrument instrument;
        public AudioSource source;
        public EventInstanceData child;
        public int seed;
        public float age;
        public float delay;
        public float stopAge;
        public float tail;
        public bool started;
        public int entry;
        public float entryVolume;
        public float entryPitch;
        public List<Grain> grains;
        public float nextGrain;
        public int grainCount;
    }

    public int Generation { get; private set; }
    public EventSound Sound { get; private set; }
    public bool IsStarted { get; private set; }
    public bool IsDone { get; private set; }
    public bool IsRejected { get; private set; }
    public bool IsStopping => _stopAge >= 0f;
    public bool IsPaused => _pausedByTime || Paused;
    public bool Paused { get; set; }
    public float Age { get; private set; }
    public float VolumeScale { get; set; } = 1f;
    public float FadeScale { get; set; } = 1f;
    public bool SurvivesStopAll { get; set; }
    public float PitchScale { get; set; } = 1f;
    public int VoiceCount => _voiceCount;
    public Vector3 Position => _hasPosition ? _position : Vector3.zero;
    public event Action<EventInstanceData> Finished;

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
            for (int i = 0; i < _voiceCount; i++)
                if (_voices[i].source != null)
                    return _voices[i].source;
            return null;
        }
    }

    public float CurrentVolume
    {
        get
        {
            float max = 0f;
            for (int i = 0; i < _voiceCount; i++)
            {
                ref var v = ref _voices[i];
                if (v.source != null)
                    max = Mathf.Max(max, v.source.volume);
                if (v.child != null)
                    max = Mathf.Max(max, v.child.CurrentVolume);
            }
            return max;
        }
    }

    private ISoundHost _host;
    private float[] _values;
    private float[] _targets;
    private float[] _playheads;
    private bool[] _held;
    private float[] _released;
    private Voice[] _voices = new Voice[4];
    private int _voiceCount;
    private int _nextVoiceId;
    private readonly Stack<List<Grain>> _grainLists = new();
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
    private int _seed;
    private bool _persistent;

    public void Setup(EventSound sound, ISoundHost host)
    {
        Sound = sound;
        _host = host;
        int pc = sound.parameters?.Count ?? 0;
        _values = Fit(_values, pc);
        _targets = Fit(_targets, pc);
        for (int i = 0; i < pc; i++)
            _values[i] = _targets[i] = sound.parameters[i].Default;
        int sc = sound.sheets?.Count ?? 0;
        _playheads = Fit(_playheads, sc);
        _held = Fit(_held, sc);
        _released = Fit(_released, sc);
        Array.Clear(_playheads, 0, sc);
        Array.Clear(_held, 0, sc);
        for (int i = 0; i < sc; i++)
            _released[i] = float.NaN;
        _seed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);
        _persistent = sound.stopManually || sound.HasLoopingParameterInstrument;
        IsStarted = false;
        IsDone = false;
        IsRejected = false;
        Paused = false;
        Age = 0f;
        VolumeScale = 1f;
        FadeScale = 1f;
        SurvivesStopAll = false;
        PitchScale = 1f;
        _params = AudioParams.Default;
        _follows = false;
        _pausedByTime = false;
        _sourcesPaused = false;
        _follow = null;
        _position = default;
        _hasPosition = false;
        _prevPosition = default;
        _hasPrev = false;
        _speed = 0f;
        _stopAge = -1f;
        _stopFade = 0f;
        _keyOff = false;
        _pendingStop = false;
        _voiceCount = 0;
        _latched.Clear();
        _data?.Clear();
        ReadGlobals(true);
    }

    public void Release()
    {
        Generation++;
        for (int i = _voiceCount - 1; i >= 0; i--)
            Kill(i);
        Finished = null;
        _follow = null;
        _data?.Clear();
        _latched.Clear();
    }

    private static T[] Fit<T>(T[] array, int length) => array != null && array.Length == length ? array : new T[length];

    private void AddVoice(in Voice v)
    {
        if (_voiceCount == _voices.Length)
            Array.Resize(ref _voices, _voices.Length * 2);
        _voices[_voiceCount++] = v;
    }

    private void RemoveVoiceAt(int index)
    {
        _voiceCount--;
        if (index < _voiceCount)
            Array.Copy(_voices, index + 1, _voices, index, _voiceCount - index);
        _voices[_voiceCount] = default;
    }

    private List<Grain> RentGrains() => _grainLists.Count > 0 ? _grainLists.Pop() : new List<Grain>();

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

    public void Follow(Transform target)
    {
        _follow = target;
        _hasPosition = target != null;
        if (target != null)
            _position = target.position;
    }

    public void SetPosition(Vector3 position)
    {
        _follow = null;
        _position = position;
        _hasPosition = true;
    }

    public void Start(AudioParams p)
    {
        if (IsStarted)
            return;
        Begin(p);
        if (!_host.Admit(this))
        {
            IsRejected = true;
            IsDone = true;
            Finished?.Invoke(this);
            return;
        }
        _host.Attach(this);
        Step(0f, _follows ? Time.timeScale : 1f);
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
        for (int i = _voiceCount - 1; i >= 0; i--)
            if (i < _voiceCount)
                BeginVoiceStop(i, _stopFade);
        if (!IsStarted || _voiceCount == 0)
            Finish();
    }

    public void StopImmediate()
    {
        if (IsDone)
            return;
        for (int i = _voiceCount - 1; i >= 0; i--)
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
        for (int i = 0; i < _voiceCount; i++)
        {
            ref var v = ref _voices[i];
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
        for (int i = 0; i < _voiceCount; i++)
        {
            ref var v = ref _voices[i];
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
                            BeginVoiceStop(vi, 0f);
                    }
                }
            }
        }

        for (int i = _voiceCount - 1; i >= 0; i--)
            if (i < _voiceCount)
                UpdateVoice(i, dt, timeFactor);

        if (_pendingStop)
        {
            _pendingStop = false;
            Stop();
        }

        if (!IsDone && _voiceCount == 0 && (IsStopping || !Alive()))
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

    private bool Inside(in Voice v, float axis)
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
        for (int i = _voiceCount - 1; i >= 0; i--)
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
        for (int i = 0; i < _voiceCount; i++)
            if (_voices[i].instrument == inst)
                return i;
        return -1;
    }

    private SoundValues Evaluate(in Voice v)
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

    private float ChainTail(in Voice v) =>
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
            id = _nextVoiceId++,
            instrument = inst,
            seed = UnityEngine.Random.Range(int.MinValue, int.MaxValue),
            stopAge = -1f,
            entry = -1,
            entryVolume = 1f,
            entryPitch = 1f
        };
        v.delay = Evaluate(v).delay;

        switch (inst)
        {
            case NestedEventInstrument nested:
                if (nested.sound == null || nested.sound == Sound || !nested.sound.IsModern)
                    return;
                v.child = _host.RentInstance(nested.sound);
                if (_data != null)
                    foreach (var kv in _data)
                        v.child.SetData(kv.Key, kv.Value);
                if (_hasPosition)
                    v.child.SetPosition(_position);
                AddVoice(v);
                return;
            case SnapshotInstrument:
                AddVoice(v);
                return;
            case ScattererInstrument:
                v.grains = RentGrains();
                AddVoice(v);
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
        src.reverbZoneMix = _host.ReverbMix(src.outputAudioMixerGroup);
        Sound.spatial.Apply(src);
        src.transform.position = _hasPosition ? _position : src.transform.parent != null ? src.transform.parent.position : Vector3.zero;
        src.time = Mathf.Min(offset, Mathf.Max(0f, clip.length - 0.001f));
        v.source = src;
        v.entry = pick.index;
        v.entryVolume = pick.volume;
        v.entryPitch = pick.pitch;
        AddVoice(v);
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
        ref var v = ref _voices[index];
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
            float weight = inside || v.stopAge >= 0f ? snap.intensity * values.volume * v.instrument.volume * edge * stopFade * VolumeScale * FadeScale : 0f;
            _host.SetSnapshot(this, v.id, snap.snapshot, weight);
            if (!inside && v.stopAge < 0f)
                Kill(index);
            return;
        }

        if (v.child != null)
        {
            v.child.VolumeScale = volume;
            v.child.FadeScale = FadeScale;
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
            UpdateScatter(ref v, inside, volume, pitch, timeFactor, values);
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
        src.volume = Mathf.Clamp01(volume) * FadeScale;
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

    private void UpdateScatter(ref Voice v, bool inside, float volume, float pitch, float timeFactor, SoundValues values)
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
            grain.source.volume = Mathf.Clamp01(volume * grain.volume) * FadeScale;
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
        src.reverbZoneMix = _host.ReverbMix(src.outputAudioMixerGroup);
        Sound.spatial.Apply(src);
        src.transform.position = Position + grainNew.offset;
        src.volume = Mathf.Clamp01(volume * grainNew.volume) * FadeScale;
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

    private void BeginVoiceStop(int index, float fade)
    {
        ref var v = ref _voices[index];
        if (v.stopAge >= 0f)
            return;
        v.tail = Mathf.Max(fade, ChainTail(v));
        if (v.tail <= 0f || !v.started && !(v.instrument is SnapshotInstrument))
        {
            Kill(index);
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
        ref var v = ref _voices[index];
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
            _grainLists.Push(v.grains);
            v.grains = null;
        }
        if (v.instrument is SnapshotInstrument)
            _host.SetSnapshot(this, v.id, null, 0f);
        var child = v.child;
        v.child = null;
        RemoveVoiceAt(index);
        if (child != null)
        {
            child.StopImmediate();
            _host.ReleaseInstance(child);
        }
    }

    private void Finish()
    {
        if (IsDone)
            return;
        IsDone = true;
        for (int i = _voiceCount - 1; i >= 0; i--)
            Kill(i);
        Finished?.Invoke(this);
    }
}

public struct EventInstance
{
    private readonly EventInstanceData _data;
    private readonly int _generation;

    public EventInstance(EventInstanceData data)
    {
        _data = data;
        _generation = data != null ? data.Generation : 0;
    }

    public bool IsValid => _data != null && _data.Generation == _generation;
    public EventInstanceData Data => IsValid ? _data : null;
    public EventSound Sound => IsValid ? _data.Sound : null;
    public bool IsStarted => IsValid && _data.IsStarted;
    public bool IsDone => !IsValid || _data.IsDone;
    public bool IsRejected => IsValid && _data.IsRejected;
    public bool IsStopping => IsValid && _data.IsStopping;
    public bool IsPaused => IsValid && _data.IsPaused;
    public bool IsSustaining => IsValid && _data.IsSustaining;
    public float Age => IsValid ? _data.Age : 0f;
    public int VoiceCount => IsValid ? _data.VoiceCount : 0;
    public Vector3 Position => IsValid ? _data.Position : Vector3.zero;
    public AudioSource FirstSource => IsValid ? _data.FirstSource : null;
    public float CurrentVolume => IsValid ? _data.CurrentVolume : 0f;

    public bool Paused
    {
        get => IsValid && _data.Paused;
        set { if (IsValid) _data.Paused = value; }
    }

    public float VolumeScale
    {
        get => IsValid ? _data.VolumeScale : 0f;
        set { if (IsValid) _data.VolumeScale = value; }
    }

    public float FadeScale
    {
        get => IsValid ? _data.FadeScale : 0f;
        set { if (IsValid) _data.FadeScale = value; }
    }

    public bool SurvivesStopAll
    {
        get => IsValid && _data.SurvivesStopAll;
        set { if (IsValid) _data.SurvivesStopAll = value; }
    }

    public float PitchScale
    {
        get => IsValid ? _data.PitchScale : 0f;
        set { if (IsValid) _data.PitchScale = value; }
    }

    public float Playhead(int sheet) => IsValid ? _data.Playhead(sheet) : 0f;
    public bool IsHeld(int sheet) => IsValid && _data.IsHeld(sheet);

    public void SetData<T>(T data) where T : ISoundData
    {
        if (IsValid) _data.SetData(data);
    }

    public void SetData(Type type, ISoundData data)
    {
        if (IsValid) _data.SetData(type, data);
    }

    public void ApplyMaterial(ObjectAudioMaterial material)
    {
        if (IsValid) _data.ApplyMaterial(material);
    }

    public bool TryGetData<T>(out T data) where T : ISoundData
    {
        data = default;
        return IsValid && _data.TryGetData(out data);
    }

    public float GetParameter(string name) => IsValid ? _data.GetParameter(name) : 0f;

    public void SetParameter(string name, string label)
    {
        if (IsValid) _data.SetParameter(name, label);
    }

    public void SetParameter(string name, float value, bool instant = false)
    {
        if (IsValid) _data.SetParameter(name, value, instant);
    }

    public void ForceParameter(string name, float value)
    {
        if (IsValid) _data.ForceParameter(name, value);
    }

    public void Seek(int sheet, float time)
    {
        if (IsValid) _data.Seek(sheet, time);
    }

    public void KeyOff()
    {
        if (IsValid) _data.KeyOff();
    }

    public EventInstance Follow(Transform target)
    {
        if (IsValid) _data.Follow(target);
        return this;
    }

    public EventInstance SetPosition(Vector3 position)
    {
        if (IsValid) _data.SetPosition(position);
        return this;
    }

    public EventInstance Start() => Start(AudioParams.Default);

    public EventInstance Start(AudioParams p)
    {
        if (IsValid) _data.Start(p);
        return this;
    }

    public void Stop(float fade = 0f)
    {
        if (IsValid) _data.Stop(fade);
    }

    public void StopImmediate()
    {
        if (IsValid) _data.StopImmediate();
    }

    public void GetVoices(List<VoiceView> into)
    {
        if (IsValid) _data.GetVoices(into);
    }

    public static bool operator ==(EventInstance a, EventInstance b) => a._data == b._data && a._generation == b._generation;
    public static bool operator !=(EventInstance a, EventInstance b) => !(a == b);
    public override bool Equals(object obj) => obj is EventInstance other && this == other;
    public override int GetHashCode() => HashCode.Combine(_data, _generation);
}
