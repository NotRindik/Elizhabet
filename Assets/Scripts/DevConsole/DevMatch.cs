using System;
using System.Collections.Generic;
using System.Linq;

public static class DevMatch
{
    private const string Cyrillic = "йцукенгшщзхъфывапролджэячсмитьбюё";
    private const string Latin = "qwertyuiop[]asdfghjkl;'zxcvbnm,.`";
    private const int SubstringScore = 400;

    public static string ToLatin(string text)
    {
        if (string.IsNullOrEmpty(text) || !text.Any(c => Cyrillic.IndexOf(char.ToLowerInvariant(c)) >= 0))
            return text;

        return new string(text.Select(c =>
        {
            int index = Cyrillic.IndexOf(char.ToLowerInvariant(c));
            if (index < 0) return c;
            return char.IsUpper(c) ? char.ToUpperInvariant(Latin[index]) : Latin[index];
        }).ToArray());
    }

    public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public static int Score(string candidate, string query, out int index)
    {
        index = -1;
        if (string.IsNullOrEmpty(query))
            return 0;

        int score = ScoreExact(candidate, query, out index);
        if (score >= 0)
            return score;

        string latin = ToLatin(query);
        return latin == query ? -1 : ScoreExact(candidate, latin, out index);
    }

    public static string Exact(IEnumerable<string> values, string text)
    {
        string latin = ToLatin(text);
        string other = null;
        foreach (var value in values)
        {
            if (Same(value, text)) return value;
            if (other == null && Same(value, latin)) other = value;
        }
        return other;
    }

    public static string Unique(IEnumerable<string> values, string text)
    {
        string found = null;
        foreach (var value in values)
        {
            if (Score(value, text, out _) < SubstringScore - value.Length) continue;
            if (found != null) return null;
            found = value;
        }
        return found;
    }

    private static int ScoreExact(string candidate, string query, out int index)
    {
        index = -1;
        for (int at = candidate.IndexOf(query, StringComparison.OrdinalIgnoreCase); at >= 0;
             at = at + 1 < candidate.Length ? candidate.IndexOf(query, at + 1, StringComparison.OrdinalIgnoreCase) : -1)
        {
            if (index < 0) index = at;
            if (!IsWordStart(candidate, at)) continue;
            index = at;
            break;
        }

        if (index == 0)
            return (candidate.Length == query.Length ? 1000 : 800) - candidate.Length;
        if (index > 0)
            return (IsWordStart(candidate, index) ? 600 : SubstringScore) - candidate.Length;

        return query.Length > 1 && IsSubsequence(candidate, query) ? 100 - candidate.Length : -1;
    }

    private static bool IsWordStart(string text, int index)
    {
        if (index == 0) return true;
        char previous = text[index - 1];
        return !char.IsLetterOrDigit(previous) || char.IsUpper(text[index]) && !char.IsUpper(previous);
    }

    private static bool IsSubsequence(string candidate, string query)
    {
        int at = 0;
        foreach (char c in candidate)
            if (at < query.Length && char.ToLowerInvariant(c) == char.ToLowerInvariant(query[at]))
                at++;
        return at == query.Length;
    }
}
