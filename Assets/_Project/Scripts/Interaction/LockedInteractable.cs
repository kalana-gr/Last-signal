using LastSignal.Audio;
using LastSignal.Inventory;
using LastSignal.Missions;
using LastSignal.Player;
using LastSignal.UI;
using LastSignal.World;
using UnityEngine;

namespace LastSignal.Interaction
{
    public enum LockMode
    {
        PinKeypad,
        ProxyToTarget,
        CircuitRepair,
        PowerAndPinDoor,
        SignalTowerRepair,
        HazmatWarningAirlock,
        EmergencyVentOverride,
        RadioBroadcastDesk,
        RevealLockerOnOpen,
        SurveyBeacon,
        PlaqueJournal
    }

    /// <summary>
    /// Wraps doors, lockers, keypads, junction boxes, and story consoles with puzzle/inventory gates
    /// and notifies MissionManager on state changes.
    /// </summary>
    public class LockedInteractable : MonoBehaviour, IInteractable
    {
        [Header("Mode & State")]
        [SerializeField] private LockMode mode = LockMode.PinKeypad;
        [SerializeField] private bool isUnlocked;
        [SerializeField] private string lockedPrompt = "Unlock";
        [SerializeField] private string unlockedToast = "Unlocked";

        [Header("PIN & Prerequisite")]
        [SerializeField] private string expectedPin = "4295";
        [SerializeField] private string keypadTitle = "SECURITY KEYPAD";
        [SerializeField] private string keypadHint = "Enter 4-digit PIN";
        [SerializeField] private LockedInteractable requiredPrerequisite;
        [SerializeField] private LockedInteractable proxyTarget;

        [Header("Repair Requirements")]
        [SerializeField] private int requiredCircuits;
        [SerializeField] private int requiredBatteries;

        [Header("Scene Links")]
        [SerializeField] private AnimatedInteractable targetAnimated;
        [SerializeField] private AnimatedInteractable secondaryAnimated;
        [SerializeField] private Renderer statusLightRenderer;
        [SerializeField] private RadiationZone targetRadiationZone;
        [SerializeField] private WorldPickup[] gatedPickups;

        public bool IsUnlocked => isUnlocked;
        public LockMode Mode => mode;

        public void ConfigurePin(
            string title,
            string hint,
            string pin,
            string prompt,
            string successToast,
            AnimatedInteractable animTarget,
            WorldPickup[] revealsOnUnlock)
        {
            mode = LockMode.PinKeypad;
            isUnlocked = false;
            keypadTitle = title;
            keypadHint = hint;
            expectedPin = pin;
            lockedPrompt = prompt;
            unlockedToast = successToast;
            targetAnimated = animTarget;
            gatedPickups = revealsOnUnlock;
        }

        public void ConfigureProxy(LockedInteractable target, AnimatedInteractable fallbackUnlockedAnim = null)
        {
            mode = LockMode.ProxyToTarget;
            proxyTarget = target;
            targetAnimated = fallbackUnlockedAnim;
        }

        public void ConfigureCircuitRepair(
            int circuitsNeeded,
            string prompt,
            string successToast,
            Renderer statusRenderer)
        {
            mode = LockMode.CircuitRepair;
            isUnlocked = false;
            requiredCircuits = circuitsNeeded;
            lockedPrompt = prompt;
            unlockedToast = successToast;
            statusLightRenderer = statusRenderer;
        }

        public void ConfigurePowerAndPin(
            LockedInteractable powerBox,
            string title,
            string hint,
            string pin,
            string prompt,
            string successToast,
            AnimatedInteractable doorAnim)
        {
            mode = LockMode.PowerAndPinDoor;
            isUnlocked = false;
            requiredPrerequisite = powerBox;
            keypadTitle = title;
            keypadHint = hint;
            expectedPin = pin;
            lockedPrompt = prompt;
            unlockedToast = successToast;
            targetAnimated = doorAnim;
        }

        public void ConfigureSignalTowerRepair(
            int circuitsNeeded,
            int batteriesNeeded,
            AnimatedInteractable boxDoorAnim,
            AnimatedInteractable dishAnim,
            Renderer statusRenderer)
        {
            mode = LockMode.SignalTowerRepair;
            isUnlocked = false;
            requiredCircuits = circuitsNeeded;
            requiredBatteries = batteriesNeeded;
            targetAnimated = boxDoorAnim;
            secondaryAnimated = dishAnim;
            statusLightRenderer = statusRenderer;
        }

        public void ConfigureLabControl(
            LockMode controlMode,
            AnimatedInteractable animTarget,
            RadiationZone radZone = null)
        {
            mode = controlMode;
            isUnlocked = false;
            targetAnimated = animTarget;
            targetRadiationZone = radZone;
        }

        public void ConfigureLockerReveal(AnimatedInteractable lockerDoor, WorldPickup[] revealsOnOpen)
        {
            mode = LockMode.RevealLockerOnOpen;
            isUnlocked = true;
            targetAnimated = lockerDoor;
            gatedPickups = revealsOnOpen;
        }

        public void ConfigureSimpleStory(LockMode storyMode, string prompt)
        {
            mode = storyMode;
            lockedPrompt = prompt;
        }

        public string GetPromptText(GameObject interactor)
        {
            PlayerInventory inv = ResolveInventory(interactor);
            PlayerSurvivalSystem surv = ResolveSurvival(interactor);

            switch (mode)
            {
                case LockMode.ProxyToTarget:
                    if (proxyTarget != null && !proxyTarget.IsUnlocked)
                        return proxyTarget.GetPromptText(interactor);
                    return targetAnimated != null ? targetAnimated.GetPromptText(interactor) : lockedPrompt;

                case LockMode.PinKeypad:
                    if (!isUnlocked) return lockedPrompt;
                    return targetAnimated != null ? targetAnimated.GetPromptText(interactor) : "Open";

                case LockMode.CircuitRepair:
                    if (isUnlocked) return "Junction Box [POWER RESTORED]";
                    int cHave = inv != null ? inv.GetCount(ItemId.CircuitComponent) : 0;
                    return $"{lockedPrompt} ({cHave}/{requiredCircuits} Circuits)";

                case LockMode.PowerAndPinDoor:
                    if (isUnlocked) return targetAnimated != null ? targetAnimated.GetPromptText(interactor) : "Open Door";
                    if (requiredPrerequisite != null && !requiredPrerequisite.IsUnlocked)
                        return "Ops Command Keypad [NO POWER \u2014 Repair Circuit Box]";
                    return lockedPrompt;

                case LockMode.SignalTowerRepair:
                    if (isUnlocked) return "Signal Tower Junction Box [RELAY ONLINE]";
                    int tc = inv != null ? inv.GetCount(ItemId.CircuitComponent) : 0;
                    int tb = inv != null ? inv.GetCount(ItemId.IndustrialBattery) : 0;
                    return (tc >= requiredCircuits && tb >= requiredBatteries)
                        ? $"Repair Signal Tower [{requiredCircuits} Circuits + {requiredBatteries} Batteries]"
                        : $"Inspect Signal Tower Box (Need {tc}/{requiredCircuits} Circuits, {tb}/{requiredBatteries} Batteries)";

                case LockMode.HazmatWarningAirlock:
                    string baseAir = targetAnimated != null ? targetAnimated.GetPromptText(interactor) : "Open Airlock";
                    if (targetRadiationZone != null && targetRadiationZone.IsRadiationActive &&
                        (surv == null || !surv.HasFullRadiationProtection))
                    {
                        return $"{baseAir} [WARNING: LETHAL RADIATION \u2014 HAZMAT REQUIRED]";
                    }
                    return baseAir;

                case LockMode.EmergencyVentOverride:
                    return isUnlocked ? "Emergency Vent Override [DECONTAMINATED]" : "Activate Emergency Vent Override";

                case LockMode.RadioBroadcastDesk:
                    if (isUnlocked) return "Radio Control Desk [SOS TRANSMITTED]";
                    if (MissionManager.Instance != null && !MissionManager.Instance.IsLabDecontaminated)
                        return "Lab Radio Desk [OFFLINE \u2014 Decontaminate Lab First]";
                    if (MissionManager.Instance != null && !MissionManager.Instance.IsTowerRepaired)
                        return "Lab Radio Desk [NO CARRIER \u2014 Repair Signal Tower First]";
                    return "Broadcast SOS Distress Signal";

                case LockMode.RevealLockerOnOpen:
                    return targetAnimated != null ? targetAnimated.GetPromptText(interactor) : "Open Locker";

                default:
                    return lockedPrompt;
            }
        }

        public bool CanInteract(GameObject interactor)
        {
            switch (mode)
            {
                case LockMode.ProxyToTarget:
                    if (proxyTarget != null && !proxyTarget.IsUnlocked) return proxyTarget.CanInteract(interactor);
                    return targetAnimated != null && targetAnimated.CanInteract(interactor);

                case LockMode.CircuitRepair:
                case LockMode.SignalTowerRepair:
                case LockMode.EmergencyVentOverride:
                case LockMode.RadioBroadcastDesk:
                    return !isUnlocked;

                case LockMode.PinKeypad:
                case LockMode.PowerAndPinDoor:
                    if (!isUnlocked) return true;
                    return targetAnimated == null || targetAnimated.CanInteract(interactor);

                default:
                    return true;
            }
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract(interactor)) return;

            PlayerInventory inv = ResolveInventory(interactor);
            PlayerSurvivalSystem surv = ResolveSurvival(interactor);

            switch (mode)
            {
                case LockMode.ProxyToTarget:
                    if (proxyTarget != null && !proxyTarget.IsUnlocked)
                        proxyTarget.Interact(interactor);
                    else if (targetAnimated != null)
                        targetAnimated.Interact(interactor);
                    break;

                case LockMode.PinKeypad:
                    if (isUnlocked)
                    {
                        targetAnimated?.Interact(interactor);
                    }
                    else
                    {
                        OpenKeypad(OnPinUnlocked);
                    }
                    break;

                case LockMode.CircuitRepair:
                    HandleCircuitRepair(inv);
                    break;

                case LockMode.PowerAndPinDoor:
                    if (isUnlocked)
                    {
                        targetAnimated?.Interact(interactor);
                    }
                    else if (requiredPrerequisite != null && !requiredPrerequisite.IsUnlocked)
                    {
                        SurvivalHUD.Instance?.ShowToast("NO POWER \u2014 Repair Circuit Junction Box with 2 Circuit Components", 3.8f);
                    }
                    else
                    {
                        OpenKeypad(OnPowerAndPinUnlocked);
                    }
                    break;

                case LockMode.SignalTowerRepair:
                    HandleSignalTowerRepair(inv);
                    break;

                case LockMode.HazmatWarningAirlock:
                    targetAnimated?.Interact(interactor);
                    if (targetRadiationZone != null && targetRadiationZone.IsRadiationActive &&
                        (surv == null || !surv.HasFullRadiationProtection))
                    {
                        SurvivalHUD.Instance?.ShowToast("DANGER: HIGH RADIATION \u2014 EQUIP HAZMAT SUIT & GAS MASK FROM SS HORIZON", 4.5f);
                    }
                    break;

                case LockMode.EmergencyVentOverride:
                    isUnlocked = true;
                    targetAnimated?.SetOpen(true);
                    targetRadiationZone?.DecontaminateLab();
                    SetStatusEmissiveGreen(true);
                    SurvivalHUD.Instance?.ShowToast("EMERGENCY VENTS OPEN \u2014 LAB DECONTAMINATED", 4.5f);
                    MissionManager.Instance?.NotifyLabDecontaminated();
                    break;

                case LockMode.RadioBroadcastDesk:
                    HandleRadioBroadcast();
                    break;

                case LockMode.RevealLockerOnOpen:
                    targetAnimated?.Interact(interactor);
                    if (targetAnimated != null && targetAnimated.IsOpen)
                    {
                        RevealGatedPickups();
                    }
                    break;

                case LockMode.SurveyBeacon:
                    SurvivalHUD.Instance?.ShowToast("OVERLOOK SURVEYED \u2014 AEGIS-4 & OUTPOST-09 MARKED ON MAP [M]", 4.2f);
                    MissionManager.Instance?.NotifyOverlookReached();
                    break;

                case LockMode.PlaqueJournal:
                    inv?.RecordJournalNote(
                        "Plaque_Outpost1987",
                        "OUTPOST-09 FOUNDING PLAQUE",
                        "Bronze Wall Plaque in Building 1 Security Office:\n\n\"OUTPOST-09 \u2014 ESTABLISHED 1987 \u2014 AUTHORIZED PERSONNEL ONLY\"");
                    SurvivalHUD.Instance?.ShowToast("OUTPOST-09 \u2014 ESTABLISHED 1987 \u2014 AUTHORIZED PERSONNEL ONLY", 4.2f);
                    break;
            }
        }

        private void OpenKeypad(System.Action onSuccess)
        {
            if (SurvivalHUD.Instance != null && SurvivalHUD.Instance.KeypadUI != null)
            {
                SurvivalHUD.Instance.KeypadUI.Open(keypadTitle, keypadHint, expectedPin, onSuccess);
            }
            else
            {
                Debug.LogWarning("[LAST SIGNAL] KeypadUI missing on SurvivalHUD.");
            }
        }

        private void OnPinUnlocked()
        {
            isUnlocked = true;
            targetAnimated?.SetOpen(true);
            RevealGatedPickups();
            SurvivalHUD.Instance?.ShowToast(unlockedToast, 4.0f);
            MissionManager.Instance?.NotifyPlaneLockerUnlocked();
        }

        private void OnPowerAndPinUnlocked()
        {
            isUnlocked = true;
            targetAnimated?.SetOpen(true);
            SurvivalHUD.Instance?.ShowToast(unlockedToast, 4.0f);
            MissionManager.Instance?.NotifyBldg2Unlocked();
        }

        private void HandleCircuitRepair(PlayerInventory inv)
        {
            int cur = inv != null ? inv.GetCount(ItemId.CircuitComponent) : 0;
            if (inv == null || cur < requiredCircuits)
            {
                SurvivalHUD.Instance?.ShowToast($"Requires {requiredCircuits} Circuit Components ({cur}/{requiredCircuits} collected)", 3.5f);
                return;
            }

            inv.ConsumeItem(ItemId.CircuitComponent, requiredCircuits);
            isUnlocked = true;
            SetStatusEmissiveGreen(true);
            AudioManager.Instance?.PlaySfx3D(SfxId.KeypadGranted, transform.position, 0.75f, 2f, 22f);
            SurvivalHUD.Instance?.ShowToast(unlockedToast, 3.8f);
            MissionManager.Instance?.NotifyBldg2PowerRestored();
        }

        private void HandleSignalTowerRepair(PlayerInventory inv)
        {
            MissionManager.Instance?.NotifyTowerInspected();

            int c = inv != null ? inv.GetCount(ItemId.CircuitComponent) : 0;
            int b = inv != null ? inv.GetCount(ItemId.IndustrialBattery) : 0;
            if (inv == null || c < requiredCircuits || b < requiredBatteries)
            {
                SurvivalHUD.Instance?.ShowToast(
                    $"Requires {requiredCircuits} Circuits ({c}/{requiredCircuits}) & {requiredBatteries} Batteries ({b}/{requiredBatteries})",
                    4.2f);
                return;
            }

            inv.ConsumeItem(ItemId.CircuitComponent, requiredCircuits);
            inv.ConsumeItem(ItemId.IndustrialBattery, requiredBatteries);
            isUnlocked = true;

            targetAnimated?.SetOpen(true);
            secondaryAnimated?.SetOpen(true);
            SetStatusEmissiveGreen(true);
            AudioManager.Instance?.PlaySfx3D(SfxId.TowerPowerUp, transform.position, 0.92f, 6f, 65f);

            SurvivalHUD.Instance?.ShowToast("SIGNAL TOWER REPAIRED \u2014 RADAR DISH ONLINE", 4.5f);
            MissionManager.Instance?.NotifyTowerRepaired();
        }

        private void HandleRadioBroadcast()
        {
            if (MissionManager.Instance == null) return;
            if (!MissionManager.Instance.IsLabDecontaminated)
            {
                SurvivalHUD.Instance?.ShowToast("LAB RADIATION ACTIVE \u2014 Use Emergency Vent Override Panel first", 4.0f);
                return;
            }
            if (!MissionManager.Instance.IsTowerRepaired)
            {
                SurvivalHUD.Instance?.ShowToast("SIGNAL TOWER OFFLINE \u2014 Install 10 Circuits & 4 Batteries at Signal Tower", 4.0f);
                return;
            }

            isUnlocked = true;
            SetStatusEmissiveGreen(true);
            MissionManager.Instance.TriggerSosBroadcastEnding();
        }

        private void RevealGatedPickups()
        {
            if (gatedPickups == null) return;
            for (int i = 0; i < gatedPickups.Length; i++)
            {
                if (gatedPickups[i] != null)
                {
                    gatedPickups[i].SetLockedByContainer(false);
                }
            }
        }

        private void SetStatusEmissiveGreen(bool active)
        {
            if (statusLightRenderer == null) return;
            Material mat = statusLightRenderer.material;
            if (mat == null) return;
            Color c = active ? new Color(0.14f, 1.0f, 0.34f) : new Color(1.0f, 0.34f, 0.08f);
            mat.SetColor("_BaseColor", c);
            mat.SetColor("_EmissionColor", c * (active ? 4.5f : 2.2f));
            mat.EnableKeyword("_EMISSION");
        }

        private static PlayerInventory ResolveInventory(GameObject go)
        {
            if (go == null) return null;
            PlayerInventory inv = go.GetComponent<PlayerInventory>();
            return inv != null ? inv : go.GetComponentInParent<PlayerInventory>();
        }

        private static PlayerSurvivalSystem ResolveSurvival(GameObject go)
        {
            if (go == null) return null;
            PlayerSurvivalSystem s = go.GetComponent<PlayerSurvivalSystem>();
            return s != null ? s : go.GetComponentInParent<PlayerSurvivalSystem>();
        }
    }
}
