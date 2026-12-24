using UnityEngine;

namespace BoothSaber
{
    /// <summary>Slow show-off turn that keeps coming back to the front, so a logo is readable most of the time.</summary>
    public class Spinner : MonoBehaviour
    {
        public float offset;

        void Update()
        {
            float t = Mathf.Repeat(Time.time / 6f, 1f);
            float turn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.6f) / 0.4f)) * 360f;
            transform.localRotation = Quaternion.Euler(8f * Mathf.Sin(Time.time * 0.9f + offset), turn + 14f * Mathf.Sin(Time.time * 0.6f + offset), 0f);
        }
    }
}
