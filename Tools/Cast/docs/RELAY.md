# Relay P09 và quyết định tích hợp

## Rà soát gói nguồn

Đã giải nén Business01-P09-Cast (1).zip và R7.zip, kiểm tra 16 tệp theo manifest đầu vào. Hai SHA-256 lần lượt là

```
d5c3f2f179e906164fa2a3112dd47bd807b248cd15d8eb3f836f8e6f7f3f7d93
433aebd4bfd637c374759a8e8e4c72d09ae931449d7c6ecdc81b8878bf620982
```

- Đọc 00-SEND, SPEC, CONTRACT, 03-Cast và tham chiếu P01–P06. P01 lấy consent tại host W08. P02 là màn hình lớn, P03 là mời, P04 là điện thoại, P05 là buổi nghiệm thu thực tế, P06 là mất kết nối. Không dùng PNG tham chiếu làm giao diện.
- PlatformLab/Pace, ViewerSlot và UnitySampler gợi cách bỏ nhịp trễ, giữ ảnh mới, lấy nhiệt và đo theo cửa sổ. Đã điều chỉnh cho nhịp 30/15 và các ngưỡng P09. Spectator/Adaptive, StreamSession và OPTIONS là khung thử nghiệm. Có PlatformLab/proposals/SpectatorBroadcast.diff, thiếu mã SpectatorBroadcast.cs thực và bản chạy 0.3.2 để ghép hoặc kết luận tương thích. Tách hệ thống mới để tránh phụ thuộc Unity chính.
- AndroidMedia mô tả bàn giao Intent và dữ liệu có quyền đọc tạm. P09 không mở Intent, không chụp ứng dụng ngoài, không truyền nội dung được bảo vệ. Giữ TLS xác minh, quyền có hạn, một nguồn, thu hồi chủ động. Không dùng mã ghép mẫu hoặc khóa R7.
- shared.json chỉ là fixture ngoại tuyến trong tests. Thử ma trận dùng bên phát giả gọi /pair. Việc đưa hình web vào relay qua API này không biến nó thành kết quả Unity.

## Giao thức riêng

Cùng một relay phục vụ web tĩnh và POST. Chỉ endpoint loopback điều phối được mở phòng. POST cần X-P09 bằng 1 và khi đã có quyền thì gửi X-Cast trong header. Các yêu cầu JSON nhỏ, riêng SDP tối đa 96 KiB, JPEG tối đa 2 MiB. Không điền token thật trong tài liệu, lệnh ghi lại, console thu thập bằng chứng hoặc URL query. Khi nhận QR, token mời nằm sau fragment và được xóa khỏi thanh địa chỉ. Không dùng cookie, không tự lưu phiên và không có kết nối tới API AURA.

| POST | Vai trò | Công dụng |
|---|---|---|
| /new | Điều phối tại laptop | kind sim hoặc unity, mode rtc hoặc jpeg, minutes. Tạo phòng mới, cấp watch và source mô phỏng hoặc mã pair riêng |
| /pair-code | Điều phối | Đổi mã ghép trước khi có nguồn |
| /pair | Kính có mã | Gửi code, nhận token nguồn và mode. Một lần mỗi phòng |
| /invite | Điều phối | QR, liên kết, mã 8 số và thời hạn mời |
| /join | Khách có mã | Đổi code hoặc fragment thành token chỉ xem |
| /status | Thành viên | Heartbeat, live, paired, codec, epoch, seq, count, left. live nghĩa có ảnh mới trong 1,8 giây |
| /rtc | Nguồn hoặc người xem | Offer SDP một m-line video, trả answer SDP. Nguồn sendonly, khách recvonly, không audio, không simulcast |
| /frame | Nguồn JPEG | Byte JPEG 16:9 và X-Seq tăng dần, tối đa 2560×1440 |
| /latest | Người xem JPEG | X-Seq gần nhất. Trả 204 nếu trùng hoặc ảnh cũ quá 300 ms |
| /leave | Người xem | Giải phóng chỗ |
| /stop | Điều phối hoặc nguồn | Thu hồi phòng, xóa ảnh đang giữ và đóng các peer |

Non-trickle ICE, chỉ IPv4 trực tiếp. Control xác minh origin khi có và Host theo socket. Không có CORS. Media dùng DTLS-SRTP theo từng chặng, signaling và JPEG đi HTTPS khi ra LAN. Có giới hạn TTL và số lần nhập sai. Relay là bên được tin cậy, có thể đọc hình. Mã ngắn và QR là thông tin để cấp quyền, không cung cấp xác thực danh tính từng học sinh. Cần bảo mật mạng lớp và thiết bị. Không lưu bài học vào đĩa. Ảnh bằng chứng đi kèm chỉ từ test tự động trên thẻ thử.

Khi truyền lại sau mất mạng, nguồn tạo peer mới, epoch đổi khi relay nhận được track. Khách dùng grant hiện tại thương lượng lại khi còn hạn. Nếu viewer không giải mã được codec đang phát, host có thể mở phòng JPEG mới. Không hạ từ HTTPS sang HTTP LAN. Mỗi phòng chỉ một codec nên một máy lạ không tự chọn codec khác so với cả lớp.
