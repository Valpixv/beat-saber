using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace BoothSaber
{
    /// <summary>
    /// Controller poses/buttons/haptics through Unity's XR InputDevices API. Works with the Meta XR
    /// (Oculus/OpenXR) provider without compile-time dependencies on the Meta SDK.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class XRInputs : MonoBehaviour
    {
        public static bool Active => XRSettings.isDeviceActive;

        static readonly bool[] trig = new bool[2], trigPrev = new bool[2];
        static readonly bool[] grip = new bool[2], gripPrev = new bool[2];
        static readonly bool[] prim = new bool[2], primPrev = new bool[2];
        static readonly bool[] sec = new bool[2], secPrev = new bool[2];
        static readonly bool[] stick = new bool[2];
        static readonly float[] battery = { -1f, -1f };
        static readonly List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();

        static InputDevice Dev(int hand) => InputDevices.GetDeviceAtXRNode(hand == 0 ? XRNode.LeftHand : XRNode.RightHand);

        /// <summary>Press at 60 %, release at 40 %: a half-held trigger can't chatter into repeated clicks.</summary>
        public const float PressAt = 0.6f, ReleaseAt = 0.4f;
        public static bool Hysteresis(bool wasDown, float value) => wasDown ? value > ReleaseAt : value > PressAt;

        void Update()
        {
            for (int h = 0; h < 2; h++)
            {
                trigPrev[h] = trig[h]; gripPrev[h] = grip[h]; primPrev[h] = prim[h]; secPrev[h] = sec[h];
                var d = Dev(h);
                if (!d.isValid) { trig[h] = grip[h] = prim[h] = sec[h] = false; continue; }
                trig[h] = d.TryGetFeatureValue(CommonUsages.trigger, out float tv) ? Hysteresis(trigPrev[h], tv) : (d.TryGetFeatureValue(CommonUsages.triggerButton, out bool tb) && tb);
                grip[h] = d.TryGetFeatureValue(CommonUsages.grip, out float gv) ? Hysteresis(gripPrev[h], gv) : (d.TryGetFeatureValue(CommonUsages.gripButton, out bool gb) && gb);
                prim[h] = d.TryGetFeatureValue(CommonUsages.primaryButton, out bool pb) && pb;
                sec[h] = d.TryGetFeatureValue(CommonUsages.secondaryButton, out bool sb) && sb;
                stick[h] = d.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out bool sc) && sc;
                battery[h] = d.TryGetFeatureValue(CommonUsages.batteryLevel, out float bl) ? bl : -1f;
            }
        }

        public static bool TryPose(int hand, out Vector3 pos, out Quaternion rot)
        {
            var d = Dev(hand);
            pos = default; rot = Quaternion.identity;
            if (!d.isValid) return false;
            bool okP = d.TryGetFeatureValue(CommonUsages.devicePosition, out pos);
            bool okR = d.TryGetFeatureValue(CommonUsages.deviceRotation, out rot);
            return okP && okR;
        }

        public static bool Trigger(int hand) => trig[hand];
        public static bool TriggerDown(int hand) => trig[hand] && !trigPrev[hand];
        public static bool AnyTriggerDown => TriggerDown(0) || TriggerDown(1);
        public static bool Grip(int hand) => grip[hand];
        public static bool StickClick(int hand) => stick[hand];
        /// <summary>0-1, or -1 if the runtime doesn't report it.</summary>
        public static float Battery(int hand) => battery[hand];
        public static bool AnyInput => trig[0] || trig[1] || grip[0] || grip[1] || prim[0] || prim[1] || sec[0] || sec[1];
        public static bool PrimaryDown(int hand) => prim[hand] && !primPrev[hand];
        public static bool SecondaryDown(int hand) => sec[hand] && !secPrev[hand];

        public static void Haptic(int hand, float amplitude, float seconds)
        {
            var d = Dev(hand);
            if (d.isValid && d.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                d.SendHapticImpulse(0, Mathf.Clamp01(amplitude), seconds);
        }

        public static void SetFloorOrigin()
        {
            SubsystemManager.GetSubsystems(subsystems);
            foreach (var s in subsystems) s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
        }
    }
}
