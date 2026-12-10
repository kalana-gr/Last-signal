using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.Interaction;
using LastSignal.Inventory;
using LastSignal.Missions;
using LastSignal.Player;
using LastSignal.UI;
using LastSignal.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LastSignal.Editor
{
    public static class WireMissionsAndLoot
    {
        private const string UiTexDir = "Assets/_Project/Textures/UI";
        private const string PropTexDir = "Assets/_Project/Textures/Props";
        private const string PropMatDir = "Assets/_Project/Materials/Props";
        private const string SourcePreviewPng = "Tools/KoraAtoll_Preview.png";
        private const string MapSpritePath = UiTexDir + "/UI_KoraAtoll_Map.png";
        private const string ArrowSpritePath = UiTexDir + "/UI_PlayerArrow.png";
        private const string WhiteSpritePath = UiTexDir + "/UI_WhitePixel.png";
        private const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player/PF_Player_Chris.prefab";

        private enum PropMatKind
        {
            GearOlive,
            Gunmetal,
            TorchAmber,
            CircuitPcb,
            BatteryYellow,
            RationCan,
            AmmoBrass,
            NotePaper,
            CoastalMap
        }

        [MenuItem("LAST SIGNAL/Wire Missions, Loot & Puzzles")]
        public static void WireAll()
        {
            Terrain terrain = GameObject.Find("KoraAtoll_Terrain")?.GetComponent<Terrain>();
            if (terrain == null)
            {
                Debug.LogError("[LAST SIGNAL] KoraAtoll_Terrain not found in scene!");
                return;
            }
            float baseY = terrain.transform.position.y;

            // 1. Ensure PlayerInventory exists on PF_Player_Chris prefab and active scene player
            GameObject playerGo = EnsurePlayerInventoryOnPrefabAndScene();
            if (playerGo == null)
            {
                Debug.LogError("[LAST SIGNAL] PF_Player_Chris not found in scene! Run 'LAST SIGNAL/Wire Player & World Interactables' first.");
                return;
            }

            PlayerInventory playerInv = playerGo.GetComponent<PlayerInventory>();
            PlayerSurvivalSystem survival = playerGo.GetComponent<PlayerSurvivalSystem>();
            ChrisThirdPersonController playerCtrl = playerGo.GetComponent<ChrisThirdPersonController>();

            // 2. Prepare UI Map & Arrow Sprites + Textured Prop URP Materials
            Sprite whiteSprite = GetOrCreateWhiteSprite();
            Sprite mapSprite = EnsureMapSprite();
            Sprite arrowSprite = EnsurePlayerArrowSprite();
            WireWildlifeAndHunting.EnsureToolPropAndWildlifeMaterials();
            Dictionary<PropMatKind, Material> propMats = BuildPropMaterials();

            // 3. Place all World Pickups & Crew Clues
            var lockedLockerPickups = new List<WorldPickup>();
            var shipLockerPickups = new List<WorldPickup>();
            PlaceAllWorldPickups(terrain, baseY, propMats, lockedLockerPickups, shipLockerPickups);

            // 4. Wire LockedInteractables onto all existing doors, lockers, junction boxes, consoles & beacon
            WireAllLockedInteractables(lockedLockerPickups.ToArray(), shipLockerPickups.ToArray());

            // 5. Place all 5 Phase 7 EncounterZoneHook arenas
            PlaceEncounterHooks(terrain, baseY);

            // 6. Build Phase 6 HUD Additions & Overlays (Objective Tracker, Subtitles, Quick-Bar, KeypadUI, IslandMapUI, InventoryUI, EndScreen)
            SurvivalHUD hud = GameObject.Find("UI_SurvivalHUD")?.GetComponent<SurvivalHUD>();
            if (hud == null)
            {
                Debug.LogError("[LAST SIGNAL] UI_SurvivalHUD not found in scene! Run 'LAST SIGNAL/Wire Player & World Interactables' first.");
                return;
            }
            DiscoveryZone[] allZones = Object.FindObjectsByType<DiscoveryZone>();
            BuildPhase6HudAndModals(
                hud, playerCtrl, playerInv, survival, whiteSprite, mapSprite, arrowSprite, allZones,
                out KeypadUI keypadUi, out IslandMapUI mapUi, out InventoryUI invUi);

            // 7. Create & Wire MissionManager on World_MissionSystem
            MissionManager missionMgr = BuildMissionManager(playerInv, survival, hud, mapUi, allZones);

            // 8. Run Comprehensive Phase 6 Verification Audit
            bool passed = VerifyPhase6(playerGo, playerInv, hud, keypadUi, mapUi, invUi, missionMgr, allZones);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            if (passed)
            {
                Debug.Log("[LAST SIGNAL] Phase 6 Inventory, PIN Keypads, Island Map, Loot Pickups, and 7-Mission Progression wired and saved.");
            }
        }

        // ======================================================================
        // 1. PLAYER INVENTORY SETUP
        // ======================================================================
        private static GameObject EnsurePlayerInventoryOnPrefabAndScene()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (prefab != null)
            {
                GameObject contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
                if (contents.GetComponent<PlayerInventory>() == null)
                {
                    contents.AddComponent<PlayerInventory>();
                    PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
                }
                PrefabUtility.UnloadPrefabContents(contents);
            }

            GameObject scenePlayer = GameObject.Find("PF_Player_Chris");
            if (scenePlayer == null) return null;

            PlayerInventory inv = scenePlayer.GetComponent<PlayerInventory>();
            if (inv == null) inv = scenePlayer.AddComponent<PlayerInventory>();

            ChrisThirdPersonController ctrl = scenePlayer.GetComponent<ChrisThirdPersonController>();
            if (ctrl != null)
            {
                SerializedObject ctrlSo = new SerializedObject(ctrl);
                SerializedProperty invProp = ctrlSo.FindProperty("inventory");
                if (invProp != null)
                {
                    invProp.objectReferenceValue = inv;
                    ctrlSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            EditorUtility.SetDirty(scenePlayer);
            return scenePlayer;
        }

        // ======================================================================
        // 2. TEXTURED PROP MATERIALS & UI SPRITES
        // ======================================================================
        private static Dictionary<PropMatKind, Material> BuildPropMaterials()
        {
            EnsureFolder("Assets/_Project/Textures");
            EnsureFolder(PropTexDir);
            EnsureFolder("Assets/_Project/Materials");
            EnsureFolder(PropMatDir);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            var dict = new Dictionary<PropMatKind, Material>();

            dict[PropMatKind.GearOlive]     = MakePropMat("Mat_Prop_GearOlive",     PropMatKind.GearOlive,     lit, 0.05f, 0.28f);
            dict[PropMatKind.Gunmetal]      = MakePropMat("Mat_Prop_Gunmetal",      PropMatKind.Gunmetal,      lit, 0.85f, 0.42f);
            dict[PropMatKind.TorchAmber]    = MakePropMat("Mat_Prop_TorchAmber",    PropMatKind.TorchAmber,    lit, 0.25f, 0.55f, new Color(1.0f, 0.72f, 0.24f) * 1.8f);
            dict[PropMatKind.CircuitPcb]    = MakePropMat("Mat_Prop_CircuitPcb",    PropMatKind.CircuitPcb,    lit, 0.35f, 0.48f, new Color(0.18f, 0.90f, 0.45f) * 0.6f);
            dict[PropMatKind.BatteryYellow] = MakePropMat("Mat_Prop_BatteryYellow", PropMatKind.BatteryYellow, lit, 0.30f, 0.35f);
            dict[PropMatKind.RationCan]     = MakePropMat("Mat_Prop_RationCan",     PropMatKind.RationCan,     lit, 0.65f, 0.40f);
            dict[PropMatKind.AmmoBrass]     = MakePropMat("Mat_Prop_AmmoBrass",     PropMatKind.AmmoBrass,     lit, 0.75f, 0.45f);
            dict[PropMatKind.NotePaper]     = MakePropMat("Mat_Prop_NotePaper",     PropMatKind.NotePaper,     lit, 0.00f, 0.14f);
            dict[PropMatKind.CoastalMap]    = MakePropMat("Mat_Prop_CoastalMap",    PropMatKind.CoastalMap,    lit, 0.00f, 0.18f);

            AssetDatabase.SaveAssets();
            return dict;
        }

        private static Material MakePropMat(string matName, PropMatKind kind, Shader lit, float metallic, float smooth, Color? emission = null)
        {
            string texPath = $"{PropTexDir}/{matName.Replace("Mat_", "")}_Albedo.png";
            if (!File.Exists(texPath))
            {
                GeneratePropTexture(kind, texPath);
                AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
            }
            ConfigurePropTex(texPath);
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

            string matPath = $"{PropMatDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(lit);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != lit)
            {
                mat.shader = lit;
            }

            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smooth);
            if (emission.HasValue)
            {
                mat.SetColor("_EmissionColor", emission.Value);
                mat.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void GeneratePropTexture(PropMatKind kind, string path)
        {
            const int s = 128;
            Color32[] px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float u = x / (float)s;
                    float v = y / (float)s;
                    float weave = ((x ^ y) & 3) == 0 ? 0.07f : 0f;
                    Color c;
                    switch (kind)
                    {
                        case PropMatKind.GearOlive:
                            c = Color.Lerp(new Color(0.22f, 0.27f, 0.18f), new Color(0.29f, 0.34f, 0.23f), weave * 8f);
                            break;
                        case PropMatKind.Gunmetal:
                            c = Color.Lerp(new Color(0.14f, 0.16f, 0.18f), new Color(0.22f, 0.24f, 0.27f), ((x + y) % 8 == 0) ? 0.8f : 0.2f);
                            break;
                        case PropMatKind.TorchAmber:
                            bool ring = Mathf.Abs(v - 0.82f) < 0.08f;
                            c = ring ? new Color(0.95f, 0.68f, 0.18f) : new Color(0.18f, 0.20f, 0.22f);
                            break;
                        case PropMatKind.CircuitPcb:
                            bool trace = (x % 16 == 0) || (y % 16 == 0);
                            bool pad = ((x % 32) < 5) && ((y % 32) < 5);
                            c = pad ? new Color(0.84f, 0.68f, 0.22f) : (trace ? new Color(0.22f, 0.62f, 0.34f) : new Color(0.08f, 0.28f, 0.16f));
                            break;
                        case PropMatKind.BatteryYellow:
                            bool band = v > 0.72f || v < 0.18f;
                            c = band ? new Color(0.14f, 0.15f, 0.16f) : new Color(0.82f, 0.58f, 0.12f);
                            break;
                        case PropMatKind.RationCan:
                            bool label = v > 0.22f && v < 0.78f;
                            c = label ? ((v > 0.45f && v < 0.56f) ? new Color(0.75f, 0.22f, 0.16f) : new Color(0.78f, 0.72f, 0.58f)) : new Color(0.55f, 0.58f, 0.60f);
                            break;
                        case PropMatKind.AmmoBrass:
                            bool stripe = v > 0.42f && v < 0.58f;
                            c = stripe ? new Color(0.82f, 0.62f, 0.16f) : new Color(0.24f, 0.28f, 0.20f);
                            break;
                        case PropMatKind.NotePaper:
                            bool ink = v > 0.15f && v < 0.85f && (y % 14 == 0) && u > 0.12f && u < 0.86f;
                            c = ink ? new Color(0.22f, 0.25f, 0.28f) : new Color(0.86f, 0.83f, 0.74f);
                            break;
                        default: // CoastalMap
                            bool grid = (x % 24 == 0) || (y % 24 == 0);
                            bool sea = u + v * 0.4f > 0.92f;
                            c = grid ? new Color(0.45f, 0.52f, 0.58f) : (sea ? new Color(0.22f, 0.46f, 0.54f) : new Color(0.68f, 0.66f, 0.54f));
                            break;
                    }
                    px[y * s + x] = (Color32)c;
                }
            }
            Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void ConfigurePropTex(string path)
        {
            TextureImporter imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            bool dirty = false;
            if (imp.textureType != TextureImporterType.Default) { imp.textureType = TextureImporterType.Default; dirty = true; }
            if (!imp.sRGBTexture) { imp.sRGBTexture = true; dirty = true; }
            if (dirty) imp.SaveAndReimport();
        }

        private static Sprite GetOrCreateWhiteSprite()
        {
            EnsureFolder(UiTexDir);
            if (!File.Exists(WhiteSpritePath))
            {
                Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                Color32[] px = new Color32[16];
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(px);
                tex.Apply();
                File.WriteAllBytes(WhiteSpritePath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(WhiteSpritePath, ImportAssetOptions.ForceUpdate);
            }
            return ImportAsSprite(WhiteSpritePath);
        }

        private static Sprite EnsureMapSprite()
        {
            EnsureFolder(UiTexDir);
            if (File.Exists(SourcePreviewPng))
            {
                File.Copy(SourcePreviewPng, MapSpritePath, overwrite: true);
                AssetDatabase.ImportAsset(MapSpritePath, ImportAssetOptions.ForceUpdate);
            }
            return ImportAsSprite(MapSpritePath);
        }

        private static Sprite EnsurePlayerArrowSprite()
        {
            EnsureFolder(UiTexDir);
            const int s = 64;
            Texture2D tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            Color32[] px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                float ny = y / (float)(s - 1); // 1 = top (North)
                for (int x = 0; x < s; x++)
                {
                    float nx = (x / (float)(s - 1)) * 2f - 1f;
                    bool inCone = ny > 0.14f && ny < 0.94f && Mathf.Abs(nx) <= (0.94f - ny) * 0.72f;
                    bool notch = ny < 0.30f && Mathf.Abs(nx) < (0.30f - ny) * 1.2f;
                    bool border = inCone && !notch && (Mathf.Abs(nx) > (0.94f - ny) * 0.72f - 0.08f || ny > 0.86f);
                    px[y * s + x] = (inCone && !notch)
                        ? (border ? new Color32(18, 22, 26, 255) : new Color32(255, 210, 72, 255))
                        : new Color32(0, 0, 0, 0);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(ArrowSpritePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(ArrowSpritePath, ImportAssetOptions.ForceUpdate);
            return ImportAsSprite(ArrowSpritePath);
        }

        private static Sprite ImportAsSprite(string assetPath)
        {
            TextureImporter imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (imp != null)
            {
                bool dirty = false;
                if (imp.textureType != TextureImporterType.Sprite) { imp.textureType = TextureImporterType.Sprite; dirty = true; }
                if (imp.spriteImportMode != SpriteImportMode.Single) { imp.spriteImportMode = SpriteImportMode.Single; dirty = true; }
                if (imp.mipmapEnabled) { imp.mipmapEnabled = false; dirty = true; }
                if (dirty) imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        // ======================================================================
        // 3. WORLD PICKUPS & CREW CLUES (EXACT 12 CIRCUITS, 4 BATTERIES)
        // ======================================================================
        private static void PlaceAllWorldPickups(
            Terrain terrain,
            float baseY,
            Dictionary<PropMatKind, Material> mats,
            List<WorldPickup> planeLockerPickups,
            List<WorldPickup> shipLockerPickups)
        {
            GameObject old = GameObject.Find("World_LootPickups");
            if (old != null) Object.DestroyImmediate(old);

            GameObject root = new GameObject("World_LootPickups");

            // --- A. Crashed Plane Aegis-4 ---
            Transform plane = GameObject.Find("World_Landmarks/PF_Landmark_CrashedPlane_Aegis4")?.transform;
            if (plane == null)
            {
                Debug.LogError("[FAIL] PF_Landmark_CrashedPlane_Aegis4 not found!");
                return;
            }

            // Loose Aegis-4 gear (all cleanly seated on crates, pedestal, cabin deck, and wing debris)
            SpawnPickupAt(root.transform, "Pickup_Aegis4_Backpack", "Aegis4_Backpack",
                "Take Field Backpack", BlenderToWorld(plane, -8.4f, -0.75f, 0.42f), plane.rotation,
                new[] { new ItemGrant(ItemId.Backpack, 1) }, PropStyle.Backpack, mats);

            SpawnPickupAt(root.transform, "Pickup_Aegis4_Torch", "Aegis4_Torch",
                "Take Tactical Flashlight", BlenderToWorld(plane, -9.1f, -1.42f, 0.89f), plane.rotation,
                new[] { new ItemGrant(ItemId.Torch, 1) }, PropStyle.TorchFbx, mats,
                subtitle: "Tactical Flashlight acquired. Press [F] to toggle light in dark interiors and caves.");

            SpawnPickupAt(root.transform, "Pickup_Aegis4_Knife", "Aegis4_SurvivalKnife",
                "Take Survival Knife", BlenderToWorld(plane, -9.0f, 1.42f, 0.93f), plane.rotation * Quaternion.Euler(0f, 35f, 0f),
                new[] { new ItemGrant(ItemId.SurvivalKnife, 1) }, PropStyle.KnifeFbx, mats,
                subtitle: "Survival Knife acquired! Press [1] to equip & Left-Click to slash.");

            SpawnPickupAt(root.transform, "Pickup_Aegis4_SatPhone", "Aegis4_BrokenSatPhone",
                "Inspect Damaged Sat-Phone", BlenderToWorld(plane, 10.85f, 0.0f, 1.29f), plane.rotation,
                new[] { new ItemGrant(ItemId.BrokenSatPhone, 1) }, PropStyle.SatPhone, mats,
                subtitle: "The Sat-Phone's transceiver is shattered. You must reach Outpost-09's Signal Tower to call for rescue.");

            SpawnPickupAt(root.transform, "Pickup_Aegis4_Food1", "Aegis4_Food1",
                "Take Canned Rations", BlenderToWorld(plane, -3.2f, 0.92f, 0.42f), plane.rotation,
                new[] { new ItemGrant(ItemId.CannedFood, 1) }, PropStyle.RationCan, mats);

            SpawnPickupAt(root.transform, "Pickup_Aegis4_Food2", "Aegis4_Food2",
                "Take Canned Rations", BlenderToWorld(plane, 1.2f, -0.92f, 0.42f), plane.rotation,
                new[] { new ItemGrant(ItemId.CannedFood, 1) }, PropStyle.RationCan, mats);

            SpawnPickupAt(root.transform, "Pickup_Aegis4_Food3", "Aegis4_Food3",
                "Take Canned Rations", BlenderToWorld(plane, 5.2f, -0.88f, 0.42f), plane.rotation,
                new[] { new ItemGrant(ItemId.CannedFood, 1) }, PropStyle.RationCan, mats);

            Vector3 extFoodPos = new Vector3(312f, terrain.SampleHeight(new Vector3(312f, 0f, 558f)) + baseY, 558f);
            SpawnPickupAt(root.transform, "Pickup_Aegis4_Food4", "Aegis4_Food4",
                "Take Canned Rations", extFoodPos, Quaternion.Euler(0f, 35f, 0f),
                new[] { new ItemGrant(ItemId.CannedFood, 1) }, PropStyle.RationCan, mats);

            SpawnPickupAt(root.transform, "Pickup_Aegis4_Circuit1", "Aegis4_Circuit1",
                "Take Circuit Component", BlenderToWorld(plane, 4.9f, 0.90f, 0.42f), plane.rotation,
                new[] { new ItemGrant(ItemId.CircuitComponent, 1) }, PropStyle.CircuitBoard, mats);

            Vector3 extCircuitPos = BlenderToWorld(plane, -8.8f, -5.0f, 0.0f);
            extCircuitPos.y = terrain.SampleHeight(extCircuitPos) + baseY;
            SpawnPickupAt(root.transform, "Pickup_Aegis4_Circuit2", "Aegis4_Circuit2",
                "Take Circuit Component", extCircuitPos, plane.rotation,
                new[] { new ItemGrant(ItemId.CircuitComponent, 1) }, PropStyle.CircuitBoard, mats);

            // Aegis-4 Locker Pickups (gated inside Plane_CaptainLocker until PIN 4295 entered)
            Transform lockerBody = FindChildRecursive(plane, "Plane_CaptainLocker")?.transform;
            Vector3 lockerBase = GetBoundsBottomCenter(lockerBody, BlenderToWorld(plane, 7.15f, 1.15f, 0.55f));
            Vector3 lockerOutOffset = plane.forward * 0.12f; // nudge toward open aisle front of locker (Blender -Y == Unity +Z)
            planeLockerPickups.Add(SpawnPickupAt(root.transform, "Pickup_PlaneLocker_Pistol", "Aegis4_LockerPistol",
                "Take 9mm Service Pistol", lockerBase + lockerOutOffset + new Vector3(0f, 0.14f, 0f), plane.rotation,
                new[] { new ItemGrant(ItemId.Pistol9mm, 1) }, PropStyle.WeaponCase, mats, startLocked: true,
                subtitle: "Recovered Captain's 9mm Service Pistol. Press [2] to equip."));
            planeLockerPickups.Add(SpawnPickupAt(root.transform, "Pickup_PlaneLocker_Ammo", "Aegis4_LockerAmmo",
                "Take 9mm Ammunition (x24)", lockerBase + lockerOutOffset + new Vector3(0f, 0.62f, 0f), plane.rotation,
                new[] { new ItemGrant(ItemId.PistolAmmo, 24) }, PropStyle.AmmoBox, mats, startLocked: true));
            planeLockerPickups.Add(SpawnPickupAt(root.transform, "Pickup_PlaneLocker_Circuits", "Aegis4_LockerCircuits",
                "Take Circuit Components (x2)", lockerBase + lockerOutOffset + new Vector3(0f, 1.06f, 0f), plane.rotation,
                new[] { new ItemGrant(ItemId.CircuitComponent, 2) }, PropStyle.CircuitBoard, mats, startLocked: true));

            // 4 Crew Clues on CrewBody_Slot_01..04 (4 - 2 - 9 - 5)
            (string slotName, int idx, int digit, string cName, string role, string quote)[] crewData =
            {
                ("CrewBody_Slot_01", 1, 4, "F/O D. Vance",    "Co-Pilot (Aft Cabin)",        "Locker override digit #1 is 4... tell Captain Hale the forward bulkhead held."),
                ("CrewBody_Slot_02", 2, 2, "Capt. R. Hale",   "Pilot (Cockpit)",             "Captain's personal tag stamped: PIN SLOT #2 -> 2. Check exterior wreckage for Sato and Lin."),
                ("CrewBody_Slot_03", 3, 9, "Eng. K. Sato",    "Flight Engineer (Skid Trail)", "Turbine sheared off... emergency manifest code #3 is 9."),
                ("CrewBody_Slot_04", 4, 5, "Dr. M. Lin",      "Bio-Tech Lead (Starboard Wing)", "Last locker digit #4 is 5. Signal Outpost-09 east of the ridge if anyone survives.")
            };
            foreach (var c in crewData)
            {
                Transform slot = FindChildRecursive(plane, c.slotName)?.transform;
                if (slot != null)
                {
                    SetupCrewClueSlot(slot, c.idx, c.digit, c.cName, c.role, c.quote, mats);
                }
                else
                {
                    Debug.LogError($"[FAIL] Missing crew slot '{c.slotName}' on Aegis-4!");
                }
            }

            // --- B. Building 1 (Security Wing) ---
            Transform b1 = GameObject.Find("Outpost09_Compound/PF_Outpost_Building1_SecurityWing")?.transform;
            if (b1 != null)
            {
                Vector3 deskTop = GetBoundsTopCenter(FindChildRecursive(b1, "Desk_B1_Security_Top")?.transform, b1.position);
                SpawnPickupAt(root.transform, "Pickup_Bldg1_PinNote", "Bldg1_PinNote",
                    "Read Security Wing Memo", deskTop, b1.rotation,
                    new[] { new ItemGrant(ItemId.Note_OutpostPinClue, 1) }, PropStyle.ClipboardNote, mats,
                    subtitle: "Memo read: Building 2 keypad requires 2 Circuits at the Junction Box, then founding year reversed.");

                Vector3 rack1Top = GetBoundsTopCenter(FindChildRecursive(b1, "Rack_B1_S1_Shelf1")?.transform, b1.position);
                SpawnPickupAt(root.transform, "Pickup_Bldg1_Battery", "Bldg1_Battery",
                    "Take Industrial Battery", rack1Top + b1.right * -0.55f, b1.rotation,
                    new[] { new ItemGrant(ItemId.IndustrialBattery, 1) }, PropStyle.Battery, mats);
                SpawnPickupAt(root.transform, "Pickup_Bldg1_Circuit", "Bldg1_Circuit",
                    "Take Circuit Component", rack1Top + b1.right * 0.55f, b1.rotation,
                    new[] { new ItemGrant(ItemId.CircuitComponent, 1) }, PropStyle.CircuitBoard, mats);

                Vector3 rack2Top = GetBoundsTopCenter(FindChildRecursive(b1, "Rack_B1_S2_Shelf1")?.transform, b1.position);
                SpawnPickupAt(root.transform, "Pickup_Bldg1_Food1", "Bldg1_Food1",
                    "Take Canned Rations", rack2Top + b1.right * -0.40f, b1.rotation,
                    new[] { new ItemGrant(ItemId.CannedFood, 1) }, PropStyle.RationCan, mats);
                SpawnPickupAt(root.transform, "Pickup_Bldg1_Food2", "Bldg1_Food2",
                    "Take Canned Rations", rack2Top + b1.right * 0.40f, b1.rotation,
                    new[] { new ItemGrant(ItemId.CannedFood, 1) }, PropStyle.RationCan, mats);
            }

            // --- C. Building 2 (Ops Command Director's Desk) ---
            Transform b2 = GameObject.Find("Outpost09_Compound/PF_Outpost_Building2_OpsCommand")?.transform;
            if (b2 != null)
            {
                Vector3 dirTop = GetBoundsTopCenter(FindChildRecursive(b2, "Desk_B2_Director_Top")?.transform, b2.position);
                SpawnPickupAt(root.transform, "Pickup_Bldg2_LabDossier", "Bldg2_LabDossier",
                    "Take Classified Lab Radiation Dossier", dirTop, b2.rotation,
                    new[] { new ItemGrant(ItemId.Doc_LabRadiation, 1) }, PropStyle.ClipboardNote, mats);
                SpawnPickupAt(root.transform, "Pickup_Bldg2_PistolAmmo", "Bldg2_PistolAmmo",
                    "Take 9mm Ammunition (x18)", dirTop + b2.forward * 0.52f, b2.rotation,
                    new[] { new ItemGrant(ItemId.PistolAmmo, 18) }, PropStyle.AmmoBox, mats);
                SpawnPickupAt(root.transform, "Pickup_Bldg2_Food", "Bldg2_Food",
                    "Take Canned Rations", dirTop - b2.forward * 0.52f, b2.rotation,
                    new[] { new ItemGrant(ItemId.CannedFood, 1) }, PropStyle.RationCan, mats);
            }

            // --- D. Signal Tower Shack (Coastal Map) ---
            Transform tower = GameObject.Find("Outpost09_Compound/PF_Outpost_SignalTower_Complex")?.transform;
            if (tower != null)
            {
                Vector3 mapTop = GetBoundsTopCenter(FindChildRecursive(tower, "Desk_Tower_MapTable_Top")?.transform, tower.position);
                SpawnPickupAt(root.transform, "Pickup_Tower_CoastalMap", "Tower_CoastalMap",
                    "Take Coastal Logistics Chart", mapTop, tower.rotation,
                    new[] { new ItemGrant(ItemId.Map_CoastalShipRoute, 1) }, PropStyle.CoastalMap, mats);
            }

            // --- E. Cave 1 (Supply Backpack) & Cave 2 (Security Officer Gear) ---
            Transform cave1Slot = GameObject.Find("World_Landmarks/Cave1_TheNest/Cave1_LootBackpack_Slot")?.transform;
            if (cave1Slot != null)
            {
                SpawnPickupAt(root.transform, "Pickup_Cave1_Supplies", "Cave1_SupplyBackpack",
                    "Loot Expedition Supply Pack (1 Battery, 2 Circuits, Food)", cave1Slot.position, cave1Slot.rotation,
                    new[]
                    {
                        new ItemGrant(ItemId.IndustrialBattery, 1),
                        new ItemGrant(ItemId.CircuitComponent, 2),
                        new ItemGrant(ItemId.CannedFood, 1)
                    }, PropStyle.SupplyBundle, mats);
            }

            Transform cave2Slot = GameObject.Find("World_Landmarks/Cave2_TheDen/Cave2_SecurityOfficer_Slot")?.transform;
            if (cave2Slot != null)
            {
                SpawnPickupAt(root.transform, "Pickup_Cave2_OfficerGear", "Cave2_OfficerGear",
                    "Loot Security Officer Gear (Hunting Rifle, .308 Ammo, Food)", cave2Slot.position, cave2Slot.rotation,
                    new[]
                    {
                        new ItemGrant(ItemId.HuntingRifle, 1),
                        new ItemGrant(ItemId.RifleAmmo, 12),
                        new ItemGrant(ItemId.CannedFood, 1)
                    }, PropStyle.RifleBundle, mats,
                    subtitle: "Bolt-Action Hunting Rifle recovered! Press [3] to equip.");
            }

            // --- F. SS Horizon Cargo Hold Hazmat Locker (gated behind Ship_HazmatLocker_Door) ---
            Transform ship = GameObject.Find("World_Landmarks/Landmark_SSHorizon")?.transform;
            if (ship != null)
            {
                Transform hazBody = FindChildRecursive(ship, "Ship_HazmatLocker")?.transform;
                Vector3 hazBase = GetBoundsBottomCenter(hazBody, ship.position);
                Vector3 hazForward = ship.forward * 0.14f; // open front side of locker
                shipLockerPickups.Add(SpawnPickupAt(root.transform, "Pickup_Ship_HazmatSuit", "Ship_HazmatSuit",
                    "Take Heavy Hazmat Suit", hazBase + hazForward - ship.right * 0.42f + new Vector3(0f, 0.25f, 0f), ship.rotation,
                    new[] { new ItemGrant(ItemId.HazmatSuit, 1) }, PropStyle.HazmatFold, mats, startLocked: true));
                shipLockerPickups.Add(SpawnPickupAt(root.transform, "Pickup_Ship_GasMask", "Ship_GasMask",
                    "Take CBRN Gas Mask", hazBase + hazForward + new Vector3(0f, 1.02f, 0f), ship.rotation,
                    new[] { new ItemGrant(ItemId.GasMask, 1) }, PropStyle.GasMaskBox, mats, startLocked: true));
                shipLockerPickups.Add(SpawnPickupAt(root.transform, "Pickup_Ship_Circuits", "Ship_Circuits",
                    "Take Circuit Components (x2)", hazBase + hazForward + ship.right * 0.42f + new Vector3(0f, 0.25f, 0f), ship.rotation,
                    new[] { new ItemGrant(ItemId.CircuitComponent, 2) }, PropStyle.CircuitBoard, mats, startLocked: true));
            }

            // --- G. Nuclear Lab Generator Rack Final Parts (2 Batteries, 3 Circuits) ---
            Transform lab = GameObject.Find("Outpost09_Compound/PF_Outpost_NuclearLab_Complex")?.transform;
            if (lab != null)
            {
                Transform genRack = FindChildRecursive(lab, "Lab_GeneratorRack")?.transform;
                Vector3 genBase = GetBoundsBottomCenter(genRack, lab.position);
                // Place at waist-height right against West access aisle of GeneratorRack (-10.1 vs -10.5/-13.8 in Blender -> lab.right in yaw 180!)
                Vector3 accessPos = BlenderToWorld(lab, 10.0f, -3.7f, 0.42f);
                accessPos.y = genBase.y;
                SpawnPickupAt(root.transform, "Pickup_Lab_GeneratorParts", "Lab_GeneratorRackParts",
                    "Loot Generator Rack Salvage (2 Batteries, 3 Circuits)", accessPos, lab.rotation,
                    new[]
                    {
                        new ItemGrant(ItemId.IndustrialBattery, 2),
                        new ItemGrant(ItemId.CircuitComponent, 3)
                    }, PropStyle.GeneratorBundle, mats,
                    subtitle: "Final Tower components recovered! Decontaminate the lab via the Master Control Room panel.");
            }

            // --- H. Early-Survival Food: Parachute Landing, Hidden Scout Camp, Supply Truck & 12 Coconuts ---
            float landingFoodY = terrain.SampleHeight(new Vector3(605.2f, 0f, 172.8f)) + baseY;
            SpawnPickupAt(root.transform, "Pickup_Landing_StarterFood", "Landing_StarterFood",
                "Take Emergency Canned Rations", new Vector3(605.2f, landingFoodY, 172.8f), Quaternion.Euler(0f, 20f, 0f),
                new[] { new ItemGrant(ItemId.CannedFood, 1) }, PropStyle.RationCan, mats,
                subtitle: "Emergency survival ration secured. Press [Q] to eat whenever hungry.");

            // Hidden Scout Camp (410, 320) — 3 CannedFood pickups around campfire & supply crate
            Transform camp = GameObject.Find("World_Landmarks/PF_Landmark_ScoutCamp")?.transform;
            Vector3 campBase = camp != null ? camp.position : new Vector3(410f, terrain.SampleHeight(new Vector3(410f, 0f, 320f)) + baseY, 320f);
            Vector2[] campOffsets = { new Vector2(-1.4f, 0.8f), new Vector2(1.8f, -1.1f), new Vector2(0.4f, 2.2f) };
            for (int i = 0; i < campOffsets.Length; i++)
            {
                float fx = campBase.x + campOffsets[i].x;
                float fz = campBase.z + campOffsets[i].y;
                float fy = terrain.SampleHeight(new Vector3(fx, 0f, fz)) + baseY;
                SpawnPickupAt(root.transform, $"Pickup_ScoutCamp_Food{i + 1}", $"ScoutCamp_Food{i + 1}",
                    "Take Scout Camp Rations", new Vector3(fx, fy, fz), Quaternion.Euler(0f, i * 75f, 0f),
                    new[] { new ItemGrant(ItemId.CannedFood, 1) }, PropStyle.RationCan, mats);
            }

            // Wrecked Supply Truck Bend (770, 480) — 2 CannedFood pickups beside truck
            Vector2[] truckCoords = { new Vector2(768.2f, 478.2f), new Vector2(772.4f, 481.6f) };
            for (int i = 0; i < truckCoords.Length; i++)
            {
                float fy = terrain.SampleHeight(new Vector3(truckCoords[i].x, 0f, truckCoords[i].y)) + baseY;
                SpawnPickupAt(root.transform, $"Pickup_SupplyTruck_Food{i + 1}", $"SupplyTruck_Food{i + 1}",
                    "Take Supply Truck Rations", new Vector3(truckCoords[i].x, fy, truckCoords[i].y), Quaternion.Euler(0f, -45f + i * 35f, 0f),
                    new[] { new ItemGrant(ItemId.CannedFood, 1) }, PropStyle.RationCan, mats);
            }

            // 12 Coastal Coconuts beneath palms near Parachute Landing & Coastal Trails
            Vector2[] coconutSpots =
            {
                new Vector2(588f, 162f), new Vector2(594f, 156f), new Vector2(609f, 158f), new Vector2(618f, 165f),
                new Vector2(628f, 174f), new Vector2(574f, 171f), new Vector2(562f, 182f), new Vector2(638f, 186f),
                new Vector2(648f, 160f), new Vector2(552f, 165f), new Vector2(614f, 194f), new Vector2(582f, 198f)
            };
            for (int i = 0; i < coconutSpots.Length; i++)
            {
                float cx = coconutSpots[i].x;
                float cz = coconutSpots[i].y;
                float cy = terrain.SampleHeight(new Vector3(cx, 0f, cz)) + baseY;
                if (cy < 14.6f) cy = 14.8f;
                SpawnPickupAt(root.transform, $"Pickup_Coconut_{i + 1:00}", $"Coconut_{i + 1:00}",
                    "Take Fresh Coconut (+18 Hunger)", new Vector3(cx, cy, cz), Quaternion.Euler(0f, i * 47f, 0f),
                    new[] { new ItemGrant(ItemId.Coconut, 1) }, PropStyle.CoconutFbx, mats);
            }
        }

        private static void SetupCrewClueSlot(
            Transform slot,
            int crewIndex,
            int digit,
            string crewName,
            string role,
            string quote,
            Dictionary<PropMatKind, Material> mats)
        {
            for (int i = slot.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(slot.GetChild(i).gameObject);
            }

            // Grounded tactical pack + glowing amber datapad visual
            GameObject bodyPack = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bodyPack.name = $"CrewMarkerVisual_{crewIndex}";
            bodyPack.transform.SetParent(slot, false);
            bodyPack.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            bodyPack.transform.localScale = new Vector3(0.56f, 0.26f, 0.72f);
            Object.DestroyImmediate(bodyPack.GetComponent<Collider>());
            bodyPack.GetComponent<Renderer>().sharedMaterial = mats[PropMatKind.GearOlive];

            GameObject tagPad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tagPad.name = $"CrewDatapad_{crewIndex}";
            tagPad.transform.SetParent(slot, false);
            tagPad.transform.localPosition = new Vector3(0.08f, 0.29f, 0.12f);
            tagPad.transform.localRotation = Quaternion.Euler(0f, 25f, 0f);
            tagPad.transform.localScale = new Vector3(0.24f, 0.05f, 0.32f);
            Object.DestroyImmediate(tagPad.GetComponent<Collider>());
            tagPad.GetComponent<Renderer>().sharedMaterial = mats[PropMatKind.TorchAmber];

            BoxCollider bc = slot.GetComponent<BoxCollider>();
            if (bc == null) bc = slot.gameObject.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.center = new Vector3(0f, 0.45f, 0f);
            bc.size = new Vector3(1.35f, 1.0f, 1.35f);

            CrewClueInteractable clue = slot.GetComponent<CrewClueInteractable>();
            if (clue == null) clue = slot.gameObject.AddComponent<CrewClueInteractable>();
            clue.Configure(crewIndex, digit, crewName, role, quote);
            EditorUtility.SetDirty(slot.gameObject);
        }

        private enum PropStyle
        {
            Backpack,
            Torch,
            TorchFbx,
            Knife,
            KnifeFbx,
            CoconutFbx,
            SatPhone,
            RationCan,
            CircuitBoard,
            WeaponCase,
            AmmoBox,
            ClipboardNote,
            Battery,
            CoastalMap,
            SupplyBundle,
            RifleBundle,
            HazmatFold,
            GasMaskBox,
            GeneratorBundle
        }

        private static WorldPickup SpawnPickupAt(
            Transform parent,
            string goName,
            string pickupId,
            string prompt,
            Vector3 worldPos,
            Quaternion worldRot,
            ItemGrant[] grants,
            PropStyle style,
            Dictionary<PropMatKind, Material> mats,
            bool startLocked = false,
            string subtitle = null)
        {
            GameObject go = new GameObject(goName);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(worldPos, worldRot);

            BuildPickupVisual(go.transform, style, mats);

            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.center = new Vector3(0f, 0.28f, 0f);
            bc.size = (style == PropStyle.RifleBundle || style == PropStyle.SupplyBundle || style == PropStyle.GeneratorBundle)
                ? new Vector3(1.1f, 0.85f, 1.1f)
                : new Vector3(0.65f, 0.60f, 0.65f);

            WorldPickup wp = go.AddComponent<WorldPickup>();
            wp.Configure(pickupId, prompt, grants, subtitle, startLocked);
            return wp;
        }

        private static void BuildPickupVisual(Transform parent, PropStyle style, Dictionary<PropMatKind, Material> mats)
        {
            switch (style)
            {
                case PropStyle.Backpack:
                case PropStyle.SupplyBundle:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.24f, 0f), new Vector3(0.46f, 0.48f, 0.30f), mats[PropMatKind.GearOlive]);
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.22f, 0.17f), new Vector3(0.34f, 0.28f, 0.08f), mats[PropMatKind.BatteryYellow]);
                    break;
                case PropStyle.Torch:
                    MakePart(parent, PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0f), new Vector3(0.08f, 0.16f, 0.08f), mats[PropMatKind.Gunmetal], Quaternion.Euler(90f, 20f, 0f));
                    MakePart(parent, PrimitiveType.Cylinder, new Vector3(0.05f, 0.06f, 0.14f), new Vector3(0.10f, 0.04f, 0.10f), mats[PropMatKind.TorchAmber], Quaternion.Euler(90f, 20f, 0f));
                    break;
                case PropStyle.TorchFbx:
                    InstantiateFbxVisual(parent, "Assets/_Project/Models/Props/Tool_Flashlight.fbx", new Vector3(0f, 0.04f, 0f), 1.35f, Quaternion.Euler(0f, 25f, 0f));
                    break;
                case PropStyle.Knife:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0.08f), new Vector3(0.06f, 0.02f, 0.26f), mats[PropMatKind.Gunmetal]);
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.03f, -0.10f), new Vector3(0.05f, 0.04f, 0.14f), mats[PropMatKind.GearOlive]);
                    break;
                case PropStyle.KnifeFbx:
                    InstantiateFbxVisual(parent, "Assets/_Project/Models/Props/Weapon_SurvivalKnife.fbx", new Vector3(0f, 0.035f, 0f), 1.45f, Quaternion.identity);
                    break;
                case PropStyle.CoconutFbx:
                    InstantiateFbxVisual(parent, "Assets/_Project/Models/Props/Prop_Coconut.fbx", Vector3.zero, 1.15f, Quaternion.identity);
                    break;
                case PropStyle.SatPhone:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), new Vector3(0.14f, 0.05f, 0.24f), mats[PropMatKind.Gunmetal]);
                    MakePart(parent, PrimitiveType.Cylinder, new Vector3(0.04f, 0.04f, 0.16f), new Vector3(0.02f, 0.10f, 0.02f), mats[PropMatKind.TorchAmber], Quaternion.Euler(78f, 15f, 0f));
                    break;
                case PropStyle.RationCan:
                    MakePart(parent, PrimitiveType.Cylinder, new Vector3(0f, 0.10f, 0f), new Vector3(0.18f, 0.10f, 0.18f), mats[PropMatKind.RationCan]);
                    break;
                case PropStyle.CircuitBoard:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.03f, 0f), new Vector3(0.32f, 0.04f, 0.24f), mats[PropMatKind.CircuitPcb]);
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0.06f, 0.06f, 0.04f), new Vector3(0.08f, 0.04f, 0.08f), mats[PropMatKind.Gunmetal]);
                    break;
                case PropStyle.Battery:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.16f, 0f), new Vector3(0.34f, 0.32f, 0.24f), mats[PropMatKind.BatteryYellow]);
                    MakePart(parent, PrimitiveType.Cylinder, new Vector3(-0.09f, 0.34f, 0f), new Vector3(0.05f, 0.04f, 0.05f), mats[PropMatKind.Gunmetal]);
                    MakePart(parent, PrimitiveType.Cylinder, new Vector3(0.09f, 0.34f, 0f), new Vector3(0.05f, 0.04f, 0.05f), mats[PropMatKind.TorchAmber]);
                    break;
                case PropStyle.WeaponCase:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.08f, 0f), new Vector3(0.42f, 0.14f, 0.30f), mats[PropMatKind.Gunmetal]);
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.16f, 0f), new Vector3(0.28f, 0.03f, 0.06f), mats[PropMatKind.TorchAmber]);
                    break;
                case PropStyle.RifleBundle:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.10f, 0f), new Vector3(0.95f, 0.18f, 0.34f), mats[PropMatKind.GearOlive]);
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.20f, 0f), new Vector3(0.75f, 0.06f, 0.10f), mats[PropMatKind.Gunmetal]);
                    break;
                case PropStyle.AmmoBox:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.12f, 0f), new Vector3(0.32f, 0.22f, 0.18f), mats[PropMatKind.AmmoBrass]);
                    break;
                case PropStyle.ClipboardNote:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0f), new Vector3(0.28f, 0.03f, 0.36f), mats[PropMatKind.Gunmetal]);
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.04f, 0f), new Vector3(0.24f, 0.015f, 0.30f), mats[PropMatKind.NotePaper]);
                    break;
                case PropStyle.CoastalMap:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.02f, 0f), new Vector3(0.56f, 0.02f, 0.42f), mats[PropMatKind.CoastalMap]);
                    break;
                case PropStyle.HazmatFold:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.16f, 0f), new Vector3(0.46f, 0.30f, 0.34f), mats[PropMatKind.BatteryYellow]);
                    break;
                case PropStyle.GasMaskBox:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0f, 0.14f, 0f), new Vector3(0.32f, 0.26f, 0.28f), mats[PropMatKind.Gunmetal]);
                    MakePart(parent, PrimitiveType.Cylinder, new Vector3(0f, 0.28f, 0f), new Vector3(0.14f, 0.05f, 0.14f), mats[PropMatKind.CircuitPcb]);
                    break;
                case PropStyle.GeneratorBundle:
                    MakePart(parent, PrimitiveType.Cube, new Vector3(-0.18f, 0.18f, 0f), new Vector3(0.38f, 0.36f, 0.28f), mats[PropMatKind.BatteryYellow]);
                    MakePart(parent, PrimitiveType.Cube, new Vector3(0.24f, 0.14f, 0.04f), new Vector3(0.34f, 0.26f, 0.28f), mats[PropMatKind.CircuitPcb]);
                    break;
            }
        }

        private static void InstantiateFbxVisual(Transform parent, string assetPath, Vector3 localPos, float scale, Quaternion rot)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (fbx == null) return;
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, parent);
            inst.transform.localPosition = localPos;
            inst.transform.localRotation = rot;
            inst.transform.localScale = Vector3.one * scale;
            foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        }

        private static void MakePart(Transform parent, PrimitiveType type, Vector3 localPos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = rot ?? Quaternion.identity;
            part.transform.localScale = scale;
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.GetComponent<Renderer>().sharedMaterial = mat;
        }

        // ======================================================================
        // 4. WIRE LOCKED INTERACTABLES ONTO EXISTING SCENE PIVOTS
        // ======================================================================
        private static void WireAllLockedInteractables(WorldPickup[] planeLockerPickups, WorldPickup[] shipLockerPickups)
        {
            // A. Crashed Plane Captain's Locker (PIN 4295) + Keypad Proxy
            Transform plane = GameObject.Find("World_Landmarks/PF_Landmark_CrashedPlane_Aegis4")?.transform;
            if (plane != null)
            {
                GameObject doorGo = FindChildRecursive(plane, "Plane_CaptainLocker_Door");
                GameObject padGo = FindChildRecursive(plane, "Plane_Locker_Keypad");
                AnimatedInteractable doorAnim = doorGo != null ? doorGo.GetComponent<AnimatedInteractable>() : null;
                if (doorGo != null && doorAnim != null)
                {
                    LockedInteractable lockDoor = EnsureComponent<LockedInteractable>(doorGo);
                    lockDoor.ConfigurePin(
                        "AEGIS-4 CAPTAIN'S LOCKER",
                        "Enter 4-digit PIN (Hint: Inspect all 4 Crew Tags #1..#4)",
                        "4295",
                        "Unlock Captain's Locker [PIN]",
                        "CAPTAIN'S LOCKER UNLOCKED",
                        doorAnim,
                        planeLockerPickups);

                    if (padGo != null)
                    {
                        EnsureTriggerOrBoxCollider(padGo);
                        LockedInteractable padProxy = EnsureComponent<LockedInteractable>(padGo);
                        padProxy.ConfigureProxy(lockDoor, doorAnim);
                    }
                }
            }

            // B. Building 1 Plaque Journal Note
            Transform b1 = GameObject.Find("Outpost09_Compound/PF_Outpost_Building1_SecurityWing")?.transform;
            if (b1 != null)
            {
                GameObject plaque = FindChildRecursive(b1, "Plaque_Outpost1987");
                if (plaque != null)
                {
                    LockedInteractable li = EnsureComponent<LockedInteractable>(plaque);
                    li.ConfigureSimpleStory(LockMode.PlaqueJournal, "Read Wall Plaque");
                }
            }

            // C. Building 2 Circuit Junction Box (2 Circuits) + Keypad (PIN 7891) + Sliding Door Proxy
            Transform b2 = GameObject.Find("Outpost09_Compound/PF_Outpost_Building2_OpsCommand")?.transform;
            if (b2 != null)
            {
                GameObject jBox = FindChildRecursive(b2, "Circuit_JunctionBox");
                GameObject kPad = FindChildRecursive(b2, "Panel_Bldg2_Keypad");
                GameObject b2Door = FindChildRecursive(b2, "Door_Bldg2_Sliding");

                LockedInteractable powerLock = null;
                if (jBox != null)
                {
                    EnsureTriggerOrBoxCollider(jBox);
                    powerLock = EnsureComponent<LockedInteractable>(jBox);
                    powerLock.ConfigureCircuitRepair(
                        2,
                        "Repair Circuit Junction Box",
                        "BUILDING 2 POWER RESTORED \u2014 KEYPAD ONLINE",
                        jBox.GetComponent<Renderer>());
                }

                AnimatedInteractable b2DoorAnim = b2Door != null ? b2Door.GetComponent<AnimatedInteractable>() : null;
                if (kPad != null && b2DoorAnim != null)
                {
                    EnsureTriggerOrBoxCollider(kPad);
                    LockedInteractable keypadLock = EnsureComponent<LockedInteractable>(kPad);
                    keypadLock.ConfigurePowerAndPin(
                        powerLock,
                        "OUTPOST-09 OPS COMMAND",
                        "Hint: Outpost founding year reversed (See Building 1 Memo / Plaque)",
                        "7891",
                        "Enter Ops Command Keypad [PIN]",
                        "OPS COMMAND BLAST DOOR UNLOCKED",
                        b2DoorAnim);

                    if (b2Door != null)
                    {
                        LockedInteractable doorProxy = EnsureComponent<LockedInteractable>(b2Door);
                        doorProxy.ConfigureProxy(keypadLock, b2DoorAnim);
                    }
                }
            }

            // D. Signal Tower Junction Box (10 Circuits + 4 Batteries)
            Transform tower = GameObject.Find("Outpost09_Compound/PF_Outpost_SignalTower_Complex")?.transform;
            if (tower != null)
            {
                GameObject jBox = FindChildRecursive(tower, "Tower_JunctionBox");
                GameObject jDoor = FindChildRecursive(tower, "Tower_JunctionBox_Door");
                GameObject dish = FindChildRecursive(tower, "Tower_Dish_Pivot");
                Renderer statusRend = FindChildRecursive(tower, "Tower_StatusLight")?.GetComponent<Renderer>();

                AnimatedInteractable jDoorAnim = jDoor != null ? jDoor.GetComponent<AnimatedInteractable>() : null;
                AnimatedInteractable dishAnim = dish != null ? dish.GetComponent<AnimatedInteractable>() : null;
                if (jBox != null)
                {
                    LockedInteractable towerLock = EnsureComponent<LockedInteractable>(jBox);
                    towerLock.ConfigureSignalTowerRepair(10, 4, jDoorAnim, dishAnim, statusRend);

                    if (jDoor != null)
                    {
                        LockedInteractable doorProxy = EnsureComponent<LockedInteractable>(jDoor);
                        doorProxy.ConfigureProxy(towerLock, jDoorAnim);
                    }
                }
            }

            // E. SS Horizon Hazmat Locker Door (reveals gated HazmatSuit + GasMask + Circuits without auto-granting)
            Transform ship = GameObject.Find("World_Landmarks/Landmark_SSHorizon")?.transform;
            if (ship != null)
            {
                GameObject hazDoor = FindChildRecursive(ship, "Ship_HazmatLocker_Door");
                AnimatedInteractable hazAnim = hazDoor != null ? hazDoor.GetComponent<AnimatedInteractable>() : null;
                if (hazDoor != null && hazAnim != null)
                {
                    hazAnim.ConfigureLinksAndEffects(null, grantsHazmat: false);
                    LockedInteractable hazReveal = EnsureComponent<LockedInteractable>(hazDoor);
                    hazReveal.ConfigureLockerReveal(hazAnim, shipLockerPickups);
                }
            }

            // F. Nuclear Lab Airlock Warning + Vent Override Panel + Radio Control Desk
            Transform lab = GameObject.Find("Outpost09_Compound/PF_Outpost_NuclearLab_Complex")?.transform;
            if (lab != null)
            {
                RadiationZone radZone = lab.Find("NuclearLab_RadiationZone")?.GetComponent<RadiationZone>();

                GameObject airlock = FindChildRecursive(lab, "Door_Lab_Airlock");
                AnimatedInteractable airAnim = airlock != null ? airlock.GetComponent<AnimatedInteractable>() : null;
                if (airlock != null && airAnim != null)
                {
                    LockedInteractable airLock = EnsureComponent<LockedInteractable>(airlock);
                    airLock.ConfigureLabControl(LockMode.HazmatWarningAirlock, airAnim, radZone);
                }

                GameObject ventPanel = FindChildRecursive(lab, "Emergency_Vent_Override_Panel");
                AnimatedInteractable ventAnim = ventPanel != null ? ventPanel.GetComponent<AnimatedInteractable>() : null;
                if (ventPanel != null)
                {
                    LockedInteractable ventLock = EnsureComponent<LockedInteractable>(ventPanel);
                    ventLock.ConfigureLabControl(LockMode.EmergencyVentOverride, ventAnim, radZone);
                }

                GameObject radioDesk = FindChildRecursive(lab, "Lab_RadioControlDesk");
                if (radioDesk != null)
                {
                    EnsureTriggerOrBoxCollider(radioDesk);
                    LockedInteractable radioLock = EnsureComponent<LockedInteractable>(radioDesk);
                    radioLock.ConfigureLabControl(LockMode.RadioBroadcastDesk, null, radZone);
                }
            }

            // G. Mountain Overlook Survey Beacon
            Transform beacon = GameObject.Find("World_Landmarks/PF_Landmark_Overlook_Beacon/Prop_Beacon_Box")?.transform;
            if (beacon != null)
            {
                EnsureTriggerOrBoxCollider(beacon.gameObject);
                LockedInteractable beaconLock = EnsureComponent<LockedInteractable>(beacon.gameObject);
                beaconLock.ConfigureSimpleStory(LockMode.SurveyBeacon, "Inspect Mountain Survey Beacon");
            }
        }

        // ======================================================================
        // 5. PHASE 7 COMBAT ENCOUNTER ZONE HOOKS
        // ======================================================================
        private static void PlaceEncounterHooks(Terrain terrain, float baseY)
        {
            GameObject old = GameObject.Find("World_EncounterHooks");
            if (old != null) Object.DestroyImmediate(old);

            GameObject root = new GameObject("World_EncounterHooks");

            // 1. Building 2 Ops Hall — Abnormal Wolf Ambush
            Transform b2 = GameObject.Find("Outpost09_Compound/PF_Outpost_Building2_OpsCommand")?.transform;
            if (b2 != null)
            {
                Vector3 center = BlenderToWorld(b2, -1.0f, 0.0f, 1.8f);
                CreateEncounterArena(
                    root.transform, "EncounterHook_Bldg2_Wolf", "Ops Command Ambush",
                    "A low snarling echo scrapes across the Operations Hall...",
                    center, b2.rotation, new Vector3(11.5f, 3.6f, 15.5f),
                    new[] { BlenderToWorld(b2, 3.5f, -3.5f, 0.42f), BlenderToWorld(b2, 3.5f, 3.5f, 0.42f) });
            }

            // 2. Cave 1 Chamber — Feral Pack
            Transform c1 = GameObject.Find("World_Landmarks/Cave1_TheNest")?.transform;
            if (c1 != null)
            {
                Vector3 center = c1.TransformPoint(new Vector3(0f, 2.2f, 23.5f));
                CreateEncounterArena(
                    root.transform, "EncounterHook_Cave1_Pack", "Cave 1 — The Nest",
                    "Eyes catch your torchlight deep inside The Nest...",
                    center, c1.rotation, new Vector3(17f, 5.0f, 14f),
                    new[]
                    {
                        c1.TransformPoint(new Vector3(-5.5f, 0.05f, 27.5f)),
                        c1.TransformPoint(new Vector3( 0.0f, 0.05f, 29.0f)),
                        c1.TransformPoint(new Vector3( 5.5f, 0.05f, 27.5f))
                    });
            }

            // 3. Cave 2 Chamber — Mutated Bear
            Transform c2 = GameObject.Find("World_Landmarks/Cave2_TheDen")?.transform;
            if (c2 != null)
            {
                Vector3 center = c2.TransformPoint(new Vector3(0f, 2.2f, 23.5f));
                CreateEncounterArena(
                    root.transform, "EncounterHook_Cave2_Bear", "Cave 2 — The Den",
                    "Heavy claws rattle against the basalt pillars in The Den...",
                    center, c2.rotation, new Vector3(17f, 5.0f, 14f),
                    new[]
                    {
                        c2.TransformPoint(new Vector3(-4.0f, 0.05f, 28.5f)),
                        c2.TransformPoint(new Vector3( 4.0f, 0.05f, 28.5f))
                    });
            }

            // 4. SS Horizon Cargo Hold — Husk Reaver
            Transform ship = GameObject.Find("World_Landmarks/Landmark_SSHorizon")?.transform;
            if (ship != null)
            {
                Vector3 center = BlenderToWorld(ship, 0.0f, 0.0f, 3.8f);
                CreateEncounterArena(
                    root.transform, "EncounterHook_Ship_Reaver", "SS Horizon — Cargo Hold",
                    "Something drags across the rusted steel deck ahead...",
                    center, ship.rotation, new Vector3(18f, 4.4f, 11f),
                    new[]
                    {
                        BlenderToWorld(ship, -5.5f, 1.5f, 2.22f),
                        BlenderToWorld(ship,  0.0f, 4.0f, 2.22f),
                        BlenderToWorld(ship,  5.5f, 1.5f, 2.22f)
                    });
            }

            // 5. Nuclear Lab Reactor Hall — Subject Zero Boss
            Transform lab = GameObject.Find("Outpost09_Compound/PF_Outpost_NuclearLab_Complex")?.transform;
            if (lab != null)
            {
                Vector3 center = BlenderToWorld(lab, 10.5f, -3.5f, 2.4f);
                CreateEncounterArena(
                    root.transform, "EncounterHook_Lab_SubjectZero", "Nuclear Lab — Subject Zero",
                    "Reactor alarms shudder — heavy footsteps echo around the containment pillars...",
                    center, lab.rotation, new Vector3(18f, 4.6f, 16f),
                    new[]
                    {
                        BlenderToWorld(lab, 14.5f, -7.5f, 0.42f),
                        BlenderToWorld(lab, 14.5f,  0.5f, 0.42f),
                        BlenderToWorld(lab,  8.5f, -9.5f, 0.42f)
                    });
            }
        }

        private static void CreateEncounterArena(
            Transform parent,
            string id,
            string displayName,
            string subtitle,
            Vector3 worldPos,
            Quaternion worldRot,
            Vector3 boxSize,
            Vector3[] spawnPositions)
        {
            GameObject go = new GameObject(id);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(worldPos, worldRot);

            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = boxSize;

            var spawns = new Transform[spawnPositions.Length];
            for (int i = 0; i < spawnPositions.Length; i++)
            {
                GameObject sp = new GameObject($"SpawnPoint_0{i + 1}");
                sp.transform.SetParent(go.transform, false);
                sp.transform.position = spawnPositions[i];
                spawns[i] = sp.transform;
            }

            EncounterZoneHook hook = go.AddComponent<EncounterZoneHook>();
            hook.Configure(id, displayName, subtitle, combatClearRequired: false, spawns);
        }

        // ======================================================================
        // 6. PHASE 6 HUD EXTENSIONS & MODAL OVERLAYS
        // ======================================================================
        private static void BuildPhase6HudAndModals(
            SurvivalHUD hud,
            ChrisThirdPersonController playerCtrl,
            PlayerInventory playerInv,
            PlayerSurvivalSystem survival,
            Sprite whiteSprite,
            Sprite mapSprite,
            Sprite arrowSprite,
            DiscoveryZone[] allZones,
            out KeypadUI keypadUi,
            out IslandMapUI mapUi,
            out InventoryUI invUi)
        {
            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Transform canvasTr = hud.transform;

            // Remove old Phase 6 UI children if re-running idempotently
            string[] rebuildNames =
            {
                "Equipment_QuickBar", "Objective_Panel", "Subtitle_Panel",
                "Keypad_Overlay", "IslandMap_Overlay", "Inventory_Overlay", "EndScreen_Overlay"
            };
            foreach (string rn in rebuildNames)
            {
                Transform t = canvasTr.Find(rn);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }

            // Fix legacy Phase 5 raycastTarget=true on non-interactive HUD panels so clicks always reach modals cleanly
            foreach (Image img in canvasTr.GetComponentsInChildren<Image>(true))
            {
                if (img.GetComponent<Button>() == null && img.GetComponent<Slider>() == null)
                {
                    img.raycastTarget = false;
                }
            }

            // A. Bottom-Left Weapon & Supply Quick-Bar (just above Vitals_Panel y=170)
            GameObject equipBar = MakePanel("Equipment_QuickBar", canvasTr, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(28f, 178f), new Vector2(340f, 56f), new Color(0.06f, 0.07f, 0.09f, 0.80f), whiteSprite);

            var slotBgs = new Image[3];
            var slotTexts = new Text[3];
            string[] defSlots = { "[1] ---", "[2] ---", "[3] ---" };
            for (int i = 0; i < 3; i++)
            {
                GameObject slot = MakePanel($"Slot_{i + 1}", equipBar.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(8f + i * 110f, -6f), new Vector2(104f, 24f), new Color(0.08f, 0.09f, 0.11f, 0.72f), whiteSprite);
                slot.GetComponent<RectTransform>().pivot = new Vector2(0f, 1f);
                slotBgs[i] = slot.GetComponent<Image>();
                Text st = MakeText("Text", slot.transform, uiFont, defSlots[i], 11, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.45f, 0.48f, 0.52f, 1f));
                Stretch(st.rectTransform);
                slotTexts[i] = st;
            }

            Text quickFoodTxt = MakeText("QuickFood", equipBar.transform, uiFont, "[Q] FOOD x0", 11, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.48f, 0.52f, 0.56f, 1f));
            RectTransform qfRt = quickFoodTxt.rectTransform;
            qfRt.anchorMin = new Vector2(0f, 0f); qfRt.anchorMax = new Vector2(0f, 0f);
            qfRt.pivot = new Vector2(0f, 0f); qfRt.anchoredPosition = new Vector2(10f, 4f); qfRt.sizeDelta = new Vector2(110f, 20f);

            Text quickHintTxt = MakeText("QuickKeys", equipBar.transform, uiFont, "[TAB] BAG   [M] MAP   |   PARTS: 0C / 0B", 11, FontStyle.Normal, TextAnchor.MiddleRight, new Color(0.70f, 0.76f, 0.82f, 1f));
            RectTransform qhRt = quickHintTxt.rectTransform;
            qhRt.anchorMin = new Vector2(1f, 0f); qhRt.anchorMax = new Vector2(1f, 0f);
            qhRt.pivot = new Vector2(1f, 0f); qhRt.anchoredPosition = new Vector2(-10f, 4f); qhRt.sizeDelta = new Vector2(218f, 20f);

            // B. Top-Right Objective Tracker
            GameObject objPanel = MakePanel("Objective_Panel", canvasTr, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-28f, -18f), new Vector2(460f, 118f), new Color(0.06f, 0.07f, 0.09f, 0.82f), whiteSprite);
            objPanel.GetComponent<RectTransform>().pivot = new Vector2(1f, 1f);

            GameObject objAccent = MakePanel("AccentBar", objPanel.transform, new Vector2(0f, 0f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(4f, 0f), new Color(0.92f, 0.65f, 0.16f, 1f), whiteSprite);
            objAccent.GetComponent<RectTransform>().pivot = new Vector2(0f, 0.5f);

            Text objHead = MakeText("Header", objPanel.transform, uiFont, "MISSION 1 \u2014 HIGH GROUND", 14, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.95f, 0.74f, 0.24f, 1f));
            RectTransform ohRt = objHead.rectTransform;
            ohRt.anchorMin = new Vector2(0f, 1f); ohRt.anchorMax = new Vector2(1f, 1f);
            ohRt.pivot = new Vector2(0f, 1f); ohRt.anchoredPosition = new Vector2(16f, -10f); ohRt.sizeDelta = new Vector2(-28f, 24f);

            Text objBody = MakeText("Body", objPanel.transform, uiFont, "Climb North toward Mountain Overlook.", 13, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.88f, 0.91f, 0.94f, 1f));
            RectTransform obRt = objBody.rectTransform;
            obRt.anchorMin = new Vector2(0f, 0f); obRt.anchorMax = new Vector2(1f, 1f);
            obRt.offsetMin = new Vector2(16f, 10f); obRt.offsetMax = new Vector2(-12f, -38f);

            // C. Bottom-Center Narrative Subtitle Bar
            GameObject subPanel = MakePanel("Subtitle_Panel", canvasTr, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 52f), new Vector2(840f, 56f), new Color(0.04f, 0.05f, 0.07f, 0.84f), whiteSprite);
            subPanel.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            CanvasGroup subCg = subPanel.AddComponent<CanvasGroup>();
            subCg.alpha = 0f;
            Text subTxt = MakeText("SubtitleText", subPanel.transform, uiFont, "", 15, FontStyle.Italic, TextAnchor.MiddleCenter, new Color(0.96f, 0.92f, 0.80f, 1f));
            Stretch(subTxt.rectTransform, 18f, 6f);

            // D. Keypad Modal
            keypadUi = BuildKeypadOverlay(canvasTr, uiFont, whiteSprite);

            // E. Island Map Modal [M]
            mapUi = BuildIslandMapOverlay(canvasTr, uiFont, whiteSprite, mapSprite, arrowSprite, playerCtrl.transform, allZones);

            // F. Inventory & Journal Modal [I] / [Tab]
            invUi = BuildInventoryOverlay(canvasTr, uiFont, whiteSprite, playerInv, survival);

            // G. Mission 7C Rescue End Screen
            BuildEndScreenOverlay(canvasTr, uiFont, whiteSprite,
                out GameObject endOverlay, out Text endStatsTxt, out Button endContBtn, out Button endRestartBtn);

            // Keep Pause_Overlay on top of modals except EndScreen
            Transform pauseTr = canvasTr.Find("Pause_Overlay");
            if (pauseTr != null) pauseTr.SetAsLastSibling();
            endOverlay.transform.SetAsLastSibling();

            // Wire all Phase 6 Serialized Fields onto SurvivalHUD
            SerializedObject hudSo = new SerializedObject(hud);
            hudSo.FindProperty("playerInventory").objectReferenceValue = playerInv;
            SetArray(hudSo.FindProperty("weaponSlotBgs"), slotBgs);
            SetArray(hudSo.FindProperty("weaponSlotTexts"), slotTexts);
            hudSo.FindProperty("quickFoodText").objectReferenceValue = quickFoodTxt;
            hudSo.FindProperty("quickKeysHintText").objectReferenceValue = quickHintTxt;
            hudSo.FindProperty("objectivePanel").objectReferenceValue = objPanel;
            hudSo.FindProperty("objectiveHeaderText").objectReferenceValue = objHead;
            hudSo.FindProperty("objectiveBodyText").objectReferenceValue = objBody;
            hudSo.FindProperty("subtitleGroup").objectReferenceValue = subCg;
            hudSo.FindProperty("subtitleText").objectReferenceValue = subTxt;
            hudSo.FindProperty("keypadUI").objectReferenceValue = keypadUi;
            hudSo.FindProperty("islandMapUI").objectReferenceValue = mapUi;
            hudSo.FindProperty("inventoryUI").objectReferenceValue = invUi;
            hudSo.FindProperty("endScreenOverlay").objectReferenceValue = endOverlay;
            hudSo.FindProperty("endStatsText").objectReferenceValue = endStatsTxt;
            hudSo.FindProperty("endContinueButton").objectReferenceValue = endContBtn;
            hudSo.FindProperty("endRestartButton").objectReferenceValue = endRestartBtn;
            hudSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(hud);
        }

        private static KeypadUI BuildKeypadOverlay(Transform canvasTr, Font font, Sprite whiteSprite)
        {
            GameObject overlay = MakePanel("Keypad_Overlay", canvasTr, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.02f, 0.03f, 0.04f, 0.80f), whiteSprite, blockRaycasts: true);
            Stretch(overlay.GetComponent<RectTransform>());
            KeypadUI kp = overlay.AddComponent<KeypadUI>();

            GameObject card = MakePanel("Keypad_Card", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(390f, 520f), new Color(0.07f, 0.09f, 0.12f, 0.98f), whiteSprite, blockRaycasts: true);
            card.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);

            Text title = MakeText("Title", card.transform, font, "SECURITY KEYPAD", 20, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.95f, 0.72f, 0.22f, 1f));
            RectTransform tRt = title.rectTransform;
            tRt.anchorMin = new Vector2(0f, 1f); tRt.anchorMax = new Vector2(1f, 1f);
            tRt.pivot = new Vector2(0.5f, 1f); tRt.anchoredPosition = new Vector2(0f, -18f); tRt.sizeDelta = new Vector2(-24f, 32f);

            Text hint = MakeText("Hint", card.transform, font, "Enter 4-digit PIN", 12, FontStyle.Italic, TextAnchor.MiddleCenter, new Color(0.72f, 0.78f, 0.84f, 1f));
            RectTransform hRt = hint.rectTransform;
            hRt.anchorMin = new Vector2(0f, 1f); hRt.anchorMax = new Vector2(1f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f); hRt.anchoredPosition = new Vector2(0f, -50f); hRt.sizeDelta = new Vector2(-28f, 30f);

            GameObject dispBg = MakePanel("DisplayBg", card.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -88f), new Vector2(310f, 54f), new Color(0.03f, 0.04f, 0.05f, 1f), whiteSprite);
            dispBg.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            Text codeDisp = MakeText("CodeText", dispBg.transform, font, "_  _  _  _", 28, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.96f, 0.76f, 0.24f, 1f));
            Stretch(codeDisp.rectTransform);

            Text status = MakeText("Status", card.transform, font, "ENTER 4-DIGIT ACCESS CODE", 12, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.75f, 0.80f, 0.85f, 1f));
            RectTransform sRt = status.rectTransform;
            sRt.anchorMin = new Vector2(0f, 1f); sRt.anchorMax = new Vector2(1f, 1f);
            sRt.pivot = new Vector2(0.5f, 1f); sRt.anchoredPosition = new Vector2(0f, -150f); sRt.sizeDelta = new Vector2(-24f, 24f);

            var digits = new Button[10];
            float startX = -102f;
            float startY = -186f;
            float stepX = 102f;
            float stepY = 64f;

            for (int n = 1; n <= 9; n++)
            {
                int col = (n - 1) % 3;
                int row = (n - 1) / 3;
                digits[n] = MakeButton($"Btn_{n}", card.transform, font, whiteSprite,
                    new Vector2(startX + col * stepX, startY - row * stepY), new Vector2(92f, 54f),
                    n.ToString(), new Color(0.14f, 0.17f, 0.22f, 1f));
            }
            Button clrBtn = MakeButton("Btn_CLR", card.transform, font, whiteSprite,
                new Vector2(startX, startY - 3 * stepY), new Vector2(92f, 54f), "CLR", new Color(0.36f, 0.16f, 0.14f, 1f));
            digits[0] = MakeButton("Btn_0", card.transform, font, whiteSprite,
                new Vector2(0f, startY - 3 * stepY), new Vector2(92f, 54f), "0", new Color(0.14f, 0.17f, 0.22f, 1f));
            Button entBtn = MakeButton("Btn_ENT", card.transform, font, whiteSprite,
                new Vector2(-startX, startY - 3 * stepY), new Vector2(92f, 54f), "ENT", new Color(0.16f, 0.42f, 0.24f, 1f));

            Button closeBtn = MakeButton("Btn_Close", card.transform, font, whiteSprite,
                new Vector2(0f, -460f), new Vector2(296f, 38f), "CANCEL [ESC]", new Color(0.18f, 0.20f, 0.24f, 1f));

            overlay.SetActive(false);

            SerializedObject so = new SerializedObject(kp);
            so.FindProperty("rootPanel").objectReferenceValue = overlay;
            so.FindProperty("titleText").objectReferenceValue = title;
            so.FindProperty("hintText").objectReferenceValue = hint;
            so.FindProperty("codeDisplayText").objectReferenceValue = codeDisp;
            so.FindProperty("statusText").objectReferenceValue = status;
            SetArray(so.FindProperty("digitButtons"), digits);
            so.FindProperty("clearButton").objectReferenceValue = clrBtn;
            so.FindProperty("enterButton").objectReferenceValue = entBtn;
            so.FindProperty("closeButton").objectReferenceValue = closeBtn;
            so.ApplyModifiedPropertiesWithoutUndo();
            return kp;
        }

        private static IslandMapUI BuildIslandMapOverlay(
            Transform canvasTr,
            Font font,
            Sprite whiteSprite,
            Sprite mapSprite,
            Sprite arrowSprite,
            Transform playerTr,
            DiscoveryZone[] allZones)
        {
            GameObject overlay = MakePanel("IslandMap_Overlay", canvasTr, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.02f, 0.03f, 0.04f, 0.86f), whiteSprite, blockRaycasts: true);
            Stretch(overlay.GetComponent<RectTransform>());
            IslandMapUI mapUi = overlay.AddComponent<IslandMapUI>();

            GameObject frame = MakePanel("Map_Frame", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1180f, 800f), new Color(0.06f, 0.08f, 0.11f, 0.98f), whiteSprite, blockRaycasts: true);
            frame.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);

            // Map Image Square on Left (740x740)
            GameObject mapGo = MakePanel("Map_Image", frame.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(24f, 0f), new Vector2(740f, 740f), Color.white, mapSprite);
            RectTransform mapRt = mapGo.GetComponent<RectTransform>();
            mapRt.pivot = new Vector2(0f, 0.5f);

            GameObject markerContainer = new GameObject("Marker_Container");
            markerContainer.transform.SetParent(mapGo.transform, false);
            RectTransform mcRt = markerContainer.AddComponent<RectTransform>();
            Stretch(mcRt);

            GameObject arrowGo = MakePanel("Player_Arrow", mapGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(26f, 26f), Color.white, arrowSprite);
            RectTransform arrowRt = arrowGo.GetComponent<RectTransform>();
            arrowRt.pivot = new Vector2(0.5f, 0.5f);

            // Right Tactical Sidebar (376px wide)
            GameObject side = MakePanel("Map_Sidebar", frame.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-24f, 0f), new Vector2(376f, 740f), new Color(0.08f, 0.10f, 0.14f, 0.95f), whiteSprite);
            side.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);

            Text header = MakeText("Header", side.transform, font, "KORA ATOLL \u2014 TACTICAL MAP", 20, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.95f, 0.76f, 0.24f, 1f));
            RectTransform hr = header.rectTransform;
            hr.anchorMin = new Vector2(0f, 1f); hr.anchorMax = new Vector2(1f, 1f);
            hr.pivot = new Vector2(0f, 1f); hr.anchoredPosition = new Vector2(18f, -16f); hr.sizeDelta = new Vector2(-36f, 32f);

            Text coords = MakeText("Coords", side.transform, font, "CHRIS POS: X 600m  Z 170m  ALT 18.1m", 13, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.86f, 0.92f, 0.96f, 1f));
            RectTransform cr = coords.rectTransform;
            cr.anchorMin = new Vector2(0f, 1f); cr.anchorMax = new Vector2(1f, 1f);
            cr.pivot = new Vector2(0f, 1f); cr.anchoredPosition = new Vector2(18f, -58f); cr.sizeDelta = new Vector2(-36f, 26f);

            Text discCount = MakeText("DiscCount", side.transform, font, "LOCATIONS DISCOVERED: 0 / 23", 13, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.45f, 0.88f, 0.62f, 1f));
            RectTransform dr = discCount.rectTransform;
            dr.anchorMin = new Vector2(0f, 1f); dr.anchorMax = new Vector2(1f, 1f);
            dr.pivot = new Vector2(0f, 1f); dr.anchoredPosition = new Vector2(18f, -88f); dr.sizeDelta = new Vector2(-36f, 26f);

            Text missionBox = MakeText("MissionBox", side.transform, font, "ACTIVE OBJECTIVE", 14, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.92f, 0.94f, 0.96f, 1f));
            RectTransform mr = missionBox.rectTransform;
            mr.anchorMin = new Vector2(0f, 1f); mr.anchorMax = new Vector2(1f, 1f);
            mr.pivot = new Vector2(0f, 1f); mr.anchoredPosition = new Vector2(18f, -134f); mr.sizeDelta = new Vector2(-36f, 190f);

            Text legend = MakeText("Legend", side.transform, font,
                "MAP LEGEND\n" +
                "\u25A0 Gold Marker   \u2014 Discovered Landmark\n" +
                "\u25A0 Cyan Marker   \u2014 Discovered Outpost Facility\n" +
                "\u25A0 Sage Marker   \u2014 Discovered Trail Fork\n" +
                "\u25A0 Amber [INTEL] \u2014 Revealed Mission Target\n" +
                "\u25A0 Dark Fog      \u2014 Unexplored Territory\n\n" +
                "Gold Arrow shows Chris's live heading.",
                13, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.72f, 0.78f, 0.84f, 1f));
            RectTransform lr = legend.rectTransform;
            lr.anchorMin = new Vector2(0f, 1f); lr.anchorMax = new Vector2(1f, 1f);
            lr.pivot = new Vector2(0f, 1f); lr.anchoredPosition = new Vector2(18f, -350f); lr.sizeDelta = new Vector2(-36f, 260f);

            Button closeBtn = MakeButton("Btn_CloseMap", side.transform, font, whiteSprite,
                new Vector2(0f, -672f), new Vector2(320f, 44f), "CLOSE MAP [M / ESC]", new Color(0.20f, 0.24f, 0.29f, 1f));

            overlay.SetActive(false);

            SerializedObject so = new SerializedObject(mapUi);
            so.FindProperty("rootPanel").objectReferenceValue = overlay;
            so.FindProperty("mapRect").objectReferenceValue = mapRt;
            so.FindProperty("playerArrow").objectReferenceValue = arrowRt;
            so.FindProperty("markerContainer").objectReferenceValue = markerContainer.transform;
            so.FindProperty("coordsText").objectReferenceValue = coords;
            so.FindProperty("discoveredCountText").objectReferenceValue = discCount;
            so.FindProperty("activeMissionText").objectReferenceValue = missionBox;
            so.FindProperty("closeButton").objectReferenceValue = closeBtn;
            so.FindProperty("playerTransform").objectReferenceValue = playerTr;
            SetArray(so.FindProperty("allZones"), allZones);
            so.FindProperty("whiteSprite").objectReferenceValue = whiteSprite;
            so.ApplyModifiedPropertiesWithoutUndo();
            return mapUi;
        }

        private static InventoryUI BuildInventoryOverlay(
            Transform canvasTr,
            Font font,
            Sprite whiteSprite,
            PlayerInventory playerInv,
            PlayerSurvivalSystem survival)
        {
            GameObject overlay = MakePanel("Inventory_Overlay", canvasTr, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.02f, 0.03f, 0.04f, 0.86f), whiteSprite, blockRaycasts: true);
            Stretch(overlay.GetComponent<RectTransform>());
            InventoryUI invUi = overlay.AddComponent<InventoryUI>();

            GameObject frame = MakePanel("Inventory_Frame", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1180f, 700f), new Color(0.06f, 0.08f, 0.11f, 0.98f), whiteSprite, blockRaycasts: true);
            frame.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);

            Text title = MakeText("Title", frame.transform, font, "EXPEDITION INVENTORY & FIELD JOURNAL", 22, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.95f, 0.76f, 0.24f, 1f));
            RectTransform tr = title.rectTransform;
            tr.anchorMin = new Vector2(0f, 1f); tr.anchorMax = new Vector2(1f, 1f);
            tr.pivot = new Vector2(0f, 1f); tr.anchoredPosition = new Vector2(24f, -14f); tr.sizeDelta = new Vector2(-260f, 38f);

            Button closeBtn = MakeButton("Btn_CloseInv", frame.transform, font, whiteSprite,
                new Vector2(465f, -14f), new Vector2(210f, 36f), "CLOSE [I / TAB / ESC]", new Color(0.20f, 0.23f, 0.28f, 1f));

            // Left Column (520x610)
            GameObject left = MakePanel("Left_GearColumn", frame.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -66f), new Vector2(520f, 610f), new Color(0.08f, 0.10f, 0.14f, 0.95f), whiteSprite);
            left.GetComponent<RectTransform>().pivot = new Vector2(0f, 1f);

            Text gearHeader = MakeText("GearHdr", left.transform, font, "KEY EXPEDITION GEAR", 14, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.95f, 0.76f, 0.24f, 1f));
            RectTransform gh = gearHeader.rectTransform;
            gh.anchorMin = new Vector2(0f, 1f); gh.anchorMax = new Vector2(1f, 1f);
            gh.pivot = new Vector2(0f, 1f); gh.anchoredPosition = new Vector2(16f, -12f); gh.sizeDelta = new Vector2(-32f, 24f);

            Text gearList = MakeText("GearList", left.transform, font, "", 13, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.86f, 0.90f, 0.94f, 1f));
            RectTransform gl = gearList.rectTransform;
            gl.anchorMin = new Vector2(0f, 1f); gl.anchorMax = new Vector2(1f, 1f);
            gl.pivot = new Vector2(0f, 1f); gl.anchoredPosition = new Vector2(16f, -42f); gl.sizeDelta = new Vector2(-32f, 175f);

            Button knifeBtn = MakeButton("Btn_EquipKnife", left.transform, font, whiteSprite, new Vector2(-164f, -225f), new Vector2(152f, 36f), "[1] KNIFE", new Color(0.14f, 0.18f, 0.22f, 1f));
            Button pistolBtn = MakeButton("Btn_EquipPistol", left.transform, font, whiteSprite, new Vector2(0f, -225f), new Vector2(152f, 36f), "[2] PISTOL", new Color(0.14f, 0.18f, 0.22f, 1f));
            Button rifleBtn = MakeButton("Btn_EquipRifle", left.transform, font, whiteSprite, new Vector2(164f, -225f), new Vector2(152f, 36f), "[3] RIFLE", new Color(0.14f, 0.18f, 0.22f, 1f));

            Text partsHdr = MakeText("PartsHdr", left.transform, font, "TOWER & OUTPOST REPAIR PARTS", 14, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.95f, 0.76f, 0.24f, 1f));
            RectTransform ph = partsHdr.rectTransform;
            ph.anchorMin = new Vector2(0f, 1f); ph.anchorMax = new Vector2(1f, 1f);
            ph.pivot = new Vector2(0f, 1f); ph.anchoredPosition = new Vector2(16f, -280f); ph.sizeDelta = new Vector2(-32f, 24f);

            Text circTxt = MakeText("CircuitsTxt", left.transform, font, "CIRCUITS: 0 / 10", 13, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
            RectTransform ctr = circTxt.rectTransform;
            ctr.anchorMin = new Vector2(0f, 1f); ctr.anchorMax = new Vector2(1f, 1f);
            ctr.pivot = new Vector2(0f, 1f); ctr.anchoredPosition = new Vector2(16f, -310f); ctr.sizeDelta = new Vector2(-32f, 22f);
            Image circFill = MakeProgressBar("CircuitsBar", left.transform, whiteSprite, -336f, new Color(0.24f, 0.78f, 0.45f, 1f));

            Text battTxt = MakeText("BatteriesTxt", left.transform, font, "BATTERIES: 0 / 4", 13, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
            RectTransform btr = battTxt.rectTransform;
            btr.anchorMin = new Vector2(0f, 1f); btr.anchorMax = new Vector2(1f, 1f);
            btr.pivot = new Vector2(0f, 1f); btr.anchoredPosition = new Vector2(16f, -366f); btr.sizeDelta = new Vector2(-32f, 22f);
            Image battFill = MakeProgressBar("BatteriesBar", left.transform, whiteSprite, -392f, new Color(0.88f, 0.62f, 0.14f, 1f));

            Text supHdr = MakeText("SuppliesHdr", left.transform, font, "SUPPLIES & AMMUNITION", 14, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.95f, 0.76f, 0.24f, 1f));
            RectTransform sh = supHdr.rectTransform;
            sh.anchorMin = new Vector2(0f, 1f); sh.anchorMax = new Vector2(1f, 1f);
            sh.pivot = new Vector2(0f, 1f); sh.anchoredPosition = new Vector2(16f, -432f); sh.sizeDelta = new Vector2(-32f, 24f);

            Text foodTxt = MakeText("FoodTxt", left.transform, font, "Canned Rations: 0", 13, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
            RectTransform ftr = foodTxt.rectTransform;
            ftr.anchorMin = new Vector2(0f, 1f); ftr.anchorMax = new Vector2(1f, 1f);
            ftr.pivot = new Vector2(0f, 1f); ftr.anchoredPosition = new Vector2(16f, -456f); ftr.sizeDelta = new Vector2(-210f, 26f);
            Button eatBtn = MakeButton("Btn_EatFood", left.transform, font, whiteSprite, new Vector2(162f, -455f), new Vector2(148f, 28f), "EAT (+35)", new Color(0.22f, 0.52f, 0.28f, 1f));

            Text cocoTxt = MakeText("CoconutTxt", left.transform, font, "Fresh Coconuts: 0", 13, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
            RectTransform cr2 = cocoTxt.rectTransform;
            cr2.anchorMin = new Vector2(0f, 1f); cr2.anchorMax = new Vector2(1f, 1f);
            cr2.pivot = new Vector2(0f, 1f); cr2.anchoredPosition = new Vector2(16f, -488f); cr2.sizeDelta = new Vector2(-210f, 26f);
            Button eatCocoBtn = MakeButton("Btn_EatCoconut", left.transform, font, whiteSprite, new Vector2(162f, -487f), new Vector2(148f, 28f), "EAT (+18)", new Color(0.22f, 0.52f, 0.28f, 1f));

            Text meatTxt = MakeText("MeatTxt", left.transform, font, "Wild Game Meat: 0", 13, FontStyle.Bold, TextAnchor.MiddleLeft, Color.white);
            RectTransform mr2 = meatTxt.rectTransform;
            mr2.anchorMin = new Vector2(0f, 1f); mr2.anchorMax = new Vector2(1f, 1f);
            mr2.pivot = new Vector2(0f, 1f); mr2.anchoredPosition = new Vector2(16f, -520f); mr2.sizeDelta = new Vector2(-210f, 26f);
            Button eatMeatBtn = MakeButton("Btn_EatMeat", left.transform, font, whiteSprite, new Vector2(162f, -519f), new Vector2(148f, 28f), "EAT (+30)", new Color(0.22f, 0.52f, 0.28f, 1f));

            Text pAmmoTxt = MakeText("PistolAmmoTxt", left.transform, font, "9mm Ammo: 0", 13, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(0.84f, 0.88f, 0.92f, 1f));
            RectTransform par = pAmmoTxt.rectTransform;
            par.anchorMin = new Vector2(0f, 1f); par.anchorMax = new Vector2(1f, 1f);
            par.pivot = new Vector2(0f, 1f); par.anchoredPosition = new Vector2(16f, -554f); par.sizeDelta = new Vector2(-260f, 22f);

            Text rAmmoTxt = MakeText("RifleAmmoTxt", left.transform, font, ".308 Ammo: 0", 13, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(0.84f, 0.88f, 0.92f, 1f));
            RectTransform rar = rAmmoTxt.rectTransform;
            rar.anchorMin = new Vector2(0f, 1f); rar.anchorMax = new Vector2(1f, 1f);
            rar.pivot = new Vector2(0f, 1f); rar.anchoredPosition = new Vector2(260f, -554f); rar.sizeDelta = new Vector2(-276f, 22f);

            // Right Column: Lore Notes & Clues Reader (596x610)
            GameObject right = MakePanel("Right_JournalColumn", frame.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-24f, -66f), new Vector2(596f, 610f), new Color(0.08f, 0.10f, 0.14f, 0.95f), whiteSprite);
            right.GetComponent<RectTransform>().pivot = new Vector2(1f, 1f);

            Text jHdr = MakeText("JournalHdr", right.transform, font, "COLLECTED LORE NOTES & CLUES", 14, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.95f, 0.76f, 0.24f, 1f));
            RectTransform jhr = jHdr.rectTransform;
            jhr.anchorMin = new Vector2(0f, 1f); jhr.anchorMax = new Vector2(1f, 1f);
            jhr.pivot = new Vector2(0f, 1f); jhr.anchoredPosition = new Vector2(16f, -12f); jhr.sizeDelta = new Vector2(-32f, 24f);

            GameObject listPanel = MakePanel("NoteList_Container", right.transform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(16f, -44f), new Vector2(-32f, 210f), new Color(0.05f, 0.06f, 0.08f, 0.92f), whiteSprite);
            listPanel.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            VerticalLayoutGroup vlg = listPanel.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childForceExpandWidth = true;
            vlg.childControlHeight = false;

            GameObject readerPanel = MakePanel("NoteReader_Panel", right.transform, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, 16f), new Vector2(-32f, 324f), new Color(0.05f, 0.06f, 0.08f, 0.94f), whiteSprite);
            readerPanel.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);

            Text selTitle = MakeText("SelectedNoteTitle", readerPanel.transform, font, "FIELD JOURNAL EMPTY", 16, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.95f, 0.76f, 0.24f, 1f));
            RectTransform str = selTitle.rectTransform;
            str.anchorMin = new Vector2(0f, 1f); str.anchorMax = new Vector2(1f, 1f);
            str.pivot = new Vector2(0f, 1f); str.anchoredPosition = new Vector2(14f, -10f); str.sizeDelta = new Vector2(-28f, 28f);

            Text selBody = MakeText("SelectedNoteBody", readerPanel.transform, font, "", 13, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.88f, 0.91f, 0.94f, 1f));
            RectTransform sbr = selBody.rectTransform;
            sbr.anchorMin = Vector2.zero; sbr.anchorMax = Vector2.one;
            sbr.offsetMin = new Vector2(14f, 12f); sbr.offsetMax = new Vector2(-14f, -46f);

            overlay.SetActive(false);

            SerializedObject so = new SerializedObject(invUi);
            so.FindProperty("rootPanel").objectReferenceValue = overlay;
            so.FindProperty("playerInventory").objectReferenceValue = playerInv;
            so.FindProperty("survivalSystem").objectReferenceValue = survival;
            so.FindProperty("gearListText").objectReferenceValue = gearList;
            so.FindProperty("equipKnifeButton").objectReferenceValue = knifeBtn;
            so.FindProperty("equipPistolButton").objectReferenceValue = pistolBtn;
            so.FindProperty("equipRifleButton").objectReferenceValue = rifleBtn;
            so.FindProperty("repairCircuitsText").objectReferenceValue = circTxt;
            so.FindProperty("repairBatteriesText").objectReferenceValue = battTxt;
            so.FindProperty("repairCircuitsFill").objectReferenceValue = circFill;
            so.FindProperty("repairBatteriesFill").objectReferenceValue = battFill;
            so.FindProperty("foodCountText").objectReferenceValue = foodTxt;
            so.FindProperty("coconutCountText").objectReferenceValue = cocoTxt;
            so.FindProperty("meatCountText").objectReferenceValue = meatTxt;
            so.FindProperty("pistolAmmoText").objectReferenceValue = pAmmoTxt;
            so.FindProperty("rifleAmmoText").objectReferenceValue = rAmmoTxt;
            so.FindProperty("eatFoodButton").objectReferenceValue = eatBtn;
            so.FindProperty("eatCoconutButton").objectReferenceValue = eatCocoBtn;
            so.FindProperty("eatMeatButton").objectReferenceValue = eatMeatBtn;
            so.FindProperty("noteListContainer").objectReferenceValue = listPanel.transform;
            so.FindProperty("selectedNoteTitleText").objectReferenceValue = selTitle;
            so.FindProperty("selectedNoteBodyText").objectReferenceValue = selBody;
            so.FindProperty("closeButton").objectReferenceValue = closeBtn;
            so.FindProperty("whiteSprite").objectReferenceValue = whiteSprite;
            so.ApplyModifiedPropertiesWithoutUndo();
            return invUi;
        }

        private static void BuildEndScreenOverlay(
            Transform canvasTr,
            Font font,
            Sprite whiteSprite,
            out GameObject overlay,
            out Text statsTxt,
            out Button continueBtn,
            out Button restartBtn)
        {
            overlay = MakePanel("EndScreen_Overlay", canvasTr, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.01f, 0.02f, 0.03f, 0.90f), whiteSprite, blockRaycasts: true);
            Stretch(overlay.GetComponent<RectTransform>());

            GameObject card = MakePanel("EndScreen_Card", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(680f, 430f), new Color(0.06f, 0.08f, 0.11f, 0.98f), whiteSprite, blockRaycasts: true);
            card.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);

            Text title = MakeText("Title", card.transform, font, "LAST SIGNAL \u2014 RESCUE SIGNAL TRANSMITTED", 24, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.32f, 0.96f, 0.52f, 1f));
            RectTransform tr = title.rectTransform;
            tr.anchorMin = new Vector2(0f, 1f); tr.anchorMax = new Vector2(1f, 1f);
            tr.pivot = new Vector2(0.5f, 1f); tr.anchoredPosition = new Vector2(0f, -26f); tr.sizeDelta = new Vector2(-32f, 42f);

            statsTxt = MakeText("StatsText", card.transform, font, "", 16, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.90f, 0.93f, 0.96f, 1f));
            RectTransform sr = statsTxt.rectTransform;
            sr.anchorMin = new Vector2(0f, 1f); sr.anchorMax = new Vector2(1f, 1f);
            sr.pivot = new Vector2(0.5f, 1f); sr.anchoredPosition = new Vector2(0f, -92f); sr.sizeDelta = new Vector2(-48f, 210f);

            continueBtn = MakeButton("Btn_ContinueExploring", card.transform, font, whiteSprite,
                new Vector2(-148f, -342f), new Vector2(264f, 46f), "CONTINUE EXPLORING", new Color(0.18f, 0.44f, 0.28f, 1f));
            restartBtn = MakeButton("Btn_RestartMission", card.transform, font, whiteSprite,
                new Vector2(148f, -342f), new Vector2(264f, 46f), "RESTART", new Color(0.34f, 0.22f, 0.16f, 1f));

            overlay.SetActive(false);
        }

        // ======================================================================
        // 7. MISSION MANAGER
        // ======================================================================
        private static MissionManager BuildMissionManager(
            PlayerInventory playerInv,
            PlayerSurvivalSystem survival,
            SurvivalHUD hud,
            IslandMapUI mapUi,
            DiscoveryZone[] allZones)
        {
            GameObject old = GameObject.Find("World_MissionSystem");
            if (old != null) Object.DestroyImmediate(old);

            GameObject go = new GameObject("World_MissionSystem");
            MissionManager mgr = go.AddComponent<MissionManager>();
            RadiationZone radZone = GameObject.Find("Outpost09_Compound/PF_Outpost_NuclearLab_Complex/NuclearLab_RadiationZone")?.GetComponent<RadiationZone>();

            SerializedObject so = new SerializedObject(mgr);
            so.FindProperty("playerInventory").objectReferenceValue = playerInv;
            so.FindProperty("survivalSystem").objectReferenceValue = survival;
            so.FindProperty("survivalHUD").objectReferenceValue = hud;
            so.FindProperty("islandMapUI").objectReferenceValue = mapUi;
            so.FindProperty("nuclearLabRadiation").objectReferenceValue = radZone;
            SetArray(so.FindProperty("allDiscoveryZones"), allZones);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(go);
            return mgr;
        }

        // ======================================================================
        // 8. AUTOMATED VERIFICATION SUITE (PHASE 6)
        // ======================================================================
        private static bool VerifyPhase6(
            GameObject playerGo,
            PlayerInventory playerInv,
            SurvivalHUD hud,
            KeypadUI keypadUi,
            IslandMapUI mapUi,
            InventoryUI invUi,
            MissionManager missionMgr,
            DiscoveryZone[] allZones)
        {
            Debug.Log("=== [LAST SIGNAL] Phase 6 Inventory, Pickups, Puzzles & 7-Mission Audit ===");
            int fails = 0;

            WorldPickup[] pickups = Object.FindObjectsByType<WorldPickup>();
            int totalCircuits = 0;
            int totalBatteries = 0;
            var foundItems = new HashSet<ItemId>();

            foreach (WorldPickup wp in pickups)
            {
                totalCircuits += wp.GetItemCount(ItemId.CircuitComponent);
                totalBatteries += wp.GetItemCount(ItemId.IndustrialBattery);
                if (wp.Items != null)
                {
                    foreach (ItemGrant g in wp.Items) foundItems.Add(g.itemId);
                }
                if (wp.GetComponent<Collider>() == null || !wp.GetComponent<Collider>().isTrigger)
                {
                    Debug.LogError($"[FAIL] WorldPickup '{wp.PickupId}' missing trigger collider!");
                    fails++;
                }
                if (wp.GetComponentInChildren<MeshCollider>(true) != null)
                {
                    Debug.LogError($"[FAIL] WorldPickup '{wp.PickupId}' contains forbidden MeshCollider!");
                    fails++;
                }
            }

            if (totalCircuits == 12)
                Debug.Log($"[PASS] Exact Circuit Component Balance: Total Circuits Placed == {totalCircuits} (2 Bldg2 + 10 Tower).");
            else
            {
                Debug.LogError($"[FAIL] Expected Total Circuits Placed == 12, found {totalCircuits}!");
                fails++;
            }

            if (totalBatteries == 4)
                Debug.Log($"[PASS] Exact Industrial Battery Balance: Total Batteries Placed == {totalBatteries}.");
            else
            {
                Debug.LogError($"[FAIL] Expected Total Batteries Placed == 4, found {totalBatteries}!");
                fails++;
            }

            ItemId[] requiredItems =
            {
                ItemId.Backpack, ItemId.SurvivalKnife, ItemId.Torch, ItemId.BrokenSatPhone,
                ItemId.Pistol9mm, ItemId.HuntingRifle, ItemId.HazmatSuit, ItemId.GasMask,
                ItemId.CannedFood, ItemId.Coconut, ItemId.PistolAmmo, ItemId.RifleAmmo,
                ItemId.Note_OutpostPinClue, ItemId.Doc_LabRadiation, ItemId.Map_CoastalShipRoute
            };
            foreach (ItemId req in requiredItems)
            {
                if (!foundItems.Contains(req))
                {
                    Debug.LogError($"[FAIL] Missing world pickup for ItemId.{req}!");
                    fails++;
                }
            }

            CrewClueInteractable[] crewClues = Object.FindObjectsByType<CrewClueInteractable>();
            if (crewClues.Length == 4) Debug.Log("[PASS] All 4 Aegis-4 Crew Clue markers (PIN 4295) verified.");
            else { Debug.LogError($"[FAIL] Expected 4 CrewClueInteractables, found {crewClues.Length}!"); fails++; }

            EncounterZoneHook[] hooks = Object.FindObjectsByType<EncounterZoneHook>();
            if (hooks.Length == 5) Debug.Log("[PASS] All 5 Phase 7 EncounterZoneHook arenas verified.");
            else { Debug.LogError($"[FAIL] Expected 5 EncounterZoneHooks, found {hooks.Length}!"); fails++; }

            // Check LockedInteractables & zero null serialized refs
            LockedInteractable[] locks = Object.FindObjectsByType<LockedInteractable>();
            int nullRefCount = 0;
            nullRefCount += CheckObjectRefs(missionMgr);
            nullRefCount += CheckObjectRefs(hud);
            nullRefCount += CheckObjectRefs(keypadUi);
            nullRefCount += CheckObjectRefs(mapUi);
            nullRefCount += CheckObjectRefs(invUi);
            foreach (LockedInteractable li in locks)
            {
                if (li.Mode == LockMode.PinKeypad && FindPropNull(li, "targetAnimated")) nullRefCount++;
                if (li.Mode == LockMode.PowerAndPinDoor && (FindPropNull(li, "requiredPrerequisite") || FindPropNull(li, "targetAnimated"))) nullRefCount++;
                if (li.Mode == LockMode.SignalTowerRepair && (FindPropNull(li, "targetAnimated") || FindPropNull(li, "secondaryAnimated") || FindPropNull(li, "statusLightRenderer"))) nullRefCount++;
                if (li.Mode == LockMode.EmergencyVentOverride && FindPropNull(li, "targetRadiationZone")) nullRefCount++;
                if (li.Mode == LockMode.RevealLockerOnOpen && FindPropNull(li, "targetAnimated")) nullRefCount++;
            }

            if (nullRefCount == 0 && locks.Length >= 10)
                Debug.Log($"[PASS] Verified {locks.Length} LockedInteractables + UI/Mission components with 0 missing references.");
            else
            {
                Debug.LogError($"[FAIL] LockedInteractables={locks.Length}, missing serialized refs={nullRefCount}");
                fails++;
            }

            if (allZones.Length == 23) Debug.Log("[PASS] Connected all 23 DiscoveryZones to IslandMapUI & MissionManager.");
            else { Debug.LogError($"[FAIL] Expected 23 DiscoveryZones, found {allZones.Length}!"); fails++; }

            // Check zero pink/error shaders across scene
            int badShaders = 0;
            foreach (Renderer r in Object.FindObjectsByType<Renderer>())
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || m.shader.name.Contains("Error")) badShaders++;
                }
            }
            if (badShaders == 0) Debug.Log("[PASS] Zero pink/error shaders across entire Phase 6 scene.");
            else { Debug.LogError($"[FAIL] Found {badShaders} pink/error material(s)!"); fails++; }

            if (fails == 0)
            {
                Debug.Log("[LAST SIGNAL] ALL PHASE 6 VERIFICATIONS PASSED.");
                return true;
            }
            return false;
        }

        private static readonly HashSet<string> OptionalLaterPhaseHudFields = new HashSet<string>
        {
            "bossBarGroup", "bossNameText", "bossHealthFill", "bossHealthValueText",
            "damageVignetteGroup", "deathOverlay", "deathSubtitleText",
            "checkpointRespawnButton", "landingRespawnButton",
            "fieldHintGroup", "fieldHintText",
            "prologueUI", "pauseMasterVolumeSlider", "pauseMasterVolumeValueText",
            "pauseSfxVolumeSlider", "pauseSfxVolumeValueText",
            "pauseMainMenuButton", "endMainMenuButton"
        };

        private static int CheckObjectRefs(Object obj)
        {
            if (obj == null) return 1;
            int missing = 0;
            SerializedObject so = new SerializedObject(obj);
            SerializedProperty it = so.GetIterator();
            bool enterChildren = true;
            while (it.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == null)
                {
                    if (obj is SurvivalHUD && OptionalLaterPhaseHudFields.Contains(it.name)) continue;
                    Debug.LogError($"[FAIL] Null serialized field '{it.name}' on '{obj.name}' ({obj.GetType().Name})!");
                    missing++;
                }
            }
            return missing;
        }

        private static bool FindPropNull(Object obj, string propName)
        {
            SerializedObject so = new SerializedObject(obj);
            SerializedProperty p = so.FindProperty(propName);
            bool isNull = p == null || p.objectReferenceValue == null;
            if (isNull) Debug.LogError($"[FAIL] Null property '{propName}' on LockedInteractable '{obj.name}'!");
            return isNull;
        }

        // ======================================================================
        // HELPERS
        // ======================================================================
        private static Vector3 BlenderToWorld(Transform root, float bx, float by, float bz)
        {
            return root.TransformPoint(new Vector3(-bx, bz, -by));
        }

        private static Vector3 GetBoundsTopCenter(Transform target, Vector3 fallback)
        {
            if (target == null) return fallback;
            Renderer r = target.GetComponentInChildren<Renderer>(true);
            if (r == null) return target.position;
            Bounds b = r.bounds;
            return new Vector3(b.center.x, b.max.y + 0.01f, b.center.z);
        }

        private static Vector3 GetBoundsBottomCenter(Transform target, Vector3 fallback)
        {
            if (target == null) return fallback;
            Renderer r = target.GetComponentInChildren<Renderer>(true);
            if (r == null) return target.position;
            Bounds b = r.bounds;
            return new Vector3(b.center.x, b.min.y + 0.02f, b.center.z);
        }

        private static GameObject FindChildRecursive(Transform parent, string name)
        {
            if (parent.name == name) return parent.gameObject;
            for (int i = 0; i < parent.childCount; i++)
            {
                GameObject found = FindChildRecursive(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        private static T EnsureComponent<T>(GameObject go) where T : Component
        {
            T c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        private static void EnsureTriggerOrBoxCollider(GameObject go)
        {
            if (go.GetComponent<Collider>() != null) return;
            BoxCollider bc = go.AddComponent<BoxCollider>();
            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                bc.center = mf.sharedMesh.bounds.center;
                bc.size = mf.sharedMesh.bounds.size + new Vector3(0.15f, 0.15f, 0.15f);
            }
            else
            {
                bc.size = Vector3.one;
            }
        }

        private static void SetArray(SerializedProperty prop, Object[] objs)
        {
            prop.arraySize = objs != null ? objs.Length : 0;
            for (int i = 0; i < prop.arraySize; i++)
            {
                prop.GetArrayElementAtIndex(i).objectReferenceValue = objs[i];
            }
        }

        private static GameObject MakePanel(
            string name,
            Transform parent,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pos,
            Vector2 size,
            Color col,
            Sprite sprite,
            bool blockRaycasts = false)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            Image img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.color = col;
            img.raycastTarget = blockRaycasts;
            return go;
        }

        private static Text MakeText(string name, Transform parent, Font font, string text, int size, FontStyle style, TextAnchor align, Color col)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            Text t = go.AddComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = align;
            t.color = col;
            t.raycastTarget = false;
            return t;
        }

        private static Button MakeButton(string name, Transform parent, Font font, Sprite whiteSprite, Vector2 pos, Vector2 size, string label, Color bgCol)
        {
            GameObject go = MakePanel(name, parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), pos, size, bgCol, whiteSprite, blockRaycasts: true);
            go.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            Text t = MakeText("Text", go.transform, font, label, 13, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            Stretch(t.rectTransform);
            return btn;
        }

        private static Image MakeProgressBar(string name, Transform parent, Sprite whiteSprite, float yPos, Color fillCol)
        {
            GameObject bg = MakePanel(name, parent, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, yPos), new Vector2(-32f, 14f), new Color(0.14f, 0.17f, 0.21f, 1f), whiteSprite);
            bg.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);

            GameObject fill = MakePanel("Fill", bg.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, fillCol, whiteSprite);
            Stretch(fill.GetComponent<RectTransform>());
            Image img = fill.GetComponent<Image>();
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillAmount = 0f;
            return img;
        }

        private static void Stretch(RectTransform rt, float padX = 0f, float padY = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
