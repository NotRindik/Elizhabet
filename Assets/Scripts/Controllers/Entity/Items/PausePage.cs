using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

public class PausePage : MonoBehaviour
{
    public CanvasGroup CanvasGroup;

    private bool isShow = false;

    private Tween showTween;
    private System.IDisposable _openEscape;
    private System.IDisposable _closeEscape;

    public void Start()
    {
        _openEscape = InputManager.Instance.Escape.PushRoot(() => ShowHide(true));
    }

    public void OnDestroy()
    {
        showTween?.Kill();
        CameraPointExtension.SetPaused(this, false);
        _openEscape?.Dispose();
        _closeEscape?.Dispose();
        _openEscape = null;
        _closeEscape = null;

        if (isShow)
        {
            isShow = false;
            TimeManager.UnFreeze();
            InputManager.inputActions.Player.Enable();
        }
    }

    public void MainMenu()
    {
        ShowHide(false);
        GameModeManager.Instance.HandleStartRequest(GameModeManager.Instance.mainMenuMode);
    }

    public void ShowHide(bool show)
    {
        if (isShow == show)
            return;

        isShow = show;

        showTween?.Kill();
        showTween = CanvasGroup.DOFade(show ? 1 : 0,0.2f).SetUpdate(true);

        CanvasGroup.interactable = show;
        CanvasGroup.blocksRaycasts = show;

        var input = InputManager.inputActions;
        bool inDialogue = DIALOGUE.DialogueSystem.instance != null && DIALOGUE.DialogueSystem.instance.isRunningConversation;

        if (show)
        {
            _closeEscape ??= InputManager.Instance.Escape.Push(() => ShowHide(false));
            input.Player.Disable();
            input.Dialogue.Disable();
        }
        else
        {
            _closeEscape?.Dispose();
            _closeEscape = null;

            if (inDialogue)
                input.Dialogue.Enable();
            else
                input.Player.Enable();
        }

        TimeManager.FreezeUnFreeze(show);
        CameraPointExtension.SetPaused(this, show);
    }
}
