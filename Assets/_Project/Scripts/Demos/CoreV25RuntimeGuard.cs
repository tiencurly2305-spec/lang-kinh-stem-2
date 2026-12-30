using CardboardXR.Stereo;
using UnityEngine;

namespace CardboardXR.Demos
{
    /// <summary>
    /// V25 P0 Core runtime guard (zero conflict with PR #14/#17):
    /// 1. Replaces stripped/Built-in pink shaders on runtime H09 aim markers with guaranteed URP Unlit material.
    /// 2. Optional diagnostic overlay (enabled only via LaunchOptions debugOverlay=1 or DebugOverlayVisible)
    ///    showing pose provider, tracking phase, camera config/FOV, plane/anchor count, hands, and FPS.
    ///    Never captures or saves images or microphone audio.
    /// </summary>
    public sealed class CoreV25RuntimeGuard : MonoBehaviour
    {
        CoreServices m_Core;
        ArPoseSource m_ArPose;
        Material m_UrpMarkerMat;
        float m_NextMarkerScan;
        float m_FpsSmoothed = 60f;
        GUIStyle m_HudStyle;

        public bool DebugOverlayVisible { get; set; }

        public void Bind(CoreServices services)
        {
            m_Core = services;
            m_UrpMarkerMat = Resources.Load<Material>("I13/UrpMarkerUnlit");
            DebugOverlayVisible = LaunchOptions.GetInt("debugOverlay", 0) != 0;
        }

        void Update()
        {
            if (Time.unscaledDeltaTime > 1e-4f)
                m_FpsSmoothed = Mathf.Lerp(m_FpsSmoothed, 1f / Time.unscaledDeltaTime, 0.08f);

            if (m_UrpMarkerMat != null && Time.unscaledTime >= m_NextMarkerScan)
            {
                m_NextMarkerScan = Time.unscaledTime + 0.5f;
                FixMarkerShader("H09 left aim");
                FixMarkerShader("H09 right aim");
            }
        }

        void FixMarkerShader(string goName)
        {
            var go = GameObject.Find(goName);
            if (go == null) return;
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            var mat = r.sharedMaterial;
            if (mat == null || mat.shader == null ||
                mat.shader.name == "Standard" ||
                mat.shader.name.Contains("Error") ||
                mat.shader.name.Contains("InternalError"))
            {
                r.sharedMaterial = m_UrpMarkerMat;
            }
        }

        void OnGUI()
        {
            if (!DebugOverlayVisible || m_Core == null) return;
            if (m_ArPose == null) m_ArPose = FindAnyObjectByType<ArPoseSource>();
            if (m_HudStyle == null)
            {
                m_HudStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.UpperLeft,
                    fontSize = 18,
                    normal = { textColor = Color.white }
                };
            }

            string pose = m_Core.Fusion != null
                ? $"{m_Core.Fusion.CurrentMode} / {m_Core.Fusion.TrackingPhase} (AR:{m_Core.Fusion.IsArTracking} Trans:{(m_ArPose != null && m_ArPose.HasVerifiedTranslation ? $"{m_ArPose.CumulativeTranslationRangeMeters:F2}m" : "0m")})"
                : "n/a";
            string cam = m_Core.Passthrough != null
                ? $"PT:{m_Core.Passthrough.IsOn} Img:{m_Core.Passthrough.HasCameraImage} {m_Core.Passthrough.TextureResolution.x}x{m_Core.Passthrough.TextureResolution.y} FOV:{m_Core.Passthrough.HorizontalFovDegrees:F0}x{m_Core.Passthrough.VerticalFovDegrees:F0}deg Cam1x:{(m_Core.CameraMode != null ? m_Core.CameraMode.ActivePhysicalCameraId : "")}"
                : "n/a";
            string cfg = m_ArPose != null
                ? $"{m_ArPose.SelectedConfigSummary} intr:{m_ArPose.MeasuredHorizontalFovDeg:F0}x{m_ArPose.MeasuredVerticalFovDeg:F0}deg"
                : "n/a";
            string fill = m_Core.Rig != null ? $"mag:{m_Core.Rig.PassthroughFillScale:F2}x cov:{m_Core.Rig.MeasuredCameraCoverageScale:F2}" : "";
            string anchors = m_Core.Placer != null ? m_Core.Placer.GetPlaneAnchorSummary() : "n/a";
            string hands = m_Core.HandsI10 != null ? m_Core.HandsI10.Status : "n/a";

            string text = $"[STEM V25.3 6DoF] FPS:{m_FpsSmoothed:F0} {fill}\nPose: {pose}\nCam: {cam}\nAR: {cfg}\n{anchors} | Hands: {hands}";
            GUI.Box(new Rect(14, 14, 620, 128), text, m_HudStyle);
        }
    }
}
