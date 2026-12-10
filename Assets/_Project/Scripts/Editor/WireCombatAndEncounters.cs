using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.Combat;
using LastSignal.Interaction;
using LastSignal.Inventory;
using LastSignal.Missions;
using LastSignal.Player;
using LastSignal.UI;
using LastSignal.Wildlife;
using LastSignal.World;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LastSignal.Editor
{
    public static class WireCombatAndEncounters
    {
        private const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player/PF_Player_Chris.prefab";
        private const string PistolFbxPath = "Assets/_Project/Models/Props/Weapon_Pistol9mm.fbx";
        private const string RifleFbxPath = "Assets/_Project/Models/Props/Weapon_HuntingRifle.fbx";
        private const string DebrisFbxPath = "Assets/_Project/Models/Props/Prop_LabDebrisChunk.fbx";
        private const string PropsMatDir = "Assets/_Project/Materials/Props";
        private const string CombatTexDir = "Assets/_Project/Textures/Props";
        private const string WhiteSpritePath = "Assets/_Project/Textures/UI/UI_WhitePixel.png";

        [MenuItem("LAST SIGNAL/Wire Combat & Encounters")]
        public static void WireAll()
        {
            Terrain terrain = GameObject.Find("KoraAtoll_Terrain")?.GetComponent<Terrain>();
            if (terrain == null)
            {
                Debug.LogError("[LAST SIGNAL] KoraAtoll_Terrain not found in scene!");
                return;
            }
            float baseY = terrain.transform.position.y;

            // 1. Create textured URP Lit materials for firearms & debris and remap FBXs
            Dictionary<string, Material> combatMats = EnsureFirearmAndDebrisMaterials();

            // 2. Mount Weapon_Pistol9mm & Weapon_HuntingRifle onto PF_Player_Chris (prefab & scene) + wire PlayerHuntingController
            MountFirearmsAndWirePlayer(combatMats);

            // 3. Import/retarget all 4 creatures, build AC controllers & creature prefabs
            if (!SetupCreaturesAndAnimators.BuildAllCreatures(
                out GameObject pfWolf,
                out GameObject pfBear,
                out GameObject pfWerewolf,
                out GameObject pfZero,
                out GameObject pfDebris))
            {
                Debug.LogError("[FAIL] SetupCreaturesAndAnimators.BuildAllCreatures failed — see logs above.");
                return;
            }

            // 4. Add Boss Health Bar, Red Damage Vignette & Death/Checkpoint Respawn Overlay to UI_SurvivalHUD
            SurvivalHUD hud = GameObject.Find("UI_SurvivalHUD")?.GetComponent<SurvivalHUD>();
            if (hud == null)
            {
                Debug.LogError("[FAIL] UI_SurvivalHUD not found in scene!");
                return;
            }
            BuildPhase7CombatHud(hud);

            // 5. Place supplemental balanced ammo boxes (keeps 12 Circuits / 4 Batteries / Food untouched)
            PlaceSupplementalAmmo(terrain, baseY);

            // 6. Activate all 5 combat encounters & spawn NavMesh-validated creatures
            ActivateAllEncounters(terrain, baseY, pfWolf, pfBear, pfWerewolf, pfZero);

            // 7. Wire AreaHintSystem onto World_MissionSystem
            AreaHintSystem hintSys = WireAreaHints(hud);

            // 8. Run Full Phase 7 + Phase 7.5 + Regression Verification Audit
            bool passed = VerifyPhase7(hud, hintSys);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            if (passed)
            {
                Debug.Log("[LAST SIGNAL] Phase 7 combat, animated Tripo3D creatures, and 5 active encounters wired and saved.");
            }
        }

        // ======================================================================
        // 1. FIREARM & DEBRIS URP MATERIALS
        // ======================================================================
        private static Dictionary<string, Material> EnsureFirearmAndDebrisMaterials()
        {
            EnsureFolder(PropsMatDir);
            EnsureFolder(CombatTexDir);
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");

            var map = new Dictionary<string, Material>
            {
                ["Mat_Weapon_Gunmetal"]  = MakeLitMat("Mat_Weapon_Gunmetal",  lit, new Color(0.16f, 0.17f, 0.19f), 0.85f, 0.42f, 0.08f),
                ["Mat_Weapon_Polymer"]   = MakeLitMat("Mat_Weapon_Polymer",   lit, new Color(0.08f, 0.09f, 0.10f), 0.05f, 0.28f, 0.10f),
                ["Mat_Weapon_RifleWood"] = MakeLitMat("Mat_Weapon_RifleWood", lit, new Color(0.32f, 0.17f, 0.08f), 0.00f, 0.34f, 0.16f),
                ["Mat_Weapon_ScopeLens"] = MakeLitMat("Mat_Weapon_ScopeLens", lit, new Color(0.06f, 0.18f, 0.24f), 0.20f, 0.82f, 0.04f),
                ["Mat_Prop_LabDebris"]   = MakeLitMat("Mat_Prop_LabDebris",   lit, new Color(0.30f, 0.32f, 0.30f), 0.12f, 0.18f, 0.22f),
            };

            foreach (string fbxPath in new[] { PistolFbxPath, RifleFbxPath, DebrisFbxPath })
            {
                ModelImporter imp = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (imp == null) continue;
                imp.globalScale = 1.0f;
                imp.useFileScale = true;
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                foreach (var kv in map)
                {
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                }
                imp.SaveAndReimport();
            }

            AssetDatabase.SaveAssets();
            return map;
        }

        private static Material MakeLitMat(string name, Shader shader, Color baseCol, float metallic, float smooth, float noiseAmt)
        {
            string texPath = $"{CombatTexDir}/{name}_Albedo.png";
            if (!File.Exists(texPath))
            {
                const int s = 64;
                Color32[] px = new Color32[s * s];
                int seed = Math.Abs(name.GetHashCode()) % 997;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float n = Mathf.PerlinNoise((x + seed) * 0.25f, (y + seed) * 0.25f) - 0.5f;
                        Color c = baseCol * Mathf.Clamp01(1f + n * noiseAmt * 2f);
                        c.a = 1f;
                        px[y * s + x] = (Color32)c;
                    }
                }
                Texture2D t = new Texture2D(s, s, TextureFormat.RGBA32, false, false);
                t.SetPixels32(px);
                t.Apply();
                File.WriteAllBytes(texPath, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
            }

            TextureImporter ti = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (ti != null && !ti.sRGBTexture)
            {
                ti.sRGBTexture = true;
                ti.SaveAndReimport();
            }
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

            string matPath = $"{PropsMatDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smooth);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ======================================================================
        // 2. MOUNT FIREARMS ON PF_PLAYER_CHRIS (PREFAB & SCENE)
        // ======================================================================
        private static void MountFirearmsAndWirePlayer(Dictionary<string, Material> mats)
        {
            Material stoneMat = AssetDatabase.LoadAssetAtPath<Material>($"{PropsMatDir}/Mat_Prop_VolcanicStone.mat");

            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (prefabAsset != null)
            {
                GameObject pfRoot = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
                WirePlayerRoot(pfRoot, camRig: null, stoneMat, recreateMounts: true);
                PrefabUtility.SaveAsPrefabAsset(pfRoot, PlayerPrefabPath);
                PrefabUtility.UnloadPrefabContents(pfRoot);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(PlayerPrefabPath, ImportAssetOptions.ForceUpdate);

            GameObject scenePlayer = GameObject.Find("PF_Player_Chris");
            if (scenePlayer != null)
            {
                ThirdPersonCameraRig camRig = Camera.main != null ? Camera.main.GetComponent<ThirdPersonCameraRig>() : null;
                WirePlayerRoot(scenePlayer, camRig, stoneMat, recreateMounts: false);
                EditorUtility.SetDirty(scenePlayer);
            }
        }

        private static void WirePlayerRoot(GameObject root, ThirdPersonCameraRig camRig, Material stoneMat, bool recreateMounts)
        {
            Transform model = root.transform.Find("Chris_Model") ?? root.transform;
            float normScale = Mathf.Max(0.01f, model.localScale.x);

            Transform rightHand = FindChildRecursive(model, "mixamorig:RightHand")?.transform ?? model;

            GameObject pistolGo;
            GameObject rifleGo;
            Transform pistolMuzzle;
            Transform rifleMuzzle;

            if (recreateMounts)
            {
                foreach (string oldName in new[] { "RightHand_PistolMount", "RightHand_RifleMount" })
                {
                    Transform old = rightHand.Find(oldName);
                    if (old != null) Object.DestroyImmediate(old.gameObject);
                }

                pistolGo = MountWeaponFbx(
                    rightHand, "RightHand_PistolMount", "Weapon_Pistol9mm", PistolFbxPath,
                    new Vector3(-0.014f, 0.055f, 0.015f), Quaternion.Euler(0f, 90f, 90f), normScale,
                    out pistolMuzzle, new Vector3(0f, 0.098f, 0.205f));

                rifleGo = MountWeaponFbx(
                    rightHand, "RightHand_RifleMount", "Weapon_HuntingRifle", RifleFbxPath,
                    new Vector3(-0.018f, 0.060f, 0.012f), Quaternion.Euler(0f, 90f, 90f), normScale,
                    out rifleMuzzle, new Vector3(0f, 0.088f, 0.740f));
            }
            else
            {
                pistolGo = FindChildRecursive(model, "Weapon_Pistol9mm");
                rifleGo = FindChildRecursive(model, "Weapon_HuntingRifle");
                if (pistolGo == null || rifleGo == null)
                {
                    pistolGo = pistolGo ?? MountWeaponFbx(
                        rightHand, "RightHand_PistolMount", "Weapon_Pistol9mm", PistolFbxPath,
                        new Vector3(-0.014f, 0.055f, 0.015f), Quaternion.Euler(0f, 90f, 90f), normScale,
                        out pistolMuzzle, new Vector3(0f, 0.098f, 0.205f));
                    rifleGo = rifleGo ?? MountWeaponFbx(
                        rightHand, "RightHand_RifleMount", "Weapon_HuntingRifle", RifleFbxPath,
                        new Vector3(-0.018f, 0.060f, 0.012f), Quaternion.Euler(0f, 90f, 90f), normScale,
                        out rifleMuzzle, new Vector3(0f, 0.088f, 0.740f));
                }
                pistolMuzzle = pistolGo != null ? FindChildRecursive(pistolGo.transform, "MuzzlePoint")?.transform : null;
                rifleMuzzle = rifleGo != null ? FindChildRecursive(rifleGo.transform, "MuzzlePoint")?.transform : null;
            }

            ChrisHandIKAndProps handProps = model.GetComponent<ChrisHandIKAndProps>() ?? model.gameObject.AddComponent<ChrisHandIKAndProps>();
            SerializedObject hpSo = new SerializedObject(handProps);
            hpSo.FindProperty("pistolModel").objectReferenceValue = pistolGo;
            hpSo.FindProperty("pistolMuzzle").objectReferenceValue = pistolMuzzle;
            hpSo.FindProperty("rifleModel").objectReferenceValue = rifleGo;
            hpSo.FindProperty("rifleMuzzle").objectReferenceValue = rifleMuzzle;
            if (camRig != null) hpSo.FindProperty("cameraRig").objectReferenceValue = camRig;
            hpSo.ApplyModifiedPropertiesWithoutUndo();
            if (!recreateMounts) PrefabUtility.RecordPrefabInstancePropertyModifications(handProps);
            EditorUtility.SetDirty(handProps);

            ChrisThirdPersonController ctrl = root.GetComponent<ChrisThirdPersonController>();
            PlayerInventory inv = root.GetComponent<PlayerInventory>();
            PlayerHuntingController hunting = root.GetComponent<PlayerHuntingController>() ?? root.AddComponent<PlayerHuntingController>();
            SerializedObject hSo = new SerializedObject(hunting);
            hSo.FindProperty("controller").objectReferenceValue = ctrl;
            hSo.FindProperty("inventory").objectReferenceValue = inv;
            if (camRig != null) hSo.FindProperty("cameraRig").objectReferenceValue = camRig;
            hSo.FindProperty("handProps").objectReferenceValue = handProps;
            if (stoneMat != null) hSo.FindProperty("stoneMaterial").objectReferenceValue = stoneMat;
            hSo.ApplyModifiedPropertiesWithoutUndo();
            if (!recreateMounts) PrefabUtility.RecordPrefabInstancePropertyModifications(hunting);
            EditorUtility.SetDirty(hunting);
        }

        private static GameObject MountWeaponFbx(
            Transform rightHand,
            string mountName,
            string weaponName,
            string fbxPath,
            Vector3 localPos,
            Quaternion localRot,
            float normScale,
            out Transform muzzleTr,
            Vector3 fallbackMuzzleLocalPos)
        {
            GameObject mount = new GameObject(mountName);
            mount.transform.SetParent(rightHand, false);
            mount.transform.localPosition = localPos;
            mount.transform.localRotation = localRot;
            mount.transform.localScale = Vector3.one / normScale;

            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            GameObject weaponGo = fbx != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(fbx, mount.transform)
                : GameObject.CreatePrimitive(PrimitiveType.Cube);
            weaponGo.name = weaponName;
            weaponGo.transform.localPosition = Vector3.zero;
            weaponGo.transform.localRotation = Quaternion.identity;
            foreach (Collider c in weaponGo.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

            muzzleTr = FindChildRecursive(weaponGo.transform, "MuzzlePoint")?.transform;
            if (muzzleTr == null)
            {
                GameObject mp = new GameObject("MuzzlePoint");
                mp.transform.SetParent(weaponGo.transform, false);
                mp.transform.localPosition = fallbackMuzzleLocalPos;
                muzzleTr = mp.transform;
            }

            weaponGo.SetActive(false);
            return weaponGo;
        }

        // ======================================================================
        // 3. PHASE 7 COMBAT HUD (BOSS BAR, RED VIGNETTE & DEATH OVERLAY)
        // ======================================================================
        private static void BuildPhase7CombatHud(SurvivalHUD hud)
        {
            Transform canvasTr = hud.transform;
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Sprite whiteSprite = AssetDatabase.LoadAssetAtPath<Sprite>(WhiteSpritePath);

            foreach (string oldName in new[] { "Damage_Vignette", "BossHealth_Panel", "FieldHint_Panel", "Death_Overlay" })
            {
                Transform old = canvasTr.Find(oldName);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }

            Transform radTr = canvasTr.Find("Radiation_Warning");
            if (radTr != null)
            {
                radTr.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -214f);
            }

            // A. Full-Screen Crimson Damage Vignette (top/bottom/left/right soft dark-red edge strips)
            GameObject vigRoot = new GameObject("Damage_Vignette");
            vigRoot.transform.SetParent(canvasTr, false);
            vigRoot.transform.SetAsFirstSibling();
            RectTransform vigRt = vigRoot.AddComponent<RectTransform>();
            Stretch(vigRt);
            CanvasGroup vigCg = vigRoot.AddComponent<CanvasGroup>();
            vigCg.alpha = 0f;
            vigCg.blocksRaycasts = false;
            vigCg.interactable = false;

            Color edgeCol = new Color(0.68f, 0.04f, 0.04f, 0.58f);
            MakeEdgeStrip("Edge_Top", vigRoot.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -45f), new Vector2(0f, 90f), edgeCol, whiteSprite);
            MakeEdgeStrip("Edge_Bot", vigRoot.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 45f),  new Vector2(0f, 90f), edgeCol, whiteSprite);
            MakeEdgeStrip("Edge_Lft", vigRoot.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(45f, 0f),  new Vector2(90f, 0f), edgeCol, whiteSprite);
            MakeEdgeStrip("Edge_Rgt", vigRoot.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-45f, 0f), new Vector2(90f, 0f), edgeCol, whiteSprite);

            // B. Top-Center Boss Health Bar (below Compass at y = -74)
            GameObject bossPanel = MakePanel("BossHealth_Panel", canvasTr, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -74f), new Vector2(560f, 52f), new Color(0.05f, 0.06f, 0.08f, 0.86f), whiteSprite);
            bossPanel.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            CanvasGroup bossCg = bossPanel.AddComponent<CanvasGroup>();
            bossCg.alpha = 0f;
            bossCg.blocksRaycasts = false;

            Text bossName = MakeText("BossName", bossPanel.transform, font, "APEX THREAT", 13, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.96f, 0.72f, 0.28f, 1f));
            RectTransform bnRt = bossName.rectTransform;
            bnRt.anchorMin = new Vector2(0f, 1f); bnRt.anchorMax = new Vector2(1f, 1f);
            bnRt.pivot = new Vector2(0f, 1f); bnRt.anchoredPosition = new Vector2(14f, -6f); bnRt.sizeDelta = new Vector2(-130f, 20f);

            Text bossVal = MakeText("BossHpValue", bossPanel.transform, font, "320 / 320", 12, FontStyle.Bold, TextAnchor.MiddleRight, new Color(0.90f, 0.92f, 0.94f, 1f));
            RectTransform bvRt = bossVal.rectTransform;
            bvRt.anchorMin = new Vector2(1f, 1f); bvRt.anchorMax = new Vector2(1f, 1f);
            bvRt.pivot = new Vector2(1f, 1f); bvRt.anchoredPosition = new Vector2(-14f, -6f); bvRt.sizeDelta = new Vector2(120f, 20f);

            GameObject barBg = MakePanel("BarBg", bossPanel.transform, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(14f, 10f), new Vector2(-28f, 14f), new Color(0.14f, 0.08f, 0.08f, 1f), whiteSprite);
            barBg.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            GameObject barFill = MakePanel("Fill", barBg.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.84f, 0.16f, 0.14f, 1f), whiteSprite);
            Stretch(barFill.GetComponent<RectTransform>());
            Image fillImg = barFill.GetComponent<Image>();
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillAmount = 1f;
            bossPanel.SetActive(false);

            // B2. Dark-Amber Field Hint Banner (below Discovery_Banner at y = -146)
            GameObject hintPanel = MakePanel("FieldHint_Panel", canvasTr, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -146f), new Vector2(660f, 58f), new Color(0.06f, 0.07f, 0.09f, 0.88f), whiteSprite);
            hintPanel.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            CanvasGroup hintCg = hintPanel.AddComponent<CanvasGroup>();
            hintCg.alpha = 0f;
            hintCg.blocksRaycasts = false;

            GameObject hintAccent = MakePanel("AccentBar", hintPanel.transform, new Vector2(0f, 0f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(4f, 0f), new Color(0.92f, 0.65f, 0.16f, 1f), whiteSprite);
            hintAccent.GetComponent<RectTransform>().pivot = new Vector2(0f, 0.5f);

            GameObject hintTag = MakePanel("TagPill", hintPanel.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(14f, 0f), new Vector2(56f, 22f), new Color(0.24f, 0.18f, 0.08f, 0.95f), whiteSprite);
            hintTag.GetComponent<RectTransform>().pivot = new Vector2(0f, 0.5f);
            Text hintTagTxt = MakeText("TagText", hintTag.transform, font, "[HINT]", 11, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.96f, 0.78f, 0.30f, 1f));
            Stretch(hintTagTxt.rectTransform);

            Text hintTxt = MakeText("HintText", hintPanel.transform, font, "", 13, FontStyle.Normal, TextAnchor.MiddleLeft, new Color(0.96f, 0.92f, 0.82f, 1f));
            RectTransform htRt = hintTxt.rectTransform;
            htRt.anchorMin = new Vector2(0f, 0f); htRt.anchorMax = new Vector2(1f, 1f);
            htRt.offsetMin = new Vector2(82f, 6f); htRt.offsetMax = new Vector2(-16f, -6f);

            // C. "SIGNAL LOST" Death & Checkpoint Respawn Overlay
            GameObject deathOv = MakePanel("Death_Overlay", canvasTr, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.06f, 0.01f, 0.02f, 0.88f), whiteSprite, blockRaycasts: true);
            Stretch(deathOv.GetComponent<RectTransform>());

            GameObject card = MakePanel("Death_Card", deathOv.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(540f, 320f), new Color(0.07f, 0.08f, 0.11f, 0.98f), whiteSprite, blockRaycasts: true);
            card.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);

            Text dTitle = MakeText("Title", card.transform, font, "SIGNAL LOST", 30, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.92f, 0.24f, 0.22f, 1f));
            RectTransform dtRt = dTitle.rectTransform;
            dtRt.anchorMin = new Vector2(0f, 1f); dtRt.anchorMax = new Vector2(1f, 1f);
            dtRt.pivot = new Vector2(0.5f, 1f); dtRt.anchoredPosition = new Vector2(0f, -26f); dtRt.sizeDelta = new Vector2(-40f, 44f);

            Text dSub = MakeText("Subtitle", card.transform, font, "Vital telemetry offline. Collected gear, weapons & mission clues are preserved.",
                14, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.84f, 0.88f, 0.92f, 1f));
            RectTransform dsRt = dSub.rectTransform;
            dsRt.anchorMin = new Vector2(0f, 1f); dsRt.anchorMax = new Vector2(1f, 1f);
            dsRt.pivot = new Vector2(0.5f, 1f); dsRt.anchoredPosition = new Vector2(0f, -84f); dsRt.sizeDelta = new Vector2(-56f, 54f);

            Button cpBtn = MakeButton("Btn_Checkpoint", card.transform, font, whiteSprite,
                new Vector2(0f, -168f), new Vector2(380f, 48f), "RESPAWN AT CHECKPOINT", new Color(0.68f, 0.26f, 0.16f, 1f));
            Button landBtn = MakeButton("Btn_Landing", card.transform, font, whiteSprite,
                new Vector2(0f, -230f), new Vector2(380f, 44f), "RESPAWN AT LANDING CLEARING", new Color(0.18f, 0.22f, 0.27f, 1f));

            deathOv.SetActive(false);

            Transform pauseTr = canvasTr.Find("Pause_Overlay");
            if (pauseTr != null) pauseTr.SetAsLastSibling();
            Transform endTr = canvasTr.Find("EndScreen_Overlay");
            if (endTr != null) endTr.SetAsLastSibling();

            SerializedObject hudSo = new SerializedObject(hud);
            hudSo.FindProperty("bossBarGroup").objectReferenceValue = bossCg;
            hudSo.FindProperty("bossNameText").objectReferenceValue = bossName;
            hudSo.FindProperty("bossHealthFill").objectReferenceValue = fillImg;
            hudSo.FindProperty("bossHealthValueText").objectReferenceValue = bossVal;
            hudSo.FindProperty("fieldHintGroup").objectReferenceValue = hintCg;
            hudSo.FindProperty("fieldHintText").objectReferenceValue = hintTxt;
            hudSo.FindProperty("damageVignetteGroup").objectReferenceValue = vigCg;
            hudSo.FindProperty("deathOverlay").objectReferenceValue = deathOv;
            hudSo.FindProperty("deathSubtitleText").objectReferenceValue = dSub;
            hudSo.FindProperty("checkpointRespawnButton").objectReferenceValue = cpBtn;
            hudSo.FindProperty("landingRespawnButton").objectReferenceValue = landBtn;
            hudSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(hud);
        }

        // ======================================================================
        // 4. BALANCED SUPPLEMENTAL AMMO PICKUPS
        // ======================================================================
        private static void PlaceSupplementalAmmo(Terrain terrain, float baseY)
        {
            GameObject old = GameObject.Find("World_CombatAmmo");
            if (old != null) Object.DestroyImmediate(old);
            GameObject root = new GameObject("World_CombatAmmo");

            Material ammoMat = AssetDatabase.LoadAssetAtPath<Material>($"{PropsMatDir}/Mat_Prop_AmmoBrass.mat");
            Material gunMat = AssetDatabase.LoadAssetAtPath<Material>($"{PropsMatDir}/Mat_Prop_Gunmetal.mat");

            // 1. Building 1 Security Wing — 16 PistolAmmo on Security Desk corner
            Transform b1 = GameObject.Find("Outpost09_Compound/PF_Outpost_Building1_SecurityWing")?.transform;
            if (b1 != null)
            {
                Vector3 p = BlenderToWorld(b1, -2.5f, 2.5f, 0.92f);
                SpawnAmmoPickup(root.transform, "Pickup_Ammo_Bldg1_Pistol", "Ammo_Bldg1_Pistol",
                    "Take 9mm Ammunition (x16)", p, b1.rotation, ItemId.PistolAmmo, 16, ammoMat, gunMat);
            }

            // 2. Cave 1 Entrance Alcove — 16 PistolAmmo
            Transform c1 = GameObject.Find("World_Landmarks/Cave1_TheNest")?.transform;
            if (c1 != null)
            {
                Vector3 p = c1.TransformPoint(new Vector3(-1.4f, 0f, 3.2f));
                p.y = terrain.SampleHeight(p) + baseY + 0.03f;
                SpawnAmmoPickup(root.transform, "Pickup_Ammo_Cave1_Pistol", "Ammo_Cave1_Pistol",
                    "Take 9mm Ammunition (x16)", p, c1.rotation, ItemId.PistolAmmo, 16, ammoMat, gunMat);
            }

            // 3. Cave 2 Entrance Alcove — 12 RifleAmmo
            Transform c2 = GameObject.Find("World_Landmarks/Cave2_TheDen")?.transform;
            if (c2 != null)
            {
                Vector3 p = c2.TransformPoint(new Vector3(1.5f, 0f, 3.4f));
                p.y = terrain.SampleHeight(p) + baseY + 0.03f;
                SpawnAmmoPickup(root.transform, "Pickup_Ammo_Cave2_Rifle", "Ammo_Cave2_Rifle",
                    "Take .308 Rifle Cartridges (x12)", p, c2.rotation, ItemId.RifleAmmo, 12, gunMat, ammoMat);
            }

            // 4. SS Horizon boarding ramp / shoreline crate — 16 PistolAmmo + 10 RifleAmmo
            Transform ship = GameObject.Find("World_Landmarks/Landmark_SSHorizon")?.transform;
            if (ship != null)
            {
                Vector3 deckPos = BlenderToWorld(ship, 4.2f, -3.5f, 2.24f);
                SpawnAmmoPickup(root.transform, "Pickup_Ammo_Ship_Pistol", "Ammo_Ship_Pistol",
                    "Take 9mm Ammunition (x16)", deckPos, ship.rotation, ItemId.PistolAmmo, 16, ammoMat, gunMat);

                Vector3 rampRiflePos = BlenderToWorld(ship, 5.4f, -4.6f, 2.24f);
                SpawnAmmoPickup(root.transform, "Pickup_Ammo_Ship_Rifle", "Ammo_Ship_Rifle",
                    "Take .308 Rifle Cartridges (x10)", rampRiflePos, ship.rotation, ItemId.RifleAmmo, 10, gunMat, ammoMat);
            }

            // 5. Nuclear Lab Airlock / Decontamination Vestibule — 12 RifleAmmo
            Transform lab = GameObject.Find("Outpost09_Compound/PF_Outpost_NuclearLab_Complex")?.transform;
            if (lab != null)
            {
                Vector3 airPos = BlenderToWorld(lab, -15.5f, -5.0f, 0.42f);
                SpawnAmmoPickup(root.transform, "Pickup_Ammo_Lab_Rifle", "Ammo_Lab_Rifle",
                    "Take .308 Rifle Cartridges (x12)", airPos, lab.rotation, ItemId.RifleAmmo, 12, gunMat, ammoMat);
            }
        }

        private static void SpawnAmmoPickup(
            Transform parent,
            string goName,
            string pickupId,
            string prompt,
            Vector3 worldPos,
            Quaternion rot,
            ItemId ammoType,
            int amount,
            Material bodyMat,
            Material stripeMat)
        {
            GameObject go = new GameObject(goName);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(worldPos, rot);

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.SetParent(go.transform, false);
            box.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            box.transform.localScale = new Vector3(0.36f, 0.22f, 0.22f);
            Object.DestroyImmediate(box.GetComponent<Collider>());
            if (bodyMat != null) box.GetComponent<Renderer>().sharedMaterial = bodyMat;

            GameObject band = GameObject.CreatePrimitive(PrimitiveType.Cube);
            band.transform.SetParent(go.transform, false);
            band.transform.localPosition = new Vector3(0f, 0.13f, 0f);
            band.transform.localScale = new Vector3(0.37f, 0.05f, 0.23f);
            Object.DestroyImmediate(band.GetComponent<Collider>());
            if (stripeMat != null) band.GetComponent<Renderer>().sharedMaterial = stripeMat;

            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.center = new Vector3(0f, 0.22f, 0f);
            bc.size = new Vector3(0.75f, 0.55f, 0.75f);

            WorldPickup wp = go.AddComponent<WorldPickup>();
            wp.Configure(pickupId, prompt, new[] { new ItemGrant(ammoType, amount) });
        }

        // ======================================================================
        // 5. ACTIVATE ALL 5 STORY ENCOUNTERS & SPAWN ENEMIES ON NAVMESH
        // ======================================================================
        private static void ActivateAllEncounters(
            Terrain terrain,
            float baseY,
            GameObject pfWolf,
            GameObject pfBear,
            GameObject pfWerewolf,
            GameObject pfZero)
        {
            GameObject oldEnemies = GameObject.Find("World_Enemies");
            if (oldEnemies != null) Object.DestroyImmediate(oldEnemies);
            GameObject enemiesRoot = new GameObject("World_Enemies");

            // Ensure World_NavMesh is up to date if any arena wasn't baked
            NavMeshSurface surface = GameObject.Find("World_NavMesh")?.GetComponent<NavMeshSurface>();

            EncounterZoneHook[] hooks = Object.FindObjectsByType<EncounterZoneHook>();
            if (surface != null)
            {
                bool needRebake = false;
                foreach (EncounterZoneHook h in hooks)
                {
                    if (h.EnemySpawnPoints != null && h.EnemySpawnPoints.Length > 0)
                    {
                        if (!NavMesh.SamplePosition(h.EnemySpawnPoints[0].position, out _, 4.5f, NavMesh.AllAreas))
                        {
                            needRebake = true;
                            break;
                        }
                    }
                }
                if (needRebake)
                {
                    Debug.Log("[LAST SIGNAL] Rebaking World_NavMesh to ensure all 5 encounter arenas have full NavMesh coverage...");
                    surface.BuildNavMesh();
                }
            }

            foreach (EncounterZoneHook hook in hooks)
            {
                if (hook == null) continue;
                switch (hook.EncounterId)
                {
                    case "EncounterHook_Bldg2_Wolf":
                    {
                        Transform b2 = GameObject.Find("Outpost09_Compound/PF_Outpost_Building2_OpsCommand")?.transform;
                        Vector3 cp = b2 != null ? BlenderToWorld(b2, -13.5f, 0f, 0.3f) : hook.transform.position;
                        float cpYaw = b2 != null ? b2.eulerAngles.y + 90f : 0f;
                        CreatureAI[] spawned = SpawnCreaturesForHook(hook, enemiesRoot.transform, new[] { pfWolf }, new[] { 0 });
                        hook.ConfigureCombat(
                            "EncounterHook_Bldg2_Wolf",
                            "Ops Command Ambush",
                            "A feral Abnormal Wolf lunges from behind the briefing desks!",
                            combatClearRequired: true,
                            hook.EnemySpawnPoints,
                            spawned,
                            SampleOrFallback(terrain, baseY, cp),
                            cpYaw);
                        break;
                    }
                    case "EncounterHook_Cave1_Pack":
                    {
                        Transform c1 = GameObject.Find("World_Landmarks/Cave1_TheNest")?.transform;
                        Vector3 cp = c1 != null ? c1.TransformPoint(new Vector3(0f, 0f, -6f)) : hook.transform.position;
                        float cpYaw = c1 != null ? c1.eulerAngles.y : 0f;
                        CreatureAI[] spawned = SpawnCreaturesForHook(hook, enemiesRoot.transform, new[] { pfWolf, pfWolf }, new[] { 0, 2 });
                        hook.ConfigureCombat(
                            "EncounterHook_Cave1_Pack",
                            "Cave 1 — The Nest",
                            "Two Abnormal Wolves bare their fangs in the torchlight!",
                            combatClearRequired: true,
                            hook.EnemySpawnPoints,
                            spawned,
                            SampleOrFallback(terrain, baseY, cp),
                            cpYaw);
                        break;
                    }
                    case "EncounterHook_Cave2_Bear":
                    {
                        Transform c2 = GameObject.Find("World_Landmarks/Cave2_TheDen")?.transform;
                        Vector3 cp = c2 != null ? c2.TransformPoint(new Vector3(0f, 0f, -6f)) : hook.transform.position;
                        float cpYaw = c2 != null ? c2.eulerAngles.y : 0f;
                        CreatureAI[] spawned = SpawnCreaturesForHook(hook, enemiesRoot.transform, new[] { pfBear }, new[] { 0 });
                        hook.ConfigureCombat(
                            "EncounterHook_Cave2_Bear",
                            "Cave 2 — The Den",
                            "A massive Mutated Bear rises from the basalt shadows!",
                            combatClearRequired: true,
                            hook.EnemySpawnPoints,
                            spawned,
                            SampleOrFallback(terrain, baseY, cp),
                            cpYaw);
                        break;
                    }
                    case "EncounterHook_Ship_Reaver":
                    {
                        Transform ship = GameObject.Find("World_Landmarks/Landmark_SSHorizon")?.transform;
                        Vector3 cp = ship != null ? BlenderToWorld(ship, 13.5f, -7.5f, 1.0f) : hook.transform.position;
                        float cpYaw = ship != null ? ship.eulerAngles.y - 45f : 0f;
                        CreatureAI[] spawned = SpawnCreaturesForHook(hook, enemiesRoot.transform, new[] { pfWerewolf }, new[] { 1 });
                        hook.ConfigureCombat(
                            "EncounterHook_Ship_Reaver",
                            "Werewolf — SS Horizon",
                            "An Alpha Werewolf charges through the Cargo Hold — keep distance and shoot with Pistol or Rifle!",
                            combatClearRequired: true,
                            hook.EnemySpawnPoints,
                            spawned,
                            SampleOrFallback(terrain, baseY, cp),
                            cpYaw);
                        break;
                    }
                    case "EncounterHook_Lab_SubjectZero":
                    {
                        Transform lab = GameObject.Find("Outpost09_Compound/PF_Outpost_NuclearLab_Complex")?.transform;
                        Vector3 cp = lab != null ? BlenderToWorld(lab, -22.5f, -5.0f, 0.3f) : hook.transform.position;
                        float cpYaw = lab != null ? lab.eulerAngles.y + 90f : 0f;
                        CreatureAI[] spawned = SpawnCreaturesForHook(hook, enemiesRoot.transform, new[] { pfZero }, new[] { 0 });
                        hook.ConfigureCombat(
                            "EncounterHook_Lab_SubjectZero",
                            "Nuclear Lab — Subject Zero",
                            "Subject Zero tears concrete from the reactor wall — watch for thrown debris and grabs!",
                            combatClearRequired: true,
                            hook.EnemySpawnPoints,
                            spawned,
                            SampleOrFallback(terrain, baseY, cp),
                            cpYaw);
                        break;
                    }
                }
                EditorUtility.SetDirty(hook);
            }
        }

        private static CreatureAI[] SpawnCreaturesForHook(
            EncounterZoneHook hook,
            Transform parent,
            GameObject[] prefabs,
            int[] spawnIndices)
        {
            var list = new List<CreatureAI>();
            Transform[] pts = hook.EnemySpawnPoints;

            for (int i = 0; i < prefabs.Length; i++)
            {
                GameObject pf = prefabs[i];
                if (pf == null) continue;

                int idx = i < spawnIndices.Length && pts != null && spawnIndices[i] < pts.Length ? spawnIndices[i] : 0;
                Vector3 rawPos = (pts != null && pts.Length > 0 && pts[idx] != null) ? pts[idx].position : hook.transform.position;
                Vector3 finalPos = rawPos;
                if (NavMesh.SamplePosition(rawPos, out NavMeshHit hit, 8.0f, NavMesh.AllAreas))
                {
                    finalPos = hit.position;
                    if (pts != null && idx < pts.Length && pts[idx] != null)
                    {
                        pts[idx].position = hit.position;
                    }
                }

                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(pf, parent);
                inst.name = $"{pf.name.Replace("PF_Enemy_", "")}_{hook.EncounterId.Replace("EncounterHook_", "")}_{i + 1:00}";
                inst.transform.SetPositionAndRotation(finalPos, hook.transform.rotation * Quaternion.Euler(0f, 180f, 0f));

                CreatureAI ai = inst.GetComponent<CreatureAI>();
                if (ai != null)
                {
                    SerializedObject aiSo = new SerializedObject(ai);
                    aiSo.FindProperty("encounterHook").objectReferenceValue = hook;
                    aiSo.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.RecordPrefabInstancePropertyModifications(ai);
                    list.Add(ai);
                }
                EditorUtility.SetDirty(inst);
            }

            return list.ToArray();
        }

        private static Vector3 SampleOrFallback(Terrain terrain, float baseY, Vector3 candidate)
        {
            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 8.0f, NavMesh.AllAreas))
            {
                return hit.position;
            }
            candidate.y = terrain.SampleHeight(candidate) + baseY + 0.1f;
            return candidate;
        }

        // ======================================================================
        // 5.5 WIRE CONTEXTUAL AREA HINT SYSTEM (23 DISCOVERY ZONES)
        // ======================================================================
        private static AreaHintSystem WireAreaHints(SurvivalHUD hud)
        {
            GameObject missionRoot = GameObject.Find("World_MissionSystem");
            if (missionRoot == null) missionRoot = new GameObject("World_MissionSystem");

            AreaHintSystem hintSys = missionRoot.GetComponent<AreaHintSystem>() ?? missionRoot.AddComponent<AreaHintSystem>();
            GameObject player = GameObject.Find("PF_Player_Chris");
            PlayerInventory inv = player != null ? player.GetComponent<PlayerInventory>() : null;
            PlayerSurvivalSystem surv = player != null ? player.GetComponent<PlayerSurvivalSystem>() : null;
            MissionManager mgr = missionRoot.GetComponent<MissionManager>();
            DiscoveryZone[] zones = Object.FindObjectsByType<DiscoveryZone>();

            SerializedObject so = new SerializedObject(hintSys);
            so.FindProperty("playerInventory").objectReferenceValue = inv;
            so.FindProperty("survivalSystem").objectReferenceValue = surv;
            so.FindProperty("missionManager").objectReferenceValue = mgr;
            so.FindProperty("survivalHUD").objectReferenceValue = hud;
            SerializedProperty dzProp = so.FindProperty("allDiscoveryZones");
            dzProp.arraySize = zones.Length;
            for (int i = 0; i < zones.Length; i++)
            {
                dzProp.GetArrayElementAtIndex(i).objectReferenceValue = zones[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(hintSys);
            return hintSys;
        }

        // ======================================================================
        // 6. FULL PHASE 7 + 7.5 + REGRESSION VERIFICATION AUDIT
        // ======================================================================
        private static bool VerifyPhase7(SurvivalHUD hud, AreaHintSystem hintSys)
        {
            Debug.Log("=== [LAST SIGNAL] Phase 7 / 7.5 Firearms, Creatures, Hints & Encounters Audit ===");
            int fails = 0;

            // 1. Verify Chris Firearms, Combat Rig, Right-Hand Mirrored Slash & Layer 2 IK
            GameObject player = GameObject.Find("PF_Player_Chris");
            ChrisHandIKAndProps handProps = player != null ? player.GetComponentInChildren<ChrisHandIKAndProps>(true) : null;
            PlayerHuntingController hunting = player != null ? player.GetComponent<PlayerHuntingController>() : null;
            GameObject pistolGo = player != null ? FindChildRecursive(player.transform, "Weapon_Pistol9mm") : null;
            GameObject rifleGo = player != null ? FindChildRecursive(player.transform, "Weapon_HuntingRifle") : null;
            GameObject flashGo = player != null ? FindChildRecursive(player.transform, "Tool_Flashlight") : null;
            GameObject knifeGo = player != null ? FindChildRecursive(player.transform, "Weapon_SurvivalKnife") : null;

            bool handPropsWired = false;
            if (handProps != null)
            {
                SerializedObject hpSo = new SerializedObject(handProps);
                handPropsWired = hpSo.FindProperty("knifeModel").objectReferenceValue != null
                              && hpSo.FindProperty("pistolModel").objectReferenceValue != null
                              && hpSo.FindProperty("rifleModel").objectReferenceValue != null
                              && hpSo.FindProperty("pistolMuzzle").objectReferenceValue != null
                              && hpSo.FindProperty("rifleMuzzle").objectReferenceValue != null
                              && hpSo.FindProperty("flashlightModel").objectReferenceValue != null;
            }

            AnimatorController chrisAc = AssetDatabase.LoadAssetAtPath<AnimatorController>(SetupChrisCharacter.ChrisControllerPath);
            bool meleeMirrorOk = false;
            bool chrisLayersOk = chrisAc != null && chrisAc.layers.Length >= 3 && chrisAc.layers[1].iKPass && chrisAc.layers[2].iKPass;
            if (chrisAc != null && chrisAc.layers.Length > 0)
            {
                foreach (ChildAnimatorState cs in chrisAc.layers[0].stateMachine.states)
                {
                    if (cs.state.name == "AttackMelee") meleeMirrorOk = cs.state.mirror;
                }
            }

            bool playerOk = handPropsWired && hunting != null && pistolGo != null && rifleGo != null && flashGo != null && knifeGo != null && meleeMirrorOk && chrisLayersOk;
            int hudMissing = CheckNullRefs(hud);
            int hintMissing = CheckNullRefs(hintSys);
            GameObject bossPanelGo = GameObject.Find("UI_SurvivalHUD")?.transform.Find("BossHealth_Panel")?.gameObject;
            bool bossHiddenAtRest = bossPanelGo != null && !bossPanelGo.activeSelf;

            if (playerOk && hudMissing == 0 && hintMissing == 0 && bossHiddenAtRest)
            {
                Debug.Log("[PASS] Player combat rig wired: Knife [1] (AttackMelee.mirror=True), Pistol9mm [2], HuntingRifle [3], RightArm IK Layer 2 active, BossBar hidden at rest, 0 null HUD/Hint refs.");
            }
            else
            {
                Debug.LogError($"[FAIL] Player/HUD wiring failed: handPropsWired={handPropsWired}, meleeMirror={meleeMirrorOk}, chrisLayers={chrisLayersOk}, hudMissing={hudMissing}, hintMissing={hintMissing}, bossHidden={bossHiddenAtRest}");
                fails++;
            }

            // 2. Verify all 4 Creature Rigs, Avatars, Valid Walk/Run Clips, Wolf Death Drop & Zero MeshColliders
            bool wolfOk = VerifyCreatureAsset(SetupCreaturesAndAnimators.WolfPrefabPath, SetupCreaturesAndAnimators.WolfControllerPath, requireHuman: false, minClips: 7, "AbnormalWolf");
            bool bearOk = VerifyCreatureAsset(SetupCreaturesAndAnimators.BearPrefabPath, SetupCreaturesAndAnimators.BearControllerPath, requireHuman: true, minClips: 7, "MutatedBear");
            bool wereOk = VerifyCreatureAsset(SetupCreaturesAndAnimators.WerewolfPrefabPath, SetupCreaturesAndAnimators.WerewolfControllerPath, requireHuman: true, minClips: 7, "Werewolf");
            bool zeroOk = VerifyCreatureAsset(SetupCreaturesAndAnimators.SubjectZeroPrefabPath, SetupCreaturesAndAnimators.SubjectZeroControllerPath, requireHuman: true, minClips: 8, "SubjectZero");
            bool wolfDeathGroundedOk = VerifyWolfDeathLowersHips();
            if (!(wolfOk && bearOk && wereOk && zeroOk && wolfDeathGroundedOk)) fails++;

            // 3. Verify all 5 Active Encounters & 6 Enemies 100% on World_NavMesh + Non-Null EncounterHook + Zero "Husk Reaver"
            EncounterZoneHook[] hooks = Object.FindObjectsByType<EncounterZoneHook>();
            CreatureAI[] enemies = Object.FindObjectsByType<CreatureAI>();
            int activeHooks = 0, offNavEnemies = 0, nullHooks = 0;
            bool werewolfTitleOk = false;

            foreach (EncounterZoneHook h in hooks)
            {
                if (h.RequireCombatClear) activeHooks++;
                if (h.EncounterId == "EncounterHook_Ship_Reaver" && h.DisplayName.Contains("Werewolf")) werewolfTitleOk = true;
            }
            foreach (CreatureAI e in enemies)
            {
                if (e.EncounterHook == null) nullHooks++;
                if (!NavMesh.SamplePosition(e.transform.position, out _, 1.5f, NavMesh.AllAreas)) offNavEnemies++;
                if (e.GetComponentInChildren<MeshCollider>(true) != null)
                {
                    Debug.LogError($"[FAIL] Enemy '{e.name}' contains forbidden MeshCollider!");
                    fails++;
                }
            }

            if (activeHooks == 5 && enemies.Length == 6 && offNavEnemies == 0 && nullHooks == 0 && werewolfTitleOk)
            {
                Debug.Log($"[PASS] All 5 Encounters active (requireCombatClear=True, Werewolf—SS Horizon), 6 enemies spawned, 0 null encounterHooks, 0 off-NavMesh.");
            }
            else
            {
                Debug.LogError($"[FAIL] Encounters/Enemies failed: activeHooks={activeHooks}/5, enemies={enemies.Length}/6, offNav={offNavEnemies}, nullHooks={nullHooks}, werewolfTitle={werewolfTitleOk}");
                fails++;
            }

            // 4. Verify Phase 6 & 6.5 Invariants (12 Circuits, 4 Batteries, 12 Coconuts, 36 Wildlife, 23 DiscoveryZones)
            int circuits = 0, batteries = 0, coconuts = 0;
            foreach (WorldPickup wp in Object.FindObjectsByType<WorldPickup>())
            {
                circuits += wp.GetItemCount(ItemId.CircuitComponent);
                batteries += wp.GetItemCount(ItemId.IndustrialBattery);
                coconuts += wp.GetItemCount(ItemId.Coconut);
            }
            WildlifeAI[] animals = Object.FindObjectsByType<WildlifeAI>();
            DiscoveryZone[] zones = Object.FindObjectsByType<DiscoveryZone>();
            int offNavWild = 0;
            foreach (WildlifeAI w in animals)
            {
                if (!NavMesh.SamplePosition(w.transform.position, out _, 1.5f, NavMesh.AllAreas)) offNavWild++;
            }

            if (circuits == 12 && batteries == 4 && coconuts == 12 && animals.Length == 36 && offNavWild == 0 && zones.Length == 23)
            {
                Debug.Log("[PASS] Phase 6 & 6.5 Invariants Preserved: Circuits=12, Batteries=4, Coconuts=12, Wildlife=36 (0 off-NavMesh), DiscoveryZones=23.");
            }
            else
            {
                Debug.LogError($"[FAIL] Invariant regression: C={circuits}/12, B={batteries}/4, Coco={coconuts}/12, Wild={animals.Length}/36 (off={offNavWild}), DZ={zones.Length}/23");
                fails++;
            }

            // 5. Verify zero pink/error shaders across scene & enemy prefabs
            int badShaders = 0;
            foreach (Renderer r in Object.FindObjectsByType<Renderer>())
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || m.shader.name.Contains("Error")) badShaders++;
                }
            }
            if (badShaders == 0) Debug.Log("[PASS] Zero pink/error shaders across Phase 7 / 7.5 scene.");
            else { Debug.LogError($"[FAIL] Found {badShaders} pink/error material(s)!"); fails++; }

            if (fails == 0)
            {
                Debug.Log("[LAST SIGNAL] ALL PHASE 7 VERIFICATIONS PASSED.");
                return true;
            }
            return false;
        }

        private static bool VerifyWolfDeathLowersHips()
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath("Assets/_Project/Characters/Creatures/wolf/Wolf_Animated.fbx"))
            {
                if (o is AnimationClip c && c.name == "Death")
                {
                    foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(c))
                    {
                        if (b.path.EndsWith("Hips") && b.propertyName == "m_LocalPosition.z")
                        {
                            AnimationCurve crv = AnimationUtility.GetEditorCurve(c, b);
                            float startZ = crv.Evaluate(0f);
                            float endZ = crv.Evaluate(c.length);
                            if (endZ < startZ - 0.15f)
                            {
                                Debug.Log($"[PASS] Wolf Death Hips drops cleanly downward (Z={startZ:F3} -> {endZ:F3}).");
                                return true;
                            }
                            Debug.LogError($"[FAIL] Wolf Death Hips floats upward/unchanged (Z={startZ:F3} -> {endZ:F3})!");
                            return false;
                        }
                    }
                }
            }
            Debug.LogError("[FAIL] Could not verify Wolf Death Hips position curve!");
            return false;
        }

        private static bool VerifyCreatureAsset(string prefabPath, string acPath, bool requireHuman, int minClips, string label)
        {
            GameObject pf = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            AnimatorController ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(acPath);
            if (pf == null || ac == null)
            {
                Debug.LogError($"[FAIL] {label}: missing prefab ({pf != null}) or controller ({ac != null})!");
                return false;
            }

            Animator anim = pf.GetComponentInChildren<Animator>(true);
            bool avatarOk = anim != null && anim.avatar != null && anim.avatar.isValid && (!requireHuman || anim.avatar.isHuman);
            bool noMeshCol = pf.GetComponentInChildren<MeshCollider>(true) == null;
            int clipCount = ac.animationClips != null ? ac.animationClips.Length : 0;

            bool locoOk = false;
            foreach (ChildAnimatorState cs in ac.layers[0].stateMachine.states)
            {
                if (cs.state.name == "Locomotion" && cs.state.motion is BlendTree bt && bt.children.Length >= 3)
                {
                    AnimationClip c0 = bt.children[0].motion as AnimationClip;
                    AnimationClip c1 = bt.children[1].motion as AnimationClip;
                    AnimationClip c2 = bt.children[2].motion as AnimationClip;
                    locoOk = c0 != null && c1 != null && c2 != null && c0.isLooping && c1.isLooping && c2.isLooping;
                }
            }

            if (avatarOk && noMeshCol && clipCount >= minClips && locoOk)
            {
                Debug.Log($"[PASS] {label} Rig & Locomotion OK (Human={requireHuman}, ValidAvatar=True, LoopIdleWalkRun=True, Clips={clipCount}, ApplyRootMotion={anim.applyRootMotion}).");
                return true;
            }

            Debug.LogError($"[FAIL] {label}: avatarOk={avatarOk}, noMeshCol={noMeshCol}, locoOk={locoOk}, clips={clipCount}/{minClips}");
            return false;
        }

        private static int CheckNullRefs(Object obj)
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
                    Debug.LogError($"[FAIL] Null serialized field '{it.name}' on '{obj.name}' ({obj.GetType().Name})!");
                    missing++;
                }
            }
            return missing;
        }

        // ======================================================================
        // HELPERS
        // ======================================================================
        private static Vector3 BlenderToWorld(Transform root, float bx, float by, float bz)
        {
            return root.TransformPoint(new Vector3(-bx, bz, -by));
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

        private static void MakeEdgeStrip(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Color col, Sprite sprite)
        {
            GameObject go = MakePanel(name, parent, aMin, aMax, pos, size, col, sprite);
            go.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);
        }

        private static GameObject MakePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Color col, Sprite sprite, bool blockRaycasts = false)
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

        private static void Stretch(RectTransform rt)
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
