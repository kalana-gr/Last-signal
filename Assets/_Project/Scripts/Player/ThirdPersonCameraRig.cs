using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.Player
{
    /// <summary>
    /// Collision-aware over-the-shoulder third-person camera rig driven by the active Input System.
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

        private float _yaw;
        private float _pitch = 14f;
        private float _currentDistance;
        private bool _isPaused;
        private readonly RaycastHit[] _hitBuffer = new RaycastHit[16];

        public float Yaw => _yaw;
        public float Pitch => _pitch;
        public float MouseSensitivity => mouseSensitivity;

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
        }

        public void SetPaused(bool paused)
        {
            _isPaused = paused;
            Cursor.lockState = paused ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = paused;
        }

        public void SnapBehindTarget()
        {
            if (playerRoot != null)
            {
                _yaw = playerRoot.eulerAngles.y;
            }
            _currentDistance = distance;
            UpdateCameraTransform(immediate: true);
        }

        private void Awake()
        {
            _currentDistance = distance;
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
                if (Mouse.current != null)
                {
                    lookDelta += Mouse.current.delta.ReadValue() * mouseSensitivity;
                }
                if (Gamepad.current != null)
                {
                    Vector2 stick = Gamepad.current.rightStick.ReadValue();
                    if (stick.sqrMagnitude > 0.02f)
                    {
                        lookDelta += stick * (gamepadLookSpeed * Time.unscaledDeltaTime);
                    }
                }

                _yaw += lookDelta.x;
                _pitch = Mathf.Clamp(_pitch - lookDelta.y, minPitch, maxPitch);
            }

            UpdateCameraTransform(immediate: false);
        }

        private void UpdateCameraTransform(bool immediate)
        {
            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 pivot = target.position + rot * new Vector3(shoulderOffset.x, shoulderOffset.y, 0f);
            Vector3 dir = rot * Vector3.back;

            float targetDist = distance;
            int hitCount = Physics.SphereCastNonAlloc(
                pivot,
                collisionRadius,
                dir,
                _hitBuffer,
                distance,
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

            transform.SetPositionAndRotation(pivot + dir * _currentDistance, rot);
        }
    }
}
