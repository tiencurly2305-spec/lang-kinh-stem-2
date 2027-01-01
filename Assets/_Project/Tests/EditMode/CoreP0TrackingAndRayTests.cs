using AuraHands;
using CardboardXR.Demos;
using CardboardXR.Demos.Chemistry;
using CardboardXR.Gemini.MR01;
using CardboardXR.Hands;
using CardboardXR.Stereo;
using NUnit.Framework;
using UnityEngine;

namespace CardboardXR.Stereo.Tests
{
    public class CoreP0TrackingAndRayTests
    {
        [TestCase("NO_NATIVE_FRAME",true)]
        [TestCase("FRAME_TIMESTAMP_MISMATCH",true)]
        [TestCase("ACTIVE_PHYSICAL_ID_UNAVAILABLE",true)]
        [TestCase("ACTIVE_NOT_MAIN",false)]
        [TestCase("CONFIG_NOT_MAIN",false)]
        [TestCase("CAPTURE_STOPPED",false)]
        public void OnlyMissingFrameEvidenceCanBeTransient(string reason,bool expected)
            => Assert.AreEqual(expected,MrCamera.IsTransientFrameRejection(reason));

        [Test]
        public void ThermalSevereCutsLoadAndNeedsThreeCoolPollsToRestore()
        {
            int cool=0;
            int level=PerformanceLog.NextThermalLevel(0,3,ref cool);
            Assert.AreEqual(2,level);
            level=PerformanceLog.NextThermalLevel(level,2,ref cool);
            Assert.AreEqual(2,level);
            for(int i=0;i<2;i++)
            {
                level=PerformanceLog.NextThermalLevel(level,1,ref cool);
                Assert.AreEqual(2,level);
            }
            Assert.AreEqual(0,PerformanceLog.NextThermalLevel(level,1,ref cool));
        }

        [Test]
        public void ExposurePoseUsesNativeCameraWorldBasisWhenFollowingAr()
        {
            var origin = new Pose(new Vector3(2, 3, 4), Quaternion.Euler(0, 90, 0));
            var exposure = new Pose(new Vector3(0, 0, 1), Quaternion.Euler(0, 20, 0));
            var result = HeadPoseFusion.MapExposurePose(origin, exposure);
            Assert.That(Vector3.Distance(result.position, new Vector3(3, 3, 4)), Is.LessThan(1e-4f));
            Assert.That(Quaternion.Angle(result.rotation, Quaternion.Euler(0, 110, 0)), Is.LessThan(.01f));
        }

        [Test]
        public void RetryKeepsVerifiedArSessionWhenOnlyHandsNeedRecovery()
        {
            Assert.IsTrue(MrCamera.ShouldKeepArSessionOnRetry(true, true, true, true, true));
            Assert.IsTrue(MrCamera.ShouldKeepArSessionOnRetry(true, true, false, false, false));
            Assert.IsFalse(MrCamera.ShouldKeepArSessionOnRetry(true, true, true, true, false));
            Assert.IsFalse(MrCamera.ShouldKeepArSessionOnRetry(false, true, true, true, true));
            // A healthy camera is not restarted merely because positional tracking is lost.
            Assert.IsTrue(MrCamera.ShouldKeepArSessionOnRetry(true, false, true, true, true));
            Assert.IsFalse(MrCamera.ShouldKeepArSessionOnRetry(true, false, true, false, true));
            Assert.IsTrue(MrCamera.ShouldKeepArSessionOnRetry(true, false, false, true, false));
        }

        [Test]
        public void RepeatedFramesCannotRefreshCameraAfterStall()
        {
            long stamp = -1;
            float received = 0f;
            Assert.IsTrue(CameraClock.AdvanceFrame(100, 1f, ref stamp, ref received));
            foreach (long? invalid in new long?[] { null, 0, 100, 99, 100 })
                Assert.IsFalse(CameraClock.AdvanceFrame(invalid, 3f, ref stamp, ref received));
            Assert.AreEqual(1f, received);
            Assert.AreEqual(100L, stamp);
            Assert.IsTrue(CameraClock.AdvanceFrame(101, 4f, ref stamp, ref received));
            Assert.AreEqual(4f, received);
        }

        [Test]
        public void AnchorRequestGateRejectsLateAsyncReturnAfterTrackingLossOr3DofSwitch()
        {
            var gate = new AnchorPlacer.AnchorRequestGate();
            const int benchKey = 101;

            // 1. Start placing bench in valid 6DoF
            var (epoch1, ticket1) = gate.Begin(benchKey);
            Assert.AreEqual(1, gate.PendingCount);

            // 2. Tracking lost / switched to 3DoF while TryAddAnchorAsync is in flight
            gate.InvalidateAll();
            Assert.AreEqual(0, gate.PendingCount);

            // 3. Late async anchor returns success -> MUST be rejected (never false 6DoF success)
            Assert.IsFalse(gate.TryCommit(
                benchKey, epoch1, ticket1,
                hostReady: true, worldAnchorsAvailable: true,
                targetActive: true, anchorSucceeded: true, anchorTracking: true),
                "Late anchor returning after tracking loss / InvalidateAll must be rejected");

            // 4. Tracking recovers: rapid double request -> stale ticket rejected, latest commits
            var (epoch2, staleTicket) = gate.Begin(benchKey);
            var (epoch3, latestTicket) = gate.Begin(benchKey);
            Assert.AreEqual(epoch2, epoch3);
            Assert.IsFalse(gate.TryCommit(benchKey, epoch2, staleTicket, true, true, true, true, true),
                "Superseded anchor ticket must be rejected");
            Assert.IsFalse(gate.TryCommit(benchKey, epoch3, latestTicket, true, true, true, true, anchorTracking: false),
                "Anchor whose trackingState != Tracking must be rejected");

            // 5. Clean valid commit after recovery succeeds once (one-shot)
            var (epoch4, okTicket) = gate.Begin(benchKey);
            Assert.IsTrue(gate.TryCommit(benchKey, epoch4, okTicket, true, true, true, true, true));
            Assert.IsFalse(gate.TryCommit(benchKey, epoch4, okTicket, true, true, true, true, true),
                "Ticket must be one-shot and cannot commit twice");
        }

        [Test]
        public void SpatialPoseHealthTransitionsHonest3DofAndTrackingLossRecovery()
        {
            var health = new SpatialPoseHealth();

            // R4 allows real IMU 3DoF as fallback, explicitly without world anchors.
            Assert.AreEqual(SpatialTrackingPhase.Fallback3Dof, health.Step(false, false, 0.016f));
            Assert.IsFalse(health.WorldAnchorsAvailable);
            string waitingLabel = HeadPoseFusion.FormatTrackingModeLabel(HeadPoseFusion.Mode.ThreeDof, health.Phase, false);
            StringAssert.Contains("3DoF", waitingLabel);
            StringAssert.Contains("Không neo thật", waitingLabel);
            Assert.IsFalse(waitingLabel.Contains("Đã khóa không gian"), $"Unverified pose must never claim locked 6DoF, got: {waitingLabel}");

            // Valid 6DoF startup (> 0.10s stable translation)
            health.Step(true, true, 0.06f);
            Assert.AreEqual(SpatialTrackingPhase.Initializing, health.Phase);
            health.Step(true, true, 0.06f);
            Assert.AreEqual(SpatialTrackingPhase.Tracking6Dof, health.Phase);
            Assert.IsTrue(health.WorldAnchorsAvailable);
            StringAssert.Contains("6DoF · ARCore",
                HeadPoseFusion.FormatTrackingModeLabel(HeadPoseFusion.Mode.SixDof, health.Phase, true));

            // Tracking loss progression: TrackingLimited -> TrackingLost -> Fallback3Dof
            health.Step(true, false, 0.10f);
            Assert.AreEqual(SpatialTrackingPhase.TrackingLimited, health.Phase);
            Assert.IsFalse(health.WorldAnchorsAvailable);
            health.Step(true, false, 0.25f);
            health.Step(true, false, 0.10f);
            Assert.AreEqual(SpatialTrackingPhase.TrackingLost, health.Phase);
            Assert.IsFalse(health.WorldAnchorsAvailable);

            // Recovery: Relocalizing -> Tracking6Dof
            health.Step(true, true, 0.08f);
            Assert.AreEqual(SpatialTrackingPhase.Relocalizing, health.Phase);
            Assert.IsFalse(health.WorldAnchorsAvailable);
            health.Step(true, true, 0.10f);
            Assert.AreEqual(SpatialTrackingPhase.Tracking6Dof, health.Phase);
            Assert.IsTrue(health.WorldAnchorsAvailable);
        }

        [Test]
        public void WorldSpaceObjectStaysFixedAcrossHeadYawPitchAndTranslation()
        {
            var head = new GameObject("TestHead");
            var bench = new GameObject("TestBench");
            try
            {
                bench.transform.SetParent(head.transform, false);
                var expectedPose = new Pose(new Vector3(0.4f, 0f, 1.8f), Quaternion.Euler(0f, 20f, 0f));
                AnchorPlacer.PlaceInWorldFallback(bench.transform, expectedPose);

                // Simulate user turning head 35 deg yaw, pitching 25 deg down, and translating 30 cm
                head.transform.SetPositionAndRotation(
                    new Vector3(0.25f, -0.15f, 0.10f),
                    Quaternion.Euler(25f, 35f, -8f));

                Assert.AreEqual(0f, Vector3.Distance(expectedPose.position, bench.transform.position), 1e-5f,
                    "World-space object must not move when user turns/tilts/translates head");
                Assert.AreEqual(0f, Quaternion.Angle(expectedPose.rotation, bench.transform.rotation), 1e-4f,
                    "World-space object must not rotate with head");
            }
            finally
            {
                Object.DestroyImmediate(bench);
                Object.DestroyImmediate(head);
            }
        }

        [Test]
        public void StereoRigRejectsInvalidAndDegeneratePassthroughFrusta()
        {
            float deg40 = 40f * Mathf.Deg2Rad;
            var validFov = new Vector4(deg40, deg40, deg40, deg40);

            // Zero / negative / non-finite camera size
            Assert.IsFalse(StereoRig.TryComputePassthroughFullBleedScale(validFov, Vector2.zero, Vector2.zero, out _));
            Assert.IsFalse(StereoRig.TryComputePassthroughFullBleedScale(validFov, Vector2.zero, new Vector2(-1f, 1f), out _));
            Assert.IsFalse(StereoRig.TryComputePassthroughFullBleedScale(validFov, new Vector2(float.NaN, 0f), new Vector2(1.4f, 1.4f), out _));

            // Optical axis outside camera frustum (previously clamped to 1e-4 causing 1000x zoom!)
            Assert.IsFalse(StereoRig.TryComputePassthroughFullBleedScale(validFov, new Vector2(1.0f, 0f), new Vector2(1.4f, 1.4f), out float scale));
            Assert.AreEqual(1f, scale, "Rejected frustum must fall back cleanly to unscaled 1.0");

            // Invalid eye FOV angles (0 or >= 90 deg)
            Assert.IsFalse(StereoRig.TryComputePassthroughFullBleedScale(new Vector4(0f, deg40, deg40, deg40), Vector2.zero, new Vector2(1.4f, 1.4f), out _));
            Assert.IsFalse(StereoRig.TryComputePassthroughFullBleedScale(new Vector4(Mathf.PI * 0.5f, deg40, deg40, deg40), Vector2.zero, new Vector2(1.4f, 1.4f), out _));

            // Invalid near/far clip planes in BuildScaledProjectionMatrix must not produce NaN
            var badProj = StereoRig.BuildScaledProjectionMatrix(validFov, 0.8f, 0f, 100f);
            Assert.AreEqual(Matrix4x4.identity, badProj);

            // QA #7 near-edge regression: cx=0.6998, size=1.4, FOV=40 deg -> camLeft=0.0002, s≈0.000238 < 0.001.
            // Must return FALSE (never clamp upward to 0.001, which would make eyeLeft=0.000839 > camLeft=0.0002).
            Assert.IsFalse(StereoRig.TryComputePassthroughFullBleedScale(
                validFov, new Vector2(0.6998f, 0f), new Vector2(1.4f, 1.4f), out float nearEdgeScale),
                "Near-edge frustum (cx=0.6998, size=1.4, FOV=40) must be rejected instead of clamping upward past camLeft");
            Assert.AreEqual(1f, nearEdgeScale);
        }

        [Test]
        public void ProductionAnchorPlacerInvalidatesRequestGateOnDisableAndRejectsLateCommit()
        {
            var go = new GameObject("TestProductionAnchorPlacer");
            try
            {
                var placer = go.AddComponent<AnchorPlacer>();
                var gate = placer.RequestGate;
                Assert.IsNotNull(gate);

                var (epoch, ticket) = gate.Begin(42);
                Assert.AreEqual(1, gate.PendingCount);

                // Disabling the production AnchorPlacer component must invalidate in-flight requests
                var onDisable = typeof(AnchorPlacer).GetMethod("OnDisable",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(onDisable);
                go.SetActive(false);
                onDisable.Invoke(placer, null);
                Assert.AreEqual(0, gate.PendingCount);
                Assert.Greater(gate.Epoch, epoch);
                Assert.IsFalse(gate.TryCommit(42, epoch, ticket, true, true, true, true, true),
                    "Production AnchorPlacer OnDisable must reject late async anchor completion");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ChemistryPhysicalTiltPourStopsImmediatelyOnTrackingLossOrDirectInput()
        {
            // Active 6DoF + no touch override -> pours normally
            float activeRate = ChemistryLab.EvaluatePhysicalTiltPour(true, 60f, true, 50d,
                worldAnchorsAvailable: true, directInputActive: false);
            Assert.Greater(activeRate, 0.4f);

            // Tracking lost / 3DoF fallback while bottle is still tilted -> MUST stop immediately
            Assert.AreEqual(0f, ChemistryLab.EvaluatePhysicalTiltPour(true, 60f, true, 50d,
                worldAnchorsAvailable: false, directInputActive: false),
                "Physical tilt pour must stop immediately when 6DoF tracking is lost or in 3DoF fallback");

            // Direct touch input active while bottle is tilted -> MUST stop immediately
            Assert.AreEqual(0f, ChemistryLab.EvaluatePhysicalTiltPour(true, 60f, true, 50d,
                worldAnchorsAvailable: true, directInputActive: true),
                "Physical tilt pour must stop immediately when direct touch input owns control");
        }

        [TestCase(0)]
        [TestCase(90)]
        [TestCase(180)]
        [TestCase(270)]
        public void RgbProjectionAlignsRaysAcrossAllFourRotationsAndEdges(int rotation)
        {
            var bounds = default(RgbPreviewBounds);
            Assert.IsTrue(bounds.IncludeEye(3.6f, -0.03f, 0f, 1.2f, 1.2f, 0f, 0f));
            Assert.IsTrue(bounds.IncludeEye(3.6f, 0.03f, 0f, 1.2f, 1.2f, 0f, 0f));
            Assert.IsTrue(bounds.TryCover(1280, 720, rotation, out float w, out float h));
            bool quarter = rotation == 90 || rotation == 270;
            var uprightQuad = quarter ? new Vector3(h, w, 3.6f) : new Vector3(w, h, 3.6f);

            Assert.IsTrue(H09Capture.TryBuildRgbProjection(1280, 720, rotation, uprightQuad, false, out var lens, out var map));
            Assert.IsTrue(map.Valid);
            // Verify ray at exact left/right/bottom/center of upright quad matches quad half-extents with 0 error
            float tanHalfX = (lens.resolution.x * 0.5f) / lens.focalLength.x;
            float tanHalfY = (lens.resolution.y * 0.5f) / lens.focalLength.y;
            Assert.AreEqual(uprightQuad.x * 0.5f, tanHalfX * uprightQuad.z, 1e-4f, "Horizontal edge ray must match quad half-width");
            Assert.AreEqual(uprightQuad.y * 0.5f, tanHalfY * uprightQuad.z, 1e-4f, "Vertical/bottom edge ray must match quad half-height");

            // Invalid rotation or zero quad must be rejected
            Assert.IsFalse(H09Capture.TryBuildRgbProjection(1280, 720, 45, uprightQuad, false, out _, out _));
            Assert.IsFalse(H09Capture.TryBuildRgbProjection(1280, 720, rotation, Vector3.zero, false, out _, out _));
        }

        [Test]
        public void GeographyEarthLodGroupDisabledPreventsBlankNearRenderers()
        {
            Mr01PrefabCatalog.InvalidateCache();
            var prefab = Mr01PrefabCatalog.Get("Grap_geo_earth_layers_globe");
            Assert.IsNotNull(prefab, "Grap_geo_earth_layers_globe must exist in Mr01PrefabCatalog");
            var instance = Object.Instantiate(prefab);
            try
            {
                var lod0 = instance.transform.Find("LOD0");
                var lod1 = instance.transform.Find("LOD1");
                if (lod0 && lod1)
                {
                    if (instance.TryGetComponent<LODGroup>(out var lodGroup))
                    {
                        lodGroup.enabled = false;
                        lodGroup.ForceLOD(0);
                    }
                    lod0.gameObject.SetActive(false);
                    lod1.gameObject.SetActive(true);
                }
                Assert.IsTrue(MrHome.HasActiveRenderedMesh(instance),
                    "Earth globe must retain active visible LOD1 renderers even when ForceLOD(0) is called");
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void ChemistryAnchorPivotAndFootprintAlignsBenchAtOriginAndChecksPlaneSize()
        {
            // Bench MUST sit at anchor local origin (0,0,0) — zero 3.11 m offset.
            Assert.AreEqual(Vector3.zero, ChemistryLab.BenchAnchorLocalPosition,
                "Anchored Chemistry bench must sit directly at the anchor pivot (0,0,0)");
            Assert.Less(ChemistryLab.CabinetToolsLocalPosition.magnitude, 1.20f,
                "Tools cabinet must sit compactly beside bench, not 3.70 m away");
            Assert.Less(ChemistryLab.CabinetReagentsLocalPosition.magnitude, 1.20f,
                "Reagents cabinet must sit compactly beside bench, not 3.70 m away");
            Assert.AreEqual(0f, ChemistryLab.CabinetToolsLocalPosition.y, 1e-4f);
            Assert.AreEqual(0f, ChemistryLab.CabinetReagentsLocalPosition.y, 1e-4f);

            // Verify actual MR01_Chem_Bench and CabinetTools prefab feet sit flush at y = 0.
            Mr01PrefabCatalog.InvalidateCache();
            var benchPrefab = Mr01PrefabCatalog.Get("MR01_Chem_Bench");
            Assert.IsNotNull(benchPrefab, "MR01_Chem_Bench prefab must exist");
            var benchCol = benchPrefab.GetComponent<BoxCollider>();
            Assert.IsNotNull(benchCol);
            float benchFeetY = benchCol.center.y - benchCol.size.y * 0.5f;
            Assert.AreEqual(0f, benchFeetY, 0.005f, "Bench feet must sit flush on confirmed surface y = 0");

            var cabPrefab = Mr01PrefabCatalog.Get("MR01_Chem_CabinetTools");
            Assert.IsNotNull(cabPrefab, "MR01_Chem_CabinetTools prefab must exist");
            var cabCol = cabPrefab.GetComponent<BoxCollider>();
            Assert.IsNotNull(cabCol);
            float cabFeetY = cabCol.center.y - cabCol.size.y * 0.5f;
            Assert.AreEqual(0f, cabFeetY, 0.005f, "Cabinet feet must sit flush on confirmed surface y = 0");

            // Plane footprint checks: no plane, too small, narrow tabletop (both orientations), wide floor.
            var benchReq = ChemistryLab.BenchRequiredFootprintMeters;
            var fullReq = ChemistryLab.FullLabRequiredFootprintMeters;
            Assert.AreEqual(AnchorPlacer.PlaneFootprintFit.NoConfirmedPlane,
                AnchorPlacer.EvaluatePlaneFootprintFit(false, new Vector2(4f, 4f), benchReq, fullReq));
            Assert.AreEqual(AnchorPlacer.PlaneFootprintFit.PlaneTooSmall,
                AnchorPlacer.EvaluatePlaneFootprintFit(true, new Vector2(0.80f, 0.50f), benchReq, fullReq));
            Assert.AreEqual(AnchorPlacer.PlaneFootprintFit.FitsBenchOnly,
                AnchorPlacer.EvaluatePlaneFootprintFit(true, new Vector2(1.60f, 0.90f), benchReq, fullReq));
            Assert.AreEqual(AnchorPlacer.PlaneFootprintFit.FitsBenchOnly,
                AnchorPlacer.EvaluatePlaneFootprintFit(true, new Vector2(0.90f, 1.60f), benchReq, fullReq));
            Assert.AreEqual(AnchorPlacer.PlaneFootprintFit.FitsFullLab,
                AnchorPlacer.EvaluatePlaneFootprintFit(true, new Vector2(3.20f, 1.50f), benchReq, fullReq));
            Assert.AreEqual(AnchorPlacer.PlaneFootprintFit.FitsFullLab,
                AnchorPlacer.EvaluatePlaneFootprintFit(true, new Vector2(1.50f, 3.20f), benchReq, fullReq));

            // Face-away-from-head pose ensures bench front (-Z) faces the user.
            var pose = AnchorPlacer.PlacementPose(new Vector3(0f, 0f, 2f), Vector3.up, new Vector3(0f, 1.6f, 0f), faceAwayFromHead: true);
            Vector3 benchFrontWorld = pose.rotation * Vector3.back;
            Assert.Greater(Vector3.Dot(benchFrontWorld, new Vector3(0f, 0f, -1f)), 0.99f,
                "Anchored bench front (-Z) must face the user");
        }

        [Test]
        public void StereoRigReportsCoverageLimitedOnNearEdgeAndMonoOffCenterFrusta()
        {
            // Pure mono off-center check: centered frustum fits, near-edge off-center is rejected (never clamped upward).
            Assert.IsTrue(StereoRig.TryEvaluateMonoPassthroughFit(60f, 16f / 9f, Vector2.zero, new Vector2(2.2f, 1.4f), out float fitFov, out float fillScale));
            Assert.GreaterOrEqual(fitFov, 25f);
            Assert.LessOrEqual(fitFov, 60f);
            Assert.Greater(fillScale, 0f);

            Assert.IsFalse(StereoRig.TryEvaluateMonoPassthroughFit(60f, 16f / 9f, new Vector2(0.6998f, 0f), new Vector2(1.4f, 1.4f), out _, out _),
                "Mono off-center near-edge frustum must be rejected as CoverageLimited");

            // Runtime StereoRig state transitions: stereo & mono CoverageLimited -> FullBleed -> Inactive.
            var go = new GameObject("TestStereoRigCoverage");
            StereoRig rig = null;
            System.Reflection.MethodInfo teardown = null;
            try
            {
                rig = go.AddComponent<StereoRig>();
                var shaderField = typeof(StereoRig).GetField("m_DistortionShader",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(shaderField);
                shaderField.SetValue(rig, Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));

                var rebuild = typeof(StereoRig).GetMethod("Rebuild",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                teardown = typeof(StereoRig).GetMethod("Teardown",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(rebuild);

                // Stereo 2-eye mode
                rig.SetMono(false);
                rebuild.Invoke(rig, null);
                rig.MonoEyes = true;
                rig.SetPassthroughFrustum(new Vector2(0.6998f, 0f), new Vector2(1.4f, 1.4f));
                Assert.AreEqual(StereoRig.PassthroughCoverageStatus.CoverageLimited, rig.CoverageStatus,
                    "Stereo near-edge frustum must report CoverageLimited instead of FullBleed");
                Assert.AreEqual(1f, rig.PassthroughFillScale, 1e-5f);

                rig.SetPassthroughFrustum(Vector2.zero, new Vector2(1.8f, 1.4f));
                Assert.AreEqual(StereoRig.PassthroughCoverageStatus.FullBleed, rig.CoverageStatus);
                // V25.3: PassthroughFillScale stays locked at 1.0f (zero 2.13x magnification/bulge!),
                // while MeasuredCameraCoverageScale tracks physical camera coverage ratio.
                Assert.AreEqual(1f, rig.PassthroughFillScale, 1e-5f);
                Assert.Greater(rig.MeasuredCameraCoverageScale, StereoRig.MinPassthroughFillScale);

                // Mono off-center mode
                rig.SetMono(true);
                rebuild.Invoke(rig, null);
                rig.MonoEyes = true;
                rig.SetPassthroughFrustum(new Vector2(0.6998f, 0f), new Vector2(1.4f, 1.4f));
                Assert.AreEqual(StereoRig.PassthroughCoverageStatus.CoverageLimited, rig.CoverageStatus,
                    "Mono near-edge frustum must report CoverageLimited");

                rig.ClearPassthroughFrustum();
                Assert.AreEqual(StereoRig.PassthroughCoverageStatus.Inactive, rig.CoverageStatus);
            }
            finally
            {
                if (rig != null && teardown != null) teardown.Invoke(rig, null);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void MrCameraLocksStrictlyTo1x50MpMainRearViaCamera2AndNeverSwitchesLenses()
        {
            // Simulated HONOR Magic6 Pro multi-camera table where ID "0" is UltraWide 50MP, ID "2" is Logical Multi-Camera,
            // ID "3" is Periscope Telephoto 180MP, ID "4" is Depth/ToF, and ID "5" is the physical 1x 50MP OVH9000 main sensor,
            // plus an ID "50" auxiliary sensor to prove "5" never collides with "50" and reversed list order never fools mapping!
            var webCamsVerified = new[]
            {
                new MrCamera.CameraCandidate("Camera 0", isFrontFacing: false, WebCamKind.WideAngle, hardwareCameraId: "50"),
                new MrCamera.CameraCandidate("Camera 1", isFrontFacing: false, WebCamKind.WideAngle, hardwareCameraId: "5"),  // Physical 1x 50MP main at index 1!
                new MrCamera.CameraCandidate("Camera 2", isFrontFacing: false, WebCamKind.Telephoto, hardwareCameraId: "3"),
                new MrCamera.CameraCandidate("Camera 3", isFrontFacing: false, WebCamKind.ColorAndDepth, hardwareCameraId: "4"),
                new MrCamera.CameraCandidate("Camera 4", isFrontFacing: false, WebCamKind.WideAngle, hardwareCameraId: "2"),
                new MrCamera.CameraCandidate("Camera 5", isFrontFacing: true, WebCamKind.WideAngle, hardwareCameraId: "1"),
                new MrCamera.CameraCandidate("Camera 6", isFrontFacing: false, WebCamKind.WideAngle, hardwareCameraId: "0"),
            };
            var camera2Meta = new[]
            {
                // ID 0: UltraWide 50MP (eq35 = 12.5 mm -> REJECTED!)
                new MrCamera.Camera2PhysicalDescriptor("0", true, true, false, false, new Vector2(5.60f, 4.20f), new Vector2Int(8192, 6144), 1.95f),
                // ID 1: Front 50MP
                new MrCamera.Camera2PhysicalDescriptor("1", false, true, false, false, new Vector2(5.12f, 3.84f), new Vector2Int(8192, 6144), 3.20f),
                // ID 2: Logical Multi-Camera wrapper
                new MrCamera.Camera2PhysicalDescriptor("2", true, true, false, true, new Vector2(9.80f, 7.35f), new Vector2Int(8192, 6144), 6.67f, new[] { "0", "3", "5" }),
                // ID 3: Periscope Telephoto 180MP (eq35 = 67.5 mm -> REJECTED despite 180MP!)
                new MrCamera.Camera2PhysicalDescriptor("3", true, true, false, false, new Vector2(7.20f, 5.40f), new Vector2Int(14848, 11136), 13.5f),
                // ID 4: Depth / ToF
                new MrCamera.Camera2PhysicalDescriptor("4", true, false, true, false, new Vector2(3.20f, 2.40f), new Vector2Int(640, 480), 2.10f),
                // ID 5: Physical 1x 50MP Main (1/1.3" 9.80x7.35mm = 72.0mm2, f=6.67mm -> eq35 = 24.5 mm -> SELECTED!)
                new MrCamera.Camera2PhysicalDescriptor("5", true, true, false, false, new Vector2(9.80f, 7.35f), new Vector2Int(8192, 6144), 6.67f),
                // ID 50: Tiny macro/aux with prefix "5" -> must NEVER match cameraId "5"!
                new MrCamera.Camera2PhysicalDescriptor("50", true, true, false, false, new Vector2(2.80f, 2.10f), new Vector2Int(1600, 1200), 1.80f),
            };

            var sel = MrCamera.EvaluateMain1xRearCamera(webCamsVerified, camera2Meta);
            Assert.AreEqual(MrCamera.MainCameraVerificationStatus.VerifiedPhysicalMain1x, sel.VerificationStatus);
            Assert.AreEqual(1, sel.SelectedWebCamIndex, "Must select exact HardwareCameraId '5' at index 1, never '50' at index 0 or index 5");
            Assert.AreEqual("5", sel.CameraId);
            Assert.That(sel.Equivalent35mmFocalMm, Is.InRange(20.5f, 34.5f));

            // Equal count reversed WebCamDevices WITHOUT HardwareCameraId must NOT guess by index -> MainCameraUnverifiedWebCamIdMapping!
            var unmappedSameCountReversed = new[]
            {
                new MrCamera.CameraCandidate("Camera 0 id=50", isFrontFacing: false, WebCamKind.WideAngle),
                new MrCamera.CameraCandidate("Camera 1", isFrontFacing: false, WebCamKind.WideAngle),
                new MrCamera.CameraCandidate("Camera 2", isFrontFacing: false, WebCamKind.Telephoto),
                new MrCamera.CameraCandidate("Camera 3", isFrontFacing: false, WebCamKind.ColorAndDepth),
                new MrCamera.CameraCandidate("Camera 4", isFrontFacing: false, WebCamKind.WideAngle),
                new MrCamera.CameraCandidate("Camera 5", isFrontFacing: true, WebCamKind.WideAngle),
                new MrCamera.CameraCandidate("Camera 6", isFrontFacing: false, WebCamKind.WideAngle),
            };
            var unmappedSel = MrCamera.EvaluateMain1xRearCamera(unmappedSameCountReversed, camera2Meta);
            Assert.AreEqual(MrCamera.MainCameraVerificationStatus.MainCameraUnverifiedWebCamIdMapping, unmappedSel.VerificationStatus,
                "Reversed/unmapped WebCamDevice list without verified HardwareCameraId must NEVER claim VerifiedPhysicalMain1x");
            Assert.AreEqual(-1, unmappedSel.SelectedWebCamIndex);

            // ARCore physical 1x intrinsics verification: accepts 1x (~24.5mm eq), rejects UltraWide (~13mm eq) & Tele (~67mm eq)!
            var main1xDesc = camera2Meta[5];
            Assert.IsTrue(MrCamera.VerifyArCoreIntrinsicsMatchMain1x(
                new Vector2(980f, 980f), new Vector2Int(1440, 1080), main1xDesc, out float arMainEq, out _));
            Assert.That(arMainEq, Is.InRange(23.5f, 25.5f));
            Assert.IsFalse(MrCamera.VerifyArCoreIntrinsicsMatchMain1x(
                new Vector2(520f, 520f), new Vector2Int(1440, 1080), main1xDesc, out _, out _),
                "ARCore UltraWide intrinsics (~13mm eq) must fail physical 1x verification");
            Assert.IsFalse(MrCamera.VerifyArCoreIntrinsicsMatchMain1x(
                new Vector2(2680f, 2680f), new Vector2Int(1440, 1080), main1xDesc, out _, out _),
                "ARCore Telephoto intrinsics (~67mm eq) must fail physical 1x verification");

            // If physical ID 5 is hidden from WebCamTexture and ONLY logical multi-camera ID 2 is exposed -> MUST report UNVERIFIED!
            var hiddenPhysicalWebCams = new[]
            {
                new MrCamera.CameraCandidate("Camera 0", isFrontFacing: false, WebCamKind.UltraWideAngle),
                new MrCamera.CameraCandidate("Camera 1", isFrontFacing: true, WebCamKind.WideAngle),
                new MrCamera.CameraCandidate("Camera 2", isFrontFacing: false, WebCamKind.WideAngle),
            };
            var hiddenPhysicalMeta = new[]
            {
                camera2Meta[0],
                camera2Meta[1],
                camera2Meta[2],
            };
            var logicalSel = MrCamera.EvaluateMain1xRearCamera(hiddenPhysicalWebCams, hiddenPhysicalMeta);
            Assert.AreEqual(MrCamera.MainCameraVerificationStatus.MainCameraUnverifiedLogicalAutoSwitch, logicalSel.VerificationStatus,
                "Logical multi-camera that cannot lock physical 1x in WebCamTexture must report MAIN_CAMERA_UNVERIFIED");
            Assert.AreEqual(-1, logicalSel.SelectedWebCamIndex);

            // When ONLY secondary/non-RGB sensors exist -> UNAVAILABLE (-1), ZERO fallback to UltraWide/Tele/Depth!
            var secondaryOnlyWebCams = new[]
            {
                new MrCamera.CameraCandidate("Front Camera", isFrontFacing: true, WebCamKind.WideAngle),
                new MrCamera.CameraCandidate("Back Ultra Wide 0.5x", isFrontFacing: false, WebCamKind.UltraWideAngle),
                new MrCamera.CameraCandidate("Back Telephoto 2.5x", isFrontFacing: false, WebCamKind.Telephoto),
                new MrCamera.CameraCandidate("Back Depth ToF", isFrontFacing: false, WebCamKind.ColorAndDepth),
            };
            var secSel = MrCamera.EvaluateMain1xRearCamera(secondaryOnlyWebCams, new[] { camera2Meta[0], camera2Meta[3], camera2Meta[4] });
            Assert.AreEqual(MrCamera.MainCameraVerificationStatus.MainCameraUnavailable, secSel.VerificationStatus);
            Assert.AreEqual(-1, secSel.SelectedWebCamIndex, "Must never fall back to UltraWide, Telephoto, or Depth/ToF");

            // Optimal preview stream picks thermal-safe 4:3 (1440x1080 / 1280x960), never 50MP 8192x6144!
            var pickedStream = MrCamera.SelectOptimalPreviewStreamResolution(new[]
            {
                new Vector2Int(8192, 6144),
                new Vector2Int(3840, 2160),
                new Vector2Int(1920, 1080),
                new Vector2Int(1440, 1080),
                new Vector2Int(640, 480),
            });
            Assert.AreEqual(new Vector2Int(1440, 1080), pickedStream);

            // Coverage report math remains exact across rotations & mirror.
            var report0 = MrCamera.ComputeRgbCoverageReport(1440, 1080, 0, false, new Vector2(4.0f, 3.0f), new Vector2(4.0f, 3.0f));
            Assert.AreEqual(1440, report0.UprightWidth);
            Assert.AreEqual(1080, report0.UprightHeight);
            Assert.AreEqual(0f, report0.HorizontalCropPercent, 0.1f);
            Assert.AreEqual(0f, report0.VerticalCropPercent, 0.1f);
        }

        [Test]
        public void QaAnchor6DofFullSimulationSuiteAndScG15PresetPassInEditMode()
        {
            Assert.IsTrue(ViewerParams.TryGetPreset("sc-g15", out var scG15));
            StringAssert.Contains("SC-G15", scG15.model);
            Assert.AreEqual(ViewerParams.VerticalAlignment.Center, scG15.verticalAlignment);
            Assert.IsTrue(ViewerParams.HasSameOptics(ViewerParams.ScG15, Mr01DynamicSafeArea.CreateShineconG15Magic6ProDefault()),
                "Single unified SC-G15 optical profile must match 1:1 between ViewerParams and Mr01DynamicSafeArea");

            Mr01PrefabCatalog.InvalidateCache();
            var report = QaAnchor6DofHarness.RunFullSimulationSuite(Mr01PrefabCatalog.Get);
            Assert.IsTrue(report.AllChecksPassed, string.Join("; ", report.FailureMessages));
            Assert.IsTrue(report.ConcaveMidEdgeSpikeRejected, "Exact concave polygon check must catch mid-edge spike that evades 9-point sampling");
            Assert.IsTrue(report.PostAwaitBoundaryShrinkRejected);
            Assert.IsTrue(report.PostAwaitUnrelatedPlaneIdRejected);
            Assert.IsTrue(report.PostAwaitValidSubsumptionAccepted);
            Assert.IsTrue(report.LateAndSupersededAnchorsRejected);
            Assert.AreEqual(0, report.LeakedAnchorCount);
        }

        [Test]
        public void DesktopC0815PairingProtocolEnforcesApprovalGenerationAndIndependentCastOnAuraRevoke()
        {
            // 1. Poll decisions: pending, rejected, expired (410), accepted
            Assert.AreEqual(DesktopPairingProtocol.PollDecision.KeepPolling,
                DesktopPairingProtocol.EvaluatePollResponse(200, new DesktopPairingProtocol.DesktopPollReply { status = "pending" }));
            Assert.AreEqual(DesktopPairingProtocol.PollDecision.Rejected,
                DesktopPairingProtocol.EvaluatePollResponse(200, new DesktopPairingProtocol.DesktopPollReply { status = "rejected" }));
            Assert.AreEqual(DesktopPairingProtocol.PollDecision.ExpiredOrLost,
                DesktopPairingProtocol.EvaluatePollResponse(410, null));
            Assert.AreEqual(DesktopPairingProtocol.PollDecision.Accepted,
                DesktopPairingProtocol.EvaluatePollResponse(200, new DesktopPairingProtocol.DesktopPollReply
                {
                    status = "accepted",
                    token = "cast_src_token_once",
                    mode = "jpeg",
                    auraRequested = true,
                    auraState = "pending"
                }));

            // 2. AURA generation monotonicity, ready grant, stale response rejection, and revoke-keep-CAST
            int configuredCalls = 0;
            int clearedCalls = 0;
            string activeToken = null;
            var proto = new DesktopPairingProtocol(
                configureLanOverride: (origin, tok, optIn) =>
                {
                    configuredCalls++;
                    activeToken = tok;
                    return optIn && origin.StartsWith("https://") && tok.Length >= 32;
                },
                clearLanOverride: () =>
                {
                    clearedCalls++;
                    activeToken = null;
                });

            // Generation 1 starting -> waiting (no token yet)
            Assert.AreEqual(DesktopPairingProtocol.AuraSyncOutcome.Waiting,
                proto.ApplyAuraStatus(200, new DesktopPairingProtocol.DesktopAuraStatusReply
                {
                    aura = false, auraState = "starting", auraGeneration = 1
                }, userOptedIn: true));
            Assert.IsFalse(proto.IsAuraLanConfigured);

            // Generation 1 ready -> configures LAN token
            const string tokGen1 = "0123456789abcdef0123456789abcdef_gen1";
            Assert.AreEqual(DesktopPairingProtocol.AuraSyncOutcome.ReadyConfigured,
                proto.ApplyAuraStatus(200, new DesktopPairingProtocol.DesktopAuraStatusReply
                {
                    aura = true, auraState = "ready", auraGeneration = 1,
                    auraOrigin = "https://192.168.1.10:8788", auraToken = tokGen1
                }, userOptedIn: true));
            Assert.IsTrue(proto.IsAuraLanConfigured);
            Assert.AreEqual(tokGen1, activeToken);
            Assert.AreEqual(1, configuredCalls);

            // Generation 2 starting -> immediately clears gen 1 token while waiting for gen 2!
            Assert.AreEqual(DesktopPairingProtocol.AuraSyncOutcome.Waiting,
                proto.ApplyAuraStatus(200, new DesktopPairingProtocol.DesktopAuraStatusReply
                {
                    aura = false, auraState = "starting", auraGeneration = 2
                }, userOptedIn: true));
            Assert.IsFalse(proto.IsAuraLanConfigured);
            Assert.IsNull(activeToken);
            Assert.AreEqual(1, clearedCalls);

            // Out-of-order stale Generation 1 ready arrives late -> MUST BE IGNORED!
            Assert.AreEqual(DesktopPairingProtocol.AuraSyncOutcome.IgnoredStaleGeneration,
                proto.ApplyAuraStatus(200, new DesktopPairingProtocol.DesktopAuraStatusReply
                {
                    aura = true, auraState = "ready", auraGeneration = 1,
                    auraOrigin = "https://192.168.1.10:8788", auraToken = tokGen1
                }, userOptedIn: true));
            Assert.IsFalse(proto.IsAuraLanConfigured);

            // Generation 2 ready -> configures gen 2 token, then laptop stops AURA -> revokes token while keeping CAST!
            const string tokGen2 = "fedcba9876543210fedcba9876543210_gen2";
            Assert.AreEqual(DesktopPairingProtocol.AuraSyncOutcome.ReadyConfigured,
                proto.ApplyAuraStatus(200, new DesktopPairingProtocol.DesktopAuraStatusReply
                {
                    aura = true, auraState = "ready", auraGeneration = 2,
                    auraOrigin = "https://192.168.1.10:8788", auraToken = tokGen2
                }, userOptedIn: true));
            Assert.IsTrue(proto.IsAuraLanConfigured);

            Assert.AreEqual(DesktopPairingProtocol.AuraSyncOutcome.RevokedKeepCast,
                proto.ApplyAuraStatus(200, new DesktopPairingProtocol.DesktopAuraStatusReply
                {
                    aura = false, auraState = "stopped", auraGeneration = 2
                }, userOptedIn: true));
            Assert.IsFalse(proto.IsAuraLanConfigured);
            Assert.IsNull(activeToken);
        }

        [Test]
        public void LiveShellHostClearsPendingPalmOnRefusedExitSwitchFailedAndCoreRebind()
        {
            var hostGo = new GameObject("TestLiveShellHost");
            var coreAGo = new GameObject("CoreA");
            var coreBGo = new GameObject("CoreB");
            try
            {
                var demosA = coreAGo.AddComponent<DemoManager>();
                var coreA = coreAGo.AddComponent<CoreServices>();
                var demosField = typeof(CoreServices).GetField("<Demos>k__BackingField",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    ?? typeof(CoreServices).GetField("m_Demos",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (demosField != null) demosField.SetValue(coreA, demosA);

                var demosB = coreBGo.AddComponent<DemoManager>();
                var coreB = coreBGo.AddComponent<CoreServices>();
                if (demosField != null) demosField.SetValue(coreB, demosB);

                var host = hostGo.AddComponent<Mr01LiveShellHost>();
                host.BindToCore(coreA);

                // Put demosA in a simulated active lesson + busy state -> ExitToLobby is refused, pending destination MUST NOT stick!
                var curField = typeof(DemoManager).GetField("m_Current", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var busyField = typeof(DemoManager).GetField("m_Busy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(curField);
                Assert.IsNotNull(busyField);

                var dummyEntry = new DemoCatalog.Entry();
                curField.SetValue(demosA, dummyEntry);
                busyField.SetValue(demosA, true);

                var openPalm = typeof(Mr01LiveShellHost).GetMethod("OpenPalmDestination",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(openPalm);
                bool destinationRan = false;
                openPalm.Invoke(host, new object[] { (System.Action<MrHome>)(_ => destinationRan = true) });
                Assert.IsFalse(host.HasPendingPalmDestination, "Refused ExitToLobby while busy must not leave a stuck pending Palm destination");

                // Simulate valid pending exit, then SwitchFailed async load failure -> must clear pending destination!
                var palmDestField = typeof(Mr01LiveShellHost).GetField("m_PalmDestination",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var palmEpochField = typeof(Mr01LiveShellHost).GetField("m_PendingPalmEpoch",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                palmDestField.SetValue(host, (System.Action<MrHome>)(_ => destinationRan = true));
                palmEpochField.SetValue(host, host.CoreBindEpoch);
                Assert.IsTrue(host.HasPendingPalmDestination);

                var failMethod = typeof(Mr01LiveShellHost).GetMethod("HandleDemoSwitchFailed",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                failMethod.Invoke(host, new object[] { null, "Assets/_Project/Scenes/Lobby.unity" });
                Assert.IsFalse(host.HasPendingPalmDestination, "Async scene load failure must clear pending Palm destination");

                // Simulate rebind CoreA -> CoreB: firing A.Loaded(null) must NEVER consume B's destination!
                palmDestField.SetValue(host, (System.Action<MrHome>)(_ => destinationRan = true));
                palmEpochField.SetValue(host, host.CoreBindEpoch);
                host.BindToCore(coreB);
                Assert.IsFalse(host.HasPendingPalmDestination, "Rebinding Core A -> B must clear A's pending Palm destination");
                Assert.IsFalse(destinationRan);
            }
            finally
            {
                Object.DestroyImmediate(hostGo);
                Object.DestroyImmediate(coreAGo);
                Object.DestroyImmediate(coreBGo);
            }
        }

        [Test]
        public void ChemistryKnowledgeToShelfOrExperimentClosesAuraAndNeverRestoresStalePanelState()
        {
            var labGo = new GameObject("TestChemAuraExclusive");
            var headGo = new GameObject("TestChemHead");
            var freeLabGo = new GameObject("TestFreeLab");
            var supplyGo = new GameObject("SupplyPanel", typeof(RectTransform));
            var statusGo = new GameObject("StatusPanel", typeof(RectTransform));
            var fakeAuraGo = new GameObject("FakeAuraPanel", typeof(RectTransform));
            try
            {
                var lab = labGo.AddComponent<ChemistryLab>();
                supplyGo.transform.SetParent(freeLabGo.transform, false);
                statusGo.transform.SetParent(freeLabGo.transform, false);
                fakeAuraGo.transform.SetParent(freeLabGo.transform, false);

                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(ChemistryLab).GetField("head", flags)?.SetValue(lab, headGo.transform);
                typeof(ChemistryLab).GetField("freeLab", flags)?.SetValue(lab, freeLabGo.transform);
                typeof(ChemistryLab).GetField("supplyPanel", flags)?.SetValue(lab, supplyGo.GetComponent<RectTransform>());
                typeof(ChemistryLab).GetField("statusPanel", flags)?.SetValue(lab, statusGo.GetComponent<RectTransform>());
                typeof(ChemistryLab).GetField("aura", flags)?.SetValue(lab, fakeAuraGo.GetComponent<RectTransform>());

                // Start as if Kiến thức opened AURA over LabTools (supply hidden, status hidden, aura active)
                supplyGo.SetActive(false);
                statusGo.SetActive(false);
                fakeAuraGo.SetActive(true);
                int epochBefore = (int)(typeof(ChemistryLab).GetField("auraPanelEpoch", flags)?.GetValue(lab) ?? 0);

                // Switch from Kiến thức -> Thí nghiệm (LabExperiment): MUST dismiss AURA immediately and activate statusPanel!
                var showFree = typeof(ChemistryLab).GetMethod("ShowFreePanel", flags);
                Assert.IsNotNull(showFree);
                showFree.Invoke(lab, new object[] { LessonView.LabExperiment });

                var auraAfter = typeof(ChemistryLab).GetField("aura", flags)?.GetValue(lab) as RectTransform;
                int epochAfter = (int)(typeof(ChemistryLab).GetField("auraPanelEpoch", flags)?.GetValue(lab) ?? 0);
                Assert.IsTrue(auraAfter == null, "Switching from Kiến thức to Thí nghiệm/Dụng cụ/Hóa chất must close and clear AURA panel");
                Assert.Greater(epochAfter, epochBefore, "DismissFreeLabAura must advance auraPanelEpoch so stale close callbacks cannot restore old panels");
                Assert.IsFalse(supplyGo.activeSelf);
                Assert.IsTrue(statusGo.activeSelf);
            }
            finally
            {
                if (fakeAuraGo != null) Object.DestroyImmediate(fakeAuraGo);
                Object.DestroyImmediate(statusGo);
                Object.DestroyImmediate(supplyGo);
                Object.DestroyImmediate(freeLabGo);
                Object.DestroyImmediate(headGo);
                Object.DestroyImmediate(labGo);
            }
        }

        [Test]
        public void AnchorPlacerOrientedFootprintRejectsRotatedAndBoundaryOverhang()
        {
            var planePose = new Pose(Vector3.zero, Quaternion.identity);
            var narrowPlane = new Vector2(1.50f, 0.85f);
            var benchReq = ChemistryLab.BenchRequiredFootprintMeters;
            var cabTools = new Vector2(ChemistryLab.CabinetToolsLocalPosition.x, ChemistryLab.CabinetToolsLocalPosition.z);
            var cabReagents = new Vector2(ChemistryLab.CabinetReagentsLocalPosition.x, ChemistryLab.CabinetReagentsLocalPosition.z);
            var cabReq = ChemistryLab.CabinetRequiredFootprintMeters;

            // Aligned 0 deg on 1.50 x 0.85 m fits bench only.
            Assert.AreEqual(AnchorPlacer.PlaneFootprintFit.FitsBenchOnly,
                AnchorPlacer.EvaluateOrientedPlaneFootprintFit(
                    true, new Pose(Vector3.zero, Quaternion.identity),
                    benchReq, cabTools, cabReagents, cabReq, planePose, narrowPlane));

            // Repro fix #1a: rotated 45 deg on the SAME 1.50 x 0.85 m plane overhangs -> MUST be PlaneTooSmall!
            Assert.AreEqual(AnchorPlacer.PlaneFootprintFit.PlaneTooSmall,
                AnchorPlacer.EvaluateOrientedPlaneFootprintFit(
                    true, new Pose(Vector3.zero, Quaternion.Euler(0f, 45f, 0f)),
                    benchReq, cabTools, cabReagents, cabReq, planePose, narrowPlane),
                "Bench rotated 45 deg exceeds 0.85 m plane depth and must be rejected");

            // Repro fix #1b: plane boundary polygon with a corner cutout where CabinetTools sits.
            // Bounding box is 3.4 x 2.0 m, but left-back quadrant is notched out -> must demote to FitsBenchOnly.
            var notchedBoundary = new[]
            {
                new Vector2(-1.7f, -1.0f),
                new Vector2( 1.7f, -1.0f),
                new Vector2( 1.7f,  1.0f),
                new Vector2(-0.2f,  1.0f),
                new Vector2(-0.2f,  0.40f),
                new Vector2(-1.7f,  0.40f),
            };
            Assert.AreEqual(AnchorPlacer.PlaneFootprintFit.FitsBenchOnly,
                AnchorPlacer.EvaluateOrientedPlaneFootprintFit(
                    true, new Pose(Vector3.zero, Quaternion.identity),
                    benchReq, cabTools, cabReagents, cabReq, planePose, new Vector2(3.4f, 2.0f), notchedBoundary),
                "Notched plane boundary cutting through Tools cabinet must demote from FitsFullLab to FitsBenchOnly");
        }

        [Test]
        public void AnchorPlacerNotifiesExternalAnchorLossAfterSuccessfulAnchor()
        {
            var placerGo = new GameObject("TestAnchorLossPlacer");
            var fakeAnchorGo = new GameObject("FakeAnchorParent");
            var labGo = new GameObject("FakeChemistryFreeLab");
            try
            {
                var placer = placerGo.AddComponent<AnchorPlacer>();
                labGo.transform.SetParent(fakeAnchorGo.transform, false);

                bool anchored = true;
                string lostReason = null;
                GameObject eventObj = null;
                placer.ExternalAnchorDetached += (obj, reason) => { eventObj = obj; };

                // Inject a live external entry into m_Placed to simulate a previously succeeded anchor.
                var placedField = typeof(AnchorPlacer).GetField("m_Placed",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(placedField);
                var list = placedField.GetValue(placer);
                var addMethod = list.GetType().GetMethod("Add");
                var entryType = list.GetType().GetGenericArguments()[0];
                System.Action<string> onLost = reason => { anchored = false; lostReason = reason; };
                var entry = System.Activator.CreateInstance(entryType, null, fakeAnchorGo.transform, "plane-1", labGo, Vector3.zero, false, onLost);
                addMethod.Invoke(list, new[] { entry });
                Assert.AreEqual(1, placer.ActiveAnchorCount);

                // Repro fix #2: when AnchorPlacer disables / leaves 6DoF, external anchor MUST detach and notify caller!
                var onDisable = typeof(AnchorPlacer).GetMethod("OnDisable",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(onDisable);
                onDisable.Invoke(placer, null);

                Assert.IsFalse(anchored, "Caller anchored state must flip to false when anchor is lost");
                Assert.IsFalse(string.IsNullOrEmpty(lostReason), "Caller must receive anchor-loss reason");
                Assert.AreEqual(labGo, eventObj, "ExternalAnchorDetached event must fire for the lost lab object");
                Assert.IsNull(labGo.transform.parent, "Lost external lab object must detach safely to world space");
                Assert.AreEqual(0, placer.ActiveAnchorCount);
            }
            finally
            {
                Object.DestroyImmediate(labGo);
                Object.DestroyImmediate(fakeAnchorGo);
                Object.DestroyImmediate(placerGo);
            }
        }

        [Test]
        public void BinocularG15ViewerProfileAndFourEdgeRaysAndBiologyTrayFootprint()
        {
            // HONOR Magic6 Pro 6.8" 19.5:9 landscape screen (~157.8 mm x 72.9 mm) with VR Shinecon G15 baseline.
            var g15 = ViewerParams.ShineconG15;
            Assert.AreEqual(ViewerParams.VerticalAlignment.Center, g15.verticalAlignment);
            Assert.AreEqual(0.064f, g15.interLensDistance, 1e-4f);

            var lens = new LensDistortion(g15, 0.1578f, 0.0729f);
            var leftFov = lens.GetFieldOfView(Eye.Left);
            var rightFov = lens.GetFieldOfView(Eye.Right);
            Assert.AreEqual(leftFov.x, rightFov.y, 1e-4f, "Binocular left/right outer FOV must mirror cleanly");
            Assert.AreEqual(leftFov.y, rightFov.x, 1e-4f, "Binocular left/right inner FOV must mirror cleanly");
            Assert.Greater(leftFov.x * Mathf.Rad2Deg, 20f);
            Assert.Greater(leftFov.z * Mathf.Rad2Deg, 20f);

            var leftMesh = lens.CreateDistortionMesh(Eye.Left);
            var rightMesh = lens.CreateDistortionMesh(Eye.Right);
            try
            {
                Assert.Greater(leftMesh.vertexCount, 0);
                Assert.Greater(rightMesh.vertexCount, 0);
            }
            finally
            {
                Object.DestroyImmediate(leftMesh);
                Object.DestroyImmediate(rightMesh);
            }

            // G15 binocular passthrough full-bleed on centered camera frustum vs rejected near-edge frustum.
            Assert.IsTrue(StereoRig.TryComputePassthroughFullBleedScale(leftFov, Vector2.zero, new Vector2(1.8f, 1.4f), out float g15Scale));
            Assert.Greater(g15Scale, StereoRig.MinPassthroughFillScale);
            Assert.IsFalse(StereoRig.TryComputePassthroughFullBleedScale(leftFov, new Vector2(0.6998f, 0f), new Vector2(1.4f, 1.4f), out _));

            // Biology dissection tray footprint (0.72 x 0.46 m): fits 1.0 x 0.7 m table at 0 deg, rejected on 0.5 x 0.4 m.
            var planePose = new Pose(Vector3.zero, Quaternion.identity);
            Assert.IsTrue(AnchorPlacer.IsOrientedFootprintInsidePlane(
                Vector3.zero, Quaternion.identity, Vector2.zero,
                BiologyLesson.DissectionTrayRequiredFootprintMeters, planePose, new Vector2(1.0f, 0.7f)));
            Assert.IsFalse(AnchorPlacer.IsOrientedFootprintInsidePlane(
                Vector3.zero, Quaternion.identity, Vector2.zero,
                BiologyLesson.DissectionTrayRequiredFootprintMeters, planePose, new Vector2(0.5f, 0.4f)));
            // Rotated 45 deg on a tight 0.76 x 0.50 m table overhangs -> rejected.
            Assert.IsFalse(AnchorPlacer.IsOrientedFootprintInsidePlane(
                Vector3.zero, Quaternion.Euler(0f, 45f, 0f), Vector2.zero,
                BiologyLesson.DissectionTrayRequiredFootprintMeters, planePose, new Vector2(0.76f, 0.50f)));
        }

        [Test]
        public void Camera2StreamConfigurationFingerprintMatchesOnlyWhenUniquelyVerified()
        {
            var main1xSizes = new[] { new Vector2Int(4096, 3072), new Vector2Int(1440, 1080), new Vector2Int(1280, 960) };
            var teleSizes = new[] { new Vector2Int(3840, 2160), new Vector2Int(1920, 1080) };

            var camera2 = new[]
            {
                new MrCamera.Camera2PhysicalDescriptor(
                    "2", true, true, false, false, new Vector2(9.8f, 7.35f), new Vector2Int(8192, 6144), 6.7f,
                    streamOutputSizes: main1xSizes),
                new MrCamera.Camera2PhysicalDescriptor(
                    "4", true, true, false, false, new Vector2(6.4f, 4.8f), new Vector2Int(14976, 11232), 13.5f,
                    streamOutputSizes: teleSizes),
            };

            // Reversed WebCamDevice order without HardwareCameraId, but unique Camera2 SurfaceTexture resolution set:
            var uniqueWebCams = new[]
            {
                new MrCamera.CameraCandidate("Camera 0", false, WebCamKind.WideAngle, teleSizes),
                new MrCamera.CameraCandidate("Camera 1", false, WebCamKind.WideAngle, main1xSizes),
            };
            var verified = MrCamera.EvaluateMain1xRearCamera(uniqueWebCams, camera2);
            Assert.AreEqual(MrCamera.MainCameraVerificationStatus.VerifiedPhysicalMain1x, verified.VerificationStatus);
            Assert.AreEqual(1, verified.SelectedWebCamIndex);
            Assert.AreEqual("2", verified.CameraId);

            // Identical resolution tables across two WebCamDevices -> ambiguous, MUST NOT guess!
            var ambiguousWebCams = new[]
            {
                new MrCamera.CameraCandidate("Camera 0", false, WebCamKind.WideAngle, main1xSizes),
                new MrCamera.CameraCandidate("Camera 1", false, WebCamKind.WideAngle, main1xSizes),
            };
            var rejected = MrCamera.EvaluateMain1xRearCamera(ambiguousWebCams, camera2);
            Assert.AreEqual(MrCamera.MainCameraVerificationStatus.MainCameraUnverifiedWebCamIdMapping, rejected.VerificationStatus);
            Assert.AreEqual(-1, rejected.SelectedWebCamIndex);
        }

        [Test]
        public void V253ScG15CalibrationPersistenceAndBackgroundOnOffGridParityZeroZoomBulge()
        {
            // 1. Per-eye straight-line deviation (<0.08 deg), 1:1 aspect, 1.0x unmagnified scale, CAST isolation
            var report = StereoCalibrationGrid.EvaluatePerEyeOpticalAccuracy(ViewerParams.ScG15);
            Assert.IsTrue(report.AllChecksPassed, $"SC-G15 optical check failed: L={report.LeftEyeMaxLineDeviationDeg:F4} R={report.RightEyeMaxLineDeviationDeg:F4} mag={report.MagnificationRatio:F4}");
            Assert.AreEqual(1f, report.MagnificationRatio, 1e-4f);
            Assert.Less(report.LeftEyeMaxLineDeviationDeg, 0.08f);
            Assert.Less(report.RightEyeMaxLineDeviationDeg, 0.08f);
            Assert.IsTrue(report.CastPreWarpIsolated);

            // 2. Persisted user calibration for IPD, vertical center, SBS scale, and distortion k1/k2
            var savedBefore = PlayerPrefs.GetString(ViewerParams.k_ScG15CalibrationPrefsKey, null);
            try
            {
                var custom = new ViewerParams.OpticalCalibration
                {
                    interLensDistanceMeters = 0.066f,
                    centerOffsetVerticalMeters = 0.002f,
                    sbsScale = 0.94f,
                    distortionK1 = 0.12f,
                    distortionK2 = 0.03f,
                };
                ViewerParams.SaveUserCalibration(custom);
                var loaded = ViewerParams.LoadUserCalibration();
                Assert.AreEqual(0.066f, loaded.interLensDistanceMeters, 1e-4f);
                Assert.AreEqual(0.94f, loaded.sbsScale, 1e-4f);
                var calibratedViewer = ViewerParams.LoadCalibratedScG15();
                Assert.AreEqual(0.066f, calibratedViewer.interLensDistance, 1e-4f);
                Assert.AreEqual(0.12f, calibratedViewer.distortionCoefficients[0], 1e-4f);

                ViewerParams.ResetUserCalibration();
                Assert.IsTrue(ViewerParams.HasSameOptics(ViewerParams.ScG15, ViewerParams.LoadCalibratedScG15()));
            }
            finally
            {
                if (!string.IsNullOrEmpty(savedBefore)) PlayerPrefs.SetString(ViewerParams.k_ScG15CalibrationPrefsKey, savedBefore);
                else PlayerPrefs.DeleteKey(ViewerParams.k_ScG15CalibrationPrefsKey);
            }

            // 3. A/B Background ON (narrow fill ~ 0.47) vs OFF at identical pose: 0.0000 eye projection delta
            var go = new GameObject("TestScG15ParityRig");
            StereoRig rig = null;
            System.Reflection.MethodInfo teardown = null;
            try
            {
                rig = go.AddComponent<StereoRig>();
                typeof(StereoRig).GetField("m_DistortionShader", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    ?.SetValue(rig, Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));
                var rebuild = typeof(StereoRig).GetMethod("Rebuild", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                teardown = typeof(StereoRig).GetMethod("Teardown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                rig.SetMono(false);
                rebuild?.Invoke(rig, null);

                Assert.IsTrue(StereoCalibrationGrid.EvaluateBackgroundOnOffParity(rig, out float maxDelta),
                    $"Eye projection matrix must stay 100% invariant between Background ON and OFF, delta={maxDelta}");
                Assert.Less(maxDelta, 1e-5f);
            }
            finally
            {
                if (rig != null && teardown != null) teardown.Invoke(rig, null);
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void V253BackgroundToggleTenTimesKeepsCameraSessionAndHandsAliveUntilRealCameraStopped()
        {
            var root = new GameObject("TestBgToggle10x");
            root.SetActive(false);
            try
            {
                var arCamGo = new GameObject("SharedArCam");
                arCamGo.transform.SetParent(root.transform, false);
                var arCam = arCamGo.AddComponent<Camera>();
                var quadGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quadGo.transform.SetParent(arCamGo.transform, false);

                var fusion = root.AddComponent<HeadPoseFusion>();
                var pt = root.AddComponent<PassthroughController>();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(PassthroughController).GetField("m_Fusion", flags)?.SetValue(pt, fusion);
                typeof(PassthroughController).GetField("m_ArCamera", flags)?.SetValue(pt, arCam);
                typeof(PassthroughController).GetField("m_Screen", flags)?.SetValue(pt, quadGo.GetComponent<Renderer>());
                typeof(PassthroughController).GetMethod("Awake", flags)?.Invoke(pt, null);

                // Start active camera session
                pt.SetPassthrough(true);
                Assert.IsTrue(pt.IsOn);
                Assert.IsTrue(pt.BackgroundDisplayVisible);

                // Toggle background display 10 times while session is active -> camera session MUST stay ON every single time!
                for (int i = 0; i < 10; i++)
                {
                    pt.Toggle();
                    bool expectedBg = (i % 2) == 1;
                    Assert.IsTrue(pt.IsOn, $"Camera session dropped on background toggle #{i + 1}");
                    Assert.AreEqual(expectedBg, pt.BackgroundDisplayVisible, $"Background visibility mismatch on toggle #{i + 1}");
                    Assert.AreSame(arCam, pt.SharedCamera);
                }

                // Explicitly stopping the real camera turns IsOn off immediately
                pt.SetPassthrough(false);
                Assert.IsFalse(pt.IsOn);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void V253PlaneFitSelectionChemistryWideMouthJarBiologyWorldSnapAndParametricPhysics()
        {
            // 1. AnchorPlacer.SelectBestFittingPlaneIndex picks the plane that fits the full oriented footprint
            //    over a larger-area narrow corridor that overhangs!
            var candidates = new[]
            {
                // Index 0: 10.0 x 0.70 m = 7.0 m2 (LARGER area!), but depth 0.70m < 0.85m bench footprint -> overhangs!
                new AnchorPlacer.PlaneValidationSnapshot("plane-corridor", true, new Pose(Vector3.zero, Quaternion.identity), new Vector2(10.0f, 0.70f)),
                // Index 1: 3.0 x 1.60 m = 4.8 m2 (smaller area, fits full oriented bench footprint!)
                new AnchorPlacer.PlaneValidationSnapshot("plane-table", true, new Pose(new Vector3(0f, 0f, 2f), Quaternion.identity), new Vector2(3.0f, 1.60f)),
            };
            int bestIdx = AnchorPlacer.SelectBestFittingPlaneIndex(
                candidates,
                headWorldPos: new Vector3(0f, 1.6f, -1f),
                requiredFootprintSizeMeters: ChemistryLab.BenchRequiredFootprintMeters,
                requiredFootprintCenterXZ: Vector2.zero,
                faceAwayFromHead: true);
            Assert.AreEqual(1, bestIdx, "Must choose plane #1 that fits oriented bench footprint over larger narrow corridor #0");

            // 2. MR01_Chem_BottleWideMouth solid reagent jar has DetachedLid_TwoHand25 + collider
            Mr01PrefabCatalog.InvalidateCache();
            var wideMouth = Mr01PrefabCatalog.Get("MR01_Chem_BottleWideMouth");
            Assert.IsNotNull(wideMouth, "MR01_Chem_BottleWideMouth must exist in catalog");
            var detachedLid = wideMouth.transform.Find("DetachedLid_TwoHand25");
            Assert.IsNotNull(detachedLid, "Solid reagent jar MR01_Chem_BottleWideMouth must contain DetachedLid_TwoHand25");
            Assert.IsNotNull(detachedLid.GetComponent<Collider>(), "DetachedLid_TwoHand25 must have a Collider for two-hand uncap");

            // 3. Biology world-space socket snap stays exact under 90/180 deg organ rotation and 0.6x / 1.7x scaling
            var organRoot = new GameObject("TestRotatedScaledOrgan");
            var socketTf = new GameObject("VentricleSocket").transform;
            var partTf = new GameObject("VentriclePart").transform;
            try
            {
                socketTf.SetParent(organRoot.transform, false);
                socketTf.localPosition = new Vector3(0.12f, 0.08f, -0.05f);
                socketTf.localRotation = Quaternion.Euler(15f, -25f, 10f);

                organRoot.transform.SetPositionAndRotation(new Vector3(0.3f, 1.1f, 1.6f), Quaternion.Euler(0f, 135f, 0f));
                organRoot.transform.localScale = Vector3.one * 1.7f;

                partTf.SetPositionAndRotation(
                    socketTf.position + new Vector3(0.03f, -0.02f, 0.01f),
                    socketTf.rotation * Quaternion.Euler(8f, -6f, 0f));

                Assert.IsTrue(BiologyLesson.TryEvaluateWorldSocketSnap(
                    partTf.position, partTf.rotation, socketTf.position, socketTf.rotation,
                    BiologyLesson.SocketSnapRadiusMeters, out var snapped));
                Assert.Less(Vector3.Distance(snapped.position, socketTf.position), 1e-5f);
                Assert.Less(Quaternion.Angle(snapped.rotation, socketTf.rotation), 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(partTf.gameObject);
                Object.DestroyImmediate( organRoot );
            }

            // 4. Parametric Physics real-parameter readouts (Optics, Transformer, DC Motor, Pendulum)
            StringAssert.Contains("d' = 30", MrHome.ComputeParametricPhysicsReadout(4, 1.0f));
            StringAssert.Contains("110.0 V", MrHome.ComputeParametricPhysicsReadout(5, 1.0f).Replace(',', '.'));
            StringAssert.Contains("N·m", MrHome.ComputeParametricPhysicsReadout(6, 1.0f));

            // 5. C08.16 code-free two-sided trust mark verification
            DesktopPairingProtocol.ShowMark("1234", "secretA", "req1");
            Assert.IsFalse(string.IsNullOrEmpty(DesktopPairingProtocol.TrustMark));
            Assert.IsFalse(DesktopPairingProtocol.Confirmed);
            DesktopPairingProtocol.ClearMark();
            Assert.IsNull(DesktopPairingProtocol.TrustMark);
        }
    }
}
