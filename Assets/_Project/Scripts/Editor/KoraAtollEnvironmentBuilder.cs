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
        private const string FoliageMeshesDir = "Assets/_Project/Prefabs/Foliage/Meshes";
        private const string TrailMaskPath = "Assets/_Project/Terrain/KoraAtoll_TrailMask.png";

        private static readonly float[] PrototypeHeights =
        {
            14.5f, // 0: PF_Tree_CoconutPalm_Tall
            12.0f, // 1: PF_Tree_CoconutPalm_Curved
            15.0f, // 2: PF_ZNS_OakTree
            13.0f, // 3: PF_ZNS_PlaneTree
            17.0f, // 4: PF_ZNS_PineTree
            3.2f,  // 5: PF_ZNS_Shrub
            1.5f,  // 6: PF_ZNS_Rock1
            1.1f,  // 7: PF_ZNS_Rock2
            0.8f,  // 8: PF_ZNS_Rock3
            6.0f,  // 9: PF_Hipernt_Pine4
            7.0f,  // 10: PF_Hipernt_Pine5
            10.5f, // 11: PF_Hipernt_Pine6
        };

        [MenuItem("LAST SIGNAL/Populate Jungle & Atmosphere")]
        public static void PopulateJungleAndAtmosphere()
        {
            EnsureFolder("Assets/_Project/Materials");
            EnsureFolder(FoliageMatsDir);
            EnsureFolder("Assets/_Project/Prefabs");
            EnsureFolder(FoliagePrefabsDir);
            EnsureFolder(FoliageMeshesDir);

            Terrain terrain = GameObject.Find("KoraAtoll_Terrain")?.GetComponent<Terrain>();
            if (terrain == null)
            {
                Debug.LogError("[LAST SIGNAL] KoraAtoll_Terrain not found in scene!");
                return;
            }

            // 1. Upgrade/Create Coconut Palm Materials & Remap Palm FBXs
            Dictionary<string, Material> palmMatMap = BuildPalmMaterials();
            RemapFbx($"{FoliageModelsDir}/Tree_CoconutPalm_Tall.fbx", palmMatMap);
            RemapFbx($"{FoliageModelsDir}/Tree_CoconutPalm_Curved.fbx", palmMatMap);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 2. Build Terrain-Ready Prefabs (Palms + ZNS3D + Hipernt + Combined ZNS3D Grasses)
            GameObject pfPalmTall = BuildCustomPalmPrefab("Tree_CoconutPalm_Tall.fbx", "PF_Tree_CoconutPalm_Tall", 0.28f, 9f);
            GameObject pfPalmCurved = BuildCustomPalmPrefab("Tree_CoconutPalm_Curved.fbx", "PF_Tree_CoconutPalm_Curved", 0.28f, 8f);

            GameObject pfZnsOak = WrapImportedTreePrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Oak_Tree.prefab", "PF_ZNS_OakTree", addCapsule: true, 0.55f, 8f, cullScreenRel: 0.025f);
            GameObject pfZnsPlane = WrapImportedTreePrefab("Assets/ZNS3D/PLANE_TREE/PREFABS/Plane_Tree.prefab", "PF_ZNS_PlaneTree", addCapsule: true, 0.50f, 8f, cullScreenRel: 0.025f);
            GameObject pfZnsPine = WrapImportedTreePrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Pine_Tree.prefab", "PF_ZNS_PineTree", addCapsule: true, 0.45f, 10f, cullScreenRel: 0.025f);
            GameObject pfZnsShrub = WrapImportedTreePrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Shrub.prefab", "PF_ZNS_Shrub", addCapsule: false, 0f, 0f, cullScreenRel: 0.045f);

            GameObject pfZnsRock1 = WrapImportedRockPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_1.prefab", "PF_ZNS_Rock1", cullScreenRel: 0.050f);
            GameObject pfZnsRock2 = WrapImportedRockPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_2.prefab", "PF_ZNS_Rock2", cullScreenRel: 0.050f);
            GameObject pfZnsRock3 = WrapImportedRockPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Rock_3.prefab", "PF_ZNS_Rock3", cullScreenRel: 0.050f);

            GameObject pfHipPine4 = WrapImportedTreePrefab("Assets/Hipernt/Pine Pack/Prefabs/Pine4.prefab", "PF_Hipernt_Pine4", addCapsule: true, 0.30f, 5f, cullScreenRel: 0.025f);
            GameObject pfHipPine5 = WrapImportedTreePrefab("Assets/Hipernt/Pine Pack/Prefabs/Pine5.prefab", "PF_Hipernt_Pine5", addCapsule: true, 0.32f, 6f, cullScreenRel: 0.025f);
            GameObject pfHipPine6 = WrapImportedTreePrefab("Assets/Hipernt/Pine Pack/Prefabs/Pine6.prefab", "PF_Hipernt_Pine6", addCapsule: true, 0.38f, 8f, cullScreenRel: 0.025f);

            Material leaf1Mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/ZNS3D/FREE_VEGETATION_PACK/MATERIALS/GRASS/LEAF1.mat");
            Material leaf2Mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/ZNS3D/FREE_VEGETATION_PACK/MATERIALS/GRASS/LEAF2.mat");
            GameObject pfGrass1 = BuildCombinedGrassDetailPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Grass_1.prefab", "PF_ZNS_Grass1", leaf1Mat);
            GameObject pfGrass2 = BuildCombinedGrassDetailPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Grass_2.prefab", "PF_ZNS_Grass2", leaf2Mat);
            GameObject pfGrass3 = BuildCombinedGrassDetailPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Grass_3.prefab", "PF_ZNS_Grass3", leaf1Mat);
            GameObject pfGrass4 = BuildCombinedGrassDetailPrefab("Assets/ZNS3D/FREE_VEGETATION_PACK/PREFABS/Grass_4.prefab", "PF_ZNS_Grass4", leaf2Mat);

            // 3. Biome-Accurate Scattering Using Real Imported Packs
            ScatterTropicalJungle(
                terrain,
                new[]
                {
                    pfPalmTall, pfPalmCurved,
                    pfZnsOak, pfZnsPlane, pfZnsPine, pfZnsShrub,
                    pfZnsRock1, pfZnsRock2, pfZnsRock3,
                    pfHipPine4, pfHipPine5, pfHipPine6
                },
                new[] { pfGrass1, pfGrass2, pfGrass3, pfGrass4 });

            // 4. WindZone, Custom URP Ocean Shader, Local Atmosphere Volumes & Scene Hygiene
            CreateTropicalWindZone();
            UpgradeOceanShader();
            CreateLocalAtmosphereVolumes();
            CleanupSceneHierarchy();

            // 5. Bake NavMesh across Terrain, Compound, Caves & SS Horizon
            BakeWorldNavMesh();

            // 6. Verify Sightlines, Shaders, Foliage & NavMesh
            VerifyEnvironment(terrain);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[LAST SIGNAL] Phase 4.5 jungle population, ocean shader, local volumes, and NavMesh complete.");
        }

        // ======================================================================
        // 1. PALM MATERIALS & IMPORTED PACK PREFAB WRAPPERS
        // ======================================================================
        private static Dictionary<string, Material> BuildPalmMaterials()
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            var dict = new Dictionary<string, Material>();

            string barkAlbedo = $"{FoliageTexDir}/PalmBark_Albedo.png";
            string barkNormal = $"{FoliageTexDir}/PalmBark_Normal.png";
            ConfigureTex(barkAlbedo, isNormal: false, isLinear: false, TextureWrapMode.Repeat);
            ConfigureTex(barkNormal, isNormal: true, isLinear: true, TextureWrapMode.Repeat);

            Material barkMat = GetOrCreateMat($"{FoliageMatsDir}/Mat_PalmBark.mat", litShader);
            barkMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(barkAlbedo));
            barkMat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(barkNormal));
            barkMat.SetColor("_BaseColor", Color.white);
            barkMat.SetFloat("_BumpScale", 1.25f);
            barkMat.SetFloat("_Smoothness", 0.14f);
            barkMat.EnableKeyword("_NORMALMAP");
            barkMat.enableInstancing = true;
            EditorUtility.SetDirty(barkMat);
            dict["Mat_PalmBark"] = barkMat;

            string frondAlbedo = $"{FoliageTexDir}/PalmFrond_Albedo.png";
            string frondNormal = $"{FoliageTexDir}/PalmFrond_Normal.png";
            ConfigureTex(frondAlbedo, isNormal: false, isLinear: false, TextureWrapMode.Clamp);
            ConfigureTex(frondNormal, isNormal: true, isLinear: true, TextureWrapMode.Clamp);

            Material frondMat = GetOrCreateMat($"{FoliageMatsDir}/Mat_PalmFrond.mat", litShader);
            frondMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(frondAlbedo));
            frondMat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(frondNormal));
            frondMat.SetColor("_BaseColor", new Color(0.74f, 0.86f, 0.68f, 1f));
            frondMat.SetFloat("_BumpScale", 1.0f);
            frondMat.SetFloat("_AlphaClip", 1f);
            frondMat.SetFloat("_Cutoff", 0.38f);
            frondMat.SetFloat("_Cull", 0f);
            frondMat.SetFloat("_Smoothness", 0.20f);
            frondMat.EnableKeyword("_NORMALMAP");
            frondMat.EnableKeyword("_ALPHATEST_ON");
            frondMat.SetOverrideTag("RenderType", "TransparentCutout");
            frondMat.renderQueue = (int)RenderQueue.AlphaTest;
            frondMat.doubleSidedGI = true;
            frondMat.enableInstancing = true;
            EditorUtility.SetDirty(frondMat);
            dict["Mat_PalmFrond"] = frondMat;

            return dict;
        }

        private static Material GetOrCreateMat(string matPath, Shader litShader)
        {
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

        private static GameObject BuildCustomPalmPrefab(string fbxName, string prefabName, float trunkRadius, float trunkHeight)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{FoliageModelsDir}/{fbxName}");
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            inst.name = prefabName;
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var lod0 = new List<Renderer>();
            var lod1 = new List<Renderer>();
            foreach (MeshRenderer mr in inst.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr.gameObject.name.Contains("LOD1")) lod1.Add(mr);
                else lod0.Add(mr);
            }

            if (lod0.Count > 0 && lod1.Count > 0)
            {
                LODGroup lg = inst.GetComponent<LODGroup>();
                if (lg == null) lg = inst.AddComponent<LODGroup>();
                lg.fadeMode = LODFadeMode.CrossFade;
                lg.animateCrossFading = true;
                lg.SetLODs(new[]
                {
                    new LOD(0.28f, lod0.ToArray()),
                    new LOD(0.025f, lod1.ToArray()),
                });
                lg.RecalculateBounds();
            }

            CapsuleCollider cc = inst.GetComponent<CapsuleCollider>();
            if (cc == null) cc = inst.AddComponent<CapsuleCollider>();
            cc.radius = trunkRadius;
            cc.height = trunkHeight;
            cc.center = new Vector3(0f, trunkHeight * 0.5f, 0f);

            string pfPath = $"{FoliagePrefabsDir}/{prefabName}.prefab";
            GameObject pf = PrefabUtility.SaveAsPrefabAsset(inst, pfPath);
            Object.DestroyImmediate(inst);
            return pf;
        }

        private static GameObject WrapImportedTreePrefab(
            string sourcePrefabPath,
            string targetPrefabName,
            bool addCapsule,
            float trunkRadius,
            float trunkHeight,
            float cullScreenRel)
        {
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePrefabPath);
            if (src == null)
            {
                Debug.LogError($"[LAST SIGNAL] Missing source vegetation prefab '{sourcePrefabPath}'");
                return null;
            }

            GameObject inst = Object.Instantiate(src);
            inst.name = targetPrefabName;
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            inst.transform.localScale = Vector3.one;

            Renderer[] rs = inst.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0)
            {
                LODGroup lg = inst.GetComponent<LODGroup>();
                if (lg == null) lg = inst.AddComponent<LODGroup>();
                lg.fadeMode = LODFadeMode.CrossFade;
                lg.animateCrossFading = true;
                lg.SetLODs(new[] { new LOD(cullScreenRel, rs) });
                lg.RecalculateBounds();
            }

            if (addCapsule)
            {
                CapsuleCollider cc = inst.GetComponent<CapsuleCollider>();
                if (cc == null) cc = inst.AddComponent<CapsuleCollider>();
                cc.radius = trunkRadius;
                cc.height = trunkHeight;
                cc.center = new Vector3(0f, trunkHeight * 0.5f, 0f);
            }
            else
            {
                NavMeshModifier nmm = inst.GetComponent<NavMeshModifier>();
                if (nmm == null) nmm = inst.AddComponent<NavMeshModifier>();
                nmm.ignoreFromBuild = true;
            }

            string pfPath = $"{FoliagePrefabsDir}/{targetPrefabName}.prefab";
            GameObject pf = PrefabUtility.SaveAsPrefabAsset(inst, pfPath);
            Object.DestroyImmediate(inst);
            return pf;
        }

        private static GameObject WrapImportedRockPrefab(string sourcePrefabPath, string targetPrefabName, float cullScreenRel)
        {
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePrefabPath);
            if (src == null)
            {
                Debug.LogError($"[LAST SIGNAL] Missing source rock prefab '{sourcePrefabPath}'");
                return null;
            }

            GameObject inst = Object.Instantiate(src);
            inst.name = targetPrefabName;
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            inst.transform.localScale = Vector3.one;

            Renderer[] rs = inst.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0)
            {
                LODGroup lg = inst.GetComponent<LODGroup>();
                if (lg == null) lg = inst.AddComponent<LODGroup>();
                lg.fadeMode = LODFadeMode.CrossFade;
                lg.animateCrossFading = true;
                lg.SetLODs(new[] { new LOD(cullScreenRel, rs) });
                lg.RecalculateBounds();
            }

            MeshFilter mf = inst.GetComponentInChildren<MeshFilter>(true);
            if (mf != null && mf.sharedMesh != null)
            {
                BoxCollider bc = inst.GetComponent<BoxCollider>();
                if (bc == null) bc = inst.AddComponent<BoxCollider>();
                Bounds b = mf.sharedMesh.bounds;
                bc.center = mf.transform.TransformPoint(b.center);
                bc.size = Vector3.Scale(b.size, mf.transform.lossyScale) * 0.85f;
            }

            string pfPath = $"{FoliagePrefabsDir}/{targetPrefabName}.prefab";
            GameObject pf = PrefabUtility.SaveAsPrefabAsset(inst, pfPath);
            Object.DestroyImmediate(inst);
            return pf;
        }

        private static GameObject BuildCombinedGrassDetailPrefab(string sourcePrefabPath, string targetPrefabName, Material mat)
        {
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePrefabPath);
            if (src == null)
            {
                Debug.LogError($"[LAST SIGNAL] Missing source grass prefab '{sourcePrefabPath}'");
                return null;
            }

            // Ensure source FBX meshes are Read/Write enabled before CombineMeshes
            bool reimported = false;
            foreach (MeshFilter srcMf in src.GetComponentsInChildren<MeshFilter>(true))
            {
                if (srcMf.sharedMesh == null) continue;
                string mPath = AssetDatabase.GetAssetPath(srcMf.sharedMesh);
                if (AssetImporter.GetAtPath(mPath) is ModelImporter mi && !mi.isReadable)
                {
                    mi.isReadable = true;
                    mi.SaveAndReimport();
                    reimported = true;
                }
            }
            if (reimported)
            {
                src = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePrefabPath);
            }

            GameObject temp = Object.Instantiate(src);
            temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            MeshFilter[] filters = temp.GetComponentsInChildren<MeshFilter>(true);
            var combines = new List<CombineInstance>(filters.Length);
            foreach (MeshFilter mf in filters)
            {
                if (mf.sharedMesh == null) continue;
                combines.Add(new CombineInstance
                {
                    mesh = mf.sharedMesh,
                    transform = temp.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix
                });
            }

            Mesh combinedMesh = new Mesh { name = $"{targetPrefabName}_Mesh" };
            combinedMesh.CombineMeshes(combines.ToArray(), mergeSubMeshes: true, useMatrices: true);
            combinedMesh.RecalculateBounds();
            if (combinedMesh.vertexCount == 0)
            {
                Debug.LogError($"[LAST SIGNAL] Combined grass mesh '{targetPrefabName}' has 0 vertices!");
            }

            string meshPath = $"{FoliageMeshesDir}/{targetPrefabName}_Mesh.asset";
            Mesh existingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existingMesh != null) AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(combinedMesh, meshPath);

            Object.DestroyImmediate(temp);

            GameObject go = new GameObject(targetPrefabName);
            MeshFilter outMf = go.AddComponent<MeshFilter>();
            outMf.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            MeshRenderer outMr = go.AddComponent<MeshRenderer>();
            outMr.sharedMaterial = mat;
            outMr.shadowCastingMode = ShadowCastingMode.Off;

            string pfPath = $"{FoliagePrefabsDir}/{targetPrefabName}.prefab";
            GameObject pf = PrefabUtility.SaveAsPrefabAsset(go, pfPath);
            Object.DestroyImmediate(go);
            return pf;
        }

        // ======================================================================
        // 2. BIOME-ACCURATE TROPICAL JUNGLE SCATTERING
        // ======================================================================
        private static void ScatterTropicalJungle(
            Terrain terrain,
            GameObject[] treePrefabs,
            GameObject[] grassDetailPrefabs)
        {
            TerrainData data = terrain.terrainData;

            var tProtos = new TreePrototype[treePrefabs.Length];
            for (int i = 0; i < treePrefabs.Length; i++)
            {
                float bend = (i <= 1) ? 0.25f : (i == 5 ? 0.35f : (i >= 6 && i <= 8 ? 0.0f : 0.14f));
                tProtos[i] = new TreePrototype { prefab = treePrefabs[i], bendFactor = bend };
            }
            data.treePrototypes = tProtos;

            // 4 real ZNS3D Grass mesh DetailPrototypes
            var dProtos = new DetailPrototype[grassDetailPrefabs.Length];
            for (int i = 0; i < grassDetailPrefabs.Length; i++)
            {
                dProtos[i] = new DetailPrototype
                {
                    prototype = grassDetailPrefabs[i],
                    usePrototypeMesh = true,
                    useInstancing = true,
                    renderMode = DetailRenderMode.VertexLit,
                    healthyColor = new Color(0.68f, 0.84f, 0.56f),
                    dryColor = new Color(0.76f, 0.74f, 0.44f),
                    minWidth = 0.75f,
                    maxWidth = 1.25f,
                    minHeight = 0.65f,
                    maxHeight = 1.20f,
                    noiseSpread = 0.22f,
                    alignToGround = 0.25f,
                    holeEdgePadding = 0.1f,
                };
            }
            data.detailPrototypes = dProtos;

            Color32[] trailPx = null;
            int trailW = 0, trailH = 0;
            Texture2D trailTex = LoadReadableTrailMask();
            if (trailTex != null)
            {
                trailW = trailTex.width;
                trailH = trailTex.height;
                trailPx = trailTex.GetPixels32();
            }

            var rng = new System.Random(4509);
            var instances = new List<TreeInstance>(5500);
            float sizeX = data.size.x;
            float sizeZ = data.size.z;

            // Pass A: Biome-wide jittered grid (step 9.0m -> ~4,400–4,800 base trees/shrubs/rocks)
            const float step = 9.0f;
            for (float wz = 55f; wz < sizeZ - 55f; wz += step)
            {
                for (float wx = 55f; wx < sizeX - 55f; wx += step)
                {
                    float x = wx + (float)(rng.NextDouble() - 0.5) * step * 0.88f;
                    float z = wz + (float)(rng.NextDouble() - 0.5) * step * 0.88f;
                    float nx = x / sizeX;
                    float nz = z / sizeZ;

                    float y = data.GetInterpolatedHeight(nx, nz);
                    if (y < 14.7f) continue;

                    float slope = data.GetSteepness(nx, nz);
                    if (slope > 39f) continue;

                    float trailVal = SampleTrailMask(nx, nz, trailPx, trailW, trailH);
                    if (trailVal > 0.14f) continue;
                    if (IsExcludedLocation(x, z)) continue;

                    int protoIdx;
                    float scaleBase;
                    double roll = rng.NextDouble();

                    if (y < 23.0f)
                    {
                        // Beach & Coast: Curved Coconut Palms + Coastal Boulders + Shrubs
                        if (slope > 27f)
                        {
                            if (roll > 0.35) continue;
                            protoIdx = 6 + rng.Next(3); // ZNS Rock_1..3
                            scaleBase = 0.85f + (float)rng.NextDouble() * 0.65f;
                        }
                        else
                        {
                            if (roll > 0.66) continue;
                            if (roll < 0.25) protoIdx = 0;       // CoconutPalm_Tall
                            else if (roll < 0.50) protoIdx = 1;  // CoconutPalm_Curved
                            else if (roll < 0.58) protoIdx = 5;  // Shrub
                            else protoIdx = 6 + rng.Next(3);     // Coastal Boulder
                            scaleBase = protoIdx <= 1
                                ? (0.85f + (float)rng.NextDouble() * 0.40f)
                                : (0.80f + (float)rng.NextDouble() * 0.55f);
                        }
                    }
                    else if (y <= 86.0f)
                    {
                        // Inland Jungle Valleys & Slopes: ZNS3D Oak, Plane, emergent ZNS Pine, Shrub, Boulders
                        if (slope > 29f)
                        {
                            if (roll > 0.42) continue;
                            protoIdx = roll < 0.22 ? 5 : (6 + rng.Next(3));
                            scaleBase = 0.80f + (float)rng.NextDouble() * 0.60f;
                        }
                        else
                        {
                            if (roll > 0.68) continue;
                            if (roll < 0.21) protoIdx = 2;       // ZNS Oak_Tree
                            else if (roll < 0.40) protoIdx = 3;  // ZNS Plane_Tree
                            else if (roll < 0.47) protoIdx = 4;  // ZNS Pine_Tree emergent
                            else if (roll < 0.52) protoIdx = 0;  // occasional Coconut Palm
                            else if (roll < 0.63) protoIdx = 5;  // ZNS Shrub
                            else protoIdx = 6 + rng.Next(3);     // Jungle Rock
                            scaleBase = (protoIdx <= 4)
                                ? (0.80f + (float)rng.NextDouble() * 0.65f) // 0.80x - 1.45x
                                : (0.78f + (float)rng.NextDouble() * 0.50f);
                        }
                    }
                    else
                    {
                        // High Volcanic Mountain Ridges & Overlook Flanks (85m - 165m): Hipernt Pines + ZNS Pine + Rocks
                        if (slope > 33f)
                        {
                            if (roll > 0.35) continue;
                            protoIdx = roll < 0.12 ? 5 : (6 + rng.Next(3));
                            scaleBase = 0.85f + (float)rng.NextDouble() * 0.65f;
                        }
                        else
                        {
                            if (roll > 0.60) continue;
                            if (roll < 0.16) protoIdx = 9;       // Hipernt Pine4
                            else if (roll < 0.31) protoIdx = 10; // Hipernt Pine5
                            else if (roll < 0.45) protoIdx = 11; // Hipernt Pine6
                            else if (roll < 0.51) protoIdx = 4;  // ZNS Pine_Tree
                            else if (roll < 0.56) protoIdx = 5;  // ZNS Shrub
                            else protoIdx = 6 + rng.Next(3);     // Ridge Rock
                            scaleBase = (protoIdx >= 9 && protoIdx <= 11)
                                ? (0.95f + (float)rng.NextDouble() * 0.60f)
                                : (0.80f + (float)rng.NextDouble() * 0.45f);
                        }
                    }

                    float heightScale = scaleBase * (0.92f + (float)rng.NextDouble() * 0.16f);

                    // Keep Mountain Overlook sightlines cleanly open (using exact final heightScale + 1.5m buffer)
                    if (IsTallTree(protoIdx) && BlocksOverlookSightlines(x, y + PrototypeHeights[protoIdx] * heightScale + 1.5f, z))
                    {
                        continue;
                    }

                    instances.Add(MakeTreeInstance(protoIdx, nx, y / data.size.y, nz, scaleBase, heightScale, rng));
                }
            }

            // Pass B: Cluster ZNS3D Shrubs & Rocks along organic trail borders (0.04 < trail <= 0.14)
            const float borderStep = 7.0f;
            for (float wz = 140f; wz < sizeZ - 120f; wz += borderStep)
            {
                for (float wx = 180f; wx < sizeX - 180f; wx += borderStep)
                {
                    float x = wx + (float)(rng.NextDouble() - 0.5) * 4.5f;
                    float z = wz + (float)(rng.NextDouble() - 0.5) * 4.5f;
                    float nx = x / sizeX;
                    float nz = z / sizeZ;

                    float trailVal = SampleTrailMask(nx, nz, trailPx, trailW, trailH);
                    if (trailVal <= 0.04f || trailVal > 0.14f) continue;

                    float y = data.GetInterpolatedHeight(nx, nz);
                    if (y < 15.0f || IsExcludedLocation(x, z)) continue;

                    double rBorder = rng.NextDouble();
                    if (rBorder > 0.42) continue;

                    int pIdx = rBorder < 0.28 ? 5 : (6 + rng.Next(3)); // Shrub or Rock bordering path
                    float sc = pIdx == 5 ? (0.68f + (float)rng.NextDouble() * 0.42f) : (0.75f + (float)rng.NextDouble() * 0.45f);
                    float hSc = sc * (0.92f + (float)rng.NextDouble() * 0.16f);
                    instances.Add(MakeTreeInstance(pIdx, nx, y / data.size.y, nz, sc, hSc, rng));
                }
            }

            // Cap gently if over 5500, though naturally ~4700-5100
            if (instances.Count > 5450)
            {
                instances.RemoveRange(5450, instances.Count - 5450);
            }
            data.treeInstances = instances.ToArray();

            // Paint 4 ZNS3D grass variations (dense in valleys & along trail borders, fading at peaks)
            const int detRes = 512;
            data.SetDetailResolution(detRes, 16);
            int[][,] grassMaps = new int[4][,];
            for (int g = 0; g < 4; g++) grassMaps[g] = new int[detRes, detRes];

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

                    if (y < 16.8f || y > 118f || slope > 30f) continue;
                    float trailVal = SampleTrailMask(nx, nz, trailPx, trailW, trailH);
                    if (trailVal > 0.19f) continue;
                    if (IsExcludedLocation(x, z)) continue;

                    float edgeBoost = (trailVal > 0.03f && trailVal <= 0.19f) ? 1.4f : 1.0f;
                    float n = Mathf.PerlinNoise(nx * 26f + 1.5f, nz * 26f + 3.2f) * edgeBoost;
                    if (n < 0.38f) continue;

                    int gIdx = (Mathf.FloorToInt(Mathf.PerlinNoise(nx * 19f, nz * 19f) * 3.99f) + (dx + dz)) % 4;
                    if (gIdx < 0) gIdx = -gIdx;
                    int count = Mathf.Clamp(Mathf.RoundToInt((n - 0.36f) * 4.5f), 1, 3);
                    grassMaps[gIdx][dz, dx] = count;
                }
            }

            for (int g = 0; g < 4; g++)
            {
                data.SetDetailLayer(0, 0, g, grassMaps[g]);
            }
            EditorUtility.SetDirty(data);

            terrain.treeDistance = 450f;
            terrain.treeBillboardDistance = 150f;
            terrain.treeCrossFadeLength = 24f;
            terrain.detailObjectDistance = 135f;
            terrain.detailObjectDensity = 0.85f;
        }

        private static TreeInstance MakeTreeInstance(int protoIdx, float nx, float ny, float nz, float widthScale, float heightScale, System.Random rng)
        {
            byte r = (byte)rng.Next(215, 256);
            byte g = (byte)rng.Next(225, 256);
            byte b = (byte)rng.Next(205, 245);
            return new TreeInstance
            {
                prototypeIndex = protoIdx,
                position = new Vector3(nx, ny, nz),
                widthScale = widthScale,
                heightScale = heightScale,
                rotation = (float)(rng.NextDouble() * Math.PI * 2.0),
                color = new Color32(r, g, b, 255),
                lightmapColor = new Color32(255, 255, 255, 255),
            };
        }

        private static bool IsTallTree(int protoIdx) => protoIdx <= 4 || protoIdx >= 9;

        private static float SampleTrailMask(float nx, float nz, Color32[] trailPx, int trailW, int trailH)
        {
            if (trailPx == null) return 0f;
            int tx = Mathf.Clamp(Mathf.RoundToInt(nx * (trailW - 1)), 0, trailW - 1);
            int tz = Mathf.Clamp(Mathf.RoundToInt(nz * (trailH - 1)), 0, trailH - 1);
            return trailPx[tz * trailW + tx].r / 255f;
        }

        private static bool IsExcludedLocation(float x, float z)
        {
            // Entire Outpost-09 160m x 140m compound + outer perimeter buffer
            if (x >= 818f && x <= 1002f && z >= 538f && z <= 702f) return true;

            // Landmarks & Clearings
            if (DistSq(x, z, 600f, 170f) < 28f * 28f) return true;   // Landing
            if (DistSq(x, z, 600f, 440f) < 22f * 22f) return true;   // Overlook
            if (DistSq(x, z, 260f, 580f) < 46f * 46f) return true;   // Crashed Plane 45m scar clearing
            if (IsNearSegment2D(x, z, 338f, 548f, 260f, 580f, 13f)) return true; // 85m Crash Skid Scar
            if (DistSq(x, z, 950f, 840f) < 24f * 24f) return true;   // Cave 1 Mouth
            if (x >= 920f && x <= 958f && z >= 834f && z <= 878f) return true; // Cave 1 Interior
            if (DistSq(x, z, 830f, 970f) < 24f * 24f) return true;   // Cave 2 Mouth
            if (x >= 815f && x <= 855f && z >= 930f && z <= 976f) return true; // Cave 2 Interior
            if (DistSq(x, z, 650f, 1055f) < 58f * 58f) return true;  // Ship Cove + ship hull
            if (DistSq(x, z, 650f, 1018f) < 22f * 22f) return true;  // Ship Cove ramp shoreline approach
            if (DistSq(x, z, 410f, 320f) < 18f * 18f) return true;   // Scout Camp
            if (DistSq(x, z, 770f, 480f) < 20f * 20f) return true;   // Supply Truck

            return false;
        }

        private static bool IsNearSegment2D(float x, float z, float ax, float az, float bx, float bz, float halfWidth)
        {
            float dx = bx - ax;
            float dz = bz - az;
            float len2 = dx * dx + dz * dz;
            if (len2 < 1e-4f) return false;
            float t = Mathf.Clamp01(((x - ax) * dx + (z - az) * dz) / len2);
            float px = ax + t * dx;
            float pz = az + t * dz;
            return DistSq(x, z, px, pz) <= halfWidth * halfWidth;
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
        // 3. WINDZONE, OCEAN SHADER, LOCAL VOLUMES, SCENE CLEANUP & NAVMESH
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

            Material mat = GetOrCreateMat("Assets/_Project/Materials/Mat_TropicalOcean_URP.mat", waterShader);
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

            VolumeProfile caveProf = GetOrCreateVolumeProfile("Assets/_Project/Terrain/VolProfile_CaveDarkness.asset");
            if (!caveProf.TryGet(out ColorAdjustments caveAdj)) caveAdj = caveProf.Add<ColorAdjustments>(true);
            caveAdj.postExposure.overrideState = true; caveAdj.postExposure.value = -2.2f;
            caveAdj.colorFilter.overrideState = true; caveAdj.colorFilter.value = new Color(0.55f, 0.64f, 0.74f);
            caveAdj.saturation.overrideState = true; caveAdj.saturation.value = -24f;

            if (!caveProf.TryGet(out Vignette caveVig)) caveVig = caveProf.Add<Vignette>(true);
            caveVig.intensity.overrideState = true; caveVig.intensity.value = 0.48f;
            caveVig.smoothness.overrideState = true; caveVig.smoothness.value = 0.40f;
            EditorUtility.SetDirty(caveProf);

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

            CreateLocalBoxVolume(root.transform, GameObject.Find("World_Landmarks/Cave1_TheNest")?.transform, "Vol_Cave1_Darkness", caveProf, new Vector3(0f, 3.8f, 19.0f), new Vector3(24f, 10f, 36f), 5.0f, 5f);
            CreateLocalBoxVolume(root.transform, GameObject.Find("World_Landmarks/Cave2_TheDen")?.transform, "Vol_Cave2_Darkness", caveProf, new Vector3(0f, 3.8f, 19.0f), new Vector3(24f, 10f, 36f), 5.0f, 5f);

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

        private static void CleanupSceneHierarchy()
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
        // 4. VERIFICATION
        // ======================================================================
        private static void VerifyEnvironment(Terrain terrain)
        {
            TerrainData data = terrain.terrainData;
            int treeCount = data.treeInstanceCount;
            Debug.Log($"=== [LAST SIGNAL] Phase 4.5 Environment & Sightline Verification (Trees={treeCount}) ===");

            int blockingTrees = 0;
            foreach (TreeInstance ti in data.treeInstances)
            {
                if (!IsTallTree(ti.prototypeIndex)) continue;
                float wx = ti.position.x * data.size.x;
                float wz = ti.position.z * data.size.z;
                float wy = ti.position.y * data.size.y;
                float hEst = PrototypeHeights[ti.prototypeIndex] * ti.heightScale;
                if (BlocksOverlookSightlines(wx, wy + hEst, wz))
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
            foreach (TreePrototype tp in data.treePrototypes)
            {
                if (tp.prefab == null) continue;
                foreach (Renderer r in tp.prefab.GetComponentsInChildren<Renderer>(true))
                {
                    foreach (Material m in r.sharedMaterials)
                    {
                        if (m == null || m.shader == null || !m.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal))
                        {
                            badShaders++;
                        }
                    }
                }
            }

            if (badShaders > 0)
                Debug.LogError($"[FAIL] Found {badShaders} renderer/tree material(s) with missing or non-URP shader!");
            else
                Debug.Log("[PASS] Zero pink/error shaders across scene and all scattered Terrain TreePrototypes.");

            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            if (tri.indices.Length == 0)
                Debug.LogError("[FAIL] Baked NavMesh has 0 triangles!");
            else
                Debug.Log($"[PASS] NavMesh active with {tri.indices.Length / 3} triangles.");

            int shadowPunctualCount = 0;
            foreach (Light l in Object.FindObjectsByType<Light>())
            {
                if ((l.type == LightType.Point || l.type == LightType.Spot) && l.shadows != LightShadows.None)
                {
                    shadowPunctualCount++;
                }
            }
            if (shadowPunctualCount > 6)
                Debug.LogError($"[FAIL] Too many shadow-casting punctual lights ({shadowPunctualCount} > 6)!");
            else
                Debug.Log($"[PASS] Shadow-casting punctual lights = {shadowPunctualCount} (<= 6 hero lights, Low 256px tier).");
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
