using System;
using TMPro;
using UnityEngine;

namespace BoothSaber
{
    /// <summary>Slams something into place: far too big, then a little too small, then its size. Calls back when it lands.</summary>
    public class StampIn : MonoBehaviour
    {
        const float Fall = 0.1f, Settle = 0.12f;
        float t, wait, from;
        Vector3 size;
        Action landed;
        bool down, known;

        public static void Play(Transform target, float wait, float from, Action landed = null)
        {
            var s = target.GetComponent<StampIn>();
            if (!s) s = target.gameObject.AddComponent<StampIn>();
            if (!s.known) { s.size = target.localScale; s.known = true; }
            s.t = 0f; s.wait = wait; s.from = from; s.landed = landed; s.down = false;
            s.enabled = true;
            target.localScale = Vector3.zero;
        }

        void Update()
        {
            t += Time.deltaTime;
            float k = (t - wait) / Fall;
            if (k < 0f) return;
            if (k < 1f) { transform.localScale = size * Mathf.Lerp(from, 0.88f, k * k); return; }
            if (!down) { down = true; landed?.Invoke(); }
            float s = (t - wait - Fall) / Settle;
            transform.localScale = size * (s < 1f ? 0.88f + 0.12f * s + 0.06f * Mathf.Sin(Mathf.PI * s) : 1f);
            if (s >= 1f) enabled = false;
        }
    }

    /// <summary>Counts a number up with quick rising ticks.</summary>
    public class CountUp : MonoBehaviour
    {
        TextMeshPro text;
        int value, shown = -1;
        float t, wait, time, tick;

        public static void Play(TextMeshPro text, int value, float wait, float time)
        {
            var c = text.gameObject.AddComponent<CountUp>();
            c.text = text; c.value = value; c.wait = wait; c.time = time;
            text.text = "0";
        }

        void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01((t - wait) / time);
            int now = k >= 1f ? value : (int)(value * (1f - (1f - k) * (1f - k)));
            if (now != shown) { shown = now; text.text = now.ToString("N0"); }
            tick -= Time.deltaTime;
            if (k > 0f && k < 1f && tick <= 0f && value > 0) { tick = 0.055f; Game.Sfx.Count(k); }
            if (k >= 1f) enabled = false;
        }
    }
}
