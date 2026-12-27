# PLUS-MULTI-AGENT-HANDOFF · I13
[Kho riêng tư](https://github.com/tiencurly2305-spec/lang-kinh-stem-2) · [Bảng việc](https://github.com/tiencurly2305-spec/lang-kinh-stem-2/issues) · [PR điều phối](https://github.com/tiencurly2305-spec/lang-kinh-stem-2/pull/8)

## Khởi động từ máy khác
Dùng tài khoản được phép truy cập. Bản ZIP chỉ dành cho đối chiếu. Mã Unity nằm trong GitHub. Khi PR #8 còn mở, lấy bộ điều phối từ plus/coordination. Sau khi được duyệt dùng develop. Từ thư mục trống chạy trong Bash hoặc Git Bash.

    git clone -b plus/coordination https://github.com/tiencurly2305-spec/lang-kinh-stem-2.git stem-control
    cd stem-control
    cat AGENTS.md
    gh issue list

Chọn đúng một dòng theo nhóm. Lệnh kiểm tra worktree, in đường dẫn và lệnh cd. Trong Cloud đã có bảy thư mục tại /workspace/team. Không làm việc trong các thư mục stem-01 v.v. của bộ thử cũ.

    bash TESTS/start.sh 01
    bash TESTS/start.sh 10
    bash TESTS/start.sh 08
    bash TESTS/start.sh grap
    bash TESTS/start.sh gemini
    bash TESTS/start.sh plus
    bash TESTS/start.sh qa

Đọc AGENTS và COLLABORATION của bộ điều phối trước khi vào nhánh chuyên trách vì chúng còn giữ tài liệu cũ cho tới khi tiếp nhận PR #8. Dùng gh issue view theo số trong TASK-BOARD. Cập nhật checkpoint và mở PR vào develop. Sau khi #8 được duyệt, đồng bộ từ origin/develop bằng fast-forward nếu nhánh chưa có thay đổi riêng. Khi đã phân kỳ, dùng nhánh tích hợp riêng và review diff. Không tự gộp.
GitHub không tự khởi động phiên AI. Mỗi phiên phải được cấp quyền vào kho. Dùng Issue, PR và HANDOFF để tiếp nối, không truyền khóa hoặc ZIP giữa nhóm.

## QA tiếp quản
Đọc INTEGRATION-STATUS, KNOWN-ISSUES và QA/Integration. Kiểm tra gh pr list, gh issue list và gh pr checks 8. Chạy python3 TESTS/review.py 8 từ bộ điều phối để phát hiện nhãn chặn, kiểm tra thiếu và review chưa đủ. Lệnh chỉ đọc và trả mã khác 0 khi thiếu điều kiện. GitHub chưa cưỡng chế chặn merge. Rà diff trên đúng SHA, đối chiếu bằng chứng thiết bị và chữ ký người duyệt. Tạo test tái hiện, sửa tối thiểu trên nhánh riêng từ mốc lỗi, yêu cầu người khác nghiệm thu. Nếu vắng Plus, QA điều phối hàng đợi. Giữ main nguyên vẹn khi chưa có review độc lập.
Khôi phục bằng git worktree add --detach ../stem-recovery recovery/pre-coordination/main hoặc thay main bằng nhánh gốc. Dùng git revert qua PR nếu phải hoàn tác. Kiểm tra thay đổi chưa commit riêng trên Dell trước khi đồng bộ.

## Kiểm thử và build
1. Trên clone Linux sạch cài Python 3.11+, Git, .NET SDK 8 và Go 1.27.5. Chạy bash TESTS/offline.sh. Không dùng lệnh go của ứng dụng khác. Kiểm tra go version.
2. Tạo clone dùng một lần tại SHA đã review, có Unity 6000.6.8f1 được cấp phép, Android Build Support, SDK, NDK, JDK và phiên đồ họa. Đặt biến UNITY là đường dẫn executable. Chạy bash TESTS/unity.sh. Script thêm tạm Editor audit, mở prefab và 12 scene, chạy EditMode, MrSmoke.Run trong Play Mode với 20 callback rồi StemTrialBuild.Run. Kiểm log trong Logs/gate.*. Đây là smoke Play Mode, chưa thay thế suite PlayMode tổng quát.
3. Kết quả dự kiến Builds/I10-HONOR.apk là I13.2-r2 code 22, ARM64 IL2CPP Development. Dùng apksigner verify --verbose và aapt dump badging trước cài. Xác minh thiết bị bằng adb devices, không hạ phiên bản hoặc gỡ app đang có. Bản LAN code 23 cần danh tính ghép riêng trên Dell, xem QA/Integration/A13-GEMMA26B.md. Không ghi khóa vào APK. Chỉ lưu bản build ở nơi bàn giao kiểm soát quyền.
4. Chạy PROJECT-SPEC, DESIGN-SYSTEM và QA/Integration/NGHIEM-THU-I13.csv trên HONOR. Ghi kết quả theo SHA, không ghi đè log cũ. Chỉ bật workflow_dispatch trên runner Linux dùng một lần có nhãn unity-ephemeral sau khi đã review đúng commit, thiết lập môi trường unity-reviewed có người duyệt và không chứa thông tin sản xuất. Khi workflow chưa có trên main, chạy thủ công từ clone sạch. Không dùng máy cá nhân làm runner cho mã PR tùy ý.
