using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace CardboardXR.Stereo
{
    // Places objects on real surfaces in 6DoF, in both VR and passthrough. A tap on a detected plane
    // (see PlacementSurface) anchors a copy of the object prefab there with ARCore. A tap on a placed
    // object removes it (see PlacedObject), and a carried one is anchored again where it's put down
    // (see Move). The anchors live in session space under this XR Origin,
    // which RoomBoundary moves with HeadPoseFusion's session-to-world pose, so the objects stay put in
    // the room. Leaving 6DoF stops ARCore, so the objects are hidden until it's back; if ARCore
    // restarts its session instead of resuming, it drops them. Only the ARAnchorManager destroys an
    // anchor's GameObject: it keeps updating the anchors it knows, so destroying one elsewhere breaks
    // it. Nothing deactivates one either, since a disabled ARAnchor removes itself from ARCore; the
    // placed objects under them are hidden instead. Put it on the XR Origin with the ARAnchorManager.
    public class AnchorPlacer : MonoBehaviour
    {
        const float k_StatusSeconds = 5f;
        // No new object is placed closer than this to an existing one's middle, in meters. On the
        // iPhone, reaching for a cube in passthrough, pinches that fell just short of it clicked the
        // table beside it and put new cubes there, next to the one being reached for. Placing objects
        // touching each other is rarely what anyone means. For a 10 cm cube, this leaves a gap of
        // about 8 cm around it.
        const float k_KeepApart = 0.15f;

        [SerializeField] HeadPoseFusion m_Fusion;
        [SerializeField] ARAnchorManager m_Anchors;
        [Tooltip("Placed at each anchor. Its pivot is its center, and it's lifted by half its height to sit on the surface.")]
        [SerializeField] GameObject m_ObjectPrefab;
        [Tooltip("Placing more than this many removes the oldest.")]
        [SerializeField] int m_MaxObjects = 10;

        // Each placed anchor, the object on it, where it was in session space when placed,
        // whether AnchorPlacer owns the object's lifetime (false for external lab furniture),
        // and an optional callback fired if an external anchor is later lost or detached.
        readonly List<(ARAnchor anchor, GameObject placed, Vector3 placedAt, bool ownsLifetime, System.Action<string> onLost)> m_Placed = new();
        int m_PlacedCount;
        readonly AnchorRequestGate m_RequestGate = new();
        const int k_PlaceKeyBase = -1;
        int m_PlaceKeyCounter;

        // Fired whenever an externally owned anchored object (e.g. Chemistry bench, Biology tray)
        // loses its ARCore anchor or is detached back to world-space fallback.
        public event System.Action<GameObject, string> ExternalAnchorDetached;

        /// <summary>
        /// Production anchor request lifecycle gate (Issue #5 / #19):
        /// tracks monotonic epoch + per-target ticket so any async TryAddAnchorAsync result
        /// arriving after tracking loss, 3DoF fallback, disable, or a newer request is rejected
        /// and discarded — never reporting false 6DoF anchor success.
        /// </summary>
        public sealed class AnchorRequestGate
        {
            long m_GateEpoch;
            long m_GateRequest;
            readonly Dictionary<int, long> m_ActiveTickets = new();

            public long Epoch => m_GateEpoch;
            public int PendingCount => m_ActiveTickets.Count;

            public void InvalidateAll()
            {
                ++m_GateEpoch;
                m_ActiveTickets.Clear();
            }

            public void Cancel(int targetKey) => m_ActiveTickets.Remove(targetKey);

            public (long epoch, long ticket) Begin(int targetKey)
            {
                long ticket = ++m_GateRequest;
                m_ActiveTickets[targetKey] = ticket;
                return (m_GateEpoch, ticket);
            }

            public bool TryCommit(
                int targetKey,
                long requestEpoch,
                long ticket,
                bool hostReady,
                bool worldAnchorsAvailable,
                bool targetActive,
                bool anchorSucceeded,
                bool anchorTracking)
            {
                if (!m_ActiveTickets.TryGetValue(targetKey, out var latest) || latest != ticket)
                    return false;
                m_ActiveTickets.Remove(targetKey);
                return requestEpoch == m_GateEpoch
                    && hostReady
                    && worldAnchorsAvailable
                    && targetActive
                    && anchorSucceeded
                    && anchorTracking;
            }
        }

        public AnchorRequestGate RequestGate => m_RequestGate;

        static int TargetKey(GameObject obj) => obj ? obj.GetEntityId().GetHashCode() : 0;

        void InvalidateRequests() => m_RequestGate.InvalidateAll();

        void DetachExternalAnchors(bool discardAnchors, string reason = "Tracking/mode changed")
        {
            for (int i = m_Placed.Count - 1; i >= 0; i--)
            {
                var entry = m_Placed[i];
                if (entry.ownsLifetime) continue;
                m_Placed.RemoveAt(i);
                if (entry.placed != null)
                    PlaceInWorldFallback(entry.placed.transform, new Pose(entry.placed.transform.position, entry.placed.transform.rotation));
                if (discardAnchors && entry.anchor != null)
                    Discard(m_Anchors, entry.anchor);
                entry.onLost?.Invoke(reason);
                ExternalAnchorDetached?.Invoke(entry.placed, reason);
            }
        }

        void OnDisable()
        {
            InvalidateRequests();
            DetachExternalAnchors(discardAnchors: true, reason: "AnchorPlacer disabled");
        }

        void OnDestroy()
        {
            InvalidateRequests();
            DetachExternalAnchors(discardAnchors: false, reason: "AnchorPlacer destroyed");
        }

        bool ManagerReady(ARAnchorManager manager) =>
            this && isActiveAndEnabled && manager && manager == m_Anchors &&
            manager.isActiveAndEnabled && manager.subsystem != null && m_Fusion;

        static void Discard(ARAnchorManager manager, ARAnchor anchor)
        {
            if (manager && manager.subsystem != null && anchor && !manager.TryRemoveAnchor(anchor))
                Debug.LogWarning("[Anchor] Could not remove stale anchor");
        }
        float m_NextStatus;

        // What a click on a surface places, so each demo can choose; null places nothing.
        public GameObject ObjectPrefab
        {
            get => m_ObjectPrefab;
            set => m_ObjectPrefab = value;
        }

        // Each newly placed object, once it's anchored.
        public event System.Action<GameObject> Placed;

        ARPlaneManager m_PlaneManager;
        ARPlaneManager PlaneManager => m_PlaneManager != null ? m_PlaneManager : (m_PlaneManager = GetComponent<ARPlaneManager>());

        public int ActiveAnchorCount => m_Placed.Count;

        public int ConfirmedHorizontalPlaneCount
        {
            get
            {
                var pm = PlaneManager;
                if (pm == null || !pm.enabled) return 0;
                int count = 0;
                foreach (var p in pm.trackables)
                {
                    if (p != null && p.trackingState == TrackingState.Tracking &&
                        p.alignment == PlaneAlignment.HorizontalUp)
                        count++;
                }
                return count;
            }
        }

        /// <summary>
        /// Result of checking whether a confirmed ARCore horizontal plane can physically support
        /// a lab furniture footprint without hanging over edges or falsely claiming 6DoF fit.
        /// </summary>
        public enum PlaneFootprintFit
        {
            NoConfirmedPlane = 0,
            PlaneTooSmall = 1,
            FitsBenchOnly = 2,
            FitsFullLab = 3,
        }

        public static PlaneFootprintFit EvaluatePlaneFootprintFit(
            bool hasConfirmedPlane,
            Vector2 planeSizeMeters,
            Vector2 benchFootprintMeters,
            Vector2 fullLabFootprintMeters)
        {
            if (!hasConfirmedPlane ||
                !float.IsFinite(planeSizeMeters.x) || !float.IsFinite(planeSizeMeters.y) ||
                planeSizeMeters.x <= 1e-3f || planeSizeMeters.y <= 1e-3f)
                return PlaneFootprintFit.NoConfirmedPlane;

            float pMajor = Mathf.Max(planeSizeMeters.x, planeSizeMeters.y);
            float pMinor = Mathf.Min(planeSizeMeters.x, planeSizeMeters.y);

            float fullMajor = Mathf.Max(fullLabFootprintMeters.x, fullLabFootprintMeters.y);
            float fullMinor = Mathf.Min(fullLabFootprintMeters.x, fullLabFootprintMeters.y);
            if (pMajor >= fullMajor && pMinor >= fullMinor)
                return PlaneFootprintFit.FitsFullLab;

            float benchMajor = Mathf.Max(benchFootprintMeters.x, benchFootprintMeters.y);
            float benchMinor = Mathf.Min(benchFootprintMeters.x, benchFootprintMeters.y);
            if (pMajor >= benchMajor && pMinor >= benchMinor)
                return PlaneFootprintFit.FitsBenchOnly;

            return PlaneFootprintFit.PlaneTooSmall;
        }

        public static bool IsPointInPolygon2D(Vector2 point, IReadOnlyList<Vector2> polygon, float boundaryEpsilon = 1e-4f)
        {
            if (polygon == null || polygon.Count < 3) return false;
            bool inside = false;
            int n = polygon.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 a = polygon[j];
                Vector2 b = polygon[i];
                // Treat points lying directly on a polygon edge (within epsilon) as inside.
                Vector2 ab = b - a;
                float abLenSq = ab.sqrMagnitude;
                if (abLenSq > 1e-10f)
                {
                    float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / abLenSq);
                    if (((a + ab * t) - point).sqrMagnitude <= boundaryEpsilon * boundaryEpsilon)
                        return true;
                }
                bool intersects = ((a.y > point.y) != (b.y > point.y)) &&
                                  (point.x < (b.x - a.x) * (point.y - a.y) / ((b.y - a.y) + 1e-12f) + a.x);
                if (intersects) inside = !inside;
            }
            return inside;
        }

        /// <summary>
        /// Checks whether an oriented rectangular footprint (defined in placement-local XZ) lies
        /// completely inside a confirmed horizontal plane's actual pose, dimensions, and optional
        /// ARPlane boundary polygon (in plane-local XZ). Prevents rotated or near-edge overhangs.
        /// </summary>
        public static bool IsOrientedFootprintInsidePlane(
            Vector3 placementWorldPos,
            Quaternion placementWorldRot,
            Vector2 footprintLocalCenterXZ,
            Vector2 footprintSizeMeters,
            Pose planePose,
            Vector2 planeSizeMeters,
            IReadOnlyList<Vector2> planeBoundaryLocalXZ = null)
        {
            if (!float.IsFinite(planeSizeMeters.x) || !float.IsFinite(planeSizeMeters.y) ||
                planeSizeMeters.x <= 1e-3f || planeSizeMeters.y <= 1e-3f ||
                footprintSizeMeters.x <= 0f || footprintSizeMeters.y <= 0f)
                return false;

            float hx = footprintSizeMeters.x * 0.5f;
            float hz = footprintSizeMeters.y * 0.5f;
            float cx = footprintLocalCenterXZ.x;
            float cz = footprintLocalCenterXZ.y;
            bool usePolygon = planeBoundaryLocalXZ != null && planeBoundaryLocalXZ.Count >= 3;
            float halfPlaneX = planeSizeMeters.x * 0.5f + 1e-4f;
            float halfPlaneZ = planeSizeMeters.y * 0.5f + 1e-4f;
            Quaternion invPlaneRot = Quaternion.Inverse(planePose.rotation);

            // Check center, 4 corners, and 4 edge midpoints so concave/notched boundaries cannot slice through an edge.
            Vector2[] sampleOffsets =
            {
                new(cx, cz),
                new(cx - hx, cz - hz), new(cx + hx, cz - hz),
                new(cx + hx, cz + hz), new(cx - hx, cz + hz),
                new(cx, cz - hz), new(cx + hx, cz),
                new(cx, cz + hz), new(cx - hx, cz),
            };

            for (int i = 0; i < sampleOffsets.Length; i++)
            {
                Vector3 worldPt = placementWorldPos + placementWorldRot * new Vector3(sampleOffsets[i].x, 0f, sampleOffsets[i].y);
                Vector3 localPt = invPlaneRot * (worldPt - planePose.position);
                var p2 = new Vector2(localPt.x, localPt.z);
                if (usePolygon)
                {
                    if (!IsPointInPolygon2D(p2, planeBoundaryLocalXZ))
                        return false;
                }
                else
                {
                    if (Mathf.Abs(p2.x) > halfPlaneX || Mathf.Abs(p2.y) > halfPlaneZ)
                        return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Evaluates Chemistry lab fit against an actual oriented ARPlane (pose + size + optional boundary polygon),
        /// checking the bench and both flanking cabinets in their true rotated world positions.
        /// </summary>
        public static PlaneFootprintFit EvaluateOrientedPlaneFootprintFit(
            bool hasConfirmedPlane,
            Pose placementPose,
            Vector2 benchFootprintMeters,
            Vector2 cabinetToolsCenterXZ,
            Vector2 cabinetReagentsCenterXZ,
            Vector2 cabinetFootprintMeters,
            Pose planePose,
            Vector2 planeSizeMeters,
            IReadOnlyList<Vector2> planeBoundaryLocalXZ = null)
        {
            if (!hasConfirmedPlane ||
                !float.IsFinite(planeSizeMeters.x) || !float.IsFinite(planeSizeMeters.y) ||
                planeSizeMeters.x <= 1e-3f || planeSizeMeters.y <= 1e-3f)
                return PlaneFootprintFit.NoConfirmedPlane;

            bool benchFits = IsOrientedFootprintInsidePlane(
                placementPose.position, placementPose.rotation,
                Vector2.zero, benchFootprintMeters,
                planePose, planeSizeMeters, planeBoundaryLocalXZ);
            if (!benchFits)
                return PlaneFootprintFit.PlaneTooSmall;

            bool toolsFits = IsOrientedFootprintInsidePlane(
                placementPose.position, placementPose.rotation,
                cabinetToolsCenterXZ, cabinetFootprintMeters,
                planePose, planeSizeMeters, planeBoundaryLocalXZ);
            bool reagentsFits = IsOrientedFootprintInsidePlane(
                placementPose.position, placementPose.rotation,
                cabinetReagentsCenterXZ, cabinetFootprintMeters,
                planePose, planeSizeMeters, planeBoundaryLocalXZ);

            return (toolsFits && reagentsFits)
                ? PlaneFootprintFit.FitsFullLab
                : PlaneFootprintFit.FitsBenchOnly;
        }

        /// <summary>
        /// ARFoundation-free overload for demo assemblies (e.g. Chemistry) that do not reference Unity.XR.ARFoundation.
        /// </summary>
        public bool TryGetBestHorizontalSurface(out Vector3 worldCenter, out Vector3 normal, out float areaSqMeters)
            => TryGetBestHorizontalSurface(out worldCenter, out normal, out _, out areaSqMeters);

        public bool TryGetBestHorizontalSurface(out Vector3 worldCenter, out Vector3 normal, out Vector2 sizeMeters, out float areaSqMeters)
        {
            if (TryGetBestHorizontalSurfaceWithBoundary(out var planePose, out sizeMeters, out _, out areaSqMeters))
            {
                worldCenter = planePose.position;
                normal = planePose.up;
                return true;
            }
            worldCenter = Vector3.zero;
            normal = Vector3.up;
            return false;
        }

        public bool TryGetBestHorizontalSurfaceWithBoundary(out Pose planePose, out Vector2 sizeMeters, out Vector2[] boundaryLocalXZ, out float areaSqMeters)
        {
            if (TryGetBestHorizontalPlane(out var plane, out var worldCenter, out _, out areaSqMeters) && plane != null)
            {
                planePose = new Pose(worldCenter, plane.transform.rotation);
                sizeMeters = plane.size;
                var b = plane.boundary;
                if (b.IsCreated && b.Length >= 3)
                {
                    // Convert ARPlane.boundary (relative to plane.transform.position) into planePose-local XZ
                    // centered at worldCenter so IsOrientedFootprintInsidePlane uses one consistent origin.
                    Vector3 centerOffsetLocal = Quaternion.Inverse(plane.transform.rotation) * (worldCenter - plane.transform.position);
                    boundaryLocalXZ = new Vector2[b.Length];
                    for (int i = 0; i < b.Length; i++)
                        boundaryLocalXZ[i] = new Vector2(b[i].x - centerOffsetLocal.x, b[i].y - centerOffsetLocal.z);
                }
                else
                {
                    boundaryLocalXZ = null;
                }
                return true;
            }
            planePose = Pose.identity;
            sizeMeters = Vector2.zero;
            boundaryLocalXZ = null;
            return false;
        }

        /// <summary>
        /// Real plane query API for #6 (Gemini) and #5 (Grap): finds the largest tracking horizontal-up
        /// plane (floor or tabletop) with real area/normal. Returns false if ARCore has not confirmed one.
        /// </summary>
        public bool TryGetBestHorizontalPlane(out ARPlane plane, out Vector3 worldCenter, out Vector3 normal, out float areaSqMeters)
        {
            plane = null;
            worldCenter = Vector3.zero;
            normal = Vector3.up;
            areaSqMeters = 0f;
            var pm = PlaneManager;
            if (pm == null || !pm.enabled || m_Fusion == null || !m_Fusion.WorldAnchorsAvailable)
                return false;

            foreach (var candidate in pm.trackables)
            {
                if (candidate == null || candidate.trackingState != TrackingState.Tracking) continue;
                if (candidate.alignment != PlaneAlignment.HorizontalUp) continue;
                float area = candidate.size.x * candidate.size.y;
                if (area > areaSqMeters)
                {
                    areaSqMeters = area;
                    plane = candidate;
                    worldCenter = candidate.center;
                    normal = candidate.normal.sqrMagnitude > 1e-4f ? candidate.normal.normalized : Vector3.up;
                }
            }
            return plane != null;
        }

        /// <summary>
        /// Raycasts confirmed ARPlane colliders so Chemistry/Biology labs can place benches on real surfaces.
        /// </summary>
        public bool TryRaycastConfirmedPlane(Ray worldRay, out ARPlane plane, out Vector3 hitPoint, out Vector3 normal, float maxDistance = 8f)
        {
            plane = null;
            hitPoint = Vector3.zero;
            normal = Vector3.up;
            if (m_Fusion == null || !m_Fusion.WorldAnchorsAvailable) return false;
            var hits = Physics.RaycastAll(worldRay, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].distance >= nearest) continue;
                var arPlane = hits[i].collider.GetComponentInParent<ARPlane>();
                if (arPlane == null || arPlane.trackingState != TrackingState.Tracking) continue;
                nearest = hits[i].distance;
                plane = arPlane;
                hitPoint = hits[i].point;
                normal = arPlane.normal.sqrMagnitude > 1e-4f ? arPlane.normal.normalized : hits[i].normal;
            }
            return plane != null;
        }

        /// <summary>
        /// Anchors an existing world-space lab object (e.g. Chemistry bench/cabinet) onto an ARCore anchor
        /// under XR Origin when 6DoF anchors are available. When ARCore is unavailable, honestly places it
        /// in world space (NEVER parented to the head camera) and reports anchored=false.
        /// </summary>
        public async void AnchorExistingObjectAsync(GameObject worldObject, Vector3 surfacePoint, Vector3 surfaceNormal,
            System.Action<bool, string> onDone = null, bool faceAwayFromHead = false, System.Action<string> onLost = null)
        {
            if (worldObject == null)
            {
                onDone?.Invoke(false, "Null target");
                return;
            }

            var headPos = m_Fusion != null ? m_Fusion.transform.position : Vector3.zero;
            var pose = PlacementPose(surfacePoint, surfaceNormal, headPos, faceAwayFromHead);

            var manager = m_Anchors;
            int targetKey = TargetKey(worldObject);
            m_RequestGate.Cancel(targetKey);
            if (!isActiveAndEnabled || !worldObject.activeInHierarchy || m_Placed.Exists(entry => entry.placed == worldObject))
            {
                onDone?.Invoke(false, "Inactive or already anchored");
                return;
            }
            if (ManagerReady(manager) && m_Fusion.WorldAnchorsAvailable)
            {
                var (epoch, ticket) = m_RequestGate.Begin(targetKey);
                var result = await manager.TryAddAnchorAsync(pose);
                bool anchorOk = result.status.IsSuccess() && result.value != null;
                bool anchorTracking = anchorOk && result.value.trackingState == TrackingState.Tracking;
                bool hostReady = ManagerReady(manager);
                bool worldOk = hostReady && m_Fusion.WorldAnchorsAvailable;
                bool targetActive = worldObject && worldObject.activeInHierarchy;
                if (!m_RequestGate.TryCommit(targetKey, epoch, ticket, hostReady, worldOk, targetActive, anchorOk, anchorTracking))
                {
                    if (anchorOk) Discard(manager, result.value);
                    onDone?.Invoke(false, "Anchor cancelled or tracking unavailable");
                    return;
                }
                var anchor = result.value;
                worldObject.transform.SetParent(anchor.transform, worldPositionStays: false);
                worldObject.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                m_Placed.Add((anchor, worldObject, InSession(pose.position), false, onLost));
                Debug.Log($"[Anchor] World object '{worldObject.name}' anchored via ARCore at {surfacePoint}");
                onDone?.Invoke(true, "6DoF · ARCore Anchor");
                return;
            }

            // Honest non-ARCore world-space placement: root stays in world space (never camera-parented).
            PlaceInWorldFallback(worldObject.transform, pose);
            Debug.LogWarning($"[Anchor] World object '{worldObject.name}' placed via world-space fallback (no ARCore anchor)");
            onDone?.Invoke(false, "Fallback · World-space (no ARCore anchor)");
        }

        public static void PlaceInWorldFallback(Transform worldObject, Pose worldPose)
        {
            if (worldObject == null) return;
            worldObject.SetParent(null, worldPositionStays: true);
            worldObject.SetPositionAndRotation(worldPose.position, worldPose.rotation);
        }

        public string GetPlaneAnchorSummary()
        {
            bool arReady = m_Fusion != null && m_Fusion.WorldAnchorsAvailable;
            string modeLabel = m_Fusion != null ? m_Fusion.TrackingModeLabel : "3DoF · Không có ARCore";
            return $"{modeLabel} | Planes:{ConfirmedHorizontalPlaneCount} Anchors:{m_Placed.Count} 6DoF:{(arReady ? "ON" : "OFF")}";
        }

        void Update()
        {
            var sixDof = m_Fusion.CurrentMode == HeadPoseFusion.Mode.SixDof;
            if (!m_Fusion.WorldAnchorsAvailable) InvalidateRequests();
            if (m_Anchors.enabled != sixDof)
            {
                // Detach external lab objects and discard their anchors BEFORE disabling ARAnchorManager.
                if (!sixDof) DetachExternalAnchors(discardAnchors: true, reason: "Left 6DoF mode");
                m_Anchors.enabled = sixDof;
                for (int i = m_Placed.Count - 1; i >= 0; i--)
                {
                    var entry = m_Placed[i];
                    if (entry.placed != null) entry.placed.SetActive(sixDof);
                }
            }

            // ARCore can drop an anchor, which destroys its GameObject. Detach external objects and notify callers.
            for (int i = m_Placed.Count - 1; i >= 0; i--)
            {
                var entry = m_Placed[i];
                if (entry.anchor == null)
                {
                    m_Placed.RemoveAt(i);
                    if (!entry.ownsLifetime)
                    {
                        if (entry.placed != null)
                            PlaceInWorldFallback(entry.placed.transform, new Pose(entry.placed.transform.position, entry.placed.transform.rotation));
                        entry.onLost?.Invoke("ARCore dropped anchor");
                        ExternalAnchorDetached?.Invoke(entry.placed, "ARCore dropped anchor");
                    }
                }
                else if (!entry.ownsLifetime && entry.anchor.trackingState == TrackingState.None)
                {
                    m_Placed.RemoveAt(i);
                    if (entry.placed != null)
                        PlaceInWorldFallback(entry.placed.transform, new Pose(entry.placed.transform.position, entry.placed.transform.rotation));
                    Discard(m_Anchors, entry.anchor);
                    entry.onLost?.Invoke("Anchor tracking lost");
                    ExternalAnchorDetached?.Invoke(entry.placed, "Anchor tracking lost");
                }
            }
            if (!sixDof || m_Placed.Count == 0 || Time.unscaledTime < m_NextStatus)
                return;
            m_NextStatus = Time.unscaledTime + k_StatusSeconds;
            LogStatus();
        }

        // Anchors a new object on the plane at a world point. The anchor isn't attached to the plane:
        // AR Foundation parents a plane-attached anchor to the plane's GameObject, and destroys it
        // with the plane when ARCore merges or drops the plane.
        public async void Place(ARPlane plane, Vector3 point)
        {
            if (!m_Fusion.WorldAnchorsAvailable || m_ObjectPrefab == null || !m_Anchors.enabled || m_Anchors.subsystem == null)
                return;
            if (TryFindNearby(point, out var nearby, out var distance))
            {
                Debug.Log($"[Anchor] Not placing {distance * 100f:F0} cm from {nearby.name}: a pinch there is " +
                          "more likely a grab that missed");
                return;
            }

            var head = m_Fusion.transform.position;
            var pose = PlacementPose(point, plane.normal, head);
            var alignment = plane.alignment;
            var placedAt = InSession(pose.position);
            var manager = m_Anchors;
            var prefab = m_ObjectPrefab;
            int placeKey = k_PlaceKeyBase - (++m_PlaceKeyCounter);
            var (epoch, ticket) = m_RequestGate.Begin(placeKey);
            var result = await manager.TryAddAnchorAsync(pose);
            bool anchorOk = result.status.IsSuccess() && result.value != null;
            bool anchorTracking = anchorOk && result.value.trackingState == TrackingState.Tracking;
            bool hostReady = ManagerReady(manager) && plane && plane.trackingState == TrackingState.Tracking && prefab == m_ObjectPrefab;
            bool worldOk = hostReady && m_Fusion.WorldAnchorsAvailable;
            if (!m_RequestGate.TryCommit(placeKey, epoch, ticket, hostReady, worldOk, m_ObjectPrefab != null, anchorOk, anchorTracking))
            {
                if (anchorOk) Discard(manager, result.value);
                if (!result.status.IsSuccess())
                    Debug.LogWarning($"[Anchor] ARCore didn't add an anchor on the {alignment} plane: {result.status}");
                return;
            }

            var anchor = result.value;
            var placed = Instantiate(m_ObjectPrefab, anchor.transform);
            placed.name = $"Placed {++m_PlacedCount}";
            placed.transform.SetLocalPositionAndRotation(Vector3.up * (placed.transform.localScale.y / 2f), Quaternion.identity);
            m_Placed.Add((anchor, placed, placedAt, true, null));
            Debug.Log($"[Anchor] {placed.name} on a {alignment} plane {Vector3.Distance(head, point):F2} m away; " +
                      $"{m_Placed.Count} placed");
            Placed?.Invoke(placed);
            if (m_Placed.Count > m_MaxObjects)
                Remove(m_Placed[0].anchor);
        }

        // The placed object whose middle is nearest a world point, if one is within k_KeepApart.
        bool TryFindNearby(Vector3 point, out GameObject nearby, out float distance)
        {
            nearby = null;
            distance = float.PositiveInfinity;
            foreach (var (_, placed, _, _, _) in m_Placed)
            {
                if (placed == null)
                    continue;
                var d = Vector3.Distance(point, placed.transform.position);
                if (d < distance)
                {
                    distance = d;
                    nearby = placed;
                }
            }
            return distance < k_KeepApart;
        }

        // Anchors a placed object again at a new world pose, after it's been carried there: a new
        // anchor at the pose takes the object, keeping where it is, and then the old anchor goes.
        public async void Move(GameObject placed, Pose pose)
        {
            if (!m_Fusion.WorldAnchorsAvailable || !m_Anchors.enabled || m_Anchors.subsystem == null || m_Placed.FindIndex(entry => entry.placed == placed) < 0)
                return;

            if (!placed) return;
            var manager = m_Anchors;
            int targetKey = TargetKey(placed);
            var (epoch, ticket) = m_RequestGate.Begin(targetKey);
            var result = await manager.TryAddAnchorAsync(pose);
            var index = m_Placed.FindIndex(entry => entry.placed == placed);
            bool anchorOk = result.status.IsSuccess() && result.value != null;
            bool anchorTracking = anchorOk && result.value.trackingState == TrackingState.Tracking;
            bool hostReady = ManagerReady(manager) && index >= 0;
            bool worldOk = hostReady && m_Fusion.WorldAnchorsAvailable;
            bool targetActive = placed && placed.activeInHierarchy;
            if (!m_RequestGate.TryCommit(targetKey, epoch, ticket, hostReady, worldOk, targetActive, anchorOk, anchorTracking))
            {
                if (anchorOk) Discard(manager, result.value);
                if (!result.status.IsSuccess())
                    Debug.LogWarning($"[Anchor] ARCore didn't anchor {placed.name} where it was put down: {result.status}");
                return;
            }

            var oldAnchor = m_Placed[index].anchor;
            var owns = m_Placed[index].ownsLifetime;
            var onLost = m_Placed[index].onLost;
            placed.transform.SetParent(result.value.transform, worldPositionStays: true);
            m_Placed[index] = (result.value, placed, InSession(pose.position), owns, onLost);
            if (oldAnchor != null && !m_Anchors.TryRemoveAnchor(oldAnchor))
                Debug.LogWarning($"[Anchor] ARCore didn't remove {placed.name}'s old anchor");
            Debug.Log($"[Anchor] Anchored {placed.name} again where it was put down");
        }

        public void Remove(ARAnchor anchor)
        {
            var index = m_Placed.FindIndex(entry => entry.anchor == anchor);
            if (index < 0)
                return;

            var placed = m_Placed[index].placed;
            var owns = m_Placed[index].ownsLifetime;
            var onLost = m_Placed[index].onLost;
            m_Placed.RemoveAt(index);
            // Hidden now for owned prefabs; external lab objects detach safely back to world space and notify callers.
            if (placed != null)
            {
                if (owns) placed.SetActive(false);
                else PlaceInWorldFallback(placed.transform, new Pose(placed.transform.position, placed.transform.rotation));
            }
            if (!owns)
            {
                onLost?.Invoke("Anchor removed");
                ExternalAnchorDetached?.Invoke(placed, "Anchor removed");
            }
            if (m_Anchors.enabled && m_Anchors.TryRemoveAnchor(anchor))
                Debug.Log($"[Anchor] Removed one; {m_Placed.Count} placed");
            else
                Debug.LogWarning($"[Anchor] ARCore didn't remove an anchor, so it stays hidden; {m_Placed.Count} placed");
        }

        // Removes every placed object, when leaving a demo.
        public void RemoveAll()
        {
            InvalidateRequests();
            if (m_Placed.Count == 0)
                return;
            Debug.Log($"[Anchor] Removing all {m_Placed.Count}");
            for (var i = m_Placed.Count - 1; i >= 0; i--)
                Remove(m_Placed[i].anchor);
        }

        // How many anchors ARCore is tracking, and how far it has moved them in session space since
        // they were placed, which shows how much it corrects its map.
        void LogStatus()
        {
            var tracking = 0;
            var moved = 0f;
            // Whether each object's collider is where the object is, for the gaze to hit it.
            var colliderOffset = 0f;
            var withoutCollider = 0;
            foreach (var (anchor, placed, placedAt, _, _) in m_Placed)
            {
                if (anchor.trackingState == TrackingState.Tracking)
                    tracking++;
                moved = Mathf.Max(moved, Vector3.Distance(InSession(anchor.transform.position), placedAt));
                if (placed != null && placed.activeInHierarchy && placed.TryGetComponent<Collider>(out var collider) && collider.enabled)
                    colliderOffset = Mathf.Max(colliderOffset, Vector3.Distance(collider.bounds.center, placed.transform.position));
                else
                    withoutCollider++;
            }
            Debug.Log($"[Anchor] {m_Placed.Count} placed, {tracking} tracking; ARCore moved them up to {moved * 100f:F1} cm since placing; " +
                      $"colliders up to {colliderOffset * 100f:F1} cm off, {withoutCollider} without one");
        }

        // A world point in ARCore's session space. The trackables parent sits on this XR Origin with no
        // offset. An anchor's own local position won't do, since an anchor attached to a plane is
        // parented to the plane.
        Vector3 InSession(Vector3 world) => transform.InverseTransformPoint(world);

        // A pose at the point with up along the surface normal, facing the head (or away from it for furniture whose front is -Z).
        public static Pose PlacementPose(Vector3 point, Vector3 normal, Vector3 head, bool faceAwayFromHead = false)
        {
            var up = normal.normalized;
            var facing = Vector3.ProjectOnPlane(faceAwayFromHead ? (point - head) : (head - point), up);
            // Straight above or below the head, any direction along the surface will do.
            if (facing.sqrMagnitude < 1e-6f)
                facing = Vector3.ProjectOnPlane(Vector3.forward, up);
            if (facing.sqrMagnitude < 1e-6f)
                facing = Vector3.ProjectOnPlane(Vector3.right, up);
            return new Pose(point, Quaternion.LookRotation(facing.normalized, up));
        }
    }
}
