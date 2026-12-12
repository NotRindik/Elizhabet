using System;
using UnityEngine;
using UnityEngine.Playables;

[RequireComponent(typeof(PlayableDirector))]
public class CutsceneManager : MonoBehaviour
{
    private PlayableDirector director;

    public bool playOnce = true;
    private bool played;

    public string localKey = "CutScene";

    private string Key => WorldKeyBuilder.Build(this,localKey);

    public BetterEvent onEnd;
    public BetterEvent onStart;

    public Action<PlayableDirector> Endhandle;
    public Action<PlayableDirector> StartHandle;

    public bool playOnStart = true;

    private void Awake()
    {
        director ??= GetComponent<PlayableDirector>();
        Endhandle = c =>
        {
            AutoSaveManager.Release(this);
            onEnd.Invoke();
        };
        StartHandle = c =>
        {
            AutoSaveManager.Hold(this);
            onStart.Invoke();
        };
    }
    private void OnEnable()
    {
        director.stopped += Endhandle;
        director.played += StartHandle;
    }

    public void Start()
    {
        var global = SaveManager.Instance.GetModule<WorldScope>();
        played = global.HasFlag(this, localKey);

        if (!playOnStart)
            return;

        if (playOnce)
            Play(global);
        else
            director.Play();
    }


    private void Play(WorldScope global)
    {
        if (played)
            return;

        played = true;
        global.SetFlag(this, localKey);

        director.stopped += SaveAfterEnd;
        director.Play();
    }

    private void SaveAfterEnd(PlayableDirector d)
    {
        director.stopped -= SaveAfterEnd;
        SaveService.Instance.RequestSave();
    }

    private void OnDisable()
    {
        director.stopped -= Endhandle;
        director.played -= StartHandle;
        director.stopped -= SaveAfterEnd;
        AutoSaveManager.Release(this);
    }
}