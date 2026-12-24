using System;
using System.Collections.Generic;
using System.Linq;

public struct DevSuggestion
{
    public string Value;
    public string Note;
    public int MatchStart;
    public int MatchLength;
}

public class DevLine
{
    private struct Token
    {
        public string Text;
        public int Start;
        public int End;
    }

    private readonly DevCommandRegistry _registry;
    private readonly List<Token> _tokens = new();
    private readonly List<string> _resolved = new();
    private readonly int _active;
    private int _nestedStart = -1;

    public string Text { get; }
    public DevCommand Command { get; }
    public object[] Values { get; }
    public int ActiveParameter { get; private set; } = -1;
    public string Error { get; private set; }
    public bool ErrorIsVisible { get; private set; }
    public List<DevSuggestion> Suggestions { get; } = new();
    private int ReplaceStart { get; }
    private int ReplaceEnd { get; }
    public DevLine Nested { get; private set; }
    public DevLine Deepest => Nested != null ? Nested.Deepest : this;

    public DevLine(DevCommandRegistry registry, string text, int caret = -1)
    {
        _registry = registry;
        Text = text ?? "";
        Split();

        int active = _active = caret < 0 ? -1 : ActiveToken(caret);
        if (active >= 0)
        {
            bool exists = active < _tokens.Count && _tokens[active].Start <= caret;
            ReplaceStart = exists ? _tokens[active].Start : caret;
            ReplaceEnd = exists ? _tokens[active].End : caret;
        }
        string typed = active >= 0 ? Text.Substring(ReplaceStart, caret - ReplaceStart).Trim('"') : "";

        if (active == 0)
            Suggest(registry.Commands.Select(c => c.Name), typed, name => registry.Find(name).Help);

        if (_tokens.Count == 0)
            return;

        Command = registry.Find(_tokens[0].Text);
        if (Command == null)
        {
            Fail($"No command '{_tokens[0].Text}'", active != 0 || Suggestions.Count == 0);
            return;
        }

        ActiveParameter = active > 0 && Command.Parameters.Count > 0 ? active - 1 : -1;
        Values = new object[Command.Parameters.Count];
        Parse(active, typed, caret);
    }

    private string Insert(DevSuggestion suggestion, out int caret)
    {
        string value = suggestion.Value.Contains(' ') ? $"\"{suggestion.Value}\"" : suggestion.Value;
        string tail = Text.Substring(ReplaceEnd);
        bool more = _active == 0
            ? _registry.Find(suggestion.Value)?.Parameters.Count > 0
            : ActiveParameter >= 0 && ActiveParameter < Command.Parameters.Count - 1;
        string head = Text.Substring(0, ReplaceStart) + value;
        if (more && tail.Length == 0) tail = " ";
        caret = head.Length + (more ? 1 : 0);
        return head + tail;
    }

    private void Parse(int active, string typed, int caret)
    {
        for (int i = 0; i < Command.Parameters.Count; i++)
        {
            var parameter = Command.Parameters[i];
            bool isActive = active == i + 1;
            var context = new DevArgContext(_registry, _resolved);

            if (parameter.IsCommandLine)
            {
                ParseNested(i, caret);
                return;
            }

            if (isActive)
                Suggest(parameter.Values(context), typed, null);

            if (i + 1 >= _tokens.Count)
            {
                Values[i] = parameter.Default;
                if (!parameter.Optional)
                {
                    Fail($"Missing {parameter.Usage}", false);
                    return;
                }
                continue;
            }

            if (!parameter.TryParse(_tokens[i + 1].Text, context, out Values[i], out string resolved, out string error))
                Fail(error, !isActive || Suggestions.Count == 0);
            _resolved.Add(resolved);
        }

        if (_tokens.Count - 1 > Command.Parameters.Count)
            Fail($"Too many arguments: '{_tokens[Command.Parameters.Count + 1].Text}'", true);
    }

    private void ParseNested(int index, int caret)
    {
        bool exists = index + 1 < _tokens.Count;
        int start = exists ? _tokens[index + 1].Start : Text.Length;
        if (!exists && !Command.Parameters[index].Optional)
            Fail($"Missing {Command.Parameters[index].Usage}", false);

        Nested = new DevLine(_registry, Text.Substring(start), caret < start ? -1 : caret - start);
        Values[index] = Nested.Text;
        if (exists && Nested.Error != null)
            Fail(Nested.Error, Nested.ErrorIsVisible);
        if (caret < start || ActiveParameter < index)
            return;

        _nestedStart = start;
        Suggestions.Clear();
        Suggestions.AddRange(Nested.Suggestions);
    }

    public string Complete(DevSuggestion suggestion, out int caret)
    {
        if (_nestedStart < 0)
            return Insert(suggestion, out caret);
        string inner = Nested.Complete(suggestion, out caret);
        caret += _nestedStart;
        return Text.Substring(0, _nestedStart) + inner;
    }

    private void Fail(string error, bool visible)
    {
        if (Error == null)
            Error = error;
        ErrorIsVisible |= visible;
    }

    private void Suggest(IEnumerable<string> values, string typed, Func<string, string> note)
    {
        var found = new List<(DevSuggestion suggestion, int score)>();
        foreach (var value in values)
        {
            int score = DevMatch.Score(value, typed, out int index);
            if (score < 0) continue;
            found.Add((new DevSuggestion
            {
                Value = value,
                Note = note?.Invoke(value),
                MatchStart = index,
                MatchLength = index < 0 ? 0 : typed.Length
            }, score));
        }
        Suggestions.AddRange(found.OrderByDescending(f => f.score).Select(f => f.suggestion));
    }

    private int ActiveToken(int caret)
    {
        for (int i = 0; i < _tokens.Count; i++)
            if (caret <= _tokens[i].End)
                return i;
        return _tokens.Count;
    }

    private void Split()
    {
        int at = 0;
        while (at < Text.Length)
        {
            if (char.IsWhiteSpace(Text[at]))
            {
                at++;
                continue;
            }

            int start = at;
            bool quoted = Text[at] == '"';
            if (quoted) at++;
            int from = at;
            while (at < Text.Length && (quoted ? Text[at] != '"' : !char.IsWhiteSpace(Text[at])))
                at++;
            string text = Text.Substring(from, at - from);
            if (quoted && at < Text.Length) at++;
            _tokens.Add(new Token { Text = text, Start = start, End = at });
        }
    }
}
