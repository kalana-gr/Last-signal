using LastSignal.Audio;
using LastSignal.Interaction;
using LastSignal.Inventory;
using LastSignal.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.Player
{
    public enum PlayerMoveMode
    {
        Idle,
        Walking,
        Sprinting
    }

    /// <summary>
    /// Playable third-person character controller for Dr. Chris Mercer built on CharacterController
    /// and Unity's active Input System.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class ChrisThirdPersonController : MonoBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float walkSpeed = 2.6f;
        [SerializeField] private float sprintSpeed = 5.6f;
        [SerializeField] private float jumpHeight = 1.25f;
        [SerializeField] private float gravity = -20f;
        [SerializeField] private float turnSmoothSpeed = 12f;

        [Header("References")]
        [SerializeField] private Animator animator;
        [SerializeField] private ThirdPersonCameraRig cameraRig;
        [SerializeField] private PlayerInteractor interactor;
        [SerializeField] private PlayerInventory inventory;
        [SerializeField] private ChrisHandIKAndProps handProps;
        [SerializeField] private Light torchLight;

        private CharacterController _cc;
        private Vector3 _velocity;
        private Vector3 _knockbackHoriz;
        private bool _knockbackAirborne;
        private float _knockbackAirTime;
        private float _animSpeed;
        private bool _isTorchOn;
        private bool _isAiming;
        private bool _isPaused;
        private bool _isDead;
        private float _interactCooldown;
        private float _footstepTimer = 0.25f;

        private static readonly int HashSpeed = Animator.StringToHash("Speed");
        private static readonly int HashIsGrounded = Animator.StringToHash("IsGrounded");
        private static readonly int HashJump = Animator.StringToHash("Jump");
        private static readonly int HashInteract = Animator.StringToHash("Interact");
        private static readonly int HashHit = Animator.StringToHash("Hit");
        private static readonly int HashIsDead = Animator.StringToHash("IsDead");
        private static readonly int HashIsTorchOn = Animator.StringToHash("IsTorchOn");
        private static readonly int HashAttackMelee = Animator.StringToHash("AttackMelee");
        private static readonly int HashAttackUnarmed = Animator.StringToHash("AttackUnarmed");
        private static readonly int HashFireRifle = Animator.StringToHash("FireRifle");

        public PlayerMoveMode CurrentMoveMode { get; private set; } = PlayerMoveMode.Idle;
        public bool IsTorchOn => _isTorchOn;
        public bool IsAiming => _isAiming;
        public bool IsPaused => _isPaused;
        public bool IsDead => _isDead;

        public void WireReferences(Animator anim, ThirdPersonCameraRig rig, PlayerInteractor playerInteractor, Light torch)
        {
            animator = anim;
            cameraRig = rig;
            interactor = playerInteractor;
            torchLight = torch;
            if (handProps == null && anim != null) handProps = anim.GetComponent<ChrisHandIKAndProps>();
        }

        public void SetPaused(bool paused)
        {
            _isPaused = paused;
            if (paused) _isAiming = false;
            if (cameraRig != null)
            {
                cameraRig.SetPaused(paused);
            }
            if (paused)
            {
                CurrentMoveMode = PlayerMoveMode.Idle;
            }
        }

        public void SetAiming(bool aiming)
        {
            _isAiming = aiming && !_isPaused && !_isDead;
            cameraRig?.SetAiming(_isAiming);
        }

        public void ApplyKnockback(Vector3 launchVelocity)
        {
            if (_isDead) return;
            Vector3 horiz = new Vector3(launchVelocity.x, 0f, launchVelocity.z);
            _knockbackHoriz += horiz;
            if (_knockbackHoriz.magnitude > 16f)
            {
                _knockbackHoriz = _knockbackHoriz.normalized * 16f;
            }
            _velocity.y = Mathf.Max(_velocity.y, launchVelocity.y);
            _knockbackAirborne = launchVelocity.y > 2.2f || horiz.magnitude > 4.0f;
            _knockbackAirTime = 0f;
        }

        public void TriggerFireAnimation()
        {
            if (animator != null && !_isDead)
            {
                animator.SetTrigger(HashFireRifle);
            }
        }

        public void TriggerInteractAnimation()
        {
            if (animator != null && !_isDead)
            {
                animator.SetTrigger(HashInteract);
            }
        }

        public void TriggerMeleeAnimation()
        {
            if (animator != null && !_isDead)
            {
                animator.SetTrigger(HashAttackMelee);
            }
        }

        public void TriggerThrowAnimation()
        {
            if (animator != null && !_isDead)
            {
                animator.SetTrigger(HashAttackUnarmed);
            }
        }

        public void TriggerHitAnimation()
        {
            if (animator != null && !_isDead)
            {
                animator.SetTrigger(HashHit);
            }
        }

        public void SetDeadState(bool dead)
        {
            _isDead = dead;
            if (animator != null)
            {
                animator.SetBool(HashIsDead, dead);
            }
            if (dead)
            {
                CurrentMoveMode = PlayerMoveMode.Idle;
                SetPaused(true);
            }
        }

        public void RespawnAt(Vector3 worldPos, Quaternion worldRot)
        {
            bool wasEnabled = _cc.enabled;
            _cc.enabled = false;
            transform.SetPositionAndRotation(worldPos, worldRot);
            _velocity = Vector3.zero;
            _knockbackHoriz = Vector3.zero;
            _knockbackAirborne = false;
            _knockbackAirTime = 0f;
            _isAiming = false;
            _animSpeed = 0f;
            _cc.enabled = wasEnabled;

            SetDeadState(false);
            SetPaused(false);
            if (cameraRig != null)
            {
                cameraRig.SnapBehindTarget();
            }
        }

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (interactor == null) interactor = GetComponent<PlayerInteractor>();
            if (inventory == null) inventory = GetComponent<PlayerInventory>();
            if (handProps == null) handProps = GetComponentInChildren<ChrisHandIKAndProps>(true);
            if (cameraRig == null && Camera.main != null) cameraRig = Camera.main.GetComponent<ThirdPersonCameraRig>();
            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.SetBool(HashIsTorchOn, _isTorchOn);
            }
            if (torchLight != null) torchLight.enabled = _isTorchOn;
        }

        private void Update()
        {
            HandleSystemShortcuts();

            if (_isPaused || _isDead)
            {
                ApplyGravityOnly();
                UpdateAnimator(0f);
                return;
            }

            if (Keyboard.current != null)
            {
                if (Keyboard.current.fKey.wasPressedThisFrame)
                {
                    ToggleTorch();
                }
                else if (Keyboard.current.digit1Key.wasPressedThisFrame)
                {
                    inventory?.SelectWeapon(WeaponSlot.Knife);
                }
                else if (Keyboard.current.digit2Key.wasPressedThisFrame)
                {
                    inventory?.SelectWeapon(WeaponSlot.Pistol);
                }
                else if (Keyboard.current.digit3Key.wasPressedThisFrame)
                {
                    inventory?.SelectWeapon(WeaponSlot.Rifle);
                }
                else if (Keyboard.current.qKey.wasPressedThisFrame)
                {
                    inventory?.TryEatBestFood();
                }
            }

            if (_interactCooldown > 0f) _interactCooldown -= Time.deltaTime;
            bool interactPressed = (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                                || (Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame);
            if (interactPressed && _interactCooldown <= 0f && interactor != null)
            {
                if (interactor.TryInteract())
                {
                    _interactCooldown = 0.25f;
                }
            }

            HandleLocomotion();
            AimTorch();
        }

        private void HandleSystemShortcuts()
        {
            if (Keyboard.current == null || _isDead) return;
            SurvivalHUD hud = SurvivalHUD.Instance;
            if (hud != null && hud.IsEndScreenOpen) return;

            if (Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (hud != null && hud.IsPrologueOpen)
                {
                    hud.SkipPrologue();
                    return;
                }
                if (hud != null)
                {
                    hud.HandleEscapeKey();
                }
                else
                {
                    SetPaused(!_isPaused);
                }
                return;
            }

            if (hud != null && (hud.IsKeypadOpen || hud.IsPrologueOpen)) return;

            if (Keyboard.current.iKey.wasPressedThisFrame || Keyboard.current.tabKey.wasPressedThisFrame)
            {
                hud?.ToggleInventory();
            }
            else if (Keyboard.current.mKey.wasPressedThisFrame)
            {
                hud?.ToggleMap();
            }
        }

        private void HandleLocomotion()
        {
            Vector2 moveInput = ReadMoveInput();
            bool hasMove = moveInput.sqrMagnitude > 0.01f;
            bool sprintHeld = (Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed)
                           || (Gamepad.current != null && Gamepad.current.leftStickButton.isPressed);

            bool isSprinting = hasMove && sprintHeld && !_isAiming;
            float targetMoveSpeed = !hasMove ? 0f : (_isAiming ? walkSpeed * 0.85f : (isSprinting ? sprintSpeed : walkSpeed));
            CurrentMoveMode = !hasMove ? PlayerMoveMode.Idle : (isSprinting ? PlayerMoveMode.Sprinting : PlayerMoveMode.Walking);

            Vector3 fwd = cameraRig != null ? cameraRig.CameraForwardFlat : transform.forward;
            Vector3 right = cameraRig != null ? cameraRig.CameraRightFlat : transform.right;
            Vector3 moveDir = (fwd * moveInput.y + right * moveInput.x);
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

            if (_isAiming && fwd.sqrMagnitude > 0.001f)
            {
                Quaternion aimRot = Quaternion.LookRotation(fwd, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, aimRot, 1f - Mathf.Exp(-turnSmoothSpeed * 1.4f * Time.deltaTime));
            }
            else if (hasMove && moveDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-turnSmoothSpeed * Time.deltaTime));
            }

            if (_cc.isGrounded && _velocity.y < 0f && !_knockbackAirborne)
            {
                _velocity.y = -2.2f;
            }

            bool jumpPressed = (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
                            || (Gamepad.current != null && Gamepad.current.buttonSouth.wasPressedThisFrame);
            if (_cc.isGrounded && jumpPressed)
            {
                _velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
                if (animator != null)
                {
                    animator.SetTrigger(HashJump);
                }
            }

            _velocity.y += gravity * Time.deltaTime;
            Vector3 motion = moveDir * targetMoveSpeed + _knockbackHoriz + new Vector3(0f, _velocity.y, 0f);
            _cc.Move(motion * Time.deltaTime);

            float drag = _cc.isGrounded ? 11f : 1.8f;
            _knockbackHoriz = Vector3.Lerp(_knockbackHoriz, Vector3.zero, 1f - Mathf.Exp(-drag * Time.deltaTime));
            if (_knockbackAirborne)
            {
                _knockbackAirTime += Time.deltaTime;
                if (_cc.isGrounded && _knockbackAirTime > 0.25f)
                {
                    _knockbackAirborne = false;
                    GetComponent<PlayerSurvivalSystem>()?.TakeDamage(6f, triggerHitAnim: false);
                    cameraRig?.TriggerScreenShake(0.20f, 0.25f);
                }
            }

            float targetNormSpeed = !hasMove ? 0f : (isSprinting ? 1.0f : 0.5f);
            UpdateAnimator(targetNormSpeed);
            UpdateFootsteps(hasMove, isSprinting);
        }

        private void UpdateFootsteps(bool hasMove, bool isSprinting)
        {
            if (!_cc.isGrounded || !hasMove)
            {
                _footstepTimer = 0.14f;
                return;
            }

            _footstepTimer -= Time.deltaTime;
            if (_footstepTimer > 0f) return;

            _footstepTimer = isSprinting ? 0.32f : 0.50f;
            SfxId stepSfx = DetectSurfaceFootstep();
            float vol = isSprinting ? 0.52f : 0.36f;
            AudioManager.Instance?.PlaySfx3D(stepSfx, transform.position, vol, 1.5f, 18f, 0.92f, 1.08f);
        }

        private SfxId DetectSurfaceFootstep()
        {
            Vector3 origin = transform.position + Vector3.up * 0.45f;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1.35f, ~0, QueryTriggerInteraction.Ignore))
            {
                Terrain terr = hit.collider.GetComponent<Terrain>();
                if (terr != null && terr.terrainData != null)
                {
                    TerrainData td = terr.terrainData;
                    Vector3 local = hit.point - terr.transform.position;
                    float nx = Mathf.Clamp01(local.x / td.size.x);
                    float nz = Mathf.Clamp01(local.z / td.size.z);
                    int ax = Mathf.Clamp(Mathf.RoundToInt(nx * (td.alphamapWidth - 1)), 0, td.alphamapWidth - 1);
                    int az = Mathf.Clamp(Mathf.RoundToInt(nz * (td.alphamapHeight - 1)), 0, td.alphamapHeight - 1);
                    float[,,] alpha = td.GetAlphamaps(ax, az, 1, 1);
                    if (alpha.GetLength(2) > 0 && (alpha[0, 0, 0] > 0.45f || hit.point.y < 18.5f))
                    {
                        return SfxId.FootstepSand;
                    }
                    return SfxId.FootstepDirt;
                }

                string n = hit.collider.name.ToLowerInvariant();
                if (n.Contains("ship") || n.Contains("horizon") || n.Contains("plane") || n.Contains("aegis") ||
                    n.Contains("tower") || n.Contains("lab") || n.Contains("bldg") || n.Contains("building") ||
                    n.Contains("gate") || n.Contains("metal") || n.Contains("ramp") || n.Contains("container") ||
                    n.Contains("catwalk") || n.Contains("outpost") || n.Contains("floor") || n.Contains("deck") ||
                    n.Contains("hull"))
                {
                    return SfxId.FootstepMetal;
                }
            }
            return transform.position.y < 18.5f ? SfxId.FootstepSand : SfxId.FootstepDirt;
        }

        private void ApplyGravityOnly()
        {
            if (_cc.isGrounded && _velocity.y < 0f) _velocity.y = -2.0f;
            _velocity.y += gravity * Time.deltaTime;
            _cc.Move(new Vector3(0f, _velocity.y, 0f) * Time.deltaTime);
        }

        private void UpdateAnimator(float targetNormSpeed)
        {
            if (animator == null) return;
            _animSpeed = Mathf.Lerp(_animSpeed, targetNormSpeed, 1f - Mathf.Exp(-10f * Time.deltaTime));
            animator.SetFloat(HashSpeed, _animSpeed);
            animator.SetBool(HashIsGrounded, _cc.isGrounded);
        }

        private void ToggleTorch()
        {
            if (inventory != null && !inventory.HasItem(ItemId.Torch))
            {
                _isTorchOn = false;
                if (torchLight != null) torchLight.enabled = false;
                if (animator != null) animator.SetBool(HashIsTorchOn, false);
                SurvivalHUD.Instance?.RefreshTorchBadge(false);
                SurvivalHUD.Instance?.ShowToast("Flashlight required \u2014 check the crashed plane", 3.5f);
                return;
            }

            _isTorchOn = !_isTorchOn;
            if (torchLight != null)
            {
                torchLight.enabled = _isTorchOn;
            }
            if (animator != null)
            {
                animator.SetBool(HashIsTorchOn, _isTorchOn);
            }
            if (SurvivalHUD.Instance != null)
            {
                SurvivalHUD.Instance.RefreshTorchBadge(_isTorchOn);
            }
        }

        private void AimTorch()
        {
            if (handProps != null || torchLight == null || !_isTorchOn || cameraRig == null) return;
            Quaternion aim = Quaternion.Euler(cameraRig.Pitch, cameraRig.Yaw, 0f);
            torchLight.transform.rotation = Quaternion.Slerp(
                torchLight.transform.rotation,
                aim,
                1f - Mathf.Exp(-14f * Time.deltaTime));
        }

        private static Vector2 ReadMoveInput()
        {
            Vector2 move = Vector2.zero;
            if (Keyboard.current != null)
            {
                if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) move.y += 1f;
                if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) move.y -= 1f;
                if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) move.x += 1f;
                if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) move.x -= 1f;
            }
            if (Gamepad.current != null)
            {
                Vector2 stick = Gamepad.current.leftStick.ReadValue();
                if (stick.sqrMagnitude > 0.04f) move += stick;
            }
            if (move.sqrMagnitude > 1f) move.Normalize();
            return move;
        }
    }
}
