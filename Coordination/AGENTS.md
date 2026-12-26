# Lăng Kính STEM 2.0 · điều phối I13
Đọc DOC-TRUOC.txt về giới hạn University 18+ và bảo mật. Phiên bản 0.3.4 trong tài liệu đó là lịch sử. Đọc COLLABORATION.md, PROJECT-SPEC.md, MASTER-ARCHITECTURE.md, API-CONTRACTS, DESIGN-SYSTEM, TASK-BOARD, INTEGRATION-STATUS, KNOWN-ISSUES, DECISIONS và checkpoint gần nhất trước khi sửa. Không sửa hoặc xóa kết quả cũ.

Mỗi phiên nhận một Issue, dùng worktree riêng. Trước thay đổi lớn, kiểm tra status, stash và HEAD. Bảo toàn cả tệp chưa commit bên ngoài kho nếu cần. Tạo tag recovery/<nhóm>-<mốc> tại HEAD sạch trước khi sửa. Dừng nếu có phân kỳ, đối chiếu diff trước khi nhập.
Cấm ghi thẳng main, tự duyệt, auto-merge, force push và sửa ngoài phạm vi không qua review. Giữ API 0.2, ID Unity 0–15 và DEVELOPMENT_BUILD. Không lộ khóa, thông tin ghép phiên, dữ liệu học viên, cache hoặc APK. Đồng bộ cards.json khi sửa thẻ. Không thay LessonPanel bằng bản cũ.
Sau mỗi checkpoint ghi HANDOFF/<nhóm>/<mốc>.md theo templates/HANDOFF-TEMPLATE.md, cập nhật Issue và PR kèm SHA, bằng chứng, lỗi và phần chưa chạy.
