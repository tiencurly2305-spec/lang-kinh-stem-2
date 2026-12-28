using AuraHands;
using CardboardXR.Demos;
using CardboardXR.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Attached to each explicit window resize corner (ResizeCorner_BL / ResizeCorner_BR) so
    /// Business 10's I10HandHost can identify distinct corner IDs under a shared ParentWindowId
    /// with Ability.Corner and switch Context.Mode = Mode.Window for Gesture 26 (Resize).
    /// </summary>
    public sealed class Mr01WindowCornerHandle : MonoBehaviour, IWindowCornerInput
    {
        public GameObject WindowRoot => Owner ? Owner.gameObject : null;
        public bool ApplyResize(Intent intent) => Owner && Owner.HandleResizeIntent(intent);
        public void CancelResize() { if (Owner) Owner.CancelResizeSession(); }
        public Mr01WindowResizeCorners Owner { get; private set; }
        public string ParentWindowId => Owner != null ? Owner.ParentWindowId : string.Empty;
        public string CornerId { get; private set; } = string.Empty;
        public bool IsBottomLeft { get; private set; }
        public Ability HandAbility => Ability.Corner;
        public bool IsEligibleForTwoHandResize =>
            Owner != null && Owner.isActiveAndEnabled && !Owner.IsPinned && isActiveAndEnabled && gameObject.activeInHierarchy;

        internal void Bind(Mr01WindowResizeCorners owner, string cornerId, bool isBottomLeft)
        {
            Owner = owner;
            CornerId = cornerId ?? string.Empty;
            IsBottomLeft = isBottomLeft;
        }
    }

    /// <summary>
    /// Explicit bottom-left and bottom-right resize corners (Gesture 26 Resize) cooperating with
    /// Business 10's single MrWindowDrag and AuraHands.HandPipeline (Mode.Window + Ability.Corner).
    /// - Shared clamp aligned with Business 10 PR #23: [0.55x, 1.80x] of AuthoredScale.
    /// - Distinct corner IDs (<ParentId>::CornerBL / <ParentId>::CornerBR) sharing ParentWindowId.
    /// - Handles real AuraHands.Intent (Gesture.Resize, Mode.Window, Begin/Update/End/Cancel).
    /// - Never adds a second drag controller, keeps inner M3Buttons unobstructed, respects pinned.
    /// </summary>
    public sealed class Mr01WindowResizeCorners : MonoBehaviour
    {
        public const string BottomLeftName = "ResizeCorner_BL";
        public const string BottomRightName = "ResizeCorner_BR";
        // Aligned with Business 10 PR #23 window scale limits (0.55x .. 1.80x AuthoredScale).
        public const float MinScaleMultiplier = 0.55f;
        public const float MaxScaleMultiplier = 1.80f;

        RectTransform m_Window;
        CoreServices m_Core;
        Vector3 m_AuthoredScale = Vector3.one;
        bool m_Pinned;
        GameObject m_CornerBL;
        GameObject m_CornerBR;
        Mr01WindowCornerHandle m_HandleBL;
        Mr01WindowCornerHandle m_HandleBR;

        // Active two-hand Gesture 26 session state
        string m_ActiveResizeSession, m_LastSession, m_FirstCorner;
        long m_LastSequence;
        void OnDisable() => CancelResizeSession();
        float m_ResizeStartMultiplier = 1f;
        bool m_IsResizing;

        public string ParentWindowId => m_Window != null ? $"mr01-win:{m_Window.GetEntityId()}" : string.Empty;
        public string CornerBLId => string.IsNullOrEmpty(ParentWindowId) ? string.Empty : ParentWindowId + "::CornerBL";
        public string CornerBRId => string.IsNullOrEmpty(ParentWindowId) ? string.Empty : ParentWindowId + "::CornerBR";
        public Vector3 AuthoredScale => m_AuthoredScale;
        public bool IsPinned => m_Pinned;
        public bool IsResizing => m_IsResizing;
        public GameObject CornerBL => m_CornerBL;
        public GameObject CornerBR => m_CornerBR;
        public Mr01WindowCornerHandle HandleBL => m_HandleBL;
        public Mr01WindowCornerHandle HandleBR => m_HandleBR;

        public static Mr01WindowResizeCorners Attach(RectTransform window, CoreServices core, bool pinned)
        {
            if (!window) return null;
            var corners = window.GetComponent<Mr01WindowResizeCorners>() ?? window.gameObject.AddComponent<Mr01WindowResizeCorners>();
            corners.Configure(window, core, pinned);
            return corners;
        }

        public void Configure(RectTransform window, CoreServices core, bool pinned)
        {
            m_Window = window;
            m_Core = core;
            if (m_AuthoredScale == Vector3.one && window && window.localScale.sqrMagnitude > 1e-8f)
                m_AuthoredScale = window.localScale;
            m_Pinned = pinned;

            EnsureCorner(BottomLeftName, CornerBLId, true, new Vector2(-1f, -1f), ref m_CornerBL, ref m_HandleBL);
            EnsureCorner(BottomRightName, CornerBRId, false, new Vector2(1f, -1f), ref m_CornerBR, ref m_HandleBR);
            SetPinned(pinned);
        }

        public void SetPinned(bool pinned)
        {
            m_Pinned = pinned;
            if (pinned) CancelResizeSession();
            if (m_CornerBL) m_CornerBL.SetActive(!pinned);
            if (m_CornerBR) m_CornerBR.SetActive(!pinned);
        }

        public bool MatchesDistinctCornerPair(string targetId, string secondTargetId)
        {
            if (string.IsNullOrEmpty(targetId) || string.IsNullOrEmpty(secondTargetId)) return false;
            return (targetId == CornerBLId && secondTargetId == CornerBRId)
                || (targetId == CornerBRId && secondTargetId == CornerBLId);
        }

        /// <summary>
        /// Real AuraHands Gesture 26 (Resize) consumer for two-hand BL+BR corner manipulation.
        /// Accepts only Mode.Window + Gesture.Resize with both distinct corner IDs of this unpinned window.
        /// Works identically in both ARCore 6DoF and RGB fallback UI modes (no world-anchor lock).
        /// </summary>
        public bool HandleResizeIntent(Intent intent)
        {
            if (intent.kind != Gesture.Resize || intent.mode != Mode.Window || intent.hand != Side.Both ||
                string.IsNullOrEmpty(intent.session) || intent.seq <= 0 ||
                (intent.session == m_LastSession && intent.seq <= m_LastSequence) ||
                float.IsNaN(intent.value) || float.IsInfinity(intent.value))
                return false;
            if (!MatchesDistinctCornerPair(intent.targetId, intent.secondTargetId))
                return false;
            if (m_Pinned || !m_Window || !isActiveAndEnabled)
            {
                CancelResizeSession();
                return false;
            }

            if (intent.phase == Phase.Begin)
            {
                if (m_IsResizing) return false;
                m_FirstCorner = intent.targetId;
            }
            else if (!m_IsResizing || m_ActiveResizeSession != intent.session || m_FirstCorner != intent.targetId)
                return false;
            m_LastSession = intent.session;
            m_LastSequence = intent.seq;
            switch (intent.phase)
            {
                case Phase.Begin:
                    m_ActiveResizeSession = intent.session ?? string.Empty;
                    m_ResizeStartMultiplier = CurrentScaleMultiplier;
                    m_IsResizing = true;
                    if (intent.value > 0.01f)
                        TryApplyUniformScale(m_ResizeStartMultiplier * intent.value);
                    return true;

                case Phase.Update:
                    if (!m_IsResizing || !string.Equals(m_ActiveResizeSession, intent.session ?? string.Empty, System.StringComparison.Ordinal))
                        return false;
                    if (intent.value > 0.01f)
                        TryApplyUniformScale(m_ResizeStartMultiplier * intent.value);
                    return true;

                case Phase.End:
                    if (!m_IsResizing) return false;
                    if (intent.value > 0.01f)
                        TryApplyUniformScale(m_ResizeStartMultiplier * intent.value);
                    CancelResizeSession();
                    return true;

                case Phase.Cancel:
                    // Hand tracking loss / degenerate pair / direct input interrupt: stop safely without jump.
                    CancelResizeSession();
                    return true;

                default:
                    return false;
            }
        }

        public void CancelResizeSession()
        {
            m_IsResizing = false;
            m_ActiveResizeSession = null;
        }

        public bool TryApplyUniformScale(float relativeMultiplier)
        {
            if (m_Pinned || !m_Window) return false;
            float clamped = Mathf.Clamp(relativeMultiplier, MinScaleMultiplier, MaxScaleMultiplier);
            m_Window.localScale = m_AuthoredScale * clamped;
            return true;
        }

        public float CurrentScaleMultiplier
        {
            get
            {
                if (!m_Window || m_AuthoredScale.x <= 1e-6f) return 1f;
                return m_Window.localScale.x / m_AuthoredScale.x;
            }
        }

        void EnsureCorner(
            string cornerName,
            string cornerId,
            bool isBottomLeft,
            Vector2 sign,
            ref GameObject holder,
            ref Mr01WindowCornerHandle handle)
        {
            if (!m_Window) return;
            var existing = m_Window.Find(cornerName);
            if (existing)
            {
                holder = existing.gameObject;
            }
            else
            {
                var rect = m_Window.rect;
                float halfW = Mathf.Max(120f, rect.width * 0.5f);
                float halfH = Mathf.Max(80f, rect.height * 0.5f);
                // Positioned cleanly on outer bottom rim so inner M3Buttons and MrWindowDrag never overlap.
                var pos = new Vector2(sign.x * (halfW - 14f), -halfH - 6f);
                var surface = M3.Surface(cornerName, m_Window, pos, new Vector2(30f, 24f),
                    new Color32(101, 230, 234, 185), 6, true);
                holder = surface.gameObject;
                // Add thin UI BoxCollider matching corner rect for ray/hand hit tests alongside GraphicRaycaster.
                if (!holder.TryGetComponent<BoxCollider>(out var col))
                    col = holder.AddComponent<BoxCollider>();
                col.size = new Vector3(30f, 24f, 2f);
                var grip = holder.AddComponent<PointerFallbackGrip>();
                grip.Init(this, m_Window, m_Core);
            }

            if (!holder.TryGetComponent<Mr01WindowCornerHandle>(out handle))
                handle = holder.AddComponent<Mr01WindowCornerHandle>();
            handle.Bind(this, cornerId, isBottomLeft);
        }

        // Desktop/touch pointer fallback (NOT counted as two-hand Gesture 26 acceptance).
        sealed class PointerFallbackGrip : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
        {
            Mr01WindowResizeCorners m_Owner;
            RectTransform m_Window;
            CoreServices m_Core;
            Plane m_Plane;
            float m_StartDist;
            float m_StartMultiplier;
            bool m_Held;

            public void Init(Mr01WindowResizeCorners owner, RectTransform window, CoreServices core)
            {
                m_Owner = owner;
                m_Window = window;
                m_Core = core;
            }

            public void OnPointerDown(PointerEventData data)
            {
                if (!m_Owner || m_Owner.IsPinned || m_Owner.IsResizing || !m_Window || !m_Core || Pointer.current == null) return;
                m_Plane = new Plane(m_Window.forward, m_Window.position);
                if (!TryHit(out var pt)) return;
                m_StartDist = Mathf.Max(0.05f, Vector3.Distance(m_Window.position, pt));
                m_StartMultiplier = m_Owner.CurrentScaleMultiplier;
                m_Held = true;
            }

            public void OnPointerUp(PointerEventData _) => m_Held = false;

            void LateUpdate()
            {
                if (!m_Held) return;
                if (!m_Owner || m_Owner.IsPinned || m_Owner.IsResizing || !m_Window || Pointer.current == null)
                {
                    m_Held = false;
                    return;
                }
                if (!Pointer.current.press.isPressed) { m_Held = false; return; }
                if (!TryHit(out var pt)) return;
                float dist = Mathf.Max(0.05f, Vector3.Distance(m_Window.position, pt));
                m_Owner.TryApplyUniformScale(m_StartMultiplier * (dist / m_StartDist));
            }

            bool TryHit(out Vector3 point)
            {
                point = default;
                if (!m_Core || !m_Core.Rig) return false;
                var ray = m_Core.Rig.RayFromScreen(Pointer.current.position.ReadValue());
                if (!ray.HasValue || !m_Plane.Raycast(ray.Value, out var depth)) return false;
                point = ray.Value.GetPoint(Mathf.Clamp(depth, 0.5f, 4f));
                return true;
            }
        }
    }
}
