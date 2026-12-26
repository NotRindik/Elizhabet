using UnityEngine;

public class HangingSway : MonoBehaviour
{
    [Tooltip("Точка, которую толкают Элиза и удары, от точки подвеса")]
    [SerializeField] private Vector2 tip = new(0f, -0.5f);
    [Tooltip("Наклон от ветра в градусах")]
    [SerializeField, Min(0f)] private float wind = 2f;
    [SerializeField, Min(0.1f)] private float period = 3.5f;
    [SerializeField, Min(0f)] private float push = 900f;
    [SerializeField, Min(0f)] private float stiffness = 14f;
    [SerializeField, Min(0f)] private float damping = 1.6f;
    [SerializeField, Range(0f, 90f)] private float limit = 40f;

    private Renderer _renderer;
    private Quaternion _rest;
    private float _phase;
    private float _angle;
    private float _velocity;

    private void Awake() => _renderer = GetComponentInChildren<Renderer>();

    private void OnEnable()
    {
        _rest = transform.localRotation;
        _phase = transform.position.x * 0.8f;
    }

    private void OnDisable()
    {
        transform.localRotation = _rest;
        _angle = 0f;
        _velocity = 0f;
    }

    private void Update()
    {
        if (_renderer && !_renderer.isVisible) return;
        float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
        float target = Mathf.Sin(Time.time * Mathf.PI * 2f / period + _phase) * wind;
        var forces = ContextManager.Instance ? ContextManager.Instance.FxForces : null;
        float force = forces ? forces.Sample(transform.TransformPoint(tip)).x * push : 0f;
        _velocity += ((target - _angle) * stiffness + force - _velocity * damping) * dt;
        _angle += _velocity * dt;
        if (Mathf.Abs(_angle) > limit)
        {
            _angle = Mathf.Clamp(_angle, -limit, limit);
            _velocity = 0f;
        }
        transform.localRotation = _rest * Quaternion.Euler(0f, 0f, _angle * Mathf.Sign(transform.lossyScale.x));
    }
}
