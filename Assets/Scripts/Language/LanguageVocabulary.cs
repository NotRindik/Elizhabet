using System;
using System.Collections.Generic;

[Serializable]
public class ConceptProgress
{
    public string concept;
    public float exposure;
    public bool known;
    public bool byPoint;
}

[Serializable]
public class WordProgress
{
    public string locale;
    public string word;
    public string concept;
    public float exposure;
    public bool known;
}

[Serializable]
public class LineViews
{
    public string line;
    public int views;
}

[Serializable]
public class LanguageVocabulary
{
    public int skillBonus;
    public int learningPoints;
    public int rewardedLevel;
    public List<ConceptProgress> concepts = new();
    public List<WordProgress> words = new();
    public List<LineViews> lines = new();

    public ConceptProgress Concept(string concept, bool create)
    {
        foreach (var progress in concepts)
            if (progress.concept == concept) return progress;
        if (!create) return null;

        var added = new ConceptProgress { concept = concept };
        concepts.Add(added);
        return added;
    }

    public WordProgress Word(string locale, string word, string concept, bool create)
    {
        foreach (var progress in words)
            if (progress.locale == locale && progress.word == word && progress.concept == concept) return progress;
        if (!create) return null;

        var added = new WordProgress { locale = locale, word = word, concept = concept };
        words.Add(added);
        return added;
    }

    public bool HasKnownWord(string locale, string concept)
    {
        foreach (var progress in words)
            if (progress.known && progress.locale == locale && progress.concept == concept) return true;
        return false;
    }

    public int CountView(string line)
    {
        foreach (var entry in lines)
            if (entry.line == line) return entry.views++;
        lines.Add(new LineViews { line = line, views = 1 });
        return 0;
    }
}
