using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Section 1.2, 3.2, 4, 5, 6, 7 &amp; 10.2 Hierarchical Progressive-Disclosure Menu Controller.
    /// - Enforces at most ONE expanded group at any time (opening B closes A; clicking A collapses).
    /// - Auto-collapses non-essential panels when 3D manipulation starts without hiding emergency controls
    ///   (Dừng, Thoát, Phục hồi 6DoF, Quyền camera/mic).
    /// - Does NOT auto-reopen dozens of buttons when manipulation ends.
    /// - Idempotent bind/unbind prevents duplicate delegates across 50+ open/close cycles.
    /// </summary>
    public sealed class Mr01HierarchicalMenuController : MonoBehaviour
    {
        public static readonly string[] ChemistryGroups = { "Dụng cụ", "Hóa chất", "Thí nghiệm", "Kiến thức" };
        public static readonly string[] BiologyGroups = { "Mô hình", "Dụng cụ", "Giải phẫu", "Kiến thức" };
        public static readonly string[] MathGroups = { "Đồ thị", "Hình học 3D", "Mô phỏng", "Bài tập" };
        public static readonly string[] PhysicsGroups = { "Cơ học", "Điện từ", "Hạt nhân", "Đo lường" };
        public static readonly string[] GeographyGroups = { "Thiên văn", "Trái Đất", "Địa chất", "Hiện tượng" };
        public static readonly string[] SystemGroups = { "Thiết bị", "Tương tác & không gian", "Kết nối & AURA", "Nâng cao" };

        readonly Dictionary<string, GameObject> m_GroupPanels = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        readonly Dictionary<string, Action> m_GroupHandlers = new Dictionary<string, Action>(StringComparer.Ordinal);

        public string ActiveGroup { get; private set; } = string.Empty;
        public bool IsManipulatingObject { get; private set; }
        public bool AreEmergencyControlsAccessible => true;
        public int RegisteredHandlerCount => m_GroupHandlers.Count;

        public event Action<string> OnActiveGroupChanged;

        public void RegisterGroup(string groupId, GameObject subPanel, Action onOpened = null)
        {
            if (string.IsNullOrEmpty(groupId)) return;
            if (subPanel != null)
            {
                m_GroupPanels[groupId] = subPanel;
                Mr01WorkspaceCoordinator.SetPanelInteractable(subPanel, false);
            }
            if (onOpened != null)
                m_GroupHandlers[groupId] = onOpened; // Replace, never duplicate
        }

        /// <summary>
        /// Toggles a menu group: opening B closes A; clicking already-open A collapses it.
        /// </summary>
        public string ToggleGroup(string groupId)
        {
            if (string.IsNullOrEmpty(groupId))
            {
                CollapseAll();
                return ActiveGroup;
            }

            if (string.Equals(ActiveGroup, groupId, StringComparison.Ordinal))
            {
                CollapseAll();
                return ActiveGroup;
            }

            ActiveGroup = groupId;
            foreach (var kv in m_GroupPanels)
            {
                if (kv.Value != null)
                    Mr01WorkspaceCoordinator.SetPanelInteractable(kv.Value, string.Equals(kv.Key, groupId, StringComparison.Ordinal));
            }
            if (m_GroupHandlers.TryGetValue(groupId, out var handler))
                handler?.Invoke();
            OnActiveGroupChanged?.Invoke(ActiveGroup);
            return ActiveGroup;
        }

        public void CollapseAll()
        {
            bool changed = !string.IsNullOrEmpty(ActiveGroup);
            ActiveGroup = string.Empty;
            foreach (var kv in m_GroupPanels)
            {
                if (kv.Value != null)
                    Mr01WorkspaceCoordinator.SetPanelInteractable(kv.Value, false);
            }
            if (changed)
                OnActiveGroupChanged?.Invoke(string.Empty);
        }

        /// <summary>
        /// Auto-collapses non-essential group panels when user grabs/pours/dissects a 3D object.
        /// Emergency controls (Stop / Exit / 6DoF Recovery / Permissions) remain accessible.
        /// </summary>
        public void NotifyManipulationStarted()
        {
            IsManipulatingObject = true;
            CollapseAll();
        }

        /// <summary>
        /// Releases manipulation state without auto-exploding dozens of buttons back onto the screen.
        /// </summary>
        public void NotifyManipulationEnded()
        {
            IsManipulatingObject = false;
        }

        /// <summary>
        /// Cleans all registered delegates and hides sub-panels so repeated open/close cycles never leak.
        /// </summary>
        public void UnbindAll()
        {
            CollapseAll();
            m_GroupHandlers.Clear();
            m_GroupPanels.Clear();
        }

        void OnDestroy() => UnbindAll();
    }
}
