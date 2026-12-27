# Cộng tác Lăng Kính STEM 2.0

Nguồn chung là [repository GitHub private](https://github.com/tiencurly2305-spec/lang-kinh-stem-2). `main` là mốc ổn định W08 0.8.4. Plus/Codex chịu trách nhiệm tích hợp cuối và duyệt chất lượng cùng kỹ sư trưởng. Mỗi bên dùng worktree riêng trên Dell hoặc clone riêng. Các cuộc trò chuyện chỉ nhận được ngữ cảnh do người điều phối chuyển qua nhiệm vụ, pull request và handoff.

| Nhánh | Worktree trên Dell | Phạm vi |
| --- | --- | --- |
| `main` | `Main` | Mốc tích hợp ổn định, cập nhật qua pull request được duyệt. |
| `codex/integration` | `Codex` | Tích hợp Unity, Core, APK, cấu hình gói và giao diện nối module. Phụ trách `Assets/Editor/`, `Packages/`, `ProjectSettings/`, `Assets/_Project/Scripts/Demos/`, `Assets/_Project/Scripts/Stereo/`, `Assets/StemCast/` và `Tools/` ngoài phạm vi đã giao cho QA hoặc H09. |
| `business01/platform-qa` | `Business01` | Android, ADB, Wi-Fi và kiểm thử nền tảng. Viết kịch bản kiểm thử, checklist và mẫu số liệu sạch trong `QA/Android/`, `QA/Platform/`. Rà mã Android trong `Assets/Plugins/Android/`; nếu cần sửa runtime, thống nhất tệp với Plus trước. Giữ APK và log thiết bị thật ở nơi bàn giao riêng ngoài Git. |
| `business10/hands` | `Business10` | H09 hai tay, 28 thao tác, mất dấu và phục hồi trong `Assets/_Project/Scripts/Hands/AuraHands/`, mô hình tay trong `Assets/_Project/Hands/`, kiểm thử tay trong `Assets/_Project/Tests/EditMode/Hand*Tests.cs` và tài liệu trong `QA/Hands/`. Plus giữ các điểm nối Core và `I10HandHost.cs`. |
| `gemini/assets-lessons` | `Gemini` | Tài nguyên 3D và hình ảnh trong `Assets/_Project/W08A/`, `Assets/_Project/UI/`, `Assets/_Project/Resources/Gemini/`; cảnh và asset bài học được giao trong `Assets/_Project/Demos/`. Giữ tệp `.meta` đi kèm. Thống nhất trước với Plus khi đụng binding, scene Core, cấu hình build hoặc mã runtime. |

`business01/platform-qa` và `gemini/assets-lessons` bắt đầu từ W08 ổn định. `business10/hands` bắt đầu từ I10 để có H09 hiện tại. I10 0.10.2 còn lỗi thao tác tay trên HONOR. Nhánh `antigravity/assets-ui` cũ được giữ để đối chiếu. Gemini dùng nhánh `gemini/assets-lessons` cho nhiệm vụ mới. Với việc nằm ngoài phạm vi, đề nghị Plus ghi nhận chủ sở hữu tệp trước khi sửa. Một tệp chỉ có một bên phụ trách tại một thời điểm.

## Bắt đầu phiên làm việc

1. Mở đúng worktree. Kiểm tra `git branch --show-current`, `git status --short --branch` và `git rev-parse --short HEAD`. Dừng đồng bộ khi có thay đổi chưa lưu và trao đổi với người đang giữ thay đổi đó.
2. Chạy `git fetch origin --prune` và `git merge --ff-only @{upstream}` từ nhánh được giao, sau khi kiểm tra cây làm việc sạch. Trong PowerShell, dùng `git merge --ff-only '@{upstream}'` để giữ nguyên tham chiếu Git.
3. Đọc `git log --oneline HEAD..origin/main` và `git diff HEAD...origin/main`. Khi cần nhận mốc mới từ `main`, trao đổi với Plus, xem diff rồi tích hợp thủ công **vào nhánh công việc** bằng `git merge --no-ff origin/main`. Xử lý xung đột theo quyền sở hữu tệp và chạy lại kiểm thử. Nếu nhánh cùng tên trên remote bị phân kỳ, báo điều phối trước khi cập nhật lịch sử.

## Commit, pull request và nghiệm thu

- Rà bí mật trước khi stage và trước khi push. Kiểm tra tên tệp, cấu hình, script, log và diff. Giữ API key, mật khẩu, token, keystore, signing key, thông tin cá nhân, cấu hình máy, cache và build bên ngoài Git. Chỉ stage đường dẫn thuộc phạm vi bằng `git add -- <tệp>`.
- Kiểm tra `git diff --check`, `git diff --cached --check`, `git diff --cached --name-status` và nội dung diff. Tạo commit có mục đích rõ ràng và đẩy **nhánh được giao**. Điền [HANDOFF-TEMPLATE.md](HANDOFF-TEMPLATE.md) và mở pull request vào `main`. Ghi commit mốc, tệp mới/sửa, lệnh và kết quả kiểm thử, dependency cùng giấy phép. Hạn chế log về đúng nội dung cần thiết và bỏ thông tin nhận dạng.
- Giữ API 0.2, ID Unity và các guard `DEVELOPMENT_BUILD` trừ khi chủ dự án duyệt riêng. Với asset lấy từ mạng, ghi URL nguồn trực tiếp, tác giả, tên/phiên bản license, điều kiện sử dụng và nghĩa vụ ghi công/phân phối. Ghi nội dung đã chỉnh và đường dẫn import. Tệp mới trong Unity đi cùng `.meta`. Dependency mới cần ghi lý do, nguồn, phiên bản, license và bước kiểm thử.
- Plus xem diff, phạm vi, API/ID/guard, xuất xứ và quyền sử dụng asset, dependency và kiểm thử liên quan. Chỉ đánh dấu **PASS thiết bị thật** khi có log hoặc kiểm thử thực tế. Gắn nhãn rõ **MÔ PHỎNG**, **THIẾT BỊ THẬT**, **CHƯA THỬ** hoặc **BỊ CHẶN**. Điện thoại vận hành qua Wi-Fi, USB dùng cho phát triển và ADB.
- Tắt quy trình merge tự động. Mọi cập nhật `main` đi qua pull request đã xem diff, kiểm thử và được duyệt. Các bên push nhánh công việc, giữ `main` cho bước tích hợp được kiểm soát.

## Mở repository và bàn giao

**Plus/Codex.** Mở worktree `Codex` và đối chiếu `codex/integration`. Trên Dell, Git dùng tài khoản đã xác thực qua Git Credential Manager.

**Business 01 và Business 10.** Mở đúng workspace Business. Nếu workspace cho phép plugin, vào **Settings → Plugins → GitHub**, đăng nhập bằng tài khoản GitHub có quyền trên repository và cấp quyền riêng cho repository này. Trong cuộc trò chuyện, yêu cầu đọc đúng nhánh và commit trong bảng. GitHub trong ChatGPT phục vụ đọc và phân tích. Khi có Codex hoặc Git được cấp quyền thực thi, mở worktree `Business01` hoặc `Business10` trên Dell, hoặc clone theo lệnh mẫu rồi kiểm tra nhánh. [Hướng dẫn GitHub trong ChatGPT](https://help.openai.com/en/articles/11145903-connecting-github-to-chatgpt)

**Gemini/Antigravity.** Chọn **This Computer → Project** và mở thư mục `01-Unity/STEM-Collaboration/Gemini` của workspace dự án trên Dell. Xác nhận `gemini/assets-lessons` trong trình chọn nhánh và bằng Git. Nếu cần một bản clone độc lập, chạy lệnh tương ứng trong thư mục cha còn trống.

```powershell
git clone --branch business01/platform-qa https://github.com/tiencurly2305-spec/lang-kinh-stem-2.git STEM-Business01
git clone --branch business10/hands https://github.com/tiencurly2305-spec/lang-kinh-stem-2.git STEM-Business10
git clone --branch gemini/assets-lessons https://github.com/tiencurly2305-spec/lang-kinh-stem-2.git STEM-Gemini
git branch --show-current
git status --short --branch
```

Sau khi clone, chạy hai lệnh kiểm tra bên trong thư mục vừa tạo. Mỗi workspace tự cấp quyền bằng tài khoản được phép. Chuyển yêu cầu, commit mốc và kết quả qua pull request hoặc [mẫu bàn giao](HANDOFF-TEMPLATE.md). Giữ thông tin đăng nhập riêng.

Nếu workspace thiếu GitHub hoặc chỉ có quyền đọc, Plus có thể gửi ZIP từ **commit đã kiểm tra**, chỉ gồm tệp được Git theo dõi cần cho nhiệm vụ. Bên nhận trả về mẫu bàn giao cùng patch từ đúng commit mốc, hoặc ZIP chứa các tệp sửa và `.meta` cần thiết. Plus rà bí mật, phạm vi, license và chạy `git apply --check <patch>` trên worktree phụ trách trước khi đề nghị tích hợp. ZIP/patch trao đổi riêng qua kênh chủ dự án cho phép.
