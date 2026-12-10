using LastSignal.Inventory;
using LastSignal.Missions;
using LastSignal.UI;
using UnityEngine;

namespace LastSignal.Interaction
{
    /// <summary>
    /// Inspectable crew manifest tag at CrewBody_Slot_01..04 revealing sequential PIN digits (4-2-9-5)
    /// for Aegis-4's forward Captain's Locker.
    /// </summary>
    public class CrewClueInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private int crewIndex = 1;
        [SerializeField] private int pinDigit = 4;
        [SerializeField] private string crewMemberName = "Flight Officer";
        [SerializeField] private string roleTitle = "Aegis-4 Crew";
        [SerializeField] private string logQuote = "Locker digit recorded.";
        [SerializeField] private bool inspected;

        public int CrewIndex => crewIndex;
        public int PinDigit => pinDigit;

        public void Configure(int index, int digit, string crewName, string role, string quote)
        {
            crewIndex = index;
            pinDigit = digit;
            crewMemberName = crewName;
            roleTitle = role;
            logQuote = quote;
        }

        public string GetPromptText(GameObject interactor)
        {
            return inspected
                ? $"Re-check Crew Tag #{crewIndex} ({crewMemberName} \u2014 Digit {pinDigit})"
                : $"Inspect Crew Body #{crewIndex} ({roleTitle})";
        }

        public bool CanInteract(GameObject interactor)
        {
            return true;
        }

        public void Interact(GameObject interactor)
        {
            if (interactor == null) return;
            PlayerInventory inv = interactor.GetComponent<PlayerInventory>();
            if (inv == null) inv = interactor.GetComponentInParent<PlayerInventory>();
            if (inv == null) return;

            inspected = true;
            inv.RecordCrewClueDigit(crewIndex, pinDigit, crewMemberName, logQuote);

            int count = inv.DiscoveredCrewClueCount;
            if (SurvivalHUD.Instance != null)
            {
                string toast = count >= 4
                    ? $"CREW TAG #{crewIndex}: DIGIT [{pinDigit}] \u2014 FULL CAPTAIN LOCKER PIN: 4295"
                    : $"CREW TAG #{crewIndex} ({crewMemberName}): DIGIT [{pinDigit}] ({count}/4 LOGGED)";
                SurvivalHUD.Instance.ShowToast(toast, 4.2f);
                SurvivalHUD.Instance.ShowSubtitle($"Crew #{crewIndex} ({crewMemberName}): \"{logQuote}\"", 5.5f);
            }

            MissionManager.Instance?.NotifyCrewClueInspected(crewIndex);
        }
    }
}
