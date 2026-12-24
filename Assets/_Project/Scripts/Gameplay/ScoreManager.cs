using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoothSaber
{
    public struct CutScore
    {
        public int timing, pre, post, acc, total, multiplier;
        public Vector3 point;
        public Color color;
        public float timingErrorMs;
        public int hand;
    }

    /// <summary>Scoring per block: timing 70 + swing 30 (20 before the cut, 10 after it) + aim 15, combo, ×1/2/4/8 multiplier.</summary>
    [DefaultExecutionOrder(-100)]
    public class ScoreManager : MonoBehaviour
    {
        public int Score { get; private set; }
        public int Combo { get; private set; }
        public int MaxCombo { get; private set; }
        public int Multiplier { get; private set; } = 1;
        public int MultProgress { get; private set; }
        public int MultTarget => Multiplier >= 8 ? 1 : Multiplier * 2;
        public int Hits { get; private set; }
        public int Misses { get; private set; }
        public int BadCuts { get; private set; }
        public int BombHits { get; private set; }
        public int WallHits { get; private set; }
        /// <summary>Walls in this run that needed a dodge or duck (side walls covering the centre, overhead walls).</summary>
        public int WallsTotal { get; private set; }
        public int WallsDodged { get; private set; }
        /// <summary>Per hand: saber inside a wall, so cuts don't fill the multiplier (Beat Saber rule).</summary>
        public readonly bool[] SaberBlocked = new bool[2];
        public int TotalColorNotes { get; private set; }
        public int MaxPossible { get; private set; }
        public int MaxPossibleSoFar { get; private set; }
        public int Resolved => Hits + Misses + BadCuts;
        public float Percent => MaxPossible > 0 ? Mathf.Clamp01((float)Score / MaxPossible) : 0f;
        public float LivePercent => MaxPossibleSoFar > 0 ? Mathf.Clamp01((float)Score / MaxPossibleSoFar) : 1f;
        /// <summary>Blocks sliced ÷ blocks in the song (what players understand).</summary>
        public float HitRatio => TotalColorNotes > 0 ? (float)Hits / TotalColorNotes : 0f;
        /// <summary>Blocks sliced ÷ blocks seen so far.</summary>
        public float LiveHitRatio => Resolved > 0 ? (float)Hits / Resolved : 1f;
        public string Rank => Cfg.PlayerRank(HitRatio, Percent);
        public string LiveRank => Cfg.PlayerRank(LiveHitRatio, LivePercent);
        public float AvgCut => cutCount > 0 ? (float)cutSum / cutCount : 0f;
        public int PendingCount => pending.Count;

        public event Action<CutScore> ScoreFinalized;
        public event Action<int> MultiplierChanged;
        public event Action<int> ComboMilestone;
        public event Action ComboBroken;

        class Buffer
        {
            public Saber saber;
            public Vector3 axis, point;
            public int timing, pre, acc, mult;
            public float post, age, timingErrorMs;
            public bool closed;
            public Color color;
        }

        readonly List<Buffer> pending = new List<Buffer>();
        readonly Stack<Buffer> free = new Stack<Buffer>();
        int perfMult = 1, perfProg;
        int cutSum, cutCount;

        public static int MaxScoreFor(int notes)
        {
            int s = 0, m = 1, p = 0;
            for (int i = 0; i < notes; i++)
            {
                s += 115 * m;
                if (m < 8 && ++p >= m * 2) { m *= 2; p = 0; }
            }
            return s;
        }

        public void Begin(Beatmap map)
        {
            Score = Combo = MaxCombo = Hits = Misses = BadCuts = BombHits = MultProgress = 0;
            WallHits = WallsDodged = 0;
            SaberBlocked[0] = SaberBlocked[1] = false;
            WallsTotal = 0;
            if (map != null) foreach (var o in map.obstacles) if (IsThreat(o)) WallsTotal++;
            Multiplier = 1;
            perfMult = 1; perfProg = 0;
            cutSum = cutCount = 0;
            MaxPossibleSoFar = 0;
            foreach (var b in pending) free.Push(b);
            pending.Clear();
            TotalColorNotes = map != null ? map.ColorNoteCount : 0;
            MaxPossible = MaxScoreFor(TotalColorNotes);
        }

        void AdvancePerfect()
        {
            MaxPossibleSoFar += 115 * perfMult;
            if (perfMult < 8 && ++perfProg >= perfMult * 2) { perfMult *= 2; perfProg = 0; }
        }

        public void OnGoodCut(CutInfo c)
        {
            Hits++;
            Combo++;
            if (Combo > MaxCombo) MaxCombo = Combo;
            int multAtCut = Multiplier;
            bool blocked = c.saber != null && c.saber.Hand >= 0 && c.saber.Hand < 2 && SaberBlocked[c.saber.Hand];
            if (!blocked && Multiplier < 8 && ++MultProgress >= Multiplier * 2)
            {
                Multiplier *= 2;
                MultProgress = 0;
                MultiplierChanged?.Invoke(Multiplier);
            }
            var b = free.Count > 0 ? free.Pop() : new Buffer();
            b.saber = c.saber; b.axis = c.planeNormal; b.point = c.point;
            b.timing = Cfg.TimingPoints(c.timingErrorMs);
            b.pre = Mathf.RoundToInt(c.preSwingPts * 20f / 70f); b.acc = Mathf.RoundToInt(c.accuracyPts); b.mult = multAtCut;
            b.post = 0f; b.age = 0f; b.closed = false; b.color = c.color; b.timingErrorMs = c.timingErrorMs;
            pending.Add(b);
            AdvancePerfect();
            if (Combo % 50 == 0) ComboMilestone?.Invoke(Combo);
        }

        public void OnBadCut() { BadCuts++; Break(); AdvancePerfect(); }
        public void OnMiss() { Misses++; Break(); AdvancePerfect(); }
        public void OnBomb() { BombHits++; Break(); }

        /// <summary>Head walked into a wall: breaks the combo and drops the multiplier one step (once per wall).</summary>
        public void OnWall() { WallHits++; Break(); }

        /// <summary>A wall that needed a dodge passed the player without the head entering it.</summary>
        public void OnWallPassed(ObstacleData o, bool entered) { if (!entered && IsThreat(o)) WallsDodged++; }

        /// <summary>Walls the player has to react to: overhead, or a side wall reaching the head's centre position.</summary>
        public static bool IsThreat(ObstacleData o)
        {
            if (o.IsCrouch) return true;
            var e = WallFairness.Expanded(o);
            return e.x < 0f && e.y > 0f;
        }

        void Break()
        {
            bool had = Combo > 0;
            Combo = 0;
            MultProgress = 0;
            if (Multiplier > 1)
            {
                Multiplier /= 2;
                MultiplierChanged?.Invoke(Multiplier);
            }
            if (had) ComboBroken?.Invoke();
        }

        void Update()
        {
            if (Game.Conductor != null && Game.Conductor.IsPaused) return;
            float dt = Time.deltaTime;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var b = pending[i];
                if (b.age > 0f && !b.closed && b.saber != null)
                {
                    float step = b.saber.LastStepAngle(b.axis);
                    if (step < 0f) b.closed = true; else b.post += step;
                }
                b.age += dt;
                if (b.age >= Cfg.PostSwingWindow || b.closed || b.post >= Cfg.PostSwingFull) Finalize(i);
            }
        }

        public void FlushPending()
        {
            for (int i = pending.Count - 1; i >= 0; i--) Finalize(i);
        }

        void Finalize(int i)
        {
            var b = pending[i];
            pending.RemoveAt(i);
            int post = Mathf.RoundToInt(10f * Mathf.Clamp01(b.post / Cfg.PostSwingFull));
            int total = b.timing + b.pre + post + b.acc;
            Score += total * b.mult;
            cutSum += total; cutCount++;
            ScoreFinalized?.Invoke(new CutScore
            {
                timing = b.timing, pre = b.pre, post = post, acc = b.acc, total = total, multiplier = b.mult,
                point = b.point, color = b.color, timingErrorMs = b.timingErrorMs,
                hand = b.saber != null ? b.saber.Hand : 0
            });
            free.Push(b);
        }
    }
}
