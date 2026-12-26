using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

[CustomEditor(typeof(EdgeDresser))]
public class EdgeDresserEditor : UnityEditor.Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var dresser = (EdgeDresser)target;

        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Кисть")) ToolManager.SetActiveTool<EdgeDresserTool>();
            if (GUILayout.Button("Другой вариант")) Reseed();
            using (new EditorGUI.DisabledScope(dresser.Strength.IsEmpty))
                if (GUILayout.Button("Сбросить кисть")) ClearStrength(dresser);
        }
        EditorGUILayout.LabelField("Элементов", dresser.Count.ToString());
    }

    private void Reseed()
    {
        serializedObject.FindProperty("seed").intValue = Random.Range(1, 10000);
        serializedObject.ApplyModifiedProperties();
    }

    private static void ClearStrength(EdgeDresser dresser)
    {
        Undo.RegisterCompleteObjectUndo(dresser, "Clear Edge Strength");
        dresser.Strength.Clear();
        EditorUtility.SetDirty(dresser);
        dresser.Rebuild();
    }
}
