using System.Collections.Generic;

namespace CardboardXR.Gemini.MR01
{
    public readonly struct Mr01ScreenSpec
    {
        public readonly Mr01ScreenId Id;
        public readonly Mr01RoomType Room;
        public readonly string PrefabPath;
        public readonly bool IsPortrait;
        public readonly bool Disabled;

        public Mr01ScreenSpec(Mr01ScreenId id, Mr01RoomType room, string prefabPath, bool isPortrait = false, bool disabled = false)
        {
            Id = id;
            Room = room;
            PrefabPath = prefabPath;
            IsPortrait = isPortrait;
            Disabled = disabled;
        }
    }

    /// <summary>
    /// Complete 63-screen MR-01 V2 runtime registry (H01..U05): 62 active screens, U04 disabled.
    /// U04 (video recording) is strictly disabled per product directive.
    /// </summary>
    public static class Mr01ScreenCatalog
    {
        const string P = "Assets/External/Gemini/UI_MR01/Prefabs/";

        static readonly Dictionary<Mr01ScreenId, Mr01ScreenSpec> s_Specs = new Dictionary<Mr01ScreenId, Mr01ScreenSpec>
        {
            // 01_KhoiDong_DieuHuong
            { Mr01ScreenId.H01, new Mr01ScreenSpec(Mr01ScreenId.H01, Mr01RoomType.Lobby, P + "MR01_Nav_HomeHubPanel.prefab") },
            { Mr01ScreenId.H02, new Mr01ScreenSpec(Mr01ScreenId.H02, Mr01RoomType.Lobby, P + "MR01_Nav_CalibrationPanel.prefab") },
            { Mr01ScreenId.H03, new Mr01ScreenSpec(Mr01ScreenId.H03, Mr01RoomType.Lobby, P + "MR01_Nav_HomeHubPanel.prefab") },
            { Mr01ScreenId.H04, new Mr01ScreenSpec(Mr01ScreenId.H04, Mr01RoomType.Lobby, P + "MR01_Nav_LearningSubjectsPanel.prefab") },
            { Mr01ScreenId.H05, new Mr01ScreenSpec(Mr01ScreenId.H05, Mr01RoomType.Biology, P + "MR01_Nav_CurriculumBrowserPanel.prefab") },
            { Mr01ScreenId.H06, new Mr01ScreenSpec(Mr01ScreenId.H06, Mr01RoomType.Lobby, P + "MR01_Nav_PracticeGatewayPanel.prefab") },
            // 02_TrinhChieu
            { Mr01ScreenId.P01, new Mr01ScreenSpec(Mr01ScreenId.P01, Mr01RoomType.ClassroomCast, P + "MR01_Cast_ClassroomWifiQrPanel.prefab") },
            { Mr01ScreenId.P02, new Mr01ScreenSpec(Mr01ScreenId.P02, Mr01RoomType.ClassroomCast, P + "MR01_Cast_ClassroomWifiQrPanel.prefab") },
            { Mr01ScreenId.P03, new Mr01ScreenSpec(Mr01ScreenId.P03, Mr01RoomType.ClassroomCast, P + "MR01_Cast_ClassroomWifiQrPanel.prefab") },
            { Mr01ScreenId.P04, new Mr01ScreenSpec(Mr01ScreenId.P04, Mr01RoomType.ClassroomCast, P + "MR01_Cast_ClassroomWifiQrPanel.prefab", isPortrait: true) },
            { Mr01ScreenId.P05, new Mr01ScreenSpec(Mr01ScreenId.P05, Mr01RoomType.ClassroomCast, P + "MR01_Cast_ClassroomWifiQrPanel.prefab") },
            { Mr01ScreenId.P06, new Mr01ScreenSpec(Mr01ScreenId.P06, Mr01RoomType.ClassroomCast, P + "MR01_Cast_ClassroomWifiQrPanel.prefab") },
            // 03_SinhHoc
            { Mr01ScreenId.S01, new Mr01ScreenSpec(Mr01ScreenId.S01, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab") },
            { Mr01ScreenId.S02, new Mr01ScreenSpec(Mr01ScreenId.S02, Mr01RoomType.Biology, P + "MR01_Heart_TocPanel.prefab") },
            { Mr01ScreenId.S03, new Mr01ScreenSpec(Mr01ScreenId.S03, Mr01RoomType.Biology, P + "MR01_Heart_LeftVentriclePanel.prefab") },
            { Mr01ScreenId.S04, new Mr01ScreenSpec(Mr01ScreenId.S04, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab") },
            { Mr01ScreenId.S05, new Mr01ScreenSpec(Mr01ScreenId.S05, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab") },
            { Mr01ScreenId.S06, new Mr01ScreenSpec(Mr01ScreenId.S06, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab") },
            { Mr01ScreenId.S07, new Mr01ScreenSpec(Mr01ScreenId.S07, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab") },
            { Mr01ScreenId.S08, new Mr01ScreenSpec(Mr01ScreenId.S08, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab") },
            { Mr01ScreenId.S09, new Mr01ScreenSpec(Mr01ScreenId.S09, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab") },
            // 04_HoaHoc
            { Mr01ScreenId.C01, new Mr01ScreenSpec(Mr01ScreenId.C01, Mr01RoomType.Chemistry, P + "MR01_Chem_GuidedAndMicroPanel.prefab") },
            { Mr01ScreenId.C02, new Mr01ScreenSpec(Mr01ScreenId.C02, Mr01RoomType.Chemistry, P + "MR01_Chem_SupplyPickerPanel.prefab") },
            { Mr01ScreenId.C03, new Mr01ScreenSpec(Mr01ScreenId.C03, Mr01RoomType.Chemistry, P + "MR01_Chem_SupplyPickerPanel.prefab") },
            { Mr01ScreenId.C04, new Mr01ScreenSpec(Mr01ScreenId.C04, Mr01RoomType.Chemistry, P + "MR01_Chem_ReactionStatusPanel.prefab") },
            { Mr01ScreenId.C05, new Mr01ScreenSpec(Mr01ScreenId.C05, Mr01RoomType.Chemistry, P + "MR01_Chem_MeasurementReadoutPanel.prefab") },
            // 05_ToanHoc & 06_VatLi & 07_MonKhac (K01 English, K02 History, K03 Geography all active)
            { Mr01ScreenId.T01, new Mr01ScreenSpec(Mr01ScreenId.T01, Mr01RoomType.Mathematics, P + "MR01_PhysMath_FormulaParamPanel.prefab") },
            { Mr01ScreenId.T02, new Mr01ScreenSpec(Mr01ScreenId.T02, Mr01RoomType.Mathematics, P + "MR01_PhysMath_FormulaParamPanel.prefab") },
            { Mr01ScreenId.T03, new Mr01ScreenSpec(Mr01ScreenId.T03, Mr01RoomType.Mathematics, P + "MR01_PhysMath_FormulaParamPanel.prefab") },
            { Mr01ScreenId.T04, new Mr01ScreenSpec(Mr01ScreenId.T04, Mr01RoomType.Mathematics, P + "MR01_PhysMath_FormulaParamPanel.prefab") },
            { Mr01ScreenId.T05, new Mr01ScreenSpec(Mr01ScreenId.T05, Mr01RoomType.Mathematics, P + "MR01_PhysMath_FormulaParamPanel.prefab") },
            { Mr01ScreenId.V01, new Mr01ScreenSpec(Mr01ScreenId.V01, Mr01RoomType.Physics, P + "MR01_PhysMath_FormulaParamPanel.prefab") },
            { Mr01ScreenId.V02, new Mr01ScreenSpec(Mr01ScreenId.V02, Mr01RoomType.Physics, P + "MR01_PhysMath_FormulaParamPanel.prefab") },
            { Mr01ScreenId.V03, new Mr01ScreenSpec(Mr01ScreenId.V03, Mr01RoomType.Physics, P + "MR01_PhysMath_FormulaParamPanel.prefab") },
            { Mr01ScreenId.V04, new Mr01ScreenSpec(Mr01ScreenId.V04, Mr01RoomType.Physics, P + "MR01_PhysMath_FormulaParamPanel.prefab") },
            { Mr01ScreenId.K01, new Mr01ScreenSpec(Mr01ScreenId.K01, Mr01RoomType.Lobby, P + "MR01_ExtendedSubjectsPanel.prefab") },
            { Mr01ScreenId.K02, new Mr01ScreenSpec(Mr01ScreenId.K02, Mr01RoomType.Lobby, P + "MR01_ExtendedSubjectsPanel.prefab") },
            { Mr01ScreenId.K03, new Mr01ScreenSpec(Mr01ScreenId.K03, Mr01RoomType.Geography, P + "MR01_ExtendedSubjectsPanel.prefab") },
            // 08_LamQuenThaoTac
            { Mr01ScreenId.L01, new Mr01ScreenSpec(Mr01ScreenId.L01, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab") },
            { Mr01ScreenId.L02, new Mr01ScreenSpec(Mr01ScreenId.L02, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab") },
            { Mr01ScreenId.L03, new Mr01ScreenSpec(Mr01ScreenId.L03, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab") },
            { Mr01ScreenId.L04, new Mr01ScreenSpec(Mr01ScreenId.L04, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab") },
            { Mr01ScreenId.L05, new Mr01ScreenSpec(Mr01ScreenId.L05, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab") },
            { Mr01ScreenId.L06, new Mr01ScreenSpec(Mr01ScreenId.L06, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab") },
            { Mr01ScreenId.L07, new Mr01ScreenSpec(Mr01ScreenId.L07, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab") },
            { Mr01ScreenId.L08, new Mr01ScreenSpec(Mr01ScreenId.L08, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab") },
            { Mr01ScreenId.L09, new Mr01ScreenSpec(Mr01ScreenId.L09, Mr01RoomType.Lobby, P + "MR01_PalmMenu_3x4.prefab") },
            { Mr01ScreenId.L10, new Mr01ScreenSpec(Mr01ScreenId.L10, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab") },
            { Mr01ScreenId.L11, new Mr01ScreenSpec(Mr01ScreenId.L11, Mr01RoomType.Lobby, P + "MR01_HandActionAndDock.prefab") },
            { Mr01ScreenId.L12, new Mr01ScreenSpec(Mr01ScreenId.L12, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab") },
            // 09_AURA
            { Mr01ScreenId.A01, new Mr01ScreenSpec(Mr01ScreenId.A01, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab") },
            { Mr01ScreenId.A02, new Mr01ScreenSpec(Mr01ScreenId.A02, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab") },
            { Mr01ScreenId.A03, new Mr01ScreenSpec(Mr01ScreenId.A03, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab") },
            { Mr01ScreenId.A04, new Mr01ScreenSpec(Mr01ScreenId.A04, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab") },
            { Mr01ScreenId.A05, new Mr01ScreenSpec(Mr01ScreenId.A05, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab") },
            { Mr01ScreenId.A06, new Mr01ScreenSpec(Mr01ScreenId.A06, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab") },
            { Mr01ScreenId.A07, new Mr01ScreenSpec(Mr01ScreenId.A07, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab") },
            { Mr01ScreenId.A08, new Mr01ScreenSpec(Mr01ScreenId.A08, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab") },
            // 10_HeThong_UngDung (visual content verified; U04 recording disabled)
            { Mr01ScreenId.U01, new Mr01ScreenSpec(Mr01ScreenId.U01, Mr01RoomType.SystemSettings, P + "MR01_System_SettingsAndLibraryPanel.prefab") },
            { Mr01ScreenId.U02, new Mr01ScreenSpec(Mr01ScreenId.U02, Mr01RoomType.SystemSettings, P + "MR01_System_SettingsAndLibraryPanel.prefab") },
            { Mr01ScreenId.U03, new Mr01ScreenSpec(Mr01ScreenId.U03, Mr01RoomType.ClassroomCast,  P + "MR01_Cast_ClassroomWifiQrPanel.prefab") },
            { Mr01ScreenId.U04, new Mr01ScreenSpec(Mr01ScreenId.U04, Mr01RoomType.SystemSettings, "", disabled: true) },
            { Mr01ScreenId.U05, new Mr01ScreenSpec(Mr01ScreenId.U05, Mr01RoomType.Lobby, P + "MR01_Apps_MediaHub_Proposal.prefab") },
        };

        public static int TotalCount => s_Specs.Count;
        public static IEnumerable<Mr01ScreenSpec> AllSpecs => s_Specs.Values;
        public static int ActiveCount
        {
            get
            {
                int count = 0;
                foreach (var spec in s_Specs.Values)
                    if (!spec.Disabled) count++;
                return count;
            }
        }
        public static int DisabledCount => TotalCount - ActiveCount;
        public static bool TryGet(Mr01ScreenId id, out Mr01ScreenSpec spec) => s_Specs.TryGetValue(id, out spec);
    }
}
