using System;
using Controllers;
using Systems;
using UnityEngine;

public class HitStopManager : MonoBehaviour
{
    [Serializable]
    public struct Punch
    {
        public float duration;
        [Range(0f, 1f)] public float slowdown;
        public float recover;
        public ShakeData shake;
        public float shakeTime;
        public float rumbleLow, rumbleHigh, rumbleTime;
        [Range(0f, 0.5f)] public float zoom;
        public float zoomIn, zoomHold, zoomOut;
    }

    [Header("Player takes hit")]
    public Punch playerHit = new Punch { duration = 0.3f, slowdown = 0.1f, recover = 0.1f };

    [Header("Player hits enemy")]
    public Punch hit = new Punch
    {
        duration = 0.06f, slowdown = 0.05f, recover = 0.04f
    };
    public Punch crit = new Punch
    {
        duration = 0.09f, slowdown = 0.03f, recover = 0.06f,
        shake = new ShakeData(2.5f, 2f), shakeTime = 0.25f,
        rumbleLow = 0.35f, rumbleHigh = 0.6f, rumbleTime = 0.14f,
        zoom = 0.025f, zoomIn = 0.03f, zoomHold = 0.06f, zoomOut = 0.2f
    };
    public Punch finisher = new Punch
    {
        duration = 0.12f, slowdown = 0.03f, recover = 0.1f,
        shake = new ShakeData(2.5f, 2.5f), shakeTime = 0.3f,
        rumbleLow = 0.45f, rumbleHigh = 0.7f, rumbleTime = 0.18f,
        zoom = 0.04f, zoomIn = 0.03f, zoomHold = 0.08f, zoomOut = 0.25f
    };
    public Punch kill = new Punch
    {
        duration = 0.14f, slowdown = 0.02f, recover = 0.12f,
        shake = new ShakeData(2.5f, 3f), shakeTime = 0.35f,
        rumbleLow = 0.5f, rumbleHigh = 0.8f, rumbleTime = 0.2f,
        zoom = 0.05f, zoomIn = 0.04f, zoomHold = 0.1f, zoomOut = 0.3f
    };

    private CameraZoomPunch _zoom;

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
        if (hitInfo.Target is PlayerController)
        {
            Play(playerHit);
            return;
        }

        if (!IsFromPlayer(hitInfo))
            return;

        if (HitTarget.IsProp(hitInfo))
            return;

        var health = hitInfo.Target != null ? hitInfo.Target.GetControllerComponent<HealthComponent>() : null;
        if (health != null && health.currHealth <= 0f)
            Play(kill);
        else if (hitInfo.IsFinisher)
            Play(finisher);
        else if (hitInfo.IsCrit)
            Play(crit);
        else
            Play(hit);
    }

    private static bool IsFromPlayer(in HitInfo info)
    {
        if (info.Attacker is PlayerController)
            return true;
        return info.Attacker is Item item && item.itemComponent.currentOwner is PlayerController;
    }

    private void Play(in Punch p)
    {
        if (p.zoom > 0f && PlayerCamShake.Instance)
        {
            if (!_zoom || _zoom.gameObject != PlayerCamShake.Instance.gameObject)
                _zoom = PlayerCamShake.Instance.GetComponent<CameraZoomPunch>();
            if (_zoom)
                _zoom.Punch(p.zoom, p.zoomIn, p.zoomHold, p.zoomOut);
        }
        if (p.duration > 0f)
            TimeManager.StartHitStop(p.duration, p.slowdown, p.recover);
        if (p.shakeTime > 0f && PlayerCamShake.Instance)
            PlayerCamShake.Instance.Shake(p.shake, p.shakeTime);
        if (p.rumbleTime > 0f)
            GamepadRumble.Pulse(p.rumbleLow, p.rumbleHigh, p.rumbleTime);
    }
}
