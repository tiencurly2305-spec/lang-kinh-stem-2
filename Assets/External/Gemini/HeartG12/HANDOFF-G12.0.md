# Bàn giao G12.0 • Dữ liệu bài Tim dùng được ngay

## Thông tin

- **Bên thực hiện và nhiệm vụ**: Gemini / Antigravity — G12.0 (Dữ liệu bài Tim topic 5 cho Plus tích hợp ngay).
- **Nhánh**: `gemini/assets-lessons`
- **Commit mốc**: `4b9b690ae3cc22a823517e6a6d8866a1d81cc4f2` (tiếp nối `4e2a031` và lát cắt I11 `f02bd46`).
- **Phạm vi**: Chỉ thêm dữ liệu độc lập dưới `Assets/External/Gemini/HeartG12/` (+ `.meta`) và công cụ kiểm thử ngoài `Assets/` tại `Tools/Gemini/G12/`. Không sửa scene chính, `BiologyLesson.cs`, `AuraCards.cs`, `Core`, `Packages`, `ProjectSettings`, API `0.2`, ID `0–15` hay guard `DEVELOPMENT_BUILD`.

## Thay đổi

| Tệp tạo mới | Nội dung | Tệp `.meta` |
| --- | --- | --- |
| `Assets/External/Gemini/HeartG12/Data/heart-manifest.json` | Manifest đường dẫn tương đối, GUID hiện có, SHA-256, số đỉnh/tam giác, nguồn/giấy phép CC BY 4.0, ghi chú bounds/LOD/collider/hit | `heart-manifest.json.meta` |
| `Assets/External/Gemini/HeartG12/Data/topic5-heart-parts.json` | Bảng ánh xạ toàn bộ 38 node (`Tim.fbx` 14 + `Mach_tim.fbx` 24) cho `topic = 5`, khóa chính xác `heart_left_ventricle` → `VH_M_heart_left_ventricle`, quy tắc `MISSING`/`DUPLICATE`, cảnh báo màu mạch ≠ mức O₂ | `topic5-heart-parts.json.meta` |
| `Assets/External/Gemini/HeartG12/Data/aura-cards-heart-draft.json` | Thẻ trả lời ngoại tuyến `draft`: mục lục, 4 chế độ (`Mô hình 3D`, `Kiến thức`, `Mô phỏng`, `Kiểm tra`), 11 thẻ `"Đây là gì?"`, 4 câu kiểm tra có giải thích, tham chiếu thẻ gốc `AuraCards.Biology[1]` | `aura-cards-heart-draft.json.meta` |
| `Assets/External/Gemini/HeartG12/Data/heart-reader-example.json` | Ví dụ thứ tự nạp và kết quả tra cứu mẫu cho Plus (`OK`, `MISSING`, `DUPLICATE`, `STALE_SESSION`) | `heart-reader-example.json.meta` |
| `Assets/External/Gemini/HeartG12/HANDOFF-G12.0.md` | Báo cáo bàn giao G12.0 | `HANDOFF-G12.0.md.meta` |
| `Tools/Gemini/G12/test_heart_g12.py` | Bộ kiểm thử độc lập G12.0 (12 phép thử) | (ngoài `Assets/`) |
| `Tools/Gemini/G12/heart_test.log` & `heart_test_report.json` | Kết quả kiểm thử G12.0 | (ngoài `Assets/`) |

## Xác minh FBX và đối chiếu S02–S03

| Tài sản gốc (giữ nguyên, KHÔNG đóng gói lại) | GUID `.meta` | Kích thước | SHA-256 (khớp R11) | Mesh | Tam giác trong tệp |
| --- | --- | ---: | --- | ---: | ---: |
| `Assets/_Project/Demos/Biology/Resources/SinhHoc/Tim.fbx` | `9df9f2e44dac5befb91acae8700ea30f` | 3.822.812 B | `0dc45a3d4ff5bfd29a620c45b73b7bb1f5336250155a28004d8e46fa06a83d29` | 14 | 164.107 |
| `Assets/_Project/Demos/Biology/Resources/SinhHoc/Mach_tim.fbx` | `596e6845a71a5f079b9ce2df8f866f15` | 1.846.508 B | `ac403d08a4fbf752feeb47ee7666eba5029210c68719667e997d5f00d965a957` | 24 | 79.485 |

- Tổng hai tệp là **243.592 tam giác**; đây **chưa phải** số tam giác mỗi frame trên thiết bị.
- **Không** dùng `heart_schematic.obj` (I11/R11) thay thế hai FBX giải phẫu.
- **Đối chiếu ảnh mẫu MR-01**:
  - `S02_TuanHoan_Tim.png`: Bố cục 3 cột (mục lục trái, tim giữa, chi tiết phải) + dock 5 nút + quả cầu AURA dưới phải. Phát hiện lỗi đánh máy trong ảnh mẫu **`"giàu O₃"`** → dữ liệu G12.0 ghi đúng **`"giàu O₂"`**. Ảnh mẫu tô xanh động mạch phổi theo mức O₂, trong khi `BiologyLesson.ColorFor` hiện tô đỏ theo loại mạch (động mạch). Đã tách rõ `biologyLessonColorRule` khỏi `oxygenLevelStatus` để tránh suy diễn sai.
  - `S03_TimTachLop4Buong.png`: Tách lớp 4 buồng và vách liên thất bằng hai tay. Đã ánh xạ đủ 4 buồng, 4 van, vách liên thất (`interventricular_septum`).

## Kiểm thử (NGHIEM-THU #08)

| Phép thử | Lệnh | Môi trường | Kết quả |
| --- | --- | --- | --- |
| G12.0 Data & Integrity Suite (12 ca) | `python -B Tools\Gemini\G12\test_heart_g12.py` | Windows, Python 3.9.0 (`SIMULATED_STATIC_DESKTOP`) | **PASS 12/12** — log tại `Tools/Gemini/G12/heart_test.log` |
| Quét tĩnh `check_r12.py` | `python -B check_r12.py <repo>` | Windows, Python 3.9.0 (`STATIC_REVIEW_ONLY`) | **PASS** (0 caller tự sửa ngoài phạm vi) |
| Unity Editor / HONOR | — | Chưa chạy trong phiên này | **NOT TESTED** — cần Plus đo bounds, LOD, MeshCollider và hit thực tế trên APK |

## Nguồn và giấy phép

- **Human Reference Atlas, Body, Male (`3DPX-021022`)**, NIH 3D — `https://3d.nih.gov/entries/21022` — **CC BY 4.0** (`https://creativecommons.org/licenses/by/4.0/`). Ghi công tại `NOTICE.txt` dòng 7–10. Header nhị phân FBX không nhúng thẻ license nên bắt buộc giữ nguyên `NOTICE.txt` khi đóng gói.
- Dữ liệu JSON biên soạn mới thuộc nhánh `gemini/assets-lessons`, trạng thái **`draft`** (cần thẩm định chuyên môn trước khi phát hành).

## Cách gỡ / quay lại

Xóa thư mục `Assets/External/Gemini/HeartG12/` (và `.meta`) cùng `Tools/Gemini/G12/` hoặc `git revert <commit-g12.0>`.
