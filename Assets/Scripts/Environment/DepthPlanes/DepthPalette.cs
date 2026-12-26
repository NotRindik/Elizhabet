using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class DepthPlane
{
    public string name;
    [Tooltip("Какие порядки сортировки входят в план, от и до включительно")]
    public Vector2Int orders;
    [Tooltip("Цвет воздуха внизу комнаты. Альфа — сколько воздуха")]
    public Color airLow = Color.clear;
    [Tooltip("Цвет воздуха вверху комнаты. Альфа — сколько воздуха")]
    public Color airHigh = Color.clear;
    [Range(0f, 2f)] public float saturation = 1f;
    [Range(0f, 2f)] public float brightness = 1f;

    public bool Contains(int order) => order >= orders.x && order <= orders.y;
}

[CreateAssetMenu(menuName = "Environment/Depth Palette")]
public class DepthPalette : ScriptableObject
{
    public List<DepthPlane> planes = new();

    public static event Action<DepthPalette> Changed;

    private void OnValidate() => Changed?.Invoke(this);

    public DepthPlane Find(int order)
    {
        foreach (var plane in planes)
            if (plane.Contains(order))
                return plane;
        return null;
    }
}
