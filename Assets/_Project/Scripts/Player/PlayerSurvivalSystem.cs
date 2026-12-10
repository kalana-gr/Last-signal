using System;
using LastSignal.Audio;
using UnityEngine;

namespace LastSignal.Player
{
    /// <summary>
    /// Tracks Dr. Chris Mercer's Health, Hunger, movement stamina drain, and Hazmat/Gas Mask radiation protection.
    /// </summary>
    public class PlayerSurvivalSystem : MonoBehaviour
    {
        [Header("Vitals")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float health = 100f;
        [SerializeField] private float maxHunger = 100f;
        [SerializeField] private float hunger = 100f;

        [Header("Hunger & Health Rates (per second)")]
        [SerializeField] private float idleHungerDrain = 0.02f;
        [SerializeField] private float walkHungerDrain = 0.08f;
        [SerializeField] private float sprintHungerDrain = 0.24f;
        [SerializeField] private float starvationHealthDrain = 1.5f;
        [SerializeField] private float fullHungerRegen = 1.8f;
        [SerializeField] private float radiationHealthDrain = 8.0f;

        [Header("Protection Equipment")]
        [SerializeField] private bool hasHazmatSuit;
        [SerializeField] private bool hasGasMask;

        private ChrisThirdPersonController _controller;
        private bool _isInActiveRadiation;
        private float _hitAnimCooldown;
        private float _hurtSfxCooldown;

        public float Health => health;
        public float MaxHealth => maxHealth;
        public float Hunger => hunger;
        public float MaxHunger => maxHunger;
        public float IdleHungerDrain => idleHungerDrain;
        public float WalkHungerDrain => walkHungerDrain;
        public float SprintHungerDrain => sprintHungerDrain;
        public bool HasHazmatSuit => hasHazmatSuit;

        public void ApplyBalancedRates()
        {
            idleHungerDrain = 0.02f;
            walkHungerDrain = 0.08f;
            sprintHungerDrain = 0.24f;
            starvationHealthDrain = 1.5f;
            fullHungerRegen = 1.8f;
        }
        public bool HasGasMask => hasGasMask;
        public bool HasFullRadiationProtection => hasHazmatSuit && hasGasMask;
        public bool IsDead => health <= 0f;
        public bool ShowRadiationWarning => _isInActiveRadiation && !HasFullRadiationProtection && !IsDead;

        public event Action OnStatsChanged;
        public event Action<float> OnDamaged;
        public event Action OnHazmatChanged;
        public event Action<bool> OnRadiationWarningChanged;
        public event Action OnPlayerDied;

        private void Awake()
        {
            _controller = GetComponent<ChrisThirdPersonController>();
            health = Mathf.Clamp(health, 0f, maxHealth);
            hunger = Mathf.Clamp(hunger, 0f, maxHunger);
        }

        private void Update()
        {
            if (IsDead) return;
            if (_controller != null && _controller.IsPaused) return;
            if (_hitAnimCooldown > 0f) _hitAnimCooldown -= Time.deltaTime;
            if (_hurtSfxCooldown > 0f) _hurtSfxCooldown -= Time.deltaTime;

            float dt = Time.deltaTime;
            float prevH = health;
            float prevF = hunger;

            PlayerMoveMode mode = _controller != null ? _controller.CurrentMoveMode : PlayerMoveMode.Idle;
            float hDrain = mode == PlayerMoveMode.Sprinting ? sprintHungerDrain :
                           mode == PlayerMoveMode.Walking ? walkHungerDrain : idleHungerDrain;

            hunger = Mathf.Max(0f, hunger - hDrain * dt);

            if (_isInActiveRadiation && !HasFullRadiationProtection)
            {
                health = Mathf.Max(0f, health - radiationHealthDrain * dt);
            }
            else if (hunger <= 0f)
            {
                health = Mathf.Max(0f, health - starvationHealthDrain * dt);
            }
            else if (hunger >= 80f && health < maxHealth)
            {
                health = Mathf.Min(maxHealth, health + fullHungerRegen * dt);
            }

            if (!Mathf.Approximately(prevH, health) || !Mathf.Approximately(prevF, hunger))
            {
                OnStatsChanged?.Invoke();
            }

            if (health <= 0f)
            {
                HandleDeath();
            }
        }

        public void EatFood(float amount)
        {
            if (IsDead) return;
            hunger = Mathf.Clamp(hunger + Mathf.Max(0f, amount), 0f, maxHunger);
            OnStatsChanged?.Invoke();
        }

        public void TakeDamage(float amount, bool triggerHitAnim = true)
        {
            if (IsDead || amount <= 0f) return;
            health = Mathf.Max(0f, health - amount);
            OnDamaged?.Invoke(amount);
            if (_hurtSfxCooldown <= 0f)
            {
                _hurtSfxCooldown = 0.35f;
                AudioManager.Instance?.PlaySfx2D(SfxId.PlayerHurt, 0.78f, 0.94f, 1.06f);
            }
            if (triggerHitAnim && health > 0f && _hitAnimCooldown <= 0f && _controller != null)
            {
                _controller.TriggerHitAnimation();
                _hitAnimCooldown = 0.65f;
            }
            OnStatsChanged?.Invoke();
            if (health <= 0f)
            {
                HandleDeath();
            }
        }

        public void GrantHazmatProtection()
        {
            SetEquipmentProtection(true, true);
        }

        public void SetEquipmentProtection(bool suit, bool mask)
        {
            bool changed = hasHazmatSuit != suit || hasGasMask != mask;
            hasHazmatSuit = suit;
            hasGasMask = mask;
            if (changed)
            {
                OnHazmatChanged?.Invoke();
                OnRadiationWarningChanged?.Invoke(ShowRadiationWarning);
            }
        }

        public void SetRadiationExposure(bool active)
        {
            if (_isInActiveRadiation == active) return;
            _isInActiveRadiation = active;
            OnRadiationWarningChanged?.Invoke(ShowRadiationWarning);
        }

        public void RespawnReset()
        {
            health = maxHealth;
            hunger = maxHunger;
            _isInActiveRadiation = false;
            OnStatsChanged?.Invoke();
            OnRadiationWarningChanged?.Invoke(false);
        }

        public void RespawnAtCheckpointReset()
        {
            health = maxHealth;
            hunger = Mathf.Max(hunger, 60f);
            _isInActiveRadiation = false;
            OnStatsChanged?.Invoke();
            OnRadiationWarningChanged?.Invoke(false);
        }

        private void HandleDeath()
        {
            health = 0f;
            _isInActiveRadiation = false;
            OnRadiationWarningChanged?.Invoke(false);
            if (_controller != null)
            {
                _controller.SetDeadState(true);
            }
            OnPlayerDied?.Invoke();
        }
    }
}
