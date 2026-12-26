using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;

[EditorTool("Room Painter")]
public class RoomPaintTool : EditorTool
{
    private const float ClickPixels = 4f;
    private const float PreviewPixels = 12f;
    private const float MinBeam = 0.5f;

    public static Vector2 Cursor { get; private set; }
    public static DecalLayer DecalOwner { get; private set; }
    public static int DecalIndex { get; private set; } = -1;

    private readonly List<GameObject> _moves = new();
    private bool _busy;
    private bool _erasing;
    private bool _marquee;
    private bool _moved;
    private bool _cycle;
    private int _undoGroup;
    private Vector2 _pressGui;
    private Vector2 _press;
    private Vector2 _last;
    private Vector2Int _lastCell;
    private Vector2 _applied;
    private GameObject _held;
    private RoomRecent _heldFrom;
    private DecalLayer _strokeLayer;
    private Vector2Int _decalStart;
    private Color32 _decalTint = Color.white;
    private Vector2? _line;
    private LightBeam _beam;
    private Vector2? _placed;

    public override GUIContent toolbarIcon => EditorGUIUtility.IconContent("Grid.PaintTool", "|Room Painter");

    public static bool HasDecal => DecalOwner && DecalIndex >= 0 && DecalIndex < DecalOwner.Decals.Count;

    public override void OnActivated()
    {
        RoomStamp.Forget();
        RoomPaint.Changed += Reset;
        RoomPaint.Notify();
    }

    public override void OnWillBeDeactivated()
    {
        RoomPaint.Changed -= Reset;
        Finish();
        RoomPreview.Hide();
        ClearDecal();
        RoomPaint.Notify();
    }

    private void Reset()
    {
        _line = null;
        if (RoomPaint.Tab != RoomTab.Walls || RoomPaint.Mode != RoomMode.Hand) ClearDecal();
    }

    public static void ClearDecal()
    {
        DecalOwner = null;
        DecalIndex = -1;
    }

    public override void OnToolGUI(EditorWindow window)
    {
        if (window is not SceneView view || Application.isPlaying) return;
        var e = Event.current;
        Cursor = HandleUtility.GUIPointToWorldRay(e.mousePosition).origin;
        int id = GUIUtility.GetControlID(FocusType.Passive);

        if (RoomPaint.Tab == RoomTab.Cables && RoomPaint.Mode == RoomMode.Hand)
        {
            var cables = RoomScene.CableLayer(false);
            if (cables)
                foreach (var cable in cables.GetComponentsInChildren<WireRope>())
                    CableTool.EditCable(cable);
        }

        if (RoomPaint.IsObjects && RoomPaint.Mode == RoomMode.Hand)
            foreach (var unit in RoomEdit.Selected())
                if (!Selection.Contains(unit) && unit.TryGetComponent<LightBeam>(out var beam))
                    LightBeamEditor.EditBeam(beam);

        bool erase = RoomPaint.Mode == RoomMode.Eraser || RoomPaint.Mode == RoomMode.Brush && (e.control || e.command);
        if (_busy) erase = _erasing;
        if (e.type == EventType.Layout)
        {
            HandleUtility.AddDefaultControl(id);
            UpdatePreview(e, erase);
        }

        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown when e.button == 0 && !e.alt && HandleUtility.nearestControl == id && RoomPaint.Tab != RoomTab.Layers:
                GUIUtility.hotControl = id;
                Begin(e, erase);
                e.Use();
                break;
            case EventType.MouseDrag when _busy && GUIUtility.hotControl == id:
                Drag(e);
                e.Use();
                view.Repaint();
                break;
            case EventType.MouseUp when _busy && GUIUtility.hotControl == id:
                End(e);
                GUIUtility.hotControl = 0;
                e.Use();
                break;
            case EventType.MouseMove:
                view.Repaint();
                break;
        }

        if (RoomPaint.ShowFrame) DrawFrame(view);
        if (e.type != EventType.Repaint) return;
        DrawCursor(view, e, erase);
        DrawHint(view, erase);
    }

    private void UpdatePreview(Event e, bool erase)
    {
        if (_placed.HasValue && Vector2.Distance(e.mousePosition, _placed.Value) > PreviewPixels) _placed = null;
        bool brush = RoomPaint.Mode == RoomMode.Brush && !erase && EditorWindow.mouseOverWindow is SceneView;
        if (brush && RoomPaint.Tab == RoomTab.Cables && _line.HasValue && CablePrefab)
            RoomPreview.Show(RoomScene.CableLayer(false), CablePrefab, _line.Value, CableTool.Snap(Cursor), RoomPaint.FreeEnd, RoomPaint.Slack);
        else if (brush && RoomPaint.IsObjects && !RoomPaint.Beam && !RoomPaint.Scatter && RoomPaint.Set && RoomPreview.Live(RoomPaint.Entry) && !_busy && !_placed.HasValue)
            RoomPreview.Show(RoomPaint.Set, RoomPaint.Entry, RoomStamp.Resolve(RoomPaint.Set, RoomPaint.Entry, Cursor, Sticks(e)));
        else RoomPreview.Hide();
    }

    private static WireRope CablePrefab => RoomPaint.Cables && RoomPaint.CableKind < RoomPaint.Cables.kinds.Count ? RoomPaint.Cables.kinds[RoomPaint.CableKind].prefab : null;

    private void Begin(Event e, bool erase)
    {
        _busy = true;
        RoomPreview.Hide();
        _erasing = erase;
        _moved = false;
        _pressGui = e.mousePosition;
        _press = Cursor;
        _last = Cursor;
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName(erase ? "Erase" : RoomPaint.Mode == RoomMode.Hand ? "Move" : "Paint Room");
        _undoGroup = Undo.GetCurrentGroup();

        if (RoomPaint.Tab == RoomTab.Edges) BeginEdge();
        else if (erase) Erase();
        else if (RoomPaint.Mode == RoomMode.Hand) BeginHand(e);
        else if (RoomPaint.Tab == RoomTab.Walls) BeginDecal(e);
        else if (RoomPaint.Tab == RoomTab.Cables) BeginCable(e);
        else BeginProp(e);
    }

    private void Drag(Event e)
    {
        if (!_moved && Vector2.Distance(e.mousePosition, _pressGui) < ClickPixels) return;
        _moved = true;
        if (RoomPaint.Tab == RoomTab.Edges) StrokeEdge();
        else if (_erasing) StrokeErase();
        else if (RoomPaint.Mode == RoomMode.Hand) DragHand();
        else if (_held)
        {
            RoomStamp.Move(_held, HeldSpot(e));
            RoomPreview.Settle(_held);
        }
        else if (RoomPaint.Tab == RoomTab.Lights && RoomPaint.Beam) DragBeam();
        else if (RoomPaint.Tab == RoomTab.Walls) DragDecal(e);
        else if (RoomPaint.IsObjects && RoomPaint.Scatter) StrokeProps();
    }

    private void End(Event e)
    {
        if (!_erasing && RoomPaint.Mode == RoomMode.Hand) EndHand(e);
        else if (!_erasing && RoomPaint.Mode == RoomMode.Brush)
        {
            if (RoomPaint.Tab == RoomTab.Cables) EndCable(e);
            else if (RoomPaint.Tab == RoomTab.Lights && RoomPaint.Beam) EndBeam();
        }
        RoomScene.Invalidate();
        if (_held)
        {
            RoomEdit.Pick(_held);
            _placed = e.mousePosition;
        }
        if (RoomPaint.IsObjects) RoomEdit.SeparateDepths();
        Finish();
        Undo.CollapseUndoOperations(_undoGroup);
    }

    private void Finish()
    {
        _busy = false;
        if (_beam) DestroyImmediate(_beam.gameObject);
        _beam = null;
        _erasing = false;
        _marquee = false;
        _held = null;
        _heldFrom = null;
        _strokeLayer = null;
        _moves.Clear();
    }

    private void BeginProp(Event e)
    {
        if (RoomPaint.Beam || !RoomPaint.Set) return;
        var layer = RoomScene.Layer(RoomPaint.PropTab, true);
        if (RoomPaint.Scatter)
        {
            StampProps(layer);
            return;
        }
        var set = RoomPaint.Set;
        var entry = RoomPaint.Entry;
        if (!entry.prefab && !entry.sprite) return;
        _held = RoomStamp.Create(layer, set, entry, RoomStamp.Resolve(set, entry, Cursor, Sticks(e)));
        _heldFrom = new RoomRecent { set = set, entry = entry };
    }

    private RoomSpot HeldSpot(Event e) => RoomStamp.Resolve(_heldFrom.set, _heldFrom.entry, Cursor, Sticks(e));

    private static bool Sticks(Event e) => RoomPaint.Magnet != e.shift;

    private void StrokeProps()
    {
        if (Vector2.Distance(Cursor, _last) >= RoomPaint.Radius * 0.75f) StampProps(RoomScene.Layer(RoomPaint.PropTab, true));
    }

    private static bool PlaceProp(PropLayer layer)
    {
        var pick = RoomPaint.RandomPick();
        return pick == null
            ? PropScatter.TryPlace(layer, RoomPaint.Set, Cursor, RoomPaint.Radius)
            : PropScatter.TryPlace(layer, pick.set, pick.entry, Cursor, RoomPaint.Radius);
    }

    private bool PlaceDecal()
    {
        var pick = RoomPaint.RandomPick();
        return pick == null
            ? DecalScatter.TryPlace(_strokeLayer, RoomPaint.Decals, Cursor, RoomPaint.Radius)
            : DecalScatter.TryPlace(_strokeLayer, pick.decals, pick.sprite, Cursor, RoomPaint.Radius);
    }

    private void StampProps(PropLayer layer)
    {
        _last = Cursor;
        int placed = 0;
        for (int i = 0; i < RoomPaint.Density * 8 && placed < RoomPaint.Density; i++)
            if (PlaceProp(layer))
                placed++;
    }

    private void DragBeam()
    {
        if (!_beam) _beam = CreateBeam();
        var way = Cursor - _press;
        _beam.direction = Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg;
        _beam.distance = Mathf.Max(MinBeam, way.magnitude);
        _beam.Rebuild();
    }

    private LightBeam CreateBeam()
    {
        var pattern = RoomScene.Find<LightBeam>()
            .OrderBy(b => Vector2.Distance(b.transform.position, _press))
            .FirstOrDefault();
        var beam = LightBeamEditor.Create(RoomScene.Walls(true).transform, _press);
        if (!pattern) return beam;
        beam.color = pattern.color;
        beam.strength = pattern.strength;
        beam.softness = pattern.softness;
        beam.glow = pattern.glow;
        beam.spread = pattern.spread;
        beam.width = pattern.width;
        beam.opening = pattern.opening;
        beam.edgeAngle = pattern.edgeAngle;
        beam.obstacles = pattern.obstacles;
        return beam;
    }

    private void EndBeam()
    {
        if (!_beam || Vector2.Distance(Cursor, _press) < MinBeam) return;
        Undo.RegisterCreatedObjectUndo(_beam.gameObject, "Create Light Beam");
        RoomEdit.Pick(_beam.gameObject);
        _beam = null;
    }

    private void BeginDecal(Event e)
    {
        if (!RoomPaint.Decals) return;
        _strokeLayer = RoomScene.DecalLayerAt(Cursor);
        if (!_strokeLayer) _strokeLayer = RoomScene.CreateDecalLayer(RoomScene.WallAt(Cursor));
        if (!_strokeLayer) return;
        Undo.RegisterCompleteObjectUndo(_strokeLayer, "Paint Decals");
        if (RoomPaint.DecalSprite)
        {
            _decalTint = RoomPaint.Decals.tint.Evaluate(Random.value);
            _strokeLayer.Decals.Add(MakeDecal(_strokeLayer, e));
            Redraw(_strokeLayer);
        }
        else StampDecals();
    }

    private Decal MakeDecal(DecalLayer layer, Event e)
    {
        return DecalScatter.Stamp(layer, RoomPaint.Decals, RoomPaint.DecalSprite, Cursor, RoomPaint.FlipX, RoomPaint.FlipY, _decalTint, Sticks(e));
    }

    private void DragDecal(Event e)
    {
        if (!_strokeLayer) return;
        if (RoomPaint.DecalSprite)
        {
            _strokeLayer.Decals[^1] = MakeDecal(_strokeLayer, e);
            Redraw(_strokeLayer);
        }
        else if (Vector2.Distance(Cursor, _last) >= RoomPaint.Radius * 0.75f) StampDecals();
    }

    private void StampDecals()
    {
        _last = Cursor;
        int placed = 0;
        for (int i = 0; i < RoomPaint.Density * 8 && placed < RoomPaint.Density; i++)
            if (PlaceDecal())
                placed++;
        if (placed > 0) Redraw(_strokeLayer);
    }

    private static void Redraw(DecalLayer layer)
    {
        EditorUtility.SetDirty(layer);
        layer.Rebuild();
    }

    private void BeginCable(Event e)
    {
        var point = CableTool.Snap(Cursor);
        if (!_line.HasValue) _line = point;
        else FinishCable(point, e.shift);
    }

    private void EndCable(Event e)
    {
        var point = CableTool.Snap(Cursor);
        if (_line.HasValue && _moved && Vector2.Distance(_line.Value, point) > 0.3f) FinishCable(point, e.shift);
    }

    private void FinishCable(Vector2 end, bool chain)
    {
        var start = _line.GetValueOrDefault();
        _line = null;
        if (Vector2.Distance(start, end) < 0.1f || !RoomPaint.Cables) return;
        var layer = RoomScene.CableLayer(true);
        if (layer.set != RoomPaint.Cables)
        {
            Undo.RecordObject(layer, "Cable Set");
            layer.set = RoomPaint.Cables;
        }
        CableTool.Create(layer, RoomPaint.CableKind, start, end, RoomPaint.FreeEnd, RoomPaint.Slack);
        if (chain && !RoomPaint.FreeEnd) _line = end;
    }

    public static EdgeDresser ActiveDresser()
    {
        if (RoomPaint.Dresser) return RoomPaint.Dresser;
        return RoomScene.Dressers.FirstOrDefault(d => d.Source == RoomScene.Ground) ?? RoomScene.Dressers.FirstOrDefault();
    }

    private void BeginEdge()
    {
        var dresser = ActiveDresser();
        if (!dresser || RoomPaint.Mode == RoomMode.Hand) return;
        Undo.RegisterCompleteObjectUndo(dresser, "Paint Edges");
        _lastCell = Cell(dresser);
        EdgeDresserTool.Fill(dresser, _lastCell, EdgeRadius(dresser), EdgeValue);
        EdgeDresserTool.Apply(dresser);
    }

    private void StrokeEdge()
    {
        var dresser = ActiveDresser();
        if (!dresser || RoomPaint.Mode == RoomMode.Hand) return;
        var cell = Cell(dresser);
        if (cell == _lastCell) return;
        int radius = EdgeRadius(dresser);
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2Int.Distance(_lastCell, cell) / Mathf.Max(1f, radius * 0.5f)));
        for (int i = 1; i <= steps; i++)
            EdgeDresserTool.Fill(dresser, Vector2Int.RoundToInt(Vector2.Lerp(_lastCell, cell, i / (float)steps)), radius, EdgeValue);
        _lastCell = cell;
        EdgeDresserTool.Apply(dresser);
    }

    private float EdgeValue => _erasing ? 0f : RoomPaint.EdgePower;

    private static Vector2Int Cell(EdgeDresser dresser) => (Vector2Int)dresser.Source.WorldToCell(Cursor);

    private static int EdgeRadius(EdgeDresser dresser)
    {
        return Mathf.Max(1, Mathf.RoundToInt(RoomPaint.Radius / dresser.Source.layoutGrid.cellSize.x));
    }

    private void StrokeErase()
    {
        if (RoomPaint.Tab == RoomTab.Cables || Vector2.Distance(Cursor, _last) >= Mathf.Min(0.25f, RoomPaint.Radius * 0.25f)) Erase();
    }

    private void Erase()
    {
        _last = Cursor;
        if (RoomPaint.IsObjects) RoomEdit.Delete(EraseTargets());
        else if (RoomPaint.Tab == RoomTab.Cables)
        {
            var cables = RoomScene.CableLayer(false);
            if (cables) CableTool.Erase(cables, Cursor);
        }
        else if (RoomPaint.Tab == RoomTab.Walls)
        {
            var layer = RoomScene.DecalLayerAt(Cursor);
            if (!layer) return;
            if (_strokeLayer != layer) Undo.RegisterCompleteObjectUndo(layer, "Erase Decals");
            _strokeLayer = layer;
            if (DecalScatter.Erase(layer, Cursor, RoomPaint.Radius) > 0) Redraw(layer);
        }
    }

    private static HashSet<GameObject> EraseTargets()
    {
        var targets = new HashSet<GameObject>();
        var under = RoomScene.HitsAt(Cursor).FirstOrDefault(unit => !RoomScene.IsBig(unit));
        if (under) targets.Add(under);
        var layer = RoomScene.Layer(RoomPaint.PropTab, false);
        if (!layer) return targets;
        foreach (Transform child in layer.transform)
        {
            if (RoomScene.Blocked(child.gameObject)) continue;
            RoomScene.TryBox(child.gameObject, out var box);
            Vector2 nearest = box.ClosestPoint(new Vector3(Cursor.x, Cursor.y, box.center.z));
            if (Vector2.Distance(nearest, Cursor) <= RoomPaint.Radius) targets.Add(child.gameObject);
        }
        return targets;
    }

    private void BeginHand(Event e)
    {
        _applied = Vector2.zero;
        _cycle = false;
        if (RoomPaint.Tab == RoomTab.Walls)
        {
            if (RoomScene.TryDecal(Cursor, out var owner, out int index))
            {
                DecalOwner = owner;
                DecalIndex = index;
                _decalStart = owner.Decals[index].pixel;
                Undo.RegisterCompleteObjectUndo(owner, "Move Decal");
            }
            else ClearDecal();
            RoomPaint.Notify();
            return;
        }
        var hits = RoomPaint.Tab == RoomTab.Cables ? CablesAt(Cursor) : RoomScene.HitsAt(Cursor);
        var selected = RoomEdit.Selected();
        bool additive = e.shift || e.control || e.command;
        var current = hits.FirstOrDefault(selected.Contains);
        if (hits.Count == 0)
        {
            _marquee = true;
            if (!additive) RoomEdit.Pick();
            return;
        }
        if (additive)
        {
            var top = hits[0];
            if (!selected.Remove(top)) selected.Add(top);
            RoomEdit.Pick(selected.ToArray());
        }
        else if (current) _cycle = true;
        else
        {
            RoomEdit.Pick(hits[0]);
            selected = new List<GameObject> { hits[0] };
        }
        foreach (var unit in selected) _moves.Add(unit);
    }

    private static List<GameObject> CablesAt(Vector2 point)
    {
        var layer = RoomScene.CableLayer(false);
        var cable = layer ? CableTool.Nearest(layer, point) : null;
        return cable ? new List<GameObject> { cable.gameObject } : new List<GameObject>();
    }

    private void DragHand()
    {
        if (_marquee) return;
        var delta = PropScatter.Snap(Cursor - _press);
        if (RoomPaint.Tab == RoomTab.Walls)
        {
            if (!HasDecal) return;
            var decal = DecalOwner.Decals[DecalIndex];
            decal.pixel = _decalStart + Vector2Int.RoundToInt(delta * DecalOwner.PixelsPerUnit);
            DecalOwner.Decals[DecalIndex] = decal;
            Redraw(DecalOwner);
            return;
        }
        var step = delta - _applied;
        if (step == Vector2.zero) return;
        _applied = delta;
        foreach (var unit in _moves)
            if (unit)
                RoomEdit.Shift(unit, step);
    }

    private void EndHand(Event e)
    {
        if (_marquee && _moved && RoomPaint.IsObjects)
        {
            var units = RoomScene.UnitsIn(Area(_press, Cursor));
            if (e.shift) units = units.Union(RoomEdit.Selected()).ToList();
            RoomEdit.Pick(units.ToArray());
            return;
        }
        if (!_cycle || _moved || !RoomPaint.IsObjects) return;
        var hits = RoomScene.HitsAt(Cursor);
        if (hits.Count == 0) return;
        int index = hits.IndexOf(RoomEdit.Selected().FirstOrDefault());
        RoomEdit.Pick(hits[(index + 1) % hits.Count]);
    }

    private static Rect Area(Vector2 a, Vector2 b)
    {
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    public static void FlipDecal(bool vertical)
    {
        if (!HasDecal) return;
        Undo.RegisterCompleteObjectUndo(DecalOwner, "Flip Decal");
        var decal = DecalOwner.Decals[DecalIndex];
        if (vertical) decal.flipY = !decal.flipY;
        else decal.flipX = !decal.flipX;
        DecalOwner.Decals[DecalIndex] = decal;
        Redraw(DecalOwner);
    }

    public static void NudgeDecal(Vector2Int step)
    {
        if (!HasDecal) return;
        Undo.RegisterCompleteObjectUndo(DecalOwner, "Move Decal");
        var decal = DecalOwner.Decals[DecalIndex];
        decal.pixel += step;
        DecalOwner.Decals[DecalIndex] = decal;
        Redraw(DecalOwner);
    }

    public static void DeleteDecal()
    {
        if (!HasDecal) return;
        Undo.RegisterCompleteObjectUndo(DecalOwner, "Delete Decal");
        DecalOwner.Decals.RemoveAt(DecalIndex);
        Redraw(DecalOwner);
        ClearDecal();
        RoomPaint.Notify();
    }

    public static bool CancelLine()
    {
        var tool = Resources.FindObjectsOfTypeAll<RoomPaintTool>().FirstOrDefault(t => t._line.HasValue);
        if (!tool) return false;
        tool._line = null;
        SceneView.RepaintAll();
        return true;
    }

    private void DrawCursor(SceneView view, Event e, bool erase)
    {
        bool over = view.position.Contains(GUIUtility.GUIToScreenPoint(e.mousePosition));
        if (RoomPaint.Mode == RoomMode.Hand && !erase)
        {
            DrawHand(over);
            return;
        }
        if (!over) return;
        if (erase)
        {
            DrawErase();
            return;
        }

        switch (RoomPaint.Tab)
        {
            case RoomTab.Walls:
                var layer = RoomScene.DecalLayerAt(Cursor);
                bool wall = RoomScene.WallAt(Cursor);
                if (!RoomPaint.DecalSprite) Ring(wall ? Color.white : Color.red);
                else if (!_busy)
                {
                    var size = RoomPaint.DecalSprite.rect.size / PropScatter.PixelsPerUnit;
                    var rect = layer ? RoomScene.DecalRect(layer, MakeDecal(layer, e)) : new Rect(PropScatter.Snap(Cursor - size * 0.5f), size);
                    RoomStamp.Draw(RoomPaint.DecalSprite, rect, RoomPaint.FlipX, RoomPaint.FlipY, wall ? Color.white : new Color(1f, 0.4f, 0.4f, 0.5f));
                    Outline(rect, wall ? Color.white : Color.red);
                }
                break;
            case RoomTab.Cables:
                var point = CableTool.Snap(Cursor);
                Handles.color = Color.yellow;
                Handles.DrawWireDisc(point, Vector3.forward, HandleUtility.GetHandleSize(point) * 0.08f);
                if (_line.HasValue && !RoomPreview.Visible) Handles.DrawDottedLine(_line.Value, point, 4f);
                break;
            case RoomTab.Edges:
                var dresser = ActiveDresser();
                if (!dresser) break;
                EdgeDresserTool.DrawEdges(dresser);
                Ring(Color.white);
                break;
            case RoomTab.Lights when RoomPaint.Beam:
                Handles.color = Color.yellow;
                Handles.DrawWireDisc(_busy ? _press : Cursor, Vector3.forward, 0.15f);
                if (_busy) Handles.DrawLine(_press, Cursor, 2f);
                break;
            default:
                if (!RoomPaint.Set) break;
                RoomPreview.Draw();
                if (RoomPaint.Scatter) Ring(RoomScene.Ground ? Color.white : Color.gray);
                else if (!_held && !_placed.HasValue && !RoomPreview.Visible) RoomStamp.Draw(RoomPaint.Set, RoomPaint.Entry, RoomStamp.Resolve(RoomPaint.Set, RoomPaint.Entry, Cursor, Sticks(e)));
                break;
        }
    }

    private void DrawHand(bool over)
    {
        if (RoomPaint.Tab == RoomTab.Walls)
        {
            if (HasDecal) Outline(RoomScene.DecalRect(DecalOwner, DecalOwner.Decals[DecalIndex]), Color.cyan);
            if (over && !_busy && RoomScene.TryDecal(Cursor, out var owner, out int index))
                Outline(RoomScene.DecalRect(owner, owner.Decals[index]), Color.white);
            return;
        }
        if (RoomPaint.Tab == RoomTab.Cables)
        {
            foreach (var unit in RoomEdit.Selected()) Trace(unit, Color.cyan);
            if (over && !_busy)
                foreach (var unit in CablesAt(Cursor))
                    Trace(unit, Color.white);
            return;
        }
        if (RoomPaint.Tab is RoomTab.Edges or RoomTab.Layers) return;

        foreach (var point in RoomScene.Points)
        {
            if (!point || RoomScene.Blocked(point)) continue;
            Handles.color = point.GetComponent<LightBeam>() ? Color.yellow : Color.white;
            Handles.DrawWireDisc(point.transform.position, Vector3.forward, 0.15f);
        }
        foreach (var unit in RoomEdit.Selected())
        {
            Outline(unit, Color.cyan);
            RoomParticles.DrawArea(unit, Color.cyan);
        }
        if (_marquee && _moved) Outline(Area(_press, Cursor), Color.white);
        else if (over && !_busy)
        {
            var hits = RoomScene.HitsAt(Cursor);
            if (hits.Count > 0) Outline(hits[0], Color.white);
        }
    }

    private void DrawErase()
    {
        if (RoomPaint.IsObjects)
            foreach (var unit in EraseTargets())
                Outline(unit, Color.red);
        if (RoomPaint.Tab == RoomTab.Edges && ActiveDresser()) EdgeDresserTool.DrawEdges(ActiveDresser());
        if (RoomPaint.Tab != RoomTab.Cables)
        {
            Ring(Color.red);
            return;
        }
        Handles.color = Color.red;
        Handles.DrawWireDisc(Cursor, Vector3.forward, HandleUtility.GetHandleSize(Cursor) * 0.15f);
    }

    private static void Trace(GameObject unit, Color color)
    {
        var points = unit.GetComponent<WireRope>().Points;
        Handles.color = color;
        for (int i = 1; i < points.Count; i++) Handles.DrawLine(points[i - 1], points[i], 2f);
    }

    private static void Ring(Color color)
    {
        Handles.color = color;
        Handles.DrawWireDisc(Cursor, Vector3.forward, RoomPaint.Radius);
    }

    private static void Outline(GameObject unit, Color color)
    {
        RoomScene.TryBox(unit, out var box);
        Outline(new Rect(box.min, box.size), color);
    }

    private static void Outline(Rect rect, Color color)
    {
        Handles.DrawSolidRectangleWithOutline(rect, Color.clear, color);
    }

    private static void DrawFrame(SceneView view)
    {
        var camera = Camera.main;
        if (!camera || Event.current.type != EventType.Repaint) return;
        float height = camera.orthographicSize * 2f;
        var size = new Vector2(height * 16f / 9f, height);
        Vector2 center = view.camera.transform.position;
        Outline(new Rect(center - size * 0.5f, size), new Color(1f, 1f, 1f, 0.6f));
    }

    private void DrawHint(SceneView view, bool erase)
    {
        Handles.BeginGUI();
        var style = EditorStyles.whiteLabel;
        var content = new GUIContent(RoomHints.Text(erase, _line.HasValue));
        var size = style.CalcSize(content);
        var rect = new Rect(10f, view.cameraViewport.height - size.y - 14f, size.x + 12f, size.y + 6f);
        EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, 0.65f));
        GUI.Label(new Rect(rect.x + 6f, rect.y + 3f, size.x, size.y), content, style);
        Handles.EndGUI();
    }
}
