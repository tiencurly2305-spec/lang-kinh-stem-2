# Business 01 · V26.1 · WIP · HOLD APK

Nhánh `business01/v26.1-integration` trên `dot/v26.1-nav-hotspot-candidate` tại bdb253e8bd8161d45600c2f9cedc3d977bfbe5de. Đã có #38–41. Mã tích hợp đến 2bd6534. SHA bàn giao gồm tài liệu có trong SHA.txt và manifest.json của ZIP, cùng nhận xét trên #19. Không nhập lại các patch hướng dẫn của 08 trên cây đã ghép.

| Mốc | Phần đã ghép | Phạm vi kiểm |
| --- | --- | --- |
| 01 caf49ec | StemCameraCatalog, MrCamera, ArFrameReader, ArPoseSource, HeadPoseFusion, FramePose, CoreServices, Passthrough, AnchorPlacer và RoomBoundary | Xem V261-FramePose.md. Phân biệt ứng viên, cấu hình và cảm biến đang phát. Không mở nguồn phụ, không gán sẵn ID. Chỉ dùng 6DoF thật. |
| 10 #42 | 89a8f4a, 79d0278, 623496b, sau đó 7302e22, a237321, d3acbfb và 28000be. Ma trận từ 440724b | H09 dùng ảnh đúng thời điểm, chặn thao tác cũ, học liệu và vật lý. HANDOFF/10/V26.1/MATRIX-28.csv là danh sách kiểm. |
| 01 387885e, 7fd1c0c, 308f448 | AuraSpeech, AuraNative, AuraSpeechPort, AuraConsole, AuraForeground và AuraLocalRequest | Quản lý đồng ý và quyền. Kiểm chủ thể, tay giữ, phiên, phòng, tracking và neo trước và sau khi đóng bảng. K01 dùng chung loa. Tách tên gọi có dấu phẩy, từ chối xác nhận khi chờ. Xem V261-AURA.md và log. |
| 08 #43 | Phần runtime và test đến 9efdad3, gồm 4d844a3, 7929b93, a9d54c0, 4d0c3ee, 140f60f. Không đưa workflow riêng của 08 vào nhánh này | Ghép BIO10, STUDY10 một lần. H09 và AURA hủy delegate theo đúng chủ. 63 ID trong HANDOFF/08/V26.1-63.csv, 62 cho phép, U04 khóa. Bộ đọc PDF cần compile SDK 35 trở lên, giữ kiểm tra phiên bản khi chạy. |
| 01 2bd6534 | I10ClassroomContent và v261-maps.py | Khi tái dùng marker, nguồn bị từ chối từng giữ quyền dùng ảnh cũ. Thu hồi trước khi đổi, tăng revision. Tái hiện ở 9843229, kiểm lại .NET. Không có bằng chứng đã lộ dữ liệu. |

Giữ API 0.2, Unity ID 0–15, DEVELOPMENT_BUILD, SBS và cấu hình quang học. .meta mới cho script, Java và học liệu nằm cạnh nguồn. Danh sách chi tiết trong Delivery/integration/paths.tsv. Không kèm pack giọng thử nghiệm hay mô hình tải riêng. Không thêm dependency Unity.

## Đọc kết quả

* Host Linux x64, .NET 8, Python, Go, Java. Xem Delivery/integration/log trong gói cuối. Roslyn kiểm cú pháp. Các phép thử .NET dùng kiểu thay thế cho Unity. SDK API 35 dùng lớp Android 15 của Robolectric để kiểm nguồn Java. Chưa xác minh Gradle, IL2CPP hay thiết bị.
* Chạy `bash TESTS/offline.sh`, `bash QA/Camera/framepose.sh`, `bash QA/Camera/reader.sh`, `bash QA/Hands/ar_session.sh`, `python3 -B QA/Hands/p0_guards.py`, `bash Tools/Gemini/tests/panel.sh`, `bash Tools/Gemini/tests/voice.sh` và các lệnh trong log. Cần checkout Git để chạy bộ kiểm. reach.py audit dùng bộ QA d9edc23. 28 mã mô phỏng và 63 ID tĩnh chưa xác nhận tác động thật.
* AURA 448/448 giải mã host. Bộ tổng hợp mới 124/150 lệnh đúng, 26 bỏ trống, 0 sai đích. Tên gọi 4/8. Nên thử “Trợ lý ơi” bên cạnh “AURA ơi”. Thử 20 lượt cùng mẫu với câu cố định, p50 284 ms, p95 365 ms từ endpoint đến PCM giả lập. Không phải loa hoặc hội thoại sinh tự do. Gemma, Ollama thật chưa chạy.
* CAST cùng AURA có lần không đạt FPS hoặc khoảng cách khung. Một lần tách khỏi tác vụ biên dịch, GOMAXPROCS=2 GOGC=200, nguồn tổng hợp 1080p30 nhận 360/360, 4 client thăm dò 29,75–29,92 FPS. Đây là số đo truyền trên máy tính. Chưa xác nhận FPS trình bày hay độ trễ trên kính.
* TESTS/check.py cảnh báo 5 tham chiếu script rỗng có sẵn ở DefaultVolumeProfile.asset. Cần Editor kiểm tra trước khi thay asset. Không tự xóa.

## Mở và kiểm tiếp

1. Đối chiếu SHA256 ngoài ZIP, giải nén vào đường dẫn ngắn, ví dụ D:\LK261. Unity Hub → Add project from disk, chọn thư mục chứa Assets, Packages và ProjectSettings. Dùng đúng Unity 6000.6.8f1 (237b6593792b), Android Build Support, SDK 35+, NDK và OpenJDK phù hợp. Lần đầu cần bộ nhớ đệm hoặc truy cập registry để giải quyết Packages. Không nâng phiên bản hoặc chép đè dự án khác.
2. Mở Assets/_Project/Scenes/Core.unity. Kiểm Console, profile nói trên, compile, EditMode, PlayMode, StemCheck, StemI13Check, MrSmoke, CastV25Audit và QaAnchor6DofRunner. Tất cả NOT RUN ở môi trường bàn giao. Không xuất APK.
3. Trên HONOR khi được phép, kiểm quyền, mở camera ở cài đặt, ẩn nền nhưng H09 tiếp tục, tắt thật, thu hồi quyền, pause/resume và thử lại. Nếu thiếu active ID của cụm logical hoặc frame không hợp lệ, giữ MAIN_CAMERA_UNVERIFIED và lấy mã lý do. Không ép cảm biến hoặc tuyên bố ARCore bị lỗi khi chưa đo. Thử mất và phục hồi neo trên biên lõm ở 0°, 45°, 90°, không phát lại lệnh.
4. Thử 5 môn, cả hai tay theo MATRIX-28, 62 màn và từ chối U04. Chỉ bật mic sau đồng ý. Kiểm tiếng Việt và K01, im lặng 24 giây, tắt mic, ngắt lời, đổi mạng/phòng khi giữ vật. Đo 30 phút camera, stereo, H09, vật lý, AURA và CAST với FPS, CPU/GPU, RAM, nhiệt và pin. Không lưu ảnh, giọng hoặc mã phiên. Tất cả thử nghiệm HONOR NOT RUN.
5. Các bundle và patch là chênh lệch tích lũy từ bdb253e, chọn đúng một mốc. Để phục hồi trong clone đã có nền, dùng git bundle verify rồi fetch bundle vào ref mới hoặc kiểm git apply --check trên nhánh mới từ nền. Giữ nguyên main/develop.
