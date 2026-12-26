# API 0.2 · hợp đồng đang dùng
Mã nguồn ca5cdba và QA/Hands/MATRIX-28.csv là chuẩn hiện hành. Tên tệp dưới đây tính từ Assets/_Project/Scripts nếu không ghi đường dẫn. Không áp dụng Bridge.V1 từ gói cục bộ cũ.

|Kênh|Kiểu hoặc điểm nối|Điều kiện giao tiếp|
|---|---|---|
|Hai tay|Hands/AuraHands/Contract.cs, IPlus, ICapturedHit|Intent gồm session, seq, timestampMs, hand, targetId, kind, phase và mode. 01 Enter đến 28 Restore. Giữ đích đến End hoặc Cancel|
|AURA|Demos/AuraBridge.cs, AuraCards, Tools/Gemini/relay.py|16 ID 0–15. HTTPS POST /ask, UTF-8 với chủ đề có sẵn, xác thực phiên và pin. Core kiểm tra ngữ cảnh, xác nhận và ACK trước thao tác|
|Giao diện nổi|Demos/BiologyLesson.I13.cs, I13Panel, MrHome.I13Navigation.cs|Giữ ID binding, kiểm callback khi mở/đóng và quay lại|
|Vật thể|Demos/I10HandHost.cs, Hit, Ability|Phân quyền theo hit UI và World. Chỉ sửa đích còn Alive|
|Vật lý|Hands/CubePhysics.cs, Demos/I13Solution.cs|Dừng thao tác khi mất quyền giữ. Bảo toàn thể tích và thành phần trong mô phỏng|
|Bài học|LessonPanel, Hands/AuraHands/LessonGate.cs|Kiểm bước, đích và phiên. Không tái phát lệnh cũ|
|Model|Demos/I13Prefab.cs|Get và Data dùng khóa Resources/I13, GUID .meta bất biến, hash theo DESIGN-SYSTEM|
|Passthrough|Stereo/PassthroughController.cs, CameraClock.cs|Ghép khung với pose tại lúc lấy mẫu, giữ crop và hướng ảnh|
|Không gian|IHeadPoseProvider, ArPoseSource, PlacementSurface, AnchorPlacer|Chỉ tạo neo khi có mặt phẳng và pose hợp lệ. Báo mất dấu rõ ràng|
|Cast|Demos/I10Classroom.cs, II10Classroom|StartPreview, ExcludePreview, Share(code), Stop. Không gửi khi chưa ghép|
|Quang học|Stereo/ViewerParams.cs, LensDistortion, StereoRig|Chỉ thay profile sau đo G13 thật. Kiểm cả hai mắt|

World Unity tính theo mét, X phải, Y lên, Z trước, quaternion xyzw. UV ảnh chuẩn hóa, gốc trái trên khi ảnh đứng chưa phản chiếu. Dùng ImageMap.Crop và Projection.RayFromUv với nội tại theo pixel của cùng khung. Góc Intent tính bằng radian khi Projection.Rotation sử dụng. Không dùng relativeDepth làm mét. Đổi đồng hồ camera qua CameraClock, không trộn thời gian tường với timestampMs đơn điệu. FrameSeq và thời gian tăng nghiêm ngặt mỗi phiên, nhiều Intent có thể cùng timestamp nhưng khác seq. Stop trước đổi phiên. Ánh xạ mới hoặc API phá tương thích cần adapter song song và kiểm thử hai phía.
MockHost trong TESTS/Hands.cs thực thi IPlus để kiểm tra phiên không có đích. Test AURA ở Tools/Gemini dùng mock nhà cung cấp. Test Go trong Tools/Cast/relay chạy loopback.
