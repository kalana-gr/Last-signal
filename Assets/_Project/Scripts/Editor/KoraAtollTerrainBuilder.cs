using System;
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
    public static class KoraAtollTerrainBuilder
    {
        private const int HeightmapRes = 1025;
        private const int AlphamapRes = 1024;
        private const int TexSize = 1024;
        private const float WorldSize = 1200f;
        private const float MaxHeight = 180f;
        private const float SeaLevel = 14f;

        private const string RawPath = "Assets/_Project/Terrain/KoraAtoll_Heightmap.raw";
        private const string TrailMaskPath = "Assets/_Project/Terrain/KoraAtoll_TrailMask.png";
        private const string TerrainDataPath = "Assets/_Project/Terrain/KoraAtoll_TerrainData.asset";
        private const string LayersDir = "Assets/_Project/Terrain/Layers";
        private const string TexturesDir = "Assets/_Project/Textures/Terrain";
        private const string WaterMatPath = "Assets/_Project/Materials/Mat_OceanWater_Temp.mat";
        private const string VolumeProfilePath = "Assets/_Project/Terrain/KoraAtoll_VolumeProfile.asset";

        private struct LandmarkSpec
        {
            public string Id;
            public string DisplayName;
            public string DebugName;
            public float X;
            public float Z;
            public float TargetY;
            public float TriggerRadius;
            public Color BeaconColor;
        }

        private static readonly LandmarkSpec[] Landmarks =
        {
            new LandmarkSpec { Id = "LM_01_Landing",     DisplayName = "Parachute Landing Clearing",      DebugName = "LM_01_ParachuteLanding",   X = 600f, Z = 170f,  TargetY = 18.0f,  TriggerRadius = 26f, BeaconColor = new Color(1.00f, 0.85f, 0.25f) },
            new LandmarkSpec { Id = "LM_02_Overlook",    DisplayName = "Mountain Overlook Checkpoint",    DebugName = "LM_02_MountainOverlook",   X = 600f, Z = 440f,  TargetY = 128.0f, TriggerRadius = 22f, BeaconColor = new Color(1.00f, 0.35f, 0.22f) },
            new LandmarkSpec { Id = "LM_03_Aegis4",      DisplayName = "Crashed Plane (Aegis-4)",         DebugName = "LM_03_CrashedPlane_Aegis4",X = 260f, Z = 580f,  TargetY = 42.0f,  TriggerRadius = 42f, BeaconColor = new Color(0.25f, 0.82f, 1.00f) },
            new LandmarkSpec { Id = "LM_04_Outpost09",   DisplayName = "Outpost-09 Industrial Compound",  DebugName = "LM_04_Outpost09_Camp",     X = 910f, Z = 620f,  TargetY = 54.0f,  TriggerRadius = 80f, BeaconColor = new Color(0.35f, 0.95f, 0.42f) },
            new LandmarkSpec { Id = "LM_05_Cave1",       DisplayName = "Cave 1 Coastal Ridge",            DebugName = "LM_05_Cave1_CliffFace",    X = 950f, Z = 840f,  TargetY = 36.0f,  TriggerRadius = 18f, BeaconColor = new Color(0.80f, 0.45f, 1.00f) },
            new LandmarkSpec { Id = "LM_06_Cave2",       DisplayName = "Cave 2 Sea Cliffs",               DebugName = "LM_06_Cave2_CliffFace",    X = 830f, Z = 970f,  TargetY = 34.0f,  TriggerRadius = 18f, BeaconColor = new Color(1.00f, 0.48f, 0.85f) },
            new LandmarkSpec { Id = "LM_07_ShipCove",    DisplayName = "Abandoned Ship Cove (SS Horizon)",DebugName = "LM_07_ShipCove_SSHorizon", X = 650f, Z = 1055f, TargetY = 13.0f,  TriggerRadius = 32f, BeaconColor = new Color(0.25f, 0.58f, 1.00f) },
        };

        private enum SurfacePreset
        {
            WetBeachSand,
            OvergrownTrailDirt,
            JungleForestFloor,
            TropicalMossGrass,
            VolcanicCliffRock
        }

        [MenuItem("LAST SIGNAL/Build Kora Atoll Terrain")]
        public static void BuildKoraAtollTerrain()
        {
            if (!File.Exists(RawPath))
            {
                Debug.LogError($"[LAST SIGNAL] Missing heightmap file at '{RawPath}'. Run Tools/generate_kora_atoll_heightmap.py first.");
                return;
            }

            EnsureFolder("Assets/_Project/Terrain");
            EnsureFolder(LayersDir);
            EnsureFolder(TexturesDir);
            EnsureFolder("Assets/_Project/Materials");

            float[,] heights = LoadRaw16Bit(RawPath, HeightmapRes);
            TerrainData terrainData = CreateOrUpdateTerrainData(heights);

            TerrainLayer[] layers =
            {
                BuildTerrainLayer(SurfacePreset.WetBeachSand,       "WetBeachSand",       "TL_WetBeachSand",       new Vector2(14f, 14f), 0.75f),
                BuildTerrainLayer(SurfacePreset.OvergrownTrailDirt, "OvergrownTrailDirt", "TL_OvergrownTrailDirt", new Vector2(10f, 10f), 0.90f),
                BuildTerrainLayer(SurfacePreset.JungleForestFloor,  "JungleForestFloor",  "TL_JungleForestFloor",  new Vector2(12f, 12f), 0.95f),
                BuildTerrainLayer(SurfacePreset.TropicalMossGrass,  "TropicalMossGrass",  "TL_TropicalMossGrass",  new Vector2(12f, 12f), 0.85f),
                BuildTerrainLayer(SurfacePreset.VolcanicCliffRock,  "VolcanicCliffRock",  "TL_VolcanicCliffRock",  new Vector2(22f, 22f), 1.20f),
            };
            terrainData.terrainLayers = layers;
            EditorUtility.SetDirty(terrainData);

            AutoPaintSplatmap(terrainData);

            Terrain terrain = CreateOrReplaceTerrainObject(terrainData);
            CreateOceanWaterPlane();
            CreateDiscoveryZones(terrain);
            CreateTrailBreadcrumbs(terrain);
            CreateDebugLandmarks(terrain);
            ConfigureLightingAndPostProcessing(terrain);
            VerifySsaoEnabled();

            VerifyTerrainAndSightlines(terrain);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[LAST SIGNAL] 1200m Kora Atoll terrain build complete and scene saved.");
        }

        private static float[,] LoadRaw16Bit(string path, int res)
        {
            byte[] bytes = File.ReadAllBytes(path);
            int expectedBytes = res * res * 2;
            if (bytes.Length != expectedBytes)
            {
                throw new InvalidOperationException(
                    $"Heightmap '{path}' byte length is {bytes.Length}, expected {expectedBytes} ({res}x{res}x2).");
            }

            float[,] heights = new float[res, res];
            int idx = 0;
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    ushort raw = (ushort)(bytes[idx] | (bytes[idx + 1] << 8));
                    heights[z, x] = raw / 65535f;
                    idx += 2;
                }
            }
            return heights;
        }

        private static TerrainData CreateOrUpdateTerrainData(float[,] heights)
        {
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainDataPath);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, TerrainDataPath);
            }

            data.heightmapResolution = HeightmapRes;
            data.alphamapResolution = AlphamapRes;
            data.baseMapResolution = 1024;
            data.size = new Vector3(WorldSize, MaxHeight, WorldSize);
            data.SetHeights(0, 0, heights);
            EditorUtility.SetDirty(data);
            return data;
        }

        private static Terrain CreateOrReplaceTerrainObject(TerrainData terrainData)
        {
            GameObject existing = GameObject.Find("KoraAtoll_Terrain");
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            GameObject terrainGo = Terrain.CreateTerrainGameObject(terrainData);
            terrainGo.name = "KoraAtoll_Terrain";
            terrainGo.transform.position = Vector3.zero;
            terrainGo.isStatic = true;

            Terrain terrain = terrainGo.GetComponent<Terrain>();
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 750f;
            terrain.shadowCastingMode = ShadowCastingMode.On;

            if (terrain.materialTemplate == null && GraphicsSettings.currentRenderPipeline != null)
            {
                terrain.materialTemplate = GraphicsSettings.currentRenderPipeline.defaultTerrainMaterial;
            }
            if (terrain.materialTemplate == null)
            {
                Shader terrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
                if (terrainShader != null)
                {
                    terrain.materialTemplate = new Material(terrainShader);
                }
            }

            TerrainCollider collider = terrainGo.GetComponent<TerrainCollider>();
            if (collider != null)
            {
                collider.terrainData = terrainData;
            }

            return terrain;
        }

        private static TerrainLayer BuildTerrainLayer(
            SurfacePreset preset,
            string texPrefix,
            string layerAssetName,
            Vector2 tileSize,
            float normalScale)
        {
            string albedoPath = FindExistingTexture(texPrefix, new[] { "Albedo", "BaseColor", "Diffuse" });
            string normalPath = FindExistingTexture(texPrefix, new[] { "Normal", "NormalMap" });
            string maskPath = FindExistingTexture(texPrefix, new[] { "MaskMap", "Mask" });
            string roughPath = FindExistingTexture(texPrefix, new[] { "Roughness", "Rough" });

            bool generatedAny = false;

            if (string.IsNullOrEmpty(albedoPath) || string.IsNullOrEmpty(normalPath))
            {
                albedoPath = $"{TexturesDir}/{texPrefix}_Albedo.png";
                normalPath = $"{TexturesDir}/{texPrefix}_Normal.png";
                if (string.IsNullOrEmpty(maskPath) && string.IsNullOrEmpty(roughPath))
                {
                    maskPath = $"{TexturesDir}/{texPrefix}_MaskMap.png";
                }
                GenerateProceduralPbrMaps(preset, albedoPath, normalPath, string.IsNullOrEmpty(roughPath) ? maskPath : null);
                generatedAny = true;
            }

            if (string.IsNullOrEmpty(maskPath))
            {
                maskPath = $"{TexturesDir}/{texPrefix}_MaskMap.png";
                if (!string.IsNullOrEmpty(roughPath))
                {
                    ConvertRoughnessToMaskMap(roughPath, maskPath);
                }
                else
                {
                    GenerateProceduralMaskOnly(preset, maskPath);
                }
                generatedAny = true;
            }

            if (generatedAny)
            {
                AssetDatabase.Refresh();
            }

            ConfigureTextureImport(albedoPath, isNormal: false, isLinear: false);
            ConfigureTextureImport(normalPath, isNormal: true, isLinear: true);
            ConfigureTextureImport(maskPath, isNormal: false, isLinear: true);

            Texture2D albedoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            Texture2D maskTex = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);

            string layerPath = $"{LayersDir}/{layerAssetName}.terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, layerPath);
            }

            layer.diffuseTexture = albedoTex;
            layer.normalMapTexture = normalTex;
            layer.maskMapTexture = maskTex;
            layer.normalScale = normalScale;
            layer.tileSize = tileSize;
            layer.tileOffset = Vector2.zero;
            layer.metallic = 0f;
            layer.smoothness = 1f;
            layer.diffuseRemapMin = Vector4.zero;
            layer.diffuseRemapMax = Vector4.one;
            layer.maskMapRemapMin = Vector4.zero;
            layer.maskMapRemapMax = Vector4.one;
            EditorUtility.SetDirty(layer);

            return layer;
        }

        private static string FindExistingTexture(string prefix, string[] suffixes)
        {
            string[] exts = { "png", "tga", "jpg", "jpeg" };
            foreach (string s in suffixes)
            {
                foreach (string ext in exts)
                {
                    string candidate = $"{TexturesDir}/{prefix}_{s}.{ext}";
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
            return null;
        }

        private static void ConvertRoughnessToMaskMap(string roughPath, string maskOutPath)
        {
            ConfigureTextureImport(roughPath, isNormal: false, isLinear: true, readable: true);
            Texture2D roughTex = AssetDatabase.LoadAssetAtPath<Texture2D>(roughPath);
            Color32[] src = roughTex.GetPixels32();
            Color32[] dst = new Color32[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                byte smoothness = (byte)(255 - src[i].r);
                dst[i] = new Color32(0, 255, 0, smoothness);
            }

            Texture2D maskTex = new Texture2D(roughTex.width, roughTex.height, TextureFormat.RGBA32, false, true);
            maskTex.SetPixels32(dst);
            maskTex.Apply();
            File.WriteAllBytes(maskOutPath, maskTex.EncodeToPNG());
            Object.DestroyImmediate(maskTex);
        }

        private static void GenerateProceduralPbrMaps(
            SurfacePreset preset,
            string albedoPath,
            string normalPath,
            string maskPathOrNull)
        {
            float[,] heightField = new float[TexSize, TexSize];
            Color32[] albedoPx = new Color32[TexSize * TexSize];
            Color32[] maskPx = maskPathOrNull != null ? new Color32[TexSize * TexSize] : null;

            int seed = (int)preset * 131 + 19;
            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;
                    float nLow = PeriodicFbm(u, v, 4, 4, seed);
                    float nMid = PeriodicFbm(u, v, 16, 3, seed + 37);
                    float nFine = PeriodicFbm(u, v, 48, 2, seed + 79);

                    float hf;
                    Color col;
                    float ao;
                    float smooth;

                    switch (preset)
                    {
                        case SurfacePreset.WetBeachSand:
                            float ripple = 0.5f + 0.5f * Mathf.Sin((u * 8f + nLow * 1.4f) * Mathf.PI * 2f);
                            hf = 0.50f * ripple + 0.25f * nMid + 0.25f * nFine;
                            col = Color.Lerp(
                                new Color(0.71f, 0.61f, 0.44f),
                                new Color(0.88f, 0.79f, 0.59f),
                                0.55f * nLow + 0.45f * ripple);
                            ao = 0.85f + 0.15f * hf;
                            smooth = 0.22f + 0.14f * (1f - nFine);
                            break;

                        case SurfacePreset.OvergrownTrailDirt:
                            float pebble = Mathf.Clamp01((nFine - 0.58f) * 3.0f);
                            hf = 0.45f * nLow + 0.35f * nMid + 0.20f * pebble;
                            col = Color.Lerp(
                                new Color(0.28f, 0.20f, 0.13f),
                                new Color(0.45f, 0.34f, 0.22f),
                                0.65f * nLow + 0.35f * nMid);
                            col = Color.Lerp(col, new Color(0.20f, 0.30f, 0.12f), Mathf.Clamp01((nMid - 0.64f) * 2.5f) * 0.55f);
                            ao = 0.74f + 0.26f * hf;
                            smooth = 0.16f + 0.12f * (1f - pebble);
                            break;

                        case SurfacePreset.JungleForestFloor:
                            hf = 0.40f * nLow + 0.35f * nMid + 0.25f * nFine;
                            col = Color.Lerp(
                                new Color(0.16f, 0.13f, 0.08f),
                                new Color(0.30f, 0.23f, 0.14f),
                                hf);
                            float leaf = Mathf.Clamp01((nMid - 0.54f) * 2.4f);
                            col = Color.Lerp(col, new Color(0.24f, 0.29f, 0.12f), leaf * 0.52f);
                            ao = 0.68f + 0.32f * hf;
                            smooth = 0.20f + 0.14f * (1f - nFine);
                            break;

                        case SurfacePreset.TropicalMossGrass:
                            hf = 0.35f * nLow + 0.35f * nMid + 0.30f * nFine;
                            col = Color.Lerp(
                                new Color(0.14f, 0.27f, 0.09f),
                                new Color(0.31f, 0.47f, 0.17f),
                                0.55f * nLow + 0.45f * nFine);
                            ao = 0.72f + 0.28f * hf;
                            smooth = 0.18f + 0.12f * nMid;
                            break;

                        default: // VolcanicCliffRock
                            float strata = 1f - Mathf.Abs(2f * nMid - 1f);
                            hf = 0.40f * nLow + 0.40f * strata + 0.20f * nFine;
                            col = Color.Lerp(
                                new Color(0.16f, 0.16f, 0.17f),
                                new Color(0.35f, 0.33f, 0.31f),
                                hf);
                            ao = 0.62f + 0.38f * hf;
                            smooth = 0.20f + 0.16f * (1f - strata);
                            break;
                    }

                    heightField[y, x] = hf;
                    int idx = y * TexSize + x;
                    albedoPx[idx] = (Color32)col;
                    if (maskPx != null)
                    {
                        byte aoB = (byte)Mathf.RoundToInt(Mathf.Clamp01(ao) * 255f);
                        byte smB = (byte)Mathf.RoundToInt(Mathf.Clamp01(smooth) * 255f);
                        maskPx[idx] = new Color32(0, aoB, 0, smB);
                    }
                }
            }

            Color32[] normalPx = ComputeNormalMap(heightField, preset == SurfacePreset.VolcanicCliffRock ? 4.6f : 2.8f);
            SavePng(albedoPath, albedoPx, TexSize, TexSize, linear: false);
            SavePng(normalPath, normalPx, TexSize, TexSize, linear: true);
            if (maskPx != null)
            {
                SavePng(maskPathOrNull, maskPx, TexSize, TexSize, linear: true);
            }
        }

        private static void GenerateProceduralMaskOnly(SurfacePreset preset, string maskPath)
        {
            Color32[] maskPx = new Color32[TexSize * TexSize];
            int seed = (int)preset * 131 + 19;
            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;
                    float n = PeriodicFbm(u, v, 16, 3, seed + 37);
                    float baseSmooth = preset == SurfacePreset.WetBeachSand ? 0.24f : preset == SurfacePreset.VolcanicCliffRock ? 0.26f : 0.20f;
                    byte aoB = (byte)Mathf.RoundToInt((0.72f + 0.28f * n) * 255f);
                    byte smB = (byte)Mathf.RoundToInt(Mathf.Clamp01(baseSmooth + 0.10f * n) * 255f);
                    maskPx[y * TexSize + x] = new Color32(0, aoB, 0, smB);
                }
            }
            SavePng(maskPath, maskPx, TexSize, TexSize, linear: true);
        }

        private static Color32[] ComputeNormalMap(float[,] hf, float strength)
        {
            Color32[] normalPx = new Color32[TexSize * TexSize];
            for (int y = 0; y < TexSize; y++)
            {
                int ym = (y - 1 + TexSize) % TexSize;
                int yp = (y + 1) % TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    int xm = (x - 1 + TexSize) % TexSize;
                    int xp = (x + 1) % TexSize;

                    float dx = (hf[y, xp] - hf[y, xm]) * strength;
                    float dy = (hf[yp, x] - hf[ym, x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    normalPx[y * TexSize + x] = new Color32(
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

        private static void ConfigureTextureImport(string assetPath, bool isNormal, bool isLinear, bool readable = false, TextureWrapMode wrap = TextureWrapMode.Repeat)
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
            if (dirty) { importer.SaveAndReimport(); }
        }

        private static Texture2D LoadTrailMask()
        {
            if (!File.Exists(TrailMaskPath)) return null;
            AssetDatabase.Refresh();
            ConfigureTextureImport(TrailMaskPath, isNormal: false, isLinear: true, readable: true, wrap: TextureWrapMode.Clamp);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(TrailMaskPath);
        }

        private static void AutoPaintSplatmap(TerrainData data)
        {
            int res = data.alphamapResolution;
            float[,,] map = new float[res, res, 5];

            Texture2D trailTex = LoadTrailMask();
            int trailW = trailTex != null ? trailTex.width : 0;
            int trailH = trailTex != null ? trailTex.height : 0;
            Color32[] trailPx = trailTex != null ? trailTex.GetPixels32() : null;

            for (int z = 0; z < res; z++)
            {
                float nz = (float)z / (res - 1);
                for (int x = 0; x < res; x++)
                {
                    float nx = (float)x / (res - 1);
                    float y = data.GetInterpolatedHeight(nx, nz);
                    float slope = data.GetSteepness(nx, nz);

                    // 0: WetBeachSand, 1: OvergrownTrailDirt, 2: JungleForestFloor, 3: TropicalMossGrass, 4: VolcanicCliffRock
                    float sandW = 1f - Smoothstep(16.8f, 19.2f, y);
                    float steepRockW = Smoothstep(25f, 32f, slope);
                    float highBandW = Smoothstep(100f, 114f, y);

                    float noiseA = Mathf.PerlinNoise(nx * 18f + 3.1f, nz * 18f + 7.7f);
                    float noiseB = Mathf.PerlinNoise(nx * 42f + 11.3f, nz * 42f + 5.2f);
                    float edgeNoise = Mathf.PerlinNoise(nx * 55f + 2.4f, nz * 55f + 9.1f);

                    float trailSample = 0f;
                    if (trailPx != null)
                    {
                        int tx = Mathf.Clamp(Mathf.RoundToInt(nx * (trailW - 1)), 0, trailW - 1);
                        int tz = Mathf.Clamp(Mathf.RoundToInt(nz * (trailH - 1)), 0, trailH - 1);
                        trailSample = trailPx[tz * trailW + tx].r / 255f;
                    }
                    // Noisy organic trail edges partially reclaimed by jungle
                    float trailWVal = Mathf.Clamp01(trailSample * (0.65f + 0.55f * edgeNoise) - (1f - edgeNoise) * 0.14f);
                    trailWVal *= (1f - sandW * 0.8f) * (1f - steepRockW);

                    float forestBias = Mathf.Clamp01(0.46f * noiseA + 0.24f * noiseB + Mathf.InverseLerp(7f, 26f, slope) * 0.35f);
                    float midZone = (1f - sandW) * (1f - highBandW);
                    float forestW = midZone * forestBias;
                    float grassW = midZone * (1f - forestBias);

                    float highRock = highBandW * Mathf.Clamp01(0.45f + 0.55f * noiseA);
                    float highGrass = highBandW * (1f - highRock);
                    grassW += highGrass;

                    float rockW = Mathf.Max(steepRockW, highRock);

                    float nonRockScale = 1f - rockW;
                    float w1 = trailWVal * nonRockScale;
                    float remScale = Mathf.Max(0f, nonRockScale - w1);
                    float vegSum = sandW + forestW + grassW;
                    float w0 = vegSum > 1e-5f ? (sandW / vegSum) * remScale : 0f;
                    float w2 = vegSum > 1e-5f ? (forestW / vegSum) * remScale : remScale;
                    float w3 = vegSum > 1e-5f ? (grassW / vegSum) * remScale : 0f;
                    float w4 = rockW;

                    float total = w0 + w1 + w2 + w3 + w4;
                    if (total <= 1e-5f)
                    {
                        w3 = 1f;
                        total = 1f;
                    }

                    map[z, x, 0] = w0 / total;
                    map[z, x, 1] = w1 / total;
                    map[z, x, 2] = w2 / total;
                    map[z, x, 3] = w3 / total;
                    map[z, x, 4] = w4 / total;
                }
            }

            data.SetAlphamaps(0, 0, map);
        }

        private static void CreateOceanWaterPlane()
        {
            GameObject existing = GameObject.Find("Ocean_Water");
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            string waterNormalPath = $"{TexturesDir}/Water_Normal.png";
            string waterDetailNormalPath = $"{TexturesDir}/Water_DetailNormal.png";
            GenerateWaterNormalPng(waterNormalPath, 512, 6, 777, 1.5f);
            GenerateWaterNormalPng(waterDetailNormalPath, 512, 16, 889, 1.2f);
            AssetDatabase.Refresh();

            ConfigureTextureImport(waterNormalPath, isNormal: true, isLinear: true);
            ConfigureTextureImport(waterDetailNormalPath, isNormal: true, isLinear: true);
            Texture2D waterNormal = AssetDatabase.LoadAssetAtPath<Texture2D>(waterNormalPath);
            Texture2D waterDetail = AssetDatabase.LoadAssetAtPath<Texture2D>(waterDetailNormalPath);

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(WaterMatPath);
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null)
            {
                mat = new Material(litShader);
                AssetDatabase.CreateAsset(mat, WaterMatPath);
            }
            else if (mat.shader != litShader)
            {
                mat.shader = litShader;
            }

            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetColor("_BaseColor", new Color(0.02f, 0.24f, 0.31f, 0.80f));
            mat.SetFloat("_Metallic", 0.04f);
            mat.SetFloat("_Smoothness", 0.90f);
            if (waterNormal != null)
            {
                mat.SetTexture("_BumpMap", waterNormal);
                mat.SetFloat("_BumpScale", 0.35f);
                mat.SetTextureScale("_BaseMap", new Vector2(180f, 180f));
                mat.EnableKeyword("_NORMALMAP");
            }
            if (waterDetail != null)
            {
                mat.SetTexture("_DetailNormalMap", waterDetail);
                mat.SetFloat("_DetailNormalMapScale", 0.25f);
                mat.SetTextureScale("_DetailAlbedoMap", new Vector2(420f, 420f));
                mat.EnableKeyword("_DETAIL_MULX2");
            }
            EditorUtility.SetDirty(mat);

            GameObject water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "Ocean_Water";
            water.transform.position = new Vector3(600f, SeaLevel, 600f);
            // Built-in Plane is 10m x 10m -> (400, 1, 400) = 4000m x 4000m
            water.transform.localScale = new Vector3(400f, 1f, 400f);

            MeshCollider col = water.GetComponent<MeshCollider>();
            if (col != null) Object.DestroyImmediate(col);

            MeshRenderer mr = water.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private static void GenerateWaterNormalPng(string path, int size, int basePeriod, int seed, float strength)
        {
            if (File.Exists(path)) return;
            float[,] hf = new float[size, size];
            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    hf[y, x] = 0.6f * PeriodicFbm(u, v, basePeriod, 3, seed)
                             + 0.4f * Mathf.Sin((u * 4f + v * 3f) * Mathf.PI * 2f) * 0.5f;
                }
            }
            Color32[] nPx = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                int ym = (y + size - 1) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x + size - 1) % size;
                    int xp = (x + 1) % size;
                    float dx = (hf[y, xp] - hf[y, xm]) * strength;
                    float dy = (hf[yp, x] - hf[ym, x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    nPx[y * size + x] = new Color32(
                        (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f),
                        (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f),
                        255);
                }
            }
            SavePng(path, nPx, size, size, linear: true);
        }

        private static void CreateDiscoveryZones(Terrain terrain)
        {
            GameObject existing = GameObject.Find("World_DiscoveryZones");
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject root = new GameObject("World_DiscoveryZones");
            float baseY = terrain.transform.position.y;

            // 7 Main Landmarks
            foreach (var lm in Landmarks)
            {
                CreateDiscoverySphere(root.transform, terrain, baseY, lm.Id, lm.DisplayName, DiscoveryZoneType.Landmark, lm.X, lm.Z, lm.TriggerRadius);
            }

            // 2 Hidden Exploration Clearings
            CreateDiscoverySphere(root.transform, terrain, baseY, "CLR_HiddenScoutCamp", "Abandoned Jungle Scout Camp", DiscoveryZoneType.Landmark, 410f, 320f, 18f);
            CreateDiscoverySphere(root.transform, terrain, baseY, "CLR_WreckedSupplyTruck", "Wrecked Supply Truck Bend", DiscoveryZoneType.Landmark, 770f, 480f, 20f);

            // 5 Major Trail Junctions
            CreateDiscoverySphere(root.transform, terrain, baseY, "PATH_SouthSwitchbackFork", "South Ridge Switchback", DiscoveryZoneType.Path, 475f, 305f, 16f);
            CreateDiscoverySphere(root.transform, terrain, baseY, "PATH_OverlookWestBranch", "Overlook West Trail", DiscoveryZoneType.Path, 510f, 470f, 16f);
            CreateDiscoverySphere(root.transform, terrain, baseY, "PATH_OverlookEastBranch", "Overlook East Trail", DiscoveryZoneType.Path, 665f, 395f, 16f);
            CreateDiscoverySphere(root.transform, terrain, baseY, "PATH_NorthCoastalFork", "North Coastal Trail", DiscoveryZoneType.Path, 915f, 710f, 16f);
            CreateDiscoverySphere(root.transform, terrain, baseY, "PATH_CoveDescent", "Cove Cliff Descent", DiscoveryZoneType.Path, 765f, 1005f, 16f);
        }

        private static void CreateDiscoverySphere(
            Transform parent,
            Terrain terrain,
            float baseY,
            string id,
            string displayName,
            DiscoveryZoneType type,
            float x,
            float z,
            float radius)
        {
            float y = terrain.SampleHeight(new Vector3(x, 0f, z)) + baseY;
            GameObject go = new GameObject($"DZ_{id}");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(x, y, z);

            SphereCollider sc = go.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = radius;

            DiscoveryZone dz = go.AddComponent<DiscoveryZone>();
            dz.locationId = id;
            dz.displayName = displayName;
            dz.zoneType = type;
            dz.isDiscovered = false;
        }

        private static void CreateTrailBreadcrumbs(Terrain terrain)
        {
            GameObject existing = GameObject.Find("World_TrailBreadcrumbs");
            if (existing != null) Object.DestroyImmediate(existing);

            GameObject root = new GameObject("World_TrailBreadcrumbs");
            float baseY = terrain.transform.position.y;
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");

            Material woodMat = GetOrCreateSimpleMat("Assets/_Project/Materials/Mat_WeatheredWood_Breadcrumb.mat", litShader, new Color(0.28f, 0.21f, 0.14f), 0.18f, 0.0f);
            Material rustMat = GetOrCreateSimpleMat("Assets/_Project/Materials/Mat_RustedPole_Breadcrumb.mat", litShader, new Color(0.32f, 0.19f, 0.13f), 0.28f, 0.65f);
            Material ribbonMat = GetOrCreateSimpleMat("Assets/_Project/Materials/Mat_SurveyRibbon_Red.mat", litShader, new Color(0.82f, 0.14f, 0.12f), 0.20f, 0.0f);

            // 1. Weathered directional signposts at key trail forks (placed just off trail edge)
            CreateSignpost(root.transform, terrain, baseY, "Sign_ScoutFork", 482f, 300f, "OVERLOOK ^\n<- SCOUT CAMP", 35f, woodMat);
            CreateSignpost(root.transform, terrain, baseY, "Sign_WestBranch", 575f, 452f, "<- AEGIS-4 CRASH", -25f, woodMat);
            CreateSignpost(root.transform, terrain, baseY, "Sign_EastBranch", 632f, 422f, "OUTPOST-09 ->", 22f, woodMat);
            CreateSignpost(root.transform, terrain, baseY, "Sign_NorthCoastal", 924f, 704f, "COASTAL DOCK ->\nCAVE TRAIL ->", 12f, woodMat);

            // 2. Leaning rusted utility poles leading toward Outpost-09 West Gate
            Vector2[] poles =
            {
                new Vector2(665f, 405f),
                new Vector2(738f, 423f),
                new Vector2(776f, 486f),
                new Vector2(800f, 548f),
                new Vector2(818f, 608f),
            };
            for (int i = 0; i < poles.Length; i++)
            {
                float px = poles[i].x;
                float pz = poles[i].y;
                float py = terrain.SampleHeight(new Vector3(px, 0f, pz)) + baseY;
                GameObject pole = new GameObject($"UtilityPole_0{i + 1}");
                pole.transform.SetParent(root.transform, false);
                pole.transform.position = new Vector3(px, py - 0.3f, pz);
                pole.transform.rotation = Quaternion.Euler((i % 2 == 0 ? 4f : -3f), i * 18f, (i % 2 == 0 ? -6f : 5f));

                GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                shaft.name = "Shaft";
                shaft.transform.SetParent(pole.transform, false);
                shaft.transform.localPosition = new Vector3(0f, 3.2f, 0f);
                shaft.transform.localScale = new Vector3(0.22f, 3.2f, 0.22f);
                shaft.GetComponent<MeshRenderer>().sharedMaterial = rustMat;
                RemoveCollider(shaft);

                GameObject arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
                arm.name = "Crossbar";
                arm.transform.SetParent(pole.transform, false);
                arm.transform.localPosition = new Vector3(0f, 6.0f, 0f);
                arm.transform.localScale = new Vector3(1.6f, 0.12f, 0.14f);
                arm.GetComponent<MeshRenderer>().sharedMaterial = rustMat;
                RemoveCollider(arm);
            }

            // 3. Red survey ribbons on stakes at trail bends
            Vector2[] stakes =
            {
                new Vector2(560f, 198f), new Vector2(515f, 232f), new Vector2(534f, 368f),
                new Vector2(628f, 382f), new Vector2(430f, 518f), new Vector2(348f, 550f),
                new Vector2(944f, 778f), new Vector2(886f, 834f), new Vector2(826f, 902f),
                new Vector2(768f, 1008f), new Vector2(712f, 1034f),
            };
            for (int i = 0; i < stakes.Length; i++)
            {
                float sx = stakes[i].x;
                float sz = stakes[i].y;
                float sy = terrain.SampleHeight(new Vector3(sx, 0f, sz)) + baseY;
                GameObject stakeRoot = new GameObject($"SurveyRibbon_{i + 1:00}");
                stakeRoot.transform.SetParent(root.transform, false);
                stakeRoot.transform.position = new Vector3(sx, sy - 0.1f, sz);

                GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                post.name = "Stake";
                post.transform.SetParent(stakeRoot.transform, false);
                post.transform.localPosition = new Vector3(0f, 0.65f, 0f);
                post.transform.localScale = new Vector3(0.06f, 0.65f, 0.06f);
                post.GetComponent<MeshRenderer>().sharedMaterial = woodMat;
                RemoveCollider(post);

                GameObject ribbon = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ribbon.name = "Ribbon";
                ribbon.transform.SetParent(stakeRoot.transform, false);
                ribbon.transform.localPosition = new Vector3(0.16f, 1.15f, 0f);
                ribbon.transform.localRotation = Quaternion.Euler(0f, 12f * i, -18f);
                ribbon.transform.localScale = new Vector3(0.32f, 0.08f, 0.02f);
                ribbon.GetComponent<MeshRenderer>().sharedMaterial = ribbonMat;
                RemoveCollider(ribbon);
            }

            // 4. Tall rising dark smoke plume at Crashed Plane (260, 42, 580) visible from Overlook
            CreatePlaneSmokePlume(root.transform, terrain, baseY);
        }

        private static void CreateSignpost(
            Transform parent,
            Terrain terrain,
            float baseY,
            string name,
            float x,
            float z,
            string label,
            float yawDeg,
            Material woodMat)
        {
            float y = terrain.SampleHeight(new Vector3(x, 0f, z)) + baseY;
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(x, y - 0.15f, z);
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cube);
            post.name = "Post";
            post.transform.SetParent(go.transform, false);
            post.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            post.transform.localScale = new Vector3(0.14f, 2.0f, 0.14f);
            post.GetComponent<MeshRenderer>().sharedMaterial = woodMat;
            RemoveCollider(post);

            GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "Board";
            board.transform.SetParent(go.transform, false);
            board.transform.localPosition = new Vector3(0f, 1.72f, 0f);
            board.transform.localScale = new Vector3(1.25f, 0.45f, 0.06f);
            board.GetComponent<MeshRenderer>().sharedMaterial = woodMat;
            RemoveCollider(board);

            GameObject textGo = new GameObject("Label");
            textGo.transform.SetParent(board.transform, false);
            textGo.transform.localPosition = new Vector3(0f, 0f, -0.55f);
            textGo.transform.localScale = new Vector3(0.08f, 0.22f, 1f);
            TextMesh tm = textGo.AddComponent<TextMesh>();
            tm.text = label;
            tm.fontSize = 28;
            tm.characterSize = 0.25f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(0.92f, 0.88f, 0.78f);
        }

        private static void CreatePlaneSmokePlume(Transform parent, Terrain terrain, float baseY)
        {
            string smokeTexPath = $"{TexturesDir}/Smoke_SoftCloud.png";
            if (!File.Exists(smokeTexPath))
            {
                Color32[] px = new Color32[128 * 128];
                for (int y = 0; y < 128; y++)
                {
                    float dy = (y - 63.5f) / 63.5f;
                    for (int x = 0; x < 128; x++)
                    {
                        float dx = (x - 63.5f) / 63.5f;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = Mathf.Clamp01(1f - r);
                        a = a * a * (0.75f + 0.25f * PeriodicFbm(x / 128f, y / 128f, 4, 2, 991));
                        byte ab = (byte)Mathf.RoundToInt(a * 255f);
                        px[y * 128 + x] = new Color32(255, 255, 255, ab);
                    }
                }
                SavePng(smokeTexPath, px, 128, 128, linear: false);
                AssetDatabase.Refresh();
            }
            ConfigureTextureImport(smokeTexPath, isNormal: false, isLinear: false, wrap: TextureWrapMode.Clamp);
            Texture2D smokeTex = AssetDatabase.LoadAssetAtPath<Texture2D>(smokeTexPath);

            string smokeMatPath = "Assets/_Project/Materials/Mat_PlaneSmokePlume.mat";
            Material smokeMat = AssetDatabase.LoadAssetAtPath<Material>(smokeMatPath);
            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (smokeMat == null)
            {
                smokeMat = new Material(particleShader);
                AssetDatabase.CreateAsset(smokeMat, smokeMatPath);
            }
            else if (smokeMat.shader != particleShader)
            {
                smokeMat.shader = particleShader;
            }
            smokeMat.SetTexture("_BaseMap", smokeTex);
            smokeMat.SetColor("_BaseColor", new Color(0.16f, 0.16f, 0.17f, 0.65f));
            smokeMat.SetFloat("_Surface", 1f);
            smokeMat.SetFloat("_Blend", 0f);
            smokeMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            smokeMat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(smokeMat);

            float groundY = terrain.SampleHeight(new Vector3(260f, 0f, 580f)) + baseY;
            GameObject smokeGo = new GameObject("VFX_Aegis4_SmokePlume");
            smokeGo.transform.SetParent(parent, false);
            smokeGo.transform.position = new Vector3(260f, groundY + 1.5f, 580f);

            ParticleSystem ps = smokeGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(16f, 20f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6.8f, 8.5f);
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

            ParticleSystemRenderer psr = smokeGo.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = smokeMat;
            psr.maxParticleSize = 1.5f;
        }

        private static void CreateDebugLandmarks(Terrain terrain)
        {
            GameObject existing = GameObject.Find("DEBUG_Landmarks");
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            GameObject root = new GameObject("DEBUG_Landmarks");
            root.transform.position = Vector3.zero;
            float baseY = terrain.transform.position.y;
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");

            foreach (var lm in Landmarks)
            {
                float sampledY = terrain.SampleHeight(new Vector3(lm.X, 0f, lm.Z)) + baseY;
                GameObject anchor = new GameObject(lm.DebugName);
                anchor.transform.SetParent(root.transform, false);
                anchor.transform.position = new Vector3(lm.X, sampledY, lm.Z);

                GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beacon.name = "Beacon";
                beacon.transform.SetParent(anchor.transform, false);
                beacon.transform.localPosition = new Vector3(0f, 4f, 0f);
                beacon.transform.localScale = new Vector3(1.2f, 4f, 1.2f);
                RemoveCollider(beacon);

                string matPath = $"Assets/_Project/Materials/Mat_Debug_{lm.DebugName}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(litShader);
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                mat.SetColor("_BaseColor", lm.BeaconColor);
                mat.SetColor("_EmissionColor", lm.BeaconColor * 1.4f);
                mat.EnableKeyword("_EMISSION");
                EditorUtility.SetDirty(mat);

                MeshRenderer mr = beacon.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = mat;
            }

            float refX = 603f;
            float refZ = 170f;
            float refGroundY = terrain.SampleHeight(new Vector3(refX, 0f, refZ)) + baseY;
            GameObject scaleRef = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            scaleRef.name = "ScaleRef_Chris_1.8m";
            scaleRef.transform.SetParent(root.transform, false);
            scaleRef.transform.position = new Vector3(refX, refGroundY + 0.9f, refZ);
            scaleRef.transform.localScale = new Vector3(0.45f, 0.9f, 0.45f);
            RemoveCollider(scaleRef);

            Material refMat = GetOrCreateSimpleMat("Assets/_Project/Materials/Mat_Debug_ScaleRef.mat", litShader, new Color(0.92f, 0.92f, 0.94f), 0.3f, 0f);
            scaleRef.GetComponent<MeshRenderer>().sharedMaterial = refMat;

            // Keep DEBUG_Landmarks disabled by default so the world looks completely realistic
            root.SetActive(false);
        }

        private static void ConfigureLightingAndPostProcessing(Terrain terrain)
        {
            Light dirLight = null;
            foreach (Light l in Object.FindObjectsByType<Light>())
            {
                if (l.type == LightType.Directional)
                {
                    dirLight = l;
                    break;
                }
            }
            if (dirLight == null)
            {
                GameObject lightGo = new GameObject("Directional Light");
                dirLight = lightGo.AddComponent<Light>();
                dirLight.type = LightType.Directional;
            }
            dirLight.transform.rotation = Quaternion.Euler(26f, -42f, 0f);
            ColorUtility.TryParseHtmlString("#FFEBD0", out Color warmSun);
            dirLight.color = warmSun;
            dirLight.intensity = 2.4f;
            dirLight.shadows = LightShadows.Soft;
            RenderSettings.sun = dirLight;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            ColorUtility.TryParseHtmlString("#88A4B3", out Color fogColor);
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = 0.0022f;

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }

            if (!profile.TryGet(out Tonemapping tonemapping))
            {
                tonemapping = profile.Add<Tonemapping>(true);
            }
            tonemapping.mode.overrideState = true;
            tonemapping.mode.value = TonemappingMode.ACES;

            if (!profile.TryGet(out Bloom bloom))
            {
                bloom = profile.Add<Bloom>(true);
            }
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1.05f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.25f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.65f;

            if (!profile.TryGet(out Vignette vignette))
            {
                vignette = profile.Add<Vignette>(true);
            }
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0.22f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = 0.45f;

            if (!profile.TryGet(out ColorAdjustments colorAdj))
            {
                colorAdj = profile.Add<ColorAdjustments>(true);
            }
            colorAdj.contrast.overrideState = true;
            colorAdj.contrast.value = 14f;
            colorAdj.saturation.overrideState = true;
            colorAdj.saturation.value = 8f;
            colorAdj.postExposure.overrideState = true;
            colorAdj.postExposure.value = 0.05f;

            EditorUtility.SetDirty(profile);

            GameObject volGo = GameObject.Find("Global Volume");
            if (volGo == null)
            {
                volGo = new GameObject("Global Volume");
            }
            volGo.layer = 0;
            Volume volume = volGo.GetComponent<Volume>();
            if (volume == null) volume = volGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
            volume.enabled = true;

            Camera cam = Camera.main;
            if (cam == null)
            {
                GameObject camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            if (!cam.TryGetComponent(out UniversalAdditionalCameraData camData))
            {
                camData = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            }
            camData.renderPostProcessing = true;
            camData.volumeLayerMask = 1;
            cam.farClipPlane = 3000f;

            float overlookY = terrain.SampleHeight(new Vector3(600f, 0f, 440f)) + terrain.transform.position.y;
            cam.transform.position = new Vector3(600f, overlookY + 2.2f, 440f);
            cam.transform.LookAt(new Vector3(620f, 52f, 650f));
        }

        private static void VerifySsaoEnabled()
        {
            var urpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urpAsset == null) return;
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
            if (rendererData == null) return;

            bool foundSsao = false;
            foreach (var feature in rendererData.rendererFeatures)
            {
                if (feature != null && feature.GetType().Name.Contains("ScreenSpaceAmbientOcclusion"))
                {
                    foundSsao = true;
                    if (!feature.isActive)
                    {
                        feature.SetActive(true);
                        EditorUtility.SetDirty(rendererData);
                        Debug.Log("[LAST SIGNAL] Enabled ScreenSpaceAmbientOcclusion on PC_Renderer.asset.");
                    }
                    else
                    {
                        Debug.Log("[LAST SIGNAL] Verified ScreenSpaceAmbientOcclusion is active on PC_Renderer.asset.");
                    }
                }
            }
            if (!foundSsao)
            {
                Debug.LogWarning("[LAST SIGNAL] ScreenSpaceAmbientOcclusion feature not found on PC_Renderer.asset.");
            }
        }

        private static void VerifyTerrainAndSightlines(Terrain terrain)
        {
            float baseY = terrain.transform.position.y;
            Debug.Log("=== [LAST SIGNAL] Unity 1200m terrain.SampleHeight() Landmark Verification ===");
            bool allPassed = true;

            foreach (var lm in Landmarks)
            {
                float sampled = terrain.SampleHeight(new Vector3(lm.X, 0f, lm.Z)) + baseY;
                float delta = sampled - lm.TargetY;
                bool ok = Mathf.Abs(delta) <= 1.5f;
                if (!ok) allPassed = false;

                string msg = $"[{(ok ? "PASS" : "FAIL")}] {lm.DebugName} @ ({lm.X}, {lm.Z}) -> Target={lm.TargetY:F2}m | Sampled={sampled:F2}m | Delta={delta:+0.00;-0.00;0.00}m";
                if (ok) Debug.Log(msg); else Debug.LogError(msg);
            }

            float ridgeMax = 0f;
            for (float z = 870f; z <= 945f; z += 3f)
            {
                for (float x = 875f; x <= 945f; x += 3f)
                {
                    float sy = terrain.SampleHeight(new Vector3(x, 0f, z)) + baseY;
                    if (sy > ridgeMax) ridgeMax = sy;
                }
            }
            bool ridgeOk = ridgeMax >= 85f;
            if (!ridgeOk) allPassed = false;
            string ridgeMsg = $"[{(ridgeOk ? "PASS" : "FAIL")}] Cave 1/2 Tunnel Ridge Max Height = {ridgeMax:F2}m (req >= 85.00m)";
            if (ridgeOk) Debug.Log(ridgeMsg); else Debug.LogError(ridgeMsg);

            float overlookEyeY = terrain.SampleHeight(new Vector3(600f, 0f, 440f)) + baseY + 1.8f;
            CheckSightline(terrain, baseY, "Crashed Plane (Aegis-4)", new Vector3(600f, overlookEyeY, 440f), 260f, 580f, ref allPassed);
            CheckSightline(terrain, baseY, "Outpost-09 Plateau", new Vector3(600f, overlookEyeY, 440f), 910f, 620f, ref allPassed);

            if (allPassed)
            {
                Debug.Log("[LAST SIGNAL] ALL STAGE A 1200m TERRAIN & SIGHTLINE VERIFICATIONS PASSED.");
            }
        }

        private static void CheckSightline(
            Terrain terrain,
            float baseY,
            string targetName,
            Vector3 eyePos,
            float tx,
            float tz,
            ref bool allPassed)
        {
            float targetY = terrain.SampleHeight(new Vector3(tx, 0f, tz)) + baseY + 2.0f;
            Vector3 targetPos = new Vector3(tx, targetY, tz);

            float minClearance = float.MaxValue;
            const int samples = 300;
            for (int i = 1; i < samples; i++)
            {
                float t = (float)i / samples;
                Vector3 p = Vector3.Lerp(eyePos, targetPos, t);
                float groundY = terrain.SampleHeight(new Vector3(p.x, 0f, p.z)) + baseY;
                float clearance = p.y - groundY;
                if (clearance < minClearance) minClearance = clearance;
            }

            bool ok = minClearance > 0.45f;
            if (!ok) allPassed = false;
            string msg = $"[{(ok ? "PASS" : "FAIL")}] Sightline Overlook -> {targetName}: Min Clearance = {minClearance:F2}m";
            if (ok) Debug.Log(msg); else Debug.LogError(msg);
        }

        private static Material GetOrCreateSimpleMat(string path, Shader shader, Color color, float smoothness, float metallic)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void RemoveCollider(GameObject go)
        {
            Collider col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
        }

        private static float Smoothstep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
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
