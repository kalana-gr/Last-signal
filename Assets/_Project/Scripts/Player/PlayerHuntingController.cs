using LastSignal.Combat;
using LastSignal.Inventory;
using LastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.Player
{
    /// <summary>
    /// Handles early-survival hunting & close combat for Dr. Chris Mercer:
    /// - [G] anytime or Left-Click when unarmed throws a stone toward the center crosshair (25 dmg).
    /// - Left-Click with Survival Knife equipped slashes in a 2.4m forward cone (35 dmg).
    /// </summary>
    public class PlayerHuntingController : MonoBehaviour
    {
        [Header("Links")]
        [SerializeField] private ChrisThirdPersonController controller;
        [SerializeField] private PlayerInventory inventory;
        [SerializeField] private Material stoneMaterial;

        [Header("Stone Throw")]
        [SerializeField] private float stoneSpeed = 22f;
        [SerializeField] private float stoneDamage = 25f;
        [SerializeField] private float throwCooldown = 0.65f;

        [Header("Survival Knife Melee")]
        [SerializeField] private float knifeRange = 2.4f;
        [SerializeField] private float knifeConeDeg = 65f;
        [SerializeField] private float knifeDamage = 35f;
        [SerializeField] private float knifeCooldown = 0.55f;

        private float _throwTimer;
        private float _knifeTimer;
        private AudioClip _whooshClip;
        private readonly Collider[] _meleeHits = new Collider[16];

        public void SetStoneMaterial(Material mat) => stoneMaterial = mat;

        private void Awake()
        {
            if (controller == null) controller = GetComponent<ChrisThirdPersonController>();
            if (inventory == null) inventory = GetComponent<PlayerInventory>();
            _whooshClip = BuildWhooshClip();
        }

        private void Update()
        {
            if (_throwTimer > 0f) _throwTimer -= Time.deltaTime;
            if (_knifeTimer > 0f) _knifeTimer -= Time.deltaTime;

            if (controller == null || controller.IsPaused || controller.IsDead) return;
            if (SurvivalHUD.Instance != null && SurvivalHUD.Instance.IsAnyModalOpen) return;
            if (Cursor.lockState != CursorLockMode.Locked) return;

            bool gPressed = Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame;
            bool leftClick = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

            if (gPressed && _throwTimer <= 0f)
            {
                ThrowStone();
                return;
            }

            if (leftClick)
            {
                WeaponSlot slot = inventory != null ? inventory.EquippedWeapon : WeaponSlot.None;
                if (slot == WeaponSlot.None && _throwTimer <= 0f)
                {
                    ThrowStone();
                }
                else if (slot == WeaponSlot.Knife && _knifeTimer <= 0f)
                {
                    SlashKnife();
                }
            }
        }

        private void ThrowStone()
        {
            _throwTimer = throwCooldown;
            controller.TriggerThrowAnimation();
            if (_whooshClip != null) AudioSource.PlayClipAtPoint(_whooshClip, transform.position + Vector3.up * 1.4f, 0.45f);

            Vector3 spawnPos = transform.position + Vector3.up * 1.48f + transform.right * 0.24f + transform.forward * 0.45f;
            Vector3 aimPoint = spawnPos + transform.forward * 24f;

            Camera cam = Camera.main;
            if (cam != null)
            {
                Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                aimPoint = Physics.Raycast(ray, out RaycastHit hit, 55f, ~0, QueryTriggerInteraction.Ignore)
                    ? hit.point
                    : ray.GetPoint(28f);

                Vector3 flatAim = aimPoint - transform.position;
                flatAim.y = 0f;
                if (flatAim.sqrMagnitude > 0.01f && controller.CurrentMoveMode == PlayerMoveMode.Idle)
                {
                    transform.rotation = Quaternion.LookRotation(flatAim.normalized, Vector3.up);
                }
            }

            Vector3 dir = (aimPoint - spawnPos).normalized;
            // Slight upward arc compensation for gravity
            dir = (dir + Vector3.up * 0.055f).normalized;

            GameObject stone = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            stone.name = "Thrown_Stone";
            stone.transform.position = spawnPos;
            stone.transform.localScale = new Vector3(0.11f, 0.09f, 0.12f);
            Collider col = stone.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer r = stone.GetComponent<Renderer>();
            if (r != null && stoneMaterial != null) r.sharedMaterial = stoneMaterial;

            ThrownStoneProjectile proj = stone.AddComponent<ThrownStoneProjectile>();
            proj.Launch(dir * stoneSpeed, gameObject, stoneDamage);
        }

        private void SlashKnife()
        {
            _knifeTimer = knifeCooldown;
            controller.TriggerMeleeAnimation();
            if (_whooshClip != null) AudioSource.PlayClipAtPoint(_whooshClip, transform.position + Vector3.up * 1.3f, 0.55f);

            Vector3 origin = transform.position + Vector3.up * 0.9f;
            int count = Physics.OverlapSphereNonAlloc(origin + transform.forward * 0.9f, knifeRange, _meleeHits, ~0, QueryTriggerInteraction.Ignore);

            bool anyHit = false;
            bool anyKill = false;
            float cosThresh = Mathf.Cos(knifeConeDeg * Mathf.Deg2Rad);

            for (int i = 0; i < count; i++)
            {
                Collider c = _meleeHits[i];
                if (c == null || c.gameObject == gameObject || c.transform.IsChildOf(transform)) continue;

                HealthComponent hp = c.GetComponent<HealthComponent>();
                if (hp == null) hp = c.GetComponentInParent<HealthComponent>();
                if (hp == null || hp.IsDead) continue;

                Vector3 toTarget = c.bounds.center - transform.position;
                Vector3 toFlat = new Vector3(toTarget.x, 0f, toTarget.z);
                float dist = toTarget.magnitude;
                if (dist > knifeRange + 0.45f) continue;

                if (toFlat.sqrMagnitude > 0.04f && Vector3.Dot(transform.forward, toFlat.normalized) < cosThresh && dist > 0.9f)
                {
                    continue;
                }

                if (hp.TakeDamage(knifeDamage, gameObject))
                {
                    anyHit = true;
                    if (hp.IsDead) anyKill = true;
                }
            }

            if (anyHit)
            {
                SurvivalHUD.Instance?.FlashHitmarker(anyKill);
            }
        }

        private static AudioClip BuildWhooshClip()
        {
            const int sr = 22050;
            const float dur = 0.14f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)n;
                float env = Mathf.Sin(Mathf.PI * u);
                float freq = Mathf.Lerp(320f, 140f, u);
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * (i / (float)sr)) * env * 0.25f;
            }
            AudioClip clip = AudioClip.Create("ActionWhoosh", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
