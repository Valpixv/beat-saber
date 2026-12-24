using UnityEngine;

namespace BoothSaber
{
    public enum SaberDriveMode { XR, Desktop, Bot, Body }
    public enum BotSkill { Perfect, Human }

    /// <summary>
    /// Moves both sabers each frame from the active source: XR controllers, webcam, desktop mouse, or the autoplay bot
    /// (attract mode / playtests). Runs before Saber.Sample so the blade never lags a frame.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public class SaberControl : MonoBehaviour
    {
        public SaberDriveMode Mode { get; private set; } = SaberDriveMode.Desktop;
        public bool BotActive;
        public BotSkill Skill = BotSkill.Perfect;
        public int DesktopHand { get; private set; } = 1;

        readonly BotDriver bot = new BotDriver();
        SaberDriveMode lastMode = (SaberDriveMode)(-1);

        void OnEnable() { Application.onBeforeRender += LatePoses; }
        void OnDisable() { Application.onBeforeRender -= LatePoses; }

        /// <summary>
        /// Late latching: re-read the controller poses just before rendering, so the blade is drawn where the hand
        /// is now rather than where it was at the start of the frame (fast swings looked a frame behind).
        /// Cut detection keeps using the Update poses, which Saber.Sample records every frame.
        /// </summary>
        void LatePoses()
        {
            if (Mode == SaberDriveMode.XR && Game.Rig != null && Game.Rig.IsXR) DriveXR();
        }

        void Update()
        {
            var flow = Game.Flow;
            bool gameplay = flow != null && (flow.State == BoothState.Playing || flow.State == BoothState.Attract || flow.State == BoothState.Tutorial);
            // In a headset the visitor's sabers always follow their hands (attract = free-swing practice).
            bool useBot = gameplay && BotActive && !(Game.Rig.IsXR && flow.State == BoothState.Attract);
            SaberDriveMode want = useBot ? SaberDriveMode.Bot : Game.Rig.IsXR ? SaberDriveMode.XR
                : Game.Mode == BoothMode.Motion ? SaberDriveMode.Body : SaberDriveMode.Desktop;
            if (want != lastMode)
            {
                foreach (var s in Game.Sabers) if (s) { s.ResetHistory(); s.ArmSlash = Vector2.zero; }
                if (want == SaberDriveMode.Bot) bot.Reset(Skill);
                lastMode = want;
            }
            Mode = want;

            switch (Mode)
            {
                case SaberDriveMode.XR: DriveXR(); break;
                case SaberDriveMode.Desktop: DriveDesktop(gameplay); break;
                case SaberDriveMode.Body: DriveBody(); break;
                case SaberDriveMode.Bot: bot.Drive(Game.Sabers, Game.Conductor.SongTime, Game.Spawner.Map); break;
            }

            bool cutting = flow != null && !flow.OperatorOpen && (flow.State == BoothState.Playing || flow.State == BoothState.Attract || flow.State == BoothState.Tutorial);
            for (int h = 0; h < 2; h++)
            {
                var s = Game.Sabers[h];
                if (!s) continue;
                s.CuttingEnabled = cutting && (Mode != SaberDriveMode.Desktop || h == DesktopHand);
            }
        }

        // ------------------------------------------------------------------ XR

        void DriveXR()
        {
            var pitch = Quaternion.Euler(-(Game.Brand && Game.Brand.Active ? Game.Brand.Active.saberAngle : 45f), 0f, 0f);
            for (int h = 0; h < 2; h++)
            {
                var s = Game.Sabers[h];
                if (!s) continue;
                if (s.transform.parent != Game.Rig.TrackingSpace) s.transform.SetParent(Game.Rig.TrackingSpace, false);
                if (XRInputs.TryPose(h, out var p, out var r))
                {
                    s.transform.localPosition = p;
                    s.transform.localRotation = r * pitch;
                }
            }
        }

        // ------------------------------------------------------------------ webcam

        readonly bool[] handSeen = new bool[2];

        void DriveBody()
        {
            var body = XRPlatformHooks.BodyTracker;
            for (int h = 0; h < 2; h++)
            {
                var s = Game.Sabers[h];
                if (!s) continue;
                bool seen = false;
                if (body != null && body.TryHand(h, out var p, out var r))
                {
                    if (!handSeen[h]) s.ResetHistory(); // a hand coming back into view is not a swing
                    else
                    {
                        // Hides the small jumps when a new camera picture corrects the prediction.
                        float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 55f);
                        p = Vector3.Lerp(s.transform.position, p, k);
                        r = Quaternion.Slerp(s.transform.rotation, r, k);
                    }
                    s.transform.SetPositionAndRotation(p, r);
                    seen = true;
                }
                else if (handSeen[h]) { RestPose(s, h); s.ResetHistory(); }
                else RestPose(s, h);
                handSeen[h] = seen;
                s.ArmSlash = seen ? body.Slash(h) : Vector2.zero;
            }
        }

        // ------------------------------------------------------------------ desktop

        public static Vector3 PivotFor(Vector3 target, int hand)
        {
            float side = hand == 0 ? -0.18f : 0.18f;
            return new Vector3(Mathf.Lerp(side, target.x, 0.55f), Mathf.Lerp(Cfg.ChestY - 0.2f, target.y, 0.5f), 0.15f);
        }

        public static void RestPose(Saber s, int hand)
        {
            float side = hand == 0 ? -1f : 1f;
            s.transform.position = new Vector3(0.42f * side, Cfg.ChestY - 0.45f, 0.05f);
            s.transform.rotation = Quaternion.LookRotation(new Vector3(0.35f * side, -0.8f, 0.5f).normalized, Vector3.forward);
        }

        void DriveDesktop(bool gameplay)
        {
            var cam = Game.Rig.Cam;
            // Choose which saber the mouse holds.
            int hand = DesktopHand;
            if (DesktopInput.MouseHeld(1)) hand = 0;               // right mouse = red/left saber
            else if (Settings.DesktopAssist && gameplay) hand = NextNoteHand(hand);
            else if (!DesktopInput.MouseHeld(1)) hand = 1;
            if (hand != DesktopHand)
            {
                Game.Sabers[hand].ResetHistory();
                DesktopHand = hand;
            }

            Ray ray = cam.ScreenPointToRay(DesktopInput.MousePosition);
            float t = Mathf.Abs(ray.direction.z) > 1e-4f ? (Cfg.HitZ - ray.origin.z) / ray.direction.z : 2f;
            Vector3 target = ray.origin + ray.direction * Mathf.Clamp(t, 0.2f, 10f);
            Vector3 pivot = PivotFor(target, hand);
            var active = Game.Sabers[hand];
            Vector3 dir = (target - pivot).normalized;
            active.transform.SetPositionAndRotation(pivot, Quaternion.LookRotation(dir, Vector3.up));
            RestPose(Game.Sabers[1 - hand], 1 - hand);
        }

        int NextNoteHand(int current)
        {
            var list = Game.Spawner.Active;
            Note best = null;
            for (int i = 0; i < list.Count; i++)
            {
                var n = list[i];
                if (n.Resolved || n.IsBomb || n.Z < Cfg.HitZ - Cfg.WindowBack) continue;
                if (best == null || n.HitTime < best.HitTime) best = n;
            }
            if (best == null) return current;
            // Don't switch hands mid-swing of the current note pair: only when the next note is approaching.
            return best.Z < Cfg.HitZ + 6f ? (int)best.Kind : current;
        }
    }

    /// <summary>
    /// Autoplay: rotates each blade about a pivot near the chest so it sweeps through every note in its
    /// arrow direction (≥100° pre-swing, ≥60° follow-through). "Human" adds timing jitter and mistakes.
    /// </summary>
    public class BotDriver
    {
        const float Omega = 900f; // deg/s
        const float PreDeg = 110f, PostDeg = 70f;

        BotSkill skill;
        readonly int[] index = new int[2];
        readonly System.Random rng = new System.Random(42);
        Beatmap lastMap;
        readonly Swing[] cur = new Swing[2];
        readonly Vector3[] lastDir = { Vector3.forward, Vector3.forward };
        readonly Vector3[] lastPivot = new Vector3[2];

        struct Swing
        {
            public bool valid;
            public float time, pre, post;
            public Vector3 pivot, r0, axis;
            public int noteIndex;
        }

        public void Reset(BotSkill s)
        {
            skill = s;
            index[0] = index[1] = 0;
            cur[0] = cur[1] = default;
            lastMap = null;
        }

        public void Drive(Saber[] sabers, float t, Beatmap map)
        {
            if (map == null) { for (int h = 0; h < 2; h++) if (sabers[h]) SaberControl.RestPose(sabers[h], h); return; }
            if (map != lastMap) { Reset(skill); lastMap = map; }

            for (int h = 0; h < 2; h++)
            {
                var s = sabers[h];
                if (!s) continue;

                // Advance to the swing that is current or next for this hand.
                if (!cur[h].valid || t > cur[h].time + cur[h].post / Omega)
                {
                    if (cur[h].valid) { lastDir[h] = s.transform.forward; lastPivot[h] = s.transform.position; }
                    cur[h] = NextSwing(map, h, t);
                }

                var sw = cur[h];
                if (!sw.valid)
                {
                    SaberControl.RestPose(s, h);
                    continue;
                }

                float start = sw.time - sw.pre / Omega;
                Vector3 dir, pivot;
                if (t >= start)
                {
                    float ang = Mathf.Clamp((t - sw.time) * Omega, -sw.pre, sw.post);
                    dir = Quaternion.AngleAxis(ang, sw.axis) * sw.r0;
                    pivot = sw.pivot;
                }
                else
                {
                    // Glide toward the wind-up pose of the coming swing.
                    Vector3 startDir = Quaternion.AngleAxis(-sw.pre, sw.axis) * sw.r0;
                    float lead = Mathf.Clamp01(1f - (start - t) / 0.35f);
                    float k = lead * lead * (3f - 2f * lead);
                    if (lastPivot[h] == Vector3.zero) { lastPivot[h] = sw.pivot; lastDir[h] = startDir; }
                    dir = Vector3.Slerp(lastDir[h], startDir, k);
                    pivot = Vector3.Lerp(lastPivot[h], sw.pivot, k);
                }
                s.transform.SetPositionAndRotation(pivot, Quaternion.LookRotation(dir, Vector3.up));
            }
        }

        Swing NextSwing(Beatmap map, int hand, float t)
        {
            var notes = map.notes;
            while (index[hand] < notes.Count)
            {
                var n = notes[index[hand]];
                int i = index[hand]++;
                if ((int)n.kind != hand) continue;
                if (n.time < t - 0.05f) continue;

                float time = n.time;
                Vector2 cut = n.dir == 8 ? new Vector2(0, -1) : (Vector2)(Quaternion.Euler(0, 0, n.angle) * (Vector3)Cfg.DirVector(n.dir));
                float pre = PreDeg, post = PostDeg;
                if (skill == BotSkill.Human)
                {
                    double roll = rng.NextDouble();
                    if (roll < 0.06) continue;                          // whiff: let it fly by
                    time += (float)(Gaussian() * 0.03);                  // ~30 ms timing jitter
                    pre = Mathf.Lerp(60f, 125f, (float)rng.NextDouble());
                    post = Mathf.Lerp(30f, 80f, (float)rng.NextDouble());
                    if (roll < 0.10) cut = new Vector2(-cut.y, cut.x);  // wrong direction
                }

                Vector3 P = Cfg.LanePos(n.x, n.y);
                Vector3 pivot = SaberControl.PivotFor(P, hand);
                Vector3 r0 = (P - pivot).normalized;
                Vector3 s3 = new Vector3(cut.x, cut.y, 0f);
                Vector3 axis = Vector3.Cross(r0, s3);
                if (axis.sqrMagnitude < 1e-6f) axis = Vector3.right;
                axis.Normalize();
                // Make sure positive rotation moves the tip along the cut direction.
                Vector3 probe = Quaternion.AngleAxis(5f, axis) * r0;
                if (Vector3.Dot(probe - r0, s3) < 0f) axis = -axis;

                return new Swing { valid = true, time = time, pre = pre, post = post, pivot = pivot, r0 = r0, axis = axis, noteIndex = i };
            }
            return default;
        }

        double Gaussian()
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            return System.Math.Sqrt(-2.0 * System.Math.Log(u1)) * System.Math.Sin(2.0 * System.Math.PI * u2);
        }
    }
}
