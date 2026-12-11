using System;
using UnityEngine;

namespace Systems
{
    [Serializable]
    public class ItemDeathComponent : IComponent
    {
        [SerializeReference, SubclassSelector] public IItemDeathStrategy strategy = new ShatterDeath();
    }

    public interface IItemDeathStrategy
    {
        void Play(Item item, AbstractEntity owner);
    }

    [Serializable]
    public class VanishDeath : IItemDeathStrategy
    {
        public void Play(Item item, AbstractEntity owner) { }
    }

    [Serializable]
    public class DissolveDeath : IItemDeathStrategy
    {
        public float delay = 0.1f;
        public float duration = 0.7f;
        public Vector2 launch = new Vector2(2.5f, 4f);
        public float gravity = 9f;
        public float spin = 360f;
        public float noiseCell = 1f;
        [ColorUsage(true, true)] public Color edgeColor = new Color(0.6f, 0.9f, 1f, 1f);

        public void Play(Item item, AbstractEntity owner)
        {
            var remains = ItemRemains.Create(item, delay, duration, gravity, edgeColor, noiseCell);
            if (remains == null)
                return;

            float away = ItemRemains.AwayFrom(item, owner);
            remains.AddPiece(item, Vector4.zero, new Vector2(launch.x * away, launch.y), -spin * away, true);
        }
    }

    [Serializable]
    public class ShatterDeath : IItemDeathStrategy
    {
        public float delay = 0.15f;
        public float duration = 0.8f;
        public Vector2 launch = new Vector2(2f, 4.5f);
        public float separation = 2.5f;
        public float gravity = 9f;
        public float spin = 420f;
        [Range(0f, 0.5f)] public float cutOffset = 0.15f;
        [Range(0f, 60f)] public float cutAngle = 30f;
        public float noiseCell = 1f;
        [ColorUsage(true, true)] public Color edgeColor = new Color(0.6f, 0.9f, 1f, 1f);

        public void Play(Item item, AbstractEntity owner)
        {
            var remains = ItemRemains.Create(item, delay, duration, gravity, edgeColor, noiseCell);
            if (remains == null)
                return;

            float away = ItemRemains.AwayFrom(item, owner);
            var baseVelocity = new Vector2(launch.x * away, launch.y);

            if (!ItemRemains.TryCut(item, cutOffset, cutAngle, out var plane, out var worldNormal))
            {
                remains.AddPiece(item, Vector4.zero, baseVelocity, -spin * away, true);
                return;
            }

            var push = worldNormal * separation;
            remains.AddPiece(item, new Vector4(plane.x, plane.y, plane.z, 1f), baseVelocity + push, spin, true);
            remains.AddPiece(item, new Vector4(plane.x, plane.y, plane.z, -1f), baseVelocity - push, -spin, false);
        }
    }
}
