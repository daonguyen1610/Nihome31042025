# Data model: Chọn nhà cung cấp cần ít nhất 3 báo giá hoặc lý do

Có thay đổi model: hai cột trên `rfqs`. Migration `AddRfqFewQuotesJustification` đi cùng PR này.

## Rfq

| Trường | Giá trị |
|--------|---------|
| `Rfq.FewQuotesReasonType` | mới: `RfqFewQuotesReason?` (`ExclusiveSupplier`, `Other`), lưu chuỗi tối đa 30 ký tự, null. Có giá trị chỉ khi trao thầu với dưới 3 nhà cung cấp. |
| `Rfq.FewQuotesExplanation` | mới: `string?`, tối đa 2000 ký tự, null. Cùng điều kiện với loại lý do. |
| `Rfq.AwardReason` | có sẵn, không đổi. Lý do trao thầu chung. |

## RfqDocument

Không đổi cột. Tài liệu giải trình dùng `SourceSlot = "award-evidence"` trên `ProjectDocument` tương ứng, thay cho `"package"` của tài liệu gói.

## Quy tắc

- Số nhà cung cấp tính được = số `VendorId` khác nhau trong `CurrentBids` mà `WithdrawnAt` null, `ValidUntil >= now` và có lời mời của nhà cung cấp đang hoạt động.
- Dưới 3: `Rfq.FewQuotesReasonType` bắt buộc, `Rfq.FewQuotesExplanation` bắt buộc sau khi cắt khoảng trắng và tối thiểu 3 ký tự (cùng mức với `AwardReason`), ít nhất một và tối đa 20 tài liệu giải trình (`SourceSlot = "award-evidence"`).
- Từ 3 trở lên: ba trường trên không được lưu, dù request có gửi.
- Tài liệu giải trình là tài liệu nhóm Cung ứng đang hoạt động của cùng dự án, chưa gắn RFQ nào (cùng quy tắc `ValidateDocumentsAsync`).
- Cổng nhà cung cấp chỉ phục vụ RFQ `Issued`; tài liệu giải trình chỉ gắn khi trao thầu nên không bao giờ hiện ở đó.
- RFQ đã trao thầu trước thay đổi: hai cột mới null, không có tài liệu giải trình.
