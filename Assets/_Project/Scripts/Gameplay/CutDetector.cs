using System;
using UnityEngine;

namespace BoothSaber
{
    public enum CutVerdict { Good, WrongColor, WrongDirection }

    public struct CutInfo
    {
        public Saber saber;
        public CutVerdict verdict;
        public bool Good => verdict == CutVerdict.Good;
        public Vector3 point;          // world point on the blade closest to the note centre
        public Vector3 swingDir;       // normalized tip velocity
        public Vector3 planeNormal;    // cut plane normal (= rotation axis of the swing)
        public float speed;
        public float dirError;         // degrees
        public float timingErrorMs;    // + = late
        public Timing timing;
        public float accuracyPts;      // 0-15
        public int preSwingPts;        // 0-70
        public float songTime;
        public Color color;
    }

    /// <summary>
    /// Swept-quad cut detection (no physics colliders on the blade): the area the blade swept between
    /// last frame and this frame is tested against each in-window note's box. Fast swings can't tunnel.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class CutDetector : MonoBehaviour
    {
        public event Action<Note, CutInfo> NoteCut;
        public event Action<Note, Saber> BombHit;

        public int SweepTests { get; private set; }

        void Update()
        {
            var sp = Game.Spawner;
            if (sp == null || !sp.Running || Game.Conductor.IsPaused) return;
            for (int s = 0; s < 2; s++)
            {
                var saber = Game.Sabers[s];
                if (saber != null && saber.CuttingEnabled && saber.HasPrev) Check(saber);
            }
        }

        void Check(Saber s)
        {
            var list = Game.Spawner.Active;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (i >= list.Count) continue;
                var n = list[i];
                if (n.Resolved || !n.InWindow) continue;
                SweepTests++;
                float half = n.IsBomb ? Cfg.BombHitRadius : Cfg.NoteHitbox * 0.5f;
                // On a TV a block counts as standing on the hit line for the whole window: swing through its lane on the
                // beat and it is cut, exactly there. In a headset the blade has to reach the block itself.
                Vector3 flying = n.transform.position;
                bool onLine = Game.Mode != BoothMode.Quest && !n.IsBomb;
                if (onLine) n.transform.position = new Vector3(flying.x, n.Lane.y, Cfg.HitZ);
                if (!SweptQuadHitsBox(n.transform, half, s.PrevBase, s.PrevTip, s.Tip, s.Base)) { n.transform.position = flying; continue; }

                if (n.IsBomb)
                {
                    n.Resolved = true;
                    BombHit?.Invoke(n, s);
                    continue;
                }

                // Slow contact doesn't cut (no accidental bad cuts from a resting blade).
                if (Mathf.Max(s.TipSpeed, s.ArmSlash.magnitude) < Cfg.MinCutSpeed) { n.transform.position = flying; continue; }

                var info = Evaluate(n, s);
                // Winding up through a block that isn't due yet is not a mistake.
                if (onLine && !info.Good && info.timing != Timing.Perfect && info.timingErrorMs < 0f) { n.transform.position = flying; continue; }
                NoteCut?.Invoke(n, info);
            }
        }

        public static CutInfo Evaluate(Note n, Saber s)
        {
            // A webcam corrects the blade in small jumps; the path of the arm over the last pictures is the honest direction.
            Vector3 vel = s.ArmSlash.sqrMagnitude > 0.25f ? (Vector3)s.ArmSlash : s.TipVelocity;
            Vector3 center = n.transform.position;
            var info = new CutInfo { saber = s, speed = Mathf.Max(s.TipSpeed, s.ArmSlash.magnitude), songTime = Game.Conductor != null ? Game.Conductor.SongTime : 0f };
            info.swingDir = vel.sqrMagnitude > 1e-8f ? vel.normalized : Vector3.down;
            Vector3 blade = (s.Tip - s.Base).normalized;
            Vector3 normal = Vector3.Cross(blade, info.swingDir);
            info.planeNormal = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.right;
            info.point = ClosestPointOnSegment(s.Base, s.Tip, center);
            info.timingErrorMs = (info.songTime - n.HitTime) * 1000f;
            info.timing = Cfg.Judge(info.timingErrorMs);

            bool colorOK = (int)n.Kind == s.Hand;
            var swing2 = new Vector2(vel.x, vel.y);
            info.dirError = n.AnyDir ? 0f : (swing2.sqrMagnitude > 1e-6f ? Vector2.Angle(swing2, n.CutDir) : 180f);
            bool dirOK = n.AnyDir || info.dirError <= Cfg.DirTolerance;
            info.verdict = !colorOK ? CutVerdict.WrongColor : !dirOK ? CutVerdict.WrongDirection : CutVerdict.Good;

            float dist = Mathf.Abs(Vector3.Dot(center - s.Base, info.planeNormal));
            info.accuracyPts = 15f * (1f - Mathf.Clamp01(dist / Cfg.AccuracyFalloff));
            float pre = s.PreSwingAngle(info.planeNormal);
            info.preSwingPts = Mathf.RoundToInt(70f * Mathf.Clamp01(pre / Cfg.PreSwingFull));
            return info;
        }

        public static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-8f));
            return a + ab * t;
        }

        // ------------------------------------------------------------ geometry

        /// <summary>Quad (a,b,c,d) in world space vs the note's local cube of half-size h.</summary>
        public static bool SweptQuadHitsBox(Transform box, float h, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 la = box.InverseTransformPoint(a), lb = box.InverseTransformPoint(b);
            Vector3 lc = box.InverseTransformPoint(c), ld = box.InverseTransformPoint(d);
            var half = new Vector3(h, h, h);
            return TriBox(half, la, lb, lc) || TriBox(half, la, lc, ld);
        }

        /// <summary>Akenine-Möller triangle/AABB SAT test (box centred at origin). Handles degenerate triangles.</summary>
        public static bool TriBox(Vector3 h, Vector3 v0, Vector3 v1, Vector3 v2)
        {
            // Box face normals.
            if (Mathf.Max(v0.x, Mathf.Max(v1.x, v2.x)) < -h.x || Mathf.Min(v0.x, Mathf.Min(v1.x, v2.x)) > h.x) return false;
            if (Mathf.Max(v0.y, Mathf.Max(v1.y, v2.y)) < -h.y || Mathf.Min(v0.y, Mathf.Min(v1.y, v2.y)) > h.y) return false;
            if (Mathf.Max(v0.z, Mathf.Max(v1.z, v2.z)) < -h.z || Mathf.Min(v0.z, Mathf.Min(v1.z, v2.z)) > h.z) return false;

            Vector3 e0 = v1 - v0, e1 = v2 - v1, e2 = v0 - v2;
            if (!Axis(new Vector3(0, -e0.z, e0.y), h, v0, v1, v2)) return false;
            if (!Axis(new Vector3(0, -e1.z, e1.y), h, v0, v1, v2)) return false;
            if (!Axis(new Vector3(0, -e2.z, e2.y), h, v0, v1, v2)) return false;
            if (!Axis(new Vector3(e0.z, 0, -e0.x), h, v0, v1, v2)) return false;
            if (!Axis(new Vector3(e1.z, 0, -e1.x), h, v0, v1, v2)) return false;
            if (!Axis(new Vector3(e2.z, 0, -e2.x), h, v0, v1, v2)) return false;
            if (!Axis(new Vector3(-e0.y, e0.x, 0), h, v0, v1, v2)) return false;
            if (!Axis(new Vector3(-e1.y, e1.x, 0), h, v0, v1, v2)) return false;
            if (!Axis(new Vector3(-e2.y, e2.x, 0), h, v0, v1, v2)) return false;

            Vector3 n = Vector3.Cross(e0, e1);
            if (n.sqrMagnitude > 1e-12f && !Axis(n, h, v0, v1, v2)) return false;
            return true;
        }

        static bool Axis(Vector3 a, Vector3 h, Vector3 v0, Vector3 v1, Vector3 v2)
        {
            if (a.sqrMagnitude < 1e-12f) return true; // degenerate axis can't separate
            float p0 = Vector3.Dot(a, v0), p1 = Vector3.Dot(a, v1), p2 = Vector3.Dot(a, v2);
            float r = h.x * Mathf.Abs(a.x) + h.y * Mathf.Abs(a.y) + h.z * Mathf.Abs(a.z);
            float mn = Mathf.Min(p0, Mathf.Min(p1, p2)), mx = Mathf.Max(p0, Mathf.Max(p1, p2));
            return !(mn > r || mx < -r);
        }
    }
}
