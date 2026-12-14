using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LutEditor
{
    public enum MapPattern
    {
        Gradient,
        Random
    }

    public sealed partial class LutSession
    {
        public bool MapEdit { get; private set; }
        public bool MapDirty { get; private set; }
        public bool[] MapSel { get; private set; }
        public readonly List<(Vector2Int a, Vector2Int b)> MapSelEdges = new();
        public Color MapBaseColor { get; private set; } = new(1f, 0.55f, 0.7f, 1f);
        public float MapSpread { get; private set; } = 0.2f;
        public MapPattern MapPattern { get; private set; } = MapPattern.Gradient;
        public int MapSeed { get; private set; } = 1;
        public Texture2D MapPreviewTexture { get; private set; }

        public int MapSelCount { get; private set; }
        public int MapSelEmpty { get; private set; }
        public int MapSelOccupied => MapSelCount - MapSelEmpty;

        private LutImage _mapPreview;

        public void SetMapEdit(bool value)
        {
            MapEdit = value;
            if (!value)
                ClearMapSelection();
            Raise(LutChange.View | LutChange.Tool);
        }

        public void SetMapGenerator(Color baseColor, float spread, MapPattern pattern)
        {
            MapBaseColor = baseColor;
            MapSpread = Mathf.Clamp(spread, 0.01f, 1f);
            MapPattern = pattern;
            RebuildMapPreview();
            Raise(LutChange.Tool);
        }

        public void Reseed()
        {
            MapSeed++;
            RebuildMapPreview();
            Raise(LutChange.Tool);
        }

        public bool ClearMapSelection()
        {
            if (MapSel == null)
                return false;
            MapSel = null;
            MapSelEdges.Clear();
            RebuildMapPreview();
            Raise(LutChange.Tool);
            return true;
        }

        private void ApplyMapShape(bool[] shape, SelectOp op)
        {
            if (op == SelectOp.Replace || MapSel == null || MapSel.Length != shape.Length)
            {
                if (op == SelectOp.Subtract)
                    return;
                MapSel = shape;
            }
            else
            {
                for (int i = 0; i < shape.Length; i++)
                    if (shape[i])
                        MapSel[i] = op == SelectOp.Add;
            }
            if (!MapSel.Any(b => b))
                MapSel = null;
            RebuildMapSelection();
            Raise(LutChange.Tool);
        }

        public void SelectMapRect(RectInt rect, SelectOp op)
        {
            if (Map == null)
                return;
            int w = Map.Width, h = Map.Height;
            var shape = new bool[w * h];
            for (int y = Mathf.Max(0, rect.yMin); y < Mathf.Min(h, rect.yMax); y++)
            for (int x = Mathf.Max(0, rect.xMin); x < Mathf.Min(w, rect.xMax); x++)
                shape[y * w + x] = true;
            ApplyMapShape(shape, op);
        }

        public void SelectMapLasso(IReadOnlyList<Vector2Int> path, SelectOp op)
        {
            if (Map == null || path.Count == 0)
                return;
            int w = Map.Width, h = Map.Height;
            var shape = new bool[w * h];
            for (int i = 0; i < path.Count; i++)
                foreach (var q in Line(path[i], path[(i + 1) % path.Count]))
                    if (q.x >= 0 && q.y >= 0 && q.x < w && q.y < h)
                        shape[q.y * w + q.x] = true;
            if (path.Count > 2)
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (InPolygon(path, x + 0.5f, y + 0.5f))
                        shape[y * w + x] = true;
            ApplyMapShape(shape, op);
        }

        private void RebuildMapSelection()
        {
            MapSelEdges.Clear();
            MapSelCount = MapSelEmpty = 0;
            if (MapSel != null && Map != null)
            {
                int w = Map.Width;
                for (int i = 0; i < MapSel.Length; i++)
                {
                    if (!MapSel[i])
                        continue;
                    MapSelCount++;
                    if (Map.Pixels[i].a == 0)
                        MapSelEmpty++;
                }
                AddEdges(MapSelEdges, w, Map.Height, (x, y) => MapSel[y * w + x], Vector2Int.zero);
            }
            RebuildMapPreview();
        }

        private static Color32 Opaque(Color c) => new((byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f), 255);

        private static bool Resolve(ref Color32 c, HashSet<int> taken)
        {
            if (!taken.Contains(Key(c)))
                return true;
            for (int k = 1; k < 256; k++)
            {
                for (int axis = 0; axis < 3; axis++)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var t = c;
                    int v = (axis == 0 ? t.r : axis == 1 ? t.g : t.b) + sign * k;
                    if (v < 0 || v > 255)
                        continue;
                    if (axis == 0)
                        t.r = (byte)v;
                    else if (axis == 1)
                        t.g = (byte)v;
                    else
                        t.b = (byte)v;
                    if (taken.Contains(Key(t)))
                        continue;
                    c = t;
                    return true;
                }
            }
            return false;
        }

        private LutImage Generate(bool overwrite)
        {
            if (Map == null || MapSel == null)
                return null;
            int w = Map.Width, h = Map.Height;
            var taken = new HashSet<int>();
            foreach (var c in Map.Pixels)
                if (c.a > 0)
                    taken.Add(Key(c));

            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int i = 0; i < MapSel.Length; i++)
            {
                if (!MapSel[i])
                    continue;
                minX = Mathf.Min(minX, i % w);
                maxX = Mathf.Max(maxX, i % w);
                minY = Mathf.Min(minY, i / w);
                maxY = Mathf.Max(maxY, i / w);
            }
            var result = new LutImage(w, h);
            if (maxX < 0)
                return result;
            Color.RGBToHSV(MapBaseColor, out float bh, out float bs, out float bv);
            var rng = new System.Random(MapSeed);
            float spread = MapSpread;
            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                int i = y * w + x;
                if (!MapSel[i] || (!overwrite && Map.Pixels[i].a > 0))
                    continue;
                float hh, ss, vv;
                if (MapPattern == MapPattern.Gradient)
                {
                    float u = maxX > minX ? (x - minX) / (float)(maxX - minX) - 0.5f : 0f;
                    float v = maxY > minY ? (y - minY) / (float)(maxY - minY) - 0.5f : 0f;
                    hh = bh + u * spread * 0.5f;
                    ss = bs;
                    vv = bv + v * spread;
                }
                else
                {
                    hh = bh + ((float)rng.NextDouble() - 0.5f) * spread * 0.5f;
                    ss = bs + ((float)rng.NextDouble() - 0.5f) * spread;
                    vv = bv + ((float)rng.NextDouble() - 0.5f) * spread;
                }
                var c = Opaque(Color.HSVToRGB(Mathf.Repeat(hh, 1f), Mathf.Clamp01(ss), Mathf.Clamp(vv, 0.08f, 1f)));
                if (!Resolve(ref c, taken))
                    continue;
                taken.Add(Key(c));
                result.Pixels[i] = c;
            }
            return result;
        }

        private void RebuildMapPreview()
        {
            _mapPreview = MapEdit ? Generate(MapSelCount > 0 && MapSelEmpty == 0) : null;
            if (_mapPreview == null)
            {
                Object.DestroyImmediate(MapPreviewTexture);
                MapPreviewTexture = null;
                return;
            }
            MapPreviewTexture = _mapPreview.ToTexture(MapPreviewTexture);
        }

        public int OccupiedOutsideUsage(out int files)
        {
            files = 0;
            if (MapSel == null || Map == null)
                return 0;
            var colors = new HashSet<int>();
            for (int i = 0; i < MapSel.Length; i++)
                if (MapSel[i] && Map.Pixels[i].a > 0)
                    colors.Add(Key(Map.Pixels[i]));
            if (colors.Count == 0)
                return 0;
            var prefix = Path.GetFileNameWithoutExtension(MapPath ?? "").Replace(".map", "");
            var loaded = new HashSet<string>(Frames.Select(f => f.WeightsPath));
            int pixels = 0;
            foreach (var file in Directory.GetFiles("Assets", "weights." + prefix + "_*.png", SearchOption.AllDirectories))
            {
                var p = file.Replace('\\', '/');
                if (loaded.Contains(p))
                    continue;
                var img = LutImage.Load(p);
                if (img == null)
                    continue;
                int n = img.Pixels.Count(c => c.a > 0 && colors.Contains(Key(c)));
                if (n == 0)
                    continue;
                pixels += n;
                files++;
            }
            return pixels;
        }

        public int FillMap(bool overwrite)
        {
            if (Map == null || MapSel == null)
                return 0;
            var gen = Generate(overwrite);
            if (gen == null)
                return 0;
            var e = NewEntry();
            e.Items.Add(new HistoryItem { MapImage = true, Pixels = (Color32[])Map.Pixels.Clone() });
            var remap = new Dictionary<int, Color32>();
            int n = 0;
            for (int i = 0; i < gen.Pixels.Length; i++)
            {
                if (gen.Pixels[i].a == 0)
                    continue;
                if (Map.Pixels[i].a > 0)
                    remap[Key(Map.Pixels[i])] = gen.Pixels[i];
                Map.Pixels[i] = gen.Pixels[i];
                n++;
            }
            if (n == 0)
                return 0;
            if (remap.Count > 0)
            {
                foreach (var f in Frames)
                {
                    if (f.Weights == null)
                        continue;
                    var snapshot = (Color32[])f.Weights.Pixels.Clone();
                    bool changed = false;
                    for (int i = 0; i < f.Weights.Pixels.Length; i++)
                    {
                        if (!remap.TryGetValue(Key(f.Weights.Pixels[i]), out var to))
                            continue;
                        f.Weights.Pixels[i] = to;
                        changed = true;
                    }
                    if (!changed)
                        continue;
                    e.Items.Add(new HistoryItem { Frame = f, Pixels = snapshot });
                    f.Dirty = true;
                }
            }
            PushEntry(e);
            MapDirty = true;
            OnMapPixelsChanged();
            Raise(LutChange.Pixels | LutChange.Tool);
            return n;
        }

        private void OnMapPixelsChanged()
        {
            _mapLookup.Clear();
            for (int i = 0; i < Map.Pixels.Length; i++)
                if (Map.Pixels[i].a > 0)
                    _mapLookup[Key(Map.Pixels[i])] = new Vector2Int(i % Map.Width, i / Map.Width);
            MapTexture = Map.ToTexture(MapTexture);
            RebuildAll();
            RebuildMapSelection();
            if (SelMask != null || Floating != null)
                RebuildEdges();
        }

        private bool SaveMap(string stamp)
        {
            if (!MapDirty || Map == null || string.IsNullOrEmpty(MapPath))
                return false;
            var backup = Path.Combine(Path.GetDirectoryName(MapPath) ?? "", BackupFolder, stamp);
            Directory.CreateDirectory(backup);
            if (File.Exists(MapPath))
                File.Copy(MapPath, Path.Combine(backup, Path.GetFileName(MapPath)), true);
            var tex = new Texture2D(Map.Width, Map.Height, TextureFormat.RGBA32, false);
            tex.SetPixels32(Map.Pixels);
            File.WriteAllBytes(MapPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(MapPath, ImportAssetOptions.ForceUpdate);
            MapDirty = false;
            return true;
        }

        private IEnumerable<string> MapFolders()
        {
            var dir = string.IsNullOrEmpty(MapPath) ? null : Path.GetDirectoryName(MapPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(dir))
                yield return dir;
        }

        private void DisposeMapEdit()
        {
            Object.DestroyImmediate(MapPreviewTexture);
            MapPreviewTexture = null;
        }
    }
}
