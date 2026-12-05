# Module Specification: CRM, Báo giá, Đấu thầu, Khảo sát, Hợp đồng

**Module**: 002-crm-sales (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-04

**Nguồn**: `docs/user_guide.md` mục 2.5, 3.1; `docs/application_developer.md` mục 8, 10.6; quyết định ghi ở `docs/user_guide.md` mục 2.5.5

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Đường bán hàng từ Khách hàng, Lead, Cơ hội, Khảo sát, Báo giá, Đấu thầu tới Hợp đồng đầu ra. Sổ hợp đồng cũng giữ hợp đồng đầu vào (Cung ứng, Thầu phụ). Dự án dùng chung ở `001-projects`. Nhập BOQ và giá đầu vào ở `006-procurement-boq`. Phải thu, phải trả, VO ở `007-finance`.

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Khách hàng, người liên hệ, lịch sử chăm sóc, lĩnh vực kinh doanh | Implemented | |
| Lead có phân khúc, chuyển Lead thành Cơ hội và Dự án | Implemented | |
| Cơ hội 5 bước, Kanban, lý do Thua | Implemented | |
| Cổng 1, phiếu đánh giá cơ hội PH-01 | Implemented | Người duyệt mặc định là Open decision (xem User Story 2) |
| Báo giá: Suất đầu tư, BOQ, phiên bản, Excel 4 ngôn ngữ, gửi khách | Implemented | |
| Luồng duyệt báo giá, Tài chính rà soát thương mại | Implemented | |
| Người duyệt báo giá mặc định | Open decision | Code: một bước, Trưởng phòng Cung ứng (họp 31/10); ma trận 19/11: Trưởng bộ phận Kinh doanh rồi Ban giám đốc |
| Đấu thầu: 6 bước, checklist, kế hoạch, dự toán, nộp, kết quả, tỷ lệ trúng | Implemented | |
| Khảo sát: ảnh, video, điều kiện, PDF, thông báo lịch | Implemented | |
| Hợp đồng: vòng đời đầy đủ, phụ lục, đợt thanh toán, nhắc gia hạn, tái ký | Implemented | |
| Xem xét hợp đồng bán ra trước khi ký (Pháp chế và Kế toán, TBP Kinh doanh, BGĐ) | Implemented | Quyết định 02/12/2026 |
| Bước duyệt hợp đồng mua vào theo hạn mức (TBP Cung ứng, PM hoặc BGĐ) | Target | Việc N-06 |
| Tiến độ tổng dự án: phiên bản, duyệt, nhập MS Project XML và Excel | Implemented | Mô tả ở `001-projects` |
| Mẫu checklist theo loại hợp đồng | Open decision | Xem `004-permits` FR-012, FR-013 |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ User Story 1 đến 5 và FR-003 đến FR-026. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Đường bán hàng tổng thể

```mermaid
flowchart LR
  L["Lead"] -->|"Chuyển thành Cơ hội"| O1["Cơ hội: Tiếp cận"]
  O1 --> O2["Khảo sát"]
  O2 --> G{"Cổng 1 đã qua?"}
  G -->|"Chưa"| P["Phiếu đánh giá PH-01"]
  P --> G
  G -->|"Rồi"| O3["Báo giá hoặc Đấu thầu"]
  O3 --> O4["Thương thảo"]
  O4 --> C["Hợp đồng đầu ra Đã ký"]
  C --> W["Cơ hội Won"]
  O1 -.->|"Thua, cần lý do và ghi chú"| LOST["Cơ hội Thua"]
  O2 -.-> LOST
  O3 -.-> LOST
  O4 -.-> LOST
```

Cơ hội chỉ đi lần lượt, không nhảy cóc và không lùi. Cơ hội từ Báo giá trở đi coi như đã qua Cổng 1.

### Cổng 1: đánh giá cơ hội

```mermaid
flowchart TD
  A["Người phụ trách lập phiếu PH-01"] --> B{"Đủ khảo sát và lý do cho rủi ro Cao?"}
  B -->|"Thiếu"| B1["Liệt kê mục thiếu, nút Bổ sung"]
  B1 --> A
  B -->|"Đủ"| C["Gửi duyệt"]
  C --> D["Bước 1 theo luồng cấu hình: kiểm tra"]
  D -->|"Trả lại kèm lý do"| A
  D --> E["Bước cuối theo luồng cấu hình: quyết định"]
  E -->|"Duyệt"| F["Qua Cổng 1: mở Tạo báo giá, chuyển Báo giá/Đấu thầu, tạo hợp đồng"]
  E -->|"Dừng, cần lý do thua"| G["Cơ hội Thua"]
```

Người duyệt mặc định là Open decision. Khi chưa cấu hình luồng, code dùng Trưởng bộ phận Kinh doanh kiểm tra rồi Ban Giám đốc duyệt; ADMIN đổi được ở Cài đặt, Luồng duyệt. Người gửi và người phụ trách Cơ hội không được duyệt.

### Vòng đời Báo giá

```mermaid
stateDiagram-v2
  [*] --> Nhap: Tạo báo giá
  Nhap --> ChoDuyet: Gửi duyệt nội bộ
  ChoDuyet --> Nhap: Trả lại
  ChoDuyet --> DaDuyet: Người duyệt khác người lập
  DaDuyet --> Nhap: Sửa giá sau duyệt
  DaDuyet --> DaGui: Gửi khách, cần rà soát Tài chính đúng phiên bản
  DaGui --> KhachDuyet: Khách duyệt
  DaGui --> TuChoi
  DaGui --> HetHan
  KhachDuyet --> [*]

  state "Nháp" as Nhap
  state "Chờ duyệt nội bộ" as ChoDuyet
  state "Đã duyệt" as DaDuyet
  state "Đã gửi khách" as DaGui
  state "Khách đã duyệt" as KhachDuyet
  state "Từ chối" as TuChoi
  state "Hết hạn" as HetHan
```

Báo giá còn có trạng thái Đã huỷ. Thứ tự trạng thái theo FR-006; các cạnh sau Đã gửi khách (Khách đã duyệt, Từ chối, Hết hạn) là các trạng thái spec liệt kê, không phải bảng chuyển trạng thái đã kiểm chứng.

### Đấu thầu: sáu bước

```mermaid
flowchart LR
  S1["1. Nhận thông tin"] --> S2["2. Lập kế hoạch đấu thầu"]
  S2 --> S3["3. Triển khai lập hồ sơ thầu"]
  S3 --> S4["4. Đánh giá hồ sơ thầu"]
  S4 --> S5["5. Nộp thầu"]
  S5 --> S6["6. Kết quả đấu thầu"]
  S6 -->|"Trúng"| W["Tạo cơ hội: về Thương thảo"]
  S6 -->|"Trượt"| X["Trượt"]
```

Bốn bước đầu cần duyệt chuyển bước, và người duyệt khác người gửi cùng người phụ trách gói thầu. Nộp thầu cần đủ sáu điều kiện: nhóm kế hoạch hoàn thành, checklist bắt buộc, dự toán duyệt, Dự án cùng Tài chính rà soát hồ sơ thầu, quyền nộp, duyệt tới bước Nộp thầu. Sau khi nộp, hệ thống lưu bản chụp không sửa được.

### Vòng đời Hợp đồng bán ra

```mermaid
stateDiagram-v2
  [*] --> BanNhap
  BanNhap --> XemXet: Gửi xem xét
  XemXet --> BanNhap: Một người trả lại, kèm lý do
  XemXet --> DaDuyet: Pháp chế, Kế toán, Trưởng bộ phận Kinh doanh, Ban Giám đốc đều duyệt
  DaDuyet --> DaKy: Có bản scan hợp đồng đã ký
  DaKy --> ThucHien: Hợp đồng thiết kế, thi công, D&B cần xong kích hoạt pháp lý
  ThucHien --> TamDung
  TamDung --> ThucHien
  ThucHien --> QuyetToan: Có HD-04 và giá trị được Ban Giám đốc duyệt
  QuyetToan --> ThanhLy: Mọi đợt thanh toán đã thanh toán
  ThanhLy --> [*]

  state "Bản nháp" as BanNhap
  state "Đang xem xét" as XemXet
  state "Đã duyệt" as DaDuyet
  state "Đã ký" as DaKy
  state "Đang thực hiện" as ThucHien
  state "Tạm dừng" as TamDung
  state "Đã quyết toán" as QuyetToan
  state "Đã thanh lý" as ThanhLy
```

Khi đánh dấu Đã ký, Cơ hội sang Won, báo giá sang Khách đã duyệt và Khách hàng sang Signed, trong cùng lần lưu (FR-026). Cơ hội đã Thua giữ nguyên Thua. Hợp đồng còn có trạng thái Đã huỷ. Cạnh Đang thực hiện với Tạm dừng lấy từ danh sách trạng thái ở FR-015.

Bước 1 của xem xét có hai người: Pháp chế duyệt trước, rồi Kế toán, cả hai phải duyệt. Hợp đồng mua vào ký được từ Bản nháp (FR-024 là Target).

## User Scenarios & Testing

### User Story 1 - Từ Lead đến Cơ hội và Dự án (Priority: P1)

Nhân viên Kinh doanh chuyển Lead thành Cơ hội. Hệ thống tạo hoặc dùng lại Khách hàng, tạo Cơ hội và Dự án Lập kế hoạch.

**Why this priority**: đây là cửa vào của mọi dự án bán hàng.

**Independent Test**: chuyển một Lead, kiểm tra ba bản ghi, hoàn tác, rồi chuyển vào một Cơ hội có sẵn.

**Acceptance Scenarios**:

1. **Given** Lead chưa chuyển, **When** chuyển thành Cơ hội mới, **Then** có Khách hàng, Cơ hội ở Tiếp cận, Dự án ở Lập kế hoạch, và Lead bị khóa.
2. **Given** chuyển vào Cơ hội có sẵn, **Then** không tạo Dự án.
3. **Given** vừa chuyển, **When** hoàn tác, **Then** chỉ xóa Dự án tự tạo khi Dự án chưa có gì gắn vào.
4. **Given** Cơ hội ở Tiếp cận, **When** chuyển thẳng sang Thương thảo, **Then** server từ chối. Cơ hội chỉ đi lần lượt, không lùi.
5. **Given** Cơ hội chọn Thua, **When** thiếu lý do hoặc ghi chú, **Then** server từ chối.

---

### User Story 2 - Cổng 1 đánh giá cơ hội (Priority: P1)

**Open decision**: câu M-01 (Góp ý lập trình v2, 19/11/2026) ghi Ban giám đốc duyệt Cổng 1; code mặc định Trưởng bộ phận Kinh doanh kiểm tra rồi Ban giám đốc duyệt, và ADMIN đổi được ở Cài đặt, Luồng duyệt. Chủ sở hữu quyết định: NICON.

Cơ hội ở Tiếp cận hoặc Khảo sát phải qua Cổng 1 trước khi tạo báo giá, chuyển Báo giá/Đấu thầu hoặc tạo hợp đồng.

**Why this priority**: chặn báo giá và hợp đồng cho cơ hội chưa được đánh giá rủi ro.

**Independent Test**: gửi phiếu thiếu mục, bổ sung, gửi duyệt, duyệt hai bước, kiểm tra nút Tạo Báo giá mở ra.

**Acceptance Scenarios**:

1. **Given** phiếu thiếu khảo sát hoàn thành hoặc có rủi ro Cao không ghi lý do, **When** Gửi duyệt, **Then** phiếu liệt kê từng mục thiếu kèm nút Bổ sung.
2. **Given** luồng chưa cấu hình, **Then** mặc định Trưởng bộ phận Kinh doanh kiểm tra rồi Ban Giám đốc duyệt.
3. **Given** người gửi hoặc người phụ trách cơ hội, **When** duyệt phiếu, **Then** server từ chối. Một người chỉ duyệt một bước.
4. **Given** bước cuối chọn Dừng, **Then** cần lý do thua và ghi chú, Cơ hội chuyển Thua.
5. **Given** Cơ hội chưa qua Cổng 1, **When** tạo hợp đồng, **Then** server chặn. Báo giá cũ vẫn xem được.

---

### User Story 3 - Báo giá có giá đầu vào và rà soát Tài chính (Priority: P1)

Kinh doanh lập báo giá từ giá đầu vào đã duyệt, duyệt nội bộ, qua Tài chính rà soát, rồi gửi khách.

**Why this priority**: báo giá là căn cứ giá của hợp đồng đầu ra.

**Independent Test**: tạo báo giá nháp, yêu cầu giá đầu vào, chọn nguồn, gửi duyệt, rà soát, gửi khách. Sửa giá sau duyệt và kiểm tra báo giá về Nháp.

**Acceptance Scenarios**:

1. **Given** Cơ hội thuộc Dự án, **When** tạo báo giá, **Then** có bản nháp chưa có giá.
2. **Given** giá đầu vào Đã duyệt, còn hiệu lực, cùng dự án và cùng nhóm công việc Cung ứng, **When** chọn làm nguồn, **Then** tổng tiền được chụp lại. Sửa giá đầu vào sau đó không đổi giá đã báo.
3. **Given** phương thức Suất đầu tư, **When** chưa có bảng đơn giá áp dụng, **Then** form hiện ba bước thiết lập và liên kết tới Mẫu báo giá, Suất đầu tư.
4. **Given** phương thức BOQ và dự án có BOQ đã duyệt mới hơn bản đang dùng, **When** Gửi duyệt, **Then** server chặn.
5. **Given** chưa có rà soát thương mại Đã duyệt đúng phiên bản, **When** Gửi khách, **Then** server từ chối.
6. **Given** báo giá chưa gắn Dự án, **Then** hệ thống yêu cầu gắn Dự án trước.
7. **Given** mạng lỗi và người dùng lưu lại, **Then** không tạo báo giá trùng.

---

### User Story 4 - Đấu thầu từ thư mời tới kết quả (Priority: P1)

Kinh doanh hoặc QS lập gói thầu, các phòng làm theo kế hoạch, Tài chính rà soát, nộp, ghi kết quả.

**Why this priority**: là đường vào thứ hai của hợp đồng.

**Independent Test**: tạo gói thầu, hoàn tất sáu điều kiện nộp, nộp, ghi Trúng và tạo Cơ hội.

**Acceptance Scenarios**:

1. **Given** gói thầu chọn Dự án, **When** tạo, **Then** hệ thống giao sẵn nhóm Kế hoạch đấu thầu cho từng phòng theo QT-02 và báo phòng nào chưa xác định được Trưởng bộ phận.
2. **Given** thiếu một trong sáu điều kiện nộp (nhóm kế hoạch hoàn thành, checklist bắt buộc, dự toán duyệt, Dự án cùng Tài chính rà soát hồ sơ thầu, quyền nộp, duyệt tới bước Nộp thầu), **When** nộp, **Then** server từ chối và liệt kê điều kiện còn chặn.
3. **Given** gói thầu đã nộp, **Then** hệ thống lưu bản chụp không sửa được gồm phiên bản bằng chứng, dự toán, kế hoạch, rà soát Tài chính, người nộp, thời điểm.
4. **Given** Trúng, **When** chọn Tạo cơ hội từ gói thầu, **Then** Cơ hội về Thương thảo, giá trị bằng dự toán đã duyệt mới nhất. Tạo hợp đồng là thao tác riêng.
5. **Given** kỳ không có gói nộp, **Then** tỷ lệ trúng hiện trạng thái trống, khác 0%.
6. **Given** dòng checklist, **When** người đánh dấu Đã nộp trùng người làm dòng đó, **Then** server từ chối.

---

### User Story 5 - Hợp đồng đầu ra: xem xét, ký, thực hiện, quyết toán (Priority: P1)

Hợp đồng bán ra qua xem xét nội bộ, ký có bản scan, thực hiện, quyết toán, thanh lý.

**Why this priority**: hợp đồng ký mở khóa pháp lý, thi công và phải thu.

**Independent Test**: đi qua mọi trạng thái bằng đúng vai trò, rồi thử từng bước vi phạm điều kiện.

**Acceptance Scenarios**:

1. **Given** hợp đồng bán ra ở Bản nháp, **Then** không có nút Đánh dấu Đã ký. Phải qua Đang xem xét và Đã duyệt.
2. **Given** bước 1 có Pháp chế và Kế toán, **When** chỉ một người duyệt, **Then** hợp đồng chưa sang Trưởng bộ phận Kinh doanh. Một người trả lại thì hợp đồng về Nháp, kèm lý do.
3. **Given** thiếu bản scan hợp đồng đã ký, **When** Đánh dấu Đã ký, **Then** hợp đồng giữ Bản nháp và ứng dụng mở tab Tài liệu.
4. **Given** hợp đồng thiết kế, thi công hoặc D&B, **When** Chuyển Đang thực hiện mà chưa hoàn tất kích hoạt pháp lý, **Then** server từ chối.
5. **Given** thiếu HD-04 hoặc giá trị quyết toán chưa được BGĐ duyệt, **When** Ghi nhận quyết toán, **Then** server từ chối.
6. **Given** còn đợt thanh toán chưa Đã thanh toán, **When** Ghi nhận thanh lý, **Then** server từ chối. Đã thanh lý không sửa, không hủy được.
7. **Given** ngày không theo thứ tự ký, bắt đầu, kết thúc, **Then** server từ chối.
8. **Given** báo giá nguồn đã dùng cho một hợp đồng đang hiệu lực, **When** gắn vào hợp đồng khác, **Then** server từ chối.

---

### User Story 6 - Chăm sóc, nhắc gia hạn và tái ký (Priority: P2)

Người phụ trách ghi chăm sóc, lên lịch email nhắc, lập hợp đồng tiếp nối.

**Why this priority**: giữ doanh thu lặp lại, nhưng không chặn đường chính.

**Independent Test**: ghi chú chăm sóc, lên lịch email, kiểm tra chiều hợp đồng bị khóa, lập hợp đồng tiếp nối.

**Acceptance Scenarios**:

1. **Given** có ghi chú chăm sóc đầu tiên hoặc email nhắc đầu tiên bắt đầu gửi, **Then** chiều Upstream hoặc Downstream của hợp đồng bị khóa, kể cả khi chưa rõ kết quả gửi.
2. **Given** đã có lịch nhắc cùng loại đang chờ, **When** tạo lịch mới, **Then** server từ chối đến khi hủy lịch cũ.
3. **Given** thông tin hợp đồng, ngày kết thúc, người nhận hoặc quyền thay đổi sau khi xem trước, **When** xác nhận lịch, **Then** hệ thống yêu cầu xem trước lại.
4. **Given** lập hợp đồng tiếp nối, **Then** hợp đồng mới không chép ngày ký, thanh toán, VO, QS, tệp đã ký, email nhắc, lịch sử chăm sóc.
5. **Given** Cơ hội tiếp nối ở trạng thái Thua, **Then** không tạo được hợp đồng. Khách quay lại thì tạo Cơ hội mới.

---

### User Story 7 - Khảo sát hiện trường (Priority: P2)

Kinh doanh ghi khảo sát gắn Cơ hội và Dự án, kèm ảnh, video, điều kiện, tọa độ.

**Why this priority**: là đầu vào bắt buộc của Cổng 1.

**Independent Test**: tạo khảo sát, tải từng loại tệp, nhập CSV điều kiện, đổi giờ và kiểm tra thông báo.

**Acceptance Scenarios**:

1. **Given** Cơ hội, Dự án, Khách hàng không khớp nhau, **When** lưu khảo sát, **Then** server từ chối.
2. **Given** tệp có nội dung không đúng với đuôi tệp, hoặc quá 100 MiB, **Then** server từ chối.
3. **Given** đổi ngày hoặc giờ, **Then** mọi người đã có trên phiếu (trừ người sửa) nhận thông báo lịch mới. Sửa ghi chú hoặc địa điểm không gửi thông báo.
4. **Given** CSV điều kiện có một dòng lỗi, **Then** không dòng nào được lưu.
5. **Given** PM, **Then** chỉ xem khảo sát. Kinh doanh có cả xem và quản lý.

### Edge Cases

- Không xóa được Khách hàng còn Cơ hội, Gói thầu, Hợp đồng hoặc Dự án độc lập.
- Hợp đồng đủ điều kiện cuối cùng của Cơ hội đã ký không được hủy, gỡ liên kết hay xóa.
- Báo giá có hợp đồng tham chiếu không xóa được. Bảng ảnh hưởng chỉ ra hợp đồng.
- Số hợp đồng đề xuất `HD-YYYY-NNNN` có thể nhảy khi có người vừa tạo hợp đồng khác.
- Báo giá cũ lập từ bảng đơn giá hoặc dòng gõ tay vẫn xem được nhưng phải áp dụng BOQ dự án trước khi lưu hoặc gửi duyệt lại.
- Biên bản quyết toán hoặc thanh lý duy nhất của hợp đồng đã ở trạng thái đó không xóa được.
- Email nhắc kẹt ở Đang gửi sau sự cố cần kiểm tra vận hành. Hệ thống không tự gửi lại.
- Mã gói thầu `TD-YYYY-NNNN` tiếp nối mã lớn nhất đang dùng, xóa gói thầu không ảnh hưởng mã mới.

## Requirements

### Functional Requirements

- **FR-001** (Implemented): Khách hàng MUST phân biệt cá nhân và doanh nghiệp. Khách doanh nghiệp MUST có Người liên hệ chính tách khỏi người đại diện theo pháp luật. Năm sinh người đại diện MUST NOT sau năm hiện tại. Ngày chăm sóc MUST NOT là ngày tương lai.
- **FR-002** (Implemented): Lĩnh vực kinh doanh MUST lấy từ dữ liệu chuẩn `business_sector` và phân khúc Lead từ `lead_segment`, do Quản trị viên chỉnh tập trung (hiến pháp, Principle III). Lĩnh vực bị tắt MUST giữ trên khách hàng đã chọn.
- **FR-003** (Implemented): Cơ hội MUST có giai đoạn Prospecting, Qualification, Proposal, Negotiation, Won, Lost. Giai đoạn đi lần lượt, không nhảy cóc, không lùi. Won MUST cần hợp đồng liên kết có ngày ký, không Nháp hoặc Đã hủy.
- **FR-004** (Implemented): Cổng 1 MUST chặn tạo báo giá, chuyển Proposal và tạo hợp đồng với Cơ hội ở Prospecting hoặc Qualification chưa qua cổng. Cơ hội ở Proposal trở đi MUST coi là đã qua cổng.
- **FR-005** (Implemented): Người gửi và người phụ trách Cơ hội MUST NOT duyệt phiếu Cổng 1. Luồng duyệt MUST đọc từ Cài đặt, Luồng duyệt.
- **FR-006** (Implemented): Báo giá MUST có trạng thái Nháp, Chờ duyệt nội bộ, Đã duyệt, Đã gửi khách, Khách đã duyệt, Từ chối, Hết hạn, Đã huỷ. Mọi lần lưu MUST tạo lịch sử phiên bản và hỗ trợ so sánh. Báo giá MUST có loại (Thiết kế, Thi công, Thiết kế và thi công) và chi phí dự kiến trước VAT; gửi duyệt MUST cần cả hai. Biên lợi nhuận dự kiến là (giá sau chiết khấu, trước VAT trừ chi phí) chia giá đó, làm tròn 1 chữ số thập phân. Gửi duyệt MUST bị chặn khi biên thấp hơn ngưỡng tối thiểu ADMIN đặt ở Cài đặt (ngưỡng trống thì không chặn; mã lỗi `QUOTE_MARGIN_BELOW_THRESHOLD`). Chi phí dự kiến là số nội bộ và MUST NOT vào file Excel hay email gửi khách.
- **FR-007** (Implemented): Báo giá chỉ chọn giá đầu vào Đã duyệt, còn hiệu lực, cùng dự án, cùng nhóm Cung ứng. Người duyệt MUST khác người lập. Sửa giá sau duyệt MUST đưa báo giá về Nháp.
- **FR-008** (Implemented): Phương thức Suất đầu tư MUST dùng bảng đơn giá loại Suất đầu tư đang áp dụng. Ghi đè giá MUST cần quyền và lý do tiếng Việt. Thành tiền MUST bằng định mức/m2 nhân đơn giá nhân (1 cộng % hao hụt chia 100). Nhập Excel MUST theo kiểu tất cả hoặc không. Phiên bản đã duyệt MUST NOT chồng thời gian hiệu lực.
- **FR-009** (Implemented): Phương thức BOQ MUST chép dòng từ BOQ dự án đã duyệt mới nhất. Báo giá MUST NOT cho gõ hay sửa dòng.
- **FR-010** (Implemented): File Excel báo giá MUST có bản Việt, Anh, Trung, Nhật, giữ số dưới dạng số. Email gửi khách MUST đính kèm file và dùng mẫu sửa được ở `/admin/email-templates` (hiến pháp, Emails).
- **FR-011** (Implemented): Gói thầu MUST có các trạng thái Đang chuẩn bị, Đã nộp, Trúng, Trượt, Đã huỷ, và sáu bước từ Nhận thông tin tới Kết quả đấu thầu. Bốn bước đầu MUST có duyệt chuyển bước do người khác với người gửi và người phụ trách gói thầu.
- **FR-012** (Implemented): Nộp thầu MUST thỏa sáu điều kiện ở User Story 4. Quyền nộp thầu MUST tách khỏi quyền ghi Trúng hoặc Trượt. Bản chụp nộp MUST không sửa được. Sau Trúng, Trượt hoặc Đã huỷ checklist MUST bị khóa.
- **FR-013** (Implemented): Tỷ lệ trúng thầu MUST bằng số gói trúng chia số gói nộp lần đầu trong kỳ. Lần nộp bổ sung MUST chỉ tính một lần. Gói thiếu bằng chứng nộp lần đầu MUST bị loại đến khi được xác minh.
- **FR-014** (Implemented): Khảo sát MUST thuộc một Dự án, lưu tệp ở `01_CoHoi_BaoGia/01_KhaoSat`, kiểm nội dung theo đuôi tệp, kích thước tối đa 100 MiB.
- **FR-015** (Implemented): Hợp đồng bán ra MUST có 8 loại (7 tổ hợp của Thiết kế, Xin phép, Thi công, và Tư vấn); hợp đồng mua vào có Cung ứng, Thầu phụ; và vòng đời Bản nháp, Đang xem xét, Đã duyệt, Đã ký, Đang thực hiện, Tạm dừng, Đã quyết toán, Đã thanh lý, Đã huỷ.
- **FR-016** (Implemented): Hợp đồng bán ra MUST qua xem xét: bước 1 Pháp chế rồi Kế toán (cả hai phải duyệt, Pháp chế trước), Trưởng bộ phận Kinh doanh, Ban Giám đốc. Người gửi và người phụ trách MUST NOT duyệt. Người bấm sai lượt MUST bị từ chối.
- **FR-017** (Implemented): Đánh dấu Đã ký MUST cần bản scan loại hợp đồng đã ký, thuộc đúng hợp đồng, và ngày ký. Đang thực hiện MUST cần kích hoạt pháp lý với hợp đồng có phạm vi thiết kế, xin phép hoặc thi công (xem `004-permits` FR-001).
- **FR-018** (Implemented): Quyết toán MUST chỉ từ Đang thực hiện, cần HD-04 đã tải lên, giá trị lớn hơn 0 và ngày không trước ngày ký; việc Ban giám đốc duyệt quyết toán diễn ra ngoài hệ thống. Thanh lý MUST cần HD-05, mọi đợt thanh toán Đã thanh toán, ngày không trước ngày quyết toán.
- **FR-019** (Implemented): Đợt thanh toán MUST chọn được mở khi khách nghiệm thu BB-02 theo một giai đoạn thiết kế, tối đa một đợt mỗi giai đoạn. Đợt đã xử lý hoặc đã có đề nghị thanh toán MUST NOT xóa.
- **FR-020** (Implemented): Tiến độ thực hiện hợp đồng MUST hiển thị ba phần riêng (Công việc, Nghiệm thu/QS, Thanh toán), không gộp thành một phần trăm. Phần bị giới hạn quyền MUST hiện thông báo thay vì số 0.
- **FR-021** (Implemented): Email nhắc gia hạn và kết thúc MUST chỉ cho hợp đồng đầu ra có ngày kết thúc ở Đã ký, Đang thực hiện hoặc Tạm dừng, mỗi loại một lịch chờ, yêu cầu xem trước, kiểm tra mỗi 5 phút. Email MUST NOT tự gia hạn hay chấm dứt hợp đồng.
- **FR-022** (Implemented): Hợp đồng tiếp nối MUST chỉ từ hợp đồng đầu ra có ngày ký ở Đã ký tới Đã thanh lý, lý do 1 đến 2.000 ký tự, không chép dữ liệu giao dịch của hợp đồng cũ.
- **FR-023** (Implemented): Xuất Excel Sổ hợp đồng MUST gồm mọi dòng khớp bộ lọc trên mọi trang, ngày dd/mm/yyyy, bốn cột thông tin công trình theo quyền xem Dự án.
- **FR-024** (Target): Hợp đồng mua vào MUST có bước duyệt theo hạn mức (TBP Cung ứng, rồi PM hoặc BGĐ). Hiện hợp đồng mua vào ký được từ Bản nháp.
- **FR-025** (Partial): Chuyển Lead thành Cơ hội MUST tạo một Dự án ở trạng thái Lập kế hoạch, có mã dự án. Quy tắc mã và khoảng trống so với câu trả lời 19/11 (mã cấp khi qua cổng 1) ghi ở `001-projects` FR-021.
- **FR-026** (Implemented): Đánh dấu hợp đồng bán ra Đã ký MUST cập nhật CRM trong cùng lần lưu (QT-03 bước 4, M-04): Cơ hội của hợp đồng sang Won với ngày đóng là ngày ký và báo giá thắng gắn vào Cơ hội; báo giá Đã duyệt, Đã gửi hoặc Hết hạn sang CustomerApproved kèm dòng nhật ký; Khách hàng Prospect hoặc InProgress sang Signed. Cơ hội đã Thua giữ nguyên Thua. Người phụ trách hợp đồng tạo từ Cơ hội là người phụ trách Cơ hội. Người phụ trách Cơ hội nhận thông báo chuyển giai đoạn.

### Key Entities

- **Customer, Contact**: khách hàng cá nhân hoặc doanh nghiệp, nhiều người liên hệ, lịch sử chăm sóc.
- **Lead, Opportunity**: lead theo nguồn và phân khúc, cơ hội theo giai đoạn, lý do Thua, phiếu Cổng 1.
- **Quote, QuoteVersion**: báo giá theo phương thức, phiên bản, nguồn giá đầu vào đã chụp, rà soát Tài chính.
- **Tender, TenderChecklistItem, TenderEstimate, TenderSubmissionSnapshot**: gói thầu, checklist, dự toán theo phiên bản, bản chụp nộp.
- **Survey**: khảo sát, điều kiện, tệp, người đi cùng.
- **Contract, ContractAppendix, PaymentMilestone, ContractReviewStep**: hợp đồng, phụ lục, đợt thanh toán, chuỗi xem xét.
- **Contract reminder, Contract continuation**: lịch email nhắc, hợp đồng tiếp nối.

## Success Criteria

### Measurable Outcomes

- **SC-001**: 100% hợp đồng bán ra ở trạng thái Đã ký có bản scan loại hợp đồng đã ký và có ít nhất một chuỗi xem xét đã duyệt (kiểm tra bằng test tích hợp chạy dưới vai trò thật).
- **SC-002**: 0 gói thầu chuyển Đã nộp khi thiếu một trong sáu điều kiện nộp.
- **SC-003**: 0 báo giá chuyển Đã gửi khách khi thiếu rà soát Tài chính Đã duyệt đúng phiên bản.
- **SC-004**: Mỗi bản chụp nộp thầu giữ đủ phiên bản bằng chứng, dự toán, kế hoạch, rà soát, người nộp, thời điểm.
- **SC-005**: Lưu lại báo giá, hợp đồng sau lỗi mạng không tạo bản ghi trùng.

## Assumptions

- Luồng duyệt báo giá, chuyển bước gói thầu, Ký hợp đồng cấu hình ở Cài đặt, Luồng duyệt, với mặc định ghi ở user guide.
- Ma trận phê duyệt PRD v2 mục 4 là căn cứ cho vai trò Lập, Kiểm tra, Phê duyệt. Quyết định 02/12/2026 chốt bước xem xét hợp đồng bán ra.
- Quyết toán và thanh lý ghi nhận kết quả đã duyệt ngoài hệ thống (QT-06). Hệ thống kiểm tra tài liệu và điều kiện, không thay quy trình đó.

## Liên kết

- Module liên quan: `001-projects`, `003-design`, `004-permits`, `006-procurement-boq`, `007-finance`, `008-documents-drive`.
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 8.
