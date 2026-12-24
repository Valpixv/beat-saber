using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace BoothSaber
{
    /// <summary>
    /// TV / laptop picture only: bloom on everything brighter than white, and a light vignette. Quest never gets it
    /// (full-screen passes cost too much there), its glow comes from the additive halos. No tone mapping on purpose:
    /// it shifts brand colours and greys out white logos.
    /// </summary>
    public static class PostFx
    {
        const float Glow = 0.75f;
        static Bloom bloom;
        static ChromaticAberration fringe;
        static LensDistortion lens;
        static ColorAdjustments tone;

        /// <summary>
        /// The picture's answer to a hit. kick 0..1.3: glow swells, colours split at the edges, the lens bulges.
        /// burst 0..1: the colours surge.
        /// </summary>
        public static void Punch(float kick, float burst)
        {
            if (!bloom) return;
            kick = Mathf.Clamp(kick, 0f, 1.5f);
            bloom.intensity.value = Glow + 0.8f * kick + 0.5f * burst;
            fringe.intensity.value = Mathf.Min(1f, 0.45f * kick);
            lens.intensity.value = -0.2f * kick;
            lens.scale.value = 1f + 0.05f * kick;
            tone.active = kick > 0.02f || burst > 0.01f;
            tone.saturation.value = 45f * burst;
            tone.postExposure.value = 0.12f * kick + 0.2f * burst;
        }

        public static void Enable(Camera cam)
        {
            if (!cam || CommandLine.Has("-nopost")) return;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) return;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            cam.allowHDR = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            bloom = profile.Add<Bloom>();
            bloom.threshold.Override(urp.supportsHDR ? 1.05f : 0.85f);
            bloom.intensity.Override(Glow);
            bloom.scatter.Override(0.62f);
            var vig = profile.Add<Vignette>();
            vig.intensity.Override(0.22f);
            vig.smoothness.Override(0.5f);
            fringe = profile.Add<ChromaticAberration>();
            fringe.intensity.Override(0f);
            lens = profile.Add<LensDistortion>();
            lens.intensity.Override(0f);
            lens.scale.Override(1f);
            tone = profile.Add<ColorAdjustments>();
            tone.saturation.Override(0f);
            tone.postExposure.Override(0f);
            tone.active = false;
            var go = new GameObject("PostFx");
            go.transform.SetParent(cam.transform, false);
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.sharedProfile = profile;
            Debug.Log("[PostFx] Bloom on (HDR " + (urp.supportsHDR ? "on" : "off") + ")");
        }
    }
}
