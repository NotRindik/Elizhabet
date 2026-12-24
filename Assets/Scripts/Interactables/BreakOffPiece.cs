using System;
using Systems;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class BreakOffPiece : MonoBehaviour
{
    [SerializeField] private AbstractEntity source;
    [SerializeField] private float speed = 3f;
    [SerializeField] private float upward = 1.5f;
    [SerializeField] private float spin = 300f;
    [SerializeField] private EventSound breakSound;
    [SerializeField] private bool detach = true;

    private Rigidbody2D _body;
    private HealthComponent _health;
    private Action<HitInfo> _onHit;
    private Vector2 _lastDir;

    private void Awake()
    {
        _body = GetComponent<Rigidbody2D>();
        if (!source) source = GetComponentInParent<AbstractEntity>();
    }

    private void Start()
    {
        _health = source ? source.GetControllerComponent<HealthComponent>() : null;
        if (_health == null)
            return;
        _onHit = Remember;
        _health.OnTakeHit += _onHit;
    }

    private void Remember(HitInfo hit)
    {
        if (hit.AttackVelocity.sqrMagnitude > 0.0001f)
            _lastDir = hit.AttackVelocity.normalized;
        else if (hit.Attacker != null)
            _lastDir = ((Vector2)(transform.position - hit.Attacker.mono.transform.position)).normalized;
    }

    public void BreakOff()
    {
        if (detach) transform.SetParent(null, true);
        if (breakSound && AudioManager.instance) AudioManager.instance.PlayEvent(breakSound, AudioParams.Default, transform.position);
        foreach (var r in GetComponentsInChildren<Renderer>(true))
            r.enabled = true;
        foreach (var c in GetComponentsInChildren<Collider2D>(true))
            c.enabled = true;
        _body.bodyType = RigidbodyType2D.Dynamic;

        float side = Mathf.Abs(_lastDir.x) > 0.01f ? Mathf.Sign(_lastDir.x) : (UnityEngine.Random.value < 0.5f ? -1f : 1f);
        _body.linearVelocity = new Vector2(side * speed * Mathf.Max(Mathf.Abs(_lastDir.x), 0.5f), upward);
        _body.angularVelocity = -side * spin;
    }

    private void OnDestroy()
    {
        if (_health != null && _onHit != null)
            _health.OnTakeHit -= _onHit;
    }
}
