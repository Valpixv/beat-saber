using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Automated playtest (player started with -playtest): walks the full booth flow like a visitor would,
    /// lets the bot play each song, captures screenshots, and writes a JSON + text report, then quits.
    ///   -out &lt;dir&gt;      report/screenshot folder (default persistentDataPath/playtest)
    ///   -bot human|perfect
    ///   -song &lt;id|all&gt;  which song(s) to play (default all)
    ///   -name &lt;text&gt;    name to type (omit to keep the automatic one)
    ///   -email &lt;text&gt;   email to type (omit to press SKIP)
    ///   -operator        also exercise the operator menu (all pages, CSV export, every brand)
    /// </summary>
    public class PlaytestHarness : MonoBehaviour
    {
        public bool Active => true;

        string outDir;
        readonly StringBuilder events = new StringBuilder();
        readonly List<string> screenshots = new List<string>();
        readonly List<string> logErrors = new List<string>();
        readonly List<string> logWarnings = new List<string>();
        readonly List<float> frameMs = new List<float>(100000);
        readonly List<float> timingErrors = new List<float>();
        readonly List<string> runs = new List<string>();
        int cuts, good, bad, misses, bombs;
        float runStart;
        bool recordingFrames;
        long memStart;
        int shot;

        void Awake()
        {
            outDir = CommandLine.Get("-out", Path.Combine(Application.persistentDataPath, "playtest"));
            Directory.CreateDirectory(outDir);
            Application.logMessageReceived += OnLog;
        }

        void OnDestroy() { Application.logMessageReceived -= OnLog; }

        void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                logErrors.Add(msg + (string.IsNullOrEmpty(stack) ? "" : " @ " + stack.Split('\n')[0]));
            else if (type == LogType.Warning) logWarnings.Add(msg);
        }

        int skipFrames;      // frames spent saving a screenshot are the harness's cost, not the game's
        int screenshotFrames;

        void Update()
        {
            if (!recordingFrames) return;
            if (skipFrames > 0) { skipFrames--; screenshotFrames++; return; }
            frameMs.Add(Time.unscaledDeltaTime * 1000f);
        }

        public void Begin() { StartCoroutine(Run()); }

        IEnumerator Run()
        {
            memStart = GC.GetTotalMemory(false);
            var flow = Game.Flow;
            LogNote($"Playtest start. Mode={Game.Rig.Mode} Brand={Game.Brand.Active.brandName} Songs={Game.Library.Songs.Count} Screen={Screen.width}x{Screen.height}");
            foreach (var e in Game.Library.Errors) LogNote("Library error: " + e);

            yield return new WaitForSeconds(4f);
            yield return Shot("01_attract");

            string wanted = CommandLine.Get("-song", "all");
            var songs = new List<SongEntry>();
            foreach (var s in flow.Songs)
                if (wanted == "all" || string.Equals(s.id, wanted, StringComparison.OrdinalIgnoreCase)) songs.Add(s);
            if (songs.Count == 0) { LogNote("No song matched -song " + wanted); songs.Add(Game.Library.Songs[0]); }

            flow.BotForPlay = true;
            int runIndex = 0;
            foreach (var song in songs)
            {
                runIndex++;
                if (flow.State != BoothState.Attract) flow.Go(BoothState.Attract);
                yield return new WaitForSeconds(1f);
                flow.PressStart();
                yield return new WaitForSeconds(0.5f);

                yield return Shot($"{runIndex:00}_02_name");
                string name = CommandLine.Get("-name");
                if (name != null)
                {
                    flow.EditName();
                    foreach (var c in name) { flow.TypeChar(c); yield return new WaitForSeconds(0.05f); }
                    yield return Shot($"{runIndex:00}_02b_keyboard");
                }
                if (!flow.SubmitName()) { LogNote("Name '" + name + "' rejected; using an automatic one"); flow.QuickName(); }
                yield return new WaitForSeconds(0.5f);
                if (flow.State == BoothState.SongSelect) yield return Shot($"{runIndex:00}_04_songselect");

                cuts = good = bad = misses = bombs = 0;
                timingErrors.Clear();
                flow.ChooseSong(song);
                float t0 = Time.realtimeSinceStartup;
                if (flow.State == BoothState.Tutorial)
                {
                    yield return new WaitForSeconds(3.5f);
                    yield return Shot($"{runIndex:00}_04b_tutorial");
                    while (flow.State == BoothState.Tutorial && Time.realtimeSinceStartup - t0 < 30f) yield return null;
                }
                t0 = Time.realtimeSinceStartup;
                while (flow.State == BoothState.Countdown && Time.realtimeSinceStartup - t0 < 30f) yield return null;
                if (flow.State != BoothState.Playing)
                {
                    LogNote($"Song '{song.id}' did not start (state {flow.State})");
                    runs.Add($"{{\"song\":\"{Esc(song.id)}\",\"started\":false}}");
                    continue;
                }

                recordingFrames = true;
                runStart = Time.realtimeSinceStartup;
                bool s25 = false, s50 = false, s75 = false, sWall = false, sDuck = false, sInside = false;
                while (flow.State == BoothState.Playing)
                {
                    float p = Game.Conductor.Progress;
                    // Wall screenshots: one approaching side wall, one overhead wall, and the in-wall feedback.
                    foreach (var w in Game.Walls.Active)
                    {
                        if (!sWall && !w.Data.IsCrouch && w.Front < 7f && w.Front > 3f) { sWall = true; yield return Shot($"{runIndex:00}_05w_wall"); break; }
                        if (!sDuck && w.Data.IsCrouch && w.Front < 2.5f && w.Front > 0.5f) { sDuck = true; yield return Shot($"{runIndex:00}_05d_duck"); break; }
                    }
                    if (!sInside && Game.WallContact.HeadInside) { sInside = true; yield return Shot($"{runIndex:00}_05x_inwall"); }
                    if (!s25 && p > 0.25f) { s25 = true; yield return Shot($"{runIndex:00}_05_play25"); }
                    if (!s50 && p > 0.5f)
                    {
                        s50 = true;
                        yield return Shot($"{runIndex:00}_06_play50");
                        if (CommandLine.Has("-pausetest") && runIndex == 1)
                        {
                            Game.Conductor.Pause();
                            yield return new WaitForSeconds(1f);
                            yield return Shot($"{runIndex:00}_06b_paused");
                            Game.Conductor.Resume();
                        }
                    }
                    if (!s75 && p > 0.75f) { s75 = true; yield return Shot($"{runIndex:00}_07_play75"); }
                    if (Time.realtimeSinceStartup - runStart > 600f) { LogNote("Run exceeded 10 minutes; aborting"); break; }
                    yield return null;
                }
                recordingFrames = false;
                float duration = Time.realtimeSinceStartup - runStart;

                yield return new WaitForSeconds(0.6f);
                yield return Shot($"{runIndex:00}_08_results");
                var sc = Game.Score;
                runs.Add("{" +
                    $"\"song\":\"{Esc(song.id)}\",\"title\":\"{Esc(song.title)}\",\"started\":true,\"seconds\":{F(duration)}," +
                    $"\"score\":{sc.Score},\"maxPossible\":{sc.MaxPossible},\"percent\":{F(sc.Percent * 100f)},\"rank\":\"{sc.Rank}\"," +
                    $"\"notes\":{sc.TotalColorNotes},\"hits\":{sc.Hits},\"misses\":{sc.Misses},\"badCuts\":{sc.BadCuts},\"bombHits\":{sc.BombHits},\"maxCombo\":{sc.MaxCombo}," +
                    $"\"hitRatio\":{F(sc.HitRatio * 100f)},\"difficulty\":\"{Cfg.Difficulty.id}\",\"avgCut\":{F(sc.AvgCut)},\"timingMeanMs\":{F(Mean(timingErrors))},\"timingAbsMeanMs\":{F(AbsMean(timingErrors))},\"timingStdMs\":{F(Std(timingErrors))}," +
                    $"\"walls\":{(flow.CurrentMap != null ? flow.CurrentMap.obstacles.Count : 0)},\"wallsLimited\":{(flow.CurrentMap != null ? flow.CurrentMap.LimitedWalls : 0)},\"notesInsideWalls\":{(flow.CurrentMap != null ? flow.CurrentMap.NotesInsideWalls : 0)}," +
                    $"\"wallThreats\":{sc.WallsTotal},\"wallsDodged\":{sc.WallsDodged},\"wallHits\":{sc.WallHits},\"wallSeconds\":{F(Game.WallContact.WallSeconds)},\"wallOverflows\":{Game.Walls.Overflows},\"space\":\"{Esc(flow.LastSpace.ToString())}\"," +
                    $"\"debrisSlices\":{Game.Juice.SlicesDone},\"poolOverflows\":{Game.Spawner.Overflows},\"clock\":\"{(Game.Conductor.UsingFallbackClock ? "realtime" : "dsp")}\"" +
                    "}");
                LogNote($"Run '{song.id}' done: {sc.Score} ({sc.Percent * 100f:0.0}% {sc.Rank}) hits {sc.Hits}/{sc.TotalColorNotes} misses {sc.Misses} bad {sc.BadCuts} bombs {sc.BombHits} walls hit {sc.WallHits} dodged {sc.WallsDodged}/{sc.WallsTotal}");

                yield return new WaitForSeconds(1f);
                yield return Shot($"{runIndex:00}_09_board");
                flow.ResultsNext();
                yield return new WaitForSeconds(0.5f);
                if (flow.State == BoothState.EmailEntry)
                {
                    string mail = CommandLine.Get("-email");
                    if (mail != null)
                    {
                        flow.TypeText(mail);
                        if (!CommandLine.Has("-noconsent")) flow.SetConsent(true);
                        yield return Shot($"{runIndex:00}_10_email");
                        if (!flow.SubmitEmail()) { LogNote("Email rejected"); flow.SkipEmail(); }
                    }
                    else { yield return Shot($"{runIndex:00}_10_email"); flow.SkipEmail(); }
                }
            }

            if (CommandLine.Has("-operator"))
            {
                Game.Menu.Open();
                yield return new WaitForSeconds(0.5f);
                yield return Shot("90_operator");
                foreach (var b in new[] { "MORE", "LEADS & BOARD" })
                {
                    PressButton(b);
                    yield return new WaitForSeconds(0.3f);
                    yield return Shot("90_operator_" + b.Split(' ')[0].ToLowerInvariant());
                }
                LogNote("CSV exported: " + Game.Board.ExportCsv());
                for (int i = 1; i < Game.Brand.Packs.Count; i++)
                {
                    Game.Brand.Cycle(1);
                    Game.Menu.Close();
                    if (flow.State != BoothState.Attract) flow.Go(BoothState.Attract);
                    yield return new WaitForSeconds(4f);
                    yield return Shot("91_attract_" + Game.Brand.Active.brandId);
                    Game.Menu.Open();
                    yield return null;
                }
                Game.Brand.Cycle(1);
                Game.Menu.Close();
            }

            WriteReport();
            yield return new WaitForSeconds(0.5f);
            Application.Quit(logErrors.Count > 0 ? 2 : 0);
        }

        static void PressButton(string label)
        {
            foreach (var b in FindObjectsByType<UIButton>(FindObjectsInactive.Exclude))
                if (b.Label && b.Label.text.StartsWith(label)) { b.Click(); return; }
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(outDir, name + ".png");
            try
            {
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Destroy(tex);
                screenshots.Add(path);
            }
            catch (Exception ex) { LogNote("Screenshot failed: " + ex.Message); }
            skipFrames = 2; // the next frame's delta contains the PNG encode + disk write
        }

        // ------------------------------------------------------------------ logging hooks

        public void LogState(BoothState from, BoothState to) => Event("state", $"\"from\":\"{from}\",\"to\":\"{to}\"");

        public void LogCut(Note n, CutInfo c)
        {
            if (Game.Flow == null || Game.Flow.State != BoothState.Playing) return;
            cuts++;
            if (c.Good) { good++; timingErrors.Add(c.timingErrorMs); } else bad++;
            Event("cut", $"\"beat\":{F(n.Data.beat)},\"kind\":\"{n.Kind}\",\"dir\":{n.Data.dir},\"saber\":{c.saber.Hand},\"verdict\":\"{c.verdict}\"," +
                         $"\"speed\":{F(c.speed)},\"dirErr\":{F(c.dirError)},\"timingMs\":{F(c.timingErrorMs)},\"pre\":{c.preSwingPts},\"acc\":{F(c.accuracyPts)}");
        }

        public void LogMiss(Note n)
        {
            if (Game.Flow == null || Game.Flow.State != BoothState.Playing) return;
            misses++;
            Event("miss", $"\"beat\":{F(n.Data.beat)},\"kind\":\"{n.Kind}\",\"x\":{n.Data.x},\"y\":{n.Data.y},\"dir\":{n.Data.dir}");
        }

        public void LogBomb(Note n, Saber s)
        {
            if (Game.Flow == null || Game.Flow.State != BoothState.Playing) return;
            bombs++;
            Event("bomb", $"\"beat\":{F(n.Data.beat)},\"saber\":{s.Hand}");
        }

        public void LogWall(Wall w, bool entered)
        {
            if (Game.Flow == null || Game.Flow.State != BoothState.Playing) return;
            Event("wall", $"\"beat\":{F(w.Data.beat)},\"x\":{w.Data.x},\"w\":{w.Data.w},\"y\":{w.Data.y},\"crouch\":{(w.Data.IsCrouch ? "true" : "false")},\"threat\":{(ScoreManager.IsThreat(w.Data) ? "true" : "false")},\"entered\":{(entered ? "true" : "false")}");
        }

        public void LogResult(ScoreEntry e) => Event("result", $"\"name\":\"{Esc(e.name)}\",\"score\":{e.score},\"rank\":\"{e.rank}\",\"accuracy\":{F(e.accuracy)}");

        public void LogNote(string msg)
        {
            Debug.Log("[Playtest] " + msg);
            Event("note", $"\"msg\":\"{Esc(msg)}\"");
        }

        void Event(string type, string body)
        {
            if (events.Length > 0) events.Append(",\n");
            events.Append($"  {{\"t\":{F(Time.realtimeSinceStartup)},\"type\":\"{type}\",{body}}}");
        }

        void WriteReport()
        {
            var sorted = new List<float>(frameMs);
            sorted.Sort();
            float avg = Mean(frameMs);
            float p99 = sorted.Count > 0 ? sorted[Mathf.Min(sorted.Count - 1, (int)(sorted.Count * 0.99f))] : 0f;
            float worst = sorted.Count > 0 ? sorted[sorted.Count - 1] : 0f;
            int over = 0, over20 = 0; foreach (var f in frameMs) { if (f > 1000f / 60f) over++; if (f > 20f) over20++; }
            long memEnd = GC.GetTotalMemory(false);

            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append($" \"unity\":\"{Application.unityVersion}\",\"platform\":\"{Application.platform}\",\"mode\":\"{Game.Rig.Mode}\",\n");
            sb.Append($" \"frames\":{{\"count\":{frameMs.Count},\"avgMs\":{F(avg)},\"p99Ms\":{F(p99)},\"worstMs\":{F(worst)},\"over16ms\":{over},\"over20ms\":{over20},\"screenshotFramesExcluded\":{screenshotFrames}}},\n");
            sb.Append($" \"managedMemKB\":{{\"start\":{memStart / 1024},\"end\":{memEnd / 1024}}},\n");
            sb.Append(" \"runs\":[" + string.Join(",", runs) + "],\n");
            sb.Append(" \"errors\":[" + string.Join(",", logErrors.ConvertAll(e => "\"" + Esc(e) + "\"")) + "],\n");
            sb.Append(" \"warnings\":[" + string.Join(",", logWarnings.ConvertAll(e => "\"" + Esc(e) + "\"")) + "],\n");
            sb.Append(" \"screenshots\":[" + string.Join(",", screenshots.ConvertAll(e => "\"" + Esc(e) + "\"")) + "],\n");
            sb.Append(" \"events\":[\n").Append(events).Append("\n ]\n}\n");
            File.WriteAllText(Path.Combine(outDir, "playtest_report.json"), sb.ToString());
            Debug.Log("[Playtest] Report written to " + outDir);
        }

        static string F(float f) => float.IsNaN(f) || float.IsInfinity(f) ? "0" : f.ToString("0.###", CultureInfo.InvariantCulture);
        static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");
        static float Mean(List<float> l) { if (l.Count == 0) return 0; float s = 0; foreach (var v in l) s += v; return s / l.Count; }
        static float AbsMean(List<float> l) { if (l.Count == 0) return 0; float s = 0; foreach (var v in l) s += Mathf.Abs(v); return s / l.Count; }
        static float Std(List<float> l) { if (l.Count < 2) return 0; float m = Mean(l), s = 0; foreach (var v in l) s += (v - m) * (v - m); return Mathf.Sqrt(s / (l.Count - 1)); }
    }
}
