using System.Collections.Generic;
using System.Linq;
using Controllers;
using Systems;
using UnityEditor;
using UnityEngine;

namespace LutEditor
{
    public sealed partial class LutSession
    {
        private const string PrefsAnchors = "LutEditor.Anchors";

        public ColorAnchors Anchors { get; private set; }
        public int AnchorGroup { get; private set; } = -1;
        public int AnchorPoint { get; private set; } = -1;
        public bool AnchorPlacing { get; private set; }
        public bool ShowAnchors { get; private set; } = true;

        public void SetShowAnchors(bool value)
        {
            if (ShowAnchors == value)
                return;
            ShowAnchors = value;
            Raise(LutChange.Anchors);
        }

        public bool AnchorsVisible => ShowAnchors && Anchors != null;

        public ColorAnchorGroup SelectedAnchorGroup =>
            Anchors != null && AnchorGroup >= 0 && AnchorGroup < Anchors.groups.Count ? Anchors.groups[AnchorGroup] : null;

        public static Color AnchorColor(ColorPosNameConst key) => key switch
        {
            ColorPosNameConst.HEAD => new Color(1f, 0.85f, 0.2f),
            ColorPosNameConst.NECK => new Color(1f, 0.55f, 0.1f),
            ColorPosNameConst.BOOBS => new Color(1f, 0.4f, 0.7f),
            ColorPosNameConst.TAZ => new Color(0.7f, 0.4f, 1f),
            ColorPosNameConst.LEFT_SHOULDER => new Color(0.3f, 0.9f, 1f),
            ColorPosNameConst.LEFT_ELBOW => new Color(0.2f, 0.6f, 1f),
            ColorPosNameConst.LEFT_HAND => new Color(0.3f, 0.35f, 1f),
            ColorPosNameConst.RIGHT_SHOULDER => new Color(0.5f, 1f, 0.4f),
            ColorPosNameConst.RIGHT_ELBOW => new Color(0.2f, 0.85f, 0.3f),
            ColorPosNameConst.RIGHT_HAND_POS => new Color(0.1f, 0.6f, 0.2f),
            ColorPosNameConst.LEFT_LEG => new Color(1f, 0.3f, 0.3f),
            ColorPosNameConst.RIGHT_LEG => new Color(0.8f, 0.1f, 0.1f),
            _ => Color.white
        };

        private void RestoreAnchors()
        {
            if (Anchors != null)
                return;
            var guid = EditorPrefs.GetString(PrefsAnchors, "");
            if (!string.IsNullOrEmpty(guid))
                Anchors = AssetDatabase.LoadAssetAtPath<ColorAnchors>(AssetDatabase.GUIDToAssetPath(guid));
        }

        public void SetAnchors(ColorAnchors anchors)
        {
            if (Anchors == anchors)
                return;
            Anchors = anchors;
            AnchorGroup = anchors != null && anchors.groups.Count > 0 ? 0 : -1;
            AnchorPoint = -1;
            EditorPrefs.SetString(PrefsAnchors, anchors != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(anchors)) : "");
            Raise(LutChange.Anchors);
        }

        public static PlayerController FindScenePlayer() =>
            Object.FindObjectsByType<PlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();

        public bool CreateAnchorsFromPlayer(out string message)
        {
            var player = FindScenePlayer();
            if (player == null)
            {
                message = "На открытой сцене нет Элизы (PlayerController)";
                return false;
            }
            var component = player.colorPositioningComponent;
            var folder = !string.IsNullOrEmpty(MapPath) ? System.IO.Path.GetDirectoryName(MapPath)?.Replace('\\', '/') : "Assets";
            var path = EditorUtility.SaveFilePanelInProject("Набор якорей", "clone.anchors", "asset", "Куда сохранить якоря", folder);
            if (string.IsNullOrEmpty(path))
            {
                message = "";
                return false;
            }

            var asset = ScriptableObject.CreateInstance<ColorAnchors>();
            if (component.pointsGroup != null)
                foreach (var kv in component.pointsGroup)
                {
                    var group = new ColorAnchorGroup { key = kv.Key };
                    if (kv.Value.points != null)
                        foreach (var p in kv.Value.points)
                            group.points.Add(ColorAnchors.ToTexel(p.color));
                    asset.groups.Add(group);
                }
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();

            UnityEditor.Undo.RecordObject(player, "Подключить якоря");
            component.anchors = asset;
            EditorUtility.SetDirty(player);
            if (!Application.isPlaying)
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(player.gameObject.scene);

            SetAnchors(asset);
            message = $"Якоря: {asset.groups.Count} ключей → {path}, подключены к Элизе (сохрани сцену)";
            return true;
        }

        public void SetAnchorPlacing(bool value)
        {
            if (AnchorPlacing == value)
                return;
            AnchorPlacing = value;
            Raise(LutChange.Anchors | LutChange.Tool);
        }

        public void SelectAnchorGroup(int index)
        {
            AnchorGroup = Anchors != null && index >= 0 && index < Anchors.groups.Count ? index : -1;
            AnchorPoint = -1;
            Raise(LutChange.Anchors);
        }

        public void SelectAnchorPoint(int index)
        {
            var g = SelectedAnchorGroup;
            AnchorPoint = g != null && index >= 0 && index < g.points.Count ? index : -1;
            Raise(LutChange.Anchors);
        }

        private void PushAnchorsUndo()
        {
            if (Anchors == null)
                return;
            var e = NewEntry();
            e.Items.Add(new HistoryItem { Anchors = JsonUtility.ToJson(Anchors) });
            PushEntry(e);
        }

        private void AnchorsChanged()
        {
            EditorUtility.SetDirty(Anchors);
            AnchorsDirty = true;
            Raise(LutChange.Anchors);
        }

        public bool AnchorsDirty { get; private set; }

        public void AddAnchorGroup(ColorPosNameConst key)
        {
            if (Anchors == null || Anchors.Find(key) != null)
                return;
            PushAnchorsUndo();
            Anchors.groups.Add(new ColorAnchorGroup { key = key });
            AnchorGroup = Anchors.groups.Count - 1;
            AnchorPoint = -1;
            AnchorsChanged();
        }

        public void RemoveAnchorGroup(int index)
        {
            if (Anchors == null || index < 0 || index >= Anchors.groups.Count)
                return;
            PushAnchorsUndo();
            Anchors.groups.RemoveAt(index);
            AnchorGroup = Mathf.Min(AnchorGroup, Anchors.groups.Count - 1);
            AnchorPoint = -1;
            AnchorsChanged();
        }

        public void AddAnchorTexel(Vector2Int texel)
        {
            var g = SelectedAnchorGroup;
            if (g == null)
                return;
            int existing = g.points.IndexOf(texel);
            if (existing >= 0)
            {
                SelectAnchorPoint(existing);
                return;
            }
            PushAnchorsUndo();
            int at = AnchorPoint >= 0 ? AnchorPoint + 1 : g.points.Count;
            g.points.Insert(at, texel);
            AnchorPoint = at;
            AnchorsChanged();
        }

        public void RemoveAnchorTexel(Vector2Int texel)
        {
            var g = SelectedAnchorGroup;
            int index = g?.points.IndexOf(texel) ?? -1;
            if (index >= 0)
                RemoveAnchorPoint(index);
        }

        public void RemoveAnchorPoint(int index)
        {
            var g = SelectedAnchorGroup;
            if (g == null || index < 0 || index >= g.points.Count)
                return;
            PushAnchorsUndo();
            g.points.RemoveAt(index);
            AnchorPoint = g.points.Count == 0 ? -1 : Mathf.Min(index, g.points.Count - 1);
            AnchorsChanged();
        }

        public void MoveAnchorPoint(int index, int delta)
        {
            var g = SelectedAnchorGroup;
            int to = index + delta;
            if (g == null || index < 0 || index >= g.points.Count || to < 0 || to >= g.points.Count)
                return;
            PushAnchorsUndo();
            (g.points[index], g.points[to]) = (g.points[to], g.points[index]);
            AnchorPoint = to;
            AnchorsChanged();
        }

        public void ReverseAnchorPoints()
        {
            var g = SelectedAnchorGroup;
            if (g == null || g.points.Count < 2)
                return;
            PushAnchorsUndo();
            g.points.Reverse();
            AnchorPoint = -1;
            AnchorsChanged();
        }

        public void SaveAnchors()
        {
            if (Anchors == null || !AnchorsDirty)
                return;
            AssetDatabase.SaveAssetIfDirty(Anchors);
            AnchorsDirty = false;
            Raise(LutChange.Anchors);
        }

        private bool RestoreAnchorsSnapshot(string json, HistoryEntry reverse)
        {
            if (Anchors == null)
                return false;
            reverse?.Items.Add(new HistoryItem { Anchors = JsonUtility.ToJson(Anchors) });
            JsonUtility.FromJsonOverwrite(json, Anchors);
            AnchorGroup = Mathf.Min(AnchorGroup, Anchors.groups.Count - 1);
            AnchorPoint = -1;
            EditorUtility.SetDirty(Anchors);
            AnchorsDirty = true;
            return true;
        }

        public List<(ColorPosNameConst key, List<Vector2Int> pixels, int found)> FrameAnchors(LutFrame f)
        {
            var result = new List<(ColorPosNameConst, List<Vector2Int>, int)>();
            if (Anchors == null || f == null)
                return result;
            var where = new Dictionary<Vector2Int, Vector2Int>();
            for (int y = 0; y < f.Live.Height; y++)
            for (int x = 0; x < f.Live.Width; x++)
            {
                var c = f.Live.Get(x, y);
                if (LutFrame.IsUv(c))
                    where.TryAdd(LutFrame.Texel(c), new Vector2Int(x, y));
            }
            foreach (var g in Anchors.groups)
            {
                var pixels = new List<Vector2Int>();
                int found = 0;
                foreach (var t in g.points)
                {
                    if (where.TryGetValue(t, out var px))
                    {
                        pixels.Add(px);
                        found++;
                    }
                    else
                        pixels.Add(new Vector2Int(-1, -1));
                }
                result.Add((g.key, pixels, found));
            }
            return result;
        }

        public (int covered, int total) BaseCoverage()
        {
            if (Composite == null || Frames.Count == 0)
                return (0, 0);
            var used = UsedTexels();
            int covered = used.Count(t => Composite.Contains(t.x, t.y) && Composite.Get(t.x, t.y).a > 0);
            return (covered, used.Count);
        }

        private HashSet<Vector2Int> UsedTexels()
        {
            var used = new HashSet<Vector2Int>();
            foreach (var f in Frames)
                foreach (var c in f.Live.Pixels)
                    if (LutFrame.IsUv(c))
                        used.Add(LutFrame.Texel(c));
            return used;
        }

        public Texture2D SuggestBase(out int covered, out int total)
        {
            covered = 0;
            var used = UsedTexels();
            total = used.Count;
            if (total == 0)
                return null;
            var folders = new List<string>();
            if (Layers.Count > 0 && Layers[0].Texture != null)
                folders.Add(System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(Layers[0].Texture))?.Replace('\\', '/'));
            if (!string.IsNullOrEmpty(MapPath))
                folders.Add(System.IO.Path.GetDirectoryName(MapPath)?.Replace('\\', '/'));
            folders = folders.Where(AssetDatabase.IsValidFolder).Distinct().ToList();
            if (folders.Count == 0)
                return null;

            Texture2D best = null;
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", folders.ToArray()))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var file = System.IO.Path.GetFileName(path);
                if (file.StartsWith("weights.") || file.EndsWith(".map.png") || file.EndsWith(".ref.png") || file.Contains("NormalMap"))
                    continue;
                var img = LutImage.Load(path);
                if (img == null || (Map != null && (img.Width != Map.Width || img.Height != Map.Height)))
                    continue;
                int c = used.Count(t => img.Contains(t.x, t.y) && img.Get(t.x, t.y).a > 0);
                if (c <= covered)
                    continue;
                covered = c;
                best = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            return best;
        }
    }
}
