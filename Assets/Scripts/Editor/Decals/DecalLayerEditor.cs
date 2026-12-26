using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

[CustomEditor(typeof(DecalLayer))]
public class DecalLayerEditor : UnityEditor.Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var layer = (DecalLayer)target;
        EditorGUILayout.Space();
        if (!layer.GetComponentInParent<Grid>()) EditorGUILayout.HelpBox("Слой должен лежать внутри Grid", MessageType.Warning);
        if (GUILayout.Button("Открыть Room Painter")) RoomPainterWindow.Open();
        EditorGUILayout.LabelField("Рисунков", layer.Decals.Count.ToString());
    }

    [MenuItem("GameObject/Environment/Decal Layer", false, 11)]
    private static void CreateLayer()
    {
        var surface = Selection.activeGameObject ? Selection.activeGameObject.GetComponent<Tilemap>() : null;
        if (!surface)
            surface = FindObjectsByType<TilemapCollider2D>(FindObjectsSortMode.None)
                .Select(c => c.GetComponent<Tilemap>())
                .OrderByDescending(m => m.cellBounds.size.x * m.cellBounds.size.y)
                .FirstOrDefault();
        if (!surface) return;
        var layer = new GameObject("Decals " + surface.name).AddComponent<DecalLayer>();
        layer.transform.SetParent(surface.layoutGrid.transform, false);
        layer.surface = surface;
        layer.Rebuild();
        Undo.RegisterCreatedObjectUndo(layer.gameObject, "Create Decal Layer");
        Selection.activeGameObject = layer.gameObject;
    }
}
