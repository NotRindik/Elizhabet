using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LutEditor
{
    public sealed class LutFrame
    {
        public readonly Sprite Sprite;
        public readonly string Path;
        public readonly string Name;
        public readonly LutImage Reference;
        public readonly string WeightsPath;
        public readonly bool FullImage;

        public LutImage Uv;
        public LutImage Weights;
        public LutImage Live;
        public bool HasWeightsFile;
        public bool Dirty;

        public int Unmapped;
        public int Mismatch;
        public int MissingTexels;


        public Texture2D ResultTexture;
        public Texture2D WeightsTexture;
        public Texture2D UvTexture;
        public Texture2D ReferenceTexture;
        public readonly List<(Vector2Int pixel, bool unmapped)> Problems = new();

        public LutFrame(Sprite sprite, string path, LutImage uv, bool fullImage)
        {
            Sprite = sprite;
            Path = path;
            Name = sprite != null ? sprite.name : System.IO.Path.GetFileNameWithoutExtension(path);
            Uv = uv;
            FullImage = fullImage;
            Reference = LutImage.Load(ReferencePath(path));
            if (Reference != null && (Reference.Width != uv.Width || Reference.Height != uv.Height))
                Reference = null;
            WeightsPath = WeightsPathFor(path);
            ReloadWeights();
        }

        public void ReloadWeights()
        {
            var weights = LutImage.Load(WeightsPath);
            if (weights != null && (weights.Width != Uv.Width || weights.Height != Uv.Height))
            {
                var r = Sprite != null ? Sprite.rect : new Rect(0, 0, Uv.Width, Uv.Height);
                weights = weights.Width >= (int)r.xMax && weights.Height >= (int)r.yMax
                    ? weights.Crop(new RectInt((int)r.x, (int)r.y, (int)r.width, (int)r.height))
                    : null;
            }
            HasWeightsFile = weights != null;
            Weights = weights;
        }

        public static string WeightsPathFor(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            var dir = System.IO.Path.GetDirectoryName(path) ?? "";
            return System.IO.Path.Combine(dir, "weights." + System.IO.Path.GetFileName(path)).Replace('\\', '/');
        }

        public static string FramePathFromWeights(string path)
        {
            var file = System.IO.Path.GetFileName(path);
            if (!file.StartsWith("weights."))
                return path;
            var dir = System.IO.Path.GetDirectoryName(path) ?? "";
            return System.IO.Path.Combine(dir, file.Substring("weights.".Length)).Replace('\\', '/');
        }

        public static string ReferencePath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            var dir = System.IO.Path.GetDirectoryName(path) ?? "";
            return System.IO.Path.Combine(dir, System.IO.Path.GetFileNameWithoutExtension(path) + ".ref.png").Replace('\\', '/');
        }

        public static bool IsUv(Color32 c) => c.a > 0;

        public static Vector2Int Texel(Color32 c) => new(c.r, c.g);

        public static bool SameUv(Color32 a, Color32 b)
        {
            bool ua = IsUv(a);
            bool ub = IsUv(b);
            if (ua != ub)
                return false;
            return !ua || (a.r == b.r && a.g == b.g);
        }

        public void Release()
        {
            Object.DestroyImmediate(ResultTexture);
            Object.DestroyImmediate(UvTexture);
            Object.DestroyImmediate(WeightsTexture);
            Object.DestroyImmediate(ReferenceTexture);
        }

        public bool HasFile => !string.IsNullOrEmpty(Path) && File.Exists(Path);
    }
}
