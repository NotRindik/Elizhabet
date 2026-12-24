using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;



public class AudioManager : MonoBehaviour, IGameService, ISoundHost
{
    private struct ActiveSound
    {
        public AudioSource source;
        public float basePitch;
        public bool scaled;
        public bool paused;
        public float endTime;
    }
    
    private const string SFX_PARENT_NAME = "SFX";
    private const string SFX_NAME_FORMAT = "SFX - [{0}]";

    public const float TRACK_TRANSITION_SPEED = 1f;
    public static AudioManager instance { get; private set; }

    private Dictionary<int, AudioChannel> _channels = new Dictionary<int, AudioChannel>();
    
    private Queue<AudioSource> _pool = new Queue<AudioSource>();
    private List<ActiveSound> _active = new List<ActiveSound>();
    private readonly SoundHostCore _core = new SoundHostCore();
    private readonly Dictionary<string, EventSound> _eventsByPath = new Dictionary<string, EventSound>();
    private AudioListener _listener;
    private float _listenerSearch;

    public AudioParameterBank parameterBank;
    public IReadOnlyList<EventInstanceData> ActiveEvents => _core.Instances;

    [SerializeField] private int initialPoolSize = 10;

    public AudioMixerGroup musicMixer;
    public AudioMixerGroup sfxMixer;
    public AudioMixerGroup voicesMixer;
    public AudioMixerGroup uiMixer;

    private Transform sfxRoot;
    public void Init()
    {
        if (instance == null)
        {
            instance = this;
        }
        else if (instance != this)
        {
            Destroy(instance.gameObject);
            instance = this;
        }
        
        
        TimeManager.OnTimeScaleChange += OnTimeScaleChange;

        sfxRoot = new GameObject(SFX_PARENT_NAME).transform;
        sfxRoot.SetParent(transform);
        
        for (int i = 0; i < initialPoolSize; i++)
        {
            CreateNewSource();
        }
    }
    
    private void OnDestroy()
    {
        TimeManager.OnTimeScaleChange -= OnTimeScaleChange;
    }

    private AudioSource CreateNewSource()
    {
        GameObject go = new GameObject("SFX_Pooled");
        go.transform.SetParent(sfxRoot);

        AudioSource src = go.AddComponent<AudioSource>();
        go.SetActive(false);

        _pool.Enqueue(src);
        return src;
    }
    
    private AudioSource GetSource()
    {
        if (_pool.Count == 0)
            CreateNewSource();

        AudioSource src = _pool.Dequeue();
        src.gameObject.SetActive(true);

        return src;
    }

    public static bool Follows(TimeScaleReaction reaction, bool byDefault) =>
        reaction == TimeScaleReaction.Follow || (reaction == TimeScaleReaction.Default && byDefault && Time.timeScale > 0f);

    private void Launch(AudioSource src, AudioMixerGroup mixer, float pitch, bool loop, TimeScaleReaction reaction)
    {
        float scale = Time.timeScale;
        bool scaled = Follows(reaction, mixer != voicesMixer);
        float length = src.clip != null ? src.clip.length / Mathf.Max(0.01f, Mathf.Abs(pitch)) : 0f;

        src.pitch = scaled ? pitch * scale : pitch;
        src.Play();
        bool paused = scaled && scale <= 0f;
        if (paused)
            src.Pause();

        _active.Add(new ActiveSound
        {
            source = src,
            basePitch = pitch,
            scaled = scaled,
            paused = paused,
            endTime = loop ? float.PositiveInfinity : (scaled ? Time.time : Time.unscaledTime) + length
        });
    }
    
    void Update()
    {
        float time = Time.time;
        float unscaled = Time.unscaledTime;

        float udt = Time.unscaledDeltaTime;
        float scale = Time.timeScale;
        if (parameterBank != null)
            _core.Bank = parameterBank;
        _core.Tick(udt, scale);

        for (int i = _active.Count - 1; i >= 0; i--)
        {
            var s = _active[i];
            if (s.source == null)
            {
                _active.RemoveAt(i);
                continue;
            }
            if ((s.scaled ? time : unscaled) >= s.endTime)
                ReturnSource(s.source);
        }
    }

    private void OnTimeScaleChange(float scale)
    {
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            var s = _active[i];
            if (s.source == null)
            {
                _active.RemoveAt(i);
                continue;
            }
            if (!s.scaled)
                continue;

            if (scale <= 0f)
            {
                if (!s.paused)
                {
                    s.source.Pause();
                    s.paused = true;
                    _active[i] = s;
                }
                continue;
            }

            s.source.pitch = s.basePitch * scale;
            if (s.paused)
            {
                s.source.UnPause();
                s.paused = false;
                _active[i] = s;
            }
        }

        foreach (var channel in _channels.Values)
            channel?.ApplyTimeScale(scale);
    }

    AudioMixerGroup ISoundHost.DefaultOutput => sfxMixer;

    public float ReverbMix(AudioMixerGroup output) => output == musicMixer || output == voicesMixer || output == uiMixer ? 0f : 1f;

    AudioSource ISoundHost.Rent()
    {
        var src = GetSource();
        src.transform.SetParent(sfxRoot);
        src.transform.position = sfxRoot.position;
        return src;
    }

    void ISoundHost.Return(AudioSource source)
    {
        if (source == null)
            return;
        source.spatialBlend = 0f;
        source.panStereo = 0f;
        ReturnSource(source);
    }

    EventInstanceData ISoundHost.RentInstance(EventSound sound) => _core.Rent(sound, this);

    void ISoundHost.ReleaseInstance(EventInstanceData instance) => _core.Release(instance);

    void ISoundHost.Attach(EventInstanceData instance)
    {
        _core.Attach(instance);
    }

    bool ISoundHost.Admit(EventInstanceData instance) => _core.Admit(instance, Time.unscaledTime, TryGetListener(out var lp) ? lp : null);

    public bool TryGetGlobal(string name, out float value) => _core.TryGetGlobal(name, out value);

    public void SetGlobal(string name, float value) => _core.SetGlobal(name, value);

    public void SetGlobalParameter(string name, float value) => _core.SetGlobal(name, value);

    public bool SetGlobalParameter(string name, string label) => _core.SetGlobal(name, label);

    public float GetGlobalParameter(string name) => _core.TryGetGlobal(name, out var v) ? v : 0f;

    public bool TryGetListener(out Vector3 position)
    {
        if (_listener == null && Time.unscaledTime >= _listenerSearch)
        {
            _listenerSearch = Time.unscaledTime + 1f;
            _listener = FindFirstObjectByType<AudioListener>();
        }
        position = _listener != null ? _listener.transform.position : Vector3.zero;
        return _listener != null;
    }

    void ISoundHost.SetSnapshot(object owner, int id, AudioMixerSnapshot snapshot, float weight) => _core.SetSnapshot(owner, id, snapshot, weight);

    public PlaylistState Playlist(Instrument instrument) => _core.Playlist(instrument);

    public EventInstance CreateEvent(EventSound sound) => sound != null ? new EventInstance(_core.Rent(sound, this)) : default;

    public EventInstance PlayEvent(EventSound sound) => PlayEvent(sound, AudioParams.Default);

    public EventSound LoadEvent(string path)
    {
        if (string.IsNullOrEmpty(path))
            return null;
        if (!_eventsByPath.TryGetValue(path, out var sound))
            _eventsByPath[path] = sound = Resources.Load<EventSound>(path);
        return sound;
    }

    public EventInstance PlayEvent(string path) => PlayEvent(path, AudioParams.Default);

    public EventInstance PlayEvent(string path, AudioParams p)
    {
        var sound = LoadEvent(path);
        if (sound == null)
        {
            Debug.LogError($"Could not load audio event '{path}'.");
            return default;
        }
        return PlayEvent(sound, p);
    }

    public void PlayEventOrClip(string path, AudioParams p)
    {
        if (LoadEvent(path) != null)
            PlayEvent(path, p);
        else
            PlaySoundEffect(path, p);
    }

    public EventInstance PlayEvent(EventSound sound, AudioParams p)
    {
        if (sound == null || !sound.IsModern)
            return default;
        return CreateEvent(sound).Start(p);
    }

    public EventInstance PlayEvent(EventSound sound, AudioParams p, Vector3 position)
    {
        if (sound == null || !sound.IsModern)
            return default;
        return CreateEvent(sound).SetPosition(position).Start(p);
    }

    public EventInstance PlayEvent(EventSound sound, AudioParams p, Transform follow)
    {
        if (sound == null || !sound.IsModern)
            return default;
        return CreateEvent(sound).Follow(follow).Start(p);
    }

    public void StopAllEvents()
    {
        _core.StopAll();
    }

    public void PlayAudioClip(AudioClip audioClip)
    {
        PlaySoundEffect(audioClip);
    }

    public void PlayMusic(AudioClip audioClip)
    {
        PlayTrack(audioClip);
    }
    public void StopMusic(AudioClip audioClip)
    {
        string audioName = audioClip.name;
        StopTrack(audioName);
    }
    public void StopMusic(int channel)
    {
        StopTrack(channel);
    }
    public void StopMusic(string audioName)
    {
        StopTrack(audioName);
    }
    public AudioSource PlaySoundEffect(string filepath,AudioMixerGroup mixer = null,float volume = 1,float pitch = 1,bool loop = false)
    {
        return PlaySoundEffect(filepath, new AudioParams(mixer, volume, pitch, loop));
    }

    public AudioSource PlaySoundEffect(string filepath, AudioParams p)
    {
        AudioClip clip = Resources.Load<AudioClip>(filepath);

        if (clip == null)
        {
            Debug.LogError($"Could not load audio file '{filepath}'. Please make sure this exist audio");
            return null;
        }

        return PlaySoundEffect(clip, p);
    }
    private void ReturnSource(AudioSource src)
    {
        if (src == null) return;

        src.Stop();
        src.clip = null;
        src.loop = false;
        src.pitch = 1f;

        src.gameObject.SetActive(false);

        for (int i = _active.Count - 1; i >= 0; i--)
        {
            if (_active[i].source == src)
            {
                _active.RemoveAt(i);
                break;
            }
        }
        _pool.Enqueue(src);
    }
    public AudioSource PlaySoundEffect(AudioClip clip, AudioMixerGroup mixer = null, float volume = 1, float pitch = 1, bool loop = false)
    {
        return PlaySoundEffect(clip, new AudioParams(mixer, volume, pitch, loop));
    }

    public AudioSource PlaySoundEffect(AudioClip clip, AudioParams p)
    {
        if (clip == null)
            return null;

        AudioSource effectSource = GetSource();
        var mixer = p.mixer;

        effectSource.transform.SetParent(sfxRoot);
        effectSource.transform.position = sfxRoot.position;

        effectSource.clip = clip;

        if (mixer == null)
            mixer = sfxMixer;

        effectSource.outputAudioMixerGroup = mixer;
        effectSource.reverbZoneMix = ReverbMix(mixer);
        effectSource.volume = p.volume;
        effectSource.spatialBlend = 0;
        effectSource.loop = p.loop;

        Launch(effectSource, mixer, p.pitch, p.loop, p.timeScale);

        return effectSource;
    }

    public AudioSource PlayVoice(string filepath, float volume = 1, float pitch = 1, bool loop = false)
    {
        return PlaySoundEffect(filepath, voicesMixer, volume, pitch, loop);
    }
    public AudioSource PlayVoice(AudioClip clip, float volume = 1, float pitch = 1, bool loop = false)
    {
        return PlaySoundEffect(clip, voicesMixer, volume, pitch, loop);
    }

    public AudioSource PlayVoice(AudioClip clip, AudioParams p)
    {
        p.mixer = voicesMixer;
        return PlaySoundEffect(clip, p);
    }

    public void StopSoundEffect(AudioClip clip)
    {
        if (clip == null) return;

        StopSoundEffect(clip.name);
    }
    public void StopAllSFX()
    {
        StopAllEvents();
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            ReturnSource(_active[i].source);
        }
    }
    public void StopSoundEffect(string soundName)
    {
        if (string.IsNullOrEmpty(soundName)) return;

        soundName = soundName.ToLower();

        for (int i = _active.Count - 1; i >= 0; i--)
        {
            var src = _active[i].source;

            if (src != null && src.clip != null && src.clip.name.ToLower() == soundName)
            {
                ReturnSource(src);
                return;
            }
        }
    }

    public void StopSoundEffect(AudioSource s)
    {
        if (s == null) return;

        ReturnSource(s);
    }
    
    public AudioTrack PlayTrack(string filePath, int channel = 0, bool loop = true,float startingVolume = 0f,float volumeCap = 1f,float pitch = 1f)
    {
        AudioClip clip = Resources.Load<AudioClip>(filePath);

        if(clip == null)
        {
            Debug.LogError($"Could not load audio file '{filePath}'. Please make sure this exists in the Resources directory");
            return null;
        }

        return PlayTrack(clip, channel, loop, startingVolume, volumeCap,pitch, filePath);
    }

    public AudioTrack PlayTrack(AudioClip clip, int channel = 0, bool loop = true, float startingVolume = 0f, float volumeCap = 1f,float pitch = 1f,string filePath = "")
    {
        return PlayTrack(clip, new AudioParams(null, volumeCap, pitch, loop), channel, startingVolume, filePath);
    }

    public AudioTrack PlayTrack(AudioClip clip, AudioParams p, int channel = 0, float startingVolume = 0f, string filePath = "")
    {
        if (clip == null)
            return null;
        AudioChannel audioChannel = TryGetChannel(channel, createIfNotExists:true);
        return audioChannel.PlayTrack(clip, p.loop, startingVolume, p.volume, p.pitch, filePath, p.mixer != null ? p.mixer : musicMixer, p.timeScale);
    }

    public void StopTrack(int channel)
    {
        AudioChannel c = TryGetChannel(channel, createIfNotExists: false);

        if (c == null)
            return;

        c.StopTrack();
    }
    public void StopTrack(string trackName)
    {
        trackName = trackName.ToLower();

        foreach(var channel in _channels.Values)
        {
            if (channel.activeTrack != null &&  channel.activeTrack.name.ToLower() == trackName)
            {
                channel.StopTrack();
                return;
            }
        }
    }

    public AudioChannel TryGetChannel(int channelNumber,bool createIfNotExists = false)
    {
        AudioChannel channel = null;

        if (_channels.TryGetValue(channelNumber, out channel))
        {
            return channel;
        }
        else if (createIfNotExists)
        {
            channel = new AudioChannel(channelNumber);
            _channels.Add(channelNumber, channel);
            return channel;
        }
        return null;
    }
}
