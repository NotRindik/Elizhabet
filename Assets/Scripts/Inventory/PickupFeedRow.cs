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
    [SerializeField] private float punchScale = 0.15f;
    [SerializeField] private float punchDuration = 0.2f;
    [SerializeField] private float rankSmooth = 12f;

    private Tween _fadeTween;
    private Tween _punchTween;

    private RectTransform _rect;
    private float _baseHeight;
    private float _fadeAlpha = 1f;
    private float _punchExtra;
    private float _scale = 1f;
    private float _rankAlpha = 1f;
    private float _targetScale = 1f;
    private float _targetRankAlpha = 1f;

    public float TimeLeft { get; set; }
    public bool IsFading { get; private set; }

    private void Awake()
    {
        _rect = (RectTransform)transform;
        _baseHeight = _rect.sizeDelta.y;
    }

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

    public void SetCount(int picked)
    {
        if (countText == null)
            return;

        bool show = picked > 1;
        countText.gameObject.SetActive(show);
        if (show)
            countText.text = $"+{picked}";
    }

    public void SetRank(float scale, float alpha, bool instant)
    {
        _targetScale = scale;
        _targetRankAlpha = alpha;
        if (!instant)
            return;
        _scale = scale;
        _rankAlpha = alpha;
        Apply();
    }

    public void Show(float duration)
    {
        IsFading = false;
        _fadeTween?.Kill();
        _fadeAlpha = 0f;
        Apply();
        _fadeTween = DOTween.To(() => _fadeAlpha, x => _fadeAlpha = x, 1f, duration).SetUpdate(true).SetTarget(this);
    }

    public void Punch()
    {
        _punchTween?.Kill();
        _punchExtra = punchScale;
        _punchTween = DOTween.To(() => _punchExtra, x => _punchExtra = x, 0f, punchDuration).SetEase(Ease.OutElastic).SetUpdate(true).SetTarget(this);
    }

    public void Hide(float duration, TweenCallback onComplete)
    {
        IsFading = true;
        _fadeTween?.Kill();
        _fadeTween = DOTween.To(() => _fadeAlpha, x => _fadeAlpha = x, 0f, duration).SetUpdate(true).SetTarget(this).OnComplete(onComplete);
    }

    private void Update()
    {
        float t = 1f - Mathf.Exp(-rankSmooth * Time.unscaledDeltaTime);
        _scale = Mathf.Lerp(_scale, _targetScale, t);
        _rankAlpha = Mathf.Lerp(_rankAlpha, _targetRankAlpha, t);
        Apply();
    }

    private void Apply()
    {
        if (_rect == null)
            return;

        float s = _scale * (1f + _punchExtra);
        _rect.localScale = new Vector3(s, s, 1f);

        var size = _rect.sizeDelta;
        size.y = _baseHeight * _scale;
        _rect.sizeDelta = size;

        if (canvasGroup != null)
            canvasGroup.alpha = _fadeAlpha * _rankAlpha;
    }

    private void OnDestroy()
    {
        _fadeTween?.Kill();
        _punchTween?.Kill();
    }
}
