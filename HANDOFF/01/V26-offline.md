# 01 · AURA và Tiếng Anh · V26 · #2 và #19

Nhánh business01/v26-aura, PR #39 từ 61bb9ea. Lấy commit có tệp này để thử gói đầy đủ. Phần hội thoại cơ bản đã tách tại f8fe5d6. Giữ release V25.3, API 0.2, Unity 0–15, U04 khóa, H09 và 448 Ogg. HOLD APK.

| Đường dẫn | Thay đổi |
|---|---|
| Assets/_Project/Scripts/Demos/Aura* | Vòng hội thoại, chặn lệnh cũ, luyện Anh–Việt, chờ xác nhận, Qwen chỉ trả lời. Meta mới duy nhất cho AuraTutor.cs. |
| Assets/Plugins/Android/AuraSpeech.java | Dò pack tùy chọn, giữ fallback dịch vụ offline nếu có. |
| Tools/Gemini/v26 | Java, C++, kiểm JNI, build AAR nội bộ, pin mô hình và giấy phép. README.md có lệnh chạy. |
| Tools/Gemini/tests | Foreground thật trong host giả Unity/JNI, lệnh, phát lại, quyền, nhiệt và scope. |

## Bằng chứng trên Linux 30/12/2026

Xem V26-host.txt. Mọi câu dùng cho thử âm thanh là dữ liệu kiểm thử tự soạn.

- PASS 448/448 giải mã PCM, kiểm hash và 3 profile panel. Profile thứ tư đi qua Update của AuraForeground và AuraConsole, 20 lượt liên tục với transcript giả, xác nhận phủ định, chặn tay bận, thu hồi mic, đổi ngôn ngữ và giảm tải. Không suy ra đã nghe nói được trên điện thoại.
- PASS biên dịch Java, C++ ARM64 NDK r27c, AAR thử nghiệm kiểm chỉ mục 370 tệp, ELF 16 KiB và ký hiệu JNI. Chạy lớp Java trong AAR với JNI Linux, AudioRecord và AudioTrack giả, dịch vụ hệ thống tắt. Mic chưa mở khi chưa cấp quyền, dừng khi thu hồi. Bản lạnh có thể cần chờ lượt kế do khởi tạo mô hình.
- PASS 3 câu thử Qwen3 1.7B Q4_K_M thực trên CPU x64 và hủy. Chưa đánh giá độ đúng ngoài 3 mẫu. Chỉ dùng sau lệnh và thẻ, một câu có chủ đề. Hạn 8 giây rồi dùng thẻ. Không chạy hai LLM trên điện thoại.
- FAIL độ chính xác nhận dạng giọng tổng hợp. 18/30 lệnh ngắn. Ba lượt có “Xin chào trợ lý” đạt 68/90. Bộ diễn đạt khác có “giúp tôi”, “mở video”, “mở tài liệu” đạt 25/30. Tổng 111/150 đề xuất đúng, 39 không khớp, 0 đề xuất nhầm trên các câu thử đó. Tên AURA, từ ngắn và tên cơ quan dễ sai. Không nới điều kiện bằng đoán từ. 12/20 transcript câu rời khớp nguyên văn. Không dùng ngưỡng này để công nhận hội thoại trên thiết bị.
- NOT RUN Editor Unity, Android ARM64 thực, mic/loa HONOR, tần suất gọi nhầm trong lớp, nói chen khi phát, p95 tới loa, đo nhiệt 30 phút với camera/6DoF/hai tay/CAST và Gemma thật. Cần Codex kiểm trên bản hợp nhất. Có 4 ca Go bỏ qua do thiếu runtime Windows và cảnh báo VolumeProfile của nền cần Editor.
- Không cấp quyền Accessibility. Không có trọng số hay AAR trong Git/ZIP. Chưa xác nhận quyền phân phối giọng Piper/Lessac và toàn bộ phụ thuộc native. Không đưa gói thử vào bản phát hành. Quy trình tạo gói từ nguồn đã được phép, lựa chọn chỉ giọng nói hoặc có Qwen và hướng dẫn kiểm HONOR nằm ở Tools/Gemini/v26/README.md.
