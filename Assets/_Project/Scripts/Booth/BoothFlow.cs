using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

namespace BoothSaber
{
    public enum BoothState { Boot, Attract, NameEntry, EmailEntry, SongSelect, Tutorial, Countdown, Playing, Results, Calibration }

    /// <summary>
    /// Booth state machine. A visitor is playing after three presses at most:
    /// Attract → Name (made up for them) → Song (skipped with one song) → Practice → Countdown → Play → Results + board
    /// → Email (only if the brand collects them) → Attract.
    /// Also owns inactivity timeouts, headset-removal handling and the audio sync check. The operator's side is OperatorMenu.
    /// </summary>
    public class BoothFlow : MonoBehaviour
    {
        public const float InputIdleTimeout = 45f;
        public const float ResultsIdleTimeout = 15f;
        public const float PausedTimeout = 30f;
        const float SkipHoldSeconds = 1f;

        public BoothState State { get; private set; } = BoothState.Boot;
        public bool OperatorOpen => Game.Menu != null && Game.Menu.IsOpen;
        public bool InRun => State == BoothState.Playing || State == BoothState.Tutorial || State == BoothState.Countdown;
        public float StateTime { get; private set; }
        public string PlayerName => playerName;
        public ScoreEntry LastEntry { get; private set; }
        public Beatmap CurrentMap { get; private set; }
        public SongEntry ChosenSong { get; private set; }
        public bool BotForPlay; // playtests / demo: the bot plays the player's run
        public bool EmailConsent => consent;
        public float IdleSeconds => Time.unscaledTime - lastInputTime;

        static bool Motion => Game.Mode == BoothMode.Motion;
        static IBodyTracker Body => XRPlatformHooks.BodyTracker;

        Transform ui, help;
        string playerName = "";
        string email = "";
        bool consent, editingName;
        TextMeshPro fieldText, msgText, idleText, hintText;
        UIButton consentBox;
        GameObject pausedPanel;
        Beatmap attractMap, generatedCache, practiceMap;
        // Booths replay the same 1-3 songs all day: the last loaded song stays in memory (its clip is destroyed only
        // when another song replaces it), so later visitors don't wait for, or stall on, a fresh decode.
        Beatmap cachedSong;
        float generatedDensity = -1f;
        Coroutine prefetchCo, attractGenCo;
        AudioClip calibrationClip;
        AudioSource attractLoop;
        float pausedFor, bodyLostFor, bodyBackFor, skipHold;
        int songPage;
        bool demoRun, abortedRun, returnToSongSelect, pausedForBody;
        Coroutine countdownCo, calibrationCo;
        readonly List<(Transform row, float delay)> boardRows = new List<(Transform, float)>();
        TextMeshPro attractPrompt;
        float lastInputTime;

        static readonly BoothState[] InputScreens = { BoothState.NameEntry, BoothState.EmailEntry, BoothState.SongSelect };

        // ------------------------------------------------------------------ setup

        public void Init()
        {
            ui = new GameObject("UI").transform;
            ui.SetParent(transform, false);
            attractLoop = gameObject.AddComponent<AudioSource>();
            attractLoop.loop = true;
            attractLoop.playOnAwake = false;
            attractLoop.volume = 0.55f;

            Game.Cutter.NoteCut += OnNoteCut;
            Game.Cutter.BombHit += OnBomb;
            Game.Spawner.NoteMissed += OnMissed;
            Game.Score.MultiplierChanged += m => { if (State == BoothState.Playing) Game.Juice.OnMultiplier(m); };
            Game.Score.ComboMilestone += c => { if (State == BoothState.Playing) Game.Juice.OnComboMilestone(c); };
            Game.Score.ComboBroken += () => { if (State == BoothState.Playing) { Game.Juice.OnComboBreak(); Game.Hud.FlashBreak(); } };
            Game.Conductor.SongFinished += OnSongFinished;
            Game.WallContact.HeadEntered += OnWallEntered;
            Game.WallContact.SaberInWallChanged += (h, inside, p) =>
            {
                Game.Score.SaberBlocked[h] = inside;
                Game.Juice.OnSaberInWall(h, inside, p);
            };
            Game.Walls.WallPassed += w =>
            {
                if (State != BoothState.Playing) return;
                Game.Score.OnWallPassed(w.Data, w.Entered);
                Game.Harness?.LogWall(w, w.Entered);
            };
            Game.Brand.BrandChanged += b => { songPage = 0; if (State == BoothState.Attract && !OperatorOpen) Go(BoothState.Attract); };

            BuildHelp();
            lastInputTime = Time.unscaledTime;
            Go(BoothState.Attract);
        }

        void BuildHelp()
        {
            if (Game.Mode != BoothMode.Desktop || !(Application.isEditor || Debug.isDebugBuild)) return;
            help = new GameObject("DesktopHelp").transform;
            help.SetParent(transform, false);
            UIKit.Text(help, "Mouse = saber (auto colour, Tab toggles; hold right mouse = left saber) · F1 operator · P pause · Esc end run",
                0.05f, new Color(1, 1, 1, 0.6f));
            help.position = new Vector3(0, 0.35f, 2.4f);
        }

        // ------------------------------------------------------------------ gameplay events

        void OnNoteCut(Note n, CutInfo c)
        {
            var b = Game.Brand.Active;
            c.color = n.Kind == NoteKind.Left ? b.leftColor : b.rightColor;
            Game.Juice.OnCut(n, c);
            if (c.Good) Game.Score.OnGoodCut(c); else Game.Score.OnBadCut();
            Game.Harness?.LogCut(n, c);
            Game.Spawner.ResolveCut(n);
        }

        void OnMissed(Note n)
        {
            Game.Score.OnMiss();
            if (State != BoothState.Attract) Game.Juice.OnMiss(n);
            Game.Harness?.LogMiss(n);
        }

        void OnBomb(Note n, Saber s)
        {
            Game.Score.OnBomb();
            Game.Harness?.LogBomb(n, s);
            Game.Juice.OnBomb(n, s);
        }

        void OnWallEntered(Wall w, Vector3 p)
        {
            if (State != BoothState.Playing && State != BoothState.Tutorial) return;
            if (State == BoothState.Playing) Game.Score.OnWall();
            Game.Juice.OnWallEnter(w, p);
            Game.Harness?.LogNote($"Head entered wall at {Game.Conductor.SongTime:0.00}s (x {w.Data.x} w {w.Data.w} y {w.Data.y})");
        }

        void OnSongFinished()
        {
            Game.Score.FlushPending();
            if (State == BoothState.Attract) { PlayAttract(); return; }
            if (State == BoothState.Tutorial) { StopRun(); Go(BoothState.Countdown); return; }
            if (State == BoothState.Playing) Go(BoothState.Results);
        }

        // ------------------------------------------------------------------ runs

        void SetChestFromHead()
        {
            Cfg.ChestY = Game.Rig.IsXR ? Cfg.ChestFromHead(Game.Rig.HeadHeight) : 1.15f; // Motion scales the player's body to this instead
            Cfg.CrouchY = Cfg.CrouchFromHead(Game.Rig.IsXR ? Game.Rig.HeadHeight : RigBuilder.DesktopEye.y);
            Game.Hud.Layout();
        }

        /// <summary>Free floor beside the player, from the platform (MRUK room scan / Guardian), measured after recenter.</summary>
        public WallSpace LastSpace { get; private set; } = WallSpace.Unknown;

        WallSpace MeasureSpace()
        {
            // Playtests can simulate a booth layout: -space <freeLeft>,<freeRight> (metres).
            var arg = CommandLine.Get("-space", null);
            if (arg != null)
            {
                var parts = arg.Split(',');
                if (parts.Length == 2 && float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float l)
                    && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float r))
                    return new WallSpace { freeLeft = l, freeRight = r, source = "command line" };
            }
            if (!Game.Rig.IsXR || XRPlatformHooks.PlaySpace == null) return WallSpace.Unknown;
            var cam = Game.Rig.Cam.transform;
            var right = cam.right;
            right.y = 0f;
            if (right.sqrMagnitude < 1e-4f) return WallSpace.Unknown;
            try
            {
                return XRPlatformHooks.PlaySpace.TryMeasure(cam.position, right.normalized, out var sp) ? sp : WallSpace.Unknown;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[BoothFlow] Play space measure failed: " + ex.Message);
                return WallSpace.Unknown;
            }
        }

        void StartRun(Beatmap map, bool bot, float musicVolume, bool showHud = true)
        {
            // Walls never fly at a headset visitor during attract (they're not playing yet); the TV demo keeps them.
            bool attractInHeadset = State == BoothState.Attract && Game.Rig.IsXR;
            LastSpace = MeasureSpace();
            var play = map.ForPlay(Cfg.Difficulty, LastSpace, attractInHeadset ? WallMode.Off : (WallMode?)null);
            if (play.LimitedWalls > 0 || play.NotesInsideWalls > 0)
                Debug.Log($"[BoothFlow] Walls: {play.obstacles.Count} kept, {play.LimitedWalls} limited ({LastSpace}), {play.NotesInsideWalls} notes inside walls removed");
            CurrentMap = play;
            SetChestFromHead();
            Game.SaberControl.BotActive = bot;
            Game.Score.Begin(play);
            Game.Spawner.Begin(play);
            Game.Walls.Begin(play);
            Game.WallContact.ResetRun(newRun: true);
            Game.Conductor.SetMusicVolume(musicVolume);
            Game.Conductor.Play(play, 1.5);
            Game.Hud.SetTitle(play.title + (string.IsNullOrEmpty(play.artist) ? "" : "  ·  " + play.artist));
            Game.Hud.Show(showHud);
            foreach (var s in Game.Sabers) s.ResetHistory();
        }

        void StopRun()
        {
            Game.Conductor.Stop();
            Game.Spawner.Clear();
            Game.Walls.Clear();
            Game.WallContact.ResetRun();
            Game.Juice.StopWallFx();
            Game.Score.FlushPending();
            Game.Hud.Show(false);
            Game.SaberControl.BotActive = false;
        }

        // ------------------------------------------------------------------ song loading (cached, one load at a time)

        /// <summary>The cached song is replaced: free the old clip (real songs decode to tens of MB on Quest).</summary>
        void ReplaceCachedSong(Beatmap map)
        {
            if (cachedSong != null && cachedSong != map && cachedSong.clip != null && cachedSong.clip != map.clip)
            {
                if (Game.Conductor.Source.clip == cachedSong.clip) { Game.Conductor.Stop(); Game.Conductor.Source.clip = null; }
                Destroy(cachedSong.clip);
            }
            cachedSong = map;
        }

        IEnumerator LoadSong(SongEntry e, System.Action<Beatmap, string> done)
        {
            while (prefetchCo != null) yield return null; // never two decodes at once (and never a race on the cache)
            BeatmapLoader.PickMap(e, Cfg.Difficulty, out string wanted, out _);
            bool sameSong = cachedSong != null && cachedSong.songId == e.id;
            if (sameSong && cachedSong.difficulty == wanted) { done(cachedSong, null); yield break; }
            Beatmap map = null;
            string err = null;
            // Another level of the same song: only the map is read, the decoded audio is reused.
            yield return BeatmapLoader.Load(e, (m, er) => { map = m; err = er; }, sameSong ? cachedSong.clip : null);
            if (map != null) ReplaceCachedSong(map);
            done(map, err);
        }

        /// <summary>Decode the song most visitors will pick while the booth is idle, so their countdown is instant.</summary>
        void PrefetchFeatured()
        {
            var e = FeaturedSong();
            if (e == null || e.generated || prefetchCo != null || (cachedSong != null && cachedSong.songId == e.id)) return;
            prefetchCo = StartCoroutine(PrefetchCo(e));
        }

        IEnumerator PrefetchCo(SongEntry e)
        {
            Beatmap map = null;
            yield return BeatmapLoader.Load(e, (m, er) => map = m);
            if (map != null) ReplaceCachedSong(map);
            prefetchCo = null;
        }

        /// <summary>Songs visitors can pick with the active brand.</summary>
        public List<SongEntry> Songs => Game.Library.ForBrand(Game.Brand.Active, Game.Brand.Packs);

        /// <summary>The first song of the brand's playlist: prefetched, played in attract mode, shown on the attract board.</summary>
        SongEntry FeaturedSong()
        {
            var songs = Songs;
            return songs.Count > 0 ? songs[0] : null;
        }

        /// <summary>Generated songs synthesize their audio on a worker thread (it used to stall the main thread).</summary>
        IEnumerator GeneratedSong(SongEntry e, System.Action<Beatmap> done)
        {
            float density = Cfg.Difficulty.density;
            if (generatedCache == null || !Mathf.Approximately(generatedDensity, density))
            {
                DestroyGenerated();
                Beatmap m = null;
                yield return RandomBeatGenerator.GenerateAsync(e.seed, e.bpm, 60f, density, r => m = r);
                generatedCache = m;
                generatedDensity = density;
            }
            done(generatedCache);
        }

        void DestroyGenerated()
        {
            if (generatedCache == null) return;
            if (generatedCache.clip != null)
            {
                if (Game.Conductor.Source.clip == generatedCache.clip) { Game.Conductor.Stop(); Game.Conductor.Source.clip = null; }
                Destroy(generatedCache.clip);
            }
            generatedCache = null;
        }

        // ------------------------------------------------------------------ state machine

        public void Go(BoothState s)
        {
            if (countdownCo != null) { StopCoroutine(countdownCo); countdownCo = null; }
            if (calibrationCo != null) { StopCoroutine(calibrationCo); calibrationCo = null; Game.Conductor.Source.Stop(); }
            if (attractGenCo != null) { StopCoroutine(attractGenCo); attractGenCo = null; }
            FreeCalibrationClip(); // StopCoroutine skips the coroutine's finally block, so free it here
            var prev = State;
            State = s;
            StateTime = 0f;
            lastInputTime = Time.unscaledTime;
            UIKit.Clear(ui);
            ui.gameObject.SetActive(!OperatorOpen);
            boardRows.Clear();
            fieldText = msgText = idleText = hintText = null;
            consentBox = null;
            attractPrompt = null;
            if (pausedPanel) { Destroy(pausedPanel); pausedPanel = null; }
            pausedFor = bodyLostFor = bodyBackFor = skipHold = 0f;
            pausedForBody = false;
            if (s != BoothState.Attract && attractLoop.isPlaying) attractLoop.Stop();
            Game.Pointer.PointerEnabled = OperatorOpen || PointerWanted;
            if (help) help.gameObject.SetActive(s == BoothState.Playing || s == BoothState.Attract || s == BoothState.Tutorial);
            Game.Harness?.LogState(prev, s);

            switch (s)
            {
                case BoothState.Attract:
                    demoRun = false;
                    abortedRun = false;
                    editingName = false;
                    playerName = ""; email = ""; consent = false;
                    BuildAttract();
                    PrefetchFeatured();
                    break;
                case BoothState.NameEntry: BuildNameEntry(); break;
                case BoothState.EmailEntry: BuildEmailEntry(); break;
                case BoothState.SongSelect: BuildSongSelect(); break;
                case BoothState.Tutorial: BuildTutorial(); break;
                case BoothState.Countdown: countdownCo = StartCoroutine(CountdownCo()); break;
                case BoothState.Playing: break;
                case BoothState.Results: BuildResults(); break;
                case BoothState.Calibration: calibrationCo = StartCoroutine(CalibrationCo()); break;
            }
        }

        bool PointerWanted => State != BoothState.Playing && State != BoothState.Tutorial && State != BoothState.Attract;

        bool AnyInputThisFrame()
        {
            return XRInputs.AnyInput || DesktopInput.MouseDown(0) || DesktopInput.MouseDown(1) || DesktopInput.TypedThisFrame.Length > 0
                   || DesktopInput.KeyDown(DKey.Space) || DesktopInput.KeyDown(DKey.Enter) || DesktopInput.KeyDown(DKey.Backspace)
                   || (Motion && Body != null && Body.PersonPresent && Game.Pointer.OverButton);
        }

        /// <summary>
        /// "Anywhere" continue. A trigger pull aimed at a button belongs to that button, and only one UI action can
        /// happen per frame, so a single pull can't skip two screens.
        /// </summary>
        bool ContinuePressed()
        {
            bool pressed = (XRInputs.AnyTriggerDown && !Game.Pointer.OverButton)
                           || DesktopInput.KeyDown(DKey.Space) || DesktopInput.KeyDown(DKey.Enter)
                           || (DesktopInput.MouseDown(0) && !Game.Pointer.OverButton);
            return pressed && UIKit.ConsumeClick();
        }

        void Update()
        {
            StateTime += Time.deltaTime;
            DesktopInput.Poll();
            if (AnyInputThisFrame()) lastInputTime = Time.unscaledTime;
            if (OperatorOpen) return;

            if (System.Array.IndexOf(InputScreens, State) >= 0) UpdateIdle();

            switch (State)
            {
                case BoothState.Attract:
                    UpdateAttract();
                    break;

                case BoothState.NameEntry:
                    // Typing on a real keyboard (laptop, or the operator in Motion mode) switches to editing the name.
                    if (!editingName && DesktopInput.TypedThisFrame.Trim().Length > 0)
                    {
                        string typed = DesktopInput.TypedThisFrame.Trim().ToUpperInvariant();
                        EditName();
                        TypeText(typed);
                    }
                    else if (!editingName && StateTime > 0.4f && (DesktopInput.KeyDown(DKey.Enter) || DesktopInput.KeyDown(DKey.Space)) && UIKit.ConsumeClick()) SubmitName();
                    break;

                case BoothState.Tutorial:
                    UpdateTutorialHint();
                    if (SkipHeld()) { StopRun(); Go(BoothState.Countdown); break; }
                    UpdatePaused();
                    break;

                case BoothState.Playing:
                    if (DesktopInput.KeyDown(DKey.Escape)) { AbortToAttract("Run ended with Esc (not saved)"); break; }
                    if (DesktopInput.KeyDown(DKey.P)) { if (Game.Conductor.IsPaused) Game.Conductor.Resume(); else Game.Conductor.Pause(); }
                    if (DesktopInput.KeyDown(DKey.Tab)) Settings.DesktopAssist = !Settings.DesktopAssist;
                    UpdatePaused();
                    break;

                case BoothState.Results:
                    AnimateBoard();
                    if (StateTime > 1.8f && ContinuePressed()) ResultsNext();
                    else if (IdleSeconds > ResultsIdleTimeout) Go(BoothState.Attract);
                    break;
            }
        }

        void UpdateAttract()
        {
            bool raising = Motion && Body != null && Body.HandsRaised > 0f;
            if (attractPrompt)
            {
                attractPrompt.color = new Color(1, 1, 1, 0.55f + 0.45f * Mathf.Sin(Time.time * 4f));
                if (Motion) attractPrompt.text = MotionPrompt();
            }
            if (Game.Conductor.IsPaused) Game.Conductor.Resume(0.2); // attract must never stay frozen
            if (StateTime < 0.5f) return;
            if (XRInputs.AnyTriggerDown || DesktopInput.MouseDown(0) || DesktopInput.KeyDown(DKey.Space) || DesktopInput.KeyDown(DKey.Enter)
                || (raising && Body.HandsRaised >= 1.5f)) PressStart();
        }

        static string MotionPrompt()
        {
            if (Body == null || !Body.CameraOk) return "CAMERA NOT READY";
            if (!Body.PersonPresent) return "STEP ONTO THE MARK TO PLAY";
            return Body.HandsRaised > 0f ? "HOLD IT…" : "RAISE BOTH HANDS TO PLAY";
        }

        /// <summary>Practice is skipped by holding a trigger (or both hands up in Motion), so a normal swing never skips it.</summary>
        bool SkipHeld()
        {
            if (XRInputs.PrimaryDown(0) || XRInputs.PrimaryDown(1) || DesktopInput.KeyDown(DKey.Space)) return true;
            bool held = XRInputs.Trigger(0) || XRInputs.Trigger(1);
            skipHold = held && StateTime > 0.5f ? skipHold + Time.unscaledDeltaTime : 0f;
            return skipHold >= SkipHoldSeconds || (Motion && StateTime > 3f && Body != null && Body.HandsRaised >= 1.5f);
        }

        /// <summary>Unattended input screens return to Attract (and forget the half-typed name/email).</summary>
        void UpdateIdle()
        {
            float idle = IdleSeconds;
            if (idle > InputIdleTimeout) { Game.Harness?.LogNote("Idle timeout on " + State); Go(BoothState.Attract); return; }
            if (idle > InputIdleTimeout - 10f)
            {
                if (!idleText)
                {
                    var root = new GameObject("Idle").transform;
                    root.SetParent(ui, false);
                    UIKit.PlaceInFront(root, 1.55f, -0.35f);
                    idleText = UIKit.Text(root, "", 0.06f, new Color(1f, 0.8f, 0.4f));
                }
                idleText.text = "Still there? Returning to start in " + Mathf.CeilToInt(InputIdleTimeout - idle);
            }
            else if (idleText) { Destroy(idleText.transform.parent.gameObject); idleText = null; }
        }

        void UpdatePaused()
        {
            // Motion: nobody in the camera picture for a second pauses the run; it goes on when they are back.
            if (Motion && !BotForPlay && !demoRun && Body != null)
            {
                bool there = Body.PersonPresent;
                bodyLostFor = there ? 0f : bodyLostFor + Time.unscaledDeltaTime;
                bodyBackFor = there ? bodyBackFor + Time.unscaledDeltaTime : 0f;
                if (bodyLostFor > 1f && !Game.Conductor.IsPaused) { Game.Conductor.Pause(); pausedForBody = true; }
                if (pausedForBody && bodyBackFor > 1f) { pausedForBody = false; Game.Conductor.Resume(); }
            }

            bool paused = Game.Conductor.IsPaused;
            if (paused && pausedPanel == null)
            {
                var root = new GameObject("Paused").transform;
                root.SetParent(ui, false);
                UIKit.PlaceInFront(root, 1.6f, 0.3f);
                var p = UIKit.Panel(root, new Vector2(1.3f, 0.5f), Game.Brand.Active.panelColor);
                string how = pausedForBody ? "Step back into view to go on" : Game.Mode == BoothMode.Quest ? "Pull a trigger to go on" : "Press P to go on";
                UIKit.Text(p, "PAUSED\n<size=50%>" + how + "</size>", 0.11f, Color.white);
                pausedPanel = root.gameObject;
            }
            else if (!paused && pausedPanel != null)
            {
                Destroy(pausedPanel);
                pausedPanel = null;
            }
            if (paused)
            {
                pausedFor += Time.unscaledDeltaTime;
                if (XRInputs.AnyTriggerDown) Game.Conductor.Resume();
                else if (pausedFor > PausedTimeout) AbortToAttract("Paused run abandoned after " + PausedTimeout + " s");
            }
            else pausedFor = 0f;
        }

        void AbortToAttract(string why)
        {
            Game.Harness?.LogNote(why);
            abortedRun = true;
            StopRun();
            Go(BoothState.Attract);
        }

        // Headset taken off / system menu: pause a real run; attract keeps looping for the TV.
        void OnApplicationPause(bool paused) => OnFocusLost(paused);
        void OnApplicationFocus(bool focus) { if (Application.isMobilePlatform) OnFocusLost(!focus); }

        void OnFocusLost(bool lost)
        {
            if (lost && (State == BoothState.Playing || State == BoothState.Tutorial)) Game.Conductor.Pause();
            if (!lost && State == BoothState.Attract && Game.Conductor.IsPaused) Game.Conductor.Resume(0.2);
        }

        // ------------------------------------------------------------------ operator menu hooks

        /// <summary>The menu opened: hold the run, and never let one start behind the menu.</summary>
        public void OnMenuOpened()
        {
            if (State == BoothState.Playing || State == BoothState.Tutorial) Game.Conductor.Pause();
            if (State == BoothState.Countdown)
            {
                if (countdownCo != null) { StopCoroutine(countdownCo); countdownCo = null; }
                StopRun();
                returnToSongSelect = true;
            }
            ui.gameObject.SetActive(false); // nothing behind the operator panel can draw over it or take clicks
            Game.Pointer.PointerEnabled = true;
        }

        public void OnMenuClosed()
        {
            ui.gameObject.SetActive(true);
            Game.Pointer.PointerEnabled = PointerWanted;
            lastInputTime = Time.unscaledTime;
            if (returnToSongSelect) { returnToSongSelect = false; AfterName(); return; }
            if (State == BoothState.Attract) { StopRun(); Go(BoothState.Attract); return; } // brand, level or board may have changed
            if ((State == BoothState.Playing || State == BoothState.Tutorial) && Game.Conductor.IsPaused) Game.Conductor.Resume();
        }

        public void EndRun()
        {
            returnToSongSelect = false;
            AbortToAttract("Run ended by the operator (not saved)");
        }

        public void SetLevel(DifficultyProfile d)
        {
            Cfg.Difficulty = d;
            Settings.DifficultyId = d.id;
            practiceMap = null;
            attractMap = null;
            DestroyGenerated(); // regenerated with the new density next time (its clip is freed now, not leaked)
            Game.Harness?.LogNote("Level: " + d.label);
        }

        /// <summary>Recenter on the player and measure the free floor around them. Returns a line for the menu.</summary>
        public string Recenter()
        {
            if (Motion) { Body?.Recalibrate(); return "The next player is measured again when they raise both hands."; }
            Game.Rig.Recenter();
            SetChestFromHead();
            LastSpace = MeasureSpace();
            if (!Game.Rig.IsXR) return "Recenter only does something in the headset.";
            return "Centred. Dodge space " + LastSpace + (string.IsNullOrEmpty(LastSpace.blockedNote) ? "" : " · " + LastSpace.blockedNote);
        }

        public void StartAudioSync() { StopRun(); Go(BoothState.Calibration); }

        /// <summary>Development: the bot plays the featured song; nothing is saved.</summary>
        public void DemoRun()
        {
            StopRun();
            demoRun = true;
            playerName = "DEMO";
            LastEntry = null;
            ChooseSong(FeaturedSong());
        }

        // ------------------------------------------------------------------ public actions (UI + playtest harness)

        public void PressStart()
        {
            if (State != BoothState.Attract) return;
            StopRun();
            email = "";
            consent = false;
            LastEntry = null;
            editingName = false;
            NewAutoName();
            Go(BoothState.NameEntry);
        }

        void NewAutoName()
        {
            var used = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var e in Game.Board.Local.All(Game.Board.BoardId)) used.Add(e.name ?? "");
            playerName = WordFilter.AutoName(used.Contains);
        }

        public void EditName()
        {
            editingName = true;
            playerName = "";
            Go(BoothState.NameEntry);
        }

        public void TypeChar(char c)
        {
            if (State == BoothState.NameEntry)
            {
                if (playerName.Length < WordFilter.MaxName && c != '@') playerName += c;
            }
            else if (State == BoothState.EmailEntry)
            {
                if (email.Length < 60 && c != ' ') email += char.ToLowerInvariant(c);
            }
            RefreshField();
        }

        public void TypeText(string s) { foreach (var c in s) TypeChar(c); }

        public void Backspace()
        {
            if (State == BoothState.NameEntry && playerName.Length > 0) playerName = playerName.Substring(0, playerName.Length - 1);
            if (State == BoothState.EmailEntry && email.Length > 0) email = email.Substring(0, email.Length - 1);
            RefreshField();
        }

        public void QuickName()
        {
            NewAutoName();
            SubmitName();
        }

        public bool SubmitName()
        {
            var clean = WordFilter.Clean(playerName);
            if (clean.Length == 0) { Message("Type a name first"); return false; }
            if (!WordFilter.IsAllowed(clean)) { Message("Please pick another name"); return false; }
            playerName = clean;
            AfterName();
            return true;
        }

        void AfterName()
        {
            var songs = Songs;
            if (songs.Count == 1) ChooseSong(songs[0]); else Go(BoothState.SongSelect);
        }

        public void ChooseSong(SongEntry e)
        {
            ChosenSong = e;
            Go(demoRun ? BoothState.Countdown : BoothState.Tutorial);
        }

        public void SetConsent(bool on)
        {
            consent = on;
            if (consentBox)
            {
                consentBox.SetLabel(on ? "[X]  YES, YOU MAY EMAIL ME" : "[  ]  YES, YOU MAY EMAIL ME");
                consentBox.Selected = on;
                consentBox.Refresh();
            }
        }

        public bool SubmitEmail()
        {
            if (!WordFilter.LooksLikeEmail(email)) { Message("That doesn't look like an email. Fix it or press NO THANKS."); return false; }
            if (!consent) { Message("Tick the box to agree, or press NO THANKS."); return false; }
            if (LastEntry != null) Game.Board.AttachEmail(LastEntry, email, ConsentText());
            Go(BoothState.Attract); // also forgets the address
            return true;
        }

        public void SkipEmail() => Go(BoothState.Attract);

        /// <summary>Emails are asked for after the results, when the visitor has something to win. Motion has no keyboard to type one.</summary>
        bool AsksEmail => Game.Brand.Active.collectEmail && !Motion && LastEntry != null && !LastEntry.emailConsent;

        public void ResultsNext() => Go(AsksEmail ? BoothState.EmailEntry : BoothState.Attract);

        string ConsentText()
        {
            var b = Game.Brand.Active;
            return (b.emailConsentText ?? "").Replace("{brand}", b.brandName);
        }

        // ------------------------------------------------------------------ screens

        static readonly Color Go_ = new Color(0.12f, 0.55f, 0.28f, 0.97f), Quiet = new Color(0.26f, 0.28f, 0.36f, 0.95f);

        Transform Screen(float width, float height, float dist = 1.7f, float up = 0.35f)
        {
            var root = new GameObject("Screen").transform;
            root.SetParent(ui, false);
            UIKit.PlaceInFront(root, dist, up);
            return UIKit.Panel(root, new Vector2(width, height), Game.Brand.Active.panelColor);
        }

        void Message(string s)
        {
            if (msgText) msgText.text = s;
            Game.Harness?.LogNote("UI message: " + s);
        }

        void RefreshField()
        {
            if (!fieldText) return;
            string cursor = (Time.time % 1f) < 0.5f ? "_" : "<color=#0000>_</color>";
            fieldText.text = State == BoothState.EmailEntry ? (email.Length > 0 ? email : "you@example.com") + cursor : playerName + cursor;
            fieldText.color = State == BoothState.EmailEntry && email.Length == 0 ? new Color(1, 1, 1, 0.35f) : Color.white;
        }

        void BuildAttract()
        {
            var b = Game.Brand.Active;
            var root = new GameObject("Attract").transform;
            root.SetParent(ui, false);
            root.position = new Vector3(0, Cfg.ChestY + 1.25f, 3.4f);
            var p = UIKit.Panel(root, new Vector2(2.8f, 1.25f), b.panelColor);
            var t = UIKit.Fit(UIKit.Text(p, b.brandName.ToUpperInvariant(), 0.24f, b.accentColor), 2.6f);
            t.transform.localPosition = new Vector3(0, 0.38f, 0);
            t.fontStyle = FontStyles.Bold;
            UIKit.Fit(UIKit.Text(p, b.tagline, 0.09f, new Color(1, 1, 1, 0.85f)), 2.6f).transform.localPosition = new Vector3(0, 0.17f, 0);
            attractPrompt = UIKit.Text(p, Motion ? MotionPrompt() : Game.Rig.IsXR ? "PULL A TRIGGER TO PLAY" : "CLICK OR PRESS SPACE TO PLAY", 0.13f, Color.white);
            attractPrompt.transform.localPosition = new Vector3(0, -0.03f, 0);

            var featured = FeaturedSong();
            var top = Game.Board.Top(3, featured != null ? featured.id : null);
            var sb = new StringBuilder();
            for (int i = 0; i < top.Count; i++) sb.Append(i + 1).Append(". ").Append(WordFilter.Display(top[i].name)).Append("  ").Append(top[i].score.ToString("N0")).Append(i < top.Count - 1 ? "     " : "");
            UIKit.Fit(UIKit.Text(p, top.Count > 0 ? sb.ToString() : "Be the first on the leaderboard!", 0.085f, new Color(1f, 0.9f, 0.5f)), 2.6f)
                .transform.localPosition = new Vector3(0, -0.28f, 0);
            if (!string.IsNullOrEmpty(b.prizeText))
                UIKit.Fit(UIKit.Text(p, b.prizeText, 0.065f, new Color(1f, 0.95f, 0.75f)), 2.6f).transform.localPosition = new Vector3(0, -0.46f, 0);
            // The company's own block turning above the board: the first thing people see from across the hall.
            for (int h = 0; h < 2; h++)
            {
                var proto = h == 0 ? Game.Brand.LeftProto : Game.Brand.RightProto;
                var show = Instantiate(proto.Visual.gameObject, root, false);
                foreach (var n in new[] { "Arrow", "Dot" }) { var mark = show.transform.Find(n); if (mark) mark.gameObject.SetActive(false); }
                var spin = show.AddComponent<Spinner>();
                spin.offset = h * 180f;
                show.transform.localPosition = new Vector3(h == 0 ? -1.95f : 1.95f, 0f, 0f);
                show.transform.localScale = Vector3.one * 1.7f;
                foreach (var rr in show.GetComponentsInChildren<Renderer>()) BrandColor.Apply(rr, h == 0 ? b.leftColor : b.rightColor, 0.3f);
            }
            PlayAttract();
        }

        /// <summary>The bot shows the brand's own featured song once it is loaded; until then a generated beat.</summary>
        void PlayAttract()
        {
            var b = Game.Brand.Active;
            float music = 0.55f;
            if (b.bgLoop)
            {
                if (attractLoop.clip != b.bgLoop || !attractLoop.isPlaying) { attractLoop.clip = b.bgLoop; attractLoop.Play(); }
                music = 0f;
            }
            var f = FeaturedSong();
            if (cachedSong != null && f != null && cachedSong.songId == f.id) StartRun(cachedSong, true, music, showHud: false);
            else if (attractMap != null) StartRun(attractMap, true, music, showHud: false);
            else if (attractGenCo == null) attractGenCo = StartCoroutine(GenerateAttractThenRun());
        }

        IEnumerator GenerateAttractThenRun()
        {
            Beatmap m = null;
            yield return RandomBeatGenerator.GenerateAsync(7, 120f, 60f, 1f, r => m = r);
            if (attractMap != null && attractMap.clip) Destroy(attractMap.clip);
            attractMap = m;
            attractGenCo = null;
            if (State == BoothState.Attract && !Game.Spawner.Running) PlayAttract();
        }

        void BuildNameEntry()
        {
            var b = Game.Brand.Active;
            if (!editingName)
            {
                // Nobody has to type: a name is ready and PLAY is one press away.
                var q = Screen(1.4f, 0.95f, 1.7f, 0.3f);
                UIKit.Text(q, "YOU ARE", 0.07f, new Color(1, 1, 1, 0.7f)).transform.localPosition = new Vector3(0, 0.36f, 0);
                var n = UIKit.Text(q, playerName, 0.16f, b.accentColor);
                n.fontStyle = FontStyles.Bold;
                n.transform.localPosition = new Vector3(0, 0.21f, 0);
                UIKit.Button(q, "PLAY", new Vector2(0.95f, 0.26f), new Vector3(0, -0.05f, -0.01f), () => SubmitName(), Go_, 0.13f);
                if (Motion) UIKit.Text(q, "Hold a hand over PLAY", 0.05f, new Color(1, 1, 1, 0.6f)).transform.localPosition = new Vector3(0, -0.32f, 0);
                else UIKit.Button(q, "USE MY OWN NAME", new Vector2(0.6f, 0.12f), new Vector3(0, -0.33f, -0.01f), EditName, Quiet, 0.045f);
                return;
            }
            var p = Screen(1.35f, 1.05f, 1.6f, 0.3f);
            UIKit.Text(p, "YOUR NAME", 0.08f, b.accentColor).transform.localPosition = new Vector3(0, 0.44f, 0);
            fieldText = UIKit.Text(p, "_", 0.1f, Color.white);
            fieldText.transform.localPosition = new Vector3(0, 0.31f, 0);
            msgText = UIKit.Text(p, "Up to 12 characters · shown on the leaderboard", 0.035f, new Color(1, 1, 1, 0.6f));
            msgText.transform.localPosition = new Vector3(0, 0.21f, 0);
            VirtualKeyboard.Build(p, new Vector3(0, 0.1f, -0.01f), false, TypeChar, Backspace, () => SubmitName(), "PLAY");
            RefreshField();
            StartCoroutine(BlinkField(BoothState.NameEntry));
        }

        void BuildEmailEntry()
        {
            var b = Game.Brand.Active;
            bool prize = !string.IsNullOrEmpty(b.prizeText);
            var p = Screen(1.4f, 1.36f, 1.6f, 0.3f);
            UIKit.Fit(UIKit.Text(p, prize ? b.prizeText.ToUpperInvariant() : "STAY IN TOUCH? (OPTIONAL)", 0.07f, b.accentColor), 1.3f)
                .transform.localPosition = new Vector3(0, 0.6f, 0);
            UIKit.Wrap(UIKit.Text(p, ConsentText(), 0.034f, new Color(1, 1, 1, 0.85f)), 1.28f).transform.localPosition = new Vector3(0, 0.48f, 0);
            fieldText = UIKit.Text(p, "", 0.07f, Color.white);
            fieldText.transform.localPosition = new Vector3(0, 0.35f, 0);
            consentBox = UIKit.Button(p, "", new Vector2(0.75f, 0.09f), new Vector3(0, 0.25f, -0.01f), () => SetConsent(!consent), new Color(0.2f, 0.25f, 0.35f, 0.95f), 0.042f);
            SetConsent(false);
            msgText = UIKit.Text(p, "", 0.038f, new Color(1f, 0.7f, 0.5f));
            msgText.transform.localPosition = new Vector3(0, 0.17f, 0);
            VirtualKeyboard.Build(p, new Vector3(0, 0.08f, -0.01f), true, TypeChar, Backspace, () => SubmitEmail(), "ENTER", TypeText);
            UIKit.Button(p, "NO THANKS", new Vector2(0.6f, 0.11f), new Vector3(0, -0.58f, -0.01f), SkipEmail, Quiet, 0.05f);
            RefreshField();
            StartCoroutine(BlinkField(BoothState.EmailEntry));
        }

        IEnumerator BlinkField(BoothState s)
        {
            while (State == s && fieldText) { RefreshField(); yield return new WaitForSeconds(0.25f); }
        }

        static string Duration(float seconds)
        {
            float cap = Cfg.Difficulty.maxSongSeconds;
            float s = cap > 0f && seconds > cap + 5f ? cap : seconds;
            return s <= 0f ? "" : $"{(int)s / 60}:{(int)s % 60:00}";
        }

        void BuildSongSelect()
        {
            var b = Game.Brand.Active;
            var songs = Songs;
            const int perPage = 3;
            int pages = Mathf.Max(1, (songs.Count + perPage - 1) / perPage);
            songPage %= pages;
            int first = songPage * perPage, count = Mathf.Min(perPage, songs.Count - first);
            const float w = 0.6f, gap = 0.06f;
            float width = count * w + (count - 1) * gap;
            var p = Screen(Mathf.Max(1.3f, width + 0.2f), 0.95f, 1.8f, 0.3f);
            UIKit.Text(p, "PICK A SONG", 0.09f, b.accentColor).transform.localPosition = new Vector3(0, 0.36f, 0);
            for (int i = 0; i < count; i++)
            {
                var e = songs[first + i];
                var c = i % 2 == 0 ? b.leftColor : b.rightColor;
                var tile = UIKit.Button(p, "", new Vector2(w, 0.5f), new Vector3(-width / 2 + w / 2 + i * (w + gap), 0f, -0.01f), () => ChooseSong(e),
                    new Color(c.r * 0.35f, c.g * 0.35f, c.b * 0.35f, 0.97f));
                var title = UIKit.Wrap(UIKit.Text(tile.transform, e.title, 0.075f, Color.white), w - 0.08f);
                title.fontStyle = FontStyles.Bold;
                title.transform.localPosition = new Vector3(0, 0.05f, -0.008f);
                UIKit.Fit(UIKit.Text(tile.transform, (string.IsNullOrEmpty(e.artist) ? "" : e.artist + " · ") + Duration(e.seconds), 0.045f, new Color(1, 1, 1, 0.75f)), w - 0.08f)
                    .transform.localPosition = new Vector3(0, -0.17f, -0.008f);
            }
            if (pages > 1) UIKit.Button(p, "MORE SONGS", new Vector2(0.45f, 0.11f), new Vector3(0, -0.36f, -0.01f), () => { songPage++; Go(BoothState.SongSelect); }, Quiet, 0.045f);
        }

        // ------------------------------------------------------------------ practice

        Beatmap PracticeMap()
        {
            bool walls = Settings.WallOverride(Cfg.Difficulty) != WallMode.Off;
            if (practiceMap != null && (practiceMap.obstacles.Count > 0) == walls) return practiceMap;
            var m = new Beatmap { songId = "Practice", title = "Practice", artist = "", bpm = 60f, generated = true };
            m.notes.Add(new NoteData { beat = 2.5f, x = 1, y = 1, kind = NoteKind.Left, dir = 1 });
            m.notes.Add(new NoteData { beat = 4.3f, x = 2, y = 1, kind = NoteKind.Right, dir = 1 });
            m.notes.Add(new NoteData { beat = 6.1f, x = 1, y = 0, kind = NoteKind.Left, dir = 0 });
            // With walls on, practise one dodge: a wall on the left two lanes (step right).
            if (walls) m.obstacles.Add(new ObstacleData { beat = 7.9f, durationBeats = 1.5f, x = 0, w = 2, y = 0, h = 5 });
            m.Finish();
            practiceMap = m;
            return m;
        }

        void BuildTutorial()
        {
            Game.Rig.Recenter();
            var b = Game.Brand.Active;
            var root = new GameObject("Tutorial").transform;
            root.SetParent(ui, false);
            root.position = new Vector3(0, Cfg.ChestY + 1.25f, 3.5f);
            var p = UIKit.Panel(root, new Vector2(2.4f, 0.62f), b.panelColor);
            string Tag(Color c, string t) => $"<color=#{ColorUtility.ToHtmlStringRGB(c)}>{t}</color>";
            UIKit.Fit(UIKit.Text(p, Tag(b.leftColor, b.LeftName + " = LEFT HAND") + "     " + Tag(b.rightColor, b.RightName + " = RIGHT HAND"), 0.1f, Color.white), 2.25f)
                .transform.localPosition = new Vector3(0, 0.18f, 0);
            hintText = UIKit.Text(p, "", 0.1f, Color.white);
            hintText.transform.localPosition = new Vector3(0, 0.02f, 0);
            UIKit.Text(p, Motion ? "Both hands up to skip" : Game.Rig.IsXR ? "Hold a trigger to skip" : "Press Space to skip", 0.065f, new Color(1, 1, 1, 0.55f)).transform.localPosition = new Vector3(0, -0.2f, 0);
            StartRun(PracticeMap(), BotForPlay, 0.9f, showHud: false);
        }

        void UpdateTutorialHint()
        {
            if (!hintText) return;
            var b = Game.Brand.Active;
            Note next = null;
            foreach (var n in Game.Spawner.Active) if (!n.Resolved && (next == null || n.HitTime < next.HitTime)) next = n;
            if (next == null && Game.Walls.Active.Count > 0)
            {
                var w = Game.Walls.Active[0];
                bool goRight = (w.Data.Left + w.Data.Right) * 0.5f < 0f;
                hintText.text = w.Data.IsCrouch ? "WALL! DUCK" : "WALL! STEP " + (goRight ? "RIGHT" : "LEFT");
                hintText.color = b.WallTint;
                return;
            }
            if (next == null) { hintText.text = Game.Spawner.Spawned > 0 ? "NICE! GET READY…" : "BLOCKS ARE COMING…"; hintText.color = Color.white; return; }
            bool left = next.Kind == NoteKind.Left;
            string dir = Cfg.DirTolerance >= 180f ? "SWING THROUGH IT" : next.Data.dir == 0 ? "SWING UP" : next.Data.dir == 1 ? "SWING DOWN" : "SWING ALONG THE ARROW";
            hintText.text = (left ? "LEFT HAND: " : "RIGHT HAND: ") + dir;
            hintText.color = left ? b.leftColor : b.rightColor;
        }

        // ------------------------------------------------------------------ countdown + load

        IEnumerator CountdownCo()
        {
            var p = Screen(0.9f, 0.5f, 2.2f, 0.4f);
            var t = UIKit.Text(p, "LOADING…", 0.12f, Color.white);
            Beatmap map = null;
            string err = null;
            if (ChosenSong.generated) yield return GeneratedSong(ChosenSong, m => map = m);
            else yield return LoadSong(ChosenSong, (m, e) => { map = m; err = e; });
            if (map == null)
            {
                t.text = "Sorry, that song can't play right now.\n<size=55%></size>";
                UIKit.SetHeight(t, 0.06f);
                Game.Harness?.LogNote("Song load failed: " + err);
                Debug.LogWarning("[BoothFlow] Song load failed: " + ChosenSong.id + ": " + err);
                Game.Library.Errors.Add(ChosenSong.id + ": failed to load (" + err + ")");
                yield return new WaitForSeconds(3f);
                Go(Songs.Count > 1 ? BoothState.SongSelect : BoothState.Attract);
                yield break;
            }
            Game.Rig.Recenter();
            SetChestFromHead();
            // Numbers slam into the open arena, without a panel.
            UIKit.Clear(ui);
            var root = new GameObject("Count").transform;
            root.SetParent(ui, false);
            UIKit.PlaceInFront(root, 2.8f, 0.35f);
            t = UIKit.Word(root, 0.6f);
            var brand = Game.Brand.Active;
            for (int i = 3; i >= 1; i--)
            {
                t.text = i.ToString();
                var col = i == 2 ? brand.rightColor : brand.leftColor;
                StampIn.Play(t.transform, 0f, 2.6f, () => { Game.Sfx.Tick(false); Game.Sfx.Stamp(0.2f); Game.Impact.Stamp(root.position, col, 0.45f); });
                yield return new WaitForSeconds(0.7f);
            }
            t.text = "GO!";
            t.color = brand.accentColor;
            StampIn.Play(t.transform, 0f, 2.6f, () => { Game.Sfx.Tick(true); Game.Sfx.Stamp(0.8f); Game.Impact.Stamp(root.position, brand.accentColor, 0.9f); });
            Game.Pointer.PointerEnabled = false;
            StartRun(map, BotForPlay || demoRun, 0.9f);
            yield return new WaitForSeconds(0.4f);
            countdownCo = null;
            Go(BoothState.Playing);
        }

        // ------------------------------------------------------------------ results + board

        void BuildResults()
        {
            StopRun();
            var s = Game.Score;
            var b = Game.Brand.Active;
            if (demoRun) Game.Harness?.LogNote("Demo run: score not submitted");
            else if (abortedRun) Game.Harness?.LogNote("Aborted run: score not submitted");
            else if (LastEntry == null)
            {
                LastEntry = Game.Board.Submit(playerName.Length > 0 ? playerName : "PLAYER", null, false, null, s, CurrentMap);
                Game.Harness?.LogResult(LastEntry);
            }
            string rank = s.Rank;
            string praise = rank == "SS" ? "INCREDIBLE" : rank == "S" ? "AWESOME" : rank == "A" ? "GREAT JOB" : rank == "B" ? "NICE ONE" : "GOOD EFFORT";
            int place = LastEntry != null ? Game.Board.RankOf(LastEntry) : 0;
            var p = Screen(2.3f, 1.3f, 2.1f, 0.4f);

            // Left: how it went.
            const float lx = -0.72f;
            // The score counts up, then the rank slams down, then the praise.
            bool best = place == 1 && !demoRun && !abortedRun;
            var pr = UIKit.Fit(UIKit.Text(p, best ? "NEW HIGH SCORE!" : praise + "!", 0.09f, best ? new Color(1f, 0.85f, 0.25f) : b.accentColor), 0.75f);
            pr.transform.localPosition = new Vector3(lx, 0.54f, 0);
            StampIn.Play(pr.transform, 1.5f, 2.2f);
            var r = UIKit.Text(p, rank, 0.36f, HUD.RankColor(rank));
            r.transform.localPosition = new Vector3(lx, 0.3f, 0);
            r.fontStyle = FontStyles.Bold;
            bool top3 = rank == "SS" || rank == "S" || best;
            StampIn.Play(r.transform, 1.15f, 5f, () =>
            {
                Game.Sfx.Stamp(top3 ? 1f : 0.6f);
                if (top3) Game.Sfx.Combo(r.transform.position);
                Game.Impact.Stamp(r.transform.position, HUD.RankColor(rank), top3 ? 0.8f : 0.55f, top3);
            });
            var sc = UIKit.Text(p, "0", 0.13f, Color.white);
            CountUp.Play(sc, s.Score, 0.15f, 0.9f);
            sc.fontStyle = FontStyles.Bold;
            sc.transform.localPosition = new Vector3(lx, 0.04f, 0);
            string wallLine = s.WallsTotal > 0 ? $"\n{s.WallsDodged} of {s.WallsTotal} walls dodged" : "";
            UIKit.Text(p, $"{s.Hits} of {Mathf.Max(1, s.TotalColorNotes)} blocks\nBest combo {s.MaxCombo}{wallLine}", 0.055f, new Color(1, 1, 1, 0.8f), TextAnchor.UpperCenter)
                .transform.localPosition = new Vector3(lx, -0.06f, 0);

            // Right: the board, with this run highlighted.
            var board = new GameObject("Board").transform;
            board.SetParent(p, false);
            board.localPosition = new Vector3(0.4f, 0.02f, 0);
            UIKit.Fit(UIKit.Text(board, b.leaderboardTitle.ToUpperInvariant(), 0.075f, b.accentColor), 1.3f).transform.localPosition = new Vector3(0, 0.52f, 0);
            UIKit.Fit(UIKit.Text(board, (CurrentMap != null ? CurrentMap.title : "") + " · " + Cfg.Difficulty.label, 0.042f, new Color(1, 1, 1, 0.7f)), 1.3f).transform.localPosition = new Vector3(0, 0.44f, 0);
            var top = Game.Board.Top(10, CurrentMap != null ? CurrentMap.songId : null);
            bool inTop = false;
            for (int i = 0; i < top.Count; i++)
            {
                bool me = LastEntry != null && top[i].id == LastEntry.id;
                inTop |= me;
                AddRow(board, i + 1, top[i], 0.35f - i * 0.072f, me, 0.4f + i * 0.07f);
            }
            if (top.Count == 0) UIKit.Text(board, "No scores yet", 0.05f, Color.white);
            if (LastEntry != null && !inTop && place > 0) AddRow(board, place, LastEntry, 0.35f - 10.3f * 0.072f, true, 0.9f);

            bool ask = AsksEmail;
            string next = !ask ? "DONE" : string.IsNullOrEmpty(b.prizeText) ? "NEXT" : "ENTER THE PRIZE DRAW";
            UIKit.Button(p, next, new Vector2(0.72f, 0.14f), new Vector3(lx, -0.5f, -0.01f), ResultsNext, Go_, 0.06f);
        }

        void AddRow(Transform p, int rank, ScoreEntry e, float y, bool me, float delay)
        {
            var row = new GameObject("Row" + rank).transform;
            row.SetParent(p, false);
            row.localPosition = new Vector3(0, y, -0.003f);
            if (me)
            {
                var hl = new GameObject("Highlight");
                hl.transform.SetParent(row, false);
                hl.transform.localScale = new Vector3(1.3f, 0.07f, 1f);
                hl.AddComponent<MeshFilter>().sharedMesh = UIKit.SharedQuad;
                var r = hl.AddComponent<MeshRenderer>();
                r.sharedMaterial = UIKit.ButtonMat;
                var a = Game.Brand.Active.leftColor * 0.5f + Game.Brand.Active.rightColor * 0.5f;
                BrandColor.Apply(r, new Color(a.r * 0.6f, a.g * 0.6f, a.b * 0.6f, 0.9f));
            }
            Color c = Color.white;
            float h = 0.045f;
            var t1 = UIKit.Text(row, "#" + rank, h, c, TextAnchor.MiddleLeft); t1.transform.localPosition = new Vector3(-0.6f, 0, -0.002f);
            var t2 = UIKit.Text(row, WordFilter.Display(e.name) + (me ? "  ◄ YOU" : ""), h, c, TextAnchor.MiddleLeft); t2.transform.localPosition = new Vector3(-0.43f, 0, -0.002f);
            var t3 = UIKit.Text(row, string.IsNullOrEmpty(e.rank) ? "" : e.rank, h, HUD.RankColor(e.rank), TextAnchor.MiddleCenter); t3.transform.localPosition = new Vector3(0.18f, 0, -0.002f);
            var t4 = UIKit.Text(row, e.score.ToString("N0"), h, c, TextAnchor.MiddleRight); t4.transform.localPosition = new Vector3(0.6f, 0, -0.002f);
            if (me) { t1.fontStyle = t2.fontStyle = t4.fontStyle = FontStyles.Bold; }
            row.localScale = new Vector3(0f, 1f, 1f);
            boardRows.Add((row, delay));
        }

        void AnimateBoard()
        {
            foreach (var (row, delay) in boardRows)
            {
                if (!row) continue;
                float k = Mathf.Clamp01((StateTime - delay) / 0.25f);
                float e = 1f - Mathf.Pow(1f - k, 3f);
                row.localScale = new Vector3(e, 1f, 1f);
            }
        }

        // ------------------------------------------------------------------ calibration

        void FreeCalibrationClip()
        {
            if (calibrationClip == null) return;
            var src = Game.Conductor.Source;
            if (src.clip == calibrationClip) { src.Stop(); src.clip = null; }
            Destroy(calibrationClip);
            calibrationClip = null;
        }

        IEnumerator CalibrationCo()
        {
            const int clicks = 16;
            const float bpm = 100f;
            float spb = 60f / bpm;
            var p = Screen(1.25f, 0.75f, 1.8f, 0.35f);
            var t = UIKit.Text(p, "AUDIO CALIBRATION\n<size=50%>Pull the trigger (or press Space) exactly on each click.</size>", 0.07f, Color.white);
            t.transform.localPosition = new Vector3(0, 0.15f, 0);
            var counter = UIKit.Text(p, "", 0.09f, new Color(1f, 0.85f, 0.4f));
            counter.transform.localPosition = new Vector3(0, -0.12f, 0);
            yield return new WaitForSeconds(1.5f);

            const int sr = 48000;
            var data = new float[(int)((clicks * spb + 1f) * sr)];
            for (int i = 0; i < clicks; i++)
            {
                int start = (int)(i * spb * sr);
                for (int k = 0; k < (int)(0.03f * sr) && start + k < data.Length; k++)
                    data[start + k] = Mathf.Sin(2 * Mathf.PI * 1200f * k / sr) * Mathf.Exp(-k / (float)sr * 60f) * 0.9f;
            }
            FreeCalibrationClip();
            calibrationClip = AudioClip.Create("click", data.Length, 1, sr, false);
            calibrationClip.SetData(data, 0);
            var src = Game.Conductor.Source;
            src.Stop();
            src.clip = calibrationClip;
            src.volume = 1f;
            double t0 = AudioSettings.dspTime + 0.5;
            src.PlayScheduled(t0);
            double latency = Game.Conductor.OutputLatency;

            var errors = new List<float>();
            double end = t0 + clicks * spb + 0.5;
            try
            {
                while (AudioSettings.dspTime < end)
                {
                    bool tap = !OperatorOpen && (XRInputs.AnyTriggerDown || DesktopInput.KeyDown(DKey.Space) || DesktopInput.MouseDown(0));
                    double now = AudioSettings.dspTime - latency;
                    int idx = Mathf.Clamp(Mathf.RoundToInt((float)((now - t0) / spb)), 0, clicks - 1);
                    counter.text = Mathf.Clamp(idx + 1, 1, clicks) + " / " + clicks;
                    if (tap)
                    {
                        float err = (float)(now - (t0 + idx * spb));
                        if (Mathf.Abs(err) < 0.25f && idx >= 2) errors.Add(err);
                    }
                    yield return null;
                }
            }
            finally
            {
                FreeCalibrationClip();
            }

            if (errors.Count < 5)
            {
                t.text = "Not enough taps. Try again\n<size=50%>Operator menu, MORE, AUDIO SYNC</size>";
                yield return new WaitForSeconds(3f);
                calibrationCo = null;
                Go(BoothState.Attract);
                yield break;
            }
            errors.Sort();
            int trim = errors.Count / 5;
            float sum = 0; int n = 0;
            for (int i = trim; i < errors.Count - trim; i++) { sum += errors[i]; n++; }
            float avgMs = sum / n * 1000f;
            float suggested = Mathf.Clamp(-avgMs, -150f, 150f);
            UIKit.Clear(p);
            UIKit.Text(p, $"You tapped {avgMs:+0;-0} ms {(avgMs >= 0 ? "late" : "early")} on average.\nSuggested offset: {suggested:+0;-0} ms (current {Settings.AudioOffsetMs:+0;-0})", 0.05f, Color.white)
                .transform.localPosition = new Vector3(0, 0.12f, 0);
            UIKit.Button(p, "APPLY", new Vector2(0.3f, 0.1f), new Vector3(-0.35f, -0.18f, -0.01f), () => { Settings.AudioOffsetMs = suggested; Go(BoothState.Attract); }, new Color(0.15f, 0.5f, 0.25f, 0.95f));
            UIKit.Button(p, "RETRY", new Vector2(0.3f, 0.1f), new Vector3(0f, -0.18f, -0.01f), () => Go(BoothState.Calibration));
            UIKit.Button(p, "CANCEL", new Vector2(0.3f, 0.1f), new Vector3(0.35f, -0.18f, -0.01f), () => Go(BoothState.Attract));
            Game.Pointer.PointerEnabled = true;
            calibrationCo = null;
        }
    }
}
