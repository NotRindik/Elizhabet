using System;
using System.Collections.Generic;
using DIALOGUE;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

public class LanguageService : MonoBehaviour
{
    [SerializeField] private ConceptTableSO concepts;
    [SerializeField] private TMP_FontAsset runesFont;
    [SerializeField, Range(50f, 200f)] private float runesSize = 100f;

    [Header("Learning")]
    [SerializeField, Range(0.01f, 1f)] private float passiveGain = 0.12f;
    [SerializeField, Range(0.01f, 1f)] private float synonymGain = 0.6f;

    [Header("Levels")]
    [SerializeField, Min(1)] private int firstLevelSkill = 3;
    [SerializeField, Min(0)] private int levelSkillGrowth = 1;
    [SerializeField, Min(0)] private int itemTextLevel = 2;

    [SerializeField] private LanguageVocabulary vocabulary = new();

    private readonly Dictionary<string, ConceptMatcher> _matchers = new();
    private float _understood = 1f;
    private int _skill = -1;
    private HashSet<string> _used;
    private string _usedLocale;

    public event Action VocabularyChanged;

    public string RunesOpen => runesFont ? $"<font=\"{runesFont.name}\"><size={runesSize:0}%>" : string.Empty;
    public string RunesClose => runesFont ? "</size></font>" : string.Empty;
    public int LanguageSkill
    {
        get
        {
            if (_skill < 0) _skill = Mathf.Clamp(Mathf.RoundToInt(VocabularyShare() * 100f) + vocabulary.skillBonus, 0, 100);
            return _skill;
        }
    }
    public float Understood => _understood;
    public int LearningPoints => vocabulary.learningPoints;
    public int Level => LevelFor(LanguageSkill);
    public bool ReadsItemTexts => Level >= itemTextLevel;
    public int SkillForLevel(int level) => level <= 0 ? 0 : firstLevelSkill * level + levelSkillGrowth * level * (level - 1) / 2;
    public float LevelProgress
    {
        get
        {
            int level = Level, from = SkillForLevel(level), to = SkillForLevel(level + 1);
            return to > from ? Mathf.Clamp01((float)(LanguageSkill - from) / (to - from)) : 1f;
        }
    }

    private int LevelFor(int skill)
    {
        int level = 0;
        while (SkillForLevel(level + 1) <= skill && level < 100) level++;
        return level;
    }

    public ConceptMatcher MatcherFor(string locale)
    {
        locale ??= DialogueLocalization.SourceLocale;
        if (!_matchers.TryGetValue(locale, out var matcher))
            _matchers[locale] = matcher = concepts ? concepts.CreateMatcher(locale) : new ConceptMatcher(null);
        return matcher;
    }

    public void Init(DialogueSystem system)
    {
        if (runesFont) MaterialReferenceManager.AddFontAsset(runesFont);

        system.RegisterValueFunction("Teach", args =>
        {
            foreach (object arg in args) Teach(arg?.ToString());
            return null;
        });
        system.RegisterValueFunction("KnowsConcept", args => args.Length > 0 && KnowsConcept(args[0]?.ToString()));
        system.RegisterValueFunction("Understood", _ => (double)_understood);
        system.RegisterValueFunction("LanguageSkill", _ => (double)LanguageSkill);
        system.RegisterValueFunction("AddLearningPoints", args =>
        {
            AddLearningPoints(args.Length > 0 ? Convert.ToInt32(args[0]) : 1);
            return null;
        });
        system.RegisterValueFunction("LearningPoints", _ => (double)vocabulary.learningPoints);
        system.RegisterValueFunction("LanguageLevel", _ => (double)Level);
        system.RegisterValueFunction("AddLanguageSkill", args =>
        {
            AddLanguageSkill(args.Length > 0 ? Convert.ToInt32(args[0]) : 1);
            return null;
        });
    }

    public LanguageConcept FindConcept(string id) => concepts ? concepts.Find(id) : null;
    public IReadOnlyList<LanguageConcept> Concepts => concepts ? concepts.concepts : Array.Empty<LanguageConcept>();
    public ConceptProgress Progress(string id) => vocabulary.Concept(id, false);

    public string KnownWord(string concept, string locale)
    {
        string fallback = null;
        foreach (var word in vocabulary.words)
        {
            if (!word.known || word.concept != concept) continue;
            if (word.locale == locale) return word.word;
            fallback ??= word.word;
        }
        return fallback;
    }

    public bool KnowsConcept(string id)
    {
        var concept = FindConcept(id);
        if (concept == null) return false;
        if (KnownBySkill(concept)) return true;
        return vocabulary.Concept(id, false)?.known == true;
    }

    public bool KnowsWord(string concept, string word, string locale)
    {
        var found = FindConcept(concept);
        if (found == null) return false;
        if (KnownBySkill(found)) return true;
        if (vocabulary.Concept(concept, false)?.known != true) return false;
        return vocabulary.Word(locale, word, concept, false)?.known == true;
    }

    public bool IsReadable(LanguageWord word) =>
        word.Plain || word.Ignored || !word.HasLetters || (word.Concept != null && KnowsWord(word.Concept, word.WordKey, word.Locale));

    private bool KnownBySkill(LanguageConcept concept) =>
        concept.category == ConceptCategory.BySkill && LanguageSkill >= Math.Max(LanguageConcept.MinThreshold, concept.skillThreshold);

    private float VocabularyShare()
    {
        if (!concepts) return 0f;

        float total = 0f, known = 0f;
        foreach (var concept in concepts.concepts)
        {
            if (concept.category != ConceptCategory.Regular || !Counts(concept)) continue;
            total += concept.importance;
            var progress = vocabulary.Concept(concept.id, false);
            if (progress != null && progress.known && !progress.byPoint) known += concept.importance;
        }
        return total > 0f ? known / total : 0f;
    }

    public int UsedConceptCount => UsedConcepts().Count;

    private bool Counts(LanguageConcept concept)
    {
        var used = UsedConcepts();
        return used.Count == 0 || used.Contains(concept.id);
    }

    private HashSet<string> UsedConcepts()
    {
        string locale = DialogueLocalization.CurrentLocale;
        if (_used == null || _usedLocale != locale)
        {
            _used = ConceptUsage.Collect(this, locale);
            _usedLocale = locale;
        }
        return _used;
    }

    private void OnEnable()
    {
        if (LocalizationSettings.HasSettings) LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
    }

    private void OnDisable()
    {
        if (LocalizationSettings.HasSettings) LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    private void OnLocaleChanged(Locale locale)
    {
        _skill = -1;
        VocabularyChanged?.Invoke();
    }

    private void Changed()
    {
        _skill = -1;
        RewardLevels();
        VocabularyChanged?.Invoke();
    }

    private void RewardLevels()
    {
        int level = Level;
        if (level <= vocabulary.rewardedLevel) return;
        vocabulary.learningPoints += level - vocabulary.rewardedLevel;
        vocabulary.rewardedLevel = level;
    }

    public float BeginLineView(string line) => 1f / (1 + vocabulary.CountView(line));

    public void Expose(IEnumerable<LanguageWord> words, float falloff)
    {
        bool changed = false;
        foreach (var word in words)
            if (word.StartedHidden) changed |= Gain(word, passiveGain * falloff, synonymGain * falloff);
        if (changed) Changed();
    }

    public bool CanFocus(LanguageWord word) => word.Concept != null && FindConcept(word.Concept) != null && !IsReadable(word);

    public bool LearnWord(LanguageWord word)
    {
        if (vocabulary.learningPoints <= 0 || !CanFocus(word)) return false;

        vocabulary.learningPoints--;
        var concept = vocabulary.Concept(word.Concept, true);
        if (!concept.known) concept.byPoint = true;
        concept.known = true;
        concept.exposure = 1f;
        var progress = vocabulary.Word(word.Locale, word.WordKey, word.Concept, true);
        progress.known = true;
        progress.exposure = 1f;
        Changed();
        return true;
    }

    public void AddLearningPoints(int amount)
    {
        vocabulary.learningPoints = Mathf.Max(0, vocabulary.learningPoints + amount);
    }

    private bool Gain(LanguageWord word, float conceptGain, float wordGain)
    {
        if (word.Concept == null || FindConcept(word.Concept) == null) return false;

        var concept = vocabulary.Concept(word.Concept, true);
        var progress = vocabulary.Word(word.Locale, word.WordKey, word.Concept, true);
        if (progress.known) return false;

        if (concept.known)
        {
            if (!vocabulary.HasKnownWord(word.Locale, word.Concept)) progress.exposure = 1f;
            else progress.exposure += wordGain;
        }
        else
        {
            concept.exposure += conceptGain;
            progress.exposure = Mathf.Max(progress.exposure, concept.exposure);
            if (concept.exposure >= 1f)
            {
                concept.exposure = 1f;
                concept.known = true;
            }
        }

        if (!concept.known || progress.exposure < 1f) return false;

        progress.exposure = 1f;
        progress.known = true;
        return true;
    }

    public void ReportUnderstood(float value) => _understood = Mathf.Clamp01(value);

    public void Teach(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        if (FindConcept(id) == null)
        {
            Debug.LogWarning($"[Language] Teach: no concept '{id}' in the concept table.");
            return;
        }

        var concept = vocabulary.Concept(id, true);
        concept.known = true;
        concept.byPoint = false;
        concept.exposure = 1f;
        foreach (var word in vocabulary.words)
        {
            if (word.concept != id) continue;
            word.known = true;
            word.exposure = 1f;
        }

        Changed();
    }

    public void AddLanguageSkill(int amount)
    {
        if (amount == 0) return;
        vocabulary.skillBonus = Mathf.Clamp(vocabulary.skillBonus + amount, -100, 100);
        Changed();
    }

    public LanguageVocabulary CaptureState() => vocabulary;

    public void RestoreState(LanguageVocabulary state)
    {
        vocabulary = state ?? new LanguageVocabulary();
        _understood = 1f;
        Changed();
    }
}
