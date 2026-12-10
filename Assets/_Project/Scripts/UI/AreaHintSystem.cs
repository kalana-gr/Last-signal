using System.Collections;
using System.Collections.Generic;
using LastSignal.Inventory;
using LastSignal.Missions;
using LastSignal.Player;
using LastSignal.World;
using UnityEngine;

namespace LastSignal.UI
{
    /// <summary>
    /// Displays non-intrusive contextual dark-amber Field Hints once per key area
    /// by subscribing to all 23 DiscoveryZones and checking live inventory/mission state.
    /// </summary>
    public class AreaHintSystem : MonoBehaviour
    {
        [Header("Scene References")]
        [SerializeField] private PlayerInventory playerInventory;
        [SerializeField] private PlayerSurvivalSystem survivalSystem;
        [SerializeField] private MissionManager missionManager;
        [SerializeField] private SurvivalHUD survivalHUD;
        [SerializeField] private DiscoveryZone[] allDiscoveryZones;

        private readonly HashSet<string> _firedHints = new HashSet<string>();
        private DiscoveryZone _nuclearLabZone;
        private Transform _playerTr;
        private float _labProximityTimer = 1.0f;

        private void Start()
        {
            if (survivalHUD == null) survivalHUD = SurvivalHUD.Instance;
            if (playerInventory != null) _playerTr = playerInventory.transform;

            if (allDiscoveryZones != null)
            {
                for (int i = 0; i < allDiscoveryZones.Length; i++)
                {
                    DiscoveryZone dz = allDiscoveryZones[i];
                    if (dz == null) continue;
                    if (dz.locationId == "BLDG_NuclearLab_Airlock") _nuclearLabZone = dz;

                    DiscoveryZone captured = dz;
                    captured.OnZoneDiscovered.AddListener(() => HandleZoneEntered(captured));
                }
            }

            StartCoroutine(OpeningHintRoutine());
        }

        private IEnumerator OpeningHintRoutine()
        {
            while (SurvivalHUD.Instance != null && SurvivalHUD.Instance.IsPrologueOpen)
            {
                yield return null;
            }
            yield return new WaitForSeconds(2.0f);
            FireOnce("Opening_Landing",
                "Follow the trail North to the Mountain Overlook. Grab rations nearby, press [Q] to eat, or throw stones [G] to hunt rabbits & birds.");
        }

        private void Update()
        {
            // Re-check Nuclear Lab entrance when player returns later wearing Hazmat + Gas Mask
            if (_nuclearLabZone == null || _playerTr == null || _firedHints.Contains("NuclearLab_Protected")) return;

            _labProximityTimer -= Time.deltaTime;
            if (_labProximityTimer > 0f) return;
            _labProximityTimer = 1.0f;

            if (HasRadiationProtection() && Vector3.Distance(_playerTr.position, _nuclearLabZone.transform.position) <= 18f)
            {
                FireOnce("NuclearLab_Protected",
                    "Subject Zero guards the Reactor Hall \u2014 use concrete pillars for cover against thrown debris and keep distance to avoid being thrown. After clearing the lab, activate the Emergency Vent Override.");
            }
        }

        private void HandleZoneEntered(DiscoveryZone dz)
        {
            if (dz == null) return;
            string id = dz.locationId;

            switch (id)
            {
                case "LM_02_Overlook":
                    FireOnce("Overlook",
                        "Spot the crash smoke to the West (Aegis-4) and the Signal Tower to the East (Outpost-09). Press [M] to check your map.");
                    break;

                case "DZ_Aegis4_CrashSite":
                    FireOnce("Aegis4_Exterior",
                        "Search along the debris trail and inside the fuselage for 4 crew manifest clues to unlock the Captain's Locker. Check clues anytime in [Tab].");
                    break;

                case "DZ_Aegis4_Interior":
                    FireOnce("Aegis4_Interior",
                        "Grab the Survival Knife [1], Torch [F], and supplies inside the cabin. Enter the 4-digit crew PIN on the forward bulkhead keypad.");
                    break;

                case "LM_04_Outpost09":
                case "BLDG_Outpost09_MainGate":
                case "BLDG_Building1_SecurityWing":
                    FireOnce("Outpost_Bldg1",
                        "Search Building 1 for supplies, a battery, and security clues. Look closely at the Outpost founding plaque for Building 2's keypad hint.");
                    break;

                case "BLDG_Building2_OpsCommand":
                    FireOnce("Building2",
                        "Restore power with 2 Circuits at the junction box and enter the reversed founding year on the keypad. Stay armed \u2014 movement detected inside.");
                    break;

                case "BLDG_SignalTower":
                    FireOnce("SignalTower",
                        "Inspect the Tower Junction Box for required parts (10 Circuits, 4 Batteries) and check the Equipment Shack for the Coastal Caves map.");
                    break;

                case "LM_05_Cave1":
                case "BLDG_Cave1_TheNest":
                    FireOnce("Cave1",
                        "Toggle your Torch [F] in the dark. Mutated wolves pounce from mid-range \u2014 keep moving and loot the supply backpack deeper inside.");
                    break;

                case "LM_06_Cave2":
                case "BLDG_Cave2_TheDen":
                    FireOnce("Cave2",
                        "Danger: Mutated Bear territory. Dodge its heavy arm swipe and deadly bite, then search the fallen Security Officer for the Hunting Rifle [3].");
                    break;

                case "LM_07_ShipCove":
                case "BLDG_SSHorizon_Ship":
                    FireOnce("SSHorizon",
                        "Board up the hull ramp. An Alpha Werewolf stalks the Cargo Hold \u2014 knives barely scratch it! Keep distance and shoot with Pistol [2] or Rifle [3] to reach the Hazmat Locker.");
                    break;

                case "BLDG_NuclearLab_Airlock":
                    if (HasRadiationProtection())
                    {
                        FireOnce("NuclearLab_Protected",
                            "Subject Zero guards the Reactor Hall \u2014 use concrete pillars for cover against thrown debris and keep distance to avoid being thrown. After clearing the lab, activate the Emergency Vent Override.");
                    }
                    else
                    {
                        FireOnce("NuclearLab_NoHazmat",
                            "WARNING: Lethal radiation inside! Retrieve the Hazmat Suit & Gas Mask from SS Horizon before entering.");
                    }
                    break;

                case "CLR_HiddenScoutCamp":
                    FireOnce("ScoutCamp",
                        "Scavenge canned food and supplies around the site. Press [Q] to eat and keep Hunger above 80 to regenerate health.");
                    break;

                case "CLR_WreckedSupplyTruck":
                    FireOnce("SupplyTruck",
                        "Scavenge canned food and supplies around the site. Press [Q] to eat and keep Hunger above 80 to regenerate health.");
                    break;
            }
        }

        private bool HasRadiationProtection()
        {
            if (survivalSystem != null && survivalSystem.HasFullRadiationProtection) return true;
            return playerInventory != null
                && playerInventory.HasItem(ItemId.HazmatSuit)
                && playerInventory.HasItem(ItemId.GasMask);
        }

        private void FireOnce(string hintKey, string message)
        {
            if (_firedHints.Contains(hintKey)) return;
            _firedHints.Add(hintKey);
            survivalHUD?.ShowFieldHint(message, 6.5f);
        }
    }
}
