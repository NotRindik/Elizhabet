using System.Linq;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(CableLayer))]
public class CableLayerEditor : UnityEditor.Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var layer = (CableLayer)target;
        EditorGUILayout.Space();
        if (GUILayout.Button("Открыть Room Painter")) RoomPainterWindow.Open();
        EditorGUILayout.LabelField("Проводов", layer.GetComponentsInChildren<WireRope>().Length.ToString());
    }

    [MenuItem("GameObject/Environment/Cable Layer", false, 12)]
    private static void CreateLayer()
    {
        var layer = new GameObject("Cables").AddComponent<CableLayer>();
        layer.set = AssetDatabase.FindAssets("t:CableSet")
            .Select(guid => AssetDatabase.LoadAssetAtPath<CableSet>(AssetDatabase.GUIDToAssetPath(guid)))
            .FirstOrDefault();
        Undo.RegisterCreatedObjectUndo(layer.gameObject, "Create Cable Layer");
        Selection.activeGameObject = layer.gameObject;
    }
}
