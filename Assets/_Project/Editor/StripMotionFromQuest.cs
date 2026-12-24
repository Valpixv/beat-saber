using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;

namespace BoothSaber.EditorTools
{
    /// <summary>
    /// Motion mode is PC only, but its AI package ships its shaders in a Resources folder, which Unity adds to every
    /// build. This leaves them out of the Quest app (smaller APK, much faster build).
    /// </summary>
    public class StripMotionFromQuest : IPreprocessComputeShaders, IPreprocessShaders
    {
        public int callbackOrder => 0;

        static bool Drop(Object shader) => EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android
            && AssetDatabase.GetAssetPath(shader).StartsWith("Packages/com.unity.ai.inference/");

        public void OnProcessComputeShader(ComputeShader shader, string kernelName, IList<ShaderCompilerData> data) { if (Drop(shader)) data.Clear(); }
        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data) { if (Drop(shader)) data.Clear(); }
    }
}
