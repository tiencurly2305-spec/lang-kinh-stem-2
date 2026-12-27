using CardboardXR.Demos;
using CardboardXR.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Explicit bottom-left and bottom-right resize corners (Gesture 26 Resize + pointer drag)
    /// that cooperate with Business 10's single MrWindowDrag without creating a second drag controller.
    /// Keeps inner button hit rects unobstructed and respects the window's pinned state.
    /// </summary>
    public sealed class Mr01WindowResizeCorners : MonoBehaviour
    {
        public const string BottomLeftName = "ResizeCorner_BL";
        public const string BottomRightName = "ResizeCorner_BR";
        public const float MinScaleMultiplier = 0.65f;
        public const float MaxScaleMultiplier = 1.65f;

        RectTransform m_Window;
        CoreServices m_Core;
        Vector3 m_AuthoredScale = Vector3.one;
        bool m_Pinned;
        GameObject m_CornerBL;
        GameObject m_CornerBR;

        public Vector3 AuthoredScale => m_AuthoredScale;
        public bool IsPinned => m_Pinned;
        public GameObject CornerBL => m_CornerBL;
        public GameObject CornerBR => m_CornerBR;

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

            EnsureCorner(BottomLeftName, new Vector2(-1f, -1f), ref m_CornerBL);
            EnsureCorner(BottomRightName, new Vector2(1f, -1f), ref m_CornerBR);
            SetPinned(pinned);
        }

        public void SetPinned(bool pinned)
        {
            m_Pinned = pinned;
            if (m_CornerBL) m_CornerBL.SetActive(!pinned);
            if (m_CornerBR) m_CornerBR.SetActive(!pinned);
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

        void EnsureCorner(string cornerName, Vector2 sign, ref GameObject holder)
        {
            if (!m_Window) return;
            var existing = m_Window.Find(cornerName);
            if (existing)
            {
                holder = existing.gameObject;
                return;
            }
            var rect = m_Window.rect;
            float halfW = Mathf.Max(120f, rect.width * 0.5f);
            float halfH = Mathf.Max(80f, rect.height * 0.5f);
            // Place cleanly on outer bottom rim so inner M3Buttons are never overlapped.
            var pos = new Vector2(sign.x * (halfW - 14f), -halfH - 6f);
            var surface = M3.Surface(cornerName, m_Window, pos, new Vector2(28f, 22f),
                new Color32(101, 230, 234, 185), 6, true);
            holder = surface.gameObject;
            var grip = holder.AddComponent<CornerGrip>();
            grip.Init(this, m_Window, m_Core, sign);
        }

        sealed class CornerGrip : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
        {
            Mr01WindowResizeCorners m_Owner;
            RectTransform m_Window;
            CoreServices m_Core;
            Vector2 m_Sign;
            Plane m_Plane;
            float m_StartDist;
            float m_StartMultiplier;
            bool m_Held;

            public void Init(Mr01WindowResizeCorners owner, RectTransform window, CoreServices core, Vector2 sign)
            {
                m_Owner = owner;
                m_Window = window;
                m_Core = core;
                m_Sign = sign;
            }

            public void OnPointerDown(PointerEventData data)
            {
                if (!m_Owner || m_Owner.IsPinned || !m_Window || !m_Core || Pointer.current == null) return;
                m_Plane = new Plane(m_Window.forward, m_Window.position);
                if (!TryHit(out var pt)) return;
                m_StartDist = Mathf.Max(0.05f, Vector3.Distance(m_Window.position, pt));
                m_StartMultiplier = m_Owner.CurrentScaleMultiplier;
                m_Held = true;
            }

            public void OnPointerUp(PointerEventData _) => m_Held = false;

            void LateUpdate()
            {
                if (!m_Held || !m_Owner || m_Owner.IsPinned || !m_Window || Pointer.current == null) return;
                if (!Pointer.current.press.isPressed) { m_Held = false; return; }
                if (!TryHit(out var pt)) return;
                float dist = Mathf.Max(0.05f, Vector3.Distance(m_Window.position, pt));
                float ratio = dist / m_StartDist;
                m_Owner.TryApplyUniformScale(m_StartMultiplier * ratio);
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
