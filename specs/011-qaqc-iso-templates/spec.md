# Feature Specification: Mẫu QA/QC có sẵn từ biểu mẫu ISO (BB-07; BB-06 hoãn vì thiếu file)

**Feature Branch**: `feat/520-qaqc-iso-templates`
**Created**: 2026-12-04
**Status**: Draft
**Module spec**: `005-construction` (FR-010, FR-024 và bảng trạng thái) · **Issue**: #520 (M-09, `Gop_y_lap_trinh_v2`)
**Input**: "Nạp sẵn mẫu BB-06 và BB-07 từ biểu mẫu ISO để công trường lập hồ sơ QA/QC ngay."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - KS QA/QC lập hồ sơ đầu tiên trên hệ thống mới (Priority: P1)

Hệ thống mới cài chưa có mẫu QA/QC nào đã phát hành, nên Ban chỉ huy công trường (BCH) không lập được hồ sơ. Sau thay đổi này, KS QA/QC chọn được mẫu BB-07 (nghiệm thu nội bộ theo loại công việc) và lập hồ sơ ngay. BB-06 chưa có file nguồn nên chưa nạp.

**Why this priority**: không có mẫu thì không có hồ sơ QA/QC, và luồng Phòng CM duyệt cấp 2 không bắt đầu được.

**Independent Test**: tạo cơ sở dữ liệu trống, khởi động, đăng nhập bằng KS QA/QC của một dự án, mở danh sách mẫu, chọn một mẫu BB-07 và lập hồ sơ.

**Acceptance Scenarios**:

1. **Given** cơ sở dữ liệu mới, **When** KS QA/QC mở danh sách mẫu, **Then** thấy các mẫu BB-07 ở trạng thái đã phát hành.
2. **Given** một mẫu đã phát hành, **When** KS QA/QC lập hồ sơ từ mẫu đó, **Then** hồ sơ mang đúng các hạng mục kiểm tra của biểu mẫu ISO, không thừa và không thiếu.
3. **Given** dự án có yêu cầu bắt buộc theo loại công trình, **Then** các mẫu này vẫn chỉ là lựa chọn tự do, không thành checklist bắt buộc (Phòng CM chưa duyệt danh sách bắt buộc).

---

### User Story 2 - Phòng CM sửa mẫu mà không mất khi cập nhật phần mềm (Priority: P1)

Phòng CM sửa một mẫu bằng cách tạo phiên bản mới. Khởi động lại hoặc nâng cấp hệ thống không tạo mẫu trùng và không đổi phiên bản Phòng CM đã sửa.

**Why this priority**: mất chỉnh sửa của Phòng CM hoặc nhân đôi mẫu làm hồ sơ đang lập sai căn cứ.

**Independent Test**: khởi động hệ thống hai lần, đếm mẫu; tạo phiên bản 2 của một mẫu, khởi động lại, kiểm tra phiên bản 2 còn nguyên.

**Acceptance Scenarios**:

1. **Given** các mẫu đã nạp, **When** hệ thống khởi động lại, **Then** số mẫu không đổi.
2. **Given** Phòng CM đã tạo phiên bản mới của một mẫu, **When** hệ thống khởi động lại hoặc nâng cấp, **Then** phiên bản của Phòng CM giữ nguyên nội dung và trạng thái.
3. **Given** Phòng CM đã đổi tên hoặc tiêu chí của mẫu mà không tạo phiên bản mới (nếu có thể), **Then** hệ thống không ghi đè.

---

### User Story 3 - Tên mẫu đủ bốn ngôn ngữ (Priority: P2)

Tên mỗi mẫu có đủ tiếng Việt, tiếng Anh, tiếng Trung và tiếng Nhật.

**Why this priority**: hiến pháp Principle VI yêu cầu mọi chữ người dùng thấy có đủ bốn ngôn ngữ.

**Independent Test**: đổi ngôn ngữ giao diện sang từng ngôn ngữ và đọc tên mẫu trong danh sách.

**Acceptance Scenarios**:

1. **Given** một mẫu đã nạp, **Then** cả bốn tên (Việt, Anh, Trung, Nhật) đều có nội dung thật, không để trống và không là chỗ giữ chỗ.

---

### Edge Cases

- Biểu mẫu ISO thiếu file nguồn: bỏ qua mẫu đó, không bịa tiêu chí, và ghi tên mẫu bị bỏ qua vào mô tả PR.
- Môi trường đã có mẫu cùng mã do Phòng CM tạo tay: không ghi đè và không nhân đôi.
- Mẫu đã có hồ sơ QA/QC tham chiếu: hồ sơ giữ ảnh chụp mẫu (`TemplateSnapshotJson`) nên không bị đổi khi mẫu thay đổi.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Hệ thống MUST nạp sẵn, ở mọi môi trường, các mẫu BB-07 (nghiệm thu nội bộ theo loại công việc) ở trạng thái đã phát hành. Mẫu BB-06 (lấy mẫu, thí nghiệm, nghiệm thu vật liệu) chưa có file nguồn trong `docs/Nicon/ISO/` nên chưa nạp (xem FR-007).
- **FR-002**: Hạng mục kiểm tra của mỗi mẫu MUST chép đúng biểu mẫu ISO nguồn. Hệ thống MUST NOT tự thêm hạng mục hay tiêu chí đạt.
- **FR-003**: Các mẫu MUST là lựa chọn tự do. Hệ thống MUST NOT biến chúng thành checklist bắt buộc theo loại công trình.
- **FR-004**: Việc nạp MUST chỉ thêm mẫu còn thiếu theo mã. Khởi động lại MUST NOT tạo mẫu trùng, và MUST NOT đổi hoặc xóa mẫu hay phiên bản mà Phòng CM đã tạo hoặc sửa.
- **FR-005**: Phòng CM MUST sửa mẫu bằng cách tạo phiên bản mới. Hành vi này đã có và MUST giữ nguyên.
- **FR-006**: Tên mỗi mẫu MUST có đủ tiếng Việt, Anh, Trung, Nhật với nội dung thật.
- **FR-007**: Biểu mẫu ISO thiếu file nguồn MUST bị bỏ qua và MUST được ghi vào mô tả PR. Hiện thiếu: BB-06 (`TC-TCNTBG-M01` đến `M07`) và `TC-NTCV`, `TC-NTGD`, `TC-NTBG`, `M11` của BB-07.
- **FR-008**: BB-07 MUST lấy nội dung từ biểu mẫu TC-M28 (biên bản nghiệm thu nội bộ, thư mục `TC-M28-Biên bản nghiệm thu nội bộ/` trong `docs/Nicon/ISO/D.Quy trình chi tiết/D.4. Quy trình thi công lắp đặt/`), mỗi file Excel là một mẫu theo loại công việc, mã mẫu theo mã biểu mẫu trong file. Chữ trong file dùng font VNI cũ và MUST được chuyển sang Unicode đúng dấu trước khi nạp. Chủ sở hữu đã chốt nguồn này (câu trả lời của người dùng, 04/12/2026).

### Key Entities

- **Mẫu QA/QC (`QaQcTemplate`)**: mã, phiên bản, bốn tên, nội dung checklist, trạng thái phát hành. Đã có, không đổi cấu trúc.
- **Hồ sơ QA/QC (`QaQcDossier`)**: giữ ảnh chụp mẫu lúc lập, nên không đổi khi mẫu đổi.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Trên cơ sở dữ liệu mới, KS QA/QC lập được hồ sơ đầu tiên chỉ bằng mẫu có sẵn, không phải tự tạo mẫu.
- **SC-002**: Khởi động lại hai lần liên tiếp giữ nguyên số mẫu và không đổi mẫu nào Phòng CM đã sửa.
- **SC-003**: 100% mẫu nạp sẵn có đủ bốn tên thật.
- **SC-004**: Mỗi hạng mục của mỗi mẫu truy ngược được tới một dòng trong biểu mẫu ISO nguồn.

## Assumptions

- Biểu mẫu ISO chỉ có tiếng Việt. Tên Anh, Trung, Nhật do người làm dịch và cần NICON rà soát; sửa được trong Dịch nội dung.
- Cấu trúc `QaQcTemplate` đủ dùng, không cần cột mới và không cần migration.
- Mẫu nạp sẵn thuộc về hệ thống, không thuộc một người dùng cụ thể. Cách ghi người tạo theo cách các seeder khác đang làm.
- Danh sách mẫu bắt buộc theo loại công trình là việc riêng, chờ Phòng CM duyệt (xem `005-construction` FR-024).
