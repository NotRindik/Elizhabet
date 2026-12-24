using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace WorldMapEditor
{
    public class ThemeFactory
    {
        const string EventFolder = "Assets/Resources/Audio/SFX/_EventInst/";
        const string MixerPath = "Assets/AudioChannels/Main.mixer";

        public static readonly ThemeFactory Music = new("Music", "Assets/Resources/Audio/Music", "Music", TimeScaleReaction.Ignore);
        public static readonly ThemeFactory Ambience = new("Ambience", "Assets/Resources/Audio/SFX/Environment", "World", TimeScaleReaction.Default);

        public string Name { get; }
        readonly string clipFolder;
        readonly string mixerGroup;
        readonly TimeScaleReaction reaction;

        ThemeFactory(string name, string clipFolder, string mixerGroup, TimeScaleReaction reaction)
        {
            Name = name;
            this.clipFolder = clipFolder;
            this.mixerGroup = mixerGroup;
            this.reaction = reaction;
        }

        public AudioClip[] Clips()
        {
            return AssetDatabase.FindAssets("t:AudioClip", new[] { clipFolder }).Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<AudioClip>).Where(c => c != null).ToArray();
        }

        public EventSound FromClip(AudioClip clip)
        {
            var folder = EventFolder + Name;
            var path = folder + "/" + clip.name + ".asset";
            var sound = AssetDatabase.LoadAssetAtPath<EventSound>(path);
            if(sound != null) return sound;

            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            var track = new EventTrack { name = Name };
            track.instruments.Add(new SingleInstrument { clip = clip, length = clip.length, loop = true, playToEnd = true });
            var sheet = new EventSheet { loop = true, loopStart = 0, loopEnd = clip.length };
            sheet.tracks.Add(track);
            sound = ScriptableObject.CreateInstance<EventSound>();
            sound.sheets.Add(sheet);
            sound.timeScale = reaction;
            var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            if(mixer != null) sound.output = mixer.FindMatchingGroups(mixerGroup).FirstOrDefault();
            AssetDatabase.CreateAsset(sound, path);
            return sound;
        }
    }
}
