using System.Collections.Generic;
using UnityEngine;

public static class BodySweep
{
    private const float Skin = 0.01f;
    private const int Bounces = 3;
    private static readonly List<RaycastHit2D> Hits = new(16);

    public static ContactFilter2D Solid(LayerMask layers) => new()
    {
        useLayerMask = true,
        layerMask = layers,
        useTriggers = false
    };

    public static bool Cast(Collider2D body, Vector2 position, Vector2 direction, float distance, in ContactFilter2D filter, out RaycastHit2D nearest)
    {
        nearest = default;
        int count = body.Cast(position, body.attachedRigidbody.rotation, direction, filter, Hits, distance);
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            var hit = Hits[i];
            if (hit.collider.attachedRigidbody == body.attachedRigidbody || Vector2.Dot(hit.normal, direction) > -0.001f)
                continue;
            if (hit.collider.usedByEffector && hit.collider.TryGetComponent<PlatformEffector2D>(out _))
                continue;
            if (found && hit.distance >= nearest.distance)
                continue;
            nearest = hit;
            found = true;
        }
        return found;
    }

    public static Vector2 Slide(Collider2D body, Vector2 position, Vector2 delta, in ContactFilter2D filter)
    {
        Vector2 wanted = delta;
        for (int i = 0; i < Bounces; i++)
        {
            float left = delta.magnitude;
            if (left < 0.0001f || Vector2.Dot(delta, wanted) <= 0f)
                break;

            Vector2 direction = delta / left;
            if (!Cast(body, position, direction, left + Skin, filter, out var hit))
                return position + delta;

            float travel = Mathf.Clamp(hit.distance - Skin, 0f, left);
            position += direction * travel;
            delta = direction * (left - travel);
            delta -= hit.normal * Vector2.Dot(delta, hit.normal);
        }
        return position;
    }
}
