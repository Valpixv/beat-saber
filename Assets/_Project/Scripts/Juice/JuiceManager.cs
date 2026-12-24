using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// What happens to a block and to the player's hand when something is hit: the real slice and its two halves, sound,
    /// vibration, words, wall feedback. The flash and flying sparks around it are ImpactFx.
    /// Everything is pooled; nothing is instantiated during play.
    /// </summary>
    public class JuiceManager : MonoBehaviour
    {
        const int MaxDebris = 40;
        const int MaxPops = 24;
        const float CapHeat = 3f;     // cut faces start white-hot and cool to a dark crust
        const float FlyTime = 1.05f;  // seconds a half lives
        const float BurnFrom = 0.42f; // share of that time after which it starts to burn away

        /// <summary>One half of a block. It flies apart and burns away.</summary>
        class Debris
        {
            public GameObject go;
            public MeshFilter mf, whiteMf;
            public MeshRenderer mr, white;
            public Mesh mesh;
            public float age;
            public Vector3 scale, pos, vel, spin, middle, half;
            public Quaternion rot;
            public int slots;
            public bool active, cap, burns, good;
            public Color color;
        }

        class Ring
        {
            public Transform t;
            public Renderer r;
            public float age, life, size;
            public Color color;
            public bool active;
        }

        class Pop
        {
            public TextMeshPro text;
            public Transform t;
            public float age, life, size, lift, stamp;
            public Vector3 start;
            public Color color;
            public bool active;
        }

        readonly List<Debris> debris = new List<Debris>();
        readonly List<Pop> pops = new List<Pop>();
        int debrisNext;
        readonly Material[] mats2 = new Material[2];
        MaterialPropertyBlock mpbBody, mpbCap;
        static readonly int ColorId = Shader.PropertyToID("_Color"), BaseColorId = Shader.PropertyToID("_BaseColor"), EmissionId = Shader.PropertyToID("_Emission"),
            DissolveId = Shader.PropertyToID("_Dissolve"), MiddleId = Shader.PropertyToID("_Middle"), HalfId = Shader.PropertyToID("_Half");
        Material whiteMat;
        readonly Material[] white2 = new Material[2];
        Ring floorRing;
        // A brand's own effects (optional), a few copies each so they can overlap.
        readonly Dictionary<ParticleSystem, List<ParticleSystem>> vfx = new Dictionary<ParticleSystem, List<ParticleSystem>>();
        float clashTimer;
        public int ActiveDebris { get; private set; }
        public int SlicesDone { get; private set; }

        void Awake()
        {
            var root = transform;
            BuildWallFx();
            mpbBody = new MaterialPropertyBlock();
            mpbCap = new MaterialPropertyBlock();
            var meshQuad = MeshFactory.Quad(1f, 1f);
            var ringMat = Assets.MakeAdditive("BS_Ring", Assets.Ring);

            whiteMat = new Material(Assets.Fx("HitWhite")) { name = "BS_HitWhite" };
            white2[0] = white2[1] = whiteMat;
            for (int i = 0; i < MaxDebris; i++)
            {
                var go = new GameObject("Debris" + i);
                go.transform.SetParent(root, false);
                var shell = new GameObject("White");
                shell.transform.SetParent(go.transform, false);
                var d = new Debris
                {
                    go = go,
                    mf = go.AddComponent<MeshFilter>(),
                    mr = go.AddComponent<MeshRenderer>(),
                    whiteMf = shell.AddComponent<MeshFilter>(),
                    white = shell.AddComponent<MeshRenderer>(),
                    mesh = new Mesh { name = "DebrisMesh" + i }
                };
                d.mesh.MarkDynamic();
                d.mf.sharedMesh = d.whiteMf.sharedMesh = d.mesh;
                d.white.sharedMaterials = white2;
                d.mr.shadowCastingMode = d.white.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(false);
                debris.Add(d);
            }

            // Floor combo ring around the player.
            {
                var go = new GameObject("FloorRing");
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = meshQuad;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = ringMat;
                go.SetActive(false);
                floorRing = new Ring { t = go.transform, r = r };
            }

            for (int i = 0; i < MaxPops; i++)
            {
                var tm = UIKit.Word(root, 0.09f);
                tm.gameObject.name = "Pop" + i;
                tm.gameObject.SetActive(false);
                pops.Add(new Pop { text = tm, t = tm.transform });
            }

            Game.Brand.BrandChanged += BuildVfx;
        }

        // ------------------------------------------------------------------ events

        public void OnCut(Note n, CutInfo c)
        {
            var brand = Game.Brand.Active;
            Color col = n.Kind == NoteKind.Left ? brand.leftColor : brand.rightColor;
            Vector3 p = n.transform.position;
            int hand = c.saber.Hand;
            bool clean = false, final = c.Good && Game.Flow != null && Game.Flow.State == BoothState.Playing && Game.Spawner.IsLast(n);
            if (c.Good) Game.Impact.Hit(n, c, col, out clean);
            else
            {
                col = Color.Lerp(col, brand.missColor, 0.6f);
                Game.Impact.BadHit(p, c, col);
            }
            Slice(n, c, col);
            if (c.Good) Judge(c, p);
            c.saber.PulseHit(!c.Good ? 0.1f : clean ? 1f : 0.7f);
            Game.Sfx.Hit(p, c.Good, clean, final);

            if (c.Good)
            {
                Vfx(brand.hitVfx, c.point, Quaternion.LookRotation(c.swingDir), col);
                HapticClip(clean ? CleanClip : SliceClip, brand.hapticHitClip, hand, clean ? new HapticSpec(1f, brand.hapticHit.seconds) : brand.hapticHit, clean ? 1f : 0.8f);
            }
            else
            {
                Haptic(hand, new HapticSpec(0.25f, 0.03f));
                ShowPop(PopPos(p), c.verdict == CutVerdict.WrongColor ? (n.Kind == NoteKind.Left ? brand.LeftName + " = LEFT HAND" : brand.RightName + " = RIGHT HAND") : "FOLLOW THE ARROW", new Color(1f, 0.55f, 0.45f), 0.08f);
            }
        }

        /// <summary>Words older than this make room for the next hit.</summary>
        void ClearWords(float olderThan)
        {
            foreach (var p in pops) if (p.active && p.age > olderThan) p.age = Mathf.Max(p.age, p.life * 0.75f);
        }

        public const string SliceClip = "slice", CleanClip = "slice_clean";
        Vector3 PopPos(Vector3 p) => new Vector3(p.x, p.y + 0.15f, Mathf.Max(p.z, Cfg.HitZ + 0.6f));

        float lastWordAt = -9f;
        int lastWordHand = -1;
        Timing lastTiming;
        Vector3 lastWordPos;

        /// <summary>PERFECT, GREAT or GOOD in the instant of the cut: how close it was to the beat. GOOD also says which way it was off.</summary>
        void Judge(in CutInfo c, Vector3 p)
        {
            var t = c.timing;
            Color col = Colour(t);
            string txt = Word(t);
            Vector3 at = PopPos(p) + Vector3.up * 0.22f;
            float height = t == Timing.Perfect ? 0.19f : 0.15f;
            if (Game.Impact.LastWasFinal)
            {
                txt = "FINISH!";
                col = Colour(Timing.Perfect);
                at = new Vector3(0f, Cfg.ChestY + 0.45f, at.z);
                height = Game.Rig.IsXR ? 0.24f : 0.36f;
            }
            else if (Game.Impact.Twin && lastWordHand == 1 - c.saber.Hand && Time.time - lastWordAt < 0.15f)
            {
                // Both hands at once get one big word between the blocks.
                if (lastTiming < t) t = lastTiming;
                foreach (var pp in pops) if (pp.active && pp.age < 0.15f) { pp.active = false; pp.t.gameObject.SetActive(false); }
                at = (at + lastWordPos) * 0.5f;
                txt = "DOUBLE " + Word(t) + "!";
                col = Colour(t);
                height *= Game.Rig.IsXR ? 0.65f : 0.9f; // twice as many letters
                at.y += 0.12f;
            }
            else if (t == Timing.Good) txt += c.timingErrorMs < 0f ? "\n<size=60%>EARLY</size>" : "\n<size=60%>LATE</size>";
            lastWordAt = Time.time; lastWordHand = c.saber.Hand; lastTiming = c.timing; lastWordPos = at;
            ClearWords(0.1f);
            ShowPop(at, txt, col, height);
        }

        public static string Word(Timing t) => t == Timing.Perfect ? "PERFECT" : t == Timing.Great ? "GREAT" : "GOOD";
        static Color Colour(Timing t) => t == Timing.Perfect ? new Color(1f, 0.85f, 0.2f) : t == Timing.Great ? Color.white : new Color(0.7f, 0.82f, 1f);

        public event System.Action ComboBreakFlash;

        public void OnComboBreak()
        {
            Game.Sfx.ComboBreak();
            if (Game.Arena) Game.Arena.Dip();
            ComboBreakFlash?.Invoke();
        }

        public void OnMiss(Note n)
        {
            Game.Sfx.Miss(n.transform.position);
            Vfx(Game.Brand.Active.missVfx, new Vector3(n.Lane.x, n.Lane.y, Cfg.HitZ + 0.6f), Quaternion.identity, Game.Brand.Active.missColor);
            ShowPop(new Vector3(n.Lane.x, n.Lane.y + 0.1f, Cfg.HitZ + 0.6f), "MISS", new Color(1f, 0.45f, 0.4f), 0.09f);
        }

        public void OnBomb(Note n, Saber s)
        {
            var b = Game.Brand.Active;
            Vector3 p = n.transform.position;
            Game.Impact.Bomb(p);
            HapticOr("bomb", b.hapticBombClip, s.Hand, b.hapticBomb);
            if (Game.Arena) Game.Arena.Dip();
            Game.Sfx.Bomb(p);
            ShowPop(p + Vector3.up * 0.2f, "BOMB!", new Color(1f, 0.4f, 0.2f), 0.1f);
            Game.Spawner.ResolveCut(n);
        }

        int lastMultiplier = 1;
        public void OnMultiplier(int m)
        {
            foreach (var s in Game.Sabers) if (s) s.FlashMultiplier();
            if (m <= 1) { lastMultiplier = 1; return; }
            Game.Sfx.MultiplierUp();
            if (m > lastMultiplier) Game.Impact.Surge(m);
            lastMultiplier = m;
        }

        public void OnComboMilestone(int combo)
        {
            var b = Game.Brand.Active;
            floorRing.active = true;
            floorRing.age = 0f;
            floorRing.life = 1.1f;
            floorRing.size = 1f;
            floorRing.color = Color.Lerp(b.leftColor, b.rightColor, 0.5f) + new Color(0.3f, 0.3f, 0.3f, 0f);
            floorRing.t.gameObject.SetActive(true);
            Vector3 head = Game.Rig.HeadPosition;
            floorRing.t.SetPositionAndRotation(new Vector3(head.x, 0.02f, head.z), Quaternion.Euler(90, 0, 0));
            Vfx(b.comboVfx, new Vector3(0, 0.1f, 2.5f), Quaternion.identity, b.accentColor);
            Game.Sfx.Combo(head);
            ShowPop(new Vector3(0, Cfg.ChestY + 0.9f, 3f), combo + " COMBO!", b.accentColor, 0.2f);
        }

        void Haptic(int hand, HapticSpec h)
        {
            if (Game.SaberControl != null && Game.SaberControl.Mode == SaberDriveMode.XR) XRInputs.Haptic(hand, h.amplitude, h.seconds);
        }

        /// <summary>The brand's own Haptics Studio clip when it has one, else the simple buzz.</summary>
        void HapticOr(string name, Object custom, int hand, HapticSpec simple)
        {
            if (custom) HapticClip(name, custom, hand, simple); else Haptic(hand, simple);
        }

        bool XRHaptics => Game.SaberControl != null && Game.SaberControl.Mode == SaberDriveMode.XR;

        /// <summary>Meta Haptics SDK clip if available (hand 2 = both), else the simple HapticSpec buzz.</summary>
        bool HapticClip(string clip, Object custom, int hand, HapticSpec fallback, float amplitude = 1f)
        {
            if (!XRHaptics) return false;
            if (XRPlatformHooks.HapticClips != null && XRPlatformHooks.HapticClips.Play(clip, custom, hand, amplitude, false)) return true;
            if (hand == 2) { Haptic(0, fallback); Haptic(1, fallback); } else Haptic(hand, fallback);
            return false;
        }

        // ------------------------------------------------------------------ walls

        Transform dim;
        Renderer dimR;
        float dimAlpha, sparkTimer, fallbackBuzz;
        readonly bool[] saberLoopClip = new bool[2];
        public const string WallHitClip = "wall_hit";
        public const string SaberWallClip = "saber_in_wall";

        void BuildWallFx()
        {
            // Peripheral dim: clear centre, dark edges, head-locked. A comfort-style vignette, not a red flash.
            var tex = Assets.Radial("wallDim", 128, d => Mathf.Clamp01((d - 0.35f) / 0.55f));
            var go = new GameObject("WallDim");
            go.AddComponent<MeshFilter>().sharedMesh = MeshFactory.Quad(1f, 1f);
            dimR = go.AddComponent<MeshRenderer>();
            var m = Assets.MakeTransparent("BS_WallDim", Color.black, tex, 3990);
            m.SetFloat("_Cull", 0f);
            dimR.sharedMaterial = m;
            dimR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dimR.enabled = false;
            dim = go.transform;
        }

        public void OnWallEnter(Wall w, Vector3 p)
        {
            var b = Game.Brand.Active;
            Game.Sfx.WallHit(p);
            HapticClip(WallHitClip, b.hapticWallClip, 2, b.hapticWall);
            // No sparks here: p is at the player's face. The dim + hum are the head feedback.
            ShowPop(new Vector3(Mathf.Clamp(p.x, -1f, 1f), Cfg.ChestY + 0.7f, Cfg.HitZ + 1.2f), "WALL!", new Color(1f, 0.6f, 0.4f), 0.11f);
        }

        public void OnSaberInWall(int hand, bool inside, Vector3 p)
        {
            var b = Game.Brand.Active;
            if (inside)
            {
                saberLoopClip[hand] = XRHaptics && XRPlatformHooks.HapticClips != null && XRPlatformHooks.HapticClips.Play(SaberWallClip, b.hapticSaberWallClip, hand, 0.3f, true);
                Sparks(p, Vector3.up, b.WallTint, 12);
            }
            else if (saberLoopClip[hand])
            {
                XRPlatformHooks.HapticClips?.Stop(SaberWallClip, hand);
                saberLoopClip[hand] = false;
            }
        }

        /// <summary>Per-frame wall feedback: dim + spatial hum while the head is inside, sparks + buzz while a saber is.</summary>
        void UpdateWallFx(float dt)
        {
            var wc = Game.WallContact;
            if (wc == null || dim == null) return;
            var cam = Game.Rig != null && Game.Rig.Cam != null ? Game.Rig.Cam.transform : null;
            bool inside = wc.HeadInside;
            dimAlpha = Mathf.MoveTowards(dimAlpha, inside ? 0.55f : 0f, dt / 0.15f);
            if (dimAlpha > 0.001f && cam)
            {
                if (dim.parent != cam) { dim.SetParent(cam, false); dim.localPosition = new Vector3(0, 0, 0.25f); dim.localRotation = Quaternion.identity; dim.localScale = new Vector3(1.3f, 1.3f, 1f); }
                dimR.enabled = true;
                BrandColor.Apply(dimR, new Color(0.02f, 0.02f, 0.03f, dimAlpha));
            }
            else if (dimR.enabled) dimR.enabled = false;

            var hum = Game.Sfx.Hum;
            if (hum)
            {
                float target = inside ? 0.5f : 0f;
                hum.volume = Mathf.MoveTowards(hum.volume, target, dt * 3f);
                if (hum.volume > 0.001f)
                {
                    hum.transform.position = wc.NearestPoint;
                    if (!hum.isPlaying) hum.Play();
                }
                else if (hum.isPlaying) hum.Stop();
            }

            var b = Game.Brand != null ? Game.Brand.Active : null;
            sparkTimer -= dt;
            fallbackBuzz -= dt;
            bool spark = sparkTimer <= 0f, buzz = fallbackBuzz <= 0f;
            if (spark) sparkTimer = 0.05f;
            if (buzz) fallbackBuzz = 0.06f;
            for (int h = 0; h < 2; h++)
            {
                if (!wc.SaberInside[h]) continue;
                if (spark && b != null) Sparks(wc.SaberPoint[h], Vector3.up, b.WallTint, 4);
                if (buzz && !saberLoopClip[h]) Haptic(h, new HapticSpec(0.15f, 0.06f));
            }
        }

        public void StopWallFx()
        {
            dimAlpha = 0f;
            if (dimR) dimR.enabled = false;
            if (Game.Sfx != null && Game.Sfx.Hum) { Game.Sfx.Hum.volume = 0f; Game.Sfx.Hum.Stop(); }
            for (int h = 0; h < 2; h++) saberLoopClip[h] = false;
            XRPlatformHooks.HapticClips?.StopAll();
        }

        // ------------------------------------------------------------------ effects

        void BuildVfx(BrandPack b)
        {
            foreach (var l in vfx.Values) foreach (var ps in l) if (ps) Destroy(ps.gameObject);
            vfx.Clear();
            foreach (var prefab in new[] { b.hitVfx, b.missVfx, b.comboVfx })
            {
                if (!prefab || vfx.ContainsKey(prefab)) continue;
                var list = new List<ParticleSystem>();
                for (int i = 0; i < 4; i++)
                {
                    var ps = Instantiate(prefab, transform);
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    list.Add(ps);
                }
                vfx[prefab] = list;
            }
        }

        bool Vfx(ParticleSystem prefab, Vector3 p, Quaternion rot, Color col)
        {
            if (!prefab || !vfx.TryGetValue(prefab, out var list)) return false;
            var ps = list[0];
            list.RemoveAt(0);
            list.Add(ps);
            ps.transform.SetPositionAndRotation(p, rot);
            var main = ps.main;
            main.startColor = col;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.Play(true);
            return true;
        }

        /// <summary>Crossed blades spit sparks and buzz both hands, like the real toy.</summary>
        void UpdateClash(float dt)
        {
            clashTimer -= dt;
            var a = Game.Sabers[0];
            var b = Game.Sabers[1];
            if (clashTimer > 0f || !a || !b || Game.SaberControl == null) return;
            if (Game.SaberControl.Mode == SaberDriveMode.Bot || Game.SaberControl.Mode == SaberDriveMode.Desktop) return;
            float d = SegmentDistance(a.Base, a.Tip, b.Base, b.Tip, out Vector3 p);
            if (d > 0.04f) return;
            clashTimer = 0.05f;
            var brand = Game.Brand.Active;
            Sparks(p, Vector3.up * 0.4f, Color.Lerp(brand.leftColor, brand.rightColor, Random.value), 6);
            Haptic(0, new HapticSpec(0.35f, 0.05f));
            Haptic(1, new HapticSpec(0.35f, 0.05f));
        }

        /// <summary>Shortest distance between two segments, and the point halfway between them there.</summary>
        public static float SegmentDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 mid)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r), c = Vector3.Dot(d1, r), b = Vector3.Dot(d1, d2);
            float den = a * e - b * b;
            float s = den > 1e-7f ? Mathf.Clamp01((b * f - c * e) / den) : 0f;
            float t = e > 1e-7f ? (b * s + f) / e : 0f;
            if (t < 0f || t > 1f) { t = Mathf.Clamp01(t); s = a > 1e-7f ? Mathf.Clamp01((b * t - c) / a) : 0f; }
            Vector3 x = p1 + d1 * s, y = p2 + d2 * t;
            mid = (x + y) * 0.5f;
            return Vector3.Distance(x, y);
        }

        void Slice(Note n, CutInfo c, Color col)
        {
            var src = n.SliceSource;
            if (src == null || src.sharedMesh == null) return;
            var tr = src.transform;
            Vector3 localN = tr.InverseTransformDirection(c.planeNormal);
            Vector3 localP = tr.InverseTransformPoint(c.point);
            // Clamp the plane through the mesh so a grazing cut still splits it.
            var b = src.sharedMesh.bounds;
            localP = b.ClosestPoint(localP);
            float d = Vector3.Dot(localP - b.center, localN.normalized);
            localP -= localN.normalized * d * 0.6f;

            var a = NextDebris();
            var z = NextDebris();
            bool ok = src.sharedMesh.vertexCount <= 6000 && MeshSlicer.Slice(src.sharedMesh, localN, localP, a.mesh, z.mesh);
            if (!ok)
            {
                // Too heavy to cut in a frame (the importer warns about these): fling the whole model, with its own materials.
                a.mf.sharedMesh = src.sharedMesh;
                Launch(a, tr, n, c, col, 1f, whole: true);
                if (z.active) { z.active = false; z.go.SetActive(false); }
                return;
            }
            SlicesDone++;
            a.mf.sharedMesh = a.mesh;
            z.mf.sharedMesh = z.mesh;
            Launch(a, tr, n, c, col, 1f);
            Launch(z, tr, n, c, col, -1f);
        }

        Debris NextDebris()
        {
            // Cap at MaxDebris: reuse the oldest.
            var d = debris[debrisNext];
            debrisNext = (debrisNext + 1) % debris.Count;
            return d;
        }

        readonly Dictionary<Material, Material> burning = new Dictionary<Material, Material>();

        /// <summary>The same material with the burn-away switched on (only our own shaders have it; other models shrink).</summary>
        Material Burning(Material m)
        {
            if (!m || !m.shader.name.StartsWith("BoothSaber/")) return m;
            if (!burning.TryGetValue(m, out var copy) || !copy)
            {
                copy = new Material(m) { name = m.name + " (burning)" };
                copy.EnableKeyword("BS_DISSOLVE");
                burning[m] = copy;
            }
            return copy;
        }

        void Launch(Debris d, Transform src, Note n, CutInfo c, Color col, float side, bool whole = false)
        {
            var srcR = src.GetComponent<Renderer>();
            var brandSlice = Game.Brand.Active.sliceMaterial;
            // Drop the last user's per-slot colours first: pooled pieces are reused by other brands and models.
            if (whole)
            {
                d.mr.sharedMaterials = srcR ? srcR.sharedMaterials : new[] { Assets.Lit };
            }
            else
            {
                mats2[0] = Burning(srcR ? srcR.sharedMaterial : Assets.Lit);
                mats2[1] = brandSlice ? brandSlice : Burning(Assets.CutFace);
                d.mr.sharedMaterials = mats2;
            }
            d.slots = whole ? d.mr.sharedMaterials.Length : 1;
            for (int m = 0; m < d.slots; m++)
            {
                mpbBody.Clear();
                if (!n.TrueColours)
                {
                    mpbBody.SetColor(ColorId, col);
                    mpbBody.SetColor(BaseColorId, col);
                }
                mpbBody.SetFloat(EmissionId, 0.25f);
                mpbBody.SetFloat("_LogoRot", n.LogoRotation * Mathf.Deg2Rad);
                mpbBody.SetFloat(DissolveId, 0f);
                d.mr.SetPropertyBlock(mpbBody, m);
            }

            d.cap = !whole && !brandSlice;
            d.burns = !whole && mats2[0] && mats2[0].IsKeywordEnabled("BS_DISSOLVE");
            d.color = col;
            d.pos = src.position;
            d.rot = src.rotation;
            d.scale = src.lossyScale;
            var whole_ = n.SliceSource.sharedMesh.bounds;
            d.middle = whole_.center;
            d.half = whole_.extents;
            d.age = 0f;
            d.good = c.Good;

            // Apart along the cut and on with the swing, then the air catches them: they burst, hang and burn away.
            float force = c.Good ? Random.Range(3.4f, 4.6f) : Random.Range(1.4f, 2f);
            Vector3 push = c.planeNormal * side * force;
            push.z = Mathf.Abs(push.z) * 0.5f; // never toward the player's face / the cast camera
            Vector3 on = Vector3.ProjectOnPlane(c.swingDir, Vector3.forward) * (c.Good ? 2f : 0.8f);
            d.vel = push + on + new Vector3(0, 0.9f, 1f);
            d.spin = Vector3.Cross(c.planeNormal, c.swingDir).normalized * side * Random.Range(5f, 9f) + Random.onUnitSphere * 2.5f;

            d.whiteMf.sharedMesh = d.mf.sharedMesh;
            int parts = d.mf.sharedMesh.subMeshCount;
            if (d.white.sharedMaterials.Length != parts)
            {
                var all = new Material[parts];
                for (int m = 0; m < parts; m++) all[m] = whiteMat;
                d.white.sharedMaterials = all;
            }
            d.active = true;
            d.go.SetActive(true);
            Pose(d, 0f);
        }

        /// <summary>One frame of a flying half.</summary>
        void Pose(Debris d, float dt)
        {
            d.age += dt;
            float k = d.age / FlyTime;
            if (k >= 1f) { d.active = false; d.go.SetActive(false); return; }
            d.vel *= Mathf.Exp(-3f * dt);
            d.vel.y -= 2.6f * dt;
            d.pos += d.vel * dt;
            if (d.pos.y < 0.1f && d.vel.y < 0f) d.vel = new Vector3(d.vel.x * 0.7f, d.vel.y * -0.4f, d.vel.z * 0.7f);
            float turn = d.spin.magnitude;
            if (turn > 0.01f) d.rot = Quaternion.AngleAxis(turn * dt * Mathf.Rad2Deg, d.spin / turn) * d.rot;
            d.spin *= Mathf.Exp(-0.9f * dt);
            d.go.transform.SetPositionAndRotation(d.pos, d.rot);

            float burn = Mathf.Clamp01((k - BurnFrom) / (1f - BurnFrom));
            d.go.transform.localScale = d.burns ? d.scale : d.scale * (1f - burn);
            if (d.burns && burn > 0f)
            {
                for (int m = 0; m < d.slots; m++)
                {
                    d.mr.GetPropertyBlock(mpbBody, m);
                    mpbBody.SetFloat(DissolveId, burn);
                    d.mr.SetPropertyBlock(mpbBody, m);
                }
                if (Random.value < dt * 34f) Game.Impact.Embers(d.pos, 0.16f, d.color, 1, 0.5f);
            }
            if (d.cap)
            {
                mpbCap.Clear();
                mpbCap.SetColor(ColorId, d.color);
                mpbCap.SetFloat(EmissionId, CapHeat * Mathf.Exp(-d.age / 0.1f) + 0.12f); // molten for a quarter of a second
                mpbCap.SetVector(MiddleId, d.middle);
                mpbCap.SetVector(HalfId, d.half);
                mpbCap.SetFloat(DissolveId, burn);
                d.mr.SetPropertyBlock(mpbCap, 1);
            }

            // The block itself flashes white for two or three frames, then its own colour comes back.
            float white = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.03f, 0.09f, d.age));
            d.white.enabled = white > 0.01f && d.good;
            if (d.white.enabled)
            {
                mpbCap.Clear();
                var w = Color.Lerp(d.color, Color.white, 0.4f + 0.6f * white) * 1.7f;
                w.a = white;
                mpbCap.SetColor(ColorId, w);
                d.white.SetPropertyBlock(mpbCap);
            }
        }

        public void Sparks(Vector3 p, Vector3 dir, Color col, int count) => Game.Impact.Sparks(p, dir, col, count);

        public void ShowPop(Vector3 p, string txt, Color col, float height)
        {
            Pop best = null;
            float oldest = -1f;
            foreach (var pp in pops)
            {
                if (!pp.active) { best = pp; break; }
                if (pp.age > oldest) { oldest = pp.age; best = pp; }
            }
            best.active = true;
            best.age = 0f;
            best.life = 0.85f;
            best.size = best.lift = 1f;
            best.stamp = Game.Rig.IsXR ? 1.6f : txt.Length > 9 ? 1.7f : 2.4f;
            var view = Game.Rig.Cam;
            if (!Game.Rig.IsXR)
            {
                // On a TV: always inside the picture, and in front of the flying halves (closer and smaller = same size).
                const float near = 0.5f;
                Vector3 at = view.WorldToViewportPoint(p);
                at.x = Mathf.Clamp(at.x, 0.16f, 0.84f);
                at.y = Mathf.Clamp(at.y, 0.2f, 0.84f);
                at.z = Mathf.Max(at.z, 0.6f) * near;
                p = view.ViewportToWorldPoint(at);
                best.size = best.lift = near;
            }
            best.start = p;
            best.color = col;
            best.text.text = txt;
            UIKit.SetHeight(best.text, height);
            best.text.color = col;
            best.t.position = p;
            best.t.gameObject.SetActive(true);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            UpdateWallFx(dt);
            int active = 0;
            foreach (var d in debris)
            {
                if (!d.active) continue;
                active++;
                Pose(d, dt);
            }
            ActiveDebris = active;

            UpdateClash(dt);
            UpdateRing(floorRing, dt, 4.5f);

            var cam = Game.Rig != null && Game.Rig.Cam != null ? Game.Rig.Cam.transform : null;
            foreach (var p in pops)
            {
                if (!p.active) continue;
                p.age += dt;
                float k = p.age / p.life;
                if (k >= 1f) { p.active = false; p.t.gameObject.SetActive(false); continue; }
                float ease = 1f - (1f - k) * (1f - k);
                p.t.position = p.start + Vector3.up * 0.3f * ease * p.lift;
                if (cam) p.t.rotation = Quaternion.LookRotation(p.t.position - cam.position);
                // Stamped: in at more than double size, through a little too small, rest, then stretched away.
                float pop = k < 0.08f ? Mathf.Lerp(p.stamp, 0.86f, k / 0.08f) : k < 0.17f ? Mathf.Lerp(0.86f, 1.04f, (k - 0.08f) / 0.09f) : Mathf.Lerp(1.04f, 1f, (k - 0.17f) / 0.08f);
                float go = Mathf.Clamp01((k - 0.62f) / 0.38f);
                p.t.localScale = new Vector3(pop * (1f + 0.35f * go * go), pop * (1f - 0.5f * go * go), pop) * p.size;
                var c = Color.Lerp(Color.white, p.color, (k - 0.05f) / 0.13f); c.a = 1f - go;
                p.text.color = c;
            }
        }

        void UpdateRing(Ring r, float dt, float maxSize)
        {
            if (!r.active) return;
            r.age += dt;
            float k = r.age / r.life;
            if (k >= 1f) { r.active = false; r.t.gameObject.SetActive(false); return; }
            float s = Mathf.Lerp(0.1f, maxSize * r.size, 1f - (1f - k) * (1f - k));
            r.t.localScale = new Vector3(s, s, s);
            var c = r.color; c.a = 1f - k;
            BrandColor.Apply(r.r, c);
        }
    }
}
