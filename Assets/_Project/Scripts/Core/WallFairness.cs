using System.Collections.Generic;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Free floor beside the player's head (metres), measured at the countdown by the platform's play-space provider
    /// (MRUK room scan, then the Guardian boundary). <see cref="Unknown"/> = no data: dodges are capped at one lane.
    /// </summary>
    public class WallSpace
    {
        public float freeLeft, freeRight;
        public string source = "none";
        public string blockedNote = ""; // e.g. "TABLE on left", shown on the operator info line

        public static readonly WallSpace Unknown = new WallSpace { freeLeft = OneLaneFree, freeRight = OneLaneFree, source = "none" };

        /// <summary>Free space that allows exactly a one-lane (0.6 m) dodge after the safety margin.</summary>
        public const float OneLaneFree = 0.6f + WallFairness.SafetyMargin;

        public override string ToString() => $"{source}: L {freeLeft:0.0} m / R {freeRight:0.0} m";
    }

    /// <summary>
    /// Makes walls fair and safe for this run (loaded maps and generated ones alike):
    /// <list type="bullet">
    /// <item>mode: Off drops all walls, SideOnly drops overhead walls and caps dodges at one lane;</item>
    /// <item>every moment with walls must leave a head position inside the measured free space;</item>
    /// <item>notes inside a wall are dropped (the wall wins), and top-row notes right after an overhead wall too.</item>
    /// </list>
    /// </summary>
    public static class WallFairness
    {
        public const float HeadRadius = 0.12f;     // smaller than a real head: forgiving at the edges
        public const float Clearance = 0.1f;       // how far past the wall edge the head has to get
        public const float SafetyMargin = 0.3f;    // kept free between the player and furniture / spectators
        public const float NoteWallBeats = 0.25f;  // notes this close to a wall's span count as inside it
        public const float AfterCrouchBeats = 2f;  // no top-row notes right after ducking
        /// <summary>Never send the head past the outer lane edge, however much room there is (walking around a wall isn't the game).</summary>
        public const float MaxDodge = 2f * Cfg.LaneSpacing;

        public static void Apply(Beatmap m, WallMode mode, WallSpace space)
        {
            m.LimitedWalls = 0;
            m.NotesInsideWalls = 0;
            if (m.obstacles.Count == 0) return;
            if (mode == WallMode.Off)
            {
                m.LimitedWalls = m.obstacles.Count;
                m.obstacles.Clear();
                return;
            }

            float maxLeft = Mathf.Min(space.freeLeft - SafetyMargin, MaxDodge), maxRight = Mathf.Min(space.freeRight - SafetyMargin, MaxDodge);
            if (mode == WallMode.SideOnly)
            {
                maxLeft = Mathf.Min(maxLeft, Cfg.LaneSpacing);
                maxRight = Mathf.Min(maxRight, Cfg.LaneSpacing);
            }

            var kept = new List<ObstacleData>(m.obstacles.Count);
            foreach (var o in m.obstacles)
            {
                if (o.IsCrouch)
                {
                    if (mode == WallMode.All) kept.Add(o); else m.LimitedWalls++;
                    continue;
                }
                if (HasEscape(kept, o, -Mathf.Max(0f, maxLeft), Mathf.Max(0f, maxRight))) kept.Add(o);
                else m.LimitedWalls++;
            }
            m.obstacles.Clear();
            m.obstacles.AddRange(kept);

            // Notes the walls make impossible.
            int before = m.notes.Count;
            m.notes.RemoveAll(n => InsideAnyWall(n, kept));
            m.NotesInsideWalls = before - m.notes.Count;
            if (m.NotesInsideWalls > 0) m.Finish();
        }

        /// <summary>
        /// True if, with <paramref name="candidate"/> added, there is still a head x in [minX, maxX] that is clear of
        /// every side wall overlapping it in time.
        /// </summary>
        public static bool HasEscape(List<ObstacleData> kept, ObstacleData candidate, float minX, float maxX)
        {
            var blocked = new List<Vector2>(4) { Expanded(candidate) };
            for (int i = 0; i < kept.Count; i++)
            {
                var k = kept[i];
                if (k.IsCrouch) continue;
                if (k.endTime + 0.3f < candidate.time || candidate.endTime + 0.3f < k.time) continue;
                blocked.Add(Expanded(k));
            }
            return FreePoint(blocked, minX, maxX, out _);
        }

        /// <summary>Wall's left/right edges grown by what the head needs to clear it.</summary>
        public static Vector2 Expanded(ObstacleData o) => new Vector2(o.Left - HeadRadius - Clearance, o.Right + HeadRadius + Clearance);

        /// <summary>Is there any x in [minX, maxX] outside all blocked intervals? Returns the one closest to 0.</summary>
        public static bool FreePoint(List<Vector2> blocked, float minX, float maxX, out float best)
        {
            best = 0f;
            // Candidates: 0 and every interval edge. The closest free one to the centre is the dodge target.
            var cands = new List<float>(blocked.Count * 2 + 1) { 0f };
            foreach (var b in blocked) { cands.Add(b.x); cands.Add(b.y); }
            bool found = false;
            float bestAbs = float.MaxValue;
            foreach (var c in cands)
            {
                if (c < minX - 1e-4f || c > maxX + 1e-4f) continue;
                bool free = true;
                foreach (var b in blocked) if (c > b.x + 1e-4f && c < b.y - 1e-4f) { free = false; break; }
                if (free && Mathf.Abs(c) < bestAbs) { bestAbs = Mathf.Abs(c); best = c; found = true; }
            }
            return found;
        }

        static bool InsideAnyWall(NoteData n, List<ObstacleData> walls)
        {
            foreach (var o in walls)
            {
                if (n.beat < o.beat - NoteWallBeats || n.beat > o.beat + o.durationBeats + NoteWallBeats)
                {
                    // Rule 3: nothing on the top row right after an overhead wall.
                    if (o.IsCrouch && n.y == 2 && n.beat > o.beat + o.durationBeats && n.beat < o.beat + o.durationBeats + AfterCrouchBeats) return true;
                    continue;
                }
                if (n.x >= o.x && n.x < o.x + o.w && n.y >= o.y && n.y < o.y + o.h) return true;
            }
            return false;
        }
    }
}
