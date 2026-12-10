using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.Combat;
using LastSignal.Interaction;
using LastSignal.Inventory;
using LastSignal.Player;
using LastSignal.Wildlife;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace LastSignal.Editor
{
    public static class WireWildlifeAndHunting
    {
        private const string PropsMatDir = "Assets/_Project/Materials/Props";
        private const string WildMatDir = "Assets/_Project/Materials/Wildlife";
        private const string WildTexDir = "Assets/_Project/Textures/Wildlife";
        private const string PropsPrefabsDir = "Assets/_Project/Prefabs/Props";
        private const string WildPrefabsDir = "Assets/_Project/Prefabs/Wildlife";
        private const string WildMeatPrefabPath = PropsPrefabsDir + "/PF_Pickup_WildMeat.prefab";
        private const string RabbitPrefabPath = WildPrefabsDir + "/PF_Wildlife_JungleRabbit.prefab";
        private const string BirdPrefabPath = WildPrefabsDir + "/PF_Wildlife_TropicalBird.prefab";

        [MenuItem("LAST SIGNAL/Wire Wildlife & Hunting")]
        public static void WireAll()
        {
            Terrain terrain = GameObject.Find("KoraAtoll_Terrain")?.GetComponent<Terrain>();
            if (terrain == null)
            {
                Debug.LogError("[LAST SIGNAL] KoraAtoll_Terrain not found in scene!");
                return;
            }
            float baseY = terrain.transform.position.y;

            // 1. Build textured URP Lit materials & remap all 6 Phase 6.5 FBX models
            Dictionary<string, Material> matMap = EnsureToolPropAndWildlifeMaterials();

            // 2. Build PF_Pickup_WildMeat + PF_Wildlife_JungleRabbit + PF_Wildlife_TropicalBird
            GameObject pfMeat = BuildWildMeatPickupPrefab();
            GameObject pfRabbit = BuildWildlifePrefab(
                "Assets/_Project/Models/Wildlife/Wildlife_JungleRabbit.fbx",
                "PF_Wildlife_JungleRabbit",
                RabbitPrefabPath,
                WildlifeSpecies.JungleRabbit,
                hp: 20f,
                colCenter: new Vector3(0f, 0.17f, 0f),
                colSize: new Vector3(0.32f, 0.34f, 0.48f),
                agentRadius: 0.22f,
                agentSpeed: 6.0f,
                pfMeat);
            GameObject pfBird = BuildWildlifePrefab(
                "Assets/_Project/Models/Wildlife/Wildlife_TropicalBird.fbx",
                "PF_Wildlife_TropicalBird",
                BirdPrefabPath,
                WildlifeSpecies.TropicalBird,
                hp: 15f,
                colCenter: new Vector3(0f, 0.17f, 0f),
                colSize: new Vector3(0.30f, 0.32f, 0.40f),
                agentRadius: 0.18f,
                agentSpeed: 6.8f,
                pfMeat);

            // 3. Ensure active player hunting material & balanced survival rates
            GameObject player = GameObject.Find("PF_Player_Chris");
            if (player != null)
            {
                PlayerHuntingController hunting = player.GetComponent<PlayerHuntingController>();
                if (hunting == null) hunting = player.AddComponent<PlayerHuntingController>();
                if (matMap.TryGetValue("Mat_Prop_VolcanicStone", out Material stoneMat))
                {
                    hunting.SetStoneMaterial(stoneMat);
                }
                PlayerSurvivalSystem surv = player.GetComponent<PlayerSurvivalSystem>();
                if (surv != null) surv.ApplyBalancedRates();
                EditorUtility.SetDirty(player);
            }

            // 4. Scatter 20 Jungle Rabbits + 16 Tropical Birds strictly onto World_NavMesh
            ScatterWildlife(terrain, baseY, pfRabbit, pfBird);

            // 5. Run Phase 6.5 End-to-End Audit
            bool passed = VerifyPhase65();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            if (passed)
            {
                Debug.Log("[LAST SIGNAL] Phase 6.5 wildlife, hunting, sprint/IK fixes, and food scatter wired and saved.");
            }
        }

        // ======================================================================
        // 1. TEXTURED URP MATERIALS & FBX REMAP
        // ======================================================================
        public static Dictionary<string, Material> EnsureToolPropAndWildlifeMaterials()
        {
            EnsureFolder("Assets/_Project/Materials");
            EnsureFolder(PropsMatDir);
            EnsureFolder(WildMatDir);
            EnsureFolder("Assets/_Project/Textures");
            EnsureFolder(WildTexDir);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            var map = new Dictionary<string, Material>();

            map["Mat_Tool_FlashlightBody"]  = CreateTexturedMat(PropsMatDir, "Mat_Tool_FlashlightBody",  lit, new Color(0.14f, 0.16f, 0.18f), 0.80f, 0.45f);
            map["Mat_Tool_FlashlightLens"]  = CreateTexturedMat(PropsMatDir, "Mat_Tool_FlashlightLens",  lit, new Color(1.00f, 0.94f, 0.80f), 0.10f, 0.75f, new Color(1.00f, 0.94f, 0.80f) * 3.0f);
            map["Mat_Weapon_KnifeGrip"]     = CreateTexturedMat(PropsMatDir, "Mat_Weapon_KnifeGrip",     lit, new Color(0.22f, 0.16f, 0.10f), 0.10f, 0.28f);
            map["Mat_Weapon_KnifeBlade"]    = CreateTexturedMat(PropsMatDir, "Mat_Weapon_KnifeBlade",    lit, new Color(0.76f, 0.79f, 0.83f), 0.90f, 0.65f);
            map["Mat_Prop_Coconut"]         = CreateTexturedMat(PropsMatDir, "Mat_Prop_Coconut",         lit, new Color(0.36f, 0.22f, 0.11f), 0.00f, 0.22f, texNoise: 0.16f);
            map["Mat_Prop_WildMeat"]        = CreateTexturedMat(PropsMatDir, "Mat_Prop_WildMeat",        lit, new Color(0.58f, 0.22f, 0.17f), 0.05f, 0.30f, texNoise: 0.14f);
            map["Mat_Prop_VolcanicStone"]   = CreateTexturedMat(PropsMatDir, "Mat_Prop_VolcanicStone",   lit, new Color(0.26f, 0.27f, 0.26f), 0.00f, 0.18f, texNoise: 0.20f);

            map["Mat_Wildlife_RabbitFur"]   = CreateTexturedMat(WildMatDir, "Mat_Wildlife_RabbitFur",   lit, new Color(0.49f, 0.37f, 0.25f), 0.00f, 0.18f, texNoise: 0.18f);
            map["Mat_Wildlife_RabbitBelly"] = CreateTexturedMat(WildMatDir, "Mat_Wildlife_RabbitBelly", lit, new Color(0.84f, 0.79f, 0.70f), 0.00f, 0.18f, texNoise: 0.10f);
            map["Mat_Wildlife_BirdTeal"]    = CreateTexturedMat(WildMatDir, "Mat_Wildlife_BirdTeal",    lit, new Color(0.12f, 0.56f, 0.54f), 0.05f, 0.30f, texNoise: 0.14f);
            map["Mat_Wildlife_BirdChest"]   = CreateTexturedMat(WildMatDir, "Mat_Wildlife_BirdChest",   lit, new Color(0.88f, 0.54f, 0.18f), 0.05f, 0.26f, texNoise: 0.12f);
            map["Mat_Wildlife_Beak"]        = CreateTexturedMat(WildMatDir, "Mat_Wildlife_Beak",        lit, new Color(0.86f, 0.68f, 0.16f), 0.05f, 0.42f);
            map["Mat_Wildlife_EyeDark"]     = CreateTexturedMat(WildMatDir, "Mat_Wildlife_EyeDark",     lit, new Color(0.04f, 0.04f, 0.05f), 0.10f, 0.80f);

            string[] fbxPaths =
            {
                "Assets/_Project/Models/Props/Tool_Flashlight.fbx",
                "Assets/_Project/Models/Props/Weapon_SurvivalKnife.fbx",
                "Assets/_Project/Models/Props/Prop_Coconut.fbx",
                "Assets/_Project/Models/Props/Prop_WildMeat.fbx",
                "Assets/_Project/Models/Wildlife/Wildlife_JungleRabbit.fbx",
                "Assets/_Project/Models/Wildlife/Wildlife_TropicalBird.fbx"
            };
            foreach (string p in fbxPaths)
            {
                RemapFbx(p, map);
            }

            AssetDatabase.SaveAssets();
            return map;
        }

        private static Material CreateTexturedMat(
            string matDir,
            string matName,
            Shader shader,
            Color baseCol,
            float metallic,
            float smoothness,
            Color? emission = null,
            float texNoise = 0.08f)
        {
            string texPath = $"{WildTexDir}/{matName}_Albedo.png";
            if (!File.Exists(texPath))
            {
                const int s = 64;
                Color32[] px = new Color32[s * s];
                int seed = Math.Abs(matName.GetHashCode()) % 997;
                for (int y = 0; y < s; y++)
                {
                    for (int x = 0; x < s; x++)
                    {
                        float n = Mathf.PerlinNoise((x + seed) * 0.22f, (y + seed) * 0.22f) - 0.5f;
                        Color c = baseCol * Mathf.Clamp01(1f + n * texNoise * 2f);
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
            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

            string matPath = $"{matDir}/{matName}.mat";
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
            mat.SetTexture("_BaseMap", albedo);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                mat.SetColor("_EmissionColor", emission.Value);
                mat.EnableKeyword("_EMISSION");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void RemapFbx(string fbxPath, Dictionary<string, Material> mats)
        {
            ModelImporter imp = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (imp == null) return;
            imp.globalScale = 1.0f;
            imp.useFileScale = true;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            foreach (var kv in mats)
            {
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
            }
            imp.SaveAndReimport();
        }

        // ======================================================================
        // 2. PREFAB CREATION
        // ======================================================================
        private static GameObject BuildWildMeatPickupPrefab()
        {
            EnsureFolder(PropsPrefabsDir);
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Models/Props/Prop_WildMeat.fbx");
            GameObject root = new GameObject("PF_Pickup_WildMeat");
            if (fbx != null)
            {
                GameObject vis = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
                vis.transform.localPosition = Vector3.zero;
                vis.transform.localScale = Vector3.one * 1.15f;
                foreach (Collider c in vis.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            }
            BoxCollider bc = root.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.center = new Vector3(0f, 0.20f, 0f);
            bc.size = new Vector3(0.65f, 0.50f, 0.65f);

            WorldPickup wp = root.AddComponent<WorldPickup>();
            wp.Configure("WildMeat_Drop", "Take Wild Game Meat (+30 Hunger)", new[] { new ItemGrant(ItemId.WildMeat, 1) });

            GameObject pf = PrefabUtility.SaveAsPrefabAsset(root, WildMeatPrefabPath);
            Object.DestroyImmediate(root);
            return pf;
        }

        private static GameObject BuildWildlifePrefab(
            string fbxPath,
            string prefabName,
            string savePath,
            WildlifeSpecies species,
            float hp,
            Vector3 colCenter,
            Vector3 colSize,
            float agentRadius,
            float agentSpeed,
            GameObject meatPrefab)
        {
            EnsureFolder(WildPrefabsDir);
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            GameObject root = new GameObject(prefabName);

            if (fbx != null)
            {
                GameObject vis = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
                vis.name = "Model";
                vis.transform.localPosition = Vector3.zero;
                vis.transform.localRotation = Quaternion.identity;
                foreach (Collider c in vis.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            }

            BoxCollider bc = root.AddComponent<BoxCollider>();
            bc.isTrigger = false;
            bc.center = colCenter;
            bc.size = colSize;

            NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
            agent.radius = agentRadius;
            agent.height = 0.45f;
            agent.speed = agentSpeed;
            agent.angularSpeed = 420f;
            agent.acceleration = 14f;
            agent.stoppingDistance = 0.25f;
            agent.baseOffset = 0f;

            HealthComponent health = root.AddComponent<HealthComponent>();
            health.Configure(hp);

            WildlifeAI ai = root.AddComponent<WildlifeAI>();
            ai.Configure(species, meatPrefab);

            GameObject pf = PrefabUtility.SaveAsPrefabAsset(root, savePath);
            Object.DestroyImmediate(root);
            return pf;
        }

        // ======================================================================
        // 3. NAVMESH-VALIDATED WILDLIFE SCATTERING (20 RABBITS + 16 BIRDS = 36)
        // ======================================================================
        private static void ScatterWildlife(Terrain terrain, float baseY, GameObject pfRabbit, GameObject pfBird)
        {
            GameObject old = GameObject.Find("World_Wildlife");
            if (old != null) Object.DestroyImmediate(old);

            GameObject root = new GameObject("World_Wildlife");
            var placedPositions = new List<Vector3>();

            // Regions weighted toward early survival (Landing, Trails, Scout Camp, Overlook flanks, Coast)
            (float xMin, float xMax, float zMin, float zMax)[] rabbitRegions =
            {
                (555f, 645f, 185f, 245f), // Near Parachute Landing clearing & South Trail
                (395f, 495f, 275f, 355f), // Hidden Scout Camp & Switchback meadow
                (335f, 520f, 470f, 565f), // West valley approaching Aegis-4
                (675f, 785f, 420f, 525f), // East valley / Supply Truck Bend
                (665f, 810f, 945f, 1020f),// Coastal meadow between Cave 2 and Ship Cove
            };

            (float xMin, float xMax, float zMin, float zMax)[] birdRegions =
            {
                (545f, 655f, 150f, 195f), // Landing sandy beach & palm edge
                (405f, 485f, 290f, 345f), // Scout Camp clearing edge
                (350f, 500f, 480f, 550f), // West Branch trails
                (660f, 760f, 995f, 1045f),// Ship Cove shoreline
            };

            Random.InitState(20260605);
            int rabbits = SpawnSpeciesGroup(terrain, baseY, root.transform, pfRabbit, "JungleRabbit", 20, rabbitRegions, placedPositions);
            int birds   = SpawnSpeciesGroup(terrain, baseY, root.transform, pfBird,   "TropicalBird", 16, birdRegions,   placedPositions);

            Debug.Log($"[LAST SIGNAL] Spawned {rabbits} Jungle Rabbits + {birds} Tropical Birds ({rabbits + birds} total) on World_NavMesh.");
        }

        private static int SpawnSpeciesGroup(
            Terrain terrain,
            float baseY,
            Transform parent,
            GameObject prefab,
            string prefix,
            int targetCount,
            (float xMin, float xMax, float zMin, float zMax)[] regions,
            List<Vector3> placed)
        {
            int count = 0;
            int attempts = 0;
            while (count < targetCount && attempts < 1200)
            {
                attempts++;
                var reg = regions[(count + attempts) % regions.Length];
                float wx = Random.Range(reg.xMin, reg.xMax);
                float wz = Random.Range(reg.zMin, reg.zMax);

                // Exclude Outpost-09 compound, Aegis-4 fuselage core, and Caves
                if (wx >= 822f && wx <= 998f && wz >= 542f && wz <= 698f) continue;
                if (Vector2.Distance(new Vector2(wx, wz), new Vector2(260f, 580f)) < 22f) continue;
                if (Vector2.Distance(new Vector2(wx, wz), new Vector2(950f, 840f)) < 18f) continue;
                if (Vector2.Distance(new Vector2(wx, wz), new Vector2(830f, 970f)) < 18f) continue;

                float ty = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + baseY;
                if (ty < 15.0f || ty > 120f) continue; // Keep dry and off sheer mountain crags

                if (!NavMesh.SamplePosition(new Vector3(wx, ty, wz), out NavMeshHit hit, 10.0f, NavMesh.AllAreas))
                {
                    continue;
                }
                if (hit.position.y < 14.8f) continue;

                bool tooClose = false;
                for (int i = 0; i < placed.Count; i++)
                {
                    if ((placed[i] - hit.position).sqrMagnitude < 16f) // >= 4m spacing
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose) continue;

                GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                go.name = $"{prefix}_{count + 1:00}";
                go.transform.position = hit.position;
                go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                placed.Add(hit.position);
                count++;
            }
            return count;
        }

        // ======================================================================
        // 4. PHASE 6.5 COMPLETE AUDIT SUITE
        // ======================================================================
        private static bool VerifyPhase65()
        {
            Debug.Log("=== [LAST SIGNAL] Phase 6.5 Sprint/IK, Hunger, Food & Wildlife Verification ===");
            int fails = 0;

            // 1. Verify Animator Controller (Foot IK, Running 0.90-1.05 cadence, LeftArm_Torch Layer)
            AnimatorController ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(SetupChrisCharacter.ChrisControllerPath);
            bool footIkOk = false;
            bool runScaleOk = false;
            bool torchLayerOk = ac != null && ac.layers.Length >= 2 && ac.layers[1].iKPass && ac.layers[1].avatarMask != null;
            if (ac != null && ac.layers.Length > 0)
            {
                foreach (ChildAnimatorState cs in ac.layers[0].stateMachine.states)
                {
                    if (cs.state.name == "Locomotion" && cs.state.motion is BlendTree bt)
                    {
                        footIkOk = cs.state.iKOnFeet;
                        foreach (ChildMotion cm in bt.children)
                        {
                            if (cm.motion != null && cm.motion.name == "Running")
                            {
                                runScaleOk = cm.timeScale >= 0.90f && cm.timeScale <= 1.05f;
                            }
                        }
                    }
                }
            }
            if (footIkOk && runScaleOk && torchLayerOk)
                Debug.Log("[PASS] AC_Chris.controller: Locomotion FootIK=True, Running timeScale in [0.90,1.05], LeftArm_Torch IK layer active.");
            else
            {
                Debug.LogError($"[FAIL] Animator check: footIk={footIkOk}, runScaleOk={runScaleOk}, torchLayerOk={torchLayerOk}");
                fails++;
            }

            // 2. Verify Chris Rig, Hand IK, Hunting Controller & Rebalanced Hunger Rates
            GameObject player = GameObject.Find("PF_Player_Chris");
            PlayerSurvivalSystem surv = player != null ? player.GetComponent<PlayerSurvivalSystem>() : null;
            ChrisHandIKAndProps handProps = player != null ? player.GetComponentInChildren<ChrisHandIKAndProps>(true) : null;
            PlayerHuntingController hunting = player != null ? player.GetComponent<PlayerHuntingController>() : null;

            bool ratesOk = surv != null &&
                           Mathf.Abs(surv.IdleHungerDrain - 0.02f) < 0.001f &&
                           Mathf.Abs(surv.WalkHungerDrain - 0.08f) < 0.001f &&
                           Mathf.Abs(surv.SprintHungerDrain - 0.24f) < 0.001f;
            if (ratesOk && handProps != null && hunting != null)
                Debug.Log("[PASS] Player rig: balanced hunger (0.02/0.08/0.24), ChrisHandIKAndProps, and PlayerHuntingController wired.");
            else
            {
                Debug.LogError($"[FAIL] Player check: ratesOk={ratesOk}, handProps={handProps != null}, hunting={hunting != null}");
                fails++;
            }

            // 3. Verify Circuits == 12, Batteries == 4, Food at Landing/Aegis-4/ScoutCamp/Truck, Coconuts == 12, Knife present
            WorldPickup[] pickups = Object.FindObjectsByType<WorldPickup>();
            int circuits = 0, batteries = 0, coconuts = 0;
            int foodLanding = 0, foodPlane = 0, foodCamp = 0, foodTruck = 0;
            bool hasKnife = false;

            foreach (WorldPickup wp in pickups)
            {
                circuits += wp.GetItemCount(ItemId.CircuitComponent);
                batteries += wp.GetItemCount(ItemId.IndustrialBattery);
                coconuts += wp.GetItemCount(ItemId.Coconut);
                if (wp.GetItemCount(ItemId.SurvivalKnife) > 0) hasKnife = true;

                int food = wp.GetItemCount(ItemId.CannedFood);
                if (food > 0)
                {
                    if (wp.PickupId.StartsWith("Landing_")) foodLanding += food;
                    else if (wp.PickupId.StartsWith("Aegis4_Food")) foodPlane += food;
                    else if (wp.PickupId.StartsWith("ScoutCamp_")) foodCamp += food;
                    else if (wp.PickupId.StartsWith("SupplyTruck_")) foodTruck += food;
                }
            }

            if (circuits == 12 && batteries == 4 && coconuts == 12 && hasKnife &&
                foodLanding >= 1 && foodPlane >= 4 && foodCamp >= 3 && foodTruck >= 2)
            {
                Debug.Log($"[PASS] Loot Audit: Circuits={circuits}, Batteries={batteries}, Coconuts={coconuts}, Food(Landing={foodLanding}, Plane={foodPlane}, Camp={foodCamp}, Truck={foodTruck}), Knife=True.");
            }
            else
            {
                Debug.LogError($"[FAIL] Loot Audit failed: Circuits={circuits}, Batteries={batteries}, Coconuts={coconuts}, Knife={hasKnife}, Food=({foodLanding}/{foodPlane}/{foodCamp}/{foodTruck})");
                fails++;
            }

            // 4. Verify 36 Wildlife on NavMesh (20 Rabbits + 16 Birds) & zero MeshColliders
            WildlifeAI[] animals = Object.FindObjectsByType<WildlifeAI>();
            int rabbits = 0, birds = 0, offNav = 0;
            foreach (WildlifeAI w in animals)
            {
                if (w.Species == WildlifeSpecies.JungleRabbit) rabbits++;
                else birds++;
                if (!NavMesh.SamplePosition(w.transform.position, out _, 1.5f, NavMesh.AllAreas)) offNav++;
                if (w.GetComponentInChildren<MeshCollider>(true) != null)
                {
                    Debug.LogError($"[FAIL] Wildlife '{w.name}' contains forbidden MeshCollider!");
                    fails++;
                }
            }
            if (rabbits == 20 && birds == 16 && offNav == 0)
                Debug.Log($"[PASS] Wildlife Audit: {rabbits} Jungle Rabbits + {birds} Tropical Birds ({animals.Length} total), 0 off-NavMesh.");
            else
            {
                Debug.LogError($"[FAIL] Wildlife Audit: rabbits={rabbits}, birds={birds}, offNav={offNav}");
                fails++;
            }

            // 5. Verify zero pink/error shaders across scene
            int badShaders = 0;
            foreach (Renderer r in Object.FindObjectsByType<Renderer>())
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || m.shader.name.Contains("Error")) badShaders++;
                }
            }
            if (badShaders == 0) Debug.Log("[PASS] Zero pink/error shaders across Phase 6.5 scene.");
            else { Debug.LogError($"[FAIL] Found {badShaders} pink/error material(s)!"); fails++; }

            if (fails == 0)
            {
                Debug.Log("[LAST SIGNAL] ALL PHASE 6.5 VERIFICATIONS PASSED.");
                return true;
            }
            return false;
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
