# Rủi ro phải rà
- #1 ARCore khai báo tùy chọn chưa chứng minh 6DoF độc lập. Kiểm tra tracking, neo, vùng xám, ray và G13 trên máy thật.
- #4 Trang W08 và batch cũ gọi /video trong khi SpectatorBroadcast cần mã phiên. Không dùng đường cũ để nghiệm thu I13. Dùng luồng P09 trong Tools/Cast/LAN.md. TestDesktop đã được sửa bằng cấu hình mặc định đúng giá trị kỳ vọng trong PR #8. Chưa xác minh P13.
- #5, #6 Thiếu đối chiếu quyền đủ từng model và 63 ảnh gốc. Không nhập toàn bộ nhánh Gemini.
- #7 DefaultVolumeProfile.asset có 5 m_Script rỗng gắn kiểu Editor.Tests ngay từ main. Kiểm tra tệp trong Unity trước khi sửa. TESTS/check.py cảnh báo đúng hash cũ, chặn bản thay đổi còn script rỗng. Không kết luận lỗi runtime nếu chưa chạy Editor.
- GitHub trả 403 với ruleset kho riêng tư. Nhãn BLOCKED không phải khóa phía máy chủ. Mẫu Issue và workflow_dispatch chỉ khả dụng đầy đủ khi có trên nhánh mặc định. Chưa thiết lập runner Unity.
