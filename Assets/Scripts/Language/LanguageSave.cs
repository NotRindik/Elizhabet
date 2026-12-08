using UnityEngine;

public class LanguageSave : JsonSaveModule
{
    public override string Key => "Language";

    private static LanguageService Language
    {
        get
        {
            var service = App.Instance ? App.Instance.GetService<DialogueService>() : null;
            var language = service ? service.Language : null;
            if (!language) Debug.LogWarning("[Language] LanguageService not found, vocabulary is not saved or loaded.");
            return language;
        }
    }

    public override SaveFile Capture()
    {
        var language = Language;
        return ToFile(language ? language.CaptureState() : new LanguageVocabulary());
    }

    public override void Load(string path)
    {
        var state = DeserializeOrDefault<LanguageVocabulary>(path);
        var language = Language;
        if (language) language.RestoreState(state);
    }

    public override void ClearData()
    {
        var language = Language;
        if (language) language.RestoreState(new LanguageVocabulary());
    }
}
