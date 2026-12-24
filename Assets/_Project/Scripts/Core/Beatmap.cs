using System;
using System.Collections.Generic;
using UnityEngine;

namespace BoothSaber
{
    public enum NoteKind { Left = 0, Right = 1, Bomb = 3 }

    [Serializable]
    public struct NoteData
    {
        public float beat;
        public float time;   // seconds from audio start, filled by Beatmap.Finish()
        public int x;        // column 0-3
        public int y;        // row 0-2
        public NoteKind kind;
        public int dir;      // 0-8, 8 = any
        public int angle;    // angle offset (degrees, counter-clockwise)
    }

    /// <summary>
    /// A wall (Beat Saber "obstacle"). Grid units, like notes: x = lane 0-3, w = lanes wide,
    /// y = row 0-2 where it starts, h = rows tall (5 = full height). Walls starting at row 2+ are overhead (duck).
    /// </summary>
    [Serializable]
    public struct ObstacleData
    {
        public float beat, durationBeats;
        public float time, endTime;   // seconds, filled by Beatmap.Finish()
        public int x, y, w, h;
        public bool IsCrouch => y >= 2;
        /// <summary>Left/right edges in metres (head at x = 0 after recenter).</summary>
        public float Left => (x - 2) * Cfg.LaneSpacing;
        public float Right => (x - 2 + w) * Cfg.LaneSpacing;
    }

    [Serializable]
    public struct BpmChange
    {
        public float beat;
        public float bpm;
    }

    /// <summary>Song-agnostic map. Loaded maps and the random generator both produce this.</summary>
    public class Beatmap
    {
        public string songId = "";
        public string title = "";
        public string artist = "";
        public string mapper = "";
        public string difficulty = "";
        public float bpm = 120f;
        public float songTimeOffset;
        public bool generated;
        public AudioClip clip;
        public readonly List<BpmChange> bpmChanges = new List<BpmChange>();
        public readonly List<NoteData> notes = new List<NoteData>();
        public readonly List<ObstacleData> obstacles = new List<ObstacleData>();
        /// <summary>Walls dropped by Finish() because they were malformed (shown on the operator's Song issues page).</summary>
        public int RejectedWalls { get; private set; }
        /// <summary>Walls ForPlay removed because there isn't room to dodge them (or the mode doesn't allow them).</summary>
        public int LimitedWalls;
        /// <summary>Notes ForPlay removed because they sat inside a wall.</summary>
        public int NotesInsideWalls;

        public int ColorNoteCount { get; private set; }
        public int BombCount { get; private set; }

        /// <summary>When &gt; 0 the run ends here (Easy song cap); the conductor fades the music out.</summary>
        public float durationCap;
        public Beatmap source;

        public float Duration
        {
            get
            {
                if (durationCap > 0f) return durationCap;
                float last = notes.Count > 0 ? notes[notes.Count - 1].time + 1f : 0f;
                for (int i = 0; i < obstacles.Count; i++) last = Mathf.Max(last, obstacles[i].endTime + 0.5f);
                return clip != null ? Mathf.Max(clip.length, last) : last + 1f;
            }
        }

        public float BeatToTime(float beat)
        {
            float t = 0f, curBeat = 0f, curBpm = bpm;
            for (int i = 0; i < bpmChanges.Count; i++)
            {
                var c = bpmChanges[i];
                if (c.beat > beat) break;
                t += (c.beat - curBeat) * 60f / curBpm;
                curBeat = c.beat;
                curBpm = c.bpm > 0 ? c.bpm : curBpm;
            }
            t += (beat - curBeat) * 60f / curBpm;
            return t + songTimeOffset;
        }

        public float TimeToBeat(float time)
        {
            time -= songTimeOffset;
            float t = 0f, curBeat = 0f, curBpm = bpm;
            for (int i = 0; i < bpmChanges.Count; i++)
            {
                var c = bpmChanges[i];
                float segEnd = t + (c.beat - curBeat) * 60f / curBpm;
                if (segEnd > time) break;
                t = segEnd;
                curBeat = c.beat;
                curBpm = c.bpm > 0 ? c.bpm : curBpm;
            }
            return curBeat + (time - t) * curBpm / 60f;
        }

        /// <summary>
        /// The map actually played: same audio, notes filtered by the difficulty (bombs off, song cap).
        /// Score maximums and pools are computed from this, so they always match what spawns.
        /// </summary>
        public Beatmap ForPlay(DifficultyProfile d, WallSpace space = null, WallMode? wallMode = null)
        {
            var m = new Beatmap
            {
                songId = songId, title = title, artist = artist, mapper = mapper, difficulty = difficulty,
                bpm = bpm, songTimeOffset = songTimeOffset, generated = generated, clip = clip, source = this
            };
            m.bpmChanges.AddRange(bpmChanges);
            float full = Duration;
            float cap = d.maxSongSeconds > 0f && full > d.maxSongSeconds + 5f ? d.maxSongSeconds : 0f;
            foreach (var n in notes)
            {
                if (n.kind == NoteKind.Bomb && !d.bombs) continue;
                if (cap > 0f && n.time > cap - 2f) continue;
                m.notes.Add(n);
            }
            WallMode mode = wallMode ?? Settings.WallOverride(d);
            foreach (var o in obstacles)
            {
                if (cap > 0f && o.time > cap - 2f) continue;
                var w = o;
                if (cap > 0f && w.endTime > cap - 1f)
                {
                    // Shorten a wall that crosses the song cap.
                    float endBeat = TimeToBeat(cap - 1f);
                    w.durationBeats = Mathf.Max(0.25f, endBeat - w.beat);
                }
                m.obstacles.Add(w);
            }
            m.Finish();
            WallFairness.Apply(m, mode, space ?? WallSpace.Unknown);
            m.durationCap = cap;
            return m;
        }

        /// <summary>Most walls alive at once (for pool prewarm). A wall is alive from spawn until its back passes the player.</summary>
        public int PeakWalls(float travel)
        {
            int peak = 0;
            for (int i = 0; i < obstacles.Count; i++)
            {
                int alive = 0;
                float t = obstacles[i].time;
                for (int j = 0; j <= i; j++) if (obstacles[j].endTime + 0.5f >= t - travel) alive++;
                peak = Mathf.Max(peak, alive);
            }
            return peak;
        }

        /// <summary>Most notes alive at once (for pool prewarm).</summary>
        public int PeakConcurrent(float window)
        {
            int peak = 0, j = 0;
            for (int i = 0; i < notes.Count; i++)
            {
                while (notes[i].time - notes[j].time > window) j++;
                peak = Mathf.Max(peak, i - j + 1);
            }
            return peak;
        }

        /// <summary>Sort, clamp and compute note times. Call once after filling notes.</summary>
        public void Finish()
        {
            bpmChanges.Sort((a, b) => a.beat.CompareTo(b.beat));
            notes.Sort((a, b) => a.beat.CompareTo(b.beat));
            int colors = 0, bombs = 0;
            for (int i = 0; i < notes.Count; i++)
            {
                var n = notes[i];
                n.x = Mathf.Clamp(n.x, 0, 3);
                n.y = Mathf.Clamp(n.y, 0, 2);
                if (n.dir < 0 || n.dir > 8) n.dir = 8;
                n.time = BeatToTime(n.beat);
                notes[i] = n;
                if (n.kind == NoteKind.Bomb) bombs++; else colors++;
            }
            ColorNoteCount = colors;
            BombCount = bombs;

            obstacles.Sort((a, b) => a.beat.CompareTo(b.beat));
            for (int i = obstacles.Count - 1; i >= 0; i--)
            {
                var o = obstacles[i];
                // Malformed walls are dropped one by one; a single bad wall never drops the whole song.
                if (o.durationBeats <= 0f || o.w <= 0 || o.h <= 0 || o.x < 0 || o.x + o.w > 4 || o.y < 0 || o.y > 2)
                {
                    obstacles.RemoveAt(i);
                    RejectedWalls++;
                    continue;
                }
                o.time = BeatToTime(o.beat);
                o.endTime = BeatToTime(o.beat + o.durationBeats);
                obstacles[i] = o;
            }
        }
    }
}
