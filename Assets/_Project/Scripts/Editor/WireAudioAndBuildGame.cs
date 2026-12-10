using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.Audio;
using LastSignal.Combat;
using LastSignal.Interaction;
using LastSignal.Inventory;
using LastSignal.Missions;
using LastSignal.Player;
using LastSignal.UI;
using LastSignal.Wildlife;
using LastSignal.World;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LastSignal.Editor
{
    public static class WireAudioAndBuildGame
    {
        private const string MainMenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";
        private const string KoraAtollScenePath = "Assets/_Project/Scenes/KoraAtoll.unity";
        private const string AudioDir = "Assets/_Project/Audio";
        private const string AmbienceDir = AudioDir + "/Ambience";
        private const string SfxDir = AudioDir + "/SFX";
        private const string AudioPrefabDir = "Assets/_Project/Prefabs/Audio";
        private const string AudioManagerPrefabPath = AudioPrefabDir + "/PF_AudioManager.prefab";
        private const string MapSpritePath = "Assets/_Project/Textures/UI/UI_KoraAtoll_Map.png";
        private const string WhiteSpritePath = "Assets/_Project/Textures/UI/UI_WhitePixel.png";
        private const string BuildOutputDir = "Builds/LAST_SIGNAL_Win64";
        private const string BuildExePath = BuildOutputDir + "/LAST SIGNAL.exe";

        private static readonly string[] ExpectedAmbienceFiles =
        {
            "AMB_OceanSurf.wav",
            "AMB_JungleDay.wav",
            "AMB_CaveDrone.wav",
            "AMB_LabRadiationGeiger.wav"
        };

        private static readonly string[] ExpectedSfxFiles =
        {
            "SFX_Footstep_Dirt.wav",
            "SFX_Footstep_Metal.wav",
            "SFX_Footstep_Sand.wav",
            "SFX_KnifeSlash.wav",
            "SFX_StoneThrow.wav",
            "SFX_PistolShot.wav",
            "SFX_RifleShot.wav",
            "SFX_EmptyClick.wav",
            "SFX_Hitmarker.wav",
            "SFX_PlayerHurt.wav",
            "SFX_FlashlightClick.wav",
            "SFX_EatFood.wav",
            "SFX_PickupItem.wav",
            "SFX_DiscoveryChime.wav",
            "SFX_KeypadBeep.wav",
            "SFX_KeypadGranted.wav",
            "SFX_KeypadDenied.wav",
            "SFX_DoorHeavySlide.wav",
            "SFX_DoorMetalCreak.wav",
            "SFX_VentPurgeAir.wav",
            "SFX_TowerPowerUp.wav",
            "SFX_SOSBroadcastMorse.wav",
            "SFX_WolfGrowl.wav",
            "SFX_WolfBite.wav",
            "SFX_BearRoar.wav",
            "SFX_WerewolfHowl.wav",
            "SFX_SubjectZeroRoar.wav",
            "SFX_DebrisImpact.wav",
            "SFX_CreatureDeath.wav"
        };

        [MenuItem("LAST SIGNAL/Wire Audio, Main Menu & Prologue")]
        public static void WireAll()
        {
            // Save currently open scene first if KoraAtoll
            var startScene = EditorSceneManager.GetActiveScene();
            if (startScene.IsValid() && !string.IsNullOrEmpty(startScene.path))
            {
                EditorSceneManager.SaveScene(startScene);
            }

            // 1. Configure all 33 AudioImporters (Streaming on Ambience, DecompressOnLoad on SFX)
            ConfigureAudioImporters();

            // 2. Build/Update PF_AudioManager prefab with all 33 AudioClips wired
            GameObject audioPrefab = BuildAudioManagerPrefab();
            if (audioPrefab == null)
            {
                Debug.LogError("[LAST SIGNAL] Failed to create PF_AudioManager prefab.");
                return;
            }

            // 3. Build & Save Assets/_Project/Scenes/MainMenu.unity
            BuildAndSaveMainMenuScene(audioPrefab);

            // 4. Reopen KoraAtoll.unity, wire World_AudioManager, World_AudioSystem, PrologueIntroUI & Pause/End UI
            EditorSceneManager.OpenScene(KoraAtollScenePath, OpenSceneMode.Single);
            WireKoraAtollScene(audioPrefab);

            // 5. Configure Build Settings & Player Settings
            ConfigureBuildAndPlayerSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            var koraScene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(koraScene);
            EditorSceneManager.SaveScene(koraScene);

            // 6. Full Phase 8 + Phase 1-7.5 Regression Verification
            bool passed = VerifyPhase8();
            if (passed)
            {
                Debug.Log("[LAST SIGNAL] Phase 8 Audio, Main Menu, Prologue & Build Settings wired and verified cleanly.");
            }
        }

        [MenuItem("LAST SIGNAL/Build Windows 64-bit Release")]
        public static void BuildWindows64Release()
        {
            var active = EditorSceneManager.GetActiveScene();
            if (active.IsValid() && active.isDirty)
            {
                EditorSceneManager.SaveScene(active);
            }

            ConfigureBuildAndPlayerSettings();
            AssetDatabase.SaveAssets();

            Directory.CreateDirectory(BuildOutputDir);
            string[] scenes = { MainMenuScenePath, KoraAtollScenePath };
            foreach (string s in scenes)
            {
                if (!File.Exists(s))
                {
                    Debug.LogError($"[LAST SIGNAL] Missing build scene '{s}'. Run 'LAST SIGNAL/Wire Audio, Main Menu & Prologue' first.");
                    return;
                }
            }

            var opts = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = BuildExePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                WriteLaunchReadme();
                long totalBytes = ComputeDirectorySizeBytes(BuildOutputDir);
                double totalMb = totalBytes / (1024.0 * 1024.0);
                Debug.Log($"[PASS] Windows 64-bit Release Build SUCCEEDED -> '{BuildExePath}' | BuildSize={totalMb:F1} MB | Time={summary.totalTime.TotalSeconds:F1}s | Warnings={summary.totalWarnings} | Errors={summary.totalErrors}");
            }
            else
            {
                Debug.LogError($"[FAIL] Windows 64-bit Release Build failed: Result={summary.result}, Errors={summary.totalErrors}, Warnings={summary.totalWarnings}");
            }
        }

        // ======================================================================
        // 1. AUDIO IMPORTERS & PF_AUDIOMANAGER PREFAB
        // ======================================================================
        private static void ConfigureAudioImporters()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            foreach (string file in ExpectedAmbienceFiles)
            {
                string path = $"{AmbienceDir}/{file}";
                ConfigureSingleAudio(path, isAmbience: true);
            }
            foreach (string file in ExpectedSfxFiles)
            {
                string path = $"{SfxDir}/{file}";
                ConfigureSingleAudio(path, isAmbience: false);
            }
            AssetDatabase.SaveAssets();
        }

        private static void ConfigureSingleAudio(string assetPath, bool isAmbience)
        {
            if (!File.Exists(assetPath))
            {
                Debug.LogError($"[LAST SIGNAL] Missing synthesized audio file: '{assetPath}'");
                return;
            }

            AudioImporter imp = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (imp == null)
            {
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                imp = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            }
            if (imp == null)
            {
                Debug.LogError($"[LAST SIGNAL] Could not get AudioImporter for '{assetPath}'");
                return;
            }

            AudioImporterSampleSettings ss = imp.defaultSampleSettings;
            bool changed = false;

            AudioClipLoadType desiredLoad = isAmbience ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            AudioCompressionFormat desiredFmt = isAmbience ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.PCM;
            bool desiredPreload = !isAmbience;

            if (ss.loadType != desiredLoad) { ss.loadType = desiredLoad; changed = true; }
            if (ss.compressionFormat != desiredFmt) { ss.compressionFormat = desiredFmt; changed = true; }
            if (isAmbience && Mathf.Abs(ss.quality - 0.75f) > 0.02f) { ss.quality = 0.75f; changed = true; }
            if (ss.preloadAudioData != desiredPreload) { ss.preloadAudioData = desiredPreload; changed = true; }
            if (!imp.forceToMono) { imp.forceToMono = true; changed = true; }
            if (imp.loadInBackground != isAmbience) { imp.loadInBackground = isAmbience; changed = true; }

            if (changed)
            {
                imp.defaultSampleSettings = ss;
                imp.SaveAndReimport();
            }
        }

        private static GameObject BuildAudioManagerPrefab()
        {
            EnsureFolder("Assets/_Project/Prefabs");
            EnsureFolder(AudioPrefabDir);

            GameObject temp = new GameObject("PF_AudioManager");
            AudioManager mgr = temp.AddComponent<AudioManager>();
            WireAudioManagerClips(mgr);

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, AudioManagerPrefabPath);
            Object.DestroyImmediate(temp);
            return saved;
        }

        private static void WireAudioManagerClips(AudioManager mgr)
        {
            SerializedObject so = new SerializedObject(mgr);

            AssignClip(so, "ambOceanSurf", $"{AmbienceDir}/AMB_OceanSurf.wav");
            AssignClip(so, "ambJungleDay", $"{AmbienceDir}/AMB_JungleDay.wav");
            AssignClip(so, "ambCaveDrone", $"{AmbienceDir}/AMB_CaveDrone.wav");
            AssignClip(so, "ambLabRadiationGeiger", $"{AmbienceDir}/AMB_LabRadiationGeiger.wav");

            AssignClip(so, "sfxFootstepDirt", $"{SfxDir}/SFX_Footstep_Dirt.wav");
            AssignClip(so, "sfxFootstepMetal", $"{SfxDir}/SFX_Footstep_Metal.wav");
            AssignClip(so, "sfxFootstepSand", $"{SfxDir}/SFX_Footstep_Sand.wav");
            AssignClip(so, "sfxKnifeSlash", $"{SfxDir}/SFX_KnifeSlash.wav");
            AssignClip(so, "sfxStoneThrow", $"{SfxDir}/SFX_StoneThrow.wav");
            AssignClip(so, "sfxPistolShot", $"{SfxDir}/SFX_PistolShot.wav");
            AssignClip(so, "sfxRifleShot", $"{SfxDir}/SFX_RifleShot.wav");
            AssignClip(so, "sfxEmptyClick", $"{SfxDir}/SFX_EmptyClick.wav");
            AssignClip(so, "sfxHitmarker", $"{SfxDir}/SFX_Hitmarker.wav");
            AssignClip(so, "sfxPlayerHurt", $"{SfxDir}/SFX_PlayerHurt.wav");
            AssignClip(so, "sfxFlashlightClick", $"{SfxDir}/SFX_FlashlightClick.wav");
            AssignClip(so, "sfxEatFood", $"{SfxDir}/SFX_EatFood.wav");

            AssignClip(so, "sfxPickupItem", $"{SfxDir}/SFX_PickupItem.wav");
            AssignClip(so, "sfxDiscoveryChime", $"{SfxDir}/SFX_DiscoveryChime.wav");
            AssignClip(so, "sfxKeypadBeep", $"{SfxDir}/SFX_KeypadBeep.wav");
            AssignClip(so, "sfxKeypadGranted", $"{SfxDir}/SFX_KeypadGranted.wav");
            AssignClip(so, "sfxKeypadDenied", $"{SfxDir}/SFX_KeypadDenied.wav");
            AssignClip(so, "sfxDoorHeavySlide", $"{SfxDir}/SFX_DoorHeavySlide.wav");
            AssignClip(so, "sfxDoorMetalCreak", $"{SfxDir}/SFX_DoorMetalCreak.wav");
            AssignClip(so, "sfxVentPurgeAir", $"{SfxDir}/SFX_VentPurgeAir.wav");
            AssignClip(so, "sfxTowerPowerUp", $"{SfxDir}/SFX_TowerPowerUp.wav");
            AssignClip(so, "sfxSOSBroadcastMorse", $"{SfxDir}/SFX_SOSBroadcastMorse.wav");

            AssignClip(so, "sfxWolfGrowl", $"{SfxDir}/SFX_WolfGrowl.wav");
            AssignClip(so, "sfxWolfBite", $"{SfxDir}/SFX_WolfBite.wav");
            AssignClip(so, "sfxBearRoar", $"{SfxDir}/SFX_BearRoar.wav");
            AssignClip(so, "sfxWerewolfHowl", $"{SfxDir}/SFX_WerewolfHowl.wav");
            AssignClip(so, "sfxSubjectZeroRoar", $"{SfxDir}/SFX_SubjectZeroRoar.wav");
            AssignClip(so, "sfxDebrisImpact", $"{SfxDir}/SFX_DebrisImpact.wav");
            AssignClip(so, "sfxCreatureDeath", $"{SfxDir}/SFX_CreatureDeath.wav");

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mgr);
        }

        private static void AssignClip(SerializedObject so, string propName, string path)
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null)
            {
                Debug.LogError($"[LAST SIGNAL] AudioManager missing property '{propName}'");
                return;
            }
            if (clip == null)
            {
                Debug.LogError($"[LAST SIGNAL] Missing AudioClip at '{path}'");
                return;
            }
            prop.objectReferenceValue = clip;
        }

        // ======================================================================
        // 2. MAIN MENU SCENE (Assets/_Project/Scenes/MainMenu.unity)
        // ======================================================================
        private static void BuildAndSaveMainMenuScene(GameObject audioPrefab)
        {
            EnsureFolder("Assets/_Project/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Camera + AudioListener
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.03f, 0.045f, 1f);
            camGo.AddComponent<AudioListener>();

            // EventSystem (InputSystemUIInputModule)
            GameObject esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();

            // AudioManager instance
            GameObject audioInst = (GameObject)PrefabUtility.InstantiatePrefab(audioPrefab);
            audioInst.name = "World_AudioManager";

            // Menu Ocean Surf AudioSource
            GameObject ambGo = new GameObject("Menu_OceanAmbience");
            AudioSource ambSrc = ambGo.AddComponent<AudioSource>();
            ambSrc.clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{AmbienceDir}/AMB_OceanSurf.wav");
            ambSrc.loop = true;
            ambSrc.playOnAwake = true;
            ambSrc.spatialBlend = 0f;
            ambSrc.volume = 0.42f;

            // Main Menu Canvas
            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Sprite whiteSprite = AssetDatabase.LoadAssetAtPath<Sprite>(WhiteSpritePath);
            Sprite mapSprite = AssetDatabase.LoadAssetAtPath<Sprite>(MapSpritePath);

            GameObject canvasGo = new GameObject("UI_MainMenu");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            MainMenuController ctrl = canvasGo.AddComponent<MainMenuController>();

            // Animated Island Map Backdrop + Mist Bands + Warm Embers
            GameObject backdropGo = MakePanel("Backdrop_Map", canvasGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(2180f, 1260f), new Color(0.24f, 0.30f, 0.34f, 1f), mapSprite != null ? mapSprite : whiteSprite);
            RectTransform backdropRt = backdropGo.GetComponent<RectTransform>();
            backdropRt.pivot = new Vector2(0.5f, 0.5f);

            GameObject vignette = MakePanel("Backdrop_Vignette", canvasGo.transform, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.04f, 0.72f), whiteSprite);
            Stretch(vignette.GetComponent<RectTransform>());

            GameObject vfxRoot = new GameObject("Backdrop_VFX");
            vfxRoot.transform.SetParent(canvasGo.transform, false);
            Stretch(vfxRoot.AddComponent<RectTransform>());

            var mistBands = new RectTransform[6];
            for (int i = 0; i < mistBands.Length; i++)
            {
                float y = -360f + i * 145f;
                GameObject mist = MakePanel($"MistBand_{i}", vfxRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2((i % 2 == 0 ? -120f : 120f), y), new Vector2(1800f, 190f),
                    new Color(0.52f, 0.64f, 0.72f, 0.045f), whiteSprite);
                mistBands[i] = mist.GetComponent<RectTransform>();
                mistBands[i].pivot = new Vector2(0.5f, 0.5f);
            }

            var emberDots = new RectTransform[24];
            var emberRng = new System.Random(808);
            for (int i = 0; i < emberDots.Length; i++)
            {
                float ex = -860f + (float)emberRng.NextDouble() * 1720f;
                float ey = -320f + (float)emberRng.NextDouble() * 520f;
                float sz = 3f + (float)emberRng.NextDouble() * 4f;
                GameObject ember = MakePanel($"Ember_{i:00}", vfxRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(ex, ey), new Vector2(sz, sz),
                    new Color(1.0f, 0.62f, 0.18f, 0.48f), whiteSprite);
                emberDots[i] = ember.GetComponent<RectTransform>();
                emberDots[i].pivot = new Vector2(0.5f, 0.5f);
            }

            // Left Brand & Main Menu Navigation Card
            GameObject leftCard = MakePanel("Main_Card", canvasGo.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(110f, 0f), new Vector2(560f, 620f), new Color(0.05f, 0.06f, 0.08f, 0.88f), whiteSprite, blockRaycasts: true);
            leftCard.GetComponent<RectTransform>().pivot = new Vector2(0f, 0.5f);

            MakePanel("Accent_Bar", leftCard.transform, new Vector2(0f, 0f), new Vector2(0f, 1f),
                Vector2.zero, new Vector2(5f, 0f), new Color(0.90f, 0.58f, 0.14f, 1f), whiteSprite);

            Text titleTxt = MakeText("GameTitle", leftCard.transform, uiFont, "LAST SIGNAL", 58, FontStyle.Bold, TextAnchor.UpperLeft, Color.white);
            RectTransform tr = titleTxt.rectTransform;
            tr.anchorMin = new Vector2(0f, 1f); tr.anchorMax = new Vector2(1f, 1f);
            tr.pivot = new Vector2(0f, 1f); tr.anchoredPosition = new Vector2(44f, -44f); tr.sizeDelta = new Vector2(-80f, 68f);

            Text subTxt = MakeText("Subtitle", leftCard.transform, uiFont, "KORA ATOLL \u2014 SURVIVAL PROTOCOL", 16, FontStyle.Bold, TextAnchor.UpperLeft, new Color(0.92f, 0.66f, 0.22f, 1f));
            RectTransform sr = subTxt.rectTransform;
            sr.anchorMin = new Vector2(0f, 1f); sr.anchorMax = new Vector2(1f, 1f);
            sr.pivot = new Vector2(0f, 1f); sr.anchoredPosition = new Vector2(46f, -114f); sr.sizeDelta = new Vector2(-80f, 28f);

            Text taglineTxt = MakeText("Tagline", leftCard.transform, uiFont,
                "Flight Aegis-4 is down. Climb the ridge, scavenge Outpost-09, survive the mutated island, and transmit the final distress signal.",
                14, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.75f, 0.80f, 0.85f, 1f));
            RectTransform tgr = taglineTxt.rectTransform;
            tgr.anchorMin = new Vector2(0f, 1f); tgr.anchorMax = new Vector2(1f, 1f);
            tgr.pivot = new Vector2(0f, 1f); tgr.anchoredPosition = new Vector2(46f, -158f); tgr.sizeDelta = new Vector2(-88f, 56f);

            // Button Container
            GameObject btnGroup = new GameObject("Buttons_Container");
            btnGroup.transform.SetParent(leftCard.transform, false);
            RectTransform bgr = btnGroup.AddComponent<RectTransform>();
            bgr.anchorMin = new Vector2(0f, 0f); bgr.anchorMax = new Vector2(1f, 1f);
            bgr.offsetMin = Vector2.zero; bgr.offsetMax = Vector2.zero;

            Button startBtn = MakeButton("Btn_StartSurvival", btnGroup.transform, uiFont, whiteSprite, new Vector2(0f, -258f), new Vector2(468f, 58f), "START SURVIVAL", new Color(0.78f, 0.46f, 0.12f, 1f), 17);
            Button controlsBtn = MakeButton("Btn_Controls", btnGroup.transform, uiFont, whiteSprite, new Vector2(0f, -332f), new Vector2(468f, 50f), "CONTROLS", new Color(0.14f, 0.18f, 0.23f, 1f), 15);
            Button settingsBtn = MakeButton("Btn_Settings", btnGroup.transform, uiFont, whiteSprite, new Vector2(0f, -396f), new Vector2(468f, 50f), "SETTINGS", new Color(0.14f, 0.18f, 0.23f, 1f), 15);
            Button quitBtn = MakeButton("Btn_Quit", btnGroup.transform, uiFont, whiteSprite, new Vector2(0f, -460f), new Vector2(468f, 50f), "QUIT TO DESKTOP", new Color(0.24f, 0.14f, 0.14f, 1f), 15);

            Text verTxt = MakeText("FooterVersion", leftCard.transform, uiFont, "UNITY 6 URP  |  STANDALONE RELEASE v1.0  |  KORA ATOLL STUDIOS", 12, FontStyle.Normal, TextAnchor.LowerLeft, new Color(0.55f, 0.60f, 0.66f, 1f));
            RectTransform vr = verTxt.rectTransform;
            vr.anchorMin = new Vector2(0f, 0f); vr.anchorMax = new Vector2(1f, 0f);
            vr.pivot = new Vector2(0f, 0f); vr.anchoredPosition = new Vector2(46f, 24f); vr.sizeDelta = new Vector2(-80f, 24f);

            // Loading Panel (inside leftCard bottom area when Start clicked)
            GameObject loadingPanel = MakePanel("Loading_Panel", leftCard.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 120f), new Vector2(468f, 110f), new Color(0.07f, 0.09f, 0.12f, 0.96f), whiteSprite);
            loadingPanel.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            Text loadTxt = MakeText("LoadStatus", loadingPanel.transform, uiFont, "INSERTING ONTO KORA ATOLL... 0%", 15, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.95f, 0.78f, 0.34f, 1f));
            RectTransform lrt = loadTxt.rectTransform;
            lrt.anchorMin = new Vector2(0f, 1f); lrt.anchorMax = new Vector2(1f, 1f);
            lrt.pivot = new Vector2(0.5f, 1f); lrt.anchoredPosition = new Vector2(0f, -18f); lrt.sizeDelta = new Vector2(-24f, 30f);

            GameObject loadBarBg = MakePanel("LoadBarBg", loadingPanel.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 26f), new Vector2(410f, 16f), new Color(0.14f, 0.17f, 0.21f, 1f), whiteSprite);
            loadBarBg.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            GameObject loadFillGo = MakePanel("LoadFill", loadBarBg.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.88f, 0.56f, 0.14f, 1f), whiteSprite);
            Stretch(loadFillGo.GetComponent<RectTransform>());
            Image loadFillImg = loadFillGo.GetComponent<Image>();
            loadFillImg.type = Image.Type.Filled;
            loadFillImg.fillMethod = Image.FillMethod.Horizontal;
            loadFillImg.fillAmount = 0f;
            loadingPanel.SetActive(false);

            // Controls Overlay
            GameObject controlsOv = MakePanel("Controls_Overlay", canvasGo.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-110f, 0f), new Vector2(760f, 620f), new Color(0.05f, 0.06f, 0.08f, 0.94f), whiteSprite, blockRaycasts: true);
            controlsOv.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);
            Text ctrlHdr = MakeText("Header", controlsOv.transform, uiFont, "FIELD CONTROLS & SURVIVAL GUIDE", 22, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.95f, 0.76f, 0.24f, 1f));
            RectTransform chr = ctrlHdr.rectTransform;
            chr.anchorMin = new Vector2(0f, 1f); chr.anchorMax = new Vector2(1f, 1f);
            chr.pivot = new Vector2(0f, 1f); chr.anchoredPosition = new Vector2(32f, -24f); chr.sizeDelta = new Vector2(-64f, 36f);

            string controlsList =
                "W / A / S / D          Move Dr. Chris Mercer\n" +
                "LEFT SHIFT             Sprint (consumes extra Hunger)\n" +
                "SPACE                  Jump / Skip Prologue\n" +
                "E                      Interact / Loot / Open Doors / Keypads\n" +
                "F                      Toggle Tactical Flashlight (found at Aegis-4)\n" +
                "I  or  TAB             Open Inventory, Food & Lore Journal\n" +
                "M                      Open Discoverable Kora Atoll Map\n" +
                "Q                      Quick-Eat Coconut, Wild Meat, or Canned Rations\n" +
                "G  or  LMB (Unarmed)   Throw Stone (hunt Rabbits & Tropical Birds)\n" +
                "1 / 2 / 3              Equip Survival Knife / 9mm Pistol / Hunting Rifle\n" +
                "LEFT MOUSE (LMB)       Slash Knife or Fire Equipped Firearm\n" +
                "RIGHT MOUSE (RMB Hold) Over-the-Shoulder Precision Aim\n" +
                "ESC                    Pause Menu / Volume & Sensitivity";

            Text ctrlBody = MakeText("ControlsList", controlsOv.transform, uiFont, controlsList, 16, FontStyle.Normal, TextAnchor.UpperLeft, new Color(0.88f, 0.91f, 0.95f, 1f));
            RectTransform cbr = ctrlBody.rectTransform;
            cbr.anchorMin = Vector2.zero; cbr.anchorMax = Vector2.one;
            cbr.offsetMin = new Vector2(36f, 88f); cbr.offsetMax = new Vector2(-36f, -84f);

            Button ctrlCloseBtn = MakeButton("Btn_CloseControls", controlsOv.transform, uiFont, whiteSprite, new Vector2(0f, -544f), new Vector2(240f, 44f), "BACK", new Color(0.20f, 0.24f, 0.29f, 1f), 15);
            controlsOv.SetActive(false);

            // Settings Overlay
            GameObject settingsOv = MakePanel("Settings_Overlay", canvasGo.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-110f, 0f), new Vector2(760f, 620f), new Color(0.05f, 0.06f, 0.08f, 0.94f), whiteSprite, blockRaycasts: true);
            settingsOv.GetComponent<RectTransform>().pivot = new Vector2(1f, 0.5f);
            Text setHdr = MakeText("Header", settingsOv.transform, uiFont, "AUDIO, CAMERA & GRAPHICS SETTINGS", 22, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.95f, 0.76f, 0.24f, 1f));
            RectTransform shr = setHdr.rectTransform;
            shr.anchorMin = new Vector2(0f, 1f); shr.anchorMax = new Vector2(1f, 1f);
            shr.pivot = new Vector2(0f, 1f); shr.anchoredPosition = new Vector2(32f, -24f); shr.sizeDelta = new Vector2(-64f, 36f);

            Slider masterSl = BuildLabeledSlider(settingsOv.transform, uiFont, whiteSprite, "MasterVol", "MASTER VOLUME", -92f, 0f, 1f, 0.85f, out Text masterVal);
            Slider ambSl = BuildLabeledSlider(settingsOv.transform, uiFont, whiteSprite, "AmbVol", "ISLAND AMBIENCE VOLUME", -174f, 0f, 1f, 0.75f, out Text ambVal);
            Slider sfxSl = BuildLabeledSlider(settingsOv.transform, uiFont, whiteSprite, "SfxVol", "WEAPONS & SFX VOLUME", -256f, 0f, 1f, 0.85f, out Text sfxVal);
            Slider sensSl = BuildLabeledSlider(settingsOv.transform, uiFont, whiteSprite, "MouseSens", "MOUSE LOOK SENSITIVITY", -338f, 0.04f, 0.80f, 0.18f, out Text sensVal);

            Text qualLbl = MakeText("QualityLabel", settingsOv.transform, uiFont, "GRAPHICS PRESET", 14, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.82f, 0.85f, 0.90f, 1f));
            RectTransform qlr = qualLbl.rectTransform;
            qlr.anchorMin = new Vector2(0f, 1f); qlr.anchorMax = new Vector2(0.5f, 1f);
            qlr.pivot = new Vector2(0f, 1f); qlr.anchoredPosition = new Vector2(40f, -424f); qlr.sizeDelta = new Vector2(0f, 32f);

            Button qualBtn = MakeButton("Btn_QualityPreset", settingsOv.transform, uiFont, whiteSprite, new Vector2(180f, -418f), new Vector2(220f, 42f), "HIGH", new Color(0.18f, 0.24f, 0.30f, 1f), 15);
            Text qualValTxt = qualBtn.GetComponentInChildren<Text>();

            Button setCloseBtn = MakeButton("Btn_CloseSettings", settingsOv.transform, uiFont, whiteSprite, new Vector2(0f, -544f), new Vector2(240f, 44f), "SAVE & BACK", new Color(0.18f, 0.44f, 0.28f, 1f), 15);
            settingsOv.SetActive(false);

            // Wire MainMenuController SerializedObject
            SerializedObject mmSo = new SerializedObject(ctrl);
            mmSo.FindProperty("backdropMapRect").objectReferenceValue = backdropRt;
            SetRectArray(mmSo.FindProperty("mistBands"), mistBands);
            SetRectArray(mmSo.FindProperty("emberDots"), emberDots);
            mmSo.FindProperty("menuAmbienceSource").objectReferenceValue = ambSrc;
            mmSo.FindProperty("mainButtonsPanel").objectReferenceValue = btnGroup;
            mmSo.FindProperty("startButton").objectReferenceValue = startBtn;
            mmSo.FindProperty("controlsButton").objectReferenceValue = controlsBtn;
            mmSo.FindProperty("settingsButton").objectReferenceValue = settingsBtn;
            mmSo.FindProperty("quitButton").objectReferenceValue = quitBtn;
            mmSo.FindProperty("loadingPanel").objectReferenceValue = loadingPanel;
            mmSo.FindProperty("loadingFill").objectReferenceValue = loadFillImg;
            mmSo.FindProperty("loadingStatusText").objectReferenceValue = loadTxt;
            mmSo.FindProperty("controlsOverlay").objectReferenceValue = controlsOv;
            mmSo.FindProperty("controlsCloseButton").objectReferenceValue = ctrlCloseBtn;
            mmSo.FindProperty("settingsOverlay").objectReferenceValue = settingsOv;
            mmSo.FindProperty("masterSlider").objectReferenceValue = masterSl;
            mmSo.FindProperty("masterValueText").objectReferenceValue = masterVal;
            mmSo.FindProperty("ambienceSlider").objectReferenceValue = ambSl;
            mmSo.FindProperty("ambienceValueText").objectReferenceValue = ambVal;
            mmSo.FindProperty("sfxSlider").objectReferenceValue = sfxSl;
            mmSo.FindProperty("sfxValueText").objectReferenceValue = sfxVal;
            mmSo.FindProperty("sensSlider").objectReferenceValue = sensSl;
            mmSo.FindProperty("sensValueText").objectReferenceValue = sensVal;
            mmSo.FindProperty("qualityCycleButton").objectReferenceValue = qualBtn;
            mmSo.FindProperty("qualityValueText").objectReferenceValue = qualValTxt;
            mmSo.FindProperty("settingsCloseButton").objectReferenceValue = setCloseBtn;
            mmSo.ApplyModifiedPropertiesWithoutUndo();

            int missing = CheckObjectNullRefs(ctrl) + CheckObjectNullRefs(audioInst.GetComponent<AudioManager>());
            if (missing > 0)
            {
                Debug.LogError($"[LAST SIGNAL] MainMenu has {missing} missing serialized refs!");
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, MainMenuScenePath);
            Debug.Log($"[LAST SIGNAL] Saved MainMenu scene -> {MainMenuScenePath}");
        }

        // ======================================================================
        // 3. WIRE KORA ATOLL AUDIO, PROLOGUE & PAUSE/END MENU
        // ======================================================================
        private static void WireKoraAtollScene(GameObject audioPrefab)
        {
            // A. World_AudioManager (PF_AudioManager)
            GameObject oldAudioMgr = GameObject.Find("World_AudioManager");
            if (oldAudioMgr != null) Object.DestroyImmediate(oldAudioMgr);
            GameObject audioInst = (GameObject)PrefabUtility.InstantiatePrefab(audioPrefab);
            audioInst.name = "World_AudioManager";

            // B. World_AudioSystem (IslandAmbienceController)
            GameObject oldAudioSys = GameObject.Find("World_AudioSystem");
            if (oldAudioSys != null) Object.DestroyImmediate(oldAudioSys);
            GameObject audioSysGo = new GameObject("World_AudioSystem");
            IslandAmbienceController ambCtrl = audioSysGo.AddComponent<IslandAmbienceController>();

            GameObject playerGo = GameObject.Find("PF_Player_Chris");
            RadiationZone radZone = GameObject.Find("Outpost09_Compound/PF_Outpost_NuclearLab_Complex/NuclearLab_RadiationZone")?.GetComponent<RadiationZone>();

            SerializedObject ambSo = new SerializedObject(ambCtrl);
            ambSo.FindProperty("playerTransform").objectReferenceValue = playerGo != null ? playerGo.transform : null;
            ambSo.FindProperty("nuclearLabRadiation").objectReferenceValue = radZone;
            AssignClip(ambSo, "oceanSurfClip", $"{AmbienceDir}/AMB_OceanSurf.wav");
            AssignClip(ambSo, "jungleDayClip", $"{AmbienceDir}/AMB_JungleDay.wav");
            AssignClip(ambSo, "caveDroneClip", $"{AmbienceDir}/AMB_CaveDrone.wav");
            AssignClip(ambSo, "labGeigerClip", $"{AmbienceDir}/AMB_LabRadiationGeiger.wav");
            ambSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(ambCtrl);

            // C. SurvivalHUD Upgrades (PrologueIntroUI + Pause/End Main Menu & Volume Sliders)
            SurvivalHUD hud = GameObject.Find("UI_SurvivalHUD")?.GetComponent<SurvivalHUD>();
            if (hud == null)
            {
                Debug.LogError("[LAST SIGNAL] UI_SurvivalHUD missing in KoraAtoll.unity!");
                return;
            }

            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Sprite whiteSprite = AssetDatabase.LoadAssetAtPath<Sprite>(WhiteSpritePath);
            Transform hudTr = hud.transform;

            PrologueIntroUI prologue = BuildOrReplacePrologueOverlay(hudTr, uiFont, whiteSprite);
            UpgradePauseOverlay(hud, hudTr, uiFont, whiteSprite,
                out Slider pMasterSl, out Text pMasterVal,
                out Slider pSfxSl, out Text pSfxVal,
                out Button pMenuBtn);
            UpgradeEndScreenOverlay(hudTr, uiFont, whiteSprite, out Button eMenuBtn);

            // Keep modal Z-order clean: Prologue below Death/Pause/EndScreen
            Transform deathTr = hudTr.Find("Death_Overlay");
            if (deathTr != null) deathTr.SetAsLastSibling();
            Transform pauseTr = hudTr.Find("Pause_Overlay");
            if (pauseTr != null) pauseTr.SetAsLastSibling();
            Transform endTr = hudTr.Find("EndScreen_Overlay");
            if (endTr != null) endTr.SetAsLastSibling();

            SerializedObject hudSo = new SerializedObject(hud);
            hudSo.FindProperty("prologueUI").objectReferenceValue = prologue;
            hudSo.FindProperty("pauseMasterVolumeSlider").objectReferenceValue = pMasterSl;
            hudSo.FindProperty("pauseMasterVolumeValueText").objectReferenceValue = pMasterVal;
            hudSo.FindProperty("pauseSfxVolumeSlider").objectReferenceValue = pSfxSl;
            hudSo.FindProperty("pauseSfxVolumeValueText").objectReferenceValue = pSfxVal;
            hudSo.FindProperty("pauseMainMenuButton").objectReferenceValue = pMenuBtn;
            hudSo.FindProperty("endMainMenuButton").objectReferenceValue = eMenuBtn;
            hudSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(hud);
        }

        private static PrologueIntroUI BuildOrReplacePrologueOverlay(Transform canvasTr, Font font, Sprite whiteSprite)
        {
            Transform old = canvasTr.Find("Prologue_Overlay");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            GameObject overlay = MakePanel("Prologue_Overlay", canvasTr, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.02f, 0.025f, 0.035f, 0.94f), whiteSprite, blockRaycasts: true);
            Stretch(overlay.GetComponent<RectTransform>());
            CanvasGroup cg = overlay.AddComponent<CanvasGroup>();
            cg.alpha = 1f;

            GameObject card = MakePanel("Prologue_Card", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(820f, 370f), new Color(0.05f, 0.07f, 0.09f, 0.96f), whiteSprite);
            card.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);

            MakePanel("TopAccent", card.transform, new Vector2(0f, 1f), new Vector2(1f, 1f),
                Vector2.zero, new Vector2(0f, 4f), new Color(0.92f, 0.60f, 0.14f, 1f), whiteSprite).GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);

            Text header = MakeText("Header", card.transform, font, "KORA ATOLL \u2014 FLIGHT AEGIS-4 SURVIVOR LOG", 18, FontStyle.Bold, TextAnchor.MiddleCenter,
                new Color(0.95f, 0.74f, 0.24f, 1f));
            RectTransform hr = header.rectTransform;
            hr.anchorMin = new Vector2(0f, 1f); hr.anchorMax = new Vector2(1f, 1f);
            hr.pivot = new Vector2(0.5f, 1f); hr.anchoredPosition = new Vector2(0f, -26f); hr.sizeDelta = new Vector2(-48f, 34f);

            Text body = MakeText("Body", card.transform, font,
                "DR. CHRIS MERCER \u2014 SOLE CONSCIOUS SURVIVOR\n\n" +
                "Minutes ago, research flight Aegis-4 tore apart above Kora Atoll. " +
                "You bailed out over the southern reef with only torn chute straps and emergency instincts.\n\n" +
                "Climb North to the Mountain Overlook, track down the wreckage and abandoned Outpost-09, " +
                "survive what now stalks the island, and restore the Signal Tower to broadcast your LAST SIGNAL.",
                16, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(0.90f, 0.93f, 0.96f, 1f));
            RectTransform br = body.rectTransform;
            br.anchorMin = new Vector2(0f, 1f); br.anchorMax = new Vector2(1f, 1f);
            br.pivot = new Vector2(0.5f, 1f); br.anchoredPosition = new Vector2(0f, -74f); br.sizeDelta = new Vector2(-72f, 210f);

            Text skip = MakeText("SkipHint", card.transform, font, "PRESS [SPACE] OR [CLICK] TO BEGIN", 13, FontStyle.Bold, TextAnchor.MiddleCenter,
                new Color(0.68f, 0.74f, 0.80f, 1f));
            RectTransform skr = skip.rectTransform;
            skr.anchorMin = new Vector2(0f, 0f); skr.anchorMax = new Vector2(1f, 0f);
            skr.pivot = new Vector2(0.5f, 0f); skr.anchoredPosition = new Vector2(0f, 24f); skr.sizeDelta = new Vector2(-48f, 28f);

            PrologueIntroUI ui = overlay.AddComponent<PrologueIntroUI>();
            SerializedObject pSo = new SerializedObject(ui);
            pSo.FindProperty("canvasGroup").objectReferenceValue = cg;
            pSo.FindProperty("headerText").objectReferenceValue = header;
            pSo.FindProperty("bodyText").objectReferenceValue = body;
            pSo.FindProperty("skipHintText").objectReferenceValue = skip;
            pSo.ApplyModifiedPropertiesWithoutUndo();

            return ui;
        }

        private static void UpgradePauseOverlay(
            SurvivalHUD hud,
            Transform canvasTr,
            Font font,
            Sprite whiteSprite,
            out Slider masterSlider,
            out Text masterValueText,
            out Slider sfxSlider,
            out Text sfxValueText,
            out Button mainMenuButton)
        {
            Transform pauseTr = canvasTr.Find("Pause_Overlay");
            GameObject pauseGo;
            if (pauseTr == null)
            {
                pauseGo = MakePanel("Pause_Overlay", canvasTr, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                    new Color(0.03f, 0.04f, 0.05f, 0.82f), whiteSprite, blockRaycasts: true);
                Stretch(pauseGo.GetComponent<RectTransform>());
            }
            else
            {
                pauseGo = pauseTr.gameObject;
                for (int i = pauseGo.transform.childCount - 1; i >= 0; i--)
                {
                    Object.DestroyImmediate(pauseGo.transform.GetChild(i).gameObject);
                }
            }

            GameObject modal = MakePanel("Pause_Modal", pauseGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(440f, 470f), new Color(0.08f, 0.10f, 0.13f, 0.96f), whiteSprite, blockRaycasts: true);
            modal.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0.5f);

            Text pauseTitle = MakeText("Title", modal.transform, font, "PAUSED", 24, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            RectTransform ptRt = pauseTitle.rectTransform;
            ptRt.anchorMin = new Vector2(0f, 1f); ptRt.anchorMax = new Vector2(1f, 1f);
            ptRt.pivot = new Vector2(0.5f, 1f); ptRt.anchoredPosition = new Vector2(0f, -18f); ptRt.sizeDelta = new Vector2(0f, 36f);

            Button resumeBtn = MakeButton("Resume_Button", modal.transform, font, whiteSprite, new Vector2(0f, -68f), new Vector2(310f, 40f), "RESUME", new Color(0.18f, 0.44f, 0.28f, 1f), 14);
            Button respawnBtn = MakeButton("Respawn_Button", modal.transform, font, whiteSprite, new Vector2(0f, -118f), new Vector2(310f, 40f), "RESPAWN AT LANDING", new Color(0.32f, 0.22f, 0.16f, 1f), 14);
            mainMenuButton = MakeButton("Btn_MainMenu", modal.transform, font, whiteSprite, new Vector2(0f, -168f), new Vector2(310f, 40f), "RETURN TO MAIN MENU", new Color(0.16f, 0.20f, 0.26f, 1f), 14);

            Slider sensSlider = BuildPauseSlider(modal.transform, font, whiteSprite, "Sensitivity", "MOUSE SENSITIVITY", -232f, 0.04f, 0.80f, 0.18f, out Text sensVal);
            masterSlider = BuildPauseSlider(modal.transform, font, whiteSprite, "MasterVol", "MASTER VOLUME", -306f, 0f, 1f, 0.85f, out masterValueText);
            sfxSlider = BuildPauseSlider(modal.transform, font, whiteSprite, "SfxVol", "SFX VOLUME", -380f, 0f, 1f, 0.85f, out sfxValueText);

            pauseGo.SetActive(false);

            SerializedObject hudSo = new SerializedObject(hud);
            hudSo.FindProperty("pauseOverlay").objectReferenceValue = pauseGo;
            hudSo.FindProperty("pauseTitleText").objectReferenceValue = pauseTitle;
            hudSo.FindProperty("resumeButton").objectReferenceValue = resumeBtn;
            hudSo.FindProperty("respawnButton").objectReferenceValue = respawnBtn;
            hudSo.FindProperty("sensitivitySlider").objectReferenceValue = sensSlider;
            hudSo.FindProperty("sensitivityValueText").objectReferenceValue = sensVal;
            hudSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void UpgradeEndScreenOverlay(Transform canvasTr, Font font, Sprite whiteSprite, out Button endMenuBtn)
        {
            Transform endTr = canvasTr.Find("EndScreen_Overlay");
            if (endTr == null)
            {
                endMenuBtn = null;
                return;
            }
            Transform cardTr = endTr.Find("EndScreen_Card");
            if (cardTr == null)
            {
                endMenuBtn = null;
                return;
            }

            RectTransform cardRt = cardTr.GetComponent<RectTransform>();
            cardRt.sizeDelta = new Vector2(740f, 450f);

            Transform oldCont = cardTr.Find("Btn_ContinueExploring");
            if (oldCont != null)
            {
                RectTransform r = oldCont.GetComponent<RectTransform>();
                r.anchoredPosition = new Vector2(-224f, -356f);
                r.sizeDelta = new Vector2(214f, 46f);
            }
            Transform oldRest = cardTr.Find("Btn_RestartMission");
            if (oldRest != null)
            {
                RectTransform r = oldRest.GetComponent<RectTransform>();
                r.anchoredPosition = new Vector2(0f, -356f);
                r.sizeDelta = new Vector2(204f, 46f);
            }

            Transform oldMenu = cardTr.Find("Btn_EndMainMenu");
            if (oldMenu != null) Object.DestroyImmediate(oldMenu.gameObject);

            endMenuBtn = MakeButton("Btn_EndMainMenu", cardTr, font, whiteSprite,
                new Vector2(224f, -356f), new Vector2(204f, 46f), "MAIN MENU", new Color(0.16f, 0.21f, 0.28f, 1f), 13);
        }

        // ======================================================================
        // 4. BUILD SETTINGS & PLAYER SETTINGS
        // ======================================================================
        private static void ConfigureBuildAndPlayerSettings()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainMenuScenePath, true),
                new EditorBuildSettingsScene(KoraAtollScenePath, true)
            };

            PlayerSettings.productName = "LAST SIGNAL";
            PlayerSettings.companyName = "KoraAtoll Studios";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.runInBackground = true;
        }

        private static void WriteLaunchReadme()
        {
            string readmePath = Path.Combine(BuildOutputDir, "README_Launch.txt");
            string text =
                "======================================================================\r\n" +
                "  LAST SIGNAL — Kora Atoll Survival Protocol (Standalone Win64 v1.0)\r\n" +
                "======================================================================\r\n\r\n" +
                "1. LAUNCH INSTRUCTIONS:\r\n" +
                "   - Keep all extracted files and folders together inside 'LAST_SIGNAL_Win64/'.\r\n" +
                "   - Double-click 'LAST SIGNAL.exe' to start in Fullscreen Window mode.\r\n" +
                "   - Press 'START SURVIVAL' on the Main Menu to load into Kora Atoll.\r\n\r\n" +
                "2. MINIMUM SYSTEM REQUIREMENTS:\r\n" +
                "   - OS      : Windows 10 / 11 (64-bit)\r\n" +
                "   - CPU     : Quad-core 2.6 GHz+ (Intel i5 / Ryzen 5 or equivalent)\r\n" +
                "   - GPU     : DirectX 11/12 GPU with 4 GB VRAM (GTX 1060 / RX 580+)\r\n" +
                "   - RAM     : 8 GB System Memory\r\n" +
                "   - Storage : 2 GB free disk space\r\n\r\n" +
                "3. CONTROLS REFERENCE:\r\n" +
                "   - W / A / S / D        : Move Dr. Chris Mercer\r\n" +
                "   - Left Shift           : Sprint (drains Hunger faster)\r\n" +
                "   - Space                : Jump / Skip opening Prologue card\r\n" +
                "   - E                    : Interact / Loot / Open Doors & Keypads\r\n" +
                "   - F                    : Toggle Tactical Flashlight (loot at Aegis-4)\r\n" +
                "   - I or Tab             : Open Inventory, Food & Lore Clues Journal\r\n" +
                "   - M                    : Open Discoverable Kora Atoll Island Map\r\n" +
                "   - Q                    : Quick-Eat Food (Coconut / Wild Meat / Rations)\r\n" +
                "   - G or LMB (Unarmed)   : Throw Stone (hunt Rabbits & Tropical Birds)\r\n" +
                "   - 1 / 2 / 3            : Equip Knife / 9mm Pistol / Hunting Rifle\r\n" +
                "   - Left Mouse (LMB)     : Attack / Fire equipped weapon\r\n" +
                "   - Right Mouse (RMB)    : Hold for Over-the-Shoulder Aim\r\n" +
                "   - Esc                  : Pause Menu, Volume Sliders & Mouse Sensitivity\r\n";

            File.WriteAllText(readmePath, text);
        }

        // ======================================================================
        // 5. FULL PHASE 8 + PHASE 1-7.5 VERIFICATION AUDIT
        // ======================================================================
        private static bool VerifyPhase8()
        {
            Debug.Log("=== [LAST SIGNAL] Phase 8 Audio, Main Menu, Prologue & Regression Audit ===");
            int fails = 0;

            // 1. Verify all 33 WAV files & AudioImporters
            int badAudio = 0;
            foreach (string f in ExpectedAmbienceFiles)
            {
                string p = $"{AmbienceDir}/{f}";
                AudioImporter imp = AssetImporter.GetAtPath(p) as AudioImporter;
                if (imp == null || imp.defaultSampleSettings.loadType != AudioClipLoadType.Streaming)
                {
                    Debug.LogError($"[FAIL] Ambience clip '{p}' missing or not set to Streaming!");
                    badAudio++;
                }
            }
            foreach (string f in ExpectedSfxFiles)
            {
                string p = $"{SfxDir}/{f}";
                AudioImporter imp = AssetImporter.GetAtPath(p) as AudioImporter;
                if (imp == null || imp.defaultSampleSettings.loadType != AudioClipLoadType.DecompressOnLoad)
                {
                    Debug.LogError($"[FAIL] SFX clip '{p}' missing or not set to DecompressOnLoad!");
                    badAudio++;
                }
            }
            if (badAudio == 0) Debug.Log("[PASS] All 33 WAV audio clips verified (4 Streaming Ambience + 29 DecompressOnLoad SFX).");
            else fails++;

            // 2. Verify KoraAtoll Audio, Ambience, Prologue & SurvivalHUD zero null refs
            AudioManager am = Object.FindAnyObjectByType<AudioManager>();
            IslandAmbienceController iac = Object.FindAnyObjectByType<IslandAmbienceController>();
            PrologueIntroUI prologue = Object.FindAnyObjectByType<PrologueIntroUI>(FindObjectsInactive.Include);
            SurvivalHUD hud = Object.FindAnyObjectByType<SurvivalHUD>();
            AreaHintSystem hints = Object.FindAnyObjectByType<AreaHintSystem>();

            int nullRefs = CheckObjectNullRefs(am) + CheckObjectNullRefs(iac) + CheckObjectNullRefs(prologue) + CheckObjectNullRefs(hud) + CheckObjectNullRefs(hints);
            if (am != null && iac != null && prologue != null && hud != null && nullRefs == 0)
            {
                Debug.Log("[PASS] AudioManager, IslandAmbienceController, PrologueIntroUI, SurvivalHUD, and AreaHintSystem wired with 0 null refs.");
            }
            else
            {
                Debug.LogError($"[FAIL] Phase 8 runtime null-ref audit failed: am={am != null}, iac={iac != null}, prologue={prologue != null}, nullRefs={nullRefs}");
                fails++;
            }

            // 3. Verify HUD layout invariants preserved
            Transform hudTr = hud != null ? hud.transform : null;
            RectTransform fhRt = hudTr != null ? hudTr.Find("FieldHint_Panel")?.GetComponent<RectTransform>() : null;
            RectTransform radRt = hudTr != null ? hudTr.Find("Radiation_Warning")?.GetComponent<RectTransform>() : null;
            GameObject bossGo = hudTr != null ? hudTr.Find("BossHealth_Panel")?.gameObject : null;
            bool hudLayoutOk = fhRt != null && Mathf.Abs(fhRt.anchoredPosition.y - (-146f)) < 1f
                            && radRt != null && Mathf.Abs(radRt.anchoredPosition.y - (-214f)) < 1f
                            && bossGo != null && !bossGo.activeSelf
                            && prologue != null && prologue.gameObject.activeSelf;
            if (hudLayoutOk)
            {
                Debug.Log("[PASS] HUD Invariants Preserved: FieldHint_Panel y=-146, Radiation_Warning y=-214, BossHealth_Panel inactive, Prologue active.");
            }
            else
            {
                Debug.LogError($"[FAIL] HUD layout check failed: fh={fhRt?.anchoredPosition.y}, rad={radRt?.anchoredPosition.y}, bossActive={bossGo?.activeSelf}, prologueActive={prologue?.gameObject.activeSelf}");
                fails++;
            }

            // 4. Verify BuildSettings & PlayerSettings
            EditorBuildSettingsScene[] bs = EditorBuildSettings.scenes;
            bool buildScenesOk = bs.Length >= 2 && bs[0].enabled && bs[0].path == MainMenuScenePath
                              && bs[1].enabled && bs[1].path == KoraAtollScenePath
                              && PlayerSettings.productName == "LAST SIGNAL";
            if (buildScenesOk)
            {
                Debug.Log("[PASS] EditorBuildSettings [0: MainMenu, 1: KoraAtoll] and PlayerSettings ('LAST SIGNAL') verified.");
            }
            else
            {
                Debug.LogError($"[FAIL] BuildSettings/PlayerSettings mismatch: sceneCount={bs.Length}, product='{PlayerSettings.productName}'");
                fails++;
            }

            // 5. Phase 1-7.5 World, Combat, Chris & Gameplay Invariants
            int circuits = 0, batteries = 0, coconuts = 0;
            foreach (WorldPickup wp in Object.FindObjectsByType<WorldPickup>())
            {
                circuits += wp.GetItemCount(ItemId.CircuitComponent);
                batteries += wp.GetItemCount(ItemId.IndustrialBattery);
                coconuts += wp.GetItemCount(ItemId.Coconut);
            }
            WildlifeAI[] animals = Object.FindObjectsByType<WildlifeAI>();
            DiscoveryZone[] zones = Object.FindObjectsByType<DiscoveryZone>();
            EncounterZoneHook[] hooks = Object.FindObjectsByType<EncounterZoneHook>();
            CreatureAI[] enemies = Object.FindObjectsByType<CreatureAI>();
            int activeHooks = 0;
            foreach (var h in hooks) if (h.RequireCombatClear) activeHooks++;

            GameObject player = GameObject.Find("PF_Player_Chris");
            ChrisHandIKAndProps handProps = player != null ? player.GetComponentInChildren<ChrisHandIKAndProps>(true) : null;
            bool handRefsOk = handProps != null && CheckObjectNullRefs(handProps) == 0;
            AnimatorController chrisAc = AssetDatabase.LoadAssetAtPath<AnimatorController>(SetupChrisCharacter.ChrisControllerPath);
            bool meleeMirrorOk = false;
            bool layersOk = chrisAc != null && chrisAc.layers.Length >= 3;
            if (layersOk)
            {
                foreach (var cs in chrisAc.layers[0].stateMachine.states)
                {
                    if (cs.state.name == "AttackMelee") meleeMirrorOk = cs.state.mirror;
                }
            }

            if (circuits == 12 && batteries == 4 && coconuts == 12 && animals.Length == 36 && zones.Length == 23
                && activeHooks == 5 && enemies.Length == 6 && handRefsOk && layersOk && meleeMirrorOk)
            {
                Debug.Log("[PASS] All Phase 1-7.5 Invariants Preserved (Circuits=12, Batteries=4, Coconuts=12, Wildlife=36, DZ=23, Encounters=5/6, Chris 3-layer IK + firearms + melee mirror).");
            }
            else
            {
                Debug.LogError($"[FAIL] Regression detected: C={circuits}/12, B={batteries}/4, Coco={coconuts}/12, Wild={animals.Length}/36, DZ={zones.Length}/23, Hooks={activeHooks}/5, Enemies={enemies.Length}/6, HandRefs={handRefsOk}, Layers={layersOk}, MeleeMirror={meleeMirrorOk}");
                fails++;
            }

            // 6. Zero pink/error shaders
            int badShaders = 0;
            foreach (Renderer r in Object.FindObjectsByType<Renderer>())
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || m.shader.name.Contains("Error")) badShaders++;
                }
            }
            if (badShaders == 0) Debug.Log("[PASS] Zero pink/error shaders across scene.");
            else { Debug.LogError($"[FAIL] Found {badShaders} pink/error material(s)!"); fails++; }

            if (fails == 0)
            {
                Debug.Log("[LAST SIGNAL] ALL PHASE 8 VERIFICATIONS PASSED.");
                return true;
            }
            return false;
        }

        // ======================================================================
        // HELPERS
        // ======================================================================
        private static int CheckObjectNullRefs(Object obj)
        {
            if (obj == null) return 1;
            int missing = 0;
            SerializedObject so = new SerializedObject(obj);
            SerializedProperty it = so.GetIterator();
            bool enterChildren = true;
            while (it.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == null)
                {
                    Debug.LogError($"[FAIL] Null serialized field '{it.name}' on '{obj.name}' ({obj.GetType().Name})!");
                    missing++;
                }
            }
            return missing;
        }

        private static long ComputeDirectorySizeBytes(string dirPath)
        {
            long sum = 0;
            foreach (string file in Directory.GetFiles(dirPath, "*", SearchOption.AllDirectories))
            {
                sum += new FileInfo(file).Length;
            }
            return sum;
        }

        private static void SetRectArray(SerializedProperty prop, RectTransform[] rects)
        {
            prop.arraySize = rects != null ? rects.Length : 0;
            for (int i = 0; i < prop.arraySize; i++)
            {
                prop.GetArrayElementAtIndex(i).objectReferenceValue = rects[i];
            }
        }

        private static Slider BuildLabeledSlider(
            Transform parent, Font font, Sprite whiteSprite,
            string key, string title, float yTop, float minVal, float maxVal, float defaultVal,
            out Text valTxt)
        {
            Text lbl = MakeText($"{key}_Label", parent, font, title, 14, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.82f, 0.85f, 0.90f, 1f));
            RectTransform lr = lbl.rectTransform;
            lr.anchorMin = new Vector2(0f, 1f); lr.anchorMax = new Vector2(0.75f, 1f);
            lr.pivot = new Vector2(0f, 1f); lr.anchoredPosition = new Vector2(40f, yTop); lr.sizeDelta = new Vector2(0f, 26f);

            string fmt = maxVal > 1.01f ? $"{defaultVal:F2}" : $"{Mathf.RoundToInt(defaultVal * 100f)}%";
            valTxt = MakeText($"{key}_Val", parent, font, fmt, 14, FontStyle.Bold, TextAnchor.MiddleRight, Color.white);
            RectTransform vr = valTxt.rectTransform;
            vr.anchorMin = new Vector2(1f, 1f); vr.anchorMax = new Vector2(1f, 1f);
            vr.pivot = new Vector2(1f, 1f); vr.anchoredPosition = new Vector2(-40f, yTop); vr.sizeDelta = new Vector2(110f, 26f);

            return CreateUiSlider($"{key}_Slider", parent, whiteSprite, new Vector2(0f, yTop - 32f), new Vector2(680f, 24f), minVal, maxVal, defaultVal);
        }

        private static Slider BuildPauseSlider(
            Transform modal, Font font, Sprite whiteSprite,
            string key, string title, float yTop, float minVal, float maxVal, float defaultVal,
            out Text valTxt)
        {
            Text lbl = MakeText($"{key}Label", modal, font, title, 12, FontStyle.Bold, TextAnchor.MiddleLeft, new Color(0.75f, 0.78f, 0.82f, 1f));
            RectTransform lr = lbl.rectTransform;
            lr.anchorMin = new Vector2(0.5f, 1f); lr.anchorMax = new Vector2(0.5f, 1f);
            lr.pivot = new Vector2(0.5f, 1f); lr.anchoredPosition = new Vector2(-50f, yTop); lr.sizeDelta = new Vector2(210f, 22f);

            string fmt = maxVal > 1.01f ? $"{defaultVal:F2}" : $"{Mathf.RoundToInt(defaultVal * 100f)}%";
            valTxt = MakeText($"{key}Value", modal, font, fmt, 12, FontStyle.Bold, TextAnchor.MiddleRight, Color.white);
            RectTransform vr = valTxt.rectTransform;
            vr.anchorMin = new Vector2(0.5f, 1f); vr.anchorMax = new Vector2(0.5f, 1f);
            vr.pivot = new Vector2(0.5f, 1f); vr.anchoredPosition = new Vector2(110f, yTop); vr.sizeDelta = new Vector2(90f, 22f);

            return CreateUiSlider($"{key}_Slider", modal, whiteSprite, new Vector2(0f, yTop - 28f), new Vector2(310f, 22f), minVal, maxVal, defaultVal);
        }

        private static Slider CreateUiSlider(string name, Transform parent, Sprite whiteSprite, Vector2 pos, Vector2 size, float minVal, float maxVal, float val)
        {
            GameObject go = MakePanel(name, parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), pos, size, new Color(0.15f, 0.17f, 0.21f, 1f), whiteSprite, blockRaycasts: true);
            go.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            Slider sl = go.AddComponent<Slider>();
            sl.minValue = minVal;
            sl.maxValue = maxVal;
            sl.value = val;

            GameObject fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(go.transform, false);
            Stretch(fillArea.AddComponent<RectTransform>());

            GameObject fill = MakePanel("Fill", fillArea.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                new Color(0.84f, 0.56f, 0.16f, 1f), whiteSprite);
            Stretch(fill.GetComponent<RectTransform>());
            sl.fillRect = fill.GetComponent<RectTransform>();

            GameObject handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(go.transform, false);
            Stretch(handleArea.AddComponent<RectTransform>());

            GameObject handle = MakePanel("Handle", handleArea.transform, Vector2.zero, Vector2.one, Vector2.zero,
                new Vector2(14f, size.y), Color.white, whiteSprite, blockRaycasts: true);
            sl.handleRect = handle.GetComponent<RectTransform>();
            sl.targetGraphic = handle.GetComponent<Image>();
            return sl;
        }

        private static GameObject MakePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Color col, Sprite sprite, bool blockRaycasts = false)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            Image img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.color = col;
            img.raycastTarget = blockRaycasts;
            return go;
        }

        private static Text MakeText(string name, Transform parent, Font font, string text, int size, FontStyle style, TextAnchor align, Color col)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            Text t = go.AddComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = align;
            t.color = col;
            t.raycastTarget = false;
            return t;
        }

        private static Button MakeButton(string name, Transform parent, Font font, Sprite whiteSprite, Vector2 pos, Vector2 size, string label, Color bgCol, int fontSize = 14)
        {
            GameObject go = MakePanel(name, parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), pos, size, bgCol, whiteSprite, blockRaycasts: true);
            go.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            Text t = MakeText("Text", go.transform, font, label, fontSize, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
            Stretch(t.rectTransform);
            return btn;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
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
