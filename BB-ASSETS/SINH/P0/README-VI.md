# Tài sản Sinh học BB Lăng Kính STEM

Mô hình giải phẫu lấy từ BodyParts3D và tài sản AA đã kiểm hash. Gói chứa 17 bộ GLB có hai LOD, OBJ thành phần gốc, dữ liệu phân tử và ảnh render Blender. Mỗi xương và cấu trúc cơ quan giữ node riêng. Các swatch PBR là vật liệu minh họa rời.

| Phạm vi | Kết quả |
|---|---|
| Da, cơ, xương, mạch của cơ thể | 4 lớp bật/tắt theo `Data/body-layers.json`. Atlas AA có 1 mesh da, 27 phần cơ/gân/cấu trúc lân cận, 32 phần xương và 106 phần mạch. Lớp cơ còn thiếu nhiều vùng. |
| Bộ xương chuẩn người trưởng thành | 206 mục có tên Việt. 199 mesh riêng có ánh xạ FMA và phần tử gốc khác nhau. Sọ 22/22, xương móng có. Thiếu 6 xương con tai và xương cụt. Xương cùng tính là một ở người trưởng thành. |
| Tim | Tham chiếu 38 phần và render trực tiếp từ hai FBX AA. Giữ nguyên tim hiện có, đã đối chiếu lại SHA256 của Tim.fbx và Mach_tim.fbx. Tài liệu đường tuần hoàn và ôxy có trong heart-teaching.json. Chưa có mesh mặt cắt mới. |
| Hô hấp, gan, thận | Có phổi, đường dẫn khí, cơ hoành, gan, thận và các phần đại thể/tháp thận. Thiếu mesh phế nang và nephron vi thể. |
| Mắt và não | Có giác mạc, mống mắt, thể thủy tinh, võng mạc và 283 vùng não từ Allen/HRA. Nhãn Việt chi tiết còn thiếu ở một số node. |
| Tế bào và ADN | 8 node tế bào giữ từ AA, gồm các ty thể có cùng loại. ADN 1BNA giữ hai mạch và liên kết minh họa. Nucleotide DC dựng dạng nguyên tử–liên kết theo dữ liệu lý tưởng của CCD, có nhóm phosphate, deoxyribose và cytosine. Tế bào là mô hình minh họa giáo dục. |

## Dùng trong BB

1. Kiểm `sha256sum -c SHA256SUMS`. Tệp `Data/manifest.json` chỉ ra đường dẫn nguồn, phiên bản, tác giả và quy tắc ghi công.
2. Import hai GLB của mỗi bộ bằng trình nhập glTF hỗ trợ giữ node riêng. Gắn cùng một cặp node LOD dựa trên tên thực, giữ transform gốc. Lớp HRA dùng chung mô hình nguồn AA. Kiểm đăng ký khi đặt chồng. Bộ xương BodyParts3D có hệ trục và mẫu cơ thể riêng, dùng một root riêng.
3. Ánh xạ `partKey` và `meshName` từ `Data/parts.json`, `organ-nodes.json`, `nucleotide.json` và catalogue tim. Giữ các mục thiếu mesh dưới trạng thái `MISSING`. Các nhãn cơ quan `NEEDS_REVIEW` cần người duyệt dịch từ thuật ngữ giải phẫu gốc trước khi hiển thị.
4. Vật liệu GLB dùng tham số PBR. Các PNG BaseColor, Normal và ORM trong `Textures/` là swatch tùy chọn. BaseColor dùng sRGB. Normal/ORM dùng dữ liệu linear. ORM xếp occlusion, roughness, metallic vào R, G, B. Các swatch cần UV khi gán vào model và không phải texture đo từ mẫu.
5. Tim dùng lại hai FBX có trong AA bằng đường dẫn và SHA256 ở `Data/heart-manifest.json`. Gói lưu catalogue và render, tránh tải hoặc sao chép hai FBX. Màu render chỉ phục vụ nhận diện, không tự chứng minh trạng thái ôxy.

## Kiểm tra và giới hạn

`Tools/verify.py` đọc header/JSON GLB, đối chiếu ID và node LOD, kiểm hash từng OBJ nguồn và xuất `Data/mesh-audit.json`. Các render lấy từ mesh thật đã xuất hoặc nguồn FBX AA. Nguồn BodyParts3D là mô hình giải phẫu có tên từng bên, không có tuyên bố đây là 199 phép scan độc lập. Đã đối chiếu manifest Grap, bộ tim Gemini và checkpoint Sinh học hiện có của AA. Chưa truy cập được ZIP Sinh R2/R3 riêng của Dot10 để kiểm phần giao nhau. Unity, HONOR, collider và độ khớp lớp trên thiết bị chưa chạy.
