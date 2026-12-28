using AuraHands;
using CardboardXR.Demos;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Routes H09 swipes on the live PDF surface to the existing PDF renderer.
    /// </summary>
    [RequireComponent(typeof(Mr01FloatingAppHost))]
    public sealed class Mr01WebViewInputRelay : MonoBehaviour, IWindowContentInput
    {
        Mr01FloatingAppHost m_Host;

        void Awake() => m_Host = GetComponent<Mr01FloatingAppHost>();

        public bool CanNavigate => isActiveAndEnabled && m_Host && m_Host.isActiveAndEnabled &&
            m_Host.HasPdf && m_Host.ActiveApp == Mr01FloatingAppType.PdfReader;

        public bool IsNavigationSurface(GameObject graphic) => CanNavigate && m_Host.IsPdfSurface(graphic);

        public bool Navigate(Gesture gesture, float value)
        {
            if (!CanNavigate || !float.IsFinite(value) || value == 0f ||
                gesture is not (Gesture.Page or Gesture.Scroll)) return false;
            int step = (gesture == Gesture.Page ? value < 0f : value > 0f) ? 1 : -1;
            int page = m_Host.CurrentPdfPage + step;
            return page >= 0 && page < m_Host.TotalPdfPages && m_Host.RenderPdfPage(page);
        }

        public bool HandleContentIntent(Intent intent)
        {
            if (!CanNavigate || intent.phase != Phase.Begin) return false;
            var window = m_Host.GetComponent<Mr01FloatingWindowManipulator>();
            if (!window || intent.targetId != window.TargetId) return false;

            return Navigate(intent.kind, intent.kind == Gesture.Page ? intent.deltaUv.X : intent.deltaUv.Y);
        }
    }
}
