# Benchmark HONOR sau khi có máy

## Chuẩn bị trên Dell

Ghi commit, APK và SHA-256, phiên bản MagicOS, cấu hình Wi-Fi và nhóm chạy. Tách phép thử W08 0.8.4 và I10, chọn đúng tên package xuất từ `aapt dump badging`. Lưu log riêng ngoài Git, bỏ serial, mã phòng, token, ảnh camera và dữ liệu cá nhân trước khi bàn giao.

Lượt kiểm tra statically thực hiện với `aapt dump badging <apk>`, thêm `aapt dump xmltree <apk> AndroidManifest.xml` để rà metadata ARCore và chính sách quyền. ADB chỉ dùng gỡ lỗi. Khi có thiết bị, dùng `adb devices -l` trên Dell, chỉ chọn đúng máy đã cấp quyền và giữ nội dung serial ngoài báo cáo.

Chạy lại phép thử P09 loopback trên Windows bằng Python 3.9 và fixture JPEG màu tự tạo. Từ thư mục `Lang-Kinh-STEM`, chạy PowerShell sau.

```powershell
Add-Type -AssemblyName System.Drawing
$jpeg = Join-Path $env:TEMP ('I11-P09-' + [guid]::NewGuid().ToString('N') + '.jpg')
$b = [Drawing.Bitmap]::new(16,9)
$g = [Drawing.Graphics]::FromImage($b)
try {
    $g.Clear([Drawing.Color]::DarkRed)
    $b.Save($jpeg,[Drawing.Imaging.ImageFormat]::Jpeg)
} finally {
    $g.Dispose()
    $b.Dispose()
}
python -B -X utf8 '01-Unity/STEM-Collaboration/Business01/QA/Platform/p09_loopback_smoke.py' '01-Unity/I10-HONOR/Cast/windows/P09-Cast.exe' '01-Unity/STEM-Collaboration/Codex' $jpeg
```

## Ma trận thiết bị thật

| Ca | Thực hiện sau khi máy có mặt | Ghi thực tế |
| --- | --- | --- |
| Quyền camera | Cold start, từ chối, lặp với cấp quyền, vào nền rồi quay lại | Có khung RGB thật, thời gian nhận ảnh, nguồn camera và lỗi. |
| Theo dõi | Giữ yên, di chuyển theo mốc, che camera 14 giây, mở lại | Mốc 6DoF→3DoF→phục hồi, camera còn chạy, giật và trôi. |
| Hoạt động độc lập | Tắt relay Dell và Wi-Fi, vào bài Trái tim, xem lời giải, quay về Home, mở lại app | Nội dung cục bộ và khởi động/thoát. Bấm AURA trực tuyến để xem trạng thái khi laptop vắng. |
| Phát trực tiếp | Dùng I10 với relay P09 đã provision TLS, nhìn bản xem trước, ghép mã, nhận kết nối từ Dell và thiết bị xem thứ hai | Kích thước thật, codec, dòng hình mono, độ rõ chữ, fps, giật khung. |
| Rút USB | Giữ Wi-Fi, rút USB khi hai viewer đang xem | Luồng và thao tác cốt lõi tiếp tục. Chụp số liệu đã lọc qua UI/laptop. |
| Nối lại | Tắt Wi-Fi ngắn rồi bật; mô phỏng rớt dài trên 25 giây ở nguồn; nối lại hoặc tạo phòng mới | Thời điểm ảnh cũ biến mất, thời gian lên lại hình, khi nào cần mã mới. |
| Tải nhiều viewer | Lần lượt một, hai, ba viewer; thử viewer thứ tư khi relay để mặc định | Số người nhận được hình, fps, bản ghi giới hạn. |
| Nhiệt và độ trễ | Đo 10 và 30 phút ở các cấu hình có/không phát. Dùng hai màn hình chung khung có đồng hồ hoặc nguồn nháy để đo độ trễ đầu-cuối | Nhiệt độ pin, trạng thái thermal, FPS render, FPS nhận, frame drop, trễ p50/p95. Chỉ tính số liệu có mốc đo. |

Phân loại **THIẾT BỊ THẬT**, **MÔ PHỎNG**, **CHƯA THỬ** hoặc **BỊ CHẶN** theo từng hàng. USB không được tính là một phần của đường truyền vận hành.
