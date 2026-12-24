using System;
using System.Linq;
using AudioEvents;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorldMapEditor
{
    public class ThemeEditor : VisualElement
    {
        readonly WorldModel model;
        readonly UnityEngine.Object owner;
        readonly LocationTheme theme;
        readonly ThemeFactory factory;

        public ThemeEditor(WorldModel model, UnityEngine.Object owner, LocationTheme theme, ThemeFactory factory)
        {
            this.factory = factory;
            this.model = model;
            this.owner = owner;
            this.theme = theme;

            var field = new ObjectField { objectType = typeof(EventSound), allowSceneObjects = false, value = theme.sound };
            field.AddToClassList("wc-theme-field");
            field.tooltip = "Audio event. An audio clip can be dropped here too, a looping event is made from it";
            field.RegisterValueChangedCallback(e => SetSound(e.newValue as EventSound));
            field.RegisterCallback<DragUpdatedEvent>(e =>
            {
                if(DroppedClip() == null) return;
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                e.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
            field.RegisterCallback<DragPerformEvent>(e =>
            {
                var clip = DroppedClip();
                if(clip == null) return;
                DragAndDrop.AcceptDrag();
                e.StopImmediatePropagation();
                SetSound(factory.FromClip(clip));
            }, TrickleDown.TrickleDown);
            Add(field);

            var row = new VisualElement();
            row.AddToClassList("wc-row");
            row.Add(new ListenButton(theme));
            var edit = WorldInspector.Button("Edit", () => AudioEventsWindow.Open(theme.sound));
            edit.tooltip = "Open in Audio Events";
            edit.SetEnabled(theme.sound != null);
            row.Add(edit);
            row.Add(WorldInspector.Button("From clip…", ShowClips));
            Add(row);

            var volume = new Slider("Volume", 0, 1) { value = theme.volume, showInputField = true };
            volume.RegisterValueChangedCallback(e => model.EditSetting(owner, () => theme.volume = Mathf.Clamp01(e.newValue)));
            volume.AddToClassList("wc-setting");
            Add(volume);
            var fade = new FloatField("Fade in, sec") { value = theme.fade };
            fade.tooltip = "How long the sound takes to appear when the player enters";
            fade.RegisterValueChangedCallback(e => model.EditSetting(owner, () => theme.fade = Mathf.Max(0, e.newValue)));
            fade.AddToClassList("wc-setting");
            Add(fade);
            var fadeOut = new FloatField("Fade out, sec") { value = theme.fadeOut };
            fadeOut.tooltip = "How long the sound dies away after the player leaves. The next one starts over it";
            fadeOut.RegisterValueChangedCallback(e => model.EditSetting(owner, () => theme.fadeOut = Mathf.Max(0, e.newValue)));
            fadeOut.AddToClassList("wc-setting");
            Add(fadeOut);
        }

        static AudioClip DroppedClip()
        {
            return DragAndDrop.objectReferences.OfType<AudioClip>().FirstOrDefault();
        }

        void SetSound(EventSound sound)
        {
            model.EditSetting(owner, () => theme.sound = sound);
            model.Rebuild();
        }

        void ShowClips()
        {
            var menu = new GenericMenu();
            foreach(var clip in factory.Clips())
                menu.AddItem(new GUIContent(clip.name), false, () => SetSound(factory.FromClip(clip)));
            menu.ShowAsContext();
        }
    }

    public class ListenButton : Button
    {
        readonly LocationTheme theme;
        EventInstance instance;

        public ListenButton(LocationTheme theme)
        {
            this.theme = theme;
            text = "▶ Listen";
            AddToClassList("wc-button");
            SetEnabled(theme.sound != null);
            clicked += Toggle;
            schedule.Execute(Refresh).Every(100);
            RegisterCallback<DetachFromPanelEvent>(_ => instance.StopImmediate());
        }

        void Toggle()
        {
            if(!instance.IsDone) instance.StopImmediate();
            else instance = EventPreview.Shared.Play(theme.sound);
            Refresh();
        }

        void Refresh()
        {
            var playing = !instance.IsDone;
            if(playing) instance.FadeScale = theme.volume;
            text = playing ? "■ Stop" : "▶ Listen";
            EnableInClassList("wc-on", playing);
        }
    }
}
