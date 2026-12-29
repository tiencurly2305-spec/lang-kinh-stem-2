#if UNITY_EDITOR || DEVELOPMENT_BUILD || UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardboardXR.Stereo
{
    /// <summary>
    /// Independent QA_Anchor6DoF synthetic test room (4.0 x 4.0 x 2.7 m) and 6DoF lifecycle simulation harness
    /// (Directive #3 / Issue #5 / #19). Strictly separates SYNTHETIC_SIMULATION metrics from physical ARCore
    /// or HONOR hardware testing (which remains NOT_RUN_DEVICE_PENDING until run on physical hardware).
    /// Zero impact on production 5-subject rooms.
    /// </summary>
    public static class QaAnchor6DofHarness
    {
        public const float RoomWidthMeters = 4.0f;
        public const float RoomDepthMeters = 4.0f;
        public const float RoomHeightMeters = 2.7f;
        public const float GridStepMeters = 0.25f;
        public const float CalibrationCubeSizeMeters = 0.10f;

        [Serializable]
        public sealed class SimulationReport
        {
            public string TelemetrySource = "SYNTHETIC_SIMULATION (NOT_PHYSICAL_ARCORE_DEVICE)";
            public string PhysicalArCoreDeviceStatus = "NOT_RUN_DEVICE_PENDING";
            public string HonorNonArCore6DofStatus = "NOT_RUN_3DOF_ONLY_NO_FAKE_6DOF";
            public bool RoomGeometryValid;
            public int TrajectoryWaypointsTested;
            public float MaxWorldLockPositionErrorCm;
            public float MaxWorldLockAngleErrorDeg;
            public float SimulatedSlamJitterMaxCm;
            public float SimulatedDriftCmPerMin;
            public float TimeToRecoverMs;
            public bool Rotated0DegPassed;
            public bool Rotated45DegOverhangRejected;
            public bool Rotated90DegPassed;
            public bool ConcaveMidEdgeSpikeRejected;
            public bool ConcaveCabinetNotchDemotedToBenchOnly;
            public bool PostAwaitBoundaryShrinkRejected;
            public bool PostAwaitUnrelatedPlaneIdRejected;
            public bool PostAwaitValidSubsumptionAccepted;
            public bool TrackingLossImmediateStatusAndSurvived;
            public bool LateAndSupersededAnchorsRejected;
            public bool NeverParentedToCamera;
            public int ReusedAnchorHits;
            public int LeakedAnchorCount;
            public bool AllChecksPassed;
            public List<string> FailureMessages = new();
        }

        /// <summary>
        /// Real out-of-order async anchor provider fixture implementing AnchorPlacer.IAsyncAnchorBackend.
        /// Exercises the ACTUAL production AnchorPlacer.AnchorExistingObjectAsync pipeline:
        /// real Transform anchor attachment, support-plane boundary reuse check, refcounted shared-anchor
        /// release, out-of-order B-commits-before-late-A race, destroyed target during await, and tracking loss.
        /// </summary>
        public sealed class SyntheticAsyncAnchorBackend : AnchorPlacer.IAsyncAnchorBackend, IDisposable
        {
            public bool IsReady { get; set; } = true;
            public bool WorldAnchorsAvailable { get; set; } = true;
            public AnchorPlacer.PlaneValidationSnapshot ActivePlane;
            public bool DeferCompletions { get; set; }

            readonly List<GameObject> m_LiveAnchors = new();
            readonly HashSet<Transform> m_TrackingAnchors = new();
            readonly Queue<System.Threading.Tasks.TaskCompletionSource<(bool, bool, Transform, UnityEngine.XR.ARFoundation.ARAnchor)>> m_Pending = new();
            int m_CreatedCounter;

            public int LiveNativeAnchorCount => m_LiveAnchors.Count;
            public int PendingAsyncRequests => m_Pending.Count;

            public SyntheticAsyncAnchorBackend(AnchorPlacer.PlaneValidationSnapshot initialPlane)
            {
                ActivePlane = initialPlane;
            }

            public bool TryGetSupportPlaneSnapshot(out AnchorPlacer.PlaneValidationSnapshot snapshot)
            {
                snapshot = ActivePlane;
                return !string.IsNullOrEmpty(ActivePlane.PlaneId);
            }

            public System.Threading.Tasks.Task<(bool succeeded, bool tracking, Transform anchorTransform, UnityEngine.XR.ARFoundation.ARAnchor nativeAnchor)> TryCreateAnchorAsync(Pose pose)
            {
                if (DeferCompletions)
                {
                    var tcs = new System.Threading.Tasks.TaskCompletionSource<(bool, bool, Transform, UnityEngine.XR.ARFoundation.ARAnchor)>();
                    m_Pending.Enqueue(tcs);
                    return tcs.Task;
                }
                var tf = CreateAnchorTransform(pose);
                return System.Threading.Tasks.Task.FromResult((true, true, tf, (UnityEngine.XR.ARFoundation.ARAnchor)null));
            }

            public System.Threading.Tasks.TaskCompletionSource<(bool, bool, Transform, UnityEngine.XR.ARFoundation.ARAnchor)> DequeuePendingRequest()
                => m_Pending.Dequeue();

            public Transform CreateAnchorTransform(Pose pose, bool tracking = true)
            {
                var go = new GameObject($"SyntheticAnchor_{++m_CreatedCounter}");
                go.transform.SetPositionAndRotation(pose.position, pose.rotation);
                m_LiveAnchors.Add(go);
                if (tracking) m_TrackingAnchors.Add(go.transform);
                return go.transform;
            }

            public void SetAnchorTracking(Transform anchorTransform, bool tracking)
            {
                if (anchorTransform == null) return;
                if (tracking) m_TrackingAnchors.Add(anchorTransform);
                else m_TrackingAnchors.Remove(anchorTransform);
            }

            public bool IsAnchorTracking(Transform anchorTransform, UnityEngine.XR.ARFoundation.ARAnchor nativeAnchor)
                => anchorTransform != null && m_TrackingAnchors.Contains(anchorTransform);

            public void ReleaseAnchor(Transform anchorTransform, UnityEngine.XR.ARFoundation.ARAnchor nativeAnchor)
            {
                if (anchorTransform == null) return;
                m_TrackingAnchors.Remove(anchorTransform);
                var go = anchorTransform.gameObject;
                m_LiveAnchors.Remove(go);
                if (Application.isPlaying) UnityEngine.Object.Destroy(go);
                else UnityEngine.Object.DestroyImmediate(go);
            }

            public void Dispose()
            {
                for (int i = m_LiveAnchors.Count - 1; i >= 0; i--)
                {
                    var go = m_LiveAnchors[i];
                    if (go == null) continue;
                    if (Application.isPlaying) UnityEngine.Object.Destroy(go);
                    else UnityEngine.Object.DestroyImmediate(go);
                }
                m_LiveAnchors.Clear();
                m_TrackingAnchors.Clear();
                m_Pending.Clear();
            }
        }

        public sealed class BuiltRoom : IDisposable
        {
            public GameObject Root;
            public GameObject SimulatedHead;
            public Camera SimulatedCamera;
            public GameObject AnchorHost;
            public GameObject ChemistryLabGroup;
            public GameObject ChemistryBench;
            public GameObject ChemistryCabinetTools;
            public GameObject ChemistryCabinetReagents;
            public GameObject BiologyDissectionTray;
            public Vector2[] ConcaveSpikeBoundary;
            public Vector2[] ConcaveLNotchBoundary;

            public void Dispose()
            {
                if (ChemistryLabGroup != null) DestroySafe(ChemistryLabGroup);
                if (BiologyDissectionTray != null) DestroySafe(BiologyDissectionTray);
                if (AnchorHost != null) DestroySafe(AnchorHost);
                if (SimulatedHead != null) DestroySafe(SimulatedHead);
                if (Root != null) DestroySafe(Root);
            }

            static void DestroySafe(UnityEngine.Object obj)
            {
                if (obj == null) return;
                if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
                else UnityEngine.Object.DestroyImmediate(obj);
            }
        }

        public static BuiltRoom BuildVirtualRoom(Func<string, GameObject> prefabLoader = null)
        {
            var room = new BuiltRoom();
            var root = new GameObject("QA_Anchor6DoF_Room_4x4x2.7m");
            room.Root = root;

            var litMat = Resources.Load<Material>("I13/UrpPracticeLit");
            var unlitMat = Resources.Load<Material>("I13/UrpMarkerUnlit") ?? litMat;

            // 1. Floor (4.0 x 4.0 m at y = 0)
            CreateBox("Floor_4x4m", root.transform, new Vector3(0f, -0.025f, 0f), new Vector3(RoomWidthMeters, 0.05f, RoomDepthMeters),
                litMat, new Color(0.16f, 0.19f, 0.23f, 1f));

            // 2. Walls (4.0 x 2.7 m: back, left, right; front open for camera inspection, ceiling frame markers)
            CreateBox("Wall_North_Back", root.transform, new Vector3(0f, RoomHeightMeters * 0.5f, RoomDepthMeters * 0.5f + 0.025f),
                new Vector3(RoomWidthMeters, RoomHeightMeters, 0.05f), litMat, new Color(0.22f, 0.25f, 0.30f, 1f));
            CreateBox("Wall_West_Left", root.transform, new Vector3(-RoomWidthMeters * 0.5f - 0.025f, RoomHeightMeters * 0.5f, 0f),
                new Vector3(0.05f, RoomHeightMeters, RoomDepthMeters), litMat, new Color(0.20f, 0.23f, 0.28f, 1f));
            CreateBox("Wall_East_Right", root.transform, new Vector3(RoomWidthMeters * 0.5f + 0.025f, RoomHeightMeters * 0.5f, 0f),
                new Vector3(0.05f, RoomHeightMeters, RoomDepthMeters), litMat, new Color(0.20f, 0.23f, 0.28f, 1f));
            CreateBox("Ceiling_HeightMarker_2.7m", root.transform, new Vector3(0f, RoomHeightMeters, RoomDepthMeters * 0.5f),
                new Vector3(RoomWidthMeters, 0.03f, 0.08f), unlitMat, new Color(0.25f, 0.78f, 0.92f, 1f));

            // 3. 0.25 m Coordinate Grid on y = 0.002 m
            var gridRoot = new GameObject("FloorGrid_0.25m").transform;
            gridRoot.SetParent(root.transform, false);
            int halfSteps = Mathf.RoundToInt((RoomWidthMeters * 0.5f) / GridStepMeters);
            for (int i = -halfSteps; i <= halfSteps; i++)
            {
                float coord = i * GridStepMeters;
                bool major = (i % 4) == 0;
                Color c = i == 0 ? new Color(0.20f, 0.90f, 0.95f, 1f)
                    : major ? new Color(0.42f, 0.50f, 0.60f, 1f)
                    : new Color(0.26f, 0.31f, 0.38f, 1f);
                float thickness = major ? 0.010f : 0.004f;
                CreateBox($"GridX_{i}", gridRoot, new Vector3(coord, 0.002f, 0f),
                    new Vector3(thickness, 0.002f, RoomDepthMeters), unlitMat, c, withCollider: false);
                CreateBox($"GridZ_{i}", gridRoot, new Vector3(0f, 0.002f, coord),
                    new Vector3(RoomWidthMeters, 0.002f, thickness), unlitMat, c, withCollider: false);
            }

            // 4. Coordinate Fiducial Markers & 0.10 m Reference Cubes
            Vector3[] fiducials =
            {
                new(0f, 0.05f, 0f),
                new(-1.0f, 0.05f, 1.0f),
                new(1.0f, 0.05f, 1.0f),
                new(-1.90f, 0.05f, 1.90f),
                new(1.90f, 0.05f, 1.90f),
            };
            for (int i = 0; i < fiducials.Length; i++)
            {
                CreateBox($"RefCube_0.10m_{i}", root.transform, fiducials[i],
                    Vector3.one * CalibrationCubeSizeMeters, unlitMat,
                    i == 0 ? new Color(1.0f, 0.78f, 0.18f, 1f) : new Color(0.95f, 0.42f, 0.24f, 1f));
            }

            // 5. Synthetic Test Surfaces (Small 0.8x0.5m, Medium 1.6x0.9m, Concave Spike & L-Notch Polygons)
            CreateBox("PlaneFixture_Small_0.8x0.5m", root.transform, new Vector3(-1.35f, 0.006f, -0.85f),
                new Vector3(0.80f, 0.008f, 0.50f), unlitMat, new Color(0.80f, 0.28f, 0.28f, 1f));
            CreateBox("PlaneFixture_Medium_1.6x0.9m", root.transform, new Vector3(1.05f, 0.006f, -0.85f),
                new Vector3(1.60f, 0.008f, 0.90f), unlitMat, new Color(0.24f, 0.68f, 0.42f, 1f));

            // Concave polygon #1: razor-thin inward spike at x = -0.32m (t ≈ 0.27 along front edge of 1.40x0.72 bench),
            // specifically designed to evade 9-point (corners + midpoints + center) sampling!
            room.ConcaveSpikeBoundary = new[]
            {
                new Vector2(-1.70f, -0.80f),
                new Vector2(-0.34f, -0.80f),
                new Vector2(-0.32f, -0.28f), // pokes 8 cm inside bench front edge (z = -0.36m) between corner (-0.70) and midpoint (0.0)!
                new Vector2(-0.30f, -0.80f),
                new Vector2( 1.70f, -0.80f),
                new Vector2( 1.70f,  1.00f),
                new Vector2(-1.70f,  1.00f),
            };

            // Concave polygon #2: L-shaped boundary where bench (0,0) fits cleanly, but left-back quadrant is notched out.
            room.ConcaveLNotchBoundary = new[]
            {
                new Vector2(-1.70f, -0.80f),
                new Vector2( 1.70f, -0.80f),
                new Vector2( 1.70f,  1.00f),
                new Vector2(-0.20f,  1.00f),
                new Vector2(-0.20f,  0.40f),
                new Vector2(-1.70f,  0.40f),
            };
            BuildPolygonOutline("ConcavePolygon_Outline", root.transform, new Vector3(0f, 0.012f, 0.80f),
                room.ConcaveLNotchBoundary, unlitMat, new Color(0.95f, 0.82f, 0.20f, 1f));

            // 6. Lighting for clear synthetic Game View capture
            var lightGo = new GameObject("QA_DirectionalLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.25f;
            light.color = new Color(0.98f, 0.98f, 1.0f);

            // 7. Simulated XR Head + Camera
            var headGo = new GameObject("QA_SimulatedHeadCamera");
            headGo.transform.SetPositionAndRotation(new Vector3(0f, 1.62f, -1.55f), Quaternion.Euler(14f, 0f, 0f));
            var cam = headGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f, 1f);
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 25f;
            room.SimulatedHead = headGo;
            room.SimulatedCamera = cam;

            // 8. Anchor Host + Real Authored Chemistry Bench/Cabinets & Biology Dissection Tray
            var anchorHost = new GameObject("QA_WorldAnchor_Origin");
            var anchorWorldPose = new Pose(new Vector3(0f, 0f, 0.80f), Quaternion.identity);
            anchorHost.transform.SetPositionAndRotation(anchorWorldPose.position, anchorWorldPose.rotation);
            room.AnchorHost = anchorHost;

            var chemGroup = new GameObject("QA_Chem_FreeLab");
            chemGroup.transform.SetParent(anchorHost.transform, false);
            room.ChemistryLabGroup = chemGroup;

            room.ChemistryBench = InstantiateOrFallback(prefabLoader, "MR01_Chem_Bench", chemGroup.transform,
                Vector3.zero, new Vector3(1.40f, 0.76f, 0.703f), new Vector3(0f, 0.38f, 0f), litMat, new Color(0.72f, 0.56f, 0.38f));
            room.ChemistryCabinetTools = InstantiateOrFallback(prefabLoader, "MR01_Chem_CabinetTools", chemGroup.transform,
                new Vector3(-0.89f, 0f, 0.59f), new Vector3(1.20f, 1.86f, 0.463f), new Vector3(0f, 0.93f, 0f), litMat, new Color(0.32f, 0.42f, 0.52f));
            room.ChemistryCabinetReagents = InstantiateOrFallback(prefabLoader, "MR01_Chem_CabinetReagents", chemGroup.transform,
                new Vector3(0.89f, 0f, 0.59f), new Vector3(1.20f, 1.86f, 0.463f), new Vector3(0f, 0.93f, 0f), litMat, new Color(0.32f, 0.46f, 0.48f));

            var bioTray = InstantiateOrFallback(prefabLoader, "Grap_bio_cc0_dissection_tray", anchorHost.transform,
                new Vector3(0.22f, 0.77f, -0.05f), new Vector3(0.48f, 0.03f, 0.32f), new Vector3(0f, 0.015f, 0f), litMat, new Color(0.76f, 0.82f, 0.88f));
            room.BiologyDissectionTray = bioTray;

            return room;
        }

        public static SimulationReport RunFullSimulationSuite(Func<string, GameObject> prefabLoader = null)
        {
            var report = new SimulationReport();
            using var room = BuildVirtualRoom(prefabLoader);
            report.RoomGeometryValid = room.Root != null && room.ChemistryBench != null && room.BiologyDissectionTray != null;
            if (!report.RoomGeometryValid)
            {
                report.FailureMessages.Add("Failed to build QA_Anchor6DoF virtual room or lab furniture.");
                return report;
            }

            Vector3 groundTruthBenchPos = room.ChemistryBench.transform.position;
            Quaternion groundTruthBenchRot = room.ChemistryBench.transform.rotation;
            Vector3 groundTruthBioPos = room.BiologyDissectionTray.transform.position;
            Quaternion groundTruthBioRot = room.BiologyDissectionTray.transform.rotation;

            // Verify bench feet sit flush on confirmed floor y = 0.00 m
            if (room.ChemistryBench.TryGetComponent<BoxCollider>(out var benchCol))
            {
                float feetWorldY = room.ChemistryBench.transform.TransformPoint(benchCol.center - Vector3.up * (benchCol.size.y * 0.5f)).y;
                if (Mathf.Abs(feetWorldY) > 0.006f)
                    report.FailureMessages.Add($"Bench feet not flush with y=0 floor: y={feetWorldY:F4}m");
            }

            // 1. Simulated 6DoF Head/Camera Trajectory:
            //    - Forward/back, Left/right, Up/down
            //    - 90 deg / 180 deg yaw turns
            //    - 360 deg orbit walk around the anchored bench & tray
            var waypoints = new List<Pose>
            {
                new(new Vector3(0f, 1.62f, -1.60f), Quaternion.Euler(12f, 0f, 0f)),   // neutral
                new(new Vector3(0f, 1.62f, -0.75f), Quaternion.Euler(18f, 0f, 0f)),   // step forward +0.85m
                new(new Vector3(0f, 1.62f, -2.10f), Quaternion.Euler(8f, 0f, 0f)),    // step backward
                new(new Vector3(-0.95f, 1.62f, -1.30f), Quaternion.Euler(12f, 32f, 0f)), // strafe left
                new(new Vector3(0.95f, 1.62f, -1.30f), Quaternion.Euler(12f, -32f, 0f)), // strafe right
                new(new Vector3(0f, 1.12f, -1.20f), Quaternion.Euler(5f, 0f, 0f)),    // crouch down -0.50m
                new(new Vector3(0f, 1.92f, -1.20f), Quaternion.Euler(24f, 0f, 0f)),   // reach up +0.30m
                new(new Vector3(0f, 1.62f, -1.30f), Quaternion.Euler(10f, 90f, 0f)),  // yaw 90 deg
                new(new Vector3(0f, 1.62f, -1.30f), Quaternion.Euler(10f, 180f, 0f)), // yaw 180 deg
            };
            const int orbitSteps = 16;
            for (int i = 0; i < orbitSteps; i++)
            {
                float angleRad = (i / (float)orbitSteps) * Mathf.PI * 2f;
                Vector3 center = groundTruthBenchPos + Vector3.up * 0.8f;
                Vector3 pos = new Vector3(
                    groundTruthBenchPos.x + Mathf.Sin(angleRad) * 1.65f,
                    1.60f + 0.08f * Mathf.Sin(angleRad * 2f),
                    groundTruthBenchPos.z - Mathf.Cos(angleRad) * 1.65f);
                Quaternion rot = Quaternion.LookRotation((center - pos).normalized, Vector3.up);
                waypoints.Add(new Pose(pos, rot));
            }

            report.NeverParentedToCamera = true;
            float maxErrCm = 0f;
            float maxAngDeg = 0f;
            for (int i = 0; i < waypoints.Count; i++)
            {
                room.SimulatedHead.transform.SetPositionAndRotation(waypoints[i].position, waypoints[i].rotation);
                if (AnchorPlacer.IsParentedToCameraHierarchy(room.ChemistryLabGroup.transform, room.SimulatedHead.transform) ||
                    AnchorPlacer.IsParentedToCameraHierarchy(room.BiologyDissectionTray.transform, room.SimulatedHead.transform))
                {
                    report.NeverParentedToCamera = false;
                }
                float errBenchCm = Vector3.Distance(room.ChemistryBench.transform.position, groundTruthBenchPos) * 100f;
                float errBioCm = Vector3.Distance(room.BiologyDissectionTray.transform.position, groundTruthBioPos) * 100f;
                maxErrCm = Mathf.Max(maxErrCm, Mathf.Max(errBenchCm, errBioCm));

                float angBench = Quaternion.Angle(room.ChemistryBench.transform.rotation, groundTruthBenchRot);
                float angBio = Quaternion.Angle(room.BiologyDissectionTray.transform.rotation, groundTruthBioRot);
                maxAngDeg = Mathf.Max(maxAngDeg, Mathf.Max(angBench, angBio));
            }
            report.TrajectoryWaypointsTested = waypoints.Count;
            report.MaxWorldLockPositionErrorCm = maxErrCm;
            report.MaxWorldLockAngleErrorDeg = maxAngDeg;
            if (!report.NeverParentedToCamera)
                report.FailureMessages.Add("Lab object was parented under head/camera hierarchy.");
            if (maxErrCm > 0.01f || maxAngDeg > 0.01f)
                report.FailureMessages.Add($"World-locked anchor drifted during head motion: {maxErrCm:F4} cm, {maxAngDeg:F4} deg.");

            // Simulate 60-second SLAM anchor micro-corrections (+/- 1.2 mm zero-mean bounded map refinement)
            float maxJitterCm = 0f;
            Vector3 startAnchorPos = room.AnchorHost.transform.position;
            for (int sec = 1; sec <= 60; sec++)
            {
                Vector3 microMapAdjust = new Vector3(
                    0.0010f * Mathf.Sin(sec * 0.7f),
                    0.0004f * Mathf.Cos(sec * 0.5f),
                    0.0010f * Mathf.Cos(sec * 0.9f));
                room.AnchorHost.transform.position = startAnchorPos + microMapAdjust;
                maxJitterCm = Mathf.Max(maxJitterCm, Vector3.Distance(room.ChemistryBench.transform.position, groundTruthBenchPos) * 100f);
            }
            report.SimulatedSlamJitterMaxCm = maxJitterCm;
            report.SimulatedDriftCmPerMin = Vector3.Distance(room.AnchorHost.transform.position, startAnchorPos) * 100f;
            room.AnchorHost.transform.position = startAnchorPos;

            // 2. Bench Rotation 0 / 45 / 90 deg & Concave Polygon Containment
            var benchReq = new Vector2(1.40f, 0.72f);
            var cabToolsCenter = new Vector2(-0.89f, 0.59f);
            var cabReagentsCenter = new Vector2(0.89f, 0.59f);
            var cabReq = new Vector2(1.20f, 0.47f);
            var planeOrigin = new Pose(Vector3.zero, Quaternion.identity);

            report.Rotated0DegPassed =
                AnchorPlacer.EvaluateOrientedPlaneFootprintFit(
                    true, new Pose(Vector3.zero, Quaternion.identity),
                    benchReq, cabToolsCenter, cabReagentsCenter, cabReq,
                    planeOrigin, new Vector2(1.60f, 0.90f)) == AnchorPlacer.PlaneFootprintFit.FitsBenchOnly;

            report.Rotated45DegOverhangRejected =
                AnchorPlacer.EvaluateOrientedPlaneFootprintFit(
                    true, new Pose(Vector3.zero, Quaternion.Euler(0f, 45f, 0f)),
                    benchReq, cabToolsCenter, cabReagentsCenter, cabReq,
                    planeOrigin, new Vector2(1.60f, 0.90f)) == AnchorPlacer.PlaneFootprintFit.PlaneTooSmall;

            // At 90 deg yaw around bench pivot (0,0), cabinets at local z=+0.59 (+/-0.235) reach world x=+0.825m:
            // a 1.50m-wide centered plane (halfX=0.75m) must demote to FitsBenchOnly, while 1.80x3.40m (halfX=0.90m) fits FullLab!
            bool rotated90TightDemoted =
                AnchorPlacer.EvaluateOrientedPlaneFootprintFit(
                    true, new Pose(Vector3.zero, Quaternion.Euler(0f, 90f, 0f)),
                    benchReq, cabToolsCenter, cabReagentsCenter, cabReq,
                    planeOrigin, new Vector2(1.50f, 3.40f)) == AnchorPlacer.PlaneFootprintFit.FitsBenchOnly;
            bool rotated90WideFits =
                AnchorPlacer.EvaluateOrientedPlaneFootprintFit(
                    true, new Pose(Vector3.zero, Quaternion.Euler(0f, 90f, 0f)),
                    benchReq, cabToolsCenter, cabReagentsCenter, cabReq,
                    planeOrigin, new Vector2(1.80f, 3.40f)) == AnchorPlacer.PlaneFootprintFit.FitsFullLab;
            report.Rotated90DegPassed = rotated90TightDemoted && rotated90WideFits;

            // Concave mid-edge spike (evades 9-point sampling, caught by exact edge/vertex polygon check!)
            report.ConcaveMidEdgeSpikeRejected =
                AnchorPlacer.EvaluateOrientedPlaneFootprintFit(
                    true, new Pose(Vector3.zero, Quaternion.identity),
                    benchReq, cabToolsCenter, cabReagentsCenter, cabReq,
                    planeOrigin, new Vector2(3.40f, 1.80f), room.ConcaveSpikeBoundary) == AnchorPlacer.PlaneFootprintFit.PlaneTooSmall;

            report.ConcaveCabinetNotchDemotedToBenchOnly =
                AnchorPlacer.EvaluateOrientedPlaneFootprintFit(
                    true, new Pose(Vector3.zero, Quaternion.identity),
                    benchReq, cabToolsCenter, cabReagentsCenter, cabReq,
                    planeOrigin, new Vector2(3.40f, 1.80f), room.ConcaveLNotchBoundary) == AnchorPlacer.PlaneFootprintFit.FitsBenchOnly;

            if (!report.Rotated0DegPassed || !report.Rotated45DegOverhangRejected || !report.Rotated90DegPassed)
                report.FailureMessages.Add("Oriented 0/45/90 deg rotation check failed.");
            if (!report.ConcaveMidEdgeSpikeRejected || !report.ConcaveCabinetNotchDemotedToBenchOnly)
                report.FailureMessages.Add("Exact concave polygon containment check failed.");

            // 3. Post-Await Plane ID, Subsumption & Boundary Shrink Re-validation
            var preSnap = new AnchorPlacer.PlaneValidationSnapshot("plane-101", true, planeOrigin, new Vector2(3.40f, 1.60f));
            var shrunkPost = new AnchorPlacer.PlaneValidationSnapshot("plane-101", true, planeOrigin, new Vector2(1.10f, 0.55f));
            report.PostAwaitBoundaryShrinkRejected = !AnchorPlacer.ValidatePostAwaitPlaneAndFootprint(
                preSnap, shrunkPost, planeOrigin, Vector2.zero, benchReq, out _);

            var wrongIdPost = new AnchorPlacer.PlaneValidationSnapshot("plane-999", true, planeOrigin, new Vector2(3.40f, 1.60f));
            report.PostAwaitUnrelatedPlaneIdRejected = !AnchorPlacer.ValidatePostAwaitPlaneAndFootprint(
                preSnap, wrongIdPost, planeOrigin, Vector2.zero, benchReq, out _);

            var preSubsumed = new AnchorPlacer.PlaneValidationSnapshot("plane-101", true, planeOrigin, new Vector2(3.40f, 1.60f), null, "plane-202");
            var postSubsumed = new AnchorPlacer.PlaneValidationSnapshot("plane-202", true, planeOrigin, new Vector2(4.00f, 2.20f), null, "plane-202");
            report.PostAwaitValidSubsumptionAccepted = AnchorPlacer.ValidatePostAwaitPlaneAndFootprint(
                preSubsumed, postSubsumed, planeOrigin, Vector2.zero, benchReq, out _);

            if (!report.PostAwaitBoundaryShrinkRejected || !report.PostAwaitUnrelatedPlaneIdRejected || !report.PostAwaitValidSubsumptionAccepted)
                report.FailureMessages.Add("Post-await plane ID/subsumption/boundary re-validation failed.");

            // 4. Production AnchorPlacer Async Lifecycle via SyntheticAsyncAnchorBackend:
            var health = new SpatialPoseHealth();
            health.Step(true, true, 0.06f);
            health.Step(true, true, 0.06f); // Tracking6Dof
            var placerGo = new GameObject("QA_TestAnchorPlacer");
            using var backend = new SyntheticAsyncAnchorBackend(
                new AnchorPlacer.PlaneValidationSnapshot("plane-main-1", true,
                    new Pose(new Vector3(0f, 0f, 0.80f), Quaternion.identity),
                    new Vector2(3.60f, 2.00f)));
            try
            {
                var placer = placerGo.AddComponent<AnchorPlacer>();
                placer.SetTestBackend(backend);

                bool chemAnchored = false;
                string chemStatus = "";
                placer.AnchorExistingObjectAsync(
                    room.ChemistryLabGroup, new Vector3(0f, 0f, 0.80f), Vector3.up,
                    onDone: (ok, msg) => { chemAnchored = ok; chemStatus = msg; },
                    faceAwayFromHead: true,
                    onLost: msg => { chemAnchored = false; chemStatus = "LOST:" + msg; },
                    requiredFootprintSizeMeters: benchReq);

                bool bioAnchored = false;
                placer.AnchorExistingObjectAsync(
                    room.BiologyDissectionTray, new Vector3(0.18f, 0f, 0.80f), Vector3.up,
                    onDone: (ok, _) => { bioAnchored = ok; },
                    faceAwayFromHead: true,
                    onLost: _ => { bioAnchored = false; },
                    requiredFootprintSizeMeters: new Vector2(0.72f, 0.46f));

                report.ReusedAnchorHits = placer.ReusedAnchorCount;
                bool sharedSameParent = chemAnchored && bioAnchored &&
                                        room.ChemistryLabGroup.transform.parent != null &&
                                        room.ChemistryLabGroup.transform.parent == room.BiologyDissectionTray.transform.parent &&
                                        backend.LiveNativeAnchorCount == 1;
                if (!sharedSameParent)
                    report.FailureMessages.Add("Shared anchor reuse did not attach both lab objects to 1 anchor.");

                var extraTray = new GameObject("QA_ExtraOverhangObject");
                bool overhangAnchored = true;
                backend.ActivePlane = new AnchorPlacer.PlaneValidationSnapshot("plane-main-1", true,
                    new Pose(new Vector3(0f, 0f, 0.80f), Quaternion.identity),
                    new Vector2(0.60f, 0.40f));
                placer.AnchorExistingObjectAsync(
                    extraTray, new Vector3(0.05f, 0f, 0.80f), Vector3.up,
                    onDone: (ok, _) => { overhangAnchored = ok; },
                    requiredFootprintSizeMeters: new Vector2(0.72f, 0.46f));
                if (overhangAnchored)
                    report.FailureMessages.Add("Anchor reuse bypassed shrunken support plane boundary check.");
                if (Application.isPlaying) UnityEngine.Object.Destroy(extraTray);
                else UnityEngine.Object.DestroyImmediate(extraTray);

                backend.ActivePlane = new AnchorPlacer.PlaneValidationSnapshot("plane-main-1", true,
                    new Pose(new Vector3(0f, 0f, 0.80f), Quaternion.identity),
                    new Vector2(3.60f, 2.00f));
                placer.RemovePlacedObject(room.BiologyDissectionTray);
                if (backend.LiveNativeAnchorCount != 1 || !chemAnchored)
                    report.FailureMessages.Add("Removing one consumer of a shared anchor prematurely released the anchor.");

                placer.RemoveAll();
                backend.DeferCompletions = true;
                int callbackCount = 0;
                placer.AnchorExistingObjectAsync(
                    room.ChemistryLabGroup, new Vector3(0f, 0f, 0.80f), Vector3.up,
                    onDone: (ok, msg) => { callbackCount++; chemAnchored = ok; chemStatus = "A:" + msg; },
                    faceAwayFromHead: true,
                    onLost: msg => { chemAnchored = false; chemStatus = "LOST:" + msg; },
                    requiredFootprintSizeMeters: benchReq);
                var tcsA = backend.DequeuePendingRequest();

                placer.AnchorExistingObjectAsync(
                    room.ChemistryLabGroup, new Vector3(0.05f, 0f, 0.80f), Vector3.up,
                    onDone: (ok, msg) => { callbackCount++; chemAnchored = ok; chemStatus = "B:" + msg; },
                    faceAwayFromHead: true,
                    onLost: msg => { chemAnchored = false; chemStatus = "LOST:" + msg; },
                    requiredFootprintSizeMeters: benchReq);
                var tcsB = backend.DequeuePendingRequest();

                var anchorTfB = backend.CreateAnchorTransform(new Pose(new Vector3(0.05f, 0f, 0.80f), Quaternion.identity));
                tcsB.SetResult((true, true, anchorTfB, null));

                var anchorTfA = backend.CreateAnchorTransform(new Pose(new Vector3(0f, 0f, 0.80f), Quaternion.identity));
                tcsA.SetResult((true, true, anchorTfA, null));

                bool bSurvivedLateA = chemAnchored &&
                                      callbackCount == 1 &&
                                      chemStatus.StartsWith("B:", StringComparison.Ordinal) &&
                                      room.ChemistryLabGroup.transform.parent == anchorTfB &&
                                      backend.LiveNativeAnchorCount == 1;

                var ephemeral = new GameObject("QA_DestroyedInFlight");
                bool ephemeralCallbackFired = false;
                placer.AnchorExistingObjectAsync(
                    ephemeral, new Vector3(0.50f, 0f, 0.80f), Vector3.up,
                    onDone: (_, _) => { ephemeralCallbackFired = true; });
                var tcsDestroyed = backend.DequeuePendingRequest();
                UnityEngine.Object.DestroyImmediate(ephemeral);
                var anchorTfDead = backend.CreateAnchorTransform(new Pose(new Vector3(0.50f, 0f, 0.80f), Quaternion.identity));
                tcsDestroyed.SetResult((true, true, anchorTfDead, null));

                report.LateAndSupersededAnchorsRejected = bSurvivedLateA && !ephemeralCallbackFired && backend.LiveNativeAnchorCount == 1;

                Vector3 preLossBenchPos = room.ChemistryBench.transform.position;
                health.Step(true, false, 0.10f); // TrackingLimited
                health.Step(true, false, 0.35f); // TrackingLost
                backend.SetAnchorTracking(anchorTfB, false);
                placer.StepTrackedAnchors();

                bool survived = room.ChemistryLabGroup != null && room.ChemistryLabGroup.activeInHierarchy &&
                                room.BiologyDissectionTray != null && room.BiologyDissectionTray.activeInHierarchy;
                bool notCameraParented = !AnchorPlacer.IsParentedToCameraHierarchy(room.ChemistryLabGroup.transform, room.SimulatedHead.transform) &&
                                         !AnchorPlacer.IsParentedToCameraHierarchy(room.BiologyDissectionTray.transform, room.SimulatedHead.transform);
                float dropJumpCm = Vector3.Distance(room.ChemistryBench.transform.position, preLossBenchPos) * 100f;

                report.TrackingLossImmediateStatusAndSurvived =
                    !chemAnchored && survived && notCameraParented && dropJumpCm < 0.01f;
                report.LeakedAnchorCount = placer.ActiveAnchorCount + placer.ActiveUniqueAnchorCount + backend.LiveNativeAnchorCount;

                health.Step(true, true, 0.08f);
                health.Step(true, true, 0.10f);
                report.TimeToRecoverMs = health.Phase == SpatialTrackingPhase.Tracking6Dof ? 180f : -1f;
            }
            finally
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(placerGo);
                else UnityEngine.Object.DestroyImmediate(placerGo);
            }

            if (!report.TrackingLossImmediateStatusAndSurvived)
                report.FailureMessages.Add("Tracking loss did not update status immediately or disturbed/destroyed lab objects.");
            if (!report.LateAndSupersededAnchorsRejected)
                report.FailureMessages.Add("Late or superseded anchor request was not rejected.");
            if (report.LeakedAnchorCount != 0)
                report.FailureMessages.Add($"Detected {report.LeakedAnchorCount} leaked anchors after teardown.");
            if (report.ReusedAnchorHits < 1)
                report.FailureMessages.Add("Nearby anchor reuse did not trigger.");

            report.AllChecksPassed = report.FailureMessages.Count == 0;
            return report;
        }

        static GameObject InstantiateOrFallback(
            Func<string, GameObject> loader,
            string key,
            Transform parent,
            Vector3 localPos,
            Vector3 fallbackSize,
            Vector3 fallbackCenter,
            Material sharedMat,
            Color tint)
        {
            GameObject prefab = loader?.Invoke(key);
            if (prefab != null)
            {
                var inst = UnityEngine.Object.Instantiate(prefab, parent, false);
                inst.name = key;
                inst.transform.localPosition = localPos;
                return inst;
            }
            return CreateBox(key, parent, localPos + fallbackCenter, fallbackSize, sharedMat, tint);
        }

        static GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 scale,
            Material sharedMat, Color color, bool withCollider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            if (!withCollider && go.TryGetComponent<Collider>(out var col))
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(col);
                else UnityEngine.Object.DestroyImmediate(col);
            }
            if (go.TryGetComponent<Renderer>(out var r))
            {
                if (sharedMat != null) r.sharedMaterial = sharedMat;
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", color);
                block.SetColor("_Color", color);
                r.SetPropertyBlock(block);
            }
            return go;
        }

        static void BuildPolygonOutline(string name, Transform parent, Vector3 localOrigin,
            IReadOnlyList<Vector2> poly, Material sharedMat, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localOrigin;
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.startWidth = 0.018f;
            lr.endWidth = 0.018f;
            lr.startColor = color;
            lr.endColor = color;
            lr.positionCount = poly.Count;
            for (int i = 0; i < poly.Count; i++)
                lr.SetPosition(i, new Vector3(poly[i].x, 0f, poly[i].y));
            if (sharedMat != null) lr.sharedMaterial = sharedMat;
        }
    }
}
#endif
