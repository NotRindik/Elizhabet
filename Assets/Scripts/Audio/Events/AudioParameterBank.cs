using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Audio/Parameter Bank", fileName = "AudioParameterBank")]
public class AudioParameterBank : ScriptableObject
{
    public const string ResourcePath = "Audio/AudioParameterBank";

    public List<EventParameter> parameters = new();

    public event Action Changed;

    public EventParameter Find(string parameterName)
    {
        if (string.IsNullOrEmpty(parameterName))
            return null;
        foreach (var p in parameters)
            if (p != null && p.name == parameterName)
                return p;
        return null;
    }

    public static AudioParameterBank Load() => Resources.Load<AudioParameterBank>(ResourcePath);

    private void OnValidate() => Changed?.Invoke();
}

[AttributeUsage(AttributeTargets.Field)]
public sealed class AudioParameterAttribute : PropertyAttribute
{
    public readonly bool globalOnly;

    public AudioParameterAttribute(bool globalOnly = false)
    {
        this.globalOnly = globalOnly;
    }
}

[AttributeUsage(AttributeTargets.Field)]
public sealed class AudioLabelAttribute : PropertyAttribute
{
    public readonly string parameter;

    public AudioLabelAttribute(string parameter)
    {
        this.parameter = parameter;
    }
}
