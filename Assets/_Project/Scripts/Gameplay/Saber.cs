using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Tracks blade base/tip each frame (ring buffer), swing speed and swing angle.
    /// The transform's +Z is the blade axis; drivers (XR / desktop / bot) set the transform before this samples.
    /// </summary>
    [DefaultExecutionOrder(-400)]
    public class Saber : MonoBehaviour
    {
        public int Hand;                 // 0 left (red), 1 right (blue)
        public BrandColor Tint;
        public Transform TipPoint;
        public SaberTrail Trail;
        /// <summary>Everything that is drawn.</summary>
        public Transform Visual;

        public Vector3 Base { get; private set; }
        public Vector3 Tip { get; private set; }
        public Vector3 PrevBase { get; private set; }
        public Vector3 PrevTip { get; private set; }
        public Vector3 TipVelocity { get; private set; }
        public float TipSpeed { get; private set; }
        public bool HasPrev { get; private set; }
        public Vector3 BladeDir => transform.forward;
        [System.NonSerialized] public bool CuttingEnabled;
        /// <summary>Webcam play: speed and direction of the arm's slash, which decides the cut. Zero = the blade's own movement does.</summary>
        [System.NonSerialized] public Vector2 ArmSlash;

        // 10-frame base/tip buffer (sweeps) + longer direction history (pre-swing angle).
        const int Ring = 10;
        readonly Vector3[] ringBase = new Vector3[Ring], ringTip = new Vector3[Ring];
        int ringHead;

        const int Hist = 120;
        readonly Vector3[] dirs = new Vector3[Hist];
        readonly float[] times = new float[Hist];
        int head, count;

        Color baseColor = Color.white;
        float glow, flash;
        float whooshCooldown;

        void Update() { Sample(); }

        public void Sample()
        {
            Vector3 b = transform.position;
            Vector3 t = b + transform.forward * Cfg.BladeLength;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            if (HasPrev)
            {
                PrevBase = Base;
                PrevTip = Tip;
                TipVelocity = (t - Tip) / dt;
            }
            else
            {
                PrevBase = b;
                PrevTip = t;
                TipVelocity = Vector3.zero;
            }
            Base = b;
            Tip = t;
            TipSpeed = TipVelocity.magnitude;
            HasPrev = true;
            if (Trail) Trail.Add(b, t);

            ringBase[ringHead] = b; ringTip[ringHead] = t; ringHead = (ringHead + 1) % Ring;
            dirs[head] = transform.forward;
            times[head] = Time.time;
            head = (head + 1) % Hist;
            if (count < Hist) count++;

            // Fast-swing whoosh.
            whooshCooldown -= Time.deltaTime;
            if (CuttingEnabled && TipSpeed > 7f && whooshCooldown <= 0f && Game.Sfx != null)
            {
                Game.Sfx.Whoosh(t, Mathf.InverseLerp(7f, 16f, TipSpeed));
                whooshCooldown = 0.35f;
            }

            // Glow pulse decay.
            if (glow > 0f || flash > 0f)
            {
                glow = Mathf.MoveTowards(glow, 0f, Time.deltaTime * 6f);
                flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 2.5f);
                ApplyGlow();
            }
        }

        /// <summary>Forget history (teleports, driver switches) so no giant sweep is produced.</summary>
        public void ResetHistory()
        {
            HasPrev = false;
            count = 0;
            TipVelocity = Vector3.zero;
            TipSpeed = 0f;
            if (Trail) Trail.Clear();
        }

        /// <summary>Accumulated rotation (deg) about a consistent axis going back in time.</summary>
        public float PreSwingAngle(Vector3 axis, float maxAge = 0.5f)
        {
            if (count < 2) return 0f;
            float sum = 0f;
            float now = Time.time;
            int idx = (head - 1 + Hist) % Hist;
            for (int k = 0; k < count - 1; k++)
            {
                int prev = (idx - 1 + Hist) % Hist;
                if (now - times[prev] > maxAge) break;
                Vector3 a = dirs[prev], b = dirs[idx];
                float ang = Vector3.Angle(a, b);
                if (ang > 0.05f)
                {
                    Vector3 cr = Vector3.Cross(a, b).normalized;
                    if (Vector3.Dot(cr, axis) < 0.3f) break;
                    sum += ang;
                }
                idx = prev;
            }
            return sum;
        }

        /// <summary>Rotation in the last frame about the axis; negative if it reversed/left the plane.</summary>
        public float LastStepAngle(Vector3 axis)
        {
            if (count < 2) return 0f;
            int i1 = (head - 1 + Hist) % Hist, i0 = (head - 2 + Hist) % Hist;
            float ang = Vector3.Angle(dirs[i0], dirs[i1]);
            if (ang < 0.05f) return 0f;
            Vector3 cr = Vector3.Cross(dirs[i0], dirs[i1]).normalized;
            return Vector3.Dot(cr, axis) < 0.3f ? -1f : ang;
        }

        public void SetColor(Color c)
        {
            baseColor = c;
            ApplyGlow();
            if (Trail) Trail.SetColor(c);
        }

        public void PulseHit(float power = 1f)
        {
            glow = Mathf.Max(glow, 0.4f + power);
            if (Trail) Trail.Boost(power);
            ApplyGlow();
        }
        public void FlashMultiplier() { flash = 1f; ApplyGlow(); }

        void ApplyGlow()
        {
            if (Tint) Tint.SetColor(baseColor, 1.2f + glow * 2.4f + flash * 3f);
        }
    }
}
