using System;
using UnityEngine;

namespace LastSignal.Combat
{
    /// <summary>
    /// Reusable health & damage component for huntable wildlife and Phase 7 hostile creatures.
    /// </summary>
    public class HealthComponent : MonoBehaviour
    {
        [SerializeField] private float maxHealth = 20f;
        [SerializeField] private float currentHealth = 20f;
        [SerializeField] private bool isDead;

        public float MaxHealth => maxHealth;
        public float CurrentHealth => currentHealth;
        public bool IsDead => isDead;

        public event Action<float, GameObject> OnDamaged;
        public event Action<GameObject> OnDied;

        public void Configure(float maxHp)
        {
            maxHealth = Mathf.Max(1f, maxHp);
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
            if (isDead || amount <= 0f) return false;

            currentHealth = Mathf.Max(0f, currentHealth - amount);
            OnDamaged?.Invoke(amount, attacker);

            if (currentHealth <= 0f)
            {
                isDead = true;
                OnDied?.Invoke(attacker);
            }
            return true;
        }
    }
}
