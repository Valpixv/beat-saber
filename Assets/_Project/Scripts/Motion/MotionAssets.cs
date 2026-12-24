using UnityEngine;

namespace BoothSaber.Motion
{
    /// <summary>
    /// Carries the tracking models into PC builds. The build step adds it to the scene of Windows builds only
    /// (Editor/MotionSceneAssets), so the Quest APK never contains it.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class MotionAssets : MonoBehaviour
    {
        /// <summary>YOLOX finds the player, RTMPose measures the arms.</summary>
        public TextAsset finder, pose;

        // From the scene object, not a RuntimeInitializeOnLoadMethod: Unity left this assembly out of that list in builds.
        void Awake()
        {
            XRPlatformHooks.BodyTrackerFactory = host =>
            {
                if (!finder || !pose) { Debug.LogError("[Motion] A tracking model is missing from this build."); return null; }
                var t = host.AddComponent<WebcamBodyTracker>();
                t.Begin(finder.bytes, pose.bytes);
                return t;
            };
        }
    }
}
