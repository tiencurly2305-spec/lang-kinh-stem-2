using System;
using AuraHands;
using UnityEngine;

namespace CardboardXR.Gemini.MR01
{
    /// <summary>
    /// MR-01 V2 Biology Lab room controller (S01-S09):
    /// dissection bench, organ catalog (Grap Biology PR #13), predefined anatomical slice planes
    /// (avoids unstable generic runtime mesh slicing), microscope toggle, and two-hand
    /// hold/rotate/scale/explode/select/assemble via GeminiAnatomyPrefabAdapter.
    /// </summary>
    public sealed class Mr01BiologyLabController : MonoBehaviour
    {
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
        [SerializeField] GameObject m_MicroscopeOverlayRoot;
        [SerializeField] GameObject[] m_PredefinedSliceSubmeshes;

        public AnatomicalSlicePreset ActiveSlice { get; private set; } = AnatomicalSlicePreset.Intact;
        public bool IsMicroscopeActive { get; private set; }
        public bool IsExploded { get; private set; }
        public string SelectedPartKey { get; private set; } = string.Empty;

        public event Action<string> OnOrganSelected;
        public event Action<AnatomicalSlicePreset> OnSlicePresetApplied;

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

        public bool HandleHandIntent(Intent intent)
        {
            if (intent.kind == Gesture.Separate && intent.phase == Phase.Begin)
            {
                IsExploded = true;
                m_Coordinator?.NavigateTo(Mr01ScreenId.S03, Mr01RoomType.Biology);
                return true;
            }
            if (intent.kind == Gesture.Assemble && intent.phase == Phase.Begin)
            {
                IsExploded = false;
                return true;
            }
            return false;
        }
    }
}
