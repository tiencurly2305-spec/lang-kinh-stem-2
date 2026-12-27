using CardboardXR.Demos;
using CardboardXR.Gemini;
using CardboardXR.Gemini.MR01;
using CardboardXR.UI;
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
                    Assert.IsTrue(MrHome.HasActiveRenderedMesh(go), $"Geography model {i} must pass HasActiveRenderedMesh");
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

        [Test]
        public void RuntimeBinderRejectsEmptyPlaceholderAndVerifiesVisualPlusCastScope()
        {
            var hostGo = new GameObject("TestBinderHost");
            var mathEmpty = new GameObject("EmptyOxyzPlaceholder");
            var geoValid = MrHome.BuildGeographyVisual(0);
            try
            {
                var coord = hostGo.AddComponent<Mr01WorkspaceCoordinator>();
                var binder = hostGo.AddComponent<Mr01RuntimeBinder>();
                bool cleanedPrev = false;
                binder.ConfigureRuntime(coord);
                binder.BindShellActions(cleanupActiveRoom: () => cleanedPrev = true);
                binder.ConfigureSubjectRooms(mathEmpty, geoValid);

                // QA #24 negative control 1: empty placeholder with 0 Renderers must FAIL and stay inactive.
                Assert.IsFalse(binder.OpenAuraRoom("math"), "Empty placeholder without Renderer must never report success");
                Assert.IsFalse(mathEmpty.activeSelf, "Failed placeholder must be deactivated");
                Assert.IsTrue(cleanedPrev, "Previous active room cleanup must run before opening target room");

                // QA #24 negative control 2: rendered visual WITHOUT I10ClassroomContent scope must FAIL.
                Assert.IsFalse(binder.OpenAuraRoom("geography"), "Visual without I10ClassroomContent must not pass");
                Assert.IsFalse(geoValid.activeSelf);

                // Negative control 3: wrong CAST scope must FAIL.
                var cast = geoValid.AddComponent<I10ClassroomContent>();
                cast.Set("chemistry", geoValid.transform, "Wrong scope");
                Assert.IsFalse(binder.OpenAuraRoom("geography"), "Mismatched CAST scope must not pass");

                // Positive control: active visual + matching "geography" CAST scope must PASS.
                cast.Set("geography", geoValid.transform, "Trái Đất");
                Assert.IsTrue(binder.OpenAuraRoom("geography"), "Verified Earth visual + geography CAST scope must succeed");
                Assert.IsTrue(geoValid.activeSelf);
                Assert.AreEqual(Mr01RoomType.Geography, coord.CurrentRoom);
                Assert.AreEqual(Mr01ScreenId.K03, coord.CurrentScreen);
            }
            finally
            {
                Object.DestroyImmediate(hostGo);
                Object.DestroyImmediate(mathEmpty);
                Object.DestroyImmediate(geoValid);
            }
        }

        [Test]
        public void RuntimeBinderPreservesHomeDelegatesAndInvokesRealShellActions()
        {
            var homePrefab = I13Prefab.Get("MR01_Nav_HomeHubPanel");
            Assert.IsNotNull(homePrefab, "MR01_Nav_HomeHubPanel prefab must exist in I13");

            var hostGo = new GameObject("TestShellHost");
            var panel = Object.Instantiate(homePrefab);
            try
            {
                var coord = hostGo.AddComponent<Mr01WorkspaceCoordinator>();
                var binder = hostGo.AddComponent<Mr01RuntimeBinder>();
                var adapter = panel.GetComponent<GeminiMr01UiAdapter>() ?? panel.AddComponent<GeminiMr01UiAdapter>();

                // Simulate MrHome's existing listener on Gate_Learning
                bool mrHomeLearningFired = false;
                M3Button gateLearning = null;
                foreach (var btn in panel.GetComponentsInChildren<M3Button>(true))
                    if (btn.name == "Gate_Learning") { gateLearning = btn; break; }
                Assert.IsNotNull(gateLearning);
                gateLearning.Button.onClick.AddListener(() => mrHomeLearningFired = true);

                // Preserve mode must NOT wipe MrHome's existing listener!
                binder.ConfigureRuntime(coord, homeHub: adapter, dock: adapter, preserveExistingListeners: true);
                gateLearning.Button.onClick.Invoke();
                Assert.IsTrue(mrHomeLearningFired, "Preserve mode must keep MrHome's existing Gate_Learning delegate intact");
                Assert.AreEqual(Mr01ScreenId.H04, coord.CurrentScreen);

                // Standalone mode must invoke real shell actions, not enum-only NavigateTo stubs.
                bool shellCastFired = false;
                bool shellSystemFired = false;
                var binder2 = hostGo.AddComponent<Mr01RuntimeBinder>();
                binder2.BindShellActions(openCast: () => shellCastFired = true, openSystem: () => shellSystemFired = true);
                binder2.ConfigureRuntime(coord, homeHub: adapter, dock: adapter, preserveExistingListeners: false);

                M3Button dockCast = null, gateSystem = null;
                foreach (var btn in panel.GetComponentsInChildren<M3Button>(true))
                {
                    if (btn.name == "Dock_Cast") dockCast = btn;
                    if (btn.name == "Gate_System") gateSystem = btn;
                }
                Assert.IsNotNull(dockCast);
                Assert.IsNotNull(gateSystem);
                dockCast.Button.onClick.Invoke();
                gateSystem.Button.onClick.Invoke();
                Assert.IsTrue(shellCastFired, "Dock_Cast must invoke real CAST shell action");
                Assert.IsTrue(shellSystemFired, "Gate_System must invoke real System shell action");
            }
            finally
            {
                Object.DestroyImmediate(panel);
                Object.DestroyImmediate(hostGo);
            }
        }

        [Test]
        public void PrefabCatalogResolvesAuthoredAppsCastAndGrapEarthAndControllersInitialize()
        {
            Mr01PrefabCatalog.InvalidateCache();
            var appsPrefab = Mr01PrefabCatalog.Get("MR01_Apps_MediaHub_Proposal");
            var castPrefab = Mr01PrefabCatalog.Get("MR01_Cast_ClassroomWifiQrPanel");
            var earthPrefab = Mr01PrefabCatalog.Get("Grap_geo_earth_layers_globe");
            Assert.IsNotNull(appsPrefab, "MR01_Apps_MediaHub_Proposal must resolve from Mr01PrefabCatalog");
            Assert.IsNotNull(castPrefab, "MR01_Cast_ClassroomWifiQrPanel must resolve from Mr01PrefabCatalog");
            Assert.IsNotNull(earthPrefab, "Grap_geo_earth_layers_globe must resolve from Mr01PrefabCatalog");

            var appsObj = Object.Instantiate(appsPrefab);
            var castObj = Object.Instantiate(castPrefab);
            var earthObj = Object.Instantiate(earthPrefab);
            try
            {
                var host = appsObj.AddComponent<Mr01FloatingAppHost>();
                var relay = appsObj.AddComponent<Mr01WebViewInputRelay>();
                var appCtrl = appsObj.AddComponent<Mr01AppPanelController>();
                bool closed = false;
                appCtrl.Initialize(host, () => closed = true);
                Assert.IsNotNull(relay);

                var castCtrl = castObj.AddComponent<Mr01CastPanelController>();
                Assert.IsTrue(castCtrl.Initialize(), "MR01_Cast_ClassroomWifiQrPanel controller must initialize cleanly");
                castCtrl.Stop();

                Assert.IsTrue(MrHome.HasActiveRenderedMesh(earthObj), "Grap 4-layer Earth prefab must have active rendered meshes");
                Assert.IsFalse(closed);
            }
            finally
            {
                Object.DestroyImmediate(appsObj);
                Object.DestroyImmediate(castObj);
                Object.DestroyImmediate(earthObj);
            }
        }

        [Test]
        public void WindowResizeCornersProvideTwoCornersRespectPinAndClampScale()
        {
            var go = new GameObject("TestWindow", typeof(RectTransform));
            try
            {
                var rt = go.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(600, 360);
                rt.localScale = Vector3.one * 0.002f;

                var corners = Mr01WindowResizeCorners.Attach(rt, null, pinned: false);
                Assert.IsNotNull(corners.CornerBL);
                Assert.IsNotNull(corners.CornerBR);
                Assert.IsTrue(corners.CornerBL.activeSelf);
                Assert.IsTrue(corners.CornerBR.activeSelf);

                Assert.IsTrue(corners.TryApplyUniformScale(3.0f));
                Assert.AreEqual(Mr01WindowResizeCorners.MaxScaleMultiplier, corners.CurrentScaleMultiplier, 1e-3f);

                Assert.IsTrue(corners.TryApplyUniformScale(0.1f));
                Assert.AreEqual(Mr01WindowResizeCorners.MinScaleMultiplier, corners.CurrentScaleMultiplier, 1e-3f);

                corners.SetPinned(true);
                Assert.IsFalse(corners.CornerBL.activeSelf);
                Assert.IsFalse(corners.CornerBR.activeSelf);
                Assert.IsFalse(corners.TryApplyUniformScale(1.2f), "Pinned window must refuse resize");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void ScreenU04RecordingRemainsStrictlyDisabled()
        {
            Assert.IsFalse(Mr01WorkspaceCoordinator.AllowVideoRecording);
            var go = new GameObject("TestCoordinator");
            try
            {
                var coord = go.AddComponent<Mr01WorkspaceCoordinator>();
                coord.NavigateTo(Mr01ScreenId.H04, Mr01RoomType.Lobby);
                coord.NavigateTo(Mr01ScreenId.U04, Mr01RoomType.SystemSettings);
                Assert.AreEqual(Mr01ScreenId.H04, coord.CurrentScreen, "U04 recording screen must be blocked");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
