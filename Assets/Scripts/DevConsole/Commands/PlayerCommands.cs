using System.Linq;
using Systems;
using UnityEngine;

public static class PlayerCommands
{
    [DevCommand("god", "No damage to the player", Group = "Player")]
    private static string God(bool? on = null) => $"God {Dev.OnOff(Dev.Switch<DevGod>(Dev.Player.gameObject, on))}";

    [DevCommand("noclip", "Fly through walls, Shift is faster", Group = "Player", Closes = true)]
    private static string Noclip(bool? on = null) => $"Noclip {Dev.OnOff(Dev.Switch<DevNoclip>(Dev.Player.gameObject, on))}";

    [DevCommand("tp", "Move the player to a point of this level", Group = "Player")]
    private static string Teleport([Places] string place = "mouse")
    {
        var player = Dev.Player;
        var position = PlacesAttribute.Find(place);
        player.transform.position = position;
        player.baseFields.rb.linearVelocity = Vector2.zero;
        return $"Player at {position}";
    }

    [DevCommand("heal", "Heal the player, fully without a number", Group = "Player")]
    private static string Heal(float amount = 0)
    {
        var health = Dev.Player.GetControllerSystem<HealthSystem>();
        if (amount > 0) health.Heal(amount);
        else health.HealToMax();
        return Health();
    }

    [DevCommand("damage", "Hit the player", Group = "Player", Alias = "damagePlayer")]
    private static string Damage(float amount)
    {
        var player = Dev.Player;
        var health = player.GetControllerSystem<HealthSystem>();
        if (!health.IsActive)
            throw new DevCommandException("The player is still invulnerable after the last hit");
        health.TakeHit(new HitInfo { Target = player, finalDmg = amount, dontPlayHitAnim = true });
        return Health();
    }

    [DevCommand("kill", "Kill the player", Group = "Player", Alias = "killPlayer")]
    private static void Kill() => Dev.Player.GetControllerSystem<HealthSystem>().SetHealth(0);

    [DevCommand("where", "Show the level and the position of the player", Group = "Player")]
    private static string Where() => $"{SceneLoader.SceneFlow.CurrentScene.name}  {(Vector2)Dev.Player.transform.position}  {Health()}";

    [DevCommand("ability", "Give or take an ability", Group = "Player")]
    private static string Ability(AbilityType ability, bool on = true)
    {
        var abilities = Dev.Player.abilitieContainer;
        if (on && !abilities.Raw.Contains(ability)) abilities.Add(ability);
        while (!on && abilities.Raw.Contains(ability)) abilities.Remove(ability);
        return Abilities();
    }

    [DevCommand("abilities", "Give or take every ability, without a value list them", Group = "Player")]
    private static string AllAbilities(bool? on = null)
    {
        if (on != null)
            foreach (AbilityType ability in System.Enum.GetValues(typeof(AbilityType)))
                Ability(ability, on.Value);
        return Abilities();
    }

    private static string Abilities()
    {
        var open = Dev.Player.abilitieContainer.Raw;
        return open.Count == 0 ? "No abilities" : "Abilities: " + string.Join(", ", open);
    }

    private static string Health()
    {
        var health = Dev.Player.GetControllerComponent<HealthComponent>();
        return $"Health {health.currHealth:0.#}/{health.maxHealth:0.#}";
    }
}
