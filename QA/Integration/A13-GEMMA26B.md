# A13 · Gemma 26B và AURA Wi-Fi

Relay trên Dell dùng Gemma 4 26B làm model chính cho phiên University 18+. Sau khi Google hết hạn mức, quá tải hoặc không trả được nội dung trọn vẹn, relay chuyển sang Ollama `qwen3:4b`. Nếu Ollama không sẵn sàng, relay dùng thẻ lưu sẵn. Điện thoại có mục **Xem lời giải** lấy nội dung ngay trong APK.

## Bản thử trên Dell

- Bản Development ARM64 `STEM-AURA-Gemma26B-WiFi-0.13.2-Development.apk` có package `vn.langkinhstem.mr01.i10.auralan`, versionCode 23. Bản này cài song song với I13.2.
- Mã nguồn khi build `826e7d374da66ff2087f74fe62b386d0f9bb043e`. APK đã qua kiểm tra chữ ký v2, CRC, alignment và mã gói. SHA-256 `d9d1c78012a94c4cafd5c2254c8b00a2cb142a5bed6151095b17fa7c9e5b1282`.
- APK ghim chứng chỉ riêng cho relay AURA tại cổng 8788 trên Wi-Fi Dell. Chứng chỉ thử có hiệu lực đến ngày 23/01/2027 theo giờ Dell. Nguồn khóa API ở phiên relay. Chỉ dấu vân tay chứng chỉ và metadata công khai vào bản build thử.
- Mở relay từ `Mo-AURA-Gemma26B.cmd` cạnh báo cáo. Nhập khóa trong ô ẩn trên Dell. Khóa được nạp theo phiên. Tắt relay qua Ctrl+C. Hướng dẫn sản phẩm nằm trong `Tools/Gemini/A13-HANDOFF.md`.

## Kiểm thử thực tế

| Môi trường | Kết quả | Bằng chứng |
| --- | --- | --- |
| Python trên Dell | 19/20 ca đạt, 1 ca prototype bỏ qua do thiếu IANA tzdata. Bộ đếm thật dùng cửa sổ trượt và đã kiểm qua. | `A13-Gemma-Relay-Tests.txt` |
| Launcher trên Dell | Đi qua lối khởi động bình thường, nạp cấu hình Gemma, Ollama, HTTPS, mã phiên và khôi phục môi trường tiến trình cha. Khóa và lệnh Python trong ca này là mock. | `A13-Gemma26B-Launcher-Test.txt` |
| HTTPS qua địa chỉ Wi-Fi của Dell | Mã phiên sai trả 403, chủ đề ngoài danh sách trả 400. Các ca 429 và 503 mô phỏng gọi Ollama thật, trả HTTP 200. Khi mô hình cục bộ bị vô hiệu hóa, relay trả đúng nội dung thẻ. | `A13-Gemma26B-LAN-Desktop.txt` |
| Nhà cung cấp thật qua relay | Lượt nghiệm thu hiện tại Google trả 503. AURA chuyển Ollama và trả HTTP 200 sau 10,75 giây. Ca gọi API Gemma 26B trực tiếp trước đó trả 200 với câu trả lời đúng bài Tim. | `A13-Gemma26B-HTTPS-Acceptance.txt`, `A13-Gemma26B-Live-Smoke.txt` |
| Unity Play Mode ngoại tuyến | 20/20 callback đạt, bao gồm mở thẻ AURA, bấm **Xem lời giải**, thấy lời giải Tim khi chưa ghép Dell và trở lại bài học. | `A13-Gemma26B-Offline-PlayMode.log` |
| HONOR qua Wi-Fi | Chờ chủ dự án sẵn sàng kiểm thử theo yêu cầu mới nhất. | APK và relay đã chuẩn bị trên Dell. |

Chỉ gửi câu hỏi từ danh mục 16 thẻ. API 0.2, ID Unity và quyền quyết định của Core tiếp tục dùng như bản I13.2.
