# V26.1 AURA · Business 01 · WIP

Nền tích hợp 6a95f32, có Core caf49ec và H09 từ 623496b. Nhánh business01/v26.1-aura. SHA cuối nằm trong manifest và Issue #2. Không APK.

| Tệp | Thay đổi và kiểm tra |
|---|---|
| AuraSpeech.java, AuraSpeechPort.cs, AuraNative.java | Tách quyền, dịch vụ, on-device, pack, model đã khởi tạo, tiếng Việt, đang thu, TTS và đã phát. Bit chưa có bằng chứng không được xem là PASS. Đếm endpoint theo ticket, bỏ sự kiện muộn. Foreground không thu trước opt-in và quyền. |
| AuraConsole, AuraForeground, AuraLocalRequest | Chặn đổi tracking, neo, quyền giữ, phòng, pairing, đối tượng kể cả A→B→A. Cho phép câu hỏi khi tay bận. Thử im lặng 24 giây, tiếng Anh K01, 20 lượt, xác nhận. Barge-in bằng thao tác dừng hoặc mic, không nghe đồng thời với loa. |
| SpeechEngine, phrases | Beam 6, trọng số 4.5, thêm từ vựng môn học, tên gọi và media. Chỉ đề xuất hành động định kiểu. Câu thiếu đích phải hỏi lại. Kiểm lại chi phí CPU và nhận nhầm với giọng người thật. |
| Tools/Gemini/tests, v26/pack_host.py | C# .NET 8, dịch vụ Android giả, Java SDK, JNI Linux x64, đo cùng lượt từ VAD endpoint đến PCM trên bộ nhận giả. Không lưu PCM. |

## Bằng chứng và giới hạn

* Bộ 150 lệnh cũ có 39 lỗi. Đuôi cơ quan bị mất hoặc đổi, thiếu động từ, nhầm dụng cụ, từ tiếng Anh YouTube/PDF và các từ ngắn như phóng to. Parse lại log cũ được 113/150. Lượt tổng hợp mới qua Silero → Zipformer → typed action đạt 124/150, không đề xuất sai trong 150 lượt, còn 26 không nhận. TTS VITS ngẫu nhiên, không coi chênh lệch hai lần tổng hợp là hiệu quả thuần của parser. Trợ lý ơi và Xin chào trợ lý tốt hơn tên riêng. Không gán các chuỗi như quốc gia ơi hoặc ông già thành AURA.
* Đo riêng 20 lần lặp một tín hiệu tổng hợp và cùng câu phản hồi cục bộ. Không gồm thời gian im lặng trước endpoint, Unity, thiết bị thu/phát và sinh câu trả lời mở. Dùng measure_honor.py khi có thiết bị với bản Development để lấy số đo quan sát phát, không suy ra âm đầu từ hai percentile riêng.
* QA pack ARM64 giới hạn đánh giá, không nhập vào Assets hoặc chuyển giao model. Hướng dẫn tái lập trong Tools/Gemini/v26/README.md. Không pack thì phụ thuộc RecognitionService on-device và giọng vi-VN đã cài. Không được tự chuyển mic lên mạng.
* 448 Ogg giải mã được ở host. Chưa kiểm loa HONOR. Qwen/llama.cpp cục bộ kiểm Linux. Gemma thật, Android ARM64 thực thi, nhiễu lớp học, nhiệt và 30 phút đồng thời NOT RUN. Giữ HOLD APK.
