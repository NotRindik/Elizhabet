using UnityEngine;

[RequireComponent(typeof(BoxCollider2D))]
public class PixelPlatformBlock : MonoBehaviour
{
    [Tooltip("Не трогать при перегенерации")]
    public bool locked;
    [HideInInspector] public RectInt source;
    [HideInInspector] public Vector2 generatedSize;
    [HideInInspector] public Vector2 generatedOffset;

    public Vector2 SizeDelta => GetComponent<BoxCollider2D>().size - generatedSize;
    public Vector2 OffsetDelta => GetComponent<BoxCollider2D>().offset - generatedOffset;
}
