using LastSignal.Audio;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.Player
{
    /// <summary>
    /// Collision-aware over-the-shoulder third-person camera rig driven by the active Input System.
    /// Supports smooth RMB over-the-shoulder aiming, recoil kicks, and boss impact screen shake.
    /// </summary>
    public class ThirdPersonCameraRig : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Transform playerRoot;
        [SerializeField] private float mouseSensitivity = 0.18f;
        [SerializeField] private float gamepadLookSpeed = 135f;
        [SerializeField] private float distance = 3.5f;
        [SerializeField] private Vector2 shoulderOffset = new Vector2(0.50f, 0.15f);
        [SerializeField] private float minPitch = -35f;
        [SerializeField] private float maxPitch = 65f;
        [SerializeField] private float collisionRadius = 0.24f;
        [SerializeField] private float smoothSpeed = 18f;
        [SerializeField] private LayerMask collisionMask = ~0;

        [Header("Over-the-Shoulder Aiming & Feedback")]
        [SerializeField] private float aimDistance = 1.95f;
        [SerializeField] private Vector2 aimShoulderOffset = new Vector2(0.72f, 0.18f);
        [SerializeField] private float normalFov = 60f;
        [SerializeField] private float aimFov = 44f;
        [SerializeField] private float aimLerpSpeed = 12f;

        private Camera _cam;
        private float _yaw;
        private float _pitch = 14f;
        private float _currentDistance;
        private float _aimBlend;
        private bool _isAiming;
        private bool _isPaused;
        private float _shakeTimer;
        private float _shakeDuration;
        private float _shakeIntensity;
        private readonly RaycastHit[] _hitBuffer = new RaycastHit[16];

        public float Yaw => _yaw;
        public float Pitch => _pitch;
        public float MouseSensitivity => mouseSensitivity;
        public bool IsAiming => _isAiming;

        public Vector3 CameraForwardFlat
        {
            get
            {
                Vector3 f = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
                f.y = 0f;
                return f.normalized;
            }
        }

        public Vector3 CameraRightFlat
        {
            get
            {
                Vector3 r = Quaternion.Euler(0f, _yaw, 0f) * Vector3.right;
                r.y = 0f;
                return r.normalized;
            }
        }

        public void AssignTarget(Transform lookTarget, Transform root)
        {
            target = lookTarget;
            playerRoot = root;
            SnapBehindTarget();
        }

        public void SetSensitivity(float value)
        {
            mouseSensitivity = Mathf.Clamp(value, 0.04f, 0.80f);
            PlayerPrefs.SetFloat(AudioManager.PrefMouseSens, mouseSensitivity);
        }

        public void SetAiming(bool aiming)
        {
            _isAiming = aiming && !_isPaused;
        }

        public void AddRecoilKick(float pitchKickDeg, float yawJitterDeg)
        {
            _pitch = Mathf.Clamp(_pitch - pitchKickDeg, minPitch, maxPitch);
            _yaw += Random.Range(-yawJitterDeg, yawJitterDeg);
        }

        public void TriggerScreenShake(float intensity, float duration)
        {
            _shakeIntensity = Mathf.Max(_shakeIntensity, intensity);
            _shakeDuration = Mathf.Max(0.05f, duration);
            _shakeTimer = Mathf.Max(_shakeTimer, duration);
        }

        public void SetPaused(bool paused)
        {
            _isPaused = paused;
            if (paused) _isAiming = false;
            Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = paused;
        }

        public void SnapBehindTarget()
        {
            if (playerRoot != null)
            {
                _yaw = playerRoot.eulerAngles.y;
            }
            _aimBlend = 0f;
            _isAiming = false;
            _currentDistance = distance;
            if (_cam != null) _cam.fieldOfView = normalFov;
            UpdateCameraTransform(immediate: true);
        }

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            _currentDistance = distance;
            if (PlayerPrefs.HasKey(AudioManager.PrefMouseSens))
            {
                mouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(AudioManager.PrefMouseSens, mouseSensitivity), 0.04f, 0.80f);
            }
        }

        private void Start()
        {
            SetPaused(false);
            SnapBehindTarget();
        }

        private void LateUpdate()
        {
            if (target == null) return;

            if (!_isPaused && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 lookDelta = Vector2.zero;
                float sensScale = Mathf.Lerp(1f, 0.65f, _aimBlend);
                if (Mouse.current != null)
                {
                    lookDelta += Mouse.current.delta.ReadValue() * (mouseSensitivity * sensScale);
                }
                if (Gamepad.current != null)
                {
                    Vector2 stick = Gamepad.current.rightStick.ReadValue();
                    if (stick.sqrMagnitude > 0.02f)
                    {
                        lookDelta += stick * (gamepadLookSpeed * sensScale * Time.unscaledDeltaTime);
                    }
                }

                _yaw += lookDelta.x;
                _pitch = Mathf.Clamp(_pitch - lookDelta.y, minPitch, maxPitch);
            }

            UpdateCameraTransform(immediate: false);
        }

        private void UpdateCameraTransform(bool immediate)
        {
            float targetAim = _isAiming ? 1f : 0f;
            _aimBlend = immediate
                ? targetAim
                : Mathf.Lerp(_aimBlend, targetAim, 1f - Mathf.Exp(-aimLerpSpeed * Time.deltaTime));

            if (_cam != null)
            {
                _cam.fieldOfView = Mathf.Lerp(normalFov, aimFov, _aimBlend);
            }

            float desiredBaseDist = Mathf.Lerp(distance, aimDistance, _aimBlend);
            Vector2 desiredOffset = Vector2.Lerp(shoulderOffset, aimShoulderOffset, _aimBlend);

            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 pivot = target.position + rot * new Vector3(desiredOffset.x, desiredOffset.y, 0f);
            Vector3 dir = rot * Vector3.back;

            float targetDist = desiredBaseDist;
            int hitCount = Physics.SphereCastNonAlloc(
                pivot,
                collisionRadius,
                dir,
                _hitBuffer,
                desiredBaseDist,
                collisionMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Transform ht = _hitBuffer[i].transform;
                if (ht == null) continue;
                if (playerRoot != null && (ht == playerRoot || ht.IsChildOf(playerRoot))) continue;
                targetDist = Mathf.Min(targetDist, Mathf.Max(0.45f, _hitBuffer[i].distance - 0.12f));
            }

            if (immediate)
            {
                _currentDistance = targetDist;
            }
            else
            {
                float rate = targetDist < _currentDistance ? smoothSpeed * 2.0f : smoothSpeed;
                _currentDistance = Mathf.Lerp(_currentDistance, targetDist, 1f - Mathf.Exp(-rate * Time.deltaTime));
            }

            Vector3 finalPos = pivot + dir * _currentDistance;
            if (_shakeTimer > 0f && !immediate)
            {
                _shakeTimer -= Time.deltaTime;
                float decay = Mathf.Clamp01(_shakeTimer / Mathf.Max(0.05f, _shakeDuration));
                float amp = _shakeIntensity * decay;
                float t = Time.unscaledTime * 38f;
                Vector3 offset = rot * new Vector3(Mathf.Sin(t * 1.1f), Mathf.Cos(t * 1.37f), 0f) * amp;
                finalPos += offset;
                if (_shakeTimer <= 0f) _shakeIntensity = 0f;
            }

            transform.SetPositionAndRotation(finalPos, rot);
        }
    }
}
