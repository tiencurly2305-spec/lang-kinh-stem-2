# Bàn giao G12 • Checkpoint 2 (Mô hình Hóa học CC0 + Bình tam giác + Vật lí/Toán Nhóm C + UI Hóa học MR-01)

## 1. Thông tin chung

- **Nhánh**: `gemini/assets-lessons`
- **Kế thừa**: `23079a5` (G12.0 Tim), `9ebec1c` (G12.1 Hóa MR-01 nền), `7a4f1b3` (G12-CP1 FBX Tim/Cơ thể tối ưu mobile & UI bài Tim).
- **Phạm vi**: Độc lập hoàn toàn trong `Assets/External/Gemini/` (+ `.meta` chuẩn Unity 6000.6.8f1) và kiểm thử trong `Tools/Gemini/G12/`. **Không** tạo phòng thí nghiệm kín (không tường/sàn/trần), **không** sửa scene chính, `Core`, `ChemistryLab.cs`, `LabRoom.cs`, `Packages`, `ProjectSettings`, API `0.2`, ID `0–15` hay guard `DEVELOPMENT_BUILD`.

## 2. Tài sản 3D tải từ nguồn CC0 1.0 & Tài sản Bổ sung

Chi tiết đầy đủ URL trực tiếp, tác giả, giấy phép, dung lượng, số đa giác, texture và mã băm SHA-256 được lưu tại:
- `Assets/External/Gemini/ChemistryMR/Data/cc0-downloaded-models-manifest.json`
- `Assets/External/Gemini/PhysicsMathMR/Data/physics-math-group-c-manifest.json`

| Tài sản 3D | Tác giả & Nguồn trực tiếp | Giấy phép | Đa giác / Cấu trúc | Tối ưu đã thực hiện cho Unity/Mobile |
| --- | --- | --- | --- | --- |
| `chemistry_set_1k.fbx` → `CC0_Chem_GlasswareKit.prefab` | Jiří Ptáček · `https://polyhaven.com/a/chemistry_set` | **CC0 1.0** (Public Domain) | 41.958 tris · **50 sub-mesh tách rời** (cốc lớn/vừa/nhỏ, lọ trong & hổ phách, **nắp/nút bần/ống nhỏ giọt tách rời thân**, ống nghiệm, giá đỡ, kẹp, chân đế, đèn Bunsen) | Bỏ map EXR 16-bit nặng, nén texture JPG/PNG ≤1024 px, chuẩn hóa tỉ lệ 1:1 mét (`1,08 × 0,43 × 0,35 m`), gắn 50 `BoxCollider` nhẹ |
| `painted_wooden_cabinet_1k.fbx` → `CC0_Chem_HingedCabinet.prefab` | Kirill Sannikov · `https://polyhaven.com/a/painted_wooden_cabinet` | **CC0 1.0** | 2.227 tris · **5 mesh** (khung + **2 cánh cửa bản lề rời** + 2 ngăn kéo) | Chuẩn hóa 1:1 mét (`1,19 × 1,18 × 0,62 m`), texture 1k nén, 5 `BoxCollider` |
| `SchoolDesk_01_1k.fbx` → `CC0_Chem_SchoolBench.prefab` | Ethan Place · `https://polyhaven.com/a/SchoolDesk_01` | **CC0 1.0** | 4.162 tris · bàn học khung kim loại mặt gỗ | Chuẩn hóa 1:1 mét (`0,71 × 0,88 × 0,55 m`), texture 1k nén, `BoxCollider` |
| `steel_frame_shelves_01_1k.fbx` → `CC0_Chem_SteelShelves.prefab` | James Ray Cock · `https://polyhaven.com/a/steel_frame_shelves_01` | **CC0 1.0** | 4.348 tris · kệ khung thép mở | Chuẩn hóa 1:1 mét (`1,10 × 2,14 × 0,50 m`), texture 1k nén, `BoxCollider` |
| `bunsen_burner_1k.fbx` → `CC0_Chem_BunsenBurner.prefab` | BKS · `https://polyhaven.com/a/bunsen_burner` | **CC0 1.0** | 8.434 tris · 2 mesh (đèn + chân đỡ) | Chuẩn hóa 1:1 mét (`0,14 × 0,17 × 0,14 m`), texture 1k nén, 2 `BoxCollider` |
| `erlenmeyer_flask_250ml_lod0/1.obj` → `MR01_Chem_Erlenmeyer250ml.prefab` | Nhóm Lăng Kính STEM (Gemini) — thủ tục gốc | **Apache-2.0** | LOD0: 352 tris · LOD1: 170 tris | `LODGroup`, `CapsuleCollider`, `GripNeck`, `GripBase`, `PourMouth` |
| 11 Prefab Hóa MR-01 tách rời (`MR01_Chem_Bench`, `CabinetTools`, `CabinetReagents`, `Beaker250ml`, `TestTube20ml`, `TestTubeRack`, `DropperPipette`, `StirringRod`, `BottleClear_DetachedCap`, `BottleAmber_DetachedStopper`, `BottleWideMouth`) | Nhóm Lăng Kính STEM (Gemini) — thủ tục gốc | **Apache-2.0** | LOD0 + LOD1 siêu nhẹ (`24`–`322` tris/món), **thân chai và nắp/nút nhám là 2 object con tách rời** (`DetachedLid_TwoHand25`) | `LODGroup`, `BoxCollider`/`CapsuleCollider`, điểm tương tác mã tay 25 |
| Nhóm C: `MR01_Phys_TriplePendulum.prefab`, `MR01_Math_OxyzAxes.prefab`, `MR01_Math_CubeCrossSection.prefab` | Nhóm Lăng Kính STEM (Gemini) — thủ tục gốc (kết hợp tái sử dụng 5 bộ `W08A`: `bio.cell`, `bio.dna`, `physics.magnet`, `physics.coil`, `astro.solar`) | **Apache-2.0** | Con lắc 3 chiều dài (`0,20 / 0,45 / 0,80 m`, `T₃ = 2T₁` bất biến khi zoom), hệ trục `Oxyz`, khối lập phương kèm thiết diện lục giác đều | `LODGroup` (LOD0/LOD1), `BoxCollider`, URP Materials |

## 3. Thành phần Giao diện Hóa học MR-01 (Unity 6000.6.8f1 Prefab)

- `Assets/External/Gemini/UI_MR01/Prefabs/MR01_Chem_SupplyPickerPanel.prefab` — Bảng chọn tự do dụng cụ & 39 hóa chất theo 4 phân khu tương thích (`Dụng cụ · Axit · Bazơ/Muối · Rắn`), không khóa theo `Stage`.
- `Assets/External/Gemini/UI_MR01/Prefabs/MR01_Chem_ReactionStatusPanel.prefab` — Bảng phương trình, diễn giải electron vi mô, **4 huy hiệu trạng thái khoa học rõ ràng** (`Có phản ứng` · `Không phản ứng ở ĐK đang xét` · `Thiếu điều kiện` · `Chưa đủ dữ liệu — KHÔNG suy diễn giả`), thông số bảo toàn thể tích (`Đã rót · Còn lại · Tràn`) và hướng dẫn thao tác hai tay mã 25.
- **Ảnh xem trước kết xuất trực tiếp từ camera URP của Unity 6000.6.8f1**: `Assets/External/Gemini/UI_MR01/Preview/mr01_chemistry_checkpoint2_unity.png`.

## 4. Kết quả Kiểm thử (Máy tính vs HONOR)

| Hạng mục | Môi trường | Trạng thái | Bằng chứng |
| --- | --- | --- | --- |
| Import 5 FBX CC0 + nén texture 1k + dựng 20 Prefab 3D + 2 Prefab UI Hóa học MR-01 | **UNITY DESKTOP** (`Unity 6000.6.8f1` batchmode trên Dell) | **PASS** (ExitCode `0`) | `Assets/External/Gemini/ChemistryMR/Data/unity-checkpoint2-verification.json` |
| Kiểm thử mô phỏng Hóa học tự do, tràn, mất tay, 4 trạng thái, bảo toàn mol, bất biến zoom | **MÁY TÍNH** (`python -B Tools\Gemini\G12\test_chemistry_g12.py`) | **PASS 12/12** | `Tools/Gemini/G12/chemistry_test_report.json` |
| Kiểm thử dữ liệu Tim G12.0 & toàn vẹn GUID `.meta` toàn repo | **MÁY TÍNH** (`python -B Tools\Gemini\G12\test_heart_g12.py`) | **PASS 12/12** (`0` trùng GUID) | `Tools/Gemini/G12/heart_test_report.json` |
| Quét tĩnh `check_r12.py` | **MÁY TÍNH** | **PASS** | Không chạm runtime/scene ngoài phạm vi |
| Thử thực tế trên điện thoại HONOR Magic6 Pro | **THIẾT BỊ THẬT (HONOR)** | **NOT TESTED** | Không khẳng định hiệu năng trên HONOR cho tới khi Plus build APK và đo thực tế |

## 5. Hướng dẫn tích hợp & Rollback

- **Tích hợp**: Plus nạp các prefab trong `Assets/External/Gemini/ChemistryMR/Prefabs/` và `UI_MR01/Prefabs/`, tách `Shell()` và `ChangeStation()` theo `decouple-shell-changestation.json`.
- **Rollback**: `git revert <commit-checkpoint-2>` (giữ nguyên Checkpoint 1 bài Tim `7a4f1b3`).
