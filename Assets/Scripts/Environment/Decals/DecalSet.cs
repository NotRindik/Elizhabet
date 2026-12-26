using UnityEngine;

public enum DecalAnchor
{
    Anywhere,
    UnderTop,
    AboveBottom
}

[CreateAssetMenu(menuName = "Environment/Decal Set")]
public class DecalSet : ScriptableObject
{
    [Tooltip("Подпись кнопки в панели кисти. Пусто — имя файла")]
    public string label;
    [Tooltip("Anywhere — где угодно на тайлах. UnderTop — стекает от верхнего края. AboveBottom — поднимается от нижнего")]
    public DecalAnchor anchor;
    public Sprite[] sprites = { };
    [Tooltip("Расстояние между рисунками этого слоя в пикселях. Минус — могут заходить друг на друга")]
    [Range(-32, 64)] public int gap = 2;
    [Tooltip("Сдвиг от края вглубь в пикселях, от и до")]
    public Vector2Int shift;
    public bool flipX = true;
    public bool flipY;
    [Tooltip("Для каждого рисунка берётся случайный оттенок отсюда. Прозрачность тоже")]
    public Gradient tint = new();

    public string Label => string.IsNullOrEmpty(label) ? name : label;

}
