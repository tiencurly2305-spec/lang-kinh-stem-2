# Bàn giao · Lăng Kính STEM 2.0 · Checkpoint G-M2 & G-M3 (Hoàn chỉnh Thư viện 51 Bộ Mô hình 3D 5 Môn — 102 Tệp LOD0/LOD1)

## Thông tin

- **Bên thực hiện và nhiệm vụ**: Grap (`#5` — Kiểm kê nguồn, giấy phép, ngân sách mô hình & phát triển tài nguyên 3D Hóa học, Sinh học, Vật lý, Toán học và Địa lý).
- **Nhánh**: `grap/models` → PR `#13` vào `develop`
- **Commit mốc được giao**: `ca5cdba7120cd9276bbef2e1a719fec015a8417c`
- **Checkpoint trước**: `G-M1` (`82936a46f9a543d13bf828a208ed72c6e69228ab` — Kiểm kê 70 mô hình nền + 11 cặp mô hình Địa lý)
- **Trạng thái nhãn**: `NEEDS-INTEGRATION` / `DEVICE-TEST-PENDING`

## Tổng kết tài nguyên 3D đã tải, tối ưu và bàn giao (`Assets/External/Grap/`)

Tổng cộng **51 bộ mô hình 3D mới** × 2 mức **`LOD0` + `LOD1` = 102 tệp hình học `.obj`** + **15 texture nén nhẹ `<= 1024px`** (cùng **70 tệp hình học nền** đã đối chiếu nguyên vẹn = **172 tệp hình học** được khóa SHA-256 trong `DESIGN-SYSTEM/models.json`):

| Môn học | Thư mục độc lập | Số bộ mô hình (`LOD0`+`LOD1`) | Nguồn dữ liệu & Giấy phép đã xác minh |
| --- | --- | --- | --- |
| **Địa lý** | `Assets/External/Grap/Geography/` | **11 bộ (22 OBJ + 4 Tex)** | NASA Science Earth GLB, NASA 3D Resources DEM/GLB (Tharsis, Aristarchus LRO, Gale, EO-1, OSTM Jason-2 — Public Domain), Poly Haven CC0 (`seadogs_compass`, `moon_rock_02`, `rock_07`), Grap Analytical Geology (Apache-2.0). |
| **Hóa học** | `Assets/External/Grap/Chemistry/` | **13 bộ (26 OBJ + 1 Tex)** | 9 cấu trúc 3D thực nghiệm NCBI PubChem (`H2O`, `CO2`, `NH3`, `CH4`, `C6H6`, `C2H5OH`, `CH3COOH`, `H2SO4`, `D-Glucose` — Public Domain), Poly Haven CC0 (`industrial_storage_cart`), mạng tinh thể NaCl 3×3×3 tách ion & bộ Bình định mức / Buret chuẩn độ tách nút-khóa vòi (Apache-2.0). |
| **Sinh học** | `Assets/External/Grap/Biology/` | **15 bộ (30 OBJ + 5 Tex)** | 7 cơ quan giải phẫu Human Reference Atlas (CC BY 4.0: Tim 4 buồng tách van/tâm thất trái, Não Allen, Thận 22 phần, Tủy sống, Xương chậu, Ruột non, Tuyến tụy — giảm từ `83k–656k` xuống `LOD0 <= 24k / LOD1 <= 7.5k`), 4 thiết bị/thực vật Poly Haven CC0 (2 kính hiển vi, kính lúp, cây Hồng môn), 3 đại phân tử tinh thể học RCSB PDB CC0 (`1BNA` B-ADN, `1EHZ` tARN, `4HHB` Hemoglobin 4 chuỗi), Tế bào động vật tách 8 bào quan (Apache-2.0 — chủ động loại trừ `NIH 3DPX-015797` do vướng `CC-BY-NC-SA`). |
| **Vật lý** | `Assets/External/Grap/Physics/` | **8 bộ (16 OBJ + 5 Tex)** | 4 dụng cụ Poly Haven CC0 chuẩn hóa đúng tỉ lệ mét (khắc phục lỗi `0.001 m` của `lightbulb_01` → `0.115 m` và `measuring_tape_01` → `0.095 m`, đồng hồ bấm giờ nhẹ `4.2k tris`, cờ lê mô-men lực `0.25 m`), Kính thiên văn quang học NASA Hubble (Public Domain), Động cơ điện DC tách 6 phần, Bàn quang học 5 phần tử rời, Máy biến áp U-I tách gông & 2 cuộn dây (Apache-2.0). |
| **Toán học** | `Assets/External/Grap/Mathematics/` | **4 bộ = 17 khối rời (8 OBJ)** | Bộ 5 khối đa diện đều Platonic tách rời từng khối (Tứ diện, Lập phương, Bát diện, Thập nhị diện 12 mặt ngũ giác đều, Nhị thập diện), Mặt nón đôi Apollonius + 4 mặt phẳng cắt Conic rời, Mặt yên ngựa Paraboloid Hypebolic `z = x² − y²`, Bộ 4 khối tròn xoay (Apache-2.0). |

## Đề xuất cập nhật ghi công CC BY 4.0 khi Plus tích hợp vào `NOTICE.txt`
Khi gộp vào `develop`, đề nghị Plus bổ sung dòng ghi công CC BY 4.0 cho 7 cơ quan giải phẫu Human Reference Atlas (`https://humanatlas.io/3d-reference-library`, Indiana University / HuBMAP / Allen Institute, CC BY 4.0 — đã giảm đa giác `LOD0`/`LOD1` cho thiết bị di động). Các tài nguyên NASA (Public Domain), NCBI PubChem (Public Domain), RCSB wwPDB (CC0 1.0) và Poly Haven (CC0 1.0) đều cho phép phân phối tự do và đã ghi công đầy đủ trong `Assets/External/Grap/Manifests/grap-models-manifest.json`.

## Kiểm thử thực tế

| Loại kiểm thử | Lệnh hoặc thao tác | Môi trường, phiên bản | Kết quả thực tế |
| --- | --- | --- | --- |
| KIỂM TRA TĨNH & BLENDER 5.3.1 | Đo đa giác, hướng pháp tuyến, tỉ lệ mét `1:1m`, kiểm tra toàn bộ GUID `.meta` và đối chiếu `TESTS/check.py` + `DESIGN-SYSTEM/models.json` | Windows 10 x64, Python 3.12, Blender 5.3.1 | **PASS** (**172/172** tệp hình học khớp 100% SHA-256; **0** trùng GUID `.meta`; **0** tệp thiếu quyền sử dụng; giữ nguyên 100% `Core`, `Scenes`, `Packages`, `ProjectSettings` và `Assets/External/Gemini/**`). |
| CHƯA THỬ | Nạp prefab trong Unity 6000.6.8f1 (`TESTS/unity.sh`) & đo FPS thực tế trên HONOR Magic6 Pro | Unity 6000.6.8f1 / HONOR Magic6 Pro | **NOT TESTED** trên thiết bị thật (cần Plus & QA độc lập chạy trên clone sạch sau khi review PR `#13`). |
