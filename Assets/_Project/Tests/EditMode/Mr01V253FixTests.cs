using AuraHands;
using CardboardXR.Gemini.MR01;
using CardboardXR.Stereo;
using NUnit.Framework;
using UnityEngine;

namespace CardboardXR.Stereo.Tests
{
    public sealed class Mr01V253FixTests
    {
        [Test]
        public void DynamicSafeArea_UsesSingleUnifiedScG15Profile_WithoutSecondaryWarpInset()
        {
            var def = Mr01DynamicSafeArea.CreateShineconG15Magic6ProDefault();
            var grap = ViewerParams.ScG15;

            Assert.AreEqual(grap.vendor, def.vendor);
            Assert.AreEqual(grap.model, def.model);
            Assert.AreEqual(grap.screenToLensDistance, def.screenToLensDistance, 1e-5f);
            Assert.AreEqual(grap.interLensDistance, def.interLensDistance, 1e-5f);
            Assert.AreEqual(grap.distortionCoefficients[0], def.distortionCoefficients[0], 1e-5f);

            // Varying k1/k2 must NOT change binocular safe rect (no double distortion compensation).
            var highK = new ViewerParams
            {
                vendor = grap.vendor,
                model = grap.model,
                screenToLensDistance = grap.screenToLensDistance,
                interLensDistance = grap.interLensDistance,
                leftEyeFieldOfViewAngles = (float[])grap.leftEyeFieldOfViewAngles.Clone(),
                verticalAlignment = grap.verticalAlignment,
                trayToLensDistance = grap.trayToLensDistance,
                distortionCoefficients = new[] { 0.80f, 0.50f }
            };
            var osSafe = new Rect(0, 0, 2800, 1280);
            var rectA = Mr01DynamicSafeArea.ComputeUsableBinocularSafeRect(grap, osSafe, 2800, 1280);
            var rectB = Mr01DynamicSafeArea.ComputeUsableBinocularSafeRect(highK, osSafe, 2800, 1280);

            Assert.AreEqual(rectA.xMin, rectB.xMin, 1e-5f);
            Assert.AreEqual(rectA.xMax, rectB.xMax, 1e-5f);
            Assert.AreEqual(rectA.yMin, rectB.yMin, 1e-5f);
            Assert.AreEqual(rectA.yMax, rectB.yMax, 1e-5f);
            Assert.Greater(rectA.width, 0.70f);
            Assert.Greater(rectA.height, 0.70f);
        }

        [Test]
        public void ParabolaEvaluation_DoesNotClamp_5xSquaredGives5And20()
        {
            Assert.AreEqual(5f, Mr01StemSimulationController.EvaluateParabola(5f, 0f, 0f, 1f), 1e-4f);
            Assert.AreEqual(20f, Mr01StemSimulationController.EvaluateParabola(5f, 0f, 0f, 2f), 1e-4f);
            Assert.AreEqual(0f, Mr01StemSimulationController.EvaluateParabola(5f, 0f, 0f, 0f), 1e-4f);

            var plot = Mr01StemSimulationController.MapParabolaToPlotSpace(5f, 0f, 0f, -2f, 2f, 41);
            // Index 20 is x=0 (y=0), index 30 is x=1 (y=5), index 40 is x=2 (y=20)
            Assert.AreEqual(0f, plot[20].y, 1e-4f);
            Assert.Greater(plot[40].y, plot[30].y * 3.9f, "Parabola must not flatten between x=1 and x=2.");
            Assert.AreEqual(plot[30].y * 4f, plot[40].y, 1e-3f);
        }

        [Test]
        public void SeismicTelemetry_ComputesValidPAndSWaveArrivals()
        {
            var s = Mr01StemSimulationController.ComputeEarthquakeTelemetry(60f, 15f, 6.0f, 3.5f);
            Assert.Greater(s.SWaveArrivalSec, s.PWaveArrivalSec);
            Assert.AreEqual(s.SWaveArrivalSec - s.PWaveArrivalSec, s.SpLagSec, 1e-4f);
        }

        [Test]
        public void Coordinator_EnforcesExclusivePrimaryPanel_AndBlocksHiddenRaycasts()
        {
            var host = new GameObject("Host_Test");
            var p1 = new GameObject("Panel1");
            var p2 = new GameObject("Panel2");
            try
            {
                var coord = host.AddComponent<Mr01WorkspaceCoordinator>();
                coord.RegisterPrimaryPanel(p1);
                coord.RegisterPrimaryPanel(p2);

                coord.SetExclusivePrimaryPanel(p1);
                Assert.IsTrue(p1.activeSelf);
                Assert.IsFalse(p2.activeSelf);
                Assert.IsTrue(p1.GetComponent<CanvasGroup>().blocksRaycasts);
                Assert.IsFalse(p2.GetComponent<CanvasGroup>().blocksRaycasts);

                coord.SetExclusivePrimaryPanel(p2);
                Assert.IsFalse(p1.activeSelf);
                Assert.IsTrue(p2.activeSelf);
                Assert.IsFalse(p1.GetComponent<CanvasGroup>().blocksRaycasts);
                Assert.IsTrue(p2.GetComponent<CanvasGroup>().blocksRaycasts);
            }
            finally
            {
                Object.DestroyImmediate(p1);
                Object.DestroyImmediate(p2);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void Coordinator_LocksSpatialInteractionOn6DofLost_WhileAllowingPalmMenuRecovery()
        {
            var host = new GameObject("Host_6DoF");
            var winGo = new GameObject("FloatingWin");
            try
            {
                var coord = host.AddComponent<Mr01WorkspaceCoordinator>();
                var win = winGo.AddComponent<Mr01FloatingWindowManipulator>();
                coord.RegisterWindow(win);

                coord.Set6DofTrackingState(Mr01Tracking6DofState.Anchored);
                Assert.IsFalse(coord.IsSpatialInteractionLocked);

                var beginGrab = new Intent
                {
                    kind = Gesture.Drag,
                    phase = Phase.Begin,
                    targetId = "FloatingWin",
                    session = "L1",
                    deltaUv = new Vec2(0.05f, 0f)
                };
                Assert.IsTrue(coord.DispatchHandIntent(beginGrab));
                Assert.IsTrue(win.IsCaptured);

                // Losing 6DoF locks spatial interaction and cancels active capture
                coord.Set6DofTrackingState(Mr01Tracking6DofState.TrackingLost);
                Assert.IsTrue(coord.IsSpatialInteractionLocked);
                Assert.IsFalse(win.IsCaptured);
                Assert.IsFalse(coord.DispatchHandIntent(beginGrab));

                // PalmMenu recovery remains accessible when 6DoF is lost
                var palm = new Intent { kind = Gesture.PalmMenu, phase = Phase.Begin };
                Assert.IsTrue(coord.DispatchHandIntent(palm));
                Assert.IsTrue(coord.IsPalmMenuVisible);
            }
            finally
            {
                Object.DestroyImmediate(winGo);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ScreenCatalog_Has63Total_62Active_U04Disabled()
        {
            Assert.AreEqual(63, Mr01ScreenCatalog.TotalCount);
            Assert.AreEqual(62, Mr01ScreenCatalog.ActiveCount);
            Assert.AreEqual(1, Mr01ScreenCatalog.DisabledCount);
            Assert.IsTrue(Mr01ScreenCatalog.TryGet(Mr01ScreenId.U04, out var u04));
            Assert.IsTrue(u04.Disabled);
        }
    }
}
