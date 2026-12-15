using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace AudioEvents
{
    public sealed class AudioEventsWindow : EditorWindow
    {
        public const float HeaderWidth = 210f;
        public const float TrackHeight = 76f;
        public const float LaneHeight = 46f;
        public const float MasterHeight = 46f;
        public const string DefaultFolder = "Assets/Resources/Audio/SFX/_EventInst";

        public EventSound Sound { get; private set; }
        public SerializedObject SO { get; private set; }
        public int SheetIndex { get; private set; }
        public int SelTrack { get; private set; } = -1;
        public Instrument SelInstrument { get; private set; }
        public LogicMarker SelMarker { get; private set; }
        public AutomationMod SelLane { get; private set; }
        public EventParameter SelParameter { get; private set; }
        public SheetView View { get; } = new();
        public SheetCanvas Canvas { get; private set; }
        public Waveforms Waves { get; } = new();
        public List<Row> Layout { get; } = new();
        public List<VoiceView> Voices { get; } = new();

        public EventSheet Sheet => Sound != null && Sound.IsModern && SheetIndex >= 0 && SheetIndex < Sound.sheets.Count ? Sound.sheets[SheetIndex] : null;
        public EventInstance Active => _attached.IsValid && !_attached.IsDone ? _attached : _preview;

        private readonly Dictionary<string, float> _previewValues = new();
        private EventInstance _preview;
        private EventInstance _attached;
        private float _scrub;
        private bool _fitPending = true;

        private EventBrowser _browser;
        private OverviewPanel _overview;
        private VisualElement _center;
        private VisualElement _tabs;
        private VisualElement _headers;
        private RulerElement _ruler;
        private LogicTrackElement _logic;
        private VisualElement _logicRow;
        private OverviewStrip _minimap;
        private VisualElement _deck;
        private VisualElement _legacy;
        private VisualElement _editor;
        private Label _time;
        private Label _state;
        private Button _play;
        private Button _pause;
        private Button _loop;
        private Button _keyOff;
        private readonly Dictionary<int, Meter> _meters = new();
        private Meter _masterMeter;

        [MenuItem("Window/Audio Events")]
        public static void Open() => GetWindow<AudioEventsWindow>("Audio Events");

        public static void Open(EventSound sound)
        {
            var w = GetWindow<AudioEventsWindow>("Audio Events");
            w.SetSound(sound);
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndo;
            EditorApplication.projectChanged += OnProjectChanged;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndo;
            EditorApplication.projectChanged -= OnProjectChanged;
            StopPreview(true);
        }

        private void OnProjectChanged()
        {
            _browser?.Refresh();
            AudioParameterCatalog.Invalidate();
        }

        private void CreateGUI()
        {
            var uss = AssetDatabase.FindAssets("AudioEvents t:StyleSheet").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<StyleSheet>).FirstOrDefault();
            if (uss != null)
                rootVisualElement.styleSheets.Add(uss);
            var root = rootVisualElement;
            root.AddToClassList("ae-root");
            root.focusable = true;
            root.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);

            _browser = new EventBrowser(this);
            root.Add(_browser);
            root.Add(new Splitter(_browser, "AudioEvents.LeftWidth", 230f, 140f, 520f, false));

            _center = new VisualElement();
            _center.AddToClassList("ae-center");
            root.Add(_center);

            var transport = new VisualElement();
            transport.AddToClassList("ae-transport-bar");
            var stop = UI.Btn("■", StopButton, "ae-tbtn");
            stop.tooltip = "Стоп (Esc). Второй раз — сразу и в начало";
            _play = UI.Btn("▶", Play, "ae-tbtn");
            _play.tooltip = "Play (Space)";
            _pause = UI.Btn("❚❚", TogglePause, "ae-tbtn");
            _pause.tooltip = "Пауза";
            transport.Add(stop);
            transport.Add(_play);
            transport.Add(_pause);
            var display = new VisualElement();
            display.AddToClassList("ae-display");
            _time = UI.Lbl("0:00.000", "ae-display-time");
            _state = UI.Lbl("STOPPED", "ae-display-state");
            display.Add(_state);
            display.Add(_time);
            transport.Add(display);
            _loop = UI.Btn("⟳", ToggleLoop, "ae-tbtn", "ae-tbtn-small");
            _loop.tooltip = "Loop Region на листе";
            transport.Add(_loop);
            _keyOff = UI.Btn("Key Off", () => Active.KeyOff(), "ae-tbtn", "ae-keyoff");
            _keyOff.tooltip = "Отпустить Sustain Point";
            transport.Add(_keyOff);
            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            transport.Add(spacer);
            var fit = UI.Btn("⤢", () =>
            {
                _fitPending = true;
                Fit();
            }, "ae-tbtn", "ae-tbtn-small");
            fit.tooltip = "Вписать (F)";
            transport.Add(fit);
            _center.Add(transport);

            _legacy = new VisualElement();
            _legacy.AddToClassList("ae-legacy");
            _legacy.Add(new Label("В событии нет листов."));
            _legacy.Add(UI.Btn("Добавить Timeline", AddFirstTimeline));
            _center.Add(_legacy);

            _editor = new VisualElement();
            _editor.AddToClassList("ae-editor");
            _center.Add(_editor);

            _tabs = new VisualElement();
            _tabs.AddToClassList("ae-tabs");
            _editor.Add(_tabs);

            var rulerRow = new VisualElement();
            rulerRow.AddToClassList("ae-strip-row");
            var corner = new VisualElement();
            corner.AddToClassList("ae-corner");
            corner.style.width = HeaderWidth;
            rulerRow.Add(corner);
            _ruler = new RulerElement(this);
            _ruler.style.flexGrow = 1;
            rulerRow.Add(_ruler);
            _editor.Add(rulerRow);

            _logicRow = new VisualElement();
            _logicRow.AddToClassList("ae-strip-row");
            var logicCorner = UI.Lbl("Logic Tracks", "ae-corner", "ae-corner-label");
            logicCorner.style.width = HeaderWidth;
            _logicRow.Add(logicCorner);
            _logic = new LogicTrackElement(this);
            _logic.style.flexGrow = 1;
            _logicRow.Add(_logic);
            _editor.Add(_logicRow);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("ae-scroll");
            var body = new VisualElement();
            body.AddToClassList("ae-body");
            _headers = new VisualElement();
            _headers.AddToClassList("ae-headers");
            _headers.style.width = HeaderWidth;
            body.Add(_headers);
            scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(e => body.style.minHeight = e.newRect.height);
            Canvas = new SheetCanvas(this);
            Canvas.style.flexGrow = 1;
            Canvas.RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (_fitPending || Mathf.Abs(e.oldRect.width - e.newRect.width) > 1f && e.oldRect.width < 30f)
                    Fit();
                ClampView();
                _minimap?.MarkDirtyRepaint();
            });
            body.Add(Canvas);
            scroll.Add(body);
            _editor.Add(scroll);

            var miniRow = new VisualElement();
            miniRow.AddToClassList("ae-strip-row");
            miniRow.AddToClassList("ae-mini-row");
            var miniCorner = new VisualElement();
            miniCorner.AddToClassList("ae-corner");
            miniCorner.style.width = HeaderWidth;
            miniRow.Add(miniCorner);
            _minimap = new OverviewStrip(this);
            _minimap.style.flexGrow = 1;
            miniRow.Add(_minimap);
            _editor.Add(miniRow);

            _deck = new VisualElement();
            _deck.AddToClassList("ae-deck");
            _center.Add(_deck);

            _overview = new OverviewPanel(this);
            root.Add(new Splitter(_overview, "AudioEvents.RightWidth", 290f, 180f, 560f, true));
            root.Add(_overview);

            root.schedule.Execute(Tick).Every(33);
            _browser.Refresh();
            if (Sound == null && Selection.activeObject is EventSound sel)
                SetSound(sel);
            else
                RebuildAll();
        }

        private void OnFocus()
        {
            rootVisualElement?.schedule.Execute(() =>
            {
                if (rootVisualElement.focusController?.focusedElement == null)
                    rootVisualElement.Focus();
            });
        }

        public void FocusRoot()
        {
            var focused = rootVisualElement.focusController?.focusedElement as VisualElement;
            if (focused == null || !IsTyping(focused))
                rootVisualElement.Focus();
        }

        private static bool IsTyping(VisualElement element)
        {
            for (var v = element; v != null; v = v.parent)
                if (v is TextField || v is FloatField || v is IntegerField || v is LongField || v is DoubleField || v is ToolbarSearchField || v.ClassListContains("unity-base-text-field__input"))
                    return true;
            return false;
        }

        private void OnKey(KeyDownEvent e)
        {
            if (Sound == null || e.target is VisualElement t && IsTyping(t))
                return;
            bool ctrl = e.ctrlKey || e.commandKey;
            bool handled = true;
            switch (e.keyCode)
            {
                case KeyCode.Space:
                    if (Active.IsValid && !Active.IsDone)
                        StopPreview(false);
                    else
                        Play();
                    break;
                case KeyCode.Escape:
                    if (Active.IsValid)
                        StopPreview(true);
                    else
                        Select(-1, null);
                    break;
                case KeyCode.Delete:
                case KeyCode.Backspace:
                    DeleteSelection();
                    break;
                case KeyCode.D when ctrl:
                    DuplicateSelected();
                    break;
                case KeyCode.F when !ctrl:
                    _fitPending = true;
                    Fit();
                    break;
                case KeyCode.K when !ctrl:
                    Active.KeyOff();
                    break;
                case KeyCode.Home:
                    Scrub(AxisMin);
                    break;
                case KeyCode.LeftArrow:
                case KeyCode.RightArrow:
                    Nudge(e.keyCode == KeyCode.RightArrow ? 1 : -1, e.shiftKey);
                    break;
                case >= KeyCode.Alpha1 and <= KeyCode.Alpha9 when !ctrl:
                    int index = e.keyCode - KeyCode.Alpha1;
                    if (Sound.IsModern && index < Sound.sheets.Count)
                        OpenSheet(index);
                    break;
                default:
                    handled = false;
                    break;
            }
            if (handled)
                e.StopImmediatePropagation();
        }

        private void Nudge(int dir, bool big)
        {
            float step = (DiscreteParameter != null ? 1f : Gfx.NiceStep(10f / View.ppu) * (big ? 10f : 1f)) * dir;
            if (SelInstrument != null)
            {
                Undo.RecordObject(Sound, "Nudge instrument");
                SelInstrument.start = Mathf.Max(AxisMin, SelInstrument.start + step);
                Modified(false, true);
            }
            else if (SelMarker != null)
            {
                Undo.RecordObject(Sound, "Nudge marker");
                SelMarker.position = Mathf.Max(0f, SelMarker.position + step);
                Modified(false, true);
            }
            else
                Scrub(CursorAxis() + step);
        }

        public void OpenSheet(int index)
        {
            SheetIndex = index;
            ClearSelection();
            _fitPending = true;
            RebuildAll();
        }

        public void ClampView()
        {
            if (Canvas == null || Sheet == null)
                return;
            float width = Canvas.contentRect.width;
            if (float.IsNaN(width) || width < 20f)
                return;
            float visible = width / View.ppu;
            float minOffset = AxisMin - visible * 0.05f;
            float maxOffset = Mathf.Max(minOffset, AxisMax - visible * 0.2f);
            View.offset = Mathf.Clamp(View.offset, minOffset, maxOffset);
        }

        private void OnSelectionChange()
        {
            if (Selection.activeObject is EventSound s && s != Sound)
                SetSound(s);
        }

        public void SetSound(EventSound sound)
        {
            if (sound == Sound && sound != null)
                return;
            StopPreview(true);
            if (_attached.IsValid && _attached.Sound != sound)
                _attached = default;
            Sound = sound;
            if (sound != null && AudioParameterSync.Sync(sound, AssetDatabase.LoadAssetAtPath<AudioParameterBank>(EventSoundMigration.BankPath)))
                EditorUtility.SetDirty(sound);
            SO = sound != null ? new SerializedObject(sound) : null;
            SheetIndex = 0;
            ClearSelection();
            _scrub = 0f;
            _previewValues.Clear();
            _fitPending = true;
            _browser?.SyncSelection();
            RebuildAll();
        }

        private void ClearSelection()
        {
            SelTrack = -1;
            SelInstrument = null;
            SelMarker = null;
            SelLane = null;
            SelParameter = null;
        }

        public void RebuildAll()
        {
            if (_center == null)
                return;
            bool modern = Sound != null && Sound.IsModern;
            _legacy.style.display = Sound != null && !modern ? DisplayStyle.Flex : DisplayStyle.None;
            _editor.style.display = modern ? DisplayStyle.Flex : DisplayStyle.None;
            _logicRow.style.display = Sheet != null && Sheet.axis == SheetAxis.Timeline ? DisplayStyle.Flex : DisplayStyle.None;
            BuildTabs();
            BuildLayout();
            BuildHeaders();
            BuildDeck();
            _overview?.Rebuild();
            _browser?.RefreshMeta();
            if (_fitPending)
                Fit();
            RepaintSheet();
        }

        private void OnUndo()
        {
            if (Sound == null)
                return;
            SO?.Update();
            if (SelInstrument != null && Sheet != null && !Sheet.tracks.Any(t => t.instruments.Contains(SelInstrument)))
                SelInstrument = null;
            if (SelMarker != null && (Sheet?.markers == null || !Sheet.markers.Contains(SelMarker)))
                SelMarker = null;
            if (Sheet == null)
                SheetIndex = 0;
            if (Sheet != null && SelTrack >= Sheet.tracks.Count)
                SelTrack = -1;
            SelLane = null;
            if (SelParameter != null && !Sound.parameters.Contains(SelParameter))
                SelParameter = null;
            StopPreview(true);
            RebuildAll();
        }

        public void RepaintSheet()
        {
            if (Canvas == null)
                return;
            ClampView();
            float h = Layout.Count > 0 ? Layout[^1].Bottom : 0f;
            Canvas.style.minHeight = h + TrackHeight + 20f;
            Canvas.MarkDirtyRepaint();
            _ruler.MarkDirtyRepaint();
            _logic.MarkDirtyRepaint();
            _minimap.MarkDirtyRepaint();
            UpdateTransport();
        }

        private void Tick()
        {
            if (_preview.IsValid && _preview.IsDone)
                _preview = default;
            if (_attached.IsValid && _attached.IsDone)
                _attached = default;
            Voices.Clear();
            Active.GetVoices(Voices);
            UpdateMeters();
            UpdateTransport();
            _overview?.Tick();
            if (Active.IsValid || Voices.Count > 0)
                RepaintSheet();
        }

        private void UpdateMeters()
        {
            float master = -80f;
            foreach (var kv in _meters)
            {
                float level = -80f;
                foreach (var v in Voices)
                    if (v.sheet == SheetIndex && v.track == kv.Key && v.source != null)
                        level = Mathf.Max(level, Meter.Rms(v.source));
                kv.Value.SetLevel(level);
                master = Mathf.Max(master, level);
            }
            foreach (var v in Voices)
                if (v.source != null && v.sheet != SheetIndex)
                    master = Mathf.Max(master, Meter.Rms(v.source));
            _masterMeter?.SetLevel(master);
        }

        private void UpdateTransport()
        {
            if (_time == null)
                return;
            var a = Active;
            bool playing = a != null && !a.IsDone;
            _play.EnableInClassList("ae-tbtn-on", playing && !a.Paused);
            _pause.EnableInClassList("ae-tbtn-on", playing && a.Paused);
            _state.text = !playing ? "STOPPED" : a.Paused ? "PAUSED" : a.IsSustaining ? "SUSTAINING" : a.IsStopping ? "STOPPING" : _attached.IsValid ? "LIVE" : "PLAYING";
            var sheet = Sheet;
            if (sheet == null)
                _time.text = "—";
            else if (sheet.axis == SheetAxis.Timeline)
            {
                float t = CursorAxis();
                int m = Mathf.FloorToInt(t / 60f);
                _time.text = $"{m}:{t - m * 60f:00.000}";
            }
            else
            {
                var p = Sound.FindParameter(sheet.parameter);
                _time.text = p != null ? $"{p.name} = {p.Describe(CursorAxis())}" : "?";
            }
            _loop.EnableInClassList("ae-tbtn-on", sheet != null && sheet.loop);
            _loop.SetEnabled(sheet != null && sheet.axis == SheetAxis.Timeline);
            _keyOff.style.display = Sound != null && Sound.IsModern && Sound.sheets.Any(s => s.HasSustain) ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public EventParameter DiscreteParameter
        {
            get
            {
                var sheet = Sheet;
                if (sheet == null || sheet.axis != SheetAxis.Parameter)
                    return null;
                var p = Sound.FindParameter(sheet.parameter);
                return p != null && p.Discrete ? p : null;
            }
        }

        public float AxisMin
        {
            get
            {
                var sheet = Sheet;
                if (sheet == null || sheet.axis == SheetAxis.Timeline)
                    return 0f;
                return Sound.FindParameter(sheet.parameter)?.Min ?? 0f;
            }
        }

        public float AxisMax
        {
            get
            {
                var sheet = Sheet;
                if (sheet == null)
                    return 1f;
                if (sheet.axis == SheetAxis.Timeline)
                    return Mathf.Max(1f, sheet.Length);
                return Sound.FindParameter(sheet.parameter)?.Max ?? 1f;
            }
        }

        public float SnapAxis(float axis, bool free)
        {
            if (DiscreteParameter != null)
                return Mathf.Round(axis);
            if (free)
                return axis;
            float step = Gfx.NiceStep(10f / View.ppu);
            return Mathf.Round(axis / step) * step;
        }

        private void Fit()
        {
            float width = Canvas?.contentRect.width ?? 0f;
            if (float.IsNaN(width) || width < 20f || Sheet == null)
                return;
            _fitPending = false;
            float range = Mathf.Max(0.1f, AxisMax - AxisMin) * (Sheet.axis == SheetAxis.Timeline ? 1.15f : 1.04f);
            View.ppu = width / range;
            View.offset = AxisMin - range * 0.02f;
            RepaintSheet();
        }

        public float CursorAxis()
        {
            var sheet = Sheet;
            if (sheet == null)
                return 0f;
            var a = Active;
            if (sheet.axis == SheetAxis.Timeline)
                return a != null ? a.Playhead(SheetIndex) : _scrub;
            if (a != null)
                return a.GetParameter(sheet.parameter);
            return PreviewValue(Sound.FindParameter(sheet.parameter));
        }

        public float PreviewValue(EventParameter p)
        {
            if (p == null)
                return 0f;
            if (Active.IsValid)
                return Active.GetParameter(p.name);
            return _previewValues.TryGetValue(p.name, out var v) ? v : p.Default;
        }

        public void Scrub(float axis)
        {
            var sheet = Sheet;
            if (sheet == null)
                return;
            if (sheet.axis == SheetAxis.Timeline)
            {
                _scrub = Mathf.Max(0f, axis);
                _preview.Seek(SheetIndex, _scrub);
            }
            else
                SetPreviewParameter(Sound.FindParameter(sheet.parameter), axis);
            RepaintSheet();
        }

        public void SetPreviewParameter(EventParameter p, float value)
        {
            if (p == null)
                return;
            value = p.Clamp(value);
            _previewValues[p.name] = value;
            if (p.scope == ParameterScope.Global)
                SetGlobal(p.name, value);
            else if (_preview.IsValid)
                _preview.ForceParameter(p.name, value);
            _overview?.Tick();
            RepaintSheet();
        }

        public void SetGlobal(string name, float value)
        {
            if (Application.isPlaying && AudioManager.instance != null)
                AudioManager.instance.SetGlobalParameter(name, value);
            EventPreview.Shared.Core.SetGlobal(name, value);
        }

        public float GetGlobal(string name)
        {
            if (Application.isPlaying && AudioManager.instance != null)
                return AudioManager.instance.GetGlobalParameter(name);
            return EventPreview.Shared.Core.TryGetGlobal(name, out var v) ? v : 0f;
        }

        public void Play()
        {
            if (Sound == null || !Sound.IsModern)
                return;
            _attached = default;
            if (_preview.IsValid && !_preview.IsDone && _preview.Paused)
            {
                _preview.Paused = false;
                return;
            }
            EventPreview.Shared.StopAll();
            _preview = EventPreview.Shared.Create(Sound);
            foreach (var p in Sound.parameters)
                if (p.scope == ParameterScope.Local && p.builtin == BuiltinParameter.None)
                    _preview.ForceParameter(p.name, _previewValues.TryGetValue(p.name, out var v) ? v : p.Default);
            if (Sheet != null && Sheet.axis == SheetAxis.Timeline && _scrub > 0f)
                _preview.Seek(SheetIndex, _scrub);
            _preview.Start(new AudioParams(timeScale: TimeScaleReaction.Ignore));
            if (_preview.IsRejected)
                ShowNotification(new GUIContent("Max Instances / Cooldown не пустили"), 1.5);
        }

        public void TogglePlay()
        {
            if (Active.IsValid && !Active.IsDone)
                StopPreview(false);
            else
                Play();
        }

        private void TogglePause()
        {
            if (_preview.IsValid && !_preview.IsDone)
                _preview.Paused = !_preview.Paused;
        }

        private void StopButton()
        {
            if (Active.IsValid && !Active.IsDone && !Active.IsStopping)
                StopPreview(false);
            else
            {
                StopPreview(true);
                _scrub = 0f;
                RepaintSheet();
            }
        }

        public void StopPreview(bool immediate)
        {
            if (_attached.IsValid)
            {
                _attached = default;
                return;
            }
            if (!_preview.IsValid)
                return;
            if (immediate)
            {
                _preview.StopImmediate();
                _preview = default;
            }
            else
                _preview.Stop();
        }

        public void Attach(EventInstance instance)
        {
            if (!instance.IsValid || instance.IsDone)
                return;
            if (instance.Sound != Sound)
                SetSound(instance.Sound);
            StopPreview(true);
            _attached = instance;
        }

        private void ToggleLoop()
        {
            var sheet = Sheet;
            if (sheet == null || sheet.axis != SheetAxis.Timeline)
                return;
            Undo.RecordObject(Sound, "Loop");
            sheet.loop = !sheet.loop;
            if (sheet.loop && sheet.LoopEnd <= sheet.loopStart)
            {
                sheet.loopStart = 0f;
                sheet.loopEnd = Mathf.Max(1f, sheet.ContentLength);
            }
            Modified(true);
        }

        private void BuildTabs()
        {
            _tabs.Clear();
            if (Sound == null || !Sound.IsModern)
                return;
            for (int i = 0; i < Sound.sheets.Count; i++)
            {
                int index = i;
                var sheet = Sound.sheets[i];
                var tab = UI.Btn(sheet.axis == SheetAxis.Timeline ? sheet.name : sheet.parameter, () => OpenSheet(index), "ae-tab");
                tab.tooltip = (sheet.axis == SheetAxis.Timeline ? "Timeline" : "Parameter sheet") + $" ({index + 1}) · правый клик — меню";
                if (i == SheetIndex)
                    tab.AddToClassList("ae-tab-on");
                tab.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.button != 1)
                        return;
                    var menu = new GenericMenu();
                    menu.AddItem(new GUIContent("Удалить лист"), false, () =>
                    {
                        SheetIndex = index;
                        DeleteSheet();
                    });
                    menu.ShowAsContext();
                }, TrickleDown.TrickleDown);
                _tabs.Add(tab);
            }
            _tabs.Add(UI.Btn("+", AddSheetMenu, "ae-tab", "ae-tab-add"));
        }

        private void AddSheetMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Timeline Sheet"), false, () => AddSheet(SheetAxis.Timeline, null));
            foreach (var p in Sound.parameters)
            {
                var name = p.name;
                menu.AddItem(new GUIContent("Parameter Sheet/" + name), false, () => AddSheet(SheetAxis.Parameter, name));
            }
            menu.AddSeparator("Parameter Sheet/");
            menu.AddItem(new GUIContent("Parameter Sheet/Новый параметр…"), false, () =>
            {
                var p = AddParameter(null);
                AddSheet(SheetAxis.Parameter, p.name);
            });
            menu.ShowAsContext();
        }

        private void BuildLayout()
        {
            Layout.Clear();
            var sheet = Sheet;
            if (sheet == null)
                return;
            float y = 0f;
            for (int k = 0; k < sheet.tracks.Count; k++)
            {
                var track = sheet.tracks[k];
                Layout.Add(new Row { kind = RowKind.Track, track = k, data = track, y = y, h = TrackHeight });
                y += TrackHeight;
                foreach (var lane in Lanes(track.mods))
                {
                    Layout.Add(new Row { kind = RowKind.Lane, track = k, data = track, lane = lane, y = y, h = LaneHeight });
                    y += LaneHeight;
                }
            }
            Layout.Add(new Row { kind = RowKind.Master, track = -2, y = y, h = MasterHeight });
            y += MasterHeight;
            foreach (var lane in Lanes(Sound.eventMods))
            {
                Layout.Add(new Row { kind = RowKind.MasterLane, track = -2, lane = lane, y = y, h = LaneHeight });
                y += LaneHeight;
            }
        }

        public IEnumerable<AutomationMod> Lanes(List<SoundMod> mods)
        {
            var sheet = Sheet;
            if (mods == null || sheet == null)
                yield break;
            foreach (var m in mods)
                if (m is AutomationMod a && (sheet.axis == SheetAxis.Timeline ? string.IsNullOrEmpty(a.parameter) : a.parameter == sheet.parameter))
                    yield return a;
        }

        public string SheetPath => $"sheets.Array.data[{SheetIndex}]";
        public string TrackPath(int k) => $"{SheetPath}.tracks.Array.data[{k}]";

        private void BuildHeaders()
        {
            _headers.Clear();
            _meters.Clear();
            _masterMeter = null;
            if (Sheet == null || SO == null)
                return;
            SO.Update();
            foreach (var row in Layout)
            {
                var el = row.kind switch
                {
                    RowKind.Track => TrackHeader(row),
                    RowKind.Master => MasterHeader(row),
                    _ => LaneHeader(row)
                };
                el.style.height = row.h;
                _headers.Add(el);
            }
            _headers.Add(NewTrackFiller());
            _headers.Bind(SO);
        }

        private VisualElement NewTrackFiller()
        {
            var filler = new VisualElement();
            filler.AddToClassList("ae-filler");
            var ghost = UI.Btn("+ Add Audio Track", AddTrack, "ae-ghost-track");
            ghost.style.height = TrackHeight;
            ghost.tooltip = "Или двойной клик по пустому месту таймлайна / перетащи туда клип";
            filler.Add(ghost);
            filler.RegisterCallback<PointerDownEvent>(e =>
            {
                FocusRoot();
                if (e.button == 1)
                {
                    var menu = new GenericMenu();
                    menu.AddItem(new GUIContent("Add Audio Track"), false, AddTrack);
                    menu.ShowAsContext();
                }
                else if (e.clickCount == 2)
                    AddTrack();
                else
                    Select(-1, null);
            });
            return filler;
        }

        private VisualElement TrackHeader(Row row)
        {
            int k = row.track;
            var track = row.data;
            var el = new VisualElement();
            el.AddToClassList("ae-track");
            if (SelTrack == k && SelInstrument == null && SelLane == null)
                el.AddToClassList("ae-track-on");
            var left = new VisualElement();
            left.AddToClassList("ae-track-left");
            var name = UI.Lbl(track.name, "ae-track-name");
            name.tooltip = "Двойной клик — переименовать";
            name.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.clickCount != 2)
                    return;
                var field = new TextField { value = track.name };
                field.AddToClassList("ae-rename");
                left.Insert(0, field);
                name.style.display = DisplayStyle.None;
                field.Focus();
                field.RegisterCallback<FocusOutEvent>(_ =>
                {
                    Undo.RecordObject(Sound, "Rename track");
                    track.name = string.IsNullOrWhiteSpace(field.value) ? track.name : field.value;
                    Modified(true);
                });
                field.RegisterCallback<KeyDownEvent>(ke =>
                {
                    if (ke.keyCode == KeyCode.Return || ke.keyCode == KeyCode.KeypadEnter)
                        FocusRoot();
                });
                e.StopPropagation();
            });
            left.Add(name);
            var ms = new VisualElement();
            ms.AddToClassList("ae-ms-col");
            ms.Add(TrackToggle("SOLO", track.solo, () => track.solo = !track.solo, "ae-solo-on"));
            ms.Add(TrackToggle("MUTE", track.mute, () => track.mute = !track.mute, "ae-mute-on"));
            left.Add(ms);
            el.Add(left);
            var knob = new Knob(null, KnobMode.Decibel, reset: 1f) { bindingPath = TrackPath(k) + ".volume" };
            knob.AddToClassList("ae-knob-small");
            el.Add(knob);
            var meter = new Meter();
            _meters[k] = meter;
            el.Add(meter);
            el.RegisterCallback<PointerDownEvent>(e =>
            {
                FocusRoot();
                if (e.button == 1)
                {
                    var menu = new GenericMenu();
                    foreach (AutomationTarget t in System.Enum.GetValues(typeof(AutomationTarget)))
                    {
                        var target = t;
                        menu.AddItem(new GUIContent("Добавить автоматизацию/" + t), false, () => AddLane(k, target));
                    }
                    menu.AddItem(new GUIContent("Вверх"), false, () => MoveTrack(k, -1));
                    menu.AddItem(new GUIContent("Вниз"), false, () => MoveTrack(k, 1));
                    menu.AddItem(new GUIContent("Add Audio Track"), false, AddTrack);
                    menu.AddSeparator("");
                    menu.AddItem(new GUIContent("Удалить дорожку"), false, () =>
                    {
                        Select(k, null);
                        DeleteSelection();
                    });
                    menu.ShowAsContext();
                }
                else
                    Select(k, null);
            });
            return el;
        }

        private VisualElement MasterHeader(Row row)
        {
            var el = new VisualElement();
            el.AddToClassList("ae-track");
            el.AddToClassList("ae-master");
            if (SelTrack == -2 && SelLane == null)
                el.AddToClassList("ae-track-on");
            var left = new VisualElement();
            left.AddToClassList("ae-track-left");
            left.Add(UI.Lbl("Master", "ae-track-name"));
            el.Add(left);
            var knob = new Knob(null, KnobMode.Decibel, reset: 1f) { bindingPath = "volume" };
            knob.AddToClassList("ae-knob-small");
            el.Add(knob);
            _masterMeter = new Meter();
            el.Add(_masterMeter);
            el.RegisterCallback<PointerDownEvent>(e =>
            {
                FocusRoot();
                if (e.button == 1)
                {
                    var menu = new GenericMenu();
                    foreach (AutomationTarget t in System.Enum.GetValues(typeof(AutomationTarget)))
                    {
                        var target = t;
                        menu.AddItem(new GUIContent("Добавить автоматизацию/" + t), false, () => AddLane(-2, target));
                    }
                    menu.AddItem(new GUIContent("Add Audio Track"), false, AddTrack);
                    menu.ShowAsContext();
                }
                else
                    Select(-2, null);
            });
            return el;
        }

        private VisualElement LaneHeader(Row row)
        {
            var el = new VisualElement();
            el.AddToClassList("ae-lane");
            if (row.lane == SelLane)
                el.AddToClassList("ae-track-on");
            el.style.borderLeftColor = Gfx.AutomationColor(row.lane.target);
            el.Add(UI.Lbl(row.lane.target.ToString(), "ae-lane-name"));
            var current = UI.Lbl(row.lane.points.Count > 0 ? AutomationMod.Format(row.lane.target, row.lane.Evaluate(CursorAxis())) : "", "ae-lane-value");
            el.Add(current);
            int track = row.kind == RowKind.MasterLane ? -2 : row.track;
            var close = UI.Btn("✕", () => RemoveLane(track, row.lane), "ae-icon");
            close.tooltip = "Удалить полосу";
            el.Add(close);
            el.RegisterCallback<PointerDownEvent>(_ =>
            {
                FocusRoot();
                SelectLane(track, row.lane);
            });
            return el;
        }

        private Button TrackToggle(string text, bool on, System.Action toggle, string onClass)
        {
            var b = UI.Btn(text, () =>
            {
                Undo.RecordObject(Sound, text);
                toggle();
                Modified(false, true);
                BuildHeaders();
            }, "ae-ms");
            if (on)
                b.AddToClassList(onClass);
            return b;
        }

        private void BuildDeck()
        {
            if (_deck == null)
                return;
            DeckBuilder.Build(this, _deck);
        }

        public void Select(int track, Instrument inst)
        {
            SelTrack = track;
            SelInstrument = inst;
            SelMarker = null;
            SelLane = null;
            SelParameter = null;
            BuildHeaders();
            BuildDeck();
            RepaintSheet();
        }

        public void SelectMarker(LogicMarker marker)
        {
            ClearSelection();
            SelMarker = marker;
            BuildHeaders();
            BuildDeck();
            RepaintSheet();
        }

        public void SelectLane(int track, AutomationMod lane)
        {
            ClearSelection();
            SelTrack = track;
            SelLane = lane;
            BuildHeaders();
            BuildDeck();
            RepaintSheet();
        }

        public void SelectParameter(EventParameter parameter)
        {
            ClearSelection();
            SelParameter = parameter;
            BuildHeaders();
            BuildDeck();
            _overview?.Rebuild();
            RepaintSheet();
        }

        private bool _modifying;

        public void Modified(bool structural, bool final = false)
        {
            if (Sound == null || _modifying)
                return;
            _modifying = true;
            try
            {
                ModifiedInner(structural, final);
            }
            finally
            {
                _modifying = false;
            }
        }

        private void ModifiedInner(bool structural, bool final)
        {
            EditorUtility.SetDirty(Sound);
            if (structural)
            {
                StopPreview(true);
                SO.Update();
                if (Sheet == null && Sound.IsModern)
                    SheetIndex = 0;
                BuildTabs();
                BuildLayout();
                BuildHeaders();
                BuildDeck();
                _overview?.Rebuild();
                _logicRow.style.display = Sheet != null && Sheet.axis == SheetAxis.Timeline ? DisplayStyle.Flex : DisplayStyle.None;
            }
            else if (final)
            {
                SO.Update();
                BuildHeaders();
            }
            RepaintSheet();
        }

        public void EditedFromDeck()
        {
            if (Sound == null)
                return;
            EditorUtility.SetDirty(Sound);
            RepaintSheet();
        }

        public void ParameterEdited(EventParameter p)
        {
            if (p != null && !string.IsNullOrEmpty(p.preset))
            {
                var bank = AssetDatabase.LoadAssetAtPath<AudioParameterBank>(EventSoundMigration.BankPath);
                var preset = bank != null ? bank.Find(p.preset) : null;
                if (preset != null)
                {
                    Undo.RecordObject(bank, "Edit preset");
                    preset.CopyDefinition(p);
                    EditorUtility.SetDirty(bank);
                    AudioParameterSync.SyncAll(bank);
                }
            }
            AudioParameterCatalog.Invalidate();
            Modified(false, true);
            BuildTabs();
            BuildLayout();
            BuildHeaders();
            _overview?.Rebuild();
            RepaintSheet();
        }

        public void AddInstrument(int track, Instrument inst, float at, bool fit = false)
        {
            var sheet = Sheet;
            if (sheet == null || track < 0 || track >= sheet.tracks.Count)
                return;
            Undo.RecordObject(Sound, "Add instrument");
            inst.start = Mathf.Max(AxisMin, at);
            var param = sheet.axis == SheetAxis.Parameter ? Sound.FindParameter(sheet.parameter) : null;
            if (param != null && param.Discrete)
            {
                inst.start = Mathf.Floor(inst.start);
                inst.length = 1f;
                inst.playToEnd = true;
            }
            else if (sheet.axis == SheetAxis.Parameter)
            {
                inst.length = Mathf.Max(0.01f, (AxisMax - AxisMin) * 0.25f);
                inst.loop = inst is not CommandInstrument;
            }
            else
                inst.length = fit || inst is SingleInstrument { clip: not null } || inst is NestedEventInstrument || inst is CommandInstrument || inst is ScattererInstrument ? inst.NaturalLength : 1f;
            sheet.tracks[track].instruments.Add(inst);
            ClearSelection();
            SelTrack = track;
            SelInstrument = inst;
            Modified(true);
        }

        public void AddTrack()
        {
            var sheet = Sheet;
            if (sheet == null)
                return;
            Undo.RecordObject(Sound, "Add track");
            sheet.tracks.Add(new EventTrack { name = $"Audio {sheet.tracks.Count + 1}" });
            Modified(true);
        }

        private void MoveTrack(int index, int dir)
        {
            var sheet = Sheet;
            int to = index + dir;
            if (sheet == null || to < 0 || to >= sheet.tracks.Count)
                return;
            Undo.RecordObject(Sound, "Move track");
            (sheet.tracks[index], sheet.tracks[to]) = (sheet.tracks[to], sheet.tracks[index]);
            ClearSelection();
            SelTrack = to;
            Modified(true);
        }

        public void AddLane(int track, AutomationTarget target)
        {
            var sheet = Sheet;
            if (sheet == null)
                return;
            var mods = track == -2 ? Sound.eventMods : track >= 0 && track < sheet.tracks.Count ? sheet.tracks[track].mods : null;
            if (mods == null)
                return;
            string parameter = sheet.axis == SheetAxis.Timeline ? "" : sheet.parameter;
            if (mods.OfType<AutomationMod>().Any(a => a.target == target && (a.parameter ?? "") == parameter))
                return;
            Undo.RecordObject(Sound, "Add automation");
            var lane = new AutomationMod { target = target, parameter = parameter };
            mods.Add(lane);
            ClearSelection();
            SelTrack = track;
            SelLane = lane;
            Modified(true);
        }

        public void RemoveLane(int track, AutomationMod lane)
        {
            var sheet = Sheet;
            var mods = track == -2 ? Sound.eventMods : sheet != null && track >= 0 && track < sheet.tracks.Count ? sheet.tracks[track].mods : null;
            if (mods == null)
                return;
            Undo.RecordObject(Sound, "Remove automation");
            mods.Remove(lane);
            if (SelLane == lane)
                SelLane = null;
            Modified(true);
        }

        public void AddMarker(MarkerKind kind, float at)
        {
            var sheet = Sheet;
            if (sheet == null || sheet.axis != SheetAxis.Timeline)
                return;
            Undo.RecordObject(Sound, "Add marker");
            sheet.markers ??= new List<LogicMarker>();
            var m = new LogicMarker { kind = kind, position = Mathf.Max(0f, at) };
            if (kind == MarkerKind.Destination)
            {
                char c = 'A';
                while (sheet.markers.Any(x => x.kind == MarkerKind.Destination && x.name == c.ToString()))
                    c++;
                m.name = c.ToString();
            }
            else
            {
                m.name = "";
                m.destination = sheet.markers.FirstOrDefault(x => x.kind == MarkerKind.Destination)?.name;
            }
            sheet.markers.Add(m);
            ClearSelection();
            SelMarker = m;
            Modified(true);
        }

        public void SetLoopRegion(float at)
        {
            var sheet = Sheet;
            if (sheet == null)
                return;
            Undo.RecordObject(Sound, "Loop region");
            sheet.loop = true;
            sheet.loopStart = Mathf.Max(0f, at);
            sheet.loopEnd = Mathf.Max(sheet.loopStart + 0.1f, sheet.ContentLength > at ? sheet.ContentLength : at + 1f);
            Modified(true);
        }

        public void ClearLoop()
        {
            var sheet = Sheet;
            if (sheet == null)
                return;
            Undo.RecordObject(Sound, "Loop region");
            sheet.loop = false;
            Modified(true);
        }

        public void AddSheet(SheetAxis axis, string parameter)
        {
            if (Sound == null)
                return;
            Undo.RecordObject(Sound, "Add sheet");
            var sheet = new EventSheet { axis = axis, name = axis == SheetAxis.Timeline ? "Timeline" : parameter };
            if (axis == SheetAxis.Parameter)
            {
                if (string.IsNullOrEmpty(parameter))
                    parameter = AddParameter(null).name;
                sheet.parameter = parameter;
                sheet.name = parameter;
            }
            sheet.tracks.Add(new EventTrack());
            Sound.sheets.Add(sheet);
            SheetIndex = Sound.sheets.Count - 1;
            ClearSelection();
            _fitPending = true;
            Modified(true);
            Fit();
        }

        private void DeleteSheet()
        {
            var sheet = Sheet;
            if (sheet == null)
                return;
            if (sheet.tracks.Any(t => t.instruments.Count > 0) && !EditorUtility.DisplayDialog("Лист", $"Удалить лист «{sheet.name}» со всеми блоками?", "Удалить", "Отмена"))
                return;
            Undo.RecordObject(Sound, "Delete sheet");
            Sound.sheets.RemoveAt(SheetIndex);
            if (Sound.sheets.Count == 0)
            {
                var timeline = new EventSheet();
                timeline.tracks.Add(new EventTrack());
                Sound.sheets.Add(timeline);
            }
            SheetIndex = Mathf.Clamp(SheetIndex - 1, 0, Sound.sheets.Count - 1);
            ClearSelection();
            _fitPending = true;
            Modified(true);
        }

        public EventParameter AddParameter(EventParameter template)
        {
            Undo.RecordObject(Sound, "Add parameter");
            EventParameter p;
            if (template != null)
            {
                p = template.Clone();
                p.preset = template.name;
            }
            else
            {
                string name = "parameter";
                int n = 1;
                while (Sound.ParameterIndex(name) >= 0)
                    name = "parameter" + ++n;
                p = new EventParameter { name = name };
            }
            if (Sound.ParameterIndex(p.name) >= 0)
                return Sound.FindParameter(p.name);
            Sound.parameters.Add(p);
            AudioParameterCatalog.Invalidate();
            ClearSelection();
            SelParameter = p;
            Modified(true);
            return p;
        }

        public void AddBuiltin(BuiltinParameter builtin)
        {
            var p = AddParameter(null);
            Undo.RecordObject(Sound, "Builtin parameter");
            p.builtin = builtin;
            p.name = builtin.ToString().ToLower();
            (p.min, p.max) = builtin switch
            {
                BuiltinParameter.Distance => (0f, Sound.spatial.maxDistance),
                BuiltinParameter.Speed => (0f, 20f),
                BuiltinParameter.Direction => (-180f, 180f),
                _ => (-10f, 10f)
            };
            ParameterEdited(p);
        }

        public void DeleteParameter(EventParameter p)
        {
            if (p == null)
                return;
            bool used = Sound.sheets.Any(s => s.axis == SheetAxis.Parameter && s.parameter == p.name);
            if (used && !EditorUtility.DisplayDialog("Параметр", $"На параметре «{p.name}» есть лист. Удалить и параметр, и лист?", "Удалить", "Отмена"))
                return;
            Undo.RecordObject(Sound, "Delete parameter");
            Sound.sheets.RemoveAll(s => s.axis == SheetAxis.Parameter && s.parameter == p.name);
            if (Sound.sheets.Count == 0)
            {
                var timeline = new EventSheet();
                timeline.tracks.Add(new EventTrack());
                Sound.sheets.Add(timeline);
            }
            Sound.parameters.Remove(p);
            SheetIndex = Mathf.Clamp(SheetIndex, 0, Sound.sheets.Count - 1);
            ClearSelection();
            Modified(true);
        }

        public void RenameParameter(EventParameter p, string name)
        {
            if (p == null || string.IsNullOrWhiteSpace(name) || name == p.name || Sound.ParameterIndex(name) >= 0)
                return;
            Undo.RecordObject(Sound, "Rename parameter");
            string old = p.name;
            foreach (var s in Sound.sheets)
            {
                if (s.parameter == old)
                {
                    s.parameter = name;
                    if (s.name == old)
                        s.name = name;
                }
                foreach (var m in s.markers ?? new List<LogicMarker>())
                    if (m.conditionParameter == old)
                        m.conditionParameter = name;
                foreach (var t in s.tracks)
                {
                    foreach (var a in t.mods.OfType<AutomationMod>())
                        if (a.parameter == old)
                            a.parameter = name;
                    foreach (var i in t.instruments)
                        foreach (var a in i.mods.OfType<AutomationMod>())
                            if (a.parameter == old)
                                a.parameter = name;
                }
            }
            foreach (var a in Sound.eventMods.OfType<AutomationMod>())
                if (a.parameter == old)
                    a.parameter = name;
            p.name = name;
            if (_previewValues.Remove(old, out var v))
                _previewValues[name] = v;
            Modified(true);
        }

        public void DeleteSelection()
        {
            var sheet = Sheet;
            if (sheet == null)
                return;
            if (SelMarker != null)
            {
                Undo.RecordObject(Sound, "Delete marker");
                sheet.markers.Remove(SelMarker);
                SelMarker = null;
                Modified(true);
                return;
            }
            if (SelLane != null)
            {
                RemoveLane(SelTrack, SelLane);
                return;
            }
            if (SelTrack < 0 || SelTrack >= sheet.tracks.Count)
                return;
            var track = sheet.tracks[SelTrack];
            if (SelInstrument != null)
            {
                Undo.RecordObject(Sound, "Delete instrument");
                track.instruments.Remove(SelInstrument);
                SelInstrument = null;
            }
            else
            {
                if (track.instruments.Count > 0 && !EditorUtility.DisplayDialog("Дорожка", $"Удалить дорожку «{track.name}» со всеми блоками?", "Удалить", "Отмена"))
                    return;
                Undo.RecordObject(Sound, "Delete track");
                sheet.tracks.RemoveAt(SelTrack);
                SelTrack = -1;
            }
            Modified(true);
        }

        public void DuplicateSelected()
        {
            var sheet = Sheet;
            if (sheet == null || SelInstrument == null || SelTrack < 0)
                return;
            Undo.RecordObject(Sound, "Duplicate instrument");
            var copy = Clone(SelInstrument);
            copy.start = SelInstrument.End;
            sheet.tracks[SelTrack].instruments.Add(copy);
            SelInstrument = copy;
            Modified(true);
        }

        public void FitToClip(Instrument inst)
        {
            if (inst == null)
                return;
            Undo.RecordObject(Sound, "Fit to clip");
            inst.length = inst.NaturalLength;
            Modified(true);
        }

        public void ConvertToMulti(int track, Instrument inst)
        {
            var sheet = Sheet;
            if (sheet == null || inst is not SingleInstrument single)
                return;
            Undo.RecordObject(Sound, "Convert to multi");
            var multi = new MultiInstrument();
            foreach (var f in typeof(Instrument).GetFields(BindingFlags.Instance | BindingFlags.Public))
                f.SetValue(multi, f.GetValue(single));
            if (single.clip != null)
                multi.playlist.Add(new PlaylistEntry(single.clip));
            var list = sheet.tracks[track].instruments;
            list[list.IndexOf(single)] = multi;
            SelInstrument = multi;
            Modified(true);
        }

        private void AddFirstTimeline()
        {
            if (Sound == null || Sound.IsModern)
                return;
            Undo.RecordObject(Sound, "Add timeline");
            var sheet = new EventSheet();
            sheet.tracks.Add(new EventTrack());
            Sound.sheets.Add(sheet);
            EditorUtility.SetDirty(Sound);
            SO = new SerializedObject(Sound);
            SheetIndex = 0;
            _fitPending = true;
            RebuildAll();
            _browser?.Refresh();
        }

        public void CreateEvent(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder))
                folder = AssetDatabase.IsValidFolder(DefaultFolder) ? DefaultFolder : "Assets";
            var path = AssetDatabase.GenerateUniqueAssetPath(folder + "/New Event.asset");
            var sound = CreateInstance<EventSound>();
            var sheet = new EventSheet();
            sheet.tracks.Add(new EventTrack());
            sound.sheets.Add(sheet);
            AssetDatabase.CreateAsset(sound, path);
            AssetDatabase.SaveAssets();
            _browser?.Refresh();
            SetSound(sound);
        }

        private static Instrument Clone(Instrument source)
        {
            var copy = (Instrument)MemberwiseCloneOf(source);
            copy.mods = source.mods.Select(m => m == null ? null : CloneMod(m)).ToList();
            switch (copy)
            {
                case MultiInstrument multi:
                    multi.playlist = ((MultiInstrument)source).Entries.Select(e => new PlaylistEntry(e.clip) { weight = e.weight, volume = e.volume, pitch = e.pitch }).ToList();
                    break;
                case ScattererInstrument sc:
                    sc.playlist = ((ScattererInstrument)source).playlist.Select(e => new PlaylistEntry(e.clip) { weight = e.weight, volume = e.volume, pitch = e.pitch }).ToList();
                    break;
            }
            return copy;
        }

        private static SoundMod CloneMod(SoundMod mod)
        {
            var copy = (SoundMod)MemberwiseCloneOf(mod);
            switch (copy)
            {
                case ParameterCurveMod curve:
                    curve.curve = new AnimationCurve(((ParameterCurveMod)mod).curve.keys);
                    break;
                case AutomationMod auto:
                    auto.points = new List<Vector2>(((AutomationMod)mod).points);
                    break;
            }
            return copy;
        }

        private static object MemberwiseCloneOf(object o) =>
            typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(o, null);
    }

    [CustomEditor(typeof(EventSound), true)]
    public sealed class EventSoundOpenButton : Sirenix.OdinInspector.Editor.OdinEditor
    {
        public override void OnInspectorGUI()
        {
            if (GUILayout.Button("Открыть в Audio Events", GUILayout.Height(26)))
                AudioEventsWindow.Open((EventSound)target);
            base.OnInspectorGUI();
        }
    }
}
