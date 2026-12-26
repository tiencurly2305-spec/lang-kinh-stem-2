using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// API 0.2-compatible MR-01 V2 UI host coordinator.
    /// Coordinates Lobby, AURA (01), 5 Science Rooms referencing Grap PR #13 assets,
    /// Two-Hand UI states (10), Classroom Cast (08), and Floating Windows (YouTube/PDF/Browser)
    /// without modifying Core, Scenes, LessonPanel, or other teams' folders.
    /// </summary>
    public sealed class Mr01WorkspaceCoordinator : MonoBehaviour
    {
        [Header("MR-01 Safe Area (Calibratable for Shinecon G13 — not locked to legacy S05/S06)")]
        [SerializeField] RectTransform m_TopStatusPill;
        [SerializeField] RectTransform m_BottomDock;
        [SerializeField] bool m_ApplySafeAreaCalibration = true;
        [SerializeField, Range(0f, 0.25f)] float m_SideMarginNormalized = Mr01StyleTokens.DefaultSideMarginNormalized;
        [SerializeField, Range(0f, 0.25f)] float m_TopStatusInsetNormalized = Mr01StyleTokens.DefaultTopStatusInsetNormalized;
        [SerializeField, Range(0f, 0.25f)] float m_BottomDockInsetNormalized = Mr01StyleTokens.DefaultBottomDockInsetNormalized;

        [Header("Connected MR-01 Prefab Adapters")]
        [SerializeField] GeminiMr01UiAdapter m_ActivePanelAdapter;
        [SerializeField] GeminiMr01UiAdapter m_HandDockAdapter;

        [Header("Floating Windows (YouTube / PDF / Browser)")]
        [Tooltip("Keep true until ChatGPT QA & Plus approve reference designs for YouTube/PDF/Browser floating windows.")]
        [SerializeField] bool m_RequireQaApprovalGate = true;
        [SerializeField] Transform m_FloatingWindowRoot;

        public Mr01ScreenId CurrentScreen { get; private set; } = Mr01ScreenId.H03;
        public Mr01RoomType CurrentRoom { get; private set; } = Mr01RoomType.Lobby;
        public Mr01AuraVisualState CurrentAuraState { get; private set; } = Mr01AuraVisualState.Idle;
        public bool IsOfflineMode { get; private set; }

        // Decoupled events for Plus / 01 / 08 / 10 runtime wiring (API 0.2 compliant)
        public event Action<Mr01ScreenId, Mr01RoomType> OnScreenChanged;
        public event Action<Mr01AuraVisualState> OnAuraVisualStateChanged;
        public event Action<string> OnClassroomCastCommand; // "StartPreview", "Share", "Stop"
        public event Action<Mr01FloatingAppType, string> OnFloatingAppRequested;

        // Read-only Grap PR #13 manifest directory mapping (never writes to Assets/External/Grap)
        static readonly Dictionary<Mr01RoomType, string> s_GrapAssetFolders = new Dictionary<Mr01RoomType, string>
        {
            { Mr01RoomType.Chemistry,   "Assets/External/Grap/Chemistry" },
            { Mr01RoomType.Biology,     "Assets/External/Grap/Biology" },
            { Mr01RoomType.Physics,     "Assets/External/Grap/Physics" },
            { Mr01RoomType.Mathematics, "Assets/External/Grap/Mathematics" },
            { Mr01RoomType.Geography,   "Assets/External/Grap/Geography" }
        };

        void Awake()
        {
            if (m_ApplySafeAreaCalibration)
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

        public void ApplyHonorMagic6ProSafeArea()
        {
            ApplySafeAreaCalibration(m_SideMarginNormalized, m_TopStatusInsetNormalized, m_BottomDockInsetNormalized);
        }

        public void NavigateTo(Mr01ScreenId screenId, Mr01RoomType room)
        {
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

        public void SetHandVisualState(GeminiMr01UiAdapter.HandVisualState state)
        {
            if (m_HandDockAdapter != null)
                m_HandDockAdapter.SetHandVisualState(state);
        }

        public void RequestClassroomCast(string command)
        {
            if (string.IsNullOrEmpty(command)) return;
            OnClassroomCastCommand?.Invoke(command);
        }

        public bool RequestFloatingApp(Mr01FloatingAppType appType, string targetUrlOrPath)
        {
            if (m_RequireQaApprovalGate)
            {
                Debug.LogWarning($"[MR-01] Floating window '{appType}' is gated pending MR-01 V2 QA approval (Issue #6).");
                return false;
            }
            OnFloatingAppRequested?.Invoke(appType, targetUrlOrPath ?? string.Empty);
            return true;
        }

        public static bool TryGetGrapSubjectFolder(Mr01RoomType room, out string assetFolder)
        {
            return s_GrapAssetFolders.TryGetValue(room, out assetFolder);
        }
    }
}
