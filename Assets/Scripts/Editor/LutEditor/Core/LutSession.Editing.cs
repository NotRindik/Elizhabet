using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LutEditor
{
    public enum LutTool
    {
        Pencil,
        Eraser,
        Fill,
        Stamp,
        Select,
        Lasso
    }

    public sealed partial class LutSession
    {
        private const int UndoLimit = 100;
        public const string BackupFolder = "LutBackup~";
        private const string NewWeightsList = "new-weights.txt";
        private const string ClothesRoot = "Assets/Resources/Sprites/Clothes";

        public LutTool Tool { get; private set; } = LutTool.Pencil;
        public Color32 BrushColor { get; private set; }
        public bool HasBrush { get; private set; }
        public bool Onion { get; private set; }
        public bool ShowProblems { get; private set; } = true;
        public bool ShowCloth { get; private set; }

        public RectInt? StampRect { get; private set; }
        public LutImage StampWeights { get; private set; }
        public Texture2D StampWeightsTexture { get; private set; }
        public Texture2D StampResultTexture { get; private set; }
        public Vector2Int? StampOrigin { get; private set; }
        public Vector2Int? StampHover { get; private set; }

        public Texture2D ClothTexture { get; private set; }
        public int ClothOnlyCount { get; private set; }

        private Vector2Int? _strokeLast;
        private bool _strokeChanged;

        public bool AnyDirty => Frames.Any(f => f.Dirty) || Layers.Any(l => l.Dirty) || MapDirty;
        public int DirtyCount => Frames.Count(f => f.Dirty) + Layers.Count(l => l.Dirty) + (MapDirty ? 1 : 0);

        private void ResetEditState()
        {
            StampOrigin = null;
            StampHover = null;
            CancelStrokes();
            ResetSelection();
            ClearHistory();
        }

        public static bool WeightsOnly(LutTool tool) => tool == LutTool.Stamp || tool == LutTool.Select || tool == LutTool.Lasso;

        private void CancelStrokes()
        {
            if (_layerStroke)
                EndLayerStroke();
            _strokeLast = null;
        }

        private void DisposeEditing()
        {
            UnityEngine.Object.DestroyImmediate(StampWeightsTexture);
            UnityEngine.Object.DestroyImmediate(StampResultTexture);
            UnityEngine.Object.DestroyImmediate(ClothTexture);
            DisposeSelection();
        }

        public void SetTool(LutTool tool)
        {
            if (Tool == tool || (WeightsOnly(tool) && PaintTexture))
                return;
            CancelStrokes();
            if (tool != LutTool.Select && tool != LutTool.Lasso)
                CommitPaste();
            Tool = tool;
            if (tool != LutTool.Stamp)
            {
                StampOrigin = null;
                StampHover = null;
            }
            Raise(LutChange.Tool);
        }

        public void SetBrush(Color32 color)
        {
            if (color.a == 0)
                return;
            BrushColor = color;
            HasBrush = true;
            Raise(LutChange.Tool);
        }

        public bool BrushTexel(out Vector2Int texel)
        {
            texel = default;
            return HasBrush && TryMapTexel(BrushColor, out texel);
        }

        public void SetOnion(bool value)
        {
            Onion = value;
            Raise(LutChange.View);
        }

        public void SetShowProblems(bool value)
        {
            ShowProblems = value;
            Raise(LutChange.View);
        }

        public void SetShowCloth(bool value)
        {
            ShowCloth = value;
            if (value)
                RebuildClothMask();
            Raise(LutChange.View);
        }

        public void PickTexel(Vector2Int texel)
        {
            var c = MapColor(texel);
            if (c.a > 0)
                SetBrush(c);
        }

        public void PickFramePixel(Vector2Int p)
        {
            if (PaintTexture)
            {
                if (FrameTexel(p, out var t))
                    PickTextureColor(t);
                return;
            }
            var f = Current;
            if (f?.Weights == null || !f.Weights.Contains(p.x, p.y))
                return;
            var c = f.Weights.Get(p.x, p.y);
            if (c.a > 0 && TryMapTexel(c, out _))
                SetBrush(c);
        }

        private void Commit(LutFrame f)
        {
            f.Dirty = true;
            RebuildFrame(f);
            RebuildUnused();
            if (SelMask != null || Floating != null)
                RebuildEdges();
            Raise(LutChange.Pixels);
        }

        public void BeginStroke(Vector2Int p)
        {
            if (PaintTexture)
            {
                BeginLayerStroke(p, true);
                return;
            }
            var f = Current;
            if (f?.Weights == null || (Tool != LutTool.Pencil && Tool != LutTool.Eraser))
                return;
            if (Tool == LutTool.Pencil && !HasBrush)
                return;
            PushUndo(f);
            _strokeChanged = false;
            _strokeLast = p;
            PaintPixel(f, p);
            if (_strokeChanged)
                Commit(f);
        }

        public void ContinueStroke(Vector2Int p)
        {
            if (_layerStroke)
            {
                if (_layerStrokeFromFrame)
                    ContinueLayerStroke(p);
                return;
            }
            var f = Current;
            if (f?.Weights == null || !_strokeLast.HasValue)
                return;
            var from = _strokeLast.Value;
            _strokeLast = p;
            bool before = _strokeChanged;
            _strokeChanged = false;
            foreach (var q in Line(from, p))
                PaintPixel(f, q);
            if (_strokeChanged)
                Commit(f);
            _strokeChanged |= before;
        }

        public void EndStroke()
        {
            if (_layerStroke)
            {
                if (_layerStrokeFromFrame)
                    EndLayerStroke();
                return;
            }
            var f = Current;
            if (!_strokeLast.HasValue)
                return;
            _strokeLast = null;
            if (!_strokeChanged && f != null)
                DropLast();
        }

        private void PaintPixel(LutFrame f, Vector2Int p)
        {
            if (!f.Weights.Contains(p.x, p.y))
                return;
            var c = Tool == LutTool.Eraser ? default : BrushColor;
            var old = f.Weights.Get(p.x, p.y);
            if (old.Equals(c))
                return;
            f.Weights.Set(p.x, p.y, c);
            _strokeChanged = true;
        }

        private static IEnumerable<Vector2Int> Line(Vector2Int a, Vector2Int b)
        {
            int dx = Mathf.Abs(b.x - a.x), sx = a.x < b.x ? 1 : -1;
            int dy = -Mathf.Abs(b.y - a.y), sy = a.y < b.y ? 1 : -1;
            int err = dx + dy;
            int x = a.x, y = a.y;
            while (true)
            {
                yield return new Vector2Int(x, y);
                if (x == b.x && y == b.y)
                    yield break;
                int e2 = 2 * err;
                if (e2 >= dy)
                {
                    err += dy;
                    x += sx;
                }
                if (e2 <= dx)
                {
                    err += dx;
                    y += sy;
                }
            }
        }

        public void Undo()
        {
            if (RevertFreeTransform() || CancelPaste())
                return;
            HistoryUndo();
        }

        public void Redo()
        {
            CommitPaste();
            HistoryRedo();
        }

        public bool CopyFromPrevious()
        {
            var f = Current;
            if (f?.Weights == null || Selected <= 0)
                return false;
            var prev = Frames[Selected - 1];
            if (prev.Weights == null || prev.Weights.Width != f.Weights.Width || prev.Weights.Height != f.Weights.Height)
                return false;
            PushUndo(f);
            Array.Copy(prev.Weights.Pixels, f.Weights.Pixels, f.Weights.Pixels.Length);
            Commit(f);
            return true;
        }

        public int TakeFromUv()
        {
            var f = Current;
            if (f?.Weights == null || Map == null)
                return 0;
            var e = NewEntry();
            int changed = TakeFromUv(f, e);
            if (changed == 0)
                return 0;
            PushEntry(e);
            RebuildUnused();
            Raise(LutChange.Pixels);
            return changed;
        }

        public int TakeFromUvAll(out int frames)
        {
            frames = 0;
            if (Map == null)
                return 0;
            var e = NewEntry();
            int total = 0;
            foreach (var f in Frames)
            {
                if (f.Weights == null || f.Live == null)
                    continue;
                int n = TakeFromUv(f, e);
                if (n == 0)
                    continue;
                total += n;
                frames++;
            }
            if (total == 0)
                return 0;
            PushEntry(e);
            RebuildUnused();
            if (SelMask != null || Floating != null)
                RebuildEdges();
            Raise(LutChange.Pixels);
            return total;
        }

        private int TakeFromUv(LutFrame f, HistoryEntry entry)
        {
            var snapshot = (Color32[])f.Weights.Pixels.Clone();
            int changed = 0;
            for (int i = 0; i < f.Uv.Pixels.Length; i++)
            {
                var uv = f.Uv.Pixels[i];
                if (LutFrame.SameUv(f.Live.Pixels[i], uv))
                    continue;
                Color32 target = default;
                if (LutFrame.IsUv(uv))
                {
                    target = MapColor(LutFrame.Texel(uv));
                    if (target.a == 0)
                        continue;
                }
                f.Weights.Pixels[i] = target;
                changed++;
            }
            if (changed == 0)
                return 0;
            entry.Items.Add(new HistoryItem { Frame = f, Pixels = snapshot });
            f.Dirty = true;
            RebuildFrame(f);
            return changed;
        }

        public void SetStampRect(RectInt rect)
        {
            if (Map == null || rect.width <= 0 || rect.height <= 0)
                return;
            StampRect = rect;
            StampWeights = Map.Crop(rect);
            StampWeightsTexture = StampWeights.ToTexture(StampWeightsTexture);
            RebuildStampResult();
            StampOrigin = null;
            Raise(LutChange.Tool);
        }

        private void RebuildStampResult()
        {
            if (StampWeights == null)
                return;
            var img = new LutImage(StampWeights.Width, StampWeights.Height);
            for (int i = 0; i < img.Pixels.Length; i++)
                if (TryMapTexel(StampWeights.Pixels[i], out var t))
                    img.Pixels[i] = Resolve(new Color32((byte)t.x, (byte)t.y, 0, 255));
            StampResultTexture = img.ToTexture(StampResultTexture);
        }

        public Vector2Int StampOriginFor(Vector2Int pixel) =>
            StampWeights == null ? pixel : pixel - new Vector2Int(StampWeights.Width / 2, StampWeights.Height / 2);

        public void SetStampHover(Vector2Int? pixel)
        {
            var origin = pixel.HasValue && StampWeights != null ? StampOriginFor(pixel.Value) : (Vector2Int?)null;
            if (StampHover == origin)
                return;
            StampHover = origin;
            Raise(LutChange.Tool);
        }

        public void PlaceStamp(Vector2Int pixel)
        {
            if (StampWeights == null)
                return;
            StampOrigin = StampOriginFor(pixel);
            Raise(LutChange.Tool);
        }

        public bool MoveStamp(Vector2Int delta)
        {
            if (!StampOrigin.HasValue)
                return false;
            StampOrigin += delta;
            Raise(LutChange.Tool);
            return true;
        }

        public bool CancelStamp()
        {
            if (!StampOrigin.HasValue)
                return false;
            StampOrigin = null;
            Raise(LutChange.Tool);
            return true;
        }

        public bool CommitStamp()
        {
            var f = Current;
            if (!StampOrigin.HasValue || StampWeights == null || f?.Weights == null)
                return false;
            PushUndo(f);
            var o = StampOrigin.Value;
            for (int y = 0; y < StampWeights.Height; y++)
            for (int x = 0; x < StampWeights.Width; x++)
            {
                var c = StampWeights.Get(x, y);
                if (c.a == 0 || !f.Weights.Contains(o.x + x, o.y + y))
                    continue;
                f.Weights.Set(o.x + x, o.y + y, c);
            }
            StampOrigin = null;
            Commit(f);
            Raise(LutChange.Tool);
            return true;
        }

        private void RebuildClothMask()
        {
            if (Map == null)
                return;
            var cloth = new bool[Map.Pixels.Length];
            var paths = new HashSet<string>();
            if (AssetDatabase.IsValidFolder(ClothesRoot))
                foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ClothesRoot }))
                    paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            for (int i = 1; i < Layers.Count; i++)
                if (Layers[i].Texture != null)
                    paths.Add(AssetDatabase.GetAssetPath(Layers[i].Texture));
            foreach (var path in paths)
            {
                var img = LutImage.Load(path);
                if (img == null || img.Width != Map.Width || img.Height != Map.Height)
                    continue;
                for (int i = 0; i < cloth.Length; i++)
                    if (img.Pixels[i].a > 0)
                        cloth[i] = true;
            }
            var nude = Layers.Count > 0 ? Layers[0].Image : null;
            var mask = new LutImage(Map.Width, Map.Height);
            var color = new Color32(0, 220, 255, 255);
            ClothOnlyCount = 0;
            for (int i = 0; i < cloth.Length; i++)
            {
                if (!cloth[i])
                    continue;
                bool nudeHas = nude != null && nude.Width == Map.Width && nude.Height == Map.Height && nude.Pixels[i].a > 0;
                if (nudeHas)
                    continue;
                mask.Pixels[i] = color;
                ClothOnlyCount++;
            }
            ClothTexture = mask.ToTexture(ClothTexture);
        }

        public int Save(out string message)
        {
            message = "";
            SaveAnchors();
            CommitPaste();
            var dirty = Frames.Where(f => f.Dirty).ToList();
            if (dirty.Count == 0 && !AnyLayerDirty && !MapDirty)
                return 0;

            var stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            bool map = SaveMap(stamp);
            int layers = SaveLayers(stamp);
            var created = new List<LutFrame>();
            var written = new List<LutFrame>();
            var skipped = new List<string>();

            foreach (var f in dirty)
            {
                if (!f.FullImage || string.IsNullOrEmpty(f.WeightsPath))
                {
                    skipped.Add(f.Name);
                    continue;
                }
                var dir = Path.GetDirectoryName(f.Path) ?? "";
                var backup = Path.Combine(dir, BackupFolder, stamp);
                Directory.CreateDirectory(backup);
                if (File.Exists(f.WeightsPath))
                    File.Copy(f.WeightsPath, Path.Combine(backup, Path.GetFileName(f.WeightsPath)), true);
                else
                {
                    created.Add(f);
                    File.AppendAllText(Path.Combine(backup, NewWeightsList), Path.GetFileName(f.WeightsPath) + "\n");
                }
                if (File.Exists(f.Path))
                    File.Copy(f.Path, Path.Combine(backup, Path.GetFileName(f.Path)), true);

                var tex = new Texture2D(f.Weights.Width, f.Weights.Height, TextureFormat.RGBA32, false);
                tex.SetPixels32(f.Weights.Pixels);
                File.WriteAllBytes(f.WeightsPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                written.Add(f);
            }

            foreach (var f in written)
            {
                AssetDatabase.ImportAsset(f.WeightsPath, ImportAssetOptions.ForceUpdate);
                if (created.Contains(f))
                    CopyImporterSettings(f.Path, f.WeightsPath);
            }

            foreach (var f in written)
            {
                var uv = LutImage.Load(f.Path);
                if (uv != null && uv.Width == f.Uv.Width && uv.Height == f.Uv.Height)
                    f.Uv = uv;
                f.HasWeightsFile = true;
                f.Dirty = false;
            }

            RebuildAll();
            Raise(LutChange.Pixels | LutChange.Frames | LutChange.Layers);
            message = $"Сохранено кадров: {written.Count}, текстур: {layers}{(map ? ", карта" : "")}, копия в {BackupFolder}/{stamp}";
            if (skipped.Count > 0)
                message += $". Пропущены (кадр — часть листа): {string.Join(", ", skipped)}";
            return written.Count + layers;
        }

        private static void CopyImporterSettings(string from, string to)
        {
            if (AssetImporter.GetAtPath(from) is not TextureImporter src || AssetImporter.GetAtPath(to) is not TextureImporter dst)
                return;
            var settings = new TextureImporterSettings();
            src.ReadTextureSettings(settings);
            dst.SetTextureSettings(settings);
            dst.textureCompression = src.textureCompression;
            dst.SaveAndReimport();
        }

        private IEnumerable<string> FrameFolders() =>
            Frames.Select(f => Path.GetDirectoryName(f.Path)?.Replace('\\', '/')).Where(d => !string.IsNullOrEmpty(d)).Concat(LayerFolders()).Concat(MapFolders()).Distinct();

        public List<string> Backups()
        {
            var names = new HashSet<string>();
            foreach (var dir in FrameFolders())
            {
                var root = Path.Combine(dir, BackupFolder);
                if (!Directory.Exists(root))
                    continue;
                foreach (var sub in Directory.GetDirectories(root))
                    names.Add(Path.GetFileName(sub));
            }
            return names.OrderByDescending(n => n, StringComparer.Ordinal).ToList();
        }

        public int Rollback(string backup)
        {
            var weights = new List<string>();
            var maps = new List<string>();
            var others = new List<(string src, string dst)>();
            foreach (var dir in FrameFolders())
            {
                var root = Path.Combine(dir, BackupFolder, backup);
                if (!Directory.Exists(root))
                    continue;
                var list = Path.Combine(root, NewWeightsList);
                if (File.Exists(list))
                    foreach (var name in File.ReadAllLines(list))
                        if (!string.IsNullOrWhiteSpace(name))
                            AssetDatabase.DeleteAsset(Path.Combine(dir, name.Trim()).Replace('\\', '/'));
                foreach (var file in Directory.GetFiles(root, "*.png"))
                {
                    var dst = Path.Combine(dir, Path.GetFileName(file)).Replace('\\', '/');
                    if (file.EndsWith(".map.png"))
                    {
                        File.Copy(file, dst, true);
                        maps.Add(dst);
                    }
                    else if (Path.GetFileName(file).StartsWith("weights."))
                    {
                        File.Copy(file, dst, true);
                        weights.Add(dst);
                    }
                    else
                        others.Add((file, dst));
                }
            }
            foreach (var m in maps)
                AssetDatabase.ImportAsset(m, ImportAssetOptions.ForceUpdate);
            foreach (var w in weights)
                AssetDatabase.ImportAsset(w, ImportAssetOptions.ForceUpdate);
            foreach (var (src, dst) in others)
            {
                File.Copy(src, dst, true);
                AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceUpdate);
            }

            foreach (var f in Frames)
            {
                var uv = LutImage.Load(f.Path);
                if (uv != null && f.FullImage && uv.Width == f.Uv.Width && uv.Height == f.Uv.Height)
                    f.Uv = uv;
                f.ReloadWeights();
                f.Dirty = false;
            }
            ClearHistory();
            if (!string.IsNullOrEmpty(MapPath))
                LoadMap(MapPath);
            ResetLayersFromDisk();
            RebuildAll();
            Raise(LutChange.Pixels | LutChange.Frames | LutChange.Layers);
            return weights.Count + maps.Count + others.Count;
        }
    }
}
