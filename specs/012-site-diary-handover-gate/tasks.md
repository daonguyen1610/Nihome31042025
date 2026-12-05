# Tasks: Chưa có BB-04 thì chưa mở nhật ký công trường

**Input**: `specs/012-site-diary-handover-gate/` (plan.md, spec.md, research.md, data-model.md, contracts/api.md, quickstart.md)

**Tests**: bắt buộc theo hiến pháp (Principle VII). Dự án chỉ chạy test bằng CI; báo cáo ghi rõ test nào chưa chạy cục bộ.

**Format**: `- [ ] ID [P?] [Story] Mô tả kèm đường dẫn file`

## Phase 1: Foundational (cột BB-03 và hợp đồng dữ liệu)

- [x] T001 Thêm `QualityPlanDocumentId` (`long?`) vào `ConstructionPreparation` trong `nihomebackend/Models/ConstructionOperations.cs` theo [data-model.md](data-model.md) `ConstructionPreparation.QualityPlanDocumentId`, và khóa ngoại `HasOne<ProjectDocument>()` với `OnDelete(Restrict)` cạnh dòng `SiteHandoverDocumentId` trong `nihomebackend/Data/AppDbContext.cs`.
- [x] T002 Thêm `QualityPlanDocumentId` với `[Range(1, long.MaxValue)]` vào `UpsertConstructionPreparationRequest` trong `nihomebackend/Models/DTOs/Requests/ConstructionOperationsRequests.cs`, và vào `ConstructionPreparationResponse` (sau `HsePlanDocumentId`) trong `nihomebackend/Models/DTOs/Responses/ConstructionOperationsResponses.cs`, theo [contracts/api.md](contracts/api.md) và `ConstructionPreparation.QualityPlanDocumentId` ở [data-model.md](data-model.md).
- [x] T003 Trong `nihomebackend/Services/ConstructionOperationsService.cs`: thêm `QualityPlanDocumentId` vào cả hai `PreparationDocumentIds`, vào `Apply` và `Map`, và vào bản chụp điều kiện của `BuildReadinessSnapshot` (`conditionalEvidence` đổi tên thành nhóm có `qualityPlanDocumentId` và `siteHandoverDocumentId`).
- [x] T004 [P] Thêm `qualityPlanDocumentId` vào các kiểu preparation trong `nihomeweb/src/services/admin/types/operationalProjects.ts`.

## Phase 2: User Story 2 - BB-03 và BB-04 luôn bắt buộc cho khởi công (P1)

**Mục tiêu**: gate khởi công luôn kiểm BB-03 và BB-04, Phòng CM không bỏ được.

**Kiểm tra độc lập**: quickstart kịch bản 4.

- [x] T005 [US2] Trong `MissingReadinessAsync` của `nihomebackend/Services/ConstructionOperationsService.cs`: thêm "quality plan evidence" khi thiếu BB-03 còn hiệu lực; bỏ điều kiện `item.SiteHandoverRequired &&` của "site handover evidence"; `Apply` luôn ghi `SiteHandoverRequired = true`; `SiteHandoverComplete` tính từ `!missing.Contains("site handover evidence")` (dòng 98).
- [x] T006 [P] [US2] Sửa `nihomebackend.tests/Services/ConstructionOperationsServiceTests.cs`: các test dùng `SiteHandoverRequired = false` (dòng 83) và `SiteHandoverRequired = true` (dòng 105, 411) nay luôn cần BB-03 và BB-04 còn hiệu lực; thêm test thiếu BB-03 báo "quality plan evidence", thiếu BB-04 báo "site handover evidence" dù trước đó đánh dấu không bắt buộc, và đủ cả hai thì qua; bản chụp điều kiện có `qualityPlanDocumentId` và `siteHandoverDocumentId`.
- [x] T007 [US2] Trong `nihomeweb/src/pages/admin/construction/CmPreparationSection.tsx`: thêm BB-03 (`qualityPlanDocumentId`) vào danh sách chứng từ luôn bắt buộc cạnh BB-04, bỏ cấu hình `requiredField: "siteHandoverRequired"` (dòng 540), gửi `siteHandoverRequired: true`; hướng dẫn nêu BB-03 và BB-04 luôn bắt buộc.
- [x] T008 [US2] Thêm nhãn BB-03, nhãn và hướng dẫn BB-04 luôn bắt buộc vào `nihomebackend/Data/Seeds/i18n/construction-operations.json` (và `construction-workspace-guidance.json` nếu chữ nằm ở đó) bằng vi, en, zh, ja; thêm bản dịch bốn ngôn ngữ cho khoá `siteDiary.error.handoverRequired`.

## Phase 3: User Story 1 - Chặn nhật ký khi chưa có BB-04 (P1)

**Mục tiêu**: Chỉ huy trưởng không tạo được nhật ký đầu tiên khi chưa có BB-04, kể cả qua API.

**Kiểm tra độc lập**: quickstart kịch bản 1 đến 3.

- [x] T009 [US1] Trong `nihomebackend/Services/ConstructionOperationsService.cs`: thêm bản tĩnh `ActiveConstructionDocumentIdsAsync(AppDbContext db, ...)` (phương thức thể hiện gọi bản tĩnh) và hàm `internal static HasActiveSiteHandoverAsync(AppDbContext db, int? operationalProjectId, CancellationToken ct)` đọc `SiteHandoverDocumentId` của bản chuẩn bị có `Version` cao nhất rồi kiểm tài liệu còn hiệu lực; `null` hoặc không có bản chuẩn bị trả `false`.
- [x] T010 [US1] Trong `SiteDiaryService.CreateAsync` (`nihomebackend/Services/SiteDiaryService.cs`), sau khi tìm thấy dự án thiết kế: nếu không có nhật ký nào của `DesignProjectId` và `HasActiveSiteHandoverAsync(db, project.OperationalProjectId, ct)` là false, ném `SiteDiaryOperationException` với mã `SITE_DIARY_HANDOVER_REQUIRED` và thông báo theo [contracts/api.md](contracts/api.md).
- [x] T011 [P] [US1] Thêm `SITE_DIARY_HANDOVER_REQUIRED: "siteDiary.error.handoverRequired"` vào `CODED_ERRORS` trong `nihomeweb/src/lib/apiError.ts`.
- [x] T012 [P] [US1] Viết test trong `nihomebackend.tests/Services/SiteDiaryServiceTests.cs`: chưa có BB-04 và chưa có nhật ký thì từ chối với mã `SITE_DIARY_HANDOVER_REQUIRED` và không lưu bản ghi; có BB-04 thì tạo được dù chưa đủ điều kiện khác; BB-04 là tài liệu đã xoá thì bị chặn; dự án thiết kế chưa gắn dự án vận hành bị chặn; đã có một nhật ký thì tạo tiếp được dù chưa có BB-04. Sửa các test hiện có tạo nhật ký để có BB-04 hoặc đã có nhật ký.
- [x] T013 [US1] Sửa `nihomebackend.integration.tests/Controllers/SiteDiariesControllerTests.cs`: thêm test dưới vai Chỉ huy trưởng gọi `POST /api/site-diaries` khi chưa có BB-04 trả 400 mã `SITE_DIARY_HANDOVER_REQUIRED`, rồi gắn BB-04 và tạo được; sửa các test hiện có (và `ConstructionHandoverPipelineTests.cs`) để dự án có BB-04 trước khi tạo nhật ký.
- [x] T014 [US1] Trong `nihomebackend/Data/ConstructionSampleSeeder.cs`: dữ liệu mẫu cho dự án có nhật ký (và bản chuẩn bị mẫu) có BB-03 và BB-04 để môi trường phát triển và E2E vẫn tạo được nhật ký.
- [x] T015 [US1] Sửa các spec E2E `nihomeweb/e2e/smoke/admin-site-diary.spec.ts`, `admin-rbac-matrix.spec.ts`, `construction-handover-pipeline.spec.ts`, `systemic-form-accessibility.spec.ts` để dự án dùng có BB-04 trước khi tạo nhật ký: trong hàm chuẩn bị dự án của E2E, đăng nhập bằng `PM` và gắn một tài liệu dự án mẫu vào Điều kiện khởi công qua API.

## Phase 4: Polish

- [x] T016 Cập nhật `specs/005-construction/spec.md` (FR-003 nêu BB-03 và BB-04 luôn bắt buộc, FR-011 nêu cổng nhật ký, bỏ dòng Target nhật ký và BB-03/BB-04, trạng thái Implemented), `docs/user_guide.md` (Điều kiện khởi công và Nhật ký) và `docs/application_developer.md` (hợp đồng, mã lỗi, cột mới).
- [x] T017 Chạy `python3 .claude/skills/plain-writing/check.py` trên mọi file văn bản đã viết; `npm run format` rồi `npm run format:check`, `npm run lint` trong `nihomeweb`; `dotnet format` và `dotnet build` cho các dự án .NET đã đổi trong container backend; `git diff --check`.
- [ ] T018 Chạy `senior-business-analyst` rồi `business-functional-qa`; ghi giới hạn nếu tự kiểm tra.
- [ ] T019 Mở PR: nêu thay đổi model (cột `QualityPlanDocumentId`, kèm migration `LinkConstructionQualityPlanDocument`), hai giả định chưa được Phòng CM xác nhận, các test chưa chạy cục bộ.

## Dependencies

T001 → T002 → T003 → T004 → (T005 → T006, T007 → T008) và (T009 → T010 → T012, T013, T014 → T015). T011 chạy song song sau T004. Phase 2 và Phase 3 chạm các phần khác nhau của `ConstructionOperationsService` (gate khởi công và hàm tĩnh), nên làm tuần tự trong một file.

## Implementation strategy

MVP là Phase 1 đến Phase 3 (cổng nhật ký chạy được khi BB-04 gắn qua form). Phase 2 hoàn thiện BB-03 và nhãn. Fixture ở T014 và T015 là phần dễ vỡ nhất: không có chúng, test và E2E hiện có sẽ đỏ vì cổng mới.
