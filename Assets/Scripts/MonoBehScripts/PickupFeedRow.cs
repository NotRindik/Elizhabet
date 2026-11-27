using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PickupFeedRow : MonoBehaviour
{
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text countText;
    [SerializeField] private TMP_Text totalText;
    [SerializeField] private float punchScale = 0.15f;
    [SerializeField] private float punchDuration = 0.2f;

    private Tween _fadeTween;
    private Tween _punchTween;

    public float TimeLeft { get; set; }
    public bool IsFading { get; private set; }

    public void Setup(Sprite sprite, string itemName)
    {
        if (icon != null)
        {
            icon.sprite = sprite;
            icon.enabled = sprite != null;
        }

        if (nameText != null)
            nameText.text = itemName;
    }

    public void SetCounts(int picked, int total)
    {
        if (countText != null)
            countText.text = $"+{picked}";

        if (totalText != null)
            totalText.text = total.ToString();
    }

    public void Show(float duration)
    {
        IsFading = false;
        _fadeTween?.Kill();
        if (canvasGroup == null) return;
        canvasGroup.alpha = 0f;
        _fadeTween = canvasGroup.DOFade(1f, duration).SetUpdate(true);
    }

    public void Punch()
    {
        _punchTween?.Kill(true);
        transform.localScale = Vector3.one;
        _punchTween = transform.DOPunchScale(Vector3.one * punchScale, punchDuration, 6, 0.5f).SetUpdate(true);
    }

    public void Hide(float duration, TweenCallback onComplete)
    {
        IsFading = true;
        _fadeTween?.Kill();
        if (canvasGroup == null)
        {
            onComplete?.Invoke();
            return;
        }
        _fadeTween = canvasGroup.DOFade(0f, duration).SetUpdate(true).OnComplete(onComplete);
    }

    private void OnDestroy()
    {
        _fadeTween?.Kill();
        _punchTween?.Kill();
    }
}
