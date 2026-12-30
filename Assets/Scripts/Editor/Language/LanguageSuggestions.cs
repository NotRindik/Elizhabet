using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;

public static class LanguageSuggestions
{
    public const string Header = "# form\tword (base form, blank = the form itself)\tconcept\trunes\tcategory (Regular/Name/BySkill/Sound)\timportance\tskill threshold\tdescription\trelated (concept ids, space separated)";

    public static void Export(string path, IEnumerable<(string form, int count, string example)> words)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# New words: fill word, concept and runes, keep the form column as is.");
        sb.AppendLine("# Forms of one word share the word (капсулы, капсуле -> капсула). Synonyms are different words of one concept (тут, здесь -> HERE).");
        sb.AppendLine(Header);
        foreach (var (form, count, example) in words)
            sb.AppendLine($"{form}\t\t\t\t\t\t\t# x{count}: {example.Replace('\t', ' ').Replace('\n', ' ')}");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }

    public static int Import(ConceptTableSO concepts, string locale, string path, List<string> problems)
    {
        var forms = concepts ? concepts.FormsFor(locale) : null;
        if (!forms)
        {
            problems.Add($"No word form table for '{locale}'.");
            return 0;
        }

        Undo.RecordObjects(new UnityEngine.Object[] { concepts, forms }, "Import word suggestions");
        int added = 0;
        int lineNumber = 0;

        foreach (string raw in File.ReadAllLines(path))
        {
            lineNumber++;
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;

            string[] cells = raw.Split('\t').Select(c => c.Trim()).ToArray();
            string form = Cell(cells, 0);
            string word = Cell(cells, 1);
            string id = Cell(cells, 2);
            if (string.IsNullOrEmpty(form) || string.IsNullOrEmpty(id)) continue;

            if (!IsValidId(id))
            {
                problems.Add($"{Path.GetFileName(path)}:{lineNumber}: '{id}' isn't a valid concept id (letters, digits, _).");
                continue;
            }

            if (concepts.Find(id) == null)
            {
                concepts.concepts.Add(new LanguageConcept
                {
                    id = id,
                    runes = Cell(cells, 3),
                    category = ParseCategory(Cell(cells, 4)),
                    importance = ParseFloat(Cell(cells, 5), 1f),
                    skillThreshold = Math.Max(LanguageConcept.MinThreshold, (int)ParseFloat(Cell(cells, 6), 0f)),
                    description = Cell(cells, 7),
                    suggested = true
                });
            }

            var concept = concepts.Find(id);
            foreach (string other in Cell(cells, 8).Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
                if (other != id && !concept.related.Contains(other))
                    concept.related.Add(other);

            if (forms.Add(form, word, id, true))
                added++;
        }

        EditorUtility.SetDirty(concepts);
        EditorUtility.SetDirty(forms);
        AssetDatabase.SaveAssets();
        return added;
    }

    public static bool IsValidId(string id) =>
        !string.IsNullOrEmpty(id) && id.All(c => char.IsLetterOrDigit(c) || c == '_') && char.IsLetter(id[0]);

    private static string Cell(string[] cells, int index)
    {
        if (index >= cells.Length) return string.Empty;
        string value = cells[index];
        return value.StartsWith("#") ? string.Empty : value;
    }

    private static ConceptCategory ParseCategory(string value) =>
        Enum.TryParse(value, true, out ConceptCategory category) ? category : ConceptCategory.Regular;

    private static float ParseFloat(string value, float fallback) =>
        float.TryParse(value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float result) ? result : fallback;
}
