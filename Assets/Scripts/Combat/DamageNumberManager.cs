using Controllers;
using DG.Tweening;
using Systems;
using UnityEngine;
using Random = UnityEngine.Random;

public class DamageNumberManager : MonoBehaviour
{
    private const string Font = "monogram-extended Bitmap";

    public void OnEnable()
    {
        EventBus.OnDamageApplied += OnDamage;
    }

    public void OnDisable()
    {
        EventBus.OnDamageApplied -= OnDamage;
    }

    private static void OnDamage(HitInfo who)
    {
        if (HitTarget.Kind(who.Target) is HitTargetKind.Player or HitTargetKind.Prop)
            return;

        var number = WorldUIManager.Instance.Spawn("text", who.GetHitPos(), Text(who));
        Style(number, who).Play().SetFont(Font);

        if (who.Attacker is PlayerController player && SoundKey(who) is { } key)
            player.PlaySound(key);
    }

    private static string Text(in HitInfo who)
    {
        string damage = who.finalDmg.ToString("0.#");
        if (who.IsCrit)
            return $"<color=yellow>{damage}!";
        return who.Effectiveness switch
        {
            HitEffectiveness.Resisted => $"<color=lightblue>{damage}",
            HitEffectiveness.Weak => $"<color=grey>{damage}",
            HitEffectiveness.Strong => $"<color=orange>{damage}",
            _ => damage
        };
    }

    private static string SoundKey(in HitInfo who)
    {
        if (who.IsCrit)
            return EntitySoundKeys.HitCrit;
        return who.Effectiveness switch
        {
            HitEffectiveness.Resisted or HitEffectiveness.Weak => EntitySoundKeys.HitWeak,
            HitEffectiveness.Strong => EntitySoundKeys.HitStrong,
            _ => null
        };
    }

    private static WorldUITween Style(WorldUITween number, in HitInfo who)
    {
        if (who.IsCrit)
            return Crit(number);
        return who.Effectiveness switch
        {
            HitEffectiveness.Resisted => Resisted(number),
            HitEffectiveness.Weak => Weak(number),
            HitEffectiveness.Strong => Strong(number),
            _ => Normal(number)
        };
    }

    private static WorldUITween Resisted(WorldUITween number) => number
        .RandomX(8)
        .RandomMove(-6, 6, -22, -14, Ease.InQuad)
        .Scale(0.9f, 0.7f)
        .WithShake(4, 0.12f)
        .FadeIn(0.04f)
        .FadeOut(0.2f)
        .Duration(0.45f);

    private static WorldUITween Weak(WorldUITween number) => number
        .RandomX(10)
        .RandomRotate(5)
        .RandomMove(-15, 15, -30, -18, Ease.InQuad)
        .Scale(1.2f, 0.9f)
        .FadeIn(0.05f)
        .FadeOut(0.25f)
        .Duration(0.5f);

    private static WorldUITween Normal(WorldUITween number) => number
        .FromBelow(8)
        .RandomX(12)
        .RandomRotate(5)
        .RandomMove(-15, 15, 40, 65, Ease.OutQuad)
        .Scale(0.75f, 1.5f)
        .PopEffect(1.15f, 0.08f)
        .FadeIn(0.06f)
        .FadeOut(0.25f)
        .Duration(0.5f);

    private static WorldUITween Strong(WorldUITween number) => number
        .FromBelow(12)
        .RandomX(12)
        .RandomRotate(8)
        .RandomMove(-25, 25, 65, 95, Ease.OutBack)
        .Scale(0.6f, 2.2f)
        .PopEffect(1.25f, 0.1f)
        .FadeIn(0.05f)
        .FadeOut(0.3f)
        .Duration(0.75f);

    private static WorldUITween Crit(WorldUITween number) => number
        .FromBelow(15)
        .RandomX(12)
        .RandomRotate(12)
        .Rotate(Random.Range(-8f, 8f), Random.Range(-25f, 25f))
        .RandomMove(-35, 35, 90, 130, Ease.OutBack)
        .Scale(0.45f, 3)
        .PopEffect(1.15f, 0.08f)
        .WithShake(12, 0.18f)
        .FadeIn(0.04f)
        .FadeOut(0.35f)
        .Duration(1);
}
