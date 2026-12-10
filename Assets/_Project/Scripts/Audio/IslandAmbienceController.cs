using LastSignal.World;
using UnityEngine;

namespace LastSignal.Audio
{
    /// <summary>
    /// Smoothly crossfades Kora Atoll's 4 ambient soundscapes (Ocean Surf, Jungle Day,
    /// Cave Drone, and Nuclear Lab Radiation Geiger) based on player elevation, biome, and decontamination state.
    /// </summary>
    public class IslandAmbienceController : MonoBehaviour
    {
        [Header("Scene Links")]
        [SerializeField] private Transform playerTransform;
        [SerializeField] private RadiationZone nuclearLabRadiation;

        [Header("Ambience Clips")]
        [SerializeField] private AudioClip oceanSurfClip;
        [SerializeField] private AudioClip jungleDayClip;
        [SerializeField] private AudioClip caveDroneClip;
        [SerializeField] private AudioClip labGeigerClip;

        [Header("Crossfade Speed")]
        [SerializeField] private float blendSpeed = 0.85f;

        private AudioSource _oceanSrc;
        private AudioSource _jungleSrc;
        private AudioSource _caveSrc;
        private AudioSource _labSrc;

        private float _wOcean;
        private float _wJungle;
        private float _wCave;
        private float _wLab;

        private static readonly Vector3 Cave1Mouth = new Vector3(950f, 36f, 840f);
        private static readonly Vector3 Cave1Chamber = new Vector3(935f, 38f, 858f);
        private static readonly Vector3 Cave2Mouth = new Vector3(830f, 34f, 970f);
        private static readonly Vector3 Cave2Chamber = new Vector3(833f, 36f, 947f);
        private static readonly Vector3 ShipCoveCenter = new Vector3(650f, 14f, 1055f);
        private static readonly Vector2 IslandCenter = new Vector2(600f, 600f);

        private void Awake()
        {
            _oceanSrc = CreateLoopSource("Loop_OceanSurf", oceanSurfClip);
            _jungleSrc = CreateLoopSource("Loop_JungleDay", jungleDayClip);
            _caveSrc = CreateLoopSource("Loop_CaveDrone", caveDroneClip);
            _labSrc = CreateLoopSource("Loop_LabRadiationGeiger", labGeigerClip);
        }

        private void OnEnable()
        {
            if (nuclearLabRadiation != null)
            {
                nuclearLabRadiation.OnDecontaminated += HandleLabDecontaminated;
            }
        }

        private void OnDisable()
        {
            if (nuclearLabRadiation != null)
            {
                nuclearLabRadiation.OnDecontaminated -= HandleLabDecontaminated;
            }
        }

        private void Start()
        {
            if (playerTransform == null)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) playerTransform = p.transform;
            }

            if (oceanSurfClip == null && AudioManager.Instance != null) oceanSurfClip = AudioManager.Instance.GetAmbienceClip(AmbienceTrack.OceanSurf);
            if (jungleDayClip == null && AudioManager.Instance != null) jungleDayClip = AudioManager.Instance.GetAmbienceClip(AmbienceTrack.JungleDay);
            if (caveDroneClip == null && AudioManager.Instance != null) caveDroneClip = AudioManager.Instance.GetAmbienceClip(AmbienceTrack.CaveDrone);
            if (labGeigerClip == null && AudioManager.Instance != null) labGeigerClip = AudioManager.Instance.GetAmbienceClip(AmbienceTrack.LabRadiationGeiger);

            AssignClipAndPlay(_oceanSrc, oceanSurfClip);
            AssignClipAndPlay(_jungleSrc, jungleDayClip);
            AssignClipAndPlay(_caveSrc, caveDroneClip);
            AssignClipAndPlay(_labSrc, labGeigerClip);

            _wOcean = 0.55f;
            _wJungle = 0.35f;
            ApplyVolumes();
        }

        private void Update()
        {
            Vector3 pos = playerTransform != null
                ? playerTransform.position
                : (Camera.main != null ? Camera.main.transform.position : new Vector3(600f, 18f, 170f));

            bool inActiveLab = false;
            if (nuclearLabRadiation != null && nuclearLabRadiation.IsRadiationActive)
            {
                float dLab = Vector3.Distance(pos, nuclearLabRadiation.transform.position);
                inActiveLab = nuclearLabRadiation.IsPlayerInside || dLab <= 18f;
            }

            bool inCave =
                Vector3.Distance(pos, Cave1Chamber) <= 22f ||
                Vector3.Distance(pos, Cave1Mouth) <= 12f ||
                Vector3.Distance(pos, Cave2Chamber) <= 22f ||
                Vector3.Distance(pos, Cave2Mouth) <= 12f;

            float dShipCove = Vector3.Distance(pos, ShipCoveCenter);
            float dFromCenter = Vector2.Distance(new Vector2(pos.x, pos.z), IslandCenter);
            bool coastal = pos.y < 23f || dShipCove <= 85f || dFromCenter >= 360f;

            float targetLab = inActiveLab ? 0.90f : 0f;
            float targetCave = (!inActiveLab && inCave) ? 0.85f : 0f;
            float targetOcean;
            float targetJungle;

            if (inActiveLab)
            {
                targetOcean = 0f;
                targetJungle = 0.08f;
            }
            else if (inCave)
            {
                targetOcean = 0.08f;
                targetJungle = 0.12f;
            }
            else if (dShipCove <= 85f || pos.y < 19.5f)
            {
                targetOcean = 0.72f;
                targetJungle = 0.25f;
            }
            else if (coastal)
            {
                targetOcean = 0.42f;
                targetJungle = 0.54f;
            }
            else
            {
                targetOcean = 0.06f;
                targetJungle = 0.78f;
            }

            float step = blendSpeed * Time.unscaledDeltaTime;
            _wOcean = Mathf.MoveTowards(_wOcean, targetOcean, step);
            _wJungle = Mathf.MoveTowards(_wJungle, targetJungle, step);
            _wCave = Mathf.MoveTowards(_wCave, targetCave, step);
            _wLab = Mathf.MoveTowards(_wLab, targetLab, inActiveLab ? step : step * 2.0f);

            ApplyVolumes();
        }

        private void HandleLabDecontaminated()
        {
            // Force swift Geiger fade-out once emergency vents purge the lab
            _wLab = Mathf.Min(_wLab, 0.25f);
            ApplyVolumes();
        }

        private void ApplyVolumes()
        {
            float ambVol = AudioManager.Instance != null
                ? AudioManager.Instance.AmbienceVolume
                : Mathf.Clamp01(PlayerPrefs.GetFloat(AudioManager.PrefAmbVol, 0.75f));

            if (_oceanSrc != null) _oceanSrc.volume = _wOcean * ambVol;
            if (_jungleSrc != null) _jungleSrc.volume = _wJungle * ambVol;
            if (_caveSrc != null) _caveSrc.volume = _wCave * ambVol;
            if (_labSrc != null) _labSrc.volume = _wLab * ambVol;
        }

        private AudioSource CreateLoopSource(string goName, AudioClip clip)
        {
            GameObject child = new GameObject(goName);
            child.transform.SetParent(transform, false);
            AudioSource src = child.AddComponent<AudioSource>();
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = 0f;
            src.clip = clip;
            return src;
        }

        private static void AssignClipAndPlay(AudioSource src, AudioClip clip)
        {
            if (src == null || clip == null) return;
            src.clip = clip;
            if (!src.isPlaying) src.Play();
        }
    }
}
