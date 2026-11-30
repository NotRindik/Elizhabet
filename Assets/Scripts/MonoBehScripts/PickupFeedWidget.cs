using System.Collections.Generic;
using Controllers;
using Systems;
using UnityEngine;

public class PickupFeedWidget : MonoBehaviour
{
    [SerializeField] private RectTransform container;
    [SerializeField] private PickupFeedRow rowPrefab;
    [SerializeField] private int maxRows = 4;
    [SerializeField] private float lifetime = 2.5f;
    [SerializeField] private float fadeInDuration = 0.15f;
    [SerializeField] private float fadeOutDuration = 0.3f;
    [SerializeField] private bool newestOnTop = true;

    private class Entry
    {
        public ItemStack Stack;
        public PickupFeedRow Row;
        public int Picked;
    }

    private readonly List<Entry> _entries = new();
    private readonly Stack<PickupFeedRow> _pool = new();
    private InventoryComponent _inventory;

    private void Start()
    {
        EventBus.OnPlayerChange += OnPlayerChange;

        var player = ContextManager.Instance.player;
        if (player != null)
            OnPlayerChange(player);
    }

    private void OnDestroy()
    {
        EventBus.OnPlayerChange -= OnPlayerChange;
        Unsubscribe();
    }

    private void OnPlayerChange(PlayerController player)
    {
        Unsubscribe();
        _inventory = player.GetControllerComponent<InventoryComponent>();
        if (_inventory != null)
            _inventory.OnItemPickedUp += OnItemPickedUp;
    }

    private void Unsubscribe()
    {
        if (_inventory != null)
            _inventory.OnItemPickedUp -= OnItemPickedUp;
        _inventory = null;
    }

    private void OnItemPickedUp(ItemStack stack)
    {
        if (stack == null || rowPrefab == null || container == null)
            return;

        var entry = _entries.Find(e => e.Stack == stack && !e.Row.IsFading);
        if (entry != null)
        {
            entry.Picked++;
            entry.Row.SetCounts(entry.Picked, stack.Count);
            entry.Row.TimeLeft = lifetime;
            entry.Row.Punch();
            PlaceRow(entry.Row);
            return;
        }

        var row = GetRow();
        var itemComponent = stack.GetItemComponentFromConfig<ItemComponent>();
        row.Setup(itemComponent?.itemIcon, stack.itemName);
        row.SetCounts(1, stack.Count);
        row.TimeLeft = lifetime;
        row.Show(fadeInDuration);
        PlaceRow(row);

        _entries.Add(new Entry { Stack = stack, Row = row, Picked = 1 });
        TrimOverflow();
    }

    private void PlaceRow(PickupFeedRow row)
    {
        if (newestOnTop) row.transform.SetAsFirstSibling();
        else row.transform.SetAsLastSibling();
    }

    private void TrimOverflow()
    {
        int alive = 0;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (_entries[i].Row.IsFading) continue;
            alive++;
            if (alive > maxRows)
                Expire(_entries[i]);
        }
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            var entry = _entries[i];
            if (entry.Row.IsFading) continue;

            entry.Row.TimeLeft -= dt;
            if (entry.Row.TimeLeft <= 0f)
                Expire(entry);
        }
    }

    private void Expire(Entry entry)
    {
        var row = entry.Row;
        row.Hide(fadeOutDuration, () =>
        {
            _entries.Remove(entry);
            row.gameObject.SetActive(false);
            _pool.Push(row);
        });
    }

    private PickupFeedRow GetRow()
    {
        var row = _pool.Count > 0 ? _pool.Pop() : Instantiate(rowPrefab, container);
        row.gameObject.SetActive(true);
        row.transform.localScale = Vector3.one;
        return row;
    }
}
