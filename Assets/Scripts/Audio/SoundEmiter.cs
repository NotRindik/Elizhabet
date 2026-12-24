using UnityEngine;


public class SoundEmiter : MonoBehaviour
{
    [Header("Клипы")]
    public EventSound sound;

    public void Play()
    {
        AudioManager.instance.PlayEvent(sound);
    }
}