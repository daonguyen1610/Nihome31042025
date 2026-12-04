# Data model: Mẫu QA/QC có sẵn từ biểu mẫu ISO

Không đổi model, không có migration. Tính năng chỉ thêm dòng vào bảng `qa_qc_templates` (`QaQcTemplate`).

## Dòng seed

| Cột | Giá trị |
|-----|---------|
| `Code` | `BB07-I010-NN`, `NN` = 01 đến 19 (tối đa 60 ký tự) |
| `Version` | 1 |
| `NameVi` | tiêu đề biểu mẫu, ví dụ "Biên bản nghiệm thu đào đất" |
| `Name`, `NameZh`, `NameJa` | tên Anh, Trung, Nhật có nội dung thật (tối đa 200 ký tự mỗi cột) |
| `SchemaJson` | `{"schemaVersion":1,"sourceForm":"I010-NN Rev 01.08.06","items":[{"code":"1","title":"..."}]}` |
| `IsPublished` | true |
| `PublishedAt` | thời điểm nạp (UTC) |
| `CreatedByUserId` | 0 (hệ thống) |
| `CreatedAt` | thời điểm nạp (UTC) |

## Quy tắc

- Mỗi hạng mục có `code` (số thứ tự của biểu mẫu) và `title` (tên công việc). Không có `acceptanceCriteria`.
- Mã hạng mục không trùng nhau trong một mẫu. `BB07-I010-05` dùng `I.1` đến `I.10` và `II.1` đến `II.5`.
- Seeder chỉ thêm mẫu khi chưa có dòng nào cùng `Code`, ở bất kỳ phiên bản nào.
- Hồ sơ QA/QC giữ `TemplateSnapshotJson` nên không đổi khi mẫu đổi.

## Dữ liệu nguồn

| Mã mẫu | Biểu mẫu | Số hạng mục |
|--------|----------|-------------|
| BB07-I010-01 | Đào đất | 10 |
| BB07-I010-02 | Đổ bêtông lót | 10 |
| BB07-I010-03 | Cốp pha | 14 |
| BB07-I010-04 | Cốt thép | 11 |
| BB07-I010-05 | Đổ bêtông | 15 (2 phần) |
| BB07-I010-06 | Lấp hố đào | 9 |
| BB07-I010-07 | Gia công kết cấu thép | 10 |
| BB07-I010-08 | Lắp dựng kết cấu thép | 14 |
| BB07-I010-09 | Sơn cấu kiện thép | 11 |
| BB07-I010-10 | Lắp vách, mái tôn | 13 |
| BB07-I010-11 | Tường xây | 15 |
| BB07-I010-12 | Tô trát | 14 |
| BB07-I010-13 | Sơn nước | 13 |
| BB07-I010-14 | Lắp trần, vách | 12 |
| BB07-I010-15 | Ốp gạch | 11 |
| BB07-I010-16 | Ốp lát đá | 13 |
| BB07-I010-17 | Sơn epoxy | 12 |
| BB07-I010-18 | Lát gạch | 11 |
| BB07-I010-19 | Lát gạch vỉa hè | 11 |
