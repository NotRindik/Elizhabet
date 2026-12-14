using UnityEngine;

public class AudioSourceEventPlayer : MonoBehaviour
{
    public AudioSource audioSource;
    public EventSound audioEvent;

    private void Awake()
    {
        if (!audioSource) audioSource = GetComponent<AudioSource>();
    }

    public void Play()
    {
        var p = audioSource ? new AudioParams(audioSource.outputAudioMixerGroup, audioSource.volume, audioSource.pitch) : AudioParams.Default;
        AudioManager.instance.PlayEvent(audioEvent, p, transform);
    }
}
