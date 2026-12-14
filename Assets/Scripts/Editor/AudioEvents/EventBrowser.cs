using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace AudioEvents
{
    public sealed class EventBrowser : VisualElement
    {
        private sealed class Item
        {
            public string name;
            public string path;
            public EventSound sound;
        }

        private readonly AudioEventsWindow _w;
        private readonly TreeView _tree;
        private readonly ToolbarSearchField _search;
        private readonly VisualElement _meta;
        private readonly Dictionary<EventSound, int> _ids = new();
        private readonly List<EventSound> _all = new();
        private string _root = "Assets";
        private EventSound _renaming;
        private Vector2 _dragStart;
        private EventSound _dragCandidate;

        public EventBrowser(AudioEventsWindow w)
        {
            _w = w;
            AddToClassList("ae-left");
            var tabs = new VisualElement();
            tabs.AddToClassList("ae-left-tabs");
            tabs.Add(UI.Lbl("Events", "ae-left-tab", "ae-left-tab-on"));
            Add(tabs);
            _search = new ToolbarSearchField();
            _search.AddToClassList("ae-search");
            _search.RegisterValueChangedCallback(_ => Rebuild());
            Add(_search);

            _tree = new TreeView();
            _tree.AddToClassList("ae-tree");
            _tree.fixedItemHeight = 22;
            _tree.selectionType = SelectionType.Single;
            _tree.makeItem = () =>
            {
                var row = new VisualElement();
                row.AddToClassList("ae-tree-item");
                row.Add(new Label { name = "icon" });
                row.Add(new Label { name = "name" });
                row.Add(new Label { name = "tag" });
                row.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (row.userData is not Item it)
                        return;
                    if (it.sound != null)
                    {
                        _dragCandidate = it.sound;
                        _dragStart = e.position;
                    }
                    if (e.button == 1)
                    {
                        ItemMenu(it);
                        e.StopPropagation();
                    }
                });
                row.RegisterCallback<PointerMoveEvent>(e =>
                {
                    if (_dragCandidate == null || (e.pressedButtons & 1) == 0 || ((Vector2)e.position - _dragStart).sqrMagnitude < 64f)
                        return;
                    DragAndDrop.PrepareStartDrag();
                    DragAndDrop.objectReferences = new Object[] { _dragCandidate };
                    DragAndDrop.StartDrag(_dragCandidate.name);
                    _dragCandidate = null;
                });
                row.RegisterCallback<PointerUpEvent>(_ => _dragCandidate = null);
                return row;
            };
            _tree.bindItem = (e, i) =>
            {
                var item = _tree.GetItemDataForIndex<Item>(i);
                e.userData = item;
                bool folder = item.sound == null;
                e.Q<Label>("icon").text = folder ? "▣" : "♪";
                e.Q<Label>("icon").EnableInClassList("ae-tree-folder", folder);
                var label = e.Q<Label>("name");
                label.text = item.name;
                label.EnableInClassList("ae-list-legacy", item.sound != null && !item.sound.IsModern);
                e.Q<Label>("tag").text = item.sound != null && !item.sound.IsModern ? "пусто" : item.sound != null && item.sound.tags != null && item.sound.tags.Count > 0 ? "#" + item.sound.tags[0] : "";
            };
            _tree.selectionChanged += sel =>
            {
                var it = sel.OfType<Item>().FirstOrDefault();
                if (it?.sound != null && it.sound != _w.Sound)
                    _w.SetSound(it.sound);
            };
            Add(_tree);
            _tree.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 1)
                    return;
                var menu = new GenericMenu();
                AddCreateItems(menu, _root);
                menu.ShowAsContext();
            });

            _meta = new VisualElement();
            _meta.AddToClassList("ae-meta");
            Add(_meta);

            var buttons = UI.Row(UI.Btn("New Event", () => NewEvent(SelectedFolder()), "ae-small-btn"), UI.Btn("New Folder", NewFolder, "ae-small-btn"));
            buttons.AddToClassList("ae-left-buttons");
            Add(buttons);
        }

        public void Refresh()
        {
            _all.Clear();
            _all.AddRange(AssetDatabase.FindAssets("t:EventSound").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<EventSound>).Where(s => s != null));
            var paths = _all.Select(s => Path.GetDirectoryName(AssetDatabase.GetAssetPath(s))?.Replace('\\', '/')).Where(p => p != null).ToList();
            _root = paths.Count == 0 ? "Assets" : CommonRoot(paths);
            Rebuild();
        }

        private static string CommonRoot(List<string> paths)
        {
            var parts = paths[0].Split('/');
            int len = parts.Length;
            foreach (var p in paths.Skip(1))
            {
                var q = p.Split('/');
                int i = 0;
                while (i < len && i < q.Length && q[i] == parts[i])
                    i++;
                len = i;
            }
            return string.Join("/", parts.Take(Mathf.Max(1, len)));
        }

        private void Rebuild()
        {
            _ids.Clear();
            int id = 1;
            string filter = _search.value?.ToLower() ?? "";
            var roots = new List<TreeViewItemData<Item>>();
            if (!string.IsNullOrEmpty(filter))
            {
                foreach (var s in _all.Where(s => s.name.ToLower().Contains(filter) || s.tags != null && s.tags.Any(t => t.ToLower().Contains(filter))).OrderBy(s => s.name))
                {
                    _ids[s] = id;
                    roots.Add(new TreeViewItemData<Item>(id++, new Item { name = s.name, path = AssetDatabase.GetAssetPath(s), sound = s }));
                }
            }
            else
                roots = Children(_root, ref id);
            _tree.SetRootItems(roots);
            _tree.Rebuild();
            if (string.IsNullOrEmpty(filter))
                _tree.ExpandAll();
            SyncSelection();
        }

        private List<TreeViewItemData<Item>> Children(string folder, ref int id)
        {
            var result = new List<TreeViewItemData<Item>>();
            foreach (var sub in AssetDatabase.GetSubFolders(folder).OrderBy(x => x))
            {
                var kids = Children(sub, ref id);
                result.Add(new TreeViewItemData<Item>(id++, new Item { name = Path.GetFileName(sub), path = sub }, kids));
            }
            foreach (var s in _all.Where(s => Path.GetDirectoryName(AssetDatabase.GetAssetPath(s))?.Replace('\\', '/') == folder).OrderBy(s => s.name))
            {
                _ids[s] = id;
                result.Add(new TreeViewItemData<Item>(id++, new Item { name = s.name, path = AssetDatabase.GetAssetPath(s), sound = s }));
            }
            return result;
        }

        public void SyncSelection()
        {
            if (_w.Sound != null && _ids.TryGetValue(_w.Sound, out var id))
            {
                _tree.SetSelectionByIdWithoutNotify(new[] { id });
                _tree.ScrollToItemById(id);
            }
            RefreshMeta();
        }

        public void RefreshMeta()
        {
            _meta.Clear();
            var sound = _w.Sound;
            if (sound == null || _w.SO == null)
                return;
            _meta.Add(UI.Lbl(AssetDatabase.GetAssetPath(sound).Replace(_root + "/", ""), "ae-meta-path"));
            _meta.Add(UI.Lbl("Tags", "ae-meta-head"));
            var tags = new TextField { value = string.Join(", ", sound.tags ?? new List<string>()) };
            tags.tooltip = "Через запятую. Поиск слева ищет и по тегам.";
            tags.RegisterCallback<FocusOutEvent>(_ =>
            {
                Undo.RecordObject(sound, "Tags");
                sound.tags = tags.value.Split(',').Select(t => t.Trim()).Where(t => t.Length > 0).Distinct().ToList();
                EditorUtility.SetDirty(sound);
                _tree.RefreshItems();
            });
            _meta.Add(tags);
            _meta.Add(UI.Lbl("Notes", "ae-meta-head"));
            var notes = new TextField { multiline = true, bindingPath = "notes" };
            notes.AddToClassList("ae-notes");
            _meta.Add(notes);
            _meta.Bind(_w.SO);
        }

        private string SelectedFolder()
        {
            var it = _tree.selectedItem as Item;
            if (it == null)
                return _w.Sound != null ? Path.GetDirectoryName(AssetDatabase.GetAssetPath(_w.Sound))?.Replace('\\', '/') : _root;
            return it.sound == null ? it.path : Path.GetDirectoryName(it.path)?.Replace('\\', '/');
        }

        private void NewFolder() => NewFolder(SelectedFolder());

        private void NewFolder(string parent)
        {
            if (string.IsNullOrEmpty(parent) || !AssetDatabase.IsValidFolder(parent))
                parent = _root;
            string name = EditorInputName("New Folder", "Имя папки");
            if (string.IsNullOrWhiteSpace(name))
                return;
            AssetDatabase.CreateFolder(parent, name.Trim());
            AssetDatabase.SaveAssets();
            Refresh();
        }

        private void AddCreateItems(GenericMenu menu, string folder)
        {
            menu.AddItem(new GUIContent("New Event"), false, () => NewEvent(folder));
            menu.AddItem(new GUIContent("New Folder"), false, () => NewFolder(folder));
        }

        private void NewEvent(string folder)
        {
            _w.CreateEvent(folder);
            if (_w.Sound != null)
                BeginRename(_w.Sound);
        }

        private void RenameFolder(string path)
        {
            string name = EditorInputName(System.IO.Path.GetFileName(path), "Имя папки");
            if (string.IsNullOrWhiteSpace(name) || name == System.IO.Path.GetFileName(path))
                return;
            string error = AssetDatabase.RenameAsset(path, name.Trim());
            if (!string.IsNullOrEmpty(error))
                EditorUtility.DisplayDialog("Папка", error, "Ок");
            Refresh();
        }

        private void Delete(Item it)
        {
            bool folder = it.sound == null;
            string what = folder ? $"папку «{it.name}» со всем содержимым" : $"событие «{it.name}»";
            if (!EditorUtility.DisplayDialog("Удалить", $"Удалить {what}? Уйдёт в корзину системы.", "Удалить", "Отмена"))
                return;
            if (it.sound != null && it.sound == _w.Sound)
                _w.SetSound(null);
            AssetDatabase.MoveAssetToTrash(it.path);
            Refresh();
        }

        public void BeginRename(EventSound sound)
        {
            _renaming = sound;
            string name = EditorInputName(sound.name, "Имя события");
            if (string.IsNullOrEmpty(name) || name == sound.name)
                return;
            AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(sound), name);
            AssetDatabase.SaveAssets();
            Refresh();
        }

        private string EditorInputName(string current, string title)
        {
            var popup = ScriptableObject.CreateInstance<RenamePopup>();
            popup.value = current;
            popup.titleContent = new GUIContent(title);
            popup.minSize = popup.maxSize = new Vector2(300, 64);
            popup.ShowModalUtility();
            string result = popup.result;
            Object.DestroyImmediate(popup);
            return result;
        }

        private void ItemMenu(Item it)
        {
            var menu = new GenericMenu();
            if (it.sound != null)
            {
                menu.AddItem(new GUIContent("Переименовать"), false, () => BeginRename(it.sound));
                menu.AddItem(new GUIContent("Показать в Project"), false, () => EditorGUIUtility.PingObject(it.sound));
                menu.AddItem(new GUIContent("Дублировать"), false, () =>
                {
                    var path = AssetDatabase.GenerateUniqueAssetPath(it.path);
                    AssetDatabase.CopyAsset(it.path, path);
                    Refresh();
                });
                menu.AddSeparator("");
                AddCreateItems(menu, System.IO.Path.GetDirectoryName(it.path)?.Replace('\\', '/'));
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Удалить"), false, () => Delete(it));
            }
            else
            {
                AddCreateItems(menu, it.path);
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Переименовать"), false, () => RenameFolder(it.path));
                menu.AddItem(new GUIContent("Показать в Project"), false, () => EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Object>(it.path)));
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("Удалить"), false, () => Delete(it));
            }
            menu.ShowAsContext();
        }
    }

    public sealed class RenamePopup : EditorWindow
    {
        public string value;
        public string result;
        private bool _focused;

        private void OnGUI()
        {
            GUI.SetNextControlName("name");
            value = EditorGUILayout.TextField(value);
            if (!_focused)
            {
                EditorGUI.FocusTextInControl("name");
                _focused = true;
            }
            var e = Event.current;
            if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                result = value;
                Close();
            }
            else if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
                Close();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("OK"))
            {
                result = value;
                Close();
            }
            if (GUILayout.Button("Отмена"))
                Close();
            GUILayout.EndHorizontal();
        }
    }
}
