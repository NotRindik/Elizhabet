using UnityEngine;
using UnityEngine.Rendering.Universal;

[RequireComponent(typeof(Light2D))]
public class AdaptiveLight : MonoBehaviour
{
    [Tooltip("Яркость лампы в полной темноте")]
    [SerializeField, Min(0f)] private float maxIntensity = 0.06f;
    [Tooltip("При таком свете вокруг и темнее лампа горит на полную")]
    [SerializeField, Min(0f)] private float darkLevel = 0.8f;
    [Tooltip("При таком свете вокруг и ярче лампа гаснет")]
    [SerializeField, Min(0f)] private float brightLevel = 1.05f;
    [Tooltip("За сколько секунд лампа привыкает к новому свету. Больше — спокойнее рядом с мигающими лампами")]
    [SerializeField, Min(0.01f)] private float adaptTime = 0.8f;

    [Header("Объём по нормалям")]
    [Tooltip("Насколько лампы «приподняты» над плоскостью. Меньше — свет резче сбоку")]
    [SerializeField, Min(0.1f)] private float lightHeight = 1f;
    [Tooltip("Ярче этого свет на Элизе не становится, чтобы она не выгорала в белое. На комнату не влияет")]
    [SerializeField, Min(0.1f)] private float bodyMaxLevel = 0.95f;
    [Tooltip("За сколько секунд тени на теле поворачиваются к новой лампе")]
    [SerializeField, Min(0.01f)] private float turnTime = 0.15f;

    private static readonly int BodyLightX = Shader.PropertyToID("_BodyLightX");
    private static readonly int BodyLightY = Shader.PropertyToID("_BodyLightY");

    private const float MeasureInterval = 0.1f;
    private const float RefreshInterval = 1f;

    private Light2D _light;
    private Light2D[] _sources = { };
    private float _level;
    private Vector4 _targetX;
    private Vector4 _targetY;
    private Vector4 _currentX;
    private Vector4 _currentY;
    private float _nextMeasure;
    private float _nextRefresh;
    private float _velocity;

    private void Awake() => _light = GetComponent<Light2D>();

    private void OnEnable()
    {
        Refresh();
        Measure(transform.position);
        _velocity = 0f;
        _light.intensity = Target();
        _currentX = _targetX;
        _currentY = _targetY;
        ApplyDirection();
    }

    private void OnDisable()
    {
        Shader.SetGlobalVector(BodyLightX, Vector4.zero);
        Shader.SetGlobalVector(BodyLightY, Vector4.zero);
    }

    private void Update()
    {
        if (Time.time >= _nextRefresh) Refresh();
        if (Time.time >= _nextMeasure)
        {
            _nextMeasure = Time.time + MeasureInterval;
            Measure(transform.position);
        }
        _light.intensity = Mathf.SmoothDamp(_light.intensity, Target(), ref _velocity, adaptTime);

        float blend = 1f - Mathf.Exp(-Time.deltaTime / turnTime);
        _currentX = Vector4.Lerp(_currentX, _targetX, blend);
        _currentY = Vector4.Lerp(_currentY, _targetY, blend);
        ApplyDirection();
    }

    private void ApplyDirection()
    {
        Shader.SetGlobalVector(BodyLightX, _currentX);
        Shader.SetGlobalVector(BodyLightY, _currentY);
    }

    private void Refresh()
    {
        _nextRefresh = Time.time + RefreshInterval;
        _sources = FindObjectsByType<Light2D>(FindObjectsSortMode.None);
    }

    private float Target() => maxIntensity * (1f - Mathf.InverseLerp(darkLevel, Mathf.Max(brightLevel, darkLevel + 0.01f), _level));

    private void Measure(Vector2 point)
    {
        float level = 0f;
        Vector4 total = Vector4.zero, x = Vector4.zero, y = Vector4.zero;
        foreach (var source in _sources)
        {
            if (!source || source == _light || !source.isActiveAndEnabled || source.intensity <= 0f) continue;
            float power = source.intensity * Attenuation(source, point);
            if (power <= 0f) continue;

            level += power * source.color.grayscale;
            Vector4 color = source.color * power;
            total += color;
            if (source.lightType == Light2D.LightType.Global) continue;

            Vector2 offset = (Vector2)source.transform.position - point;
            Vector2 direction = offset / Mathf.Sqrt(offset.sqrMagnitude + lightHeight * lightHeight);
            x += color * direction.x;
            y += color * direction.y;
        }
        _level = level;
        _targetX = Normalize(x, total);
        _targetY = Normalize(y, total);
        _targetX.w = 1f - Mathf.Min(1f, bodyMaxLevel / Mathf.Max(level, 0.001f));
    }

    private static Vector4 Normalize(Vector4 value, Vector4 total) => new(
        value.x / Mathf.Max(total.x, 0.001f),
        value.y / Mathf.Max(total.y, 0.001f),
        value.z / Mathf.Max(total.z, 0.001f));

    private static float Attenuation(Light2D source, Vector2 point)
    {
        switch (source.lightType)
        {
            case Light2D.LightType.Global: return 1f;
            case Light2D.LightType.Point: return PointAttenuation(source, point);
            case Light2D.LightType.Freeform: return FreeformAttenuation(source, point);
            default: return 0f;
        }
    }

    private static float PointAttenuation(Light2D source, Vector2 point)
    {
        Vector2 local = source.transform.InverseTransformPoint(point);
        float outer = source.pointLightOuterRadius;
        float distance = local.magnitude;
        if (distance >= outer) return 0f;

        float inner = Mathf.Min(source.pointLightInnerRadius, outer - 0.001f);
        float value = Falloff(Mathf.Clamp01((outer - distance) / (outer - inner)), source.falloffIntensity);

        float outerAngle = source.pointLightOuterAngle * 0.5f;
        if (outerAngle >= 180f || distance < 0.001f) return value;
        float innerAngle = Mathf.Min(source.pointLightInnerAngle * 0.5f, outerAngle - 0.01f);
        return value * Mathf.InverseLerp(outerAngle, innerAngle, Vector2.Angle(Vector2.up, local));
    }

    private static float FreeformAttenuation(Light2D source, Vector2 point)
    {
        Vector2 local = source.transform.InverseTransformPoint(point);
        var path = source.shapePath;
        if (path == null || path.Length < 3) return 0f;

        bool inside = false;
        float nearest = float.MaxValue;
        for (int i = 0, j = path.Length - 1; i < path.Length; j = i++)
        {
            Vector2 a = path[j], b = path[i], ab = b - a;
            if (a.y > local.y != b.y > local.y && local.x < (b.x - a.x) * (local.y - a.y) / (b.y - a.y) + a.x)
                inside = !inside;
            float t = Mathf.Clamp01(Vector2.Dot(local - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
            nearest = Mathf.Min(nearest, (a + ab * t - local).sqrMagnitude);
        }
        if (inside) return 1f;

        float size = source.shapeLightFalloffSize;
        return size > 0f ? Falloff(Mathf.Clamp01(1f - Mathf.Sqrt(nearest) / size), source.falloffIntensity) : 0f;
    }

    private static float Falloff(float value, float strength) => value <= 0f ? 0f : Mathf.Pow(value, Mathf.Exp(3.1f * (strength - 0.5f)));
}
