# Business 10 · PR #17 · #3 · API 0.2

Mã 5dae77eda9951c5633bd01844a46288851166bc3, checkpoint trước 3865806. Kéo dùng một MrWindowDrag và I10HandHost cho các luồng vừa bổ sung. Cửa sổ ghim của MR-01 vẫn theo cờ hiện hành. Cần Gemini đối chiếu vùng nắm trên prefab mới và định danh hai góc cho 26.

Bàn Hóa giữ Rigidbody kinematic khi kéo, chỉ bật động lực học khi nhận Release/Drop từ cùng bên, đích và frame đã kết thúc capture. Mất dấu, Cancel hoặc chuyển sang hai tay không kích hoạt rơi. Chỉ đăng ký dụng cụ hoặc cốc có collider động hợp lệ. Rót ngắt khi cốc nghiêng quá giới hạn hoặc input trực tiếp giành quyền.

Sinh học dùng Separate/Assemble với hai bộ phận sống cùng owner và socket nhóm; tái sử dụng trạng thái tách lớp và vị trí lắp gốc. Socket này là nhóm lớp của bài Sinh học. Socket vật lý Grap cần adapter riêng theo prefab.

Mô phỏng 55/55, 28/28 mã MATRIX-28 phát từ landmark, 4/4 AURA focus trên cây APK thử. Bổ sung NUnit gravity/collision cho Unity, chưa chạy. Chưa nghiệm thu MATRIX-28 trên Unity/HONOR, va chạm scene thực, phòng học prefab mới, lắp theo socket Grap hoặc đặt nắp xuống bàn rồi rót.

APK thử kết hợp #8, #10, #14, #9, #13, #16, #17, #18. Giải xung đột add/add models.json bằng hợp khóa và kiểm hash trùng trong cây tạm. Xem integration.log để lấy SHA từng nhánh. Giữ giải pháp ngoài PR #17 vì manifest thuộc Plus/Grap. Cần Plus/QA dựng và đo bản tổng hợp.
