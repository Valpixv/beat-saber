using System;
using UnityEngine;

namespace BoothSaber
{
    [Serializable]
    public struct HapticSpec
    {
        [Range(0, 1)] public float amplitude;
        public float seconds;
        public HapticSpec(float a, float s) { amplitude = a; seconds = s; }
    }

    /// <summary>How much of a brand's own art is recoloured to show which hand a block belongs to.</summary>
    public enum LogoTintMode
    {
        /// <summary>Logo and model are drawn in the saber colour (best for one-colour logos).</summary>
        Full = 0,
        /// <summary>Logo and model keep their true colours; the block edges / a glowing frame carry the saber colour.</summary>
        RimGlow = 1,
        /// <summary>Nothing is recoloured. Only sensible when the left and right models are clearly different.</summary>
        None = 2
    }

    public enum EnvironmentPreset { NeonVoid = 0, Stage = 1, PassthroughClean = 2 }
    public enum WallStyle { Glass = 0, NeonFrame = 1, Custom = 2 }
    public enum BoothView { Passthrough = 0, Arena = 1 }

    /// <summary>One track of a brand. The files live in Brands/&lt;Company&gt;/music/&lt;songId&gt;/ (Info.dat + maps + audio).</summary>
    [Serializable]
    public class BrandSong
    {
        public string songId;
        [Tooltip("Where the track comes from and why we may use it, e.g. 'Suno Pro, 2026-12-23, song id ...'")]
        public string licenceNote;
    }

    /// <summary>
    /// Everything that changes per company. Make one with Booth Saber ▸ Brand Wizard.
    /// Empty slots fall back to the built-in primitive stand-ins, so a new brand only needs a name, logo and colours.
    /// </summary>
    [CreateAssetMenu(menuName = "Booth Saber/Brand Pack", fileName = "NewBrand")]
    public class BrandPack : ScriptableObject
    {
        [Header("Identity")]
        public string brandId = "demo";
        [Tooltip("App name on the headset / PC. Empty = '<brand name> Saber'.")]
        public string displayName = "";
        [Tooltip("Package id becomes com.boothsaber.<suffix>. Must be unique per company. Empty = made from the brand id.")]
        public string packageSuffix = "";
        [Tooltip("Square launcher icon, 512 px or more")]
        public Texture2D appIcon;
        public string brandName = "Demo Co";
        [Tooltip("Transparent PNG, 1024 px or more on the long side")]
        public Texture2D logo;
        public LogoTintMode logoTintMode = LogoTintMode.Full;
        [Tooltip("Shown on attract/leaderboard screens")]
        public string tagline = "Slice to the beat!";

        [Header("Colours")]
        public Color leftColor = new Color(0.95f, 0.15f, 0.2f);
        public Color rightColor = new Color(0.15f, 0.45f, 1f);
        public Color accentColor = Color.white;
        public Color bombColor = new Color(0.12f, 0.12f, 0.14f);
        public Color missColor = new Color(0.45f, 0.45f, 0.45f);
        public Color voidColor = new Color(0.02f, 0.02f, 0.05f);
        [Tooltip("Wall colour (alpha ignored). Leave black for a mix of the two saber colours (distinct from both notes).")]
        public Color wallColor = Color.black;
        public Color panelColor = new Color(0.05f, 0.06f, 0.1f, 0.85f);

        [Header("Models (optional: NoteRoot → Visual → mesh; the Brand Wizard makes these from any model)")]
        public GameObject leftNotePrefab;
        public GameObject rightNotePrefab;
        public GameObject bombPrefab;
        public GameObject saberPrefab;
        public Material sliceMaterial;

        [Header("Hits")]
        [Tooltip("How hard every cut hits: flash, glass, sparks and camera kick. 0 = off, 1 = as designed, 1.5 = maximum")]
        [Range(0f, 1.5f)] public float impactStrength = 1f;

        [Header("VFX (optional particle prefabs, played on top)")]
        public ParticleSystem hitVfx;
        public ParticleSystem missVfx;
        public ParticleSystem comboVfx;

        [Header("Audio (optional; procedural defaults otherwise)")]
        public AudioClip[] hitSounds;
        public AudioClip missSound;
        public AudioClip bombSound;
        public AudioClip comboSound;
        public AudioClip bgLoop;
        public AudioClip wallHitSound;

        [Header("Haptics (Meta Haptics SDK plays these Haptics Studio clips on Quest; HapticSpec is the fallback)")]
        public HapticSpec hapticHit = new HapticSpec(0.55f, 0.05f);
        public HapticSpec hapticPerfect = new HapticSpec(1f, 0.06f);
        public HapticSpec hapticBomb = new HapticSpec(1f, 0.35f);
        public UnityEngine.Object hapticHitClip;
        public UnityEngine.Object hapticBombClip;
        [Tooltip("Meta HapticClip (.haptic) for walking into a wall. Empty = the built-in Meta 'punch' clip.")]
        public UnityEngine.Object hapticWallClip;
        [Tooltip("Meta HapticClip (.haptic) looped while a saber is inside a wall. Empty = the built-in Meta 'sword_scrape' clip.")]
        public UnityEngine.Object hapticSaberWallClip;
        public HapticSpec hapticWall = new HapticSpec(0.5f, 0.15f);

        /// <summary>The wall colour to use: wallColor, else a brightened mix of the saber colours.</summary>
        public Color WallTint
        {
            get
            {
                if (wallColor.r + wallColor.g + wallColor.b > 0.01f) return wallColor;
                var m = Color.Lerp(leftColor, rightColor, 0.5f);
                float max = Mathf.Max(m.r, Mathf.Max(m.g, m.b), 0.01f);
                return new Color(m.r / max, m.g / max, m.b / max, 1f);
            }
        }

        [Header("Environment")]
        public EnvironmentPreset environment = EnvironmentPreset.NeonVoid;
        [Tooltip("Optional: replaces the preset")]
        public GameObject environmentPrefab;
        public WallStyle wallStyle = WallStyle.Glass;
        [Tooltip("Only for WallStyle Custom")]
        public Material wallMaterial;
        [Tooltip("Faint logo watermark on walls")]
        public bool wallLogo = true;
        [Tooltip("Extra props added on top of the environment")]
        public GameObject[] environmentProps;

        [Header("Music (1-3 songs; empty = every song in this brand's music folder, else the default track)")]
        public BrandSong[] playlist = new BrandSong[0];

        [Header("Booth defaults")]
        [Tooltip("easy, normal or hard")]
        public string defaultLevel = "easy";
        public BoothView defaultView = BoothView.Passthrough;
        [Tooltip("Optional: digits asked for before the operator menu opens")]
        public string operatorPin = "";
        [Tooltip("Blade angle relative to the controller, degrees")]
        [Range(-60, 90)] public float saberAngle = 45f;
        [Tooltip("Optional: only when the company supplies a font it has a licence for")]
        public Font font;

        [Header("Leaderboard / leads")]
        public string leaderboardTitle = "Top Scores";
        public string prizeText = "";
        public bool collectEmail = true;
        [TextArea] public string emailConsentText = "Optional: leave your email and {brand} may contact you about this event. It is used only for this event and deleted afterwards.";

        /// <summary>Spoken colour names; "LIGHT ..." / "DARK ..." when both sabers would get the same word.</summary>
        public string LeftName => ColourName(leftColor, rightColor);
        public string RightName => ColourName(rightColor, leftColor);

        static string ColourName(Color c, Color other)
        {
            string n = Palette.NameOf(c);
            return n != Palette.NameOf(other) ? n : (Palette.Luminance(c) >= Palette.Luminance(other) ? "LIGHT " : "DARK ") + n;
        }

        public string DisplayName => !string.IsNullOrWhiteSpace(displayName) ? displayName.Trim() : brandName.Trim() + " Saber";
        public string PackageSuffix => CleanSuffix(string.IsNullOrWhiteSpace(packageSuffix) ? brandId : packageSuffix);
        public string PackageId => "com.boothsaber." + PackageSuffix;

        /// <summary>Lower-case letters and digits only, starting with a letter (Android package rules).</summary>
        public static string CleanSuffix(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in (s ?? "").ToLowerInvariant())
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
            if (sb.Length > 0 && char.IsDigit(sb[0])) sb.Insert(0, 'b');
            return sb.ToString();
        }

        public static BrandPack CreateDefault()
        {
            var b = CreateInstance<BrandPack>();
            b.name = "DefaultBrand";
            return b;
        }
    }
}
