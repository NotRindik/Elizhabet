using System.Collections.Generic;
using DG.Tweening;
using Systems;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class GamepadInventoryNavigator : MonoBehaviour
{
    public BookController book;
    public QuickInventoryController quickInventory;
    public ConceptMapView conceptMap;
    public RectTransform selectionFrame;

    [Header("Navigation")]
    [SerializeField] private float stickThreshold = 0.5f;
    [SerializeField] private float repeatDelay = 0.35f;
    [SerializeField] private float repeatRate = 0.11f;
    [SerializeField] private bool includeButtons = true;

    [Header("Frame")]
    [SerializeField] private Color frameColor = new Color(1f, 0.78f, 0.3f, 1f);
    [SerializeField] private float frameThickness = 3f;
    [SerializeField] private float framePadding = 6f;
    [SerializeField] private float frameMoveDuration = 0.12f;
    [SerializeField] private float frameBreath = 0.06f;

    [Header("Feedback")]
    [SerializeField] private float selectPunch = 0.08f;
    [SerializeField] private float carryLift = 18f;

    private Component _selected;
    private DragableItem _carried;
    private bool _open;
    private Vector2 _heldDir;
    private bool _mapPaused;
    private float _nextRepeat;
    private RectTransform _frame;
    private Tween _frameMove;
    private Tween _frameSize;
    private Tween _frameBreath;
    private Tween _punch;
    private readonly List<InputActionState> _blocked = new();
    private readonly List<Component> _targets = new();
    private readonly List<Button> _buttonsBuffer = new();
    private readonly List<RaycastResult> _hits = new();
    private PointerEventData _pointer;

    private InventoryWindowController _window;

    public static GamepadInventoryNavigator Active { get; private set; }

    private SlotBase SelectedSlot => _selected as SlotBase;

    public bool TryGetFocusScreenPoint(out Vector2 point)
    {
        if (_open && InputDevices.UsingGamepad && _selected != null && _selected.gameObject.activeInHierarchy)
        {
            point = ScreenPos(_selected);
            return true;
        }

        point = default;
        return false;
    }

    private void Awake()
    {
        if (book == null)
            book = GetComponentInParent<BookController>();
        if (quickInventory == null)
            quickInventory = FindFirstObjectByType<QuickInventoryController>(FindObjectsInactive.Include);
    }

    private InventoryWindowController ResolveOpenWindow()
    {
        if (book != null && book.IsOpen)
            return book;
        if (quickInventory != null && quickInventory.IsOpen)
            return quickInventory;
        return null;
    }

    private void OnEnable()
    {
        InputDevices.OnSchemeChanged += OnSchemeChanged;
    }

    private void OnDisable()
    {
        InputDevices.OnSchemeChanged -= OnSchemeChanged;
        Close();
        _window = null;
    }

    private void OnDestroy()
    {
        _frameMove?.Kill();
        _frameSize?.Kill();
        _frameBreath?.Kill();
        _punch?.Kill();
    }

    private void OnSchemeChanged(bool gamepad)
    {
        if (!_open)
            return;
        if (gamepad)
        {
            BlockGameplay(true);
            Select(IsUsable(_selected) ? _selected : InitialTarget(), true);
        }
        else
        {
            CancelCarry();
            SetFrameVisible(false);
        }
    }

    private void Update()
    {
        var window = ResolveOpenWindow();
        if (window != _window)
        {
            Close();
            _window = window;
            if (_window != null)
                Open();
        }

        if (!_open || !InputDevices.UsingGamepad)
            return;

        var pad = Gamepad.current;
        if (pad == null)
            return;

        ClearUnitySelection();

        if (conceptMap && conceptMap.IsOpen)
        {
            if (!_mapPaused)
            {
                _mapPaused = true;
                _heldDir = Vector2.zero;
                CancelCarry();
                SetFrameVisible(false);
            }
            if (pad.buttonEast.wasPressedThisFrame)
                conceptMap.Close();
            return;
        }

        CollectTargets();

        if (_mapPaused)
        {
            _mapPaused = false;
            Select(IsUsable(_selected) && _targets.Contains(_selected) ? _selected : Nearest(_selected), true);
        }

        if (!IsUsable(_selected) || !_targets.Contains(_selected))
            Select(Nearest(_selected), true);

        HandleNavigation(pad);

        if (pad.buttonSouth.wasPressedThisFrame)
            Submit();
        else if (pad.buttonEast.wasPressedThisFrame)
            Cancel();
        else if (pad.buttonNorth.wasPressedThisFrame)
            FastMove();
        else if (pad.buttonWest.wasPressedThisFrame)
            DropToWorld();
        else if (_carried == null && pad.rightShoulder.wasPressedThisFrame)
            Page(true);
        else if (_carried == null && pad.leftShoulder.wasPressedThisFrame)
            Page(false);

        if (_carried != null && SelectedSlot != null)
            _carried.MoveExternalDrag(CarryPoint(SelectedSlot), IsBelt(SelectedSlot));
    }

    private void Open()
    {
        _open = true;
        Active = this;
        if (!InputDevices.UsingGamepad)
            return;
        BlockGameplay(true);
        CollectTargets();
        Select(InitialTarget(), true);
    }

    private void Close()
    {
        if (!_open)
            return;
        _open = false;
        if (Active == this)
            Active = null;
        CancelCarry();
        BlockGameplay(false);
        SetFrameVisible(false);
        _selected = null;
    }

    private void BlockGameplay(bool block)
    {
        if (!block)
        {
            foreach (var s in _blocked)
                s.Enabled = true;
            _blocked.Clear();
            return;
        }

        var state = _window?.InputProvider?.GetState();
        if (state == null)
            return;
        foreach (var s in new[] { state.Interact, state.OnDrop, state.ThrowItem, state.ThrowAlt, state.ThrowHold, state.Previous, state.Next, state.WeaponWheel })
        {
            if (!s.Enabled)
                continue;
            s.Enabled = false;
            _blocked.Add(s);
        }
    }

    private void CollectTargets()
    {
        _targets.Clear();
        if (_window == null)
            return;
        var slots = _window.inventorySlotsComponent?.AllSlots;
        if (slots != null)
        {
            var freeStorage = FirstFreeStorage();
            foreach (var slot in slots)
            {
                if (!IsUsable(slot))
                    continue;
                if (slot is StorageSlot && slot.IsEmpty && slot != freeStorage && slot != _selected)
                    continue;
                if (IsCovered(slot))
                    continue;
                _targets.Add(slot);
            }
        }

        if (!includeButtons || _carried != null)
            return;
        _window.GetComponentsInChildren(false, _buttonsBuffer);
        foreach (var button in _buttonsBuffer)
            if (button.IsInteractable() && IsUsable(button) && !IsCovered(button))
                _targets.Add(button);
    }

    private bool IsCovered(Component target)
    {
        var es = EventSystem.current;
        if (es == null)
            return false;
        if (_pointer == null)
            _pointer = new PointerEventData(es);
        _pointer.position = ScreenPos(target);
        _hits.Clear();
        es.RaycastAll(_pointer, _hits);

        var t = target.transform;
        foreach (var hit in _hits)
        {
            var go = hit.gameObject;
            if (go == null)
                continue;
            var ht = go.transform;
            if (_frame != null && ht.IsChildOf(_frame))
                continue;
            if (go.GetComponentInParent<DragableItem>() != null)
                continue;
            return !(ht.IsChildOf(t) || t.IsChildOf(ht));
        }
        return false;
    }

    private StorageSlot FirstFreeStorage()
    {
        var storage = _window != null ? _window.inventorySlotsComponent?.storageSlots : null;
        if (storage == null)
            return null;
        foreach (var slot in storage)
            if (IsUsable(slot) && slot.IsEmpty)
                return slot;
        return null;
    }

    private void ClearUnitySelection()
    {
        var es = EventSystem.current;
        if (es == null)
            return;
        var current = es.currentSelectedGameObject;
        if (current == null || _window == null)
            return;
        var canvas = _window.GetComponentInParent<Canvas>(true);
        var scope = canvas != null ? canvas.transform : _window.transform;
        if (current.transform.IsChildOf(scope))
            es.SetSelectedGameObject(null);
    }

    private void HandleNavigation(Gamepad pad)
    {
        Vector2 raw = pad.dpad.ReadValue() + pad.leftStick.ReadValue();
        Vector2 dir = Vector2.zero;
        if (raw.magnitude >= stickThreshold)
            dir = Mathf.Abs(raw.x) > Mathf.Abs(raw.y) ? new Vector2(Mathf.Sign(raw.x), 0f) : new Vector2(0f, Mathf.Sign(raw.y));

        if (dir == Vector2.zero)
        {
            _heldDir = Vector2.zero;
            return;
        }

        float now = Time.unscaledTime;
        if (dir != _heldDir)
        {
            _heldDir = dir;
            _nextRepeat = now + repeatDelay;
            Step(dir);
        }
        else if (now >= _nextRepeat)
        {
            _nextRepeat = now + repeatRate;
            Step(dir);
        }
    }

    private void Step(Vector2 dir)
    {
        if (_selected == null)
        {
            Select(InitialTarget(), true);
            return;
        }

        Vector2 from = ScreenPos(_selected);
        Component best = null;
        float bestScore = float.MaxValue;
        foreach (var target in _targets)
        {
            if (target == _selected)
                continue;
            Vector2 delta = ScreenPos(target) - from;
            float along = Vector2.Dot(delta, dir);
            if (along <= 1f)
                continue;
            float across = Mathf.Abs(dir.x != 0f ? delta.y : delta.x);
            float score = along + across * 2.5f;
            if (score < bestScore)
            {
                bestScore = score;
                best = target;
            }
        }

        if (best != null)
            Select(best, false);
        else
            Nudge(dir);
    }

    private void Submit()
    {
        if (_selected is Button button)
        {
            if (_carried != null)
                return;
            Punch(button.transform);
            button.onClick.Invoke();
            return;
        }

        var slot = SelectedSlot;
        if (slot == null)
            return;

        if (_carried == null)
        {
            var item = slot.GetItem();
            if (item == null || item.IsAnimating)
                return;
            _carried = item;
            _carried.BeginExternalDrag(IsBelt(slot));
            _carried.MoveExternalDrag(CarryPoint(slot), IsBelt(slot));
            Punch(slot.transform);
            return;
        }

        var carried = _carried;
        _carried = null;
        slot.SwapItems(carried);
        carried.EndExternalDrag();
        Punch(slot.transform);
    }

    private void Cancel()
    {
        if (_carried != null)
        {
            CancelCarry();
            return;
        }

        if (_window != book)
        {
            _window?.SetOpen(false);
            return;
        }

        if (conceptMap && conceptMap.IsOpen)
        {
            conceptMap.Close();
            return;
        }

        var state = book.InputProvider?.GetState();
        if (state == null)
            return;
        state.Book.Update(true, true);
        state.Book.Update(false, false);
    }

    private void CancelCarry()
    {
        if (_carried == null)
            return;
        var carried = _carried;
        _carried = null;
        if (carried != null)
            carried.EndExternalDrag();
    }

    private void FastMove()
    {
        var slot = SelectedSlot;
        if (_carried != null || slot == null)
            return;
        var item = slot.GetItem();
        if (item == null)
            return;
        item.OnClick?.Invoke();
        Punch(slot.transform);
    }

    private void DropToWorld()
    {
        if (_carried != null)
        {
            var carried = _carried;
            _carried = null;
            var source = carried.sourceSlot;
            carried.EndExternalDrag();
            if (source != null)
                source.DropToWorld(carried);
            return;
        }

        var slot = SelectedSlot;
        var item = slot != null ? slot.GetItem() : null;
        if (item == null || item.IsAnimating)
            return;
        Punch(slot.transform);
        slot.DropToWorld(item);
    }

    private void Page(bool next)
    {
        if (_window != book)
            return;
        if (next)
            book.NextPage();
        else
            book.PrevPage();
        if (_selected is StorageSlot)
            Punch(_selected.transform);
    }

    private Component InitialTarget()
    {
        var slots = _window != null ? _window.inventorySlotsComponent : null;
        var player = ContextManager.Instance != null ? ContextManager.Instance.player : null;
        var inventory = player != null ? player.GetControllerComponent<InventoryComponent>() : null;
        if (slots?.hotSlots != null && inventory != null)
        {
            int index = inventory.CurrentActiveIndex;
            if (index >= 0 && index < slots.hotSlots.Length && IsUsable(slots.hotSlots[index]))
                return slots.hotSlots[index];
        }
        if (slots?.hotSlots != null)
            foreach (var s in slots.hotSlots)
                if (IsUsable(s))
                    return s;
        foreach (var t in _targets)
            if (t is SlotBase)
                return t;
        return _targets.Count > 0 ? _targets[0] : null;
    }

    private Component Nearest(Component around)
    {
        if (around == null)
            return InitialTarget();
        Vector2 from = ScreenPos(around);
        Component best = null;
        float bestDist = float.MaxValue;
        foreach (var target in _targets)
        {
            float d = (ScreenPos(target) - from).sqrMagnitude;
            if (d < bestDist)
            {
                bestDist = d;
                best = target;
            }
        }
        return best != null ? best : InitialTarget();
    }

    private static bool IsUsable(Component target)
    {
        if (target == null || !target.gameObject.activeInHierarchy)
            return false;
        if (target is Behaviour behaviour && !behaviour.isActiveAndEnabled)
            return false;
        for (var t = target.transform; t != null; t = t.parent)
        {
            if (t.TryGetComponent<CanvasGroup>(out var group) && group.enabled)
            {
                if (group.alpha < 0.01f || !group.interactable)
                    return false;
                if (group.ignoreParentGroups)
                    break;
            }
            if (t.TryGetComponent<Canvas>(out var canvas) && canvas.isRootCanvas)
                break;
        }
        return true;
    }

    private static bool IsBelt(SlotBase slot)
    {
        return slot.UsesBeltVisual;
    }

    private static Vector3 Center(Component target)
    {
        var rect = target.transform as RectTransform;
        return rect != null ? rect.TransformPoint(rect.rect.center) : target.transform.position;
    }

    private static Vector2 ScreenPos(Component target)
    {
        var canvas = target.GetComponentInParent<Canvas>();
        var cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        return RectTransformUtility.WorldToScreenPoint(cam, Center(target));
    }

    private Vector3 CarryPoint(SlotBase slot)
    {
        return Center(slot) + Vector3.up * carryLift * slot.transform.lossyScale.y;
    }

    private void Select(Component target, bool instant)
    {
        if (target == null)
        {
            SetFrameVisible(false);
            return;
        }

        bool changed = target != _selected;
        _selected = target;
        MoveFrame(target, instant);
        if (changed)
        {
            var focusedItem = target is SlotBase slot ? slot.GetItem() : null;
            if (focusedItem != null)
                DragableItem.Focus(focusedItem);
            else
                DragableItem.LoseFocus(null);
        }
        if (changed && !instant)
            Punch(target.transform);
    }

    private void Punch(Transform target)
    {
        _punch?.Complete();
        _punch = target.DOPunchScale(Vector3.one * selectPunch, 0.18f, 6, 0.6f).SetUpdate(true);
    }

    private void Nudge(Vector2 dir)
    {
        if (_frame == null)
            return;
        _frameMove?.Complete();
        _frameMove = _frame.DOPunchAnchorPos(dir * 6f, 0.15f, 8, 0.5f).SetUpdate(true);
    }

    private void MoveFrame(Component target, bool instant)
    {
        EnsureFrame();
        var canvas = target.GetComponentInParent<Canvas>();
        if (canvas != null)
        {
            var root = canvas.rootCanvas.transform;
            if (_frame.parent != root)
                _frame.SetParent(root, false);
        }
        _frame.SetAsLastSibling();
        SetFrameVisible(true);

        FrameTarget(target, out var center, out var size);

        _frameMove?.Kill();
        _frameSize?.Kill();
        if (instant)
        {
            _frame.position = center;
            _frame.sizeDelta = size;
        }
        else
        {
            _frameMove = _frame.DOMove(center, frameMoveDuration).SetEase(Ease.OutCubic).SetUpdate(true);
            _frameSize = _frame.DOSizeDelta(size, frameMoveDuration).SetEase(Ease.OutCubic).SetUpdate(true);
        }
    }

    private void FrameTarget(Component target, out Vector3 center, out Vector2 size)
    {
        var rect = target.transform as RectTransform;
        center = Center(target);
        size = rect != null ? rect.rect.size : new Vector2(64f, 64f);
        var parentScale = _frame.parent != null ? _frame.parent.lossyScale : Vector3.one;
        var targetScale = target.transform.lossyScale;
        size = new Vector2(size.x * targetScale.x / Mathf.Max(parentScale.x, 0.0001f), size.y * targetScale.y / Mathf.Max(parentScale.y, 0.0001f));
        size += Vector2.one * framePadding * 2f;
    }

    private void LateUpdate()
    {
        if (!_open || _selected == null || _frame == null || !_frame.gameObject.activeSelf)
            return;
        if (_frameMove != null && _frameMove.IsActive())
            return;
        FrameTarget(_selected, out var center, out var size);
        _frame.position = center;
        _frame.sizeDelta = size;
    }

    private void SetFrameVisible(bool visible)
    {
        if (_frame == null)
        {
            if (!visible)
                return;
            EnsureFrame();
        }
        _frame.gameObject.SetActive(visible);
        if (visible)
        {
            if (_frameBreath == null || !_frameBreath.IsActive())
            {
                _frame.localScale = Vector3.one;
                _frameBreath = _frame.DOScale(1f + frameBreath, 0.6f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true);
            }
        }
        else
        {
            _frameBreath?.Kill();
            _frameBreath = null;
        }
    }

    private void EnsureFrame()
    {
        if (_frame != null)
            return;

        if (selectionFrame != null)
        {
            _frame = selectionFrame;
            foreach (var g in _frame.GetComponentsInChildren<Graphic>(true))
                g.raycastTarget = false;
            return;
        }

        var go = new GameObject("GamepadSelection", typeof(RectTransform), typeof(CanvasGroup));
        _frame = (RectTransform)go.transform;
        _frame.SetParent(transform, false);
        _frame.anchorMin = _frame.anchorMax = _frame.pivot = new Vector2(0.5f, 0.5f);
        var group = go.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        CreateEdge("Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, frameThickness));
        CreateEdge("Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, frameThickness));
        CreateEdge("Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(frameThickness, 0f));
        CreateEdge("Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(frameThickness, 0f));
        go.SetActive(false);
    }

    private void CreateEdge(string edgeName, Vector2 anchorMin, Vector2 anchorMax, Vector2 size)
    {
        var go = new GameObject(edgeName, typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(_frame, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(anchorMin.x == anchorMax.x ? anchorMin.x : 0.5f, anchorMin.y == anchorMax.y ? anchorMin.y : 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.color = frameColor;
        img.raycastTarget = false;
    }
}
