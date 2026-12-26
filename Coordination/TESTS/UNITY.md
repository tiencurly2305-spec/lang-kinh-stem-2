# Kiểm định Unity cho I13.2-r2

Chạy từ thư mục chứa bộ công cụ điều phối đã rà soát. Nguồn cần thử có thể ở một clone khác, kể cả PR #8 chưa merge. Runner đọc đúng commit đã chỉ định và tạo bản sao tạm riêng. Thay đổi chưa commit sẽ không đi vào phép thử. Không chạy mã PR chưa review trên máy có dữ liệu thật, khóa hoặc phiên lớp học. Dùng tài khoản hệ điều hành riêng, giấy phép Unity hợp lệ và phiên đồ họa có GPU.

## Môi trường

- Windows x64 trên Dell hoặc Linux x64 có DISPLAY hoặc WAYLAND_DISPLAY. Git và Python 3.11 trở lên.
- Unity Hub cài 6000.6.8f1, revision 237b6593792b, Android Build Support với Android SDK & NDK Tools và OpenJDK. Dùng công cụ đi kèm Editor, mở Editor một lần để kiểm giấy phép và tải package cần thiết. Không dùng chế độ nographics.
- Chọn đường dẫn cục bộ ngắn, không đồng bộ đám mây, đủ dung lượng cho Library, IL2CPP, SDK, APK và log. Mỗi lượt dùng thư mục đầu ra mới ngoài kho. Giữ các thông tin ghép phiên và khóa sản xuất ngoài máy chạy.

## Dell với PowerShell

Ví dụ cố định SHA của PR #8 tại lần kiểm tra đầu. Xem và so sánh SHA bằng gh pr view 8 --json headRefOid và git log. Nếu SHA thay đổi phải review lại rồi thay giá trị biến. Đặt biến Repo tới clone dự án đã có trên máy.

    $Repo = 'C:\STEM\source'
    git -C $Repo fetch origin refs/pull/8/head
    $Sha = '02e49f60146d00c62d7332703e1234a431ff2d81'
    $env:UNITY = 'C:\Program Files\Unity\Hub\Editor\6000.6.8f1\Editor\Unity.exe'
    $Out = "C:\QA\$(Get-Date -Format yyyyMMdd-HHmmss)"
    py -3 -B TESTS/unity.py --repo $Repo --sha $Sha --out "$Out-pre" --preflight
    if ($LASTEXITCODE -ne 0) { throw 'Dừng ở bước kiểm tra điều kiện' }
    py -3 -B TESTS/unity.py --repo $Repo --sha $Sha --out $Out
    if ($LASTEXITCODE -ne 0) { throw 'Chưa đạt. Xem evidence.json và log cùng thư mục' }

## Linux

    export UNITY="$HOME/Unity/Hub/Editor/6000.6.8f1/Editor/Unity"
    repo="$HOME/stem-source"
    sha=02e49f60146d00c62d7332703e1234a431ff2d81
    out="$HOME/qa/$(date +%Y%m%d-%H%M%S)"
    git -C "$repo" fetch origin refs/pull/8/head
    python3 -B TESTS/unity.py --repo "$repo" --sha "$sha" --out "$out-pre" --preflight &&
    python3 -B TESTS/unity.py --repo "$repo" --sha "$sha" --out "$out"

## Đọc kết quả

- Preflight kiểm commit, ProjectVersion, script, file Editor và bộ công cụ Android. PREREQUISITES_ONLY chưa kiểm được giấy phép hoặc khả năng mở Unity. Phiên bản nhị phân được kiểm qua log mỗi lần Unity chạy.
- Runner chèn bản UnityAudit.cs từ bộ điều phối vào clone tạm, kiểm prefab và các scene đã bật, chạy EditMode, kiểm XML không rỗng và không bỏ qua ca nào. MrSmoke.Run chạy 20 callback Play Mode của MR-01. Đây là kiểm tra khói, chưa bao quát mọi tương tác. StemTrialBuild.Run kiểm I13 và build APK Development bản thường. Cấu hình LAN code 23 không thuộc quy trình này.
- DESKTOP_VERIFIED yêu cầu mọi bước thành công, kiểm CRC, ARM64 IL2CPP, chữ ký v2, căn chỉnh 4 byte, mã ứng dụng, versionCode 22 và tên phiên bản 0.13.2-r2. Khi đổi phiên bản sản phẩm phải cập nhật tiêu chí qua review. Không tự cài APK, phát hành hoặc phê duyệt PR.
- Giữ evidence.json, XML, log và APK ngoài Git. Đăng lên Issue #7 SHA commit, hash runner và audit, trạng thái, số ca, hash APK và nơi lưu log đã lọc. Kiểm riêng 5 tham chiếu Editor.Tests trong DefaultVolumeProfile.asset. Kết quả thiết bị luôn NOT_RUN cho tới khi có biên bản HONOR độc lập. Không dùng log này để thay xác nhận QA, GitHub check hoặc nghiệm thu thiết bị.
- Lỗi có mã thoát khác 0. Xem stage trong evidence.json nếu đã tạo được thư mục đầu ra. Nếu không có bằng chứng hoàn chỉnh thì giữ chặn. Chạy python3 -B TESTS/test_unity.py để thử rào kiểm bằng dữ liệu giả lập.
