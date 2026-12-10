using System.Collections.Generic;

namespace LastSignal.Inventory
{
    public sealed class ItemDefinition
    {
        public ItemId Id { get; }
        public string DisplayName { get; }
        public string ShortLabel { get; }
        public ItemCategory Category { get; }
        public bool Stackable { get; }
        public string Description { get; }
        public string LoreTitle { get; }
        public string LoreBody { get; }

        public ItemDefinition(
            ItemId id,
            string displayName,
            string shortLabel,
            ItemCategory category,
            bool stackable,
            string description,
            string loreTitle = null,
            string loreBody = null)
        {
            Id = id;
            DisplayName = displayName;
            ShortLabel = shortLabel;
            Category = category;
            Stackable = stackable;
            Description = description;
            LoreTitle = loreTitle;
            LoreBody = loreBody;
        }
    }

    public static class ItemCatalog
    {
        private static readonly Dictionary<ItemId, ItemDefinition> Definitions = new Dictionary<ItemId, ItemDefinition>
        {
            [ItemId.Backpack] = new ItemDefinition(
                ItemId.Backpack,
                "Field Backpack",
                "PACK",
                ItemCategory.KeyGear,
                false,
                "Reinforced Aegis-4 expedition rucksack capable of hauling heavy batteries and spare electronics."),

            [ItemId.SurvivalKnife] = new ItemDefinition(
                ItemId.SurvivalKnife,
                "Survival Knife",
                "KNIFE",
                ItemCategory.KeyGear,
                false,
                "Heavy-tang serrated blade scavenged from the research cabin. Reliable silent close-quarters defense."),

            [ItemId.Torch] = new ItemDefinition(
                ItemId.Torch,
                "Tactical Flashlight",
                "TORCH",
                ItemCategory.KeyGear,
                false,
                "High-lumen expedition torch [F]. Essential for navigating Kora Atoll's caves and unpowered Outpost interiors."),

            [ItemId.BrokenSatPhone] = new ItemDefinition(
                ItemId.BrokenSatPhone,
                "Damaged Sat-Phone",
                "SAT-PHONE",
                ItemCategory.KeyGear,
                false,
                "Salt-corroded satellite handset from Aegis-4. Too damaged for direct rescue — only Outpost-09's Signal Tower can broadcast an SOS."),

            [ItemId.Pistol9mm] = new ItemDefinition(
                ItemId.Pistol9mm,
                "9mm Service Pistol",
                "PISTOL",
                ItemCategory.KeyGear,
                false,
                "Captain's sidearm recovered from Aegis-4's locked storage compartment."),

            [ItemId.HuntingRifle] = new ItemDefinition(
                ItemId.HuntingRifle,
                "Bolt-Action Hunting Rifle",
                "RIFLE",
                ItemCategory.KeyGear,
                false,
                "High-caliber security rifle recovered inside Cave 2 (The Den)."),

            [ItemId.HazmatSuit] = new ItemDefinition(
                ItemId.HazmatSuit,
                "Heavy Hazmat Suit",
                "HAZMAT",
                ItemCategory.KeyGear,
                false,
                "Lead-lined containment suit recovered from SS Horizon's Cargo Hold. Pair with Gas Mask for lethal Nuclear Lab zones."),

            [ItemId.GasMask] = new ItemDefinition(
                ItemId.GasMask,
                "CBRN Respirator Mask",
                "MASK",
                ItemCategory.KeyGear,
                false,
                "Dual-filter chemical respirator recovered from SS Horizon. Prevents airborne toxin inhalation inside the Nuclear Lab."),

            [ItemId.CircuitComponent] = new ItemDefinition(
                ItemId.CircuitComponent,
                "Circuit Component",
                "CIRCUIT",
                ItemCategory.RepairPart,
                true,
                "Military-grade relay PCB used to restore power to Outpost-09 junction boxes and the Signal Tower."),

            [ItemId.IndustrialBattery] = new ItemDefinition(
                ItemId.IndustrialBattery,
                "Industrial Battery",
                "BATTERY",
                ItemCategory.RepairPart,
                true,
                "High-capacity 24V power cell needed to energize the Outpost-09 Signal Tower dish."),

            [ItemId.CannedFood] = new ItemDefinition(
                ItemId.CannedFood,
                "Canned Rations",
                "FOOD",
                ItemCategory.Supply,
                true,
                "Preserved expedition rations. Press [Q] or click Eat in Inventory to restore +35 Hunger."),

            [ItemId.Coconut] = new ItemDefinition(
                ItemId.Coconut,
                "Fresh Coconut",
                "COCONUT",
                ItemCategory.Supply,
                true,
                "Hydrating coastal coconut gathered under Kora Atoll palms. Restores +18 Hunger."),

            [ItemId.WildMeat] = new ItemDefinition(
                ItemId.WildMeat,
                "Wild Game Meat",
                "MEAT",
                ItemCategory.Supply,
                true,
                "Fresh jungle rabbit or tropical bird meat hunted in the wild. Restores +30 Hunger."),

            [ItemId.PistolAmmo] = new ItemDefinition(
                ItemId.PistolAmmo,
                "9mm Ammunition",
                "9MM",
                ItemCategory.Supply,
                true,
                "Standard 9x19mm FMJ cartridges for the 9mm Service Pistol."),

            [ItemId.RifleAmmo] = new ItemDefinition(
                ItemId.RifleAmmo,
                "Rifle Cartridges",
                ".308",
                ItemCategory.Supply,
                true,
                "High-velocity .308 rounds for the Hunting Rifle."),

            [ItemId.Note_PlaneCrewClue] = new ItemDefinition(
                ItemId.Note_PlaneCrewClue,
                "Aegis-4 Flight Log",
                "LOG",
                ItemCategory.LoreClue,
                false,
                "Salvaged crew manifest fragments recording Captain's Locker PIN digits.",
                "AEGIS-4 FLIGHT LOG & LOCKER PIN",
                "Captain's security locker inside the forward fuselage requires a 4-digit PIN assigned sequentially across Crew Manifest Slots #1 through #4.\n\nInspect all four deceased crew markers inside the wreck and along the crash debris trail."),

            [ItemId.Note_OutpostPinClue] = new ItemDefinition(
                ItemId.Note_OutpostPinClue,
                "Security Wing Memo",
                "MEMO",
                ItemCategory.LoreClue,
                false,
                "Handwritten Outpost-09 maintenance memo detailing Building 2 Ops Command access.",
                "OUTPOST-09 SECURITY MEMO — OPS ACCESS",
                "TO: NIGHT SHIFT SECURITY\n" +
                "FROM: CHIEF ENGINEER R. VANCE\n\n" +
                "1) Building 2's exterior Circuit Junction Box blew two relay boards during the storm. Slot in 2 Circuit Components before trying the door.\n" +
                "2) Per Director's protocol, Ops Command Keypad Entry code is Outpost founding year reversed.\n" +
                "(Check the brass plaque on the North Security Office wall: Established 1987 -> Entry Code: 7891.)"),

            [ItemId.Doc_LabRadiation] = new ItemDefinition(
                ItemId.Doc_LabRadiation,
                "Classified Lab Radiation Dossier",
                "DOSSIER",
                ItemCategory.LoreClue,
                false,
                "Director's classified containment report from Outpost-09 Ops Command.",
                "CLASSIFIED: NUCLEAR LAB CONTAINMENT FAILURE",
                "PRIORITY OMEGA — DIRECTOR'S EYES ONLY\n\n" +
                "Core cooling failed in Sector E (Nuclear Lab). Lethal radiation levels persist throughout the Bio-Containment Wing and Reactor Hall.\n\n" +
                "1) DO NOT ENTER without BOTH a Heavy Hazmat Suit and CBRN Gas Mask. Our final containment shipment was stranded aboard freighter SS HORIZON in the northern Ship Cove.\n" +
                "2) Emergency Vent Override in the Lab Master Control Room will open the three exterior exhaust flaps to purge atmospheric radiation.\n" +
                "3) Once purged and once the Signal Tower is online, broadcast the rescue frequency from the Lab Radio Control Desk."),

            [ItemId.Map_CoastalShipRoute] = new ItemDefinition(
                ItemId.Map_CoastalShipRoute,
                "Coastal Logistics Chart",
                "CHART",
                ItemCategory.LoreClue,
                false,
                "Survey map marking the North Coastal caves and SS Horizon grounding site.",
                "COASTAL LOGISTICS & EVACUATION CHART",
                "OUTPOST-09 SECTOR SURVEY\n\n" +
                "- North Coastal Trail exits the compound's north gate toward two deep volcanic caverns: Cave 1 (The Nest) and Cave 2 (The Den).\n" +
                "- Salvage teams stashed spare electronics in Cave 1, and our security team last reported from Cave 2.\n" +
                "- Beyond Cave 2's cliff descent lies Ship Cove, where SS HORIZON ran aground carrying sealed Hazmat gear.")
        };

        public static ItemDefinition Get(ItemId id)
        {
            return Definitions.TryGetValue(id, out ItemDefinition def) ? def : null;
        }

        public static string GetDisplayName(ItemId id)
        {
            return Definitions.TryGetValue(id, out ItemDefinition def) ? def.DisplayName : id.ToString();
        }
    }
}
