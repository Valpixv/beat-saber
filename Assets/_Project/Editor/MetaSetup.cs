#if META_XR_SDK
using System.IO;
using UnityEditor;
using UnityEngine;
#if BS_OPENXR
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEditor.XR.OpenXR.Features;
#endif

namespace BoothSaber.EditorTools
{
    /// <summary>
    /// Quest 3 configuration that the Meta Project Setup Tool would otherwise do by hand:
    /// passthrough support, controllers-only, OpenXR loader on Android with the Meta XR feature + Touch profile.
    /// Run Meta's Project Setup Tool → "Fix All" afterwards for anything new in future SDK versions.
    /// </summary>
    public static class MetaSetup
    {
        public static void Configure()
        {
            var cfg = OVRProjectConfig.CachedProjectConfig;
            cfg.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Supported;
            cfg.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersOnly;
            // MRUK room scan (wall dodge space): adds com.oculus.permission.USE_SCENE to the manifest.
            cfg.sceneSupport = OVRProjectConfig.FeatureSupport.Supported;
            OVRProjectConfig.CommitProjectConfig(cfg);
            ConfigureSpatializer();
#if BS_OPENXR
            ConfigureOpenXR();
#endif
            Debug.Log("[BoothSaber] Meta XR configured (passthrough supported, controllers only).");
        }

        /// <summary>Select the Meta XR Audio spatializer (AudioSources set spatialize = true use it).</summary>
        static void ConfigureSpatializer()
        {
            const string plugin = "Meta XR Audio";
            if (System.Array.IndexOf(AudioSettings.GetSpatializerPluginNames(), plugin) < 0)
            {
                Debug.LogWarning("[BoothSaber] Meta XR Audio spatializer not found; is com.meta.xr.sdk.audio installed?");
                return;
            }
            if (AudioSettings.GetSpatializerPluginName() != plugin)
            {
                AudioSettings.SetSpatializerPluginName(plugin);
                Debug.Log("[BoothSaber] Spatializer set to " + plugin);
            }
        }

        public const string CameraRigPrefab = "Packages/com.meta.xr.sdk.core/Prefabs/OVRCameraRig.prefab";

        /// <summary>
        /// The Camera Rig + Passthrough building blocks, placed in the open scene: OVRCameraRig prefab with OVRManager
        /// (floor-level tracking, passthrough on) and an underlay OVRPassthroughLayer. Desktop builds strip it.
        /// </summary>
        public static void EnsureSceneRig()
        {
            if (Object.FindAnyObjectByType<OVRCameraRig>(FindObjectsInactive.Include) != null) return;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CameraRigPrefab);
            GameObject go;
            if (prefab != null) go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            else { go = new GameObject("OVRCameraRig"); go.AddComponent<OVRCameraRig>(); }
            go.name = "[BuildingBlock] Camera Rig";
            var mgr = go.GetComponent<OVRManager>();
            if (mgr == null) mgr = go.AddComponent<OVRManager>();
            mgr.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
            mgr.isInsightPassthroughEnabled = true;
            var pt = go.GetComponent<OVRPassthroughLayer>();
            if (pt == null) pt = go.AddComponent<OVRPassthroughLayer>();
            Debug.Log("[BoothSaber] Meta Camera Rig + Passthrough added to the scene.");
        }

#if BS_OPENXR
        static void ConfigureOpenXR()
        {
            const BuildTargetGroup android = BuildTargetGroup.Android;
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget) || perTarget == null)
            {
                Directory.CreateDirectory("Assets/XR");
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }
            if (!perTarget.HasSettingsForBuildTarget(android)) perTarget.CreateDefaultSettingsForBuildTarget(android);
            if (!perTarget.HasManagerSettingsForBuildTarget(android)) perTarget.CreateDefaultManagerSettingsForBuildTarget(android);
            var general = perTarget.SettingsForBuildTarget(android);
            general.InitManagerOnStart = true;
            XRPackageMetadataStore.AssignLoader(general.Manager, "UnityEngine.XR.OpenXR.OpenXRLoader", android);
            EditorUtility.SetDirty(perTarget);

            FeatureHelpers.RefreshFeatures(android);
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(android);
            if (settings != null)
            {
                foreach (var f in settings.GetFeatures())
                {
                    string n = f.GetType().Name;
                    if (n == "MetaXRFeature" || n == "OculusTouchControllerProfile" || n == "MetaQuestTouchPlusControllerProfile"
                        || n == "MetaXRFoveationFeature") // fixed foveated rendering under OpenXR
                        f.enabled = true;
                }
                EditorUtility.SetDirty(settings);
            }
        }
#endif
    }
}
#endif
