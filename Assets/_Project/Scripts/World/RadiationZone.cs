using System;
using System.Collections;
using LastSignal.Audio;
using LastSignal.Interaction;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.World
{
    /// <summary>
    /// Hazardous radiation trigger volume inside the Nuclear Lab complex.
    /// Damages unprotected players and permanently decontaminates when vents are opened.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class RadiationZone : MonoBehaviour
    {
        [SerializeField] private bool isRadiationActive = true;
        [SerializeField] private GameObject radiationVfxGroup;
        [SerializeField] private Volume radiationVolume;
        [SerializeField] private Light[] greenHazardLights;
        [SerializeField] private AnimatedInteractable[] exhaustVentFlaps;
        [SerializeField] private float decontaminateFadeDuration = 2.5f;

        private PlayerSurvivalSystem _exposedPlayer;

        public bool IsRadiationActive => isRadiationActive;
        public bool IsPlayerInside => _exposedPlayer != null;
        public event Action OnDecontaminated;

        public void Configure(
            GameObject vfxGroup,
            Volume radVolume,
            Light[] lights,
            AnimatedInteractable[] flaps)
        {
            radiationVfxGroup = vfxGroup;
            radiationVolume = radVolume;
            greenHazardLights = lights;
            exhaustVentFlaps = flaps;
        }

        private void Reset()
        {
            Collider c = GetComponent<Collider>();
            if (c != null) c.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            UpdateExposure(other, inside: true);
        }

        private void OnTriggerStay(Collider other)
        {
            if (_exposedPlayer == null && other != null && other.CompareTag("Player"))
            {
                UpdateExposure(other, inside: true);
            }
            else if (_exposedPlayer != null && !isRadiationActive)
            {
                _exposedPlayer.SetRadiationExposure(false);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            UpdateExposure(other, inside: false);
        }

        private void UpdateExposure(Collider other, bool inside)
        {
            if (other == null || !other.CompareTag("Player")) return;
            PlayerSurvivalSystem survival = other.GetComponent<PlayerSurvivalSystem>();
            if (survival == null) survival = other.GetComponentInParent<PlayerSurvivalSystem>();
            if (survival == null) return;

            if (inside)
            {
                _exposedPlayer = survival;
                survival.SetRadiationExposure(isRadiationActive);
            }
            else
            {
                survival.SetRadiationExposure(false);
                if (_exposedPlayer == survival) _exposedPlayer = null;
            }
        }

        public void DecontaminateLab()
        {
            if (!isRadiationActive) return;
            isRadiationActive = false;

            AudioManager.Instance?.PlaySfx3D(SfxId.VentPurgeAir, transform.position, 0.95f, 5f, 60f);
            OnDecontaminated?.Invoke();

            if (_exposedPlayer != null)
            {
                _exposedPlayer.SetRadiationExposure(false);
            }

            if (exhaustVentFlaps != null)
            {
                foreach (AnimatedInteractable flap in exhaustVentFlaps)
                {
                    if (flap != null) flap.SetOpen(true);
                }
            }

            StartCoroutine(FadeOutRadiationRoutine());
        }

        private IEnumerator FadeOutRadiationRoutine()
        {
            if (radiationVfxGroup != null)
            {
                foreach (ParticleSystem ps in radiationVfxGroup.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            float[] startIntensities = null;
            if (greenHazardLights != null)
            {
                startIntensities = new float[greenHazardLights.Length];
                for (int i = 0; i < greenHazardLights.Length; i++)
                {
                    startIntensities[i] = greenHazardLights[i] != null ? greenHazardLights[i].intensity : 0f;
                }
            }
            float startWeight = radiationVolume != null ? radiationVolume.weight : 0f;

            float elapsed = 0f;
            float dur = Mathf.Max(0.25f, decontaminateFadeDuration);
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                if (radiationVolume != null)
                {
                    radiationVolume.weight = Mathf.Lerp(startWeight, 0f, t);
                }
                if (greenHazardLights != null && startIntensities != null)
                {
                    for (int i = 0; i < greenHazardLights.Length; i++)
                    {
                        if (greenHazardLights[i] != null)
                        {
                            greenHazardLights[i].intensity = Mathf.Lerp(startIntensities[i], 0f, t);
                        }
                    }
                }
                yield return null;
            }

            if (radiationVolume != null) radiationVolume.enabled = false;
            if (greenHazardLights != null)
            {
                foreach (Light l in greenHazardLights)
                {
                    if (l != null) l.enabled = false;
                }
            }
            if (radiationVfxGroup != null) radiationVfxGroup.SetActive(false);
        }
    }
}
