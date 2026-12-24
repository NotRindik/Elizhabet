using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-900)]
public class LocationMusic : MonoBehaviour
{
    public static LocationMusic Instance { get; private set; }

    [SerializeField] private LocationCatalog catalog;

    private readonly Deck _music = new();
    private readonly Deck _ambience = new();

    private void Awake()
    {
        Instance = this;
        SceneLoader.SceneFlow.Changed += OnSceneChanged;
    }

    private void Start()
    {
        OnSceneChanged(SceneLoader.SceneFlow.CurrentScene);
    }

    private void OnDestroy()
    {
        SceneLoader.SceneFlow.Changed -= OnSceneChanged;
        if (Instance == this)
            Instance = null;
    }

    public IDisposable Override(EventSound sound, float volume = 1f, float fade = 1f, Scene scene = default, Action onReleased = null)
    {
        if (!scene.IsValid() && SceneLoader.SceneFlow.CurrentScene.isLoaded)
            scene = SceneLoader.SceneFlow.CurrentScene;
        var layer = new Layer(sound, volume, fade, onReleased) { Scene = scene };
        _music.Add(layer);
        return layer;
    }

    private void OnSceneChanged(Scene scene)
    {
        var handle = scene.IsValid() && catalog != null ? catalog.Find(scene.name) : null;
        _music.Enter(scene, handle != null ? handle.Music : null);
        _ambience.Enter(scene, handle != null ? handle.Ambience : null);
    }

    private void Update()
    {
        var audio = AudioManager.instance;
        if (audio == null)
            return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        _music.Tick(audio, new AudioParams(audio.musicMixer, timeScale: TimeScaleReaction.Ignore), dt);
        _ambience.Tick(audio, new AudioParams(audio.sfxMixer), dt);
    }

    private class Deck
    {
        private readonly List<Layer> _layers = new();
        private Layer _location;

        public void Add(Layer layer) => _layers.Add(layer);

        public void Enter(Scene scene, LocationTheme theme)
        {
            for (int i = _layers.Count - 1; i >= 0; i--)
            {
                var layer = _layers[i];
                if (layer == _location)
                    continue;
                if (!layer.Scene.IsValid() && scene.IsValid())
                    layer.Scene = scene;
                else if (layer.Scene != scene)
                    layer.Dispose();
            }

            if (theme == null || theme.sound == null)
            {
                _location?.Dispose();
                _location = null;
                return;
            }
            if (_location != null && _location.Sound == theme.sound)
            {
                _location.Volume = theme.volume;
                _location.Fade = theme.fade;
                _location.FadeOut = theme.fadeOut;
                return;
            }
            _location?.Dispose();
            _location = _layers.Find(l => l.IsLocation && l.Sound == theme.sound);
            if (_location != null)
            {
                _layers.Remove(_location);
                _location.Return(theme);
            }
            else
            {
                _location = new Layer(theme.sound, theme.volume, theme.fade, null) { IsLocation = true, FadeOut = theme.fadeOut };
            }
            _layers.Insert(0, _location);
        }

        public void Tick(AudioManager audio, AudioParams defaults, float dt)
        {
            var top = _layers.FindLast(l => !l.Released);
            for (int i = _layers.Count - 1; i >= 0; i--)
            {
                var layer = _layers[i];
                float fade = layer.IsLocation && layer.Released ? layer.FadeOut : top != null ? top.Fade : layer.Fade;
                layer.Tick(audio, defaults, layer == top, fade, dt);
                if (layer.Released && layer.Silent)
                    _layers.RemoveAt(i);
            }
        }
    }

    private class Layer : IDisposable
    {
        public EventSound Sound { get; }
        public float Volume { get; set; }
        public float Fade { get; set; }
        public float FadeOut { get; set; }
        public bool IsLocation { get; set; }
        public Scene Scene { get; set; }
        public bool Released { get; private set; }
        public bool Silent => _level <= 0f;
        private float Loudness => (Released ? _level * _level : _level) * _volume;

        private readonly Action _onReleased;
        private EventInstance _instance;
        private float _level;
        private float _volume;

        public Layer(EventSound sound, float volume, float fade, Action onReleased)
        {
            Sound = sound;
            Volume = volume;
            Fade = fade;
            _volume = volume;
            _onReleased = onReleased;
        }

        public void Tick(AudioManager audio, AudioParams defaults, bool audible, float fade, float dt)
        {
            float step = fade > 0f ? dt / fade : 1f;
            _level = Mathf.MoveTowards(_level, audible ? 1f : 0f, step);
            _volume = Mathf.MoveTowards(_volume, Volume, step);
            if (Sound == null)
                return;
            if (audible)
            {
                if (_instance.IsDone)
                    Play(audio, defaults);
                _instance.Paused = false;
            }
            _instance.FadeScale = Loudness;
            if (audible || !Silent)
                return;
            if (Released)
                _instance.StopImmediate();
            else
                _instance.Paused = true;
        }

        private void Play(AudioManager audio, AudioParams defaults)
        {
            if (!Sound.IsModern)
                return;
            _instance = audio.CreateEvent(Sound);
            _instance.FadeScale = Loudness;
            _instance.SurvivesStopAll = true;
            if (Sound.output != null)
                defaults.mixer = null;
            if (Sound.timeScale != TimeScaleReaction.Default)
                defaults.timeScale = Sound.timeScale;
            _instance.Start(defaults);
        }

        public void Return(LocationTheme theme)
        {
            if (Released)
                _level *= _level;
            Released = false;
            Volume = theme.volume;
            Fade = theme.fade;
            FadeOut = theme.fadeOut;
        }

        public void Dispose()
        {
            if (Released)
                return;
            Released = true;
            _level = Mathf.Sqrt(_level);
            _onReleased?.Invoke();
        }
    }
}
