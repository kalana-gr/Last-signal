using System;
using System.Collections.Generic;
using System.Text;
using LastSignal.Audio;
using LastSignal.Player;
using LastSignal.UI;
using UnityEngine;

namespace LastSignal.Inventory
{
    /// <summary>
    /// Tracks Dr. Chris Mercer's key gear, repair components, consumables, equipped weapon slot,
    /// and collected Lore Notes / Crew Manifest clues.
    /// </summary>
    public class PlayerInventory : MonoBehaviour
    {
        private readonly Dictionary<ItemId, int> _items = new Dictionary<ItemId, int>();
        private readonly List<JournalEntry> _journal = new List<JournalEntry>();
        private readonly Dictionary<int, (int digit, string crewName, string quote)> _crewDigits =
            new Dictionary<int, (int, string, string)>();

        private PlayerSurvivalSystem _survival;

        public WeaponSlot EquippedWeapon { get; private set; } = WeaponSlot.None;
        public int DiscoveredCrewClueCount => _crewDigits.Count;
        public IReadOnlyList<JournalEntry> JournalEntries => _journal;

        public event Action OnInventoryChanged;
        public event Action<ItemId, int> OnItemAdded;
        public event Action<ItemId, int> OnItemConsumed;
        public event Action<WeaponSlot> OnEquippedWeaponChanged;
        public event Action<string> OnJournalUpdated;

        private void Awake()
        {
            _survival = GetComponent<PlayerSurvivalSystem>();
        }

        public int GetCount(ItemId id)
        {
            return _items.TryGetValue(id, out int count) ? count : 0;
        }

        public bool HasItem(ItemId id) => GetCount(id) > 0;

        public bool AddItem(ItemId id, int amount = 1)
        {
            if (amount <= 0) return false;
            ItemDefinition def = ItemCatalog.Get(id);
            bool stackable = def == null || def.Stackable;

            int current = GetCount(id);
            int next = stackable ? current + amount : 1;
            if (!stackable && current >= 1)
            {
                return false;
            }

            _items[id] = next;

            // Sync radiation equipment flags
            if ((id == ItemId.HazmatSuit || id == ItemId.GasMask) && _survival != null)
            {
                _survival.SetEquipmentProtection(HasItem(ItemId.HazmatSuit), HasItem(ItemId.GasMask));
            }

            // Auto-equip first picked up weapon if none equipped
            if (EquippedWeapon == WeaponSlot.None)
            {
                if (id == ItemId.SurvivalKnife) SetWeaponInternal(WeaponSlot.Knife, notifyToast: false);
                else if (id == ItemId.Pistol9mm) SetWeaponInternal(WeaponSlot.Pistol, notifyToast: false);
                else if (id == ItemId.HuntingRifle) SetWeaponInternal(WeaponSlot.Rifle, notifyToast: false);
            }

            // Add readable Lore entry for Lore/Clue pickups
            if (def != null && def.Category == ItemCategory.LoreClue && id != ItemId.Note_PlaneCrewClue)
            {
                RecordJournalNote(id.ToString(), def.LoreTitle, def.LoreBody);
            }
            else if (id == ItemId.Note_PlaneCrewClue && GetJournalEntry("Note_PlaneCrewClue") == null && def != null)
            {
                RecordJournalNote("Note_PlaneCrewClue", def.LoreTitle, def.LoreBody);
            }

            OnItemAdded?.Invoke(id, amount);
            OnInventoryChanged?.Invoke();
            return true;
        }

        public bool ConsumeItem(ItemId id, int amount = 1)
        {
            if (amount <= 0) return false;
            int current = GetCount(id);
            if (current < amount) return false;

            int next = current - amount;
            if (next <= 0) _items.Remove(id);
            else _items[id] = next;

            OnItemConsumed?.Invoke(id, amount);
            OnInventoryChanged?.Invoke();
            return true;
        }

        public bool SelectWeapon(WeaponSlot slot)
        {
            if (slot == WeaponSlot.None)
            {
                SetWeaponInternal(WeaponSlot.None, notifyToast: false);
                return true;
            }

            ItemId required = slot == WeaponSlot.Knife ? ItemId.SurvivalKnife :
                              slot == WeaponSlot.Pistol ? ItemId.Pistol9mm :
                              ItemId.HuntingRifle;

            if (!HasItem(required))
            {
                string missingMsg = slot == WeaponSlot.Knife ? "No Survival Knife found yet" :
                                    slot == WeaponSlot.Pistol ? "No 9mm Pistol found yet" :
                                    "No Hunting Rifle found yet";
                SurvivalHUD.Instance?.ShowToast(missingMsg, 2.5f);
                return false;
            }

            SetWeaponInternal(slot, notifyToast: true);
            return true;
        }

        private void SetWeaponInternal(WeaponSlot slot, bool notifyToast)
        {
            EquippedWeapon = slot;
            OnEquippedWeaponChanged?.Invoke(slot);
            OnInventoryChanged?.Invoke();

            if (notifyToast)
            {
                string label = slot == WeaponSlot.Knife ? "EQUIPPED [1]: SURVIVAL KNIFE" :
                               slot == WeaponSlot.Pistol ? $"EQUIPPED [2]: 9MM PISTOL ({GetCount(ItemId.PistolAmmo)} AMMO)" :
                               $"EQUIPPED [3]: HUNTING RIFLE ({GetCount(ItemId.RifleAmmo)} AMMO)";
                SurvivalHUD.Instance?.ShowToast(label, 2.2f);
            }
        }

        public int GetTotalFoodCount()
        {
            return GetCount(ItemId.Coconut) + GetCount(ItemId.WildMeat) + GetCount(ItemId.CannedFood);
        }

        public bool TryEatBestFood()
        {
            if (GetTotalFoodCount() <= 0)
            {
                SurvivalHUD.Instance?.ShowToast("No Food in inventory \u2014 gather coconuts, hunt birds/rabbits [G], or loot rations", 3.0f);
                return false;
            }
            if (_survival == null) return false;
            if (_survival.Hunger >= _survival.MaxHunger - 0.5f)
            {
                SurvivalHUD.Instance?.ShowToast("Hunger is already full", 2.0f);
                return false;
            }

            if (HasItem(ItemId.Coconut)) return TryEatSpecificFood(ItemId.Coconut);
            if (HasItem(ItemId.WildMeat)) return TryEatSpecificFood(ItemId.WildMeat);
            return TryEatSpecificFood(ItemId.CannedFood);
        }

        public bool TryEatSpecificFood(ItemId foodId)
        {
            float restore = foodId == ItemId.Coconut ? 18f :
                            foodId == ItemId.WildMeat ? 30f :
                            foodId == ItemId.CannedFood ? 35f : 0f;
            if (restore <= 0f) return false;

            if (GetCount(foodId) <= 0)
            {
                SurvivalHUD.Instance?.ShowToast($"No {ItemCatalog.GetDisplayName(foodId)} in inventory", 2.2f);
                return false;
            }
            if (_survival == null) return false;
            if (_survival.Hunger >= _survival.MaxHunger - 0.5f)
            {
                SurvivalHUD.Instance?.ShowToast("Hunger is already full", 2.0f);
                return false;
            }

            if (!ConsumeItem(foodId, 1)) return false;
            _survival.EatFood(restore);
            AudioManager.Instance?.PlaySfx2D(SfxId.EatFood, 0.75f, 0.95f, 1.05f);
            SurvivalHUD.Instance?.ShowToast($"+{Mathf.RoundToInt(restore)} HUNGER \u2014 {ItemCatalog.GetDisplayName(foodId).ToUpperInvariant()} CONSUMED", 2.8f);
            return true;
        }

        public bool TryEatCannedFood()
        {
            return TryEatSpecificFood(ItemId.CannedFood);
        }

        public void RecordCrewClueDigit(int crewIndex, int digit, string crewName, string quote)
        {
            _crewDigits[crewIndex] = (digit, crewName, quote);
            if (!HasItem(ItemId.Note_PlaneCrewClue))
            {
                _items[ItemId.Note_PlaneCrewClue] = 1;
                OnItemAdded?.Invoke(ItemId.Note_PlaneCrewClue, 1);
            }

            var sb = new StringBuilder();
            sb.AppendLine("AEGIS-4 FORWARD LOCKER CODE RECOVERY");
            sb.Append("Current PIN Sequence:  ");
            for (int i = 1; i <= 4; i++)
            {
                if (_crewDigits.TryGetValue(i, out var info)) sb.Append($"[{info.digit}] ");
                else sb.Append("[_] ");
            }
            sb.AppendLine();
            sb.AppendLine();

            for (int i = 1; i <= 4; i++)
            {
                if (_crewDigits.TryGetValue(i, out var info))
                {
                    sb.AppendLine($"Crew Tag #{i} ({info.crewName}) -> Digit: {info.digit}");
                    sb.AppendLine($"  \"{info.quote}\"");
                }
                else
                {
                    sb.AppendLine($"Crew Tag #{i} -> [Not yet inspected]");
                }
                sb.AppendLine();
            }

            RecordJournalNote("Note_PlaneCrewClue", "AEGIS-4 FLIGHT LOG & LOCKER PIN", sb.ToString().TrimEnd());
            OnInventoryChanged?.Invoke();
        }

        public void RecordJournalNote(string entryId, string title, string body)
        {
            if (string.IsNullOrEmpty(entryId)) return;
            JournalEntry existing = GetJournalEntry(entryId);
            if (existing != null)
            {
                existing.title = title;
                existing.body = body;
            }
            else
            {
                _journal.Add(new JournalEntry(entryId, title, body));
            }

            OnJournalUpdated?.Invoke(title);
            OnInventoryChanged?.Invoke();
        }

        public JournalEntry GetJournalEntry(string entryId)
        {
            for (int i = 0; i < _journal.Count; i++)
            {
                if (_journal[i].entryId == entryId) return _journal[i];
            }
            return null;
        }
    }
}
