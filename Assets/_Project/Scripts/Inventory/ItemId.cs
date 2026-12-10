using System;

namespace LastSignal.Inventory
{
    public enum ItemId
    {
        // Key Gear
        Backpack,
        SurvivalKnife,
        Torch,
        BrokenSatPhone,
        Pistol9mm,
        HuntingRifle,
        HazmatSuit,
        GasMask,

        // Mission Repair Parts
        CircuitComponent,
        IndustrialBattery,

        // Supplies
        CannedFood,
        Coconut,
        WildMeat,
        PistolAmmo,
        RifleAmmo,

        // Lore / Clues
        Note_PlaneCrewClue,
        Note_OutpostPinClue,
        Doc_LabRadiation,
        Map_CoastalShipRoute
    }

    public enum ItemCategory
    {
        KeyGear,
        RepairPart,
        Supply,
        LoreClue
    }

    public enum WeaponSlot
    {
        None = 0,
        Knife = 1,
        Pistol = 2,
        Rifle = 3
    }

    [Serializable]
    public struct ItemGrant
    {
        public ItemId itemId;
        public int amount;

        public ItemGrant(ItemId id, int qty = 1)
        {
            itemId = id;
            amount = qty;
        }
    }

    [Serializable]
    public class JournalEntry
    {
        public string entryId;
        public string title;
        public string body;

        public JournalEntry(string id, string entryTitle, string entryBody)
        {
            entryId = id;
            title = entryTitle;
            body = entryBody;
        }
    }
}
