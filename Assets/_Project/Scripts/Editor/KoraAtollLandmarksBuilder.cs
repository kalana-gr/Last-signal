using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace LastSignal.Editor
{
    public static class KoraAtollLandmarksBuilder
    {
        private const int TexSize = 1024;
        private const string ModelsDir = "Assets/_Project/Models/Landmarks";
        private const string MaterialsDir = "Assets/_Project/Materials/Landmarks";
        private const string TexturesDir = "Assets/_Project/Textures/Landmarks";
        private const string PrefabsDir = "Assets/_Project/Prefabs/Landmarks";
        private const string BuildingMatsDir = "Assets/_Project/Materials/Buildings";

        private static readonly string[] BoxColliderPrefixes =
        {
            "Floor_", "Wall_", "Ramp_", "Hull_", "Roof_", "Prop_", "Crate_",
            "Seat_", "Wing_", "Door_", "Plane_CaptainLocker", "Ship_HazmatLocker",
            "Rock_Arch_", "Catwalk_", "Lintel_", "Sill_", "Fabric_"
        };

        private enum LandmarkMatPreset
        {
            AircraftAluminum,
            AircraftInterior,
            MetalScorched,
            CaveBasalt,
            ShipHullRusted,
            ShipDeckSteel,
            ContainerTeal,
            ContainerRust,
            ParachuteFabric,
            BarkJungle,
            LockerHazmat,
            VehicleRusted,
            CanvasTattered,
            LifeRingOrange
        }

        [MenuItem("LAST SIGNAL/Assemble Landmarks & Caves")]
        public static void AssembleLandmarksAndCaves()
        {
            EnsureFolder("Assets/_Project/Materials");
            EnsureFolder(MaterialsDir);
            EnsureFolder("Assets/_Project/Textures");
            EnsureFolder(TexturesDir);
            EnsureFolder("Assets/_Project/Prefabs");
            EnsureFolder(PrefabsDir);

            // 1. Create 1024x1024 PBR Materials
            Dictionary<string, Material> matMap = BuildAllLandmarkMaterials();

            // 2. Remap all 6 Landmark & Coastal Breadcrumb FBXs
            string[] fbxNames =
            {
                "Landmark_Parachute_Landing.fbx",
                "Landmark_CrashedPlane_Aegis4.fbx",
                "Landmark_Cave_ModularKit.fbx",
                "Landmark_AbandonedShip_SSHorizon.fbx",
                "Landmark_Exploration_Props.fbx",
                "Landmark_Coastal_Breadcrumbs.fbx"
            };
            foreach (string fbx in fbxNames)
            {
                RemapFbxMaterials($"{ModelsDir}/{fbx}", matMap);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 3. Build Prefabs
            GameObject pfParachute = BuildSinglePrefab("Landmark_Parachute_Landing.fbx", "PF_Landmark_Parachute", null, null, Vector3.zero);
            GameObject pfPlane = BuildSinglePrefab("Landmark_CrashedPlane_Aegis4.fbx", "PF_Landmark_CrashedPlane_Aegis4", null, null, Vector3.zero);
            GameObject pfShip = BuildSinglePrefab("Landmark_AbandonedShip_SSHorizon.fbx", "PF_Landmark_SSHorizon", "BLDG_SSHorizon_Ship", "SS Horizon Wreck", new Vector3(50f, 18f, 26f));

            BuildCaveKitPrefabs(
                out GameObject pfCaveArch,
                out GameObject pfCaveTunnel,
                out GameObject pfCaveChamber,
                out GameObject[] pfRocks);

            BuildExplorationPrefabs(
                out GameObject pfBeacon,
                out GameObject pfTruck,
                out GameObject pfCamp);

            BuildCoastalBreadcrumbPrefabs(
                out GameObject pfWashedCrate,
                out GameObject pfOilDrum,
                out GameObject pfLifeRing,
                out GameObject pfPierPiling);

            // 4. Assemble in KoraAtoll.unity & Clean Hierarchy
            Terrain terrain = GameObject.Find("KoraAtoll_Terrain")?.GetComponent<Terrain>();
            if (terrain == null)
            {
                Debug.LogError("[LAST SIGNAL] KoraAtoll_Terrain not found in scene!");
                return;
            }

            ResetTerrainHoles(terrain.terrainData);
            AssembleWorldLandmarks(
                terrain, pfParachute, pfPlane, pfShip,
                pfCaveArch, pfCaveTunnel, pfCaveChamber, pfRocks,
                pfBeacon, pfTruck, pfCamp,
                pfWashedCrate, pfOilDrum, pfLifeRing, pfPierPiling);
            CleanupDuplicateSceneObjects();

            // 5. Verify Interactive Parts & 1.8m Capsule Clearances
            VerifyStage4A(terrain);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[LAST SIGNAL] Stage 4A landmarks, carved caves, and SS Horizon assembly complete.");
        }

        // ======================================================================
        // 1. PBR MATERIALS
        // ======================================================================
        private static Dictionary<string, Material> BuildAllLandmarkMaterials()
        {
            var dict = new Dictionary<string, Material>();
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");

            dict["Mat_Aircraft_Aluminum"] = CreatePbrMat("Mat_Aircraft_Aluminum", LandmarkMatPreset.AircraftAluminum, litShader, 0.78f, 0.85f);
            dict["Mat_Aircraft_Interior"] = CreatePbrMat("Mat_Aircraft_Interior", LandmarkMatPreset.AircraftInterior, litShader, 0.35f, 0.80f);
            dict["Mat_Metal_Scorched"] = CreatePbrMat("Mat_Metal_Scorched", LandmarkMatPreset.MetalScorched, litShader, 0.45f, 1.15f);
            dict["Mat_Cave_Basalt"] = CreatePbrMat("Mat_Cave_Basalt", LandmarkMatPreset.CaveBasalt, litShader, 0.0f, 1.25f);
            dict["Mat_Ship_HullRusted"] = CreatePbrMat("Mat_Ship_HullRusted", LandmarkMatPreset.ShipHullRusted, litShader, 0.55f, 1.20f);
            dict["Mat_Ship_DeckSteel"] = CreatePbrMat("Mat_Ship_DeckSteel", LandmarkMatPreset.ShipDeckSteel, litShader, 0.72f, 1.00f);
            dict["Mat_Container_Teal"] = CreatePbrMat("Mat_Container_Teal", LandmarkMatPreset.ContainerTeal, litShader, 0.35f, 0.90f);
            dict["Mat_Container_Rust"] = CreatePbrMat("Mat_Container_Rust", LandmarkMatPreset.ContainerRust, litShader, 0.45f, 0.95f);
            dict["Mat_Parachute_Fabric"] = CreatePbrMat("Mat_Parachute_Fabric", LandmarkMatPreset.ParachuteFabric, litShader, 0.0f, 0.75f);
            dict["Mat_Bark_Jungle"] = CreatePbrMat("Mat_Bark_Jungle", LandmarkMatPreset.BarkJungle, litShader, 0.0f, 1.10f);
            dict["Mat_Locker_Hazmat"] = CreatePbrMat("Mat_Locker_Hazmat", LandmarkMatPreset.LockerHazmat, litShader, 0.40f, 0.75f);
            dict["Mat_Vehicle_Rusted"] = CreatePbrMat("Mat_Vehicle_Rusted", LandmarkMatPreset.VehicleRusted, litShader, 0.60f, 1.10f);
            dict["Mat_Canvas_Tattered"] = CreatePbrMat("Mat_Canvas_Tattered", LandmarkMatPreset.CanvasTattered, litShader, 0.0f, 0.85f);
            dict["Mat_LifeRing_Orange"] = CreatePbrMat("Mat_LifeRing_Orange", LandmarkMatPreset.LifeRingOrange, litShader, 0.0f, 0.75f);

            // Readable SS Horizon Hull Nameplate
            string nameTexPath = $"{TexturesDir}/Ship_SSHorizonName_Albedo.png";
            ConfigureTex(nameTexPath, isNormal: false, isLinear: false);
            string nameMatPath = $"{MaterialsDir}/Mat_Ship_SSHorizonName.mat";
            Material nameMat = AssetDatabase.LoadAssetAtPath<Material>(nameMatPath);
            if (nameMat == null)
            {
                nameMat = new Material(litShader);
                AssetDatabase.CreateAsset(nameMat, nameMatPath);
            }
            else if (nameMat.shader != litShader)
            {
                nameMat.shader = litShader;
            }
            nameMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(nameTexPath));
            nameMat.SetColor("_BaseColor", Color.white);
            nameMat.SetFloat("_Metallic", 0.35f);
            nameMat.SetFloat("_Smoothness", 0.25f);
            EditorUtility.SetDirty(nameMat);
            dict["Mat_Ship_SSHorizonName"] = nameMat;

            // Warning Emissive
            string warnPath = $"{MaterialsDir}/Mat_Emissive_Warning.mat";
            Material warnMat = AssetDatabase.LoadAssetAtPath<Material>(warnPath);
            if (warnMat == null)
            {
                warnMat = new Material(litShader);
                AssetDatabase.CreateAsset(warnMat, warnPath);
            }
            warnMat.SetColor("_BaseColor", new Color(1.0f, 0.34f, 0.08f));
            warnMat.SetColor("_EmissionColor", new Color(1.0f, 0.32f, 0.06f) * 3.2f);
            warnMat.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(warnMat);
            dict["Mat_Emissive_Warning"] = warnMat;

            // Reuse shared Building materials if present
            Material hazard = AssetDatabase.LoadAssetAtPath<Material>($"{BuildingMatsDir}/Mat_Hazard_YellowBlack.mat");
            if (hazard != null) dict["Mat_Hazard_YellowBlack"] = hazard;
            Material glass = AssetDatabase.LoadAssetAtPath<Material>($"{BuildingMatsDir}/Mat_Glass_Shattered.mat");
            if (glass != null) dict["Mat_Glass_Shattered"] = glass;

            return dict;
        }

        private static Material CreatePbrMat(string matName, LandmarkMatPreset preset, Shader litShader, float metallic, float bumpScale)
        {
            string prefix = matName.Replace("Mat_", "");
            string albedoPath = $"{TexturesDir}/{prefix}_Albedo.png";
            string normalPath = $"{TexturesDir}/{prefix}_Normal.png";
            string maskPath = $"{TexturesDir}/{prefix}_MaskMap.png";

            if (!File.Exists(albedoPath) || !File.Exists(normalPath) || !File.Exists(maskPath))
            {
                GenerateLandmarkTextures(preset, albedoPath, normalPath, maskPath);
                AssetDatabase.Refresh();
            }

            ConfigureTex(albedoPath, isNormal: false, isLinear: false);
            ConfigureTex(normalPath, isNormal: true, isLinear: true);
            ConfigureTex(maskPath, isNormal: false, isLinear: true);

            string matPath = $"{MaterialsDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(litShader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != litShader)
            {
                mat.shader = litShader;
            }

            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath));
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_BumpScale", bumpScale);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", 1.0f);
            mat.EnableKeyword("_NORMALMAP");
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void GenerateLandmarkTextures(LandmarkMatPreset preset, string albedoPath, string normalPath, string maskPath)
        {
            float[,] hf = new float[TexSize, TexSize];
            Color32[] albedoPx = new Color32[TexSize * TexSize];
            Color32[] maskPx = new Color32[TexSize * TexSize];
            int seed = (int)preset * 193 + 41;

            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;
                    float nLow = PeriodicFbm(u, v, 4, 4, seed);
                    float nMid = PeriodicFbm(u, v, 16, 3, seed + 47);
                    float nFine = PeriodicFbm(u, v, 48, 2, seed + 89);

                    float hVal = 0.45f * nLow + 0.35f * nMid + 0.20f * nFine;
                    Color col;
                    float metal = 0f;
                    float smooth = 0.25f;

                    switch (preset)
                    {
                        case LandmarkMatPreset.AircraftAluminum:
                            float scorch = Mathf.Clamp01((nLow - 0.56f) * 2.8f);
                            col = Color.Lerp(new Color(0.55f, 0.58f, 0.60f), new Color(0.75f, 0.77f, 0.78f), nMid);
                            col = Color.Lerp(col, new Color(0.14f, 0.13f, 0.12f), scorch * 0.72f);
                            metal = Mathf.Lerp(0.82f, 0.25f, scorch);
                            smooth = Mathf.Lerp(0.52f, 0.18f, scorch);
                            break;

                        case LandmarkMatPreset.AircraftInterior:
                            col = Color.Lerp(new Color(0.36f, 0.38f, 0.40f), new Color(0.54f, 0.56f, 0.56f), hVal);
                            metal = 0.35f;
                            smooth = 0.30f;
                            break;

                        case LandmarkMatPreset.MetalScorched:
                            col = Color.Lerp(new Color(0.09f, 0.08f, 0.08f), new Color(0.24f, 0.20f, 0.17f), hVal);
                            metal = 0.45f;
                            smooth = 0.20f;
                            break;

                        case LandmarkMatPreset.CaveBasalt:
                            float strata = 1f - Mathf.Abs(2f * nMid - 1f);
                            hVal = 0.40f * nLow + 0.40f * strata + 0.20f * nFine;
                            col = Color.Lerp(new Color(0.14f, 0.14f, 0.15f), new Color(0.28f, 0.27f, 0.25f), hVal);
                            float moss = Mathf.Clamp01((nLow - 0.62f) * 3.0f);
                            col = Color.Lerp(col, new Color(0.15f, 0.24f, 0.11f), moss * 0.55f);
                            smooth = 0.28f + 0.18f * (1f - strata); // damp rock sheen
                            break;

                        case LandmarkMatPreset.ShipHullRusted:
                            float rust = Mathf.Clamp01((nLow * 0.6f + nMid * 0.4f - 0.32f) * 2.4f);
                            col = Color.Lerp(new Color(0.18f, 0.22f, 0.24f), new Color(0.46f, 0.19f, 0.10f), rust);
                            col = Color.Lerp(col, new Color(0.16f, 0.25f, 0.15f), Mathf.Clamp01((1f - v) * 0.6f - 0.3f) * 0.4f);
                            metal = Mathf.Lerp(0.75f, 0.15f, rust);
                            smooth = Mathf.Lerp(0.42f, 0.16f, rust);
                            break;

                        case LandmarkMatPreset.ShipDeckSteel:
                            float plate = Mathf.Min(Mathf.Abs((u * 4f) % 1f), 1f - Mathf.Abs((u * 4f) % 1f));
                            float seam = 1f - Mathf.Clamp01(plate * 50f);
                            hVal = 0.5f * nMid + 0.5f * nFine - 0.4f * seam;
                            col = Color.Lerp(new Color(0.19f, 0.21f, 0.22f), new Color(0.32f, 0.26f, 0.21f), nLow);
                            col *= (1f - 0.35f * seam);
                            metal = 0.72f;
                            smooth = 0.38f;
                            break;

                        case LandmarkMatPreset.ContainerTeal:
                            float ribT = 0.5f + 0.5f * Mathf.Sin(u * 24f * Mathf.PI * 2f);
                            hVal = 0.65f * ribT + 0.35f * nFine;
                            col = Color.Lerp(new Color(0.08f, 0.28f, 0.30f), new Color(0.36f, 0.18f, 0.10f), Mathf.Clamp01((nLow - 0.55f) * 2.5f));
                            metal = 0.35f;
                            smooth = 0.34f;
                            break;

                        case LandmarkMatPreset.ContainerRust:
                            float ribR = 0.5f + 0.5f * Mathf.Sin(u * 24f * Mathf.PI * 2f);
                            hVal = 0.65f * ribR + 0.35f * nFine;
                            col = Color.Lerp(new Color(0.42f, 0.18f, 0.10f), new Color(0.58f, 0.27f, 0.14f), nMid);
                            metal = 0.45f;
                            smooth = 0.28f;
                            break;

                        case LandmarkMatPreset.ParachuteFabric:
                            float weave = 0.5f + 0.5f * Mathf.Sin(u * 64f * Mathf.PI) * Mathf.Sin(v * 64f * Mathf.PI);
                            hVal = 0.4f * weave + 0.6f * nMid;
                            col = Color.Lerp(new Color(0.68f, 0.34f, 0.12f), new Color(0.86f, 0.50f, 0.22f), nLow * 0.7f + weave * 0.3f);
                            smooth = 0.22f;
                            break;

                        case LandmarkMatPreset.BarkJungle:
                            float bark = PeriodicFbm(u * 3f, v * 0.4f, 16, 3, seed + 5);
                            hVal = 0.7f * bark + 0.3f * nFine;
                            col = Color.Lerp(new Color(0.16f, 0.12f, 0.08f), new Color(0.32f, 0.24f, 0.16f), bark);
                            smooth = 0.15f;
                            break;

                        case LandmarkMatPreset.LockerHazmat:
                            col = Color.Lerp(new Color(0.68f, 0.52f, 0.08f), new Color(0.84f, 0.68f, 0.14f), nMid);
                            metal = 0.40f;
                            smooth = 0.42f;
                            break;

                        case LandmarkMatPreset.VehicleRusted:
                            col = Color.Lerp(new Color(0.24f, 0.22f, 0.16f), new Color(0.42f, 0.22f, 0.12f), nLow);
                            metal = 0.60f;
                            smooth = 0.24f;
                            break;

                        case LandmarkMatPreset.LifeRingOrange:
                            col = Color.Lerp(new Color(0.76f, 0.25f, 0.08f), new Color(0.92f, 0.42f, 0.14f), 0.35f * nLow + 0.65f * nMid);
                            col = Color.Lerp(col, new Color(0.55f, 0.52f, 0.46f), Mathf.Clamp01((nFine - 0.68f) * 3.0f) * 0.45f);
                            smooth = 0.20f;
                            break;

                        default: // CanvasTattered
                            col = Color.Lerp(new Color(0.35f, 0.34f, 0.25f), new Color(0.54f, 0.51f, 0.38f), hVal);
                            smooth = 0.14f;
                            break;
                    }

                    hf[y, x] = hVal;
                    int idx = y * TexSize + x;
                    albedoPx[idx] = (Color32)col;
                    maskPx[idx] = new Color32(
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(metal) * 255f),
                        220,
                        0,
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(smooth) * 255f));
                }
            }

            Color32[] normalPx = ComputeNormalMap(hf, TexSize, 3.2f);
            SavePng(albedoPath, albedoPx, TexSize, TexSize, linear: false);
            SavePng(normalPath, normalPx, TexSize, TexSize, linear: true);
            SavePng(maskPath, maskPx, TexSize, TexSize, linear: true);
        }

        // ======================================================================
        // 2. FBX REMAPPING & PREFAB CREATION
        // ======================================================================
        private static void RemapFbxMaterials(string fbxPath, Dictionary<string, Material> matMap)
        {
            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError($"[LAST SIGNAL] Missing FBX at '{fbxPath}'.");
                return;
            }
            importer.globalScale = 1.0f;
            importer.useFileScale = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            foreach (var kv in matMap)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
            }
            importer.SaveAndReimport();
        }

        private static GameObject BuildSinglePrefab(
            string fbxName,
            string prefabName,
            string discoveryId,
            string discoveryTitle,
            Vector3 triggerSize)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/{fbxName}");
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            inst.name = prefabName;
            inst.transform.position = Vector3.zero;
            inst.transform.rotation = Quaternion.identity;

            AddLandmarkColliders(inst);
            if (!string.IsNullOrEmpty(discoveryId))
            {
                AttachDiscoveryTrigger(inst, discoveryId, discoveryTitle, triggerSize);
            }

            string path = $"{PrefabsDir}/{prefabName}.prefab";
            GameObject pf = PrefabUtility.SaveAsPrefabAsset(inst, path);
            Object.DestroyImmediate(inst);
            return pf;
        }

        private static void BuildCaveKitPrefabs(
            out GameObject pfArch,
            out GameObject pfTunnel,
            out GameObject pfChamber,
            out GameObject[] pfRocks)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/Landmark_Cave_ModularKit.fbx");
            GameObject tmp = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            try
            {
                pfArch = ExtractKit(tmp.transform, "Kit_Cave_EntranceArch", "PF_Cave_EntranceArch");
                pfTunnel = ExtractKit(tmp.transform, "Kit_Cave_Tunnel_Straight", "PF_Cave_Tunnel_Straight");
                ExtractKit(tmp.transform, "Kit_Cave_Tunnel_Curve", "PF_Cave_Tunnel_Curve");
                pfChamber = ExtractKit(tmp.transform, "Kit_Cave_Chamber_Arena", "PF_Cave_Chamber_Arena");
                pfRocks = new GameObject[4];
                for (int i = 0; i < 4; i++)
                {
                    pfRocks[i] = ExtractKit(tmp.transform, $"Kit_Rock_Volcanic_0{i + 1}", $"PF_Rock_Volcanic_0{i + 1}");
                }
            }
            finally
            {
                Object.DestroyImmediate(tmp);
            }
        }

        private static void BuildExplorationPrefabs(
            out GameObject pfBeacon,
            out GameObject pfTruck,
            out GameObject pfCamp)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/Landmark_Exploration_Props.fbx");
            GameObject tmp = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            try
            {
                pfBeacon = ExtractKit(tmp.transform, "Kit_Overlook_Beacon", "PF_Landmark_OverlookBeacon");
                pfTruck = ExtractKit(tmp.transform, "Kit_Wrecked_SupplyTruck", "PF_Landmark_WreckedSupplyTruck");
                pfCamp = ExtractKit(tmp.transform, "Kit_Scout_Camp", "PF_Landmark_ScoutCamp");
            }
            finally
            {
                Object.DestroyImmediate(tmp);
            }
        }

        private static void BuildCoastalBreadcrumbPrefabs(
            out GameObject pfWashedCrate,
            out GameObject pfOilDrum,
            out GameObject pfLifeRing,
            out GameObject pfPierPiling)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/Landmark_Coastal_Breadcrumbs.fbx");
            GameObject tmp = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            try
            {
                pfWashedCrate = ExtractKit(tmp.transform, "Kit_WashedCrate", "PF_Coastal_WashedCrate");
                pfOilDrum = ExtractKit(tmp.transform, "Kit_RustedOilDrum", "PF_Coastal_OilDrum");
                pfLifeRing = ExtractKit(tmp.transform, "Kit_LifeRing", "PF_Coastal_LifeRing");
                pfPierPiling = ExtractKit(tmp.transform, "Kit_PierPiling", "PF_Coastal_PierPiling");
            }
            finally
            {
                Object.DestroyImmediate(tmp);
            }
        }

        private static GameObject ExtractKit(Transform root, string childName, string prefabName)
        {
            Transform child = root.Find(childName);
            GameObject wrapper = new GameObject(prefabName);
            GameObject clone = Object.Instantiate(child.gameObject, wrapper.transform);
            clone.name = childName;
            clone.transform.localPosition = Vector3.zero;
            // Preserve the imported FBX localRotation and localScale so Z-up/Y-up axis mapping stays intact
            clone.transform.localRotation = child.localRotation;
            clone.transform.localScale = child.localScale;
            AddLandmarkColliders(wrapper);

            string path = $"{PrefabsDir}/{prefabName}.prefab";
            GameObject pf = PrefabUtility.SaveAsPrefabAsset(wrapper, path);
            Object.DestroyImmediate(wrapper);
            return pf;
        }

        private static void AddLandmarkColliders(GameObject root)
        {
            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                string n = mf.gameObject.name;

                // Outer volcanic boulders get a simplified convex MeshCollider
                if (n.StartsWith("Rock_Volcanic_", StringComparison.Ordinal))
                {
                    MeshCollider mc = mf.GetComponent<MeshCollider>();
                    if (mc == null) mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.convex = true;
                    continue;
                }

                bool isBox = false;
                foreach (string p in BoxColliderPrefixes)
                {
                    if (n.StartsWith(p, StringComparison.Ordinal))
                    {
                        isBox = true;
                        break;
                    }
                }
                if (!isBox) continue;

                BoxCollider bc = mf.GetComponent<BoxCollider>();
                if (bc == null) bc = mf.gameObject.AddComponent<BoxCollider>();
                bc.center = mf.sharedMesh.bounds.center;
                bc.size = mf.sharedMesh.bounds.size;
            }
        }

        private static void AttachDiscoveryTrigger(GameObject root, string id, string title, Vector3 size)
        {
            GameObject dzGo = new GameObject($"DiscoveryTrigger_{id}");
            dzGo.transform.SetParent(root.transform, false);
            dzGo.transform.localPosition = new Vector3(0f, size.y * 0.45f, 0f);
            BoxCollider bc = dzGo.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = size;

            DiscoveryZone dz = dzGo.AddComponent<DiscoveryZone>();
            dz.locationId = id;
            dz.displayName = title;
            dz.zoneType = DiscoveryZoneType.Landmark;
            dz.isDiscovered = false;
        }

        // ======================================================================
        // 3. TERRAIN HOLES & SCENE ASSEMBLY
        // ======================================================================
        private static void ResetTerrainHoles(TerrainData data)
        {
            int res = data.holesResolution;
            bool[,] allTrue = new bool[res, res];
            for (int y = 0; y < res; y++)
            {
                for (int x = 0; x < res; x++)
                {
                    allTrue[y, x] = true;
                }
            }
            data.SetHoles(0, 0, allTrue);
        }

        private static void CarveTerrainHoleAtWorld(Terrain terrain, Vector3 worldCenter, int radiusCells)
        {
            TerrainData data = terrain.terrainData;
            int res = data.holesResolution;
            Vector3 rel = worldCenter - terrain.transform.position;
            int cx = Mathf.RoundToInt((rel.x / data.size.x) * res);
            int cz = Mathf.RoundToInt((rel.z / data.size.z) * res);

            int x0 = Mathf.Clamp(cx - radiusCells, 0, res - 1);
            int z0 = Mathf.Clamp(cz - radiusCells, 0, res - 1);
            int x1 = Mathf.Clamp(cx + radiusCells, 0, res - 1);
            int z1 = Mathf.Clamp(cz + radiusCells, 0, res - 1);
            int w = x1 - x0 + 1;
            int h = z1 - z0 + 1;

            bool[,] holes = new bool[h, w];
            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    holes[z, x] = false; // false = hole
                }
            }
            data.SetHoles(x0, z0, holes);
        }

        private static void AssembleWorldLandmarks(
            Terrain terrain,
            GameObject pfParachute,
            GameObject pfPlane,
            GameObject pfShip,
            GameObject pfCaveArch,
            GameObject pfCaveTunnel,
            GameObject pfCaveChamber,
            GameObject[] pfRocks,
            GameObject pfBeacon,
            GameObject pfTruck,
            GameObject pfCamp,
            GameObject pfWashedCrate,
            GameObject pfOilDrum,
            GameObject pfLifeRing,
            GameObject pfPierPiling)
        {
            GameObject existing = GameObject.Find("World_Landmarks");
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject root = new GameObject("World_Landmarks");
            float baseY = terrain.transform.position.y;

            // 1. Parachute Landing Snag near (606, 18, 174)
            PlaceSimple(pfParachute, root.transform, terrain, baseY, 606f, 174f, sink: 0.05f, yawDeg: 25f);

            // 2. Mountain Overlook Survey Beacon on rim (605, 128, 443)
            PlaceSimple(pfBeacon, root.transform, terrain, baseY, 605f, 443f, sink: 0.15f, yawDeg: -30f);

            // 3. Crashed Plane Aegis-4 at (260, 42, 580)
            GameObject planeGo = PlaceSimple(pfPlane, root.transform, terrain, baseY, 260f, 580f, sink: 0.0f, yawDeg: 24f);
            AddPlaneFireEmbers(planeGo);
            // Align VFX_Aegis4_SmokePlume with scorched right engine
            GameObject smoke = GameObject.Find("VFX_Aegis4_SmokePlume");
            Transform turbine = planeGo.transform.Find("Prop_Plane_TurbineR");
            if (smoke != null && turbine != null)
            {
                smoke.transform.position = turbine.position + new Vector3(0f, 0.8f, 0f);
            }

            // 4. Cave 1 (The Nest) at (950, 36, 840) entering NW into the 92m ridge
            AssembleCaveSystem(
                root.transform, terrain, baseY,
                "Cave1_TheNest", "BLDG_Cave1_TheNest", "Cave 1 (The Nest)",
                new Vector3(950f, 36f, 840f), yawDeg: -35f,
                pfCaveArch, pfCaveTunnel, pfCaveChamber, pfRocks,
                "Cave1_LootBackpack_Slot", chamberCastShadows: true);

            // 5. Cave 2 (The Den) at (830, 34, 970) entering SE into the 92m ridge
            AssembleCaveSystem(
                root.transform, terrain, baseY,
                "Cave2_TheDen", "BLDG_Cave2_TheDen", "Cave 2 (The Den)",
                new Vector3(830f, 34f, 970f), yawDeg: 131f,
                pfCaveArch, pfCaveTunnel, pfCaveChamber, pfRocks,
                "Cave2_SecurityOfficer_Slot", chamberCastShadows: false);

            // 6. Abandoned Ship SS Horizon in Ship Cove at (650, 13, 1055)
            float shoreZ = 1020f;
            for (float z = 1045f; z >= 1005f; z -= 1f)
            {
                float hy = terrain.SampleHeight(new Vector3(650f, 0f, z)) + baseY;
                if (hy >= 14.15f)
                {
                    shoreZ = z;
                    break;
                }
            }
            float shipZ = shoreZ + 16.5f;
            float shipFloorBase = 13.6f; // Floor_Ship_CargoHold = +2.2m -> 15.8m (dry), ramp foot (+0.85m) -> 14.45m beach
            GameObject shipGo = (GameObject)PrefabUtility.InstantiatePrefab(pfShip, root.transform);
            shipGo.name = "Landmark_SSHorizon";
            shipGo.transform.position = new Vector3(650f, shipFloorBase, shipZ);
            shipGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            AddShipHoldLights(shipGo);
            AddShipMastBeaconAndSeaMist(shipGo);

            // 6B. Coastal Breadcrumbs guiding from Cave 2 -> Ship Cove (washed crates, drums, life ring, rotted pier pilings)
            PlaceCoastalBreadcrumbs(root.transform, terrain, baseY, shoreZ, pfWashedCrate, pfOilDrum, pfLifeRing, pfPierPiling);

            // 7. Hidden Exploration Clearings
            PlaceSimple(pfCamp, root.transform, terrain, baseY, 410f, 320f, sink: 0.05f, yawDeg: 35f);
            PlaceSimple(pfTruck, root.transform, terrain, baseY, 770f, 480f, sink: 0.05f, yawDeg: -50f);
        }

        private static void AssembleCaveSystem(
            Transform parent,
            Terrain terrain,
            float baseY,
            string systemName,
            string dzId,
            string dzTitle,
            Vector3 mouthPos,
            float yawDeg,
            GameObject pfArch,
            GameObject pfTunnel,
            GameObject pfChamber,
            GameObject[] pfRocks,
            string lootSlotName,
            bool chamberCastShadows)
        {
            float groundY = terrain.SampleHeight(new Vector3(mouthPos.x, 0f, mouthPos.z)) + baseY;
            GameObject caveRoot = new GameObject(systemName);
            caveRoot.transform.SetParent(parent, false);
            caveRoot.transform.position = new Vector3(mouthPos.x, groundY, mouthPos.z);
            caveRoot.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            // Carve terrain holes along the tunnel & chamber entry where the terrain slope could intersect the walkable volume
            for (float zStep = 2.0f; zStep <= 20.5f; zStep += 2.0f)
            {
                float halfW = zStep < 10.5f ? 2.2f : 6.2f;
                for (float xStep = -halfW; xStep <= halfW; xStep += 1.8f)
                {
                    Vector3 sampleW = caveRoot.transform.TransformPoint(new Vector3(xStep, 0f, zStep));
                    float terrY = terrain.SampleHeight(new Vector3(sampleW.x, 0f, sampleW.z)) + baseY;
                    if (terrY < groundY + 6.5f)
                    {
                        CarveTerrainHoleAtWorld(terrain, sampleW, radiusCells: 1);
                    }
                }
            }

            PrefabUtility.InstantiatePrefab(pfArch, caveRoot.transform);

            GameObject tunnel = (GameObject)PrefabUtility.InstantiatePrefab(pfTunnel, caveRoot.transform);
            tunnel.transform.localPosition = new Vector3(0f, 0f, 5.0f);

            GameObject chamber = (GameObject)PrefabUtility.InstantiatePrefab(pfChamber, caveRoot.transform);
            chamber.transform.localPosition = new Vector3(0f, 0f, 17.5f);
            chamber.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            // Blend exterior mouth terrain seams with mossy volcanic boulders
            (Vector3 pos, float yaw, int idx)[] boulderSpecs =
            {
                (new Vector3(-4.6f, -0.3f, 0.2f), 25f, 1),
                (new Vector3( 4.6f, -0.3f, 0.4f), -40f, 2),
                (new Vector3(-3.8f,  0.5f, 3.2f), 70f, 0),
                (new Vector3( 3.8f,  0.5f, 3.2f), -15f, 3),
                (new Vector3( 0.0f,  5.6f, 2.2f), 110f, 2),
            };
            foreach (var (bPos, bYaw, bIdx) in boulderSpecs)
            {
                GameObject b = (GameObject)PrefabUtility.InstantiatePrefab(pfRocks[bIdx], caveRoot.transform);
                b.transform.localPosition = bPos;
                b.transform.localRotation = Quaternion.Euler(0f, bYaw, 0f);
            }

            // Faint damp interior lighting (flashlight still essential)
            AddPointLight(caveRoot.transform, "Light_Cave_Tunnel", new Vector3(0f, 3.4f, 5.5f), new Color(0.32f, 0.52f, 0.62f), 1.4f, 10f, castShadows: false, cullDistance: 75f);
            AddPointLight(caveRoot.transform, "Light_Cave_Chamber", new Vector3(0f, 4.6f, 17.5f), new Color(0.28f, 0.68f, 0.56f), 2.2f, 16f, castShadows: chamberCastShadows, cullDistance: 75f);

            // Spawn/Loot Marker Slot
            GameObject slot = new GameObject(lootSlotName);
            slot.transform.SetParent(caveRoot.transform, false);
            slot.transform.localPosition = new Vector3(0f, 0.1f, 21.0f);

            // DiscoveryZone Trigger
            GameObject dzGo = new GameObject($"DiscoveryTrigger_{dzId}");
            dzGo.transform.SetParent(caveRoot.transform, false);
            dzGo.transform.localPosition = new Vector3(0f, 2.5f, 3.0f);
            BoxCollider bc = dzGo.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(9f, 5f, 10f);
            DiscoveryZone dz = dzGo.AddComponent<DiscoveryZone>();
            dz.locationId = dzId;
            dz.displayName = dzTitle;
            dz.zoneType = DiscoveryZoneType.Landmark;
            dz.isDiscovered = false;
        }

        private static void AddPlaneFireEmbers(GameObject planeGo)
        {
            Transform turbine = planeGo.transform.Find("Prop_Plane_TurbineR");
            Vector3 pos = turbine != null ? turbine.localPosition + new Vector3(0f, 0.5f, 0f) : new Vector3(0f, 1.5f, -4f);

            GameObject fx = new GameObject("VFX_Aegis4_FireSparks");
            fx.transform.SetParent(planeGo.transform, false);
            fx.transform.localPosition = pos;

            ParticleSystem ps = fx.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 3.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.28f);
            main.startColor = new Color(1.0f, 0.42f, 0.08f, 0.9f);
            main.maxParticles = 80;
            var em = ps.emission;
            em.rateOverTime = 22f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 25f;
            sh.radius = 0.6f;
            sh.rotation = new Vector3(-90f, 0f, 0f);

            Material sparkMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Mat_PlaneSmokePlume.mat");
            if (sparkMat != null)
            {
                fx.GetComponent<ParticleSystemRenderer>().sharedMaterial = sparkMat;
            }

            AddPointLight(planeGo.transform, "Light_Aegis4_Fire", pos + new Vector3(0f, 0.8f, 0f), new Color(1.0f, 0.45f, 0.12f), 3.5f, 14f, castShadows: true, cullDistance: 75f);
        }

        private static void AddShipHoldLights(GameObject shipGo)
        {
            AddPointLight(shipGo.transform, "Light_ShipHold_Red1", new Vector3(-5.5f, 5.8f, 0f), new Color(1.0f, 0.18f, 0.10f), 3.2f, 16f, castShadows: true, cullDistance: 75f);
            AddPointLight(shipGo.transform, "Light_ShipHold_Red2", new Vector3(5.5f, 5.8f, 0f), new Color(1.0f, 0.22f, 0.12f), 3.2f, 16f, castShadows: false, cullDistance: 75f);
        }

        private static void AddShipMastBeaconAndSeaMist(GameObject shipGo)
        {
            Transform mastPos = shipGo.transform.Find("Hull_Listing_12deg/Ship_Masthead_BeaconPos");
            Vector3 localPos = mastPos != null ? shipGo.transform.InverseTransformPoint(mastPos.position) : new Vector3(-16.2f, 29.8f, -6.2f);

            GameObject beaconGo = AddPointLight(
                shipGo.transform,
                "Light_ShipMast_Distress",
                localPos,
                new Color(1.0f, 0.14f, 0.06f),
                6.5f,
                48f,
                castShadows: false,
                cullDistance: 0f);
            beaconGo.AddComponent<BeaconFlicker>();

            // Subtle sea mist drifting around ship hull & masthead
            GameObject mistGo = new GameObject("VFX_ShipMast_SeaMist");
            mistGo.transform.SetParent(shipGo.transform, false);
            mistGo.transform.localPosition = new Vector3(0f, 6.0f, 0f);
            ParticleSystem ps = mistGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(4.5f, 8.5f);
            main.startColor = new Color(0.76f, 0.87f, 0.92f, 0.11f);
            main.maxParticles = 45;
            var em = ps.emission;
            em.rateOverTime = 4.5f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(44f, 8f, 16f);
            var colVel = ps.velocityOverLifetime;
            colVel.enabled = true;
            colVel.x = -0.35f;

            string mistMatPath = $"{MaterialsDir}/Mat_SeaMist_VFX.mat";
            Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Material mistMat = AssetDatabase.LoadAssetAtPath<Material>(mistMatPath);
            if (mistMat == null)
            {
                mistMat = new Material(pShader);
                AssetDatabase.CreateAsset(mistMat, mistMatPath);
            }
            else if (mistMat.shader != pShader)
            {
                mistMat.shader = pShader;
            }
            Texture2D cloudTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Textures/Terrain/Smoke_SoftCloud.png");
            if (cloudTex != null) mistMat.SetTexture("_BaseMap", cloudTex);
            mistMat.SetColor("_BaseColor", new Color(0.78f, 0.88f, 0.94f, 0.14f));
            mistMat.SetFloat("_Surface", 1f);
            mistMat.SetFloat("_Blend", 0f);
            mistMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mistMat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mistMat);

            mistGo.GetComponent<ParticleSystemRenderer>().sharedMaterial = mistMat;
        }

        private static void PlaceCoastalBreadcrumbs(
            Transform root,
            Terrain terrain,
            float baseY,
            float shoreZ,
            GameObject pfWashedCrate,
            GameObject pfOilDrum,
            GameObject pfLifeRing,
            GameObject pfPierPiling)
        {
            GameObject bcRoot = new GameObject("Coastal_ShipCove_Breadcrumbs");
            bcRoot.transform.SetParent(root, false);

            // Washed-up cargo crates along Cave 2 -> Ship Cove route
            PlaceSimple(pfWashedCrate, bcRoot.transform, terrain, baseY, 762f, 1006f, 0.08f, 28f);
            PlaceSimple(pfWashedCrate, bcRoot.transform, terrain, baseY, 704f, 1029f, 0.10f, -42f);
            PlaceSimple(pfWashedCrate, bcRoot.transform, terrain, baseY, 666f, shoreZ - 2f, 0.08f, 65f);

            // Rusted oil drums
            PlaceSimple(pfOilDrum, bcRoot.transform, terrain, baseY, 742f, 1014f, 0.05f, 15f);
            PlaceSimple(pfOilDrum, bcRoot.transform, terrain, baseY, 682f, 1024f, 0.06f, 110f);
            PlaceSimple(pfOilDrum, bcRoot.transform, terrain, baseY, 660f, shoreZ - 3.5f, 0.05f, -20f);

            // Faded orange life ring resting on beach sand right beside ramp approach
            PlaceSimple(pfLifeRing, bcRoot.transform, terrain, baseY, 655.5f, shoreZ - 1.5f, 0.02f, 40f);

            // 4 rotted pier piling pairs (8 posts) flanking the shallow cove approach on both sides of the ramp
            for (int i = 0; i < 4; i++)
            {
                float pz = (shoreZ - 1.5f) + i * 4.2f;
                float px = (i % 2 == 0) ? 643.5f : 656.5f;
                float py = Mathf.Min(terrain.SampleHeight(new Vector3(px, 0f, pz)) + baseY, 13.15f);
                GameObject p = (GameObject)PrefabUtility.InstantiatePrefab(pfPierPiling, bcRoot.transform);
                p.transform.position = new Vector3(px, py, pz);
                p.transform.rotation = Quaternion.Euler(0f, (i % 2 == 0 ? 12f : -14f), 0f);
            }
        }

        private static GameObject PlaceSimple(
            GameObject prefab,
            Transform parent,
            Terrain terrain,
            float baseY,
            float x,
            float z,
            float sink,
            float yawDeg)
        {
            float gy = terrain.SampleHeight(new Vector3(x, 0f, z)) + baseY;
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.position = new Vector3(x, gy - sink, z);
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            return go;
        }

        private static GameObject AddPointLight(
            Transform parent,
            string name,
            Vector3 localPos,
            Color col,
            float intensity,
            float range,
            bool castShadows = false,
            float cullDistance = 75f)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = castShadows ? LightShadows.Soft : LightShadows.None;

            if (castShadows)
            {
                UniversalAdditionalLightData uld = go.GetComponent<UniversalAdditionalLightData>();
                if (uld == null) uld = go.AddComponent<UniversalAdditionalLightData>();
                SerializedObject uldSo = new SerializedObject(uld);
                SerializedProperty tier = uldSo.FindProperty("m_AdditionalLightsShadowResolutionTier");
                if (tier != null)
                {
                    tier.intValue = 0; // Low (256px) -> <= 64 cubemap tiles in 2048x2048 atlas
                    uldSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            if (cullDistance > 0f)
            {
                DistanceLightCuller culler = go.AddComponent<DistanceLightCuller>();
                culler.Configure(cullDistance);
            }
            return go;
        }

        private static void CleanupDuplicateSceneObjects()
        {
            var scene = EditorSceneManager.GetActiveScene();
            GameObject[] roots = scene.GetRootGameObjects();
            GameObject keptDebug = null;
            Transform landmarksRoot = GameObject.Find("World_Landmarks")?.transform;

            foreach (GameObject go in roots)
            {
                if (go.name == "DEBUG_Landmarks")
                {
                    if (keptDebug == null)
                    {
                        keptDebug = go;
                        keptDebug.SetActive(false);
                    }
                    else
                    {
                        Object.DestroyImmediate(go);
                    }
                }
                else if (go.name == "PF_Landmark_Parachute")
                {
                    if (landmarksRoot != null && landmarksRoot.Find("PF_Landmark_Parachute") != null)
                    {
                        Object.DestroyImmediate(go);
                    }
                    else if (landmarksRoot != null)
                    {
                        go.transform.SetParent(landmarksRoot, true);
                    }
                }
            }
        }

        // ======================================================================
        // 4. VERIFICATION SUITE
        // ======================================================================
        private static void VerifyStage4A(Terrain terrain)
        {
            GameObject root = GameObject.Find("World_Landmarks");
            if (root == null)
            {
                Debug.LogError("[LAST SIGNAL] World_Landmarks missing!");
                return;
            }

            Debug.Log("=== [LAST SIGNAL] Stage 4A Landmark & Walkability Verification ===");

            string[] required =
            {
                "Plane_CaptainLocker", "Plane_CaptainLocker_Door", "Plane_Locker_Keypad",
                "CrewBody_Slot_01", "CrewBody_Slot_02", "CrewBody_Slot_03", "CrewBody_Slot_04",
                "Cave1_LootBackpack_Slot", "Cave2_SecurityOfficer_Slot",
                "Ship_HazmatLocker", "Ship_HazmatLocker_Door",
                "Prop_Ship_Nameplate_Stbd", "Ship_Masthead_BeaconPos",
                "Light_ShipMast_Distress", "VFX_ShipMast_SeaMist", "Coastal_ShipCove_Breadcrumbs"
            };
            var map = new Dictionary<string, Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!map.ContainsKey(t.name)) map[t.name] = t;
            }

            bool allFound = true;
            foreach (string r in required)
            {
                if (map.TryGetValue(r, out Transform t))
                {
                    Debug.Log($"[PASS] Found '{r}' at world {t.position}");
                }
                else
                {
                    Debug.LogError($"[FAIL] Missing Stage 4A part/slot '{r}'!");
                    allFound = false;
                }
            }

            // 1.8m Capsule Clearances
            Physics.SyncTransforms();
            int passCount = 0;
            int failCount = 0;

            Transform plane = root.transform.Find("PF_Landmark_CrashedPlane_Aegis4");
            CheckWaypoints(plane, "Aegis4_Plane", new[]
            {
                ("RearEntry",       new Vector3(-11.0f, 0.37f,  0.0f)),
                ("PortBreach",      new Vector3( -5.3f, 0.37f, -2.0f)),
                ("CabinAft",        new Vector3( -7.5f, 0.37f,  0.0f)),
                ("CabinMid",        new Vector3(  0.0f, 0.37f,  0.0f)),
                ("CaptainLocker",   new Vector3(  5.4f, 0.37f,  0.4f)),
                ("CockpitDoor",     new Vector3(  6.5f, 0.37f,  0.0f)),
                ("CockpitInterior", new Vector3(  8.2f, 0.37f,  0.0f)),
            }, useBlenderAxisFlip: true, ref passCount, ref failCount);

            Transform cave1 = root.transform.Find("Cave1_TheNest");
            CheckWaypoints(cave1, "Cave1_TheNest", new[]
            {
                ("MouthArch",     new Vector3(0.0f, 0.05f,  0.0f)),
                ("TunnelMid",     new Vector3(0.0f, 0.05f,  5.5f)),
                ("ChamberEntry",  new Vector3(0.0f, 0.05f, 10.5f)),
                ("ChamberCenter", new Vector3(0.0f, 0.05f, 17.5f)),
                ("ChamberBack",   new Vector3(0.0f, 0.05f, 21.5f)),
            }, useBlenderAxisFlip: false, ref passCount, ref failCount);

            Transform cave2 = root.transform.Find("Cave2_TheDen");
            CheckWaypoints(cave2, "Cave2_TheDen", new[]
            {
                ("MouthArch",     new Vector3(0.0f, 0.05f,  0.0f)),
                ("TunnelMid",     new Vector3(0.0f, 0.05f,  5.5f)),
                ("ChamberEntry",  new Vector3(0.0f, 0.05f, 10.5f)),
                ("ChamberCenter", new Vector3(0.0f, 0.05f, 17.5f)),
                ("ChamberBack",   new Vector3(0.0f, 0.05f, 21.5f)),
            }, useBlenderAxisFlip: false, ref passCount, ref failCount);

            Transform ship = root.transform.Find("Landmark_SSHorizon");
            CheckWaypoints(ship, "SSHorizon_Hold", new[]
            {
                ("RampFoot",       new Vector3( 0.0f, 0.98f, -16.4f)),
                ("RampMid",        new Vector3( 0.0f, 1.56f, -11.4f)),
                ("RampTop",        new Vector3( 0.0f, 2.15f, -6.5f)),
                ("RampBreach",     new Vector3( 0.0f, 2.22f, -6.0f)),
                ("HoldCenter",     new Vector3( 0.0f, 2.22f,  0.0f)),
                ("HoldWestLane",   new Vector3(-7.8f, 2.22f,  0.0f)),
                ("HoldEastLane",   new Vector3( 7.8f, 2.22f,  0.0f)),
                ("NearHazmatLock", new Vector3( 5.2f, 2.22f,  3.5f)),
            }, useBlenderAxisFlip: true, ref passCount, ref failCount);

            Debug.Log($"=== [LAST SIGNAL] Stage 4A 1.8m Capsule Summary: {passCount} PASS, {failCount} FAIL ===");
            if (allFound && failCount == 0)
            {
                Debug.Log("[LAST SIGNAL] ALL STAGE 4A LANDMARK & CAVE VERIFICATIONS PASSED.");
            }
        }

        private static void CheckWaypoints(
            Transform root,
            string label,
            (string name, Vector3 pos)[] pts,
            bool useBlenderAxisFlip,
            ref int passCount,
            ref int failCount)
        {
            if (root == null)
            {
                failCount++;
                Debug.LogError($"[FAIL] Missing root '{label}'");
                return;
            }

            foreach (var (wpName, rawPos) in pts)
            {
                Vector3 localPos = useBlenderAxisFlip ? new Vector3(-rawPos.x, rawPos.y, -rawPos.z) : rawPos;
                Vector3 worldFloor = root.TransformPoint(localPos);
                Vector3 p0 = worldFloor + new Vector3(0f, 0.42f, 0f);
                Vector3 p1 = worldFloor + new Vector3(0f, 1.48f, 0f);

                bool blocked = Physics.CheckCapsule(p0, p1, 0.35f, ~0, QueryTriggerInteraction.Ignore);
                if (blocked)
                {
                    Collider[] hits = Physics.OverlapCapsule(p0, p1, 0.35f, ~0, QueryTriggerInteraction.Ignore);
                    string hitNames = string.Join(", ", Array.ConvertAll(hits, h => h.gameObject.name));
                    Debug.LogError($"[FAIL] 1.8m Capsule BLOCKED at {label}.{wpName} ({worldFloor}) by: {hitNames}");
                    failCount++;
                }
                else
                {
                    passCount++;
                }
            }
        }

        // ======================================================================
        // TEXTURE & NOISE UTILITIES
        // ======================================================================
        private static Color32[] ComputeNormalMap(float[,] hf, int size, float strength)
        {
            Color32[] normalPx = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;
                    float dx = (hf[y, xp] - hf[y, xm]) * strength;
                    float dy = (hf[yp, x] - hf[ym, x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    normalPx[y * size + x] = new Color32(
                        (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f),
                        255);
                }
            }
            return normalPx;
        }

        private static float PeriodicFbm(float u, float v, int basePeriod, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            int period = basePeriod;
            for (int o = 0; o < octaves; o++)
            {
                sum += PeriodicValueNoise(u, v, period, seed + o * 53) * amp;
                norm += amp;
                amp *= 0.5f;
                period *= 2;
            }
            return sum / norm;
        }

        private static float PeriodicValueNoise(float u, float v, int period, int seed)
        {
            float fx = u * period, fy = v * period;
            int ix0 = Mathf.FloorToInt(fx) % period;
            int iy0 = Mathf.FloorToInt(fy) % period;
            if (ix0 < 0) ix0 += period;
            if (iy0 < 0) iy0 += period;
            int ix1 = (ix0 + 1) % period;
            int iy1 = (iy0 + 1) % period;
            float tx = fx - Mathf.Floor(fx);
            float ty = fy - Mathf.Floor(fy);
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            return Mathf.Lerp(
                Mathf.Lerp(Hash01(ix0, iy0, seed), Hash01(ix1, iy0, seed), tx),
                Mathf.Lerp(Hash01(ix0, iy1, seed), Hash01(ix1, iy1, seed), tx),
                ty);
        }

        private static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00FFFFFFu) / 16777215f;
            }
        }

        private static void SavePng(string path, Color32[] pixels, int w, int h, bool linear)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false, linear);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void ConfigureTex(string assetPath, bool isNormal, bool isLinear)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            bool dirty = false;
            TextureImporterType targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != targetType) { importer.textureType = targetType; dirty = true; }
            if (importer.sRGBTexture != !isLinear) { importer.sRGBTexture = !isLinear; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Repeat) { importer.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
            if (dirty) importer.SaveAndReimport();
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
