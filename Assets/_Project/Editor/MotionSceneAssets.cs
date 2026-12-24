#if BS_MEDIAPIPE
using BoothSaber.Motion;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BoothSaber.EditorTools
{
    /// <summary>Puts the tracking model into the scene of Windows builds and of play mode; Quest builds never see it.</summary>
    public class MotionSceneAssets : IProcessSceneWithReport
    {
        const string Model = "Packages/com.github.homuler.mediapipe/PackageResources/MediaPipe/holistic_landmarker.bytes";
        public int callbackOrder => 1;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report != null && report.summary.platform != BuildTarget.StandaloneWindows64) return;
            if (scene.path != ProjectSetup.ScenePath) return;
            var go = new GameObject("MotionAssets");
            SceneManager.MoveGameObjectToScene(go, scene);
            var a = go.AddComponent<MotionAssets>();
            a.holistic = AssetDatabase.LoadAssetAtPath<TextAsset>(Model);
            if (!a.holistic) Debug.LogError("[Motion] Tracking model missing: " + Model);
        }
    }
}
#endif
