using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

[CustomEditor(typeof(LightBeam))]
[CanEditMultipleObjects]
public class LightBeamEditor : UnityEditor.Editor
{
    private const string MaterialPath = "Assets/_Main/Shaders/Material/LightBeam.mat";
    private const string GlowPath = "Assets/_Main/Shaders/Material/LightBeamGlow.mat";

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        if (!((LightBeam)target).GetComponentInParent<LightWalls>())
            EditorGUILayout.HelpBox("Нет LightWalls на родителе: стены этот луч не закрывают", MessageType.Info);
        if (GUILayout.Button("Пересчитать о пол"))
            foreach (LightBeam beam in targets)
                beam.Rebuild();
    }

    private void OnSceneGUI() => EditBeam((LightBeam)target);

    public static void EditBeam(LightBeam beam)
    {
        Vector2 origin = beam.transform.position;
        var corner = origin + beam.Edge * (beam.width * 0.5f);
        var other = origin - beam.Edge * (beam.width * 0.5f);
        var tip = origin + beam.Forward * beam.distance;

        Handles.color = Color.yellow;
        Handles.DrawLine(corner, other);
        Handles.DrawDottedLine(origin, tip, 4f);
        if (Drag(corner, out var moved) || Drag(other, out moved, true))
        {
            Undo.RecordObject(beam, "Beam Width");
            var half = moved.flipped ? origin - moved.point : moved.point - origin;
            beam.width = Mathf.Max(0.1f, half.magnitude * 2f);
            beam.edgeAngle = Straighten(Mathf.Atan2(half.y, half.x) * Mathf.Rad2Deg);
            Apply(beam);
        }

        Handles.color = Color.cyan;
        if (Drag(tip, out moved))
        {
            Undo.RecordObject(beam, "Beam Direction");
            var way = moved.point - origin;
            beam.distance = Mathf.Max(0.5f, way.magnitude);
            beam.direction = Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg;
            Apply(beam);
        }
    }

    private static bool Drag(Vector2 at, out (Vector2 point, bool flipped) moved, bool flipped = false)
    {
        EditorGUI.BeginChangeCheck();
        Vector2 point = Handles.FreeMoveHandle(at, HandleUtility.GetHandleSize(at) * 0.07f, Vector3.zero, Handles.DotHandleCap);
        moved = (point, flipped);
        return EditorGUI.EndChangeCheck();
    }

    private static float Straighten(float angle)
    {
        float straight = Mathf.Round(angle / 90f) * 90f;
        return Mathf.Abs(angle - straight) < 4f ? straight : angle;
    }

    private static void Apply(LightBeam beam)
    {
        PrefabUtility.RecordPrefabInstancePropertyModifications(beam);
        beam.Rebuild();
    }

    [MenuItem("GameObject/Environment/Light Beam", false, 13)]
    private static void CreateFromMenu()
    {
        var source = Selection.activeTransform;
        var walls = FindFirstObjectByType<LightWalls>();
        Vector2 point = source ? source.position : SceneView.lastActiveSceneView ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
        var beam = Create(source ? source : walls ? walls.transform : null, point);
        Undo.RegisterCreatedObjectUndo(beam.gameObject, "Create Light Beam");
        Selection.activeGameObject = beam.gameObject;
    }

    public static LightBeam Create(Transform source, Vector2 point)
    {
        var beam = new GameObject("Light Beam").AddComponent<LightBeam>();
        if (source) beam.transform.SetParent(source, false);
        beam.transform.position = new Vector3(point.x, point.y, 0f);
        var renderer = beam.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        renderer.sortingOrder = -5;
        var ground = FindObjectsByType<TilemapCollider2D>(FindObjectsSortMode.None).FirstOrDefault();
        beam.obstacles = ground ? 1 << ground.gameObject.layer : ~0;

        var serialized = new SerializedObject(beam);
        serialized.FindProperty("glowMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(GlowPath);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        beam.Rebuild();
        return beam;
    }
}
