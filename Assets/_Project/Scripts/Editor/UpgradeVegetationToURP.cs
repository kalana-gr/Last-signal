using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LastSignal.Editor
{
    public static class UpgradeVegetationToURP
    {
        private static readonly string[] TargetKeywords = { "ZNS3D", "Hipernt", "Palm", "Vegetation", "Pine" };

        [MenuItem("LAST SIGNAL/Upgrade Imported Vegetation to URP")]
        public static void ConvertAllImportedVegetation()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                Debug.LogError("[LAST SIGNAL] Could not find 'Universal Render Pipeline/Lit' shader!");
                return;
            }

            List<string> searchRoots = DiscoverPackRoots();
            if (searchRoots.Count == 0)
            {
                Debug.LogWarning("[LAST SIGNAL] No imported vegetation pack folders found under Assets/.");
                return;
            }

            string[] matGuids = AssetDatabase.FindAssets("t:Material", searchRoots.ToArray());
            int convertedCount = 0;
            int foliageCount = 0;
            int opaqueCount = 0;

            foreach (string guid in matGuids)
            {
                string matPath = AssetDatabase.GUIDToAssetPath(guid);
                if (!matPath.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null) continue;

                ConvertSingleMaterial(mat, matPath, urpLit, ref foliageCount, ref opaqueCount);
                convertedCount++;
            }

            // Ensure any embedded FBX materials on prefabs (e.g. Female_Base) are also upgraded or remapped
            int embeddedFixed = FixNonUrpPrefabMaterials(searchRoots, urpLit);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Audit all prefabs inside the imported packs
            int brokenCount = AuditPrefabs(searchRoots);

            Debug.Log(
                $"[LAST SIGNAL] Upgraded {convertedCount} standalone materials ({foliageCount} foliage, {opaqueCount} opaque/bark/rock) " +
                $"and {embeddedFixed} embedded prefab material(s) to URP Lit. Broken/non-URP prefab slots remaining: {brokenCount}.");
        }

        private static List<string> DiscoverPackRoots()
        {
            var roots = new List<string>();
            foreach (string subFolder in AssetDatabase.GetSubFolders("Assets"))
            {
                if (subFolder.Equals("Assets/_Project", StringComparison.OrdinalIgnoreCase)) continue;
                string folderName = Path.GetFileName(subFolder);
                foreach (string kw in TargetKeywords)
                {
                    if (folderName.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        roots.Add(subFolder);
                        break;
                    }
                }
            }
            return roots;
        }

        private static void ConvertSingleMaterial(
            Material mat,
            string matPath,
            Shader urpLit,
            ref int foliageCount,
            ref int opaqueCount)
        {
            string upperPath = matPath.ToUpperInvariant();

            // 1. Read saved HDRP / Built-in properties BEFORE changing shader
            SerializedObject so = new SerializedObject(mat);
            ExtractSavedProperties(
                so,
                out Texture2D baseTex, out Vector2 baseScale, out Vector2 baseOffset,
                out Texture2D normalTex,
                out Texture2D maskTex,
                out Color origColor,
                out float alphaCutoffEnable,
                out float savedCutoff);

            string[] oldKeywords = mat.shaderKeywords ?? Array.Empty<string>();
            bool hadAlphaKeyword = Array.Exists(oldKeywords,
                k => k == "_ALPHATEST_ON" || k == "_ALPHABLEND_ON" || k == "_ALPHAPREMULTIPLY_ON");

            // Fallback live lookup if shader still responds
            if (baseTex == null)
            {
                if (mat.HasProperty("_BaseColorMap")) baseTex = mat.GetTexture("_BaseColorMap") as Texture2D;
                if (baseTex == null && mat.HasProperty("_MainTex")) baseTex = mat.GetTexture("_MainTex") as Texture2D;
                if (baseTex == null && mat.HasProperty("_BaseMap")) baseTex = mat.GetTexture("_BaseMap") as Texture2D;
            }
            if (normalTex == null)
            {
                if (mat.HasProperty("_NormalMap")) normalTex = mat.GetTexture("_NormalMap") as Texture2D;
                if (normalTex == null && mat.HasProperty("_BumpMap")) normalTex = mat.GetTexture("_BumpMap") as Texture2D;
            }
            if (maskTex == null)
            {
                if (mat.HasProperty("_MaskMap")) maskTex = mat.GetTexture("_MaskMap") as Texture2D;
                if (maskTex == null && mat.HasProperty("_MetallicGlossMap")) maskTex = mat.GetTexture("_MetallicGlossMap") as Texture2D;
            }

            // 2. Classify Opaque vs Foliage cleanly
            bool isOpaque = upperPath.Contains("TRUNK")
                         || upperPath.Contains("BARK")
                         || upperPath.Contains("ROCK")
                         || upperPath.Contains("FLOOR")
                         || (upperPath.Contains("SHRUB") && upperPath.Contains("BRANCH"));

            bool isFoliage = !isOpaque && (
                                upperPath.Contains("LEAF")
                             || upperPath.Contains("GRASS")
                             || upperPath.Contains("FROND")
                             || upperPath.Contains("PLANT")
                             || upperPath.Contains("FLOWER")
                             || (upperPath.Contains("HIPERNT") && upperPath.Contains("BRANCH"))
                             || alphaCutoffEnable > 0.5f
                             || hadAlphaKeyword);

            // 3. Switch to URP Lit & wipe stale HDRP/Built-in passes/keywords
            if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }
            mat.shaderKeywords = Array.Empty<string>();

            SerializedObject cleanSo = new SerializedObject(mat);
            SerializedProperty disabledPasses = cleanSo.FindProperty("disabledShaderPasses");
            if (disabledPasses != null && disabledPasses.isArray)
            {
                disabledPasses.ClearArray();
            }
            SerializedProperty customQueue = cleanSo.FindProperty("m_CustomRenderQueue");
            if (customQueue != null)
            {
                customQueue.intValue = -1;
            }
            cleanSo.ApplyModifiedPropertiesWithoutUndo();

            // Explicitly reset surface/blend state
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
            mat.SetFloat("_ZWrite", 1f);
            mat.SetFloat("_Metallic", 0f);

            // 4. Re-bind textures & ensure NormalMaps are imported properly
            if (baseTex != null)
            {
                mat.SetTexture("_BaseMap", baseTex);
                mat.SetTextureScale("_BaseMap", baseScale);
                mat.SetTextureOffset("_BaseMap", baseOffset);
            }
            else
            {
                Debug.LogWarning($"[LAST SIGNAL] Material '{matPath}' has no BaseMap texture!");
            }

            if (normalTex != null)
            {
                EnsureNormalMapImporter(normalTex);
                mat.SetTexture("_BumpMap", normalTex);
                mat.SetFloat("_BumpScale", 1.0f);
                mat.EnableKeyword("_NORMALMAP");
            }

            if (maskTex != null)
            {
                mat.SetTexture("_MetallicGlossMap", maskTex);
                mat.SetTexture("_OcclusionMap", maskTex);
                mat.SetFloat("_OcclusionStrength", 0.85f);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.EnableKeyword("_OCCLUSIONMAP");
            }

            // 5. Apply Foliage vs Opaque URP parameters
            if (isFoliage)
            {
                float cutoff = (upperPath.Contains("GRASS") || upperPath.Contains("PINE") || upperPath.Contains("BRANCH"))
                    ? 0.38f
                    : (savedCutoff > 0.05f && savedCutoff <= 0.6f ? Mathf.Clamp(savedCutoff, 0.35f, 0.45f) : 0.42f);

                Color tint;
                if (upperPath.Contains("FLOWER"))
                    tint = new Color(0.95f, 0.96f, 0.92f, 1f);
                else if (upperPath.Contains("PINE") || (upperPath.Contains("HIPERNT") && upperPath.Contains("BRANCH")))
                    tint = new Color(0.76f, 0.86f, 0.72f, 1f);
                else if (upperPath.Contains("OAK") || upperPath.Contains("PLANE") || upperPath.Contains("SHRUB"))
                    tint = new Color(0.78f, 0.90f, 0.72f, 1f);
                else
                    tint = new Color(0.80f, 0.92f, 0.72f, 1f);

                mat.SetColor("_BaseColor", tint);
                mat.SetFloat("_AlphaClip", 1f);
                mat.SetFloat("_Cutoff", cutoff);
                mat.SetFloat("_Cull", 0f); // Render Face = Both (double-sided)
                mat.SetFloat("_Smoothness", 0.18f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.renderQueue = (int)RenderQueue.AlphaTest;
                mat.doubleSidedGI = true;
                foliageCount++;
            }
            else
            {
                Color tint = upperPath.Contains("FLOOR") ? new Color(origColor.r, origColor.g, origColor.b, 1f) : Color.white;
                mat.SetColor("_BaseColor", tint);
                mat.SetFloat("_AlphaClip", 0f);
                mat.SetFloat("_Cull", 2f); // Backface culled opaque
                mat.SetFloat("_Smoothness", maskTex != null ? 0.25f : 0.15f);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = (int)RenderQueue.Geometry;
                opaqueCount++;
            }

            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
        }

        private static void ExtractSavedProperties(
            SerializedObject so,
            out Texture2D baseTex, out Vector2 baseScale, out Vector2 baseOffset,
            out Texture2D normalTex,
            out Texture2D maskTex,
            out Color origColor,
            out float alphaCutoffEnable,
            out float savedCutoff)
        {
            baseTex = null;
            baseScale = Vector2.one;
            baseOffset = Vector2.zero;
            normalTex = null;
            maskTex = null;
            origColor = Color.white;
            alphaCutoffEnable = 0f;
            savedCutoff = 0.42f;

            SerializedProperty texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");
            if (texEnvs != null && texEnvs.isArray)
            {
                Texture2D baseColorMap = null, mainTex = null, baseMap = null;
                Vector2 baseColorMapScale = Vector2.one, baseColorMapOffset = Vector2.zero;
                Vector2 mainTexScale = Vector2.one, mainTexOffset = Vector2.zero;
                Vector2 baseMapScale = Vector2.one, baseMapOffset = Vector2.zero;

                Texture2D normalMap = null, bumpMap = null;
                Texture2D maskMap = null, metallicGloss = null;

                for (int i = 0; i < texEnvs.arraySize; i++)
                {
                    SerializedProperty elem = texEnvs.GetArrayElementAtIndex(i);
                    string propName = elem.FindPropertyRelative("first")?.stringValue;
                    SerializedProperty valProp = elem.FindPropertyRelative("second");
                    if (string.IsNullOrEmpty(propName) || valProp == null) continue;

                    Texture2D tex = valProp.FindPropertyRelative("m_Texture")?.objectReferenceValue as Texture2D;
                    Vector2 sc = valProp.FindPropertyRelative("m_Scale")?.vector2Value ?? Vector2.one;
                    Vector2 off = valProp.FindPropertyRelative("m_Offset")?.vector2Value ?? Vector2.zero;

                    switch (propName)
                    {
                        case "_BaseColorMap":
                            baseColorMap = tex; baseColorMapScale = sc; baseColorMapOffset = off; break;
                        case "_MainTex":
                            mainTex = tex; mainTexScale = sc; mainTexOffset = off; break;
                        case "_BaseMap":
                            baseMap = tex; baseMapScale = sc; baseMapOffset = off; break;
                        case "_NormalMap":
                            normalMap = tex; break;
                        case "_BumpMap":
                            bumpMap = tex; break;
                        case "_MaskMap":
                            maskMap = tex; break;
                        case "_MetallicGlossMap":
                            metallicGloss = tex; break;
                    }
                }

                if (baseColorMap != null) { baseTex = baseColorMap; baseScale = baseColorMapScale; baseOffset = baseColorMapOffset; }
                else if (mainTex != null) { baseTex = mainTex; baseScale = mainTexScale; baseOffset = mainTexOffset; }
                else if (baseMap != null) { baseTex = baseMap; baseScale = baseMapScale; baseOffset = baseMapOffset; }

                normalTex = normalMap != null ? normalMap : bumpMap;
                maskTex = maskMap != null ? maskMap : metallicGloss;
            }

            SerializedProperty floats = so.FindProperty("m_SavedProperties.m_Floats");
            if (floats != null && floats.isArray)
            {
                for (int i = 0; i < floats.arraySize; i++)
                {
                    SerializedProperty elem = floats.GetArrayElementAtIndex(i);
                    string propName = elem.FindPropertyRelative("first")?.stringValue;
                    float fVal = elem.FindPropertyRelative("second")?.floatValue ?? 0f;
                    if (propName == "_AlphaCutoffEnable" || propName == "_AlphaClip") alphaCutoffEnable = Mathf.Max(alphaCutoffEnable, fVal);
                    if (propName == "_Cutoff" || propName == "_AlphaCutoff") savedCutoff = fVal;
                }
            }

            SerializedProperty colors = so.FindProperty("m_SavedProperties.m_Colors");
            if (colors != null && colors.isArray)
            {
                bool foundBase = false;
                for (int i = 0; i < colors.arraySize; i++)
                {
                    SerializedProperty elem = colors.GetArrayElementAtIndex(i);
                    string propName = elem.FindPropertyRelative("first")?.stringValue;
                    Color cVal = elem.FindPropertyRelative("second")?.colorValue ?? Color.white;
                    if (propName == "_BaseColor") { origColor = cVal; foundBase = true; }
                    else if (propName == "_Color" && !foundBase) { origColor = cVal; }
                }
            }
        }

        private static void EnsureNormalMapImporter(Texture2D normalTex)
        {
            string texPath = AssetDatabase.GetAssetPath(normalTex);
            if (string.IsNullOrEmpty(texPath)) return;
            TextureImporter importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (importer != null && importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }
        }

        private static int FixNonUrpPrefabMaterials(List<string> searchRoots, Shader urpLit)
        {
            int fixedCount = 0;
            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", searchRoots.ToArray());

            foreach (string guid in prefabGuids)
            {
                string pfPath = AssetDatabase.GUIDToAssetPath(guid);
                GameObject pf = AssetDatabase.LoadAssetAtPath<GameObject>(pfPath);
                if (pf == null) continue;

                bool prefabChanged = false;
                foreach (Renderer r in pf.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        Material m = mats[i];
                        if (m != null && m.shader != null && m.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        // Embedded or missing material inside FBX: create/remap a clean URP material next to the prefab
                        string matDir = Path.GetDirectoryName(pfPath)?.Replace('\\', '/');
                        string safeName = $"{pf.name}_Embedded_{i}.mat";
                        string outMatPath = $"{matDir}/{safeName}";
                        Material newMat = AssetDatabase.LoadAssetAtPath<Material>(outMatPath);
                        if (newMat == null)
                        {
                            newMat = new Material(urpLit);
                            newMat.SetColor("_BaseColor", new Color(0.55f, 0.55f, 0.55f, 1f));
                            newMat.SetFloat("_Smoothness", 0.25f);
                            newMat.enableInstancing = true;
                            AssetDatabase.CreateAsset(newMat, outMatPath);
                        }
                        mats[i] = newMat;
                        prefabChanged = true;
                        fixedCount++;
                    }
                    if (prefabChanged)
                    {
                        r.sharedMaterials = mats;
                    }
                }
                if (prefabChanged)
                {
                    EditorUtility.SetDirty(pf);
                }
            }
            return fixedCount;
        }

        private static int AuditPrefabs(List<string> searchRoots)
        {
            int broken = 0;
            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", searchRoots.ToArray());
            foreach (string guid in prefabGuids)
            {
                string pfPath = AssetDatabase.GUIDToAssetPath(guid);
                GameObject pf = AssetDatabase.LoadAssetAtPath<GameObject>(pfPath);
                if (pf == null) continue;

                foreach (Renderer r in pf.GetComponentsInChildren<Renderer>(true))
                {
                    foreach (Material m in r.sharedMaterials)
                    {
                        if (m == null || m.shader == null)
                        {
                            Debug.LogError($"[FAIL] Prefab '{pfPath}' on '{r.gameObject.name}' has NULL material/shader!");
                            broken++;
                            continue;
                        }

                        string sName = m.shader.name;
                        if (!sName.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal) || sName.Contains("Error"))
                        {
                            Debug.LogError($"[FAIL] Prefab '{pfPath}' material '{m.name}' still uses non-URP/error shader '{sName}'!");
                            broken++;
                        }
                    }
                }
            }

            if (broken == 0)
            {
                Debug.Log($"[PASS] Audited {prefabGuids.Length} imported prefabs: 0 pink, missing, HDRP, or Built-in shaders remaining.");
            }
            return broken;
        }
    }
}
