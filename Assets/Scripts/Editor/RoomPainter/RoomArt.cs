using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

public static class RoomArt
{
    private const string PropsFolder = "Assets/_Main/SO/Props";
    private const string CablesFolder = "Assets/_Main/Prefabs/Envoirment/Cables";
    private const string EffectsFolder = "Assets/_Main/Prefabs/Particles";
    private const string DecalsFolder = "Assets/_Main/SO/Decals";
    private const string MaterialPath = "Assets/_Main/Shaders/Material/Environment.mat";

    private static readonly Dictionary<GameObject, Sprite> _faces = new();

    public static Sprite Face(PropEntry entry) => !string.IsNullOrEmpty(entry.label) ? null : entry.prefab ? Face(entry.prefab) : entry.sprite;

    public static bool HasSize(PropEntry entry) => entry.prefab ? PropScatter.TryBounds(entry.prefab, out _) : entry.sprite;

    public static Sprite Face(GameObject prefab)
    {
        if (_faces.TryGetValue(prefab, out var known)) return known;
        var sprite = prefab.GetComponentsInChildren<SpriteRenderer>(true)
            .Where(r => r.sprite)
            .OrderByDescending(r => r.bounds.size.x * r.bounds.size.y)
            .Select(r => r.sprite)
            .FirstOrDefault();
        if (!sprite && prefab.TryGetComponent<CritterNest>(out var nest))
        {
            var frames = new SerializedObject(nest).FindProperty("walkFrames");
            if (frames.arraySize > 0) sprite = frames.GetArrayElementAtIndex(0).objectReferenceValue as Sprite;
        }
        if (!sprite && prefab.TryGetComponent<WireRope>(out var rope)) sprite = rope.body;
        _faces[prefab] = sprite;
        return sprite;
    }

    public static VisualElement Thumb(PropEntry entry, string tooltip, float size = 52f)
    {
        var portrait = entry.prefab && string.IsNullOrEmpty(entry.label) ? RoomStamp.Portrait(entry, size) : null;
        if (portrait == null) return Thumb(Face(entry), Name(entry), tooltip);
        var thumb = new VisualElement { tooltip = tooltip };
        thumb.AddToClassList("rp-thumb");
        thumb.Add(portrait);
        return thumb;
    }

    public static VisualElement Thumb(Sprite sprite, string name, string tooltip)
    {
        var thumb = new VisualElement { tooltip = tooltip };
        thumb.AddToClassList("rp-thumb");
        if (!sprite)
        {
            var label = new Label(name) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("rp-thumb__text");
            thumb.Add(label);
            return thumb;
        }
        var image = new Image { sprite = sprite, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
        image.AddToClassList("rp-thumb__image");
        thumb.Add(image);
        return thumb;
    }

    public static string Name(PropEntry entry) => !string.IsNullOrEmpty(entry.label) ? entry.label : entry.prefab ? entry.prefab.name : entry.sprite ? entry.sprite.name : "пусто";

    public static bool CanDrop(bool prefabs)
    {
        return DragAndDrop.objectReferences.Any(o => o is Sprite or Texture2D || prefabs && o is GameObject && PrefabUtility.IsPartOfPrefabAsset(o));
    }

    public static void Drop(PropSet set)
    {
        Undo.RecordObject(set, "Add Art");
        foreach (var prefab in DragAndDrop.objectReferences.OfType<GameObject>().Where(PrefabUtility.IsPartOfPrefabAsset))
            if (set.entries.All(entry => entry.prefab != prefab))
                set.entries.Add(new PropEntry { prefab = prefab });
        foreach (var sprite in DroppedSprites())
            if (set.entries.All(entry => entry.prefab || entry.sprite != sprite))
                set.entries.Add(new PropEntry { sprite = sprite });
        Save(set);
    }

    public static void Drop(DecalSet set)
    {
        var sprites = DroppedSprites();
        Undo.RecordObject(set, "Add Art");
        set.sprites = set.sprites.Union(sprites).ToArray();
        Save(set);
    }

    public static void Drop(CableSet set)
    {
        if (set.kinds.Count == 0) return;
        string source = AssetDatabase.GetAssetPath(set.kinds[0].prefab);
        foreach (var sprite in DroppedSprites())
        {
            var root = PrefabUtility.LoadPrefabContents(source);
            var cable = root.GetComponent<WireRope>();
            cable.body = sprite;
            cable.mount = cable.bareWires = cable.sleeve = cable.endMount = cable.tornWires = null;
            cable.mountVariants = cable.bodyVariants = cable.endMountVariants = new Sprite[] { };
            var saved = PrefabUtility.SaveAsPrefabAsset(root, FreePath(CablesFolder, "Cable_" + sprite.name, ".prefab"));
            PrefabUtility.UnloadPrefabContents(root);
            Undo.RecordObject(set, "Add Cable");
            set.kinds.Add(new CableKind { label = sprite.name, prefab = saved.GetComponent<WireRope>() });
        }
        Save(set);
    }

    public static bool SaveEffect(GameObject unit, string label)
    {
        if (string.IsNullOrWhiteSpace(label)) return false;
        var set = RoomPaint.PropSets.FirstOrDefault(s => s.tab == PropTab.Effects);
        if (!set) return false;
        var saved = PrefabUtility.SaveAsPrefabAsset(unit, FreePath(EffectsFolder, "FX_" + label, ".prefab"));
        Undo.RecordObject(set, "Add Effect");
        set.entries.Add(new PropEntry { prefab = saved, label = label });
        Save(set);
        return true;
    }

    private static string FreePath(string folder, string name, string extension)
    {
        return AssetDatabase.GenerateUniqueAssetPath(folder + "/" + string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim() + extension);
    }

    private static List<Sprite> DroppedSprites()
    {
        var paths = DragAndDrop.objectReferences.Where(o => o is Sprite or Texture2D).Select(AssetDatabase.GetAssetPath).Distinct().ToList();
        var picked = DragAndDrop.objectReferences.OfType<Sprite>().Select(s => (AssetDatabase.GetAssetPath(s), s.name)).ToHashSet();
        FixImport(paths);
        var result = new List<Sprite>();
        foreach (string path in paths)
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToList();
            var chosen = all.Where(s => picked.Contains((path, s.name))).ToList();
            result.AddRange(chosen.Count > 0 ? chosen : all);
        }
        return result;
    }

    private static void FixImport(List<string> paths)
    {
        var wrong = paths.Select(AssetImporter.GetAtPath).OfType<TextureImporter>()
            .Where(i => i.textureType != TextureImporterType.Sprite || i.filterMode != FilterMode.Point || !Mathf.Approximately(i.spritePixelsPerUnit, PropScatter.PixelsPerUnit))
            .ToList();
        if (wrong.Count == 0) return;
        string names = string.Join("\n", wrong.Take(8).Select(i => Path.GetFileName(i.assetPath)));
        if (!EditorUtility.DisplayDialog("Картинки не настроены под пиксель-арт", names + "\n\nПоставить 32 пикселя на юнит, без размытия и сжатия? Если картинка уже где-то стоит, её размер там изменится.", "Настроить", "Оставить как есть")) return;
        foreach (var importer in wrong)
        {
            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
            }
            importer.filterMode = FilterMode.Point;
            importer.spritePixelsPerUnit = PropScatter.PixelsPerUnit;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = Mathf.Max(importer.maxTextureSize, 2048);
            importer.SaveAndReimport();
        }
    }

    public static ScriptableObject Create(string label)
    {
        bool decals = RoomPaint.Tab == RoomTab.Walls;
        string file = string.Concat(label.Split(Path.GetInvalidFileNameChars())).Trim();
        if (file.Length == 0) return null;
        ScriptableObject asset;
        if (decals)
        {
            var set = ScriptableObject.CreateInstance<DecalSet>();
            set.label = label;
            asset = set;
        }
        else
        {
            var set = ScriptableObject.CreateInstance<PropSet>();
            set.label = label;
            set.tab = RoomPaint.PropTab;
            set.material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            asset = set;
        }
        AssetDatabase.CreateAsset(asset, AssetDatabase.GenerateUniqueAssetPath((decals ? DecalsFolder : PropsFolder) + "/" + file + ".asset"));
        RoomPaint.Forget();
        return asset;
    }

    public static bool Remove(Object set)
    {
        bool used = RoomPaint.Set == set || RoomPaint.Decals == set;
        if (!AssetDatabase.MoveAssetToTrash(AssetDatabase.GetAssetPath(set))) return false;
        if (used && RoomPaint.Active && RoomPaint.Mode == RoomMode.Brush) RoomPaint.Mode = RoomMode.Hand;
        RoomPaint.ReloadSets();
        return true;
    }

    public static void Save(Object asset)
    {
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssetIfDirty(asset);
        RoomStamp.Forget();
        Forget();
    }

    public static void Forget() => _faces.Clear();
}
