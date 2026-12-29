using System;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    public enum Mr01GeographyModelType
    {
        SolarSystem = 0,
        EarthLayers = 1,
        TectonicEarthquake = 2,
        Stratovolcano = 3,
        GeologicalStrata = 4
    }

    public readonly struct Mr01PhysicsTelemetry
    {
        public readonly float TimeSeconds;
        public readonly float PendulumAngleRad;
        public readonly float PendulumPeriodSeconds;
        public readonly float WaveElectricVm;
        public readonly float WaveMagneticTesla;
        public readonly float WaveFrequencyHz;

        public Mr01PhysicsTelemetry(
            float timeSeconds,
            float pendulumAngleRad,
            float pendulumPeriodSeconds,
            float waveElectricVm,
            float waveMagneticTesla,
            float waveFrequencyHz)
        {
            TimeSeconds = timeSeconds;
            PendulumAngleRad = pendulumAngleRad;
            PendulumPeriodSeconds = pendulumPeriodSeconds;
            WaveElectricVm = waveElectricVm;
            WaveMagneticTesla = waveMagneticTesla;
            WaveFrequencyHz = waveFrequencyHz;
        }
    }

    public readonly struct Mr01SeismicTelemetry
    {
        public readonly float DistanceKm;
        public readonly float HypocenterDepthKm;
        public readonly float PWaveVelocityKmPerSec;
        public readonly float SWaveVelocityKmPerSec;
        public readonly float PWaveArrivalSec;
        public readonly float SWaveArrivalSec;
        public readonly float SpLagSec;

        public Mr01SeismicTelemetry(float distanceKm, float hypocenterDepthKm, float vp, float vs)
        {
            DistanceKm = Mathf.Max(1f, distanceKm);
            HypocenterDepthKm = Mathf.Max(0f, hypocenterDepthKm);
            PWaveVelocityKmPerSec = Mathf.Max(1f, vp);
            SWaveVelocityKmPerSec = Mathf.Max(0.5f, Mathf.Min(vs, PWaveVelocityKmPerSec - 0.5f));
            float hypocentralDist = Mathf.Sqrt(DistanceKm * DistanceKm + HypocenterDepthKm * HypocenterDepthKm);
            PWaveArrivalSec = hypocentralDist / PWaveVelocityKmPerSec;
            SWaveArrivalSec = hypocentralDist / SWaveVelocityKmPerSec;
            SpLagSec = SWaveArrivalSec - PWaveArrivalSec;
        }
    }

    /// <summary>
    /// Interactive MR-01 V2 simulation controller for Mathematics (T01-T05, exact un-clamped parabola graph),
    /// Physics (V01-V04, live simulation telemetry), and Geography/Astronomy (K03 + all 5 Grap Geography prefabs).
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
        [SerializeField] float m_DomainMinX = -2.0f;
        [SerializeField] float m_DomainMaxX = 2.0f;
        [SerializeField] float m_GraphZoom = 1.0f;
        [SerializeField] float m_GraphYawDeg = 0.0f;

        [Header("Physics: Pendulum & Wave Parameters (V01-V04)")]
        [SerializeField] float m_PendulumLengthMeters = 1.0f;
        [SerializeField] float m_Gravity = 9.81f;
        [SerializeField] float m_InitialAmplitudeRad = 0.35f;
        [SerializeField] float m_WaveFrequencyHz = 2.0f;

        [Header("Geography: 5 Grap Prefabs + Seismic P/S Simulation (K03)")]
        [SerializeField] GameObject m_EarthWedgeObject;
        [SerializeField] bool m_EarthCutawayOpen;
        [SerializeField] Mr01GeographyModelType m_ActiveGeoModel = Mr01GeographyModelType.EarthLayers;

        public float ParamA => m_ParamA;
        public float ParamB => m_ParamB;
        public float ParamC => m_ParamC;
        public float GraphZoom => m_GraphZoom;
        public float GraphYawDeg => m_GraphYawDeg;
        public float ComputedPendulumPeriodSec => 2f * Mathf.PI * Mathf.Sqrt(Mathf.Max(0.05f, m_PendulumLengthMeters) / Mathf.Max(0.1f, m_Gravity));
        public string ActiveFormulaText { get; private set; } = "y = 1.00x^2 + 0.00x + 0.00";
        public Mr01GeographyModelType ActiveGeoModel => m_ActiveGeoModel;

        public event Action<string> OnFormulaUpdated;

        /// <summary>
        /// Pure exact mathematical evaluation of y = a*x^2 + b*x + c (zero clamping).
        /// Verified: EvaluateParabola(5, 0, 0, 1) == 5 and EvaluateParabola(5, 0, 0, 2) == 20.
        /// </summary>
        public static float EvaluateParabola(float a, float b, float c, float x)
        {
            return (a * x * x) + (b * x) + c;
        }

        /// <summary>
        /// Computes exact un-clamped (x, y) sample points across [xMin, xMax].
        /// </summary>
        public static Vector2[] SampleParabolaExact(float a, float b, float c, float xMin, float xMax, int sampleCount)
        {
            int count = Mathf.Max(3, sampleCount);
            var points = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / (count - 1);
                float x = Mathf.Lerp(xMin, xMax, t);
                points[i] = new Vector2(x, EvaluateParabola(a, b, c, x));
            }
            return points;
        }

        /// <summary>
        /// Maps exact (x, y) mathematical points into normalized plot coordinates using proportional
        /// vertical auto-scaling (never clamps/flattens peak values like y = 5x^2 at x = 1, 2).
        /// </summary>
        public static Vector3[] MapParabolaToPlotSpace(
            float a, float b, float c,
            float xMin, float xMax, int sampleCount,
            float plotHalfWidth = 0.50f, float plotHalfHeight = 0.45f, float zoom = 1f)
        {
            var exact = SampleParabolaExact(a, b, c, xMin, xMax, sampleCount);
            float maxAbsY = 1f;
            for (int i = 0; i < exact.Length; i++)
                maxAbsY = Mathf.Max(maxAbsY, Mathf.Abs(exact[i].y));

            float halfDomain = Mathf.Max(0.001f, (xMax - xMin) * 0.5f);
            float midX = (xMin + xMax) * 0.5f;
            float clampedZoom = Mathf.Clamp(zoom, 0.5f, 3.0f);

            var plot = new Vector3[exact.Length];
            for (int i = 0; i < exact.Length; i++)
            {
                float nx = ((exact[i].x - midX) / halfDomain) * plotHalfWidth * clampedZoom;
                float ny = (exact[i].y / maxAbsY) * plotHalfHeight * clampedZoom;
                plot[i] = new Vector3(nx, ny, 0f);
            }
            return plot;
        }

        public float EvaluateActiveParabola(float x) => EvaluateParabola(m_ParamA, m_ParamB, m_ParamC, x);

        public string FormatParabolaReadout(float x1 = 1f, float x2 = 2f)
        {
            float y1 = EvaluateActiveParabola(x1);
            float y2 = EvaluateActiveParabola(x2);
            return $"y = {m_ParamA:F2}x² + {m_ParamB:F2}x + {m_ParamC:F2} | x={x1:F0} → y={y1:F2}; x={x2:F0} → y={y2:F2}";
        }

        public void SetParabolaParameters(float a, float b, float c)
        {
            m_ParamA = Mathf.Clamp(a, -10f, 10f);
            m_ParamB = Mathf.Clamp(b, -10f, 10f);
            m_ParamC = Mathf.Clamp(c, -10f, 10f);
            UpdateParabolaCurve();
            ActiveFormulaText = FormatParabolaReadout(1f, 2f);
            PushFormulaText();
            m_Coordinator?.NavigateTo(Mr01ScreenId.T04, Mr01RoomType.Mathematics);
        }

        public void SetGraphView(float zoom, float yawDeg)
        {
            m_GraphZoom = Mathf.Clamp(zoom, 0.5f, 3.0f);
            m_GraphYawDeg = Mathf.Repeat(yawDeg, 360f);
            UpdateParabolaCurve();
            if (m_ParabolaCurveRenderer != null)
                m_ParabolaCurveRenderer.transform.localRotation = Quaternion.Euler(0f, m_GraphYawDeg, 0f);
        }

        public void ResetGraphView()
        {
            m_GraphZoom = 1.0f;
            m_GraphYawDeg = 0.0f;
            UpdateParabolaCurve();
            if (m_ParabolaCurveRenderer != null)
                m_ParabolaCurveRenderer.transform.localRotation = Quaternion.identity;
        }

        /// <summary>
        /// Real live physics simulation telemetry (pendulum harmonic motion + EM wave at time t).
        /// </summary>
        public Mr01PhysicsTelemetry SamplePhysicsSimulation(float timeSeconds)
        {
            float t = Mathf.Max(0f, timeSeconds);
            float period = ComputedPendulumPeriodSec;
            float omega = (2f * Mathf.PI) / Mathf.Max(0.01f, period);
            float theta = m_InitialAmplitudeRad * Mathf.Cos(omega * t);
            float eField = Mathf.Sin(2f * Mathf.PI * m_WaveFrequencyHz * t);
            float bField = eField / 299792458f;
            return new Mr01PhysicsTelemetry(t, theta, period, eField, bField, m_WaveFrequencyHz);
        }

        public void SetPhysicsParameters(float pendulumLengthMeters, float waveFrequencyHz)
        {
            m_PendulumLengthMeters = Mathf.Clamp(pendulumLengthMeters, 0.2f, 3.0f);
            m_WaveFrequencyHz = Mathf.Clamp(waveFrequencyHz, 0.25f, 10.0f);
            ActiveFormulaText = $"L = {m_PendulumLengthMeters:F2} m · T = 2π√(L/g) = {ComputedPendulumPeriodSec:F2} s · f = {m_WaveFrequencyHz:F2} Hz";
            PushFormulaText();
            m_Coordinator?.NavigateTo(Mr01ScreenId.V02, Mr01RoomType.Physics);
        }

        public static Mr01SeismicTelemetry ComputeEarthquakeTelemetry(
            float epicenterDistanceKm,
            float hypocenterDepthKm = 15f,
            float pWaveSpeedKmPerSec = 6.0f,
            float sWaveSpeedKmPerSec = 3.5f)
        {
            return new Mr01SeismicTelemetry(epicenterDistanceKm, hypocenterDepthKm, pWaveSpeedKmPerSec, sWaveSpeedKmPerSec);
        }

        public static string GetGrapGeographyPrefabKey(Mr01GeographyModelType model) => model switch
        {
            Mr01GeographyModelType.SolarSystem => "Grap_geo_solar_system_orrery_separable",
            Mr01GeographyModelType.EarthLayers => "Grap_geo_earth_layers_globe",
            Mr01GeographyModelType.TectonicEarthquake => "Grap_geo_tectonic_subduction_plates",
            Mr01GeographyModelType.Stratovolcano => "Grap_geo_stratovolcano_cross_section",
            Mr01GeographyModelType.GeologicalStrata => "Grap_geo_geological_strata_layers_separable",
            _ => "Grap_geo_earth_layers_globe"
        };

        public void SelectGeographyModel(Mr01GeographyModelType model, bool exploded = false)
        {
            m_ActiveGeoModel = model;
            m_EarthCutawayOpen = exploded;
            if (m_EarthWedgeObject != null && model == Mr01GeographyModelType.EarthLayers)
                m_EarthWedgeObject.SetActive(!exploded);
            ActiveFormulaText = model switch
            {
                Mr01GeographyModelType.SolarSystem => "Hệ Mặt Trời · 8 hành tinh quay quanh Mặt Trời (tách lớp quỹ đạo)",
                Mr01GeographyModelType.EarthLayers => exploded
                    ? "Cấu trúc Trái Đất: Vỏ → Manti → Nhân ngoài → Nhân trong"
                    : "Địa cầu 3D xoay, phóng to và tách 4 lớp cấu trúc",
                Mr01GeographyModelType.TectonicEarthquake => "Động đất & Kiến tạo mảng · Tâm chấn, chấn tiêu, sóng P (6,0 km/s) & sóng S (3,5 km/s)",
                Mr01GeographyModelType.Stratovolcano => "Núi lửa tầng · Buồng magma, ống dẫn chính và miệng núi lửa",
                Mr01GeographyModelType.GeologicalStrata => "Địa tầng & Các lớp đất · Tách lớp trầm tích theo niên đại",
                _ => "Địa lý 3D"
            };
            PushFormulaText();
            m_Coordinator?.NavigateTo(Mr01ScreenId.K03, Mr01RoomType.Geography);
        }

        public void SetGeographyEarthCutaway(bool openWedge)
        {
            SelectGeographyModel(Mr01GeographyModelType.EarthLayers, openWedge);
        }

        public void AskAuraToExplainActiveSimulation()
        {
            m_Coordinator?.RequestAuraExplanation($"Giải thích trực quan mô phỏng hiện tại: {ActiveFormulaText}");
        }

        void UpdateParabolaCurve()
        {
            if (m_ParabolaCurveRenderer == null || m_CurveSamples < 3) return;
            var mapped = MapParabolaToPlotSpace(
                m_ParamA, m_ParamB, m_ParamC,
                m_DomainMinX, m_DomainMaxX, m_CurveSamples,
                plotHalfWidth: 0.50f, plotHalfHeight: 0.45f, zoom: m_GraphZoom);
            m_ParabolaCurveRenderer.positionCount = mapped.Length;
            m_ParabolaCurveRenderer.SetPositions(mapped);
        }

        void PushFormulaText()
        {
            m_FormulaParamPanel?.SetText("TxtFormulaLive", ActiveFormulaText);
            OnFormulaUpdated?.Invoke(ActiveFormulaText);
        }
    }
}
