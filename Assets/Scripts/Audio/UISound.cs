using Assets.Scripts;

public static class UISound
{
    public const string Hover = "Hover";
    public const string Click = "Click";
    public const string Back = "Back";
    public const string Toggle = "Toggle";
    public const string Slider = "Slider";
    public const string Open = "Open";
    public const string Close = "Close";
    public const string Error = "Error";
    public const string Notify = "Notify";

    public static EventInstance Play(string name)
    {
        if (AudioManager.instance == null)
            return default;
        return AudioManager.instance.PlayEvent($"{FileManager.Events}UI/{name}");
    }

    public static EventInstance Play(EventSound sound)
    {
        if (sound == null || AudioManager.instance == null)
            return default;
        return AudioManager.instance.PlayEvent(sound);
    }
}
