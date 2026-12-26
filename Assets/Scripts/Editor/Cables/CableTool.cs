using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

[EditorTool("Cable Tool", typeof(CableLayer))]
public class CableTool : EditorTool
{
    private const string KindKey = "CableTool.Kind";
    private const string FreeKey = "CableTool.FreeEnd";
    private const string SlackKey = "CableTool.Slack";
    private const float PixelsPerUnit = 32f;
    private const float MaxSlack = 3f;
    private const int Columns = 3;

    private static int Kind
    {
        get => EditorPrefs.GetInt(KindKey, 0);
        set => EditorPrefs.SetInt(KindKey, value);
    }

    private static bool FreeEnd
    {
        get => EditorPrefs.GetBool(FreeKey, false);
        set => EditorPrefs.SetBool(FreeKey, value);
    }

    private static float Slack
    {
        get => EditorPrefs.GetFloat(SlackKey, 1.15f);
        set => EditorPrefs.SetFloat(SlackKey, Mathf.Clamp(value, 1f, MaxSlack));
    }

    private Vector2? _start;

    public override GUIContent toolbarIcon => EditorGUIUtility.IconContent("EdgeCollider2D Icon", "|Cable Tool");

    public override void OnActivated() => _start = null;

    public override void OnToolGUI(EditorWindow window)
    {
        if (target is not CableLayer layer) return;
        var e = Event.current;
        DrawPanel(layer);

        Vector2 mouse = Snap(HandleUtility.GUIPointToWorldRay(e.mousePosition).origin);
        bool erase = e.control || e.command;
        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

        if (!erase && !_start.HasValue)
            foreach (var cable in layer.GetComponentsInChildren<WireRope>())
                EditCable(cable);

        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown when e.button == 0 && !e.alt && HandleUtility.nearestControl == id:
                GUIUtility.hotControl = id;
                if (erase) Erase(layer, mouse);
                else if (!_start.HasValue) _start = mouse;
                else Finish(layer, mouse, e.shift);
                e.Use();
                break;
            case EventType.MouseUp when GUIUtility.hotControl == id:
                GUIUtility.hotControl = 0;
                if (_start.HasValue && Vector2.Distance(_start.Value, mouse) > 0.3f && !erase) Finish(layer, mouse, e.shift);
                e.Use();
                break;
            case EventType.MouseDrag when GUIUtility.hotControl == id:
            case EventType.MouseMove:
                window.Repaint();
                break;
            case EventType.KeyDown when e.keyCode == KeyCode.Escape && _start.HasValue:
                _start = null;
                e.Use();
                break;
        }

        if (e.type != EventType.Repaint) return;
        Handles.color = erase ? Color.red : Color.yellow;
        Handles.DrawWireDisc(mouse, Vector3.forward, HandleUtility.GetHandleSize(mouse) * 0.08f);
        if (_start.HasValue) Handles.DrawDottedLine(_start.Value, mouse, 4f);
    }

    public static void EditCable(WireRope cable)
    {
        if (!cable.start || cable.Points.Count < 2) return;
        MovePoint(cable, cable.start);
        if (!cable.end)
        {
            Vector2 tip = cable.Points[^1];
            Handles.color = Color.cyan;
            Vector2 moved = Dot(tip);
            if (moved == tip) return;
            Undo.RecordObject(cable, "Cable Length");
            cable.freeLength = Mathf.Max(0.25f, cable.start.position.y - Snap(moved).y);
            Changed(cable);
            return;
        }
        MovePoint(cable, cable.end);

        Vector2 middle = cable.Points[cable.Points.Count / 2];
        Handles.color = Color.cyan;
        Vector2 dragged = Dot(middle);
        if (dragged == middle) return;
        Undo.RecordObject(cable, "Cable Slack");
        cable.slack = SlackFor(cable.start.position, cable.end.position, dragged);
        Slack = cable.slack;
        Changed(cable);
    }

    private static void MovePoint(WireRope cable, Transform point)
    {
        Handles.color = Color.yellow;
        Vector2 now = point.position;
        Vector2 moved = Dot(now);
        if (moved == now) return;
        Undo.RecordObject(point, "Move Cable");
        var snapped = Snap(moved);
        point.position = new Vector3(snapped.x, snapped.y, point.position.z);
        PrefabUtility.RecordPrefabInstancePropertyModifications(point);
        cable.Build();
    }

    private static Vector2 Dot(Vector2 at)
    {
        EditorGUI.BeginChangeCheck();
        Vector2 moved = Handles.FreeMoveHandle(at, HandleUtility.GetHandleSize(at) * 0.06f, Vector3.zero, Handles.DotHandleCap);
        return EditorGUI.EndChangeCheck() ? moved : at;
    }

    private static void Changed(WireRope cable)
    {
        PrefabUtility.RecordPrefabInstancePropertyModifications(cable);
        cable.Build();
    }

    public static float SlackFor(Vector2 a, Vector2 b, Vector2 middle)
    {
        float distance = Vector2.Distance(a, b);
        float sag = (a.y + b.y) * 0.5f - middle.y;
        if (distance < 0.05f || sag < 0.02f) return 1f;
        float side = Mathf.Sqrt(distance * distance + 16f * sag * sag);
        float length = 0.5f * side + distance * distance / (8f * sag) * Mathf.Log((4f * sag + side) / distance);
        return Mathf.Clamp(length / distance, 1f, MaxSlack);
    }

    private void Finish(CableLayer layer, Vector2 end, bool chain)
    {
        var start = _start.GetValueOrDefault();
        _start = null;
        if (Vector2.Distance(start, end) < 0.1f) return;
        Create(layer, Kind, start, end, FreeEnd, Slack);
        if (chain && !FreeEnd) _start = end;
    }

    public static WireRope Create(CableLayer layer, int kind, Vector2 start, Vector2 end, bool freeEnd, float slack)
    {
        if (!layer.set || layer.set.kinds.Count == 0) return null;
        var prefab = layer.set.kinds[Mathf.Clamp(kind, 0, layer.set.kinds.Count - 1)].prefab;
        if (!prefab) return null;
        var cable = (WireRope)PrefabUtility.InstantiatePrefab(prefab, layer.transform);
        float z = layer.transform.position.z;
        cable.transform.position = new Vector3(start.x, start.y, z);
        cable.start.position = new Vector3(start.x, start.y, z);
        cable.sortingOrder = layer.sortingOrder;
        cable.variantSeed = UnityEngine.Random.Range(1, 10000);
        if (freeEnd)
        {
            cable.end = null;
            cable.freeLength = Mathf.Max(0.25f, start.y - end.y);
        }
        else
        {
            cable.end.position = new Vector3(end.x, end.y, z);
            cable.slack = slack;
        }
        PrefabUtility.RecordPrefabInstancePropertyModifications(cable);
        cable.Build();
        Undo.RegisterCreatedObjectUndo(cable.gameObject, "Create Cable");
        return cable;
    }

    public static WireRope Nearest(CableLayer layer, Vector2 point)
    {
        float reach = Mathf.Max(0.15f, HandleUtility.GetHandleSize(point) * 0.15f);
        return layer.GetComponentsInChildren<WireRope>()
            .Where(cable => cable.Points.Count > 0)
            .Select(cable => (cable, distance: cable.Points.Min(p => Vector2.Distance(p, point))))
            .Where(pair => pair.distance <= reach)
            .OrderBy(pair => pair.distance)
            .FirstOrDefault().cable;
    }

    public static bool Erase(CableLayer layer, Vector2 point)
    {
        var nearest = Nearest(layer, point);
        if (!nearest) return false;
        Undo.DestroyObjectImmediate(nearest.gameObject);
        return true;
    }

    private void DrawPanel(CableLayer layer)
    {
        bool ready = layer.set && layer.set.kinds.Count > 0;
        int rows = ready ? Mathf.CeilToInt(layer.set.kinds.Count / (float)Columns) : 0;
        Handles.BeginGUI();
        GUILayout.BeginArea(new Rect(60, 10, 340, 112 + rows * 22), EditorStyles.helpBox);
        EditorGUIUtility.labelWidth = 90;
        if (ready) Kind = GUILayout.SelectionGrid(Mathf.Clamp(Kind, 0, layer.set.kinds.Count - 1), layer.set.kinds.Select(k => k.label).ToArray(), Columns);
        else EditorGUILayout.HelpBox("Нужен набор проводов в поле set", MessageType.Warning);
        Slack = EditorGUILayout.Slider("Провисание", Slack, 1f, MaxSlack);
        FreeEnd = EditorGUILayout.Toggle("Конец висит", FreeEnd);
        GUILayout.Label("Клик, клик — провод. Shift — тянуть дальше. Ctrl — удалить", EditorStyles.miniLabel);
        GUILayout.Label("Жёлтые точки — концы, голубая — провисание. Esc — отмена", EditorStyles.miniLabel);
        EditorGUIUtility.labelWidth = 0;
        GUILayout.EndArea();
        Handles.EndGUI();
    }

    public static Vector2 Snap(Vector2 value)
    {
        return new Vector2(Mathf.Round(value.x * PixelsPerUnit), Mathf.Round(value.y * PixelsPerUnit)) / PixelsPerUnit;
    }
}
