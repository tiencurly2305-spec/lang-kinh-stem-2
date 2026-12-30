# V26 · Lăng Kính STEM · bàn giao tích hợp

Nhánh codex/v26-integrated dùng nền 61bb9eac5724118484014e3a1c8cd24734f37996. Mốc ghép nguyên trạng 0ac0633a69fc68e2ce88e8c4412e43a90246ba11 có cây 9d2ee0327f070f2cdb43a0c225aa6d73c9793ded. So khớp byte từng tệp với 4 đầu PR. 96 đường dẫn thay đổi riêng biệt.

| PR | Nguồn | Commit |
|---|---|---|
| #38 | Core và camera | 180cb834b09de5041ff4dd5f86c721ba83aded29 |
| #39 | AURA | ce4ac9348db0509bffb31f3e270257599d915b0f |
| #40 | CAST và ứng dụng | f409ba66c3504e6f66b7010def9a4e084f4dae2e |
| #41 | H09 và Hóa/Sinh | 3e2b4df95848205b3a1d8b8cb28d6c83eb768b96 |

## Lỗi khi ghép và thay đổi sau mốc 0ac0633

- QA/Hands/p0_guards.py phát sinh CS1061 do đối tượng giả lập thiếu HasWeb và NavigateWeb. Bổ sung mô phỏng và kiểm cả PDF, Web, điều hướng khi cửa sổ tắt.
- AuraForeground.cs từng đề nghị xác nhận phóng to sau khi mất định vị rồi phục hồi giữa hai lần đọc giọng nói. Tái hiện với 20 ms mô phỏng, chỉ có tiếng gọi và lệnh trong cùng một câu. Kiểm tra mỗi khung hình Unity và giữ dấu mất quyền tới hết lượt. AuraConsole.cs hủy hiệu lực lệnh chờ nếu tay vừa giữ rồi thả vật. Giữ đường hỏi bài. Kiểm tra bằng bash Tools/Gemini/tests/panel.sh với Unity/JNI giả lập. Không cam kết phát hiện biến động ngắn hơn chu kỳ lấy mẫu của ứng dụng.
- Cập nhật ProjectSettings.asset thành 0.14.0-v26-trial, mã Android 28 để tránh hạ phiên bản từ V25.2 mã 27. Giữ package, API 0.2, ID 0–15, khóa U04 và giới hạn build. Chủ máy dùng đúng khóa ký hiện có nếu cập nhật.
- Không thêm thư viện, bộ trọng số giọng nói hoặc gói WebRTC tùy chọn. Không có thay đổi .meta ngoài PR. Các quyền và giấy phép cũ tiếp tục áp dụng.

## Phạm vi kiểm định

Các ca kiểm tra độc lập trên Linux chỉ kiểm mã, dữ liệu và mô phỏng. Xem kết quả theo SHA trong gói ZIP. Cần Unity 6000.6.8f1 có giấy phép và Android Build Support trên Dell để biên dịch, chạy EditMode, PlayMode, StemCheck, StemI13Check, CastV25Audit, MrSmoke và mô phỏng neo. HONOR, SC-G15, cảm biến 1× đang hoạt động, neo 6DoF, hành vi tay thực, độ trễ và loa/mic, LAN ba người xem đều cần thử thật. Giữ V25.3 làm mốc khôi phục. Không xuất APK.
