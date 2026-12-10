using System.Collections.Generic;
using LastSignal.Audio;
using LastSignal.Interaction;
using LastSignal.Inventory;
using LastSignal.Missions;
using LastSignal.Player;
using LastSignal.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LastSignal.UI
{
    /// <summary>
    /// Dark minimalist HUD driving Health/Hunger bars, Torch & Hazmat badges, compact weapon/supply bar,
    /// top compass strip, Objective Tracker, narrative subtitles, queued DiscoveryZone banners,
    /// [E] interaction prompts, Radiation warning alert, modal routing (Keypad/Inventory/Map), and End Screen.
    /// </summary>
    public class SurvivalHUD : MonoBehaviour
    {
        public static SurvivalHUD Instance { get; private set; }

        [Header("Player & Camera")]
        [SerializeField] private ChrisThirdPersonController playerController;
        [SerializeField] private PlayerSurvivalSystem survivalSystem;
        [SerializeField] private PlayerInventory playerInventory;
        [SerializeField] private PlayerInteractor playerInteractor;
        [SerializeField] private ThirdPersonCameraRig cameraRig;
        [SerializeField] private Vector3 landingSpawnPos = new Vector3(600f, 18.1f, 170f);

        [Header("Bottom-Left Vitals & Equipment")]
        [SerializeField] private Image healthFill;
        [SerializeField] private Text healthValueText;
        [SerializeField] private Image hungerFill;
        [SerializeField] private Text hungerValueText;
        [SerializeField] private Image torchBadgeBg;
        [SerializeField] private Text torchBadgeText;
        [SerializeField] private Image hazmatBadgeBg;
        [SerializeField] private Text hazmatBadgeText;
        [SerializeField] private Image[] weaponSlotBgs;
        [SerializeField] private Text[] weaponSlotTexts;
        [SerializeField] private Text quickFoodText;
        [SerializeField] private Text quickKeysHintText;

        [Header("Top Compass, Objective Tracker, Discovery & Field Hints")]
        [SerializeField] private Text compassHeadingText;
        [SerializeField] private GameObject objectivePanel;
        [SerializeField] private Text objectiveHeaderText;
        [SerializeField] private Text objectiveBodyText;
        [SerializeField] private CanvasGroup discoveryBannerGroup;
        [SerializeField] private Text discoveryTitleText;
        [SerializeField] private Text discoverySubtitleText;
        [SerializeField] private CanvasGroup fieldHintGroup;
        [SerializeField] private Text fieldHintText;

        [Header("Center Prompt, Toast & Subtitle")]
        [SerializeField] private GameObject interactPromptGroup;
        [SerializeField] private Text interactPromptText;
        [SerializeField] private CanvasGroup toastGroup;
        [SerializeField] private Text toastText;
        [SerializeField] private CanvasGroup subtitleGroup;
        [SerializeField] private Text subtitleText;
        [SerializeField] private CanvasGroup hitmarkerGroup;

        [Header("Radiation Alert & Phase 7 Combat UI")]
        [SerializeField] private CanvasGroup radiationAlertGroup;
        [SerializeField] private Text radiationAlertText;
        [SerializeField] private CanvasGroup bossBarGroup;
        [SerializeField] private Text bossNameText;
        [SerializeField] private Image bossHealthFill;
        [SerializeField] private Text bossHealthValueText;
        [SerializeField] private CanvasGroup damageVignetteGroup;

        [Header("Modals, Death & End Screen")]
        [SerializeField] private KeypadUI keypadUI;
        [SerializeField] private IslandMapUI islandMapUI;
        [SerializeField] private InventoryUI inventoryUI;
        [SerializeField] private GameObject deathOverlay;
        [SerializeField] private Text deathSubtitleText;
        [SerializeField] private Button checkpointRespawnButton;
        [SerializeField] private Button landingRespawnButton;
        [SerializeField] private GameObject pauseOverlay;
        [SerializeField] private Text pauseTitleText;
        [SerializeField] private Slider sensitivitySlider;
        [SerializeField] private Text sensitivityValueText;
        [SerializeField] private Slider pauseMasterVolumeSlider;
        [SerializeField] private Text pauseMasterVolumeValueText;
        [SerializeField] private Slider pauseSfxVolumeSlider;
        [SerializeField] private Text pauseSfxVolumeValueText;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button respawnButton;
        [SerializeField] private Button pauseMainMenuButton;
        [SerializeField] private GameObject endScreenOverlay;
        [SerializeField] private Text endStatsText;
        [SerializeField] private Button endContinueButton;
        [SerializeField] private Button endRestartButton;
        [SerializeField] private Button endMainMenuButton;
        [SerializeField] private PrologueIntroUI prologueUI;

        private struct BannerEntry
        {
            public string Title;
            public string Subtitle;
            public float Duration;
        }

        private struct HintEntry
        {
            public string Text;
            public float Duration;
        }

        private readonly Queue<BannerEntry> _bannerQueue = new Queue<BannerEntry>();
        private readonly Queue<HintEntry> _hintQueue = new Queue<HintEntry>();
        private float _bannerTimer;
        private float _bannerDuration = 3.5f;
        private bool _bannerActive;
        private float _hintTimer;
        private float _hintDuration = 6.5f;
        private float _hintDelayTimer;
        private bool _hintActive;
        private float _toastTimer;
        private float _toastDuration = 3.5f;
        private float _subtitleTimer;
        private float _hitmarkerTimer;
        private float _vignetteAlpha;
        private Object _activeBossOwner;
        private Vector3 _checkpointPos;
        private Quaternion _checkpointRot = Quaternion.identity;
        private float _lastCompassDeg = -999f;

        private static readonly string[] Cardinals = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        public KeypadUI KeypadUI => keypadUI;
        public IslandMapUI IslandMapUI => islandMapUI;
        public InventoryUI InventoryUI => inventoryUI;

        public bool IsKeypadOpen => keypadUI != null && keypadUI.IsOpen;
        public bool IsInventoryOpen => inventoryUI != null && inventoryUI.IsOpen;
        public bool IsMapOpen => islandMapUI != null && islandMapUI.IsOpen;
        public bool IsDeathScreenOpen => deathOverlay != null && deathOverlay.activeSelf;
        public bool IsEndScreenOpen => endScreenOverlay != null && endScreenOverlay.activeSelf;
        public bool IsPrologueOpen => prologueUI != null && prologueUI.IsOpen;
        public bool IsAnyModalOpen =>
            IsPrologueOpen ||
            IsKeypadOpen ||
            IsInventoryOpen ||
            IsMapOpen ||
            IsDeathScreenOpen ||
            IsEndScreenOpen ||
            (pauseOverlay != null && pauseOverlay.activeSelf);

        public void SkipPrologue() => prologueUI?.RequestSkip();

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
            if (playerInventory == null && playerController != null)
            {
                playerInventory = playerController.GetComponent<PlayerInventory>();
            }

            if (survivalSystem != null)
            {
                survivalSystem.OnStatsChanged += RefreshVitals;
                survivalSystem.OnDamaged += HandlePlayerDamaged;
                survivalSystem.OnHazmatChanged += RefreshHazmatBadge;
                survivalSystem.OnRadiationWarningChanged += RefreshRadiationWarning;
                survivalSystem.OnPlayerDied += HandlePlayerDied;
            }
            if (playerInventory != null)
            {
                playerInventory.OnInventoryChanged += RefreshEquipmentStrip;
                playerInventory.OnEquippedWeaponChanged += _ => RefreshEquipmentStrip();
            }

            _checkpointPos = landingSpawnPos;
            _checkpointRot = Quaternion.identity;

            if (resumeButton != null) resumeButton.onClick.AddListener(OnResumeClicked);
            if (respawnButton != null) respawnButton.onClick.AddListener(OnRespawnClicked);
            if (pauseMainMenuButton != null) pauseMainMenuButton.onClick.AddListener(OnReturnToMainMenuClicked);
            if (checkpointRespawnButton != null) checkpointRespawnButton.onClick.AddListener(OnCheckpointRespawnClicked);
            if (landingRespawnButton != null) landingRespawnButton.onClick.AddListener(OnLandingRespawnClicked);
            if (endContinueButton != null) endContinueButton.onClick.AddListener(OnEndContinueClicked);
            if (endRestartButton != null) endRestartButton.onClick.AddListener(OnEndRestartClicked);
            if (endMainMenuButton != null) endMainMenuButton.onClick.AddListener(OnReturnToMainMenuClicked);

            if (sensitivitySlider != null)
            {
                if (cameraRig != null)
                {
                    sensitivitySlider.value = cameraRig.MouseSensitivity;
                }
                UpdateSensitivityLabel(sensitivitySlider.value);
                sensitivitySlider.onValueChanged.AddListener(OnSensitivityChanged);
            }

            if (pauseMasterVolumeSlider != null)
            {
                float mv = AudioManager.Instance != null
                    ? AudioManager.Instance.MasterVolume
                    : PlayerPrefs.GetFloat(AudioManager.PrefMasterVol, 0.85f);
                pauseMasterVolumeSlider.value = mv;
                UpdateMasterVolumeLabel(mv);
                pauseMasterVolumeSlider.onValueChanged.AddListener(OnPauseMasterVolumeChanged);
            }

            if (pauseSfxVolumeSlider != null)
            {
                float sv = AudioManager.Instance != null
                    ? AudioManager.Instance.SFXVolume
                    : PlayerPrefs.GetFloat(AudioManager.PrefSfxVol, 0.85f);
                pauseSfxVolumeSlider.value = sv;
                UpdateSfxVolumeLabel(sv);
                pauseSfxVolumeSlider.onValueChanged.AddListener(OnPauseSfxVolumeChanged);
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
            if (deathOverlay != null) deathOverlay.SetActive(false);
            if (endScreenOverlay != null) endScreenOverlay.SetActive(false);
            if (bossBarGroup != null)
            {
                bossBarGroup.alpha = 0f;
                bossBarGroup.gameObject.SetActive(false);
            }
            if (fieldHintGroup != null) fieldHintGroup.alpha = 0f;
            if (damageVignetteGroup != null) damageVignetteGroup.alpha = 0f;
            RefreshVitals();
            RefreshTorchBadge(playerController != null && playerController.IsTorchOn);
            RefreshHazmatBadge();
            RefreshEquipmentStrip();
            RefreshRadiationWarning(survivalSystem != null && survivalSystem.ShowRadiationWarning);
            if (discoveryBannerGroup != null) discoveryBannerGroup.alpha = 0f;
            if (toastGroup != null) toastGroup.alpha = 0f;
            if (subtitleGroup != null) subtitleGroup.alpha = 0f;
            if (hitmarkerGroup != null) hitmarkerGroup.alpha = 0f;
            if (interactPromptGroup != null) interactPromptGroup.SetActive(false);
            SyncPauseStateFromModals();
        }

        private void OnDestroy()
        {
            if (survivalSystem != null)
            {
                survivalSystem.OnStatsChanged -= RefreshVitals;
                survivalSystem.OnDamaged -= HandlePlayerDamaged;
                survivalSystem.OnHazmatChanged -= RefreshHazmatBadge;
                survivalSystem.OnRadiationWarningChanged -= RefreshRadiationWarning;
                survivalSystem.OnPlayerDied -= HandlePlayerDied;
            }
            if (playerInventory != null)
            {
                playerInventory.OnInventoryChanged -= RefreshEquipmentStrip;
            }
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            UpdateCompass();
            UpdateInteractionPrompt();
            UpdateDiscoveryBanner();
            UpdateFieldHintBanner();
            UpdateToast();
            UpdateSubtitle();
            UpdateHitmarker();
            UpdateDamageVignette();
            UpdateRadiationPulse();
        }

        public void SetCheckpoint(Vector3 pos, float yawDeg)
        {
            _checkpointPos = pos;
            _checkpointRot = Quaternion.Euler(0f, yawDeg, 0f);
        }

        public void ShowBossHealth(Object owner, string bossName, float currentHp, float maxHp)
        {
            if (bossBarGroup == null) return;
            _activeBossOwner = owner;
            if (!bossBarGroup.gameObject.activeSelf) bossBarGroup.gameObject.SetActive(true);
            bossBarGroup.alpha = 1f;
            if (bossNameText != null) bossNameText.text = (bossName ?? "APEX THREAT").ToUpperInvariant();
            float frac = Mathf.Clamp01(currentHp / Mathf.Max(1f, maxHp));
            if (bossHealthFill != null) bossHealthFill.fillAmount = frac;
            if (bossHealthValueText != null) bossHealthValueText.text = $"{Mathf.CeilToInt(currentHp)} / {Mathf.CeilToInt(maxHp)}";
        }

        public void HideBossHealth(Object owner)
        {
            if (bossBarGroup == null) return;
            if (_activeBossOwner == null || _activeBossOwner == owner)
            {
                _activeBossOwner = null;
                bossBarGroup.alpha = 0f;
                if (bossBarGroup.gameObject.activeSelf) bossBarGroup.gameObject.SetActive(false);
            }
        }

        public void ShowFieldHint(string hint, float duration = 6.5f)
        {
            if (string.IsNullOrEmpty(hint) || fieldHintGroup == null || fieldHintText == null) return;
            _hintQueue.Enqueue(new HintEntry { Text = hint, Duration = Mathf.Max(2.0f, duration) });
            if (!_hintActive && _bannerActive)
            {
                _hintDelayTimer = Mathf.Max(_hintDelayTimer, 0.65f);
            }
        }

        public void FlashDamageVignette(float intensity = 0.85f)
        {
            _vignetteAlpha = Mathf.Max(_vignetteAlpha, Mathf.Clamp01(intensity));
        }

        public void SyncPauseStateFromModals()
        {
            bool anyOpen = IsAnyModalOpen;
            if (playerController != null)
            {
                playerController.SetPaused(anyOpen);
            }
            else
            {
                Cursor.lockState = anyOpen ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = anyOpen;
            }
        }

        public void ToggleInventory()
        {
            if (inventoryUI == null) return;
            if (inventoryUI.IsOpen)
            {
                inventoryUI.Close();
                return;
            }
            if (islandMapUI != null && islandMapUI.IsOpen) islandMapUI.Close();
            if (pauseOverlay != null && pauseOverlay.activeSelf) pauseOverlay.SetActive(false);
            inventoryUI.Open();
        }

        public void ToggleMap()
        {
            if (islandMapUI == null) return;
            if (islandMapUI.IsOpen)
            {
                islandMapUI.Close();
                return;
            }
            if (inventoryUI != null && inventoryUI.IsOpen) inventoryUI.Close();
            if (pauseOverlay != null && pauseOverlay.activeSelf) pauseOverlay.SetActive(false);
            islandMapUI.Open();
        }

        public void HandleEscapeKey()
        {
            if (IsKeypadOpen)
            {
                keypadUI.Close();
            }
            else if (IsInventoryOpen)
            {
                inventoryUI.Close();
            }
            else if (IsMapOpen)
            {
                islandMapUI.Close();
            }
            else
            {
                bool nextPause = pauseOverlay == null || !pauseOverlay.activeSelf;
                SetPauseMenuVisible(nextPause);
            }
            SyncPauseStateFromModals();
        }

        public void SetObjectiveDisplay(string header, string body)
        {
            if (objectivePanel != null) objectivePanel.SetActive(true);
            if (objectiveHeaderText != null) objectiveHeaderText.text = header ?? string.Empty;
            if (objectiveBodyText != null) objectiveBodyText.text = body ?? string.Empty;
            islandMapUI?.SetMissionHeader(header, body);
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

        public void ShowSubtitle(string line, float duration = 5.0f)
        {
            if (subtitleText == null || subtitleGroup == null || string.IsNullOrEmpty(line)) return;
            subtitleText.text = line;
            _subtitleTimer = Mathf.Max(1.0f, duration);
            subtitleGroup.alpha = 1f;
        }

        public void FlashHitmarker(bool isKill = false)
        {
            AudioManager.Instance?.PlaySfx2D(SfxId.Hitmarker, isKill ? 0.82f : 0.62f, isKill ? 1.10f : 0.96f, isKill ? 1.16f : 1.04f);
            if (hitmarkerGroup == null) return;
            _hitmarkerTimer = isKill ? 0.28f : 0.18f;
            hitmarkerGroup.alpha = 1f;
            foreach (Image img in hitmarkerGroup.GetComponentsInChildren<Image>(true))
            {
                img.color = isKill ? new Color(1.0f, 0.28f, 0.22f, 0.95f) : new Color(1.0f, 0.85f, 0.30f, 0.90f);
            }
        }

        public void ShowEndingScreen(float elapsedSeconds, int discoveredCount, int totalZones)
        {
            if (IsKeypadOpen) keypadUI.Close();
            if (IsInventoryOpen) inventoryUI.Close();
            if (IsMapOpen) islandMapUI.Close();
            SetPauseMenuVisible(false);

            if (endScreenOverlay != null) endScreenOverlay.SetActive(true);
            if (endStatsText != null)
            {
                int totalSec = Mathf.Max(0, Mathf.FloorToInt(elapsedSeconds));
                int mins = totalSec / 60;
                int secs = totalSec % 60;
                int hp = survivalSystem != null ? Mathf.CeilToInt(survivalSystem.Health) : 100;
                endStatsText.text =
                    $"SOS CARRIER LOCKED ONTO RESCUE FREQUENCY\n" +
                    $"SIGNAL SOURCE: OUTPOST-09 KORA ATOLL\n\n" +
                    $"Elapsed Survival Time : {mins:00}:{secs:00}\n" +
                    $"Locations Discovered  : {discoveredCount} / {totalZones}\n" +
                    $"Dr. Chris Mercer HP   : {hp}%\n" +
                    $"Evacuation Status     : COAST GUARD DISPATCHED";
            }
            SyncPauseStateFromModals();
        }

        public void RefreshTorchBadge(bool isOn)
        {
            bool hasTorch = playerInventory == null || playerInventory.HasItem(ItemId.Torch);
            if (torchBadgeBg != null)
            {
                torchBadgeBg.color = !hasTorch
                    ? new Color(0.11f, 0.13f, 0.16f, 0.72f)
                    : (isOn ? new Color(0.88f, 0.64f, 0.16f, 0.90f) : new Color(0.11f, 0.13f, 0.16f, 0.85f));
            }
            if (torchBadgeText != null)
            {
                torchBadgeText.text = !hasTorch ? "TORCH [LOCKED]" : (isOn ? "TORCH [F] ON" : "TORCH [F] OFF");
                torchBadgeText.color = !hasTorch
                    ? new Color(0.48f, 0.52f, 0.56f, 1f)
                    : (isOn ? new Color(0.08f, 0.08f, 0.09f, 1f) : new Color(0.74f, 0.78f, 0.82f, 1f));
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

        private void RefreshEquipmentStrip()
        {
            if (playerInventory == null) return;

            RefreshTorchBadge(playerController != null && playerController.IsTorchOn);

            WeaponSlot eq = playerInventory.EquippedWeapon;
            UpdateQuickSlot(0, ItemId.SurvivalKnife, eq == WeaponSlot.Knife, "[1] KNIFE");
            UpdateQuickSlot(1, ItemId.Pistol9mm, eq == WeaponSlot.Pistol, $"[2] PISTOL ({playerInventory.GetCount(ItemId.PistolAmmo)})");
            UpdateQuickSlot(2, ItemId.HuntingRifle, eq == WeaponSlot.Rifle, $"[3] RIFLE ({playerInventory.GetCount(ItemId.RifleAmmo)})");

            if (quickFoodText != null)
            {
                int food = playerInventory.GetTotalFoodCount();
                quickFoodText.text = $"[Q] FOOD x{food}";
                quickFoodText.color = food > 0 ? new Color(0.95f, 0.76f, 0.34f, 1f) : new Color(0.48f, 0.52f, 0.56f, 1f);
            }

            if (quickKeysHintText != null)
            {
                int circ = playerInventory.GetCount(ItemId.CircuitComponent);
                int batt = playerInventory.GetCount(ItemId.IndustrialBattery);
                quickKeysHintText.text = $"[G] STONE  [TAB] BAG  [M] MAP | {circ}C/{batt}B";
            }
        }

        private void UpdateQuickSlot(int index, ItemId required, bool equipped, string label)
        {
            bool owned = playerInventory.HasItem(required);
            if (weaponSlotBgs != null && index < weaponSlotBgs.Length && weaponSlotBgs[index] != null)
            {
                weaponSlotBgs[index].color = equipped
                    ? new Color(0.84f, 0.56f, 0.14f, 0.92f)
                    : (owned ? new Color(0.14f, 0.18f, 0.22f, 0.88f) : new Color(0.08f, 0.09f, 0.11f, 0.72f));
            }
            if (weaponSlotTexts != null && index < weaponSlotTexts.Length && weaponSlotTexts[index] != null)
            {
                weaponSlotTexts[index].text = owned ? label : $"[{index + 1}] ---";
                weaponSlotTexts[index].color = equipped
                    ? new Color(0.06f, 0.07f, 0.08f, 1f)
                    : (owned ? Color.white : new Color(0.42f, 0.45f, 0.48f, 1f));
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

        private void HandlePlayerDamaged(float amount)
        {
            FlashDamageVignette(Mathf.Clamp(amount / 28f, 0.35f, 0.95f));
        }

        private void HandlePlayerDied()
        {
            if (IsKeypadOpen) keypadUI.Close();
            if (IsInventoryOpen) inventoryUI.Close();
            if (IsMapOpen) islandMapUI.Close();
            SetPauseMenuVisible(false);
            if (bossBarGroup != null)
            {
                bossBarGroup.alpha = 0f;
                bossBarGroup.gameObject.SetActive(false);
            }
            _activeBossOwner = null;

            if (deathOverlay != null)
            {
                deathOverlay.SetActive(true);
                if (deathSubtitleText != null)
                {
                    deathSubtitleText.text = "Vital telemetry offline. Collected gear, weapons & mission clues are preserved.";
                }
            }
            else
            {
                SetPauseMenuVisible(true, "DR. CHRIS MERCER \u2014 KIA");
            }
            SyncPauseStateFromModals();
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
                AudioManager.Instance?.PlaySfx2D(SfxId.DiscoveryChime, 0.60f);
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

        private void UpdateFieldHintBanner()
        {
            if (fieldHintGroup == null) return;

            if (!_hintActive && _hintQueue.Count > 0)
            {
                if (_hintDelayTimer > 0f)
                {
                    _hintDelayTimer -= Time.unscaledDeltaTime;
                    fieldHintGroup.alpha = 0f;
                    return;
                }
                HintEntry next = _hintQueue.Dequeue();
                if (fieldHintText != null) fieldHintText.text = next.Text;
                _hintDuration = next.Duration;
                _hintTimer = next.Duration;
                _hintActive = true;
            }

            if (!_hintActive)
            {
                fieldHintGroup.alpha = 0f;
                return;
            }

            _hintTimer -= Time.unscaledDeltaTime;
            if (_hintTimer <= 0f)
            {
                _hintActive = false;
                fieldHintGroup.alpha = 0f;
                return;
            }

            float elapsed = _hintDuration - _hintTimer;
            float fadeIn = Mathf.Clamp01(elapsed / 0.35f);
            float fadeOut = Mathf.Clamp01(_hintTimer / 0.65f);
            fieldHintGroup.alpha = Mathf.Min(fadeIn, fadeOut);
        }

        private void UpdateToast()
        {
            if (toastGroup == null || _toastTimer <= 0f) return;
            _toastTimer -= Time.unscaledDeltaTime;
            toastGroup.alpha = Mathf.Clamp01(_toastTimer / 0.5f);
        }

        private void UpdateSubtitle()
        {
            if (subtitleGroup == null || _subtitleTimer <= 0f) return;
            _subtitleTimer -= Time.unscaledDeltaTime;
            subtitleGroup.alpha = Mathf.Clamp01(_subtitleTimer / 0.65f);
        }

        private void UpdateHitmarker()
        {
            if (hitmarkerGroup == null || _hitmarkerTimer <= 0f) return;
            _hitmarkerTimer -= Time.unscaledDeltaTime;
            hitmarkerGroup.alpha = Mathf.Clamp01(_hitmarkerTimer / 0.16f);
        }

        private void UpdateDamageVignette()
        {
            if (damageVignetteGroup == null) return;
            _vignetteAlpha = Mathf.MoveTowards(_vignetteAlpha, 0f, Time.unscaledDeltaTime * 2.1f);
            float lowHpFloor = 0f;
            if (survivalSystem != null && !survivalSystem.IsDead && survivalSystem.Health < 25f)
            {
                lowHpFloor = 0.22f + 0.14f * Mathf.Sin(Time.unscaledTime * 4.5f);
            }
            damageVignetteGroup.alpha = Mathf.Clamp01(Mathf.Max(_vignetteAlpha, lowHpFloor));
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
            SyncPauseStateFromModals();
        }

        private void OnRespawnClicked()
        {
            SetPauseMenuVisible(false);
            if (survivalSystem != null) survivalSystem.RespawnReset();
            ResetUnfinishedEncounters();
            if (playerController != null) playerController.RespawnAt(landingSpawnPos, Quaternion.identity);
            SyncPauseStateFromModals();
        }

        private void OnCheckpointRespawnClicked()
        {
            if (deathOverlay != null) deathOverlay.SetActive(false);
            SetPauseMenuVisible(false);
            if (survivalSystem != null) survivalSystem.RespawnAtCheckpointReset();
            ResetUnfinishedEncounters();
            if (playerController != null) playerController.RespawnAt(_checkpointPos, _checkpointRot);
            SyncPauseStateFromModals();
            ShowToast("RESPAWNED AT CHECKPOINT \u2014 GEAR & CLUES PRESERVED", 3.5f);
        }

        private void OnLandingRespawnClicked()
        {
            if (deathOverlay != null) deathOverlay.SetActive(false);
            OnRespawnClicked();
            ShowToast("RESPAWNED AT LANDING CLEARING \u2014 GEAR & CLUES PRESERVED", 3.5f);
        }

        private static void ResetUnfinishedEncounters()
        {
            EncounterZoneHook[] hooks = Object.FindObjectsByType<EncounterZoneHook>();
            for (int i = 0; i < hooks.Length; i++)
            {
                if (hooks[i] != null) hooks[i].ResetIfUncleared();
            }
        }

        private void OnEndContinueClicked()
        {
            if (endScreenOverlay != null) endScreenOverlay.SetActive(false);
            SyncPauseStateFromModals();
        }

        private void OnEndRestartClicked()
        {
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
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

        private void OnPauseMasterVolumeChanged(float value)
        {
            AudioManager.Instance?.SetMasterVolume(value);
            UpdateMasterVolumeLabel(value);
        }

        private void UpdateMasterVolumeLabel(float value)
        {
            if (pauseMasterVolumeValueText != null)
            {
                pauseMasterVolumeValueText.text = $"{Mathf.RoundToInt(value * 100f)}%";
            }
        }

        private void OnPauseSfxVolumeChanged(float value)
        {
            AudioManager.Instance?.SetSfxVolume(value);
            UpdateSfxVolumeLabel(value);
        }

        private void UpdateSfxVolumeLabel(float value)
        {
            if (pauseSfxVolumeValueText != null)
            {
                pauseSfxVolumeValueText.text = $"{Mathf.RoundToInt(value * 100f)}%";
            }
        }

        private void OnReturnToMainMenuClicked()
        {
            PlayerPrefs.Save();
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (Application.CanStreamedLevelBeLoaded("MainMenu"))
            {
                SceneManager.LoadScene("MainMenu");
            }
            else
            {
                SceneManager.LoadScene(0);
            }
        }
    }
}
