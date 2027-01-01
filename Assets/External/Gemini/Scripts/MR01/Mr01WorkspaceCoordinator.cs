using System;
using System.Collections.Generic;
using AuraHands;
using CardboardXR.Stereo;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Authoritative real 6DoF tracking states reported by Grap Core (no 3DoF fallback, no fake states).
    /// </summary>
    public enum Mr01Tracking6DofState
    {
        WaitingCameraPermission = 0,
        Localizing = 1,
        ScanningPlanes = 2,
        ReadyToPlace = 3,
        Anchored = 4,
        TrackingLost = 5
    }

    /// <summary>
    /// API 0.2-compatible MR-01 V2 UI host coordinator.
    /// Enforces single exclusive primary panel interaction, CanvasGroup raycast blocking on hidden panels,
    /// real 6DoF spatial interaction locking on tracking loss, and independent dual-hand window routing.
    /// Video recording/saving (U04) is strictly disabled per product directive.
    /// </summary>
    public sealed class Mr01WorkspaceCoordinator : MonoBehaviour
    {
        public const bool AllowVideoRecording = false;

        [Header("Dynamic Stereo Calibration (HONOR Magic6 Pro + SC-G15)")]
        [SerializeField] Mr01DynamicSafeArea m_SafeArea;
        [SerializeField] RectTransform m_TopStatusPill;
        [SerializeField] RectTransform m_BottomDock;
        [SerializeField, Range(0f, 0.25f)] float m_SideMarginNormalized = Mr01StyleTokens.DefaultSideMarginNormalized;
        [SerializeField, Range(0f, 0.25f)] float m_TopStatusInsetNormalized = Mr01StyleTokens.DefaultTopStatusInsetNormalized;
        [SerializeField, Range(0f, 0.25f)] float m_BottomDockInsetNormalized = Mr01StyleTokens.DefaultBottomDockInsetNormalized;

        [Header("Connected MR-01 Prefab Adapters")]
        [SerializeField] GeminiMr01UiAdapter m_ActivePanelAdapter;
        [SerializeField] GeminiMr01UiAdapter m_HandDockAdapter;
        [SerializeField] GeminiMr01UiAdapter m_PalmMenuAdapter;
        [SerializeField] List<Mr01FloatingWindowManipulator> m_Windows = new List<Mr01FloatingWindowManipulator>();
        readonly List<Mr01WindowResizeCorners> m_ResizeCornerWindows = new List<Mr01WindowResizeCorners>();
        readonly List<GameObject> m_PrimaryPanels = new List<GameObject>();

        public Mr01ScreenId CurrentScreen { get; private set; } = Mr01ScreenId.H03;
        public Mr01RoomType CurrentRoom { get; private set; } = Mr01RoomType.Lobby;
        internal string AuraScope { get; private set; } = "0";
        int m_AuraScopeRevision;
        public Mr01AuraVisualState CurrentAuraState { get; private set; } = Mr01AuraVisualState.Idle;
        public Mr01Tracking6DofState Current6DofState { get; private set; } = Mr01Tracking6DofState.ReadyToPlace;
        public string Current6DofStatusText { get; private set; } = "Chờ đặt vật thể";
        public bool IsSpatialInteractionLocked =>
            Current6DofState == Mr01Tracking6DofState.WaitingCameraPermission ||
            Current6DofState == Mr01Tracking6DofState.Localizing ||
            Current6DofState == Mr01Tracking6DofState.TrackingLost;
        public GameObject ActivePrimaryPanel { get; private set; }
        public bool IsOfflineMode { get; private set; }
        public bool IsPalmMenuVisible { get; private set; }

        public event Action<Mr01ScreenId, Mr01RoomType> OnScreenChanged;
        public event Action<Mr01AuraVisualState> OnAuraVisualStateChanged;
        public event Action<Mr01Tracking6DofState, string> On6DofStateChanged;
        public event Action<string> OnClassroomCastCommand; // "StartPreview", "Share", "Stop"
        public event Action<Mr01FloatingAppType, string> OnFloatingAppRequested;
        public event Action<string> OnAuraExplainTopicRequested;

        static readonly Dictionary<Mr01RoomType, string> s_GrapAssetFolders = new Dictionary<Mr01RoomType, string>
        {
            { Mr01RoomType.Chemistry,   "Assets/External/Grap/Chemistry" },
            { Mr01RoomType.Biology,     "Assets/External/Grap/Biology" },
            { Mr01RoomType.Physics,     "Assets/External/Grap/Physics" },
            { Mr01RoomType.Mathematics, "Assets/External/Grap/Mathematics" },
            { Mr01RoomType.Geography,   "Assets/External/Grap/Geography" }
        };

        public static string Get6DofStatusLabelVi(Mr01Tracking6DofState state) => state switch
        {
            Mr01Tracking6DofState.WaitingCameraPermission => "Chờ quyền camera",
            Mr01Tracking6DofState.Localizing => "Đang định vị",
            Mr01Tracking6DofState.ScanningPlanes => "Đang quét mặt phẳng",
            Mr01Tracking6DofState.ReadyToPlace => "Chờ đặt vật thể",
            Mr01Tracking6DofState.Anchored => "Đã neo",
            Mr01Tracking6DofState.TrackingLost => "Mất định vị hoặc neo",
            _ => "Đang định vị"
        };

        /// <summary>
        /// Receives authoritative real 6DoF state from Grap Core. Cancels active spatial grabs when tracking is lost.
        /// Recovery/Stop/Exit UI controls remain accessible via PalmMenu and system buttons.
        /// </summary>
        public void Set6DofTrackingState(Mr01Tracking6DofState state, string detail = null)
        {
            string label = string.IsNullOrEmpty(detail) ? Get6DofStatusLabelVi(state) : detail;
            bool changed = Current6DofState != state || !string.Equals(Current6DofStatusText, label, StringComparison.Ordinal);
            Current6DofState = state;
            Current6DofStatusText = label;
            if (changed && IsSpatialInteractionLocked)
                CancelAllWindowManipulations();
            if (changed)
                On6DofStateChanged?.Invoke(state, label);
        }

        public static void SetPanelInteractable(GameObject panel, bool visible)
        {
            if (!panel) return;
            if (!panel.TryGetComponent<CanvasGroup>(out var group))
                group = panel.AddComponent<CanvasGroup>();
            if(!visible)
            {
                var events=UnityEngine.EventSystems.EventSystem.current;
                var selected=events ? events.currentSelectedGameObject:null;
                if(selected && selected.transform.IsChildOf(panel.transform))events.SetSelectedGameObject(null);
            }
            group.alpha = visible ? 1f : 0f;
            group.interactable = visible;
            group.blocksRaycasts = visible;
            panel.SetActive(visible);
        }

        public void RegisterPrimaryPanel(GameObject panel)
        {
            m_PrimaryPanels.RemoveAll(p => p == null);
            if (panel != null && !m_PrimaryPanels.Contains(panel))
                m_PrimaryPanels.Add(panel);
        }

        /// <summary>
        /// Guarantees only ONE primary panel receives raycasts/interaction at any moment;
        /// all other registered primary panels are hidden with CanvasGroup.blocksRaycasts = false.
        /// </summary>
        public void SetExclusivePrimaryPanel(GameObject activePanel)
        {
            m_PrimaryPanels.RemoveAll(p => p == null);
            if (activePanel != null && !m_PrimaryPanels.Contains(activePanel))
                m_PrimaryPanels.Add(activePanel);

            ActivePrimaryPanel = activePanel;
            for (int i = 0; i < m_PrimaryPanels.Count; i++)
            {
                var panel = m_PrimaryPanels[i];
                if (!panel) continue;
                bool isTarget = ReferenceEquals(panel, activePanel);
                SetPanelInteractable(panel, isTarget);
            }
        }

        public void ApplyViewerCalibration(ViewerParams viewerParams)
        {
            var effective = viewerParams ?? ViewerParams.ScG15;
            if (m_SafeArea != null)
                m_SafeArea.ApplyCalibration(effective);
            else
                ApplySafeAreaCalibration(m_SideMarginNormalized, m_TopStatusInsetNormalized, m_BottomDockInsetNormalized);
        }

        public void ApplySafeAreaCalibration(float sideMargin, float topInset, float bottomInset)
        {
            m_SideMarginNormalized = Mathf.Clamp(sideMargin, 0f, 0.25f);
            m_TopStatusInsetNormalized = Mathf.Clamp(topInset, 0f, 0.25f);
            m_BottomDockInsetNormalized = Mathf.Clamp(bottomInset, 0f, 0.25f);
            if (m_TopStatusPill != null)
            {
                m_TopStatusPill.anchorMin = new Vector2(m_SideMarginNormalized, 1f - m_TopStatusInsetNormalized - 0.06f);
                m_TopStatusPill.anchorMax = new Vector2(1f - m_SideMarginNormalized, 1f - m_TopStatusInsetNormalized);
            }
            if (m_BottomDock != null)
            {
                m_BottomDock.anchorMin = new Vector2(0.16f, m_BottomDockInsetNormalized);
                m_BottomDock.anchorMax = new Vector2(0.84f, m_BottomDockInsetNormalized + 0.085f);
            }
        }

        public void RegisterWindow(Mr01FloatingWindowManipulator window)
        {
            m_Windows.RemoveAll(w => w == null);
            if (window != null && !m_Windows.Contains(window))
                m_Windows.Add(window);
        }

        public void RegisterResizeCorners(Mr01WindowResizeCorners corners)
        {
            m_ResizeCornerWindows.RemoveAll(c => c == null);
            if (corners != null && !m_ResizeCornerWindows.Contains(corners))
                m_ResizeCornerWindows.Add(corners);
        }

        public void CancelAllWindowManipulations()
        {
            for (int i = m_Windows.Count - 1; i >= 0; i--)
            {
                var win = m_Windows[i];
                if (win == null) { m_Windows.RemoveAt(i); continue; }
                win.CancelCapture();
            }
        }

        // Only allow head-relative window gestures. Spatial lab permissions stay locked.
        bool rotationOnlyWindows;
        public void SetRotationOnlyWindows(bool ready)
        {
            if (rotationOnlyWindows == ready) return;
            rotationOnlyWindows = ready;
            CancelAllWindowManipulations();
        }

        public bool DispatchHandIntent(Intent intent, Camera viewerCamera = null)
        {
            // PalmMenu (recovery / stop / exit) remains accessible even when 6DoF spatial tracking is lost.
            if (intent.kind == Gesture.PalmMenu && intent.phase == Phase.Begin)
            {
                TogglePalmMenu(!IsPalmMenuVisible);
                return true;
            }

            // Lock spatial 3D window manipulation when 6DoF is not ready/anchored.
            if (IsSpatialInteractionLocked && !rotationOnlyWindows)
            {
                CancelAllWindowManipulations();
                return false;
            }

            if (intent.kind == Gesture.Resize)
            {
                for (int i = m_ResizeCornerWindows.Count - 1; i >= 0; i--)
                {
                    var corners = m_ResizeCornerWindows[i];
                    if (corners == null) { m_ResizeCornerWindows.RemoveAt(i); continue; }
                    if (corners.HandleResizeIntent(intent))
                        return true;
                }
                return false;
            }

            // Route independently per window/session so left and right hands can act on separate panels without crossing.
            for (int i = m_Windows.Count - 1; i >= 0; i--)
            {
                var win = m_Windows[i];
                if (win == null) { m_Windows.RemoveAt(i); continue; }
                if (!win.IsRaycastable()) continue;
                if (win.HandleIntent(intent, viewerCamera))
                    return true;
            }
            return false;
        }

        public void TogglePalmMenu(bool visible)
        {
            IsPalmMenuVisible = visible;
            if (m_PalmMenuAdapter != null)
                SetPanelInteractable(m_PalmMenuAdapter.gameObject, visible);
        }

        public void SetPalmMenuAdapter(GeminiMr01UiAdapter adapter)
        {
            TogglePalmMenu(false);
            m_PalmMenuAdapter = adapter;
            TogglePalmMenu(false);
        }

        public void NavigateTo(Mr01ScreenId screenId, Mr01RoomType room)
        {
            if (screenId == Mr01ScreenId.U04)
            {
                Debug.LogWarning("[MR-01] Screen U04 (video recording) is disabled per product directive.");
                return;
            }
            if (!Mr01ScreenCatalog.TryGet(screenId,out var spec) || spec.Disabled) return;
            if (CurrentRoom != room)
                CancelAllWindowManipulations();
            if (CurrentScreen != screenId || CurrentRoom != room)
                AuraScope = (++m_AuraScopeRevision).ToString(System.Globalization.CultureInfo.InvariantCulture);
            CurrentScreen = screenId;
            CurrentRoom = room;
            OnScreenChanged?.Invoke(screenId, room);
        }

        public void SetAuraState(Mr01AuraVisualState state)
        {
            CurrentAuraState = state;
            IsOfflineMode = state == Mr01AuraVisualState.Offline;
            OnAuraVisualStateChanged?.Invoke(state);
        }

        public void RequestAuraExplanation(string lessonContext)
        {
            if (!string.IsNullOrEmpty(lessonContext))
                OnAuraExplainTopicRequested?.Invoke(lessonContext);
        }

        public void SetHandVisualState(GeminiMr01UiAdapter.HandVisualState state)
        {
            if (m_HandDockAdapter != null)
                m_HandDockAdapter.SetHandVisualState(state);
        }

        public void RequestClassroomCast(string command)
        {
            if (!string.IsNullOrEmpty(command))
                OnClassroomCastCommand?.Invoke(command);
        }

        public void OpenFloatingApp(Mr01FloatingAppType appType, string targetUrlOrPath)
        {
            OnFloatingAppRequested?.Invoke(appType, targetUrlOrPath ?? string.Empty);
        }

        public static bool TryGetGrapSubjectFolder(Mr01RoomType room, out string assetFolder)
        {
            return s_GrapAssetFolders.TryGetValue(room, out assetFolder);
        }
    }
}
