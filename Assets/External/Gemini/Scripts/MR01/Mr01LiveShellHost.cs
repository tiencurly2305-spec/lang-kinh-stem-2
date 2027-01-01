using System;
using System.Runtime.CompilerServices;
using AuraHands;
using CardboardXR.Demos;
using CardboardXR.Interaction;
using CardboardXR.Stereo;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

[assembly: InternalsVisibleTo("CardboardXR.Stereo.Tests")]
[assembly: InternalsVisibleTo("CardboardXR.Hands.PlayMode.Tests")]

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// V25.1 single-shell runtime lifecycle host (QA #7 / #6 / #4 / #3):
    /// Plugs cleanly into MrHome without creating a second shell, mounts authored MR-01 Apps
    /// (MR01_Apps_MediaHub_Proposal) and CAST (MR01_Cast_ClassroomWifiQrPanel) panels with
    /// real controllers, preserves MrHome delegates, attaches Gesture 26 resize corners alongside
    /// Business 10's single MrWindowDrag, and keeps Mr01RuntimeBinder & Coordinator synchronized.
    /// Zero edits to Core.unity or API 0.2.
    /// </summary>
    public sealed class Mr01LiveShellHost : MonoBehaviour
    {
        public static Mr01LiveShellHost Instance { get; private set; }
        public Mr01WorkspaceCoordinator Coordinator { get; private set; }
        public Mr01RuntimeBinder Binder { get; private set; }
        public string ActiveAuraContextScope => Coordinator != null ? $"{Coordinator.CurrentRoom}/{Coordinator.CurrentScreen}" : "Lobby/H03";

        CoreServices m_Core;
        MrHome m_Home;
        Demo m_ActiveLesson;
        int m_CoreBindEpoch;
        int m_PendingPalmEpoch;

        public int CoreBindEpoch => m_CoreBindEpoch;
        public bool HasPendingPalmDestination => m_PalmDestination != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoMount()
        {
            if (Instance != null) return;
            var core = CoreServices.Instance ?? UnityEngine.Object.FindAnyObjectByType<CoreServices>();
            if (core == null) return;

            var go = new GameObject("MR01_LiveShellHost");
            UnityEngine.Object.DontDestroyOnLoad(go);
            var host = go.AddComponent<Mr01LiveShellHost>();
            host.BindToCore(core);
        }

        void DetachCore()
        {
            m_CoreBindEpoch++;
            m_PalmDestination = null;
            m_PendingPalmEpoch = 0;
            if (m_ActiveLesson != null)
            {
                m_ActiveLesson.LessonContextChanged -= SyncLessonScreen;
                m_ActiveLesson = null;
            }
            if (m_Core != null)
            {
                if (m_Core.Demos != null)
                {
                    m_Core.Demos.Loaded -= OnDemoLoaded;
                    m_Core.Demos.Loaded -= CompletePalmNavigation;
                    m_Core.Demos.SwitchFailed -= HandleDemoSwitchFailed;
                }
                if (m_Core.HandsI10 != null)
                    m_Core.HandsI10.BindPalmMenu(null);
            }
            m_Core = null;
        }

        public void BindToCore(CoreServices core)
        {
            DetachCore();
            Instance = this;
            m_Core = core;
            Coordinator = GetComponent<Mr01WorkspaceCoordinator>() ?? gameObject.AddComponent<Mr01WorkspaceCoordinator>();
            Binder = GetComponent<Mr01RuntimeBinder>() ?? gameObject.AddComponent<Mr01RuntimeBinder>();

            // Register single-shell hooks BEFORE MrHome mounts its first panel (zero second shell).
            MrHome.TryLoadCatalogPrefab = Mr01PrefabCatalog.Get;
            MrHome.CloseFrontOverlay=CloseFront;
            MrHome.OnRoomOverlayClosed=SyncLessonScreen;
            MrHome.RetryTracking=TryRecover6DofTracking;
            MrHome.OnHomeHubMounted = HandleHomeHubMounted;
            MrHome.OnWindowMounted = HandleWindowMounted;
            var stem=GetComponent<Mr01StemSimulationController>() ?? gameObject.AddComponent<Mr01StemSimulationController>();
            MrHome.ReadBiologyQuiz=i=>{
                var q=Mr01BiologyLabController.ReadQuestion(i);
                return (q.QuestionVi,(string[])q.ChoicesVi.Clone(),q.CorrectIndex,q.ExplanationVi);
            };
            MrHome.SetGraph=value=>{
                stem.SetParabolaParameters(value.x,value.y,value.z);
                stem.SetGraphView(value.w,0f);
                return new Vector4(stem.ParamA,stem.ParamB,stem.ParamC,stem.GraphZoom);
            };
            MrHome.EvaluateGraph=stem.EvaluateActiveParabola;
            MrHome.PendulumPeriod=length=>{stem.SetPhysicsParameters(length,1f);return stem.ComputedPendulumPeriodSec;};
            MrHome.WaveArrival=(distance,depth)=>{
                var result=Mr01StemSimulationController.ComputeEarthquakeTelemetry(distance,depth);
                return new Vector2(result.PWaveArrivalSec,result.SWaveArrivalSec);
            };
            MrHome.OnStudyViewChanged = HandleStudyViewChanged;
            MrHome.OnScreenRouteChanged = HandleScreenRouteChanged;
            MrHome.TryMountAuthoredApps = MountAuthoredAppsPanel;
            MrHome.TryMountAuthoredCast = MountAuthoredCastPanel;

            m_Home = UnityEngine.Object.FindAnyObjectByType<MrHome>();
            WireHomeActions(m_Home);
            SyncExistingAdapters();
            if (core && core.HandsI10) core.HandsI10.BindPalmMenu(ShowPalmMenu);

            Binder.BindExternalModules(
                auraAskHandler: null,
                topicSelectId0To15: id =>
                {
                    if (m_Core != null && m_Core.Demos != null && m_Core.Demos.Catalog != null && id == 5)
                    {
                        int bioIdx = m_Core.Demos.Catalog.IndexOf("biology");
                        if (m_Core.Demos.Catalog.TryGet(bioIdx, out var item))
                        {
                            m_Core.InitialBiologyOrgan = 1;
                            m_Core.Demos.Enter(item);
                        }
                    }
                },
                castStartPreview: () => I10Classroom.Relay?.StartPreview(),
                castShareCode: code => I10Classroom.Relay?.Share(code),
                castStop: () => I10Classroom.Relay?.Stop(),
                activeViewer: core != null && core.Rig != null ? core.Rig.Viewer : null);

            var activeViewer = (core != null && core.Rig != null && core.Rig.Viewer != null)
                ? core.Rig.Viewer
                : ViewerParams.ScG15;
            Coordinator.ApplyViewerCalibration(activeViewer);
            Sync6DofStateFromCore();

            if (core != null && core.Demos != null)
            {
                core.Demos.Loaded -= OnDemoLoaded;
                core.Demos.Loaded -= CompletePalmNavigation;
                core.Demos.SwitchFailed -= HandleDemoSwitchFailed;
                core.Demos.Loaded += OnDemoLoaded;
                core.Demos.Loaded += CompletePalmNavigation;
                core.Demos.SwitchFailed += HandleDemoSwitchFailed;
                OnDemoLoaded(core.Demos.Current);
            }
            Debug.Log("[MR-01 Shell] Mr01LiveShellHost wired single-shell hooks (HomeHub, Apps, CAST, K01/K02/K03, ResizeCorners, 5-subject binder).");
        }

        static void DismissLegacyShellIfOpen(CoreServices core)
        {
            if (core != null && core.Settings != null && core.Settings.IsOpen)
                core.Settings.Close();
            var legacyLib = UnityEngine.Object.FindAnyObjectByType<AppLibrary>();
            if (legacyLib != null && legacyLib.IsShown)
                legacyLib.Show(false);
        }

        void HandleScreenRouteChanged(string screenCode)
        {
            if (Coordinator == null || string.IsNullOrEmpty(screenCode)) return;
            if (!Enum.TryParse(screenCode, ignoreCase: false, out Mr01ScreenId screenId)) return;
            if (!Mr01ScreenCatalog.TryGet(screenId, out var spec) || spec.Disabled) return;
            Coordinator.NavigateTo(screenId, spec.Room);
        }

        void WireHomeActions(MrHome home)
        {
            if (!home || !Binder) return;
            m_Home = home;
            Binder.BindShellActions(
                openHome: home.ShellOpenHome,
                openLearning: home.ShellOpenLearning,
                openPractice: home.ShellOpenPractice,
                openApps: home.ShellOpenApps,
                openSystem: home.ShellOpenSystem,
                openCast: home.ShellOpenCast,
                continueLesson: home.ShellContinueLesson,
                openLibrary: home.ShellOpenLibrary,
                openAura: home.ShellOpenAura,
                cleanupActiveRoom: () =>
                {
                    if (m_Core && m_Core.Demos && m_Core.Demos.Current != null)
                        m_Core.Demos.ExitToLobby();
                },
                openVerifiedSubjectRoom: home.ShellOpenVerifiedSubjectRoom);
        }

        void HandleHomeHubMounted(MrHome home, RectTransform homeWindow)
        {
            if (!homeWindow || !Binder) return;
            WireHomeActions(home);
            var adapter = homeWindow.GetComponent<GeminiMr01UiAdapter>() ?? homeWindow.gameObject.AddComponent<GeminiMr01UiAdapter>();
            // Preserve MrHome's real G13Button listeners while keeping Coordinator synchronized.
            Binder.ConfigureRuntime(Coordinator, homeHub: adapter, dock: adapter, preserveExistingListeners: true);
        }

        void HandleWindowMounted(RectTransform window, CoreServices core, bool pinned)
        {
            if (!window) return;
            foreach(var label in window.GetComponentsInChildren<TMPro.TMP_Text>(true))
                if(!label.GetComponent<UnityEngine.EventSystems.EventTrigger>() && !label.GetComponentInParent<TMPro.TMP_InputField>())
                    label.raycastTarget=false;
            DismissLegacyShellIfOpen(core ?? m_Core);
            Coordinator?.SetExclusivePrimaryPanel(window.gameObject);
            var corners = Mr01WindowResizeCorners.Attach(window, core ?? m_Core, pinned);
            Coordinator?.RegisterResizeCorners(corners);
        }

        RectTransform m_PalmMenu;
        Action<MrHome> m_PalmDestination;

        // Run once after MR-01 has selected the new lesson screen. A later
        // change of lesson context must never replay a previous palm action.
        void CompletePalmNavigation(DemoCatalog.Entry entry)
        {
            var destination = m_PalmDestination;
            var pendingEpoch = m_PendingPalmEpoch;
            m_PalmDestination = null;
            m_PendingPalmEpoch = 0;
            if (!Coordinator) return;
            Coordinator.TogglePalmMenu(false);
            if (entry == null && destination != null && pendingEpoch == m_CoreBindEpoch)
                OpenPalmDestination(destination);
        }

        bool CloseFront()
        {
            if(Coordinator && Coordinator.IsPalmMenuVisible){ShowPalmMenu(Side.Left,false);return true;}
            return false;
        }

        bool ShowPalmMenu(Side side, bool visible)
        {
            if (!Coordinator) return false;
            if (!visible)
            {
                Coordinator.TogglePalmMenu(false);
                MrHome.PalmTarget=null;
                return true;
            }
            if (!m_Core || !m_Core.Head || (!m_PalmMenu && !MountPalmMenu())) return false;
            var head = m_Core.Head;
            float lateral = side == Side.Left ? -.43f : .43f;
            m_PalmMenu.SetPositionAndRotation(head.TransformPoint(lateral, .02f, 1.45f), head.rotation);
            MrHome.PalmTarget=m_PalmMenu;
            Coordinator.TogglePalmMenu(true);
            return m_PalmMenu.gameObject.activeInHierarchy;
        }

        bool MountPalmMenu()
        {
            var prefab = Mr01PrefabCatalog.Get("MR01_PalmMenu_3x4");
            if (!prefab) return false;
            var panel = Instantiate(prefab, transform, false);
            m_PalmMenu = panel.transform as RectTransform;
            if (!m_PalmMenu)
            {
                Destroy(panel);
                return false;
            }
            m_PalmMenu.localScale *= .76f;
            if (!panel.GetComponent<GazeCanvas>()) panel.AddComponent<GazeCanvas>();
            var adapter = panel.GetComponent<GeminiMr01UiAdapter>() ?? panel.AddComponent<GeminiMr01UiAdapter>();
            Coordinator.SetPalmMenuAdapter(adapter);
            foreach (var button in panel.GetComponentsInChildren<Button>(true))
            {
                // Global AURA and CAST live in Settings, not in duplicate palm tiles.
                if (button.name == "Palm_Class" || button.name == "Palm_Aura")
                {
                    button.gameObject.SetActive(false);
                    continue;
                }
                UnityAction action = button.name switch
                {
                    "Palm_Home" => () => OpenPalmDestination(home => home.ShellOpenHome()),
                    "Palm_Library" => () => OpenPalmDestination(home => home.ShellOpenLibrary()),
                    "Palm_Settings" => () => OpenPalmOverlay(home => home.ShellOpenSystem()),
                    "Palm_Volume" => () => OpenPalmOverlay(home => home.ShellOpenAudioSettings()),
                    "Palm_Calib" => () => OpenPalmOverlay(home => home.ShellOpenLensSettings()),
                    "Palm_Loupe" => () => OpenPalmDestination(home => home.ShellOpenLoupePractice()),
                    "Palm_MR" => () => m_Core.CameraMode.SetEnabled(true),
                    "Palm_VR" => () => m_Core.CameraMode.SetEnabled(false),
                    _ => null
                };
                if (action == null) continue;
                button.onClick.AddListener(() =>
                {
                    ShowPalmMenu(Side.Left, false);
                    action.Invoke();
                });
            }
            return true;
        }

        void HandleDemoSwitchFailed(DemoCatalog.Entry target, string scenePath)
        {
            m_PalmDestination = null;
            m_PendingPalmEpoch = 0;
            Coordinator?.TogglePalmMenu(false);
        }

        // Settings/audio/calibration are modal overlays on the current lesson;
        // unlike Home or Library, they must not unload the scene or discard its anchor.
        void OpenPalmOverlay(Action<MrHome> action)
        {
            if (action == null || !m_Core || !m_Core.Demos || m_Core.Demos.IsBusy) return;
            if (!m_Home) m_Home = FindAnyObjectByType<MrHome>();
            if (m_Home) action(m_Home);
        }

        void OpenPalmDestination(Action<MrHome> action)
        {
            if (action == null) return;
            if (m_Core && m_Core.Demos && m_Core.Demos.Current != null)
            {
                if (m_Core.Demos.IsBusy)
                {
                    if (m_PalmDestination != null && m_PendingPalmEpoch == m_CoreBindEpoch)
                    {
                        m_PalmDestination = action;
                    }
                    else
                    {
                        m_PalmDestination = null;
                        m_PendingPalmEpoch = 0;
                        Coordinator?.TogglePalmMenu(false);
                    }
                    return;
                }
                m_PalmDestination = action;
                m_PendingPalmEpoch = m_CoreBindEpoch;
                bool accepted;
                try
                {
                    accepted = m_Core.Demos.TryExitToLobby();
                }
                catch
                {
                    m_PalmDestination = null;
                    m_PendingPalmEpoch = 0;
                    throw;
                }
                if (!accepted)
                {
                    m_PalmDestination = null;
                    m_PendingPalmEpoch = 0;
                    Coordinator?.TogglePalmMenu(false);
                }
                return;
            }
            if (!m_Home) m_Home = FindAnyObjectByType<MrHome>();
            if (m_Home) action(m_Home);
        }

        RectTransform MountAuthoredAppsPanel(MrHome home, Transform parent, Pose pose, float scale, bool pinned, UnityAction onClose)
        {
            var prefab = Mr01PrefabCatalog.Get("MR01_Apps_MediaHub_Proposal");
            if (!prefab) return null;

            WireHomeActions(home);
            var panel = UnityEngine.Object.Instantiate(prefab, parent, false);
            if (!(panel.transform is RectTransform rect))
            {
                UnityEngine.Object.Destroy(panel);
                return null;
            }
            rect.localScale *= Mathf.Max(0.5f, scale);
            rect.SetPositionAndRotation(pose.position, pose.rotation);
            if (!panel.GetComponent<GazeCanvas>()) panel.AddComponent<GazeCanvas>();

            // Per Business 08 contract: host + WebViewInputRelay on same registered target, then Initialize(host, closeGroup).
            var adapter = panel.GetComponent<GeminiMr01UiAdapter>() ?? panel.AddComponent<GeminiMr01UiAdapter>();
            var host = panel.GetComponent<Mr01FloatingAppHost>() ?? panel.AddComponent<Mr01FloatingAppHost>();
            var relay = panel.GetComponent<Mr01WebViewInputRelay>() ?? panel.AddComponent<Mr01WebViewInputRelay>();
            if (Coordinator) Coordinator.RegisterWindow(host.GetComponent<Mr01FloatingWindowManipulator>());

            var controller = panel.GetComponent<Mr01AppPanelController>() ?? panel.AddComponent<Mr01AppPanelController>();
            controller.Initialize(host, () => onClose?.Invoke());

            if (!pinned && m_Core)
            {
                var existingDrag = rect.Find("WindowDragBar");
                if (existingDrag) existingDrag.gameObject.SetActive(false);
                I13Panel.EnableDrag(rect, m_Core);
            }
            var corners = Mr01WindowResizeCorners.Attach(rect, m_Core, pinned);
            Coordinator?.RegisterResizeCorners(corners);

            // Add clean AURA quick entry without cluttering Apps controls
            I13Panel.Action(rect, "AURA", -220f, -rect.rect.height * 0.5f - 31f, 160f, () => home?.ShellOpenAura());
            I13Panel.Action(rect, "Kho bài học", 0f, -rect.rect.height * 0.5f - 31f, 180f, () => home?.ShellOpenLibrary());
            I13Panel.Action(rect, "Trang chủ", 220f, -rect.rect.height * 0.5f - 31f, 160f, () => onClose?.Invoke());

            Binder.ConfigureRuntime(Coordinator, appsHub: adapter, preserveExistingListeners: true);
            Coordinator?.NavigateTo(Mr01ScreenId.U01, Mr01RoomType.Lobby);
            return rect;
        }

        RectTransform MountAuthoredCastPanel(MrHome home, Transform parent, Pose pose, float scale, bool pinned, UnityAction onClose, bool inLesson)
        {
            if (I10Classroom.Relay == null) return null;
            var prefab = Mr01PrefabCatalog.Get("MR01_Cast_ClassroomWifiQrPanel");
            if (!prefab) return null;

            WireHomeActions(home);
            var panel = UnityEngine.Object.Instantiate(prefab, parent, false);
            if (!(panel.transform is RectTransform rect))
            {
                UnityEngine.Object.Destroy(panel);
                return null;
            }
            rect.localScale *= Mathf.Max(0.5f, scale);
            rect.SetPositionAndRotation(pose.position, pose.rotation);
            if (!panel.GetComponent<GazeCanvas>()) panel.AddComponent<GazeCanvas>();

            var controller = panel.GetComponent<Mr01CastPanelController>() ?? panel.AddComponent<Mr01CastPanelController>();
            if (!controller.Initialize())
            {
                panel.SetActive(false);
                UnityEngine.Object.Destroy(panel);
                return null;
            }

            if (!pinned && m_Core)
            {
                var existingDrag = rect.Find("WindowDragBar");
                if (existingDrag) existingDrag.gameObject.SetActive(false);
                I13Panel.EnableDrag(rect, m_Core);
            }
            var corners = Mr01WindowResizeCorners.Attach(rect, m_Core, pinned);
            Coordinator?.RegisterResizeCorners(corners);
            I13Panel.Action(rect, inLesson ? "Về bài học" : "Trang chủ", 0f, -rect.rect.height * 0.5f - 31f, 200f, () => onClose?.Invoke());

            var adapter = panel.GetComponent<GeminiMr01UiAdapter>() ?? panel.AddComponent<GeminiMr01UiAdapter>();
            Binder.ConfigureRuntime(Coordinator, castPanel: adapter, preserveExistingListeners: true);
            Coordinator?.NavigateTo(Mr01ScreenId.P01, Mr01RoomType.ClassroomCast);
            return rect;
        }

        void SyncExistingAdapters()
        {
            GeminiMr01UiAdapter homeHub = null, dock = null, aura = null, cast = null, apps = null;
            foreach (var adapter in UnityEngine.Object.FindObjectsByType<GeminiMr01UiAdapter>(FindObjectsInactive.Include))
            {
                if (!adapter) continue;
                string n = adapter.name;
                if (homeHub == null && n.Contains("HomeHub")) homeHub = adapter;
                if (dock == null && (n.Contains("HomeHub") || n.Contains("Dock"))) dock = adapter;
                if (aura == null && n.Contains("Aura")) aura = adapter;
                if (cast == null && n.Contains("Cast")) cast = adapter;
                if (apps == null && n.Contains("Apps")) apps = adapter;
            }
            Binder.ConfigureRuntime(Coordinator, homeHub, dock, aura, cast, apps, preserveExistingListeners: true);
        }

        int lastPhysicsTopic=-1;
        void Update()
        {
            if(m_Core && m_Core.Demos && m_Core.Demos.Current?.Id=="physics" && m_ActiveLesson &&
               m_ActiveLesson.AuraTopic!=lastPhysicsTopic)SyncLessonScreen();
            Sync6DofStateFromCore();
        }

        /// <summary>
        /// User-triggered 6DoF recovery action (remains accessible even when spatial 3D grabs are locked).
        /// </summary>
        public void TryRecover6DofTracking()
        {
            Coordinator?.CancelAllWindowManipulations();
            if (m_Core != null)
            {
                if (m_Core.CameraMode != null) m_Core.CameraMode.RetryCapture();
                // Retry is not recenter: preserve a healthy spatial origin/anchor generation.
            }
            Sync6DofStateFromCore();
        }

        void Sync6DofStateFromCore()
        {
            if (Coordinator == null || m_Core == null) return;
            if (m_Core.CameraMode != null && !m_Core.CameraMode.WantsCamera)
            {
                Coordinator.SetRotationOnlyWindows(false);
                Coordinator.Set6DofTrackingState(Mr01Tracking6DofState.WaitingCameraPermission, "Chờ quyền camera");
                return;
            }
            bool rotationOnly = m_Core.CameraMode != null && m_Core.CameraMode.RgbActive;
            Coordinator.SetRotationOnlyWindows(rotationOnly && m_Core.CameraMode.HasRecentRgbFrame);
            if (rotationOnly)
            {
                Coordinator.Set6DofTrackingState(Mr01Tracking6DofState.TrackingLost, m_Core.CameraMode.Status);
                return;
            }
            if (m_Core.CameraMode != null && !m_Core.CameraMode.MainFrameReady)
            {
                Coordinator.Set6DofTrackingState(Mr01Tracking6DofState.Localizing, m_Core.CameraMode.Status);
                return;
            }
            if (!m_Core.CameraSessionActive || m_Core.Fusion == null || !m_Core.Fusion.WorldAnchorsAvailable)
            {
                Coordinator.Set6DofTrackingState(Mr01Tracking6DofState.Localizing, "Đang định vị 6DoF");
                return;
            }
            if (m_Core.Placer != null && m_Core.Placer.TryGetBestHorizontalSurfaceWithBoundary(out _, out _, out _, out _))
            {
                Coordinator.Set6DofTrackingState(Mr01Tracking6DofState.ReadyToPlace, "Đã tìm thấy mặt phẳng");
                return;
            }
            Coordinator.Set6DofTrackingState(Mr01Tracking6DofState.ScanningPlanes, "Đang quét mặt phẳng");
        }

        void OnDemoLoaded(DemoCatalog.Entry entry)
        {
            Coordinator?.CancelAllWindowManipulations();
            if(Coordinator && Coordinator.IsPalmMenuVisible)ShowPalmMenu(Side.Left,false);
            if (m_Home != null) m_Home.CancelQueuedAuraSpeech();
            if (m_ActiveLesson != null) m_ActiveLesson.LessonContextChanged -= SyncLessonScreen;
            m_ActiveLesson = m_Core != null && m_Core.Demos != null ? m_Core.Demos.CurrentAuraDemo() : null;
            if (m_ActiveLesson != null) m_ActiveLesson.LessonContextChanged += SyncLessonScreen;
            SyncLessonScreen();
        }

        void HandleStudyViewChanged(MrHome home)
        {
            if (!m_Core || !m_Core.Demos || m_Core.Demos.Current != null) return;
            m_Home = home;
            SyncLessonScreen();
        }

        void SyncLessonScreen()
        {
            if (Coordinator == null) return;
            var lessonId = m_Core.Demos.Current?.Id;
            var view = lessonId == null && m_Home ? m_Home.CurrentStudyView :
                m_ActiveLesson != null ? m_ActiveLesson.CurrentLessonView : LessonView.None;
            var (screen, room) = LessonScreen(lessonId, view);
            if(lessonId=="biology" && m_ActiveLesson is BiologyLesson biology)
            {
                if(biology.ActiveOrganIndex==7)screen=Mr01ScreenId.S06;
                if(biology.ActiveOrganIndex==8)screen=Mr01ScreenId.S07;
            }
            if(lessonId=="physics" && m_ActiveLesson)
            {
                lastPhysicsTopic=m_ActiveLesson.AuraTopic;
                if(lastPhysicsTopic==1)screen=Mr01ScreenId.V03;
                if(lastPhysicsTopic==2)screen=Mr01ScreenId.V04;
            }
            Coordinator.NavigateTo(screen, room);
        }

        internal static (Mr01ScreenId, Mr01RoomType) LessonScreen(string lesson, LessonView view)
        {
            switch (lesson)
            {
                case "biology":
                    var biology = view switch
                    {
                        LessonView.Heart => Mr01ScreenId.S02,
                        LessonView.HeartSeparated => Mr01ScreenId.S03,
                        LessonView.Lungs => Mr01ScreenId.S04,
                        LessonView.Anatomy => Mr01ScreenId.S05,
                        _ => Mr01ScreenId.S01
                    };
                    return (biology, Mr01RoomType.Biology);
                case "chemistry":
                    var chemistry = view switch
                    {
                        LessonView.LabTools => Mr01ScreenId.C02,
                        LessonView.LabChemicals => Mr01ScreenId.C03,
                        LessonView.LabExperiment => Mr01ScreenId.C04,
                        LessonView.LabMicroscope => Mr01ScreenId.C05,
                        _ => Mr01ScreenId.C01
                    };
                    return (chemistry, Mr01RoomType.Chemistry);
                case "physics":
                    return (Mr01ScreenId.V01, Mr01RoomType.Physics);
                case "history":
                    return (Mr01ScreenId.K02, Mr01RoomType.Lobby);
                case "entertainment":
                case "paint":
                case "rush":
                case "sandbox":
                    return (Mr01ScreenId.U01, Mr01RoomType.Lobby);
                case "video":
                    return (Mr01ScreenId.U02, Mr01RoomType.Lobby);
                case null:
                    return view switch
                    {
                        LessonView.MathAxes => (Mr01ScreenId.T01, Mr01RoomType.Mathematics),
                        LessonView.MathCubeSection => (Mr01ScreenId.T05, Mr01RoomType.Mathematics),
                        LessonView.Geography => (Mr01ScreenId.K03, Mr01RoomType.Geography),
                        LessonView.MathOffline => (Mr01ScreenId.A08, Mr01RoomType.Mathematics),
                        LessonView.GeographyOffline => (Mr01ScreenId.A08, Mr01RoomType.Geography),
                        LessonView.PhysicsOffline => (Mr01ScreenId.A08, Mr01RoomType.Physics),
                        _ => (Mr01ScreenId.H03, Mr01RoomType.Lobby)
                    };
                default:
                    return (Mr01ScreenId.H04, Mr01RoomType.Lobby);
            }
        }

        void OnDestroy()
        {
            DetachCore();
            if (Instance == this)
            {
                MrHome.PalmTarget=null;
                MrHome.RetryTracking=null;
                MrHome.CloseFrontOverlay=null;
                MrHome.OnRoomOverlayClosed=null;
                MrHome.TryLoadCatalogPrefab = null;
                MrHome.OnHomeHubMounted = null;
                MrHome.OnWindowMounted = null;
                MrHome.ReadBiologyQuiz=null;
                MrHome.SetGraph=null;
                MrHome.EvaluateGraph=MrHome.PendulumPeriod=null;
                MrHome.WaveArrival=null;
                MrHome.OnStudyViewChanged = null;
                MrHome.OnScreenRouteChanged = null;
                MrHome.TryMountAuthoredApps = null;
                MrHome.TryMountAuthoredCast = null;
                Instance = null;
            }
        }
    }
}
