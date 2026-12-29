# Nghiên cứu VIO/SLAM thay thế ARCore cho HONOR Magic6 Pro (Nhánh thử nghiệm riêng)

- **Thiết bị mục tiêu:** HONOR Magic6 Pro (Snapdragon 8 Gen 3, màn OLED 6.8" 19.5:9, cảm biến chính sau 1× 50MP OmniVision OVH9000 `1/1.3"`).
- **Nguyên tắc ổn định P0 hiện tại:** Nền tảng tích hợp (`grap/v25.1-full-integration-trial` / `grap/v25.1-core-p0`) **giữ nguyên 3DoF trung thực** khi không có ARCore (`SpatialTrackingPhase.Fallback3Dof`), vật thể ảo cả 5 phòng đứng cố định trong không gian thế giới/sân khấu (không gắn vào camera đầu), tương tác hai tay H09 qua hình chiếu RGB đồng bộ 1×, **tuyệt đối không tuyên bố 6DoF thật khi chỉ có IMU hoặc giả lập dịch chuyển**.

## 1. Phân tích kỹ thuật các hướng VIO/SLAM thay thế ARCore

| Giải pháp | Nguồn cảm biến yêu cầu | Ngân sách CPU/GPU trên SD 8 Gen 3 | Ưu điểm | Rủi ro & Rào cản cho V25.1 |
| :--- | :--- | :--- | :--- | :--- |
| **A. Monocular VIO chặt (OpenVINS / VINS-Mono C++ NDK)** | Camera2 YUV_420_888 `640×480@30fps` (`SENSOR_TIMESTAMP_SOURCE_REALTIME`) + `TYPE_GYROSCOPE_UNCALIBRATED` / `TYPE_ACCELEROMETER_UNCALIBRATED` `200–400 Hz` | ~1.5 nhân CPU Kryo (~18–24% tải một cụm), 0 GPU | Sai số tỉ lệ thực (metric scale) hội tụ sau 1.5–2 s dịch chuyển đầu; không cần ToF/ARCore | Cần hiệu chuẩn ngoại tham camera-IMU (`T_cam_imu`, lệch thời gian `td`) riêng trên máy HONOR thật; nếu người dùng đứng yên chỉ xoay cổ khi khởi động thì scale chưa quan sát được (unobservable scale). |
| **B. HONOR MagicOS AREngine / HMS AR Engine Bridge** | Dịch vụ SLAM gốc của HONOR/HMS (nếu ROM nội địa/quốc tế cài sẵn `com.hihonor.arengine.service`) | Thấp (chạy trên DSP/Hexagon của hãng) | Cấp sẵn 6DoF pose + Horizontal Plane + Anchor tương đương ARCore | Phụ thuộc ROM MagicOS thực tế trên máy thi đấu; không thể giả định có sẵn nếu chưa kiểm tra `PackageManager` trên thiết bị thật. |
| **C. Planar Homography + IMU Aid (Neo bàn tương đối)** | Đặc trưng góc bàn/sàn (FAST/ORB + LK optical flow) + chiều cao mắt giả định `h_eye` + con quay hồi chuyển | Rất nhẹ (< 4 ms/frame CPU) | Giữ bàn Hóa / khay Sinh bám mặt bàn cục bộ khi cúi nhẹ mà không cần SLAM toàn phòng | Không phải 6DoF toàn cục: khi mặt bàn bị tay che khuất gần hoặc thiếu vân bề mặt sẽ trượt; bắt buộc chỉ được gắn nhãn `3DoF+ Planar Lock`, không được báo `6DoF`. |

## 2. Kiến trúc cô lập trên nhánh thử nghiệm `grap/exp-honor-vio-slam-spike`

1. **Tách biệt hoàn toàn khỏi nhánh P0 thi đấu:**
   - Giao diện `IExternalSixDofPoseProvider` nằm dưới cờ biên dịch `#if EXP_HONOR_VIO_SPIKE` trên nhánh riêng `grap/exp-honor-vio-slam-spike`.
   - Chỉ khi provider trả về `HasMetricScaleConfirmed == true`, `PositionCovarianceMeters < 0.03f`, và đồng hồ phần cứng `SENSOR_TIMESTAMP` đồng bộ với IMU `< 2 ms`, `SpatialPoseHealth` mới được phép chuyển từ `Fallback3Dof` sang `Tracking6Dof`.
2. **Không tranh chấp Camera với H09 Hand Tracking:**
   - Trên Android Camera2, một thiết bị vật lý 1× chỉ mở được bởi **một** `CameraDevice` tại một thời điểm. Do đó nhánh VIO bắt buộc phải dùng chung một `CameraCaptureSession` NDK duy nhất cấp đồng thời 2 luồng từ cùng cảm biến chính 1× 50MP:
     - Luồng 1: `1440×1080` RGB/oes texture cho hiển thị Stereo SC-G15 & H09 2-tay.
     - Luồng 2: `640×480` Y8 (luma plane từ `YUV_420_888`) cho bộ theo dõi đặc trưng KLT của OpenVINS.
   - Tuyệt đối không mở `WebCamTexture` song song với NDK `ACameraManager`.
3. **Tiêu chuẩn mở khóa sang nhánh chính (Gate):**
   - Thử trực tiếp trên máy HONOR Magic6 Pro thật trong phòng chuẩn có mốc thước: sai số trôi $< 3\text{ cm} / 60\text{ s}$, giữ $\ge 45\text{ FPS}$ khi bật đồng thời 2 tay H09 + AURA giọng nói, nhiệt độ pin $< 41^\circ\text{C}$ sau 10 phút. Khi chưa qua gate thiết bị thật này, nhánh chính giữ nguyên 3DoF ổn định.
