using System.Collections.Generic;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Colour checks and logo-based palette suggestions. The two saber colours decide which hand cuts what, so they
    /// must stay apart for everyone, including the ~8% of men with red-green colour blindness.
    /// </summary>
    public static class Palette
    {
        public const float MinDistance = 40f;        // CIE Lab distance with normal vision
        public const float MinDistanceCvd = 20f;     // ... and under simulated protanopia / deuteranopia
        public const float MinContrast = 3f;

        public struct Suggestion { public Color left, right, accent, background, panel; }

        // ---------------------------------------------------------------- measures

        public static float Luminance(Color c)
        {
            var l = c.linear;
            return 0.2126f * l.r + 0.7152f * l.g + 0.0722f * l.b;
        }

        /// <summary>WCAG contrast ratio, 1..21.</summary>
        public static float Contrast(Color a, Color b)
        {
            float x = Luminance(a), y = Luminance(b);
            return (Mathf.Max(x, y) + 0.05f) / (Mathf.Min(x, y) + 0.05f);
        }

        public static Vector3 Lab(Color c) => LabLinear(c.linear);

        static Vector3 LabLinear(Color l)
        {
            float x = (0.4124f * l.r + 0.3576f * l.g + 0.1805f * l.b) / 0.9505f;
            float y = 0.2126f * l.r + 0.7152f * l.g + 0.0722f * l.b;
            float z = (0.0193f * l.r + 0.1192f * l.g + 0.9505f * l.b) / 1.089f;
            float F(float t) => t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f;
            float fx = F(x), fy = F(y), fz = F(z);
            return new Vector3(116f * fy - 16f, 500f * (fx - fy), 200f * (fy - fz));
        }

        public static float Distance(Color a, Color b) => Vector3.Distance(Lab(a), Lab(b));

        /// <summary>Smallest distance between two colours as seen with protanopia and deuteranopia (Vienot 1999).</summary>
        public static float DistanceCvd(Color a, Color b)
        {
            return Mathf.Min(Vector3.Distance(LabLinear(Protan(a.linear)), LabLinear(Protan(b.linear))),
                             Vector3.Distance(LabLinear(Deutan(a.linear)), LabLinear(Deutan(b.linear))));
        }

        static Color Protan(Color l)
        {
            float rg = 0.11238f * l.r + 0.88762f * l.g;
            return new Color(rg, rg, Mathf.Max(0, 0.00401f * l.r - 0.00401f * l.g + l.b));
        }

        static Color Deutan(Color l)
        {
            float rg = 0.29275f * l.r + 0.70725f * l.g;
            return new Color(rg, rg, Mathf.Max(0, -0.02234f * l.r + 0.02234f * l.g + l.b));
        }

        public static bool Distinct(Color a, Color b) => Distance(a, b) >= MinDistance && DistanceCvd(a, b) >= MinDistanceCvd;

        /// <summary>Plain name for a colour, so instructions match the brand ("USE THE GREEN SABER").</summary>
        public static string NameOf(Color c)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            if (s < 0.18f) return v > 0.6f ? "WHITE" : v > 0.25f ? "GREY" : "BLACK";
            h *= 360f;
            if (h < 14f || h >= 345f) return "RED";
            if (h < 40f) return "ORANGE";
            if (h < 68f) return "YELLOW";
            if (h < 165f) return "GREEN";
            if (h < 195f) return "CYAN";
            if (h < 255f) return "BLUE";
            if (h < 290f) return "PURPLE";
            return "PINK";
        }

        // ---------------------------------------------------------------- suggestions

        /// <summary>Suggest colours from logo pixels: main logo hue left, second hue (or its opposite) right.</summary>
        public static Suggestion FromPixels(IList<Color> px)
        {
            const int bins = 36;
            var weight = new float[bins];
            float total = 0f;
            foreach (var c in px)
            {
                if (c.a < 0.5f) continue;
                Color.RGBToHSV(c, out float h, out float s, out float v);
                if (s < 0.2f || v < 0.15f) continue; // greys carry no hue
                float w = s * v;
                weight[Mathf.Min(bins - 1, (int)(h * bins))] += w;
                total += w;
            }

            float hueL = 0.985f, hueR = -1f; // a grey logo keeps the default red / blue pair
            if (total > 0f)
            {
                hueL = Peak(weight, -1f);
                float second = Peak(weight, hueL);
                if (second >= 0f && WeightNear(weight, second) > total * 0.08f) hueR = second;
            }

            var left = Vivid(hueL);
            var bg = Color.HSVToRGB(hueL, 0.6f, 0.05f);
            Color right = Color.white;
            bool ok = false;
            if (hueR >= 0f) { right = Vivid(hueR); ok = Distinct(left, right); }
            if (!ok)
            {
                // Best partner by the weakest of the two distances, preferring hues far around the wheel.
                float best = -1f;
                for (int i = 0; i < 48; i++)
                {
                    float h = i / 48f, gap = Mathf.Abs(Mathf.DeltaAngle(h * 360f, hueL * 360f));
                    if (gap < 60f) continue;
                    var c = Vivid(h);
                    float score = Mathf.Min(Distance(left, c) / MinDistance, DistanceCvd(left, c) / MinDistanceCvd) + gap / 720f;
                    if (score > best) { best = score; right = c; }
                }
            }
            return new Suggestion
            {
                left = left, right = right,
                accent = Color.Lerp(left, Color.white, 0.8f),
                background = bg,
                panel = new Color(bg.r + 0.02f, bg.g + 0.02f, bg.b + 0.03f, 0.88f)
            };
        }

        static float Peak(float[] w, float avoidHue)
        {
            int best = -1; float bw = 0f;
            for (int i = 0; i < w.Length; i++)
            {
                float h = (i + 0.5f) / w.Length;
                if (avoidHue >= 0f && Mathf.Abs(Mathf.DeltaAngle(h * 360f, avoidHue * 360f)) < 50f) continue;
                float s = WeightNear(w, h);
                if (s > bw) { bw = s; best = i; }
            }
            return best < 0 ? -1f : (best + 0.5f) / w.Length;
        }

        static float WeightNear(float[] w, float hue)
        {
            int i = Mathf.Min(w.Length - 1, (int)(hue * w.Length)), n = w.Length;
            return w[i] + 0.7f * (w[(i + 1) % n] + w[(i + n - 1) % n]);
        }

        /// <summary>A saturated colour bright enough to reach the minimum contrast on a dark stage.</summary>
        static Color Vivid(float hue)
        {
            float s = 0.86f;
            var c = Color.HSVToRGB(hue, s, 0.96f);
            while (Contrast(c, Color.black) < MinContrast + 1.2f && s > 0.3f) { s -= 0.06f; c = Color.HSVToRGB(hue, s, 1f); }
            return c;
        }

        public static void Apply(Suggestion s, BrandPack b)
        {
            b.leftColor = s.left; b.rightColor = s.right; b.accentColor = s.accent;
            b.voidColor = s.background; b.panelColor = s.panel;
        }
    }
}
