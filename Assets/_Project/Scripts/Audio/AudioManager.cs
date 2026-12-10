using System;
using UnityEngine;

namespace LastSignal.Audio
{
    public enum AmbienceTrack
    {
        OceanSurf,
        JungleDay,
        CaveDrone,
        LabRadiationGeiger
    }

    public enum SfxId
    {
        FootstepDirt,
        FootstepMetal,
        FootstepSand,
        KnifeSlash,
        StoneThrow,
        PistolShot,
        RifleShot,
        EmptyClick,
        Hitmarker,
        PlayerHurt,
        FlashlightClick,
        EatFood,
        PickupItem,
        DiscoveryChime,
        KeypadBeep,
        KeypadGranted,
        KeypadDenied,
        DoorHeavySlide,
        DoorMetalCreak,
        VentPurgeAir,
        TowerPowerUp,
        SOSBroadcastMorse,
        WolfGrowl,
        WolfBite,
        BearRoar,
        WerewolfHowl,
        SubjectZeroRoar,
        DebrisImpact,
        CreatureDeath
    }

    /// <summary>
    /// Persistent audio manager controlling PlayerPrefs Master/Ambience/SFX volumes,
    /// quality presets, 2D UI/gameplay SFX playback, and pooled 3D spatial SFX playback.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public const string PrefMasterVol = "LastSignal_MasterVol";
        public const string PrefAmbVol = "LastSignal_AmbVol";
        public const string PrefSfxVol = "LastSignal_SfxVol";
        public const string PrefMouseSens = "LastSignal_MouseSens";
        public const string PrefQuality = "LastSignal_Quality";

        public static AudioManager Instance { get; private set; }

        [Header("Ambience Loops")]
        [SerializeField] private AudioClip ambOceanSurf;
        [SerializeField] private AudioClip ambJungleDay;
        [SerializeField] private AudioClip ambCaveDrone;
        [SerializeField] private AudioClip ambLabRadiationGeiger;

        [Header("Player & Weapon SFX")]
        [SerializeField] private AudioClip sfxFootstepDirt;
        [SerializeField] private AudioClip sfxFootstepMetal;
        [SerializeField] private AudioClip sfxFootstepSand;
        [SerializeField] private AudioClip sfxKnifeSlash;
        [SerializeField] private AudioClip sfxStoneThrow;
        [SerializeField] private AudioClip sfxPistolShot;
        [SerializeField] private AudioClip sfxRifleShot;
        [SerializeField] private AudioClip sfxEmptyClick;
        [SerializeField] private AudioClip sfxHitmarker;
        [SerializeField] private AudioClip sfxPlayerHurt;
        [SerializeField] private AudioClip sfxFlashlightClick;
        [SerializeField] private AudioClip sfxEatFood;

        [Header("World, UI & Mission SFX")]
        [SerializeField] private AudioClip sfxPickupItem;
        [SerializeField] private AudioClip sfxDiscoveryChime;
        [SerializeField] private AudioClip sfxKeypadBeep;
        [SerializeField] private AudioClip sfxKeypadGranted;
        [SerializeField] private AudioClip sfxKeypadDenied;
        [SerializeField] private AudioClip sfxDoorHeavySlide;
        [SerializeField] private AudioClip sfxDoorMetalCreak;
        [SerializeField] private AudioClip sfxVentPurgeAir;
        [SerializeField] private AudioClip sfxTowerPowerUp;
        [SerializeField] private AudioClip sfxSOSBroadcastMorse;

        [Header("Creature SFX")]
        [SerializeField] private AudioClip sfxWolfGrowl;
        [SerializeField] private AudioClip sfxWolfBite;
        [SerializeField] private AudioClip sfxBearRoar;
        [SerializeField] private AudioClip sfxWerewolfHowl;
        [SerializeField] private AudioClip sfxSubjectZeroRoar;
        [SerializeField] private AudioClip sfxDebrisImpact;
        [SerializeField] private AudioClip sfxCreatureDeath;

        private const int Pool3DSize = 16;

        private float _masterVolume = 0.85f;
        private float _ambienceVolume = 0.75f;
        private float _sfxVolume = 0.85f;

        private AudioSource _source2D;
        private AudioSource[] _pool3D;
        private int _poolCursor;

        public float MasterVolume => _masterVolume;
        public float AmbienceVolume => _ambienceVolume;
        public float SFXVolume => _sfxVolume;

        public event Action OnVolumesChanged;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            LoadSettings();
            InitializeAudioSources();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void LoadSettings()
        {
            _masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMasterVol, 0.85f));
            _ambienceVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefAmbVol, 0.75f));
            _sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfxVol, 0.85f));
            AudioListener.volume = _masterVolume;

            int q = Mathf.Clamp(PlayerPrefs.GetInt(PrefQuality, 2), 0, 3);
            ApplyQualityPreset(q, savePref: false);
        }

        private void InitializeAudioSources()
        {
            GameObject s2 = new GameObject("SFX_2D_Source");
            s2.transform.SetParent(transform, false);
            _source2D = s2.AddComponent<AudioSource>();
            _source2D.playOnAwake = false;
            _source2D.spatialBlend = 0f;
            _source2D.ignoreListenerPause = true;

            _pool3D = new AudioSource[Pool3DSize];
            for (int i = 0; i < Pool3DSize; i++)
            {
                GameObject s3 = new GameObject($"SFX_3D_Pool_{i:00}");
                s3.transform.SetParent(transform, false);
                AudioSource src = s3.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 2.5f;
                src.maxDistance = 42f;
                src.dopplerLevel = 0.25f;
                _pool3D[i] = src;
            }
        }

        public void SetMasterVolume(float value)
        {
            _masterVolume = Mathf.Clamp01(value);
            AudioListener.volume = _masterVolume;
            PlayerPrefs.SetFloat(PrefMasterVol, _masterVolume);
            OnVolumesChanged?.Invoke();
        }

        public void SetAmbienceVolume(float value)
        {
            _ambienceVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(PrefAmbVol, _ambienceVolume);
            OnVolumesChanged?.Invoke();
        }

        public void SetSfxVolume(float value)
        {
            _sfxVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(PrefSfxVol, _sfxVolume);
            OnVolumesChanged?.Invoke();
        }

        public static string GetQualityPresetName(int presetIndex)
        {
            switch (Mathf.Clamp(presetIndex, 0, 3))
            {
                case 0: return "LOW";
                case 1: return "MEDIUM";
                case 2: return "HIGH";
                default: return "ULTRA";
            }
        }

        public static void ApplyQualityPreset(int presetIndex, bool savePref = true)
        {
            int idx = Mathf.Clamp(presetIndex, 0, 3);
            switch (idx)
            {
                case 0:
                    QualitySettings.lodBias = 0.85f;
                    QualitySettings.shadowDistance = 35f;
                    QualitySettings.globalTextureMipmapLimit = 1;
                    QualitySettings.vSyncCount = 0;
                    break;
                case 1:
                    QualitySettings.lodBias = 1.25f;
                    QualitySettings.shadowDistance = 55f;
                    QualitySettings.globalTextureMipmapLimit = 0;
                    QualitySettings.vSyncCount = 0;
                    break;
                case 2:
                    QualitySettings.lodBias = 1.85f;
                    QualitySettings.shadowDistance = 80f;
                    QualitySettings.globalTextureMipmapLimit = 0;
                    QualitySettings.vSyncCount = 1;
                    break;
                default:
                    QualitySettings.lodBias = 2.40f;
                    QualitySettings.shadowDistance = 120f;
                    QualitySettings.globalTextureMipmapLimit = 0;
                    QualitySettings.vSyncCount = 1;
                    break;
            }
            if (savePref)
            {
                PlayerPrefs.SetInt(PrefQuality, idx);
            }
        }

        public AudioClip GetAmbienceClip(AmbienceTrack track)
        {
            switch (track)
            {
                case AmbienceTrack.OceanSurf: return ambOceanSurf;
                case AmbienceTrack.JungleDay: return ambJungleDay;
                case AmbienceTrack.CaveDrone: return ambCaveDrone;
                case AmbienceTrack.LabRadiationGeiger: return ambLabRadiationGeiger;
                default: return null;
            }
        }

        public AudioClip GetSfxClip(SfxId id)
        {
            switch (id)
            {
                case SfxId.FootstepDirt: return sfxFootstepDirt;
                case SfxId.FootstepMetal: return sfxFootstepMetal;
                case SfxId.FootstepSand: return sfxFootstepSand;
                case SfxId.KnifeSlash: return sfxKnifeSlash;
                case SfxId.StoneThrow: return sfxStoneThrow;
                case SfxId.PistolShot: return sfxPistolShot;
                case SfxId.RifleShot: return sfxRifleShot;
                case SfxId.EmptyClick: return sfxEmptyClick;
                case SfxId.Hitmarker: return sfxHitmarker;
                case SfxId.PlayerHurt: return sfxPlayerHurt;
                case SfxId.FlashlightClick: return sfxFlashlightClick;
                case SfxId.EatFood: return sfxEatFood;
                case SfxId.PickupItem: return sfxPickupItem;
                case SfxId.DiscoveryChime: return sfxDiscoveryChime;
                case SfxId.KeypadBeep: return sfxKeypadBeep;
                case SfxId.KeypadGranted: return sfxKeypadGranted;
                case SfxId.KeypadDenied: return sfxKeypadDenied;
                case SfxId.DoorHeavySlide: return sfxDoorHeavySlide;
                case SfxId.DoorMetalCreak: return sfxDoorMetalCreak;
                case SfxId.VentPurgeAir: return sfxVentPurgeAir;
                case SfxId.TowerPowerUp: return sfxTowerPowerUp;
                case SfxId.SOSBroadcastMorse: return sfxSOSBroadcastMorse;
                case SfxId.WolfGrowl: return sfxWolfGrowl;
                case SfxId.WolfBite: return sfxWolfBite;
                case SfxId.BearRoar: return sfxBearRoar;
                case SfxId.WerewolfHowl: return sfxWerewolfHowl;
                case SfxId.SubjectZeroRoar: return sfxSubjectZeroRoar;
                case SfxId.DebrisImpact: return sfxDebrisImpact;
                case SfxId.CreatureDeath: return sfxCreatureDeath;
                default: return null;
            }
        }

        public void PlaySfx2D(SfxId id, float volumeScale = 1f, float pitchMin = 1f, float pitchMax = 1f)
        {
            AudioClip clip = GetSfxClip(id);
            if (clip == null || _source2D == null) return;

            float vol = Mathf.Clamp01(volumeScale) * _sfxVolume;
            if (vol <= 0.001f) return;

            _source2D.pitch = pitchMin == pitchMax ? pitchMin : UnityEngine.Random.Range(pitchMin, pitchMax);
            _source2D.PlayOneShot(clip, vol);
        }

        public void PlaySfx3D(
            SfxId id,
            Vector3 worldPos,
            float volumeScale = 1f,
            float minDist = 2.5f,
            float maxDist = 42f,
            float pitchMin = 0.95f,
            float pitchMax = 1.05f)
        {
            AudioClip clip = GetSfxClip(id);
            if (clip == null || _pool3D == null || _pool3D.Length == 0) return;

            float vol = Mathf.Clamp01(volumeScale) * _sfxVolume;
            if (vol <= 0.001f) return;

            AudioSource src = AcquirePoolSource();
            src.transform.position = worldPos;
            src.minDistance = Mathf.Max(0.5f, minDist);
            src.maxDistance = Mathf.Max(src.minDistance + 2f, maxDist);
            src.pitch = pitchMin == pitchMax ? pitchMin : UnityEngine.Random.Range(pitchMin, pitchMax);
            src.clip = clip;
            src.volume = vol;
            src.Play();
        }

        private AudioSource AcquirePoolSource()
        {
            for (int i = 0; i < _pool3D.Length; i++)
            {
                int idx = (_poolCursor + i) % _pool3D.Length;
                if (!_pool3D[idx].isPlaying)
                {
                    _poolCursor = (idx + 1) % _pool3D.Length;
                    return _pool3D[idx];
                }
            }

            AudioSource fallback = _pool3D[_poolCursor];
            _poolCursor = (_poolCursor + 1) % _pool3D.Length;
            fallback.Stop();
            return fallback;
        }
    }
}
