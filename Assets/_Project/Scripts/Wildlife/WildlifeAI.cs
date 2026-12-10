using LastSignal.Combat;
using LastSignal.Interaction;
using LastSignal.Inventory;
using LastSignal.Player;
using LastSignal.UI;
using UnityEngine;
using UnityEngine.AI;

namespace LastSignal.Wildlife
{
    public enum WildlifeSpecies
    {
        JungleRabbit,
        TropicalBird
    }

    /// <summary>
    /// NavMesh-driven grazing, fleeing, and procedural limb/wing animation for Kora Atoll wildlife.
    /// Drops a grounded WorldPickup for WildMeat on death.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(HealthComponent))]
    public class WildlifeAI : MonoBehaviour
    {
        [Header("Species & Loot")]
        [SerializeField] private WildlifeSpecies species = WildlifeSpecies.JungleRabbit;
        [SerializeField] private GameObject wildMeatPickupPrefab;

        [Header("Movement & Awareness")]
        [SerializeField] private float wanderSpeed = 1.65f;
        [SerializeField] private float fleeSpeed = 5.9f;
        [SerializeField] private float wanderRadius = 11f;
        [SerializeField] private float sprintAlertRange = 10.0f;
        [SerializeField] private float walkAlertRange = 4.2f;

        private static int _dropCounter;
        private NavMeshAgent _agent;
        private HealthComponent _health;
        private ChrisThirdPersonController _player;
        private Vector3 _homePos;
        private float _stateTimer;
        private float _fleeTimer;
        private float _animPhase;

        // Articulated child parts
        private Transform _body;
        private Transform _head;
        private Transform _earL;
        private Transform _earR;
        private Transform _legFL;
        private Transform _legFR;
        private Transform _legBL;
        private Transform _legBR;
        private Transform _wingL;
        private Transform _wingR;
        private Transform _tail;

        private Vector3 _bodyBasePos;
        private Quaternion _headBaseRot;
        private Quaternion _earLBaseRot;
        private Quaternion _earRBaseRot;
        private Quaternion _legFLBaseRot;
        private Quaternion _legFRBaseRot;
        private Quaternion _legBLBaseRot;
        private Quaternion _legBRBaseRot;
        private Quaternion _wingLBaseRot;
        private Quaternion _wingRBaseRot;

        public WildlifeSpecies Species => species;

        public void Configure(WildlifeSpecies sp, GameObject meatPrefab)
        {
            species = sp;
            wildMeatPickupPrefab = meatPrefab;
            wanderSpeed = sp == WildlifeSpecies.JungleRabbit ? 1.65f : 1.95f;
            fleeSpeed = sp == WildlifeSpecies.JungleRabbit ? 6.0f : 6.8f;
        }

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _health = GetComponent<HealthComponent>();
            _homePos = transform.position;
            _animPhase = Random.Range(0f, 6.28f);
            _stateTimer = Random.Range(0.5f, 3.0f);

            CacheRigBones();
            _health.OnDied += HandleDied;
        }

        private void Start()
        {
            GameObject playerGo = GameObject.FindGameObjectWithTag("Player");
            if (playerGo != null) _player = playerGo.GetComponent<ChrisThirdPersonController>();
        }

        private void OnDestroy()
        {
            if (_health != null) _health.OnDied -= HandleDied;
        }

        private void Update()
        {
            if (_health == null || _health.IsDead) return;

            CheckThreat();
            UpdateNavBehavior();
            UpdateProceduralAnimation();
        }

        private void CheckThreat()
        {
            if (_player == null || _player.IsDead) return;
            float dist = Vector3.Distance(transform.position, _player.transform.position);
            float alertDist = _player.CurrentMoveMode == PlayerMoveMode.Sprinting ? sprintAlertRange : walkAlertRange;

            if (dist <= alertDist)
            {
                _fleeTimer = 3.2f;
                Vector3 away = (transform.position - _player.transform.position);
                away.y = 0f;
                away = away.sqrMagnitude > 0.01f ? away.normalized : transform.forward;
                Vector3 target = transform.position + away * 14f;
                if (_agent != null && _agent.isOnNavMesh && NavMesh.SamplePosition(target, out NavMeshHit hit, 8f, NavMesh.AllAreas))
                {
                    _agent.speed = fleeSpeed;
                    _agent.SetDestination(hit.position);
                }
            }
        }

        private void UpdateNavBehavior()
        {
            if (_agent == null || !_agent.isOnNavMesh) return;

            if (_fleeTimer > 0f)
            {
                _fleeTimer -= Time.deltaTime;
                return;
            }

            _stateTimer -= Time.deltaTime;
            if (_stateTimer <= 0f)
            {
                if (_agent.remainingDistance <= 0.45f || !_agent.hasPath)
                {
                    _stateTimer = Random.Range(2.4f, 5.2f);
                    Vector2 rand = Random.insideUnitCircle * wanderRadius;
                    Vector3 dest = _homePos + new Vector3(rand.x, 0f, rand.y);
                    if (NavMesh.SamplePosition(dest, out NavMeshHit hit, 6f, NavMesh.AllAreas))
                    {
                        _agent.speed = wanderSpeed;
                        _agent.SetDestination(hit.position);
                    }
                }
                else
                {
                    _stateTimer = 1.2f;
                }
            }
        }

        private void UpdateProceduralAnimation()
        {
            float speed = _agent != null ? _agent.velocity.magnitude : 0f;
            bool moving = speed > 0.15f;
            float rate = _fleeTimer > 0f ? 14f : (moving ? 8.5f : 2.6f);
            _animPhase += Time.deltaTime * rate;

            if (species == WildlifeSpecies.JungleRabbit)
            {
                float hopY = moving ? Mathf.Abs(Mathf.Sin(_animPhase)) * (_fleeTimer > 0f ? 0.16f : 0.07f) : 0f;
                if (_body != null) _body.localPosition = _bodyBasePos + new Vector3(0f, hopY, 0f);

                float stride = moving ? Mathf.Sin(_animPhase) * (_fleeTimer > 0f ? 32f : 20f) : 0f;
                if (_legFL != null) _legFL.localRotation = _legFLBaseRot * Quaternion.Euler(stride, 0f, 0f);
                if (_legFR != null) _legFR.localRotation = _legFRBaseRot * Quaternion.Euler(stride, 0f, 0f);
                if (_legBL != null) _legBL.localRotation = _legBLBaseRot * Quaternion.Euler(-stride * 1.1f, 0f, 0f);
                if (_legBR != null) _legBR.localRotation = _legBRBaseRot * Quaternion.Euler(-stride * 1.1f, 0f, 0f);

                float earTwitch = Mathf.Sin(_animPhase * 1.3f) * (moving ? 10f : 5f);
                if (_earL != null) _earL.localRotation = _earLBaseRot * Quaternion.Euler(earTwitch, 0f, 0f);
                if (_earR != null) _earR.localRotation = _earRBaseRot * Quaternion.Euler(-earTwitch * 0.8f, 0f, 0f);
                if (_head != null)
                {
                    float peck = moving ? -stride * 0.25f : Mathf.Max(0f, Mathf.Sin(_animPhase * 0.9f)) * 14f;
                    _head.localRotation = _headBaseRot * Quaternion.Euler(peck, 0f, 0f);
                }
            }
            else
            {
                float flutterAmp = _fleeTimer > 0f ? 42f : (moving ? 22f : 4f);
                float flap = Mathf.Sin(_animPhase * (_fleeTimer > 0f ? 1.6f : 1.0f)) * flutterAmp;
                if (_wingL != null) _wingL.localRotation = _wingLBaseRot * Quaternion.Euler(0f, 0f, flap);
                if (_wingR != null) _wingR.localRotation = _wingRBaseRot * Quaternion.Euler(0f, 0f, -flap);

                float bobY = moving ? Mathf.Abs(Mathf.Sin(_animPhase)) * (_fleeTimer > 0f ? 0.14f : 0.05f) : 0f;
                if (_body != null) _body.localPosition = _bodyBasePos + new Vector3(0f, bobY, 0f);
                if (_head != null)
                {
                    float peck = moving ? 0f : (Mathf.Sin(_animPhase * 1.4f) > 0.7f ? 26f : 0f);
                    _head.localRotation = _headBaseRot * Quaternion.Euler(peck, 0f, 0f);
                }
            }
        }

        private void HandleDied(GameObject attacker)
        {
            if (_agent != null)
            {
                if (_agent.isOnNavMesh) _agent.isStopped = true;
                _agent.enabled = false;
            }
            foreach (Collider c in GetComponentsInChildren<Collider>(true)) c.enabled = false;

            if (wildMeatPickupPrefab != null)
            {
                Vector3 dropPos = transform.position;
                GameObject drop = Instantiate(wildMeatPickupPrefab, dropPos, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                drop.name = $"Drop_WildMeat_{species}";
                WorldPickup wp = drop.GetComponent<WorldPickup>();
                if (wp != null)
                {
                    wp.Configure(
                        $"Drop_WildMeat_{++_dropCounter}",
                        "Take Wild Game Meat (+30 Hunger)",
                        new[] { new ItemGrant(ItemId.WildMeat, 1) },
                        startLocked: false);
                }
            }

            string label = species == WildlifeSpecies.JungleRabbit ? "Jungle Rabbit" : "Tropical Bird";
            SurvivalHUD.Instance?.ShowToast($"HUNTED {label.ToUpperInvariant()} \u2014 WILD MEAT DROPPED", 3.0f);

            Destroy(gameObject, 0.35f);
        }

        private void CacheRigBones()
        {
            if (species == WildlifeSpecies.JungleRabbit)
            {
                _body = FindBone("Rabbit_Body");
                _head = FindBone("Rabbit_Head");
                _earL = FindBone("Rabbit_EarL");
                _earR = FindBone("Rabbit_EarR");
                _legFL = FindBone("Rabbit_LegFL");
                _legFR = FindBone("Rabbit_LegFR");
                _legBL = FindBone("Rabbit_LegBL");
                _legBR = FindBone("Rabbit_LegBR");
                _tail = FindBone("Rabbit_Tail");
            }
            else
            {
                _body = FindBone("Bird_Body");
                _head = FindBone("Bird_Head");
                _wingL = FindBone("Bird_WingL");
                _wingR = FindBone("Bird_WingR");
                _tail = FindBone("Bird_Tail");
            }

            if (_body != null) _bodyBasePos = _body.localPosition;
            if (_head != null) _headBaseRot = _head.localRotation;
            if (_earL != null) _earLBaseRot = _earL.localRotation;
            if (_earR != null) _earRBaseRot = _earR.localRotation;
            if (_legFL != null) _legFLBaseRot = _legFL.localRotation;
            if (_legFR != null) _legFRBaseRot = _legFR.localRotation;
            if (_legBL != null) _legBLBaseRot = _legBL.localRotation;
            if (_legBR != null) _legBRBaseRot = _legBR.localRotation;
            if (_wingL != null) _wingLBaseRot = _wingL.localRotation;
            if (_wingR != null) _wingRBaseRot = _wingR.localRotation;
        }

        private Transform FindBone(string boneName)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == boneName) return t;
            }
            return null;
        }
    }
}
