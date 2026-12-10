using System.Text;
using LastSignal.Audio;
using LastSignal.Inventory;
using LastSignal.Missions;
using LastSignal.UI;
using UnityEngine;

namespace LastSignal.Interaction
{
    /// <summary>
    /// World lootable item or supply bundle implementing IInteractable.
    /// Can remain hidden/locked inside a container (e.g., Captain's Locker, Hazmat Locker) until unlocked.
    /// </summary>
    public class WorldPickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private string pickupId;
        [SerializeField] private string customPrompt = "Take Item";
        [SerializeField] private string pickupSubtitle;
        [SerializeField] private ItemGrant[] items;
        [SerializeField] private bool isCollected;
        [SerializeField] private bool lockedByContainer;
        [SerializeField] private bool hideVisualsWhileLocked = true;
        [SerializeField] private bool destroyVisualsOnCollect = true;

        public string PickupId => pickupId;
        public bool IsCollected => isCollected;
        public ItemGrant[] Items => items;

        public void Configure(
            string id,
            string prompt,
            ItemGrant[] grants,
            string subtitle = null,
            bool startLocked = false)
        {
            pickupId = id;
            customPrompt = prompt;
            items = grants;
            pickupSubtitle = subtitle;
            SetLockedByContainer(startLocked);
        }

        public void SetLockedByContainer(bool locked)
        {
            lockedByContainer = locked;
            if (isCollected) return;

            foreach (Collider col in GetComponents<Collider>())
            {
                col.enabled = !locked;
            }
            if (hideVisualsWhileLocked)
            {
                foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = !locked;
                }
            }
        }

        public int GetItemCount(ItemId id)
        {
            if (items == null) return 0;
            int total = 0;
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i].itemId == id) total += items[i].amount;
            }
            return total;
        }

        public string GetPromptText(GameObject interactor)
        {
            return customPrompt;
        }

        public bool CanInteract(GameObject interactor)
        {
            return !isCollected && !lockedByContainer;
        }

        public void Interact(GameObject interactor)
        {
            if (!CanInteract(interactor) || interactor == null) return;

            PlayerInventory inv = interactor.GetComponent<PlayerInventory>();
            if (inv == null) inv = interactor.GetComponentInParent<PlayerInventory>();
            if (inv == null) return;

            var summary = new StringBuilder();
            if (items != null)
            {
                for (int i = 0; i < items.Length; i++)
                {
                    ItemGrant g = items[i];
                    inv.AddItem(g.itemId, g.amount);
                    if (summary.Length > 0) summary.Append(", ");
                    string name = ItemCatalog.GetDisplayName(g.itemId);
                    summary.Append(g.amount > 1 ? $"{name} x{g.amount}" : name);
                }
            }

            isCollected = true;
            AudioManager.Instance?.PlaySfx2D(SfxId.PickupItem, 0.72f, 0.96f, 1.06f);
            foreach (Collider col in GetComponents<Collider>())
            {
                col.enabled = false;
            }
            if (destroyVisualsOnCollect)
            {
                foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                {
                    r.enabled = false;
                }
            }

            if (SurvivalHUD.Instance != null)
            {
                SurvivalHUD.Instance.ShowToast($"COLLECTED: {summary}", 3.5f);
                if (!string.IsNullOrEmpty(pickupSubtitle))
                {
                    SurvivalHUD.Instance.ShowSubtitle(pickupSubtitle, 5.5f);
                }
            }

            MissionManager.Instance?.NotifyPickupCollected(pickupId, items);
        }
    }
}
