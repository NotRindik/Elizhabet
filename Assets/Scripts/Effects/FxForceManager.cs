using System.Collections.Generic;
using Controllers;
using Systems;
using UnityEngine;

public class FxForceManager : MonoBehaviour
{
    private const int Max = 16;

    private static readonly int PosId = Shader.PropertyToID("_FxForcePos");
    private static readonly int DirId = Shader.PropertyToID("_FxForceDir");
    private static readonly int CountId = Shader.PropertyToID("_FxForceCount");

    [Header("Player")]
    public Vector2 playerCenter = new(0f, 0.8f);
    public float playerRadius = 1.1f;
    public float playerPush = 0.6f;
    public float playerPresence = 0.1f;
    public float playerFullSpeed = 12f;

    [Header("Wake")]
    public float wakeMinSpeed = 1.5f;
    public float wakeInterval = 0.08f;
    public float wakeRadius = 0.9f;
    public float wakeStrength = 0.45f;
    public float wakeLife = 1.2f;

    [Header("Hits")]
    public float hitRadius = 2.2f;
    public float hitStrength = 1.2f;
    public float hitLife = 0.6f;
    public float finisherScale = 1.6f;

    [Header("Swing")]
    public float swingReach = 0.9f;
    public float swingRadius = 1.6f;
    public float swingStrength = 0.8f;
    public float swingLife = 0.45f;

    [Header("Particles")]
    public float particleForce = 14f;

    private struct Force
    {
        public Vector2 pos;
        public Vector2 dir;
        public float radius;
        public float strength;
        public float radial;
        public float swirl;
        public float grow;
        public float age;
        public float life;

        public float Envelope => Mathf.Clamp01(age / 0.05f) * Sq(1f - Mathf.Clamp01(age / life));
        public float Radius => radius * (1f + grow * Mathf.Clamp01(age / life));
    }

    private readonly List<Force> _forces = new();
    private readonly Vector4[] _pos = new Vector4[Max];
    private readonly Vector4[] _dir = new Vector4[Max];
    private readonly List<ParticleSystem> _receivers = new();
    private ParticleSystem.Particle[] _particles = new ParticleSystem.Particle[256];

    private PlayerController _player;
    private Rigidbody2D _playerRb;
    private float _wakeTimer;
    private int _count;

    private static float Sq(float v) => v * v;

    public void Impulse(Vector2 pos, Vector2 dir, float radius, float strength, float life, float radial = 1f, float swirl = 0f, float grow = 0.5f)
    {
        if (_forces.Count >= Max - 1)
            RemoveWeakest();
        _forces.Add(new Force
        {
            pos = pos,
            dir = dir,
            radius = radius,
            strength = strength,
            radial = radial,
            swirl = swirl,
            grow = grow,
            life = Mathf.Max(life, 0.06f)
        });
    }

    public Vector2 Sample(Vector2 point) => Accel(point, _count);

    public void AddReceiver(ParticleSystem ps)
    {
        if (ps && !_receivers.Contains(ps))
            _receivers.Add(ps);
    }

    public void RemoveReceiver(ParticleSystem ps) => _receivers.Remove(ps);

    public void Swing(Vector2 ownerPos, float facing, bool finisher)
    {
        float scale = finisher ? finisherScale : 1f;
        Vector2 pos = ownerPos + playerCenter + new Vector2(facing * swingReach, 0f);
        Impulse(pos, new Vector2(facing, 0f), swingRadius * scale, swingStrength * scale, swingLife, 0.6f, -facing * 0.5f);
    }

    private void OnEnable()
    {
        EventBus.OnDamageApplied += OnDamage;
        Register();
    }

    private void Start() => Register();

    private void OnDisable()
    {
        EventBus.OnDamageApplied -= OnDamage;
        if (ContextManager.Instance && ContextManager.Instance.FxForces == this)
            ContextManager.Instance.RegisterFxForces(null);
        _forces.Clear();
        _count = 0;
        Shader.SetGlobalFloat(CountId, 0f);
    }

    private void Register()
    {
        if (ContextManager.Instance)
            ContextManager.Instance.RegisterFxForces(this);
    }

    private void OnDamage(HitInfo hit)
    {
        Vector2 pos = hit.GetHitPos();
        Vector2 dir = hit.AttackVelocity;
        if (dir.sqrMagnitude < 0.0001f && hit.Attacker != null && hit.Target != null)
            dir = new Vector2(Mathf.Sign(hit.Target.transform.position.x - hit.Attacker.transform.position.x), 0f);
        dir = dir.normalized;
        float scale = hit.IsFinisher ? finisherScale : 1f;
        Impulse(pos, dir * 0.7f, hitRadius * scale, hitStrength * scale, hitLife, 1f, 0f, 0.8f);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        for (int i = _forces.Count - 1; i >= 0; i--)
        {
            var f = _forces[i];
            f.age += dt;
            if (f.age >= f.life)
            {
                _forces.RemoveAt(i);
                continue;
            }
            _forces[i] = f;
        }

        BindPlayer();
        UpdateWake(dt);
    }

    private void BindPlayer()
    {
        var player = ContextManager.Instance ? ContextManager.Instance.player : null;
        if (player == _player)
            return;
        _player = player;
        _playerRb = player ? player.GetControllerComponent<ControllersBaseFields>()?.rb : null;
    }

    private Vector2 PlayerVelocity => _playerRb ? _playerRb.linearVelocity : Vector2.zero;

    private void UpdateWake(float dt)
    {
        if (!_player)
            return;
        Vector2 vel = PlayerVelocity;
        float speed = vel.magnitude;
        if (speed < wakeMinSpeed)
        {
            _wakeTimer = 0f;
            return;
        }
        _wakeTimer += dt;
        if (_wakeTimer < wakeInterval)
            return;
        _wakeTimer = 0f;
        float k = Mathf.Clamp01(speed / playerFullSpeed);
        Impulse((Vector2)_player.transform.position + playerCenter, vel / speed * 0.5f, wakeRadius, wakeStrength * k, wakeLife, 0.7f, 0f, 0.3f);
    }

    private void LateUpdate()
    {
        int count = 0;

        if (_player)
        {
            Vector2 vel = PlayerVelocity;
            float k = Mathf.Clamp01(vel.magnitude / playerFullSpeed);
            Vector2 dir = vel.sqrMagnitude > 0.0001f ? vel.normalized * playerPush : Vector2.zero;
            Vector2 pos = (Vector2)_player.transform.position + playerCenter;
            Write(count++, pos, dir, playerRadius, Mathf.Max(playerPresence, k), playerPush * 0.6f, 0f);
        }

        for (int i = 0; i < _forces.Count && count < Max; i++)
        {
            var f = _forces[i];
            Write(count++, f.pos, f.dir, f.Radius, f.strength * f.Envelope, f.radial, f.swirl);
        }

        for (int i = count; i < Max; i++)
        {
            _pos[i] = Vector4.zero;
            _dir[i] = Vector4.zero;
        }

        Shader.SetGlobalVectorArray(PosId, _pos);
        Shader.SetGlobalVectorArray(DirId, _dir);
        Shader.SetGlobalFloat(CountId, count);

        _count = count;
        PushParticles(count, Time.deltaTime);
    }

    private void Write(int i, Vector2 pos, Vector2 dir, float radius, float strength, float radial, float swirl)
    {
        _pos[i] = new Vector4(pos.x, pos.y, radius, strength);
        _dir[i] = new Vector4(dir.x, dir.y, radial, swirl);
    }

    private void PushParticles(int count, float dt)
    {
        if (count == 0 || dt <= 0f)
            return;
        for (int r = _receivers.Count - 1; r >= 0; r--)
        {
            var ps = _receivers[r];
            if (!ps)
            {
                _receivers.RemoveAt(r);
                continue;
            }
            int n = ps.particleCount;
            if (n == 0)
                continue;
            if (_particles.Length < n)
                _particles = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(n)];
            n = ps.GetParticles(_particles, n);
            bool local = ps.main.simulationSpace == ParticleSystemSimulationSpace.Local;
            var tr = ps.transform;
            bool changed = false;
            for (int i = 0; i < n; i++)
            {
                Vector3 pos = local ? tr.TransformPoint(_particles[i].position) : _particles[i].position;
                Vector2 accel = Accel(pos, count);
                if (accel.sqrMagnitude < 1e-6f)
                    continue;
                Vector3 dv = (Vector3)(accel * (particleForce * dt));
                _particles[i].velocity += local ? tr.InverseTransformVector(dv) : dv;
                changed = true;
            }
            if (changed)
                ps.SetParticles(_particles, n);
        }
    }

    private Vector2 Accel(Vector2 p, int count)
    {
        Vector2 sum = Vector2.zero;
        for (int i = 0; i < count; i++)
        {
            Vector4 f = _pos[i];
            Vector4 d = _dir[i];
            Vector2 delta = p - new Vector2(f.x, f.y);
            float dist = delta.magnitude;
            float k = Mathf.Clamp01(1f - dist / Mathf.Max(f.z, 1e-4f));
            if (k <= 0f)
                continue;
            k = k * k * (3f - 2f * k);
            float w = k * f.w;
            Vector2 n = dist > 1e-4f ? delta / dist : Vector2.zero;
            sum += w * (n * d.z + new Vector2(d.x, d.y) + new Vector2(-n.y, n.x) * d.w);
        }
        return sum;
    }

    private void RemoveWeakest()
    {
        int weakest = 0;
        float min = float.MaxValue;
        for (int i = 0; i < _forces.Count; i++)
        {
            float s = _forces[i].strength * _forces[i].Envelope;
            if (s < min)
            {
                min = s;
                weakest = i;
            }
        }
        _forces.RemoveAt(weakest);
    }
}
