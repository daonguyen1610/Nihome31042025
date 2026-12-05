# Feature Specification: Chọn nhà cung cấp cần ít nhất 3 báo giá hoặc lý do

**Feature Branch**: `feat/523-rfq-three-quotes`

**Created**: 2026-12-05

**Status**: Draft

**Input**: Issue #523 (M-11). Module spec: `specs/006-procurement-boq`, User Story 3 và FR-008.

**Nguồn**: `Gop_y_lap_trinh_v2` việc M-11 ("Không chốt được NCC khi dưới 3 báo giá mà không có lý do") và `Bo_quy_trinh_quan_ly_cong_viec` QT-09 bước 2 (nhà cung cấp độc quyền thì ghi lý do, kèm hồ sơ năng lực và giấy chứng nhận). Đây là yêu cầu của khách, chưa phải hành vi đã giao.

## Sơ đồ luồng

```mermaid
flowchart TD
  A["Cung ứng phát hành RFQ"] --> W{"Mời dưới 3 nhà cung cấp?"}
  W -->|"Có"| W1["Màn hình cảnh báo sớm, vẫn cho phát hành"]
  W -->|"Không"| C["Nhà cung cấp báo giá"]
  W1 --> C
  C --> E["Ban giám đốc trao thầu"]
  E --> Q{"Dưới 3 nhà cung cấp có báo giá còn hiệu lực?"}
  Q -->|"Không"| H["Trao thầu như trước, bỏ qua lý do gửi kèm"]
  Q -->|"Có"| R{"Có loại lý do, giải trình và tài liệu?"}
  R -->|"Thiếu"| X["Server chặn, RFQ không đổi"]
  X --> E
  R -->|"Đủ"| H2["Trao thầu, lưu lý do và tài liệu giải trình"]
```

Mỗi nhà cung cấp tính một lần dù gửi nhiều bản sửa. Báo giá đã rút hoặc hết hạn, nhà cung cấp không được mời hoặc ngừng hoạt động không được tính. Tài liệu giải trình không hiện trên cổng nhà cung cấp.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Trao thầu dưới 3 báo giá phải có lý do và tài liệu (Priority: P1)

Ban giám đốc trao thầu một RFQ. Hệ thống đếm số nhà cung cấp khác nhau có báo giá còn hiệu lực và chưa rút. Từ 3 trở lên thì trao thầu như hiện nay. Dưới 3 thì người trao thầu phải chọn loại lý do (nhà cung cấp độc quyền, hoặc lý do khác), ghi giải trình và đính kèm ít nhất một tài liệu. Nhà cung cấp độc quyền thì tài liệu là hồ sơ năng lực và giấy chứng nhận.

**Why this priority**: mỗi lần chọn nhà cung cấp đều phải có so sánh giá. Hiện chỉ cần một báo giá là trao thầu được.

**Independent Test**: tạo RFQ mời hai nhà cung cấp, cả hai báo giá, trao thầu không lý do bị từ chối qua API, rồi trao thầu có lý do và tài liệu thì thành công.

**Acceptance Scenarios**:

1. **Given** RFQ có 2 nhà cung cấp còn báo giá hiệu lực, **When** trao thầu không chọn loại lý do hoặc không có giải trình hoặc không có tài liệu, **Then** server từ chối, kể cả khi gọi thẳng API, và RFQ không đổi.
2. **Given** cùng RFQ đó, **When** trao thầu có loại lý do, giải trình và ít nhất một tài liệu, **Then** trao thầu thành công.
3. **Given** RFQ có 3 nhà cung cấp còn báo giá hiệu lực, **When** trao thầu không có lý do, **Then** trao thầu thành công như hiện nay.
4. **Given** một nhà cung cấp gửi 3 bản sửa báo giá, **When** đếm, **Then** chỉ tính là 1 nhà cung cấp.
5. **Given** báo giá đã rút hoặc đã hết hạn, hoặc nhà cung cấp không được mời hay ngừng hoạt động, **When** đếm, **Then** không tính.
6. **Given** trao thầu dưới 3 báo giá có lý do, **When** xem lịch sử RFQ, **Then** thấy loại lý do và giải trình. Nếu đồng thời chọn bên điểm thấp hơn thì lý do chọn điểm thấp hơn hiện riêng.
7. **Given** RFQ có tài liệu giải trình đã đính kèm, **When** nhà cung cấp mở cổng báo giá, **Then** không thấy tài liệu giải trình.

---

### User Story 2 - Cảnh báo sớm khi phát hành RFQ mời dưới 3 nhà cung cấp (Priority: P2)

Khi Cung ứng phát hành RFQ chỉ mời dưới 3 nhà cung cấp, màn hình báo ngay rằng trao thầu sẽ cần lý do và tài liệu. Cảnh báo không chặn phát hành.

**Why this priority**: người phát hành biết sớm, mời thêm nhà cung cấp khi còn kịp.

**Independent Test**: mở màn hình phát hành RFQ với 2 nhà cung cấp được mời, thấy cảnh báo, phát hành vẫn thành công.

**Acceptance Scenarios**:

1. **Given** RFQ mời 2 nhà cung cấp, **When** mở màn hình phát hành, **Then** thấy cảnh báo nêu số nhà cung cấp đang mời và điều sẽ cần khi trao thầu.
2. **Given** cảnh báo hiện, **When** bấm phát hành, **Then** RFQ được phát hành.
3. **Given** RFQ mời từ 3 nhà cung cấp, **Then** không có cảnh báo.

---

### Edge Cases

- Trao thầu dưới 3 báo giá nhưng người trao thầu không có tài liệu nào để chọn: màn hình nói cần tài liệu thuộc nhóm Cung ứng của dự án, đã tải lên và chưa gắn vào RFQ khác, và nói ai có thể tải lên.
- Tài liệu giải trình là tài liệu của dự án khác, đã bị xóa, hoặc đã gắn vào RFQ khác: server từ chối.
- RFQ có đúng 3 nhà cung cấp mời nhưng một nhà cung cấp rút báo giá trước khi trao thầu: còn 2, cần lý do.
- Gửi lý do cho RFQ đủ 3 báo giá: server bỏ qua lý do và không lưu, để lịch sử không có lý do thừa.
- RFQ đã trao thầu trước thay đổi này: lịch sử giữ nguyên, không bắt bổ sung lý do.
- Hai người trao thầu cùng lúc: kiểm soát đồng thời hiện có của RFQ giữ nguyên, một lần trao thầu thắng.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Khi trao thầu, server MUST đếm số nhà cung cấp khác nhau thỏa cả bốn điều kiện: được mời vào RFQ, đang hoạt động, có báo giá hiện hành chưa rút và chưa hết hạn. Các bản sửa của một nhà cung cấp MUST tính là một.
- **FR-002**: Từ 3 nhà cung cấp trở lên, trao thầu MUST giữ nguyên như hiện nay và MUST NOT đòi lý do.
- **FR-003**: Dưới 3 nhà cung cấp, trao thầu MUST có đủ: loại lý do (nhà cung cấp độc quyền hoặc lý do khác), giải trình bằng văn bản và ít nhất một tài liệu đính kèm. Thiếu một thứ thì server MUST từ chối, kể cả khi gọi thẳng API.
- **FR-004**: Tài liệu giải trình MUST là tài liệu nhóm Cung ứng đang hoạt động của cùng dự án, chưa gắn vào RFQ nào khác.
- **FR-005**: Lý do dưới 3 báo giá MUST tách khỏi lý do chọn bên điểm thấp hơn. Cả hai MUST hiện trong lịch sử RFQ và trong bản chụp trao thầu.
- **FR-006**: Tài liệu giải trình MUST NOT hiện cho nhà cung cấp trên cổng báo giá. Tài liệu gói RFQ hiện có vẫn hiện như cũ.
- **FR-007**: Khi phát hành RFQ mời dưới 3 nhà cung cấp, màn hình MUST cảnh báo sớm và MUST vẫn cho phát hành.
- **FR-008**: Thông báo từ chối MUST nêu số nhà cung cấp được tính, số cần có, và việc cần làm tiếp, kèm mã lỗi ổn định.
- **FR-009**: RFQ đã trao thầu trước thay đổi này MUST giữ nguyên lịch sử và dữ liệu.
- **FR-010**: Mọi chữ mới hiện cho người dùng MUST có đủ tiếng Việt, Anh, Trung, Nhật.

### Key Entities

- **RFQ**: thêm loại lý do, giải trình dưới 3 báo giá và liên kết tới tài liệu giải trình.
- **Tài liệu RFQ**: tài liệu giải trình gắn vào RFQ ở một vị trí riêng, tách khỏi tài liệu gói gửi nhà cung cấp.
- **Lịch sử RFQ**: ghi loại lý do và giải trình khi trao thầu.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 0 RFQ trao thầu được với dưới 3 nhà cung cấp mà thiếu loại lý do, giải trình hoặc tài liệu, kể cả qua API.
- **SC-002**: 100% RFQ trao thầu có đủ 3 nhà cung cấp trở lên vẫn trao thầu như trước, không đòi thêm bước.
- **SC-003**: 0 tài liệu giải trình hiện trên cổng nhà cung cấp.
- **SC-004**: Người phát hành thấy cảnh báo trước khi bấm phát hành trong 100% RFQ mời dưới 3 nhà cung cấp.

## Assumptions

- Người trao thầu là người có quyền `proc.rfqs.award` như hiện nay. Quyền này không đổi.
- Hai loại lý do: nhà cung cấp độc quyền và lý do khác. Danh sách này cố định theo issue, chưa cho ADMIN cấu hình. Phòng Cung ứng chưa xác nhận có cần thêm loại.
- Tài liệu chọn từ danh sách tài liệu Cung ứng chưa gắn của dự án, giống chỗ chọn tệp báo giá hiện có. Người không có quyền tải lên thì nhờ Cung ứng tải lên trước.
- Cần thêm hai cột trên RFQ. Migration `AddRfqFewQuotesJustification` đi cùng PR.
- "Báo giá còn hiệu lực" dùng định nghĩa hiện có của trao thầu: chưa rút và chưa quá hạn hiệu lực.
- Ngoài phạm vi: cách quản lý "danh sách nhà cung cấp được duyệt". Danh sách này hiện là các nhà cung cấp đang hoạt động.
