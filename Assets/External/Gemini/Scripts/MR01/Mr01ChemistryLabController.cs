using System;
using System.Collections.Generic;
using AuraHands;
using CardboardXR.Gemini.Chemistry;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    public sealed class Mr01VesselState
    {
        public string VesselId { get; }
        public string LabelVi { get; set; }
        public float VolumeMl { get; set; }
        public float Molarity { get; set; }
        public float MolesProduct { get; set; }
        public float TemperatureC { get; set; } = 25f;
        public bool HasReaction { get; set; }
        public string Equation { get; set; } = string.Empty;

        public Mr01VesselState(string vesselId, string labelVi)
        {
            VesselId = vesselId ?? string.Empty;
            LabelVi = labelVi ?? string.Empty;
        }
    }

    /// <summary>
    /// MR-01 V25.3 Chemistry Lab room controller (C01-C05):
    /// - Free-practice MR mode by default with anchored 6DoF bench, 3D apparatus cabinet, and 3D chemical cabinet.
    /// - Integrates Mr01CabinetFocusController (single Vietnamese tooltip on pointed 3D object, dual-hand grab/return)
    ///   and Mr01HierarchicalMenuController (4 groups: Dụng cụ | Hóa chất | Thí nghiệm | Kiến thức).
    /// - Independent per-vessel stoichiometry state: never leaks state across beakers or emits fake results before reaction.
    /// </summary>
    public sealed class Mr01ChemistryLabController : MonoBehaviour
    {
        public const int CatalogReagentCount = 39;

        [Header("Anchored Lab Layout (placed on 6DoF PlacementSurface)")]
        [SerializeField] Transform m_LabRoot;
        [SerializeField] Transform m_ApparatusCabinetAnchor;
        [SerializeField] Transform m_ChemicalCabinetAnchor;
        [SerializeField] Transform m_LabBenchAnchor;

        [Header("Connected Gemini G13 Adapters & UI")]
        [SerializeField] Mr01WorkspaceCoordinator m_Coordinator;
        [SerializeField] Mr01CabinetFocusController m_CabinetFocus;
        [SerializeField] Mr01HierarchicalMenuController m_MenuController;
        [SerializeField] GeminiTwoHandBottleAdapter m_ActiveBottle;
        [SerializeField] GeminiChemVisualStateAdapter m_VisualState;
        [SerializeField] GeminiMr01UiAdapter m_ReactionPanel;
        [SerializeField] GeminiMr01UiAdapter m_MicroAndGuidedPanel;
        [SerializeField] GameObject m_MicroReactionViewRoot;

        readonly Dictionary<string, Mr01VesselState> m_Vessels = new Dictionary<string, Mr01VesselState>(StringComparer.Ordinal);

        public bool IsSurfaceAnchored { get; private set; }
        public bool IsFreePracticeMode { get; private set; } = true;
        public bool IsMicroViewActive { get; private set; }
        public string ActiveVesselId { get; private set; } = "beaker_250ml_01";
        public string ActiveEquation { get; private set; } = "Fe + 2HCl -> FeCl2 + H2^";
        public float LastComputedMoles { get; private set; }

        public Mr01CabinetFocusController CabinetFocus => m_CabinetFocus;
        public Mr01HierarchicalMenuController MenuController => m_MenuController;

        public event Action<string, float> OnReactionEvaluated;
        public event Action<string> OnQuizRequested;

        void Awake()
        {
            if (m_CabinetFocus == null) m_CabinetFocus = GetComponent<Mr01CabinetFocusController>() ?? gameObject.AddComponent<Mr01CabinetFocusController>();
            if (m_MenuController == null) m_MenuController = GetComponent<Mr01HierarchicalMenuController>() ?? gameObject.AddComponent<Mr01HierarchicalMenuController>();
            SeedDefaultCabinetCatalog();
            GetOrCreateVessel("beaker_250ml_01", "Cốc thủy tinh 250 mL #1");
            GetOrCreateVessel("beaker_250ml_02", "Cốc thủy tinh 250 mL #2");
        }

        void SeedDefaultCabinetCatalog()
        {
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("chem_beaker_250", "Cốc thủy tinh 250 mL", Mr01CabinetItemCategory.ChemApparatus, "slot_tool_1", 3, true));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("chem_erlenmeyer_250", "Bình tam giác 250 mL", Mr01CabinetItemCategory.ChemApparatus, "slot_tool_2", 2, true));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("chem_test_tube_20", "Ống nghiệm 20 mL", Mr01CabinetItemCategory.ChemApparatus, "slot_tool_3", 6, true));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("chem_pipette", "Ống nhỏ giọt (Pipet)", Mr01CabinetItemCategory.ChemApparatus, "slot_tool_4", 2, true));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("chem_stir_rod", "Đũa khuấy thủy tinh", Mr01CabinetItemCategory.ChemApparatus, "slot_tool_5", 2, true));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("chem_reagent_hcl", "Dung dịch Axit HCl 1M", Mr01CabinetItemCategory.ChemReagent, "slot_reagent_1", 2, true));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("chem_reagent_fe", "Bột sắt (Fe)", Mr01CabinetItemCategory.ChemReagent, "slot_reagent_2", 2, true));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("chem_reagent_naoh", "Dung dịch NaOH 1M", Mr01CabinetItemCategory.ChemReagent, "slot_reagent_3", 2, true));
        }

        public Mr01VesselState GetOrCreateVessel(string vesselId, string labelVi = null)
        {
            if (string.IsNullOrEmpty(vesselId)) vesselId = "beaker_250ml_01";
            if (!m_Vessels.TryGetValue(vesselId, out var vessel))
            {
                vessel = new Mr01VesselState(vesselId, string.IsNullOrEmpty(labelVi) ? vesselId : labelVi);
                m_Vessels[vesselId] = vessel;
            }
            return vessel;
        }

        public Mr01VesselState SelectVessel(string vesselId)
        {
            var vessel = GetOrCreateVessel(vesselId);
            ActiveVesselId = vessel.VesselId;
            return vessel;
        }

        public void SetFreePracticeMode(bool freePractice)
        {
            IsFreePracticeMode = freePractice;
        }

        public void PlaceLabOnSurface(Vector3 worldPosition, Quaternion worldRotation)
        {
            if (m_LabRoot != null)
            {
                m_LabRoot.SetPositionAndRotation(worldPosition, worldRotation);
                IsSurfaceAnchored = true;
            }
            m_Coordinator?.NavigateTo(Mr01ScreenId.C01, Mr01RoomType.Chemistry);
        }

        public void OpenApparatusCabinet()
        {
            m_MenuController?.ToggleGroup("Dụng cụ");
            m_Coordinator?.NavigateTo(Mr01ScreenId.C02, Mr01RoomType.Chemistry);
        }

        public void OpenChemicalCabinet()
        {
            m_MenuController?.ToggleGroup("Hóa chất");
            m_Coordinator?.NavigateTo(Mr01ScreenId.C03, Mr01RoomType.Chemistry);
        }

        public void ComputeAndApplyReaction(string reagentId, float massGrams, float molarMass, float solutionVolumeLiters, float molarity)
            => ComputeAndApplyReactionInVessel(ActiveVesselId, reagentId, massGrams, molarMass, solutionVolumeLiters, molarity);

        public void ComputeAndApplyReactionInVessel(string vesselId, string reagentId, float massGrams, float molarMass, float solutionVolumeLiters, float molarity)
        {
            var vessel = SelectVessel(vesselId);
            float nSolid = molarMass > 0.0001f ? Mathf.Max(0f, massGrams) / molarMass : 0f;
            float nAcid = Mathf.Max(0f, solutionVolumeLiters) * Mathf.Max(0f, molarity);
            float moles = Mathf.Min(nSolid, nAcid * 0.5f); // Fe + 2HCl limiting reactant

            vessel.VolumeMl = Mathf.Max(0f, solutionVolumeLiters) * 1000f;
            vessel.Molarity = Mathf.Max(0f, molarity);
            vessel.MolesProduct = moles;
            vessel.HasReaction = moles > 0.00001f;
            vessel.Equation = vessel.HasReaction ? ActiveEquation : string.Empty;
            vessel.TemperatureC = vessel.HasReaction ? 25f + Mathf.Min(35f, moles * 120f) : 25f;

            LastComputedMoles = moles;
            if (!vessel.HasReaction)
                return;

            if (m_ReactionPanel != null)
                m_ReactionPanel.SetText("TxtReactionReadout", $"{vessel.LabelVi}: {vessel.Equation}\nn(H2) = {moles:F4} mol · {vessel.TemperatureC:F1}°C");

            OnReactionEvaluated?.Invoke(reagentId ?? "Fe+HCl", moles);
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

        void OnDisable()
        {
            m_CabinetFocus?.OnRoomChanged();
            m_MenuController?.CollapseAll();
        }
    }
}
