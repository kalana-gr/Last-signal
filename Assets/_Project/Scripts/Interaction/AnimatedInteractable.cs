using System.Collections;
using LastSignal.Audio;
using LastSignal.Player;
using LastSignal.UI;
using LastSignal.World;
using UnityEngine;

namespace LastSignal.Interaction
{
    public enum InteractableMotionType
    {
        HingedRotation,
        SlidingPosition,
        ContinuousSpin,
        InspectionOnly
    }

    /// <summary>
    /// Reusable animated interactable supporting hinged doors/lockers/vents, sliding blast doors,
    /// spinning radar dishes, status lights, Hazmat grant, and Mission 7 lab decontamination.
    /// </summary>
    public class AnimatedInteractable : MonoBehaviour, IInteractable
    {
        [Header("Prompt & Behavior")]
        [SerializeField] private string promptOpen = "Open";
        [SerializeField] private string promptClose = "Close";
        [SerializeField] private InteractableMotionType motionType = InteractableMotionType.HingedRotation;
        [SerializeField] private bool toggleable = true;
        [SerializeField] private bool isOpen;

        [Header("Motion")]
        [SerializeField] private Vector3 parentHingeAxis = Vector3.up;
        [SerializeField] private float openAngleDeg = 95f;
        [SerializeField] private Vector3 openLocalOffset = new Vector3(0f, 0f, -2.4f);
        [SerializeField] private float spinSpeedDeg = 28f;
        [SerializeField] private float animDuration = 0.85f;

        [Header("Links & Special Actions")]
        [SerializeField] private AnimatedInteractable[] linkedInteractables;
        [SerializeField] private bool grantsHazmatProtection;
        [SerializeField] private RadiationZone targetRadiationZone;
        [SerializeField] private Renderer statusLightRenderer;
        [SerializeField] private string inspectionToast;

        private Vector3 _closedLocalPos;
        private Quaternion _closedLocalRot;
        private float _currentSpinAngle;
        private Coroutine _animRoutine;
        private bool _hazmatGranted;
        private bool _deconTriggered;

        public bool IsOpen => isOpen;

        public void ConfigureBasic(
            string openPrompt,
            string closePrompt,
            InteractableMotionType type,
            bool canToggle,
            Vector3 hingeAxis,
            float angleDeg,
            Vector3 slideOffset,
            float duration = 0.85f)
        {
            promptOpen = openPrompt;
            promptClose = closePrompt;
            motionType = type;
            toggleable = canToggle;
            parentHingeAxis = hingeAxis;
            openAngleDeg = angleDeg;
            openLocalOffset = slideOffset;
            animDuration = duration;
        }

        public void ConfigureLinksAndEffects(
            AnimatedInteractable[] links,
            bool grantsHazmat = false,
            RadiationZone radZone = null,
            Renderer statusRenderer = null,
            string toastMessage = null,
            float continuousSpinSpeed = 28f)
        {
            linkedInteractables = links;
            grantsHazmatProtection = grantsHazmat;
            targetRadiationZone = radZone;
            statusLightRenderer = statusRenderer;
            inspectionToast = toastMessage;
            spinSpeedDeg = continuousSpinSpeed;
        }

        private void Awake()
        {
            _closedLocalPos = transform.localPosition;
            _closedLocalRot = transform.localRotation;
        }

        private void Update()
        {
            if (motionType == InteractableMotionType.ContinuousSpin && isOpen)
            {
                _currentSpinAngle = (_currentSpinAngle + spinSpeedDeg * Time.deltaTime) % 360f;
                Vector3 axis = parentHingeAxis.sqrMagnitude > 0.001f ? parentHingeAxis.normalized : Vector3.up;
                transform.localRotation = Quaternion.AngleAxis(_currentSpinAngle, axis) * _closedLocalRot;
            }
        }

        public string GetPromptText(GameObject interactor)
        {
            if (motionType == InteractableMotionType.InspectionOnly)
            {
                return promptOpen;
            }
            if (!toggleable && isOpen)
            {
                return string.IsNullOrEmpty(promptClose) ? promptOpen : promptClose;
            }
            return isOpen ? (string.IsNullOrEmpty(promptClose) ? "Close" : promptClose) : promptOpen;
        }

        public bool CanInteract(GameObject interactor)
        {
            if (motionType == InteractableMotionType.InspectionOnly) return true;
            return toggleable || !isOpen;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract(interactor)) return;

            if (motionType == InteractableMotionType.InspectionOnly)
            {
                if (!string.IsNullOrEmpty(inspectionToast) && SurvivalHUD.Instance != null)
                {
                    SurvivalHUD.Instance.ShowToast(inspectionToast, 4.0f);
                }
                return;
            }

            bool nextState = toggleable ? !isOpen : true;
            SetOpen(nextState);

            if (linkedInteractables != null)
            {
                foreach (AnimatedInteractable linked in linkedInteractables)
                {
                    if (linked != null && linked != this)
                    {
                        linked.SetOpen(nextState);
                    }
                }
            }

            if (grantsHazmatProtection && nextState && !_hazmatGranted && interactor != null)
            {
                PlayerSurvivalSystem survival = interactor.GetComponent<PlayerSurvivalSystem>();
                if (survival == null) survival = interactor.GetComponentInParent<PlayerSurvivalSystem>();
                if (survival != null)
                {
                    survival.GrantHazmatProtection();
                    _hazmatGranted = true;
                    if (SurvivalHUD.Instance != null)
                    {
                        SurvivalHUD.Instance.ShowToast("ACQUIRED — HAZMAT SUIT & GAS MASK", 4.0f);
                    }
                }
            }

            if (targetRadiationZone != null && nextState && !_deconTriggered)
            {
                _deconTriggered = true;
                targetRadiationZone.DecontaminateLab();
                if (SurvivalHUD.Instance != null)
                {
                    SurvivalHUD.Instance.ShowToast("EMERGENCY VENTS OPEN — LAB DECONTAMINATING", 4.2f);
                }
            }
            else if (!string.IsNullOrEmpty(inspectionToast) && nextState && SurvivalHUD.Instance != null)
            {
                SurvivalHUD.Instance.ShowToast(inspectionToast, 3.5f);
            }

            if (statusLightRenderer != null)
            {
                SetStatusEmissiveGreen(nextState);
            }
        }

        public void SetOpen(bool open)
        {
            if (isOpen == open) return;
            isOpen = open;

            if (motionType == InteractableMotionType.ContinuousSpin || motionType == InteractableMotionType.InspectionOnly)
            {
                return;
            }

            if (motionType == InteractableMotionType.SlidingPosition && openLocalOffset.sqrMagnitude > 0.001f)
            {
                AudioManager.Instance?.PlaySfx3D(SfxId.DoorHeavySlide, transform.position, 0.80f, 3f, 28f, 0.94f, 1.04f);
            }
            else if (motionType == InteractableMotionType.HingedRotation && Mathf.Abs(openAngleDeg) > 1f)
            {
                AudioManager.Instance?.PlaySfx3D(SfxId.DoorMetalCreak, transform.position, 0.72f, 2.5f, 24f, 0.94f, 1.06f);
            }

            if (_animRoutine != null)
            {
                StopCoroutine(_animRoutine);
            }
            _animRoutine = StartCoroutine(AnimateRoutine(open));
        }

        private IEnumerator AnimateRoutine(bool targetOpen)
        {
            float startT = targetOpen ? 0f : 1f;
            float endT = targetOpen ? 1f : 0f;

            // Smoothly resume from current transform if mid-animation
            if (motionType == InteractableMotionType.SlidingPosition && openLocalOffset.sqrMagnitude > 0.0001f)
            {
                Vector3 delta = transform.localPosition - _closedLocalPos;
                startT = Mathf.Clamp01(Vector3.Dot(delta, openLocalOffset) / openLocalOffset.sqrMagnitude);
            }

            float elapsed = 0f;
            float dur = Mathf.Max(0.1f, animDuration * Mathf.Abs(endT - startT));
            Vector3 axis = parentHingeAxis.sqrMagnitude > 0.001f ? parentHingeAxis.normalized : Vector3.up;

            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.SmoothStep(startT, endT, Mathf.Clamp01(elapsed / dur));
                ApplyProgress(u, axis);
                yield return null;
            }
            ApplyProgress(endT, axis);
            _animRoutine = null;
        }

        private void ApplyProgress(float t, Vector3 axis)
        {
            if (motionType == InteractableMotionType.HingedRotation)
            {
                transform.localRotation = Quaternion.AngleAxis(openAngleDeg * t, axis) * _closedLocalRot;
            }
            else if (motionType == InteractableMotionType.SlidingPosition)
            {
                transform.localPosition = _closedLocalPos + openLocalOffset * t;
            }
        }

        private void SetStatusEmissiveGreen(bool active)
        {
            Material mat = statusLightRenderer.material;
            if (mat == null) return;
            Color c = active ? new Color(0.14f, 1.0f, 0.34f) : new Color(1.0f, 0.34f, 0.08f);
            mat.SetColor("_BaseColor", c);
            mat.SetColor("_EmissionColor", c * (active ? 4.5f : 2.2f));
            mat.EnableKeyword("_EMISSION");
        }
    }
}
