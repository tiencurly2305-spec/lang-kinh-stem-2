# Checkpoint hạ tầng · Plus → QA #7 · API 0.2
Base ca5cdba7120cd9276bbef2e1a719fec015a8417c. Định danh bản công cụ bằng git rev-parse coordination/v1^{commit}. Giữ #8 ở 02e49f6. Bàn giao không thay runtime. Khi cần quay lại, bỏ bản giải nén và đọc #8 bằng clone tách biệt. Không di chuyển các nhánh khác.

- branches.txt ghi bảy nhánh được đọc. Mỗi nhánh có chung tổ tiên và đầu vào kiểm thử. Không chứng minh quyền của một tài khoản GitHub khác.
- #8 strict đạt cục bộ trên SHA 02e49f6. develop strict dừng ở ba .meta và còn thiếu settings.json cho Go. Các bản diagnostic chỉ dùng clone tạm. #9 ec5a52a chạy 24 ca Python, ma trận giọng nói 96 tổ hợp cho desktop và JNI stub. #10 chạy helper hình học. #11 chạy riêng bộ đo mốc. Các tệp sau chỉ là log đã lọc, không gồm chứng chỉ tạm.
- unity-blocked.json ghi preflight của #8. Chưa chạy Editor, Android hoặc HONOR. Chưa có approval độc lập.
- gemini-images.txt là danh sách đường dẫn PNG, JPEG và WebP ở eff6ddf. Chưa thấy bộ 63 ảnh chuẩn trong phạm vi kho, releases, artifacts hoặc thư mục chia sẻ Cloud kiểm tra được. Không kết luận về ổ Dell.
