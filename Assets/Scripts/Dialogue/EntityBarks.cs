using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

[Serializable]
public class EntityBark
{
    public string key;
    [Range(0f, 1f)] public float chance = 1f;
    [Min(0f)] public float cooldown;
    public int priority;
    public bool alwaysFirstTime;

    [NonSerialized] public float NextTime;
    [NonSerialized] public bool Played;
}

[DisallowMultipleComponent]
[RequireComponent(typeof(DialogueSpeaker))]
public class EntityBarks : MonoBehaviour
{
    [SerializeField] private TextAsset dialogue;
    [SerializeField, Min(0f)] private float radius = 14f;
    [SerializeField] private List<EntityBark> barks = new()
    {
        new EntityBark { key = EntitySoundKeys.Hurt, chance = 0.35f, cooldown = 2.5f, priority = 1, alwaysFirstTime = true },
        new EntityBark { key = EntitySoundKeys.Death, priority = 2 }
    };

    private AbstractEntity _entity;
    private DialogueSpeaker _speaker;
    private DialogueService _service;
    private EntityBark _current;

    private DialogueService Service
    {
        get
        {
            if (!_service && App.Instance) _service = App.Instance.GetService<DialogueService>();
            return _service;
        }
    }

    private void Awake()
    {
        _entity = GetComponent<AbstractEntity>();
        _speaker = GetComponent<DialogueSpeaker>();
    }

    private void OnEnable()
    {
        foreach (var bark in barks)
        {
            bark.NextTime = 0f;
            bark.Played = false;
        }

        if (_entity) _entity.SoundRequested += Bark;
    }

    private void OnDisable()
    {
        if (_entity) _entity.SoundRequested -= Bark;
        if (_current != null && _service) _service.StopAmbient(_speaker);
        _current = null;
    }

    private void Bark(string key)
    {
        var bark = barks.Find(b => b.key == key);
        if (bark == null || !dialogue || !CanPlay(bark) || !PlayerInRange() || !Service) return;

        Service.StopAmbient(_speaker);

        bool isDeath = key == EntitySoundKeys.Death;
        var source = isDeath ? _speaker.CreateEcho() : _speaker;
        _current = bark;

        bool started = Service.PlayAmbient(dialogue, source, () =>
        {
            if (_current == bark) _current = null;
            if (isDeath && source) Destroy(source.gameObject);
        }, key);

        if (!started)
        {
            _current = null;
            if (isDeath && source) Destroy(source.gameObject);
            return;
        }

        bark.Played = true;
        bark.NextTime = Time.time + bark.cooldown;
    }

    private bool CanPlay(EntityBark bark)
    {
        if (_current != null && _current.priority >= bark.priority) return false;
        if (bark.alwaysFirstTime && !bark.Played) return true;
        return Time.time >= bark.NextTime && Random.value <= bark.chance;
    }

    private bool PlayerInRange()
    {
        var context = ContextManager.Instance;
        if (context == null || context.player == null) return false;
        return (context.player.transform.position - transform.position).sqrMagnitude <= radius * radius;
    }
}
