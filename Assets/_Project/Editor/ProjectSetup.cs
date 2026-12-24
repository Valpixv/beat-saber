using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
#if BS_URP
using UnityEngine.Rendering.Universal;
#endif

namespace BoothSaber.EditorTools
{
    /// <summary>
    /// One-click (or batchmode) project setup: brand catalog, scene, build settings, Quest-friendly player/quality/audio
    /// settings and the URP asset. Company builds are made by BrandBuilder. Safe to run repeatedly.
    /// Batch: Unity -batchmode -projectPath . -executeMethod BoothSaber.EditorTools.ProjectSetup.Run -quit
    /// </summary>
    public static class ProjectSetup
    {
        public const string Root = "Assets/_Project";
        public const string ScenePath = Root + "/Scenes/Game.unity";

        [MenuItem("Booth Saber/Set Up Project", priority = 100)]
        public static void Run()
        {
            BrandFolders.SyncCatalog();
            CreateScene();
            ConfigurePlayer();
            ConfigureQualityAndAudio();
            ConfigureRenderPipeline();
            ConfigureMeta();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[BoothSaber] Project setup complete.");
        }

        static void CreateScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            if (!File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("BoothSaber").AddComponent<GameBootstrap>();
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
#if META_XR_SDK
            {
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                if (Object.FindAnyObjectByType<OVRCameraRig>(FindObjectsInactive.Include) == null)
                {
                    MetaSetup.EnsureSceneRig();
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
            }
#endif
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        static void ConfigurePlayer()
        {
            PlayerSettings.companyName = "Booth Saber";
            PlayerSettings.productName = "Booth Saber";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.boothsaber.game");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            // Quest: Vulkan only, ASTC textures, landscape.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.Android.forceInternetPermission = true; // online leaderboard
            PlayerSettings.runInBackground = false;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;

            // Input: desktop code compiles against whichever backend is active (legacy by default; Input System if installed).
        }

        static void ConfigureQualityAndAudio()
        {
            string[] names = QualitySettings.names;
            int cur = QualitySettings.GetQualityLevel();
            for (int i = 0; i < names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.antiAliasing = 4;
                QualitySettings.shadows = UnityEngine.ShadowQuality.Disable;
                QualitySettings.vSyncCount = 0;
            }
            QualitySettings.SetQualityLevel(cur, false);

            // Audio: DSP buffer "Best latency".
            var am = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset");
            if (am.Length > 0)
            {
                var so = new SerializedObject(am[0]);
                var p = so.FindProperty("m_DSPBufferSize");
                if (p != null) { p.intValue = 256; so.ApplyModifiedPropertiesWithoutUndo(); }
            }
        }

        static void ConfigureRenderPipeline()
        {
#if BS_URP
            // Quest: no HDR, no shadows, no post passes. PC (TV / webcam): HDR + bloom through its own asset, used by the
            // top quality level only, and each platform leaves the other's asset out of its build.
            var quest = UrpAsset("BoothSaber_URP", false);
            var pc = UrpAsset("BoothSaber_URP_PC", true);
            GraphicsSettings.defaultRenderPipeline = quest;
            int cur = QualitySettings.GetQualityLevel(), top = QualitySettings.names.Length - 1;
            for (int i = 0; i <= top; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = i == top ? pc : quest;
                if (!QualitySettings.TryExcludePlatformAt(i == top ? "Android" : "Standalone", i, out var ex))
                    Debug.Log("[BoothSaber] Quality level " + i + ": " + ex?.Message);
            }
            QualitySettings.SetQualityLevel(cur, false);
        }

        static UniversalRenderPipelineAsset UrpAsset(string name, bool pc)
        {
            string dir = Root + "/Settings";
            Directory.CreateDirectory(dir);
            string assetPath = dir + "/" + name + ".asset", rendererPath = dir + "/" + name.Replace("_URP", "_Renderer") + ".asset";
            var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(data, rendererPath);
            }
            data.postProcessData = pc ? AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset") : null;
            EditorUtility.SetDirty(data);
            if (urp == null)
            {
                urp = UniversalRenderPipelineAsset.Create(data);
                AssetDatabase.CreateAsset(urp, assetPath);
            }
            urp.msaaSampleCount = 4;
            urp.supportsHDR = pc;
            urp.shadowDistance = 0f;
            urp.renderScale = 1f;
            EditorUtility.SetDirty(urp);
            return urp;
#else
            Debug.Log("[BoothSaber] URP package not installed; using the Built-in pipeline (custom shaders work in both).");
#endif
        }

        static void ConfigureMeta()
        {
#if META_XR_SDK
            MetaSetup.Configure();
#endif
        }
    }
}
