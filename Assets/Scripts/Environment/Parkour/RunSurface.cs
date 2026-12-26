using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public class RunSurface : MonoBehaviour
{
    public enum Plane
    {
        Background,
        Foreground
    }

    public Plane plane;

    private void Reset() => GetComponent<Collider2D>().isTrigger = true;
}
