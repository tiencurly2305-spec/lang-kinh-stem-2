# Wi-Fi lớp học

## Cấu hình lần đầu trên Dell

- Dùng Windows x64 và trình duyệt mặc định Edge hoặc Chrome hiện hành. Kết nối laptop, HONOR và điện thoại vào Wi-Fi riêng của lớp, ưu tiên 5/6 GHz sóng tốt. Kiểm tra IPv4 Wi-Fi bằng `ipconfig`. Đề nghị DHCP giữ nguyên IP của Dell. Không chọn mạng khách, VPN hay card ảo.
- Chạy **Cau-Hinh-WiFi.bat**. Nhập đúng IPv4 riêng của Dell. Chương trình nhận các dải 10/8, 172.16/12, 192.168/16 và chỉ cho chọn IP đang có trên máy. Nó ghi lựa chọn vào `%LOCALAPPDATA%\StemP09\wifi.txt`. Chứng chỉ nằm trong thư mục con theo IP, ví dụ `%LOCALAPPDATA%\StemP09\192.168.1.20\`.
- **Ưu tiên chứng chỉ trường quản lý**. IT có thể đặt trước `lan.crt` dạng PEM chứa server và intermediate cần thiết, `lan.key` riêng tương ứng với ACL hạn chế vào thư mục trên rồi chạy cấu hình. SAN phải chứa IP đã chọn, EKU serverAuth, thời hạn còn hiệu lực. Android, Unity và trình duyệt phải tin chuỗi cấp. Launcher kiểm tra khóa khớp, IP và thời hạn. Thiết bị khách tự kiểm tra chuỗi tin cậy.
- Khi chưa có chứng chỉ, công cụ tạo bộ tạm 7 ngày và in SHA-256 trên dữ liệu DER. Khóa ký CA không được lưu. Chỉ quản trị viên được phép mới nên phân phối **classroom-ca.crt** công khai cho máy thử được quản lý, so fingerprint qua kênh đã xác nhận và gỡ sau buổi thử. Không gửi `lan.key`, không chép thư mục này vào ZIP, không bỏ qua cảnh báo TLS. Windows dùng quyền thừa kế của hồ sơ người dùng, cần kiểm tra ACL trước khi dùng chung máy.
- Cửa hàng chứng chỉ người dùng Android có thể không được UnityWebRequest/ứng dụng Android tin cậy. Plus kiểm tra bản Development riêng với chuỗi được IT quản lý và xác minh trên chính APK. Nếu cần trust anchor riêng, giới hạn theo chính sách của build thử và review riêng. Không cài cơ chế chấp nhận mọi chứng chỉ. Nếu không xác minh được, dừng ghép và dùng nguồn mô phỏng trên laptop. Đổi sang JPEG không sửa lỗi TLS.
- Khởi động **Mo-Trinh-Chieu.bat**. Kiểm tra địa chỉ HTTPS in trên console và địa chỉ trong **Mời xem** trùng IP đã chọn. Điều khiển chỉ mở ở `http://127.0.0.1:8796` bằng quyền riêng trong fragment tạm. Khi trình duyệt mở bằng launcher, trang xóa fragment khỏi thanh địa chỉ. Trang LAN ở `https://<IPv4>:8797` chỉ cho xem hoặc ghép nguồn có mã riêng.
- Windows Defender Firewall vẫn bật. IT chỉ cho phép chương trình `windows\P09-Cast.exe` trên profile Private và subnet lớp. HTTPS dùng TCP 8797, ICE dùng UDP 49000–49100 hoặc cổng ICE TCP động theo tiến trình. Không forward cổng router, không tunnel, không bật UPnP. Không bật trên Wi-Fi công cộng. Relay không giới hạn về một subnet nếu LAN có định tuyến riêng, cần áp ACL mạng.
- Nếu điện thoại không vào được dù đúng IP, kiểm tra thiết bị cùng VLAN, client isolation của AP, giờ hệ thống, SAN, chuỗi tin cậy, cổng xung đột và quy tắc firewall. Khi mở được web nhưng thiếu hình, kiểm tra ICE và codec, rồi thử JPEG trong phiên mới. Không cần Internet, DNS, STUN công cộng hoặc TURN. Không dùng QR chứa 127.0.0.1 để mời điện thoại.

## Vai trò và vòng đời

1. Laptop mở một phòng 45 phút. Kính nhận **mã ghép** một lần trong 120 giây qua người điều phối. Người đeo xem trước phạm vi P01, bật phát có chủ ý. Phát duy nhất góc nhìn đã duyệt. Không gửi mic hoặc dữ liệu AURA.
2. **Mời xem** cấp QR và mã xem 8 số khác mã nguồn, hiệu lực 120 giây. Mời tối đa ba máy xem bổ sung mặc định, mỗi máy có quyền riêng. Quét QR hoặc nhập tay. Mã mới hủy mã mời cũ, người đã vào vẫn được xem. Sau 10 lần sai trên cùng IP trong một phút phải chờ. Số người xem trên giao diện không tính trang điều phối và nguồn.
3. Mất kết nối ngắn cho phép thương lượng lại trong phiên. Trang xem giới hạn số lần thử, hiện hướng dẫn khi hết lượt. Mất heartbeat người xem quá 23 giây thì mất chỗ. Không còn nguồn hoạt động quá 25 giây hoặc mất điều phối quá 30 giây thì relay dừng cả phòng. Khi phiên hết hạn phải xin mã mới. Đóng tab điều phối gửi yêu cầu dừng theo khả năng trình duyệt.
4. Dừng từ kính hoặc laptop thu hồi quyền và kết nối. Nếu kính mất mạng lúc dừng, ảnh mới ngừng ngay tại nguồn, relay sẽ thu hồi khi hết thời hạn chờ. Không thể rút lại hình ảnh đã giao hay cấm người xem quay màn hình. Chỉ cho người tin cậy tham gia.

## Cấu hình, tắt và gỡ

Chỉnh `windows/settings.json` khi relay đang tắt. Cổng trong 1024–65535, extraViewers từ 1 đến 12. Mốc trên ba chỉ là giới hạn cấu hình. Tổng băng thông phát của Dell tăng theo số người xem. Dùng cấu hình mặc định để đo đầu tiên. Một máy xem riêng trên Dell cũng chiếm một chỗ nếu tham gia bằng mã.

Để quay về chế độ laptop, dừng phiên và Ctrl+C rồi chạy **Cau-Hinh-WiFi.bat**, nhập `OFF`. Nếu IP đổi, chọn lại IP và xác minh chứng chỉ mới. Khi chứng chỉ hết hạn, nhờ IT loại bỏ tin cậy cũ, thu hồi hoặc lưu trữ an toàn thư mục theo IP rồi tạo lại. Công cụ không ghi đè khóa đang có. Gỡ hoàn toàn bằng cách dừng relay, gỡ trust tạm trên máy thử và mọi quy tắc ứng dụng đã thêm, xóa thư mục cấu hình riêng sau khi xác minh đúng đường dẫn và xóa thư mục đã giải nén. Không có dịch vụ tự khởi động.

## P13.0 · Mở nhanh và kiểm ghim trên Dell

1. Chọn Wi-Fi lớp đã xác minh, profile Private. Giữ ACL và chính sách PowerShell của trường. Dừng Legacy 8796 và P09 cũ. Ưu tiên chuẩn bị chứng chỉ trường như trên.
2. Chạy **P13-LAN.bat**. Script chọn đúng một IPv4 Preferred của card Wi-Fi vật lý đang Up trên profile Private. Nếu không xác định duy nhất, kiểm tra mạng. Lần đầu, sau DHCP đổi IP hoặc khi di chuyển từ P12, gõ lại IP hiện hành. Nhập OFF để dùng nội bộ. Các lần sau cùng cấu hình chỉ cần nhấp đúp. Nếu chính sách chặn script, nhờ IT ký hoặc phê duyệt. Không bỏ qua chính sách.
3. Trước khi ghép, mở cục bộ %LOCALAPPDATA%\StemP09\<IPv4>\P13-origin.json. So Origin (HTTPS + IP + cổng), SHA-256 DER lá dạng hex, SHA-256 SPKI dạng Base64, SHA-256 DER gốc và hạn UTC với hồ sơ IT. File này giúp đối chiếu tại Dell. Máy khách vẫn phải kiểm TLS. Không đưa vào Git, ảnh chụp hay log công khai. Dùng lệnh bên dưới tại repo Plus. Nếu IP, loại pin hoặc giá trị trong cấu hình build khác, Plus sửa đúng cấu hình Development và build lại khi giá trị được đóng trong APK. Nếu pin là SPKI thì so đúng trường SPKI. Thử sai IP và sai cert phải bị từ chối, đúng địa chỉ và chuỗi tin cậy mới dùng mã mới.

       git grep -l -E '8797|CertificateHandler|ValidateCertificate|Pin(ned)?|I10CastBridge' -- '*.cs' '*.asset' '*.json'

4. Khác pin trên cùng IP, đổi cổng, đổi CA hoặc hết hạn sẽ chặn khởi động. Dừng relay, nhờ IT xác minh ngoài băng. Sao lưu an toàn thư mục IP, thu hồi tin cậy cũ, đặt bộ cert hợp lệ mới vào thư mục sạch. Nếu chỉ đổi cổng, lưu riêng manifest sau khi xác minh rồi xác nhận lại địa chỉ. Kiểm lại mọi máy và build. Không ghi đè khóa. Đóng phòng và dừng relay trước hạn cert.
5. Dùng **Mo-Trinh-Chieu.bat** với wifi.txt OFF nếu chỉ cần thử local. Lối mở thủ công không kiểm profile như P13-LAN. IT tự kiểm tra card, IP và profile trước khi dùng thủ công. Không mở 8796 ra LAN. Để quay lại P12, dừng relay, dùng thư mục bản cũ riêng, xác minh lại IP/cert.
