using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LastSignal.Editor
{
    public static class SetupChrisCharacter
    {
        public const string ChrisRootDir = "Assets/_Project/Characters/Chris";
        public const string ChrisBaseFbxPath = ChrisRootDir + "/Chris_Base.fbx";
        public const string ChrisAnimsDir = ChrisRootDir + "/Animations";
        public const string ChrisMaterialsDir = ChrisRootDir + "/Materials";
        public const string ChrisTexturesDir = ChrisRootDir + "/Textures";
        public const string ChrisControllerPath = ChrisRootDir + "/AC_Chris.controller";

        private struct AnimSpec
        {
            public string FileName;
            public string ClipName;
            public bool Loop;
        }

        private static readonly AnimSpec[] AnimationSpecs =
        {
            new AnimSpec { FileName = "Y Bot@Idle.fbx",                          ClipName = "Idle",            Loop = true  },
            new AnimSpec { FileName = "Y Bot@Walking.fbx",                       ClipName = "Walking",         Loop = true  },
            new AnimSpec { FileName = "Y Bot@Running.fbx",                       ClipName = "Running",         Loop = true  },
            new AnimSpec { FileName = "Y Bot@Jumping Down.fbx",                  ClipName = "JumpingDown",     Loop = false },
            new AnimSpec { FileName = "Y Bot@Finding.fbx",                       ClipName = "Finding",         Loop = false },
            new AnimSpec { FileName = "Y Bot@Reaction.fbx",                      ClipName = "Reaction",        Loop = false },
            new AnimSpec { FileName = "Y Bot@Dying.fbx",                         ClipName = "Dying",           Loop = false },
            new AnimSpec { FileName = "Y Bot@Standing Torch Melee Attack 04.fbx",ClipName = "AttackMelee",     Loop = false },
            new AnimSpec { FileName = "Y Bot@Fist Fight B.fbx",                  ClipName = "AttackUnarmed",   Loop = false },
            new AnimSpec { FileName = "Y Bot@Firing Rifle.fbx",                  ClipName = "FireRifle",       Loop = false },
            new AnimSpec { FileName = "Y Bot@Start Walking.fbx",                 ClipName = "StartWalking",    Loop = false },
            new AnimSpec { FileName = "Y Bot@Walking Left Turn.fbx",             ClipName = "WalkingLeftTurn", Loop = false },
            new AnimSpec { FileName = "Y Bot@Walking Turn 180.fbx",              ClipName = "WalkingTurn180",  Loop = false },
        };

        [MenuItem("LAST SIGNAL/Setup Chris Rig & Animator")]
        public static void SetupRigAndAnimatorMenu()
        {
            SetupRigAndAnimator();
        }

        public static bool SetupRigAndAnimator(out Avatar chrisAvatar, out RuntimeAnimatorController controller, out float normalizedScale)
        {
            chrisAvatar = null;
            controller = null;
            normalizedScale = 1.0f;

            EnsureFolder(ChrisMaterialsDir);
            EnsureFolder(ChrisTexturesDir);
            EnsureFolder(ChrisAnimsDir);

            // 1. Build matte URP Lit material preserving extracted Albedo & Normal textures
            Material chrisMat = BuildChrisMaterial();

            // 2. Configure Chris_Base.fbx as Humanoid (CreateFromThisModel) + Remap material
            ModelImporter baseImporter = AssetImporter.GetAtPath(ChrisBaseFbxPath) as ModelImporter;
            if (baseImporter == null)
            {
                Debug.LogError($"[LAST SIGNAL] Missing base character FBX at '{ChrisBaseFbxPath}'!");
                return false;
            }

            baseImporter.globalScale = 1.0f;
            baseImporter.useFileScale = true;
            baseImporter.animationType = ModelImporterAnimationType.Human;
            baseImporter.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            baseImporter.importAnimation = false;
            baseImporter.isReadable = true;
            baseImporter.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            baseImporter.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "tripo_mat_cada9b21"), chrisMat);

            // Also remap any embedded material names already present on sub-assets
            foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(ChrisBaseFbxPath))
            {
                if (sub is Material subMat && !string.IsNullOrEmpty(subMat.name))
                {
                    baseImporter.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), subMat.name), chrisMat);
                }
            }
            baseImporter.SaveAndReimport();

            // Measure raw standing height & verify Humanoid Avatar
            chrisAvatar = LoadAvatarAtPath(ChrisBaseFbxPath);
            if (chrisAvatar == null || !chrisAvatar.isValid || !chrisAvatar.isHuman)
            {
                Debug.LogError($"[FAIL] Chris_Base.fbx Avatar invalid! avatar={chrisAvatar != null}, isValid={chrisAvatar?.isValid}, isHuman={chrisAvatar?.isHuman}");
                return false;
            }
            Debug.Log($"[PASS] Chris Humanoid Avatar built: name='{chrisAvatar.name}', isValid={chrisAvatar.isValid}, isHuman={chrisAvatar.isHuman}");

            normalizedScale = MeasureAndComputeScaleFor180(ChrisBaseFbxPath);

            // 3. Configure all 13 Mixamo animation FBXs -> Humanoid (CopyFromOther -> chrisAvatar) + Bake Into Pose
            var clipsByName = new Dictionary<string, AnimationClip>();
            foreach (AnimSpec spec in AnimationSpecs)
            {
                string animPath = $"{ChrisAnimsDir}/{spec.FileName}";
                AnimationClip clip = ConfigureHumanoidAnimationClip(animPath, spec, chrisAvatar);
                if (clip != null)
                {
                    clipsByName[spec.ClipName] = clip;
                }
            }

            // 4. Build AC_Chris.controller
            AnimatorController ac = BuildAnimatorController(clipsByName);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            chrisAvatar = LoadAvatarAtPath(ChrisBaseFbxPath);
            controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ChrisControllerPath);
            return chrisAvatar != null && chrisAvatar.isValid && chrisAvatar.isHuman && controller != null;
        }

        private static bool SetupRigAndAnimator()
        {
            return SetupRigAndAnimator(out _, out _, out _);
        }

        private static Material BuildChrisMaterial()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Texture2D albedo = FindTextureByPrefix(ChrisTexturesDir, "Chris_Albedo");
            Texture2D normal = FindTextureByPrefix(ChrisTexturesDir, "Chris_Normal");

            if (albedo != null) ConfigureTexture(AssetDatabase.GetAssetPath(albedo), isNormal: false);
            if (normal != null) ConfigureTexture(AssetDatabase.GetAssetPath(normal), isNormal: true);

            string matPath = $"{ChrisMaterialsDir}/Mat_Chris_Mercer.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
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
            mat.SetFloat("_Smoothness", 0.22f); // Natural matte skin & clothing
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static float MeasureAndComputeScaleFor180(string fbxPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            GameObject temp = Object.Instantiate(prefab);
            try
            {
                Bounds combined = default;
                bool hasBounds = false;
                foreach (Renderer r in temp.GetComponentsInChildren<Renderer>(true))
                {
                    if (!hasBounds)
                    {
                        combined = r.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(r.bounds);
                    }
                }
                float rawHeight = hasBounds && combined.size.y > 0.1f ? combined.size.y : 1.0f;
                float scale = 1.80f / rawHeight;
                Debug.Log($"[LAST SIGNAL] Chris raw standing height = {rawHeight:F3}m -> uniform scale = {scale:F4}x for exact 1.80m.");
                return scale;
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
        }

        private static AnimationClip ConfigureHumanoidAnimationClip(string animPath, AnimSpec spec, Avatar sourceAvatar)
        {
            ModelImporter importer = AssetImporter.GetAtPath(animPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError($"[FAIL] Missing animation FBX at '{animPath}'");
                return null;
            }

            // Use CreateFromThisModel because Mixamo Y Bot FBXs have mixamorig:Hips at root whereas Chris_Base wraps it under Armature;
            // Unity's Humanoid muscle-space retargeting maps Human clips onto Chris_BaseAvatar automatically.
            bool needsRigImport = importer.animationType != ModelImporterAnimationType.Human
                               || importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel
                               || importer.sourceAvatar != null
                               || !importer.importAnimation;

            if (needsRigImport)
            {
                importer.globalScale = 1.0f;
                importer.useFileScale = true;
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.sourceAvatar = null;
                importer.importAnimation = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.SaveAndReimport();
            }

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
            {
                clips = importer.defaultClipAnimations;
            }
            if (clips == null || clips.Length == 0)
            {
                Debug.LogError($"[FAIL] No animation take found inside '{animPath}'!");
                return null;
            }

            for (int i = 0; i < clips.Length; i++)
            {
                clips[i].name = i == 0 ? spec.ClipName : $"{spec.ClipName}_{i}";
                clips[i].loopTime = spec.Loop;
                clips[i].loopPose = spec.Loop;
                clips[i].cycleOffset = 0f;

                // Bake Into Pose (Root Transform Rotation, Height Y, Position XZ)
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

            importer.clipAnimations = clips;
            importer.resampleCurves = true;
            importer.animationCompression = ModelImporterAnimationCompression.Optimal;
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            AnimationClip outClip = LoadClipAtPath(animPath);
            if (outClip == null)
            {
                Debug.LogError($"[FAIL] Failed to load retargeted AnimationClip from '{animPath}'!");
                return null;
            }

            Debug.Log($"[CLIP] {spec.FileName,-42} -> '{outClip.name}' (len={outClip.length:F2}s, loop={outClip.isLooping}, human={outClip.humanMotion})");
            return outClip;
        }

        private static AnimatorController BuildAnimatorController(Dictionary<string, AnimationClip> clips)
        {
            AnimatorController ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ChrisControllerPath);
            if (ac == null)
            {
                ac = AnimatorController.CreateAnimatorControllerAtPath(ChrisControllerPath);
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

                foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(ChrisControllerPath))
                {
                    if (sub != null && sub != ac && sub != oldSm)
                    {
                        Object.DestroyImmediate(sub, allowDestroyingAssets: true);
                    }
                }
            }

            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter(new AnimatorControllerParameter { name = "IsGrounded", type = AnimatorControllerParameterType.Bool, defaultBool = true });
            ac.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Interact", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("IsDead", AnimatorControllerParameterType.Bool);
            ac.AddParameter("AttackMelee", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("AttackUnarmed", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("FireRifle", AnimatorControllerParameterType.Trigger);

            AnimatorStateMachine sm = ac.layers[0].stateMachine;

            // 1. Locomotion 1D Blend Tree (0 = Idle, 0.5 = Walking, 1.0 = Running)
            AnimatorState locoState = ac.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
            locoTree.name = "Locomotion_Blend";
            locoTree.blendType = BlendTreeType.Simple1D;
            locoTree.blendParameter = "Speed";
            locoTree.useAutomaticThresholds = false;

            if (clips.TryGetValue("Idle", out AnimationClip idleClip)) locoTree.AddChild(idleClip, 0.0f);
            if (clips.TryGetValue("Walking", out AnimationClip walkClip)) locoTree.AddChild(walkClip, 0.5f);
            if (clips.TryGetValue("Running", out AnimationClip runClip)) locoTree.AddChild(runClip, 1.0f);
            sm.defaultState = locoState;

            // 2. Airborne / Jump (JumpingDown)
            if (clips.TryGetValue("JumpingDown", out AnimationClip jumpClip))
            {
                AnimatorState jumpState = sm.AddState("JumpAirborne");
                jumpState.motion = jumpClip;

                var tJump = locoState.AddTransition(jumpState);
                tJump.AddCondition(AnimatorConditionMode.If, 0f, "Jump");
                tJump.hasExitTime = false;
                tJump.duration = 0.12f;

                var tFall = locoState.AddTransition(jumpState);
                tFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
                tFall.hasExitTime = false;
                tFall.duration = 0.12f;

                var tLand = jumpState.AddTransition(locoState);
                tLand.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
                tLand.hasExitTime = false;
                tLand.duration = 0.12f;
            }

            // 3. Interact (Finding) - movement cancels immediately (Speed > 0.1)
            if (clips.TryGetValue("Finding", out AnimationClip findClip))
            {
                AnimatorState interactState = sm.AddState("Interact");
                interactState.motion = findClip;

                var tEnter = locoState.AddTransition(interactState);
                tEnter.AddCondition(AnimatorConditionMode.If, 0f, "Interact");
                tEnter.hasExitTime = false;
                tEnter.duration = 0.12f;

                var tCancelMove = interactState.AddTransition(locoState);
                tCancelMove.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
                tCancelMove.hasExitTime = false;
                tCancelMove.duration = 0.12f;

                var tDone = interactState.AddTransition(locoState);
                tDone.hasExitTime = true;
                tDone.exitTime = 0.90f;
                tDone.duration = 0.12f;
            }

            // 4. Damage Reaction (Hit trigger while alive)
            if (clips.TryGetValue("Reaction", out AnimationClip hitClip))
            {
                AnimatorState hitState = sm.AddState("HitReaction");
                hitState.motion = hitClip;

                var tHit = sm.AddAnyStateTransition(hitState);
                tHit.AddCondition(AnimatorConditionMode.If, 0f, "Hit");
                tHit.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");
                tHit.hasExitTime = false;
                tHit.duration = 0.08f;
                tHit.canTransitionToSelf = false;

                var tRecover = hitState.AddTransition(locoState);
                tRecover.hasExitTime = true;
                tRecover.exitTime = 0.85f;
                tRecover.duration = 0.12f;
            }

            // 5. Death (IsDead bool) + Respawn exit
            if (clips.TryGetValue("Dying", out AnimationClip dieClip))
            {
                AnimatorState dieState = sm.AddState("Death");
                dieState.motion = dieClip;

                var tDie = sm.AddAnyStateTransition(dieState);
                tDie.AddCondition(AnimatorConditionMode.If, 0f, "IsDead");
                tDie.hasExitTime = false;
                tDie.duration = 0.12f;
                tDie.canTransitionToSelf = false;

                var tRespawn = dieState.AddTransition(locoState);
                tRespawn.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");
                tRespawn.hasExitTime = false;
                tRespawn.duration = 0.12f;
            }

            // 6. Phase 6/7 Combat Triggers (pre-wired)
            AddOneShotCombatState(sm, locoState, clips, "AttackMelee", "AttackMelee", 0.88f);
            AddOneShotCombatState(sm, locoState, clips, "AttackUnarmed", "AttackUnarmed", 0.88f);
            AddOneShotCombatState(sm, locoState, clips, "FireRifle", "FireRifle", 0.85f);

            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PASS] Built AnimatorController '{ChrisControllerPath}' with {sm.states.Length} states.");
            return ac;
        }

        private static void AddOneShotCombatState(
            AnimatorStateMachine sm,
            AnimatorState locoState,
            Dictionary<string, AnimationClip> clips,
            string stateAndParamName,
            string clipKey,
            float exitTime)
        {
            if (!clips.TryGetValue(clipKey, out AnimationClip clip)) return;
            AnimatorState state = sm.AddState(stateAndParamName);
            state.motion = clip;

            var tIn = locoState.AddTransition(state);
            tIn.AddCondition(AnimatorConditionMode.If, 0f, stateAndParamName);
            tIn.hasExitTime = false;
            tIn.duration = 0.12f;

            var tOut = state.AddTransition(locoState);
            tOut.hasExitTime = true;
            tOut.exitTime = exitTime;
            tOut.duration = 0.12f;
        }

        private static Avatar LoadAvatarAtPath(string assetPath)
        {
            foreach (Object obj in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                if (obj is Avatar av) return av;
            }
            return null;
        }

        private static AnimationClip LoadClipAtPath(string assetPath)
        {
            foreach (Object obj in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    return clip;
                }
            }
            return null;
        }

        private static Texture2D FindTextureByPrefix(string dir, string prefix)
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { dir });
            foreach (string g in guids)
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                if (Path.GetFileNameWithoutExtension(p).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                }
            }
            return null;
        }

        private static void ConfigureTexture(string path, bool isNormal)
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
