using System.Collections.Generic;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// The place the game happens in. Three presets built from code in the brand's colours (or the brand's own prefab),
    /// all pulsing with the beat and getting brighter with the combo. In the passthrough view only the lane guides show.
    /// The beat goes to every shader through three global numbers, so nothing is updated per object.
    /// </summary>
    public class ArenaEnvironment : MonoBehaviour
    {
        static readonly int PhaseId = Shader.PropertyToID("_BSPhase"), BeatId = Shader.PropertyToID("_BSBeat"), EnergyId = Shader.PropertyToID("_BSEnergy");

        Transform lane, arena;
        readonly List<Object> owned = new List<Object>();
        readonly List<(Transform t, float phase, float side)> beams = new List<(Transform, float, float)>();
        float energy, beat, dip, logoShown;
        Material logoMat;
        Color logoColor;
        public EnvironmentPreset Preset { get; private set; }

        void Awake() { Game.Brand.BrandChanged += Build; }
        void OnDestroy() { if (Game.Brand) Game.Brand.BrandChanged -= Build; }

        /// <summary>Lights dip for a moment (combo lost, bomb).</summary>
        public void Dip() => dip = 1f;

        public void SetPassthrough(bool on)
        {
            if (arena) arena.gameObject.SetActive(!on);
        }

        public void Build(BrandPack b)
        {
            if (lane) Destroy(lane.gameObject);
            if (arena) Destroy(arena.gameObject);
            foreach (var o in owned) if (o) Destroy(o);
            owned.Clear();
            beams.Clear();
            Preset = b.environment;
            lane = Group("Lane");
            arena = Group("Arena");
            BuildLane(b);
            if (b.environmentPrefab) BuildCustom(b.environmentPrefab);
            else if (b.environment == EnvironmentPreset.Stage) BuildStage(b);
            else if (b.environment == EnvironmentPreset.NeonVoid) BuildNeonVoid(b);
            else BuildClean(b);
            SetPassthrough(Game.Rig != null && Game.Rig.PassthroughOn);
        }

        Transform Group(string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(transform, false);
            return t;
        }

        // ------------------------------------------------------------------ parts

        static Color Mid(BrandPack b) => Color.Lerp(b.leftColor, b.rightColor, 0.5f);
        static Color A(Color c, float a) => new Color(c.r, c.g, c.b, a);

        T Own<T>(T o) where T : Object { owned.Add(o); return o; }

        Material Glow(Color c, float pulse, float fade = 0f, Texture tex = null, int queue = 2940)
        {
            var m = Own(new Material(Assets.EnvShader) { name = "BS_Env", mainTexture = tex ? tex : Assets.White, renderQueue = queue });
            m.SetColor("_Color", c);
            m.SetFloat("_Pulse", pulse);
            m.SetFloat("_Fade", fade);
            return m;
        }

        Transform Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        static readonly Quaternion Flat = Quaternion.Euler(90, 0, 0);

        void BuildLane(BrandPack b)
        {
            bool clean = b.environment == EnvironmentPreset.PassthroughClean && !b.environmentPrefab;
            var quad = Own(MeshFactory.Quad(1f, 1f));
            // Two thin guides beside the note lanes (they stay in passthrough), under the UI panels (2990+).
            Part(lane, "RailL", quad, Glow(A(b.leftColor, 0.6f), 0.5f, 0.6f, null, 2950), new Vector3(-1.25f, 0.006f, 10f), Flat, new Vector3(clean ? 0.02f : 0.04f, 19f, 1f));
            Part(lane, "RailR", quad, Glow(A(b.rightColor, 0.6f), 0.5f, 0.6f, null, 2950), new Vector3(1.25f, 0.006f, 10f), Flat, new Vector3(clean ? 0.02f : 0.04f, 19f, 1f));
            if (!clean) Part(lane, "LaneGlow", quad, Glow(A(Mid(b), 0.22f), 0.5f, 0f, Assets.SoftDot, 2950), new Vector3(0, 0.005f, 10f), Flat, new Vector3(2.5f, 20f, 1f));
        }

        void Floor(BrandPack b, Color baseColour, float grid, float cell)
        {
            var m = Own(new Material(Assets.FloorShader) { name = "BS_Floor", renderQueue = 2900 });
            m.SetColor("_Color", b.leftColor);
            m.SetColor("_ColorB", b.rightColor);
            m.SetColor("_Base", baseColour);
            m.SetFloat("_Grid", grid);
            m.SetFloat("_Cell", cell);
            Part(arena, "Floor", Own(MeshFactory.Quad(1f, 1f)), m, new Vector3(0, 0.001f, 9f), Flat, new Vector3(32f, 44f, 1f));
        }

        void Logo(BrandPack b, Vector3 pos, float size, float alpha)
        {
            var tex = b.logo ? b.logo : Assets.DefaultEmblem;
            var fit = Assets.FitLogo(tex, size);
            var m = Own(Assets.MakeTransparent("BS_ArenaLogo", b.logo ? new Color(1, 1, 1, alpha) : A(b.accentColor, alpha), tex, 2930));
            logoMat = m;
            logoColor = m.GetColor("_Color");
            m.SetColor("_Color", A(logoColor, logoColor.a * logoShown));
            Part(arena, "Logo", Own(MeshFactory.Quad(1f, 1f)), m, pos, Quaternion.identity, new Vector3(fit.x, fit.y, 1f));
        }

        void Dust(Color c)
        {
            var go = new GameObject("Dust");
            go.transform.SetParent(arena, false);
            go.transform.localPosition = new Vector3(0, 2.5f, 10f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.startLifetime = 9f;
            main.startSpeed = 0.15f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.05f);
            main.startColor = A(Color.Lerp(c, Color.white, 0.4f), 0.5f);
            main.maxParticles = 90;
            main.prewarm = true;
            var em = ps.emission; em.rateOverTime = 10f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(14f, 5f, 20f);
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Own(Assets.MakeAdditive("BS_Dust", Assets.SoftDot));
            r.sharedMaterial.renderQueue = 2945;
            ps.Play();
        }

        // ------------------------------------------------------------------ presets

        /// <summary>Light gates over a mirror-dark grid, horizon glow, the logo floating far behind the lanes.</summary>
        void BuildNeonVoid(BrandPack b)
        {
            Floor(b, A(Color.Lerp(b.voidColor, Color.black, 0.4f), 0.96f), 0.5f, 1f);
            var cube = MeshFactory.Cube(1f);
            var left = new List<(Mesh, Matrix4x4)>();
            var right = new List<(Mesh, Matrix4x4)>();
            const float bar = 0.05f;
            for (int i = 0; i < 6; i++)
            {
                float z = 6f + i * 4.5f, w = 4f + i * 0.35f, h = 3.2f + i * 0.25f;
                for (int s = -1; s <= 1; s += 2)
                {
                    var list = s < 0 ? left : right;
                    void Bar(Vector2 p, Vector2 q)
                    {
                        Vector2 d = q - p;
                        list.Add((cube, Matrix4x4.TRS(new Vector3((p.x + q.x) * 0.5f * s, (p.y + q.y) * 0.5f, z),
                            Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x * s) * Mathf.Rad2Deg), new Vector3(d.magnitude, bar, bar))));
                    }
                    // Half a gate: post, slanted shoulder, open top (so the logo stays clear).
                    Bar(new Vector2(w, 0f), new Vector2(w, h));
                    Bar(new Vector2(w, h), new Vector2(w - 1.3f, h + 1.1f));
                    Bar(new Vector2(w - 1.3f, h + 1.1f), new Vector2(w - 2.3f, h + 1.1f));
                }
            }
            Part(arena, "GatesL", Own(MeshFactory.Combine("GatesL", left.ToArray())), Glow(A(b.leftColor, 0.85f), 0.75f), Vector3.zero, Quaternion.identity, Vector3.one);
            Part(arena, "GatesR", Own(MeshFactory.Combine("GatesR", right.ToArray())), Glow(A(b.rightColor, 0.85f), 0.75f), Vector3.zero, Quaternion.identity, Vector3.one);
            Destroy(cube);

            var quad = Own(MeshFactory.Quad(1f, 1f));
            Part(arena, "HorizonL", quad, Glow(A(b.leftColor, 0.28f), 0.3f, 0f, Assets.SoftDot, 2905), new Vector3(-11f, 1f, 42f), Quaternion.identity, new Vector3(46f, 16f, 1f));
            Part(arena, "HorizonR", quad, Glow(A(b.rightColor, 0.28f), 0.3f, 0f, Assets.SoftDot, 2905), new Vector3(11f, 1f, 42f), Quaternion.identity, new Vector3(46f, 16f, 1f));
            Logo(b, new Vector3(0, 6.6f, 36f), 6.4f, 0.9f);
            Dust(Mid(b));
        }

        /// <summary>A show stage: LED wall with the logo above the lanes, dark truss, swinging light beams.</summary>
        void BuildStage(BrandPack b)
        {
            Floor(b, new Color(0.012f, 0.012f, 0.016f, 1f), 0.16f, 2f);
            var quad = Own(MeshFactory.Quad(1f, 1f));
            var led = Own(new Material(Assets.LedShader) { name = "BS_LedWall" });
            led.SetColor("_Color", b.leftColor);
            led.SetColor("_ColorB", b.rightColor);
            Part(arena, "LedWall", quad, led, new Vector3(0, 4.6f, 30f), Quaternion.identity, new Vector3(26f, 9.2f, 1f));
            Logo(b, new Vector3(0, 6.6f, 29.8f), 5.6f, 1f);

            // Truss: two towers and a beam, drawn as one dark mesh.
            var cube = MeshFactory.Cube(1f);
            var parts = new List<(Mesh, Matrix4x4)>();
            void Box(Vector3 p, Vector3 s) => parts.Add((cube, Matrix4x4.TRS(p, Quaternion.identity, s)));
            const float tx = 6.2f, ty = 6.4f, tz = 14f, c = 0.18f, rod = 0.05f;
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < 4; k++)
                    Box(new Vector3(s * tx + (k % 2 == 0 ? -c : c), ty * 0.5f, tz + (k < 2 ? -c : c)), new Vector3(rod, ty, rod));
            for (int k = 0; k < 4; k++) Box(new Vector3(0, ty + (k % 2 == 0 ? -c : c), tz + (k < 2 ? -c : c)), new Vector3(tx * 2f + c * 2f, rod, rod));
            for (int i = 0; i <= 12; i++)
            {
                Box(new Vector3(Mathf.Lerp(-tx, tx, i / 12f), ty, tz - c), new Vector3(rod * 0.7f, c * 2f, rod * 0.7f));
                for (int s = -1; s <= 1; s += 2) Box(new Vector3(s * tx, ty * i / 12f, tz - c), new Vector3(c * 2f, rod * 0.7f, rod * 0.7f));
            }
            var dark = Own(Assets.MakeLit("BS_Truss", new Color(0.09f, 0.09f, 0.11f), 0f));
            Part(arena, "Truss", Own(MeshFactory.Combine("Truss", parts.ToArray())), dark, Vector3.zero, Quaternion.identity, Vector3.one);
            Destroy(cube);

            // Light beams hang from the truss; UV.y runs along the cone, so they fade towards the floor.
            var cone = Own(MeshFactory.Cylinder(0.05f, 0.75f, 7.5f, 14, caps: false));
            var ml = Glow(A(b.leftColor, 0.13f), 0.6f, 1.6f);
            var mr = Glow(A(b.rightColor, 0.13f), 0.6f, 1.6f);
            for (int i = 0; i < 6; i++)
            {
                float x = -5f + i * 2f;
                var t = Part(arena, "Beam" + i, cone, i % 2 == 0 ? ml : mr, new Vector3(x, ty - 0.2f, tz), Quaternion.Euler(90, 0, 0), Vector3.one);
                beams.Add((t, i * 1.1f, Mathf.Sign(x)));
            }
            Dust(Mid(b));
        }

        /// <summary>Made for passthrough; when someone switches to the arena view there is a plain floor and the logo.</summary>
        void BuildClean(BrandPack b)
        {
            Floor(b, A(Color.Lerp(b.voidColor, Color.black, 0.3f), 0.95f), 0.18f, 2f);
            Logo(b, new Vector3(0, 5.5f, 28f), 5f, 0.9f);
        }

        void BuildCustom(GameObject prefab)
        {
            var go = Instantiate(prefab, arena, false);
            // The game's own materials need no lights, but a company's prefab usually does.
            if (go.GetComponentInChildren<Light>(true) == null)
            {
                var l = new GameObject("Sun").AddComponent<Light>();
                l.transform.SetParent(arena, false);
                l.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                l.type = LightType.Directional;
                l.shadows = LightShadows.None;
            }
        }

        // ------------------------------------------------------------------ beat

        void Update()
        {
            float dt = Time.deltaTime;
            var c = Game.Conductor;
            bool music = c != null && c.IsPlaying && !c.IsPaused && c.Map != null && c.SongTime > 0f;
            float phase = music ? Mathf.Repeat(c.SongBeat, 1f) : Mathf.Repeat(Time.time * 0.5f, 1f);
            beat = Mathf.MoveTowards(beat, music ? 1f : 0.35f, dt * 2f);
            float want = Game.Score != null && Game.Flow != null && Game.Flow.InRun ? Mathf.Log(Mathf.Max(1, Game.Score.Multiplier), 2f) / 3f : 0.35f;
            energy = Mathf.MoveTowards(energy, want, dt * 1.5f);
            dip = Mathf.MoveTowards(dip, 0f, dt * 1.8f);
            // The far logo belongs to the show: it fades out behind menus and boards, which have their own text there.
            bool showLogo = Game.Flow != null && Game.Flow.State == BoothState.Playing && !Game.Flow.OperatorOpen && !(c != null && c.IsPaused);
            float logo = Mathf.MoveTowards(logoShown, showLogo ? 1f : 0f, dt * 3f);
            if (logo != logoShown && logoMat) logoMat.SetColor("_Color", A(logoColor, logoColor.a * logo));
            logoShown = logo;
            Shader.SetGlobalFloat(PhaseId, phase);
            Shader.SetGlobalFloat(BeatId, beat * (1f - dip));
            Shader.SetGlobalFloat(EnergyId, Mathf.Lerp(energy, -0.9f, dip));

            if (beams.Count > 0 && arena && arena.gameObject.activeInHierarchy)
            {
                float t = Time.time * 0.7f;
                foreach (var (tr, ph, side) in beams)
                    tr.localRotation = Quaternion.Euler(90f + 22f * Mathf.Sin(t + ph), 0f, 0f) * Quaternion.Euler(0f, side * 12f + 20f * Mathf.Sin(t * 0.8f + ph * 1.7f), 0f);
            }
        }
    }
}
