using System;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// The one clock every system reads. SongTime is derived from AudioSettings.dspTime (smoothed),
    /// never from accumulated deltaTime, so visuals cannot drift away from the music.
    /// </summary>
    [DefaultExecutionOrder(-900)]
    public class SongConductor : MonoBehaviour
    {
        public AudioSource Source { get; private set; }
        public Beatmap Map { get; private set; }
        public bool IsPlaying { get; private set; }
        public bool IsPaused { get; private set; }
        public float SongTime { get; private set; }
        public float SongBeat => Map != null ? Map.TimeToBeat(SongTime) : 0f;
        public float OutputLatency { get; private set; }
        public bool UsingFallbackClock => useFallbackClock;
        public float Progress => Map != null && Map.Duration > 0 ? Mathf.Clamp01(SongTime / Map.Duration) : 0f;

        public event Action SongFinished;

        /// <summary>Frame-by-frame recording: the song follows Time.time (see Time.captureDeltaTime) instead of the audio device.</summary>
        public static bool FrameClock;
        static double Clock => FrameClock ? Time.timeAsDouble : Time.unscaledTimeAsDouble;
        static float Step => FrameClock ? Time.deltaTime : Time.unscaledDeltaTime;

        double startDsp, smoothDsp, lastRawDsp, fallbackStart;
        double pausedAudioPos;
        float stallTimer;
        bool useFallbackClock, stallFallback, endFired;

        void Awake()
        {
            Source = gameObject.AddComponent<AudioSource>();
            Source.playOnAwake = false;
            Source.spatialBlend = 0f;
            Source.priority = 0;
            Source.volume = 0.9f;
            AudioSettings.GetDSPBufferSize(out int len, out int _);
            int sr = AudioSettings.outputSampleRate;
            OutputLatency = sr > 0 ? (float)len / sr : 0f;
        }

        /// <summary>Schedule the song leadIn seconds ahead so the first notes have time to fly in.</summary>
        public void Play(Beatmap map, double leadIn = 1.5)
        {
            Stop();
            Map = map;
            Source.clip = map.clip;
            if (map.clip != null) Source.time = 0f;
            double now = AudioSettings.dspTime;
            startDsp = now + leadIn;
            if (map.clip != null) Source.PlayScheduled(startDsp);
            smoothDsp = now;
            lastRawDsp = now;
            stallTimer = 0f;
            useFallbackClock = FrameClock || AudioSettings.outputSampleRate <= 0 || CommandLine.Has("-noaudioclock");
            stallFallback = false;
            fallbackStart = Clock + leadIn;
            IsPlaying = true;
            IsPaused = false;
            endFired = false;
            Tick();
        }

        public void Stop()
        {
            if (Source != null && Source.isPlaying) Source.Stop();
            IsPlaying = false;
            IsPaused = false;
            duck = duckHold = 0f;
        }

        float baseVolume = 0.9f;
        public void SetMusicVolume(float v) { baseVolume = v; if (Source != null) Source.volume = v; }

        float duck, duckHold;

        /// <summary>Dip the music for a moment (bombs). Never for a normal hit: the beat has to stay audible.</summary>
        public void Duck(float amount, float seconds)
        {
            duck = Mathf.Max(duck, Mathf.Clamp01(amount));
            duckHold = Mathf.Max(duckHold, seconds);
        }

        public void Pause()
        {
            if (!IsPlaying || IsPaused) return;
            pausedAudioPos = AudioClockSeconds();
            Source.Pause();
            IsPaused = true;
        }

        public void Resume(double delay = 0.75)
        {
            if (!IsPlaying || !IsPaused) return;
            double now = AudioSettings.dspTime;
            double resumeAt = now + delay;
            startDsp = resumeAt - pausedAudioPos;
            Source.Stop();
            if (Map.clip != null)
            {
                if (pausedAudioPos >= 0)
                {
                    Source.time = Mathf.Min((float)pausedAudioPos, Map.clip.length - 0.01f);
                    Source.PlayScheduled(resumeAt);
                }
                else
                {
                    Source.time = 0f;
                    Source.PlayScheduled(startDsp);
                }
            }
            smoothDsp = now;
            lastRawDsp = now;
            stallTimer = 0f;
            fallbackStart = Clock + delay - pausedAudioPos;
            IsPaused = false;
        }

        double AudioClockSeconds()
        {
            return useFallbackClock ? Clock - fallbackStart : smoothDsp - startDsp;
        }

        void Update()
        {
            if (IsPlaying && !IsPaused) Tick();
        }

        void Tick()
        {
            double raw = AudioSettings.dspTime;
            if (useFallbackClock && stallFallback && raw != lastRawDsp)
            {
                // Audio device came back: re-anchor to where the music actually is, then return to the DSP clock.
                lastRawDsp = raw;
                double audioPos = Source.isPlaying && Map.clip != null ? (double)Source.timeSamples / Map.clip.frequency : Clock - fallbackStart;
                startDsp = raw - audioPos;
                smoothDsp = raw;
                useFallbackClock = false;
                stallFallback = false;
                stallTimer = 0f;
                Debug.Log("[SongConductor] dspTime resumed; back on the audio clock.");
            }
            bool audioRunning = Source.isPlaying && Map != null && Map.clip != null;
            if (!useFallbackClock)
            {
                if (raw == lastRawDsp && audioRunning)
                {
                    stallTimer += Time.unscaledDeltaTime;
                    if (stallTimer > 0.5f)
                    {
                        // No audio device (e.g. headless test runs): keep the game going on the realtime clock.
                        useFallbackClock = true;
                        stallFallback = true;
                        fallbackStart = Clock - (smoothDsp - startDsp);
                        Debug.Log("[SongConductor] dspTime stalled; using realtime fallback clock until it resumes.");
                    }
                }
                else
                {
                    stallTimer = 0f;
                    lastRawDsp = raw;
                }
            }

            double t;
            if (useFallbackClock)
            {
                t = Clock - fallbackStart;
            }
            else
            {
                // dspTime advances in buffer-sized steps: advance smoothly, then nudge 5% toward the true value.
                smoothDsp += Time.unscaledDeltaTime;
                double err = raw - smoothDsp;
                if (Math.Abs(err) > 0.05) smoothDsp = raw;
                else smoothDsp += err * 0.05;
                t = smoothDsp - startDsp - OutputLatency;
            }

            SongTime = (float)(t + Settings.AudioOffsetMs / 1000.0);

            float dt = Step;
            if (duckHold > 0f) duckHold -= dt; else duck = Mathf.MoveTowards(duck, 0f, dt * 2.5f);
            // Easy song cap: fade the music over the last 2 s.
            float cap = Map != null && Map.durationCap > 0f ? Mathf.Clamp01((Map.durationCap - SongTime) / 2f) : 1f;
            Source.volume = baseVolume * cap * (1f - duck);

            if (!endFired && Map != null && SongTime > Map.Duration + 0.5f)
            {
                endFired = true;
                IsPlaying = false;
                SongFinished?.Invoke();
            }
        }

    }
}
