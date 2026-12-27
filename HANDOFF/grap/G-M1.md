# Bàn giao · Lăng Kính STEM 2.0 · Checkpoint G-M1 (Kiểm kê 70 mô hình nền & Lô 1 Địa lý)

## Thông tin

- **Bên thực hiện và nhiệm vụ**: Grap (`#5` — Kiểm kê nguồn, giấy phép, ngân sách mô hình 3D & bổ sung tài nguyên 3D đa môn).
- **Nhánh**: `grap/models` → PR vào `develop`
- **Commit mốc được giao**: `ca5cdba7120cd9276bbef2e1a719fec015a8417c` (tag bảo toàn: `recovery/grap-start-ca5cdba`)
- **Trạng thái nhãn**: `NEEDS-INTEGRATION` / `DEVICE-TEST-PENDING`

## Thay đổi

| Tệp tạo/sửa | Việc thay đổi | Module hoặc người phụ trách | Tệp .meta liên quan |
| --- | --- | --- | --- |
| `Assets/External/Grap/Manifests/baseline-70-models-audit.json` | Kiểm kê đầy đủ 70 mô hình nền (24 FBX + 46 OBJ): nguồn trực tiếp, tác giả, giấy phép, điều kiện ghi công, SHA-256, GUID `.meta`, số tam giác, kích thước mét và cảnh báo ngân sách mobile. | Grap (`#5`) | Có (`.meta` mới độc lập) |
| `Assets/External/Grap/Geography/Models/*.obj` (22 tệp) | Bổ sung 11 cặp mô hình `LOD0` + `LOD1` môn Địa lý & Khoa học Trái Đất (Quả địa cầu NASA tách 4 lớp + mảnh cắt rời, địa hình núi lửa khiên Tharsis NASA, hố va chạm Aristarchus NASA LRO, trầm tích Gale NASA, vệ tinh quan sát Trái Đất EO-1 & hải dương OSTM Jason-2, la bàn thực địa CC0, mẫu đá bazan & đá xâm nhập CC0, ranh giới mảng kiến tạo hút chìm tách 4 khối, núi lửa tầng bổ dọc tách 4 phần). | Grap (`#5`) | Có (22 `.obj.meta` chuẩn Unity 6000) |
| `Assets/External/Grap/Geography/Textures/*.jpg` (4 tệp) | Texture `1k` nén nhẹ mobile (`<= 1024px` JPEG) trích từ NASA Earth GLB & Poly Haven CC0. | Grap (`#5`) | Có (4 `.jpg.meta` giới hạn Android 1024px) |
| `Assets/External/Grap/Manifests/grap-models-manifest.json` | Manifest truy xuất nguồn gốc, URL tải trực tiếp, tác giả, license, SHA-256 bản gốc & bản tối ưu, số tam giác `LOD0`/`LOD1`, kích thước mét và danh sách sub-mesh tách rời. | Grap (`#5`) | Có |
| `DESIGN-SYSTEM/models.json` | Khóa toàn vẹn SHA-256 cho toàn bộ 92 tệp hình học (70 tệp gốc giữ nguyên 100% SHA-256 & `.meta` + 22 tệp Địa lý mới). | Grap (`#5`) / Plus review | Không (ngoài `Assets/`) |

- **Việc đã làm**:
  - Đối chiếu 100% 24 FBX nền (14 FBX giải phẫu NIH 3D / HRA `3DPX-021022` CC BY 4.0, 5 FBX Mobile LOD CC BY 4.0, 5 FBX Poly Haven CC0 1.0) và 46 OBJ nền; xác nhận **0 tệp vi phạm bản quyền cần cách ly**; đánh dấu 7 tệp FBX giải phẫu gốc `> 100k tris` để ưu tiên dùng bản giảm đa giác trên mobile.
  - Bàn giao Lô 1 môn **Địa lý** (11 mô hình × 2 mức `LOD0/LOD1` = 22 tệp OBJ) đặt độc lập trong `Assets/External/Grap/Geography/`, không đụng chạm `Assets/External/Gemini/**`.
- **Việc tiếp theo ngay trong phiên (G-M2 & G-M3)**:
  - Lô 2: **Hóa học & Sinh học** (9 phân tử 3D PubChem Public Domain, mạng tinh thể NaCl tách ion, xe đẩy thí nghiệm CC0, bình định mức & buret chuẩn độ tách nắp/khóa, 7 cơ quan giải phẫu HRA CC BY 4.0 tối ưu sâu `< 24k tris`, kính hiển vi/kính lúp/thực vật CC0, đại phân tử RCSB PDB CC0 `1BNA` ADN, `1EHZ` tARN, `4HHB` Hemoglobin, tế bào động vật tách rời 8 bào quan).
  - Lô 3: **Vật lý & Toán học** (Dụng cụ đo CC0 chuẩn hóa đúng tỉ lệ mét khắc phục lỗi scale `0.001 m`, động cơ/máy phát tách stato-rôto, bộ quang học, hình nón cắt 4 thiết diện Conic tách rời, 5 khối đa diện đều Platonic, mặt bậc hai 3D).
- **Ảnh hưởng đến API 0.2, ID Unity và các guard DEVELOPMENT_BUILD**: Không ảnh hưởng (0 dòng thay đổi trong `Core`, `Scenes`, `Scripts`, `ProjectSettings`, `Packages`).

## Kiểm thử thực tế

| Loại kiểm thử | Lệnh hoặc thao tác | Môi trường, phiên bản | Kết quả thực tế và vị trí log đã lọc |
| --- | --- | --- | --- |
| MÔ PHỎNG / KIỂM TRA TĨNH | Kiểm tra Blender 5.3.1 headless import/export + đối chiếu `TESTS/check.py` (GUID `.meta`, khóa bí mật, scene, package, khớp 100% `DESIGN-SYSTEM/models.json`) | Windows 10 x64, Python 3.12, Blender 5.3.1 | **PASS** (92 models khớp SHA-256, 0 trùng GUID `.meta`, ngoại trừ 3 thư mục rỗng cũ từ `ca5cdba` đã được Plus xử lý ở PR #8). |
| CHƯA THỬ | Mở Unity 6000.6.8f1 Editor / Build APK / Chạy trên HONOR Magic6 Pro | Unity 6000.6.8f1 / HONOR Magic6 Pro | **NOT TESTED** trong G-M1 (chờ Plus và QA độc lập chạy `TESTS/unity.sh` trên clone sạch và đo FPS trên kính). |
