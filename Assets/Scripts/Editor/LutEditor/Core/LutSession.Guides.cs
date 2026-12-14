using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LutEditor
{
    [Serializable]
    public sealed class MapPart
    {
        public string name;
        public int x;
        public int y;
        public int width;
        public int height;

        public RectInt Rect => new(x, y, width, height);
    }

    [Serializable]
    public sealed class MapPartsFile
    {
        public List<MapPart> parts = new();
    }

    public sealed partial class LutSession
    {
        public bool OnionNext { get; private set; }
        public LutFrame PinnedFrame { get; private set; }
        public Sprite PinnedSprite { get; private set; }
        public Texture2D PinnedTexture { get; private set; }
        private LutImage _pinnedUv;

        public readonly List<MapPart> Parts = new();
        public RectInt? MapRect { get; private set; }
        public int HoverPart { get; private set; } = -1;
        public readonly List<(Vector2Int a, Vector2Int b)> PartEdges = new();

        public void SetOnionNext(bool value)
        {
            OnionNext = value;
            Raise(LutChange.View);
        }

        public void PinCurrent()
        {
            PinnedFrame = Current;
            PinnedSprite = null;
            _pinnedUv = null;
            Raise(LutChange.View);
        }

        public void PinSprite(Sprite sprite)
        {
            PinnedFrame = null;
            PinnedSprite = sprite;
            _pinnedUv = sprite != null ? LutImage.LoadSprite(sprite, out _, out _) : null;
            RebuildPinned();
            Raise(LutChange.View);
        }

        public void Unpin()
        {
            PinnedFrame = null;
            PinnedSprite = null;
            _pinnedUv = null;
            Raise(LutChange.View);
        }

        public Texture2D PinnedResult => PinnedFrame != null && Frames.Contains(PinnedFrame) ? PinnedFrame.ResultTexture : _pinnedUv != null ? PinnedTexture : null;

        public string PinnedName => PinnedFrame != null ? PinnedFrame.Name : PinnedSprite != null ? PinnedSprite.name : null;

        private void RebuildPinned()
        {
            if (_pinnedUv == null)
                return;
            var img = new LutImage(_pinnedUv.Width, _pinnedUv.Height);
            for (int i = 0; i < img.Pixels.Length; i++)
                img.Pixels[i] = Resolve(_pinnedUv.Pixels[i]);
            PinnedTexture = img.ToTexture(PinnedTexture);
        }

        private void DisposeGuides()
        {
            UnityEngine.Object.DestroyImmediate(PinnedTexture);
            PinnedTexture = null;
        }

        private string PartsPath => string.IsNullOrEmpty(MapPath) ? null : Path.ChangeExtension(MapPath, null) + ".parts.json";

        private void LoadParts()
        {
            Parts.Clear();
            MapRect = null;
            HoverPart = -1;
            PartEdges.Clear();
            var path = PartsPath;
            if (path == null || !File.Exists(path))
                return;
            var file = JsonUtility.FromJson<MapPartsFile>(File.ReadAllText(path));
            if (file?.parts != null)
                Parts.AddRange(file.parts);
        }

        private void SaveParts()
        {
            var path = PartsPath;
            if (path == null)
                return;
            File.WriteAllText(path, JsonUtility.ToJson(new MapPartsFile { parts = new List<MapPart>(Parts) }, true));
            AssetDatabase.ImportAsset(path);
        }

        public int PartAt(Vector2Int texel)
        {
            int best = -1;
            int bestArea = int.MaxValue;
            for (int i = 0; i < Parts.Count; i++)
            {
                var r = Parts[i].Rect;
                if (!r.Contains(texel))
                    continue;
                int area = r.width * r.height;
                if (area >= bestArea)
                    continue;
                best = i;
                bestArea = area;
            }
            return best;
        }

        public string PartName(Vector2Int texel)
        {
            int i = PartAt(texel);
            return i >= 0 ? Parts[i].name : null;
        }

        public void SetMapRect(RectInt? rect)
        {
            MapRect = rect;
            Raise(LutChange.Tool);
        }

        public bool AddPart(string name)
        {
            if (!MapRect.HasValue || string.IsNullOrWhiteSpace(name))
                return false;
            var r = MapRect.Value;
            Parts.Add(new MapPart { name = name.Trim(), x = r.x, y = r.y, width = r.width, height = r.height });
            SaveParts();
            MapRect = null;
            UpdateHoverPart();
            Raise(LutChange.Tool);
            return true;
        }

        public void RenamePart(int index, string name)
        {
            if (index < 0 || index >= Parts.Count || string.IsNullOrWhiteSpace(name) || Parts[index].name == name.Trim())
                return;
            Parts[index].name = name.Trim();
            SaveParts();
            Raise(LutChange.Tool);
        }

        public void RemovePart(int index)
        {
            if (index < 0 || index >= Parts.Count)
                return;
            Parts.RemoveAt(index);
            SaveParts();
            UpdateHoverPart();
            Raise(LutChange.Tool);
        }

        private void UpdateHoverPart()
        {
            int part = HoverTexel.HasValue ? PartAt(HoverTexel.Value) : -1;
            if (part == HoverPart && !(part >= 0 && PartEdges.Count == 0))
                return;
            HoverPart = part;
            PartEdges.Clear();
            if (part < 0)
                return;
            var r = Parts[part].Rect;
            PartEdges.Add((new Vector2Int(r.xMin, r.yMin), new Vector2Int(r.xMax, r.yMin)));
            PartEdges.Add((new Vector2Int(r.xMax, r.yMin), new Vector2Int(r.xMax, r.yMax)));
            PartEdges.Add((new Vector2Int(r.xMax, r.yMax), new Vector2Int(r.xMin, r.yMax)));
            PartEdges.Add((new Vector2Int(r.xMin, r.yMax), new Vector2Int(r.xMin, r.yMin)));
        }
    }
}
