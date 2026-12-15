using System;
using Controllers;
using Systems;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BookController : InventoryWindowController
{
    public GameObject playerView;

    public AnimationComponent animationComponent;

    private Action<InputContext> BookOpenCloseHandler;
    private Action<InputContext> _tabFallbackHandler;
    private IDisposable _closeEscape;

    public EventSound openSound;
    public EventSound closeSound;
    public EventSound pageSound;
    public override bool UsesBookStyle => true;

    protected override bool IsWindowEnabled()
    {
        var globalSaves = SaveManager.Instance.GetModule<GlobalSaves>();
        return !(globalSaves.TryGetData("InventoryActive", out string isActive) && isActive == "0");
    }

    public override void Init()
    {
        base.Init();
        UseUnscaledTime();
    }

    private EyeLookAtCursorPreview _eyePreview;

    public Texture PreviewTexture
    {
        get
        {
            var cam = playerView != null ? playerView.GetComponent<Camera>() : null;
            return cam != null ? cam.targetTexture : null;
        }
    }

    public void SetPreviewActive(bool active, RawImage image = null)
    {
        if (playerView == null)
            return;

        playerView.SetActive(active);

        if (_eyePreview == null)
            _eyePreview = playerView.GetComponentInChildren<EyeLookAtCursorPreview>(true);
        if (_eyePreview != null)
            _eyePreview.SetPreviewImage(image);
    }

    private void UseUnscaledTime()
    {
        foreach (var animator in GetComponentsInParent<Animator>(true))
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        foreach (var animator in GetComponentsInChildren<Animator>(true))
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        foreach (var animator in playerView.GetComponentsInChildren<Animator>(true))
            animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        foreach (var trail in playerView.GetComponentsInChildren<SpriteGhostTrail>(true))
            trail.useUnscaledTime = true;
        foreach (var hair in playerView.GetComponentsInChildren<HairChain>(true))
            hair.useUnscaledTime = true;
    }

    public void Toggle()
    {
        if (_inventoryComponent == null)
            return;

        if (!IsOpen && !_inventoryComponent.IsStorageUnlocked)
        {
            NotflicationManager.Instance.Send("Нужен рюкзак");
            return;
        }

        SetOpen(!IsOpen);
    }

    protected override void SubscribeInput()
    {
        BookOpenCloseHandler = _ => Toggle();
        _tabFallbackHandler = _ =>
        {
            if (!QuickInventoryController.Exists)
                Toggle();
        };

        InputProvider.GetState().Book.started += BookOpenCloseHandler;
        InputProvider.GetState().QuickInventory.started += _tabFallbackHandler;
    }

    protected override void UnsubscribeInput()
    {
        if (BookOpenCloseHandler == null)
            return;

        InputProvider.GetState().Book.started -= BookOpenCloseHandler;
        InputProvider.GetState().QuickInventory.started -= _tabFallbackHandler;
        BookOpenCloseHandler = null;
        _tabFallbackHandler = null;
    }

    protected override void OnOpenChanged(bool open)
    {
        UISound.Play(open ? openSound : closeSound);
        if (open)
        {
            animationComponent.CrossFade("Appear", 0.1f);
            _closeEscape ??= InputManager.Instance.Escape.Push(() => SetOpen(false));
            SetPreviewActive(true);
        }
        else
        {
            SetPreviewActive(false);
            animationComponent.CrossFade("Disappear", 0.1f);
            ReleaseEscape();
        }
    }

    private void ReleaseEscape()
    {
        _closeEscape?.Dispose();
        _closeEscape = null;
    }

    public override void OnDestroy()
    {
        ReleaseEscape();
        base.OnDestroy();
    }

    public void SetPage(int i)
    {
        UISound.Play(pageSound);
        _inventorySlotSystem.SetPage(i);
    }

    public void SetFilter(int filter)
    {
        UISound.Play(pageSound);
        _inventorySlotSystem.SetFilter(InventoryFilters.Filters[(ItemCategory)filter]);
    }

    public void NextPage()
    {
        UISound.Play(pageSound);
        _inventorySlotSystem.NextPage();
    }
    public void PrevPage()
    {
        UISound.Play(pageSound);
        _inventorySlotSystem.PrevPage();
    }
}

[System.Serializable]
public struct PlayerStatsView : IComponent
{
    public TextMeshProUGUI health,protecton;
}
