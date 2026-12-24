using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Applies the active BrandPack: note/bomb/saber prototypes, colours, logo, sounds.
    /// The brands come from Resources/BrandCatalog, which lists only what this build is meant to contain.
    /// </summary>
    public class BrandManager : MonoBehaviour
    {
        public BrandPack Active { get; private set; }
        public readonly List<BrandPack> Packs = new List<BrandPack>();
        public event Action<BrandPack> BrandChanged;

        public Note LeftProto { get; private set; }
        public Note RightProto { get; private set; }
        public Note BombProto { get; private set; }
        public Material NoteMaterial { get; private set; }

        Transform protoRoot;
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        readonly List<GameObject> props = new List<GameObject>();

        void Awake()
        {
            protoRoot = new GameObject("BrandPrototypes").transform;
            protoRoot.SetParent(transform, false);
            protoRoot.gameObject.SetActive(false);
            Packs.AddRange(BrandCatalog.LoadBrands());
            Packs.Sort((a, b) => a.brandId == "demo" ? -1 : b.brandId == "demo" ? 1 : string.Compare(a.brandName, b.brandName, StringComparison.Ordinal));
        }

        public void ApplySaved()
        {
            var cli = CommandLine.Get("-brand");
            var id = cli ?? Settings.BrandId;
            var pack = Packs.Find(p => p.brandId == id) ?? Packs[0];
            Apply(pack, persist: cli == null); // a command-line brand is for this session only
        }

        /// <summary>Brand changes rebuild note pools, so they're refused while a run is active.</summary>
        public bool CanSwitch => Game.Spawner == null || !Game.Spawner.Running || (Game.Flow != null && Game.Flow.State == BoothState.Attract);

        public bool Cycle(int delta)
        {
            if (!CanSwitch) return false;
            int i = Packs.IndexOf(Active);
            i = (i + delta + Packs.Count) % Packs.Count;
            Apply(Packs[i]);
            return true;
        }

        public void Apply(BrandPack pack, bool persist = true)
        {
            Active = pack;
            // "-environment Stage" previews another arena in a build (never in the editor, where it would change the brand file).
            if (!Application.isEditor && System.Enum.TryParse(CommandLine.Get("-environment", ""), true, out EnvironmentPreset env)) pack.environment = env;
            if (persist) Settings.BrandId = pack.brandId;

            foreach (Transform c in protoRoot) Destroy(c.gameObject);
            foreach (var o in owned) if (o) Destroy(o);
            owned.Clear();

            NoteMaterial = Assets.MakeBlock("BS_Note_" + pack.brandId, pack.logo, pack.logoTintMode != LogoTintMode.Full);
            owned.Add(NoteMaterial);

            LeftProto = BuildNote(NoteKind.Left, pack.leftNotePrefab);
            RightProto = BuildNote(NoteKind.Right, pack.rightNotePrefab);
            BombProto = BuildBomb(pack.bombPrefab);

            if (Game.Spawner) Game.Spawner.Rebuild(LeftProto, RightProto, BombProto);
            // Rebuild sabers so a brand's custom saber prefab is swapped in too.
            for (int h = 0; h < 2; h++)
            {
                var old = Game.Sabers[h];
                if (!old) continue;
                var s = BuildSaber(h);
                s.transform.SetParent(old.transform.parent, false);
                s.transform.SetPositionAndRotation(old.transform.position, old.transform.rotation);
                Game.Sabers[h] = s;
                Destroy(old.gameObject);
            }
            foreach (var p in props) if (p) Destroy(p);
            props.Clear();
            if (pack.environmentProps != null)
                foreach (var p in pack.environmentProps) if (p) props.Add(Instantiate(p));

            UIKit.SetFont(pack.font, transform.parent);
            if (Game.Rig) Game.Rig.SetPassthrough(Settings.Passthrough);
            BrandChanged?.Invoke(pack);
            Debug.Log("[Brand] Active: " + pack.brandName);
        }

        Note BuildNote(NoteKind kind, GameObject customVisual)
        {
            var root = new GameObject(kind + "Note");
            root.transform.SetParent(protoRoot, false);
            var note = root.AddComponent<Note>();

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            note.Visual = visual;

            var tinted = new List<Renderer>();
            if (customVisual != null)
            {
                var inst = Instantiate(customVisual, visual, false);
                inst.name = "Model";
                note.SliceSource = LargestMesh(inst);
                note.TrueColours = Active.logoTintMode != LogoTintMode.Full;
                if (Active.logoTintMode == LogoTintMode.Full) tinted.AddRange(inst.GetComponentsInChildren<Renderer>(true));
                if (Active.logoTintMode == LogoTintMode.RimGlow)
                {
                    // The model keeps its own colours; a glowing cage shows which hand it belongs to.
                    var fm = MeshFactory.Frame(Cfg.NoteVisual + 0.03f, 0.016f);
                    owned.Add(fm);
                    tinted.Add(AddMesh(visual, "Frame", fm, FrameMaterial));
                }
            }
            else
            {
                var mesh = MeshFactory.BevelCube(Cfg.NoteVisual, 0.03f);
                owned.Add(mesh);
                var r = AddMesh(visual, "Cube", mesh, NoteMaterial);
                note.SliceSource = r.GetComponent<MeshFilter>();
                tinted.Add(r);
            }

            // Direction marks sit in front of any model, so every brand reads the same way: chevron = cut along it,
            // ring = cut from any side.
            float front = -Cfg.NoteVisual * 0.5f - 0.006f;
            var am = MeshFactory.Chevron(0.36f, 0.075f, 0.06f);
            owned.Add(am);
            note.Arrow = AddMesh(visual, "Arrow", am, Assets.WhiteGlow).transform;
            note.Arrow.localPosition = new Vector3(0, -0.06f, front);
            var dm = MeshFactory.Annulus(0.155f, 0.185f);
            owned.Add(dm);
            note.Dot = AddMesh(visual, "Dot", dm, Assets.WhiteGlow).transform;
            note.Dot.localPosition = new Vector3(0, 0, front);

            var tint = root.AddComponent<BrandColor>();
            tint.targets = tinted.ToArray();
            note.Tint = tint;
            return note;
        }

        static Material frameMat;
        static Material FrameMaterial => frameMat ? frameMat : (frameMat = Assets.MakeAdditive("BS_Frame", Assets.White));

        static Renderer AddMesh(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        /// <summary>The mesh that gets sliced. The importer merges models into one mesh; for others take the biggest part.</summary>
        static MeshFilter LargestMesh(GameObject go)
        {
            MeshFilter best = null; int most = -1;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh && mf.sharedMesh.vertexCount > most) { most = mf.sharedMesh.vertexCount; best = mf; }
            return best;
        }

        Note BuildBomb(GameObject customVisual)
        {
            var root = new GameObject("Bomb");
            root.transform.SetParent(protoRoot, false);
            var note = root.AddComponent<Note>();
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            note.Visual = visual;

            if (customVisual != null)
            {
                Instantiate(customVisual, visual, false).name = "Model";
            }
            else
            {
                // Black sphere with capsule-ish spikes, merged into one mesh (one draw call).
                var sphere = MeshFactory.Sphere(0.17f, 10, 14);
                var spike = MeshFactory.Cylinder(0.045f, 0.0f, 0.13f, 8);
                var parts = new List<(Mesh, Matrix4x4)> { (sphere, Matrix4x4.identity) };
                Vector3[] dirs = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back,
                                   new Vector3(1,1,1), new Vector3(-1,1,-1), new Vector3(1,-1,-1), new Vector3(-1,-1,1) };
                foreach (var d in dirs)
                {
                    var rot = Quaternion.LookRotation(d.normalized, Mathf.Abs(d.normalized.y) > 0.9f ? Vector3.forward : Vector3.up);
                    parts.Add((spike, Matrix4x4.TRS(d.normalized * 0.13f, rot, Vector3.one)));
                }
                var mesh = MeshFactory.Combine("BombMesh", parts.ToArray());
                Destroy(sphere); Destroy(spike);
                owned.Add(mesh);
                var go = new GameObject("BombMesh");
                go.transform.SetParent(visual, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mat = Assets.MakeLit("BS_Bomb", Color.white, 0f);
                mat.SetFloat("_Rim", 1.2f);
                owned.Add(mat);
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            }
            var tint = root.AddComponent<BrandColor>();
            tint.targets = visual.GetComponentsInChildren<Renderer>(true);
            note.Tint = tint;
            return note;
        }

        // Procedural saber parts are shared by both sabers and every brand (tinted per renderer through property
        // blocks), so rebuilding sabers on a brand switch allocates nothing and leaks nothing.
        static Mesh handleMesh, bladeMesh, glowMesh;
        static Material handleMat, bladeMat, glowMat, trailMat;

        static void EnsureSaberParts()
        {
            if (!handleMesh) handleMesh = MeshFactory.Cylinder(0.022f, 0.022f, 0.2f, 12);
            if (!bladeMesh) bladeMesh = MeshFactory.Cylinder(0.016f, 0.012f, Cfg.BladeLength, 10);
            if (!glowMesh) glowMesh = MeshFactory.Cylinder(0.05f, 0.042f, Cfg.BladeLength + 0.03f, 14, caps: false);
            if (!handleMat) handleMat = Assets.MakeLit("BS_Handle", new Color(0.25f, 0.27f, 0.3f), 0.05f);
            if (!bladeMat) bladeMat = new Material(Assets.BladeShader) { name = "BS_Blade" };
            if (!glowMat) glowMat = new Material(Assets.HaloShader) { name = "BS_BladeGlow", renderQueue = 3044 };
            if (!trailMat) trailMat = Assets.MakeAdditive("BS_Trail", Assets.White, 3045);
        }

        /// <summary>Build a saber: grip handle + glowing blade + trail. +Z is the blade axis.</summary>
        public Saber BuildSaber(int hand)
        {
            var pack = Active;
            var root = new GameObject(hand == 0 ? "Saber_L" : "Saber_R");
            var saber = root.AddComponent<Saber>();
            saber.Hand = hand;
            var visual = new GameObject("Visual").transform; // what is drawn; can lag behind the real blade on a hit
            visual.SetParent(root.transform, false);
            saber.Visual = visual;
            EnsureSaberParts();

            if (pack != null && pack.saberPrefab != null)
            {
                Instantiate(pack.saberPrefab, visual, false);
                var tint = root.AddComponent<BrandColor>();
                tint.targets = root.GetComponentsInChildren<Renderer>(true);
                saber.Tint = tint;
            }
            else
            {
                var handle = new GameObject("Handle");
                handle.transform.SetParent(visual, false);
                handle.transform.localPosition = new Vector3(0, 0, -0.18f);
                handle.AddComponent<MeshFilter>().sharedMesh = handleMesh;
                handle.AddComponent<MeshRenderer>().sharedMaterial = handleMat;

                var blade = new GameObject("Blade");
                blade.transform.SetParent(visual, false);
                blade.AddComponent<MeshFilter>().sharedMesh = bladeMesh;
                blade.AddComponent<MeshRenderer>().sharedMaterial = bladeMat;

                var glow = new GameObject("Glow");
                glow.transform.SetParent(visual, false);
                glow.AddComponent<MeshFilter>().sharedMesh = glowMesh;
                glow.AddComponent<MeshRenderer>().sharedMaterial = glowMat;

                var tint = root.AddComponent<BrandColor>();
                tint.targets = new Renderer[] { blade.GetComponent<Renderer>(), glow.GetComponent<Renderer>() };
                saber.Tint = tint;
            }

            var tip = new GameObject("Tip").transform;
            tip.SetParent(root.transform, false);
            tip.localPosition = new Vector3(0, 0, Cfg.BladeLength);
            saber.TipPoint = tip;

            saber.Trail = SaberTrail.Create(root, trailMat);

            if (pack != null) saber.SetColor(hand == 0 ? pack.leftColor : pack.rightColor);
            return saber;
        }
    }
}
