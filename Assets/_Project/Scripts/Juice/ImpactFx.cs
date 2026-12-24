using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// The moment a block is cut: one white flash, a slash, the air bursts like glass, shock ring, shards, sparks, embers and
    /// a wave of light down the arena, all in the same instant. Nothing ever stops or slows down: this is a music game, so
    /// every hit lands on its beat and the next block keeps coming. Cuts closer to the beat hit harder; the last block of
    /// the song gets the biggest one.
    /// Everything is pooled; nothing is instantiated during play.
    /// </summary>
    [DefaultExecutionOrder(-950)]
    public class ImpactFx : MonoBehaviour
    {
        const float ShatterTime = 0.3f; // seconds the cracked air needs to fly apart
        const float TwinWindow = 0.07f; // both hands cutting within this time = one twin strike

        class Quad
        {
            public Transform t;
            public Renderer r;
            public Vector3 pos, x, y;
            public Color color, colorB;
            public float age, life, size, seed, power, light;
            public bool on;
        }

        class Bolt
        {
            public Vector3 a, b;
            public Color color;
            public float age, life, width, bend;
            public int seed;
            public bool on;
        }

        static readonly int ColorId = Shader.PropertyToID("_Color"), TId = Shader.PropertyToID("_T"), SeedId = Shader.PropertyToID("_Seed"),
            PowerId = Shader.PropertyToID("_Power"), LightId = Shader.PropertyToID("_Light"), DarkId = Shader.PropertyToID("_Dark"),
            HeadId = Shader.PropertyToID("_Head"), TailId = Shader.PropertyToID("_Tail"), ThinId = Shader.PropertyToID("_Thin"), CurveId = Shader.PropertyToID("_Curve"),
            CenterId = Shader.PropertyToID("_Center"), FlashId = Shader.PropertyToID("_Flash"), LinesId = Shader.PropertyToID("_Lines"),
            ColorBId = Shader.PropertyToID("_ColorB"), EdgeId = Shader.PropertyToID("_Edge"), AspectId = Shader.PropertyToID("_Aspect"), HoleId = Shader.PropertyToID("_Hole"),
            BreakId = Shader.PropertyToID("_Break"), SurgeId = Shader.PropertyToID("_BSSurge");
        static readonly int[] HitId = { Shader.PropertyToID("_BSHitL"), Shader.PropertyToID("_BSHitR") };

        readonly Quad[] flashes = new Quad[8], slashes = new Quad[8], shocks = new Quad[14], cracks = new Quad[5];
        readonly Bolt[] bolts = new Bolt[14];
        ParticleSystem sparks, embers, shards, glints;
        MaterialPropertyBlock block;
        Transform cam;
        Camera view;
        bool tv;
        float scale = 1f, quality = 1f;

        /// <summary>0 = effects off, 1 = as designed, up to 1.5. From the brand, or -impact on the command line.</summary>
        public static float Strength => Mathf.Clamp(CommandLine.GetFloat("-impact", Game.Brand != null && Game.Brand.Active ? Game.Brand.Active.impactStrength : 1f), 0f, 1.5f);
        float strength = 1f;
        bool plainHits; // -plainhits: every good cut counts as an average one, to see what most visitors see

        // ------------------------------------------------------------------ setup

        void Awake()
        {
            block = new MaterialPropertyBlock();
            var quad = MeshFactory.Quad(1f, 1f);
            Fill(flashes, "Flash", quad, new Material(Assets.Fx("Impact")));
            Fill(slashes, "Slash", quad, new Material(Assets.Fx("Slash")));
            Fill(shocks, "Shock", quad, new Material(Assets.Fx("Shock")));
            Fill(cracks, "Cracks", quad, new Material(Assets.Fx("Shatter")));
            cracks[0].r.sharedMaterial.SetTexture("_Cracks", Glass());
            BuildParticles();
            BuildBolts();
            for (int h = 0; h < 2; h++) Shader.SetGlobalVector(HitId[h], new Vector4(9f, 0f, 0f, 0f));
            Shader.SetGlobalFloat(SurgeId, 0f);
            Game.Brand.BrandChanged += _ => strength = Strength;
        }

        void Start()
        {
            view = Game.Rig.Cam;
            cam = view.transform;
            tv = !Game.Rig.IsXR && !CommandLine.Has("-headsetfx"); // the option shows the headset version on a PC
            quality = Application.isMobilePlatform ? 0.55f : 1f;
            strength = Strength;
            plainHits = CommandLine.Has("-plainhits");
            ViewChanged();
            if (tv) screen = ScreenQuad("ScreenHit", 3900);
        }

        /// <summary>The camera has a new place: keep it as the pose the kicks spring back to, and size the effects for it.</summary>
        public void ViewChanged()
        {
            if (!cam) return;
            camTurn = cam.localRotation;
            camFov = view.fieldOfView;
            kickDone = Vector3.zero;
            // Blocks are cut 0.9 m from the eyes in a headset, but 2.2 m from the camera that stands behind the player on a TV.
            scale = !tv ? 0.72f : Mathf.Clamp(0.74f + 0.45f * (Cfg.HitZ - cam.position.z - 0.9f), 0.74f, 1.4f);
        }

        void OnDestroy()
        {
            Shader.SetGlobalFloat(SurgeId, 0f);
        }

        static Texture2D Glass()
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, true) { name = "BS_Cracks" };
            t.LoadImage(Resources.Load<TextAsset>("Fx/cracks").bytes, true);
            t.wrapMode = TextureWrapMode.Clamp;
            return t;
        }

        void Fill(Quad[] pool, string name, Mesh mesh, Material mat)
        {
            mat.name = "BS_" + name;
            for (int i = 0; i < pool.Length; i++)
            {
                var go = new GameObject(name + i);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                go.SetActive(false);
                pool[i] = new Quad { t = go.transform, r = r };
            }
        }

        static Quad Take(Quad[] pool)
        {
            var best = pool[0];
            foreach (var q in pool)
            {
                if (!q.on) { best = q; break; }
                if (q.age > best.age) best = q;
            }
            best.on = true;
            best.age = 0f;
            best.seed = Random.value * 50f;
            best.t.gameObject.SetActive(false); // a reused one must not show its old picture while it waits
            return best;
        }

        // ------------------------------------------------------------------ the hit

        /// <summary>The latest good hit was the last block of the song.</summary>
        public bool LastWasFinal { get; private set; }
        /// <summary>Colour of the latest good hit.</summary>
        public Color LastColor { get; private set; } = Color.white;
        /// <summary>The latest hit completed a strike of both hands at once.</summary>
        public bool Twin { get; private set; }
        float lastHitAt = -9f;
        Vector3 lastHitPos;
        int lastHand = -1;

        /// <summary>A good cut. clean = right on the beat.</summary>
        public void Hit(Note n, in CutInfo c, Color col, out bool clean)
        {
            clean = c.timing == Timing.Perfect && !plainHits;
            if (strength <= 0.01f) return;
            bool playing = Game.Flow != null && Game.Flow.State == BoothState.Playing;
            bool final = playing && Game.Spawner.IsLast(n);
            float power = Mathf.Clamp01(0.25f + 0.35f * (1f - Cfg.OffBeat(c.timingErrorMs)) + 0.2f * c.preSwingPts / 70f + 0.2f * Mathf.InverseLerp(4f, 14f, c.speed));
            if (plainHits) power = 0.55f;
            LastWasFinal = final;
            // A long streak makes every hit bigger.
            float heat = playing ? Mathf.InverseLerp(5f, 40f, Game.Score.Combo) : 0f;

            Vector3 center = n.transform.position;
            Vector3 p = Vector3.Lerp(center, c.point, 0.3f);
            Vector3 blade = (c.saber.Tip - c.saber.Base).normalized;
            float budget = Budget();
            float light = Mathf.Min(strength, 1.2f) * budget * (tv ? 1f : 0.8f);
            float size = scale * Mathf.Lerp(0.85f, 1.12f, strength / 1.5f) * Mathf.Lerp(0.85f, 1f, budget) * (1f + 0.16f * heat);

            Flash(p, c.swingDir, col, size * (final ? 3.1f : clean ? 1.95f : Mathf.Lerp(1.35f, 1.75f, power)), 0.18f, power, light);
            Slash(p, c.swingDir, blade, col, size * (final ? 3.4f : clean ? 2.5f : Mathf.Lerp(1.8f, 2.3f, power)), light);
            // Both hands at once: one big pane between the blocks, half in each colour, instead of two on top of each other.
            Twin = Time.time - lastHitAt < TwinWindow && lastHand == 1 - c.saber.Hand;
            float pane = size * (final ? 5.2f : clean ? 2.7f : Mathf.Lerp(1.7f, 2.2f, power)) * (tv ? 1f : 0.85f), glass = light * (final ? 1.2f : clean ? 1f : 0.85f);
            if (Twin && lastCrack != null && lastCrack.on)
            {
                bool leftFirst = Vector3.Dot(p - lastHitPos, cam.right) > 0f;
                var a = lastCrack;
                a.colorB = leftFirst ? col : a.color;
                if (!leftFirst) a.color = col;
                a.pos = (p + lastHitPos) * 0.5f;
                a.x = cam.right;
                a.size = Mathf.Max(a.size, pane) * 1.35f;
                a.light = Mathf.Max(a.light, glass);
            }
            else Crack(p, c.swingDir, col, pane, glass);
            Burst(p, c.swingDir, c.planeNormal, col, Mathf.RoundToInt((clean ? 64 : Mathf.Lerp(34, 54, power)) * quality * (1f + 0.4f * heat)), clean ? 1.25f : 1f);
            Embers(p, 0.16f, col, Mathf.RoundToInt((clean ? 26 : 14) * quality), 1.1f);
            if (clean || heat > 0.4f)
            {
                Glints(p, col, final ? 12 : 6);
                for (int i = 0; i < 3 + (int)(heat * 2.9f); i++)
                {
                    Vector3 dir = (c.swingDir * Random.Range(-1f, 1f) + c.planeNormal * (i % 2 == 0 ? 1f : -1f) * Random.Range(0.5f, 1f)).normalized;
                    Zap(p + dir * 0.06f, p + dir * Random.Range(0.35f, 0.6f) * scale, col, 0.14f, 0.03f * scale, 0.22f);
                }
            }

            // ... and lightning from one to the other.
            if (Twin)
            {
                Color mix = Color.Lerp(col, Color.white, 0.45f);
                for (int i = 0; i < 3; i++) Zap(lastHitPos, p, mix, 0.2f, (i == 0 ? 0.07f : 0.035f) * scale, 0.16f);
                Shock((p + lastHitPos) * 0.5f, Vector3.back, mix, 3f * scale, 0.34f);
            }
            lastHitAt = Time.time;
            lastHitPos = p;
            LastColor = col;
            lastHand = c.saber.Hand;

            ArenaHit(c.saber.Hand, center, final ? 1.6f : clean ? 1.15f : 0.45f + 0.4f * power);
            Kick(c.swingDir, (final ? 2.4f : clean ? 1.35f : 0.6f + 0.6f * power) * strength);
            if (tv)
            {
                // The white flash counts towards the limit of three a second; the lines are always there.
                float white = budget < 1f ? 0f : final ? 1f : clean ? 0.62f : 0.3f + 0.2f * power;
                ScreenHit(p, col, white, final ? 1f : clean ? 0.6f : 0.42f, final ? 0.5f : 0.2f);
                punch = Mathf.Max(punch, (final ? 1.3f : clean ? 0.75f : 0.5f * power) * strength * budget);
                burst = Mathf.Max(burst, (final ? 1f : clean ? 0.6f : 0.4f) * strength);
            }

            // The ring lies in the plane of the cut, leaned towards the viewer so it reads as a disc and not a line.
            Vector3 toCam = (cam.position - center).normalized, lean = Vector3.Dot(c.planeNormal, toCam) < 0f ? -c.planeNormal : c.planeNormal;
            Shock(center, (lean + toCam * 0.55f).normalized, col, scale * (final ? 4.2f : clean ? 2.5f : Mathf.Lerp(1.3f, 1.8f, power)), final ? 0.5f : 0.3f);
            Shards(center, c.swingDir, c.planeNormal, col, Mathf.RoundToInt((clean ? 20 : 13) * quality), clean ? 1.2f : 1f);
            surge = Mathf.Min(strength, 1f) * (final ? 1.2f : clean ? 0.75f : 0.5f) * (tv ? 1f : 0.6f);
            if (final) Finale(center, col);
        }

        /// <summary>Wrong colour or direction: the block breaks, but it feels dull. The contrast makes good cuts better.</summary>
        public void BadHit(Vector3 p, in CutInfo c, Color col)
        {
            if (strength > 0.01f) Burst(p, c.swingDir, c.planeNormal, col, Mathf.RoundToInt(12 * quality), 0.6f);
        }

        /// <summary>A bomb: the same language as a hit, but dirty orange, heavy and against the player.</summary>
        public void Bomb(Vector3 p)
        {
            if (strength <= 0.01f) return;
            var fire = new Color(1f, 0.42f, 0.08f);
            float light = Budget() * Mathf.Min(strength, 1f);
            Game.Conductor.Duck(0.6f, 0.35f);
            Flash(p, Vector3.up, fire, 2.5f * scale, 0.28f, 1f, light);
            Crack(p, Vector3.right, fire, 3f * scale, light);
            if (tv) ScreenHit(p, fire, light >= 1f ? 0.5f : 0f, 0.7f, 0.9f);
            Shock(p, Vector3.back, fire, 3.2f * scale, 0.45f);
            Shock(p, Vector3.up, fire, 4.5f * scale, 0.6f, 0.04f);
            Burst(p, Vector3.up, Vector3.right, fire, Mathf.RoundToInt(80 * quality), 1.2f);
            Burst(p, Vector3.down, Vector3.right, new Color(0.5f, 0.45f, 0.42f), Mathf.RoundToInt(40 * quality), 0.9f);
            Shards(p, Vector3.up, Vector3.right, new Color(0.2f, 0.2f, 0.22f), Mathf.RoundToInt(20 * quality), 1.2f);
            Embers(p, 0.3f, fire, Mathf.RoundToInt(40 * quality), 1.6f);
            Kick(Vector3.down, 2.2f * strength);
            if (tv) punch = Mathf.Max(punch, strength);
        }

        /// <summary>The last block of the song.</summary>
        void Finale(Vector3 p, Color col)
        {
            var b = Game.Brand.Active;
            Color[] party = { b.leftColor, b.rightColor, b.accentColor };
            for (int i = 0; i < 9; i++)
            {
                float a = i / 9f * Mathf.PI * 2f + Random.value * 0.4f;
                Zap(p, p + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0.2f) * Random.Range(1f, 1.8f) * scale, party[i % 3], 0.28f, 0.06f * scale, 0.2f);
            }
            for (int side = -1; side <= 1; side += 2)
                Confetti(new Vector3(side * 2.4f, 0.3f, 3f), new Vector3(-side * 1.6f, 6.2f, 0f), party, Mathf.RoundToInt(130 * quality));
            Shock(new Vector3(0, 0.05f, 2f), Vector3.up, Color.Lerp(col, Color.white, 0.3f), 9f, 0.9f, 0.05f);
            ArenaHit(0, p, 1.6f);
            ArenaHit(1, p, 1.6f);
        }

        /// <summary>A word or a rank slams into place on a screen: the same language as a hit, without a block.</summary>
        public void Stamp(Vector3 p, Color col, float power, bool party = false)
        {
            if (strength <= 0.01f) return;
            float light = Budget() * Mathf.Min(strength, 1.2f);
            float size = Vector3.Distance(cam.position, p) * 0.6f * power;
            Vector3 toCam = (cam.position - p).normalized, right = Vector3.Cross(toCam, Vector3.up).normalized;
            Flash(p, right, col, size * 1.5f, 0.2f, 1f, light);
            Crack(p, right, col, size * 1.9f, light);
            Shock(p, toCam, col, size * 2f, 0.4f);
            Burst(p, right, Vector3.up, col, Mathf.RoundToInt(44 * power * quality), 0.9f);
            Burst(p, -right, Vector3.up, col, Mathf.RoundToInt(44 * power * quality), 0.9f);
            Embers(p, 0.2f, col, Mathf.RoundToInt(24 * power * quality), 1.2f);
            Kick(Vector3.down, 1.2f * power * strength);
            if (tv) punch = Mathf.Max(punch, 0.6f * power * strength);
            for (int h = 0; h < 2; h++) ArenaHit(h, new Vector3(0, 0, 0.5f), power);
            if (!party) return;
            Glints(p, col, 14);
            var b = Game.Brand.Active;
            Color[] colours = { b.leftColor, b.rightColor, b.accentColor };
            for (int side = -1; side <= 1; side += 2)
                Confetti(new Vector3(side * 2f, 0.3f, 2.8f), new Vector3(-side * 1.3f, 6.4f, 0f), colours, Mathf.RoundToInt(140 * quality));
        }

        /// <summary>Multiplier went up: light runs down both sides, at x8 the blades start to crackle.</summary>
        public void Surge(int multiplier)
        {
            if (strength <= 0.01f) return;
            float k = multiplier >= 8 ? 1.3f : multiplier >= 4 ? 0.8f : 0.5f;
            for (int h = 0; h < 2; h++) ArenaHit(h, new Vector3(0, 0, 0.5f), k);
            if (multiplier < 8) return;
            var b = Game.Brand.Active;
            Vector3 head = Game.Rig.HeadPosition;
            Shock(new Vector3(head.x, 0.04f, head.z + 0.8f), Vector3.up, Color.Lerp(Color.Lerp(b.leftColor, b.rightColor, 0.5f), Color.white, 0.3f), 6f, 0.7f, 0f);
            for (int h = 0; h < 2; h++)
                if (Game.Sabers[h]) for (int i = 0; i < 2; i++) Crackle(Game.Sabers[h], h == 0 ? b.leftColor : b.rightColor, 0.3f);
        }

        // Photosensitive visitors: never more than three bright flashes in any second, whatever the song does.
        readonly float[] bright = { -9f, -9f, -9f };
        int brightNext;

        float Budget()
        {
            float now = Time.unscaledTime;
            if (now - bright[brightNext] < 1f) return 0.42f;
            bright[brightNext] = now;
            brightNext = (brightNext + 1) % bright.Length;
            return 1f;
        }

        // ------------------------------------------------------------------ flash, slash, rings

        void Flash(Vector3 p, Vector3 along, Color col, float size, float life, float power, float light)
        {
            var q = Take(flashes);
            q.pos = p; q.x = along; q.color = col; q.size = size; q.life = life; q.power = power; q.light = light;
        }

        void Slash(Vector3 p, Vector3 along, Vector3 blade, Color col, float size, float light)
        {
            var q = Take(slashes);
            q.pos = p + along * 0.05f; q.x = along; q.y = blade; // bulges away from the hand
            q.color = col; q.size = size; q.life = 0.21f; q.light = Mathf.Lerp(light, 1f, 0.5f);
        }

        Quad lastCrack;

        /// <summary>The air itself cracks and flies apart like glass.</summary>
        void Crack(Vector3 p, Vector3 along, Color col, float size, float light)
        {
            var q = lastCrack = Take(cracks);
            q.pos = p; q.x = along; q.color = q.colorB = col; q.size = size; q.life = ShatterTime; q.light = light;
        }

        public void Shock(Vector3 p, Vector3 normal, Color col, float size, float life, float wait = 0f)
        {
            var q = Take(shocks);
            q.pos = p; q.x = normal; q.color = col; q.size = size; q.life = life; q.age = -wait;
        }

        /// <summary>Turn a quad to the camera with its X axis along the cut (as seen on screen) and Y towards 'up'.</summary>
        void Face(Quad q, Vector3 along, Vector3 up, float width, float height)
        {
            Vector3 fwd = (q.pos - cam.position).normalized;
            Vector3 x = Vector3.ProjectOnPlane(along, fwd);
            if (x.sqrMagnitude < 1e-4f) x = cam.right;
            x.Normalize();
            Vector3 y = Vector3.Cross(fwd, x);
            float flip = Vector3.Dot(y, up) < 0f ? -1f : 1f;
            q.t.SetPositionAndRotation(q.pos - fwd * 0.12f, Quaternion.LookRotation(fwd, y * flip));
            // Looking down the forward axis, right = up x forward: mirror the width when that points against the cut.
            float side = Vector3.Dot(Vector3.Cross(y * flip, fwd), x) < 0f ? -1f : 1f;
            q.t.localScale = new Vector3(width * side, height, 1f);
        }

        static bool Step(Quad q, float dt, out float k)
        {
            k = 0f;
            if (!q.on) return false;
            bool first = !q.t.gameObject.activeSelf;
            if (!first || q.age < 0f) q.age += dt;
            if (q.age < 0f) return false;
            k = q.age / q.life;
            if (k >= 1f) { q.on = false; q.t.gameObject.SetActive(false); return false; }
            if (first) q.t.gameObject.SetActive(true);
            return true;
        }

        void DrawQuads(float dt)
        {
            foreach (var q in flashes)
            {
                if (!Step(q, dt, out float k)) continue;
                Face(q, q.x, Vector3.up, q.size, q.size);
                block.Clear();
                block.SetColor(ColorId, q.color);
                block.SetFloat(TId, k);
                block.SetFloat(SeedId, q.seed);
                block.SetFloat(PowerId, q.power);
                block.SetFloat(LightId, q.light);
                block.SetFloat(DarkId, 0.55f * q.light);
                q.r.SetPropertyBlock(block);
            }
            foreach (var q in slashes)
            {
                if (!Step(q, dt, out _)) continue;
                Face(q, q.x, q.y, q.size, q.size * 0.25f);
                float sweep = Mathf.Clamp01((q.age + 0.012f) / 0.03f), leave = Mathf.Clamp01((q.age - 0.04f) / 0.17f);
                block.Clear();
                block.SetColor(ColorId, q.color);
                block.SetFloat(HeadId, Mathf.Lerp(-1f, 1.15f, sweep));
                block.SetFloat(TailId, Mathf.Lerp(-1.5f, 1.3f, leave * leave));
                block.SetFloat(ThinId, Mathf.Clamp01(q.age / 0.08f) * 0.2f + leave * 0.8f);
                block.SetFloat(CurveId, 0.5f);
                block.SetFloat(SeedId, q.seed);
                block.SetFloat(LightId, q.light);
                q.r.SetPropertyBlock(block);
            }
            foreach (var q in cracks)
            {
                if (!Step(q, dt, out _)) continue;
                Face(q, q.x, Vector3.up, q.size, q.size);
                block.Clear();
                block.SetColor(ColorId, q.color);
                block.SetColor(ColorBId, q.colorB);
                block.SetFloat(TId, Mathf.Clamp01((q.age + 0.015f) / 0.03f));
                block.SetFloat(BreakId, Mathf.Clamp01(q.age / ShatterTime));
                block.SetFloat(SeedId, Mathf.Floor(q.seed));
                block.SetFloat(LightId, q.light);
                q.r.SetPropertyBlock(block);
            }
            foreach (var q in shocks)
            {
                if (!Step(q, dt, out float k)) continue;
                q.t.SetPositionAndRotation(q.pos, Quaternion.LookRotation(q.x, Mathf.Abs(q.x.y) > 0.95f ? Vector3.forward : Vector3.up));
                q.t.localScale = new Vector3(q.size, q.size, q.size);
                block.Clear();
                block.SetColor(ColorId, q.color);
                block.SetFloat(TId, k);
                block.SetFloat(SeedId, q.seed);
                q.r.SetPropertyBlock(block);
            }
        }

        // ------------------------------------------------------------------ particles

        ParticleSystem NewSystem(string name, int max, Material mat, float gravity, float drag)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startSpeed = 0f;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 1000f;
            limit.drag = drag;
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static void Fade(ParticleSystem ps, float fullUntil)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, fullUntil), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }

        static void Shrink(ParticleSystem ps, float fullUntil)
        {
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(fullUntil, 1f), new Keyframe(1f, 0f)));
        }

        void BuildParticles()
        {
            var floor = new GameObject("SparkFloor").transform;
            floor.SetParent(transform, false);
            floor.localPosition = new Vector3(0, 0.01f, 0);

            sparks = NewSystem("Sparks", 1600, Assets.MakeAdditive("BS_Spark", Assets.SoftDot, 3056), 0.9f, 3.2f);
            Fade(sparks, 0.45f);
            Shrink(sparks, 0.3f);
            var r = sparks.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.05f;
            r.lengthScale = 1.6f;
            var hit = sparks.collision; // sparks bounce off the floor
            hit.enabled = true;
            hit.type = ParticleSystemCollisionType.Planes;
            hit.AddPlane(floor);
            hit.bounce = 0.45f;
            hit.dampen = 0.35f;
            hit.lifetimeLoss = 0.1f;
            hit.radiusScale = 0.1f;

            embers = NewSystem("Embers", 700, Assets.MakeAdditive("BS_Ember", Assets.SoftDot, 3052), -0.05f, 2.2f);
            Fade(embers, 0.5f);
            Shrink(embers, 0.2f);
            var noise = embers.noise;
            noise.enabled = true;
            noise.quality = ParticleSystemNoiseQuality.Low;
            noise.strength = 0.45f;
            noise.frequency = 0.9f;
            noise.scrollSpeed = 0.4f;

            glints = NewSystem("Glints", 80, Assets.MakeAdditive("BS_Glint", Assets.Star, 3062), 0f, 3f);
            var tw = glints.sizeOverLifetime;
            tw.enabled = true;
            tw.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.18f, 1f), new Keyframe(0.35f, 0.45f), new Keyframe(0.55f, 0.8f), new Keyframe(1f, 0f)));

            shards = NewSystem("Shards", 500, new Material(Assets.Fx("Chip")) { name = "BS_Shard" }, 0.75f, 1.1f);
            var sm = shards.main;
            sm.startSize3D = true;
            sm.startRotation3D = true;
            Shrink(shards, 0.6f);
            var sr = shards.GetComponent<ParticleSystemRenderer>();
            sr.renderMode = ParticleSystemRenderMode.Mesh;
            sr.mesh = MeshFactory.Shard();
            sr.alignment = ParticleSystemRenderSpace.World;
            sr.enableGPUInstancing = false;
            var spin = shards.rotationOverLifetime;
            spin.enabled = true;
            spin.separateAxes = true;
            var turn = new ParticleSystem.MinMaxCurve(-9f, 9f);
            spin.x = turn; spin.y = turn; spin.z = turn;

            foreach (var ps in new[] { sparks, embers, glints, shards }) ps.Play();
        }

        /// <summary>Streaks: most run ahead of the blade, some spray back and sideways out of the cut.</summary>
        void Burst(Vector3 p, Vector3 swing, Vector3 normal, Color col, int count, float force)
        {
            var e = new ParticleSystem.EmitParams();
            Vector3 away = (p - cam.position).normalized;
            for (int i = 0; i < count; i++)
            {
                float r = (float)i / count, wide = Random.Range(-1f, 1f);
                Vector3 dir = r < 0.55f ? swing + normal * wide * 0.4f + away * Random.Range(-0.12f, 0.3f)
                    : r < 0.75f ? -swing + normal * wide * 0.7f + away * Random.Range(-0.1f, 0.4f)
                    : normal * (wide < 0f ? -1f : 1f) + swing * Random.Range(-0.3f, 0.7f) + away * Random.Range(-0.1f, 0.4f);
                float fast = Random.value;
                e.position = p + swing * Random.Range(-0.12f, 0.16f) + normal * wide * 0.03f;
                e.velocity = dir.normalized * Mathf.Lerp(3f, 15f, fast * fast) * force * Mathf.Lerp(0.8f, 1.1f, scale);
                e.startColor = Color.Lerp(col, Color.white, Random.Range(0.1f, 0.85f));
                e.startLifetime = Random.Range(0.22f, 0.6f);
                e.startSize = Random.Range(0.012f, 0.03f) * scale;
                sparks.Emit(e, 1);
            }
        }

        /// <summary>Simple sparks for blade contact, walls and brands without own effects.</summary>
        public void Sparks(Vector3 p, Vector3 dir, Color col, int count)
        {
            var e = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                e.position = p + Random.insideUnitSphere * 0.05f;
                e.velocity = dir * Random.Range(2f, 6f) + Random.insideUnitSphere * 2.5f;
                e.startColor = Color.Lerp(col, Color.white, Random.Range(0f, 0.5f));
                e.startLifetime = Random.Range(0.2f, 0.4f);
                e.startSize = Random.Range(0.012f, 0.03f);
                sparks.Emit(e, 1);
            }
        }

        /// <summary>Glowing dust that hangs in the air and drifts up.</summary>
        public void Embers(Vector3 p, float radius, Color col, int count, float speed = 0.6f)
        {
            var e = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                e.position = p + Random.insideUnitSphere * radius;
                e.velocity = Random.insideUnitSphere * speed * 1.6f + Vector3.up * 0.25f * speed;
                e.startColor = Color.Lerp(col, Color.white, Random.Range(0.1f, 0.6f));
                e.startLifetime = Random.Range(0.45f, 1.3f);
                e.startSize = Random.Range(0.01f, 0.026f) * scale;
                embers.Emit(e, 1);
            }
        }

        void Glints(Vector3 p, Color col, int count)
        {
            var e = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                e.position = p + Random.onUnitSphere * Random.Range(0.12f, 0.5f) * scale;
                e.velocity = Random.insideUnitSphere * 0.5f;
                e.startColor = Color.Lerp(col, Color.white, 0.75f);
                e.startLifetime = Random.Range(0.25f, 0.6f);
                e.startSize = Random.Range(0.08f, 0.24f) * scale;
                e.rotation = Random.Range(-15f, 15f);
                glints.Emit(e, 1);
            }
        }

        /// <summary>Solid splinters of the block.</summary>
        void Shards(Vector3 p, Vector3 swing, Vector3 normal, Color col, int count, float force)
        {
            var e = new ParticleSystem.EmitParams();
            Vector3 away = (p - cam.position).normalized;
            for (int i = 0; i < count; i++)
            {
                float side = i % 2 == 0 ? 1f : -1f;
                e.position = p + swing * Random.Range(-0.2f, 0.2f) + normal * side * 0.05f + away * Random.Range(-0.1f, 0.1f);
                e.velocity = (normal * side * Random.Range(1f, 4f) + swing * Random.Range(-0.5f, 3.5f) + Vector3.up * Random.Range(0f, 2f) + away * Random.Range(0f, 1.6f)) * force;
                bool hot = Random.value < 0.4f;
                Color cc = Color.Lerp(col, Color.white, hot ? 0.3f : 0.03f);
                cc.a = hot ? 1f : 0.05f; // the shard shader reads alpha as glow
                e.startColor = cc;
                e.startLifetime = Random.Range(0.45f, 0.95f);
                e.startSize3D = new Vector3(Random.Range(0.012f, 0.05f), Random.Range(0.012f, 0.035f), Random.Range(0.02f, 0.07f)) * Mathf.Lerp(0.8f, 1f, scale);
                e.rotation3D = Random.insideUnitSphere * 180f;
                shards.Emit(e, 1);
            }
        }

        void Confetti(Vector3 p, Vector3 v, Color[] colours, int count)
        {
            var e = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                e.position = p + Random.insideUnitSphere * 0.2f;
                e.velocity = v * Random.Range(0.5f, 1.25f) + Random.insideUnitSphere * 1.6f;
                Color c = Color.Lerp(colours[i % colours.Length], Color.white, 0.15f);
                c.a = 0.45f;
                e.startColor = c;
                e.startLifetime = Random.Range(1.3f, 2.4f);
                e.startSize3D = new Vector3(0.05f, 0.008f, 0.085f) * Random.Range(0.7f, 1.3f);
                e.rotation3D = Random.insideUnitSphere * 180f;
                shards.Emit(e, 1);
            }
        }

        // ------------------------------------------------------------------ lightning

        const int BoltPoints = 10;
        Mesh boltMesh;
        Vector3[] boltVerts;
        Color[] boltCols;

        void BuildBolts()
        {
            int ribbons = bolts.Length * 2; // a wide coloured one and a thin white one each
            boltVerts = new Vector3[ribbons * BoltPoints * 2];
            boltCols = new Color[boltVerts.Length];
            var uv = new Vector2[boltVerts.Length];
            var tri = new int[ribbons * (BoltPoints - 1) * 6];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(0.5f, i % 2);
            int k = 0;
            for (int r = 0; r < ribbons; r++)
                for (int i = 0; i < BoltPoints - 1; i++)
                {
                    int a = (r * BoltPoints + i) * 2;
                    tri[k++] = a; tri[k++] = a + 1; tri[k++] = a + 2; tri[k++] = a + 2; tri[k++] = a + 1; tri[k++] = a + 3;
                }
            boltMesh = new Mesh { name = "Bolts" };
            boltMesh.MarkDynamic();
            boltMesh.vertices = boltVerts;
            boltMesh.uv = uv;
            boltMesh.colors = boltCols;
            boltMesh.triangles = tri;
            boltMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
            for (int i = 0; i < bolts.Length; i++) bolts[i] = new Bolt();
            var go = new GameObject("Bolts");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = boltMesh;
            boltRend = go.AddComponent<MeshRenderer>();
            boltRend.sharedMaterial = Assets.MakeAdditive("BS_Bolt", Assets.SoftDot, 3058);
            boltRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            boltRend.enabled = false;
        }

        MeshRenderer boltRend;

        /// <summary>A jagged bolt from a to b. The path jumps 30 times a second.</summary>
        public void Zap(Vector3 a, Vector3 b, Color col, float life, float width, float bend)
        {
            var best = bolts[0];
            foreach (var x in bolts) { if (!x.on) { best = x; break; } if (x.age > best.age) best = x; }
            best.on = true; best.a = a; best.b = b; best.color = col; best.age = 0f; best.life = life; best.width = width; best.bend = bend;
            best.seed = Random.Range(0, 10000);
        }

        /// <summary>A small arc along a blade.</summary>
        void Crackle(Saber s, Color col, float life)
        {
            var v = s.Visual ? s.Visual : s.transform;
            float a = Random.Range(0.15f, 0.6f), b = a + Random.Range(0.2f, 0.4f);
            Zap(v.position + v.forward * a, v.position + v.forward * Mathf.Min(b, Cfg.BladeLength), Color.Lerp(col, Color.white, 0.4f), life, 0.022f, 0.35f);
        }

        static float Rnd(int seed, int i)
        {
            float x = Mathf.Sin(seed * 12.9898f + i * 78.233f) * 43758.5453f;
            return (x - Mathf.Floor(x)) * 2f - 1f;
        }

        void DrawBolts(float dt)
        {
            bool any = false;
            for (int n = 0; n < bolts.Length; n++)
            {
                var z = bolts[n];
                int first = n * 2 * BoltPoints * 2;
                if (z.on) { if (z.age >= z.life) z.on = false; }
                if (!z.on) { for (int i = 0; i < BoltPoints * 4; i++) boltVerts[first + i] = Vector3.zero; continue; }
                any = true;
                float k = z.age / z.life;
                int seed = z.seed + (int)(z.age * 30f) * 17;
                z.age += dt;
                Vector3 dir = z.b - z.a, look = (z.a - cam.position).normalized;
                float len = dir.magnitude;
                Vector3 side = Vector3.Cross(dir, look).normalized, up = Vector3.Cross(side, dir).normalized;
                for (int i = 0; i < BoltPoints; i++)
                {
                    float s = i / (BoltPoints - 1f), env = Mathf.Sin(Mathf.PI * s) * z.bend * len;
                    Vector3 p = z.a + dir * s + (side * Rnd(seed, i) + up * Rnd(seed, i + 40) * 0.5f) * env;
                    float w = z.width * (1f - 0.6f * s) * (1f - k * k);
                    int o = first + i * 2, c = first + (BoltPoints + i) * 2;
                    boltVerts[o] = p - side * w; boltVerts[o + 1] = p + side * w;
                    boltVerts[c] = p - side * w * 0.3f; boltVerts[c + 1] = p + side * w * 0.3f;
                    boltCols[o] = boltCols[o + 1] = z.color;
                    boltCols[c] = boltCols[c + 1] = Color.white;
                }
            }
            if (any)
            {
                boltMesh.SetVertices(boltVerts);
                boltMesh.SetColors(boltCols);
            }
            boltRend.enabled = any;
        }

        // ------------------------------------------------------------------ arena

        // Every hit sends a surge of light through the whole arena.
        float surge;

        readonly Vector4[] arenaHit = { new Vector4(9, 0, 0, 0), new Vector4(9, 0, 0, 0) }; // age, power, x, z

        /// <summary>Light races down the gates on this side and rings run over the floor (read by the arena shaders).</summary>
        void ArenaHit(int hand, Vector3 p, float power) => arenaHit[hand] = new Vector4(0f, power * Mathf.Min(strength, 1.2f), p.x, p.z);

        // ------------------------------------------------------------------ TV picture: camera and screen

        // A headset's view is never moved or flashed for the player; all of this is for the TV only.
        Vector3 kick, kickSpeed, kickDone;
        float roll, rollSpeed, zoom, zoomSpeed, camFov, punch, burst;
        Quaternion camTurn;
        Renderer screen;
        float screenAge = 9f, screenFlash, screenLines, screenEdge, screenSeed;
        Vector3 screenAt;
        Color screenCol;

        Renderer ScreenQuad(string name, int queue)
        {
            var go = new GameObject(name);
            go.transform.SetParent(cam, false);
            go.transform.localPosition = new Vector3(0, 0, 0.12f);
            go.AddComponent<MeshFilter>().sharedMesh = MeshFactory.Quad(1f, 1f);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = new Material(Assets.Fx("ScreenHit")) { name = "BS_" + name, renderQueue = queue };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.enabled = false;
            return r;
        }

        void ScreenHit(Vector3 p, Color col, float flash, float lines, float edge)
        {
            // A weaker second hit in the same moment never replaces the first one.
            if (screenAge < 0.04f && lines * strength < screenLines) return;
            screenAge = 0f; screenFlash = flash * strength; screenLines = lines * strength; screenEdge = edge * strength;
            screenAt = p; screenCol = col; screenSeed = Random.value * 90f;
        }

        void Kick(Vector3 dir, float power)
        {
            if (!tv) return;
            Vector3 d = cam.InverseTransformDirection(dir);
            kickSpeed += new Vector3(d.x, d.y, 0.8f) * 0.55f * power;
            rollSpeed -= d.x * 26f * power;
            zoomSpeed -= 46f * power;
        }

        void MoveCamera(float dt)
        {
            // Damped springs, in small steps so a slow frame can't blow them up.
            for (float left = Mathf.Min(dt, 0.05f); left > 0f; left -= 0.004f)
            {
                float h = Mathf.Min(left, 0.004f);
                kickSpeed += (-kick * 950f - kickSpeed * 26f) * h; kick += kickSpeed * h;
                rollSpeed += (-roll * 800f - rollSpeed * 22f) * h; roll += rollSpeed * h;
                zoomSpeed += (-zoom * 700f - zoomSpeed * 26f) * h; zoom += zoomSpeed * h;
            }
            kickDone = cam.localRotation * Vector3.ClampMagnitude(kick, 0.06f);
            cam.localPosition += kickDone;
            cam.localRotation = camTurn * Quaternion.Euler(0, 0, Mathf.Clamp(roll, -2.5f, 2.5f));
            view.fieldOfView = camFov + Mathf.Clamp(zoom, -4f, 3f);
        }

        void DrawScreen(float dt)
        {
            const float fade = 0.16f;
            if (screenAge < fade)
            {
                float q = 1f - screenAge / fade;
                float fov = Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad);
                float h = 2f * 0.12f * fov * 1.2f;
                screen.transform.localScale = new Vector3(h * view.aspect, h, 1f);
                Vector3 c = view.WorldToViewportPoint(screenAt);
                block.Clear();
                block.SetColor(ColorId, screenCol);
                // The quad is 1.2x the screen, so the hit sits a little closer to its middle.
                block.SetVector(CenterId, new Vector4((c.x - 0.5f) / 1.2f + 0.5f, (c.y - 0.5f) / 1.2f + 0.5f, 0, 0));
                block.SetFloat(HoleId, 0.32f / (Mathf.Max(c.z, 0.5f) * 2f * fov * 1.2f));
                block.SetFloat(AspectId, view.aspect);
                block.SetFloat(FlashId, screenFlash * Mathf.Exp(-screenAge / 0.013f)); // gone after two frames
                block.SetFloat(LinesId, screenLines * q * q);
                block.SetFloat(EdgeId, screenEdge * q * q);
                block.SetFloat(SeedId, screenSeed + Mathf.Floor(screenAge * 30f) * 7f);
                screen.SetPropertyBlock(block);
                screen.enabled = true;
                screenAge += dt;
            }
            else if (screen.enabled) screen.enabled = false;
            punch = Mathf.MoveTowards(punch * Mathf.Exp(-dt * 9f), 0f, dt * 0.2f);
            burst = Mathf.MoveTowards(burst * Mathf.Exp(-dt * 8f), 0f, dt * 0.2f);
            PostFx.Punch(punch, burst);
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            // Put the camera back before anything else reads or moves it.
            if (tv && cam)
            {
                cam.localPosition -= kickDone;
                cam.localRotation = camTurn;
                view.fieldOfView = camFov;
                kickDone = Vector3.zero;
            }
            float dt = Time.deltaTime;
            bool paused = Game.Conductor != null && Game.Conductor.IsPaused;
            surge = Mathf.MoveTowards(surge * Mathf.Exp(-dt * 6f), 0f, dt * 0.15f);
            Shader.SetGlobalFloat(SurgeId, surge);

            // At x8 the blades crackle.
            if (Game.Score != null && Game.Score.Multiplier >= 8 && Game.Flow != null && Game.Flow.State == BoothState.Playing && !paused && Random.value < dt * 7f)
            {
                int h = Random.value < 0.5f ? 0 : 1;
                if (Game.Sabers[h]) Crackle(Game.Sabers[h], h == 0 ? Game.Brand.Active.leftColor : Game.Brand.Active.rightColor, 0.1f);
            }
        }

        void LateUpdate()
        {
            if (!cam) return;
            float dt = Time.deltaTime;
            if (tv) MoveCamera(dt);
            DrawQuads(dt);
            DrawBolts(dt);
            if (tv) DrawScreen(dt);
            for (int h = 0; h < 2; h++)
            {
                Shader.SetGlobalVector(HitId[h], arenaHit[h]);
                arenaHit[h].x += dt;
            }
        }
    }
}
