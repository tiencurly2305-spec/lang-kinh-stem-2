# Lăng Kính STEM 2.0 · Kho tham khảo V26

Codex · 31/12/2026 · Issue #19 · nhánh `codex/v26-resource-library`. Nền `bdb253e8bd8161d45600c2f9cedc3d977bfbe5de`. Đây là bộ chọn tài nguyên dùng bên ngoài Unity. Không đưa cả thư mục vào Assets.

**Đọc [GIAO-VIEC.md](GIAO-VIEC.md) trước.** Mỗi nhóm chỉ tải các ID của mình. Có sáu GLB được chọn để thử, tổng 7.992.920 byte. Bản ZIP chứa công cụ, danh mục và tài liệu. Tệp GLB lấy từ nguồn gốc khi có lệnh tải. Không tự cài thư viện, chạy mã tải về hay ghi vào Unity.

## Mở nhanh

Giải nén vào thư mục riêng, mở terminal tại thư mục có fetch.py. Dùng Python từ 3.9, không cần pip. Trên Windows có thể thay python bằng py -3.

```sh
python fetch.py BIO-007
python fetch.py BIO-007 --download
```

Lệnh đầu tra cứu ngoại tuyến. Lệnh sau chỉ tải vào Downloads/STEM-review trong thư mục người dùng. Chọn nơi khác bằng --out. Đối chiếu số byte và SHA-256 trước khi lưu. Nếu lỗi, giữ nguyên tệp cũ và báo ID. Không bỏ bước kiểm tra. Chỉ chạy công cụ từ bản commit đã đối chiếu. Có thể tải thủ công bằng liên kết ở bảng giao việc rồi so SHA-256 trong catalog.csv.

## Cách đọc dữ liệu

- [catalog.csv](catalog.csv) gồm 112 ID sau khi chuẩn hóa các dấu phẩy trong tên và ghi chú. Trường *_reported và name lấy từ báo cáo. direct_url dùng đường dẫn đã hiệu chỉnh nếu có. Trường repo_spdx theo GitHub của kho mẹ, không xác nhận quyền với từng tệp. tri_mesh_recheck đếm tam giác từ accessor trên từng mesh, chưa nhân số instance, chưa đo GPU.
- STAGE_ONLY (6) được tải thử. RESERVE (21) tải lại khớp nhưng trùng công dụng, nặng hoặc chưa cần. CHECK_EXISTING (7) trùng URL trong manifest dự án, cần so phiên bản trước. REFERENCE (42) chỉ tra cứu. HOLD (16) cần rà điều kiện tái sử dụng, dữ liệu giọng nói hoặc thông tin giấy phép. REVIEW (20) có lỗi, chưa kiểm hoặc nội dung chưa ổn định.
- 29 GLB đã đọc header, bảng mesh và tính SHA-256. Có 2 GLB trùng nguồn với dự án. 27 GLB còn lại được tải lại và so byte cùng mã băm. REPO_ONLY chỉ tra metadata kho, PAGE_ONLY chỉ nhận trang web. Chưa xác thực tag, runtime hay giấy phép từng tệp trong các mục này.
- [PRIORITY-20.md](PRIORITY-20.md) ghi thứ tự tác giả đề xuất. [RESEARCH-ORIGINAL.txt](RESEARCH-ORIGINAL.txt) là tài liệu đầu vào nguyên văn, chỉ dùng tham khảo. Không coi ví dụ manifest, lệnh, số poly, tỷ lệ an toàn hay tuyên bố giấy phép trong đó là kết luận kiểm định.
- [SHA256SUMS](SHA256SUMS) dùng kiểm tra bộ tài liệu sau giải nén. SHA của GLB nằm riêng trong catalog.csv.

## Sai lệch cần tránh

- CHM-012 trả về SDF khác mã băm khi tải lại. CHM-013, CHM-014 và GEO-002 trả HTTP 503 khi thử. GEO-005 chưa xác nhận đúng JPEG. BIO-009 vượt hạn mức đọc thử 35 MB. Tạm giữ các mục này.
- GEO-006 đã sửa đường dẫn NASA bị 404 và kiểm lại GLB. Hoãn vì 199.521 tam giác, 44 ảnh nhúng và cần giải nén Draco. BIO-002/003 mỗi tệp trên một triệu tam giác và yêu cầu meshopt. BIO-004 có 14 mesh, không tự thay cho tim 38 cấu trúc hiện có.
- Trước khi thêm model, đối chiếu Assets/External/Grap/Manifests/grap-models-manifest.json và ba manifest Gemini trong ChemistryMR/Data, PhysicsMathMR/Data, HeartG12/Data. Giữ tủ, bàn, buret, bình, ống nghiệm, đũa khuấy, bộ giải phẫu, tim, phổi, gan, nam châm, địa cầu, núi lửa và hệ Mặt Trời đang có. Dùng hình cầu Unity cho viên bi. Không tự thêm pipeline XR, camera, ASR, shader hoặc package từ báo cáo.
- Chưa phê duyệt phát hành bất kỳ tài nguyên mới nào. Phải lưu được nguồn, tác giả, giấy phép cho model và texture cụ thể, điều kiện ghi công, thay đổi và log. Chưa rõ thì chỉ giữ ngoài Unity. Nguồn đối chiếu ban đầu gồm [Mint](https://github.com/mintdotgg/free-3d-models), [HRA](https://humanatlas.io/), [NASA](https://github.com/nasa/NASA-3D-Resources).
- Phạm vi kiểm tra là dữ liệu tĩnh và tải lại trên Linux. Unity, hiệu năng HONOR, H09, 6DoF, CAST thực tế và quyền tái phân phối từng asset đều chưa nghiệm thu. Không thay đổi API 0.2, ID Unity 0–15, MR-01 63/62 U04 tắt, H09 28, 448 clip, 39 chất, 38 cấu trúc tim hoặc DEVELOPMENT_BUILD. Không build APK, không merge main/develop.
