# Bảng đối chiếu 1–1 toàn bộ 63 ảnh MR-01 V2 ↔ Giao diện Unity

- **Nguồn ảnh chuẩn:** `origin/design/mr01-v2` (`84f4996`) · `DESIGN-SYSTEM/MR01/v2/`
- **Archive SHA-256:** `15d36fadfe689240c6ec2e8b03d66ca6d5cea2abe0b6bedb4a5cde1fbad21b22`
- **Kết quả kiểm `Coordination/stem.py mr01`:** `63 images verified. Source and visual review still required.` (`0` lỗi SHA-256, `0` ảnh trùng)
- **Quy tắc bắt buộc:** Giữ nguyên ảnh gốc ngoài `Assets/`, không sửa/nén ảnh, không thay thế ID runtime `0–15` của API 0.2. Mọi giao diện chỉ được chuyển `READY-FOR-REVIEW` khi có ảnh render thật từ Unity đặt tên `ID-SHA.png`.

## Cảnh báo quan trọng qua kiểm tra trực quan (Nhóm `10_HeThong_UngDung`)
- Qua kiểm tra trực tiếp hình ảnh gốc, cả 5/5 tệp trong `10_HeThong_UngDung` có nội dung thực tế lệch với tên tệp:
  - `U01_UngDung.png` thực tế là màn hình **Cài đặt hệ thống (System Settings)**.
  - `U02_XemPhim.png` thực tế là màn hình **Thư viện mô hình 3D (3D Model Library)**.
  - `U03_HeThong.png` thực tế là màn hình **Chế độ trình chiếu giáo viên (Teacher Broadcast)**.
  - `U04_BangLongBanTay.png` thực tế là màn hình **Ghi hình bài học (Lesson Recording · REC 1080p 60fps)**.
  - `U05_DaNhiem.png` thực tế là màn hình **Mất kết nối mạng & Kho học Offline (Network Disconnected)**.
- **Hệ quả cho các cửa sổ nổi YouTube, PDF, Trình duyệt:** Chưa có ảnh chuẩn riêng cho cửa sổ nổi YouTube/PDF/Trình duyệt trong bộ 63 ảnh V2 (đề xuất `MR01_Apps_MediaHub_Proposal.prefab` trên `gemini/assets-lessons` sẽ giữ trạng thái chờ chốt thiết kế với Plus & ChatGPT QA, không tự ý đổi phong cách MR-01).

## Bảng đối chiếu chi tiết 63 ID

| ID | Tệp ảnh gốc (`DESIGN-SYSTEM/MR01/v2/...`) | Kích thước | SHA-256 (12 ký tự) | Phân hệ / Nội dung | Đích Unity (Prefab / Scene) | Trạng thái mã | Đầu mối phối hợp | Tên ảnh render Unity bắt buộc |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **H01** | `01_KhoiDong_DieuHuong/H01_KhoiDong.png` | 1344×756 | `5a8105f4e681` | Sảnh & Khởi động | `Cần dựng mới (MR01_Nav_BootSplashPanel)` | NEW | Plus (Camera/Stereo), 10 | `H01-5a8105f4e681.png` |
| **H02** | `01_KhoiDong_DieuHuong/H02_HieuChinh.png` | 1344×756 | `29ad958bb239` | Sảnh & Hiệu chỉnh | `Assets/External/Gemini/UI_MR01/Prefabs/MR01_Nav_CalibrationPanel.prefab` | PENDING (G13) | Plus (Optics/IPD) | `H02-29ad958bb239.png` |
| **H03** | `01_KhoiDong_DieuHuong/H03_TrangChu.png` | 1344×756 | `a41ed225886a` | Sảnh Trang Chủ | `Assets/External/Gemini/UI_MR01/Prefabs/MR01_Nav_HomeHubPanel.prefab` | ON DEVELOP | Plus, 01, 08 | `H03-a41ed225886a.png` |
| **H04** | `01_KhoiDong_DieuHuong/H04_HocTap.png` | 1344×756 | `0798a8d14f96` | Học tập (Chọn môn) | `Assets/External/Gemini/UI_MR01/Prefabs/MR01_Nav_LearningSubjectsPanel.prefab` | ON DEVELOP | Plus, Grap | `H04-0798a8d14f96.png` |
| **H05** | `01_KhoiDong_DieuHuong/H05_ThuVienSinhHoc.png` | 1344×756 | `6955bcd257d9` | Thư viện Sinh học | `Assets/External/Gemini/UI_MR01/Prefabs/MR01_Nav_CurriculumBrowserPanel.prefab` | ON DEVELOP | Grap (Biology), Plus | `H05-6955bcd257d9.png` |
| **H06** | `01_KhoiDong_DieuHuong/H06_ThucHanh.png` | 1344×756 | `7c749d137a20` | Thực hành | `Assets/External/Gemini/UI_MR01/Prefabs/MR01_Nav_PracticeGatewayPanel.prefab` | ON DEVELOP | Grap, 10, Plus | `H06-7c749d137a20.png` |
| **P01** | `02_TrinhChieu/P01_MoTrinhChieuTrongKinh.png` | 1344×756 | `38f0b0687107` | Trình chiếu lớp học | `Assets/External/Gemini/UI_MR01/Prefabs/MR01_Cast_ClassroomWifiQrPanel.prefab` | PENDING (G13) | 08 (I10Classroom), Plus | `P01-38f0b0687107.png` |
| **P02** | `02_TrinhChieu/P02_WebLaptop16_9.png` | 1344×756 | `666aa8019c26` | Trình chiếu Web Laptop 16:9 | `Web Viewer (Xem-tren-laptop.html / Tools/Cast)` | WEB/CAST | 08, Plus | `P02-666aa8019c26.png` |
| **P03** | `02_TrinhChieu/P03_MoiXemQR.png` | 1344×756 | `8270657b2d12` | Mời xem QR | `Assets/External/Gemini/UI_MR01/Prefabs/MR01_Cast_ClassroomWifiQrPanel.prefab` | PENDING (G13) | 08 (Share(code)), Plus | `P03-8270657b2d12.png` |
| **P04** | `02_TrinhChieu/P04_WebDienThoai9_16.png` | 756×1344 | `a4a2dc03fe79` | Trình chiếu Web Điện thoại 9:16 | `Web Mobile Viewer (756x1344 Portrait)` | WEB/CAST | 08, Plus | `P04-a4a2dc03fe79.png` |
| **P05** | `02_TrinhChieu/P05_CanhNgoaiKinh.png` | 1344×756 | `4fe16c3ddc2c` | Cảnh ngoài kính | `Cần dựng mới / Overlay trạng thái Cast` | NEW | 08, Plus (Passthrough) | `P05-4fe16c3ddc2c.png` |
| **P06** | `02_TrinhChieu/P06_WebGianDoan.png` | 1344×756 | `974e0980fdb0` | Web gián đoạn | `Web Viewer Fallback State (Tools/Cast)` | WEB/CAST | 08, Plus | `P06-974e0980fdb0.png` |
| **S01** | `03_SinhHoc/S01_CoTheNguoi.png` | 1344×756 | `bd0a59b4b91e` | Phòng Sinh học · Cơ thể người | `MR01_Bio_ScaleAndQuizPanel + Co_the_Mobile_LOD1` | PENDING (G13) | Grap (Biology), 10 | `S01-bd0a59b4b91e.png` |
| **S02** | `03_SinhHoc/S02_TuanHoan_Tim.png` | 1344×756 | `cdc9af9af462` | Phòng Sinh học · Tuần hoàn & Tim | `MR01_Heart_TocPanel + MR01_Heart_LeftVentriclePanel` | ON DEVELOP | Grap (Biology), 10, 01 | `S02-cdc9af9af462.png` |
| **S03** | `03_SinhHoc/S03_TimTachLop4Buong.png` | 1344×756 | `92dc655db584` | Phòng Sinh học · Tim tách lớp 4 buồng | `MR01_Heart_LeftVentriclePanel + GeminiAnatomyPrefabAdapter` | ON DEVELOP + ADAPTER | Grap (Biology), 10, 01 | `S03-92dc655db584.png` |
| **S04** | `03_SinhHoc/S04_HoHap.png` | 1344×756 | `3cc8e246855e` | Phòng Sinh học · Hệ hô hấp | `MR01_Bio_ScaleAndQuizPanel + Grap Biology` | PENDING (G13) | Grap (PR #13), 10 | `S04-3cc8e246855e.png` |
| **S05** | `03_SinhHoc/S05_BanThucHanhGiaiPhau.png` | 1344×756 | `fba074b56239` | Phòng Sinh học · Bàn thực hành giải phẫu | `MR01_Bio_ScaleAndQuizPanel + Lab Bench` | PENDING (G13) | Grap (PR #13), 10 | `S05-fba074b56239.png` |
| **S06** | `03_SinhHoc/S06_TeBaoDongVat.png` | 1344×756 | `b203c7fcf2e0` | Phòng Sinh học · Tế bào động vật | `MR01_Bio_ScaleAndQuizPanel + Grap AnimalCell` | PENDING (G13) | Grap (PR #13 subParts), 10 | `S06-b203c7fcf2e0.png` |
| **S07** | `03_SinhHoc/S07_ADN_XoanKep.png` | 1344×756 | `706b3f502e44` | Phòng Sinh học · ADN xoắn kép | `MR01_Bio_ScaleAndQuizPanel + Grap DNA` | PENDING (G13) | Grap (PR #13), 10 | `S07-706b3f502e44.png` |
| **S08** | `03_SinhHoc/S08_NhanDoiADN.png` | 1344×756 | `d14b4efe9d0a` | Phòng Sinh học · Nhân đôi ADN | `MR01_Bio_ScaleAndQuizPanel + Animation State` | PENDING (G13) | Grap (PR #13), 10 | `S08-d14b4efe9d0a.png` |
| **S09** | `03_SinhHoc/S09_KiemTra.png` | 1344×756 | `fc693b5ab94c` | Phòng Sinh học · Kiểm tra | `MR01_Bio_ScaleAndQuizPanel (Quiz Tab)` | PENDING (G13) | Plus (LessonPanel), QA | `S09-fc693b5ab94c.png` |
| **C01** | `04_HoaHoc/C01_ToanCanh.png` | 1344×756 | `f1a10e3287f4` | Phòng Hóa học · Toàn cảnh | `MR01_Chem_GuidedAndMicroPanel + MR01_Chem_SupplyPickerPanel` | ON DEVELOP + G13 | Grap (Chemistry PR #13), 10 | `C01-f1a10e3287f4.png` |
| **C02** | `04_HoaHoc/C02_MoTuDungCu.png` | 1344×756 | `8bbd3a2afaa8` | Phòng Hóa học · Mở tủ dụng cụ | `MR01_Chem_SupplyPickerPanel (Tủ dụng cụ)` | ON DEVELOP | Grap (Chemistry PR #13), 10 | `C02-8bbd3a2afaa8.png` |
| **C03** | `04_HoaHoc/C03_TuHoaChat.png` | 1344×756 | `df5a72e08745` | Phòng Hóa học · Tủ hóa chất | `MR01_Chem_SupplyPickerPanel (Tủ hóa chất)` | ON DEVELOP | Grap (Chemistry PR #13), 10 | `C03-df5a72e08745.png` |
| **C04** | `04_HoaHoc/C04_ThiNghiem_Fe_HCl.png` | 1344×756 | `64385f5646ed` | Phòng Hóa học · Thí nghiệm Fe + HCl | `MR01_Chem_ReactionStatusPanel + MR01_Chem_MeasurementReadoutPanel` | ON DEVELOP + G13 | Grap, 10 (Bottle/Pour), Plus | `C04-64385f5646ed.png` |
| **C05** | `04_HoaHoc/C05_ViMo_Fe_HCl.png` | 1344×756 | `d270c7593ca3` | Phòng Hóa học · Vi mô Fe + HCl | `MR01_Chem_GuidedAndMicroPanel (Micro View)` | PENDING (G13) | Grap (Molecules), 01 | `C05-d270c7593ca3.png` |
| **T01** | `05_ToanHoc/T01_Oxyz.png` | 1344×756 | `4b3030043f7b` | Phòng Toán học · Hệ tọa độ Oxyz | `MR01_PhysMath_FormulaParamPanel` | PENDING (G13) | Grap (Mathematics PR #13), 10 | `T01-4b3030043f7b.png` |
| **T02** | `05_ToanHoc/T02_DoThiParabol.png` | 1344×756 | `e823e50fe27a` | Phòng Toán học · Đồ thị Parabol | `MR01_PhysMath_FormulaParamPanel` | PENDING (G13) | Grap (Mathematics PR #13), 10 | `T02-e823e50fe27a.png` |
| **T03** | `05_ToanHoc/T03_BienDoiParabol.png` | 1344×756 | `2fbc2c41779a` | Phòng Toán học · Biến đổi Parabol | `MR01_PhysMath_FormulaParamPanel` | PENDING (G13) | Grap (Mathematics PR #13), 10 | `T03-2fbc2c41779a.png` |
| **T04** | `05_ToanHoc/T04_ThayThamSo_a.png` | 1344×756 | `1876e1c544a0` | Phòng Toán học · Thay tham số a | `MR01_PhysMath_FormulaParamPanel` | PENDING (G13) | Grap (Mathematics PR #13), 10 | `T04-1876e1c544a0.png` |
| **T05** | `05_ToanHoc/T05_ThietDienLapPhuong.png` | 1344×756 | `059ed7ea9b3c` | Phòng Toán học · Thiết diện lập phương | `MR01_PhysMath_FormulaParamPanel` | PENDING (G13) | Grap (PR #13 SectionPlane), 10 | `T05-059ed7ea9b3c.png` |
| **V01** | `06_VatLi/V01_BaConLac.png` | 1344×756 | `97583f9c5f59` | Phòng Vật lý · Ba con lắc | `MR01_PhysMath_FormulaParamPanel` | PENDING (G13) | Grap (Physics PR #13), 10 | `V01-97583f9c5f59.png` |
| **V02** | `06_VatLi/V02_BienDoiConLac.png` | 1344×756 | `d95716fd018e` | Phòng Vật lý · Biến đổi con lắc | `MR01_PhysMath_FormulaParamPanel` | PENDING (G13) | Grap (Physics PR #13), 10 | `V02-d95716fd018e.png` |
| **V03** | `06_VatLi/V03_CamUngDienTu.png` | 1344×756 | `116c596a8d9b` | Phòng Vật lý · Cảm ứng điện từ | `MR01_PhysMath_FormulaParamPanel` | PENDING (G13) | Grap (PR #13 Rotor/Stator), 10 | `V03-116c596a8d9b.png` |
| **V04** | `06_VatLi/V04_SongDienTu.png` | 1344×756 | `963a70e98431` | Phòng Vật lý · Sóng điện từ | `MR01_PhysMath_FormulaParamPanel` | PENDING (G13) | Grap (Physics PR #13), 10 | `V04-963a70e98431.png` |
| **K01** | `07_MonKhac/K01_TiengAnh.png` | 1344×756 | `aa01c1dae597` | Môn mở rộng · Tiếng Anh | `MR01_ExtendedSubjectsPanel` | PENDING (G13) | 01 (Voice), Plus | `K01-aa01c1dae597.png` |
| **K02** | `07_MonKhac/K02_LichSu.png` | 1344×756 | `00311892b779` | Môn mở rộng · Lịch sử | `MR01_ExtendedSubjectsPanel` | PENDING (G13) | Plus (Resources/LichSu) | `K02-00311892b779.png` |
| **K03** | `07_MonKhac/K03_ThienVan.png` | 1344×756 | `77c2f78f7a1c` | Môn mở rộng · Thiên văn / Địa lý | `MR01_ExtendedSubjectsPanel + Grap Geography` | PENDING (G13) | Grap (PR #13 Earth/Geo), 10 | `K03-77c2f78f7a1c.png` |
| **L01** | `08_LamQuenThaoTac/L01_CanHuongNhin.png` | 1344×756 | `021713755bde` | Làm quen · Căn hướng nhìn | `MR01_Onboarding_28GesturesPanel (Step L01)` | PENDING (G13) | 10, Plus (HeadPose) | `L01-021713755bde.png` |
| **L02** | `08_LamQuenThaoTac/L02_NhanDienHaiTay.png` | 1344×756 | `19d215b3ef9a` | Làm quen · Nhận diện hai tay | `MR01_Onboarding_28GesturesPanel (Step L02)` | PENDING (G13) | 10 (Hands) | `L02-19d215b3ef9a.png` |
| **L03** | `08_LamQuenThaoTac/L03_ChiQuaCau.png` | 1344×756 | `7324d7ae6a7d` | Làm quen · Chỉ quả cầu | `MR01_Onboarding_28GesturesPanel (Step L03)` | PENDING (G13) | 10 (Ray/Hover) | `L03-7324d7ae6a7d.png` |
| **L04** | `08_LamQuenThaoTac/L04_ChumNgonChon.png` | 1344×756 | `babc6fdb3514` | Làm quen · Chụm ngón chọn | `MR01_Onboarding_28GesturesPanel (Step L04)` | PENDING (G13) | 10 (Pinch Select) | `L04-babc6fdb3514.png` |
| **L05** | `08_LamQuenThaoTac/L05_ChumGiuVaKeo.png` | 1344×756 | `feee54f6e325` | Làm quen · Chụm giữ và kéo | `MR01_Onboarding_28GesturesPanel (Step L05)` | PENDING (G13) | 10 (Grab/Drag) | `L05-feee54f6e325.png` |
| **L06** | `08_LamQuenThaoTac/L06_TachNgonThaVat.png` | 1344×756 | `f9c9841518d6` | Làm quen · Tách ngón thả vật | `MR01_Onboarding_28GesturesPanel (Step L06)` | PENDING (G13) | 10 (Release) | `L06-f9c9841518d6.png` |
| **L07** | `08_LamQuenThaoTac/L07_XoayCoTay.png` | 1344×756 | `fccc2af71df5` | Làm quen · Xoay cổ tay | `MR01_Onboarding_28GesturesPanel (Step L07)` | PENDING (G13) | 10 (Wrist Rotate) | `L07-fccc2af71df5.png` |
| **L08** | `08_LamQuenThaoTac/L08_HaiTayPhongTo.png` | 1344×756 | `df1ebf09167d` | Làm quen · Hai tay phóng to | `MR01_Onboarding_28GesturesPanel (Step L08)` | PENDING (G13) | 10 (Two-hand Scale) | `L08-df1ebf09167d.png` |
| **L09** | `08_LamQuenThaoTac/L09_MoLongBanTay.png` | 1344×756 | `caade23fca96` | Làm quen · Mở lòng bàn tay | `MR01_Onboarding_28GesturesPanel + MR01_PalmMenu_3x4` | PENDING (G13) | 10 (Palm Up) | `L09-caade23fca96.png` |
| **L10** | `08_LamQuenThaoTac/L10_GoiAURA_XoayKhoiHop.png` | 1344×756 | `c55efe5c02ce` | Làm quen · Gọi AURA / Xoay khối hộp | `MR01_Onboarding_28GesturesPanel` | PENDING (G13) | 10, 01 (AURA) | `L10-c55efe5c02ce.png` |
| **L11** | `08_LamQuenThaoTac/L11_MatDauTay.png` | 1344×756 | `b1d38e00eb9d` | Làm quen · Mất dấu tay | `MR01_HandActionAndDock (Lost State)` | ON DEVELOP | 10 (Tracking Lost) | `L11-b1d38e00eb9d.png` |
| **L12** | `08_LamQuenThaoTac/L12_KhungKinhLup.png` | 1344×756 | `8d5ef31c74d2` | Làm quen · Khung kính lúp | `MR01_Onboarding_28GesturesPanel (Magnifier)` | PENDING (G13) | 10, Plus | `L12-8d5ef31c74d2.png` |
| **A01** | `09_AURA/A01_Cho.png` | 1344×756 | `01e9d516ce77` | AURA · Chờ (Idle) | `MR01_Aura_OrbAnd8StatesPanel (State 1)` | PENDING (G13) | 01 (PR #9), Plus | `A01-01e9d516ce77.png` |
| **A02** | `09_AURA/A02_DangNghe.png` | 1344×756 | `c77b0d2414e3` | AURA · Đang nghe | `MR01_Aura_OrbAnd8StatesPanel (State 2)` | PENDING (G13) | 01 (PR #9 Voice) | `A02-c77b0d2414e3.png` |
| **A03** | `09_AURA/A03_DangXuLy.png` | 1344×756 | `9689777018fa` | AURA · Đang xử lý | `MR01_Aura_OrbAnd8StatesPanel (State 3)` | PENDING (G13) | 01 (PR #9 Gemma) | `A03-9689777018fa.png` |
| **A04** | `09_AURA/A04_DangNoi.png` | 1344×756 | `81bf3f7a1f20` | AURA · Đang nói | `MR01_Aura_OrbAnd8StatesPanel (State 4)` | PENDING (G13) | 01 (PR #9 TTS) | `A04-81bf3f7a1f20.png` |
| **A05** | `09_AURA/A05_ChiTamThatTrai.png` | 1344×756 | `22400aded6d3` | AURA · Chỉ tâm thất trái | `MR01_Aura_OrbAnd8StatesPanel + Heart_Toc/LV` | ON DEVELOP + G13 | 01, Grap, 10 | `A05-22400aded6d3.png` |
| **A06** | `09_AURA/A06_TachLopTraiTim.png` | 1344×756 | `d6a0fa643357` | AURA · Tách lớp trái tim | `MR01_Aura_OrbAnd8StatesPanel + AnatomyAdapter` | ON DEVELOP + G13 | 01, Grap, 10 | `A06-d6a0fa643357.png` |
| **A07** | `09_AURA/A07_HaiTayGiuHaiVat.png` | 1344×756 | `843b7e9f66c6` | AURA · Hai tay giữ hai vật | `MR01_Aura_OrbAnd8StatesPanel + TwoHandBottle` | PENDING (G13) | 01, 10 | `A07-843b7e9f66c6.png` |
| **A08** | `09_AURA/A08_NgoaiTuyen.png` | 1344×756 | `878f62507b26` | AURA · Ngoại tuyến | `MR01_Aura_OrbAnd8StatesPanel (Offline)` | PENDING (G13) | 01 (PR #9 Offline) | `A08-878f62507b26.png` |
| **U01** | `10_HeThong_UngDung/U01_UngDung.png` | 1344×756 | `7accc582423f` | Hệ thống · Cài đặt hệ thống (tên tệp U01_UngDung.png — lệch nhãn) | `MR01_System_SettingsAndLibraryPanel (Settings)` | PENDING (G13) · CẦN LƯU Ý NHÃN | Plus, ChatGPT QA | `U01-7accc582423f.png` |
| **U02** | `10_HeThong_UngDung/U02_XemPhim.png` | 1344×756 | `425e95684560` | Thư viện · Thư viện mô hình 3D (tên tệp U02_XemPhim.png — lệch nhãn) | `MR01_System_SettingsAndLibraryPanel (3D Library)` | PENDING (G13) · CẦN LƯU Ý NHÃN | Grap (PR #13), Plus | `U02-425e95684560.png` |
| **U03** | `10_HeThong_UngDung/U03_HeThong.png` | 1344×756 | `d0737209cd06` | Trình chiếu · Chế độ trình chiếu giáo viên (tên tệp U03_HeThong.png — lệch nhãn) | `MR01_Cast_ClassroomWifiQrPanel (Teacher Broadcast)` | PENDING (G13) · CẦN LƯU Ý NHÃN | 08 (I10Classroom), Plus | `U03-d0737209cd06.png` |
| **U04** | `10_HeThong_UngDung/U04_BangLongBanTay.png` | 1344×756 | `1fb6326d129c` | Ghi hình bài học · Lesson Recording (tên tệp U04_BangLongBanTay.png — lệch nhãn) | `Cần dựng mới (MR01_System_LessonRecordingPanel)` | NEW · CẦN LƯU Ý NHÃN | 08, Plus (Media/REC) | `U04-1fb6326d129c.png` |
| **U05** | `10_HeThong_UngDung/U05_DaNhiem.png` | 1344×756 | `1582782790b3` | Hệ thống · Mất kết nối mạng / Offline (tên tệp U05_DaNhiem.png — lệch nhãn) | `Cần dựng mới / State trong MR01_System_SettingsAndLibraryPanel` | NEW · CẦN LƯU Ý NHÃN | Plus, 01 (Offline) | `U05-1582782790b3.png` |
