using System;
using UnityEngine;
using UnityEngine.Rendering;

public enum LocationThemeMode
{
    Inherit,
    Own,
    None
}

[Serializable]
public class LocationSetting
{
    public LocationThemeMode mode;
    [Min(0f)] public float fade = 4f;

    public static T Resolve<T>(T own, T inherited) where T : LocationSetting => own.mode switch
    {
        LocationThemeMode.Own => own,
        LocationThemeMode.Inherit => inherited,
        _ => null
    };
}

[Serializable]
public class LocationTheme : LocationSetting
{
    public EventSound sound;
    [Range(0f, 1f)] public float volume = 1f;
    [Min(0f)] public float fadeOut = 8f;
}

[Serializable]
public class LocationReverb : LocationSetting
{
    public AudioReverbPreset preset = AudioReverbPreset.Off;
    [Range(0f, 1f)] public float amount = 0.5f;

    public LocationReverb()
    {
        fade = 1f;
    }
}

[Serializable]
public class LocationLook : LocationSetting
{
    public VolumeProfile profile;

    public LocationLook()
    {
        fade = 1.5f;
    }
}
