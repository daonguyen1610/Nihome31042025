# Module Specification: Pháp lý và giấy phép

**Module**: 004-permits (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-11

**Nguồn**: `docs/user_guide.md` mục 2.5.2 bước 8, mục 3.3; `docs/application_developer.md` mục 12.5

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Kích hoạt pháp lý khi hợp đồng đầu ra chuyển sang Đang thực hiện, mẫu checklist pháp lý có duyệt độc lập và phiên bản, theo dõi giấy phép với cơ quan cấp, liên kết với nhóm công việc Pháp lý (`001-projects`). Menu **Pháp lý** (`/admin/permits`).

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Trình hướng dẫn kích hoạt pháp lý trên hợp đồng | Implemented | Chặn Đang thực hiện đến khi xác nhận |
| Thiết lập Pháp lý cho dự án cũ và hợp đồng đã chạy | Implemented | |
| Mẫu checklist: soạn 4 ngôn ngữ, duyệt độc lập, xuất bản, phiên bản | Implemented | |
| Theo dõi giấy phép, cảnh báo hạn, lịch sử | Implemented | Cảnh báo là thẻ rủi ro và bộ lọc (7 ngày sắp đến hạn, 30 ngày sắp hết hiệu lực, hằng số trong code); chưa gửi thông báo |
| Liên kết giấy phép với công việc nội bộ và duyệt độc lập | Implemented | |
| Mẫu checklist theo loại và quy mô công trình được NICON duyệt, tự chọn mẫu | Open decision | Chủ: bộ phận Pháp lý (FR-013). Cơ chế đã trả lời 19/11; nội dung mẫu do Pháp lý lập. Mẫu hiện có trong môi trường phát triển vẫn là Nháp |
| Mục bắt buộc của checklist là điều kiện cho mọi giai đoạn thi công | Target | Hiện chỉ gate khởi công theo `005-construction` |
| Tiến độ pháp lý nhiều cấp có liên kết SS, FF và độ trễ | Target | FR-016 |
| Ngưỡng cảnh báo hạn giấy phép là cài đặt ADMIN | Target | FR-017 |
| Ai xuất bản mẫu checklist pháp lý | Open decision | Chủ: Ban giám đốc NICON (FR-018) |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ User Story 1 đến 3 và FR-001 đến FR-006. Bảng chuyển trạng thái giấy phép lấy từ `PermitChecklistService.ValidateStatusTransition`. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Kích hoạt pháp lý khi hợp đồng bắt đầu thực hiện

```mermaid
flowchart TD
  A["Hợp đồng đầu ra Đã ký, phạm vi Thiết kế, Pháp lý hoặc Thi công"] --> B["Chuyển Đang thực hiện"]
  B --> C{"Đã kích hoạt pháp lý?"}
  C -->|"Chưa"| D["Server từ chối, mở trình hướng dẫn"]
  D --> E["Bước 1: kiểm tra hợp đồng và Dự án"]
  E --> F["Bước 2: chọn mẫu checklist đã xuất bản"]
  F --> G["Bước 3: phân công từng giấy phép"]
  G --> H["Bước 4: xem lại và xác nhận"]
  H --> I["Tạo nhóm công việc Pháp lý, hợp đồng sau dùng lại nhóm"]
  I --> B
  C -->|"Rồi"| J["Hợp đồng Đang thực hiện"]
```

Xác nhận chưa thành công thì không có giấy phép nào được tạo và hợp đồng giữ nguyên trạng thái.

### Mẫu checklist pháp lý

```mermaid
flowchart LR
  A["Pháp lý soạn mẫu, bốn ngôn ngữ"] --> B["Người khác người soạn duyệt, có số tham chiếu của CM hoặc NICON"]
  B --> C["PM hoặc Admin xuất bản"]
  C --> D["Mẫu đã xuất bản, không sửa trực tiếp"]
  D -->|"Soạn phiên bản mới"| A
  D --> E["Ngừng áp dụng: dự án đã dùng giữ nguyên"]
```

### Trạng thái giấy phép với cơ quan cấp

```mermaid
stateDiagram-v2
  [*] --> ChuaChuanBi
  ChuaChuanBi --> DangChuanBi
  DangChuanBi --> DaNop: Cần bộ hồ sơ nộp và ngày nộp
  DangChuanBi --> BiTuChoi
  DaNop --> DangThamDinh
  DaNop --> BoSung
  DaNop --> DaCap
  DaNop --> BiTuChoi
  DangThamDinh --> BoSung
  DangThamDinh --> DaCap: Cần giấy phép đã cấp và ngày cấp
  DangThamDinh --> BiTuChoi
  BoSung --> DangChuanBi
  BoSung --> DaNop
  DaCap --> HetHan
  BiTuChoi --> DangChuanBi
  HetHan --> DangChuanBi

  state "Chưa chuẩn bị" as ChuaChuanBi
  state "Đang chuẩn bị" as DangChuanBi
  state "Đã nộp" as DaNop
  state "Đang thẩm định" as DangThamDinh
  state "Bổ sung hồ sơ" as BoSung
  state "Đã cấp" as DaCap
  state "Bị từ chối" as BiTuChoi
  state "Hết hạn" as HetHan
```

Công việc Pháp lý liên kết chỉ gửi Hoàn thành được khi giấy phép đã ở Đã cấp. Người duyệt độc lập xác nhận công việc, hoặc trả lại kèm lý do.

### Cơ quan yêu cầu sửa bản vẽ
```mermaid
flowchart TD
  A["Pháp lý chuyển giấy phép sang Bổ sung hồ sơ"] --> B["Ghi nội dung cơ quan yêu cầu"]
  B --> C{"Cần sửa bản vẽ?"}
  C -- "Không" --> D["Chỉ đổi trạng thái"]
  C -- "Có" --> E{"Chọn người thiết kế trong đội dự án?"}
  E -- "Có" --> F["Việc giao thẳng cho người thiết kế"]
  E -- "Không" --> G["Việc vào hàng chờ của TBP Thiết kế"]
  G --> H["TBP Thiết kế phân người"]
  H --> F
  F --> I["Người thiết kế sửa, lập Rev với lý do cơ quan nhà nước"]
  I --> J["Người phụ trách giấy phép xác nhận việc xong"]
```
Việc xong không tự đổi trạng thái giấy phép. Pháp lý nộp lại rồi mới cập nhật.

## User Scenarios & Testing

### User Story 1 - Kích hoạt pháp lý khi hợp đồng bắt đầu thực hiện (Priority: P1)

PM hoặc Admin hoàn tất trình hướng dẫn để hợp đồng đầu ra có phạm vi Thiết kế, Pháp lý hoặc Thi công chuyển từ Đã ký sang Đang thực hiện.

**Why this priority**: pháp lý là điều kiện của thi công. Không kích hoạt thì không có giấy phép để theo dõi.

**Independent Test**: chuyển hợp đồng khi chưa kích hoạt, rồi chạy trình hướng dẫn, rồi dùng hợp đồng thứ hai của cùng dự án.

**Acceptance Scenarios**:

1. **Given** hợp đồng đầu ra có phạm vi Thiết kế, Pháp lý hoặc Thi công ở Đã ký, **When** Chuyển Đang thực hiện mà chưa kích hoạt, **Then** server từ chối.
2. **Given** chưa có mẫu checklist đã xuất bản, **When** xác nhận bước 2, **Then** không xác nhận được và trang nhắc nhờ Pháp lý hoặc CM soạn và duyệt độc lập.
3. **Given** người thực hiện hoặc người duyệt không phải thành viên đang hoạt động của dự án, **Then** server từ chối.
4. **Given** xác nhận chưa thành công, **Then** không có giấy phép nào được tạo và hợp đồng chưa đổi trạng thái.
5. **Given** lần xác nhận đầu thành công, **Then** hệ thống tạo một nhóm công việc Pháp lý cho Dự án. Hợp đồng sau của cùng dự án dùng lại nhóm, không tạo trùng giấy phép.
6. **Given** mục bắt buộc của mẫu, **Then** không bỏ chọn được.

---

### User Story 2 - Soạn và xuất bản mẫu checklist pháp lý (Priority: P1)

Pháp lý soạn mẫu (quyền `permit.templates.manage`), PM hoặc Admin xuất bản (quyền `permit.templates.publish`, cấp mặc định cho PM).

**Why this priority**: mẫu đã xuất bản là đầu vào của kích hoạt.

**Independent Test**: soạn mẫu, thử tự xuất bản, duyệt bằng người khác, soạn phiên bản mới, ngừng áp dụng.

**Acceptance Scenarios**:

1. **Given** người soạn hoặc sửa mẫu, **When** tự Duyệt và xuất bản, **Then** server từ chối, kể cả Admin.
2. **Given** thiếu số tham chiếu duyệt của CM hoặc NICON, **Then** server từ chối xuất bản.
3. **Given** mẫu đã xuất bản, **When** sửa trực tiếp, **Then** server từ chối. Phải Soạn phiên bản mới.
4. **Given** Ngừng áp dụng mới, **Then** các dự án đã dùng mẫu giữ nguyên.
5. **Given** mã, tên, phạm vi, **Then** có đủ bốn ngôn ngữ Việt, Anh, Trung, Nhật.

---

### User Story 3 - Theo dõi giấy phép với cơ quan cấp (Priority: P1)

Người thực hiện cập nhật trạng thái giấy phép với cơ quan, người duyệt xác nhận công việc nội bộ.

**Why this priority**: giấy phép hết hạn hoặc thiếu chặn khởi công và nhóm Pháp lý.

**Independent Test**: đi giấy phép qua các trạng thái với đủ và thiếu tệp, ngày.

**Acceptance Scenarios**:

1. **Given** trạng thái Đã nộp, Đang thẩm định hoặc Bổ sung hồ sơ, **When** thiếu bộ hồ sơ nộp hoặc ngày nộp, **Then** server từ chối.
2. **Given** trạng thái Đã cấp, **When** thiếu giấy phép đã cấp hoặc ngày cấp, **Then** server từ chối.
3. **Given** giấy phép chưa Đã cấp, **When** người thực hiện gửi công việc liên kết Hoàn thành, **Then** server từ chối.
4. **Given** người duyệt trả lại công việc, **Then** phải có lý do và trạng thái với cơ quan không đổi.
5. **Given** giấy phép quá hạn, sắp đến hạn hoặc sắp hết hiệu lực, **Then** thẻ rủi ro và bộ lọc làm nổi giấy phép đó.
6. **Given** chi tiết giấy phép, **Then** hiển thị tên tệp và lịch sử đã dịch, không hiển thị đường dẫn máy chủ.

### Edge Cases

- Nhóm Hoàn thành hoặc Đã hủy không nhận thay đổi thiết lập. Hợp đồng khác dùng lại được nhóm Hoàn thành đã áp mẫu, không dùng lại nhóm Đã hủy.
- Dòng giấy phép thuộc nhóm Pháp lý không tạo, tạo lại hay xóa riêng. Đổi phân công và lịch qua nhóm công việc.
- Giấy phép đã có chọn được làm tiền nhiệm khi thêm giấy phép mới. Thiết lập phải dựa trên phiên bản mới nhất của nhóm. Đổi ngày hoặc trưởng nhóm có lịch sử.
- Dự án cũ chưa có mẫu vẫn dùng được: tệp, tiến độ, lịch cũ giữ nguyên, mục thiếu được tạo hoặc liên kết. Mẫu đã áp không đổi hoặc miễn được trong bản này.
- Giấy phép có hạn phải còn hiệu lực khi dùng.
- Lỗi dữ liệu cũ: làm mới để xem bản mới nhất, dữ liệu đã nhập được giữ.

## Requirements

### Functional Requirements

- **FR-001** (Implemented): Server MUST chặn chuyển hợp đồng đầu ra có phạm vi Thiết kế, Pháp lý hoặc Thi công (7 loại trong `ContractType.RequiringLegalActivation`, gồm loại kết hợp và D&B) từ Đã ký sang Đang thực hiện cho đến khi kích hoạt pháp lý hoàn tất. Hồ sơ thiết kế MUST NOT tự tạo giấy phép.
- **FR-002** (Implemented): Kích hoạt MUST có bốn bước: kiểm tra hợp đồng và Dự án, chọn mẫu đã xuất bản (theo phạm vi và phiên bản), phân công từng giấy phép (trưởng nhóm, người thực hiện, người duyệt độc lập, ngày, tiền nhiệm), xem lại và xác nhận.
- **FR-003** (Implemented): Người thực hiện và người duyệt MUST là thành viên đang hoạt động của dự án và MAY khác phòng.
- **FR-004** (Implemented): Mẫu checklist MUST có bốn ngôn ngữ, mục bắt buộc, phiên bản, và MUST được người khác người soạn duyệt và xuất bản. Mẫu đã xuất bản MUST NOT sửa.
- **FR-005** (Partial): PM của Dự án hoặc Admin MUST chọn mẫu thủ công khi thiết lập Pháp lý (`LEGAL_ACTIVATION_FORBIDDEN` cho người khác); người phụ trách gói phải có vai trò Pháp lý (`LEGAL_LEAD_INVALID`). Hệ thống MUST NOT tự suy loại hoặc quy mô công trình. Khoảng trống: câu 8 (19/11) giao việc chọn mẫu cho Pháp lý.
- **FR-006** (Implemented): Giấy phép MUST có trạng thái với cơ quan: Chưa chuẩn bị, Đang chuẩn bị, Đã nộp, Đang thẩm định, Bổ sung hồ sơ, Đã cấp, Bị từ chối, Hết hạn, kèm điều kiện tệp và ngày như User Story 3.
- **FR-007** (Implemented): Trạng thái với cơ quan và trạng thái công việc nội bộ MUST tách nhau. Hoàn thành công việc liên kết MUST cần giấy phép Đã cấp đủ ngày và tệp.
- **FR-008** (Implemented): Giấy phép MUST ghi cơ quan cấp, người phụ trách, ngày nộp, ngày cấp, hạn, hạn mục tiêu, ghi chú và lịch sử, lọc theo dự án, loại, trạng thái, người thực hiện, người duyệt, hạn.
- **FR-009** (Implemented): Bảng giấy phép MUST hiển thị việc cần làm tiếp theo theo trạng thái (gia hạn, bổ sung hồ sơ, nộp, chờ thẩm định, còn hiệu lực đến ngày).
- **FR-010** (Implemented): Loại giấy phép MUST gồm GPXD, PCCC, cấp điện, cấp nước, vỉa hè, môi trường, an toàn, hoàn công và các loại cấu hình thêm. Danh mục loại MUST đọc từ dữ liệu chuẩn (hiến pháp, Principle III).
- **FR-011** (Target): Mục bắt buộc của checklist SHOULD là điều kiện của mọi giai đoạn thi công, không chỉ gate khởi công.
- **FR-012** (Partial): Pháp lý MUST có một danh mục giấy phép chung và mẫu checklist theo loại, quy mô công trình; khi dự án vào giai đoạn 4, Pháp lý chọn mẫu, hệ thống sinh checklist, Pháp lý thêm hoặc bớt hạng mục có ghi lý do (câu 8). Đã giao: mẫu checklist có phiên bản và phạm vi (văn bản tự do), mục bắt buộc không bỏ chọn được, thêm mục tùy chọn. Khoảng trống: chưa có danh mục chung kèm hồ sơ cần nộp và thời gian xử lý chuẩn (câu 8), Pháp lý chưa là người chọn mẫu (FR-005), chưa bớt được mục của checklist dự án kèm lý do (mẫu đã áp không đổi hoặc miễn được, xem Edge Cases), chưa có mẫu NICON đã duyệt.
- **FR-014** (Implemented): Khi chuyển giấy phép sang Bổ sung hồ sơ, Pháp lý MUST ghi nội dung cơ quan yêu cầu và chọn có cần sửa bản vẽ hay không (QT-04 bước 4). Nếu cần sửa, Pháp lý nhập hạn và chọn người thiết kế trong đội dự án; hệ thống tạo một công việc cho phòng Thiết kế gắn dự án và giấy phép, nội dung nhắc chọn lý do Rev "cơ quan nhà nước yêu cầu". Người phụ trách giấy phép là người xác nhận việc xong và nhận thông báo. Đội chưa có người thiết kế thì việc vào hàng chờ của TBP Thiết kế để phân người, như RFI. Nếu không tạo được việc thì trạng thái giấy phép MUST NOT đổi. Việc xong MUST NOT tự đổi trạng thái giấy phép.
- **FR-015** (Implemented): Trang giấy phép và bằng chứng KPI Pháp lý MUST hiện số lần bị trả: số lần chuyển sang Bổ sung hồ sơ hoặc Bị từ chối, kể cả chuyển từ Đang chuẩn bị sang Bị từ chối (`PermitChecklistService.ValidateStatusTransition`, `KpiMetrics`). Giấy phép đã bị trả MUST NOT tính là đạt lần nộp đầu. Cách tính điểm KPI không đổi.
- **FR-013** (Open decision): Nội dung danh mục giấy phép và các mẫu checklist theo quy định hiện hành. Chủ sở hữu quyết định: bộ phận Pháp lý.
- **FR-016** (Target): Tiến độ pháp lý MUST giữ cây công việc nhiều cấp, thời lượng, quan hệ FS, SS, FF kèm độ trễ và mốc, không làm phẳng thành checklist (hiến pháp, Customer evidence; GY2 câu 8 và M-06; ba lịch PDF ở cuối spec). Hiện hệ thống chỉ lưu ngày và một giấy phép tiền nhiệm cho mỗi giấy phép (`LegalActivationService`).
- **FR-017** (Target): Ngưỡng "sắp đến hạn" (hiện 7 ngày) và "sắp hết hiệu lực" (hiện 30 ngày) MUST là cài đặt ADMIN đọc từ backend (hiến pháp, Principle III), không phải hằng số trong code. Hai giá trị không có nguồn trong MoM; khi chưa có cài đặt thì giữ giá trị hiện tại và BGĐ cần xác nhận chúng.
- **FR-018** (Open decision): Ai xuất bản mẫu checklist pháp lý. Spec ghi PM hoặc Admin với quyền `permit.templates.publish` và hai bước tách nhau (duyệt rồi xuất bản). `docs/user_guide.md` ghi CM hoặc Admin "Duyệt và xuất bản" một bước. MoM 19/11 không nêu người xuất bản; BQT mục 2 nói Quản trị hệ thống không duyệt nghiệp vụ, nên Admin xuất bản là điểm cần NICON xác nhận. Hai nguồn lệch nhau: `docs/user_guide.md` mục Mẫu checklist pháp lý (CM hoặc Admin) và BQT mục 2, dòng 115 (Quản trị hệ thống không duyệt nghiệp vụ). Chủ sở hữu quyết định: Ban giám đốc NICON.

### Key Entities

- **Permit**: giấy phép với loại, cơ quan, trạng thái, ngày nộp, ngày cấp, hạn, tệp hồ sơ và giấy phép đã cấp, người thực hiện, người duyệt.
- **LegalChecklistTemplate, version**: mẫu theo phạm vi, mục bắt buộc, trạng thái Nháp, Đã xuất bản, Ngừng áp dụng, số tham chiếu duyệt.
- **Legal activation**: bản ghi kích hoạt gắn hợp đồng, mẫu, nhóm công việc Pháp lý và người xác nhận.
- **Permit task link**: công việc nội bộ gắn một giấy phép.
- **Permit design task**: công việc của phòng Thiết kế sinh ra từ một yêu cầu sửa của cơ quan; trỏ về giấy phép, có người thiết kế hoặc chờ TBP Thiết kế phân người, người duyệt là người phụ trách giấy phép.

## Success Criteria

### Measurable Outcomes

- **SC-001**: 0 hợp đồng thiết kế, thi công, D&B ở Đang thực hiện mà chưa có kích hoạt pháp lý hoàn tất.
- **SC-002**: 0 giấy phép Đã cấp thiếu tệp giấy phép hoặc ngày cấp.
- **SC-003**: 0 mẫu xuất bản bởi chính người soạn.
- **SC-004**: Giấy phép quá hạn, sắp đến hạn hoặc sắp hết hiệu lực hiện trong thẻ rủi ro và bộ lọc.

## Assumptions

- Mẫu ví dụ trong môi trường phát triển chưa phải ma trận pháp lý NICON đã duyệt. Việc áp dụng thực tế cần NICON chốt Q-09.
- Pháp lý thuộc nhóm Quản lý dự án và Kỹ thuật thi công (nhóm Construction trong seed), Cung ứng là nhóm riêng (câu 5, 19/11).

## Bằng chứng từ lịch tiến độ pháp lý của khách

Nguồn: ba lịch PDF trong `docs/Nicon/` (MMV Murata Đồng Nai 15/08/2024 đến 28/03/2025, 192 ngày; Tokuyama Phú Mỹ 3 từ 01/11/2023, 731 ngày; BMA Hựu Thạnh từ 15/09/2025, 103 ngày). Đây là bằng chứng để Pháp lý lập mẫu, không phải mẫu đã duyệt.

- Các lịch đều là cây công việc nhiều cấp (mã 1, 1.1, 1.1.1), có thời lượng theo ngày, ngày bắt đầu và kết thúc, quan hệ công việc trước (FS, SS, FF kèm lag, ví dụ `2SS`, `2FF`), song ngữ Anh và Việt, trong khu công nghiệp.
- Chuỗi thủ tục lặp lại: điều chỉnh hoặc cấp giấy chứng nhận đăng ký đầu tư (IRC), đăng ký doanh nghiệp và quyền dùng đất, phê duyệt quy hoạch 1/500 rút gọn (khảo sát địa hình và địa chất, lập bản vẽ, nộp, họp hội đồng thẩm định, điều chỉnh, nộp lại), giấy phép môi trường (ĐTM), thẩm duyệt PCCC, giấy phép xây dựng do Ban quản lý khu công nghiệp cấp. Mỗi bước có mốc "không muộn hơn ngày" cho hồ sơ thiết kế từ phòng Thiết kế.
- Hệ quả cho spec: checklist pháp lý của khách là lịch có thời lượng và phụ thuộc, không chỉ danh sách giấy tờ. Hiến pháp (Customer evidence) yêu cầu giữ WBS phân cấp, thời lượng, quan hệ và mốc, không làm phẳng thành checklist. Mẫu checklist không mang thời lượng hay quan hệ; bước thiết lập Pháp lý gán ngày và một giấy phép tiền nhiệm cho từng giấy phép và chặn vòng lặp (`LegalActivationService`).
- **Target**: Thông báo khi hồ sơ được phê duyệt (`docs/Nicon_BreakTask_v1.xlsx`, sheet `Nicon`, dòng 126).

## Liên kết

- Module liên quan: `001-projects` (nhóm công việc), `002-crm-sales` (hợp đồng), `003-design`, `005-construction` (gate khởi công).
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 12.5.
