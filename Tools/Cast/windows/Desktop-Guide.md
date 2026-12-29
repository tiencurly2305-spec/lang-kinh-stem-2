# Lăng Kính STEM Desktop 2.0 — C08.15 thử nghiệm
**Windows 10/11 x64.** Giải nén toàn bộ ZIP, mở LangKinh-STEM-Desktop.exe (hoặc Khoi-Dong.bat). Không cần cài Go/Python; trình duyệt Edge/Chrome là bảng điều khiển của cùng EXE. Không tải model ngầm. EXE chưa ký; tuân thủ IT, không tắt bảo mật.

- Lần đầu dùng kính trên Wi-Fi/hotspot riêng, cấu hình TLS bằng Cau-Hinh-WiFi.bat theo LAN.md; dùng cert và pin đã được IT/kính xác minh. Bản desktop chỉ nghe LAN khi kiểm tra được card Wi-Fi Private và TLS; nếu không, chạy nội bộ. Không mở cổng Internet.
- Bấm Chuẩn bị ghép kính, chọn WebRTC hoặc JPEG. Mã một lần và địa chỉ hiện ở Đổi nguồn. Với adapter kính mới, kính gửi yêu cầu, laptop xác nhận/từ chối và chọn quyền AURA. Adapter Unity chưa được cập nhật trong nhánh desktop này. Kính cũ: chọn Cho phép ghép mã thủ công rồi nhập mã trên kính, chỉ CAST; không tự cấp AURA.
- Khi nguồn đã ghép, người đeo vẫn phải bật chia sẻ phạm vi bài học đã duyệt. Tạo QR HTTPS view-only cho tối đa 3 điện thoại ngoài laptop; không đưa QR/mã ghép vào báo cáo. Có thể ngắt riêng/tất cả. Đổi phòng/phiên cần đồng ý lại.
- AURA sử dụng host Business01 API 0.2 (TLS :8788/ask, Bearer và chủ đề học liệu cố định). Chọn thẻ offline, Gemma 3 1B, Qwen3 0.6B hoặc Qwen3 4B đã cài; Ollama chỉ localhost, không tải ngầm. AURA chỉ cấp quyền khi đúng worker và phiên TLS đã Ready. Model chưa cài/xác minh được thì chuyển sang thẻ offline. AURA off hoặc provider thiếu/timeout không chặn CAST. Dừng AURA thu hồi quyền; muốn bật lại, ghép phiên mới. Bản desktop không gửi mic/camera, không thực thi lệnh từ model.
- Tắt hệ thống dừng relay và host AURA do ứng dụng khởi tạo; không dừng Ollama do người dùng chạy riêng. Link xem hết hiệu lực.
- 2K/QHD chỉ là mục tiêu thích ứng khi nguồn, thiết bị và mạng đáp ứng; xem thông số thực, không suy diễn từ hình mẫu. Cấm ghi hình/lưu video. Chỉ xuất số liệu kỹ thuật CSV.
- Test CI localhost và nguồn mô phỏng, không phải nghiệm thu Dell/HONOR, browser decoding, 5 phòng hoặc model thật. HOLD APK.

## Hợp đồng bổ sung dành cho Grap/Gemini/01
Trên cùng relay CAST HTTPS, POST JSON + X-P09: 1.
1. /desktop/request {"code":"mã ghép", "aura":true/false}; phản hồi request (opaque, 60s). Mã bị tiêu thụ. Không gửi tên, mic, camera.
2. Host loopback (room host X-Cast) /desktop/decision {"id":request,"decision":"accept"/"reject","model":"off"/"gemma3:1b"/"qwen3:0.6b"/"qwen3:4b","aura":true/false}.
3. Kính /desktop/poll với X-Cast: request, body {}; pending/rejected/accepted. accepted chỉ trả token nguồn CAST, mode, auraRequested và auraState; chỉ cấp token CAST một lần. Nếu mất ACK, hết hạn hoặc đổi phòng, yêu cầu mã mới.
4. Nếu auraRequested=true và người đeo đồng ý, POST /desktop/aura-status, X-Cast: token nguồn, body {}. Trạng thái pending/starting/ready/failed/stopped, generation. Chỉ ready mới có auraOrigin/auraToken. Bỏ kết quả generation cũ; xóa token khi stopped/failed/revoke/đổi phiên. Dùng AuraBridge.ConfigureLan sau opt-in + pin :8788; topic UTF-8 /ask giữ nguyên. Không coi model là quyền điều khiển. Tiếp tục CAST độc lập khi worker AURA lỗi.
5. Kính cũ /pair chỉ khi host cấp quyền thủ công; không cấp AURA. Discovery tự động và Unity adapter/kiểm thiết bị còn NOT RUN. Internet/4G khác mạng cần relay được cấp phép và tích hợp riêng; hiện không mở cổng public.
