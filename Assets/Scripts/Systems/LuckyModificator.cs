using System;
using Assets.Scripts.Systems;
using Controllers;
using UnityEngine;

namespace Systems
{
    [Serializable]
    public unsafe class LuckyModificator : BaseModificator, IDisposable
    {
        private AttackComponent _attackComponent;
        private HealthComponent _health;
        private IntPtr _damagePtr;
        private float _dodgeChance;

        public override void Initialize(AbstractEntity owner)
        {
            base.Initialize(owner);
            ref var luck = ref _modComponent.GetModBySystem(this).GetComponentByRef<LuckyModificatorComponent>();

            luck.damagePtr = std.Unsafe.MallocData(new DamageComponent { CritChance = luck.critChanceBonus });
            _damagePtr = (IntPtr)luck.damagePtr;
            _dodgeChance = luck.dodgeChance;

            _attackComponent = owner.GetControllerComponent<AttackComponent>();
            _attackComponent.damageModifire.Add(_damagePtr);

            _health = owner.GetControllerComponent<HealthComponent>();
            if (_health != null)
                _health.BeforeTakeHit += Dodge;
        }

        private void Dodge(ref HitInfo hit)
        {
            if (hit.finalDmg <= 0f || hit.Attacker == owner)
                return;
            if (UnityEngine.Random.value >= _dodgeChance)
                return;
            hit.finalDmg = 0f;
            hit.IsDodged = true;
        }

        public void Dispose()
        {
            _attackComponent?.damageModifire.Remove(_damagePtr);
            if (_health != null)
                _health.BeforeTakeHit -= Dodge;
            std.Unsafe.Free((DamageComponent*)_damagePtr);
            _damagePtr = IntPtr.Zero;
        }
    }

    [Serializable]
    public unsafe struct LuckyModificatorComponent : IComponent
    {
        public DamageComponent* damagePtr;
        [Range(0f, 1f)] public float critChanceBonus;
        [Range(0f, 1f)] public float dodgeChance;
    }
}
