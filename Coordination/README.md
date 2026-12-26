# Lăng Kính STEM 2.0 · Bộ điều phối độc lập 1
Dùng trực tiếp từ mọi nhánh chuyên trách. Không cần merge #8, không sửa checkout đang làm việc. Bản này gom tài liệu và công cụ phục vụ review, không thay đổi Unity, relay, APK hay cấu hình ứng dụng. Đọc AGENTS.md và COLLABORATION.md tại đây. WORKFLOW.md quy định hỗ trợ và tiếp nhận. Dùng mã dự án từ kho riêng tư tiencurly2305-spec/lang-kinh-stem-2.

## Khởi động trong Git Bash hoặc Linux
Từ thư mục gốc của clone đang làm việc, đối chiếu SHA tag với thông báo của Plus trên Issue #7 trước khi chạy mã. Không chạy code chưa rà trong môi trường có khóa. Lệnh bên dưới chỉ giải nén thư mục Coordination ra ngoài clone.

    git fetch origin --tags
    git rev-parse coordination/v1^{commit}
    KIT=$(mktemp -d)
    git archive coordination/v1 Coordination | tar -x -C "$KIT"
    C="$KIT/Coordination"
    cat "$C/AGENTS.md"
    python3 -B "$C/stem.py" inventory
    git status -sb

Nếu cần worktree mới, chọn đúng một dòng và chạy ở clone chưa có nhánh tương ứng. Nếu nhánh đã có, xem git worktree list và vào đúng thư mục. Khi thấy thay đổi chưa commit thì bảo toàn trước khi đồng bộ.

    git worktree add --track -b business01/aura ../stem-aura origin/business01/aura
    git worktree add --track -b business10/interaction ../stem-hands origin/business10/interaction
    git worktree add --track -b business08/cast ../stem-cast origin/business08/cast
    git worktree add --track -b gemini/mr01 ../stem-ui origin/gemini/mr01
    git worktree add --track -b grap/models ../stem-models origin/grap/models
    git worktree add --track -b qa/acceptance ../stem-qa origin/qa/acceptance
    git worktree add --track -b codex/integration ../stem-core origin/codex/integration

## Kiểm thử
Dùng Linux, Python 3.11+, Bash, Git, .NET SDK 8 và Go 1.27.5. Pillow cần cho kiểm ảnh và test bộ điều phối. Từ gốc worktree chuyên trách dùng commit đã review. Có thể thay HEAD bằng origin/plus/coordination để kiểm #8. Công cụ chạy mã của SHA trong clone tạm, không đưa thay đổi chưa commit vào kết quả.

    SHA=$(git rev-parse HEAD)
    python3 -B "$C/stem.py" offline --sha "$SHA"

Nếu dừng ở ba thư mục Unity hoặc settings.json thiếu từ ca5cdba, vẫn giữ nguyên lỗi. Lệnh sau chỉ tạo ba thư mục trống và fixture P09 trong bản sao tạm nếu thiếu. Kết quả DIAGNOSTIC không đủ điều kiện merge hay build. Không chép fixture vào dự án. Phiên bản strict kiểm model theo mốc I13, khi đổi asset phải duyệt manifest mới.

    python3 -B "$C/stem.py" offline --sha "$SHA" --diagnostic
    python3 -B "$C/TESTS/test_coordination.py"
    python3 -B "$C/TESTS/test_unity.py"

Để chạy Unity từ PowerShell có thể mở một clone riêng của tag. Dùng hướng dẫn TESTS/UNITY.md từ bên trong Coordination. Xác minh công cụ với TESTS/test_unity.py trước. Không dùng clone chứa khóa.

    git clone -b coordination/v1 https://github.com/tiencurly2305-spec/lang-kinh-stem-2.git C:\STEM\control
    cd C:\STEM\control\Coordination

## Giới hạn
Bộ này chạy độc lập từ tag. PR hạ tầng chỉ cho phép Coordination/ và .github/workflows/coordination.yml, cần review riêng. PR #8 vẫn giữ nguyên đề xuất runtime và kiểm thử của nó. Các tệp trích từ #8 là bản chụp tại 02e49f6. Nếu sau này #8 được duyệt, phải đối chiếu và đồng bộ lại trước khi phát hành tag mới, không sửa tag 1. GitHub chưa khóa nhánh. Không có bước tự merge.
