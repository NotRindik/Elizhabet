using System.Globalization;
using System.Text;
using Controllers;
using DG.Tweening;
using Systems;
using TMPro;
using UnityEngine;

public class QuickItemTooltip : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private RectTransform panel;
    [SerializeField] private TMP_Text text;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private QuickInventoryController window;

    [Header("Layout")]
    [SerializeField] private float maxWidth = 200f;
    [SerializeField] private Vector2 padding = new Vector2(10f, 6f);
    [SerializeField] private float slotGap = 6f;
    [SerializeField] private float screenMargin = 8f;
    [SerializeField] private int nameSizePercent = 110;

    [Header("Colors")]
    [SerializeField] private Color nameInk = Color.white;
    [SerializeField] private Color labelInk = new Color32(0xB8, 0xB0, 0xD0, 0xFF);
    [SerializeField] private Color damageInk = new Color32(0xFF, 0x5A, 0x5A, 0xFF);
    [SerializeField] private Color protectionInk = new Color32(0x6E, 0xE0, 0x7A, 0xFF);
    [SerializeField] private Color durabilityHighInk = new Color32(0x6E, 0xE0, 0x7A, 0xFF);
    [SerializeField] private Color durabilityMidInk = new Color32(0xFF, 0xC8, 0x3C, 0xFF);
    [SerializeField] private Color durabilityLowInk = new Color32(0xFF, 0x5A, 0x5A, 0xFF);

    [Header("Labels")]
    [SerializeField] private string damageLabel = "Damage";
    [SerializeField] private string protectionLabel = "Protection";
    [SerializeField] private string durabilityLabel = "Durability";

    [Header("Animation")]
    [SerializeField] private float showDuration = 0.12f;
    [SerializeField] private float hideDuration = 0.08f;
    [SerializeField] private float startScale = 0.9f;
    [SerializeField] private float riseDistance = 6f;

    private readonly StringBuilder _builder = new();
    private DragableItem _item;
    private Tween _tween;
    private bool _visible;
    private RectTransform _area;
    private Vector2 _basePosition;
    private bool _rising;
    private float _riseOffset;

    private void Awake()
    {
        if (panel == null)
            panel = (RectTransform)transform;
        if (text == null)
            text = GetComponentInChildren<TMP_Text>(true);
        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        if (window == null)
            window = GetComponentInParent<QuickInventoryController>(true);
        if (window == null)
            window = FindFirstObjectByType<QuickInventoryController>(FindObjectsInactive.Include);

        _area = panel.parent as RectTransform;
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;
        HideInstant();
    }

    private void OnEnable()
    {
        DragableItem.Focused += OnFocused;
        DragableItem.FocusLost += OnFocusLost;
    }

    private void OnDisable()
    {
        DragableItem.Focused -= OnFocused;
        DragableItem.FocusLost -= OnFocusLost;
        HideInstant();
    }

    private void OnDestroy()
    {
        _tween?.Kill();
    }

    private void Update()
    {
        if (!_visible)
            return;

        if (window == null || !window.IsOpen || _item == null || _item.IsDragging || _item.itemData?.Item == null || _item.itemData.Item.Count == 0)
        {
            Hide();
            return;
        }

        Place(false);
    }

    private void OnFocused(DragableItem item)
    {
        if (item == null || window == null || !window.IsOpen || item.IsDragging)
            return;
        if (!item.transform.IsChildOf(window.transform))
            return;

        var stack = item.itemData?.Item;
        if (stack == null || stack.Count == 0)
            return;

        _item = item;
        text.text = Build(stack);
        Resize();
        Place(true);
        Show();
    }

    private void OnFocusLost(DragableItem item)
    {
        if (item != null && item != _item)
            return;
        Hide();
    }

    private string Build(ItemStack stack)
    {
        _builder.Clear();

        _builder.Append("<size=").Append(nameSizePercent).Append("%><color=#").Append(Hex(nameInk)).Append('>')
            .Append(FitName(ItemText.Name(stack))).Append("</color></size>");

        var weapon = stack.GetItemComponentFromConfig<WeaponComponent>();
        var armour = stack.GetItemComponentFromConfig<ArmourItemComponent>();
        var health = stack.GetItemComponentFromConfig<HealthComponent>();

        if (weapon != null)
            AppendStat(damageLabel, Format(weapon.damage.BaseDamage), damageInk);
        else if (armour != null)
            AppendStat(protectionLabel, Format(armour.protection), protectionInk);

        if (health != null && health.maxHealth > 0f)
        {
            var current = stack.GetItemComponent<HealthComponent>();
            if (current != null && current.currHealth < health.maxHealth)
            {
                float percent = Mathf.Clamp01(current.currHealth / health.maxHealth);
                var ink = percent >= 0.5f
                    ? Color.Lerp(durabilityMidInk, durabilityHighInk, (percent - 0.5f) * 2f)
                    : Color.Lerp(durabilityLowInk, durabilityMidInk, percent * 2f);
                AppendStat(durabilityLabel, $"{Mathf.CeilToInt(current.currHealth)}/{Mathf.CeilToInt(health.maxHealth)}", ink);
            }
        }

        return _builder.ToString();
    }

    private void AppendStat(string label, string value, Color valueInk)
    {
        _builder.Append("\n<color=#").Append(Hex(labelInk)).Append('>').Append(label).Append("</color> <color=#")
            .Append(Hex(valueInk)).Append('>').Append(value).Append("</color>");
    }

    private string FitName(string itemName)
    {
        float width = maxWidth - padding.x * 2f;
        if (NameWidth(itemName) <= width)
            return itemName;

        for (int length = itemName.Length - 1; length > 0; length--)
        {
            string candidate = itemName.Substring(0, length).TrimEnd() + "...";
            if (NameWidth(candidate) <= width)
                return candidate;
        }

        return "...";
    }

    private float NameWidth(string value)
    {
        return text.GetPreferredValues("<size=" + nameSizePercent + "%>" + value + "</size>").x;
    }

    private void Resize()
    {
        float innerMax = maxWidth - padding.x * 2f;
        var preferred = text.GetPreferredValues(text.text, innerMax, 0f);
        float width = Mathf.Min(preferred.x, innerMax);
        var size = new Vector2(width + padding.x * 2f, preferred.y + padding.y * 2f);
        panel.sizeDelta = size;

        var textRect = text.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = padding;
        textRect.offsetMax = -padding;
    }

    private void Place(bool resetPivot)
    {
        if (_item == null || _area == null)
            return;

        var target = (_item.sourceSlot != null ? _item.sourceSlot.transform : _item.transform) as RectTransform;
        if (target == null)
            return;

        var rect = target.rect;
        Vector2 top = _area.InverseTransformPoint(target.TransformPoint(new Vector3(rect.center.x, rect.yMax)));
        Vector2 bottom = _area.InverseTransformPoint(target.TransformPoint(new Vector3(rect.center.x, rect.yMin)));

        var area = _area.rect;
        var size = panel.sizeDelta;

        bool above = top.y + slotGap + size.y <= area.yMax - screenMargin;
        var pivot = new Vector2(0.5f, above ? 0f : 1f);
        Vector2 local = above ? top + Vector2.up * slotGap : bottom - Vector2.up * slotGap;

        float halfWidth = size.x * 0.5f;
        local.x = Mathf.Clamp(local.x, area.xMin + screenMargin + halfWidth, area.xMax - screenMargin - halfWidth);

        if (resetPivot || panel.pivot != pivot)
        {
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = pivot;
        }

        _basePosition = local - area.center;
        panel.anchoredPosition = _rising ? _basePosition - Vector2.up * _riseOffset : _basePosition;
    }

    private void Show()
    {
        _tween?.Kill();
        bool fromHidden = !_visible || canvasGroup.alpha < 0.01f;
        _visible = true;

        if (fromHidden)
        {
            canvasGroup.alpha = 0f;
            panel.localScale = Vector3.one * startScale;
            _riseOffset = riseDistance;
        }

        _rising = true;
        panel.anchoredPosition = _basePosition - Vector2.up * _riseOffset;

        var seq = DOTween.Sequence().SetUpdate(true).SetTarget(this);
        seq.Append(canvasGroup.DOFade(1f, showDuration).SetEase(Ease.OutQuad));
        seq.Join(panel.DOScale(1f, showDuration).SetEase(Ease.OutBack));
        seq.Join(DOTween.To(() => _riseOffset, x =>
        {
            _riseOffset = x;
            panel.anchoredPosition = _basePosition - Vector2.up * _riseOffset;
        }, 0f, showDuration).SetEase(Ease.OutCubic));
        seq.OnComplete(() => _rising = false);
        _tween = seq;
    }

    private void Hide()
    {
        if (!_visible)
            return;

        _tween?.Kill();
        _visible = false;
        _rising = false;
        _item = null;

        var seq = DOTween.Sequence().SetUpdate(true).SetTarget(this);
        seq.Append(canvasGroup.DOFade(0f, hideDuration).SetEase(Ease.InQuad));
        seq.Join(panel.DOScale(startScale, hideDuration).SetEase(Ease.InQuad));
        _tween = seq;
    }

    private void HideInstant()
    {
        _tween?.Kill();
        _visible = false;
        _rising = false;
        _item = null;
        if (canvasGroup != null)
            canvasGroup.alpha = 0f;
        if (panel != null)
            panel.localScale = Vector3.one;
    }

    private static string Format(float value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static string Hex(Color color)
    {
        return ColorUtility.ToHtmlStringRGBA(color);
    }
}
