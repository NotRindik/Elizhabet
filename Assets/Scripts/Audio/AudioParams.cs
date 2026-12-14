using System;
using UnityEngine.Audio;

public enum TimeScaleReaction
{
    Default,
    Follow,
    Ignore
}

[Serializable]
public struct AudioParams
{
    public AudioMixerGroup mixer;
    public float volume;
    public float pitch;
    public bool loop;
    public TimeScaleReaction timeScale;

    public AudioParams(AudioMixerGroup mixer = null, float volume = 1f, float pitch = 1f, bool loop = false, TimeScaleReaction timeScale = TimeScaleReaction.Default)
    {
        this.mixer = mixer;
        this.volume = volume;
        this.pitch = pitch;
        this.loop = loop;
        this.timeScale = timeScale;
    }

    public static AudioParams Default => new AudioParams(volume: 1f);

    public AudioParams With(TimeScaleReaction reaction)
    {
        var p = this;
        p.timeScale = reaction;
        return p;
    }
}
