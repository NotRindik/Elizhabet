using System;
using System.Collections.Generic;
using Controllers;
using std;
using UnityEngine;

namespace Systems
{
    [Serializable]
    public class ManaFuelComponent : IComponent
    {
        [Min(0f)] public float manaPerSecond = 4f;
        [Min(1f)] public float burnSeconds = 600f;
    }

    [Serializable]
    public class ManaFurnaceComponent : IComponent
    {
        [Min(0)] public int burnSlots = 3;
        [Min(0)] public int reserveSlots = 6;
        [Min(0f)] public float defaultManaPerSecond = 4f;
        [Min(1f)] public float defaultBurnSeconds = 600f;
        public bool pauseWhenManaFull;

        [NonSerialized] public ObservableList<ItemStack> burning;
        [NonSerialized] public ObservableList<ItemStack> reserve;

        public float ManaPerSecond { get; internal set; }

        public event Action<ItemStack> OnBurnedOut;
        internal void RaiseBurnedOut(ItemStack stack) => OnBurnedOut?.Invoke(stack);

        public void EnsureSlots()
        {
            burning ??= new ObservableList<ItemStack>(burnSlots, null);
            reserve ??= new ObservableList<ItemStack>(reserveSlots, null);
        }
    }

    public class ManaFurnaceSystem : BaseSystem, IDisposable
    {
        private ManaFurnaceComponent _furnace;
        private ManaComponent _mana;
        private InventoryComponent _inventory;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            _furnace = owner.GetControllerComponent<ManaFurnaceComponent>();
            _mana = owner.GetControllerComponent<ManaComponent>();
            _inventory = owner.GetControllerComponent<InventoryComponent>();
            _furnace.EnsureSlots();
            owner.OnFixedUpdate += Update;
        }

        public void Dispose()
        {
            if (owner != null)
                owner.OnFixedUpdate -= Update;
        }

        public override void OnUpdate()
        {
            base.OnUpdate();
            if (_furnace == null || _mana == null)
                return;

            RefillFromReserve();

            bool full = _mana.CurrMana >= _mana.MaxMana;
            if (full && _furnace.pauseWhenManaFull)
            {
                _furnace.ManaPerSecond = 0f;
                return;
            }

            float dt = Time.deltaTime;
            float total = 0f;
            var slots = _furnace.burning.Raw;
            for (int i = 0; i < slots.Count; i++)
            {
                var stack = slots[i];
                if (stack == null || stack.Count == 0)
                    continue;

                Fuel(stack, out float perSecond, out float seconds);
                total += perSecond;

                var health = Durability(stack);
                health.currHealth -= health.maxHealth / seconds * dt;
                if (health.currHealth <= 0f)
                    BurnOut(i, stack);
            }

            _furnace.ManaPerSecond = total;
            if (total > 0f && !full)
                _mana.CurrMana = Mathf.Min(_mana.MaxMana, _mana.CurrMana + total * dt);
        }

        public bool TryBurn(ItemStack source)
        {
            if (!TryMoveOne(source, _furnace.burning))
                return false;
            owner.PlaySound(EntitySoundKeys.ManaBurn);
            return true;
        }

        public bool TryStore(ItemStack source) => TryMoveOne(source, _furnace.reserve);

        public ItemStack TakeBurning(int index) => Take(_furnace.burning, index);

        public ItemStack TakeReserve(int index) => Take(_furnace.reserve, index);

        public float RemainingSeconds(ItemStack stack)
        {
            if (stack == null || stack.Count == 0)
                return 0f;
            Fuel(stack, out _, out float seconds);
            var health = Durability(stack);
            return health.maxHealth > 0f ? seconds * health.currHealth / health.maxHealth : 0f;
        }

        private bool TryMoveOne(ItemStack source, ObservableList<ItemStack> target)
        {
            if (source == null || source.Count == 0)
                return false;

            int slot = target.Raw.IndexOf(null);
            if (slot < 0)
                return false;

            var instance = source.items[source.items.Count - 1];
            var single = new ItemStack(source.itemName, _inventory, 1);
            single.AddItem(instance);
            source.RemoveLast();

            Durability(single);
            target.Set(slot, single);
            return true;
        }

        private static ItemStack Take(ObservableList<ItemStack> list, int index)
        {
            if (index < 0 || index >= list.Raw.Count)
                return null;
            var stack = list.Raw[index];
            if (stack != null)
                list.Set(index, null);
            return stack;
        }

        private void RefillFromReserve()
        {
            var slots = _furnace.burning.Raw;
            var reserve = _furnace.reserve.Raw;
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] != null)
                    continue;
                int from = reserve.FindIndex(s => s != null && s.Count > 0);
                if (from < 0)
                    return;
                _furnace.burning.Set(i, Take(_furnace.reserve, from));
            }
        }

        private void BurnOut(int slot, ItemStack stack)
        {
            if (stack.Count == 1)
                _furnace.burning.Set(slot, null);
            owner.PlaySound(EntitySoundKeys.ManaBurnOut);
            _furnace.RaiseBurnedOut(stack);
            stack.items.Reverse();
            stack.RemoveLast();
        }

        private void Fuel(ItemStack stack, out float perSecond, out float seconds)
        {
            ManaFuelComponent fuel = null;
            if (GameResourcesManager.Instance)
            {
                var config = GameResourcesManager.Instance.ItemsDataBase.Get(stack.itemName);
                if (config)
                    fuel = config.GetControllerComponentDirect<ManaFuelComponent>();
            }

            perSecond = fuel != null ? fuel.manaPerSecond : _furnace.defaultManaPerSecond;
            seconds = Mathf.Max(1f, fuel != null ? fuel.burnSeconds : _furnace.defaultBurnSeconds);
        }

        private static HealthComponent Durability(ItemStack stack)
        {
            var dict = stack.items[0];
            if (!dict.TryGetValue(typeof(HealthComponent), out var value) || value is not HealthComponent health)
            {
                health = new HealthComponent();
                dict[typeof(HealthComponent)] = health;
            }

            if (health.maxHealth <= 0f)
            {
                health.maxHealth = 1f;
                health.currHealth = 1f;
            }
            return health;
        }
    }
}
