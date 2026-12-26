using System.Collections.Generic;
using Controllers;
using Systems;
using UnityEngine;

public class ExtraRespawnWrapper : MonoBehaviour
{
    public DamageComponent dmg;
    public bool hitReaction = true;
    public Vector2 knockback = new Vector2(5f, 6f);
    public float respawnDelay = 0.35f;
    public bool killEnemies = true;

    private Collider2D _collider;
    private ContactFilter2D _enemyFilter;
    private readonly List<Collider2D> _enemies = new();

    private void Awake()
    {
        _collider = GetComponent<Collider2D>();
        _enemyFilter = new ContactFilter2D { useLayerMask = true, layerMask = LayerMask.GetMask("Enemy") };
    }

    private void FixedUpdate()
    {
        if (!killEnemies || !_collider)
            return;

        int count = _collider.Overlap(_enemyFilter, _enemies);
        for (int i = 0; i < count; i++)
            Kill(_enemies[i]);
    }

    private void Kill(Collider2D other)
    {
        var entity = other.GetComponentInParent<AbstractEntity>();
        var health = entity ? entity.GetControllerComponent<HealthComponent>() : null;
        if (health == null || health.IsDie)
            return;

        entity.GetControllerSystem<HealthSystem>()?.TakeHit(new HitInfo
        {
            Target = entity,
            hitPosition = _collider.ClosestPoint(other.bounds.center),
            finalDmg = health.currHealth
        });
    }

    private void OnCollisionStay2D(Collision2D other) => Retry(other.rigidbody);

    private void OnTriggerStay2D(Collider2D other)
    {
        if (_collider && _collider.isTrigger && !other.isTrigger)
            Retry(other.attachedRigidbody);
    }

    private void Retry(Rigidbody2D body)
    {
        if (body && body.TryGetComponent<PlayerController>(out _))
            StartRespawn();
    }

    public void StartRespawn()
    {
        var manager = ContextManager.Instance.extraSpawnManager;
        if (hitReaction && _collider)
            manager.StartRespawn(dmg, BuildHit(manager.Player));
        else
            manager.StartRespawn(dmg);
    }

    private HazardHit BuildHit(PlayerController player)
    {
        Vector2 center = player.transform.position;
        Vector2 point = _collider.ClosestPoint(center);
        Vector2 away = center - point;

        float speed = player.baseFields.rb.linearVelocityX;
        float side = Mathf.Abs(away.x) > 0.05f ? Mathf.Sign(away.x)
            : Mathf.Abs(speed) > 0.1f ? -Mathf.Sign(speed)
            : -player.transform.FacingSign();
        bool fromAbove = away.y < -Mathf.Abs(away.x);

        return new HazardHit
        {
            point = point,
            knockback = new Vector2(side * knockback.x, fromAbove ? 0f : knockback.y),
            delay = respawnDelay
        };
    }
}
