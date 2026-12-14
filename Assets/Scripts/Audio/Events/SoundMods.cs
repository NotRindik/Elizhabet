using System;
using System.Collections.Generic;
using UnityEngine;

public struct SoundValues
{
    public const float NoLowPass = 22000f;
    public const float NoHighPass = 10f;

    public float volume;
    public float pitch;
    public float lowPass;
    public float highPass;
    public float pan;
    public float delay;

    public static SoundValues Identity => new()
    {
        volume = 1f,
        pitch = 1f,
        lowPass = NoLowPass,
        highPass = NoHighPass
    };
}

public struct ModContext
{
    public ISoundContext context;
    public float age;
    public float stopAge;
    public int seed;
    public float timeline;

    public bool Stopping => stopAge >= 0f;

    public float Random01(int salt)
    {
        unchecked
        {
            uint h = (uint)seed * 0x9E3779B1u ^ (uint)(salt + 1) * 0x85EBCA6Bu;
            h ^= h >> 16;
            h *= 0x7FEB352Du;
            h ^= h >> 15;
            h *= 0x846CA68Bu;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

    public float Value(string parameter)
    {
        if (string.IsNullOrEmpty(parameter))
            return timeline;
        return context?.GetParameter(parameter) ?? 0f;
    }

    public float Normalized(string parameter)
    {
        var sound = context?.Sound;
        if (sound == null)
            return 0f;
        var p = sound.FindParameter(parameter);
        if (p == null)
            return 0f;
        return p.Normalize(context.GetParameter(parameter));
    }

    public static void Apply(List<SoundMod> mods, ModContext c, ref SoundValues v, int salt)
    {
        if (mods == null)
            return;
        for (int i = 0; i < mods.Count; i++)
        {
            var m = mods[i];
            if (m == null || !m.enabled)
                continue;
            c.seed = unchecked(c.seed * 31 + salt * 977 + i);
            m.Apply(c, ref v);
        }
    }

    public static float Tail(List<SoundMod> mods)
    {
        float t = 0f;
        if (mods == null)
            return t;
        foreach (var m in mods)
            if (m != null && m.enabled)
                t = Mathf.Max(t, m.StopTail);
        return t;
    }
}

[Serializable]
public abstract class SoundMod
{
    public bool enabled = true;

    public virtual float StopTail => 0f;
    public virtual string Title => GetType().Name.Replace("Mod", "");
    public abstract void Apply(in ModContext c, ref SoundValues v);
}

[Serializable]
public class RandomPitchMod : SoundMod
{
    public Vector2 range = new(0.95f, 1.05f);
    public override string Title => "Случайный pitch";
    public override void Apply(in ModContext c, ref SoundValues v) => v.pitch *= Mathf.Lerp(range.x, range.y, c.Random01(1));
}

[Serializable]
public class RandomVolumeMod : SoundMod
{
    public Vector2 range = new(0.9f, 1f);
    public override string Title => "Случайная громкость";
    public override void Apply(in ModContext c, ref SoundValues v) => v.volume *= Mathf.Lerp(range.x, range.y, c.Random01(2));
}

[Serializable]
public class VolumeMod : SoundMod
{
    [Range(0f, 2f)] public float volume = 1f;
    public override string Title => "Громкость";
    public override void Apply(in ModContext c, ref SoundValues v) => v.volume *= volume;
}

[Serializable]
public class PitchMod : SoundMod
{
    public float pitch = 1f;
    public override string Title => "Pitch";
    public override void Apply(in ModContext c, ref SoundValues v) => v.pitch *= pitch;
}

[Serializable]
public class FadeMod : SoundMod
{
    [Min(0f)] public float fadeIn = 0.1f;
    [Min(0f)] public float fadeOut = 0.2f;

    public override string Title => "Fade in / out";
    public override float StopTail => fadeOut;

    public override void Apply(in ModContext c, ref SoundValues v)
    {
        if (fadeIn > 0f)
            v.volume *= Mathf.Clamp01(c.age / fadeIn);
        if (c.Stopping && fadeOut > 0f)
            v.volume *= 1f - Mathf.Clamp01(c.stopAge / fadeOut);
    }
}

[Serializable]
public class DelayMod : SoundMod
{
    public Vector2 range = new(0f, 0.1f);
    public override string Title => "Задержка";
    public override void Apply(in ModContext c, ref SoundValues v) => v.delay += Mathf.Max(0f, Mathf.Lerp(range.x, range.y, c.Random01(3)));
}

[Serializable]
public class LowPassMod : SoundMod
{
    [Range(10f, 22000f)] public float cutoff = 5000f;
    public override string Title => "Low-pass";
    public override void Apply(in ModContext c, ref SoundValues v) => v.lowPass = Mathf.Min(v.lowPass, cutoff);
}

[Serializable]
public class HighPassMod : SoundMod
{
    [Range(10f, 22000f)] public float cutoff = 200f;
    public override string Title => "High-pass";
    public override void Apply(in ModContext c, ref SoundValues v) => v.highPass = Mathf.Max(v.highPass, cutoff);
}

[Serializable]
public class PanMod : SoundMod
{
    [Range(-1f, 1f)] public float pan;
    public override string Title => "Панорама";
    public override void Apply(in ModContext c, ref SoundValues v) => v.pan = Mathf.Clamp(v.pan + pan, -1f, 1f);
}

public enum ModTarget
{
    Volume,
    Pitch,
    LowPass,
    HighPass,
    Pan
}

[Serializable]
public class ParameterCurveMod : SoundMod
{
    [AudioParameter] public string parameter;
    public ModTarget target;
    public float outMin;
    public float outMax = 1f;
    public AnimationCurve curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

    public override string Title => "Параметр → " + target;

    public override void Apply(in ModContext c, ref SoundValues v)
    {
        float y = Mathf.LerpUnclamped(outMin, outMax, curve.Evaluate(c.Normalized(parameter)));
        switch (target)
        {
            case ModTarget.Volume:
                v.volume *= Mathf.Max(0f, y);
                break;
            case ModTarget.Pitch:
                v.pitch *= y;
                break;
            case ModTarget.LowPass:
                v.lowPass = Mathf.Min(v.lowPass, Mathf.Clamp(y, 10f, SoundValues.NoLowPass));
                break;
            case ModTarget.HighPass:
                v.highPass = Mathf.Max(v.highPass, Mathf.Clamp(y, 10f, SoundValues.NoLowPass));
                break;
            case ModTarget.Pan:
                v.pan = Mathf.Clamp(v.pan + y, -1f, 1f);
                break;
        }
    }
}

public enum AutomationTarget
{
    Volume,
    Pitch,
    LowPass,
    HighPass,
    Pan
}

[Serializable]
public class AutomationMod : SoundMod
{
    [AudioParameter] public string parameter;
    public AutomationTarget target;
    public List<Vector2> points = new();

    public override string Title => "Автоматизация " + target + (string.IsNullOrEmpty(parameter) ? " (время)" : " · " + parameter);

    public static float MinOf(AutomationTarget t) => t switch
    {
        AutomationTarget.Volume => -60f,
        AutomationTarget.Pitch => -24f,
        AutomationTarget.LowPass => 10f,
        AutomationTarget.HighPass => 10f,
        _ => -1f
    };

    public static float MaxOf(AutomationTarget t) => t switch
    {
        AutomationTarget.Volume => 10f,
        AutomationTarget.Pitch => 24f,
        AutomationTarget.LowPass => SoundValues.NoLowPass,
        AutomationTarget.HighPass => SoundValues.NoLowPass,
        _ => 1f
    };

    public static float NeutralOf(AutomationTarget t) => t switch
    {
        AutomationTarget.LowPass => SoundValues.NoLowPass,
        AutomationTarget.HighPass => 10f,
        _ => 0f
    };

    public static bool Logarithmic(AutomationTarget t) => t == AutomationTarget.LowPass || t == AutomationTarget.HighPass;

    public static float ToNormalized(AutomationTarget t, float value)
    {
        float lo = MinOf(t), hi = MaxOf(t);
        if (Logarithmic(t))
            return Mathf.InverseLerp(Mathf.Log(lo), Mathf.Log(hi), Mathf.Log(Mathf.Max(lo, value)));
        return Mathf.InverseLerp(lo, hi, value);
    }

    public static float FromNormalized(AutomationTarget t, float n)
    {
        float lo = MinOf(t), hi = MaxOf(t);
        if (Logarithmic(t))
            return Mathf.Exp(Mathf.Lerp(Mathf.Log(lo), Mathf.Log(hi), n));
        return Mathf.Lerp(lo, hi, n);
    }

    public static string Format(AutomationTarget t, float value) => t switch
    {
        AutomationTarget.Volume => value <= -59.9f ? "-∞ dB" : $"{value:0.#} dB",
        AutomationTarget.Pitch => $"{value:0.#} st",
        AutomationTarget.LowPass or AutomationTarget.HighPass => value >= 1000f ? $"{value / 1000f:0.#} kHz" : $"{value:0} Hz",
        _ => value < -0.01f ? $"L {-value * 100f:0}" : value > 0.01f ? $"R {value * 100f:0}" : "C"
    };

    public float Evaluate(float x)
    {
        if (points == null || points.Count == 0)
            return NeutralOf(target);
        if (x <= points[0].x)
            return points[0].y;
        for (int i = 1; i < points.Count; i++)
            if (x < points[i].x)
            {
                var a = points[i - 1];
                var b = points[i];
                float t = Mathf.InverseLerp(a.x, b.x, x);
                if (Logarithmic(target))
                    return Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(1f, a.y)), Mathf.Log(Mathf.Max(1f, b.y)), t));
                return Mathf.Lerp(a.y, b.y, t);
            }
        return points[^1].y;
    }

    public void Sort() => points.Sort((a, b) => a.x.CompareTo(b.x));

    public override void Apply(in ModContext c, ref SoundValues v)
    {
        if (points == null || points.Count == 0)
            return;
        float y = Evaluate(c.Value(parameter));
        switch (target)
        {
            case AutomationTarget.Volume:
                v.volume *= y <= -59.9f ? 0f : Mathf.Pow(10f, y / 20f);
                break;
            case AutomationTarget.Pitch:
                v.pitch *= Mathf.Pow(2f, y / 12f);
                break;
            case AutomationTarget.LowPass:
                v.lowPass = Mathf.Min(v.lowPass, y);
                break;
            case AutomationTarget.HighPass:
                v.highPass = Mathf.Max(v.highPass, y);
                break;
            case AutomationTarget.Pan:
                v.pan = Mathf.Clamp(v.pan + y, -1f, 1f);
                break;
        }
    }
}

public enum EnvelopeTarget
{
    Volume,
    Pitch,
    LowPass
}

[Serializable]
public class AhdsrMod : SoundMod
{
    public EnvelopeTarget target;
    [Min(0f)] public float attack = 0.05f;
    [Min(0f)] public float hold;
    [Min(0f)] public float decay = 0.2f;
    [Range(0f, 1f)] public float sustain = 0.8f;
    [Min(0f)] public float release = 0.3f;
    public float amount = 12f;

    public override string Title => "AHDSR · " + target;
    public override float StopTail => release;

    public float Level(float age, float stopAge)
    {
        float level;
        if (attack > 0f && age < attack)
            level = age / attack;
        else if (age < attack + hold)
            level = 1f;
        else if (decay > 0f && age < attack + hold + decay)
            level = Mathf.Lerp(1f, sustain, (age - attack - hold) / decay);
        else
            level = sustain;
        if (stopAge >= 0f)
            level *= release > 0f ? 1f - Mathf.Clamp01(stopAge / release) : 0f;
        return level;
    }

    public override void Apply(in ModContext c, ref SoundValues v)
    {
        float level = Level(c.age, c.stopAge);
        switch (target)
        {
            case EnvelopeTarget.Volume:
                v.volume *= level;
                break;
            case EnvelopeTarget.Pitch:
                v.pitch *= Mathf.Pow(2f, level * amount / 12f);
                break;
            case EnvelopeTarget.LowPass:
                v.lowPass = Mathf.Min(v.lowPass, Mathf.Lerp(Mathf.Max(10f, amount), SoundValues.NoLowPass, level));
                break;
        }
    }
}

public enum LfoShape
{
    Sine,
    Triangle,
    Square,
    SawUp,
    SawDown,
    Random
}

public enum LfoTarget
{
    Volume,
    Pitch,
    Pan
}

[Serializable]
public class LfoMod : SoundMod
{
    public LfoTarget target;
    public LfoShape shape;
    [Min(0.01f)] public float rate = 2f;
    public float depth = 0.5f;
    [Range(0f, 1f)] public float phase;

    public override string Title => "LFO · " + target;

    public float Wave(float age, in ModContext c)
    {
        float t = age * rate + phase;
        float f = t - Mathf.Floor(t);
        return shape switch
        {
            LfoShape.Sine => Mathf.Sin(f * Mathf.PI * 2f),
            LfoShape.Triangle => 1f - 4f * Mathf.Abs(f - 0.5f),
            LfoShape.Square => f < 0.5f ? 1f : -1f,
            LfoShape.SawUp => f * 2f - 1f,
            LfoShape.SawDown => 1f - f * 2f,
            _ => c.Random01(100 + Mathf.FloorToInt(t)) * 2f - 1f
        };
    }

    public override void Apply(in ModContext c, ref SoundValues v)
    {
        float s = Wave(c.age, c);
        switch (target)
        {
            case LfoTarget.Volume:
                v.volume *= 1f - Mathf.Clamp01(depth) * (0.5f - 0.5f * s);
                break;
            case LfoTarget.Pitch:
                v.pitch *= Mathf.Pow(2f, s * depth / 12f);
                break;
            case LfoTarget.Pan:
                v.pan = Mathf.Clamp(v.pan + s * depth, -1f, 1f);
                break;
        }
    }
}
