using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Turns the 33 body points of a webcam picture into game space for Motion mode. Every player is scaled to the same
    /// body, so tall and small people, near or far from the camera, reach the same lanes. Pure maths (no camera, no AI),
    /// so it can be tested.
    /// <para>Points: x, y in picture pixels, y up, not mirrored. The player faces the camera, so x is flipped: their
    /// right hand moves the right saber on the right side.</para>
    /// <para>The forearm aims the saber: elbow to wrist, carried on past the hand, is where the blade crosses the line on
    /// which blocks are cut. Fingers don't matter. The path of the wrist decides the direction of a cut.</para>
    /// </summary>
    public class BodyMapper
    {
        public const int Points = 33;
        // Scaled body, in metres: what a 1.7 m player measures in the headset version.
        public const float ShoulderY = 1.35f;
        const float Torso = 0.5f, Shoulders = 0.36f;
        /// <summary>How far past the wrist the arm aims, in forearms. Enough to reach the outer lanes with a straight arm.</summary>
        const float Carry = 0.8f;
        /// <summary>Below this a point is hidden or guessed (RTMPose: 0.5 to 0.9 when visible, under 0.2 when not).</summary>
        const float Sure = 0.28f;
        /// <summary>Camera + driver delay before a picture reaches us, added to the prediction.</summary>
        public const float CameraDelay = 0.04f;
        const float MaxAhead = 0.09f;

        public bool Present { get; private set; }
        public bool Measured { get; private set; }
        public float HandsRaised { get; private set; }
        public float PixelsPerMetre { get; private set; }

        float centreX, shoulderPx;
        double lastTime = -1, lostSince = -1;
        OneEuro head = new OneEuro(1.5f, 1.2f);
        readonly OneEuro[] wrist = { new OneEuro(1.8f, 2.6f), new OneEuro(1.8f, 2.6f) };
        readonly OneEuro[] aim = { new OneEuro(1.8f, 2.6f), new OneEuro(1.8f, 2.6f) };
        readonly double[] seen = { -1, -1 };
        readonly Vector3[] forearm = new Vector3[2];

        // The last wrist positions as measured, newest at "head": a slash is read from its path.
        const int Path = 8;
        readonly Vector2[,] path = new Vector2[2, Path];
        readonly double[,] pathTime = new double[2, Path];
        readonly int[] pathHead = new int[2], pathCount = new int[2];

        // BlazePose numbers: nose, shoulders, elbows, wrists, hips (left, right of the player).
        const int Nose = 0;
        static readonly int[] Sh = { 11, 12 }, El = { 13, 14 }, Wr = { 15, 16 }, Hip = { 23, 24 };

        /// <summary>Forget this player: the next one is measured from scratch.</summary>
        public void Reset()
        {
            Measured = false;
            PixelsPerMetre = 0f;
            HandsRaised = 0f;
            seen[0] = seen[1] = -1;
            head.Reset();
            for (int h = 0; h < 2; h++) ResetArm(h);
        }

        void ResetArm(int h) { wrist[h].Reset(); aim[h].Reset(); forearm[h] = Vector3.zero; pathCount[h] = 0; }

        public bool ArmSeen(int h) => Present && lastTime >= 0 && lastTime - seen[h] < 0.1 && seen[h] >= 0;

        /// <summary>No person in this picture.</summary>
        public void Lost(double time)
        {
            if (lostSince < 0) lostSince = time;
            HandsRaised = 0f;
            if (time - lostSince > 0.4) Present = false;
            if (time - lostSince > 4.0 && PixelsPerMetre > 0f) Reset(); // probably someone else next
        }

        /// <param name="conf">0..1 per point: how sure the model is that it sees it</param>
        public void Add(Vector2[] p, float[] conf, double time)
        {
            if (Mathf.Min(conf[Sh[0]], conf[Sh[1]]) < Sure) { Lost(time); return; }
            float dt = lastTime < 0 ? 0f : Mathf.Clamp((float)(time - lastTime), 0f, 0.2f);
            lastTime = time;
            lostSince = -1;
            Present = true;

            Vector2 mid = (p[Sh[0]] + p[Sh[1]]) * 0.5f, hips = (p[Hip[0]] + p[Hip[1]]) * 0.5f;
            // Whichever is larger: ducking or leaning shortens the torso, turning sideways narrows the shoulders.
            float ppm = Vector2.Distance(p[Sh[0]], p[Sh[1]]) / Shoulders;
            if (Mathf.Min(conf[Hip[0]], conf[Hip[1]]) > Sure) ppm = Mathf.Max(ppm, Vector2.Distance(mid, hips) / Torso);
            if (ppm < 1f) { Lost(time); return; }

            bool up = p[Wr[0]].y > p[Nose].y && p[Wr[1]].y > p[Nose].y && conf[Wr[0]] > Sure && conf[Wr[1]] > Sure;
            HandsRaised = up ? HandsRaised + dt : 0f;

            if (PixelsPerMetre <= 0f) { PixelsPerMetre = ppm; centreX = mid.x; shoulderPx = mid.y; }
            else if (!Measured || HandsRaised > 0.4f)
            {
                // Standing on the mark with both hands up is the measuring pose; until then a slow average is used.
                float k = 1f - Mathf.Exp(-dt * (HandsRaised > 0.4f ? 6f : 1.5f));
                PixelsPerMetre = Mathf.Lerp(PixelsPerMetre, ppm, k);
                centreX = Mathf.Lerp(centreX, mid.x, k);
                shoulderPx = Mathf.Lerp(shoulderPx, mid.y, k);
                if (HandsRaised > 1f) Measured = true;
            }
            else centreX = Mathf.Lerp(centreX, mid.x, 1f - Mathf.Exp(-dt / 25f)); // people drift off the mark during a song

            head.Add(ToGame(p[Nose]) + new Vector3(0, 0.03f, 0), time);
            for (int h = 0; h < 2; h++)
            {
                if (conf[Wr[h]] < Sure) continue;
                if (seen[h] < 0 || time - seen[h] > 0.3) ResetArm(h);
                seen[h] = time;
                Vector3 w = ToGame(p[Wr[h]]);
                if (conf[El[h]] >= Sure) forearm[h] = Vector3.ClampMagnitude(w - ToGame(p[El[h]]), 0.35f);
                wrist[h].Add(w, time);
                aim[h].Add(w + forearm[h] * Carry, time);
                pathHead[h] = (pathHead[h] + 1) % Path;
                path[h, pathHead[h]] = w;
                pathTime[h, pathHead[h]] = time;
                pathCount[h] = Mathf.Min(pathCount[h] + 1, Path);
            }
        }

        /// <summary>
        /// Speed and direction of the slash the hand is in: its way over the last tenth of a second, back to where it last
        /// turned round, so winding up doesn't count. Single pictures are too jumpy for this.
        /// </summary>
        public Vector2 Slash(int h, double now)
        {
            if (!Present || pathCount[h] < 2 || now - seen[h] > 0.2) return Vector2.zero;
            int newest = pathHead[h], at = newest;
            Vector2 way = Vector2.zero;
            for (int i = 1; i < pathCount[h]; i++)
            {
                int before = (newest - i + Path) % Path;
                if (i > 1 && pathTime[h, newest] - pathTime[h, before] > 0.12) break;
                Vector2 step = path[h, at] - path[h, before];
                if (Vector2.Dot(step, way) < 0f) break;
                way += step;
                at = before;
            }
            float took = (float)(pathTime[h, newest] - pathTime[h, at]);
            return took > 1e-3f ? way / took : Vector2.zero;
        }

        Vector3 ToGame(Vector2 px) => new Vector3((centreX - px.x) / PixelsPerMetre, ShoulderY + (px.y - shoulderPx) / PixelsPerMetre, 0f);

        float Lead(double now) => lastTime < 0 ? 0f : Mathf.Clamp((float)(now - lastTime) + CameraDelay, 0f, MaxAhead);

        public Vector3 Head(double now) => PixelsPerMetre > 0f ? head.Ahead(Lead(now) * 0.6f) : new Vector3(0, ShoulderY + 0.27f, 0);

        public bool TryHand(int h, double now, out Vector3 pos, out Vector3 blade)
        {
            pos = default; blade = Vector3.forward;
            if (!Present || seen[h] < 0 || now - seen[h] > 0.25) return false;
            float t = Lead(now);
            Vector3 a = aim[h].Ahead(t);
            // The blade turns about a point in front of the chest that gives way a little, so the tip draws the slash large.
            var pivot = new Vector3(Mathf.Lerp(h == 0 ? -0.18f : 0.18f, a.x, 0.35f), Mathf.Lerp(ShoulderY - 0.2f, a.y, 0.3f), Cfg.HitZ - 0.75f);
            a.z = Cfg.HitZ;
            blade = (a - pivot).normalized;
            // Depth is the one thing a camera can't measure well, so the blade always crosses the line where blocks are cut.
            pos = a - blade * (0.85f * Cfg.BladeLength);
            return true;
        }

        /// <summary>Hand on the screen: an arm's reach covers the whole picture; a hanging hand has no cursor.</summary>
        public bool TryCursor(int h, double now, out Vector2 viewport)
        {
            viewport = default;
            if (!TryHand(h, now, out _, out _)) return false;
            Vector3 w = wrist[h].Value;
            if (w.y < ShoulderY - 0.33f) return false;
            float side = h == 0 ? -0.12f : 0.12f;
            viewport = new Vector2(Mathf.Clamp01(0.5f + (w.x - side - head.Value.x) / 1.1f), Mathf.Clamp01(0.5f + (w.y - ShoulderY) / 0.75f));
            return true;
        }
    }
}
