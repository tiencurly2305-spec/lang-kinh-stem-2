using CardboardXR.Stereo;
using NUnit.Framework;
using UnityEngine;

namespace CardboardXR.Stereo.Tests
{
    public class CoreV25HotfixTests
    {
        [Test]
        public void PracticeAndMarkerUrpMaterialsExistAndAvoidBuiltInStandard()
        {
            var lit = Resources.Load<Material>("I13/UrpPracticeLit");
            var unlit = Resources.Load<Material>("I13/UrpMarkerUnlit");
            Assert.IsNotNull(lit, "I13/UrpPracticeLit must exist in Resources to prevent pink cube on Android URP");
            Assert.IsNotNull(unlit, "I13/UrpMarkerUnlit must exist in Resources to prevent pink hand markers on Android URP");
            Assert.IsNotNull(lit.shader);
            Assert.IsNotNull(unlit.shader);
            Assert.IsTrue(lit.shader.name.Contains("Universal Render Pipeline"), $"Unexpected shader: {lit.shader.name}");
            Assert.IsTrue(unlit.shader.name.Contains("Universal Render Pipeline"), $"Unexpected shader: {unlit.shader.name}");
        }

        [Test]
        public void StereoRigClearsToBlackDuringPassthroughToPreventGreyBars()
        {
            var vrGrey = new Color(0.1f, 0.1f, 0.12f, 1f);
            Assert.AreEqual(Color.black, StereoRig.EffectiveBackgroundColor(true, vrGrey));
            Assert.AreEqual(vrGrey, StereoRig.EffectiveBackgroundColor(false, vrGrey));
        }

        [Test]
        public void ArPoseSourceSelectsWidestSmoothHardwareCameraConfigWithoutThermal4K()
        {
            int[] widths = { 640, 1280, 1920, 3840 };
            int[] heights = { 480, 720, 1080, 2160 };
            int[] fps = { 30, 30, 30, 30 };
            int idx = ArPoseSource.SelectBestCameraConfigurationIndex(widths, heights, fps);
            Assert.That(idx, Is.EqualTo(1).Or.EqualTo(2), "Must pick 16:9 HD/FHD over 4:3 VGA and skip 4K");
        }

        [Test]
        public void AnchorWorldFallbackDetachesFromCameraParent()
        {
            var camera = new GameObject("MockHeadCamera");
            var bench = new GameObject("MockChemBench");
            try
            {
                bench.transform.SetParent(camera.transform, false);
                var worldPose = new Pose(new Vector3(0.5f, 0f, 1.4f), Quaternion.Euler(0f, 30f, 0f));
                AnchorPlacer.PlaceInWorldFallback(bench.transform, worldPose);
                Assert.IsNull(bench.transform.parent, "World-space fallback furniture must NEVER remain parented to head camera");
                Assert.AreEqual(worldPose.position.x, bench.transform.position.x, 1e-4f);
                Assert.AreEqual(worldPose.position.z, bench.transform.position.z, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(bench);
                Object.DestroyImmediate(camera);
            }
        }
    }
}
