# A13 · Điều phối AURA trên Dell

## Điểm nối

A13 giữ điểm nối HTTPS `POST /ask` và 16 chủ đề hiện có, xác thực phiên như I13. Cửa sổ bài học vẫn có lời giải lưu trong APK. Khi chọn **Hỏi thêm**, relay lấy câu hỏi đã ánh xạ, thử Ollama cục bộ trong thời hạn và trả về thẻ ngoại tuyến nếu Ollama bận, thiếu model hoặc trả kết quả không trọn vẹn. Điện thoại có thể vào bài và dùng lời giải lúc Dell tắt.

Lệnh vẫn qua Core theo API 0.2, ID Unity 0–15 và cơ chế xác nhận, TTL, ACK trước đó. Adapter trả văn bản với `execute=false`. Kiểm thử có bốn tuyến model mock, hạn mức SQLite và một bucket dùng chung cho các alias. Kho hạn mức chỉ ghi bucket, thời điểm, ngày và lượng token ước tính. Thiếu dữ liệu múi giờ Pacific thì bộ đếm từ chối giữ lượt cloud.

| Nguồn | Kết quả | Giới hạn |
| --- | --- | --- |
| Thẻ ngoại tuyến | 16 chủ đề khớp giữa hai bộ thẻ đã có. | Điện thoại còn chờ kiểm trên HONOR. |
| Ollama `qwen3:4b` | PASS trên Dell, model cài sẵn trả câu tiếng Việt về tâm thất trái qua loopback. Lượt nghiệm thu đạt trong 12,83 giây. | Đã thử fallback về thẻ khi hết thời gian hoặc đầu ra bị cắt. Chưa đo trong khi chiếu và chạy XR. |
| Gemma 26B/31B, Flash-Lite và Helium | MOCK, các lựa chọn theo nghiệp vụ, quota, cooldown và lỗi nhà cung cấp. | Chưa xác minh model ID hoặc hạn mức bằng API thật. |
| Gemini API thật | Chờ kiểm thử trên Dell. | R13 dành cho sinh viên đại học. Thử Gemini trong phạm vi University từ 18 tuổi. Cần khóa thay thế nhập cục bộ và xác minh hạn mức nhà cung cấp. |
| Giọng nói, embeddings, Decision, Live và thị giác | NOT TESTED trong module tích hợp. | Lượt này tích hợp giải thích văn bản. |

## Dùng trong mạng nội bộ đã chuẩn bị TLS

Chạy từ thư mục dự án. Sử dụng IP lớp và thư mục chứng chỉ HTTPS hợp lệ đã được provision cho bản APK.

```powershell
.\Tools\Gemini\Start-I10-Gemini.ps1 -CertificateDirectory $CertDir -ListenIp $DellIp
```

Ở trang **AURA qua Wi-Fi**, nhập mã phiên tạm của relay và mở **Hỏi thêm** trong bài Tim. Mục **Xem lời giải** dùng thẻ lưu trong máy. Thêm `-CardsOnly` khi muốn máy chủ chỉ trả nội dung thẻ. Dừng relay bằng Ctrl+C để kết thúc phiên. Khóa của máy chủ TLS nằm ngoài cây mã nguồn. Thiết lập này dùng dịch vụ Ollama cục bộ trên `127.0.0.1:11434`.

## Xác minh và quay lui

- 12/13 ca adapter đạt, một ca dùng dữ liệu múi giờ IANA thật bị bỏ qua vì Python 3.9 trên Dell thiếu nguồn dữ liệu đó. Bộ mẫu bàn giao có 18 ca đạt và 2 lỗi cùng nguyên nhân. Ca kiểm tra từ chối quota khi thiếu dữ liệu vẫn đạt.
- Relay HTTPS loopback đạt bốn mã kiểm tra 403, 400, 200 và 429 bằng adapter mock. Ollama thật được đo riêng trên câu hỏi đã có trong học liệu. Xem `A13-Adapter-Tests.txt`, `A13-HTTPS.txt` và `A13-Ollama-Acceptance.txt`.
- Để quay lui, ngắt phiên Wi-Fi trong AURA và sử dụng thẻ có sẵn. Bản APK I13.2 và bản điều hướng I13.2-NAV đã lưu riêng.
- Tham khảo [Ollama Chat](https://docs.ollama.com/api/chat), [Ollama Structured Outputs](https://docs.ollama.com/capabilities/structured-outputs) và [điều kiện Gemini API](https://aistudio.google.com/docs/terms#age-requirements).
