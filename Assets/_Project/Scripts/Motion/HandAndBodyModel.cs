using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Mediapipe;
using Mediapipe.Tasks.Core;
using Mediapipe.Tasks.Vision.Core;
using UnityEngine;
using Holistic = Mediapipe.Tasks.Vision.HolisticLandmarker;
using Landmark = Mediapipe.Tasks.Components.Containers.Landmark;
using NormalizedLandmark = Mediapipe.Tasks.Components.Containers.NormalizedLandmark;

namespace BoothSaber.Motion
{
    /// <summary>
    /// Google's MediaPipe Holistic tracker, through the MediaPipe Unity Plugin (github.com/homuler/MediaPipeUnityPlugin).
    /// It finds the body, zooms in on each wrist and measures 21 points of each hand there, so hands are also found
    /// 2 to 3 m from the camera and left and right are never guessed. Used from one background thread.
    /// </summary>
    sealed class HandAndBodyModel : IDisposable
    {
        public readonly Vector2[] Points = new Vector2[BodyMapper.Points];
        public readonly float[] Confidence = new float[BodyMapper.Points];
        public readonly HandPoints[] Hands = { new HandPoints(), new HandPoints() };

        // The picture belongs to us, so MediaPipe has nothing to free.
        static readonly ImageFrame.Deleter Keep = _ => { };

        readonly byte[] file;
        Holistic.HolisticLandmarker model;
        Holistic.HolisticLandmarkerResult result;
        IntPtr pixels;
        int capacity;
        long lastStamp;

        public HandAndBodyModel(byte[] modelFile)
        {
            file = modelFile;
            Open();
        }

        void Open()
        {
            result = default;
            model = Holistic.HolisticLandmarker.CreateFromOptions(new Holistic.HolisticLandmarkerOptions(
                new BaseOptions(BaseOptions.Delegate.CPU, modelAssetBuffer: file),
                RunningMode.VIDEO,
                minFaceDetectionConfidence: 0.99f,   // the face is not needed: this skips its 478 points
                minPoseDetectionConfidence: 0.5f,
                minPoseLandmarksConfidence: 0.5f,
                minHandLandmarksConfidence: 0.4f));  // a swinging hand is blurred
        }

        /// <summary>After an error MediaPipe refuses more pictures: start it again.</summary>
        public void Restart()
        {
            Close();
            Open();
        }

        /// <param name="picture">rows from the bottom up, as Unity gives them</param>
        /// <param name="topDown">the camera delivers rows from the top down instead</param>
        /// <returns>False = nobody there.</returns>
        public bool Track(Color32[] picture, int w, int h, bool topDown, long stamp)
        {
            int row = w * 4, size = row * h;
            if (capacity < size)
            {
                if (pixels != IntPtr.Zero) Marshal.FreeHGlobal(pixels);
                pixels = Marshal.AllocHGlobal(size);
                capacity = size;
            }
            var pin = GCHandle.Alloc(picture, GCHandleType.Pinned);
            try { CopyRows(pin.AddrOfPinnedObject(), pixels, row, h, !topDown); }
            finally { pin.Free(); }

            lastStamp = Math.Max(lastStamp + 1, stamp); // must always grow
            using var image = new Image(ImageFormat.Types.Format.Srgba, w, h, row, pixels, Keep);
            if (!model.TryDetectForVideo(image, lastStamp, ref result)) return false;

            var pose = result.poseLandmarks.landmarks;
            if (pose == null || pose.Count < BodyMapper.Points) return false;
            for (int i = 0; i < BodyMapper.Points; i++)
            {
                Points[i] = new Vector2(pose[i].x * w, (1f - pose[i].y) * h);
                Confidence[i] = Mathf.Min(pose[i].visibility ?? 1f, pose[i].presence ?? 1f);
            }
            Fill(Hands[0], result.leftHandLandmarks.landmarks, result.leftHandWorldLandmarks.landmarks, w, h);
            Fill(Hands[1], result.rightHandLandmarks.landmarks, result.rightHandWorldLandmarks.landmarks, w, h);
            return true;
        }

        static void Fill(HandPoints hand, List<NormalizedLandmark> p, List<Landmark> real, int w, int h)
        {
            hand.Seen = p != null && real != null && p.Count >= HandPoints.Count && real.Count >= HandPoints.Count;
            if (!hand.Seen) return;
            for (int i = 0; i < HandPoints.Count; i++)
            {
                hand.Picture[i] = new Vector2(p[i].x * w, (1f - p[i].y) * h);
                hand.Metres[i] = new Vector3(real[i].x, -real[i].y, real[i].z);
            }
        }

        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] static extern void Copy(IntPtr to, IntPtr from, UIntPtr bytes);

        static void CopyRows(IntPtr from, IntPtr to, int row, int rows, bool flip)
        {
            if (!flip) { Copy(to, from, (UIntPtr)(uint)(row * rows)); return; }
            for (int y = 0; y < rows; y++) Copy(IntPtr.Add(to, y * row), IntPtr.Add(from, (rows - 1 - y) * row), (UIntPtr)(uint)row);
        }

        void Close()
        {
            if (model == null) return;
            try { ((IDisposable)model).Dispose(); } catch (Exception) { } // repeats the error that made us close it
            model = null;
        }

        public void Dispose()
        {
            Close();
            if (pixels != IntPtr.Zero) Marshal.FreeHGlobal(pixels);
            pixels = IntPtr.Zero;
            capacity = 0;
        }
    }
}
