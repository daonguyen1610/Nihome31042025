# Implementation Plan: Chọn nhà cung cấp cần ít nhất 3 báo giá hoặc lý do

**Branch**: `feat/523-rfq-three-quotes` | **Date**: 2026-12-05 | **Spec**: [spec.md](spec.md)

**Input**: `specs/013-rfq-three-quotes/spec.md`. Module spec: `specs/006-procurement-boq`. Issue: #523.

## Summary

`RfqService.BatchAwardAsync` đếm nhà cung cấp có báo giá hiện hành còn hiệu lực. Dưới 3 thì đòi loại lý do, giải trình và ít nhất một tài liệu; từ 3 thì giữ nguyên. Lý do và tài liệu lưu trên RFQ, tài liệu đánh dấu bằng vị trí riêng `award-evidence`. Màn hình trao thầu hiện khối lý do khi dưới 3, màn hình phát hành hiện cảnh báo khi mời dưới 3. Hai cột mới trên `rfqs`; migration làm riêng sau cả lô.

## Technical Context

**Language/Version**: C# 12 / .NET 8, EF Core 8; React 18 + TypeScript.

**Storage**: SQL Server. Thêm `rfqs.FewQuotesReasonType` (chuỗi 30, null) và `rfqs.FewQuotesExplanation` (nvarchar 2000, null).

**Testing**: integration `RfqsControllerTests` và `RfqProcurementPipelineTests`. `RfqService` chưa có test đơn vị và cần `AppDbContext`, thông báo, email, tài liệu, nên phần đếm nằm trong test tích hợp.

**Constraints**: máy chủ quyết định (Principle II); không đổi RFQ đã trao thầu; migration `AddRfqFewQuotesJustification` đi cùng PR này.

**Scale/Scope**: một quy tắc, ba trường dữ liệu, một khối form, một cảnh báo, một mã lỗi bốn ngôn ngữ.

## Constitution Check

| Nguyên tắc | Đánh giá |
|------------|----------|
| I. Hợp đồng nghiệp vụ | Đạt. Nguồn M-11 và QT-09 bước 2 qua issue #523. Hai giả định chưa xác nhận nằm trong spec và PR. Chính PR này cập nhật FR-008, bảng trạng thái giao hàng, sơ đồ luồng và mục Target của spec 006. |
| II. Máy chủ là nguồn quyền | Đạt. Đếm và đòi lý do nằm trong `BatchAwardAsync`. Giao diện chỉ giải thích và dùng cùng công thức đếm. |
| III. ADMIN cấu hình giá trị | Đạt với một ghi nhận. Ngưỡng 3 và hai loại lý do cố định theo issue, không phải giá trị ADMIN chỉnh theo spec. Ghi vào Complexity Tracking. |
| IV. Toàn vẹn và lịch sử | Đạt. Cột nullable, RFQ cũ không đổi. Lý do vào lịch sử RFQ và bản chụp trao thầu, trong cùng transaction với trao thầu. |
| V. Dùng được bởi nhân viên | Đạt. Cảnh báo sớm khi phát hành. Thông báo từ chối nêu số báo giá và việc cần làm. |
| VI. Bốn ngôn ngữ | Đạt. Chữ mới có đủ vi, en, zh, ja trong seed i18n. |
| VII. Kiểm thử | Đạt. Test tích hợp cho đếm, đòi lý do và API dưới vai Ban giám đốc và Cung ứng. |
| VIII. Thay đổi nhỏ nhất | Đạt. Dùng lại `RfqDocument`, `ValidateDocumentsAsync`, `Attach`, `Event`. |

## Project Structure

### Documentation (this feature)

```text
specs/013-rfq-three-quotes/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/api.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
nihomebackend/Models/Rfq.cs                                  # enum lý do và hai cột mới
nihomebackend/Data/RfqModelConfiguration.cs                  # cấu hình cột mới
nihomebackend/Models/DTOs/Requests/RfqRequests.cs            # trường lý do trong RfqBatchAwardRequest
nihomebackend/Models/DTOs/Responses/RfqResponses.cs          # lý do và tài liệu giải trình trong chi tiết RFQ
nihomebackend/Services/RfqService.cs                         # đếm, kiểm, lưu, lịch sử, tách tài liệu giải trình
nihomebackend/Controllers/RfqsController.cs                  # trả mã lỗi
nihomebackend/Data/Seeds/i18n/*.json                         # chữ mới bốn ngôn ngữ
nihomeweb/src/services/rfqApi.ts                             # kiểu dữ liệu
nihomeweb/src/lib/apiError.ts                                # ánh xạ mã lỗi
nihomeweb/src/pages/admin/procurement/RfqForms.tsx           # khối lý do ở form trao thầu
nihomeweb/src/pages/admin/procurement/RfqPage.tsx            # cảnh báo khi phát hành, hiện lý do trong chi tiết
nihomebackend.tests/*, nihomebackend.integration.tests/*     # test
specs/006-procurement-boq/spec.md, docs/user_guide.md, docs/application_developer.md
```

**Structure Decision**: sửa tại chỗ, không thêm service. Chọn tài liệu dùng lại danh sách tài liệu Cung ứng chưa gắn và đường tải lên của form báo giá.

## Complexity Tracking

| Ngoại lệ | Vì sao cần | Phương án đơn giản hơn đã bỏ |
|----------|-----------|------------------------------|
| Ngưỡng 3 và hai loại lý do cố định trong code (Principle III) | Issue và QT-09 ghi cứng ngưỡng 3 và hai loại lý do; chưa có yêu cầu ADMIN chỉnh | Thêm cài đặt ADMIN cho ngưỡng và danh mục lý do: quá lớn, chưa ai yêu cầu. Nâng lên khi Cung ứng muốn đổi. |
