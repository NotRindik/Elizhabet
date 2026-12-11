using System.Globalization;
using System.Text;
using Controllers;
using DG.Tweening;
using Systems;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public class ItemInfoNotebook : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Header("References")]
    [SerializeField] private RectTransform notebook;
    [SerializeField] private TMP_Text text;
    [SerializeField] private CanvasGroup canvasGroup;

    [Header("Size")]
    [SerializeField] private float minHeight = 220f;
    [SerializeField] private float maxHeight = 460f;

    [Header("Text")]
    [SerializeField] private int nameSizePercent = 115;

    [Header("Tags")]
    [SerializeField] private DragableItem typeColorSource;
    [SerializeField, Range(0f, 0.9f)] private float markAlpha = 0.35f;
    [SerializeField] private float minMarkContrast = 4.5f;
    [SerializeField] private int maxTags = 3;

    private enum Stat { Damage, Crit, Penetration, AttackSpeed, ManaCost, Cooldown, Protection, Durability }

    private static string ComponentLabel(object source) => source switch
    {
        WeaponComponent => "Weapon",
        ArmourItemComponent => "Armour",
        ModificatorItemComponent => "Modificator",
        TwoHandedMeleeWeapon => "Two-handed",
        OneHandedWeapon => "One-handed",
        ShootableWeapon => "Ranged",
        ThrowableWeapon => "Throwable",
        _ => null
    };

    private static string StatLabel(Stat stat) => stat switch
    {
        Stat.Damage => "Damage",
        Stat.Crit => "Crit",
        Stat.Penetration => "Penetration",
        Stat.AttackSpeed => "Attack speed",
        Stat.ManaCost => "Mana cost",
        Stat.Cooldown => "Cooldown",
        Stat.Protection => "Protection",
        Stat.Durability => "Durability",
        _ => stat.ToString()
    };

    private static Color StatInk(Stat stat) => stat switch
    {
        Stat.Damage => new Color32(229, 57, 53, 255),
        Stat.Crit => new Color32(213, 0, 50, 255),
        Stat.Penetration => new Color32(245, 124, 0, 255),
        Stat.AttackSpeed => new Color32(0, 151, 167, 255),
        Stat.ManaCost => new Color32(30, 111, 229, 255),
        Stat.Cooldown => new Color32(92, 77, 214, 255),
        Stat.Protection => new Color32(46, 158, 68, 255),
        Stat.Durability => DurabilityHighInk,
        _ => LabelInk
    };

    private static Color RarityInk(RarityComponent.Rarity rarity) => rarity switch
    {
        RarityComponent.Rarity.Common => new Color32(214, 214, 214, 255),
        RarityComponent.Rarity.Uncommon => new Color32(58, 58, 222, 255),
        RarityComponent.Rarity.Rare => new Color32(76, 214, 76, 255),
        RarityComponent.Rarity.Elite => new Color32(214, 72, 72, 255),
        RarityComponent.Rarity.Epic => new Color32(204, 48, 184, 255),
        RarityComponent.Rarity.Legendary => new Color32(255, 122, 0, 255),
        RarityComponent.Rarity.Cult => new Color32(255, 255, 64, 255),
        RarityComponent.Rarity.Cum => new Color32(255, 255, 244, 255),
        RarityComponent.Rarity.Cursed => new Color32(38, 38, 38, 255),
        _ => LabelInk
    };

    private static readonly Color NameInk = new Color32(46, 42, 79, 255);
    private static readonly Color LabelInk = new Color32(74, 68, 112, 255);
    private static readonly Color DescriptionInk = new Color32(47, 107, 196, 255);
    private static readonly Color PaperColor = new Color32(240, 224, 196, 255);
    private static readonly Color MarkDarkInk = new Color32(34, 30, 51, 255);
    private static readonly Color TagColor = new Color32(111, 143, 217, 255);
    private static readonly Color DurabilityHighInk = new Color32(46, 158, 68, 255);
    private static readonly Color DurabilityMidInk = new Color32(240, 154, 0, 255);
    private static readonly Color DurabilityLowInk = new Color32(229, 57, 53, 255);

    private readonly System.Collections.Generic.List<(string label, Color color)> _tags = new();

    [Header("Appear")]
    [SerializeField] private float flyOffset = 320f;
    [SerializeField] private float flyDuration = 0.35f;
    [SerializeField] private float startScale = 1.2f;
    [SerializeField] private float startAngle = -10f;
    [SerializeField] private float settleDuration = 0.15f;
    [SerializeField] private float wobbleAngle = 6f;
    [SerializeField] private float wobbleDuration = 0.35f;
    [SerializeField] private float changePunch = 0.04f;

    [Header("Disappear")]
    [SerializeField] private float hideDelay = 2f;
    [SerializeField] private float hideDuration = 0.25f;

    private readonly StringBuilder _builder = new();
    private float _verticalInsets;
    private ItemStack _shown;

    private CanvasGroup _group;
    private BookController _book;
    private Vector2 _homePos;
    private Tween _animTween;
    private DragableItem _focusedItem;
    private bool _hovered;
    private bool _visible;
    private bool _pointerOver;
    private float _hideTimer;

    public void OnPointerEnter(PointerEventData eventData) => _pointerOver = true;

    public void OnPointerExit(PointerEventData eventData) => _pointerOver = false;

    private void Awake()
    {
        if (notebook == null)
            notebook = (RectTransform)transform;
        if (text == null)
            text = GetComponentInChildren<TMP_Text>(true);

        _group = canvasGroup != null ? canvasGroup : notebook.GetComponent<CanvasGroup>();
        if (_group == null)
            _group = notebook.gameObject.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _group.interactable = false;

        _book = GetComponentInParent<BookController>(true);
        if (_book == null)
            _book = FindFirstObjectByType<BookController>(FindObjectsInactive.Include);

        _homePos = notebook.anchoredPosition;
        _verticalInsets = notebook.rect.height - text.rectTransform.rect.height;
        Show(null);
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
        _animTween?.Kill();
    }

    private void Update()
    {
        if (_shown != null && _shown.Count == 0)
            Show(null);

        if (!_visible)
            return;

        if (_book != null && !_book.IsOpen)
        {
            HideInstant();
            return;
        }

        if (_shown == null)
        {
            AnimateHide();
            return;
        }

        bool dragging = _focusedItem != null && _focusedItem.IsDragging;
        if (_hovered || dragging || _pointerOver)
        {
            _hideTimer = hideDelay;
            return;
        }

        _hideTimer -= Time.unscaledDeltaTime;
        if (_hideTimer <= 0f)
            AnimateHide();
    }

    private void OnFocused(DragableItem item)
    {
        if (item == null)
            return;
        if (_book != null && !_book.IsOpen)
            return;

        _focusedItem = item;
        _hovered = true;
        _hideTimer = hideDelay;

        var stack = item.itemData?.Item;
        bool changed = !ReferenceEquals(stack, _shown);
        Show(stack);

        if (_shown == null)
            return;

        if (!_visible)
            AnimateShow();
        else if (changed)
            PunchChange();
    }

    private void OnFocusLost(DragableItem item)
    {
        if (item != null && item != _focusedItem)
            return;

        _hovered = false;
        _hideTimer = hideDelay;
    }

    public void Show(ItemStack stack)
    {
        if (stack != null && stack.Count == 0)
            stack = null;

        _shown = stack;
        text.text = stack != null ? Build(stack) : string.Empty;
        Resize();
    }

    private void AnimateShow()
    {
        _animTween?.Kill();
        _visible = true;
        _group.blocksRaycasts = true;

        bool fromHidden = _group.alpha < 0.01f;
        if (fromHidden)
        {
            notebook.anchoredPosition = _homePos + Vector2.right * flyOffset;
            notebook.localScale = Vector3.one * startScale;
            notebook.localEulerAngles = new Vector3(0f, 0f, startAngle);
        }

        var seq = DOTween.Sequence().SetUpdate(true).SetTarget(this);
        seq.Append(notebook.DOAnchorPos(_homePos, flyDuration).SetEase(Ease.OutCubic));
        seq.Join(_group.DOFade(1f, flyDuration * 0.6f).SetEase(Ease.OutQuad));
        seq.Join(notebook.DOLocalRotate(Vector3.zero, flyDuration).SetEase(Ease.OutCubic));
        seq.Append(notebook.DOScale(1f, settleDuration).SetEase(Ease.OutBack));
        seq.Append(notebook.DOPunchRotation(new Vector3(0f, 0f, wobbleAngle), wobbleDuration, 6, 0.6f));
        _animTween = seq;
    }

    private void PunchChange()
    {
        if (_animTween != null && _animTween.IsActive())
            return;

        notebook.localScale = Vector3.one;
        _animTween = notebook.DOPunchScale(Vector3.one * changePunch, 0.18f, 6, 0.6f).SetUpdate(true).SetTarget(this);
    }

    private void AnimateHide()
    {
        _animTween?.Kill();
        _visible = false;
        _pointerOver = false;
        _group.blocksRaycasts = false;

        var seq = DOTween.Sequence().SetUpdate(true).SetTarget(this);
        seq.Append(notebook.DOAnchorPos(_homePos + Vector2.right * flyOffset, hideDuration).SetEase(Ease.InCubic));
        seq.Join(_group.DOFade(0f, hideDuration).SetEase(Ease.InQuad));
        seq.Join(notebook.DOLocalRotate(new Vector3(0f, 0f, -startAngle), hideDuration).SetEase(Ease.InCubic));
        seq.Join(notebook.DOScale(startScale, hideDuration).SetEase(Ease.InQuad));
        _animTween = seq;
    }

    private void HideInstant()
    {
        _animTween?.Kill();
        _visible = false;
        _hovered = false;
        _pointerOver = false;
        _focusedItem = null;
        if (_group != null)
        {
            _group.alpha = 0f;
            _group.blocksRaycasts = false;
        }
        if (notebook != null)
        {
            notebook.anchoredPosition = _homePos;
            notebook.localScale = Vector3.one;
            notebook.localEulerAngles = Vector3.zero;
        }
    }

    private string Build(ItemStack stack)
    {
        _builder.Clear();

        var prefab = GameResourcesManager.Instance.ItemsDataBase.Get(stack.itemName);
        var weapon = stack.GetItemComponentFromConfig<WeaponComponent>();
        var melee = stack.GetItemComponentFromConfig<MeleeComponent>();
        var armour = stack.GetItemComponentFromConfig<ArmourItemComponent>();
        var modificator = stack.GetItemComponentFromConfig<ModificatorItemComponent>();
        var health = stack.GetItemComponentFromConfig<HealthComponent>();
        var rarity = stack.GetItemComponentFromConfig<RarityComponent>();

        AppendName(ItemText.Name(stack));
        AppendCategory(prefab, weapon, armour, modificator, rarity);

        bool hasStats = false;

        if (weapon != null)
        {
            var damage = weapon.damage;
            hasStats |= AppendStat(Stat.Damage, Format(damage.BaseDamage));
            if (damage.CritChance > 0f)
                hasStats |= AppendStat(Stat.Crit, $"{Format(damage.CritChance * 100f)}% x{Format(damage.CritMultiplier)}");
            if (damage.Penetration > 0f)
                hasStats |= AppendStat(Stat.Penetration, Format(damage.Penetration));
        }

        if (melee != null && melee.attackSpeed > 0f)
            hasStats |= AppendStat(Stat.AttackSpeed, Format(melee.attackSpeed));

        if (prefab is ShootableWeapon shootable && shootable.shootableComponent != null)
        {
            var shoot = shootable.shootableComponent;
            if (shoot.ManaCost > 0f)
                hasStats |= AppendStat(Stat.ManaCost, Format(shoot.ManaCost));
            if (shoot.Cooldown > 0f)
                hasStats |= AppendStat(Stat.Cooldown, $"{Format(shoot.Cooldown)}s");
        }

        if (armour != null)
            hasStats |= AppendStat(Stat.Protection, Format(armour.protection));

        if (health != null && health.maxHealth > 0f)
        {
            var current = stack.GetItemComponent<HealthComponent>();
            float now = current != null ? current.currHealth : health.maxHealth;
            float percent = Mathf.Clamp01(now / health.maxHealth);
            hasStats |= AppendStat(Stat.Durability, $"{Mathf.CeilToInt(now)}/{Mathf.CeilToInt(health.maxHealth)}", DurabilityInk(percent));
        }

        var itemConfig = stack.GetItemComponentFromConfig<ItemComponent>();
        var description = ItemText.Description(itemConfig);
        if (!string.IsNullOrWhiteSpace(description))
        {
            if (hasStats)
                _builder.Append('\n');
            _builder.Append("<align=left><color=#").Append(Hex(DescriptionInk)).Append('>')
                .Append(description.Trim()).Append("</color>");
        }

        while (_builder.Length > 0 && _builder[_builder.Length - 1] == '\n')
            _builder.Length--;

        return _builder.ToString();
    }

    private void AppendName(string itemName)
    {
        _builder.Append("<size=").Append(nameSizePercent).Append("%><color=#").Append(Hex(NameInk)).Append('>')
            .Append(FitName(itemName)).Append("</color></size>\n");
    }

    private string FitName(string itemName)
    {
        float width = text.rectTransform.rect.width;
        if (width <= 0f || NameWidth(itemName) <= width)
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

    private void AppendCategory(Item prefab, WeaponComponent weapon, ArmourItemComponent armour, ModificatorItemComponent modificator, RarityComponent rarity)
    {
        _tags.Clear();

        if (rarity != null)
        {
            string rarityName = RarityComponent.RarityNames.TryGetValue(rarity.rarity, out var n) ? n : rarity.rarity.ToString();
            _tags.Add((rarityName, RarityInk(rarity.rarity)));
        }

        if (weapon != null)
        {
            _tags.Add((ComponentLabel(weapon), TypeInk(ItemCategory.Weapons)));
            if (weapon.weaponType != null)
                _tags.Add((weapon.weaponType.name, TagColor));
            string kind = ComponentLabel(prefab);
            if (!string.IsNullOrEmpty(kind))
                _tags.Add((kind, TagColor));
        }
        else if (armour != null)
        {
            _tags.Add((ComponentLabel(armour), TypeInk(ItemCategory.Armours)));
            _tags.Add((armour.armourPart.ToString(), TagColor));
        }
        else if (modificator != null)
        {
            _tags.Add((ComponentLabel(modificator), TypeInk(ItemCategory.Modificators)));
        }

        if (_tags.Count == 0)
            return;

        float width = text.rectTransform.rect.width;
        string line = string.Empty;
        int placed = 0;
        foreach (var (label, color) in _tags)
        {
            if (placed >= maxTags)
                break;

            string candidate = placed == 0 ? Mark(label, color) : line + " " + Mark(label, color);
            if (placed > 0 && width > 0f && text.GetPreferredValues(candidate).x > width)
                continue;

            line = candidate;
            placed++;
        }

        _builder.Append(line).Append("\n\n");
    }

    private string Mark(string label, Color background)
    {
        var visible = Color.Lerp(PaperColor, background, markAlpha);
        var ink = ReadableInk(background, visible);
        background.a = markAlpha;
        return "<mark=#" + Hex(background) + "><color=#" + Hex(ink) + "> " + label + " </color></mark>";
    }

    private Color TypeInk(ItemCategory category)
    {
        if (typeColorSource == null)
            typeColorSource = ResolveTypeColorSource();
        return typeColorSource != null ? typeColorSource.GetTypeColor(category) : LabelInk;
    }

    private DragableItem ResolveTypeColorSource()
    {
        if (_book != null && _book.inventorySlotsComponent != null)
            return _book.inventorySlotsComponent.itemPrefab;
        return null;
    }

    private static Color DurabilityInk(float percent)
    {
        return percent >= 0.5f
            ? Color.Lerp(DurabilityMidInk, DurabilityHighInk, (percent - 0.5f) * 2f)
            : Color.Lerp(DurabilityLowInk, DurabilityMidInk, percent * 2f);
    }

    private Color ReadableInk(Color hue, Color background)
    {
        hue.a = 1f;
        for (int step = 0; step <= 10; step++)
        {
            var ink = Color.Lerp(hue, MarkDarkInk, step / 10f);
            if (Contrast(background, ink) >= minMarkContrast)
                return ink;
        }
        return MarkDarkInk;
    }

    private static float Contrast(Color a, Color b)
    {
        float la = RelativeLuminance(a);
        float lb = RelativeLuminance(b);
        return (Mathf.Max(la, lb) + 0.05f) / (Mathf.Min(la, lb) + 0.05f);
    }

    private static float RelativeLuminance(Color c)
    {
        var linear = c.linear;
        return 0.2126f * linear.r + 0.7152f * linear.g + 0.0722f * linear.b;
    }

    private static string Hex(Color color)
    {
        return ColorUtility.ToHtmlStringRGBA(color);
    }

    private bool AppendStat(Stat stat, string value) => AppendStat(stat, value, StatInk(stat));

    private bool AppendStat(Stat stat, string value, Color valueInk)
    {
        _builder.Append("<align=left><color=#").Append(Hex(LabelInk)).Append('>').Append(StatLabel(stat)).Append("</color><line-height=0>\n")
            .Append("<align=right><color=#").Append(Hex(valueInk)).Append('>')
            .Append(value).Append("</color><line-height=100%>\n");
        return true;
    }

    private static string Format(float value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private void Resize()
    {
        var textRect = text.rectTransform;
        float width = textRect.rect.width;
        float preferred = text.GetPreferredValues(text.text, width, 0f).y;
        float wanted = preferred + _verticalInsets;
        float height = Mathf.Clamp(wanted, minHeight, maxHeight);

        var size = notebook.sizeDelta;
        size.y = height;
        notebook.sizeDelta = size;

        text.overflowMode = wanted > maxHeight ? TextOverflowModes.Ellipsis : TextOverflowModes.Overflow;
    }
}
