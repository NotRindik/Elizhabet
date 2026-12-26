using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

[EditorTool("Edge Dresser", typeof(EdgeDresser))]
public class EdgeDresserTool : EditorTool
{
    private const string RadiusKey = "EdgeDresser.Radius";
    private const string PowerKey = "EdgeDresser.Power";
    private const int MaxRadius = 24;

    private static int Radius
    {
        get => EditorPrefs.GetInt(RadiusKey, 4);
        set => EditorPrefs.SetInt(RadiusKey, Mathf.Clamp(value, 1, MaxRadius));
    }

    private static float Power
    {
        get => EditorPrefs.GetFloat(PowerKey, 1f);
        set => EditorPrefs.SetFloat(PowerKey, value);
    }

    private Vector2Int _last;
    private bool _painting;

    public override GUIContent toolbarIcon => EditorGUIUtility.IconContent("Grid.PaintTool", "|Edge Dresser");

    public override void OnToolGUI(EditorWindow window)
    {
        if (target is not EdgeDresser dresser || !dresser.isActiveAndEnabled) return;
        var e = Event.current;

        if (e.type == EventType.Repaint) DrawEdges(dresser);
        DrawPanel();

        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

        var world = HandleUtility.GUIPointToWorldRay(e.mousePosition).origin;
        var cell = (Vector2Int)dresser.Source.WorldToCell(new Vector3(world.x, world.y, dresser.transform.position.z));

        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown when e.button == 0 && !e.alt:
                GUIUtility.hotControl = id;
                _painting = true;
                _last = cell;
                Undo.RegisterCompleteObjectUndo(dresser, "Paint Edge Strength");
                Paint(dresser, cell, e.control || e.command);
                e.Use();
                break;
            case EventType.MouseDrag when _painting:
                if (cell != _last) Stroke(dresser, cell, e.control || e.command);
                e.Use();
                break;
            case EventType.MouseUp when _painting:
                _painting = false;
                GUIUtility.hotControl = 0;
                e.Use();
                break;
            case EventType.MouseMove:
                window.Repaint();
                break;
            case EventType.KeyDown when e.keyCode is KeyCode.LeftBracket or KeyCode.RightBracket:
                Radius += e.keyCode == KeyCode.RightBracket ? 1 : -1;
                e.Use();
                break;
        }

        if (e.type == EventType.Repaint)
        {
            Handles.color = e.control || e.command ? Color.red : Color.white;
            float size = dresser.Source.layoutGrid.cellSize.x * dresser.transform.lossyScale.x;
            Handles.DrawWireDisc(new Vector3(world.x, world.y, dresser.transform.position.z), Vector3.forward, Radius * size);
        }
    }

    private void Stroke(EdgeDresser dresser, Vector2Int cell, bool erase)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2Int.Distance(_last, cell) / Mathf.Max(1f, Radius * 0.5f)));
        for (int i = 1; i <= steps; i++)
            Fill(dresser, Vector2Int.RoundToInt(Vector2.Lerp(_last, cell, i / (float)steps)), Radius, erase ? 0f : Power);
        _last = cell;
        Apply(dresser);
    }

    private static void Paint(EdgeDresser dresser, Vector2Int cell, bool erase)
    {
        Fill(dresser, cell, Radius, erase ? 0f : Power);
        Apply(dresser);
    }

    public static void Fill(EdgeDresser dresser, Vector2Int center, int radius, float value)
    {
        for (int y = -radius; y <= radius; y++)
        for (int x = -radius; x <= radius; x++)
            if (x * x + y * y <= radius * radius)
                dresser.Strength.Set(center.x + x, center.y + y, value, dresser.BaseStrength);
    }

    public static void Apply(EdgeDresser dresser)
    {
        EditorUtility.SetDirty(dresser);
        dresser.Rebuild();
    }

    private static void DrawPanel()
    {
        Handles.BeginGUI();
        GUILayout.BeginArea(new Rect(60, 10, 250, 84), EditorStyles.helpBox);
        EditorGUIUtility.labelWidth = 70;
        Radius = EditorGUILayout.IntSlider("Размер", Radius, 1, MaxRadius);
        Power = EditorGUILayout.Slider("Сила", Power, 0f, 1f);
        GUILayout.Label("ЛКМ — рисовать, Ctrl — стереть, [ ] — размер", EditorStyles.miniLabel);
        EditorGUIUtility.labelWidth = 0;
        GUILayout.EndArea();
        Handles.EndGUI();
    }

    public static void DrawEdges(EdgeDresser dresser)
    {
        var camera = Camera.current;
        if (!camera || !camera.orthographic || camera.orthographicSize > 14f) return;
        var map = dresser.Source;
        var min = map.WorldToCell(camera.ViewportToWorldPoint(Vector3.zero));
        var max = map.WorldToCell(camera.ViewportToWorldPoint(Vector3.one));
        for (int y = min.y; y <= max.y; y++)
        for (int x = min.x; x <= max.x; x++)
        {
            var cell = new Vector2Int(x, y);
            DrawEdge(dresser, map, cell, EdgeSide.Top, new Vector3Int(0, 1), new Vector3Int(1, 1));
            DrawEdge(dresser, map, cell, EdgeSide.Bottom, new Vector3Int(0, 0), new Vector3Int(1, 0));
            DrawEdge(dresser, map, cell, EdgeSide.Left, new Vector3Int(0, 0), new Vector3Int(0, 1));
            DrawEdge(dresser, map, cell, EdgeSide.Right, new Vector3Int(1, 0), new Vector3Int(1, 1));
        }
    }

    private static void DrawEdge(EdgeDresser dresser, UnityEngine.Tilemaps.Tilemap map, Vector2Int cell, EdgeSide side, Vector3Int a, Vector3Int b)
    {
        if (!dresser.IsEdge(cell, side)) return;
        var origin = (Vector3Int)cell;
        Handles.color = Color.Lerp(Color.red, Color.green, dresser.Strength.Get(cell.x, cell.y, dresser.BaseStrength));
        Handles.DrawLine(map.CellToWorld(origin + a), map.CellToWorld(origin + b), 2f);
    }
}
