using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "Dialogue/Dialogue Overrides", fileName = "DialogueOverrides")]
public class DialogueOverridesSO : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public TextAsset source;
        public string locale;
        public TextAsset dialogue;
    }

    public List<Entry> entries = new();

    public TextAsset Find(TextAsset source, string locale)
    {
        if (!source || string.IsNullOrEmpty(locale)) return null;
        foreach (var entry in entries)
            if (entry.source == source && entry.locale == locale)
                return entry.dialogue;
        return null;
    }
}
