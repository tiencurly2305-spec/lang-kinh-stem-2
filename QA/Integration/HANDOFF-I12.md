# I12 · Bàn giao tích hợp Unity

- Nhánh `codex/integration`. Xuất phát ở `b19654d`. I10 0.10.2 code 15 tại `5dd5a22` là tổ tiên. Đã xác minh lại APK I10 gốc, SHA trong `I10-existing-0.10.2-proof.txt`. Mốc thử gần nhất trước I12 là I11 0.10.3 code 16.
- Đã đối chiếu 161 tệp theo SHA-256 của gói I12. Dùng Unity 6000.6.8f1 và Android IL2CPP Development ARM64 trên Dell. Giữ API 0.2, ID Unity 0–15, package `vn.langkinhstem.mr01.i10.integrated` và guard `DEVELOPMENT_BUILD`.
- Giữ nguyên `main` tại `d2747c7`. Ba APK được lưu riêng trong `09-Builds/I12-Integration-20261221-223819`. Mỗi build qua 58 kiểm tra Unity, ký v2 và qua kiểm tra CRC, align, ARM64. ARCore khai báo tùy chọn.

| Checkpoint | Phiên bản / code | Source | SHA-256 | APK |
| --- | --- | --- | --- | --- |
| I12.0 | 0.10.3 / 16 | `b19654d` | `d4848329874e0ce963a8ae298d43e71af05e7f13c59af90731bab45c751929f3` | `APK/STEM-I12.0-0.10.3-Development.apk` |
| I12.1 | 0.10.4 / 17 | `289a48b` | `e9f94a0aab64b37d49f0b3a8c1d5d6464f84204b8d8d55e142d90f44a58db48f` | `APK/STEM-I12.1-0.10.4-Development.apk` |
| I12.2 | 0.10.5 / 18 | `d1dc78e` | `1387b1ff82940830c647d759cca5cfefbac88340680641ef8d30fea36ba2c792` | `APK/STEM-I12.2-0.10.5-Development.apk` |

### Phạm vi thay đổi

| Tệp | Kết quả |
| --- | --- |
| `I10HandHost.cs`, `H09Capture.cs`, `HandPipeline.cs`, `Bimanual.cs` | Dùng một đường ảnh AR sẵn có. Ý định gắn phiên, thứ tự và ảnh đã nhận. Tách ID phần giải phẫu khỏi ID mô hình, hai tay vẫn biến đổi cùng mô hình. Chặn trỏ cũ, trục đảo và giữ nhầm. Hồi phục kéo bằng mốc mới và đếm mẫu 0/1/2 tay. Khôi phục input cũ sau khi worker dừng. |
| `BiologyLesson.cs`, `AuraCards.cs` | Giữ FBX Tim gốc và topic 5. Chọn lời giải lưu sẵn theo bốn phần Tim được ánh xạ, dùng thẻ chung khi thiếu ánh xạ. Thẻ lời giải tiếp tục phản hồi khi laptop chậm. Chặn lệnh chuyển mục trái ngữ cảnh và khi thẻ đang mở. |
| `I10CastHost.cs`, `I10MrLan.cs` | Preview và phát qua P09 chỉ dựng lớp hình học bài Tim với nền màu riêng. Dừng khi đổi bài, đổi mô hình hoặc tạm dừng. Đường JPEG 1280×720, tối đa 15 khung/giây theo cấu hình, chờ đo thực tế. |
| `StemCheck.cs`, `StemTrialBuild.cs` | Kiểm tra render đối chứng và phần tâm thất trái trong Unity. Tách version code cho mỗi mốc. |

### Kết quả thực tế

| Mức | Kết quả | Bằng chứng |
| --- | --- | --- |
| Windows / Unity EditMode | 17/17 PASS, 0 FAIL và 0 bỏ qua (HandTrackingTests, PassthroughTests). Bộ lọc pose/IMU: 35/35 PASS, 0 FAIL (GyroDriftEstimatorTests, PositionFilterTests, RotationMathTests, SensorFusionEkfTests, YawAlignerTests). | `I12.2-EditMode.xml`, `I12.2-Pose-EditMode.xml` |
| Replay / mô phỏng | 33/33 ca rà soát H09 và 28/28 thao tác. Có ca mất dấu, trục đổi hướng khi còn chụm và ghép đúng mô hình từ hai bộ phận khác nhau. | `H09-I12-Replay.txt` |
| Unity Editor / khung dựng mô phỏng | Đối chứng hiện khối đỏ đại diện nền camera. Camera phát loại khối đỏ, giữ khối bài học. Xác nhận đúng một mesh `VH_M_heart_left_ventricle` trong FBX. | `I12.2-Unity-Cast-Preview.log`, `I12.2-Lesson-Only-Probe.png` |
| Windows / kiểm kê Tim | Hai FBX trong snapshot I12.2 khớp SHA và GUID của manifest G12.0. Giữ ghi công trong NOTICE. Dữ liệu G12.0 còn draft trên nhánh Gemini. | `I12-G12-Heart-Intake.txt` |
| Relay P09 thật / JPEG mô phỏng | Ba client giải mã 21 JPEG qua 7 mốc khung và 6 lần gián đoạn. Khung cũ bị bỏ qua. Viewer thứ tư bị từ chối và phiên thu hồi khi nguồn rời. | `P09-I12-Recovery.txt` |
| AURA / mô phỏng | 16 chủ đề, ACK và từ chối lệnh không hợp lệ. Adapter tùy chọn qua 10 trường hợp giả lập. | `I12-AURA-Delivery-Test.txt`, `I12-AURA-Adapter-Mock.txt` |

### Chờ nghiệm thu

- ADB không thấy thiết bị HONOR trong lượt I12. Chưa kiểm runtime Android, nền camera, 6DoF/3DoF, nhiệt, thao tác thật và hướng dẫn hoàn thành bài bằng cử chỉ. `LessonGate` chưa nối vào trang thực hành. Cảm ứng và C120 vẫn có trong mã.
- Trình chiếu Wi-Fi đầu-cuối bị chặn vì cấu hình danh tính TLS của I10 không khớp IP đang dùng trên Dell. I12.2 giữ kiểm tra TLS và cần cấu hình đúng mạng lớp trước lượt build nghiệm thu được provision. JPEG loopback và Unity probe chưa xác nhận WebRTC, 1080p30, trình duyệt hoặc quyền camera trên Android.
- AURA có câu trả lời theo thẻ lưu sẵn. Giọng nói tiếng Việt ngoại tuyến và lệnh hội thoại tự do chưa triển khai trong I12. Luồng lệnh thử từ laptop hiện có trên loopback còn cần bước xác nhận riêng trước khi dùng để điều khiển thật. Hóa MR và dữ liệu Gemini draft giữ ở nhánh riêng.
- I12.0 và I12.1 dùng đường trình chiếu cũ. I12.2 là checkpoint có lớp hình học riêng cho Cast. Lưu cả ba APK và bộ nguồn đối chứng. Các bản dùng cùng package thử I10, Android có thể chặn hạ version code.

### Đối chiếu yêu cầu

`NGHIEM-THU-I12.csv` lưu kết quả từng ca theo định dạng trong gói. Không stage tệp nhị phân, log, định danh LAN hoặc khóa.
