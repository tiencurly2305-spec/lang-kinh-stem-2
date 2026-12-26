# Phạm vi kiểm tra
Bản b3592bc, PR #8. [Run đầu tiên](https://github.com/tiencurly2305-spec/lang-kinh-stem-2/actions/runs/51924015698) có contracts thành công và unity bỏ qua. Kết quả cục bộ trong offline.txt đã bỏ fingerprint chứng chỉ thử.
- 20 test Python nhà cung cấp giả lập và chuyển nguồn. 7 test Go relay, ban đầu TestDesktop thiếu settings.json và đã khôi phục cấu hình theo test. Viewer không có test Go.
- .NET 8 biên dịch 11 tệp C# thực trong AuraHands và MockHost. Kiểm 28 ID so CSV, phiên, map, thứ tự mẫu và Stop trên khung rỗng. Chưa thử nhận diện hoặc chất lượng cử chỉ.
- Quét tĩnh snapshot Git, mẫu khóa phổ biến, manifest package, assembly, meta, GUID, scene và model. Chưa chứng nhận lịch sử sạch bí mật, quyền sử dụng mọi tài nguyên hoặc tính đúng của tham chiếu khi Unity nạp.
- Kiểm riêng Gemini eff6ddf trong worktree tách biệt. Chạy test_g13_3_curriculum_and_assets.py bằng bản sao tạm đổi REPO sang Path.cwd() thay đường dẫn Dell. Xem gemini.txt. Không dùng kết quả này để nghiệm thu nội dung hay xác nhận tích hợp.
- Kiểm tĩnh QA/Platform/p09_loopback_smoke.py phát hiện route W08 sai như hồ sơ QA. Chưa chạy binary Windows, Unity, APK, Wi-Fi thiết bị hoặc đối chiếu MR-01 trong lượt này.
