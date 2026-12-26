using CardboardXR.Stereo;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Dynamically computes MR-01 stereo safe-area insets from active CardboardXR.Stereo.ViewerParams
    /// and Screen.safeArea for HONOR Magic6 Pro + Shinecon G13 (and any future calibrated headset),
    /// without hardcoding legacy headset dimensions.
    /// </summary>
    public sealed class Mr01DynamicSafeArea : MonoBehaviour
    {
        [SerializeField] RectTransform m_TopStatusPill;
        [SerializeField] RectTransform m_BottomDock;
        [SerializeField] RectTransform m_MainContentFrame;

        [Header("Runtime Calibration Override (optional)")]
        [Range(0f, 0.20f)] [SerializeField] float m_ExtraBottomPadding = 0.02f;
        [Range(0f, 0.15f)] [SerializeField] float m_ExtraSidePadding = 0.02f;

        public ViewerParams ActiveViewer { get; private set; }
        public Rect ComputedNormalizedSafeRect { get; private set; } = new Rect(0.05f, 0.08f, 0.90f, 0.86f);

        void OnEnable()
        {
            ApplyCalibration(CreateShineconG13Magic6ProDefault());
        }

        /// <summary>
        /// Runtime default profile for HONOR Magic6 Pro + VR Shinecon G13 (4.7-7.2"),
        /// overridden automatically whenever Plus supplies a measured ViewerParams QR profile.
        /// </summary>
        public static ViewerParams CreateShineconG13Magic6ProDefault()
        {
            return new ViewerParams
            {
                vendor = "VR Shinecon",
                model = "G13 + HONOR Magic6 Pro (Runtime Calibratable)",
                screenToLensDistance = 0.045f,
                interLensDistance = 0.062f,
                leftEyeFieldOfViewAngles = new[] { 46f, 44f, 42f, 42f },
                verticalAlignment = ViewerParams.VerticalAlignment.Center,
                trayToLensDistance = 0.036f,
                distortionCoefficients = new[] { 0.34f, 0.12f },
                primaryButton = ViewerParams.ButtonType.IndirectTouch
            };
        }

        public void ApplyCalibration(ViewerParams viewer)
        {
            ActiveViewer = viewer ?? CreateShineconG13Magic6ProDefault();

            // Combine OS display cutout safeArea with stereo lens FOV edge margin
            float w = Mathf.Max(1f, Screen.width);
            float h = Mathf.Max(1f, Screen.height);
            Rect osSafe = Screen.safeArea;

            float leftOs = osSafe.xMin / w;
            float rightOs = (w - osSafe.xMax) / w;
            float bottomOs = osSafe.yMin / h;
            float topOs = (h - osSafe.yMax) / h;

            // Narrower vertical FOV or bottom-aligned tray needs slightly stronger vertical inward inset
            float bottomFov = (ActiveViewer.leftEyeFieldOfViewAngles != null && ActiveViewer.leftEyeFieldOfViewAngles.Length >= 3)
                ? ActiveViewer.leftEyeFieldOfViewAngles[2] : 40f;
            float fovFactor = Mathf.Clamp01((48f - bottomFov) / 24f);
            float trayBias = ActiveViewer.verticalAlignment == ViewerParams.VerticalAlignment.Bottom ? 0.025f : 0.01f;

            float insetLeft = Mathf.Clamp(Mathf.Max(leftOs, 0.035f) + m_ExtraSidePadding, 0.03f, 0.16f);
            float insetRight = Mathf.Clamp(Mathf.Max(rightOs, 0.035f) + m_ExtraSidePadding, 0.03f, 0.16f);
            float insetBottom = Mathf.Clamp(Mathf.Max(bottomOs, 0.055f) + fovFactor * 0.03f + trayBias + m_ExtraBottomPadding, 0.05f, 0.22f);
            float insetTop = Mathf.Clamp(Mathf.Max(topOs, 0.045f) + fovFactor * 0.015f, 0.04f, 0.16f);

            ComputedNormalizedSafeRect = new Rect(insetLeft, insetBottom, 1f - insetLeft - insetRight, 1f - insetTop - insetBottom);

            if (m_TopStatusPill != null)
            {
                m_TopStatusPill.anchorMin = new Vector2(insetLeft + 0.08f, 1f - insetTop - 0.06f);
                m_TopStatusPill.anchorMax = new Vector2(1f - insetRight - 0.08f, 1f - insetTop);
            }
            if (m_BottomDock != null)
            {
                m_BottomDock.anchorMin = new Vector2(Mathf.Max(0.16f, insetLeft + 0.10f), insetBottom);
                m_BottomDock.anchorMax = new Vector2(Mathf.Min(0.84f, 1f - insetRight - 0.10f), insetBottom + 0.09f);
            }
            if (m_MainContentFrame != null)
            {
                m_MainContentFrame.anchorMin = new Vector2(insetLeft, insetBottom + 0.10f);
                m_MainContentFrame.anchorMax = new Vector2(1f - insetRight, 1f - insetTop - 0.07f);
            }
        }
    }
}
