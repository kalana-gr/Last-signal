using System;
using System.IO;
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
        private const int HeightmapRes = 513;
        private const int AlphamapRes = 512;
        private const int TexSize = 512;
        private const float WorldSize = 600f;
        private const float MaxHeight = 120f;
        private const float SeaLevel = 10f;

        private const string RawPath = "Assets/_Project/Terrain/KoraAtoll_Heightmap.raw";
        private const string TerrainDataPath = "Assets/_Project/Terrain/KoraAtoll_TerrainData.asset";
        private const string LayersDir = "Assets/_Project/Terrain/Layers";
        private const string TexturesDir = "Assets/_Project/Textures/Terrain";
        private const string WaterMatPath = "Assets/_Project/Materials/Mat_OceanWater_Temp.mat";
        private const string VolumeProfilePath = "Assets/_Project/Terrain/KoraAtoll_VolumeProfile.asset";

        private struct LandmarkSpec
        {
            public string Name;
            public float X;
            public float Z;
            public float TargetY;
            public Color BeaconColor;
        }

        private static readonly LandmarkSpec[] Landmarks =
        {
            new LandmarkSpec { Name = "LM_01_ParachuteLanding",  X = 300f, Z = 90f,  TargetY = 13.0f, BeaconColor = new Color(1.00f, 0.85f, 0.25f) },
            new LandmarkSpec { Name = "LM_02_MountainOverlook",  X = 300f, Z = 220f, TargetY = 82.0f, BeaconColor = new Color(1.00f, 0.35f, 0.22f) },
            new LandmarkSpec { Name = "LM_03_CrashedPlane_Aegis4", X = 140f, Z = 290f, TargetY = 28.0f, BeaconColor = new Color(0.25f, 0.82f, 1.00f) },
            new LandmarkSpec { Name = "LM_04_Outpost09_Camp",    X = 450f, Z = 310f, TargetY = 36.0f, BeaconColor = new Color(0.35f, 0.95f, 0.42f) },
            new LandmarkSpec { Name = "LM_05_Cave1_CliffFace",   X = 480f, Z = 420f, TargetY = 24.0f, BeaconColor = new Color(0.80f, 0.45f, 1.00f) },
            new LandmarkSpec { Name = "LM_06_Cave2_CliffFace",   X = 430f, Z = 490f, TargetY = 24.0f, BeaconColor = new Color(1.00f, 0.48f, 0.85f) },
            new LandmarkSpec { Name = "LM_07_ShipCove_SSHorizon", X = 340f, Z = 535f, TargetY = 9.5f,  BeaconColor = new Color(0.25f, 0.58f, 1.00f) },
        };

        private enum SurfacePreset
        {
            Sand,
            JungleDirt,
            MossyGrass,
            VolcanicRock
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
                BuildTerrainLayer(SurfacePreset.Sand,         "Sand",         "TL_Sand",         new Vector2(12f, 12f), 0.75f),
                BuildTerrainLayer(SurfacePreset.JungleDirt,   "JungleDirt",   "TL_JungleDirt",   new Vector2(10f, 10f), 0.95f),
                BuildTerrainLayer(SurfacePreset.MossyGrass,   "MossyGrass",   "TL_MossyGrass",   new Vector2(10f, 10f), 0.85f),
                BuildTerrainLayer(SurfacePreset.VolcanicRock, "VolcanicRock", "TL_VolcanicRock", new Vector2(18f, 18f), 1.15f),
            };
            terrainData.terrainLayers = layers;
            EditorUtility.SetDirty(terrainData);

            AutoPaintSplatmap(terrainData);

            Terrain terrain = CreateOrReplaceTerrainObject(terrainData);
            CreateOceanWaterPlane();
            CreateDebugLandmarks(terrain);
            ConfigureLightingAndPostProcessing(terrain);

            VerifyTerrainAndSightlines(terrain);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[LAST SIGNAL] Kora Atoll terrain build complete and scene saved.");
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
            data.baseMapResolution = 512;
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
            terrain.basemapDistance = 500f;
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
            int w = roughTex.width;
            int h = roughTex.height;
            Color32[] src = roughTex.GetPixels32();
            Color32[] dst = new Color32[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                byte smoothness = (byte)(255 - src[i].r);
                dst[i] = new Color32(0, 255, 0, smoothness);
            }

            Texture2D maskTex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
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

            int seed = (int)preset * 97 + 13;
            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;
                    float nLow = PeriodicFbm(u, v, 4, 4, seed);
                    float nMid = PeriodicFbm(u, v, 12, 3, seed + 31);
                    float nFine = PeriodicFbm(u, v, 32, 2, seed + 71);

                    float hf;
                    Color col;
                    float ao;
                    float smooth;

                    switch (preset)
                    {
                        case SurfacePreset.Sand:
                            float ripple = 0.5f + 0.5f * Mathf.Sin((u * 8f + nLow * 1.4f) * Mathf.PI * 2f);
                            hf = 0.55f * ripple + 0.25f * nMid + 0.20f * nFine;
                            col = Color.Lerp(
                                new Color(0.76f, 0.67f, 0.49f),
                                new Color(0.89f, 0.81f, 0.62f),
                                0.55f * nLow + 0.45f * ripple);
                            ao = 0.86f + 0.14f * hf;
                            smooth = 0.14f + 0.08f * nFine;
                            break;

                        case SurfacePreset.JungleDirt:
                            hf = 0.45f * nLow + 0.35f * nMid + 0.20f * nFine;
                            col = Color.Lerp(
                                new Color(0.24f, 0.17f, 0.11f),
                                new Color(0.40f, 0.29f, 0.19f),
                                hf);
                            // Subtle mossy flecks in damp soil
                            float mossFleck = Mathf.Clamp01((nLow - 0.60f) * 3.0f);
                            col = Color.Lerp(col, new Color(0.22f, 0.31f, 0.14f), mossFleck * 0.45f);
                            ao = 0.72f + 0.28f * hf;
                            smooth = 0.18f + 0.14f * (1f - nFine);
                            break;

                        case SurfacePreset.MossyGrass:
                            hf = 0.35f * nLow + 0.35f * nMid + 0.30f * nFine;
                            col = Color.Lerp(
                                new Color(0.16f, 0.29f, 0.11f),
                                new Color(0.32f, 0.47f, 0.18f),
                                0.55f * nLow + 0.45f * nFine);
                            ao = 0.74f + 0.26f * hf;
                            smooth = 0.20f + 0.12f * nMid;
                            break;

                        default: // VolcanicRock
                            float strata = 1f - Mathf.Abs(2f * nMid - 1f);
                            hf = 0.40f * nLow + 0.40f * strata + 0.20f * nFine;
                            col = Color.Lerp(
                                new Color(0.18f, 0.18f, 0.19f),
                                new Color(0.36f, 0.34f, 0.32f),
                                hf);
                            ao = 0.65f + 0.35f * hf;
                            smooth = 0.22f + 0.18f * (1f - strata);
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

            Color32[] normalPx = ComputeNormalMap(heightField, preset == SurfacePreset.VolcanicRock ? 4.2f : 2.6f);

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
            int seed = (int)preset * 97 + 13;
            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;
                    float n = PeriodicFbm(u, v, 12, 3, seed + 31);
                    float baseSmooth = preset == SurfacePreset.Sand ? 0.16f : preset == SurfacePreset.VolcanicRock ? 0.28f : 0.22f;
                    byte aoB = (byte)Mathf.RoundToInt((0.75f + 0.25f * n) * 255f);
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

            float v0 = Mathf.Lerp(v00, v10, tx);
            float v1 = Mathf.Lerp(v01, v11, tx);
            return Mathf.Lerp(v0, v1, ty);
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

        private static void ConfigureTextureImport(string assetPath, bool isNormal, bool isLinear, bool readable = false)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            bool dirty = false;
            TextureImporterType targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != targetType) { importer.textureType = targetType; dirty = true; }
            if (importer.sRGBTexture != !isLinear) { importer.sRGBTexture = !isLinear; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Repeat) { importer.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (importer.anisoLevel != 8) { importer.anisoLevel = 8; dirty = true; }
            if (readable && !importer.isReadable) { importer.isReadable = true; dirty = true; }
            if (dirty) { importer.SaveAndReimport(); }
        }

        private static void AutoPaintSplatmap(TerrainData data)
        {
            int res = data.alphamapResolution;
            float[,,] map = new float[res, res, 4];

            for (int z = 0; z < res; z++)
            {
                float nz = (float)z / (res - 1);
                for (int x = 0; x < res; x++)
                {
                    float nx = (float)x / (res - 1);
                    float y = data.GetInterpolatedHeight(nx, nz);
                    float slope = data.GetSteepness(nx, nz);

                    // 0: Sand, 1: JungleDirt, 2: MossyGrass, 3: VolcanicRock
                    float sandW = 1f - Smoothstep(12.2f, 14.5f, y);
                    float steepRockW = Smoothstep(26f, 34f, slope);
                    float highBandW = Smoothstep(66f, 76f, y);

                    float noiseA = Mathf.PerlinNoise(nx * 14f + 3.1f, nz * 14f + 7.7f);
                    float noiseB = Mathf.PerlinNoise(nx * 28f + 11.3f, nz * 28f + 5.2f);
                    float dirtBias = Mathf.Clamp01(0.45f * noiseA + 0.25f * noiseB + Mathf.InverseLerp(8f, 28f, slope) * 0.40f);

                    float midZone = (1f - sandW) * (1f - highBandW);
                    float dirtW = midZone * dirtBias;
                    float grassW = midZone * (1f - dirtBias);

                    // Above 68m: Mossy Grass + Exposed Volcanic Rock
                    float highRock = highBandW * Mathf.Clamp01(0.45f + 0.55f * noiseA);
                    float highGrass = highBandW * (1f - highRock);

                    grassW += highGrass;
                    float rockW = Mathf.Max(steepRockW, highRock);

                    // Steep cliff rock overrides lower layers cleanly
                    float nonRockScale = 1f - rockW;
                    float w0 = sandW * nonRockScale;
                    float w1 = dirtW * nonRockScale;
                    float w2 = grassW * nonRockScale;
                    float w3 = rockW;

                    float total = w0 + w1 + w2 + w3;
                    if (total <= 1e-5f)
                    {
                        w2 = 1f;
                        total = 1f;
                    }

                    map[z, x, 0] = w0 / total;
                    map[z, x, 1] = w1 / total;
                    map[z, x, 2] = w2 / total;
                    map[z, x, 3] = w3 / total;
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
            if (!File.Exists(waterNormalPath))
            {
                float[,] hf = new float[256, 256];
                for (int y = 0; y < 256; y++)
                {
                    float v = y / 256f;
                    for (int x = 0; x < 256; x++)
                    {
                        float u = x / 256f;
                        hf[y, x] = 0.6f * PeriodicFbm(u, v, 6, 3, 777)
                                 + 0.4f * Mathf.Sin((u * 4f + v * 3f) * Mathf.PI * 2f) * 0.5f;
                    }
                }
                Color32[] nPx = new Color32[256 * 256];
                for (int y = 0; y < 256; y++)
                {
                    int ym = (y + 255) % 256;
                    int yp = (y + 1) % 256;
                    for (int x = 0; x < 256; x++)
                    {
                        int xm = (x + 255) % 256;
                        int xp = (x + 1) % 256;
                        float dx = (hf[y, xp] - hf[y, xm]) * 1.4f;
                        float dy = (hf[yp, x] - hf[ym, x]) * 1.4f;
                        Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                        nPx[y * 256 + x] = new Color32(
                            (byte)Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f),
                            (byte)Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f),
                            (byte)Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f),
                            255);
                    }
                }
                SavePng(waterNormalPath, nPx, 256, 256, linear: true);
                AssetDatabase.Refresh();
            }
            ConfigureTextureImport(waterNormalPath, isNormal: true, isLinear: true);
            Texture2D waterNormal = AssetDatabase.LoadAssetAtPath<Texture2D>(waterNormalPath);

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

            mat.SetFloat("_Surface", 1f); // Transparent
            mat.SetFloat("_Blend", 0f);   // Alpha
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetColor("_BaseColor", new Color(0.03f, 0.27f, 0.34f, 0.78f));
            mat.SetFloat("_Metallic", 0.05f);
            mat.SetFloat("_Smoothness", 0.88f);
            if (waterNormal != null)
            {
                mat.SetTexture("_BumpMap", waterNormal);
                mat.SetFloat("_BumpScale", 0.35f);
                mat.SetTextureScale("_BaseMap", new Vector2(120f, 120f));
                mat.EnableKeyword("_NORMALMAP");
            }
            EditorUtility.SetDirty(mat);

            GameObject water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "Ocean_Water";
            water.transform.position = new Vector3(300f, SeaLevel, 300f);
            // Built-in Plane is 10m x 10m -> scale (200, 1, 200) = 2000m x 2000m
            water.transform.localScale = new Vector3(200f, 1f, 200f);

            MeshCollider col = water.GetComponent<MeshCollider>();
            if (col != null) Object.DestroyImmediate(col);

            MeshRenderer mr = water.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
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
                GameObject anchor = new GameObject(lm.Name);
                anchor.transform.SetParent(root.transform, false);
                anchor.transform.position = new Vector3(lm.X, sampledY, lm.Z);

                GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beacon.name = "Beacon";
                beacon.transform.SetParent(anchor.transform, false);
                beacon.transform.localPosition = new Vector3(0f, 4f, 0f);
                beacon.transform.localScale = new Vector3(1.2f, 4f, 1.2f);
                Collider col = beacon.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);

                string matPath = $"Assets/_Project/Materials/Mat_Debug_{lm.Name}.mat";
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

            // 1.8m human scale reference capsule at Landing Clearing
            float refX = 302.5f;
            float refZ = 90f;
            float refGroundY = terrain.SampleHeight(new Vector3(refX, 0f, refZ)) + baseY;
            GameObject scaleRef = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            scaleRef.name = "ScaleRef_Chris_1.8m";
            scaleRef.transform.SetParent(root.transform, false);
            scaleRef.transform.position = new Vector3(refX, refGroundY + 0.9f, refZ);
            // Default Unity Capsule is 2.0m tall -> Y scale 0.9 = exact 1.8m height
            scaleRef.transform.localScale = new Vector3(0.45f, 0.9f, 0.45f);
            Collider refCol = scaleRef.GetComponent<Collider>();
            if (refCol != null) Object.DestroyImmediate(refCol);

            string refMatPath = "Assets/_Project/Materials/Mat_Debug_ScaleRef.mat";
            Material refMat = AssetDatabase.LoadAssetAtPath<Material>(refMatPath);
            if (refMat == null)
            {
                refMat = new Material(litShader);
                AssetDatabase.CreateAsset(refMat, refMatPath);
            }
            refMat.SetColor("_BaseColor", new Color(0.92f, 0.92f, 0.94f));
            EditorUtility.SetDirty(refMat);
            MeshRenderer refMr = scaleRef.GetComponent<MeshRenderer>();
            if (refMr != null) refMr.sharedMaterial = refMat;
        }

        private static void ConfigureLightingAndPostProcessing(Terrain terrain)
        {
            // 1. Directional Light: X=28 deg, Y=-40 deg, warm #FFF1D6, intensity 2.2, Soft Shadows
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
            dirLight.transform.rotation = Quaternion.Euler(28f, -40f, 0f);
            ColorUtility.TryParseHtmlString("#FFF1D6", out Color warmSun);
            dirLight.color = warmSun;
            dirLight.intensity = 2.2f;
            dirLight.shadows = LightShadows.Soft;
            RenderSettings.sun = dirLight;

            // 2. Humid distance fog: #8EA8B5, Exp2, density 0.0035
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            ColorUtility.TryParseHtmlString("#8EA8B5", out Color fogColor);
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = 0.0035f;

            // 3. URP Global Volume: ACES Tonemapping + subtle Bloom (Threshold 1.1, Intensity 0.25)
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
            bloom.threshold.value = 1.1f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.25f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.65f;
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

            // 4. Ensure Main Camera has URP Post-Processing enabled and overlooks the island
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
            camData.volumeLayerMask = 1; // Layer 0 Default
            cam.farClipPlane = 2000f;

            float overlookY = terrain.SampleHeight(new Vector3(300f, 0f, 220f)) + terrain.transform.position.y;
            cam.transform.position = new Vector3(300f, overlookY + 2.2f, 220f);
            cam.transform.LookAt(new Vector3(300f, 34f, 350f));
        }

        private static void VerifyTerrainAndSightlines(Terrain terrain)
        {
            float baseY = terrain.transform.position.y;
            Debug.Log("=== [LAST SIGNAL] Unity terrain.SampleHeight() Landmark Verification ===");
            bool allPassed = true;

            foreach (var lm in Landmarks)
            {
                float sampled = terrain.SampleHeight(new Vector3(lm.X, 0f, lm.Z)) + baseY;
                float delta = sampled - lm.TargetY;
                bool ok = Mathf.Abs(delta) <= 1.5f;
                if (!ok) allPassed = false;

                string msg = $"[{(ok ? "PASS" : "FAIL")}] {lm.Name} @ ({lm.X}, {lm.Z}) -> Target={lm.TargetY:F2}m | Sampled={sampled:F2}m | Delta={delta:+0.00;-0.00;0.00}m";
                if (ok) Debug.Log(msg); else Debug.LogError(msg);
            }

            // Verify Cave 1/2 steep ridge height >= 55m
            float ridgeMax = 0f;
            for (float z = 435f; z <= 475f; z += 2f)
            {
                for (float x = 440f; x <= 480f; x += 2f)
                {
                    float sy = terrain.SampleHeight(new Vector3(x, 0f, z)) + baseY;
                    if (sy > ridgeMax) ridgeMax = sy;
                }
            }
            bool ridgeOk = ridgeMax >= 55f;
            if (!ridgeOk) allPassed = false;
            string ridgeMsg = $"[{(ridgeOk ? "PASS" : "FAIL")}] Cave 1/2 Tunnel Ridge Max Height = {ridgeMax:F2}m (req >= 55.00m)";
            if (ridgeOk) Debug.Log(ridgeMsg); else Debug.LogError(ridgeMsg);

            // Verify sightlines from Mountain Overlook (300, 220) to Crashed Plane (140, 290) and Outpost-09 (450, 310)
            float overlookEyeY = terrain.SampleHeight(new Vector3(300f, 0f, 220f)) + baseY + 1.8f;
            CheckSightline(terrain, baseY, "Crashed Plane (Aegis-4)", new Vector3(300f, overlookEyeY, 220f), 140f, 290f, ref allPassed);
            CheckSightline(terrain, baseY, "Outpost-09 Camp", new Vector3(300f, overlookEyeY, 220f), 450f, 310f, ref allPassed);

            if (allPassed)
            {
                Debug.Log("[LAST SIGNAL] ALL PHASE 2 TERRAIN & SIGHTLINE VERIFICATIONS PASSED.");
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
            const int samples = 200;
            for (int i = 1; i < samples; i++)
            {
                float t = (float)i / samples;
                Vector3 p = Vector3.Lerp(eyePos, targetPos, t);
                float groundY = terrain.SampleHeight(new Vector3(p.x, 0f, p.z)) + baseY;
                float clearance = p.y - groundY;
                if (clearance < minClearance) minClearance = clearance;
            }

            bool ok = minClearance > 0.5f;
            if (!ok) allPassed = false;
            string msg = $"[{(ok ? "PASS" : "FAIL")}] Sightline Overlook -> {targetName}: Min Clearance = {minClearance:F2}m";
            if (ok) Debug.Log(msg); else Debug.LogError(msg);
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
