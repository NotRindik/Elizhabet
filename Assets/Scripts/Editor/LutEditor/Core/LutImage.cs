using System.IO;
using UnityEngine;

namespace LutEditor
{
    public sealed class LutImage
    {
        public readonly int Width;
        public readonly int Height;
        public readonly Color32[] Pixels;

        public LutImage(int width, int height, Color32[] pixels = null)
        {
            Width = width;
            Height = height;
            Pixels = pixels ?? new Color32[width * height];
        }

        public bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

        public Color32 Get(int x, int y) => Pixels[y * Width + x];

        public void Set(int x, int y, Color32 c) => Pixels[y * Width + x] = c;

        public LutImage Clone() => new(Width, Height, (Color32[])Pixels.Clone());

        public static LutImage Load(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath))
                return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!tex.LoadImage(File.ReadAllBytes(assetPath)))
                    return null;
                return new LutImage(tex.width, tex.height, tex.GetPixels32());
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }
        }

        public LutImage Crop(RectInt rect)
        {
            var result = new LutImage(rect.width, rect.height);
            for (int y = 0; y < rect.height; y++)
            for (int x = 0; x < rect.width; x++)
            {
                int sx = rect.x + x;
                int sy = rect.y + y;
                if (Contains(sx, sy))
                    result.Set(x, y, Get(sx, sy));
            }
            return result;
        }

        public static LutImage LoadSprite(Sprite sprite, out string path, out bool full)
        {
            full = false;
            path = sprite != null ? UnityEditor.AssetDatabase.GetAssetPath(sprite.texture) : null;
            var image = Load(path);
            if (image == null)
                return null;
            var r = sprite.rect;
            var rect = new RectInt(Mathf.RoundToInt(r.x), Mathf.RoundToInt(r.y), Mathf.RoundToInt(r.width), Mathf.RoundToInt(r.height));
            if (rect.x == 0 && rect.y == 0 && rect.width == image.Width && rect.height == image.Height)
            {
                full = true;
                return image;
            }
            return image.Crop(rect);
        }

        public Texture2D ToTexture(Texture2D target = null)
        {
            if (target == null || target.width != Width || target.height != Height)
            {
                if (target != null)
                    Object.DestroyImmediate(target);
                target = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }
            target.SetPixels32(Pixels);
            target.Apply(false);
            return target;
        }
    }
}
