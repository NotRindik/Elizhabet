using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class WordFormsWindow : EditorWindow
{
    private const string Root = "Assets/Localization/Language";
    private static readonly string[] Tabs = { "New words", "Ambiguous", "Suggestions", "Problems" };

    private class Occurrence
    {
        public LanguageLine Line;
        public ConceptToken Token;
    }

    private class NewWord
    {
        public string Key;
        public string Display;
        public int Count;
        public readonly List<Occurrence> Examples = new();
        public string Input = string.Empty;
        public string WordInput = string.Empty;
    }

    [SerializeField] private ConceptTableSO concepts;
    [SerializeField] private string locale = DialogueLocalization.SourceLocale;
    [SerializeField] private int tab;

    private readonly List<NewWord> _newWords = new();
    private readonly List<Occurrence> _ambiguous = new();
    private readonly List<string> _scanProblems = new();
    private int _lines, _words, _known;
    private string _phraseForm = string.Empty, _phraseConcept = string.Empty;
    private Vector2 _scroll;
    private bool _scanned;

    [MenuItem("Tools/Dialogue/Language/Word Forms")]
    public static void Open() => GetWindow<WordFormsWindow>("Word Forms");

    [MenuItem("Tools/Dialogue/Language/Create Tables")]
    public static void CreateTables()
    {
        Directory.CreateDirectory(Root);

        var table = FindTable();
        if (!table)
        {
            table = CreateInstance<ConceptTableSO>();
            AssetDatabase.CreateAsset(table, $"{Root}/Concepts.asset");
        }

        foreach (string code in new[] { "ru", "en" })
        {
            if (table.FormsFor(code)) continue;

            var forms = CreateInstance<WordFormTableSO>();
            forms.locale = code;
            AssetDatabase.CreateAsset(forms, $"{Root}/WordForms_{code}.asset");
            table.formTables.Add(forms);
        }

        EditorUtility.SetDirty(table);
        AssetDatabase.SaveAssets();
        Selection.activeObject = table;
        Debug.Log($"Language: concept table and word forms ru/en are in {Root}.");
    }

    public static ConceptTableSO FindTable()
    {
        string guid = AssetDatabase.FindAssets($"t:{nameof(ConceptTableSO)}").FirstOrDefault();
        return guid == null ? null : AssetDatabase.LoadAssetAtPath<ConceptTableSO>(AssetDatabase.GUIDToAssetPath(guid));
    }

    private WordFormTableSO Forms => concepts ? concepts.FormsFor(locale) : null;

    private void OnEnable()
    {
        if (!concepts) concepts = FindTable();
    }

    private void OnFocus()
    {
        if (concepts) Scan();
    }

    private void Scan()
    {
        _newWords.Clear();
        _ambiguous.Clear();
        _scanProblems.Clear();
        _lines = _words = _known = 0;
        _scanned = true;

        var forms = Forms;
        if (!forms) return;

        var matcher = new ConceptMatcher(forms);
        var byKey = new Dictionary<string, NewWord>();
        var lines = LanguageLines.Collect(locale, _scanProblems);
        _lines = lines.Count;

        foreach (var line in lines)
        {
            foreach (var token in matcher.Match(line.Text))
            {
                _words++;
                if (token.Concept != null || token.Ignored) _known++;

                if (token.Ambiguous)
                {
                    _ambiguous.Add(new Occurrence { Line = line, Token = token });
                    continue;
                }

                if (!token.Unknown) continue;

                string key = ConceptMatcher.Normalize(token.Text);
                if (!byKey.TryGetValue(key, out var word))
                {
                    byKey[key] = word = new NewWord { Key = key, Display = token.Text.ToLowerInvariant() };
                    _newWords.Add(word);
                }

                word.Count++;
                if (word.Examples.Count < 3)
                    word.Examples.Add(new Occurrence { Line = line, Token = token });
            }
        }

        _newWords.Sort((a, b) => b.Count != a.Count ? b.Count.CompareTo(a.Count) : string.CompareOrdinal(a.Key, b.Key));
        Repaint();
    }

    private void OnGUI()
    {
        DrawToolbar();

        if (!concepts)
        {
            EditorGUILayout.HelpBox("No concept table. Create one with Tools/Dialogue/Language/Create Tables.", MessageType.Info);
            if (GUILayout.Button("Create Tables")) CreateTables();
            return;
        }

        if (!Forms)
        {
            EditorGUILayout.HelpBox($"The concept table has no word form table for '{locale}'.", MessageType.Warning);
            return;
        }

        if (!_scanned) Scan();

        int percent = _words == 0 ? 0 : Mathf.RoundToInt(100f * _known / _words);
        EditorGUILayout.LabelField($"Lines {_lines} · text words {_words} · known {percent}% · concepts {concepts.concepts.Count} · dictionary words {Forms.words.Count} · forms {Forms.words.Sum(w => 1 + w.forms.Count)}", EditorStyles.miniLabel);

        var problems = CollectProblems();
        Tabs[0] = $"New words ({_newWords.Count})";
        Tabs[1] = $"Ambiguous ({_ambiguous.Count})";
        Tabs[2] = $"Suggestions ({Forms.words.Count(w => w.suggested) + concepts.concepts.Count(c => c.suggested)})";
        Tabs[3] = $"Problems ({problems.Count})";
        tab = GUILayout.Toolbar(tab, Tabs);

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        switch (tab)
        {
            case 0: DrawNewWords(); break;
            case 1: DrawAmbiguous(); break;
            case 2: DrawSuggestions(); break;
            case 3: DrawProblems(problems); break;
        }
        EditorGUILayout.EndScrollView();
    }

    private void DrawToolbar()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            EditorGUI.BeginChangeCheck();
            concepts = (ConceptTableSO)EditorGUILayout.ObjectField(concepts, typeof(ConceptTableSO), false, GUILayout.Width(200));

            string[] locales = concepts ? concepts.formTables.Where(t => t).Select(t => t.locale).ToArray() : new string[0];
            int index = System.Array.IndexOf(locales, locale);
            int next = EditorGUILayout.Popup(Mathf.Max(0, index), locales, EditorStyles.toolbarPopup, GUILayout.Width(50));
            if (locales.Length > 0) locale = locales[next];
            if (EditorGUI.EndChangeCheck()) Scan();

            if (GUILayout.Button("Rescan", EditorStyles.toolbarButton)) Scan();
            GUILayout.FlexibleSpace();

            using (new EditorGUI.DisabledScope(!Forms))
            {
                if (GUILayout.Button("Export new words…", EditorStyles.toolbarButton)) ExportNewWords();
                if (GUILayout.Button("Import suggestions…", EditorStyles.toolbarButton)) ImportSuggestions();
            }
        }
    }

    private void DrawNewWords()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField("Phrase", GUILayout.Width(50));
            _phraseForm = EditorGUILayout.TextField(_phraseForm);
            EditorGUILayout.LabelField("→", GUILayout.Width(16));
            _phraseConcept = EditorGUILayout.TextField(_phraseConcept, GUILayout.Width(140));
            if (GUILayout.Button("▾", GUILayout.Width(20))) PickConcept(_phraseConcept, id => _phraseConcept = id);
            using (new EditorGUI.DisabledScope(ConceptMatcher.NormalizePhrase(_phraseForm).Length == 0 || !LanguageSuggestions.IsValidId(_phraseConcept)))
            {
                if (GUILayout.Button(concepts.Find(_phraseConcept) == null ? "Add + new concept" : "Add", GUILayout.Width(130)))
                {
                    AddForm(ConceptMatcher.NormalizePhrase(_phraseForm), null, _phraseConcept);
                    _phraseForm = _phraseConcept = string.Empty;
                    GUI.FocusControl(null);
                }
            }
        }

        EditorGUILayout.Space(4);
        if (_newWords.Count == 0)
        {
            EditorGUILayout.HelpBox("Every word has a concept.", MessageType.Info);
            return;
        }

        foreach (var word in _newWords.ToList())
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{word.Display}  ×{word.Count}", EditorStyles.boldLabel, GUILayout.Width(180));
                    word.WordInput = TextWithHint(word.WordInput, word.Display, "Base word: forms of one word share it. Blank = this form is a new word.");
                    word.Input = TextWithHint(word.Input, "CONCEPT", "Concept id");
                    if (GUILayout.Button("▾", GUILayout.Width(20))) PickConcept(word.Input, id => word.Input = id);

                    bool exists = concepts.Find(word.Input) != null;
                    using (new EditorGUI.DisabledScope(!LanguageSuggestions.IsValidId(word.Input)))
                    {
                        if (GUILayout.Button(exists ? "Map" : "New concept", GUILayout.Width(90)))
                        {
                            AddForm(word.Key, word.WordInput, word.Input);
                            GUI.FocusControl(null);
                        }
                    }

                    if (GUILayout.Button("Ignore", GUILayout.Width(55)))
                    {
                        Undo.RecordObject(Forms, "Ignore word");
                        Forms.ignored.Add(word.Key);
                        EditorUtility.SetDirty(Forms);
                        Scan();
                    }
                }

                foreach (var example in word.Examples)
                    DrawExample(example);
            }
        }
    }

    private void DrawAmbiguous()
    {
        if (_ambiguous.Count == 0)
        {
            EditorGUILayout.HelpBox("No homonyms without a mark. A form with several concepts needs {#CONCEPT word} in the line.", MessageType.Info);
            return;
        }

        EditorGUILayout.HelpBox("These forms belong to several concepts. Mark the right one in the line: {#BOW лук}.", MessageType.None);
        foreach (var item in _ambiguous)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField($"{item.Token.Text}  →  {string.Join(" / ", item.Token.Candidates)}", EditorStyles.boldLabel);
                DrawExample(item);
            }
        }
    }

    private void DrawSuggestions()
    {
        var forms = Forms;
        var suggestedForms = forms.words.Where(w => w.suggested).ToList();
        var suggestedConcepts = concepts.concepts.Where(c => c.suggested).ToList();

        if (suggestedForms.Count == 0 && suggestedConcepts.Count == 0)
        {
            EditorGUILayout.HelpBox("No suggestions. Export new words, fill concepts in the file (by hand or with AI) and import it back.", MessageType.Info);
            return;
        }

        if (GUILayout.Button("Accept all"))
        {
            Undo.RecordObjects(new Object[] { concepts, forms }, "Accept all suggestions");
            suggestedForms.ForEach(f => f.suggested = false);
            suggestedConcepts.ForEach(c => c.suggested = false);
            Save();
        }

        if (suggestedConcepts.Count > 0)
        {
            EditorGUILayout.LabelField("Concepts", EditorStyles.boldLabel);
            foreach (var concept in suggestedConcepts)
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField(concept.id, EditorStyles.boldLabel, GUILayout.Width(140));
                    EditorGUI.BeginChangeCheck();
                    string runes = EditorGUILayout.TextField(concept.runes, GUILayout.Width(140));
                    var category = (ConceptCategory)EditorGUILayout.EnumPopup(concept.category, GUILayout.Width(80));
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(concepts, "Edit concept");
                        concept.runes = runes;
                        concept.category = category;
                        EditorUtility.SetDirty(concepts);
                    }

                    string usedBy = string.Join(", ", forms.words.Where(w => w.concept == concept.id).Select(w => w.word));
                    EditorGUILayout.LabelField(new GUIContent(usedBy, concept.description), EditorStyles.miniLabel);

                    if (GUILayout.Button("✓", GUILayout.Width(24)))
                    {
                        Undo.RecordObject(concepts, "Accept concept");
                        concept.suggested = false;
                        Save();
                    }

                    if (GUILayout.Button("✗", GUILayout.Width(24)))
                    {
                        Undo.RecordObjects(new Object[] { concepts, forms }, "Reject concept");
                        concepts.concepts.Remove(concept);
                        forms.words.RemoveAll(w => w.concept == concept.id && w.suggested);
                        Save();
                    }
                }
            }
        }

        if (suggestedForms.Count > 0)
        {
            EditorGUILayout.LabelField("Words", EditorStyles.boldLabel);
            foreach (var form in suggestedForms)
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    var concept = concepts.Find(form.concept);
                    string others = form.forms.Count == 0 ? string.Empty : $"  ({string.Join(", ", form.forms)})";
                    EditorGUILayout.LabelField(new GUIContent(form.word + others), GUILayout.Width(260));
                    EditorGUILayout.LabelField($"→ {form.concept}", EditorStyles.boldLabel, GUILayout.Width(140));
                    EditorGUILayout.LabelField(concept != null ? concept.runes : "missing concept", EditorStyles.miniLabel);

                    if (GUILayout.Button("✓", GUILayout.Width(24)))
                    {
                        Undo.RecordObject(forms, "Accept word");
                        form.suggested = false;
                        Save();
                    }

                    if (GUILayout.Button("✗", GUILayout.Width(24)))
                    {
                        Undo.RecordObject(forms, "Reject word");
                        forms.words.Remove(form);
                        Save();
                    }
                }
            }
        }
    }

    private void DrawProblems(List<string> problems)
    {
        var noRunes = concepts.concepts.Where(c => !string.IsNullOrEmpty(c.id) && string.IsNullOrEmpty(c.runes)).ToList();
        if (problems.Count == 0)
        {
            EditorGUILayout.HelpBox("No problems.", MessageType.Info);
            return;
        }

        foreach (var concept in noRunes)
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField($"{concept.id} has no runes", GUILayout.Width(220));
                EditorGUI.BeginChangeCheck();
                string runes = EditorGUILayout.DelayedTextField(concept.runes);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(concepts, "Set runes");
                    concept.runes = runes;
                    EditorUtility.SetDirty(concepts);
                }
            }
        }

        foreach (string problem in problems.Skip(noRunes.Count))
            EditorGUILayout.HelpBox(problem, MessageType.Warning);
    }

    private List<string> CollectProblems()
    {
        var problems = new List<string>();
        foreach (var concept in concepts.concepts)
            if (!string.IsNullOrEmpty(concept.id) && string.IsNullOrEmpty(concept.runes))
                problems.Add($"{concept.id} has no runes");

        foreach (var concept in concepts.concepts.Where(c => !LanguageSuggestions.IsValidId(c.id)))
            problems.Add($"Concept '{concept.id}' has an invalid id (letters, digits, _; starts with a letter).");

        foreach (var group in concepts.concepts.GroupBy(c => c.id).Where(g => g.Count() > 1))
            problems.Add($"Concept id {group.Key} is used {group.Count()} times.");

        foreach (var concept in concepts.concepts)
            foreach (string other in concept.related.Where(r => concepts.Find(r) == null))
                problems.Add($"Concept {concept.id} is related to a missing concept '{other}'.");

        var forms = Forms;
        foreach (var entry in forms.words.Where(w => concepts.Find(w.concept) == null))
            problems.Add($"Word '{entry.word}' points to a missing concept '{entry.concept}'.");

        foreach (var pattern in forms.patterns.Where(p => concepts.Find(p.concept) == null))
            problems.Add($"Pattern '{pattern.pattern}' points to a missing concept '{pattern.concept}'.");

        foreach (var pattern in forms.patterns.Where(p => string.IsNullOrWhiteSpace(p.word)))
            problems.Add($"Pattern '{pattern.pattern}' has no word, its spellings won't share progress.");

        foreach (var pattern in forms.patterns.Where(p => !p.TryCompile(out _)))
            problems.Add($"Pattern '{pattern.pattern}' of {pattern.concept} isn't a valid regular expression.");

        foreach (var group in forms.words.GroupBy(w => (ConceptMatcher.NormalizePhrase(w.word), w.concept)).Where(g => g.Count() > 1))
            problems.Add($"Word '{group.Key.Item1}' → {group.Key.concept} is listed {group.Count()} times, merge the forms.");

        foreach (var group in forms.words.SelectMany(w => w.AllForms().Select(f => (form: ConceptMatcher.NormalizePhrase(f), w)))
                     .GroupBy(x => (x.form, x.w.concept)).Where(g => g.Select(x => x.w).Distinct().Count() > 1))
            problems.Add($"Form '{group.Key.form}' belongs to several words of {group.Key.concept}: {string.Join(", ", group.Select(x => x.w.word).Distinct())}.");

        problems.AddRange(_scanProblems);
        return problems;
    }

    private void DrawExample(Occurrence example)
    {
        var source = example.Line.Source;
        string text = ConceptMatcherPreview(example.Line.Text, example.Token);
        string who = string.IsNullOrEmpty(source.Speaker) ? source.Kind.ToString() : source.Speaker;

        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField(new GUIContent($"{who}: {text}", example.Line.Text), Styles.Example);
            if (GUILayout.Button($"{Path.GetFileName(source.File)}:{source.Line}", EditorStyles.linkLabel, GUILayout.ExpandWidth(false)))
                AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<TextAsset>(source.File), source.Line);
        }
    }

    private static string ConceptMatcherPreview(string text, ConceptToken token)
    {
        string before = DIALOGUE.Lang.DialogueMarkup.Strip(text.Substring(0, token.Start));
        string after = DIALOGUE.Lang.DialogueMarkup.Strip(text.Substring(token.End));
        return $"{Escape(before)}<b>{Escape(token.Text)}</b>{Escape(after)}";
    }

    private static string Escape(string text) => text.Replace("<", "<​");

    private static string TextWithHint(string value, string hint, string tooltip)
    {
        string result = EditorGUILayout.TextField(new GUIContent(string.Empty, tooltip), value, GUILayout.MinWidth(100));
        if (string.IsNullOrEmpty(result))
        {
            var rect = GUILayoutUtility.GetLastRect();
            rect.xMin += 4;
            GUI.Label(rect, hint, EditorStyles.centeredGreyMiniLabel);
        }
        return result;
    }

    private void PickConcept(string prefix, System.Action<string> pick)
    {
        var menu = new GenericMenu();
        string filter = (prefix ?? string.Empty).ToUpperInvariant();
        foreach (var concept in concepts.concepts.Where(c => !string.IsNullOrEmpty(c.id)).OrderBy(c => c.id))
        {
            if (filter.Length > 0 && !concept.id.ToUpperInvariant().Contains(filter)) continue;
            string id = concept.id;
            menu.AddItem(new GUIContent($"{id}  ({concept.runes})"), false, () => pick(id));
        }

        if (menu.GetItemCount() == 0) menu.AddDisabledItem(new GUIContent("No matching concepts"));
        menu.ShowAsContext();
    }

    private void AddForm(string form, string word, string id)
    {
        var forms = Forms;
        Undo.RecordObjects(new Object[] { concepts, forms }, "Add word form");

        if (concepts.Find(id) == null)
            concepts.concepts.Add(new LanguageConcept { id = id });

        forms.Add(form, word, id, false);
        Save();
    }

    private void Save()
    {
        EditorUtility.SetDirty(concepts);
        EditorUtility.SetDirty(Forms);
        AssetDatabase.SaveAssets();
        Scan();
    }

    private void ExportNewWords()
    {
        string path = EditorUtility.SaveFilePanel("Export new words", string.Empty, $"new_words_{locale}.tsv", "tsv");
        if (string.IsNullOrEmpty(path)) return;

        LanguageSuggestions.Export(path, _newWords.Select(w =>
        {
            var example = w.Examples[0];
            return (w.Key, w.Count, DIALOGUE.Lang.DialogueMarkup.Strip(example.Line.Text));
        }));
        EditorUtility.RevealInFinder(path);
    }

    private void ImportSuggestions()
    {
        string path = EditorUtility.OpenFilePanel("Import word suggestions", string.Empty, "tsv");
        if (string.IsNullOrEmpty(path)) return;

        var problems = new List<string>();
        int added = LanguageSuggestions.Import(concepts, locale, path, problems);
        foreach (string problem in problems) Debug.LogWarning($"Language: {problem}");
        Debug.Log($"Language: imported {added} word forms as suggestions.");
        tab = 2;
        Scan();
    }

    private static class Styles
    {
        public static readonly GUIStyle Example = new(EditorStyles.miniLabel) { richText = true, wordWrap = true };
    }
}
