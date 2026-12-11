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

    [Header("Rank")]
    [SerializeField] private float newestScale = 1.15f;
    [SerializeField] private float scaleStep = 0.15f;
    [SerializeField] private float minScale = 0.6f;
    [SerializeField] private float alphaStep = 0.25f;
    [SerializeField] private float minAlpha = 0.25f;

    private class Entry
    {
        public string ItemName;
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

        var entry = _entries.Find(e => e.ItemName == stack.itemName && !e.Row.IsFading);
        if (entry != null)
        {
            entry.Picked++;
            entry.Row.SetCount(entry.Picked);
            entry.Row.TimeLeft = lifetime;
            entry.Row.Punch();
            PlaceRow(entry.Row);
            _entries.Remove(entry);
            _entries.Add(entry);
            return;
        }

        var row = GetRow();
        var itemComponent = stack.GetItemComponentFromConfig<ItemComponent>();
        row.Setup(itemComponent?.itemIcon, ItemText.Name(stack));
        row.SetCount(1);
        row.TimeLeft = lifetime;
        row.SetRank(RankScale(0), RankAlpha(0), true);
        row.Show(fadeInDuration);
        PlaceRow(row);

        _entries.Add(new Entry { ItemName = stack.itemName, Row = row, Picked = 1 });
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

        UpdateRanks();
    }

    private void UpdateRanks()
    {
        int rank = 0;
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            _entries[i].Row.SetRank(RankScale(rank), RankAlpha(rank), false);
            rank++;
        }
    }

    private float RankScale(int rank) => Mathf.Max(minScale, newestScale - rank * scaleStep);

    private float RankAlpha(int rank) => Mathf.Max(minAlpha, 1f - rank * alphaStep);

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
        return row;
    }
}
