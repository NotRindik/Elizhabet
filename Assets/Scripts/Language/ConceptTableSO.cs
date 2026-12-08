using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

[CreateAssetMenu(fileName = "Concepts", menuName = "Dialogue System/Language/Concepts")]
public class ConceptTableSO : ScriptableObject
{
    [ListDrawerSettings(ShowFoldout = false, NumberOfItemsPerPage = 30, ListElementLabelName = "id")]
    public List<LanguageConcept> concepts = new();

    public List<WordFormTableSO> formTables = new();

    public LanguageConcept Find(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (var concept in concepts)
            if (concept.id == id) return concept;
        return null;
    }

    public WordFormTableSO FormsFor(string locale)
    {
        foreach (var table in formTables)
            if (table && table.locale == locale) return table;
        return null;
    }

    public ConceptMatcher CreateMatcher(string locale) => new(FormsFor(locale));
}
