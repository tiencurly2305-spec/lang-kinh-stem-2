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

            // HONOR Magic6 Pro / non-ARCore 3DoF: never reports 6DoF
            Assert.AreEqual(SpatialTrackingPhase.Fallback3Dof, health.Step(false, false, 0.016f));
            Assert.IsFalse(health.WorldAnchorsAvailable);
            string honorLabel = HeadPoseFusion.FormatTrackingModeLabel(HeadPoseFusion.Mode.ThreeDof, health.Phase, false);
            Assert.IsTrue(honorLabel.Contains("3DoF"), $"Expected 3DoF label, got: {honorLabel}");
            Assert.IsFalse(honorLabel.Contains("6DoF"), $"3DoF mode must NEVER claim 6DoF, got: {honorLabel}");

            // Valid 6DoF startup (> 0.10s stable translation)
            health.Step(true, true, 0.06f);
            Assert.AreEqual(SpatialTrackingPhase.Initializing, health.Phase);
            health.Step(true, true, 0.06f);
            Assert.AreEqual(SpatialTrackingPhase.Tracking6Dof, health.Phase);
            Assert.IsTrue(health.WorldAnchorsAvailable);
            Assert.AreEqual("6DoF · ARCore",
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
                Assert.Greater(rig.PassthroughFillScale, StereoRig.MinPassthroughFillScale);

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
        public void MrCameraSelectsWidestRearCameraAndReportsHonestCropMetrics()
        {
            var honorLike = new[]
            {
                new MrCamera.CameraCandidate("Front Camera", isFrontFacing: true, WebCamKind.WideAngle),
                new MrCamera.CameraCandidate("Back Depth ToF", isFrontFacing: false, WebCamKind.WideAngle),
                new MrCamera.CameraCandidate("Back Telephoto 2.5x", isFrontFacing: false, WebCamKind.Telephoto),
                new MrCamera.CameraCandidate("Back Camera 0", isFrontFacing: false, WebCamKind.WideAngle),
                new MrCamera.CameraCandidate("Back Ultra Wide 0.5x", isFrontFacing: false, WebCamKind.UltraWideAngle),
            };
            Assert.AreEqual(4, MrCamera.SelectBestRearCameraIndex(honorLike),
                "Must prefer rear UltraWide camera when available for maximum physical FOV");

            var standardRearOnly = new[]
            {
                new MrCamera.CameraCandidate("Front Camera", isFrontFacing: true, WebCamKind.WideAngle),
                new MrCamera.CameraCandidate("Back Telephoto", isFrontFacing: false, WebCamKind.Telephoto),
                new MrCamera.CameraCandidate("Back Camera 0", isFrontFacing: false, WebCamKind.WideAngle),
            };
            Assert.AreEqual(2, MrCamera.SelectBestRearCameraIndex(standardRearOnly),
                "Must prefer standard rear wide camera over front or telephoto");

            var report0 = MrCamera.ComputeRgbCoverageReport(1920, 1080, 0, false, new Vector2(4.0f, 3.0f), new Vector2(5.3333f, 3.0f));
            Assert.AreEqual(1920, report0.UprightWidth);
            Assert.AreEqual(1080, report0.UprightHeight);
            Assert.AreEqual(25f, report0.HorizontalCropPercent, 0.1f);
            Assert.AreEqual(0f, report0.VerticalCropPercent, 0.1f);

            var report90 = MrCamera.ComputeRgbCoverageReport(1920, 1080, 90, true, new Vector2(3.0f, 4.0f), new Vector2(5.3333f, 3.0f));
            Assert.AreEqual(1080, report90.UprightWidth);
            Assert.AreEqual(1920, report90.UprightHeight);
            Assert.IsTrue(report90.Mirrored);
            Assert.AreEqual(0f, report90.HorizontalCropPercent, 0.1f);
            Assert.AreEqual(25f, report90.VerticalCropPercent, 0.1f);
        }
    }
}
