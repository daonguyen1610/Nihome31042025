# Hợp đồng API: trao thầu RFQ

## POST trao thầu theo lô của RFQ

Đường dẫn, quyền `proc.rfqs.award` và các trường hiện có không đổi. Request `RfqBatchAwardRequest` thêm:

- `fewQuotesReasonType`: `"ExclusiveSupplier"` hoặc `"Other"`, tùy chọn.
- `fewQuotesExplanation`: chuỗi tối đa 2000 ký tự, tùy chọn.
- `fewQuotesDocumentIds`: danh sách mã tài liệu, tối đa 20, tùy chọn.

Khi số nhà cung cấp tính được dưới 3 mà thiếu loại lý do, giải trình hoặc tài liệu, trả `400`:

```json
{
  "message": "Only 2 suppliers have a current quotation; at least 3 are required. Choose a reason type, write an explanation and attach at least one document.",
  "code": "RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED",
  "params": { "count": 2, "required": 3 }
}
```

RFQ không đổi và không có sự kiện nào được ghi. Tài liệu không hợp lệ (dự án khác, đã xóa, đã gắn RFQ khác, trùng nhau hoặc quá 20) trả `400` với mã `RFQ_DOCUMENTS_INVALID`.

Từ 3 nhà cung cấp trở lên, ba trường mới bị bỏ qua.

## GET chi tiết RFQ

`RfqDetailResponse` thêm:

- `fewQuotesReasonType`: chuỗi hoặc null.
- `fewQuotesExplanation`: chuỗi hoặc null.
- `awardEvidence`: danh sách `{ id, name }` tài liệu giải trình.
- `minimumQuotedVendors`: số nhà cung cấp tối thiểu (3).
- `quotedVendorCount`: số nhà cung cấp server đã đếm cho ngưỡng đó, để màn hình không tự đếm lại.

Danh sách `documents` hiện có không chứa tài liệu giải trình. `events` có thêm hành động `few-quotes-exclusive-supplier` hoặc `few-quotes-other`.

## Cổng nhà cung cấp

Không đổi hợp đồng. Cổng không liệt kê và không cho tải tài liệu có `SourceSlot = award-evidence`, kể cả khi cổng còn mở.
