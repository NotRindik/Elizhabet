using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

[CustomEditor(typeof(PropLayer))]
public class PropLayerEditor : UnityEditor.Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        if (GUILayout.Button("Открыть Room Painter")) RoomPainterWindow.Open();
        if (GUILayout.Button("Развести по глубине")) PropScatter.SeparateDepths((PropLayer)target);
        EditorGUILayout.LabelField("Предметов", ((PropLayer)target).transform.childCount.ToString());
    }

    [MenuItem("GameObject/Environment/Prop Layer", false, 10)]
    private static void CreateLayer()
    {
        var layer = new GameObject("Props").AddComponent<PropLayer>();
        layer.surface = FindObjectsByType<TilemapCollider2D>(FindObjectsSortMode.None)
            .Select(c => c.GetComponent<Tilemap>())
            .OrderByDescending(m => m.cellBounds.size.x * m.cellBounds.size.y)
            .FirstOrDefault();
        Undo.RegisterCreatedObjectUndo(layer.gameObject, "Create Prop Layer");
        Selection.activeGameObject = layer.gameObject;
    }
}
