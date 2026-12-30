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
        public readonly string TitleVi;
        public readonly string EntryPath;

        public Mr01ScreenSpec(
            Mr01ScreenId id,
            Mr01RoomType room,
            string prefabPath,
            bool isPortrait = false,
            bool disabled = false,
            string titleVi = "",
            string entryPath = "")
        {
            Id = id;
            Room = room;
            PrefabPath = prefabPath;
            IsPortrait = isPortrait;
            Disabled = disabled;
            TitleVi = titleVi ?? string.Empty;
            EntryPath = entryPath ?? string.Empty;
        }
    }

    /// <summary>
    /// Complete 63-screen MR-01 V2 runtime registry (H01..U05): 62 active screens, U04 disabled.
    /// Synchronized with 03-MATRIX-63ID.csv (V25.3 Logic Spec): fixes R2 mapping drift on
    /// S06-S08, V01-V04, P02-P04, A05-A07, K03, and U01/U02/U03/U05 while keeping U04 locked
    /// across all entry points and L09 palm menu active.
    /// </summary>
    public static class Mr01ScreenCatalog
    {
        const string P = "Assets/External/Gemini/UI_MR01/Prefabs/";

        static readonly Dictionary<Mr01ScreenId, Mr01ScreenSpec> s_Specs = new Dictionary<Mr01ScreenId, Mr01ScreenSpec>
        {
            // 01_KhoiDong_DieuHuong
            { Mr01ScreenId.H01, new Mr01ScreenSpec(Mr01ScreenId.H01, Mr01RoomType.Lobby, P + "MR01_Nav_HomeHubPanel.prefab", titleVi: "Khởi động", entryPath: "Mở ứng dụng") },
            { Mr01ScreenId.H02, new Mr01ScreenSpec(Mr01ScreenId.H02, Mr01RoomType.Lobby, P + "MR01_Nav_CalibrationPanel.prefab", titleVi: "Hiệu chỉnh", entryPath: "H01 / Hệ thống") },
            { Mr01ScreenId.H03, new Mr01ScreenSpec(Mr01ScreenId.H03, Mr01RoomType.Lobby, P + "MR01_Nav_HomeHubPanel.prefab", titleVi: "Trang chủ", entryPath: "Khởi động / menu nhanh") },
            { Mr01ScreenId.H04, new Mr01ScreenSpec(Mr01ScreenId.H04, Mr01RoomType.Lobby, P + "MR01_Nav_LearningSubjectsPanel.prefab", titleVi: "Học tập", entryPath: "H03 / Thư viện") },
            { Mr01ScreenId.H05, new Mr01ScreenSpec(Mr01ScreenId.H05, Mr01RoomType.Biology, P + "MR01_Nav_CurriculumBrowserPanel.prefab", titleVi: "Thư viện Sinh học", entryPath: "H04 > Sinh học") },
            { Mr01ScreenId.H06, new Mr01ScreenSpec(Mr01ScreenId.H06, Mr01RoomType.Lobby, P + "MR01_Nav_PracticeGatewayPanel.prefab", titleVi: "Thực hành", entryPath: "H03") },

            // 02_TrinhChieu (CAST — no code entry on headset; laptop approval + QR for up to 3 viewers)
            { Mr01ScreenId.P01, new Mr01ScreenSpec(Mr01ScreenId.P01, Mr01RoomType.ClassroomCast, P + "MR01_Cast_ClassroomWifiQrPanel.prefab", titleVi: "Mở trình chiếu trong kính", entryPath: "H03 / menu nhanh") },
            { Mr01ScreenId.P02, new Mr01ScreenSpec(Mr01ScreenId.P02, Mr01RoomType.ClassroomCast, P + "MR01_Cast_ClassroomWifiQrPanel.prefab", titleVi: "Web Laptop 16:9", entryPath: "Laptop khi kính yêu cầu") },
            { Mr01ScreenId.P03, new Mr01ScreenSpec(Mr01ScreenId.P03, Mr01RoomType.ClassroomCast, P + "MR01_Cast_ClassroomWifiQrPanel.prefab", titleVi: "Mời xem QR", entryPath: "Laptop > Người xem") },
            { Mr01ScreenId.P04, new Mr01ScreenSpec(Mr01ScreenId.P04, Mr01RoomType.ClassroomCast, P + "MR01_Cast_ClassroomWifiQrPanel.prefab", isPortrait: true, titleVi: "Web điện thoại 9:16", entryPath: "Quét QR từ laptop") },
            { Mr01ScreenId.P05, new Mr01ScreenSpec(Mr01ScreenId.P05, Mr01RoomType.ClassroomCast, P + "MR01_Cast_ClassroomWifiQrPanel.prefab", titleVi: "Cảnh ngoài kính", entryPath: "Sau ghép thành công") },
            { Mr01ScreenId.P06, new Mr01ScreenSpec(Mr01ScreenId.P06, Mr01RoomType.ClassroomCast, P + "MR01_Cast_ClassroomWifiQrPanel.prefab", titleVi: "Web gián đoạn", entryPath: "Mất kết nối") },

            // 03_SinhHoc (free-practice MR dissection lab with 3D cabinets)
            { Mr01ScreenId.S01, new Mr01ScreenSpec(Mr01ScreenId.S01, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab", titleVi: "Cơ thể người", entryPath: "Thư viện Sinh") },
            { Mr01ScreenId.S02, new Mr01ScreenSpec(Mr01ScreenId.S02, Mr01RoomType.Biology, P + "MR01_Heart_TocPanel.prefab", titleVi: "Tuần hoàn - Tim", entryPath: "Thư viện Sinh > Tim") },
            { Mr01ScreenId.S03, new Mr01ScreenSpec(Mr01ScreenId.S03, Mr01RoomType.Biology, P + "MR01_Heart_LeftVentriclePanel.prefab", titleVi: "Tim tách lớp 4 buồng", entryPath: "S02 > Giải phẫu") },
            { Mr01ScreenId.S04, new Mr01ScreenSpec(Mr01ScreenId.S04, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab", titleVi: "Hô hấp", entryPath: "Thư viện Sinh > Phổi") },
            { Mr01ScreenId.S05, new Mr01ScreenSpec(Mr01ScreenId.S05, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab", titleVi: "Bàn thực hành giải phẫu", entryPath: "Sinh > Thực hành") },
            { Mr01ScreenId.S06, new Mr01ScreenSpec(Mr01ScreenId.S06, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab", titleVi: "Tế bào động vật", entryPath: "Sinh > Mô hình") },
            { Mr01ScreenId.S07, new Mr01ScreenSpec(Mr01ScreenId.S07, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab", titleVi: "ADN xoắn kép", entryPath: "Sinh > Mô hình") },
            { Mr01ScreenId.S08, new Mr01ScreenSpec(Mr01ScreenId.S08, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab", titleVi: "Nhân đôi ADN", entryPath: "S07 > Mô phỏng") },
            { Mr01ScreenId.S09, new Mr01ScreenSpec(Mr01ScreenId.S09, Mr01RoomType.Biology, P + "MR01_Bio_ScaleAndQuizPanel.prefab", titleVi: "Kiểm tra", entryPath: "Sinh > Kiến thức") },

            // 04_HoaHoc (free-practice MR chemistry lab with 3D apparatus & reagent cabinets)
            { Mr01ScreenId.C01, new Mr01ScreenSpec(Mr01ScreenId.C01, Mr01RoomType.Chemistry, P + "MR01_Chem_GuidedAndMicroPanel.prefab", titleVi: "Toàn cảnh Hóa", entryPath: "Học tập / Thực hành") },
            { Mr01ScreenId.C02, new Mr01ScreenSpec(Mr01ScreenId.C02, Mr01RoomType.Chemistry, P + "MR01_Chem_SupplyPickerPanel.prefab", titleVi: "Mở tủ dụng cụ", entryPath: "C01 > Dụng cụ / chỉ tủ") },
            { Mr01ScreenId.C03, new Mr01ScreenSpec(Mr01ScreenId.C03, Mr01RoomType.Chemistry, P + "MR01_Chem_SupplyPickerPanel.prefab", titleVi: "Tủ hóa chất", entryPath: "C01 > Hóa chất / chỉ tủ") },
            { Mr01ScreenId.C04, new Mr01ScreenSpec(Mr01ScreenId.C04, Mr01RoomType.Chemistry, P + "MR01_Chem_ReactionStatusPanel.prefab", titleVi: "Thí nghiệm Fe HCl", entryPath: "C01 > Thí nghiệm / tự do") },
            { Mr01ScreenId.C05, new Mr01ScreenSpec(Mr01ScreenId.C05, Mr01RoomType.Chemistry, P + "MR01_Chem_MeasurementReadoutPanel.prefab", titleVi: "Vi mô Fe HCl", entryPath: "C04 > Vi mô/đo") },

            // 05_ToanHoc & 06_VatLi & 07_MonKhac
            { Mr01ScreenId.T01, new Mr01ScreenSpec(Mr01ScreenId.T01, Mr01RoomType.Mathematics, P + "MR01_PhysMath_FormulaParamPanel.prefab", titleVi: "Oxyz", entryPath: "Toán > Hình học") },
            { Mr01ScreenId.T02, new Mr01ScreenSpec(Mr01ScreenId.T02, Mr01RoomType.Mathematics, P + "MR01_PhysMath_FormulaParamPanel.prefab", titleVi: "Đồ thị parabol", entryPath: "Toán > Đồ thị") },
            { Mr01ScreenId.T03, new Mr01ScreenSpec(Mr01ScreenId.T03, Mr01RoomType.Mathematics, P + "MR01_PhysMath_FormulaParamPanel.prefab", titleVi: "Biến đổi parabol", entryPath: "T02 > Mô phỏng") },
            { Mr01ScreenId.T04, new Mr01ScreenSpec(Mr01ScreenId.T04, Mr01RoomType.Mathematics, P + "MR01_PhysMath_FormulaParamPanel.prefab", titleVi: "Thay tham số a", entryPath: "T02/T03") },
            { Mr01ScreenId.T05, new Mr01ScreenSpec(Mr01ScreenId.T05, Mr01RoomType.Mathematics, P + "MR01_PhysMath_FormulaParamPanel.prefab", titleVi: "Thiết diện lập phương", entryPath: "Toán > Hình học") },
            { Mr01ScreenId.V01, new Mr01ScreenSpec(Mr01ScreenId.V01, Mr01RoomType.Physics, P + "MR01_PhysMath_FormulaParamPanel.prefab", titleVi: "Ba con lắc", entryPath: "Vật lý > Cơ học") },
            { Mr01ScreenId.V02, new Mr01ScreenSpec(Mr01ScreenId.V02, Mr01RoomType.Physics, P + "MR01_PhysMath_FormulaParamPanel.prefab", titleVi: "Biến đổi con lắc", entryPath: "V01 > Thông số") },
            { Mr01ScreenId.V03, new Mr01ScreenSpec(Mr01ScreenId.V03, Mr01RoomType.Physics, P + "MR01_PhysMath_FormulaParamPanel.prefab", titleVi: "Cảm ứng điện từ", entryPath: "Vật lý > Điện từ") },
            { Mr01ScreenId.V04, new Mr01ScreenSpec(Mr01ScreenId.V04, Mr01RoomType.Physics, P + "MR01_PhysMath_FormulaParamPanel.prefab", titleVi: "Sóng điện từ", entryPath: "Vật lý > Điện từ") },
            { Mr01ScreenId.K01, new Mr01ScreenSpec(Mr01ScreenId.K01, Mr01RoomType.Lobby, P + "MR01_ExtendedSubjectsPanel.prefab", titleVi: "Tiếng Anh", entryPath: "Học tập > Tiếng Anh") },
            { Mr01ScreenId.K02, new Mr01ScreenSpec(Mr01ScreenId.K02, Mr01RoomType.Lobby, P + "MR01_ExtendedSubjectsPanel.prefab", titleVi: "Lịch sử", entryPath: "Học tập > Lịch sử") },
            { Mr01ScreenId.K03, new Mr01ScreenSpec(Mr01ScreenId.K03, Mr01RoomType.Geography, P + "MR01_ExtendedSubjectsPanel.prefab", titleVi: "Thiên văn/Địa lý", entryPath: "Học tập > Địa lý") },

            // 08_LamQuenThaoTac (MATRIX-28 onboarding; L09 palm menu independent of disabled U04)
            { Mr01ScreenId.L01, new Mr01ScreenSpec(Mr01ScreenId.L01, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab", titleVi: "Căn hướng nhìn", entryPath: "Thực hành > Làm quen") },
            { Mr01ScreenId.L02, new Mr01ScreenSpec(Mr01ScreenId.L02, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab", titleVi: "Nhận diện hai tay", entryPath: "L01 > Tiếp") },
            { Mr01ScreenId.L03, new Mr01ScreenSpec(Mr01ScreenId.L03, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab", titleVi: "Chỉ quả cầu", entryPath: "L02 > Tiếp") },
            { Mr01ScreenId.L04, new Mr01ScreenSpec(Mr01ScreenId.L04, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab", titleVi: "Chụm ngón chọn", entryPath: "L03 > Tiếp") },
            { Mr01ScreenId.L05, new Mr01ScreenSpec(Mr01ScreenId.L05, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab", titleVi: "Chụm giữ và kéo", entryPath: "L04 > Tiếp") },
            { Mr01ScreenId.L06, new Mr01ScreenSpec(Mr01ScreenId.L06, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab", titleVi: "Tách ngón thả vật", entryPath: "L05 > Tiếp") },
            { Mr01ScreenId.L07, new Mr01ScreenSpec(Mr01ScreenId.L07, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab", titleVi: "Xoay cổ tay", entryPath: "L06 > Tiếp") },
            { Mr01ScreenId.L08, new Mr01ScreenSpec(Mr01ScreenId.L08, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab", titleVi: "Hai tay phóng to", entryPath: "L07 > Tiếp") },
            { Mr01ScreenId.L09, new Mr01ScreenSpec(Mr01ScreenId.L09, Mr01RoomType.Lobby, P + "MR01_PalmMenu_3x4.prefab", titleVi: "Mở lòng bàn tay", entryPath: "L08 > Tiếp / palm") },
            { Mr01ScreenId.L10, new Mr01ScreenSpec(Mr01ScreenId.L10, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab", titleVi: "Gọi AURA xoay khối hộp", entryPath: "L09 > Tiếp") },
            { Mr01ScreenId.L11, new Mr01ScreenSpec(Mr01ScreenId.L11, Mr01RoomType.Lobby, P + "MR01_HandActionAndDock.prefab", titleVi: "Mất dấu tay", entryPath: "L10 > Tiếp") },
            { Mr01ScreenId.L12, new Mr01ScreenSpec(Mr01ScreenId.L12, Mr01RoomType.Lobby, P + "MR01_Onboarding_28GesturesPanel.prefab", titleVi: "Khung kính lúp", entryPath: "L11 > Tiếp / menu") },

            // 09_AURA
            { Mr01ScreenId.A01, new Mr01ScreenSpec(Mr01ScreenId.A01, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab", titleVi: "Chờ", entryPath: "Orb") },
            { Mr01ScreenId.A02, new Mr01ScreenSpec(Mr01ScreenId.A02, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab", titleVi: "Đang nghe", entryPath: "A01 / nói") },
            { Mr01ScreenId.A03, new Mr01ScreenSpec(Mr01ScreenId.A03, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab", titleVi: "Đang xử lý", entryPath: "Sau nhận giọng") },
            { Mr01ScreenId.A04, new Mr01ScreenSpec(Mr01ScreenId.A04, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab", titleVi: "Đang nói", entryPath: "Sau có phản hồi") },
            { Mr01ScreenId.A05, new Mr01ScreenSpec(Mr01ScreenId.A05, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab", titleVi: "Chỉ tâm thất trái", entryPath: "Sinh > AURA theo ngữ cảnh") },
            { Mr01ScreenId.A06, new Mr01ScreenSpec(Mr01ScreenId.A06, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab", titleVi: "Tách lớp trái tim", entryPath: "Sinh > AURA theo ngữ cảnh") },
            { Mr01ScreenId.A07, new Mr01ScreenSpec(Mr01ScreenId.A07, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab", titleVi: "Hai tay giữ hai vật", entryPath: "AURA + H09") },
            { Mr01ScreenId.A08, new Mr01ScreenSpec(Mr01ScreenId.A08, Mr01RoomType.Aura, P + "MR01_Aura_OrbAnd8StatesPanel.prefab", titleVi: "Ngoại tuyến", entryPath: "AURA > Offline/mất mạng") },

            // 10_HeThong_UngDung (aligned with 03-MATRIX-63ID.csv; U04 strictly disabled across all paths)
            { Mr01ScreenId.U01, new Mr01ScreenSpec(Mr01ScreenId.U01, Mr01RoomType.Lobby, P + "MR01_Apps_MediaHub_Proposal.prefab", titleVi: "Ứng dụng", entryPath: "H03 > Ứng dụng") },
            { Mr01ScreenId.U02, new Mr01ScreenSpec(Mr01ScreenId.U02, Mr01RoomType.Lobby, P + "MR01_Apps_MediaHub_Proposal.prefab", titleVi: "Xem phim", entryPath: "U01 > Xem phim") },
            { Mr01ScreenId.U03, new Mr01ScreenSpec(Mr01ScreenId.U03, Mr01RoomType.SystemSettings, P + "MR01_System_SettingsAndLibraryPanel.prefab", titleVi: "Hệ thống", entryPath: "H03 > Hệ thống") },
            { Mr01ScreenId.U04, new Mr01ScreenSpec(Mr01ScreenId.U04, Mr01RoomType.SystemSettings, "", disabled: true, titleVi: "Vô hiệu hóa theo chỉ thị hiện hành", entryPath: "Không có đường truy cập") },
            { Mr01ScreenId.U05, new Mr01ScreenSpec(Mr01ScreenId.U05, Mr01RoomType.Lobby, P + "MR01_Apps_MediaHub_Proposal.prefab", titleVi: "Đa nhiệm", entryPath: "U01 > Đa nhiệm") },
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
        public static bool IsBlocked(Mr01ScreenId id) => !TryGet(id, out var spec) || spec.Disabled;
    }
}
