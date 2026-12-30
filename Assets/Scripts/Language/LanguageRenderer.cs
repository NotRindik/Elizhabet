using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using DIALOGUE.Lang;
using TMPro;

public class LanguageWord
{
    public int Id;
    public string Text;
    public string Concept;
    public string Word;
    public string Locale;
    public string Runes;
    public bool Plain;
    public bool Ignored;
    public bool StartedHidden;
    public bool Revealed;

    public string LinkId => $"w{Id}";
    public string WordKey => string.IsNullOrEmpty(Word) ? ConceptMatcher.Normalize(Text) : Word;
    public bool HasLetters
    {
        get
        {
            foreach (char c in Text)
                if (char.IsLetter(c)) return true;
            return false;
        }
    }
}

public class LanguageLine
{
    public readonly List<object> Pieces = new();

    public IEnumerable<LanguageWord> Words
    {
        get
        {
            foreach (object piece in Pieces)
                if (piece is LanguageWord word) yield return word;
        }
    }
}

public static class LanguageRenderer
{
    private static readonly Dictionary<char, string> Latin = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "g", ['д'] = "d", ['е'] = "e", ['ё'] = "yo",
        ['ж'] = "zh", ['з'] = "z", ['и'] = "i", ['й'] = "y", ['к'] = "k", ['л'] = "l", ['м'] = "m",
        ['н'] = "n", ['о'] = "o", ['п'] = "p", ['р'] = "r", ['с'] = "s", ['т'] = "t", ['у'] = "u",
        ['ф'] = "f", ['х'] = "kh", ['ц'] = "ts", ['ч'] = "ch", ['ш'] = "sh", ['щ'] = "shch", ['ъ'] = "",
        ['ы'] = "y", ['ь'] = "", ['э'] = "e", ['ю'] = "yu", ['я'] = "ya"
    };

    public static LanguageLine Analyze(string marked, ConceptMatcher matcher, Func<string, LanguageConcept> findConcept, ref int nextId)
    {
        var line = new LanguageLine();
        if (string.IsNullOrEmpty(marked)) return line;

        int pos = 0;
        foreach (var token in matcher.Match(marked))
        {
            if (token.Start > pos)
                line.Pieces.Add(DialogueMarkup.Strip(marked.Substring(pos, token.Start - pos)));

            var concept = token.Concept != null ? findConcept(token.Concept) : null;
            line.Pieces.Add(new LanguageWord
            {
                Id = nextId++,
                Text = token.Text,
                Concept = token.Concept,
                Word = token.Word,
                Runes = RunesFor(concept, token.Text),
                Plain = token.Plain,
                Ignored = token.Ignored
            });
            pos = token.End;
        }

        if (pos < marked.Length)
            line.Pieces.Add(DialogueMarkup.Strip(marked.Substring(pos)));

        return line;
    }

    public static string Compose(LanguageLine line, Func<LanguageWord, bool> readable, TMP_Text measure, string runesOpen, string runesClose)
    {
        var sb = new StringBuilder();
        foreach (object piece in line.Pieces)
        {
            if (piece is string text)
            {
                sb.Append(text);
                continue;
            }

            var word = (LanguageWord)piece;
            bool showText = readable(word);
            string runes = runesOpen + word.Runes + runesClose;

            sb.Append("<link=\"").Append(word.LinkId).Append("\">");
            sb.Append(showText ? word.Text : runes);
            sb.Append("</link>");

            if (word.StartedHidden && measure)
            {
                float textWidth = measure.GetPreferredValues(word.Text).x;
                float runesWidth = measure.GetPreferredValues(runes).x;
                float pad = showText ? runesWidth - textWidth : textWidth - runesWidth;
                if (pad > 0.01f)
                    sb.Append("<space=").Append(pad.ToString("0.##", CultureInfo.InvariantCulture)).Append('>');
            }
        }
        return sb.ToString();
    }

    private static string RunesFor(LanguageConcept concept, string text)
    {
        if (concept is { IsSound: true }) return Transliterate(text, true);
        return concept != null && !string.IsNullOrEmpty(concept.runes) ? concept.runes.ToUpperInvariant() : Transliterate(text);
    }

    public static string Transliterate(string word, bool sound = false)
    {
        var sb = new StringBuilder();
        foreach (char raw in word.ToLowerInvariant())
        {
            if (sound && raw == 'х') sb.Append('h');
            else if (Latin.TryGetValue(raw, out string latin)) sb.Append(latin);
            else if (raw >= 'a' && raw <= 'z') sb.Append(raw);
        }
        return sb.ToString().ToUpperInvariant();
    }
}
