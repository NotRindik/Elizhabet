#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

public class PixelTweenPanel : VisualElement
{
    const string OpenKey = "pd.timeline.smart";

    readonly Label title;
    readonly VisualElement create;
    readonly VisualElement edit;
    readonly IntegerField fromField;
    readonly IntegerField toField;
    readonly IntegerField newCountField;
    readonly Label scopeLabel;
    readonly IntegerField countField;
    readonly IntegerField timeField;
    readonly CurveField curveField;
    readonly EnumField pathField;
    readonly Toggle angleToggle;
    readonly FloatField angleField;
    readonly Toggle pivotToggle;
    readonly Vector2Field pivotField;
    readonly Button collapseButton;

    public Action CollapseChanged;

    PixelCanvas canvas;
    PixelLayer layer;
    PixelTween tween;
    string shownKey;
    IVisualElementScheduledItem pending;

    public PixelTweenPanel()
    {
        AddToClassList("pd-smart-panel");
        var content = new ScrollView(ScrollViewMode.Vertical);
        content.style.flexGrow = 1;
        Add(content);
        title = PixelUI.Label("", "pd-sub");
        content.Add(title);

        create = Line();
        fromField = Int("From", "First key frame");
        toField = Int("To", "Last key frame");
        newCountField = Int("Between", "How many smart frames to have between the keys. Missing frames are added to the timeline.");
        newCountField.value = 12;
        scopeLabel = PixelUI.Label("", "pd-smart-scope");
        create.Add(fromField);
        create.Add(toField);
        create.Add(newCountField);
        create.Add(PixelUI.TextButton("Create smart frames", "Build the frames between the two keys", Create));
        create.Add(scopeLabel);
        content.Add(create);

        edit = new VisualElement();
        countField = Int("Between", "Number of smart frames. The total time stays the same.");
        countField.RegisterValueChangedCallback(e => Run(() => PixelTweens.SetBetween(canvas, layer.art, tween, e.newValue)));
        timeField = Int("Total ms", "Time from the first key to the last one. Frame durations are shared by all layers.");
        timeField.RegisterValueChangedCallback(e => Run(() => PixelTweens.SetDuration(canvas, tween, Mathf.Max(10, e.newValue) / 1000f)));
        curveField = new CurveField("Curve") { tooltip = "Horizontal: time from the first key to the last. Vertical: progress of the movement." };
        curveField.RegisterValueChangedCallback(e =>
        {
            var curve = new AnimationCurve(e.newValue.keys);
            Later("curve", true, t => t.curve = curve);
        });
        pathField = new EnumField("Path", PixelTweenPath.Arc) { tooltip = "Arc: swings around the found pivot. Straight: the center moves in a line while the object turns." };
        pathField.RegisterValueChangedCallback(e =>
        {
            var path = (PixelTweenPath)e.newValue;
            Later("path", true, t => t.path = path);
        });
        angleToggle = new Toggle("Manual angle") { tooltip = "Set the turn yourself when it is guessed wrong. Degrees, positive is counter-clockwise." };
        angleField = new FloatField { isDelayed = true };
        pivotToggle = new Toggle("Manual pivot") { tooltip = "Set the point to turn around, in layer pixels." };
        pivotField = new Vector2Field();
        angleToggle.RegisterValueChangedCallback(e => SendOverrides());
        angleField.RegisterValueChangedCallback(e => SendOverrides());
        pivotToggle.RegisterValueChangedCallback(e => SendOverrides());
        pivotField.RegisterValueChangedCallback(e => SendOverrides());

        var numbers = Line();
        numbers.Add(countField);
        numbers.Add(timeField);
        numbers.Add(PixelUI.TextButton("Make normal", "Keep the pictures, but turn the smart frames into normal frames", () => Run(() => PixelTweens.Dissolve(canvas, layer.art, tween))));
        collapseButton = PixelUI.TextButton("Collapse", "Fold the smart frames into one block. Double-click on the timeline does the same.", ToggleCollapsed);
        numbers.Add(collapseButton);
        edit.Add(numbers);
        edit.Add(curveField);
        edit.Add(pathField);
        var angleLine = Line();
        angleLine.Add(angleToggle);
        angleLine.Add(angleField);
        edit.Add(angleLine);
        var pivotLine = Line();
        pivotLine.Add(pivotToggle);
        pivotLine.Add(pivotField);
        edit.Add(pivotLine);
        content.Add(edit);

        angleField.AddToClassList("pd-smart-value");
        pivotField.AddToClassList("pd-smart-value");
        IsOpen = UnityEditor.SessionState.GetBool(OpenKey, false);
    }

    public bool IsOpen
    {
        get { return !ClassListContains("pd-smart-panel--hidden"); }
        set
        {
            EnableInClassList("pd-smart-panel--hidden", !value);
            UnityEditor.SessionState.SetBool(OpenKey, value);
        }
    }

    public int NewCount
    {
        get { return Mathf.Max(1, newCountField.value); }
    }

    public void Show(PixelCanvas nextCanvas, PixelLayer nextLayer, List<int> selected)
    {
        if(!IsOpen || pending != null) return;
        canvas = nextCanvas;
        layer = nextLayer;
        var art = layer != null ? layer.art : null;
        tween = PixelTweens.Find(art, canvas.frame);
        var range = selected.Count > 1;
        if(range && tween != null && (selected[0] >= tween.end || selected[selected.Count - 1] <= tween.start || !tween.IsInner(canvas.frame))) tween = null;
        var key = canvas.GetInstanceID() + "|" + (layer != null ? layer.GetInstanceID() : 0) + "|" + canvas.smartFrames + "|" + canvas.FrameCount;
        if(tween == null) key += "|new|" + canvas.frame + "|" + selected[0] + "|" + selected[selected.Count - 1];
        else key += "|" + tween.start + "|" + tween.end + "|" + PixelTweens.Duration(canvas, tween) + "|" + tween.collapsed + "|" + Signature(tween);
        if(key == shownKey) return;
        shownKey = key;

        create.style.display = tween == null ? DisplayStyle.Flex : DisplayStyle.None;
        edit.style.display = tween != null ? DisplayStyle.Flex : DisplayStyle.None;
        if(tween == null)
        {
            title.text = "NEW SMART FRAMES";
            var from = Mathf.Max(0, Mathf.Min(canvas.frame, canvas.FrameCount - 2));
            fromField.SetValueWithoutNotify(range ? selected[0] + 1 : from + 1);
            toField.SetValueWithoutNotify(range ? selected[selected.Count - 1] + 1 : from + 2);
            scopeLabel.text = canvas.smartFrames == PixelCanvas.SmartFrameScope.Canvas ? "on all layers" : layer != null ? "on layer " + layer.name : "select a layer";
            return;
        }

        title.text = "SMART FRAMES " + (tween.start + 1) + " … " + (tween.end + 1) + (tween.wholeCanvas ? " · ALL LAYERS" : " · " + layer.name.ToUpperInvariant());
        countField.SetValueWithoutNotify(tween.Between);
        collapseButton.text = tween.collapsed ? "Expand" : "Collapse";
        timeField.SetValueWithoutNotify(Mathf.RoundToInt(PixelTweens.Duration(canvas, tween) * 1000f));
        curveField.SetValueWithoutNotify(tween.curve);
        pathField.SetValueWithoutNotify(tween.path);
        angleToggle.SetValueWithoutNotify(tween.overrideAngle);
        angleField.SetValueWithoutNotify(tween.angle);
        pivotToggle.SetValueWithoutNotify(tween.overridePivot);
        pivotField.SetValueWithoutNotify(tween.pivot);
        angleField.SetEnabled(tween.overrideAngle);
        pivotField.SetEnabled(tween.overridePivot);
    }

    static int Signature(PixelTween tween)
    {
        var hash = (tween.curve != null ? tween.curve.GetHashCode() : 0) * 31 + (int)tween.path;
        hash = hash * 31 + (tween.overrideAngle ? tween.angle.GetHashCode() + 1 : 0);
        return hash * 31 + (tween.overridePivot ? tween.pivot.GetHashCode() + 1 : 0);
    }

    void ToggleCollapsed()
    {
        if(canvas == null || tween == null) return;
        PixelTweens.SetCollapsed(PixelArtOps.Arts(canvas), tween.start, tween.end, !tween.collapsed);
        CollapseChanged?.Invoke();
    }

    void SendOverrides()
    {
        var useAngle = angleToggle.value;
        var angle = angleField.value;
        var usePivot = pivotToggle.value;
        var pivot = pivotField.value;
        angleField.SetEnabled(useAngle);
        pivotField.SetEnabled(usePivot);
        Later("overrides", false, t =>
        {
            t.overrideAngle = useAngle;
            t.angle = angle;
            t.overridePivot = usePivot;
            t.pivot = pivot;
        });
    }

    void Create()
    {
        if(canvas == null) return;
        if(layer == null)
        {
            UnityEditor.EditorUtility.DisplayDialog("Smart Frames", "Select the layer with the key frames first.", "OK");
            return;
        }
        if(PixelTweens.Create(canvas, layer, fromField.value - 1, toField.value - 1, newCountField.value))
            PixelArtOps.SetCanvasFrame(canvas, fromField.value - 1, true);
        shownKey = null;
    }

    void Run(Action action)
    {
        if(canvas == null || layer == null || layer.art == null || tween == null) return;
        action();
        shownKey = null;
    }

    readonly Dictionary<string, Action> queued = new Dictionary<string, Action>();

    void Later(string kind, bool shared, Action<PixelTween> change)
    {
        if(canvas == null || layer == null || layer.art == null || tween == null) return;
        var targetCanvas = canvas;
        var art = layer.art;
        var target = tween;
        queued[kind] = () =>
        {
            if(targetCanvas != null && art != null) PixelTweens.Change(targetCanvas, art, target, shared, change);
        };
        pending?.Pause();
        pending = schedule.Execute(() =>
        {
            var actions = new List<Action>(queued.Values);
            queued.Clear();
            pending = null;
            for(var i = 0; i < actions.Count; i++) actions[i]();
        });
        pending.ExecuteLater(200);
    }

    static VisualElement Line()
    {
        var line = PixelUI.Row();
        line.style.flexWrap = Wrap.Wrap;
        return line;
    }

    static IntegerField Int(string label, string tooltip)
    {
        var field = new IntegerField(label) { tooltip = tooltip, isDelayed = true };
        field.AddToClassList("pd-smart-int");
        return field;
    }
}
#endif
