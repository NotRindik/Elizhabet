using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Audio;
using ButtonAttribute = Sirenix.OdinInspector.ButtonAttribute;

[CreateAssetMenu(fileName = "EventSound", menuName = "AudioEvents")]
public class EventSound : SerializedScriptableObject
{
    public List<EventParameter> parameters = new();
    public List<EventSheet> sheets = new();
    [SerializeReference] public List<SoundMod> eventMods = new();
    public SpatialSettings spatial = new();
    [Range(0f, 2f)] public float volume = 1f;
    public float pitch = 1f;
    public AudioMixerGroup output;
    public TimeScaleReaction timeScale;
    public bool stopManually;
    [Min(0)] public int maxInstances;
    public StealMode stealing;
    [Min(0f)] public float cooldown;
    public List<string> tags = new();
    [TextArea] public string notes;

    public bool IsModern => sheets != null && sheets.Count > 0;

    public int ParameterIndex(string parameterName)
    {
        if (parameters == null || string.IsNullOrEmpty(parameterName))
            return -1;
        for (int i = 0; i < parameters.Count; i++)
            if (parameters[i].name == parameterName)
                return i;
        return -1;
    }

    public EventParameter FindParameter(string parameterName)
    {
        int i = ParameterIndex(parameterName);
        return i >= 0 ? parameters[i] : null;
    }

    public bool HasLoopingParameterInstrument
    {
        get
        {
            if (sheets == null)
                return false;
            foreach (var sheet in sheets)
                if (sheet.axis == SheetAxis.Parameter)
                    foreach (var track in sheet.tracks)
                        foreach (var inst in track.instruments)
                            if (inst != null && inst.loop)
                                return true;
            return false;
        }
    }

    [Button]
    public void TestSound()
    {
#if UNITY_EDITOR
        EventPreview.Shared.StopAll();
        EventPreview.Shared.Play(this);
#endif
    }

    [Button]
    public void StopTest()
    {
#if UNITY_EDITOR
        EventPreview.Shared.StopAll();
#endif
    }
}

public interface ISoundData { }

public struct MaterialData : ISoundData
{
    public ObjectAudioMaterial material;
    public string interaction;
}
