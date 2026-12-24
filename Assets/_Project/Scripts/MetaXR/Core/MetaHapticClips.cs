#if META_XR_SDK && META_HAPTICS
using System.Collections.Generic;
using Oculus.Haptics;
using UnityEngine;

namespace BoothSaber.MetaXR
{
    /// <summary>
    /// Meta Haptics SDK playback of Haptics Studio clips (.haptic). Built-in clips live in Resources/Haptics
    /// (copied from Meta's Haptic Packs); a brand can override any of them with its own HapticClip.
    /// One HapticClipPlayer per clip per hand so a looping clip on one hand never cuts off the other.
    /// </summary>
    public class MetaHapticClips : IHapticClips
    {
        readonly Dictionary<string, HapticClip> builtIn = new Dictionary<string, HapticClip>();
        readonly Dictionary<(string, int, HapticClip), HapticClipPlayer> players = new Dictionary<(string, int, HapticClip), HapticClipPlayer>();
        bool? available;

        bool Available
        {
            get
            {
                if (available.HasValue) return available.Value;
                try { available = Haptics.Instance != null; }
                catch (System.Exception ex) { Debug.LogWarning("[MetaHaptics] Haptics SDK unavailable, using simple buzz: " + ex.Message); available = false; }
                return available.Value;
            }
        }

        HapticClip Resolve(string name, Object custom)
        {
            if (custom is HapticClip c) return c;
            if (!builtIn.TryGetValue(name, out var clip))
            {
                clip = Resources.Load<HapticClip>("Haptics/" + name);
                builtIn[name] = clip;
                if (clip == null) Debug.LogWarning("[MetaHaptics] Missing built-in clip Resources/Haptics/" + name);
            }
            return clip;
        }

        public bool Play(string clip, Object custom, int hand, float amplitude, bool loop)
        {
            if (!Available) return false;
            var hc = Resolve(clip, custom);
            if (hc == null) return false;
            try
            {
                var key = (clip, hand, hc);
                if (!players.TryGetValue(key, out var p))
                {
                    p = new HapticClipPlayer(hc);
                    players[key] = p;
                }
                p.isLooping = loop;
                p.amplitude = Mathf.Clamp(amplitude, 0f, 1f);
                p.Play(hand == 0 ? Controller.Left : hand == 1 ? Controller.Right : Controller.Both);
                return true;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[MetaHaptics] Play failed (" + clip + "): " + ex.Message);
                available = false;
                return false;
            }
        }

        public void Stop(string clip, int hand)
        {
            foreach (var kv in players)
                if (kv.Key.Item1 == clip && kv.Key.Item2 == hand) kv.Value.Stop();
        }

        public void StopAll()
        {
            foreach (var p in players.Values) p.Stop();
        }
    }
}
#endif
