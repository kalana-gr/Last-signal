using System.Collections.Generic;
using LastSignal.Interaction;
using LastSignal.Player;
using LastSignal.World;
using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.UI
{
    /// <summary>
    /// Dark minimalist HUD driving Health/Hunger bars, Torch & Hazmat badges,
    /// top compass strip, queued DiscoveryZone banners, [E] interaction prompts,
    /// Radiation warning alert, and the Esc Pause/Respawn overlay.
    /// </summary>
    public class SurvivalHUD : MonoBehaviour
    {
        public static SurvivalHUD Instance { get; private set; }

        [Header("Player & Camera")]
        [SerializeField] private ChrisThirdPersonController playerController;
        [SerializeField] private PlayerSurvivalSystem survivalSystem;
        [SerializeField] private PlayerInteractor playerInteractor;
        [SerializeField] private ThirdPersonCameraRig cameraRig;
        [SerializeField] private Vector3 landingSpawnPos = new Vector3(600f, 18.1f, 170f);

        [Header("Bottom-Left Vitals")]
        [SerializeField] private Image healthFill;
        [SerializeField] private Text healthValueText;
        [SerializeField] private Image hungerFill;
        [SerializeField] private Text hungerValueText;
        [SerializeField] private Image torchBadgeBg;
        [SerializeField] private Text torchBadgeText;
        [SerializeField] private Image hazmatBadgeBg;
        [SerializeField] private Text hazmatBadgeText;

        [Header("Top Compass & Discovery")]
        [SerializeField] private Text compassHeadingText;
        [SerializeField] private CanvasGroup discoveryBannerGroup;
        [SerializeField] private Text discoveryTitleText;
        [SerializeField] private Text discoverySubtitleText;

        [Header("Center Prompt & Toast")]
        [SerializeField] private GameObject interactPromptGroup;
        [SerializeField] private Text interactPromptText;
        [SerializeField] private CanvasGroup toastGroup;
        [SerializeField] private Text toastText;

        [Header("Radiation Alert")]
        [SerializeField] private CanvasGroup radiationAlertGroup;
        [SerializeField] private Text radiationAlertText;

        [Header("Pause / Respawn Overlay")]
        [SerializeField] private GameObject pauseOverlay;
        [SerializeField] private Text pauseTitleText;
        [SerializeField] private Slider sensitivitySlider;
        [SerializeField] private Text sensitivityValueText;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button respawnButton;

        private struct BannerEntry
        {
            public string Title;
            public string Subtitle;
            public float Duration;
        }

        private readonly Queue<BannerEntry> _bannerQueue = new Queue<BannerEntry>();
        private float _bannerTimer;
        private float _bannerDuration = 3.5f;
        private bool _bannerActive;
        private float _toastTimer;
        private float _toastDuration = 3.5f;
        private float _lastCompassDeg = -999f;

        private static readonly string[] Cardinals = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            if (survivalSystem != null)
            {
                survivalSystem.OnStatsChanged += RefreshVitals;
                survivalSystem.OnHazmatChanged += RefreshHazmatBadge;
                survivalSystem.OnRadiationWarningChanged += RefreshRadiationWarning;
                survivalSystem.OnPlayerDied += HandlePlayerDied;
            }

            if (resumeButton != null)
            {
                resumeButton.onClick.AddListener(OnResumeClicked);
            }
            if (respawnButton != null)
            {
                respawnButton.onClick.AddListener(OnRespawnClicked);
            }
            if (sensitivitySlider != null)
            {
                if (cameraRig != null)
                {
                    sensitivitySlider.value = cameraRig.MouseSensitivity;
                }
                UpdateSensitivityLabel(sensitivitySlider.value);
                sensitivitySlider.onValueChanged.AddListener(OnSensitivityChanged);
            }

            // Subscribe to all DiscoveryZone triggers in KoraAtoll.unity
            DiscoveryZone[] zones = Object.FindObjectsByType<DiscoveryZone>();
            foreach (DiscoveryZone dz in zones)
            {
                if (dz == null) continue;
                DiscoveryZone captured = dz;
                captured.OnZoneDiscovered.AddListener(() =>
                {
                    string sub = captured.zoneType == DiscoveryZoneType.Building ? "FACILITY DISCOVERED" :
                                 captured.zoneType == DiscoveryZoneType.Path ? "TRAIL DISCOVERED" : "LANDMARK DISCOVERED";
                    ShowDiscovery(captured.displayName, sub);
                });
            }

            SetPauseMenuVisible(false);
            RefreshVitals();
            RefreshTorchBadge(playerController != null && playerController.IsTorchOn);
            RefreshHazmatBadge();
            RefreshRadiationWarning(survivalSystem != null && survivalSystem.ShowRadiationWarning);
            if (discoveryBannerGroup != null) discoveryBannerGroup.alpha = 0f;
            if (toastGroup != null) toastGroup.alpha = 0f;
            if (interactPromptGroup != null) interactPromptGroup.SetActive(false);
        }

        private void OnDestroy()
        {
            if (survivalSystem != null)
            {
                survivalSystem.OnStatsChanged -= RefreshVitals;
                survivalSystem.OnHazmatChanged -= RefreshHazmatBadge;
                survivalSystem.OnRadiationWarningChanged -= RefreshRadiationWarning;
                survivalSystem.OnPlayerDied -= HandlePlayerDied;
            }
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            UpdateCompass();
            UpdateInteractionPrompt();
            UpdateDiscoveryBanner();
            UpdateToast();
            UpdateRadiationPulse();
        }

        public void ShowDiscovery(string title, string subtitle = "LOCATION DISCOVERED", float duration = 3.5f)
        {
            _bannerQueue.Enqueue(new BannerEntry
            {
                Title = string.IsNullOrEmpty(title) ? "UNKNOWN AREA" : title.ToUpperInvariant(),
                Subtitle = subtitle,
                Duration = duration
            });
        }

        public void ShowToast(string message, float duration = 3.5f)
        {
            if (toastText == null || toastGroup == null) return;
            toastText.text = message;
            _toastDuration = Mathf.Max(0.5f, duration);
            _toastTimer = _toastDuration;
            toastGroup.alpha = 1f;
        }

        public void RefreshTorchBadge(bool isOn)
        {
            if (torchBadgeBg != null)
            {
                torchBadgeBg.color = isOn ? new Color(0.88f, 0.64f, 0.16f, 0.90f) : new Color(0.11f, 0.13f, 0.16f, 0.85f);
            }
            if (torchBadgeText != null)
            {
                torchBadgeText.text = isOn ? "TORCH [F] ON" : "TORCH [F] OFF";
                torchBadgeText.color = isOn ? new Color(0.08f, 0.08f, 0.09f, 1f) : new Color(0.74f, 0.78f, 0.82f, 1f);
            }
        }

        public void SetPauseMenuVisible(bool visible, string title = "PAUSED")
        {
            if (pauseOverlay != null) pauseOverlay.SetActive(visible);
            if (pauseTitleText != null) pauseTitleText.text = title;
            if (resumeButton != null)
            {
                bool dead = survivalSystem != null && survivalSystem.IsDead;
                resumeButton.gameObject.SetActive(!dead);
            }
        }

        private void RefreshVitals()
        {
            if (survivalSystem == null) return;

            if (healthFill != null) healthFill.fillAmount = Mathf.Clamp01(survivalSystem.Health / survivalSystem.MaxHealth);
            if (healthValueText != null) healthValueText.text = $"{Mathf.CeilToInt(survivalSystem.Health)}";
            if (hungerFill != null) hungerFill.fillAmount = Mathf.Clamp01(survivalSystem.Hunger / survivalSystem.MaxHunger);
            if (hungerValueText != null) hungerValueText.text = $"{Mathf.CeilToInt(survivalSystem.Hunger)}";
        }

        private void RefreshHazmatBadge()
        {
            bool active = survivalSystem != null && survivalSystem.HasFullRadiationProtection;
            if (hazmatBadgeBg != null)
            {
                hazmatBadgeBg.color = active ? new Color(0.18f, 0.68f, 0.34f, 0.92f) : new Color(0.11f, 0.13f, 0.16f, 0.85f);
            }
            if (hazmatBadgeText != null)
            {
                hazmatBadgeText.text = active ? "HAZMAT ACTIVE" : "NO HAZMAT";
                hazmatBadgeText.color = active ? Color.white : new Color(0.62f, 0.65f, 0.68f, 1f);
            }
        }

        private void RefreshRadiationWarning(bool show)
        {
            if (radiationAlertGroup != null)
            {
                radiationAlertGroup.alpha = show ? 1f : 0f;
            }
        }

        private void HandlePlayerDied()
        {
            SetPauseMenuVisible(true, "DR. CHRIS MERCER — KIA");
        }

        private void UpdateCompass()
        {
            if (compassHeadingText == null) return;
            float deg = cameraRig != null ? Mathf.Repeat(cameraRig.Yaw, 360f) : 0f;
            if (Mathf.Abs(deg - _lastCompassDeg) < 0.8f) return;
            _lastCompassDeg = deg;

            int idx = Mathf.RoundToInt(deg / 45f) % 8;
            int leftIdx = (idx + 7) % 8;
            int rightIdx = (idx + 1) % 8;
            compassHeadingText.text = $"{Cardinals[leftIdx]}    \u2022    {Cardinals[idx]} ({Mathf.RoundToInt(deg):000}\u00B0)    \u2022    {Cardinals[rightIdx]}";
        }

        private void UpdateInteractionPrompt()
        {
            if (interactPromptGroup == null || playerInteractor == null) return;
            bool show = playerInteractor.HasTarget && (playerController == null || !playerController.IsPaused);
            if (interactPromptGroup.activeSelf != show)
            {
                interactPromptGroup.SetActive(show);
            }
            if (show && interactPromptText != null)
            {
                interactPromptText.text = $"[E] {playerInteractor.CurrentPrompt}";
            }
        }

        private void UpdateDiscoveryBanner()
        {
            if (discoveryBannerGroup == null) return;

            if (!_bannerActive && _bannerQueue.Count > 0)
            {
                BannerEntry next = _bannerQueue.Dequeue();
                if (discoveryTitleText != null) discoveryTitleText.text = $"DISCOVERED \u2014 {next.Title}";
                if (discoverySubtitleText != null) discoverySubtitleText.text = next.Subtitle;
                _bannerDuration = next.Duration;
                _bannerTimer = next.Duration;
                _bannerActive = true;
            }

            if (!_bannerActive)
            {
                discoveryBannerGroup.alpha = 0f;
                return;
            }

            _bannerTimer -= Time.unscaledDeltaTime;
            if (_bannerTimer <= 0f)
            {
                _bannerActive = false;
                discoveryBannerGroup.alpha = 0f;
                return;
            }

            float elapsed = _bannerDuration - _bannerTimer;
            float fadeIn = Mathf.Clamp01(elapsed / 0.35f);
            float fadeOut = Mathf.Clamp01(_bannerTimer / 0.65f);
            discoveryBannerGroup.alpha = Mathf.Min(fadeIn, fadeOut);
        }

        private void UpdateToast()
        {
            if (toastGroup == null || _toastTimer <= 0f) return;
            _toastTimer -= Time.unscaledDeltaTime;
            toastGroup.alpha = Mathf.Clamp01(_toastTimer / 0.5f);
        }

        private void UpdateRadiationPulse()
        {
            if (radiationAlertGroup == null || survivalSystem == null) return;
            if (!survivalSystem.ShowRadiationWarning)
            {
                radiationAlertGroup.alpha = 0f;
                return;
            }
            radiationAlertGroup.alpha = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 5.0f);
            if (radiationAlertText != null)
            {
                radiationAlertText.text = "RADIATION DETECTED \u2014 HAZMAT REQUIRED";
            }
        }

        private void OnResumeClicked()
        {
            SetPauseMenuVisible(false);
            if (playerController != null) playerController.SetPaused(false);
        }

        private void OnRespawnClicked()
        {
            SetPauseMenuVisible(false);
            if (survivalSystem != null) survivalSystem.RespawnReset();
            if (playerController != null) playerController.RespawnAt(landingSpawnPos, Quaternion.identity);
        }

        private void OnSensitivityChanged(float value)
        {
            if (cameraRig != null) cameraRig.SetSensitivity(value);
            UpdateSensitivityLabel(value);
        }

        private void UpdateSensitivityLabel(float value)
        {
            if (sensitivityValueText != null)
            {
                sensitivityValueText.text = $"{value:F2}";
            }
        }
    }
}
