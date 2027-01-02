# BB · 08 · Tài sản học tập

Gói P0/P1 gồm 29 bộ độc lập, mỗi bộ có GLB LOD0 và LOD1. Render từ GLB LOD0. Gói R2 là 3 mẫu đã có để đối chiếu. Không có mã chạy, SDK, bản ghi hay cấu hình thiết bị.

![Bảng mô hình](Overview.jpg)

| Gói | Nội dung |
|---|---|
| [Space](BB08-Space.zip) | Trái Đất ngày, đêm, lớp cắt, Mặt Trăng, Mặt Trời, 8 hành tinh, Sao Mộc kèm Io, Europa, Ganymede và Callisto, Sao Thổ kèm Titan và Enceladus, tiểu hành tinh, sao chổi. Nền sao 2048 × 1024. |
| [Geo](BB08-Geo.zip) | Núi lửa, địa tầng, đứt gãy, hội tụ, phân kỳ, trượt ngang, sóng P/S, dãy núi, thung lũng, cao nguyên, cồn cát. |
| [History](BB08-History.zip) | Bảng địa điểm Điện Biên Phủ, mùa xuân 1975, Hồ Chí Minh. Sources.html liên kết ảnh và tư liệu tại nguồn. Không sao chép ảnh lưu trữ. |
| [Play](BB08-Play.zip) | Bóng vật liệu, khối xếp, vòng, bút kèm tẩy và màu, đích thả và khối xoay. |
| [R2](BB08-R2.zip) | Earth, Solar, TwinInk cũ. Không nạp chồng với gói mới. |

### DOT MAIN

Kiểm SHA256SUMS, giải nén riêng mỗi ZIP. Xem README.md, manifest.json, QA.txt bên trong. Mỗi lần chỉ nạp một mô hình và một LOD, ưu tiên LOD1. Với bảng lịch sử giữ tỉ lệ và dùng vật liệu unlit. Chỉ dùng nền sao cho thiên văn, giữ camera thật ở phòng khác. Các tỉ lệ đều minh họa. Địa hình Trái Đất dùng bản đồ tô bóng. Dữ liệu đêm là minh họa đô thị. Điều khiển, va chạm, màu vẽ và hiệu ứng động do runtime BB xử lý.

PASS kiểm cấu trúc và nhập lại Blender 4.3.2 trên 61 GLB. Unity, HONOR, nhiệt và FPS NOT RUN. Tham khảo https://www.nasa.gov/3d-resources/ và https://www.nasa.gov/nasa-brand-center/images-and-media/ . Ghi công và điều kiện sử dụng riêng trong các ZIP.
