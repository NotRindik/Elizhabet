using System;
using System.Collections.Generic;
using UnityEngine;

[Flags]
public enum EdgeSide
{
    Top = 1,
    Bottom = 2,
    Left = 4,
    Right = 8
}

[Serializable]
public class EdgeLayer
{
    public string name;
    public EdgeSide sides = EdgeSide.Top;
    [Tooltip("Верх рисуется ростом вверх, низ — вниз, бок — вправо (для левой стороны отражается)")]
    public Sprite[] sprites = { };
    [Range(0f, 1f)] public float density = 1f;
    [Tooltip("Минимум пустых клеток между соседними элементами")]
    [Range(0, 16)] public int spacing;
    [Tooltip("Насколько элементы собираются в кучки")]
    [Range(0f, 1f)] public float patchiness;
    [Min(1f)] public float patchSize = 10f;
    [Tooltip("Сдвиг наружу от края в пикселях, от и до. Минус — внутрь стены")]
    public Vector2Int shift;
    [Tooltip("Случайный сдвиг вдоль края в пикселях")]
    [Range(0, 8)] public int jitter;
    public bool mirror = true;
    [Tooltip("Сколько пикселей качается от ветра и Элизы. 0 — стоит. Работает для верха и низа")]
    [Range(0f, 4f)] public float sway;
    public Gradient tint = new();
}

[CreateAssetMenu(menuName = "Environment/Edge Set")]
public class EdgeSet : ScriptableObject
{
    public List<EdgeLayer> layers = new();
    [Tooltip("Материал с включённым Sway. Нужен, если у какого-то слоя sway больше нуля")]
    public Material swayMaterial;

    public bool Sways => swayMaterial && layers.Exists(layer => layer.sway > 0f);

    public static event Action<EdgeSet> Changed;

    private void OnValidate() => Changed?.Invoke(this);
}
