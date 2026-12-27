using System;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// Interactive MR-01 V2 simulation controller for Physics (V01-V04), Mathematics (T01-T05),
    /// and Geography/Astronomy (K03 + Grap Geography 4-layer Earth/tectonics/terrain).
    /// Drives live parametric curves, pendulum/wave physics, floating formula HUD, and AURA explanations.
    /// </summary>
    public sealed class Mr01StemSimulationController : MonoBehaviour
    {
        [Header("Bindings")]
        [SerializeField] Mr01WorkspaceCoordinator m_Coordinator;
        [SerializeField] GeminiMr01UiAdapter m_FormulaParamPanel;
        [SerializeField] LineRenderer m_ParabolaCurveRenderer;

        [Header("Math: Parabola y = a*x^2 + b*x + c (T02-T04)")]
        [SerializeField] float m_ParamA = 1.0f;
        [SerializeField] float m_ParamB = 0.0f;
        [SerializeField] float m_ParamC = 0.0f;
        [SerializeField] int m_CurveSamples = 49;

        [Header("Physics: Pendulum & Wave Parameters (V01-V04)")]
        [SerializeField] float m_PendulumLengthMeters = 1.0f;
        [SerializeField] float m_Gravity = 9.81f;
        [SerializeField] float m_WaveFrequencyHz = 2.0f;

        [Header("Geography: Earth 4-Layer Cutaway (K03 / Grap Geography)")]
        [SerializeField] GameObject m_EarthWedgeObject;
        [SerializeField] bool m_EarthCutawayOpen;

        public float ComputedPendulumPeriodSec => 2f * Mathf.PI * Mathf.Sqrt(Mathf.Max(0.05f, m_PendulumLengthMeters) / Mathf.Max(0.1f, m_Gravity));
        public string ActiveFormulaText { get; private set; } = "y = 1.00x^2 + 0.00x + 0.00";

        public event Action<string> OnFormulaUpdated;

        public void SetParabolaParameters(float a, float b, float c)
        {
            m_ParamA = Mathf.Clamp(a, -5f, 5f);
            m_ParamB = Mathf.Clamp(b, -5f, 5f);
            m_ParamC = Mathf.Clamp(c, -5f, 5f);
            UpdateParabolaCurve();
            ActiveFormulaText = $"y = {m_ParamA:F2}x^2 + {m_ParamB:F2}x + {m_ParamC:F2}";
            PushFormulaText();
            m_Coordinator?.NavigateTo(Mr01ScreenId.T04, Mr01RoomType.Mathematics);
        }

        public void SetPhysicsParameters(float pendulumLengthMeters, float waveFrequencyHz)
        {
            m_PendulumLengthMeters = Mathf.Clamp(pendulumLengthMeters, 0.2f, 3.0f);
            m_WaveFrequencyHz = Mathf.Clamp(waveFrequencyHz, 0.25f, 10.0f);
            ActiveFormulaText = $"T = 2pi*sqrt(L/g) = {ComputedPendulumPeriodSec:F2} s  |  f = {m_WaveFrequencyHz:F2} Hz";
            PushFormulaText();
            m_Coordinator?.NavigateTo(Mr01ScreenId.V02, Mr01RoomType.Physics);
        }

        public void SetGeographyEarthCutaway(bool openWedge)
        {
            m_EarthCutawayOpen = openWedge;
            if (m_EarthWedgeObject != null)
                m_EarthWedgeObject.SetActive(!openWedge);
            ActiveFormulaText = openWedge
                ? "Cấu trúc Trái Đất: Vỏ -> Manti -> Lõi ngoài -> Lõi trong (Grap PR #13)"
                : "Quả địa cầu toàn phần & Mảng kiến tạo (Grap PR #13)";
            PushFormulaText();
            m_Coordinator?.NavigateTo(Mr01ScreenId.K03, Mr01RoomType.Geography);
        }

        public void AskAuraToExplainActiveSimulation()
        {
            m_Coordinator?.RequestAuraExplanation($"Giải thích trực quan mô phỏng hiện tại: {ActiveFormulaText}");
        }

        void UpdateParabolaCurve()
        {
            if (m_ParabolaCurveRenderer == null || m_CurveSamples < 3) return;
            m_ParabolaCurveRenderer.positionCount = m_CurveSamples;
            for (int i = 0; i < m_CurveSamples; i++)
            {
                float t = (float)i / (m_CurveSamples - 1);
                float x = Mathf.Lerp(-2f, 2f, t);
                float y = m_ParamA * x * x + m_ParamB * x + m_ParamC;
                m_ParabolaCurveRenderer.SetPosition(i, new Vector3(x * 0.25f, Mathf.Clamp(y * 0.15f, -0.6f, 0.6f), 0f));
            }
        }

        void PushFormulaText()
        {
            m_FormulaParamPanel?.SetText("TxtFormulaLive", ActiveFormulaText);
            OnFormulaUpdated?.Invoke(ActiveFormulaText);
        }
    }
}
