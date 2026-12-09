using UnityEngine;

namespace LastSignal.World
{
    /// <summary>
    /// Disables local interior/landmark lights beyond cullDistance from the active camera
    /// so URP's per-frame punctual light & shadow atlas budgets remain clean.
    /// </summary>
    [DisallowMultipleComponent]
    public class DistanceLightCuller : MonoBehaviour
    {
        [SerializeField] private float cullDistance = 75f;
        [SerializeField] private float checkInterval = 0.25f;

        private Light _light;
        private float _cullDistSq;
        private float _nextCheckTime;

        public void Configure(float distance)
        {
            cullDistance = Mathf.Max(5f, distance);
            _cullDistSq = cullDistance * cullDistance;
        }

        private void Awake()
        {
            _light = GetComponent<Light>();
            _cullDistSq = cullDistance * cullDistance;
            _nextCheckTime = Random.Range(0f, checkInterval);
        }

        private void Update()
        {
            if (_light == null || Time.unscaledTime < _nextCheckTime) return;
            _nextCheckTime = Time.unscaledTime + checkInterval;

            Camera cam = Camera.main;
            if (cam == null && Camera.allCamerasCount > 0)
            {
                cam = Camera.allCameras[0];
            }
            if (cam == null) return;

            float d2 = (cam.transform.position - transform.position).sqrMagnitude;
            bool shouldEnable = d2 <= _cullDistSq;
            if (_light.enabled != shouldEnable)
            {
                _light.enabled = shouldEnable;
            }
        }
    }
}
