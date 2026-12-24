#if META_XR_SDK
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BoothSaber.EditorTools
{
    /// <summary>
    /// The Meta camera rig in Game.unity is for the Quest build only: the PC Motion / desktop build gets the scene
    /// without it (the game builds its own TV camera). Play mode in the editor keeps it; the game switches it off
    /// when no headset is running.
    /// </summary>
    public class StripHeadsetRig : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || report.summary.platform == BuildTarget.Android) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var rig in root.GetComponentsInChildren<OVRCameraRig>(true))
                    if (rig) Object.DestroyImmediate(rig.gameObject);
        }
    }
}
#endif
