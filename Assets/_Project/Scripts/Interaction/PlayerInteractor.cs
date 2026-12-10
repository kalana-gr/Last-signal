using LastSignal.Player;
using UnityEngine;

namespace LastSignal.Interaction
{
    /// <summary>
    /// Scans ahead of Chris and the active camera to surface [E] interaction prompts
    /// and trigger nearby IInteractable objects.
    /// </summary>
    public class PlayerInteractor : MonoBehaviour
    {
        [SerializeField] private float interactDistance = 3.0f;
        [SerializeField] private float sphereRadius = 0.38f;
        [SerializeField] private LayerMask interactMask = ~0;

        private ChrisThirdPersonController _controller;
        private IInteractable _currentTarget;
        private readonly Collider[] _overlapBuffer = new Collider[24];
        private readonly RaycastHit[] _hitBuffer = new RaycastHit[16];

        public string CurrentPrompt { get; private set; } = string.Empty;
        public bool HasTarget => _currentTarget != null;

        private void Awake()
        {
            _controller = GetComponent<ChrisThirdPersonController>();
        }

        private void Update()
        {
            if (_controller != null && _controller.IsPaused)
            {
                _currentTarget = null;
                CurrentPrompt = string.Empty;
                return;
            }

            _currentTarget = FindBestInteractable();
            CurrentPrompt = _currentTarget != null ? _currentTarget.GetPromptText(gameObject) : string.Empty;
        }

        public bool TryInteract()
        {
            if (_currentTarget == null || !_currentTarget.CanInteract(gameObject))
            {
                return false;
            }

            _currentTarget.Interact(gameObject);
            if (_controller != null)
            {
                _controller.TriggerInteractAnimation();
            }
            return true;
        }

        private IInteractable FindBestInteractable()
        {
            Camera cam = Camera.main;
            Vector3 chestPos = transform.position + new Vector3(0f, 1.35f, 0f);

            IInteractable best = null;
            float bestScore = float.MaxValue;

            // 1. Camera-center SphereCast when camera exists
            if (cam != null)
            {
                Ray ray = new Ray(cam.transform.position, cam.transform.forward);
                float maxDist = Vector3.Distance(cam.transform.position, chestPos) + interactDistance;
                int hits = Physics.SphereCastNonAlloc(ray, sphereRadius, _hitBuffer, maxDist, interactMask, QueryTriggerInteraction.Collide);
                for (int i = 0; i < hits; i++)
                {
                    Collider c = _hitBuffer[i].collider;
                    if (c == null || c.transform.IsChildOf(transform)) continue;
                    IInteractable item = ResolveInteractable(c);
                    if (item == null || !item.CanInteract(gameObject)) continue;

                    Vector3 closest = c.ClosestPoint(chestPos);
                    float playerDist = Vector3.Distance(chestPos, closest);
                    if (playerDist > interactDistance + 0.6f) continue;

                    if (playerDist < bestScore)
                    {
                        bestScore = playerDist;
                        best = item;
                    }
                }
            }

            // 2. Forward chest-level overlap fallback for large panels/doors right in front of Chris
            Vector3 probeCenter = chestPos + transform.forward * 1.15f;
            int count = Physics.OverlapSphereNonAlloc(probeCenter, 2.0f, _overlapBuffer, interactMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider c = _overlapBuffer[i];
                if (c == null || c.transform.IsChildOf(transform)) continue;
                IInteractable item = ResolveInteractable(c);
                if (item == null || !item.CanInteract(gameObject)) continue;

                Vector3 closest = c.ClosestPoint(chestPos);
                Vector3 toTarget = closest - chestPos;
                float dist = toTarget.magnitude;
                if (dist > interactDistance) continue;

                float dot = dist > 0.05f ? Vector3.Dot(transform.forward, toTarget / dist) : 1f;
                if (dot < -0.15f) continue;

                float score = dist + (1f - dot) * 0.6f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = item;
                }
            }

            return best;
        }

        private static IInteractable ResolveInteractable(Collider c)
        {
            LockedInteractable locked = c.GetComponent<LockedInteractable>();
            if (locked == null) locked = c.GetComponentInParent<LockedInteractable>();
            if (locked != null) return locked;

            IInteractable item = c.GetComponent<IInteractable>();
            if (item == null) item = c.GetComponentInParent<IInteractable>();
            return item;
        }
    }
}
