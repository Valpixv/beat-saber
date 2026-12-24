#if META_XR_SDK
using UnityEngine;

namespace BoothSaber.MetaXR
{
    /// <summary>
    /// Meta Quest specifics: the Camera Rig (OVRCameraRig + OVRManager, floor-level tracking) and the Passthrough
    /// underlay, equivalent to Meta's Camera Rig / Passthrough Building Blocks. The rig is placed in Game.unity by
    /// Tools ▸ Booth Saber ▸ Setup Project (so Meta's Project Setup Tool can check it); if a scene has none, it is
    /// created here at runtime. Also sets refresh rate, CPU/GPU levels and foveation (Quest defaults to 72 Hz).
    /// Only compiled when com.meta.xr.sdk.core is installed.
    /// </summary>
    public class MetaXRPlatform : IXRPlatform
    {
        OVRPassthroughLayer passthrough;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            XRPlatformHooks.Platform = new MetaXRPlatform();
            // Haptics SDK + Meta XR Audio: headset builds only (the desktop/TV build has no controllers to buzz).
            if (Application.platform != RuntimePlatform.Android) return;
#if META_HAPTICS
            XRPlatformHooks.HapticClips = new MetaHapticClips();
#endif
#if META_AUDIO
            XRPlatformHooks.SpatializeSource = src =>
            {
                // Meta XR Audio HRTF on every game sound; room acoustics off (the booth is a real, noisy room).
                var m = src.gameObject.GetComponent<MetaXRAudioSource>();
                if (m == null) m = src.gameObject.AddComponent<MetaXRAudioSource>();
                m.EnableSpatialization = true;
                m.EnableAcoustics = false;
            };
#endif
        }

        public string Name => "meta-xr";

        public bool PassthroughAvailable => passthrough != null && OVRManager.IsInsightPassthroughSupported();

        public bool CreateRig(out Camera camera, out Transform trackingSpace)
        {
            camera = null;
            trackingSpace = null;
            try
            {
                var rig = Object.FindAnyObjectByType<OVRCameraRig>(FindObjectsInactive.Include);
                GameObject go;
                if (rig != null)
                {
                    go = rig.gameObject;
                    go.SetActive(true);
                }
                else
                {
                    go = new GameObject("OVRCameraRig");
                    go.AddComponent<OVRManager>();
                    rig = go.AddComponent<OVRCameraRig>();
                }
                // (Unity "fake null" objects: explicit checks, never ?? on components.)
                var mgr = go.GetComponent<OVRManager>();
                if (mgr == null) mgr = Object.FindAnyObjectByType<OVRManager>();
                if (mgr == null) mgr = go.AddComponent<OVRManager>();
                mgr.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
                mgr.isInsightPassthroughEnabled = true;
                rig.EnsureGameObjectIntegrity();
                passthrough = go.GetComponentInChildren<OVRPassthroughLayer>(true);
                if (passthrough == null) passthrough = go.AddComponent<OVRPassthroughLayer>(); // underlay by default

                camera = rig.centerEyeAnchor.GetComponent<Camera>();
                camera.tag = "MainCamera";
                if (camera.GetComponent<AudioListener>() == null) camera.gameObject.AddComponent<AudioListener>();
                trackingSpace = rig.trackingSpace;
                ApplyPerformance();
                OVRManager.InputFocusAcquired -= ApplyPerformance;
                OVRManager.InputFocusAcquired += ApplyPerformance; // the system can reset it after the menu / sleep
#if META_MRUK
                try { XRPlatformHooks.PlaySpace = new MetaPlaySpace(rig.trackingSpace); }
                catch (System.Exception ex) { Debug.LogWarning("[MetaXR] MRUK unavailable, walls use the one-lane cap: " + ex.Message); }
#endif
                return true;
            }
            catch (System.Exception ex)
            {
                Debug.LogError("[MetaXR] Rig creation failed, falling back to generic XR rig: " + ex);
                return false;
            }
        }

        /// <summary>Desktop / TV mode: the scene's headset rig must not render or listen.</summary>
        public void PrepareDesktop()
        {
            foreach (var rig in Object.FindObjectsByType<OVRCameraRig>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                rig.gameObject.SetActive(false);
        }

        /// <summary>
        /// Quest 3 runs apps at 72 Hz unless they ask. Ask for 90 Hz (-hz overrides; 120 if the content allows),
        /// sustained-high CPU/GPU levels, and high dynamic fixed foveated rendering (sabers live in the centre).
        /// </summary>
        static void ApplyPerformance()
        {
            try
            {
                var display = OVRManager.display;
                if (display != null)
                {
                    float want = CommandLine.GetFloat("-hz", 90f);
                    float best = 0f;
                    var freqs = display.displayFrequenciesAvailable;
                    if (freqs != null) foreach (var f in freqs) if (f <= want + 0.5f && f > best) best = f;
                    if (best > 0f && Mathf.Abs(display.displayFrequency - best) > 0.5f) display.displayFrequency = best;
                    Debug.Log($"[MetaXR] Display {display.displayFrequency:0} Hz (asked {want:0}; available {(freqs == null ? "?" : string.Join("/", freqs))})");
                }
                OVRManager.suggestedCpuPerfLevel = OVRManager.ProcessorPerformanceLevel.SustainedHigh;
                OVRManager.suggestedGpuPerfLevel = OVRManager.ProcessorPerformanceLevel.SustainedHigh;
                if (OVRManager.fixedFoveatedRenderingSupported)
                {
                    OVRManager.foveatedRenderingLevel = OVRManager.FoveatedRenderingLevel.High;
                    OVRManager.useDynamicFoveatedRendering = true;
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[MetaXR] Performance settings failed: " + ex.Message);
            }
        }

        public float RefreshRate
        {
            get { try { return OVRManager.display != null ? OVRManager.display.displayFrequency : 0f; } catch { return 0f; } }
        }

        public void SetPassthrough(bool on)
        {
            if (passthrough != null) passthrough.enabled = on;
        }

        public ILeaderboard CreateOnlineLeaderboard() => XRPlatformHooks.OnlineLeaderboardFactory?.Invoke();
    }
}
#endif
