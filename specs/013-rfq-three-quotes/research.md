# Research: Chọn nhà cung cấp cần ít nhất 3 báo giá hoặc lý do

## Cách đếm nhà cung cấp

**Quyết định**: dùng `CurrentBids` (bản sửa mới nhất của mỗi nhà cung cấp), giữ bản chưa rút (`WithdrawnAt == null`) và chưa quá hạn (`ValidUntil >= now`), có nhà cung cấp được mời và đang hoạt động. Số cần có là số nhà cung cấp, không phải số bản báo giá.

**Lý do**: `CurrentBids` đã gom theo nhà cung cấp nên 3 bản sửa của một nhà cung cấp chỉ ra một dòng. Điều kiện còn lại trùng định nghĩa "báo giá hiệu lực" mà `BatchAwardAsync` đã dùng khi kiểm từng dòng phân bổ. Nếu bản sửa mới nhất bị rút thì nhà cung cấp không được tính, vì báo giá hiện hành của họ đã rút.

**Phương án đã bỏ**: dùng `Eligible` (đòi báo giá phủ đủ mọi dòng RFQ). Issue nói "báo giá còn hiệu lực và chưa rút", không nói phủ đủ dòng.

## Chỗ lưu lý do

**Quyết định**: hai cột trên `rfqs`: `FewQuotesReasonType` (enum lưu chuỗi: `ExclusiveSupplier`, `Other`) và `FewQuotesExplanation`. Cột `AwardReason` và `OverrideReason` giữ nguyên, nên lý do dưới 3 báo giá tách khỏi lý do chọn điểm thấp hơn.

**Phương án đã bỏ**: nhét vào `AwardReason` (trộn với lý do trao thầu chung); bảng riêng (một lý do mỗi RFQ, không cần).

## Tài liệu giải trình

**Quyết định**: gắn bằng `RfqDocument` (không có `RfqBidId`) qua `Attach`, với vị trí `SourceSlot = "award-evidence"` thay cho `"package"`. Không thêm cột. Chi tiết RFQ cho nhân viên tách các tài liệu có vị trí này thành danh sách `awardEvidence`, và danh sách `documents` bỏ chúng.

**Cổng nhà cung cấp**: cả danh sách tài liệu và tải xuống đòi RFQ ở trạng thái `Issued`, còn tài liệu giải trình chỉ gắn lúc trao thầu, khi RFQ đã qua `Issued` và không quay lại. Nhà cung cấp không thể thấy chúng. Không thêm bộ lọc thứ hai; một test giữ bất biến: sau khi trao thầu, cổng nhà cung cấp không trả gì.

**Phương án đã bỏ**: cột `RfqDocument.Kind` (thêm cột mà bất biến trạng thái đã đủ); bảng riêng.

## Lịch sử RFQ

**Quyết định**: thêm sự kiện riêng `few-quotes-exclusive-supplier` hoặc `few-quotes-other` (theo loại lý do) với nội dung "loại lý do: giải trình", ghi cùng transaction với sự kiện `batch-awarded`. Bản chụp trao thầu (`AwardSnapshotJson`) thêm số nhà cung cấp, loại lý do, giải trình và mã tài liệu.

**Lý do**: sự kiện `batch-awarded` đã gộp lý do trao thầu và lý do điểm thấp hơn vào một chuỗi. Một sự kiện riêng giữ hai lý do tách bạch trong lịch sử.

## Mã lỗi

**Quyết định**: `RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED` cho thiếu loại lý do, giải trình hoặc tài liệu, kèm số nhà cung cấp tính được và số cần có. `ProcurementOperationException` đã có tham số mã; `RfqsController` hiện chỉ trả `message`, nên thêm `code` ở đường trao thầu. Mã được ánh xạ ở `CODED_ERRORS` với giá trị tham số.

## Giao diện

**Quyết định**: form trao thầu dùng `quotedVendorCount` và `minimumQuotedVendors` do server trả về (cùng một phép đếm với lúc trao thầu) và hiện khối "Lý do trao thầu dưới 3 báo giá" khi dưới 3. Chọn tài liệu dùng lại danh sách và đường tải lên của form báo giá. Màn hình chi tiết RFQ nháp hiện cảnh báo khi `invitedCount < 3`; nút phát hành không đổi.

Máy chủ vẫn quyết định. Nếu giao diện đếm sai, máy chủ từ chối và thông báo nêu số thật.

## Người trao thầu không có quyền tải lên

**Giả định đã ghi**: Ban giám đốc chọn từ tài liệu Cung ứng chưa gắn; nếu chưa có, màn hình nói rõ cần nhờ Cung ứng tải lên. Không đổi quyền tải lên của ai.
