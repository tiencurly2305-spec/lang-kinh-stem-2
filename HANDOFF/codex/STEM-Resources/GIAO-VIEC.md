# Đợt tải chọn lọc · V26

Chỉ lấy sáu tệp dưới đây. Làm song song trên nhánh riêng, không chặn sửa camera, tay và CAST. Không thay prefab hiện có. Nếu đã có mô hình tương đương ở nhánh đang làm, ghi REUSE cùng đường dẫn rồi bỏ qua tải.

Kiểm điều khoản của từng nguồn trước khi nhập. Bắt đầu ở ngoài Assets, đọc README.md. Dùng Python 3.9+ sau khi giải nén.

## Business 10 · H09, Hóa và Lý

```sh
python fetch.py CHM-006 CHM-008 PHY-007 --download
```

### [CHM-006 · Phễu chiết](https://mint.gg/free-3d-models/download/glass-separatory-funnel.glb)

1432908 byte · 19206 tam giác · 1 mesh · SHA-256 `7e1c065296cd695f52997250f68f9938bd46922f166210b6f6777e292e0ad8af`

Tách khóa và nút khỏi thân. Nếu hình học không đủ, dựng lại bộ phận rời. Kiểm một tay giữ thân, tay kia xoay khóa, dừng dòng khi mất tay hoặc mất neo. Không thay bộ chất.

### [CHM-008 · Kẹp ống nghiệm](https://mint.gg/free-3d-models/download/test-tube-holder-clamp.glb)

1762740 byte · 18976 tam giác · 1 mesh · SHA-256 `4355d0c998b401263774e9f9c795577640a3ccf44795b5e1067669cff801c3a2`

Tạo điểm xoay, hai má kẹp và collider đơn giản. Thử kẹp, nâng, chuyển và thả ống MR01_Chem_TestTube20ml sẵn có. Không cướp vật của tay kia.

### [PHY-007 · Ròng rọc](https://mint.gg/free-3d-models/download/pulley-system.glb)

2133536 byte · 19050 tam giác · 1 mesh · SHA-256 `38096e7e866337c51e3e5dd1a61436f548a074300f95a4b70418d8f392ed240c`

Tách bánh và giá, đặt tâm trục, kiểm chiều quay theo quãng đường dây. Không coi ảnh dây cố định là mô phỏng.

## Business 01 · Học liệu và ngữ cảnh AURA

```sh
python fetch.py BIO-007 MTH-011 --download
```

### [BIO-007 · Khí quản](https://cdn.humanatlas.io/digital-objects/ref-organ/trachea-male/v1.1/assets/3d-vh-m-trachea.glb)

1184848 byte · 44042 tam giác · 3 mesh · SHA-256 `bca5616e505baff61dce1bbc31d6602eb72c112bcbe4531931e37e0c254ddd8d`

Giữ ba phần VH_M_trachea, VH_M_tracheal_cartilage và VH_M_carina. So tỉ lệ, hướng và vị trí với phổi HRA hiện có. Tạo ánh xạ tên Việt và ID cho AURA, chỉ một nhãn ở vật đang trỏ. Không thay tim, phổi.

### [MTH-011 · Cặp xúc xắc](https://mint.gg/free-3d-models/download/pair-of-dice.glb)

1149292 byte · 19940 tam giác · 1 mesh · SHA-256 `0942baff95f64e0ec5f5b3e28c9df1f8988649414143d2742e4aa63c15486ae1`

Kiểm số chấm và các mặt đối diện, tách hai viên. Nếu mesh sai, dựng hai khối đơn giản. Mỗi viên có collider hộp, đọc mặt khi dừng, không tính lượt lắc còn nghiêng. AURA đọc tổng và tần suất thực tế.

## Business 08 · Cảnh Địa lý thử trình chiếu

```sh
python fetch.py GEO-007 --download
```

### [GEO-007 · Tiểu hành tinh Bennu](https://raw.githubusercontent.com/nasa/NASA-3D-Resources/master/3D%20Models/1999%20RQ36%20asteroid/1999%20RQ36%20asteroid.glb)

329596 byte · 18240 tam giác · 1 mesh · SHA-256 `644af15678447df90c2d9e85674809c7fc70f439e0865418aa6618a8483b7958`

Dùng cho cảnh thử CAST và thẻ Địa lý. Giữ tỉ lệ tương đối, xoay và zoom. Kiểm hình mono trước bù méo, laptop và tối đa ba người xem. Không thêm camera vật lý hay lưu khung. Bàn giao model cho UI dùng chung.

## Điều kiện trả kết quả

1. Ghi ID, nguồn trực tiếp, SHA-256 gốc, bằng chứng quyền dùng cả hình học và texture. Thiếu thì HOLD ngoài Unity. Không đưa GLB gốc, thư viện mới hoặc dữ liệu riêng lên GitHub khi chưa rõ quyền.
2. Đề xuất cho bản thử trên HONOR là giảm lưới trước khi nhập, ưu tiên collider nguyên thủy, LOD theo kích thước trên kính. Với vật cầm tay thử dưới 3.000 tam giác ở LOD0 nếu giữ được chức năng. Ghi số tam giác trước/sau, kích thước mét, pivot, vật liệu URP và số phần độc lập.
3. Bàn giao prefab rời, .meta, bảng ánh xạ ID và kiểm thử cho người tích hợp trên nhánh riêng. Không sửa Core.unity, package, scene chung hoặc API. Chỉ 6DoF thật. Đo CPU/GPU và thời gian khung trước/sau khi bật SBS, H09, AURA và CAST. Thiếu thiết bị thì ghi NOT RUN.
4. Trả vào Issue nhóm theo mẫu `ID | SHA | nguồn và giấy phép | PASS/FAIL/NOT RUN | đường dẫn | còn thiếu`. Không tự build APK hay merge.
