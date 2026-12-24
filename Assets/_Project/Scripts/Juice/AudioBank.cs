using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Pooled 3D one-shots played at the note's position (Meta XR Audio spatializer picks these up when enabled).
    /// Default sounds are synthesized so the game ships with no third-party audio; BrandPack clips override them.
    /// </summary>
    public class AudioBank : MonoBehaviour
    {
        const int Voices = 24;
        AudioSource[] voices;
        int nextVoice;

        AudioClip[] slices, cleans;
        AudioClip dull, final, whoosh, miss, bomb, combo, click, tick, tickHigh, multUp, fanfare, comboBreak, wallHit;
        /// <summary>Looping hum while the head is inside a wall; JuiceManager moves it to the wall's nearest point.</summary>
        public AudioSource Hum { get; private set; }

        void Awake()
        {
            voices = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++)
            {
                var go = new GameObject("Voice" + i);
                go.transform.SetParent(transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 1f;
                s.minDistance = 1.2f;
                s.maxDistance = 25f;
                s.rolloffMode = AudioRolloffMode.Linear;
                s.dopplerLevel = 0f;
                s.spatialize = true; // Meta XR Audio spatializer (selected in Project Settings → Audio by MetaSetup)
                XRPlatformHooks.SpatializeSource?.Invoke(s);
                voices[i] = s;
            }
            const int sr = 48000;
            slices = new[] { Synth.Strike(sr, 1, false), Synth.Strike(sr, 2, false), Synth.Strike(sr, 3, false) };
            cleans = new[] { Synth.Strike(sr, 4, true), Synth.Strike(sr, 5, true) };
            final = Synth.Strike(sr, 6, true);
            dull = Synth.Slice(sr, 1);
            whoosh = Synth.Whoosh(sr);
            miss = Synth.Thud(sr);
            bomb = Synth.Boom(sr);
            combo = Synth.Chord(sr, new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.9f);
            fanfare = Synth.Chord(sr, new[] { 392f, 523.25f, 659.25f, 783.99f, 1046.5f }, 1.4f);
            multUp = Synth.Chord(sr, new[] { 880f, 1318.5f }, 0.25f);
            click = Synth.Tone(sr, 1200f, 0.04f, 0.35f);
            tick = Synth.Tone(sr, 1000f, 0.03f, 0.8f);
            tickHigh = Synth.Tone(sr, 1500f, 0.05f, 0.8f);
            comboBreak = Synth.Chord(sr, new[] { 311.1f, 233.1f }, 0.35f);
            wallHit = Synth.WallThunk(sr);

            var hum = new GameObject("WallHum");
            hum.transform.SetParent(transform, false);
            Hum = hum.AddComponent<AudioSource>();
            Hum.playOnAwake = false;
            Hum.loop = true;
            Hum.clip = Synth.Hum(sr);
            Hum.spatialBlend = 1f;
            Hum.minDistance = 0.5f;
            Hum.maxDistance = 6f;
            Hum.rolloffMode = AudioRolloffMode.Linear;
            Hum.dopplerLevel = 0f;
            Hum.spatialize = true;
            Hum.volume = 0f;
            XRPlatformHooks.SpatializeSource?.Invoke(Hum);
        }

        public void WallHit(Vector3 pos) => Play(Brand != null && Brand.wallHitSound ? Brand.wallHitSound : wallHit, pos, 0.9f, Random.Range(0.95f, 1.05f));

        BrandPack Brand => Game.Brand != null ? Game.Brand.Active : null;

        public AudioSource Play(AudioClip clip, Vector3 pos, float volume = 1f, float pitch = 1f, bool spatial = true)
        {
            if (clip == null) return null;
            var s = voices[nextVoice];
            nextVoice = (nextVoice + 1) % Voices;
            s.transform.position = pos;
            s.spatialBlend = spatial ? 1f : 0f;
            s.pitch = pitch;
            s.volume = volume;
            s.clip = clip;
            s.Play();
            return s;
        }

        public void Hit(Vector3 pos, bool good, bool clean, bool last)
        {
            var b = Brand;
            bool own = b != null && b.hitSounds != null && b.hitSounds.Length > 0;
            AudioClip c = own ? b.hitSounds[Random.Range(0, b.hitSounds.Length)] : !good ? dull : last ? final
                : clean ? cleans[Random.Range(0, cleans.Length)] : slices[Random.Range(0, slices.Length)];
            Play(c, pos, good ? 0.8f : 0.4f, Random.Range(0.96f, 1.04f));
            if (!last) return;
            Play(bomb, pos, 0.8f, 0.8f, false);
            Play(fanfare, pos, 0.7f, 1f, false);
        }

        public void Whoosh(Vector3 pos, float strength) => Play(whoosh, pos, Mathf.Lerp(0.15f, 0.4f, strength), Random.Range(0.9f, 1.15f));
        public void Miss(Vector3 pos) => Play(Brand != null && Brand.missSound ? Brand.missSound : miss, pos, 0.8f, Random.Range(0.95f, 1.05f));
        public void Bomb(Vector3 pos) => Play(Brand != null && Brand.bombSound ? Brand.bombSound : bomb, pos, 1f);
        public void Combo(Vector3 pos) => Play(Brand != null && Brand.comboSound ? Brand.comboSound : fanfare, pos, 1f, 1f, false);
        public void MultiplierUp() => Play(multUp, Vector3.zero, 0.5f, 1f, false);
        public void UIClick() => Play(click, Vector3.zero, 0.6f, Random.Range(0.97f, 1.03f), false);
        public void Tick(bool accent) => Play(accent ? tickHigh : tick, Vector3.zero, 0.9f, 1f, false);
        /// <summary>Something slams into place on a screen (countdown, rank): the clean cut, slower and lower.</summary>
        public void Stamp(float power) => Play(cleans[0], Vector3.zero, 0.35f + 0.5f * power, 1f - 0.22f * power, false);
        /// <summary>Tick of a number counting up; k 0..1 raises the pitch.</summary>
        public void Count(float k) => Play(click, Vector3.zero, 0.3f, 0.75f + 0.8f * k, false);
        public void ComboBreak() => Play(comboBreak, Vector3.zero, 0.45f, 1f, false);
        public void Jingle() => Play(combo, Vector3.zero, 0.8f, 1f, false);
    }

    /// <summary>Tiny synth for default SFX.</summary>
    public static class Synth
    {
        static AudioClip Make(string name, float[] data, int sr)
        {
            var c = AudioClip.Create(name, data.Length, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        /// <summary>
        /// A cut: a click that tells the ear exactly when, a dry crack over a deep punch, and glass bursting. All of it starts
        /// in the first millisecond and is short, so it plays along with the music like a drum.
        /// </summary>
        public static AudioClip Strike(int sr, int seed, bool clean)
        {
            var rng = new System.Random(seed * 7919);
            float Rand(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            float len = clean ? 0.5f : 0.32f;
            int n = (int)(len * sr);
            var d = new float[n];

            // Blade ring: partials of a metal bar, slightly different for every variant.
            float[] ring = { 2870f, 4130f, 5480f, 7350f };
            for (int k = 0; k < ring.Length; k++) ring[k] *= Rand(0.97f, 1.03f);
            float ringLoud = clean ? 0.13f : 0.075f, ringFade = clean ? 9f : 17f;

            float crackPhase = 0f, punchPhase = 0f, boomPhase = 0f, fast = 0f, slow = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr, noise = (float)(rng.NextDouble() * 2 - 1), x = 0f;
                fast += (noise - fast) * Mathf.Lerp(0.6f, 0.06f, t / 0.3f);
                slow += (fast - slow) * 0.03f;

                if (t < 0.003f) x += noise * (1f - t / 0.003f);                                   // click: tells the ear exactly when
                crackPhase += (420f + 4200f * Mathf.Exp(-t * 110f)) / sr;
                x += Mathf.Sin(2 * Mathf.PI * crackPhase) * Mathf.Exp(-t * 48f) * 0.6f;           // crack
                punchPhase += (44f + 165f * Mathf.Exp(-t * 40f)) / sr;
                x += Mathf.Sin(2 * Mathf.PI * punchPhase) * Mathf.Exp(-t * (clean ? 11f : 15f)) * (clean ? 1f : 0.8f); // punch
                if (t < 0.45f)
                    for (int k = 0; k < ring.Length; k++)
                        x += Mathf.Sin(2 * Mathf.PI * ring[k] * t) * Mathf.Exp(-t * (ringFade + 7f * k)) * ringLoud;

                x += (fast - slow) * Mathf.Exp(-t * (clean ? 11f : 14f)) * 1.1f;                  // burst
                boomPhase += (39f + 95f * Mathf.Exp(-t * 32f)) / sr;
                x += Mathf.Sin(2 * Mathf.PI * boomPhase) * Mathf.Exp(-t * (clean ? 12f : 20f)) * (clean ? 0.6f : 0.3f);
                d[i] = x;
            }

            // Glass: a sheet of pieces at once, then single ones falling.
            for (int s = 0; s < (clean ? 26 : 9); s++)
                Shard(d, sr, Rand(0f, 0.02f), Rand(1900f, 7800f), Rand(0.05f, 0.13f), Rand(24f, 70f));
            for (int s = 0; s < (clean ? 24 : 9); s++)
                Shard(d, sr, 0.02f + Rand(0f, 1f) * Rand(0.05f, clean ? 0.35f : 0.2f), Rand(3200f, 9000f), Rand(0.03f, 0.10f), Rand(45f, 140f));

            float drive = clean ? 1.7f : 1.45f, peak = 0.01f;
            for (int i = 0; i < n; i++)
            {
                float end = Mathf.Clamp01((n - i) / (0.05f * sr)), v = d[i] * drive;
                d[i] = v / (1f + Mathf.Abs(v)) * end; // soft limiter: loud without clipping
                peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            }
            for (int i = 0; i < n; i++) d[i] *= 0.97f / peak;
            return Make("strike" + seed, d, sr);
        }

        /// <summary>One piece of glass: the three lowest tones of a small plate, dying away.</summary>
        static void Shard(float[] d, int sr, float at, float f, float loud, float fade)
        {
            int from = (int)(at * sr), to = Mathf.Min(d.Length, from + (int)(4f / fade * sr));
            for (int i = from; i < to; i++)
            {
                float t = (float)(i - from) / sr, w = 2 * Mathf.PI * f * t;
                d[i] += (Mathf.Sin(w) + Mathf.Sin(w * 2.32f) * 0.55f * Mathf.Exp(-t * fade) + (f < 4500f ? Mathf.Sin(w * 4.25f) * 0.3f * Mathf.Exp(-t * fade * 2f) : 0f)) * Mathf.Exp(-t * fade) * loud;
            }
        }

        public static AudioClip Slice(int sr, int seed)
        {
            var rng = new System.Random(seed);
            int n = (int)(0.18f * sr);
            var d = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float noise = (float)(rng.NextDouble() * 2 - 1);
                float cutoff = Mathf.Lerp(0.9f, 0.15f, t / 0.18f);
                lp += (noise - lp) * cutoff;
                float crack = Mathf.Sin(2 * Mathf.PI * (2200f - 9000f * t) * t) * Mathf.Exp(-t * 60f);
                float body = Mathf.Sin(2 * Mathf.PI * 140f * t) * Mathf.Exp(-t * 30f);
                d[i] = (lp * 0.8f * Mathf.Exp(-t * 22f) + crack * 0.5f + body * 0.6f) * 0.9f;
            }
            return Make("slice" + seed, d, sr);
        }

        public static AudioClip Whoosh(int sr)
        {
            var rng = new System.Random(9);
            int n = (int)(0.3f * sr);
            var d = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float env = Mathf.Sin(Mathf.PI * t / 0.3f);
                float noise = (float)(rng.NextDouble() * 2 - 1);
                lp += (noise - lp) * Mathf.Lerp(0.05f, 0.3f, env);
                d[i] = lp * env * 1.6f;
            }
            return Make("whoosh", d, sr);
        }

        public static AudioClip Thud(int sr)
        {
            int n = (int)(0.25f * sr);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                d[i] = Mathf.Sin(2 * Mathf.PI * (90f - 40f * t) * t) * Mathf.Exp(-t * 18f) * 0.8f;
            }
            return Make("thud", d, sr);
        }

        /// <summary>Soft, low "thunk" for walking into a wall (deliberately gentler than the bomb).</summary>
        public static AudioClip WallThunk(int sr)
        {
            var rng = new System.Random(11);
            int n = (int)(0.3f * sr);
            var d = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float noise = (float)(rng.NextDouble() * 2 - 1);
                lp += (noise - lp) * 0.08f;
                d[i] = (Mathf.Sin(2 * Mathf.PI * (70f - 25f * t) * t) * 0.7f + lp * 0.6f) * Mathf.Exp(-t * 12f);
            }
            return Make("wallthunk", d, sr);
        }

        /// <summary>Seamless 1 s loop: low electric hum (whole number of cycles so it loops without a click).</summary>
        public static AudioClip Hum(int sr)
        {
            var rng = new System.Random(5);
            int n = sr;
            var d = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float noise = (float)(rng.NextDouble() * 2 - 1);
                lp += (noise - lp) * 0.02f;
                d[i] = Mathf.Sin(2 * Mathf.PI * 60f * t) * 0.35f + Mathf.Sin(2 * Mathf.PI * 120f * t) * 0.2f
                     + Mathf.Sin(2 * Mathf.PI * 180f * t) * 0.08f + lp * 0.5f;
            }
            return Make("wallhum", d, sr);
        }

        public static AudioClip Boom(int sr)
        {
            var rng = new System.Random(3);
            int n = (int)(0.7f * sr);
            var d = new float[n];
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                float noise = (float)(rng.NextDouble() * 2 - 1);
                lp += (noise - lp) * 0.08f;
                d[i] = (lp * 3f + Mathf.Sin(2 * Mathf.PI * (60f - 20f * t) * t) * 0.7f) * Mathf.Exp(-t * 5f);
                d[i] = Mathf.Clamp(d[i], -1f, 1f);
            }
            return Make("boom", d, sr);
        }

        public static AudioClip Chord(int sr, float[] freqs, float len)
        {
            int n = (int)(len * sr);
            var d = new float[n];
            for (int k = 0; k < freqs.Length; k++)
            {
                int start = (int)(k * 0.06f * sr);
                for (int i = start; i < n; i++)
                {
                    float t = (float)(i - start) / sr;
                    d[i] += Mathf.Sin(2 * Mathf.PI * freqs[k] * t) * Mathf.Exp(-t * 3f) * Mathf.Min(1f, t * 200f) * 0.22f;
                }
            }
            return Make("chord", d, sr);
        }

        public static AudioClip Tone(int sr, float f, float len, float amp)
        {
            int n = (int)(len * sr);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / sr;
                d[i] = Mathf.Sin(2 * Mathf.PI * f * t) * Mathf.Exp(-t * 40f) * amp;
            }
            return Make("tone" + f, d, sr);
        }
    }
}
