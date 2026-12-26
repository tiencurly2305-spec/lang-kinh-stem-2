# MR-01 V2 — 63 ảnh chuẩn giao diện

Nguồn: ZIP do chủ dự án cung cấp. 63 PNG nguyên bản, không chỉnh sửa, không nén lại; 10 danh mục. 62 ảnh 1344×756 và P04 756×1344. Kiểm tra hash trong manifest.json.

Đây là ảnh tham chiếu thiết kế, không phải UI runtime. Giữ ngoài Assets; không đưa vào APK. Các nhóm lấy ảnh bằng Git từ nhánh design/mr01-v2; không cần merge nhánh này vào nhánh làm việc.

Issue #6: https://github.com/tiencurly2305-spec/lang-kinh-stem-2/issues/6. Đối chiếu từng ID với render Unity, kiểm tra chức năng, không dùng PNG làm UI giả. Các ID ảnh không thay thế ID runtime 0–15 của hợp đồng API 0.2.

Từ root repo, khi muốn trích riêng ảnh sang thư mục ngoài worktree:

```bash
git fetch origin design/mr01-v2
git archive FETCH_HEAD DESIGN-SYSTEM/MR01/v2 | tar -x -C /path/to/reference-directory
```
