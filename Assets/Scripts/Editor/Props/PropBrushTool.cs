using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

[EditorTool("Prop Brush", typeof(PropLayer))]
public class PropBrushTool : EditorTool
{
    private const string RadiusKey = "PropBrush.Radius";
    private const string DensityKey = "PropBrush.Density";
    private const float MaxRadius = 6f;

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

    private bool _painting;
    private PropSet[] _sets = { };
    private string[] _labels = { };
    private Vector2 _last;
    private int _undoGroup;

    private const int Columns = 3;
    private int Rows => Mathf.CeilToInt(_sets.Length / (float)Columns);

    public override GUIContent toolbarIcon => EditorGUIUtility.IconContent("Grid.FillTool", "|Prop Brush");

    public override void OnActivated()
    {
        FindSets();
        EditorApplication.projectChanged += FindSets;
    }

    public override void OnWillBeDeactivated()
    {
        EditorApplication.projectChanged -= FindSets;
    }

    private void FindSets()
    {
        _sets = AssetDatabase.FindAssets("t:PropSet")
            .Select(guid => AssetDatabase.LoadAssetAtPath<PropSet>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(set => set)
            .OrderBy(set => set.Label)
            .ToArray();
        _labels = _sets.Select(set => set.Label).ToArray();
    }

    public override void OnToolGUI(EditorWindow window)
    {
        if (target is not PropLayer layer) return;
        var e = Event.current;
        DrawPanel(layer);

        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
        Vector2 world = HandleUtility.GUIPointToWorldRay(e.mousePosition).origin;
        bool erase = e.control || e.command;

        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown when e.button == 0 && !e.alt:
                GUIUtility.hotControl = id;
                _painting = true;
                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName(erase ? "Erase Props" : "Paint Props");
                _undoGroup = Undo.GetCurrentGroup();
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
                PropScatter.SeparateDepths(layer);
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
        Handles.color = erase ? Color.red : PropScatter.Ready(layer) ? Color.white : Color.gray;
        Handles.DrawWireDisc(new Vector3(world.x, world.y, layer.transform.position.z), Vector3.forward, Radius);
    }

    private void Stamp(PropLayer layer, Vector2 world, bool erase)
    {
        _last = world;
        if (erase)
        {
            PropScatter.Erase(layer, world, Radius);
            return;
        }
        int placed = 0;
        for (int i = 0; i < Density * 8 && placed < Density; i++)
            if (PropScatter.TryPlace(layer, world, Radius))
                placed++;
    }

    private void DrawPanel(PropLayer layer)
    {
        Handles.BeginGUI();
        GUILayout.BeginArea(new Rect(60, 10, 270, (PropScatter.Ready(layer) ? 106 : 146) + Rows * 22), EditorStyles.helpBox);
        EditorGUIUtility.labelWidth = 70;
        EditorGUI.BeginChangeCheck();
        var set = layer.set;
        int current = System.Array.IndexOf(_sets, set);
        int picked = _sets.Length > 0 ? GUILayout.SelectionGrid(current, _labels, Columns) : -1;
        if (picked >= 0 && picked != current) set = _sets[picked];
        set = (PropSet)EditorGUILayout.ObjectField("Набор", set, typeof(PropSet), false);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(layer, "Change Prop Set");
            layer.set = set;
            EditorUtility.SetDirty(layer);
        }
        Radius = EditorGUILayout.Slider("Размер", Radius, 0.25f, MaxRadius);
        Density = EditorGUILayout.IntSlider("Густота", Density, 1, 10);
        GUILayout.Label("ЛКМ — ставить, Ctrl — стереть, [ ] — размер", EditorStyles.miniLabel);
        if (!PropScatter.Ready(layer)) EditorGUILayout.HelpBox("Нужны набор с предметами и тайлмап surface", MessageType.Warning);
        EditorGUIUtility.labelWidth = 0;
        GUILayout.EndArea();
        Handles.EndGUI();
    }
}
