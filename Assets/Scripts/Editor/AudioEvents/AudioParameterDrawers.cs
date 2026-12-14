using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class AudioParameterCatalog
{
    private static double _built = -100;
    private static readonly List<string> _names = new();
    private static readonly List<string> _globals = new();
    private static readonly Dictionary<string, List<string>> _labels = new();

    public static IReadOnlyList<string> Names(bool globalOnly)
    {
        Build();
        return globalOnly ? _globals : _names;
    }

    public static IReadOnlyList<string> Labels(string parameter)
    {
        Build();
        return parameter != null && _labels.TryGetValue(parameter, out var l) ? l : new List<string>();
    }

    public static void Invalidate() => _built = -100;

    private static void Build()
    {
        if (EditorApplication.timeSinceStartup - _built < 5)
            return;
        _built = EditorApplication.timeSinceStartup;
        _names.Clear();
        _globals.Clear();
        _labels.Clear();
        var bank = AssetDatabase.LoadAssetAtPath<AudioParameterBank>(EventSoundMigration.BankPath);
        var all = new List<EventParameter>();
        if (bank != null)
            all.AddRange(bank.parameters.Where(p => p != null));
        foreach (var guid in AssetDatabase.FindAssets("t:EventSound"))
        {
            var s = AssetDatabase.LoadAssetAtPath<EventSound>(AssetDatabase.GUIDToAssetPath(guid));
            if (s != null && s.parameters != null)
                all.AddRange(s.parameters.Where(p => p != null));
        }
        foreach (var p in all)
        {
            if (string.IsNullOrEmpty(p.name))
                continue;
            if (!_names.Contains(p.name))
                _names.Add(p.name);
            if (p.scope == ParameterScope.Global && !_globals.Contains(p.name))
                _globals.Add(p.name);
            if (p.Discrete && !_labels.ContainsKey(p.name))
                _labels[p.name] = new List<string>(p.labels);
        }
        _names.Sort();
        _globals.Sort();
    }
}

[CustomPropertyDrawer(typeof(AudioParameterAttribute))]
public sealed class AudioParameterDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != SerializedPropertyType.String)
        {
            EditorGUI.PropertyField(position, property, label);
            return;
        }
        var names = AudioParameterCatalog.Names(((AudioParameterAttribute)attribute).globalOnly);
        StringPopup.Draw(position, property, label, names);
    }
}

[CustomPropertyDrawer(typeof(AudioLabelAttribute))]
public sealed class AudioLabelDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != SerializedPropertyType.String)
        {
            EditorGUI.PropertyField(position, property, label);
            return;
        }
        var labels = AudioParameterCatalog.Labels(((AudioLabelAttribute)attribute).parameter);
        StringPopup.Draw(position, property, label, labels);
    }
}

public static class StringPopup
{
    public static void Draw(Rect position, SerializedProperty property, GUIContent label, IReadOnlyList<string> options)
    {
        var list = options.ToList();
        string current = property.stringValue;
        bool unknown = !string.IsNullOrEmpty(current) && !list.Contains(current);
        var display = new List<string> { "—" };
        display.AddRange(list);
        if (unknown)
            display.Add(current + " (нет в списке)");
        int index = string.IsNullOrEmpty(current) ? 0 : unknown ? display.Count - 1 : list.IndexOf(current) + 1;
        EditorGUI.BeginProperty(position, label, property);
        int next = EditorGUI.Popup(position, label.text, index, display.ToArray());
        if (next != index)
            property.stringValue = next == 0 ? "" : next <= list.Count ? list[next - 1] : current;
        EditorGUI.EndProperty();
    }
}
