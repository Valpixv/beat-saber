using System;
using System.Collections;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Builds a playable Beatmap entirely in code: synthesized drums/bass/lead + notes that follow the music.
    /// Same seed = same song. Output is a normal Beatmap, so the rest of the game can't tell it was generated.
    /// </summary>
    public static class RandomBeatGenerator
    {
        public const int SampleRate = 48000;

        public static Beatmap Generate(int seed = 1234, float bpm = 120f, float length = 60f, float density = 1f, bool withAudio = true)
        {
            var map = new Beatmap
            {
                songId = "RandomTest",
                title = "Random Beat",
                artist = "Procedural",
                mapper = "Generator",
                difficulty = "Easy",
                bpm = bpm,
                generated = true
            };
            GenerateNotes(map, seed, bpm, length, density);
            GenerateWalls(map, seed, bpm, length);
            if (withAudio)
            {
                var samples = SynthSamples(seed, bpm, length, SampleRate);
                var clip = AudioClip.Create("RandomBeat_" + seed, samples.Length, 1, SampleRate, false);
                clip.SetData(samples, 0);
                map.clip = clip;
            }
            map.Finish();
            return map;
        }

        /// <summary>
        /// Same result as <see cref="Generate"/>, but the ~1 minute of audio is synthesized on a worker thread
        /// (Mathf is pure math, safe off the main thread); only the AudioClip is created back on the main thread.
        /// If synthesis fails the map still plays, silently, on the realtime clock.
        /// </summary>
        public static IEnumerator GenerateAsync(int seed, float bpm, float length, float density, Action<Beatmap> done)
        {
            var map = Generate(seed, bpm, length, density, withAudio: false);
            float[] samples = null;
            Exception error = null;
            var task = System.Threading.Tasks.Task.Run(() =>
            {
                try { samples = SynthSamples(seed, bpm, length, SampleRate); }
                catch (Exception ex) { error = ex; }
            });
            while (!task.IsCompleted) yield return null;
            if (error != null || samples == null)
            {
                Debug.LogWarning("[RandomBeat] Audio synthesis failed; playing without music: " + (error?.Message ?? "no samples"));
                done(map);
                yield break;
            }
            var clip = AudioClip.Create("RandomBeat_" + seed, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            map.clip = clip;
            done(map);
        }

        // ---------------------------------------------------------------- walls

        /// <summary>
        /// Side walls (at most one every 8 beats) and overhead walls (at most one every 16 beats), never in the first
        /// 8 or last 4 beats. Uses its own random stream so the notes are identical with or without walls.
        /// Which of them actually play (and which notes they remove) is decided per run by <see cref="WallFairness"/>.
        /// </summary>
        public static void GenerateWalls(Beatmap map, int seed, float bpm, float length)
        {
            var rng = new System.Random(seed * 31 + 7);
            float spb = 60f / bpm;
            int totalBeats = Mathf.FloorToInt(length / spb);
            float lastSide = -100f, lastCrouch = -100f;
            for (float beat = 8f; beat <= totalBeats - 6; beat += 2f)
            {
                if (beat - lastCrouch >= 16f && beat > totalBeats * 0.4f && rng.NextDouble() < 0.3)
                {
                    map.obstacles.Add(new ObstacleData { beat = beat, durationBeats = 1f, x = 0, w = 4, y = 2, h = 3 });
                    lastCrouch = beat;
                    lastSide = beat; // never stack a side wall on a duck
                    continue;
                }
                if (beat - lastSide >= 8f && rng.NextDouble() < 0.45)
                {
                    float dur = rng.NextDouble() < 0.5 ? 1f : 2f;
                    switch (rng.Next(3))
                    {
                        case 0: map.obstacles.Add(new ObstacleData { beat = beat, durationBeats = dur, x = 0, w = 2, y = 0, h = 5 }); break; // step right
                        case 1: map.obstacles.Add(new ObstacleData { beat = beat, durationBeats = dur, x = 2, w = 2, y = 0, h = 5 }); break; // step left
                        default: // a corridor: one wall on each outer lane, no dodge needed
                            map.obstacles.Add(new ObstacleData { beat = beat, durationBeats = dur, x = 0, w = 1, y = 0, h = 5 });
                            map.obstacles.Add(new ObstacleData { beat = beat, durationBeats = dur, x = 3, w = 1, y = 0, h = 5 });
                            break;
                    }
                    lastSide = beat + dur;
                }
            }
        }

        // ---------------------------------------------------------------- notes

        static readonly int[] UpDirs = { 0, 4, 5 };
        static readonly int[] DownDirs = { 1, 6, 7 };

        public static void GenerateNotes(Beatmap map, int seed, float bpm, float length, float density)
        {
            var rng = new System.Random(seed);
            float spb = 60f / bpm;
            int totalBeats = Mathf.FloorToInt(length / spb);
            float lastBeatAllowed = totalBeats - 2;
            int startCount = map.notes.Count;

            float[] lastHandBeat = { -10f, -10f };
            bool[] lastWasDown = { false, false }; // first cut of each hand is a down cut
            int lastCellX = -1, lastCellY = -1;
            float lastAnyBeat = -10f;
            int hand = 1;

            for (float beat = 4f; beat <= lastBeatAllowed; beat += 0.5f)
            {
                bool onBeat = Mathf.Approximately(beat % 1f, 0f);
                float progress = beat / totalBeats;
                float p = onBeat
                    ? Mathf.Lerp(0.5f, 0.95f, progress) * density
                    : Mathf.Lerp(0f, 0.45f, Mathf.InverseLerp(0.6f, 1f, progress)) * density;

                if (rng.NextDouble() < p)
                {
                    bool doubleHit = onBeat && progress > 0.35f && rng.NextDouble() < 0.12;
                    if (doubleHit)
                    {
                        // Both hands must be on the same swing phase, or the double would break one hand's flow.
                        if (beat - lastHandBeat[0] >= 1f && beat - lastHandBeat[1] >= 1f && lastWasDown[0] == lastWasDown[1])
                        {
                            bool down = !lastWasDown[0];
                            int row = down ? 1 + rng.Next(2) : rng.Next(2);
                            AddNote(map, beat, 1, row, NoteKind.Left, down ? 1 : 0);
                            AddNote(map, beat, 2, row, NoteKind.Right, down ? 1 : 0);
                            lastHandBeat[0] = lastHandBeat[1] = beat;
                            lastWasDown[0] = lastWasDown[1] = down;
                            lastCellX = 2; lastCellY = row;
                            lastAnyBeat = beat;
                            continue;
                        }
                    }

                    // Alternate hands; fall back to the other hand if this one is too soon.
                    int h = 1 - hand;
                    if (beat - lastHandBeat[h] < (onBeat ? 1f : 0.5f)) h = hand;
                    if (beat - lastHandBeat[h] < 0.5f || beat - lastAnyBeat < 0.5f) continue;

                    bool isDown = !lastWasDown[h];
                    int dir;
                    bool allowDiag = progress > 0.25f && rng.NextDouble() < 0.3;
                    if (isDown) dir = allowDiag ? DownDirs[1 + rng.Next(2)] : 1;
                    else dir = allowDiag ? UpDirs[1 + rng.Next(2)] : 0;

                    int col = h == 0 ? rng.Next(2) : 2 + rng.Next(2);
                    int rowPick = isDown ? (rng.NextDouble() < 0.75 ? 1 : 2) : (rng.NextDouble() < 0.8 ? 0 : 1);
                    if (col == lastCellX && rowPick == lastCellY)
                        col = h == 0 ? 1 - col : 5 - col;

                    AddNote(map, beat, col, rowPick, h == 0 ? NoteKind.Left : NoteKind.Right, dir);
                    lastHandBeat[h] = beat;
                    lastWasDown[h] = isDown;
                    lastCellX = col; lastCellY = rowPick;
                    lastAnyBeat = beat;
                    hand = h;
                }
                else if (onBeat && beat >= 8f && beat - lastAnyBeat >= 1f && rng.NextDouble() < 0.04 + 0.08 * progress)
                {
                    // Bomb: never in the first 8 beats, away from the last note's cell.
                    int bx = rng.Next(4), by = rng.NextDouble() < 0.5 ? 0 : 2;
                    if (bx == lastCellX) bx = (bx + 2) % 4;
                    map.notes.Add(new NoteData { beat = beat, x = bx, y = by, kind = NoteKind.Bomb, dir = 8 });
                    lastAnyBeat = beat - 0.5f;
                }
            }
            RemoveUnfairBombs(map, startCount);
        }

        static void RemoveUnfairBombs(Beatmap map, int start)
        {
            // A bomb must never sit in a swing path: no colour note within ±1 beat in the same or a neighbouring column.
            for (int i = map.notes.Count - 1; i >= start; i--)
            {
                var b = map.notes[i];
                if (b.kind != NoteKind.Bomb) continue;
                for (int j = start; j < map.notes.Count; j++)
                {
                    var n = map.notes[j];
                    if (n.kind == NoteKind.Bomb) continue;
                    if (Mathf.Abs(n.beat - b.beat) <= 1f && Mathf.Abs(n.x - b.x) <= 1) { map.notes.RemoveAt(i); break; }
                }
            }
        }

        static void AddNote(Beatmap map, float beat, int x, int y, NoteKind kind, int dir)
        {
            map.notes.Add(new NoteData { beat = beat, x = x, y = y, kind = kind, dir = dir });
        }

        // ---------------------------------------------------------------- audio

        static readonly int[] Scale = { 0, 3, 5, 7, 10 }; // minor pentatonic

        public static float[] SynthSamples(int seed, float bpm, float length, int sr)
        {
            int n = Mathf.CeilToInt((length + 1.5f) * sr);
            var buf = new float[n];
            var rng = new System.Random(seed ^ 0x5bd1e995);
            float spb = 60f / bpm;
            int totalBeats = Mathf.FloorToInt(length / spb);
            const float root = 55f; // A1

            int leadDeg = 2;
            for (int b = 0; b < totalBeats; b++)
            {
                int start = (int)(b * spb * sr);
                int inBar = b % 4;
                float progress = (float)b / totalBeats;

                if (inBar == 0 || inBar == 2) Kick(buf, start, sr);
                else Snare(buf, start, sr, rng);

                Hat(buf, start, sr, rng, 0.22f);
                Hat(buf, start + (int)(spb * 0.5f * sr), sr, rng, 0.13f);

                if (inBar == 0)
                {
                    int deg = Scale[rng.Next(Scale.Length)];
                    float f = root * Mathf.Pow(2f, deg / 12f);
                    Bass(buf, start, (int)(spb * 4f * sr * 0.95f), f, sr);
                }

                // Lead arpeggio on 8ths after the intro, getting busier with the song.
                if (b >= 8)
                {
                    for (int e = 0; e < 2; e++)
                    {
                        if (rng.NextDouble() > 0.45 + 0.4 * progress) continue;
                        leadDeg = Mathf.Clamp(leadDeg + rng.Next(-2, 3), 0, 9);
                        int semis = Scale[leadDeg % 5] + 12 * (leadDeg / 5);
                        float f = root * 8f * Mathf.Pow(2f, semis / 12f);
                        Pluck(buf, start + (int)(e * spb * 0.5f * sr), sr, f, 0.11f);
                    }
                }
            }

            for (int i = 0; i < n; i++) buf[i] = (float)Math.Tanh(buf[i] * 1.3f) * 0.8f;
            return buf;
        }

        static void Kick(float[] buf, int start, int sr)
        {
            int len = (int)(0.35f * sr);
            double phase = 0;
            for (int i = 0; i < len && start + i < buf.Length; i++)
            {
                float t = (float)i / sr;
                float f = 48f + 110f * Mathf.Exp(-t * 28f);
                phase += 2 * Math.PI * f / sr;
                buf[start + i] += (float)Math.Sin(phase) * Mathf.Exp(-t * 7f) * 0.95f;
            }
        }

        static void Snare(float[] buf, int start, int sr, System.Random rng)
        {
            int len = (int)(0.25f * sr);
            for (int i = 0; i < len && start + i < buf.Length; i++)
            {
                float t = (float)i / sr;
                float noise = (float)(rng.NextDouble() * 2 - 1);
                buf[start + i] += noise * Mathf.Exp(-t * 16f) * 0.38f
                                  + Mathf.Sin(2 * Mathf.PI * 185f * t) * Mathf.Exp(-t * 25f) * 0.3f;
            }
        }

        static void Hat(float[] buf, int start, int sr, System.Random rng, float amp)
        {
            int len = (int)(0.06f * sr);
            float prev = 0f;
            for (int i = 0; i < len && start + i < buf.Length; i++)
            {
                float t = (float)i / sr;
                float noise = (float)(rng.NextDouble() * 2 - 1);
                float hp = noise - prev; // crude high-pass
                prev = noise;
                buf[start + i] += hp * Mathf.Exp(-t * 70f) * amp;
            }
        }

        static void Bass(float[] buf, int start, int len, float f, int sr)
        {
            for (int i = 0; i < len && start + i < buf.Length; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Min(1f, t * 80f) * Mathf.Clamp01((len - i) / (0.05f * sr));
                float w = 2 * Mathf.PI * f * t;
                float s = Mathf.Sin(w) + 0.5f * Mathf.Sin(2 * w) + 0.25f * Mathf.Sin(3 * w);
                buf[start + i] += s * env * 0.16f;
            }
        }

        static void Pluck(float[] buf, int start, int sr, float f, float amp)
        {
            int len = (int)(0.28f * sr);
            for (int i = 0; i < len && start + i < buf.Length; i++)
            {
                float t = (float)i / sr;
                float w = 2 * Mathf.PI * f * t;
                // triangle-ish
                float s = Mathf.Asin(Mathf.Sin(w)) * 0.6366f;
                buf[start + i] += s * Mathf.Exp(-t * 9f) * amp;
            }
        }
    }
}
