# Bàn giao I11 · Tích hợp Unity

## Thông tin

- Phụ trách: Plus/Codex, nhánh `codex/integration`.
- Mốc đối chứng: W08 0.8.4 `d2747c7`, I10 0.10.2 `5dd5a22`. Cây sạch ở đầu lượt, kiểm tra cả local và GitHub.
- Nguồn build bản thử 0.10.3: `0860130`, gồm bản sửa H09 đã rà từ `94e765b` và version code 16. Không merge `main`.

## Thay đổi

| Tệp hoặc nhóm | Thay đổi |
| --- | --- |
| `Assets/_Project/Scripts/Hands/AuraHands/RgbPipeline.cs` | Giữ vùng bàn tay sau lượt dò chậm, bỏ suy luận landmark trên ảnh quá hạn và nhận diện lại sau khoảng mất hình. |
| `Assets/_Project/Scripts/Hands/AuraHands/H09Capture.cs`, `Projection.cs` | Đưa trục ảnh camera AR vào phép chiếu tia. Dọn đăng ký camera khi hủy. |
| `Assets/_Project/Tests/EditMode/HandTrackingTests.cs`, `QA/Hands/` | Kiểm tra xoay trục ảnh, hồi quy tuổi khung và ma trận 28 thao tác. |
| `Assets/Editor/StemTrialBuild.cs` | Phiên bản thử 0.10.3, mã 16. Cùng package thử I10, Unity 6000.6.8f1, Android IL2CPP ARM64 Development. |
| `QA/Integration/` | Báo cáo phạm vi và bằng chứng checkpoint. |

Hợp đồng API 0.2, các ID Unity, luồng xác thực hiện có trong Core, guard `DEVELOPMENT_BUILD`, scene UI và W08 giữ nguyên. Không có dependency mới trong bản tích hợp. Tài nguyên Trái tim nằm trên nhánh Gemini và chưa được đưa vào APK.

## Kiểm thử và bàn giao liên nhánh

| Mức | Phép thử | Kết quả |
| --- | --- | --- |
| Dell, Android Development | Unity batchmode, `StemTrialBuild.Run`, `aapt`, `apksigner` và `zipalign` | Build 0.10.2 và 0.10.3 đều hoàn tất, mỗi lần qua 58 kiểm tra build. Chữ ký, CRC, ARM64, IL2CPP và ARCore tùy chọn đã xác minh. |
| Dell, Unity EditMode | `H09Ray_FollowsQuarterTurnedCameraImage` | PASS, `H09-EditMode.xml`. |
| Mô phỏng, Windows | Replay H09 với nguồn I10, bộ replay 28 thao tác và fixture khung chậm | Bản đối chứng tái hiện mất vùng bàn tay. Bản sửa vượt hồi quy và 28/28 thao tác replay. |
| Mô phỏng, Windows | Relay AURA, Unity giả lập và adapter Gemini với API giả lập | Kiểm tra 16 chủ đề và giới hạn lệnh. Bảng câu trả lời cục bộ đối chiếu đủ 16 chủ đề. |
| Relay thật trên Dell, ảnh mô phỏng | P09 Windows loopback | 3 lượt xem đồng thời, lượt thứ 4 bị từ chối. Nhận hình lại sau gián đoạn khung, bỏ phòng khi nguồn rời. |
| Rà mã và manifest | Android, vòng đời và chế độ độc lập | Thẻ bài có lời giải cục bộ. Cast đóng khi app về nền. AURA LAN xóa phiên khi app tạm dừng. Chưa xác nhận phục hồi MR, luồng độc lập hay điều khiển giọng nói ngoại tuyến trên Android. |
| Chưa thử trên HONOR | Camera thật, 6DoF ARCore → 3DoF → phục hồi, H09 hai tay, mở lại ứng dụng, mất laptop và phát Wi-Fi từ điện thoại | Thiếu thiết bị trong lượt này. P09 thực tế cần cấu hình danh tính LAN và thử trên Wi-Fi cùng mạng. |

- Business 01 `76743d1`: `QA/Android/HONOR-BENCHMARK.md`, `QA/Android/HANDOFF.md`. Đã rà lỗi đường dẫn trang xem W08. APK I10 dùng hướng P09.
- Business 10 `94e765b`: `QA/Hands/HANDOFF.md`, `QA/Hands/MATRIX-28.csv`. Bản sửa H09 đã được rà để đưa vào nhánh Codex.
- Gemini/Antigravity `4b9b690`: `Assets/External/Gemini/HeartSlice/HANDOFF.md`. Sơ đồ gốc 14 bộ phận, có mục lục MR-01 và manifest. Xác minh 14 mesh và raycast collider 14/14 trong dự án Unity riêng trên Dell. Chưa đưa asset vào scene hiện hành.
- Hai checkpoint Business được thực thi trong worktree trên Dell. Chưa xác minh đăng nhập của chính hai tài khoản Business trong lượt này.

## APK và log trên Dell

Thư mục `09-Builds/I11-Remote-20261221-131837` chứa APK, log Unity, XML EditMode, số liệu replay và log P09/AURA. Các tệp nhị phân và log nằm ngoài repository.

| APK | Mã phiên bản | SHA-256 |
| --- | --- | --- |
| `APK/I11-HONOR-0.10.3.apk` | 16 | `0d0768c15770c36c296635ac4feabd3a6414883e7fd2133933e1a3400f9fc949` |
| `APK/I11-baseline-0.10.2.apk` | 15 | `061841cd2940cbb0447e13ee634f8ba3e70fc5603612a0fd58834a0aa3c32c3b` |

## Phục hồi

Bản đối chứng và bản thử dùng cùng package I10. Giữ APK 0.10.2, khóa và dữ liệu gốc riêng. Hạ version từ 0.10.3 về 0.10.2 có thể bị Android chặn. Giữ W08 0.8.4 để đối chiếu độc lập. Không tự gỡ ứng dụng hoặc xóa dữ liệu.
