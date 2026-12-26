using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

public class RoomGallery : VisualElement
{
    private readonly List<(VisualElement element, Func<bool> on)> _states = new();
    private readonly HashSet<Object> _settings = new();
    private string _search = "";
    private bool _naming;

    public string Search
    {
        get => _search;
        set
        {
            _search = value ?? "";
            Rebuild();
        }
    }

    public void UpdateState()
    {
        foreach (var (element, on) in _states) PixelUI.SetOn(element, (RoomPaint.Mixing || RoomPaint.Active && RoomPaint.Mode == RoomMode.Brush) && on());
    }

    public void Rebuild()
    {
        Clear();
        _states.Clear();
        switch (RoomPaint.Tab)
        {
            case RoomTab.Walls:
                BuildDecals();
                break;
            case RoomTab.Cables:
                BuildCables();
                break;
            case RoomTab.Edges:
                BuildEdges();
                break;
            case RoomTab.Layers:
                Add(new RoomLayers());
                break;
            default:
                BuildProps();
                break;
        }
        UpdateState();
    }

    private void BuildProps()
    {
        if (RoomPaint.Tab == RoomTab.Lights && _search.Length == 0)
        {
            var beam = PixelUI.TextButton("Луч из окна", "Тяни мышкой от окна или лампы туда, куда светит", RoomPaint.PickBeam);
            _states.Add((beam, () => RoomPaint.Beam));
            Add(PixelUI.Row(beam));
        }

        if (RoomPaint.Tab == RoomTab.Effects && _search.Length == 0)
        {
            Button live = null;
            live = PixelUI.TextButton("Оживить частицы", "Показывать движение всех частиц комнаты прямо в редакторе", () =>
            {
                RoomParticles.Live = !RoomParticles.Live;
                PixelUI.SetOn(live, RoomParticles.Live);
            });
            PixelUI.SetOn(live, RoomParticles.Live);
            Add(PixelUI.Row(live));
        }

        var recent = RoomPaint.Recent.Where(item => item.set && item.set.tab == RoomPaint.PropTab && item.set.entries.Contains(item.entry)).ToList();
        if (recent.Count > 0 && _search.Length == 0)
        {
            PixelUI.Section(this, "room.recent", "Недавние", true, out var body);
            var grid = Grid();
            var picks = recent.Select(item => new RoomPick { set = item.set, entry = item.entry }).ToList();
            foreach (var pick in picks) grid.Add(PropThumb(picks, pick, false));
            body.Add(grid);
        }

        foreach (var set in RoomPaint.PropSets.Where(s => s && s.tab == RoomPaint.PropTab))
        {
            var entries = set.entries.Where(entry => Matches(set.Label, RoomArt.Name(entry))).ToList();
            if (entries.Count == 0 && _search.Length > 0) continue;
            bool scatters = set.entries.Count > 0 && set.entries.All(RoomArt.HasSize);
            var body = SetSection(set, set.Label, scatters ? () => RoomPaint.Pick(set, null) : null, () => RoomPaint.Set == set && RoomPaint.Scatter && !RoomPaint.Mixing, () => RoomArt.Drop(set), true);
            var grid = Grid();
            var picks = entries.Select(entry => new RoomPick { set = set, entry = entry }).ToList();
            foreach (var pick in picks) grid.Add(PropThumb(picks, pick, true));
            body.Insert(0, grid);
            if (set.entries.Count == 0) body.Insert(0, PixelUI.Label("Перетащи сюда спрайты или префабы из Project", "pd-hint"));
        }
        BuildNewSet();
    }

    private VisualElement PropThumb(List<RoomPick> group, RoomPick pick, bool menu)
    {
        var set = pick.set;
        var entry = pick.entry;
        var thumb = RoomArt.Thumb(entry, RoomArt.Name(entry) + "\nКлик — поставить именно этот предмет\nCtrl или Shift — собрать свою россыпь");
        Picked(thumb, group, pick, () => RoomPaint.Pick(set, entry));
        _states.Add((thumb, () => RoomPaint.Entry == entry || RoomPaint.Mixed(pick)));
        if (!menu) return thumb;
        thumb.AddManipulator(new ContextualMenuManipulator(e =>
        {
            e.menu.AppendAction("Показать в Project", _ => EditorGUIUtility.PingObject(entry.prefab ? entry.prefab : entry.sprite));
            e.menu.AppendSeparator();
            e.menu.AppendAction("В россыпи/Редко", _ => Weight(set, entry, 0.3f), Check(entry.weight, 0.3f));
            e.menu.AppendAction("В россыпи/Обычно", _ => Weight(set, entry, 1f), Check(entry.weight, 1f));
            e.menu.AppendAction("В россыпи/Часто", _ => Weight(set, entry, 3f), Check(entry.weight, 3f));
            e.menu.AppendAction("В россыпи/Никогда", _ => Weight(set, entry, 0f), Check(entry.weight, 0f));
            e.menu.AppendSeparator();
            e.menu.AppendAction("Убрать из набора", _ =>
            {
                Undo.RecordObject(set, "Remove Art");
                set.entries.Remove(entry);
                RoomArt.Save(set);
                Rebuild();
            });
        }));
        return thumb;
    }

    private static DropdownMenuAction.Status Check(float weight, float value)
    {
        return Mathf.Approximately(weight, value) ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal;
    }

    private static void Weight(PropSet set, PropEntry entry, float value)
    {
        Undo.RecordObject(set, "Change Weight");
        entry.weight = value;
        RoomArt.Save(set);
    }

    private void BuildDecals()
    {
        Add(PixelUI.Label("Рисунки ложатся поверх готовой стены: выбери картинку и кликни по стене в сцене", "pd-hint"));
        var row = PixelUI.Row(PixelUI.Label("Рисовать на", "pd-label"));
        row.style.flexWrap = Wrap.Wrap;
        var auto = PixelUI.TextButton("Что под курсором", "Рисунок ляжет на ту стену, которую видно под курсором", () => RoomPaint.Target(null));
        row.Add(auto);
        var buttons = new List<(Button button, Tilemap wall)> { (auto, null) };
        foreach (var wall in RoomScene.WallMaps)
        {
            var target = wall;
            var button = PixelUI.TextButton(wall.name, "Рисовать только на этой стене", () => RoomPaint.Target(target));
            buttons.Add((button, target));
            row.Add(button);
        }
        Action refresh = () =>
        {
            foreach (var (button, wall) in buttons) PixelUI.SetOn(button, RoomPaint.WallTarget == wall);
        };
        refresh();
        row.RegisterCallback<AttachToPanelEvent>(_ => RoomPaint.Changed += refresh);
        row.RegisterCallback<DetachFromPanelEvent>(_ => RoomPaint.Changed -= refresh);
        Add(row);

        foreach (var set in RoomPaint.DecalSets.Where(s => s))
        {
            var sprites = set.sprites.Where(sprite => sprite && Matches(set.Label, sprite.name)).ToList();
            if (sprites.Count == 0 && _search.Length > 0) continue;
            var body = SetSection(set, set.Label, () => RoomPaint.Pick(set, (Sprite)null), () => RoomPaint.Decals == set && !RoomPaint.DecalSprite && !RoomPaint.Mixing, () => RoomArt.Drop(set), false);
            var grid = Grid();
            var picks = sprites.Select(sprite => new RoomPick { decals = set, sprite = sprite }).ToList();
            foreach (var pick in picks) grid.Add(DecalThumb(picks, pick));
            body.Insert(0, grid);
            if (set.sprites.Length == 0) body.Insert(0, PixelUI.Label("Перетащи сюда спрайты из Project", "pd-hint"));
        }
        BuildNewSet();
    }

    private VisualElement DecalThumb(List<RoomPick> group, RoomPick pick)
    {
        var set = pick.decals;
        var sprite = pick.sprite;
        var thumb = RoomArt.Thumb(sprite, sprite.name, sprite.name + "\nКлик — ставить именно этот рисунок\nCtrl или Shift — собрать свою россыпь");
        Picked(thumb, group, pick, () => RoomPaint.Pick(set, sprite));
        _states.Add((thumb, () => RoomPaint.Decals == set && RoomPaint.DecalSprite == sprite || RoomPaint.Mixed(pick)));
        thumb.AddManipulator(new ContextualMenuManipulator(e =>
        {
            e.menu.AppendAction("Показать в Project", _ => EditorGUIUtility.PingObject(sprite));
            e.menu.AppendAction("Убрать из набора", _ =>
            {
                Undo.RecordObject(set, "Remove Art");
                set.sprites = set.sprites.Where(s => s != sprite).ToArray();
                RoomArt.Save(set);
                Rebuild();
            });
        }));
        return thumb;
    }

    private void BuildCables()
    {
        foreach (var set in RoomPaint.CableSets)
        {
            var header = PixelUI.Section(this, "room.cable." + set.name, "Провода", true, out var body);
            AcceptDrop(header.parent, false, () => RoomArt.Drop(set));
            var grid = Grid();
            for (int i = 0; i < set.kinds.Count; i++)
            {
                int kind = i;
                var data = set.kinds[i];
                if (!data.prefab || !Matches("Провода", data.label)) continue;
                var thumb = RoomArt.Thumb(RoomArt.Face(data.prefab.gameObject), data.label, data.label);
                Clicked(thumb, () => RoomPaint.Pick(set, kind));
                _states.Add((thumb, () => RoomPaint.Cables == set && RoomPaint.CableKind == kind));
                thumb.AddManipulator(new ContextualMenuManipulator(e =>
                {
                    e.menu.AppendAction("Показать в Project", _ => EditorGUIUtility.PingObject(data.prefab));
                    e.menu.AppendAction("Убрать из набора", _ =>
                    {
                        Undo.RecordObject(set, "Remove Cable");
                        set.kinds.Remove(data);
                        RoomArt.Save(set);
                        Rebuild();
                    });
                }));
                grid.Add(thumb);
            }
            body.Add(grid);
            body.Add(PixelUI.Label("Свой провод: перетащи сюда спрайт одного звена, нарисованного вертикально", "pd-hint"));
        }
    }

    private void BuildEdges()
    {
        var dressers = RoomScene.Dressers;
        Add(PixelUI.Label("Трава, проволока и рваный край вдоль тайлов", "pd-hint"));
        var sets = AssetDatabase.FindAssets("t:EdgeSet").Select(g => AssetDatabase.LoadAssetAtPath<EdgeSet>(AssetDatabase.GUIDToAssetPath(g))).Where(s => s).ToList();
        foreach (var dresser in dressers)
        {
            var target = dresser;
            var pick = PixelUI.TextButton(dresser.name, "Рисовать края этого тайлмапа", () =>
            {
                RoomPaint.Dresser = target;
                RoomPaint.Activate(RoomMode.Brush);
            });
            _states.Add((pick, () => RoomPaintTool.ActiveDresser() == target));
            var serialized = new SerializedObject(dresser);
            var set = serialized.FindProperty("set");
            var current = set.objectReferenceValue as EdgeSet;
            var choice = new PopupField<EdgeSet>(sets, current && sets.Contains(current) ? current : null, SetName, SetName) { tooltip = "Какой набор краёв растёт" };
            choice.RegisterValueChangedCallback(e =>
            {
                serialized.Update();
                set.objectReferenceValue = e.newValue;
                serialized.ApplyModifiedProperties();
                target.MarkDirty();
            });
            var again = PixelUI.TextButton("Другой вариант", "Рассадить по-новому", () =>
            {
                serialized.Update();
                serialized.FindProperty("seed").intValue = UnityEngine.Random.Range(1, 10000);
                serialized.ApplyModifiedProperties();
                target.MarkDirty();
            });
            Add(PixelUI.Row(pick, choice, again));
        }

        var free = RoomScene.Maps().Where(map => !map.GetComponent<EdgeDresser>() && map.GetUsedTilesCount() > 0).ToList();
        if (free.Count == 0) return;
        Add(PixelUI.TextButton("Добавить края тайлмапу…", "Выбрать тайлмап, по краю которого пойдут трава или рваный металл", () =>
        {
            var menu = new GenericMenu();
            foreach (var map in free)
                menu.AddItem(new GUIContent(map.name.Replace('/', '-')), false, () =>
                {
                    var added = Undo.AddComponent<EdgeDresser>(map.gameObject);
                    var fields = new SerializedObject(added);
                    fields.FindProperty("set").objectReferenceValue = sets.FirstOrDefault();
                    fields.FindProperty("baseStrength").floatValue = 0f;
                    fields.ApplyModifiedPropertiesWithoutUndo();
                    added.MarkDirty();
                    RoomPaint.Dresser = added;
                    RoomPaint.Activate(RoomMode.Brush);
                    EditorApplication.delayCall += Rebuild;
                });
            menu.ShowAsContext();
        }));
    }

    private static string SetName(EdgeSet set) => set ? set.name : "—";

    private VisualElement SetSection(Object asset, string title, Action scatter, Func<bool> on, Action drop, bool prefabs)
    {
        string key = "room.set." + AssetDatabase.GetAssetPath(asset);
        var header = PixelUI.Section(this, key, title, true, out var body);
        if (scatter != null)
        {
            var brush = PixelUI.TextButton("Россыпь", "Рисовать всем набором сразу: предметы выбираются случайно и сами встают на место", scatter);
            brush.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            _states.Add((brush, on));
            header.Add(brush);
        }
        var gear = PixelUI.IconButton("gear", "Настройки набора: куда встаёт, отступы, оттенки, порядок", () =>
        {
            bool closed = header.parent.ClassListContains("pd-section--closed");
            if (closed) SessionState.SetBool("pd.section." + key, true);
            if (closed || !_settings.Remove(asset)) _settings.Add(asset);
            Rebuild();
        });
        gear.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
        header.Add(gear);
        header.AddManipulator(new ContextualMenuManipulator(e => e.menu.AppendAction("Удалить набор…", _ => RemoveSet(asset, title))));
        if (_settings.Contains(asset)) body.Add(Settings(asset, title));

        AcceptDrop(header.parent, prefabs, drop);
        return body;
    }

    private VisualElement Settings(Object asset, string title)
    {
        var box = new VisualElement();
        var serialized = new SerializedObject(asset);
        var property = serialized.GetIterator();
        for (bool enter = true; property.NextVisible(enter); enter = false)
            if (property.name is not ("m_Script" or "sprites"))
                box.Add(new PropertyField(property.Copy(), FieldName(property.name)) { tooltip = property.tooltip });
        box.Bind(serialized);
        box.Add(PixelUI.Row(PixelUI.TextButton("Удалить набор…", "Убрать набор из окна. Картинки и то, что уже стоит в сценах, останутся", () => RemoveSet(asset, title))));
        return box;
    }

    private static string FieldName(string field) => field switch
    {
        "label" => "Название",
        "tab" => "Вкладка",
        "surface" => "Куда встаёт",
        "anchor" => "Куда ложится",
        "entries" => "Предметы",
        "gap" => "Отступ, пиксели",
        "sink" => "Утопить, пиксели",
        "shift" => "Сдвиг от края",
        "flip" => "Отражать",
        "flipX" => "Отражать по X",
        "flipY" => "Отражать по Y",
        "scale" => "Размер",
        "tint" => "Оттенки",
        "orders" => "Порядок",
        "material" => "Материал",
        _ => ObjectNames.NicifyVariableName(field)
    };

    private void RemoveSet(Object asset, string title)
    {
        if (!asset || !EditorUtility.DisplayDialog("Удалить набор «" + title + "»?", "Картинки, префабы и всё, что уже стоит в сценах, останутся. Файл набора уйдёт в корзину Windows.", "Удалить", "Отмена")) return;
        if (!RoomArt.Remove(asset)) return;
        _settings.Remove(asset);
    }

    private void AcceptDrop(VisualElement section, bool prefabs, Action drop)
    {
        section.RegisterCallback<DragEnterEvent>(_ => section.EnableInClassList("rp-set--drop", RoomArt.CanDrop(prefabs)));
        section.RegisterCallback<DragLeaveEvent>(_ => section.RemoveFromClassList("rp-set--drop"));
        section.RegisterCallback<DragUpdatedEvent>(e =>
        {
            if (!RoomArt.CanDrop(prefabs)) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            e.StopPropagation();
        });
        section.RegisterCallback<DragPerformEvent>(e =>
        {
            if (!RoomArt.CanDrop(prefabs)) return;
            DragAndDrop.AcceptDrag();
            drop();
            e.StopPropagation();
            schedule.Execute(Rebuild);
        });
    }

    private void BuildNewSet()
    {
        if (!_naming)
        {
            Add(PixelUI.TextButton("+ Новый набор", "Завести свою группу картинок", () =>
            {
                _naming = true;
                Rebuild();
            }));
            return;
        }
        var field = new TextField { value = "Мой набор" };
        field.style.flexGrow = 1;
        var row = PixelUI.Row(field, PixelUI.TextButton("Создать", "", () =>
        {
            _naming = false;
            var asset = RoomArt.Create(field.value);
            if (asset) _settings.Add(asset);
            Rebuild();
        }), PixelUI.TextButton("Отмена", "", () =>
        {
            _naming = false;
            Rebuild();
        }));
        Add(row);
        field.schedule.Execute(() => field.Focus());
    }

    private bool Matches(string group, string name)
    {
        return _search.Length == 0 || group.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static VisualElement Grid()
    {
        var grid = new VisualElement();
        grid.AddToClassList("rp-grid");
        return grid;
    }

    private static void Picked(VisualElement element, List<RoomPick> group, RoomPick pick, Action single)
    {
        element.RegisterCallback<PointerDownEvent>(e =>
        {
            if (e.button != 0) return;
            if (e.shiftKey) RoomPaint.Extend(group, pick);
            else if (RoomPaint.Mixing || e.ctrlKey || e.commandKey) RoomPaint.Toggle(pick);
            else single();
            e.StopPropagation();
        });
    }

    private static void Clicked(VisualElement element, Action action)
    {
        element.RegisterCallback<PointerDownEvent>(e =>
        {
            if (e.button != 0) return;
            action();
            e.StopPropagation();
        });
    }
}
