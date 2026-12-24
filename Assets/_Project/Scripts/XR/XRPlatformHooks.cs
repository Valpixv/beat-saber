using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Platform-specific pieces (Meta camera rig + passthrough, Meta Platform leaderboard) live in the
    /// optional BoothSaber.MetaXR assembly, which only compiles when the Meta XR SDK is installed and
    /// registers itself here before the first scene loads. Core gameplay never references Meta types.
    /// </summary>
    public interface IXRPlatform
    {
        string Name { get; }
        /// <summary>Create the camera rig. Return false to fall back to the generic rig.</summary>
        bool CreateRig(out Camera camera, out Transform trackingSpace);
        bool PassthroughAvailable { get; }
        void SetPassthrough(bool on);
        /// <summary>Not in a headset: switch off any headset rig placed in the scene.</summary>
        void PrepareDesktop();
        /// <summary>Display refresh rate in Hz (0 = unknown), for the operator status line.</summary>
        float RefreshRate { get; }
        ILeaderboard CreateOnlineLeaderboard();
    }

    /// <summary>Measures free floor beside the player (Meta: MRUK room scan, then the Guardian boundary).</summary>
    public interface IPlaySpaceProvider
    {
        /// <summary>Free space left/right of the head along <paramref name="rightWorld"/>. False = no data.</summary>
        bool TryMeasure(Vector3 headWorld, Vector3 rightWorld, out WallSpace space);
        /// <summary>One line for the operator menu ("room scan: 2 tables", "no room scan: Guardian only").</summary>
        string Status { get; }
        /// <summary>Draw the room scan (furniture outlines) for the operator.</summary>
        void SetDebugVisible(bool on);
    }

    /// <summary>Designed haptic clips (Meta: Haptics SDK playing Haptics Studio .haptic files).</summary>
    public interface IHapticClips
    {
        /// <summary>
        /// Play a clip on a hand (0 left, 1 right, 2 both): <paramref name="custom"/> (a brand's HapticClip) if set,
        /// else the built-in clip called <paramref name="clip"/>. False = clip/platform unavailable (use HapticSpec).
        /// </summary>
        bool Play(string clip, UnityEngine.Object custom, int hand, float amplitude, bool loop);
        void Stop(string clip, int hand);
        void StopAll();
    }

    /// <summary>
    /// Webcam body tracking for Motion mode (no headset). Positions are in game space: the same metres, lanes and
    /// chest height the headset uses, so sabers, cut detection and walls work unchanged.
    /// </summary>
    public interface IBodyTracker
    {
        bool CameraOk { get; }
        /// <summary>One line for the operator ("camera OK · tracking 30 fps").</summary>
        string Status { get; }
        /// <summary>A player is standing in view and tracked with good confidence.</summary>
        bool PersonPresent { get; }
        /// <summary>Seconds both hands have been held above the head (0 = not raised). Holding it measures the player.</summary>
        float HandsRaised { get; }
        Vector3 Head { get; }
        /// <summary>Saber grip pose for a hand, smoothed and predicted to now.</summary>
        bool TryHand(int hand, out Vector3 position, out Quaternion rotation);
        /// <summary>Speed and direction of the slash this hand is in (m/s across the screen), zero when it hangs still.</summary>
        Vector2 Slash(int hand);
        /// <summary>Where a hand points on the screen (viewport 0..1), for hold-to-select buttons.</summary>
        bool TryCursor(int hand, out Vector2 viewport);
        /// <summary>The game is closing: switch the camera off.</summary>
        void CloseCamera();
        /// <summary>Forget the player's measurements; the next raised-hands hold measures again.</summary>
        void Recalibrate();
        /// <summary>Mirrored camera picture for the corner preview (never saved or sent).</summary>
        Texture Preview { get; }
    }

    public static class XRPlatformHooks
    {
        /// <summary>Set by the Motion assembly (PC builds only); creates the tracker when Motion mode starts.</summary>
        public static System.Func<GameObject, IBodyTracker> BodyTrackerFactory;
        public static IBodyTracker BodyTracker;
        public static IPlaySpaceProvider PlaySpace;
        public static IHapticClips HapticClips;
        /// <summary>Called for every game AudioSource that should be spatialized (Meta: adds MetaXRAudioSource).</summary>
        public static System.Action<AudioSource> SpatializeSource;
        public static IXRPlatform Platform;
        /// <summary>Set by the optional Meta Platform assembly (headset only).</summary>
        public static System.Func<ILeaderboard> OnlineLeaderboardFactory;
    }
}
