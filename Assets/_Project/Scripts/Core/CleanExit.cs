#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.XR;

namespace BoothSaber
{
    /// <summary>
    /// Ends the Windows game as soon as it has finished. Unity 6000.6's own cleanup crashes after that (in
    /// PlatformAccessibilityManager::NotifyUIADestroy) when another program, such as a screen reader, has read the window.
    /// Scores and settings are written when they change, so nothing is waiting to be saved here.
    /// </summary>
    static class CleanExit
    {
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            if (Application.isBatchMode) AudioListener.volume = 0f; // checks without a window are silent too
            // The automatic checks end by themselves and report through their own exit code.
            if (CommandLine.Has("-playtest")) return;
            Application.quitting += () =>
            {
                if (XRSettings.isDeviceActive) return; // a headset has to be signed off properly
                XRPlatformHooks.BodyTracker?.CloseCamera();
                Debug.Log("[Exit] Closed");
                TerminateProcess(GetCurrentProcess(), 0);
            };
        }
    }
}
#endif
