using UnityEngine;

namespace BoothSaber
{
    /// <summary>Builds the camera rig: Meta rig (passthrough) when available, generic XR rig, or desktop camera.</summary>
    public class RigBuilder : MonoBehaviour
    {
        public Camera Cam { get; private set; }
        public Transform TrackingSpace { get; private set; }
        public bool IsXR { get; private set; }
        public bool PassthroughOn { get; private set; }
        public string Mode { get; private set; } = "desktop";

        public static readonly Vector3 DesktopEye = new Vector3(0f, 1.6f, -0.35f);
        /// <summary>Motion mode looks over the player's shoulder, so they see both of their sabers on the TV.</summary>
        static readonly Vector3 MotionEye = new Vector3(0f, 1.95f, -1.3f);

        /// <summary>The player's head in game space (not the camera, in Motion mode).</summary>
        public Vector3 HeadPosition => Game.Mode != BoothMode.Motion ? Cam.transform.position
            : XRPlatformHooks.BodyTracker != null && XRPlatformHooks.BodyTracker.PersonPresent ? XRPlatformHooks.BodyTracker.Head : new Vector3(0f, DesktopEye.y, 0f);

        public void Build(bool xr)
        {
            IsXR = xr;
            Camera cam = null;
            Transform space = null;
            if (xr && XRPlatformHooks.Platform != null && XRPlatformHooks.Platform.CreateRig(out cam, out space))
            {
                Mode = XRPlatformHooks.Platform.Name;
            }
            else
            {
                if (!xr) XRPlatformHooks.Platform?.PrepareDesktop();
                var root = new GameObject("Rig").transform;
                space = new GameObject("TrackingSpace").transform;
                space.SetParent(root, false);
                var head = new GameObject("Head");
                head.tag = "MainCamera";
                head.transform.SetParent(space, false);
                cam = head.AddComponent<Camera>();
                head.AddComponent<AudioListener>();
                if (xr)
                {
                    Mode = "xr-generic";
                    XRInputs.SetFloorOrigin();
                }
                else
                {
                    Mode = "desktop";
                    head.transform.localPosition = DesktopEye;
                    head.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
                    cam.fieldOfView = 70f;
                    if (Game.Mode == BoothMode.Motion) Mode = "motion";
                }
            }
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 60f;
            Cam = cam;
            TrackingSpace = space;
            if (Mode == "motion") LookFromMotion();
            SetPassthrough(Settings.Passthrough);
        }

        /// <summary>The TV view of Motion mode: over the player's shoulder.</summary>
        public void LookFromMotion()
        {
            Game.Mode = BoothMode.Motion;
            Cam.transform.localPosition = MotionEye;
            Cam.transform.localRotation = Quaternion.Euler(9f, 0f, 0f);
            Cam.fieldOfView = 60f;
            if (Game.Impact) Game.Impact.ViewChanged();
        }

        public bool PassthroughAvailable => IsXR && XRPlatformHooks.Platform != null && XRPlatformHooks.Platform.PassthroughAvailable;

        /// <summary>Passthrough (see the real booth) or the branded dark void.</summary>
        public void SetPassthrough(bool on)
        {
            PassthroughOn = on && PassthroughAvailable;
            if (XRPlatformHooks.Platform != null && IsXR) XRPlatformHooks.Platform.SetPassthrough(PassthroughOn);
            Cam.clearFlags = CameraClearFlags.SolidColor;
            var brand = Game.Brand != null ? Game.Brand.Active : null;
            Color voidCol = brand != null ? brand.voidColor : new Color(0.02f, 0.02f, 0.05f);
            Cam.backgroundColor = PassthroughOn ? new Color(0, 0, 0, 0) : voidCol;
            if (Game.Arena != null) Game.Arena.SetPassthrough(PassthroughOn);
        }

        /// <summary>
        /// Recenter: rotate/translate the rig root so the player's head sits at the origin facing +Z (down the lanes).
        /// Called at each countdown and from the operator menu. No-op on desktop.
        /// </summary>
        public void Recenter()
        {
            if (!IsXR || Cam == null || TrackingSpace == null) return;
            var root = TrackingSpace.parent != null ? TrackingSpace.parent : TrackingSpace;
            Vector3 headLocal = TrackingSpace.InverseTransformPoint(Cam.transform.position);
            Vector3 fwdLocal = TrackingSpace.InverseTransformDirection(Cam.transform.forward);
            fwdLocal.y = 0f;
            if (fwdLocal.sqrMagnitude < 1e-4f) return;
            float yaw = Mathf.Atan2(fwdLocal.x, fwdLocal.z) * Mathf.Rad2Deg;
            // Keep the TrackingSpace's own local pose; move the parent so the head ends up at (0, y, 0) facing +Z.
            Quaternion rot = Quaternion.Euler(0f, -yaw, 0f);
            Quaternion spaceRot = rot * Quaternion.Inverse(TrackingSpace.localRotation);
            root.rotation = spaceRot;
            Vector3 headWorld = root.rotation * (TrackingSpace.localRotation * headLocal + TrackingSpace.localPosition);
            root.position = new Vector3(-headWorld.x, 0f, -headWorld.z);
            foreach (var s in Game.Sabers) if (s) s.ResetHistory();
            Debug.Log($"[Rig] Recentered (yaw {yaw:0}°)");
        }

        public float HeadHeight
        {
            get
            {
                if (Cam == null) return 1.65f;
                float y = Cam.transform.position.y;
                return y < 0.8f || y > 2.3f ? 1.65f : y; // ignore nonsense (headset on the table)
            }
        }
    }
}
