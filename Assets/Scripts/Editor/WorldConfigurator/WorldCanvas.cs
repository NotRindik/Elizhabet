using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace WorldMapEditor
{
    public class WorldCanvas : VisualElement
    {
        const int Segments = 24;
        const float FrameSide = 4;
        const float FrameTop = 26;
        const float GroupHeader = 22;
        const float EdgeReach = 6;

        enum DragMode { None, Pan, Move, Connect, MoveGroup, ResizeGroup, Marquee }

        class Hit
        {
            public WorldMap.Level level;
            public string exit;
            public WorldLink link;
            public WorldMap.Frame frame;
            public bool header;
            public Vector2Int edge;

            public bool Same(Hit other)
            {
                return level == other.level && exit == other.exit && link == other.link && frame == other.frame && header == other.header && edge == other.edge;
            }
        }

        class Card
        {
            public WorldMap.Level level;
            public VisualElement root;
        }

        readonly WorldModel model;
        readonly WorldPaint paint;
        readonly WorldMenu menu;
        readonly VisualElement legend = new() { pickingMode = PickingMode.Ignore };
        readonly VisualElement groupLayer = new() { pickingMode = PickingMode.Ignore };
        readonly VisualElement cardLayer = new() { pickingMode = PickingMode.Ignore };
        readonly VisualElement overlay = new() { pickingMode = PickingMode.Ignore };
        readonly VisualElement labels = new() { pickingMode = PickingMode.Ignore };
        readonly VisualElement marquee = new() { pickingMode = PickingMode.Ignore };
        readonly VisualElement player = new() { pickingMode = PickingMode.Ignore, tooltip = "Eliza" };
        readonly List<Card> cards = new();
        WorldMap.Level live;
        Vector2 pan;
        float zoom = 6;
        bool fitted;
        DragMode drag;
        Hit pressed = new();
        Hit hovered = new();
        Vector2 pressPoint;
        Vector2 lastPoint;
        bool moved;
        string search = "";
        Rect startArea;
        int undoGroup;
        readonly List<(WorldMap.Level level, Vector2 offset, WorldMap.Frame home)> carried = new();

        public string Search
        {
            get => search;
            set
            {
                search = value;
                UpdateView();
            }
        }

        public PaintMode Paint
        {
            get => (PaintMode)EditorPrefs.GetInt("WorldConfigurator.Paint", 0);
            set
            {
                EditorPrefs.SetInt("WorldConfigurator.Paint", (int)value);
                Rebuild();
            }
        }

        public Vector2 Center => ToMap(layout.size * 0.5f);

        public WorldCanvas(WorldModel model)
        {
            this.model = model;
            paint = new WorldPaint(model);
            menu = new WorldMenu(model, this);
            legend.AddToClassList("wc-legend");
            AddToClassList("wc-canvas");
            focusable = true;
            generateVisualContent += DrawGrid;
            groupLayer.StretchToParentSize();
            cardLayer.StretchToParentSize();
            overlay.StretchToParentSize();
            labels.StretchToParentSize();
            overlay.generateVisualContent += DrawLinks;
            Add(groupLayer);
            Add(cardLayer);
            Add(overlay);
            Add(labels);
            Add(player);
            Add(marquee);
            Add(legend);
            player.AddToClassList("wc-player");
            marquee.AddToClassList("wc-marquee");
            marquee.style.display = DisplayStyle.None;
            player.style.display = DisplayStyle.None;
            schedule.Execute(TrackPlayer).Every(50);
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag());
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<KeyDownEvent>(OnKey);
            RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if(!fitted) Fit();
            });
        }

        public void Rebuild()
        {
            if(model.Map == null) return;
            UpdateLegend();
            cardLayer.Clear();
            cards.Clear();
            foreach(var level in model.Map.levels)
            {
                var card = new Card { level = level, root = new VisualElement { pickingMode = PickingMode.Ignore } };
                card.root.AddToClassList("wc-card");
                var header = new VisualElement { pickingMode = PickingMode.Ignore };
                header.AddToClassList("wc-card__header");
                if(level.handle.group != null) header.style.borderLeftColor = level.handle.group.color;
                var title = new Label(level.Name) { pickingMode = PickingMode.Ignore };
                title.AddToClassList("wc-card__title");
                header.Add(title);
                var music = new Label(MusicText(level.handle)) { pickingMode = PickingMode.Ignore };
                music.AddToClassList("wc-card__music");
                music.EnableInClassList("wc-card__music--own", level.handle.music.mode == LocationThemeMode.Own);
                header.Add(music);
                if(level.status != WorldMap.LevelStatus.None)
                {
                    var status = new Label(level.status.ToString()) { pickingMode = PickingMode.Ignore };
                    status.AddToClassList("wc-card__status");
                    status.style.backgroundColor = Color.Lerp(WorldPaint.StatusColor(level.status), Color.black, 0.35f);
                    header.Add(status);
                }
                card.root.Add(header);
                var preview = new VisualElement { pickingMode = PickingMode.Ignore };
                preview.AddToClassList("wc-card__preview");
                if(level.preview != null) preview.style.backgroundImage = level.preview;
                card.root.Add(preview);
                if(paint.TryGet(level, out var color))
                {
                    card.root.style.backgroundColor = Color.Lerp(color, Color.black, 0.3f);
                    header.style.backgroundColor = Color.Lerp(color, Color.black, 0.45f);
                    var tint = new VisualElement { pickingMode = PickingMode.Ignore };
                    tint.StretchToParentSize();
                    tint.style.backgroundColor = new Color(color.r, color.g, color.b, 0.35f);
                    preview.Add(tint);
                }
                if(!level.IsScanned)
                {
                    var empty = new Label("No preview yet") { pickingMode = PickingMode.Ignore };
                    empty.AddToClassList("wc-card__empty");
                    preview.Add(empty);
                }
                cardLayer.Add(card.root);
                cards.Add(card);
            }
            if(!fitted) Fit();
            UpdateView();
        }

        void TrackPlayer()
        {
            WorldMap.Level level = null;
            var context = EditorApplication.isPlaying ? ContextManager.Instance : null;
            if(context != null && context.player != null && model.Map != null) level = model.Map.FindScene(SceneLoader.SceneFlow.CurrentScene.name);
            player.style.display = level != null ? DisplayStyle.Flex : DisplayStyle.None;
            if(level != null)
            {
                var point = ToView((Vector2)context.player.transform.position + level.offset);
                player.style.left = point.x - 7;
                player.style.top = point.y - 7;
            }
            if(level == live) return;
            live = level;
            UpdateView();
        }

        void UpdateLegend()
        {
            paint.Refresh(Paint);
            legend.Clear();
            legend.style.display = paint.Legend.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            foreach(var (name, color) in paint.Legend)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("wc-legend__row");
                var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
                swatch.AddToClassList("wc-legend__swatch");
                swatch.style.backgroundColor = color;
                row.Add(swatch);
                row.Add(new Label(name) { pickingMode = PickingMode.Ignore });
                legend.Add(row);
            }
        }

        static string MusicText(SceneHandle handle)
        {
            if(handle.music.mode == LocationThemeMode.None) return "no music";
            var theme = handle.Music;
            return theme != null && theme.sound != null ? "♪ " + theme.sound.name : "";
        }

        void UpdateGroups()
        {
            groupLayer.Clear();
            var target = drag == DragMode.Move && moved ? model.Map.FrameAt(pressed.level) : null;
            foreach(var frame in model.Map.frames)
            {
                if(frame.group == null) continue;
                var area = GroupArea(frame);
                var color = frame.group.color;
                var active = frame.group == model.Group || frame == target;
                var root = new VisualElement { pickingMode = PickingMode.Ignore };
                root.AddToClassList("wc-group");
                root.style.left = area.x;
                root.style.top = area.y;
                root.style.width = area.width;
                root.style.height = area.height;
                root.style.borderTopColor = root.style.borderBottomColor = root.style.borderLeftColor = root.style.borderRightColor = active ? Color.Lerp(color, Color.white, 0.5f) : color;
                root.style.backgroundColor = new Color(color.r, color.g, color.b, active ? 0.14f : 0.07f);
                var sound = frame.group.music.sound;
                var header = new Label(frame.group.name + (sound != null ? "   ♪ " + sound.name : "")) { pickingMode = PickingMode.Ignore };
                header.AddToClassList("wc-group__header");
                header.style.backgroundColor = Color.Lerp(color, Color.black, active ? 0.35f : 0.55f);
                root.Add(header);
                var corner = new VisualElement { pickingMode = PickingMode.Ignore };
                corner.AddToClassList("wc-group__corner");
                corner.style.borderRightColor = corner.style.borderBottomColor = Color.Lerp(color, Color.white, hovered.frame == frame && hovered.edge == new Vector2Int(1, -1) ? 0.7f : 0.2f);
                root.Add(corner);
                if(hovered.frame == frame) ShowEdge(root, hovered.edge, Color.Lerp(color, Color.white, 0.7f));
                groupLayer.Add(root);
            }
        }

        static void ShowEdge(VisualElement root, Vector2Int edge, Color color)
        {
            if(edge.x < 0)
            {
                root.style.borderLeftColor = color;
                root.style.borderLeftWidth = 3;
            }
            if(edge.x > 0)
            {
                root.style.borderRightColor = color;
                root.style.borderRightWidth = 3;
            }
            if(edge.y > 0)
            {
                root.style.borderTopColor = color;
                root.style.borderTopWidth = 3;
            }
            if(edge.y < 0)
            {
                root.style.borderBottomColor = color;
                root.style.borderBottomWidth = 3;
            }
        }

        static Vector2Int EdgeAt(Rect area, Vector2 point)
        {
            var edge = Vector2Int.zero;
            if(Mathf.Abs(point.x - area.xMax) <= EdgeReach) edge.x = 1;
            else if(Mathf.Abs(point.x - area.xMin) <= EdgeReach) edge.x = -1;
            if(Mathf.Abs(point.y - area.yMax) <= EdgeReach) edge.y = -1;
            else if(Mathf.Abs(point.y - area.yMin) <= EdgeReach) edge.y = 1;
            if(point.x > area.xMax - 16 && point.y > area.yMax - 16) edge = new Vector2Int(1, -1);
            return edge;
        }

        void UpdateCursor()
        {
            var edge = hovered.edge;
            EnableInClassList("wc-canvas--resize-x", edge.x != 0 && edge.y == 0);
            EnableInClassList("wc-canvas--resize-y", edge.x == 0 && edge.y != 0);
            EnableInClassList("wc-canvas--resize-up", edge.x * edge.y > 0);
            EnableInClassList("wc-canvas--resize-down", edge.x * edge.y < 0);
        }

        Rect GroupArea(WorldMap.Frame frame)
        {
            var area = new Rect(ToView(new Vector2(frame.area.xMin, frame.area.yMax)), frame.area.size * zoom);
            area.yMin -= GroupHeader;
            return area;
        }

        float Visibility(WorldMap.Level level)
        {
            return model.Matches(level, search) ? 1 : 0.18f;
        }

        public void UpdateView()
        {
            if(model.Map == null) return;
            UpdateGroups();
            foreach(var card in cards)
            {
                var area = FrameArea(card.level);
                card.root.style.left = area.x;
                card.root.style.top = area.y;
                card.root.style.width = area.width;
                card.root.style.height = area.height;
                card.root.style.opacity = Visibility(card.level);
                card.root.EnableInClassList("wc-card--selected", model.Picked.Contains(card.level));
                card.root.EnableInClassList("wc-card--live", card.level == live);
                card.root.EnableInClassList("wc-card--hover", card.level == hovered.level);
                card.root.EnableInClassList("wc-card--problem", model.HasProblem(card.level, null));
            }
            labels.Clear();
            AddFullTitle(model.Level);
            if(hovered.level != model.Level) AddFullTitle(hovered.level);
            AddNote(hovered.level ?? model.Level);
            if(model.Level != null)
                foreach(var point in model.Level.points) AddLabel(model.Level, point.name);
            if(model.Link != null)
            {
                AddLabel(model.Link.from, model.Link.exit.exit);
                AddLabel(model.Link.to, model.Link.entry.exit);
            }
            if(hovered.exit != null && hovered.level != model.Level) AddLabel(hovered.level, hovered.exit);
            overlay.MarkDirtyRepaint();
            MarkDirtyRepaint();
        }

        void AddFullTitle(WorldMap.Level level)
        {
            if(level == null) return;
            var area = FrameArea(level);
            if(area.width > 190) return;
            var label = new Label(level.Name) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("wc-full-title");
            label.EnableInClassList("wc-full-title--selected", level == model.Level);
            label.style.left = area.x;
            label.style.top = area.y;
            label.style.minWidth = area.width;
            labels.Add(label);
        }

        void AddNote(WorldMap.Level level)
        {
            if(level == null || string.IsNullOrWhiteSpace(level.note)) return;
            var area = FrameArea(level);
            var label = new Label(level.note) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("wc-note");
            label.style.left = area.x;
            label.style.top = area.yMax + 4;
            label.style.maxWidth = Mathf.Max(area.width, 220);
            labels.Add(label);
        }

        void AddLabel(WorldMap.Level level, string exit)
        {
            var label = new Label(exit) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("wc-exit-label");
            var point = ToView(level.MapPoint(exit));
            label.style.left = point.x + 10;
            label.style.top = point.y - 9;
            labels.Add(label);
        }

        Vector2 ToView(Vector2 map)
        {
            return new Vector2(map.x * zoom, -map.y * zoom) + pan;
        }

        Vector2 ToMap(Vector2 view)
        {
            view = (view - pan) / zoom;
            return new Vector2(view.x, -view.y);
        }

        Rect ViewArea(WorldMap.Level level)
        {
            var area = level.MapArea;
            return new Rect(ToView(new Vector2(area.xMin, area.yMax)), area.size * zoom);
        }

        Rect FrameArea(WorldMap.Level level)
        {
            var area = ViewArea(level);
            return Rect.MinMaxRect(area.xMin - FrameSide, area.yMin - FrameTop, area.xMax + FrameSide, area.yMax + FrameSide);
        }

        void Raise(WorldMap.Level level)
        {
            var card = cards.Find(c => c.level == level);
            if(card == null) return;
            cards.Remove(card);
            cards.Add(card);
            card.root.BringToFront();
        }

        public void Fit()
        {
            if(model.Map == null || model.Map.levels.Count == 0 || float.IsNaN(layout.width) || layout.width < 10) return;
            var area = model.Level != null ? model.Level.MapArea : model.Map.levels[0].MapArea;
            if(model.Level == null)
                foreach(var level in model.Map.levels)
                    area = Union(area, level.MapArea);
            if(model.Level == null)
                foreach(var frame in model.Map.frames) area = Union(area, frame.area);
            if(model.Picked.Count > 1)
            {
                area = model.Picked[0].MapArea;
                foreach(var level in model.Picked) area = Union(area, level.MapArea);
            }
            if(model.Group != null && model.Map.FrameOf(model.Group) != null) area = model.Map.FrameOf(model.Group).area;
            zoom = Mathf.Clamp(Mathf.Min((layout.width - 60) / area.width, (layout.height - 80) / area.height), 0.3f, 60);
            pan = Vector2.zero;
            pan = layout.size * 0.5f - ToView(area.center);
            fitted = true;
            UpdateView();
        }

        static Rect Union(Rect a, Rect b)
        {
            return Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
        }

        Hit HitTest(Vector2 point)
        {
            var hit = new Hit();
            var best = 11f;
            foreach(var level in model.Map.levels)
            {
                foreach(var exit in level.points)
                {
                    var distance = (ToView(level.MapPoint(exit.name)) - point).magnitude;
                    if(distance >= best) continue;
                    best = distance;
                    hit.level = level;
                    hit.exit = exit.name;
                }
            }
            if(hit.level != null) return hit;
            best = 7;
            foreach(var link in model.Links)
            {
                Vector2 a, b, c, d;
                Curve(link, out a, out b, out c, out d);
                var previous = a;
                for(var i = 1; i <= Segments; i++)
                {
                    var next = Bezier(a, b, c, d, i / (float)Segments);
                    var distance = HandleUtility.DistancePointToLineSegment(point, previous, next);
                    if(distance < best)
                    {
                        best = distance;
                        hit.link = link;
                    }
                    previous = next;
                }
            }
            if(hit.link != null) return hit;
            for(var i = cards.Count - 1; i >= 0; i--)
            {
                if(!FrameArea(cards[i].level).Contains(point)) continue;
                hit.level = cards[i].level;
                return hit;
            }
            for(var i = model.Map.frames.Count - 1; i >= 0; i--)
            {
                var frame = model.Map.frames[i];
                var area = GroupArea(frame);
                var reach = Rect.MinMaxRect(area.xMin - EdgeReach, area.yMin - EdgeReach, area.xMax + EdgeReach, area.yMax + EdgeReach);
                if(frame.group == null || !reach.Contains(point)) continue;
                hit.frame = frame;
                hit.edge = EdgeAt(area, point);
                hit.header = hit.edge == Vector2Int.zero && point.y < area.yMin + GroupHeader;
                return hit;
            }
            return hit;
        }

        void OnDown(PointerDownEvent e)
        {
            Focus();
            Vector2 point = e.localPosition;
            pressPoint = point;
            lastPoint = point;
            moved = false;
            if(e.button != 0)
            {
                drag = DragMode.Pan;
                pressed = new Hit();
            }
            else
            {
                pressed = HitTest(point);
                if(e.shiftKey || e.actionKey)
                {
                    e.StopPropagation();
                    if(pressed.level != null)
                    {
                        drag = DragMode.None;
                        model.Toggle(pressed.level);
                        return;
                    }
                    drag = DragMode.Marquee;
                    this.CapturePointer(e.pointerId);
                    return;
                }
                if(e.clickCount == 2 && pressed.level != null)
                {
                    drag = DragMode.None;
                    var target = pressed;
                    EditorApplication.delayCall += () => LevelScanner.Open(target.level, target.exit);
                    return;
                }
                if(pressed.exit != null) drag = DragMode.Connect;
                else if(pressed.level != null) drag = DragMode.Move;
                else if(pressed.edge != Vector2Int.zero) drag = DragMode.ResizeGroup;
                else if(pressed.header) drag = DragMode.MoveGroup;
                else drag = pressed.link != null ? DragMode.None : DragMode.Pan;
                if(drag is DragMode.ResizeGroup or DragMode.MoveGroup)
                {
                    startArea = pressed.frame.area;
                    carried.Clear();
                    foreach(var level in model.Members(pressed.frame.group)) carried.Add((level, level.offset, null));
                    model.SelectGroup(pressed.frame.group);
                }
                var together = pressed.level != null && pressed.exit == null && model.Picked.Count > 1 && model.Picked.Contains(pressed.level);
                if((pressed.level != null || pressed.link != null) && !together) model.Select(pressed.level, pressed.exit, pressed.link);
                if(pressed.level != null)
                {
                    carried.Clear();
                    foreach(var level in model.Picked) carried.Add((level, level.offset, model.Map.FrameAt(level)));
                    Raise(pressed.level);
                }
            }
            this.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        void OnMove(PointerMoveEvent e)
        {
            Vector2 point = e.localPosition;
            if(!this.HasPointerCapture(e.pointerId))
            {
                Hover(HitTest(point));
                return;
            }
            if(!moved && (point - pressPoint).magnitude < 4) return;
            if(!moved && drag is DragMode.Move or DragMode.MoveGroup or DragMode.ResizeGroup)
            {
                Undo.IncrementCurrentGroup();
                undoGroup = Undo.GetCurrentGroup();
                Undo.RegisterCompleteObjectUndo(model.Map, drag == DragMode.Move ? "Move Level" : "Change Group Frame");
            }
            moved = true;
            if(drag == DragMode.Pan) pan += point - lastPoint;
            if(drag == DragMode.Move)
            {
                foreach(var (level, offset, _) in carried)
                {
                    level.offset = offset + ToMap(point) - ToMap(pressPoint);
                    level.placed = true;
                }
            }
            if(drag is DragMode.MoveGroup or DragMode.ResizeGroup) ChangeFrame(ToMap(point) - ToMap(pressPoint));
            if(drag == DragMode.Connect) hovered = HitTest(point);
            if(drag == DragMode.Marquee)
            {
                var area = Span(pressPoint, point);
                marquee.style.display = DisplayStyle.Flex;
                marquee.style.left = area.x;
                marquee.style.top = area.y;
                marquee.style.width = area.width;
                marquee.style.height = area.height;
            }
            lastPoint = point;
            UpdateView();
        }

        static Rect Span(Vector2 a, Vector2 b)
        {
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        void ChangeFrame(Vector2 delta)
        {
            if(drag == DragMode.MoveGroup)
            {
                pressed.frame.area.position = startArea.position + delta;
                foreach(var (level, offset, _) in carried) level.offset = offset + delta;
                return;
            }
            var area = startArea;
            if(pressed.edge.x < 0) area.xMin = Mathf.Min(area.xMin + delta.x, area.xMax - 25);
            if(pressed.edge.x > 0) area.xMax = Mathf.Max(area.xMax + delta.x, area.xMin + 25);
            if(pressed.edge.y < 0) area.yMin = Mathf.Min(area.yMin + delta.y, area.yMax - 15);
            if(pressed.edge.y > 0) area.yMax = Mathf.Max(area.yMax + delta.y, area.yMin + 15);
            pressed.frame.area = area;
        }

        void DropLevels()
        {
            var changes = new List<(WorldMap.Level level, LocationGroup group)>();
            foreach(var (level, _, home) in carried)
            {
                var frame = model.Map.FrameAt(level);
                if(frame != null) frame.Include(level);
                if((frame != null || home != null) && level.handle.group != frame?.group) changes.Add((level, frame?.group));
            }
            if(changes.Count > 0) model.SetGroups(changes);
            model.Map.MarkChanged();
            Undo.CollapseUndoOperations(undoGroup);
            UpdateView();
        }

        void OnUp(PointerUpEvent e)
        {
            if(!this.HasPointerCapture(e.pointerId)) return;
            var mode = drag;
            var target = HitTest(e.localPosition);
            this.ReleasePointer(e.pointerId);
            EndDrag();
            if(mode == DragMode.Move && moved) DropLevels();
            else if(mode == DragMode.Move && model.Picked.Count > 1) model.Select(pressed.level, null, null);
            if(mode == DragMode.Marquee && moved)
            {
                var area = Span(pressPoint, e.localPosition);
                model.Pick(model.Picked.Concat(model.Map.levels.Where(l => FrameArea(l).Overlaps(area))).ToList());
            }
            if(mode is DragMode.MoveGroup or DragMode.ResizeGroup && moved)
            {
                model.FrameChanged(pressed.frame, mode == DragMode.ResizeGroup ? startArea : pressed.frame.area);
                Undo.CollapseUndoOperations(undoGroup);
            }
            if(e.button == 1 && !moved)
            {
                ShowMenu(target, e.localPosition);
                return;
            }
            if(mode == DragMode.Pan && !moved && pressed.frame != null) model.SelectGroup(pressed.frame.group);
            else if(mode == DragMode.Pan && !moved) model.Select(null, null, null);
            if(mode != DragMode.Connect || !moved || target.exit == null || target.level == pressed.level) return;
            var exit = model.FindExit(pressed.level, pressed.exit);
            var entry = model.FindExit(target.level, target.exit);
            if(exit != null && entry != null) model.Connect(pressed.level, exit, target.level, entry);
        }

        void ShowMenu(Hit hit, Vector2 point)
        {
            var at = new Rect(this.LocalToWorld(point), Vector2.zero);
            if(hit.level != null && hit.exit == null && model.Picked.Count > 1 && model.Picked.Contains(hit.level))
            {
                menu.ShowLevels(at);
                return;
            }
            if(hit.frame != null) model.SelectGroup(hit.frame.group);
            else model.Select(hit.level, hit.exit, hit.link);
            if(hit.exit != null) menu.ShowExit(at, hit.level, hit.exit);
            else if(hit.level != null) menu.ShowLevel(at, ToMap(point), hit.level);
            else if(hit.link != null) menu.ShowLink(at, hit.link);
            else if(hit.frame != null) menu.ShowGroup(at, ToMap(point), hit.frame);
            else menu.ShowWorld(at, ToMap(point));
        }

        public void AskName(Vector2 at, string value, Action<string> done)
        {
            var field = new TextField { value = value };
            field.AddToClassList("wc-name");
            var place = ToView(at);
            field.style.left = Mathf.Clamp(place.x, 0, Mathf.Max(0, layout.width - 190));
            field.style.top = Mathf.Clamp(place.y, 0, Mathf.Max(0, layout.height - 26));
            field.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            field.RegisterCallback<KeyDownEvent>(e => e.StopPropagation());
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                var accept = e.keyCode is KeyCode.Return or KeyCode.KeypadEnter;
                if(!accept && e.keyCode != KeyCode.Escape) return;
                e.StopImmediatePropagation();
                var name = field.value.Trim();
                field.RemoveFromHierarchy();
                Focus();
                if(accept && name != "") EditorApplication.delayCall += () => done(name);
            }, TrickleDown.TrickleDown);
            field.RegisterCallback<FocusOutEvent>(_ => field.schedule.Execute(() =>
            {
                var focused = panel?.focusController.focusedElement as VisualElement;
                if(focused != null && focused != field && !field.Contains(focused)) field.RemoveFromHierarchy();
            }));
            Add(field);
            field.schedule.Execute(() =>
            {
                field.Focus();
                field.SelectAll();
            });
        }

        void EndDrag()
        {
            drag = DragMode.None;
            marquee.style.display = DisplayStyle.None;
            UpdateView();
        }

        void Hover(Hit hit)
        {
            if(hit.Same(hovered)) return;
            hovered = hit;
            UpdateCursor();
            UpdateView();
        }

        void OnWheel(WheelEvent e)
        {
            Vector2 point = e.localMousePosition;
            var anchor = ToMap(point);
            zoom = Mathf.Clamp(zoom * Mathf.Pow(1.06f, -e.delta.y), 0.3f, 60);
            pan += point - ToView(anchor);
            UpdateView();
            e.StopPropagation();
        }

        void OnKey(KeyDownEvent e)
        {
            if(e.keyCode == KeyCode.F && !e.actionKey) Fit();
            else if(e.keyCode == KeyCode.A && e.actionKey) model.Pick(model.Map.levels);
            else if(e.keyCode == KeyCode.Escape) model.Select(null, null, null);
            else if(e.keyCode == KeyCode.Delete && model.Link != null) model.Disconnect(model.Link);
            else return;
            e.StopPropagation();
        }

        void Curve(WorldLink link, out Vector2 a, out Vector2 b, out Vector2 c, out Vector2 d)
        {
            a = ToView(link.from.MapPoint(link.exit.exit));
            d = ToView(link.to.MapPoint(link.entry.exit));
            var reach = Mathf.Clamp((a - d).magnitude * 0.4f, 12, 160);
            b = a + ViewSide(link.from, link.exit.exit) * reach;
            c = d + ViewSide(link.to, link.entry.exit) * reach;
        }

        static Vector2 ViewSide(WorldMap.Level level, string exit)
        {
            var side = WorldModel.SideOf(level, exit);
            return new Vector2(side.x, -side.y);
        }

        static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
        {
            var u = 1 - t;
            return u * u * u * a + 3 * u * u * t * b + 3 * u * t * t * c + t * t * t * d;
        }

        void DrawGrid(MeshGenerationContext context)
        {
            var painter = context.painter2D;
            var step = 10f;
            while(step * zoom < 24) step *= 4;
            var min = ToMap(new Vector2(0, layout.height));
            var max = ToMap(new Vector2(layout.width, 0));
            painter.lineWidth = 1;
            painter.strokeColor = new Color(1, 1, 1, 0.035f);
            painter.BeginPath();
            for(var x = Mathf.Ceil(min.x / step) * step; x < max.x; x += step)
            {
                painter.MoveTo(new Vector2(ToView(new Vector2(x, 0)).x, 0));
                painter.LineTo(new Vector2(ToView(new Vector2(x, 0)).x, layout.height));
            }
            for(var y = Mathf.Ceil(min.y / step) * step; y < max.y; y += step)
            {
                painter.MoveTo(new Vector2(0, ToView(new Vector2(0, y)).y));
                painter.LineTo(new Vector2(layout.width, ToView(new Vector2(0, y)).y));
            }
            painter.Stroke();
        }

        void DrawLinks(MeshGenerationContext context)
        {
            if(model.Map == null) return;
            var painter = context.painter2D;
            foreach(var link in model.Links)
            {
                Vector2 a, b, c, d;
                Curve(link, out a, out b, out c, out d);
                var color = link.direction == LinkDirection.Both ? new Color(0.55f, 0.7f, 1f) : new Color(1f, 0.6f, 0.35f);
                if(link == hovered.link) color = Color.Lerp(color, Color.white, 0.5f);
                if(link == model.Link) color = new Color(1f, 0.8f, 0.35f);
                color.a = Mathf.Min(Visibility(link.from), Visibility(link.to));
                painter.strokeColor = color;
                painter.fillColor = color;
                painter.lineWidth = link == model.Link ? 3 : 2;
                painter.BeginPath();
                painter.MoveTo(a);
                painter.BezierCurveTo(b, c, d);
                painter.Stroke();
                if(link.direction != LinkDirection.Backward) Arrow(painter, d, (d - Bezier(a, b, c, d, 0.9f)).normalized);
                if(link.direction != LinkDirection.Forward) Arrow(painter, a, (a - Bezier(a, b, c, d, 0.1f)).normalized);
            }
            foreach(var level in model.Map.levels)
                foreach(var point in level.points) DrawExit(painter, level, point);
            if(drag != DragMode.Connect || !moved) return;
            painter.strokeColor = new Color(1f, 0.8f, 0.35f);
            painter.lineWidth = 2;
            painter.BeginPath();
            painter.MoveTo(ToView(pressed.level.MapPoint(pressed.exit)));
            painter.LineTo(hovered.exit != null ? ToView(hovered.level.MapPoint(hovered.exit)) : lastPoint);
            painter.Stroke();
        }

        static void Arrow(Painter2D painter, Vector2 end, Vector2 direction)
        {
            var side = new Vector2(-direction.y, direction.x);
            end -= direction * 7;
            painter.BeginPath();
            painter.MoveTo(end);
            painter.LineTo(end - direction * 10 + side * 5.5f);
            painter.LineTo(end - direction * 10 - side * 5.5f);
            painter.ClosePath();
            painter.Fill();
        }

        void DrawExit(Painter2D painter, WorldMap.Level level, WorldMap.ExitPoint point)
        {
            var center = ToView(level.MapPoint(point.name));
            var hot = hovered.level == level && hovered.exit == point.name;
            var active = model.Level == level && model.Exit == point.name;
            var size = hot || active ? 8f : 6f;
            painter.fillColor = active ? new Color(1f, 0.8f, 0.35f) : model.HasProblem(level, point.name) ? new Color(0.95f, 0.35f, 0.3f) : new Color(0.35f, 0.5f, 0.95f);
            var visibility = Visibility(level);
            painter.fillColor = new Color(painter.fillColor.r, painter.fillColor.g, painter.fillColor.b, visibility);
            painter.strokeColor = new Color(1, 1, 1, visibility);
            painter.lineWidth = 1.5f;
            painter.BeginPath();
            painter.MoveTo(center + new Vector2(0, -size));
            painter.LineTo(center + new Vector2(size, 0));
            painter.LineTo(center + new Vector2(0, size));
            painter.LineTo(center + new Vector2(-size, 0));
            painter.ClosePath();
            painter.Fill();
            painter.Stroke();
        }
    }
}
