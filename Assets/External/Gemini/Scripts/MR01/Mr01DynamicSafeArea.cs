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
            ApplyCalibration(CreateShineconG15Magic6ProDefault());
        }

        /// <summary>
        /// Active default profile for HONOR Magic6 Pro (6.8" 2800x1280 OLED) + VR Shinecon SC-G15
        /// with custom AERO MECHA GT-04 housing, overridden whenever measured ViewerParams QR is active.
        /// </summary>
        public static ViewerParams CreateShineconG15Magic6ProDefault()
        {
            return new ViewerParams
            {
                vendor = "VR Shinecon",
                model = "SC-G15 + HONOR Magic6 Pro (AERO MECHA GT-04)",
                screenToLensDistance = 0.044f,
                interLensDistance = 0.063f,
                leftEyeFieldOfViewAngles = new[] { 48f, 45f, 44f, 44f },
                verticalAlignment = ViewerParams.VerticalAlignment.Center,
                trayToLensDistance = 0.036f,
                distortionCoefficients = new[] { 0.30f, 0.10f },
                primaryButton = ViewerParams.ButtonType.IndirectTouch
            };
        }

        public static ViewerParams CreateShineconG13Magic6ProDefault() => CreateShineconG15Magic6ProDefault();

        /// <summary>
        /// Pure testable binocular usable-area solver (P0.1 + P0.3): combines OS display cutout safeArea,
        /// optical barrel warp (k1/k2), per-eye FOV asymmetry, and camera coverage crop so UI & floating
        /// windows stay legible inside center + all 4 edges with zero clipping or model overlap.
        /// </summary>
        public static Rect ComputeUsableBinocularSafeRect(
            ViewerParams viewer,
            Rect osSafeArea,
            float screenWidth,
            float screenHeight,
            float cameraCoverageNormalized = 1f,
            float extraSidePadding = 0.02f,
            float extraBottomPadding = 0.02f)
        {
            var active = viewer ?? CreateShineconG15Magic6ProDefault();
            float w = Mathf.Max(1f, screenWidth);
            float h = Mathf.Max(1f, screenHeight);

            float leftOs = Mathf.Clamp01(osSafeArea.xMin / w);
            float rightOs = Mathf.Clamp01((w - osSafeArea.xMax) / w);
            float bottomOs = Mathf.Clamp01(osSafeArea.yMin / h);
            float topOs = Mathf.Clamp01((h - osSafeArea.yMax) / h);

            float k1 = (active.distortionCoefficients != null && active.distortionCoefficients.Length >= 1)
                ? Mathf.Max(0f, active.distortionCoefficients[0]) : 0.30f;
            float k2 = (active.distortionCoefficients != null && active.distortionCoefficients.Length >= 2)
                ? Mathf.Max(0f, active.distortionCoefficients[1]) : 0.10f;
            float warpInset = Mathf.Clamp((k1 * 0.055f) + (k2 * 0.035f), 0.015f, 0.06f);

            float bottomFov = (active.leftEyeFieldOfViewAngles != null && active.leftEyeFieldOfViewAngles.Length >= 3)
                ? active.leftEyeFieldOfViewAngles[2] : 42f;
            float fovFactor = Mathf.Clamp01((48f - bottomFov) / 24f);
            float trayBias = active.verticalAlignment == ViewerParams.VerticalAlignment.Bottom ? 0.025f : 0.01f;

            float coverage = Mathf.Clamp(cameraCoverageNormalized, 0.60f, 1.0f);
            float cropMargin = (1f - coverage) * 0.25f;

            float insetLeft = Mathf.Clamp(Mathf.Max(leftOs, 0.035f) + warpInset + extraSidePadding + cropMargin * 0.5f, 0.04f, 0.18f);
            float insetRight = Mathf.Clamp(Mathf.Max(rightOs, 0.035f) + warpInset + extraSidePadding + cropMargin * 0.5f, 0.04f, 0.18f);
            float insetBottom = Mathf.Clamp(Mathf.Max(bottomOs, 0.055f) + warpInset + fovFactor * 0.03f + trayBias + extraBottomPadding + cropMargin, 0.06f, 0.24f);
            float insetTop = Mathf.Clamp(Mathf.Max(topOs, 0.045f) + warpInset + fovFactor * 0.015f + cropMargin, 0.05f, 0.18f);

            return new Rect(insetLeft, insetBottom, 1f - insetLeft - insetRight, 1f - insetTop - insetBottom);
        }

        public void ApplyCalibration(ViewerParams viewer) => ApplyCalibration(viewer, 1f);

        public void ApplyCalibration(ViewerParams viewer, float cameraCoverageNormalized)
        {
            ActiveViewer = viewer ?? CreateShineconG15Magic6ProDefault();
            ComputedNormalizedSafeRect = ComputeUsableBinocularSafeRect(
                ActiveViewer, Screen.safeArea, Screen.width, Screen.height,
                cameraCoverageNormalized, m_ExtraSidePadding, m_ExtraBottomPadding);

            float insetLeft = ComputedNormalizedSafeRect.xMin;
            float insetRight = 1f - ComputedNormalizedSafeRect.xMax;
            float insetBottom = ComputedNormalizedSafeRect.yMin;
            float insetTop = 1f - ComputedNormalizedSafeRect.yMax;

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
