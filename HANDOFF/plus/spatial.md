# Issue #1 · Thử nghiệm neo bằng mốc phẳng độc lập ARCore

Nhánh `plus/spatial-p1` từ `ca5cdba7120cd9276bbef2e1a719fec015a8417c`, tag khôi phục cục bộ `recovery/plus-spatial-i13`. Giữ API 0.2. Chỉ thêm Tools/SpatialProbe và bản ghi này. Có thể hoàn tác bằng revert riêng commit.

## Ranh giới
Trong mã I13, HeadPoseFusion.PoseProvider luôn lấy m_ArPose. ArPoseSource dùng AR Foundation. AnchorPlacer cần ARPlane, ARAnchorManager và WorldAnchorsAvailable. Fallback 3DoF chưa cung cấp vị trí. Bộ đo này xử lý ảnh trên máy tính để thử một đường khác trước khi đề xuất thay đổi Unity.

Dán cố định một mốc vuông ArUco 4x4_50 ID 17 lên bàn phẳng. Dùng nội tại và biến dạng đã hiệu chuẩn đúng camera, kích thước, tiêu cự, hướng và crop. SolvePnP IPPE suy ra vị trí và hướng camera theo cạnh vật lý của mốc. Neo giới hạn trong hình vuông. Khi mốc di chuyển, hệ tọa độ đi theo mốc. Không suy ra phương trọng lực, không phát hiện mặt phẳng chưa đánh dấu, không duy trì neo khi mất mốc. Không nối thẳng vào SpatialPoseSample vốn yêu cầu hệ quy chiếu đã căn trọng lực.

## Chạy ngoại tuyến trên máy kiểm định
Trong Tools/SpatialProbe dùng Python 3.11 và môi trường ảo riêng. Thư viện từ PyPI, opencv-python-headless 4.12.0.88 (gói wrapper MIT, OpenCV Apache-2.0) cung cấp ArUco và IPPE. NumPy 2.2.6 (BSD-3-Clause) dùng cho ma trận. Không thêm package Unity.

    python -m pip install -r requirements.txt
    python -B test_probe.py -v
    python probe.py --marker marker.png
    python probe.py --calibration camera.json < frames.jsonl > poses.jsonl

In nguyên ảnh PNG với vùng trắng, đo cạnh ngoài **phần đen** bằng mét. camera.json là object JSON gồm width, height theo pixel, fx, fy, cx, cy theo pixel, distortion là mảng OpenCV [k1,k2,p1,p2,k3], side_m là số đo vừa thu. Không lấy thông số từ test. Dùng ảnh thô không lật, không tự xoay EXIF. Chạy bằng Bash hoặc cmd với tệp cục bộ đáng tin. Không commit ảnh, tệp đo hay dữ liệu lớp học.

Mỗi dòng frames.jsonl là một khung như `{"path":"frame_003.png","timestamp_ms":99,"pick_px":[430,315]}`. Thời điểm đơn điệu tính bằng ms từ lúc chụp. Chỉ gửi pick_px khi muốn đặt điểm mới sau hai khung làm nóng. Pixel tính từ trái trên. Đọc valid từng dòng. Khi false, ẩn neo ngay. Hai khung đầu chưa có pose. Mốc mất hoặc trùng, pose nhảy, khung quá hạn, điểm ngoài mốc và kết quả mơ hồ sẽ xóa neo và yêu cầu chọn lại. Khi true, camera_m và anchor_m tính bằng mét, camera_to_board_unity là ma trận 3×3 theo hàng. Trục cục bộ X hướng phải, Y pháp tuyến ra khỏi mặt in, Z về cạnh trên. anchor_px là điểm chiếu lại. Chỉ số reprojection_rms_px đo dư sai bốn góc trên cùng ảnh, không phải độ trôi đo độc lập.

## Bằng chứng và điểm chặn
8/8 kiểm tra ảnh tổng hợp đạt trên Linux, gồm chiếu lại sau tịnh tiến, mất mốc, thứ tự và khoảng trống thời gian, góc nhìn mơ hồ, bước nhảy, điểm ngoài biên, hiệu chuẩn sai và trùng mã. Các ngưỡng 60 px cạnh, RMS 1,5 px, chênh hai nghiệm 0,5 px, 120 ms và mức nhảy là tham số thử. Chưa chạy Unity, Android hay ảnh thật. Chưa đạt nghiệm thu #1.

QA #7 dùng kính HONOR với ARCore tắt, khóa zoom, quay mốc cố định và đánh dấu điểm đối chứng độc lập. Đo sai lệch pixel giữa điểm đối chứng và anchor_px ở các góc nhìn, độ trôi khi đứng yên, tỷ lệ khung bị loại và thời gian mất/phục hồi. Che và dời mốc để ghi giới hạn. Trước khi nối runtime phải xác thực đồng hồ camera, ánh xạ trục và trọng lực, sai số neo thực, chi phí xử lý và chính sách mất dấu. Cần đường tracking riêng cho môi trường không có mốc.
