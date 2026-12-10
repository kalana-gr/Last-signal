using System.Collections;
using LastSignal.Audio;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LastSignal.UI
{
    /// <summary>
    /// Drives the MainMenu.unity experience: animated island backdrop, async launch into KoraAtoll.unity,
    /// full Controls reference overlay, and persistent Audio/Sensitivity/Quality settings.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        [Header("Backdrop & Ambience")]
        [SerializeField] private RectTransform backdropMapRect;
        [SerializeField] private RectTransform[] mistBands;
        [SerializeField] private RectTransform[] emberDots;
        [SerializeField] private AudioSource menuAmbienceSource;

        [Header("Main Panel & Buttons")]
        [SerializeField] private GameObject mainButtonsPanel;
        [SerializeField] private Button startButton;
        [SerializeField] private Button controlsButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button quitButton;

        [Header("Loading Overlay")]
        [SerializeField] private GameObject loadingPanel;
        [SerializeField] private Image loadingFill;
        [SerializeField] private Text loadingStatusText;

        [Header("Controls Overlay")]
        [SerializeField] private GameObject controlsOverlay;
        [SerializeField] private Button controlsCloseButton;

        [Header("Settings Overlay")]
        [SerializeField] private GameObject settingsOverlay;
        [SerializeField] private Slider masterSlider;
        [SerializeField] private Text masterValueText;
        [SerializeField] private Slider ambienceSlider;
        [SerializeField] private Text ambienceValueText;
        [SerializeField] private Slider sfxSlider;
        [SerializeField] private Text sfxValueText;
        [SerializeField] private Slider sensSlider;
        [SerializeField] private Text sensValueText;
        [SerializeField] private Button qualityCycleButton;
        [SerializeField] private Text qualityValueText;
        [SerializeField] private Button settingsCloseButton;

        private bool _isLoading;
        private int _qualityPreset = 2;
        private Vector2[] _emberBasePos;
        private Vector2[] _mistBasePos;

        private void Awake()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void Start()
        {
            if (startButton != null) startButton.onClick.AddListener(OnStartClicked);
            if (controlsButton != null) controlsButton.onClick.AddListener(OnControlsClicked);
            if (settingsButton != null) settingsButton.onClick.AddListener(OnSettingsClicked);
            if (quitButton != null) quitButton.onClick.AddListener(OnQuitClicked);
            if (controlsCloseButton != null) controlsCloseButton.onClick.AddListener(CloseSubOverlays);
            if (settingsCloseButton != null) settingsCloseButton.onClick.AddListener(CloseSubOverlays);
            if (qualityCycleButton != null) qualityCycleButton.onClick.AddListener(OnCycleQualityClicked);

            CacheBackdropPositions();
            InitSettingsValues();
            CloseSubOverlays();
            if (loadingPanel != null) loadingPanel.SetActive(false);

            if (menuAmbienceSource != null)
            {
                if (menuAmbienceSource.clip == null && AudioManager.Instance != null)
                {
                    menuAmbienceSource.clip = AudioManager.Instance.GetAmbienceClip(AmbienceTrack.OceanSurf);
                }
                SyncMenuAmbienceVolume();
                if (menuAmbienceSource.clip != null && !menuAmbienceSource.isPlaying)
                {
                    menuAmbienceSource.Play();
                }
            }

            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.OnVolumesChanged += SyncMenuAmbienceVolume;
            }
        }

        private void OnDestroy()
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.OnVolumesChanged -= SyncMenuAmbienceVolume;
            }
        }

        private void Update()
        {
            float t = Time.unscaledTime;
            if (backdropMapRect != null)
            {
                float panX = Mathf.Sin(t * 0.08f) * 38f;
                float panY = Mathf.Cos(t * 0.06f) * 22f;
                backdropMapRect.anchoredPosition = new Vector2(panX, panY);
            }

            if (mistBands != null && _mistBasePos != null)
            {
                for (int i = 0; i < mistBands.Length; i++)
                {
                    if (mistBands[i] == null) continue;
                    float speed = 14f + (i % 3) * 6f;
                    float dx = Mathf.Sin(t * 0.14f + i * 1.3f) * speed * 3.5f;
                    float dy = Mathf.Cos(t * 0.11f + i * 0.9f) * 10f;
                    mistBands[i].anchoredPosition = _mistBasePos[i] + new Vector2(dx, dy);
                }
            }

            if (emberDots != null && _emberBasePos != null)
            {
                for (int i = 0; i < emberDots.Length; i++)
                {
                    if (emberDots[i] == null) continue;
                    float rise = ((t * (18f + (i % 5) * 6f) + i * 47f) % 520f);
                    float sway = Mathf.Sin(t * 1.4f + i * 0.7f) * 16f;
                    emberDots[i].anchoredPosition = new Vector2(_emberBasePos[i].x + sway, -320f + rise);
                }
            }
        }

        private void CacheBackdropPositions()
        {
            if (mistBands != null)
            {
                _mistBasePos = new Vector2[mistBands.Length];
                for (int i = 0; i < mistBands.Length; i++)
                {
                    if (mistBands[i] != null) _mistBasePos[i] = mistBands[i].anchoredPosition;
                }
            }
            if (emberDots != null)
            {
                _emberBasePos = new Vector2[emberDots.Length];
                for (int i = 0; i < emberDots.Length; i++)
                {
                    if (emberDots[i] != null) _emberBasePos[i] = emberDots[i].anchoredPosition;
                }
            }
        }

        private void InitSettingsValues()
        {
            float m = AudioManager.Instance != null ? AudioManager.Instance.MasterVolume : PlayerPrefs.GetFloat(AudioManager.PrefMasterVol, 0.85f);
            float a = AudioManager.Instance != null ? AudioManager.Instance.AmbienceVolume : PlayerPrefs.GetFloat(AudioManager.PrefAmbVol, 0.75f);
            float s = AudioManager.Instance != null ? AudioManager.Instance.SFXVolume : PlayerPrefs.GetFloat(AudioManager.PrefSfxVol, 0.85f);
            float sens = Mathf.Clamp(PlayerPrefs.GetFloat(AudioManager.PrefMouseSens, 0.18f), 0.04f, 0.80f);
            _qualityPreset = Mathf.Clamp(PlayerPrefs.GetInt(AudioManager.PrefQuality, 2), 0, 3);

            if (masterSlider != null)
            {
                masterSlider.value = m;
                masterSlider.onValueChanged.AddListener(v =>
                {
                    AudioManager.Instance?.SetMasterVolume(v);
                    if (masterValueText != null) masterValueText.text = $"{Mathf.RoundToInt(v * 100f)}%";
                });
                if (masterValueText != null) masterValueText.text = $"{Mathf.RoundToInt(m * 100f)}%";
            }

            if (ambienceSlider != null)
            {
                ambienceSlider.value = a;
                ambienceSlider.onValueChanged.AddListener(v =>
                {
                    AudioManager.Instance?.SetAmbienceVolume(v);
                    if (ambienceValueText != null) ambienceValueText.text = $"{Mathf.RoundToInt(v * 100f)}%";
                    SyncMenuAmbienceVolume();
                });
                if (ambienceValueText != null) ambienceValueText.text = $"{Mathf.RoundToInt(a * 100f)}%";
            }

            if (sfxSlider != null)
            {
                sfxSlider.value = s;
                sfxSlider.onValueChanged.AddListener(v =>
                {
                    AudioManager.Instance?.SetSfxVolume(v);
                    if (sfxValueText != null) sfxValueText.text = $"{Mathf.RoundToInt(v * 100f)}%";
                });
                if (sfxValueText != null) sfxValueText.text = $"{Mathf.RoundToInt(s * 100f)}%";
            }

            if (sensSlider != null)
            {
                sensSlider.value = sens;
                sensSlider.onValueChanged.AddListener(v =>
                {
                    float clamped = Mathf.Clamp(v, 0.04f, 0.80f);
                    PlayerPrefs.SetFloat(AudioManager.PrefMouseSens, clamped);
                    if (sensValueText != null) sensValueText.text = $"{clamped:F2}";
                });
                if (sensValueText != null) sensValueText.text = $"{sens:F2}";
            }

            AudioManager.ApplyQualityPreset(_qualityPreset, savePref: false);
            if (qualityValueText != null) qualityValueText.text = AudioManager.GetQualityPresetName(_qualityPreset);
        }

        private void SyncMenuAmbienceVolume()
        {
            if (menuAmbienceSource == null) return;
            float amb = AudioManager.Instance != null ? AudioManager.Instance.AmbienceVolume : PlayerPrefs.GetFloat(AudioManager.PrefAmbVol, 0.75f);
            menuAmbienceSource.volume = 0.55f * amb;
        }

        private void OnStartClicked()
        {
            if (_isLoading) return;
            AudioManager.Instance?.PlaySfx2D(SfxId.KeypadGranted, 0.65f);
            StartCoroutine(LoadKoraAtollAsync());
        }

        private IEnumerator LoadKoraAtollAsync()
        {
            _isLoading = true;
            CloseSubOverlays();
            if (mainButtonsPanel != null) mainButtonsPanel.SetActive(false);
            if (loadingPanel != null) loadingPanel.SetActive(true);

            AsyncOperation op = Application.CanStreamedLevelBeLoaded("KoraAtoll")
                ? SceneManager.LoadSceneAsync("KoraAtoll")
                : SceneManager.LoadSceneAsync(1);

            if (op == null)
            {
                Debug.LogError("[LAST SIGNAL] Failed to start async load for KoraAtoll scene.");
                _isLoading = false;
                if (mainButtonsPanel != null) mainButtonsPanel.SetActive(true);
                if (loadingPanel != null) loadingPanel.SetActive(false);
                yield break;
            }

            while (!op.isDone)
            {
                float progress = Mathf.Clamp01(op.progress / 0.9f);
                if (loadingFill != null) loadingFill.fillAmount = progress;
                if (loadingStatusText != null) loadingStatusText.text = $"INSERTING ONTO KORA ATOLL... {Mathf.RoundToInt(progress * 100f)}%";
                yield return null;
            }
        }

        private void OnControlsClicked()
        {
            if (_isLoading) return;
            AudioManager.Instance?.PlaySfx2D(SfxId.KeypadBeep, 0.65f);
            if (controlsOverlay != null) controlsOverlay.SetActive(true);
            if (settingsOverlay != null) settingsOverlay.SetActive(false);
        }

        private void OnSettingsClicked()
        {
            if (_isLoading) return;
            AudioManager.Instance?.PlaySfx2D(SfxId.KeypadBeep, 0.65f);
            if (settingsOverlay != null) settingsOverlay.SetActive(true);
            if (controlsOverlay != null) controlsOverlay.SetActive(false);
        }

        private void CloseSubOverlays()
        {
            if (controlsOverlay != null) controlsOverlay.SetActive(false);
            if (settingsOverlay != null) settingsOverlay.SetActive(false);
            PlayerPrefs.Save();
        }

        private void OnCycleQualityClicked()
        {
            AudioManager.Instance?.PlaySfx2D(SfxId.KeypadBeep, 0.65f);
            _qualityPreset = (_qualityPreset + 1) % 4;
            AudioManager.ApplyQualityPreset(_qualityPreset, savePref: true);
            if (qualityValueText != null) qualityValueText.text = AudioManager.GetQualityPresetName(_qualityPreset);
        }

        private void OnQuitClicked()
        {
            AudioManager.Instance?.PlaySfx2D(SfxId.KeypadBeep, 0.65f);
            PlayerPrefs.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
