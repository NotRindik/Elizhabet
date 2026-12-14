using System;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Button = UnityEngine.UIElements.Button;

namespace AudioEvents
{
    public sealed class ModStackView : VisualElement
    {
        private readonly SerializedObject _so;
        private readonly string _path;
        private readonly Action _changed;
        private readonly string _title;
        private readonly bool _horizontal;
        private VisualElement _cards;

        public ModStackView(SerializedObject so, string path, string title, Action changed, bool horizontal = false)
        {
            _so = so;
            _path = path;
            _changed = changed;
            _title = title;
            _horizontal = horizontal;
            AddToClassList("ae-modstack");
            if (horizontal)
                AddToClassList("ae-modstack-h");
            Rebuild();
        }

        private void Rebuild()
        {
            Clear();
            var head = new VisualElement();
            head.AddToClassList("ae-row");
            if (!string.IsNullOrEmpty(_title))
            {
                var label = new Label(_title);
                label.AddToClassList("ae-section");
                label.style.flexGrow = 1;
                head.Add(label);
            }
            var add = new Button(ShowAddMenu) { text = "+ эффект / модулятор", focusable = false };
            add.AddToClassList("ae-small-btn");
            head.Add(add);
            Add(head);
            _cards = new VisualElement();
            _cards.AddToClassList(_horizontal ? "ae-cards-h" : "ae-cards");
            Add(_cards);
            Build();
            this.Bind(_so);
        }

        private SerializedProperty List => _so.FindProperty(_path);

        private void Build()
        {
            var list = List;
            if (list == null)
                return;
            if (list.arraySize == 0)
            {
                var empty = new Label("Пусто. Применяются по порядку, как цепочка эффектов.");
                empty.AddToClassList("ae-dim");
                _cards.Add(empty);
                return;
            }
            for (int i = 0; i < list.arraySize; i++)
                _cards.Add(Card(list.GetArrayElementAtIndex(i), i, list.arraySize));
        }

        private VisualElement Card(SerializedProperty element, int index, int count)
        {
            var card = new VisualElement();
            card.AddToClassList("ae-card");
            var mod = element.managedReferenceValue as SoundMod;
            var head = new VisualElement();
            head.AddToClassList("ae-card-head");

            var body = new VisualElement();
            body.AddToClassList("ae-card-body");

            var fold = new Button { text = "▾", focusable = false };
            fold.AddToClassList("ae-icon");
            fold.clicked += () =>
            {
                bool hide = body.style.display != DisplayStyle.None;
                body.style.display = hide ? DisplayStyle.None : DisplayStyle.Flex;
                fold.text = hide ? "▸" : "▾";
            };
            head.Add(fold);

            var enabled = element.FindPropertyRelative("enabled");
            if (enabled != null)
            {
                var toggle = new Toggle();
                toggle.BindProperty(enabled);
                head.Add(toggle);
            }
            var title = new Label(mod != null ? mod.Title : "Пусто");
            title.AddToClassList("ae-card-title");
            head.Add(title);
            head.Add(Icon(_horizontal ? "◀" : "▲", index > 0, () => Move(index, index - 1)));
            head.Add(Icon(_horizontal ? "▶" : "▼", index < count - 1, () => Move(index, index + 1)));
            head.Add(Icon("✕", true, () => Remove(index)));
            card.Add(head);

            var it = element.Copy();
            var end = element.GetEndProperty();
            if (it.NextVisible(true))
                do
                {
                    if (SerializedProperty.EqualContents(it, end))
                        break;
                    if (it.name == "enabled")
                        continue;
                    var f = new PropertyField(it.Copy());
                    f.BindProperty(it.Copy());
                    body.Add(f);
                } while (it.NextVisible(false));
            card.Add(body);
            return card;
        }

        private static Button Icon(string text, bool enabled, Action action)
        {
            var b = new Button(action) { text = text };
            b.AddToClassList("ae-icon");
            b.SetEnabled(enabled);
            return b;
        }

        private void ShowAddMenu()
        {
            var menu = new GenericMenu();
            foreach (var type in TypeCache.GetTypesDerivedFrom<SoundMod>().Where(t => !t.IsAbstract).OrderBy(t => t.Name))
            {
                var sample = (SoundMod)Activator.CreateInstance(type);
                menu.AddItem(new GUIContent(sample.Title), false, () => AddMod(type));
            }
            menu.ShowAsContext();
        }

        private void AddMod(Type type)
        {
            var list = List;
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).managedReferenceValue = Activator.CreateInstance(type);
            Commit();
        }

        private void Move(int from, int to)
        {
            List.MoveArrayElement(from, to);
            Commit();
        }

        private void Remove(int index)
        {
            var list = List;
            list.GetArrayElementAtIndex(index).managedReferenceValue = null;
            list.DeleteArrayElementAtIndex(index);
            Commit();
        }

        private void Commit()
        {
            _so.ApplyModifiedProperties();
            _so.Update();
            Rebuild();
            _changed?.Invoke();
        }
    }
}
