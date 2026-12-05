# Tasks: Chọn nhà cung cấp cần ít nhất 3 báo giá hoặc lý do

**Input**: `specs/013-rfq-three-quotes/` (plan.md, spec.md, research.md, data-model.md, contracts/api.md, quickstart.md)

**Tests**: bắt buộc theo hiến pháp (Principle VII). Dự án chạy test bằng CI; báo cáo ghi rõ test nào chưa chạy cục bộ.

**Format**: `- [ ] ID [P?] [Story] Mô tả kèm đường dẫn file`

## Phase 1: Foundational (cột lý do và hợp đồng dữ liệu)

- [X] T001 Thêm enum `RfqFewQuotesReason` (`ExclusiveSupplier`, `Other`) và hai trường `Rfq.FewQuotesReasonType`, `Rfq.FewQuotesExplanation` vào `nihomebackend/Models/Rfq.cs` theo [data-model.md](data-model.md) (`Rfq.FewQuotesReasonType`, `Rfq.FewQuotesExplanation`), và cấu hình cột (chuỗi tối đa 30 và 2000) trong `nihomebackend/Data/RfqModelConfiguration.cs`.
- [X] T002 Thêm `FewQuotesReasonType`, `FewQuotesExplanation`, `FewQuotesDocumentIds` vào `RfqBatchAwardRequest` trong `nihomebackend/Models/DTOs/Requests/RfqRequests.cs` theo [contracts/api.md](contracts/api.md), và `FewQuotesReasonType`, `FewQuotesExplanation`, `AwardEvidence` vào `RfqDetailResponse` trong `nihomebackend/Models/DTOs/Responses/RfqResponses.cs`.
- [X] T003 [P] Thêm các trường mới vào `RfqDetail` và `RfqBatchAwardDraft` trong `nihomeweb/src/services/rfqApi.ts`.

## Phase 2: User Story 1 - Trao thầu dưới 3 báo giá phải có lý do và tài liệu (P1)

**Mục tiêu**: server đòi loại lý do, giải trình và tài liệu khi dưới 3 nhà cung cấp, kể cả qua API.

**Kiểm tra độc lập**: quickstart kịch bản 2 đến 5.

- [X] T004 [US1] Trong `nihomebackend/Services/RfqService.cs`: thêm hàm đếm nhà cung cấp theo [research.md](research.md) (`CurrentBids`, chưa rút, chưa quá hạn, được mời và đang hoạt động); trong `BatchAwardAsync` dưới 3 thì đòi loại lý do, giải trình tối thiểu 3 ký tự và 1 đến 20 tài liệu hợp lệ (`ValidateDocumentsAsync`), lưu hai trường, gắn tài liệu bằng `Attach` với `SourceSlot = "award-evidence"`, ghi sự kiện `few-quotes-exclusive-supplier` hoặc `few-quotes-other` theo loại lý do, thêm số nhà cung cấp, loại lý do, giải trình và mã tài liệu vào `AwardSnapshotJson`; từ 3 thì bỏ qua ba trường; `Map` tách `awardEvidence` khỏi `documents`.
- [X] T005 [US1] Trong `nihomebackend/Controllers/RfqsController.cs`: đường trao thầu trả `{ message, code, params }` từ `ProcurementOperationException` (thêm `Values` tùy chọn vào `nihomebackend/Services/IProcurementService.cs`), mã `RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED` với `count` và `required`.
- [X] T006 [P] [US1] Thêm `RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED` vào `CODED_ERRORS` trong `nihomeweb/src/lib/apiError.ts` (có giá trị tham số), và seed bốn ngôn ngữ trong `nihomebackend/Data/Seeds/i18n/`: thông báo lỗi, tiêu đề khối lý do, hai loại lý do, nhãn giải trình, hướng dẫn tài liệu, nhãn sự kiện `rfq.event.few-quotes-exclusive-supplier` và `rfq.event.few-quotes-other`, nhãn hiển thị lý do trong chi tiết RFQ.
- [X] T007 [US1] Trong `nihomeweb/src/pages/admin/procurement/RfqForms.tsx`: form trao thầu dùng `quotedVendorCount` và `minimumQuotedVendors` do server trả về và hiện khối lý do khi dưới 3 (chọn loại, giải trình, chọn tài liệu từ `references.documents` và tải lên bằng `onUpload`, dùng lại bộ chọn tệp của form báo giá); khi không có tài liệu nào thì nói cần tài liệu Cung ứng đã tải lên; kiểm trước khi gửi. Trong `nihomeweb/src/pages/admin/procurement/RfqPage.tsx`: truyền `references` và `onUpload` cho form trao thầu, hiện loại lý do, giải trình và tài liệu giải trình trong chi tiết RFQ đã trao thầu.
- [X] T008 [P] [US1] Đã chuyển sang test tích hợp: `RfqService` chưa có test đơn vị và cần cả `AppDbContext` thật, thông báo, email, tài liệu, nên các ca đếm và từ chối nằm trong `RfqsControllerTests.cs` (`FewQuotes_NeedReasonExplanationAndDocument_...`, `ThreeQuotingSuppliers_...`, `ExpiredQuotation_...`). Ca gốc: 2 nhà cung cấp không lý do bị từ chối với mã và RFQ không đổi; thiếu giải trình hoặc thiếu tài liệu bị từ chối; đủ thì thành công, có sự kiện `few-quotes-exclusive-supplier` và `AwardReason` cùng lý do điểm thấp hơn vẫn riêng; 3 nhà cung cấp thì không đòi và bỏ qua lý do gửi lên; 3 bản sửa của một nhà cung cấp tính là 1; báo giá đã rút, hết hạn, nhà cung cấp ngừng hoạt động không tính; tài liệu của dự án khác hoặc đã gắn RFQ khác bị từ chối.
- [X] T009 [US1] Test tích hợp trong `nihomebackend.integration.tests/Controllers/RfqsControllerTests.cs` và `RfqProcurementPipelineTests.cs`: dưới vai Ban giám đốc, trao thầu 2 báo giá không lý do trả 400 mã `RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED` kèm `params`; có lý do và tài liệu do Cung ứng tải lên thì thành công và chi tiết RFQ có `awardEvidence`, `documents` không chứa chúng; cổng nhà cung cấp không trả gì sau trao thầu; người ngoài quyền `proc.rfqs.award` bị 403.
- [X] T010 [US1] Sửa các test hiện có trao thầu với dưới 3 nhà cung cấp trong `nihomebackend.tests`, `nihomebackend.integration.tests` và `nihomeweb/e2e/smoke` để có thêm báo giá hoặc có lý do và tài liệu.

## Phase 3: User Story 2 - Cảnh báo sớm khi phát hành mời dưới 3 nhà cung cấp (P2)

**Mục tiêu**: người phát hành biết sớm, vẫn phát hành được.

**Kiểm tra độc lập**: quickstart kịch bản 1.

- [X] T011 [US2] Trong `nihomeweb/src/pages/admin/procurement/RfqPage.tsx`: RFQ nháp có `detail.header.invitedCount < 3` thì hiện cảnh báo nêu số nhà cung cấp đang mời và điều sẽ cần khi trao thầu, nút phát hành không đổi; seed bốn ngôn ngữ cho chữ cảnh báo trong `nihomebackend/Data/Seeds/i18n/`.

## Phase 4: Polish

- [X] T012 Cập nhật `specs/006-procurement-boq/spec.md` (kịch bản 5 của User Story 3 và FR-008 nêu quy tắc dưới 3 báo giá, trạng thái Implemented), `docs/user_guide.md` (trao thầu và phát hành RFQ) và `docs/application_developer.md` (request, response, mã lỗi, cột mới).
- [ ] T013 Chạy `python3 .claude/skills/plain-writing/check.py` trên mọi file văn bản đã viết; `npm run format` rồi `npm run format:check`, `npm run lint` trong `nihomeweb`; `dotnet format` và `dotnet build` cho các dự án .NET đã đổi; `git diff --check`.
- [ ] T014 Chạy `senior-business-analyst` rồi `business-functional-qa`; ghi giới hạn nếu tự kiểm tra.
- [ ] T015 Mở PR (không thêm dòng attribution Claude): nêu thay đổi model (hai cột trên `rfqs`, kèm migration `AddRfqFewQuotesJustification`), hai giả định chưa xác nhận, các test chưa chạy cục bộ.

## Dependencies

T001 → T002 → T003. T004 → T005 → T006, T007 → T008, T009 → T010. T011 sau T003. Phase 2 và Phase 3 cùng sửa `RfqPage.tsx`, làm tuần tự.

## Implementation strategy

MVP là Phase 1 và Phase 2 (máy chủ chặn và form nhận lý do). Phase 3 là cảnh báo. T010 là phần dễ vỡ nhất: test hiện có trao thầu với một hoặc hai báo giá sẽ đỏ vì quy tắc mới.
