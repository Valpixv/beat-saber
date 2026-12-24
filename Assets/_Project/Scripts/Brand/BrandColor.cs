using UnityEngine;

namespace BoothSaber
{
    /// <summary>Tints renderers through a MaterialPropertyBlock (no duplicated materials).</summary>
    public class BrandColor : MonoBehaviour
    {
        public Renderer[] targets;
        static MaterialPropertyBlock mpb;
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionId = Shader.PropertyToID("_Emission");

        public void SetColor(Color c, float emission = -1f)
        {
            if (targets == null) targets = GetComponentsInChildren<Renderer>(true);
            mpb ??= new MaterialPropertyBlock();
            foreach (var r in targets)
            {
                if (!r) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetColor(ColorId, c);
                mpb.SetColor(BaseColorId, c);
                if (emission >= 0f) mpb.SetFloat(EmissionId, emission);
                r.SetPropertyBlock(mpb);
            }
        }

        static readonly int LogoRotId = Shader.PropertyToID("_LogoRot");

        /// <summary>Keep the block's front logo upright however the block is turned (degrees).</summary>
        public void SetLogoRotation(float degrees)
        {
            if (targets == null) return;
            mpb ??= new MaterialPropertyBlock();
            foreach (var r in targets)
            {
                if (!r) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetFloat(LogoRotId, degrees * Mathf.Deg2Rad);
                r.SetPropertyBlock(mpb);
            }
        }

        public static void Apply(Renderer r, Color c, float emission = -1f)
        {
            mpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetColor(ColorId, c);
            mpb.SetColor(BaseColorId, c);
            if (emission >= 0f) mpb.SetFloat(EmissionId, emission);
            r.SetPropertyBlock(mpb);
        }
    }
}
