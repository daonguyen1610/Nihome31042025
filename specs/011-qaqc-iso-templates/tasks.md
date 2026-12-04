# Tasks: Mẫu QA/QC có sẵn từ biểu mẫu ISO (BB-07)

**Input**: `specs/011-qaqc-iso-templates/` (plan.md, spec.md, research.md, data-model.md, quickstart.md)

**Tests**: bắt buộc theo hiến pháp (Principle VII). Dự án chỉ chạy test bằng CI, nên các test không chạy cục bộ; báo cáo ghi rõ.

**Format**: `- [ ] ID [P?] [Story] Mô tả kèm đường dẫn file`

## Phase 1: Setup

- [x] T001 Dựng file `nihomebackend/Data/Seeds/qaqc/iso-templates.json` từ `m28-raw.json` và `vni.py` trong thư mục tạm của job: 19 mẫu `BB07-I010-01` đến `19`, tiêu đề tiếng Việt từ biểu mẫu, tên Anh, Trung, Nhật theo `research.md`, hạng mục theo số thứ tự biểu mẫu (riêng `I010-05` dùng `I.1` đến `I.10` và `II.1` đến `II.5`), không có `acceptanceCriteria`. Gộp dấu cách liền nhau; sửa `Baûûn` thành "Bản". Cột `Code`, `NameVi`, `Name`, `NameZh`, `NameJa`, `SchemaJson` theo [data-model.md](data-model.md).
- [x] T002 Thêm dòng `<EmbeddedResource Include="Data/Seeds/qaqc/*.json" LogicalName="nihomebackend.Data.Seeds.qaqc.%(Filename)%(Extension)" />` vào `nihomebackend/nihomebackend.csproj`, cạnh dòng `Data/Seeds/kpi/*.json`.

## Phase 2: Foundational

- [x] T003 Tạo `nihomebackend/Data/QaQcTemplateSeeder.cs` theo mẫu `KpiCatalogSeeder`: đọc JSON nhúng, đọc tập `Code` đang có trong `QaQcTemplates` (mọi phiên bản), chỉ thêm mẫu có mã chưa có với `Version` = 1, `IsPublished` = true, `PublishedAt` và `CreatedAt` = giờ UTC hiện tại, `CreatedByUserId` = 0 (ghi chú một dòng: hệ thống, không có khóa ngoại); `SchemaJson` gồm `schemaVersion`, `sourceForm` và `items`. Các cột theo [data-model.md](data-model.md): `QaQcTemplate.Code`, `QaQcTemplate.Version`, `QaQcTemplate.SchemaJson`, `QaQcTemplate.IsPublished`, `QaQcTemplate.PublishedAt`, `QaQcTemplate.CreatedByUserId`.
- [x] T004 Gọi `QaQcTemplateSeeder.Seed(db)` ngay sau `KpiCatalogSeeder.Seed(db)` trong `nihomebackend/Data/DbSeeder.cs`.
- [x] T005 Gọi `QaQcTemplateSeeder.Seed(db)` ngay sau `KpiCatalogSeeder.Seed(db)` trong `nihomebackend.integration.tests/Infrastructure/TestDataSeeder.cs`.

## Phase 3: User Story 1 - KS QA/QC lập hồ sơ trên hệ thống mới (P1)

**Mục tiêu**: cơ sở dữ liệu mới có 19 mẫu BB-07 đã phát hành, lập hồ sơ được ngay.

**Kiểm tra độc lập**: quickstart kịch bản 1.

- [x] T006 [P] [US1] Viết unit test trong `nihomebackend.tests/Data/QaQcTemplateSeederTests.cs`: sau `Seed` trên DB trống có 19 mẫu, mọi mẫu `IsPublished`, mã `BB07-I010-01` đến `19`, tổng 229 hạng mục, mã hạng mục không trùng trong mỗi mẫu, `BB07-I010-05` có 15 hạng mục với `I.1` và `II.5`, không hạng mục nào có `acceptanceCriteria`.
- [x] T007 [P] [US1] Viết integration test trong `nihomebackend.integration.tests/Controllers/QaQcTemplateSeedTests.cs`: đăng nhập bằng KS QA/QC của dự án (`TestDataSeeder.BusinessRolePhonesByCode`), gọi endpoint danh sách mẫu, thấy 19 mẫu BB-07 đã phát hành với bốn tên, và `BB07-I010-02` có đúng 10 hạng mục. Không lập hồ sơ trong test này: hồ sơ cần IFC đã phát hành và bằng chứng, đã có test riêng; ảnh chụp mẫu lúc lập hồ sơ không đổi bởi seed.

## Phase 4: User Story 2 - Phòng CM sửa mẫu, cập nhật không mất (P1)

**Mục tiêu**: khởi động lại không trùng, không ghi đè.

**Kiểm tra độc lập**: quickstart kịch bản 2.

- [x] T008 [P] [US2] Thêm vào `nihomebackend.tests/Data/QaQcTemplateSeederTests.cs`: gọi `Seed` hai lần giữ nguyên 19 dòng; DB có sẵn `BB07-I010-03` phiên bản 2 do Phòng CM tạo (nội dung và `IsPublished` khác) thì `Seed` không đổi, không xóa phiên bản đó và không thêm phiên bản 1 trùng; DB có sẵn một mã seed đã bị đổi tên thì tên giữ nguyên.
- [x] T009 [US2] Thêm vào `nihomebackend.integration.tests/Controllers/QaQcTemplateSeedTests.cs`: Phòng CM tạo phiên bản 2 của `BB07-I010-03` qua API (có tiêu chí cho từng hạng mục) và phát hành; chạy lại `QaQcTemplateSeeder.Seed`; danh sách mẫu còn 20 dòng, phiên bản 2 vẫn đã phát hành với nội dung cũ.

## Phase 5: User Story 3 - Tên mẫu đủ bốn ngôn ngữ (P2)

**Mục tiêu**: mọi mẫu có bốn tên thật.

- [x] T010 [P] [US3] Thêm vào `nihomebackend.tests/Data/QaQcTemplateSeederTests.cs`: mọi mẫu có `NameVi`, `Name`, `NameZh`, `NameJa` khác rỗng, khác nhau giữa các ngôn ngữ, không quá 200 ký tự; `NameVi` bắt đầu bằng "Biên bản nghiệm thu". Cột theo [data-model.md](data-model.md): `QaQcTemplate.NameVi`, `QaQcTemplate.Name`, `QaQcTemplate.NameZh`, `QaQcTemplate.NameJa`.

## Phase 6: Polish

- [x] T011 Cập nhật `specs/005-construction/spec.md`: mục Mẫu QA/QC nêu 19 mẫu BB-07 có sẵn (Partial: thiếu nghiệm thu với chủ đầu tư, theo giai đoạn, chạy thử, hoàn thành) và BB-06 là Target kèm lý do thiếu file.
- [x] T012 Cập nhật `docs/user_guide.md` (mẫu QA/QC có sẵn, tự do chọn, Phòng CM sửa bằng phiên bản mới) và `docs/application_developer.md` (seeder, file JSON nhúng, quy tắc chỉ thêm theo mã).
- [x] T013 Chạy `python3 .claude/skills/plain-writing/check.py` trên mọi file văn bản đã viết; chạy `dotnet format` trong container backend cho các dự án đã đổi; `git diff --check`.
- [x] T014 Chạy `senior-business-analyst` rồi `business-functional-qa` trên kết quả; ghi giới hạn nếu tự kiểm tra.
- [ ] T015 Mở PR: nêu danh sách biểu mẫu thiếu (BB-06 và `TC-NTCV`, `TC-NTGD`, `TC-NTBG`, `M11`), bản dịch Anh, Trung, Nhật do người làm dịch cần NICON rà soát, lỗi gõ `Baûûn`, và rằng không có model change.

## Dependencies

T001 → T002 → T003 → T004, T005 → các test T006–T010 → T011–T015. T006, T007, T008, T010 sửa các file khác nhau hoặc các hàm độc lập nên chạy song song được sau T003.

## Implementation strategy

MVP là Phase 1 đến 3: có mẫu và lập được hồ sơ. Phase 4 và 5 là test chứng minh hai cam kết còn lại (không ghi đè, bốn ngôn ngữ), cùng một seeder nên không cần mã thêm.
