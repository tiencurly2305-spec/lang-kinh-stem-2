using AuraHands;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Translates Business 10 AuraHands.Intent (Tap, Scroll, Page) on a Floating App window
    /// into PDF page navigation or WebView scroll/tap coordinates.
    /// </summary>
    [RequireComponent(typeof(Mr01FloatingAppHost))]
    public sealed class Mr01WebViewInputRelay : MonoBehaviour
    {
        Mr01FloatingAppHost m_Host;

        void Awake() => m_Host = GetComponent<Mr01FloatingAppHost>();

        public bool HandleContentIntent(Intent intent)
        {
            if (m_Host == null || !m_Host.isActiveAndEnabled || !m_Host.HasPdf || intent.phase != Phase.Begin) return false;
            var window = m_Host.GetComponent<Mr01FloatingWindowManipulator>();
            if (!window || intent.targetId != window.TargetId) return false;

            if (m_Host.ActiveApp == Mr01FloatingAppType.PdfReader)
            {
                if (intent.kind == Gesture.Page || intent.kind == Gesture.Scroll)
                {
                    int delta = intent.deltaUv.X < 0f || intent.deltaUv.Y > 0f ? 1 : -1;
                    return m_Host.RenderPdfPage(m_Host.CurrentPdfPage + delta);
                }
            }
            return false;
        }
    }
}
