using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// The ribbon a blade leaves behind: the surface swept in the last 0.1 s, smoothed between frames so fast swings
    /// are curves instead of polygons, with a white-hot edge along the tip's path. A hit makes it longer, wider and
    /// brighter, and it hangs in the air while the hit is frozen. One mesh in world space, no allocation per frame.
    /// </summary>
    public class SaberTrail : MonoBehaviour
    {
        const int Samples = 36;
        const int Smooth = 3;         // ribbon steps between two samples
        const int Cols = 4;           // faded inner edge, body, hot edge, sharp outer edge
        const float Life = 0.1f, HitLife = 0.19f;
        const float From = 0.45f, HitFrom = 0.15f; // the ribbon starts this far up the blade

        readonly Vector3[] foot = new Vector3[Samples], outer = new Vector3[Samples];
        readonly float[] times = new float[Samples];
        int head, count;
        const int Rows = Samples * Smooth + 1;
        readonly Vector3[] verts = new Vector3[Rows * Cols];
        readonly Color32[] cols = new Color32[Rows * Cols];
        Mesh mesh;
        GameObject go;
        MeshRenderer rend;
        Color colour = Color.white;
        float boost;

        public static SaberTrail Create(GameObject saber, Material mat)
        {
            var t = saber.AddComponent<SaberTrail>();
            t.mesh = new Mesh { name = "SaberTrail" };
            t.mesh.MarkDynamic();
            var tri = new int[(Rows - 1) * (Cols - 1) * 6];
            var uv = new Vector2[t.verts.Length];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(0.5f, 0.5f);
            int k = 0;
            for (int r = 0; r < Rows - 1; r++)
                for (int c = 0; c < Cols - 1; c++)
                {
                    int a = r * Cols + c, b = a + Cols;
                    tri[k++] = a; tri[k++] = a + 1; tri[k++] = b; tri[k++] = b; tri[k++] = a + 1; tri[k++] = b + 1;
                }
            t.mesh.vertices = t.verts;
            t.mesh.uv = uv;
            t.mesh.colors32 = t.cols;
            t.mesh.triangles = tri;
            t.mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
            // Not under the saber: the ribbon stays where the blade was, whatever the hand does next.
            t.go = new GameObject("Trail_" + saber.name);
            t.go.AddComponent<MeshFilter>().sharedMesh = t.mesh;
            t.rend = t.go.AddComponent<MeshRenderer>();
            t.rend.sharedMaterial = mat;
            t.rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            t.rend.receiveShadows = false;
            t.rend.enabled = false;
            return t;
        }

        public void SetColor(Color c) => colour = c;

        /// <summary>A hit: longer, wider, brighter for a moment (power 0..1).</summary>
        public void Boost(float power) => boost = Mathf.Max(boost, Mathf.Clamp01(power));

        public void Clear()
        {
            count = 0;
            if (rend) rend.enabled = false;
        }

        /// <summary>Called by the saber once per frame, after it has moved.</summary>
        public void Add(Vector3 b, Vector3 tip)
        {
            head = (head + 1) % Samples;
            times[head] = Time.time;
            if (count < Samples) count++;
            foot[head] = b; outer[head] = tip;
        }

        int At(int age) => (head - Mathf.Min(age, count - 1) + Samples * 2) % Samples;

        void LateUpdate()
        {
            if (!rend) return;
            boost = Mathf.MoveTowards(boost, 0f, Time.deltaTime * 2.4f);
            float now = Time.time, life = Mathf.Lerp(Life, HitLife, boost), from = Mathf.Lerp(From, HitFrom, boost);
            int live = 0;
            while (live < count && now - times[At(live)] <= life) live++;
            // A blade at rest leaves no ribbon.
            if (live < 2 || (outer[At(0)] - outer[At(live - 1)]).sqrMagnitude < 0.0016f) { rend.enabled = false; return; }

            Color hot = Color.Lerp(colour, Color.white, 0.55f + 0.35f * boost);
            float bright = 0.62f + 0.38f * boost;
            for (int r = 0; r < Rows; r++)
            {
                float f = Mathf.Min((float)r / Smooth, live - 1);
                int i = Mathf.Min((int)f, live - 2);
                float u = f - i;
                int p0 = At(Mathf.Max(i - 1, 0)), p1 = At(i), p2 = At(i + 1), p3 = At(Mathf.Min(i + 2, live - 1));
                float k = Mathf.Clamp01(1f - Mathf.Lerp(now - times[p1], now - times[p2], u) / life);
                Vector3 o = Spline(outer[p0], outer[p1], outer[p2], outer[p3], u);
                Vector3 b = Spline(foot[p0], foot[p1], foot[p2], foot[p3], u);
                // Tapers towards the tip's path as it gets older.
                Vector3 n = Vector3.Lerp(o, Vector3.LerpUnclamped(b, o, from), 0.25f + 0.75f * k);
                int v = r * Cols;
                float a = bright * k * k;
                verts[v] = n; cols[v] = Tint(colour, 0f);
                verts[v + 1] = Vector3.LerpUnclamped(n, o, 0.62f); cols[v + 1] = Tint(colour, a * 0.55f);
                verts[v + 2] = Vector3.LerpUnclamped(n, o, 0.93f); cols[v + 2] = Tint(hot, a);
                verts[v + 3] = o; cols[v + 3] = Tint(hot, a * 0.35f);
            }
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            rend.enabled = true;
        }

        static Color32 Tint(Color c, float a) { c.a = a; return c; }

        static Vector3 Spline(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t));
        }

        void OnDestroy()
        {
            if (go) Destroy(go);
            if (mesh) Destroy(mesh);
        }
    }
}
