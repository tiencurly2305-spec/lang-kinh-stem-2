using System;
using AuraHands;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    public readonly struct Mr01BioQuizQuestion
    {
        public readonly string QuestionVi;
        public readonly string[] ChoicesVi;
        public readonly int CorrectIndex;
        public readonly string ExplanationVi;

        public Mr01BioQuizQuestion(string questionVi, string[] choicesVi, int correctIndex, string explanationVi)
        {
            QuestionVi = questionVi;
            ChoicesVi = choicesVi;
            CorrectIndex = correctIndex;
            ExplanationVi = explanationVi;
        }
    }

    /// <summary>
    /// MR-01 V25.3 Biology Lab room controller (S01-S09):
    /// - Free-practice dissection bench + 3D model/tool cabinets with Mr01CabinetFocusController
    ///   (single Vietnamese tooltip on pointed object, dual-hand grab/hold/return).
    /// - 4-group hierarchical menu (Mô hình | Dụng cụ | Giải phẫu | Kiến thức) via Mr01HierarchicalMenuController.
    /// - Preserves 38 heart structures, animal cell (S06), DNA double helix (S07), DNA replication (S08),
    ///   and real interactive quiz Q&amp;A with feedback/explanation (S09) without resetting model pose on tab switch.
    /// </summary>
    public sealed class Mr01BiologyLabController : MonoBehaviour
    {
        public const int HeartStructureCount = 38;

        public enum AnatomicalSlicePreset
        {
            Intact,
            CoronalFourChambers,   // S03 Heart 4-chamber cut
            SagittalLeftVentricle, // A05 / S02 Left ventricle focus
            CellOrganelleCrossSection, // S06 Animal cell
            DnaReplicationFork     // S08 DNA replication
        }

        [Header("Dissection Bench & Organ Catalog")]
        [SerializeField] Transform m_DissectionBenchRoot;
        [SerializeField] GeminiAnatomyPrefabAdapter m_AnatomyAdapter;
        [SerializeField] Mr01WorkspaceCoordinator m_Coordinator;
        [SerializeField] Mr01CabinetFocusController m_CabinetFocus;
        [SerializeField] Mr01HierarchicalMenuController m_MenuController;
        [SerializeField] GameObject m_MicroscopeOverlayRoot;
        [SerializeField] GameObject[] m_PredefinedSliceSubmeshes;

        static readonly Mr01BioQuizQuestion[] s_QuizBank =
        {
            new Mr01BioQuizQuestion(
                "Buồng tim nào có thành cơ dày nhất để bơm máu giàu O₂ đi nuôi toàn bộ cơ thể?",
                new[] { "Tâm nhĩ phải", "Tâm thất phải", "Tâm thất trái", "Tâm nhĩ trái" },
                2,
                "Tâm thất trái bơm máu vào động mạch chủ đi khắp vòng tuần hoàn lớn nên có thành cơ dày nhất."
            ),
            new Mr01BioQuizQuestion(
                "Bào quan nào là trung tâm tạo năng lượng ATP chính của tế bào động vật?",
                new[] { "Ti thể", "Bộ máy Golgi", "Lưới nội chất trơn", "Lizôxôm" },
                0,
                "Ti thể thực hiện hô hấp hiếu khí, tổng hợp phần lớn ATP cung cấp năng lượng cho tế bào."
            ),
            new Mr01BioQuizQuestion(
                "Trong quá trình nhân đôi ADN, nguyên tắc nào giúp tạo ra hai phân tử ADN con giống hệt nhau?",
                new[] { "Bổ sung và bán bảo toàn", "Ngẫu nhiên hoàn toàn", "Chỉ sao chép một mạch", "Không cần enzim" },
                0,
                "ADN nhân đôi theo nguyên tắc bổ sung (A–T, G–X) và bán bảo toàn (mỗi phân tử con giữ lại một mạch cũ)."
            )
        };

        public AnatomicalSlicePreset ActiveSlice { get; private set; } = AnatomicalSlicePreset.Intact;
        public bool IsMicroscopeActive { get; private set; }
        public bool IsExploded { get; private set; }
        public string SelectedPartKey { get; private set; } = string.Empty;
        public int QuizQuestionIndex { get; private set; }
        public bool? LastQuizCorrect { get; private set; }
        public string LastQuizFeedbackVi { get; private set; } = string.Empty;

        public Mr01CabinetFocusController CabinetFocus => m_CabinetFocus;
        public Mr01HierarchicalMenuController MenuController => m_MenuController;
        public static Mr01BioQuizQuestion ReadQuestion(int index) =>
            s_QuizBank[((index%s_QuizBank.Length)+s_QuizBank.Length)%s_QuizBank.Length];
        public Mr01BioQuizQuestion CurrentQuizQuestion => ReadQuestion(QuizQuestionIndex);

        public event Action<string> OnOrganSelected;
        public event Action<AnatomicalSlicePreset> OnSlicePresetApplied;
        public event Action<bool, string> OnQuizAnswered;

        void Awake()
        {
            if (m_CabinetFocus == null) m_CabinetFocus = GetComponent<Mr01CabinetFocusController>() ?? gameObject.AddComponent<Mr01CabinetFocusController>();
            if (m_MenuController == null) m_MenuController = GetComponent<Mr01HierarchicalMenuController>() ?? gameObject.AddComponent<Mr01HierarchicalMenuController>();
            SeedDefaultCabinetCatalog();
        }

        void SeedDefaultCabinetCatalog()
        {
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("bio_model_heart", "Trái tim người (38 cấu trúc)", Mr01CabinetItemCategory.BioModel, "slot_bio_1", 1, false));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("bio_model_lungs", "Hệ hô hấp · Phổi người", Mr01CabinetItemCategory.BioModel, "slot_bio_2", 1, false));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("bio_model_body", "Cơ thể người 3D", Mr01CabinetItemCategory.BioModel, "slot_bio_3", 1, false));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("bio_model_cell", "Tế bào động vật (S06)", Mr01CabinetItemCategory.BioModel, "slot_bio_4", 1, false));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("bio_model_dna", "ADN xoắn kép (S07)", Mr01CabinetItemCategory.BioModel, "slot_bio_5", 1, false));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("bio_tool_scalpel", "Dao mổ giải phẫu", Mr01CabinetItemCategory.BioTool, "slot_tool_1", 1, false));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("bio_tool_forceps", "Nhíp gắp mô", Mr01CabinetItemCategory.BioTool, "slot_tool_2", 1, false));
            m_CabinetFocus.RegisterItem(new Mr01CabinetItemSpec("bio_tool_scissors", "Kéo giải phẫu", Mr01CabinetItemCategory.BioTool, "slot_tool_3", 1, false));
        }

        public void SelectOrganCategory(Mr01ScreenId bioScreen, string organId)
        {
            m_Coordinator?.NavigateTo(bioScreen, Mr01RoomType.Biology);
            OnOrganSelected?.Invoke(organId ?? bioScreen.ToString());
        }

        public void ApplyPredefinedSlice(AnatomicalSlicePreset preset)
        {
            ActiveSlice = preset;
            if (m_PredefinedSliceSubmeshes != null)
            {
                int activeIndex = (int)preset;
                for (int i = 0; i < m_PredefinedSliceSubmeshes.Length; i++)
                {
                    if (m_PredefinedSliceSubmeshes[i] != null)
                        m_PredefinedSliceSubmeshes[i].SetActive(i == activeIndex);
                }
            }
            OnSlicePresetApplied?.Invoke(preset);
            if (preset == AnatomicalSlicePreset.CoronalFourChambers)
                m_Coordinator?.NavigateTo(Mr01ScreenId.S03, Mr01RoomType.Biology);
            else if (preset == AnatomicalSlicePreset.CellOrganelleCrossSection)
                m_Coordinator?.NavigateTo(Mr01ScreenId.S06, Mr01RoomType.Biology);
            else if (preset == AnatomicalSlicePreset.DnaReplicationFork)
                m_Coordinator?.NavigateTo(Mr01ScreenId.S08, Mr01RoomType.Biology);
        }

        public void ToggleMicroscope(bool active)
        {
            IsMicroscopeActive = active;
            if (m_MicroscopeOverlayRoot != null)
                m_MicroscopeOverlayRoot.SetActive(active);
        }

        public void SelectAnatomicalPart(string partKey)
        {
            SelectedPartKey = partKey ?? string.Empty;
            m_Coordinator?.RequestAuraExplanation($"Giải thích cấu tạo và chức năng bộ phận giải phẫu: {SelectedPartKey}");
        }

        public void OpenQuiz(int questionIndex = 0)
        {
            QuizQuestionIndex = ((questionIndex % s_QuizBank.Length) + s_QuizBank.Length) % s_QuizBank.Length;
            LastQuizCorrect = null;
            LastQuizFeedbackVi = string.Empty;
            m_Coordinator?.NavigateTo(Mr01ScreenId.S09, Mr01RoomType.Biology);
        }

        public bool SubmitQuizAnswer(int choiceIndex)
        {
            var q = CurrentQuizQuestion;
            bool isCorrect = choiceIndex == q.CorrectIndex;
            LastQuizCorrect = isCorrect;
            LastQuizFeedbackVi = (isCorrect ? "Chính xác! " : "Chưa đúng. ") + q.ExplanationVi;
            OnQuizAnswered?.Invoke(isCorrect, LastQuizFeedbackVi);
            return isCorrect;
        }

        public bool HandleHandIntent(Intent intent)
        {
            if (intent.kind == Gesture.Separate && intent.phase == Phase.Begin)
            {
                IsExploded = true;
                m_MenuController?.NotifyManipulationStarted();
                m_Coordinator?.NavigateTo(Mr01ScreenId.S03, Mr01RoomType.Biology);
                return true;
            }
            if (intent.kind == Gesture.Assemble && intent.phase == Phase.Begin)
            {
                IsExploded = false;
                m_MenuController?.NotifyManipulationEnded();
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
