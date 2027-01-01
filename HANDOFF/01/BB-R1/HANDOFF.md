# Codex 01 | BB-R1 | Review required

AA reference 439c4eded44ce28b2b11e90405cbbe361ac68210 (PR #47). Issue #2 comment 8278398726, #49. Tài liệu đối chiếu cho BB, không nhập runtime. Xem manifest.json cho đường dẫn, SHA256, số byte, thời lượng và liên kết topic/pair/Q/A. models.json chỉ mục nguồn và trạng thái quyền. fixtures.json là đề xuất giao tiếp.

## API 0.2 và UI

| ID | Vật lý | ID | Sinh học | ID | Hóa học |
|---|---|---|---|---|---|
|0|Phóng xạ|4|Cơ thể|10|Sắt và HCl|
|1|Đường sức từ|5|Tim|11|Phức đồng(II)|
|2|Sóng điện từ|6|Phổi|12|Chuẩn độ Fe(II)|
|3|Phân hạch|7|Gan|13|Kết tủa|
|||8|Mắt|14|Tinh bột và iot|
|||9|Thận|15|Biuret|

- Không cấp thêm ID. Các mục ngoài bảng chỉ trả lời bằng văn bản. Không ánh xạ chủ đề thành thao tác. AA tham chiếu Assets/_Project/Scripts/Demos/AuraCards.cs và API-CONTRACTS/README.md. Phiên bản BB thử nghiệm ở mức adapter, chưa chứng minh tương thích wire.
- 08 hiển thị Idle, Listening, Processing, Speaking, Offline, Error theo enum AA. BB đề xuất Confirm và AwaitAck là trạng thái phụ, Offline/Error do adapter báo. Mic mặc định tắt, đồng ý và cấp quyền mới gọi begin. Hiện interim qua partial, chỉ final được tạo đề xuất. Phụ đề NFC vi-VN hiển thị dạng text thuần, không rich text. Nút xác nhận hiển thị động tác, phòng và tên vật thật. Hủy, tắt mic, thu hồi quyền hoặc suspend phải dừng audio và reset. Gọi finish_speech đúng revision và turn sau khi phát xong nếu còn đồng ý. CLI chỉ hiện final. Không nhận giọng loa trong khi đang phát.
- 10 cấp ánh xạ part ID → tên Việt. lv/rv chỉ là fixture. Đang giữ vật vẫn hỏi được. Chặn biến đổi nếu thiếu đích, tracking, neo hoặc bị tay giữ. MAIN phải gọi context ngay khi đổi phiên, phòng, bài, đích, part, ownership, neo, tracking hoặc mất kết nối điều khiển. Hủy phát và lệnh tại cả hai phía. Gọi tick định kỳ.
- Đề xuất preview → xác nhận tin cậy → dispatch → ACK. Giới hạn OpenRoom (3 phòng), ZoomIn, ZoomOut, RotateLeft, RotateRight, ResetPose. Chỉ ACK thành công đúng requestId và revision trong 3 giây mới nói đã làm. Không tự retry. Receiver mô phỏng cùng process, MAIN phải xác minh lại quyền, ngữ cảnh, TTL và chống replay tại nơi thực thi. Không đưa lệnh từ phản hồi mạng vào dispatcher.
- ask ưu tiên dữ liệu cục bộ. Provider async chỉ nhận chữ và topic khi consent=True sau khi hết nguồn cục bộ. Giới hạn 2 giây mặc định, trần 3 giây. Khi lỗi hoặc timeout báo thiếu câu trả lời, không bịa. Mất ngữ cảnh hủy. Chưa nối dịch vụ thật. Bản tích hợp cần kiểm soát phiên và pin, hủy request trên đổi mạng. Chưa chạy Gemma Live hay dịch vụ thương mại.

## Bằng chứng và quyền

- audit.log, tests.log. PASS FFmpeg giải mã 448 OGG riêng biệt, 6.453.212 byte. 16 thẻ gốc và 208 draft, 14 cặp mỗi ID. Truy xuất 224/224 câu chuẩn hóa và kiểm hash clip trả lời. Kiểm dữ liệu không chứng minh đúng phát âm, học thuật, quyền riêng từng tệp hoặc phát được trên thiết bị. AA có LICENSE Apache-2.0, render_aura_voice.py dùng eSpeak NG qua tests/audio.py. Chưa xác thực lịch sử tạo từng clip. Giữ nguyên bản ở AA, cần chủ sở hữu duyệt trước phân phối. Không phân phối Piper/Lessac hay bản chuyển đổi ZIPformer. Xem Tools/Gemini/v26/README.md, Tools/Gemini/r42/README.md tại SHA trên.
- PASS 9 test Python gồm context, phụ đề, provider giả lỗi/timeout, xác nhận, ACK, replay, lịch sử và tên bộ phận. Không đại diện cho tích hợp đa nhóm. Từng phát hiện câu “mô phỏng” khớp “mở phòng” sau bỏ dấu. Đã ưu tiên tra đúng câu trong bank trước nhánh chặn lệnh mơ hồ.
- FAIL ASR. Hai lượt Linux CPU Piper → Silero → Zipformer INT8, 51/51 endpoint mỗi lượt. Trên 36 câu lệnh, greedy → beam kèm phrases lần lượt 15 → 18 và 12 → 14 đúng cả action và đích. Mỗi lượt cấu hình mới còn 1/15 đối chứng thành đề xuất sai. p95 decode 55 và 50 ms, không gồm VAD hay phát. Không kết luận cải thiện ngoài fixture hay do riêng bias. Không cho thực thi tự động. Cần thêm người nói và môi trường ồn đã được đồng ý. Thử Sherpa 2.0.4 không tổng hợp được với cấu hình này, đã ghim 1.12.31.
- NOT RUN Unity BB, Android, HONOR mic/loa, backend Internet thật và review trực tiếp với các Dot. Thiếu quyền BB trong connector hiện tại. Không build hoặc cài APK.

## Học liệu

facts.json là ghi chú mới, không quiz. Mỗi hàng gồm bí danh, câu đầu, câu tiếp và nguồn. Tham chiếu THPT cho Lý, Sinh, Hóa, Toán, Địa, Anh và Sử. Chưa duyệt sư phạm. OpenStax là thư mục tham khảo, chưa xác minh từng trang. Trang Biuret chưa truy cập được, đối chiếu thêm thẻ 15 AA. Không sao chép bài nguồn.

| Chủ đề | Mốc đối chiếu | Nguồn đã đọc |
|---|---|---|
|Mùa xuân 1975|Tây Nguyên, Huế, Đà Nẵng, ngày 30/4/1975|[Nhân Dân](https://special.nhandan.vn/chien-dich-ho-chi-minh/index.html), [Office of the Historian](https://history.state.gov/milestones/1969-1976/ending-vietnam)|
|Điện Biên Phủ|7/5/1954, bối cảnh Hội nghị Genève|[Office of the Historian](https://history.state.gov/milestones/1953-1960/dien-bien-phu)|
|Hồ Chí Minh|1890, 1911, 1941, 1945, 1969|[BBC History](https://www.bbc.co.uk/history/historic_figures/ho_chi_minh.shtml), [Chuyên trang Hồ Chí Minh](https://hochiminh.vn/)|
Prototype độc lập 9deaaaf31ed0b6094e01ec887a01df7f907cf0e0 • ZIP SHA256 16f0b24f78568231fe56110ce23cd325803dc5234a2eb0441726bbc281f2a9f2 • Apache-2.0 cho mã mới. Gói riêng qua chủ dự án.
