# Lăng Kính STEM 2.0 · P09 Cast

**Dùng thử trên laptop Windows x64** — Giải nén toàn bộ ZIP vào một thư mục cục bộ. Nhấp đúp **Mo-Trinh-Chieu.bat**. Giữ cửa sổ dòng lệnh mở. Edge hoặc Chrome mặc định sẽ mở bảng điều khiển. Bản chạy đã nhúng website và trình tạo QR. Không cần cài Go, Node, Unity, plugin trình duyệt hay dịch vụ đám mây để chạy thử.

Trang đầu tự phát thẻ thử **SIMULATED** có số khung, đồng hồ UTC, chuyển động, mười nhãn và “Tâm thất trái – H₂”. Thẻ thử là mẫu kiểm tra chữ, màu và chuyển động. Không dùng sơ đồ này làm học liệu, ánh xạ ID bài hoặc bằng chứng về ảnh từ kính.

1. Bấm **Mời xem**. Ở chế độ mặc định chỉ máy này truy cập được. Dán liên kết mời vào cửa sổ riêng hoặc mở địa chỉ ghi trong hộp thoại và nhập đủ 8 chữ số. Không chia sẻ cửa sổ dòng lệnh, URL điều khiển hoặc mã ghép kính.
2. Bấm **Thông số** để đổi nguồn thử giữa 720p, 1080p và 1440p, xem kích thước giải mã và lưu CSV. Kết nối máy chiếu làm màn hình phụ, kéo cửa sổ xem sang đó và chọn **Toàn màn hình**. Bấm Esc để thoát. Tránh để lộ mã ghép kính trên máy chiếu.
3. Muốn thử điện thoại hoặc HONOR qua Wi-Fi, đọc [LAN.md](LAN.md) và chạy **Cau-Hinh-WiFi.bat** một lần trên mạng riêng có chứng chỉ được thiết bị tin cậy. Những lần sau dùng **Mo-Trinh-Chieu.bat**. Không cần cáp khi vận hành.
4. Chọn **Đổi nguồn → Ghép kính Unity W08** để nhận hình thật sau khi Plus tích hợp [adapter](docs/UNITY.md). Mỗi lần đổi nguồn sẽ thu hồi toàn bộ quyền xem cũ. Khi WebRTC không tương thích, chọn **JPEG dự phòng** rồi mở phiên mới. Cả nguồn và người xem phải ghép lại.
5. **Tạm dừng** chỉ dừng xem tại máy đó. **Kết thúc → Kết thúc cho tất cả** dừng phiên trên relay. Sau đó nhấn Ctrl+C tại cửa sổ relay. Nếu mất điều khiển trên trình duyệt hãy dừng relay ở cửa sổ này. Tải lại trang sẽ mất quyền điều khiển tạm thời, hãy chạy lại launcher.

## Bản đồ gói

| Đường dẫn | Nội dung |
|---|---|
| windows/ | Bản chạy Go PE x64 chưa ký và cấu hình cổng, giới hạn người xem |
| relay/ và viewer/ | Mã máy chủ, WebRTC, TLS, QR, trang điều khiển, xem và nguồn thử |
| Unity/Stem.Cast/ | Bộ nối W08 độc lập, đo hiệu năng, giới hạn tải, hai đường truyền |
| docs/UNITY.md và docs/PlusCallback.cs.txt | Hợp đồng giao khung, mã ví dụ, quy trình ghép và tháo |
| docs/QA.md và docs/BUILD.md | Quy trình kiểm thử trên HONOR, xây dựng lại, phụ thuộc, giấy phép |
| docs/RELAY.md | Sơ đồ giao thức, thời hạn, phạm vi bảo vệ và kiểm kê R7 |
| windows/Doc-So-Lieu.ps1 | Đọc CSV trình duyệt và CastMeter trên PowerShell |
| RESULTS.csv và evidence/ | Trạng thái theo phép thử, ảnh và số liệu thô |
| NEXT.md | Kết luận, các giới hạn và công việc tiếp theo |
| SHA256SUMS và THIRD-PARTY.txt | Kiểm tra toàn vẹn và thông báo bản quyền |

**Phạm vi kiểm chứng** — Relay và trình duyệt chạy thật trên Linux, nguồn hình tổng hợp. Bản Windows đã biên dịch chéo. Chưa có Unity W08, APK, HONOR, Windows hoặc máy chiếu thật trong môi trường này. Xem [NEXT.md](NEXT.md) trước khi quyết định nghiệm thu.
