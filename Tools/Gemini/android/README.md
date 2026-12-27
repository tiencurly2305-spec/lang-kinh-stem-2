# AURA · Điểm nối tùy chọn cho Plus, 10 và Gemini

Từ A15.1, nguồn Java nằm tại `Assets/Plugins/Android/AuraSpeech.java` và được nối vào panel AURA của bản Android Development. Xem HANDOFF/01/A15.1.md về trạng thái build và thiết bị. Các mục A14 dưới đây ghi lại bộ nối tay và cách dùng cờ thử tùy chọn.

Chưa đổi APK, manifest hoặc giao diện. Trên Unity mặc định cổng nói đóng. Giữ AURA thẻ và nút Hỏi thêm hiện có. Sau review, Plus đưa AuraSpeech.java vào bản thử Android dưới package `vn.langkinhstem.aura`, compileSdk ≥ 31, giữ tên lớp/phương thức JNI nếu bật minify. Cấu hình symbol `AURA_OFFLINE_SPEECH` chỉ cho bản thử có lớp này. Plus xét quyền RECORD_AUDIO, cấp lúc chạy sau khi người dùng chủ động chọn nói, cùng khai báo queries cho `android.speech.RecognitionService` và `android.intent.action.TTS_SERVICE`. Không bật mic nền. Thử với gói vi-VN offline khi tắt mạng. Xác minh dịch vụ TTS cục bộ được tin cậy trước khi dùng.

1. Dùng một `AuraVoice(hands)` và `AuraSpeechPort(voice)` cho mỗi phiên HandPipeline, một luồng sở hữu. Không đưa khoá phiên LAN vào session tay. Core tạo `AuraFocus(session, topic, target, revision, active)`. Tăng revision khi thay đổi bài, bước, quyền, đích hoặc mất dấu, kể cả quay lại đích cũ. Chỉ active với đích còn Alive, đủ quyền, đúng phiên và không bị UI khác chiếm.
2. Từ thao tác nhấn nói có chủ đích gọi `port.Listen(focus, nowMs)`. Giá trị true chỉ báo đã chuyển yêu cầu. Khi Listening, sau khi cập nhật tay gọi `port.Poll(focus, nowMs, out var p, out var question)`. Dùng clock đơn điệu của pipeline. Cổng chỉ nhận kết quả cuối duy nhất có điểm từ 0,8, quá 500 ms sẽ bỏ. Máy thiếu điểm tin cậy, dịch vụ hoặc tiếng Việt có thể chỉ dùng thẻ. Cửa sổ nghe 8 giây, thu dọn ở 8,5 giây.
3. Sau mỗi cập nhật tay gọi `voice.Observe(focus, nowMs)`, kể cả khi đã ngừng nghe. Khi Poll trả true, đề xuất luôn có `p.execute == false`. Core lấy xác nhận rõ ràng, rà lại phiên, revision, bài, đích còn Alive, tracking và quyền hiện hành. Gọi `voice.CheckConfirmation(p, focus, nowMs, host, targetTracked, permitted, userConfirmed)` ngay trước xử lý trên cùng luồng. Truyền đúng IPlus của pipeline. Nếu false thì dừng. Chỉ Core quyết định xử lý một lần. Phải bỏ đề xuất khi không chứng minh được trạng thái mới. Không giữ kết quả kiểm tra qua khung hình khác. Mẫu tay phải mới trong 500 ms tại xác nhận. Sau xử lý, `voice.AcceptAck(echo, focus, nowMs, confirmed, accepted)` chỉ ghi nhận kết quả có đủ định danh. Tổng thời gian từ đề xuất tới ACK tối đa 2,5 giây. Không dùng ACK để kích hoạt thao tác hoặc tự thử lại. Sau 4096 kết quả cuối phải mở phiên mới.
4. Khi Poll trả false và có question, chỉ dò cục bộ trong đúng bài. Không chuyển câu nói sang /ask, không phân tích câu trả lời AI thành lệnh. Đọc văn bản thẻ đã duyệt qua `port.ReadCard(text)`. Giữ văn bản nếu không có giọng offline hoặc nếu dịch vụ báo lỗi. Gọi `port.Cancel()` khi pause, mất đích, đổi bài, thu hồi quyền. Gọi `port.Dispose()` trước Stop và đổi phiên. Không lưu giọng, transcript hoặc định danh vào log.
5. Kiểm tra Android 31+ có và thiếu ASR offline, thiếu quyền, thiếu TTS, chế độ máy bay, đổi bài trong lúc nói, hủy, nhận kết quả muộn, nhấn hai lần. Kiểm tra ứng dụng không gửi yêu cầu /ask với các câu trong AuraVoice.Commands. Tắt symbol và bỏ plugin thử để quay lui.

Bộ lệnh gồm tách và ghép cho ID 4–9, xoay và đặt lại cho 0–9, phát và tạm dừng cho 0, 2, 3. Phân quyền cuối cùng ở API 0.2. Câu phủ định, câu ghép và lệnh ngoài danh mục không khớp. Không suy đoán ý định từ câu thiếu dấu.

## Phân biệt các đường gọi hiện có

DemoManager.AuraPoll trong UNITY_EDITOR hoặc DEVELOPMENT_BUILD dùng AURA-Local /unity và ACK dạng id:ok hoặc id:fail. AURA-Local/server.py chỉ gắn scene và topic. Đường này thiếu focus, revision và ngữ cảnh tay. Không chuyển chuỗi ACK đó thành Proposal và không nối vào điều khiển vật thể. /ask chỉ gửi chủ đề. Thiết kế A14 đợi Plus đưa đề xuất và biên nhận đầy đủ qua cùng chủ sở hữu trong tiến trình.

Kiểm tra A → B → A phải tăng revision cả hai lần. Trong lúc chờ, Active chuyển thành false hoặc rời đích thì Cancel ngay. Thử pause, resume và mất tay trong lúc chờ xác nhận. Mọi ACK cũ đều phải bị bỏ, kể cả sau khi thấy lại đích cùng tên. Không coi nhãn hiển thị là ID ổn định.

## A15.0 · Kết thúc nghe và đổi tay

Trong cầu JNI riêng, `take(ticket)` trả null khi chưa có kết quả mới. Chuỗi rỗng báo đã kết thúc và không có câu hợp lệ. Không tự bật mic lần nữa. Nếu thiếu quyền, thiếu dịch vụ cục bộ hoặc kết quả quá cũ, Poll giải phóng trạng thái Listening ngay khi nhận tín hiệu. Giới hạn 8,5 giây vẫn bảo vệ khi luồng Android không trả lời.

Gọi `voice.Observe` sau từng khung tay, kể cả khung rỗng và khung trong thời gian chờ ACK. Thay đổi tập tay nhìn thấy hoặc ID theo dõi làm hủy đề xuất, kể cả khi Core vẫn giữ nguyên nhãn đích. Khi bàn tay thứ hai mới vào khung, cần đề xuất mới. Core vẫn phải xác nhận đích, quyền và đích cha trước thao tác.

Trong bài Sắt và HCl (Unity 10), câu “AURA, giải thích vi mô” dùng thẻ có sẵn. L10 trong bộ ảnh là mã màn làm quen, không đại diện cho Unity 10. Không tự chuyển “xoay khối hộp” thành lệnh xoay vật bất kỳ.

Chạy `python3 -B Tools/Gemini/tests/speech_host.py` từ gốc bằng JDK có javac hoặc đặt ECJ_JAR tới tệp trình biên dịch Eclipse đã kiểm tra. Bộ thử gọi chính AuraSpeech.java với các lớp Android giả lập đồng bộ, không kiểm được phần cứng, hiệu năng hoặc lịch chạy luồng thật. Chạy thêm `bash Tools/Gemini/tests/voice.sh` để kiểm C# và các phản hồi JNI.
