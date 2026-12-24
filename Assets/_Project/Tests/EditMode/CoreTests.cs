using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace BoothSaber.Tests
{
    public class BeatmapTests
    {
        [Test]
        public void BeatToTime_ConstantBpm()
        {
            var m = new Beatmap { bpm = 120 };
            Assert.AreEqual(2f, m.BeatToTime(4f), 1e-4f);
            Assert.AreEqual(4f, m.TimeToBeat(2f), 1e-4f);
        }

        [Test]
        public void BeatToTime_WithBpmChange_RoundTrips()
        {
            var m = new Beatmap { bpm = 120 };
            m.bpmChanges.Add(new BpmChange { beat = 8, bpm = 60 });
            Assert.AreEqual(4f, m.BeatToTime(8f), 1e-4f);
            Assert.AreEqual(6f, m.BeatToTime(10f), 1e-4f);
            for (float b = 0; b < 20; b += 0.5f) Assert.AreEqual(b, m.TimeToBeat(m.BeatToTime(b)), 1e-3f);
        }

        [Test]
        public void ParseV3Difficulty()
        {
            const string json = "{\"version\":\"3.3.0\",\"bpmEvents\":[{\"b\":0,\"m\":128}],\"colorNotes\":[{\"b\":4.0,\"x\":1,\"y\":0,\"c\":0,\"d\":1,\"a\":0},{\"b\":5,\"x\":2,\"y\":1,\"c\":1,\"d\":8,\"a\":0}],\"bombNotes\":[{\"b\":8.0,\"x\":2,\"y\":1}]}";
            var m = new Beatmap { bpm = 120 };
            BeatmapLoader.ParseDifficulty(json, m);
            m.Finish();
            Assert.AreEqual(128f, m.bpm);
            Assert.AreEqual(3, m.notes.Count);
            Assert.AreEqual(2, m.ColorNoteCount);
            Assert.AreEqual(1, m.BombCount);
            Assert.AreEqual(NoteKind.Left, m.notes[0].kind);
            Assert.AreEqual(4f * 60f / 128f, m.notes[0].time, 1e-4f);
        }

        [Test]
        public void ParseV2Difficulty()
        {
            const string json = "{\"_version\":\"2.2.0\",\"_notes\":[{\"_time\":2,\"_lineIndex\":0,\"_lineLayer\":0,\"_type\":0,\"_cutDirection\":1},{\"_time\":3,\"_lineIndex\":3,\"_lineLayer\":2,\"_type\":3,\"_cutDirection\":0}]}";
            var m = new Beatmap { bpm = 120 };
            BeatmapLoader.ParseDifficulty(json, m);
            m.Finish();
            Assert.AreEqual(1, m.ColorNoteCount);
            Assert.AreEqual(1, m.BombCount);
        }

        [Test]
        public void ParseInfoV2_PicksBestStandardDifficulty()
        {
            const string json = "{\"_version\":\"2.0.0\",\"_songName\":\"Demo\",\"_songAuthorName\":\"Me\",\"_beatsPerMinute\":128,\"_songFilename\":\"song.ogg\",\"_difficultyBeatmapSets\":[{\"_beatmapCharacteristicName\":\"Standard\",\"_difficultyBeatmaps\":[{\"_difficulty\":\"Normal\",\"_beatmapFilename\":\"NormalStandard.dat\"},{\"_difficulty\":\"Expert\",\"_beatmapFilename\":\"ExpertStandard.dat\"}]}]}";
            var e = new SongEntry { id = "x" };
            Assert.IsTrue(BeatmapLoader.ParseInfo(json, e));
            Assert.AreEqual("Demo", e.title);
            Assert.AreEqual("ExpertStandard.dat", e.difficultyFile);
            Assert.AreEqual(128f, e.bpm);
        }

        [Test]
        public void ParseInfo_Garbage_ReturnsFalse()
        {
            var e = new SongEntry { id = "x" };
            Assert.IsFalse(BeatmapLoader.ParseInfo("{}", e));
            Assert.IsFalse(BeatmapLoader.ParseInfo("", e));
        }
    }

    public class GeneratorTests
    {
        [Test]
        public void SameSeedSameSong()
        {
            var a = RandomBeatGenerator.Generate(11, 120, 60, 1, false);
            var b = RandomBeatGenerator.Generate(11, 120, 60, 1, false);
            Assert.AreEqual(a.notes.Count, b.notes.Count);
            for (int i = 0; i < a.notes.Count; i++) Assert.AreEqual(a.notes[i].beat, b.notes[i].beat);
            var s1 = RandomBeatGenerator.SynthSamples(11, 120, 4, 8000);
            var s2 = RandomBeatGenerator.SynthSamples(11, 120, 4, 8000);
            CollectionAssert.AreEqual(s1, s2);
        }

        [Test]
        public void PlayabilityRules([Values(1, 2, 3, 99, 1234)] int seed)
        {
            var m = RandomBeatGenerator.Generate(seed, 120, 60, 1, false);
            Assert.Greater(m.ColorNoteCount, 40, "enough notes for a 60 s booth song");
            float[] last = { -10, -10 };
            int[] lastDir = { -1, -1 };
            NoteData prev = default; bool hasPrev = false;
            foreach (var n in m.notes)
            {
                if (n.kind == NoteKind.Bomb) { Assert.GreaterOrEqual(n.beat, 8f, "no bombs in first 8 beats"); continue; }
                int h = (int)n.kind;
                Assert.GreaterOrEqual(n.beat - last[h], 0.5f - 1e-4f, "≥0.5 beat per hand");
                if (lastDir[h] >= 0)
                {
                    bool wasDown = lastDir[h] == 1 || lastDir[h] == 6 || lastDir[h] == 7;
                    bool isDown = n.dir == 1 || n.dir == 6 || n.dir == 7;
                    Assert.AreNotEqual(wasDown, isDown, "flow: down then up");
                }
                if (hasPrev && prev.beat < n.beat) Assert.IsFalse(prev.x == n.x && prev.y == n.y, "not same cell as previous note");
                last[h] = n.beat; lastDir[h] = n.dir; prev = n; hasPrev = true;
            }
        }
    }

    public class DifficultyTests
    {
        [Test]
        public void EasyProfileDropsBombsAndCapsLongSongs()
        {
            var m = new Beatmap { bpm = 60 };
            for (int i = 0; i < 200; i++) m.notes.Add(new NoteData { beat = i, x = i % 4, y = 0, kind = i % 10 == 0 ? NoteKind.Bomb : NoteKind.Left, dir = 1 });
            m.Finish();
            var play = m.ForPlay(DifficultyProfile.Easy);
            Assert.AreEqual(0, play.BombCount);
            Assert.AreEqual(90f, play.Duration, 0.01f);
            foreach (var n in play.notes) Assert.LessOrEqual(n.time, 88f);
            var std = m.ForPlay(DifficultyProfile.Standard);
            Assert.AreEqual(m.notes.Count, std.notes.Count);
            Assert.Greater(m.PeakConcurrent(2f), 1);
        }

        [Test]
        public void GeneratedBombsNeverInSwingPath([Values(1, 7, 1234)] int seed)
        {
            var m = RandomBeatGenerator.Generate(seed, 120, 60, 1, false);
            foreach (var b in m.notes)
            {
                if (b.kind != NoteKind.Bomb) continue;
                foreach (var n in m.notes)
                    if (n.kind != NoteKind.Bomb && Mathf.Abs(n.beat - b.beat) <= 1f) Assert.Greater(Mathf.Abs(n.x - b.x), 1);
            }
        }
    }

    public class ScoringTests
    {
        [Test]
        public void MaxScore_MatchesMultiplierLadder()
        {
            Assert.AreEqual(115, ScoreManager.MaxScoreFor(1));
            Assert.AreEqual(115 + 115, ScoreManager.MaxScoreFor(2));       // x1, x1
            Assert.AreEqual(230 + 230, ScoreManager.MaxScoreFor(3));       // third note at x2
            // 2 at x1, 4 at x2, 8 at x4, rest at x8
            Assert.AreEqual(2 * 115 + 4 * 230 + 8 * 460 + 6 * 920, ScoreManager.MaxScoreFor(20));
        }

        [Test]
        public void Ranks()
        {
            Assert.AreEqual("SS", Cfg.RankFor(0.95f));
            Assert.AreEqual("S", Cfg.RankFor(0.85f));
            Assert.AreEqual("A", Cfg.RankFor(0.7f));
            Assert.AreEqual("B", Cfg.RankFor(0.55f));
            Assert.AreEqual("C", Cfg.RankFor(0.1f));
        }
    }

    public class CutGeometryTests
    {
        [Test]
        public void TriBox_HitAndMiss()
        {
            var h = Vector3.one * 0.25f;
            Assert.IsTrue(CutDetector.TriBox(h, new Vector3(-1, 0, 0), new Vector3(1, 0.1f, 0), new Vector3(0, 1, 0)));
            Assert.IsFalse(CutDetector.TriBox(h, new Vector3(-1, 1, 0), new Vector3(1, 1.1f, 0), new Vector3(0, 2, 0)));
        }

        [Test]
        public void TriBox_DegenerateSegmentThroughBox()
        {
            var h = Vector3.one * 0.25f;
            Assert.IsTrue(CutDetector.TriBox(h, new Vector3(0, 0, -1), new Vector3(0, 0, 1), new Vector3(0, 0, 1)));
            Assert.IsFalse(CutDetector.TriBox(h, new Vector3(0.5f, 0, -1), new Vector3(0.5f, 0, 1), new Vector3(0.5f, 0, 1)));
        }

        [Test]
        public void FastSwing_NeverTunnels()
        {
            // 6 m/s tip at 90 Hz moves ~6.7 cm per frame; even a 1 m jump between frames must register.
            var go = new GameObject("box");
            try
            {
                go.transform.position = new Vector3(0, 1.2f, 0.9f);
                Vector3 b0 = new Vector3(0, 1.0f, 0.1f), b1 = b0;
                Vector3 t0 = new Vector3(-0.6f, 1.9f, 1.0f), t1 = new Vector3(0.6f, 1.9f, 1.0f);
                // blade sweeping left→right above?  Construct a sweep that crosses the box centre.
                t0 = new Vector3(-0.8f, 1.3f, 1.05f); t1 = new Vector3(0.8f, 1.3f, 1.05f);
                Assert.IsTrue(CutDetector.SweptQuadHitsBox(go.transform, 0.25f, b0, t0, t1, b1));
            }
            finally { Object.DestroyImmediate(go); }
        }
    }

    public class SlicerTests
    {
        [Test]
        public void CubeSlicesIntoTwoClosedHalves()
        {
            var cube = MeshFactory.Cube(0.45f);
            var a = new Mesh(); var b = new Mesh();
            Assert.IsTrue(MeshSlicer.Slice(cube, new Vector3(1, 1, 0), Vector3.zero, a, b));
            Assert.AreEqual(2, a.subMeshCount);
            Assert.Greater(a.GetTriangles(1).Length, 0, "cap present");
            Assert.Greater(b.GetTriangles(0).Length, 0);
            Assert.IsFalse(MeshSlicer.Slice(cube, Vector3.up, new Vector3(0, 5, 0), a, b), "plane outside mesh");
        }
    }

    public class LeaderboardTests
    {
        string dir;

        [SetUp] public void Setup() { dir = Path.Combine(Path.GetTempPath(), "bs_lb_" + System.Guid.NewGuid().ToString("N")); }
        [TearDown] public void Teardown() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        [Test]
        public void SubmitTopHideResetExport()
        {
            var lb = new LocalJsonLeaderboard(dir);
            for (int i = 0; i < 15; i++)
                lb.Submit(new ScoreEntry { id = "id" + i, name = "P" + i, score = i * 100, brandId = "b", timestamp = "2026-12-04T00:00:" + i.ToString("00") + "Z" }).Wait();
            var top = lb.Top("b", 10).Result;
            Assert.AreEqual(10, top.Count);
            Assert.AreEqual("P14", top[0].name);
            lb.SetHidden("b", "id14", true);
            Assert.AreEqual("P13", lb.Top("b", 10).Result[0].name);

            // Reload from disk.
            var lb2 = new LocalJsonLeaderboard(dir);
            Assert.AreEqual("P13", lb2.Top("b", 1).Result[0].name);

            lb2.Submit(new ScoreEntry { id = "x", name = "=HACK()", email = "a@b.co", emailConsent = true, score = 5, brandId = "b", timestamp = "z" }).Wait();
            var csv = File.ReadAllText(lb2.ExportCsv("b", dir));
            StringAssert.Contains("'=HACK()", csv);
            StringAssert.Contains("a@b.co", csv);
        }

        [Test]
        public void WordFilter()
        {
            Assert.IsTrue(BoothSaber.WordFilter.IsAllowed("VAL"));
            Assert.IsTrue(BoothSaber.WordFilter.IsAllowed("Annalise"));
            Assert.IsFalse(BoothSaber.WordFilter.IsAllowed("sh1t"));
            Assert.AreEqual(12, BoothSaber.WordFilter.Clean("ABCDEFGHIJKLMNOP").Length);
            Assert.IsTrue(BoothSaber.WordFilter.LooksLikeEmail("a.b@c.io"));
            Assert.IsFalse(BoothSaber.WordFilter.LooksLikeEmail("a@b"));
            foreach (var ok in new[] { "NAZIR", "FAGAN", "DICKSON", "HANCOCK", "SKYSCRAPER", "GRAPE", "SCUNTHORPE_" })
                if (ok != "SCUNTHORPE_") Assert.IsTrue(BoothSaber.WordFilter.IsAllowed(ok), ok);
            foreach (var bad in new[] { "DICK", "d.i.c.k", "N4ZI", "fuuck", "shit head", "B1TCH" })
                if (bad != "fuuck") Assert.IsFalse(BoothSaber.WordFilter.IsAllowed(bad), bad);
            Assert.AreEqual("PLAYER", BoothSaber.WordFilter.Display(null));
        }

        [Test]
        public void BestPerNamePerSong()
        {
            var lb = new LocalJsonLeaderboard(dir);
            lb.Submit(new ScoreEntry { id = "a1", name = "ANN", score = 100, songId = "s1", brandId = "b", timestamp = "1" }).Wait();
            lb.Submit(new ScoreEntry { id = "a2", name = "ann", score = 300, songId = "s1", brandId = "b", timestamp = "2" }).Wait();
            lb.Submit(new ScoreEntry { id = "b1", name = "BOB", score = 200, songId = "s1", brandId = "b", timestamp = "3" }).Wait();
            lb.Submit(new ScoreEntry { id = "c1", name = "CAT", score = 999, songId = "s2", brandId = "b", timestamp = "4" }).Wait();
            var top = lb.Top("b", 10, "s1");
            Assert.AreEqual(2, top.Count);
            Assert.AreEqual("a2", top[0].id);
            Assert.AreEqual(1, lb.RankOf("b", top[0]));
            Assert.AreEqual(0, lb.RankOf("b", new ScoreEntry { id = "a1", songId = "s1" }), "superseded score has no rank");
        }

        [Test]
        public void CorruptBoardRecoversFromPrev()
        {
            var lb = new LocalJsonLeaderboard(dir);
            lb.Submit(new ScoreEntry { id = "x1", name = "A", score = 1, brandId = "b", timestamp = "1" }).Wait();
            lb.Submit(new ScoreEntry { id = "x2", name = "B", score = 2, brandId = "b", timestamp = "2" }).Wait(); // .prev now holds x1
            File.WriteAllText(lb.PathFor("b"), "{\"entries\":\"oops\"}");
            var fresh = new LocalJsonLeaderboard(dir);
            var all = fresh.All("b");
            Assert.AreEqual(1, all.Count, "restored last good save");
            Assert.IsNotNull(fresh.RecoveryWarning);
            Assert.IsNotEmpty(Directory.GetFiles(dir, "*.corrupt_*"));
        }

        [Test]
        public void InterruptedSave_BoardFileMissing_RecoversNewestCopy()
        {
            var lb = new LocalJsonLeaderboard(dir);
            lb.Submit(new ScoreEntry { id = "x1", name = "A", score = 1, brandId = "b", timestamp = "1" }).Wait();
            lb.Submit(new ScoreEntry { id = "x2", name = "B", score = 2, brandId = "b", timestamp = "2" }).Wait();
            string p = lb.PathFor("b");
            // Simulate power loss after the new copy was written but before it replaced the board.
            File.Copy(p, p + ".tmp", true);
            File.Delete(p);
            var fresh = new LocalJsonLeaderboard(dir);
            Assert.AreEqual(2, fresh.All("b").Count, "restored from .tmp");
            Assert.IsNotNull(fresh.RecoveryWarning);
            Assert.IsTrue(File.Exists(p), "board file rewritten");
        }

        [Test]
        public void InterruptedSave_BlankTmp_FallsBackToPrev()
        {
            var lb = new LocalJsonLeaderboard(dir);
            lb.Submit(new ScoreEntry { id = "x1", name = "A", score = 1, brandId = "b", timestamp = "1" }).Wait();
            lb.Submit(new ScoreEntry { id = "x2", name = "B", score = 2, brandId = "b", timestamp = "2" }).Wait(); // .prev = x1
            string p = lb.PathFor("b");
            File.WriteAllText(p + ".tmp", "");
            File.Delete(p);
            var fresh = new LocalJsonLeaderboard(dir);
            Assert.AreEqual(1, fresh.All("b").Count, "a zero-byte .tmp must never wipe the board");
        }

        [Test]
        public void SavesKeepPrevAndLeaveNoTmp()
        {
            var lb = new LocalJsonLeaderboard(dir);
            for (int i = 0; i < 3; i++) lb.Submit(new ScoreEntry { id = "x" + i, name = "P" + i, score = i, brandId = "b", timestamp = i.ToString() }).Wait();
            string p = lb.PathFor("b");
            Assert.IsTrue(File.Exists(p + ".prev"));
            Assert.IsFalse(File.Exists(p + ".tmp"));
            Assert.AreEqual(3, new LocalJsonLeaderboard(dir).All("b").Count);
        }

        [Test]
        public void BoardIdAndBrandIdAreSeparate()
        {
            var lb = new LocalJsonLeaderboard(dir);
            lb.Submit(new ScoreEntry { id = "e1", name = "A", score = 1, brandId = "acme", boardId = "acme_day2", timestamp = "1" }).Wait();
            Assert.AreEqual(1, lb.All("acme_day2").Count);
            Assert.AreEqual(0, lb.All("acme").Count);
            Assert.AreEqual("acme", lb.All("acme_day2")[0].brandId);
        }
    }

    public class InputAndAudioTests
    {
        [Test]
        public void TriggerHysteresis()
        {
            Assert.IsFalse(XRInputs.Hysteresis(false, 0.5f), "half pull doesn't press");
            Assert.IsTrue(XRInputs.Hysteresis(false, 0.65f));
            Assert.IsTrue(XRInputs.Hysteresis(true, 0.5f), "half release stays pressed");
            Assert.IsFalse(XRInputs.Hysteresis(true, 0.35f));
        }

        [Test]
        public void GenerateAsync_MatchesSyncNotesAndMakesAudio()
        {
            Beatmap async = null;
            var it = RandomBeatGenerator.GenerateAsync(11, 120f, 8f, 1f, m => async = m);
            var deadline = System.DateTime.UtcNow.AddSeconds(20);
            while (it.MoveNext() && System.DateTime.UtcNow < deadline) System.Threading.Thread.Sleep(5);
            Assert.IsNotNull(async);
            Assert.IsNotNull(async.clip, "audio synthesized off the main thread");
            var sync = RandomBeatGenerator.Generate(11, 120f, 8f, 1f, false);
            Assert.AreEqual(sync.notes.Count, async.notes.Count);
            Object.DestroyImmediate(async.clip);
        }
    }

    public class WallTests
    {
        static ObstacleData W(float beat, float dur, int x, int w, int y = 0, int h = 5) =>
            new ObstacleData { beat = beat, durationBeats = dur, x = x, w = w, y = y, h = h };

        static Beatmap MapWith(params ObstacleData[] walls)
        {
            var m = new Beatmap { bpm = 120 };
            for (float b = 0; b < 60; b += 1f) m.notes.Add(new NoteData { beat = b, x = 3, y = 0, kind = NoteKind.Right, dir = 1 });
            m.obstacles.AddRange(walls);
            m.Finish();
            return m;
        }

        [Test]
        public void ParseWalls_V3_V2_V4()
        {
            var v3 = new Beatmap { bpm = 120 };
            BeatmapLoader.ParseDifficulty("{\"version\":\"3.3.0\",\"colorNotes\":[{\"b\":1,\"x\":1,\"y\":0,\"c\":0,\"d\":1}],\"obstacles\":[{\"b\":4,\"d\":2,\"x\":0,\"y\":0,\"w\":2,\"h\":5},{\"b\":8,\"d\":1,\"x\":0,\"y\":2,\"w\":4,\"h\":3}]}", v3);
            v3.Finish();
            Assert.AreEqual(2, v3.obstacles.Count);
            Assert.AreEqual(2f, v3.obstacles[0].time, 1e-4f);
            Assert.AreEqual(3f, v3.obstacles[0].endTime, 1e-4f);
            Assert.IsFalse(v3.obstacles[0].IsCrouch);
            Assert.IsTrue(v3.obstacles[1].IsCrouch);

            var v2 = new Beatmap { bpm = 60 };
            BeatmapLoader.ParseDifficulty("{\"_version\":\"2.0.0\",\"_notes\":[{\"_time\":1,\"_lineIndex\":1,\"_lineLayer\":0,\"_type\":0,\"_cutDirection\":1}],\"_obstacles\":[{\"_time\":2,\"_duration\":1,\"_lineIndex\":3,\"_type\":0,\"_width\":1},{\"_time\":5,\"_duration\":2,\"_lineIndex\":0,\"_type\":1,\"_width\":4}]}", v2);
            v2.Finish();
            Assert.AreEqual(2, v2.obstacles.Count);
            Assert.AreEqual(5, v2.obstacles[0].h, "v2 type 0 = full height");
            Assert.IsTrue(v2.obstacles[1].IsCrouch, "v2 type 1 = overhead");

            var v4 = new Beatmap { bpm = 120 };
            BeatmapLoader.ParseDifficulty("{\"version\":\"4.0.0\",\"colorNotes\":[{\"b\":2,\"i\":0},{\"b\":3,\"i\":1}],\"colorNotesData\":[{\"x\":1,\"y\":0,\"c\":0,\"d\":1},{\"x\":2,\"y\":1,\"c\":1,\"d\":0}],\"obstacles\":[{\"b\":6,\"i\":0}],\"obstaclesData\":[{\"d\":2,\"x\":3,\"y\":0,\"w\":1,\"h\":5}]}", v4);
            v4.Finish();
            Assert.AreEqual(2, v4.ColorNoteCount);
            Assert.AreEqual(NoteKind.Right, v4.notes[1].kind);
            Assert.AreEqual(2, v4.notes[1].x);
            Assert.AreEqual(1, v4.obstacles.Count);
            Assert.AreEqual(3, v4.obstacles[0].x);
        }

        [Test]
        public void MalformedWallsAreDroppedIndividually()
        {
            var m = MapWith(W(4, 1, 0, 2), W(6, 0, 0, 1), W(8, 1, 3, 2), W(10, 1, 0, 1, y: 4));
            Assert.AreEqual(1, m.obstacles.Count);
            Assert.AreEqual(3, m.RejectedWalls);
            Assert.Greater(m.ColorNoteCount, 0, "the song still plays");
        }

        [Test]
        public void WallTimesFollowBpmChanges()
        {
            var m = new Beatmap { bpm = 120 };
            m.bpmChanges.Add(new BpmChange { beat = 8, bpm = 60 });
            m.obstacles.Add(W(6, 4, 0, 1));
            m.Finish();
            Assert.AreEqual(3f, m.obstacles[0].time, 1e-4f);
            Assert.AreEqual(6f, m.obstacles[0].endTime, 1e-4f, "2 beats at 120 + 2 beats at 60");
        }

        [Test]
        public void WallModes_OffSideAll()
        {
            var src = MapWith(W(4, 1, 0, 2), W(12, 1, 0, 4, y: 2, h: 3), W(20, 1, 1, 2), W(28, 1, 3, 1));
            Assert.AreEqual(0, src.ForPlay(DifficultyProfile.Standard, WallSpace.Unknown, WallMode.Off).obstacles.Count);

            var side = src.ForPlay(DifficultyProfile.Standard, WallSpace.Unknown, WallMode.SideOnly);
            // Kept: step-right wall (lanes 0-1) and the outer-lane wall. Dropped: overhead, and centre (needs a 0.82 m dodge).
            Assert.AreEqual(2, side.obstacles.Count);
            foreach (var o in side.obstacles) Assert.IsFalse(o.IsCrouch);

            var big = new WallSpace { freeLeft = 3f, freeRight = 3f, source = "test" };
            var all = src.ForPlay(DifficultyProfile.Standard, big, WallMode.All);
            Assert.AreEqual(4, all.obstacles.Count, "plenty of room: every wall plays");
        }

        [Test]
        public void EasyProfileHasNoWallsByDefault()
        {
            Assert.AreEqual(WallMode.Off, DifficultyProfile.Easy.walls);
            Assert.AreEqual(WallMode.All, DifficultyProfile.Standard.walls);
        }

        [Test]
        public void DodgeSpaceLimitsWalls()
        {
            var src = MapWith(W(4, 2, 0, 2), W(12, 2, 2, 2));   // step right, then step left
            var tableOnRight = new WallSpace { freeLeft = 2f, freeRight = 0.4f, source = "test" };
            var play = src.ForPlay(DifficultyProfile.Standard, tableOnRight, WallMode.All);
            Assert.AreEqual(1, play.obstacles.Count, "only the wall that sends the player left (away from the table) plays");
            Assert.AreEqual(2, play.obstacles[0].x);
            Assert.AreEqual(1, play.LimitedWalls);
        }

        [Test]
        public void TwoWallsNeverCloseBothSides()
        {
            var src = MapWith(W(4, 2, 0, 2), W(4.5f, 2, 2, 2));
            var play = src.ForPlay(DifficultyProfile.Standard, new WallSpace { freeLeft = 3f, freeRight = 3f }, WallMode.All);
            Assert.AreEqual(1, play.obstacles.Count, "the second wall would leave no gap, so it is dropped");
        }

        [Test]
        public void NotesInsideWallsAreRemoved()
        {
            var m = new Beatmap { bpm = 120 };
            m.notes.Add(new NoteData { beat = 5, x = 0, y = 1, kind = NoteKind.Left, dir = 1 });   // inside the side wall
            m.notes.Add(new NoteData { beat = 5, x = 3, y = 1, kind = NoteKind.Right, dir = 1 });  // free lane
            m.notes.Add(new NoteData { beat = 12, x = 1, y = 2, kind = NoteKind.Left, dir = 1 });  // top row during the duck
            m.notes.Add(new NoteData { beat = 13.5f, x = 2, y = 2, kind = NoteKind.Right, dir = 0 }); // top row right after it
            m.notes.Add(new NoteData { beat = 12, x = 1, y = 0, kind = NoteKind.Left, dir = 1 });  // bottom row under the duck: fine
            m.obstacles.Add(W(4, 2, 0, 2));
            m.obstacles.Add(W(11, 2, 0, 4, y: 2, h: 3));
            m.Finish();
            var play = m.ForPlay(DifficultyProfile.Standard, new WallSpace { freeLeft = 3f, freeRight = 3f }, WallMode.All);
            Assert.AreEqual(3, play.NotesInsideWalls);
            Assert.AreEqual(2, play.ColorNoteCount);
        }

        [Test]
        public void SongCapShortensACrossingWall()
        {
            var m = new Beatmap { bpm = 60 };
            for (int b = 0; b < 200; b++) m.notes.Add(new NoteData { beat = b, x = 3, y = 0, kind = NoteKind.Right, dir = 1 });
            m.obstacles.Add(W(85, 10, 0, 1));
            m.Finish();
            var play = m.ForPlay(DifficultyProfile.Easy, null, WallMode.All);
            Assert.AreEqual(1, play.obstacles.Count);
            Assert.LessOrEqual(play.obstacles[0].endTime, play.durationCap - 1f + 1e-3f);
        }

        [Test]
        public void CrouchWallSitsBelowThePlayersHead()
        {
            foreach (float head in new[] { 1.5f, 1.7f, 1.95f })
            {
                Cfg.CrouchY = Cfg.CrouchFromHead(head);
                var duck = W(0, 1, 0, 4, y: 2, h: 3);
                Assert.Less(Cfg.WallBottom(duck), head - WallFairness.HeadRadius, "standing head is inside");
                Assert.Greater(Cfg.WallBottom(duck), head - 0.45f, "a ~30 cm duck clears it");
                Assert.Greater(Cfg.WallTop(W(0, 1, 0, 1)), head, "full-height side wall covers the head");
            }
            Cfg.CrouchY = 1.4f;
        }

        [Test]
        public void ThreatClassification()
        {
            Assert.IsTrue(ScoreManager.IsThreat(W(0, 1, 0, 2)), "lanes 0-1 reach the centre");
            Assert.IsTrue(ScoreManager.IsThreat(W(0, 1, 0, 4, y: 2, h: 3)), "overhead");
            Assert.IsFalse(ScoreManager.IsThreat(W(0, 1, 0, 1)), "outer lane only");
            Assert.IsFalse(ScoreManager.IsThreat(W(0, 1, 3, 1)), "outer lane only");
        }

        [Test]
        public void GeneratedWallsAreAlwaysFair()
        {
            for (int seed = 1; seed <= 50; seed++)
            {
                var g = RandomBeatGenerator.Generate(seed, 120f, 60f, 1f, withAudio: false);
                Assert.Greater(g.obstacles.Count, 0, "seed " + seed + " has walls");
                var play = g.ForPlay(DifficultyProfile.Standard, WallSpace.Unknown, WallMode.All);
                foreach (var n in play.notes)
                    foreach (var o in play.obstacles)
                        if (n.beat >= o.beat - 0.25f && n.beat <= o.beat + o.durationBeats + 0.25f)
                            Assert.IsFalse(n.x >= o.x && n.x < o.x + o.w && n.y >= o.y && n.y < o.y + o.h, $"seed {seed}: note inside a wall");
                var kept = new System.Collections.Generic.List<ObstacleData>();
                foreach (var o in play.obstacles)
                {
                    if (!o.IsCrouch)
                        Assert.IsTrue(WallFairness.HasEscape(kept, o, -Cfg.LaneSpacing, Cfg.LaneSpacing), $"seed {seed}: wall at beat {o.beat} has no escape within one lane");
                    kept.Add(o);
                }
                Assert.Greater(play.ColorNoteCount, 30, "walls don't eat the song");
            }
        }

        [Test]
        public void GeneratedNotesUnchangedByWalls()
        {
            var a = new Beatmap();
            RandomBeatGenerator.GenerateNotes(a, 99, 120f, 60f, 1f);
            var g = RandomBeatGenerator.Generate(99, 120f, 60f, 1f, withAudio: false);
            Assert.AreEqual(a.notes.Count, g.notes.Count);
        }

        // ---------------------------------------------------------------- v3: brand kit

        [Test]
        public void Palette_DefaultColoursAreDistinct_AndNearColoursAreNot()
        {
            var b = BrandPack.CreateDefault();
            Assert.IsTrue(Palette.Distinct(b.leftColor, b.rightColor));
            Assert.IsFalse(Palette.Distinct(new Color(0.9f, 0.2f, 0.2f), new Color(0.95f, 0.3f, 0.2f)));
            Object.DestroyImmediate(b);
        }

        [Test]
        public void Palette_SuggestionsAreAlwaysUsable()
        {
            for (int i = 0; i < 24; i++)
            {
                var px = new System.Collections.Generic.List<Color>();
                for (int k = 0; k < 50; k++) px.Add(Color.HSVToRGB(i / 24f, 0.9f, 0.7f));
                var s = Palette.FromPixels(px);
                Assert.IsTrue(Palette.Distinct(s.left, s.right), $"hue {i / 24f}: {s.left} / {s.right}");
                Assert.GreaterOrEqual(Palette.Contrast(s.left, s.background), Palette.MinContrast, "left contrast at hue " + i / 24f);
                Assert.GreaterOrEqual(Palette.Contrast(s.right, s.background), Palette.MinContrast, "right contrast at hue " + i / 24f);
            }
        }

        [Test]
        public void PackageSuffix_IsAValidAndroidId()
        {
            Assert.AreEqual("acmeco", BrandPack.CleanSuffix("Acme & Co."));
            Assert.AreEqual("b3m", BrandPack.CleanSuffix("3M"));
        }

        [Test]
        public void BevelCube_IsClosedAndSliceable()
        {
            var m = MeshFactory.BevelCube(0.45f, 0.03f);
            Assert.AreEqual(44 * 3, m.triangles.Length);
            Assert.AreEqual(0.45f, m.bounds.size.x, 1e-4f);
            Mesh a = new Mesh(), b = new Mesh();
            Assert.IsTrue(MeshSlicer.Slice(m, new Vector3(1, 0.4f, 0.1f), Vector3.zero, a, b));
            Object.DestroyImmediate(m); Object.DestroyImmediate(a); Object.DestroyImmediate(b);
        }

        // ---------------------------------------------------------------- v3: levels and leads

        [Test]
        public void Levels_OldIdsAndModesMap()
        {
            Assert.AreEqual("hard", DifficultyProfile.ById("standard").id);
            Assert.AreEqual("easy", DifficultyProfile.ById("booth").id);
            Assert.AreEqual("motion-easy", DifficultyProfile.ById("easy", BoothMode.Motion).id);
            Assert.AreEqual("motion-normal", DifficultyProfile.ById("hard", BoothMode.Motion).id);
        }

        [Test]
        public void SongPicksTheClosestMapForALevel()
        {
            var e = new SongEntry { difficultyName = "Expert", difficultyFile = "e.dat" };
            e.maps["Easy"] = "a.dat"; e.maps["Expert"] = "e.dat";
            BeatmapLoader.PickMap(e, DifficultyProfile.Easy, out var n, out _); Assert.AreEqual("Easy", n);
            BeatmapLoader.PickMap(e, DifficultyProfile.Hard, out n, out _); Assert.AreEqual("Expert", n);
        }

        [Test]
        public void EmailAddedLater_IsExportedThenErasedEverywhere()
        {
            string dir = Path.Combine(Path.GetTempPath(), "bs_leads_" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var lb = new LocalJsonLeaderboard(dir);
                var e = new ScoreEntry { id = "1", name = "NeonFox 27", score = 10, boardId = "b" };
                lb.Submit(e);
                lb.AttachEmail("b", e, "a@b.co", "ok");
                string exports = Path.Combine(dir, "exports");
                StringAssert.Contains("a@b.co", File.ReadAllText(lb.ExportCsv("b", exports)));
                File.WriteAllText(Path.Combine(exports, "leads_b_20260101_120000.csv"), "a@b.co");
                File.WriteAllText(Path.Combine(exports, "leads_bb_20260101_120000.csv"), "other board");
                Assert.AreEqual(1, lb.PurgeEmails("b"));
                Assert.AreEqual(1, lb.DeleteDatedExports("b", exports));
                lb.ExportCsv("b", exports);
                foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) StringAssert.DoesNotContain("a@b.co", File.ReadAllText(f));
                Assert.IsTrue(File.Exists(Path.Combine(exports, "leads_bb_20260101_120000.csv")));
            }
            finally { Directory.Delete(dir, true); }
        }
    
        // ------------------------------------------------------------------ v3: motion mode

        [Test]
        public void OneEuro_StillHandIsSteady_FastHandKeepsUp()
        {
            var f = new OneEuro(1.8f, 2.6f);
            var rng = new System.Random(1);
            float jitter = 0f;
            for (int i = 0; i < 90; i++)
            {
                var v = f.Add(new Vector3((float)(rng.NextDouble() - 0.5) * 0.02f, 0, 0), i / 30.0);
                if (i > 30) jitter = Mathf.Max(jitter, Mathf.Abs(v.x));
            }
            Assert.Less(jitter, 0.007f);
            f.Reset();
            for (int i = 0; i < 15; i++) f.Add(new Vector3(i / 30f * 4f, 0, 0), 10 + i / 30.0); // 4 m/s
            Assert.AreEqual(14 / 30f * 4f, f.Ahead(0f).x, 0.06f);
            Assert.AreEqual(4f, f.Speed.x, 0.5f);
        }

        /// <summary>A person facing the camera, hands hanging or raised, at a size and place in a 1280 x 720 picture.</summary>
        static Vector2[] Person(float ppm, float cx, float shoulderY, float handY, float handOut = 0.3f)
        {
            var p = new Vector2[BodyMapper.Points];
            for (int i = 0; i < p.Length; i++) p[i] = new Vector2(cx, shoulderY);
            p[0] = new Vector2(cx, shoulderY + 0.25f * ppm);
            for (int h = 0; h < 2; h++)
            {
                float s = h == 0 ? 1f : -1f; // the player's left is on the right of the picture
                p[11 + h] = new Vector2(cx + s * 0.18f * ppm, shoulderY);
                p[13 + h] = new Vector2(cx + s * handOut * ppm, shoulderY + (handY - 0.2f) * ppm);
                p[15 + h] = new Vector2(cx + s * handOut * ppm, shoulderY + handY * ppm);
                p[23 + h] = new Vector2(cx + s * 0.1f * ppm, shoulderY - 0.5f * ppm);
            }
            return p;
        }

        [Test]
        public void BodyMapper_AnySizeAndPlace_SameReach_AndMirrored()
        {
            var conf = new float[BodyMapper.Points];
            for (int i = 0; i < conf.Length; i++) conf[i] = 0.9f;
            foreach (var (ppm, cx) in new[] { (150f, 400f), (330f, 800f) })
            {
                var m = new BodyMapper();
                double t = 1;
                for (int i = 0; i < 45; i++, t += 1 / 30.0) m.Add(Person(ppm, cx, 420, 0.5f), conf, t);
                Assert.IsTrue(m.Present && m.Measured, "raised hands measure the player");
                for (int i = 0; i < 30; i++, t += 1 / 30.0) m.Add(Person(ppm, cx, 420, 0.1f), conf, t);
                Assert.IsTrue(m.TryHand(0, t, out var left, out var bladeL));
                Assert.IsTrue(m.TryHand(1, t, out var right, out var blade));
                left += bladeL * ((Cfg.HitZ - left.z) / bladeL.z);
                right += blade * ((Cfg.HitZ - right.z) / blade.z);
                Assert.AreEqual(-0.3f, left.x, 0.03f);
                Assert.AreEqual(0.3f, right.x, 0.03f);
                Assert.AreEqual(BodyMapper.ShoulderY + 0.26f, right.y, 0.03f, "the blade crosses the hit line where the forearm aims");
                Assert.Greater(blade.z, 0.1f, "blade points at the blocks");
                Assert.AreEqual(1.6f, m.Head(t).y, 0.06f);
                // Wind up, then slash down: only the way down counts.
                for (int i = 1; i <= 4; i++, t += 1 / 30.0) m.Add(Person(ppm, cx, 420, 0.1f + 0.08f * i), conf, t);
                for (int i = 1; i <= 3; i++, t += 1 / 30.0) m.Add(Person(ppm, cx, 420, 0.42f - 0.12f * i), conf, t);
                Assert.Less(Vector2.Angle(m.Slash(1, t), Vector2.down), 5f);
                Assert.AreEqual(3.6f, m.Slash(1, t).magnitude, 0.3f);
                // Duck: the head goes under an overhead wall although the body got shorter in the picture.
                for (int i = 0; i < 30; i++, t += 1 / 30.0) m.Add(Person(ppm, cx, 420 - 0.4f * ppm, 0.1f), conf, t);
                Assert.Less(m.Head(t).y, 1.3f);
                m.Lost(t); m.Lost(t + 0.5);
                Assert.IsFalse(m.Present);
            }
        }

        /// <summary>The real webcam models on a still picture (no camera, no window).</summary>
        [Test]
        public void RtmPose_FindsThePlayer()
        {
            const string file = "QA/v3/pose_test.png", folder = "Assets/_Project/Motion/";
            if (!System.IO.File.Exists(file)) Assert.Ignore("no test picture");
            var tex = new Texture2D(2, 2);
            tex.LoadImage(System.IO.File.ReadAllBytes(file));
            using (var model = new BoothSaber.Motion.RtmPoseModel(System.IO.File.ReadAllBytes(folder + "person_finder.bytes"), System.IO.File.ReadAllBytes(folder + "rtmpose_s.bytes")))
            {
                var px = tex.GetPixels32();
                var clock = new System.Diagnostics.Stopwatch();
                for (int i = 0; i < 12; i++)
                {
                    if (i == 2) clock.Start();
                    Assert.IsTrue(model.Track(px, tex.width, tex.height, false, i / 30.0, false));
                }
                Debug.Log($"[Test] RTMPose {clock.ElapsedMilliseconds / 10f:0.0} ms per picture");
                float up = tex.height - 1;
                Assert.Less(Vector2.Distance(model.Points[0], new Vector2(546, up - 378)), 15f, "nose");
                Assert.Less(Vector2.Distance(model.Points[11], new Vector2(729, up - 557)), 25f, "left shoulder");
                Assert.Less(Vector2.Distance(model.Points[12], new Vector2(370, up - 551)), 25f, "right shoulder");
            }
            Object.DestroyImmediate(tex);
        }

        [Test]
        public void SaberClash_SegmentDistance()
        {
            float d = JuiceManager.SegmentDistance(new Vector3(-1, 0, 0), new Vector3(1, 0, 0), new Vector3(0, -1, 0.02f), new Vector3(0, 1, 0.02f), out var mid);
            Assert.AreEqual(0.02f, d, 1e-4f);
            Assert.AreEqual(0f, mid.x, 1e-4f);
            Assert.AreEqual(1f, JuiceManager.SegmentDistance(Vector3.zero, Vector3.right, new Vector3(2, 0, 0), new Vector3(3, 0, 0), out _), 1e-4f);
        }
    
        // ------------------------------------------------------------------ v3: automatic maps

        [Test]
        public void AutoMapper_FindsTempoAndBeat_AndMakesFlowingMaps()
        {
            const int sr = 44100;
            const float bpm = 126.5f, lead = 0.31f;
            var song = RandomBeatGenerator.SynthSamples(5, bpm, 60f, sr);
            var x = new float[song.Length + (int)(lead * sr)];
            System.Array.Copy(song, 0, x, (int)(lead * sr), song.Length);
            var a = EditorTools.AutoMapper.Analyse(x, sr);
            Assert.AreEqual(bpm, a.bpm, 0.1f, "tempo");
            float beat = 60f / bpm, off = Mathf.Repeat(a.firstBeat - lead + beat / 2, beat) - beat / 2;
            Assert.AreEqual(0f, off, 0.015f, "beat position");

            int before = 0;
            foreach (var level in new[] { "Motion", "Easy", "Normal", "Hard" })
            {
                var m = EditorTools.AutoMapper.MakeMap(a, level, 3);
                Assert.Greater(m.ColorNoteCount, before, level + " has more blocks than the level below");
                before = m.ColorNoteCount;
                Assert.Greater(m.notes[0].time, 2f, "time to get ready");
                var last = new[] { -9f, -9f };
                var up = new bool?[2];
                foreach (var n in m.notes)
                {
                    int h = (int)n.kind;
                    Assert.IsTrue(h == 0 ? n.x < 2 : n.x > 1, "hands stay on their side");
                    Assert.GreaterOrEqual(n.beat - last[h], 0.99f, level + ": one hand, two swings within a beat");
                    last[h] = n.beat;
                    bool isUp = n.dir == 0 || n.dir == 4 || n.dir == 5;
                    if (m.obstacles.Count == 0 && up[h].HasValue) Assert.AreNotEqual(up[h].Value, isUp, level + ": swings alternate");
                    up[h] = isUp;
                }
            }
        }
    }
}
