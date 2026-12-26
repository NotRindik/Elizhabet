using System.Reflection;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class RoomHotkeys
{
    private static bool _looking;

    static RoomHotkeys()
    {
        var field = typeof(EditorApplication).GetField("globalEventHandler", BindingFlags.Static | BindingFlags.NonPublic);
        if (field == null) return;
        var current = field.GetValue(null) as EditorApplication.CallbackFunction;
        EditorApplication.CallbackFunction handler = OnGlobalEvent;
        field.SetValue(null, current != null ? handler + current : handler);
        SceneView.beforeSceneGui += Watch;
    }

    private static void Watch(SceneView view)
    {
        var e = Event.current;
        if (e.type == EventType.MouseDown && e.button != 0) _looking = true;
        if (e.type is EventType.MouseUp or EventType.MouseMove) _looking = false;
    }

    private static void OnGlobalEvent()
    {
        var e = Event.current;
        if (e == null || e.type != EventType.KeyDown || !RoomPaint.Active || _looking) return;
        if (EditorGUIUtility.editingTextField || EditorWindow.focusedWindow is not (SceneView or RoomPainterWindow)) return;
        if (EditorWindow.focusedWindow is RoomPainterWindow window && window.Typing) return;
        if (Handle(e)) e.Use();
    }

    private static bool Handle(Event e)
    {
        if (e.control || e.command)
        {
            if (e.keyCode != KeyCode.D || e.shift || !RoomPaint.IsObjects && RoomPaint.Tab != RoomTab.Cables) return false;
            var units = RoomEdit.Selected();
            if (units.Count == 0) return false;
            RoomEdit.Duplicate(units);
            return true;
        }
        if (e.alt) return false;

        switch (e.keyCode)
        {
            case KeyCode.V:
                RoomPaint.Mode = RoomMode.Hand;
                return true;
            case KeyCode.B:
                if (RoomPaint.HasBrush) RoomPaint.Mode = RoomMode.Brush;
                return true;
            case KeyCode.E:
                RoomPaint.Mode = RoomMode.Eraser;
                return true;
            case KeyCode.LeftBracket:
                RoomPaint.Radius -= 0.25f;
                return true;
            case KeyCode.RightBracket:
                RoomPaint.Radius += 0.25f;
                return true;
            case KeyCode.R:
                if (RoomPaint.CanMix) RoomPaint.SetMixing(!RoomPaint.Mixing);
                return true;
            case KeyCode.X:
                Flip(e.shift);
                return true;
            case KeyCode.G:
                foreach (var unit in RoomEdit.Selected()) RoomStamp.Drop(unit);
                return true;
            case KeyCode.F:
                return RoomEdit.Frame();
            case KeyCode.I:
                PickUp();
                return true;
            case KeyCode.Escape:
                if (!RoomPaintTool.CancelLine()) RoomPaint.Mode = RoomMode.Hand;
                return true;
            case KeyCode.Delete:
            case KeyCode.Backspace:
                return Delete();
            case KeyCode.LeftArrow: return Nudge(Vector2Int.left, e.shift);
            case KeyCode.RightArrow: return Nudge(Vector2Int.right, e.shift);
            case KeyCode.UpArrow: return Nudge(Vector2Int.up, e.shift);
            case KeyCode.DownArrow: return Nudge(Vector2Int.down, e.shift);
            default: return false;
        }
    }

    private static void Flip(bool vertical)
    {
        if (RoomPaint.Mode == RoomMode.Hand)
        {
            if (RoomPaint.Tab == RoomTab.Walls) RoomPaintTool.FlipDecal(vertical);
            else foreach (var unit in RoomEdit.Selected()) RoomEdit.Flip(unit);
            return;
        }
        if (vertical) RoomPaint.FlipY = !RoomPaint.FlipY;
        else RoomPaint.FlipX = !RoomPaint.FlipX;
        RoomPaint.Notify();
    }

    private static void PickUp()
    {
        if (RoomPaint.Tab == RoomTab.Walls)
        {
            if (RoomScene.TryDecal(RoomPaintTool.Cursor, out var layer, out int index)) RoomEdit.PickUp(layer.Decals[index]);
            return;
        }
        if (RoomPaint.Tab == RoomTab.Cables)
        {
            var layer = RoomScene.CableLayer(false);
            var cable = layer ? CableTool.Nearest(layer, RoomPaintTool.Cursor) : null;
            if (cable) RoomEdit.PickUp(cable);
            return;
        }
        foreach (var unit in RoomScene.HitsAt(RoomPaintTool.Cursor))
            if (RoomEdit.PickUp(unit))
                return;
    }

    private static bool Delete()
    {
        if (RoomPaint.Tab == RoomTab.Walls)
        {
            RoomPaintTool.DeleteDecal();
            return true;
        }
        var units = RoomEdit.Selected();
        if (RoomPaint.IsObjects || RoomPaint.Tab == RoomTab.Cables) RoomEdit.Delete(units);
        return true;
    }

    private static bool Nudge(Vector2Int step, bool far)
    {
        if (RoomPaint.Mode != RoomMode.Hand) return false;
        if (far) step *= 8;
        if (RoomPaint.Tab == RoomTab.Walls)
        {
            if (!RoomPaintTool.HasDecal) return false;
            RoomPaintTool.NudgeDecal(step);
            return true;
        }
        var units = RoomEdit.Selected();
        foreach (var unit in units) RoomEdit.Shift(unit, (Vector2)step / PropScatter.PixelsPerUnit);
        return units.Count > 0;
    }
}
