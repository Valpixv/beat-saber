using UnityEngine;

namespace BoothSaber
{
    /// <summary>One hand in a webcam picture: 21 points (0 wrist, 5 to 8 index finger from knuckle to tip, 9 middle knuckle).</summary>
    public class HandPoints
    {
        public const int Count = 21;
        public bool Seen;
        /// <summary>Picture pixels, y up, not mirrored.</summary>
        public readonly Vector2[] Picture = new Vector2[Count];
        /// <summary>Real size around the hand's centre: x right in the picture, y up, z away from the camera.</summary>
        public readonly Vector3[] Metres = new Vector3[Count];

        public void CopyFrom(HandPoints o)
        {
            Seen = o.Seen;
            if (!Seen) return;
            System.Array.Copy(o.Picture, Picture, Count);
            System.Array.Copy(o.Metres, Metres, Count);
        }
    }

    /// <summary>
    /// Turns the 33 body points of a webcam picture into game space for Motion mode. Every player is scaled to the same
    /// body, so tall and small people, near or far from the camera, reach the same lanes. Pure maths (no camera, no AI),
    /// so it can be tested.
    /// <para>Points: x, y in picture pixels, y up, not mirrored. The player faces the camera, so x is flipped: their
    /// right hand moves the right saber on the right side.</para>
    /// <para>A saber sits in the player's palm and points where the index finger points. When a fast swing blurs the
    /// fingers, it follows the forearm, keeping the angle the finger last had to it.</para>
    /// </summary>
    public class BodyMapper
    {
        public const int Points = 33;
        // Scaled body, in metres: what a 1.7 m player measures in the headset version.
        public const float ShoulderY = 1.35f;
        const float Torso = 0.5f, Shoulders = 0.36f, Forearm = 0.27f;
        /// <summary>Camera + driver delay before a picture reaches us, added to the prediction.</summary>
        public const float CameraDelay = 0.04f;
        const float MaxAhead = 0.11f;

        public bool Present { get; private set; }
        public bool Measured { get; private set; }
        public float HandsRaised { get; private set; }
        public float PixelsPerMetre { get; private set; }

        float centreX, shoulderPx;
        double lastTime = -1, lostSince = -1;
        OneEuro head = new OneEuro(1.5f, 1.2f);
        readonly OneEuro[] wrist = { new OneEuro(1.8f, 2.6f), new OneEuro(1.8f, 2.6f) };
        readonly OneEuro[] dir = { new OneEuro(1.8f, 2.6f), new OneEuro(1.8f, 2.6f) };
        readonly double[] seen = { -1, -1 };
        readonly Quaternion[] bend = { Quaternion.identity, Quaternion.identity }; // from the forearm to the finger
        readonly Vector3[] palm = new Vector3[2];                                  // from the wrist to the palm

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
            for (int h = 0; h < 2; h++) { wrist[h].Reset(); dir[h].Reset(); }
        }

        /// <summary>No person in this picture.</summary>
        public void Lost(double time)
        {
            if (lostSince < 0) lostSince = time;
            HandsRaised = 0f;
            if (time - lostSince > 0.4) Present = false;
            if (time - lostSince > 4.0 && PixelsPerMetre > 0f) Reset(); // probably someone else next
        }

        /// <param name="conf">0..1 per point: how sure the model is that it sees it</param>
        /// <param name="hands">left and right hand of the player, when their fingers are measured too</param>
        public void Add(Vector2[] p, float[] conf, double time, HandPoints[] hands = null)
        {
            if (Mathf.Min(conf[Sh[0]], conf[Sh[1]]) < 0.5f) { Lost(time); return; }
            float dt = lastTime < 0 ? 0f : Mathf.Clamp((float)(time - lastTime), 0f, 0.2f);
            lastTime = time;
            lostSince = -1;
            Present = true;

            Vector2 mid = (p[Sh[0]] + p[Sh[1]]) * 0.5f, hips = (p[Hip[0]] + p[Hip[1]]) * 0.5f;
            // Whichever is larger: ducking or leaning shortens the torso, turning sideways narrows the shoulders.
            float ppm = Mathf.Max(Vector2.Distance(mid, hips) / Torso, Vector2.Distance(p[Sh[0]], p[Sh[1]]) / Shoulders);
            if (ppm < 1f) { Lost(time); return; }

            bool up = p[Wr[0]].y > p[Nose].y && p[Wr[1]].y > p[Nose].y && conf[Wr[0]] > 0.3f && conf[Wr[1]] > 0.3f;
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
            int wrong = hands != null ? SameHandTwice(hands, p, ppm) : -1;
            for (int h = 0; h < 2; h++)
            {
                bool arm = Mathf.Min(conf[El[h]], conf[Wr[h]]) >= 0.3f;
                bool finger = hands != null && hands[h].Seen && h != wrong && (!arm || Vector2.Distance(hands[h].Picture[0], p[Wr[h]]) < 0.3f * ppm);
                if (!arm && !finger) continue;
                if (seen[h] < 0 || time - seen[h] > 0.3)
                {
                    wrist[h].Reset(); dir[h].Reset();
                    bend[h] = Quaternion.identity; palm[h] = Vector3.zero;
                }
                seen[h] = time;

                Vector3 w = arm ? ToGame(p[Wr[h]]) : default, fore = arm ? ForearmDir(p[El[h]], p[Wr[h]]) : default, d;
                if (finger)
                {
                    Vector3 centre = ToGame((hands[h].Picture[0] + hands[h].Picture[9]) * 0.5f);
                    d = IndexDir(hands[h]);
                    if (arm) { bend[h] = Quaternion.FromToRotation(fore, d); palm[h] = centre - w; }
                    w = centre;
                }
                else
                {
                    d = bend[h] * fore;
                    w += palm[h];
                    float k = 1f - Mathf.Exp(-dt / 0.8f);
                    bend[h] = Quaternion.Slerp(bend[h], Quaternion.identity, k);
                    palm[h] = Vector3.Lerp(palm[h], Vector3.zero, k);
                }
                dir[h].Add(d, time);
                wrist[h].Add(w, time);
            }
        }

        /// <summary>
        /// One camera sees no depth, but a forearm has a fixed length: what is missing in the picture points at the screen.
        /// </summary>
        Vector3 ForearmDir(Vector2 elbow, Vector2 hand)
        {
            Vector3 d = ToGame(hand) - ToGame(elbow);
            float flat = Mathf.Min(new Vector2(d.x, d.y).magnitude, Forearm);
            d.z = Mathf.Max(Mathf.Sqrt(Forearm * Forearm - flat * flat), Forearm * 0.35f);
            return d.normalized;
        }

        /// <summary>Where the index finger points, in game space. In a closed fist: the way the palm points.</summary>
        public static Vector3 IndexDir(HandPoints h)
        {
            Vector3 lower = h.Metres[6] - h.Metres[5], upper = h.Metres[8] - h.Metres[6];
            float straight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.6f, Vector3.Dot(lower.normalized, upper.normalized)));
            Vector3 d = Vector3.Slerp(Between(h, 0, 5), Between(h, 5, 8), straight);
            return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward;
        }

        /// <summary>From one hand point to another: the angle comes from the picture, which is sharper, the depth from the real-size hand.</summary>
        static Vector3 Between(HandPoints h, int a, int b)
        {
            Vector3 real = h.Metres[b] - h.Metres[a];
            Vector2 seen = h.Picture[b] - h.Picture[a], flat = new Vector2(real.x, real.y);
            if (seen.sqrMagnitude > 1f) flat = seen.normalized * flat.magnitude;
            return new Vector3(-flat.x, flat.y, -real.z).normalized; // mirrored, and towards the camera is into the game
        }

        /// <summary>When one hand passes the other, both can be measured on the same hand. Returns the one that is wrong, or -1.</summary>
        static int SameHandTwice(HandPoints[] hands, Vector2[] p, float ppm)
        {
            if (!hands[0].Seen || !hands[1].Seen) return -1;
            if (Vector2.Distance(hands[0].Picture[9], hands[1].Picture[9]) > 0.06f * ppm || Vector2.Distance(p[Wr[0]], p[Wr[1]]) < 0.15f * ppm) return -1;
            return Vector2.Distance(hands[0].Picture[0], p[Wr[0]]) > Vector2.Distance(hands[1].Picture[0], p[Wr[1]]) ? 0 : 1;
        }

        Vector3 ToGame(Vector2 px) => new Vector3((centreX - px.x) / PixelsPerMetre, ShoulderY + (px.y - shoulderPx) / PixelsPerMetre, 0f);

        float Lead(double now) => lastTime < 0 ? 0f : Mathf.Clamp((float)(now - lastTime) + CameraDelay, 0f, MaxAhead);

        public Vector3 Head(double now) => PixelsPerMetre > 0f ? head.Ahead(Lead(now) * 0.6f) : new Vector3(0, ShoulderY + 0.27f, 0);

        public bool TryHand(int h, double now, out Vector3 pos, out Vector3 blade)
        {
            pos = default; blade = Vector3.forward;
            if (!Present || seen[h] < 0 || now - seen[h] > 0.25) return false;
            float t = Lead(now);
            pos = wrist[h].Ahead(t);
            blade = dir[h].Ahead(t);
            blade.z = Mathf.Max(blade.z, 0.15f);
            blade.Normalize();
            // Depth is the one thing a camera can't measure well, so the blade always crosses the line where blocks are cut.
            pos.z = Cfg.HitZ - 0.6f * Cfg.BladeLength * blade.z;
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
