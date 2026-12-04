# Research: Mẫu QA/QC có sẵn từ biểu mẫu ISO

## Nguồn BB-06 và BB-07

**Quyết định**: BB-07 lấy từ 19 biểu mẫu `TC-M28` (Excel `.xls`, thư mục `TC-M28-Biên bản nghiệm thu nội bộ/`, mã `I010-01` đến `I010-19`). BB-06 hoãn.

**Lý do**: tài liệu quy trình ghi BB-06 là `TC-TCNTBG-M01` đến `M07` và BB-07 là `TC-NTCV`, `TC-NTGD`, `TC-NTBG`, `M11`, nhưng thư mục `docs/Nicon/ISO/` (170 file) không có file nào mang các mã đó. Chỉ có `TC-M24` (một biên bản nghiệm thu hoàn thành đã điền của dự án Kumgang Vina, không phải checklist) và `TC-M28`. Chủ sở hữu chọn TC-M28 làm nguồn BB-07 và bỏ BB-06 (04/12/2026).

**Phương án đã bỏ**: dùng `TC-M24` (không có checklist, chỉ có bảng khối lượng đã điền); tự soạn tiêu chí (vi phạm FR-002).

### Trạng thái giao hàng (Principle I)

| Hạng mục | Trạng thái | Ghi chú |
|----------|-----------|---------|
| BB-07 nghiệm thu nội bộ theo loại công việc (19 mẫu TC-M28) | Implemented khi PR gộp | Nghiệm thu với chủ đầu tư, theo giai đoạn, chạy thử thiết bị và hoàn thành (`TC-NTGD`, `TC-NTBG`, `M11`) chưa có file: Partial |
| BB-06 lấy mẫu, thí nghiệm, nghiệm thu vật liệu | Target | Thiếu `TC-TCNTBG-M01` đến `M07`. Cần NICON gửi file |

## Đọc file `.xls` và đổi font VNI

**Quyết định**: dùng Excel COM trên máy phát triển để đọc cột "Stt" và "Tên công việc" của sheet đầu tiên, rồi một script Python một lần đổi chữ VNI sang Unicode và ghi JSON. Người làm duyệt toàn bộ kết quả bằng mắt. Script không đưa vào repo; file JSON là sản phẩm được duyệt.

**Lý do**: file là `.xls` nhị phân, chữ lưu bằng font VNI (ví dụ `Bieân baûn nghieäm thu` là "Biên bản nghiệm thu"). Container backend không có công cụ đọc `.xls`. Chuyển một lần nên không cần thêm thư viện.

**Kiểm tra bộ chuyển**: sau khi chuyển, quét toàn bộ 229 hạng mục tìm ký tự không thuộc bảng chữ Việt. Chỉ còn một chỗ ngoại lệ: dòng 1 của `I010-01` có `Baûûn` (dấu hỏi gõ hai lần trong file nguồn), được chép thành "Bản".

**Quy tắc chép**:

- Giữ nguyên chữ nguồn, kể cả lỗi chính tả của biểu mẫu ("triễn", "lổ", "mẩu"). Không sửa, không thêm.
- Chuỗi nhiều dấu cách liền nhau gộp thành một.
- Chỉ lấy cột "Stt" và "Tên công việc". Cột "GSKT kiểm tra" để trống trong biểu mẫu (ô ký) nên không thành tiêu chí. Hạng mục không có `acceptanceCriteria`.
- Biểu mẫu `I010-05` (đổ bêtông) có hai phần "I. Trước khi đổ bêtông" (10 mục) và "II. Sau khi đổ bêtông" (5 mục), số thứ tự chạy lại từ 1. Mã hạng mục là `I.1` đến `I.10` và `II.1` đến `II.5` để không trùng.
- Sheet đầu tiên là biểu mẫu. `I010-09` còn bốn sheet phụ (`15.02.2006`, `14.02`, `Sheet2`, `Sheet3`) không thuộc biểu mẫu, bỏ qua.

## Tiêu chí đạt (`acceptanceCriteria`)

**Quyết định**: để trống trong seed.

**Lý do**: API tạo mẫu bắt buộc mỗi hạng mục có tiêu chí, nhưng kiểm tra kết quả hồ sơ thì không (`ValidateQaQcChecklistResults` gọi với `requireAcceptanceCriteria: false`). Biểu mẫu ISO không có cột tiêu chí; thêm vào là bịa. Hệ quả: khi Phòng CM tạo phiên bản mới qua API, họ phải điền tiêu chí cho từng hạng mục. Đó là hành vi hiện có, nên không đổi.

## Cách nạp không ghi đè

**Quyết định**: seeder đọc tập mã mẫu đang có (mọi phiên bản), chỉ thêm mẫu có mã chưa nằm trong tập đó, với `Version = 1`, `IsPublished = true`.

**Lý do**: `CreateTemplateAsync` tính phiên bản mới là `MAX(Version) + 1` theo mã, nên phiên bản Phòng CM tạo nằm cùng mã với dòng seed. Kiểm tra "mã đã tồn tại" bảo vệ cả mẫu gốc đã bị sửa lẫn phiên bản mới. Chỉ mục duy nhất `(Code, Version)` chặn trùng nếu hai tiến trình khởi động cùng lúc.

**Hệ quả chấp nhận**: nếu Phòng CM xóa hẳn một mẫu seed (chưa có hồ sơ tham chiếu), lần khởi động sau nó được nạp lại. Hiện không có chức năng xóa mẫu trong giao diện, nên không xử lý thêm.

**Phương án đã bỏ**: migration dữ liệu (không cần, và hiến pháp cho phép seed đặt giá trị ban đầu); cập nhật mẫu cũ khi nội dung seed đổi (ghi đè công việc của Phòng CM).

## Mã mẫu

**Quyết định**: `BB07-I010-NN` với `NN` từ 01 đến 19.

**Lý do**: ngắn hơn 60 ký tự, mang mã BB của issue và mã biểu mẫu ISO nên truy ngược được (SC-004). Không trùng `QA-SAMPLE-*` của dữ liệu mẫu phát triển.

## Người tạo

**Quyết định**: `CreatedByUserId = 0` (hệ thống).

**Lý do**: cột không có khóa ngoại và API không trả về cột này. Seeder chạy ở mọi môi trường, kể cả khi chưa có người dùng nào.

## Tên bốn ngôn ngữ

**Quyết định**: tiếng Việt lấy từ tiêu đề biểu mẫu ("Biên bản nghiệm thu đào đất"). Tiếng Anh, Trung, Nhật theo mẫu "{loại công việc} acceptance record", "{loại công việc}验收记录", "{loại công việc}検収記録", do người làm dịch.

**Lý do**: biểu mẫu chỉ có tiếng Việt. Nguyên tắc VI cấm để trống hay dùng chỗ giữ chỗ. Bản dịch cần NICON rà soát; sửa được trong Dịch nội dung mà không đổi mã.
