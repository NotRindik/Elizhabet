using System.Collections.Generic;
using System.Text;
using DIALOGUE.EditorTools;
using DIALOGUE.Lang;
using UnityEditor.Localization;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

public class LanguageLine
{
    public DlgLineEntry Source;
    public string Text;
}

public static class LanguageLines
{
    public static List<LanguageLine> Collect(string locale, List<string> problems)
    {
        var failed = new List<string>();
        var catalog = DlgLineCatalog.CollectProject(failed);
        foreach (string path in failed)
            problems.Add($"{path} has errors and was skipped.");

        var lines = new List<LanguageLine>();
        foreach (var entry in catalog)
        {
            string overrideLocale = DialogueOverridesSync.LocaleOf(entry.File);
            if (overrideLocale == null) continue;
            if (overrideLocale == locale)
                lines.Add(new LanguageLine { Source = entry, Text = Flatten(entry.Parsed) });
        }
        catalog.RemoveAll(entry => DialogueOverridesSync.LocaleOf(entry.File) != null);

        if (locale == DialogueLocalization.SourceLocale)
        {
            foreach (var entry in catalog)
                lines.Add(new LanguageLine { Source = entry, Text = Flatten(entry.Parsed) });
            return lines;
        }

        var collection = LocalizationEditorSettings.GetStringTableCollection(DialogueLocalization.TableName);
        var table = collection != null ? collection.GetTable(new LocaleIdentifier(locale)) as StringTable : null;
        if (!table)
        {
            problems.Add($"Table '{DialogueLocalization.TableName}' has no '{locale}' locale.");
            return lines;
        }

        foreach (var entry in catalog)
        {
            var translation = table.GetEntry(entry.Id);
            if (translation == null || string.IsNullOrEmpty(translation.Value)) continue;

            try
            {
                lines.Add(new LanguageLine { Source = entry, Text = Flatten(Parser.ParseText(translation.Value, entry.Id)) });
            }
            catch (System.Exception e) when (e is ParseError || e is LexError)
            {
                problems.Add($"[{locale}] @{entry.Id} doesn't parse: {e.Message}");
            }
        }

        return lines;
    }

    public static string Flatten(InterpolatedStringExpr text)
    {
        var sb = new StringBuilder();
        Append(text, sb);
        return sb.ToString();
    }

    private static void Append(object part, StringBuilder sb)
    {
        switch (part)
        {
            case string s:
                sb.Append(s);
                break;
            case InterpolatedStringExpr e:
                foreach (object inner in e.Parts)
                    Append(inner, sb);
                break;
            case MarkExpr e:
                sb.Append(DialogueMarkup.Open(e));
                Append(e.Content, sb);
                sb.Append(DialogueMarkup.Close(e));
                break;
            case AlternativesExpr e:
                for (int i = 0; i < e.Options.Count; i++)
                {
                    if (i > 0) sb.Append(" / ");
                    Append(e.Options[i], sb);
                }
                break;
            case ConditionalExpr e:
                Append(e.WhenTrue, sb);
                sb.Append(" / ");
                Append(e.WhenFalse, sb);
                break;
            case LiteralExpr { Value: string s }:
                sb.Append(s);
                break;
            case InlineTagExpr:
                break;
            default:
                sb.Append(" … ");
                break;
        }
    }
}
