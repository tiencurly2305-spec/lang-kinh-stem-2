# HANDOFF REPORT — G13.2 (MR CHEMISTRY MOLAR ENGINE, TOOLS, MOLECULES & PRACTICE UI)

- **Người gửi**: `gemini` (Antigravity)
- **Người nhận**: `plus` (`codex/integration`)
- **Nhánh**: `gemini/assets-lessons`
- **Checkpoint**: `G13.2`
- **Trạng thái học liệu**: `draft` (ghi rõ nhãn `DRAFT` trên UI và catalog theo `00-QUY-UOC-R13.md`)
- **Môi trường kiểm thử**:
  - `PYTHON_DESKTOP_SIMULATED` (`Tools/Gemini/R13/test_g13_2_molar_chemistry.py`): **4/4 PASS**
  - `UNITY_6000_DESKTOP_BATCHMODE` (`Unity 6000.6.8f1`): **PASS** (`molarEngineSelfTestPassed=True`, `visualZeroFakeEffectPassed=True`)
  - `HONOR Magic6 Pro`: **NOT TESTED**

---

## 1. Tóm tắt bàn giao G13.2

1. **Không gian thực hành Hóa MR mở (KHÔNG tạo phòng kín, tường, trần hay sàn ảo)**:
   - Bổ sung **28 Prefab 3D Hóa học mới** (`Assets/External/Gemini/ChemistryMR/Prefabs_G13_2/`) kết hợp cùng 19 prefab G12 trước đó:
     - **2 mô hình CC0 1.0 Poly Haven tải thực tế**: Xe đẩy dụng cụ di động (`CC0_Chem_StorageCart`) và Kìm kẹp kim loại (`CC0_Chem_LabPliers`), nén texture 1024px.
     - **10 mô hình Phân tử & Liên kết hóa học 3D chuẩn màu CPK (`LOD0/LOD1`)**: 8 phân tử chuyển trực tiếp từ tọa độ tinh thể/conformer 3D **NCBI PubChem Public Domain (CC0)** (`H2O`, `CO2`, `CH4`, `C6H6` Benzen, `C2H5OH` Etanol, `C6H12O6` Glucozơ, `C12H22O11` Saccarozơ, `C8H10N4O2` Cafein — bản gốc `.sdf` lưu tại `Tools/Gemini/R13/Originals_PubChem_SDF/`) + Liên kết ba `N2` + Mạng tinh thể ion `NaCl` $3	imes 3	imes 3$.
     - **13 dụng cụ đo lường, đun nóng, kẹp, an toàn & cụm hai tay mở nắp rời**: Cân phân tích điện tử `0.01 g` (`MR01_Chem_DigitalBalance`), Ống đong `100 mL`, Bình định mức `250 mL` + Nút nhám rời (`MR01_Chem_VolumetricFlaskTwoHand`), Buret chuẩn độ + Giá sắt (`MR01_Chem_BuretteWithStand`), Đèn cồn + Nắp chụp dập lửa rời (`MR01_Chem_AlcoholLampTwoHand`), Kẹp gỗ ống nghiệm, Máy đo pH & nhiệt độ ảo, Bình tia nước cất, Kính bảo hộ.
     - **3 Prefab trạng thái hiện tượng dẫn động theo số mol**: `MR01_Chem_State_LiquidColumn`, `MR01_Chem_State_GasBubbles`, `MR01_Chem_State_PrecipitateLayer`.

2. **Động cơ Hóa học theo Số Mol độc lập (`Assets/External/Gemini/Scripts/Chemistry/`)** — lưu độc lập trên nhánh Gemini, **KHÔNG gắn lên prefab** để tránh xung đột script với Core của Plus:
   - `GeminiMolarLabEngine.cs`: Rót dung dịch đa cấu tử theo đúng phân số thể tích & tràn mol (`NGHIEM-THU #26`), chất phản ứng giới hạn, kiểm tra bảo toàn nguyên tử từng nguyên tố, 4 trạng thái tường minh (`VerifiedReaction`, `NoReaction`, `MissingCondition`, `InsufficientData`), và quy trình hai tay **H13-25** (mở nắp → đặt nắp lên bàn giải phóng tay thứ hai → nghiêng rót → dựng thẳng hoặc mất dấu tay dừng rót ngay).
   - `GeminiChemVisualStateAdapter.cs`: Dẫn động cột chất lỏng, bọt khí và kết tủa **chỉ khi $\xi > 0$ mol** (tuyệt đối không phát bọt/kết tủa giả khi số mol bằng 0). Đã tự kiểm thử PASS trong Unity 6000.6.8f1.

3. **2 Prefab Giao diện MR-01 Hóa học (`C01–C05`, không gắn script riêng của Gemini)**:
   - Ảnh render URP Unity 6000.6.8f1: `Assets/External/Gemini/UI_MR01/Preview/g13_2_chemistry_mr_unity.png`
   - Bảng ID nút máy đọc: `Assets/External/Gemini/ChemistryMR/Data/G13.2-UI-Button-ID-Map.json`

---

## 2. Danh mục 28 Prefab 3D Hóa học G13.2 & GUID

| Prefab (`Assets/External/Gemini/ChemistryMR/Prefabs_G13_2/`) | GUID `.meta` | Nhóm | Đa giác `LOD0 / LOD1` | Số Collider | Kích thước `1:1m` |
| --- | --- | --- | --- | --- | --- |
| `CC0_Chem_StorageCart.prefab` | `a18aa2e49cc31fb44a2bd5bd46449063` | `cc0_polyhaven_prop` | 18,902 / 18,902 | 1 | `0.016 x 0.014 x 0.011 m` |
| `CC0_Chem_LabPliers.prefab` | `b98b932f8cfa5824c814580e86151bff` | `cc0_polyhaven_prop` | 4,540 / 4,540 | 1 | `0.055 x 0.180 x 0.018 m` |
| `MR01_Chem_Mol_H2O_Water.prefab` | `f52e81a178e71694d8ef6be71f2faa41` | `molecule_3d` | 904 / 324 | 1 | `0.073 x 0.091 x 0.083 m` |
| `MR01_Chem_Mol_CO2_DoubleBond.prefab` | `771dc294f1a5c0c4c8f640758c0917f3` | `molecule_3d` | 944 / 348 | 1 | `0.172 x 0.056 x 0.056 m` |
| `MR01_Chem_Mol_N2_TripleBond.prefab` | `c729dbece6c0c3448a77bd42e4b7e13d` | `molecule_3d` | 636 / 236 | 1 | `0.137 x 0.054 x 0.054 m` |
| `MR01_Chem_Mol_CH4_Methane.prefab` | `2730467057946ec4890baa7f32f4800f` | `molecule_3d` | 1,520 / 548 | 1 | `0.107 x 0.115 x 0.113 m` |
| `MR01_Chem_Mol_C6H6_Benzene.prefab` | `f9d9bae40a61ece4cb8059a63695d826` | `molecule_3d` | 3,756 / 1,380 | 1 | `0.250 x 0.282 x 0.056 m` |
| `MR01_Chem_Mol_C2H5OH_Ethanol.prefab` | `fb26bf399bf989e479808c2f99af6c04` | `molecule_3d` | 2,752 / 996 | 1 | `0.207 x 0.141 x 0.123 m` |
| `MR01_Chem_Mol_C6H12O6_Glucose.prefab` | `38eb9f9460607d04fb18270d24824022` | `molecule_3d` | 7,392 / 2,688 | 1 | `0.364 x 0.323 x 0.174 m` |
| `MR01_Chem_Mol_C12H22O11_Sucrose.prefab` | `73d6f4768e3361b4a99d9b8362c22b42` | `molecule_3d` | 13,880 / 5,052 | 1 | `0.501 x 0.352 x 0.324 m` |
| `MR01_Chem_Mol_C8H10N4O2_Caffeine.prefab` | `982fad7286c5963408a2c8e236a030cf` | `molecule_3d` | 7,492 / 2,748 | 1 | `0.409 x 0.352 x 0.124 m` |
| `MR01_Chem_Mol_NaCl_IonicLattice.prefab` | `cc691e5de15ef9b47bc7b21bb31b7f6f` | `molecule_3d` | 8,856 / 3,348 | 1 | `0.176 x 0.176 x 0.176 m` |
| `MR01_Chem_DigitalBalance.prefab` | `d7dfbe0b06fe44345af0fa0de40e7810` | `instrument` | 312 / 156 | 7 | `0.190 x 0.063 x 0.230 m` |
| `MR01_Chem_GraduatedCylinder100ml.prefab` | `4614f46b6e3cbfe4a96298254b01dcf8` | `glassware` | 338 / 156 | 2 | `0.076 x 0.242 x 0.075 m` |
| `MR01_Chem_VolumetricFlaskBody250ml.prefab` | `da5b44c481ce80c49991555b4f8e1110` | `glassware_two_hand` | 588 / 294 | 2 | `0.104 x 0.222 x 0.104 m` |
| `MR01_Chem_VolumetricStopper.prefab` | `9a4ab4265f524eb49ac428d265f33597` | `glassware_two_hand` | 160 / 80 | 2 | `0.036 x 0.034 x 0.036 m` |
| `MR01_Chem_VolumetricFlaskTwoHand.prefab` | `0a9e4812b9c8e28469c21571823ebc5a` | `two_hand_assembly` | 0 / 0 | 3 | `0.104 x 0.236 x 0.104 m` |
| `MR01_Chem_BuretteWithStand.prefab` | `888a1d9f5d170d74eb5571da9c4be4a1` | `titration` | 256 / 146 | 6 | `0.160 x 0.560 x 0.220 m` |
| `MR01_Chem_AlcoholLampBody.prefab` | `4ffce400b7b866b418d60dc5cc87f08d` | `heating_two_hand` | 288 / 152 | 3 | `0.088 x 0.105 x 0.088 m` |
| `MR01_Chem_AlcoholLampCap.prefab` | `e5552fcc513f375419a3cb7653fe3b37` | `heating_two_hand` | 100 / 50 | 2 | `0.036 x 0.038 x 0.036 m` |
| `MR01_Chem_AlcoholLampTwoHand.prefab` | `679b0799e6efcaa42bc60dc5842d0acc` | `two_hand_assembly` | 0 / 0 | 3 | `0.088 x 0.113 x 0.088 m` |
| `MR01_Chem_TubeClampWooden.prefab` | `c75477e6c6fd84649bd7254a70a81f61` | `tool` | 36 / 24 | 4 | `0.180 x 0.021 x 0.016 m` |
| `MR01_Chem_PhMeterDigital.prefab` | `82cce0ea1a9ff514c965deee3ab0aa9c` | `instrument` | 108 / 60 | 3 | `0.042 x 0.162 x 0.022 m` |
| `MR01_Chem_WashBottleDistilled.prefab` | `2edfcb2d076172b4eb118cd7468b1261` | `tool` | 220 / 120 | 4 | `0.088 x 0.207 x 0.069 m` |
| `MR01_Chem_SafetyGoggles.prefab` | `0003a6d79e030804990e7b4da34cbc40` | `safety` | 48 / 48 | 5 | `0.154 x 0.052 x 0.141 m` |
| `MR01_Chem_State_LiquidColumn.prefab` | `3a883a9abbc600441b759ea0a75449d8` | `molar_visual_state` | 96 / 48 | 2 | `0.062 x 0.095 x 0.062 m` |
| `MR01_Chem_State_GasBubbles.prefab` | `66c0b5df3466a614da74fdcb80e91fac` | `molar_visual_state` | 1,512 / 384 | 10 | `0.035 x 0.073 x 0.030 m` |
| `MR01_Chem_State_PrecipitateLayer.prefab` | `d2dca787e3e671744be802ad60fcdc28` | `molar_visual_state` | 132 / 72 | 2 | `0.060 x 0.018 x 0.059 m` |

---

## 3. Danh mục 2 Prefab Giao diện MR-01 Hóa học G13.2, GUID & ID Nút

| Prefab (`Assets/External/Gemini/UI_MR01/Prefabs/`) | GUID `.meta` | Mã ảnh MR-01 | Danh sách ID nút (`M3Button`) | Chức năng |
| --- | --- | --- | --- | --- |
| `MR01_Chem_GuidedAndMicroPanel.prefab` | `91b8376ae49bf5d4b9ef9fcf45d5b35c` | `C01, C04, C05` | `ChemLabMode` (`Seg_0..2`), `BtnPlaceCapBench`, `BtnToggleMicro3D`, `BtnOpenSafetyGuide`, `BtnAskAuraChem` | Chuyển chế độ Có hướng dẫn / Tự do 39 chất / Cấu trúc vi mô, quy trình H13-25 đặt nắp lên bàn & nhãn DRAFT |
| `MR01_Chem_MeasurementReadoutPanel.prefab` | `244ef65b8c9acad4898c65a37e0c49b5` | `C02, C03` | `BtnTareBalance`, `BtnStartTitration`, `BtnResetVessel` | Bảng đọc cân phân tích 0.01 g, thể tích/tràn/số mol từng chất, trạng thái bảo toàn nguyên tố và khóa buret |

---

## 4. Nguồn mở, Giấy phép & Phạm vi

- **Bản quyền & SHA-256**: Ghi đầy đủ tại `Assets/External/Gemini/ChemistryMR/Data/chemistry-g13-2-manifest.json` (Poly Haven CC0 1.0 & NCBI PubChem Public Domain CC0).
- **Phạm vi**: Chỉ thay đổi trong `Assets/External/Gemini/` và `Tools/Gemini/R13/`. Không chạm `Core`, `ChemistryLab.cs`, `Packages/`, `ProjectSettings/`, hay scene chính của Plus.
