using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace AudioEvents
{
    public sealed class SheetView
    {
        public float offset;
        public float ppu = 120f;

        public float ToX(float axis) => (axis - offset) * ppu;
        public float ToAxis(float x) => x / ppu + offset;
    }

    public enum RowKind
    {
        Track,
        Lane,
        Master,
        MasterLane
    }

    public sealed class Row
    {
        public RowKind kind;
        public int track;
        public EventTrack data;
        public AutomationMod lane;
        public float y;
        public float h;

        public bool IsLane => kind == RowKind.Lane || kind == RowKind.MasterLane;
        public float Bottom => y + h;
    }

    public sealed class RulerElement : VisualElement
    {
        private readonly AudioEventsWindow _w;
        private bool _drag;

        public RulerElement(AudioEventsWindow w)
        {
            _w = w;
            AddToClassList("ae-ruler");
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(e =>
            {
                _w.FocusRoot();
                if (e.button != 0)
                    return;
                _drag = true;
                this.CapturePointer(e.pointerId);
                _w.Scrub(_w.View.ToAxis(e.localPosition.x));
            });
            RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_drag)
                    _w.Scrub(_w.View.ToAxis(e.localPosition.x));
            });
            RegisterCallback<PointerUpEvent>(e =>
            {
                _drag = false;
                this.ReleasePointer(e.pointerId);
            });
            RegisterCallback<WheelEvent>(e => _w.Canvas.Wheel(e), TrickleDown.TrickleDown);
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var sheet = _w.Sheet;
            var p = mgc.painter2D;
            var r = contentRect;
            Gfx.Rect(p, r, Gfx.RulerBack);
            if (sheet == null)
                return;
            var v = _w.View;
            var labeled = _w.DiscreteParameter;
            if (labeled != null)
            {
                for (int i = Mathf.RoundToInt(labeled.Min); i < Mathf.RoundToInt(labeled.Max); i++)
                {
                    float x0 = v.ToX(i), x1 = v.ToX(i + 1);
                    Gfx.Rect(p, new Rect(Mathf.Round(x0), 0, 1, r.height), new Color(1, 1, 1, 0.25f));
                    if (x1 - x0 > 30)
                        mgc.DrawText(Gfx.Fit(labeled.LabelAt(i), x1 - x0 - 8, 10), new Vector2(x0 + 5, 5), 10, i < 0 ? new Color(1, 1, 1, 0.4f) : Gfx.Text);
                }
            }
            else
            {
                float step = Gfx.NiceStep(90f / v.ppu);
                float minor = step / 5f;
                float first = Mathf.Floor(v.offset / minor) * minor;
                for (int n = 0; n < 4000; n++)
                {
                    float a = first + n * minor;
                    if (v.ToX(a) >= r.width)
                        break;
                    float x = Mathf.Round(v.ToX(a));
                    if (x < 0)
                        continue;
                    bool major = Mathf.Abs(a / step - Mathf.Round(a / step)) < 0.01f;
                    Gfx.Rect(p, new Rect(x, major ? 0 : r.height - 5, 1, major ? r.height : 5), new Color(1, 1, 1, major ? 0.3f : 0.15f));
                    if (major)
                        mgc.DrawText(sheet.axis == SheetAxis.Timeline ? Gfx.Time(a, step) : Gfx.Format(a, step), new Vector2(x + 4, 4), 10, Gfx.Text);
                }
                float minX = v.ToX(_w.AxisMin);
                if (minX > 0)
                    Gfx.Rect(p, new Rect(0, 0, minX, r.height), new Color(0, 0, 0, 0.3f));
            }
            Gfx.Rect(p, new Rect(0, r.height - 1, r.width, 1), Gfx.Line);
            float cx = Mathf.Round(v.ToX(_w.CursorAxis()));
            Gfx.Tri(p, new Vector2(cx - 6, 0), new Vector2(cx + 6, 0), new Vector2(cx, 9), Gfx.Cursor);
            Gfx.Rect(p, new Rect(cx, 0, 1, r.height), Gfx.Cursor);
        }
    }

    public sealed class LogicTrackElement : VisualElement
    {
        private enum Drag
        {
            None,
            Marker,
            RegionEnd,
            LoopStart,
            LoopEnd,
            LoopMove
        }

        private readonly AudioEventsWindow _w;
        private Drag _drag;
        private LogicMarker _marker;
        private float _grab;
        private float _origA;
        private float _origB;
        private bool _undo;

        public LogicTrackElement(AudioEventsWindow w)
        {
            _w = w;
            AddToClassList("ae-logic");
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<WheelEvent>(e => _w.Canvas.Wheel(e), TrickleDown.TrickleDown);
        }

        private const float LoopBand = 6f;

        private void OnDown(PointerDownEvent e)
        {
            _w.FocusRoot();
            var sheet = _w.Sheet;
            if (sheet == null || sheet.axis != SheetAxis.Timeline)
                return;
            float axis = _w.View.ToAxis(e.localPosition.x);
            if (e.button == 1)
            {
                Menu(sheet, Hit(e.localPosition), _w.SnapAxis(axis, false));
                return;
            }
            if (e.button != 0)
                return;
            var v = _w.View;
            _grab = axis;
            _undo = false;
            if (sheet.loop && e.localPosition.y >= contentRect.height - LoopBand - 2)
            {
                float a = v.ToX(sheet.loopStart), b = v.ToX(sheet.LoopEnd);
                if (Mathf.Abs(e.localPosition.x - a) < 6)
                    _drag = Drag.LoopStart;
                else if (Mathf.Abs(e.localPosition.x - b) < 6)
                    _drag = Drag.LoopEnd;
                else if (e.localPosition.x > a && e.localPosition.x < b)
                    _drag = Drag.LoopMove;
                _origA = sheet.loopStart;
                _origB = sheet.LoopEnd;
                if (_drag != Drag.None)
                {
                    this.CapturePointer(e.pointerId);
                    return;
                }
            }
            var m = Hit(e.localPosition);
            _w.SelectMarker(m);
            if (m == null)
                return;
            _marker = m;
            _origA = m.position;
            _origB = m.length;
            _drag = m.kind == MarkerKind.TransitionRegion && Mathf.Abs(e.localPosition.x - v.ToX(m.End)) < 6 ? Drag.RegionEnd : Drag.Marker;
            this.CapturePointer(e.pointerId);
        }

        private void OnMove(PointerMoveEvent e)
        {
            if (_drag == Drag.None)
                return;
            var sheet = _w.Sheet;
            if (!_undo)
            {
                Undo.RecordObject(_w.Sound, "Logic track");
                _undo = true;
            }
            float d = _w.SnapAxis(_w.View.ToAxis(e.localPosition.x) - _grab, e.altKey);
            switch (_drag)
            {
                case Drag.Marker:
                    _marker.position = Mathf.Max(0f, _origA + d);
                    break;
                case Drag.RegionEnd:
                    _marker.length = Mathf.Max(0.01f, _origB + d);
                    break;
                case Drag.LoopStart:
                    sheet.loopStart = Mathf.Clamp(_origA + d, 0f, _origB - 0.01f);
                    sheet.loopEnd = _origB;
                    break;
                case Drag.LoopEnd:
                    sheet.loopEnd = Mathf.Max(_origA + 0.01f, _origB + d);
                    break;
                case Drag.LoopMove:
                    float s = Mathf.Max(0f, _origA + d);
                    sheet.loopStart = s;
                    sheet.loopEnd = s + (_origB - _origA);
                    break;
            }
            _w.Modified(false);
        }

        private void OnUp(PointerUpEvent e)
        {
            if (_drag == Drag.None)
                return;
            _drag = Drag.None;
            this.ReleasePointer(e.pointerId);
            if (_undo)
                _w.Modified(false, true);
        }

        private LogicMarker Hit(Vector2 pos)
        {
            var sheet = _w.Sheet;
            if (sheet?.markers == null)
                return null;
            var v = _w.View;
            for (int i = sheet.markers.Count - 1; i >= 0; i--)
            {
                var m = sheet.markers[i];
                float x0 = v.ToX(m.position);
                float x1 = m.kind == MarkerKind.TransitionRegion ? v.ToX(m.End) : x0 + LabelWidth(m);
                if (pos.x >= x0 - 4 && pos.x <= x1 + 4)
                    return m;
            }
            return null;
        }

        private static float LabelWidth(LogicMarker m) => 12f + Gfx.TextWidth(MarkerText(m), 10);

        public static string MarkerText(LogicMarker m) => m.kind switch
        {
            MarkerKind.Destination => m.name,
            MarkerKind.Sustain => "Sustain",
            _ => "→ " + (string.IsNullOrEmpty(m.destination) ? "?" : m.destination) + (string.IsNullOrEmpty(m.conditionParameter) ? "" : " ⚑")
        };

        private void Menu(EventSheet sheet, LogicMarker hit, float at)
        {
            var menu = new GenericMenu();
            if (hit != null)
            {
                _w.SelectMarker(hit);
                menu.AddItem(new GUIContent("Удалить маркер"), false, _w.DeleteSelection);
                menu.AddSeparator("");
            }
            menu.AddItem(new GUIContent("Destination Marker"), false, () => _w.AddMarker(MarkerKind.Destination, at));
            menu.AddItem(new GUIContent("Sustain Point"), false, () => _w.AddMarker(MarkerKind.Sustain, at));
            menu.AddItem(new GUIContent("Transition Marker"), false, () => _w.AddMarker(MarkerKind.Transition, at));
            menu.AddItem(new GUIContent("Transition Region"), false, () => _w.AddMarker(MarkerKind.TransitionRegion, at));
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Loop Region здесь"), false, () => _w.SetLoopRegion(at));
            if (sheet.loop)
                menu.AddItem(new GUIContent("Убрать Loop Region"), false, _w.ClearLoop);
            menu.ShowAsContext();
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            var r = contentRect;
            Gfx.Rect(p, r, Gfx.LogicBack);
            var sheet = _w.Sheet;
            if (sheet == null || sheet.axis != SheetAxis.Timeline)
            {
                Gfx.Rect(p, new Rect(0, r.height - 1, r.width, 1), Gfx.Line);
                return;
            }
            var v = _w.View;
            if (sheet.loop)
            {
                float a = v.ToX(sheet.loopStart), b = v.ToX(sheet.LoopEnd);
                Gfx.Rect(p, new Rect(a, r.height - LoopBand - 1, b - a, LoopBand), Gfx.Loop);
                Gfx.Tri(p, new Vector2(a, r.height - LoopBand - 4), new Vector2(a + 6, r.height - 4), new Vector2(a, r.height - 1), Gfx.Loop);
                Gfx.Tri(p, new Vector2(b, r.height - LoopBand - 4), new Vector2(b - 6, r.height - 4), new Vector2(b, r.height - 1), Gfx.Loop);
            }
            if (sheet.markers != null)
                foreach (var m in sheet.markers)
                {
                    var col = Gfx.MarkerColor(m.kind);
                    bool sel = m == _w.SelMarker;
                    float x = Mathf.Round(v.ToX(m.position));
                    string text = MarkerText(m);
                    float top = 2f, h = r.height - LoopBand - 5f;
                    if (m.kind == MarkerKind.TransitionRegion)
                    {
                        float x1 = v.ToX(m.End);
                        var band = col;
                        band.a = 0.35f;
                        Gfx.Rect(p, new Rect(x, top, x1 - x, h), band);
                        Gfx.Rect(p, new Rect(x, top, 2, h), col);
                        Gfx.Rect(p, new Rect(x1 - 2, top, 2, h), col);
                        mgc.DrawText(Gfx.Fit(text, x1 - x - 8, 10), new Vector2(x + 5, top + 2), 10, Color.white);
                    }
                    else
                    {
                        float w = LabelWidth(m);
                        Gfx.Rect(p, new Rect(x, top, w, h), col);
                        Gfx.Rect(p, new Rect(x, top, 1.5f, r.height - top), col);
                        mgc.DrawText(text, new Vector2(x + 6, top + 2), 10, m.kind == MarkerKind.Sustain ? Color.black : Color.white);
                    }
                    if (sel)
                        Gfx.Frame(p, new Rect(x - 1, top - 1, (m.kind == MarkerKind.TransitionRegion ? v.ToX(m.End) - x : LabelWidth(m)) + 2, h + 2), Gfx.Selection, 1.5f);
                }
            Gfx.Rect(p, new Rect(0, r.height - 1, r.width, 1), Gfx.Line);
            float cx = Mathf.Round(v.ToX(_w.CursorAxis()));
            Gfx.Rect(p, new Rect(cx, 0, 1, r.height), Gfx.Cursor);
        }
    }

    public sealed class OverviewStrip : VisualElement
    {
        private readonly AudioEventsWindow _w;
        private bool _drag;

        public OverviewStrip(AudioEventsWindow w)
        {
            _w = w;
            AddToClassList("ae-minimap");
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(e =>
            {
                _drag = true;
                this.CapturePointer(e.pointerId);
                Jump(e.localPosition.x);
            });
            RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_drag)
                    Jump(e.localPosition.x);
            });
            RegisterCallback<PointerUpEvent>(e =>
            {
                _drag = false;
                this.ReleasePointer(e.pointerId);
            });
        }

        private (float min, float max) Range()
        {
            float visible = _w.Canvas.contentRect.width / _w.View.ppu;
            float min = Mathf.Min(_w.AxisMin, _w.View.offset);
            float max = Mathf.Max(_w.AxisMax, _w.View.offset + visible);
            return (min, Mathf.Max(min + 0.01f, max));
        }

        private void Jump(float x)
        {
            var (min, max) = Range();
            float visible = _w.Canvas.contentRect.width / _w.View.ppu;
            float center = Mathf.Lerp(min, max, x / Mathf.Max(1f, contentRect.width));
            _w.View.offset = center - visible * 0.5f;
            _w.ClampView();
            _w.RepaintSheet();
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D;
            var r = contentRect;
            Gfx.Rect(p, r, Gfx.LogicBack);
            var sheet = _w.Sheet;
            if (sheet == null || r.width < 10)
                return;
            var (min, max) = Range();
            float scale = r.width / (max - min);
            int n = Mathf.Max(1, sheet.tracks.Count);
            float rowH = Mathf.Max(2f, (r.height - 4f) / n);
            for (int k = 0; k < sheet.tracks.Count; k++)
                foreach (var inst in sheet.tracks[k].instruments)
                {
                    if (inst == null)
                        continue;
                    var col = Gfx.InstrumentBand(inst);
                    col.a = 0.8f;
                    Gfx.Rect(p, new Rect((inst.start - min) * scale, 2 + k * rowH, Mathf.Max(2f, inst.length * scale), Mathf.Max(1f, rowH - 1f)), col);
                }
            float visible = _w.Canvas.contentRect.width / _w.View.ppu;
            var view = new Rect((_w.View.offset - min) * scale, 0, visible * scale, r.height);
            Gfx.Rect(p, view, new Color(1, 1, 1, 0.08f));
            Gfx.Frame(p, view, new Color(1, 1, 1, 0.5f), 1f);
        }
    }

    public sealed class SheetCanvas : VisualElement
    {
        private const float Edge = 6f;
        private const float BandHeight = 15f;

        private enum Drag
        {
            None,
            Move,
            Left,
            Right,
            Point
        }

        private readonly AudioEventsWindow _w;
        private Drag _drag;
        private Instrument _dragInst;
        private AutomationMod _dragLane;
        private Row _dragRow;
        private int _dragPoint = -1;
        private float _grabAxis;
        private float _origStart;
        private float _origLength;
        private bool _undoRecorded;

        public SheetCanvas(AudioEventsWindow w)
        {
            _w = w;
            AddToClassList("ae-canvas");
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<WheelEvent>(Wheel, TrickleDown.TrickleDown);
            RegisterCallback<DragUpdatedEvent>(OnDragUpdated);
            RegisterCallback<DragPerformEvent>(OnDragPerform);
        }

        public void Wheel(WheelEvent e)
        {
            var v = _w.View;
            if (e.ctrlKey || e.commandKey)
            {
                float anchor = v.ToAxis(e.localMousePosition.x);
                v.ppu = Mathf.Clamp(v.ppu * (e.delta.y > 0 ? 0.85f : 1.18f), 2f, 4000f);
                v.offset = anchor - e.localMousePosition.x / v.ppu;
                e.StopPropagation();
            }
            else if (e.shiftKey || Mathf.Abs(e.delta.x) > Mathf.Abs(e.delta.y))
            {
                float d = Mathf.Abs(e.delta.x) > 0 ? e.delta.x : e.delta.y;
                v.offset += d * 20f / v.ppu;
                e.StopPropagation();
            }
            else
                return;
            _w.ClampView();
            _w.RepaintSheet();
        }

        private Row RowAt(float y)
        {
            foreach (var row in _w.Layout)
                if (y >= row.y && y < row.Bottom)
                    return row;
            return null;
        }

        private Instrument HitInstrument(Vector2 pos, Row row, out Drag zone)
        {
            zone = Drag.None;
            if (row == null || row.kind != RowKind.Track)
                return null;
            var v = _w.View;
            var list = row.data.instruments;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var inst = list[i];
                if (inst == null)
                    continue;
                float x0 = v.ToX(inst.start), x1 = v.ToX(inst.End);
                if (pos.x < x0 - 2 || pos.x > x1 + 2)
                    continue;
                zone = pos.x - x0 < Edge ? Drag.Left : x1 - pos.x < Edge ? Drag.Right : Drag.Move;
                return inst;
            }
            return null;
        }

        private static Rect LaneRect(Row row) => new(0, row.y + 4, 0, row.h - 8);

        private float LaneY(Row row, AutomationMod lane, float value)
        {
            var r = LaneRect(row);
            return r.yMax - AutomationMod.ToNormalized(lane.target, value) * r.height;
        }

        private float LaneValue(Row row, AutomationMod lane, float y)
        {
            var r = LaneRect(row);
            return AutomationMod.FromNormalized(lane.target, Mathf.Clamp01((r.yMax - y) / r.height));
        }

        private int HitPoint(Row row, AutomationMod lane, Vector2 pos)
        {
            for (int i = 0; i < lane.points.Count; i++)
            {
                var pt = lane.points[i];
                var c = new Vector2(_w.View.ToX(pt.x), LaneY(row, lane, pt.y));
                if ((c - pos).sqrMagnitude < 49f)
                    return i;
            }
            return -1;
        }

        private void OnDown(PointerDownEvent e)
        {
            _w.FocusRoot();
            var sheet = _w.Sheet;
            if (sheet == null)
                return;
            var row = RowAt(e.localPosition.y);
            float axis = _w.View.ToAxis(e.localPosition.x);

            if (row != null && row.IsLane)
            {
                var lane = row.lane;
                int hit = HitPoint(row, lane, e.localPosition);
                _w.SelectLane(row.kind == RowKind.MasterLane ? -2 : row.track, lane);
                if (e.button == 1)
                {
                    var menu = new GenericMenu();
                    if (hit >= 0)
                        menu.AddItem(new GUIContent("Удалить точку"), false, () =>
                        {
                            Undo.RecordObject(_w.Sound, "Automation point");
                            lane.points.RemoveAt(hit);
                            _w.Modified(false, true);
                        });
                    menu.AddItem(new GUIContent("Очистить кривую"), false, () =>
                    {
                        Undo.RecordObject(_w.Sound, "Automation clear");
                        lane.points.Clear();
                        _w.Modified(false, true);
                    });
                    menu.AddItem(new GUIContent("Удалить полосу"), false, () => _w.RemoveLane(row.kind == RowKind.MasterLane ? -2 : row.track, lane));
                    menu.ShowAsContext();
                    return;
                }
                if (e.button != 0)
                    return;
                Undo.RecordObject(_w.Sound, "Automation point");
                _undoRecorded = true;
                if (hit < 0)
                {
                    lane.points.Add(new Vector2(_w.SnapAxis(axis, e.altKey), LaneValue(row, lane, e.localPosition.y)));
                    lane.Sort();
                    hit = HitPoint(row, lane, new Vector2(_w.View.ToX(_w.SnapAxis(axis, e.altKey)), e.localPosition.y));
                }
                _drag = Drag.Point;
                _dragLane = lane;
                _dragRow = row;
                _dragPoint = hit;
                this.CapturePointer(e.pointerId);
                _w.Modified(false);
                return;
            }

            var inst = HitInstrument(e.localPosition, row, out var zone);
            int track = row != null && row.kind == RowKind.Track ? row.track : -1;
            if (e.button == 1)
            {
                ContextMenu(inst, row, _w.SnapAxis(axis, false));
                e.StopPropagation();
                return;
            }
            if (e.button != 0)
                return;
            if (inst == null)
            {
                if (row == null && e.clickCount == 2)
                    _w.AddTrack();
                else if (row == null)
                    _w.Select(-1, null);
                else if (row.kind == RowKind.Master)
                    _w.Select(-2, null);
                else if (e.clickCount == 2)
                    _w.AddInstrument(track, new SingleInstrument(), _w.SnapAxis(axis, e.altKey));
                else
                    _w.Select(track, null);
                return;
            }
            if (e.clickCount == 2 && inst is NestedEventInstrument nested && nested.sound != null)
            {
                _w.SetSound(nested.sound);
                return;
            }
            _w.Select(track, inst);
            _drag = zone;
            _dragInst = inst;
            _grabAxis = axis;
            _origStart = inst.start;
            _origLength = inst.length;
            _undoRecorded = false;
            this.CapturePointer(e.pointerId);
        }

        private void OnMove(PointerMoveEvent e)
        {
            if (_drag == Drag.None)
                return;
            if (_drag == Drag.Point)
            {
                if (_dragPoint < 0 || _dragPoint >= _dragLane.points.Count)
                    return;
                float x = _w.SnapAxis(_w.View.ToAxis(e.localPosition.x), e.altKey);
                float lo = _dragPoint > 0 ? _dragLane.points[_dragPoint - 1].x : float.NegativeInfinity;
                float hi = _dragPoint < _dragLane.points.Count - 1 ? _dragLane.points[_dragPoint + 1].x : float.PositiveInfinity;
                _dragLane.points[_dragPoint] = new Vector2(Mathf.Clamp(x, lo, hi), LaneValue(_dragRow, _dragLane, e.localPosition.y));
                _w.Modified(false);
                return;
            }
            float delta = _w.SnapAxis(_w.View.ToAxis(e.localPosition.x) - _grabAxis, e.altKey);
            if (!_undoRecorded)
            {
                Undo.RecordObject(_w.Sound, "Edit instrument");
                _undoRecorded = true;
            }
            float min = _w.AxisMin;
            switch (_drag)
            {
                case Drag.Move:
                    _dragInst.start = Mathf.Max(min, _origStart + delta);
                    break;
                case Drag.Right:
                    _dragInst.length = Mathf.Max(0.01f, _origLength + delta);
                    break;
                case Drag.Left:
                    float end = _origStart + _origLength;
                    float s = Mathf.Clamp(_origStart + delta, min, end - 0.01f);
                    _dragInst.start = s;
                    _dragInst.length = end - s;
                    break;
            }
            _w.Modified(false);
        }

        private void OnUp(PointerUpEvent e)
        {
            if (_drag == Drag.None)
                return;
            _drag = Drag.None;
            _dragInst = null;
            _dragLane = null;
            _dragPoint = -1;
            this.ReleasePointer(e.pointerId);
            if (_undoRecorded)
                _w.Modified(false, true);
            _undoRecorded = false;
        }

        private void ContextMenu(Instrument inst, Row row, float at)
        {
            var sheet = _w.Sheet;
            var menu = new GenericMenu();
            int track = row != null && row.kind == RowKind.Track ? row.track : -1;
            if (inst != null)
            {
                _w.Select(track, inst);
                menu.AddItem(new GUIContent("Дублировать  Ctrl+D"), false, _w.DuplicateSelected);
                menu.AddItem(new GUIContent("Длина по клипу"), false, () => _w.FitToClip(inst));
                if (inst is SingleInstrument)
                    menu.AddItem(new GUIContent("Сделать Multi"), false, () => _w.ConvertToMulti(track, inst));
                if (inst is NestedEventInstrument n && n.sound != null)
                    menu.AddItem(new GUIContent("Открыть событие"), false, () => _w.SetSound(n.sound));
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Удалить  Del"), false, _w.DeleteSelection);
            }
            else if (track >= 0)
            {
                menu.AddItem(new GUIContent("Add Single Instrument"), false, () => _w.AddInstrument(track, new SingleInstrument(), at));
                menu.AddItem(new GUIContent("Add Multi Instrument"), false, () => _w.AddInstrument(track, new MultiInstrument(), at));
                menu.AddItem(new GUIContent("Add Event Instrument"), false, () => _w.AddInstrument(track, new NestedEventInstrument(), at));
                menu.AddItem(new GUIContent("Add Scatterer Instrument"), false, () => _w.AddInstrument(track, new ScattererInstrument(), at));
                menu.AddItem(new GUIContent("Add Command Instrument"), false, () => _w.AddInstrument(track, new CommandInstrument(), at));
                menu.AddItem(new GUIContent("Add Snapshot Instrument"), false, () => _w.AddInstrument(track, new SnapshotInstrument(), at));
                menu.AddSeparator("");
                foreach (AutomationTarget t in System.Enum.GetValues(typeof(AutomationTarget)))
                {
                    var target = t;
                    menu.AddItem(new GUIContent("Автоматизация/" + t), false, () => _w.AddLane(track, target));
                }
            }
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Add Audio Track"), false, _w.AddTrack);
            menu.ShowAsContext();
        }

        private void OnDragUpdated(DragUpdatedEvent e)
        {
            if (DragAndDrop.objectReferences.Any(o => o is AudioClip || o is EventSound))
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
        }

        private void OnDragPerform(DragPerformEvent e)
        {
            var sheet = _w.Sheet;
            if (sheet == null)
                return;
            DragAndDrop.AcceptDrag();
            var row = RowAt(e.localMousePosition.y);
            if (sheet.tracks.Count == 0 || row == null || row.kind != RowKind.Track)
            {
                _w.AddTrack();
                row = _w.Layout.LastOrDefault(r => r.kind == RowKind.Track);
            }
            if (row == null)
                return;
            float at = Mathf.Max(_w.AxisMin, _w.SnapAxis(_w.View.ToAxis(e.localMousePosition.x), e.altKey));
            var clips = DragAndDrop.objectReferences.OfType<AudioClip>().ToList();
            var nested = DragAndDrop.objectReferences.OfType<EventSound>().FirstOrDefault();
            if (clips.Count == 1)
                _w.AddInstrument(row.track, new SingleInstrument { clip = clips[0] }, at, true);
            else if (clips.Count > 1)
                _w.AddInstrument(row.track, new MultiInstrument { playlist = clips.Select(c => new PlaylistEntry(c)).ToList() }, at, true);
            else if (nested != null && nested != _w.Sound)
                _w.AddInstrument(row.track, new NestedEventInstrument { sound = nested }, at, true);
        }

        private void Draw(MeshGenerationContext mgc)
        {
            var sheet = _w.Sheet;
            var p = mgc.painter2D;
            var r = contentRect;
            Gfx.Rect(p, r, Gfx.CanvasBack);
            if (sheet == null)
                return;
            var v = _w.View;
            bool anySolo = sheet.AnySolo;
            var labeled = _w.DiscreteParameter;

            float step = labeled != null ? 1f : Gfx.NiceStep(90f / v.ppu);
            float first = Mathf.Floor(v.offset / step) * step;
            for (int n = 0; n < 4000 && v.ToX(first + n * step) < r.width; n++)
                Gfx.Rect(p, new Rect(Mathf.Round(v.ToX(first + n * step)), 0, 1, r.height), labeled != null ? new Color(1, 1, 1, 0.07f) : new Color(1, 1, 1, 0.04f));

            float minX = v.ToX(_w.AxisMin);
            if (minX > 0)
                Gfx.Rect(p, new Rect(0, 0, minX, r.height), new Color(0, 0, 0, 0.25f));
            if (sheet.axis == SheetAxis.Parameter)
            {
                float maxX = v.ToX(_w.AxisMax);
                if (maxX < r.width)
                    Gfx.Rect(p, new Rect(maxX, 0, r.width - maxX, r.height), new Color(0, 0, 0, 0.25f));
                if (labeled != null && labeled.fallbackSlot)
                {
                    float x0 = v.ToX(-1f), x1 = v.ToX(0f);
                    Gfx.Hatch(p, new Rect(x0, 0, x1 - x0, r.height), new Color(1, 1, 1, 0.03f), 10f);
                }
            }
            if (sheet.axis == SheetAxis.Timeline && sheet.loop)
            {
                float a = v.ToX(sheet.loopStart), b = v.ToX(sheet.LoopEnd);
                Gfx.Rect(p, new Rect(a, 0, b - a, r.height), new Color(0.3f, 0.6f, 1f, 0.05f));
            }
            if (sheet.axis == SheetAxis.Timeline && sheet.markers != null)
                foreach (var m in sheet.markers)
                {
                    var c = Gfx.MarkerColor(m.kind);
                    c.a = 0.35f;
                    Gfx.Rect(p, new Rect(Mathf.Round(v.ToX(m.position)), 0, 1, r.height), c);
                    if (m.kind == MarkerKind.TransitionRegion)
                    {
                        c.a = 0.05f;
                        Gfx.Rect(p, new Rect(v.ToX(m.position), 0, m.length * v.ppu, r.height), c);
                    }
                }

            foreach (var row in _w.Layout)
            {
                switch (row.kind)
                {
                    case RowKind.Track:
                        bool sel = _w.SelTrack == row.track && _w.SelInstrument == null && _w.SelLane == null;
                        if (sel)
                            Gfx.Rect(p, new Rect(0, row.y, r.width, row.h), new Color(1, 1, 1, 0.04f));
                        bool audible = !row.data.mute && (!anySolo || row.data.solo);
                        foreach (var inst in row.data.instruments)
                            if (inst != null)
                                DrawBlock(mgc, p, inst, row, audible, inst == _w.SelInstrument);
                        break;
                    case RowKind.Lane:
                    case RowKind.MasterLane:
                        DrawLane(mgc, p, row);
                        break;
                    case RowKind.Master:
                        Gfx.Rect(p, new Rect(0, row.y, r.width, row.h), Gfx.MasterBack);
                        break;
                }
                Gfx.Rect(p, new Rect(0, row.Bottom - 1, r.width, 1), Gfx.Line);
            }

            float end = _w.Layout.Count > 0 ? _w.Layout[^1].Bottom : 0f;
            if (end < r.height)
            {
                var ghost = new Rect(0, end, r.width, Mathf.Min(AudioEventsWindow.TrackHeight, r.height - end));
                Gfx.Rect(p, new Rect(0, ghost.yMax - 1, r.width, 1), new Color(1, 1, 1, 0.05f));
                mgc.DrawText("двойной клик или перетащи клип сюда — новая дорожка", new Vector2(16, end + AudioEventsWindow.TrackHeight * 0.5f - 7), 11, new Color(1, 1, 1, 0.18f));
            }

            if (sheet.tracks.All(t => t.instruments.Count == 0))
            {
                var firstRow = _w.Layout.FirstOrDefault(x => x.kind == RowKind.Track);
                string hint = firstRow == null ? "Нет дорожек — правый клик → Add Audio Track" : "Перетащи AudioClip из Project, двойной клик по дорожке или правый клик → Add …";
                mgc.DrawText(hint, new Vector2(16, (firstRow?.y ?? 0f) + 26), 12, new Color(1, 1, 1, 0.35f));
            }

            float cx = Mathf.Round(v.ToX(_w.CursorAxis()));
            Gfx.Rect(p, new Rect(cx, 0, 1, r.height), Gfx.Cursor);
        }

        private void DrawLane(MeshGenerationContext mgc, Painter2D p, Row row)
        {
            var r = contentRect;
            var lane = row.lane;
            bool selected = lane == _w.SelLane;
            Gfx.Rect(p, new Rect(0, row.y, r.width, row.h), selected ? new Color(0.25f, 0.22f, 0.12f) : Gfx.LaneBack);
            var lr = LaneRect(row);
            float neutral = LaneY(row, lane, AutomationMod.NeutralOf(lane.target));
            Gfx.Rect(p, new Rect(0, Mathf.Round(neutral), r.width, 1), new Color(1, 1, 1, 0.06f));
            var col = Gfx.AutomationColor(lane.target);
            var v = _w.View;
            if (lane.points.Count > 0)
            {
                p.strokeColor = col;
                p.lineWidth = 1.5f;
                p.BeginPath();
                bool started = false;
                for (float x = 0; x <= r.width; x += 3f)
                {
                    float y = LaneY(row, lane, lane.Evaluate(v.ToAxis(x)));
                    if (!started)
                        p.MoveTo(new Vector2(x, y));
                    else
                        p.LineTo(new Vector2(x, y));
                    started = true;
                }
                p.Stroke();
                var fill = col;
                fill.a = 0.08f;
                foreach (var pt in lane.points)
                {
                    var c = new Vector2(v.ToX(pt.x), LaneY(row, lane, pt.y));
                    Gfx.Rect(p, new Rect(c.x - 3.5f, c.y - 3.5f, 7, 7), col);
                    Gfx.Rect(p, new Rect(c.x - 2f, c.y - 2f, 4, 4), new Color(0.1f, 0.1f, 0.1f));
                }
            }
            else
                mgc.DrawText("клик — добавить точку", new Vector2(12, lr.y + lr.height * 0.5f - 7f), 10, new Color(1, 1, 1, 0.25f));
        }

        private void DrawBlock(MeshGenerationContext mgc, Painter2D p, Instrument inst, Row row, bool audible, bool selected)
        {
            var v = _w.View;
            float x0 = v.ToX(inst.start), x1 = v.ToX(inst.End);
            var rect = new Rect(x0, row.y + 3, Mathf.Max(4f, x1 - x0), row.h - 6);
            if (rect.xMax < 0 || rect.xMin > contentRect.width)
                return;
            var band = Gfx.InstrumentBand(inst);
            var body = Gfx.InstrumentBody(inst);
            float dim = audible ? 1f : 0.4f;
            band.a *= dim;
            body.a *= dim;
            Gfx.Rect(p, rect, body);
            var content = new Rect(rect.x, rect.y + BandHeight, rect.width, rect.height - BandHeight);
            var wave = Gfx.InstrumentWave(inst);
            wave.a *= dim;

            int activeEntry = -1;
            float progress = -1f;
            foreach (var voice in _w.Voices)
                if (voice.instrument == inst)
                {
                    activeEntry = voice.entry;
                    progress = voice.progress;
                    break;
                }

            switch (inst)
            {
                case SingleInstrument s:
                    DrawWave(p, s.clip, content, inst, wave);
                    break;
                case MultiInstrument m when m.source == ClipSource.Material:
                    mgc.DrawText(Gfx.Fit("по материалу · " + m.interaction, content.width - 10, 10), new Vector2(Mathf.Max(content.x, 0) + 6, content.y + 4), 10, new Color(1, 1, 1, 0.6f));
                    break;
                case MultiInstrument m:
                    DrawEntries(mgc, p, m.Entries, content, inst, wave, activeEntry);
                    break;
                case ScattererInstrument sc:
                    DrawEntries(mgc, p, sc.playlist, content, inst, wave, -1);
                    break;
                case NestedEventInstrument n:
                    Gfx.Hatch(p, content, new Color(0, 0, 0, 0.25f), 8f);
                    if (n.sound == null)
                        mgc.DrawText("перетащи событие", new Vector2(Mathf.Max(content.x, 0) + 6, content.y + 4), 10, new Color(1, 1, 1, 0.5f));
                    break;
                default:
                    Gfx.Hatch(p, content, new Color(0, 0, 0, 0.18f), 6f);
                    break;
            }

            if (inst.fadeIn > 0f)
                Gfx.Tri(p, new Vector2(x0, rect.yMax), new Vector2(v.ToX(inst.start + inst.fadeIn), content.y), new Vector2(x0, content.y), new Color(0, 0, 0, 0.35f));
            if (inst.fadeOut > 0f)
                Gfx.Tri(p, new Vector2(x1, rect.yMax), new Vector2(v.ToX(inst.End - inst.fadeOut), content.y), new Vector2(x1, content.y), new Color(0, 0, 0, 0.35f));

            Gfx.Rect(p, new Rect(rect.x, rect.y, rect.width, BandHeight), band);
            string flags = (inst.loop ? " ⟳" : "") + (inst.chance < 1f ? $" {inst.chance * 100f:0}%" : "") + (inst.mods.Count > 0 ? $" ƒ{inst.mods.Count}" : "");
            float textX = Mathf.Max(rect.x, 0) + 4;
            float room = rect.xMax - textX - 4;
            if (room > 16)
                mgc.DrawText(Gfx.Fit(inst.Label + flags, room, 10), new Vector2(textX, rect.y + 1), 10, Gfx.BandText(inst));

            if (progress >= 0f && _w.Sheet.axis == SheetAxis.Parameter)
            {
                float px = Mathf.Round(rect.x + rect.width * Mathf.Clamp01(progress));
                Gfx.Rect(p, new Rect(px, content.y, 1.5f, content.height), new Color(1, 1, 1, 0.9f));
                Gfx.Tri(p, new Vector2(px - 4, content.y), new Vector2(px + 5, content.y), new Vector2(px + 0.5f, content.y + 5), Color.white);
            }

            if (selected)
                Gfx.Frame(p, new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2), Gfx.Selection, 2f);
            else
                Gfx.Frame(p, rect, new Color(0, 0, 0, 0.5f), 1f);
        }

        private void DrawEntries(MeshGenerationContext mgc, Painter2D p, IReadOnlyList<PlaylistEntry> entries, Rect area, Instrument inst, Color wave, int active)
        {
            int count = entries?.Count ?? 0;
            if (count == 0)
            {
                mgc.DrawText("пустой плейлист — перетащи клипы в панель снизу", new Vector2(Mathf.Max(area.x, 0) + 6, area.y + 4), 10, new Color(1, 1, 1, 0.45f));
                return;
            }
            int shown = Mathf.Min(count, 6);
            float h = area.height / shown;
            float right = Mathf.Min(area.xMax, contentRect.width);
            for (int i = 0; i < shown; i++)
            {
                var r = new Rect(area.x, area.y + i * h, area.width, h);
                if (i == active)
                    Gfx.Rect(p, r, new Color(1, 1, 1, 0.16f));
                DrawWave(p, entries[i]?.clip, r, inst, i == active ? Color.Lerp(wave, Color.white, 0.5f) : wave);
                if (h >= 9 && right - Mathf.Max(area.x, 0) > 20)
                {
                    string letter = i == shown - 1 && count > shown ? "+" + (count - shown + 1) : ((char)('A' + i)).ToString();
                    mgc.DrawText(letter, new Vector2(right - 9 - (letter.Length - 1) * 5, r.y + h * 0.5f - 6), 9, new Color(1, 1, 1, 0.75f));
                }
                if (i > 0)
                    Gfx.Rect(p, new Rect(r.x, r.y, r.width, 1), new Color(0, 0, 0, 0.15f));
            }
        }

        private void DrawWave(Painter2D p, AudioClip clip, Rect area, Instrument inst, Color color)
        {
            var peaks = _w.Waves.Get(clip);
            if (peaks == null || clip == null || clip.length <= 0f || area.height < 2f)
                return;
            var v = _w.View;
            bool timeline = _w.Sheet.axis == SheetAxis.Timeline;
            float mid = area.y + area.height * 0.5f;
            float half = area.height * 0.45f;
            float left = Mathf.Max(area.xMin, 0), right = Mathf.Min(area.xMax, contentRect.width);
            p.strokeColor = color;
            p.lineWidth = 1f;
            p.BeginPath();
            for (float x = left; x < right; x += 1.5f)
            {
                float t = timeline ? (x - area.x) / v.ppu + inst.ClipOffset : (x - area.x) / Mathf.Max(1f, area.width) * clip.length;
                if (inst.loop)
                    t = Mathf.Repeat(t, clip.length);
                else if (t > clip.length)
                    break;
                int b = Mathf.Clamp((int)(t / clip.length * peaks.Length), 0, peaks.Length - 1);
                float hgt = Mathf.Max(0.5f, peaks[b] * half);
                p.MoveTo(new Vector2(x, mid - hgt));
                p.LineTo(new Vector2(x, mid + hgt));
            }
            p.Stroke();
        }
    }

    public static class Gfx
    {
        public static readonly Color CanvasBack = new(0.17f, 0.17f, 0.17f);
        public static readonly Color RulerBack = new(0.22f, 0.22f, 0.22f);
        public static readonly Color LogicBack = new(0.13f, 0.13f, 0.13f);
        public static readonly Color LaneBack = new(0.14f, 0.14f, 0.15f);
        public static readonly Color MasterBack = new(0.2f, 0.2f, 0.2f);
        public static readonly Color Line = new(0.09f, 0.09f, 0.09f);
        public static readonly Color Text = new(0.85f, 0.85f, 0.85f);
        public static readonly Color Cursor = new(0.95f, 0.95f, 0.95f);
        public static readonly Color Loop = new(0.3f, 0.62f, 1f, 0.9f);
        public static readonly Color Selection = new(1f, 0.85f, 0.2f);

        public static Color InstrumentBand(Instrument inst) => inst switch
        {
            NestedEventInstrument => new Color(0.66f, 0.42f, 0.98f),
            ScattererInstrument => new Color(0.98f, 0.62f, 0.25f),
            CommandInstrument => new Color(0.95f, 0.85f, 0.35f),
            SnapshotInstrument => new Color(0.98f, 0.48f, 0.68f),
            _ => new Color(0.27f, 0.9f, 0.72f)
        };

        public static Color InstrumentBody(Instrument inst) => inst switch
        {
            NestedEventInstrument => new Color(0.3f, 0.22f, 0.42f),
            ScattererInstrument => new Color(0.42f, 0.3f, 0.18f),
            CommandInstrument => new Color(0.38f, 0.35f, 0.2f),
            SnapshotInstrument => new Color(0.42f, 0.24f, 0.32f),
            _ => new Color(0.26f, 0.43f, 0.39f)
        };

        public static Color InstrumentWave(Instrument inst) => inst is ScattererInstrument ? new Color(0.2f, 0.13f, 0.06f) : new Color(0.1f, 0.22f, 0.19f);

        public static Color BandText(Instrument inst) => new(0.06f, 0.06f, 0.06f);

        public static Color MarkerColor(MarkerKind kind) => kind switch
        {
            MarkerKind.Destination => new Color(0.25f, 0.5f, 0.95f),
            MarkerKind.Sustain => new Color(0.98f, 0.7f, 0.2f),
            _ => new Color(0.3f, 0.75f, 0.35f)
        };

        public static Color AutomationColor(AutomationTarget t) => t switch
        {
            AutomationTarget.Volume => new Color(0.95f, 0.35f, 0.3f),
            AutomationTarget.Pitch => new Color(0.4f, 0.75f, 1f),
            AutomationTarget.LowPass => new Color(0.65f, 0.9f, 0.35f),
            AutomationTarget.HighPass => new Color(0.95f, 0.8f, 0.3f),
            _ => new Color(0.8f, 0.55f, 1f)
        };

        public static float TextWidth(string text, float size) => (text?.Length ?? 0) * size * 0.58f;

        public static string Fit(string text, float width, float size)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            int max = Mathf.FloorToInt(width / (size * 0.58f));
            if (max <= 1)
                return "";
            return text.Length <= max ? text : text.Substring(0, Mathf.Max(1, max - 1)) + "…";
        }

        public static void Hatch(Painter2D p, Rect r, Color c, float spacing)
        {
            if (r.width <= 0 || r.height <= 0)
                return;
            p.strokeColor = c;
            p.lineWidth = 1f;
            float start = r.xMin - r.height;
            if (start < -4000f)
                start = -4000f - Mathf.Repeat(-4000f - start, spacing);
            float end = Mathf.Min(r.xMax, 20000f);
            int count = Mathf.Min(5000, Mathf.CeilToInt((end - start) / spacing));
            p.BeginPath();
            for (int i = 0; i < count; i++)
            {
                float x = start + i * spacing;
                float x0 = Mathf.Max(x, r.xMin);
                float y0 = r.yMax - (x0 - x);
                float x1 = Mathf.Min(x + r.height, r.xMax);
                float y1 = r.yMax - (x1 - x);
                p.MoveTo(new Vector2(x0, y0));
                p.LineTo(new Vector2(x1, y1));
            }
            p.Stroke();
        }

        public static void Rect(Painter2D p, Rect r, Color c)
        {
            if (r.width <= 0 || r.height <= 0)
                return;
            p.fillColor = c;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMax));
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
            p.Fill();
        }

        public static void Frame(Painter2D p, Rect r, Color c, float w)
        {
            p.strokeColor = c;
            p.lineWidth = w;
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMax));
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
            p.Stroke();
        }

        public static void Tri(Painter2D p, Vector2 a, Vector2 b, Vector2 c, Color col)
        {
            p.fillColor = col;
            p.BeginPath();
            p.MoveTo(a);
            p.LineTo(b);
            p.LineTo(c);
            p.ClosePath();
            p.Fill();
        }

        public static float NiceStep(float raw)
        {
            if (raw <= 0f)
                return 1f;
            float pow = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(raw)));
            float n = raw / pow;
            return (n <= 1f ? 1f : n <= 2f ? 2f : n <= 5f ? 5f : 10f) * pow;
        }

        public static string Format(float value, float step) => step >= 1f ? value.ToString("0") : step >= 0.1f ? value.ToString("0.0") : value.ToString("0.00");

        public static string Time(float seconds, float step)
        {
            int m = Mathf.FloorToInt(seconds / 60f);
            float s = seconds - m * 60;
            return step >= 1f ? $"{m}:{s:00}" : step >= 0.1f ? $"{m}:{s:00.0}" : $"{m}:{s:00.00}";
        }
    }
}
