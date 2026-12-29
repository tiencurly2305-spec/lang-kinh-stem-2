using CardboardXR.Stereo;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Dynamically computes MR-01 binocular usable safe-area insets from the single authoritative
    /// CardboardXR.Stereo.ViewerParams.ScG15 profile (owned by Grap) and Screen.safeArea.
    /// Does NOT duplicate SC-G15 optical parameters and does NOT apply secondary barrel-distortion
    /// compensation (lens warp is handled once by the stereo compositor).
    /// </summary>
    public sealed class Mr01DynamicSafeArea : MonoBehaviour
    {
        [SerializeField] RectTransform m_TopStatusPill;
        [SerializeField] RectTransform m_BottomDock;
        [SerializeField] RectTransform m_MainContentFrame;

        [Header("Runtime Comfort Padding (optional)")]
        [Range(0f, 0.15f)] [SerializeField] float m_ExtraBottomPadding = 0.015f;
        [Range(0f, 0.12f)] [SerializeField] float m_ExtraSidePadding = 0.015f;

        public ViewerParams ActiveViewer { get; private set; }
        public Rect ComputedNormalizedSafeRect { get; private set; } = new Rect(0.05f, 0.07f, 0.90f, 0.87f);

        void OnEnable()
        {
            ApplyCalibration(CreateShineconG15Magic6ProDefault());
        }

        /// <summary>
        /// Returns the single unified SC-G15 optical profile from Grap (ViewerParams.ScG15).
        /// Eliminates duplicate hardcoded SC-G15 dimensions and distortion coefficients.
        /// </summary>
        public static ViewerParams CreateShineconG15Magic6ProDefault() => ViewerParams.ScG15;

        public static ViewerParams CreateShineconG13Magic6ProDefault() => ViewerParams.ScG15;

        /// <summary>
        /// Computes the shared binocular usable safe rect from OS display cutouts (Screen.safeArea),
        /// symmetric binocular FOV overlap from ViewerParams, and camera coverage crop.
        /// Zero secondary barrel-distortion (k1/k2) warp inset is applied here.
        /// </summary>
        public static Rect ComputeUsableBinocularSafeRect(
            ViewerParams viewer,
            Rect osSafeArea,
            float screenWidth,
            float screenHeight,
            float cameraCoverageNormalized = 1f,
            float extraSidePadding = 0.015f,
            float extraBottomPadding = 0.015f)
        {
            var active = viewer ?? ViewerParams.ScG15;
            float w = Mathf.Max(1f, screenWidth);
            float h = Mathf.Max(1f, screenHeight);

            float leftOs = Mathf.Clamp01(osSafeArea.xMin / w);
            float rightOs = Mathf.Clamp01((w - osSafeArea.xMax) / w);
            float bottomOs = Mathf.Clamp01(osSafeArea.yMin / h);
            float topOs = Mathf.Clamp01((h - osSafeArea.yMax) / h);

            // Compute shared binocular FOV overlap margin (no k1/k2 double-distortion compensation).
            float leftFov = (active.leftEyeFieldOfViewAngles != null && active.leftEyeFieldOfViewAngles.Length >= 4)
                ? active.leftEyeFieldOfViewAngles[0] : 45f;
            float rightFov = (active.leftEyeFieldOfViewAngles != null && active.leftEyeFieldOfViewAngles.Length >= 4)
                ? active.leftEyeFieldOfViewAngles[1] : 45f;
            float bottomFov = (active.leftEyeFieldOfViewAngles != null && active.leftEyeFieldOfViewAngles.Length >= 4)
                ? active.leftEyeFieldOfViewAngles[2] : 45f;
            float topFov = (active.leftEyeFieldOfViewAngles != null && active.leftEyeFieldOfViewAngles.Length >= 4)
                ? active.leftEyeFieldOfViewAngles[3] : 45f;

            float horizAsymmetry = Mathf.Clamp01(Mathf.Abs(leftFov - rightFov) / Mathf.Max(1f, leftFov + rightFov));
            float vertAsymmetry = Mathf.Clamp01(Mathf.Abs(topFov - bottomFov) / Mathf.Max(1f, topFov + bottomFov));
            float binocularEdgeMargin = 0.025f + horizAsymmetry * 0.04f;
            float binocularVertMargin = 0.030f + vertAsymmetry * 0.04f;
            float trayBias = active.verticalAlignment == ViewerParams.VerticalAlignment.Bottom ? 0.020f : 0.005f;

            float coverage = Mathf.Clamp(cameraCoverageNormalized, 0.60f, 1.0f);
            float cropMargin = (1f - coverage) * 0.20f;

            float sidePad = Mathf.Clamp(extraSidePadding, 0f, 0.12f);
            float bottomPad = Mathf.Clamp(extraBottomPadding, 0f, 0.15f);

            float insetLeft = Mathf.Clamp(Mathf.Max(leftOs, binocularEdgeMargin) + sidePad + cropMargin * 0.5f, 0.04f, 0.16f);
            float insetRight = Mathf.Clamp(Mathf.Max(rightOs, binocularEdgeMargin) + sidePad + cropMargin * 0.5f, 0.04f, 0.16f);
            float insetBottom = Mathf.Clamp(Mathf.Max(bottomOs, binocularVertMargin) + trayBias + bottomPad + cropMargin, 0.05f, 0.20f);
            float insetTop = Mathf.Clamp(Mathf.Max(topOs, binocularVertMargin) + cropMargin, 0.045f, 0.16f);

            return new Rect(insetLeft, insetBottom, 1f - insetLeft - insetRight, 1f - insetTop - insetBottom);
        }

        /// <summary>
        /// Clamps a normalized anchor position so essential window controls (close/back/drag)
        /// stay strictly inside the shared binocular usable area.
        /// </summary>
        public Vector2 ClampNormalizedPoint(Vector2 normalizedPos, Vector2 halfControlSizeNormalized = default)
        {
            var r = ComputedNormalizedSafeRect;
            float minX = Mathf.Min(r.xMin + halfControlSizeNormalized.x, r.center.x);
            float maxX = Mathf.Max(r.xMax - halfControlSizeNormalized.x, r.center.x);
            float minY = Mathf.Min(r.yMin + halfControlSizeNormalized.y, r.center.y);
            float maxY = Mathf.Max(r.yMax - halfControlSizeNormalized.y, r.center.y);
            return new Vector2(Mathf.Clamp(normalizedPos.x, minX, maxX), Mathf.Clamp(normalizedPos.y, minY, maxY));
        }

        public void ApplyCalibration(ViewerParams viewer) => ApplyCalibration(viewer, 1f);

        public void ApplyCalibration(ViewerParams viewer, float cameraCoverageNormalized)
        {
            ActiveViewer = viewer ?? ViewerParams.ScG15;
            ComputedNormalizedSafeRect = ComputeUsableBinocularSafeRect(
                ActiveViewer, Screen.safeArea, Screen.width, Screen.height,
                cameraCoverageNormalized, m_ExtraSidePadding, m_ExtraBottomPadding);

            float insetLeft = ComputedNormalizedSafeRect.xMin;
            float insetRight = 1f - ComputedNormalizedSafeRect.xMax;
            float insetBottom = ComputedNormalizedSafeRect.yMin;
            float insetTop = 1f - ComputedNormalizedSafeRect.yMax;

            if (m_TopStatusPill != null)
            {
                m_TopStatusPill.anchorMin = new Vector2(insetLeft + 0.06f, 1f - insetTop - 0.06f);
                m_TopStatusPill.anchorMax = new Vector2(1f - insetRight - 0.06f, 1f - insetTop);
            }
            if (m_BottomDock != null)
            {
                m_BottomDock.anchorMin = new Vector2(Mathf.Max(0.14f, insetLeft + 0.08f), insetBottom);
                m_BottomDock.anchorMax = new Vector2(Mathf.Min(0.86f, 1f - insetRight - 0.08f), insetBottom + 0.085f);
            }
            if (m_MainContentFrame != null)
            {
                m_MainContentFrame.anchorMin = new Vector2(insetLeft, insetBottom + 0.095f);
                m_MainContentFrame.anchorMax = new Vector2(1f - insetRight, 1f - insetTop - 0.07f);
            }
        }
    }
}
