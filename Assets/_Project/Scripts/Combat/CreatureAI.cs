using System.Collections;
using LastSignal.Missions;
using LastSignal.Player;
using LastSignal.UI;
using UnityEngine;
using UnityEngine.AI;

namespace LastSignal.Combat
{
    public enum CreatureArchetype
    {
        AbnormalWolf,
        MutatedBear,
        Werewolf,
        SubjectZero
    }

    /// <summary>
    /// Controls custom AI & signature combat behaviors for all 4 Phase 7 creatures:
    /// - Abnormal Wolf: 18m aggro, Jump-and-Bite pounce (3.8-7.5m), fast Run-and-Bite.
    /// - Mutated Bear: Boss health bar, Arm Swipe (arc + knockback) & Deadly Bite lunge.
    /// - Werewolf (SS Horizon): Boss bar, immediate ship pursuit, 85% melee/stone resistance with retaliation + tactical toast.
    /// - Subject Zero (Nuclear Lab): Boss bar, Hand Smash, Throws Debris Objects (BossThrownObject), Grabs & Throws Chris across Reactor Hall.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(HealthComponent))]
    public class CreatureAI : MonoBehaviour
    {
        [Header("Archetype & Boss UI")]
        [SerializeField] private CreatureArchetype archetype = CreatureArchetype.AbnormalWolf;
        [SerializeField] private string displayName = "Abnormal Wolf";
        [SerializeField] private bool showBossBar;
        [SerializeField] private EncounterZoneHook encounterHook;

        [Header("Senses & Leash")]
        [SerializeField] private float detectionRange = 18f;
        [SerializeField] private float leashRadius = 42f;
        [SerializeField] private float patrolSpeed = 2.1f;
        [SerializeField] private float chaseSpeed = 6.2f;

        [Header("Combat Projectiles")]
        [SerializeField] private GameObject thrownDebrisPrefab;

        private NavMeshAgent _agent;
        private HealthComponent _health;
        private Animator _animator;
        private Collider _mainCollider;
        private Transform _playerTr;
        private ChrisThirdPersonController _playerCtrl;
        private PlayerSurvivalSystem _playerSurv;

        private Vector3 _spawnPos;
        private Quaternion _spawnRot;
        private bool _aggro;
        private bool _isAttacking;
        private bool _hasRoared;
        private float _primaryCd;
        private float _specialCd;
        private float _throwCd;
        private float _patrolTimer;
        private float _staggerTimer;
        private float _werewolfHintTimer;
        private Vector3 _patrolTarget;
        private Coroutine _activeAttackRoutine;
        private AudioClip _roarClip;
        private AudioClip _hitClip;

        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private static readonly int HashRoar = Animator.StringToHash("Roar");
        private static readonly int HashAttack1 = Animator.StringToHash("Attack1");
        private static readonly int HashAttack2 = Animator.StringToHash("Attack2");
        private static readonly int HashAttack3 = Animator.StringToHash("Attack3");
        private static readonly int HashHit = Animator.StringToHash("Hit");
        private static readonly int HashIsDead = Animator.StringToHash("IsDead");

        public CreatureArchetype Archetype => archetype;

        public void Configure(
            CreatureArchetype type,
            string title,
            bool bossBar,
            float maxHp,
            float detectRange,
            float maxLeash,
            float patrolSpd,
            float chaseSpd,
            EncounterZoneHook hook,
            GameObject debrisPrefab = null)
        {
            archetype = type;
            displayName = title;
            showBossBar = bossBar;
            detectionRange = detectRange;
            leashRadius = maxLeash;
            patrolSpeed = patrolSpd;
            chaseSpeed = chaseSpd;
            encounterHook = hook;
            if (debrisPrefab != null) thrownDebrisPrefab = debrisPrefab;

            HealthComponent hp = GetComponent<HealthComponent>();
            if (hp != null) hp.Configure(maxHp);
        }

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _health = GetComponent<HealthComponent>();
            _animator = GetComponentInChildren<Animator>(true);
            _mainCollider = GetComponent<Collider>();
            _spawnPos = transform.position;
            _spawnRot = transform.rotation;

            if (_animator != null)
            {
                _animator.applyRootMotion = false;
            }

            _roarClip = BuildRoarClip(archetype == CreatureArchetype.SubjectZero ? 54f : archetype == CreatureArchetype.MutatedBear ? 68f : 92f);
            _hitClip = BuildRoarClip(155f, 0.14f);

            _health.DamageFilter = FilterIncomingDamage;
            _health.OnDamagedDetailed += HandleDamagedDetailed;
            _health.OnDied += HandleDied;
        }

        private void Start()
        {
            FindPlayerLinks();
            if (_agent != null && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 5f, NavMesh.AllAreas))
            {
                _agent.Warp(hit.position);
                _spawnPos = hit.position;
            }
            _patrolTarget = _spawnPos;
        }

        private void OnDestroy()
        {
            if (_health != null)
            {
                _health.OnDamagedDetailed -= HandleDamagedDetailed;
                _health.OnDied -= HandleDied;
            }
            if (showBossBar)
            {
                SurvivalHUD.Instance?.HideBossHealth(this);
            }
        }

        public void ActivateFromEncounter()
        {
            if (_health.IsDead) return;
            FindPlayerLinks();
            if (!_aggro)
            {
                BeginAggro();
            }
        }

        public void ResetCreature()
        {
            if (_activeAttackRoutine != null)
            {
                StopCoroutine(_activeAttackRoutine);
                _activeAttackRoutine = null;
            }

            _aggro = false;
            _isAttacking = false;
            _hasRoared = false;
            _primaryCd = 0f;
            _specialCd = 0f;
            _throwCd = 0f;
            _staggerTimer = 0f;

            _health.ResetFullHealth();
            if (_mainCollider != null) _mainCollider.enabled = true;

            if (_agent != null)
            {
                _agent.enabled = true;
                _agent.isStopped = false;
                _agent.Warp(_spawnPos);
                _agent.ResetPath();
            }
            transform.SetPositionAndRotation(_spawnPos, _spawnRot);

            if (_animator != null)
            {
                _animator.SetBool(HashIsDead, false);
                _animator.SetFloat(HashSpeed, 0f);
                _animator.Rebind();
                _animator.Update(0f);
            }

            if (showBossBar)
            {
                SurvivalHUD.Instance?.HideBossHealth(this);
            }
        }

        private void Update()
        {
            if (_health.IsDead) return;
            if (_playerTr == null) FindPlayerLinks();

            if (_primaryCd > 0f) _primaryCd -= Time.deltaTime;
            if (_specialCd > 0f) _specialCd -= Time.deltaTime;
            if (_throwCd > 0f) _throwCd -= Time.deltaTime;
            if (_werewolfHintTimer > 0f) _werewolfHintTimer -= Time.deltaTime;

            if (_staggerTimer > 0f)
            {
                _staggerTimer -= Time.deltaTime;
                if (_agent != null && _agent.enabled) _agent.isStopped = true;
                UpdateAnimatorSpeed(0f);
                return;
            }

            if (_playerSurv != null && _playerSurv.IsDead)
            {
                if (_aggro)
                {
                    _aggro = false;
                    if (showBossBar) SurvivalHUD.Instance?.HideBossHealth(this);
                }
                IdleOrPatrol();
                return;
            }

            if (_isAttacking) return;

            float distToPlayer = _playerTr != null ? Vector3.Distance(transform.position, _playerTr.position) : 999f;
            float distFromHome = Vector3.Distance(transform.position, _spawnPos);

            if (!_aggro && distToPlayer <= detectionRange)
            {
                BeginAggro();
                encounterHook?.ForceTriggerFromCombat();
            }
            else if (_aggro && distFromHome > leashRadius && distToPlayer > detectionRange * 1.35f)
            {
                _aggro = false;
                if (showBossBar) SurvivalHUD.Instance?.HideBossHealth(this);
            }

            if (_aggro && _playerTr != null)
            {
                RunCombatBehavior(distToPlayer);
            }
            else
            {
                IdleOrPatrol();
            }
        }

        private void BeginAggro()
        {
            _aggro = true;
            if (showBossBar)
            {
                SurvivalHUD.Instance?.ShowBossHealth(this, displayName, _health.CurrentHealth, _health.MaxHealth);
            }
            if (!_hasRoared)
            {
                _hasRoared = true;
                if (archetype == CreatureArchetype.Werewolf || archetype == CreatureArchetype.MutatedBear || archetype == CreatureArchetype.SubjectZero)
                {
                    if (_animator != null) _animator.SetTrigger(HashRoar);
                    if (_roarClip != null) AudioSource.PlayClipAtPoint(_roarClip, transform.position + Vector3.up * 1.6f, 0.78f);
                }
            }
        }

        private void IdleOrPatrol()
        {
            if (_agent == null || !_agent.enabled) return;

            _agent.speed = patrolSpeed;
            _agent.isStopped = false;
            _patrolTimer -= Time.deltaTime;
            if (_patrolTimer <= 0f || (!_agent.pathPending && _agent.remainingDistance < 0.7f))
            {
                _patrolTimer = Random.Range(3.2f, 6.0f);
                Vector2 offset = Random.insideUnitCircle * 5.5f;
                Vector3 cand = _spawnPos + new Vector3(offset.x, 0f, offset.y);
                if (NavMesh.SamplePosition(cand, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                {
                    _patrolTarget = hit.position;
                    _agent.SetDestination(_patrolTarget);
                }
            }

            float norm = _agent.velocity.magnitude / Mathf.Max(0.5f, chaseSpeed);
            UpdateAnimatorSpeed(Mathf.Clamp(norm, 0f, 0.45f));
        }

        private void RunCombatBehavior(float dist)
        {
            if (_agent == null || !_agent.enabled) return;

            switch (archetype)
            {
                case CreatureArchetype.AbnormalWolf:
                    if (dist >= 3.8f && dist <= 7.5f && _specialCd <= 0f && HasClearSightToPlayer())
                    {
                        _activeAttackRoutine = StartCoroutine(WolfJumpBiteRoutine());
                        return;
                    }
                    if (dist <= 2.25f && _primaryCd <= 0f)
                    {
                        _activeAttackRoutine = StartCoroutine(SimpleMeleeRoutine(
                            triggerHash: HashAttack1,
                            windupSec: 0.24f,
                            recoverSec: 0.42f,
                            cooldown: 1.30f,
                            reach: 2.55f,
                            damage: 12f,
                            knockbackForce: 2.0f,
                            shakeIntensity: 0.14f,
                            lungeDist: 0.85f));
                        return;
                    }
                    break;

                case CreatureArchetype.MutatedBear:
                    if (dist <= 3.15f && _specialCd <= 0f)
                    {
                        // Alternating Deadly Bite lunge!
                        _activeAttackRoutine = StartCoroutine(BearDeadlyBiteRoutine());
                        return;
                    }
                    if (dist <= 3.25f && _primaryCd <= 0f)
                    {
                        // Heavy Arm Swipe arc
                        _activeAttackRoutine = StartCoroutine(SimpleMeleeRoutine(
                            triggerHash: HashAttack1,
                            windupSec: 0.36f,
                            recoverSec: 0.56f,
                            cooldown: 1.85f,
                            reach: 3.45f,
                            damage: 24f,
                            knockbackForce: 6.5f,
                            shakeIntensity: 0.28f,
                            lungeDist: 0.55f));
                        return;
                    }
                    break;

                case CreatureArchetype.Werewolf:
                    if (dist <= 2.65f && _primaryCd <= 0f)
                    {
                        _activeAttackRoutine = StartCoroutine(SimpleMeleeRoutine(
                            triggerHash: HashAttack1,
                            windupSec: 0.26f,
                            recoverSec: 0.48f,
                            cooldown: 1.40f,
                            reach: 2.95f,
                            damage: 22f,
                            knockbackForce: 4.5f,
                            shakeIntensity: 0.22f,
                            lungeDist: 0.90f));
                        return;
                    }
                    break;

                case CreatureArchetype.SubjectZero:
                    if (dist <= 3.25f && _specialCd <= 0f)
                    {
                        _activeAttackRoutine = StartCoroutine(SubjectZeroGrabAndThrowPlayerRoutine());
                        return;
                    }
                    if (dist <= 3.10f && _primaryCd <= 0f)
                    {
                        _activeAttackRoutine = StartCoroutine(SimpleMeleeRoutine(
                            triggerHash: HashAttack1,
                            windupSec: 0.42f,
                            recoverSec: 0.65f,
                            cooldown: 2.20f,
                            reach: 3.35f,
                            damage: 28f,
                            knockbackForce: 5.5f,
                            shakeIntensity: 0.32f,
                            lungeDist: 0.45f));
                        return;
                    }
                    if (dist >= 7.5f && dist <= 24f && _throwCd <= 0f && HasClearSightToPlayer())
                    {
                        _activeAttackRoutine = StartCoroutine(SubjectZeroThrowObjectRoutine());
                        return;
                    }
                    break;
            }

            _agent.isStopped = false;
            _agent.speed = chaseSpeed;
            _agent.SetDestination(_playerTr.position);
            FacePlayerSmooth(10f);

            float normSpd = _agent.velocity.magnitude / Mathf.Max(0.5f, chaseSpeed);
            UpdateAnimatorSpeed(Mathf.Clamp01(Mathf.Max(0.45f, normSpd)));
        }

        private IEnumerator WolfJumpBiteRoutine()
        {
            _isAttacking = true;
            _specialCd = 4.5f;
            _primaryCd = 1.1f;

            if (_agent != null && _agent.enabled) _agent.isStopped = true;
            UpdateAnimatorSpeed(0f);

            // Brief crouch telegraph
            float t = 0f;
            while (t < 0.28f)
            {
                t += Time.deltaTime;
                FacePlayerSmooth(16f);
                yield return null;
            }

            if (_animator != null) _animator.SetTrigger(HashAttack2);
            if (_roarClip != null) AudioSource.PlayClipAtPoint(_roarClip, transform.position + Vector3.up, 0.65f);

            Vector3 startPos = transform.position;
            Vector3 toTarget = _playerTr != null ? (_playerTr.position - startPos) : transform.forward * 4f;
            toTarget.y = 0f;
            float jumpDist = Mathf.Clamp(toTarget.magnitude - 0.8f, 2.2f, 6.2f);
            Vector3 dir = toTarget.sqrMagnitude > 0.01f ? toTarget.normalized : transform.forward;
            Vector3 desiredEnd = startPos + dir * jumpDist;
            if (NavMesh.Raycast(startPos, desiredEnd, out NavMeshHit navBlock, NavMesh.AllAreas))
            {
                desiredEnd = navBlock.position - dir * 0.4f;
            }
            else if (NavMesh.SamplePosition(desiredEnd, out NavMeshHit navHit, 2.0f, NavMesh.AllAreas))
            {
                desiredEnd = navHit.position;
            }

            if (_agent != null && _agent.enabled) _agent.enabled = false;

            const float leapDur = 0.50f;
            float elapsed = 0f;
            bool dealtDamage = false;
            while (elapsed < leapDur && !_health.IsDead)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / leapDur);
                Vector3 pos = Vector3.Lerp(startPos, desiredEnd, u);
                pos.y += Mathf.Sin(u * Mathf.PI) * 1.15f;
                transform.position = pos;

                if (!dealtDamage && u >= 0.65f && _playerTr != null)
                {
                    if (Vector3.Distance(transform.position, _playerTr.position) <= 2.35f)
                    {
                        dealtDamage = true;
                        ApplyDamageToPlayer(18f, dir * 3.8f + Vector3.up * 1.2f, 0.24f);
                    }
                }
                yield return null;
            }

            if (_agent != null && !_health.IsDead)
            {
                _agent.enabled = true;
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit landHit, 3.0f, NavMesh.AllAreas))
                {
                    _agent.Warp(landHit.position);
                }
                _agent.isStopped = false;
            }

            yield return new WaitForSeconds(0.24f);
            _isAttacking = false;
        }

        private IEnumerator BearDeadlyBiteRoutine()
        {
            _isAttacking = true;
            _specialCd = 5.2f;
            _primaryCd = 1.6f;

            if (_agent != null && _agent.enabled) _agent.isStopped = true;
            UpdateAnimatorSpeed(0f);

            if (_animator != null) _animator.SetTrigger(HashRoar);
            if (_roarClip != null) AudioSource.PlayClipAtPoint(_roarClip, transform.position + Vector3.up * 1.6f, 0.78f);

            float t = 0f;
            while (t < 0.45f)
            {
                t += Time.deltaTime;
                FacePlayerSmooth(12f);
                yield return null;
            }

            if (_animator != null) _animator.SetTrigger(HashAttack2);
            yield return StartCoroutine(LungeForwardRoutine(1.35f, 0.22f));

            if (!_health.IsDead && _playerTr != null && Vector3.Distance(transform.position, _playerTr.position) <= 2.75f)
            {
                Vector3 dir = (_playerTr.position - transform.position);
                dir.y = 0f;
                dir = dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
                ApplyDamageToPlayer(36f, dir * 4.5f + Vector3.up * 1.4f, 0.34f);
            }

            yield return new WaitForSeconds(0.55f);
            if (_agent != null && _agent.enabled) _agent.isStopped = false;
            _isAttacking = false;
        }

        private IEnumerator SubjectZeroThrowObjectRoutine()
        {
            _isAttacking = true;
            _throwCd = 5.5f;

            if (_agent != null && _agent.enabled) _agent.isStopped = true;
            UpdateAnimatorSpeed(0f);

            if (_animator != null) _animator.SetTrigger(HashAttack2);
            float t = 0f;
            while (t < 0.46f)
            {
                t += Time.deltaTime;
                FacePlayerSmooth(10f);
                yield return null;
            }

            if (!_health.IsDead && _playerTr != null)
            {
                Vector3 origin = transform.position + Vector3.up * 2.15f + transform.right * 0.55f + transform.forward * 0.65f;
                Vector3 targetPos = _playerTr.position + Vector3.up * 1.05f;
                Vector3 toT = targetPos - origin;
                float dist = toT.magnitude;
                float speed = 20f;
                float flightTime = dist / speed;
                // Compensate for -14 gravity in BossThrownObject
                Vector3 launchVel = (toT / Mathf.Max(0.15f, flightTime)) + Vector3.up * (0.5f * 14.0f * flightTime);

                GameObject debris = thrownDebrisPrefab != null
                    ? Instantiate(thrownDebrisPrefab, origin, Quaternion.identity)
                    : GameObject.CreatePrimitive(PrimitiveType.Cube);
                debris.name = "SubjectZero_ThrownDebris";
                BossThrownObject proj = debris.GetComponent<BossThrownObject>() ?? debris.AddComponent<BossThrownObject>();
                proj.Launch(launchVel, gameObject, 24f);
            }

            yield return new WaitForSeconds(0.50f);
            if (_agent != null && _agent.enabled) _agent.isStopped = false;
            _isAttacking = false;
        }

        private IEnumerator SubjectZeroGrabAndThrowPlayerRoutine()
        {
            _isAttacking = true;
            _specialCd = 8.0f;
            _primaryCd = 2.0f;

            if (_agent != null && _agent.enabled) _agent.isStopped = true;
            UpdateAnimatorSpeed(0f);

            if (_animator != null) _animator.SetTrigger(HashRoar);
            if (_roarClip != null) AudioSource.PlayClipAtPoint(_roarClip, transform.position + Vector3.up * 2.0f, 0.85f);
            SurvivalHUD.Instance?.ShowToast("Subject Zero lunges to grab you \u2014 DODGE BACK!", 1.8f);

            float t = 0f;
            while (t < 0.50f)
            {
                t += Time.deltaTime;
                FacePlayerSmooth(12f);
                yield return null;
            }

            if (_animator != null) _animator.SetTrigger(HashAttack3);
            yield return new WaitForSeconds(0.20f);

            if (!_health.IsDead && _playerTr != null && Vector3.Distance(transform.position, _playerTr.position) <= 3.55f)
            {
                Vector3 away = _playerTr.position - transform.position;
                away.y = 0f;
                away = away.sqrMagnitude > 0.001f ? away.normalized : transform.forward;
                ApplyDamageToPlayer(22f, away * 13.0f + Vector3.up * 5.5f, 0.42f);
                SurvivalHUD.Instance?.ShowToast("HURLED ACROSS THE REACTOR HALL!", 1.8f);
            }

            yield return new WaitForSeconds(0.70f);
            if (_agent != null && _agent.enabled) _agent.isStopped = false;
            _isAttacking = false;
        }

        private IEnumerator SimpleMeleeRoutine(
            int triggerHash,
            float windupSec,
            float recoverSec,
            float cooldown,
            float reach,
            float damage,
            float knockbackForce,
            float shakeIntensity,
            float lungeDist)
        {
            _isAttacking = true;
            _primaryCd = cooldown;

            if (_agent != null && _agent.enabled) _agent.isStopped = true;
            UpdateAnimatorSpeed(0f);

            if (_animator != null) _animator.SetTrigger(triggerHash);

            float t = 0f;
            while (t < windupSec * 0.65f)
            {
                t += Time.deltaTime;
                FacePlayerSmooth(14f);
                yield return null;
            }

            if (lungeDist > 0.05f)
            {
                yield return StartCoroutine(LungeForwardRoutine(lungeDist, windupSec * 0.35f));
            }
            else
            {
                yield return new WaitForSeconds(windupSec * 0.35f);
            }

            if (!_health.IsDead && _playerTr != null && Vector3.Distance(transform.position, _playerTr.position) <= reach)
            {
                Vector3 dir = _playerTr.position - transform.position;
                dir.y = 0f;
                dir = dir.sqrMagnitude > 0.001f ? dir.normalized : transform.forward;
                ApplyDamageToPlayer(damage, dir * knockbackForce + Vector3.up * 1.6f, shakeIntensity);
            }

            yield return new WaitForSeconds(recoverSec);
            if (_agent != null && _agent.enabled) _agent.isStopped = false;
            _isAttacking = false;
        }

        private IEnumerator LungeForwardRoutine(float dist, float dur)
        {
            if (dur <= 0.02f) yield break;
            float elapsed = 0f;
            Vector3 dir = transform.forward;
            dir.y = 0f;
            dir.Normalize();

            while (elapsed < dur && !_health.IsDead)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                Vector3 step = dir * (dist * (dt / dur));
                if (_agent != null && _agent.enabled)
                {
                    _agent.Move(step);
                }
                yield return null;
            }
        }

        private float FilterIncomingDamage(float amount, DamageType type, GameObject attacker, Vector3 hitPoint)
        {
            if (archetype != CreatureArchetype.Werewolf) return amount;

            if (type == DamageType.Melee || type == DamageType.Stone)
            {
                if (_werewolfHintTimer <= 0f)
                {
                    _werewolfHintTimer = 3.2f;
                    SurvivalHUD.Instance?.ShowToast("Too ferocious up close \u2014 keep distance and shoot with Pistol or Rifle!", 3.5f);
                }
                TriggerWerewolfRetaliation();
                return amount * 0.15f;
            }

            if (type == DamageType.Rifle)
            {
                _staggerTimer = Mathf.Max(_staggerTimer, 0.45f);
                return amount * 1.25f;
            }

            return amount;
        }

        private void TriggerWerewolfRetaliation()
        {
            if (_health.IsDead || _playerTr == null || _primaryCd > 0.85f) return;
            _primaryCd = 1.25f;
            if (_animator != null) _animator.SetTrigger(HashAttack2);
            if (Vector3.Distance(transform.position, _playerTr.position) <= 3.3f)
            {
                Vector3 away = (_playerTr.position - transform.position);
                away.y = 0f;
                away = away.sqrMagnitude > 0.001f ? away.normalized : transform.forward;
                ApplyDamageToPlayer(16f, away * 7.5f + Vector3.up * 2.2f, 0.30f);
            }
        }

        private void HandleDamagedDetailed(float amount, DamageType type, GameObject attacker, Vector3 hitPoint, Vector3 hitDir)
        {
            if (!_aggro)
            {
                BeginAggro();
                encounterHook?.ForceTriggerFromCombat();
            }

            if (showBossBar)
            {
                SurvivalHUD.Instance?.ShowBossHealth(this, displayName, _health.CurrentHealth, _health.MaxHealth);
            }

            if (_animator != null && !_isAttacking)
            {
                _animator.SetTrigger(HashHit);
            }
            if (_hitClip != null)
            {
                AudioSource.PlayClipAtPoint(_hitClip, transform.position + Vector3.up * 1.2f, 0.45f);
            }

            // Hunting Rifle delivers strong impact pushback
            if (type == DamageType.Rifle && _agent != null && _agent.enabled)
            {
                Vector3 flatPush = new Vector3(hitDir.x, 0f, hitDir.z);
                if (flatPush.sqrMagnitude > 0.001f)
                {
                    _agent.Move(flatPush.normalized * 0.65f);
                }
            }
        }

        private void HandleDied(GameObject killer)
        {
            if (_activeAttackRoutine != null)
            {
                StopCoroutine(_activeAttackRoutine);
                _activeAttackRoutine = null;
            }

            _isAttacking = false;
            if (_agent != null && _agent.enabled)
            {
                _agent.isStopped = true;
                _agent.enabled = false;
            }
            if (_mainCollider != null) _mainCollider.enabled = false;

            if (_animator != null)
            {
                _animator.SetFloat(HashSpeed, 0f);
                _animator.SetBool(HashIsDead, true);
            }

            if (showBossBar)
            {
                SurvivalHUD.Instance?.HideBossHealth(this);
            }

            encounterHook?.NotifyCreatureDied(this);
        }

        private void ApplyDamageToPlayer(float damage, Vector3 knockbackVel, float shakeIntensity)
        {
            if (_playerSurv == null || _playerSurv.IsDead) return;
            _playerSurv.TakeDamage(damage, triggerHitAnim: true);
            _playerCtrl?.ApplyKnockback(knockbackVel);
            if (Camera.main != null && shakeIntensity > 0.01f)
            {
                Camera.main.GetComponent<ThirdPersonCameraRig>()?.TriggerScreenShake(shakeIntensity, 0.28f);
            }
        }

        private bool HasClearSightToPlayer()
        {
            if (_playerTr == null) return false;
            Vector3 from = transform.position + Vector3.up * 1.25f;
            Vector3 to = _playerTr.position + Vector3.up * 1.15f;
            Vector3 delta = to - from;
            float dist = delta.magnitude;
            if (dist < 0.2f) return true;
            if (Physics.Raycast(from, delta / dist, out RaycastHit hit, dist, ~0, QueryTriggerInteraction.Ignore))
            {
                return hit.collider.CompareTag("Player") || hit.collider.GetComponentInParent<PlayerSurvivalSystem>() != null;
            }
            return true;
        }

        private void FacePlayerSmooth(float speed)
        {
            if (_playerTr == null) return;
            Vector3 d = _playerTr.position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.001f)
            {
                Quaternion target = Quaternion.LookRotation(d.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, target, 1f - Mathf.Exp(-speed * Time.deltaTime));
            }
        }

        private void UpdateAnimatorSpeed(float normSpeed)
        {
            if (_animator == null) return;
            _animator.SetFloat(HashSpeed, normSpeed, 0.12f, Time.deltaTime);
        }

        private void FindPlayerLinks()
        {
            if (_playerTr != null) return;
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null)
            {
                _playerTr = p.transform;
                _playerCtrl = p.GetComponent<ChrisThirdPersonController>();
                _playerSurv = p.GetComponent<PlayerSurvivalSystem>();
            }
        }

        private static AudioClip BuildRoarClip(float pitchHz, float dur = 0.55f)
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            uint seed = 918273u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = i / (float)n;
                seed = seed * 1664525u + 1013904223u;
                float noise = (((seed & 0xFFFF) / 32768f) - 1f) * 0.28f;
                float env = Mathf.Sin(Mathf.PI * u);
                float tone = Mathf.Sin(2f * Mathf.PI * pitchHz * (1f - 0.18f * u) * t)
                           + 0.45f * Mathf.Sin(2f * Mathf.PI * pitchHz * 1.48f * t);
                data[i] = Mathf.Clamp((tone * 0.55f + noise) * env * 0.48f, -0.95f, 0.95f);
            }
            AudioClip clip = AudioClip.Create("CreatureGrowl", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
