using System;

namespace BoothSaber
{
    /// <summary>Player command-line flags (used by the playtest harness and booth laptops).</summary>
    public static class CommandLine
    {
        static string[] args;
        static string[] Args => args ??= Environment.GetCommandLineArgs();

        /// <summary>Editor only: start options for the next play, added to the real ones.</summary>
        public static string[] Extra
        {
            set
            {
                var real = Environment.GetCommandLineArgs();
                args = new string[real.Length + value.Length];
                real.CopyTo(args, 0);
                value.CopyTo(args, real.Length);
            }
        }

        public static bool Has(string flag)
        {
            foreach (var a in Args) if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static string Get(string flag, string fallback = null)
        {
            var a = Args;
            for (int i = 0; i < a.Length - 1; i++)
                if (string.Equals(a[i], flag, StringComparison.OrdinalIgnoreCase)) return a[i + 1];
            return fallback;
        }

        public static float GetFloat(string flag, float fallback)
        {
            var s = Get(flag);
            return s != null && float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : fallback;
        }

        public static int GetInt(string flag, int fallback)
        {
            var s = Get(flag);
            return s != null && int.TryParse(s, out var v) ? v : fallback;
        }
    }
}
