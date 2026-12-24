using UnityEngine;

namespace BoothSaber
{
    /// <summary>
    /// Shows when to swing, like the hit line of a music game on a phone: a line across the lanes that pulses with the beat,
    /// and for every coming block a frame on that line which closes around it and is full exactly on its beat.
    /// Only on a TV or laptop: in a headset the player sees how far away a block is.
    /// </summary>
    public class BeatGuide : MonoBehaviour
    {
        const float Lead = 0.75f;   // seconds before its beat that a block's frame appears
        const float Leave = 0.12f;  // seconds a missed one takes to go

        readonly Renderer[] frames = new Renderer[8];
        Renderer line, glow;

        void Awake()
        {
            var tex = SquareFrame();
            for (int i = 0; i < frames.Length; i++) frames[i] = Quad("Frame" + i, tex, 3040);
            line = Quad("HitLine", Assets.White, 2952);
            glow = Quad("HitGlow", Assets.SoftDot, 2951);
            foreach (var r in new[] { line, glow }) r.transform.SetPositionAndRotation(new Vector3(0f, 0.012f, Cfg.HitZ), Quaternion.Euler(90f, 0f, 0f));
            line.transform.localScale = new Vector3(2.5f, 0.035f, 1f);
            glow.transform.localScale = new Vector3(3.2f, 0.55f, 1f);
        }

        Renderer Quad(string name, Texture tex, int queue)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = UIKit.SharedQuad;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Assets.MakeAdditive("BS_" + name, tex, queue);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.enabled = false;
            return r;
        }

        /// <summary>A bright square outline with rounded corners and a soft glow, the shape of a block.</summary>
        static Texture2D SquareFrame()
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "beatframe", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    const float half = 0.8f, round = 0.2f;
                    float dx = Mathf.Max(Mathf.Abs((x + 0.5f) / n * 2f - 1f) - (half - round), 0f), dy = Mathf.Max(Mathf.Abs((y + 0.5f) / n * 2f - 1f) - (half - round), 0f);
                    float inside = Mathf.Max(Mathf.Abs((x + 0.5f) / n * 2f - 1f), Mathf.Abs((y + 0.5f) / n * 2f - 1f)) - half;
                    float d = Mathf.Abs(dx > 0f || dy > 0f ? Mathf.Sqrt(dx * dx + dy * dy) - round : inside);
                    float a = Mathf.Clamp01(1.4f - d / 0.035f) + 0.35f * Mathf.Exp(-d / 0.07f);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(a)));
                }
            t.SetPixels32(px);
            t.Apply(true);
            return t;
        }

        void LateUpdate()
        {
            var c = Game.Conductor;
            var sp = Game.Spawner;
            bool on = sp.Running && c.IsPlaying && !c.IsPaused && !Game.Flow.OperatorOpen;
            line.enabled = glow.enabled = on;
            int used = 0;
            if (on)
            {
                var b = Game.Brand.Active;
                // Jumps on the beat, then sinks: the eye gets the rhythm before the first block arrives.
                float pulse = c.SongTime > 0f ? Mathf.Exp(-Mathf.Repeat(c.SongBeat, 1f) * 4f) : 0f;
                Color mid = Color.Lerp(Color.Lerp(b.leftColor, b.rightColor, 0.5f), Color.white, 0.55f);
                BrandColor.Apply(line, new Color(mid.r, mid.g, mid.b, 0.45f + 0.55f * pulse));
                BrandColor.Apply(glow, new Color(mid.r, mid.g, mid.b, 0.08f + 0.3f * pulse));

                foreach (var n in sp.Active)
                {
                    if (used == frames.Length) break;
                    float left = n.HitTime - c.SongTime;
                    if (n.IsBomb || n.Resolved || left > Lead || left < -Leave) continue;
                    float k = Mathf.Clamp01(left / Lead);
                    var r = frames[used++];
                    // The outline sits at 0.8 of the quad, so this fits it tightly around the block at k = 0.
                    float size = Cfg.NoteVisual / 0.8f * Mathf.Lerp(1.12f, 2.3f, k);
                    r.transform.SetPositionAndRotation(new Vector3(n.Lane.x, n.Lane.y, Cfg.HitZ), n.transform.rotation);
                    r.transform.localScale = new Vector3(size, size, 1f);
                    float a = left >= 0f ? Mathf.Lerp(1f, 0f, k * k) : 1f + left / Leave;
                    var col = Color.Lerp(n.Kind == NoteKind.Left ? b.leftColor : b.rightColor, Color.white, 0.25f + 0.6f * Mathf.Clamp01(1f - left / 0.09f));
                    col.a = a;
                    BrandColor.Apply(r, col);
                    r.enabled = true;
                }
            }
            for (int i = used; i < frames.Length; i++) frames[i].enabled = false;
        }
    }
}
