# Business 10 · Checkpoint H09 I11

- Nhánh `business10/hands`, mốc giao `5dd5a22` (I10 0.10.2). Cây sạch khi bắt đầu.
- Tệp sửa thuộc `Assets/_Project/Scripts/Hands/AuraHands/` và `Assets/_Project/Tests/EditMode/HandTrackingTests.cs`. Tài liệu và replay đặt trong `QA/Hands/`.
- Đây là phần thực hiện trên worktree Business 10 của Dell. Quyền tài khoản ChatGPT Business 10 chưa được xác nhận.

## Lỗi và bản sửa

1. **Suy luận quá hạn.** Bản cũ tiếp tục chạy khớp tay sau palm detection dù ảnh đã quá 180 ms. Chậm theo thời gian xử lý cũng làm vòng ngoài xóa vùng tay, nên ảnh kế tiếp tốn thêm một lượt dò. Replay cho palm detection kéo 190 ms đã tái hiện sai khác. Bản sửa dừng lượt suy luận quá hạn, giữ vùng tìm tay trong tối đa 320 ms tính theo timestamp ảnh, và giữ cổng 180 ms cho việc phát thao tác. Khoảng ngắt camera dài buộc tìm lại vùng tay.
2. **Hướng tia chỉ.** Bản cũ chiếu tọa độ buffer như thể camera luôn thẳng. Bản sửa dùng trục display matrix của ARFoundation theo cách W08 đã dùng, gắn trục vào metadata mỗi ảnh. Phép chiếu giữ dạng cũ qua overload mặc định. Tạo test Unity cho camera xoay một phần tư vòng. Chưa kết luận đây là nguyên nhân duy nhất trên HONOR.

Giữ một owner cho khung RGB, giữ API liên kết `IPlus`/`ICapturedHit`, API 0.2, ID Unity, guard, và các ngưỡng chụm/thả của pipeline. Giữ Core và scene ngoài phạm vi. Không thêm dependency hoặc license.

## Kết quả

| Lệnh/ca | Loại | Kết quả |
| --- | --- | --- |
| `run_i11_replay.py … --baseline 5dd5a22` | MÔ PHỎNG | FAIL như dự kiến ở kiểm tra palm pass đã quá hạn. |
| `run_i11_replay.py …` với mã nhánh đã sửa | MÔ PHỎNG | PASS regression hai tay, chặn kết quả cũ và bắt lại sau khoảng ngắt. Bộ queue/NMS, Core 13, bảng 28 thao tác, 540 replay thả và 25.000 frame chuỗi mẫu đều hoàn tất. |
| Unity EditMode `H09Ray_FollowsQuarterTurnedCameraImage` | Desktop | Có ca kiểm thử. Trạng thái chạy Unity xem ở checkpoint tích hợp. |
| Camera, hai tay và thao tác thực tế trên HONOR | THIẾT BỊ THẬT | NOT TESTED trong lượt này. Bản 0.10.2 cũ có phản hồi người dùng rằng thao tác còn lỗi. |

Bảng [MATRIX-28.csv](MATRIX-28.csv) được sinh từ lần replay chạy trên các tệp H09 của worktree. PASS trong bảng chỉ áp dụng cho bộ nhận thao tác với đầu vào mẫu. Một số thao tác còn cần binding và quyền theo bài học ở lớp Plus.

## Tái hiện

Từ gốc workspace chạy lệnh dưới đây với Python 3.9 và SDK .NET 11 đã có trên Dell. Thay đường dẫn scratch bằng thư mục mới ngoài Unity. Tệp runner lấy fixture từ gói I10 đã xác thực và dùng mã H09 thật của worktree.

```powershell
python -B -X utf8 '01-Unity/STEM-Collaboration/Business10/QA/Hands/run_i11_replay.py' '01-Unity/I10-HONOR/Hands' '09-Builds/I11-Hands-Run'
```

Để tái hiện lỗi baseline, chạy với scratch mới và thêm `--baseline 5dd5a22`. Đề nghị Plus rà đường chiếu điểm trỏ, lệch đồng hồ và điều hướng UI khi kiểm thử thiết bị. Nếu vẫn có rớt thao tác, đo tách tuổi khung camera, thời gian suy luận và thời gian giữa hai quan sát hợp lệ.
