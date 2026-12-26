using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public class SwingBar : MonoBehaviour
{
    private Collider2D _collider;

    private void Awake() => _collider = GetComponent<Collider2D>();

    private void Reset() => GetComponent<Collider2D>().isTrigger = true;

    public Vector2 GetGrip(Vector2 hands)
    {
        var bounds = _collider.bounds;
        float inset = Mathf.Min(0.15f, bounds.extents.x);
        return new Vector2(Mathf.Clamp(hands.x, bounds.min.x + inset, bounds.max.x - inset), bounds.center.y);
    }
}
