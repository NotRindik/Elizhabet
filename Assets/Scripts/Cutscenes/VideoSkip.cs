using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Video;

public class VideoSkip : MonoBehaviour
{
    [SerializeField] private VideoPlayer videoPlayer;
    [SerializeField] private VideoPlayerManager videoPlayerManager;

    private Input _inputAction;
    
    private void Start()
    {
        if (!videoPlayer) videoPlayer = GetComponent<VideoPlayer>();
        if (!videoPlayerManager) videoPlayerManager = GetComponent<VideoPlayerManager>();
    }

    private void OnEnable()
    {
        _inputAction ??= new Input();
        _inputAction.Enable();

        _inputAction.UI.Skip.performed += SkipVideo;
    }

    private void SkipVideo(InputAction.CallbackContext input)
    {
        
        if(!videoPlayer.isPlaying)
            return;

        ForceSkip();
    }
    private void ForceSkip()
    {
        if (videoPlayerManager)
        {
            videoPlayerManager.Skip();
            return;
        }
        videoPlayer.Stop();
    }

    private void OnDisable()
    {
        InputManager.inputActions.UI.Skip.performed -= SkipVideo;
        _inputAction.Disable(); 
        _inputAction = null;
    }
}
