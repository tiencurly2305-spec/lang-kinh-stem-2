using CardboardXR.Demos;
using CardboardXR.Demos.Chemistry;
using System.Reflection;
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
        public void PalmSettingsOverlayDoesNotUnloadActiveLesson()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var coreGo = new GameObject("OverlayCore");
            var homeGo = new GameObject("OverlayHome");
            var shellGo = new GameObject("OverlayShell");
            try
            {
                var demos = coreGo.AddComponent<DemoManager>();
                var core = coreGo.AddComponent<CoreServices>();
                typeof(CoreServices).GetField("m_Demos", flags).SetValue(core, demos);
                var home = homeGo.AddComponent<MrHome>();
                var shell = shellGo.AddComponent<Mr01LiveShellHost>();
                shell.BindToCore(core);
                typeof(Mr01LiveShellHost).GetField("m_Home", flags).SetValue(shell, home);
                var entry = new DemoCatalog.Entry { Id = "biology" };
                typeof(DemoManager).GetField("m_Current", flags).SetValue(demos, entry);

                var route = typeof(Mr01LiveShellHost).GetMethod("OpenPalmOverlay", flags);
                Assert.IsNotNull(route);
                int calls = 0;
                route.Invoke(shell, new object[] { (System.Action<MrHome>)(h => {
                    Assert.AreSame(home, h); calls++;
                }) });
                Assert.AreEqual(1, calls, "Settings must run in the active lesson");
                Assert.AreSame(entry, demos.Current);
                Assert.IsFalse(demos.IsBusy);
                Assert.IsFalse(shell.HasPendingPalmDestination);
                typeof(DemoManager).GetField("m_Busy", flags).SetValue(demos, true);
                route.Invoke(shell, new object[] { (System.Action<MrHome>)(_ => calls++) });
                Assert.AreEqual(1, calls, "Do not mount a settings overlay during scene transition");
            }
            finally
            {
                Object.DestroyImmediate(shellGo);
                Object.DestroyImmediate(homeGo);
                Object.DestroyImmediate(coreGo);
            }
        }

        [Test]
        public void UnsupportedExternalMediaAndAndroidAppsKeepUserInStem()
        {
            var go = new GameObject("AppSurfaceFixture", typeof(RectTransform));
            try
            {
                var host = go.AddComponent<Mr01FloatingAppHost>();
                host.OpenYouTube("https://www.youtube.com/watch?v=ABCDEFGHIJK");
                Assert.IsFalse(host.HasContent);
                Assert.IsFalse(host.Picking);
                StringAssert.Contains("YouTube", host.LastRuntimeStatus);
                host.ExplainAndroidApps();
                StringAssert.Contains("Android", host.LastRuntimeStatus);
                Assert.IsFalse(host.Picking);
                host.OpenBrowser("https://vi.wikipedia.org/");
                StringAssert.Contains("Android", host.LastRuntimeStatus);
                Assert.IsFalse(host.HasContent);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void GlobalQuickActionsUseRealBackHistoryAndSurviveRoomSwitch()
        {
            const BindingFlags nonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
            const string setupKey = "mr01-calibrated";
            bool hadSetup = PlayerPrefs.HasKey(setupKey);
            int previousSetup = PlayerPrefs.GetInt(setupKey);
            var coreGo = new GameObject("NavigationTestCore");
            coreGo.SetActive(false); // No real tracking/sensors are needed for this UI test.
            var homeGo = new GameObject("NavigationTestHome");
            RectTransform dock = null;
            var savedCloseFrontOverlay = MrHome.CloseFrontOverlay;
            int overlayCloses = 0;
            MrHome.CloseFrontOverlay = () => { overlayCloses++; return true; };
            try
            {
                PlayerPrefs.SetInt(setupKey, 1);
                var demos = coreGo.AddComponent<DemoManager>();
                var fusion = coreGo.AddComponent<HeadPoseFusion>();
                var services = coreGo.AddComponent<CoreServices>();
                var settings = coreGo.AddComponent<CardboardXR.Hands.SettingsSummoner>();
                var settingsPanel = new GameObject("SettingsPanelFixture", typeof(RectTransform));
                settingsPanel.transform.SetParent(coreGo.transform, false);
                settingsPanel.SetActive(false);
                typeof(CardboardXR.Hands.SettingsSummoner).GetField("m_Panel", nonPublic)
                    .SetValue(settings, (RectTransform)settingsPanel.transform);
                typeof(CoreServices).GetField("m_Settings", nonPublic).SetValue(services, settings);
                typeof(CoreServices).GetField("m_Demos", nonPublic).SetValue(services, demos);
                typeof(CoreServices).GetField("m_Fusion", nonPublic).SetValue(services, fusion);
                typeof(DemoManager).GetField("m_LoadedScene", nonPublic).SetValue(demos, "navigation fixture");
                var home = homeGo.AddComponent<MrHome>();
                typeof(MrHome).GetField("core", nonPublic).SetValue(home, services);
                var visit = typeof(MrHome).GetMethod("VisitNavigation", nonPublic);
                var maintain = typeof(MrHome).GetMethod("MaintainGlobalActions", nonPublic);
                int restoredHome = 0, restoredLearning = 0;
                var visibleField = typeof(MrHome).GetField("systemPageShowing", nonPublic);
                UnityEngine.Events.UnityAction restoreHome = () => { restoredHome++; visibleField.SetValue(home,false); };
                UnityEngine.Events.UnityAction restoreLearning = () => { restoredLearning++; visibleField.SetValue(home,false); };
                visit.Invoke(home, new object[] { "home", restoreHome });
                visit.Invoke(home, new object[] { "learning", restoreLearning });
                // A same-page refresh must not be mistaken for another history entry.
                visit.Invoke(home, new object[] { "learning", restoreLearning });
                visit.Invoke(home, new object[] { "biology", (UnityEngine.Events.UnityAction)(() => {}) });
                maintain.Invoke(home, null);
                Assert.IsNull(typeof(MrHome).GetField("globalActions", nonPublic).GetValue(home),
                    "R4 utility strip must stay hidden before Settings is opened");
                var window = CardboardXR.Demos.WorldUi.Panel("System fixture", homeGo.transform, new Vector2(780,456), 1.35f);
                CardboardXR.Demos.WorldUi.PlaceInFront(window, fusion.transform, 1.35f, 0);
                var page = M3.Group("Trang", window, Vector2.zero, window.sizeDelta);
                typeof(MrHome).GetField("window", nonPublic).SetValue(home, window);
                typeof(MrHome).GetField("page", nonPublic).SetValue(home, page);
                visibleField.SetValue(home,true);
                maintain.Invoke(home, null);
                dock = (RectTransform)typeof(MrHome).GetField("globalActions", nonPublic).GetValue(home);
                Assert.IsNotNull(dock);
                Assert.AreSame(page, dock.parent, "Utility row must be physically inside the System page");
                Assert.IsNull(dock.GetComponent<Canvas>(), "No detached or duplicate canvas");
                Assert.AreSame(window.GetComponent<CardboardXR.Interaction.GazeCanvas>(), dock.GetComponentInParent<CardboardXR.Interaction.GazeCanvas>());
                M3Button back = null, aura = null, cast = null;
                foreach (var button in dock.GetComponentsInChildren<M3Button>(true))
                {
                    if (button.Text.Contains("Trở lại")) back = button;
                    if (button.Text == "AURA") aura = button;
                    if (button.Text == "Trình chiếu") cast = button;
                }
                Assert.IsNotNull(back);
                Assert.IsNotNull(aura);
                Assert.IsNotNull(cast);
                // M3.Button intentionally authors a RuntimeOnly persistent UnityEvent
                // when constructed outside play mode. Enable that same authored
                // callback in this EditMode fixture, not in the product.
                Assert.Greater(back.Button.onClick.GetPersistentEventCount(), 0);
                for (int listener = 0; listener < back.Button.onClick.GetPersistentEventCount(); listener++)
                    back.Button.onClick.SetPersistentListenerState(listener, UnityEngine.Events.UnityEventCallState.EditorAndRuntime);
                Assert.Less(((RectTransform)aura.transform).anchoredPosition.x, ((RectTransform)cast.transform).anchoredPosition.x);
                Canvas.ForceUpdateCanvases();
                var canvas = dock.GetComponentInParent<CardboardXR.Interaction.GazeCanvas>();
                // The existing H09 UI resolver also traverses GazeCanvas.Active
                // and resolves an interactable Selectable/PointerClickHandler.
                foreach (var control in new[] { back, aura, cast })
                {
                    var rect = (RectTransform)control.transform;
                    var ray = new Ray(fusion.transform.position, rect.position - fusion.transform.position);
                    Assert.IsTrue(canvas.Raycast(ray, 1.5f, out var graphic, out _), control.Text + " is raycastable");
                    Assert.AreSame(control, graphic.GetComponentInParent<M3Button>(), control.Text);
                }
                back.Button.onClick.Invoke();
                Assert.AreEqual(1, restoredLearning, "Grouped Back must navigate, not merely close Settings");
                Assert.AreEqual(1, overlayCloses, "Palm overlay must close exactly once without swallowing Back");
                Assert.IsFalse(settings.IsOpen);
                maintain.Invoke(home, null);
                Assert.IsFalse(dock.gameObject.activeSelf);
                visibleField.SetValue(home,true);
                maintain.Invoke(home, null);
                back.Button.onClick.Invoke();
                Assert.AreEqual(1, restoredHome);
                Assert.IsFalse(settings.IsOpen);
                maintain.Invoke(home, null);
                Assert.IsFalse(dock.gameObject.activeSelf, "Closed Settings must hide the same strip.");

                // Core persists: reopening Settings in a loaded lesson must reuse the
                // same action bar with Back available, not recreate a competing dock.
                typeof(DemoManager).GetField("m_Current", nonPublic).SetValue(demos, new DemoCatalog.Entry { Id = "chemistry" });
                visibleField.SetValue(home,true);
                maintain.Invoke(home, null);
                Assert.AreSame(dock, typeof(MrHome).GetField("globalActions", nonPublic).GetValue(home));
                Assert.IsTrue(back.Interactable);
                Assert.IsTrue(cast.gameObject.activeInHierarchy);
            }
            finally
            {
                MrHome.CloseFrontOverlay = savedCloseFrontOverlay;
                if (dock) Object.DestroyImmediate(dock.gameObject);
                Object.DestroyImmediate(homeGo);
                Object.DestroyImmediate(coreGo);
                if (hadSetup) PlayerPrefs.SetInt(setupKey, previousSetup);
                else PlayerPrefs.DeleteKey(setupKey);
            }
        }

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
                Assert.IsFalse(cleanedPrev, "A failed candidate cannot dismiss the active room");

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
                Assert.IsTrue(cleanedPrev, "Only a verified destination commits the change");
                Assert.IsTrue(geoValid.activeSelf);
                Assert.AreEqual(Mr01RoomType.Geography, coord.CurrentRoom);
                Assert.AreEqual(Mr01ScreenId.K03, coord.CurrentScreen);
                Assert.IsFalse(binder.OpenAuraRoom("math"), "An empty room cannot replace the verified Geography room");
                Assert.IsTrue(geoValid.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(hostGo);
                Object.DestroyImmediate(mathEmpty);
                Object.DestroyImmediate(geoValid);
            }
        }

        [Test]
        public void GalleryNormalizationKeepsAVisibleModelAtNearDistance()
        {
            var root = new GameObject("Subject model");
            try
            {
                var near = GameObject.CreatePrimitive(PrimitiveType.Cube);
                near.name = "LOD0";
                near.transform.SetParent(root.transform, false);
                var far = GameObject.CreatePrimitive(PrimitiveType.Cube);
                far.name = "LOD1";
                far.transform.SetParent(root.transform, false);
                var group = root.AddComponent<LODGroup>();
                group.SetLODs(new[] { new LOD(.4f, new Renderer[] { near.GetComponent<Renderer>() }),
                    new LOD(.05f, new Renderer[] { far.GetComponent<Renderer>() }) });
                var normalize = typeof(MrHome).GetMethod("NormalizeGalleryModel",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(normalize);
                normalize.Invoke(null, new object[] { root.transform, .30f, Vector3.forward, Quaternion.identity });
                Assert.IsTrue(far.activeInHierarchy);
                Assert.IsTrue(!group.enabled || group.GetLODs()[0].renderers[0].gameObject.activeInHierarchy,
                    "An active LOD controller must not select a disabled near branch");
            }
            finally
            {
                Object.DestroyImmediate(root);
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
                int mrHomeLearningFired = 0;
                M3Button gateLearning = null;
                foreach (var btn in panel.GetComponentsInChildren<M3Button>(true))
                    if (btn.name == "Gate_Learning") { gateLearning = btn; break; }
                Assert.IsNotNull(gateLearning);
                gateLearning.Button.onClick.AddListener(() =>
                {
                    mrHomeLearningFired++;
                    // The actual MrHome action publishes the route. Preserve mode must
                    // not install a competing enum-only listener over this owner.
                    coord.NavigateTo(Mr01ScreenId.H04, Mr01RoomType.Lobby);
                });

                // Preserve mode must NOT wipe MrHome's existing listener!
                binder.ConfigureRuntime(coord, homeHub: adapter, dock: adapter, preserveExistingListeners: true);
                gateLearning.Button.onClick.Invoke();
                Assert.AreEqual(1, mrHomeLearningFired, "Preserve mode must keep exactly one MrHome-owned Gate_Learning action");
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
        public void CurrentScreenTracksTheActiveBiologyAndChemistryPresentation()
        {
            const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
            var root = new GameObject("MR-01 lesson state test");
            var projection = typeof(Mr01LiveShellHost).GetMethod("LessonScreen", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(projection);

            try
            {
                var coordinator = root.AddComponent<Mr01WorkspaceCoordinator>();
                var biology = root.AddComponent<BiologyLesson>();
                var chemistry = root.AddComponent<ChemistryLab>();
                var organ = typeof(BiologyLesson).GetField("organ", members);
                var separated = typeof(BiologyLesson).GetField("separated", members);
                var freeLab = new GameObject("Chemistry free lab").transform;
                freeLab.SetParent(root.transform);
                typeof(ChemistryLab).GetField("freeLab", members).SetValue(chemistry, freeLab);
                var freePanel = typeof(ChemistryLab).GetField("freePanel", members);

                void CheckView(string roomId, LessonView view, Mr01ScreenId expectedScreen, Mr01RoomType expectedRoom)
                {
                    var (screen, room) = ((Mr01ScreenId, Mr01RoomType))projection.Invoke(null,
                        new object[] { roomId, view });
                    coordinator.NavigateTo(screen, room);
                    Assert.AreEqual(expectedScreen, coordinator.CurrentScreen, view.ToString());
                    Assert.AreEqual(expectedRoom, coordinator.CurrentRoom, view.ToString());
                }

                void Check(string roomId, Demo lesson, Mr01ScreenId expectedScreen, Mr01RoomType expectedRoom)
                    => CheckView(roomId, lesson != null ? lesson.CurrentLessonView : LessonView.None, expectedScreen, expectedRoom);

                var organScreens = new[] { Mr01ScreenId.S01, Mr01ScreenId.S02, Mr01ScreenId.S04,
                    Mr01ScreenId.S05, Mr01ScreenId.S05, Mr01ScreenId.S05 };
                for (int i = 0; i < organScreens.Length; i++)
                {
                    organ.SetValue(biology, i);
                    Check("biology", biology, organScreens[i], Mr01RoomType.Biology);
                    Assert.AreEqual(4 + i, biology.AuraTopic);
                }
                organ.SetValue(biology, 1);
                separated.SetValue(biology, true);
                Check("biology", biology, Mr01ScreenId.S03, Mr01RoomType.Biology);
                Assert.AreEqual(5, biology.AuraTopic);
                separated.SetValue(biology, false);
                Check("biology", biology, Mr01ScreenId.S02, Mr01RoomType.Biology);
                foreach (var (view, screen) in new[]
                {
                    (LessonView.LabOverview, Mr01ScreenId.C01), (LessonView.LabTools, Mr01ScreenId.C02),
                    (LessonView.LabChemicals, Mr01ScreenId.C03), (LessonView.LabExperiment, Mr01ScreenId.C04)
                })
                {
                    freePanel.SetValue(chemistry, view);
                    Check("chemistry", chemistry, screen, Mr01RoomType.Chemistry);
                    Assert.AreEqual(-1, chemistry.AuraTopic, "Free lab has no fixed experiment topic");
                }
                freeLab.gameObject.SetActive(false);
                // Unity stores the guided view separately from the free lab.
                var stage = typeof(ChemistryLab).GetField("stage", members);
                stage.SetValue(chemistry, System.Enum.Parse(stage.FieldType, "Micro"));
                Check("chemistry", chemistry, Mr01ScreenId.C05, Mr01RoomType.Chemistry);
                Assert.AreEqual(10, chemistry.AuraTopic);
                Check("physics", null, Mr01ScreenId.V01, Mr01RoomType.Physics);
                CheckView(null, LessonView.MathAxes, Mr01ScreenId.T01, Mr01RoomType.Mathematics);
                CheckView(null, LessonView.MathCubeSection, Mr01ScreenId.T05, Mr01RoomType.Mathematics);
                CheckView(null, LessonView.Geography, Mr01ScreenId.K03, Mr01RoomType.Geography);
                CheckView(null, LessonView.MathOffline, Mr01ScreenId.A08, Mr01RoomType.Mathematics);
                CheckView(null, LessonView.GeographyOffline, Mr01ScreenId.A08, Mr01RoomType.Geography);
                CheckView(null, LessonView.PhysicsOffline, Mr01ScreenId.A08, Mr01RoomType.Physics);
                Check(null, null, Mr01ScreenId.H03, Mr01RoomType.Lobby);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void AuraLessonCardMountsTheSharedGesture26Corners()
        {
            var host = new GameObject("AURA lesson host");
            var priorMount = MrHome.OnWindowMounted;
            int mounts = 0;
            try
            {
                MrHome.OnWindowMounted = (panel, core, pinned) =>
                {
                    mounts++;
                    Mr01WindowResizeCorners.Attach(panel, core, pinned);
                };
                var window = AuraCards.ShowChemistry(host.transform, 0, () => { });
                Assert.AreEqual(1, mounts);
                var corners = window.GetComponent<Mr01WindowResizeCorners>();
                Assert.IsNotNull(corners);
                Assert.AreEqual(corners.HandleBL.ParentWindowId, corners.HandleBR.ParentWindowId);
                Assert.AreNotEqual(corners.CornerBLId, corners.CornerBRId);
                Assert.IsTrue(corners.HandleBL.IsEligibleForTwoHandResize && corners.HandleBR.IsEligibleForTwoHandResize);
                var intent = new AuraHands.Intent
                {
                    seq = 1, session = "aura-window", hand = AuraHands.Side.Both,
                    kind = AuraHands.Gesture.Resize, mode = AuraHands.Mode.Window, phase = AuraHands.Phase.Begin,
                    targetId = corners.CornerBLId, secondTargetId = corners.CornerBRId, value = 1.2f
                };
                Assert.IsTrue(corners.HandleResizeIntent(intent));
                Assert.AreEqual(1.2f, corners.CurrentScaleMultiplier, 1e-3f);
                corners.SetPinned(true);
                Assert.IsFalse(corners.IsResizing);
                Assert.IsFalse(corners.HandleBL.IsEligibleForTwoHandResize);
            }
            finally
            {
                MrHome.OnWindowMounted = priorMount;
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void WindowResizeCornersHandleTwoHandGesture26IntentReplayClampPinAndCancel()
        {
            var hostGo = new GameObject("TestCoordHost");
            var go = new GameObject("TestWindow", typeof(RectTransform));
            try
            {
                var coord = hostGo.AddComponent<Mr01WorkspaceCoordinator>();
                var rt = go.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(600, 360);
                rt.localScale = Vector3.one * 0.002f;

                var corners = Mr01WindowResizeCorners.Attach(rt, null, pinned: false);
                coord.RegisterResizeCorners(corners);

                // Verify distinct BL & BR corner handles with shared ParentWindowId and Ability.Corner
                Assert.IsNotNull(corners.HandleBL);
                Assert.IsNotNull(corners.HandleBR);
                Assert.AreEqual(corners.ParentWindowId, corners.HandleBL.ParentWindowId);
                Assert.AreEqual(corners.ParentWindowId, corners.HandleBR.ParentWindowId);
                Assert.AreNotEqual(corners.HandleBL.CornerId, corners.HandleBR.CornerId);
                Assert.AreEqual(AuraHands.Ability.Corner, corners.HandleBL.HandAbility);
                Assert.AreEqual(AuraHands.Ability.Corner, corners.HandleBR.HandAbility);
                Assert.IsTrue(corners.HandleBL.IsEligibleForTwoHandResize);
                Assert.IsTrue(corners.HandleBR.IsEligibleForTwoHandResize);

                // Negative controls: single/same corner or wrong Mode must be rejected
                Assert.IsFalse(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 1, hand = AuraHands.Side.Both, session = "s1", kind = AuraHands.Gesture.Resize, mode = AuraHands.Mode.Normal,
                    phase = AuraHands.Phase.Begin, targetId = corners.CornerBLId, secondTargetId = corners.CornerBRId, value = 1.3f
                }), "Wrong Mode (Normal instead of Window) must not resize");
                Assert.IsFalse(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 2, hand = AuraHands.Side.Both, session = "s1", kind = AuraHands.Gesture.Resize, mode = AuraHands.Mode.Window,
                    phase = AuraHands.Phase.Begin, targetId = corners.CornerBLId, secondTargetId = corners.CornerBLId, value = 1.3f
                }), "Duplicate corner ID (single corner) must not trigger two-hand resize");

                // Real two-hand Gesture 26 sequence: BL+BR Begin -> Update (1.4x) -> Clamp (3.0x -> 1.80x) -> End
                Assert.IsTrue(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 3, hand = AuraHands.Side.Both, session = "s26", kind = AuraHands.Gesture.Resize, mode = AuraHands.Mode.Window,
                    phase = AuraHands.Phase.Begin, targetId = corners.CornerBLId, secondTargetId = corners.CornerBRId, value = 1.0f
                }));
                Assert.IsTrue(corners.IsResizing);
                foreach (var phase in new[] { AuraHands.Phase.Begin, AuraHands.Phase.End, AuraHands.Phase.Cancel })
                    Assert.IsFalse(coord.DispatchHandIntent(new AuraHands.Intent
                    {
                        seq = 99, hand = AuraHands.Side.Both, session = "obsolete", kind = AuraHands.Gesture.Resize,
                        mode = AuraHands.Mode.Window, phase = phase, targetId = corners.CornerBLId,
                        secondTargetId = corners.CornerBRId, value = 1.7f
                    }));
                Assert.IsTrue(corners.IsResizing);

                Assert.IsTrue(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 4, hand = AuraHands.Side.Both, session = "s26", kind = AuraHands.Gesture.Resize, mode = AuraHands.Mode.Window,
                    phase = AuraHands.Phase.Update, targetId = corners.CornerBLId, secondTargetId = corners.CornerBRId, value = 1.40f
                }));
                Assert.AreEqual(1.40f, corners.CurrentScaleMultiplier, 1e-3f);

                // Shared Business 10 PR #23 upper clamp: 1.80x
                Assert.IsTrue(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 5, hand = AuraHands.Side.Both, session = "s26", kind = AuraHands.Gesture.Resize, mode = AuraHands.Mode.Window,
                    phase = AuraHands.Phase.Update, targetId = corners.CornerBLId, secondTargetId = corners.CornerBRId, value = 3.0f
                }));
                Assert.AreEqual(1.80f, corners.CurrentScaleMultiplier, 1e-3f);

                // Release (Phase.End) finishes resize session cleanly
                Assert.IsTrue(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 6, hand = AuraHands.Side.Both, session = "s26", kind = AuraHands.Gesture.Resize, mode = AuraHands.Mode.Window,
                    phase = AuraHands.Phase.End, targetId = corners.CornerBLId, secondTargetId = corners.CornerBRId, value = 1.80f
                }));
                Assert.IsFalse(corners.IsResizing);

                // Second session: shrink clamp (0.55x) + tracking loss (Phase.Cancel) stops safely without jump
                Assert.IsTrue(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 7, hand = AuraHands.Side.Both, session = "s27", kind = AuraHands.Gesture.Resize, mode = AuraHands.Mode.Window,
                    phase = AuraHands.Phase.Begin, targetId = corners.CornerBRId, secondTargetId = corners.CornerBLId, value = 1.0f
                }));
                Assert.IsTrue(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 8, hand = AuraHands.Side.Both, session = "s27", kind = AuraHands.Gesture.Resize, mode = AuraHands.Mode.Window,
                    phase = AuraHands.Phase.Update, targetId = corners.CornerBRId, secondTargetId = corners.CornerBLId, value = 0.1f
                }));
                Assert.AreEqual(0.55f, corners.CurrentScaleMultiplier, 1e-3f);
                Assert.IsTrue(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 9, hand = AuraHands.Side.Both, session = "s27", kind = AuraHands.Gesture.Resize, mode = AuraHands.Mode.Window,
                    phase = AuraHands.Phase.Cancel, targetId = corners.CornerBRId, secondTargetId = corners.CornerBLId, value = 0f
                }));
                Assert.IsFalse(corners.IsResizing);
                Assert.AreEqual(0.55f, corners.CurrentScaleMultiplier, 1e-3f, "Cancel must preserve last valid scale cleanly");

                // Pinned window hides corners, marks ineligible, and rejects Gesture 26 intents
                corners.SetPinned(true);
                Assert.IsFalse(corners.CornerBL.activeSelf);
                Assert.IsFalse(corners.CornerBR.activeSelf);
                Assert.IsFalse(corners.HandleBL.IsEligibleForTwoHandResize);
                Assert.IsFalse(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 10, hand = AuraHands.Side.Both, session = "s28", kind = AuraHands.Gesture.Resize, mode = AuraHands.Mode.Window,
                    phase = AuraHands.Phase.Begin, targetId = corners.CornerBLId, secondTargetId = corners.CornerBRId, value = 1.2f
                }), "Pinned window must reject two-hand Resize");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(hostGo);
            }
        }

        [Test]
        public void ScreenCatalogHas63IdsWith62ActiveAndOnlyU04Disabled()
        {
            Assert.AreEqual(63, Mr01ScreenCatalog.TotalCount, "MR-01 catalog must define all 63 IDs (H01..U05)");
            Assert.AreEqual(62, Mr01ScreenCatalog.ActiveCount, "Exactly 62 MR-01 screens must be active");
            Assert.AreEqual(1, Mr01ScreenCatalog.DisabledCount, "Exactly 1 MR-01 screen (U04) must be disabled");

            foreach (var spec in Mr01ScreenCatalog.AllSpecs)
            {
                if (spec.Id == Mr01ScreenId.U04)
                {
                    Assert.IsTrue(spec.Disabled, "U04 must be disabled");
                    Assert.IsTrue(string.IsNullOrEmpty(spec.PrefabPath), "Disabled U04 must not bind a prefab");
                }
                else
                {
                    Assert.IsFalse(spec.Disabled, $"Active screen {spec.Id} must not be disabled");
                    Assert.IsFalse(string.IsNullOrEmpty(spec.PrefabPath), $"Active screen {spec.Id} must have a prefab path");
                }
            }

            Assert.IsTrue(Mr01ScreenCatalog.TryGet(Mr01ScreenId.K01, out var k01) && !k01.Disabled);
            Assert.IsTrue(Mr01ScreenCatalog.TryGet(Mr01ScreenId.K02, out var k02) && !k02.Disabled);
            Assert.IsTrue(Mr01ScreenCatalog.TryGet(Mr01ScreenId.U05, out var u05) && u05.PrefabPath.EndsWith("MR01_Apps_MediaHub_Proposal.prefab"));
        }

        [Test]
        public void RecentLessonLabelFormatsAllSubjectsAndBiologyOrgansAccurately()
        {
            Assert.AreEqual("Cơ thể người", MrHome.FormatRecentLessonLabel("biology", 0));
            Assert.AreEqual("Trái tim", MrHome.FormatRecentLessonLabel("biology", 1));
            Assert.AreEqual("Phổi người", MrHome.FormatRecentLessonLabel("biology", 2));
            Assert.AreEqual("Vật lý", MrHome.FormatRecentLessonLabel("physics", 0));
            Assert.AreEqual("Hóa học", MrHome.FormatRecentLessonLabel("chemistry", 0));
            Assert.AreEqual("Hệ trục Oxyz", MrHome.FormatRecentLessonLabel("math", 1));
            Assert.AreEqual("Hệ Mặt Trời", MrHome.FormatRecentLessonLabel("geography", 0));
            Assert.AreEqual("Địa cầu phân lớp", MrHome.FormatRecentLessonLabel("geography", 1));
            Assert.AreEqual("Tiếng Anh (K01)", MrHome.FormatRecentLessonLabel("english", 0));
            Assert.AreEqual("Lịch sử (K02)", MrHome.FormatRecentLessonLabel("history", 1));
            Assert.AreEqual("Không gian sáng tạo", MrHome.FormatRecentLessonLabel("sandbox", 0));
            Assert.AreEqual("", MrHome.FormatRecentLessonLabel("", 0));
        }

        [Test]
        public void ExtendedSubjectsAndSystemPrefabsHaveK01K02K03ControlsAndU04DisabledCopy()
        {
            Mr01PrefabCatalog.InvalidateCache();
            var extPrefab = Mr01PrefabCatalog.Get("MR01_ExtendedSubjectsPanel");
            var sysPrefab = Mr01PrefabCatalog.Get("MR01_System_SettingsAndLibraryPanel");
            Assert.IsNotNull(extPrefab, "MR01_ExtendedSubjectsPanel must exist in catalog");
            Assert.IsNotNull(sysPrefab, "MR01_System_SettingsAndLibraryPanel must exist in catalog");

            var extObj = Object.Instantiate(extPrefab);
            var sysObj = Object.Instantiate(sysPrefab);
            try
            {
                bool hasK01 = false, hasK02 = false, hasK03 = false, hasAudio = false, hasTimeline = false;
                foreach (var btn in extObj.GetComponentsInChildren<M3Button>(true))
                {
                    if (btn.name == "Tiếng Anh (K01)") hasK01 = true;
                    if (btn.name == "Lịch sử (K02)") hasK02 = true;
                    if (btn.name == "Thiên văn (K03)") hasK03 = true;
                    if (btn.name == "BtnExtToggleAudio") hasAudio = true;
                    if (btn.name == "BtnExtTimeline") hasTimeline = true;
                }
                Assert.IsTrue(hasK01 && hasK02 && hasK03 && hasAudio && hasTimeline,
                    "MR01_ExtendedSubjectsPanel must expose K01, K02, K03, audio and timeline controls");

                bool mentionsU04Disabled = false;
                foreach (var txt in sysObj.GetComponentsInChildren<TMPro.TMP_Text>(true))
                {
                    if (txt.text.Contains("U04") && txt.text.Contains("vô hiệu hóa"))
                        mentionsU04Disabled = true;
                }
                Assert.IsTrue(mentionsU04Disabled, "System panel copy must state U04 recording is disabled");
            }
            finally
            {
                Object.DestroyImmediate(extObj);
                Object.DestroyImmediate(sysObj);
            }
        }

        [Test]
        public void WindowResizeCornersRejectCrossWindowCornerPairAndRecoverAfterCancel()
        {
            var hostGo = new GameObject("TestCrossWinHost");
            var winA = new GameObject("WindowA", typeof(RectTransform));
            var winB = new GameObject("WindowB", typeof(RectTransform));
            try
            {
                var coord = hostGo.AddComponent<Mr01WorkspaceCoordinator>();
                var rtA = winA.GetComponent<RectTransform>();
                var rtB = winB.GetComponent<RectTransform>();
                rtA.sizeDelta = rtB.sizeDelta = new Vector2(600, 360);
                rtA.localScale = rtB.localScale = Vector3.one * 0.002f;

                var cornersA = Mr01WindowResizeCorners.Attach(rtA, null, pinned: false);
                var cornersB = Mr01WindowResizeCorners.Attach(rtB, null, pinned: false);
                coord.RegisterResizeCorners(cornersA);
                coord.RegisterResizeCorners(cornersB);

                // Cross-window corner pair (WindowA BL + WindowB BR) must be strictly rejected
                Assert.IsFalse(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 1, hand = AuraHands.Side.Both, session = "cross", kind = AuraHands.Gesture.Resize,
                    mode = AuraHands.Mode.Window, phase = AuraHands.Phase.Begin,
                    targetId = cornersA.CornerBLId, secondTargetId = cornersB.CornerBRId, value = 1.4f
                }), "Cross-window corner pair must never trigger resize");
                Assert.IsFalse(cornersA.IsResizing);
                Assert.IsFalse(cornersB.IsResizing);

                // Same-window pair recovers cleanly after tracking loss (Phase.Cancel)
                Assert.IsTrue(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 2, hand = AuraHands.Side.Both, session = "loss1", kind = AuraHands.Gesture.Resize,
                    mode = AuraHands.Mode.Window, phase = AuraHands.Phase.Begin,
                    targetId = cornersA.CornerBLId, secondTargetId = cornersA.CornerBRId, value = 1.0f
                }));
                Assert.IsTrue(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 3, hand = AuraHands.Side.Both, session = "loss1", kind = AuraHands.Gesture.Resize,
                    mode = AuraHands.Mode.Window, phase = AuraHands.Phase.Cancel,
                    targetId = cornersA.CornerBLId, secondTargetId = cornersA.CornerBRId, value = 0f
                }));
                Assert.IsFalse(cornersA.IsResizing);
                Assert.IsTrue(coord.DispatchHandIntent(new AuraHands.Intent
                {
                    seq = 4, hand = AuraHands.Side.Both, session = "recover2", kind = AuraHands.Gesture.Resize,
                    mode = AuraHands.Mode.Window, phase = AuraHands.Phase.Begin,
                    targetId = cornersA.CornerBLId, secondTargetId = cornersA.CornerBRId, value = 1.25f
                }));
                Assert.AreEqual(1.25f, cornersA.CurrentScaleMultiplier, 1e-3f);
            }
            finally
            {
                Object.DestroyImmediate(winA);
                Object.DestroyImmediate(winB);
                Object.DestroyImmediate(hostGo);
            }
        }

        [Test]
        public void FloatingWindowManipulatorClampsRelativeToWorldSpaceScaleAndGuardsNaN()
        {
            var go = new GameObject("TestFloatingWindow");
            try
            {
                go.transform.localScale = Vector3.one * 0.002f;
                var manip = go.AddComponent<Mr01FloatingWindowManipulator>();

                // Reject NaN value
                Assert.IsFalse(manip.HandleIntent(new AuraHands.Intent
                {
                    session = "m1", kind = AuraHands.Gesture.Enlarge, phase = AuraHands.Phase.Begin,
                    targetId = manip.TargetId, value = float.NaN
                }));

                // Begin enlarge: must stay relative to 0.002f, never jump to 0.55 absolute!
                Assert.IsTrue(manip.HandleIntent(new AuraHands.Intent
                {
                    session = "m1", kind = AuraHands.Gesture.Enlarge, phase = AuraHands.Phase.Begin,
                    targetId = manip.TargetId, value = 0.25f
                }));
                Assert.Less(go.transform.localScale.x, 0.004f, "World-space window scale must remain relative to authored 0.002f");

                // Repeated enlarges clamp cleanly at 1.80x authored scale (0.0036f)
                for (int i = 0; i < 6; i++)
                    Assert.IsTrue(manip.HandleIntent(new AuraHands.Intent
                    {
                        session = "m1", kind = AuraHands.Gesture.Enlarge, phase = AuraHands.Phase.Update,
                        targetId = manip.TargetId, value = 0.35f
                    }));
                Assert.AreEqual(0.002f * 1.80f, go.transform.localScale.x, 1e-5f);

                // Obsolete session End must be rejected; active session End releases capture
                Assert.IsFalse(manip.HandleIntent(new AuraHands.Intent
                {
                    session = "obsolete", kind = AuraHands.Gesture.Enlarge, phase = AuraHands.Phase.End,
                    targetId = manip.TargetId, value = 0f
                }));
                Assert.IsTrue(manip.IsCaptured);
                Assert.IsTrue(manip.HandleIntent(new AuraHands.Intent
                {
                    session = "m1", kind = AuraHands.Gesture.Enlarge, phase = AuraHands.Phase.End,
                    targetId = manip.TargetId, value = 0f
                }));
                Assert.IsFalse(manip.IsCaptured);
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

        [Test]
        public void LessonScreen_CoversBiologyChemistryFiveRoomsAndLobby()
        {
            Assert.AreEqual((Mr01ScreenId.S01, Mr01RoomType.Biology), Mr01LiveShellHost.LessonScreen("biology", LessonView.None));
            Assert.AreEqual((Mr01ScreenId.S02, Mr01RoomType.Biology), Mr01LiveShellHost.LessonScreen("biology", LessonView.Heart));
            Assert.AreEqual((Mr01ScreenId.S03, Mr01RoomType.Biology), Mr01LiveShellHost.LessonScreen("biology", LessonView.HeartSeparated));
            Assert.AreEqual((Mr01ScreenId.S04, Mr01RoomType.Biology), Mr01LiveShellHost.LessonScreen("biology", LessonView.Lungs));
            Assert.AreEqual((Mr01ScreenId.S05, Mr01RoomType.Biology), Mr01LiveShellHost.LessonScreen("biology", LessonView.Anatomy));

            Assert.AreEqual((Mr01ScreenId.C01, Mr01RoomType.Chemistry), Mr01LiveShellHost.LessonScreen("chemistry", LessonView.LabOverview));
            Assert.AreEqual((Mr01ScreenId.C02, Mr01RoomType.Chemistry), Mr01LiveShellHost.LessonScreen("chemistry", LessonView.LabTools));
            Assert.AreEqual((Mr01ScreenId.C03, Mr01RoomType.Chemistry), Mr01LiveShellHost.LessonScreen("chemistry", LessonView.LabChemicals));
            Assert.AreEqual((Mr01ScreenId.C04, Mr01RoomType.Chemistry), Mr01LiveShellHost.LessonScreen("chemistry", LessonView.LabExperiment));
            Assert.AreEqual((Mr01ScreenId.C05, Mr01RoomType.Chemistry), Mr01LiveShellHost.LessonScreen("chemistry", LessonView.LabMicroscope));

            Assert.AreEqual((Mr01ScreenId.V01, Mr01RoomType.Physics), Mr01LiveShellHost.LessonScreen("physics", LessonView.None));
            Assert.AreEqual((Mr01ScreenId.K02, Mr01RoomType.Lobby), Mr01LiveShellHost.LessonScreen("history", LessonView.None));
            // U01 is the apps/entertainment hub; U05 is the dedicated multitasking screen.
            Assert.AreEqual((Mr01ScreenId.U01, Mr01RoomType.Lobby), Mr01LiveShellHost.LessonScreen("entertainment", LessonView.None));
            Assert.AreEqual((Mr01ScreenId.U01, Mr01RoomType.Lobby), Mr01LiveShellHost.LessonScreen("paint", LessonView.None));
            Assert.AreEqual((Mr01ScreenId.U02, Mr01RoomType.Lobby), Mr01LiveShellHost.LessonScreen("video", LessonView.None));
            Assert.AreEqual((Mr01ScreenId.T01, Mr01RoomType.Mathematics), Mr01LiveShellHost.LessonScreen(null, LessonView.MathAxes));
            Assert.AreEqual((Mr01ScreenId.K03, Mr01RoomType.Geography), Mr01LiveShellHost.LessonScreen(null, LessonView.Geography));
            Assert.AreEqual((Mr01ScreenId.H03, Mr01RoomType.Lobby), Mr01LiveShellHost.LessonScreen(null, LessonView.None));
        }

        [Test]
        public void Catalog_All63Ids_62Active_U04Disabled_BehavioralNavigation()
        {
            Assert.AreEqual(63, Mr01ScreenCatalog.TotalCount);
            Assert.AreEqual(62, Mr01ScreenCatalog.ActiveCount);
            Assert.AreEqual(1, Mr01ScreenCatalog.DisabledCount);

            var go = new GameObject("TestAll63Navigation");
            try
            {
                var coord = go.AddComponent<Mr01WorkspaceCoordinator>();
                int activeNavigated = 0;
                int disabledBlocked = 0;
                foreach (var spec in Mr01ScreenCatalog.AllSpecs)
                {
                    if (spec.Disabled)
                    {
                        var before = coord.CurrentScreen;
                        coord.NavigateTo(spec.Id, spec.Room);
                        Assert.AreEqual(before, coord.CurrentScreen);
                        disabledBlocked++;
                    }
                    else
                    {
                        coord.NavigateTo(spec.Id, spec.Room);
                        Assert.AreEqual(spec.Id, coord.CurrentScreen);
                        Assert.AreEqual(spec.Room, coord.CurrentRoom);
                        Assert.IsFalse(string.IsNullOrEmpty(spec.PrefabPath));
                        activeNavigated++;
                    }
                }
                Assert.AreEqual(62, activeNavigated);
                Assert.AreEqual(1, disabledBlocked);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void DynamicSafeArea_HonorMagic6Pro_ShineconG15_CenterAndFourEdges_NoOverflow()
        {
            var g15 = Mr01DynamicSafeArea.CreateShineconG15Magic6ProDefault();
            Assert.IsTrue(g15.model.Contains("SC-G15") && g15.model.Contains("HONOR Magic6 Pro"));
            var osSafe = new Rect(112f, 0f, 2688f, 1280f);
            var fullCoverage = Mr01DynamicSafeArea.ComputeUsableBinocularSafeRect(g15, osSafe, 2800f, 1280f, 1.0f);
            var monoCropped = Mr01DynamicSafeArea.ComputeUsableBinocularSafeRect(g15, osSafe, 2800f, 1280f, 0.7698f);
            Assert.GreaterOrEqual(fullCoverage.xMin, 0.04f);
            Assert.LessOrEqual(fullCoverage.xMax, 0.96f);
            // V25.3 removes duplicate barrel-distortion warpInset (k1/k2), expanding vertical usable safe area to >= 0.045..0.955
            Assert.GreaterOrEqual(fullCoverage.yMin, 0.045f);
            Assert.LessOrEqual(fullCoverage.yMax, 0.955f);
            Assert.Greater(fullCoverage.width, 0.65f);
            Assert.Greater(fullCoverage.height, 0.60f);
            Assert.Greater(monoCropped.yMin, fullCoverage.yMin);
            Assert.Less(monoCropped.yMax, fullCoverage.yMax);
        }

        [Test]
        public void LiveShellHost_CoreRebind_AdvancesEpochAndClearsPendingPalmDestination()
        {
            var go = new GameObject("LiveShellHostEpochTest");
            try
            {
                var host = go.AddComponent<Mr01LiveShellHost>();
                int epoch0 = host.CoreBindEpoch;
                host.BindToCore(null);
                int epoch1 = host.CoreBindEpoch;
                Assert.Greater(epoch1, epoch0);
                Assert.IsFalse(host.HasPendingPalmDestination);

                var palmField = typeof(Mr01LiveShellHost).GetField("m_PalmDestination", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var palmEpochField = typeof(Mr01LiveShellHost).GetField("m_PendingPalmEpoch", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.IsNotNull(palmField);
                Assert.IsNotNull(palmEpochField);

                palmField.SetValue(host, new System.Action<MrHome>(_ => { }));
                palmEpochField.SetValue(host, epoch1);
                Assert.IsTrue(host.HasPendingPalmDestination);

                // Rebind Core A -> B must advance epoch and clear stale pending palm action
                host.BindToCore(null);
                Assert.Greater(host.CoreBindEpoch, epoch1);
                Assert.IsFalse(host.HasPendingPalmDestination);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
