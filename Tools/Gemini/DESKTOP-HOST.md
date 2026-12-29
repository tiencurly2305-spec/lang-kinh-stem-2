# AURA 0.2 cho LangKinh-STEM-Desktop.exe

Business 08 giữ EXE, pairing và UI. Bundle AURA đặt cạnh EXE trong `Tools/Gemini/` gồm `relay.py`, `aura_router.py`, `gemma_cloud.py`, `desktop_host.py`, `cards.json`, `offline-cards.json` và `manifest.json`. Trong đó `offline-cards.json` là bản sao nguyên vẹn của `AURA-Local/cards.json`. Bộ nạp đối chiếu toàn bộ 16 chủ đề và câu hỏi giữa hai danh mục. Dùng CPython 3.12 x64 portable của bộ đóng gói 08, có SSL và SQLite. Không cài gói Python, tải model, mở terminal hoặc mở AURA riêng.

## Launcher 08 hiện tại

Giữ lệnh hiện có `runtime/python.exe -E -s -B Tools/Gemini/relay.py`. Truyền năm giá trị vào môi trường của tiến trình con theo cơ chế đang có: `AURA_IP`, `AURA_CERT`, `AURA_TLS_KEY`, `AURA_SESSION`, `AURA_OLLAMA_MODEL`. Dùng đường dẫn tuyệt đối và token AURA sinh mới sau ghép được duyệt. `off` chọn thẻ. UI dùng readiness TLS đã có. Giữ startup và dừng AURA của EXE hiện tại. Khi cập nhật allowlist build, lấy hash blob mới từ module đã bàn giao và copy thêm `gemma_cloud.py`, `desktop_host.py`, `manifest.json` và danh mục offline cạnh `relay.py`.

## Điều khiển qua pipe riêng phiên bản 1

Có thể gọi `runtime/python.exe -I -B Tools/Gemini/desktop_host.py` ẩn console. Mở stdin/stdout riêng, không đi qua shell hoặc ghi dòng lệnh cấu hình. Đọc stdout bất đồng bộ. Dòng đầu là `ready` ở trạng thái `idle`. Mỗi yêu cầu có `id` số nguyên và `op`. Mỗi phản hồi có cùng `id`, `ok`, trạng thái và mã lỗi nếu có.

| op | Tham số | Hành vi |
| --- | --- | --- |
| `start` | `approved=true`, `listen_ip`, `certificate`, `tls_key`, `session`, `provider`, tùy chọn `model` | Chỉ gửi sau khi người dùng chấp nhận ghép và cấp quyền AURA. Lắng nghe TLS trên IP đã xác minh, cổng 8788. |
| `status` |  | Trả trạng thái hiện tại và nguồn phản hồi cuối. Không gọi model. |
| `stop` |  | Thu hồi bearer, dừng listener. Phản hồi đến sau khi thu hồi bị bỏ. |
| `shutdown` |  | Dừng và thoát. Đóng stdin cũng dừng tiến trình. |

`provider` là `cards`, `ollama` hoặc `gemma26b`. `session` chấp nhận bearer base64url riêng 32–128 ký tự do launcher tạo. Khi đổi model, IP hoặc cấp quyền lại, gửi `stop`, sinh bearer mới rồi `start`. Khởi động thất bại trả `start_failed` và để CAST tiếp tục. Launcher kiểm TLS theo pin/cert đã ghép trước khi báo sẵn sàng, theo dõi tiến trình con và đặt hạn chờ dừng. Nếu tiến trình lỗi hoặc quá hạn, chỉ dừng tiến trình AURA do launcher sở hữu. Giới hạn chờ và thao tác pipe chạy ngoài luồng giao diện và khóa dữ liệu CAST.

`status` trả `api=0.2`, `control=1`, `build` (SHA trong manifest), `state`, `port`, `provider`, `model`, `cpu_threads`, `ollama`, `gemma`, `last_source`. Ollama báo `checking`, `ready`, `model_missing`, `model_too_large`, `unavailable` hoặc `disabled`. `gemma=configured` nghĩa là phiên có cấu hình, chưa chứng minh provider trả lời. Không ghi token, khóa và nội dung lời nói.

## Tài nguyên và offline

- Ollama đã cài nối loopback. Launcher cho chọn model cài có chủ ý, ví dụ Qwen hoặc Gemma local. Ollama chọn CPU/GPU theo driver đã cài. AURA giới hạn tối đa một lượt suy luận, hai luồng CPU mỗi lượt, context 1024 token, model local có dung lượng blob được báo tối đa 4 GiB và timeout Ollama 8 giây. Mức 4 GiB là giới hạn kích thước model, không phải cam kết RAM thực tế.
- Gemma 4 26B qua cloud cần operator bật chế độ Đại học 18+, LAN tin cậy và cung cấp `AURA_GEMMA_API_KEY` cho riêng tiến trình con. Với pipe, cần thêm `university18Plus=true` và `trustedLan=true`; launcher chỉ đặt sau khi kiểm điều kiện thật. Phiên thiếu điều kiện rơi về Ollama rồi thẻ. Cấu hình Desktop mặc định dùng thẻ.
- Kính giữ `POST /ask`, các ID 0–15 và xác thực TLS/pin. Dữ liệu chỉ là tên chủ đề đã có trong danh mục. Mất LAN dùng thẻ và 448 đoạn tiếng Việt trên kính. Không chuyển camera, mic, tracking hoặc dựng hình sang mô-đun này.

## Tái chạy phần module

Dùng `Tools/Gemini/tests/desktop_parallel.py --cast <đường-dẫn-relay> --worker <bundle>/Tools/Gemini/desktop_host.py`. Có thể chỉ định `--python <runtime/python.exe>` và một tag local đã cài qua `--model`. Thêm `--require-provider` khi cần xác minh kết quả suy luận thật ngay trong timeout sản phẩm. Công cụ kiểm cần Python, FFmpeg và OpenSSL. Video sinh tổng hợp trong RAM. Ghi FPS đọc khung và thời gian gửi tới lúc poll trên loopback, không phải độ trễ phát hình trên HONOR.
