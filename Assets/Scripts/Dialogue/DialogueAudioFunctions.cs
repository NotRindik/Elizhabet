using System;
using System.Collections.Generic;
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
        var overrides = new Dictionary<int, IDisposable>();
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
            if (!audio) return null;
            int channel = (int)Number(args, 1, 0f);
            bool keepLocation = Flag(args, 3);
            if (keepLocation && overrides.TryGetValue(channel, out var previous)) previous.Dispose();
            var track = audio.PlayTrack(MusicRoot + Text(args, 0), channel, true, 0f, Number(args, 2, 1f));
            var location = LocationMusic.Instance;
            if (track == null || keepLocation || !location || overrides.ContainsKey(channel)) return null;
            overrides[channel] = location.Override(null, onReleased: () =>
            {
                overrides.Remove(channel);
                if (audio) audio.StopTrack(channel);
            });
            return null;
        });
        system.RegisterValueFunction("StopMusic", args =>
        {
            var audio = AudioManager.instance;
            if (!audio) return null;
            object target = args != null && args.Length > 0 ? args[0] : null;
            int channel = target is string name ? ChannelOf(audio, overrides.Keys, Path.GetFileName(name)) : target == null ? 0 : Convert.ToInt32(target, CultureInfo.InvariantCulture);
            if (overrides.TryGetValue(channel, out var active)) active.Dispose();
            else if (target is string track) audio.StopTrack(Path.GetFileName(track));
            else audio.StopTrack(channel);
            return null;
        });
    }

    private static int ChannelOf(AudioManager audio, IEnumerable<int> channels, string track)
    {
        foreach (int channel in channels)
        {
            var active = audio.TryGetChannel(channel)?.activeTrack;
            if (active != null && string.Equals(active.name, track, StringComparison.OrdinalIgnoreCase)) return channel;
        }
        return -1;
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
