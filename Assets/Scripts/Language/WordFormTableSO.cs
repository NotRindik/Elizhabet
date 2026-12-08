using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;

[CreateAssetMenu(fileName = "WordForms", menuName = "Dialogue System/Language/Word Forms")]
public class WordFormTableSO : ScriptableObject
{
    public string locale = "ru";

    [ListDrawerSettings(ShowFoldout = false, NumberOfItemsPerPage = 50)]
    public List<WordForm> forms = new();

    [ListDrawerSettings(ShowFoldout = true, NumberOfItemsPerPage = 50)]
    public List<string> ignored = new();
}
