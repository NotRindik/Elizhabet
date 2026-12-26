using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class RoomParticles
{
    private const string LiveKey = "RoomPainter.LiveParticles";
    private const float Warmup = 3f;
    private const float Frame = 1f / 30f;

    private static readonly List<ParticleSystem> _systems = new();
    private static bool _running;
    private static bool _stale;
    private static double _last;

    public static bool Live
    {
        get => EditorPrefs.GetBool(LiveKey, true);
        set => EditorPrefs.SetBool(LiveKey, value);
    }

    [InitializeOnLoadMethod]
    private static void Init()
    {
        EditorApplication.update += Tick;
        EditorApplication.hierarchyChanged += () => _stale = true;
        AssemblyReloadEvents.beforeAssemblyReload += Stop;
    }

    public static IEnumerable<ParticleSystem> Roots(GameObject target)
    {
        return target.GetComponentsInChildren<ParticleSystem>()
            .Where(system => !system.transform.parent || !system.transform.parent.GetComponentInParent<ParticleSystem>());
    }

    public static bool Step(ref double last, out float delta)
    {
        double now = EditorApplication.timeSinceStartup;
        delta = Mathf.Min((float)(now - last), 0.1f);
        if (delta < Frame) return false;
        last = now;
        return true;
    }

    private static void Tick()
    {
        bool wanted = Live && RoomPaint.Active && RoomPaint.Tab == RoomTab.Effects && !Application.isPlaying;
        if (!wanted)
        {
            if (_running) Stop();
            return;
        }
        if (!UnityEditorInternal.InternalEditorUtility.isApplicationActive) return;
        if (!_running || _stale) Collect();
        if (!Step(ref _last, out float delta) || _systems.Count == 0) return;
        foreach (var system in _systems)
            if (system && !Selection.Contains(system.gameObject))
                system.Simulate(delta, true, false);
        SceneView.RepaintAll();
    }

    private static void Collect()
    {
        _running = true;
        _stale = false;
        var found = Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None)
            .Where(system => system.main.loop && system.main.playOnAwake && system.emission.enabled)
            .Where(system => !system.transform.parent || !system.transform.parent.GetComponentInParent<ParticleSystem>())
            .ToList();
        foreach (var system in found)
            if (!_systems.Contains(system) && !Selection.Contains(system.gameObject))
                system.Simulate(Warmup, true, true);
        _systems.Clear();
        _systems.AddRange(found);
    }

    private static void Stop()
    {
        foreach (var system in _systems)
            if (system && !Selection.Contains(system.gameObject))
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        _systems.Clear();
        _running = false;
        SceneView.RepaintAll();
    }

    public static void DrawArea(GameObject target, Color color)
    {
        foreach (var system in Roots(target))
        {
            var shape = system.shape;
            if (!shape.enabled || shape.shapeType != ParticleSystemShapeType.Box) continue;
            var corners = new Vector3[5];
            for (int i = 0; i < 5; i++)
            {
                float x = i is 1 or 2 ? 0.5f : -0.5f;
                float y = i is 2 or 3 ? 0.5f : -0.5f;
                corners[i] = system.transform.TransformPoint(shape.position + Vector3.Scale(shape.scale, new Vector3(x, y, 0f)));
            }
            Handles.color = color;
            Handles.DrawPolyLine(corners);
        }
    }
}
