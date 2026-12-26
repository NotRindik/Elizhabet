using System;
using System.Collections.Generic;
using UnityEngine;

public enum PropTab
{
    Props,
    Plants,
    Lights,
    Effects
}

public enum PropSurface
{
    Floor,
    Ceiling,
    Wall,
    Free
}

[Serializable]
public class PropEntry
{
    public Sprite sprite;
    [Tooltip("Если задан, ставится префаб вместо спрайта")]
    public GameObject prefab;
    [Tooltip("Подпись вместо картинки. Пусто — показывается сам предмет")]
    public string label;
    [Tooltip("Во сколько раз чаще остальных")]
    [Min(0f)] public float weight = 1f;
}

[CreateAssetMenu(menuName = "Environment/Prop Set")]
public class PropSet : ScriptableObject
{
    [Tooltip("Подпись кнопки в панели кисти. Пусто — имя файла")]
    public string label;
    [Tooltip("Вкладка в окне Room Painter")]
    public PropTab tab;
    public PropSurface surface;
    public List<PropEntry> entries = new();
    [Tooltip("Расстояние между предметами в пикселях. Минус — могут заходить друг на друга кучей")]
    [Range(-32, 64)] public int gap = 2;
    [Tooltip("На сколько пикселей предмет утоплен в поверхность, от и до")]
    public Vector2Int sink = new(0, 1);
    public bool flip = true;
    [Tooltip("Случайный размер, от и до. Не 1 — пиксели предмета перестанут совпадать с пикселями игры")]
    public Vector2 scale = Vector2.one;
    [Tooltip("Для каждого предмета берётся случайный оттенок отсюда")]
    public Gradient tint = new();
    [Tooltip("Порядок сортировки, от и до включительно")]
    public Vector2Int orders = new(-3, -1);
    public Material material;

    public string Label => string.IsNullOrEmpty(label) ? name : label;

    public PropEntry Pick(float value)
    {
        float total = 0f;
        foreach (var entry in entries) total += entry.weight;
        float left = value * total;
        foreach (var entry in entries)
        {
            left -= entry.weight;
            if (left < 0f) return entry;
        }
        return entries.Count > 0 ? entries[^1] : null;
    }
}
