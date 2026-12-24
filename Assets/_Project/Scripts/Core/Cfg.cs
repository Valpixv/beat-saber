using UnityEngine;

namespace BoothSaber
{
    /// <summary>How well a cut hit the beat.</summary>
    public enum Timing { Good, Great, Perfect }

    /// <summary>Gameplay constants from the implementation plan. One place to tune feel.</summary>
    public static class Cfg
    {
        /// <summary>Active difficulty profile (Easy by default). Note speed stays constant across songs so players learn it.</summary>
        public static DifficultyProfile Difficulty = DifficultyProfile.Easy;
        public static float NoteSpeed => Difficulty.noteSpeed;
        public const float HitZ = 0.9f;        // hit point ~0.9 m in front of the player
        public const float SpawnZ = 20f;       // spawn ~20 m away
        public const float DespawnZ = -2f;     // despawn 2 m behind the player

        // Hit window around the beat. On a TV nobody can judge depth, so it is pure timing, like the music games on phones.
        // In a headset the blade has to touch the block, so it is a distance there.
        static bool Headset => Game.Mode == BoothMode.Quest;
        public static float WindowFront => (Headset ? 0.4f : 0.12f * NoteSpeed) * Difficulty.window;
        public static float WindowBack => (Headset ? 0.6f : 0.14f * NoteSpeed) * Difficulty.window;

        /// <summary>How close to the beat a cut was: 0 = exactly on it, 1 = at the edge of the hit window.</summary>
        public static float OffBeat(float errorMs) =>
            Mathf.Clamp01(Mathf.Abs(errorMs) * 0.001f * NoteSpeed / (errorMs < 0f ? WindowFront : WindowBack));

        public static Timing Judge(float errorMs)
        {
            float off = OffBeat(errorMs);
            return off <= (Headset ? 0.6f : 0.42f) ? Timing.Perfect : off <= 0.75f ? Timing.Great : Timing.Good;
        }

        /// <summary>Points for the timing, 0..70: full marks anywhere inside PERFECT.</summary>
        public static int TimingPoints(float errorMs) => Judge(errorMs) == Timing.Perfect ? 70 : Mathf.RoundToInt(Mathf.Lerp(70f, 25f, OffBeat(errorMs)));

        // Lanes
        public const float LaneSpacing = 0.6f;
        public const float RowSpacing = 0.6f;
        public static float NoteHitbox => 0.5f * Difficulty.hitbox;
        public const float NoteVisual = 0.45f;
        public const float BombHitRadius = 0.22f;

        // Cuts
        public const float MinCutSpeed = 2f;
        public static float DirTolerance => Difficulty.dirTolerance;
        public const float BladeLength = 1f;
        public const float AccuracyFalloff = 0.3f;

        // Scoring
        public static float PreSwingFull => 100f * Difficulty.swing;
        public static float PostSwingFull => 60f * Difficulty.swing;
        public const float PostSwingWindow = 0.3f;

        /// <summary>Chest height in tracking space; set from the headset height before each run.</summary>
        public static float ChestY = 1.15f;

        public static float TravelTime => (SpawnZ - HitZ) / NoteSpeed;

        public static float ChestFromHead(float head) => Mathf.Clamp(head * 0.66f, 0.9f, 1.3f);

        // Walls
        /// <summary>Underside of overhead walls: 25 cm below this player's head, so everyone ducks the same amount.</summary>
        public static float CrouchY = 1.4f;
        public static float CrouchFromHead(float head) => Mathf.Clamp(head - 0.25f, 1.05f, 1.75f);
        /// <summary>Height of one wall row unit (v3 h). A full-height wall (h = 5) is 2.75 m.</summary>
        public const float WallUnit = 0.55f;
        /// <summary>Head-in-wall contact shorter than this is forgiven (tracking jitter, brushing an edge).</summary>
        public const float WallGrace = 0.08f;

        public static float WallBottom(in ObstacleData o) => o.IsCrouch ? CrouchY : o.y == 0 ? 0f : ChestY - RowSpacing * 0.5f;
        public static float WallTop(in ObstacleData o)
        {
            if (o.IsCrouch) return CrouchY + Mathf.Max(0.6f, (o.y + o.h - 2) * WallUnit);
            return WallBottom(o) + o.h * WallUnit;
        }

        public static Vector3 LanePos(int x, int y)
        {
            return new Vector3((x - 1.5f) * LaneSpacing, ChestY + (y - 1) * RowSpacing, HitZ);
        }

        /// <summary>Beat Saber cut directions: 0 up,1 down,2 left,3 right,4 up-left,5 up-right,6 down-left,7 down-right,8 any.</summary>
        public static Vector2 DirVector(int d)
        {
            const float k = 0.70710678f;
            switch (d)
            {
                case 0: return new Vector2(0, 1);
                case 1: return new Vector2(0, -1);
                case 2: return new Vector2(-1, 0);
                case 3: return new Vector2(1, 0);
                case 4: return new Vector2(-k, k);
                case 5: return new Vector2(k, k);
                case 6: return new Vector2(-k, -k);
                case 7: return new Vector2(k, -k);
                default: return new Vector2(0, -1);
            }
        }

        /// <summary>Rotation about +Z (degrees) that turns local +Y into the cut direction.</summary>
        public static float DirAngle(Vector2 v)
        {
            return Mathf.Atan2(-v.x, v.y) * Mathf.Rad2Deg;
        }

        /// <summary>Rank shown to the player: Easy ranks by blocks sliced, Hard by percent of max score (plan rule).</summary>
        public static string PlayerRank(float hitRatio, float scorePct)
        {
            if (!Difficulty.rankByHits) return RankFor(scorePct);
            if (hitRatio >= 0.95f) return "SS";
            if (hitRatio >= 0.85f) return "S";
            if (hitRatio >= 0.70f) return "A";
            if (hitRatio >= 0.50f) return "B";
            return "C";
        }

        public static string RankFor(float pct)
        {
            if (pct >= 0.90f) return "SS";
            if (pct >= 0.80f) return "S";
            if (pct >= 0.65f) return "A";
            if (pct >= 0.50f) return "B";
            return "C";
        }
    }
}
