using CardboardXR.Demos;
using NUnit.Framework;
using UnityEngine;

namespace CardboardXR.Stereo.Tests
{
    public class Mr01ShellV251Tests
    {
        [Test]
        public void GeographyVisualBuildsUrpPartsWithoutBuiltInStandardShader()
        {
            for (int i = 0; i < 3; i++)
            {
                var go = MrHome.BuildGeographyVisual(i);
                try
                {
                    var renderers = go.GetComponentsInChildren<Renderer>(true);
                    Assert.GreaterOrEqual(renderers.Length, 3, $"Geography model {i} must have >=3 visual parts");
                    foreach (var r in renderers)
                    {
                        Assert.IsNotNull(r.sharedMaterial);
                        Assert.IsNotNull(r.sharedMaterial.shader);
                        Assert.IsTrue(r.sharedMaterial.shader.name.Contains("Universal Render Pipeline"),
                            $"Geography part {r.name} must use URP shader, got {r.sharedMaterial.shader.name}");
                    }
                    var content = go.AddComponent<I10ClassroomContent>();
                    content.Set("geography", go.transform, "Địa lý " + i);
                    Assert.AreEqual("geography", content.ScopeId);
                    Assert.AreEqual(go.transform, content.VisualRoot);
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void HandStreamEligibilityAllowsRgbOrArCameraWithoutWorldAnchorLock()
        {
            Assert.IsTrue(I10HandHost.IsHandStreamEligible(enabled: true, failed: false, paused: false, handsRequested: true, hasRecentCamera: true));
            Assert.IsFalse(I10HandHost.IsHandStreamEligible(enabled: true, failed: false, paused: false, handsRequested: false, hasRecentCamera: true));
            Assert.IsFalse(I10HandHost.IsHandStreamEligible(enabled: true, failed: false, paused: false, handsRequested: true, hasRecentCamera: false));
            Assert.IsFalse(I10HandHost.IsHandStreamEligible(enabled: false, failed: false, paused: false, handsRequested: true, hasRecentCamera: true));
        }
    }
}
