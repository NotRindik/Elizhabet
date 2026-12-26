using System;
using System.Collections.Generic;
using AYellowpaper.SerializedCollections;
using Controllers;
using DG.Tweening;
using Sirenix.OdinInspector;
using Systems;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class DragableItem : SerializedMonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    public static event Action<DragableItem> Focused;
    public static event Action<DragableItem> FocusLost;

    public EventSound grabSound;
    public EventSound placeSound;

    public static void Focus(DragableItem item) => Focused?.Invoke(item);
    public static void LoseFocus(DragableItem item) => FocusLost?.Invoke(item);

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!_isDragging)
            Focus(this);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (!_isDragging)
            LoseFocus(this);
    }

    private InventoryItemData _itemData;
    private HealthComponent _healthComponent;

    public InventoryItemData itemData
    {
        get => _itemData;
        set
        {
            _itemData = value;
            UpdateQuantity(_itemData.Item.Count);
            ApplyStickerVisuals();
        }
    }

    [TabGroup("References", "UI")]
    [SerializeField] private Slider slider;
    [TabGroup("References", "UI")]
    [SerializeField] private Image sliderfill;
    [TabGroup("References", "UI")]
    [SerializeField] private TextMeshProUGUI tmPro;
    [TabGroup("References", "UI")]
    public Image image;

    [TabGroup("References", "Canvas Groups")]
    [SerializeField] private CanvasGroup rootCanvasGroup;
    [TabGroup("References", "Canvas Groups")]
    [SerializeField] private CanvasGroup stickerCanvasGroup;
    [TabGroup("References", "Canvas Groups")]
    [SerializeField] private Image stickerBackgroundImage;

    [TabGroup("Drag", "Follow")]
    [SerializeField] private float followSmoothTime = 0.08f;

    [TabGroup("Drag", "Sway")]
    [SerializeField] private float swayAmount = 0.01f;
    [TabGroup("Drag", "Sway")]
    [SerializeField] private float maxSwayAngle = 20f;
    [TabGroup("Drag", "Sway")]
    [SerializeField] private float swayStiffness = 120f;
    [TabGroup("Drag", "Sway")]
    [SerializeField] private float swayDamping = 8f;

    [TabGroup("Drag", "Context")]
    [SerializeField] private Vector3 beltScale = Vector3.one * 1.5f;
    [TabGroup("Drag", "Context")]
    [SerializeField] private Vector3 bookScale = Vector3.one * 1.2f;
    [TabGroup("Drag", "Context")]
    [SerializeField] private Vector3 slotScale = Vector3.one;
    [TabGroup("Drag", "Context")]
    [SerializeField] private float contextTweenDuration = 0.15f;
    [TabGroup("Drag", "Context")]
    [SerializeField] private LayerMask uiRaycastMask;

    [TabGroup("Sticker", "Color")]
    [DictionaryDrawerSettings(KeyLabel = "Type", ValueLabel = "Color")]
    [SerializeField] private Dictionary<ItemCategory, Color> stickerColorsByType;
    [TabGroup("Sticker", "Color")]
    [SerializeField] private Color defaultStickerColor = Color.white;
    [TabGroup("Sticker", "Sprites")]
    [SerializeField] private Sprite[] stickerSpriteVariations;

    [TabGroup("Sticker", "Rotation")]
    [MinMaxSlider(-90, 90)]
    [SerializeField] private Vector2 stickerRotationRange = new Vector2(-8f, 8f);

    [HideInInspector] public int currPage;
    [HideInInspector] public int slotIndex;
    [HideInInspector] public SlotBase sourceSlot;
    [HideInInspector, NonSerialized] public Action OnClick;
    public bool IsAnimating => dragAnim != null && dragAnim.IsActive();
    private Transform _parentAfterDrag;
    public Transform parentAfterDrag
    {
        get => _parentAfterDrag;
        set
        {
            if (value == transform.parent)
            {
                _parentAfterDrag = value;
                transform.localPosition = Vector3.zero;
                return;
            }
            
            if (_parentAfterDrag != value)
            {
                _parentAfterDrag = value;
                StartDragAnimation();
            }
        }
    }

    private RectTransform _rectTransform;
    private Canvas _canvas;

    private Tween dragAnim;
    private Tween _scaleTween;
    private Tween _stickerFadeTween;
    private Tween _rotationTween;

    private Vector3 _dragTargetPosition;
    private Vector3 _followVelocity;
    private bool _isDragging;
    private bool? _lastBeltState;
    private Sprite _cachedSticker;
    private bool _stickerPicked;

    private float _baseAngle;
    private float _swayAngle;
    private float _swayVelocity;

    private readonly List<RaycastResult> _raycastBuffer = new();
    private PointerEventData _lastPointer;

    private static readonly HashSet<DragableItem> Busy = new();
    private static readonly List<DragableItem> ResolveBuffer = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetBusy() => Busy.Clear();

    public static void ResolveAll()
    {
        for (int pass = 0; pass < 4 && Busy.Count > 0; pass++)
        {
            ResolveBuffer.Clear();
            ResolveBuffer.AddRange(Busy);
            foreach (var item in ResolveBuffer)
            {
                if (item != null)
                    item.ResolveNow();
                else
                    Busy.Remove(item);
            }
        }
        ResolveBuffer.Clear();
    }

    public void ResolveNow()
    {
        if (_isDragging)
        {
            if (_lastPointer != null)
                DropUnderPointer(_lastPointer);

            if (_isDragging)
                OnEndDrag(null);
        }

        if (dragAnim != null && dragAnim.IsActive())
            dragAnim.Complete(true);

        _scaleTween?.Complete();
        _stickerFadeTween?.Complete();
        _rotationTween?.Complete();
        _swayAngle = 0f;
        _swayVelocity = 0f;
        ApplyRotation();

        Busy.Remove(this);
    }

    private void DropUnderPointer(PointerEventData pointer)
    {
        _raycastBuffer.Clear();
        EventSystem.current.RaycastAll(pointer, _raycastBuffer);

        foreach (var hit in _raycastBuffer)
        {
            if (hit.gameObject == null || hit.gameObject == gameObject) continue;
            ExecuteEvents.ExecuteHierarchy(hit.gameObject, pointer, ExecuteEvents.dropHandler);
            return;
        }
    }

    private void Awake()
    {
        _baseAngle = Mathf.DeltaAngle(0f, transform.localEulerAngles.z);
    }

    private void Start()
    {
        name = itemData.Item.itemName;
        itemData.Item.OnQuantityChange += UpdateQuantity;

        _rectTransform = transform as RectTransform;
        _canvas = GetComponentInParent<Canvas>();
    }

    private void ApplyStickerVisuals()
    {
        if (stickerBackgroundImage == null || _itemData?.Item == null)
            return;

        stickerBackgroundImage.color = GetTypeColor(ResolveItemType(_itemData.Item));

        if (!_stickerPicked)
        {
            _cachedSticker = PickRandomSticker();
            _stickerPicked = true;
        }

        stickerBackgroundImage.sprite = _cachedSticker;
    }

    private Sprite PickRandomSticker()
    {
        if (stickerSpriteVariations == null || stickerSpriteVariations.Length == 0)
            return null;

        return stickerSpriteVariations[UnityEngine.Random.Range(0, stickerSpriteVariations.Length)];
    }

    public Color GetTypeColor(ItemCategory type)
    {
        return stickerColorsByType != null && stickerColorsByType.TryGetValue(type, out var color)
            ? color
            : defaultStickerColor;
    }

    private static ItemCategory ResolveItemType(ItemStack stack)
    {
        if (stack.GetItemComponent<ArmourItemComponent>() != null)
            return ItemCategory.Armours;
        if (stack.GetItemComponent<WeaponComponent>() != null)
            return ItemCategory.Weapons;

        return ItemCategory.None;
    }

    public void SetVisualContext(bool isBelt)
    {
        _lastBeltState = isBelt;

        ApplyContextScale(isBelt);

        _stickerFadeTween?.Kill();
        _stickerFadeTween = stickerCanvasGroup.DOFade(isBelt ? 0f : 1f, contextTweenDuration).SetUpdate(true);

        RandomizeStickerRotation(isBelt);
    }

    private void ApplyContextScale(bool isBelt)
    {
        _scaleTween?.Kill();
        var target = !_isDragging ? slotScale : isBelt ? beltScale : bookScale;
        _scaleTween = transform.DOScale(target, contextTweenDuration).SetUpdate(true);
    }

    public void RandomizeStickerRotation(bool isBelt)
    {
        float angle = isBelt ? 0f : UnityEngine.Random.Range(stickerRotationRange.x, stickerRotationRange.y);

        _rotationTween?.Kill();
        _rotationTween = DOTween.To(() => _baseAngle, x =>
        {
            _baseAngle = x;
            ApplyRotation();
        }, angle, contextTweenDuration).SetTarget(transform).SetUpdate(true);
    }

    private void Update()
    {
        if (_isDragging)
        {
            _rectTransform.position = Vector3.SmoothDamp(
                _rectTransform.position,
                _dragTargetPosition,
                ref _followVelocity,
                followSmoothTime,
                Mathf.Infinity,
                Time.unscaledDeltaTime
            );
        }

        UpdateSway();
    }

    private void UpdateSway()
    {
        if (!_isDragging && _swayAngle == 0f && _swayVelocity == 0f)
            return;

        float target = 0f;
        if (_isDragging)
        {
            float canvasScale = _canvas != null ? Mathf.Max(_canvas.transform.lossyScale.x, 0.0001f) : 1f;
            float velocityX = _followVelocity.x / canvasScale;
            target = Mathf.Clamp(-velocityX * swayAmount, -maxSwayAngle, maxSwayAngle);
        }

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        float acceleration = (target - _swayAngle) * swayStiffness - _swayVelocity * swayDamping;
        _swayVelocity += acceleration * dt;
        _swayAngle += _swayVelocity * dt;

        if (!_isDragging && Mathf.Abs(_swayAngle) < 0.01f && Mathf.Abs(_swayVelocity) < 0.01f)
        {
            _swayAngle = 0f;
            _swayVelocity = 0f;
        }

        ApplyRotation();
    }

    private void ApplyRotation()
    {
        transform.localRotation = Quaternion.Euler(0f, 0f, _baseAngle + _swayAngle);
    }

    public void UpdateQuantity(int quantity)
    {
        if (_healthComponent == null)
        {
            _healthComponent = itemData.Item.GetItemComponent<HealthComponent>();
            _healthComponent.OnCurrHealthDataChanged += UpdateSlider;
        }

        tmPro.text = quantity > 1 ? $"{quantity}" : string.Empty;
    }

    public void UpdateSlider(float health)
    {
        if (_healthComponent == null)
            _healthComponent = itemData.Item.GetItemComponent<HealthComponent>();

        slider.maxValue = _healthComponent.maxHealth;
        slider.value = health;
        var percent = slider.value / slider.maxValue;

        sliderfill.color = percent < 0.8f
            ? new Color32(255, (byte)(255 * percent), 0, (byte)(120 * (1.3f - percent)))
            : new Color32(255, (byte)(255 * percent), 0, 0);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        Focus(this);
        _lastPointer = eventData;
        BeginDragCore(ResolveBeltUnderCursor(eventData));
    }

    public bool IsDragging => _isDragging;

    public void BeginExternalDrag(bool belt)
    {
        _lastPointer = null;
        BeginDragCore(belt);
    }

    public void MoveExternalDrag(Vector3 worldPosition, bool belt)
    {
        _dragTargetPosition = worldPosition;
        if (belt != _lastBeltState)
            SetVisualContext(belt);
    }

    public void EndExternalDrag()
    {
        OnEndDrag(null);
    }

    private void BeginDragCore(bool? beltUnderCursor)
    {
        if (dragAnim != null && dragAnim.IsActive())
        {
            dragAnim.Kill();
            transform.SetParent(_parentAfterDrag);
        }

        UISound.Play(grabSound);
        parentAfterDrag = transform.parent;
        transform.SetParent(transform.root);
        transform.SetAsLastSibling();
        rootCanvasGroup.blocksRaycasts = false;

        _isDragging = true;
        Busy.Add(this);
        _dragTargetPosition = _rectTransform.position;
        _followVelocity = Vector3.zero;

        var belt = beltUnderCursor ?? _lastBeltState;
        if (!belt.HasValue) return;

        if (belt == _lastBeltState)
            ApplyContextScale(belt.Value);
        else
            SetVisualContext(belt.Value);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!_isDragging) return;

        _lastPointer = eventData;
        RectTransform canvasRect = _canvas.transform as RectTransform;
        if (RectTransformUtility.ScreenPointToWorldPointInRectangle(canvasRect, eventData.position, eventData.pressEventCamera, out Vector3 worldPosition))
        {
            _dragTargetPosition = worldPosition;
        }

        UpdateVisualContextUnderCursor(eventData);
    }

    private void UpdateVisualContextUnderCursor(PointerEventData eventData)
    {
        var foundBelt = ResolveBeltUnderCursor(eventData);
        if (foundBelt.HasValue && foundBelt != _lastBeltState)
        {
            SetVisualContext(foundBelt.Value);
        }
    }

    private bool? ResolveBeltUnderCursor(PointerEventData eventData)
    {
        _raycastBuffer.Clear();
        EventSystem.current.RaycastAll(eventData, _raycastBuffer);

        bool? foundBelt = null;
        foreach (var hit in _raycastBuffer)
        {
            if (hit.gameObject == gameObject) continue;
            if ((uiRaycastMask.value & (1 << hit.gameObject.layer)) == 0) continue;

            var window = hit.gameObject.GetComponentInParent<InventoryWindowController>();
            if (window != null)
            {
                foundBelt = !window.IsOpen || !window.UsesBookStyle;
                break;
            }

            foundBelt = true;
            break;
        }

        return foundBelt;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!_isDragging) return;

        if (eventData != null && sourceSlot != null && ShouldDropToWorld(eventData))
        {
            _isDragging = false;
            _lastPointer = null;
            rootCanvasGroup.blocksRaycasts = true;
            Busy.Remove(this);
            sourceSlot.DropToWorld(this);
            return;
        }

        _isDragging = false;
        _lastPointer = null;
        UISound.Play(placeSound);
        StartDragAnimation();
        rootCanvasGroup.blocksRaycasts = true;
    }

    private bool ShouldDropToWorld(PointerEventData eventData)
    {
        if (!InventoryWindowController.AnyOpen)
            return false;

        _raycastBuffer.Clear();
        EventSystem.current.RaycastAll(eventData, _raycastBuffer);
        foreach (var hit in _raycastBuffer)
        {
            if (hit.gameObject == null || hit.gameObject == gameObject) continue;
            if (ExecuteEvents.GetEventHandler<IDropHandler>(hit.gameObject) != null)
                return false;
        }

        return !InventoryWindowController.IsOverOpenWindow(eventData.position, _raycastBuffer);
    }

    public void StartDragAnimation()
    {
        dragAnim?.Kill();
        Busy.Add(this);

        if (!_isDragging)
            ApplyContextScale(_lastBeltState ?? false);

        dragAnim = transform.DOMove(parentAfterDrag.transform.position, 0.2f).SetUpdate(true).OnComplete(
            () =>
            {
                transform.SetParent(parentAfterDrag.transform);
                if (!_isDragging) Busy.Remove(this);
                _scaleTween?.Kill();
                transform.localScale = slotScale;

                var ownerSlot = parentAfterDrag.GetComponentInParent<SlotBase>();
                if (ownerSlot != null)
                    SetVisualContext(ownerSlot.UsesBeltVisual);
            });
    }

    private void OnDestroy()
    {
        Busy.Remove(this);
        dragAnim?.Kill();
        _scaleTween?.Kill();
        _stickerFadeTween?.Kill();
        _rotationTween?.Kill();

        itemData.Item.OnQuantityChange -= UpdateQuantity;
        _healthComponent.OnCurrHealthDataChanged -= UpdateSlider;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        OnClick?.Invoke();
    }
}

public class InventoryItemData
{
    public ItemStack Item;
    public int PageIndex;
    public int SlotIndex;

    public InventoryItemData(ItemStack stack, int page, int slot)
    {
        Item = stack;
        PageIndex = page;
        SlotIndex = slot;
    }
}