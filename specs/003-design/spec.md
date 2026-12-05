# Module Specification: Thiết kế (Hồ Sơ Thiết Kế)

**Module**: 003-design (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-04

**Nguồn**: `docs/user_guide.md` mục 3.2; `docs/application_developer.md` mục 12.1 đến 12.4

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Hồ sơ thiết kế qua ba giai đoạn (Ý tưởng, Cơ sở, Chi tiết), đội ngũ, tiến độ công việc, trình duyệt nội bộ và quyết định của khách, quản lý revision, phát hành IFC, gửi IFC cho Cung ứng, đóng hồ sơ. Hồ sơ thuộc một Dự án (`001-projects`). Giấy phép và pháp lý ở `004-permits`. Thi công dùng IFC đã phát hành ở `005-construction`.

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Tạo hồ sơ chủ động, nhiều hồ sơ trong một Dự án | Implemented | Hồ sơ cũ còn gắn `DesignProjectId` |
| Đội ngũ, vai trò Chủ nhiệm và Chủ trì, quyền riêng trên hồ sơ | Implemented | |
| Tiến độ công việc: một người thực hiện, một người duyệt, CC, thuê ngoài | Implemented | |
| Thiết kế ý tưởng: phương án, hồ sơ, ý kiến khách, chốt phương án | Implemented | |
| Thiết kế cơ sở, điều kiện mở Thiết kế chi tiết | Implemented | |
| Thiết kế chi tiết, rà soát chéo | Implemented | |
| Trình duyệt nội bộ và ghi quyết định khách, biên bản TK-M03 và BB-02 | Implemented | |
| Revision, lý do, so sánh, thu hồi, khóa | Implemented | |
| Phát hành IFC, khóa bản đã phát hành, lịch sử | Implemented | |
| Gửi IFC cho Cung ứng, xác nhận đã nhận | Implemented | Không phải duyệt thiết kế |
| Đóng hồ sơ, xóa bản ghi con có xem trước ảnh hưởng | Implemented | |
| Xem 3D trực tiếp, video walkthrough, ghi chú trên bản vẽ, xuất gói IFC, xem DWG trực tiếp | Target | |
| Phê duyệt phát hành IFC ba bước (KTS, Chủ nhiệm, PM) so với luồng đã giao | Open decision | Xem FR-018 |
| Hủy thay cho xóa hồ sơ (bản nháp Hủy có lý do, bản đã trình khách chỉ thay bằng Rev mới) | Target | Đã trả lời 19/11 (câu 7), chưa làm (N-03); xem FR-019 |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ User Story 2 đến 6 và FR-010 đến FR-016. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Ba giai đoạn thiết kế đến IFC

```mermaid
flowchart LR
  A["Tạo hồ sơ: mở ở Ý tưởng"] --> B["Ý tưởng: trình phương án, ghi ý kiến khách"]
  B -->|"Khách duyệt, có TK-M03 đã ký: chốt một phương án"| C["Cơ sở"]
  C -->|"Đã trình đủ Kiến trúc, Kết cấu, MEP"| D["Chi tiết, rà soát chéo"]
  D -->|"Khách duyệt revision Chi tiết mới nhất, có BB-02"| E["Phát hành IFC"]
  E --> F["Gửi IFC cho Cung ứng"]
  F --> G["Cung ứng xác nhận đã nhận"]
  E --> H["Thi công chỉ dùng IFC đã phát hành"]
```

### Trình duyệt nội bộ và quyết định của khách

```mermaid
flowchart TD
  A["Chủ nhiệm tạo đợt trình nội bộ"] --> B["Người nhận chỉ góp ý, không duyệt"]
  B --> C["Chủ nhiệm trình khách, phiên bản bị khóa"]
  C --> D{"Quyết định của khách"}
  D -->|"Duyệt, cần biên bản đã ký"| E["Ký TK-M03 hoặc BB-02"]
  D -->|"Yêu cầu sửa hoặc Từ chối, cần lý do"| F["Tạo revision mới kèm lý do chuẩn"]
  F --> A
  E --> G["Mở đợt thu M-05, báo người phụ trách hợp đồng và Kế toán"]
```

Hồ sơ đã trình khách không Trả lại nội bộ được. Biên bản đã ký không tự lập đề nghị thanh toán.

### Công việc thiết kế có người duyệt độc lập

```mermaid
flowchart LR
  A["Giao việc: một người thực hiện, một người duyệt"] --> B["Người thực hiện bấm Hoàn thành"]
  B --> C["Chờ duyệt"]
  C -->|"Duyệt"| D["Đã duyệt"]
  C -->|"Trả lại"| E["Sửa rồi gửi lại"]
  E --> B
```

Công việc đang chờ duyệt hoặc đã duyệt không sửa được.

### Đóng hồ sơ

```mermaid
flowchart LR
  A["Hồ sơ đang làm"] -->|"Trưởng bộ phận Thiết kế hoặc quản trị viên, kèm lý do"| B["Đã đóng: chỉ xem, không mở lại"]
```

## User Scenarios & Testing

### User Story 1 - Lập hồ sơ và đội ngũ thiết kế (Priority: P1)

Kinh doanh hoặc người có đủ quyền tạo Hồ sơ thiết kế cho Dự án, kể cả trước khi có hợp đồng. Hồ sơ có một Chủ nhiệm và một hoặc nhiều Chủ trì.

**Why this priority**: không có hồ sơ và đội ngũ thì không giao được công việc thiết kế.

**Independent Test**: tạo hồ sơ từ Cơ hội, gán Chủ nhiệm, thử thêm Chủ nhiệm thứ hai, gỡ Chủ trì chính.

**Acceptance Scenarios**:

1. **Given** Cơ hội chưa có Dự án, **When** lưu Tạo hồ sơ thiết kế với Dự án đã chọn, **Then** Dự án gắn vào Cơ hội và hồ sơ mở ở giai đoạn Ý tưởng. Lưu lại lần nữa trả về hồ sơ đã có, không tạo trùng.
2. **Given** vai trò chỉ có quyền Thiết kế, **When** tạo trực tiếp từ danh sách, **Then** server từ chối. Cần quyền quản lý Hồ sơ thiết kế, Cơ hội và đội ngũ Dự án.
3. **Given** hồ sơ đã có Chủ nhiệm, **When** thêm Chủ nhiệm thứ hai, **Then** server từ chối.
4. **Given** gỡ Chủ trì chính, **Then** hệ thống chọn Chủ trì khác còn hiệu lực hoặc để trống.
5. **Given** là thành viên hồ sơ A, **When** mở hồ sơ B, **Then** không có quyền, kể cả cùng Dự án.
6. **Given** hợp đồng chuyển Đang thực hiện, **Then** hệ thống không tự tạo hồ sơ.

---

### User Story 2 - Tiến độ công việc có người duyệt độc lập (Priority: P1)

Mỗi công việc thiết kế có một người thực hiện nội bộ, một người duyệt độc lập, CC chỉ được biết.

**Why this priority**: bảo đảm kiểm tra chéo trước khi trình khách.

**Independent Test**: giao việc, Hoàn thành, trả lại, sửa, gửi lại, duyệt.

**Acceptance Scenarios**:

1. **Given** công việc thuê ngoài, **When** thiếu nhà cung cấp hoặc hợp đồng đầu vào loại Thiết kế hoặc Thầu phụ cùng dự án, **Then** server từ chối.
2. **Given** công việc chờ duyệt hoặc đã duyệt, **When** sửa, **Then** server từ chối. Công việc bị trả lại thì sửa và gửi lại được.
3. **Given** người thực hiện hoặc người duyệt không còn phân công trong dự án, **When** gửi hoặc duyệt, **Then** server từ chối.
4. **Given** người ngừng hoạt động, **When** thêm vào việc mới, **Then** server từ chối. CC cũ vẫn hiện kèm nhãn và nút gỡ.
5. **Given** sửa thông thường, **Then** không đánh dấu xong được. Chỉ nút Hoàn thành gửi cho người duyệt.

---

### User Story 3 - Thiết kế ý tưởng đến chốt phương án (Priority: P1)

Kinh doanh trình phương án cho khách, Chủ nhiệm ghi ý kiến và quyết định, chốt một phương án khi có biên bản ký.

**Why this priority**: chốt phương án mở các giai đoạn sau.

**Independent Test**: tải đủ hồ sơ, trình, ghi ý kiến, tạo R01, ghi Khách đã duyệt với TK-M03, chốt.

**Acceptance Scenarios**:

1. **Given** thiếu mô hình 3D hoặc phối cảnh thật, **When** trình, **Then** server chặn, kể cả khi các mục khác ghi Không áp dụng.
2. **Given** mục Không áp dụng, **Then** lý do tối thiểu 10 ký tự.
3. **Given** tệp chưa đồng bộ, đồng bộ lỗi, hoặc thuộc phương án hay revision khác, **When** trình, **Then** server chặn.
4. **Given** ý kiến khách ở phiên bản trước chưa phản hồi, **When** tạo R01 hoặc trình lại, **Then** server chặn.
5. **Given** chưa có TK-M03 đã ký (tệp đã đồng bộ, người ký phía khách, ngày ký), **When** Chốt phương án, **Then** server từ chối.
6. **Given** chốt một phương án, **Then** các phương án còn lại bị loại. Tài liệu đã trình và lịch sử vẫn giữ.
7. **Given** phiên bản đã trình, **Then** bị khóa.
8. **Given** tạo phiên bản mới, **Then** phải chọn lý do trong danh mục `drawing_revision_reason` do quản trị viên quản lý (seed 7 lý do: yêu cầu khách hàng, sai kỹ thuật, đồng bộ MEP, điều chỉnh vật liệu, khác, cơ quan nhà nước yêu cầu, lỗi nội bộ) và chỉ khi hồ sơ bị trả lại nội bộ hoặc khách yêu cầu sửa hoặc từ chối.

---

### User Story 4 - Thiết kế cơ sở và chi tiết, trình duyệt, quyết định của khách (Priority: P1)

Chủ nhiệm tạo đợt trình nội bộ, người nhận góp ý, Chủ nhiệm ghi quyết định của khách bằng biên bản đã ký.

**Why this priority**: là cổng giữa thiết kế, pháp lý và phát hành IFC.

**Independent Test**: duyệt ba bộ môn, trình Cơ sở, ghi BB-02, mở Chi tiết, kiểm tra đợt thu M-05 mở.

**Acceptance Scenarios**:

1. **Given** lần trình Cơ sở gần nhất chưa phủ đủ Kiến trúc, Kết cấu, MEP, **Then** Thiết kế chi tiết bị khóa và nút Mở Trình duyệt chỉ bước còn thiếu.
2. **Given** người không phải Chủ nhiệm, **When** tạo đợt trình, **Then** server từ chối.
3. **Given** người nhận được chỉ định, **When** góp ý, **Then** chỉ ghi góp ý, không duyệt.
4. **Given** Khách yêu cầu sửa hoặc Từ chối, **When** thiếu lý do, **Then** server từ chối.
5. **Given** Khách đã duyệt Cơ sở hoặc Chi tiết, **When** thiếu BB-02 đã ký, **Then** server từ chối. Ký BB-02 mở đợt thu M-05 đã chọn Mở khi khách nghiệm thu, dùng ngày ký làm hạn thu nếu chưa có, và báo người phụ trách hợp đồng cùng Kế toán.
6. **Given** tệp đợt trình không còn khớp bản đã trình, **When** tải, **Then** hệ thống chặn và giải thích, không thay tự động.
7. **Given** hồ sơ đã trình khách, **When** Trả lại nội bộ, **Then** server từ chối.
8. **Given** một đợt khác đã trình cùng revision, **Then** bản nháp còn lại bị khóa nút trình.

---

### User Story 5 - Phát hành IFC và gửi Cung ứng (Priority: P1)

Thiết kế phát hành IFC khi revision Chi tiết mới nhất được khách duyệt, rồi gửi cho người nhận Cung ứng xác nhận đã nhận.

**Why this priority**: thi công chỉ dùng IFC đã phát hành.

**Independent Test**: phát hành thiếu bằng chứng, phát hành đủ, gửi Cung ứng, xác nhận.

**Acceptance Scenarios**:

1. **Given** revision Chi tiết mới nhất chưa được khách duyệt, **When** phát hành, **Then** server chặn và đợt giữ Nháp.
2. **Given** bản vẽ có tệp chính không khớp bằng chứng khách duyệt, **Then** tệp phụ đã duyệt không thay thế được và thông báo chỉ rõ bản vẽ.
3. **Given** đợt đã phát hành, **Then** bản vẽ bị khóa. Hủy đợt không mất lịch sử.
4. **Given** người nhận Cung ứng chưa có quyền xác nhận IFC, **When** xác nhận, **Then** server từ chối. Thiết kế không xác nhận thay.
5. **Given** xác nhận đã nhận, **Then** không tạo RFQ hay đề nghị mua, và hệ thống ghi người cùng thời điểm xác nhận đầu tiên.
6. **Given** bản vẽ khác bản đã phát hành, **When** tải, **Then** hệ thống chặn.

---

### User Story 6 - Đóng hồ sơ (Priority: P3)

Trưởng bộ phận Thiết kế đóng hồ sơ không tiếp tục, ghi lý do.

**Why this priority**: không ai được xóa bộ hồ sơ, nhưng hồ sơ dừng phải rời danh sách việc.

**Independent Test**: đóng hồ sơ, thử mở lại, thử sửa.

**Acceptance Scenarios**:

1. **Given** Trưởng bộ phận Thiết kế hoặc quản trị viên, **When** Đóng hồ sơ kèm lý do, **Then** hồ sơ chỉ xem, không mở lại, hiện lý do và ngày đóng.
2. **Given** bản ghi con đã trình khách, **When** xóa vĩnh viễn, **Then** server từ chối. Bản ghi con đủ điều kiện chỉ BGĐ hoặc SUPER_ADMIN xóa, sau xem bảng ảnh hưởng và gõ đúng mã.

### Edge Cases

- Chọn hợp đồng trong form hồ sơ tự điền Khách hàng và các ngày còn trống. Ngày đã tự nhập giữ nguyên khi đổi hợp đồng.
- Ô Hợp đồng chỉ liệt kê hợp đồng ký với khách hàng đã chọn, không có đơn mua hàng.
- Kết thúc thành viên ở tab Đội ngũ chỉ được khi mọi vai trò của người đó thuộc Thiết kế.
- Người nhận ngoài đội ngũ mở thẳng đợt trình được giao nhưng không vào tab hay tài liệu khác.
- Không xóa hàng loạt bản vẽ Thiết kế chi tiết.
- Thành viên lưu xong phải tải lại trang hồ sơ để dùng quyền mới.
- Quyền Xóa trên hồ sơ không cho xóa vĩnh viễn, duyệt hay phát hành IFC.

## Requirements

### Functional Requirements

- **FR-001** (Implemented): Hồ sơ thiết kế MUST chỉ tạo bằng thao tác chủ động. Một Dự án MUST có nhiều hồ sơ, đội ngũ và tiến độ riêng cho từng hồ sơ.
- **FR-002** (Implemented): Mỗi hồ sơ MUST có tối đa một Chủ nhiệm (`DESIGN_MANAGER`). Hồ sơ MAY có nhiều Chủ trì với một Chủ trì chính.
- **FR-003** (Implemented): Người phụ trách hồ sơ MUST cấp quyền Xem, Tạo, Sửa, Xóa riêng cho từng thành viên. Quyền ghi MUST giữ quyền Xem. Chủ nhiệm và Chủ trì chính MUST luôn đủ quyền. Lịch sử MUST ghi quyền đã lưu tại thời điểm đó.
- **FR-004** (Implemented): Công việc thiết kế MUST có một người thực hiện nội bộ, một người duyệt độc lập (người thực hiện không tự duyệt, `DetailDesignScheduleService`), CC. Công việc thuê ngoài MUST có cả nhà cung cấp và hợp đồng đầu vào cùng dự án.
- **FR-005** (Implemented): Công việc thiết kế MUST chọn được mốc WBS của tiến độ tổng đã phát hành, ngày kế hoạch nằm trong ngày của mốc.
- **FR-006** (Implemented): Giai đoạn Ý tưởng MUST yêu cầu mô hình 3D hoặc phối cảnh thật, tệp thuộc đúng phương án và revision và đã đồng bộ. Phiên bản đã trình MUST bị khóa. Số lần trình nội bộ MUST ghi riêng với số revision.
- **FR-007** (Implemented): Phiên bản mới R01 trở đi MUST chỉ tạo sau khi bị trả lại nội bộ hoặc khách yêu cầu sửa hay từ chối, và MUST có lý do từ danh mục.
- **FR-008** (Implemented): Chốt phương án MUST cần khách đã duyệt và biên bản TK-M03 đã ký, đã đồng bộ, tách riêng. Chốt một phương án MUST loại các phương án còn lại.
- **FR-009** (Implemented): Thiết kế chi tiết MUST khóa đến khi lần trình Cơ sở gần nhất phủ Kiến trúc, Kết cấu, MEP.
- **FR-010** (Implemented): Chỉ Chủ nhiệm MUST tạo đợt trình nội bộ và ghi quyết định khách. Người nhận MUST chỉ góp ý. Quyền nhận hồ sơ trình MUST cấu hình được bằng quyền **Nhận hồ sơ trình nội bộ Thiết kế**.
- **FR-011** (Implemented): Khách đã duyệt MUST cần biên bản đã ký: TK-M03 cho Ý tưởng, BB-02 cho Cơ sở và Chi tiết. Khách yêu cầu sửa và Từ chối MUST có lý do.
- **FR-012** (Implemented): Biên bản khách duyệt đã ký (TK-M03 cho Ý tưởng, BB-02 cho Cơ sở và Chi tiết) MUST mở đợt thu gắn giai đoạn đó (M-05), báo người phụ trách hợp đồng và Kế toán phụ trách, và MUST NOT tự lập đề nghị thanh toán (`DesignReviewService`, `DesignAcceptanceMilestoneService`).
- **FR-013** (Partial): Revision MUST có lý do thay đổi, so sánh, đánh dấu bản hiệu lực, thu hồi hoặc khóa bản cũ, và thông báo bộ phận liên quan. Đã giao: lý do bắt buộc, đánh dấu bản hiệu lực, so sánh siêu dữ liệu hai revision. Khoảng trống: chưa gửi thông báo (mẫu `design.revision.created` đã seed nhưng không service nào gửi), chưa so sánh nội dung tệp.
- **FR-014** (Implemented): IFC MUST chỉ phát hành khi revision Thiết kế chi tiết mới nhất đã được khách duyệt. Tệp chính MUST khớp bằng chứng. Bản đã phát hành MUST bị khóa. Thi công MUST chỉ dùng IFC đã phát hành.
- **FR-015** (Implemented): Gửi IFC cho Cung ứng MUST chỉ gồm nhận, xem, xác nhận. Server MUST ghi người và thời điểm xác nhận đầu tiên.
- **FR-016** (Implemented): Hồ sơ đã đóng MUST chỉ xem, không mở lại. Quyền đóng mặc định cấp cho Trưởng bộ phận Thiết kế (`DEPT_HEAD`) và quản trị viên. Xóa vĩnh viễn bản ghi con MUST theo quy trình xóa vĩnh viễn aggregate (hiến pháp, Hard delete).
- **FR-017** (Target): Hệ thống SHOULD hỗ trợ xem 3D trực tiếp, video walkthrough, ghi chú trên bản vẽ, xuất gói IFC, xem DWG trực tiếp.
- **FR-018** (Open decision): Bước PM phê duyệt phát hành IFC (câu 6, docs/Nicon/MoMs/2026-11-19/). Code phát hành IFC trong một bước cho người có quyền `design.ifc.release` (mặc định Chủ nhiệm thiết kế, Trưởng bộ phận Thiết kế, PM), không có bước PM riêng sau bước Kiểm tra của Chủ nhiệm. PRD 8 module (bản cũ) ghi KTS, Trưởng phòng Thiết kế, PM; Bộ quy trình lần 2 ghi KTS, Chủ nhiệm, PM. Chủ sở hữu quyết định: NICON.
- **FR-019** (Target): Hồ sơ thiết kế MUST NOT bị xóa. Bản nháp chưa trình nội bộ thì Hủy kèm lý do (người lập hoặc Chủ nhiệm); bản đã trình khách hoặc đã phát hành IFC chỉ thay bằng Rev mới, bản cũ chuyển Hết hiệu lực và bị thu hồi phía công trường (câu 7, N-03). Đóng cả bộ hồ sơ đã giao ở FR-016.
- **FR-020** (Open decision): Câu 4 và 6 (19/11) coi đầu việc thiết kế là công việc, người giao xác nhận Xong, không phải bước duyệt. Code giữ người duyệt độc lập cho từng đầu việc (FR-004). Chủ sở hữu quyết định: NICON.
- Đã chốt và đã giao: người nhận trình nội bộ chỉ xem và bình luận, chỉ Chủ nhiệm ghi nhận quyết định khách (họp 03/10/2026, QĐ-17; FR-010). Trưởng và phó phòng Thiết kế không nhận thông báo mặc định của mọi dự án, muốn theo dõi thì tự thêm mình vào đội với vai trò I (câu 6, Q-07).

### Key Entities

- **DesignProject (Hồ sơ thiết kế)**: gắn Dự án, giai đoạn, Chủ nhiệm, Chủ trì, ngày bắt đầu và hạn.
- **ConceptOption, BasicDesignDoc, DrawingRevision**: phương án ý tưởng, hồ sơ cơ sở theo bộ môn, bản vẽ chi tiết và revision.
- **Design task**: công việc tiến độ thiết kế, người thực hiện, người duyệt, CC, thuê ngoài.
- **Design review (trình duyệt)**: đợt trình nội bộ, người nhận, góp ý, quyết định khách, biên bản.
- **IFC release**: đợt phát hành, bản vẽ, người nhận Cung ứng, xác nhận.

## Success Criteria

### Measurable Outcomes

- **SC-001**: 0 đợt IFC ở Đã phát hành khi revision Chi tiết mới nhất chưa có quyết định Khách đã duyệt kèm biên bản.
- **SC-002**: 0 công việc thiết kế Đã duyệt mà người duyệt trùng người thực hiện.
- **SC-003**: 100% quyết định Khách đã duyệt có biên bản đã ký, người ký phía khách và ngày ký.
- **SC-004**: Mọi lần đóng hồ sơ có lý do, người đóng và ngày đóng.

## Assumptions

- Khách không đăng nhập hay ký qua cổng. Biên bản ký được tải lên và đồng bộ lên Drive (`008-documents-drive`).
- Tiến độ tổng thể nhập từ MS Project hoặc Excel ở Dự án (CRM lập khung, Thiết kế chi tiết hóa trong khung theo quyết định 31/10/2026), không nhập ở tab Tiến độ của hồ sơ thiết kế.
- Menu gọi là **Hồ Sơ Thiết Kế** theo quyết định 31/10/2026.

## Khác biệt với tài liệu khách hàng

Nguồn: `Gop_y_lap_trinh_v2` câu 6 và 7, QT-04 trong `docs/Nicon/MoMs/2026-11-19/`.

- **Open decision**: Khách yêu cầu phát hành IFC qua ba bước: KTS lập, Chủ nhiệm thiết kế kiểm tra, PM phê duyệt. Đối chiếu với luồng đã giao ở spec này; nếu khác, ghi chênh lệch và hỏi chủ sản phẩm trước khi đổi.
- **Target**: Không xóa hồ sơ thiết kế. Bản nháp chưa trình thì Hủy kèm lý do; đã trình khách hoặc phát hành IFC thì chỉ thay bằng Rev mới và bản cũ chuyển "Hết hiệu lực". Đóng cả bộ hồ sơ đã có (FR-016); phần còn thiếu là bỏ xóa cứng (việc N-03).
- Họp 03/10/2026: "Dự án thiết kế" đổi tên "Hồ sơ thiết kế"; Phòng Thiết kế không tạo dự án; Chủ nhiệm thiết kế là Design Manager, cao hơn Design Lead.

## Khoảng trống so với bảng BreakTask

Nguồn: `docs/Nicon_BreakTask_v1.xlsx` (đối chiếu source `7813bc5d`, 21/10/2026) và PRD 8 module; code đã đối chiếu ngày 04/12/2026.

- **Target**: Đóng dấu điện tử "Issued For Construction" lên từng tệp bản vẽ IFC. Code chỉ phát hành phiếu IFC và khóa bản đã phát hành, không đóng dấu lên tệp (BreakTask dòng 38).
- **Partial**: So sánh revision chỉ so siêu dữ liệu hai revision cùng bản vẽ, không so nội dung tệp. Chưa sửa hay xóa revision đã ghi nhận (dòng 34, 96).
- **Partial**: Review chéo gắn tệp; chưa có ghi chú đồ họa trực tiếp trên bản vẽ (dòng 32).
- Chỉ bản vẽ IFC đã phát hành hiện ở phía công trường (PRD 8 module, mục 2; `005-construction` FR-018).

## Liên kết

- Module liên quan: `001-projects`, `002-crm-sales`, `004-permits`, `005-construction`, `006-procurement-boq` (nhận IFC), `008-documents-drive`.
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 12.1 đến 12.4.
