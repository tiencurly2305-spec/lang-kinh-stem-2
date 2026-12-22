# Bàn giao G12.1 • Bộ tài nguyên Hóa học MR-01 trong không gian thực

## Thông tin

- **Bên thực hiện và nhiệm vụ**: Gemini / Antigravity — G12.1 (Tài nguyên 3D MR-01 tách rời, không phòng kín + dữ liệu Hóa học tự do/hướng dẫn + bộ kiểm thử mô phỏng).
- **Nhánh**: `gemini/assets-lessons`
- **Commit mốc trước G12.1**: `23079a5` (G12.0 Tim). Gốc ban đầu: `4b9b690ae3cc22a823517e6a6d8866a1d81cc4f2`.
- **Phạm vi**: Chỉ thêm tệp độc lập dưới `Assets/External/Gemini/ChemistryMR/` (+ `.meta`) và kiểm thử ngoài `Assets/` tại `Tools/Gemini/G12/`. Không sửa scene chính, `ChemistryLab.cs`, `LabRoom.cs`, `Core`, `Packages`, `ProjectSettings`, API `0.2`, ID `0–15` hay guard `DEVELOPMENT_BUILD`.

## Thay đổi

| Thư mục / Tệp | Nội dung |
| --- | --- |
| `Assets/External/Gemini/ChemistryMR/Models/*_lod0.obj`, `*_lod1.obj`, `mr01_chemistry.mtl` | 13 mô hình 3D MR-01 tách rời (LOD0: **1.980** tam giác, LOD1: **1.200** tam giác): bàn, tủ dụng cụ, tủ hóa chất, chai trong, chai hổ phách, lọ miệng rộng, nắp vặn, nút nhám, cốc 250 mL, ống nghiệm 20 mL, giá đỡ 6 ống, ống nhỏ giọt, đũa khuấy. **Không có tường/sàn/trần.** |
| `Assets/External/Gemini/ChemistryMR/Preview/chemistry_mr01_preview.png` | Ảnh preview 1280×560 render trực tiếp từ `.obj` (toàn cảnh MR-01 + cận cảnh dụng cụ trên bàn) |
| `Assets/External/Gemini/ChemistryMR/Data/equipment-catalog.json` | Bảng đơn vị (m), trục Unity (`+X, +Y, +Z`), tỉ lệ `1.0`, pivot, `gripPrimary`, `gripSecondary` (mã tay 25), `pourMouth`, bản lề tủ, collider đơn giản, dung tích, khối lượng, LOD |
| `Assets/External/Gemini/ChemistryMR/Data/chemicals-inventory.json` | Kho 39 hóa chất đồng bộ `LabRoom.cs`, mở chọn tự do (`lockedByStage: false`), phân khu tương thích, cảnh báo an toàn |
| `Assets/External/Gemini/ChemistryMR/Data/reactions-verified.json` | Dữ liệu 4 trạng thái (`reaction`, `no_reaction`, `missing_condition`, `insufficient_data`), bảng độ phủ 6 bài lõi (topic 10–15) |
| `Assets/External/Gemini/ChemistryMR/Data/decouple-shell-changestation.json` | Danh sách vị trí cần Plus tách khỏi `Shell()` và `ChangeStation()` trong runtime |
| `Assets/External/Gemini/ChemistryMR/Data/missing-assets-table.json` | Danh sách dụng cụ phụ chưa dựng trong lõi G12.1 (bình tam giác, bình định mức, ống đong, buret, pipet bầu, phễu, kẹp gỗ, cân, khay, kính bảo hộ, bình tia) |
| `Tools/Gemini/G12/test_chemistry_g12.py` & `chemistry_test_report.json` | Bộ kiểm thử độc lập 12 phép thử mô phỏng thao tác tay 25, tràn, mất tay, 4 trạng thái phản ứng, bảo toàn mol, bất biến zoom |

## Hướng dẫn import & tách runtime cho Plus

1. Các tệp `.obj` dưới `Assets/External/Gemini/ChemistryMR/Models/` đã có `.meta` GUID duy nhất (0 trùng trên 571 `.meta`). Đơn vị `1.0` = mét, pivot đáy `y = 0`.
2. Gắn collider đơn giản (`BoxCollider`/`CapsuleCollider`) theo trường `collider` trong `equipment-catalog.json`; **không** gắn `MeshCollider` nặng.
3. Gắn `LODGroup` dùng `*_lod0.obj` (gần) và `*_lod1.obj` (xa).
4. Đặt đồng thời `bench_mr` (`[0, 0, 0]`), `cabinet_tools` (`[-1.10, 0, 1.15]`), `cabinet_reagents` (`[1.10, 0, 1.15]`) trong cùng không gian thật; xem `decouple-shell-changestation.json` để bỏ gọi `Shell()` và dịch chuyển toàn cảnh trong `ChangeStation()`.

## Kiểm thử (NGHIEM-THU #18)

| Phép thử | Lệnh | Môi trường | Kết quả |
| --- | --- | --- | --- |
| G12.1 Chemistry Simulation Suite (12 ca) | `python -B Tools\Gemini\G12\test_chemistry_g12.py` | Windows, Python 3.9.0 (`SIMULATED_STATIC_DESKTOP`) | **PASS 12/12** — log tại `Tools/Gemini/G12/chemistry_test.log` |
| Preview trực quan `.obj` | Kiểm tra ảnh `chemistry_mr01_preview.png` | Desktop render | **PASS** — không tường/sàn/trần, thấy rõ bàn, 2 tủ, dụng cụ |
| Unity Editor / HONOR (#19) | — | Chưa chạy trong phiên này | **NOT TESTED** |

## Nguồn và giấy phép

- Toàn bộ 13 mô hình `.obj`, `.mtl` và ảnh preview là **hình học thủ tục gốc** tạo trong đợt G12.1 (Apache-2.0 theo `LICENSE` repository), không phụ thuộc tải ngoài. Các dụng cụ phụ nếu Plus muốn thay bằng asset PBR có thể rà nguồn CC0 (Poly Haven / Kenney) và ghi công riêng trước khi nhập.

## Cách gỡ / quay lại

Xóa thư mục `Assets/External/Gemini/ChemistryMR/` (và `.meta`) cùng `Tools/Gemini/G12/` hoặc `git revert <commit-g12.1>`.
