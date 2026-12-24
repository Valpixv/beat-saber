using System;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>Which walls play.</summary>
    public enum WallMode { Off = 0, SideOnly = 1, All = 2 }

    /// <summary>
    /// A level is one bundle of everything that makes the game easier or harder, so the operator has a single LEVEL
    /// button: which map is used, note speed, hit tolerance, bombs, walls and run length. Easy is tuned for people who
    /// never held a controller; the Motion levels allow for webcam tracking.
    /// </summary>
    [Serializable]
    public class DifficultyProfile
    {
        public string id;
        public string label;
        public float noteSpeed;       // m/s
        public float dirTolerance;    // degrees (180 = any direction counts)
        public bool bombs;
        public float density;         // generated-song density
        public float maxSongSeconds;  // songs fade out after this (0 = full song)
        public bool rankByHits;       // rank from blocks sliced instead of score %
        public WallMode walls;
        public string[] maps;         // preferred map names, best first
        public float hitbox = 1f;     // block hit size multiplier
        public float window = 1f;     // hit window multiplier
        public float swing = 1f;      // swing angle needed for full points, multiplier

        public static readonly DifficultyProfile Easy = new DifficultyProfile
        {
            id = "easy", label = "EASY", noteSpeed = 10f, dirTolerance = 90f, bombs = false,
            density = 0.7f, maxSongSeconds = 90f, rankByHits = true, walls = WallMode.Off,
            maps = new[] { "Easy", "Normal", "Hard", "Expert", "ExpertPlus" }
        };

        public static readonly DifficultyProfile Normal = new DifficultyProfile
        {
            id = "normal", label = "NORMAL", noteSpeed = 11f, dirTolerance = 75f, bombs = true,
            density = 0.85f, maxSongSeconds = 100f, rankByHits = true, walls = WallMode.SideOnly,
            maps = new[] { "Normal", "Hard", "Easy", "Expert", "ExpertPlus" }
        };

        public static readonly DifficultyProfile Hard = new DifficultyProfile
        {
            id = "hard", label = "HARD", noteSpeed = 12f, dirTolerance = 60f, bombs = true,
            density = 1f, maxSongSeconds = 0f, rankByHits = false, walls = WallMode.All,
            maps = new[] { "Hard", "Expert", "ExpertPlus", "Normal", "Easy" }
        };

        /// <summary>The v2 name of Hard.</summary>
        public static DifficultyProfile Standard => Hard;

        public static readonly DifficultyProfile MotionEasy = new DifficultyProfile
        {
            id = "motion-easy", label = "MOTION EASY", noteSpeed = 7f, dirTolerance = 180f, bombs = false,
            density = 0.5f, maxSongSeconds = 75f, rankByHits = true, walls = WallMode.Off,
            maps = new[] { "Motion", "Easy", "Normal", "Hard", "Expert", "ExpertPlus" },
            hitbox = 1.4f, window = 1.4f, swing = 0.5f
        };

        public static readonly DifficultyProfile MotionNormal = new DifficultyProfile
        {
            id = "motion-normal", label = "MOTION NORMAL", noteSpeed = 8.5f, dirTolerance = 100f, bombs = false,
            density = 0.7f, maxSongSeconds = 90f, rankByHits = true, walls = WallMode.SideOnly,
            maps = new[] { "MotionNormal", "Easy", "Motion", "Normal", "Hard", "Expert", "ExpertPlus" },
            hitbox = 1.4f, window = 1.3f, swing = 0.6f
        };

        static readonly DifficultyProfile[] HeadsetLevels = { Easy, Normal, Hard }, MotionLevels = { MotionEasy, MotionNormal };

        public static DifficultyProfile[] LevelsFor(BoothMode mode) => mode == BoothMode.Motion ? MotionLevels : HeadsetLevels;

        /// <summary>Ids saved by older versions map to today's levels ("standard" is now Hard, "booth" was Easy).</summary>
        public static string CurrentId(string id) => id == "standard" ? "hard" : id == "booth" ? "easy" : id;

        /// <summary>A level by id for the running mode; anything unknown is that mode's easiest level.</summary>
        public static DifficultyProfile ById(string id, BoothMode mode = BoothMode.Desktop)
        {
            id = CurrentId(id);
            var levels = LevelsFor(mode);
            foreach (var l in levels) if (l.id == id) return l;
            if (mode == BoothMode.Motion) return id == "normal" || id == "hard" ? MotionNormal : MotionEasy;
            return levels[0];
        }

        public static DifficultyProfile Next(DifficultyProfile d, BoothMode mode)
        {
            var levels = LevelsFor(mode);
            return levels[(Array.IndexOf(levels, d) + 1) % levels.Length];
        }
    }
}
