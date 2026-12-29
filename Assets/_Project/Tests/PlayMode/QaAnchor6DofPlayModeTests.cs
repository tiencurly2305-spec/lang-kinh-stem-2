using System.Collections;
using CardboardXR.Gemini.MR01;
using CardboardXR.Stereo;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CardboardXR.Hands.Tests
{
    public class QaAnchor6DofPlayModeTests
    {
        [UnityTest]
        public IEnumerator VirtualRoom4x4x27TrajectoryConcavePostAwaitAndTrackingLossPassWithZeroLeaks()
        {
            Mr01PrefabCatalog.InvalidateCache();
            yield return null;

            var report = QaAnchor6DofHarness.RunFullSimulationSuite(Mr01PrefabCatalog.Get);
            Assert.IsTrue(report.AllChecksPassed, string.Join("; ", report.FailureMessages));
            Assert.AreEqual("SYNTHETIC_SIMULATION (NOT_PHYSICAL_ARCORE_DEVICE)", report.TelemetrySource);
            Assert.AreEqual("NOT_RUN_DEVICE_PENDING", report.PhysicalArCoreDeviceStatus);
            Assert.GreaterOrEqual(report.TrajectoryWaypointsTested, 25);
            Assert.Less(report.MaxWorldLockPositionErrorCm, 0.01f);
            Assert.Less(report.MaxWorldLockAngleErrorDeg, 0.01f);
            Assert.IsTrue(report.ConcaveMidEdgeSpikeRejected);
            Assert.IsTrue(report.ConcaveCabinetNotchDemotedToBenchOnly);
            Assert.IsTrue(report.PostAwaitBoundaryShrinkRejected);
            Assert.IsTrue(report.PostAwaitUnrelatedPlaneIdRejected);
            Assert.IsTrue(report.PostAwaitValidSubsumptionAccepted);
            Assert.IsTrue(report.TrackingLossImmediateStatusAndSurvived);
            Assert.IsTrue(report.LateAndSupersededAnchorsRejected);
            Assert.IsTrue(report.NeverParentedToCamera);
            Assert.GreaterOrEqual(report.ReusedAnchorHits, 1);
            Assert.AreEqual(0, report.LeakedAnchorCount);
        }
    }
}
