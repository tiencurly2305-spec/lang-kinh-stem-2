# BB • Toán và Vật lý • P1 bổ sung

36 bộ ứng viên, mỗi bộ có GLB LOD0 và LOD1, vật liệu PBR đồng màu, không phụ thuộc texture ngoài. Hình học, dữ liệu và mã mẫu tự tạo với Blender và Python, CC0 1.0 trong phạm vi quyền của người tạo https://creativecommons.org/publicdomain/zero/1.0/ . Chưa có toàn bộ danh mục 18 bộ Lý và 14 bộ Toán để loại trùng theo ID, chỉ nhập phần còn thiếu.

Đọc manifest.csv, chọn một LOD, giữ cả các node rỗng. JSON là dữ liệu rời theo ID. Mét, Y lên trong glTF, biến đổi trong hệ cha. Trục và giới hạn slide/rotate tính từ pivot của node. Đặt tên trong phạm vi từng bộ. Đổi handedness khi cần theo trình nhập. Bản xem trước không thể hiện cùng tỷ lệ giữa các bộ.

M01–02 có đỉnh, cạnh, mặt riêng. math_state.py tính giao đa diện lồi với mặt phẳng, tiết diện cầu, lấy mẫu đồ thị và sóng. Dùng trực tiếp vertices glTF cho section với pháp tuyến glTF. Dùng gltf() cho các điểm graph sinh ra trong hệ Z lên. M04 có mặt bên trải dài 2πr. M05 có quạt tròn bán kính l và góc 2πr/l với l = hypot(r,h). Khi đổi tham số, cập nhật các đoạn trong nhóm resample từ kết quả mới. Chạy python3 -B check.py để kiểm lại.

P23–24 là minh họa định tính, không chỉ đồng vị, năng lượng hoặc thiết bị. Vạch lực kế, số đồng hồ và điện áp là mẫu hiển thị chưa hiệu chuẩn. Vật liệu gương và kính là minh họa thị giác. Ứng dụng cần nối phép tính Core, collider, dây động, điều khiển, phản xạ và khúc xạ. Chưa chạy Unity hoặc thiết bị.

## Danh mục

- M01 · Chóp cụt mặt rời
- M02 · Lăng trụ tam giác mặt rời
- M03 · Thiết diện cầu lệch tâm
- M04 · Trụ trải mặt bên
- M05 · Nón và quạt tròn khai triển
- M06 · Êke thước và compa bản lề
- M07 · Thước góc và mặt phẳng cắt
- M08 · Lưới điểm và vectơ kéo được
- M09 · Đồng xu hai mặt và xúc xắc
- M10 · Hộp rút bi ba màu
- M11 · Vòng quay tám phần
- M12 · Đồ thị tham số bậc hai
- P01 · Lực kế trượt có móc
- P02 · Cân đòn quả chạy
- P03 · Thước kẹp có du xích
- P04 · Đồng hồ và cặp cổng quang
- P05 · Hai con lắc đổi điểm treo
- P06 · Lò xo nối tiếp và song song
- P07 · Hai xe thay đầu va chạm
- P08 · Dốc chỉnh góc có ròng rọc
- P09 · Pa lăng đơn và kép
- P10 · Cặp nam châm và kim la bàn
- P11 · Ống dây và điện kế kim
- P12 · Khóa dao điện trở và dây cắm
- P13 · Nguồn DC giáo khoa và bóng đèn
- P14 · Vectơ E B k và đường sức minh họa
- P15 · Gương cầu lồi lõm và phẳng
- P16 · Thấu kính hội tụ và phân kỳ
- P17 · Khe sáng biến độ rộng
- P18 · Bàn quang và màn di động
- P19 · Lăng kính và kính lúp rời
- P20 · Dây sóng ngang
- P21 · Chồng chất hai sóng
- P22 · Sóng dừng bốn bụng
- P23 · Sơ đồ alpha beta gamma
- P24 · Hai mảnh hạt nhân định tính

## SHA-256

```
3d0a76d057d37dc3edcb3fd9cf1b518f60147b4a02e62367da5faff554c5499a  BB-P1-Toan-Ly-36.zip
```
