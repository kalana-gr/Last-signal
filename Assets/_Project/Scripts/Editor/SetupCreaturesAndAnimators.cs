using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.Combat;
using LastSignal.Missions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace LastSignal.Editor
{
    /// <summary>
    /// Configures the 4 Tripo3D creatures for Phase 7:
    /// - Wolf_Animated.fbx -> Generic rig + 7 Blender NLA clips -> AC_Wolf.controller -> PF_Enemy_AbnormalWolf
    /// - Bear_Base.fbx     -> Humanoid biped (T-pose enforced, 2.35m) + SharedMixamo -> AC_Bear.controller -> PF_Enemy_MutatedBear
    /// - Werewolf_Base.fbx -> Humanoid biped (T-pose enforced, 2.15m) + SharedMixamo -> AC_Werewolf.controller -> PF_Enemy_Werewolf
    /// - SubjectZero_Base.fbx -> Humanoid biped (T-pose enforced, 2.85m) + SharedMixamo -> AC_SubjectZero.controller -> PF_Enemy_SubjectZero
    /// </summary>
    public static class SetupCreaturesAndAnimators
    {
        public const string CreaturesRoot = "Assets/_Project/Characters/Creatures";
        public const string SharedAnimRoot = CreaturesRoot + "/SharedMixamoAnimations";
        public const string CreatureMatDir = "Assets/_Project/Materials/Creatures";
        public const string CreaturePrefabDir = "Assets/_Project/Prefabs/Creatures";
        public const string PropsPrefabDir = "Assets/_Project/Prefabs/Props";

        public const string WolfFbxPath = CreaturesRoot + "/wolf/Wolf_Animated.fbx";
        public const string BearFbxPath = CreaturesRoot + "/bear/Bear_Base.fbx";
        public const string WerewolfFbxPath = CreaturesRoot + "/warewolf/Werewolf_Base.fbx";
        public const string SubjectZeroFbxPath = CreaturesRoot + "/subjectzero/SubjectZero_Base.fbx";

        public const string WolfControllerPath = CreaturesRoot + "/wolf/AC_Wolf.controller";
        public const string BearControllerPath = CreaturesRoot + "/bear/AC_Bear.controller";
        public const string WerewolfControllerPath = CreaturesRoot + "/warewolf/AC_Werewolf.controller";
        public const string SubjectZeroControllerPath = CreaturesRoot + "/subjectzero/AC_SubjectZero.controller";

        public const string WolfPrefabPath = CreaturePrefabDir + "/PF_Enemy_AbnormalWolf.prefab";
        public const string BearPrefabPath = CreaturePrefabDir + "/PF_Enemy_MutatedBear.prefab";
        public const string WerewolfPrefabPath = CreaturePrefabDir + "/PF_Enemy_Werewolf.prefab";
        public const string SubjectZeroPrefabPath = CreaturePrefabDir + "/PF_Enemy_SubjectZero.prefab";
        public const string DebrisPrefabPath = PropsPrefabDir + "/PF_BossThrownDebris.prefab";

        private struct ClipBinding
        {
            public string Key;
            public string FilePath;
            public bool Loop;
            public float Speed;
            public float ExitTime;
        }

        private class MotionSet
        {
            public AnimationClip Clip;
            public float Speed;
            public float ExitTime;
        }

        public static bool BuildAllCreatures(out GameObject pfWolf, out GameObject pfBear, out GameObject pfWerewolf, out GameObject pfZero, out GameObject pfDebris)
        {
            pfWolf = pfBear = pfWerewolf = pfZero = pfDebris = null;

            EnsureFolder(CreatureMatDir);
            EnsureFolder(CreaturePrefabDir);
            EnsureFolder(PropsPrefabDir);

            // 1. Build URP Lit materials for all 4 creatures
            Material matWolf = BuildCreatureMaterial("Mat_Creature_Wolf", CreaturesRoot + "/wolf/Textures", smoothness: 0.16f);
            Material matBear = BuildCreatureMaterial("Mat_Creature_Bear", CreaturesRoot + "/bear/Textures", smoothness: 0.18f);
            Material matWere = BuildCreatureMaterial("Mat_Creature_Werewolf", CreaturesRoot + "/warewolf/Textures", smoothness: 0.22f);
            Material matZero = BuildCreatureMaterial("Mat_Creature_SubjectZero", CreaturesRoot + "/subjectzero/Textures", smoothness: 0.26f);

            // 2. Build Wolf (Generic Rig + 7 NLA clips)
            if (!SetupGenericWolf(matWolf, out RuntimeAnimatorController wolfAc)) return false;

            // 3. Configure 3 Humanoid Bipeds + T-pose enforcement
            if (!SetupHumanoidBiped(BearFbxPath, "Bear_Base", matBear, targetHeight: 2.35f, out Avatar bearAvatar, out float bearScale)) return false;
            if (!SetupHumanoidBiped(WerewolfFbxPath, "Werewolf_Base", matWere, targetHeight: 2.15f, out Avatar wereAvatar, out float wereScale)) return false;
            if (!SetupHumanoidBiped(SubjectZeroFbxPath, "SubjectZero_Base", matZero, targetHeight: 2.85f, out Avatar zeroAvatar, out float zeroScale)) return false;

            // 4. Configure Shared Mixamo Animations & Build Distinct Controllers for Bear, Werewolf, SubjectZero
            RuntimeAnimatorController bearAc = BuildMixamoController(BearControllerPath, isHumanoid: true, bearSpecs: new[]
            {
                new ClipBinding { Key = "Idle",    FilePath = SharedAnimRoot + "/Creature Pack/mutant breathing idle.fbx", Loop = true,  Speed = 0.85f, ExitTime = 0.90f },
                new ClipBinding { Key = "Walk",    FilePath = SharedAnimRoot + "/Creature Pack/mutant walking.fbx",        Loop = true,  Speed = 0.90f, ExitTime = 0.90f },
                new ClipBinding { Key = "Run",     FilePath = SharedAnimRoot + "/Creature Pack/mutant run.fbx",            Loop = true,  Speed = 0.95f, ExitTime = 0.90f },
                new ClipBinding { Key = "Roar",    FilePath = SharedAnimRoot + "/Creature Pack/mutant roaring.fbx",        Loop = false, Speed = 1.65f, ExitTime = 0.36f },
                new ClipBinding { Key = "Attack1", FilePath = SharedAnimRoot + "/Creature Pack/mutant swiping.fbx",        Loop = false, Speed = 1.55f, ExitTime = 0.56f },
                new ClipBinding { Key = "Attack2", FilePath = SharedAnimRoot + "/Y Bot@Zombie Neck Bite.fbx",              Loop = false, Speed = 1.45f, ExitTime = 0.56f },
                new ClipBinding { Key = "Hit",     FilePath = SharedAnimRoot + "/Creature Pack/mutant flexing muscles.fbx",Loop = false, Speed = 2.00f, ExitTime = 0.18f },
                new ClipBinding { Key = "Death",   FilePath = SharedAnimRoot + "/Creature Pack/mutant dying.fbx",          Loop = false, Speed = 0.95f, ExitTime = 0.95f },
            });

            RuntimeAnimatorController wereAc = BuildMixamoController(WerewolfControllerPath, isHumanoid: true, bearSpecs: new[]
            {
                new ClipBinding { Key = "Idle",    FilePath = SharedAnimRoot + "/Creature Pack/mutant idle.fbx",           Loop = true,  Speed = 1.15f, ExitTime = 0.90f },
                new ClipBinding { Key = "Walk",    FilePath = SharedAnimRoot + "/Scary Zombie Pack/zombie walk.fbx",       Loop = true,  Speed = 1.35f, ExitTime = 0.90f },
                new ClipBinding { Key = "Run",     FilePath = SharedAnimRoot + "/Creature Pack/mutant run.fbx",            Loop = true,  Speed = 1.30f, ExitTime = 0.90f },
                new ClipBinding { Key = "Roar",    FilePath = SharedAnimRoot + "/Scary Zombie Pack/zombie scream.fbx",     Loop = false, Speed = 1.65f, ExitTime = 0.36f },
                new ClipBinding { Key = "Attack1", FilePath = SharedAnimRoot + "/Scary Zombie Pack/zombie attack.fbx",     Loop = false, Speed = 1.60f, ExitTime = 0.54f },
                new ClipBinding { Key = "Attack2", FilePath = SharedAnimRoot + "/Creature Pack/mutant jump attack.fbx",    Loop = false, Speed = 1.50f, ExitTime = 0.56f },
                new ClipBinding { Key = "Hit",     FilePath = SharedAnimRoot + "/Creature Pack/mutant roaring.fbx",        Loop = false, Speed = 2.00f, ExitTime = 0.18f },
                new ClipBinding { Key = "Death",   FilePath = SharedAnimRoot + "/Scary Zombie Pack/zombie death.fbx",      Loop = false, Speed = 1.05f, ExitTime = 0.95f },
            });

            RuntimeAnimatorController zeroAc = BuildMixamoController(SubjectZeroControllerPath, isHumanoid: true, bearSpecs: new[]
            {
                new ClipBinding { Key = "Idle",    FilePath = SharedAnimRoot + "/Scary Zombie Pack/zombie idle.fbx",       Loop = true,  Speed = 0.78f, ExitTime = 0.90f },
                new ClipBinding { Key = "Walk",    FilePath = SharedAnimRoot + "/Scary Zombie Pack/zombie walk.fbx",       Loop = true,  Speed = 0.95f, ExitTime = 0.90f },
                new ClipBinding { Key = "Run",     FilePath = SharedAnimRoot + "/Scary Zombie Pack/zombie run.fbx",        Loop = true,  Speed = 0.85f, ExitTime = 0.90f },
                new ClipBinding { Key = "Roar",    FilePath = SharedAnimRoot + "/Creature Pack/mutant roaring.fbx",        Loop = false, Speed = 1.60f, ExitTime = 0.36f },
                new ClipBinding { Key = "Attack1", FilePath = SharedAnimRoot + "/Creature Pack/mutant punch.fbx",          Loop = false, Speed = 1.25f, ExitTime = 0.65f },
                new ClipBinding { Key = "Attack2", FilePath = SharedAnimRoot + "/Y Bot@Throw In.fbx",                      Loop = false, Speed = 1.40f, ExitTime = 0.58f },
                new ClipBinding { Key = "Attack3", FilePath = SharedAnimRoot + "/Creature Pack/mutant swiping.fbx",        Loop = false, Speed = 1.40f, ExitTime = 0.58f },
                new ClipBinding { Key = "Hit",     FilePath = SharedAnimRoot + "/Creature Pack/mutant flexing muscles.fbx",Loop = false, Speed = 2.00f, ExitTime = 0.18f },
                new ClipBinding { Key = "Death",   FilePath = SharedAnimRoot + "/Scary Zombie Pack/zombie dying.fbx",      Loop = false, Speed = 0.85f, ExitTime = 0.95f },
            });

            // 5. Build Debris Projectile Prefab for Subject Zero
            pfDebris = BuildDebrisProjectilePrefab();

            // 6. Build 4 Enemy Prefabs
            pfWolf = BuildEnemyPrefab(
                "PF_Enemy_AbnormalWolf", WolfPrefabPath, WolfFbxPath, wolfAc, null,
                modelScale: 1.0f, colHeight: 1.05f, colRadius: 0.44f, colCenter: new Vector3(0f, 0.56f, 0f),
                agentRadius: 0.42f, agentHeight: 1.15f,
                archetype: CreatureArchetype.AbnormalWolf, title: "Abnormal Wolf", showBossBar: false,
                hp: 95f, detectRange: 18f, leash: 38f, patrolSpd: 2.2f, chaseSpd: 6.4f, debris: null);

            pfBear = BuildEnemyPrefab(
                "PF_Enemy_MutatedBear", BearPrefabPath, BearFbxPath, bearAc, bearAvatar,
                modelScale: bearScale, colHeight: 2.35f, colRadius: 0.68f, colCenter: new Vector3(0f, 1.18f, 0f),
                agentRadius: 0.65f, agentHeight: 2.35f,
                archetype: CreatureArchetype.MutatedBear, title: "Mutated Bear — The Den", showBossBar: true,
                hp: 320f, detectRange: 20f, leash: 38f, patrolSpd: 1.9f, chaseSpd: 4.8f, debris: null);

            pfWerewolf = BuildEnemyPrefab(
                "PF_Enemy_Werewolf", WerewolfPrefabPath, WerewolfFbxPath, wereAc, wereAvatar,
                modelScale: wereScale, colHeight: 2.15f, colRadius: 0.52f, colCenter: new Vector3(0f, 1.08f, 0f),
                agentRadius: 0.50f, agentHeight: 2.15f,
                archetype: CreatureArchetype.Werewolf, title: "Alpha Werewolf — SS Horizon", showBossBar: true,
                hp: 220f, detectRange: 24f, leash: 45f, patrolSpd: 2.4f, chaseSpd: 5.8f, debris: null);

            pfZero = BuildEnemyPrefab(
                "PF_Enemy_SubjectZero", SubjectZeroPrefabPath, SubjectZeroFbxPath, zeroAc, zeroAvatar,
                modelScale: zeroScale, colHeight: 2.85f, colRadius: 0.64f, colCenter: new Vector3(0f, 1.42f, 0f),
                agentRadius: 0.62f, agentHeight: 2.85f,
                archetype: CreatureArchetype.SubjectZero, title: "Subject Zero — Nuclear Lab", showBossBar: true,
                hp: 560f, detectRange: 22f, leash: 44f, patrolSpd: 1.6f, chaseSpd: 3.1f, debris: pfDebris);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return pfWolf != null && pfBear != null && pfWerewolf != null && pfZero != null;
        }

        // ======================================================================
        // WOLF (GENERIC QUADRUPED RIG + 7 BLENDER NLA CLIPS)
        // ======================================================================
        private static bool SetupGenericWolf(Material matWolf, out RuntimeAnimatorController acOut)
        {
            acOut = null;
            ModelImporter imp = AssetImporter.GetAtPath(WolfFbxPath) as ModelImporter;
            if (imp == null)
            {
                Debug.LogError($"[FAIL] Missing Wolf_Animated.fbx at '{WolfFbxPath}'!");
                return false;
            }

            imp.globalScale = 1.0f;
            imp.useFileScale = true;
            imp.animationType = ModelImporterAnimationType.Generic;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.importAnimation = true;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Mat_Creature_Wolf"), matWolf);
            imp.SaveAndReimport();

            foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(WolfFbxPath))
            {
                if (sub is Material m && !string.IsNullOrEmpty(m.name))
                {
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), matWolf);
                }
            }

            ModelImporterClipAnimation[] clips = imp.clipAnimations;
            if (clips == null || clips.Length == 0) clips = imp.defaultClipAnimations;
            if (clips == null || clips.Length == 0)
            {
                Debug.LogError("[FAIL] Wolf_Animated.fbx imported with 0 animation clips!");
                return false;
            }

            var loopNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Idle", "Walk", "Run" };
            for (int i = 0; i < clips.Length; i++)
            {
                string clean = CleanNlaClipName(clips[i].name);
                clips[i].name = clean;
                bool isLoop = loopNames.Contains(clean);
                clips[i].loopTime = isLoop;
                clips[i].loopPose = isLoop;
                clips[i].cycleOffset = 0f;
            }
            imp.clipAnimations = clips;
            EditorUtility.SetDirty(imp);
            imp.SaveAndReimport();

            var map = new Dictionary<string, MotionSet>(StringComparer.OrdinalIgnoreCase);
            foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(WolfFbxPath))
            {
                if (sub is AnimationClip c && !c.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    string key = CleanNlaClipName(c.name);
                    map[key] = new MotionSet { Clip = c, Speed = 1.0f, ExitTime = 0.86f };
                }
            }

            if (map.ContainsKey("Attack_Bite")) map["Attack1"] = new MotionSet { Clip = map["Attack_Bite"].Clip, Speed = 1.15f, ExitTime = 0.82f };
            if (map.ContainsKey("Jump_Bite"))   map["Attack2"] = new MotionSet { Clip = map["Jump_Bite"].Clip,   Speed = 1.00f, ExitTime = 0.88f };
            if (map.ContainsKey("Hit_React"))   map["Hit"]     = new MotionSet { Clip = map["Hit_React"].Clip,   Speed = 1.25f, ExitTime = 0.65f };

            Debug.Log($"[PASS] Wolf_Animated.fbx Generic Rig imported {map.Count} clip keys (Idle={map.ContainsKey("Idle")}, Walk={map.ContainsKey("Walk")}, Run={map.ContainsKey("Run")}, Attack1={map.ContainsKey("Attack1")}, Attack2={map.ContainsKey("Attack2")}, Hit={map.ContainsKey("Hit")}, Death={map.ContainsKey("Death")}).");
            acOut = BuildCreatureAnimatorController(WolfControllerPath, isHumanoid: false, map);
            return acOut != null && map.Count >= 7;
        }

        private static string CleanNlaClipName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Clip";
            int pipe = raw.LastIndexOf('|');
            return pipe >= 0 && pipe + 1 < raw.Length ? raw.Substring(pipe + 1) : raw;
        }

        // ======================================================================
        // HUMANOID BIPED IMPORT & T-POSE ENFORCEMENT (BEAR, WEREWOLF, SUBJECT ZERO)
        // ======================================================================
        private static bool SetupHumanoidBiped(string fbxPath, string label, Material mat, float targetHeight, out Avatar avatarOut, out float scaleOut)
        {
            avatarOut = null;
            scaleOut = 1.0f;

            ModelImporter imp = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (imp == null)
            {
                Debug.LogError($"[FAIL] Missing biped FBX at '{fbxPath}'!");
                return false;
            }

            imp.globalScale = 1.0f;
            imp.useFileScale = true;
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.importAnimation = false;
            imp.isReadable = true;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            imp.SaveAndReimport();

            foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(fbxPath))
            {
                if (sub is Material m && !string.IsNullOrEmpty(m.name))
                {
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), mat);
                }
            }
            imp.SaveAndReimport();

            SetupChrisCharacter.EnforceTPoseOnModelImporter(imp, fbxPath, label);

            avatarOut = SetupChrisCharacter.LoadAvatarAtPath(fbxPath);
            if (avatarOut == null || !avatarOut.isValid || !avatarOut.isHuman)
            {
                Debug.LogError($"[FAIL] '{label}' Humanoid Avatar invalid! avatar={avatarOut != null}, isValid={avatarOut?.isValid}, isHuman={avatarOut?.isHuman}");
                return false;
            }

            GameObject fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            GameObject temp = Object.Instantiate(fbxPrefab);
            try
            {
                Bounds b = default;
                bool has = false;
                foreach (Renderer r in temp.GetComponentsInChildren<Renderer>(true))
                {
                    if (!has) { b = r.bounds; has = true; }
                    else b.Encapsulate(r.bounds);
                }
                float rawH = has && b.size.y > 0.1f ? b.size.y : 1.0f;
                scaleOut = targetHeight / rawH;
                Debug.Log($"[PASS] {label} Humanoid Avatar valid (rawH={rawH:F3}m -> scale={scaleOut:F4}x for {targetHeight:F2}m).");
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }

            return true;
        }

        // ======================================================================
        // MIXAMO ANIMATION CLIP CONFIGURATION (STRICT BAKE INTO POSE)
        // ======================================================================
        private static RuntimeAnimatorController BuildMixamoController(string controllerPath, bool isHumanoid, ClipBinding[] bearSpecs)
        {
            var dict = new Dictionary<string, MotionSet>(StringComparer.OrdinalIgnoreCase);
            foreach (ClipBinding spec in bearSpecs)
            {
                AnimationClip clip = ConfigureSharedMixamoClip(spec.FilePath, spec.Loop);
                if (clip != null)
                {
                    dict[spec.Key] = new MotionSet { Clip = clip, Speed = spec.Speed, ExitTime = spec.ExitTime };
                }
                else
                {
                    Debug.LogError($"[FAIL] Missing/invalid Mixamo clip at '{spec.FilePath}' for '{controllerPath}'!");
                }
            }
            return BuildCreatureAnimatorController(controllerPath, isHumanoid, dict);
        }

        private static AnimationClip ConfigureSharedMixamoClip(string animPath, bool loop)
        {
            ModelImporter imp = AssetImporter.GetAtPath(animPath) as ModelImporter;
            if (imp == null) return null;

            bool needsReimport =
                imp.animationType != ModelImporterAnimationType.Human ||
                imp.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel ||
                imp.sourceAvatar != null ||
                !imp.importAnimation;

            if (needsReimport)
            {
                imp.globalScale = 1.0f;
                imp.useFileScale = true;
                imp.animationType = ModelImporterAnimationType.Human;
                imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                imp.sourceAvatar = null;
                imp.importAnimation = true;
                imp.materialImportMode = ModelImporterMaterialImportMode.None;
                imp.SaveAndReimport();

                SetupChrisCharacter.EnforceTPoseOnModelImporter(imp, animPath, Path.GetFileNameWithoutExtension(animPath));
            }

            ModelImporterClipAnimation[] clips = imp.clipAnimations;
            if (clips == null || clips.Length == 0) clips = imp.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return null;

            string niceName = Path.GetFileNameWithoutExtension(animPath);
            for (int i = 0; i < clips.Length; i++)
            {
                clips[i].name = i == 0 ? niceName : $"{niceName}_{i}";
                clips[i].loopTime = loop;
                clips[i].loopPose = loop;
                clips[i].cycleOffset = 0f;

                // Enforce strict Bake Into Pose so NavMeshAgent drives movement cleanly with zero root drift
                clips[i].lockRootRotation = true;
                clips[i].keepOriginalOrientation = true;
                clips[i].rotationOffset = 0f;

                clips[i].lockRootHeightY = true;
                clips[i].keepOriginalPositionY = true;
                clips[i].heightFromFeet = true;
                clips[i].heightOffset = 0f;

                clips[i].lockRootPositionXZ = true;
                clips[i].keepOriginalPositionXZ = true;
            }

            imp.clipAnimations = clips;
            imp.resampleCurves = true;
            imp.animationCompression = ModelImporterAnimationCompression.Optimal;
            EditorUtility.SetDirty(imp);
            imp.SaveAndReimport();

            return SetupChrisCharacter.LoadClipAtPath(animPath);
        }

        // ======================================================================
        // ANIMATOR CONTROLLER BUILDER
        // ======================================================================
        private static AnimatorController BuildCreatureAnimatorController(string acPath, bool isHumanoid, Dictionary<string, MotionSet> clips)
        {
            AnimatorController ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(acPath);
            if (ac == null)
            {
                ac = AnimatorController.CreateAnimatorControllerAtPath(acPath);
            }
            else
            {
                for (int i = ac.parameters.Length - 1; i >= 0; i--) ac.RemoveParameter(i);
                for (int i = ac.layers.Length - 1; i >= 1; i--) ac.RemoveLayer(i);
                if (ac.layers.Length == 0) ac.AddLayer("Base Layer");
                AnimatorStateMachine oldSm = ac.layers[0].stateMachine;
                foreach (AnimatorStateTransition t in oldSm.anyStateTransitions) oldSm.RemoveAnyStateTransition(t);
                foreach (ChildAnimatorState cs in oldSm.states) oldSm.RemoveState(cs.state);
                foreach (ChildAnimatorStateMachine csm in oldSm.stateMachines) oldSm.RemoveStateMachine(csm.stateMachine);
                foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(acPath))
                {
                    if (sub != null && sub != ac && sub != oldSm)
                    {
                        Object.DestroyImmediate(sub, allowDestroyingAssets: true);
                    }
                }
            }

            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Roar", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Attack1", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Attack2", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Attack3", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("IsDead", AnimatorControllerParameterType.Bool);

            AnimatorStateMachine sm = ac.layers[0].stateMachine;
            AnimatorState loco = ac.CreateBlendTreeInController("Locomotion", out BlendTree bt, 0);
            loco.iKOnFeet = isHumanoid;
            bt.name = "Locomotion_Blend";
            bt.blendType = BlendTreeType.Simple1D;
            bt.blendParameter = "Speed";
            bt.useAutomaticThresholds = false;

            if (clips.TryGetValue("Idle", out MotionSet mIdle)) bt.AddChild(mIdle.Clip, 0.0f);
            if (clips.TryGetValue("Walk", out MotionSet mWalk)) bt.AddChild(mWalk.Clip, 0.40f);
            if (clips.TryGetValue("Run",  out MotionSet mRun))  bt.AddChild(mRun.Clip,  1.0f);

            ChildMotion[] children = bt.children;
            for (int i = 0; i < children.Length; i++)
            {
                if (Mathf.Approximately(children[i].threshold, 0.0f) && mIdle != null) children[i].timeScale = mIdle.Speed;
                else if (Mathf.Approximately(children[i].threshold, 0.40f) && mWalk != null) children[i].timeScale = mWalk.Speed;
                else if (Mathf.Approximately(children[i].threshold, 1.0f) && mRun != null) children[i].timeScale = mRun.Speed;
            }
            bt.children = children;
            sm.defaultState = loco;

            AddOneShotState(sm, loco, clips, "Roar", "Roar");
            AddOneShotState(sm, loco, clips, "Attack1", "Attack1");
            AddOneShotState(sm, loco, clips, "Attack2", "Attack2");
            AddOneShotState(sm, loco, clips, "Attack3", "Attack3");

            if (clips.TryGetValue("Hit", out MotionSet mHit))
            {
                AnimatorState st = sm.AddState("HitReact");
                st.motion = mHit.Clip;
                st.speed = mHit.Speed;
                var tIn = sm.AddAnyStateTransition(st);
                tIn.AddCondition(AnimatorConditionMode.If, 0f, "Hit");
                tIn.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");
                tIn.hasExitTime = false;
                tIn.duration = 0.08f;
                tIn.canTransitionToSelf = false;

                var tOut = st.AddTransition(loco);
                tOut.hasExitTime = true;
                tOut.exitTime = mHit.ExitTime;
                tOut.duration = 0.12f;
            }

            if (clips.TryGetValue("Death", out MotionSet mDeath))
            {
                AnimatorState st = sm.AddState("Death");
                st.motion = mDeath.Clip;
                st.speed = mDeath.Speed;
                var tDie = sm.AddAnyStateTransition(st);
                tDie.AddCondition(AnimatorConditionMode.If, 0f, "IsDead");
                tDie.hasExitTime = false;
                tDie.duration = 0.12f;
                tDie.canTransitionToSelf = false;

                var tRevive = st.AddTransition(loco);
                tRevive.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");
                tRevive.hasExitTime = false;
                tRevive.duration = 0.10f;
            }

            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PASS] Built '{acPath}' (States={sm.states.Length}, Clips={clips.Count}).");
            return ac;
        }

        private static void AddOneShotState(AnimatorStateMachine sm, AnimatorState loco, Dictionary<string, MotionSet> clips, string triggerName, string key)
        {
            if (!clips.TryGetValue(key, out MotionSet ms) || ms.Clip == null) return;
            AnimatorState st = sm.AddState(triggerName);
            st.motion = ms.Clip;
            st.speed = ms.Speed;

            var tIn = loco.AddTransition(st);
            tIn.AddCondition(AnimatorConditionMode.If, 0f, triggerName);
            tIn.hasExitTime = false;
            tIn.duration = 0.08f;

            var tOut = st.AddTransition(loco);
            tOut.hasExitTime = true;
            tOut.exitTime = ms.ExitTime;
            tOut.duration = 0.14f;

            // Allow Roar or Hit-like intro states to break immediately into Locomotion once moving
            if (triggerName == "Roar")
            {
                var tMoveInterrupt = st.AddTransition(loco);
                tMoveInterrupt.AddCondition(AnimatorConditionMode.Greater, 0.25f, "Speed");
                tMoveInterrupt.hasExitTime = false;
                tMoveInterrupt.duration = 0.14f;
            }
        }

        // ======================================================================
        // CREATURE MATERIALS & PREFAB BUILDERS
        // ======================================================================
        private static Material BuildCreatureMaterial(string matName, string texDir, float smoothness)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            Texture2D albedo = FindTex(texDir, "basecolor");
            Texture2D normal = FindTex(texDir, "normal");

            if (albedo != null) ConfigTex(AssetDatabase.GetAssetPath(albedo), isNormal: false);
            if (normal != null) ConfigTex(AssetDatabase.GetAssetPath(normal), isNormal: true);

            string matPath = $"{CreatureMatDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(lit);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != lit)
            {
                mat.shader = lit;
            }

            if (albedo != null) mat.SetTexture("_BaseMap", albedo);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 1.0f);
                mat.EnableKeyword("_NORMALMAP");
            }
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Metallic", 0.0f);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Texture2D FindTex(string dir, string containsLower)
        {
            if (!AssetDatabase.IsValidFolder(dir)) return null;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { dir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(p).ToLowerInvariant().Contains(containsLower))
                {
                    return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                }
            }
            return null;
        }

        private static void ConfigTex(string path, bool isNormal)
        {
            TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            bool dirty = false;
            TextureImporterType targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != targetType) { ti.textureType = targetType; dirty = true; }
            if (ti.sRGBTexture != !isNormal) { ti.sRGBTexture = !isNormal; dirty = true; }
            if (ti.anisoLevel != 8) { ti.anisoLevel = 8; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }

        private static GameObject BuildDebrisProjectilePrefab()
        {
            string fbxPath = "Assets/_Project/Models/Props/Prop_LabDebrisChunk.fbx";
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            GameObject root = new GameObject("PF_BossThrownDebris");
            if (fbx != null)
            {
                GameObject vis = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
                vis.transform.localPosition = Vector3.zero;
                foreach (Collider c in vis.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            }
            else
            {
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.transform.SetParent(root.transform, false);
                cube.transform.localScale = Vector3.one * 0.42f;
                Object.DestroyImmediate(cube.GetComponent<Collider>());
            }

            GameObject pf = PrefabUtility.SaveAsPrefabAsset(root, DebrisPrefabPath);
            Object.DestroyImmediate(root);
            return pf;
        }

        private static GameObject BuildEnemyPrefab(
            string prefabName,
            string savePath,
            string modelFbxPath,
            RuntimeAnimatorController controller,
            Avatar overrideAvatar,
            float modelScale,
            float colHeight,
            float colRadius,
            Vector3 colCenter,
            float agentRadius,
            float agentHeight,
            CreatureArchetype archetype,
            string title,
            bool showBossBar,
            float hp,
            float detectRange,
            float leash,
            float patrolSpd,
            float chaseSpd,
            GameObject debris)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(modelFbxPath);
            GameObject root = new GameObject(prefabName);

            GameObject model = fbx != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform)
                : GameObject.CreatePrimitive(PrimitiveType.Capsule);
            model.name = "Creature_Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one * modelScale;
            foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

            Animator anim = model.GetComponent<Animator>();
            if (anim == null) anim = model.AddComponent<Animator>();
            if (overrideAvatar != null) anim.avatar = overrideAvatar;
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            CapsuleCollider cap = root.AddComponent<CapsuleCollider>();
            cap.isTrigger = false;
            cap.center = colCenter;
            cap.radius = colRadius;
            cap.height = colHeight;
            if (archetype == CreatureArchetype.AbnormalWolf)
            {
                cap.direction = 2; // Z-axis horizontal capsule along wolf body!
                cap.center = new Vector3(0f, 0.56f, 0f);
                cap.radius = 0.38f;
                cap.height = 1.65f;
            }

            NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
            agent.radius = agentRadius;
            agent.height = agentHeight;
            agent.speed = chaseSpd;
            agent.angularSpeed = 360f;
            agent.acceleration = 12f;
            agent.stoppingDistance = archetype == CreatureArchetype.SubjectZero ? 2.4f : 1.75f;
            agent.baseOffset = 0f;

            HealthComponent hc = root.AddComponent<HealthComponent>();
            hc.Configure(hp);

            CreatureAI ai = root.AddComponent<CreatureAI>();
            ai.Configure(archetype, title, showBossBar, hp, detectRange, leash, patrolSpd, chaseSpd, null, debris);

            GameObject pf = PrefabUtility.SaveAsPrefabAsset(root, savePath);
            Object.DestroyImmediate(root);
            return pf;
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
