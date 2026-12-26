using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

[EditorTool("Decal Brush", typeof(DecalLayer))]
public class DecalBrushTool : EditorTool
{
    private const string RadiusKey = "DecalBrush.Radius";
    private const string DensityKey = "DecalBrush.Density";
    private const float MaxRadius = 6f;
    private const int Columns = 4;

    private static float Radius
    {
        get => EditorPrefs.GetFloat(RadiusKey, 1f);
        set => EditorPrefs.SetFloat(RadiusKey, Mathf.Clamp(value, 0.25f, MaxRadius));
    }

    private static int Density
    {
        get => EditorPrefs.GetInt(DensityKey, 2);
        set => EditorPrefs.SetInt(DensityKey, Mathf.Clamp(value, 1, 10));
    }

    private DecalSet[] _sets = { };
    private DecalLayer[] _layers = { };
    private string[] _labels = { };
    private string[] _layerLabels = { };
    private bool _painting;
    private Vector2 _last;
    private int _undoGroup;

    public override GUIContent toolbarIcon => EditorGUIUtility.IconContent("Grid.PaintTool", "|Decal Brush");

    public override void OnActivated()
    {
        FindSets();
        FindLayers();
        EditorApplication.projectChanged += FindSets;
        EditorApplication.hierarchyChanged += FindLayers;
    }

    public override void OnWillBeDeactivated()
    {
        EditorApplication.projectChanged -= FindSets;
        EditorApplication.hierarchyChanged -= FindLayers;
    }

    private void FindSets()
    {
        _sets = AssetDatabase.FindAssets("t:DecalSet")
            .Select(guid => AssetDatabase.LoadAssetAtPath<DecalSet>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(set => set)
            .OrderBy(set => set.Label)
            .ToArray();
        _labels = _sets.Select(set => set.Label).ToArray();
    }

    private void FindLayers()
    {
        _layers = FindObjectsByType<DecalLayer>(FindObjectsSortMode.None).OrderBy(layer => layer.name).ToArray();
        _layerLabels = _layers.Select(layer => layer.name).ToArray();
    }

    public override void OnToolGUI(EditorWindow window)
    {
        if (target is not DecalLayer layer) return;
        var e = Event.current;
        DrawPanel(layer);

        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
        Vector2 world = HandleUtility.GUIPointToWorldRay(e.mousePosition).origin;
        bool erase = e.control || e.command;

        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown when e.button == 0 && !e.alt && layer.surface:
                GUIUtility.hotControl = id;
                _painting = true;
                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName(erase ? "Erase Decals" : "Paint Decals");
                _undoGroup = Undo.GetCurrentGroup();
                Undo.RegisterCompleteObjectUndo(layer, "Paint Decals");
                Stamp(layer, world, erase);
                e.Use();
                break;
            case EventType.MouseDrag when _painting:
                if (Vector2.Distance(world, _last) >= (erase ? Radius * 0.25f : Radius * 0.75f)) Stamp(layer, world, erase);
                e.Use();
                break;
            case EventType.MouseUp when _painting:
                _painting = false;
                GUIUtility.hotControl = 0;
                Undo.CollapseUndoOperations(_undoGroup);
                e.Use();
                break;
            case EventType.MouseMove:
                window.Repaint();
                break;
            case EventType.KeyDown when e.keyCode is KeyCode.LeftBracket or KeyCode.RightBracket:
                Radius += e.keyCode == KeyCode.RightBracket ? 0.25f : -0.25f;
                e.Use();
                break;
        }

        if (e.type != EventType.Repaint) return;
        Handles.color = erase ? Color.red : DecalScatter.Ready(layer) ? Color.white : Color.gray;
        Handles.DrawWireDisc(new Vector3(world.x, world.y, layer.transform.position.z), Vector3.forward, Radius);
    }

    private void Stamp(DecalLayer layer, Vector2 world, bool erase)
    {
        _last = world;
        int changed = 0;
        if (erase)
            changed = DecalScatter.Erase(layer, world, Radius);
        else
            for (int i = 0; i < Density * 8 && changed < Density; i++)
                if (DecalScatter.TryPlace(layer, world, Radius))
                    changed++;
        if (changed == 0) return;
        EditorUtility.SetDirty(layer);
        layer.Rebuild();
    }

    private void DrawPanel(DecalLayer layer)
    {
        Handles.BeginGUI();
        int rows = Mathf.CeilToInt(_sets.Length / (float)Columns) + 1;
        GUILayout.BeginArea(new Rect(60, 10, 320, (DecalScatter.Ready(layer) ? 90 : 130) + rows * 22), EditorStyles.helpBox);
        EditorGUIUtility.labelWidth = 70;

        int currentLayer = System.Array.IndexOf(_layers, layer);
        int pickedLayer = _layers.Length > 1 ? GUILayout.Toolbar(currentLayer, _layerLabels) : currentLayer;
        if (pickedLayer >= 0 && pickedLayer != currentLayer && _layers[pickedLayer]) SwitchTo(_layers[pickedLayer]);

        int current = System.Array.IndexOf(_sets, layer.set);
        int picked = _sets.Length > 0 ? GUILayout.SelectionGrid(current, _labels, Columns) : -1;
        if (picked >= 0 && picked != current)
        {
            Undo.RecordObject(layer, "Change Decal Set");
            layer.set = _sets[picked];
            EditorUtility.SetDirty(layer);
        }
        Radius = EditorGUILayout.Slider("Размер", Radius, 0.25f, MaxRadius);
        Density = EditorGUILayout.IntSlider("Густота", Density, 1, 10);
        GUILayout.Label("ЛКМ — рисовать, Ctrl — стереть, [ ] — размер", EditorStyles.miniLabel);
        if (!DecalScatter.Ready(layer)) EditorGUILayout.HelpBox("Нужны набор, тайлмап surface и родитель Grid", MessageType.Warning);
        EditorGUIUtility.labelWidth = 0;
        GUILayout.EndArea();
        Handles.EndGUI();
    }

    private static void SwitchTo(DecalLayer layer)
    {
        Selection.activeGameObject = layer.gameObject;
        EditorApplication.delayCall += () =>
        {
            if (Selection.activeGameObject && Selection.activeGameObject.GetComponent<DecalLayer>()) ToolManager.SetActiveTool<DecalBrushTool>();
        };
    }
}
