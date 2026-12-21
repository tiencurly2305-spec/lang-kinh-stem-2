# Báo cáo rà soát kỹ thuật — Asset Heart trong W08 (0.8.4)

- **Nhánh / Commit mốc**: `gemini/assets-lessons` tại `4e2a031`
- **Phương thức kiểm tra**: Phân tích tĩnh (static binary FBX parser bằng Python stdlib, không mở Unity).

## 1. Kết luận quyền sử dụng và ghi công

- Tệp `NOTICE.txt` (dòng 7–10) tại gốc repository ghi nhận rõ nguồn và giấy phép cho bộ mô hình giải phẫu Sinh học:
  - **Nguồn**: Human Reference Atlas, Body, Male (`3DPX-021022`), NIH 3D — `https://3d.nih.gov/entries/21022`
  - **Giấy phép**: CC BY 4.0 — `https://creativecommons.org/licenses/by/4.0/`
  - **Ghi chú chỉnh sửa**: *"tách cấu trúc, biên dịch định dạng, tô màu và hiển thị đường viền."*
- **Lưu ý bằng chứng nhúng**: Hai tệp `Tim.fbx` và `Mach_tim.fbx` **không chứa** chuỗi license/author/NIH/CC BY nhúng bên trong header FBX (chỉ có `Creator: Blender (stable FBX IO) - 4.3.2 - 5.12.5` và `DocumentUrl: /foobar.fbx`). Do đó, quyền sử dụng được xác nhận thông qua `NOTICE.txt` của repo và cần **tiếp tục giữ nguyên attribution** khi tích hợp hoặc phân phối.
- Không sao chép lặp ~5,67 MB tệp FBX nặng sang `Assets/External/Gemini/` trong lượt I11; thay vào đó giữ W08 làm nguồn tham chiếu giải phẫu và tạo một lát cắt sơ đồ gốc siêu nhẹ (`heart_schematic.obj`, 73,8 KB, 2.564 tam giác) để kiểm tra nhanh luồng MR-01.

## 2. Thông số kỹ thuật thực đo (static FBX 7400)

| Tệp | Kích thước | SHA-256 | Số Model / Geometry | Đỉnh (ước tính) | Tam giác (`PolygonVertexIndex/3`) |
| --- | ---: | --- | ---: | ---: | ---: |
| `Assets/_Project/Demos/Biology/Resources/SinhHoc/Tim.fbx` | 3.822.812 B | `0dc45a3d4ff5bfd29a620c45b73b7bb1f5336250155a28004d8e46fa06a83d29` | 14 | 82.066 | 164.107 |
| `Assets/_Project/Demos/Biology/Resources/SinhHoc/Mach_tim.fbx` | 1.846.508 B | `ac403d08a4fbf752feeb47ee7666eba5029210c68719667e997d5f00d965a957` | 24 | 40.196 | 79.485 |
| **Tổng cộng W08 (Tim + Mạch tim)** | **5.669.320 B** | — | **38** | **122.262** | **243.592** |

So sánh với lát cắt sơ đồ I11 (`heart_schematic.obj`): **1.310 đỉnh / 2.564 tam giác** (~1% số tam giác của bộ W08), thuận tiện kiểm tra nhanh luồng MR-01 hoặc làm mô hình sơ đồ dự phòng trên thiết bị nhẹ.

## 3. Đối chiếu tên node `VH_M_*` với `BiologyLesson.Names`

### `Tim.fbx` (14 node)
- **Đã có tên tiếng Việt riêng trong `BiologyLesson.Names` (9/14)**:
  `heart_left_ventricle`, `heart_right_ventricle`, `left_cardiac_atrium`, `right_cardiac_atrium`, `interventricular_septum`, `aortic_valve`, `pulmonary_valve`, `mitral_valve`, `tricuspid_valve`.
- **Fallback sang chuỗi chung `"Cơ nhú"` (5/14)**:
  `papillary_muscle_of_heart_anterior`, `papillary_muscle_of_heart_anterolateral`, `papillary_muscle_of_heart_medial`, `papillary_muscle_of_heart_posterior`, `papillary_muscle_of_heart_posteromedial`.

### `Mach_tim.fbx` (24 node)
- **Đã có tên tiếng Việt riêng trong `BiologyLesson.Names` (10/24)**:
  `aortic_arch`, `ascending_aorta`, `left_coronary_artery`, `right_coronary_artery`, `great_cardiac_vein`, `coronary_sinus`, `pulmonary_trunk`, `pulmonary_artery_L`, `pulmonary_artery_R`. *(Lưu ý: `BiologyLesson.cs` còn `left_coronary_artery`, `right_coronary_artery`, `great_cardiac_vein`, `coronary_sinus` → tổng 9 khớp trực tiếp).*
- **Fallback sang `"Động mạch"` / `"Tĩnh mạch"` chung (15/24)**:
  - Nhánh động mạch: `left_anterior_descending_artery`, `diagonal_branch_of_left_anterior_descending_artery`, `diagonal_branch_of_anterior_descending_branch_of_left_coro` (tên bị cắt ngắn 63 ký tự do giới hạn export), `left_marginal_branch` *(lưu ý: nhánh này không có chữ `artery` nên rơi vào fallback `"Cấu trúc của tim"`!)*, `right_marginal_artery`, `right_posterior_descending_artery`.
  - Nhánh tĩnh mạch: `anterior_cardiac_vein`, `middle_cardiac_vein`, `oblique_vein_of_left_atrium`, `posterior_vein_of_left_ventricle`, `small_cardiac_vein`, `pulmonary_vein_L_inf`, `pulmonary_vein_L_sup`, `pulmonary_vein_R_inf`, `pulmonary_vein_R_sup`.

## 4. Điểm lưu ý cho Plus khi tối ưu sau I11
1. `BiologyLesson.AddParts` gắn `MeshCollider` lên **mọi** node (kể cả 164k + 79k tam giác của Tim và Mạch tim). Trên điện thoại tầm trung/HONOR, nên cân nhắc dùng collider đơn giản hơn hoặc bản LOD nhẹ nếu đo thấy lag.
2. Nên bổ sung từ điển tiếng Việt cho `left_marginal_branch` và các nhánh tĩnh mạch phổi (`pulmonary_vein_*`) trong `BiologyLesson.Names` ở một checkpoint có quyền sửa `Assets/_Project/Scripts/Demos/`.
3. Giữ nguyên `NOTICE.txt` khi đóng gói APK hoặc trích xuất bài Trái tim.
