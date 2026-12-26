# Quy trình chung
Kho duy nhất là https://github.com/tiencurly2305-spec/lang-kinh-stem-2 (private). Tên nhóm là vai trò, không suy đoán tài khoản GitHub. Bảng dưới quy định phạm vi. Mỗi tệp chỉ một nhóm giữ tại một thời điểm.

|Nhóm|Nhánh làm việc|Phạm vi|
|---|---|---|
|Plus|codex/integration|Kiến trúc, Core, Stereo, cấu hình, build APK, API và tích hợp. plus/coordination là nhánh PR #8|
|Business 01|business01/aura|AURA, Tools/Gemini, thẻ, giọng nói, Gemma và Ollama. Phối hợp Plus khi sửa AuraBridge|
|Business 10|business10/interaction|AuraHands, Hand*, QA/Hands, 28 thao tác, tương tác và vật lý. I10HandHost do Plus duyệt|
|Business 08|business08/cast|Tools/Cast, Assets/StemCast, trình chiếu, truyền dữ liệu và lớp học|
|Grap|grap/models|Mô hình, license, manifest, LOD và .meta được giao. Chốt thư mục với Gemini trước nhập|
|Gemini|gemini/mr01|UI_MR01, binding, tổng hợp tính năng, bài học và UX. Tách nguồn G13 cũ qua PR chọn lọc|
|ChatGPT kiểm định|qa/acceptance|QA, TESTS, tái lập và sửa lỗi theo Issue. Người sửa không tự nghiệm thu|

Dùng git fetch origin, kiểm tra git status -sb, git stash list và git worktree list trước phiên. Chỉ fast-forward khi sạch. Sau khi nhận việc, tạo commit nhỏ, git diff --cached --check, chạy offline theo README.md của bộ điều phối, đẩy nhánh bằng git push -u origin HEAD và gh pr create --base develop. Khi nhánh cũ có lịch sử riêng, so git cherry, merge-base và diff, không ghi đè.
Mọi PR chạm Assets/Editor, Core, scene, ProjectSettings, Packages, plugin, assembly, giao thức, .github hoặc binding chung cần Plus và người kiểm định độc lập review. Đổi chủ sở hữu phải ghi trên Issue. Chỉ PR phát hành từ develop vào main. Yêu cầu kiểm tra xanh đúng SHA, bằng chứng Unity, thiết bị liên quan, review diff và QA độc lập. Không hợp nhất khi BLOCKED, thiếu log hoặc thiếu người duyệt. Quy tắc này hiện thực thi bằng review thủ công. GitHub từ chối ruleset cho gói private hiện tại. Khi có hỗ trợ, bật required PR, review, contracts, cấm xóa và force push trên main/develop. CODEOWNERS đề xuất ở PR #8 trỏ chủ kho. Cần reviewer có tài khoản riêng để phê duyệt độc lập.
