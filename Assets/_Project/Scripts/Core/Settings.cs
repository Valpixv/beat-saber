using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// What the operator can change at the booth, kept on the device (PlayerPrefs): audio sync, level, view, brand
    /// (multi-brand builds) and the current event board. Everything else is part of the brand. Values are read once and
    /// then served from memory: PlayerPrefs reads allocate strings and go through JNI on Quest.
    /// </summary>
    public static class Settings
    {
        static bool loaded;
        static float offsetMs;
        static string brand, eventId, level;
        static int view; // -1 = the brand's default, 0 = arena, 1 = passthrough

        /// <summary>Switches from older versions that are now automatic or part of the brand.</summary>
        static readonly string[] Retired = { "bs.saberPitch", "bs.assist", "bs.email", "bs.tutorial", "bs.singleSong", "bs.pin", "bs.walls", "bs.dodgeAuto", "bs.showRoom" };

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            if (PlayerPrefs.GetInt("bs.settings", 0) < 3)
            {
                foreach (var k in Retired) PlayerPrefs.DeleteKey(k);
                PlayerPrefs.SetInt("bs.settings", 3);
                PlayerPrefs.Save();
            }
            offsetMs = PlayerPrefs.GetFloat("bs.offsetMs", 0f);
            brand = PlayerPrefs.GetString("bs.brand", "");
            eventId = PlayerPrefs.GetString("bs.event", "main");
            level = PlayerPrefs.GetString("bs.difficulty", "");
            view = PlayerPrefs.GetInt("bs.passthrough", -1);
        }

        /// <summary>Forget the in-memory copy (tests, or after PlayerPrefs were changed elsewhere).</summary>
        public static void Reload() { loaded = false; Load(); }

        static void SetS(string key, ref string field, string v) { Load(); field = v; PlayerPrefs.SetString(key, v); PlayerPrefs.Save(); }

        public static float AudioOffsetMs
        {
            get { Load(); return offsetMs; }
            set { Load(); offsetMs = Mathf.Clamp(Mathf.Round(value), -150f, 150f); PlayerPrefs.SetFloat("bs.offsetMs", offsetMs); PlayerPrefs.Save(); }
        }

        public static string BrandId
        {
            get { Load(); return brand; }
            set => SetS("bs.brand", ref brand, value ?? "");
        }

        /// <summary>Passthrough (true) or Arena; the brand decides until the operator changes it.</summary>
        public static bool Passthrough
        {
            get
            {
                Load();
                if (view >= 0) return view == 1;
                var b = Game.Brand ? Game.Brand.Active : null;
                return b == null || b.defaultView == BoothView.Passthrough;
            }
            set { Load(); view = value ? 1 : 0; PlayerPrefs.SetInt("bs.passthrough", view); PlayerPrefs.Save(); }
        }

        public static string EventId
        {
            get { Load(); return eventId; }
            set => SetS("bs.event", ref eventId, string.IsNullOrEmpty(value) ? "main" : value);
        }

        /// <summary>Level chosen by the operator; empty = the brand's default.</summary>
        public static string DifficultyId
        {
            get { Load(); return level; }
            set => SetS("bs.difficulty", ref level, value ?? "");
        }

        /// <summary>Desktop testing only: the mouse saber switches colour to match the next note (Tab toggles).</summary>
        public static bool DesktopAssist = true;

        public static WallMode ParseWalls(string v, WallMode fallback)
        {
            switch (v)
            {
                case "off": return WallMode.Off;
                case "side": return WallMode.SideOnly;
                case "all": return WallMode.All;
                default: return fallback;
            }
        }

        /// <summary>Walls for this run: the level decides; -walls overrides it in playtests.</summary>
        public static WallMode WallOverride(DifficultyProfile d) => ParseWalls(CommandLine.Get("-walls", null), d.walls);
    }
}
