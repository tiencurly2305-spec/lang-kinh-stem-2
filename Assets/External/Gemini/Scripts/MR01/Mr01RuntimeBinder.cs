using System;
using System.Linq;
using CardboardXR.Demos;
using TMPro;
using AuraHands;
using CardboardXR.Stereo;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// End-to-end runtime binder for MR-01 V2 UI prefabs, 5 science rooms, and mandatory Floating Apps (YouTube/PDF/Browser).
    /// Connects cleanly via API 0.2 delegates/events to:
    /// - Business 10 (AuraHands.Intent + two-hand window & lab physics)
    /// - Business 01 (AURA 8 visual states + voice/topic IDs 0..15)
    /// - Business 08 (II10Classroom: StartPreview, Share(code), Stop)
    /// - Grap PR #13 (51 models in Assets/External/Grap/{Geography,Chemistry,Biology,Physics,Mathematics})
    /// Zero edits to Core, Scenes, LessonPanel, or other teams' assemblies.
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

        // External module hooks (wired by Plus/Integration host per API 0.2)
        Action<string> m_AuraAskHandler;
        Action<int> m_TopicSelectHandler;
        Action m_CastStartPreview;
        Action<string> m_CastShareCode;
        Action m_CastStop;
        Mr01CastPanelController m_CastController;
        Mr01AppPanelController m_AppController;
        bool m_PrefabsBound;
        bool m_CoordinatorWired;
        bool m_AuraWired;

        public Mr01WorkspaceCoordinator Coordinator => m_Coordinator;
        public GeminiMr01UiAdapter HomeHubAdapter => m_HomeHubAdapter;
        public GeminiMr01UiAdapter DockAdapter => m_DockAdapter;
        public GeminiMr01UiAdapter AuraPanelAdapter => m_AuraPanelAdapter;

        /// <summary>
        /// V25.1 runtime configuration for dynamically mounted Mr01LiveShellHost (QA #7 / #5):
        /// assigns coordinator & discovered UI prefab adapters so Awake-only serialized fields are never null.
        /// </summary>
        public void ConfigureRuntime(
            Mr01WorkspaceCoordinator coordinator,
            GeminiMr01UiAdapter homeHub = null,
            GeminiMr01UiAdapter dock = null,
            GeminiMr01UiAdapter auraPanel = null,
            GeminiMr01UiAdapter castPanel = null,
            GeminiMr01UiAdapter appsHub = null)
        {
            if (coordinator != null) m_Coordinator = coordinator;
            if (homeHub != null) m_HomeHubAdapter = homeHub;
            if (dock != null) m_DockAdapter = dock;
            if (auraPanel != null) m_AuraPanelAdapter = auraPanel;
            if (castPanel != null) m_CastPanelAdapter = castPanel;
            if (appsHub != null) m_AppsHubAdapter = appsHub;

            if (!m_PrefabsBound && (m_HomeHubAdapter || m_DockAdapter || m_CastPanelAdapter || m_AppsHubAdapter))
                BindAllExistingPrefabs();
            if (!m_CoordinatorWired && m_Coordinator)
                WireCoordinatorEvents();
            if (!m_AuraWired && WireAuraPanel())
                CloseAuraPanel();
        }

        // Called by the shared shell when the single Apps group is opened.
        public void OpenAppsGroup()
        {
            if (!m_AppsHubAdapter) return;
            if (m_HomeHubAdapter && m_HomeHubAdapter != m_AppsHubAdapter)
                m_HomeHubAdapter.gameObject.SetActive(false);
            m_AppsHubAdapter.gameObject.SetActive(true);
        }

        void CloseAppsGroup()
        {
            if (m_AppsHubAdapter) m_AppsHubAdapter.gameObject.SetActive(false);
            if (m_Coordinator && m_HomeHubAdapter)
                m_Coordinator.NavigateTo(Mr01ScreenId.H03, Mr01RoomType.Lobby);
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
            if (!m_Coordinator || !m_AuraPanelAdapter || !(m_AuraPanelAdapter.transform is RectTransform panel))
                return false;
            var output = panel.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(label => label.name == "SubtitleText");
            m_AuraWired = output && AuraCards.BindPanel(panel, output, -138f, ApplyAuraPanelState,
                OpenAuraMedia, m_AllowAuraSupplement, OpenAuraRoom,
                () => $"{m_Coordinator.CurrentRoom}/{m_Coordinator.CurrentScreen}", buttonWidth: 105f,
                close: CloseAuraPanel);
            return m_AuraWired;
        }

        public void ToggleAuraPanel()
        {
            if (m_AuraWired && m_AuraPanelAdapter)
            {
                m_AuraPanelAdapter.gameObject.SetActive(!m_AuraPanelAdapter.gameObject.activeSelf);
                return;
            }
            UnityEngine.Object.FindAnyObjectByType<MrHome>()?.OpenAuraWorkspace();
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

        bool OpenAuraRoom(string id)
        {
            bool math = id == "math";
            if (!math && id != "geography") return false;
            var destination = math ? m_MathematicsRoomRoot : m_GeographyRoomRoot;
            if (!destination || !m_Coordinator || !m_StemSimulation) return false;
            destination.SetActive(true);
            if (!destination.activeInHierarchy) return false;
            var previous = math ? m_GeographyRoomRoot : m_MathematicsRoomRoot;
            if (previous && previous != destination) previous.SetActive(false);
            m_Coordinator.NavigateTo(math ? Mr01ScreenId.T01 : Mr01ScreenId.K03,
                math ? Mr01RoomType.Mathematics : Mr01RoomType.Geography);
            return true;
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
            if (m_HomeHubAdapter != null)
            {
                m_HomeHubAdapter.BindButton("Gate_Learning", () => m_Coordinator?.NavigateTo(Mr01ScreenId.H04, Mr01RoomType.Lobby));
                m_HomeHubAdapter.BindButton("Gate_Practice", () => m_Coordinator?.NavigateTo(Mr01ScreenId.H06, Mr01RoomType.Lobby));
                m_HomeHubAdapter.BindButton("Gate_Apps",     OpenAppsGroup);
                m_HomeHubAdapter.BindButton("Gate_System",   () => m_Coordinator?.NavigateTo(Mr01ScreenId.U01, Mr01RoomType.SystemSettings));
                m_HomeHubAdapter.BindButton("BtnClassroomCast", () => m_Coordinator?.RequestClassroomCast("Open"));
                m_HomeHubAdapter.BindButton("BtnContinueLesson", () => { m_TopicSelectHandler?.Invoke(5); m_Coordinator?.NavigateTo(Mr01ScreenId.S02, Mr01RoomType.Biology); });
                m_PrefabsBound = true;
            }

            if (m_DockAdapter != null)
            {
                m_DockAdapter.BindButton("Dock_Home",     () => m_Coordinator?.NavigateTo(Mr01ScreenId.H03, Mr01RoomType.Lobby));
                m_DockAdapter.BindButton("Dock_Library",  () => m_Coordinator?.NavigateTo(Mr01ScreenId.U02, Mr01RoomType.SystemSettings));
                m_DockAdapter.BindButton("Dock_Aura",     ToggleAuraPanel);
                m_DockAdapter.BindButton("Dock_Cast",     () => m_Coordinator?.NavigateTo(Mr01ScreenId.P01, Mr01RoomType.ClassroomCast));
                m_DockAdapter.BindButton("Dock_Settings", () => m_Coordinator?.NavigateTo(Mr01ScreenId.U01, Mr01RoomType.SystemSettings));
                m_PrefabsBound = true;
            }

            if (m_CastPanelAdapter != null)
            {
                m_CastController = m_CastPanelAdapter.GetComponent<Mr01CastPanelController>();
                if (!m_CastController) m_CastController = m_CastPanelAdapter.gameObject.AddComponent<Mr01CastPanelController>();
                m_CastController.Initialize();
                m_PrefabsBound = true;
            }

            if (m_AppsHubAdapter != null)
            {
                if (!m_FloatingAppHost) m_FloatingAppHost = m_AppsHubAdapter.gameObject.AddComponent<Mr01FloatingAppHost>();
                if (!m_WebViewInputRelay) m_WebViewInputRelay = m_FloatingAppHost.GetComponent<Mr01WebViewInputRelay>();
                if (!m_WebViewInputRelay) m_WebViewInputRelay = m_FloatingAppHost.gameObject.AddComponent<Mr01WebViewInputRelay>();
                if (m_Coordinator) m_Coordinator.RegisterWindow(m_FloatingAppHost.GetComponent<Mr01FloatingWindowManipulator>());
                m_AppController = m_AppsHubAdapter.GetComponent<Mr01AppPanelController>();
                if (!m_AppController) m_AppController = m_AppsHubAdapter.gameObject.AddComponent<Mr01AppPanelController>();
                m_AppController.Initialize(m_FloatingAppHost, CloseAppsGroup);
                m_PrefabsBound = true;
            }
        }

        void WireCoordinatorEvents()
        {
            if (m_Coordinator == null || m_CoordinatorWired) return;
            m_CoordinatorWired = true;

            m_Coordinator.OnAuraExplainTopicRequested += prompt => m_AuraAskHandler?.Invoke(prompt);
            m_Coordinator.OnScreenChanged += (_, __) =>
            {
                if (m_AppsHubAdapter && m_AppsHubAdapter.gameObject.activeSelf)
                    m_AppsHubAdapter.gameObject.SetActive(false);
            };
            m_Coordinator.OnClassroomCastCommand += cmd =>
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
                m_Coordinator.NavigateTo(Mr01ScreenId.P01, Mr01RoomType.ClassroomCast);
                if (cmd == "StartPreview" && m_CastController && m_CastController.isActiveAndEnabled)
                    m_CastController.OpenPreview();
            };
            m_Coordinator.OnFloatingAppRequested += (app, target) =>
            {
                if (m_FloatingAppHost == null) return;
                OpenAppsGroup();
                m_FloatingAppHost.gameObject.SetActive(true);
                switch (app)
                {
                    case Mr01FloatingAppType.YouTube:    m_FloatingAppHost.OpenYouTube(target); break;
                    case Mr01FloatingAppType.PdfReader:  if (!m_FloatingAppHost.OpenPdf(target)) m_FloatingAppHost.OpenPdfPicker(); break;
                    case Mr01FloatingAppType.WebBrowser: m_FloatingAppHost.OpenBrowser(target); break;
                }
            };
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
