using LastSignal.Audio;
using LastSignal.Inventory;
using UnityEngine;

namespace LastSignal.Player
{
    /// <summary>
    /// Attached to Chris_Model (alongside Animator). Smoothly drives:
    /// - Layer 1 (LeftArm_Torch): Upper-Body Left-Arm IK for [F] Flashlight aim & barrel alignment.
    /// - Layer 2 (RightArm_Weapon): Upper-Body Right-Arm IK for [2] Pistol / [3] Hunting Rifle ready & RMB aim pose.
    /// Keeps Knife [1] using the mirrored right-hand melee swing without IK conflict.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class ChrisHandIKAndProps : MonoBehaviour
    {
        [Header("Player Links")]
        [SerializeField] private ChrisThirdPersonController controller;
        [SerializeField] private PlayerInventory inventory;
        [SerializeField] private ThirdPersonCameraRig cameraRig;

        [Header("Hand Equipment Models")]
        [SerializeField] private GameObject flashlightModel;
        [SerializeField] private Renderer flashlightLensRenderer;
        [SerializeField] private Light torchLight;
        [SerializeField] private GameObject knifeModel;
        [SerializeField] private GameObject pistolModel;
        [SerializeField] private Transform pistolMuzzle;
        [SerializeField] private GameObject rifleModel;
        [SerializeField] private Transform rifleMuzzle;

        [Header("Left-Arm Flashlight IK Tuning")]
        [SerializeField] private float blendSpeed = 7.5f;
        [SerializeField] private float forwardReach = 0.44f;
        [SerializeField] private float sideOffset = -0.18f;
        [SerializeField] private float verticalOffset = 0.02f;

        [Header("Right-Arm Firearm Ready/Aim IK Tuning")]
        [SerializeField] private float firearmBlendSpeed = 10f;

        private Animator _animator;
        private float _torchWeight;
        private float _weaponAimWeight;
        private bool _lastTorchState;
        private AudioClip _clickClip;

        public void WireReferences(
            ChrisThirdPersonController ctrl,
            PlayerInventory inv,
            ThirdPersonCameraRig rig,
            GameObject flashlight,
            Renderer lensRenderer,
            Light lightComp,
            GameObject knife)
        {
            controller = ctrl;
            inventory = inv;
            cameraRig = rig;
            flashlightModel = flashlight;
            flashlightLensRenderer = lensRenderer;
            torchLight = lightComp;
            knifeModel = knife;
        }

        public void WireFirearms(GameObject pistol, Transform pMuzzle, GameObject rifle, Transform rMuzzle)
        {
            pistolModel = pistol;
            pistolMuzzle = pMuzzle;
            rifleModel = rifle;
            rifleMuzzle = rMuzzle;
        }

        public Transform GetActiveMuzzle(WeaponSlot slot)
        {
            if (slot == WeaponSlot.Pistol && pistolMuzzle != null) return pistolMuzzle;
            if (slot == WeaponSlot.Rifle && rifleMuzzle != null) return rifleMuzzle;
            return null;
        }

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            if (controller == null) controller = GetComponentInParent<ChrisThirdPersonController>();
            if (inventory == null) inventory = GetComponentInParent<PlayerInventory>();
            if (cameraRig == null && Camera.main != null) cameraRig = Camera.main.GetComponent<ThirdPersonCameraRig>();

            AutoRecoverMissingWeaponRefs();
            _clickClip = BuildClickClip();
        }

        private void Start()
        {
            if (inventory != null)
            {
                inventory.OnEquippedWeaponChanged += HandleWeaponChanged;
                inventory.OnInventoryChanged += SyncPropsVisuals;
            }
            _lastTorchState = controller != null && controller.IsTorchOn;
            _torchWeight = _lastTorchState ? 1f : 0f;
            SyncPropsVisuals();
        }

        private void OnDestroy()
        {
            if (inventory != null)
            {
                inventory.OnEquippedWeaponChanged -= HandleWeaponChanged;
                inventory.OnInventoryChanged -= SyncPropsVisuals;
            }
        }

        private void HandleWeaponChanged(WeaponSlot _)
        {
            SyncPropsVisuals();
        }

        private void AutoRecoverMissingWeaponRefs()
        {
            if (flashlightModel == null) flashlightModel = FindChildRecursive("Tool_Flashlight")?.gameObject;
            if (knifeModel == null) knifeModel = FindChildRecursive("Weapon_SurvivalKnife")?.gameObject;
            if (pistolModel == null) pistolModel = FindChildRecursive("Weapon_Pistol9mm")?.gameObject;
            if (rifleModel == null) rifleModel = FindChildRecursive("Weapon_HuntingRifle")?.gameObject;

            if (pistolModel != null && pistolMuzzle == null)
                pistolMuzzle = FindChildRecursiveFrom(pistolModel.transform, "MuzzlePoint");
            if (rifleModel != null && rifleMuzzle == null)
                rifleMuzzle = FindChildRecursiveFrom(rifleModel.transform, "MuzzlePoint");
            if (flashlightModel != null && flashlightLensRenderer == null)
                flashlightLensRenderer = FindChildRecursiveFrom(flashlightModel.transform, "Flashlight_Lens")?.GetComponent<Renderer>();
            if (torchLight == null && flashlightModel != null)
                torchLight = flashlightModel.GetComponentInChildren<Light>(true);
        }

        private void Update()
        {
            bool torchOn = controller != null && controller.IsTorchOn;
            if (torchOn != _lastTorchState)
            {
                _lastTorchState = torchOn;
                if (AudioManager.Instance != null)
                {
                    AudioManager.Instance.PlaySfx3D(SfxId.FlashlightClick, transform.position + Vector3.up * 1.4f, 0.72f, 1.5f, 12f, 0.96f, 1.04f);
                }
                else if (_clickClip != null)
                {
                    AudioSource.PlayClipAtPoint(_clickClip, transform.position + Vector3.up * 1.4f, 0.55f);
                }
            }

            float targetW = torchOn ? 1f : 0f;
            _torchWeight = Mathf.MoveTowards(_torchWeight, targetW, blendSpeed * Time.deltaTime);

            WeaponSlot eq = inventory != null ? inventory.EquippedWeapon : WeaponSlot.None;
            bool firearmEquipped = (eq == WeaponSlot.Pistol || eq == WeaponSlot.Rifle)
                                && controller != null && !controller.IsDead && !controller.IsPaused;
            float targetWeaponW = !firearmEquipped ? 0f : (controller.IsAiming ? 1.0f : 0.72f);
            _weaponAimWeight = Mathf.MoveTowards(_weaponAimWeight, targetWeaponW, firearmBlendSpeed * Time.deltaTime);

            SyncPropsVisuals();
        }

        private void LateUpdate()
        {
            if (controller == null) return;

            Vector3 aimDir = ComputeClampedAimDirection();
            Quaternion targetRot = Quaternion.LookRotation(aimDir, Vector3.up);

            if (flashlightModel != null && flashlightModel.activeSelf)
            {
                flashlightModel.transform.rotation = Quaternion.Slerp(
                    flashlightModel.transform.rotation,
                    targetRot,
                    1f - Mathf.Exp(-18f * Time.deltaTime));

                if (torchLight != null && controller.IsTorchOn)
                {
                    Quaternion beamRot = cameraRig != null
                        ? Quaternion.Euler(cameraRig.Pitch, cameraRig.Yaw, 0f)
                        : targetRot;
                    torchLight.transform.rotation = Quaternion.Slerp(
                        torchLight.transform.rotation,
                        beamRot,
                        1f - Mathf.Exp(-16f * Time.deltaTime));
                }
            }

            // Keep Pistol / Hunting Rifle barrel cleanly pointing forward along aim vector
            if (pistolModel != null && pistolModel.activeSelf)
            {
                pistolModel.transform.rotation = Quaternion.Slerp(
                    pistolModel.transform.rotation,
                    targetRot,
                    1f - Mathf.Exp(-22f * Time.deltaTime));
            }
            if (rifleModel != null && rifleModel.activeSelf)
            {
                rifleModel.transform.rotation = Quaternion.Slerp(
                    rifleModel.transform.rotation,
                    targetRot,
                    1f - Mathf.Exp(-22f * Time.deltaTime));
            }
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (_animator == null) return;

            int torchLayer = _animator.layerCount > 1 ? 1 : 0;
            int weaponLayer = _animator.layerCount > 2 ? 2 : 0;

            if (layerIndex == torchLayer)
            {
                DriveLeftArmTorchIK();
            }
            if (layerIndex == weaponLayer)
            {
                DriveRightArmFirearmIK();
            }
        }

        private void DriveLeftArmTorchIK()
        {
            if (_torchWeight <= 0.001f || controller == null)
            {
                _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, 0f);
                _animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, 0f);
                return;
            }

            Vector3 aimDir = ComputeClampedAimDirection();
            Vector3 flatFwd = new Vector3(aimDir.x, 0f, aimDir.z);
            if (flatFwd.sqrMagnitude < 1e-4f) flatFwd = controller.transform.forward;
            flatFwd.Normalize();
            Vector3 flatRight = Vector3.Cross(Vector3.up, flatFwd).normalized;

            Transform chestBone = _animator.GetBoneTransform(HumanBodyBones.UpperChest);
            Vector3 origin = chestBone != null
                ? chestBone.position + Vector3.up * 0.06f
                : controller.transform.position + Vector3.up * 1.40f;

            Vector3 handTarget = origin
                               + aimDir * forwardReach
                               + flatRight * sideOffset
                               + Vector3.up * verticalOffset;

            Vector3 elbowHint = origin
                              - flatFwd * 0.14f
                              + flatRight * -0.40f
                              + Vector3.down * 0.24f;

            _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, _torchWeight);
            _animator.SetIKRotationWeight(AvatarIKGoal.LeftHand, _torchWeight * 0.85f);
            _animator.SetIKHintPositionWeight(AvatarIKHint.LeftElbow, _torchWeight * 0.75f);

            _animator.SetIKPosition(AvatarIKGoal.LeftHand, handTarget);
            _animator.SetIKRotation(AvatarIKGoal.LeftHand, Quaternion.LookRotation(aimDir, Vector3.up));
            _animator.SetIKHintPosition(AvatarIKHint.LeftElbow, elbowHint);
        }

        private void DriveRightArmFirearmIK()
        {
            if (_weaponAimWeight <= 0.001f || controller == null || inventory == null)
            {
                _animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
                _animator.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);
                _animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0f);
                return;
            }

            bool isRifle = inventory.EquippedWeapon == WeaponSlot.Rifle;
            Vector3 aimDir = ComputeClampedAimDirection();
            Vector3 flatFwd = new Vector3(aimDir.x, 0f, aimDir.z);
            if (flatFwd.sqrMagnitude < 1e-4f) flatFwd = controller.transform.forward;
            flatFwd.Normalize();
            Vector3 flatRight = Vector3.Cross(Vector3.up, flatFwd).normalized;

            Transform chestBone = _animator.GetBoneTransform(HumanBodyBones.UpperChest);
            Vector3 origin = chestBone != null
                ? chestBone.position + Vector3.up * 0.05f
                : controller.transform.position + Vector3.up * 1.38f;

            float aimTighten = controller.IsAiming ? 1f : 0f;
            float fwd = isRifle ? Mathf.Lerp(0.38f, 0.44f, aimTighten) : Mathf.Lerp(0.45f, 0.54f, aimTighten);
            float side = isRifle ? Mathf.Lerp(0.16f, 0.12f, aimTighten) : Mathf.Lerp(0.18f, 0.14f, aimTighten);
            float vert = isRifle ? Mathf.Lerp(-0.02f, 0.03f, aimTighten) : Mathf.Lerp(0.01f, 0.06f, aimTighten);

            Vector3 handTarget = origin + aimDir * fwd + flatRight * side + Vector3.up * vert;
            Vector3 elbowHint = origin - flatFwd * 0.14f + flatRight * 0.42f + Vector3.down * 0.25f;

            _animator.SetIKPositionWeight(AvatarIKGoal.RightHand, _weaponAimWeight);
            _animator.SetIKRotationWeight(AvatarIKGoal.RightHand, _weaponAimWeight * 0.85f);
            _animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, _weaponAimWeight * 0.78f);

            _animator.SetIKPosition(AvatarIKGoal.RightHand, handTarget);
            _animator.SetIKRotation(AvatarIKGoal.RightHand, Quaternion.LookRotation(aimDir, Vector3.up));
            _animator.SetIKHintPosition(AvatarIKHint.RightElbow, elbowHint);
        }

        private Vector3 ComputeClampedAimDirection()
        {
            Vector3 bodyFwd = controller != null ? controller.transform.forward : transform.forward;
            Vector3 rawDir = cameraRig != null
                ? (Quaternion.Euler(cameraRig.Pitch, cameraRig.Yaw, 0f) * Vector3.forward)
                : bodyFwd;

            Vector3 flatBody = new Vector3(bodyFwd.x, 0f, bodyFwd.z).normalized;
            Vector3 flatCam = new Vector3(rawDir.x, 0f, rawDir.z);
            if (flatCam.sqrMagnitude < 1e-4f) flatCam = flatBody;
            flatCam.Normalize();

            float signedYaw = Vector3.SignedAngle(flatBody, flatCam, Vector3.up);
            float clampedYaw = Mathf.Clamp(signedYaw, -72f, 72f);
            Vector3 clampedHoriz = Quaternion.AngleAxis(clampedYaw, Vector3.up) * flatBody;
            float clampedY = Mathf.Clamp(rawDir.y, -0.52f, 0.65f);
            return (clampedHoriz + Vector3.up * clampedY).normalized;
        }

        public void SyncPropsVisuals()
        {
            bool torchOn = controller != null && controller.IsTorchOn;
            bool showFlashlight = controller != null && (torchOn || _torchWeight > 0.02f);
            if (flashlightModel != null && flashlightModel.activeSelf != showFlashlight)
            {
                flashlightModel.SetActive(showFlashlight);
            }
            if (flashlightLensRenderer != null && showFlashlight)
            {
                Material m = flashlightLensRenderer.material;
                if (m != null)
                {
                    Color c = torchOn ? new Color(1.0f, 0.94f, 0.80f) * 3.5f : Color.black;
                    m.SetColor("_EmissionColor", c);
                }
            }

            WeaponSlot equipped = inventory != null ? inventory.EquippedWeapon : WeaponSlot.None;
            bool showKnife = equipped == WeaponSlot.Knife;
            if (knifeModel != null && knifeModel.activeSelf != showKnife)
            {
                knifeModel.SetActive(showKnife);
            }

            bool showPistol = equipped == WeaponSlot.Pistol;
            if (pistolModel != null && pistolModel.activeSelf != showPistol)
            {
                pistolModel.SetActive(showPistol);
            }

            bool showRifle = equipped == WeaponSlot.Rifle;
            if (rifleModel != null && rifleModel.activeSelf != showRifle)
            {
                rifleModel.SetActive(showRifle);
            }
        }

        private Transform FindChildRecursive(string targetName) => FindChildRecursiveFrom(transform, targetName);

        private static Transform FindChildRecursiveFrom(Transform root, string targetName)
        {
            if (root == null) return null;
            if (root.name == targetName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform res = FindChildRecursiveFrom(root.GetChild(i), targetName);
                if (res != null) return res;
            }
            return null;
        }

        private static AudioClip BuildClickClip()
        {
            const int sr = 22050;
            const float dur = 0.045f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * 90f);
                data[i] = Mathf.Sin(2f * Mathf.PI * 1650f * t) * env * 0.35f;
            }
            AudioClip clip = AudioClip.Create("FlashlightClick", n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
