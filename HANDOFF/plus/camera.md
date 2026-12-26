# Issue #1 · Độ phủ nền RGB dự phòng

Nhánh `plus/passthrough-p1` từ `ca5cdba7120cd9276bbef2e1a719fec015a8417c`. SHA cần kiểm là HEAD của PR, mốc khôi phục `recovery/plus-camera-i13`. Đề nghị QA #7 xác minh độc lập và nhóm 10 kiểm tia trỏ. Chưa đủ điều kiện hợp nhất.

## Phạm vi

Trên nhánh RGB dự phòng 3DoF, MrCamera đặt mặt ảnh cao cố định 3,2 m cách đầu 3,6 m. Ở chế độ mono 60° cần tối thiểu 2 × 3,6 × tan(30°) ≈ 4,157 m. Với ảnh ngang chưa xoay, mặt cũ chỉ phủ 76,98% chiều cao. Đây là trường hợp tái hiện bằng hình học, chưa đo được tỷ lệ trên HONOR hoặc xác nhận nguồn hình khi lỗi được báo.

- StereoRig đọc hình chiếu và độ lệch của từng mắt. RgbPreviewBounds.cs và .meta mới tính biên đầy đủ ở độ sâu mặt ảnh. MrCamera dùng khung bao căn giữa, giữ tỉ lệ camera và cập nhật khi xoay, lật hoặc đổi kính. Phần ảnh dư ở hai mép đối diện bị cắt. Chế độ này chỉ để xem, không dùng đo khoảng cách hay căn neo.
- Giữ nguyên scene, projection, dấu vết API 0.2, ID Unity và guard. Không thay dữ liệu camera AR, lệnh tay, quang học, dependency hoặc tài nguyên bên ngoài.
- PassthroughController của đường AR giữ góc thật theo nội tại camera. Khi góc nhìn mắt rộng hơn góc camera, có thể còn viền. Không tự phóng hình AR vì tia tay và vật thể có thể lệch. Phải kiểm riêng với góc nhìn, tư thế và ảnh cùng thời điểm.
- RoomBoundary dùng ARPlaneManager. AnchorPlacer dùng ARAnchorManager và đòi WorldAnchorsAvailable. HeadPoseFusion còn phụ thuộc IsArTracking. Hiện không có bằng chứng 6DoF, mặt phẳng hay neo độc lập ARCore trên Android. Khi tắt ARCore, cần nguồn pose có tỷ lệ mét, quan sát mặt phẳng và quản lý vòng đời neo riêng trước khi mở lại các thao tác đó.

## Kiểm thử

- Đã chạy `bash QA/Camera/preview.sh` trên Linux với SDK .NET 8. Mã hình học thực qua 576 tổ hợp số mắt, FOV, tỉ lệ, độ lệch, góc xoay, kích thước và các đầu vào bất hợp lệ. Không chạy Unity trong bài này.
- Chưa chạy 4 ca PassthroughTests mới, Unity 6000.6.8f1, APK hoặc HONOR. Thử với đích lưới không chứa dữ liệu cá nhân, quay khung đầy đủ và ghi trạng thái nguồn ở cả mono và hai mắt. So ảnh trước và sau cho từng chế độ. Kiểm thứ tự cạnh, vòng tròn không méo, tâm không lệch, góc nhìn còn lại và hiện tượng viền ở bốn cạnh. Thử đổi chế độ, tạm dừng, mở lại và thu hồi quyền. Nếu cắt mất phần quan trọng, giữ BLOCKED.
- Tách log “RGB frame” khỏi “Actual AR camera frame received”. Trên nhánh AR kiểm tia trỏ của hai tay với đích cố định và dịch đầu. Kiểm trôi neo và phát hiện mặt phẳng thật. Khi mất nguồn pose, không cho tạo neo. Ghi SHA build, nguồn camera, góc xoay, trạng thái tracking và các lỗi vào #1 và #7.
- Nếu cần hoàn tác, tạo PR revert riêng trên nhánh làm việc. Giữ nguyên mốc gốc, không ghi đè các thay đổi của nhóm khác.
