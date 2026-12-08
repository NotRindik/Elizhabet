using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(DialogueService))]
public class LanguageFocusOverlay : MonoBehaviour
{
    [SerializeField] private TMP_FontAsset textFont;
    [SerializeField] private TMP_FontAsset iconFont;
    [SerializeField] private string iconGlyph = "L";
    [SerializeField] private float iconSize = 72f;
    [SerializeField] private float textSize = 48f;
    [SerializeField] private Vector2 margin = new(48f, 48f);

    [Header("Icon animation")]
    [SerializeField] private float spinDuration = 0.6f;
    [SerializeField] private float pauseDuration = 1.4f;
    [SerializeField] private float jumpHeight = 18f;

    [Header("Vignette")]
    [SerializeField, Range(0f, 1f)] private float vignetteStrength = 0.75f;
    [SerializeField, Range(0f, 1f)] private float vignetteInner = 0.45f;
    [SerializeField] private float fadeDuration = 0.25f;

    private DialogueService _service;
    private RawImage _vignette;
    private RectTransform _hud;
    private RectTransform _icon;
    private TextMeshProUGUI _count;
    private CanvasGroup _hudGroup;
    private float _vignetteAlpha;
    private float _hudAlpha;
    private float _cycle;
    private float _nextCheck;
    private bool _available;

    private void Awake()
    {
        _service = GetComponent<DialogueService>();
        Build();
    }

    private void Build()
    {
        var canvasObject = new GameObject("LanguageFocusOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasUIBlit));
        canvasObject.transform.SetParent(transform, false);
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 900;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var root = (RectTransform)canvasObject.transform;

        _vignette = new GameObject("Vignette", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        _vignette.rectTransform.SetParent(root, false);
        Stretch(_vignette.rectTransform);
        _vignette.texture = VignetteTexture(128, vignetteInner);
        _vignette.color = new Color(0f, 0f, 0f, 0f);
        _vignette.raycastTarget = false;

        _hud = new GameObject("LearningPoints", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
        _hud.SetParent(root, false);
        _hud.anchorMin = _hud.anchorMax = new Vector2(0f, 1f);
        _hud.pivot = new Vector2(0f, 1f);
        _hud.anchoredPosition = new Vector2(margin.x, -margin.y);
        _hud.sizeDelta = new Vector2(iconSize * 3f, iconSize);
        _hudGroup = _hud.GetComponent<CanvasGroup>();
        _hudGroup.alpha = 0f;
        _hudGroup.blocksRaycasts = false;

        var icon = Text("Icon", _hud, iconFont, iconSize, iconGlyph);
        _icon = icon.rectTransform;
        _icon.anchorMin = _icon.anchorMax = new Vector2(0f, 0.5f);
        _icon.pivot = new Vector2(0.5f, 0.5f);
        _icon.sizeDelta = new Vector2(iconSize, iconSize);
        _icon.anchoredPosition = new Vector2(iconSize * 0.5f, 0f);

        _count = Text("Count", _hud, textFont, textSize, string.Empty);
        var count = _count.rectTransform;
        count.anchorMin = count.anchorMax = new Vector2(0f, 0.5f);
        count.pivot = new Vector2(0f, 0.5f);
        count.sizeDelta = new Vector2(iconSize * 2f, iconSize);
        count.anchoredPosition = new Vector2(iconSize * 1.15f, 0f);
        _count.alignment = TextAlignmentOptions.MidlineLeft;

        int layer = LayerMask.NameToLayer("UI");
        if (layer >= 0)
            foreach (var child in canvasObject.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = layer;
    }

    private void Update()
    {
        var language = _service ? _service.Language : null;
        var focus = _service ? _service.WordFocus : null;
        if (!language || focus == null) return;

        if (Time.unscaledTime >= _nextCheck)
        {
            _nextCheck = Time.unscaledTime + 0.2f;
            _available = focus.IsActive || focus.CanEnter();
        }

        float step = fadeDuration > 0f ? Time.unscaledDeltaTime / fadeDuration : 1f;
        _vignetteAlpha = Mathf.MoveTowards(_vignetteAlpha, focus.IsActive ? vignetteStrength : 0f, step);
        _vignette.color = new Color(0f, 0f, 0f, _vignetteAlpha);
        _vignette.enabled = _vignetteAlpha > 0f;

        bool showHud = _available && language.LearningPoints > 0;
        _hudAlpha = Mathf.MoveTowards(_hudAlpha, showHud ? 1f : 0f, step);
        _hudGroup.alpha = _hudAlpha;
        if (_hudAlpha <= 0f)
        {
            _cycle = 0f;
            return;
        }

        _count.text = $"+{language.LearningPoints}";
        AnimateIcon();
    }

    private void AnimateIcon()
    {
        _cycle += Time.unscaledDeltaTime;
        float period = spinDuration + pauseDuration;
        if (_cycle >= period) _cycle -= period;

        float t = spinDuration > 0f ? Mathf.Clamp01(_cycle / spinDuration) : 1f;
        float eased = t * t * (3f - 2f * t);
        _icon.localRotation = Quaternion.Euler(0f, 0f, -360f * eased);
        _icon.anchoredPosition = new Vector2(iconSize * 0.5f, Mathf.Sin(t * Mathf.PI) * jumpHeight);
    }

    private static TextMeshProUGUI Text(string name, RectTransform parent, TMP_FontAsset font, float size, string value)
    {
        var text = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(parent, false);
        if (font) text.font = font;
        text.fontSize = size;
        text.text = value;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        return text;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static Texture2D VignetteTexture(int size, float inner)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f) / size * 2f - 1f;
            float dy = (y + 0.5f) / size * 2f - 1f;
            float d = Mathf.Sqrt(dx * dx + dy * dy) / Mathf.Sqrt(2f);
            float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(inner, 1f, d));
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
        }
        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }
}
