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
    public static class Outpost09Builder
    {
        private const int TexSize = 1024;
        private const string ModelsDir = "Assets/_Project/Models/Buildings";
        private const string MaterialsDir = "Assets/_Project/Materials/Buildings";
        private const string TexturesDir = "Assets/_Project/Textures/Buildings";
        private const string PrefabsDir = "Assets/_Project/Prefabs/Buildings";

        private static readonly string[] SolidColliderPrefixes =
        {
            "Wall_", "Lintel_", "Sill_", "Floor_", "Roof_", "Plinth_", "Pillar_",
            "Fence_", "Post_", "Desk_", "Rack_", "Locker_", "Pod_Base_", "Cabinet_",
            "Ramp_", "Catwalk_", "Prop_", "Door_", "Gate_Door_", "Vent_Flap_",
            "Vent_Shaft_", "Tower_JunctionBox", "Lab_GeneratorRack", "Lab_RadioControlDesk",
            "Emergency_Vent_Override_Panel", "Panel_Bldg2_Keypad", "Circuit_JunctionBox",
            "Plaque_Outpost1987", "Parapet_"
        };

        private enum BuildingMatPreset
        {
            ConcreteWeathered,
            ConcreteInterior,
            MetalRusted,
            SteelDark,
            HazardYellowBlack,
            GlassShattered,
            WoodWeathered,
            EmissiveStatus,
            AsphaltCourtyard
        }

        [MenuItem("LAST SIGNAL/Assemble Outpost-09")]
        public static void AssembleOutpost09()
        {
            EnsureFolder("Assets/_Project/Materials");
            EnsureFolder(MaterialsDir);
            EnsureFolder("Assets/_Project/Textures");
            EnsureFolder(TexturesDir);
            EnsureFolder("Assets/_Project/Prefabs");
            EnsureFolder(PrefabsDir);

            // 1. Create 1024x1024 PBR Materials
            Dictionary<string, Material> matMap = BuildAllPbrMaterials();

            // 2. Remap all 5 FBX files to our URP PBR Materials
            string[] fbxNames =
            {
                "Outpost_Perimeter_And_Gate.fbx",
                "Outpost_Building1_SecurityWing.fbx",
                "Outpost_Building2_OpsCommand.fbx",
                "Outpost_NuclearLab_Complex.fbx",
                "Outpost_SignalTower_Complex.fbx"
            };
            foreach (string fbx in fbxNames)
            {
                RemapFbxMaterials($"{ModelsDir}/{fbx}", matMap);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 3. Build Clean Prefabs with Exact Box Colliders, Probes, Lights, VFX & DiscoveryZones
            BuildPerimeterKitPrefabs();
            GameObject pfBldg1 = BuildHeroBuildingPrefab("Outpost_Building1_SecurityWing.fbx", "PF_Outpost_Building1_SecurityWing", "BLDG_Building1_SecurityWing", "Outpost-09 Security Wing", new Vector3(20f, 5f, 16f));
            GameObject pfBldg2 = BuildHeroBuildingPrefab("Outpost_Building2_OpsCommand.fbx", "PF_Outpost_Building2_OpsCommand", "BLDG_Building2_OpsCommand", "Outpost-09 Ops Command", new Vector3(26f, 5.5f, 20f));
            GameObject pfLab = BuildHeroBuildingPrefab("Outpost_NuclearLab_Complex.fbx", "PF_Outpost_NuclearLab_Complex", "BLDG_NuclearLab_Airlock", "Outpost-09 Nuclear Lab", new Vector3(44f, 6.5f, 34f));
            GameObject pfTower = BuildHeroBuildingPrefab("Outpost_SignalTower_Complex.fbx", "PF_Outpost_SignalTower_Complex", "BLDG_SignalTower", "Outpost-09 Signal Tower", new Vector3(12f, 10f, 16f));

            // 4. Assemble 160m x 140m Compound on (910, 54, 620) Plateau
            Terrain terrain = GameObject.Find("KoraAtoll_Terrain")?.GetComponent<Terrain>();
            if (terrain == null)
            {
                Debug.LogError("[LAST SIGNAL] KoraAtoll_Terrain not found in active scene! Run Stage A terrain build first.");
                return;
            }

            AssembleCompound(terrain, matMap["Mat_Asphalt_Courtyard"], pfBldg1, pfBldg2, pfLab, pfTower);

            // 5. Run Stage B3 Verification Suite
            VerifyOutpost09(terrain);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[LAST SIGNAL] Stage B Outpost-09 assembly, verification, and scene save complete.");
        }

        // ======================================================================
        // 1. PBR MATERIALS (1024x1024 SEAMLESS PROCEDURAL + POSTER)
        // ======================================================================
        private static Dictionary<string, Material> BuildAllPbrMaterials()
        {
            var dict = new Dictionary<string, Material>();
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");

            dict["Mat_Concrete_Weathered"] = CreateOrUpdatePbrMaterial("Mat_Concrete_Weathered", BuildingMatPreset.ConcreteWeathered, litShader, 0f, 1.0f);
            dict["Mat_Concrete_Interior"] = CreateOrUpdatePbrMaterial("Mat_Concrete_Interior", BuildingMatPreset.ConcreteInterior, litShader, 0f, 0.85f);
            dict["Mat_Metal_Rusted"] = CreateOrUpdatePbrMaterial("Mat_Metal_Rusted", BuildingMatPreset.MetalRusted, litShader, 0.65f, 1.15f);
            dict["Mat_Steel_Dark"] = CreateOrUpdatePbrMaterial("Mat_Steel_Dark", BuildingMatPreset.SteelDark, litShader, 0.85f, 0.90f);
            dict["Mat_Hazard_YellowBlack"] = CreateOrUpdatePbrMaterial("Mat_Hazard_YellowBlack", BuildingMatPreset.HazardYellowBlack, litShader, 0.25f, 0.70f);
            dict["Mat_Glass_Shattered"] = CreateOrUpdateGlassMaterial("Mat_Glass_Shattered", litShader);
            dict["Mat_Wood_Weathered"] = CreateOrUpdatePbrMaterial("Mat_Wood_Weathered", BuildingMatPreset.WoodWeathered, litShader, 0f, 1.0f);
            dict["Mat_Emissive_Status"] = CreateOrUpdateEmissiveMaterial("Mat_Emissive_Status", litShader);
            dict["Mat_Asphalt_Courtyard"] = CreateOrUpdatePbrMaterial("Mat_Asphalt_Courtyard", BuildingMatPreset.AsphaltCourtyard, litShader, 0f, 1.10f);
            dict["Mat_Poster_Outpost1987"] = CreateOrUpdatePosterMaterial(litShader);

            return dict;
        }

        private static Material CreateOrUpdatePbrMaterial(string matName, BuildingMatPreset preset, Shader litShader, float metallic, float bumpScale)
        {
            string prefix = matName.Replace("Mat_", "");
            string albedoPath = $"{TexturesDir}/{prefix}_Albedo.png";
            string normalPath = $"{TexturesDir}/{prefix}_Normal.png";
            string maskPath = $"{TexturesDir}/{prefix}_MaskMap.png";

            if (!File.Exists(albedoPath) || !File.Exists(normalPath) || !File.Exists(maskPath))
            {
                GenerateBuildingTextures(preset, albedoPath, normalPath, maskPath);
                AssetDatabase.Refresh();
            }

            ConfigureTex(albedoPath, isNormal: false, isLinear: false, TextureWrapMode.Repeat);
            ConfigureTex(normalPath, isNormal: true, isLinear: true, TextureWrapMode.Repeat);
            ConfigureTex(maskPath, isNormal: false, isLinear: true, TextureWrapMode.Repeat);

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

        private static Material CreateOrUpdateGlassMaterial(string matName, Shader litShader)
        {
            string albedoPath = $"{TexturesDir}/Glass_Shattered_Albedo.png";
            string normalPath = $"{TexturesDir}/Glass_Shattered_Normal.png";
            if (!File.Exists(albedoPath) || !File.Exists(normalPath))
            {
                GenerateShatteredGlassTextures(albedoPath, normalPath);
                AssetDatabase.Refresh();
            }
            ConfigureTex(albedoPath, isNormal: false, isLinear: false, TextureWrapMode.Repeat);
            ConfigureTex(normalPath, isNormal: true, isLinear: true, TextureWrapMode.Repeat);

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

            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath));
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            mat.SetColor("_BaseColor", new Color(0.68f, 0.85f, 0.88f, 0.55f));
            mat.SetFloat("_Smoothness", 0.90f);
            mat.SetFloat("_Metallic", 0.1f);
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateEmissiveMaterial(string matName, Shader litShader)
        {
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
            mat.SetColor("_BaseColor", new Color(0.25f, 0.95f, 0.45f));
            mat.SetColor("_EmissionColor", new Color(0.22f, 1.0f, 0.42f) * 3.0f);
            mat.EnableKeyword("_EMISSION");
            mat.SetFloat("_Smoothness", 0.75f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdatePosterMaterial(Shader litShader)
        {
            string posterTexPath = $"{TexturesDir}/Poster_Outpost1987.png";
            ConfigureTex(posterTexPath, isNormal: false, isLinear: false, TextureWrapMode.Clamp);
            Texture2D posterTex = AssetDatabase.LoadAssetAtPath<Texture2D>(posterTexPath);

            string matPath = $"{MaterialsDir}/Mat_Poster_Outpost1987.mat";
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
            mat.SetTexture("_BaseMap", posterTex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.32f);
            mat.SetFloat("_Metallic", 0.15f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void GenerateBuildingTextures(BuildingMatPreset preset, string albedoPath, string normalPath, string maskPath)
        {
            float[,] hf = new float[TexSize, TexSize];
            Color32[] albedoPx = new Color32[TexSize * TexSize];
            Color32[] maskPx = new Color32[TexSize * TexSize];
            int seed = (int)preset * 157 + 29;

            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;
                    float nLow = PeriodicFbm(u, v, 4, 4, seed);
                    float nMid = PeriodicFbm(u, v, 16, 3, seed + 41);
                    float nFine = PeriodicFbm(u, v, 48, 2, seed + 83);

                    float hVal;
                    Color col;
                    float metal;
                    float smooth;

                    switch (preset)
                    {
                        case BuildingMatPreset.ConcreteWeathered:
                            float seamX = Mathf.Min(Mathf.Abs((u * 2f) % 1f), 1f - Mathf.Abs((u * 2f) % 1f));
                            float seamY = Mathf.Min(Mathf.Abs((v * 2f) % 1f), 1f - Mathf.Abs((v * 2f) % 1f));
                            float seam = 1f - Mathf.Clamp01(Mathf.Min(seamX, seamY) * 60f);
                            float grime = Mathf.Clamp01((1f - v) * 0.45f + nLow * 0.55f);
                            hVal = 0.50f * nMid + 0.35f * nFine - 0.35f * seam;
                            col = Color.Lerp(new Color(0.36f, 0.36f, 0.33f), new Color(0.55f, 0.54f, 0.49f), nMid * 0.6f + nFine * 0.4f);
                            col = Color.Lerp(col, new Color(0.20f, 0.24f, 0.16f), grime * 0.35f);
                            col *= (1f - 0.35f * seam);
                            metal = 0f;
                            smooth = 0.16f + 0.10f * (1f - nFine);
                            break;

                        case BuildingMatPreset.ConcreteInterior:
                            hVal = 0.45f * nLow + 0.35f * nMid + 0.20f * nFine;
                            col = Color.Lerp(new Color(0.47f, 0.48f, 0.45f), new Color(0.64f, 0.63f, 0.58f), hVal);
                            metal = 0f;
                            smooth = 0.20f + 0.08f * nMid;
                            break;

                        case BuildingMatPreset.MetalRusted:
                            float rust = Mathf.Clamp01((nLow * 0.65f + nMid * 0.35f - 0.38f) * 2.5f);
                            hVal = 0.45f * nMid + 0.35f * nFine + 0.20f * rust;
                            Color steelCol = Color.Lerp(new Color(0.22f, 0.24f, 0.26f), new Color(0.32f, 0.34f, 0.36f), nFine);
                            Color rustCol = Color.Lerp(new Color(0.34f, 0.14f, 0.07f), new Color(0.52f, 0.23f, 0.10f), nMid);
                            col = Color.Lerp(steelCol, rustCol, rust);
                            metal = Mathf.Lerp(0.88f, 0.15f, rust);
                            smooth = Mathf.Lerp(0.48f, 0.14f, rust);
                            break;

                        case BuildingMatPreset.SteelDark:
                            float brush = PeriodicFbm(u * 4f, v * 0.5f, 16, 2, seed + 12);
                            hVal = 0.5f * brush + 0.3f * nMid + 0.2f * nFine;
                            col = Color.Lerp(new Color(0.14f, 0.16f, 0.18f), new Color(0.24f, 0.27f, 0.30f), hVal);
                            metal = 0.85f;
                            smooth = 0.45f + 0.15f * brush;
                            break;

                        case BuildingMatPreset.HazardYellowBlack:
                            float diag = ((u + v) * 6f) % 1f;
                            bool isYellow = diag < 0.5f;
                            float wear = Mathf.Clamp01((nMid - 0.55f) * 2.2f);
                            hVal = 0.5f * nMid + 0.5f * nFine;
                            Color yCol = new Color(0.82f, 0.60f, 0.08f);
                            Color bCol = new Color(0.11f, 0.11f, 0.12f);
                            col = isYellow ? yCol : bCol;
                            col = Color.Lerp(col, new Color(0.28f, 0.24f, 0.18f), wear * 0.48f);
                            metal = 0.25f;
                            smooth = 0.32f - 0.14f * wear;
                            break;

                        case BuildingMatPreset.WoodWeathered:
                            float plank = Mathf.Floor(v * 8f) / 8f;
                            float grain = PeriodicFbm(u * 0.5f, v * 8f + plank * 3.7f, 16, 3, seed + 91);
                            float pSeam = 1f - Mathf.Clamp01(Mathf.Min((v * 8f) % 1f, 1f - ((v * 8f) % 1f)) * 45f);
                            hVal = 0.65f * grain + 0.35f * nFine - 0.4f * pSeam;
                            col = Color.Lerp(new Color(0.21f, 0.15f, 0.10f), new Color(0.40f, 0.29f, 0.18f), grain);
                            col *= (1f - 0.45f * pSeam);
                            metal = 0f;
                            smooth = 0.18f + 0.08f * grain;
                            break;

                        default: // AsphaltCourtyard
                            float crack = 1f - Mathf.Abs(2f * nLow - 1f);
                            float crackLine = Mathf.Clamp01((crack - 0.90f) * 14f);
                            hVal = 0.45f * nFine + 0.35f * nMid - 0.55f * crackLine;
                            col = Color.Lerp(new Color(0.18f, 0.19f, 0.19f), new Color(0.28f, 0.29f, 0.28f), nFine);
                            col *= (1f - 0.45f * crackLine);
                            metal = 0f;
                            smooth = 0.15f + 0.08f * nMid;
                            break;
                    }

                    hf[y, x] = hVal;
                    int idx = y * TexSize + x;
                    albedoPx[idx] = (Color32)col;
                    byte mB = (byte)Mathf.RoundToInt(Mathf.Clamp01(metal) * 255f);
                    byte sB = (byte)Mathf.RoundToInt(Mathf.Clamp01(smooth) * 255f);
                    maskPx[idx] = new Color32(mB, 220, 0, sB);
                }
            }

            Color32[] normalPx = ComputeNormalMap(hf, TexSize, preset == BuildingMatPreset.SteelDark ? 1.8f : 3.2f);
            SavePng(albedoPath, albedoPx, TexSize, TexSize, linear: false);
            SavePng(normalPath, normalPx, TexSize, TexSize, linear: true);
            SavePng(maskPath, maskPx, TexSize, TexSize, linear: true);
        }

        private static void GenerateShatteredGlassTextures(string albedoPath, string normalPath)
        {
            const int s = 512;
            float[,] hf = new float[s, s];
            Color32[] albedo = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                float v = (float)y / s;
                for (int x = 0; x < s; x++)
                {
                    float u = (float)x / s;
                    float web = 1f - Mathf.Abs(2f * PeriodicFbm(u, v, 6, 3, 515) - 1f);
                    float crack = Mathf.Clamp01((web - 0.88f) * 12f);
                    float grime = PeriodicFbm(u, v, 4, 2, 616) * 0.25f;
                    hf[y, x] = crack;
                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.32f + 0.55f * crack + grime) * 255f);
                    byte tint = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.75f + 0.25f * crack) * 255f);
                    albedo[y * s + x] = new Color32((byte)(tint - 35), tint, tint, alpha);
                }
            }
            Color32[] normal = ComputeNormalMap(hf, s, 4.0f);
            SavePng(albedoPath, albedo, s, s, linear: false);
            SavePng(normalPath, normal, s, s, linear: true);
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

        private static void BuildPerimeterKitPrefabs()
        {
            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/Outpost_Perimeter_And_Gate.fbx");
            if (fbxAsset == null)
            {
                Debug.LogError("[LAST SIGNAL] Could not load Outpost_Perimeter_And_Gate.fbx");
                return;
            }

            GameObject tempRoot = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
            try
            {
                ExtractKitPrefab(tempRoot.transform, "Kit_MainGate", "PF_Outpost_MainGate", "BLDG_Outpost09_MainGate", "Outpost-09 Main Gate", new Vector3(11f, 5.5f, 8f));
                ExtractKitPrefab(tempRoot.transform, "Kit_Fence_Module_8m", "PF_Outpost_FenceModule", null, null, Vector3.zero);
                ExtractKitPrefab(tempRoot.transform, "Kit_Corner_Watchtower", "PF_Outpost_Watchtower", null, null, Vector3.zero);
                ExtractKitPrefab(tempRoot.transform, "Kit_Floodlight_Pole", "PF_Outpost_FloodlightPole", null, null, Vector3.zero);
            }
            finally
            {
                Object.DestroyImmediate(tempRoot);
            }
        }

        private static void ExtractKitPrefab(
            Transform parentRoot,
            string childName,
            string prefabName,
            string discoveryId,
            string discoveryTitle,
            Vector3 triggerSize)
        {
            Transform child = parentRoot.Find(childName);
            if (child == null)
            {
                Debug.LogError($"[LAST SIGNAL] Kit child '{childName}' not found in Outpost_Perimeter_And_Gate.fbx");
                return;
            }

            GameObject clone = Object.Instantiate(child.gameObject);
            clone.name = prefabName;
            clone.transform.position = Vector3.zero;
            clone.transform.rotation = Quaternion.identity;
            clone.transform.localScale = Vector3.one;

            AddStructuralBoxColliders(clone);
            if (!string.IsNullOrEmpty(discoveryId))
            {
                AttachDiscoveryTrigger(clone, discoveryId, discoveryTitle, triggerSize);
            }

            string pfPath = $"{PrefabsDir}/{prefabName}.prefab";
            PrefabUtility.SaveAsPrefabAsset(clone, pfPath);
            Object.DestroyImmediate(clone);
        }

        private static GameObject BuildHeroBuildingPrefab(
            string fbxName,
            string prefabName,
            string discoveryId,
            string discoveryTitle,
            Vector3 triggerSize)
        {
            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelsDir}/{fbxName}");
            if (fbxAsset == null)
            {
                Debug.LogError($"[LAST SIGNAL] Missing FBX '{fbxName}'");
                return null;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
            instance.name = prefabName;
            instance.transform.position = Vector3.zero;
            instance.transform.rotation = Quaternion.identity;

            AddStructuralBoxColliders(instance);
            AttachInteriorAtmosphere(instance, prefabName);
            AttachDiscoveryTrigger(instance, discoveryId, discoveryTitle, triggerSize);

            string pfPath = $"{PrefabsDir}/{prefabName}.prefab";
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(instance, pfPath);
            Object.DestroyImmediate(instance);
            return savedPrefab;
        }

        private static void AddStructuralBoxColliders(GameObject root)
        {
            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = mf.gameObject.name;
                bool shouldCollide = false;
                foreach (string prefix in SolidColliderPrefixes)
                {
                    if (n.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        shouldCollide = true;
                        break;
                    }
                }
                if (!shouldCollide || mf.sharedMesh == null) continue;

                // Remove any existing MeshCollider
                foreach (MeshCollider mc in mf.GetComponents<MeshCollider>())
                {
                    Object.DestroyImmediate(mc);
                }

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
            dzGo.transform.localPosition = new Vector3(0f, size.y * 0.5f, 0f);
            BoxCollider bc = dzGo.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = size;

            DiscoveryZone dz = dzGo.AddComponent<DiscoveryZone>();
            dz.locationId = id;
            dz.displayName = title;
            dz.zoneType = DiscoveryZoneType.Building;
            dz.isDiscovered = false;
        }

        private static void AttachInteriorAtmosphere(GameObject root, string prefabName)
        {
            GameObject fxRoot = new GameObject("Interior_Atmosphere");
            fxRoot.transform.SetParent(root.transform, false);

            if (prefabName.Contains("Building1"))
            {
                AddReflectionProbe(fxRoot.transform, "Probe_Bldg1", new Vector3(0f, 2.2f, 0f), new Vector3(18.5f, 4.2f, 14.5f));
                AddInteriorLight(fxRoot.transform, "Light_B1_Lobby", new Vector3(-4.5f, 3.6f, -3.5f), new Color(0.79f, 0.90f, 0.96f), 2.2f, 14f, castShadows: false, cullDistance: 75f);
                AddInteriorLight(fxRoot.transform, "Light_B1_SecOffice", new Vector3(-4.5f, 3.6f, 3.5f), new Color(1.00f, 0.68f, 0.30f), 1.8f, 12f, castShadows: false, cullDistance: 75f);
                AddInteriorLight(fxRoot.transform, "Light_B1_Storage", new Vector3(4.5f, 3.6f, 3.5f), new Color(0.79f, 0.90f, 0.96f), 1.9f, 13f, castShadows: false, cullDistance: 75f);
            }
            else if (prefabName.Contains("Building2"))
            {
                AddReflectionProbe(fxRoot.transform, "Probe_Bldg2", new Vector3(0f, 2.5f, 0f), new Vector3(24.5f, 4.6f, 18.5f));
                AddInteriorLight(fxRoot.transform, "Light_B2_OpsWest", new Vector3(-2.5f, 4.0f, 0f), new Color(0.78f, 0.89f, 0.96f), 2.6f, 16f, castShadows: true, cullDistance: 75f);
                AddInteriorLight(fxRoot.transform, "Light_B2_OpsEast", new Vector3(2.5f, 4.0f, 0f), new Color(1.00f, 0.65f, 0.28f), 2.0f, 14f, castShadows: false, cullDistance: 75f);
                AddInteriorLight(fxRoot.transform, "Light_B2_Director", new Vector3(8.5f, 4.0f, 6.0f), new Color(0.78f, 0.89f, 0.96f), 2.0f, 12f, castShadows: false, cullDistance: 75f);
            }
            else if (prefabName.Contains("NuclearLab"))
            {
                AddReflectionProbe(fxRoot.transform, "Probe_Lab_Bio", new Vector3(-4f, 2.8f, 0f), new Vector3(14f, 5.2f, 32f));
                AddReflectionProbe(fxRoot.transform, "Probe_Lab_Reactor", new Vector3(11f, 2.8f, -3.5f), new Vector3(21f, 5.2f, 26f));

                AddInteriorLight(fxRoot.transform, "Light_Lab_Airlock", new Vector3(-18.5f, 4.4f, 0f), new Color(1.00f, 0.56f, 0.14f), 2.4f, 12f, castShadows: false, cullDistance: 75f);
                AddInteriorLight(fxRoot.transform, "Light_Lab_BioGreen1", new Vector3(-4.5f, 4.6f, -5.0f), new Color(0.28f, 1.00f, 0.45f), 2.8f, 18f, castShadows: false, cullDistance: 75f);
                AddInteriorLight(fxRoot.transform, "Light_Lab_BioGreen2", new Vector3(-4.5f, 4.6f, 5.0f), new Color(0.28f, 1.00f, 0.45f), 2.8f, 18f, castShadows: false, cullDistance: 75f);
                AddInteriorLight(fxRoot.transform, "Light_Lab_ReactorAmber", new Vector3(11.0f, 4.8f, -3.5f), new Color(1.00f, 0.62f, 0.18f), 3.4f, 22f, castShadows: true, cullDistance: 75f);
                AddInteriorLight(fxRoot.transform, "Light_Lab_ReactorGreen", new Vector3(14.5f, 4.8f, -9.0f), new Color(0.30f, 1.00f, 0.48f), 2.5f, 18f, castShadows: false, cullDistance: 75f);
                AddInteriorLight(fxRoot.transform, "Light_Lab_Control", new Vector3(11.5f, 4.5f, 12.5f), new Color(0.65f, 0.88f, 0.98f), 2.4f, 14f, castShadows: false, cullDistance: 75f);

                // RadiationVFX_Group inside Nuclear Lab
                GameObject radGroup = new GameObject("RadiationVFX_Group");
                radGroup.transform.SetParent(root.transform, false);
                Material radMat = GetOrCreateRadiationMistMaterial();
                AddRadiationMistEmitter(radGroup.transform, "VFX_RadMist_Bio", new Vector3(-5.0f, 1.2f, 0f), new Vector3(7f, 1.5f, 14f), radMat);
                AddRadiationMistEmitter(radGroup.transform, "VFX_RadMist_Reactor", new Vector3(11.5f, 1.4f, -3.5f), new Vector3(14f, 2.0f, 16f), radMat);
            }
            else if (prefabName.Contains("SignalTower"))
            {
                AddReflectionProbe(fxRoot.transform, "Probe_TowerShack", new Vector3(-1.0f, 2.0f, -7.0f), new Vector3(5.2f, 3.4f, 4.2f));
                AddInteriorLight(fxRoot.transform, "Light_TowerShack", new Vector3(-1.0f, 3.2f, -7.0f), new Color(0.82f, 0.92f, 0.98f), 2.2f, 9f, castShadows: false, cullDistance: 75f);
                AddInteriorLight(fxRoot.transform, "Light_TowerBeacon", new Vector3(0f, 38.2f, 0f), new Color(0.22f, 1.0f, 0.42f), 4.0f, 18f, castShadows: false, cullDistance: 0f);
            }
        }

        private static void AddReflectionProbe(Transform parent, string name, Vector3 localPos, Vector3 boxSize)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            ReflectionProbe rp = go.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Realtime;
            rp.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            rp.boxProjection = true;
            rp.size = boxSize;
            rp.intensity = 0.85f;
        }

        private static void AddInteriorLight(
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
        }

        private static Material GetOrCreateRadiationMistMaterial()
        {
            string matPath = $"{MaterialsDir}/Mat_RadiationMist_VFX.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (mat == null)
            {
                mat = new Material(pShader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != pShader)
            {
                mat.shader = pShader;
            }
            Texture2D cloudTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Textures/Terrain/Smoke_SoftCloud.png");
            if (cloudTex != null) mat.SetTexture("_BaseMap", cloudTex);
            mat.SetColor("_BaseColor", new Color(0.28f, 1.0f, 0.42f, 0.22f));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void AddRadiationMistEmitter(Transform parent, string name, Vector3 localPos, Vector3 boxScale, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(2.2f, 4.2f);
            main.startColor = new Color(0.32f, 1.0f, 0.45f, 0.24f);
            main.maxParticles = 60;

            var em = ps.emission;
            em.rateOverTime = 8f;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = boxScale;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
        }

        // ======================================================================
        // 4. ASSEMBLE 160m x 140m COMPOUND ON (910, 54, 620)
        // ======================================================================
        private static void AssembleCompound(
            Terrain terrain,
            Material asphaltMat,
            GameObject pfBldg1,
            GameObject pfBldg2,
            GameObject pfLab,
            GameObject pfTower)
        {
            GameObject existing = GameObject.Find("Outpost09_Compound");
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject root = new GameObject("Outpost09_Compound");
            float baseY = terrain.transform.position.y;

            // Cracked Concrete/Asphalt Courtyard Pads across the 160m x 140m compound
            CreateCourtyardPad(root.transform, "Courtyard_MainPlaza", new Vector3(885f, 54.02f, 620f), new Vector3(105f, 0.12f, 96f), asphaltMat);
            CreateCourtyardPad(root.transform, "Courtyard_EntryRoad", new Vector3(846f, 54.02f, 620f), new Vector3(38f, 0.12f, 14f), asphaltMat);
            CreateCourtyardPad(root.transform, "Courtyard_LabApron", new Vector3(948f, 54.02f, 648f), new Vector3(54f, 0.12f, 44f), asphaltMat);

            GameObject pfGate = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsDir}/PF_Outpost_MainGate.prefab");
            GameObject pfFence = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsDir}/PF_Outpost_FenceModule.prefab");
            GameObject pfWatchtower = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsDir}/PF_Outpost_Watchtower.prefab");
            GameObject pfFlood = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsDir}/PF_Outpost_FloodlightPole.prefab");

            // West Main Gate facing West (-X) toward incoming Mountain Trail (sign faces outward -X)
            PlaceOnTerrain(pfGate, root.transform, terrain, baseY, 830f, 620f, sink: 0.25f, yawDeg: -90f);

            // Building 1 (Security Wing) in SW Courtyard — Main door faces North (+Z) into central plaza, Side door faces West (-X)
            PlaceOnTerrain(pfBldg1, root.transform, terrain, baseY, 868f, 582f, sink: 0.30f, yawDeg: 0f);

            // Building 2 (Ops Command) in NW Courtyard — Sliding door faces West (-X), Director panoramic windows face East (+X) toward Nuclear Lab
            PlaceOnTerrain(pfBldg2, root.transform, terrain, baseY, 870f, 656f, sink: 0.30f, yawDeg: 180f);

            // Nuclear Lab Complex anchoring East/NE sector — Airlock faces West (-X) toward central courtyard
            PlaceOnTerrain(pfLab, root.transform, terrain, baseY, 946f, 648f, sink: 0.30f, yawDeg: 180f);

            // Signal Tower Complex (38m) on SE ridge edge — Shack doorway faces North (+Z) into courtyard
            PlaceOnTerrain(pfTower, root.transform, terrain, baseY, 960f, 578f, sink: 0.30f, yawDeg: 0f);

            // Perimeter Fence Ring (160m x 140m: X in [830, 990], Z in [550, 690])
            GameObject fenceGroup = new GameObject("Perimeter_Fences");
            fenceGroup.transform.SetParent(root.transform, false);

            // South & North fence lines (X = 834..986, step 8m)
            for (float x = 834f; x <= 986f; x += 8f)
            {
                PlaceOnTerrain(pfFence, fenceGroup.transform, terrain, baseY, x, 550f, sink: 0.25f, yawDeg: 0f);
                // Leave North Coastal Trail exit opening around X in [908, 922]
                if (x < 908f || x > 922f)
                {
                    PlaceOnTerrain(pfFence, fenceGroup.transform, terrain, baseY, x, 690f, sink: 0.25f, yawDeg: 180f);
                }
            }
            // West & East fence lines (Z = 554..686, step 8m)
            for (float z = 554f; z <= 686f; z += 8f)
            {
                // Leave West Main Gate opening around Z in [613, 627]
                if (z < 613f || z > 627f)
                {
                    PlaceOnTerrain(pfFence, fenceGroup.transform, terrain, baseY, 830f, z, sink: 0.25f, yawDeg: 90f);
                }
                PlaceOnTerrain(pfFence, fenceGroup.transform, terrain, baseY, 990f, z, sink: 0.25f, yawDeg: -90f);
            }

            // 4 Corner Watchtowers
            PlaceOnTerrain(pfWatchtower, root.transform, terrain, baseY, 833f, 553f, sink: 0.25f, yawDeg: 45f);
            PlaceOnTerrain(pfWatchtower, root.transform, terrain, baseY, 833f, 687f, sink: 0.25f, yawDeg: 135f);
            PlaceOnTerrain(pfWatchtower, root.transform, terrain, baseY, 987f, 553f, sink: 0.25f, yawDeg: -45f);
            PlaceOnTerrain(pfWatchtower, root.transform, terrain, baseY, 987f, 687f, sink: 0.25f, yawDeg: -135f);

            // Courtyard Floodlight Poles
            PlaceOnTerrain(pfFlood, root.transform, terrain, baseY, 848f, 608f, sink: 0.25f, yawDeg: 20f);
            PlaceOnTerrain(pfFlood, root.transform, terrain, baseY, 848f, 632f, sink: 0.25f, yawDeg: 160f);
            PlaceOnTerrain(pfFlood, root.transform, terrain, baseY, 908f, 604f, sink: 0.25f, yawDeg: -45f);
            PlaceOnTerrain(pfFlood, root.transform, terrain, baseY, 914f, 672f, sink: 0.25f, yawDeg: 180f);
            PlaceOnTerrain(pfFlood, root.transform, terrain, baseY, 938f, 594f, sink: 0.25f, yawDeg: -90f);

            // Keep warning barrier blocks in front of Nuclear Lab Airlock (leaving clear center lane)
            Material hazardMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/Mat_Hazard_YellowBlack.mat");
            CreateCourtyardPad(root.transform, "Lab_Barrier_North", new Vector3(920f, 54.45f, 652.5f), new Vector3(0.8f, 1.0f, 3.2f), hazardMat);
            CreateCourtyardPad(root.transform, "Lab_Barrier_South", new Vector3(920f, 54.45f, 643.5f), new Vector3(0.8f, 1.0f, 3.2f), hazardMat);
        }

        private static GameObject PlaceOnTerrain(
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

        private static void CreateCourtyardPad(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = name;
            pad.transform.SetParent(parent, false);
            pad.transform.position = pos;
            pad.transform.localScale = scale;
            pad.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        // ======================================================================
        // 5. STAGE B3 VERIFICATION SUITE
        // ======================================================================
        private static void VerifyOutpost09(Terrain terrain)
        {
            GameObject compound = GameObject.Find("Outpost09_Compound");
            if (compound == null)
            {
                Debug.LogError("[LAST SIGNAL] Outpost09_Compound missing!");
                return;
            }

            Debug.Log("=== [LAST SIGNAL] Stage B3 Outpost-09 Verification ===");

            // A. Verify all required interactive child meshes/pivots exist
            string[] requiredChildren =
            {
                "Gate_Door_Left", "Gate_Door_Right",
                "Door_Bldg1_Main", "Door_Bldg1_Side", "Plaque_Outpost1987",
                "Door_Bldg2_Sliding", "Panel_Bldg2_Keypad", "Circuit_JunctionBox",
                "Door_Lab_Airlock", "Lab_GeneratorRack", "Lab_RadioControlDesk", "Emergency_Vent_Override_Panel",
                "Vent_Flap_01", "Vent_Flap_02", "Vent_Flap_03",
                "Tower_JunctionBox", "Tower_StatusLight", "Tower_Dish_Pivot"
            };

            var foundTransforms = new Dictionary<string, Transform>();
            foreach (Transform t in compound.GetComponentsInChildren<Transform>(true))
            {
                if (!foundTransforms.ContainsKey(t.name))
                {
                    foundTransforms[t.name] = t;
                }
            }

            bool allFound = true;
            foreach (string req in requiredChildren)
            {
                if (foundTransforms.TryGetValue(req, out Transform t))
                {
                    Debug.Log($"[PASS] Interactive Part '{req}' found at world {t.position}");
                }
                else
                {
                    Debug.LogError($"[FAIL] Required interactive part '{req}' NOT found in Outpost09_Compound!");
                    allFound = false;
                }
            }

            // B. Verify zero MeshColliders & zero pink/missing shaders
            MeshCollider[] badCols = compound.GetComponentsInChildren<MeshCollider>(true);
            if (badCols.Length > 0)
            {
                Debug.LogError($"[FAIL] Found {badCols.Length} MeshCollider(s) inside Outpost09_Compound! BoxColliders only.");
            }
            else
            {
                Debug.Log("[PASS] Zero MeshColliders in Outpost09_Compound.");
            }

            int badShaders = 0;
            foreach (Renderer r in compound.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || m.shader.name.Contains("Error"))
                    {
                        badShaders++;
                    }
                }
            }
            if (badShaders > 0) Debug.LogError($"[FAIL] Found {badShaders} renderer material(s) with null/error shader!");
            else Debug.Log("[PASS] All Outpost09_Compound materials use valid URP shaders.");

            // C. Verify all DiscoveryZones active and isTrigger
            DiscoveryZone[] allZones = Object.FindObjectsByType<DiscoveryZone>();
            int inactiveOrBad = 0;
            foreach (DiscoveryZone dz in allZones)
            {
                Collider c = dz.GetComponent<Collider>();
                if (!dz.gameObject.activeInHierarchy || c == null || !c.isTrigger)
                {
                    inactiveOrBad++;
                    Debug.LogError($"[FAIL] DiscoveryZone '{dz.locationId}' inactive or non-trigger.");
                }
            }
            Debug.Log($"[{(inactiveOrBad == 0 ? "PASS" : "FAIL")}] Verified {allZones.Length} active DiscoveryZone triggers.");

            // D. 1.8m Capsule Doorway & Interior Corridor Clearance Checks
            int capsuleFails = Verify18mCapsuleClearances(compound);

            if (allFound && badCols.Length == 0 && badShaders == 0 && inactiveOrBad == 0 && capsuleFails == 0)
            {
                Debug.Log("[LAST SIGNAL] ALL STAGE B3 STRUCTURAL & CLEARANCE CHECKS PASSED.");
            }
        }

        private static int Verify18mCapsuleClearances(GameObject compound)
        {
            Physics.SyncTransforms();

            // Temporarily disable openable door leaf colliders (simulating doors opened during traversal)
            List<Collider> disabledDoors = new List<Collider>();
            foreach (Collider col in compound.GetComponentsInChildren<Collider>(true))
            {
                string n = col.gameObject.name;
                if (n.StartsWith("Door_", StringComparison.Ordinal) || n.StartsWith("Gate_Door_", StringComparison.Ordinal))
                {
                    if (col.enabled)
                    {
                        col.enabled = false;
                        disabledDoors.Add(col);
                    }
                }
            }
            Physics.SyncTransforms();

            try
            {
                Transform b1 = FindChildByPrefix(compound.transform, "PF_Outpost_Building1_SecurityWing");
                Transform b2 = FindChildByPrefix(compound.transform, "PF_Outpost_Building2_OpsCommand");
                Transform lab = FindChildByPrefix(compound.transform, "PF_Outpost_NuclearLab_Complex");
                Transform tower = FindChildByPrefix(compound.transform, "PF_Outpost_SignalTower_Complex");

                int passCount = 0;
                int failCount = 0;

                // Helper converting Blender local (bx, by, bz) to Unity local (-bx, bz, by) on imported FBX root
                // Wait: verify actual transform using Door_* localPosition so handedness is 100% certain!
                CheckLocalWaypoints(b1, "Building1", new[]
                {
                    ("MainDoorway",   new Vector3(-4.0f, 0.42f, -7.0f)),
                    ("LobbyCenter",   new Vector3(-4.5f, 0.42f, -3.5f)),
                    ("LobbyToOffice", new Vector3(-5.8f, 0.42f,  0.0f)),
                    ("SecOffice",     new Vector3(-4.5f, 0.42f,  2.8f)),
                    ("OfficeToBay",   new Vector3( 0.0f, 0.42f,  3.6f)),
                    ("StorageBay",    new Vector3( 4.0f, 0.42f,  3.2f)),
                    ("SideDoorway",   new Vector3( 9.0f, 0.42f,  3.0f)),
                    ("BayToUtility",  new Vector3( 4.6f, 0.42f,  0.0f)),
                    ("UtilityRoom",   new Vector3( 4.0f, 0.42f, -3.5f)),
                }, ref passCount, ref failCount);

                CheckLocalWaypoints(b2, "Building2", new[]
                {
                    ("SlidingDoor",   new Vector3(-12.0f, 0.42f,  0.0f)),
                    ("Vestibule",     new Vector3( -9.5f, 0.42f,  0.0f)),
                    ("VestArchway",   new Vector3( -7.0f, 0.42f,  0.0f)),
                    ("OpsHallCenter", new Vector3( -1.0f, 0.42f,  0.0f)),
                    ("ToMedical",     new Vector3(  5.0f, 0.42f, -5.9f)),
                    ("ToServer",      new Vector3(  5.0f, 0.42f,  0.0f)),
                    ("ToDirector",    new Vector3(  5.0f, 0.42f,  6.0f)),
                    ("DirectorRoom",  new Vector3(  7.2f, 0.42f,  6.0f)),
                }, ref passCount, ref failCount);

                CheckLocalWaypoints(lab, "NuclearLab", new[]
                {
                    ("AirlockOuter",  new Vector3(-21.0f, 0.42f,  0.0f)),
                    ("AirlockInner",  new Vector3(-16.0f, 0.42f,  0.0f)),
                    ("DeconCorridor", new Vector3(-12.5f, 0.42f,  0.0f)),
                    ("BioWingCenter", new Vector3( -2.5f, 0.42f,  0.0f)),
                    ("BioToAlcoveS",  new Vector3( -4.1f, 0.42f, -10.5f)),
                    ("BioToAlcoveN",  new Vector3( -4.1f, 0.42f,  10.5f)),
                    ("ReactorEntry",  new Vector3(  1.0f, 0.42f,  0.0f)),
                    ("ReactorArenaW", new Vector3(  4.5f, 0.42f, -3.5f)),
                    ("ReactorArenaE", new Vector3( 16.0f, 0.42f, -3.5f)),
                    ("ControlDoor",   new Vector3(  4.5f, 0.42f,  9.0f)),
                    ("ControlRoom",   new Vector3( 10.5f, 0.42f, 11.5f)),
                }, ref passCount, ref failCount);

                CheckLocalWaypoints(tower, "SignalTowerShack", new[]
                {
                    ("ShackDoor",     new Vector3(-1.0f, 0.42f, -9.0f)),
                    ("ShackInterior", new Vector3(-1.0f, 0.42f, -7.6f)),
                }, ref passCount, ref failCount);

                Debug.Log($"=== [LAST SIGNAL] 1.8m Capsule Clearance Summary: {passCount} PASS, {failCount} FAIL ===");
                return failCount;
            }
            finally
            {
                foreach (Collider c in disabledDoors) c.enabled = true;
                Physics.SyncTransforms();
            }
        }

        private static void CheckLocalWaypoints(
            Transform buildingRoot,
            string label,
            (string name, Vector3 blenderPos)[] pts,
            ref int passCount,
            ref int failCount)
        {
            if (buildingRoot == null)
            {
                failCount++;
                Debug.LogError($"[FAIL] Missing building root for {label}");
                return;
            }

            // Blender FBX export (-Z Forward, Y Up) maps Blender (bx, by, bz) -> Unity (-bx, bz, -by)
            foreach (var (wpName, bPos) in pts)
            {
                Vector3 localUnity = new Vector3(-bPos.x, bPos.y, -bPos.z);
                Vector3 worldFloor = buildingRoot.TransformPoint(localUnity);
                // Capsule radius = 0.35m -> p0 = floor + 0.42m, p1 = floor + 1.48m gives 1.76m total height above floor+0.07m clearance
                Vector3 p0 = worldFloor + new Vector3(0f, 0.42f, 0f);
                Vector3 p1 = worldFloor + new Vector3(0f, 1.48f, 0f);

                bool blocked = Physics.CheckCapsule(p0, p1, 0.35f, ~0, QueryTriggerInteraction.Ignore);
                if (blocked)
                {
                    Collider[] hits = Physics.OverlapCapsule(p0, p1, 0.35f, ~0, QueryTriggerInteraction.Ignore);
                    string hitNames = string.Join(", ", Array.ConvertAll(hits, h => h.gameObject.name));
                    Debug.LogError($"[FAIL] 1.8m Capsule BLOCKED at {label}.{wpName} (world {worldFloor}) by: {hitNames}");
                    failCount++;
                }
                else
                {
                    passCount++;
                }
            }
        }

        private static Transform FindChildByPrefix(Transform parent, string prefix)
        {
            foreach (Transform t in parent)
            {
                if (t.name.StartsWith(prefix, StringComparison.Ordinal)) return t;
            }
            return null;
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
            float sum = 0f;
            float amp = 0.5f;
            float norm = 0f;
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
            float fx = u * period;
            float fy = v * period;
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

            float v00 = Hash01(ix0, iy0, seed);
            float v10 = Hash01(ix1, iy0, seed);
            float v01 = Hash01(ix0, iy1, seed);
            float v11 = Hash01(ix1, iy1, seed);

            return Mathf.Lerp(Mathf.Lerp(v00, v10, tx), Mathf.Lerp(v01, v11, tx), ty);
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

        private static void ConfigureTex(string assetPath, bool isNormal, bool isLinear, TextureWrapMode wrap)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            bool dirty = false;
            TextureImporterType targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != targetType) { importer.textureType = targetType; dirty = true; }
            if (importer.sRGBTexture != !isLinear) { importer.sRGBTexture = !isLinear; dirty = true; }
            if (importer.wrapMode != wrap) { importer.wrapMode = wrap; dirty = true; }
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
