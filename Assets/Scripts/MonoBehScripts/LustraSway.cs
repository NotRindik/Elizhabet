using UnityEngine;

public class LustraSway : MonoBehaviour
{
    public Rigidbody2D body;
    public RepositionSave reposition;
    public WireRope[] wires = { };
    public Transform[] breakTargets = { };

    [Header("Sway")]
    public float tilt = 1.5f;
    public float amplitude = 1f;
    public float period = 3.5f;
    public float stiffness = 5f;
    public float damping = 1.5f;

    [Header("Jolts")]
    public float jolt = 6f;
    public Vector2 joltInterval = new(2.5f, 6f);
    public float wireKick = 1.5f;

    [Header("Fall")]
    public Vector2 breakRange = new(0.35f, 0.8f);

    [Header("Sound")]
    public EventSound joltSound;
    public EventSound fallSound;
    private bool _silentFall;

    private Vector3 _basePos;
    private Quaternion _baseRot;
    private Vector3 _pivot;
    private float _angle;
    private float _velocity;
    private float _nextJolt;
    private bool _fallen;
    private Vector3[] _targetPos = { };
    private int _fallFrame = -1;
    private float _phase;

    private void Start()
    {
        _basePos = transform.position;
        _baseRot = transform.rotation;
        _pivot = Pivot();
        _angle = tilt;
        _phase = Random.value * period;
        _nextJolt = Time.time + Random.Range(joltInterval.x, joltInterval.y);
        _targetPos = new Vector3[breakTargets.Length];
        for (int i = 0; i < breakTargets.Length; i++)
            if (breakTargets[i]) _targetPos[i] = breakTargets[i].position;

        if (reposition && SaveManager.Instance.GetModule<WorldScope>().HasFlag(reposition, reposition.localKey))
        {
            _silentFall = true;
            Fall();
        }
    }

    private Vector3 Pivot()
    {
        var sum = Vector3.zero;
        int n = 0;
        foreach (var w in wires)
        {
            if (!w || !w.start) continue;
            sum += w.start.position;
            n++;
        }
        return n > 0 ? sum / n : transform.position + Vector3.up * 3f;
    }

    private void Update()
    {
        if (_fallen) return;
        if (_fallFrame >= 0)
        {
            if (Time.frameCount > _fallFrame) Fall();
            return;
        }
        if (body && body.simulated)
        {
            _fallFrame = Time.frameCount;
            return;
        }

        float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
        float target = tilt + Mathf.Sin((Time.time + _phase) * Mathf.PI * 2f / period) * amplitude;
        _velocity += ((target - _angle) * stiffness - _velocity * damping) * dt;
        _angle += _velocity * dt;

        if (Time.time >= _nextJolt)
        {
            _nextJolt = Time.time + Random.Range(joltInterval.x, joltInterval.y);
            float dir = Random.value < 0.5f ? -1f : 1f;
            _velocity += dir * jolt;
            if (joltSound && AudioManager.instance) AudioManager.instance.PlayEvent(joltSound, AudioParams.Default, transform);
            foreach (var w in wires)
                if (w && w.end) w.Kick(w.end.position, Vector2.right * (dir * wireKick), 1.2f);
        }

        var rot = Quaternion.Euler(0f, 0f, _angle);
        transform.SetPositionAndRotation(_pivot + rot * (_basePos - _pivot), rot * _baseRot);
    }

    public void Fall()
    {
        if (_fallen) return;
        _fallen = true;
        if (!_silentFall && fallSound && AudioManager.instance) AudioManager.instance.PlayEvent(fallSound, AudioParams.Default, transform);
        int hit = -1;
        for (int i = 0; i < breakTargets.Length; i++)
            if (!breakTargets[i] || !breakTargets[i].gameObject.activeInHierarchy)
            {
                hit = i;
                break;
            }

        foreach (var w in wires)
        {
            if (!w) continue;
            if (hit >= 0) w.BreakAt(_targetPos[hit]);
            else w.BreakFraction(Random.Range(breakRange.x, breakRange.y));
        }
    }
}
