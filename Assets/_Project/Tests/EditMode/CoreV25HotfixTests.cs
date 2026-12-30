using System.Reflection;
using CardboardXR.Stereo;
using NUnit.Framework;
using UnityEngine;

namespace CardboardXR.Stereo.Tests
{
    public class CoreV25HotfixTests
    {
        static FieldInfo RigField(string name)
        {
            var field = typeof(StereoRig).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, "StereoRig field missing: " + name);
            return field;
        }

        [TestCase(0.2f, 0f)]
        [TestCase(-0.2f, 0f)]
        [TestCase(0f, 0f)]
        [TestCase(0f, -0.6f)]
        public void MonoEyesUseOneIsotropicScaleAndRestoreVR(float cx, float cy)
        {
            var root = new GameObject("QA251Inactive");
            root.SetActive(false);
            try
            {
                var viewer = ViewerParams.CardboardV1;
                viewer.leftEyeFieldOfViewAngles = new[] { 45f, 35f, 40f, 40f };
                var lens = new LensDistortion(viewer, 0.16f, 0.09f);
                var rig = root.AddComponent<StereoRig>();
                RigField("m_Lens").SetValue(rig, lens);
                RigField("m_MonoEyes").SetValue(rig, true);
                var cameras = (Camera[])RigField("m_EyeCameras").GetValue(rig);
                var reference = new Matrix4x4[2];
                for (int i = 0; i < 2; i++)
                {
                    var child = new GameObject("QA251Eye" + i);
                    child.transform.SetParent(root.transform, false);
                    cameras[i] = child.AddComponent<Camera>();
                    reference[i] = lens.GetProjectionMatrix((Eye)i, 0.05f, 1000f);
                }

                float expected = Mathf.Min(1f,
                    (0.7f - Mathf.Abs(cx)) / Mathf.Tan(45f * Mathf.Deg2Rad),
                    (1f - Mathf.Abs(cy)) / Mathf.Tan(40f * Mathf.Deg2Rad));
                rig.SetPassthroughFrustum(new Vector2(cx, cy), new Vector2(1.4f, 2f));
                // V25.3 Default: eye projection matrices stay locked 1:1 to LensDistortion (zero 2.13x zoom/bulge!)
                Assert.IsFalse(rig.AllowPassthroughProjectionZoom);
                Assert.AreEqual(1f, rig.PassthroughFillScale, 1e-4f);
                Assert.AreEqual(expected, rig.MeasuredCameraCoverageScale, 1e-4f);
                for (int i = 0; i < 2; i++)
                {
                    var unscaled = cameras[i].projectionMatrix;
                    Assert.AreEqual(reference[i].m00, unscaled.m00, 1e-4f);
                    Assert.AreEqual(reference[i].m11, unscaled.m11, 1e-4f);
                }

                // Opt-in isotropic zoom math still scales both axes equally without stretching and restores cleanly
                rig.AllowPassthroughProjectionZoom = true;
                for (int i = 0; i < 2; i++)
                {
                    var actual = cameras[i].projectionMatrix;
                    Assert.AreEqual(expected, reference[i].m00 / actual.m00, 1e-4f, "horizontal " + i);
                    Assert.AreEqual(expected, reference[i].m11 / actual.m11, 1e-4f, "vertical " + i);
                    Assert.AreEqual(reference[i].m02, actual.m02, 1e-4f, "horizontal axis " + i);
                    Assert.AreEqual(reference[i].m12, actual.m12, 1e-4f, "vertical axis " + i);
                }
                Assert.AreEqual(expected, rig.PassthroughFillScale, 1e-4f);
                rig.ClearPassthroughFrustum();
                for (int i = 0; i < 2; i++)
                {
                    var actual = cameras[i].projectionMatrix;
                    Assert.AreEqual(reference[i].m00, actual.m00, 1e-4f);
                    Assert.AreEqual(reference[i].m11, actual.m11, 1e-4f);
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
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
        public void ArPoseSourceSelectsFullSensorSmoothHardwareCameraConfigWithoutThermal4K()
        {
            int[] widths = { 640, 1280, 1440, 3840 };
            int[] heights = { 480, 720, 1080, 2160 };
            int[] fps = { 30, 30, 30, 30 };
            int idx = ArPoseSource.SelectBestCameraConfigurationIndex(widths, heights, fps);
            Assert.AreEqual(2, idx, "Must prefer full uncropped 1440x1080 4:3 sensor for maximum vertical hand reach and skip 4K");
        }

        [Test]
        public void StereoRigPassthroughFullBleedFitsInsidePhysicalCameraWithoutStretch()
        {
            // Typical Cardboard eye: 40 deg each side (~80x80 deg), physical camera ~64x48 deg
            float deg40 = 40f * Mathf.Deg2Rad;
            var eyeFov = new Vector4(deg40, deg40, deg40, deg40);
            var camCenter = Vector2.zero;
            var camSize = new Vector2(2f * Mathf.Tan(32f * Mathf.Deg2Rad), 2f * Mathf.Tan(24f * Mathf.Deg2Rad));

            float scale = StereoRig.ComputePassthroughFullBleedScale(eyeFov, camCenter, camSize);
            Assert.That(scale, Is.LessThan(1f).And.GreaterThan(0.4f));

            var proj = StereoRig.BuildScaledProjectionMatrix(eyeFov, scale, 0.05f, 100f);
            // Aspect ratio must remain 1.0 (zero stretch!) because isotropic scale applies equally to X and Y
            Assert.AreEqual(proj.m00, proj.m11, 1e-4f, "Isotropic full-bleed fit must never stretch X vs Y");

            // All 4 eye corners at unit depth must lie strictly inside the physical camera frustum (zero bars!)
            float halfX = 1f / proj.m00;
            float halfY = 1f / proj.m11;
            Assert.That(halfX, Is.LessThanOrEqualTo(camSize.x * 0.5f + 1e-4f));
            Assert.That(halfY, Is.LessThanOrEqualTo(camSize.y * 0.5f + 1e-4f));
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
