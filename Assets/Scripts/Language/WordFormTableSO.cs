using System.Collections.Generic;
using System.Linq;
using Sirenix.OdinInspector;
using UnityEngine;

[CreateAssetMenu(fileName = "WordForms", menuName = "Dialogue System/Language/Word Forms")]
public class WordFormTableSO : ScriptableObject
{
    public string locale = "ru";

    [ListDrawerSettings(ShowFoldout = false, NumberOfItemsPerPage = 50, ListElementLabelName = "word")]
    public List<WordEntry> words = new();

    [ListDrawerSettings(ShowFoldout = true, NumberOfItemsPerPage = 50)]
    public List<string> ignored = new();

    [ListDrawerSettings(ShowFoldout = true, ListElementLabelName = "word")]
    public List<WordPattern> patterns = new();

    public WordEntry Find(string word, string concept)
    {
        string key = ConceptMatcher.NormalizePhrase(word);
        return words.Find(e => e.concept == concept && ConceptMatcher.NormalizePhrase(e.word) == key);
    }

    public bool Add(string form, string word, string concept, bool suggested)
    {
        if (string.IsNullOrWhiteSpace(word)) word = form;

        bool added = false;
        var entry = Find(word, concept);
        if (entry == null)
        {
            entry = new WordEntry { word = word.Trim(), concept = concept, suggested = suggested };
            words.Add(entry);
            added = true;
        }

        string key = ConceptMatcher.NormalizePhrase(form);
        if (key.Length == 0 || entry.AllForms().Any(f => ConceptMatcher.NormalizePhrase(f) == key))
            return added;

        entry.forms.Add(form.Trim());
        return true;
    }
}
