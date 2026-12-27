using CardboardXR.Gemini.Chemistry;
using UnityEngine;

namespace CardboardXR.Gemini.Chemistry
{
    /// <summary>
    /// Standalone visual state binder for MR-01 Chemistry vessels (G13.2).
    /// Strictly enforces NGHIEM-THU #26 & PHAN-TICH-R12:
    /// Visual effects (liquid fill/color, gas effervescence, settled precipitate)
    /// are driven ONLY by actual molar quantities in GeminiMolarLabEngine.VesselState —
    /// never fake timers when reagent moles or reaction extent xi == 0.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GeminiChemVisualStateAdapter : MonoBehaviour
    {
        [Header("State-Driven Sub-Visuals")]
        public Transform liquidColumnTransform;
        public Renderer liquidRenderer;
        public GameObject gasBubblesRoot;
        public Transform precipitateLayerTransform;
        public Renderer precipitateRenderer;

        [Header("Live Readout Snapshot (Read-Only Diagnostics)")]
        public float displayedFillRatio;
        public float displayedGasMoles;
        public float displayedPrecipitateMoles;
        public GeminiMolarLabEngine.ScientificOutcome displayedOutcome = GeminiMolarLabEngine.ScientificOutcome.NoReaction;
        public string displayedStatusBanner = "Chưa có phản ứng";

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        MaterialPropertyBlock _mpb;

        /// <summary>
        /// Applies vessel molar state and latest evaluation report to visual sub-prefabs.
        /// Operates strictly in local space so 2-hand visual zoom never alters chemical volume or moles.
        /// </summary>
        public void ApplyVesselState(GeminiMolarLabEngine.VesselState vessel, GeminiMolarLabEngine.EvaluationReport report)
        {
            if (vessel == null)
            {
                ClearVisuals();
                return;
            }

            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            double cap = vessel.CapacityMl > 1e-6 ? vessel.CapacityMl : 1.0;
            displayedFillRatio = Mathf.Clamp01((float)(vessel.LiquidVolumeMl / cap));

            // 1. Liquid column height & molar-weighted color
            if (liquidColumnTransform != null)
            {
                bool hasLiquid = displayedFillRatio > 0.001f;
                liquidColumnTransform.gameObject.SetActive(hasLiquid);
                if (hasLiquid)
                {
                    Vector3 s = liquidColumnTransform.localScale;
                    s.y = Mathf.Max(0.002f, displayedFillRatio);
                    liquidColumnTransform.localScale = s;
                }
            }

            if (liquidRenderer != null && displayedFillRatio > 0.001f)
            {
                Color liqColor = ComputeSolutionColor(vessel);
                liquidRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, liqColor);
                _mpb.SetColor(LegacyColorId, liqColor);
                liquidRenderer.SetPropertyBlock(_mpb);
            }

            // 2. Gas bubbles: ONLY active when verified reaction produces evolvedGasMol > 0
            displayedGasMoles = (report != null && report.Outcome == GeminiMolarLabEngine.ScientificOutcome.Reaction)
                ? Mathf.Max(0f, (float)report.EvolvedGasMol)
                : 0f;
            if (gasBubblesRoot != null)
            {
                gasBubblesRoot.SetActive(displayedGasMoles > 1e-6f && displayedFillRatio > 0.01f);
            }

            // 3. Settled precipitate layer: ONLY active when solid precipitate moles > 0
            displayedPrecipitateMoles = ComputePrecipitateMoles(vessel, out Color precipColor);
            if (precipitateLayerTransform != null)
            {
                bool hasPrecip = displayedPrecipitateMoles > 1e-6f;
                precipitateLayerTransform.gameObject.SetActive(hasPrecip);
                if (hasPrecip)
                {
                    float frac = Mathf.Clamp01(displayedPrecipitateMoles / 0.05f);
                    Vector3 ps = precipitateLayerTransform.localScale;
                    ps.y = Mathf.Lerp(0.25f, 1.0f, frac);
                    precipitateLayerTransform.localScale = ps;
                }
            }

            if (precipitateRenderer != null && displayedPrecipitateMoles > 1e-6f)
            {
                precipitateRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, precipColor);
                _mpb.SetColor(LegacyColorId, precipColor);
                precipitateRenderer.SetPropertyBlock(_mpb);
            }

            // 4. Scientific status banner
            if (report != null)
            {
                displayedOutcome = report.Outcome;
                displayedStatusBanner = report.ExplanationVi;
            }
            else
            {
                displayedOutcome = GeminiMolarLabEngine.ScientificOutcome.NoReaction;
                displayedStatusBanner = "Sẵn sàng đo / pha trộn theo số mol";
            }
        }

        public void ClearVisuals()
        {
            displayedFillRatio = 0f;
            displayedGasMoles = 0f;
            displayedPrecipitateMoles = 0f;
            displayedOutcome = GeminiMolarLabEngine.ScientificOutcome.NoReaction;
            if (liquidColumnTransform != null) liquidColumnTransform.gameObject.SetActive(false);
            if (gasBubblesRoot != null) gasBubblesRoot.SetActive(false);
            if (precipitateLayerTransform != null) precipitateLayerTransform.gameObject.SetActive(false);
        }

        static Color ComputeSolutionColor(GeminiMolarLabEngine.VesselState vessel)
        {
            Color baseCol = new Color(0.72f, 0.90f, 0.96f, 0.56f);
            float cu = (float)vessel.GetMoles("CuSO4");
            float fe3 = (float)(vessel.GetMoles("FeCl3") + vessel.GetMoles("Fe2(SO4)3"));
            float fe2 = (float)(vessel.GetMoles("FeCl2") + vessel.GetMoles("FeSO4"));
            float mnO4 = (float)vessel.GetMoles("KMnO4");

            float totalChromophore = cu + fe3 + fe2 + mnO4 * 3f;
            if (totalChromophore <= 1e-6f) return baseCol;

            Color acc = Color.clear;
            acc += new Color(0.12f, 0.54f, 0.95f, 0.72f) * cu;
            acc += new Color(0.85f, 0.58f, 0.14f, 0.76f) * fe3;
            acc += new Color(0.56f, 0.84f, 0.62f, 0.64f) * fe2;
            acc += new Color(0.58f, 0.10f, 0.72f, 0.86f) * (mnO4 * 3f);
            Color tinted = acc / totalChromophore;
            return Color.Lerp(baseCol, tinted, Mathf.Clamp01(totalChromophore / 0.025f));
        }

        static float ComputePrecipitateMoles(GeminiMolarLabEngine.VesselState vessel, out Color color)
        {
            float feOh3 = (float)vessel.GetMoles("Fe(OH)3");
            float fes = (float)vessel.GetMoles("FeS");
            float total = feOh3 + fes;
            if (total <= 1e-6f)
            {
                color = new Color(0.95f, 0.95f, 0.95f, 0.92f);
                return 0f;
            }
            Color acc = Color.clear;
            acc += new Color(0.64f, 0.24f, 0.12f, 0.96f) * feOh3;
            acc += new Color(0.20f, 0.20f, 0.22f, 0.96f) * fes;
            color = acc / total;
            return total;
        }
    }
}
