using UnityEngine;

namespace LastSignal.World
{
    /// <summary>
    /// Flickers and pulses the masthead distress beacon in a repeating SOS cadence
    /// with zero per-frame allocations.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Light))]
    public class BeaconFlicker : MonoBehaviour
    {
        [SerializeField] private float minIntensity = 0.6f;
        [SerializeField] private float maxIntensity = 8.5f;
        [SerializeField] private float cycleDuration = 4.2f;

        private Light _light;

        public void Configure(float minInt, float maxInt, float cycle)
        {
            minIntensity = minInt;
            maxIntensity = maxInt;
            cycleDuration = Mathf.Max(0.25f, cycle);
        }

        private void Awake()
        {
            _light = GetComponent<Light>();
        }

        private void Update()
        {
            if (_light == null || !_light.enabled) return;

            float t = (Time.time % cycleDuration) / cycleDuration;
            // SOS-inspired burst pattern + electrical sputter
            float pulse;
            if (t < 0.10f || (t >= 0.16f && t < 0.26f) || (t >= 0.32f && t < 0.42f))
                pulse = 1.0f;
            else if (t >= 0.50f && t < 0.72f)
                pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 42f);
            else
                pulse = 0.08f + 0.06f * Mathf.PerlinNoise(Time.time * 6.5f, 1.3f);

            _light.intensity = Mathf.Lerp(minIntensity, maxIntensity, pulse);
        }
    }
}
