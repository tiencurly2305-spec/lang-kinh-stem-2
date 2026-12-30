using System;
using System.Collections.Generic;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    public enum Mr01CabinetHandId
    {
        Left = 0,
        Right = 1
    }

    public enum Mr01CabinetItemCategory
    {
        ChemApparatus = 0,
        ChemReagent = 1,
        BioModel = 2,
        BioTool = 3
    }

    public readonly struct Mr01CabinetItemSpec
    {
        public readonly string ItemId;
        public readonly string DisplayNameVi;
        public readonly Mr01CabinetItemCategory Category;
        public readonly string CabinetSlotId;
        public readonly int MaxActiveInstances;
        public readonly bool IsSampleTemplate;

        public Mr01CabinetItemSpec(
            string itemId,
            string displayNameVi,
            Mr01CabinetItemCategory category,
            string cabinetSlotId,
            int maxActiveInstances = 1,
            bool isSampleTemplate = false)
        {
            ItemId = itemId ?? string.Empty;
            DisplayNameVi = displayNameVi ?? string.Empty;
            Category = category;
            CabinetSlotId = cabinetSlotId ?? string.Empty;
            MaxActiveInstances = Mathf.Max(1, maxActiveInstances);
            IsSampleTemplate = isSampleTemplate;
        }
    }

    /// <summary>
    /// Section 3.1 &amp; 4 MR-01 3D Cabinet Focus, Single-Tooltip &amp; Dual-Hand Inventory Controller
    /// shared by Chemistry (C01-C05) and Biology (S01-S09) free-practice rooms.
    /// - Uses stable ItemId (never prefab name) as identity.
    /// - Shows at most ONE Vietnamese tooltip for the actively pointed object; never displays
    ///   wall-of-labels across cabinets; tooltip is strictly non-raycastable.
    /// - Two hands can hover/hold two different objects independently without swapping ownership.
    /// - Holding an object suppresses unrelated hover tooltips and UI clicks for that hand.
    /// - Tracking loss, cabinet close, room switch, occlusion, or primary UI focus clears hover cleanly.
    /// - Enforces MaxActiveInstances per ItemId to prevent infinite duplication on jittering rays.
    /// </summary>
    public sealed class Mr01CabinetFocusController : MonoBehaviour
    {
        [SerializeField, Range(0f, 0.25f)] float m_HoverDebounceSeconds = 0.06f;
        [SerializeField] CanvasGroup m_TooltipCanvasGroup;

        readonly Dictionary<string, Mr01CabinetItemSpec> m_Registry = new Dictionary<string, Mr01CabinetItemSpec>(StringComparer.Ordinal);
        readonly Dictionary<string, int> m_ActiveInstanceCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<Mr01CabinetHandId, string> m_HoverByHand = new Dictionary<Mr01CabinetHandId, string>();
        readonly Dictionary<Mr01CabinetHandId, string> m_HeldByHand = new Dictionary<Mr01CabinetHandId, string>();
        readonly Dictionary<Mr01CabinetHandId, float> m_HoverChangedTime = new Dictionary<Mr01CabinetHandId, float>();

        Mr01CabinetHandId m_LastFocusHand = Mr01CabinetHandId.Right;
        bool m_IsCabinetOpen = true;
        bool m_IsPrimaryUiFocused;
        bool m_IsTrackingLocked;

        public string ActiveTooltipItemId { get; private set; } = string.Empty;
        public string ActiveTooltipLabelVi { get; private set; } = string.Empty;
        public bool IsTooltipVisible => !string.IsNullOrEmpty(ActiveTooltipItemId);
        public bool IsCabinetOpen => m_IsCabinetOpen;
        public bool IsPrimaryUiFocused => m_IsPrimaryUiFocused;
        public bool IsTrackingLocked => m_IsTrackingLocked;

        public event Action<string, string> OnTooltipChanged; // (itemId, displayNameVi)
        public event Action<Mr01CabinetHandId, string> OnItemTaken;
        public event Action<Mr01CabinetHandId, string> OnItemReturned;

        void Awake()
        {
            EnforceNonBlockingTooltip();
        }

        public void ConfigureTooltipSurface(CanvasGroup group)
        {
            m_TooltipCanvasGroup = group;
            EnforceNonBlockingTooltip();
        }

        void EnforceNonBlockingTooltip()
        {
            if (!m_TooltipCanvasGroup) return;
            m_TooltipCanvasGroup.interactable = false;
            m_TooltipCanvasGroup.blocksRaycasts = false;
            m_TooltipCanvasGroup.alpha = IsTooltipVisible ? 1f : 0f;
        }

        public void RegisterItem(Mr01CabinetItemSpec spec)
        {
            if (string.IsNullOrEmpty(spec.ItemId)) return;
            m_Registry[spec.ItemId] = spec;
            if (!m_ActiveInstanceCounts.ContainsKey(spec.ItemId))
                m_ActiveInstanceCounts[spec.ItemId] = 0;
        }

        public int GetActiveInstanceCount(string itemId)
            => !string.IsNullOrEmpty(itemId) && m_ActiveInstanceCounts.TryGetValue(itemId, out int count) ? count : 0;

        public string GetHoveredItemId(Mr01CabinetHandId hand)
            => m_HoverByHand.TryGetValue(hand, out var id) ? id : string.Empty;

        public string GetHeldItemId(Mr01CabinetHandId hand)
            => m_HeldByHand.TryGetValue(hand, out var id) ? id : string.Empty;

        public bool IsHandHolding(Mr01CabinetHandId hand) => !string.IsNullOrEmpty(GetHeldItemId(hand));

        public void SetPrimaryUiFocused(bool focused)
        {
            m_IsPrimaryUiFocused = focused;
            if (focused) ClearAllHover();
            else RecomputeActiveTooltip();
        }

        public void SetCabinetOpen(bool open)
        {
            m_IsCabinetOpen = open;
            if (!open) ClearAllHover();
            else RecomputeActiveTooltip();
        }

        public void OnTrackingLost()
        {
            m_IsTrackingLocked = true;
            ClearAllHover();
            m_HeldByHand.Clear();
        }

        public void OnTrackingRestored()
        {
            m_IsTrackingLocked = false;
            RecomputeActiveTooltip();
        }

        public void OnRoomChanged()
        {
            ClearAllHover();
            m_HeldByHand.Clear();
            m_ActiveInstanceCounts.Clear();
            foreach (var id in m_Registry.Keys)
                m_ActiveInstanceCounts[id] = 0;
        }

        public void OnHandLost(Mr01CabinetHandId hand)
        {
            m_HoverByHand.Remove(hand);
            m_HeldByHand.Remove(hand);
            RecomputeActiveTooltip();
        }

        /// <summary>
        /// Updates hover state for a single hand with anti-jitter debounce, occlusion filter,
        /// and primary-UI focus guard. Guarantees at most one Vietnamese tooltip is shown.
        /// </summary>
        public void ReportHandHover(Mr01CabinetHandId hand, string itemId, bool isOccluded, float nowSeconds)
        {
            if (m_IsTrackingLocked || !m_IsCabinetOpen || m_IsPrimaryUiFocused || isOccluded || IsHandHolding(hand))
            {
                if (m_HoverByHand.Remove(hand))
                    RecomputeActiveTooltip();
                return;
            }

            if (string.IsNullOrEmpty(itemId) || !m_Registry.ContainsKey(itemId))
            {
                if (m_HoverByHand.Remove(hand))
                    RecomputeActiveTooltip();
                return;
            }

            string previous = GetHoveredItemId(hand);
            if (string.Equals(previous, itemId, StringComparison.Ordinal))
                return;

            if (m_HoverChangedTime.TryGetValue(hand, out float lastChanged) &&
                (nowSeconds - lastChanged) < m_HoverDebounceSeconds)
            {
                return;
            }

            m_HoverByHand[hand] = itemId;
            m_HoverChangedTime[hand] = nowSeconds;
            m_LastFocusHand = hand;
            RecomputeActiveTooltip();
        }

        /// <summary>
        /// Takes an item directly from the 3D cabinet with one hand. Enforces MaxActiveInstances
        /// and ensures two hands can hold two different items independently without cross-over.
        /// </summary>
        public bool TryTakeFromCabinet(Mr01CabinetHandId hand, string itemId)
        {
            if (m_IsTrackingLocked || !m_IsCabinetOpen || m_IsPrimaryUiFocused) return false;
            if (IsHandHolding(hand)) return false;
            if (string.IsNullOrEmpty(itemId) || !m_Registry.TryGetValue(itemId, out var spec)) return false;

            int active = GetActiveInstanceCount(itemId);
            if (active >= spec.MaxActiveInstances) return false;

            m_ActiveInstanceCounts[itemId] = active + 1;
            m_HeldByHand[hand] = itemId;
            m_HoverByHand.Remove(hand);
            RecomputeActiveTooltip();
            OnItemTaken?.Invoke(hand, itemId);
            return true;
        }

        /// <summary>
        /// Returns the held item cleanly to its cabinet slot without duplicating inventory.
        /// </summary>
        public bool TryReturnToCabinet(Mr01CabinetHandId hand)
        {
            if (!m_HeldByHand.TryGetValue(hand, out var itemId) || string.IsNullOrEmpty(itemId))
                return false;

            m_HeldByHand.Remove(hand);
            if (m_ActiveInstanceCounts.TryGetValue(itemId, out int active))
                m_ActiveInstanceCounts[itemId] = Mathf.Max(0, active - 1);

            RecomputeActiveTooltip();
            OnItemReturned?.Invoke(hand, itemId);
            return true;
        }

        void ClearAllHover()
        {
            m_HoverByHand.Clear();
            SetTooltip(string.Empty, string.Empty);
        }

        void RecomputeActiveTooltip()
        {
            if (m_IsTrackingLocked || !m_IsCabinetOpen || m_IsPrimaryUiFocused)
            {
                SetTooltip(string.Empty, string.Empty);
                return;
            }

            Mr01CabinetHandId otherHand = m_LastFocusHand == Mr01CabinetHandId.Right
                ? Mr01CabinetHandId.Left
                : Mr01CabinetHandId.Right;

            string chosenId = string.Empty;
            if (!IsHandHolding(m_LastFocusHand) && m_HoverByHand.TryGetValue(m_LastFocusHand, out var primary) && !string.IsNullOrEmpty(primary))
                chosenId = primary;
            else if (!IsHandHolding(otherHand) && m_HoverByHand.TryGetValue(otherHand, out var secondary) && !string.IsNullOrEmpty(secondary))
                chosenId = secondary;

            if (string.IsNullOrEmpty(chosenId) || !m_Registry.TryGetValue(chosenId, out var spec))
            {
                SetTooltip(string.Empty, string.Empty);
                return;
            }

            SetTooltip(spec.ItemId, spec.DisplayNameVi);
        }

        void SetTooltip(string itemId, string labelVi)
        {
            bool changed = !string.Equals(ActiveTooltipItemId, itemId, StringComparison.Ordinal) ||
                           !string.Equals(ActiveTooltipLabelVi, labelVi, StringComparison.Ordinal);
            ActiveTooltipItemId = itemId;
            ActiveTooltipLabelVi = labelVi;
            EnforceNonBlockingTooltip();
            if (changed)
                OnTooltipChanged?.Invoke(ActiveTooltipItemId, ActiveTooltipLabelVi);
        }
    }
}
