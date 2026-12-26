# Business 01 · Checkpoint nền tảng I11

- Nhánh `business01/platform-qa`, mốc giao `4e2a031`. Cây sạch khi bắt đầu.
- Phạm vi thay đổi chỉ `QA/Platform/p09_loopback_smoke.py` và `QA/Android/`. Giữ mã runtime, scene, API 0.2, ID và guard.
- Đây là phần tôi thực hiện trên worktree Business 01 của Dell. Quyền tài khoản ChatGPT Business 01 chưa được xác nhận.

## Kết quả và điểm nghẽn

| Phép thử | Bằng chứng | Kết quả |
| --- | --- | --- |
| W08 viewer | `Xem-tren-laptop.html` gọi `/video?time=…`; `SpectatorBroadcast.Serve` yêu cầu chính xác `/<mã phiên>` | FAIL STATIC. Trang cũ gọi sai route. Để Plus cân nhắc bỏ đường dẫn cũ khỏi hướng dẫn hoặc nối đúng mã phiên trên nhánh tích hợp. |
| W08 đồng thời | `SpectatorBroadcast.Serve` xử lý một client cho đến khi kết thúc, rồi mới accept client tiếp theo | STATIC. W08 không chứng minh khả năng nhiều người xem. |
| I10 Android 0.10.2 đã lưu | `aapt dump badging`, phân tích APK Development ARM64 mã 15 | PASS STATIC. Có CAMERA, INTERNET và HIGH_SAMPLING_RATE_SENSORS. Chưa đo cách HONOR cấp, từ chối hoặc thu hồi quyền. |
| P09 relay | SHA-256 khớp gói I10, chạy tiến trình Windows thật trên 127.0.0.1 và tải trang viewer | PASS DESKTOP. |
| Nhiều người xem, treo và nối lại | Ba client loopback lấy JPEG tự tạo, client thứ tư nhận 409; khung cũ bị loại; phục hồi khi dữ liệu mới tới; viewer vào lại sau khi có chỗ; nguồn rời làm phòng hết hiệu lực | PASS MÔ PHỎNG nguồn. Bản relay chạy thật trên Dell. |
| Wi-Fi LAN, browser render, mất điểm phát, rút USB, đo độ trễ và nhiệt | Thiếu HONOR và thiết bị xem trong lượt này | NOT TESTED. |

Luồng P09 I10 nhận URL và mã ghép qua relay HTTPS. File danh tính LAN dùng cho APK Dell là tệp cục bộ bị loại khỏi Git. Bản build từ Git cần cấu hình thử riêng đúng IP/SAN và fingerprint trước khi nghiệm thu LAN. Duyệt cả bộ chứng chỉ trong thiết bị xem theo `Tools/Cast/LAN.md`. Giữ HTTPS khi thử P09. Đường xuất W08 cũ chỉ nên đo tách biệt trên mạng thử tin cậy.

Kết quả chỉ chứng minh phần Windows/HTTP trong điều kiện loopback. Các kịch bản thật nằm trong [HONOR-BENCHMARK.md](HONOR-BENCHMARK.md). Không thêm dependency hay giấy phép.
