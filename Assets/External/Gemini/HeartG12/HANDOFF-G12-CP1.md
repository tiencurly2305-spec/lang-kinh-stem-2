# Bàn giao G12 • Checkpoint 1 (Mô hình Tim/Cơ thể tối ưu Mobile + Prefab & Giao diện MR-01)

## 1. Thông tin chung

- **Nhánh**: `gemini/assets-lessons`
- **Kế thừa**: `23079a5` (G12.0 dữ liệu Tim) và `9ebec1c` (G12.1 dữ liệu & mô hình Hóa MR-01 nền).
- **Phạm vi**: Mọi tệp mới nằm độc lập trong `Assets/External/Gemini/` (kèm `.meta` chuẩn Unity 6000.6.8f1, **0 GUID trùng** trên 607 `.meta`). **Không** sửa scene chính, `Core`, `BiologyLesson.cs`, `ProjectSettings`, `Packages`, API `0.2`, ID `0–15` hay guard `DEVELOPMENT_BUILD`.

## 2. Kiểm kê & Tối ưu Mô hình 3D (Bản gốc + Bản tối ưu riêng)

Toàn bộ danh mục kiểm kê 14 FBX Sinh học gốc + 6 bộ W08A + 5 FBX NIH 3D tối ưu mobile kèm SHA-256, URL, giấy phép được ghi tại `Assets/External/Gemini/HeartG12/Data/project-3d-inventory-audit.json`.

| Mô hình tối ưu mới (`Assets/External/Gemini/...`) | Bản gốc giữ nguyên (`SinhHoc/`) | Tam giác gốc → Mobile | Giảm | Nguồn & Giấy phép |
| --- | --- | ---: | ---: | --- |
| `HeartG12/Models_Mobile/Tim_Mobile_LOD1.fbx` | `Tim.fbx` (14 mesh `VH_M_*`) | `164.107` → `100.776` | **-38,6%** | NIH 3D `3DPX-021022` · CC BY 4.0 |
| `BiologyNIH3D/Models_Mobile/Co_the_Mobile_LOD1.fbx` | `Co_the.fbx` (`VH_M_skin`) | `185.314` → `90.000` | **-51,4%** | NIH 3D `3DPX-021022` · CC BY 4.0 |
| `BiologyNIH3D/Models_Mobile/Mat_Mobile_LOD1.fbx` | `Mat.fbx` (23 mesh mắt trái) | `346.630` → `60.970` | **-82,4%** | NIH 3D `3DPX-021022` · CC BY 4.0 |
| `BiologyNIH3D/Models_Mobile/Phoi_Mobile.fbx` | `Phoi.fbx` (27 phân thùy) | `19.449` → `19.449` | Chuẩn hóa FBX | NIH 3D `3DPX-021022` · CC BY 4.0 |
| `BiologyNIH3D/Models_Mobile/Gan_Mobile.fbx` | `Gan.fbx` (26 cấu trúc) | `60.369` → `60.369` | Chuẩn hóa FBX | NIH 3D `3DPX-021022` · CC BY 4.0 |

- **Khóa nhận diện chuẩn**: `Tim_Mobile_LOD1.fbx` giữ **14/14 tên mesh `VH_M_*` khớp 100%** với `Tim.fbx` gốc, trong đó tâm thất trái là `VH_M_heart_left_ventricle`.
- **Điều kiện ghi công**: Giữ nguyên `NOTICE.txt` dòng 7–10 (*Human Reference Atlas, Body, Male `3DPX-021022`, NIH 3D, `https://3d.nih.gov/entries/21022`, CC BY 4.0*). Ghi rõ bản `*_Mobile_LOD1.fbx` là biến đổi giảm đa giác kỹ thuật, không tuyên bố chuẩn y khoa lâm sàng.

## 3. Prefab 3D & Thành phần Giao diện MR-01 đã dựng trong Unity 6000.6.8f1

| Prefab độc lập | Mô tả kỹ thuật |
| --- | --- |
| `Assets/External/Gemini/HeartG12/Prefabs/Heart_Anatomy_MR01.prefab` | Chuẩn hóa tỉ lệ **1:1 mét thực** (`0,124 × 0,146 × 0,118 m`, bù hệ số `100×` cm của Blender FBX), `LODGroup` kết hợp `LOD0` (`Tim.fbx` + `Mach_tim.fbx`) và `LOD1` (`Tim_Mobile_LOD1.fbx` + `Mach_tim.fbx`), gắn **38 `BoxCollider` nhẹ** theo đúng từng mesh `VH_M_*` (thay cho 243k-tri `MeshCollider`), kèm `InteractionAnchors` (`PivotCenter`, `GripLeftHand`, `GripRightHand`, `ExplodeOrigin`) và vật liệu URP Lit. |
| `Assets/External/Gemini/BiologyNIH3D/Prefabs/HumanBody_MR01.prefab` | Cơ thể người `LOD0` (185k tris) + `LOD1` (90k tris), tỉ lệ mét thực, pivot chân tại `y = 0`, `BoxCollider`, URP `Human_Skin_URP.mat`. |
| `Assets/External/Gemini/BiologyNIH3D/Prefabs/Lung_MR01.prefab` | Phổi 27 phân thùy + 7 mạch phổi (`41.691` tris), chuẩn hóa mét thực, `BoxCollider` từng phần. |
| `Assets/External/Gemini/UI_MR01/Prefabs/MR01_Heart_TocPanel.prefab` | Bảng mục lục nổi bên trái bài Tim theo `S02` (`#14252D` kính khói, `#65E6EA` nhấn, 4 chế độ `3D / Kiến thức / Mô phỏng / Kiểm tra`, tô sáng `→ Tâm thất trái (Đang chọn)`, thanh kéo cửa sổ). |
| `Assets/External/Gemini/UI_MR01/Prefabs/MR01_Heart_LeftVentriclePanel.prefab` | Bảng chi tiết khi chọn `VH_M_heart_left_ventricle` (chuẩn hóa `O₂` thay cho lỗi gõ `O₃` ở ảnh mẫu `S02`, hộp cảnh báo hổ phách không suy mức `O₂` từ màu mạch, 4 nút thao tác & hỏi AURA). |
| `Assets/External/Gemini/UI_MR01/Prefabs/MR01_HandActionAndDock.prefab` | Dock cố định 5 mục (`Trang chủ · Thư viện · AURA · Trình chiếu · Cài đặt`), 4 nút thao tác nhanh (`Xoay 45° · Tách/Lắp · Căn hướng · Đặt lại`) và 5 huy hiệu trạng thái tay phân biệt bằng cả hình dạng/icon lẫn màu sắc. |

- **Ảnh xem trước kết xuất trực tiếp từ camera URP của Unity 6000.6.8f1**: `Assets/External/Gemini/UI_MR01/Preview/mr01_heart_checkpoint1_unity.png`.

## 4. Kết quả kiểm thử (Máy tính vs HONOR)

| Hạng mục | Môi trường | Trạng thái | Bằng chứng |
| --- | --- | --- | --- |
| Import FBX, dựng Prefab, gán URP Material, kiểm lỗi Console | **UNITY DESKTOP** (`Unity 6000.6.8f1` batchmode trên Dell) | **PASS** (ExitCode `0`) | `Assets/External/Gemini/HeartG12/Data/unity-checkpoint1-verification.json` |
| Raycast trúng `VH_M_heart_left_ventricle` & 38 `BoxCollider` | **UNITY DESKTOP** (`Physics.SyncTransforms` + `BoxCollider.Raycast`) | **PASS** | `leftVentricleRaycastPass: true` |
| Tương phản chữ tiếng Việt WCAG ≥ 4,5:1 | **UNITY DESKTOP** (`M3Theme.Contrast`) | **PASS** | Trắng/Nền: **15,08:1** · Cyan/Nền: **10,55:1** · Hổ phách/Cảnh báo: **8,20:1** |
| Kiểm tra `.meta` đầy đủ & GUID duy nhất toàn repo | **MÁY TÍNH** (Python static check) | **PASS** | `0` thiếu `.meta`, `0` trùng GUID |
| Chạy thực tế trên điện thoại HONOR Magic6 Pro | **THIẾT BỊ THẬT (HONOR)** | **NOT TESTED** | Chưa có thiết bị nối ADB trong phiên này; Plus tích hợp và đo FPS/nhiệt thực tế |

## 5. Hướng dẫn tích hợp & Rollback cho Plus

- **Tích hợp nhanh**: Đặt `Heart_Anatomy_MR01.prefab` (hoặc nạp `Tim_Mobile_LOD1.fbx` cho cấu hình mobile nhẹ), nối sự kiện `M3Button.Button.onClick` trên 3 prefab UI trong `Assets/External/Gemini/UI_MR01/Prefabs/`.
- **Rollback**: `git revert <commit-checkpoint-1>` hoặc xóa các thư mục mới trong `Assets/External/Gemini/`.
