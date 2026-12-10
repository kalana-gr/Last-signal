using System.Collections;
using System.Collections.Generic;
using LastSignal.Audio;
using LastSignal.Inventory;
using LastSignal.Player;
using LastSignal.UI;
using LastSignal.World;
using UnityEngine;

namespace LastSignal.Missions
{
    public enum MissionStage
    {
        Mission1_HighGround = 1,
        Mission2_ScavengeAndOutpost = 2,
        Mission3_OpsCommand = 3,
        Mission4_TowerAndCaves = 4,
        Mission5_SSHorizon = 5,
        Mission6_NuclearLab = 6,
        Mission7_LastSignal = 7,
        Completed = 8
    }

    /// <summary>
    /// Tracks full 7-mission non-linear story progression for LAST SIGNAL, updating the top-right
    /// Objective Tracker, IslandMapUI intel reveals, narrative subtitles, and Mission 7 SOS Ending.
    /// </summary>
    public class MissionManager : MonoBehaviour
    {
        public static MissionManager Instance { get; private set; }

        [Header("Scene References")]
        [SerializeField] private PlayerInventory playerInventory;
        [SerializeField] private PlayerSurvivalSystem survivalSystem;
        [SerializeField] private SurvivalHUD survivalHUD;
        [SerializeField] private IslandMapUI islandMapUI;
        [SerializeField] private RadiationZone nuclearLabRadiation;
        [SerializeField] private DiscoveryZone[] allDiscoveryZones;

        [Header("Progression Flags")]
        [SerializeField] private MissionStage activeStage = MissionStage.Mission1_HighGround;
        [SerializeField] private bool reachedOverlook;
        [SerializeField] private bool planeLockerUnlocked;
        [SerializeField] private bool mission2AComplete;
        [SerializeField] private bool mission2BComplete;
        [SerializeField] private bool bldg2PowerRestored;
        [SerializeField] private bool bldg2Unlocked;
        [SerializeField] private bool mission3Complete;
        [SerializeField] private bool towerInspected;
        [SerializeField] private bool coastalMapCollected;
        [SerializeField] private bool cave1Looted;
        [SerializeField] private bool cave2Looted;
        [SerializeField] private bool mission4Complete;
        [SerializeField] private bool mission5Complete;
        [SerializeField] private bool labPartsLooted;
        [SerializeField] private bool mission6Complete;
        [SerializeField] private bool labDecontaminated;
        [SerializeField] private bool towerRepaired;
        [SerializeField] private bool sosBroadcasted;

        private readonly HashSet<int> _inspectedCrew = new HashSet<int>();
        private float _playTimeSeconds;

        public MissionStage ActiveStage => activeStage;
        public bool IsLabDecontaminated => labDecontaminated;
        public bool IsTowerRepaired => towerRepaired;
        public bool IsSosBroadcasted => sosBroadcasted;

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
            if (playerInventory != null)
            {
                playerInventory.OnItemAdded += HandleItemAdded;
            }

            if (allDiscoveryZones != null)
            {
                for (int i = 0; i < allDiscoveryZones.Length; i++)
                {
                    DiscoveryZone dz = allDiscoveryZones[i];
                    if (dz == null) continue;
                    DiscoveryZone captured = dz;
                    captured.OnZoneDiscovered.AddListener(() => HandleZoneDiscovered(captured));
                }
            }

            RefreshMissionState();
            StartCoroutine(OpeningSubtitleRoutine());
        }

        private IEnumerator OpeningSubtitleRoutine()
        {
            while (SurvivalHUD.Instance != null && SurvivalHUD.Instance.IsPrologueOpen)
            {
                yield return null;
            }
            yield return new WaitForSeconds(0.5f);
            survivalHUD?.ShowSubtitle(
                "Aegis-4 went down over Kora Atoll. Climb north toward the Mountain Overlook to survey the island.",
                6.5f);
        }

        private void OnDestroy()
        {
            if (playerInventory != null)
            {
                playerInventory.OnItemAdded -= HandleItemAdded;
            }
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!sosBroadcasted && survivalSystem != null && !survivalSystem.IsDead)
            {
                _playTimeSeconds += Time.deltaTime;
            }
        }

        private void HandleZoneDiscovered(DiscoveryZone dz)
        {
            if (dz == null) return;
            if (dz.locationId == "LM_02_Overlook")
            {
                NotifyOverlookReached();
            }
        }

        private void HandleItemAdded(ItemId id, int amount)
        {
            if (id == ItemId.Map_CoastalShipRoute && !coastalMapCollected)
            {
                coastalMapCollected = true;
                islandMapUI?.RevealLocationIds(
                    "LM_05_Cave1", "BLDG_Cave1_TheNest",
                    "LM_06_Cave2", "BLDG_Cave2_TheDen",
                    "LM_07_ShipCove", "BLDG_SSHorizon_Ship");
                survivalHUD?.ShowSubtitle(
                    "Coastal chart logged: Cave 1, Cave 2, and grounded freighter SS Horizon revealed on Map [M].",
                    6.0f);
            }

            if (id == ItemId.Doc_LabRadiation && !mission3Complete)
            {
                mission3Complete = true;
                survivalHUD?.ShowSubtitle(
                    "Director's dossier recovered: Nuclear Lab is lethally irradiated. Check the Signal Tower Shack for coastal intel.",
                    6.0f);
            }

            RefreshMissionState();
        }

        public void NotifyOverlookReached()
        {
            if (!reachedOverlook)
            {
                reachedOverlook = true;
                islandMapUI?.RevealLocationIds("DZ_Aegis4_CrashSite", "LM_04_Outpost09", "BLDG_Outpost09_MainGate");
                survivalHUD?.ShowSubtitle(
                    "Dark smoke rises from Aegis-4 to the West, and a 38m Signal Tower stands at Outpost-09 to the East.",
                    6.5f);
                RefreshMissionState();
            }
        }

        public void NotifyCrewClueInspected(int crewIndex)
        {
            _inspectedCrew.Add(crewIndex);
            RefreshMissionState();
        }

        public void NotifyPlaneLockerUnlocked()
        {
            planeLockerUnlocked = true;
            RefreshMissionState();
        }

        public void NotifyBldg2PowerRestored()
        {
            bldg2PowerRestored = true;
            RefreshMissionState();
        }

        public void NotifyBldg2Unlocked()
        {
            bldg2Unlocked = true;
            RefreshMissionState();
        }

        public void NotifyTowerInspected()
        {
            if (!towerInspected)
            {
                towerInspected = true;
                RefreshMissionState();
            }
        }

        public void NotifyTowerRepaired()
        {
            towerRepaired = true;
            survivalHUD?.ShowSubtitle(
                labDecontaminated
                    ? "Signal Tower online! Return to the Lab Master Control Room desk to broadcast the SOS."
                    : "Signal Tower powered! Decontaminate the Nuclear Lab next before broadcasting.",
                6.0f);
            RefreshMissionState();
        }

        public void NotifyLabDecontaminated()
        {
            labDecontaminated = true;
            survivalHUD?.ShowSubtitle(
                towerRepaired
                    ? "Radiation purged! Use the Radio Control Desk in this room to broadcast the SOS!"
                    : "Nuclear Lab purged! Now carry 10 Circuits & 4 Batteries to the Signal Tower Junction Box.",
                6.0f);
            RefreshMissionState();
        }

        public void NotifyPickupCollected(string pickupId, ItemGrant[] grants)
        {
            if (pickupId == "Bldg1_Battery") mission2BComplete = mission2BComplete || (playerInventory != null && playerInventory.HasItem(ItemId.Note_OutpostPinClue));
            if (pickupId == "Cave1_SupplyBackpack") cave1Looted = true;
            if (pickupId == "Cave2_OfficerGear") cave2Looted = true;
            if (pickupId == "Lab_GeneratorRackParts") labPartsLooted = true;
            RefreshMissionState();
        }

        public void NotifyEncounterCleared(string encounterId)
        {
            RefreshMissionState();
        }

        public void TriggerSosBroadcastEnding()
        {
            if (sosBroadcasted) return;
            sosBroadcasted = true;
            activeStage = MissionStage.Completed;

            AudioManager.Instance?.PlaySfx2D(SfxId.SOSBroadcastMorse, 0.90f);
            int disc = islandMapUI != null ? islandMapUI.GetDiscoveredCount() : 0;
            int total = allDiscoveryZones != null ? allDiscoveryZones.Length : 23;
            survivalHUD?.SetObjectiveDisplay("LAST SIGNAL — RESCUE TRANSMITTED", "SOS signal received by Coast Guard.");
            survivalHUD?.ShowEndingScreen(_playTimeSeconds, disc, total);
        }

        private void RefreshMissionState()
        {
            if (playerInventory != null)
            {
                bool hasPlaneGear = playerInventory.HasItem(ItemId.Backpack)
                                 && playerInventory.HasItem(ItemId.SurvivalKnife)
                                 && playerInventory.HasItem(ItemId.Torch)
                                 && playerInventory.HasItem(ItemId.BrokenSatPhone)
                                 && playerInventory.HasItem(ItemId.Pistol9mm);
                if (hasPlaneGear && planeLockerUnlocked) mission2AComplete = true;

                bool hasB1Note = playerInventory.HasItem(ItemId.Note_OutpostPinClue);
                if (hasB1Note && (playerInventory.HasItem(ItemId.IndustrialBattery) || mission2BComplete))
                    mission2BComplete = true;

                if (playerInventory.HasItem(ItemId.Doc_LabRadiation)) mission3Complete = true;
                if (playerInventory.HasItem(ItemId.Map_CoastalShipRoute)) coastalMapCollected = true;
                if (coastalMapCollected && cave1Looted && cave2Looted) mission4Complete = true;
                if (playerInventory.HasItem(ItemId.HazmatSuit) && playerInventory.HasItem(ItemId.GasMask)) mission5Complete = true;
                if (labPartsLooted) mission6Complete = true;
            }

            if (sosBroadcasted)
            {
                activeStage = MissionStage.Completed;
                survivalHUD?.SetObjectiveDisplay("RESCUE TRANSMITTED", "You restored Outpost-09 and sent the Last Signal.");
                return;
            }

            if (!reachedOverlook)
            {
                activeStage = MissionStage.Mission1_HighGround;
                survivalHUD?.SetObjectiveDisplay(
                    "MISSION 1 — HIGH GROUND",
                    "Climb North to the Mountain Overlook Survey Beacon (600, 440).");
                return;
            }

            if (!mission2AComplete || !mission2BComplete)
            {
                activeStage = MissionStage.Mission2_ScavengeAndOutpost;
                string s2A = mission2AComplete
                    ? "[DONE] Search Aegis-4 & Captain's Locker"
                    : $"[ ] Search Aegis-4 Wreck (West): Torch, Gear & Crew Tags ({_inspectedCrew.Count}/4 -> PIN)";
                string s2B = mission2BComplete
                    ? "[DONE] Search Outpost-09 Building 1"
                    : "[ ] Search Outpost Building 1 (East): Parts & PIN Memo";
                survivalHUD?.SetObjectiveDisplay("MISSION 2 — WRECK & OUTPOST", $"{s2A}\n{s2B}");
                return;
            }

            if (!mission3Complete)
            {
                activeStage = MissionStage.Mission3_OpsCommand;
                string step = !bldg2PowerRestored
                    ? "Repair Building 2 Junction Box (2 Circuit Components)"
                    : (!bldg2Unlocked
                        ? "Unlock Building 2 Ops Keypad (Hint: Bldg 1 Memo / Plaque)"
                        : "Search the Director's Office for the Classified Lab Dossier");
                survivalHUD?.SetObjectiveDisplay("MISSION 3 — OPS COMMAND", step);
                return;
            }

            if (!mission4Complete)
            {
                activeStage = MissionStage.Mission4_TowerAndCaves;
                string mShack = coastalMapCollected ? "[DONE] Tower Shack Map" : "[ ] Check Tower Junction Box & Shack Map";
                string mC1 = cave1Looted ? "[DONE] Cave 1 Supplies" : "[ ] Loot Cave 1 (The Nest)";
                string mC2 = cave2Looted ? "[DONE] Cave 2 Security Gear" : "[ ] Loot Cave 2 (The Den)";
                survivalHUD?.SetObjectiveDisplay("MISSION 4 — TOWER & CAVES", $"{mShack}\n{mC1}  |  {mC2}");
                return;
            }

            if (!mission5Complete)
            {
                activeStage = MissionStage.Mission5_SSHorizon;
                survivalHUD?.SetObjectiveDisplay(
                    "MISSION 5 \u2014 SS HORIZON",
                    "Board SS Horizon in Ship Cove, defeat the Werewolf from range, and open the Cargo Hold Hazmat Locker.");
                return;
            }

            if (!mission6Complete)
            {
                activeStage = MissionStage.Mission6_NuclearLab;
                survivalHUD?.SetObjectiveDisplay(
                    "MISSION 6 — INTO THE NUCLEAR LAB",
                    "Enter the Nuclear Lab Reactor Hall & loot the final parts from Lab_GeneratorRack.");
                return;
            }

            activeStage = MissionStage.Mission7_LastSignal;
            int circ = playerInventory != null ? playerInventory.GetCount(ItemId.CircuitComponent) : 0;
            int batt = playerInventory != null ? playerInventory.GetCount(ItemId.IndustrialBattery) : 0;
            string dStep = labDecontaminated
                ? "[DONE] Nuclear Lab Decontaminated"
                : "[7A] Activate Emergency Vent Override Panel (Lab Control Room)";
            string tStep = towerRepaired
                ? "[DONE] Signal Tower Online"
                : $"[7B] Repair Signal Tower Box ({circ}/10 Circuits, {batt}/4 Batteries)";
            string rStep = (labDecontaminated && towerRepaired)
                ? "[7C] Broadcast SOS at Lab Radio Control Desk!"
                : "[7C] Broadcast SOS once Lab is purged & Tower is online";
            survivalHUD?.SetObjectiveDisplay("MISSION 7 — LAST SIGNAL", $"{dStep}\n{tStep}\n{rStep}");
        }
    }
}
