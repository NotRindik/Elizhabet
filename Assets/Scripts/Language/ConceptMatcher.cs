using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DIALOGUE.Lang;

public struct ConceptToken
{
    public int Start;
    public int End;
    public string Text;
    public string Concept;
    public string Word;
    public string[] Candidates;
    public bool Plain;
    public bool Forced;
    public bool Ignored;

    public bool Ambiguous => Concept == null && Candidates != null && Candidates.Length > 1;
    public bool Unknown => Concept == null && Candidates == null && !Ignored;
}

public class ConceptMatcher
{
    private const string PlainOpen = DialogueMarkup.PlainOpen;
    private const string PlainClose = DialogueMarkup.PlainClose;
    private const string WordOpen = DialogueMarkup.WordOpenPrefix;
    private const string WordClose = DialogueMarkup.WordClose;

    private readonly Dictionary<string, List<WordEntry>> _forms = new();
    private readonly HashSet<string> _ignored = new();
    private readonly List<(Regex regex, WordPattern pattern)> _patterns = new();
    private int _longest = 1;

    private struct Word
    {
        public int Start;
        public int End;
        public string Key;
        public bool Plain;
        public int Group;
        public string Forced;
        public bool JoinsPrevious;
    }

    public ConceptMatcher(WordFormTableSO table)
    {
        if (!table) return;

        foreach (var entry in table.words)
        {
            if (entry == null || string.IsNullOrEmpty(entry.concept)) continue;

            foreach (string form in entry.AllForms())
            {
                string key = NormalizePhrase(form);
                if (key.Length == 0) continue;

                if (!_forms.TryGetValue(key, out var entries))
                    _forms[key] = entries = new List<WordEntry>();
                if (!entries.Contains(entry))
                    entries.Add(entry);

                _longest = System.Math.Max(_longest, key.Split(' ').Length);
            }
        }

        foreach (string word in table.ignored)
        {
            string key = NormalizePhrase(word);
            if (key.Length > 0) _ignored.Add(key);
        }

        foreach (var pattern in table.patterns)
            if (pattern != null && !string.IsNullOrEmpty(pattern.concept) && pattern.TryCompile(out var regex))
                _patterns.Add((regex, pattern));
    }

    public static string Normalize(string word) =>
        string.IsNullOrEmpty(word) ? string.Empty : word.ToLowerInvariant().Replace('ё', 'е');

    public static string NormalizePhrase(string phrase)
    {
        if (string.IsNullOrEmpty(phrase)) return string.Empty;

        var sb = new StringBuilder();
        foreach (string part in phrase.Split(new[] { ' ', '\t', '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries))
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(Normalize(part));
        }
        return sb.ToString();
    }

    public List<ConceptToken> Match(string text)
    {
        var tokens = new List<ConceptToken>();
        if (string.IsNullOrEmpty(text)) return tokens;

        var words = Split(text);
        int i = 0;
        while (i < words.Count)
        {
            var word = words[i];
            if (word.Forced != null)
            {
                int last = i;
                while (last + 1 < words.Count && words[last + 1].Group == word.Group)
                    last++;

                var forcedToken = Make(text, words, i, last, word.Forced, null, true, false);
                if (_forms.TryGetValue(Key(words, i, last - i + 1), out var forcedEntries))
                    forcedToken.Word = forcedEntries.Find(e => e.concept == word.Forced)?.word;
                tokens.Add(forcedToken);
                i = last + 1;
                continue;
            }

            int span = 1;
            List<WordEntry> found = null;
            bool ignored = false;
            for (int n = System.Math.Min(_longest, CanJoin(words, i)); n >= 1; n--)
            {
                string key = Key(words, i, n);
                if (_forms.TryGetValue(key, out found))
                {
                    span = n;
                    break;
                }

                if (n == 1)
                    ignored = _ignored.Contains(key);
            }

            var concepts = found?.Select(e => e.concept).Distinct().ToArray();
            string concept = concepts is { Length: 1 } ? concepts[0] : null;
            string[] candidates = concepts is { Length: > 1 } ? concepts : null;
            var token = Make(text, words, i, i + span - 1, concept, candidates, false, ignored);
            if (concept != null) token.Word = found[0].word;
            else if (found == null && !ignored && FindPattern(word.Key) is { } pattern)
            {
                token.Concept = pattern.concept;
                token.Word = pattern.word;
            }
            tokens.Add(token);
            i += span;
        }

        return tokens;
    }

    private WordPattern FindPattern(string key)
    {
        foreach (var (regex, pattern) in _patterns)
            if (regex.IsMatch(key)) return pattern;
        return null;
    }

    private static ConceptToken Make(string text, List<Word> words, int first, int last, string concept, string[] candidates, bool forced, bool ignored)
    {
        bool plain = true;
        for (int k = first; k <= last; k++)
            plain &= words[k].Plain;

        return new ConceptToken
        {
            Start = words[first].Start,
            End = words[last].End,
            Text = StripTags(text.Substring(words[first].Start, words[last].End - words[first].Start)),
            Concept = concept,
            Candidates = candidates,
            Plain = plain,
            Forced = forced,
            Ignored = ignored
        };
    }

    private static int CanJoin(List<Word> words, int start)
    {
        int count = 1;
        while (start + count < words.Count && words[start + count].JoinsPrevious && words[start + count].Forced == null)
            count++;
        return count;
    }

    private static string Key(List<Word> words, int start, int count)
    {
        if (count == 1) return words[start].Key;

        var sb = new StringBuilder();
        for (int k = start; k < start + count; k++)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(words[k].Key);
        }
        return sb.ToString();
    }

    private static List<Word> Split(string text)
    {
        var words = new List<Word>();
        int plainDepth = 0;
        string forced = null;
        int group = 0;
        bool gapClean = false;
        int i = 0;

        while (i < text.Length)
        {
            char c = text[i];

            if (c == '<')
            {
                int close = text.IndexOf('>', i);
                if (close > i)
                {
                    string tag = text.Substring(i, close - i + 1);
                    if (tag == PlainOpen) plainDepth++;
                    else if (tag == PlainClose) plainDepth = System.Math.Max(0, plainDepth - 1);
                    else if (tag.StartsWith(WordOpen))
                    {
                        forced = tag.Substring(WordOpen.Length, tag.Length - WordOpen.Length - 1);
                        group++;
                        gapClean = false;
                    }
                    else if (tag == WordClose)
                    {
                        forced = null;
                        gapClean = false;
                    }
                    i = close + 1;
                    continue;
                }
            }

            if (!IsWordChar(c))
            {
                if (!char.IsWhiteSpace(c)) gapClean = false;
                i++;
                continue;
            }

            int start = i;
            while (i < text.Length && (IsWordChar(text[i]) || IsInnerJoiner(text, i)))
                i++;

            words.Add(new Word
            {
                Start = start,
                End = i,
                Key = Normalize(text.Substring(start, i - start)),
                Plain = plainDepth > 0,
                Group = forced != null ? group : 0,
                Forced = forced,
                JoinsPrevious = gapClean && words.Count > 0
            });
            gapClean = true;
        }

        return words;
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c);

    private static bool IsInnerJoiner(string text, int i)
    {
        char c = text[i];
        if (c != '-' && c != '\'' && c != '’') return false;
        return i > 0 && i + 1 < text.Length && char.IsLetter(text[i - 1]) && char.IsLetter(text[i + 1]);
    }

    private static string StripTags(string text)
    {
        if (text.IndexOf('<') < 0) return text;

        var sb = new StringBuilder();
        int depth = 0;
        foreach (char c in text)
        {
            if (c == '<') depth++;
            else if (c == '>' && depth > 0) depth--;
            else if (depth == 0) sb.Append(c);
        }
        return sb.ToString();
    }
}
