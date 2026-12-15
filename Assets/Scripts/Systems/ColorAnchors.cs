using System;
using System.Collections.Generic;
using UnityEngine;

namespace Systems
{
    [CreateAssetMenu(menuName = "ELIZA/Color Anchors", fileName = "ColorAnchors")]
    public class ColorAnchors : ScriptableObject
    {
        public List<ColorAnchorGroup> groups = new();

        public ColorAnchorGroup Find(ColorPosNameConst key)
        {
            foreach (var g in groups)
                if (g.key == key)
                    return g;
            return null;
        }

        public void ApplyTo(ColorPositioningComponent component)
        {
            if (component == null || component.pointsGroup == null)
                return;
            foreach (var g in groups)
            {
                component.pointsGroup.TryGetValue(g.key, out var target);
                if (Same(target.points, g.points))
                    continue;
                var points = new ColorPoint[g.points.Count];
                for (int i = 0; i < points.Length; i++)
                    points[i] = new ColorPoint { color = ToColor(g.points[i]) };
                target.points = points;
                component.pointsGroup[g.key] = target;
            }
        }

        public static Color32 ToColor(Vector2Int texel) => new((byte)texel.x, (byte)texel.y, 0, 0);

        public static Vector2Int ToTexel(Color32 color) => new(color.r, color.g);

        private static bool Same(ColorPoint[] current, List<Vector2Int> wanted)
        {
            if (current == null || current.Length != wanted.Count)
                return false;
            for (int i = 0; i < current.Length; i++)
                if (ToTexel(current[i].color) != wanted[i])
                    return false;
            return true;
        }
    }

    [Serializable]
    public class ColorAnchorGroup
    {
        public ColorPosNameConst key;
        public List<Vector2Int> points = new();
    }
}
