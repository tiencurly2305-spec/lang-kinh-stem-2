# AURA V25.3 · Bàn giao cho Grap và QA

Nền Grap `289ec199b7a987ae15061f078e18200657614f52`, nhánh đích `grap/v25.3-integrated`. Khởi phát từ lỗi AURA im lặng trên HONOR Magic6 Pro ROM nội địa.

- Core/Head persistent có một AudioListener cho cả hai mắt. TTS sử dụng đầu ra media Android đang chọn. Android release bật `AURA_OFFLINE_SPEECH`; 208 cặp học liệu nháp vẫn theo điều kiện duyệt hiện có. Giữ nguyên 448 Ogg, API 0.2 và ID 0–15.
- TTS phân biệt queued, bắt đầu, hoàn tất, lỗi, hết hạn; giới hạn khởi tạo 10 giây, chờ bắt đầu 4 giây, đợi hoàn tất 35 giây. Hủy câu cũ khi đóng bảng, tạm dừng hoặc đổi phòng, ngữ cảnh bài hay phiên ghép. Thiếu giọng Việt ngoại tuyến thì dùng clip đúng nội dung đã đóng gói hoặc bản tóm tắt của bài đang mở.
- Mic chỉ nghe khi có quyền và thao tác trực tiếp hoặc đồng ý nghe rảnh tay. Không ghi âm, không gửi transcript lên LAN, không chuyển ASR sang đám mây. Nghe rảnh tay dừng khi phát tiếng, tự lùi khi dịch vụ lỗi hoặc máy nóng. Khi dịch vụ báo thiếu tiếng Việt, lần thử tiếp theo cần thao tác Nói hoặc bật lại rảnh tay.
- Câu hỏi còn dùng được khi tay đang giữ vật. Biến đổi mô hình cần phiên 6DoF, đúng neo đang theo dõi và quyền thực thi H09. Đổi mục tiêu, mất neo hoặc tay giành quyền sẽ bỏ xác nhận cũ. Trên nền `289ec19`, mô hình chưa được Grap neo sẽ báo thiếu neo; điều hướng, thẻ và phát giải thích vẫn dùng được.
- Có ba nguồn khác nhau. Lệnh cục bộ dùng typed action và xác nhận. Học liệu cục bộ tra thẻ và clip. Hỏi thêm từ nguồn đã ghép có thể đọc lời giải thích Gemma/Ollama qua TTS cục bộ khi giọng Việt khả dụng. Mô hình không tham gia thực thi lệnh.

## Bảng kiểm từng chặng

| Chặng | Bằng chứng hiện tại | HONOR Magic6 Pro |
|---|---|---|
| 1. Âm thử Unity | Cấu hình tĩnh có đúng một AudioListener. Host stub qua đường AudioSource 2D và nhận tắt tiếng. | NOT RUN |
| 2. Clip ngoại tuyến | 448/448 khớp chuỗi nguồn, Unity importer và giải mã hoàn toàn thành PCM có tín hiệu. Host stub chọn đúng đường tài nguyên. | NOT RUN |
| 3. TTS câu tiếng Việt mới | Java biên dịch bằng Android API jar. Harness qua khởi tạo 3,2 giây, queued, start/done, timeout, lỗi và thiếu giọng. Profile release qua stub JNI. | NOT RUN |
| 4. ASR tiếng Việt | Harness qua quyền mic, vi không khả dụng, busy, hết hạn, kết quả quá hạn. Nhận dạng âm thanh chưa chạy. | NOT RUN |
| 5. Lệnh thực thi | Host qua cổng H09 với neo mô phỏng, bắt mất neo và phiên cũ, giữ lease của tay. | NOT RUN |
| 6. Phản hồi giọng nói | Harness kiểm vòng đời phát, loại giọng cần mạng, không báo nói chỉ vì đã xếp hàng. | NOT RUN |

## Kiểm tra trên cùng SHA tích hợp

1. Ghi SHA, phiên bản Unity, ROM, âm lượng media và đầu ra hiện tại (loa máy, tai nghe hoặc Bluetooth). Mở **Hệ thống → Mic & Loa**. Chạy **Thử loa**, **Thử clip** (bài trái tim) và **Thử TTS** (câu mới). Với mỗi nút ghi dòng trạng thái và có nghe rõ thật hay không. Ngắt mạng rồi lặp. Lặp với âm lượng media bằng 0 và nút tắt loa trong ứng dụng. Giữ USB rút khi thử đầu ra bình thường. Không lấy tín hiệu `onStart`, `onDone` hoặc PCM giải mã thay cho âm thanh nghe được.
2. Kiểm thử TTS lúc cold start và khi thiếu gói giọng Việt offline. Nếu cần cài gói vi-VN qua cài đặt hệ thống, ghi tên dịch vụ và lặp lại khi ở chế độ máy bay. Nếu không có ASR cục bộ tiếng Việt, kiểm thông báo ở chế độ bấm mic, kiểm nhập chữ và phát clip ngoại tuyến.
3. Xác nhận mic tắt trước khi đồng ý. Bật nghe rảnh tay và cấp quyền rồi gọi “AURA”, chờ chỉ báo nghe, hỏi bài, tiếp tục hỏi và nói lệnh. Xác nhận một lần. Trong khi nói hoặc phát câu trả lời, đổi bài/phòng, tạm dừng, tắt mic, đổi Wi-Fi/phiên ghép. Thử nút Nói để ngắt phát. Quan sát mic không tự nhận câu của AURA.
4. Tay đang cầm vật vẫn hỏi được. Thử lấy mô hình, mở công cụ và chuyển phòng. Với vật đã neo, thử phóng to, thu nhỏ, xoay và đặt lại. Mất tracking/neo rồi phục hồi trước khi xác nhận phải hủy lệnh cũ. Giữ một vật bằng tay và xác nhận lệnh tác động lên nó để kiểm không giành quyền. Quay lại phòng cũ và gửi lệnh mới để kiểm khôi phục.
5. Chạy 30 phút tắt AURA rồi 30 phút bật rảnh tay trên cùng SHA, cùng mức pin/nhiệt ban đầu, cảnh, độ sáng và Wi-Fi. Bật đồng thời camera chính, stereo, hai tay, vật lý và CAST. Đo p95 frame time, FPS, mất tracking, lỗi/ANR, pin, nhiệt, CPU, RAM, ASR/TTS latency và CAST đứt hình. Dùng Unity Profiler/FrameTiming của Grap cho render, log CAST riêng cho video và lệnh dưới cho số đo Android. Kiểm khi thermal tăng AURA nhường tải trước; thử lại sau khi nguội.
6. Đưa trạng thái và số liệu thô dạng số cho QA. Chỉ lấy tag `STEM-AURA` có mã sự kiện và số đo. Không gửi bản ghi mic, transcript, ảnh camera, địa chỉ ghép hay khóa.

```bash
python3 Tools/Gemini/tests/measure_honor.py --package vn.langkinhstem.mr01.i10.integrated --phase off --minutes 30 --out honor-off.csv
python3 Tools/Gemini/tests/measure_honor.py --package vn.langkinhstem.mr01.i10.integrated --phase handsfree --minutes 30 --out honor-handsfree.csv
```

Unity 6000.6.8f1, ghi âm/phát vật lý, bản desktop Windows với CAST và provider thật chờ môi trường tương ứng. Graph nhập liệu tại G26, luồng giữ vật H09 và tích hợp Head/camera phải được Grap xác minh trên SHA hợp nhất.
