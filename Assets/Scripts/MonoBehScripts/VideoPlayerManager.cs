using System;
using UnityEngine;
using UnityEngine.Video;
using Sirenix.OdinInspector;
using UnityEngine.UI;

[RequireComponent(typeof(VideoPlayer))]
public class VideoPlayerManager : SerializedMonoBehaviour
{
    private VideoPlayer player;

    public RawImage OutputImage;

    [Title("Render Texture")]
    public int textureWidth = 1920;
    public int textureHeight = 1080;
    public RenderTextureFormat textureFormat = RenderTextureFormat.ARGB32;

    private RenderTexture videoTexture;

    public bool playOnce = true;
    private bool played;

    public string localKey = "Video";

    private string Key => WorldKeyBuilder.Build(this, localKey);

    public BetterEvent onEnd;
    public BetterEvent onStart;

    private VideoPlayer.EventHandler EndHandle;
    private VideoPlayer.EventHandler StartHandle;
    private bool _holding;

    private void Awake()
    {
        player ??= GetComponent<VideoPlayer>();

        CreateVideoTexture();

        EndHandle = c =>
        {
            Fill(Color.clear);
            SaveGate.Unblock(this);
            onEnd.Invoke();
        };

    }

    private void CreateVideoTexture()
    {
        videoTexture = new RenderTexture(textureWidth, textureHeight, 0, textureFormat)
        {
            name = $"{gameObject.name}_VideoRT"
        };
        videoTexture.Create();
        Fill(Color.clear);

        player.renderMode = VideoRenderMode.RenderTexture;
        player.targetTexture = videoTexture;

        if (OutputImage != null)
            OutputImage.texture = videoTexture;
    }

    private void OnEnable()
    {
        player.loopPointReached += EndHandle;
        player.started += StartHandle;
    }

    private void Start()
    {
        var world = SaveManager.Instance.GetModule<WorldScope>();

        played = world.HasFlag(this, localKey);

        if (playOnce)
        {
            if (!played)
            {
                Play();
                world.SetFlag(this, localKey);
                SaveService.Instance.RequestSave();
            }
        }
        else
        {
            Play();
        }
    }

    private void Fill(Color color)
    {
        var prev = RenderTexture.active;
        RenderTexture.active = videoTexture;
        GL.Clear(true, true, color);
        RenderTexture.active = prev;
    }

    private void OnFirstFrame(VideoPlayer source, long frame)
    {
        player.frameReady -= OnFirstFrame;
        player.sendFrameReadyEvents = false;
        ReleaseTransition();
    }

    private void ReleaseTransition()
    {
        player.frameReady -= OnFirstFrame;
        if (!_holding) return;
        _holding = false;
        if (TransitionEffect.Instance) TransitionEffect.Instance.Release();
    }

    private void Play()
    {
        if (!_holding && TransitionEffect.Instance)
        {
            _holding = true;
            TransitionEffect.Instance.Hold();
            player.sendFrameReadyEvents = true;
            player.frameReady += OnFirstFrame;
        }
        SaveGate.Block(this);
        Fill(Color.black);
        player.time = 0;
        player.Play();
        onStart.Invoke();
    }

    public void Skip()
    {
        player.Stop();
        SaveGate.Unblock(this);
        onEnd.Invoke();
    }

    private void OnDisable()
    {
        player.loopPointReached -= EndHandle;
        player.started -= StartHandle;
        ReleaseTransition();
        SaveGate.Unblock(this);
    }

    private void OnDestroy()
    {
        if (videoTexture != null)
        {
            videoTexture.Release();
            Destroy(videoTexture);
        }
    }
}