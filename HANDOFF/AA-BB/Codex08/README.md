# Codex 08 → Dot 08 · BB-R1 · #4 / #49

AA là nguồn đối chiếu. Không đưa code BB, ảnh gốc, dữ liệu thiết bị, log người học hay đường dẫn riêng lên AA. Nhánh tài liệu chỉ gồm bản này, MR01.csv và receipt.json.

- AA CAST dd26bad654e9ae988bb01b3acac341853f1fa3a7 · Tools/Cast/relay/main.go, unified.go, jpeg_delivery.go và viewer/app.js. Không nhập runtime. QA cũ cảnh báo JPEG có header hợp lệ nhưng entropy lỗi và online khi status đang bận. Chưa sửa AA. BB mới chỉ nhận lệnh vẽ, chưa có decoder mạng để kiểm hai ca đó.
- MR-01 84f4996c3721c473ed83000360be639db9b489a0 · DESIGN-SYSTEM/MR01/v2/manifest.json. 63/63 đối chiếu đường dẫn, git blob và byte. SHA256 của 60 ảnh lấy từ manifest, 3 ảnh H03/P01/L09 tải lại để kiểm hash và bố cục. Không phân phối ảnh. CSV là ánh xạ yêu cầu, không phải 62 màn đã làm. U04 khóa, palm qua L09. K01 và S09 giữ tên lịch sử, không mở tiếng Anh/quiz chung. MAIN cần chốt thay thế vì #49 đổi phạm vi. S05/C05 cần 10 đối chiếu kính lúp.
- BB gốc dbcf4170e4ed223011f1caf57297dbed332b7115. Bản giao riêng 867600bb3a61a354995e05fbb62eb6f8fa834f17, Prototypes/08, không chạm trunk hay Assets. Dot 08 nhận bundle hoặc patch độc lập qua chủ dự án, review trước ghép.

## Luồng P01–P06

| ID | Hành vi đề xuất | Bằng chứng / phần còn lại |
|---|---|---|
|P01|Từ sảnh chọn bài hoặc từ phòng chọn trình chiếu. Xem trước mono công khai, hai phía duyệt đúng đích trong 60 giây, không nhập mã trên kính.|Fixture 2 vai, hủy khi đóng bảng. Cần discovery và TLS thật.|
|P02|Laptop 16:9 nhận một luồng đã duyệt, chỉ phân phối bài, giữ tỉ lệ. Dừng ở laptop hoặc kính hủy mọi quyền.|Canvas 1920×1080 cục bộ, không có bộ chuyển tiếp BB.|
|P03|Laptop tạo QR chỉ xem tối đa 3 khách, hạn 120 giây, thu hồi từng máy, mã cũ hết hiệu lực.|Kiểm policy C# bằng mã thế hệ, không dùng mã thế hệ làm token. Chưa tạo QR thật.|
|P04|Máy xem dọc 9:16 đặt hình 16:9 kiểu contain phía trên điều khiển, không kéo méo, không cung cấp lệnh nguồn.|Đặc tả, chưa có trình xem riêng.|
|P05|Kiểm bên ngoài kính với giáo viên, xác minh không lộ hình camera, phụ đề, âm thanh, UI riêng.|NOT RUN thiết bị.|
|P06|Ngắt mạng xóa hình và lời mời, chờ 4 giây trong đúng scope. Hết hạn buộc xin lại. Đổi bài gọi Reset.|PASS fixture thời gian, chưa thử mạng.|

## Kiểm chéo

10 → 08 đối chiếu MATRIX-28.csv tại PR45, 15 PalmMenu phải dùng tay không giữ vật. Từ chối frame cũ, tay mở không tự chọn thoát, tay kia hoặc touch chọn. Cần 10 xác minh ray, frame age và quyền đích. 01 → 08 đối chiếu PR47 AuraSpeech.java chỉ có final, chấp nhận final độc lập. Khóa phụ đề sau final, không thực thi văn bản. Chờ MAIN gắn session/revision, requestId và ACK API 0.2. Không nhận diện camera, không gọi mic. Không xem cặp fixture là tương thích runtime.

## Bằng chứng

45/45 kiểm tra C# .NET, Chromium Linux không truy cập mạng, hai palm và 20 vòng reset, đọc lại 6 GLB. Đo 90 khung mỗi bài, JPEG 0.8, từ vẽ qua mã hóa đến giải mã trên canvas thử. Toán 1080p 15,45 FPS p95 87 ms. Địa 1080p 12,08 FPS p95 101,5 ms. Địa 720p 13,43 FPS p95 80,8 ms. FAIL mục tiêu 1080p30 trong thử nghiệm. Không phải độ trễ từ kính tới màn hình. Dùng một slot thay mới và giảm 1080p30 → 720p15 → 720p8 theo tải. Chưa kiểm trình mã hóa phần cứng, hiệu năng XR, Unity, thiết bị, LAN, nhiệt và pin.

Tài sản 08 tạo mới cho nội bộ dự án, không cấp giấy phép phát hành công khai. Natural Earth 1:110m land thuộc public domain, https://www.naturalearthdata.com/about/terms-of-use/ . Không đóng gói nội dung YouTube. Chỉ mở ngoài qua HTTPS sau thao tác người dùng.
