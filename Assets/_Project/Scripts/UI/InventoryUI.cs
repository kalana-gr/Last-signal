using System.Collections.Generic;
using System.Text;
using LastSignal.Inventory;
using LastSignal.Player;
using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.UI
{
    /// <summary>
    /// Sleek dark-minimalist Inventory & Lore Journal overlay [I] / [Tab].
    /// </summary>
    public class InventoryUI : MonoBehaviour
    {
        [Header("Player Links")]
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private PlayerInventory playerInventory;
        [SerializeField] private PlayerSurvivalSystem survivalSystem;

        [Header("Gear, Parts & Supplies")]
        [SerializeField] private Text gearListText;
        [SerializeField] private Button equipKnifeButton;
        [SerializeField] private Button equipPistolButton;
        [SerializeField] private Button equipRifleButton;
        [SerializeField] private Text repairCircuitsText;
        [SerializeField] private Text repairBatteriesText;
        [SerializeField] private Image repairCircuitsFill;
        [SerializeField] private Image repairBatteriesFill;
        [SerializeField] private Text foodCountText;
        [SerializeField] private Text coconutCountText;
        [SerializeField] private Text meatCountText;
        [SerializeField] private Text pistolAmmoText;
        [SerializeField] private Text rifleAmmoText;
        [SerializeField] private Button eatFoodButton;
        [SerializeField] private Button eatCoconutButton;
        [SerializeField] private Button eatMeatButton;

        [Header("Lore Journal")]
        [SerializeField] private Transform noteListContainer;
        [SerializeField] private Text selectedNoteTitleText;
        [SerializeField] private Text selectedNoteBodyText;
        [SerializeField] private Button closeButton;
        [SerializeField] private Sprite whiteSprite;

        private string _selectedEntryId;
        private Font _uiFont;

        public bool IsOpen => rootPanel != null && rootPanel.activeSelf;

        private void Awake()
        {
            _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (equipKnifeButton != null) equipKnifeButton.onClick.AddListener(() => playerInventory?.SelectWeapon(WeaponSlot.Knife));
            if (equipPistolButton != null) equipPistolButton.onClick.AddListener(() => playerInventory?.SelectWeapon(WeaponSlot.Pistol));
            if (equipRifleButton != null) equipRifleButton.onClick.AddListener(() => playerInventory?.SelectWeapon(WeaponSlot.Rifle));
            if (eatFoodButton != null) eatFoodButton.onClick.AddListener(() => playerInventory?.TryEatSpecificFood(ItemId.CannedFood));
            if (eatCoconutButton != null) eatCoconutButton.onClick.AddListener(() => playerInventory?.TryEatSpecificFood(ItemId.Coconut));
            if (eatMeatButton != null) eatMeatButton.onClick.AddListener(() => playerInventory?.TryEatSpecificFood(ItemId.WildMeat));
            if (closeButton != null) closeButton.onClick.AddListener(Close);

            if (rootPanel != null) rootPanel.SetActive(false);
        }

        private void Start()
        {
            if (playerInventory != null)
            {
                playerInventory.OnInventoryChanged += RefreshIfOpen;
                playerInventory.OnEquippedWeaponChanged += _ => RefreshIfOpen();
                playerInventory.OnJournalUpdated += OnJournalUpdated;
            }
            if (survivalSystem != null)
            {
                survivalSystem.OnStatsChanged += RefreshIfOpen;
            }
        }

        private void OnDestroy()
        {
            if (playerInventory != null)
            {
                playerInventory.OnInventoryChanged -= RefreshIfOpen;
                playerInventory.OnJournalUpdated -= OnJournalUpdated;
            }
            if (survivalSystem != null)
            {
                survivalSystem.OnStatsChanged -= RefreshIfOpen;
            }
        }

        public void Open()
        {
            if (rootPanel == null) return;
            rootPanel.SetActive(true);
            RefreshAll();
            SurvivalHUD.Instance?.SyncPauseStateFromModals();
        }

        public void Close()
        {
            if (rootPanel != null) rootPanel.SetActive(false);
            SurvivalHUD.Instance?.SyncPauseStateFromModals();
        }

        private void OnJournalUpdated(string _)
        {
            if (playerInventory != null && playerInventory.JournalEntries.Count > 0)
            {
                _selectedEntryId = playerInventory.JournalEntries[playerInventory.JournalEntries.Count - 1].entryId;
            }
            RefreshIfOpen();
        }

        private void RefreshIfOpen()
        {
            if (IsOpen) RefreshAll();
        }

        public void RefreshAll()
        {
            if (playerInventory == null) return;

            RefreshGearList();
            RefreshWeaponsAndSupplies();
            RefreshJournalList();
        }

        private void RefreshGearList()
        {
            if (gearListText == null) return;
            ItemId[] gear =
            {
                ItemId.Backpack,
                ItemId.SurvivalKnife,
                ItemId.Torch,
                ItemId.BrokenSatPhone,
                ItemId.Pistol9mm,
                ItemId.HuntingRifle,
                ItemId.HazmatSuit,
                ItemId.GasMask
            };

            var sb = new StringBuilder();
            for (int i = 0; i < gear.Length; i++)
            {
                ItemId id = gear[i];
                bool owned = playerInventory.HasItem(id);
                string tag = owned ? "[OWNED]" : "[MISSING]";
                string name = ItemCatalog.GetDisplayName(id);
                sb.AppendLine($"{tag,-10} {name}");
            }
            gearListText.text = sb.ToString().TrimEnd();
        }

        private void RefreshWeaponsAndSupplies()
        {
            WeaponSlot eq = playerInventory.EquippedWeapon;
            UpdateWeaponBtn(equipKnifeButton, ItemId.SurvivalKnife, eq == WeaponSlot.Knife, "[1] KNIFE");
            UpdateWeaponBtn(equipPistolButton, ItemId.Pistol9mm, eq == WeaponSlot.Pistol, "[2] PISTOL");
            UpdateWeaponBtn(equipRifleButton, ItemId.HuntingRifle, eq == WeaponSlot.Rifle, "[3] RIFLE");

            int circuits = playerInventory.GetCount(ItemId.CircuitComponent);
            int batteries = playerInventory.GetCount(ItemId.IndustrialBattery);
            if (repairCircuitsText != null) repairCircuitsText.text = $"CIRCUITS:  {circuits} / 10 (TOWER GOAL)";
            if (repairBatteriesText != null) repairBatteriesText.text = $"BATTERIES: {batteries} / 4  (TOWER GOAL)";
            if (repairCircuitsFill != null) repairCircuitsFill.fillAmount = Mathf.Clamp01(circuits / 10f);
            if (repairBatteriesFill != null) repairBatteriesFill.fillAmount = Mathf.Clamp01(batteries / 4f);

            int food = playerInventory.GetCount(ItemId.CannedFood);
            int coco = playerInventory.GetCount(ItemId.Coconut);
            int meat = playerInventory.GetCount(ItemId.WildMeat);
            int pAmmo = playerInventory.GetCount(ItemId.PistolAmmo);
            int rAmmo = playerInventory.GetCount(ItemId.RifleAmmo);
            if (foodCountText != null) foodCountText.text = $"Canned Rations: {food}";
            if (coconutCountText != null) coconutCountText.text = $"Fresh Coconuts: {coco}";
            if (meatCountText != null) meatCountText.text = $"Wild Game Meat: {meat}";
            if (pistolAmmoText != null) pistolAmmoText.text = $"9mm Ammo:    {pAmmo}";
            if (rifleAmmoText != null) rifleAmmoText.text = $".308 Ammo:   {rAmmo}";

            bool hungry = survivalSystem != null && survivalSystem.Hunger < survivalSystem.MaxHunger - 0.5f;
            if (eatFoodButton != null) eatFoodButton.interactable = food > 0 && hungry;
            if (eatCoconutButton != null) eatCoconutButton.interactable = coco > 0 && hungry;
            if (eatMeatButton != null) eatMeatButton.interactable = meat > 0 && hungry;
        }

        private void UpdateWeaponBtn(Button btn, ItemId required, bool equipped, string label)
        {
            if (btn == null) return;
            bool owned = playerInventory.HasItem(required);
            btn.interactable = owned;
            Image bg = btn.GetComponent<Image>();
            if (bg != null)
            {
                bg.color = equipped ? new Color(0.84f, 0.56f, 0.14f, 0.95f) :
                           owned ? new Color(0.18f, 0.24f, 0.28f, 0.95f) :
                           new Color(0.10f, 0.12f, 0.15f, 0.70f);
            }
            Text t = btn.GetComponentInChildren<Text>();
            if (t != null)
            {
                t.text = equipped ? $"{label} *" : label;
                t.color = equipped ? new Color(0.06f, 0.07f, 0.08f, 1f) :
                          owned ? Color.white : new Color(0.45f, 0.48f, 0.52f, 1f);
            }
        }

        private void RefreshJournalList()
        {
            if (noteListContainer == null) return;

            for (int i = noteListContainer.childCount - 1; i >= 0; i--)
            {
                Destroy(noteListContainer.GetChild(i).gameObject);
            }

            IReadOnlyList<JournalEntry> entries = playerInventory.JournalEntries;
            if (entries.Count == 0)
            {
                if (selectedNoteTitleText != null) selectedNoteTitleText.text = "FIELD JOURNAL EMPTY";
                if (selectedNoteBodyText != null) selectedNoteBodyText.text = "Inspect crashed plane crew tags, Outpost memos, and classified dossiers to log clues here.";
                return;
            }

            JournalEntry selected = null;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].entryId == _selectedEntryId)
                {
                    selected = entries[i];
                    break;
                }
            }
            if (selected == null)
            {
                selected = entries[entries.Count - 1];
                _selectedEntryId = selected.entryId;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                JournalEntry entry = entries[i];
                bool isSel = entry.entryId == _selectedEntryId;
                GameObject btnGo = new GameObject($"NoteBtn_{i}");
                btnGo.transform.SetParent(noteListContainer, false);
                RectTransform rt = btnGo.AddComponent<RectTransform>();
                rt.sizeDelta = new Vector2(0f, 38f);
                LayoutElement le = btnGo.AddComponent<LayoutElement>();
                le.preferredHeight = 38f;

                Image bg = btnGo.AddComponent<Image>();
                bg.sprite = whiteSprite;
                bg.color = isSel ? new Color(0.84f, 0.56f, 0.14f, 0.90f) : new Color(0.13f, 0.16f, 0.20f, 0.92f);

                Button btn = btnGo.AddComponent<Button>();
                btn.targetGraphic = bg;
                string capturedId = entry.entryId;
                btn.onClick.AddListener(() =>
                {
                    _selectedEntryId = capturedId;
                    RefreshJournalList();
                });

                GameObject txtGo = new GameObject("Title");
                txtGo.transform.SetParent(btnGo.transform, false);
                RectTransform trt = txtGo.AddComponent<RectTransform>();
                trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(12f, 2f); trt.offsetMax = new Vector2(-10f, -2f);
                Text txt = txtGo.AddComponent<Text>();
                txt.font = _uiFont;
                txt.text = entry.title;
                txt.fontSize = 13;
                txt.fontStyle = FontStyle.Bold;
                txt.alignment = TextAnchor.MiddleLeft;
                txt.color = isSel ? new Color(0.06f, 0.07f, 0.08f, 1f) : new Color(0.88f, 0.91f, 0.95f, 1f);
                txt.raycastTarget = false;
            }

            if (selectedNoteTitleText != null) selectedNoteTitleText.text = selected.title;
            if (selectedNoteBodyText != null) selectedNoteBodyText.text = selected.body;
        }
    }
}
