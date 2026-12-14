using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace AudioEvents
{
    public static class DeckBuilder
    {
        private static bool _busy;

        public static void Build(AudioEventsWindow w, VisualElement deck)
        {
            if (_busy)
                return;
            _busy = true;
            try
            {
                BuildInner(w, deck);
            }
            finally
            {
                _busy = false;
            }
        }

        private static void BuildInner(AudioEventsWindow w, VisualElement deck)
        {
            if (deck.userData == null)
            {
                deck.userData = true;
                deck.RegisterCallback<SerializedPropertyChangeEvent>(e => OnChanged(w, deck, e));
            }
            deck.Clear();
            var sound = w.Sound;
            if (sound == null || w.SO == null || !sound.IsModern)
                return;
            w.SO.Update();

            var title = UI.Lbl(Title(w), "ae-deck-title");
            deck.Add(title);
            var strip = new ScrollView(ScrollViewMode.Horizontal);
            strip.AddToClassList("ae-deck-strip");
            deck.Add(strip);
            var c = strip.contentContainer;
            c.AddToClassList("ae-deck-content");

            var sheet = w.Sheet;
            if (w.SelParameter != null)
                ParameterPanels(w, c, w.SelParameter);
            else if (w.SelMarker != null && sheet != null)
                MarkerPanel(w, c, sheet, w.SelMarker);
            else if (w.SelLane != null)
                LanePanel(w, c, w.SelLane);
            else if (w.SelInstrument != null && sheet != null && w.SelTrack >= 0 && w.SelTrack < sheet.tracks.Count)
                InstrumentPanels(w, c, sheet, w.SelTrack, w.SelInstrument);
            else if (sheet != null && w.SelTrack >= 0 && w.SelTrack < sheet.tracks.Count)
                TrackPanels(w, c, w.SelTrack);
            else
                MasterPanels(w, c);

            deck.Bind(w.SO);
        }

        private static string Title(AudioEventsWindow w)
        {
            if (w.SelParameter != null)
                return "Parameter · " + w.SelParameter.name;
            if (w.SelMarker != null)
                return w.SelMarker.kind + " Marker";
            if (w.SelLane != null)
                return "Automation · " + w.SelLane.target;
            if (w.SelInstrument != null)
                return w.SelInstrument.Kind + " Instrument";
            if (w.SelTrack >= 0 && w.Sheet != null && w.SelTrack < w.Sheet.tracks.Count)
                return w.Sheet.tracks[w.SelTrack].name;
            return "Master Track";
        }

        private static readonly HashSet<string> Structural = new() { "kind", "scope", "builtin", "fallbackSlot", "command", "source", "mode" };

        private static void OnChanged(AudioEventsWindow w, VisualElement deck, SerializedPropertyChangeEvent e)
        {
            if (_busy)
                return;
            bool structural = e.changedProperty != null && Structural.Contains(e.changedProperty.name);
            string name = e.changedProperty?.name;
            _busy = true;
            try
            {
                if (w.SelParameter != null)
                    w.ParameterEdited(w.SelParameter);
                else
                    w.EditedFromDeck();
            }
            finally
            {
                _busy = false;
            }
            if (structural)
                deck.schedule.Execute(() => Build(w, deck));
        }

        private static PropertyField Field(AudioEventsWindow w, string path, string label = null)
        {
            var prop = w.SO.FindProperty(path);
            if (prop == null)
                return null;
            return label != null ? new PropertyField(prop, label) : new PropertyField(prop);
        }

        private static void Fields(AudioEventsWindow w, VisualElement into, string path, params string[] names)
        {
            foreach (var n in names)
            {
                var f = Field(w, path + "." + n);
                if (f != null)
                    into.Add(f);
            }
        }

        private static Knob BoundKnob(string label, KnobMode mode, string path, float min = 0f, float max = 1f, float reset = 1f)
        {
            return new Knob(label, mode, min, max, reset) { bindingPath = path };
        }

        private static void InstrumentPanels(AudioEventsWindow w, VisualElement c, EventSheet sheet, int track, Instrument inst)
        {
            int i = sheet.tracks[track].instruments.IndexOf(inst);
            if (i < 0)
                return;
            string path = $"{w.TrackPath(track)}.instruments.Array.data[{i}]";

            c.Add(UI.Panel("Master", out var master, "ae-panel-knobs"));
            var knobs = UI.Row(BoundKnob("Volume", KnobMode.Decibel, path + ".volume"), BoundKnob("Pitch", KnobMode.Semitone, path + ".pitch"), BoundKnob("Chance", KnobMode.Percent, path + ".chance", 0f, 1f, 1f));
            master.Add(knobs);
            if (inst is SingleInstrument)
                Fields(w, master, path, "offset");

            c.Add(UI.Panel("Trigger", out var trig));
            Fields(w, trig, path, "name", "start", "length", "fadeIn", "fadeOut", "loop", "playToEnd");
            var actions = UI.Row(UI.Btn("Длина по клипу", () => w.FitToClip(inst)));
            if (inst is SingleInstrument)
                actions.Add(UI.Btn("→ Multi", () => w.ConvertToMulti(track, inst)));
            trig.Add(actions);
            trig.Add(UI.Lbl(sheet.axis == SheetAxis.Timeline
                ? "start/length в секундах. playToEnd — доиграть, даже если курсор ушёл."
                : "start/length — значения параметра. Звучит, пока параметр внутри блока.", "ae-dim"));

            switch (inst)
            {
                case SingleInstrument:
                    c.Add(UI.Panel("Audio Clip", out var clip));
                    Fields(w, clip, path, "clip");
                    break;
                case MultiInstrument multi:
                    c.Add(PlaylistPanel(w, path, multi.Entries, true));
                    break;
                case ScattererInstrument:
                    c.Add(PlaylistPanel(w, path, ((ScattererInstrument)inst).playlist, false));
                    c.Add(UI.Panel("Scatterer", out var sc));
                    Fields(w, sc, path, "interval", "distance", "polyphony", "total", "volumeRange", "pitchRange");
                    sc.Add(UI.Lbl("Спавнит клипы плейлиста через случайный интервал в случайной точке вокруг события, пока курсор внутри блока. total 0 — без лимита.", "ae-dim"));
                    break;
                case NestedEventInstrument nested:
                    c.Add(UI.Panel("Event", out var ev));
                    Fields(w, ev, path, "sound");
                    if (nested.sound != null)
                        ev.Add(UI.Btn("Открыть событие", () => w.SetSound(nested.sound)));
                    break;
                case CommandInstrument command:
                    c.Add(UI.Panel("Command", out var cmd));
                    Fields(w, cmd, path, "command");
                    if (command.command == CommandKind.SetParameter || command.command == CommandKind.SetGlobalParameter)
                    {
                        cmd.Add(ParameterDropdown(w, path + ".parameter", command.command == CommandKind.SetGlobalParameter));
                        var p = command.command == CommandKind.SetParameter ? w.Sound.FindParameter(command.parameter) : AssetDatabase.LoadAssetAtPath<AudioParameterBank>(EventSoundMigration.BankPath)?.Find(command.parameter);
                        if (p != null && p.Discrete)
                            cmd.Add(LabelDropdown(w, path + ".value", p, "Value"));
                        else
                            Fields(w, cmd, path, "value");
                    }
                    break;
                case SnapshotInstrument:
                    c.Add(UI.Panel("Snapshot", out var snap));
                    Fields(w, snap, path, "snapshot");
                    snap.Add(BoundKnob("Intensity", KnobMode.Percent, path + ".intensity", 0f, 1f, 1f));
                    snap.Add(UI.Lbl("Пока курсор внутри блока, микшер плавно уходит в этот снапшот (с учётом fade и громкости блока).", "ae-dim"));
                    break;
            }
            c.Add(ModsPanel(w, path + ".mods", "Effects / Modulators"));
        }

        private static VisualElement PlaylistPanel(AudioEventsWindow w, string path, List<PlaylistEntry> entries, bool multi)
        {
            var panel = UI.Panel("Playlist", out var body, "ae-panel-playlist");
            var head = new VisualElement();
            head.AddToClassList("ae-row");
            var mode = new PropertyField(w.SO.FindProperty(path + ".mode"), "");
            mode.AddToClassList("ae-compact");
            head.Add(mode);
            var avoid = new PropertyField(w.SO.FindProperty(path + ".avoidRepeat"), "без повтора");
            head.Add(avoid);
            body.Add(head);
            if (multi)
            {
                var src = new PropertyField(w.SO.FindProperty(path + ".source"), "Источник");
                body.Add(src);
                if (((MultiInstrument)w.SelInstrument).source == ClipSource.Material)
                {
                    body.Add(new PropertyField(w.SO.FindProperty(path + ".interaction"), "Interaction"));
                    body.Add(UI.Lbl("Клипы берутся из ObjectAudioMaterial в момент игры. Список ниже — запасной.", "ae-dim"));
                }
            }

            var list = new VisualElement();
            list.AddToClassList("ae-playlist");
            var header = UI.Row(UI.Lbl("", "ae-pl-letter"), UI.Lbl("Clip", "ae-pl-clip-head"), UI.Lbl("вес", "ae-pl-num-head"), UI.Lbl("громк", "ae-pl-num-head"), UI.Lbl("pitch", "ae-pl-num-head"));
            header.AddToClassList("ae-pl-header");
            list.Add(header);
            var arr = w.SO.FindProperty(path + ".playlist");
            for (int i = 0; i < arr.arraySize; i++)
            {
                int index = i;
                var el = arr.GetArrayElementAtIndex(i);
                var row = new VisualElement();
                row.AddToClassList("ae-row");
                row.AddToClassList("ae-pl-row");
                row.Add(UI.Lbl(((char)('A' + Mathf.Min(i, 25))).ToString(), "ae-pl-letter"));
                var clip = new ObjectField { objectType = typeof(AudioClip), bindingPath = el.propertyPath + ".clip" };
                clip.AddToClassList("ae-pl-clip");
                row.Add(clip);
                foreach (var n in new[] { "weight", "volume", "pitch" })
                {
                    var f = new FloatField { bindingPath = el.propertyPath + "." + n };
                    f.AddToClassList("ae-pl-num");
                    row.Add(f);
                }
                row.Add(UI.Btn("▶", () =>
                {
                    var e = entries.ElementAtOrDefault(index);
                    if (e?.clip != null)
                        PreviewClip(e.clip);
                }, "ae-icon"));
                row.Add(UI.Btn("✕", () =>
                {
                    Undo.RecordObject(w.Sound, "Remove clip");
                    entries.RemoveAt(index);
                    w.Modified(true);
                }, "ae-icon"));
                list.Add(row);
            }
            var drop = UI.Lbl(entries.Count == 0 ? "Перетащи сюда AudioClip'ы" : "+ перетащи ещё", "ae-pl-drop");
            list.Add(drop);
            list.RegisterCallback<DragUpdatedEvent>(_ =>
            {
                if (DragAndDrop.objectReferences.Any(o => o is AudioClip))
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            });
            list.RegisterCallback<DragPerformEvent>(_ =>
            {
                DragAndDrop.AcceptDrag();
                Undo.RecordObject(w.Sound, "Add clips");
                foreach (var clip in DragAndDrop.objectReferences.OfType<AudioClip>())
                    entries.Add(new PlaylistEntry(clip));
                w.Modified(true);
            });
            body.Add(list);
            body.Add(UI.Row(UI.Btn("Add", () =>
            {
                Undo.RecordObject(w.Sound, "Add clip");
                entries.Add(new PlaylistEntry());
                w.Modified(true);
            }, "ae-small-btn"), UI.Btn("Clear", () =>
            {
                Undo.RecordObject(w.Sound, "Clear playlist");
                entries.Clear();
                w.Modified(true);
            }, "ae-small-btn")));
            return panel;
        }

        private static void PreviewClip(AudioClip clip)
        {
            var host = EventPreview.Shared;
            var src = host.Rent();
            src.clip = clip;
            src.volume = 1f;
            src.pitch = 1f;
            src.spatialBlend = 0f;
            src.Play();
            double end = EditorApplication.timeSinceStartup + clip.length + 0.1;
            void Wait()
            {
                if (EditorApplication.timeSinceStartup < end && src != null && src.isPlaying)
                    return;
                EditorApplication.update -= Wait;
                host.Return(src);
            }
            EditorApplication.update += Wait;
        }

        private static VisualElement ModsPanel(AudioEventsWindow w, string path, string title)
        {
            var panel = UI.Panel(title, out var body, "ae-panel-mods");
            body.Add(new ModStackView(w.SO, path, null, () => w.Modified(true), true));
            return panel;
        }

        private static void TrackPanels(AudioEventsWindow w, VisualElement c, int track)
        {
            string path = w.TrackPath(track);
            c.Add(UI.Panel("Track", out var t, "ae-panel-knobs"));
            t.Add(BoundKnob("Volume", KnobMode.Decibel, path + ".volume"));
            Fields(w, t, path, "name", "output", "mute", "solo");
            c.Add(AutomationPanel(w, track));
            c.Add(ModsPanel(w, path + ".mods", "Effects / Modulators"));
        }

        private static VisualElement AutomationPanel(AudioEventsWindow w, int track)
        {
            var panel = UI.Panel("Automation", out var body);
            var sheet = w.Sheet;
            body.Add(UI.Lbl(sheet.axis == SheetAxis.Timeline ? "Кривые по времени этого листа." : $"Кривые по параметру «{sheet.parameter}».", "ae-dim"));
            var row = new VisualElement();
            row.AddToClassList("ae-row");
            foreach (AutomationTarget t in System.Enum.GetValues(typeof(AutomationTarget)))
            {
                var target = t;
                row.Add(UI.Btn("+ " + t, () => w.AddLane(track, target), "ae-small-btn"));
            }
            body.Add(row);
            return panel;
        }

        private static void MasterPanels(AudioEventsWindow w, VisualElement c)
        {
            c.Add(UI.Panel("Master", out var master, "ae-panel-knobs"));
            master.Add(UI.Row(BoundKnob("Volume", KnobMode.Decibel, "volume"), BoundKnob("Pitch", KnobMode.Semitone, "pitch")));
            master.Add(Field(w, "output"));
            master.Add(Field(w, "timeScale"));

            c.Add(UI.Panel("Event Macros", out var macros));
            macros.Add(Field(w, "stopManually", "Persistent"));
            macros.Add(Field(w, "maxInstances", "Max Instances"));
            macros.Add(Field(w, "stealing", "Stealing"));
            macros.Add(Field(w, "cooldown", "Cooldown"));
            macros.Add(UI.Lbl("Max Instances 0 — без лимита. Stealing: кого глушить, когда лимит занят (None — новый не играет). Cooldown — минимум секунд между стартами.", "ae-dim"));

            c.Add(UI.Panel("Spatializer", out var spatial));
            Fields(w, spatial, "spatial", "mode", "blend", "minDistance", "maxDistance", "rolloff", "spread");

            var sheet = w.Sheet;
            if (sheet != null)
            {
                c.Add(UI.Panel("Sheet", out var sh));
                sh.Add(Field(w, w.SheetPath + ".name", "Name"));
                if (sheet.axis == SheetAxis.Timeline)
                    Fields(w, sh, w.SheetPath, "loop", "loopStart", "loopEnd");
                else
                    sh.Add(UI.Lbl("Параметр: " + sheet.parameter, "ae-dim"));
                c.Add(AutomationPanel(w, -2));
            }
            c.Add(ModsPanel(w, "eventMods", "Master Effects / Modulators"));
        }

        private static void LanePanel(AudioEventsWindow w, VisualElement c, AutomationMod lane)
        {
            c.Add(UI.Panel("Automation", out var body));
            body.Add(UI.Lbl($"{lane.target} · {(string.IsNullOrEmpty(lane.parameter) ? "по времени" : "по " + lane.parameter)}", "ae-panel-sub"));
            body.Add(UI.Lbl("Клик по полосе — точка. Тяни точку. Правый клик — удалить точку / очистить. Alt — без привязки.", "ae-dim"));
            var points = new VisualElement();
            for (int i = 0; i < lane.points.Count; i++)
            {
                int index = i;
                var pt = lane.points[i];
                var x = new FloatField("x") { value = pt.x };
                var y = new FloatField(AutomationMod.Format(lane.target, pt.y)) { value = pt.y };
                x.AddToClassList("ae-pl-num");
                y.AddToClassList("ae-pl-num");
                x.RegisterValueChangedCallback(e =>
                {
                    Undo.RecordObject(w.Sound, "Automation point");
                    lane.points[index] = new Vector2(e.newValue, lane.points[index].y);
                    lane.Sort();
                    w.Modified(false, true);
                });
                y.RegisterValueChangedCallback(e =>
                {
                    Undo.RecordObject(w.Sound, "Automation point");
                    lane.points[index] = new Vector2(lane.points[index].x, Mathf.Clamp(e.newValue, AutomationMod.MinOf(lane.target), AutomationMod.MaxOf(lane.target)));
                    w.Modified(false, true);
                });
                points.Add(UI.Row(x, y));
            }
            body.Add(points);
            body.Add(UI.Btn("Удалить полосу", () => w.RemoveLane(w.SelTrack, lane), "ae-small-btn"));
        }

        private static void MarkerPanel(AudioEventsWindow w, VisualElement c, EventSheet sheet, LogicMarker marker)
        {
            int i = sheet.markers.IndexOf(marker);
            if (i < 0)
                return;
            string path = $"{w.SheetPath}.markers.Array.data[{i}]";
            c.Add(UI.Panel("Marker", out var body));
            body.Add(Field(w, path + ".kind"));
            if (marker.kind == MarkerKind.Destination)
                body.Add(Field(w, path + ".name"));
            body.Add(Field(w, path + ".position"));
            if (marker.kind == MarkerKind.TransitionRegion)
                body.Add(Field(w, path + ".length"));
            body.Add(UI.Lbl(marker.kind switch
            {
                MarkerKind.Destination => "Точка, куда могут прыгать переходы.",
                MarkerKind.Sustain => "Курсор встаёт здесь, пока не придёт Key Off (EventInstance.KeyOff / кнопка Key Off / Command).",
                MarkerKind.Transition => "Когда курсор проходит маркер и условие верно — прыжок к destination.",
                _ => "Пока курсор внутри региона и условие верно — прыжок к destination."
            }, "ae-dim"));

            if (marker.kind == MarkerKind.Transition || marker.kind == MarkerKind.TransitionRegion)
            {
                c.Add(UI.Panel("Transition", out var tr));
                var dests = sheet.markers.Where(m => m.kind == MarkerKind.Destination).Select(m => m.name).ToList();
                var prop = w.SO.FindProperty(path + ".destination");
                if (dests.Count == 0)
                    tr.Add(UI.Lbl("Нет Destination-маркеров — добавь правым кликом по Logic Tracks.", "ae-dim"));
                else
                {
                    var dd = new DropdownField("Destination", dests, Mathf.Max(0, dests.IndexOf(prop.stringValue)));
                    dd.RegisterValueChangedCallback(e =>
                    {
                        prop.stringValue = e.newValue;
                        w.SO.ApplyModifiedProperties();
                        w.Modified(false, true);
                    });
                    if (!dests.Contains(prop.stringValue))
                    {
                        prop.stringValue = dests[0];
                        w.SO.ApplyModifiedProperties();
                    }
                    tr.Add(dd);
                }
                tr.Add(Field(w, path + ".chance", "Chance"));
                c.Add(UI.Panel("Condition", out var cond));
                cond.Add(ParameterDropdown(w, path + ".conditionParameter", false, true));
                var p = w.Sound.FindParameter(marker.conditionParameter);
                if (p != null)
                {
                    if (p.Discrete)
                    {
                        cond.Add(LabelDropdown(w, path + ".conditionMin", p, "От", false));
                        cond.Add(LabelDropdown(w, path + ".conditionMax", p, "До", true));
                    }
                    else
                    {
                        cond.Add(Field(w, path + ".conditionMin", "Min"));
                        cond.Add(Field(w, path + ".conditionMax", "Max"));
                    }
                }
                else
                    cond.Add(UI.Lbl("Без условия — срабатывает всегда.", "ae-dim"));
            }
        }

        private static VisualElement ParameterDropdown(AudioEventsWindow w, string path, bool globals, bool allowNone = false)
        {
            var prop = w.SO.FindProperty(path);
            var names = new List<string>();
            if (allowNone)
                names.Add("—");
            if (globals)
            {
                var bank = AssetDatabase.LoadAssetAtPath<AudioParameterBank>(EventSoundMigration.BankPath);
                if (bank != null)
                    names.AddRange(bank.parameters.Where(p => p.scope == ParameterScope.Global).Select(p => p.name));
            }
            else
                names.AddRange(w.Sound.parameters.Select(p => p.name));
            if (names.Count == 0)
                return UI.Lbl(globals ? "В банке нет глобальных параметров." : "У события нет параметров.", "ae-dim");
            int index = string.IsNullOrEmpty(prop.stringValue) ? 0 : Mathf.Max(0, names.IndexOf(prop.stringValue));
            var dd = new DropdownField("Parameter", names, index);
            dd.RegisterValueChangedCallback(e =>
            {
                prop.stringValue = e.newValue == "—" ? "" : e.newValue;
                w.SO.ApplyModifiedProperties();
                w.Modified(true);
            });
            return dd;
        }

        private static VisualElement LabelDropdown(AudioEventsWindow w, string path, EventParameter p, string label, bool upper = false)
        {
            var prop = w.SO.FindProperty(path);
            int first = Mathf.RoundToInt(p.Min);
            var labels = Enumerable.Range(first, Mathf.Max(0, Mathf.RoundToInt(p.Max) - first)).Select(p.LabelAt).ToList();
            if (labels.Count == 0)
                return UI.Lbl("Нет меток", "ae-dim");
            int index = Mathf.Clamp(Mathf.FloorToInt(prop.floatValue - (upper ? 0.5f : 0f)) - first, 0, labels.Count - 1);
            var dd = new DropdownField(label, labels, index);
            dd.RegisterValueChangedCallback(_ =>
            {
                prop.floatValue = first + dd.index + (upper ? 0.99f : 0f);
                w.SO.ApplyModifiedProperties();
                w.Modified(false, true);
            });
            return dd;
        }

        private static void ParameterPanels(AudioEventsWindow w, VisualElement c, EventParameter p)
        {
            int i = w.Sound.parameters.IndexOf(p);
            if (i < 0)
                return;
            string path = $"parameters.Array.data[{i}]";
            var bank = AssetDatabase.LoadAssetAtPath<AudioParameterBank>(EventSoundMigration.BankPath);

            c.Add(UI.Panel("Parameter", out var main));
            var name = new TextField("Name") { value = p.name, isDelayed = true };
            name.RegisterValueChangedCallback(e => w.RenameParameter(p, e.newValue));
            main.Add(name);
            Fields(w, main, path, "kind", "scope", "builtin");
            if (!p.Discrete)
                Fields(w, main, path, "min", "max");
            if (p.Discrete)
                main.Add(LabelDropdown(w, path + ".defaultValue", p, "Default"));
            else
                Fields(w, main, path, "defaultValue");
            Fields(w, main, path, "seekSpeed", "holdValue");
            main.Add(UI.Lbl("Global — одно значение на всю игру (AudioManager.SetGlobalParameter). Builtin — считается сам: distance/speed/direction/elevation. Hold value — значение фиксируется на старте.", "ae-dim"));

            if (p.Discrete)
            {
                c.Add(UI.Panel("Labels", out var lab, "ae-panel-labels"));
                for (int k = 0; k < p.labels.Count; k++)
                {
                    int index = k;
                    var f = new TextField { value = p.labels[k], isDelayed = true };
                    f.RegisterValueChangedCallback(e =>
                    {
                        Undo.RecordObject(w.Sound, "Label");
                        p.labels[index] = e.newValue;
                        w.ParameterEdited(p);
                        w.Modified(true);
                    });
                    f.style.flexGrow = 1;
                    lab.Add(UI.Row(UI.Lbl(k.ToString(), "ae-pl-letter"), f, UI.Btn("✕", () =>
                    {
                        Undo.RecordObject(w.Sound, "Label");
                        p.labels.RemoveAt(index);
                        w.ParameterEdited(p);
                        w.Modified(true);
                    }, "ae-icon")));
                }
                lab.Add(UI.Btn("+ метка", () =>
                {
                    Undo.RecordObject(w.Sound, "Label");
                    p.labels.Add("label" + p.labels.Count);
                    w.ParameterEdited(p);
                    w.Modified(true);
                }, "ae-small-btn"));
                Fields(w, lab, path, "fallbackSlot", "fromMaterial");
                lab.Add(UI.Lbl("fallbackSlot — ячейка «по умолчанию» слева: играет, когда метки нет или ячейка дорожки пустая. fromMaterial — значение берётся из MaterialData (имя ObjectAudioMaterial = метка).", "ae-dim"));
            }

            c.Add(UI.Panel("Preset", out var pre));
            if (string.IsNullOrEmpty(p.preset))
            {
                pre.Add(UI.Lbl("Локальный параметр события.", "ae-dim"));
                pre.Add(UI.Btn("Сохранить как пресет", () =>
                {
                    bank = EventSoundMigration.EnsureBank();
                    if (bank.Find(p.name) != null && !EditorUtility.DisplayDialog("Пресет", $"Пресет «{p.name}» уже есть. Связать с ним (определение возьмётся из пресета)?", "Связать", "Отмена"))
                        return;
                    Undo.RecordObject(bank, "Preset");
                    Undo.RecordObject(w.Sound, "Preset");
                    var existing = bank.Find(p.name);
                    if (existing == null)
                    {
                        var copy = p.Clone();
                        copy.preset = null;
                        bank.parameters.Add(copy);
                    }
                    else
                        p.CopyDefinition(existing);
                    p.preset = p.name;
                    EditorUtility.SetDirty(bank);
                    w.ParameterEdited(p);
                    w.SelectParameter(p);
                }, "ae-small-btn"));
            }
            else
            {
                pre.Add(UI.Lbl($"Связан с пресетом «{p.preset}» из AudioParameterBank. Правки определения уходят во все события с этим пресетом.", "ae-dim"));
                pre.Add(UI.Row(UI.Btn("Отвязать", () =>
                {
                    Undo.RecordObject(w.Sound, "Unlink preset");
                    p.preset = null;
                    w.Modified(true);
                    w.SelectParameter(p);
                }, "ae-small-btn"), UI.Btn("Открыть банк", () => Selection.activeObject = bank, "ae-small-btn")));
            }
            pre.Add(UI.Btn("Удалить параметр", () => w.DeleteParameter(p), "ae-small-btn", "ae-danger"));
        }
    }
}
