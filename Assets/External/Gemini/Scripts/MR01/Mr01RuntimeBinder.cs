using System;
using System.Linq;
using AuraHands;
using CardboardXR.Demos;
using CardboardXR.Stereo;
using TMPro;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// End-to-end runtime binder for MR-01 V2 UI prefabs, 5 science rooms, and mandatory Floating Apps (YouTube/PDF/Browser).
    /// Connects cleanly via API 0.2 delegates/events to:
    /// - Business 10 (AuraHands.Intent + two-hand window & lab physics)
    /// - Business 01 (AURA 8 visual states + voice/topic IDs 0..15)
    /// - Business 08 (II10Classroom: StartPreview, Share(code), Stop + Mr01CastPanelController + Mr01AppPanelController)
    /// - Grap PR #13 (51 models in Assets/External/Grap/{Geography,Chemistry,Biology,Physics,Mathematics})
    /// Zero edits to Core.unity, LessonPanel, or other teams' assemblies.
    /// </summary>
    public sealed class Mr01RuntimeBinder : MonoBehaviour
    {
        [Header("Core MR-01 Controllers")]
        [SerializeField] Mr01WorkspaceCoordinator m_Coordinator;
        [SerializeField] Mr01ChemistryLabController m_ChemistryLab;
        [SerializeField] Mr01BiologyLabController m_BiologyLab;
        [SerializeField] Mr01StemSimulationController m_StemSimulation;
        [SerializeField] Mr01FloatingAppHost m_FloatingAppHost;
        [SerializeField] Mr01WebViewInputRelay m_WebViewInputRelay;
        [SerializeField] GameObject m_MathematicsRoomRoot;
        [SerializeField] GameObject m_GeographyRoomRoot;
        [SerializeField] bool m_AllowAuraSupplement;

        [Header("Key Existing MR-01 UI Prefab Adapters (reused, not recreated)")]
        [SerializeField] GeminiMr01UiAdapter m_HomeHubAdapter;
        [SerializeField] GeminiMr01UiAdapter m_DockAdapter;
        [SerializeField] GeminiMr01UiAdapter m_PalmMenuAdapter;
        [SerializeField] GeminiMr01UiAdapter m_AuraPanelAdapter;
        [SerializeField] GeminiMr01UiAdapter m_CastPanelAdapter;
        [SerializeField] GeminiMr01UiAdapter m_AppsHubAdapter;

        // Real runtime shell delegates (wired by Mr01LiveShellHost -> MrHome; never enum-only stubs)
        Action m_ActionHome;
        Action m_ActionLearning;
        Action m_ActionPractice;
        Action m_ActionApps;
        Action m_ActionSystem;
        Action m_ActionCast;
        Action m_ActionContinue;
        Action m_ActionLibrary;
        Action m_ActionAura;
        Action m_CleanupActiveRoom;
        Func<string, bool> m_OpenVerifiedSubjectRoom;

        // External module hooks (wired by Plus/Integration host per API 0.2)
        Action<string> m_AuraAskHandler;
        Action<int> m_TopicSelectHandler;
        Action m_CastStartPreview;
        Action<string> m_CastShareCode;
        Action m_CastStop;
        Mr01CastPanelController m_CastController;
        Mr01AppPanelController m_AppController;
        bool m_PreserveExistingButtonListeners;
        bool m_PrefabsBound;
        bool m_CoordinatorWired;
        bool m_AuraWired;

        public Mr01WorkspaceCoordinator Coordinator => m_Coordinator;
        public GeminiMr01UiAdapter HomeHubAdapter => m_HomeHubAdapter;
        public GeminiMr01UiAdapter DockAdapter => m_DockAdapter;
        public GeminiMr01UiAdapter AuraPanelAdapter => m_AuraPanelAdapter;
        public GeminiMr01UiAdapter CastPanelAdapter => m_CastPanelAdapter;
        public GeminiMr01UiAdapter AppsHubAdapter => m_AppsHubAdapter;
        public Mr01CastPanelController CastController => m_CastController;
        public Mr01AppPanelController AppController => m_AppController;
        public Mr01FloatingAppHost FloatingAppHost => m_AppController && m_AppController.ActiveHost ? m_AppController.ActiveHost : m_FloatingAppHost;
        public Mr01WebViewInputRelay WebViewInputRelay => m_WebViewInputRelay;
        public bool IsBound => m_PrefabsBound;

        /// <summary>
        /// V25.1 runtime configuration for dynamically mounted Mr01LiveShellHost (QA #7 / #6):
        /// assigns coordinator, discovered UI prefab adapters, and real shell actions without
        /// wiping MrHome's existing runtime delegates when preserveExistingListeners is true.
        /// </summary>
        public void ConfigureRuntime(
            Mr01WorkspaceCoordinator coordinator,
            GeminiMr01UiAdapter homeHub = null,
            GeminiMr01UiAdapter dock = null,
            GeminiMr01UiAdapter auraPanel = null,
            GeminiMr01UiAdapter castPanel = null,
            GeminiMr01UiAdapter appsHub = null,
            bool preserveExistingListeners = false)
        {
            bool adaptersChanged = false;
            if (coordinator != null && coordinator != m_Coordinator)
            {
                UnwireCoordinator();
                m_Coordinator = coordinator;
            }
            if (homeHub != null && homeHub != m_HomeHubAdapter) { m_HomeHubAdapter = homeHub; adaptersChanged = true; }
            if (dock != null && dock != m_DockAdapter) { m_DockAdapter = dock; adaptersChanged = true; }
            if (auraPanel != null && auraPanel != m_AuraPanelAdapter) { m_AuraPanelAdapter = auraPanel; m_AuraWired = false; }
            if (castPanel != null && castPanel != m_CastPanelAdapter) { m_CastPanelAdapter = castPanel; m_CastController = null; adaptersChanged = true; }
            if (appsHub != null && appsHub != m_AppsHubAdapter) { m_AppsHubAdapter = appsHub; m_AppController = null; m_FloatingAppHost=null; m_WebViewInputRelay=null; adaptersChanged = true; }

            m_PreserveExistingButtonListeners = preserveExistingListeners;
            if (adaptersChanged) m_PrefabsBound = false;

            if (!m_PrefabsBound && (m_HomeHubAdapter || m_DockAdapter || m_CastPanelAdapter || m_AppsHubAdapter))
                BindAllExistingPrefabs();
            if (!m_CoordinatorWired && m_Coordinator)
                WireCoordinatorEvents();
            if (!m_AuraWired && WireAuraPanel())
                CloseAuraPanel();
        }

        /// <summary>
        /// Connects real single-shell actions (from MrHome / DemoManager) so every MR-01 button
        /// executes a genuine runtime transition rather than an enum-only NavigateTo stub.
        /// </summary>
        public void BindShellActions(
            Action openHome = null,
            Action openLearning = null,
            Action openPractice = null,
            Action openApps = null,
            Action openSystem = null,
            Action openCast = null,
            Action continueLesson = null,
            Action openLibrary = null,
            Action openAura = null,
            Action cleanupActiveRoom = null,
            Func<string, bool> openVerifiedSubjectRoom = null)
        {
            if (openHome != null) m_ActionHome = openHome;
            if (openLearning != null) m_ActionLearning = openLearning;
            if (openPractice != null) m_ActionPractice = openPractice;
            if (openApps != null) m_ActionApps = openApps;
            if (openSystem != null) m_ActionSystem = openSystem;
            if (openCast != null) m_ActionCast = openCast;
            if (continueLesson != null) m_ActionContinue = continueLesson;
            if (openLibrary != null) m_ActionLibrary = openLibrary;
            if (openAura != null) m_ActionAura = openAura;
            if (cleanupActiveRoom != null) m_CleanupActiveRoom = cleanupActiveRoom;
            if (openVerifiedSubjectRoom != null) m_OpenVerifiedSubjectRoom = openVerifiedSubjectRoom;
        }

        /// <summary>
        /// Assigns authored Math/Geography room roots (e.g. scene or test fixtures) for OpenAuraRoom verification.
        /// </summary>
        public void ConfigureSubjectRooms(GameObject mathRoomRoot, GameObject geographyRoomRoot, Mr01StemSimulationController simulation = null)
        {
            m_MathematicsRoomRoot = mathRoomRoot;
            m_GeographyRoomRoot = geographyRoomRoot;
            if (simulation != null) m_StemSimulation = simulation;
        }

        // Called by the shared shell when the single Apps group is opened.
        public void OpenAppsGroup()
        {
            if (m_ActionApps != null && !m_AppsHubAdapter)
            {
                m_ActionApps();
                return;
            }
            if (!m_AppsHubAdapter) return;
            EnsureAppsWired();
            if (m_HomeHubAdapter && m_HomeHubAdapter != m_AppsHubAdapter)
                m_HomeHubAdapter.gameObject.SetActive(false);
            if (m_CastPanelAdapter && m_CastPanelAdapter != m_AppsHubAdapter)
                m_CastPanelAdapter.gameObject.SetActive(false);
            m_AppsHubAdapter.gameObject.SetActive(true);
            m_Coordinator?.NavigateTo(Mr01ScreenId.U01, Mr01RoomType.Lobby);
        }

        public void CloseAppsGroup()
        {
            if (m_AppsHubAdapter) m_AppsHubAdapter.gameObject.SetActive(false);
            if (m_ActionHome != null)
                m_ActionHome();
            else if (m_HomeHubAdapter)
                m_HomeHubAdapter.gameObject.SetActive(true);
            m_Coordinator?.NavigateTo(Mr01ScreenId.H03, Mr01RoomType.Lobby);
        }

        public void OpenCastGroup()
        {
            if (m_ActionCast != null && !m_CastPanelAdapter)
            {
                m_ActionCast();
                return;
            }
            if (!m_CastPanelAdapter) return;
            EnsureCastWired();
            if (m_HomeHubAdapter && m_HomeHubAdapter != m_CastPanelAdapter)
                m_HomeHubAdapter.gameObject.SetActive(false);
            if (m_AppsHubAdapter && m_AppsHubAdapter != m_CastPanelAdapter)
                m_AppsHubAdapter.gameObject.SetActive(false);
            m_CastPanelAdapter.gameObject.SetActive(true);
            m_Coordinator?.NavigateTo(Mr01ScreenId.P01, Mr01RoomType.ClassroomCast);
        }

        void Awake()
        {
            BindAllExistingPrefabs();
            WireCoordinatorEvents();
            if (WireAuraPanel()) CloseAuraPanel();
        }

        bool WireAuraPanel()
        {
            if (m_AuraWired) return false;
            if (!m_Coordinator || !m_AuraPanelAdapter || !(m_AuraPanelAdapter.transform is RectTransform panel) ||
                !panel.Find("AURA_3D_CyanOrb"))
                return false;
            var output = panel.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(label => label.name == "SubtitleText");
            m_AuraWired = output && AuraCards.BindPanel(panel, output, -138f, ApplyAuraPanelState,
                OpenAuraMedia, m_AllowAuraSupplement, OpenAuraRoom,
                () => m_Coordinator.AuraScope, buttonWidth: 105f, close: CloseAuraPanel,
                resolveStudyRoom: () => m_Coordinator.CurrentRoom switch
                {
                    Mr01RoomType.Mathematics => "math",
                    Mr01RoomType.Geography => "geography",
                    _ => null
                });
            return m_AuraWired;
        }

        public void ToggleAuraPanel()
        {
            if (m_AuraWired && m_AuraPanelAdapter)
            {
                m_AuraPanelAdapter.gameObject.SetActive(!m_AuraPanelAdapter.gameObject.activeSelf);
                return;
            }
            if (m_ActionAura != null) m_ActionAura();
            else UnityEngine.Object.FindAnyObjectByType<MrHome>()?.OpenAuraWorkspace();
        }

        void CloseAuraPanel()
        {
            if (m_AuraPanelAdapter) m_AuraPanelAdapter.gameObject.SetActive(false);
        }

        void ApplyAuraPanelState(AuraPanelState state)
        {
            var mapped = state switch
            {
                AuraPanelState.Listening => Mr01AuraVisualState.Listening,
                AuraPanelState.Processing => Mr01AuraVisualState.Processing,
                AuraPanelState.Speaking => Mr01AuraVisualState.Speaking,
                AuraPanelState.Offline => Mr01AuraVisualState.Offline,
                _ => Mr01AuraVisualState.Idle
            };
            ApplyAuraRuntimeState(mapped);
            for (int i = 0; i < 8; i++)
                m_AuraPanelAdapter.SetButtonSelected("AuraState_" + i, i == (int)mapped);
        }

        bool OpenAuraMedia(string key, string url)
        {
            if (!m_FloatingAppHost || !m_Coordinator || key == "pdf") return false;
            m_Coordinator.OpenFloatingApp(
                key == "youtube" ? Mr01FloatingAppType.YouTube : Mr01FloatingAppType.WebBrowser, url);
            return true;
        }

        /// <summary>
        /// Strict visual & CAST scope verification (QA #7 / #24):
        /// an empty placeholder root with zero active meshes or missing I10ClassroomContent scope
        /// must NEVER be treated as a successful subject room open.
        /// </summary>
        public static bool HasVerifiedVisual(GameObject root)
        {
            if (!root || !root.activeInHierarchy) return false;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(false))
            {
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (renderer is SkinnedMeshRenderer smr && smr.sharedMesh != null) return true;
                var mf = renderer.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) return true;
            }
            return false;
        }

        public static bool HasVerifiedRoomVisualAndCast(GameObject root, string expectedScope)
        {
            if (string.IsNullOrEmpty(expectedScope) || !HasVerifiedVisual(root)) return false;
            var content = root.GetComponentInChildren<I10ClassroomContent>(false);
            if (!content || !string.Equals(content.ScopeId, expectedScope, StringComparison.Ordinal))
                return false;
            return content.VisualRoot != null && content.VisualRoot.gameObject.activeInHierarchy
                && HasVerifiedVisual(content.VisualRoot.gameObject);
        }

        /// <summary>
        /// Opens Math or Geography room for AURA commands (QA #6 / #24):
        /// 1) Leaves asynchronous lesson changes to the AURA request owner.
        /// 2) Verifies real rendered 3D mesh AND matching I10ClassroomContent CAST scope.
        /// 3) Never reports success on an empty or unregistered placeholder root.
        /// </summary>
        public bool OpenAuraRoom(string id)
        {
            bool math = id == "math";
            if (!math && id != "geography") return false;
            if (!m_Coordinator) return false;

            var core = CoreServices.Instance;
            if (core && core.Demos && core.Demos.Current != null) return false;

            var destination = math ? m_MathematicsRoomRoot : m_GeographyRoomRoot;
            if (destination != null)
            {
                destination.SetActive(true);
                if (!HasVerifiedRoomVisualAndCast(destination, id))
                {
                    destination.SetActive(false);
                    return false;
                }

                m_CleanupActiveRoom?.Invoke();
                var previous = math ? m_GeographyRoomRoot : m_MathematicsRoomRoot;
                if (previous && previous != destination) previous.SetActive(false);

                m_Coordinator.NavigateTo(math ? Mr01ScreenId.T01 : Mr01ScreenId.K03,
                    math ? Mr01RoomType.Mathematics : Mr01RoomType.Geography);
                return true;
            }

            // Dynamic single-shell path via MrHome (verifies Renderer + I10ClassroomContent scope).
            if (m_OpenVerifiedSubjectRoom != null && m_OpenVerifiedSubjectRoom(id))
            {
                m_Coordinator.NavigateTo(math ? Mr01ScreenId.T01 : Mr01ScreenId.K03,
                    math ? Mr01RoomType.Mathematics : Mr01RoomType.Geography);
                return true;
            }

            return false;
        }

        public void BindExternalModules(
            Action<string> auraAskHandler,
            Action<int> topicSelectId0To15,
            Action castStartPreview,
            Action<string> castShareCode,
            Action castStop,
            ViewerParams activeViewer = null)
        {
            m_AuraAskHandler = auraAskHandler;
            m_TopicSelectHandler = topicSelectId0To15;
            m_CastStartPreview = castStartPreview;
            m_CastShareCode = castShareCode;
            m_CastStop = castStop;

            if (activeViewer != null && m_Coordinator != null)
                m_Coordinator.ApplyViewerCalibration(activeViewer);
        }

        /// <summary>
        /// Single entry point for Business 10 AuraHands.Intent stream (API 0.2).
        /// </summary>
        public bool OnHandIntent(Intent intent, Camera viewerCamera = null)
        {
            UpdateHandBadge(intent.phase, intent.kind);

            if (m_WebViewInputRelay != null && m_WebViewInputRelay.HandleContentIntent(intent))
                return true;
            if (m_ChemistryLab != null && m_Coordinator != null && m_Coordinator.CurrentRoom == Mr01RoomType.Chemistry && m_ChemistryLab.HandleHandIntent(intent))
                return true;
            if (m_BiologyLab != null && m_Coordinator != null && m_Coordinator.CurrentRoom == Mr01RoomType.Biology && m_BiologyLab.HandleHandIntent(intent))
                return true;
            if (m_Coordinator != null && m_Coordinator.DispatchHandIntent(intent, viewerCamera))
                return true;

            return false;
        }

        /// <summary>
        /// Entry point for Business 01 AURA runtime state updates (8 states A01..A08).
        /// </summary>
        public void ApplyAuraRuntimeState(Mr01AuraVisualState state, string subtitle = null)
        {
            m_Coordinator?.SetAuraState(state);
            if (m_AuraPanelAdapter != null && !string.IsNullOrEmpty(subtitle))
                m_AuraPanelAdapter.SetText("TxtAuraStatus", subtitle);
        }

        void BindAllExistingPrefabs()
        {
            if (m_PrefabsBound) return;
            // The mounted shell already owns the button actions. Never stack anonymous listeners on it.
            bool clear = !m_PreserveExistingButtonListeners;
            if(!clear && (m_HomeHubAdapter || m_DockAdapter))m_PrefabsBound=true;

            if (m_HomeHubAdapter != null && clear)
            {
                m_HomeHubAdapter.BindButton("Gate_Learning", () =>
                {
                    m_Coordinator?.NavigateTo(Mr01ScreenId.H04, Mr01RoomType.Lobby);
                    if (!m_PreserveExistingButtonListeners) m_ActionLearning?.Invoke();
                }, clear);
                m_HomeHubAdapter.BindButton("Gate_Practice", () =>
                {
                    m_Coordinator?.NavigateTo(Mr01ScreenId.H06, Mr01RoomType.Lobby);
                    if (!m_PreserveExistingButtonListeners) m_ActionPractice?.Invoke();
                }, clear);
                m_HomeHubAdapter.BindButton("Gate_Apps", () =>
                {
                    if (!m_PreserveExistingButtonListeners) OpenAppsGroup();
                    else m_Coordinator?.NavigateTo(Mr01ScreenId.U01, Mr01RoomType.Lobby);
                }, clear);
                m_HomeHubAdapter.BindButton("Gate_System", () =>
                {
                    m_Coordinator?.NavigateTo(Mr01ScreenId.U03, Mr01RoomType.SystemSettings);
                    if (!m_PreserveExistingButtonListeners) m_ActionSystem?.Invoke();
                }, clear);
                m_HomeHubAdapter.BindButton("BtnClassroomCast", () =>
                {
                    if (!m_PreserveExistingButtonListeners)
                    {
                        if (m_CastPanelAdapter) OpenCastGroup();
                        else if (m_ActionCast != null) m_ActionCast();
                        else m_Coordinator?.RequestClassroomCast("Open");
                    }
                    else m_Coordinator?.NavigateTo(Mr01ScreenId.P01, Mr01RoomType.ClassroomCast);
                }, clear);
                m_HomeHubAdapter.BindButton("BtnContinueLesson", () =>
                {
                    if (!m_PreserveExistingButtonListeners) m_ActionContinue?.Invoke();
                }, clear);
                m_PrefabsBound = true;
            }

            if (m_DockAdapter != null && clear)
            {
                m_DockAdapter.BindButton("Dock_Home", () =>
                {
                    m_Coordinator?.NavigateTo(Mr01ScreenId.H03, Mr01RoomType.Lobby);
                    if (!m_PreserveExistingButtonListeners) m_ActionHome?.Invoke();
                }, clear);
                m_DockAdapter.BindButton("Dock_Library", () =>
                {
                    m_Coordinator?.NavigateTo(Mr01ScreenId.U03, Mr01RoomType.SystemSettings);
                    if (!m_PreserveExistingButtonListeners) m_ActionLibrary?.Invoke();
                }, clear);
                m_DockAdapter.BindButton("Dock_Aura", () =>
                {
                    if (!m_PreserveExistingButtonListeners) ToggleAuraPanel();
                    else m_Coordinator?.NavigateTo(Mr01ScreenId.A01, Mr01RoomType.Aura);
                }, clear);
                m_DockAdapter.BindButton("Dock_Cast", () =>
                {
                    if (!m_PreserveExistingButtonListeners)
                    {
                        if (m_CastPanelAdapter) OpenCastGroup();
                        else if (m_ActionCast != null) m_ActionCast();
                        else m_Coordinator?.RequestClassroomCast("Open");
                    }
                    else m_Coordinator?.NavigateTo(Mr01ScreenId.P01, Mr01RoomType.ClassroomCast);
                }, clear);
                m_DockAdapter.BindButton("Dock_Settings", () =>
                {
                    m_Coordinator?.NavigateTo(Mr01ScreenId.U03, Mr01RoomType.SystemSettings);
                    if (!m_PreserveExistingButtonListeners) m_ActionSystem?.Invoke();
                }, clear);
                m_PrefabsBound = true;
            }

            if (m_CastPanelAdapter != null)
            {
                EnsureCastWired();
                m_PrefabsBound = true;
            }

            if (m_AppsHubAdapter != null)
            {
                EnsureAppsWired();
                m_PrefabsBound = true;
            }
        }

        void EnsureCastWired()
        {
            if (!m_CastPanelAdapter) return;
            m_CastController = m_CastPanelAdapter.GetComponent<Mr01CastPanelController>();
            if (!m_CastController) m_CastController = m_CastPanelAdapter.gameObject.AddComponent<Mr01CastPanelController>();
            m_CastController.Initialize();
        }

        void EnsureAppsWired()
        {
            if (!m_AppsHubAdapter) return;
            if (!m_FloatingAppHost)
                m_FloatingAppHost = m_AppsHubAdapter.GetComponent<Mr01FloatingAppHost>() ?? m_AppsHubAdapter.gameObject.AddComponent<Mr01FloatingAppHost>();
            if (!m_WebViewInputRelay)
                m_WebViewInputRelay = m_FloatingAppHost.GetComponent<Mr01WebViewInputRelay>() ?? m_FloatingAppHost.gameObject.AddComponent<Mr01WebViewInputRelay>();
            if (m_Coordinator)
                m_Coordinator.RegisterWindow(m_FloatingAppHost.GetComponent<Mr01FloatingWindowManipulator>());
            m_AppController = m_AppsHubAdapter.GetComponent<Mr01AppPanelController>();
            if (!m_AppController) m_AppController = m_AppsHubAdapter.gameObject.AddComponent<Mr01AppPanelController>();
            m_AppController.Initialize(m_FloatingAppHost, CloseAppsGroup);
        }

        void WireCoordinatorEvents()
        {
            if (m_Coordinator == null || m_CoordinatorWired) return;
            m_CoordinatorWired = true;

            m_Coordinator.OnAuraExplainTopicRequested += HandleAuraExplainRequested;
            m_Coordinator.OnScreenChanged += HandleCoordinatorScreenChanged;
            m_Coordinator.OnClassroomCastCommand += HandleClassroomCastCommand;
            m_Coordinator.OnFloatingAppRequested += HandleFloatingAppRequested;
        }

        void OnDestroy() => UnwireCoordinator();
        void UnwireCoordinator()
        {
            if (m_Coordinator != null && m_CoordinatorWired)
            {
                m_Coordinator.OnAuraExplainTopicRequested -= HandleAuraExplainRequested;
                m_Coordinator.OnScreenChanged -= HandleCoordinatorScreenChanged;
                m_Coordinator.OnClassroomCastCommand -= HandleClassroomCastCommand;
                m_Coordinator.OnFloatingAppRequested -= HandleFloatingAppRequested;
            }
            m_CoordinatorWired = false;
        }

        void HandleAuraExplainRequested(string prompt) => m_AuraAskHandler?.Invoke(prompt);

        void HandleCoordinatorScreenChanged(Mr01ScreenId screen, Mr01RoomType _)
        {
            if(screen==Mr01ScreenId.U01 || screen==Mr01ScreenId.U02 || screen==Mr01ScreenId.U05)return;
            if (m_AppsHubAdapter && m_AppsHubAdapter.gameObject.activeSelf)
                m_AppsHubAdapter.gameObject.SetActive(false);
        }

        void HandleClassroomCastCommand(string cmd)
        {
            if (cmd == "Stop")
            {
                if (m_CastController) m_CastController.Stop();
                else if (m_CastStop != null) m_CastStop();
                else I10Classroom.Relay?.Stop();
                return;
            }
            // A voice/navigation command may open the CAST group, never
            // approve streaming or silently supply a code.
            if (m_ActionCast != null) m_ActionCast();
            else if (m_CastPanelAdapter) OpenCastGroup();
            m_Coordinator?.NavigateTo(Mr01ScreenId.P01, Mr01RoomType.ClassroomCast);
            if (cmd == "StartPreview" && m_CastController && m_CastController.isActiveAndEnabled)
                m_CastController.OpenPreview();
        }

        void HandleFloatingAppRequested(Mr01FloatingAppType app, string target)
        {
            OpenAppsGroup();
            var active=FloatingAppHost;
            if(!active)return;
            active.gameObject.SetActive(true);
            switch (app)
            {
                case Mr01FloatingAppType.YouTube:    active.OpenYouTube(target); break;
                case Mr01FloatingAppType.PdfReader:  if (!active.OpenPdf(target)) active.OpenPdfPicker(); break;
                case Mr01FloatingAppType.WebBrowser: active.OpenBrowser(target); break;
            }
        }

        void UpdateHandBadge(Phase phase, Gesture kind)
        {
            if (m_Coordinator == null) return;
            if (phase == Phase.Cancel) { m_Coordinator.SetHandVisualState(GeminiMr01UiAdapter.HandVisualState.Lost); return; }
            if (phase == Phase.End)    { m_Coordinator.SetHandVisualState(GeminiMr01UiAdapter.HandVisualState.None); return; }

            switch (kind)
            {
                case Gesture.Hover:
                case Gesture.Point:
                    m_Coordinator.SetHandVisualState(GeminiMr01UiAdapter.HandVisualState.Hover); break;
                case Gesture.Tap:
                case Gesture.DoubleTap:
                    m_Coordinator.SetHandVisualState(GeminiMr01UiAdapter.HandVisualState.Select); break;
                case Gesture.Grab:
                case Gesture.Drag:
                case Gesture.Transform:
                case Gesture.Twist:
                case Gesture.Enlarge:
                case Gesture.Shrink:
                case Gesture.Resize:
                    m_Coordinator.SetHandVisualState(GeminiMr01UiAdapter.HandVisualState.Grab); break;
            }
        }
    }
}
