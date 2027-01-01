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
        // No new object is placed closer than this to an existing one's middle, in meters.
        const float k_KeepApart = 0.15f;
        public const float AnchorReuseRadiusMeters = 0.25f;
        public const float AnchorReuseMaxNormalDeg = 8f;

        [SerializeField] HeadPoseFusion m_Fusion;
        [SerializeField] ARAnchorManager m_Anchors;
        [Tooltip("Placed at each anchor. Its pivot is its center, and it's lifted by half its height to sit on the surface.")]
        [SerializeField] GameObject m_ObjectPrefab;
        [Tooltip("Placing more than this many removes the oldest.")]
        [SerializeField] int m_MaxObjects = 10;

        public interface IAsyncAnchorBackend
        {
            bool IsReady { get; }
            bool WorldAnchorsAvailable { get; }
            bool TryGetSupportPlaneSnapshot(out PlaneValidationSnapshot snapshot);
            System.Threading.Tasks.Task<(bool succeeded, bool tracking, Transform anchorTransform, ARAnchor nativeAnchor)> TryCreateAnchorAsync(Pose pose);
            bool IsAnchorTracking(Transform anchorTransform, ARAnchor nativeAnchor);
            void ReleaseAnchor(Transform anchorTransform, ARAnchor nativeAnchor);
        }

        IAsyncAnchorBackend m_TestBackend;
        public void SetTestBackend(IAsyncAnchorBackend backend) => m_TestBackend = backend;

        // Each placed anchor (native + transform + support plane ID), the object on it, where it was in session space,
        // whether AnchorPlacer owns the object's lifetime (false for external lab furniture), and optional loss callback.
        readonly List<(ARAnchor anchor, Transform anchorTransform, string supportPlaneId, GameObject placed, Vector3 placedAt, bool ownsLifetime, System.Action<string> onLost)> m_Placed = new();
        int m_PlacedCount;
        readonly AnchorRequestGate m_RequestGate = new();
        const int k_PlaceKeyBase = -1;
        int m_PlaceKeyCounter;

        // Fired whenever an externally owned anchored object (e.g. Chemistry bench, Biology tray)
        // loses its ARCore anchor or is detached back to world-space fallback.
        public event System.Action<GameObject, string> ExternalAnchorDetached;

        public int ReusedAnchorCount { get; private set; }
        public int ReleasedAnchorCount { get; private set; }

        public int ActiveUniqueAnchorCount
        {
            get
            {
                int unique = 0;
                for (int i = 0; i < m_Placed.Count; i++)
                {
                    var tf = m_Placed[i].anchorTransform;
                    var na = m_Placed[i].anchor;
                    if (tf == null && na == null) continue;
                    bool seen = false;
                    for (int j = 0; j < i; j++)
                    {
                        if ((tf != null && m_Placed[j].anchorTransform == tf) ||
                            (na != null && m_Placed[j].anchor == na))
                        { seen = true; break; }
                    }
                    if (!seen) unique++;
                }
                return unique;
            }
        }

        bool IsAnchorReferenced(ARAnchor anchor) => anchor != null && IsAnchorHostReferenced(anchor.transform, anchor);

        bool IsAnchorHostReferenced(Transform anchorTransform, ARAnchor nativeAnchor)
        {
            if (anchorTransform == null && nativeAnchor == null) return false;
            for (int i = 0; i < m_Placed.Count; i++)
            {
                if (anchorTransform != null && m_Placed[i].anchorTransform == anchorTransform) return true;
                if (nativeAnchor != null && m_Placed[i].anchor == nativeAnchor) return true;
            }
            return false;
        }

        void DiscardIfUnreferenced(ARAnchorManager manager, ARAnchor anchor)
            => ReleaseAnchorHostIfUnreferenced(manager, anchor ? anchor.transform : null, anchor);

        void ReleaseAnchorHostIfUnreferenced(ARAnchorManager manager, Transform anchorTransform, ARAnchor nativeAnchor)
        {
            if ((anchorTransform == null && nativeAnchor == null) || IsAnchorHostReferenced(anchorTransform, nativeAnchor))
                return;
            ReleasedAnchorCount++;
            if (m_TestBackend != null)
                m_TestBackend.ReleaseAnchor(anchorTransform, nativeAnchor);
            else
                Discard(manager, nativeAnchor);
        }

        public static bool CanReuseAnchorPose(
            Pose existingAnchorPose,
            bool existingTracking,
            Pose requestedPose,
            float maxRadiusMeters = AnchorReuseRadiusMeters,
            float maxNormalAngleDeg = AnchorReuseMaxNormalDeg)
        {
            if (!existingTracking) return false;
            if (Vector3.Distance(existingAnchorPose.position, requestedPose.position) > maxRadiusMeters)
                return false;
            return Vector3.Angle(existingAnchorPose.up, requestedPose.up) <= maxNormalAngleDeg;
        }

        bool IsEntryAnchorTracking(Transform anchorTransform, ARAnchor nativeAnchor)
        {
            if (m_TestBackend != null)
                return m_TestBackend.IsAnchorTracking(anchorTransform, nativeAnchor);
            return nativeAnchor != null && nativeAnchor.trackingState == TrackingState.Tracking;
        }

        bool TryFindReusableAnchorHost(
            Pose requestedPose,
            string requiredPlaneId,
            string subsumedByPlaneId,
            out Transform reusableTransform,
            out ARAnchor reusableNative)
        {
            reusableTransform = null;
            reusableNative = null;
            float bestDist = float.PositiveInfinity;
            for (int i = 0; i < m_Placed.Count; i++)
            {
                var entry = m_Placed[i];
                var tf = entry.anchorTransform != null ? entry.anchorTransform : (entry.anchor != null ? entry.anchor.transform : null);
                if (tf == null) continue;

                // Require same valid support plane before reusing an anchor (Codex #8171013756).
                if (!string.IsNullOrEmpty(requiredPlaneId))
                {
                    bool samePlane = string.Equals(entry.supportPlaneId, requiredPlaneId, System.StringComparison.Ordinal) ||
                                     (!string.IsNullOrEmpty(subsumedByPlaneId) && string.Equals(entry.supportPlaneId, subsumedByPlaneId, System.StringComparison.Ordinal));
                    if (!samePlane) continue;
                }

                var candidatePose = new Pose(tf.position, tf.rotation);
                bool tracking = IsEntryAnchorTracking(tf, entry.anchor);
                if (!CanReuseAnchorPose(candidatePose, tracking, requestedPose)) continue;
                float d = Vector3.Distance(candidatePose.position, requestedPose.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    reusableTransform = tf;
                    reusableNative = entry.anchor;
                }
            }
            return reusableTransform != null;
        }

        public static bool IsParentedToCameraHierarchy(Transform target, Transform explicitHeadOrCamera = null)
        {
            if (target == null) return false;
            for (var current = target.parent; current != null; current = current.parent)
            {
                if (explicitHeadOrCamera != null && current == explicitHeadOrCamera) return true;
                if (current.TryGetComponent<Camera>(out _)) return true;
            }
            return false;
        }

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
            readonly Dictionary<int, long> m_LatestIssued = new();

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
                m_LatestIssued[targetKey] = ticket;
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
                => TryCommitDetailed(targetKey, requestEpoch, ticket, hostReady, worldAnchorsAvailable,
                    targetActive, anchorSucceeded, anchorTracking, out _);

            public bool TryCommitDetailed(
                int targetKey,
                long requestEpoch,
                long ticket,
                bool hostReady,
                bool worldAnchorsAvailable,
                bool targetActive,
                bool anchorSucceeded,
                bool anchorTracking,
                out bool supersededByNewerTicket)
            {
                supersededByNewerTicket = m_LatestIssued.TryGetValue(targetKey, out var newestIssued) && newestIssued > ticket;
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

        public int AnchorGeneration { get; private set; }
        bool hadTracking;
        void InvalidateRequests()
        {
            AnchorGeneration++;
            m_RequestGate.InvalidateAll();
        }

        void OnEnable()
        {
            if (m_Fusion) m_Fusion.TrackingLost += InvalidateRequests;
        }

        void DetachExternalAnchors(bool discardAnchors, string reason = "Tracking/mode changed")
        {
            for (int i = m_Placed.Count - 1; i >= 0; i--)
            {
                var entry = m_Placed[i];
                if (entry.ownsLifetime) continue;
                AnchorGeneration++;
                m_Placed.RemoveAt(i);
                if (entry.placed != null)
                    PlaceInWorldFallback(entry.placed.transform, new Pose(entry.placed.transform.position, entry.placed.transform.rotation));
                if (discardAnchors)
                    ReleaseAnchorHostIfUnreferenced(m_Anchors, entry.anchorTransform, entry.anchor);
                entry.onLost?.Invoke(reason);
                ExternalAnchorDetached?.Invoke(entry.placed, reason);
            }
        }

        void OnDisable()
        {
            if (m_Fusion) m_Fusion.TrackingLost -= InvalidateRequests;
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

        public readonly struct PlaneValidationSnapshot
        {
            public readonly string PlaneId;
            public readonly string SubsumedById;
            public readonly bool IsTracking;
            public readonly Pose PlanePose;
            public readonly Vector2 PlaneSizeMeters;
            public readonly Vector2[] BoundaryLocalXZ;

            public PlaneValidationSnapshot(
                string planeId,
                bool isTracking,
                Pose planePose,
                Vector2 planeSizeMeters,
                Vector2[] boundaryLocalXZ = null,
                string subsumedById = "")
            {
                PlaneId = planeId ?? string.Empty;
                SubsumedById = subsumedById ?? string.Empty;
                IsTracking = isTracking;
                PlanePose = planePose;
                PlaneSizeMeters = planeSizeMeters;
                BoundaryLocalXZ = boundaryLocalXZ;
            }
        }

        public static float SignedPolygonArea2D(IReadOnlyList<Vector2> polygon)
        {
            if (polygon == null || polygon.Count < 3) return 0f;
            double sum = 0.0;
            int n = polygon.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 a = polygon[j];
                Vector2 b = polygon[i];
                if (!float.IsFinite(a.x) || !float.IsFinite(a.y) || !float.IsFinite(b.x) || !float.IsFinite(b.y))
                    return 0f;
                sum += (double)a.x * b.y - (double)b.x * a.y;
            }
            return (float)(0.5 * sum);
        }

        static float Cross2D(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        /// <summary>
        /// Checks whether two 2D segments [a,b] and [c,d] properly cross in their open interiors,
        /// and collects any touch/intersection parameter t in (0, 1) along [a,b].
        /// </summary>
        static bool SegmentCrossesOrTouches2D(Vector2 a, Vector2 b, Vector2 c, Vector2 d, List<float> tAlongAb, float eps = 1e-5f)
        {
            Vector2 r = b - a;
            Vector2 s = d - c;
            float rxs = Cross2D(r, s);
            Vector2 qp = c - a;
            float qpxr = Cross2D(qp, r);

            if (Mathf.Abs(rxs) <= 1e-8f)
            {
                // Parallel or collinear: project c and d onto [a,b] if collinear.
                if (Mathf.Abs(qpxr) <= eps * Mathf.Max(1f, r.magnitude))
                {
                    float rLenSq = r.sqrMagnitude;
                    if (rLenSq > 1e-10f)
                    {
                        float t0 = Vector2.Dot(c - a, r) / rLenSq;
                        float t1 = Vector2.Dot(d - a, r) / rLenSq;
                        if (t0 > eps && t0 < 1f - eps) tAlongAb?.Add(t0);
                        if (t1 > eps && t1 < 1f - eps) tAlongAb?.Add(t1);
                    }
                }
                return false;
            }

            float t = Cross2D(qp, s) / rxs;
            float u = qpxr / rxs;
            bool strictInteriorCrossing = t > eps && t < 1f - eps && u > eps && u < 1f - eps;
            if (strictInteriorCrossing)
                return true;

            if (t > eps && t < 1f - eps && u >= -eps && u <= 1f + eps)
                tAlongAb?.Add(t);
            return false;
        }

        public static bool IsValidSimplePolygon2D(IReadOnlyList<Vector2> polygon)
        {
            if (polygon == null || polygon.Count < 3) return false;
            if (Mathf.Abs(SignedPolygonArea2D(polygon)) < 1e-4f) return false;
            int n = polygon.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a1 = polygon[i];
                Vector2 a2 = polygon[(i + 1) % n];
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue; // adjacent wrap-around edges share vertex 0
                    Vector2 b1 = polygon[j];
                    Vector2 b2 = polygon[(j + 1) % n];
                    if (SegmentCrossesOrTouches2D(a1, a2, b1, b2, null))
                        return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Exact 2D oriented rectangle-in-simple-polygon containment (handles arbitrary concave polygons!).
        /// Verifies: (1) valid non-self-intersecting polygon, (2) all 4 corners + center inside polygon,
        /// (3) NO polygon vertex lies strictly inside the rectangle's open interior (catches concave spikes),
        /// (4) NO rectangle edge properly crosses any polygon edge, and every split edge sub-segment lies inside.
        /// </summary>
        public static bool IsOrientedRectangleInsidePolygon2D(
            Vector2 rectCenter,
            Vector2 rectAxisX,
            Vector2 rectAxisZ,
            float halfWidth,
            float halfDepth,
            IReadOnlyList<Vector2> polygon,
            float eps = 1e-4f)
        {
            if (!IsValidSimplePolygon2D(polygon) || halfWidth <= 0f || halfDepth <= 0f)
                return false;

            Vector2 ex = rectAxisX * halfWidth;
            Vector2 ez = rectAxisZ * halfDepth;
            Vector2 c0 = rectCenter - ex - ez;
            Vector2 c1 = rectCenter + ex - ez;
            Vector2 c2 = rectCenter + ex + ez;
            Vector2 c3 = rectCenter - ex + ez;

            if (!IsPointInPolygon2D(rectCenter, polygon, eps) ||
                !IsPointInPolygon2D(c0, polygon, eps) ||
                !IsPointInPolygon2D(c1, polygon, eps) ||
                !IsPointInPolygon2D(c2, polygon, eps) ||
                !IsPointInPolygon2D(c3, polygon, eps))
                return false;

            // Condition 3: No polygon vertex may poke strictly into the open interior of the rectangle.
            float axLenSq = Mathf.Max(1e-8f, rectAxisX.sqrMagnitude);
            float azLenSq = Mathf.Max(1e-8f, rectAxisZ.sqrMagnitude);
            int n = polygon.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 rel = polygon[i] - rectCenter;
                float u = Vector2.Dot(rel, rectAxisX) / Mathf.Sqrt(axLenSq);
                float v = Vector2.Dot(rel, rectAxisZ) / Mathf.Sqrt(azLenSq);
                if (Mathf.Abs(u) < halfWidth - eps && Mathf.Abs(v) < halfDepth - eps)
                    return false;
            }

            // Condition 4: Check all 4 full edges of the rectangle against all N edges of the polygon.
            Vector2[] corners = { c0, c1, c2, c3 };
            var splitParams = new List<float>(8);
            for (int e = 0; e < 4; e++)
            {
                Vector2 a = corners[e];
                Vector2 b = corners[(e + 1) % 4];
                splitParams.Clear();
                splitParams.Add(0f);
                splitParams.Add(1f);

                for (int p = 0; p < n; p++)
                {
                    Vector2 p0 = polygon[p];
                    Vector2 p1 = polygon[(p + 1) % n];
                    if (SegmentCrossesOrTouches2D(a, b, p0, p1, splitParams))
                        return false;
                }

                splitParams.Sort();
                for (int s = 0; s < splitParams.Count - 1; s++)
                {
                    float t0 = splitParams[s];
                    float t1 = splitParams[s + 1];
                    if (t1 - t0 <= 1e-4f) continue;
                    Vector2 mid = Vector2.Lerp(a, b, 0.5f * (t0 + t1));
                    if (!IsPointInPolygon2D(mid, polygon, eps))
                        return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Checks whether an oriented rectangular footprint (defined in placement-local XZ) lies
        /// 100% inside a confirmed horizontal plane's actual pose, dimensions, and optional
        /// ARPlane boundary polygon (including arbitrary concave polygons!).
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
            Quaternion invPlaneRot = Quaternion.Inverse(planePose.rotation);

            Vector3 worldCenter = placementWorldPos + placementWorldRot * new Vector3(footprintLocalCenterXZ.x, 0f, footprintLocalCenterXZ.y);
            Vector3 localCenter3 = invPlaneRot * (worldCenter - planePose.position);
            Vector3 localAxisX3 = invPlaneRot * (placementWorldRot * Vector3.right);
            Vector3 localAxisZ3 = invPlaneRot * (placementWorldRot * Vector3.forward);

            var center2 = new Vector2(localCenter3.x, localCenter3.z);
            var axisX2 = new Vector2(localAxisX3.x, localAxisX3.z);
            var axisZ2 = new Vector2(localAxisZ3.x, localAxisZ3.z);
            if (axisX2.sqrMagnitude < 0.5f || axisZ2.sqrMagnitude < 0.5f)
                return false; // Placement tilted steeply relative to plane normal

            if (planeBoundaryLocalXZ != null && planeBoundaryLocalXZ.Count >= 3)
            {
                return IsOrientedRectangleInsidePolygon2D(center2, axisX2.normalized, axisZ2.normalized, hx, hz, planeBoundaryLocalXZ);
            }

            float halfPlaneX = planeSizeMeters.x * 0.5f + 1e-4f;
            float halfPlaneZ = planeSizeMeters.y * 0.5f + 1e-4f;
            Vector2 ex = axisX2.normalized * hx;
            Vector2 ez = axisZ2.normalized * hz;
            Vector2[] corners =
            {
                center2 - ex - ez,
                center2 + ex - ez,
                center2 + ex + ez,
                center2 - ex + ez,
            };
            for (int i = 0; i < 4; i++)
            {
                if (Mathf.Abs(corners[i].x) > halfPlaneX || Mathf.Abs(corners[i].y) > halfPlaneZ)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Post-await plane & footprint re-validator (P0.4 Directive #2):
        /// verifies plane ID continuity (or valid subsumption), tracking state, normal stability,
        /// height continuity, and full footprint containment inside the post-await boundary polygon.
        /// </summary>
        public static bool ValidatePostAwaitPlaneAndFootprint(
            PlaneValidationSnapshot preAwait,
            PlaneValidationSnapshot postAwait,
            Pose placementPose,
            Vector2 requiredFootprintCenterXZ,
            Vector2 requiredFootprintSizeMeters,
            out string rejectReason,
            float maxHeightShiftMeters = 0.08f,
            float maxNormalTiltDeg = 10f)
        {
            if (!postAwait.IsTracking)
            {
                rejectReason = "Plane lost tracking during await";
                return false;
            }

            bool idMatches = string.Equals(preAwait.PlaneId, postAwait.PlaneId, System.StringComparison.Ordinal);
            bool subsumedMatches = !string.IsNullOrEmpty(preAwait.SubsumedById) &&
                                   string.Equals(preAwait.SubsumedById, postAwait.PlaneId, System.StringComparison.Ordinal);
            bool postReportsSubsumed = !string.IsNullOrEmpty(postAwait.SubsumedById) &&
                                       string.Equals(postAwait.SubsumedById, postAwait.PlaneId, System.StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(preAwait.PlaneId) && !idMatches && !subsumedMatches && !postReportsSubsumed)
            {
                rejectReason = $"Plane ID changed ({preAwait.PlaneId} -> {postAwait.PlaneId}) without valid subsumption";
                return false;
            }

            if (Vector3.Angle(preAwait.PlanePose.up, postAwait.PlanePose.up) > maxNormalTiltDeg)
            {
                rejectReason = "Plane normal tilted excessively during await";
                return false;
            }

            float heightShift = Mathf.Abs(Vector3.Dot(postAwait.PlanePose.position - preAwait.PlanePose.position, preAwait.PlanePose.up));
            if (heightShift > maxHeightShiftMeters)
            {
                rejectReason = $"Plane height shifted {heightShift * 100f:F1} cm during await";
                return false;
            }

            if (requiredFootprintSizeMeters.x > 0f && requiredFootprintSizeMeters.y > 0f)
            {
                if (!IsOrientedFootprintInsidePlane(
                        placementPose.position, placementPose.rotation,
                        requiredFootprintCenterXZ, requiredFootprintSizeMeters,
                        postAwait.PlanePose, postAwait.PlaneSizeMeters, postAwait.BoundaryLocalXZ))
                {
                    rejectReason = "Post-await plane boundary shrank or shifted outside required footprint";
                    return false;
                }
            }

            rejectReason = string.Empty;
            return true;
        }

        static PlaneValidationSnapshot CapturePlaneSnapshot(ARPlane plane)
        {
            if (plane == null)
                return new PlaneValidationSnapshot("", false, Pose.identity, Vector2.zero);
            ARPlane active = plane.subsumedBy != null ? plane.subsumedBy : plane;
            Vector3 center = active.center;
            var pose = new Pose(center, active.transform.rotation);
            Vector2[] boundary = null;
            var b = active.boundary;
            if (b.IsCreated && b.Length >= 3)
            {
                Vector3 centerOffsetLocal = Quaternion.Inverse(active.transform.rotation) * (center - active.transform.position);
                boundary = new Vector2[b.Length];
                for (int i = 0; i < b.Length; i++)
                    boundary[i] = new Vector2(b[i].x - centerOffsetLocal.x, b[i].y - centerOffsetLocal.z);
            }
            string subsumedId = plane.subsumedBy != null ? plane.subsumedBy.trackableId.ToString() : string.Empty;
            return new PlaneValidationSnapshot(
                active.trackableId.ToString(),
                active.trackingState == TrackingState.Tracking,
                pose,
                active.size,
                boundary,
                subsumedId);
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
        /// V25.3 Footprint-Fitting Plane Selector:
        /// Evaluates a list of horizontal PlaneValidationSnapshots and selects the plane that ACTUALLY FITS
        /// the oriented object footprint (concave boundary + placement yaw), preferring the plane closest
        /// in front of the user rather than blindly picking a huge narrow corridor plane that fails footprint checks!
        /// </summary>
        public static int SelectBestFittingPlaneIndex(
            IReadOnlyList<PlaneValidationSnapshot> candidates,
            Vector3 headWorldPos,
            Vector2 requiredFootprintSizeMeters,
            Vector2 requiredFootprintCenterXZ = default,
            bool faceAwayFromHead = true)
        {
            if (candidates == null || candidates.Count == 0) return -1;
            int bestFittingIdx = -1;
            float bestFittingScore = float.NegativeInfinity;
            bool checkFootprint = requiredFootprintSizeMeters.x > 1e-4f && requiredFootprintSizeMeters.y > 1e-4f;

            for (int i = 0; i < candidates.Count; i++)
            {
                var snap = candidates[i];
                if (!snap.IsTracking || snap.PlaneSizeMeters.x <= 1e-3f || snap.PlaneSizeMeters.y <= 1e-3f)
                    continue;

                var pose = PlacementPose(snap.PlanePose.position, snap.PlanePose.up, headWorldPos, faceAwayFromHead);
                if (checkFootprint && !IsOrientedFootprintInsidePlane(
                        pose.position, pose.rotation,
                        requiredFootprintCenterXZ, requiredFootprintSizeMeters,
                        snap.PlanePose, snap.PlaneSizeMeters, snap.BoundaryLocalXZ))
                {
                    continue;
                }

                float horizDist = Vector2.Distance(
                    new Vector2(headWorldPos.x, headWorldPos.z),
                    new Vector2(snap.PlanePose.position.x, snap.PlanePose.position.z));
                float area = snap.PlaneSizeMeters.x * snap.PlaneSizeMeters.y;
                // Prefer fitting planes within comfortable workspace reach (0.4m..3.5m) with generous margin
                float reachBonus = horizDist <= 3.5f ? (3.5f - horizDist) * 2.5f : -horizDist;
                float score = reachBonus + Mathf.Min(area, 12f) * 0.35f;
                if (score > bestFittingScore)
                {
                    bestFittingScore = score;
                    bestFittingIdx = i;
                }
            }
            return bestFittingIdx;
        }

        /// <summary>
        /// Finds the best tracking horizontal-up surface that actually fits the oriented requiredFootprintSizeMeters
        /// (checking exact concave ARPlane.boundary polygon + placement rotation), instead of blindly returning the largest plane.
        /// </summary>
        public bool TryGetBestFittingHorizontalSurface(
            Vector2 requiredFootprintSizeMeters,
            Vector2 requiredFootprintCenterXZ,
            bool faceAwayFromHead,
            out Pose planePose,
            out Vector2 sizeMeters,
            out Vector2[] boundaryLocalXZ,
            out string planeId, bool preferFloor = false, bool requireFloor = false)
        {
            planePose = Pose.identity;
            sizeMeters = Vector2.zero;
            boundaryLocalXZ = null;
            planeId = string.Empty;

            var headPos = m_Fusion != null ? m_Fusion.transform.position : Vector3.zero;
            if (m_TestBackend != null)
            {
                if (!m_TestBackend.WorldAnchorsAvailable || !m_TestBackend.TryGetSupportPlaneSnapshot(out var testSnap))
                    return false;
                var list = new[] { testSnap };
                if (SelectBestFittingPlaneIndex(list, headPos, requiredFootprintSizeMeters, requiredFootprintCenterXZ, faceAwayFromHead) < 0)
                    return false;
                planePose = testSnap.PlanePose;
                sizeMeters = testSnap.PlaneSizeMeters;
                boundaryLocalXZ = testSnap.BoundaryLocalXZ;
                planeId = testSnap.PlaneId;
                return true;
            }

            var pm = PlaneManager;
            if (pm == null || !pm.enabled || m_Fusion == null || !m_Fusion.WorldAnchorsAvailable)
                return false;

            var snaps = new List<PlaneValidationSnapshot>();
            var floorSnaps = new List<PlaneValidationSnapshot>();
            foreach (var candidate in pm.trackables)
            {
                if (candidate == null || candidate.subsumedBy != null || candidate.trackingState != TrackingState.Tracking)
                    continue;
                if (candidate.alignment != PlaneAlignment.HorizontalUp)
                    continue;
                var snap = CapturePlaneSnapshot(candidate);
                snaps.Add(snap);
                if ((candidate.classifications & PlaneClassifications.Floor) != 0 ||
                    (candidate.classifications == PlaneClassifications.None && headPos.y - snap.PlanePose.position.y >= 0.95f))
                    floorSnaps.Add(snap);
            }

            int floorIdx = preferFloor ? SelectBestFittingPlaneIndex(floorSnaps, headPos, requiredFootprintSizeMeters, requiredFootprintCenterXZ, faceAwayFromHead) : -1;
            if (floorIdx >= 0) snaps = floorSnaps;
            else if (requireFloor) return false;
            int idx = SelectBestFittingPlaneIndex(snaps, headPos, requiredFootprintSizeMeters, requiredFootprintCenterXZ, faceAwayFromHead);
            if (idx < 0) return false;
            var chosen = snaps[idx];
            planePose = chosen.PlanePose;
            sizeMeters = chosen.PlaneSizeMeters;
            boundaryLocalXZ = chosen.BoundaryLocalXZ;
            planeId = chosen.PlaneId;
            return true;
        }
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
        bool BackendReady(ARAnchorManager manager) =>
            m_TestBackend != null
                ? (this && isActiveAndEnabled && m_TestBackend.IsReady)
                : ManagerReady(manager);

        bool BackendWorldAnchorsAvailable() =>
            m_TestBackend != null
                ? m_TestBackend.WorldAnchorsAvailable
                : (m_Fusion != null && m_Fusion.WorldAnchorsAvailable);

        bool TryCaptureCurrentSupportPlane(
            Vector2 requiredFootprintSizeMeters,
            Vector2 requiredFootprintCenterXZ,
            bool faceAwayFromHead,
            out ARPlane livePlane,
            out PlaneValidationSnapshot snapshot, string requiredSupportPlaneId = null)
        {
            livePlane = null;
            snapshot = default;
            if (m_TestBackend != null)
                return m_TestBackend.TryGetSupportPlaneSnapshot(out snapshot);

            var pm = PlaneManager;
            if (pm != null && pm.enabled && m_Fusion != null && m_Fusion.WorldAnchorsAvailable)
            {
                var headPos = m_Fusion.transform.position;
                var planes = new List<ARPlane>();
                var snaps = new List<PlaneValidationSnapshot>();
                foreach (var p in pm.trackables)
                {
                    if (p == null || p.subsumedBy != null || p.trackingState != TrackingState.Tracking) continue;
                    if (p.alignment != PlaneAlignment.HorizontalUp) continue;
                    var snap = CapturePlaneSnapshot(p);
                    if (!string.IsNullOrEmpty(requiredSupportPlaneId) && snap.PlaneId != requiredSupportPlaneId) continue;
                    planes.Add(p);
                    snaps.Add(snap);
                }
                int bestIdx = SelectBestFittingPlaneIndex(snaps, headPos, requiredFootprintSizeMeters, requiredFootprintCenterXZ, faceAwayFromHead);
                if (bestIdx >= 0)
                {
                    livePlane = planes[bestIdx];
                    snapshot = snaps[bestIdx];
                    return true;
                }
            }

            if (!string.IsNullOrEmpty(requiredSupportPlaneId)) return false;
            if (TryGetBestHorizontalPlane(out livePlane, out _, out _, out _) && livePlane != null)
            {
                snapshot = CapturePlaneSnapshot(livePlane);
                return true;
            }
            return false;
        }

        void ReplaceOrAddExternalPlacement(
            ARAnchor nativeAnchor,
            Transform anchorTransform,
            string supportPlaneId,
            GameObject worldObject,
            Vector3 sessionPlacedAt,
            System.Action<string> onLost)
        {
            int existingIdx = m_Placed.FindIndex(e => e.placed == worldObject);
            if (existingIdx >= 0)
            {
                var prev = m_Placed[existingIdx];
                AnchorGeneration++;
                m_Placed[existingIdx] = (nativeAnchor, anchorTransform, supportPlaneId ?? string.Empty, worldObject, sessionPlacedAt, false, onLost);
                ReleaseAnchorHostIfUnreferenced(m_Anchors, prev.anchorTransform, prev.anchor);
            }
            else
            {
                AnchorGeneration++;
                m_Placed.Add((nativeAnchor, anchorTransform, supportPlaneId ?? string.Empty, worldObject, sessionPlacedAt, false, onLost));
            }
        }

        public async void AnchorExistingObjectAsync(GameObject worldObject, Vector3 surfacePoint, Vector3 surfaceNormal,
            System.Action<bool, string> onDone = null, bool faceAwayFromHead = false, System.Action<string> onLost = null,
            Vector2 requiredFootprintSizeMeters = default, Vector2 requiredFootprintCenterXZ = default,
            string requiredSupportPlaneId = null)
        {
            if (!worldObject)
            {
                onDone?.Invoke(false, "Null target");
                return;
            }

            var headPos = m_Fusion != null ? m_Fusion.transform.position : Vector3.zero;
            var pose = PlacementPose(surfacePoint, surfaceNormal, headPos, faceAwayFromHead);

            var manager = m_Anchors;
            int targetKey = TargetKey(worldObject);
            m_RequestGate.Cancel(targetKey);
            if (!isActiveAndEnabled || !worldObject.activeInHierarchy)
            {
                onDone?.Invoke(false, "Inactive host or target");
                return;
            }

            if (BackendReady(manager) && BackendWorldAnchorsAvailable())
            {
                bool hasSupportPlane = TryCaptureCurrentSupportPlane(
                    requiredFootprintSizeMeters, requiredFootprintCenterXZ, faceAwayFromHead,
                    out var trackedPlane, out var preSnap, requiredSupportPlaneId);

                // Validate support plane boundary BEFORE reusing or creating an anchor (Codex #8171013756).
                if (requiredFootprintSizeMeters.sqrMagnitude > 1e-6f)
                {
                    if (!hasSupportPlane || !preSnap.IsTracking ||
                        !IsOrientedFootprintInsidePlane(
                            pose.position, pose.rotation,
                            requiredFootprintCenterXZ, requiredFootprintSizeMeters,
                            preSnap.PlanePose, preSnap.PlaneSizeMeters, preSnap.BoundaryLocalXZ))
                    {
                        if (!m_Placed.Exists(e => e.placed == worldObject))
                            PlaceInWorldFallback(worldObject.transform, pose);
                        onDone?.Invoke(false, "Footprint outside confirmed support plane boundary");
                        return;
                    }
                }

                // Reuse an existing tracking anchor on the SAME validated support plane within AnchorReuseRadiusMeters.
                if (TryFindReusableAnchorHost(pose, preSnap.PlaneId, preSnap.SubsumedById, out var reusedTf, out var reusedNative))
                {
                    ReusedAnchorCount++;
                    AttachToAnchorAtWorldPose(worldObject.transform, reusedTf, pose);
                    ReplaceOrAddExternalPlacement(reusedNative, reusedTf, preSnap.PlaneId, worldObject, InSession(pose.position), onLost);
                    Debug.Log($"[Anchor] Reused nearby anchor for '{worldObject.name}' on plane '{preSnap.PlaneId}' at {surfacePoint}");
                    onDone?.Invoke(true, "6DoF · ARCore Anchor (Reused)");
                    return;
                }

                var (epoch, ticket) = m_RequestGate.Begin(targetKey);
                bool anchorOk;
                bool anchorTracking;
                Transform createdTf = null;
                ARAnchor createdNative = null;

                if (m_TestBackend != null)
                {
                    var sim = await m_TestBackend.TryCreateAnchorAsync(pose);
                    anchorOk = sim.succeeded && sim.anchorTransform != null;
                    anchorTracking = anchorOk && sim.tracking;
                    createdTf = sim.anchorTransform;
                    createdNative = sim.nativeAnchor;
                }
                else
                {
                    var result = await manager.TryAddAnchorAsync(pose);
                    anchorOk = result.status.IsSuccess() && result.value != null;
                    // ARCore may return a new anchor before initializing its tracking state.
                    // Do not claim an anchor until the native trackable reports Tracking.
                    var native = anchorOk ? result.value : null;
                    float trackingDeadline = Time.realtimeSinceStartup + 1.5f;
                    while (native && native.trackingState != TrackingState.Tracking &&
                           this && worldObject && BackendWorldAnchorsAvailable() && Time.realtimeSinceStartup < trackingDeadline)
                        await System.Threading.Tasks.Task.Delay(50);
                    anchorTracking = native && native.trackingState == TrackingState.Tracking;
                    createdNative = native;
                    createdTf = createdNative != null ? createdNative.transform : null;
                }

                // Guard 1: If target GameObject was destroyed while awaiting, ONLY release the new anchor —
                // never dereference worldObject.transform and never invoke stale callbacks!
                if (!worldObject)
                {
                    m_RequestGate.Cancel(targetKey);
                    if (anchorOk) ReleaseAnchorHostIfUnreferenced(manager, createdTf, createdNative);
                    return;
                }

                bool hostReady = BackendReady(manager);
                bool worldOk = hostReady && BackendWorldAnchorsAvailable();
                bool targetActive = worldObject.activeInHierarchy;
                bool committed = m_RequestGate.TryCommitDetailed(
                    targetKey, epoch, ticket, hostReady, worldOk, targetActive, anchorOk, anchorTracking,
                    out bool supersededByNewerTicket);

                if (!committed)
                {
                    if (anchorOk) ReleaseAnchorHostIfUnreferenced(manager, createdTf, createdNative);
                    // Guard 2: If superseded by a newer request B (whether B is in-flight or already committed!),
                    // NEVER touch worldObject.transform and NEVER fire A's stale onDone(false)!
                    if (supersededByNewerTicket || m_Placed.Exists(e => e.placed == worldObject))
                        return;

                    PlaceInWorldFallback(worldObject.transform, pose);
                    onDone?.Invoke(false, "Anchor cancelled or tracking unavailable");
                    return;
                }

                // Post-await plane ID, subsumption, pose, and exact concave boundary footprint re-validation.
                string confirmedPlaneId = preSnap.PlaneId;
                if (hasSupportPlane || trackedPlane != null || requiredFootprintSizeMeters.sqrMagnitude > 1e-6f)
                {
                    PlaneValidationSnapshot postSnap;
                    if (m_TestBackend != null)
                        m_TestBackend.TryGetSupportPlaneSnapshot(out postSnap);
                    else
                        postSnap = CapturePlaneSnapshot(trackedPlane);

                    if (!ValidatePostAwaitPlaneAndFootprint(
                            preSnap, postSnap, pose, requiredFootprintCenterXZ, requiredFootprintSizeMeters, out string rejectReason))
                    {
                        ReleaseAnchorHostIfUnreferenced(manager, createdTf, createdNative);
                        if (!m_Placed.Exists(e => e.placed == worldObject))
                            PlaceInWorldFallback(worldObject.transform, pose);
                        Debug.LogWarning($"[Anchor] Rejected post-await anchor for '{worldObject.name}': {rejectReason}");
                        onDone?.Invoke(false, rejectReason);
                        return;
                    }
                    confirmedPlaneId = postSnap.PlaneId;
                }

                AttachToAnchorAtWorldPose(worldObject.transform, createdTf, pose);
                ReplaceOrAddExternalPlacement(createdNative, createdTf, confirmedPlaneId, worldObject, InSession(pose.position), onLost);
                Debug.Log($"[Anchor] World object '{worldObject.name}' anchored via ARCore at {surfacePoint}");
                onDone?.Invoke(true, "6DoF · ARCore Anchor");
                return;
            }

            // Honest non-ARCore world-space placement: root stays in world space (never camera-parented).
            if (!m_Placed.Exists(e => e.placed == worldObject))
                PlaceInWorldFallback(worldObject.transform, pose);
            Debug.LogWarning($"[Anchor] World object '{worldObject.name}' placed via world-space fallback (no ARCore anchor)");
            onDone?.Invoke(false, "Fallback · World-space (no ARCore anchor)");
        }

        static void AttachToAnchorAtWorldPose(Transform target, Transform anchorTransform, Pose worldPose)
        {
            target.SetParent(anchorTransform, worldPositionStays: false);
            Vector3 localPos = anchorTransform.InverseTransformPoint(worldPose.position);
            Quaternion localRot = Quaternion.Inverse(anchorTransform.rotation) * worldPose.rotation;
            target.SetLocalPositionAndRotation(localPos, localRot);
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
            string modeLabel = m_Fusion != null ? m_Fusion.TrackingModeLabel : "6DoF · Chưa kích hoạt phiên không gian";
            int realTracking = 0;
            foreach (var entry in m_Placed)
                if (entry.placed && IsEntryAnchorTracking(entry.anchorTransform, entry.anchor)) realTracking++;
            return $"{modeLabel} | Planes:{ConfirmedHorizontalPlaneCount} Anchors:{realTracking}/{m_Placed.Count} Pending:{m_RequestGate.PendingCount} 6DoF:{(arReady ? "ON" : "WAIT")}";
        }

        readonly HashSet<GameObject> suspendedOwned = new();
        readonly Dictionary<GameObject, float> externalLossSince = new();
        const float ExternalTrackingGraceSeconds = 1.5f;

        // Interaction must be gated on the actual native anchor, not only session tracking.
        public bool IsExternalObjectAnchorTracking(GameObject obj)
        {
            if (!obj || !BackendWorldAnchorsAvailable()) return false;
            foreach (var entry in m_Placed)
                if (entry.placed == obj && !entry.ownsLifetime)
                    return IsEntryAnchorTracking(entry.anchorTransform, entry.anchor);
            return false;
        }

        public void StepTrackedAnchors()
        {
            for (int i = m_Placed.Count - 1; i >= 0; i--)
            {
                var entry = m_Placed[i];
                bool dropped = m_TestBackend != null ? entry.anchorTransform == null : entry.anchor == null;
                if (dropped)
                {
                    AnchorGeneration++;
                    m_Placed.RemoveAt(i);
                    suspendedOwned.Remove(entry.placed);
                    if (entry.placed) externalLossSince.Remove(entry.placed);
                    if (!entry.ownsLifetime)
                    {
                        if (entry.placed != null)
                            PlaceInWorldFallback(entry.placed.transform, new Pose(entry.placed.transform.position, entry.placed.transform.rotation));
                        entry.onLost?.Invoke("ARCore dropped anchor");
                        ExternalAnchorDetached?.Invoke(entry.placed, "ARCore dropped anchor");
                    }
                }
                else if (entry.ownsLifetime)
                {
                    var obj = entry.placed;
                    if (!obj) continue;
                    if (!IsEntryAnchorTracking(entry.anchorTransform, entry.anchor))
                    {
                        if (obj.activeSelf && suspendedOwned.Add(obj))
                        {
                            AnchorGeneration++;
                            obj.SetActive(false);
                        }
                    }
                    else if (suspendedOwned.Remove(obj))
                    {
                        AnchorGeneration++;
                        obj.SetActive(true);
                    }
                }
                else if (!IsEntryAnchorTracking(entry.anchorTransform, entry.anchor))
                {
                    // Limited tracking is not deletion: hold last pose briefly, block interaction,
                    // and only discard the native anchor if the device fails to recover.
                    if (m_TestBackend == null && entry.placed && m_Fusion &&
                        m_Fusion.CurrentMode == HeadPoseFusion.Mode.SixDof && m_Anchors && m_Anchors.enabled)
                    {
                        if (!externalLossSince.TryGetValue(entry.placed, out float lossStart))
                        {
                            externalLossSince[entry.placed] = Time.realtimeSinceStartup;
                            continue;
                        }
                        if (Time.realtimeSinceStartup - lossStart < ExternalTrackingGraceSeconds) continue;
                    }
                    if (entry.placed) externalLossSince.Remove(entry.placed);
                    AnchorGeneration++;
                    m_Placed.RemoveAt(i);
                    if (entry.placed != null)
                        PlaceInWorldFallback(entry.placed.transform, new Pose(entry.placed.transform.position, entry.placed.transform.rotation));
                    ReleaseAnchorHostIfUnreferenced(m_Anchors, entry.anchorTransform, entry.anchor);
                    entry.onLost?.Invoke("Anchor tracking lost");
                    ExternalAnchorDetached?.Invoke(entry.placed, "Anchor tracking lost");
                }
                else if (entry.placed) externalLossSince.Remove(entry.placed);
            }
        }

        void Update()
        {
            if (m_TestBackend != null)
            {
                if (!m_TestBackend.WorldAnchorsAvailable)
                {
                    InvalidateRequests();
                    DetachExternalAnchors(discardAnchors: true, reason: "Left 6DoF mode");
                }
                StepTrackedAnchors();
                return;
            }

            var sixDof = m_Fusion.CurrentMode == HeadPoseFusion.Mode.SixDof;
            if (hadTracking && !m_Fusion.WorldAnchorsAvailable) InvalidateRequests();
            hadTracking = m_Fusion.WorldAnchorsAvailable;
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

            StepTrackedAnchors();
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
            var preSnap = CapturePlaneSnapshot(plane);
            int placeKey = k_PlaceKeyBase - (++m_PlaceKeyCounter);
            var (epoch, ticket) = m_RequestGate.Begin(placeKey);
            var result = await manager.TryAddAnchorAsync(pose);
            bool anchorOk = result.status.IsSuccess() && result.value != null;
            bool anchorTracking = anchorOk && result.value.trackingState == TrackingState.Tracking;
            bool hostReady = ManagerReady(manager) && plane && (plane.trackingState == TrackingState.Tracking || (plane.subsumedBy != null && plane.subsumedBy.trackingState == TrackingState.Tracking)) && prefab == m_ObjectPrefab;
            bool worldOk = hostReady && m_Fusion.WorldAnchorsAvailable;
            if (!m_RequestGate.TryCommit(placeKey, epoch, ticket, hostReady, worldOk, m_ObjectPrefab != null, anchorOk, anchorTracking))
            {
                if (anchorOk) DiscardIfUnreferenced(manager, result.value);
                if (!result.status.IsSuccess())
                    Debug.LogWarning($"[Anchor] ARCore didn't add an anchor on the {alignment} plane: {result.status}");
                return;
            }
            var postSnap = CapturePlaneSnapshot(plane);
            if (!ValidatePostAwaitPlaneAndFootprint(preSnap, postSnap, pose, Vector2.zero, new Vector2(0.10f, 0.10f), out string planeReject))
            {
                DiscardIfUnreferenced(manager, result.value);
                Debug.LogWarning($"[Anchor] Rejected placed object after await: {planeReject}");
                return;
            }

            // Another request may have committed in this area while ARCore was busy.
            if (TryFindNearby(point, out _, out _))
            {
                DiscardIfUnreferenced(manager, result.value);
                return;
            }
            var anchor = result.value;
            var placed = Instantiate(m_ObjectPrefab, anchor.transform);
            placed.name = $"Placed {++m_PlacedCount}";
            placed.transform.SetLocalPositionAndRotation(Vector3.up * (placed.transform.localScale.y / 2f), Quaternion.identity);
            AnchorGeneration++;
            m_Placed.Add((anchor, anchor.transform, postSnap.PlaneId, placed, placedAt, true, null));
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
            foreach (var (_, _, _, placed, _, _, _) in m_Placed)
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
            bool hostReady = ManagerReady(manager) && index >= 0 &&
                IsEntryAnchorTracking(m_Placed[index].anchorTransform, m_Placed[index].anchor);
            bool worldOk = hostReady && m_Fusion.WorldAnchorsAvailable;
            bool targetActive = placed && placed.activeInHierarchy;
            if (!m_RequestGate.TryCommit(targetKey, epoch, ticket, hostReady, worldOk, targetActive, anchorOk, anchorTracking))
            {
                if (anchorOk) DiscardIfUnreferenced(manager, result.value);
                if (!result.status.IsSuccess())
                    Debug.LogWarning($"[Anchor] ARCore didn't anchor {placed.name} where it was put down: {result.status}");
                return;
            }

            var oldAnchor = m_Placed[index].anchor;
            var oldTf = m_Placed[index].anchorTransform;
            // A free move proves no plane association. Exclude from plane-specific reuse.
            var planeId = string.Empty;
            var owns = m_Placed[index].ownsLifetime;
            var onLost = m_Placed[index].onLost;
            placed.transform.SetParent(result.value.transform, worldPositionStays: true);
            AnchorGeneration++;
            m_Placed[index] = (result.value, result.value.transform, planeId, placed, InSession(pose.position), owns, onLost);
            ReleaseAnchorHostIfUnreferenced(m_Anchors, oldTf, oldAnchor);
            Debug.Log($"[Anchor] Anchored {placed.name} again where it was put down");
        }

        public void Remove(ARAnchor anchor)
        {
            var index = m_Placed.FindIndex(entry => entry.anchor == anchor);
            if (index >= 0) RemoveEntryAt(index);
        }

        public bool RemovePlacedObject(GameObject placedObject)
        {
            int index = m_Placed.FindIndex(entry => entry.placed == placedObject);
            if (index < 0) return false;
            RemoveEntryAt(index);
            return true;
        }

        void RemoveEntryAt(int index)
        {
            var entry = m_Placed[index];
            AnchorGeneration++;
            suspendedOwned.Remove(entry.placed);
            m_Placed.RemoveAt(index);
            if (entry.placed != null)
            {
                if (entry.ownsLifetime) entry.placed.SetActive(false);
                else PlaceInWorldFallback(entry.placed.transform, new Pose(entry.placed.transform.position, entry.placed.transform.rotation));
            }
            if (!entry.ownsLifetime)
            {
                entry.onLost?.Invoke("Anchor removed");
                ExternalAnchorDetached?.Invoke(entry.placed, "Anchor removed");
            }
            if (IsAnchorHostReferenced(entry.anchorTransform, entry.anchor))
            {
                Debug.Log($"[Anchor] Detached one shared entry; {m_Placed.Count} placed");
            }
            else if (m_TestBackend != null)
            {
                ReleasedAnchorCount++;
                m_TestBackend.ReleaseAnchor(entry.anchorTransform, entry.anchor);
            }
            else if (entry.anchor != null && m_Anchors != null && m_Anchors.enabled && m_Anchors.TryRemoveAnchor(entry.anchor))
            {
                ReleasedAnchorCount++;
                Debug.Log($"[Anchor] Removed one; {m_Placed.Count} placed");
            }
            else
            {
                Debug.LogWarning($"[Anchor] ARCore didn't remove an anchor, so it stays hidden; {m_Placed.Count} placed");
            }
        }

        // Removes every placed object, when leaving a demo.
        public void RemoveAll()
        {
            InvalidateRequests();
            if (m_Placed.Count == 0)
                return;
            Debug.Log($"[Anchor] Removing all {m_Placed.Count}");
            for (var i = m_Placed.Count - 1; i >= 0; i--)
                RemoveEntryAt(i);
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
            foreach (var (anchor, _, _, placed, placedAt, _, _) in m_Placed)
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
