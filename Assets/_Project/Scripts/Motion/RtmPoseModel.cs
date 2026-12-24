using System;
using Microsoft.ML.OnnxRuntime;
using UnityEngine;

namespace BoothSaber.Motion
{
    /// <summary>
    /// RTMPose (OpenMMLab) on the CPU through ONNX Runtime: 26 body points of one player per picture. YOLOX looks for the
    /// player first; after that the points of the last picture say where to look in the next one, which is much faster.
    /// Used from the tracking thread only. Pre and post-processing follow rtmlib (github.com/Tau-J/rtmlib).
    /// </summary>
    public sealed class RtmPoseModel : IDisposable
    {
        const int FindSize = 416, W = 192, H = 256, Joints = 26, BinsX = W * 2, BinsY = H * 2;
        const float Sure = 0.3f, LookEvery = 0.3f, CompareEvery = 1.5f;
        // RTMPose (Halpe) number -> BodyMapper number: nose, shoulders, elbows, wrists, hips.
        static readonly int[] From = { 0, 5, 6, 7, 8, 9, 10, 11, 12 }, To = { 0, 11, 12, 13, 14, 15, 16, 23, 24 };

        /// <summary>Picture pixels, y up, in BodyMapper's order.</summary>
        public readonly Vector2[] Points = new Vector2[BodyMapper.Points];
        public readonly float[] Confidence = new float[BodyMapper.Points];

        readonly SessionOptions options;
        readonly RunOptions run = new RunOptions();
        readonly InferenceSession finder, pose;
        readonly float[] findIn = new float[3 * FindSize * FindSize], poseIn = new float[3 * W * H];
        readonly OrtValue findValue, poseValue;
        static readonly string[] Input = { "input" }, FindOut = { "dets" }, PoseOut = { "simcc_x", "simcc_y" };
        readonly float[] red = new float[256], green = new float[256], blue = new float[256];
        readonly Vector2[] joint = new Vector2[Joints]; // picture pixels, y down
        readonly float[] sure = new float[Joints];

        Color32[] picture;
        int width, height;
        bool topDown;
        bool tracking;
        Rect player;           // y down, like the models
        double lastLook = -10;

        public RtmPoseModel(byte[] finderFile, byte[] poseFile)
        {
            options = new SessionOptions
            {
                // More threads barely help and would take them from the game.
                IntraOpNumThreads = Mathf.Clamp(Environment.ProcessorCount / 4, 2, 6),
                InterOpNumThreads = 1,
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            };
            options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0"); // waiting threads sleep
            finder = new InferenceSession(finderFile, options);
            pose = new InferenceSession(poseFile, options);
            findValue = OrtValue.CreateTensorValueFromMemory(findIn, new long[] { 1, 3, FindSize, FindSize });
            poseValue = OrtValue.CreateTensorValueFromMemory(poseIn, new long[] { 1, 3, H, W });
            for (int i = 0; i < 256; i++)
            {
                red[i] = (i - 123.675f) / 58.395f;
                green[i] = (i - 116.28f) / 57.12f;
                blue[i] = (i - 103.53f) / 57.375f;
            }
        }

        public void Restart() { tracking = false; lastLook = -10; }

        /// <param name="topDownRows">the first row of the picture is the top one</param>
        /// <param name="choosing">nobody has been measured yet: a person standing closer takes over</param>
        public bool Track(Color32[] pixels, int w, int h, bool topDownRows, double time, bool choosing)
        {
            picture = pixels; width = w; height = h; topDown = topDownRows;
            if (time - lastLook > (tracking ? CompareEvery : LookEvery) && (!tracking || choosing))
            {
                lastLook = time;
                if (Find(out var found) && (!tracking || !found.Contains(player.center) && Area(found) > 1.3f * Area(player))) { player = found; tracking = true; }
            }
            if (!tracking) return false;
            ReadPose();
            if (sure[5] + sure[6] < 2f * Sure) { tracking = false; return false; }
            FollowPlayer();
            for (int i = 0; i < From.Length; i++)
            {
                var p = joint[From[i]];
                Points[To[i]] = new Vector2(p.x, height - 1 - p.y);
                Confidence[To[i]] = sure[From[i]];
            }
            return true;
        }

        static float Area(Rect r) => r.width * r.height;

        /// <summary>The largest person, preferably in the middle of the picture.</summary>
        bool Find(out Rect best)
        {
            float scale = Mathf.Max(width, height) / (float)FindSize; // the picture sits in the top left corner, the rest is grey
            const int N = FindSize * FindSize;
            for (int y = 0, i = 0; y < FindSize; y++)
                for (int x = 0; x < FindSize; x++, i++)
                {
                    Sample((x + 0.5f) * scale - 0.5f, (y + 0.5f) * scale - 0.5f, 114f, out float r, out float g, out float b);
                    findIn[i] = b; findIn[N + i] = g; findIn[2 * N + i] = r;
                }
            best = default;
            float bestScore = 0f;
            using (var result = finder.Run(run, Input, new[] { findValue }, FindOut))
            {
                var d = result[0].GetTensorDataAsSpan<float>();
                for (int i = 0; i + 4 < d.Length; i += 5)
                {
                    if (d[i + 4] < 0.4f) continue;
                    var box = Rect.MinMaxRect(d[i] * scale, d[i + 1] * scale, d[i + 2] * scale, d[i + 3] * scale);
                    float score = Area(box) * (1f - 0.6f * Mathf.Abs(box.center.x / width * 2f - 1f));
                    if (score > bestScore) { bestScore = score; best = box; }
                }
            }
            return bestScore > 0f;
        }

        void ReadPose()
        {
            // The model wants the player with a quarter of space around them, in a 3:4 picture.
            float h = Mathf.Max(player.height, player.width * H / W) * 1.25f, scale = h / H;
            float left = player.center.x - 0.5f * W * scale, top = player.center.y - 0.5f * h;
            const int N = W * H;
            for (int y = 0, i = 0; y < H; y++)
                for (int x = 0; x < W; x++, i++)
                {
                    Sample(left + x * scale, top + y * scale, 0f, out float r, out float g, out float b);
                    poseIn[i] = red[(int)(r + 0.5f)]; poseIn[N + i] = green[(int)(g + 0.5f)]; poseIn[2 * N + i] = blue[(int)(b + 0.5f)];
                }
            using (var result = pose.Run(run, Input, new[] { poseValue }, PoseOut))
            {
                var xs = result[0].GetTensorDataAsSpan<float>();
                var ys = result[1].GetTensorDataAsSpan<float>();
                for (int j = 0; j < Joints; j++)
                {
                    float x = Peak(xs.Slice(j * BinsX, BinsX), out float sx), y = Peak(ys.Slice(j * BinsY, BinsY), out float sy);
                    joint[j] = new Vector2(left + x * 0.5f * scale, top + y * 0.5f * scale);
                    sure[j] = Mathf.Min(sx, sy);
                }
            }
        }

        /// <summary>The highest bin, refined with its neighbours.</summary>
        static float Peak(ReadOnlySpan<float> v, out float max)
        {
            int at = 0;
            max = v[0];
            for (int i = 1; i < v.Length; i++) if (v[i] > max) { max = v[i]; at = i; }
            if (at == 0 || at == v.Length - 1) return at;
            float a = v[at - 1], c = v[at + 1], bend = a - 2f * max + c;
            return bend < -1e-6f ? at + Mathf.Clamp(0.5f * (a - c) / bend, -0.5f, 0.5f) : at;
        }

        /// <summary>Where to look in the next picture: around all points, with room for arms that shoot out or up.</summary>
        void FollowPlayer()
        {
            Vector2 mid = (joint[5] + joint[6]) * 0.5f;
            float metre = Vector2.Distance(joint[5], joint[6]) / 0.36f;
            if (Mathf.Min(sure[11], sure[12]) > Sure) metre = Mathf.Max(metre, Vector2.Distance(mid, (joint[11] + joint[12]) * 0.5f) / 0.5f);
            var r = Rect.MinMaxRect(mid.x - 0.6f * metre, mid.y - 0.5f * metre, mid.x + 0.6f * metre, mid.y + 0.5f * metre);
            for (int j = 0; j < Joints; j++)
            {
                if (sure[j] < Sure) continue;
                r.min = Vector2.Min(r.min, joint[j]);
                r.max = Vector2.Max(r.max, joint[j]);
            }
            // Grows at once, shrinks slowly: a calm frame gives calm points.
            const float k = 0.15f;
            player = Rect.MinMaxRect(
                Mathf.Min(r.xMin, Mathf.Lerp(player.xMin, r.xMin, k)), Mathf.Min(r.yMin, Mathf.Lerp(player.yMin, r.yMin, k)),
                Mathf.Max(r.xMax, Mathf.Lerp(player.xMax, r.xMax, k)), Mathf.Max(r.yMax, Mathf.Lerp(player.yMax, r.yMax, k)));
        }

        /// <summary>One colour between four pixels; y counts down from the top.</summary>
        void Sample(float x, float y, float outside, out float r, out float g, out float b)
        {
            int x0 = (int)x, y0 = (int)y;
            if (x < 0f || y < 0f || x0 >= width - 1 || y0 >= height - 1) { r = g = b = outside; return; }
            float fx = x - x0, fy = y - y0, w00 = (1 - fx) * (1 - fy), w10 = fx * (1 - fy), w01 = (1 - fx) * fy, w11 = fx * fy;
            int i = (topDown ? y0 : height - 1 - y0) * width + x0, below = topDown ? i + width : i - width;
            Color32 a = picture[i], c = picture[i + 1], d = picture[below], e = picture[below + 1];
            r = a.r * w00 + c.r * w10 + d.r * w01 + e.r * w11;
            g = a.g * w00 + c.g * w10 + d.g * w01 + e.g * w11;
            b = a.b * w00 + c.b * w10 + d.b * w01 + e.b * w11;
        }

        public void Dispose()
        {
            findValue?.Dispose(); poseValue?.Dispose();
            finder?.Dispose(); pose?.Dispose();
            run.Dispose(); options?.Dispose();
        }
    }
}
