using System;
using System.Collections.Generic;
using System.IO;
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
    public static class KoraAtollEnvironmentBuilder
    {
        private const string FoliageModelsDir = "Assets/_Project/Models/Foliage";
        private const string FoliageMatsDir = "Assets/_Project/Materials/Foliage";
        private const string FoliageTexDir = "Assets/_Project/Textures/Foliage";
        private const string FoliagePrefabsDir = "Assets/_Project/Prefabs/Foliage";
        private const string TrailMaskPath = "Assets/_Project/Terrain/KoraAtoll_TrailMask.png";

        [MenuItem("LAST SIGNAL/Populate Jungle & Atmosphere")]
        public static void PopulateJungleAndAtmosphere()
        {
            EnsureFolder("Assets/_Project/Materials");
            EnsureFolder(FoliageMatsDir);
            EnsureFolder("Assets/_Project/Prefabs");
            EnsureFolder(FoliagePrefabsDir);

            Terrain terrain = GameObject.Find("KoraAtoll_Terrain")?.GetComponent<Terrain>();
            if (terrain == null)
            {
                Debug.LogError("[LAST SIGNAL] KoraAtoll_Terrain not found in scene!");
                return;
            }

            // 1. Foliage PBR Materials & Remap 7 FBXs
            Dictionary<string, Material> matMap = BuildFoliageMaterials();
            string[] fbxFiles =
            {
                "Tree_CoconutPalm_Tall.fbx",
                "Tree_CoconutPalm_Curved.fbx",
                "Tree_JungleCanopy_A.fbx",
                "Tree_JungleCanopy_B.fbx",
                "Foliage_TropicalFern.fbx",
                "Foliage_JungleBush.fbx",
                "Foliage_TallGrassClump.fbx"
            };
            foreach (string fbx in fbxFiles)
            {
                RemapFbx($"{FoliageModelsDir}/{fbx}", matMap);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 2. Build Foliage Prefabs with LODGroups & Trunk Colliders
            GameObject pfPalmTall = BuildFoliagePrefab("Tree_CoconutPalm_Tall.fbx", "PF_Tree_CoconutPalm_Tall", isTree: true, trunkRadius: 0.30f, trunkHeight: 9f);
            GameObject pfPalmCurved = BuildFoliagePrefab("Tree_CoconutPalm_Curved.fbx", "PF_Tree_CoconutPalm_Curved", isTree: true, trunkRadius: 0.30f, trunkHeight: 8f);
            GameObject pfCanopyA = BuildFoliagePrefab("Tree_JungleCanopy_A.fbx", "PF_Tree_JungleCanopy_A", isTree: true, trunkRadius: 0.55f, trunkHeight: 10f);
            GameObject pfCanopyB = BuildFoliagePrefab("Tree_JungleCanopy_B.fbx", "PF_Tree_JungleCanopy_B", isTree: true, trunkRadius: 0.65f, trunkHeight: 11f);
            GameObject pfFern = BuildFoliagePrefab("Foliage_TropicalFern.fbx", "PF_Foliage_TropicalFern", isTree: false, 0f, 0f);
            GameObject pfBush = BuildFoliagePrefab("Foliage_JungleBush.fbx", "PF_Foliage_JungleBush", isTree: false, 0f, 0f);
            BuildFoliagePrefab("Foliage_TallGrassClump.fbx", "PF_Foliage_TallGrassClump", isTree: false, 0f, 0f);

            // 3. Register Prototypes & Biome-Aware Tropical Scattering
            ScatterTropicalJungle(terrain, pfPalmTall, pfPalmCurved, pfCanopyA, pfCanopyB, pfBush, pfFern);

            // 4. WindZone, Custom URP Ocean Shader & Local Atmosphere Volumes
            CreateTropicalWindZone();
            UpgradeOceanShader();
            CreateLocalAtmosphereVolumes();

            // 5. Bake NavMesh across Terrain, Compound, Caves & SS Horizon
            BakeWorldNavMesh();

            // 6. Verify Stage 4B Sightlines, Shaders, Foliage & NavMesh
            VerifyStage4B(terrain);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[LAST SIGNAL] Stage 4B jungle population, ocean shader, local volumes, and NavMesh complete.");
        }

        // ======================================================================
        // 1. FOLIAGE MATERIALS & PREFABS
        // ======================================================================
        private static Dictionary<string, Material> BuildFoliageMaterials()
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            var dict = new Dictionary<string, Material>();

            dict["Mat_PalmBark"] = CreateBarkMat("Mat_PalmBark", "PalmBark", litShader);
            dict["Mat_JungleBark"] = CreateBarkMat("Mat_JungleBark", "JungleBark", litShader);
            dict["Mat_PalmFrond"] = CreateLeafMat("Mat_PalmFrond", "PalmFrond", litShader, new Color(0.95f, 1.0f, 0.90f));
            dict["Mat_JungleCanopy"] = CreateLeafMat("Mat_JungleCanopy", "JungleCanopy", litShader, new Color(0.92f, 1.0f, 0.88f));
            dict["Mat_TropicalFern"] = CreateLeafMat("Mat_TropicalFern", "TropicalFern", litShader, new Color(0.94f, 1.0f, 0.88f));
            dict["Mat_TallGrass"] = CreateLeafMat("Mat_TallGrass", "TallGrass", litShader, new Color(0.96f, 1.0f, 0.86f));

            return dict;
        }

        private static Material CreateBarkMat(string matName, string texPrefix, Shader litShader)
        {
            string albedoPath = $"{FoliageTexDir}/{texPrefix}_Albedo.png";
            string normalPath = $"{FoliageTexDir}/{texPrefix}_Normal.png";
            ConfigureTex(albedoPath, isNormal: false, isLinear: false, TextureWrapMode.Repeat);
            ConfigureTex(normalPath, isNormal: true, isLinear: true, TextureWrapMode.Repeat);

            string matPath = $"{FoliageMatsDir}/{matName}.mat";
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
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_BumpScale", 1.15f);
            mat.SetFloat("_Smoothness", 0.15f);
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateLeafMat(string matName, string texPrefix, Shader litShader, Color tint)
        {
            string albedoPath = $"{FoliageTexDir}/{texPrefix}_Albedo.png";
            string normalPath = $"{FoliageTexDir}/{texPrefix}_Normal.png";
            ConfigureTex(albedoPath, isNormal: false, isLinear: false, TextureWrapMode.Clamp);
            if (File.Exists(normalPath))
            {
                ConfigureTex(normalPath, isNormal: true, isLinear: true, TextureWrapMode.Clamp);
            }

            string matPath = $"{FoliageMatsDir}/{matName}.mat";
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
            if (File.Exists(normalPath))
            {
                mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
                mat.SetFloat("_BumpScale", 0.85f);
                mat.EnableKeyword("_NORMALMAP");
            }
            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.40f);
            mat.SetFloat("_Cull", 0f); // Double-sided foliage
            mat.SetFloat("_Smoothness", 0.28f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void RemapFbx(string fbxPath, Dictionary<string, Material> matMap)
        {
            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError($"[LAST SIGNAL] Missing Foliage FBX '{fbxPath}'");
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

        private static GameObject BuildFoliagePrefab(
            string fbxName,
            string prefabName,
            bool isTree,
            float trunkRadius,
            float trunkHeight)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{FoliageModelsDir}/{fbxName}");
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            inst.name = prefabName;
            inst.transform.position = Vector3.zero;
            inst.transform.rotation = Quaternion.identity;

            if (isTree)
            {
                var lod0Renderers = new List<Renderer>();
                var lod1Renderers = new List<Renderer>();
                foreach (MeshRenderer mr in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr.gameObject.name.Contains("LOD1"))
                        lod1Renderers.Add(mr);
                    else
                        lod0Renderers.Add(mr);
                }

                if (lod0Renderers.Count > 0 && lod1Renderers.Count > 0)
                {
                    LODGroup lg = inst.GetComponent<LODGroup>();
                    if (lg == null) lg = inst.AddComponent<LODGroup>();
                    lg.SetLODs(new[]
                    {
                        new LOD(0.30f, lod0Renderers.ToArray()),
                        new LOD(0.05f, lod1Renderers.ToArray()),
                    });
                    lg.RecalculateBounds();
                }

                CapsuleCollider cc = inst.GetComponent<CapsuleCollider>();
                if (cc == null) cc = inst.AddComponent<CapsuleCollider>();
                cc.radius = trunkRadius;
                cc.height = trunkHeight;
                cc.center = new Vector3(0f, trunkHeight * 0.5f, 0f);
            }
            else
            {
                Renderer[] rs = inst.GetComponentsInChildren<Renderer>(true);
                if (rs.Length > 0)
                {
                    LODGroup lg = inst.GetComponent<LODGroup>();
                    if (lg == null) lg = inst.AddComponent<LODGroup>();
                    lg.SetLODs(new[] { new LOD(0.08f, rs) });
                    lg.RecalculateBounds();
                }
            }

            string pfPath = $"{FoliagePrefabsDir}/{prefabName}.prefab";
            GameObject pf = PrefabUtility.SaveAsPrefabAsset(inst, pfPath);
            Object.DestroyImmediate(inst);
            return pf;
        }

        // ======================================================================
        // 2. BIOME-AWARE TROPICAL JUNGLE SCATTERING
        // ======================================================================
        private static void ScatterTropicalJungle(
            Terrain terrain,
            GameObject pfPalmTall,
            GameObject pfPalmCurved,
            GameObject pfCanopyA,
            GameObject pfCanopyB,
            GameObject pfBush,
            GameObject pfFern)
        {
            TerrainData data = terrain.terrainData;

            data.treePrototypes = new[]
            {
                new TreePrototype { prefab = pfPalmTall, bendFactor = 0.25f },
                new TreePrototype { prefab = pfPalmCurved, bendFactor = 0.25f },
                new TreePrototype { prefab = pfCanopyA, bendFactor = 0.15f },
                new TreePrototype { prefab = pfCanopyB, bendFactor = 0.15f },
                new TreePrototype { prefab = pfBush, bendFactor = 0.35f },
                new TreePrototype { prefab = pfFern, bendFactor = 0.45f },
            };

            // Detail prototypes (Tall Grass + Tropical Fern tufts)
            Texture2D grassTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{FoliageTexDir}/TallGrass_Albedo.png");
            Texture2D fernTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{FoliageTexDir}/TropicalFern_Albedo.png");
            data.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototypeTexture = grassTex,
                    renderMode = DetailRenderMode.Grass,
                    healthyColor = new Color(0.28f, 0.52f, 0.16f),
                    dryColor = new Color(0.46f, 0.48f, 0.18f),
                    minWidth = 0.9f, maxWidth = 1.6f,
                    minHeight = 0.7f, maxHeight = 1.4f,
                    noiseSpread = 0.2f,
                },
                new DetailPrototype
                {
                    prototypeTexture = fernTex,
                    renderMode = DetailRenderMode.Grass,
                    healthyColor = new Color(0.20f, 0.46f, 0.14f),
                    dryColor = new Color(0.34f, 0.44f, 0.16f),
                    minWidth = 1.1f, maxWidth = 1.8f,
                    minHeight = 0.8f, maxHeight = 1.4f,
                    noiseSpread = 0.25f,
                }
            };

            // Load TrailMask for strict trail exclusion
            Color32[] trailPx = null;
            int trailW = 0, trailH = 0;
            Texture2D trailTex = LoadReadableTrailMask();
            if (trailTex != null)
            {
                trailW = trailTex.width;
                trailH = trailTex.height;
                trailPx = trailTex.GetPixels32();
            }

            var rng = new System.Random(4209);
            var instances = new List<TreeInstance>(5200);
            float sizeX = data.size.x;
            float sizeZ = data.size.z;

            // Grid jittered scatter across 1200m x 1200m (step 11.5m -> ~10,800 candidates -> ~4,400 valid instances)
            const float step = 11.5f;
            for (float wz = 60f; wz < sizeZ - 60f; wz += step)
            {
                for (float wx = 60f; wx < sizeX - 60f; wx += step)
                {
                    float x = wx + (float)(rng.NextDouble() - 0.5) * step * 0.85f;
                    float z = wz + (float)(rng.NextDouble() - 0.5) * step * 0.85f;
                    float nx = x / sizeX;
                    float nz = z / sizeZ;

                    float y = data.GetInterpolatedHeight(nx, nz);
                    if (y < 14.7f) continue; // underwater / wet surf

                    float slope = data.GetSteepness(nx, nz);
                    if (slope > 38f) continue;

                    if (IsExcludedLocation(x, z, nx, nz, y, trailPx, trailW, trailH)) continue;

                    int protoIdx;
                    float scaleBase;
                    double roll = rng.NextDouble();

                    if (y < 22.0f)
                    {
                        // Beach / coastal belt: Coconut palms + coastal bushes
                        if (slope > 24f || roll > 0.62) continue;
                        protoIdx = roll < 0.26 ? 0 : (roll < 0.50 ? 1 : 4);
                        scaleBase = protoIdx <= 1 ? (0.85f + (float)rng.NextDouble() * 0.35f) : (0.9f + (float)rng.NextDouble() * 0.4f);
                    }
                    else if (y <= 95.0f)
                    {
                        // Dense inland tropical jungle valleys & ridges
                        if (slope > 29f)
                        {
                            if (roll > 0.30) continue;
                            protoIdx = roll < 0.15 ? 4 : 5; // hardy cliff shrubs/ferns
                            scaleBase = 0.85f + (float)rng.NextDouble() * 0.45f;
                        }
                        else
                        {
                            if (roll > 0.72) continue;
                            if (roll < 0.22) protoIdx = 2; // JungleCanopy_A
                            else if (roll < 0.40) protoIdx = 3; // JungleCanopy_B
                            else if (roll < 0.46) protoIdx = 0; // occasional tall palm
                            else if (roll < 0.59) protoIdx = 4; // JungleBush
                            else protoIdx = 5; // TropicalFern
                            scaleBase = protoIdx <= 3 ? (0.85f + (float)rng.NextDouble() * 0.45f) : (0.95f + (float)rng.NextDouble() * 0.55f);
                        }
                    }
                    else
                    {
                        // High mountain ridges (> 95m): sparse hardy shrubs & ferns
                        if (slope > 32f || roll > 0.32) continue;
                        protoIdx = roll < 0.20 ? 4 : 5;
                        scaleBase = 0.75f + (float)rng.NextDouble() * 0.35f;
                    }

                    // Sightline cone check for tall trees (canopy height ~15-18m)
                    if (protoIdx <= 3 && BlocksOverlookSightlines(x, y + 17f * scaleBase, z))
                    {
                        continue;
                    }

                    instances.Add(new TreeInstance
                    {
                        prototypeIndex = protoIdx,
                        position = new Vector3(nx, y / data.size.y, nz),
                        widthScale = scaleBase,
                        heightScale = scaleBase * (0.92f + (float)rng.NextDouble() * 0.16f),
                        rotation = (float)(rng.NextDouble() * Math.PI * 2.0),
                        color = Color32.Lerp(new Color32(215, 225, 210, 255), Color32.Lerp(new Color32(235, 245, 225, 255), new Color32(255, 255, 255, 255), (float)rng.NextDouble()), (float)rng.NextDouble()),
                        lightmapColor = Color.white,
                    });
                }
            }

            data.treeInstances = instances.ToArray();

            // Paint dense detail grass & fern maps in jungle valleys (excluding trails, beaches, compound, landmarks)
            const int detRes = 512;
            data.SetDetailResolution(detRes, 16);
            int[,] grassMap = new int[detRes, detRes];
            int[,] fernMap = new int[detRes, detRes];

            for (int dz = 0; dz < detRes; dz++)
            {
                float nz = (float)dz / (detRes - 1);
                float z = nz * sizeZ;
                for (int dx = 0; dx < detRes; dx++)
                {
                    float nx = (float)dx / (detRes - 1);
                    float x = nx * sizeX;
                    float y = data.GetInterpolatedHeight(nx, nz);
                    float slope = data.GetSteepness(nx, nz);

                    if (y < 18.2f || y > 102f || slope > 28f) continue;
                    if (IsExcludedLocation(x, z, nx, nz, y, trailPx, trailW, trailH, trailThresh: 0.22f)) continue;

                    float n = Mathf.PerlinNoise(nx * 24f + 1.5f, nz * 24f + 3.2f);
                    if (n > 0.35f)
                    {
                        grassMap[dz, dx] = Mathf.Clamp(Mathf.RoundToInt((n - 0.35f) * 14f), 1, 7);
                    }
                    float n2 = Mathf.PerlinNoise(nx * 36f + 8.1f, nz * 36f + 6.4f);
                    if (n2 > 0.56f && y < 80f)
                    {
                        fernMap[dz, dx] = Mathf.Clamp(Mathf.RoundToInt((n2 - 0.56f) * 10f), 1, 4);
                    }
                }
            }
            data.SetDetailLayer(0, 0, 0, grassMap);
            data.SetDetailLayer(0, 0, 1, fernMap);
            EditorUtility.SetDirty(data);

            terrain.treeDistance = 650f;
            terrain.treeBillboardDistance = 160f;
            terrain.treeCrossFadeLength = 24f;
            terrain.detailObjectDistance = 140f;
            terrain.detailObjectDensity = 0.85f;
        }

        private static bool IsExcludedLocation(
            float x, float z, float nx, float nz, float y,
            Color32[] trailPx, int trailW, int trailH, float trailThresh = 0.12f)
        {
            // Dirt trails from TrailMask
            if (trailPx != null)
            {
                int tx = Mathf.Clamp(Mathf.RoundToInt(nx * (trailW - 1)), 0, trailW - 1);
                int tz = Mathf.Clamp(Mathf.RoundToInt(nz * (trailH - 1)), 0, trailH - 1);
                if (trailPx[tz * trailW + tx].r / 255f > trailThresh) return true;
            }

            // Entire Outpost-09 160m x 140m compound + outer perimeter buffer
            if (x >= 818f && x <= 1002f && z >= 538f && z <= 702f) return true;

            // Landmarks & Clearings
            if (DistSq(x, z, 600f, 170f) < 28f * 28f) return true;   // Landing
            if (DistSq(x, z, 600f, 440f) < 22f * 22f) return true;   // Overlook
            if (DistSq(x, z, 260f, 580f) < 52f * 52f) return true;   // Crashed Plane
            if (DistSq(x, z, 950f, 840f) < 24f * 24f) return true;   // Cave 1 Mouth
            if (x >= 926f && x <= 958f && z >= 834f && z <= 874f) return true; // Cave 1 Interior
            if (DistSq(x, z, 830f, 970f) < 24f * 24f) return true;   // Cave 2 Mouth
            if (x >= 826f && x <= 862f && z >= 944f && z <= 976f) return true; // Cave 2 Interior
            if (DistSq(x, z, 650f, 1055f) < 58f * 58f) return true;  // Ship Cove + ramp
            if (DistSq(x, z, 410f, 320f) < 18f * 18f) return true;   // Scout Camp
            if (DistSq(x, z, 770f, 480f) < 20f * 20f) return true;   // Supply Truck

            return false;
        }

        private static bool BlocksOverlookSightlines(float x, float topY, float z)
        {
            Vector3 eye = new Vector3(600f, 129.8f, 440f);
            Vector3 planeSmoke = new Vector3(260f, 42f + 22f, 580f);
            Vector3 signalTower = new Vector3(960f, 54f + 34f, 578f);

            return BlocksRayCone(eye, planeSmoke, x, topY, z, 18f, 3.5f)
                || BlocksRayCone(eye, signalTower, x, topY, z, 18f, 3.5f);
        }

        private static bool BlocksRayCone(Vector3 a, Vector3 b, float x, float topY, float z, float corridorHalfW, float marginY)
        {
            float dx = b.x - a.x;
            float dz = b.z - a.z;
            float len2 = dx * dx + dz * dz;
            float t = ((x - a.x) * dx + (z - a.z) * dz) / len2;
            if (t < 0.04f || t > 0.96f) return false;
            float cx = a.x + t * dx;
            float cz = a.z + t * dz;
            if (DistSq(x, z, cx, cz) > corridorHalfW * corridorHalfW) return false;
            float rayY = Mathf.Lerp(a.y, b.y, t);
            return topY > (rayY - marginY);
        }

        private static float DistSq(float x0, float z0, float x1, float z1)
        {
            float dx = x0 - x1, dz = z0 - z1;
            return dx * dx + dz * dz;
        }

        private static Texture2D LoadReadableTrailMask()
        {
            if (!File.Exists(TrailMaskPath)) return null;
            ConfigureTex(TrailMaskPath, isNormal: false, isLinear: true, TextureWrapMode.Clamp, readable: true);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(TrailMaskPath);
        }

        // ======================================================================
        // 3. WINDZONE, CUSTOM URP OCEAN SHADER, LOCAL VOLUMES & NAVMESH
        // ======================================================================
        private static void CreateTropicalWindZone()
        {
            GameObject existing = GameObject.Find("World_TropicalWind");
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject go = new GameObject("World_TropicalWind");
            go.transform.position = new Vector3(600f, 60f, 600f);
            go.transform.rotation = Quaternion.Euler(0f, 48f, 0f);
            WindZone wz = go.AddComponent<WindZone>();
            wz.mode = WindZoneMode.Directional;
            wz.windMain = 0.65f;
            wz.windTurbulence = 0.45f;
            wz.windPulseMagnitude = 0.35f;
            wz.windPulseFrequency = 0.18f;
        }

        private static void UpgradeOceanShader()
        {
            GameObject ocean = GameObject.Find("Ocean_Water");
            if (ocean == null)
            {
                Debug.LogWarning("[LAST SIGNAL] Ocean_Water not found.");
                return;
            }

            Shader waterShader = Shader.Find("LastSignal/TropicalOceanURP");
            if (waterShader == null)
            {
                Debug.LogError("[LAST SIGNAL] LastSignal/TropicalOceanURP shader failed to compile or was not found!");
                return;
            }

            string matPath = "Assets/_Project/Materials/Mat_TropicalOcean_URP.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(waterShader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != waterShader)
            {
                mat.shader = waterShader;
            }

            Texture2D normA = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Textures/Terrain/Water_Normal.png");
            Texture2D normB = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Textures/Terrain/Water_DetailNormal.png");
            if (normA != null) mat.SetTexture("_NormalMapA", normA);
            if (normB != null) mat.SetTexture("_NormalMapB", normB);
            EditorUtility.SetDirty(mat);

            MeshRenderer mr = ocean.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = mat;

            NavMeshModifier nmm = ocean.GetComponent<NavMeshModifier>();
            if (nmm == null) nmm = ocean.AddComponent<NavMeshModifier>();
            nmm.ignoreFromBuild = true;
        }

        private static void CreateLocalAtmosphereVolumes()
        {
            GameObject existing = GameObject.Find("World_LocalAtmosphere");
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject root = new GameObject("World_LocalAtmosphere");

            // Cave Darkness Profile
            VolumeProfile caveProf = GetOrCreateVolumeProfile("Assets/_Project/Terrain/VolProfile_CaveDarkness.asset");
            if (!caveProf.TryGet(out ColorAdjustments caveAdj)) caveAdj = caveProf.Add<ColorAdjustments>(true);
            caveAdj.postExposure.overrideState = true; caveAdj.postExposure.value = -1.8f;
            caveAdj.colorFilter.overrideState = true; caveAdj.colorFilter.value = new Color(0.55f, 0.64f, 0.74f);
            caveAdj.saturation.overrideState = true; caveAdj.saturation.value = -24f;

            if (!caveProf.TryGet(out Vignette caveVig)) caveVig = caveProf.Add<Vignette>(true);
            caveVig.intensity.overrideState = true; caveVig.intensity.value = 0.48f;
            caveVig.smoothness.overrideState = true; caveVig.smoothness.value = 0.40f;
            EditorUtility.SetDirty(caveProf);

            // Nuclear Lab Radiation Profile
            VolumeProfile radProf = GetOrCreateVolumeProfile("Assets/_Project/Terrain/VolProfile_LabRadiation.asset");
            if (!radProf.TryGet(out ColorAdjustments radAdj)) radAdj = radProf.Add<ColorAdjustments>(true);
            radAdj.colorFilter.overrideState = true; radAdj.colorFilter.value = new Color(0.74f, 0.96f, 0.62f);
            radAdj.contrast.overrideState = true; radAdj.contrast.value = 18f;
            radAdj.saturation.overrideState = true; radAdj.saturation.value = 22f;

            if (!radProf.TryGet(out ChromaticAberration radCA)) radCA = radProf.Add<ChromaticAberration>(true);
            radCA.intensity.overrideState = true; radCA.intensity.value = 0.35f;

            if (!radProf.TryGet(out Vignette radVig)) radVig = radProf.Add<Vignette>(true);
            radVig.intensity.overrideState = true; radVig.intensity.value = 0.32f;
            EditorUtility.SetDirty(radProf);

            // Attach Cave Volumes
            CreateLocalBoxVolume(root.transform, GameObject.Find("World_Landmarks/Cave1_TheNest")?.transform, "Vol_Cave1_Darkness", caveProf, new Vector3(0f, 3.0f, 12.0f), new Vector3(22f, 9f, 26f), 4.5f, 5f);
            CreateLocalBoxVolume(root.transform, GameObject.Find("World_Landmarks/Cave2_TheDen")?.transform, "Vol_Cave2_Darkness", caveProf, new Vector3(0f, 3.0f, 12.0f), new Vector3(22f, 9f, 26f), 4.5f, 5f);

            // Parent Vol_NuclearLab_Radiation inside RadiationVFX_Group so Mission 7 vent sequence clears both
            Transform radGroup = GameObject.Find("Outpost09_Compound/PF_Outpost_NuclearLab_Complex/RadiationVFX_Group")?.transform;
            if (radGroup != null)
            {
                Transform oldVol = radGroup.Find("Vol_NuclearLab_Radiation");
                if (oldVol != null) Object.DestroyImmediate(oldVol.gameObject);
                CreateLocalBoxVolume(radGroup, null, "Vol_NuclearLab_Radiation", radProf, new Vector3(0.0f, 2.8f, 0.0f), new Vector3(42f, 6.5f, 32f), 3.5f, 6f);
            }
        }

        private static void CreateLocalBoxVolume(
            Transform parent,
            Transform alignTarget,
            string name,
            VolumeProfile profile,
            Vector3 localOffset,
            Vector3 boxSize,
            float blendDistance,
            float priority)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            if (alignTarget != null)
            {
                go.transform.position = alignTarget.TransformPoint(localOffset);
                go.transform.rotation = alignTarget.rotation;
            }
            else
            {
                go.transform.localPosition = localOffset;
            }

            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = boxSize;

            Volume vol = go.AddComponent<Volume>();
            vol.isGlobal = false;
            vol.sharedProfile = profile;
            vol.blendDistance = blendDistance;
            vol.priority = priority;
            vol.enabled = true;
        }

        private static VolumeProfile GetOrCreateVolumeProfile(string path)
        {
            VolumeProfile prof = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (prof == null)
            {
                prof = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(prof, path);
            }
            return prof;
        }

        private static void BakeWorldNavMesh()
        {
            GameObject existing = GameObject.Find("World_NavMesh");
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject go = new GameObject("World_NavMesh");
            NavMeshSurface surface = go.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.35f;
            surface.BuildNavMesh();

            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            int triCount = tri.indices.Length / 3;
            Debug.Log($"[LAST SIGNAL] NavMeshSurface baked: {tri.vertices.Length} vertices, {triCount} triangles.");
        }

        // ======================================================================
        // 4. STAGE 4B VERIFICATION
        // ======================================================================
        private static void VerifyStage4B(Terrain terrain)
        {
            TerrainData data = terrain.terrainData;
            int treeCount = data.treeInstanceCount;
            Debug.Log($"=== [LAST SIGNAL] Stage 4B Environment & Sightline Verification (Trees={treeCount}) ===");

            int blockingTrees = 0;
            foreach (TreeInstance ti in data.treeInstances)
            {
                if (ti.prototypeIndex > 3) continue;
                float wx = ti.position.x * data.size.x;
                float wz = ti.position.z * data.size.z;
                float wy = ti.position.y * data.size.y;
                if (BlocksOverlookSightlines(wx, wy + 17f * ti.heightScale, wz))
                {
                    blockingTrees++;
                }
            }
            if (blockingTrees > 0)
                Debug.LogError($"[FAIL] {blockingTrees} tree(s) intrude into Mountain Overlook sightline cones!");
            else
                Debug.Log("[PASS] Zero trees obstruct Mountain Overlook sightlines to Plane smoke or 38m Signal Tower.");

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
                Debug.LogError($"[FAIL] Found {badShaders} renderer material(s) with null/error shader in scene!");
            else
                Debug.Log("[PASS] Zero pink/error shaders across entire KoraAtoll scene.");

            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            if (tri.indices.Length == 0)
                Debug.LogError("[FAIL] Baked NavMesh has 0 triangles!");
            else
                Debug.Log($"[PASS] NavMesh active with {tri.indices.Length / 3} triangles.");
        }

        private static void ConfigureTex(string assetPath, bool isNormal, bool isLinear, TextureWrapMode wrap, bool readable = false)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            bool dirty = false;
            TextureImporterType targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != targetType) { importer.textureType = targetType; dirty = true; }
            if (importer.sRGBTexture != !isLinear) { importer.sRGBTexture = !isLinear; dirty = true; }
            if (importer.wrapMode != wrap) { importer.wrapMode = wrap; dirty = true; }
            if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
            if (readable && !importer.isReadable) { importer.isReadable = true; dirty = true; }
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
