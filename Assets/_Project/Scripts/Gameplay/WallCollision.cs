using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Head vs wall and saber vs wall. Custom on purpose: an AABB test against the music-clock-driven wall poses costs
    /// ~0.01 ms and is exact to the frame, where Unity physics triggers would run on the physics tick (up to 11 ms
    /// off the music) and need rigidbodies on the camera.
    /// <para>
    /// In the headset the real head is tested, in Motion mode the head the webcam sees. With mouse play walls are visual
    /// only, except in automated
    /// playtests where a bot head dodges like a player (for metrics). On PC, real dodge testing uses the Meta XR
    /// Simulator, which runs the headset code path.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class WallCollision : MonoBehaviour
    {
        public event Action<Wall, Vector3> HeadEntered;  // after the grace period, once per wall
        public event Action<Wall> HeadExited;
        public event Action<int, bool, Vector3> SaberInWallChanged; // hand, inside, point

        public bool HeadInside { get; private set; }
        public Wall InsideWall { get; private set; }
        public Vector3 NearestPoint { get; private set; }
        public float WallSeconds { get; private set; }
        public readonly bool[] SaberInside = new bool[2];
        public readonly Vector3[] SaberPoint = new Vector3[2];

        /// <summary>True when walls penalize: headset play, a player in front of the webcam, or the playtest bot head.</summary>
        public bool Penalizing => Game.Rig.IsXR || BotHead || (Game.Mode == BoothMode.Motion && Game.SaberControl.Mode == SaberDriveMode.Body
                                  && XRPlatformHooks.BodyTracker != null && XRPlatformHooks.BodyTracker.PersonPresent);
        public bool BotHead => !Game.Rig.IsXR && Game.Harness != null;

        readonly Dictionary<Wall, float> contact = new Dictionary<Wall, float>();
        Vector3 botOffset;
        bool botLate;
        Wall botPlanned;

        /// <summary>Clear contact state. Stats (WallSeconds) are only cleared when a new run starts, so results can read them.</summary>
        public void ResetRun(bool newRun = false)
        {
            contact.Clear();
            if (newRun) WallSeconds = 0f;
            if (HeadInside && InsideWall) HeadExited?.Invoke(InsideWall);
            HeadInside = false;
            InsideWall = null;
            for (int h = 0; h < 2; h++)
                if (SaberInside[h]) { SaberInside[h] = false; SaberInWallChanged?.Invoke(h, false, SaberPoint[h]); }
            botOffset = Vector3.zero;
            ApplyBotHead();
        }

        void LateUpdate()
        {
            var spawner = Game.Walls;
            var flow = Game.Flow;
            if (spawner == null || flow == null || Game.Conductor == null) return;
            bool live = spawner.Active.Count > 0 && !Game.Conductor.IsPaused && !flow.OperatorOpen;
            // Feedback in the tutorial too (practise the dodge); BoothFlow only scores it while Playing.
            bool scoring = flow.State == BoothState.Playing || flow.State == BoothState.Tutorial;

            if (BotHead) UpdateBotHead(spawner.Active, live);

            // ---- head
            Wall hit = null;
            Vector3 head = BotHead ? RigBuilder.DesktopEye + botOffset : Game.Rig.HeadPosition;
            Vector3 nearest = head;
            float nearestD = float.MaxValue;
            if (live)
            {
                foreach (var w in spawner.Active)
                {
                    var box = w.Box;
                    Vector3 p = box.ClosestPoint(head);
                    float d = (p - head).sqrMagnitude;
                    if (d < nearestD) { nearestD = d; nearest = p; }
                    bool inside = d <= WallFairness.HeadRadius * WallFairness.HeadRadius;
                    w.SetHeadInside(inside && Penalizing);
                    if (!inside) { contact.Remove(w); continue; }
                    contact.TryGetValue(w, out float t);
                    t += Time.deltaTime;
                    contact[w] = t;
                    if (t >= Cfg.WallGrace) hit = w;
                }
            }
            NearestPoint = nearest;

            bool nowInside = hit != null && Penalizing && scoring;
            if (nowInside)
            {
                WallSeconds += Time.deltaTime;
                if (!hit.Entered)
                {
                    hit.Entered = true;
                    HeadEntered?.Invoke(hit, nearest);
                }
            }
            if (HeadInside && !nowInside && InsideWall) HeadExited?.Invoke(InsideWall);
            HeadInside = nowInside;
            InsideWall = nowInside ? hit : null;

            // ---- sabers (sparks + haptics; blocks multiplier fill like Beat Saber)
            for (int h = 0; h < 2; h++)
            {
                var s = Game.Sabers[h];
                bool inside = false;
                Vector3 point = SaberPoint[h];
                if (live && s && s.gameObject.activeInHierarchy && (scoring || flow.State == BoothState.Tutorial))
                {
                    // Sample along the blade; the first sample inside a wall is the contact point.
                    for (int k = 1; k <= 4 && !inside; k++)
                    {
                        Vector3 q = Vector3.Lerp(s.Base, s.Tip, k / 4f);
                        foreach (var w in spawner.Active)
                            if (w.Box.Contains(q)) { inside = true; point = q; break; }
                    }
                }
                SaberPoint[h] = point;
                if (inside != SaberInside[h])
                {
                    SaberInside[h] = inside;
                    SaberInWallChanged?.Invoke(h, inside, point);
                }
            }
        }

        // ------------------------------------------------------------------ playtest bot head

        /// <summary>
        /// Moves the desktop camera like a player dodging: plans ~0.35 s before each wall (human bots are late 10% of
        /// the time), steps to the nearest free spot, ducks under overhead walls, then returns to centre.
        /// </summary>
        void UpdateBotHead(List<Wall> active, bool live)
        {
            var target = Vector3.zero;
            if (live && (Game.Flow.State == BoothState.Playing || Game.Flow.State == BoothState.Tutorial))
            {
                bool human = Game.SaberControl.Skill == BotSkill.Human;
                float lead = human ? 0.35f : 0.5f;
                float songT = Game.Conductor.SongTime;
                var blocked = new List<Vector2>(4);
                bool duck = false;
                foreach (var w in active)
                {
                    float arrive = w.Data.time - songT;
                    float leave = w.Data.endTime - songT;
                    if (leave < -0.1f) continue;
                    if (w != botPlanned && arrive <= lead + 0.3f && arrive > lead)
                    {
                        botPlanned = w;
                        botLate = human && UnityEngine.Random.value < (CommandLine.Has("-latewalls") ? 0.5f : 0.1f);
                    }
                    float start = (w == botPlanned && botLate) ? -0.3f : lead; // late: reacts after the wall has reached the player
                    if (arrive > start) continue;
                    if (w.Data.IsCrouch) duck = true;
                    else blocked.Add(WallFairness.Expanded(w.Data));
                }
                if (blocked.Count > 0 && WallFairness.FreePoint(blocked, -1.5f, 1.5f, out float x)) target.x = x;
                if (duck) target.y = (Cfg.CrouchY - WallFairness.HeadRadius - 0.1f) - RigBuilder.DesktopEye.y;
            }
            botOffset = Vector3.MoveTowards(botOffset, target, 2.5f * Time.deltaTime);
            ApplyBotHead();
        }

        void ApplyBotHead()
        {
            if (!BotHead || Game.Mode == BoothMode.Motion || Game.Rig == null || Game.Rig.Cam == null) return;
            Game.Rig.Cam.transform.localPosition = RigBuilder.DesktopEye + botOffset;
        }
    }
}
