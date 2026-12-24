using Systems;
using UnityEngine;

public class DevGod : MonoBehaviour
{
    private HealthComponent _health;

    private void OnEnable()
    {
        _health = GetComponent<AbstractEntity>().GetControllerComponent<HealthComponent>();
        _health.BeforeTakeHit += Ignore;
    }

    private void OnDisable() => _health.BeforeTakeHit -= Ignore;

    private static void Ignore(ref HitInfo hit)
    {
        hit.finalDmg = 0;
        hit.IsDodged = true;
    }
}
