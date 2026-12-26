using Systems;
using UnityEngine;

public enum HitTargetKind
{
    Prop,
    Obstacle,
    Enemy,
    Player
}

public static class HitTarget
{
    public static HitTargetKind Kind(AbstractEntity target)
    {
        if (target == null)
            return HitTargetKind.Prop;
        int layer = target.gameObject.layer;
        if (layer == LayerMask.NameToLayer("Player"))
            return HitTargetKind.Player;
        if (layer == LayerMask.NameToLayer("Enemy"))
            return HitTargetKind.Enemy;
        return BlocksPlayer(target) ? HitTargetKind.Obstacle : HitTargetKind.Prop;
    }

    public static bool IsProp(in HitInfo info) => Kind(info.Target) == HitTargetKind.Prop;

    public static bool IsAlive(AbstractEntity target)
    {
        var system = target.GetControllerSystem<HealthSystem>();
        if (system == null || !system.IsActive)
            return false;
        var health = target.GetControllerComponent<HealthComponent>();
        return health != null && health.currHealth > 0f;
    }

    private static bool BlocksPlayer(AbstractEntity target)
    {
        int player = LayerMask.NameToLayer("Player");
        foreach (var part in target.GetComponentsInChildren<Collider2D>())
        {
            if (part.isTrigger || part.usedByEffector)
                continue;
            int bit = 1 << player;
            bool collides = (part.includeLayers.value & bit) != 0
                            || !Physics2D.GetIgnoreLayerCollision(part.gameObject.layer, player) && (part.excludeLayers.value & bit) == 0;
            if (collides)
                return true;
        }
        return false;
    }
}
