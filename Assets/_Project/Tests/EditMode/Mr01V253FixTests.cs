using AuraHands;
using CardboardXR.Gemini.MR01;
using CardboardXR.Stereo;
using NUnit.Framework;
using UnityEngine;
using Vec2 = System.Numerics.Vector2;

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

        [Test]
        public void ScreenCatalog_MatchesCanonicalV253LogicMatrix()
        {
            Assert.IsTrue(Mr01ScreenCatalog.IsBlocked(Mr01ScreenId.U04));
            Assert.IsFalse(Mr01ScreenCatalog.IsBlocked(Mr01ScreenId.L09));

            Assert.IsTrue(Mr01ScreenCatalog.TryGet(Mr01ScreenId.U01, out var u01));
            Assert.AreEqual("Ứng dụng", u01.TitleVi);
            Assert.IsTrue(Mr01ScreenCatalog.TryGet(Mr01ScreenId.U02, out var u02));
            Assert.AreEqual("Xem phim", u02.TitleVi);
            Assert.IsTrue(Mr01ScreenCatalog.TryGet(Mr01ScreenId.U03, out var u03));
            Assert.AreEqual("Hệ thống", u03.TitleVi);
            Assert.IsTrue(Mr01ScreenCatalog.TryGet(Mr01ScreenId.U05, out var u05));
            Assert.AreEqual("Đa nhiệm", u05.TitleVi);

            Assert.IsTrue(Mr01ScreenCatalog.TryGet(Mr01ScreenId.S06, out var s06));
            Assert.AreEqual("Tế bào động vật", s06.TitleVi);
            Assert.IsTrue(Mr01ScreenCatalog.TryGet(Mr01ScreenId.S07, out var s07));
            Assert.AreEqual("ADN xoắn kép", s07.TitleVi);
            Assert.IsTrue(Mr01ScreenCatalog.TryGet(Mr01ScreenId.S08, out var s08));
            Assert.AreEqual("Nhân đôi ADN", s08.TitleVi);
            Assert.IsTrue(Mr01ScreenCatalog.TryGet(Mr01ScreenId.K03, out var k03));
            Assert.AreEqual(Mr01RoomType.Geography, k03.Room);
        }

        [Test]
        public void CabinetFocus_SingleTooltip_DualHandIndependent_AndCleanTeardown()
        {
            var host = new GameObject("CabinetFocusTest");
            try
            {
                var focus = host.AddComponent<Mr01CabinetFocusController>();
                focus.RegisterItem(new Mr01CabinetItemSpec("chem_hcl", "Axit HCl 1M", Mr01CabinetItemCategory.ChemReagent, "slot_1", maxActiveInstances: 1));
                focus.RegisterItem(new Mr01CabinetItemSpec("chem_beaker", "Cốc thủy tinh 250 mL", Mr01CabinetItemCategory.ChemApparatus, "slot_2", maxActiveInstances: 2));

                // Left hovers HCl -> tooltip shows HCl
                focus.ReportHandHover(Mr01CabinetHandId.Left, "chem_hcl", isOccluded: false, nowSeconds: 1.0f);
                Assert.AreEqual("chem_hcl", focus.ActiveTooltipItemId);
                Assert.AreEqual("Axit HCl 1M", focus.ActiveTooltipLabelVi);

                // Right hovers Beaker -> single tooltip switches to most recently focused hand (Beaker)
                focus.ReportHandHover(Mr01CabinetHandId.Right, "chem_beaker", isOccluded: false, nowSeconds: 1.2f);
                Assert.AreEqual("chem_beaker", focus.ActiveTooltipItemId);
                Assert.AreEqual("Cốc thủy tinh 250 mL", focus.ActiveTooltipLabelVi);

                // Both hands independently grab two different objects
                Assert.IsTrue(focus.TryTakeFromCabinet(Mr01CabinetHandId.Left, "chem_hcl"));
                Assert.IsTrue(focus.TryTakeFromCabinet(Mr01CabinetHandId.Right, "chem_beaker"));
                Assert.AreEqual("chem_hcl", focus.GetHeldItemId(Mr01CabinetHandId.Left));
                Assert.AreEqual("chem_beaker", focus.GetHeldItemId(Mr01CabinetHandId.Right));
                Assert.IsFalse(focus.IsTooltipVisible);

                // MaxActiveInstances=1 blocks infinite duplication on HCl
                Assert.AreEqual(1, focus.GetActiveInstanceCount("chem_hcl"));
                Assert.IsTrue(focus.TryReturnToCabinet(Mr01CabinetHandId.Left));
                Assert.AreEqual(0, focus.GetActiveInstanceCount("chem_hcl"));

                // Tracking loss clears hover & active capture immediately
                focus.ReportHandHover(Mr01CabinetHandId.Left, "chem_hcl", isOccluded: false, nowSeconds: 2.0f);
                Assert.IsTrue(focus.IsTooltipVisible);
                focus.OnTrackingLost();
                Assert.IsFalse(focus.IsTooltipVisible);
                Assert.IsFalse(focus.IsHandHolding(Mr01CabinetHandId.Right));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void HierarchicalMenu_SingleActiveGroup_AutoCollapse_And50xNoLeak()
        {
            var host = new GameObject("HierarchicalMenuTest");
            var panelA = new GameObject("PanelA");
            var panelB = new GameObject("PanelB");
            try
            {
                var menu = host.AddComponent<Mr01HierarchicalMenuController>();
                int opens = 0;
                for (int i = 0; i < 50; i++)
                {
                    menu.RegisterGroup("Dụng cụ", panelA, () => opens++);
                    menu.RegisterGroup("Hóa chất", panelB, () => opens++);
                    menu.ToggleGroup("Dụng cụ");
                    menu.ToggleGroup("Hóa chất");
                    menu.UnbindAll();
                }
                Assert.AreEqual(0, menu.RegisteredHandlerCount);
                Assert.AreEqual(100, opens); // Exactly 1 callback per ToggleGroup open across 50 cycles

                menu.RegisterGroup("Dụng cụ", panelA);
                menu.RegisterGroup("Hóa chất", panelB);
                Assert.AreEqual("Dụng cụ", menu.ToggleGroup("Dụng cụ"));
                Assert.IsTrue(panelA.activeSelf);
                Assert.IsFalse(panelB.activeSelf);

                // Opening B closes A
                Assert.AreEqual("Hóa chất", menu.ToggleGroup("Hóa chất"));
                Assert.IsFalse(panelA.activeSelf);
                Assert.IsTrue(panelB.activeSelf);

                // Manipulation auto-collapses without hiding emergency controls, and release does NOT auto-explode
                menu.NotifyManipulationStarted();
                Assert.AreEqual(string.Empty, menu.ActiveGroup);
                Assert.IsFalse(panelB.activeSelf);
                Assert.IsTrue(menu.AreEmergencyControlsAccessible);
                menu.NotifyManipulationEnded();
                Assert.AreEqual(string.Empty, menu.ActiveGroup);
            }
            finally
            {
                Object.DestroyImmediate(panelA);
                Object.DestroyImmediate(panelB);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ChemistryLab_PerVesselIndependentState_AndNoFakeReaction()
        {
            var host = new GameObject("ChemLabTest");
            try
            {
                var lab = host.AddComponent<Mr01ChemistryLabController>();
                Assert.IsTrue(lab.IsFreePracticeMode);
                Assert.AreEqual(39, Mr01ChemistryLabController.CatalogReagentCount);

                // Zero reactants -> no fake reaction
                lab.ComputeAndApplyReactionInVessel("beaker_250ml_01", "Fe+HCl", 0f, 55.845f, 0.2f, 1.0f);
                Assert.IsFalse(lab.GetOrCreateVessel("beaker_250ml_01").HasReaction);

                // Real reaction in beaker 1 must not mutate beaker 2
                lab.ComputeAndApplyReactionInVessel("beaker_250ml_01", "Fe+HCl", 5.6f, 55.845f, 0.2f, 1.0f);
                Assert.IsTrue(lab.GetOrCreateVessel("beaker_250ml_01").HasReaction);
                Assert.IsFalse(lab.GetOrCreateVessel("beaker_250ml_02").HasReaction);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void BiologyLab_RealQuizFeedback_And38HeartStructures()
        {
            var host = new GameObject("BioLabTest");
            try
            {
                var bio = host.AddComponent<Mr01BiologyLabController>();
                Assert.AreEqual(38, Mr01BiologyLabController.HeartStructureCount);
                bio.OpenQuiz(0);
                Assert.IsTrue(bio.SubmitQuizAnswer(bio.CurrentQuizQuestion.CorrectIndex));
                Assert.IsTrue(bio.LastQuizFeedbackVi.StartsWith("Chính xác!"));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }
    }
}
