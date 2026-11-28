using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

public class GamepadSelectFx : MonoBehaviour, ISelectHandler, IDeselectHandler, ISubmitHandler
{
    public float selectedScale = 1.08f;
    public float duration = 0.12f;
    public float submitPunch = 0.12f;

    private Vector3 _baseScale;
    private bool _hasBase;
    private Tween _tween;

    private void Awake()
    {
        _baseScale = transform.localScale;
        _hasBase = true;
    }

    private void OnDisable()
    {
        _tween?.Kill();
        if (_hasBase)
            transform.localScale = _baseScale;
    }

    public void OnSelect(BaseEventData eventData)
    {
        if (!InputDevices.UsingGamepad)
            return;
        _tween?.Kill();
        _tween = transform.DOScale(_baseScale * selectedScale, duration).SetEase(Ease.OutBack).SetUpdate(true);
    }

    public void OnDeselect(BaseEventData eventData)
    {
        _tween?.Kill();
        _tween = transform.DOScale(_baseScale, duration).SetUpdate(true);
    }

    public void OnSubmit(BaseEventData eventData)
    {
        _tween?.Kill();
        transform.localScale = _baseScale * selectedScale;
        _tween = transform.DOPunchScale(Vector3.one * submitPunch, 0.2f, 6, 0.6f).SetUpdate(true);
    }
}
