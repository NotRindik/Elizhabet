using System;
using System.Linq;
using Systems;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public class WorldCommands : IDisposable
{
    private const string EnemyLayer = "Enemy";

    private IDisposable _music;

    [DevCommand("goto", "Load a level, optionally at one of its exits", Group = "World", Closes = true)]
    private string Goto([Levels] string level, [Exits] string exit = "")
    {
        _ = Dev.Player;
        SceneLoader.Load(LocationCatalog.Load().Find(level), exit);
        return $"Loading {level} {exit}";
    }

    [DevCommand("spawn_enemy", "Put an enemy into the world", Group = "World")]
    private string SpawnEnemy([Enemies] string enemy, [Places] string place = "mouse", int count = 1)
    {
        var position = PlacesAttribute.Find(place);
        var prefab = Resources.LoadAll<GameObject>(EnemiesAttribute.Path).First(e => e.name == enemy && e.GetComponent<AbstractEntity>());
        for (int i = 0; i < count; i++)
        {
            var instance = Object.Instantiate(prefab, position, Quaternion.identity);
            if (instance.TryGetComponent(out EnemyRespawn respawn))
                respawn.SetNotSave(true);
            SceneManager.MoveGameObjectToScene(instance, SceneLoader.SceneFlow.CurrentScene);
        }
        return $"{enemy} x{count} at {position}";
    }

    [DevCommand("kill_enemies", "Kill every enemy of the level", Group = "World")]
    private string KillEnemies()
    {
        int layer = LayerMask.NameToLayer(EnemyLayer);
        int killed = 0;
        foreach (var entity in Object.FindObjectsByType<AbstractEntity>(FindObjectsSortMode.None))
        {
            if (entity is Item || !entity.GetComponentsInChildren<Transform>().Any(t => t.gameObject.layer == layer)) continue;
            var health = entity.GetControllerComponent<HealthComponent>();
            var system = entity.GetControllerSystem<HealthSystem>();
            if (health == null || system == null || health.IsDie) continue;
            system.TakeHit(new HitInfo { Target = entity, finalDmg = health.currHealth, dontPlayHitAnim = true });
            killed++;
        }
        return $"Killed {killed}";
    }

    [DevCommand("time", "Speed of the game, 1 is normal", Group = "World")]
    private string SetTime(float speed = 1)
    {
        if (speed < 0 || speed > 10)
            throw new DevCommandException("The speed is from 0 to 10");
        TimeManager.SetDebugScale(speed);
        return $"Speed x{speed:0.##}";
    }

    [DevCommand("music", "Play a music event over the level music, without a name return the level music", Group = "World")]
    private string Music([MusicEvents] string theme = "")
    {
        _music?.Dispose();
        _music = null;
        if (theme == "") return "Level music";
        if (!LocationMusic.Instance)
            throw new DevCommandException("There is no LocationMusic here");
        _music = LocationMusic.Instance.Override(Resources.LoadAll<EventSound>(MusicEventsAttribute.Path).First(e => e.name == theme));
        return $"Playing {theme}";
    }

    [DevCommand("dialogue", "Start a dialogue", Group = "World", Closes = true)]
    private string Dialogue([Dialogues] string dialogue)
    {
        var system = DIALOGUE.DialogueSystem.instance;
        var service = system ? system.GetComponent<DialogueService>() : null;
        var asset = Resources.LoadAll<TextAsset>(DialoguesAttribute.Path).First(d => d.name == dialogue);
        if (!service || !service.Play(asset))
            throw new DevCommandException("A dialogue is already running");
        return dialogue;
    }

    public void Dispose()
    {
        _music?.Dispose();
        TimeManager.SetDebugScale(1);
    }
}
