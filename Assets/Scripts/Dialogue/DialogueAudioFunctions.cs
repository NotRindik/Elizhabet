using System;
using System.Globalization;
using System.IO;
using DIALOGUE;
using UnityEngine;

public static class DialogueAudioFunctions
{
    private const string SfxRoot = "Audio/SFX/";
    private const string MusicRoot = "Audio/Music/";

    public static void Register(DialogueSystem system)
    {
        system.RegisterValueFunction("PlaySfx", args =>
        {
            var audio = AudioManager.instance;
            if (audio) audio.PlayEventOrClip(SfxRoot + Text(args, 0), new AudioParams(null, Number(args, 1, 1f), Number(args, 2, 1f), Flag(args, 3)));
            return null;
        });
        system.RegisterValueFunction("StopSfx", args =>
        {
            var audio = AudioManager.instance;
            if (!audio) return null;
            if (args == null || args.Length == 0) audio.StopAllSFX();
            else audio.StopSoundEffect(Path.GetFileName(Text(args, 0)));
            return null;
        });
        system.RegisterValueFunction("PlayMusic", args =>
        {
            var audio = AudioManager.instance;
            if (audio) audio.PlayTrack(MusicRoot + Text(args, 0), (int)Number(args, 1, 0f), true, 0f, Number(args, 2, 1f));
            return null;
        });
        system.RegisterValueFunction("StopMusic", args =>
        {
            var audio = AudioManager.instance;
            if (!audio) return null;
            object target = args != null && args.Length > 0 ? args[0] : null;
            if (target is string name) audio.StopTrack(Path.GetFileName(name));
            else audio.StopTrack(target == null ? 0 : Convert.ToInt32(target, CultureInfo.InvariantCulture));
            return null;
        });
    }

    private static string Text(object[] args, int index) =>
        args != null && index < args.Length && args[index] != null ? args[index].ToString() : string.Empty;

    private static float Number(object[] args, int index, float fallback) =>
        args != null && index < args.Length && args[index] != null
            ? Convert.ToSingle(args[index], CultureInfo.InvariantCulture)
            : fallback;

    private static bool Flag(object[] args, int index) =>
        args != null && index < args.Length && args[index] is bool value && value;
}
