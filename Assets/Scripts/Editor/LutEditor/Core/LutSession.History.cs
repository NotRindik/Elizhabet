using System.Collections.Generic;
using UnityEngine;

namespace LutEditor
{
    public sealed partial class LutSession
    {
        private sealed class HistoryItem
        {
            public LutFrame Frame;
            public LutLayer Layer;
            public bool MapImage;
            public string Anchors;
            public Color32[] Pixels;
        }

        private sealed class HistoryEntry
        {
            public readonly List<HistoryItem> Items = new();
            public int Selected;
        }

        private readonly List<HistoryEntry> _undo = new();
        private readonly List<HistoryEntry> _redo = new();

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

        private HistoryEntry NewEntry() => new() { Selected = Selected };

        private static void Snap(HistoryEntry e, LutFrame f) =>
            e.Items.Add(new HistoryItem { Frame = f, Pixels = (Color32[])f.Weights.Pixels.Clone() });

        private static void Snap(HistoryEntry e, LutLayer l) =>
            e.Items.Add(new HistoryItem { Layer = l, Pixels = (Color32[])l.Image.Pixels.Clone() });

        private void PushEntry(HistoryEntry e)
        {
            if (e.Items.Count == 0)
                return;
            _undo.Add(e);
            if (_undo.Count > UndoLimit)
                _undo.RemoveAt(0);
            _redo.Clear();
        }

        private void PushUndo(LutFrame f)
        {
            var e = NewEntry();
            Snap(e, f);
            PushEntry(e);
        }

        private void PushLayerUndo(LutLayer l)
        {
            var e = NewEntry();
            Snap(e, l);
            PushEntry(e);
        }

        private void DropLast()
        {
            if (_undo.Count > 0)
                _undo.RemoveAt(_undo.Count - 1);
        }

        private void RestoreAndDropLast()
        {
            if (_undo.Count == 0)
                return;
            var e = _undo[^1];
            _undo.RemoveAt(_undo.Count - 1);
            Apply(e, null);
        }

        private void ClearHistory()
        {
            _undo.Clear();
            _redo.Clear();
        }

        private bool Apply(HistoryEntry e, HistoryEntry reverse)
        {
            bool layers = false;
            bool map = false;
            bool any = false;
            foreach (var item in e.Items)
            {
                if (item.Anchors != null)
                {
                    any |= RestoreAnchorsSnapshot(item.Anchors, reverse);
                }
                else if (item.MapImage)
                {
                    if (Map == null || Map.Pixels.Length != item.Pixels.Length)
                        continue;
                    if (reverse != null)
                        reverse.Items.Add(new HistoryItem { MapImage = true, Pixels = (Color32[])Map.Pixels.Clone() });
                    System.Array.Copy(item.Pixels, Map.Pixels, item.Pixels.Length);
                    MapDirty = true;
                    map = true;
                    any = true;
                }
                else if (item.Frame != null)
                {
                    var f = item.Frame;
                    if (!Frames.Contains(f) || f.Weights == null || f.Weights.Pixels.Length != item.Pixels.Length)
                        continue;
                    if (reverse != null)
                        Snap(reverse, f);
                    System.Array.Copy(item.Pixels, f.Weights.Pixels, item.Pixels.Length);
                    f.Dirty = true;
                    RebuildFrame(f);
                    any = true;
                }
                else if (item.Layer != null)
                {
                    var l = item.Layer;
                    if (!Layers.Contains(l) || l.Image == null || l.Image.Pixels.Length != item.Pixels.Length)
                        continue;
                    if (reverse != null)
                        Snap(reverse, l);
                    System.Array.Copy(item.Pixels, l.Image.Pixels, item.Pixels.Length);
                    l.Dirty = true;
                    layers = true;
                    any = true;
                }
            }
            if (map)
                OnMapPixelsChanged();
            else if (layers)
                RebuildTexturePreview();
            RebuildUnused();
            if (SelMask != null || Floating != null)
                RebuildEdges();
            return any;
        }

        private bool Step(List<HistoryEntry> from, List<HistoryEntry> to)
        {
            while (from.Count > 0)
            {
                var e = from[^1];
                from.RemoveAt(from.Count - 1);
                var reverse = new HistoryEntry { Selected = e.Selected };
                if (!Apply(e, reverse))
                    continue;
                to.Add(reverse);
                if (e.Items.Count == 1 && e.Items[0].Frame != null)
                {
                    int index = Frames.IndexOf(e.Items[0].Frame);
                    if (index >= 0 && index != Selected)
                        Selected = index;
                }
                Raise(LutChange.Pixels | LutChange.Selection | LutChange.Layers | LutChange.Anchors);
                return true;
            }
            return false;
        }

        public bool HistoryUndo() => Step(_undo, _redo);

        public bool HistoryRedo() => Step(_redo, _undo);
    }
}
