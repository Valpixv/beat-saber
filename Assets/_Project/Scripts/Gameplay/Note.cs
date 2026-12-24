using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Standard note root: NoteRoot (this, scripts) → Visual (any mesh) + Arrow decal.
    /// Scripts never touch the mesh, so any BrandPack model drops into Visual.
    /// Position is computed from the song clock every frame (never accumulated deltaTime).
    /// </summary>
    public class Note : MonoBehaviour
    {
        public Transform Visual;
        public Transform Arrow;
        public Transform Dot;
        public BrandColor Tint;
        public MeshFilter SliceSource;
        [Tooltip("Model keeps its own colours (hand colour is on the frame), so its debris isn't tinted either")]
        public bool TrueColours;

        [System.NonSerialized] public NoteData Data;
        [System.NonSerialized] public bool Resolved;
        [System.NonSerialized] public bool Missed;
        [System.NonSerialized] public Vector3 Lane;
        [System.NonSerialized] public Vector2 CutDir;
        [System.NonSerialized] public bool AnyDir;
        [System.NonSerialized] public int Serial;

        public float HitTime => Data.time;
        public NoteKind Kind => Data.kind;
        public bool IsBomb => Data.kind == NoteKind.Bomb;
        public float Z => transform.position.z;
        public bool InWindow
        {
            get { float z = Z; return z <= Cfg.HitZ + Cfg.WindowFront && z >= Cfg.HitZ - Cfg.WindowBack; }
        }

        /// <summary>Degrees the front logo is turned back so it stays upright (debris copies it).</summary>
        public float LogoRotation { get; private set; }

        float spin;

        public void Setup(NoteData d, Color color, int serial)
        {
            Data = d;
            Serial = serial;
            Resolved = false;
            Missed = false;
            Lane = Cfg.LanePos(d.x, d.y);
            AnyDir = d.dir == 8 || IsBomb;
            float ang = 0f;
            if (!IsBomb)
            {
                Vector2 v = Cfg.DirVector(d.dir);
                ang = (d.dir == 8 ? 0f : Cfg.DirAngle(v)) + d.angle;
                CutDir = Quaternion.Euler(0, 0, d.angle) * (Vector3)v;
            }
            transform.rotation = Quaternion.Euler(0, 0, ang);
            if (Arrow) Arrow.gameObject.SetActive(!AnyDir);
            if (Dot) Dot.gameObject.SetActive(AnyDir && !IsBomb);
            if (Visual) { Visual.localScale = Vector3.one; Visual.localRotation = Quaternion.identity; }
            if (Tint) { Tint.SetColor(color, 0.15f); Tint.SetLogoRotation(ang); }
            LogoRotation = ang;
            spin = Random.Range(-90f, 90f);
        }

        public void UpdatePose(float songTime)
        {
            float dt = HitTime - songTime;
            float z = Cfg.HitZ + dt * Cfg.NoteSpeed;
            // Jump-in: notes rise and scale in over the first part of their flight.
            float travel = Mathf.Clamp01(1f - dt / Cfg.TravelTime);
            float appear = Mathf.Clamp01(travel / 0.15f);
            float ease = 1f - (1f - appear) * (1f - appear);
            var p = new Vector3(Lane.x, Lane.y - (1f - ease) * 1.2f, z);
            transform.position = p;
            if (Visual)
            {
                Visual.localScale = Vector3.one * Mathf.Lerp(0.3f, 1f, ease);
                if (IsBomb) Visual.localRotation = Quaternion.Euler(0, songTime * spin, songTime * spin * 0.5f);
            }
        }

        public void ShowMissed(Color grey)
        {
            Missed = true;
            if (Tint) Tint.SetColor(grey, 0f);
            if (Arrow) Arrow.gameObject.SetActive(false);
        }
    }
}
