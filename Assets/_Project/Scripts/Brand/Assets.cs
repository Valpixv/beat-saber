using System.Collections.Generic;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>Shared runtime materials/textures/meshes, created once (shaders live in Resources so builds include them).</summary>
    public static class Assets
    {
        static Material lit, additive, transparent, white, cutFace;
        static Texture2D softDot, ring, white1;
        static Font font;

        public static Shader LitShader => Find("BoothSaber/Lit", "Unlit/Color");
        public static Shader AdditiveShader => Find("BoothSaber/Additive", "Particles/Standard Unlit");
        public static Shader TransparentShader => Find("BoothSaber/Transparent", "Unlit/Transparent");

        static Shader Find(string name, string fallback)
        {
            var s = Shader.Find(name);
            if (s == null) { Debug.LogError("[Assets] Missing shader " + name); s = Shader.Find(fallback); }
            return s;
        }

        public static Material Lit => lit ? lit : (lit = new Material(LitShader) { name = "BS_Lit" });
        public static Material Additive => additive ? additive : (additive = new Material(AdditiveShader) { name = "BS_Additive", mainTexture = SoftDot });
        public static Material Transparent => transparent ? transparent : (transparent = new Material(TransparentShader) { name = "BS_Transparent" });
        public static Material WhiteGlow => white ? white : (white = MakeLit("BS_WhiteGlow", Color.white, 0.6f));
        /// <summary>The molten inside of a cut block.</summary>
        public static Material CutFace => cutFace ? cutFace : (cutFace = new Material(Fx("CutFace")) { name = "BS_CutFace" });

        public static Material MakeLit(string name, Color c, float emission, Texture tex = null)
        {
            var m = new Material(LitShader) { name = name };
            m.SetColor("_Color", c);
            m.SetFloat("_Emission", emission);
            if (tex) m.mainTexture = tex;
            return m;
        }

        public static Material MakeAdditive(string name, Texture tex, int queue = 3000)
        {
            return new Material(AdditiveShader) { name = name, mainTexture = tex, renderQueue = queue };
        }

        public static Material MakeTransparent(string name, Color c, Texture tex = null, int queue = 3000)
        {
            var m = new Material(TransparentShader) { name = name, renderQueue = queue };
            m.SetColor("_Color", c);
            if (tex) m.mainTexture = tex;
            return m;
        }

        public static Font Font => font ? font : (font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        public static Texture2D White
        {
            get
            {
                if (white1) return white1;
                white1 = new Texture2D(2, 2) { name = "white" };
                white1.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
                white1.Apply();
                return white1;
            }
        }

        public static Texture2D SoftDot => softDot ? softDot : (softDot = Radial("softdot", 64, d => Mathf.Pow(Mathf.Clamp01(1f - d), 2f)));

        /// <summary>One of the hit-effect shaders (Resources/Shaders/BoothSaber&lt;name&gt;).</summary>
        public static Shader Fx(string name) => Find("BoothSaber/" + name, "BoothSaber/Additive");

        static Texture2D star;
        /// <summary>Four-pointed sparkle.</summary>
        public static Texture2D Star
        {
            get
            {
                if (star) return star;
                const int n = 128;
                star = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "star", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = Mathf.Abs((x + 0.5f) / n * 2f - 1f), dy = Mathf.Abs((y + 0.5f) / n * 2f - 1f), d = Mathf.Sqrt(dx * dx + dy * dy);
                        float rays = Mathf.Max(Mathf.Clamp01(1f - dx) * Mathf.Exp(-dy * 34f), Mathf.Clamp01(1f - dy) * Mathf.Exp(-dx * 34f));
                        float a = Mathf.Clamp01(rays * rays * 1.4f + Mathf.Exp(-d * d * 60f) + 0.25f * Mathf.Pow(Mathf.Clamp01(1f - d), 3f));
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                    }
                star.SetPixels32(px);
                star.Apply(true);
                return star;
            }
        }

        public static Texture2D Ring => ring ? ring : (ring = Radial("ring", 128, d => Mathf.Clamp01(1f - Mathf.Abs(d - 0.85f) / 0.12f) * (d < 1f ? 1f : 0f)));

        public static Texture2D Radial(string name, int n, System.Func<float, float> f)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = f(Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * n + x] = new Color(1, 1, 1, a);
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>CPU-readable copy of any texture via the GPU, so brand logos don't need Read/Write enabled.</summary>
        public static Texture2D ReadableCopy(Texture2D src)
        {
            if (src == null) return null;
            if (src.isReadable) return src;
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var copy = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            copy.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return copy;
        }

        static Texture2D emblem;
        /// <summary>Stand-in logo for brands without one: ring + diamond.</summary>
        public static Texture2D DefaultEmblem
        {
            get
            {
                if (emblem) return emblem;
                const int n = 256;
                emblem = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "DefaultEmblem", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                        float ringD = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - 0.82f) - 0.1f;
                        float diamond = (Mathf.Abs(dx) + Mathf.Abs(dy) - 0.45f) * 0.707f;
                        float a = Mathf.Clamp01(0.5f - Mathf.Min(ringD, diamond) * n * 0.5f);
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                    }
                emblem.SetPixels32(px);
                emblem.Apply(true);
                return emblem;
            }
        }

        public static Shader BlockShader => Find("BoothSaber/Block", "BoothSaber/Lit");
        public static Shader BladeShader => Find("BoothSaber/Blade", "BoothSaber/Lit");
        public static Shader HaloShader => Find("BoothSaber/Halo", "BoothSaber/Additive");
        public static Shader EnvShader => Find("BoothSaber/Env", "BoothSaber/Additive");
        public static Shader FloorShader => Find("BoothSaber/Floor", "BoothSaber/Transparent");
        public static Shader LedShader => Find("BoothSaber/LedWall", "BoothSaber/Lit");
        public static Shader WallShader => Find("BoothSaber/Wall", "BoothSaber/Transparent");

        /// <summary>Material for the default logo block. The logo is sampled directly, so it stays as sharp as its texture.</summary>
        public static Material MakeBlock(string name, Texture2D logo, bool trueColours)
        {
            var tex = logo ? logo : DefaultEmblem;
            var m = new Material(BlockShader) { name = name, mainTexture = tex };
            // A logo without transparency would print as a white square when tinted, so it always keeps its colours.
            bool opaque = logo && !UnityEngine.Experimental.Rendering.GraphicsFormatUtility.HasAlphaChannel(logo.graphicsFormat);
            m.SetFloat("_LogoTrue", trueColours || opaque ? 1f : 0f);
            m.SetVector("_LogoFit", FitLogo(tex, 0.62f));
            return m;
        }

        /// <summary>Width and height (0..1) of a logo scaled to fit a square of the given size, keeping its shape.</summary>
        public static Vector2 FitLogo(Texture tex, float size)
        {
            float aspect = tex && tex.height > 0 ? (float)tex.width / tex.height : 1f;
            return aspect >= 1f ? new Vector2(size, size / aspect) : new Vector2(size * aspect, size);
        }
    }

    /// <summary>Procedural, readable meshes (readable so the runtime slicer can cut them).</summary>
    public static class MeshFactory
    {
        /// <summary>Cube with per-face normals. Front/back faces (±Z) map to the atlas left half, sides to the right half.</summary>
        public static Mesh Cube(float size)
        {
            float h = size * 0.5f;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            void Face(Vector3 normal, Vector3 up, bool side)
            {
                Vector3 right = Vector3.Cross(up, normal);
                int i = v.Count;
                Vector3 c = normal * h;
                v.Add(c + (-right - up) * h); v.Add(c + (-right + up) * h); v.Add(c + (right + up) * h); v.Add(c + (right - up) * h);
                for (int k = 0; k < 4; k++) n.Add(normal);
                float u0 = side ? 0.5f : 0f, u1 = side ? 1f : 0.5f;
                uv.Add(new Vector2(u0, 0)); uv.Add(new Vector2(u0, 1)); uv.Add(new Vector2(u1, 1)); uv.Add(new Vector2(u1, 0));
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            Face(Vector3.back, Vector3.up, false);
            Face(Vector3.forward, Vector3.up, false);
            Face(Vector3.left, Vector3.up, true);
            Face(Vector3.right, Vector3.up, true);
            Face(Vector3.up, Vector3.forward, true);
            Face(Vector3.down, Vector3.back, true);
            var m = new Mesh { name = "NoteCube" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            FixWinding(m);
            return m;
        }

        /// <summary>
        /// Block with chamfered edges. Flat faces carry the logo (UV.x 0..0.5 front/back, 0.5..1 sides); chamfers map
        /// to the UV border, which the block shader draws as glowing edges.
        /// </summary>
        public static Mesh BevelCube(float size, float bevel)
        {
            float h = size * 0.5f, k = h - bevel;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            void Quad4(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                for (int q = 0; q < 4; q++) n.Add(normal);
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            Vector3[] normals = { Vector3.back, Vector3.forward, Vector3.left, Vector3.right, Vector3.up, Vector3.down };
            foreach (var nn in normals)
            {
                Vector3 up = Mathf.Abs(nn.y) > 0.5f ? new Vector3(0, 0, nn.y) : Vector3.up;
                Vector3 right = Vector3.Cross(nn, up); // to the viewer's right, so logos aren't mirrored
                Quad4(nn * h + (-right - up) * k, nn * h + (-right + up) * k, nn * h + (right + up) * k, nn * h + (right - up) * k, nn);
                float u0 = Mathf.Abs(nn.z) > 0.5f ? 0f : 0.5f, lo = bevel / size, hi = 1f - lo;
                uv.Add(new Vector2(u0 + lo * 0.5f, lo)); uv.Add(new Vector2(u0 + lo * 0.5f, hi));
                uv.Add(new Vector2(u0 + hi * 0.5f, hi)); uv.Add(new Vector2(u0 + hi * 0.5f, lo));
            }
            Vector3[] ax = { Vector3.right, Vector3.up, Vector3.forward };
            for (int e = 0; e < 3; e++)
                for (int sa = -1; sa <= 1; sa += 2)
                    for (int sb = -1; sb <= 1; sb += 2)
                    {
                        Vector3 a = ax[e] * sa, b = ax[(e + 1) % 3] * sb, c = ax[(e + 2) % 3];
                        Quad4(a * h + b * k - c * k, a * h + b * k + c * k, a * k + b * h + c * k, a * k + b * h - c * k, (a + b).normalized);
                        for (int q = 0; q < 4; q++) uv.Add(new Vector2(0.52f, 0.02f));
                    }
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        int i = v.Count;
                        v.Add(new Vector3(sx * h, sy * k, sz * k)); v.Add(new Vector3(sx * k, sy * h, sz * k)); v.Add(new Vector3(sx * k, sy * k, sz * h));
                        for (int q = 0; q < 3; q++) { n.Add(new Vector3(sx, sy, sz).normalized); uv.Add(new Vector2(0.52f, 0.02f)); }
                        tri.Add(i); tri.Add(i + 1); tri.Add(i + 2);
                    }
            var m = new Mesh { name = "LogoBlock" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            FixWinding(m);
            return m;
        }

        /// <summary>Glowing cage (12 thin bars) that carries the hand colour around a model kept in its own colours.</summary>
        public static Mesh Frame(float size, float bar)
        {
            var cube = Cube(1f);
            var parts = new List<(Mesh, Matrix4x4)>();
            float h = size * 0.5f;
            for (int e = 0; e < 3; e++)
                for (int sa = -1; sa <= 1; sa += 2)
                    for (int sb = -1; sb <= 1; sb += 2)
                    {
                        Vector3 p = Vector3.zero, s = Vector3.one * bar;
                        p[(e + 1) % 3] = sa * h; p[(e + 2) % 3] = sb * h; s[e] = size + bar;
                        parts.Add((cube, Matrix4x4.TRS(p, Quaternion.identity, s)));
                    }
            var m = Combine("BlockFrame", parts.ToArray());
            if (Application.isPlaying) Object.Destroy(cube); else Object.DestroyImmediate(cube);
            return m;
        }

        /// <summary>Direction mark: a wide V band facing -Z and pointing +Y, with its tip at y = 0.</summary>
        public static Mesh Chevron(float width, float rise, float thickness)
        {
            float w = width * 0.5f;
            var m = new Mesh { name = "Chevron" };
            m.vertices = new[]
            {
                new Vector3(-w, -rise, 0), new Vector3(0, 0, 0), new Vector3(0, -thickness, 0), new Vector3(-w, -rise - thickness, 0),
                new Vector3(w, -rise, 0), new Vector3(w, -rise - thickness, 0)
            };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.uv = new Vector2[6];
            m.triangles = new[] { 0, 1, 2, 0, 2, 3, 1, 4, 5, 1, 5, 2 };
            FixWinding(m);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Flat ring facing -Z ("cut from any side" mark).</summary>
        public static Mesh Annulus(float inner, float outer, int seg = 32)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = 2 * Mathf.PI * i / seg;
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                v.Add(d * inner); v.Add(d * outer); n.Add(Vector3.back); n.Add(Vector3.back);
                if (i == seg) break;
                int k = i * 2;
                t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k + 2); t.Add(k + 1); t.Add(k + 3);
            }
            var m = new Mesh { name = "Annulus" };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0);
            FixWinding(m);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Ensure every triangle faces along its vertex normal (Unity: clockwise = front).</summary>
        public static void FixWinding(Mesh m)
        {
            var v = m.vertices; var n = m.normals; var t = m.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 fn = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(fn, n[t[i]]) < 0) { int tmp = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = tmp; }
            }
            m.triangles = t;
        }

        /// <summary>Splinter for shard particles: a unit double pyramid with flat faces.</summary>
        public static Mesh Shard()
        {
            Vector3[] mid = { new Vector3(-0.5f, -0.1f, 0), new Vector3(0.05f, 0.5f, 0), new Vector3(0.5f, -0.3f, 0) };
            Vector3 a = new Vector3(0, 0, -0.5f), b = new Vector3(0.1f, 0.05f, 0.5f);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < 6; i++)
            {
                Vector3 p = mid[i % 3], q = mid[(i + 1) % 3], tip = i < 3 ? a : b;
                Vector3 fn = Vector3.Cross(q - p, tip - p).normalized;
                if (Vector3.Dot(fn, (p + q + tip) / 3f) < 0f) fn = -fn;
                for (int k = 0; k < 3; k++) { t.Add(v.Count); v.Add(k == 0 ? p : k == 1 ? q : tip); n.Add(fn); }
            }
            var m = new Mesh { name = "Shard" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, new Vector2[v.Count]); m.SetTriangles(t, 0);
            FixWinding(m);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Flat arrow (triangle) facing -Z, pointing +Y.</summary>
        public static Mesh Arrow(float width, float height)
        {
            var m = new Mesh { name = "Arrow" };
            m.vertices = new[] { new Vector3(-width / 2, 0, 0), new Vector3(0, height, 0), new Vector3(width / 2, 0, 0) };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back };
            m.uv = new[] { Vector2.zero, new Vector2(0.5f, 1), Vector2.right };
            m.triangles = new[] { 0, 1, 2 };
            FixWinding(m);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Quad in XY facing -Z.</summary>
        public static Mesh Quad(float w, float h)
        {
            var m = new Mesh { name = "Quad" };
            m.vertices = new[] { new Vector3(-w / 2, -h / 2, 0), new Vector3(-w / 2, h / 2, 0), new Vector3(w / 2, h / 2, 0), new Vector3(w / 2, -h / 2, 0) };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            FixWinding(m);
            m.RecalculateBounds();
            return m;
        }

        public static Mesh Sphere(float radius, int lat = 12, int lon = 16)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i <= lat; i++)
            {
                float th = Mathf.PI * i / lat;
                for (int j = 0; j <= lon; j++)
                {
                    float ph = 2 * Mathf.PI * j / lon;
                    var d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    v.Add(d * radius); n.Add(d); uv.Add(new Vector2((float)j / lon, (float)i / lat));
                }
            }
            for (int i = 0; i < lat; i++)
                for (int j = 0; j < lon; j++)
                {
                    int a = i * (lon + 1) + j, b = a + lon + 1;
                    t.Add(a); t.Add(b); t.Add(a + 1); t.Add(a + 1); t.Add(b); t.Add(b + 1);
                }
            var m = new Mesh { name = "Sphere" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            FixWinding(m);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Cylinder along +Z from 0 to length, used for saber handle/blade, bomb spikes and light beams (no caps).</summary>
        public static Mesh Cylinder(float r0, float r1, float length, int seg = 12, bool caps = true)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int j = 0; j <= seg; j++)
            {
                float a = 2 * Mathf.PI * j / seg;
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                v.Add(d * r0); n.Add(d); uv.Add(new Vector2((float)j / seg, 0));
                v.Add(d * r1 + Vector3.forward * length); n.Add(d); uv.Add(new Vector2((float)j / seg, 1));
            }
            for (int j = 0; j < seg; j++)
            {
                int a = j * 2;
                t.Add(a); t.Add(a + 1); t.Add(a + 2); t.Add(a + 2); t.Add(a + 1); t.Add(a + 3);
            }
            // caps
            void Cap(float z, float r, Vector3 normal)
            {
                int c = v.Count;
                v.Add(new Vector3(0, 0, z)); n.Add(normal); uv.Add(new Vector2(0.5f, 0.5f));
                for (int j = 0; j <= seg; j++)
                {
                    float a = 2 * Mathf.PI * j / seg;
                    v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z)); n.Add(normal); uv.Add(new Vector2(0.5f, 0.5f));
                }
                for (int j = 0; j < seg; j++) { t.Add(c); t.Add(c + 1 + j); t.Add(c + 2 + j); }
            }
            if (caps && r0 > 0) Cap(0, r0, Vector3.back);
            if (caps && r1 > 0) Cap(length, r1, Vector3.forward);
            var m = new Mesh { name = "Cylinder" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            FixWinding(m);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Merge meshes (with transforms) into one, to keep draw calls down.</summary>
        public static Mesh Combine(string name, params (Mesh mesh, Matrix4x4 m)[] parts)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            foreach (var (mesh, mat) in parts)
            {
                int off = v.Count;
                var mv = mesh.vertices; var mn = mesh.normals; var mu = mesh.uv;
                for (int i = 0; i < mv.Length; i++)
                {
                    v.Add(mat.MultiplyPoint3x4(mv[i]));
                    n.Add(mat.MultiplyVector(mn[i]).normalized);
                    uv.Add(i < mu.Length ? mu[i] : Vector2.zero);
                }
                foreach (var idx in mesh.triangles) t.Add(idx + off);
            }
            var r = new Mesh { name = name };
            r.SetVertices(v); r.SetNormals(n); r.SetUVs(0, uv); r.SetTriangles(t, 0);
            r.RecalculateBounds();
            return r;
        }
    }
}
