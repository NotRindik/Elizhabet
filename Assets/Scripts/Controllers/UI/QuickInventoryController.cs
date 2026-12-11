using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

public class QuickInventoryController : InventoryWindowController
{
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private float fadeDuration = 0.12f;
    [SerializeField] private BookController book;
    [SerializeField] private float holdThreshold = 0.2f;
    [SerializeField, Range(0.01f, 1f)] private float openTimeScale = 0.1f;
    [SerializeField] private float slowMotionDuration = 0.15f;

    private Action<InputContext> _pressHandler;
    private Action<InputContext> _releaseHandler;
    private Tween _fadeTween;
    private Tween _slowTween;
    private float _currentSlow = 1f;
    private RawImage _previewImage;

    private bool _waitingForHold;
    private bool _ignoreRelease;
    private float _pressTime;

    private static int _instanceCount;
    public static bool Exists => _instanceCount > 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetInstances() => _instanceCount = 0;

    protected override void Awake()
    {
        base.Awake();
        _instanceCount++;
        ApplyVisibility(false, true);
    }

    protected override void Start()
    {
        if (book == null)
            book = FindFirstObjectByType<BookController>();
        base.Start();
    }

    protected override void SubscribeInput()
    {
        _pressHandler = _ => OnPress();
        _releaseHandler = _ => OnRelease();

        var state = InputProvider.GetState();
        state.QuickInventory.started += _pressHandler;
        state.QuickInventory.canceled += _releaseHandler;
    }

    protected override void UnsubscribeInput()
    {
        var state = InputProvider.GetState();
        if (_pressHandler != null) state.QuickInventory.started -= _pressHandler;
        if (_releaseHandler != null) state.QuickInventory.canceled -= _releaseHandler;
        _pressHandler = null;
        _releaseHandler = null;
        _waitingForHold = false;
        _ignoreRelease = false;
    }

    private void OnPress()
    {
        if (IsOpen)
        {
            SetOpen(false);
            _waitingForHold = false;
            _ignoreRelease = true;
            return;
        }

        if (book != null && book.IsOpen)
        {
            book.Toggle();
            _waitingForHold = false;
            _ignoreRelease = true;
            return;
        }

        _ignoreRelease = false;
        _waitingForHold = true;
        _pressTime = Time.unscaledTime;
    }

    private void OnRelease()
    {
        if (_ignoreRelease)
        {
            _ignoreRelease = false;
            return;
        }

        if (IsOpen)
        {
            if (!InputDevices.UsingGamepad)
                SetOpen(false);
        }
        else if (_waitingForHold && book != null)
        {
            book.Toggle();
        }

        _waitingForHold = false;
    }

    public override void Update()
    {
        base.Update();

        if (!_waitingForHold || IsOpen)
            return;

        if (Time.unscaledTime - _pressTime < holdThreshold)
            return;

        _waitingForHold = false;
        if (_inventoryComponent != null)
            SetOpen(true);
    }

    protected override void OnOpenChanged(bool open)
    {
        ApplyVisibility(open, false);
        ApplySlowMotion(open);
        if (book != null)
            book.SetPreviewActive(open, open ? ResolvePreviewImage() : null);
    }

    private RawImage ResolvePreviewImage()
    {
        if (_previewImage != null)
            return _previewImage;

        var texture = book.PreviewTexture;
        foreach (var image in GetComponentsInChildren<RawImage>(true))
        {
            if (texture == null || image.texture == texture)
            {
                _previewImage = image;
                break;
            }
        }

        return _previewImage;
    }

    private void ApplySlowMotion(bool open)
    {
        _slowTween?.Kill();
        _slowTween = DOTween.To(() => _currentSlow, x =>
            {
                _currentSlow = x;
                TimeManager.SetSlowMotion(x);
            }, open ? openTimeScale : 1f, slowMotionDuration)
            .SetEase(Ease.OutCubic)
            .SetUpdate(true);
    }

    private void ApplyVisibility(bool visible, bool instant)
    {
        if (canvasGroup == null)
            return;

        _fadeTween?.Kill();
        canvasGroup.ignoreParentGroups = visible;
        canvasGroup.interactable = visible;
        canvasGroup.blocksRaycasts = visible;

        if (instant)
            canvasGroup.alpha = visible ? 1f : 0f;
        else
            _fadeTween = canvasGroup.DOFade(visible ? 1f : 0f, fadeDuration).SetUpdate(true);
    }

    protected override void ReferenceClean()
    {
        base.ReferenceClean();
        _instanceCount = Mathf.Max(0, _instanceCount - 1);
        _fadeTween?.Kill();
        _slowTween?.Kill();
        _currentSlow = 1f;
        TimeManager.SetSlowMotion(1f);
    }
}
