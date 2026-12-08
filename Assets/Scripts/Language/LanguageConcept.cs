using System;
using Sirenix.OdinInspector;
using UnityEngine;

public enum ConceptCategory
{
    Regular,
    Name,
    BySkill
}

[Serializable]
public class LanguageConcept
{
    [HorizontalGroup("Main", 0.3f), HideLabel]
    public string id;

    [HorizontalGroup("Main"), LabelText("Runes"), LabelWidth(40)]
    public string runes;

    [HorizontalGroup("Main", 0.2f), HideLabel]
    public ConceptCategory category;

    [Range(0.1f, 3f)]
    public float importance = 1f;

    [ShowIf(nameof(IsBySkill)), Range(0, 100)]
    public int skillThreshold;

    [TextArea(1, 3)]
    public string description;

    [ToggleLeft]
    public bool suggested;

    public bool IsBySkill => category == ConceptCategory.BySkill;
}

[Serializable]
public class WordForm
{
    [HorizontalGroup, HideLabel]
    public string form;

    [HorizontalGroup, HideLabel]
    public string concept;

    [HorizontalGroup(70), ToggleLeft]
    public bool suggested;
}
