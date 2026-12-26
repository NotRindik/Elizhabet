using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.Tilemaps;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

public class RoomLayers : VisualElement
{
    private class Plane
    {
        public string name;
        public string kind;
        public int order;
        public GameObject target;
        public Action open;
        public Action tiles;
    }

    private const int PlayerOrder = 0;
    private const int ShadeOrder = 7;
    private const string ShadeMaterial = "Assets/_Main/Shaders/Material/DepthShade.mat";

    public RoomLayers()
    {
        Add(PixelUI.Label("Сверху — ближе к камере. Глазок и замок действуют только в редакторе, в игру не попадают. Клик по стене — класть на неё рисунки. Кнопка «Тайлы» — достраивать саму стену", "pd-hint"));
        Add(PixelUI.Row(PixelUI.TextButton("Показать и открыть всё", "Вернуть все глазки и замки", () =>
        {
            SceneVisibilityManager.instance.ShowAll();
            SceneVisibilityManager.instance.EnableAllPicking();
            Refresh();
        })));
        bool split = false;
        foreach (var plane in Collect().OrderByDescending(p => p.order))
        {
            if (!split && plane.order < PlayerOrder)
            {
                split = true;
                var line = new Label("Элиза стоит примерно здесь");
                line.AddToClassList("rp-layer__split");
                Add(line);
            }
            Add(Row(plane));
        }
        Refresh();
    }

    private static IEnumerable<Plane> Collect()
    {
        foreach (var map in RoomScene.Maps())
            yield return new Plane { name = map.name, kind = "тайлы", order = map.GetComponent<TilemapRenderer>().sortingOrder, target = map.gameObject, open = () => OpenWall(map), tiles = () => OpenTiles(map) };
        foreach (var layer in RoomScene.DecalLayers)
            if (layer.surface)
                yield return new Plane { name = layer.Title, kind = "рисунки", order = layer.surface.GetComponent<TilemapRenderer>().sortingOrder, target = layer.gameObject, open = () => OpenDecals(layer) };
        foreach (var layer in RoomScene.Find<PropLayer>())
            yield return new Plane { name = layer.name, kind = "предметы", order = Order(layer.gameObject), target = layer.gameObject, open = () => OpenTab((RoomTab)(int)layer.tab) };
        foreach (var layer in RoomScene.Find<CableLayer>())
            yield return new Plane { name = layer.name, kind = "провода", order = layer.sortingOrder, target = layer.gameObject, open = () => OpenTab(RoomTab.Cables) };
        foreach (var walls in RoomScene.Find<LightWalls>())
            yield return new Plane { name = walls.name, kind = "лучи", order = Order(walls.gameObject), target = walls.gameObject, open = () => OpenTab(RoomTab.Lights) };
        foreach (var layer in RoomScene.Find<PixelLayer>())
        {
            var group = layer.GetComponentInParent<SortingGroup>();
            yield return new Plane { name = (layer.Root ? layer.Root.name + " / " : "") + layer.name, kind = "пиксели", order = group ? group.sortingOrder : 0, target = layer.gameObject, open = () => OpenPixels(layer) };
        }
    }

    private static int Order(GameObject root)
    {
        var orders = root.GetComponentsInChildren<Renderer>()
            .Where(r => (r.gameObject.hideFlags & HideFlags.DontSave) == 0)
            .Select(r => r.sortingOrder)
            .OrderBy(o => o)
            .ToList();
        return orders.Count > 0 ? orders[orders.Count / 2] : 0;
    }

    private VisualElement Row(Plane plane)
    {
        var row = new VisualElement { userData = plane.target };
        row.AddToClassList("rp-layer");
        row.Add(PixelUI.IconButton("eye", "Показать или скрыть в редакторе", () =>
        {
            Toggle(plane.target);
            Refresh();
        }));
        row.Add(PixelUI.IconButton("unlock", "Замок: предметы этого слоя не выбрать и не стереть", () =>
        {
            SceneVisibilityManager.instance.TogglePicking(plane.target, true);
            Refresh();
        }));
        var name = PixelUI.Label(plane.name, "rp-layer__name");
        name.tooltip = plane.name + ", порядок " + plane.order;
        row.Add(name);
        if (plane.tiles == null) row.Add(PixelUI.Label(plane.kind, "rp-layer__kind"));
        else
        {
            var tiles = PixelUI.TextButton("Тайлы", "Открыть палитру тайлов и достраивать саму стену", plane.tiles);
            tiles.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            if (plane.target.TryGetComponent<Tilemap>(out var map) && RoomScene.IsWall(map)) row.Add(ShadeButton(map));
            row.Add(tiles);
        }
        row.RegisterCallback<PointerDownEvent>(e =>
        {
            if (e.button != 0 || !plane.target) return;
            plane.open();
        });
        return row;
    }

    private static Button ShadeButton(Tilemap map)
    {
        Button button = null;
        button = PixelUI.TextButton("Тень", "Толща стены темнеет вглубь от края. Включил один раз — дальше тень сама обновляется, когда рисуешь тайлы", () =>
        {
            ToggleShade(map);
            PixelUI.SetOn(button, Shade(map) is { enabled: true });
        });
        button.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
        PixelUI.SetOn(button, Shade(map) is { enabled: true });
        return button;
    }

    private static DepthShade Shade(Tilemap map)
    {
        return map.GetComponents<DepthShade>().FirstOrDefault(shade => new SerializedObject(shade).FindProperty("mode").enumValueIndex == (int)ShadeMode.Depth);
    }

    private static void ToggleShade(Tilemap map)
    {
        var shade = Shade(map);
        if (shade)
        {
            Undo.RecordObject(shade, "Toggle Shade");
            shade.enabled = !shade.enabled;
            RoomEdit.Keep(shade);
            return;
        }
        shade = Undo.AddComponent<DepthShade>(map.gameObject);
        var fields = new SerializedObject(shade);
        fields.FindProperty("material").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(ShadeMaterial);
        fields.FindProperty("orderOffset").intValue = ShadeOrder;
        fields.ApplyModifiedPropertiesWithoutUndo();
        shade.Rebuild();
    }

    private static void Toggle(GameObject target)
    {
        var visibility = SceneVisibilityManager.instance;
        bool hide = !visibility.IsHidden(target);
        foreach (var child in target.GetComponentsInChildren<Transform>(true))
        {
            if (hide) visibility.Hide(child.gameObject, false);
            else visibility.Show(child.gameObject, false);
        }
    }

    private void Refresh()
    {
        var visibility = SceneVisibilityManager.instance;
        foreach (var row in Children())
        {
            if (row.userData is not GameObject target || !target) continue;
            bool hidden = visibility.IsHidden(target);
            row.EnableInClassList("rp-layer--hidden", hidden);
            PixelUI.SetButtonIcon((Button)row[0], hidden ? "eye_off" : "eye");
            PixelUI.SetButtonIcon((Button)row[1], visibility.IsPickingDisabled(target) ? "lock" : "unlock");
        }
    }

    private static void OpenTab(RoomTab tab)
    {
        RoomPaint.Tab = tab;
        RoomPaint.Activate(RoomMode.Hand);
    }

    private static void OpenDecals(DecalLayer layer)
    {
        RoomPaint.Target(layer.surface);
        OpenTab(RoomTab.Walls);
    }

    private static void OpenWall(Tilemap map)
    {
        if (!RoomScene.IsWall(map))
        {
            Selection.activeGameObject = map.gameObject;
            return;
        }
        RoomPaint.Target(map);
        RoomPaint.Tab = RoomTab.Walls;
        if (RoomPaint.HasBrush) RoomPaint.Activate(RoomMode.Brush);
    }

    private static void OpenTiles(Tilemap map)
    {
        ToolManager.RestorePreviousPersistentTool();
        Selection.activeGameObject = map.gameObject;
        EditorApplication.ExecuteMenuItem("Window/2D/Tile Palette");
        EditorApplication.delayCall += () =>
        {
            if (map) GridPaintingState.scenePaintTarget = map.gameObject;
        };
    }

    private static void OpenPixels(PixelLayer layer)
    {
        Selection.activeGameObject = layer.gameObject;
        PixelCanvasWindow.Open();
        PixelLayersWindow.Open();
        EditorApplication.delayCall += () =>
        {
            if (layer && Selection.activeGameObject == layer.gameObject) ToolManager.SetActiveTool<PixelPaintTool>();
        };
    }
}
