# Implementation Plan: Chưa có BB-04 thì chưa mở nhật ký công trường

**Branch**: `feat/517-site-diary-gate` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/012-site-diary-handover-gate/spec.md`. Module spec: `specs/005-construction`. Issue: #517.

## Summary

Hai thay đổi nối với nhau. Một: Điều kiện khởi công luôn kiểm BB-03 (kế hoạch chất lượng, trường mới `QualityPlanDocumentId`) và BB-04 (trường có sẵn `SiteHandoverDocumentId`); ô "bắt buộc" của BB-04 bị bỏ. Hai: máy chủ từ chối tạo nhật ký công trường khi dự án chưa có BB-04 còn hiệu lực và chưa có nhật ký, với mã lỗi `SITE_DIARY_HANDOVER_REQUIRED`. Một cột mới ở `construction_preparations`, nên có thay đổi model; migration `LinkConstructionQualityPlanDocument` đi cùng PR này.

## Technical Context

**Language/Version**: C# 12 / .NET 8, EF Core 8; React 18 + TypeScript (`nihomeweb`).

**Primary Dependencies**: không thêm gói.

**Storage**: SQL Server. Thêm cột `QualityPlanDocumentId` (bigint, null, khóa ngoại tới `ProjectDocuments`, `Restrict`) vào `construction_preparations`.

**Testing**: unit (`nihomebackend.tests`: `ConstructionOperationsServiceTests`, `SiteDiaryServiceTests`), integration (`SiteDiariesControllerTests`, `ConstructionHandoverPipelineTests`), E2E live giữ chạy được (`admin-site-diary.spec.ts` và các spec có tạo nhật ký).

**Target Platform**: backend ASP.NET Core trong Docker Compose, frontend SPA.

**Project Type**: web-application (backend và frontend).

**Performance Goals**: cổng nhật ký thêm hai truy vấn nhỏ khi tạo nhật ký đầu tiên.

**Constraints**: máy chủ là nơi quyết định (Principle II); không đổi nhật ký đã có; migration `LinkConstructionQualityPlanDocument` đi cùng PR này.

**Scale/Scope**: một cột, một cổng, một ô giao diện, một mã lỗi bốn ngôn ngữ.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Nguyên tắc | Đánh giá |
|------------|----------|
| I. Hợp đồng nghiệp vụ | Đạt. Nguồn: `Gop_y_lap_trinh_v2` M-07 và QT-05 bước 1, 2 qua issue #517. Hai giả định chưa được Phòng CM xác nhận được ghi trong spec và PR. Sau khi gộp, FR-003 và FR-011 của spec 005 chuyển sang Implemented; mục Target nhật ký bỏ. |
| II. Máy chủ là nguồn quyền | Đạt. Cổng nằm trong `SiteDiaryService.CreateAsync`, gate khởi công trong `MissingReadinessAsync`. Giao diện chỉ giải thích. |
| III. ADMIN cấu hình giá trị | Đạt. Không có giá trị cấu hình mới. "BB-03 và BB-04 luôn bắt buộc" là quy tắc nghiệp vụ cố định theo issue, không phải giá trị ADMIN chỉnh. |
| IV. Toàn vẹn và lịch sử | Đạt. Cột nullable, đánh giá cũ giữ nguyên bản chụp. Dự án đã có nhật ký không bị chặn. Migration có lịch sử `Down` xoá cột. |
| V. Dùng được bởi nhân viên | Đạt. Thông báo chặn nói thiếu BB-04 và dẫn tới mục Điều kiện khởi công. Form nêu rõ hai chứng từ luôn bắt buộc. |
| VI. Bốn ngôn ngữ | Đạt. Chữ mới (nhãn BB-03, hướng dẫn, thông báo lỗi) có đủ vi, en, zh, ja trong seed i18n. |
| VII. Kiểm thử | Đạt. Unit cho cổng và gate, integration cho API nhật ký dưới vai Chỉ huy trưởng, fixture hiện có sửa để chạy qua cổng. |
| VIII. Thay đổi nhỏ nhất | Đạt. Giữ cột `SiteHandoverRequired` (ép true), không xoá cột, không thêm bảng. |

Không có vi phạm cần ghi vào Complexity Tracking.

## Project Structure

### Documentation (this feature)

```text
specs/012-site-diary-handover-gate/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/api.md
├── checklists/requirements.md
└── tasks.md             # tạo bởi /speckit-tasks
```

### Source Code (repository root)

```text
nihomebackend/Models/ConstructionOperations.cs                       # thêm QualityPlanDocumentId
nihomebackend/Data/AppDbContext.cs                                   # khóa ngoại cho cột mới
nihomebackend/Models/DTOs/Requests/ConstructionOperationsRequests.cs # thêm trường vào request
nihomebackend/Models/DTOs/Responses/ConstructionOperationsResponses.cs # thêm vào response
nihomebackend/Services/ConstructionOperationsService.cs              # gate luôn kiểm BB-03/BB-04, helper tĩnh
nihomebackend/Services/SiteDiaryService.cs                           # cổng BB-04 khi tạo nhật ký
nihomebackend/Data/Seeds/i18n/construction-operations.json           # chữ mới bốn ngôn ngữ
nihomebackend/Data/ConstructionSampleSeeder.cs                       # dữ liệu mẫu có BB-03/BB-04
nihomeweb/src/services/admin/types/operationalProjects.ts            # kiểu dữ liệu
nihomeweb/src/pages/admin/construction/CmPreparationSection.tsx      # ô BB-03, bỏ ô bắt buộc BB-04
nihomeweb/src/lib/apiError.ts                                        # ánh xạ mã lỗi mới
nihomebackend.tests/Services/*, nihomebackend.integration.tests/Controllers/*, nihomeweb/e2e/smoke/*  # test và fixture
specs/005-construction/spec.md, docs/user_guide.md, docs/application_developer.md                      # cập nhật
```

**Structure Decision**: sửa tại chỗ các file trên, không thêm service mới. Cổng nhật ký gọi một hàm tĩnh của `ConstructionOperationsService` để dùng chung quy tắc "tài liệu còn hiệu lực" thay vì sao chép.

## Complexity Tracking

Không có.
