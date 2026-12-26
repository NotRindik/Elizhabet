using UnityEngine;

public class SporeMushroom : MonoBehaviour
{
    [SerializeField] private Transform visual;
    [SerializeField] private ParticleSystem spores;
    [Tooltip("Точка, которую задевают Элиза и удары, от основания гриба")]
    [SerializeField] private Vector2 cap = new(0f, 0.3f);
    [Tooltip("Насколько сильно надо задеть, чтобы гриб отозвался")]
    [SerializeField, Min(0f)] private float sensitivity = 0.15f;
    [SerializeField, Min(0)] private int amount = 7;
    [SerializeField, Min(0f)] private float cooldown = 1.5f;
    [Tooltip("На сколько пикселей приседает")]
    [SerializeField, Min(0)] private int squash = 1;
    [SerializeField, Min(0f)] private float squashTime = 0.14f;

    private const float PixelsPerUnit = 32f;

    private Vector3 _rest;
    private float _ready;
    private float _release;
    private bool _pressed;

    private void Awake()
    {
        if (visual) _rest = visual.localPosition;
    }

    private void Update()
    {
        if (_pressed && Time.time >= _release)
        {
            _pressed = false;
            visual.localPosition = _rest;
        }

        if (Time.time < _ready) return;
        var forces = ContextManager.Instance ? ContextManager.Instance.FxForces : null;
        if (!forces || forces.Sample(transform.TransformPoint(cap)).sqrMagnitude < sensitivity * sensitivity) return;
        Puff();
    }

    private void Puff()
    {
        _ready = Time.time + cooldown;
        if (spores) spores.Emit(amount);
        if (!visual || squash == 0) return;
        _pressed = true;
        _release = Time.time + squashTime;
        visual.localPosition = _rest + Vector3.down * (squash / PixelsPerUnit);
    }
}
