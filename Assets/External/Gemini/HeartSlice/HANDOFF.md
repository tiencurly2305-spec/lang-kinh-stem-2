# Bàn giao · Lăng Kính STEM 2.0

## Thông tin

- **Bên thực hiện và nhiệm vụ**: Gemini (worktree `Gemini`) — Checkpoint I11: Lát cắt bài Trái tim nhẹ theo MR-01 + rà soát bằng chứng asset Heart của W08.
- **Nhánh**: `gemini/assets-lessons`
- **Commit mốc được giao và commit cuối**: Mốc `4e2a031` · **Chưa commit/push** (để Plus rà diff và commit/push theo yêu cầu).
- **Pull request hoặc tên ZIP/patch chuyển riêng**: Thay đổi nằm trực tiếp trên working tree nhánh `gemini/assets-lessons` dưới `Assets/External/Gemini/` (+ `.meta` cha `Assets/External.meta`).

## Thay đổi

| Tệp tạo/sửa | Việc thay đổi | Module hoặc người phụ trách | Tệp .meta liên quan |
| --- | --- | --- | --- |
| `Assets/External/Gemini/HeartSlice/Models/heart_schematic.obj` | Tạo mô hình 3D sơ đồ gốc siêu nhẹ (14 object khớp khóa `BiologyLesson.Names`, 1.310 đỉnh / 2.564 tam giác) | Gemini (`Assets/External/Gemini/`) | `heart_schematic.obj.meta` |
| `Assets/External/Gemini/HeartSlice/Models/heart_schematic.mtl` | Định nghĩa vật liệu màu sơ đồ đi kèm `.obj` | Gemini (`Assets/External/Gemini/`) | `heart_schematic.mtl.meta` |
| `Assets/External/Gemini/HeartSlice/Preview/heart_schematic_preview.png` | Preview thật 1280×520 (mặt trước, mặt sau, tách lớp) render trực tiếp từ `heart_schematic.obj` | Gemini (`Assets/External/Gemini/`) | `heart_schematic_preview.png.meta` |
| `Assets/External/Gemini/HeartSlice/Data/asset-manifest.json` | Manifest nguồn/tác giả/giấy phép, SHA-256, thông số hình học và đối chiếu W08 | Gemini (`Assets/External/Gemini/`) | `asset-manifest.json.meta` |
| `Assets/External/Gemini/HeartSlice/Data/lesson-heart-mr01.json` | Mục lục bài Trái tim theo MR-01 (4 mục tiêu, 5 bước, 14 bộ phận, liên kết thẻ AURA `Biology[1]`) | Gemini (`Assets/External/Gemini/`) | `lesson-heart-mr01.json.meta` |
| `Assets/External/Gemini/HeartSlice/W08-HEART-AUDIT.md` | Báo cáo kỹ thuật có bằng chứng về `Tim.fbx` và `Mach_tim.fbx` của W08 và ghi công CC BY 4.0 trong `NOTICE.txt` | Gemini (`Assets/External/Gemini/`) | `W08-HEART-AUDIT.md.meta` |
| `Assets/External/Gemini/HeartSlice/INTEGRATION-BIOLOGYLESSON.md` | Hướng dẫn gắn/thử vào `BiologyLesson.cs` hiện có mà không đụng W08/Core/ID/API | Gemini (`Assets/External/Gemini/`) | `INTEGRATION-BIOLOGYLESSON.md.meta` |
| `Assets/External/Gemini/HeartSlice/HANDOFF.md` | Báo cáo bàn giao I11 theo `HANDOFF-TEMPLATE.md` | Gemini (`Assets/External/Gemini/`) | `HANDOFF.md.meta` |
| `Assets/External.meta`, `Assets/External/Gemini.meta`, `HeartSlice.meta`, `Models.meta`, `Preview.meta`, `Data.meta` | `.meta` thư mục chuẩn Unity 6000.6 (GUID duy nhất không trùng trong repo) | Gemini (chỉ `.meta` cha cần thiết) | — |

- **Việc đã làm**:
  - Xác nhận nhánh `gemini/assets-lessons`, HEAD `4e2a031`, cây làm việc sạch trước khi sửa.
  - Rà soát tĩnh `Tim.fbx` (14 model, ~82k đỉnh / ~164k tam giác) và `Mach_tim.fbx` (24 model, ~40k đỉnh / ~79k tam giác); xác nhận quyền CC BY 4.0 (NIH 3D `3DPX-021022`) được ghi trong `NOTICE.txt`, đồng thời ghi rõ FBX binary không nhúng metadata license/author.
  - Tạo tài nguyên minh họa sơ đồ gốc siêu nhẹ (`heart_schematic.obj/.mtl`), gắn nhãn sơ đồ rõ ràng (không tự nhận độ chính xác giải phẫu y khoa), render preview thật từ dữ liệu `.obj` đã lưu.
  - Lập mục lục bài MR-01, manifest nguồn/giấy phép, báo cáo rà soát W08 và hướng dẫn tích hợp `BiologyLesson.cs`.
  - Tạo đầy đủ `.meta` và kiểm tra cấu trúc tĩnh (desktop/static).
- **Việc còn thiếu hoặc ngoài phạm vi**:
  - Chưa mở Unity (`6000.6.8f1`) do Plus đang build.
  - Chưa sửa `BiologyLesson.cs`, scene `Biology.unity`, `Core`, ID, API `0.2`, `ProjectSettings` hay `NOTICE.txt`.
  - Chưa commit/push (để Plus rà diff trước).
  - Chưa bổ sung từ điển tiếng Việt cho `left_marginal_branch` và `pulmonary_vein_*` trong `BiologyLesson.Names` (nằm ngoài phạm vi ghi).
- **Ảnh hưởng đến API 0.2, ID Unity và các guard DEVELOPMENT_BUILD**: **Không ảnh hưởng** (chỉ thêm tệp dưới `Assets/External/Gemini/` và `Assets/External.meta`).

## Kiểm thử thực tế

| Loại kiểm thử | Lệnh hoặc thao tác | Môi trường, phiên bản | Kết quả thực tế và vị trí log đã lọc |
| --- | --- | --- | --- |
| MÔ PHỎNG (static/desktop) | Parse binary FBX `Tim.fbx` & `Mach_tim.fbx` bằng Python stdlib | Windows, Python 3.9.0 | **PASS** — xác nhận 14 + 24 node `VH_M_*`, SHA-256, `Creator: Blender 4.3.2`, không có license nhúng trong FBX. |
| MÔ PHỎNG (static/desktop) | Render trực tiếp `heart_schematic.obj` thành `heart_schematic_preview.png` và kiểm tra thị giác | Windows, Python 3.9.0 | **PASS** — 1280×520 PNG, thấy đủ 3 góc nhìn (trước, sau, tách lớp), 14 bộ phận, 1.310 đỉnh / 2.564 tam giác. |
| MÔ PHỎNG (static/desktop) | Kiểm tra tĩnh JSON (`json.load`), chỉ số mặt `.obj` hợp lệ, `.meta` đầy đủ & GUID duy nhất toàn repo, `git status` phạm vi | Windows, Python 3.9.0 + Git | **PASS** — chi tiết in trong tóm tắt bàn giao; không có GUID trùng, không có tệp ngoài `Assets/External/Gemini/` + `Assets/External.meta`. |
| CHƯA THỬ | Import vào Unity Editor `6000.6.8f1`, gắn vào `BiologyLesson`, kiểm tra collider/outline/tách lớp | Unity 6000.6.8f1 | **CHƯA THỬ** — không mở Unity theo chỉ đạo (Plus đang build). |
| THIẾT BỊ THẬT | Chạy trên điện thoại HONOR / Android APK | Android / HONOR | **CHƯA THỬ** — ngoài phạm vi I11. |

Không có APK/Wi-Fi trong checkpoint này. Không có thông tin bí mật hoặc định danh thiết bị trong tệp bàn giao.

## Dependency và tài nguyên

| Dependency hoặc tệp asset | Phiên bản | URL nguồn | Tác giả | License và điều kiện dùng/phân phối | Nội dung chỉnh sửa hoặc ghi công |
| --- | --- | --- | --- | --- | --- |
| `heart_schematic.obj` / `.mtl` / `preview.png` | I11 (2026-12-21) | Tự tạo trong repo (không tải ngoài) | Nhóm Lăng Kính STEM (Gemini) | Apache-2.0 theo LICENSE của repository | Minh họa sơ đồ gốc, **không** tự nhận độ chính xác giải phẫu y khoa |
| *Tham chiếu (không sao chép)*: W08 `Tim.fbx`, `Mach_tim.fbx` | W08 0.8.4 | https://3d.nih.gov/entries/21022 | Human Reference Atlas / NIH 3D (`3DPX-021022`) | CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/) | Đã ghi công tại `NOTICE.txt` dòng 7–10; giữ nguyên khi đóng gói |
| Dependency mới | — | — | — | **Không thêm dependency mới** | — |

- **Quyền hoặc cấu hình cần chủ dự án cấp**: Không cần quyền mới.
- **Việc đề nghị Plus kiểm tra trước khi tích hợp**:
  1. Rà `git status` và nội dung trong `Assets/External/Gemini/` (xác nhận không chạm ngoài phạm vi và không có bí mật).
  2. Commit/push nhánh `gemini/assets-lessons`.
  3. Sau khi xong build hiện tại, mở Unity `6000.6.8f1` để xác nhận import `.obj/.mtl` và GUID `.meta`.
  4. Cân nhắc ở checkpoint riêng: thêm tên tiếng Việt cho `left_marginal_branch` và `pulmonary_vein_*` trong `BiologyLesson.Names`, cùng tối ưu `MeshCollider` cho `Tim.fbx`/`Mach_tim.fbx`.
