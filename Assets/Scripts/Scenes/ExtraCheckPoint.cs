using Controllers;
using System;
using System.Collections;
using System.Collections.Generic;
using Systems;
using UnityEngine;

public class ExtraCheckPoint : MonoBehaviour
{
    public void SetActiveCheckPoint() => ContextManager.Instance.extraSpawnManager.SetActiveCheckPoint(this);
    private void Start()
    {
        ContextManager.Instance.extraSpawnManager.AddPoint(this);   
    }
}


public struct HazardHit
{
    public Vector2 point;
    public Vector2 knockback;
    public float delay;
}

public class ExtraSpawnManager : IDisposable
{
    public List<ExtraCheckPoint> points = new();
    public ExtraCheckPoint currPoint;

    public PlayerController Player => ContextManager.Instance.player;

    public bool isRespawning;

    private const float UnlockDelay = 0.5f;

    public void Dispose()
    {
        points = null;
    }

    public void SetActiveCheckPoint(ExtraCheckPoint point)
    {
        currPoint = point;  
    }


    public void AddPoint(ExtraCheckPoint point) => points.Add(point);


    public void StartRespawn(DamageComponent dmg, HazardHit? hazard = null)
    {
        if (isRespawning || Player.healthComponent.IsDie)
            return;
        App.Instance.StartCoroutine(RespawnProcess(dmg, hazard));
    }

    public IEnumerator RespawnProcess(DamageComponent dmg, HazardHit? hazard = null)
    {
        isRespawning = true;
        var hp = Player.GetControllerSystem<HealthSystem>();

        if (hazard.HasValue)
        {
            ApplyDamage(hp, dmg, hazard.Value.point);
            Player.Knockback(hazard.Value.knockback);

            if (Player.healthComponent.IsDie)
            {
                isRespawning = false;
                yield break;
            }

            yield return new WaitForSeconds(hazard.Value.delay);
        }
        else
        {
            hp.IsActive = false;
        }

        Player.LockMovement(true);
        yield return TransitionEffect.Instance.BlendInCoroutine(0.3f);
        ExtraCheckPoint point = currPoint;
        if (!point) point = FindPoint();
        
        yield return new WaitForSeconds(0.6f);
        if (point)
        {
            var pointPos = point.transform.position;
            pointPos.z = Player.transform.position.z;
            Player.transform.position = pointPos;
        }

        if (hazard.HasValue)
        {
            Player.CancelHit();
            Player.baseFields.rb.linearVelocity = Vector2.zero;
            Player.GetControllerSystem<IFrameSystem>().Restart();
        }
        else
        {
            ApplyDamage(hp, dmg);
        }

        var blendOut = App.Instance.StartCoroutine(TransitionEffect.Instance.BlendOutCoroutine(1f));
        yield return new WaitForSecondsRealtime(UnlockDelay);
        Player.LockMovement(false);
        yield return blendOut;

        isRespawning = false;
    }

    private void ApplyDamage(HealthSystem hp, DamageComponent dmg, Vector2? point = null)
    {
        hp.IsActive = true;
        var hit = new HitInfo
        {
            Target = Player,
            hitPosition = point,
            dontPlayHitAnim = !point.HasValue
        };
        new EnemyDamage(dmg).ApplyDamage(hp, ref hit);
    }

    public ExtraCheckPoint FindPoint()
    {
        if (points == null || points.Count == 0)
            return null;

        Vector3 playerPos = Player.transform.position;

        ExtraCheckPoint closest = null;
        float closestDist = float.MaxValue;

        for (int i = 0; i < points.Count; i++)
        {
            ExtraCheckPoint point = points[i];

            float dist = (point.transform.position - playerPos).sqrMagnitude;

            if (dist < closestDist)
            {
                closestDist = dist;
                closest = point;
            }
        }

        return closest;
    }
}