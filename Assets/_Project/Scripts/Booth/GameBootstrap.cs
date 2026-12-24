using System.Collections;
using UnityEngine;
using UnityEngine.XR;

namespace BoothSaber
{
    /// <summary>
    /// Builds the whole game from code at startup (one scene, one component), so brands and songs stay pure data
    /// and there's nothing to wire by hand in the editor.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        public static GameBootstrap Instance { get; private set; }

        /// <summary>Safety net: if a scene without the bootstrap is opened, still start the game.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            if (FindAnyObjectByType<GameBootstrap>() == null && !CommandLine.Has("-nobootstrap"))
                new GameObject("BoothSaber").AddComponent<GameBootstrap>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            Application.targetFrameRate = 90;
            // Booth laptops / cast windows lose focus all the time; keep the game (and attract mode) running.
            if (!Application.isMobilePlatform) Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Physics.simulationMode = SimulationMode.FixedUpdate;
            Time.fixedDeltaTime = 1f / 90f;
        }

        /// <summary>PC builds made for a company start in Motion mode; -desktop forces mouse play, -motion forces the webcam.</summary>
        static bool MotionWanted
        {
            get
            {
                if (CommandLine.Has("-desktop")) return false;
#if BOOTH_MOTION
                return true;
#else
                return CommandLine.Has("-motion");
#endif
            }
        }

        IEnumerator Start()
        {
            // XR may come up a few frames after start on device.
            float wait = 0f;
            while (!XRSettings.isDeviceActive && wait < 1.0f && !Application.isEditor && Application.isMobilePlatform)
            {
                wait += Time.unscaledDeltaTime;
                yield return null;
            }
            bool xr = XRSettings.isDeviceActive && !CommandLine.Has("-desktop");
            if (xr)
            {
                if (XRSettings.eyeTextureResolutionScale < 1f) XRSettings.eyeTextureResolutionScale = 1f;
            }

            T Make<T>(string name) where T : Component
            {
                var go = new GameObject(name);
                go.transform.SetParent(transform, false);
                return go.AddComponent<T>();
            }

            Game.Mode = xr ? BoothMode.Quest : MotionWanted ? BoothMode.Motion : BoothMode.Desktop;
            Make<XRInputs>("XRInputs");
            Game.Brand = Make<BrandManager>("Brand");
            Game.Rig = Make<RigBuilder>("Rig");
            Game.Rig.Build(xr);
            if (Game.Mode == BoothMode.Motion)
            {
                XRPlatformHooks.BodyTracker = XRPlatformHooks.BodyTrackerFactory?.Invoke(gameObject);
                if (XRPlatformHooks.BodyTracker == null) Debug.LogError("[Bootstrap] Motion mode has no body tracker in this build.");
            }
            Game.Sfx = Make<AudioBank>("Sfx");
            Game.Impact = Make<ImpactFx>("Impact");
            Game.Juice = Make<JuiceManager>("Juice");
            Game.Arena = Make<ArenaEnvironment>("Arena");
            if (!xr) PostFx.Enable(Game.Rig.Cam);
            Game.Conductor = Make<SongConductor>("Conductor");
            Game.Spawner = Make<NoteSpawner>("Spawner");
            Game.Walls = Make<WallSpawner>("Walls");
            if (!xr) Make<BeatGuide>("BeatGuide");
            Game.WallContact = Make<WallCollision>("WallCollision");
            Game.Cutter = Make<CutDetector>("CutDetector");
            Game.Score = Make<ScoreManager>("Score");
            Game.SaberControl = Make<SaberControl>("SaberControl");
            Game.Pointer = Make<UIPointer>("Pointer");
            Game.Hud = Make<HUD>("HUD");
            Game.Hud.Build();
            Game.Library = Make<SongLibrary>("Songs");
            Game.Board = new LeaderboardService(Application.persistentDataPath);
            if (XRPlatformHooks.OnlineLeaderboardFactory != null && !CommandLine.Has("-offline"))
            {
                try { Game.Board.Online = XRPlatformHooks.OnlineLeaderboardFactory(); }
                catch (System.Exception ex) { Debug.LogWarning("[Bootstrap] Online leaderboard unavailable: " + ex.Message); }
            }

            Game.Brand.ApplySaved();
            string level = CommandLine.Get("-difficulty", Settings.DifficultyId);
            if (string.IsNullOrEmpty(level)) level = Game.Brand.Active.defaultLevel;
            Cfg.Difficulty = DifficultyProfile.ById(level, Game.Mode);
            for (int h = 0; h < 2; h++)
            {
                var s = Game.Brand.BuildSaber(h);
                s.transform.SetParent(Game.Rig.TrackingSpace, false);
                Game.Sabers[h] = s;
                SaberControl.RestPose(s, h);
            }
            Game.Rig.SetPassthrough(Settings.Passthrough);

            yield return Game.Library.Scan();

            if (CommandLine.Has("-playtest"))
                Game.Harness = Make<PlaytestHarness>("PlaytestHarness");
            if (CommandLine.Has("-record")) Make<FrameRecorder>("FrameRecorder");

            Game.Menu = Make<OperatorMenu>("OperatorMenu");
            Game.Flow = Make<BoothFlow>("Flow");
            if (Game.Mode == BoothMode.Motion) Make<MotionPreview>("MotionPreview");
            if (CommandLine.Has("-autoplay")) Game.Flow.BotForPlay = true;
            Game.SaberControl.Skill = CommandLine.Get("-bot", "perfect") == "human" ? BotSkill.Human : BotSkill.Perfect;
            Game.Flow.Init();
            Debug.Log($"[Bootstrap] Ready. Mode={Game.Mode} ({Game.Rig.Mode}) Level={Cfg.Difficulty.id} Songs={Game.Library.Songs.Count} Brand={Game.Brand.Active.brandName}");
            Game.Harness?.Begin();
        }
    }
}
