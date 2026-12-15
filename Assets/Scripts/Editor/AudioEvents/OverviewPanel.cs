using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace AudioEvents
{
    public sealed class OverviewPanel : VisualElement
    {
        private readonly AudioEventsWindow _w;
        private readonly VisualElement _params;
        private readonly VisualElement _globals;
        private readonly VisualElement _live;
        private readonly Dictionary<string, (Slider slider, DropdownField dropdown, Label value)> _controls = new();
        private readonly Dictionary<string, (Slider slider, DropdownField dropdown)> _globalControls = new();
        private int _liveCount = -1;

        public OverviewPanel(AudioEventsWindow w)
        {
            _w = w;
            AddToClassList("ae-right");
            Add(UI.Lbl("Overview", "ae-right-title"));
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("ae-right-scroll");
            Add(scroll);

            scroll.Add(Header("Parameters", AddMenu));
            _params = new VisualElement();
            scroll.Add(_params);

            scroll.Add(Header("Global Parameters", () =>
            {
                var bank = EventSoundMigration.EnsureBank();
                Selection.activeObject = bank;
            }, "банк"));
            _globals = new VisualElement();
            scroll.Add(_globals);

            scroll.Add(Header("Live", null));
            _live = new VisualElement();
            scroll.Add(_live);
        }

        private static VisualElement Header(string title, System.Action add, string addText = "+")
        {
            var row = new VisualElement();
            row.AddToClassList("ae-ov-head");
            row.Add(UI.Lbl("▾ " + title, "ae-ov-title"));
            if (add != null)
                row.Add(UI.Btn(addText, add, "ae-ov-add"));
            return row;
        }

        private void AddMenu()
        {
            if (_w.Sound == null || !_w.Sound.IsModern)
                return;
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Новый локальный"), false, () => _w.AddParameter(null));
            var bank = AssetDatabase.LoadAssetAtPath<AudioParameterBank>(EventSoundMigration.BankPath);
            if (bank != null)
                foreach (var preset in bank.parameters.Where(p => p != null))
                {
                    var pr = preset;
                    bool has = _w.Sound.ParameterIndex(pr.name) >= 0;
                    if (has)
                        menu.AddDisabledItem(new GUIContent("Из пресета/" + pr.name));
                    else
                        menu.AddItem(new GUIContent("Из пресета/" + pr.name + (pr.scope == ParameterScope.Global ? " (global)" : "")), false, () => _w.AddParameter(pr));
                }
            foreach (BuiltinParameter b in System.Enum.GetValues(typeof(BuiltinParameter)))
            {
                if (b == BuiltinParameter.None)
                    continue;
                var builtin = b;
                menu.AddItem(new GUIContent("Встроенный/" + b), false, () => _w.AddBuiltin(builtin));
            }
            menu.ShowAsContext();
        }

        public void Rebuild()
        {
            _params.Clear();
            _controls.Clear();
            var sound = _w.Sound;
            if (sound == null || !sound.IsModern)
            {
                _params.Add(UI.Lbl("—", "ae-dim"));
            }
            else if (sound.parameters.Count == 0)
                _params.Add(UI.Lbl("Нет параметров. «+» — новый, из пресета или встроенный.", "ae-dim"));
            else
                foreach (var p in sound.parameters)
                    _params.Add(ParamRow(p));
            RebuildGlobals();
            _liveCount = -1;
        }

        private VisualElement ParamRow(EventParameter p)
        {
            var box = new VisualElement();
            box.AddToClassList("ae-ov-param");
            if (p == _w.SelParameter)
                box.AddToClassList("ae-ov-param-on");
            var head = new VisualElement();
            head.AddToClassList("ae-row");
            string badge = p.scope == ParameterScope.Global ? "G" : p.builtin != BuiltinParameter.None ? "B" : !string.IsNullOrEmpty(p.preset) ? "P" : "L";
            var b = UI.Lbl(badge, "ae-badge", "ae-badge-" + badge.ToLower());
            b.tooltip = badge switch
            {
                "G" => "Global",
                "B" => "Builtin: " + p.builtin,
                "P" => "Пресет " + p.preset,
                _ => "Локальный"
            };
            head.Add(b);
            var name = UI.Lbl(p.name, "ae-ov-name");
            head.Add(name);
            var value = UI.Lbl("", "ae-ov-value");
            head.Add(value);
            head.Add(UI.Btn("⚙", () => _w.SelectParameter(p), "ae-icon"));
            box.Add(head);
            Slider slider = null;
            DropdownField dropdown = null;
            if (p.Discrete)
            {
                int first = Mathf.RoundToInt(p.Min);
                var choices = Enumerable.Range(first, Mathf.Max(1, Mathf.RoundToInt(p.Max) - first)).Select(p.LabelAt).ToList();
                dropdown = new DropdownField(choices, 0);
                dropdown.RegisterValueChangedCallback(_ => _w.SetPreviewParameter(p, dropdown.index + first + 0.5f));
                box.Add(dropdown);
            }
            else
            {
                slider = new Slider(p.Min, p.Max);
                slider.RegisterValueChangedCallback(e => _w.SetPreviewParameter(p, e.newValue));
                slider.SetEnabled(p.builtin == BuiltinParameter.None);
                box.Add(slider);
            }
            box.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.clickCount == 2)
                    _w.SelectParameter(p);
            });
            _controls[p.name] = (slider, dropdown, value);
            return box;
        }

        private void RebuildGlobals()
        {
            _globals.Clear();
            _globalControls.Clear();
            var bank = AssetDatabase.LoadAssetAtPath<AudioParameterBank>(EventSoundMigration.BankPath);
            var globals = bank != null ? bank.parameters.Where(p => p != null && p.scope == ParameterScope.Global).ToList() : new List<EventParameter>();
            if (globals.Count == 0)
            {
                _globals.Add(UI.Lbl("Нет. Сделай параметр Global и «Сохранить как пресет» — он появится тут и в AudioManager.SetGlobalParameter.", "ae-dim"));
                return;
            }
            foreach (var g in globals)
            {
                var gp = g;
                var box = new VisualElement();
                box.AddToClassList("ae-ov-param");
                box.Add(UI.Row(UI.Lbl("G", "ae-badge", "ae-badge-g"), UI.Lbl(g.name, "ae-ov-name")));
                if (g.Discrete)
                {
                    int first = Mathf.RoundToInt(g.Min);
                    var choices = Enumerable.Range(first, Mathf.Max(1, Mathf.RoundToInt(g.Max) - first)).Select(g.LabelAt).ToList();
                    var dd = new DropdownField(choices, 0);
                    dd.RegisterValueChangedCallback(_ => _w.SetGlobal(gp.name, dd.index + first + 0.5f));
                    box.Add(dd);
                    _globalControls[g.name] = (null, dd);
                }
                else
                {
                    var s = new Slider(g.Min, g.Max) { showInputField = true };
                    s.RegisterValueChangedCallback(e => _w.SetGlobal(gp.name, e.newValue));
                    box.Add(s);
                    _globalControls[g.name] = (s, null);
                }
                _globals.Add(box);
            }
        }

        public void Tick()
        {
            var sound = _w.Sound;
            if (sound != null && sound.IsModern)
                foreach (var p in sound.parameters)
                {
                    if (!_controls.TryGetValue(p.name, out var c))
                        continue;
                    float v = p.scope == ParameterScope.Global ? _w.GetGlobal(p.name) : _w.PreviewValue(p);
                    c.value.text = p.Describe(v);
                    c.slider?.SetValueWithoutNotify(v);
                    if (c.dropdown != null)
                        c.dropdown.SetValueWithoutNotify(p.LabelAt(Mathf.FloorToInt(v)));
                }
            var bank = AssetDatabase.LoadAssetAtPath<AudioParameterBank>(EventSoundMigration.BankPath);
            foreach (var kv in _globalControls)
            {
                var def = bank != null ? bank.Find(kv.Key) : null;
                if (def == null)
                    continue;
                float v = _w.GetGlobal(kv.Key);
                kv.Value.slider?.SetValueWithoutNotify(v);
                kv.Value.dropdown?.SetValueWithoutNotify(def.LabelAt(Mathf.FloorToInt(v)));
            }
            UpdateLive();
        }

        private void UpdateLive()
        {
            IReadOnlyList<EventInstanceData> list = Application.isPlaying && AudioManager.instance != null ? AudioManager.instance.ActiveEvents : EventPreview.Shared.Instances;
            int count = list?.Count ?? 0;
            if (count == _liveCount && count == 0)
                return;
            _liveCount = count;
            _live.Clear();
            if (count == 0)
            {
                _live.Add(UI.Lbl(Application.isPlaying ? "Сейчас ничего не играет." : "Здесь видно живые события — в Play mode из AudioManager, в редакторе превью.", "ae-dim"));
                return;
            }
            foreach (var inst in list.Take(30))
            {
                var e = new EventInstance(inst);
                var row = new VisualElement();
                row.AddToClassList("ae-live-row");
                if (e == _w.Active)
                    row.AddToClassList("ae-live-on");
                row.Add(UI.Lbl(e.Sound != null ? e.Sound.name : "?", "ae-live-name"));
                row.Add(UI.Lbl($"{e.VoiceCount}v · {e.Age:0.0}s" + (e.IsSustaining ? " · S" : "") + (e.IsStopping ? " · stop" : ""), "ae-live-info"));
                row.RegisterCallback<PointerDownEvent>(_ => _w.Attach(e));
                row.tooltip = "Клик — смотреть это событие на листе";
                _live.Add(row);
            }
        }
    }
}
