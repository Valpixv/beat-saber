using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// One Euro filter (Casiez et al. 2012) for a 3D value: heavy smoothing while it is still, almost none while it is
    /// fast, so a resting hand doesn't shake and a swing doesn't lag. Also gives the speed, for predicting ahead.
    /// </summary>
    public struct OneEuro
    {
        public float minCutoff, beta;
        public Vector3 Value { get; private set; }
        public Vector3 Speed { get; private set; }
        Vector3 lastRaw;
        double last;
        bool started;

        public OneEuro(float minCutoff, float beta) : this() { this.minCutoff = minCutoff; this.beta = beta; }

        static float Alpha(float cutoff, float dt) => 1f / (1f + 1f / (2f * Mathf.PI * cutoff * dt));

        public Vector3 Add(Vector3 x, double time)
        {
            float dt = (float)(time - last);
            if (!started || dt > 0.5f) { started = true; Value = lastRaw = x; Speed = Vector3.zero; last = time; return x; }
            if (dt < 1e-4f) return Value;
            last = time;
            // Between raw samples: measured against the smoothed value it would count the smoothing lag as speed.
            Vector3 raw = (x - lastRaw) / dt;
            lastRaw = x;
            Speed = Vector3.Lerp(Speed, raw, Alpha(4f, dt));
            Value = Vector3.Lerp(Value, x, Alpha(minCutoff + beta * Speed.magnitude, dt));
            return Value;
        }

        public void Reset() { started = false; Speed = Vector3.zero; }

        /// <summary>Where the value should be the given seconds after the last sample.</summary>
        public Vector3 Ahead(float seconds) => Value + Speed * seconds;
    }
}
