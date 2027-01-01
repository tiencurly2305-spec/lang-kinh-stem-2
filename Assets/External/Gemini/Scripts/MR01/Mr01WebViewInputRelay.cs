using AuraHands;
using CardboardXR.Demos;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Only the active document or browser receives H09 content swipes.
    /// </summary>
    [RequireComponent(typeof(Mr01FloatingAppHost))]
    public sealed class Mr01WebViewInputRelay : MonoBehaviour, IWindowContentInput, IHandDocumentSurface
    {
        Mr01FloatingAppHost m_Host;

        public void SetActiveHost(Mr01FloatingAppHost host) => m_Host=host;
        void Awake() => m_Host = GetComponent<Mr01FloatingAppHost>();

        public bool CanNavigate => isActiveAndEnabled && m_Host && m_Host.isActiveAndEnabled &&
            !m_Host.Picking && (m_Host.HasWeb || m_Host.HasPdf && m_Host.ActiveApp == Mr01FloatingAppType.PdfReader);

        public bool IsNavigationSurface(GameObject graphic) => CanNavigate && (m_Host.IsPdfSurface(graphic) || m_Host.IsWebSurface(graphic));

        public long SurfaceRevision => CanNavigate ? m_Host.SurfaceRevision : 0;
        public bool TapAt(Ray ray, long revision) => CanNavigate && m_Host.TapAt(ray, revision);

        public bool Navigate(Gesture gesture, float value)
        {
            if (!CanNavigate || !float.IsFinite(value) || value == 0f ||
                gesture is not (Gesture.Page or Gesture.Scroll)) return false;
            int step = (gesture == Gesture.Page ? value < 0f : value > 0f) ? 1 : -1;
            if(m_Host.HasWeb)return m_Host.NavigateWeb(gesture == Gesture.Page ? 2*step : step);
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
