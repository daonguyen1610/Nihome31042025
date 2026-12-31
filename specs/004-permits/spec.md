# Module Specification: Pháp lý và giấy phép

**Module**: 004-permits (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-24

**Nguồn**: `docs/user_guide.md` mục 2.5.2 bước 8, mục 3.3; `docs/application_developer.md` mục 12.5

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Hồ sơ pháp lý gắn vào hợp đồng đầu ra đã ký (không bắt buộc), mẫu checklist pháp lý có duyệt độc lập và phiên bản, theo dõi giấy phép với cơ quan cấp, liên kết với nhóm công việc Pháp lý (`001-projects`). Menu **Pháp lý** (`/admin/permits`).

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Gắn hồ sơ pháp lý trên hợp đồng | Implemented | Không bắt buộc, không chặn trạng thái hợp đồng (phản hồi NICON 13/12/2026) |
| Thiết lập Pháp lý cho dự án cũ và hợp đồng đã chạy | Implemented | |
| Mẫu checklist: soạn tiếng Việt, dịch ở Dịch nội dung, duyệt độc lập, xuất bản, phiên bản | Implemented | |
| Theo dõi giấy phép, cảnh báo hạn, lịch sử | Implemented | Cảnh báo là thẻ rủi ro và bộ lọc (7 ngày sắp đến hạn, 30 ngày sắp hết hiệu lực, hằng số trong code); chưa gửi thông báo |
| Liên kết giấy phép với công việc nội bộ và duyệt độc lập | Implemented | |
| Gợi ý mẫu theo loại và quy mô công trình | Implemented | FR-012, FR-016 và FR-017 |
| Danh mục hồ sơ cần nộp, lý do thêm hoặc bỏ giấy phép | Implemented | FR-021 đến FR-023 |
| Nội dung danh mục và mẫu | Open decision | Pháp lý lập và duyệt nội dung theo FR-013 |
| Mục bắt buộc của checklist là điều kiện khởi công | Implemented | Mục tùy chọn không chặn; luồng gate ở `005-construction` |
| Miễn áp dụng giấy phép khi khởi công, người thứ hai duyệt | Implemented | FR-018 đến FR-020 |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ User Story 1 đến 4, FR-001 đến FR-006, FR-018 và FR-019. Bảng chuyển trạng thái giấy phép lấy từ `PermitChecklistService.ValidateStatusTransition`. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Gắn hồ sơ pháp lý vào hợp đồng

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Hợp đồng đầu ra Đã ký,<br/>Đang thực hiện hoặc Tạm<br/>dừng"] --> B["Bấm Gắn hồ sơ pháp lý"]
  B --> C["Bước 1: chọn loại, quy<br/>mô, mẫu gợi ý và giấy<br/>phép"]
  C --> D["Bước 2: phân công từng<br/>giấy phép"]
  D --> E["Bước 3: xem lại, ghi lý<br/>do nếu thêm hoặc bớt, xác<br/>nhận"]
  E --> F["Tạo nhóm công việc Pháp<br/>lý, hợp đồng sau dùng lại<br/>nhóm"]
  F --> G["Hợp đồng giữ nguyên trạng<br/>thái"]
```

Chỉ áp dụng cho hợp đồng phạm vi Thiết kế, Pháp lý hoặc Thi công. Xác nhận chưa thành công thì không có giấy phép nào được tạo.

### Mẫu checklist pháp lý

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Pháp lý soạn mẫu bằng<br/>tiếng Việt"] --> B["Người duyệt độc lập<br/>duyệt và xuất bản"]
  B --> D["Mẫu đã xuất bản, không sửa<br/>trực tiếp"]
  D -->|"Soạn phiên bản mới"| A
  D --> E["Ngừng áp dụng: dự án đã<br/>dùng giữ nguyên"]
```

### Bỏ giấy phép khỏi danh mục

Lấy từ FR-023.

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Giấy phép trong nhóm Pháp<br/>lý chưa đóng"] --> B{"Đang chặn khởi công?"}
  B -- "Có" --> C["Chỉ xin miễn áp dụng"]
  B -- "Không" --> D{"Chưa chuẩn bị, công việc<br/>chưa bắt đầu, giấy phép và<br/>công việc đều chưa có tệp?"}
  D -- "Không" --> E["Giữ nguyên"]
  D -- "Có" --> F["Ghi lý do, lưu lịch sử,<br/>bỏ giấy phép, hủy công<br/>việc"]
```

### Trạng thái giấy phép với cơ quan cấp

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> ChuaChuanBi
  ChuaChuanBi --> DangChuanBi
  DangChuanBi --> DaNop: Cần bộ hồ sơ nộp và<br/>ngày nộp
  DaNop --> DangThamDinh
  DaNop --> BoSung
  DaNop --> DaCap
  DaNop --> BiTuChoi
  DangThamDinh --> BoSung
  DangThamDinh --> DaCap: Cần giấy phép đã cấp<br/>và ngày cấp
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
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Pháp lý chuyển giấy phép<br/>sang Bổ sung hồ sơ"] --> B["Ghi nội dung cơ quan yêu<br/>cầu"]
  B --> C{"Cần sửa bản vẽ?"}
  C -- "Không" --> D["Chỉ đổi trạng thái"]
  C -- "Có" --> E{"Chọn người thiết kế trong<br/>đội dự án?"}
  E -- "Có" --> F["Việc giao thẳng cho người<br/>thiết kế"]
  E -- "Không" --> G["Việc vào hàng chờ của TBP<br/>Thiết kế"]
  G --> H["TBP Thiết kế phân người"]
  H --> F
  F --> I["Người thiết kế sửa, lập<br/>Rev với lý do cơ quan nhà<br/>nước"]
  I --> J["Người phụ trách giấy phép<br/>xác nhận việc xong"]
```
Việc xong không tự đổi trạng thái giấy phép. Pháp lý nộp lại rồi mới cập nhật.

### Miễn áp dụng giấy phép khi khởi công

Sơ đồ lấy từ FR-018 và FR-019.

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> ChoDuyet: Pháp lý gửi yêu cầu<br/>kèm lý do
  ChoDuyet --> DuocMien: Người khác người gửi và<br/>người phụ trách duyệt
  ChoDuyet --> TuChoi: Từ chối kèm lý do
  ChoDuyet --> DaThuHoi: Rút yêu cầu
  DuocMien --> DaThuHoi: Thu hồi kèm lý do
  ChoDuyet --> HetCanMien: Giấy phép đổi trạng<br/>thái hoặc ngày hết hạn
  DuocMien --> HetCanMien: Giấy phép đổi trạng<br/>thái hoặc ngày hết hạn

  state "Chờ duyệt miễn" as ChoDuyet
  state "Được miễn" as DuocMien
  state "Từ chối" as TuChoi
  state "Đã rút hoặc thu hồi" as DaThuHoi
  state "Hết hiệu lực" as HetCanMien
```

Chỉ trạng thái Được miễn làm giấy phép thôi chặn khởi công. Sau Từ chối, Đã rút hoặc thu hồi và Hết hiệu lực, Pháp lý gửi yêu cầu mới được. Giấy phép chuyển sang Hết hạn không đóng yêu cầu. Sau khi dự án đã khởi công, không gửi, duyệt, rút hay thu hồi được nữa.

## User Scenarios & Testing

### User Story 1 - Gắn hồ sơ pháp lý khi đã có giấy tờ (Priority: P1)

Người có quyền quản lý giấy phép (`permit.checklists.manage`) gắn hồ sơ pháp lý vào hợp đồng đầu ra đã ký, vào lúc bất kỳ trước khi quyết toán.

**Why this priority**: không có hồ sơ thì không có giấy phép để theo dõi, nhưng giấy tờ thường có sau khi hợp đồng đã chạy.

**Independent Test**: chuyển hợp đồng sang Đang thực hiện khi chưa có hồ sơ, rồi gắn hồ sơ, rồi dùng hợp đồng thứ hai của cùng dự án.

**Acceptance Scenarios**:

1. **Given** hợp đồng đầu ra Đã ký chưa có hồ sơ pháp lý, **When** Chuyển Đang thực hiện, **Then** chuyển được.
2. **Given** hợp đồng Đã ký, Đang thực hiện hoặc Tạm dừng thuộc phạm vi Thiết kế, Pháp lý hoặc Thi công, **When** gắn hồ sơ, **Then** trạng thái hợp đồng không đổi.
3. **Given** người gọi không có quyền `permit.checklists.manage`, **Then** server từ chối (`LEGAL_ACTIVATION_FORBIDDEN`).
4. **Given** chưa có mẫu checklist đã xuất bản, **When** xác nhận bước 1, **Then** không xác nhận được và trang nhắc soạn và duyệt độc lập một mẫu.
5. **Given** người thực hiện hoặc người duyệt không phải thành viên đang hoạt động của dự án, **Then** server từ chối.
6. **Given** lần gắn đầu thành công, **Then** hệ thống tạo một nhóm công việc Pháp lý cho Dự án. Hợp đồng sau của cùng dự án dùng lại nhóm, không tạo trùng giấy phép.
7. **Given** mục bắt buộc của mẫu, **Then** không bỏ chọn được.
8. **Given** loại và quy mô đã chọn khớp đúng một mẫu mạnh nhất, **Then** mẫu đó được chọn sẵn và ghi Gợi ý (FR-016).
9. **Given** bỏ một mục tùy chọn của mẫu hoặc thêm mục ngoài mẫu, **When** xác nhận thiếu lý do, **Then** server từ chối (`LEGAL_CHANGE_REASON_REQUIRED`).
10. **Given** giấy phép đang chặn khởi công, **When** bỏ khỏi danh mục, kể cả gọi thẳng API, **Then** server từ chối (`LEGAL_PERMIT_REMOVE_BLOCKS_START`); giấy phép tùy chọn chưa chuẩn bị thì bỏ được kèm lý do.

---

### User Story 2 - Soạn và xuất bản mẫu checklist pháp lý (Priority: P1)

Pháp lý soạn mẫu (quyền `permit.templates.manage`), PM hoặc Admin xuất bản (quyền `permit.templates.publish`, cấp mặc định cho PM).

**Why this priority**: mẫu đã xuất bản là đầu vào của kích hoạt.

**Independent Test**: soạn mẫu, thử tự xuất bản, duyệt bằng người khác, soạn phiên bản mới, ngừng áp dụng.

**Acceptance Scenarios**:

1. **Given** người soạn hoặc sửa mẫu, **When** tự Duyệt và xuất bản, **Then** server từ chối, kể cả Admin.
2. **Given** mẫu nháp hợp lệ, **When** người duyệt độc lập chọn Duyệt và xuất bản, **Then** hệ thống ghi người duyệt và thời điểm.
3. **Given** mẫu đã xuất bản, **When** sửa trực tiếp, **Then** server từ chối. Phải Soạn phiên bản mới.
4. **Given** Ngừng áp dụng mới, **Then** các dự án đã dùng mẫu giữ nguyên.
5. **Given** mã, tên, phạm vi bằng tiếng Việt, **Then** server lưu được mẫu; bản Anh, Trung, Nhật nhập ở Dịch nội dung, chưa dịch thì hiển thị tiếng Việt.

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
7. **Given** mọi giấy phép bắt buộc đã cấp và còn hạn, một giấy phép tùy chọn chưa cấp, **When** khởi công, **Then** được (FR-011).
8. **Given** một giấy phép bắt buộc chưa cấp hoặc hết hạn từ hôm qua, **When** đánh giá hay bấm khởi công, **Then** bị chặn và giấy phép đó được nêu tên; hết hạn đúng hôm nay thì được.
9. **Given** dự án chưa có giấy phép nào, hoặc không có mục bắt buộc mà còn một giấy phép chưa cấp, **Then** bị chặn.
10. **Given** đã đạt điều kiện, sau đó một giấy phép bắt buộc hết hạn, **When** bấm khởi công, **Then** server từ chối và màn hình hiện lại điều kiện còn thiếu.

---

### User Story 4 - Miễn áp dụng một giấy phép khi khởi công (Priority: P2)

Pháp lý (`permit.checklists.manage`) nêu lý do một giấy phép đang chặn khởi công không áp dụng cho dự án hoặc được miễn theo quy định. Một người có quyền `permit.exemptions.approve` (mặc định Ban Giám đốc), khác người gửi và người phụ trách giấy phép, quyết định. Gửi, duyệt, rút và thu hồi nằm ở chi tiết giấy phép (**Pháp lý**, `/admin/permits`); người duyệt thấy yêu cầu đang chờ ở **Việc của tôi → Chờ tôi duyệt**.

**Why this priority**: công trình được miễn giấy phép xây dựng theo luật vẫn phải khởi công được mà không tạo giấy phép giả.

**Independent Test**: gửi yêu cầu, thử tự duyệt, duyệt bằng người khác, khởi công, thu hồi.

**Acceptance Scenarios**:

1. **Given** một giấy phép đang chặn khởi công, **When** Pháp lý gửi yêu cầu kèm lý do, **Then** giấy phép vẫn chặn và màn hình khởi công ghi đang chờ duyệt miễn.
2. **Given** yêu cầu đang chờ, **When** người gửi hoặc người phụ trách giấy phép tự duyệt, kể cả gọi thẳng API, **Then** server từ chối (`PERMIT_EXEMPTION_SELF_APPROVAL`).
3. **Given** người có quyền duyệt khác đã duyệt, **When** đánh giá và bấm khởi công, **Then** giấy phép đó không chặn; bản chụp bằng chứng ghi lý do, người gửi, người duyệt và thời điểm.
4. **Given** đã được miễn và chưa khởi công, **When** thu hồi kèm lý do, **Then** giấy phép chặn lại.
5. **Given** dự án đã khởi công, **When** gửi, duyệt, rút hay thu hồi, **Then** server từ chối (`PERMIT_EXEMPTION_STARTED`).
6. **Given** dự án không có mục bắt buộc và mọi giấy phép chưa cấp đã được miễn, **When** khởi công, **Then** được. Dự án chưa có giấy phép nào vẫn bị chặn.
7. **Given** giấy phép tùy chọn ở dự án có mục bắt buộc, hoặc giấy phép đã cấp còn hạn, **When** gửi yêu cầu miễn, **Then** server từ chối.
8. **Given** yêu cầu đang chờ, **When** người duyệt từ chối mà không ghi lý do, **Then** server từ chối; có lý do thì giấy phép vẫn chặn và Pháp lý gửi yêu cầu mới được.
9. **Given** yêu cầu đang chờ, **When** người có quyền quản lý rút, **Then** yêu cầu đóng và giấy phép vẫn chặn.
10. **Given** đã có yêu cầu đang mở, **When** gửi thêm, hoặc lý do trống hay quá 1.000 ký tự, **Then** server từ chối.
11. **Given** giấy phép đã được miễn, **When** giấy phép được cấp rồi hết hạn trước khởi công, **Then** giấy phép chặn lại.
12. **Given** không ai đủ điều kiện duyệt, **When** gửi yêu cầu, **Then** server từ chối (`APPROVAL_NO_DECIDER`).

### Edge Cases

- Nhóm Hoàn thành hoặc Đã hủy không nhận thay đổi thiết lập. Hợp đồng khác dùng lại được nhóm Hoàn thành đã áp mẫu, không dùng lại nhóm Đã hủy.
- Dòng giấy phép thuộc nhóm Pháp lý không tạo, tạo lại hay xóa riêng; chỉ bỏ được theo FR-023. Đổi phân công và lịch qua nhóm công việc.
- Giấy phép đã có chọn được làm tiền nhiệm khi thêm giấy phép mới. Thiết lập phải dựa trên phiên bản mới nhất của nhóm. Đổi ngày hoặc trưởng nhóm có lịch sử.
- Dự án cũ chưa có mẫu vẫn dùng được: tệp, tiến độ, lịch cũ giữ nguyên, mục thiếu được tạo hoặc liên kết. Mẫu đã áp không đổi trong bản này; một giấy phép được miễn khi khởi công theo FR-018.
- Giấy phép có hạn phải còn hiệu lực khi dùng.
- Lỗi dữ liệu cũ: làm mới để xem bản mới nhất, dữ liệu đã nhập được giữ.

## Requirements

### Functional Requirements

- **FR-001** (Implemented): Hồ sơ pháp lý MUST NOT là điều kiện của bất kỳ trạng thái hợp đồng nào. Hợp đồng đầu ra phạm vi Thiết kế, Pháp lý hoặc Thi công (7 loại trong `ContractType.RequiringLegalActivation`, gồm loại kết hợp và D&B) MAY được gắn hồ sơ khi Đã ký, Đang thực hiện hoặc Tạm dừng. Hồ sơ thiết kế MUST NOT tự tạo giấy phép.
- **FR-002** (Implemented): Gắn hồ sơ MUST có ba bước: chọn mẫu đã xuất bản và giấy phép, phân công từng giấy phép (trưởng nhóm, người thực hiện, người duyệt độc lập, ngày, tiền nhiệm), xem lại và xác nhận. Bước đầu gợi ý mẫu theo FR-016 và FR-017.
- **FR-003** (Implemented): Người thực hiện và người duyệt MUST là thành viên đang hoạt động của dự án và MAY khác phòng.
- **FR-004** (Implemented): Mẫu checklist MUST được soạn bằng tiếng Việt, có mục bắt buộc, phiên bản, và MUST được người khác người soạn duyệt và xuất bản. Tên và phạm vi MUST dịch được sang Anh, Trung, Nhật ở Dịch nội dung. Mẫu đã xuất bản MUST NOT sửa nội dung tiếng Việt và danh sách giấy phép; bản dịch vẫn sửa được. Phiên bản mới MUST giữ bản dịch đã lưu. Nhân viên Pháp lý MUST có quyền dịch nội dung. Chỉ phiên bản đã xuất bản có số lớn nhất của một mã được áp dụng cho gói Pháp lý mới (issue #756, quyết định ủy quyền 23/12/2026). Ngừng áp dụng phiên bản đó MUST NOT làm phiên bản trước có hiệu lực lại. Nếu một loại giấy phép bắt buộc bị tắt trong Danh mục, hệ thống ngừng gợi ý và chặn áp mẫu đó lần đầu. Gói đã áp dụng giữ nguyên bản chụp mẫu.
- **FR-005** (Implemented): Thiết lập Pháp lý MUST cần quyền `permit.checklists.manage` (`LEGAL_ACTIVATION_FORBIDDEN`); người phụ trách gói MUST là thành viên dự án có quyền đó (`LEGAL_LEAD_INVALID`). Gắn hồ sơ từ hợp đồng MUST cần xem được hợp đồng đó. Xem trước và thiết lập từ màn hình Pháp lý MUST cần xem được dự án. Kết quả thiết lập theo dự án chỉ có dữ liệu checklist và nhóm công việc. Hệ thống MUST NOT tự suy loại hoặc quy mô công trình.
- **FR-006** (Implemented): Giấy phép MUST có trạng thái với cơ quan: Chưa chuẩn bị, Đang chuẩn bị, Đã nộp, Đang thẩm định, Bổ sung hồ sơ, Đã cấp, Bị từ chối, Hết hạn, kèm điều kiện tệp và ngày như User Story 3.
- **FR-007** (Implemented): Trạng thái với cơ quan và trạng thái công việc nội bộ MUST tách nhau. Hoàn thành công việc liên kết MUST cần giấy phép Đã cấp đủ ngày và tệp. Quyền cập nhật tiến độ và hủy công việc Pháp lý áp dụng cho người thực hiện, PM của dự án và người có quyền quản lý mọi nhóm công việc. **Delegated decision (NICON authorised)**, #746: thành viên phòng không được giao việc không có quyền này, vì quyền theo phòng cho phép sửa việc Pháp lý của mọi dự án.
- **FR-008** (Implemented): Giấy phép MUST ghi cơ quan cấp, người phụ trách, ngày nộp, ngày cấp, hạn, hạn mục tiêu, ghi chú và lịch sử, lọc theo dự án, loại, trạng thái, người thực hiện, người duyệt, hạn.
- **FR-009** (Implemented): Bảng giấy phép MUST hiển thị việc cần làm tiếp theo theo trạng thái (gia hạn, bổ sung hồ sơ, nộp, chờ thẩm định, còn hiệu lực đến ngày).
- **FR-010** (Implemented): Loại giấy phép MUST gồm GPXD, PCCC, cấp điện, cấp nước, vỉa hè, môi trường, an toàn, hoàn công và các loại cấu hình thêm. Danh mục loại MUST đọc từ dữ liệu chuẩn (hiến pháp, Principle III).
- **FR-011** (Implemented): Giấy phép chỉ là điều kiện của mốc khởi công (họp 12/12/2026), không chặn hợp đồng hay mốc thi công khác. Khi dự án có giấy phép được đánh dấu bắt buộc từ mẫu checklist, mọi mục bắt buộc MUST ở Đã cấp và còn hạn tính đến hết ngày hết hạn; mục tùy chọn MUST NOT chặn. Dự án không có mục bắt buộc nào MUST có ít nhất một giấy phép và mọi giấy phép đều Đã cấp, còn hạn. Khi áp mẫu lần đầu, hệ thống giữ các giấy phép đã thuộc diện chặn khởi công. Khi bị chặn, hệ thống MUST nêu từng giấy phép cần xử lý và lý do: chưa cấp, đã hết hạn, hoặc chưa có giấy phép nào, và ghi thêm khi giấy phép đang chờ duyệt miễn. Server MUST kiểm tra lại khi bấm khởi công, kể cả khi gọi thẳng API. Một giấy phép được miễn đã duyệt (FR-018) được tính là đạt. **Delegated decision (NICON authorised)**, #747: ma trận mốc chỉ gồm khởi công (`docs/Nicon/MoMs/2026-12-11/Tom_tat_hop_Nicon_12-12-2026.md` dòng 23); dự án không có mục bắt buộc giữ quy tắc mọi giấy phép, vì đó là dấu hiệu duy nhất cho thấy Pháp lý đã rà soát, và dự án được miễn theo luật vẫn đi qua bằng FR-018.
- **FR-012** (Implemented, #746): Pháp lý MUST có một danh mục giấy phép chung (hồ sơ cần nộp và thời gian xử lý chuẩn, FR-021) và mẫu checklist theo loại, quy mô công trình. Khi thiết lập hồ sơ, Pháp lý chọn mẫu, hệ thống sinh checklist, Pháp lý thêm hoặc bớt hạng mục có ghi lý do (FR-022, FR-023). Nguồn: `docs/Nicon/MoMs/2026-11-19/Gop_y_lap_trinh_v2_NICON_Management_System.md` dòng 219 đến 227. Hệ thống seed bốn bản nháp, mỗi bản một loại công trình ở dòng 223 (nhà xưởng trong khu công nghiệp, ngoài khu công nghiệp, nhà ở, công trình công cộng), áp cho mọi quy mô, mọi loại giấy phép đang dùng đều tùy chọn. Pháp lý chọn ít nhất một mục bắt buộc trước khi người khác xuất bản. Xuất bản trong ứng dụng là phê duyệt (**Delegated decision (NICON authorised)**, #746).
- **FR-014** (Implemented): Khi chuyển giấy phép sang Bổ sung hồ sơ, Pháp lý MUST ghi nội dung cơ quan yêu cầu và chọn có cần sửa bản vẽ hay không (QT-04 bước 4). Nếu cần sửa, Pháp lý nhập hạn và chọn người thiết kế trong đội dự án; hệ thống tạo một công việc cho phòng Thiết kế gắn dự án và giấy phép, nội dung nhắc chọn lý do Rev "cơ quan nhà nước yêu cầu". Người phụ trách giấy phép là người xác nhận việc xong và nhận thông báo. Đội chưa có người thiết kế thì việc vào hàng chờ của TBP Thiết kế để phân người, như RFI. Nếu không tạo được việc thì trạng thái giấy phép MUST NOT đổi. Việc xong MUST NOT tự đổi trạng thái giấy phép.
- **FR-015** (Implemented): Trang giấy phép và bằng chứng KPI Pháp lý MUST hiện số lần bị trả: số lần chuyển sang Bổ sung hồ sơ hoặc Bị từ chối. Giấy phép đã bị trả MUST NOT tính là đạt lần nộp đầu. Cách tính điểm KPI không đổi. Bị từ chối là trả lời của cơ quan: chỉ chuyển được từ Đã nộp hoặc Đang thẩm định, và cần ngày nộp cùng hồ sơ đã nộp. Hồ sơ chưa nộp không bao giờ tính là bị trả; giấy phép không còn cần thì dùng luồng gỡ hoặc miễn. Lịch sử ghi trước đó vẫn được đếm (Quyết định ủy quyền 30/12/2026, [#944](https://github.com/daonguyen1610/Nihome31042025/issues/944); Góp ý lập trình v2 dòng 73 và 126 yêu cầu đếm số lần bị trả; [Procore, phản hồi hồ sơ trình](https://support.procore.com/faq/what-are-the-default-submittal-responses-in-procore) là trả lời cho hồ sơ đã gửi).
- **FR-013** (Open decision): Nội dung danh mục giấy phép và các mẫu checklist theo quy định hiện hành. Chủ sở hữu quyết định: bộ phận Pháp lý.
- **FR-016** (Implemented, #746): Loại công trình (`legal_project_type`) và quy mô (`legal_scale_band`) MUST là danh mục ADMIN quản lý; hệ thống không gắn cứng ngưỡng quy mô. Người thiết lập tự chọn loại và quy mô (FR-005). Mẫu có quy mô MUST có loại; khi lưu và xuất bản, mã MUST còn hoạt động. Mẫu để trống một trường thì khớp mọi giá trị của trường đó. Trong các mẫu còn hiệu lực và khớp, mẫu có cả loại và quy mô đứng trước mẫu chỉ có loại, rồi đến mẫu chung; cùng mức thì số ưu tiên cao hơn (0 đến 999, mặc định 0) đứng trước. Chọn sẵn nếu chỉ có một kết quả và dự án chưa có nhóm Pháp lý; nếu hòa thì đánh dấu các mẫu đứng đầu để người dùng chọn. Người dùng vẫn chọn được mẫu khác còn hiệu lực. **Delegated decision (NICON authorised)**, #746.
- **FR-017** (Implemented, issue #746): Khi Dự án đã có nhóm Pháp lý, hộp thoại gắn hồ sơ MUST NOT tự chọn mẫu chưa áp (thay cho việc chọn sẵn ở FR-002) và MUST NOT tự đánh dấu mục tùy chọn mà checklist chưa có. Người dùng tự chọn, để checklist đang xử lý không đổi ngoài ý muốn. Server đã giữ bản chụp mẫu đã áp (FR-004).

- **FR-018** (Implemented, issue #747): Người có quyền `permit.checklists.manage` và xem được dự án MAY yêu cầu miễn áp dụng một giấy phép đang thuộc diện chặn khởi công (mục bắt buộc, hoặc mọi mục khi dự án không có mục bắt buộc) và không ở trạng thái Đã cấp còn hạn (giấy phép đã hết hạn vẫn yêu cầu được). Lý do MUST có, tối đa 1.000 ký tự, nêu căn cứ không áp dụng hoặc được miễn. Yêu cầu đang mở là Chờ duyệt hoặc Được miễn; mỗi giấy phép chỉ có một. Sau khi bị từ chối, rút, thu hồi hoặc hết hiệu lực thì gửi yêu cầu mới được. Người có quyền `permit.exemptions.approve`, `permit.checklists.view` và xem được dự án duyệt hoặc từ chối (từ chối phải có lý do); khi không ai đủ điều kiện, server MUST từ chối yêu cầu (`APPROVAL_NO_DECIDER`). Người đó MUST khác người gửi và khác người phụ trách giấy phép (người thực hiện công việc Pháp lý liên kết, hoặc người phụ trách ghi trên giấy phép khi không có công việc). Giấy phép vẫn chặn cho tới khi được duyệt. Server MUST NOT gắn cứng loại giấy phép nào được hay không được miễn. Mọi lý do và ghi chú tối đa 1.000 ký tự. Loại hồ sơ này không nằm trong phạm vi ủy quyền duyệt: mọi người đủ điều kiện đều duyệt được, và người được ủy quyền vốn phải giữ cùng quyền duyệt (`010-platform`). **Delegated decision (NICON authorised)**: `docs/Nicon/MoMs/2026-11-19/PRD_v2_NICON_Management_System.md` dòng 40 ghi "Có GPXD (nếu cần)". Người duyệt cổng 4 ở cùng dòng là Chủ nhiệm TK rồi PM; miễn giấy phép là quyết định khác (bỏ một điều kiện pháp lý), nên giao Ban Giám đốc. Căn cứ bổ sung, đọc qua trang thứ cấp và chưa đối chiếu văn bản gốc: Luật Xây dựng 135/2025/QH15 Điều 48 khoản 1 đặt giấy phép xây dựng là điều kiện khởi công và Điều 43 khoản 2 liệt kê công trình được miễn ([tóm tắt Điều 43](https://thuviennhadat.vn/phap-ly-nha-dat/giay-phep-xay-dung-bao-gom-cac-loai-nao-tu-ngay-01-07-2026-728815.html), [tóm tắt Điều 48](https://thuviennhadat.vn/phap-luat/dieu-kien-khoi-cong-xay-dung-cong-trinh-tu-01-7-2026-theo-luat-xay-dung-2025-729575.html), đọc qua trang thứ cấp), nên miễn ở đây là "không áp dụng hoặc được miễn theo quy định", không phải bỏ qua yêu cầu. `docs/Nicon/MoMs/2026-11-19/Gop_y_lap_trinh_v2_NICON_Management_System.md` dòng 225 cho Pháp lý bớt hạng mục có ghi lý do. Loại giấy phép là danh mục ADMIN cấu hình. Tài khoản SUPER_ADMIN và ADMIN luôn có mọi quyền nên cũng duyệt được và nhận email. Trong các vai trò nghiệp vụ, quyền duyệt mặc định chỉ cấp cho Ban Giám đốc, vì PM và Pháp lý là bên muốn khởi công. Duyệt bằng một quyền riêng, không dùng luồng duyệt cấu hình: một quyết định đơn lẻ, giống duyệt mẫu checklist (hiến pháp VIII, X).
- **FR-019** (Implemented, issue #747): Người có `permit.checklists.manage` MAY rút yêu cầu đang chờ; người có `permit.checklists.manage` hoặc `permit.exemptions.approve` MAY thu hồi miễn đã duyệt. Thu hồi MUST ghi lý do; rút không bắt buộc. Sau khi dự án khởi công, server MUST từ chối gửi, duyệt, rút và thu hồi; bản ghi điều kiện lưu lúc bấm khởi công ([005](../005-construction/spec.md) FR-003) là căn cứ về sau. Khi giấy phép đổi ngày hết hạn, hoặc đổi sang trạng thái khác Hết hạn (được cấp, bị từ chối, nộp lại), yêu cầu đang mở hết hiệu lực, để một miễn cũ không che lần hết hạn sau. Bản chụp bằng chứng khởi công MUST ghi từng miễn: lý do, người gửi, người duyệt, thời điểm. Không có tệp đính kèm hay ngày hết hạn riêng cho miễn. **Delegated decision (NICON authorised)**: nguồn NICON không nói về thu hồi; chọn cách không làm gate lỏng hơn (hiến pháp II, IV).
- **FR-020** (Implemented, issue #747): Mỗi bước duyệt miễn MUST gửi email qua hàng đợi chung, mẫu sửa được ở `/admin/email-templates`: yêu cầu tới mọi người đủ điều kiện duyệt; kết quả duyệt, từ chối, và việc rút hoặc thu hồi tới người gửi (`docs/Nicon/MoMs/2026-12-11/Tom_tat_hop_Nicon_12-12-2026.md` dòng 15; `002-crm-sales` FR-036). Yêu cầu đang chờ hiện ở **Chờ tôi duyệt** của những người đó. Khi yêu cầu hết hiệu lực vì giấy phép đổi, hệ thống không gửi email, vì chính Pháp lý vừa đổi giấy phép.

- **FR-021** (Implemented, #746): Người có `permit.templates.view` xem danh mục giấy phép. Người có `permit.templates.manage` sửa hồ sơ cần nộp (tối đa 2.000 ký tự) và số ngày xử lý (1 đến 3.650); cả hai để trống cho tới khi Pháp lý điền (Gop_y dòng 221). Máy chủ trả lỗi xung đột nếu danh mục đã đổi từ lúc mở biểu mẫu. Hồ sơ cần nộp dịch được ở Dịch nội dung; sửa tiếng Việt không ghi đè bản dịch; xóa loại giấy phép thì xóa bản dịch.
- **FR-022** (Implemented, #746): Khi áp mẫu, mục thêm ngoài mẫu và mục bỏ khỏi mẫu MUST có lý do; không tính giấy phép dự án đã có và loại đã ngừng dùng. Khi bổ sung vào nhóm có sẵn mà không áp mẫu mới, mọi giấy phép mới MUST có lý do. Lý do dài 1 đến 1.000 ký tự. Lịch sử nhóm và nhật ký kiểm tra ghi các mã thay đổi và lý do (Gop_y dòng 225).
- **FR-023** (Implemented, #746): Người có `permit.checklists.manage` và xem được dự án MAY bỏ một giấy phép chưa chuẩn bị khỏi nhóm Pháp lý chưa đóng, kèm lý do 1 đến 1.000 ký tự. Giấy phép đang chặn khởi công (FR-011) MUST NOT bỏ được, chỉ xin miễn theo FR-018, để việc bỏ không vượt qua người duyệt thứ hai. Không bỏ mục có tệp trên giấy phép hoặc công việc liên kết, từng xin miễn, hoặc có công việc đã bắt đầu. Lịch sử nhóm lưu giấy phép, lịch sử của nó, liên kết tiền nhiệm và lý do. Hệ thống xóa giấy phép và các liên kết, hủy công việc và giữ bình luận; công việc đó không mở lại được và không chặn đóng nhóm. Thêm lại qua thiết lập cần lý do. **Delegated decision (NICON authorised)**, #746.

### Key Entities

- **Permit**: giấy phép với loại, cơ quan, trạng thái, ngày nộp, ngày cấp, hạn, tệp hồ sơ và giấy phép đã cấp, người thực hiện, người duyệt.
- **LegalChecklistTemplate, version**: mẫu theo phạm vi, mục bắt buộc, trạng thái Nháp, Đã xuất bản, Ngừng áp dụng, người xuất bản và thời điểm.
- **Legal activation**: bản ghi kích hoạt gắn hợp đồng, mẫu, nhóm công việc Pháp lý và người xác nhận.
- **Permit task link**: công việc nội bộ gắn một giấy phép.
- **Permit type**: danh mục giấy phép dùng chung, với hồ sơ cần nộp và số ngày xử lý chuẩn.
- **Permit exemption**: một yêu cầu miễn áp dụng của một giấy phép, với trạng thái, lý do, người gửi, người duyệt, người rút hoặc thu hồi và thời điểm.
- **Permit design task**: công việc của phòng Thiết kế sinh ra từ một yêu cầu sửa của cơ quan; trỏ về giấy phép, có người thiết kế hoặc chờ TBP Thiết kế phân người, người duyệt là người phụ trách giấy phép.

## Success Criteria

### Measurable Outcomes

- **SC-001**: 0 hợp đồng bị chặn chuyển trạng thái vì chưa có hồ sơ pháp lý.
- **SC-002**: 0 giấy phép Đã cấp thiếu tệp giấy phép hoặc ngày cấp.
- **SC-003**: 0 mẫu xuất bản bởi chính người soạn.
- **SC-004**: Giấy phép quá hạn, sắp đến hạn hoặc sắp hết hiệu lực hiện trong thẻ rủi ro và bộ lọc.
- **SC-005**: 0 lần khởi công dựa trên một miễn do người gửi hoặc người phụ trách giấy phép duyệt.

## Assumptions

- Mẫu ví dụ trong môi trường phát triển và bốn bản nháp seed chưa phải ma trận pháp lý. Nội dung do Pháp lý lập và xuất bản (FR-013).
- Pháp lý thuộc nhóm Quản lý dự án và Kỹ thuật thi công (nhóm Construction trong seed), Cung ứng là nhóm riêng (câu 5, 19/11).

## Bằng chứng từ lịch tiến độ pháp lý của khách

Nguồn: ba lịch PDF trong `docs/Nicon/` (MMV Murata Đồng Nai 15/08/2024 đến 28/03/2025, 192 ngày; Tokuyama Phú Mỹ 3 từ 01/11/2023, 731 ngày; BMA Hựu Thạnh từ 15/09/2025, 103 ngày). Đây là bằng chứng để Pháp lý lập mẫu, không phải mẫu đã duyệt.

- Các lịch đều là cây công việc nhiều cấp (mã 1, 1.1, 1.1.1), có thời lượng theo ngày, ngày bắt đầu và kết thúc, quan hệ công việc trước (FS, SS, FF kèm lag, ví dụ `2SS`, `2FF`), song ngữ Anh và Việt, trong khu công nghiệp.
- Chuỗi thủ tục lặp lại: điều chỉnh hoặc cấp giấy chứng nhận đăng ký đầu tư (IRC), đăng ký doanh nghiệp và quyền dùng đất, phê duyệt quy hoạch 1/500 rút gọn (khảo sát địa hình và địa chất, lập bản vẽ, nộp, họp hội đồng thẩm định, điều chỉnh, nộp lại), giấy phép môi trường (ĐTM), thẩm duyệt PCCC, giấy phép xây dựng do Ban quản lý khu công nghiệp cấp. Mỗi bước có mốc "không muộn hơn ngày" cho hồ sơ thiết kế từ phòng Thiết kế.
- Hệ quả cho spec: checklist pháp lý của khách là lịch có thời lượng và phụ thuộc, không chỉ danh sách giấy tờ. Hiến pháp (Customer evidence) yêu cầu giữ WBS phân cấp, thời lượng, quan hệ và mốc, không làm phẳng thành checklist. Mẫu checklist không mang thời lượng hay quan hệ; bước thiết lập Pháp lý gán ngày và một giấy phép tiền nhiệm cho từng giấy phép và chặn vòng lặp (`LegalActivationService`).
- **Target**: Thông báo khi hồ sơ được phê duyệt (BreakTask dòng 126).

## Liên kết

- Module liên quan: `001-projects` (nhóm công việc), `002-crm-sales` (hợp đồng), `003-design`, `005-construction` (gate khởi công).
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 12.5.
