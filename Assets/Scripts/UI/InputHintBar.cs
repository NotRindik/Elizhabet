using System.Collections.Generic;
using Controllers;
using Systems;
using TMPro;
using UnityEngine;

public class InputHintBar : MonoBehaviour
{
    [SerializeField] private TMP_Text lineTemplate;
    [SerializeField] private float fadeDuration = 0.15f;
    [SerializeField] private string separator = "|   ";

    private enum Hint
    {
        Interact,
        CarryPlace,
        CarryThrow,
        ItemThrow,
        ItemCancel,
        ItemAim,
        ItemDrop,
        Inventory,
        DialogueSkip
    }

    private class Line
    {
        public Hint Hint;
        public TMP_Text Text;
        public float Alpha;
        public bool Wanted;
    }

    private readonly List<Line> _lines = new();
    private readonly Stack<TMP_Text> _pool = new();
    private readonly List<Hint> _wanted = new();

    private InteractionHandleSystem _interaction;
    private CarryComponent _carry;
    private ItemThrowComponent _itemThrow;
    private InventoryComponent _inventory;
    private PlayerSave _playerSave;
    private DialogueService _dialogue;
    private bool _hasItem;

    private Collider2D _interactCol;
    private string _interactVerb = "Interact";

    private void Start()
    {
        if (lineTemplate)
            lineTemplate.gameObject.SetActive(false);

        EventBus.OnPlayerChange += OnPlayerChange;
        var player = ContextManager.Instance ? ContextManager.Instance.player : null;
        if (player != null)
            OnPlayerChange(player);
    }

    private void OnEnable() => InputHints.OnChanged += RefreshTexts;

    private void OnDisable() => InputHints.OnChanged -= RefreshTexts;

    private void OnDestroy()
    {
        EventBus.OnPlayerChange -= OnPlayerChange;
        if (_inventory != null)
            _inventory.OnItemPickedUp -= OnItemPickedUp;
    }

    private void OnPlayerChange(PlayerController player)
    {
        if (_inventory != null)
            _inventory.OnItemPickedUp -= OnItemPickedUp;

        if (player == null)
        {
            _interaction = null;
            _carry = null;
            _itemThrow = null;
            _inventory = null;
            return;
        }
        _interaction = player.GetControllerSystem<InteractionHandleSystem>();
        _carry = player.GetControllerComponent<CarryComponent>();
        _itemThrow = player.GetControllerComponent<ItemThrowComponent>();
        _inventory = player.GetControllerComponent<InventoryComponent>();
        _hasItem = false;
        if (_inventory != null)
            _inventory.OnItemPickedUp += OnItemPickedUp;
    }

    private void OnItemPickedUp(ItemStack _) => _hasItem = true;

    private bool InventoryHintWanted()
    {
        _playerSave ??= SaveManager.Instance.GetModule<PlayerSave>();
        if (_playerSave.Data.inventoryOpenedOnce || _inventory == null)
            return false;
        if (!_hasItem)
            _hasItem = HasAny(_inventory.hotBar.Raw) || HasAny(_inventory.armor.Raw)
                       || HasAny(_inventory.accessories.Raw) || HasAny(_inventory.storage.Raw);
        return _hasItem;
    }

    private static bool HasAny(IReadOnlyList<ItemStack> slots)
    {
        for (int i = 0; i < slots.Count; i++)
            if (slots[i] != null)
                return true;
        return false;
    }

    private void MarkInventoryOpened()
    {
        if (!InventoryWindowController.AnyOpen || !InventoryHintWanted())
            return;
        _playerSave.Data.inventoryOpenedOnce = true;
    }

    private void Update()
    {
        MarkInventoryOpened();
        CollectWanted();
        Sync();
        Fade();
    }

    private void CollectWanted()
    {
        _wanted.Clear();

        if (DialogueSkippable())
        {
            _wanted.Add(Hint.DialogueSkip);
            return;
        }

        if (!CanShow())
            return;

        if (_carry != null && _carry.IsCarrying)
        {
            if (_carry.phase == CarryPhase.Hold)
            {
                _wanted.Add(Hint.CarryPlace);
                _wanted.Add(Hint.CarryThrow);
            }
            return;
        }

        if (_itemThrow != null && _itemThrow.isCharging)
        {
            _wanted.Add(Hint.ItemThrow);
            if (!InputDevices.UsingGamepad)
                _wanted.Add(Hint.ItemCancel);
            return;
        }

        if (UpdateInteract())
            _wanted.Add(Hint.Interact);

        if (_inventory != null && _inventory.ActiveItem)
        {
            _wanted.Add(Hint.ItemAim);
            _wanted.Add(Hint.ItemDrop);
        }

        if (InventoryHintWanted())
            _wanted.Add(Hint.Inventory);
    }

    private bool DialogueSkippable()
    {
        if (!_dialogue && App.Instance)
            _dialogue = App.Instance.GetService<DialogueService>();
        return _dialogue && _dialogue.CanSkip;
    }

    private bool CanShow()
    {
        var input = InputManager.inputActions;
        if (input == null || !input.Player.enabled)
            return false;
        if (InventoryWindowController.AnyOpen)
            return false;
        return _interaction != null || _carry != null || _inventory != null;
    }

    private bool UpdateInteract()
    {
        if (_interaction == null || !_interaction.IsActive)
            return false;

        var col = _interaction.Nearest;
        if (!col)
            return false;

        if (col != _interactCol)
        {
            _interactCol = col;
            var verb = Verb(col.GetComponent<IInteractable>());
            if (verb != _interactVerb)
            {
                _interactVerb = verb;
                if (Find(Hint.Interact) != null)
                    RefreshTexts();
            }
        }
        return true;
    }

    private void Sync()
    {
        foreach (var line in _lines)
            line.Wanted = _wanted.Contains(line.Hint);

        foreach (var hint in _wanted)
            if (Find(hint) == null)
                Add(hint);
    }

    private void Fade()
    {
        float step = fadeDuration > 0f ? Time.unscaledDeltaTime / fadeDuration : 1f;
        for (int i = _lines.Count - 1; i >= 0; i--)
        {
            var line = _lines[i];
            line.Alpha = Mathf.MoveTowards(line.Alpha, line.Wanted ? 1f : 0f, step);
            line.Text.alpha = line.Alpha;
            if (line.Wanted || line.Alpha > 0f)
                continue;
            line.Text.gameObject.SetActive(false);
            _pool.Push(line.Text);
            _lines.RemoveAt(i);
            RefreshTexts();
        }
    }

    private void Add(Hint hint)
    {
        if (!lineTemplate)
            return;

        var text = _pool.Count > 0 ? _pool.Pop() : Instantiate(lineTemplate, lineTemplate.transform.parent);
        text.gameObject.name = hint.ToString();
        text.text = Text(hint, InputDevices.UsingGamepad);
        text.alpha = 0f;
        text.gameObject.SetActive(true);

        int index = 0;
        while (index < _lines.Count && _lines[index].Hint < hint)
            index++;
        _lines.Insert(index, new Line { Hint = hint, Text = text, Alpha = 0f, Wanted = true });

        int sibling = lineTemplate.transform.GetSiblingIndex() + 1;
        for (int i = 0; i < _lines.Count; i++)
            _lines[i].Text.transform.SetSiblingIndex(sibling + i);

        RefreshTexts();
    }

    private Line Find(Hint hint)
    {
        foreach (var line in _lines)
            if (line.Hint == hint)
                return line;
        return null;
    }

    private void RefreshTexts()
    {
        bool gamepad = InputDevices.UsingGamepad;
        for (int i = 0; i < _lines.Count; i++)
            _lines[i].Text.text = (i > 0 ? separator : string.Empty) + Text(_lines[i].Hint, gamepad);
    }

    private string Text(Hint hint, bool gamepad) => hint switch
    {
        Hint.Interact => (gamepad ? Bound("Player/Interact") : "E") + "  " + _interactVerb,
        Hint.CarryPlace => (gamepad ? Bound("Player/Attack") : "LMB") + "  Put down",
        Hint.CarryThrow => "Hold " + (gamepad ? Bound("Player/ThrowHold") : "LMB") + "  Throw",
        Hint.ItemThrow => (gamepad ? "Release " + Bound("Player/ThrowHold") : "LMB") + "  Throw",
        Hint.ItemCancel => "Release " + (gamepad ? Bound("Player/ThrowItem") : "Q") + "  Cancel",
        Hint.ItemAim => "Hold " + (gamepad ? Bound("Player/ThrowHold") : "Q") + "  Aim",
        Hint.ItemDrop => (gamepad ? Bound("Player/OnDrop") : "G") + "  Drop",
        Hint.Inventory => "Hold " + (gamepad ? Pad("select") : "Tab") + "  Inventory",
        Hint.DialogueSkip => (gamepad ? Pad("start") : "Esc") + "  Skip",
        _ => string.Empty
    };

    private static string Pad(string control) => InputHints.PadButton(control);

    private static string Bound(string action) => InputHints.Label(action, true);

    private static string Verb(IInteractable interactable) => interactable switch
    {
        Item => "Pick up",
        CarryHandle => "Grab",
        SaveCapsule => "Save",
        ItemContainer => "Open",
        InteractableButton => "Press",
        _ => "Interact"
    };
}
