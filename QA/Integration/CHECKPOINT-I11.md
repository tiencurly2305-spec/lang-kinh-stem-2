# I11 · Phạm vi và kiểm tra tích hợp

Mốc chung `5dd5a22` (I10 0.10.2) và W08 `d2747c7` (0.8.4). Đối chiếu worktree và remote trước khi sửa. Giữ bản W08 đã lưu để đối chứng. Dùng Unity 6000.6.8f1 với Android Build Support. Kiểm thử trong thư mục làm việc ngoài các cây Git.

Codex đã rà diff H09 `94e765b`: chỉ đường nhận khung, chiếu trục camera, hàng đợi ROI, kiểm thử và bàn giao. Replay cho thấy lỗi quá hạn ở mốc cũ và vượt ca hồi quy sau sửa. Rà thêm C# Android/Editor và assembly test bằng Bee/Roslyn từ I10. Tích hợp thành commit nhánh Codex, không hợp nhất `main`. Đổi phiên bản checkpoint thử thành **0.10.3, code 16**. Application ID vẫn là `vn.langkinhstem.mr01.i10.integrated`, APK vẫn Development IL2CPP ARM64.

## Mức kiểm chứng

- W08 và I10 dùng 6DoF ARCore trong chế độ phù hợp, có đường 3DoF. Kiểm tra trạng thái trong build; cần HONOR cho camera thật, mất dấu dài, góc nhìn và dịch chuyển.
- Luồng thẻ AURA có lời giải cục bộ trong `AuraCards`. Bảng 16 chủ đề/câu hỏi khớp relay qua đối chiếu tĩnh. API phân phối lệnh loopback thử 16 chủ đề bằng Unity giả lập và từ chối lệnh ngoài danh sách. Unity phân phối qua `DemoManager` và `AuraExecute`; cầu nối trực tuyến phục vụ truy vấn văn bản. Chưa nghiệm thu nhập lệnh giọng nói Việt trực tiếp ngoại tuyến trên điện thoại. Giọng nói trong công cụ laptop cũ dùng SpeechRecognition của trình duyệt.
- Relay P09 đã được Business 01 chạy thật trên Windows loopback, nhận JPEG mô phỏng, kiểm tra giới hạn ba viewer, phục hồi sau mất khung và thu hồi phòng. `Tools/Cast/LAN.md` mô tả cấu hình chứng chỉ/IP. Danh tính LAN cục bộ cần được provision riêng cho APK thử P09; không đưa file identity của Dell vào Git.
- Lát cắt Trái tim của Gemini giữ ở nhánh tài nguyên riêng. Sơ đồ gốc 14 phần được kiểm tra tĩnh, chưa gắn vào scene hoặc dùng thay asset khoa học W08.

Chạy thử cold start, ra/vào lại app, camera/tay, Wi-Fi LAN, AURA qua laptop, mất laptop và hoạt động lâu trên thiết bị khi HONOR có mặt. Ghi rõ log thật, replay và trường hợp chưa thử.
