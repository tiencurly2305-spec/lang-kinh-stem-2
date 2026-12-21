# Hướng dẫn gắn lát cắt Trái tim (I11) vào `BiologyLesson.cs`

> **Lưu ý phạm vi**: Tài liệu này chỉ hướng dẫn Plus tích hợp khi mở Unity. Checkpoint I11 **không** sửa `BiologyLesson.cs`, scene, Core, ID, API 0.2 hay `ProjectSettings`.

## 1. Cấu trúc tương thích sẵn có
Lát cắt `Assets/External/Gemini/HeartSlice/Models/heart_schematic.obj` được thiết kế khớp trực tiếp với cơ chế của `Assets/_Project/Scripts/Demos/BiologyLesson.cs`:
- Có **14 object** riêng biệt đặt tên trùng khóa trong `BiologyLesson.Names` (không có tiền tố `VH_M_`, mà `key.Replace("VH_M_", "")` vẫn giữ nguyên tên gốc):
  - `heart_left_ventricle`, `heart_right_ventricle`, `interventricular_septum`, `left_cardiac_atrium`, `right_cardiac_atrium`
  - `mitral_valve`, `tricuspid_valve`, `aortic_valve`, `pulmonary_valve`
  - `ascending_aorta`, `aortic_arch`, `pulmonary_trunk`, `pulmonary_artery_L`, `pulmonary_artery_R`
- Vì vậy khi truyền vào `AddParts(focus, index: 1, centerWorld)`:
  - Mỗi object tự động nhận tên tiếng Việt đúng từ `Names`.
  - Mỗi object tự động nhận `MeshCollider`, `AnatomyPart`, `ScreenHoldTarget`.
  - Chức năng **Tách lớp** (`Separate()`) tự động tính hướng tách từ tâm `centerWorld` ra ngoài, tương ứng với panel *EXPLODED (TACH LOP)* trong `Preview/heart_schematic_preview.png`.
  - Chức năng **AURA** giữ nguyên `AuraTopic => 4 + organ` (= `5` khi `organ == 1`, khớp `AuraCards.Biology[1]`).

## 2. Cách kiểm tra nhanh (chỉ dùng để thử nghiệm/preview, không ghi đè W08)
1. Chờ Plus hoàn tất build hiện tại rồi mở Unity `6000.6.8f1`.
2. Unity sẽ tự nhập `Assets/External/Gemini/HeartSlice/Models/heart_schematic.obj` và `heart_schematic.mtl` (giữ nguyên các `.meta` đi kèm).
3. Kiểm tra Model Importer của `heart_schematic.obj`:
   - `Scale Factor`: `1.0`
   - `Import Materials`: bật hoặc ghi đè bằng `BiologyLesson.Surface` + `MaterialPropertyBlock` (code hiện có trong `InstantiateModel` tự động áp dụng `Surface`, `SetColor`, và `ModelOutline.Add`).
4. **Quy ước trục**: `+Y` hướng lên (superior), `+X` là bên trái giải phẫu (bên phải người xem khi nhìn mặt trước), `+Z` hướng về phía người xem (anterior). Nếu trong scene camera nhìn ngược trục Z, kiểm tra góc xoay gốc `model.localRotation` hoặc giữ mặc định đối chiếu nút **Xoay 45°**.
5. Để hiển thị thử lát cắt sơ đồ mà không thay đổi W08 `Tim.fbx`:
   - Tạo prefab hoặc đặt bản sao thử trong `Resources/SinhHoc/` theo tên riêng (ví dụ `Tim_so_do`), **chỉ** khi có yêu cầu chuyển sang chế độ nhẹ.
   - Luôn hiển thị nhãn cảnh báo từ `Data/lesson-heart-mr01.json -> disclaimerVi`: *"Mô hình sơ đồ gốc (không phải giải phẫu y khoa chính xác)."*

## 3. Khuyến nghị dùng bộ W08 vs lát cắt sơ đồ I11
- **Bài giảng giải phẫu tham chiếu**: Giữ nguyên `SinhHoc/Tim.fbx` + `SinhHoc/Mach_tim.fbx` từ W08 kèm ghi công CC BY 4.0 (NIH 3D `3DPX-021022`) trong `NOTICE.txt`.
- **Kiểm tra nhanh luồng MR-01 / fallback thiết bị nhẹ**: Dùng `heart_schematic.obj` (2.564 tam giác, ~1% so với W08).
- **Cần giữ nguyên**: API `0.2`, `AuraTopic`, ID ứng dụng, `DEVELOPMENT_BUILD` guards và `NOTICE.txt`.
