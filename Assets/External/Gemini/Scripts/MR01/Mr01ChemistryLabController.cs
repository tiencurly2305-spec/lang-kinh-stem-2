using System;
using AuraHands;
using CardboardXR.Gemini.Chemistry;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// MR-01 V2 Chemistry Lab room controller (C01-C05):
    /// anchors lab bench, apparatus cabinet, and chemical cabinet onto Plus's calibrated PlacementSurface;
    /// coordinates Grap Chemistry models, Business 10 two-hand pour/cap physics, molar stoichiometry,
    /// micro-view (Fe + HCl), AURA explanation, and learning quiz hooks.
    /// </summary>
    public sealed class Mr01ChemistryLabController : MonoBehaviour
    {
        [Header("Anchored Lab Layout (placed on PlacementSurface)")]
        [SerializeField] Transform m_LabRoot;
        [SerializeField] Transform m_ApparatusCabinetAnchor;
        [SerializeField] Transform m_ChemicalCabinetAnchor;
        [SerializeField] Transform m_LabBenchAnchor;

        [Header("Connected Gemini G13 Adapters & UI")]
        [SerializeField] Mr01WorkspaceCoordinator m_Coordinator;
        [SerializeField] GeminiTwoHandBottleAdapter m_ActiveBottle;
        [SerializeField] GeminiChemVisualStateAdapter m_VisualState;
        [SerializeField] GeminiMr01UiAdapter m_ReactionPanel;
        [SerializeField] GeminiMr01UiAdapter m_MicroAndGuidedPanel;
        [SerializeField] GameObject m_MicroReactionViewRoot;

        public bool IsSurfaceAnchored { get; private set; }
        public bool IsMicroViewActive { get; private set; }
        public string ActiveEquation { get; private set; } = "Fe + 2HCl -> FeCl2 + H2^";
        public float LastComputedMoles { get; private set; }

        public event Action<string, float> OnReactionEvaluated;
        public event Action<string> OnQuizRequested;

        public void PlaceLabOnSurface(Vector3 worldPosition, Quaternion worldRotation)
        {
            if (m_LabRoot != null)
            {
                m_LabRoot.SetPositionAndRotation(worldPosition, worldRotation);
                IsSurfaceAnchored = true;
            }
            m_Coordinator?.NavigateTo(Mr01ScreenId.C01, Mr01RoomType.Chemistry);
        }

        public void OpenApparatusCabinet() => m_Coordinator?.NavigateTo(Mr01ScreenId.C02, Mr01RoomType.Chemistry);
        public void OpenChemicalCabinet()  => m_Coordinator?.NavigateTo(Mr01ScreenId.C03, Mr01RoomType.Chemistry);

        public void ComputeAndApplyReaction(string reagentId, float massGrams, float molarMass, float solutionVolumeLiters, float molarity)
        {
            float nSolid = molarMass > 0.0001f ? Mathf.Max(0f, massGrams) / molarMass : 0f;
            float nAcid = Mathf.Max(0f, solutionVolumeLiters) * Mathf.Max(0f, molarity);
            LastComputedMoles = Mathf.Min(nSolid, nAcid * 0.5f); // Fe + 2HCl limiting reactant

            if (m_ReactionPanel != null)
                m_ReactionPanel.SetText("TxtReactionReadout", $"{ActiveEquation}\nn(H2) = {LastComputedMoles:F4} mol");

            OnReactionEvaluated?.Invoke(reagentId ?? "Fe+HCl", LastComputedMoles);
            m_Coordinator?.NavigateTo(Mr01ScreenId.C04, Mr01RoomType.Chemistry);
        }

        public void ToggleMicroView(bool enabled)
        {
            IsMicroViewActive = enabled;
            if (m_MicroReactionViewRoot != null)
                m_MicroReactionViewRoot.SetActive(enabled);
            if (enabled)
                m_Coordinator?.NavigateTo(Mr01ScreenId.C05, Mr01RoomType.Chemistry);
        }

        public void RequestAuraExplainCurrentReaction()
        {
            m_Coordinator?.RequestAuraExplanation($"Giải thích phản ứng {ActiveEquation} với n = {LastComputedMoles:F4} mol và cơ chế vi mô.");
        }

        public void OpenChemistryQuiz(string lessonId = "Chem10_Fe_HCl")
        {
            OnQuizRequested?.Invoke(lessonId);
        }

        public bool HandleHandIntent(Intent intent)
        {
            if (intent.kind == Gesture.Experiment && intent.phase == Phase.Begin)
            {
                ComputeAndApplyReaction("Fe+HCl", 5.6f, 55.845f, 0.2f, 1.0f);
                return true;
            }
            return false;
        }
    }
}
