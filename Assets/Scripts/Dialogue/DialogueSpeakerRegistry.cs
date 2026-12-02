using System;
using System.Collections.Generic;

public class DialogueSpeakerRegistry : IDisposable
{
    private readonly Dictionary<string, DialogueSpeaker> _speakers = new(StringComparer.OrdinalIgnoreCase);

    public DialogueSpeaker Player { get; private set; }

    public void Register(DialogueSpeaker speaker)
    {
        Add(speaker.CharacterName, speaker);
        Add(speaker.Character.alias, speaker);

        if (speaker.IsPlayer)
        {
            Player = speaker;
            DIALOGUE.TagManager.RegisterTag("player", () => Player ? Player.CharacterName : string.Empty);
        }
    }

    public void Unregister(DialogueSpeaker speaker)
    {
        Remove(speaker.CharacterName, speaker);
        Remove(speaker.Character.alias, speaker);

        if (Player == speaker)
        {
            Player = null;
            DIALOGUE.TagManager.UnregisterTag("player");
        }
    }

    public bool TryGet(string name, out DialogueSpeaker speaker)
    {
        speaker = null;
        return !string.IsNullOrEmpty(name) && _speakers.TryGetValue(name, out speaker) && speaker;
    }

    public void Dispose()
    {
        _speakers.Clear();
        if (Player) DIALOGUE.TagManager.UnregisterTag("player");
        Player = null;
    }

    private void Add(string key, DialogueSpeaker speaker)
    {
        if (!string.IsNullOrEmpty(key))
            _speakers[key] = speaker;
    }

    private void Remove(string key, DialogueSpeaker speaker)
    {
        if (!string.IsNullOrEmpty(key) && _speakers.TryGetValue(key, out var s) && s == speaker)
            _speakers.Remove(key);
    }
}
