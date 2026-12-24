using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BoothSaber.EditorTools
{
    /// <summary>
    /// Makes playable maps from any song: finds the tempo and the first beat, follows small tempo drift, then places
    /// blocks on the strongest hits of every bar. Hands alternate and every hand goes down, up, down, up, so the swings
    /// always flow. Writes the same Info.dat + v3 maps as hand-made songs, so a map can still be fine-tuned later.
    /// </summary>
    public static class AutoMapper
    {
        public class Analysis
        {
            public float bpm, firstBeat, seconds, confidence;
            public readonly List<BpmChange> changes = new List<BpmChange>();
            /// <summary>Per half beat: how hard the music hits there (0..1 within its surroundings), and how loud the part is.</summary>
            public float[] hit, energy;
            public int HalfBeats => hit.Length;
        }

        class Level
        {
            public string name; public int rank; public float perSecond, minGapBeats, doubles, offBeats, diagonals; public bool walls, webcam;
        }

        static readonly Level[] Levels =
        {
            new Level { name = "Motion", rank = 0, perSecond = 0.75f, minGapBeats = 1f, doubles = 0f, offBeats = 0f, diagonals = 0f, webcam = true },
            new Level { name = "Easy", rank = 1, perSecond = 1.15f, minGapBeats = 1f, doubles = 0.04f, offBeats = 0f, diagonals = 0.1f },
            new Level { name = "MotionNormal", rank = 2, perSecond = 1.2f, minGapBeats = 1f, doubles = 0.04f, offBeats = 0f, diagonals = 0f, walls = true, webcam = true },
            new Level { name = "Normal", rank = 3, perSecond = 1.9f, minGapBeats = 0.5f, doubles = 0.08f, offBeats = 0.6f, diagonals = 0.25f, walls = true },
            new Level { name = "Hard", rank = 5, perSecond = 2.9f, minGapBeats = 0.5f, doubles = 0.14f, offBeats = 0.9f, diagonals = 0.4f, walls = true },
        };

        // ------------------------------------------------------------------ listening

        const int Hop = 256, Win = 1024;

        /// <param name="knownFirst">Seconds of the first beat when the tempo is certain too (songs that already have a map)</param>
        public static Analysis Analyse(float[] mono, int rate, float knownBpm = 0f, float knownFirst = -1f)
        {
            if (mono.Length < rate * 10) throw new Exception("The song is too short (at least 10 seconds).");
            float fps = (float)rate / Hop;
            Onsets(mono, rate, out var all, out var low, out var loud);
            float bpm = knownBpm > 0f ? knownBpm : Tempo(all, fps);
            float bestScore = -1f, phase = 0f, exact = bpm;
            // Fine search: the tempo whose grid collects the most onset strength over the whole song.
            float span = knownBpm > 0f ? 0.15f : bpm * 0.02f;
            for (int pass = 0; pass < 2; pass++)
            {
                float centre = exact, step = pass == 0 ? span / 20f : span / 200f, range = pass == 0 ? span : span / 20f;
                for (float b = centre - range; b <= centre + range + 1e-4f; b += step)
                {
                    float s = GridScore(all, fps, b, out float ph);
                    if (s > bestScore) { bestScore = s; exact = b; phase = ph; }
                }
            }
            float round = Mathf.Round(exact);
            if (Mathf.Abs(round - exact) < 0.12f)
            {
                float s = GridScore(all, fps, round, out float ph);
                if (s > bestScore * 0.985f) { exact = round; phase = ph; bestScore = s; }
            }
            float beat = 60f / exact;

            // Downbeat: of four neighbouring beats, the one where the bass hits hardest starts the bar.
            int bar = 0; float most = -1f;
            for (int k = 0; k < 4; k++)
            {
                float s = 0f;
                for (float t = phase + k * beat; t < mono.Length / (float)rate; t += 4f * beat) s += Peak(low, t * fps, 2);
                if (s > most) { most = s; bar = k; }
            }
            var a = new Analysis { bpm = exact, firstBeat = phase + bar * beat, seconds = mono.Length / (float)rate };
            while (a.firstBeat >= 4f * beat) a.firstBeat -= 4f * beat;
            float mean = 0f; foreach (var v in all) mean += v; mean /= all.Length;
            a.confidence = mean > 0f ? bestScore / mean : 0f;
            if (knownFirst >= 0f) { a.bpm = knownBpm; a.firstBeat = knownFirst; }
            else if (!FollowPlayers(a, all, low, fps)) FollowDrift(a, all, fps);

            var map = new Beatmap { bpm = a.bpm, songTimeOffset = a.firstBeat };
            map.bpmChanges.AddRange(a.changes);
            int halves = Mathf.Max(0, Mathf.FloorToInt(map.TimeToBeat(a.seconds) * 2f));
            a.hit = new float[halves];
            a.energy = new float[halves];
            var raw = new float[halves];
            for (int i = 0; i < halves; i++)
            {
                float f = map.BeatToTime(i * 0.5f) * fps;
                raw[i] = Peak(all, f, 3) + 0.7f * Peak(low, f, 3);
                a.energy[i] = loud[Mathf.Clamp((int)f, 0, loud.Length - 1)];
            }
            for (int i = 0; i < halves; i++)
            {
                float top = 1e-5f;
                for (int j = Mathf.Max(0, i - 16); j < Mathf.Min(halves, i + 17); j++) top = Mathf.Max(top, raw[j]);
                a.hit[i] = raw[i] / top;
            }
            return a;
        }

        /// <summary>Rise of the spectrum (what a listener hears as a hit), all bands and bass only, plus smoothed loudness.</summary>
        static void Onsets(float[] x, int rate, out float[] all, out float[] low, out float[] loud)
        {
            int n = (x.Length - Win) / Hop;
            all = new float[n]; low = new float[n]; loud = new float[n];
            var re = new float[Win]; var im = new float[Win];
            var prev = new float[Win / 2]; var mag = new float[Win / 2];
            var hann = new float[Win];
            for (int i = 0; i < Win; i++) hann[i] = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * i / Win);
            int bass = Mathf.Max(2, Mathf.CeilToInt(160f * Win / rate)), end = Mathf.Min(Win / 2, (int)(11000f * Win / rate));
            for (int f = 0; f < n; f++)
            {
                float e = 0f;
                for (int i = 0; i < Win; i++) { float s = x[f * Hop + i]; re[i] = s * hann[i]; im[i] = 0f; e += s * s; }
                loud[f] = Mathf.Sqrt(e / Win);
                Fft(re, im);
                float sumLow = 0f, sumAll = 0f;
                for (int k = 1; k < end; k++)
                {
                    mag[k] = Mathf.Log(1f + 40f * Mathf.Sqrt(re[k] * re[k] + im[k] * im[k]) / Win * 4f);
                    float d = mag[k] - prev[k];
                    if (d > 0f) { sumAll += d; if (k <= bass) sumLow += d; }
                }
                all[f] = f == 0 ? 0f : sumAll / end;
                low[f] = f == 0 ? 0f : sumLow / bass;
                var t = prev; prev = mag; mag = t;
            }
            // Only what stands out from the last half second counts.
            Flatten(all, rate / Hop / 2);
            Flatten(low, rate / Hop / 2);
            Smooth(loud, rate / Hop);
            float max = 1e-6f; foreach (var v in loud) max = Mathf.Max(max, v);
            for (int i = 0; i < n; i++) loud[i] /= max;
        }

        static void Flatten(float[] v, int half)
        {
            var mean = (float[])v.Clone();
            Smooth(mean, half);
            for (int i = 0; i < v.Length; i++) v[i] = Mathf.Max(0f, v[i] - mean[i]);
        }

        static void Smooth(float[] v, int half)
        {
            var sum = new double[v.Length + 1];
            for (int i = 0; i < v.Length; i++) sum[i + 1] = sum[i] + v[i];
            for (int i = 0; i < v.Length; i++)
            {
                int a = Mathf.Max(0, i - half), b = Mathf.Min(v.Length, i + half + 1);
                v[i] = (float)((sum[b] - sum[a]) / (b - a));
            }
        }

        /// <summary>A hit is strongest in the analysis window it sits in the middle of: frame -> seconds.</summary>
        static float FrameOffset => 0.5f * Win / Hop;

        static float Peak(float[] v, float frame, int around)
        {
            int c = Mathf.RoundToInt(frame - FrameOffset);
            float m = 0f;
            for (int i = Mathf.Max(0, c - around); i <= Mathf.Min(v.Length - 1, c + around); i++) m = Mathf.Max(m, v[i]);
            return m;
        }

        static float Tempo(float[] on, float fps)
        {
            float best = -1f, bpm = 120f;
            for (float b = 70f; b <= 180f; b += 0.25f)
            {
                float lag = 60f / b * fps, s = 0f;
                // One, two and four beats apart; people clap along at around 125.
                for (int k = 1; k <= 4; k *= 2) s += Correlate(on, lag * k) / (k == 1 ? 1f : 1.5f);
                float d = Mathf.Log(b / 125f, 2f);
                s *= Mathf.Exp(-0.5f * d * d / (0.55f * 0.55f));
                if (s > best) { best = s; bpm = b; }
            }
            return bpm;
        }

        static float Correlate(float[] v, float lag)
        {
            int l = (int)lag; float u = lag - l; double s = 0; int n = v.Length - l - 1;
            if (n <= 0) return 0f;
            for (int i = 0; i < n; i++) s += v[i] * (v[i + l] * (1f - u) + v[i + l + 1] * u);
            return (float)(s / n);
        }

        /// <summary>Mean onset strength on the beats of a grid with this tempo, for its best phase (seconds of its first beat).</summary>
        static float GridScore(float[] on, float fps, float bpm, out float phase)
        {
            float beat = 60f / bpm * fps;
            int slots = Mathf.CeilToInt(beat);
            var sum = new float[slots];
            int beats = 0;
            for (float t = 0; t < on.Length - 1; t += beat, beats++)
                for (int s = 0; s < slots; s++)
                {
                    float p = t + s; int i = (int)p;
                    if (i + 1 < on.Length) sum[s] += Mathf.Lerp(on[i], on[i + 1], p - i);
                }
            int b = 0;
            for (int s = 1; s < slots; s++) if (sum[s] > sum[b]) b = s;
            float l = sum[(b + slots - 1) % slots], m = sum[b], r = sum[(b + 1) % slots], den = l - 2f * m + r;
            float fine = Mathf.Abs(den) > 1e-9f ? Mathf.Clamp(0.5f * (l - r) / den, -0.5f, 0.5f) : 0f;
            phase = Mathf.Repeat((b + fine + FrameOffset) / fps, 60f / bpm);
            return m / Mathf.Max(1, beats);
        }

        /// <summary>
        /// Music played by people speeds up and slows down, so no single tempo fits it. Finds the chain of beats that hits
        /// the music hardest while its steps stay close to the tempo, and gives every beat its own length.
        /// Returns false when a steady grid fits just as well (most produced music).
        /// </summary>
        static bool FollowPlayers(Analysis a, float[] all, float[] low, float fps)
        {
            int n = all.Length;
            float per = 60f / a.bpm * fps;
            var o = new float[n];
            float da = Spread(all), dl = Spread(low);
            // Blurred by about 10 ms: instruments never start at exactly the same moment.
            for (int i = 2; i < n - 2; i++)
                for (int k = -2; k <= 2; k++) o[i] += (all[i + k] / da + 0.8f * low[i + k] / dl) * Mathf.Exp(-0.125f * k * k);
            float d = Spread(o);
            for (int i = 0; i < n; i++) o[i] /= d;

            int near = Mathf.Max(1, (int)(per * 0.6f)), far = (int)(per * 1.6f);
            if (n < far * 8) return false;
            var cost = new float[far + 1];
            for (int s = near; s <= far; s++) { float l = Mathf.Log(s / per); cost[s] = 400f * l * l; }
            var sum = (float[])o.Clone();
            var from = new int[n];
            for (int i = 0; i < n; i++) from[i] = -1;
            for (int i = far; i < n; i++)
            {
                float best = float.MinValue; int at = -1;
                for (int s = near; s <= far; s++) { float v = sum[i - s] - cost[s]; if (v > best) { best = v; at = i - s; } }
                sum[i] += best; from[i] = at;
            }
            int end = n - 1;
            for (int i = Mathf.Max(0, n - (int)(per * 1.5f)); i < n; i++) if (sum[i] > sum[end]) end = i;
            var beats = new List<float>();
            for (int i = end; i >= 0; i = from[i])
            {
                float l = i > 0 ? o[i - 1] : 0f, r = i < n - 1 ? o[i + 1] : 0f, den = l - 2f * o[i] + r;
                float fine = den < -1e-6f ? Mathf.Clamp(0.5f * (l - r) / den, -0.5f, 0.5f) : 0f;
                beats.Add((i + fine + FrameOffset) / fps);
            }
            beats.Reverse();
            if (beats.Count < 12) return false;

            float At(float sec) { float f = sec * fps - FrameOffset; int i = (int)f; return i < 0 || i + 1 >= n ? 0f : Mathf.Lerp(o[i], o[i + 1], f - i); }
            float chain = 0f, grid = 0f; int count = 0;
            foreach (float b in beats) chain += At(b);
            for (float s = a.firstBeat; s < a.seconds; s += 60f / a.bpm) { grid += At(s); count++; }
            chain /= beats.Count; grid /= Mathf.Max(1, count);
            if (chain < grid * 1.35f) return false;

            int bar = 0; float most = -1f;
            for (int k = 0; k < 4; k++)
            {
                float s = 0f;
                for (int i = k; i < beats.Count; i += 4) s += Peak(low, beats[i] * fps, 2);
                if (s > most) { most = s; bar = k; }
            }
            a.firstBeat = beats[bar];
            a.bpm = 60f / (beats[bar + 1] - beats[bar]);
            a.changes.Clear();
            for (int i = bar + 1; i + 1 < beats.Count; i++) a.changes.Add(new BpmChange { beat = i - bar, bpm = 60f / (beats[i + 1] - beats[i]) });
            float mean = 0f; foreach (float v in o) mean += v;
            a.confidence = 2f * chain / (mean / n);
            Debug.Log($"[AutoMapper] The tempo moves with the players: {beats.Count} beats followed one by one (on the beat {chain:0.00}, a steady grid {grid:0.00}).");
            return true;
        }

        static float Spread(float[] v)
        {
            double m = 0, s = 0;
            foreach (float x in v) m += x;
            m /= v.Length;
            foreach (float x in v) s += (x - m) * (x - m);
            return Mathf.Max(1e-6f, (float)Math.Sqrt(s / v.Length));
        }

        /// <summary>Generated music isn't always perfectly steady: every 16 beats the grid may shift a little to stay on the hits.</summary>
        static void FollowDrift(Analysis a, float[] on, float fps)
        {
            const int block = 16;
            float beat = 60f / a.bpm, shift = 0f, worst = 0f;
            int blocks = Mathf.FloorToInt((a.seconds - a.firstBeat) / beat / block);
            var at = new List<float>();
            for (int k = 0; k < blocks; k++)
            {
                float bestS = -1f, here = -1f, bestD = shift;
                for (float d = shift - 0.024f; d <= shift + 0.0241f; d += 0.004f)
                {
                    float s = 0f;
                    for (int b = 0; b < block; b++) s += Peak(on, (a.firstBeat + (k * block + b) * beat + d) * fps, 1);
                    if (Mathf.Abs(d - shift) < 0.001f) here = s;
                    if (s > bestS) { bestS = s; bestD = d; }
                }
                if (bestS > here * 1.08f) shift = Mathf.Lerp(shift, bestD, 0.6f);
                worst = Mathf.Max(worst, Mathf.Abs(shift));
                at.Add(a.firstBeat + k * block * beat + shift);
            }
            if (worst < 0.015f) return;
            for (int k = 0; k + 1 < at.Count; k++)
            {
                float b = block * 60f / (at[k + 1] - at[k]);
                if (k == 0) { a.firstBeat = at[0]; a.bpm = b; }
                else a.changes.Add(new BpmChange { beat = k * block, bpm = b });
            }
        }

        static void Fft(float[] re, float[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2 * Math.PI / len;
                float wr = (float)Math.Cos(ang), wi = (float)Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    float cr = 1f, ci = 0f;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int p = i + k, q = p + len / 2;
                        float tr = re[q] * cr - im[q] * ci, ti = re[q] * ci + im[q] * cr;
                        re[q] = re[p] - tr; im[q] = im[p] - ti; re[p] += tr; im[p] += ti;
                        float nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ placing blocks

        public static Beatmap MakeMap(Analysis a, string level, int seed)
        {
            var lv = Array.Find(Levels, l => l.name == level) ?? Levels[1];
            var map = new Beatmap { bpm = a.bpm, songTimeOffset = a.firstBeat, difficulty = lv.name };
            map.bpmChanges.AddRange(a.changes);
            const int phrase = 32; // half beats = 4 bars
            float beatSec = 60f / a.bpm;
            int start = Mathf.Max(8, Mathf.CeilToInt((2.5f - a.firstBeat) / beatSec / 4f) * 8), end = a.HalfBeats - 4;

            // 1. Which half beats get a block: the strongest of each phrase, more in loud parts, fewer at the start.
            var pick = new bool[Mathf.Max(end, 0) + 1];
            int gap = Mathf.RoundToInt(lv.minGapBeats * 2f);
            for (int p = start; p < end; p += phrase)
            {
                int stop = Mathf.Min(p + phrase, end);
                float e = 0f; for (int i = p; i < stop; i++) e += a.energy[i];
                e /= stop - p;
                float progress = (float)(p - start) / Mathf.Max(1, end - start);
                float want = lv.perSecond * (stop - p) * 0.5f * beatSec * Mathf.Lerp(0.55f, 1.15f, Mathf.Clamp01(e * 1.3f)) * Mathf.Lerp(0.7f, 1.1f, Mathf.Clamp01(progress * 3f));
                var order = new List<int>();
                for (int i = p; i < stop; i++) if (i % 2 == 0 || lv.offBeats > 0f) order.Add(i);
                order.Sort((i, j) => Weight(a, j, lv).CompareTo(Weight(a, i, lv)));
                int got = 0;
                foreach (int i in order)
                {
                    if (got >= Mathf.RoundToInt(want)) break;
                    if (a.hit[i] < 0.08f) continue; // silence stays silent
                    bool clash = false;
                    for (int j = Mathf.Max(0, i - gap + 1); j < Mathf.Min(pick.Length, i + gap); j++) clash |= pick[j];
                    if (clash) continue;
                    pick[i] = true;
                    got++;
                }
            }

            // 2. Hands and directions. The same phrase shape comes back (A A B A), like a chorus of moves.
            var down = new[] { true, true };
            var last = new[] { -99, -99 };
            int hand = 1;
            for (int i = start; i < end; i++)
            {
                if (!pick[i]) continue;
                int ph = (i - start) / phrase, inPhrase = (i - start) % phrase;
                var rng = new System.Random(seed * 7919 + (ph % 4 == 2 ? 1 + ph : 0) * 101 + inPhrase);
                bool strong = i % 8 == 0 && a.hit[i] > 0.6f;
                bool both = lv.doubles > 0f && i % 2 == 0 && down[0] == down[1] && i - last[0] >= 2 && i - last[1] >= 2 && rng.NextDouble() < lv.doubles * (strong ? 4f : 1f);
                if (both)
                {
                    int row = down[0] ? 1 : 0;
                    for (int h = 0; h < 2; h++) { Put(map, i, h, h == 0 ? 1 : 2, row, down[h] ? 1 : 0); down[h] = !down[h]; last[h] = i; }
                    continue;
                }
                int use = 1 - hand;
                if (i - last[use] < 2) use = hand;
                if (i - last[use] < Mathf.Max(2, gap)) continue; // no hand ever swings twice within a beat
                hand = use;
                bool d = down[use];
                int col = use == 0 ? rng.Next(2) : 2 + rng.Next(2);
                if (lv.webcam) col = use == 0 ? 1 : 2; // webcam: stay in front of the shoulders
                bool diag = rng.NextDouble() < lv.diagonals;
                // Diagonals open outwards on the way up and come back in on the way down.
                int dir = !diag ? (d ? 1 : 0) : use == 0 ? (d ? 7 : 4) : (d ? 6 : 5);
                int y = d ? (lv.rank >= 5 && rng.NextDouble() < 0.25 ? 2 : 1) : (lv.webcam ? 1 : 0);
                Put(map, i, use, col, y, dir);
                down[use] = !d;
                last[use] = i;
            }
            if (lv.walls) Walls(map, a, start, end, seed);
            map.Finish();
            return map;
        }

        static float Weight(Analysis a, int i, Level lv)
        {
            float place = i % 8 == 0 ? 0.35f : i % 4 == 0 ? 0.25f : i % 2 == 0 ? 0.15f : 0f;
            return (a.hit[i] + place) * (i % 2 == 0 ? 1f : lv.offBeats);
        }

        static void Put(Beatmap map, int half, int hand, int x, int y, int dir) =>
            map.notes.Add(new NoteData { beat = half * 0.5f, x = x, y = y, kind = hand == 0 ? NoteKind.Left : NoteKind.Right, dir = dir });

        /// <summary>A dodge or a duck at the turn of a phrase, where players expect something new. Blocks in the way are removed.</summary>
        static void Walls(Beatmap map, Analysis a, int start, int end, int seed)
        {
            var rng = new System.Random(seed + 5);
            int side = rng.Next(2);
            for (int p = start + 32, k = 0; p + 8 < end; p += 32, k++)
            {
                float beat = p * 0.5f;
                bool duck = k % 4 == 3;
                var o = duck ? new ObstacleData { beat = beat, durationBeats = 1f, x = 0, w = 4, y = 2, h = 3 }
                             : new ObstacleData { beat = beat, durationBeats = 2f, x = side == 0 ? 0 : 2, w = 2, y = 0, h = 5 };
                map.obstacles.Add(o);
                side = 1 - side;
                map.notes.RemoveAll(n => n.beat > beat - 0.6f && n.beat < beat + o.durationBeats + 0.6f && (duck ? n.y == 2 : n.x >= o.x && n.x < o.x + o.w));
            }
        }

        // ------------------------------------------------------------------ files

        /// <summary>Writes Info.dat and the maps into a song folder (replacing what was there).</summary>
        public static string WriteSong(string folder, string audioFile, string title, string artist, Analysis a, int seed, SongEntry old = null)
        {
            string N(float v) => v.ToString("0.######", CultureInfo.InvariantCulture);
            var info = new StringBuilder();
            var report = new StringBuilder(a.changes.Count > 40 ? $"about {60f * a.changes.Count / Mathf.Max(1f, a.seconds - a.firstBeat):0} BPM, follows the players" : $"{a.bpm:0.##} BPM");
            var diffs = new List<string>();
            foreach (var lv in Levels)
            {
                var map = MakeMap(a, lv.name, seed);
                var sb = new StringBuilder("{\n\"version\":\"3.3.0\",\n\"bpmEvents\":[{\"b\":0,\"m\":" + N(a.bpm) + "}");
                foreach (var c in a.changes) sb.Append(",{\"b\":" + N(c.beat) + ",\"m\":" + N(c.bpm) + "}");
                sb.Append("],\n\"colorNotes\":[");
                for (int i = 0; i < map.notes.Count; i++)
                {
                    var n = map.notes[i];
                    sb.Append(i > 0 ? ",\n" : "\n").Append($"{{\"b\":{N(n.beat)},\"x\":{n.x},\"y\":{n.y},\"c\":{(int)n.kind},\"d\":{n.dir},\"a\":0}}");
                }
                sb.Append("],\n\"bombNotes\":[],\n\"obstacles\":[");
                for (int i = 0; i < map.obstacles.Count; i++)
                {
                    var o = map.obstacles[i];
                    sb.Append(i > 0 ? ",\n" : "\n").Append($"{{\"b\":{N(o.beat)},\"d\":{N(o.durationBeats)},\"x\":{o.x},\"y\":{o.y},\"w\":{o.w},\"h\":{o.h}}}");
                }
                sb.Append("]\n}\n");
                string file = lv.name + "Standard.dat";
                File.WriteAllText(folder + "/" + file, sb.ToString());
                diffs.Add($"{{\"_difficulty\":\"{lv.name}\",\"_difficultyRank\":{lv.rank},\"_beatmapFilename\":\"{file}\",\"_noteJumpMovementSpeed\":12}}");
                report.Append($" · {lv.name} {map.ColorNoteCount}");
            }
            if (old != null)
                foreach (var kv in old.maps) // hand-made maps stay
                    if (!Array.Exists(Levels, l => l.name == kv.Key) && File.Exists(folder + "/" + kv.Value))
                    {
                        diffs.Add($"{{\"_difficulty\":\"{kv.Key}\",\"_difficultyRank\":{(kv.Key == "ExpertPlus" ? 9 : 7)},\"_beatmapFilename\":\"{kv.Value}\",\"_noteJumpMovementSpeed\":12}}");
                        report.Append(" · " + kv.Key + " kept");
                    }
            string E(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
            info.Append("{\n\"_version\":\"2.1.0\",\n");
            info.Append($"\"_songName\":\"{E(title)}\",\n\"_songSubName\":\"\",\n\"_songAuthorName\":\"{E(artist)}\",\n\"_levelAuthorName\":\"Booth Saber AutoMapper\",\n");
            info.Append($"\"_beatsPerMinute\":{N(a.bpm)},\n\"_songTimeOffset\":{N(a.firstBeat)},\n\"_songFilename\":\"{E(audioFile)}\",\n\"_coverImageFilename\":\"\",\n");
            info.Append("\"_difficultyBeatmapSets\":[{\"_beatmapCharacteristicName\":\"Standard\",\"_difficultyBeatmaps\":[\n" + string.Join(",\n", diffs) + "\n]}]\n}\n");
            File.WriteAllText(folder + "/Info.dat", info.ToString());
            return report.ToString();
        }

        /// <summary>Song file → folder in the brand's music with audio, Info.dat and the maps. Returns a line for the user.</summary>
        public static string AddSong(BrandPack b, string audioPath, float knownBpm = 0f, string title = null, string artist = "")
        {
            string ext = Path.GetExtension(audioPath).ToLowerInvariant();
            if (ext != ".ogg" && ext != ".wav" && ext != ".mp3") throw new Exception("Use an .ogg, .mp3 or .wav file.");
            title = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(audioPath) : title.Trim();
            string id = BrandFolders.SafeName(title);
            if (id.Length == 0) id = "Song" + Mathf.Abs(title.GetHashCode() % 10000);
            string folder = BrandFolders.FolderOf(b) + "/music/" + id;
            string asset = BrandFolders.Bring(b, audioPath, "music/" + id + "/song" + ext);
            if (ext == ".mp3") asset = ToWav(asset);
            return title + ": " + MapFolder(folder, Path.GetFileName(asset), title, artist, knownBpm);
        }

        /// <summary>
        /// Every MP3 decoder adds a different bit of silence at the start (up to 50 ms), so blocks placed with one decoder
        /// would be off the beat with another. As a WAV, the song that is measured here is exactly the song that plays.
        /// </summary>
        static string ToWav(string mp3)
        {
            var clip = Decoded(mp3);
            var raw = new float[clip.samples * clip.channels];
            if (!clip.GetData(raw, 0)) throw new Exception("Can't read the sound data of " + Path.GetFileName(mp3));
            string wav = Path.ChangeExtension(mp3, ".wav");
            using (var w = new BinaryWriter(File.Create(wav)))
            {
                int bytes = raw.Length * 2;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)clip.channels); w.Write(clip.frequency);
                w.Write(clip.frequency * clip.channels * 2); w.Write((short)(clip.channels * 2)); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                foreach (float v in raw) w.Write((short)Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 32767f));
            }
            AssetDatabase.DeleteAsset(mp3); // the copy in the brand folder, never the user's own file
            AssetDatabase.ImportAsset(wav, ImportAssetOptions.ForceUpdate);
            return wav;
        }

        /// <summary>Batch: -folder &lt;song folder name&gt;: make the maps of a song that is already in the default brand again.</summary>
        public static void RemapFromCommandLine()
        {
            string Arg(string key) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, key); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
            string folder = $"{BrandFolders.Root}/{BrandFolders.DefaultFolder}/music/{Arg("-folder")}";
            var e = new SongEntry { id = Arg("-folder") };
            BeatmapLoader.ParseInfo(File.ReadAllText(folder + "/Info.dat"), e);
            MapFolder(folder, e.audioFile, e.title, e.artist);
        }

        /// <summary>
        /// Batch: -song &lt;file&gt; [-title ..] [-artist ..] [-bpm ..] [-licence ..] [-brand ..]. Adds the song and makes it the
        /// brand's only track.
        /// </summary>
        public static void AddSongFromCommandLine()
        {
            string Arg(string key) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, key); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }
            var b = BrandFolders.Find(Arg("-brand") ?? BrandFolders.DefaultFolder);
            string file = Arg("-song"), title = Arg("-title") ?? Path.GetFileNameWithoutExtension(file);
            float.TryParse(Arg("-bpm") ?? "0", NumberStyles.Float, CultureInfo.InvariantCulture, out float bpm);
            AddSong(b, file, bpm, title, Arg("-artist") ?? "");
            b.playlist = new[] { new BrandSong { songId = BrandFolders.SafeName(title), licenceNote = Arg("-licence") ?? "" } };
            EditorUtility.SetDirty(b);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Batch: (re)make the maps of the default track.</summary>
        public static void MapDemoSong() =>
            MapFolder($"{BrandFolders.Root}/{BrandFolders.DefaultFolder}/music/BoothDemo", "song.wav", "Booth Demo", "Booth Saber (original)");

        /// <summary>The editor may only read songs that are kept decoded (the game itself loads the original file, not this import).</summary>
        static AudioClip Decoded(string path)
        {
            if (AssetImporter.GetAtPath(path) is AudioImporter imp)
            {
                var set = imp.defaultSampleSettings;
                if (set.loadType != AudioClipLoadType.DecompressOnLoad || !set.preloadAudioData || set.compressionFormat != AudioCompressionFormat.PCM)
                {
                    set.loadType = AudioClipLoadType.DecompressOnLoad;
                    set.preloadAudioData = true;
                    set.compressionFormat = AudioCompressionFormat.PCM;
                    imp.defaultSampleSettings = set;
                    imp.SaveAndReimport();
                }
            }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (!clip) throw new Exception("Unity can't read " + Path.GetFileName(path));
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            return clip;
        }

        public static string MapFolder(string folder, string audioFile, string title, string artist, float knownBpm = 0f)
        {
            var clip = Decoded(folder + "/" + audioFile);
            var raw = new float[clip.samples * clip.channels];
            if (!clip.GetData(raw, 0)) throw new Exception("Can't read the sound data of " + audioFile);
            int ch = clip.channels;
            var mono = new float[clip.samples];
            for (int i = 0; i < mono.Length; i++) { float s = 0f; for (int c = 0; c < ch; c++) s += raw[i * ch + c]; mono[i] = s / ch; }
            // A song that already has a hand-made map keeps that map's tempo and start, so old and new maps agree.
            SongEntry old = null;
            if (File.Exists(folder + "/Info.dat"))
            {
                var e = new SongEntry { id = title };
                try { if (BeatmapLoader.ParseInfo(File.ReadAllText(folder + "/Info.dat"), e)) foreach (var k in e.maps.Keys) if (!Array.Exists(Levels, l => l.name == k)) old = e; }
                catch (Exception ex) { Debug.LogWarning("[AutoMapper] Old Info.dat ignored: " + ex.Message); }
            }
            var a = old != null ? Analyse(mono, clip.frequency, old.bpm, Mathf.Max(0f, old.songTimeOffset)) : Analyse(mono, clip.frequency, knownBpm);
            string line = WriteSong(folder, audioFile, title, artist, a, title.Length * 31 + mono.Length % 997, old);
            AssetDatabase.Refresh();
            if (a.confidence < 3f) line += "  — weak beat: listen to it, and type the BPM if blocks are off";
            Debug.Log("[AutoMapper] " + title + ": " + line);
            return line;
        }
    }
}
