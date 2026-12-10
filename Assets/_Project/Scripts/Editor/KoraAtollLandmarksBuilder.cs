using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.World;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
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
            "Rock_Arch_", "Catwalk_", "Lintel_", "Sill_", "Fabric_", "Debris_"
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

            // 2. Remap all 7 Landmark, Breadcrumb & Debris FBXs
            string[] fbxNames =
            {
                "Landmark_Parachute_Landing.fbx",
                "Landmark_CrashedPlane_Aegis4.fbx",
                "Landmark_Cave_ModularKit.fbx",
                "Landmark_AbandonedShip_SSHorizon.fbx",
                "Landmark_Exploration_Props.fbx",
                "Landmark_Coastal_Breadcrumbs.fbx",
                "Landmark_Aegis4_CrashDebris.fbx"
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
                out GameObject pfCaveMouth,
                out GameObject pfCaveTunnel,
                out GameObject pfCaveChamber,
                out GameObject[] pfCliffBoulders);

            BuildExplorationPrefabs(
                out GameObject pfBeacon,
                out GameObject pfTruck,
                out GameObject pfCamp);

            BuildCoastalBreadcrumbPrefabs(
                out GameObject pfWashedCrate,
                out GameObject pfOilDrum,
                out GameObject pfLifeRing,
                out GameObject pfPierPiling);

            BuildAegis4DebrisPrefabs(out GameObject[] pfCrashDebris);

            // 4. Assemble in KoraAtoll.unity & Clean Hierarchy
            Terrain terrain = GameObject.Find("KoraAtoll_Terrain")?.GetComponent<Terrain>();
            if (terrain == null)
            {
                Debug.LogError("[LAST SIGNAL] KoraAtoll_Terrain not found in scene!");
                return;
            }

            RestoreBaseHeightmapAroundCaves(terrain);
            ResetTerrainHoles(terrain.terrainData);
            AssembleWorldLandmarks(
                terrain, pfParachute, pfPlane, pfShip,
                pfCaveMouth, pfCaveTunnel, pfCaveChamber, pfCliffBoulders,
                pfBeacon, pfTruck, pfCamp,
                pfWashedCrate, pfOilDrum, pfLifeRing, pfPierPiling,
                pfCrashDebris);
            CleanupDuplicateSceneObjects();
            EditorUtility.SetDirty(terrain.terrainData);
            AssetDatabase.SaveAssets();
            BakeWorldNavMeshInScene();

            // 5. Verify Interactive Parts, Zero Protruding Cave Shell & 1.8m Capsule Clearances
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

            // Aegis-4 Research Livery Material
            string liveryTexPath = $"{TexturesDir}/Plane_Aegis4Livery_Albedo.png";
            ConfigureTex(liveryTexPath, isNormal: false, isLinear: false);
            string liveryMatPath = $"{MaterialsDir}/Mat_Plane_Livery.mat";
            Material liveryMat = AssetDatabase.LoadAssetAtPath<Material>(liveryMatPath);
            if (liveryMat == null)
            {
                liveryMat = new Material(litShader);
                AssetDatabase.CreateAsset(liveryMat, liveryMatPath);
            }
            else if (liveryMat.shader != litShader) liveryMat.shader = litShader;
            liveryMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(liveryTexPath));
            liveryMat.SetColor("_BaseColor", Color.white);
            liveryMat.SetFloat("_Metallic", 0.28f);
            liveryMat.SetFloat("_Smoothness", 0.30f);
            EditorUtility.SetDirty(liveryMat);
            dict["Mat_Plane_Livery"] = liveryMat;

            // Cockpit Gauge / Emergency Strip Subtle Emissive
            string cockpitEmPath = $"{MaterialsDir}/Mat_Emissive_Cockpit.mat";
            Material cockpitEm = AssetDatabase.LoadAssetAtPath<Material>(cockpitEmPath);
            if (cockpitEm == null)
            {
                cockpitEm = new Material(litShader);
                AssetDatabase.CreateAsset(cockpitEm, cockpitEmPath);
            }
            cockpitEm.SetColor("_BaseColor", new Color(1.0f, 0.30f, 0.12f));
            cockpitEm.SetColor("_EmissionColor", new Color(1.0f, 0.28f, 0.08f) * 2.6f);
            cockpitEm.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(cockpitEm);
            dict["Mat_Emissive_Cockpit"] = cockpitEm;

            // Matte Dark Rubber Tires & Yoke Grips
            string rubberPath = $"{MaterialsDir}/Mat_Rubber_Dark.mat";
            Material rubberMat = AssetDatabase.LoadAssetAtPath<Material>(rubberPath);
            if (rubberMat == null)
            {
                rubberMat = new Material(litShader);
                AssetDatabase.CreateAsset(rubberMat, rubberPath);
            }
            rubberMat.SetColor("_BaseColor", new Color(0.09f, 0.09f, 0.10f));
            rubberMat.SetFloat("_Metallic", 0.0f);
            rubberMat.SetFloat("_Smoothness", 0.20f);
            EditorUtility.SetDirty(rubberMat);
            dict["Mat_Rubber_Dark"] = rubberMat;

            // Reuse shared Building materials if present
            Material hazard = AssetDatabase.LoadAssetAtPath<Material>($"{BuildingMatsDir}/Mat_Hazard_YellowBlack.mat");
            if (hazard != null) dict["Mat_Hazard_YellowBlack"] = hazard;
            Material glass = AssetDatabase.LoadAssetAtPath<Material>($"{BuildingMatsDir}/Mat_Glass_Shattered.mat");
            if (glass != null) dict["Mat_Glass_Shattered"] = glass;
            Material steelDark = AssetDatabase.LoadAssetAtPath<Material>($"{BuildingMatsDir}/Mat_Steel_Dark.mat");
            if (steelDark != null) dict["Mat_Steel_Dark"] = steelDark;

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

            if (prefabName == "PF_Landmark_CrashedPlane_Aegis4")
            {
                AddPlaneColliders(inst);
                GameObject dzInt = new GameObject("DZ_Aegis4_Interior");
                dzInt.transform.SetParent(inst.transform, false);
                dzInt.transform.localPosition = new Vector3(-0.8f, 1.75f, 0f);
                BoxCollider bcInt = dzInt.AddComponent<BoxCollider>();
                bcInt.isTrigger = true;
                bcInt.size = new Vector3(21.6f, 2.7f, 3.1f);
                DiscoveryZone dz = dzInt.AddComponent<DiscoveryZone>();
                dz.locationId = "DZ_Aegis4_Interior";
                dz.displayName = "Aegis-4 Cabin & Cockpit";
                dz.zoneType = DiscoveryZoneType.Building;
                dz.isDiscovered = false;
            }
            else
            {
                AddLandmarkColliders(inst);
            }
            if (!string.IsNullOrEmpty(discoveryId))
            {
                AttachDiscoveryTrigger(inst, discoveryId, discoveryTitle, triggerSize);
            }

            string path = $"{PrefabsDir}/{prefabName}.prefab";
            GameObject pf = PrefabUtility.SaveAsPrefabAsset(inst, path);
            Object.DestroyImmediate(inst);
            return pf;
        }

        private static void AddPlaneColliders(GameObject root)
        {
            // Clean non-blocking BoxColliders in PF_Landmark_CrashedPlane_Aegis4 local Unity coords
            // (Blender +X Nose -> Unity -X, Blender +Y Stbd -> Unity -Z, Blender +Z Up -> Unity +Y)
            AddBoxCol(root, new Vector3(-0.7f, 0.21f, 0.0f), new Vector3(21.4f, 0.42f, 3.24f)); // Cabin & Cockpit floor top Y=0.42
            AddBoxCol(root, new Vector3( 8.08f, 1.65f,  1.92f), new Vector3( 3.85f, 2.40f, 0.36f)); // Port Wall Aft (leaves Breach X in [2.05, 6.15] open!)
            AddBoxCol(root, new Vector3(-3.08f, 1.65f,  1.92f), new Vector3(10.25f, 2.40f, 0.36f)); // Port Wall Fwd
            AddBoxCol(root, new Vector3(-0.90f, 1.65f, -1.92f), new Vector3(18.20f, 2.40f, 0.36f)); // Starboard Wall
            AddBoxCol(root, new Vector3(-0.90f, 3.28f,  0.00f), new Vector3(18.20f, 0.40f, 3.20f)); // Cabin Roof (bottom Y=3.08)

            // Cockpit Walls, Roof & Nose Cap (Blender X 8.2..12.6 -> Unity X -12.6..-8.2)
            AddBoxCol(root, new Vector3(-10.4f, 1.50f,  1.55f), new Vector3(4.4f, 2.20f, 0.36f));
            AddBoxCol(root, new Vector3(-10.4f, 1.50f, -1.55f), new Vector3(4.4f, 2.20f, 0.36f));
            AddBoxCol(root, new Vector3(-10.4f, 2.95f,  0.00f), new Vector3(4.4f, 0.40f, 2.80f));
            AddBoxCol(root, new Vector3(-12.8f, 1.40f,  0.00f), new Vector3(0.9f, 2.20f, 2.60f));

            // Child Ramps, Bulkhead, Seats (along outer walls), Wings, Tail, Lockers, Engines
            string[] planeChildPrefixes =
            {
                "Ramp_", "Wall_Plane_Cockpit", "Lintel_Plane_Cockpit",
                "Seat_Plane_", "Crate_Plane_", "Prop_OverheadBin_",
                "Prop_Plane_CockpitConsole", "Prop_CockpitPedestal",
                "Plane_CaptainLocker", "Wing_Plane_", "Prop_Plane_Turbine",
                "Prop_Gear_", "Trim_Plane_Tail"
            };
            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                string n = mf.gameObject.name;
                bool match = false;
                foreach (string p in planeChildPrefixes)
                {
                    if (n.StartsWith(p, StringComparison.Ordinal)) { match = true; break; }
                }
                if (!match) continue;
                BoxCollider bc = mf.gameObject.GetComponent<BoxCollider>();
                if (bc == null) bc = mf.gameObject.AddComponent<BoxCollider>();
                bc.center = mf.sharedMesh.bounds.center;
                bc.size = mf.sharedMesh.bounds.size;
            }
        }

        private static void BuildAegis4DebrisPrefabs(out GameObject[] debrisPrefabs)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/Landmark_Aegis4_CrashDebris.fbx");
            GameObject tmp = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            try
            {
                debrisPrefabs = new[]
                {
                    ExtractKit(tmp.transform, "Kit_Debris_TornHullPlate",   "PF_Debris_TornHullPlate"),
                    ExtractKit(tmp.transform, "Kit_Debris_SnappedStump",    "PF_Debris_SnappedStump"),
                    ExtractKit(tmp.transform, "Kit_Debris_CargoCrate",      "PF_Debris_CargoCrate"),
                    ExtractKit(tmp.transform, "Kit_Debris_LandingWheel",    "PF_Debris_LandingWheel"),
                    ExtractKit(tmp.transform, "Kit_Debris_BurningWingFrag", "PF_Debris_BurningWingFrag"),
                };
            }
            finally
            {
                Object.DestroyImmediate(tmp);
            }
        }

        private static void BuildCaveKitPrefabs(
            out GameObject pfMouth,
            out GameObject pfTunnel,
            out GameObject pfChamber,
            out GameObject[] pfCliffBoulders)
        {
            string[] obsoletePrefabs =
            {
                "PF_Cave_EntranceArch", "PF_Cave_Tunnel_Straight", "PF_Cave_Tunnel_Curve",
                "PF_Cave_Chamber_Arena", "PF_Rock_Volcanic_01", "PF_Rock_Volcanic_02",
                "PF_Rock_Volcanic_03", "PF_Rock_Volcanic_04"
            };
            foreach (string oldName in obsoletePrefabs)
            {
                string oldPath = $"{PrefabsDir}/{oldName}.prefab";
                if (File.Exists(oldPath))
                {
                    AssetDatabase.DeleteAsset(oldPath);
                }
            }

            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/Landmark_Cave_ModularKit.fbx");
            GameObject tmp = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            try
            {
                pfMouth = ExtractKit(tmp.transform, "Kit_Cave_OrganicMouth", "PF_Cave_OrganicMouth");
                pfTunnel = ExtractKit(tmp.transform, "Kit_Cave_OrganicTunnel", "PF_Cave_OrganicTunnel");
                pfChamber = ExtractKit(tmp.transform, "Kit_Cave_OrganicChamber", "PF_Cave_OrganicChamber");
                pfCliffBoulders = new GameObject[4];
                for (int i = 0; i < 4; i++)
                {
                    pfCliffBoulders[i] = ExtractKit(tmp.transform, $"Kit_CliffBoulders_Large_0{i + 1}", $"PF_CliffBoulder_Large_0{i + 1}");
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
            if (prefabName.StartsWith("PF_Cave_", StringComparison.Ordinal) ||
                prefabName.StartsWith("PF_CliffBoulder_", StringComparison.Ordinal))
            {
                AddCaveColliders(wrapper, prefabName);
            }
            else
            {
                AddLandmarkColliders(wrapper);
            }

            string path = $"{PrefabsDir}/{prefabName}.prefab";
            GameObject pf = PrefabUtility.SaveAsPrefabAsset(wrapper, path);
            Object.DestroyImmediate(wrapper);
            return pf;
        }

        private static void AddCaveColliders(GameObject wrapper, string prefabName)
        {
            if (prefabName.StartsWith("PF_CliffBoulder_", StringComparison.Ordinal))
            {
                foreach (MeshFilter mf in wrapper.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.convex = true;
                }
                return;
            }

            if (prefabName == "PF_Cave_OrganicMouth")
            {
                AddBoxCol(wrapper, new Vector3(0f, -0.25f, 0.5f), new Vector3(7.6f, 0.5f, 6.2f));
                AddBoxCol(wrapper, new Vector3(-4.4f, 3.0f, 0.2f), new Vector3(2.0f, 6.4f, 6.2f));
                AddBoxCol(wrapper, new Vector3(4.4f, 3.0f, 0.2f), new Vector3(2.0f, 6.4f, 6.2f));
                AddBoxCol(wrapper, new Vector3(0f, 5.5f, 0.1f), new Vector3(9.4f, 1.8f, 6.4f));
                return;
            }

            if (prefabName == "PF_Cave_OrganicTunnel")
            {
                for (int i = 0; i < 9; i++)
                {
                    float zc = -0.2f + i * 1.80f;
                    float t = Mathf.Clamp01(zc / 14.0f);
                    float cx = -2.55f * Mathf.Sin(Mathf.PI * t);
                    AddBoxCol(wrapper, new Vector3(cx, -0.25f, zc), new Vector3(6.2f, 0.5f, 2.25f));
                    AddBoxCol(wrapper, new Vector3(cx - 3.65f, 2.4f, zc), new Vector3(1.8f, 5.2f, 2.25f));
                    AddBoxCol(wrapper, new Vector3(cx + 3.65f, 2.4f, zc), new Vector3(1.8f, 5.2f, 2.25f));
                    AddBoxCol(wrapper, new Vector3(cx, 5.35f, zc), new Vector3(8.8f, 1.6f, 2.25f));
                }
                return;
            }

            if (prefabName == "PF_Cave_OrganicChamber")
            {
                // Flat walkable combat floor + vaulted ceiling cap
                AddBoxCol(wrapper, new Vector3(0f, -0.25f, 9.2f), new Vector3(22.4f, 0.5f, 20.6f));
                AddBoxCol(wrapper, new Vector3(0f, 7.65f, 8.9f), new Vector3(22.4f, 1.3f, 20.4f));

                // Oval perimeter wall BoxColliders leaving entry throat (|x| < 4.4, z < 1.2) open
                const int ringCount = 14;
                for (int i = 0; i < ringCount; i++)
                {
                    float a = (2f * Mathf.PI * i) / ringCount;
                    float wx = 11.2f * Mathf.Cos(a);
                    float wz = 8.9f + 10.1f * Mathf.Sin(a);
                    if (wz < 1.3f && Mathf.Abs(wx) < 4.5f) continue;
                    GameObject wallSeg = new GameObject($"Col_ChamberWall_{i:00}");
                    wallSeg.transform.SetParent(wrapper.transform, false);
                    wallSeg.transform.localPosition = new Vector3(wx, 3.6f, wz);
                    Vector3 radial = new Vector3(wx, 0f, wz - 8.9f).normalized;
                    wallSeg.transform.localRotation = Quaternion.LookRotation(radial, Vector3.up);
                    BoxCollider bc = wallSeg.AddComponent<BoxCollider>();
                    bc.size = new Vector3(5.8f, 7.6f, 2.0f);
                }

                // Flanking entry cheeks + throat brow lintel
                AddBoxCol(wrapper, new Vector3(-4.4f, 3.4f, 0.2f), new Vector3(2.0f, 6.8f, 3.2f));
                AddBoxCol(wrapper, new Vector3(4.4f, 3.4f, 0.2f), new Vector3(2.0f, 6.8f, 3.2f));
                AddBoxCol(wrapper, new Vector3(0f, 5.8f, 0.2f), new Vector3(8.4f, 2.4f, 3.2f));

                // Compact BoxColliders on the 2 natural basalt cover pillars
                foreach (MeshFilter mf in wrapper.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null || !mf.gameObject.name.StartsWith("Pillar_Cave_", StringComparison.Ordinal)) continue;
                    Vector3 worldC = mf.transform.TransformPoint(mf.sharedMesh.bounds.center);
                    Vector3 localC = wrapper.transform.InverseTransformPoint(worldC);
                    AddBoxCol(wrapper, new Vector3(localC.x, 3.5f, localC.z), new Vector3(1.65f, 7.0f, 1.65f));
                }
            }
        }

        private static void AddBoxCol(GameObject host, Vector3 center, Vector3 size)
        {
            BoxCollider bc = host.AddComponent<BoxCollider>();
            bc.center = center;
            bc.size = size;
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
            GameObject pfPierPiling,
            GameObject[] pfCrashDebris)
        {
            GameObject existing = GameObject.Find("World_Landmarks");
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject root = new GameObject("World_Landmarks");
            float baseY = terrain.transform.position.y;

            // 1. Parachute Landing Snag near (606, 18, 174)
            PlaceSimple(pfParachute, root.transform, terrain, baseY, 606f, 174f, sink: 0.05f, yawDeg: 25f);

            // 2. Mountain Overlook Survey Beacon on rim (605, 128, 443)
            PlaceSimple(pfBeacon, root.transform, terrain, baseY, 605f, 443f, sink: 0.15f, yawDeg: -30f);

            // 3. Crashed Plane Aegis-4 at (260, 42, 580) + 85m Crash Skid Scar & 110m+ Smoke Plume
            GameObject planeGo = PlaceSimple(pfPlane, root.transform, terrain, baseY, 260f, 580f, sink: 0.0f, yawDeg: 24f);
            AddPlaneAtmosphereAndLights(planeGo);
            UpgradeAegis4SmokePlume(planeGo);
            DressAegis4CrashScar(root.transform, terrain, baseY, pfCrashDebris);
            EnsureAegis4CrashSiteTrigger(terrain, baseY);

            // 4. Cave 1 (The Nest) at (950, 36, 840) plunged deep uphill into the 92m ridge
            AssembleCaveSystem(
                terrain, root.transform, baseY,
                "Cave1_TheNest", "BLDG_Cave1_TheNest", "Cave 1 (The Nest)",
                new Vector3(950f, 36f, 840f),
                pfCaveArch, pfCaveTunnel, pfCaveChamber, pfRocks,
                "Cave1_LootBackpack_Slot", "Vol_Cave1_Darkness");

            // 5. Cave 2 (The Den) at (830, 34, 970) plunged deep uphill into the 92m ridge
            AssembleCaveSystem(
                terrain, root.transform, baseY,
                "Cave2_TheDen", "BLDG_Cave2_TheDen", "Cave 2 (The Den)",
                new Vector3(830f, 34f, 970f),
                pfCaveArch, pfCaveTunnel, pfCaveChamber, pfRocks,
                "Cave2_SecurityOfficer_Slot", "Vol_Cave2_Darkness");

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
            Terrain terrain,
            Transform parent,
            float baseY,
            string systemName,
            string dzId,
            string dzTitle,
            Vector3 mouthPos,
            GameObject pfMouth,
            GameObject pfTunnel,
            GameObject pfChamber,
            GameObject[] pfCliffBoulders,
            string lootSlotName,
            string volumeName)
        {
            float groundY = terrain.SampleHeight(new Vector3(mouthPos.x, 0f, mouthPos.z)) + baseY;

            // Compute uphill terrain gradient vector (24 azimuths across r = 25m, 40m, 55m, 72m)
            // weighted by squared elevation gain (delta*delta/r) so the 92m mountain peak dominates
            Vector2 gradSum = Vector2.zero;
            float[] sampleRadii = { 25f, 40f, 55f, 72f };
            for (int a = 0; a < 24; a++)
            {
                float rad = (2f * Mathf.PI * a) / 24f;
                Vector2 dir = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
                foreach (float r in sampleRadii)
                {
                    float sx = mouthPos.x + dir.x * r;
                    float sz = mouthPos.z + dir.y * r;
                    float hy = terrain.SampleHeight(new Vector3(sx, 0f, sz)) + baseY;
                    float delta = hy - groundY;
                    if (delta > 0f) gradSum += dir * ((delta * delta) / r);
                }
            }
            Vector3 uphillDir = gradSum.sqrMagnitude > 1e-5f
                ? new Vector3(gradSum.x, 0f, gradSum.y).normalized
                : Vector3.forward;
            float uphillYaw = Mathf.Atan2(uphillDir.x, uphillDir.z) * Mathf.Rad2Deg;
            Debug.Log($"[LAST SIGNAL] {systemName} uphill gradient azimuth = {uphillYaw:F1} deg (dir={uphillDir})");

            GameObject caveRoot = new GameObject(systemName);
            caveRoot.transform.SetParent(parent, false);
            caveRoot.transform.position = new Vector3(mouthPos.x, groundY, mouthPos.z);
            caveRoot.transform.rotation = Quaternion.LookRotation(uphillDir, Vector3.up);

            // Instantiate organic volcanic cave pieces extending deep along +Z uphill
            PrefabUtility.InstantiatePrefab(pfMouth, caveRoot.transform);

            GameObject tunnel = (GameObject)PrefabUtility.InstantiatePrefab(pfTunnel, caveRoot.transform);
            tunnel.transform.localPosition = new Vector3(0f, 0f, 2.0f);

            GameObject chamber = (GameObject)PrefabUtility.InstantiatePrefab(pfChamber, caveRoot.transform);
            chamber.transform.localPosition = new Vector3(0f, 0f, 16.0f);

            // Sculpt natural canyon-wrapped volcanic hillside seamlessly over tunnel & chamber
            SculptCliffCoverOverCave(terrain, baseY, groundY, caveRoot.transform, systemName);

            // Minimal terrain holes ONLY inside recessed cave mouth entry
            CarveRecessedCaveMouthHoles(terrain, baseY, groundY, caveRoot.transform);

            // Paint volcanic cliff rock & shaded forest floor onto surrounding cliff/apron splatmap
            PaintCaveCliffSplatmap(terrain, caveRoot.transform, Mathf.Abs(mouthPos.x));

            // Prune stray terrain trees directly inside mouth doorway/approach
            PruneTreesNearCaveMouth(terrain, new Vector3(mouthPos.x, groundY, mouthPos.z), caveRoot.transform);

            // Cluster large fractured cliff boulders + dark-tinted ZNS rocks, trees, shrubs & ferns
            DressCaveEntranceFoliageAndBoulders(caveRoot.transform, terrain, baseY, groundY, pfCliffBoulders);

            // Dark cavern lighting (no shadow casting -> 0 shadow atlas warnings; torch essential)
            AddPointLight(caveRoot.transform, "Light_Cave_EntranceFill", new Vector3(0f, 3.3f, 3.8f), new Color(0.30f, 0.44f, 0.54f), 0.75f, 8.0f, castShadows: false, cullDistance: 65f);
            AddPointLight(caveRoot.transform, "Light_Cave_ChamberFaint", new Vector3(-2.55f, 3.8f, 9.0f), new Color(0.20f, 0.32f, 0.38f), 0.35f, 9.0f, castShadows: false, cullDistance: 65f);
            AddPointLight(caveRoot.transform, "Light_Cave_ArenaDim", new Vector3(0f, 5.8f, 24.5f), new Color(0.18f, 0.30f, 0.36f), 0.45f, 14.0f, castShadows: false, cullDistance: 65f);

            // Align local darkness post-processing volume & ensure -2.2 exposure
            VolumeProfile caveProf = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Project/Terrain/VolProfile_CaveDarkness.asset");
            if (caveProf != null && caveProf.TryGet(out ColorAdjustments caveAdj))
            {
                caveAdj.postExposure.overrideState = true;
                caveAdj.postExposure.value = -2.2f;
                EditorUtility.SetDirty(caveProf);
            }
            GameObject volObj = GameObject.Find($"World_LocalAtmosphere/{volumeName}");
            if (volObj != null)
            {
                volObj.transform.position = caveRoot.transform.TransformPoint(new Vector3(0f, 3.8f, 19.0f));
                volObj.transform.rotation = caveRoot.transform.rotation;
                BoxCollider volCol = volObj.GetComponent<BoxCollider>();
                if (volCol != null) volCol.size = new Vector3(24f, 10f, 36f);
                EditorUtility.SetDirty(volObj);
            }

            // Spawn/Loot Marker Slot deep inside rear chamber
            GameObject slot = new GameObject(lootSlotName);
            slot.transform.SetParent(caveRoot.transform, false);
            slot.transform.localPosition = new Vector3(0f, 0.1f, 30.5f);

            // DiscoveryZone Trigger
            GameObject dzGo = new GameObject($"DiscoveryTrigger_{dzId}");
            dzGo.transform.SetParent(caveRoot.transform, false);
            dzGo.transform.localPosition = new Vector3(0f, 2.5f, 3.0f);
            BoxCollider bc = dzGo.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(8.5f, 5.5f, 9.0f);
            DiscoveryZone dz = dzGo.AddComponent<DiscoveryZone>();
            dz.locationId = dzId;
            dz.displayName = dzTitle;
            dz.zoneType = DiscoveryZoneType.Landmark;
            dz.isDiscovered = false;
        }

        private static void RestoreBaseHeightmapAroundCaves(Terrain terrain)
        {
            const string rawPath = "Assets/_Project/Terrain/KoraAtoll_Heightmap.raw";
            if (!File.Exists(rawPath)) return;

            byte[] bytes = File.ReadAllBytes(rawPath);
            TerrainData data = terrain.terrainData;
            int res = data.heightmapResolution;
            if (bytes.Length != res * res * 2) return;

            Vector3 tPos = terrain.transform.position;
            Vector2[] centers = { new Vector2(950f, 840f), new Vector2(830f, 970f) };
            const float radius = 72f;

            foreach (Vector2 c in centers)
            {
                int x0 = Mathf.Clamp(Mathf.FloorToInt(((c.x - radius - tPos.x) / data.size.x) * (res - 1)), 0, res - 1);
                int x1 = Mathf.Clamp(Mathf.CeilToInt(((c.x + radius - tPos.x) / data.size.x) * (res - 1)), 0, res - 1);
                int z0 = Mathf.Clamp(Mathf.FloorToInt(((c.y - radius - tPos.z) / data.size.z) * (res - 1)), 0, res - 1);
                int z1 = Mathf.Clamp(Mathf.CeilToInt(((c.y + radius - tPos.z) / data.size.z) * (res - 1)), 0, res - 1);
                int w = x1 - x0 + 1;
                int h = z1 - z0 + 1;

                float[,] patch = data.GetHeights(x0, z0, w, h);
                for (int iz = 0; iz < h; iz++)
                {
                    int gz = z0 + iz;
                    float wz = tPos.z + (gz / (float)(res - 1)) * data.size.z;
                    for (int ix = 0; ix < w; ix++)
                    {
                        int gx = x0 + ix;
                        float wx = tPos.x + (gx / (float)(res - 1)) * data.size.x;
                        if (Vector2.Distance(new Vector2(wx, wz), c) > radius) continue;
                        int idx = (gz * res + gx) * 2;
                        ushort val = (ushort)(bytes[idx] | (bytes[idx + 1] << 8));
                        patch[iz, ix] = val / 65535f;
                    }
                }
                data.SetHeights(x0, z0, patch);
            }
        }

        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static void SculptCliffCoverOverCave(Terrain terrain, float baseY, float groundY, Transform caveRoot, string systemName)
        {
            TerrainData data = terrain.terrainData;
            int res = data.heightmapResolution;
            Vector3 tPos = terrain.transform.position;

            // World AABB around cave footprint + 30m skirt
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            Vector3[] corners =
            {
                caveRoot.TransformPoint(new Vector3(-46f, 0f, -8f)),
                caveRoot.TransformPoint(new Vector3( 46f, 0f, -8f)),
                caveRoot.TransformPoint(new Vector3(-46f, 0f, 62f)),
                caveRoot.TransformPoint(new Vector3( 46f, 0f, 62f)),
            };
            foreach (Vector3 c in corners)
            {
                minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x);
                minZ = Mathf.Min(minZ, c.z); maxZ = Mathf.Max(maxZ, c.z);
            }

            int x0 = Mathf.Clamp(Mathf.FloorToInt(((minX - tPos.x) / data.size.x) * (res - 1)), 0, res - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(((maxX - tPos.x) / data.size.x) * (res - 1)), 0, res - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(((minZ - tPos.z) / data.size.z) * (res - 1)), 0, res - 1);
            int z1 = Mathf.Clamp(Mathf.CeilToInt(((maxZ - tPos.z) / data.size.z) * (res - 1)), 0, res - 1);
            int w = x1 - x0 + 1;
            int h = z1 - z0 + 1;

            float[,] heights = data.GetHeights(x0, z0, w, h);
            float seedOff = Mathf.Abs(caveRoot.position.x) * 0.13f;

            for (int iz = 0; iz < h; iz++)
            {
                float wz = tPos.z + ((z0 + iz) / (float)(res - 1)) * data.size.z;
                for (int ix = 0; ix < w; ix++)
                {
                    float wx = tPos.x + ((x0 + ix) / (float)(res - 1)) * data.size.x;
                    Vector3 loc = caveRoot.InverseTransformPoint(new Vector3(wx, groundY, wz));
                    float absX = Mathf.Abs(loc.x);

                    // Keep approach trail in front of mouth (|lx| <= 4.8, lz < 1.2) completely untouched,
                    // while wrapping flanking cliff shoulders forward around the mouth cheeks (-3.5..+1.2)
                    if (loc.z < 1.2f && absX <= 4.8f) continue;

                    float cheekWrap = SmoothStep01(4.8f, 9.5f, absX);
                    float zStart = Mathf.Lerp(1.2f, -3.5f, cheekWrap);
                    if (loc.z < zStart) continue;

                    float coreHalfW = loc.z < 10.5f ? 7.0f : Mathf.Lerp(7.0f, 14.5f, SmoothStep01(10.5f, 16.5f, loc.z));
                    float frontMask = SmoothStep01(zStart, zStart + 4.4f, loc.z);
                    float backMask = 1.0f - SmoothStep01(34.0f, 58.0f, loc.z);
                    float latMask = 1.0f - SmoothStep01(coreHalfW, coreHalfW + 30.0f, absX);
                    float env = frontMask * backMask * latMask;
                    if (env <= 0.001f) continue;

                    float existingY = baseY + heights[iz, ix] * data.size.y;
                    float chamberCore = SmoothStep01(8.0f, 18.0f, loc.z) * (1.0f - SmoothStep01(32.0f, 48.0f, loc.z));
                    float ridgeNoise = (Mathf.PerlinNoise(wx * 0.055f + seedOff, wz * 0.055f) - 0.30f) * 4.5f
                                     + (Mathf.PerlinNoise(wx * 0.14f, wz * 0.14f) - 0.5f) * 2.0f;
                    // Monotonic upward cliff slope into the 92m ridge (eliminates horizontal flat shelf)
                    float slopeRise = 10.8f + 0.36f * Mathf.Clamp(loc.z, 0f, 38f) + 3.5f * chamberCore + Mathf.Max(0f, ridgeNoise);
                    float targetY = groundY + slopeRise;
                    float blendedY = Mathf.Lerp(existingY, targetY, env);
                    if (blendedY > existingY)
                    {
                        heights[iz, ix] = Mathf.Clamp01((blendedY - baseY) / data.size.y);
                    }
                }
            }
            data.SetHeights(x0, z0, heights);
        }

        private static void CarveRecessedCaveMouthHoles(Terrain terrain, float baseY, float groundY, Transform caveRoot)
        {
            TerrainData data = terrain.terrainData;
            int res = data.holesResolution;
            Vector3 tPos = terrain.transform.position;
            float cellW = data.size.x / res;
            float cellZ = data.size.z / res;

            // Sample tight grid inside recessed cave mouth throat
            for (float lz = 1.45f; lz <= 5.20f; lz += 0.50f)
            {
                for (float lx = -2.55f; lx <= 2.55f; lx += 0.50f)
                {
                    Vector3 wp = caveRoot.TransformPoint(new Vector3(lx, 0f, lz));
                    float terrY = terrain.SampleHeight(new Vector3(wp.x, 0f, wp.z)) + baseY;
                    if (terrY > groundY + 0.12f && terrY < groundY + 4.85f)
                    {
                        int hx = Mathf.Clamp(Mathf.FloorToInt((wp.x - tPos.x) / cellW), 0, res - 1);
                        int hz = Mathf.Clamp(Mathf.FloorToInt((wp.z - tPos.z) / cellZ), 0, res - 1);
                        data.SetHoles(hx, hz, new[,] { { false } });
                    }
                }
            }
        }

        private static void PaintCaveCliffSplatmap(Terrain terrain, Transform caveRoot, float seed)
        {
            TerrainData data = terrain.terrainData;
            if (data.alphamapLayers < 5) return; // 0:Sand, 1:Trail, 2:JungleFloor, 3:MossGrass, 4:VolcanicRock
            int aRes = data.alphamapResolution;
            Vector3 tPos = terrain.transform.position;

            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            Vector3[] corners =
            {
                caveRoot.TransformPoint(new Vector3(-26f, 0f, -14f)),
                caveRoot.TransformPoint(new Vector3( 26f, 0f, -14f)),
                caveRoot.TransformPoint(new Vector3(-26f, 0f,  46f)),
                caveRoot.TransformPoint(new Vector3( 26f, 0f,  46f)),
            };
            foreach (Vector3 c in corners)
            {
                minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x);
                minZ = Mathf.Min(minZ, c.z); maxZ = Mathf.Max(maxZ, c.z);
            }

            int x0 = Mathf.Clamp(Mathf.FloorToInt(((minX - tPos.x) / data.size.x) * aRes), 0, aRes - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(((maxX - tPos.x) / data.size.x) * aRes), 0, aRes - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(((minZ - tPos.z) / data.size.z) * aRes), 0, aRes - 1);
            int z1 = Mathf.Clamp(Mathf.CeilToInt(((maxZ - tPos.z) / data.size.z) * aRes), 0, aRes - 1);
            int w = x1 - x0 + 1;
            int h = z1 - z0 + 1;

            float[,,] alpha = data.GetAlphamaps(x0, z0, w, h);
            int layers = data.alphamapLayers;
            for (int iz = 0; iz < h; iz++)
            {
                float wz = tPos.z + ((z0 + iz + 0.5f) / aRes) * data.size.z;
                for (int ix = 0; ix < w; ix++)
                {
                    float wx = tPos.x + ((x0 + ix + 0.5f) / aRes) * data.size.x;
                    Vector3 loc = caveRoot.InverseTransformPoint(new Vector3(wx, 0f, wz));
                    float n = Mathf.PerlinNoise(wx * 0.14f + seed, wz * 0.14f);

                    // Mouth approach 14m apron + cliff face & knoll
                    float dMouth = Mathf.Sqrt(loc.x * loc.x + loc.z * loc.z);
                    float apronW = (1f - SmoothStep01(5f, 15.5f, dMouth)) * (loc.z < 3f ? 1f : 0.4f);
                    float knollW = SmoothStep01(0.4f, 4.2f, loc.z)
                                 * (1f - SmoothStep01(34f, 46f, loc.z))
                                 * (1f - SmoothStep01(11f, 25f, Mathf.Abs(loc.x)));

                    float paintStrength = Mathf.Clamp01(Mathf.Max(apronW, knollW));
                    if (paintStrength <= 0.02f) continue;

                    float normX = Mathf.Clamp01((wx - tPos.x) / data.size.x);
                    float normZ = Mathf.Clamp01((wz - tPos.z) / data.size.z);
                    float steep = data.GetSteepness(normX, normZ);

                    float rockTarget = Mathf.Clamp01(0.55f + 0.35f * knollW + (steep > 24f ? 0.25f : 0f) + (n - 0.5f) * 0.22f);
                    float floorTarget = Mathf.Clamp01(1.0f - rockTarget);

                    float[] tgt = new float[layers];
                    tgt[2] = floorTarget; // TL_JungleForestFloor
                    tgt[4] = rockTarget;  // TL_VolcanicCliffRock

                    float sum = 0f;
                    for (int l = 0; l < layers; l++)
                    {
                        alpha[iz, ix, l] = Mathf.Lerp(alpha[iz, ix, l], tgt[l], paintStrength);
                        sum += alpha[iz, ix, l];
                    }
                    if (sum > 1e-5f)
                    {
                        for (int l = 0; l < layers; l++) alpha[iz, ix, l] /= sum;
                    }
                }
            }
            data.SetAlphamaps(x0, z0, alpha);
        }

        private static void PruneTreesNearCaveMouth(Terrain terrain, Vector3 mouthWorld, Transform caveRoot)
        {
            TerrainData data = terrain.terrainData;
            Vector3 tPos = terrain.transform.position;
            TreeInstance[] existing = data.treeInstances;
            var kept = new List<TreeInstance>(existing.Length);
            int removed = 0;
            foreach (TreeInstance ti in existing)
            {
                float wx = tPos.x + ti.position.x * data.size.x;
                float wz = tPos.z + ti.position.z * data.size.z;
                float distMouth = Vector2.Distance(new Vector2(wx, wz), new Vector2(mouthWorld.x, mouthWorld.z));
                Vector3 loc = caveRoot.InverseTransformPoint(new Vector3(wx, mouthWorld.y, wz));
                bool blocksDoor = distMouth < 9.2f || (loc.z >= -6.5f && loc.z <= 6.5f && Mathf.Abs(loc.x) < 6.0f);
                if (blocksDoor) removed++;
                else kept.Add(ti);
            }
            if (removed > 0)
            {
                data.treeInstances = kept.ToArray();
                Debug.Log($"[LAST SIGNAL] Pruned {removed} terrain trees around cave entrance '{caveRoot.name}'.");
            }
        }

        private static void DressCaveEntranceFoliageAndBoulders(
            Transform caveRoot,
            Terrain terrain,
            float baseY,
            float groundY,
            GameObject[] pfCliffBoulders)
        {
            GameObject decor = new GameObject("Entrance_NaturalBlending");
            decor.transform.SetParent(caveRoot, false);

            // 1. Massive CliffBoulders_Large around flanking cliff cheeks & brow ridge (embeds mouth into mountainside)
            (Vector3 localPos, Vector3 euler, Vector3 scale, int idx)[] largeSpecs =
            {
                (new Vector3(-7.6f, -0.5f,  1.2f), new Vector3( 8f,  25f, -6f), new Vector3(1.25f, 1.35f, 1.20f), 2),
                (new Vector3( 7.8f, -0.5f,  1.4f), new Vector3(-6f, -38f,  8f), new Vector3(1.20f, 1.40f, 1.25f), 3),
                (new Vector3(-11.2f, 0.2f,  2.8f), new Vector3(12f,  95f,  6f), new Vector3(1.30f, 1.45f, 1.25f), 3),
                (new Vector3( 11.4f, 0.3f,  3.0f), new Vector3(-8f,-102f, -8f), new Vector3(1.25f, 1.40f, 1.20f), 2),
                (new Vector3(-5.8f,  2.2f,  3.4f), new Vector3(14f,  75f, 10f), new Vector3(1.05f, 1.15f, 1.05f), 1),
                (new Vector3( 5.9f,  2.4f,  3.6f), new Vector3(-10f,-82f,-12f), new Vector3(1.05f, 1.20f, 1.05f), 0),
                (new Vector3(-3.2f,  6.8f,  3.8f), new Vector3(18f, 115f,  6f), new Vector3(1.25f, 0.95f, 1.15f), 2),
                (new Vector3( 3.4f,  6.9f,  4.0f), new Vector3(-15f, 45f, -8f), new Vector3(1.20f, 0.95f, 1.20f), 1),
                (new Vector3( 0.0f,  7.6f,  5.6f), new Vector3(10f, 175f,  4f), new Vector3(1.35f, 1.00f, 1.20f), 3),
                (new Vector3(-8.2f,  0.4f, -2.6f), new Vector3( 5f, 140f,  4f), new Vector3(0.95f, 1.05f, 0.95f), 0),
                (new Vector3( 8.0f,  0.3f, -2.4f), new Vector3(-4f,-125f, -5f), new Vector3(0.98f, 1.00f, 0.98f), 1),
            };
            foreach (var (lp, rot, sc, idx) in largeSpecs)
            {
                if (pfCliffBoulders == null || idx >= pfCliffBoulders.Length || pfCliffBoulders[idx] == null) continue;
                GameObject b = (GameObject)PrefabUtility.InstantiatePrefab(pfCliffBoulders[idx], decor.transform);
                b.transform.localPosition = lp;
                b.transform.localRotation = Quaternion.Euler(rot);
                b.transform.localScale = sc;
            }

            // 2. Dark volcanic-tinted ZNS3D Rocks hugging rock-to-soil edges & brow (no pale tan sandstone clash)
            GameObject[] znsRocks =
            {
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Foliage/PF_ZNS_Rock1.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Foliage/PF_ZNS_Rock2.prefab"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Foliage/PF_ZNS_Rock3.prefab"),
            };
            Material darkRockMat = GetOrCreateDarkBasaltRockMaterial(znsRocks[0]);
            (Vector3 lp, float yaw, float sc, int idx)[] znsRockSpecs =
            {
                (new Vector3(-4.5f, -0.1f, -3.2f),  18f, 1.8f, 0),
                (new Vector3( 4.6f, -0.1f, -3.0f), -25f, 1.7f, 1),
                (new Vector3(-6.2f, -0.2f, -1.2f),  62f, 2.2f, 2),
                (new Vector3( 6.1f, -0.2f, -1.1f), -70f, 2.1f, 0),
                (new Vector3(-4.0f,  5.6f,  0.8f), 110f, 2.0f, 1),
                (new Vector3( 4.1f,  5.7f,  1.0f), -95f, 1.9f, 2),
                (new Vector3( 0.0f,  6.8f,  1.6f),  40f, 2.4f, 2),
                (new Vector3(-8.8f, -0.2f, -4.5f), 145f, 1.9f, 0),
                (new Vector3( 9.0f, -0.2f, -4.2f),-130f, 2.0f, 1),
                (new Vector3(-5.2f,  3.2f,  3.8f),  85f, 1.8f, 0),
                (new Vector3( 5.4f,  3.1f,  3.9f), -60f, 1.8f, 1),
                (new Vector3( 0.2f,  7.6f,  3.8f), 175f, 2.4f, 2),
            };
            foreach (var (lp, yaw, sc, idx) in znsRockSpecs)
            {
                if (znsRocks[idx] == null) continue;
                GameObject r = (GameObject)PrefabUtility.InstantiatePrefab(znsRocks[idx], decor.transform);
                if (darkRockMat != null)
                {
                    foreach (Renderer rend in r.GetComponentsInChildren<Renderer>(true))
                    {
                        var matsArr = rend.sharedMaterials;
                        for (int mi = 0; mi < matsArr.Length; mi++) matsArr[mi] = darkRockMat;
                        rend.sharedMaterials = matsArr;
                    }
                }
                if (lp.z < -0.5f && lp.y < 1.5f)
                {
                    Vector3 wp = caveRoot.TransformPoint(lp);
                    float ty = terrain.SampleHeight(new Vector3(wp.x, 0f, wp.z)) + baseY;
                    r.transform.position = new Vector3(wp.x, ty - 0.25f, wp.z);
                }
                else
                {
                    r.transform.localPosition = lp;
                }
                r.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                r.transform.localScale = Vector3.one * sc;
            }

            // 3. ZNS3D Shrubs, Tropical Ferns & Flanking Ridge Trees cascading over brow & cheeks
            GameObject pfShrub = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Foliage/PF_ZNS_Shrub.prefab");
            GameObject pfFern = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Foliage/PF_Foliage_TropicalFern.prefab");
            (Vector3 lp, float yaw, float sc, bool isShrub, bool snapTerrain)[] folSpecs =
            {
                (new Vector3(-5.4f, 0.0f, -3.8f),  20f, 1.35f, true,  true),
                (new Vector3( 5.6f, 0.0f, -3.6f), -35f, 1.40f, true,  true),
                (new Vector3(-7.4f, 0.0f, -1.8f),  75f, 1.50f, true,  true),
                (new Vector3( 7.6f, 0.0f, -1.6f), -80f, 1.45f, true,  true),
                (new Vector3(-11.0f,0.0f,  4.5f),  40f, 1.60f, true,  true),
                (new Vector3( 11.2f,0.0f,  5.0f), -65f, 1.65f, true,  true),
                (new Vector3(-3.6f, 5.4f,  0.6f),  15f, 1.30f, true,  false),
                (new Vector3( 0.4f, 6.2f,  1.2f), 110f, 1.45f, true,  false),
                (new Vector3( 3.7f, 5.3f,  0.8f), -50f, 1.30f, true,  false),
                (new Vector3(-4.6f, 0.0f, -4.6f),  40f, 1.25f, false, true),
                (new Vector3( 4.8f, 0.0f, -4.4f), -18f, 1.30f, false, true),
                (new Vector3(-4.0f, 0.0f, -1.8f), 130f, 1.15f, false, true),
                (new Vector3( 4.0f, 0.0f, -1.7f),-115f, 1.15f, false, true),
                (new Vector3(-2.1f, 5.0f,  0.4f),  60f, 1.15f, false, false),
                (new Vector3( 2.2f, 4.9f,  0.5f), -70f, 1.15f, false, false),
                (new Vector3( 0.0f, 0.0f,  7.5f),  25f, 1.55f, true,  true),
                (new Vector3(-4.8f, 0.0f,  9.5f),  90f, 1.45f, true,  true),
                (new Vector3( 5.0f, 0.0f,  9.8f), -95f, 1.50f, true,  true),
            };
            foreach (var (lp, yaw, sc, isShrub, snapTerr) in folSpecs)
            {
                GameObject pf = isShrub ? pfShrub : pfFern;
                if (pf == null) continue;
                GameObject f = (GameObject)PrefabUtility.InstantiatePrefab(pf, decor.transform);
                foreach (Collider c in f.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                if (snapTerr)
                {
                    Vector3 wp = caveRoot.TransformPoint(lp);
                    float ty = terrain.SampleHeight(new Vector3(wp.x, 0f, wp.z)) + baseY;
                    f.transform.position = new Vector3(wp.x, ty - 0.12f, wp.z);
                }
                else
                {
                    f.transform.localPosition = lp;
                }
                f.transform.localRotation = Quaternion.Euler(isShrub ? 0f : 12f, yaw, 0f);
                f.transform.localScale = Vector3.one * sc;
            }

            // 4. Jungle trees on flanking cliff slopes & ridge above the cave mouth
            GameObject pfOak = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Foliage/PF_ZNS_OakTree.prefab");
            GameObject pfPlane = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Foliage/PF_ZNS_PlaneTree.prefab");
            (float lx, float lz, float yaw, float sc, bool useOak)[] treeSpecs =
            {
                (-13.5f,  2.5f,  35f, 0.95f, true),
                ( 14.0f,  3.0f, -55f, 1.05f, false),
                (-10.5f, 12.5f, 120f, 0.90f, false),
                ( 11.0f, 13.5f,-130f, 1.00f, true),
                (  1.8f, 15.5f,  70f, 0.92f, true),
            };
            foreach (var (lx, lz, yaw, sc, useOak) in treeSpecs)
            {
                GameObject pfTree = useOak ? pfOak : pfPlane;
                if (pfTree == null) continue;
                Vector3 wp = caveRoot.TransformPoint(new Vector3(lx, 0f, lz));
                float ty = terrain.SampleHeight(new Vector3(wp.x, 0f, wp.z)) + baseY;
                GameObject t = (GameObject)PrefabUtility.InstantiatePrefab(pfTree, decor.transform);
                t.transform.position = new Vector3(wp.x, ty - 0.35f, wp.z);
                t.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                t.transform.localScale = Vector3.one * sc;
            }
        }

        private static Material GetOrCreateDarkBasaltRockMaterial(GameObject znsRockSample)
        {
            const string matPath = MaterialsDir + "/Mat_ZNS_Rock_VolcanicBasalt.mat";
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            Material srcMat = null;
            if (znsRockSample != null)
            {
                Renderer r = znsRockSample.GetComponentInChildren<Renderer>(true);
                if (r != null) srcMat = r.sharedMaterial;
            }

            Material darkMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (darkMat == null)
            {
                darkMat = srcMat != null ? new Material(srcMat) : new Material(litShader);
                AssetDatabase.CreateAsset(darkMat, matPath);
            }
            if (darkMat.shader != litShader) darkMat.shader = litShader;
            if (srcMat != null)
            {
                if (srcMat.HasProperty("_BaseMap") && srcMat.GetTexture("_BaseMap") != null)
                    darkMat.SetTexture("_BaseMap", srcMat.GetTexture("_BaseMap"));
                if (srcMat.HasProperty("_BumpMap") && srcMat.GetTexture("_BumpMap") != null)
                    darkMat.SetTexture("_BumpMap", srcMat.GetTexture("_BumpMap"));
            }
            darkMat.SetColor("_BaseColor", new Color(0.32f, 0.34f, 0.33f, 1.0f));
            darkMat.SetFloat("_Smoothness", 0.16f);
            darkMat.SetFloat("_Metallic", 0.0f);
            EditorUtility.SetDirty(darkMat);
            return darkMat;
        }

        private static void BakeWorldNavMeshInScene()
        {
            GameObject navGo = GameObject.Find("World_NavMesh");
            if (navGo == null)
            {
                navGo = new GameObject("World_NavMesh");
            }
            NavMeshSurface surface = navGo.GetComponent<NavMeshSurface>();
            if (surface == null)
            {
                surface = navGo.AddComponent<NavMeshSurface>();
                surface.collectObjects = CollectObjects.All;
                surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
                surface.overrideVoxelSize = true;
                surface.voxelSize = 0.35f;
            }
            surface.BuildNavMesh();
            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            Debug.Log($"[LAST SIGNAL] Re-baked World_NavMesh: {tri.vertices.Length} vertices, {tri.indices.Length / 3} triangles.");
        }

        private static void EnsureAegis4CrashSiteTrigger(Terrain terrain, float baseY)
        {
            GameObject dzRoot = GameObject.Find("World_DiscoveryZones");
            if (dzRoot == null) dzRoot = new GameObject("World_DiscoveryZones");

            DiscoveryZone[] existingZones = dzRoot.GetComponentsInChildren<DiscoveryZone>(true);
            foreach (DiscoveryZone existingDz in existingZones)
            {
                if (existingDz == null) continue;
                if (existingDz.locationId == "LM_03_Aegis4" ||
                    existingDz.locationId == "DZ_Aegis4_CrashSite" ||
                    existingDz.name == "DZ_LM_03_Aegis4" ||
                    existingDz.name == "DiscoveryTrigger_LM_03_Aegis4" ||
                    existingDz.name == "DZ_Aegis4_CrashSite")
                {
                    Object.DestroyImmediate(existingDz.gameObject);
                }
            }

            float gy = terrain.SampleHeight(new Vector3(260f, 0f, 580f)) + baseY;
            GameObject go = new GameObject("DZ_Aegis4_CrashSite");
            go.transform.SetParent(dzRoot.transform, false);
            go.transform.position = new Vector3(260f, gy, 580f);
            SphereCollider sc = go.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 45f;
            DiscoveryZone dz = go.AddComponent<DiscoveryZone>();
            dz.locationId = "DZ_Aegis4_CrashSite";
            dz.displayName = "Aegis-4 Crash Site";
            dz.zoneType = DiscoveryZoneType.Landmark;
            dz.isDiscovered = false;
        }

        private static void DressAegis4CrashScar(Transform landmarksRoot, Terrain terrain, float baseY, GameObject[] pfCrashDebris)
        {
            // A. Paint 85m Crash Skid Scar (TL_OvergrownTrailDirt + TL_JungleForestFloor) along (338, 548) -> (260, 580)
            TerrainData data = terrain.terrainData;
            if (data.alphamapLayers >= 5)
            {
                int aRes = data.alphamapResolution;
                Vector3 tPos = terrain.transform.position;
                int x0 = Mathf.Clamp(Mathf.FloorToInt(((210f - tPos.x) / data.size.x) * aRes), 0, aRes - 1);
                int x1 = Mathf.Clamp(Mathf.CeilToInt(((355f - tPos.x) / data.size.x) * aRes), 0, aRes - 1);
                int z0 = Mathf.Clamp(Mathf.FloorToInt(((528f - tPos.z) / data.size.z) * aRes), 0, aRes - 1);
                int z1 = Mathf.Clamp(Mathf.CeilToInt(((628f - tPos.z) / data.size.z) * aRes), 0, aRes - 1);
                int w = x1 - x0 + 1;
                int h = z1 - z0 + 1;
                float[,,] alpha = data.GetAlphamaps(x0, z0, w, h);
                int layers = data.alphamapLayers;

                Vector2 pA = new Vector2(338f, 548f);
                Vector2 pB = new Vector2(260f, 580f);
                Vector2 ab = pB - pA;
                float ab2 = ab.sqrMagnitude;

                for (int iz = 0; iz < h; iz++)
                {
                    float wz = tPos.z + ((z0 + iz + 0.5f) / aRes) * data.size.z;
                    for (int ix = 0; ix < w; ix++)
                    {
                        float wx = tPos.x + ((x0 + ix + 0.5f) / aRes) * data.size.x;
                        Vector2 p = new Vector2(wx, wz);
                        float t = Mathf.Clamp01(Vector2.Dot(p - pA, ab) / ab2);
                        Vector2 proj = pA + ab * t;
                        float dSeg = Vector2.Distance(p, proj);
                        float dCrash = Vector2.Distance(p, pB);
                        float noise = (Mathf.PerlinNoise(wx * 0.16f, wz * 0.16f) - 0.5f) * 3.5f;

                        float skidW = 1f - SmoothStep01(5.5f, 11.5f, dSeg + noise);
                        float scarW = 1f - SmoothStep01(14f, 27f, dCrash + noise);
                        float strength = Mathf.Clamp01(Mathf.Max(skidW, scarW));
                        if (strength <= 0.02f) continue;

                        float[] tgt = new float[layers];
                        float dirtFrac = Mathf.Clamp01(0.42f + 0.38f * (1f - SmoothStep01(0f, 7f, dSeg)) + (noise * 0.06f));
                        tgt[1] = dirtFrac;         // TL_OvergrownTrailDirt
                        tgt[2] = 1f - dirtFrac;    // TL_JungleForestFloor
                        float sum = 0f;
                        for (int l = 0; l < layers; l++)
                        {
                            alpha[iz, ix, l] = Mathf.Lerp(alpha[iz, ix, l], tgt[l], strength);
                            sum += alpha[iz, ix, l];
                        }
                        if (sum > 1e-5f)
                        {
                            for (int l = 0; l < layers; l++) alpha[iz, ix, l] /= sum;
                        }
                    }
                }
                data.SetAlphamaps(x0, z0, alpha);
            }

            // B. Prune terrain trees inside 45m crash clearing + 85m skid corridor
            Vector3 tOrigin = terrain.transform.position;
            TreeInstance[] existing = data.treeInstances;
            var kept = new List<TreeInstance>(existing.Length);
            Vector2 sA = new Vector2(338f, 548f);
            Vector2 sB = new Vector2(260f, 580f);
            Vector2 sab = sB - sA;
            float sab2 = sab.sqrMagnitude;
            int pruned = 0;
            foreach (TreeInstance ti in existing)
            {
                float wx = tOrigin.x + ti.position.x * data.size.x;
                float wz = tOrigin.z + ti.position.z * data.size.z;
                Vector2 pt = new Vector2(wx, wz);
                float tSeg = Mathf.Clamp01(Vector2.Dot(pt - sA, sab) / sab2);
                float dSeg = Vector2.Distance(pt, sA + sab * tSeg);
                if (Vector2.Distance(pt, sB) < 46f || dSeg < 13f) pruned++;
                else kept.Add(ti);
            }
            if (pruned > 0)
            {
                data.treeInstances = kept.ToArray();
                Debug.Log($"[LAST SIGNAL] Cleared {pruned} trees across Aegis-4 crash scar & 85m skid corridor.");
            }

            // C. Place 85m Debris Trail flanking centerline (keeping center walkable path unobstructed)
            if (pfCrashDebris == null || pfCrashDebris.Length < 5) return;
            GameObject debrisRoot = new GameObject("Aegis4_CrashDebrisTrail");
            debrisRoot.transform.SetParent(landmarksRoot, false);

            Vector2 dir = (sB - sA).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            // idx: 0=HullPlate, 1=SnappedStump, 2=CargoCrate, 3=LandingWheel, 4=BurningWingFrag
            (float tPosAlong, float sideOffset, float yaw, int idx, float sink)[] specs =
            {
                (0.10f,  5.2f,  25f, 1, 0.08f),
                (0.18f, -4.6f, -42f, 2, 0.04f),
                (0.28f, -5.0f,  68f, 0, 0.04f),
                (0.36f,  5.5f, -15f, 1, 0.08f),
                (0.46f, -4.2f, 110f, 3, 0.04f),
                (0.58f,  5.2f,  48f, 4, 0.06f), // Burning wing fragment ~34m SE of fuselage
                (0.68f, -5.4f, -80f, 1, 0.08f),
                (0.75f,  4.4f,  15f, 2, 0.04f),
                (0.84f, -4.8f, 132f, 0, 0.04f),
                (0.92f,  6.2f, -35f, 2, 0.04f),
            };
            foreach (var (tAlong, lat, yaw, idx, sink) in specs)
            {
                Vector2 wp2 = Vector2.Lerp(sA, sB, tAlong) + perp * lat;
                GameObject d = PlaceSimple(pfCrashDebris[idx], debrisRoot.transform, terrain, baseY, wp2.x, wp2.y, sink, yaw);
                if (idx == 4)
                {
                    AddPointLight(d.transform, "Light_Debris_WingFire", new Vector3(0f, 0.9f, 0f), new Color(1.0f, 0.42f, 0.10f), 2.8f, 12f, castShadows: false, cullDistance: 65f);
                    AddSmallEmbers(d.transform, new Vector3(0f, 0.4f, 0f));
                }
            }
        }

        private static void UpgradeAegis4SmokePlume(GameObject planeGo)
        {
            GameObject smoke = GameObject.Find("VFX_Aegis4_SmokePlume");
            if (smoke == null) return;
            Transform turbine = planeGo.transform.Find("Prop_Plane_TurbineR");
            if (turbine != null)
            {
                smoke.transform.position = turbine.position + new Vector3(0f, 0.9f, 0f);
            }
            ParticleSystem ps = smoke.GetComponent<ParticleSystem>();
            if (ps != null)
            {
                var main = ps.main;
                main.loop = true;
                main.playOnAwake = true;
                main.prewarm = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(16f, 20f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(6.8f, 8.5f); // 110m–145m plume height
                main.startSize = new ParticleSystem.MinMaxCurve(5.5f, 9.5f);
                main.startColor = new Color(0.14f, 0.14f, 0.16f, 0.68f);
                main.maxParticles = 240;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

                var emission = ps.emission;
                emission.rateOverTime = 12f;

                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 9f;
                shape.radius = 2.4f;
                shape.rotation = new Vector3(-90f, 0f, 0f);

                var sizeOverLifetime = ps.sizeOverLifetime;
                sizeOverLifetime.enabled = true;
                sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.65f, 1f, 3.2f));

                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.x = new ParticleSystem.MinMaxCurve(1.6f);
                vel.z = new ParticleSystem.MinMaxCurve(0.8f);

                var colLife = ps.colorOverLifetime;
                colLife.enabled = true;
                Gradient grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(new Color(0.15f, 0.14f, 0.15f), 0f), new GradientColorKey(new Color(0.24f, 0.24f, 0.26f), 1f) },
                    new[] { new GradientAlphaKey(0.82f, 0.08f), new GradientAlphaKey(0.55f, 0.65f), new GradientAlphaKey(0f, 1f) }
                );
                colLife.color = new ParticleSystem.MinMaxGradient(grad);

                ParticleSystemRenderer psr = smoke.GetComponent<ParticleSystemRenderer>();
                if (psr != null) psr.maxParticleSize = 1.5f;
            }
            EditorUtility.SetDirty(smoke);
        }

        private static void AddPlaneAtmosphereAndLights(GameObject planeGo)
        {
            Transform turbine = planeGo.transform.Find("Prop_Plane_TurbineR");
            Vector3 pos = turbine != null ? turbine.localPosition + new Vector3(0f, 0.5f, 0f) : new Vector3(-2.0f, 1.5f, -5.8f);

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
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var em = ps.emission;
            em.rateOverTime = 24f;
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

            AddPointLight(planeGo.transform, "Light_Aegis4_Fire", pos + new Vector3(0f, 0.8f, 0f), new Color(1.0f, 0.45f, 0.12f), 3.6f, 15f, castShadows: true, cullDistance: 75f);

            // Moody flickering cabin emergency lights (castShadows=false -> 0 shadow atlas bloat)
            GameObject em1 = AddPointLight(planeGo.transform, "Light_Aegis4_CabinEmerg1", new Vector3(5.5f, 2.55f, 0.0f), new Color(1.0f, 0.24f, 0.12f), 1.6f, 9f, castShadows: false, cullDistance: 65f);
            em1.AddComponent<BeaconFlicker>().Configure(0.25f, 1.85f, 3.2f);

            GameObject em2 = AddPointLight(planeGo.transform, "Light_Aegis4_CabinEmerg2", new Vector3(-3.5f, 2.55f, 0.0f), new Color(1.0f, 0.52f, 0.16f), 1.7f, 9.5f, castShadows: false, cullDistance: 65f);
            em2.AddComponent<BeaconFlicker>().Configure(0.35f, 1.95f, 4.7f);

            // Cockpit instrument console glow
            AddPointLight(planeGo.transform, "Light_Aegis4_CockpitGlow", new Vector3(-10.5f, 1.65f, 0.0f), new Color(1.0f, 0.36f, 0.14f), 1.4f, 6.5f, castShadows: false, cullDistance: 60f);

            // Pulsing red roof ELT distress beacon (use renderer bounds center since mesh verts are at local offset)
            Transform elt = planeGo.transform.Find("Plane_ELT_Beacon");
            Renderer eltRend = elt != null ? elt.GetComponent<Renderer>() : null;
            Vector3 eltPos = eltRend != null
                ? planeGo.transform.InverseTransformPoint(eltRend.bounds.center + new Vector3(0f, 0.28f, 0f))
                : new Vector3(7.5f, 3.85f, 0f);
            GameObject eltLight = AddPointLight(planeGo.transform, "Light_Aegis4_ELTBeacon", eltPos, new Color(1.0f, 0.12f, 0.06f), 4.5f, 38f, castShadows: false, cullDistance: 0f);
            eltLight.AddComponent<BeaconFlicker>().Configure(0.15f, 6.5f, 3.0f);

            // Interior Box-Projected Reflection Probe for weathered metallic cabin realism
            GameObject probeGo = new GameObject("Probe_Aegis4_Interior");
            probeGo.transform.SetParent(planeGo.transform, false);
            probeGo.transform.localPosition = new Vector3(-0.8f, 1.75f, 0f);
            ReflectionProbe rp = probeGo.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Realtime;
            rp.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            rp.boxProjection = true;
            rp.size = new Vector3(22f, 3.6f, 4.0f);
            rp.intensity = 0.75f;
        }

        private static void AddSmallEmbers(Transform parent, Vector3 localPos)
        {
            GameObject fx = new GameObject("VFX_WingFrag_FireEmbers");
            fx.transform.SetParent(parent, false);
            fx.transform.localPosition = localPos;
            ParticleSystem ps = fx.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.25f);
            main.startColor = new Color(1.0f, 0.45f, 0.10f, 0.85f);
            main.maxParticles = 40;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var em = ps.emission;
            em.rateOverTime = 14f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 22f;
            sh.radius = 0.45f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Mat_PlaneSmokePlume.mat");
            if (mat != null) fx.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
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

            float baseY = terrain.transform.position.y;
            Debug.Log("=== [LAST SIGNAL] Stage 4A Landmark & Walkability Verification ===");

            string[] required =
            {
                "Plane_CaptainLocker", "Plane_CaptainLocker_Door", "Plane_Locker_Keypad",
                "Plane_ELT_Beacon", "Light_Aegis4_ELTBeacon", "DZ_Aegis4_Interior", "DZ_Aegis4_CrashSite",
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
            GameObject dzRoot = GameObject.Find("World_DiscoveryZones");
            if (dzRoot != null)
            {
                foreach (Transform t in dzRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (!map.ContainsKey(t.name)) map[t.name] = t;
                }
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
                ("SkidTrailApproach",  new Vector3(-18.0f, 0.05f,  0.0f)),
                ("RearRampFoot",       new Vector3(-12.2f, 0.12f,  0.0f)),
                ("RearRampTop",        new Vector3(-10.0f, 0.44f,  0.0f)),
                ("PortBreachFoot",     new Vector3( -4.1f, 0.12f, -3.5f)),
                ("PortBreachTop",      new Vector3( -4.1f, 0.44f, -1.6f)),
                ("CabinAft",           new Vector3( -7.2f, 0.44f,  0.0f)),
                ("CabinMid",           new Vector3( -1.0f, 0.44f,  0.0f)),
                ("CabinForward",       new Vector3(  4.2f, 0.44f,  0.0f)),
                ("CaptainLockerFront", new Vector3(  6.8f, 0.44f,  0.2f)),
                ("CockpitDoorway",     new Vector3(  8.2f, 0.44f,  0.0f)),
                ("CockpitInterior",    new Vector3(  9.6f, 0.44f,  0.0f)),
            }, useBlenderAxisFlip: true, ref passCount, ref failCount, terrain: terrain, baseY: baseY);

            Transform cave1 = root.transform.Find("Cave1_TheNest");
            CheckCaveBurialCover(terrain, baseY, cave1, "Cave1_TheNest", ref passCount, ref failCount);
            CheckWaypoints(cave1, "Cave1_TheNest", new[]
            {
                ("TrailApproach",    new Vector3( 0.00f, 0.05f, -4.0f)),
                ("MouthThreshold",   new Vector3( 0.00f, 0.05f,  0.5f)),
                ("MouthThroat",      new Vector3( 0.00f, 0.05f,  2.8f)),
                ("TunnelStart",      new Vector3(-1.36f, 0.05f,  4.5f)),
                ("TunnelMidCurve",   new Vector3(-2.55f, 0.05f,  9.0f)),
                ("TunnelExit",       new Vector3(-1.36f, 0.05f, 13.5f)),
                ("ChamberEntry",     new Vector3( 0.00f, 0.05f, 17.0f)),
                ("ChamberCenter",    new Vector3( 0.00f, 0.05f, 24.5f)),
                ("ChamberLeftLane",  new Vector3(-7.20f, 0.05f, 25.5f)),
                ("ChamberRightLane", new Vector3( 7.20f, 0.05f, 25.5f)),
                ("ChamberLootSlot",  new Vector3( 0.00f, 0.05f, 30.5f)),
            }, useBlenderAxisFlip: false, ref passCount, ref failCount, terrain: terrain, baseY: baseY);

            Transform cave2 = root.transform.Find("Cave2_TheDen");
            CheckCaveBurialCover(terrain, baseY, cave2, "Cave2_TheDen", ref passCount, ref failCount);
            CheckWaypoints(cave2, "Cave2_TheDen", new[]
            {
                ("TrailApproach",    new Vector3( 0.00f, 0.05f, -4.0f)),
                ("MouthThreshold",   new Vector3( 0.00f, 0.05f,  0.5f)),
                ("MouthThroat",      new Vector3( 0.00f, 0.05f,  2.8f)),
                ("TunnelStart",      new Vector3(-1.36f, 0.05f,  4.5f)),
                ("TunnelMidCurve",   new Vector3(-2.55f, 0.05f,  9.0f)),
                ("TunnelExit",       new Vector3(-1.36f, 0.05f, 13.5f)),
                ("ChamberEntry",     new Vector3( 0.00f, 0.05f, 17.0f)),
                ("ChamberCenter",    new Vector3( 0.00f, 0.05f, 24.5f)),
                ("ChamberLeftLane",  new Vector3(-7.20f, 0.05f, 25.5f)),
                ("ChamberRightLane", new Vector3( 7.20f, 0.05f, 25.5f)),
                ("ChamberLootSlot",  new Vector3( 0.00f, 0.05f, 30.5f)),
            }, useBlenderAxisFlip: false, ref passCount, ref failCount, terrain: terrain, baseY: baseY);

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

        private static void CheckCaveBurialCover(Terrain terrain, float baseY, Transform caveRoot, string label, ref int passCount, ref int failCount)
        {
            if (caveRoot == null) { failCount++; return; }
            float floorY = caveRoot.position.y;
            float minCover = float.MaxValue;
            Vector3 worstPos = Vector3.zero;

            // Sample dense 2m grid over Tunnel (localZ in [5.5, 16]) and Chamber (localZ in [16, 33.5])
            for (float lz = 5.5f; lz <= 33.5f; lz += 2.0f)
            {
                float halfW = lz < 15.5f ? 4.2f : 11.2f;
                float outerRoofH = lz < 15.5f ? 7.4f : 10.7f;
                for (float lx = -halfW; lx <= halfW; lx += 2.0f)
                {
                    if (lz >= 16f && (lx * lx) / (11.5f * 11.5f) + ((lz - 24.9f) * (lz - 24.9f)) / (9.8f * 9.8f) > 1.0f) continue;
                    Vector3 wp = caveRoot.TransformPoint(new Vector3(lx, 0f, lz));
                    float terrY = terrain.SampleHeight(new Vector3(wp.x, 0f, wp.z)) + baseY;
                    float cover = terrY - (floorY + outerRoofH);
                    if (cover < minCover)
                    {
                        minCover = cover;
                        worstPos = new Vector3(lx, 0f, lz);
                    }
                }
            }

            if (minCover >= 1.5f)
            {
                Debug.Log($"[PASS] {label} Zero Protruding Shell: min terrain cover = +{minCover:F2}m above outer rock roof.");
                passCount++;
            }
            else
            {
                Debug.LogError($"[FAIL] {label} protruding shell risk: min cover = {minCover:F2}m at local {worstPos}!");
                failCount++;
            }
        }

        private static void CheckWaypoints(
            Transform root,
            string label,
            (string name, Vector3 pos)[] pts,
            bool useBlenderAxisFlip,
            ref int passCount,
            ref int failCount,
            Terrain terrain = null,
            float baseY = 0f)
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
                if (terrain != null && (wpName == "TrailApproach" || wpName == "SkidTrailApproach"))
                {
                    worldFloor.y = terrain.SampleHeight(new Vector3(worldFloor.x, 0f, worldFloor.z)) + baseY + 0.05f;
                }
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
