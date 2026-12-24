# A13 · Điều phối AURA trên Dell

## Điểm nối

AURA giữ HTTPS `POST /ask`, xác thực phiên và danh sách 16 chủ đề. Ở nhóm University từ 18 tuổi, relay trên Dell ưu tiên `gemma-4-26b-a4b-it` cho **Hỏi thêm**. Relay chỉ gửi câu hỏi theo thẻ đã có. Khi Google trả 429, 503, quá thời gian hoặc trả thiếu, relay dùng Ollama `qwen3:4b`. Nếu Dell không sẵn sàng, **Xem lời giải** mở thẻ nằm trong APK.

Mỗi câu hỏi có tối đa một lượt gọi cloud. Relay ghi bộ đếm SQLite cục bộ và tạm ngừng gọi sau 429 hoặc 503, có dùng thời gian chờ do Google cung cấp. Mặc định Dell tự giới hạn 4 lượt/phút, 6.000 token ước tính/phút và 60 lượt trong cửa sổ trượt 25 giờ. Đây là cấu hình nội bộ, hạn mức Google có thể khác. Relay chuyển sang Ollama khi chạm giới hạn nội bộ. Danh mục bốn tuyến model hiện vẫn dành cho kiểm thử mock. Lệnh điều khiển giữ API 0.2, ID Unity 0–15 và quyết định thực thi tại Core.

## Chạy trên Dell

Dùng chứng chỉ và APK Development cùng cấu hình máy chủ. Bản thử Wi-Fi mang tên **Lăng Kính STEM AURA Wi-Fi** và package `vn.langkinhstem.mr01.i10.auralan`, cài song song với bản I13.2. Chứng chỉ chỉ dùng cho cổng AURA 8788. Khi IP Wi-Fi thay đổi hoặc chứng chỉ hết hạn, cần phát hành lại cấu hình pin thử cho IP mới.

```powershell
.\Tools\Gemini\Start-I10-Gemini.ps1 -CertificateDirectory $CertDir -ListenIp $DellIp -University18Plus -TraceSources
```

Launcher nhận khóa qua biến môi trường của tiến trình hoặc ô nhập ẩn. Giữ cửa sổ relay cho phiên thử. Mở **Ứng dụng → AURA → AURA qua Wi-Fi**, nhập mã phiên hiện tại và chọn **Cho phép hỏi AURA**. Sau đó vào bài Tim → **AURA → Hỏi thêm**. Tùy chọn `-OllamaOnly` chạy mô hình cục bộ, còn `-CardsOnly` chỉ trả thẻ. Dừng relay bằng Ctrl+C. Mục **Xem lời giải** luôn có trên thẻ của bài.

## Xác minh và quay lui

- 12/13 ca adapter đạt, một ca dùng dữ liệu múi giờ IANA thật bị bỏ qua vì Python 3.9 trên Dell thiếu nguồn dữ liệu đó. Bộ mẫu bàn giao có 18 ca đạt và 2 lỗi cùng nguyên nhân. Ca kiểm tra từ chối quota khi thiếu dữ liệu vẫn đạt.
- Relay HTTPS loopback đạt bốn mã kiểm tra 403, 400, 200 và 429 bằng adapter mock. Ollama thật được đo riêng trên câu hỏi đã có trong học liệu. Xem `A13-Adapter-Tests.txt`, `A13-HTTPS.txt` và `A13-Ollama-Acceptance.txt`.
- Để quay lui, ngắt phiên Wi-Fi trong AURA và sử dụng thẻ có sẵn. Bản APK I13.2 và bản điều hướng I13.2-NAV đã lưu riêng.
- Tham khảo [Ollama Chat](https://docs.ollama.com/api/chat), [Ollama Structured Outputs](https://docs.ollama.com/capabilities/structured-outputs) và [điều kiện Gemini API](https://aistudio.google.com/docs/terms#age-requirements).
