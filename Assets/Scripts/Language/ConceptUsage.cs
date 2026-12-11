using System;
using System.Collections.Generic;
using System.Text;
using CHARACTERS;
using DIALOGUE.Lang;
using UnityEngine;

public class ConceptUsage
{
    private const string DialoguesFolder = "Dialogues";
    private const string CharactersFolder = "SO/Characters";
    private const string NarratorName = "narrator";

    private readonly LanguageService _language;
    private readonly string _locale;
    private readonly CharacterSO[] _characters;
    private readonly HashSet<string> _used = new();

    private ConceptUsage(LanguageService language, string locale)
    {
        _language = language;
        _locale = locale;
        _characters = Resources.LoadAll<CharacterSO>(CharactersFolder);
    }

    public static HashSet<string> Collect(LanguageService language, string locale)
    {
        var usage = new ConceptUsage(language, locale);
        usage.CollectAll();
        return usage._used;
    }

    private void CollectAll()
    {
        var files = Resources.LoadAll<TextAsset>(DialoguesFolder);
        var overrides = new Dictionary<string, TextAsset>();
        foreach (var file in files)
            if (DialogueLocalization.OverrideLocale(file.name) == _locale)
                overrides[file.name.Substring(0, file.name.LastIndexOf('.'))] = file;

        foreach (var file in files)
        {
            if (DialogueLocalization.OverrideLocale(file.name) != null) continue;
            if (overrides.TryGetValue(file.name, out var replacement)) CollectFile(replacement, true);
            else CollectFile(file, false);
        }
    }

    private void CollectFile(TextAsset file, bool isOverride)
    {
        var statements = Parse(file.text.Replace("\r\n", "\n"), file.name);
        if (statements == null) return;
        string speaker = null;
        Walk(statements, isOverride, ref speaker);
    }

    private static List<Stmt> Parse(string text, string name)
    {
        try { return Parser.ParseSource(text, name); }
        catch (Exception) { }
        try { return Parser.ParseImportFile(text, name); }
        catch (Exception) { return null; }
    }

    private void Walk(List<Stmt> block, bool isOverride, ref string speaker)
    {
        if (block == null) return;

        foreach (var stmt in block)
        {
            switch (stmt)
            {
                case DialogueStmt line:
                    if (!string.IsNullOrEmpty(line.Speaker)) speaker = line.Speaker;
                    AddLine(line.Tags, line.Text, speaker, isOverride);
                    break;
                case ChoiceStmt choice:
                    foreach (var option in choice.Options)
                        Walk(option.Block, isOverride, ref speaker);
                    break;
                case IfStmt branch:
                    Walk(branch.ThenBlock, isOverride, ref speaker);
                    Walk(branch.ElseBlock, isOverride, ref speaker);
                    break;
                case WhileStmt loop:
                    Walk(loop.Body, isOverride, ref speaker);
                    break;
                case FuncDeclStmt func:
                    Walk(func.Body, isOverride, ref speaker);
                    break;
                case RandomStmt random:
                    foreach (var option in random.Options)
                        Walk(option.Block, isOverride, ref speaker);
                    break;
            }
        }
    }

    private void AddLine(LineTags tags, InterpolatedStringExpr text, string speaker, bool isOverride)
    {
        if (text == null || (tags != null && tags.Has("plain")) || !IsGalactic(speaker)) return;

        string lineLocale = isOverride ? _locale : DialogueLocalization.SourceLocale;
        string raw = Flatten(text);

        if (!isOverride && tags?.Id != null)
        {
            string translation = DialogueLocalization.Translation(tags.Id, _locale);
            if (translation != null)
            {
                try
                {
                    raw = Flatten(Parser.ParseText(translation, tags.Id));
                    lineLocale = _locale;
                }
                catch (Exception) { }
            }
        }

        foreach (var token in _language.MatcherFor(lineLocale).Match(raw))
            if (!token.Plain && token.Concept != null) _used.Add(token.Concept);
    }

    private bool IsGalactic(string speaker)
    {
        string name = string.IsNullOrEmpty(speaker) ? NarratorName : speaker;
        foreach (var character in _characters)
            if (character && character.Matches(name))
                return character.language == CharacterLanguage.Galactic;
        return false;
    }

    private static string Flatten(InterpolatedStringExpr text)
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
                foreach (object inner in e.Parts) Append(inner, sb);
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
