# Implementation Plan: Mẫu QA/QC có sẵn từ biểu mẫu ISO (BB-07)

**Branch**: `feat/520-qaqc-iso-templates` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/011-qaqc-iso-templates/spec.md`. Module spec: `specs/005-construction`. Issue: #520.

## Summary

Hệ thống mới chưa có mẫu QA/QC nào, nên BCH không lập được hồ sơ. Kế hoạch nạp 19 mẫu BB-07 (nghiệm thu nội bộ theo loại công việc) lấy từ biểu mẫu `TC-M28` (`I010-01` đến `I010-19`) ở trạng thái đã phát hành, bằng một seeder chạy ở mọi môi trường, chỉ thêm khi chưa có dòng nào cùng mã. Nội dung nằm trong một file JSON nhúng vào assembly, đã chuyển từ font VNI sang Unicode bằng một script chạy một lần (script không đưa vào repo). Không đổi model, không có migration. BB-06 chưa có file nguồn nên hoãn (spec FR-007).

## Technical Context

**Language/Version**: C# 12, .NET 8, EF Core 8.

**Primary Dependencies**: không thêm gói mới. Dùng `System.Text.Json` và cách nhúng JSON đã có của `KpiCatalogSeeder`.

**Storage**: SQL Server, bảng `qa_qc_templates` có sẵn. Cột dùng: `Code`, `Version`, `NameVi`, `Name`, `NameZh`, `NameJa`, `SchemaJson`, `IsPublished`, `PublishedAt`, `CreatedByUserId`.

**Testing**: unit test (`nihomebackend.tests`, InMemory) cho seeder, integration test (`nihomebackend.integration.tests`) cho danh sách mẫu qua API và chạy lại seeder.

**Target Platform**: backend ASP.NET Core trong Docker Compose.

**Project Type**: web-service (backend).

**Performance Goals**: seeder chạy khi khởi động, 19 dòng, một truy vấn đọc mã có sẵn.

**Constraints**: seed không ghi đè hay xóa dòng nào; không thêm tiêu chí ngoài biểu mẫu ISO; bốn tên đều có nội dung thật.

**Scale/Scope**: 19 mẫu, 9 đến 15 hạng mục mỗi mẫu (tổng 229).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Nguyên tắc | Đánh giá |
|------------|----------|
| I. Hợp đồng nghiệp vụ | Đạt. Nguồn là biểu mẫu ISO trong `docs/Nicon/ISO/`. BB-07 giao một phần (xem bảng trạng thái trong `research.md`); BB-06 là Target vì thiếu file. Chủ sở hữu đã chọn nguồn TC-M28 (04/12/2026). |
| II. Máy chủ là nguồn quyền | Đạt. Seeder và việc tạo phiên bản mới đều chạy ở máy chủ. Không đổi quyền. |
| III. ADMIN cấu hình giá trị | Đạt. Mẫu là dữ liệu quản lý được: Phòng CM sửa bằng phiên bản mới. Seed chỉ đặt giá trị ban đầu và không ghi đè. |
| IV. Toàn vẹn và lịch sử | Đạt. Chỉ thêm dòng, không đổi dòng cũ. Chỉ mục duy nhất `(Code, Version)` chặn trùng. Hồ sơ giữ ảnh chụp mẫu. |
| V. Dùng được bởi nhân viên | Không đổi giao diện. Mẫu xuất hiện trong danh sách mẫu hiện có. |
| VI. Bốn ngôn ngữ | Đạt có điều kiện. Tiêu đề tiếng Việt lấy từ biểu mẫu; tên Anh, Trung, Nhật do người làm dịch vì biểu mẫu chỉ có tiếng Việt. Ghi trong PR để NICON rà soát. Dịch nội dung đã đăng ký `QaQcTemplate`, đọc thẳng bốn cột tên. |
| VII. Kiểm thử | Đạt. Unit test cho logic seeder, integration test cho hành vi qua API. Test chạy bằng vai KS QA/QC. |
| VIII. Thay đổi nhỏ nhất | Đạt. Một seeder, một file JSON, một dòng csproj, hai dòng gọi seeder. |

Không có vi phạm cần ghi vào Complexity Tracking.

## Project Structure

### Documentation (this feature)

```text
specs/011-qaqc-iso-templates/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── checklists/requirements.md
└── tasks.md             # tạo bởi /speckit-tasks
```

Không có thư mục `contracts/`: tính năng không thêm hay đổi API. Danh sách mẫu dùng endpoint có sẵn.

### Source Code (repository root)

```text
nihomebackend/
├── Data/QaQcTemplateSeeder.cs                 # mới: seeder chỉ thêm theo mã
├── Data/Seeds/qaqc/iso-templates.json         # mới: 19 mẫu BB-07 đã chuyển Unicode
├── Data/DbSeeder.cs                           # gọi seeder sau KpiCatalogSeeder
└── nihomebackend.csproj                       # nhúng Data/Seeds/qaqc/*.json
nihomebackend.tests/Data/QaQcTemplateSeederTests.cs                 # mới
nihomebackend.integration.tests/Infrastructure/TestDataSeeder.cs    # gọi seeder
nihomebackend.integration.tests/Controllers/QaQcTemplateSeedTests.cs # mới
specs/005-construction/spec.md, docs/user_guide.md, docs/application_developer.md   # cập nhật
```

**Structure Decision**: theo đúng mẫu của `KpiCatalogSeeder` (JSON nhúng, `Seed(db)` gọi từ `DbSeeder` và `TestDataSeeder`).

## Complexity Tracking

Không có.
