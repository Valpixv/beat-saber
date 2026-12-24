namespace BoothSaber
{
    /// <summary>How the game is played: Quest headset, webcam in front of a TV, or mouse (development).</summary>
    public enum BoothMode { Desktop, Quest, Motion }

    /// <summary>Service locator for the single game instance built by GameBootstrap.</summary>
    public static class Game
    {
        public static BoothMode Mode = BoothMode.Desktop;
        public static SongConductor Conductor;
        public static NoteSpawner Spawner;
        public static WallSpawner Walls;
        public static WallCollision WallContact;
        public static CutDetector Cutter;
        public static ScoreManager Score;
        public static ImpactFx Impact;
        public static JuiceManager Juice;
        public static ArenaEnvironment Arena;
        public static BrandManager Brand;
        public static LeaderboardService Board;
        public static BoothFlow Flow;
        public static OperatorMenu Menu;
        public static SongLibrary Library;
        public static AudioBank Sfx;
        public static RigBuilder Rig;
        public static SaberControl SaberControl;
        public static UIPointer Pointer;
        public static HUD Hud;
        public static PlaytestHarness Harness;
        public static readonly Saber[] Sabers = new Saber[2];
    }
}
