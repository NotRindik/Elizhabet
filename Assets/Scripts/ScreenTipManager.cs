using DG.Tweening;
using Systems;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ScreenTipManager : MonoBehaviour
{
    public static ScreenTipManager Instance { get; private set; }

    public Image image;
    public TMP_Text header, body;
    public CanvasGroup canvasGroup,buttonCanvasGroup;
    public Button closeButton;
    public EventSound showSound;
    public EventSound hideSound;
    [Header("Animation")]
    [SerializeField] private float duration = 0.5f;
    [SerializeField] private float offsetX = 1200f;

    private RectTransform rect;
    private Sequence seq;
    private bool isVisible;

    private PlayerManipulator Manipulator => ContextManager.Instance.player.GetComponent<PlayerManipulator>();

    private void Awake()
    {
        Instance = this;
        rect = (RectTransform)canvasGroup.transform;

        canvasGroup.alpha = 0f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;
        
        closeButton.onClick.AddListener(Hide);

        var focus = canvasGroup.GetComponentInParent<GamepadMenuFocus>();
        if (focus != null && focus.cancelButton == null)
            focus.cancelButton = closeButton;
    }

    private void OnDestroy()
    {
        seq?.Kill();
        CameraPointExtension.SetPaused(this, false);
        closeButton.onClick.RemoveListener(Hide);
        if (Instance == this) Instance = null;
    }

    private void OnEnable()
    {
        InputHints.OnChanged += RefreshText;
    }

    private void OnDisable()
    {
        InputHints.OnChanged -= RefreshText;
    }

    private TipData current;

    private void RefreshText()
    {
        if (!isVisible && current.header == null && current.body == null)
            return;
        header.text = InputHints.Format(current.header);
        body.text = InputHints.Format(current.body);
    }

    public void Show(TipData data)
    {
        UISound.Play(showSound);
        current = data;
        image.sprite = data.icon;
        RefreshText();

        Manipulator.FreezePlayer(true);
        CameraPointExtension.SetPaused(this, true);
        isVisible = true;

        seq?.Kill();
        
        rect.anchoredPosition = new Vector2(-offsetX, 0f);
        canvasGroup.alpha = 0f;
        canvasGroup.interactable = true;
        canvasGroup.blocksRaycasts = true;

        seq = DOTween.Sequence().SetUpdate(true)
            .Join(rect.DOAnchorPos(Vector2.zero, duration).SetEase(Ease.OutCubic))
            .Join(canvasGroup.DOFade(1f, duration)).OnComplete(() =>
                {
                    buttonCanvasGroup.DOFade(1, 0.3f);
                    buttonCanvasGroup.blocksRaycasts = true;
                    buttonCanvasGroup.interactable = true;
                }
            );
    }

    public void Hide()
    {
        if (!isVisible) return;
        isVisible = false;
        UISound.Play(hideSound);

        Manipulator.FreezePlayer(false);
        CameraPointExtension.SetPaused(this, false);

        seq?.Kill();

        canvasGroup.interactable = false;
        
        seq = DOTween.Sequence().SetUpdate(true)
            .Join(rect.DOAnchorPos(new Vector2(offsetX, 0f), duration).SetEase(Ease.InCubic))
            .Join(canvasGroup.DOFade(0f, duration))
            .OnComplete(() =>
                {
                    canvasGroup.blocksRaycasts = false;
                    buttonCanvasGroup.DOFade(1, 0.3f);
                    
                    buttonCanvasGroup.blocksRaycasts = false;
                    buttonCanvasGroup.interactable = false;
                }
            );
    }
}

[System.Serializable]
public struct TipData
{
    public Sprite icon;
    public string header;
    [TextArea] public string body;
}