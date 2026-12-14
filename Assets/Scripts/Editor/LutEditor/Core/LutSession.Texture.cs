using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LutEditor
{
    public sealed partial class LutSession
    {
        private const int RecentLimit = 12;
        private static readonly Color32 UnusedShade = new(0, 0, 0, 170);

        public bool PaintTexture => TextureView == TextureViewMode.Texture;
        public int ActiveLayer { get; private set; }
        public LutLayer Active => ActiveLayer >= 0 && ActiveLayer < Layers.Count ? Layers[ActiveLayer] : null;
        public Color32 PaintColor { get; private set; } = new(255, 255, 255, 255);
        public readonly List<Color32> RecentColors = new();
        public bool BaseOnly { get; private set; }
        public bool DimUnused { get; private set; } = true;
        public Texture2D UnusedTexture { get; private set; }

        private bool _layerStroke;
        private bool _layerStrokeFromFrame;
        private bool _layerStrokeChanged;
        private Vector2Int? _layerLast;

        public void SetActiveLayer(int index)
        {
            if (index < 0 || index >= Layers.Count)
                return;
            ActiveLayer = index;
            if (!Layers[index].Visible)
            {
                Layers[index].Visible = true;
                RebuildTexturePreview();
            }
            Raise(LutChange.Layers | LutChange.Tool | LutChange.Pixels);
        }

        private void ClampActiveLayer()
        {
            ActiveLayer = Mathf.Clamp(ActiveLayer, 0, Mathf.Max(0, Layers.Count - 1));
        }

        public void SetPaintColor(Color32 color)
        {
            if (PaintColor.Equals(color))
                return;
            PaintColor = color;
            Raise(LutChange.Tool);
        }

        private void RememberColor(Color32 color)
        {
            if (color.a == 0)
                return;
            int at = RecentColors.FindIndex(c => c.Equals(color));
            if (at == 0)
                return;
            if (at > 0)
                RecentColors.RemoveAt(at);
            RecentColors.Insert(0, color);
            if (RecentColors.Count > RecentLimit)
                RecentColors.RemoveAt(RecentColors.Count - 1);
        }

        public void SetBaseOnly(bool value)
        {
            BaseOnly = value;
            Raise(LutChange.Tool);
        }

        public void SetDimUnused(bool value)
        {
            DimUnused = value;
            Raise(LutChange.View);
        }

        private void RebuildTexturePreview()
        {
            RebuildComposite();
            foreach (var f in Frames)
            {
                if (f.Live == null)
                {
                    RebuildFrame(f);
                    continue;
                }
                var result = new LutImage(f.Live.Width, f.Live.Height);
                f.MissingTexels = 0;
                for (int i = 0; i < result.Pixels.Length; i++)
                {
                    var live = f.Live.Pixels[i];
                    var c = Resolve(live);
                    result.Pixels[i] = c;
                    if (LutFrame.IsUv(live) && c.Equals(Missing) && Composite != null)
                        f.MissingTexels++;
                }
                f.ResultTexture = result.ToTexture(f.ResultTexture);
            }
            RebuildStampResult();
            RebuildPinned();
        }

        private void RebuildUnused()
        {
            var size = Map ?? Composite;
            if (size == null)
            {
                Object.DestroyImmediate(UnusedTexture);
                UnusedTexture = null;
                return;
            }
            var used = new bool[size.Width * size.Height];
            foreach (var f in Frames)
            {
                if (f.Live == null)
                    continue;
                foreach (var c in f.Live.Pixels)
                {
                    if (!LutFrame.IsUv(c))
                        continue;
                    var t = LutFrame.Texel(c);
                    if (t.x < size.Width && t.y < size.Height)
                        used[t.y * size.Width + t.x] = true;
                }
            }
            var mask = new LutImage(size.Width, size.Height);
            for (int i = 0; i < used.Length; i++)
                if (!used[i])
                    mask.Pixels[i] = UnusedShade;
            UnusedTexture = mask.ToTexture(UnusedTexture);
        }

        private bool FrameTexel(Vector2Int p, out Vector2Int texel)
        {
            texel = default;
            var f = Current;
            if (f?.Live == null || !f.Live.Contains(p.x, p.y))
                return false;
            var c = f.Live.Get(p.x, p.y);
            if (!LutFrame.IsUv(c))
                return false;
            texel = LutFrame.Texel(c);
            return true;
        }

        private bool BaseAllows(Vector2Int t)
        {
            if (!BaseOnly)
                return true;
            var b = Layers.Count > 0 ? Layers[0].Image : null;
            return b != null && b.Contains(t.x, t.y) && b.Get(t.x, t.y).a > 0;
        }

        private bool PaintTexel(LutLayer layer, Vector2Int t)
        {
            var img = layer.Image;
            if (!img.Contains(t.x, t.y) || !BaseAllows(t))
                return false;
            var c = Tool == LutTool.Eraser ? default : PaintColor;
            if (img.Get(t.x, t.y).Equals(c))
                return false;
            img.Set(t.x, t.y, c);
            return true;
        }

        private void CommitLayer(LutLayer layer)
        {
            layer.Dirty = true;
            RebuildTexturePreview();
            Raise(LutChange.Pixels);
        }

        private bool CanPaintLayer => Active?.Image != null && (Tool == LutTool.Pencil || Tool == LutTool.Eraser);

        public void BeginTextureStroke(Vector2Int texel) => BeginLayerStroke(texel, false);

        public void ContinueTextureStroke(Vector2Int texel)
        {
            if (_layerStroke && !_layerStrokeFromFrame)
                ContinueLayerStroke(texel);
        }

        public void EndTextureStroke()
        {
            if (_layerStroke && !_layerStrokeFromFrame)
                EndLayerStroke();
        }

        private void BeginLayerStroke(Vector2Int p, bool fromFrame)
        {
            if (!CanPaintLayer)
                return;
            var layer = Active;
            PushLayerUndo(layer);
            if (Tool == LutTool.Pencil)
                RememberColor(PaintColor);
            _layerStroke = true;
            _layerStrokeFromFrame = fromFrame;
            _layerStrokeChanged = false;
            _layerLast = p;
            bool changed = PaintLayerAt(layer, p);
            _layerStrokeChanged = changed;
            if (changed)
                CommitLayer(layer);
        }

        private bool PaintLayerAt(LutLayer layer, Vector2Int p)
        {
            if (!_layerStrokeFromFrame)
                return PaintTexel(layer, p);
            return FrameTexel(p, out var t) && PaintTexel(layer, t);
        }

        private void ContinueLayerStroke(Vector2Int p)
        {
            var layer = Active;
            if (layer?.Image == null || !_layerLast.HasValue)
                return;
            var from = _layerLast.Value;
            _layerLast = p;
            bool changed = false;
            foreach (var q in Line(from, p))
                changed |= PaintLayerAt(layer, q);
            if (!changed)
                return;
            _layerStrokeChanged = true;
            CommitLayer(layer);
        }

        private void EndLayerStroke()
        {
            _layerStroke = false;
            _layerLast = null;
            var layer = Active;
            if (!_layerStrokeChanged && layer != null)
                DropLast();
        }

        public void Fill(Vector2Int p, bool fromFrame)
        {
            if (PaintTexture)
            {
                var layer = Active;
                if (layer?.Image == null)
                    return;
                var t = p;
                if (fromFrame && !FrameTexel(p, out t))
                    return;
                PushLayerUndo(layer);
                RememberColor(PaintColor);
                if (FloodFill(layer.Image, t, PaintColor, BaseAllows) > 0)
                    CommitLayer(layer);
                else
                    DropLast();
                return;
            }
            var f = Current;
            if (!fromFrame || f?.Weights == null || !HasBrush)
                return;
            PushUndo(f);
            if (FloodFill(f.Weights, p, BrushColor, null) > 0)
                Commit(f);
            else
                DropLast();
        }

        private static int FloodFill(LutImage img, Vector2Int start, Color32 color, System.Func<Vector2Int, bool> allow)
        {
            if (!img.Contains(start.x, start.y))
                return 0;
            var target = img.Get(start.x, start.y);
            if (target.Equals(color))
                return 0;
            var seen = new bool[img.Pixels.Length];
            var stack = new Stack<Vector2Int>();
            stack.Push(start);
            int count = 0;
            while (stack.Count > 0)
            {
                var q = stack.Pop();
                if (!img.Contains(q.x, q.y))
                    continue;
                int i = q.y * img.Width + q.x;
                if (seen[i])
                    continue;
                seen[i] = true;
                if (!img.Pixels[i].Equals(target))
                    continue;
                if (allow == null || allow(q))
                {
                    img.Pixels[i] = color;
                    count++;
                }
                stack.Push(new Vector2Int(q.x + 1, q.y));
                stack.Push(new Vector2Int(q.x - 1, q.y));
                stack.Push(new Vector2Int(q.x, q.y + 1));
                stack.Push(new Vector2Int(q.x, q.y - 1));
            }
            return count;
        }

        public void PickTextureColor(Vector2Int texel)
        {
            Color32 c = default;
            if (Composite != null && Composite.Contains(texel.x, texel.y))
                c = Composite.Get(texel.x, texel.y);
            if (c.a == 0)
                return;
            PaintColor = c;
            RememberColor(c);
            Raise(LutChange.Tool);
        }

        public string LayerName(int index)
        {
            if (index < 0 || index >= Layers.Count)
                return "—";
            var l = Layers[index];
            var name = l.Texture != null ? l.Texture.name : "—";
            return (index == 0 ? "Основа: " : "") + name + (l.Dirty ? " *" : "");
        }

        public bool CreateLayer(string path, out string message)
        {
            var size = Layers.Count > 0 && Layers[0].Image != null ? Layers[0].Image : Map;
            if (size == null)
            {
                message = "Сначала выбери основу или карту — от неё берётся размер";
                return false;
            }
            if (File.Exists(path))
            {
                message = "Такой файл уже есть";
                return false;
            }
            var tex = new Texture2D(size.Width, size.Height, TextureFormat.RGBA32, false);
            tex.SetPixels32(new Color32[size.Width * size.Height]);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (Layers.Count > 0 && Layers[0].Texture != null)
                CopyImporterSettings(AssetDatabase.GetAssetPath(Layers[0].Texture), path);
            var asset = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (asset == null)
            {
                message = "Не получилось импортировать " + path;
                return false;
            }
            if (Layers.Count == 0)
                SetBase(asset);
            else
                AddLayer(asset);
            SetActiveLayer(Layers.Count - 1);
            message = "Создано: " + path;
            return true;
        }

        public string DefaultLayerFolder()
        {
            var t = Layers.Count > 1 ? Layers[^1].Texture : null;
            var path = t != null ? AssetDatabase.GetAssetPath(t) : null;
            if (!string.IsNullOrEmpty(path))
                return Path.GetDirectoryName(path)?.Replace('\\', '/');
            return AssetDatabase.IsValidFolder(ClothesRoot) ? ClothesRoot : "Assets";
        }

        public bool AnyLayerDirty => Layers.Any(l => l.Dirty);

        private int SaveLayers(string stamp)
        {
            int n = 0;
            foreach (var l in Layers)
            {
                if (!l.Dirty || l.Image == null || l.Texture == null)
                    continue;
                var path = AssetDatabase.GetAssetPath(l.Texture);
                if (string.IsNullOrEmpty(path))
                    continue;
                var backup = Path.Combine(Path.GetDirectoryName(path) ?? "", BackupFolder, stamp);
                Directory.CreateDirectory(backup);
                if (File.Exists(path))
                    File.Copy(path, Path.Combine(backup, Path.GetFileName(path)), true);
                var tex = new Texture2D(l.Image.Width, l.Image.Height, TextureFormat.RGBA32, false);
                tex.SetPixels32(l.Image.Pixels);
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                l.Dirty = false;
                n++;
            }
            return n;
        }

        private IEnumerable<string> LayerFolders() =>
            Layers.Where(l => l.Texture != null)
                .Select(l => Path.GetDirectoryName(AssetDatabase.GetAssetPath(l.Texture))?.Replace('\\', '/'))
                .Where(d => !string.IsNullOrEmpty(d));

        private void ResetLayersFromDisk()
        {
            foreach (var l in Layers)
            {
                l.Image = l.Texture != null ? LutImage.Load(AssetDatabase.GetAssetPath(l.Texture)) : null;
                l.Dirty = false;
            }
            ClearHistory();
        }
    }
}
