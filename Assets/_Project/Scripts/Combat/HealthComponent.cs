using System;
using UnityEngine;

namespace LastSignal.Combat
{
    public enum DamageType
    {
        Generic,
        Melee,
        Stone,
        Pistol,
        Rifle
    }

    /// <summary>
    /// Reusable health & damage component for huntable wildlife and Phase 7 hostile creatures.
    /// Supports weapon DamageType filtering (e.g. Werewolf melee resistance) and checkpoint resets.
    /// </summary>
    public class HealthComponent : MonoBehaviour
    {
        [SerializeField] private float maxHealth = 20f;
        [SerializeField] private float currentHealth = 20f;
        [SerializeField] private bool isDead;

        public float MaxHealth => maxHealth;
        public float CurrentHealth => currentHealth;
        public bool IsDead => isDead;

        public Func<float, DamageType, GameObject, Vector3, float> DamageFilter { get; set; }

        public event Action<float, GameObject> OnDamaged;
        public event Action<float, DamageType, GameObject, Vector3, Vector3> OnDamagedDetailed;
        public event Action<GameObject> OnDied;

        public void Configure(float maxHp)
        {
            maxHealth = Mathf.Max(1f, maxHp);
            currentHealth = maxHealth;
            isDead = false;
        }

        public void ResetFullHealth()
        {
            currentHealth = maxHealth;
            isDead = false;
        }

        private void Awake()
        {
            currentHealth = Mathf.Clamp(currentHealth, 0f, maxHealth);
            if (currentHealth <= 0f) isDead = true;
        }

        public bool TakeDamage(float amount, GameObject attacker = null)
        {
            return TakeDamage(amount, attacker, DamageType.Generic, transform.position, Vector3.forward);
        }

        public bool TakeDamage(float amount, GameObject attacker, DamageType damageType, Vector3 hitPoint, Vector3 hitDirection)
        {
            if (isDead || amount <= 0f) return false;

            float finalAmount = DamageFilter != null
                ? DamageFilter.Invoke(amount, damageType, attacker, hitPoint)
                : amount;
            if (finalAmount <= 0f) return false;

            currentHealth = Mathf.Max(0f, currentHealth - finalAmount);
            OnDamaged?.Invoke(finalAmount, attacker);
            OnDamagedDetailed?.Invoke(finalAmount, damageType, attacker, hitPoint, hitDirection);

            if (currentHealth <= 0f)
            {
                isDead = true;
                OnDied?.Invoke(attacker);
            }
            return true;
        }
    }
}
