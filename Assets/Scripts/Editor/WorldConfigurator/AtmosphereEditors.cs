using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace WorldMapEditor
{
    public class ReverbEditor : VisualElement
    {
        public ReverbEditor(WorldModel model, UnityEngine.Object owner, LocationReverb reverb)
        {
            var presets = Enum.GetValues(typeof(AudioReverbPreset)).Cast<AudioReverbPreset>().Where(p => p != AudioReverbPreset.User).ToList();
            var preset = new PopupField<AudioReverbPreset>("Preset", presets, reverb.preset);
            preset.tooltip = "Heard on steps, hits and the world. Music, voices and UI stay dry";
            preset.AddToClassList("wc-setting");
            preset.RegisterValueChangedCallback(e => model.EditSetting(owner, () => reverb.preset = e.newValue));
            Add(preset);
            var amount = new Slider("Amount", 0, 1) { value = reverb.amount, showInputField = true };
            amount.AddToClassList("wc-setting");
            amount.RegisterValueChangedCallback(e => model.EditSetting(owner, () => reverb.amount = Mathf.Clamp01(e.newValue)));
            Add(amount);
            var fade = new FloatField("Fade, sec") { value = reverb.fade };
            fade.AddToClassList("wc-setting");
            fade.RegisterValueChangedCallback(e => model.EditSetting(owner, () => reverb.fade = Mathf.Max(0, e.newValue)));
            Add(fade);
        }
    }

    public class LookEditor : VisualElement
    {
        const string Folder = "Assets/Settings/Locations";

        public LookEditor(WorldModel model, UnityEngine.Object owner, LocationLook look, string name)
        {
            var field = new ObjectField { objectType = typeof(VolumeProfile), allowSceneObjects = false, value = look.profile };
            field.tooltip = "Volume profile over the camera one: only the effects enabled in it change";
            field.AddToClassList("wc-theme-field");
            field.RegisterValueChangedCallback(e => SetProfile(e.newValue as VolumeProfile));
            Add(field);
            var row = new VisualElement();
            row.AddToClassList("wc-row");
            var edit = WorldInspector.Button("Edit", () => Selection.activeObject = look.profile);
            edit.SetEnabled(look.profile != null);
            row.Add(edit);
            row.Add(WorldInspector.Button("New profile", () =>
            {
                Directory.CreateDirectory(Folder);
                AssetDatabase.Refresh();
                var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                var file = string.Join("_", name.Split(Path.GetInvalidFileNameChars()));
                AssetDatabase.CreateAsset(profile, AssetDatabase.GenerateUniqueAssetPath(Folder + "/" + file + ".asset"));
                SetProfile(profile);
                Selection.activeObject = profile;
            }));
            Add(row);
            var fade = new FloatField("Fade, sec") { value = look.fade };
            fade.AddToClassList("wc-setting");
            fade.RegisterValueChangedCallback(e => model.EditSetting(owner, () => look.fade = Mathf.Max(0, e.newValue)));
            Add(fade);

            void SetProfile(VolumeProfile profile)
            {
                model.EditSetting(owner, () => look.profile = profile);
                model.Rebuild();
            }
        }
    }
}
