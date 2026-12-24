#if META_XR_SDK && META_MRUK
using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace BoothSaber.MetaXR
{
    /// <summary>
    /// Free floor beside the player, from Meta's Mixed Reality Utility Kit (room scan: walls + furniture), falling back
    /// to the Guardian boundary from the Core SDK. Created with the camera rig. World lock is off: this game places
    /// content relative to the player (recentered every run), not to the room, and world lock would override recenter.
    /// <para>
    /// MRUK places rooms from the device's stage pose. Because recenter moves the rig, the room may be expressed in
    /// Unity world or in tracking-space coordinates; each measurement checks which frame actually contains the head.
    /// </para>
    /// </summary>
    public class MetaPlaySpace : IPlaySpaceProvider
    {
        const float MaxRay = 3f;
        static readonly float[] Heights = { 0.5f, 0.9f, 1.4f }; // knee, hip, shoulder: tables and chairs both count

        readonly Transform trackingSpace;
        readonly MRUK mruk;
        EffectMesh debugMesh;
        bool loadRequested, debugVisible;
        string status = "room scan: loading";

        public MetaPlaySpace(Transform trackingSpace)
        {
            this.trackingSpace = trackingSpace;
            var go = new GameObject("MRUK");
            Object.DontDestroyOnLoad(go);
            mruk = go.AddComponent<MRUK>();
            mruk.EnableWorldLock = false;
            if (mruk.SceneSettings != null) mruk.SceneSettings.LoadSceneOnStartup = false;
            mruk.RegisterSceneLoadedCallback(OnSceneLoaded);

            // Scene data needs the USE_SCENE permission (declared in the manifest by MetaSetup).
            if (OVRPermissionsRequester.IsPermissionGranted(OVRPermissionsRequester.Permission.Scene)) Load();
            else
            {
                status = "room scan: waiting for permission";
                OVRPermissionsRequester.PermissionGranted += id => { if (id == OVRPermissionsRequester.GetPermissionId(OVRPermissionsRequester.Permission.Scene)) Load(); };
                OVRPermissionsRequester.Request(new[] { OVRPermissionsRequester.Permission.Scene });
            }
        }

        async void Load()
        {
            if (loadRequested) return;
            loadRequested = true;
            status = "room scan: loading";
            try
            {
                // Never pop Space Setup in front of a visitor; the operator runs it once while setting up the booth.
                var result = await mruk.LoadSceneFromDevice(requestSceneCaptureIfNoDataFound: false);
                if (result != MRUK.LoadDeviceResult.Success) status = "no room scan (" + result + "): Guardian only. Run Space Setup at the booth.";
            }
            catch (System.Exception ex)
            {
                status = "room scan failed: Guardian only";
                Debug.LogWarning("[MetaPlaySpace] " + ex.Message);
            }
        }

        void OnSceneLoaded()
        {
            var room = mruk.GetCurrentRoom();
            if (room == null) { status = "no room scan: Guardian only. Run Space Setup at the booth."; return; }
            int furniture = 0;
            foreach (var a in room.Anchors) if (a.VolumeBounds.HasValue) furniture++;
            status = $"room scan: {furniture} furniture item(s)";
            if (debugVisible) SetDebugVisible(true);
        }

        public string Status => status;

        public void SetDebugVisible(bool on)
        {
            debugVisible = on;
            if (mruk.GetCurrentRoom() == null) return;
            if (debugMesh == null)
            {
                // Meta's EffectMesh draws the scanned furniture; we only pick the labels and a see-through material.
                var go = new GameObject("RoomScanPreview");
                debugMesh = go.AddComponent<EffectMesh>();
                debugMesh.SpawnOnStart = MRUK.RoomFilter.None;
                debugMesh.Labels = MRUKAnchor.SceneLabels.TABLE | MRUKAnchor.SceneLabels.COUCH | MRUKAnchor.SceneLabels.OTHER |
                                   MRUKAnchor.SceneLabels.STORAGE | MRUKAnchor.SceneLabels.BED | MRUKAnchor.SceneLabels.SCREEN |
                                   MRUKAnchor.SceneLabels.LAMP | MRUKAnchor.SceneLabels.PLANT | MRUKAnchor.SceneLabels.WALL_FACE;
                var m = Assets.MakeTransparent("BS_RoomScan", new Color(1f, 0.6f, 0.1f, 0.35f));
                debugMesh.MeshMaterial = m;
                debugMesh.CreateMesh();
            }
            debugMesh.HideMesh = !on;
        }

        public bool TryMeasure(Vector3 headWorld, Vector3 rightWorld, out WallSpace space)
        {
            space = null;
            var room = mruk.GetCurrentRoom();
            if (room != null && MeasureRoom(room, headWorld, rightWorld, out space)) return true;
            return MeasureGuardian(headWorld, rightWorld, out space);
        }

        bool MeasureRoom(MRUKRoom room, Vector3 headWorld, Vector3 rightWorld, out WallSpace space)
        {
            space = null;
            Vector3 headTs = trackingSpace.InverseTransformPoint(headWorld);
            Vector3 rightTs = trackingSpace.InverseTransformDirection(rightWorld);
            bool inWorld = room.IsPositionInRoom(headWorld, false);
            bool inTs = room.IsPositionInRoom(headTs, false);
            if (!inWorld && !inTs) return false; // standing outside the scanned room: the scan is stale
            bool useTs = inTs && !inWorld;
            Vector3 head = useTs ? headTs : headWorld;
            Vector3 right = (useTs ? rightTs : rightWorld);
            right.y = 0f;
            right.Normalize();
            float floorY = room.FloorAnchors != null && room.FloorAnchors.Count > 0 ? room.FloorAnchors[0].transform.position.y : 0f;

            float left = MaxRay, rightFree = MaxRay;
            string leftLabel = null, rightLabel = null;
            foreach (float h in Heights)
            {
                var origin = new Vector3(head.x, floorY + h, head.z);
                Cast(room, origin, -right, ref left, ref leftLabel);
                Cast(room, origin, right, ref rightFree, ref rightLabel);
            }
            space = new WallSpace { freeLeft = left, freeRight = rightFree, source = "room scan" };
            var notes = new List<string>(2);
            if (leftLabel != null && left < WallSpace.OneLaneFree + 0.3f) notes.Add(leftLabel + " on left");
            if (rightLabel != null && rightFree < WallSpace.OneLaneFree + 0.3f) notes.Add(rightLabel + " on right");
            space.blockedNote = string.Join(", ", notes);
            return true;
        }

        static void Cast(MRUKRoom room, Vector3 origin, Vector3 dir, ref float best, ref string label)
        {
            if (room.Raycast(new Ray(origin, dir), MaxRay, out RaycastHit hit, out MRUKAnchor anchor) && hit.distance < best)
            {
                best = hit.distance;
                label = anchor != null ? anchor.Label.ToString().Replace("_FACE", "").Replace('_', ' ') : "obstacle";
            }
        }

        /// <summary>
        /// Guardian fallback. OVRBoundary's OuterBoundary is deprecated under OpenXR, so this uses the OpenXR stage
        /// bounds through Unity's XRInputSubsystem (the Guardian rectangle on Quest), then tries OVRBoundary for older runtimes.
        /// </summary>
        bool MeasureGuardian(Vector3 headWorld, Vector3 rightWorld, out WallSpace space)
        {
            space = null;
            var pts = new List<Vector3>();
            var subsystems = new List<UnityEngine.XR.XRInputSubsystem>();
            SubsystemManager.GetSubsystems(subsystems);
            foreach (var ss in subsystems)
                if (ss.running && ss.TryGetBoundaryPoints(pts) && pts.Count >= 3) break;
            if (pts.Count < 3)
            {
                try
                {
#pragma warning disable CS0618
                    if (OVRManager.boundary != null && OVRManager.boundary.GetConfigured())
                    {
                        var g = OVRManager.boundary.GetGeometry(OVRBoundary.BoundaryType.OuterBoundary);
                        if (g != null) pts.AddRange(g);
                    }
#pragma warning restore CS0618
                }
                catch { }
            }
            if (pts.Count < 3) return false;
            // Boundary points are in tracking space.
            Vector3 h = trackingSpace.InverseTransformPoint(headWorld);
            Vector3 r = trackingSpace.InverseTransformDirection(rightWorld);
            var o = new Vector2(h.x, h.z);
            var d = new Vector2(r.x, r.z).normalized;
            var arr = pts.ToArray();
            space = new WallSpace { freeLeft = RayToPolygon(o, -d, arr), freeRight = RayToPolygon(o, d, arr), source = "Guardian" };
            return true;
        }

        /// <summary>Distance from o along d to the first polygon edge (MaxRay if none).</summary>
        static float RayToPolygon(Vector2 o, Vector2 d, Vector3[] pts)
        {
            float best = MaxRay;
            for (int i = 0; i < pts.Length; i++)
            {
                var a = new Vector2(pts[i].x, pts[i].z);
                var b = new Vector2(pts[(i + 1) % pts.Length].x, pts[(i + 1) % pts.Length].z);
                var e = b - a;
                float den = d.x * e.y - d.y * e.x;
                if (Mathf.Abs(den) < 1e-6f) continue;
                var ao = a - o;
                float t = (ao.x * e.y - ao.y * e.x) / den;
                float u = (ao.x * d.y - ao.y * d.x) / den;
                if (t >= 0f && u >= 0f && u <= 1f && t < best) best = t;
            }
            return best;
        }
    }
}
#endif
