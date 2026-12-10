using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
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
        public const string LeftArmMaskPath = ChrisRootDir + "/Mask_LeftArmTorch.mask";
        public const string RightArmMaskPath = ChrisRootDir + "/Mask_RightArmWeapon.mask";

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

            // 2. Configure Chris_Base.fbx as Humanoid (CreateFromThisModel) + Remap material + Enforce T-Pose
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

            foreach (Object sub in AssetDatabase.LoadAllAssetsAtPath(ChrisBaseFbxPath))
            {
                if (sub is Material subMat && !string.IsNullOrEmpty(subMat.name))
                {
                    baseImporter.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), subMat.name), chrisMat);
                }
            }
            baseImporter.SaveAndReimport();

            EnforceTPoseOnModelImporter(baseImporter, ChrisBaseFbxPath, "Chris_Base");

            chrisAvatar = LoadAvatarAtPath(ChrisBaseFbxPath);
            if (chrisAvatar == null || !chrisAvatar.isValid || !chrisAvatar.isHuman)
            {
                Debug.LogError($"[FAIL] Chris_Base.fbx Avatar invalid! avatar={chrisAvatar != null}, isValid={chrisAvatar?.isValid}, isHuman={chrisAvatar?.isHuman}");
                return false;
            }
            Debug.Log($"[PASS] Chris Humanoid Avatar built: name='{chrisAvatar.name}', isValid={chrisAvatar.isValid}, isHuman={chrisAvatar.isHuman}");

            normalizedScale = MeasureAndComputeScaleFor180(ChrisBaseFbxPath);

            // 3. Configure all 13 Mixamo animation FBXs with clean T-Pose rest avatars + Bake Into Pose
            var clipsByName = new Dictionary<string, AnimationClip>();
            foreach (AnimSpec spec in AnimationSpecs)
            {
                string animPath = $"{ChrisAnimsDir}/{spec.FileName}";
                AnimationClip clip = ConfigureHumanoidAnimationClip(animPath, spec);
                if (clip != null)
                {
                    clipsByName[spec.ClipName] = clip;
                }
            }

            // 4. Build AC_Chris.controller (with Foot IK, 0.96 Sprint cadence, and LeftArm_Torch IK layer)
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

        /// <summary>
        /// Aligns the ModelImporter's HumanDescription skeleton rotations to a clean world T-Pose
        /// so neither Tripo3D's 60deg A-pose nor Mixamo's Frame-0 mid-action pose distorts muscle retargeting.
        /// </summary>
        public static void EnforceTPoseOnModelImporter(ModelImporter importer, string fbxPath, string label)
        {
            HumanDescription hd = importer.humanDescription;
            if (hd.human == null || hd.human.Length == 0 || hd.skeleton == null || hd.skeleton.Length == 0)
            {
                return;
            }

            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbxAsset == null) return;

            GameObject temp = Object.Instantiate(fbxAsset);
            temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            temp.transform.localScale = Vector3.one;

            Animator anim = temp.GetComponent<Animator>();
            if (anim != null) anim.enabled = false;

            try
            {
                // Map Transform by name & HumanName -> Transform
                var byName = new Dictionary<string, Transform>(StringComparer.Ordinal);
                foreach (Transform t in temp.GetComponentsInChildren<Transform>(true))
                {
                    if (!byName.ContainsKey(t.name)) byName[t.name] = t;
                }

                // Reset temp bones to imported humanDescription skeleton local rotations first
                foreach (SkeletonBone sb in hd.skeleton)
                {
                    if (byName.TryGetValue(sb.name, out Transform tr))
                    {
                        tr.localRotation = sb.rotation;
                    }
                }

                var hMap = new Dictionary<string, Transform>(StringComparer.Ordinal);
                foreach (HumanBone hb in hd.human)
                {
                    if (byName.TryGetValue(hb.boneName, out Transform tr))
                    {
                        hMap[hb.humanName] = tr;
                    }
                }

                Transform hips = GetBone(hMap, "Hips");
                Transform spine = GetBone(hMap, "Spine");
                Transform chest = GetBone(hMap, "Chest");
                Transform upperChest = GetBone(hMap, "UpperChest");
                Transform neck = GetBone(hMap, "Neck");
                Transform head = GetBone(hMap, "Head");

                Transform lShoulder = GetBone(hMap, "LeftShoulder");
                Transform lUpArm = GetBone(hMap, "LeftUpperArm");
                Transform lLoArm = GetBone(hMap, "LeftLowerArm");
                Transform lHand = GetBone(hMap, "LeftHand");

                Transform rShoulder = GetBone(hMap, "RightShoulder");
                Transform rUpArm = GetBone(hMap, "RightUpperArm");
                Transform rLoArm = GetBone(hMap, "RightLowerArm");
                Transform rHand = GetBone(hMap, "RightHand");

                Transform lUpLeg = GetBone(hMap, "LeftUpperLeg");
                Transform lLoLeg = GetBone(hMap, "LeftLowerLeg");
                Transform lFoot = GetBone(hMap, "LeftFoot");
                Transform lToes = GetBone(hMap, "LeftToes");

                Transform rUpLeg = GetBone(hMap, "RightUpperLeg");
                Transform rLoLeg = GetBone(hMap, "RightLowerLeg");
                Transform rFoot = GetBone(hMap, "RightFoot");
                Transform rToes = GetBone(hMap, "RightToes");

                // 1. Level Hips facing +Z (LeftUpLeg - RightUpLeg along Vector3.left) and upright
                if (hips != null && lUpLeg != null && rUpLeg != null)
                {
                    Vector3 hipLat = lUpLeg.position - rUpLeg.position;
                    hipLat.y = 0f;
                    if (hipLat.sqrMagnitude > 1e-6f)
                    {
                        hips.rotation = Quaternion.FromToRotation(hipLat.normalized, Vector3.left) * hips.rotation;
                    }
                    Transform spineTop = upperChest ?? chest ?? spine;
                    if (spineTop != null)
                    {
                        Vector3 spineDir = spineTop.position - hips.position;
                        if (spineDir.sqrMagnitude > 1e-6f)
                        {
                            hips.rotation = Quaternion.FromToRotation(spineDir.normalized, Vector3.up) * hips.rotation;
                        }
                    }
                }

                // 2. Straighten Spine -> Chest -> UpperChest vertically along +Y and square shoulders
                Transform[] torsoChain = { spine, chest, upperChest, neck };
                for (int i = 0; i < torsoChain.Length; i++)
                {
                    Transform cur = torsoChain[i];
                    if (cur == null) continue;
                    Transform next = null;
                    for (int j = i + 1; j < torsoChain.Length; j++)
                    {
                        if (torsoChain[j] != null) { next = torsoChain[j]; break; }
                    }
                    if (next == null) next = head;
                    if (next != null)
                    {
                        Vector3 seg = next.position - cur.position;
                        if (seg.sqrMagnitude > 1e-6f)
                        {
                            cur.rotation = Quaternion.FromToRotation(seg.normalized, Vector3.up) * cur.rotation;
                        }
                    }
                }

                Transform torsoYawBone = upperChest ?? chest ?? spine;
                if (torsoYawBone != null && lUpArm != null && rUpArm != null)
                {
                    Vector3 shLat = lUpArm.position - rUpArm.position;
                    shLat.y = 0f;
                    if (shLat.sqrMagnitude > 1e-6f)
                    {
                        torsoYawBone.rotation = Quaternion.FromToRotation(shLat.normalized, Vector3.left) * torsoYawBone.rotation;
                    }
                }

                // 3. Level Left & Right Shoulders + straighten Arms strictly along Vector3.left / Vector3.right
                AlignBoneToWorldDir(lShoulder, lUpArm, Vector3.left);
                AlignBoneToWorldDir(lUpArm, lLoArm, Vector3.left);
                AlignBoneToWorldDir(lLoArm, lHand, Vector3.left);

                AlignBoneToWorldDir(rShoulder, rUpArm, Vector3.right);
                AlignBoneToWorldDir(rUpArm, rLoArm, Vector3.right);
                AlignBoneToWorldDir(rLoArm, rHand, Vector3.right);

                // Orient hands flat along T-pose outward axes using middle finger proximal if available
                Transform lMid = GetBone(hMap, "Left Middle Proximal");
                Transform rMid = GetBone(hMap, "Right Middle Proximal");
                AlignBoneToWorldDir(lHand, lMid, Vector3.left);
                AlignBoneToWorldDir(rHand, rMid, Vector3.right);

                // 4. Straighten Legs strictly along Vector3.down & remove knee twist via Foot->Toes forward vector
                AlignLegChain(lUpLeg, lLoLeg, lFoot, lToes);
                AlignLegChain(rUpLeg, rLoLeg, rFoot, rToes);

                // 5. Write modified localRotations back into SkeletonBone[]
                SkeletonBone[] skel = hd.skeleton;
                for (int i = 0; i < skel.Length; i++)
                {
                    if (skel[i].name == temp.name || skel[i].name == fbxAsset.name) continue;
                    if (byName.TryGetValue(skel[i].name, out Transform tr))
                    {
                        SkeletonBone sb = skel[i];
                        sb.rotation = tr.localRotation;
                        skel[i] = sb;
                    }
                }
                hd.skeleton = skel;
                importer.humanDescription = hd;
                EditorUtility.SetDirty(importer);
                importer.SaveAndReimport();

                float lArmErr = lUpArm && lLoArm ? Vector3.Angle(lLoArm.position - lUpArm.position, Vector3.left) : 0f;
                float rArmErr = rUpArm && rLoArm ? Vector3.Angle(rLoArm.position - rUpArm.position, Vector3.right) : 0f;
                float lLegErr = lUpLeg && lLoLeg ? Vector3.Angle(lLoLeg.position - lUpLeg.position, Vector3.down) : 0f;
                float rLegErr = rUpLeg && rLoLeg ? Vector3.Angle(rLoLeg.position - rUpLeg.position, Vector3.down) : 0f;
                Debug.Log($"[T-POSE] {label,-28} aligned (LArmErr={lArmErr:F1}deg, RArmErr={rArmErr:F1}deg, LLegErr={lLegErr:F1}deg, RLegErr={rLegErr:F1}deg).");
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
        }

        private static Transform GetBone(Dictionary<string, Transform> map, string humanName)
        {
            return map.TryGetValue(humanName, out Transform tr) ? tr : null;
        }

        private static void AlignBoneToWorldDir(Transform bone, Transform child, Vector3 targetWorldDir)
        {
            if (bone == null || child == null) return;
            Vector3 cur = child.position - bone.position;
            if (cur.sqrMagnitude < 1e-6f) return;
            bone.rotation = Quaternion.FromToRotation(cur.normalized, targetWorldDir.normalized) * bone.rotation;
        }

        private static void AlignLegChain(Transform upLeg, Transform loLeg, Transform foot, Transform toes)
        {
            AlignBoneToWorldDir(upLeg, loLeg, Vector3.down);
            AlignBoneToWorldDir(loLeg, foot, Vector3.down);

            // Twist UpperLeg around Vector3.up so foot & knee point clean forward (+Z)
            if (upLeg != null && foot != null && toes != null)
            {
                Vector3 footFwdXZ = toes.position - foot.position;
                footFwdXZ.y = 0f;
                if (footFwdXZ.sqrMagnitude > 1e-6f)
                {
                    upLeg.rotation = Quaternion.FromToRotation(footFwdXZ.normalized, Vector3.forward) * upLeg.rotation;
                }
            }

            // Re-enforce vertical leg segments after yaw twist and gently align foot forward
            AlignBoneToWorldDir(upLeg, loLeg, Vector3.down);
            AlignBoneToWorldDir(loLeg, foot, Vector3.down);
            if (foot != null && toes != null)
            {
                AlignBoneToWorldDir(foot, toes, new Vector3(0f, -0.32f, 0.947f).normalized);
            }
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
            mat.SetFloat("_Smoothness", 0.22f);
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

        private static AnimationClip ConfigureHumanoidAnimationClip(string animPath, AnimSpec spec)
        {
            ModelImporter importer = AssetImporter.GetAtPath(animPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogError($"[FAIL] Missing animation FBX at '{animPath}'");
                return null;
            }

            if (importer.animationType != ModelImporterAnimationType.Human ||
                importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel ||
                importer.sourceAvatar != null ||
                !importer.importAnimation)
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

            // Enforce clean T-Pose on the animation Avatar so Frame 0 does not distort muscle retargeting
            EnforceTPoseOnModelImporter(importer, animPath, spec.ClipName);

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

            Debug.Log($"[CLIP] {spec.FileName,-42} -> '{outClip.name}' (len={outClip.length:F2}s, fps={outClip.frameRate:F1}, loop={outClip.isLooping}, human={outClip.humanMotion})");
            return outClip;
        }

        private static AvatarMask GetOrCreateLeftArmMask()
        {
            AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(LeftArmMaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, LeftArmMaskPath);
            }

            int partCount = (int)AvatarMaskBodyPart.LastBodyPart;
            for (int i = 0; i < partCount; i++)
            {
                AvatarMaskBodyPart part = (AvatarMaskBodyPart)i;
                bool enable = part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.LeftFingers;
                mask.SetHumanoidBodyPartActive(part, enable);
            }
            EditorUtility.SetDirty(mask);
            AssetDatabase.SaveAssets();
            return mask;
        }

        private static AvatarMask GetOrCreateRightArmMask()
        {
            AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(RightArmMaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, RightArmMaskPath);
            }

            int partCount = (int)AvatarMaskBodyPart.LastBodyPart;
            for (int i = 0; i < partCount; i++)
            {
                AvatarMaskBodyPart part = (AvatarMaskBodyPart)i;
                bool enable = part == AvatarMaskBodyPart.RightArm || part == AvatarMaskBodyPart.RightFingers;
                mask.SetHumanoidBodyPartActive(part, enable);
            }
            EditorUtility.SetDirty(mask);
            AssetDatabase.SaveAssets();
            return mask;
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
            ac.AddParameter("IsTorchOn", AnimatorControllerParameterType.Bool);

            // Configure Base Layer iKPass = true
            AnimatorControllerLayer[] baseLayers = ac.layers;
            baseLayers[0].iKPass = true;
            ac.layers = baseLayers;

            AnimatorStateMachine sm = ac.layers[0].stateMachine;

            // 1. Locomotion 1D Blend Tree (0 = Idle, 0.5 = Walking, 1.0 = Running @ 0.96 cadence + Foot IK)
            AnimatorState locoState = ac.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
            locoState.iKOnFeet = true;
            locoTree.name = "Locomotion_Blend";
            locoTree.blendType = BlendTreeType.Simple1D;
            locoTree.blendParameter = "Speed";
            locoTree.useAutomaticThresholds = false;

            if (clips.TryGetValue("Idle", out AnimationClip idleClip)) locoTree.AddChild(idleClip, 0.0f);
            if (clips.TryGetValue("Walking", out AnimationClip walkClip)) locoTree.AddChild(walkClip, 0.5f);
            if (clips.TryGetValue("Running", out AnimationClip runClip)) locoTree.AddChild(runClip, 1.0f);

            ChildMotion[] children = locoTree.children;
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].motion != null && children[i].motion.name == "Running")
                {
                    children[i].timeScale = 0.96f;
                }
                Debug.Log($"[BLENDTREE] Child[{i}] clip='{children[i].motion?.name}' threshold={children[i].threshold:F2} timeScale={children[i].timeScale:F2}");
            }
            locoTree.children = children;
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

            // 6. Snappy Hunting & Combat Triggers (Knife Slash mirrored onto Right Arm!)
            AddOneShotCombatState(sm, locoState, clips, "AttackMelee",   "AttackMelee",   exitTime: 0.58f, speed: 1.65f, mirror: true);
            AddOneShotCombatState(sm, locoState, clips, "AttackUnarmed", "AttackUnarmed", exitTime: 0.55f, speed: 1.50f, mirror: false);
            AddOneShotCombatState(sm, locoState, clips, "FireRifle",     "FireRifle",     exitTime: 0.72f, speed: 1.35f, mirror: false);

            // 7. Layer 1: Upper-Body Left-Arm Flashlight Hold IK Layer + Layer 2: Right-Arm Firearm IK Layer
            AvatarMask leftMask = GetOrCreateLeftArmMask();
            AvatarMask rightMask = GetOrCreateRightArmMask();
            ac.AddLayer("LeftArm_Torch");
            ac.AddLayer("RightArm_Weapon");
            AnimatorControllerLayer[] allLayers = ac.layers;

            allLayers[1].avatarMask = leftMask;
            allLayers[1].defaultWeight = 1.0f;
            allLayers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            allLayers[1].iKPass = true;
            AnimatorState torchOverlayState = allLayers[1].stateMachine.AddState("LeftArm_IK_Holder");
            torchOverlayState.motion = null;
            allLayers[1].stateMachine.defaultState = torchOverlayState;

            allLayers[2].avatarMask = rightMask;
            allLayers[2].defaultWeight = 1.0f;
            allLayers[2].blendingMode = AnimatorLayerBlendingMode.Override;
            allLayers[2].iKPass = true;
            AnimatorState weaponOverlayState = allLayers[2].stateMachine.AddState("RightArm_IK_Holder");
            weaponOverlayState.motion = null;
            allLayers[2].stateMachine.defaultState = weaponOverlayState;

            ac.layers = allLayers;

            EditorUtility.SetDirty(ac);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PASS] Built AnimatorController '{ChrisControllerPath}' (Layers={ac.layers.Length}, FootIK={locoState.iKOnFeet}, TorchLayerIK={ac.layers[1].iKPass}, WeaponLayerIK={ac.layers[2].iKPass}).");
            return ac;
        }

        private static void AddOneShotCombatState(
            AnimatorStateMachine sm,
            AnimatorState locoState,
            Dictionary<string, AnimationClip> clips,
            string stateAndParamName,
            string clipKey,
            float exitTime,
            float speed,
            bool mirror = false)
        {
            if (!clips.TryGetValue(clipKey, out AnimationClip clip)) return;
            AnimatorState state = sm.AddState(stateAndParamName);
            state.motion = clip;
            state.speed = speed;
            state.mirror = mirror;

            var tIn = locoState.AddTransition(state);
            tIn.AddCondition(AnimatorConditionMode.If, 0f, stateAndParamName);
            tIn.hasExitTime = false;
            tIn.duration = 0.08f;

            var tOut = state.AddTransition(locoState);
            tOut.hasExitTime = true;
            tOut.exitTime = exitTime;
            tOut.duration = 0.12f;
        }

        public static Avatar LoadAvatarAtPath(string assetPath)
        {
            foreach (Object obj in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                if (obj is Avatar av) return av;
            }
            return null;
        }

        public static AnimationClip LoadClipAtPath(string assetPath)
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
