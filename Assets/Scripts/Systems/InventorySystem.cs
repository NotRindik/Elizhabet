using System;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using Controllers;
using std;
using UnityEngine;
using Object = UnityEngine.Object;
using UnityEngine.SceneManagement;

namespace Systems
{
    public class InventorySystem : BaseSystem,IDisposable
    {
        InventoryComponent _inventoryComponent;
        private EntityController _owner;
        
        public const string StorageUnlockedKey = "StorageUnlocked";
        
        private GlobalSaves _globalSaves;


        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _owner = (EntityController)owner;
            _inventoryComponent = _owner.GetControllerComponent<InventoryComponent>();
            _inventoryComponent.OnActiveItemChange += OnActiveItemChange;

            _globalSaves = SaveManager.Instance.GetModule<GlobalSaves>();
            
            if (_globalSaves.TryGetData(StorageUnlockedKey, out string val) && val == "1")
                _inventoryComponent.UnlockStorage();
            
            _globalSaves.onGlobalStateChange += OnGlobalStateChange;
        }

        
        private void OnGlobalStateChange(string key, string val)
        {
            if (key != StorageUnlockedKey)
                return;

            if (val == "1")
            {
                if (_inventoryComponent.IsStorageUnlocked) return;

                _inventoryComponent.UnlockStorage();
            }
            else
            {
                _inventoryComponent.LockStorage();
            }
        }
        
        private void OnActiveItemChange(Item curr,Item past)
        {
            if (past)
            {
                past.OnBreakRequest -= OnItemDestroy;
            }
            if (curr)
            {
                curr.OnBreakRequest += OnItemDestroy;
            }
        }
        
        public void SwapOrMoveItems(SlotRef from, SlotRef to)
        {
            if (!_inventoryComponent.IsStorageUnlocked && (ReferenceEquals(from.List, _inventoryComponent.storage.observableList) || ReferenceEquals(to.List,   _inventoryComponent.storage.observableList)))
                return;
            
            if (from.Value == null)
                return;

            int activeIndexBefore = _inventoryComponent.CurrentActiveIndex;

            bool fromIsStorage = ReferenceEquals(from.List, _inventoryComponent.storage.observableList);
            bool toIsStorage = ReferenceEquals(to.List, _inventoryComponent.storage.observableList);
            bool targetCellExists = to.Index < to.List.Count;

            if (!targetCellExists)
            {
                var movedStack = from.Value;

                if (fromIsStorage)
                    from.List.Remove(movedStack);
                else
                    from.Value = null;

                to.List.Add(movedStack);
            }
            else
            {
                var fromValue = from.Value;
                var toValue = to.Value;

                if (fromIsStorage && !toIsStorage && toValue == null)
                {
                    to.Value = fromValue;
                    from.List.Remove(fromValue);
                }
                else
                {
                    from.Value = toValue;
                    to.Value = fromValue;
                }
            }

            if (activeIndexBefore != -1)
                SetActiveWeapon(_inventoryComponent.CurrentActiveIndex);
        }

        public void SetItem(Item item)
        {
            if (item == null || item.isSelected || item == _inventoryComponent.ActiveItem)
                return;

            if (TryAddToExistingStack(item, out var existingStack))
            {
                item.MarkPickedFromWorld();
                _inventoryComponent.NotifyItemPickedUp(existingStack);
                PlayPickup(item);
                return;
            }

            var newStack = CreateStack(item);
            if (AddStackToInventory(newStack, out bool inHotbar))
            {
                item.MarkPickedFromWorld();
                HandleActiveItem(item, newStack, inHotbar);
                _inventoryComponent.NotifyItemPickedUp(newStack);
                PlayPickup(item);
            }
        }

        private void PlayPickup(Item item)
        {
            if (item == null || !item.PlaySound(EntitySoundKeys.Pickup).IsValid)
                owner.PlaySound(EntitySoundKeys.Pickup);
        }

        private bool TryAddToExistingStack(Item item, out ItemStack addedTo)
        {
            addedTo = null;
            foreach (var stack in _inventoryComponent.PickupSlots())
            {
                if (stack == null)
                    continue;

                if (stack.itemName == item.itemComponent.itemPrefab.name)
                {
                    if (stack.IsFull)
                    {
                        continue;
                    }

                    stack.AddItem(item.Components.Where(pair => pair.Value is ISaveSerialize)
                        .ToDictionary(
                            pair => pair.Key,
                            pair => (ISaveSerialize)pair.Value
                        ));
                    SetActiveWeapon(_inventoryComponent.CurrentActiveIndex);
                    Object.Destroy(item.gameObject);
                    addedTo = stack;
                    return true;
                }
            }

            return false;
        }
        private ItemStack CreateStack(Item item)
        {
            
            var stack = new ItemStack(item.GetControllerComponent<ItemComponent>().itemPrefab.name, _inventoryComponent,item.GetControllerComponent<ItemComponent>().stackSize);
            
            stack.AddItem(item.components
                .OfType<ISaveSerialize>()
                .ToDictionary(c => c.GetType(), c => c));
            
            return stack;
        }
        
        private bool AddStackToInventory(ItemStack stack, out bool placedInHotbar)
        {
            placedInHotbar = false;
            
            var hotBar = _inventoryComponent.hotBar;
            for (int i = 0; i < hotBar.Count; i++)
            {
                if (hotBar[i] == null)
                {
                    hotBar.Set(i, stack);
                    placedInHotbar = true;
                    return true;
                }
            }
            var armorItem = stack.GetItemComponentFromConfig<ArmourItemComponent>();
            if (armorItem != null)
            {
                int i = (int)armorItem.armourPart;
                if (_inventoryComponent.armor[i] == null)
                {
                    _inventoryComponent.armor.Set(i, stack);
                    return true;
                }
            }
            
            if (_inventoryComponent.IsStorageUnlocked && _inventoryComponent.storage.TryAdd(stack))
                return true;

            NotflicationManager.Instance.Send("Inventory Full");
            return false;
        }
        private void HandleActiveItem(Item item, ItemStack stack, bool inHotbar)
        {
            if (inHotbar && _inventoryComponent.ActiveItem == null)
            {
                item.SelectItem(_owner);
                _inventoryComponent.ActiveItem = item;
                _inventoryComponent.ActiveStack = stack;
                item.itemComponent.currentOwner = _owner;
                Object.DontDestroyOnLoad(item);
            }
            else
            {
                Object.Destroy(item.gameObject);
            }
        }
        
        public bool CanAcceptItem(Item item)
        {
            var itemComp = item.GetControllerComponentDirect<ItemComponent>();
            string name = itemComp.itemPrefab.name;
            
            foreach (var stack in _inventoryComponent.PickupSlots())
            {
                if (stack != null && stack.itemName == name && !stack.IsFull)
                    return true;
            }
            
            for (int i = 0; i < _inventoryComponent.hotBar.Count; i++)
            {
                if (_inventoryComponent.hotBar[i] == null)
                    return true;
            }
            
            var armorComp = item.GetControllerComponentDirect<ArmourItemComponent>();
            if (armorComp != null && _inventoryComponent.armor[(int)armorComp.armourPart] == null)
                return true;
            
            return _inventoryComponent.IsStorageUnlocked && !_inventoryComponent.IsStorageFull(item);
        }
        
        public void OnItemDestroy(AbstractEntity entity)
        {
            if (entity is Item item)
            {

                int index = _inventoryComponent.AllSlotsFlat().ToList().FindIndex(
                    itemStack => itemStack?.GetItemComponent<ItemComponent>() == item.itemComponent
                    );
                var stack = _inventoryComponent.AllSlotsFlat().ToList()[index];

                stack.RemoveItem(item);

                SetNearestItem(index, stack);
            }
        }

        private void SetNearestItem(int destroyedItem, ItemStack stack)
        {
            var list = _inventoryComponent.hotBar.Raw;
            int count = list.Count;
            if (count == 0)
            {
                SetActiveWeaponWithoutDestroy(-1);
                return;
            }
            
            int actualIndex = list.FindIndex(s => ReferenceEquals(s, stack));
            if (actualIndex >= 0 && actualIndex < count)
            {
                SetActiveWeaponWithoutDestroy(actualIndex);
                return;
            }
            
            int start = Mathf.Clamp(destroyedItem, 0, Mathf.Min(count - 1, list.Count-1));

            int chosen = -1;
            
            for (int i = start; i <= Mathf.Min(count - 1, list.Count-1); i++)
            {
                if (list[i] != null) { chosen = i; break; }
            }
            
            if (chosen == -1)
            {
                for (int i = start - 1; i >= 0; i--)
                {
                    if (list[i] != null) { chosen = i; break; }
                }
            }
            
            SetActiveWeaponWithoutDestroy(chosen);
        }

        public void ThrowItem()
        {
            if (_inventoryComponent.ActiveItem)
            {
                _inventoryComponent.ActiveItem.Throw();
                SceneManager.MoveGameObjectToScene(_inventoryComponent.ActiveItem.gameObject,SceneLoader.SceneFlow.CurrentScene);
                var stack = _inventoryComponent.hotBar[_inventoryComponent.CurrentActiveIndex];
                stack.RemoveItem(_inventoryComponent.ActiveItem);
                _inventoryComponent.ActiveItem = null;
                if (_inventoryComponent.hotBar.Raw.Contains(stack))
                {
                    SetActiveWeaponWithoutDestroy(_inventoryComponent.hotBar.Raw.FindIndex(element => element.itemName == stack.itemName));
                }
                else
                {
                    SetNearestItem(_inventoryComponent.CurrentActiveIndex, stack);
                }
            }
        }

        public void DropStack(ItemStack stack, float force = 4f)
        {
            if (stack == null || stack.Count == 0)
                return;

            bool wasActive = _inventoryComponent.ActiveItem != null && ReferenceEquals(stack, _inventoryComponent.ActiveStack);
            int activeIndex = _inventoryComponent.CurrentActiveIndex;
            if (wasActive)
                SetActiveWeapon(-1);

            var prefab = GameResourcesManager.Instance.ItemsDataBase.Get(stack.itemName);
            var items = new List<Dictionary<Type, ISaveSerialize>>(stack.items);
            _inventoryComponent.RemoveItemAnywhere(stack);

            var origin = owner.transform;
            float facing = origin.IsFacingLeft() ? -1f : 1f;

            foreach (var data in items)
            {
                if (prefab == null)
                    break;

                var inst = Object.Instantiate(prefab.gameObject, origin.position + Vector3.up * 0.5f, Quaternion.identity);
                SceneManager.MoveGameObjectToScene(inst, SceneLoader.SceneFlow.CurrentScene);
                var item = inst.GetComponent<Item>();
                item.InitAfterSpawnFromInventory(data);
                var dir = new Vector2(facing, 0.8f + UnityEngine.Random.Range(-0.2f, 0.2f)).normalized;
                item.Throw(dir, force * UnityEngine.Random.Range(0.85f, 1.15f));
            }

            if (wasActive)
                SetNearestItem(Mathf.Max(activeIndex, 0), stack);
            owner.PlaySound(EntitySoundKeys.Drop);
        }

        public int TakeItems(string itemName, int amount)
        {
            if (string.IsNullOrEmpty(itemName) || amount <= 0)
                return 0;

            var stacks = _inventoryComponent.AllSlotsFlat()
                .Where(stack => stack != null && string.Equals(stack.itemName, itemName, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (stacks.Count == 0)
                return 0;

            bool wasActive = _inventoryComponent.ActiveItem != null && stacks.Any(stack => ReferenceEquals(stack, _inventoryComponent.ActiveStack));
            int activeIndex = _inventoryComponent.CurrentActiveIndex;
            var activeStack = _inventoryComponent.ActiveStack;
            if (wasActive)
                SetActiveWeapon(-1);

            int taken = 0;
            foreach (var stack in stacks)
            {
                while (taken < amount && stack.Count > 0)
                {
                    stack.RemoveLast();
                    taken++;
                }
                if (taken >= amount)
                    break;
            }

            if (wasActive)
                SetNearestItem(Mathf.Max(activeIndex, 0), activeStack);
            return taken;
        }

        public void ThrowItem(Vector2 dir, float powerN, float force, float torque)
        {
            if (_inventoryComponent.ActiveItem)
            {
                SceneManager.MoveGameObjectToScene(_inventoryComponent.ActiveItem.gameObject, SceneLoader.SceneFlow.CurrentScene);
                _inventoryComponent.ActiveItem.Throw(dir,force * powerN);
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
                float spinsCount = Mathf.Min(2f, Mathf.Floor(powerN * 2f));
                float spins = spinsCount * 360f;
                if (owner.transform.IsFacingLeft())
                {
                    angle -= 180;
                }

                _inventoryComponent.ActiveItem.transform
                .DORotate(
                            new Vector3(0, 0, angle + spins),
                            0.4f,
                            RotateMode.FastBeyond360
                        )
                        .SetEase(Ease.OutCubic);

                var stack = _inventoryComponent.hotBar[_inventoryComponent.CurrentActiveIndex];
                stack.RemoveItem(_inventoryComponent.ActiveItem);
                _inventoryComponent.ActiveItem = null;
                if (_inventoryComponent.hotBar.Raw.Contains(stack))
                {
                    SetActiveWeaponWithoutDestroy(_inventoryComponent.hotBar.Raw.FindIndex(element => element.itemName == stack.itemName));
                }
                else
                {
                    SetNearestItem(_inventoryComponent.CurrentActiveIndex, stack);
                }
            }
        }
        public void NextItem()
        {
            int current = _inventoryComponent.CurrentActiveIndex;
            
            for (int i = current + 1; i < _inventoryComponent.hotBar.Count; i++)
            {
                if (_inventoryComponent.hotBar[i] != null)
                {
                    if (_inventoryComponent.hotBar[i].Count == 0)
                        continue;
                    SetActiveWeapon(i);
                    owner.PlaySound(EntitySoundKeys.SwitchItem);
                    return;
                }
            }
        }

        public void PreviousItem()
        {
            int current = _inventoryComponent.CurrentActiveIndex;
            
            for (int i = current - 1; i >= 0; i--)
            {
                if (_inventoryComponent.hotBar[i] != null)
                {
                    if (_inventoryComponent.hotBar[i].Count == 0)
                        continue;
                    SetActiveWeapon(i);
                    owner.PlaySound(EntitySoundKeys.SwitchItem);
                    return;
                }
            }
            if (current != -1)
                owner.PlaySound(EntitySoundKeys.SwitchItem);
            SetActiveWeapon(-1);
        }

        public void SelectSlot(int index)
        {
            if (index < 0 || index >= _inventoryComponent.hotBar.Count || index == _inventoryComponent.CurrentActiveIndex)
                return;

            var stack = _inventoryComponent.hotBar[index];
            if (stack == null || stack.Count == 0)
                return;

            SetActiveWeapon(index);
            owner.PlaySound(EntitySoundKeys.SwitchItem);
        }

        public override void OnEnable()
        {
            base.OnEnable();
            var active = _inventoryComponent?.ActiveItem;
            if (active)
                active.gameObject.SetActive(true);
        }

        public override void OnDisable()
        {
            base.OnDisable();
            var active = _inventoryComponent?.ActiveItem;
            if (active)
                active.gameObject.SetActive(false);
        }


        private void SetActiveWeapon(int index)
        {
            var active = _inventoryComponent.ActiveItem;
            if (active)
                Object.DestroyImmediate(active.gameObject);
            SetActiveWeaponWithoutDestroy(index);
        }
        private void SetActiveWeaponWithoutDestroy(int index)
        {
            if (index > -1)
            {
                ItemStack hotbarStack = _inventoryComponent.hotBar[index];
                
                if(hotbarStack == null)
                {
                    _inventoryComponent.ActiveStack = null;
                    _inventoryComponent.ActiveItem = null;
                    return;
                }
                
                GameObject inst = Object.Instantiate(GameResourcesManager.Instance.ItemsDataBase.Get(hotbarStack.itemName).gameObject);
                var item = inst.GetComponent<Item>();
                
                
                Object.DontDestroyOnLoad(inst);
                item.InitAfterSpawnFromInventory(_inventoryComponent.hotBar[index].items[0]);
                
                _inventoryComponent.ActiveStack = _inventoryComponent.hotBar[index];
                
                _inventoryComponent.ActiveItem = item;
                _inventoryComponent.ActiveItem.SelectItem(_owner);
                _inventoryComponent.ActiveItem.itemComponent.currentOwner = _owner;
            }
            else
            {
                _inventoryComponent.ActiveStack = null;
                _inventoryComponent.ActiveItem = null;
            }
        }
        public void Dispose()
        {
            SetActiveWeapon(-1);
            _inventoryComponent.OnActiveItemChange -= OnActiveItemChange;
        }
    }
    

    [System.Serializable]
    public class InventoryComponent: IComponent
    {
        public int CurrentActiveIndex => ActiveItem != null
            ? hotBar.Raw.FindIndex(stack => stack != null && stack.GetItemComponent<ItemComponent>() == _activeItem.itemComponent)
            : -1;
        public IEnumerable<ItemStack> AllSlotsFlat() =>
            hotBar.Raw.Concat(storage.Raw).Concat(armor.Raw).Concat(accessories.Raw);
        
        public IEnumerable<ItemStack> HotBarAndStorage() =>
            hotBar.Raw.Concat(storage.Raw);
        
        [NonSerialized] public ObservableList<ItemStack> hotBar = new ObservableList<ItemStack>(6, null);
        [NonSerialized] public CategorizedObservableList<ItemStack> storage = new CategorizedObservableList<ItemStack>(new List<CategoryRule<ItemStack>>
        {
            new CategoryRule<ItemStack>(nameof(ItemCategory.Weapons), s => s?.GetItemComponentFromConfig<WeaponComponent>() != null, 10),
            new CategoryRule<ItemStack>(nameof(ItemCategory.Armours), s => s?.GetItemComponentFromConfig<ArmourItemComponent>() != null, 10),
            new CategoryRule<ItemStack>(nameof(ItemCategory.Foods), s => false, 10),
            new CategoryRule<ItemStack>(nameof(ItemCategory.Modificators), s => s?.GetItemComponentFromConfig<ModificatorItemComponent>() != null, 10),
            new CategoryRule<ItemStack>(nameof(ItemCategory.Resources), s => s != null && s.IsResource, int.MaxValue),
        });
        [NonSerialized] public ObservableList<ItemStack> armor = new ObservableList<ItemStack>(6, null);
        [NonSerialized] public ObservableList<ItemStack> accessories = new ObservableList<ItemStack>(9, null);
        
        public delegate void ActiveItemChangedHandler(Item current, Item previous);
        public event ActiveItemChangedHandler OnActiveItemChange;

        public event Action<ItemStack> OnItemPickedUp;
        public void NotifyItemPickedUp(ItemStack stack) => OnItemPickedUp?.Invoke(stack);

        private Item _activeItem;

        public Item ActiveItem
        {
            get
            {
                return _activeItem;
            }

            set
            {
                var tempPrevItem = _activeItem;
                _activeItem = value;
                OnActiveItemChange?.Invoke(_activeItem,tempPrevItem);
            }
        }
        
        public delegate void ActiveStackChangedHandler(ItemStack current, ItemStack previous);
        public event ActiveStackChangedHandler OnActiveStackChange;

        private ItemStack _activeStack;

        public ItemStack ActiveStack
        {
            get => _activeStack;
            set
            {
                var previous = _activeStack;
                _activeStack = value;
                OnActiveStackChange?.Invoke(_activeStack, previous);
            }
        }
        
        public bool IsStorageFull(Item item)
        {
            var probe = new ItemStack(item.itemComponent.itemPrefab.name, this, item.itemComponent.stackSize);
            probe.items.Add(item.Components
                .Where(pair => pair.Value is ISaveSerialize)
                .ToDictionary(pair => pair.Key, pair => (ISaveSerialize)pair.Value));

            var category = storage.categoryRules.FirstOrDefault(r => r.Matches(probe));
            return category != null && category.IsFull(storage.Raw);
        }
        
        public bool RemoveItemAnywhere(ItemStack item)
        {
            return hotBar.RemoveAndSetDefault(item)
                   || storage.RemoveAndSetDefault(item)
                   || armor.RemoveAndSetDefault(item)
                   || accessories.RemoveAndSetDefault(item);
        }
        public bool RemoveItemAnywhereSilent(ItemStack item)
        {
            return hotBar.RemoveAndSetDefaultSilent(item)
                   || storage.RemoveAndSetDefaultSilent(item)
                   || armor.RemoveAndSetDefaultSilent(item)
                   || accessories.RemoveAndSetDefaultSilent(item);
        }
        
        public event Action<bool> OnStorageLockChange;

        [NonSerialized] private bool _isStorageUnlocked;
        public bool IsStorageUnlocked => _isStorageUnlocked;

        public void UnlockStorage() => SetStorageUnlocked(true);
        
        public void LockStorage() => SetStorageUnlocked(false);

        private void SetStorageUnlocked(bool value)
        {
            if (_isStorageUnlocked == value) return;
            _isStorageUnlocked = value;
            OnStorageLockChange?.Invoke(value);
        }

        public IEnumerable<ItemStack> PickupSlots() =>
            _isStorageUnlocked ? hotBar.Raw.Concat(armor.Raw).Concat(storage.Raw) : hotBar.Raw.Concat(armor.Raw);
        
        public SlotRef GetSlotRef(int flatIndex)
        {
            if (flatIndex < hotBar.Count)
                return new SlotRef(hotBar, flatIndex);
            flatIndex -= hotBar.Count;

            if (flatIndex < armor.Count)
                return new SlotRef(armor, flatIndex);
            flatIndex -= armor.Count;

            if (flatIndex < accessories.Count)
                return new SlotRef(accessories, flatIndex);
            flatIndex -= accessories.Count;

            return new SlotRef(storage.observableList, flatIndex);
        }
        
        public void Swap(SlotRef first, SlotRef second)
        {
            if(first == second)
                return;
            
            (first.Value, second.Value) = (second.Value, first.Value);
        }
    }
    
    public struct SlotRef
    {
        public ObservableList<ItemStack> List;
        public int Index;

        public SlotRef(ObservableList<ItemStack> list, int index)
        {
            List = list;
            Index = index;
        }

        public ItemStack Value
        {
            get => List[Index];
            set => List.Set(Index, value);
        }
        
        public static bool operator ==(SlotRef a, SlotRef b)
        {
            bool res = false;
            res = a.List == b.List;
            
            if(res)
                res = a.Index == b.Index;
            
            return res;
        }
        
        public static bool operator !=(SlotRef a, SlotRef b) => !(a == b);

        public override bool Equals(object obj) => obj is SlotRef other && this == other;

        public override int GetHashCode() => HashCode.Combine(List, Index);
    }
    
    [System.Serializable]
    public class ItemStack:IDisposable
    {
        public string itemName;
        [NonSerialized] public InventoryComponent inventoryComponent;

        public List<Dictionary<Type, ISaveSerialize>> items;


        public List<string> components = new List<string>();
        public int count;
        public event Action<int> OnQuantityChange;

        public int maxStackSize = 1;

        public bool IsFull => Count >= maxStackSize;

        public bool IsResource => GetItemComponentFromConfig<WeaponComponent>() == null
                                  && GetItemComponentFromConfig<ArmourItemComponent>() == null
                                  && GetItemComponentFromConfig<ModificatorItemComponent>() == null;

        public ItemStack(string name, InventoryComponent inventoryComponent,int maxStackSize = 1)
        {
            itemName = name;
            this.inventoryComponent = inventoryComponent;

            this.maxStackSize = maxStackSize;

            OnQuantityChange += count =>
            {
                if (count == 0)
                    Dispose();
            };
            items = new List<Dictionary<Type, ISaveSerialize>>();
            OnQuantityChange += c => UpdateComponentSerialization();
        }
        public T GetItemComponent<T>() where T : IComponent
        {
            items[0].TryGetValue(typeof(T), out var itemComp);
            // if (itemComp == null)
            //     itemComp = GetItemComponentFromConfig<T>();
            
            return (T)itemComp;
        }
        
        /// <summary>
        /// Кароче это доступ лишь к данным из префаба изменения данных оттуда просто не допустимы там данные readOnly
        /// </summary>
        /// <typeparam name="T">IComponent</typeparam>
        /// <returns>IComponent</returns>
        public T GetItemComponentFromConfig<T>() where T : IComponent
        {
            return (T)GameResourcesManager.Instance.ItemsDataBase.Get(itemName).GetControllerComponentDirect<T>();
        }
        public void AddItem(Dictionary<Type, ISaveSerialize> item)
        {
            items.Add(item);
            OnQuantityChange?.Invoke(Count);
        }

        public void RemoveLast()
        {
            if (items.Count == 0)
                return;
            items.RemoveAt(items.Count - 1);
            OnQuantityChange?.Invoke(Count);
        }

        public void RemoveItem(Item item)
        {
            var index = items.FindIndex(dict =>
                dict.TryGetValue(typeof(ItemComponent), out var component) &&
                ReferenceEquals(component, item.itemComponent));

            if (index != -1)
                items.RemoveAt(index);
            
            OnQuantityChange?.Invoke(Count);
        }
        private void UpdateComponentSerialization()
        {
            SortByDurability();
            count = Count;
            if (Count == 0)
                return;
            components.Clear();
            foreach (var key in items[0].Keys)
            {
                components.Add(key.Name);
            }
        }
        private void SortByDurability()
        {

            items = items
                .OrderBy(component =>
                {
                    HealthComponent healthComponent = (HealthComponent)component[typeof(HealthComponent)];
                    return healthComponent != null ? healthComponent.currHealth : int.MaxValue;
                })
                .ToList();
        }


        public int Count => items.Count;
        public void Dispose()
        {
            OnQuantityChange = null;
            items.Clear();
            components.Clear();
            inventoryComponent.RemoveItemAnywhere(this);
            
        }   
    }
}