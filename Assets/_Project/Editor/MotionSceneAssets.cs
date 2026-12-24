using BoothSaber.Motion;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BoothSaber.EditorTools
{
    /// <summary>Puts the tracking models into the scene of Windows builds and of play mode; Quest builds never see it.</summary>
    public class MotionSceneAssets : IProcessSceneWithReport
    {
        const string Folder = "Assets/_Project/Motion/";
        public int callbackOrder => 1;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report != null && report.summary.platform != BuildTarget.StandaloneWindows64) return;
            if (scene.path != ProjectSetup.ScenePath) return;
            var go = new GameObject("MotionAssets");
            SceneManager.MoveGameObjectToScene(go, scene);
            var a = go.AddComponent<MotionAssets>();
            a.finder = AssetDatabase.LoadAssetAtPath<TextAsset>(Folder + "person_finder.bytes");
            a.pose = AssetDatabase.LoadAssetAtPath<TextAsset>(Folder + "rtmpose_s.bytes");
            if (!a.finder || !a.pose) Debug.LogError("[Motion] Tracking model missing in " + Folder);
        }
    }
}
