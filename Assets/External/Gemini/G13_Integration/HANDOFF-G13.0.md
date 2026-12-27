# Bàn giao R13 • Checkpoint G13.0 (Liên kết Plus, Kiểm toán GUID toàn Repo & Adapter G12)

- **Nhóm / Checkpoint**: Gemini (Antigravity) · `G13.0` · 22/12/2026
- **Worktree / Nhánh**: `Gemini` (`c:\Users\Tien\Documents\Lang-Kinh-STEM\01-Unity\STEM-Collaboration\Gemini`) · `gemini/assets-lessons`
- **Base SHA (G12-CP2)**: `0e1bf0fc31035e71f2f4018c4ea04871c3747200`
- **Git remote & Hộp thư R13**: Remote `origin` xác minh fetch/push hoạt động; hộp thư `R13-Handoff` đã khởi tạo và kiểm tra `8/8` unit test (`test_r13_exchange.py` OK).

## 1. Kết quả rà soát toàn diện G12 theo PHAN-TICH-R12.md

- **Kiểm toán GUID toàn bộ `Assets/` (không chỉ thư mục riêng)**: Quét **701 tệp `.meta`** toàn repository → **0 GUID trùng**, **0 tệp thiếu `.meta`**.
- **Bài Tim (`topic = 5`)**: Đủ **38 `partKey`**, `heart_left_ventricle` khớp chính xác `VH_M_heart_left_ventricle`, có cả bản gốc W08 (`Tim.fbx` 164.107 tris) và bản tối ưu mobile (`Tim_Mobile_LOD1.fbx` 100.776 tris, -38,6%), prefab 1:1 mét `Heart_Anatomy_MR01.prefab` với 38 `BoxCollider` nhẹ.
- **Hóa / Lý / Toán & Giao diện MR-01**: Đủ **23 prefab 3D** (3 Sinh học + 17 Hóa MR/CC0 + 3 Lý/Toán), **5 prefab giao diện MR-01**, kho **39 hóa chất** mở tự do.

## 2. Phần mới bàn giao trong G13.0

1. `Assets/External/Gemini/Scripts/CardboardXR.Gemini.Assets.asmdef` — Assembly độc lập (`CardboardXR.Gemini`) chỉ tham chiếu `CardboardXR.UI`, `CardboardXR.Interaction`, `UnityEngine.UI`, `Unity.TextMeshPro` (không chạm `Core` hay `Demos`).
2. `GeminiMr01UiAdapter.cs` — Adapter gắn lên 5 prefab UI MR-01 để Plus nối `UnityAction` theo tên nút (`BindButton("BtnSplit", ...)`), đổi `Selected` của tab chế độ và điều khiển 5 huy hiệu trạng thái tay (`Hover/Select/Grab/Lost/Disabled`).
3. `GeminiAnatomyPrefabAdapter.cs` — Adapter tra cứu nghiêm ngặt `VH_M_*` (`Ok / Missing / Duplicate / StaleSession / TopicMismatch`), tô sáng bằng `MaterialPropertyBlock` không sinh GC, tách lớp hướng tâm và ẩn/cô lập mạch.
4. `GeminiTwoHandBottleAdapter.cs` — Adapter cho chai nắp rời (`MR01_Chem_BottleClear_DetachedCap`, `MR01_Chem_BottleAmber_DetachedStopper`) đáp ứng `H12-LAB-25.md` và `NGHIEM-THU #25` (mở nắp → đặt nắp xuống bàn giải phóng tay phụ → nghiêng rót → dựng đứng hoặc mất dấu tay là ngắt dòng ngay, không phát click/rót giả).
5. `Assets/External/Gemini/G13_Integration/G13.0-Prefab-Binding-Map.json` — Bảng ánh xạ chi tiết toàn bộ 5 UI Prefab + 23 Model Prefab → GUID, SHA-256, danh sách tên `M3Button`, điểm neo `InteractionAnchors`, giấy phép và adapter tương ứng.

## 3. Hướng dẫn Plus tích hợp nhanh & Rollback

- **Tích hợp**: Thêm tham chiếu `"CardboardXR.Gemini.Assets"` vào `CardboardXR.Demos.asmdef` (hoặc gọi qua reflection/Instantiate trực tiếp prefab trong `Assets/External/Gemini/`). Với UI Tim: Instantiate `MR01_Heart_TocPanel.prefab` + `MR01_Heart_LeftVentriclePanel.prefab`, gắn `GeminiMr01UiAdapter` và gọi `BindButton`.
- **Kiểm thử**:
  - `python -B Tools/Gemini/R13/audit_g13_0.py` → **PASS** (`DESKTOP`, 0 trùng GUID trên toàn repo).
  - `python -B Tools/Gemini/G12/test_heart_g12.py` & `test_chemistry_g12.py` → **PASS 24/24** (`SIMULATED`).
  - Thiết bị thật **HONOR Magic6 Pro**: **NOT TESTED** (chờ Plus nối vào APK R13).
- **Rollback**: `git revert <head-g13.0>` hoặc xóa `Assets/External/Gemini/Scripts/` và `Assets/External/Gemini/G13_Integration/`.
