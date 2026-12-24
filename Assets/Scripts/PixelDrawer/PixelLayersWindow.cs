#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

public class PixelLayersWindow : EditorWindow
{
    public static readonly Color ClipColor = new Color(0.95f, 0.3f, 0.3f, 0.35f);
    public static readonly Color ClipButtonColor = new Color(1f, 0.55f, 0.55f, 1f);

    const float RowHeight = 23f;
    const string LeftWidthPref = "PixelDrawer.TimelineLeftWidth";
    const float LeftMinWidth = 120f;

    struct Column
    {
        public int first;
        public int last;

        public bool IsBlock
        {
            get { return last > first; }
        }
    }

    class Row
    {
        public PixelLayer layer;
        public VisualElement left;
        public VisualElement right;
        public Button eye;
        public Button lockButton;
        public VisualElement clipMark;
        public Label name;
        public readonly List<VisualElement> cells = new List<VisualElement>();
    }

    [SerializeField] bool locked;
    [SerializeField] PixelCanvas canvas;

    readonly List<PixelLayer> layers = new List<PixelLayer>();
    readonly List<Row> rows = new List<Row>();
    readonly List<Label> headCells = new List<Label>();
    readonly List<Column> columns = new List<Column>();
    readonly List<VisualElement> playheads = new List<VisualElement>();
    int shownFrame = -1;
    readonly HashSet<int> selection = new HashSet<int>();
    int selectionAnchor = -1;
    int selectionCount;
    bool selectionDrag;
    VisualElement timeline;
    VisualElement dragLine;
    bool dragReady;
    bool frameDragging;
    Column dragColumn;
    PixelLayer frameDragLayer;
    Vector2 frameDragStart;
    Vector2 dragPoint;
    List<int> dragFrames;
    List<PixelArtAsset> dragArts;
    int dragGap = -1;
    Label selectionLabel;
    readonly StringBuilder keyBuilder = new StringBuilder();

    VisualElement body;
    Label empty;
    VisualElement banner;
    Label bannerText;
    PixelScrollArea leftScroll;
    PixelScrollArea rightScroll;
    PixelScrollArea headScroll;
    VisualElement leftContent;
    VisualElement rightContent;
    VisualElement headContent;
    VisualElement dropLine;
    Label canvasTitle;
    Button playButton;
    Label frameLabel;
    IntegerField durationField;
    EnumField loopField;
    Button onionButton;
    Button gearButton;
    Button smartButton;
    PixelTweenPanel smartPanel;
    VisualElement settings;
    Button dupLinkedButton;
    Button dupFullButton;
    Button mergeButton;
    Button clipButton;
    Button convertButton;
    Button uniqueButton;
    Button deleteButton;
    Slider opacitySlider;
    PopupField<PixelBlendMode> blendField;

    string structureKey;
    bool refreshQueued;
    PixelCanvas boundCanvas;
    PixelLayer renaming;
    PixelLayer dragLayer;
    Vector2 dragStart;
    bool dragging;
    int dropIndex;

    [MenuItem("Window/Pixel Canvas/Layers")]
    public static void Open()
    {
        GetWindow<PixelLayersWindow>("Pixel Layers");
    }

    void OnEnable()
    {
        Selection.selectionChanged += QueueRefresh;
        Undo.undoRedoPerformed += QueueRefresh;
        EditorApplication.hierarchyChanged += QueueRefresh;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        PixelArtOps.FramesChanged += OnFramesChanged;
        PixelFrameScope.Changed += OnScopeChanged;
        PixelFloating.Changed += OnScopeChanged;
    }

    void OnDisable()
    {
        Selection.selectionChanged -= QueueRefresh;
        Undo.undoRedoPerformed -= QueueRefresh;
        EditorApplication.hierarchyChanged -= QueueRefresh;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        PixelArtOps.FramesChanged -= OnFramesChanged;
        PixelFrameScope.Changed -= OnScopeChanged;
        PixelFloating.Changed -= OnScopeChanged;
        PixelFrameScope.SetPicked(null, new List<int>());
    }

    void OnScopeChanged()
    {
        if(canvas != null && headCells.Count > 0) UpdateState();
    }

    void OnPlayModeChanged(PlayModeStateChange state)
    {
        if(state != PlayModeStateChange.EnteredEditMode && state != PlayModeStateChange.EnteredPlayMode) return;
        EditorApplication.delayCall += () =>
        {
            if(this != null) Refresh(true);
        };
    }

    bool HasDeadRows()
    {
        for(var i = 0; i < rows.Count; i++)
            if(rows[i].layer == null) return true;
        return false;
    }

    void ShowButton(Rect rect)
    {
        var next = GUI.Toggle(rect, locked, GUIContent.none, "IN LockButton");
        if(next == locked) return;
        locked = next;
        QueueRefresh();
    }

    void OnFramesChanged(PixelCanvas changed)
    {
        if(changed == canvas) QueueRefresh();
    }

    void QueueRefresh()
    {
        if(refreshQueued) return;
        refreshQueued = true;
        EditorApplication.delayCall += () =>
        {
            refreshQueued = false;
            if(this != null) Refresh(false);
        };
    }

    void CreateGUI()
    {
        var root = rootVisualElement;
        PixelUI.Setup(root);
        root.focusable = true;
        root.RegisterCallback<KeyDownEvent>(OnKeyDown);

        body = new VisualElement();
        body.style.flexGrow = 1;
        root.Add(body);

        BuildToolbar();
        BuildSettings();
        smartPanel = new PixelTweenPanel { CollapseChanged = () => Refresh(true) };
        BuildBanner();
        BuildTimeline();
        BuildBottomBar();

        empty = PixelUI.Label("Select a Pixel Canvas or one of its layers", "pd-empty");
        root.Add(empty);

        root.schedule.Execute(() => Refresh(false)).Every(250);
        root.schedule.Execute(FollowPlayback).Every(33);
        Refresh(true);
    }

    void BuildToolbar()
    {
        var s = PixelDrawerAssets.Settings;
        var bar = new VisualElement();
        bar.AddToClassList("pd-bar");
        bar.AddToClassList("pd-bar--wrap");

        bar.Add(PixelUI.Group(
            PixelUI.IconButton("first", "First frame", () => GoTo(0)),
            PixelUI.IconButton("prev", "Previous frame (" + s.prevFrame + ")", () => Step(-1)),
            playButton = PixelUI.IconButton("play", "Play / pause (" + s.togglePlay + ")", TogglePlay),
            PixelUI.IconButton("next", "Next frame (" + s.nextFrame + ")", () => Step(1)),
            PixelUI.IconButton("last", "Last frame", () => GoTo(int.MaxValue))));

        frameLabel = PixelUI.Label("1 / 1", "pd-frame-label");
        frameLabel.tooltip = "Current frame / frame count";
        bar.Add(frameLabel);
        selectionLabel = PixelUI.Label("", "pd-sel-label");
        selectionLabel.tooltip = "Selected frames. Shift+click: range, Ctrl+click: add or remove one, Shift+drag: range, Esc: clear";
        bar.Add(selectionLabel);

        durationField = new IntegerField("ms") { tooltip = "Duration of the current frame, or of all selected frames, in milliseconds" };
        durationField.AddToClassList("pd-field-small");
        durationField.isDelayed = true;
        durationField.RegisterValueChangedCallback(e =>
        {
            if(canvas == null) return;
            var seconds = Mathf.Max(10, e.newValue) / 1000f;
            if(HasRange) PixelFrameOps.SetDuration(canvas, Selected(), seconds);
            else PixelArtOps.SetFrameDuration(canvas, canvas.frame, seconds);
        });
        bar.Add(durationField);

        bar.Add(PixelUI.Group(
            PixelUI.IconButton("frame_copy", "New frame: copy of the current one (" + s.newFrame + "), or copies of all selected frames", CopyFrames),
            PixelUI.IconButton("frame_add", "New empty frame on this layer. Chains and smart frames on the other layers go on", () => FrameOp(() => PixelArtOps.AddFrame(canvas, false))),
            PixelUI.IconButton("frame_link", "New linked frame: adds a frame to the chain, the same picture as the current one", () => FrameOp(() => PixelFrameOps.Add(canvas, PixelNewFrame.Linked))),
            PixelUI.IconButton("link", "Chain the selected frames on this layer: one picture for all of them, painting on one changes all. Press again to break the chain", ToggleChain),
            PixelUI.IconButton("arrow_left", "Move the current or selected frames left", () => MoveFrames(-1)),
            PixelUI.IconButton("arrow_right", "Move the current or selected frames right", () => MoveFrames(1)),
            Danger(PixelUI.IconButton("trash", "Delete the current or selected frames on all layers", DeleteFrames))));

        bar.Add(PixelUI.Spacer());

        loopField = new EnumField(PixelArtAsset.LoopMode.Loop) { tooltip = "Loop mode of the canvas animation" };
        loopField.style.width = 80;
        loopField.RegisterValueChangedCallback(e =>
        {
            if(canvas == null || e.newValue == null) return;
            Undo.RecordObject(canvas, "Loop Mode");
            canvas.loop = (PixelArtAsset.LoopMode)e.newValue;
            EditorUtility.SetDirty(canvas);
        });
        bar.Add(loopField);

        onionButton = PixelUI.IconButton("onion", "Onion skin: previous frame in red, next frame in green", ToggleOnion);
        gearButton = PixelUI.IconButton("gear", "Playback and onion skin settings", ToggleSettings);
        smartButton = PixelUI.IconButton("smart", "Smart frames: build the frames between two keys", ToggleSmart);
        bar.Add(smartButton);
        bar.Add(onionButton);
        bar.Add(gearButton);
        body.Add(bar);
    }

    static Button Danger(Button button)
    {
        button.AddToClassList("pd-danger");
        return button;
    }

    void BuildSettings()
    {
        settings = new VisualElement();
        settings.AddToClassList("pd-settings");
        canvasTitle = PixelUI.Label("", "pd-sub");
        settings.Add(canvasTitle);
        string[] props = { "autoPlay", "playSpeed", "unscaledTime", "randomStart", "onionOpacity", "onionRange", "smartFrames" };
        for(var i = 0; i < props.Length; i++) settings.Add(new PropertyField { bindingPath = props[i] });
        settings.EnableInClassList("pd-settings--hidden", !SessionState.GetBool("pd.timeline.settings", false));
        body.Add(settings);
    }

    void BuildBanner()
    {
        banner = new VisualElement();
        banner.AddToClassList("pd-banner");
        bannerText = new Label();
        banner.Add(bannerText);
        banner.Add(PixelUI.TextButton("Use layer frames", "Take frame count and durations from the layers", () =>
        {
            if(canvas != null) PixelArtOps.AdoptFromLayers(canvas);
            Refresh(true);
        }));
        banner.style.display = DisplayStyle.None;
        body.Add(banner);
    }

    void BuildTimeline()
    {
        var split = new TwoPaneSplitView(0, Mathf.Max(LeftMinWidth, EditorPrefs.GetFloat(LeftWidthPref, 190f)), TwoPaneSplitViewOrientation.Horizontal);
        split.AddToClassList("pd-timeline");

        var left = new VisualElement();
        left.AddToClassList("pd-tl-left");
        left.style.minWidth = LeftMinWidth;
        var leftHeader = new VisualElement();
        leftHeader.AddToClassList("pd-tl-header");
        var eyeHead = PixelUI.Icon("eye");
        eyeHead.AddToClassList("pd-icon--dim");
        eyeHead.style.marginLeft = 4;
        eyeHead.style.marginRight = 4;
        var lockHead = PixelUI.Icon("lock");
        lockHead.AddToClassList("pd-icon--dim");
        leftHeader.Add(eyeHead);
        leftHeader.Add(lockHead);
        leftHeader.Add(PixelUI.Label("Layers", "pd-dim"));
        left.Add(leftHeader);
        leftScroll = new PixelScrollArea(true, false, false);
        leftContent = new VisualElement();
        leftContent.style.paddingBottom = 16;
        leftScroll.Add(leftContent);
        dropLine = new VisualElement();
        dropLine.AddToClassList("pd-drop-line");
        leftScroll.RegisterCallback<WheelEvent>(e =>
        {
            rightScroll.ScrollBy(new Vector2(0, e.delta.y * 18f));
            e.StopPropagation();
        }, TrickleDown.TrickleDown);
        left.Add(leftScroll);
        left.RegisterCallback<GeometryChangedEvent>(e => EditorPrefs.SetFloat(LeftWidthPref, Mathf.Max(LeftMinWidth, e.newRect.width)));

        var right = new VisualElement();
        right.AddToClassList("pd-tl-right");
        headScroll = new PixelScrollArea(false, true, false);
        headScroll.style.flexGrow = 0;
        headScroll.style.flexShrink = 0;
        headScroll.style.height = 21;
        headScroll.RegisterCallback<WheelEvent>(e =>
        {
            rightScroll.ScrollBy(new Vector2(e.delta.y * 18f, 0));
            e.StopPropagation();
        }, TrickleDown.TrickleDown);
        headContent = new VisualElement();
        headContent.AddToClassList("pd-tl-header");
        headScroll.Add(headContent);
        right.Add(headScroll);
        rightScroll = new PixelScrollArea(true, true, true);
        rightContent = new VisualElement();
        rightScroll.Add(rightContent);
        rightScroll.OffsetChanged += o =>
        {
            leftScroll.Offset = new Vector2(0, o.y);
            headScroll.Offset = new Vector2(o.x, 0);
        };
        right.Add(rightScroll);

        split.Add(left);
        split.Add(right);
        RegisterDrop(split, null);
        var middle = new VisualElement();
        middle.AddToClassList("pd-tl-middle");
        middle.Add(split);
        middle.Add(smartPanel);
        body.Add(middle);

        timeline = right;
        dragLine = new VisualElement { pickingMode = PickingMode.Ignore };
        dragLine.AddToClassList("pd-drag-line");
        dragLine.style.display = DisplayStyle.None;
        right.Add(dragLine);
        right.RegisterCallback<PointerMoveEvent>(OnTimelineMove);
        right.RegisterCallback<PointerUpEvent>(OnTimelineUp);
        right.RegisterCallback<PointerCaptureOutEvent>(e => CancelDrag());
        right.schedule.Execute(ScrollWhileDragging).Every(30);
    }

    void BuildBottomBar()
    {
        var s = PixelDrawerAssets.Settings;
        var bar = new VisualElement();
        bar.AddToClassList("pd-bar");
        bar.AddToClassList("pd-bar--bottom");
        bar.AddToClassList("pd-bar--wrap");

        bar.Add(PixelUI.Group(
            PixelUI.IconButton("plus", "New layer above the selected one (" + s.newLayer + ")", NewLayer),
            dupLinkedButton = PixelUI.IconButton("duplicate", "Duplicate linked: the copy shares pixels with the original", () => WithLayer(l => PixelLayerOps.DuplicateLayer(l, false))),
            dupFullButton = PixelUI.IconButton("duplicate_full", "Duplicate full copy: the copy gets its own pixels", () => WithLayer(l => PixelLayerOps.DuplicateLayer(l, true))),
            mergeButton = PixelUI.IconButton("merge", "Merge down into the layer below (" + s.mergeDown + ")", () => WithLayer(l => PixelLayerOps.MergeDown(l))),
            clipButton = PixelUI.IconButton("clip", "Clip with layer below: shows only over the pixels of the layer below", () => WithLayer(l => PixelLayerOps.SetClip(l, !l.clip))),
            PixelUI.IconButton("correction", "New correction layer: brightness, hue, levels, curves, gradient map...", ShowCorrectionMenu)));

        bar.Add(PixelUI.Group(
            uniqueButton = PixelUI.IconButton("link", "Make unique: stop sharing pixels with linked copies", () => WithLayer(l => PixelLayerOps.MakeUnique(l))),
            convertButton = PixelUI.IconButton("convert", "Convert to Pixel Art asset: own frames and glow", () => WithLayer(l => PixelArtOps.ConvertLayer(l))),
            deleteButton = Danger(PixelUI.IconButton("trash", "Delete layer", () => WithLayer(PixelLayerOps.DeleteLayer)))));

        opacitySlider = new Slider("Opacity", 0f, 1f) { showInputField = true, tooltip = "Opacity of the selected layer" };
        opacitySlider.AddToClassList("pd-slider");
        opacitySlider.style.minWidth = 160;
        opacitySlider.RegisterValueChangedCallback(e =>
        {
            var layer = ActiveLayer();
            if(layer == null) return;
            Undo.RecordObject(layer, "Layer Opacity");
            layer.opacity = Mathf.Clamp01(e.newValue);
            layer.Apply();
            EditorUtility.SetDirty(layer);
            SceneView.RepaintAll();
        });
        bar.Add(opacitySlider);

        var modes = new List<PixelBlendMode>((PixelBlendMode[])System.Enum.GetValues(typeof(PixelBlendMode)));
        blendField = new PopupField<PixelBlendMode>(modes, PixelBlendMode.Normal, BlendName, BlendName)
        {
            tooltip = "Blend mode of the selected layer. Modes marked 'preview' are shown live only in the editor (CPU backdrop); in play mode and builds they look Normal until merged or baked."
        };
        blendField.style.width = 130;
        blendField.RegisterValueChangedCallback(e =>
        {
            var layer = ActiveLayer();
            if(layer == null || layer.IsCorrection || layer.blendMode == e.newValue) return;
            Undo.RecordObject(layer, "Blend Mode");
            layer.blendMode = e.newValue;
            EditorUtility.SetDirty(layer);
            PixelCanvasSync.Sync(canvas);
            SceneView.RepaintAll();
        });
        bar.Add(blendField);
        body.Add(bar);
    }

    void Refresh(bool force)
    {
        if(body == null) return;
        FindCanvas();
        var has = canvas != null;
        body.style.display = has ? DisplayStyle.Flex : DisplayStyle.None;
        empty.style.display = has ? DisplayStyle.None : DisplayStyle.Flex;
        if(!has) return;

        if(boundCanvas != canvas)
        {
            boundCanvas = canvas;
            settings.Unbind();
            settings.Bind(new SerializedObject(canvas));
            force = true;
            ClearSelection();
        }

        var key = StructureKey();
        if(force || key != structureKey || HasDeadRows())
        {
            structureKey = key;
            Rebuild();
        }
        UpdateState();
    }

    void FindCanvas()
    {
        if(locked && canvas != null) return;
        var go = Selection.activeGameObject;
        if(go == null || !go.scene.IsValid()) return;
        var found = go.GetComponentInParent<PixelCanvas>(true);
        if(found != null) canvas = found;
    }

    PixelLayer ActiveLayer()
    {
        var go = Selection.activeGameObject;
        var layer = go != null ? go.GetComponent<PixelLayer>() : null;
        return layer != null && canvas != null && layer.Root == canvas ? layer : null;
    }

    void CollectLayers()
    {
        layers.Clear();
        if(canvas == null) return;
        var t = canvas.transform;
        for(var i = 0; i < t.childCount; i++)
        {
            var l = t.GetChild(i).GetComponent<PixelLayer>();
            if(l != null) layers.Add(l);
        }
    }

    string StructureKey()
    {
        CollectLayers();
        var sb = keyBuilder;
        sb.Length = 0;
        sb.Append(canvas.GetInstanceID()).Append('|').Append(canvas.FrameCount).Append('|');
        for(var i = 0; i < layers.Count; i++)
        {
            var l = layers[i];
            sb.Append(l.GetInstanceID()).Append(':').Append(l.name).Append(':').Append(PixelLayerOps.LinkCount(l));
            if(l.IsCorrection) sb.Append(":c").Append((int)l.correction.type);
            var art = l.art;
            if(art != null)
            {
                sb.Append(':').Append(art.GetInstanceID());
                for(var f = 0; f < art.frames.Count; f++)
                {
                    var frame = art.frames[f];
                    sb.Append(',').Append(art.HasPixels(frame) ? frame.dataIndex : -1).Append('l').Append(frame.link);
                }
                for(var t = 0; t < art.tweens.Count; t++) sb.Append(",t").Append(art.tweens[t].start).Append('-').Append(art.tweens[t].end).Append(art.tweens[t].collapsed ? 'c' : 'o');
            }
            sb.Append(';');
        }
        return sb.ToString();
    }

    void Rebuild()
    {
        renaming = null;
        rows.Clear();
        headCells.Clear();
        playheads.Clear();
        shownFrame = -1;
        leftContent.Clear();
        rightContent.Clear();
        headContent.Clear();

        var count = canvas.FrameCount;
        BuildColumns(count);
        for(var c = 0; c < columns.Count; c++)
        {
            var column = columns[c];
            var cell = new Label(column.IsBlock ? (column.first + 1) + " … " + (column.last + 1) : (column.first + 1).ToString());
            cell.AddToClassList("pd-tl-head-cell");
            VisualElement playhead = null;
            if(column.IsBlock)
            {
                cell.AddToClassList("pd-tl-head-cell--block");
                playhead = new VisualElement { pickingMode = PickingMode.Ignore };
                playhead.AddToClassList("pd-tl-playhead");
                cell.Add(playhead);
            }
            else if(IsSmart(column.first)) cell.AddToClassList("pd-tl-head-cell--smart");
            RegisterCell(cell, column, null);
            headContent.Add(cell);
            headCells.Add(cell);
            playheads.Add(playhead);
        }

        for(var i = 0; i < layers.Count; i++) rows.Add(BuildRow(layers[i]));
        leftContent.Add(dropLine);

        var layerFrames = PixelArtOps.MaxLayerFrames(canvas);
        var mismatch = layerFrames > count;
        banner.style.display = mismatch ? DisplayStyle.Flex : DisplayStyle.None;
        if(mismatch) bannerText.text = "Some layers have " + layerFrames + " frames, the canvas timeline has " + count + ".";
    }

    void BuildColumns(int count)
    {
        columns.Clear();
        var arts = LayerArts();
        for(var f = 0; f < count; f++)
        {
            var last = f;
            if(PixelTweens.IsHidden(arts, f))
                while(last + 1 < count && PixelTweens.IsHidden(arts, last + 1)) last++;
            columns.Add(new Column { first = f, last = last });
            f = last;
        }
    }

    List<PixelArtAsset> LayerArts()
    {
        var arts = new List<PixelArtAsset>();
        for(var i = 0; i < layers.Count; i++)
            if(layers[i] != null && layers[i].art != null && !arts.Contains(layers[i].art)) arts.Add(layers[i].art);
        return arts;
    }

    bool IsSmart(int frame)
    {
        for(var i = 0; i < layers.Count; i++)
            if(PixelTweens.FindInner(layers[i].art, frame) != null) return true;
        return false;
    }

    void RegisterCell(VisualElement cell, Column column, PixelLayer layer)
    {
        cell.RegisterCallback<PointerDownEvent>(e =>
        {
            if(e.button != 0) return;
            e.StopPropagation();
            if(layer != null) SelectLayer(layer);
            if(e.clickCount == 2 && IsSmart(column.first))
            {
                dragReady = false;
                SetCollapsed(column, !column.IsBlock);
                return;
            }
            rootVisualElement.Focus();
            var toggle = e.ctrlKey || e.commandKey;
            var plain = !e.shiftKey && !toggle;
            selectionDrag = e.shiftKey;
            dragReady = plain;
            dragColumn = column;
            frameDragLayer = layer;
            frameDragStart = e.position;
            if(plain && HasRange && selection.Contains(column.first)) return;
            PickFrames(column, FrameUnder(cell, column, e.localPosition.x), e.shiftKey, toggle);
        });
        cell.RegisterCallback<PointerEnterEvent>(e =>
        {
            if((e.pressedButtons & 1) == 0) selectionDrag = false;
            if(!selectionDrag || selectionAnchor < 0) return;
            SelectRange(selectionAnchor, column);
            UpdateState();
        });
        cell.AddManipulator(new ContextualMenuManipulator(e =>
        {
            if(layer != null) SelectLayer(layer);
            if(HasRange && selection.Contains(column.first))
            {
                SelectionMenu(e);
                return;
            }
            var frame = column.IsBlock && canvas != null && canvas.frame >= column.first && canvas.frame <= column.last ? canvas.frame : column.first;
            if(IsSmart(frame))
            {
                e.menu.AppendAction(column.IsBlock ? "Expand Smart Frames" : "Collapse Smart Frames", a => SetCollapsed(column, !column.IsBlock));
                e.menu.AppendSeparator();
            }
            FrameMenu(e, frame);
        }));
    }

    void OnTimelineMove(PointerMoveEvent e)
    {
        dragPoint = e.position;
        if(!dragReady && !frameDragging) return;
        if((e.pressedButtons & 1) == 0)
        {
            CancelDrag();
            return;
        }
        if(!frameDragging)
        {
            if(((Vector2)e.position - frameDragStart).magnitude < 6 || !BeginDrag()) return;
            timeline.CapturePointer(e.pointerId);
        }
        UpdateDrag();
        e.StopPropagation();
    }

    bool BeginDrag()
    {
        dragReady = false;
        if(canvas == null || (frameDragLayer != null && frameDragLayer.art == null)) return false;
        dragArts = frameDragLayer != null ? new List<PixelArtAsset> { frameDragLayer.art } : LayerArts();
        var frames = new List<int>();
        if(HasRange && selection.Contains(dragColumn.first)) frames.AddRange(Selected());
        else
            for(var f = dragColumn.first; f <= dragColumn.last; f++) frames.Add(f);
        dragFrames = PixelFrameOps.WithSpans(dragArts, frames);
        if(dragFrames.Count >= canvas.FrameCount) return false;
        frameDragging = true;
        selection.Clear();
        selection.UnionWith(dragFrames);
        selectionCount = canvas.FrameCount;
        UpdateState();
        return true;
    }

    void UpdateDrag()
    {
        var gap = canvas.FrameCount;
        for(var c = 0; c < headCells.Count; c++)
        {
            if(dragPoint.x >= headCells[c].worldBound.center.x) continue;
            gap = columns[c].first;
            break;
        }
        dragGap = PixelFrameOps.SnapGap(dragArts, dragFrames, gap, 0);
        var x = headCells[headCells.Count - 1].worldBound.xMax;
        for(var c = 0; c < columns.Count; c++)
        {
            if(columns[c].last < dragGap) continue;
            x = headCells[c].worldBound.xMin;
            break;
        }
        dragLine.style.left = x - timeline.worldBound.xMin - 1;
        dragLine.style.display = DisplayStyle.Flex;
    }

    void ScrollWhileDragging()
    {
        if(!frameDragging) return;
        var area = timeline.worldBound;
        var speed = dragPoint.x > area.xMax - 24 ? 10 : dragPoint.x < area.xMin + 24 ? -10 : 0;
        if(speed == 0) return;
        rightScroll.ScrollBy(new Vector2(speed, 0));
        UpdateDrag();
    }

    void OnTimelineUp(PointerUpEvent e)
    {
        if(frameDragging)
        {
            var gap = dragGap;
            var frames = dragFrames;
            var only = frameDragLayer != null ? frameDragLayer.art : null;
            CancelDrag();
            timeline.ReleasePointer(e.pointerId);
            var moved = PixelFrameOps.MoveTo(canvas, only, frames, gap);
            Select(moved ?? frames);
            return;
        }
        if(dragReady && HasRange && selection.Contains(dragColumn.first)) PickFrames(dragColumn, dragColumn.first, false, false);
        dragReady = false;
    }

    void CancelDrag()
    {
        dragReady = false;
        frameDragging = false;
        dragGap = -1;
        if(dragLine != null) dragLine.style.display = DisplayStyle.None;
    }

    void ToggleChain()
    {
        if(canvas == null) return;
        var layer = ActiveLayer();
        var frames = Selected();
        if(layer != null && PixelFrameOps.IsChain(layer.art, frames)) PixelFrameOps.Unlink(canvas, layer, frames);
        else if(!PixelFrameOps.Link(canvas, layer, frames)) return;
        Refresh(true);
    }

    bool HasRange
    {
        get { return selection.Count > 1; }
    }

    List<int> Selected()
    {
        var list = new List<int>(selection);
        if(list.Count < 2)
        {
            list.Clear();
            list.Add(canvas != null ? canvas.frame : 0);
        }
        list.Sort();
        return list;
    }

    void PickFrames(Column column, int frame, bool range, bool toggle)
    {
        if(range)
        {
            if(selectionAnchor < 0) selectionAnchor = canvas.frame;
            SelectRange(selectionAnchor, column);
            GoTo(frame);
            UpdateState();
            return;
        }
        if(toggle)
        {
            if(selection.Count == 0) SelectRange(canvas.frame, ColumnOf(canvas.frame));
            var remove = selection.Contains(column.first);
            for(var f = column.first; f <= column.last; f++)
            {
                if(remove) selection.Remove(f);
                else selection.Add(f);
            }
            selectionAnchor = frame;
            if(!remove) GoTo(frame);
            else if(selection.Count > 0 && !selection.Contains(canvas.frame))
            {
                var left = new List<int>(selection);
                left.Sort();
                GoTo(left[left.Count - 1]);
            }
            UpdateState();
            return;
        }
        ClearSelection();
        selectionAnchor = frame;
        GoTo(frame);
        UpdateState();
    }

    Column ColumnOf(int frame)
    {
        for(var i = 0; i < columns.Count; i++)
            if(frame >= columns[i].first && frame <= columns[i].last) return columns[i];
        return new Column { first = frame, last = frame };
    }

    void SelectRange(int anchor, Column to)
    {
        var from = ColumnOf(anchor);
        selection.Clear();
        selectionCount = canvas.FrameCount;
        for(var f = Mathf.Min(from.first, to.first); f <= Mathf.Max(from.last, to.last); f++) selection.Add(f);
    }

    void Select(List<int> frames)
    {
        selection.Clear();
        selection.UnionWith(frames);
        selectionCount = canvas.FrameCount;
        selectionAnchor = frames.Count > 0 ? frames[0] : -1;
        Refresh(true);
    }

    void ClearSelection()
    {
        selection.Clear();
        selectionAnchor = -1;
    }

    void ValidateSelection()
    {
        if(selection.Count == 0)
        {
            selectionCount = canvas.FrameCount;
            return;
        }
        if(selectionCount != canvas.FrameCount || (selection.Count > 1 && !selection.Contains(canvas.frame))) ClearSelection();
    }

    void CopyFrames()
    {
        if(!HasRange) FrameOp(() => PixelArtOps.AddFrame(canvas, true));
        else DuplicateFrames(false);
    }

    void DuplicateFrames(bool reversed)
    {
        if(canvas != null) Select(PixelFrameOps.Duplicate(canvas, Selected(), reversed));
    }

    void MoveFrames(int dir)
    {
        if(canvas == null) return;
        var moved = PixelFrameOps.Move(canvas, Selected(), dir);
        if(moved != null) Select(moved);
    }

    void ReverseFrames()
    {
        var frames = Selected();
        if(PixelFrameOps.Reverse(canvas, frames)) Select(frames);
    }

    void DeleteFrames()
    {
        if(!HasRange)
        {
            FrameOp(() => PixelArtOps.DeleteFrame(canvas));
            return;
        }
        if(!PixelFrameOps.Delete(canvas, Selected())) return;
        ClearSelection();
        Refresh(true);
    }

    void CreateSmart(int from, int to)
    {
        var gap = to - from - 1;
        if(!PixelTweens.Create(canvas, ActiveLayer(), from, to, gap > 0 ? gap : smartPanel.NewCount)) return;
        ClearSelection();
        smartPanel.IsOpen = true;
        PixelArtOps.SetCanvasFrame(canvas, from, true);
        Refresh(true);
    }

    void SelectAllFrames()
    {
        var frames = new List<int>();
        for(var f = 0; f < canvas.FrameCount; f++) frames.Add(f);
        Select(frames);
    }

    public bool HandleSelectionKey(KeyCode key)
    {
        if(canvas == null || !HasRange) return false;
        if(key == KeyCode.Delete)
        {
            EditorApplication.delayCall += () =>
            {
                if(this != null && canvas != null && HasRange) DeleteFrames();
            };
            return true;
        }
        if(key != KeyCode.Escape) return false;
        if(frameDragging) CancelDrag();
        ClearSelection();
        UpdateState();
        return true;
    }

    void SelectionMenu(ContextualMenuPopulateEvent e)
    {
        var frames = Selected();
        var row = PixelFrameOps.IsContiguous(frames) ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled;
        e.menu.AppendAction("Duplicate " + frames.Count + " Frames", a => DuplicateFrames(false));
        e.menu.AppendAction("Duplicate Reversed (there and back)", a => DuplicateFrames(true));
        var layer = ActiveLayer();
        var chain = layer != null && PixelFrameOps.IsChain(layer.art, frames);
        e.menu.AppendAction(chain ? "Break Chain On This Layer" : "Chain On This Layer", a => ToggleChain(), layer != null && layer.art != null ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        e.menu.AppendAction("Reverse Order", a => ReverseFrames(), row);
        e.menu.AppendSeparator();
        e.menu.AppendAction("Move Left", a => MoveFrames(-1), frames[0] > 0 ? row : DropdownMenuAction.Status.Disabled);
        e.menu.AppendAction("Move Right", a => MoveFrames(1), frames[frames.Count - 1] < canvas.FrameCount - 1 ? row : DropdownMenuAction.Status.Disabled);
        e.menu.AppendSeparator();
        e.menu.AppendAction("Create Smart Frames " + (frames[0] + 1) + " … " + (frames[frames.Count - 1] + 1), a => CreateSmart(frames[0], frames[frames.Count - 1]));
        e.menu.AppendAction("Select All Frames", a => SelectAllFrames());
        e.menu.AppendSeparator();
        e.menu.AppendAction("Delete " + frames.Count + " Frames", a => DeleteFrames());
        e.StopPropagation();
    }

    static int FrameUnder(VisualElement cell, Column column, float x)
    {
        if(!column.IsBlock || cell.layout.width <= 0) return column.first;
        var count = column.last - column.first + 1;
        return column.first + Mathf.Clamp(Mathf.FloorToInt(x / cell.layout.width * count), 0, count - 1);
    }

    void SetCollapsed(Column column, bool collapsed)
    {
        PixelTweens.SetCollapsed(LayerArts(), column.first - 1, column.last + 1, collapsed);
        Refresh(true);
    }

    VisualElement BuildBlock(PixelLayer layer, Column column)
    {
        var cell = new VisualElement();
        cell.AddToClassList("pd-tl-cell");
        cell.AddToClassList("pd-tl-cell--block");
        var bar = new Label { pickingMode = PickingMode.Ignore };
        bar.AddToClassList("pd-block");
        cell.Add(bar);
        var art = layer.art;
        var count = column.last - column.first + 1;
        var smart = 0;
        var own = new HashSet<int>();
        for(var f = column.first; art != null && f <= column.last && f < art.frames.Count; f++)
        {
            if(PixelTweens.FindInner(art, f) != null) smart++;
            else if(art.HasPixels(art.frames[f]) && !AssetPixelStore.SameData(art.frames[f], art.frames[column.first - 1])) own.Add(art.frames[f].dataIndex);
        }
        var drawn = own.Count;
        if(smart > 0)
        {
            bar.AddToClassList("pd-block--smart");
            bar.text = smart == count && drawn == 0 ? smart.ToString() : smart + " + " + (count - smart);
            cell.tooltip = smart + " smart frames. Double-click to expand.";
        }
        else if(drawn > 0)
        {
            bar.AddToClassList("pd-block--drawn");
            bar.text = "● " + drawn;
            cell.tooltip = "This layer has " + drawn + " own drawings inside the folded range. Double-click to expand.";
        }
        else
        {
            bar.AddToClassList("pd-block--hold");
            cell.tooltip = "Nothing new on this layer inside the folded range. Double-click to expand.";
        }
        return cell;
    }

    void FollowPlayback()
    {
        if(canvas == null || body == null || !PixelArtPreview.IsPlaying(canvas)) return;
        UpdatePlayhead();
    }

    void UpdatePlayhead()
    {
        var frame = Mathf.Clamp(PixelArtPreview.FrameOf(canvas), 0, canvas.FrameCount - 1);
        if(frame == shownFrame) return;
        shownFrame = frame;
        for(var c = 0; c < columns.Count && c < headCells.Count; c++)
        {
            var column = columns[c];
            var current = frame >= column.first && frame <= column.last;
            headCells[c].EnableInClassList("pd-tl-head-cell--current", current);
            for(var i = 0; i < rows.Count; i++)
                if(c < rows[i].cells.Count) rows[i].cells[c].EnableInClassList("pd-tl-cell--current", current);
            if(playheads[c] == null) continue;
            playheads[c].style.display = current ? DisplayStyle.Flex : DisplayStyle.None;
            playheads[c].style.left = Length.Percent(100f * (frame - column.first) / (column.last - column.first + 1));
        }
        frameLabel.text = (frame + 1) + " / " + canvas.FrameCount;
    }

    Row BuildRow(PixelLayer layer)
    {
        var row = new Row { layer = layer };

        row.left = new VisualElement();
        row.left.AddToClassList("pd-tl-row");
        row.eye = PixelUI.IconButton("eye", "Show / hide", () => ToggleVisible(layer));
        row.eye.AddToClassList("pd-btn--small");
        row.lockButton = PixelUI.IconButton("unlock", "Lock: no drawing on this layer", () => ToggleLock(layer));
        row.lockButton.AddToClassList("pd-btn--small");
        row.clipMark = PixelUI.Icon("clip");
        row.clipMark.AddToClassList("pd-tl-clipmark");
        row.clipMark.tooltip = "Clipped to the layer below";
        row.clipMark.pickingMode = PickingMode.Position;
        row.name = PixelUI.Label(layer.name, "pd-tl-name");
        row.left.Add(row.eye);
        row.left.Add(row.lockButton);
        row.left.Add(row.clipMark);
        if(layer.IsCorrection)
        {
            row.lockButton.style.visibility = Visibility.Hidden;
            var kindIcon = PixelUI.Icon("correction");
            kindIcon.tooltip = "Correction layer: " + ObjectNames.NicifyVariableName(layer.correction.type.ToString()) + ". Double-click to edit.";
            kindIcon.pickingMode = PickingMode.Position;
            row.left.Add(kindIcon);
            row.name.AddToClassList("pd-tl-name--correction");
        }
        row.left.Add(row.name);

        var links = PixelLayerOps.LinkCount(layer);
        if(links > 1)
        {
            var badge = new VisualElement();
            badge.AddToClassList("pd-tl-badge");
            var icon = PixelUI.Icon("link");
            icon.style.width = 12;
            icon.style.height = 12;
            badge.Add(icon);
            badge.Add(new Label("x" + links));
            badge.tooltip = "Linked: " + links + " layers share these pixels. Painting here changes all of them.";
            row.left.Add(badge);
        }

        row.left.RegisterCallback<PointerDownEvent>(e => OnRowPointerDown(e, row));
        row.left.RegisterCallback<PointerMoveEvent>(e => OnRowPointerMove(e, row));
        row.left.RegisterCallback<PointerUpEvent>(e => OnRowPointerUp(e, row));
        row.left.AddManipulator(new ContextualMenuManipulator(e => LayerMenu(e, layer)));
        RegisterDrop(row.left, layer);
        leftContent.Add(row.left);

        row.right = new VisualElement();
        row.right.AddToClassList("pd-tl-row");
        var art = layer.art;
        for(var c = 0; c < columns.Count; c++)
        {
            var column = columns[c];
            if(column.IsBlock)
            {
                var block = BuildBlock(layer, column);
                RegisterCell(block, column, layer);
                row.right.Add(block);
                row.cells.Add(block);
                continue;
            }
            var f = column.first;
            var cell = new VisualElement();
            cell.AddToClassList("pd-tl-cell");
            var cel = new VisualElement();
            cel.AddToClassList("pd-cel");
            cel.pickingMode = PickingMode.Ignore;
            if(layer.IsCorrection)
            {
                cel.AddToClassList("pd-cel--correction");
                cell.tooltip = "Correction layer: applies on every frame";
            }
            else if(art == null)
            {
                cel.AddToClassList("pd-cel--static");
                cell.tooltip = "PNG layer: the same image on every frame. Convert it to a Pixel Art asset to give it frames.";
            }
            else if(f >= art.frames.Count || !art.HasPixels(art.frames[f]))
            {
                cel.AddToClassList("pd-cel--empty");
            }
            else if(art.frames[f].link != 0 && IsLinked(art, f))
            {
                cel.AddToClassList("pd-cel--chain");
                if(f > 0 && art.frames[f - 1].link == art.frames[f].link)
                {
                    var chain = new VisualElement { pickingMode = PickingMode.Ignore };
                    chain.AddToClassList("pd-cel-chain");
                    cell.Add(chain);
                }
                cell.tooltip = "Chain: the same picture on all linked frames of this layer. Painting here changes all of them.";
            }
            else if(f > 0 && f < art.frames.Count && art.frames[f].dataIndex >= 0 && art.frames[f].dataIndex == art.frames[f - 1].dataIndex)
            {
                var link = new VisualElement();
                link.AddToClassList("pd-cel-link");
                link.pickingMode = PickingMode.Ignore;
                cell.Add(link);
                cell.tooltip = "Same picture as the previous frame, but independent";
            }
            cell.Add(cel);
            var tween = PixelTweens.FindInner(art, f);
            if(tween != null)
            {
                cell.AddToClassList("pd-tl-cell--smart");
                cel.AddToClassList("pd-cel--smart");
                cell.tooltip = "Smart frame between keys " + (tween.start + 1) + " and " + (tween.end + 1) + ". Draw on it to turn it into a key. Double-click to collapse.";
            }
            RegisterCell(cell, column, layer);
            row.right.Add(cell);
            row.cells.Add(cell);
        }
        RegisterDrop(row.right, layer);
        rightContent.Add(row.right);
        return row;
    }

    static bool IsLinked(PixelArtAsset art, int frame)
    {
        for(var i = 0; i < art.frames.Count; i++)
            if(i != frame && art.frames[i].link == art.frames[frame].link) return true;
        return false;
    }

    void RegisterDrop(VisualElement target, PixelLayer layer)
    {
        target.RegisterCallback<DragUpdatedEvent>(e =>
        {
            if(canvas == null || !PixelImageImport.HasImages()) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            e.StopPropagation();
        });
        target.RegisterCallback<DragPerformEvent>(e =>
        {
            if(canvas == null || !PixelImageImport.HasImages()) return;
            DragAndDrop.AcceptDrag();
            var images = PixelImageImport.FromDrag();
            var c = canvas;
            EditorApplication.delayCall += () =>
            {
                if(layer != null) PixelImageImport.PasteInto(layer, images, null);
                else PixelImageImport.PasteAsLayers(c, ActiveLayer(), images, null);
                Refresh(true);
            };
            e.StopPropagation();
        });
    }

    void UpdateState()
    {
        ValidateSelection();
        var active = ActiveLayer();
        var frame = Mathf.Clamp(canvas.frame, 0, canvas.FrameCount - 1);
        for(var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var l = row.layer;
            if(l == null) continue;
            var selected = l == active;
            var clip = l.clip && l.clipped;
            row.left.EnableInClassList("pd-tl-row--selected", selected);
            row.right.EnableInClassList("pd-tl-row--selected", selected);
            row.left.EnableInClassList("pd-tl-row--clip", clip);
            row.right.EnableInClassList("pd-tl-row--clip", clip);
            row.left.EnableInClassList("pd-tl-row--hidden", !l.visible);
            PixelUI.SetButtonIcon(row.eye, l.visible ? "eye" : "eye_off");
            PixelUI.SetButtonIcon(row.lockButton, l.locked ? "lock" : "unlock");
            row.eye.Q(className: "pd-icon").EnableInClassList("pd-icon--dim", !l.visible);
            row.lockButton.Q(className: "pd-icon").EnableInClassList("pd-icon--dim", !l.locked);
            row.clipMark.style.visibility = l.clip ? Visibility.Visible : Visibility.Hidden;
        }
        selectionLabel.text = HasRange ? selection.Count + " sel" : "";
        PixelFrameScope.SetPicked(canvas, HasRange ? Selected() : new List<int>());
        var scope = new HashSet<int>();
        if(PixelFloating.Keeps(canvas)) scope.UnionWith(PixelFloating.ClipFrames);
        else if(PixelFrameScope.IsMulti(active)) scope.UnionWith(PixelFrameScope.Frames(active));
        for(var c = 0; c < headCells.Count; c++)
        {
            var column = columns[c];
            var picked = HasRange && selection.Contains(column.first);
            headCells[c].EnableInClassList("pd-tl-head-cell--picked", picked);
            var scoped = false;
            for(var f = column.first; f <= column.last; f++) scoped |= scope.Contains(f);
            for(var i = 0; i < rows.Count; i++)
            {
                if(c >= rows[i].cells.Count) continue;
                rows[i].cells[c].EnableInClassList("pd-tl-cell--picked", picked);
                rows[i].cells[c].EnableInClassList("pd-tl-cell--scope", scoped && rows[i].layer == active);
            }
            var time = 0f;
            for(var f = column.first; f <= column.last; f++) time += canvas.FrameDuration(f);
            headCells[c].tooltip = (column.IsBlock ? "Smart frames " + (column.first + 1) + " … " + (column.last + 1) : "Frame " + (column.first + 1)) + " · " + Mathf.RoundToInt(time * 1000f) + " ms";
        }
        UpdatePlayhead();

        var playing = PixelArtPreview.IsPlaying(canvas);
        PixelUI.SetButtonIcon(playButton, playing ? "pause" : "play");
        PixelUI.SetOn(playButton, playing);
        if(durationField.focusController == null || durationField.focusController.focusedElement != durationField)
            durationField.SetValueWithoutNotify(Mathf.RoundToInt(canvas.FrameDuration(frame) * 1000f));
        loopField.SetValueWithoutNotify(canvas.loop);
        PixelUI.SetOn(onionButton, canvas.onionSkin);
        PixelUI.SetOn(smartButton, smartPanel.IsOpen);
        smartPanel.Show(canvas, active, Selected());
        PixelUI.SetOn(gearButton, !settings.ClassListContains("pd-settings--hidden"));
        canvasTitle.text = canvas.name.ToUpperInvariant();

        var has = active != null;
        dupLinkedButton.SetEnabled(has);
        dupFullButton.SetEnabled(has);
        mergeButton.SetEnabled(has && PixelLayerOps.LayerBelow(active) != null);
        clipButton.SetEnabled(has);
        clipButton.EnableInClassList("pd-clip-on", has && active.clip);
        uniqueButton.SetEnabled(has && !active.IsCorrection && PixelLayerOps.LinkCount(active) > 1);
        convertButton.SetEnabled(has && !active.IsCorrection && active.art == null);
        dupFullButton.SetEnabled(has && !active.IsCorrection);
        deleteButton.SetEnabled(has);
        opacitySlider.SetEnabled(has);
        if(has) opacitySlider.SetValueWithoutNotify(active.opacity);
        blendField.SetEnabled(has && !active.IsCorrection);
        if(has) blendField.SetValueWithoutNotify(active.blendMode);
    }

    static string BlendName(PixelBlendMode mode)
    {
        var name = ObjectNames.NicifyVariableName(mode.ToString());
        if(mode == PixelBlendMode.AddGlow) name = "Add (Glow)";
        return PixelBlend.IsLive(mode) ? name : name + "  · preview";
    }

    void SelectLayer(PixelLayer layer)
    {
        if(layer != null && Selection.activeGameObject != layer.gameObject) Selection.activeGameObject = layer.gameObject;
    }

    void GoTo(int index)
    {
        if(canvas == null) return;
        var target = Mathf.Clamp(index, 0, canvas.FrameCount - 1);
        if(target == canvas.frame && !PixelArtPreview.IsPlaying(canvas)) return;
        PixelArtOps.SetCanvasFrame(canvas, target, true);
    }

    void Step(int dir)
    {
        if(canvas != null) PixelArtOps.StepFrame(canvas, dir);
    }

    void TogglePlay()
    {
        if(canvas != null) PixelArtPreview.Toggle(canvas);
        UpdateState();
    }

    void FrameOp(System.Action action)
    {
        if(canvas == null) return;
        action();
        Refresh(true);
    }

    void ToggleOnion()
    {
        if(canvas == null) return;
        Undo.RecordObject(canvas, "Onion Skin");
        canvas.onionSkin = !canvas.onionSkin;
        EditorUtility.SetDirty(canvas);
        SceneView.RepaintAll();
        UpdateState();
    }

    void ToggleSmart()
    {
        smartPanel.IsOpen = !smartPanel.IsOpen;
        UpdateState();
    }

    void ToggleSettings()
    {
        var hidden = !settings.ClassListContains("pd-settings--hidden");
        settings.EnableInClassList("pd-settings--hidden", hidden);
        SessionState.SetBool("pd.timeline.settings", !hidden);
        UpdateState();
    }

    void ToggleVisible(PixelLayer layer)
    {
        if(layer == null)
        {
            Refresh(true);
            return;
        }
        Undo.RecordObject(layer, "Layer Visibility");
        layer.visible = !layer.visible;
        layer.Apply();
        EditorUtility.SetDirty(layer);
        SceneView.RepaintAll();
        UpdateState();
    }

    void ToggleLock(PixelLayer layer)
    {
        if(layer == null)
        {
            Refresh(true);
            return;
        }
        Undo.RecordObject(layer, "Layer Lock");
        layer.locked = !layer.locked;
        EditorUtility.SetDirty(layer);
        UpdateState();
    }

    void ShowCorrectionMenu()
    {
        if(canvas == null) return;
        var menu = new GenericMenu();
        foreach(PixelCorrectionType type in System.Enum.GetValues(typeof(PixelCorrectionType)))
        {
            var t = type;
            menu.AddItem(new GUIContent(ObjectNames.NicifyVariableName(t.ToString())), false, () => NewCorrection(t));
        }
        menu.ShowAsContext();
    }

    void NewCorrection(PixelCorrectionType type)
    {
        if(canvas == null) return;
        var layer = PixelLayerOps.CreateCorrection(canvas, ActiveLayer(), type);
        Refresh(true);
        PixelCorrectionWindow.Open(layer);
    }

    void NewLayer()
    {
        if(canvas == null) return;
        PixelLayerOps.CreateLayer(canvas, ActiveLayer(), true);
        Refresh(true);
    }

    void WithLayer(System.Action<PixelLayer> action)
    {
        var layer = ActiveLayer();
        if(layer == null) return;
        action(layer);
        PixelLinkCache.Invalidate();
        Refresh(true);
    }

    void OnRowPointerDown(PointerDownEvent e, Row row)
    {
        if(e.button != 0 || InsideButton(e.target as VisualElement) || renaming == row.layer) return;
        SelectLayer(row.layer);
        if(e.clickCount == 2)
        {
            if(row.layer.IsCorrection) PixelCorrectionWindow.Open(row.layer);
            else BeginRename(row);
            e.StopPropagation();
            return;
        }
        dragLayer = row.layer;
        dragStart = e.position;
        dragging = false;
        row.left.CapturePointer(e.pointerId);
        e.StopPropagation();
    }

    void OnRowPointerMove(PointerMoveEvent e, Row row)
    {
        if(dragLayer != row.layer || !row.left.HasPointerCapture(e.pointerId)) return;
        if(!dragging && (new Vector2(e.position.x, e.position.y) - dragStart).sqrMagnitude < 25f) return;
        dragging = true;
        var local = leftContent.WorldToLocal(e.position);
        dropIndex = Mathf.Clamp(Mathf.RoundToInt(local.y / RowHeight), 0, layers.Count);
        dropLine.style.display = DisplayStyle.Flex;
        dropLine.style.top = dropIndex * RowHeight - 1f;
    }

    void OnRowPointerUp(PointerUpEvent e, Row row)
    {
        if(!row.left.HasPointerCapture(e.pointerId)) return;
        row.left.ReleasePointer(e.pointerId);
        dropLine.style.display = DisplayStyle.None;
        var moved = dragging && dragLayer == row.layer;
        dragging = false;
        dragLayer = null;
        if(moved) Reorder(row.layer, dropIndex);
    }

    static bool InsideButton(VisualElement element)
    {
        for(var e = element; e != null; e = e.parent)
            if(e is Button) return true;
        return false;
    }

    void Reorder(PixelLayer layer, int index)
    {
        var from = layers.IndexOf(layer);
        if(from < 0) return;
        if(index > from) index--;
        if(index == from) return;
        var order = new List<PixelLayer>(layers);
        order.RemoveAt(from);
        order.Insert(Mathf.Clamp(index, 0, order.Count), layer);
        Undo.RegisterChildrenOrderUndo(canvas.transform, "Reorder Pixel Layers");
        for(var i = 0; i < order.Count; i++) order[i].transform.SetSiblingIndex(i);
        PixelCanvasSync.Sync(canvas);
        EditorUtility.SetDirty(canvas);
        Refresh(true);
    }

    void BeginRename(Row row)
    {
        renaming = row.layer;
        var field = new TextField { value = row.layer.name };
        field.AddToClassList("pd-tl-rename");
        var index = row.left.IndexOf(row.name);
        row.name.style.display = DisplayStyle.None;
        row.left.Insert(index, field);
        var done = false;
        System.Action<bool> finish = commit =>
        {
            if(done) return;
            done = true;
            if(commit && row.layer != null && !string.IsNullOrEmpty(field.value) && field.value != row.layer.name)
            {
                Undo.RecordObject(row.layer.gameObject, "Rename Layer");
                row.layer.gameObject.name = field.value;
                row.name.text = field.value;
            }
            field.RemoveFromHierarchy();
            row.name.style.display = DisplayStyle.Flex;
            renaming = null;
        };
        field.RegisterCallback<KeyDownEvent>(e =>
        {
            if(e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) finish(true);
            else if(e.keyCode == KeyCode.Escape) finish(false);
            e.StopPropagation();
        });
        field.RegisterCallback<FocusOutEvent>(e => finish(true));
        field.schedule.Execute(() =>
        {
            field.Focus();
            field.SelectAll();
        });
    }

    void LayerMenu(ContextualMenuPopulateEvent e, PixelLayer layer)
    {
        SelectLayer(layer);
        var row = rows.Find(r => r.layer == layer);
        if(layer.IsCorrection) e.menu.AppendAction("Edit Correction...", a => PixelCorrectionWindow.Open(layer));
        e.menu.AppendAction("Rename", a => { if(row != null) BeginRename(row); });
        foreach(PixelCorrectionType type in System.Enum.GetValues(typeof(PixelCorrectionType)))
        {
            var t = type;
            e.menu.AppendAction("New Correction Layer/" + ObjectNames.NicifyVariableName(t.ToString()), a => NewCorrection(t));
        }
        e.menu.AppendSeparator();
        e.menu.AppendAction("Duplicate Linked", a => WithLayer(l => PixelLayerOps.DuplicateLayer(l, false)));
        e.menu.AppendAction("Duplicate Full Copy", a => WithLayer(l => PixelLayerOps.DuplicateLayer(l, true)));
        e.menu.AppendAction("Merge Down (" + PixelDrawerAssets.Settings.mergeDown + ")", a => WithLayer(l => PixelLayerOps.MergeDown(l)),
            PixelLayerOps.LayerBelow(layer) != null ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        e.menu.AppendAction(layer.clip ? "Release Clipping" : "Clip With Layer Below", a => WithLayer(l => PixelLayerOps.SetClip(l, !l.clip)));
        e.menu.AppendSeparator();
        var links = PixelLayerOps.LinkCount(layer);
        e.menu.AppendAction("Make Unique", a => WithLayer(l => PixelLayerOps.MakeUnique(l)),
            links > 1 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        e.menu.AppendAction("Select Linked", a =>
        {
            var linked = PixelLayerOps.LinkedLayers(layer);
            var objects = new Object[linked.Count];
            for(var i = 0; i < linked.Count; i++) objects[i] = linked[i].gameObject;
            Selection.objects = objects;
        }, links > 1 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        e.menu.AppendAction("Convert to Pixel Art Asset", a => WithLayer(l => PixelArtOps.ConvertLayer(l)),
            layer.art == null ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        e.menu.AppendAction("Hue / Saturation / Value... (" + PixelDrawerAssets.Settings.hueSaturation + ")", a => PixelAdjustWindow.Open(layer));
        e.menu.AppendAction("Trim Empty Borders", a => WithLayer(l =>
        {
            if(PixelCanvasEditing.Trim(l)) PixelCanvasEditing.SaveAll();
        }));
        e.menu.AppendSeparator();
        e.menu.AppendAction("Delete", a => WithLayer(PixelLayerOps.DeleteLayer));
        e.StopPropagation();
    }

    void FrameMenu(ContextualMenuPopulateEvent e, int frame)
    {
        GoTo(frame);
        var many = canvas != null && canvas.FrameCount > 1;
        e.menu.AppendAction("New Frame (copy)", a => FrameOp(() => PixelArtOps.AddFrame(canvas, true)));
        e.menu.AppendAction("New Empty Frame", a => FrameOp(() => PixelArtOps.AddFrame(canvas, false)));
        e.menu.AppendAction("New Linked Frame", a => FrameOp(() => PixelFrameOps.Add(canvas, PixelNewFrame.Linked)));
        var layer = ActiveLayer();
        if(layer != null && PixelFrameOps.IsChain(layer.art, new List<int> { frame }))
            e.menu.AppendAction("Take Out Of Chain", a => FrameOp(() => PixelFrameOps.Unlink(canvas, layer, new List<int> { frame })));
        e.menu.AppendSeparator();
        e.menu.AppendAction("Move Left", a => MoveFrames(-1),
            frame > 0 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        e.menu.AppendAction("Move Right", a => MoveFrames(1),
            canvas != null && frame < canvas.FrameCount - 1 ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        e.menu.AppendSeparator();
        var next = frame + 1;
        var free = canvas != null && next < canvas.FrameCount && (layer == null || PixelTweens.Find(layer.art, frame) == null || PixelTweens.Find(layer.art, frame).end == frame);
        e.menu.AppendAction("Create Smart Frames To The Next Frame", a => CreateSmart(frame, next), free ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        e.menu.AppendAction("Select All Frames", a => SelectAllFrames(), many ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        e.menu.AppendAction("Delete Frame", a => FrameOp(() => PixelArtOps.DeleteFrame(canvas)),
            many ? DropdownMenuAction.Status.Normal : DropdownMenuAction.Status.Disabled);
        e.StopPropagation();
    }

    void OnKeyDown(KeyDownEvent e)
    {
        if(canvas == null || PixelUI.IsTextInput(e.target as VisualElement)) return;
        var s = PixelDrawerAssets.Settings;
        if(PixelUI.HotkeyMatches(s.togglePlay, e)) TogglePlay();
        else if(PixelUI.HotkeyMatches(s.prevFrame, e) || PixelUI.HotkeyMatches(s.prevFrameArrow, e)) Step(-1);
        else if(PixelUI.HotkeyMatches(s.nextFrame, e) || PixelUI.HotkeyMatches(s.nextFrameArrow, e)) Step(1);
        else if(PixelUI.HotkeyMatches(s.newLayer, e)) NewLayer();
        else if(PixelUI.HotkeyMatches(s.mergeDown, e)) WithLayer(l => PixelLayerOps.MergeDown(l));
        else if(PixelUI.HotkeyMatches(s.newFrame, e)) FrameOp(() => PixelArtOps.AddFrame(canvas, true));
        else if(e.keyCode == KeyCode.F2)
        {
            var row = rows.Find(r => r.layer == ActiveLayer());
            if(row != null) BeginRename(row);
        }
        else return;
        e.StopPropagation();
    }
}
#endif
