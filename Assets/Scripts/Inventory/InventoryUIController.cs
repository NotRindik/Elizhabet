using System.Collections;
using Controllers;
using DG.Tweening;
using Systems;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Controllers
{
    public class InventoryUIController : UIController
    {
        public PlayerController playerController => ContextManager.Instance.player;
        private InventoryComponent _inventoryComponent;

        public ManaVisualComponent manaVisualComponent;
        private ManaVisualSystem _manaVisualSystem;
        private HolderSystem _holderSystem;

        public HolderComponent holderComponent = new HolderComponent();

        private ManaComponent manaComponent;

        protected void Start()
        {
            _inventoryComponent = playerController.GetControllerComponent<InventoryComponent>();

            manaComponent = playerController.GetControllerComponent<ManaComponent>();

            AddControllerComponent(_inventoryComponent);
            AddControllerComponent(manaComponent);


            _holderSystem = new HolderSystem();
            _holderSystem.Initialize(this);
            _manaVisualSystem = new ManaVisualSystem();
            _manaVisualSystem.Initialize(this);

        }
    }

}
namespace Systems
{
    using System;
    using UnityEngine.UI;

    public class ManaVisualSystem : BaseSystem, IDisposable
    {
        private ManaVisualComponent _manaVisual;
        private ManaComponent _manaComponent;

        public void Dispose()
        {
            _manaComponent.OnCurrManaDataChanged -= OnManaDataChange;

        }

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _manaVisual = owner.GetControllerComponent<ManaVisualComponent>();
            _manaComponent = owner.GetControllerComponent<ManaComponent>();
            _manaComponent.OnCurrManaDataChanged += OnManaDataChange;


            var slider = _manaVisual.manaSlider;

            slider.fillAmount = (float)_manaComponent.CurrMana / _manaComponent.MaxMana;
        }

        public void OnManaDataChange(float curr)
        {
            var slider = _manaVisual.manaSlider;
            slider.fillAmount = (float)_manaComponent.CurrMana / _manaComponent.MaxMana;
        }
    }

    [System.Serializable]
    public class ManaVisualComponent : IComponent
    {
        public Image manaSlider;
    }

    public class HolderSystem: BaseSystem,IDisposable
    {
        private HolderComponent _holderComponent;
        private Image sliderImageCache;
        private InventoryComponent _inventoryComponent;
        private const float DURABILITY_TWEEN_TIME = 0.25f;
        private Tween _durabilityTween;
        private Tween _slideTween;
        private Tween _neighbourTween;
        private Tween _centerTween;

        private Image[] _slots;
        private int _centerSlot;
        private float _offset;
        private float _neighbourVisibility;
        private float _centerFade = 1f;
        private float _centerPop = 1f;

        private ItemStack _currentStack;
        private HealthComponent _currentHealth;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _inventoryComponent = owner.GetControllerComponent<InventoryComponent>();
            _holderComponent = owner.GetControllerComponent<HolderComponent>();
            _inventoryComponent.OnActiveStackChange += Update;
            sliderImageCache = _holderComponent.durabilitySlider.fillRect.GetComponentInChildren<Image>();

            _slots = _holderComponent.carouselSlots != null && _holderComponent.carouselSlots.Length > 0
                ? _holderComponent.carouselSlots
                : new[] { _holderComponent.itemHolder };
            _centerSlot = _slots.Length / 2;
            foreach (var slot in _slots)
                if (slot != null)
                    slot.raycastTarget = false;

            var active = _inventoryComponent.ActiveStack;
            FillSlots(active);
            ApplyCarousel();
            if (active != null)
                SubscribeTo(active);
            else
                HideHolder();

            OnUpdate();
        }

        public void Update(ItemStack activeItem, ItemStack prevItem)
        {
            if (_holderComponent == null || sliderImageCache == null)
                return;

            int direction = SwitchDirection(activeItem, prevItem);

            UnsubscribeCurrent();
            FillSlots(activeItem);

            if (direction != 0)
            {
                Slide(direction);
                ShowNeighbours();
            }
            else
            {
                PopCenter();
            }

            if (activeItem == null)
            {
                HideHolder();
                return;
            }

            SubscribeTo(activeItem);
        }

        private int SwitchDirection(ItemStack activeItem, ItemStack prevItem)
        {
            var hotBar = _inventoryComponent.hotBar.Raw;
            int oldIndex = prevItem != null ? hotBar.IndexOf(prevItem) : -1;
            int newIndex = activeItem != null ? hotBar.IndexOf(activeItem) : -1;

            if (prevItem != null && oldIndex < 0)
                return 0;
            if (activeItem != null && newIndex < 0)
                return 0;
            return Math.Sign(newIndex - oldIndex);
        }

        private ItemStack FindNeighbour(int fromIndex, int step)
        {
            var hotBar = _inventoryComponent.hotBar;
            for (int i = fromIndex + step; i >= 0 && i < hotBar.Count; i += step)
            {
                var stack = hotBar[i];
                if (stack != null && stack.Count > 0)
                    return stack;
            }
            return null;
        }

        private void FillSlots(ItemStack active)
        {
            var hotBar = _inventoryComponent.hotBar.Raw;
            int activeIndex = active != null ? hotBar.IndexOf(active) : -1;

            SetSlot(_centerSlot, active);

            int index = activeIndex;
            for (int slot = _centerSlot - 1; slot >= 0; slot--)
            {
                var stack = index >= 0 ? FindNeighbour(index, -1) : null;
                SetSlot(slot, stack);
                index = stack != null ? hotBar.IndexOf(stack) : -1;
            }

            index = activeIndex;
            bool chainBroken = false;
            for (int slot = _centerSlot + 1; slot < _slots.Length; slot++)
            {
                var stack = chainBroken ? null : FindNeighbour(index, 1);
                SetSlot(slot, stack);
                if (stack == null)
                    chainBroken = true;
                else
                    index = hotBar.IndexOf(stack);
            }
        }

        private void SetSlot(int slot, ItemStack stack)
        {
            var image = _slots[slot];
            if (image == null)
                return;

            var icon = stack != null ? stack.GetItemComponentFromConfig<ItemComponent>().itemIcon : null;
            image.sprite = icon;
            if (icon != null)
                image.SetNativeSize();
        }

        private void Slide(int direction)
        {
            _slideTween?.Kill();
            _centerTween?.Kill();
            _centerFade = 1f;
            _centerPop = 1f;

            _offset = -direction * _holderComponent.slideDistance;
            ApplyCarousel();
            _slideTween = DOTween.To(() => _offset, x => _offset = x, 0f, _holderComponent.slideDuration)
                .SetEase(Ease.OutCubic)
                .SetUpdate(true)
                .OnUpdate(ApplyCarousel)
                .OnComplete(ApplyCarousel);
        }

        private void ShowNeighbours()
        {
            float fade = _holderComponent.neighbourFade;
            _neighbourTween?.Kill();

            var seq = DOTween.Sequence().SetUpdate(true);
            seq.Append(DOTween.To(() => _neighbourVisibility, x => _neighbourVisibility = x, 1f, fade).SetEase(Ease.OutQuad));
            seq.AppendInterval(_holderComponent.neighbourShowTime);
            seq.Append(DOTween.To(() => _neighbourVisibility, x => _neighbourVisibility = x, 0f, fade).SetEase(Ease.InQuad));
            seq.OnUpdate(ApplyCarousel);
            seq.OnComplete(ApplyCarousel);
            _neighbourTween = seq;
        }

        private void PopCenter()
        {
            _slideTween?.Kill();
            _offset = 0f;
            _centerTween?.Kill();

            _centerFade = 0f;
            _centerPop = _holderComponent.shrinkScale;
            ApplyCarousel();

            var seq = DOTween.Sequence().SetUpdate(true);
            seq.Append(DOTween.To(() => _centerFade, x => _centerFade = x, 1f, _holderComponent.slideDuration).SetEase(Ease.OutQuad));
            seq.Join(DOTween.To(() => _centerPop, x => _centerPop = x, 1f, _holderComponent.slideDuration).SetEase(Ease.OutBack));
            seq.OnUpdate(ApplyCarousel);
            seq.OnComplete(ApplyCarousel);
            _centerTween = seq;
        }

        private void ApplyCarousel()
        {
            float spacing = Mathf.Max(_holderComponent.slideDistance, 0.001f);
            float neighbourAlpha = _holderComponent.neighbourAlpha * _neighbourVisibility;
            float shrink = _holderComponent.shrinkScale;

            for (int i = 0; i < _slots.Length; i++)
            {
                var image = _slots[i];
                if (image == null)
                    continue;

                float y = -(i - _centerSlot) * spacing + _offset;
                float distance = Mathf.Abs(y) / spacing;

                float alpha;
                float scale;
                if (distance <= 1f)
                {
                    alpha = Mathf.Lerp(1f, neighbourAlpha, distance);
                    scale = Mathf.Lerp(1f, shrink, distance);
                }
                else
                {
                    float t = Mathf.Clamp01(distance - 1f);
                    alpha = Mathf.Lerp(neighbourAlpha, 0f, t);
                    scale = shrink;
                }

                if (i == _centerSlot)
                {
                    alpha *= _centerFade;
                    scale *= _centerPop;
                }

                if (image.sprite == null)
                    alpha = 0f;

                var rect = image.rectTransform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, y);
                rect.localScale = new Vector3(scale, scale, 1f);
                var color = image.color;
                color.a = alpha;
                image.color = color;
            }
        }

        private void SubscribeTo(ItemStack stack)
        {
            _currentStack = stack;
            _currentHealth = stack.GetItemComponent<HealthComponent>();

            stack.OnQuantityChange += HandleQuantityChange;
            UpdateQuantityText(stack.Count);

            if (_currentHealth != null)
            {
                _currentHealth.OnCurrHealthDataChanged += UpdateDurabilitySlider;
                _holderComponent.durabilitySlider.maxValue = _currentHealth.maxHealth;
                UpdateDurabilitySliderImmediate(_currentHealth.currHealth);
            }
        }

        private void UnsubscribeCurrent()
        {
            _durabilityTween?.Kill();

            if (_currentStack == null)
                return;

            _currentStack.OnQuantityChange -= HandleQuantityChange;

            if (_currentHealth != null)
                _currentHealth.OnCurrHealthDataChanged -= UpdateDurabilitySlider;

            _currentStack = null;
            _currentHealth = null;
        }

        private void HandleQuantityChange(int quantity)
        {
            UpdateQuantityText(quantity);

            if (quantity <= 0)
            {
                UnsubscribeCurrent();
                HideHolder();
            }
        }

        private void HideHolder()
        {
            _durabilityTween?.Kill();
            _holderComponent.durabilitySlider.transform.DOKill();
            _holderComponent.durabilitySlider.transform.localScale = Vector3.one;
            _holderComponent.durabilitySlider.value = _holderComponent.durabilitySlider.maxValue;
            sliderImageCache.DOKill();
            sliderImageCache.DOFade(0f, 0.15f);

            _holderComponent.itemQuantityText.text = "";
        }

        public void UpdateQuantityText(int quantity)
        {
            _holderComponent.itemQuantityText.text =
                quantity > 1 ? quantity.ToString() : "";

            _holderComponent.itemQuantityText.transform.DOKill();

            _holderComponent.itemQuantityText.transform.localScale = Vector3.one;

            _holderComponent.itemQuantityText.transform
                .DOPunchScale(Vector3.one * 0.15f, 0.15f);
        }

        public void UpdateDurabilitySliderImmediate(float health)
        {
            _holderComponent.durabilitySlider.value = health;
            SliderColoringUpdate();
        }

        public void UpdateDurabilitySlider(float health)
        {
            _durabilityTween?.Kill();
            _durabilityTween = DOTween.To(
                    () => _holderComponent.durabilitySlider.value,
                    x =>
                    {
                        _holderComponent.durabilitySlider.value = x;
                        SliderColoringUpdate();
                    },
                    health,
                    DURABILITY_TWEEN_TIME
                )
                .SetEase(Ease.OutQuad);
        }

        private void SliderColoringUpdate()
        {
            float percent = _holderComponent.durabilitySlider.value /
                            _holderComponent.durabilitySlider.maxValue;

            if (percent < 0.8f)
            {
                sliderImageCache.color = new Color32(
                    255,
                    (byte)(255 * percent),
                    0,
                    (byte)(120 * (1.3f - percent))
                );

                if (percent < 0.15f)
                {
                    _holderComponent.durabilitySlider.transform.DOKill();

                    _holderComponent.durabilitySlider.transform
                        .DOPunchScale(Vector3.one * 0.05f, 0.15f);
                }
            }
            else
            {
                sliderImageCache.color = new Color32(255, (byte)(255 * percent), 0, 0);
            }
        }
        public void Dispose()
        {
            if (_inventoryComponent != null)
                _inventoryComponent.OnActiveStackChange -= Update;

            UnsubscribeCurrent();
            _slideTween?.Kill();
            _neighbourTween?.Kill();
            _centerTween?.Kill();
        }
    }


    [System.Serializable]
    public class HolderComponent: IComponent
    {
        public Image itemHolder;
        public TextMeshProUGUI itemQuantityText;
        public Slider durabilitySlider;

        public Image[] carouselSlots;

        public float slideDistance = 90f;
        public float slideDuration = 0.28f;
        public float shrinkScale = 0.6f;
        public float neighbourAlpha = 0.45f;
        public float neighbourShowTime = 1f;
        public float neighbourFade = 0.3f;
    }
}
