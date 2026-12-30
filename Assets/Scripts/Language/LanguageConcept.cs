using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Sirenix.OdinInspector;
using UnityEngine;

public enum ConceptCategory
{
    Regular,
    Name,
    BySkill,
    Sound
}

[Serializable]
public class LanguageConcept
{
    public const int MinThreshold = 10;

    [HorizontalGroup("Main", 0.3f), HideLabel]
    public string id;

    [HorizontalGroup("Main"), LabelText("Runes"), LabelWidth(40)]
    public string runes;

    [HorizontalGroup("Main", 0.2f), HideLabel]
    public ConceptCategory category;

    [Range(0.1f, 3f)]
    public float importance = 1f;

    [ShowIf(nameof(IsBySkill)), Range(MinThreshold, 100)]
    public int skillThreshold = MinThreshold;

    [TextArea(1, 3)]
    public string description;

    [ListDrawerSettings(DefaultExpandedState = false)]
    public List<string> related = new();

    [ToggleLeft]
    public bool suggested;

    public bool IsSound => category == ConceptCategory.Sound;
    public bool IsBySkill => category == ConceptCategory.BySkill;
}

[Serializable]
public class WordEntry
{
    [HorizontalGroup, HideLabel]
    public string word;

    [HorizontalGroup, HideLabel]
    public string concept;

    [HorizontalGroup(80), ToggleLeft]
    public bool suggested;

    [ListDrawerSettings(ShowFoldout = true)]
    public List<string> forms = new();

    public IEnumerable<string> AllForms()
    {
        yield return word;
        foreach (string form in forms)
            yield return form;
    }
}

[Serializable]
public class WordPattern
{
    [HorizontalGroup, HideLabel]
    public string word;

    [HorizontalGroup, HideLabel]
    public string concept;

    [ValidateInput(nameof(IsValid), "Invalid regular expression")]
    public string pattern;

    public bool TryCompile(out Regex regex)
    {
        regex = null;
        if (string.IsNullOrWhiteSpace(pattern)) return false;

        try
        {
            regex = new Regex(pattern, RegexOptions.CultureInvariant);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private bool IsValid(string value) => TryCompile(out _);
}
