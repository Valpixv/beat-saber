using UnityEngine;

namespace BoothSaber.Motion
{
    /// <summary>
    /// Carries the tracking model into PC builds. The build step adds it to the scene of Windows builds only
    /// (Editor/MotionSceneAssets), so the Quest APK never contains it.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class MotionAssets : MonoBehaviour
    {
        /// <summary>MediaPipe's holistic_landmarker: body, then both hands.</summary>
        public TextAsset holistic;

        // From the scene object, not a RuntimeInitializeOnLoadMethod: Unity left this assembly out of that list in builds.
        void Awake()
        {
            XRPlatformHooks.BodyTrackerFactory = host =>
            {
                if (!holistic) { Debug.LogError("[Motion] The tracking model is missing from this build."); return null; }
                var t = host.AddComponent<WebcamBodyTracker>();
                t.Begin(holistic.bytes);
                return t;
            };
        }
    }
}
