using System;
using System.Collections.Generic;
using AuraHands;
using CardboardXR.Stereo;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// API 0.2-compatible MR-01 V2 UI host coordinator.
    /// Coordinates Lobby, Dock, Palm Menu, AURA (01), 5 Science Rooms referencing Grap PR #13 assets,
    /// Two-Hand UI manipulation & 28 gestures (10), Classroom Cast (08), and mandatory Floating Apps (YouTube/PDF/Browser).
    /// Video recording/saving is explicitly disabled per product directive.
    /// </summary>
    public sealed class Mr01WorkspaceCoordinator : MonoBehaviour
    {
        public const bool AllowVideoRecording = false;

        [Header("Dynamic Stereo Calibration (Magic6 Pro + Shinecon G13)")]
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

        public Mr01ScreenId CurrentScreen { get; private set; } = Mr01ScreenId.H03;
        public Mr01RoomType CurrentRoom { get; private set; } = Mr01RoomType.Lobby;
        internal string AuraScope { get; private set; } = "0";
        int m_AuraScopeRevision;
        public Mr01AuraVisualState CurrentAuraState { get; private set; } = Mr01AuraVisualState.Idle;
        public bool IsOfflineMode { get; private set; }
        public bool IsPalmMenuVisible { get; private set; }

        public event Action<Mr01ScreenId, Mr01RoomType> OnScreenChanged;
        public event Action<Mr01AuraVisualState> OnAuraVisualStateChanged;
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

        public void ApplyViewerCalibration(ViewerParams viewerParams)
        {
            if (m_SafeArea != null)
                m_SafeArea.ApplyCalibration(viewerParams);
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
                m_BottomDock.anchorMin = new Vector2(0.18f, m_BottomDockInsetNormalized);
                m_BottomDock.anchorMax = new Vector2(0.82f, m_BottomDockInsetNormalized + 0.09f);
            }
        }

        public void RegisterWindow(Mr01FloatingWindowManipulator window)
        {
            if (window != null && !m_Windows.Contains(window))
                m_Windows.Add(window);
        }

        public void RegisterResizeCorners(Mr01WindowResizeCorners corners)
        {
            m_ResizeCornerWindows.RemoveAll(c => c == null);
            if (corners != null && !m_ResizeCornerWindows.Contains(corners))
                m_ResizeCornerWindows.Add(corners);
        }

        public bool DispatchHandIntent(Intent intent, Camera viewerCamera = null)
        {
            if (intent.kind == Gesture.PalmMenu && intent.phase == Phase.Begin)
            {
                TogglePalmMenu(!IsPalmMenuVisible);
                return true;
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

            for (int i = 0; i < m_Windows.Count; i++)
            {
                var win = m_Windows[i];
                if (win != null && win.HandleIntent(intent, viewerCamera))
                    return true;
            }
            return false;
        }

        public void TogglePalmMenu(bool visible)
        {
            IsPalmMenuVisible = visible;
            if (m_PalmMenuAdapter != null)
                m_PalmMenuAdapter.gameObject.SetActive(visible);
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
