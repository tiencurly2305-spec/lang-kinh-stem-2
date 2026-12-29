# AURA 0.2 cho Desktop của Business 08

- Mã module `9bd53316ef3fb00a90570499622ca11d5d3aef2b`. Base CAST portable `4aa94a71115749508197d07019e4ca9eb9152a04`. Đã chạy Go integration và relay từ Business 08 `d1f1f8f3ec0f606b3f075d81ae5c02aff59e707d`.
- Tiến trình Python portable dùng một launcher, có start, status, stop và shutdown qua pipe. Giữ đường gọi env/TLS của Desktop hiện hành. AURA chỉ bật sau khi launcher chấp nhận quyền. Phần xử lý AI chạy trên laptop. Kính vẫn dùng thẻ/448 clip khi mất mạng.
- Business 08 lấy thư mục `Tools/Gemini` trong ZIP đặt cạnh `LangKinh-STEM-Desktop.exe` và `runtime`. Cập nhật allowlist `AURA`/manifest trong `Build-Desktop.py` bằng `git_blob` của gói. `offline-cards.json` có nguồn từ `AURA-Local/cards.json`, đặt cạnh `relay.py`. Có thể giữ cách gọi launcher hiện có và dùng pipe khi cần health chi tiết. Xem [hợp đồng launcher](../../Tools/Gemini/DESKTOP-HOST.md).
- Kiểm thử Linux loopback 1080p30 tổng hợp với laptop + 3 luồng xem. Sau khi nạp trước model cho phép đo, Qwen3 0.6B trả trong 2,769 giây, Gemma 3 1B trong 7,612 giây. Tốc độ thấp nhất là 29,75 FPS, p95 gửi đến poll cao nhất là 20,29 ms. Stop AURA không ngắt CAST. Cả hai model chạy thật qua Ollama với giới hạn sản phẩm 8 giây. Lượt 4 luồng từng xuống 28,42 FPS; module hiện cấp 2 luồng CPU cho suy luận.
- Tiếp nhận trên Windows 10/11 với ZIP đã giải nén, khởi động bằng một EXE. Kiểm cài Ollama có chủ ý, model thiếu, đổi mạng, ghép từ kính, mic và loa HONOR, WebRTC/JPEG, 3 điện thoại xem thật và tải CPU/GPU/RAM/nhiệt Dell. Windows x64 cross-build đã qua. Windows native trên module này, Dell/HONOR, GPU thật, Gemma 4 26B API và APK NOT RUN.

[Log kiểm thử](AURA-Desktop-tests.txt)
