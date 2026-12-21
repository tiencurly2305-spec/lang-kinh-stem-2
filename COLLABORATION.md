# Codex và Antigravity · Lăng Kính STEM 2.0

Mỗi AI mở cửa sổ riêng cho thư mục đã cấp. Hai thư mục là hai Git worktree và dùng chung remote `origin` sau khi GitHub private được kết nối. Dùng `git branch --show-current` để đối chiếu trước khi sửa.

| Nhánh | Thư mục và phạm vi |
| --- | --- |
| `main` | `Main`. Mốc tích hợp W08 0.8.4. Cập nhật qua pull request đã duyệt. |
| `codex/integration` | `Codex`. Tích hợp I10. Phụ trách `Assets/_Project/Scripts/`, `Assets/StemCast/`, `Assets/Plugins/`, `Packages/`, `ProjectSettings/` và `Tools/`. |
| `antigravity/assets-ui` | `Antigravity`. Phụ trách tài nguyên 3D, prefab và giao diện trong `Assets/_Project/W08A/`, `Assets/_Project/UI/` và `Assets/_Project/Resources/Antigravity/`. Giữ tệp `.meta` đi kèm. |

Thống nhất trước nếu cần sửa scene, prefab có binding hoặc mã UI thuộc phạm vi Codex. Ghi tệp và người phụ trách trong pull request. Tránh mở cùng worktree cho cả hai AI và tránh sửa cùng một tệp đồng thời. Giữ API 0.2, ID Unity, cờ DEVELOPMENT_BUILD và Core theo chỉ đạo dự án.

## Trước phiên làm việc

1. Chạy `git status --short --branch`. Nếu có thay đổi của phiên trước, giữ nguyên và rà soát trước khi đồng bộ.
2. Khi remote đã kết nối, chạy `git fetch origin --prune` và `git branch -vv`. Trên nhánh của mình, chạy `git merge --ff-only origin/<tên-nhánh>` nếu nhánh theo dõi đã tồn tại. Nếu lịch sử phân kỳ, xem diff và phối hợp xử lý trước.
3. Xem thay đổi từ `main` bằng `git log --oneline HEAD..origin/main`. Khi cần đưa thay đổi ổn định vào nhánh đang làm, rà diff, giải quyết xung đột trên nhánh riêng và chạy lại kiểm thử liên quan.

## Trước khi đề nghị hợp nhất

Xem `git diff --check`, `git diff --cached` và danh sách tệp đã stage. Kiểm tra bí mật trước khi stage, gồm API key, token, keystore và dữ liệu cá nhân. Kiểm tra meta, GUID, vật liệu, collider và license cho tài nguyên mới. Sau kiểm thử liên quan, push nhánh riêng và mở pull request vào `main` với kết quả kiểm thử. Merge sau khi đã xem diff và duyệt. Giữ bản build và cache trên máy.

I10 0.10.2 là mốc tích hợp đang thử nghiệm. Thao tác hai tay còn lỗi trên HONOR. Cấu hình LAN và bí mật được đặt riêng trên thiết bị thử. Tác vụ chuẩn bị Git không chạy Unity hoặc build APK.
