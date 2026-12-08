using System;
using System.Collections.Generic;
using DIALOGUE;
using TMPro;
using UnityEngine;

public class LanguageService : MonoBehaviour
{
    [SerializeField] private ConceptTableSO concepts;
    [SerializeField] private TMP_FontAsset runesFont;
    [SerializeField, Range(50f, 200f)] private float runesSize = 100f;

    [Header("Until the vocabulary is done")]
    [SerializeField, Range(0, 100)] private int languageSkill;
    [SerializeField] private List<string> knownConcepts = new();

    private readonly Dictionary<string, ConceptMatcher> _matchers = new();

    public event Action<string> ConceptLearned;

    public string RunesOpen => runesFont ? $"<font=\"{runesFont.name}\"><size={runesSize:0}%>" : string.Empty;
    public string RunesClose => runesFont ? "</size></font>" : string.Empty;

    public ConceptMatcher MatcherFor(string locale)
    {
        locale ??= DialogueLocalization.SourceLocale;
        if (!_matchers.TryGetValue(locale, out var matcher))
            _matchers[locale] = matcher = concepts ? concepts.CreateMatcher(locale) : new ConceptMatcher(null);
        return matcher;
    }

    public void Init(DialogueSystem system)
    {
        if (runesFont) MaterialReferenceManager.AddFontAsset(runesFont);

        system.RegisterValueFunction("Teach", args =>
        {
            foreach (object arg in args) Learn(arg?.ToString());
            return null;
        });
        system.RegisterValueFunction("KnowsConcept", args => args.Length > 0 && KnowsConcept(args[0]?.ToString()));
    }

    public LanguageConcept FindConcept(string id) => concepts ? concepts.Find(id) : null;

    public bool KnowsConcept(string id)
    {
        var concept = FindConcept(id);
        if (concept == null) return false;
        if (knownConcepts.Contains(id)) return true;
        return concept.category == ConceptCategory.BySkill && languageSkill >= Math.Max(LanguageConcept.MinThreshold, concept.skillThreshold);
    }

    public bool KnowsWord(string concept, string word) => KnowsConcept(concept);

    public bool IsReadable(LanguageWord word) =>
        word.Plain || word.Ignored || !word.HasLetters || (word.Concept != null && KnowsWord(word.Concept, word.Word));

    public void Learn(string id)
    {
        if (string.IsNullOrEmpty(id) || knownConcepts.Contains(id)) return;
        if (FindConcept(id) == null)
        {
            Debug.LogWarning($"[Language] Teach: no concept '{id}' in the concept table.");
            return;
        }

        knownConcepts.Add(id);
        ConceptLearned?.Invoke(id);
    }
}
