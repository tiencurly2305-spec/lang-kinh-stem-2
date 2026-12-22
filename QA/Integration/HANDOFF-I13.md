# I13 · Bàn giao tích hợp Lăng Kính STEM 2.0

APK trải nghiệm mới nhất là `APK/STEM-I13.2-AURA-0.13.2-r2-Development.apk`. Năm APK đã build, xác minh trên Dell và lưu riêng. Android dùng cùng package thử `vn.langkinhstem.mr01.i10.integrated`. Bản mới có versionCode 22. Android có thể chặn quay xuống phiên bản thấp hơn nếu cài chồng. Kho APK và log ở `09-Builds/I13-Integration-20261222-082731`.

## Mốc và bản build

Worktree `01-Unity/STEM-Collaboration/Codex`, nhánh `codex/integration`. HEAD lúc tiếp nhận `41f8780`, đã xác minh mốc build I12.2 `d1dc78e` và 69 mục SHA-256 của gói I13. `main` ở mốc `d2747c7`. Unity 6000.6.8f1, IL2CPP Development ARM64, ký APK v2. API 0.2, ID Unity 0–15 và guard `DEVELOPMENT_BUILD` tiếp tục được dùng.

| Checkpoint | Phiên bản / code | Commit build | SHA-256 | APK |
| --- | --- | --- | --- | --- |
| I13.0 | 0.10.5 / 18 | `41f87800bf8f1314a428567abca7f9b1e24a7b68` | `cae1acbea842e17cce68f21c3f77a28b3831aa84bbb555610d99cfcb31ea8073` | `APK/STEM-I13.0-0.10.5-Development.apk` |
| I13.1 | 0.13.1 / 19 | `a2e35e612ced5be8fa4d23fc3b256cf7b587e370` | `83c994dd2b16fe2e0decccdf7909fbec909e2d7ffa4a96681aad2122dd9eeb70` | `APK/STEM-I13.1-0.13.1-Development.apk` |
| I13.2 | 0.13.2 / 20 | `47972fff51d8f6ac4063b7684e469d8bd9ab5600` | `a8d61513ab6d9d41994dd37011d1a48c57eb98a36cc9599437e47806df56ba32` | `APK/STEM-I13.2-0.13.2-Development.apk` |
| I13.2-NAV | 0.13.2-r1 / 21 | `ad563af42fdf1368e9177e16630f7377cd085f64` | `a6881646f19996e59a2937e80ee0f2f1a46f3a30fccc79052e417eeee9696b54` | `APK/STEM-I13.2-NAV-0.13.2-r1-Development.apk` |
| I13.2-AURA | 0.13.2-r2 / 22 | `f928efe1f4112127ab18171a444634955282c296` | `280dce768712a409ffeb4fd35a94e2bda2f6bad2732c18d6c1bb513c728c4111` | `APK/STEM-I13.2-AURA-0.13.2-r2-Development.apk` |

## Nội dung đã tích hợp

- Tích hợp chọn lọc 293 tệp G12 từ riêng các đường dẫn bàn giao. Giữ `.meta` và ghi công. I13.2 có 28 prefab, gồm 5 bảng MR-01. Bản 0.13.2-r2 có 32 prefab và 9 bảng đã qua kiểm tra Unity. Tim mobile gồm 38 cấu trúc. Lõi Tim tại mức mobile đo được 100.005 tam giác trong Unity. Có dữ liệu chọn bộ phận, menu bài Tim, bảng chi tiết, cơ thể người và phổi. Tài liệu hoặc thẻ có trạng thái draft tiếp tục được ghi nhãn.
- Trang chủ dùng năm nhóm Trang chủ, Học tập, Thực hành, Ứng dụng và Hệ thống. Dùng ba prefab MR-01 trong bài Tim và hai prefab MR-01 trong Hóa. Bộ 63 ảnh được dùng làm hướng dẫn thiết kế. Đã nhập bốn prefab G13.1 và nối Trang chủ, Học tập, Mục lục Sinh học, Thực hành. Bộ Sinh học G13.1 mở rộng và quiz vẫn ở nhánh Gemini. Mô hình ba con lắc hiện dùng để quan sát và so sánh tĩnh. Thư viện Toán có Oxyz và thiết diện lập phương.
- H12 nối với `I10HandHost`, đường camera dùng chung, hit có đích và phiên, đếm số tay và nối `LessonGate` vào phòng Làm quen. Có đường chọn, giữ, kéo, thả, xoay, scale hai tay và thu hồi khi mất dấu. Chạm và C120 giữ làm dự phòng. 6DoF theo pose hợp lệ của nền I12, có dự phòng 3DoF và ARCore khai báo tùy chọn. Cần đo chuyển chế độ trên HONOR.
- Hóa MR dùng bàn và hai tủ trong không gian camera, bỏ shell phòng kín và bỏ dịch chuyển cả phòng. Catalog 39 chất và nhóm dụng cụ thật từ G12. Nối cầm chai, nắp rời, nghiêng, rót, khuấy và đặt dụng cụ với trạng thái bài. Tách thể tích trong chai, cốc và phần tràn, theo dõi mol từng thành phần và dừng rót khi mất quyền giữ. Có quy tắc mẫu cho dữ liệu dung dịch đã biết, các kết hợp chưa đủ điều kiện hiện trạng thái chưa đủ dữ liệu.
- AURA có thẻ ngoại tuyến theo bài và phần Tim. Luồng laptop yêu cầu xác nhận ý định, ngữ cảnh hợp lệ và ACK. Khóa Gemini nếu được cấu hình vẫn nằm ở laptop. A13 dùng Ollama cục bộ cho phần giải thích bổ sung, tự trả thẻ đã lưu nếu Ollama không có kết quả hợp lệ.
- Trình chiếu giữ nguồn thử mono của bài Tim, đường dự phòng JPEG 1280×720 và quy trình ghép lại sau lỗi. Relay P09 thật đã chạy loopback với JPEG giả lập. Đường P13 1080p30 và Wi-Fi tới HONOR còn chờ xác minh nguồn bàn giao, TLS và thiết bị.

## Kết quả kiểm thử

| Môi trường | Kết quả | Bằng chứng |
| --- | --- | --- |
| Unity build | 58 kiểm tra nền. 28 prefab, 5 UI, 38 phần Tim, 100.005 tam giác và raycast tâm thất trái. Kiểm thể tích, phần tràn, bảo toàn từng thành phần và dữ liệu đầu vào sai. | `Unity-I13.2.log` |
| Unity EditMode | 69/69 đạt, 0 lỗi và 0 bỏ qua. | `I13.2-EditMode.xml` |
| Unity Editor · Preview Cast mô phỏng | PASS, giữ hình học bài học và loại đối tượng đối chứng nền phòng. | `I13.2-LessonCast.log` |
| H12 replay và bridge mô phỏng | 83 kiểm tra trong bộ replay chính, 28 ca kiểm tra thả, ma trận 28 thao tác, L01–L12, 25.000 khung sinh tự động và 48 khung qua bridge dùng shim. | `I13-H12-Replay.txt`, `I13-H12-Bridge-r2.txt` |
| AURA mô phỏng | 16 chủ đề, xác nhận tường minh, từ chối sai ngữ cảnh và ACK không hợp lệ. | `I13-AURA-Test.txt` |
| P09 Windows và JPEG mô phỏng | Ba client nhận cùng khung, client thứ tư bị từ chối, bỏ khung cũ và phục hồi khi có khung mới. Route sai trên trang W08 legacy của nhánh QA được ghi riêng. | `I13-P09-Loopback.txt` |
| Unity Editor · luồng G13.1 | 17/17 callback đạt. Từ Trang chủ đến Mục lục Sinh học, mở Tim, xoay và tách/lắp, quay lại phòng Làm quen, vào Hóa MR và mở tủ Hóa chất. | `I13.2-AURA-PlayMode.log` |
| HONOR Magic6 Pro | Chưa có thiết bị trong ADB. Chưa chạy APK trên máy thật, chưa đo tay, camera, pose, trình chiếu, nhiệt hoặc ổn định. | `I13-ADB.txt` |

## A13 · AURA cục bộ

- Relay AURA HTTPS `/ask` trên Dell giữ nguyên 16 chủ đề và phiên ghép. API 0.2, ID Unity và quyền thực thi Core giữ nguyên. APK mới dùng nhãn **Hỏi thêm** và **AURA qua Wi-Fi**.
- 12/13 ca adapter đạt, một ca bỏ qua do thiếu dữ liệu múi giờ IANA trên Python Windows. Prototype gốc 18/20 ca đạt và hai lỗi cùng nguyên nhân. Đã kiểm bộ đếm từ chối cloud khi thiếu dữ liệu thời gian và các ca quota dùng chung alias, cooldown, lỗi mạng và chuyển nguồn.
- HTTPS loopback thử adapter mock qua 403, 400, 200 và 429. HTTPS `/ask` gọi Ollama `qwen3:4b` thật, HTTP 200 sau 17,12 giây. Thử trực tiếp câu Tim đạt sau 12,83 giây. Thẻ đã lưu hiện khi mô hình hết thời gian hoặc trả kết quả dở dang.
- R13 dành cho sinh viên đại học. Phạm vi thử Gemini là nhóm đại học từ 18 tuổi đã xác nhận trong tài liệu University. Lượt gọi thật đang chờ khóa thay thế được nhập trên Dell và xác minh hạn mức nhà cung cấp. Giọng nói và các model chuyên biệt còn chờ nghiệm thu. Nguồn A13 laptop đã kiểm ở commit `525e004`. [Điều khoản Gemini API](https://aistudio.google.com/docs/terms#age-requirements)

## Phối hợp và công việc còn lại

- Gemini và Plus đã trao đổi hai chiều ở `01-Unity/STEM-Collaboration/R13-Handoff`. Đã xác minh danh tính commit G13.0 `50dd6d1fe8bdf721b79cff73d74f93d8f4ab00cb` và hash của các tệp bàn giao. Plus dùng bảng binding G13.0 để đối chiếu prefab, giữ các adapter chồng chức năng trên nhánh Gemini. Đã phản hồi G13.1 bằng thư `plus-I13-G13.1-review-58c72e05839c`. Giao thức ở `R13-Handoff/README.md`, phản hồi `plus-I13-G13-review-7c8121fa81de`.
- Phần chờ thiết bị gồm mở lạnh không laptop/Internet, quyền camera và nền MR, chuyển 6DoF sang 3DoF, thao tác hai tay và phục hồi, kiểm Hóa MR, AURA đúng bộ phận, Wi-Fi không USB và 30 phút hỗn hợp. Ghi log và số đo vào `NGHIEM-THU-I13.csv`. Các giá trị tần số, trễ, nhiệt và sai số trong gói là mục tiêu nghiệm thu.
- Còn chờ rà giao diện trên HONOR, rà các trường hợp hóa học và thiết bị của học liệu draft, nhận P13 đã xác minh và thử phát tới trình duyệt qua Wi-Fi lớp. Bản hiện tại là checkpoint Development để kiểm thử. I13.3 ổn định cần đủ kết quả trên HONOR.
- Để đối chiếu hoặc khôi phục mã, các bản nguồn `I13.0-source.zip`, `I13.1-source.zip` và `I13.2-source.zip` nằm cùng thư mục build. Có thể tạo worktree riêng ở commit trong bảng mà vẫn giữ APK cũ. Ưu tiên sao lưu dữ liệu ứng dụng trước thử nghiệm hạ versionCode.
