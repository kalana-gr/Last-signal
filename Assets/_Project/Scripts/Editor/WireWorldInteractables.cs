using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.Interaction;
using LastSignal.Inventory;
using LastSignal.Player;
using LastSignal.UI;
using LastSignal.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LastSignal.Editor
{
    public static class WireWorldInteractables
    {
        [Header("Player Rig")]
        public const string FlashlightFbxPath = "Assets/_Project/Models/Props/Tool_Flashlight.fbx";
        public const string KnifeFbxPath = "Assets/_Project/Models/Props/Weapon_SurvivalKnife.fbx";
        public const string PistolFbxPath = "Assets/_Project/Models/Props/Weapon_Pistol9mm.fbx";
        public const string RifleFbxPath = "Assets/_Project/Models/Props/Weapon_HuntingRifle.fbx";

        private const string PlayerPrefabsDir = "Assets/_Project/Prefabs/Player";
        private const string PlayerPrefabPath = PlayerPrefabsDir + "/PF_Player_Chris.prefab";

        [MenuItem("LAST SIGNAL/Wire Player & World Interactables")]
        public static void WireAll()
        {
            // 1. Ensure Chris Rig, 13 Retargeted Mixamo Clips, and AC_Chris.controller are built & valid
            if (!SetupChrisCharacter.SetupRigAndAnimator(out Avatar chrisAvatar, out RuntimeAnimatorController chrisController, out float chrisScale))
            {
                Debug.LogError("[LAST SIGNAL] Aborting Phase 5 wiring because Chris rig/animator setup failed.");
                return;
            }

            Terrain terrain = GameObject.Find("KoraAtoll_Terrain")?.GetComponent<Terrain>();
            if (terrain == null)
            {
                Debug.LogError("[LAST SIGNAL] KoraAtoll_Terrain not found in scene!");
                return;
            }

            // 2. Build PF_Player_Chris.prefab & Spawn at Parachute Landing Clearing (600, 18.1, 170)
            GameObject pfChris = BuildPlayerPrefab(chrisAvatar, chrisController, chrisScale);
            SpawnPlayerAndCamera(terrain, pfChris, out ChrisThirdPersonController playerCtrl, out PlayerSurvivalSystem survival, out PlayerInteractor interactor, out ThirdPersonCameraRig camRig);

            // 3. Wire RadiationZone & All World Interactables (Doors, Lockers, Vents, Tower, Plaque)
            RadiationZone radZone = WireNuclearLabRadiationZone();
            int interactableCount = WireInteractablesInScene(radZone);

            // 4. Build & Wire Dark Minimalist SurvivalHUD + EventSystem
            SurvivalHUD hud = BuildSurvivalHUD(playerCtrl, survival, interactor, camRig);

            // 5. Verify Everything
            VerifyPhase5(pfChris, playerCtrl, survival, interactor, camRig, hud, radZone, interactableCount);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[LAST SIGNAL] Phase 5 player rig, controller, survival HUD, radiation zone, and world interactables wired and saved.");
        }

        // ======================================================================
        // 1. PLAYER PREFAB & SPAWN
        // ======================================================================
        private static GameObject BuildPlayerPrefab(Avatar chrisAvatar, RuntimeAnimatorController ac, float normalizedScale)
        {
            EnsureFolder(PlayerPrefabsDir);

            GameObject root = new GameObject("PF_Player_Chris");
            root.tag = "Player";

            CharacterController cc = root.AddComponent<CharacterController>();
            cc.height = 1.80f;
            cc.radius = 0.32f;
            cc.center = new Vector3(0f, 0.90f, 0f);
            cc.stepOffset = 0.45f;
            cc.slopeLimit = 45f;

            ChrisThirdPersonController ctrl = root.AddComponent<ChrisThirdPersonController>();
            PlayerSurvivalSystem surv = root.AddComponent<PlayerSurvivalSystem>();
            surv.ApplyBalancedRates();
            PlayerInventory inv = root.AddComponent<PlayerInventory>();
            PlayerHuntingController hunting = root.AddComponent<PlayerHuntingController>();
            PlayerInteractor interactor = root.AddComponent<PlayerInteractor>();

            var matMap = WireWildlifeAndHunting.EnsureToolPropAndWildlifeMaterials();
            if (matMap.TryGetValue("Mat_Prop_VolcanicStone", out Material stoneMat))
            {
                hunting.SetStoneMaterial(stoneMat);
            }

            // Child Visual Rig scaled cleanly to exact 1.80m
            GameObject baseFbx = AssetDatabase.LoadAssetAtPath<GameObject>(SetupChrisCharacter.ChrisBaseFbxPath);
            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(baseFbx, root.transform);
            model.name = "Chris_Model";
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one * normalizedScale;

            // Ground feet cleanly at localY = 0
            Bounds mb = CalculateRendererBounds(model);
            float footOffsetY = -mb.min.y;
            model.transform.localPosition = new Vector3(0f, footOffsetY, 0f);

            Animator anim = model.GetComponent<Animator>();
            if (anim == null) anim = model.AddComponent<Animator>();
            anim.avatar = chrisAvatar;
            anim.runtimeAnimatorController = ac;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            PrefabUtility.RecordPrefabInstancePropertyModifications(anim);
            EditorUtility.SetDirty(anim);

            // Camera Target (upper chest / shoulder height)
            GameObject camTarget = new GameObject("CameraTarget");
            camTarget.transform.SetParent(root.transform, false);
            camTarget.transform.localPosition = new Vector3(0f, 1.55f, 0f);

            // Mount Tool_Flashlight in LeftHand & Torch_Light at lens barrel tip
            Transform leftHand = FindChildRecursive(model.transform, "mixamorig:LeftHand")?.transform ?? model.transform;
            GameObject flashParent = new GameObject("LeftHand_FlashlightMount");
            flashParent.transform.SetParent(leftHand, false);
            flashParent.transform.localPosition = new Vector3(0.01f, 0.045f, 0.015f);
            flashParent.transform.localRotation = Quaternion.identity;
            flashParent.transform.localScale = Vector3.one / Mathf.Max(0.01f, normalizedScale);

            GameObject flashFbx = AssetDatabase.LoadAssetAtPath<GameObject>(FlashlightFbxPath);
            GameObject flashlightGo = flashFbx != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(flashFbx, flashParent.transform)
                : GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            flashlightGo.name = "Tool_Flashlight";
            flashlightGo.transform.localPosition = Vector3.zero;
            flashlightGo.transform.localRotation = Quaternion.identity;
            foreach (Collider col in flashlightGo.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);

            Renderer lensRenderer = FindChildRecursive(flashlightGo.transform, "Flashlight_Lens")?.GetComponent<Renderer>();
            Transform lensTip = FindChildRecursive(flashlightGo.transform, "Torch_LensTip")?.transform ?? flashlightGo.transform;

            GameObject torchGo = new GameObject("Torch_Light");
            torchGo.transform.SetParent(lensTip, false);
            torchGo.transform.localPosition = lensTip == flashlightGo.transform ? new Vector3(0f, 0f, 0.16f) : Vector3.zero;
            torchGo.transform.localRotation = Quaternion.identity;

            Light torch = torchGo.AddComponent<Light>();
            torch.type = LightType.Spot;
            torch.color = new Color(1.0f, 0.949f, 0.847f); // #FFF2D8 warm white
            torch.range = 34f;
            torch.spotAngle = 52f;
            torch.innerSpotAngle = 28f;
            torch.intensity = 5.4f;
            torch.shadows = LightShadows.Soft;
            torch.enabled = false;

            UniversalAdditionalLightData uld = torchGo.GetComponent<UniversalAdditionalLightData>();
            if (uld == null) uld = torchGo.AddComponent<UniversalAdditionalLightData>();
            SerializedObject uldSo = new SerializedObject(uld);
            SerializedProperty tier = uldSo.FindProperty("m_AdditionalLightsShadowResolutionTier");
            if (tier != null)
            {
                tier.intValue = 0; // Low (256px) -> keeps total atlas well under 64 slots
                uldSo.ApplyModifiedPropertiesWithoutUndo();
            }

            flashlightGo.SetActive(false);

            // Mount Weapon_SurvivalKnife, Weapon_Pistol9mm, and Weapon_HuntingRifle in RightHand
            Transform rightHand = FindChildRecursive(model.transform, "mixamorig:RightHand")?.transform ?? model.transform;
            GameObject knifeGo = MountRightHandWeapon(rightHand, "RightHand_KnifeMount", "Weapon_SurvivalKnife", KnifeFbxPath,
                new Vector3(-0.01f, 0.045f, 0.01f), Quaternion.Euler(0f, 90f, 90f), normalizedScale, out _);
            GameObject pistolGo = MountRightHandWeapon(rightHand, "RightHand_PistolMount", "Weapon_Pistol9mm", PistolFbxPath,
                new Vector3(-0.014f, 0.055f, 0.015f), Quaternion.Euler(0f, 90f, 90f), normalizedScale, out Transform pistolMuzzle);
            GameObject rifleGo = MountRightHandWeapon(rightHand, "RightHand_RifleMount", "Weapon_HuntingRifle", RifleFbxPath,
                new Vector3(-0.018f, 0.060f, 0.012f), Quaternion.Euler(0f, 90f, 90f), normalizedScale, out Transform rifleMuzzle);

            ChrisHandIKAndProps handProps = model.AddComponent<ChrisHandIKAndProps>();
            handProps.WireReferences(ctrl, inv, null, flashlightGo, lensRenderer, torch, knifeGo);
            handProps.WireFirearms(pistolGo, pistolMuzzle, rifleGo, rifleMuzzle);

            ctrl.WireReferences(anim, null, interactor, torch);

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(PlayerPrefabPath, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        }

        private static GameObject MountRightHandWeapon(
            Transform rightHand,
            string mountName,
            string weaponName,
            string fbxPath,
            Vector3 localPos,
            Quaternion localRot,
            float normalizedScale,
            out Transform muzzle)
        {
            GameObject mount = new GameObject(mountName);
            mount.transform.SetParent(rightHand, false);
            mount.transform.localPosition = localPos;
            mount.transform.localRotation = localRot;
            mount.transform.localScale = Vector3.one / Mathf.Max(0.01f, normalizedScale);

            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            GameObject weaponGo = fbx != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(fbx, mount.transform)
                : GameObject.CreatePrimitive(PrimitiveType.Cube);
            weaponGo.name = weaponName;
            weaponGo.transform.localPosition = Vector3.zero;
            weaponGo.transform.localRotation = Quaternion.identity;
            foreach (Collider col in weaponGo.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
            muzzle = FindChildRecursive(weaponGo.transform, "MuzzlePoint")?.transform;
            weaponGo.SetActive(false);
            return weaponGo;
        }

        private static void SpawnPlayerAndCamera(
            Terrain terrain,
            GameObject pfChris,
            out ChrisThirdPersonController ctrl,
            out PlayerSurvivalSystem survival,
            out PlayerInteractor interactor,
            out ThirdPersonCameraRig camRig)
        {
            GameObject existing = GameObject.Find("PF_Player_Chris");
            if (existing != null) Object.DestroyImmediate(existing);

            float groundY = terrain.SampleHeight(new Vector3(600f, 0f, 170f)) + terrain.transform.position.y;
            GameObject player = (GameObject)PrefabUtility.InstantiatePrefab(pfChris);
            player.name = "PF_Player_Chris";
            player.transform.position = new Vector3(600f, groundY + 0.08f, 170f);
            player.transform.rotation = Quaternion.Euler(0f, 0f, 0f); // Facing North toward Mountain Overlook

            ctrl = player.GetComponent<ChrisThirdPersonController>();
            survival = player.GetComponent<PlayerSurvivalSystem>();
            interactor = player.GetComponent<PlayerInteractor>();
            Animator anim = player.GetComponentInChildren<Animator>(true);
            Light torch = FindChildRecursive(player.transform, "Torch_Light")?.GetComponent<Light>();
            Transform camTarget = player.transform.Find("CameraTarget");
            PlayerInventory inv = player.GetComponent<PlayerInventory>();
            ChrisHandIKAndProps handProps = player.GetComponentInChildren<ChrisHandIKAndProps>(true);
            GameObject flashGo = FindChildRecursive(player.transform, "Tool_Flashlight");
            Renderer lensRend = FindChildRecursive(player.transform, "Flashlight_Lens")?.GetComponent<Renderer>();
            GameObject knifeGo = FindChildRecursive(player.transform, "Weapon_SurvivalKnife");
            GameObject pistolGo = FindChildRecursive(player.transform, "Weapon_Pistol9mm");
            GameObject rifleGo = FindChildRecursive(player.transform, "Weapon_HuntingRifle");
            Transform pMuzzle = pistolGo != null ? FindChildRecursive(pistolGo.transform, "MuzzlePoint")?.transform : null;
            Transform rMuzzle = rifleGo != null ? FindChildRecursive(rifleGo.transform, "MuzzlePoint")?.transform : null;

            Camera mainCam = Camera.main;
            if (mainCam == null) mainCam = Object.FindAnyObjectByType<Camera>();
            if (mainCam == null)
            {
                GameObject camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                mainCam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
                camGo.AddComponent<UniversalAdditionalCameraData>();
            }
            mainCam.tag = "MainCamera";
            mainCam.farClipPlane = 1800f;

            camRig = mainCam.GetComponent<ThirdPersonCameraRig>();
            if (camRig == null) camRig = mainCam.gameObject.AddComponent<ThirdPersonCameraRig>();
            camRig.AssignTarget(camTarget, player.transform);

            if (handProps != null)
            {
                handProps.WireReferences(ctrl, inv, camRig, flashGo, lensRend, torch, knifeGo);
                handProps.WireFirearms(pistolGo, pMuzzle, rifleGo, rMuzzle);
            }
            ctrl.WireReferences(anim, camRig, interactor, torch);
            EditorUtility.SetDirty(player);
            EditorUtility.SetDirty(camRig);
        }

        // ======================================================================
        // 2. NUCLEAR LAB RADIATION ZONE & WORLD INTERACTABLES
        // ======================================================================
        private static RadiationZone WireNuclearLabRadiationZone()
        {
            GameObject labGo = GameObject.Find("Outpost09_Compound/PF_Outpost_NuclearLab_Complex");
            if (labGo == null)
            {
                Debug.LogError("[FAIL] PF_Outpost_NuclearLab_Complex not found in scene!");
                return null;
            }

            Transform oldZone = labGo.transform.Find("NuclearLab_RadiationZone");
            if (oldZone != null) Object.DestroyImmediate(oldZone.gameObject);

            GameObject zoneGo = new GameObject("NuclearLab_RadiationZone");
            zoneGo.transform.SetParent(labGo.transform, false);
            zoneGo.transform.localPosition = new Vector3(0f, 2.8f, 0f);

            BoxCollider bc = zoneGo.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(41.5f, 5.5f, 31.5f);

            RadiationZone rz = zoneGo.AddComponent<RadiationZone>();

            GameObject radVfxGroup = labGo.transform.Find("RadiationVFX_Group")?.gameObject;
            Volume radVol = radVfxGroup != null ? radVfxGroup.transform.Find("Vol_NuclearLab_Radiation")?.GetComponent<Volume>() : null;

            var greenLights = new List<Light>();
            string[] lightNames = { "Light_Lab_BioGreen1", "Light_Lab_BioGreen2", "Light_Lab_ReactorGreen" };
            Transform fxAtmo = labGo.transform.Find("Interior_Atmosphere");
            if (fxAtmo != null)
            {
                foreach (string ln in lightNames)
                {
                    Light l = fxAtmo.Find(ln)?.GetComponent<Light>();
                    if (l != null) greenLights.Add(l);
                }
            }

            var ventFlaps = new List<AnimatedInteractable>();
            for (int i = 1; i <= 3; i++)
            {
                GameObject flapGo = FindChildRecursive(labGo.transform, $"Vent_Flap_0{i}");
                if (flapGo != null)
                {
                    AnimatedInteractable ai = ConfigureAnimatedInteractable(
                        flapGo,
                        openPrompt: $"Inspect Lab Vent 0{i}",
                        closePrompt: $"Lab Vent 0{i} Open",
                        motionType: InteractableMotionType.HingedRotation,
                        toggleable: false,
                        hingeAxis: Vector3.right,
                        openAngle: -70f,
                        slideOffset: Vector3.zero,
                        duration: 1.4f);
                    ai.ConfigureLinksAndEffects(null, toastMessage: "CONTROLLED FROM MASTER VENT OVERRIDE PANEL");
                    ventFlaps.Add(ai);
                }
            }

            rz.Configure(radVfxGroup, radVol, greenLights.ToArray(), ventFlaps.ToArray());
            EditorUtility.SetDirty(zoneGo);
            return rz;
        }

        private static int WireInteractablesInScene(RadiationZone radZone)
        {
            int count = 0;

            // A. Outpost-09 Main Gate (Double Security Gate linked together)
            GameObject gateRoot = GameObject.Find("Outpost09_Compound/PF_Outpost_MainGate");
            if (gateRoot != null)
            {
                GameObject gateL = FindChildRecursive(gateRoot.transform, "Gate_Door_Left");
                GameObject gateR = FindChildRecursive(gateRoot.transform, "Gate_Door_Right");
                if (gateL != null && gateR != null)
                {
                    AnimatedInteractable aiL = ConfigureAnimatedInteractable(gateL, "Open Security Gate", "Close Security Gate", InteractableMotionType.HingedRotation, true, Vector3.up, -95f, Vector3.zero, 1.1f);
                    AnimatedInteractable aiR = ConfigureAnimatedInteractable(gateR, "Open Security Gate", "Close Security Gate", InteractableMotionType.HingedRotation, true, Vector3.up, 95f, Vector3.zero, 1.1f);
                    aiL.ConfigureLinksAndEffects(new[] { aiR });
                    aiR.ConfigureLinksAndEffects(new[] { aiL });
                    count += 2;
                }
            }

            // B. Building 1 (Security Wing)
            GameObject b1 = GameObject.Find("Outpost09_Compound/PF_Outpost_Building1_SecurityWing");
            if (b1 != null)
            {
                count += TryWireHinged(b1.transform, "Door_Bldg1_Main", "Open Security Wing Door", "Close Security Wing Door", Vector3.up, 95f);
                count += TryWireHinged(b1.transform, "Door_Bldg1_Side", "Open Side Exit Door", "Close Side Exit Door", Vector3.up, 95f);

                GameObject plaque = FindChildRecursive(b1.transform, "Plaque_Outpost1987");
                if (plaque != null)
                {
                    AnimatedInteractable ai = ConfigureAnimatedInteractable(plaque, "Read Wall Plaque", "", InteractableMotionType.InspectionOnly, false, Vector3.up, 0f, Vector3.zero, 0.2f);
                    ai.ConfigureLinksAndEffects(null, toastMessage: "OUTPOST-09 \u2014 ESTABLISHED 1987 \u2014 AUTHORIZED PERSONNEL ONLY");
                    count++;
                }
            }

            // C. Building 2 (Ops Command)
            GameObject b2 = GameObject.Find("Outpost09_Compound/PF_Outpost_Building2_OpsCommand");
            if (b2 != null)
            {
                GameObject doorB2 = FindChildRecursive(b2.transform, "Door_Bldg2_Sliding");
                if (doorB2 != null)
                {
                    ConfigureAnimatedInteractable(doorB2, "Slide Open Ops Blast Door", "Close Ops Blast Door", InteractableMotionType.SlidingPosition, true, Vector3.up, 0f, new Vector3(0f, 0f, -2.35f), 0.95f);
                    count++;
                }
            }

            // D. Nuclear Lab (Sliding Airlock + Emergency Vent Override Panel)
            GameObject lab = GameObject.Find("Outpost09_Compound/PF_Outpost_NuclearLab_Complex");
            if (lab != null)
            {
                GameObject airlock = FindChildRecursive(lab.transform, "Door_Lab_Airlock");
                if (airlock != null)
                {
                    ConfigureAnimatedInteractable(airlock, "Open Lab Airlock Door", "Close Lab Airlock Door", InteractableMotionType.SlidingPosition, true, Vector3.up, 0f, new Vector3(0f, 0f, -2.70f), 1.15f);
                    count++;
                }

                GameObject overridePanel = FindChildRecursive(lab.transform, "Emergency_Vent_Override_Panel");
                if (overridePanel != null)
                {
                    AnimatedInteractable ai = ConfigureAnimatedInteractable(overridePanel, "Activate Emergency Vent Override", "Lab Decontaminated", InteractableMotionType.InspectionOnly, false, Vector3.up, 0f, Vector3.zero, 0.2f);
                    // Wait: make one-shot toggle so Interact() runs the decontamination callback cleanly once!
                    ai.ConfigureBasic("Activate Emergency Vent Override", "Emergency Vents Open", InteractableMotionType.SlidingPosition, false, Vector3.up, 0f, Vector3.zero, 0.25f);
                    ai.ConfigureLinksAndEffects(null, grantsHazmat: false, radZone: radZone, toastMessage: "EMERGENCY VENTS OPEN \u2014 LAB DECONTAMINATING");
                    count++;
                }
            }

            // E. Signal Tower Complex (Junction Box -> Door + Rotating Dish + Green Status Light)
            GameObject tower = GameObject.Find("Outpost09_Compound/PF_Outpost_SignalTower_Complex");
            if (tower != null)
            {
                GameObject jBox = FindChildRecursive(tower.transform, "Tower_JunctionBox");
                GameObject jDoor = FindChildRecursive(tower.transform, "Tower_JunctionBox_Door");
                GameObject dish = FindChildRecursive(tower.transform, "Tower_Dish_Pivot");
                Renderer statusRend = FindChildRecursive(tower.transform, "Tower_StatusLight")?.GetComponent<Renderer>();

                AnimatedInteractable aiDoor = jDoor != null
                    ? ConfigureAnimatedInteractable(jDoor, "Open Junction Box", "Close Junction Box", InteractableMotionType.HingedRotation, true, Vector3.up, 105f, Vector3.zero, 0.65f)
                    : null;
                AnimatedInteractable aiDish = dish != null
                    ? ConfigureAnimatedInteractable(dish, "Activate Radar Dish", "Stop Radar Dish", InteractableMotionType.ContinuousSpin, true, Vector3.up, 0f, Vector3.zero, 0.5f)
                    : null;
                if (aiDish != null)
                {
                    aiDish.ConfigureLinksAndEffects(null, continuousSpinSpeed: 28f);
                    count++;
                }

                if (jBox != null)
                {
                    var links = new List<AnimatedInteractable>();
                    if (aiDoor != null) links.Add(aiDoor);
                    if (aiDish != null) links.Add(aiDish);

                    AnimatedInteractable aiBox = ConfigureAnimatedInteractable(jBox, "Activate Signal Tower Dish", "Deactivate Signal Tower Dish", InteractableMotionType.HingedRotation, true, Vector3.up, 0f, Vector3.zero, 0.2f);
                    aiBox.ConfigureLinksAndEffects(links.ToArray(), statusRenderer: statusRend, toastMessage: "SIGNAL TOWER RELAY ONLINE \u2014 DISH ROTATING");
                    count++;
                }
            }

            // F. Crashed Plane Aegis-4 (Captain's Locker Door)
            GameObject plane = GameObject.Find("World_Landmarks/PF_Landmark_CrashedPlane_Aegis4");
            if (plane != null)
            {
                count += TryWireHinged(plane.transform, "Plane_CaptainLocker_Door", "Open Captain's Locker", "Close Captain's Locker", Vector3.up, 105f);
            }

            // G. Abandoned Ship SS Horizon (Hazmat Containment Locker Door -> Grants Hazmat Suit & Gas Mask)
            GameObject ship = GameObject.Find("World_Landmarks/Landmark_SSHorizon");
            if (ship != null)
            {
                GameObject hazDoor = FindChildRecursive(ship.transform, "Ship_HazmatLocker_Door");
                if (hazDoor != null)
                {
                    AnimatedInteractable ai = ConfigureAnimatedInteractable(hazDoor, "Open Hazmat Locker", "Close Hazmat Locker", InteractableMotionType.HingedRotation, true, Vector3.up, 105f, Vector3.zero, 0.85f);
                    ai.ConfigureLinksAndEffects(null, grantsHazmat: true);
                    count++;
                }
            }

            return count;
        }

        private static int TryWireHinged(Transform root, string childName, string openPrompt, string closePrompt, Vector3 axis, float angleDeg)
        {
            GameObject go = FindChildRecursive(root, childName);
            if (go == null)
            {
                Debug.LogWarning($"[LAST SIGNAL] Could not find interactable '{childName}' under '{root.name}'");
                return 0;
            }
            ConfigureAnimatedInteractable(go, openPrompt, closePrompt, InteractableMotionType.HingedRotation, true, axis, angleDeg, Vector3.zero, 0.85f);
            return 1;
        }

        private static AnimatedInteractable ConfigureAnimatedInteractable(
            GameObject target,
            string openPrompt,
            string closePrompt,
            InteractableMotionType motionType,
            bool toggleable,
            Vector3 hingeAxis,
            float openAngle,
            Vector3 slideOffset,
            float duration)
        {
            AnimatedInteractable ai = target.GetComponent<AnimatedInteractable>();
            if (ai == null) ai = target.AddComponent<AnimatedInteractable>();
            ai.ConfigureBasic(openPrompt, closePrompt, motionType, toggleable, hingeAxis, openAngle, slideOffset, duration);
            EditorUtility.SetDirty(ai);
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            return ai;
        }

        // ======================================================================
        // 3. DARK MINIMALIST SURVIVAL HUD + EVENTSYSTEM
        // ======================================================================
        private static SurvivalHUD BuildSurvivalHUD(
            ChrisThirdPersonController playerCtrl,
            PlayerSurvivalSystem survival,
            PlayerInteractor interactor,
            ThirdPersonCameraRig camRig)
        {
            GameObject existingHud = GameObject.Find("UI_SurvivalHUD");
            if (existingHud != null) Object.DestroyImmediate(existingHud);

            // Ensure active InputSystem EventSystem exists
            EventSystem es = Object.FindAnyObjectByType<EventSystem>();
            if (es == null)
            {
                GameObject esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<EventSystem>();
                esGo.AddComponent<InputSystemUIInputModule>();
            }
            else if (es.GetComponent<InputSystemUIInputModule>() == null)
            {
                foreach (BaseInputModule m in es.GetComponents<BaseInputModule>())
                {
                    if (!(m is InputSystemUIInputModule)) Object.DestroyImmediate(m);
                }
                es.gameObject.AddComponent<InputSystemUIInputModule>();
            }

            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Sprite whiteSprite = GetOrCreateWhiteUiSprite();

            GameObject canvasGo = new GameObject("UI_SurvivalHUD");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            SurvivalHUD hud = canvasGo.AddComponent<SurvivalHUD>();

            // A. Bottom-Left Vitals Card (Health, Hunger, Torch, Hazmat)
            GameObject vitalsCard = CreatePanel("Vitals_Panel", canvasGo.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28f, 28f), new Vector2(340f, 142f), new Color(0.06f, 0.07f, 0.09f, 0.80f), whiteSprite);

            CreateBarRow("Health", vitalsCard.transform, uiFont, whiteSprite, yPos: -18f, label: "HEALTH", barColor: new Color(0.82f, 0.16f, 0.19f, 1f), out Image healthFill, out Text healthVal);
            CreateBarRow("Hunger", vitalsCard.transform, uiFont, whiteSprite, yPos: -58f, label: "HUNGER", barColor: new Color(0.86f, 0.56f, 0.12f, 1f), out Image hungerFill, out Text hungerVal);

            // Torch [F] & Hazmat Pills inside bottom of Vitals Card
            GameObject torchPill = CreatePanel("Torch_Badge", vitalsCard.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(14f, 12f), new Vector2(146f, 30f), new Color(0.11f, 0.13f, 0.16f, 0.88f), whiteSprite);
            torchPill.GetComponent<RectTransform>().pivot = Vector2.zero;
            Text torchTxt = CreateText("Label", torchPill.transform, uiFont, "TORCH [F] OFF", 13, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.75f, 0.78f, 0.82f, 1f));
            StretchFull(torchTxt.rectTransform);

            GameObject hazPill = CreatePanel("Hazmat_Badge", vitalsCard.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-14f, 12f), new Vector2(154f, 30f), new Color(0.11f, 0.13f, 0.16f, 0.88f), whiteSprite);
            hazPill.GetComponent<RectTransform>().pivot = new Vector2(1f, 0f);
            Text hazTxt = CreateText("Label", hazPill.transform, uiFont, "NO HAZMAT", 13, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.62f, 0.65f, 0.68f, 1f));
            StretchFull(hazTxt.rectTransform);

            // B. Top-Center Compass & Discovery Banner
            GameObject compassPanel = CreatePanel("Compass_Panel", canvasGo.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(360f, 34f), new Color(0.06f, 0.07f, 0.09f, 0.72f), whiteSprite);
            compassPanel.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            Text compassText = CreateText("Heading", compassPanel.transform, uiFont, "NW  \u2022  N (000\u00B0)  \u2022  NE", 15, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.88f, 0.91f, 0.94f, 1f));
            StretchFull(compassText.rectTransform);

            GameObject discPanel = CreatePanel("Discovery_Banner", canvasGo.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -68f), new Vector2(540f, 68f), new Color(0.06f, 0.07f, 0.09f, 0.86f), whiteSprite);
            discPanel.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            CanvasGroup discCg = discPanel.AddComponent<CanvasGroup>();
            discCg.alpha = 0f;
            Text discTitle = CreateText("Title", discPanel.transform, uiFont, "DISCOVERED", 20, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.95f, 0.82f, 0.44f, 1f));
            discTitle.rectTransform.anchorMin = new Vector2(0f, 0.42f);
            discTitle.rectTransform.anchorMax = new Vector2(1f, 0.96f);
            discTitle.rectTransform.offsetMin = Vector2.zero; discTitle.rectTransform.offsetMax = Vector2.zero;
            Text discSub = CreateText("Subtitle", discPanel.transform, uiFont, "LOCATION", 13, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.75f, 0.80f, 0.85f, 1f));
            discSub.rectTransform.anchorMin = new Vector2(0f, 0.06f);
            discSub.rectTransform.anchorMax = new Vector2(1f, 0.44f);
            discSub.rectTransform.offsetMin = Vector2.zero; discSub.rectTransform.offsetMax = Vector2.zero;

            // C. Radiation Warning Alert (Center-Top below FieldHint_Panel)
            GameObject radPanel = CreatePanel("Radiation_Warning", canvasGo.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -214f), new Vector2(460f, 40f), new Color(0.45f, 0.24f, 0.04f, 0.90f), whiteSprite);
            radPanel.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            CanvasGroup radCg = radPanel.AddComponent<CanvasGroup>();
            radCg.alpha = 0f;
            Text radTxt = CreateText("Text", radPanel.transform, uiFont, "RADIATION DETECTED \u2014 HAZMAT REQUIRED", 15, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.78f, 1.0f, 0.48f, 1f));
            StretchFull(radTxt.rectTransform);

            // D. Minimal Crosshair Dot, Hitmarker Group, Center-Bottom [E] Prompt & Status Toast
            GameObject dot = CreatePanel("Crosshair_Dot", canvasGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4f, 4f), new Color(1f, 1f, 1f, 0.65f), whiteSprite);
            dot.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);

            GameObject hitGroup = new GameObject("Hitmarker_Group");
            hitGroup.transform.SetParent(canvasGo.transform, false);
            RectTransform hmRt = hitGroup.AddComponent<RectTransform>();
            hmRt.anchorMin = new Vector2(0.5f, 0.5f); hmRt.anchorMax = new Vector2(0.5f, 0.5f);
            hmRt.pivot = new Vector2(0.5f, 0.5f); hmRt.sizeDelta = new Vector2(36f, 36f);
            CanvasGroup hmCg = hitGroup.AddComponent<CanvasGroup>();
            hmCg.alpha = 0f;
            for (int ti = 0; ti < 4; ti++)
            {
                float ang = 45f + ti * 90f;
                GameObject tick = CreatePanel($"Tick_{ti}", hitGroup.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Quaternion.Euler(0f, 0f, ang) * new Vector3(10f, 0f, 0f), new Vector2(9f, 2.5f), new Color(1f, 0.85f, 0.30f, 0.92f), whiteSprite);
                RectTransform tRt = tick.GetComponent<RectTransform>();
                tRt.pivot = new Vector2(0.5f, 0.5f);
                tRt.localRotation = Quaternion.Euler(0f, 0f, ang);
                tick.GetComponent<Image>().raycastTarget = false;
            }

            GameObject promptGo = CreatePanel("Interact_Prompt", canvasGo.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 128f), new Vector2(360f, 40f), new Color(0.06f, 0.07f, 0.09f, 0.86f), whiteSprite);
            promptGo.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            Text promptTxt = CreateText("PromptText", promptGo.transform, uiFont, "[E] Interact", 16, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.95f, 0.95f, 0.95f, 1f));
            StretchFull(promptTxt.rectTransform);
            promptGo.SetActive(false);

            GameObject toastPanel = CreatePanel("Toast_Panel", canvasGo.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 182f), new Vector2(560f, 38f), new Color(0.07f, 0.09f, 0.11f, 0.88f), whiteSprite);
            toastPanel.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            CanvasGroup toastCg = toastPanel.AddComponent<CanvasGroup>();
            toastCg.alpha = 0f;
            Text toastTxt = CreateText("ToastText", toastPanel.transform, uiFont, "", 15, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.68f, 0.95f, 0.72f, 1f));
            StretchFull(toastTxt.rectTransform);

            // E. Pause / Respawn Overlay (Esc)
            GameObject pauseGo = CreatePanel("Pause_Overlay", canvasGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.03f, 0.04f, 0.05f, 0.82f), whiteSprite);
            StretchFull(pauseGo.GetComponent<RectTransform>());
            GameObject modal = CreatePanel("Pause_Modal", pauseGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400f, 290f), new Color(0.08f, 0.10f, 0.13f, 0.96f), whiteSprite);
            modal.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);

            Text pauseTitle = CreateText("Title", modal.transform, uiFont, "PAUSED", 24, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            RectTransform ptRt = pauseTitle.rectTransform;
            ptRt.anchorMin = new Vector2(0f, 1f); ptRt.anchorMax = new Vector2(1f, 1f);
            ptRt.pivot = new Vector2(0.5f, 1f); ptRt.anchoredPosition = new Vector2(0f, -20f); ptRt.sizeDelta = new Vector2(0f, 36f);

            Button resumeBtn = CreateUiButton("Resume_Button", modal.transform, uiFont, whiteSprite, new Vector2(0f, -82f), new Vector2(280f, 42f), "RESUME", new Color(0.18f, 0.44f, 0.28f, 1f));
            Button respawnBtn = CreateUiButton("Respawn_Button", modal.transform, uiFont, whiteSprite, new Vector2(0f, -138f), new Vector2(280f, 42f), "RESPAWN AT LANDING", new Color(0.32f, 0.22f, 0.16f, 1f));

            Text sensTitle = CreateText("SensLabel", modal.transform, uiFont, "MOUSE SENSITIVITY", 13, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.75f, 0.78f, 0.82f, 1f));
            RectTransform stRt = sensTitle.rectTransform;
            stRt.anchorMin = new Vector2(0.5f, 1f); stRt.anchorMax = new Vector2(0.5f, 1f);
            stRt.pivot = new Vector2(0.5f, 1f); stRt.anchoredPosition = new Vector2(-45f, -198f); stRt.sizeDelta = new Vector2(190f, 24f);

            Text sensVal = CreateText("SensValue", modal.transform, uiFont, "0.18", 13, FontStyle.Bold, TextAnchor.MiddleRight, Color.white);
            RectTransform svRt = sensVal.rectTransform;
            svRt.anchorMin = new Vector2(0.5f, 1f); svRt.anchorMax = new Vector2(0.5f, 1f);
            svRt.pivot = new Vector2(0.5f, 1f); svRt.anchoredPosition = new Vector2(95f, -198f); svRt.sizeDelta = new Vector2(90f, 24f);

            Slider sensSlider = CreateUiSlider("Sensitivity_Slider", modal.transform, whiteSprite, new Vector2(0f, -234f), new Vector2(280f, 24f));
            pauseGo.SetActive(false);

            // Wire SurvivalHUD Serialized Fields
            SerializedObject hudSo = new SerializedObject(hud);
            hudSo.FindProperty("playerController").objectReferenceValue = playerCtrl;
            hudSo.FindProperty("survivalSystem").objectReferenceValue = survival;
            hudSo.FindProperty("playerInteractor").objectReferenceValue = interactor;
            hudSo.FindProperty("cameraRig").objectReferenceValue = camRig;
            hudSo.FindProperty("healthFill").objectReferenceValue = healthFill;
            hudSo.FindProperty("healthValueText").objectReferenceValue = healthVal;
            hudSo.FindProperty("hungerFill").objectReferenceValue = hungerFill;
            hudSo.FindProperty("hungerValueText").objectReferenceValue = hungerVal;
            hudSo.FindProperty("torchBadgeBg").objectReferenceValue = torchPill.GetComponent<Image>();
            hudSo.FindProperty("torchBadgeText").objectReferenceValue = torchTxt;
            hudSo.FindProperty("hazmatBadgeBg").objectReferenceValue = hazPill.GetComponent<Image>();
            hudSo.FindProperty("hazmatBadgeText").objectReferenceValue = hazTxt;
            hudSo.FindProperty("compassHeadingText").objectReferenceValue = compassText;
            hudSo.FindProperty("discoveryBannerGroup").objectReferenceValue = discCg;
            hudSo.FindProperty("discoveryTitleText").objectReferenceValue = discTitle;
            hudSo.FindProperty("discoverySubtitleText").objectReferenceValue = discSub;
            hudSo.FindProperty("interactPromptGroup").objectReferenceValue = promptGo;
            hudSo.FindProperty("interactPromptText").objectReferenceValue = promptTxt;
            hudSo.FindProperty("toastGroup").objectReferenceValue = toastCg;
            hudSo.FindProperty("toastText").objectReferenceValue = toastTxt;
            hudSo.FindProperty("hitmarkerGroup").objectReferenceValue = hmCg;
            hudSo.FindProperty("radiationAlertGroup").objectReferenceValue = radCg;
            hudSo.FindProperty("radiationAlertText").objectReferenceValue = radTxt;
            hudSo.FindProperty("pauseOverlay").objectReferenceValue = pauseGo;
            hudSo.FindProperty("pauseTitleText").objectReferenceValue = pauseTitle;
            hudSo.FindProperty("sensitivitySlider").objectReferenceValue = sensSlider;
            hudSo.FindProperty("sensitivityValueText").objectReferenceValue = sensVal;
            hudSo.FindProperty("resumeButton").objectReferenceValue = resumeBtn;
            hudSo.FindProperty("respawnButton").objectReferenceValue = respawnBtn;
            hudSo.ApplyModifiedPropertiesWithoutUndo();

            return hud;
        }

        // ======================================================================
        // 4. VERIFICATION SUITE
        // ======================================================================
        private static void VerifyPhase5(
            GameObject pfChris,
            ChrisThirdPersonController ctrl,
            PlayerSurvivalSystem survival,
            PlayerInteractor interactor,
            ThirdPersonCameraRig camRig,
            SurvivalHUD hud,
            RadiationZone radZone,
            int interactableCount)
        {
            Debug.Log("=== [LAST SIGNAL] Phase 5 Playable Character, HUD & Interactables Verification ===");

            int fails = 0;

            Animator anim = ctrl != null ? ctrl.GetComponentInChildren<Animator>(true) : null;
            int mappedClips = anim != null && anim.runtimeAnimatorController != null
                ? anim.runtimeAnimatorController.animationClips.Length
                : -1;
            if (anim != null && anim.avatar != null && anim.avatar.isValid && anim.avatar.isHuman && anim.runtimeAnimatorController != null && mappedClips >= 10)
            {
                Debug.Log($"[PASS] PF_Player_Chris valid Humanoid Avatar '{anim.avatar.name}' + Controller '{anim.runtimeAnimatorController.name}' ({mappedClips} mapped clips).");
            }
            else
            {
                string avName = anim != null && anim.avatar != null ? anim.avatar.name : "null";
                string ctrlName = anim != null && anim.runtimeAnimatorController != null ? anim.runtimeAnimatorController.name : "null";
                Debug.LogError($"[FAIL] PF_Player_Chris Animator check failed: anim={anim != null}, avatar={avName}, isValid={anim?.avatar?.isValid}, isHuman={anim?.avatar?.isHuman}, ctrl={ctrlName}, clips={mappedClips}");
                fails++;
            }

            if (ctrl != null && ctrl.CompareTag("Player") && ctrl.GetComponent<CharacterController>() != null && survival != null && interactor != null && camRig != null)
            {
                Bounds mb = CalculateRendererBounds(anim.gameObject);
                Debug.Log($"[PASS] Player rig complete (Tag=Player, Height={mb.size.y:F2}m, Pos={ctrl.transform.position}), ThirdPersonCameraRig active.");
            }
            else
            {
                Debug.LogError("[FAIL] Player controller / survival / interactor / camera rig missing!");
                fails++;
            }

            DiscoveryZone[] zones = Object.FindObjectsByType<DiscoveryZone>();
            int badZones = 0;
            foreach (DiscoveryZone dz in zones)
            {
                Collider c = dz.GetComponent<Collider>();
                if (c == null || !c.isTrigger) badZones++;
            }
            if (badZones > 0 || zones.Length == 0)
            {
                Debug.LogError($"[FAIL] DiscoveryZones={zones.Length}, non-trigger={badZones}");
                fails++;
            }
            else
            {
                Debug.Log($"[PASS] All {zones.Length} DiscoveryZone triggers verified active & isTrigger=true.");
            }

            bool radRefsOk = false;
            if (radZone != null)
            {
                SerializedObject rzSo = new SerializedObject(radZone);
                bool hasVfx = rzSo.FindProperty("radiationVfxGroup")?.objectReferenceValue != null;
                bool hasVol = rzSo.FindProperty("radiationVolume")?.objectReferenceValue != null;
                int ventCount = rzSo.FindProperty("exhaustVentFlaps")?.arraySize ?? 0;
                radRefsOk = hasVfx && hasVol && ventCount == 3;
                if (!radRefsOk)
                {
                    Debug.LogError($"[FAIL] RadiationZone missing references: vfx={hasVfx}, volume={hasVol}, exhaustVentFlaps={ventCount}");
                    fails++;
                }
            }

            if (radZone != null && radRefsOk && interactableCount >= 11 && hud != null)
            {
                Debug.Log($"[PASS] Wired RadiationZone (VFX+Volume+3 Vents) + {interactableCount} AnimatedInteractable components + SurvivalHUD.");
            }
            else if (radZone == null || interactableCount < 11 || hud == null)
            {
                Debug.LogError($"[FAIL] Missing wiring: radZone={radZone != null}, interactables={interactableCount}, hud={hud != null}");
                fails++;
            }

            int badShaders = 0;
            foreach (Renderer r in Object.FindObjectsByType<Renderer>())
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || m.shader.name.Contains("Error"))
                    {
                        badShaders++;
                    }
                }
            }
            if (badShaders > 0)
            {
                Debug.LogError($"[FAIL] Found {badShaders} pink/error material(s) in scene!");
                fails++;
            }
            else
            {
                Debug.Log("[PASS] Zero pink/error shaders across scene including Chris.");
            }

            if (fails == 0)
            {
                Debug.Log("[LAST SIGNAL] ALL PHASE 5 VERIFICATIONS PASSED.");
            }
        }

        // ======================================================================
        // HELPERS (UI & HIERARCHY)
        // ======================================================================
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

        private static Bounds CalculateRendererBounds(GameObject go)
        {
            Bounds b = new Bounds(go.transform.position, Vector3.zero);
            bool any = false;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!any) { b = r.bounds; any = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        private static Sprite GetOrCreateWhiteUiSprite()
        {
            const string folder = "Assets/_Project/Textures/UI";
            const string assetPath = folder + "/UI_WhitePixel.png";
            EnsureFolder(folder);

            if (!File.Exists(assetPath))
            {
                Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                Color32[] pixels = new Color32[16];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(pixels);
                tex.Apply();
                File.WriteAllBytes(assetPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            }

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null && (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static GameObject CreatePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Color col, Sprite sprite)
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
            return go;
        }

        private static Text CreateText(string name, Transform parent, Font font, string text, int size, FontStyle style, TextAnchor align, Color col)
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

        private static void CreateBarRow(string key, Transform parent, Font font, Sprite whiteSprite, float yPos, string label, Color barColor, out Image fillImg, out Text valText)
        {
            Text lbl = CreateText($"{key}_Label", parent, font, label, 12, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.75f, 0.78f, 0.82f, 1f));
            RectTransform lRt = lbl.rectTransform;
            lRt.anchorMin = new Vector2(0f, 1f); lRt.anchorMax = new Vector2(0f, 1f);
            lRt.pivot = new Vector2(0f, 1f); lRt.anchoredPosition = new Vector2(14f, yPos); lRt.sizeDelta = new Vector2(72f, 22f);

            GameObject bg = CreatePanel($"{key}_Bg", parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(90f, yPos - 4f), new Vector2(196f, 14f), new Color(0.14f, 0.16f, 0.19f, 1f), whiteSprite);
            bg.GetComponent<RectTransform>().pivot = new Vector2(0f, 1f);

            GameObject fill = CreatePanel($"{key}_Fill", bg.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, barColor, whiteSprite);
            StretchFull(fill.GetComponent<RectTransform>());
            fillImg = fill.GetComponent<Image>();
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillAmount = 1f;

            valText = CreateText($"{key}_Val", parent, font, "100", 13, FontStyle.Bold, TextAnchor.MiddleRight, Color.white);
            RectTransform vRt = valText.rectTransform;
            vRt.anchorMin = new Vector2(1f, 1f); vRt.anchorMax = new Vector2(1f, 1f);
            vRt.pivot = new Vector2(1f, 1f); vRt.anchoredPosition = new Vector2(-14f, yPos); vRt.sizeDelta = new Vector2(40f, 22f);
        }

        private static Button CreateUiButton(string name, Transform parent, Font font, Sprite whiteSprite, Vector2 pos, Vector2 size, string label, Color bgCol)
        {
            GameObject go = CreatePanel(name, parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), pos, size, bgCol, whiteSprite);
            go.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            Text t = CreateText("Text", go.transform, font, label, 15, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            StretchFull(t.rectTransform);
            return btn;
        }

        private static Slider CreateUiSlider(string name, Transform parent, Sprite whiteSprite, Vector2 pos, Vector2 size)
        {
            GameObject go = CreatePanel(name, parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), pos, size, new Color(0.15f, 0.17f, 0.21f, 1f), whiteSprite);
            go.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            Slider sl = go.AddComponent<Slider>();
            sl.minValue = 0.05f;
            sl.maxValue = 0.60f;
            sl.value = 0.18f;

            GameObject fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(go.transform, false);
            RectTransform faRt = fillArea.AddComponent<RectTransform>();
            StretchFull(faRt);

            GameObject fill = CreatePanel("Fill", fillArea.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.84f, 0.56f, 0.16f, 1f), whiteSprite);
            StretchFull(fill.GetComponent<RectTransform>());
            sl.fillRect = fill.GetComponent<RectTransform>();

            GameObject handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(go.transform, false);
            StretchFull(handleArea.AddComponent<RectTransform>());

            GameObject handle = CreatePanel("Handle", handleArea.transform, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(14f, 24f), Color.white, whiteSprite);
            sl.handleRect = handle.GetComponent<RectTransform>();
            sl.targetGraphic = handle.GetComponent<Image>();
            return sl;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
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
