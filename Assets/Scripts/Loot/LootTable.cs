using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Loot/Loot Table", fileName = "LootTable")]
public class LootTable : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public Item item;
        [Min(0f)] public float weight = 1f;
        [Min(1)] public int minCount = 1;
        [Min(1)] public int maxCount = 1;
    }

    [Range(0f, 1f)] public float dropChance = 0.5f;
    [Min(0)] public int minRolls = 1;
    [Min(0)] public int maxRolls = 1;
    public List<Entry> entries = new();
    public List<Entry> guaranteed = new();

    public void Roll(List<Item> result)
    {
        foreach (var e in guaranteed)
            Add(e, result);

        if (entries.Count == 0 || UnityEngine.Random.value > dropChance)
            return;

        int rolls = UnityEngine.Random.Range(minRolls, Mathf.Max(minRolls, maxRolls) + 1);
        for (int r = 0; r < rolls; r++)
        {
            var e = Pick();
            if (e != null)
                Add(e, result);
        }
    }

    private Entry Pick()
    {
        float total = 0f;
        foreach (var e in entries)
            if (e.item)
                total += e.weight;
        if (total <= 0f)
            return null;

        float roll = UnityEngine.Random.value * total;
        foreach (var e in entries)
        {
            if (!e.item)
                continue;
            roll -= e.weight;
            if (roll <= 0f)
                return e;
        }
        return null;
    }

    private static void Add(Entry e, List<Item> result)
    {
        if (!e.item)
            return;
        int count = UnityEngine.Random.Range(e.minCount, Mathf.Max(e.minCount, e.maxCount) + 1);
        for (int i = 0; i < count; i++)
            result.Add(e.item);
    }
}
