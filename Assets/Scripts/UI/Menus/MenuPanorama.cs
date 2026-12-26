using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public class MenuPanorama
{
    private const float Pixel = 3f;
    private const float LayerWidth = 2880f;
    private const float SwitchTime = 24f;
    private const int ParticleCount = 70;
    private const int FrameMs = 33;

    private static readonly float[] Speeds = { 4f, 9f, 9f, 24f, 60f };

    private class Location
    {
        public VisualElement root, particles;
        public List<VisualElement> layers;
        public bool rise;
    }

    private struct Particle
    {
        public Vector2 position;
        public float speed, phase, size;
    }

    private readonly VisualElement _root;
    private readonly List<Location> _locations;
    private readonly Particle[] _particles = new Particle[ParticleCount];
    private readonly IVisualElementScheduledItem _tick;
    private int _current;
    private float _time, _switchAt, _flickerUntil;

    public MenuPanorama(VisualElement root)
    {
        _root = root;
        _locations = root.Children().Select(e => new Location
        {
            root = e,
            particles = e.Q(className: "particles"),
            layers = e.Query(className: "layer").ToList(),
            rise = e.Q(className: "particles--rise") != null
        }).ToList();

        foreach (var location in _locations)
        {
            foreach (var layer in location.layers)
                layer.usageHints = UsageHints.DynamicTransform;
            if (location.particles != null)
                location.particles.generateVisualContent += DrawParticles;
        }

        for (int i = 0; i < _particles.Length; i++)
            _particles[i] = new Particle
            {
                position = new Vector2(Random.value, Random.value),
                speed = Random.Range(0.02f, 0.07f),
                phase = Random.Range(0f, 10f),
                size = Random.value < 0.25f ? 2f : 1f
            };

        _current = Random.Range(0, _locations.Count);
        ShowCurrent();
        _tick = root.schedule.Execute(Tick).Every(FrameMs);
    }

    public void Dispose()
    {
        _tick?.Pause();
        foreach (var location in _locations)
            if (location.particles != null)
                location.particles.generateVisualContent -= DrawParticles;
    }

    public void Next()
    {
        _current = (_current + 1) % _locations.Count;
        ShowCurrent();
    }

    private void ShowCurrent()
    {
        _switchAt = _time + SwitchTime;
        for (int i = 0; i < _locations.Count; i++)
            _locations[i].root.EnableInClassList("location--active", i == _current);
    }

    private void Tick(TimerState state)
    {
        float dt = Mathf.Min(state.deltaTime / 1000f, 0.1f);
        _time += dt;
        if (_time >= _switchAt)
            Next();

        for (int i = 0; i < _particles.Length; i++)
            _particles[i].position.y = Mathf.Repeat(_particles[i].position.y + _particles[i].speed * dt, 1f);

        foreach (var location in _locations)
        {
            if (location.root.resolvedStyle.opacity <= 0f)
                continue;

            for (int i = 0; i < location.layers.Count; i++)
            {
                float offset = Mathf.Repeat(_time * Speeds[Mathf.Min(i, Speeds.Length - 1)], LayerWidth);
                location.layers[i].style.translate = new Translate(-Snap(offset), 0f);
                if (location.layers[i].ClassListContains("layer--flicker"))
                    location.layers[i].style.opacity = Flicker();
            }
            location.particles?.MarkDirtyRepaint();
        }
    }

    private float Flicker()
    {
        if (_time > _flickerUntil + 3f && Random.value < 0.01f)
            _flickerUntil = _time + Random.Range(0.2f, 0.7f);
        return _time < _flickerUntil && Mathf.Repeat(_time, 0.14f) < 0.07f ? 0.35f : 1f;
    }

    private void DrawParticles(MeshGenerationContext context)
    {
        var element = context.visualElement;
        var location = _locations.Find(l => l.particles == element);
        var rect = element.contentRect;
        var color = element.resolvedStyle.color;
        var painter = context.painter2D;

        foreach (var particle in _particles)
        {
            float t = particle.position.y;
            float x = particle.position.x * rect.width + Mathf.Sin(_time * 0.6f + particle.phase) * 36f;
            float y = (location.rise ? 1f - t : t) * rect.height;
            float size = particle.size * Pixel;
            x = Snap(x);
            y = Snap(y);

            color.a = Mathf.Round(Mathf.Sin(t * Mathf.PI) * 4f) / 4f;
            painter.fillColor = color;
            painter.BeginPath();
            painter.MoveTo(new Vector2(x, y));
            painter.LineTo(new Vector2(x + size, y));
            painter.LineTo(new Vector2(x + size, y + size));
            painter.LineTo(new Vector2(x, y + size));
            painter.ClosePath();
            painter.Fill();
        }
    }

    private static float Snap(float value) => Mathf.Floor(value / Pixel) * Pixel;
}
