using System;
using System.IO;
using System.Threading;
using UnityEngine;

namespace BoothSaber.Motion
{
    /// <summary>
    /// Webcam in, body and hands out. The newest picture is measured on a background thread and overwritten by the next
    /// one: nothing is recorded, saved or sent.
    ///   -camera &lt;number or part of the name&gt;   which camera (default: the first one)
    ///   -poseimage &lt;file&gt;                      use a still picture instead of a camera (for checks)
    /// </summary>
    public class WebcamBodyTracker : MonoBehaviour, IBodyTracker
    {
        readonly BodyMapper body = new BodyMapper();
        WebCamTexture cam;
        Texture2D still;
        RenderTexture picture;
        float retry, lastPicture, fps, ms;
        string problem = "starting";
        bool fresh;            // a camera picture that has not been measured yet
        double freshTime;

        // Shared with the tracking thread. While "busy" the picture belongs to that thread, otherwise to Unity's.
        Thread thread;
        readonly AutoResetEvent work = new AutoResetEvent(false);
        volatile bool busy, stop, ready, failed;
        Color32[] pixels;
        int width, height;
        bool topDown;
        double pictureTime;
        readonly object gate = new object();
        bool hasResult, seen;  // guarded by gate, like the four below
        double resultTime;
        readonly Vector2[] points = new Vector2[BodyMapper.Points];
        readonly float[] confidence = new float[BodyMapper.Points];
        readonly HandPoints[] hands = { new HandPoints(), new HandPoints() };

        public bool CameraOk => problem == null;
        public bool PersonPresent => body.Present;
        public float HandsRaised => body.HandsRaised;
        public Vector3 Head => body.Head(Time.unscaledTimeAsDouble);
        public Texture Preview => picture;
        public void Recalibrate() => body.Reset();
        public string Status => problem != null ? "camera: " + problem
            : $"camera OK, {(cam ? cam.deviceName : "still picture")} · {fps:0} fps · {ms:0} ms · " + (body.Present ? (body.Measured ? "player measured" : "player seen") + " · fingers " + (hands[0].Seen ? "L" : "-") + (hands[1].Seen ? "R" : "-") : "nobody in view");

        public void Begin(byte[] modelFile)
        {
            var file = CommandLine.Get("-poseimage", null);
            if (file != null && File.Exists(file))
            {
                still = new Texture2D(2, 2);
                still.LoadImage(File.ReadAllBytes(file));
                problem = null;
            }
            else OpenCamera();
            thread = new Thread(() => Loop(modelFile)) { IsBackground = true, Name = "Hand tracking" };
            thread.Start();
        }

        void OpenCamera()
        {
            retry = 3f;
            if (cam) { cam.Stop(); Destroy(cam); cam = null; }
            var all = WebCamTexture.devices;
            if (all.Length == 0) { problem = "none found (plug one in)"; return; }
            string want = CommandLine.Get("-camera", null), name = all[0].name;
            if (want != null)
            {
                if (int.TryParse(want, out int n) && n >= 0 && n < all.Length) name = all[n].name;
                else foreach (var d in all) if (d.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0) { name = d.name; break; }
            }
            cam = new WebCamTexture(name, 1280, 720, 60);
            cam.Play();
            lastPicture = Time.unscaledTime;
            problem = "opening " + name;
        }

        void Update()
        {
            TakeResult();
            if (failed) { problem = "tracking could not start (see the log)"; return; }
            if (still)
            {
                if (Time.unscaledTime - lastPicture > 1f / 30f) { NewPicture(); Show(still, false); }
            }
            else if (cam && cam.isPlaying && cam.didUpdateThisFrame && cam.width > 64)
            {
                if (problem != null) Debug.Log($"[Motion] Camera {cam.deviceName} {cam.width}x{cam.height}");
                problem = null;
                NewPicture();
                Show(cam, cam.videoVerticallyMirrored);
            }
            else if (Time.unscaledTime - lastPicture > 3f)
            {
                // Unplugged, or another program has it: keep trying.
                if (problem == null) problem = "no picture (unplugged or used by another program?)";
                fresh = false;
                body.Lost(Time.unscaledTimeAsDouble);
                retry -= Time.unscaledDeltaTime;
                if (retry <= 0f) OpenCamera();
            }
            if (fresh && ready && !busy) Send();
        }

        void NewPicture()
        {
            float gap = Time.unscaledTime - lastPicture;
            if (gap > 0f) fps = Mathf.Lerp(fps, 1f / gap, 0.05f);
            lastPicture = Time.unscaledTime;
            fresh = true;
            freshTime = Time.unscaledTimeAsDouble;
        }

        /// <summary>The small mirror picture in the corner of the screen.</summary>
        void Show(Texture src, bool upsideDown)
        {
            if (!picture || picture.width != src.width || picture.height != src.height)
            {
                if (picture) { picture.Release(); Destroy(picture); }
                picture = new RenderTexture(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "MotionPicture" };
            }
            Graphics.Blit(src, picture, new Vector2(1, upsideDown ? -1 : 1), new Vector2(0, upsideDown ? 1 : 0));
        }

        /// <summary>Hands the newest picture to the tracking thread.</summary>
        void Send()
        {
            width = still ? still.width : cam.width;
            height = still ? still.height : cam.height;
            if (still) { if (pixels == null) pixels = still.GetPixels32(); topDown = false; }
            else
            {
                if (pixels == null || pixels.Length != width * height) pixels = new Color32[width * height];
                cam.GetPixels32(pixels);
                topDown = cam.videoVerticallyMirrored;
            }
            pictureTime = freshTime;
            fresh = false;
            busy = true;
            work.Set();
        }

        void TakeResult()
        {
            lock (gate)
            {
                if (!hasResult) return;
                hasResult = false;
                if (seen) body.Add(points, confidence, resultTime, hands); else body.Lost(resultTime);
                ms = Mathf.Lerp(ms, (float)(Time.unscaledTimeAsDouble - resultTime) * 1000f, 0.1f);
            }
        }

        /// <summary>The tracking thread.</summary>
        void Loop(byte[] modelFile)
        {
            HandAndBodyModel model = null;
            int failures = 0;
            try
            {
                model = new HandAndBodyModel(modelFile);
                Debug.Log("[Motion] Hand tracking ready (MediaPipe Holistic)");
                ready = true;
                while (true)
                {
                    work.WaitOne();
                    if (stop) return;
                    bool found = false;
                    try
                    {
                        found = model.Track(pixels, width, height, topDown, (long)(pictureTime * 1000.0));
                        failures = 0;
                    }
                    catch (Exception ex)
                    {
                        Debug.LogException(ex);
                        if (++failures > 5) throw;
                        model.Restart();
                    }
                    lock (gate)
                    {
                        seen = found;
                        resultTime = pictureTime;
                        if (found)
                        {
                            Array.Copy(model.Points, points, points.Length);
                            Array.Copy(model.Confidence, confidence, confidence.Length);
                            for (int h = 0; h < 2; h++) hands[h].CopyFrom(model.Hands[h]);
                        }
                        else hands[0].Seen = hands[1].Seen = false;
                        hasResult = true;
                    }
                    busy = false;
                }
            }
            catch (Exception ex) { Debug.LogException(ex); failed = true; }
            finally { ready = false; model?.Dispose(); }
        }

        public bool TryHand(int hand, out Vector3 position, out Quaternion rotation)
        {
            bool ok = body.TryHand(hand, Time.unscaledTimeAsDouble, out position, out var blade);
            rotation = Quaternion.LookRotation(blade, Vector3.up);
            return ok;
        }

        public bool TryCursor(int hand, out Vector2 viewport) => body.TryCursor(hand, Time.unscaledTimeAsDouble, out viewport);

        /// <summary>The game is closing: switch the camera off.</summary>
        public void CloseCamera()
        {
            if (cam) cam.Stop();
            cam = null;
            enabled = false;
        }

        void OnDestroy()
        {
            stop = true;
            work.Set();
            thread?.Join(2000);
            if (cam) { cam.Stop(); Destroy(cam); }
            if (still) Destroy(still);
            if (picture) { picture.Release(); Destroy(picture); }
        }
    }
}
