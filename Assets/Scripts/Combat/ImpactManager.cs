using Controllers;
using Systems;
using UnityEngine;

public class ImpactManager : MonoBehaviour
{
    [SerializeField] private float playerKnockback = 10f;
    [SerializeField] private float playerKnockbackUp = 4f;

    private void OnEnable()
    {
        EventBus.OnDamageApplied += OnDamagedApplied;
    }
    private void OnDisable()
    {
        EventBus.OnDamageApplied -= OnDamagedApplied;
    }
    
    public void OnDamagedApplied(HitInfo hitInfo)
    {
        if (hitInfo.Attacker == null || hitInfo.Target is not PlayerController player)
            return;

        float side = Mathf.Sign(player.transform.position.x - hitInfo.Attacker.transform.position.x);
        player.Knockback(new Vector2(side * playerKnockback, playerKnockbackUp));
    }
}

