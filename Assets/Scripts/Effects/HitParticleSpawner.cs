using System;
using System.Collections.Generic;
using Controllers;
using Systems;
using UnityEngine;

public class HitParticleSpawner : MonoBehaviour
{
    [Serializable]
    public class Rule
    {
        public string note;
        public ObjectAudioMaterial target;
        public ObjectAudioMaterial attacker;
        public ParticleSystem prefab;
        [Min(0.1f)] public float scale = 1f;

        public bool Matches(ObjectAudioMaterial targetMat, ObjectAudioMaterial attackerMat) =>
            target == targetMat && (attacker == null || attacker == attackerMat);
    }

    [Tooltip("Первое подходящее правило по материалу цели (и оружия, если задан). Сверху вниз.")]
    public List<Rule> rules = new();
    public ParticleSystem fallback;

    [Header("Extra")]
    public ParticleSystem crit;
    public ParticleSystem kill;
    public bool onlyFromPlayer;

    [Header("Direction")]
    [Tooltip("Частицы летят по направлению удара (от атакующего)")]
    public bool alongAttack = true;

    [Header("Pool")]
    [Min(1)] public int maxPerPrefab = 24;
    [Min(0)] public int prewarm = 4;

    private ParticlePool _pool;

    private void Awake()
    {
        _pool = new ParticlePool(transform, maxPerPrefab);
        foreach (var rule in rules)
            _pool.Prewarm(rule.prefab, prewarm);
        _pool.Prewarm(fallback, prewarm);
        _pool.Prewarm(crit, prewarm);
        _pool.Prewarm(kill, prewarm);
    }

    private void OnEnable() => EventBus.OnDamageApplied += OnDamageApplied;

    private void OnDisable() => EventBus.OnDamageApplied -= OnDamageApplied;

    private void OnDestroy() => _pool?.Clear();

    private void OnDamageApplied(HitInfo hit)
    {
        if (hit.Target == null || hit.Target.mono == null)
            return;
        if (onlyFromPlayer && !FromPlayer(hit))
            return;

        Vector2 pos = hit.GetHitPos();
        var rotation = Quaternion.Euler(0f, 0f, Angle(hit, pos));

        var rule = Find(hit.TargetMaterial, hit.AttackerMaterial);
        bool prop = HitTarget.IsProp(hit);
        var prefab = rule != null ? rule.prefab : prop ? null : fallback;
        float scale = rule != null ? rule.scale : 1f;
        _pool.Spawn(prefab, pos, rotation, scale);

        if (prop)
            return;

        var health = hit.Target.GetControllerComponent<HealthComponent>();
        if (health != null && health.currHealth <= 0f)
            _pool.Spawn(kill, pos, rotation);
        else if (hit.IsCrit)
            _pool.Spawn(crit, pos, rotation);
    }

    public Rule Find(ObjectAudioMaterial targetMat, ObjectAudioMaterial attackerMat)
    {
        if (targetMat == null)
            return null;
        foreach (var rule in rules)
            if (rule.prefab && rule.Matches(targetMat, attackerMat))
                return rule;
        return null;
    }

    private float Angle(in HitInfo hit, Vector2 pos)
    {
        if (!alongAttack)
            return 90f;
        Vector2 dir = hit.AttackVelocity;
        if (dir.sqrMagnitude < 0.0001f && hit.Attacker != null && hit.Attacker.mono)
            dir = pos - (Vector2)hit.Attacker.mono.transform.position;
        if (dir.sqrMagnitude < 0.0001f)
            return 90f;
        return Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
    }

    private static bool FromPlayer(in HitInfo info)
    {
        if (info.Attacker is PlayerController)
            return true;
        return info.Attacker is Item item && item.itemComponent.currentOwner is PlayerController;
    }
}
