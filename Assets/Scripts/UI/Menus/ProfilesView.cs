using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

public class ProfilesView
{
    private readonly VisualElement _slots;
    private readonly int _slotCount;
    private readonly Action<int> _onStart;
    private readonly List<Texture2D> _textures = new();
    private readonly List<Button> _slotButtons = new();
    private int _armedDelete = -1;

    public ProfilesView(VisualElement slots, VisualElement list, int slotCount, Action<int> onStart, Action onBack)
    {
        _slots = slots;
        _slotCount = slotCount;
        _onStart = onStart;
        list.Add(MenuWidgets.MenuButton("Back", onBack));
    }

    public void Open()
    {
        Build();
        if (_slotButtons.Count > 0)
            _slotButtons[0].Focus();
    }

    public void Dispose()
    {
        foreach (var t in _textures)
            if (t)
                UnityEngine.Object.Destroy(t);
        _textures.Clear();
    }

    private void Build()
    {
        Dispose();
        _slots.Clear();
        _slotButtons.Clear();
        _armedDelete = -1;

        var manifest = SaveManager.Instance.GetModule<SaveManifest>();
        for (int i = 0; i < _slotCount; i++)
        {
            manifest.TryGetData(SaveManager.Instance.GetSlotPath(i), out var data);
            _slots.Add(BuildSlot(i, data));
        }
    }

    private VisualElement BuildSlot(int index, SaveManifestData data)
    {
        bool empty = data.Equals(default(SaveManifestData));

        var column = new VisualElement();

        var slot = new Button(() => _onStart(index)) { text = string.Empty };
        slot.AddToClassList("slot");
        _slotButtons.Add(slot);

        var shade = new VisualElement { pickingMode = PickingMode.Ignore };
        shade.AddToClassList("slot__shade");
        if (empty)
        {
            var label = new Label("New Game") { pickingMode = PickingMode.Ignore };
            label.AddToClassList("slot__empty");
            shade.Add(label);
        }
        slot.Add(shade);

        var info = new VisualElement { pickingMode = PickingMode.Ignore };
        info.AddToClassList("slot__info");
        var number = new Label($"{index + 1}.") { pickingMode = PickingMode.Ignore };
        number.AddToClassList("slot__number");
        info.Add(number);
        if (!empty)
        {
            var details = new Label($"{FormatTime(data.currPlaySec)}\n{data.dateTime:yyyy-MM-dd HH:mm}\n{data.sceneName}") { pickingMode = PickingMode.Ignore };
            details.AddToClassList("slot__details");
            info.Add(details);
            var tex = LoadScreenshot(index, data);
            if (tex)
                slot.style.backgroundImage = new StyleBackground(tex);
        }
        slot.Add(info);
        column.Add(slot);

        var actions = new VisualElement();
        actions.AddToClassList("slot-actions");
        if (!empty)
        {
            Button delete = null;
            delete = MenuWidgets.SmallButton("Delete", () =>
            {
                if (_armedDelete != index)
                {
                    _armedDelete = index;
                    delete.text = "Sure?";
                    return;
                }
                SaveManager.Instance.Reset(index);
                Build();
                _slotButtons[index].Focus();
            }, "icon-button--danger");
            delete.RegisterCallback<FocusOutEvent>(_ =>
            {
                if (_armedDelete == index)
                    _armedDelete = -1;
                delete.text = "Delete";
            });
            actions.Add(delete);
        }
        column.Add(actions);
        return column;
    }

    private Texture2D LoadScreenshot(int index, SaveManifestData data)
    {
        if (string.IsNullOrEmpty(data.screenshotName))
            return null;
        string path = $"{SaveManager.Instance.GetSlotRoot(index)}{data.screenshotName}";
        if (!File.Exists(path))
            return null;
        var tex = new Texture2D(2, 2) { filterMode = FilterMode.Point };
        if (!tex.LoadImage(File.ReadAllBytes(path)))
        {
            UnityEngine.Object.Destroy(tex);
            return null;
        }
        _textures.Add(tex);
        return tex;
    }

    private static string FormatTime(float seconds)
    {
        int h = (int)(seconds / 3600);
        int m = (int)(seconds % 3600 / 60);
        return $"{h}h {m:D2}m";
    }
}
