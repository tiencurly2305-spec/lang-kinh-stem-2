# BB Sinh học R2

R2 có 39 bộ học liệu, gồm 21 cặp mesh GLB LOD0/LOD1 mới và 18 bộ chọn bộ phận từ mesh đã kiểm hash. Trong 21 cặp mới có hạch bạch huyết HRA v1.4 và 20 mô hình minh họa giáo khoa. Trong 18 bộ chọn có các khớp theo xương, đốt sống, bàn tay/chân, vùng não, mắt, thận, bào quan, ADN, buồng tim, van tim và mạch tim. Các bộ chọn dùng tệp gốc của P0 hoặc tim AA. Chúng không nhân bản mesh hay tăng số đếm xương.

## Nhập vào BB

- Kiểm SHA256 trước khi giải nén. Giữ thứ tự node GLB và ghép LOD bằng tên mesh. `Data/sets.json` chứa ID bộ, kiểu nguồn, tệp và các node cần mở. Các đường dẫn P0 trỏ sang ZIP P0, FBX tim trỏ vào AA theo `Data/heart-manifest.json` trong P0. Bốn bộ khớp dùng bề mặt xương từ atlas và còn thiếu mô mềm, dây chằng.
- `Data/aura-part-cards.json` có 391 ID chuỗi duy nhất, mỗi thẻ có `lessonId`, `partKey`, `meshName`, câu hỏi và đáp án Việt. Resolve bằng cặp `lessonId + partKey` của đối tượng đang được chọn. Nếu thẻ không có hoặc sai bộ đang mở thì trả thiếu dữ liệu. Đây là tài sản tích hợp, chưa ghép vào runtime AURA.
- `Render/` là ảnh Blender xuất từ GLB LOD0. `Textures/` dùng lại các swatch PBR CC0 của P0, có thể gán sau khi kiểm UV. GLB có vật liệu tham số riêng. Các mô hình dạy học tô màu quy ước và phóng đại tỷ lệ.
- Thẻ giữ nguyên ID Unity/API 0.2 hiện hữu. Các ID mới chỉ dùng tại lớp học liệu BB.

## Kiểm định và tồn đọng

- Bộ xương có **199/206 mesh từ nguồn**. Sáu xương con tai và xương cụt đang thiếu. Bàn tay và chân đã kiểm đủ 27 và 26 mesh mỗi bên ở hai LOD. Chưa có mesh đĩa đệm bổ sung. Ốc tai mới là mô hình giáo khoa.
- Mô hình AA của tim có 38 phần và vẫn dùng nguyên FBX. Lựa chọn van, buồng, mạch giữ tên mesh gốc. Mô hình dẫn truyền và vi tuần hoàn là minh họa. Chưa có mặt cắt 4 buồng mới, mô cơ tim và dữ liệu lưới mao mạch từ mẫu.
- Nguồn NIH 3DPX-023604 ghi CC BY 4.0 nhưng endpoint GLB trả HTTP 403 trong phiên. Tiểu thể thận, nephron, phế nang, tiểu thùy gan, neuron/synapse, nhung mao và cắt lớp da trong R2 là mô hình giáo khoa. Hạch HRA là atlas giải phẫu có ghi nguồn.
- Lớp cơ toàn thân, mạng thần kinh/bạch huyết toàn thân, nội tiết và tiêu hóa toàn thân, mô hình dạ dày, thủy tinh thể bổ sung, vi thể từ mẫu, thẻ ARN và các nucleotide ngoài DC còn cần bổ sung. P0 đã có thận, mắt, mô hình gan và não từ nguồn AA. Chưa có gói P1 độc lập của Codex 01 trong workspace.
- `Data/validation.txt` ghi kiểm node hai LOD, số lượng tay/chân và tính duy nhất của thẻ. Unity, AURA runtime, HONOR và thẩm định lâm sàng chưa chạy.

## Nguồn và quyền phân phối

- Hạch bạch huyết nam HRA/HuBMAP v1.4, CC BY 4.0. Xem tác giả, nguồn, bản gốc và SHA256 trong `Source/HRA-lymph-male-v1.4.json` và `Data/lymph-hra.json`. Bản GLB trong R2 là bản giảm lưới.
- 20 mô hình giáo khoa và thẻ AURA do Codex 01 biên soạn cho BB. Phân phối bản bàn giao theo ủy quyền chủ dự án, không nhập lưới bên thứ ba cho 20 mô hình này.
- Các bộ chọn P0 giữ nguồn và điều kiện giấy phép ghi trong P0, gồm BodyParts3D, HRA, AA và wwPDB. Bộ chọn tim không sao chép FBX.
- Tham khảo giải phẫu [OpenStax Anatomy and Physiology 2e](https://openstax.org/details/books/anatomy-and-physiology-2e), [HRA](https://humanatlas.io/3d-reference-library), [NIH Glomerulus FTU](https://3d.nih.gov/entries/3DPX-023604) và [wwPDB](https://www.wwpdb.org/about/usage-policies).
