# AURA V26 · gói thử nghiệm Android ARM64

Bản kiểm thử nội bộ của 01 cho Codex, PR #39 từ `61bb9ea`. Chỉ đặt AAR trên bản sao Unity dành cho kiểm thử sau khi đã xử lý quyền sử dụng. Không có bước xuất APK ở đây. Checkpoint `f8fe5d6` dùng được độc lập với các dịch vụ offline cài sẵn. Không có pack và không có dịch vụ thì chỉ còn nhập chữ, học liệu và clip có sẵn. Chưa nghiệm thu ROM nội địa.

## Dùng trong G26

1. Đồng ý nghe rảnh tay và cấp quyền mic. Để ứng dụng ở tiền cảnh. Lần đầu cần giải nén, kiểm SHA và làm nóng mô hình. Thử “Xin chào trợ lý mở phòng sinh học”, đợi đề xuất, nói “xác nhận” hoặc “hủy lệnh”. Nếu nói riêng “Trợ lý ơi”, chờ báo đang nghe. Vẫn nhận “AURA ơi” khi ASR trả đúng tên. Trong thử tổng hợp, tên riêng dễ bị nhận sai. Nên dùng “Trợ lý ơi”.
2. Hỏi “Mình đang học gì?”, “Giải thích bài này”, “Nói lại”. Khi tay giữ vật vẫn hỏi được. Đổi phiên, bài, đích hoặc mất neo sẽ hủy thao tác không còn hợp lệ. Không xác nhận lệnh nghe sai. Đọc lại đề xuất trước khi nói xác nhận. Hai lệnh “mở video” và “mở tài liệu” đi qua cổng YouTube/PDF có sẵn, vẫn cần xác nhận và quyền của chủ cửa sổ. Nội dung web có thể cần mạng.
3. “Luyện tiếng Anh” đọc câu mẫu. Trả lời nghĩa tiếng Việt, nói “gợi ý”, “dịch”, “đọc lại”, “câu tiếp theo”, “kết thúc luyện tập”. “Luyện phát âm” chuyển đầu vào sang tiếng Anh. Nhắc lại câu, dùng next, repeat, hint, translate hoặc stop. Chỉ so khớp transcript. Không chấm chất lượng ngữ âm. Thử đổi bài/đổi phiên giữa lượt.
4. Mic tắt trước khi đồng ý. Tắt mic, rút quyền, rời ứng dụng hoặc đóng bảng để kiểm ngắt. Không nghe đồng thời lúc phát, chức năng nói chen bằng giọng chưa bật vì thiếu kiểm chứng vọng trên HONOR. Có thể dùng Nói để ngắt. Không lưu PCM hay lịch sử cá nhân xuống tệp. Không cho AI điều khiển hệ điều hành. Phần giọng nói không gọi API, LAN hoặc laptop. Chức năng Hỏi thêm thủ công và CAST trước đây vẫn riêng.
5. Chạy ba phép thử trong Mic & Loa (âm Unity, clip, TTS mới), ASR, xác nhận và trả lời. So sánh với/không pack, có/không dịch vụ Android. Đặt máy bay, laptop tắt, ghi số nhận sai, gọi nhầm, mất câu, hết hạn và p50/p95 từ cuối câu tới âm nghe được. Không dùng thời gian tạo PCM hoặc con trỏ AudioTrack thay phép đo âm học.

## Tạo gói trên máy phát triển, không cần mạng lúc sử dụng

Dùng Python 3.11+, sentencepiece 0.2.1 (tạo từ điển BPE), JDK 17+ hoặc ECJ, android.jar API ≥31, NDK r27c, CMake 3.22+ và Ninja. Dùng thư mục cache riêng ngoài repo. Lấy thủ công đúng tệp được phép từ `models.json`, dùng tên `file`, giữ nguyên byte. Chỉ thêm Qwen khi cần. Trình đóng gói không tải gì và sẽ dừng khi hash sai. Trước khi giải nén nguồn llama.cpp xác minh khóa `llama` như bên dưới.

```bash
cd Tools/Gemini/v26
# CACHE, NDK, ANDROID_JAR là đường dẫn tuyệt đối. OUT là thư mục mới ngoài repo.
mkdir -p "$OUT"
python3 -B -c 'from pack import *; import sys; print(verified(Path(sys.argv[1]),"llama"))' "$CACHE"
tar xzf "$CACHE/llsrc.tgz" -C "$OUT"
cmake -S . -B "$OUT/arm" -G Ninja -DLLAMA_DIR="$OUT/llama.cpp-b8100" \
  -DCMAKE_BUILD_TYPE=Release -DCMAKE_TOOLCHAIN_FILE="$NDK/build/cmake/android.toolchain.cmake" \
  -DANDROID_ABI=arm64-v8a -DANDROID_PLATFORM=android-26 -DANDROID_STL=c++_static \
  -DANDROID_SUPPORT_FLEXIBLE_PAGE_SIZES=ON
cmake --build "$OUT/arm" --target aura26 -j3
"$NDK/toolchains/llvm/prebuilt/linux-x86_64/bin/llvm-strip" --strip-unneeded "$OUT/arm/libaura26.so"
python3 -B pack.py --evaluation-only --cache "$CACHE" --android "$ANDROID_JAR" \
  --llama "$OUT/arm/libaura26.so" --out "$OUT/Aura26.aar"
```

Giọng nói không cần LLM. Có thể bỏ các lệnh llama.cpp và cờ `--llama`. Nếu dùng ECJ thay javac, thêm `--ecj /đường/dẫn/ecj.jar`. Chỉ nhập một AAR vào Assets/Plugins/Android trên bản sao riêng. Giữ Android ARM64, min SDK 29 của dự án (AAR yêu cầu 26+), AURA_OFFLINE_SPEECH, quyền RECORD_AUDIO và cấu hình release hiện có. Kiểm tra lỗi trùng lớp sherpa và lib native trong Gradle, R8, AAB/assets, bộ nhớ trống và giới hạn phát hành trước khi duyệt. Không chọn pickFirst để che xung đột. Không nhập AAR thử nghiệm vào release. Không nén thêm GGUF nếu cấu hình đóng gói của nhóm cho phép.

AAR chứa tài nguyên kèm chỉ mục SHA256, SHA chỉ mục nằm trong lớp đã biên dịch. Pack đọc từ APK đã ký, kiểm từng tệp trong thư mục nội bộ không sao lưu, đổi tên nguyên tử rồi mới tạo engine. Khoảng 252 MB dữ liệu thoại và tùy chọn 1,107 GB Qwen, ngoài phần đã nhúng trong ứng dụng. Cần dự phòng thêm dung lượng cho cập nhật và tệp tạm. Gỡ bản thử và xóa dữ liệu ứng dụng thử để gỡ cache. Không xóa dữ liệu của bản đang sử dụng.

## Kiểm thử tái lập

Chạy từ repo: `bash Tools/Gemini/tests/panel.sh`, `bash Tools/Gemini/tests/voice.sh`, `python3 -B Tools/Gemini/tests/speech_host.py`, `python3 -B Tools/Gemini/render_aura_voice.py --verify`, `python3 -B Tools/Gemini/v26/clips.py`, `bash TESTS/offline.sh`. Cần .NET 8, FFmpeg và Go. ECJ_JAR là tùy chọn. Từ thư mục v26 trên Linux x64:

```bash
python3 -B pack_host.py "$CACHE" "$OUT/Aura26.aar"
python3 -B -c 'from pack import *; import sys; stage(Path(sys.argv[1]),Path(sys.argv[2]))' "$CACHE" "$OUT/speech"
bash bench.sh "$CACHE" "$OUT/speech" "$OUT"
```

`pack_host.py` chạy lớp từ AAR, JNI Linux thật và đầu vào/đầu ra Android giả. `bench.sh` tổng hợp âm trong RAM từ ba bộ câu cố định. Số liệu thay đổi theo mẫu nhiễu VITS. Từ gốc repo chạy AURA_SYNTHETIC_LOGS="$OUT" bash Tools/Gemini/tests/panel.sh để đưa transcript qua chính bộ phân tích typed action. Xem nhãn FAIL trong accuracy.log dù tiến trình thu số liệu kết thúc bình thường. Các ca 20 lượt qua G26 dùng transcript giả. Không đồng nhất với 20 câu rời qua ASR. Dùng `Tools/Gemini/tests/measure_honor.py` theo HANDOFF/01/AURA-V25.3-audio.md cho hai lượt 30 phút trên HONOR. Chỉ giữ thời lượng số, không tải logcat thô lên GitHub.

Thử Qwen thật trên Linux với thư viện llama.cpp b8100 Ubuntu x64 đã kiểm. Từ v26, đặt L là thư mục nguồn llama.cpp-b8100 và LIB là thư mục thư viện chứa các backend CPU b8100. Host cần JDK có header JNI.

```bash
g++ -std=c++17 -O2 -shared -fPIC -I"$JAVA_HOME/include" -I"$JAVA_HOME/include/linux" \
  -I"$L/include" -I"$L/ggml/include" answer.cpp -L"$LIB" -lllama -o "$OUT/libaura26.so"
javac -encoding UTF-8 -d "$OUT/classes" NativeAnswer.java AnswerCheck.java
(cd "$LIB" && LD_LIBRARY_PATH="$LIB" java -Djava.library.path="$OUT" -cp "$OUT/classes" \
  vn.langkinhstem.aura.AnswerCheck "$CACHE/qwen.gguf")
```

## Quyền sử dụng và phạm vi

- [OpenUltron 881ddba](https://github.com/codeWithNitish01/OpenUltron/tree/881ddba) Apache-2.0. Tham khảo cách chọn giọng, tách ngôn ngữ và phiên. Không chép Pilot, Tauri, dịch vụ cloud, quyền Accessibility hay mã OpenUltron.
- [Sherpa-ONNX v1.12.31](https://github.com/k2-fsa/sherpa-onnx/tree/v1.12.31) Apache-2.0 và [Silero VAD](https://github.com/snakers4/silero-vad) MIT. Kiểm cả NOTICE, bản dựng JNI, ONNX Runtime và eSpeak NG (GPL) trước khi phân phối. Không suy quyền phân phối cả AAR từ license Sherpa.
- Zipformer [tiếng Việt](https://huggingface.co/zzasdf/viet_iter3_pseudo_label) có nhãn Apache-2.0, thẻ ngắn, cần rà bản chuyển đổi. [Tiếng Anh](https://huggingface.co/Zengwei/icefall-asr-librispeech-zipformer-small-2023-05-16) theo README Apache-2.0. Kiểm riêng nguồn dữ liệu.
- Piper/VITS [VAIS1000](https://huggingface.co/rhasspy/piper-voices/blob/main/vi/vi_VN/vais1000/medium/MODEL_CARD) ghi CC BY 4.0 cho tập dữ liệu và fine-tune từ Lessac medium. [Lessac low](https://huggingface.co/rhasspy/piper-voices/blob/main/en/en_US/lessac/low/MODEL_CARD) dẫn tới giấy phép Blizzard. Chưa xác minh quyền phân phối cả hai trọng số, giọng nền và dữ liệu phát âm. Không đưa AAR, trọng số hoặc bản ghi vào GitHub, ZIP hay bản thi.
- [Qwen3-1.7B](https://huggingface.co/Qwen/Qwen3-1.7B) Apache-2.0, lượng tử Q4_K_M của unsloth được ghim theo revision. llama.cpp b8100 MIT của ggml authors. Dùng CPU 2 luồng, context 512, tối đa 80 token, dừng ở một câu, không gọi công cụ. Xác minh bản quyền và kèm NOTICE trước khi phân phối. Không chạy đồng thời Gemma trên điện thoại. Giữ adapter Gemma và Ollama có sẵn cho tùy chọn thủ công.
