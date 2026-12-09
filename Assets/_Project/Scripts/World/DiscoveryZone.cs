using UnityEngine;
using UnityEngine.Events;

namespace LastSignal.World
{
    public enum DiscoveryZoneType
    {
        Path,
        Building,
        Landmark
    }

    /// <summary>
    /// Trigger volume that marks a path fork, landmark, or building as discovered when the Player enters.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class DiscoveryZone : MonoBehaviour
    {
        public string locationId;
        public string displayName;
        public DiscoveryZoneType zoneType = DiscoveryZoneType.Landmark;
        public bool isDiscovered;
        public UnityEvent OnZoneDiscovered = new UnityEvent();

        private void Reset()
        {
            EnsureTriggerCollider();
        }

        private void OnValidate()
        {
            EnsureTriggerCollider();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (isDiscovered)
            {
                return;
            }

            if (other != null && other.CompareTag("Player"))
            {
                MarkDiscovered();
            }
        }

        public void MarkDiscovered()
        {
            if (isDiscovered)
            {
                return;
            }

            isDiscovered = true;
            Debug.Log($"[LAST SIGNAL] Discovered {zoneType}: {displayName} ({locationId})");
            OnZoneDiscovered?.Invoke();
        }

        private void EnsureTriggerCollider()
        {
            Collider col = GetComponent<Collider>();
            if (col != null && !col.isTrigger)
            {
                col.isTrigger = true;
            }
        }
    }
}
