using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static class RoomPreview
{
    private const float Depth = -0.3f;
    private const float Warmup = 2f;

    private static readonly List<ParticleSystem> _particles = new();
    private static GameObject _instance;
    private static GameObject _prefab;
    private static Transform _end;
    private static bool _flip;
    private static float _scale;
    private static double _last;

    public static bool Visible => _instance;

    [InitializeOnLoadMethod]
    private static void Init()
    {
        AssemblyReloadEvents.beforeAssemblyReload += Hide;
        EditorApplication.playModeStateChanged += _ => Hide();
        EditorApplication.projectChanged += Hide;
    }

    public static bool Live(PropEntry entry)
    {
        return entry != null && entry.prefab
               && (!string.IsNullOrEmpty(entry.label) || entry.prefab.GetComponentInChildren<Light2D>() || entry.prefab.GetComponentInChildren<ParticleSystem>());
    }

    public static void Show(PropSet set, PropEntry entry, RoomSpot spot)
    {
        if (!_instance || _prefab != entry.prefab || _flip != spot.flip || !Mathf.Approximately(_scale, set.scale.x)) Build(entry.prefab, spot.flip, set.scale.x);
        var before = _instance.transform.position;
        RoomStamp.Move(_instance, spot);
        if (_instance.transform.position == before) return;
        Settle(_instance);
        Refresh();
    }

    public static void Show(CableLayer layer, WireRope prefab, Vector2 start, Vector2 end, bool freeEnd, float slack)
    {
        if (!_instance || _prefab != prefab.gameObject)
        {
            Build(prefab.gameObject, false, 1f);
            _end = _instance.GetComponent<WireRope>().end;
        }
        var cable = _instance.GetComponent<WireRope>();
        cable.transform.position = new Vector3(start.x, start.y, layer ? layer.transform.position.z : 0f);
        cable.start.position = cable.transform.position;
        cable.sortingOrder = layer ? layer.sortingOrder : -4;
        cable.end = freeEnd ? null : _end;
        if (freeEnd) cable.freeLength = Mathf.Max(0.25f, start.y - end.y);
        else
        {
            _end.position = new Vector3(end.x, end.y, cable.transform.position.z);
            cable.slack = slack;
        }
        cable.Build();
    }

    public static void Hide()
    {
        if (!_instance) return;
        EditorApplication.update -= Watch;
        _particles.Clear();
        Object.DestroyImmediate(_instance);
        _instance = null;
        Refresh();
    }

    public static void Settle(GameObject target)
    {
        foreach (var driver in target.GetComponentsInChildren<GlobalElectroLight>()) driver.Update();
        foreach (var light in target.GetComponentsInChildren<Light2D>()) light.SendMessage("LateUpdate", SendMessageOptions.DontRequireReceiver);
    }

    public static void Draw()
    {
        if (!_instance || _particles.Count == 0) return;
        RoomStamp.Icon(_instance.transform.position);
        RoomParticles.DrawArea(_instance, new Color(1f, 1f, 1f, 0.5f));
    }

    private static void Build(GameObject prefab, bool flip, float scale)
    {
        Hide();
        _prefab = prefab;
        _flip = flip;
        _scale = scale;
        _instance = Object.Instantiate(prefab);
        foreach (var child in _instance.GetComponentsInChildren<Transform>(true)) child.gameObject.hideFlags = HideFlags.HideAndDontSave;
        foreach (var collider in _instance.GetComponentsInChildren<Collider2D>(true)) collider.enabled = false;
        foreach (var body in _instance.GetComponentsInChildren<Rigidbody2D>(true)) body.simulated = false;
        foreach (var system in _instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
        }
        var size = _instance.transform.localScale * scale;
        if (flip) size.x = -size.x;
        _instance.transform.localScale = size;
        _instance.transform.position = new Vector3(0f, 0f, Depth);
        _particles.AddRange(RoomParticles.Roots(_instance));
        foreach (var system in _particles) system.Simulate(Warmup, true, true);
        EditorApplication.update += Watch;
        Refresh();
    }

    private static void Watch()
    {
        if (!RoomPaint.Active || EditorWindow.mouseOverWindow is not SceneView)
        {
            Hide();
            return;
        }
        if (_particles.Count == 0 || !RoomParticles.Step(ref _last, out float delta)) return;
        foreach (var system in _particles) system.Simulate(delta, true, false);
        SceneView.RepaintAll();
    }

    private static void Refresh()
    {
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }
}
