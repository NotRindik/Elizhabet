using System;
using AYellowpaper.SerializedCollections;
using Systems;
using UnityEngine;

[Serializable]
public class EntitySoundsComponent : IComponent
{
    public SerializedDictionary<string, EventSound> sounds = new();

    [NonSerialized] private ISoundDataProvider[] _providers;
    [NonSerialized] private Transform _providersOwner;

    public bool Has(string key) => sounds != null && sounds.TryGetValue(key, out var sound) && sound != null;

    public EventInstance Play(string key, Transform owner)
    {
        var inst = Create(key, owner);
        return inst.Start();
    }

    public EventInstance Create(string key, Transform owner)
    {
        if (sounds == null || string.IsNullOrEmpty(key) || !sounds.TryGetValue(key, out var sound) || sound == null)
            return default;
        if (AudioManager.instance == null)
            return default;
        var inst = AudioManager.instance.CreateEvent(sound);
        if (!inst.IsValid)
            return default;
        if (owner == null)
            return inst;
        inst.Follow(owner);
        if (_providersOwner != owner)
        {
            _providersOwner = owner;
            _providers = owner.GetComponents<ISoundDataProvider>();
        }
        for (int i = 0; i < _providers.Length; i++)
            if (_providers[i] != null)
                _providers[i].Provide(inst);
        return inst;
    }
}

public static class EntitySoundKeys
{
    public const string Hurt = "Hurt";
    public const string Death = "Death";
    public const string Heal = "Heal";
    public const string Jump = "Jump";
    public const string WallJump = "WallJump";
    public const string WallGrab = "WallGrab";
    public const string WallGlide = "WallGlide";
    public const string LedgeGrab = "LedgeGrab";
    public const string LedgeClimb = "LedgeClimb";
    public const string Dash = "Dash";
    public const string Slide = "Slide";
    public const string HookOut = "HookOut";
    public const string HookStuck = "HookStuck";
    public const string HookPulling = "HookPulling";
    public const string Pogo = "Pogo";
    public const string Lunge = "Lunge";
    public const string Swing = "Swing";
    public const string SwingFinisher = "SwingFinisher";
    public const string HitStrong = "HitStrong";
    public const string HitWeak = "HitWeak";
    public const string HitCrit = "HitCrit";
    public const string Pickup = "Pickup";
    public const string Drop = "Drop";
    public const string SwitchItem = "SwitchItem";
    public const string Lift = "Lift";
    public const string Place = "Place";
    public const string NoMana = "NoMana";
    public const string ManaBurn = "ManaBurn";
    public const string ManaBurnOut = "ManaBurnOut";
    public const string Attack = "Attack";
    public const string Alert = "Alert";
    public const string Idle = "Idle";
    public const string Open = "Open";
    public const string Close = "Close";
    public const string Save = "Save";
}
