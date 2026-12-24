using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

public class AudioTrack
{
    private const string TRACK_NAME_FORMAT = "Track - [{0}]";
    public string name { get; private set; }
    public string path { get; private set; }

    public GameObject root => source.gameObject;

    private AudioChannel channel;
    private AudioSource source;

    public bool loop => source.loop;
    public float volumeCap { get; private set;}

    private float basePitch = 1f;
    private bool followsTimeScale;
    private bool pausedByTime;

    public float pitch
    {
        get => basePitch;
        set
        {
            basePitch = value;
            ApplyTimeScale(Time.timeScale);
        }
    }

    public void SetTimeScaleReaction(TimeScaleReaction reaction)
    {
        followsTimeScale = AudioManager.Follows(reaction, false);
        ApplyTimeScale(Time.timeScale);
    }

    public void ApplyTimeScale(float scale)
    {
        if (source == null)
            return;
        if (!followsTimeScale)
        {
            source.pitch = basePitch;
            if (pausedByTime)
            {
                source.UnPause();
                pausedByTime = false;
            }
            return;
        }
        if (scale <= 0f)
        {
            if (!pausedByTime && source.isPlaying)
            {
                source.Pause();
                pausedByTime = true;
            }
            return;
        }
        source.pitch = basePitch * scale;
        if (pausedByTime)
        {
            source.UnPause();
            pausedByTime = false;
        }
    }

    public bool isPlaying => source.isPlaying;

    public float volume { get { return source.volume; } set { source.volume = value; } }

    public AudioTrack(AudioClip clip, bool loop, float startingVolume, float volumeCap,float pitch, AudioChannel channel,AudioMixerGroup mixer,string filePath)
    {
        name = clip.name;
        path = filePath;
        this.channel = channel;
        this.volumeCap = volumeCap;

        source = CreateSource();
        source.clip = clip;
        source.loop = loop;
        source.volume = startingVolume;
        basePitch = pitch;
        source.pitch = pitch;

        source.outputAudioMixerGroup = mixer;
        source.reverbZoneMix = 0f;
    }

    private AudioSource CreateSource()
    {
        GameObject go = new GameObject(string.Format(TRACK_NAME_FORMAT, name));
        go.transform.SetParent(channel.trackContainer);
        AudioSource source = go.AddComponent<AudioSource>();

        return source;
    }

    public void Play()
    {
        source.Play();
    }
    public void Pause()
    {
        source.Pause();
    }
    public void UnPause()
    {
        source.UnPause();
    }
    public void Stop()
    {
        source.Stop();
    }
}
