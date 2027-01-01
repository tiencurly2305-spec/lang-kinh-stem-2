# AURA R42 · vi-VN · gói kiểm thử

Nền 2fd61a3356df7e232a71595dd122a56a7908d24b. Nhánh đích dot/r42-unified. Chỉ dùng trên bản sao tích hợp. Giữ Vosk, JNA, các tệp cấp phép, 448 clip, API 0.2, DEVELOPMENT_BUILD và AURA_OFFLINE_SPEECH. Không nhập AAR của V26, vì trùng lớp AuraNative.

## Đưa vào bản kiểm thử của Dot

1. Lấy mã nguồn từ PR hoặc áp patch một lần trên bản sao sạch. Đóng Editor trước khi thêm AAR. PR chỉ chứa nguồn. Nếu thiếu gói nhị phân, đường cũ Vosk vẫn hoạt động và chưa giải quyết được độ chính xác.
2. Với gói QA riêng, chạy từ gốc repo bằng Python 3.11 trở lên. Thay đường dẫn tệp theo máy.

```powershell
python -B Tools/Gemini/r42/install_qa.py D:\R42\AuraR42Cpu.aar
python -B Tools/Gemini/r42/install_qa.py D:\R42\AuraR42Cpu.aar --apply
```

Script kiểm SHA256, Vosk, JNA, xung đột lớp và GUID. Chỉ thêm Assets/Plugins/Android/AuraR42Cpu.aar cùng .meta vào **bản sao QA riêng**. Không commit nhị phân này. Không tự build, cài hay phát hành APK. Nếu cần trở về Vosk dùng bản sao mã nguồn không có 2 tệp trên. Log chỉ báo vi-sherpa-ready hoặc vi-vosk-ready khi nạp model. Một lần nạp thành công chưa xác nhận đúng câu.

3. Khi Dot có quyền kiểm thiết bị, bật chế độ máy bay, từ chối mic trước, sau đó cho phép và chủ động bật nghe. Kiểm câu ngắn, “Trợ lý ơi, mở phòng sinh học”, hỏi đáp, ngắt tiếng, thu hồi quyền giữa câu, tắt mic, 26 giây chờ, đổi phòng khi nói, quay lại sau pause. Không lưu bản ghi, transcript, đường dẫn máy hay logcat thô. Ghi kết quả từng lệnh, tần suất nhận nhầm, RSS, thời gian nạp và trễ thật cuối câu đến âm đầu.
4. Thử câu mới và câu có clip riêng biệt. Chọn giọng hệ thống vi-VN đã cài, chất lượng, độ trễ. Từ chối giọng mạng. Chỉ sửa cách đọc ký hiệu xác định cho lời nói VI. Nếu ROM thiếu giọng, kiểm luồng clip và báo thiếu TTS cho câu mới. Không có mô hình tổng hợp giọng trong AAR.
5. Khi nạp Sherpa thất bại trước lúc mở mic, quay về Vosk. Nếu hỏng sau khi thu, hủy lượt, không mở mic lần hai. Silero nhận cửa sổ 512 mẫu 16 kHz với ngưỡng 0,5 và 480 ms im lặng. Zipformer chỉ chạy khi có đoạn hợp lệ. Không chuyển câu bị cắt do quá thời gian thành lệnh. Tải, giải mã, bỏ tài nguyên thực hiện ở worker. Xóa PCM và reset VAD sau mỗi lượt.

## Tái lập

- Mã Java vi-VN dùng lại SpeechEngine, PackFiles, models.json và commands.txt của Tools/Gemini/v26. Chỉ lấy tệp đã khóa hash. Chuẩn bị cache theo models.json với các khóa api, vad và viasr. Máy build cần sentencepiece, JDK, Android SDK API 35. ECJ tùy chọn qua --ecj. native.sh dùng Linux, CMake, Ninja, Android NDK r27c và tải mã nguồn, phụ thuộc build. AAR trên kính không truy cập mạng.
- Tạo thư mục trống, chạy `ANDROID_NDK=/path/to/ndk bash Tools/Gemini/r42/native.sh /path/to/work`. Bản source 1.12.31, ORT 1.23.2 tĩnh CPU, không TTS, không eSpeak, không diarization. Hai guard NNAPI trong session.cc của cây giải nén chỉ được tắt vì ORT tĩnh không có provider này. Kiểm lại ELF, symbols, giấy phép và đối chiếu hash nếu môi trường build khác.
- `python3 -B Tools/Gemini/r42/build_vi.py --cache "$CACHE" --android "$ANDROID_JAR" --asr-jni "$WORK/libsherpa-onnx-jni.so" --out "$OUT/vi.aar"`. Nếu chủ động build lại, dùng --asr-sha256 cho binary đã kiểm. install_qa.py chỉ nhận artifact QA bàn giao. Không đặt binary khác vào đó.
- Kiểm host Linux x64 với cache V26 có thư mục pack chứa Piper thử nghiệm, khóa linux và ba JAR Maven Central theo hash trong host.py (com.alphacephei:vosk:0.3.45, net.java.dev.jna:jna:5.18.1, org.json:json:20250517). Dùng .NET 8, Java 21. `bash Tools/Gemini/r42/suite.sh "$CACHE" "$OUT/vi.aar" "$JARS" --fallback`. Bổ sung `python3 -B Tools/Gemini/tests/speech_host.py` và `bash Tools/Gemini/tests/voice.sh`. TTS VITS có nhiễu ngẫu nhiên. Kiểm riêng kết quả ASR, không coi exit 0 là nhận đủ lệnh.
- Qwen3-1.7B Q4_K_M là tùy chọn nghiên cứu, Apache-2.0 ở nguồn, llama.cpp MIT. Không cùng định dạng prompt với Gemma. Chạy answer_host.py với cache và thư mục thư viện llama.cpp b8100 sau khi biên dịch libaura26.so Linux theo v26/README.md. Tùy chọn --qwen-jni cần đúng bản ARM64 của thư viện đó và tệp qwen theo lock, thêm khoảng 1,11 GB trước phần trích xuất. Không có trong bản QA mặc định. Tránh đóng gói thêm khi chưa đo RAM, nhiệt và dung lượng. Chỉ nhận câu hỏi kèm ngữ cảnh, giới hạn 7,5 giây, giám sát nhiệt và phiên. Không gửi đầu ra sang bộ điều khiển.
- Sherpa Apache-2.0, Silero MIT, ONNX Runtime MIT. [Nguồn Zipformer](https://huggingface.co/zzasdf/viet_iter3_pseudo_label/tree/e827965a37aab92a4455566fac49c0e80a23afef) có nhãn Apache-2.0. Bản INT8 lấy từ release k2-fsa đã khóa hash, tạo bpe.vocab và danh sách gợi ý theo dự án. Rà quyền tái phân phối bản chuyển đổi, dữ liệu và các thông báo phụ thuộc trước phát hành. Không có tiếng người dùng, giọng thử Piper, mô hình Qwen hoặc Gemma trong gói QA.
