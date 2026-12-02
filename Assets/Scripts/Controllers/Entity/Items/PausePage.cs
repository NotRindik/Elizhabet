using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

public class PausePage : MonoBehaviour
{
    public CanvasGroup CanvasGroup;

    private bool isShow = false;

    private Tween showTween;
    public void Start()
    {
        InputManager.inputActions.UI.Settings.performed += ShowHideAction;
    }

    public void OnDestroy()
    {
        showTween?.Kill();
        CameraPointExtension.SetPaused(this, false);
        InputManager.inputActions.UI.Settings.performed -= ShowHideAction;

        if (isShow)
        {
            isShow = false;
            TimeManager.UnFreeze();
            InputManager.inputActions.Player.Enable();
        }
    }

    public void ShowHideAction(InputAction.CallbackContext clx)
    {
        ShowHide(!isShow);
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
            input.Player.Disable();
            input.Dialogue.Disable();
        }
        else if (inDialogue)
            input.Dialogue.Enable();
        else
            input.Player.Enable();

        TimeManager.FreezeUnFreeze(show);
        CameraPointExtension.SetPaused(this, show);
    }
}
