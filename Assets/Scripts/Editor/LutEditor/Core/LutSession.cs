using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace LutEditor
{
    [Flags]
    public enum LutChange
    {
        None = 0,
        Frames = 1,
        Selection = 2,
        Layers = 4,
        Hover = 8,
        View = 16,
        Pixels = 32,
        Tool = 64,
        Focus = 128,
        Anchors = 256
    }

    public enum FrameViewMode
    {
        Result,
        Weights,
        Uv,
        Reference
    }

    public enum TextureViewMode
    {
        Map,
        Texture
    }

    public sealed class LutLayer
    {
        public Texture2D Texture;
        public LutImage Image;
        public bool Visible = true;
        public bool Dirty;
    }

    public sealed partial class LutSession : IDisposable
    {
        private const string PrefsBase = "LutEditor.Base.";

        public readonly List<LutFrame> Frames = new();
        public readonly List<(int frame, float duration)> Sequence = new();
        public readonly List<LutLayer> Layers = new();

        public string SourceName { get; private set; } = "";
        public float Fps { get; private set; } = 12f;
        public int Selected { get; private set; } = -1;
        public Vector2Int? HoverTexel { get; private set; }
        public Vector2Int? HoverFramePixel { get; private set; }
        public FrameViewMode ViewMode { get; private set; } = FrameViewMode.Result;
        public float ReferenceOpacity { get; private set; } = 0.5f;
        public bool Grid { get; private set; } = true;
        public TextureViewMode TextureView { get; private set; } = TextureViewMode.Map;

        public string MapPath { get; private set; }
        public LutImage Map { get; private set; }
        public Texture2D MapTexture { get; private set; }
        private readonly Dictionary<int, Vector2Int> _mapLookup = new();

        public LutImage Composite { get; private set; }
        public Texture2D CompositeTexture { get; private set; }

        public event Action<LutChange> Changed;

        public LutFrame Current => Selected >= 0 && Selected < Frames.Count ? Frames[Selected] : null;

        public static readonly Color32 Missing = new(255, 0, 255, 255);

        public void Dispose()
        {
            ClearFrames();
            UnityEngine.Object.DestroyImmediate(CompositeTexture);
            CompositeTexture = null;
            UnityEngine.Object.DestroyImmediate(MapTexture);
            MapTexture = null;
            UnityEngine.Object.DestroyImmediate(UnusedTexture);
            UnusedTexture = null;
            DisposeGuides();
            DisposeMapEdit();
            DisposeEditing();
        }

        private void Raise(LutChange change) => Changed?.Invoke(change);

        private void ClearFrames()
        {
            foreach (var f in Frames)
                f.Release();
            Frames.Clear();
            Sequence.Clear();
        }

        public bool Load(IEnumerable<UnityEngine.Object> objects)
        {
            var list = objects.Where(o => o != null).ToList();
            if (list.Count == 0)
                return false;

            var sprites = new List<Sprite>();
            var timeline = new List<(Sprite sprite, float time)>();
            float fps = 12f;
            string name = list[0].name;

            if (list.Count == 1 && list[0] is AnimationClip clip)
            {
                fps = clip.frameRate > 0f ? clip.frameRate : 12f;
                var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip)
                    .Where(b => b.propertyName == "m_Sprite")
                    .OrderByDescending(b => AnimationUtility.GetObjectReferenceCurve(clip, b).Length)
                    .FirstOrDefault();
                if (binding.propertyName != null)
                {
                    foreach (var key in AnimationUtility.GetObjectReferenceCurve(clip, binding))
                        if (key.value is Sprite s)
                            timeline.Add((s, key.time));
                    if (timeline.Count > 0)
                        timeline.Add((null, Mathf.Max(clip.length, timeline[^1].time + 1f / fps)));
                }
                sprites.AddRange(timeline.Where(t => t.sprite != null).Select(t => t.sprite).Distinct());
            }
            else
            {
                foreach (var o in list)
                    CollectSprites(o, sprites);
                sprites = sprites.Distinct().ToList();
            }

            if (sprites.Count == 0)
                return false;

            ClearFrames();
            SourceName = name;
            Fps = fps;
            FromClip = timeline.Count > 1;
            FocusPixel = null;
            _problemFrame = -1;

            var index = new Dictionary<Sprite, int>();
            foreach (var sprite in sprites)
            {
                var uv = LutImage.LoadSprite(sprite, out var path, out bool full);
                if (uv == null)
                    continue;
                index[sprite] = Frames.Count;
                Frames.Add(new LutFrame(sprite, path, uv, full));
            }

            if (timeline.Count > 1)
            {
                for (int i = 0; i < timeline.Count - 1; i++)
                    if (timeline[i].sprite != null && index.TryGetValue(timeline[i].sprite, out int fi))
                        Sequence.Add((fi, Mathf.Max(1e-3f, timeline[i + 1].time - timeline[i].time)));
            }
            else
            {
                for (int i = 0; i < Frames.Count; i++)
                    Sequence.Add((i, 1f / Fps));
            }

            Selected = Frames.Count > 0 ? 0 : -1;
            HoverTexel = null;
            HoverFramePixel = null;

            LoadMap(FindMapPath(Frames.Count > 0 ? Frames[0].Name : null));
            ResetEditState();
            if (Layers.Count == 0)
                TryRestoreBase();
            RestoreAnchors();
            RebuildAll();
            Raise(LutChange.Frames | LutChange.Selection | LutChange.Pixels);
            return Frames.Count > 0;
        }

        private static void CollectSprites(UnityEngine.Object o, List<Sprite> sprites)
        {
            switch (o)
            {
                case Sprite s:
                    sprites.AddRange(FrameSprites(AssetDatabase.GetAssetPath(s), s.name));
                    return;
                case Texture2D t:
                    sprites.AddRange(FrameSprites(AssetDatabase.GetAssetPath(t), null));
                    return;
                case DefaultAsset folder:
                    var dir = AssetDatabase.GetAssetPath(folder);
                    if (!AssetDatabase.IsValidFolder(dir))
                        return;
                    var files = Directory.GetFiles(dir, "*.png")
                        .Select(p => p.Replace('\\', '/'))
                        .Where(p => !Path.GetFileName(p).StartsWith("weights.") && !p.EndsWith(".ref.png") && !p.EndsWith(".map.png"))
                        .OrderBy(p => NaturalKey(Path.GetFileNameWithoutExtension(p)), StringComparer.Ordinal);
                    foreach (var file in files)
                        sprites.AddRange(AssetDatabase.LoadAllAssetsAtPath(file).OfType<Sprite>());
                    return;
            }
        }

        private static IEnumerable<Sprite> FrameSprites(string path, string spriteName)
        {
            var framePath = LutFrame.FramePathFromWeights(path);
            if (framePath != path && !File.Exists(framePath))
                framePath = path;
            var all = AssetDatabase.LoadAllAssetsAtPath(framePath).OfType<Sprite>().ToList();
            if (spriteName == null || framePath != path)
                return all;
            return all.Where(s => s.name == spriteName);
        }

        private static string FindMapPath(string frameName)
        {
            if (string.IsNullOrEmpty(frameName) || !frameName.Contains('_'))
                return null;
            var mapName = frameName.Split('_')[0] + ".map";
            foreach (var guid in AssetDatabase.FindAssets(mapName + " t:Texture2D"))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(p) == mapName && p.EndsWith(".png"))
                    return p;
            }
            return null;
        }

        private static int Key(Color32 c) => c.r | (c.g << 8) | (c.b << 16) | (c.a << 24);

        public void LoadMap(string path)
        {
            MapPath = path;
            MapDirty = false;
            MapSel = null;
            MapSelEdges.Clear();
            Map = LutImage.Load(path);
            _mapLookup.Clear();
            LoadParts();
            if (Map == null)
            {
                UnityEngine.Object.DestroyImmediate(MapTexture);
                MapTexture = null;
                return;
            }
            for (int i = 0; i < Map.Pixels.Length; i++)
                if (Map.Pixels[i].a > 0)
                    _mapLookup[Key(Map.Pixels[i])] = new Vector2Int(i % Map.Width, i / Map.Width);
            MapTexture = Map.ToTexture(MapTexture);
        }

        public void SetMap(Texture2D tex)
        {
            LoadMap(tex != null ? AssetDatabase.GetAssetPath(tex) : null);
            foreach (var f in Frames)
                if (!f.HasWeightsFile && !f.Dirty)
                    f.Weights = null;
            RebuildAll();
            Raise(LutChange.Layers | LutChange.Pixels);
        }

        public bool TryMapTexel(Color32 weight, out Vector2Int texel) => _mapLookup.TryGetValue(Key(weight), out texel);

        public Color32 MapColor(Vector2Int texel) => Map != null && Map.Contains(texel.x, texel.y) ? Map.Get(texel.x, texel.y) : default;

        public void SetTextureView(TextureViewMode mode)
        {
            if (TextureView == mode)
                return;
            TextureView = mode;
            CancelStrokes();
            if (mode == TextureViewMode.Texture)
                CommitPaste();
            if (mode == TextureViewMode.Texture && WeightsOnly(Tool))
            {
                Tool = LutTool.Pencil;
                StampOrigin = null;
                StampHover = null;
            }
            Raise(LutChange.View | LutChange.Tool);
        }

        private static string NaturalKey(string s) => Regex.Replace(s, @"\d+", m => m.Value.PadLeft(8, '0'));

        private string BaseKey()
        {
            var path = Frames.Count > 0 ? Frames[0].Path : null;
            return string.IsNullOrEmpty(path) ? null : PrefsBase + Path.GetDirectoryName(path)?.Replace('\\', '/');
        }

        private void TryRestoreBase()
        {
            var key = BaseKey();
            if (key == null)
                return;
            var guid = EditorPrefs.GetString(key, "");
            var tex = string.IsNullOrEmpty(guid) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid));
            if (tex != null)
                Layers.Add(MakeLayer(tex));
        }

        private static LutLayer MakeLayer(Texture2D tex) => new() { Texture = tex, Image = LutImage.Load(AssetDatabase.GetAssetPath(tex)) };

        public void SetBase(Texture2D tex)
        {
            if (tex == null)
            {
                if (Layers.Count > 0)
                    Layers.RemoveAt(0);
            }
            else if (Layers.Count == 0)
                Layers.Add(MakeLayer(tex));
            else
                Layers[0] = MakeLayer(tex);

            var key = BaseKey();
            if (key != null && tex != null)
                EditorPrefs.SetString(key, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(tex)));
            RebuildAll();
            Raise(LutChange.Layers | LutChange.Pixels);
        }

        public void AddLayer(Texture2D tex)
        {
            if (tex == null)
                return;
            if (Layers.Count == 0)
            {
                SetBase(tex);
                return;
            }
            Layers.Add(MakeLayer(tex));
            ActiveLayer = Layers.Count - 1;
            RebuildAll();
            Raise(LutChange.Layers | LutChange.Pixels);
        }

        public void RemoveLayer(int index)
        {
            if (index <= 0 || index >= Layers.Count)
                return;
            Layers.RemoveAt(index);
            if (ActiveLayer >= index)
                ActiveLayer--;
            ClampActiveLayer();
            RebuildAll();
            Raise(LutChange.Layers | LutChange.Pixels);
        }

        public void SetLayerVisible(int index, bool visible)
        {
            if (index < 0 || index >= Layers.Count || Layers[index].Visible == visible)
                return;
            if (!visible && index == ActiveLayer)
                ActiveLayer = 0;
            Layers[index].Visible = visible;
            RebuildAll();
            Raise(LutChange.Layers | LutChange.Pixels);
        }

        public void ReloadLayers()
        {
            ResetLayersFromDisk();
            RebuildAll();
            Raise(LutChange.Layers | LutChange.Pixels);
        }

        private void RebuildComposite()
        {
            var visible = Layers.Where(l => l.Visible && l.Image != null).ToList();
            if (visible.Count == 0)
            {
                Composite = null;
                return;
            }
            var size = visible[0].Image;
            var result = new LutImage(size.Width, size.Height);
            foreach (var layer in visible)
            {
                var img = layer.Image;
                for (int y = 0; y < result.Height; y++)
                for (int x = 0; x < result.Width; x++)
                {
                    if (!img.Contains(x, y))
                        continue;
                    var src = img.Get(x, y);
                    if (src.a == 0)
                        continue;
                    var dst = result.Get(x, y);
                    result.Set(x, y, src.a == 255 ? src : Over(src, dst));
                }
            }
            Composite = result;
            CompositeTexture = result.ToTexture(CompositeTexture);
        }

        private static Color32 Over(Color32 src, Color32 dst)
        {
            float sa = src.a / 255f;
            float da = dst.a / 255f;
            float a = sa + da * (1f - sa);
            if (a <= 0f)
                return default;
            Color32 c = default;
            c.r = (byte)Mathf.RoundToInt((src.r * sa + dst.r * da * (1f - sa)) / a);
            c.g = (byte)Mathf.RoundToInt((src.g * sa + dst.g * da * (1f - sa)) / a);
            c.b = (byte)Mathf.RoundToInt((src.b * sa + dst.b * da * (1f - sa)) / a);
            c.a = (byte)Mathf.RoundToInt(a * 255f);
            return c;
        }

        public Color32 Resolve(Color32 uv)
        {
            if (!LutFrame.IsUv(uv))
                return default;
            var t = LutFrame.Texel(uv);
            if (Composite == null)
            {
                if (Map == null)
                    return uv;
                var m = MapColor(t);
                return m.a == 0 ? Missing : m;
            }
            if (!Composite.Contains(t.x, t.y))
                return Missing;
            var c = Composite.Get(t.x, t.y);
            return c.a == 0 ? Missing : c;
        }

        public void RebuildAll()
        {
            RebuildComposite();
            foreach (var f in Frames)
                RebuildFrame(f);
            RebuildStampResult();
            RebuildUnused();
            RebuildPinned();
            if (ShowCloth)
                RebuildClothMask();
        }

        public void RebuildFrame(LutFrame f)
        {
            if (f.Weights == null && Map != null)
                f.Weights = WeightsFromUv(f.Uv);
            f.Live = f.Weights != null && Map != null ? UvFromWeights(f.Weights) : f.Uv;

            int n = f.Uv.Pixels.Length;
            var result = new LutImage(f.Uv.Width, f.Uv.Height);
            f.Problems.Clear();
            int width = f.Uv.Width;
            f.Unmapped = f.Mismatch = f.MissingTexels = 0;
            for (int i = 0; i < n; i++)
            {
                var live = f.Live.Pixels[i];
                var c = Resolve(live);
                result.Pixels[i] = c;
                if (LutFrame.IsUv(live) && c.Equals(Missing) && Composite != null)
                    f.MissingTexels++;
                if (f.Weights == null || Map == null)
                    continue;
                var w = f.Weights.Pixels[i];
                if (w.a > 0 && !TryMapTexel(w, out _))
                {
                    f.Problems.Add((new Vector2Int(i % width, i / width), true));
                    f.Unmapped++;
                }
                else if (!LutFrame.SameUv(live, f.Uv.Pixels[i]))
                {
                    f.Problems.Add((new Vector2Int(i % width, i / width), false));
                    f.Mismatch++;
                }
            }
            f.ResultTexture = result.ToTexture(f.ResultTexture);
            f.UvTexture = f.Uv.ToTexture(f.UvTexture);
            f.WeightsTexture = f.Weights != null ? f.Weights.ToTexture(f.WeightsTexture) : null;
            if (f.Reference != null && f.ReferenceTexture == null)
                f.ReferenceTexture = f.Reference.ToTexture();
        }

        private LutImage UvFromWeights(LutImage weights)
        {
            var uv = new LutImage(weights.Width, weights.Height);
            for (int i = 0; i < weights.Pixels.Length; i++)
                if (TryMapTexel(weights.Pixels[i], out var t))
                    uv.Pixels[i] = new Color32((byte)t.x, (byte)t.y, 0, 255);
            return uv;
        }

        private LutImage WeightsFromUv(LutImage uv)
        {
            var w = new LutImage(uv.Width, uv.Height);
            for (int i = 0; i < uv.Pixels.Length; i++)
                if (LutFrame.IsUv(uv.Pixels[i]))
                    w.Pixels[i] = MapColor(LutFrame.Texel(uv.Pixels[i]));
            return w;
        }

        public void Select(int index)
        {
            index = Mathf.Clamp(index, -1, Frames.Count - 1);
            if (index == Selected)
                return;
            OnFrameSwitch(index);
            Selected = index;
            FocusPixel = null;
            RebuildEdges();
            Raise(LutChange.Selection | LutChange.Tool);
        }

        public void SetHoverTexel(Vector2Int? texel)
        {
            if (HoverTexel == texel && HoverFramePixel == null)
                return;
            HoverTexel = texel;
            HoverFramePixel = null;
            UpdateHoverPart();
            Raise(LutChange.Hover);
        }

        public void SetHoverFramePixel(Vector2Int? pixel)
        {
            Vector2Int? texel = null;
            var f = Current;
            if (pixel.HasValue && f?.Live != null && f.Live.Contains(pixel.Value.x, pixel.Value.y))
            {
                var c = f.Live.Get(pixel.Value.x, pixel.Value.y);
                if (LutFrame.IsUv(c))
                    texel = LutFrame.Texel(c);
            }
            if (HoverFramePixel == pixel && HoverTexel == texel)
                return;
            HoverFramePixel = pixel;
            HoverTexel = texel;
            UpdateHoverPart();
            Raise(LutChange.Hover);
        }

        public void SetViewMode(FrameViewMode mode)
        {
            if (ViewMode == mode)
                return;
            ViewMode = mode;
            Raise(LutChange.View);
        }

        public void SetReferenceOpacity(float value)
        {
            ReferenceOpacity = Mathf.Clamp01(value);
            Raise(LutChange.View);
        }

        public void SetGrid(bool value)
        {
            if (Grid == value)
                return;
            Grid = value;
            Raise(LutChange.View);
        }

        public void CollectUsage(LutFrame f, Vector2Int texel, List<Vector2Int> into)
        {
            into.Clear();
            if (f?.Live == null)
                return;
            var px = f.Live.Pixels;
            int w = f.Live.Width;
            for (int i = 0; i < px.Length; i++)
                if (LutFrame.IsUv(px[i]) && px[i].r == texel.x && px[i].g == texel.y)
                    into.Add(new Vector2Int(i % w, i / w));
        }

        public void CollectUsedTexels(LutFrame f, HashSet<Vector2Int> into)
        {
            into.Clear();
            if (f?.Live == null)
                return;
            foreach (var c in f.Live.Pixels)
                if (LutFrame.IsUv(c))
                    into.Add(LutFrame.Texel(c));
        }
    }
}
