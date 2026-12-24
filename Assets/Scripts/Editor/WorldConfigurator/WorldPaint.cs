using System.Collections.Generic;
using UnityEngine;

namespace WorldMapEditor
{
    public enum PaintMode { None, Groups, Music, Ambience, Reverb, Look, Status, Problems }

    public class WorldPaint
    {
        static readonly Color empty = new(0.42f, 0.42f, 0.46f);
        static readonly Color missing = new(0.8f, 0.3f, 0.26f);
        static readonly Color fine = new(0.35f, 0.68f, 0.42f);
        static readonly Color draft = new(0.85f, 0.62f, 0.3f);
        static readonly Color art = new(0.4f, 0.55f, 0.9f);

        readonly WorldModel model;
        readonly List<(string name, Color color)> legend = new();
        readonly Dictionary<WorldMap.Level, Color> colors = new();

        public IReadOnlyList<(string name, Color color)> Legend => legend;

        public WorldPaint(WorldModel model)
        {
            this.model = model;
        }

        public bool TryGet(WorldMap.Level level, out Color color)
        {
            return colors.TryGetValue(level, out color);
        }

        public void Refresh(PaintMode mode)
        {
            legend.Clear();
            colors.Clear();
            if(mode == PaintMode.None) return;
            foreach(var level in model.Map.levels)
            {
                var entry = Entry(level, mode);
                if(!legend.Contains(entry)) legend.Add(entry);
                colors[level] = entry.color;
            }
        }

        (string name, Color color) Entry(WorldMap.Level level, PaintMode mode)
        {
            var handle = level.handle;
            return mode switch
            {
                PaintMode.Groups => handle.group != null ? (handle.group.name, handle.group.color) : ("No group", empty),
                PaintMode.Music => Theme(handle.music, handle.Music, "No music"),
                PaintMode.Ambience => Theme(handle.ambience, handle.Ambience, "No ambience"),
                PaintMode.Reverb => Named(handle.reverb, handle.Reverb != null && handle.Reverb.preset != AudioReverbPreset.Off ? handle.Reverb.preset.ToString() : null, "No reverb"),
                PaintMode.Look => Named(handle.look, handle.Look != null && handle.Look.profile != null ? handle.Look.profile.name : null, "No look"),
                PaintMode.Status => (level.status == WorldMap.LevelStatus.None ? "No status" : level.status.ToString(), StatusColor(level.status)),
                _ => model.HasProblem(level, null) ? ("Problems", missing) : ("Fine", fine)
            };
        }

        public static Color StatusColor(WorldMap.LevelStatus status)
        {
            return status switch
            {
                WorldMap.LevelStatus.Draft => draft,
                WorldMap.LevelStatus.Art => art,
                WorldMap.LevelStatus.Done => fine,
                _ => empty
            };
        }

        (string name, Color color) Theme(LocationTheme own, LocationTheme resolved, string none)
        {
            return Named(own, resolved != null && resolved.sound != null ? resolved.sound.name : null, none);
        }

        (string name, Color color) Named(LocationSetting own, string value, string none)
        {
            if(own.mode == LocationThemeMode.None) return (none + " on purpose", empty);
            if(value == null) return ("Not set", missing);
            var known = legend.FindIndex(e => e.name == value);
            return known >= 0 ? legend[known] : (value, Color.HSVToRGB(Mathf.Repeat(0.3f + legend.Count * 0.618f, 1), 0.55f, 0.85f));
        }
    }
}
