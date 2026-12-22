# HANDOFF REPORT — G13.1 (BIOLOGY 3D LIBRARY & MR-01 MAIN NAVIGATION UI)

- **Người gửi**: `gemini` (Antigravity)
- **Người nhận**: `plus` (`codex/integration`)
- **Nhánh**: `gemini/assets-lessons`
- **Checkpoint**: `G13.1`
- **Môi trường kiểm thử**:
  - `UNITY_6000_DESKTOP_BATCHMODE` (`Unity 6000.6.8f1`): **PASS**
  - `HONOR Magic6 Pro`: **NOT TESTED** (chờ Plus nối scene chính và đóng APK kiểm thử thiết bị thật)

---

## 1. Tóm tắt bàn giao G13.1

1. **Thư viện mô hình 3D Sinh học mở rộng (14 Prefab mới trong `Assets/External/Gemini/BiologyG13/Prefabs/`, cộng với 3 Prefab G12 Tim 38 node / Cơ thể / Phổi = 17 Prefab Sinh học 1:1m)**:
   - **Tải thực tế từ nguồn mở có giấy phép rõ ràng & lưu trữ nguyên bản**:
     - **Human Reference Atlas / Allen Institute / NIH 3D (CC BY 4.0)** lưu bản gốc `.glb` tại `Tools/Gemini/R13/Originals_HRA_PDB/`: Não bộ Allen (`3d-allen-m-brain.glb` → giảm đa giác `656k` xuống `119k LOD0` / `23.9k LOD1`), Tủy sống 30 đốt thần kinh (`3d-vh-m-spinal-cord.glb`), Thận trái giải phẫu 22 cấu trúc (`3d-vh-m-kidney-l.glb`), Hệ hô hấp đầy đủ 58 thùy/phế quản/khí quản (`3d-vh-m-lung.glb`), Khung xương chậu 14 xương (`3d-vh-m-pelvis.glb`).
     - **RCSB Protein Data Bank (CC0 1.0 Public Domain)**: Cấu trúc tinh thể học tia X phân tử **ARN vận chuyển (`1EHZ.pdb` — tRNA)** chuyển đổi sang ống sườn photphodiester + bậc thang bazơ `LOD0/LOD1`.
     - **Poly Haven (CC0 1.0 Public Domain)**: Kính lúp cầm tay (`magnifying_glass_01_1k.fbx`) và Kính hiển vi phòng thí nghiệm (`industrial_microscope_1k.fbx`) nén texture 1024px.
     - **Kế thừa & tối ưu FBX NIH 3D sẵn có**: Gan + Tĩnh mạch cửa + Động mạch gan + Tĩnh mạch gan (`MR01_Bio_Liver.prefab`) và Mắt trái giải phẫu (`MR01_Bio_EyeLeft.prefab`).
     - **Bổ sung đầy đủ cấp độ Tế bào, Di truyền & Dụng cụ giải phẫu ảo**: Tế bào thực vật nhân thực cắt lớp (`MR01_Bio_PlantCell.prefab`), Chạc ba tái bản ADN (`MR01_Bio_DnaReplicationFork.prefab` cho `S08`), Nhiễm sắc thể kì giữa (`MR01_Bio_Chromosome.prefab`), Bộ dụng cụ thực hành giải phẫu ảo khay + dao mổ + nhíp + kim mũi mác (`MR01_Bio_DissectionKit.prefab` cho `S05`).
   - **Tuân thủ nghiêm ngặt phân tách chuyên môn (`PHAN-TICH-R12.md` & `NGHIEM-THU #27`)**:
     - Nhóm **Giải phẫu cơ thể & Giải phẫu ảo (`S01–S05`)** tách riêng hoàn toàn khỏi nhóm **Tế bào & Phân tử Di truyền (`S06–S08`)** trong `biology-g13-manifest.json` (`domain: "anatomy_organ"` / `"anatomy_dissection"` vs `"cell_biology"` / `"molecular_genetics"`). Tuyệt đối không đưa khay/dụng cụ giải phẫu vào bài Tế bào / ADN / ARN.

2. **6 Prefab Giao diện Không gian MR-01 (`H01–H06`, `S01–S09`) trong `Assets/External/Gemini/UI_MR01/Prefabs/`**:
   - Đính sẵn `GazeCanvas` + `GeminiMr01UiAdapter` (tự quét toàn bộ `M3Button`, không phụ thuộc scene chính hay Core).
   - Ảnh chụp render thực tế từ camera URP Unity 6000.6.8f1:
     - `Assets/External/Gemini/UI_MR01/Preview/g13_1_home_navigation_unity.png`
     - `Assets/External/Gemini/UI_MR01/Preview/g13_1_biology_library_unity.png`

---

## 2. Danh mục 14 Prefab 3D Sinh học G13.1 & GUID

| Prefab (`Assets/External/Gemini/BiologyG13/Prefabs/`) | GUID `.meta` | Tham chiếu MR-01 | Đa giác `LOD0 / LOD1` | Số `BoxCollider` | Kích thước chuẩn `1:1m` |
| --- | --- | --- | --- | --- | --- |
| `MR01_Bio_BrainAllen.prefab` | `1c80d4583a5c2f846ba4aa733c796488` | `S01` | 119,717 / 23,661 | 3 | `0.136 x 0.145 x 0.167 m` |
| `MR01_Bio_SpinalCord.prefab` | `5b9d4b8aaab3a9b46831ef23a8b3a4de` | `S01` | 716 / 131 | 2 | `0.019 x 0.462 x 0.075 m` |
| `MR01_Bio_KidneyLeft.prefab` | `14c1549cd12462d4ebe5d304ac1bd272` | `S01` | 44,249 / 14,320 | 2 | `0.076 x 0.106 x 0.082 m` |
| `MR01_Bio_LungCompleteHRA.prefab` | `fbfc12c31673df84d998f47221d53950` | `S04` | 20,324 / 6,846 | 2 | `0.259 x 0.228 x 0.190 m` |
| `MR01_Bio_PelvisSkeletal.prefab` | `3c5227eb89d3e4a4f8de92f7bd4f1bb8` | `S01` | 34,017 / 9,048 | 2 | `0.282 x 0.218 x 0.172 m` |
| `MR01_Bio_tRNA_1EHZ.prefab` | `181b3c0c09605b844a9af8d040a766fb` | `S07` | 14,860 / 5,940 | 1 | `0.206 x 0.216 x 0.322 m` |
| `MR01_Bio_PlantCell.prefab` | `5ef7fb1daa727644f9910d87168fc827` | `S06` | 1,836 / 648 | 2 | `0.280 x 0.120 x 0.220 m` |
| `MR01_Bio_DissectionKit.prefab` | `ca7cc9321f3ed5e4fb2168f6cb8167f5` | `S05` | 240 / 168 | 2 | `0.380 x 0.027 x 0.260 m` |
| `MR01_Bio_DnaReplicationFork.prefab` | `60d2dda258774c8428fe1af2635524ec` | `S08` | 1,600 / 912 | 2 | `0.447 x 0.390 x 0.087 m` |
| `MR01_Bio_Chromosome.prefab` | `1d8095a84df6d4f4395b4094ef44bf08` | `S07` | 180 / 84 | 2 | `0.139 x 0.280 x 0.042 m` |
| `MR01_Bio_Liver.prefab` | `8fa63936d89c68a4d8ba1a5016ee51f9` | `S01` | 75,796 / 75,796 | 27 | `0.191 x 0.175 x 0.202 m` |
| `MR01_Bio_EyeLeft.prefab` | `1b8d7dd98913b0f4db045eef3a409d00` | `S01` | 346,625 / 60,970 | 26 | `0.024 x 0.024 x 0.026 m` |
| `CC0_Bio_MagnifyingGlass.prefab` | `3e966e08901369540be4ffd5849f8516` | `S05/L12` | 7,240 / 7,240 | 1 | `0.001 x 0.003 x 0.000 m` |
| `CC0_Bio_Microscope.prefab` | `ef7cc0d146c97414bb88d9865c841122` | `S06/C05` | 16,598 / 16,598 | 1 | `0.215 x 0.462 x 0.498 m` |

---

## 3. Danh mục 6 Prefab Giao diện MR-01 G13.1, GUID, ID Nút & Phụ thuộc

- **Phản hồi trực tiếp `I13-G13.0-Review.md` của Plus**: Toàn bộ 6 UI prefab và 14 3D prefab G13.1 **KHÔNG gắn script riêng của Gemini** (`custom_gemini_script_attached = false`), chỉ dùng `CardboardXR.UI` (`GazeCanvas`, `M3Button`), `TextMeshProUGUI`, `LODGroup`, `BoxCollider` để Plus kéo thẳng vào `codex/integration` không phát sinh `Missing Script` và không trùng điều khiển với `Core`. Bảng máy đọc chi tiết lưu tại `Assets/External/Gemini/BiologyG13/Data/G13.1-UI-Button-ID-Map.json`.

| Prefab (`Assets/External/Gemini/UI_MR01/Prefabs/`) | GUID `.meta` | Mã ảnh MR-01 | Danh sách ID nút (`M3Button` GameObject Name) | Chức năng đã kiểm chữ Việt |
| --- | --- | --- | --- | --- |
| `MR01_Nav_CalibrationPanel.prefab` | `a41ce68eaa9b9dc43823d27693896e9b` | `H01, H02` | `BtnRecenter`, `BtnSkipSaved`, `BtnTouchFallback` | Hiệu chỉnh nhanh 30 giây: căn tâm nhìn Ø34 mm (IPD 64 mm), bỏ qua dùng hiệu chỉnh đã lưu, dự phòng cảm ứng |
| `MR01_Nav_HomeHubPanel.prefab` | `412372a06277f9242b55a9e9585d1912` | `H02, H03` | `BtnClassroomCast`, `Gate_Learning`, `Gate_Practice`, `Gate_Apps`, `Gate_System`, `BtnContinueLesson`, `Dock_Home`, `Dock_Library`, `Dock_Aura`, `Dock_Cast`, `Dock_Settings` | Trang chủ không gian MR-01: nút Trình chiếu nổi bật góc phải trên, 4 cổng chính, thẻ Học tiếp (Tim 65%) và thanh Dock 5 mục |
| `MR01_Nav_LearningSubjectsPanel.prefab` | `8a11c9e93710e3e40ad1fe0f22cd234e` | `H04` | `GradeFilter` (`Seg_0..3`), `Subj_Math`, `Subj_Physics`, `Subj_Chemistry`, `Subj_Biology`, `Subj_English`, `Subj_History`, `Subj_Astronomy`, `BtnSearchLessons` | Danh mục 7 môn học theo khối lớp (Lớp 10, 11, 12, Đại học) + nút tìm kiếm thuật ngữ Việt–Anh |
| `MR01_Nav_CurriculumBrowserPanel.prefab` | `a711d58d060cbed4aa73088178c259ca` | `H05` | `Chapter_0..3`, `Lesson_0..3`, `BtnOpenSelectedLesson` | Mục lục 3 cột Lớp → Chương → Bài kèm tóm tắt chế độ học, phân tách bài Cơ thể khỏi Tế bào/ADN và nhãn DRAFT |
| `MR01_Nav_PracticeGatewayPanel.prefab` | `4743b4f91cae1f5438eee3f21babe043` | `H06` | `BtnOnboarding28`, `BtnCreativeSandbox`, `BtnFreeLabMR` | Cổng Thực hành: Làm quen 28 thao tác · Không gian sáng tạo · Thực hành tự do MR |
| `MR01_Bio_ScaleAndQuizPanel.prefab` | `24c6e657654171c41aa72c96f9dca2c5` | `S01–S09` | `BioScaleSegments` (`Seg_0..3`), `QuizOpt_0..3`, `BtnSubmitAnswer`, `BtnAuraHint` | Chuyển cấp độ Cơ thể ↔ Cơ quan ↔ Tế bào ↔ ADN/ARN (có thông báo đổi tỉ lệ bắt buộc) + thẻ trắc nghiệm 4 đáp án DRAFT |

---

## 4. Bản quyền, Ghi công & Phạm vi an toàn

- **Giấy phép & Ghi công**: Toàn bộ nguồn URL, SHA-256 bản gốc và điều khoản ghi công CC BY 4.0 (Human Reference Atlas / Allen Institute / NIH 3D) và CC0 1.0 (RCSB PDB `1EHZ`, Poly Haven) được lưu đầy đủ tại `Assets/External/Gemini/BiologyG13/Data/biology-g13-manifest.json`. Giữ nguyên `NOTICE.txt`.
- **Phạm vi**: Chỉ ghi trong `Assets/External/Gemini/` và `Tools/Gemini/R13/`. Không chạm `Core`, `Packages/`, `ProjectSettings/`, hay bất kì scene chính nào của Plus.
