# AURA A14 · Hướng dẫn bàn giao #2

PR [#9](https://github.com/tiencurly2305-spec/lang-kinh-stem-2/pull/9) vào develop. Chưa bật trong APK. Không cần khóa, micro hoặc mạng ngoài để chạy kiểm thử. Xem từng biên bản ở [HANDOFF/01](../../HANDOFF/01).

## Dùng theo ngữ cảnh

| Đầu vào | Xử lý | Khi không khả dụng |
|---|---|---|
| Người dùng chủ động nói, một kết quả cuối tin cậy | AuraSpeechPort → AuraVoice → HandPipeline.Propose. Chỉ trả đề xuất cho Core, không gọi mô hình | Bỏ lệnh không rõ, mất đích, sai bài, trễ, bị hủy hoặc lặp |
| Đọc câu hỏi, xem lời giải, giải thích hoặc câu hỏi có trong ngân hàng | AuraLibrary theo ID hiện tại, đối chiếu nguyên câu, Unicode NFC, bỏ dấu hỏi cuối và chuẩn hóa khoảng trắng. Giữ dấu tiếng Việt | Không tự chuyển câu hỏi lạ sang API |
| Người dùng chọn **Hỏi thêm** | AuraBridge gửi tên chủ đề có sẵn, HTTPS ghép phiên và pin. Relay tra câu hỏi cố định. Gemma 4 26B chỉ cho phiên University 18+ được phép, sau đó Ollama, cuối cùng thẻ | Mất Wi-Fi thì xem lời giải có sẵn. Bộ câu bổ sung không đi qua relay |

Phần mềm không tự xác minh tuổi. Người phụ trách giám sát kiểm tra điều kiện và đồng ý trước khi dùng launcher [A13](A13-HANDOFF.md). Nếu không đủ điều kiện, dùng -CardsOnly hoặc -OllamaOnly. Không ghi thông tin ghép, khóa, âm thanh hoặc transcript vào log. Dừng relay khi hết phiên. Xem [hướng dẫn Android](android/README.md).

## Dữ liệu và tích hợp

`new AuraLibrary()` dùng đúng 16 thẻ chính thức. `Assets/_Project/Resources/AURA/questions.vi.draft.txt` là bản thảo do Business 01 soạn, mỗi dòng UTF-8 gồm ID, câu hỏi, lời giải ngăn bằng dấu |. Có 13 câu mỗi bài. Chưa nghiệm thu khoa học, độ rõ khi đọc hoặc vị trí hiển thị. Bản A15.1 chỉ nạp ngân hàng dự thảo khi thử trong Editor hoặc Development. Gemini và Plus cần kiểm tra nội dung, điều kiện PROJECT-SPEC và thiết bị trước khi quyết định đưa vào APK. Không sửa các bản cards.json hoặc thay LessonPanel.

Ví dụ bên trong lớp do Plus sở hữu. Tạo một thư viện mỗi lần nạp bộ thẻ, ngoài vòng Update. Nếu nạp dữ liệu đã duyệt thất bại, giữ thư viện mặc định. Lấy topic và revision từ Core, dùng cùng một clock đơn điệu. Câu trả lời chỉ là văn bản.

```csharp
// Session init
var bank = new AuraLibrary();
if (reviewedText != null)
{
    try { bank = AuraLibrary.WithSupplement(reviewedText); }
    catch (System.FormatException) { /* keep the built-in cards */ }
}
var voice = new AuraVoice(hands);
var port = new AuraSpeechPort(voice);

// On a deliberate press with consent, port.Listen(focus, nowMs).
// Poll on the owner thread while port.Listening:
voice.Observe(focus, nowMs); // every tracking update, even after listening ends
if (port.Poll(focus, nowMs, out var proposal, out var question))
{
    // Ask Core to review. CheckConfirmation must pass on the live frame before processing.
    // AcceptAck records the outcome only. See android/README.md.
}
else if (question != null && bank.TryAnswer(focus.Topic, question, out var answer))
{
    // Keep the local card visible if no offline voice is available.
    port.ReadCard(answer);
}
```

Khi chuyển bài, hủy hoặc mất đích, gọi port.Cancel(). Khi đổi phiên, giải phóng port.Dispose() và Stop pipeline cũ. Mọi cập nhật Core, giao diện, quyền, plugin và cấu hình cần Plus và QA độc lập duyệt.

## Chạy lại từ gốc kho

```bash
(cd Tools/Gemini && python3 -B -m unittest test_adapter test_aura_router test_gemma_cloud test_a14)
bash Tools/Gemini/tests/voice.sh
python3 -B Tools/Gemini/tests/audio.py
```

Linux, Python 3.11+, OpenSSL có -addext, .NET SDK 8. Lệnh cuối tùy chọn cần eSpeak NG có giọng vi. Chỉ tạo WAV tạm. Bộ C# trích mảng dữ liệu từ AuraCards.cs để bỏ phụ thuộc UI trong test console, dùng AuraBridge với HttpMessageHandler lỗi giả lập, không nạp pin thật. Kiểm cả hai nhánh mã bằng JNI giả. Số đo p95 chỉ bao gồm thao tác dò chuỗi trong RAM.

Trên HONOR, đối chiếu thao tác với Core, tắt Wi-Fi giữa lượt hỏi, kiểm tra không mất thẻ, bật lại và ghép phiên mới. Kiểm tra trình tự hủy phiên và ACK cũ. Kiểm log nguồn bằng -TraceSources, chỉ ghi tên nguồn. Link kết quả với SHA và bản APK. Chưa đủ điều kiện thử cloud thì ghi NOT TESTED.
