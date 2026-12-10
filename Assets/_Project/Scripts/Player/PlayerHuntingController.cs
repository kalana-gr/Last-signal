using LastSignal.Audio;
using LastSignal.Combat;
using LastSignal.Inventory;
using LastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.Player
{
    /// <summary>
    /// Unified combat & hunting controller for Dr. Chris Mercer:
    /// - RMB hold: Over-the-shoulder aiming (tighter FOV/offset + camera-aligned turning).
    /// - [G] anytime / LMB unarmed: Throw stone (25 dmg, DamageType.Stone).
    /// - [1] LMB: Survival Knife slash (35 dmg, 2.4m forward cone, DamageType.Melee).
    /// - [2] LMB: 9mm Service Pistol hitscan (34 dmg, 55m, 0.32s CD, consumes PistolAmmo).
    /// - [3] LMB: Hunting Rifle hitscan (80 dmg, 110m, 0.95s CD, consumes RifleAmmo).
    /// </summary>
    public class PlayerHuntingController : MonoBehaviour
    {
        [Header("Links")]
        [SerializeField] private ChrisThirdPersonController controller;
        [SerializeField] private PlayerInventory inventory;
        [SerializeField] private ThirdPersonCameraRig cameraRig;
        [SerializeField] private ChrisHandIKAndProps handProps;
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

        [Header("Firearms")]
        [SerializeField] private float pistolDamage = 34f;
        [SerializeField] private float pistolRange = 55f;
        [SerializeField] private float pistolCooldown = 0.32f;
        [SerializeField] private float rifleDamage = 80f;
        [SerializeField] private float rifleRange = 110f;
        [SerializeField] private float rifleCooldown = 0.95f;

        private float _throwTimer;
        private float _knifeTimer;
        private float _fireTimer;
        private AudioClip _whooshClip;
        private AudioClip _pistolShotClip;
        private AudioClip _rifleShotClip;
        private AudioClip _dryClickClip;
        private Material _urpUnlitTracerMat;
        private readonly Collider[] _meleeHits = new Collider[16];
        private readonly RaycastHit[] _shotHits = new RaycastHit[24];

        public void SetStoneMaterial(Material mat) => stoneMaterial = mat;

        public void WireCombatLinks(ChrisThirdPersonController ctrl, PlayerInventory inv, ThirdPersonCameraRig rig, ChrisHandIKAndProps ikProps, Material stoneMat)
        {
            controller = ctrl;
            inventory = inv;
            cameraRig = rig;
            handProps = ikProps;
            if (stoneMat != null) stoneMaterial = stoneMat;
        }

        private void Awake()
        {
            if (controller == null) controller = GetComponent<ChrisThirdPersonController>();
            if (inventory == null) inventory = GetComponent<PlayerInventory>();
            if (handProps == null) handProps = GetComponentInChildren<ChrisHandIKAndProps>(true);
            if (cameraRig == null && Camera.main != null) cameraRig = Camera.main.GetComponent<ThirdPersonCameraRig>();

            _whooshClip = BuildWhooshClip();
            _pistolShotClip = BuildGunshotClip("PistolShot", duration: 0.19f, baseFreq: 210f, crackNoise: 0.85f);
            _rifleShotClip = BuildGunshotClip("RifleShot", duration: 0.32f, baseFreq: 135f, crackNoise: 1.0f);
            _dryClickClip = BuildDryClickClip();

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (unlit != null)
            {
                _urpUnlitTracerMat = new Material(unlit);
                _urpUnlitTracerMat.color = new Color(1.0f, 0.86f, 0.42f, 1.0f);
            }
        }

        private void Update()
        {
            if (_throwTimer > 0f) _throwTimer -= Time.deltaTime;
            if (_knifeTimer > 0f) _knifeTimer -= Time.deltaTime;
            if (_fireTimer > 0f) _fireTimer -= Time.deltaTime;

            bool modalOpen = SurvivalHUD.Instance != null && SurvivalHUD.Instance.IsAnyModalOpen;
            if (controller == null || controller.IsPaused || controller.IsDead || modalOpen || Cursor.lockState != CursorLockMode.Locked)
            {
                controller?.SetAiming(false);
                return;
            }

            bool rmbAim = Mouse.current != null && Mouse.current.rightButton.isPressed;
            controller.SetAiming(rmbAim);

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
                else if (slot == WeaponSlot.Pistol && _fireTimer <= 0f)
                {
                    FireHitscanWeapon(isRifle: false);
                }
                else if (slot == WeaponSlot.Rifle && _fireTimer <= 0f)
                {
                    FireHitscanWeapon(isRifle: true);
                }
            }
        }

        private void ThrowStone()
        {
            _throwTimer = throwCooldown;
            controller.TriggerThrowAnimation();
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySfx3D(SfxId.StoneThrow, transform.position + Vector3.up * 1.4f, 0.65f, 2f, 20f, 0.94f, 1.06f);
            }
            else if (_whooshClip != null)
            {
                AudioSource.PlayClipAtPoint(_whooshClip, transform.position + Vector3.up * 1.4f, 0.45f);
            }

            Vector3 spawnPos = transform.position + Vector3.up * 1.48f + transform.right * 0.24f + transform.forward * 0.45f;
            Vector3 aimPoint = spawnPos + transform.forward * 24f;

            Camera cam = Camera.main;
            if (cam != null)
            {
                Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                aimPoint = FindBestCameraHitPoint(ray, 55f, fallbackDist: 28f);

                Vector3 flatAim = aimPoint - transform.position;
                flatAim.y = 0f;
                if (flatAim.sqrMagnitude > 0.01f && controller.CurrentMoveMode == PlayerMoveMode.Idle)
                {
                    transform.rotation = Quaternion.LookRotation(flatAim.normalized, Vector3.up);
                }
            }

            Vector3 dir = (aimPoint - spawnPos).normalized;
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
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySfx3D(SfxId.KnifeSlash, transform.position + Vector3.up * 1.3f, 0.72f, 2f, 18f, 0.94f, 1.06f);
            }
            else if (_whooshClip != null)
            {
                AudioSource.PlayClipAtPoint(_whooshClip, transform.position + Vector3.up * 1.3f, 0.55f);
            }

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

                Vector3 hitDir = toFlat.sqrMagnitude > 0.001f ? toFlat.normalized : transform.forward;
                if (hp.TakeDamage(knifeDamage, gameObject, DamageType.Melee, c.bounds.center, hitDir))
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

        private void FireHitscanWeapon(bool isRifle)
        {
            ItemId ammoId = isRifle ? ItemId.RifleAmmo : ItemId.PistolAmmo;
            if (inventory == null || !inventory.ConsumeItem(ammoId, 1))
            {
                _fireTimer = 0.25f;
                if (AudioManager.Instance != null)
                {
                    AudioManager.Instance.PlaySfx3D(SfxId.EmptyClick, transform.position + Vector3.up * 1.4f, 0.68f, 1.5f, 14f, 0.96f, 1.04f);
                }
                else if (_dryClickClip != null)
                {
                    AudioSource.PlayClipAtPoint(_dryClickClip, transform.position + Vector3.up * 1.4f, 0.5f);
                }
                SurvivalHUD.Instance?.ShowToast(isRifle ? "Out of .308 Rifle Ammo!" : "Out of 9mm Pistol Ammo!", 2.2f);
                return;
            }

            _fireTimer = isRifle ? rifleCooldown : pistolCooldown;
            float range = isRifle ? rifleRange : pistolRange;
            float damage = isRifle ? rifleDamage : pistolDamage;
            DamageType dmgType = isRifle ? DamageType.Rifle : DamageType.Pistol;

            // Align Chris cleanly to camera forward when shooting
            if (cameraRig != null)
            {
                Vector3 fwd = cameraRig.CameraForwardFlat;
                if (fwd.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
                cameraRig.AddRecoilKick(isRifle ? 2.8f : 1.1f, isRifle ? 0.55f : 0.30f);
            }

            controller.TriggerFireAnimation();

            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlaySfx3D(
                    isRifle ? SfxId.RifleShot : SfxId.PistolShot,
                    transform.position + Vector3.up * 1.45f,
                    isRifle ? 0.92f : 0.80f,
                    4f,
                    75f,
                    0.96f,
                    1.04f);
            }
            else
            {
                AudioClip shotClip = isRifle ? _rifleShotClip : _pistolShotClip;
                if (shotClip != null)
                {
                    AudioSource.PlayClipAtPoint(shotClip, transform.position + Vector3.up * 1.45f, isRifle ? 0.80f : 0.65f);
                }
            }

            Transform muzzleTr = handProps != null
                ? handProps.GetActiveMuzzle(isRifle ? WeaponSlot.Rifle : WeaponSlot.Pistol)
                : null;
            Vector3 muzzlePos = muzzleTr != null
                ? muzzleTr.position
                : (transform.position + Vector3.up * 1.45f + transform.forward * 0.6f + transform.right * 0.2f);

            Camera cam = Camera.main;
            Ray aimRay = cam != null
                ? cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
                : new Ray(transform.position + Vector3.up * 1.55f, transform.forward);

            bool hasHit = TryRaycastIgnoringOwner(aimRay, range, out RaycastHit bestHit);
            Vector3 endPoint = hasHit ? bestHit.point : aimRay.GetPoint(range);
            Vector3 shotDir = (endPoint - muzzlePos).normalized;

            SpawnMuzzleFlash(muzzlePos, isRifle);
            SpawnTracer(muzzlePos, endPoint, isRifle);

            if (hasHit)
            {
                HealthComponent hp = bestHit.collider.GetComponent<HealthComponent>();
                if (hp == null) hp = bestHit.collider.GetComponentInParent<HealthComponent>();

                bool hitCreature = hp != null && !hp.IsDead;
                SpawnImpactFX(bestHit.point, bestHit.normal, hitCreature);

                if (hitCreature)
                {
                    if (hp.TakeDamage(damage, gameObject, dmgType, bestHit.point, shotDir))
                    {
                        SurvivalHUD.Instance?.FlashHitmarker(hp.IsDead);
                    }
                }
            }
        }

        private Vector3 FindBestCameraHitPoint(Ray ray, float maxDist, float fallbackDist)
        {
            return TryRaycastIgnoringOwner(ray, maxDist, out RaycastHit best) ? best.point : ray.GetPoint(fallbackDist);
        }

        private bool TryRaycastIgnoringOwner(Ray ray, float maxDist, out RaycastHit bestHit)
        {
            int count = Physics.RaycastNonAlloc(ray, _shotHits, maxDist, ~0, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bestHit = default;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                Collider c = _shotHits[i].collider;
                if (c == null || c.gameObject == gameObject || c.transform.IsChildOf(transform)) continue;
                if (_shotHits[i].distance < bestDist)
                {
                    bestDist = _shotHits[i].distance;
                    bestHit = _shotHits[i];
                    found = true;
                }
            }
            return found;
        }

        private void SpawnMuzzleFlash(Vector3 pos, bool isRifle)
        {
            GameObject flash = new GameObject("MuzzleFlashFX");
            flash.transform.position = pos;

            Light pt = flash.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = new Color(1.0f, 0.78f, 0.36f);
            pt.range = isRifle ? 9.5f : 6.0f;
            pt.intensity = isRifle ? 6.5f : 4.0f;
            pt.shadows = LightShadows.None;

            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.transform.SetParent(flash.transform, false);
            orb.transform.localScale = Vector3.one * (isRifle ? 0.14f : 0.09f);
            Collider col = orb.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer r = orb.GetComponent<Renderer>();
            if (r != null && _urpUnlitTracerMat != null) r.sharedMaterial = _urpUnlitTracerMat;

            Destroy(flash, 0.06f);
        }

        private void SpawnTracer(Vector3 start, Vector3 end, bool isRifle)
        {
            GameObject go = new GameObject("BulletTracerFX");
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            lr.startWidth = isRifle ? 0.030f : 0.018f;
            lr.endWidth = 0.005f;
            lr.startColor = isRifle ? new Color(1.0f, 0.84f, 0.34f, 0.95f) : new Color(1.0f, 0.92f, 0.65f, 0.85f);
            lr.endColor = new Color(1.0f, 0.80f, 0.30f, 0.10f);
            if (_urpUnlitTracerMat != null) lr.sharedMaterial = _urpUnlitTracerMat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            Destroy(go, 0.075f);
        }

        private void SpawnImpactFX(Vector3 pos, Vector3 normal, bool isCreatureHit)
        {
            GameObject fx = new GameObject("BulletImpactFX");
            fx.transform.position = pos + normal * 0.02f;
            ParticleSystem ps = fx.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.22f;
            main.loop = false;
            main.startLifetime = 0.22f;
            main.startSpeed = isCreatureHit ? 3.2f : 4.8f;
            main.startSize = isCreatureHit ? 0.10f : 0.07f;
            main.startColor = isCreatureHit ? new Color(0.75f, 0.10f, 0.08f) : new Color(1.0f, 0.78f, 0.35f);
            main.gravityModifier = 0.5f;

            var em = ps.emission;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, isCreatureHit ? (short)10 : (short)8) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = 0.05f;

            ParticleSystemRenderer r = fx.GetComponent<ParticleSystemRenderer>();
            if (r != null && _urpUnlitTracerMat != null)
            {
                r.sharedMaterial = _urpUnlitTracerMat;
            }
            Destroy(fx, 0.55f);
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

        private static AudioClip BuildGunshotClip(string name, float duration, float baseFreq, float crackNoise)
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * duration);
            float[] data = new float[n];
            uint seed = 0x5A17C3u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                seed = seed * 1664525u + 1013904223u;
                float white = ((seed & 0xFFFF) / 32768f) - 1f;
                float env = Mathf.Exp(-t * (14f / duration * 0.22f));
                float punch = Mathf.Sin(2f * Mathf.PI * baseFreq * Mathf.Exp(-t * 18f) * t) * Mathf.Exp(-t * 28f);
                data[i] = Mathf.Clamp((white * crackNoise * 0.65f + punch * 0.75f) * env, -0.95f, 0.95f);
            }
            AudioClip clip = AudioClip.Create(name, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildDryClickClip()
        {
            const int sr = 22050;
            int n = Mathf.RoundToInt(sr * 0.04f);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                data[i] = Mathf.Sin(2f * Mathf.PI * 2200f * t) * Mathf.Exp(-t * 110f) * 0.35f;
            }
            AudioClip clip = AudioClip.Create("DryFireClick", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
