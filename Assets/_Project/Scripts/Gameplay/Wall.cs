using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// One pooled wall: a faint brand-tinted body (back faces culled, alpha kept low for Quest overdraw), a bright
    /// additive edge frame that carries the shape, and the logo as a watermark. The look follows BrandPack.wallStyle. Position is a pure function of song time, like notes, so walls
    /// stay locked to the dspTime clock.
    /// </summary>
    public class Wall : MonoBehaviour
    {
        public ObstacleData Data { get; private set; }
        public float Front { get; private set; }  // z of the face nearest the player
        public float Back { get; private set; }
        public float Bottom { get; private set; }
        public float Top { get; private set; }
        public float Left => Data.Left;
        public float Right => Data.Right;
        public bool Entered;   // head has been inside (penalty already applied)
        public bool Counted;   // counted towards walls dodged / hit

        // Linear colour space: 7% alpha already reads as a clear tint (20% looked like solid grey).
        public const float BodyAlpha = 0.07f;
        public const float BodyAlphaInside = 0.02f;

        static Material bodyMat, edgeMat, logoMat;
        static Mesh cube, quad;
        Renderer body, logo;
        WallStyle style;
        readonly Renderer[] edges = new Renderer[12];
        readonly Transform[] edgeT = new Transform[12];
        float length;
        Color tint;
        float bodyAlpha = BodyAlpha;

        public static Wall Create(Transform parent)
        {
            cube ??= MeshFactory.Cube(1f);
            if (!bodyMat)
            {
                bodyMat = new Material(Assets.WallShader) { name = "BS_WallBody", renderQueue = 2960 };
            }
            if (!edgeMat)
            {
                edgeMat = Assets.MakeAdditive("BS_WallEdge", Assets.White);
                edgeMat.renderQueue = 2965;
            }
            var go = new GameObject("Wall");
            go.transform.SetParent(parent, false);
            var w = go.AddComponent<Wall>();
            w.body = Part(go.transform, "Body", bodyMat);
            for (int i = 0; i < 12; i++)
            {
                w.edges[i] = Part(go.transform, "Edge" + i, edgeMat);
                w.edgeT[i] = w.edges[i].transform;
            }
            quad ??= MeshFactory.Quad(1f, 1f);
            if (!logoMat) logoMat = Assets.MakeTransparent("BS_WallLogo", Color.white, null, 2963);
            w.logo = Part(go.transform, "Logo", logoMat);
            w.logo.GetComponent<MeshFilter>().sharedMesh = quad;
            go.SetActive(false);
            return w;
        }

        static Renderer Part(Transform parent, string name, Material m)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = cube;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        public void Setup(ObstacleData d, BrandPack brand)
        {
            Color color = brand.WallTint;
            style = brand.wallStyle == WallStyle.Custom && !brand.wallMaterial ? WallStyle.Glass : brand.wallStyle;
            float Edge = style == WallStyle.NeonFrame ? 0.045f : 0.025f;
            Data = d;
            Entered = Counted = false;
            tint = color;
            Bottom = Cfg.WallBottom(d);
            Top = Cfg.WallTop(d);
            length = Mathf.Max(0.05f, (d.endTime - d.time) * Cfg.NoteSpeed);
            float w = Mathf.Max(0.05f, d.Right - d.Left), h = Mathf.Max(0.05f, Top - Bottom);

            body.transform.localScale = new Vector3(w, h, length);
            body.transform.localPosition = Vector3.zero;
            // 4 edges along Z, 4 across X (front/back, top/bottom), 4 vertical (front/back, left/right).
            float hx = w * 0.5f, hy = h * 0.5f, hz = length * 0.5f;
            int k = 0;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    SetEdge(k++, new Vector3(sx * hx, sy * hy, 0), new Vector3(Edge, Edge, length));
            for (int sz = -1; sz <= 1; sz += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    SetEdge(k++, new Vector3(0, sy * hy, sz * hz), new Vector3(w, Edge, Edge));
            for (int sz = -1; sz <= 1; sz += 2)
                for (int sx = -1; sx <= 1; sx += 2)
                    SetEdge(k++, new Vector3(sx * hx, 0, sz * hz), new Vector3(Edge, h, Edge));

            bodyAlpha = BodyAlpha;
            body.sharedMaterial = style == WallStyle.Custom ? brand.wallMaterial : bodyMat;
            if (style == WallStyle.Custom) body.SetPropertyBlock(null);
            body.enabled = true;

            // A logo without transparency would be a square stuck on the glass.
            var tex = brand.logo;
            bool mark = brand.wallLogo && tex && UnityEngine.Experimental.Rendering.GraphicsFormatUtility.HasAlphaChannel(tex.graphicsFormat);
            logo.gameObject.SetActive(mark);
            if (mark)
            {
                logoMat.mainTexture = tex;
                var fit = Assets.FitLogo(tex, 1f);
                float s = Mathf.Min(w * 0.7f / fit.x, h * 0.7f / fit.y, 1.1f);
                logo.transform.localScale = new Vector3(fit.x * s, fit.y * s, 1f);
                logo.transform.localPosition = new Vector3(0, 0, -hz - 0.004f);
            }
            ApplyColors(1f);
        }

        void SetEdge(int i, Vector3 pos, Vector3 scale)
        {
            edgeT[i].localPosition = pos;
            edgeT[i].localScale = scale;
        }

        public void UpdatePose(float songTime)
        {
            // Same travel as notes: the front face reaches the hit plane on the wall's beat.
            Front = Cfg.HitZ + (Data.time - songTime) * Cfg.NoteSpeed;
            Back = Front + length;
            float cx = (Data.Left + Data.Right) * 0.5f;
            transform.position = new Vector3(cx, (Bottom + Top) * 0.5f, Front + length * 0.5f);
        }

        /// <summary>Fade the body while the head is inside (less overdraw, and the dim effect is the feedback).</summary>
        public void SetHeadInside(bool inside)
        {
            float target = inside ? BodyAlphaInside : BodyAlpha;
            if (Mathf.Approximately(target, bodyAlpha)) return;
            bodyAlpha = target;
            ApplyColors(inside ? 0.5f : 1f);
        }

        void ApplyColors(float edgeBoost)
        {
            bool inside = bodyAlpha < BodyAlpha;
            if (style == WallStyle.Custom) body.enabled = !inside; // the company's own material keeps its look
            else BrandColor.Apply(body, new Color(tint.r, tint.g, tint.b, style == WallStyle.NeonFrame ? bodyAlpha * 0.3f : bodyAlpha));
            if (logo.gameObject.activeSelf) BrandColor.Apply(logo, new Color(1f, 1f, 1f, inside ? 0f : 0.22f));
            var e = new Color(Mathf.Lerp(tint.r, 1f, 0.35f), Mathf.Lerp(tint.g, 1f, 0.35f), Mathf.Lerp(tint.b, 1f, 0.35f), 0.9f * edgeBoost);
            for (int i = 0; i < edges.Length; i++) BrandColor.Apply(edges[i], e);
        }

        /// <summary>Axis-aligned bounds (world = tracking space after recenter).</summary>
        public Bounds Box => new Bounds(
            new Vector3((Data.Left + Data.Right) * 0.5f, (Bottom + Top) * 0.5f, Front + length * 0.5f),
            new Vector3(Data.Right - Data.Left, Top - Bottom, length));
    }
}
