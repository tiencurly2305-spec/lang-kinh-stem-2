# HANDOFF REPORT — G13.3 (PHYSICS, MATHEMATICS, EXTENDED SUBJECTS, SYSTEM MR-01 UI & 50-LESSON DRAFT DATASET)

- **Người gửi**: `gemini` (Antigravity)
- **Người nhận**: `plus` (`codex/integration`)
- **Nhánh**: `gemini/assets-lessons`
- **Checkpoint**: `G13.3`
- **Trạng thái học liệu**: `draft` (50 bài học / 150 câu hỏi trắc nghiệm gắn nhãn `draft` chờ nghiệm thu giáo viên)
- **Môi trường kiểm thử**:
  - `PYTHON_DESKTOP_SIMULATED` (`Tools/Gemini/R13/test_g13_3_curriculum_and_assets.py`): **5/5 PASS**
  - `UNITY_6000_DESKTOP_BATCHMODE` (`Unity 6000.6.8f1`): **PASS**
  - `HONOR Magic6 Pro`: **NOT TESTED**

---

## 1. Tóm tắt bàn giao G13.3

1. **26 Prefab 3D Vật lí, Toán học & Môn mở rộng (`Assets/External/Gemini/PhysicsMathMR/Prefabs_G13_3/`)**:
   - **7 mô hình CC0 1.0 Poly Haven tải thực tế**: Đồng hồ đo điện analog (`CC0_Phys_AnalogMultimeter`), La bàn từ (`CC0_Phys_MagneticCompass`), Bóng đèn dây tóc (`CC0_Phys_FilamentBulb`), Thước dây (`CC0_Phys_MeasuringTape`), Đồng hồ bấm giờ (`CC0_Phys_PocketStopwatch`), Ống nhòm quang học (`CC0_Phys_OpticalBinoculars`), Bộ sách bách khoa (`CC0_Ext_EncyclopediaBooks`).
   - **10 mô hình Vật lí `LOD0/LOD1`**: Bộ nam châm thẳng/U, Cuộn dây cảm ứng Faraday (`V03`), Máy biến áp lõi thép U-I, Động cơ điện DC, Con lắc lò xo đứng, Bộ mạch điện DC mô-đun, Bộ quang học lăng kính & thấu kính hội tụ/phân kì, **Sóng điện từ 3D (`V04` — vectơ $\vec{E} \perp \vec{B}$ và CÙNG PHA)**, Phân hạch hạt nhân U-235, Mặt giao thoa sóng cơ.
   - **7 mô hình Toán học `LOD0/LOD1`**: Bộ khối đa diện, Hệ mặt phẳng tọa độ $(Oxy)/(Oyz)/(Ozx)$, Đồ thị parabol 2D $y=a(x-h)^2+k$ (`T02–T04`), Mặt yên ngựa 3D $z=x^2-y^2$, Tổ hợp vectơ 3D & tích có hướng, Thiết diện hình chóp (`T05`), 3 khối tròn xoay (trụ, nón, cầu).
   - **2 mô hình Môn mở rộng (`K02`, `K03`)**: Sa bàn địa hình Lịch sử (`MR01_Ext_HistoryTerrainDiorama`) và Hệ Mặt Trời kèm chú thích phi tỉ lệ thực (`MR01_Ext_SolarSystemAnnotated`).

2. **8 Prefab Giao diện MR-01 Hoàn chỉnh (`Assets/External/Gemini/UI_MR01/Prefabs/`, KHÔNG gắn script riêng của Gemini)**:
   - Tham số Toán/Lí (`T01–05`, `V01–04`), Phòng làm quen 28 thao tác (`L01–12`), Bảng lòng bàn tay 3×4 (`L09`), Quả cầu AURA + 8 trạng thái `execute=false` (`A01–08`), Trình chiếu lớp học Wi-Fi/QR (`P01–06`), Hệ thống Cài đặt/Thư viện 3D/Ghi hình (`U01, U02, U04, U05`), Môn mở rộng (`K01–03`), và **Bản đề xuất bố cục mới `MR01_Apps_MediaHub_Proposal.prefab`** (Tab Ứng dụng: YouTube, Phim 16:9, Trình duyệt, Tệp, Android) kèm ảnh xem trước `Assets/External/Gemini/UI_MR01/Preview/g13_3_apps_proposal_for_approval.png` để trình chủ dự án duyệt trước khi nối WebView/ExoPlayer.

3. **Bộ học liệu & Ngân hàng câu hỏi `DRAFT` (`Assets/External/Gemini/CurriculumG13/Data/curriculum-50lessons-150questions-draft.json`)**:
   - Đủ **50 bài học** (13 Sinh học — tách chặt Giải phẫu cơ quan khỏi Tế bào/ADN, 11 Hóa học, 11 Vật lí, 11 Toán học, 4 Tiếng Anh/Lịch sử/Thiên văn) và **150 câu hỏi trắc nghiệm 4 lựa chọn** kèm giải thích khoa học, gắn nhãn `status: "draft"`.

---

## 2. Danh mục 26 Prefab 3D G13.3 & GUID

| Prefab (`Assets/External/Gemini/PhysicsMathMR/Prefabs_G13_3/`) | GUID `.meta` | Môn | Đa giác `LOD0 / LOD1` | Kích thước `1:1m` |
| --- | --- | --- | --- | --- |
| `CC0_Phys_AnalogMultimeter.prefab` | `33a83ca80cfeeaf4988251d559e5683c` | `physics` | 8,948 / 8,948 | `0.216 x 0.279 x 0.203 m` |
| `CC0_Phys_MagneticCompass.prefab` | `ffb68b4deac0ba04ea3a72e186086941` | `physics` | 11,645 / 11,645 | `0.081 x 0.087 x 0.150 m` |
| `CC0_Phys_FilamentBulb.prefab` | `d34e3c93b7dfaf646a0a48a092ff27c2` | `physics` | 4,372 / 4,372 | `0.001 x 0.001 x 0.001 m` |
| `CC0_Phys_MeasuringTape.prefab` | `d84539bab6169d24592abf30a26a66ba` | `physics` | 2,868 / 2,868 | `0.000 x 0.001 x 0.002 m` |
| `CC0_Phys_PocketStopwatch.prefab` | `f0e5aa151b4f6164ebf389dfa0cb1300` | `physics` | 15,615 / 15,615 | `0.058 x 0.076 x 0.016 m` |
| `CC0_Phys_OpticalBinoculars.prefab` | `61c8da6bb71cb7c44944b0b087186f66` | `physics` | 19,248 / 19,248 | `0.167 x 0.077 x 0.288 m` |
| `CC0_Ext_EncyclopediaBooks.prefab` | `c4fce5707e2352d43858450ae9ad7a1c` | `english_history` | 67,282 / 67,282 | `0.551 x 0.237 x 0.163 m` |
| `MR01_Phys_MagnetSet.prefab` | `3757ef640e6ebdd42be40dc5406c819b` | `physics` | 60 / 60 | `0.161 x 0.024 x 0.169 m` |
| `MR01_Phys_InductionCoil.prefab` | `e6cdc6c767a94c54d8a8c575c7cbbb5e` | `physics` | 1,996 / 632 | `0.220 x 0.282 x 0.140 m` |
| `MR01_Phys_Transformer.prefab` | `531261fbaf44c5c4d85702d382cdcf84` | `physics` | 2,916 / 1,308 | `0.240 x 0.200 x 0.140 m` |
| `MR01_Phys_ElectricMotorDC.prefab` | `8f5caf89dcad6604f949bdc6dc0aafed` | `physics` | 96 / 84 | `0.240 x 0.125 x 0.160 m` |
| `MR01_Phys_SpringMassOscillator.prefab` | `d19402b3ee5c8b64595c1fb744311d84` | `physics` | 1,692 / 684 | `0.180 x 0.440 x 0.180 m` |
| `MR01_Phys_ModularCircuitKit.prefab` | `25cbc9f6bf787c446918abc0737d203b` | `physics` | 532 / 360 | `0.280 x 0.056 x 0.200 m` |
| `MR01_Phys_OpticsPrismLensKit.prefab` | `dcb03db8213b318418fba3df70f32db8` | `physics` | 692 / 212 | `0.340 x 0.098 x 0.100 m` |
| `MR01_Phys_EmWave3D.prefab` | `ae0836d34ba1025489277d01acfba75b` | `physics` | 1,068 / 564 | `0.460 x 0.136 x 0.136 m` |
| `MR01_Phys_NuclearFission.prefab` | `e0bda1c02519c444aa3f819fd91d32ea` | `physics` | 1,788 / 654 | `0.347 x 0.170 x 0.070 m` |
| `MR01_Phys_WaveInterference3D.prefab` | `e7088943bbd0ae14aa56ad94ad290bdb` | `physics` | 5,184 / 1,296 | `0.280 x 0.036 x 0.280 m` |
| `MR01_Math_PolyhedraSet.prefab` | `f76f0b3be833cf741a81abd7c46c330b` | `mathematics` | 30 / 30 | `0.258 x 0.120 x 0.100 m` |
| `MR01_Math_CoordinatePlanesOxyz.prefab` | `5ab945bd60d06ef459f553b10b9091dd` | `mathematics` | 276 / 276 | `0.220 x 0.208 x 0.220 m` |
| `MR01_Math_Parabola2DGraph.prefab` | `a4ce5e7271faaa74595076f8c8cf060d` | `mathematics` | 792 / 396 | `0.320 x 0.264 x 0.016 m` |
| `MR01_Math_Surface3DGraph.prefab` | `7bbfa82c37394bb4db1e254f9ca986f9` | `mathematics` | 3,600 / 900 | `0.240 x 0.092 x 0.240 m` |
| `MR01_Math_Vectors3D.prefab` | `bfc00404d314f214a8fc20ae881528d4` | `mathematics` | 96 / 96 | `0.181 x 0.160 x 0.161 m` |
| `MR01_Math_PyramidCrossSection.prefab` | `21df70aaa796e3248b465af152386f01` | `mathematics` | 132 / 132 | `0.165 x 0.184 x 0.165 m` |
| `MR01_Math_SolidsOfRevolution.prefab` | `df8f5413fc10d6d449c4c81cc2314916` | `mathematics` | 720 / 240 | `0.300 x 0.110 x 0.084 m` |
| `MR01_Ext_HistoryTerrainDiorama.prefab` | `f1f923c331e07964687a5a9eb583a353` | `history` | 3,196 / 844 | `0.300 x 0.055 x 0.220 m` |
| `MR01_Ext_SolarSystemAnnotated.prefab` | `84ca68d9910344245ad883da4c1bab1c` | `astronomy` | 2,812 / 944 | `0.390 x 0.084 x 0.083 m` |

---

## 3. Danh mục 8 Prefab Giao diện MR-01 G13.3, GUID & ID Nút

| Prefab (`Assets/External/Gemini/UI_MR01/Prefabs/`) | GUID `.meta` | Mã ảnh MR-01 | Danh sách ID nút (`M3Button`) | Chức năng |
| --- | --- | --- | --- | --- |
| `MR01_PhysMath_FormulaParamPanel.prefab` | `322ad2e37e8308949b3ac2ea20461d00` | `T01–T05, V01–V04` | `ParamDomainTabs`, `SliderParamA`, `SliderParamH`, `SliderParamK`, `BtnResetParams`, `BtnTogglePlaySim` | Thanh trượt tham số Toán/Lí bất biến khi phóng to (zoom-invariant) |
| `MR01_Onboarding_28GesturesPanel.prefab` | `71475f8d3dec8824780f950fe75549e1` | `L01–L12` | `BtnStepRetry`, `BtnStepSkip`, `BtnStepConfirmPass` | Phòng làm quen 28 thao tác: tách riêng 'Bỏ qua' khỏi 'Đạt' |
| `MR01_PalmMenu_3x4.prefab` | `6a5163d9f5df06b4cb99564d15816f16` | `L09` | `Palm_Home`, `Palm_Aura`, `Palm_Library`, `Palm_VR`, `Palm_MR`, `Palm_Loupe`, `Palm_Class`, `Palm_Shot`, `Palm_Record`, `Palm_Volume`, `Palm_Calib`, `Palm_Settings` | Bảng điều khiển lòng bàn tay chuẩn 3×4 |
| `MR01_Aura_OrbAnd8StatesPanel.prefab` | `54db910e838c81e4d8c0bfc21f784129` | `A01–A08` | `AuraState_0..7`, `BtnAuraApprove`, `BtnAuraDismiss`, `BtnAuraToggleMic`, `BtnAuraOfflineCards` | Quả cầu 3D AURA xanh ngọc + 8 trạng thái + xác nhận `execute=false` + phụ đề tối đa 2 dòng |
| `MR01_Cast_ClassroomWifiQrPanel.prefab` | `7220e2e437a898c4b80e91fe7efed49e` | `P01–P06` | `BtnCastStart`, `BtnCastToggleMic`, `BtnCastStop` | Trình chiếu lớp học Wi-Fi/QR: mặc định Mono chỉ bài học, tắt Micro, xử lí mất kết nối |
| `MR01_System_SettingsAndLibraryPanel.prefab` | `288d2229b21d0764887fe93e8e1d4845` | `U01, U02, U04, U05` | `SystemTabs`, `BtnSysRecalibrate`, `BtnSysOpen3DLib`, `BtnSysToggleRec` | Hệ thống: Cài đặt (U01), Thư viện 3D (U02), Ghi hình bài học (U04), Đa nhiệm (U05) |
| `MR01_Apps_MediaHub_Proposal.prefab` | `b27c8085802b9b647b5e16baf5fea3dc` | `PROPOSAL_FOR_OWNER_APPROVAL` | `App_YouTube`, `App_CinemaVideo`, `App_WebBrowser`, `App_FileLibrary`, `App_AndroidApps`, `BtnMediaPlayPause`, `BtnMediaTheaterMode`, `BtnMediaVolume` | BỐ CỤC ĐỀ XUẤT MỚI (chờ chủ dự án duyệt qua ảnh `g13_3_apps_proposal_for_approval.png`) cho Tab Ứng dụng & Rạp phim 16:9 |
| `MR01_ExtendedSubjectsPanel.prefab` | `5d2ae0d9c3c3c3c4e898d33a8f31818d` | `K01–K03` | `ExtendedTabs`, `BtnExtToggleAudio`, `BtnExtTimeline` | Môn mở rộng Tiếng Anh (K01), Lịch sử (K02), Thiên văn kèm chú thích phi tỉ lệ thực (K03) |

---

## 4. Ảnh kiểm chứng URP Unity 6000.6.8f1

- `Assets/External/Gemini/UI_MR01/Preview/g13_3_physics_math_unity.png`
- `Assets/External/Gemini/UI_MR01/Preview/g13_3_system_palm_aura_cast_unity.png`
- `Assets/External/Gemini/UI_MR01/Preview/g13_3_apps_proposal_for_approval.png` *(đề xuất bố cục mới chờ chủ dự án duyệt)*
