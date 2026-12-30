# Bàn giao V26 · Business 10 · 30/12/2026

## Thông tin

Issue #3, #19 · Nhánh business10/v26-h09-labs · [PR nháp #41](https://github.com/tiencurly2305-spec/lang-kinh-stem-2/pull/41). So sánh với 61bb9eac5724118484014e3a1c8cd24734f37996. Mã và kiểm thử tại a67ba8abb72044c3626349b738fb56a64d112163. Commit sau đó chỉ thêm bàn giao. Codex kiểm delta trên nhánh tích hợp riêng. Giữ nguyên V25.3 và HOLD APK.

## Thay đổi

| Mốc và tệp | Tác động | Chủ sở hữu | .meta |
|---|---|---|---|
| 8d220d5 · I10HandHost | Thu hồi khi đổi phiên hoặc ống kính. Một nhãn trỏ, kiểm quyền từng vật, chặn lệnh cũ | 10 | Giữ nguyên |
| 03c0779, bfaddef · ChemistryLab | Lấy và cất đúng tủ, giữ lượng còn lại, nắp, rót, khuấy, ống nhỏ giọt, tràn và kết tủa riêng từng bình | 10 | Giữ nguyên |
| d8dac32 · BiologyLesson | Dụng cụ S05 ghép từ mesh có sẵn. Dao và kéo chọn phần gần đầu dụng cụ đang cầm. Nhíp mang phần rời. Thả đúng khớp mới tự ghép. Nút ghép toàn bộ vẫn khả dụng | 10 | Giữ nguyên |
| 1fc8c03, d299d53 · HandPipeline, I10HandHost, hai phòng | Trỏ cốc không hủy kéo, hai tay giữ chung, thả đồng thời hoặc lệch nhịp. Chặn kéo xuyên mặt bàn theo đáy collider hiện tại | 10 | Giữ nguyên |
| 2ee2886, a67ba8a · QA/Hands, Tests/PlayMode | Kiểm Core cả hai phiên bản, ONNX và ca PlayMode cho cốc, mặt bàn, khớp đã xoay | 10 | Chỉ thêm tệp ngoài Assets |

API 0.2, ID Unity 0–15, U04 tắt và guard giữ nguyên. Không mở camera khác, lưu ảnh hay sửa Core, scene chung, prefab, package hoặc native. [Manifest và SHA-256](V26/manifest.json) ghi 20 tệp nguồn, mô hình và bằng chứng. Lấy đúng delta bằng lệnh sau trên kho đã fetch nhánh.

    git diff --full-index --binary --no-renames 61bb9ea a67ba8a > H09-V26-a67ba8a.patch

## Kiểm thử thực tế

| Loại | Lệnh | Môi trường | Kết quả |
|---|---|---|---|
| Mô phỏng | bash QA/Hands/capture.sh và bash QA/Hands/ar_session.sh | Linux .NET 8 | [Trước](V26/61bb9ea-before.txt) và [sau](V26/a67ba8a-tests.txt). 28 mã, 72 tia, đổi nền 10 lần, 20 cập nhật cầm độc lập, giao tay, mất dấu và 1,3 giây timestamp lặp |
| Mô phỏng | python3 -B QA/Hands/p0_guards.py và v26_labs.py, v26_biology.py cùng thư mục | C# trích từ nguồn, đầu vào giả | [Hồi quy](V26/regressions.txt). 10 ca Hóa lỗi trên nền đã đạt. 741 cặp và 9.139 bộ ba mã so với 11 quy tắc. 192 cấu hình khớp và 20 ca tiếp xúc. Kiểm tên 38 cấu trúc và 39 chất |
| Ghép thử | QA/Camera/check_v26_session.py, các lệnh H09 và Tools/Gemini/tests/panel.sh | Core #38 180cb83 và các tệp AURA ce4ac93 liệt kê trong log | [PASS ngoại tuyến](V26/combined-final.txt). AURA 20 lượt mô phỏng. Với 08 f409ba6 chỉ so đường dẫn, không trùng tệp |
| Mô hình thật, dữ liệu tổng hợp | python3 -B QA/Hands/v26_models.py | ONNX Runtime 1.23.2, NumPy 2.3.5, CPU Linux một luồng | [PASS](V26/onnx.txt). Tensor đúng kích thước, hữu hạn. Không có phát hiện vượt ngưỡng trên 36 mẫu âm. Chưa đo nhận diện dương tính |
| Ngoại tuyến | bash TESTS/offline.sh | Linux | [Exit 0](V26/offline.txt). Bỏ qua 4 ca CAST thiếu Python portable. Editor cần kiểm 5 tham chiếu null trong DefaultVolumeProfile |
| Chưa chạy | bash QA/Hands/run_playmode.sh /đường/dẫn/kết-quả-mới | Unity 6000.6.8f1, Android và HONOR | [NOT RUN](V26/playmode.txt). Thiếu Editor và thiết bị. [MATRIX-28 trước/sau](V26/MATRIX-28.csv) tách phát mã khỏi nghiệm thu |

## Tài nguyên và việc Codex cần kiểm

Tái sử dụng bản có sẵn tại 61bb9ea. Giữ NOTICE.txt và giấy phép nguồn. Không thêm thư viện chạy trong ứng dụng.

| Nguồn | Tác giả và giấy phép | Cách dùng |
|---|---|---|
| [CardboardXR](https://github.com/brenpoly/CardboardXR) | CardboardXR, bản chuyển đổi MediaPipe của Unity theo NOTICE.txt, Apache-2.0 | Hai tệp ONNX có sẵn, không đổi trọng số |
| [S05](https://github.com/tiencurly2305-spec/lang-kinh-stem-2/tree/61bb9ea/Assets/External/Grap/Biology) và [khay](https://polyhaven.com/a/seeding_tray_01) | Grap, Apache-2.0 và Satyaki Mandal, CC0 | Dùng lại các mesh, chỉnh tâm và tỉ lệ khi chạy |
| [HRA Body Male 3DPX-021022](https://3d.nih.gov/entries/21022) | Human Reference Atlas, NIH 3D, CC BY 4.0 | Giữ ghi công. Hiển thị mô tả theo khóa tim từ dữ liệu dự án |

1. Kiểm Editor, MrSmoke và hai bài PlayMode mới về dung dịch và khớp. Kiểm tiếp cốc thực sau FixedUpdate khi xoay gần mép bàn. Giới hạn đáy chỉ xét tư thế hiện tại và tâm trong mặt bàn. Tiếp xúc giải phẫu dùng bounds, cần đo chọn nhầm ở vùng mô chồng nhau.
2. Trên HONOR kiểm định vị 6DoF, ID cảm biến đang thu, hai tay thật, chặn C120 và AURA, mất neo khi rót, chuyển phòng và khôi phục. ID do Core suy ra từ metadata và nội tại vẫn chưa chứng minh cảm biến đang hoạt động. Thiếu 6DoF phải khóa thao tác. Nếu tác vụ native không trả về, H09 chờ kết thúc để tránh chạy hai pipeline.
3. Dữ liệu vai trò tim và quy tắc Hóa là bản dự thảo trong kho. Kiểm phân loại theo tập mã. Mốc đổi màu khi NH₃ dư chỉ dùng minh họa định tính. Học liệu cần kiểm định chuyên môn.
4. Nếu phát hiện lỗi, loại delta #41 trên nhánh thử và kiểm lại trên nền sạch. Không ghi đè phiên khác. Không dùng XML V25.3 để công nhận V26.
