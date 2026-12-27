// QA #7 for #21. In a disposable worktree copy next to CoreV25HotfixTests.cs.
// No render or sensor, only the actual StereoRig projection path on an inactive rig.
// These are synthetic regression inputs, never a viewer/device calibration.
using System.Reflection;
using CardboardXR.Stereo;
using NUnit.Framework;
using UnityEngine;

namespace CardboardXR.Stereo.Tests
{
    public class V251ProjectionTests
    {
        static FieldInfo Field(string name)
        {
            var field = typeof(StereoRig).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, "Review QA fixture after StereoRig refactor: " + name);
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
                viewer.leftEyeFieldOfViewAngles = new[] {45f, 35f, 40f, 40f};
                var lens = new LensDistortion(viewer, 0.16f, 0.09f);
                var rig = root.AddComponent<StereoRig>();
                Field("m_Lens").SetValue(rig, lens);
                Field("m_MonoEyes").SetValue(rig, true);
                var cameras = (Camera[])Field("m_EyeCameras").GetValue(rig);
                var reference = new Matrix4x4[2];
                for (int i = 0; i < 2; i++)
                {
                    var child = new GameObject("QA251Eye" + i);
                    child.transform.SetParent(root.transform, false);
                    cameras[i] = child.AddComponent<Camera>();
                    reference[i] = lens.GetProjectionMatrix((Eye)i, 0.05f, 1000f);
                }
                // Mirrored FOV. The wider eye edge must fit the narrower side of the source.
                float expected = Mathf.Min(1f,
                    (0.7f - Mathf.Abs(cx)) / Mathf.Tan(45f * Mathf.Deg2Rad),
                    (1f - Mathf.Abs(cy)) / Mathf.Tan(40f * Mathf.Deg2Rad));
                rig.SetPassthroughFrustum(new Vector2(cx, cy), new Vector2(1.4f, 2f));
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
    }
}
