# Module Specification: Cung ứng và BOQ

**Module**: 006-procurement-boq (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-17

**Nguồn**: `docs/user_guide.md` mục 2.5.3, 3.0.2, 3.5; `docs/application_developer.md` mục 10, 11

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Nhà cung cấp và thầu phụ, BOQ dự án (dự thầu, hợp đồng), giá đầu vào của báo giá, RFQ và so sánh giá, trao thầu, yêu cầu vật tư (MR), kho, cảnh báo vật tư, máy móc và thiết bị (lý lịch máy, điều chuyển, sửa chữa, bảo trì), nhận IFC phía Cung ứng. Màn hình theo dự án nằm ở **Cung ứng, Kiểm soát cung ứng**. Báo giá đầu ra ở `002-crm-sales`. Thanh toán ở `007-finance`. Yêu cầu máy và nhân công ở `005-construction`.

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Nhà cung cấp và thầu phụ, đánh giá, hồ sơ năng lực | Implemented | Cần kết nối mạng |
| Báo giá đầu vào: BOQ Excel và báo giá nhà cung cấp | Implemented | |
| BOQ dự án: upload, kiểm tra, phiên bản, duyệt | Implemented | Sáu mẫu cố định đọc dòng; file khác lưu theo Mẫu BOQ khác |
| Mẫu cố định bị khách xoá sheet, cột hoặc dòng vẫn upload được (#576) | Implemented | FR-004a |
| Mẫu BOQ khác: chỉ lưu file, tổng giá trị nhập tay tuỳ chọn (#575) | Implemented | FR-004b |
| BOQ dự thầu chuyển thành BOQ hợp đồng, upload BOQ hợp đồng | Implemented | Một lần mỗi dự án |
| BOQ dự thầu tự chuyển thành BOQ hợp đồng khi ký hợp đồng bán ra (#658 B8) | Implemented | FR-002a; quyết định của chủ sở hữu ngày 15/12/2026; nút Chuyển thành BOQ hợp đồng còn làm đường dự phòng |
| Thư viện mẫu BOQ chỉ đọc | Implemented | |
| Trang chi tiết BOQ chia sub-tab theo sheet Excel, bảng dòng cuộn trong khung riêng (#712) | Implemented | FR-030 đến FR-032; chỉ đổi giao diện, không đổi quyền hay quy tắc nghiệp vụ |
| RFQ, cổng báo giá nhà cung cấp, so sánh, trao thầu | Implemented | Trao thầu dưới 3 báo giá cần lý do, giải trình và tài liệu |
| Yêu cầu vật tư, hạn mức A | Implemented | MR do PM, Cung ứng, Trưởng bộ phận Cung ứng lập trực tiếp, hoặc tạo từ đề xuất BCH đã được Phòng CM duyệt |
| Kho: phiếu nhập, xuất, ghi sổ, đảo | Implemented | |
| Cảnh báo vật tư: xuất vượt BOQ, thiếu vật tư | Implemented | |
| Nhận IFC và xác nhận | Implemented | |
| Máy móc, thiết bị: lý lịch máy, điều chuyển BB-09, sửa chữa và hiệu chuẩn PH-13, nhắc hạn bảo trì (#524, M-12) | Implemented | FR-021 đến FR-029 |
| BOQ bố cục tuỳ ý (không thuộc sáu mẫu cố định) | Implemented | FR-017: lưu file theo Mẫu BOQ khác, nhập tay tổng giá trị; chủ sở hữu chọn cách đơn giản ngày 07/12/2026 |
| BOQ kế hoạch (CM), BOQ thực tế (BCH), so sánh ba bản | Target | Quyết định họp 31/10/2026 |
| Ngưỡng BOQ 85/95/trên 100% trên yêu cầu vật tư | Partial | Chặn vượt hạn mức đã giao; mức Vàng, Cam hiện ở yêu cầu BCH, chưa ở MR của Cung ứng |
| Duyệt hợp đồng mua vào theo hạn mức (N-06) | Implemented | Chuỗi và quy tắc ở `002-crm-sales` FR-024; chọn nhà cung cấp (trao thầu) vẫn chỉ BGĐ |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ User Story 1 đến 9 và FR-001 đến FR-028. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Máy móc và thiết bị

```mermaid
stateDiagram-v2
    state "Đang dùng" as Active
    state "Đang sửa hoặc hiệu chuẩn" as InService
    state "Ngừng dùng" as Retired
    [*] --> Active: Đăng ký máy
    Active --> InService: Cung ứng nhận xử lý phiếu
    InService --> Active: Người lập phiếu xác nhận xong, hoặc hủy phiếu
    Active --> Retired: Ngừng dùng (hết phiếu mở)
    Retired --> Active: Dùng lại
```

```mermaid
flowchart TD
    A["Thủ kho lập phiếu điều chuyển, chọn người xác nhận"] --> B["Chờ xác nhận: máy vẫn ở nơi cũ"]
    B -->|"Người được chọn hoặc người được ủy quyền xác nhận, ghi tình trạng"| C["Máy sang nơi mới, người được chọn là người giữ"]
    B -->|"Người lập hoặc người quản lý hủy"| D["Phiếu hủy, máy ở nơi cũ"]
    E["Công trường lập phiếu sửa chữa hoặc hiệu chuẩn: Mới"] --> F["Cung ứng nhận xử lý: Đang xử lý"]
    E -->|"Người lập hoặc người quản lý hủy"| X["Phiếu hủy"]
    F -->|"Người lập hoặc người quản lý hủy"| X
    F --> G["Người lập xác nhận xong, ghi tình trạng"]
    G --> H["Hiệu chuẩn: ghi lần làm, tính hạn kế tiếp"]
    M["Người quản lý ghi bảo trì hoặc hiệu chuẩn xong"] --> N["Hạn kế tiếp bằng ngày xong cộng chu kỳ"]
```

### Từ giá đầu vào đến hạn mức vật tư

```mermaid
flowchart LR
  A["Giá đầu vào Đã duyệt: BOQ dự thầu hoặc báo giá nhà cung cấp"] --> B["Nguồn giá cho báo giá đầu ra"]
  B --> C["Trúng thầu, ký hợp đồng đầu ra"]
  C --> D["Ký hợp đồng bán ra: BOQ dự thầu đã duyệt mới nhất tự chuyển thành BOQ hợp đồng, một lần mỗi dự án"]
  D --> E["BOQ hợp đồng: hạn mức cho MR, RFQ và kho"]
```

Khi lúc ký dự án chưa có BOQ dự thầu đã duyệt, hợp đồng vẫn ký được và PM hoặc BGĐ bấm Chuyển thành BOQ hợp đồng sau khi BOQ được duyệt. BOQ hợp đồng khác BOQ dự thầu thì Cung ứng hoặc QS upload phiên bản mới. Chỉ BOQ hợp đồng đã duyệt hiện hành ràng buộc MR, RFQ và kho.

### Giá đầu vào của báo giá

```mermaid
flowchart TD
  A["Cung ứng upload BOQ dự thầu hoặc nhập báo giá nhà cung cấp"] --> B["Kiểm tra file: chưa lưu gì, báo lỗi theo sheet và ô"]
  B --> B1{"File thiếu sheet, cột hoặc dòng tổng của mẫu?"}
  B1 -->|"Không"| C["Xác nhận: phiên bản Nháp R1, R2"]
  B1 -->|"Có"| B2["Người upload đọc thông báo và tích đã đọc; server từ chối lưu nếu chưa tích"]
  B2 --> C
  C --> D{"Đủ đơn giá?"}
  D -->|"Thiếu: server từ chối, bản vẫn Nháp"| C2["Bổ sung đơn giá trong bản Nháp"]
  C2 --> D
  D -->|"Đủ"| E["Gửi duyệt"]
  E --> F["Trưởng nhóm duyệt, người upload và người gửi không tự duyệt"]
  F -->|"Từ chối kèm lý do"| C
  F -->|"Duyệt"| G["Đã duyệt: nguồn dòng cho báo giá BOQ, chưa là hạn mức vật tư"]
```

### BOQ hợp đồng khác BOQ dự thầu

```mermaid
flowchart LR
  A["Upload file: Nháp, gắn hợp đồng đã ký"] --> B["Gửi duyệt"]
  B --> C["PM của dự án hoặc Ban giám đốc duyệt, người lập và người gửi không duyệt"]
  C -->|"Duyệt"| D["BOQ hợp đồng hiện hành"]
  C -->|"Từ chối"| A
```

Không sửa dòng BOQ trực tiếp trên web. Sửa file rồi upload phiên bản mới.

### Mẫu BOQ khác (chỉ lưu file)

```mermaid
flowchart TD
  A["Cung ứng chọn Mẫu BOQ khác và file .xlsx"] --> B{"File có macro?"}
  B -->|"Có"| B1["Server từ chối, không lưu gì"]
  B -->|"Không"| C["Nhập tổng giá trị, không bắt buộc"]
  C --> D{"Bỏ trống?"}
  D -->|"Có"| D1["Hộp nhắc: người upload chọn Vẫn lưu, tổng hiện Chưa nhập"]
  D -->|"Không"| E["Nháp: lưu file, không có dòng"]
  D1 --> E
  E --> F["Gửi duyệt và duyệt như BOQ theo mẫu, không kiểm tra dòng và đơn giá"]
  F --> G["Đã duyệt: không có dòng cho MR, RFQ, cảnh báo vượt BOQ"]
  G --> H["VO được duyệt: giữ file, cộng giá trị phát sinh vào tổng"]
```

Gửi lại cùng file với cùng tổng thì trả về bản Nháp đã có; tổng khác thì tạo bản Nháp mới.

### RFQ, so sánh giá và trao thầu

```mermaid
flowchart TD
  A["Cung ứng tạo RFQ từ dòng BOQ đã duyệt"] --> B["Mời nhà cung cấp đang hoạt động: mời dưới 3 thì cảnh báo, vẫn phát hành"]
  B --> C["Nhà cung cấp báo giá qua cổng, đường dẫn có hạn"]
  C --> D["So sánh giá: dòng thiếu giá khác giá 0"]
  D --> E["Ban giám đốc trao thầu: chọn bên điểm thấp hơn cần lý do"]
  E --> Q{"Dưới 3 nhà cung cấp có báo giá còn hiệu lực?"}
  Q -->|"Có, thiếu loại lý do, giải trình hoặc tài liệu"| Qx["Server chặn"]
  Qx --> E
  Q -->|"Không, hoặc đủ lý do và tài liệu"| F{"Phân bổ khớp nhu cầu?"}
  F -->|"Thiếu hoặc vượt"| G["Server chặn"]
  G --> E
  F -->|"Khớp"| H["Mỗi nhà cung cấp được chọn có một hợp đồng đầu vào Nháp, dòng và giá trị bị khóa"]
```

Dự án chưa có BOQ đã duyệt thì không tạo được RFQ. Vật tư cần tham chiếu yêu cầu vật tư đã duyệt, thầu phụ thì không.

### Yêu cầu vật tư và hạn mức A

```mermaid
flowchart TD
  A["Lập MR: PM, Cung ứng, Trưởng bộ phận Cung ứng, hoặc tạo từ đề xuất BCH đã được Phòng CM duyệt"] --> B{"Khối lượng vượt hạn mức BOQ còn lại?"}
  B -->|"Có"| C["Server từ chối khi lưu"]
  B -->|"Không"| D["Trình duyệt: hạn mức A ghi vào yêu cầu lúc trình"]
  D --> E{"Giá trị vượt hạn mức A?"}
  E -->|"Không, hoặc A để trống"| F["PM của dự án duyệt"]
  E -->|"Vượt"| G["Chỉ Ban giám đốc duyệt"]
  F --> H["Đã duyệt"]
  G --> H
  H --> I["Đáp ứng một phần hoặc Đã đáp ứng"]
  D --> J["Từ chối hoặc Đã huỷ, cần lý do"]
```

Người yêu cầu không tự duyệt MR; Cung ứng không duyệt MR; Admin duyệt được vì giữ quyền duyệt vượt hạn mức A.

### Phiếu kho và cảnh báo vật tư

```mermaid
stateDiagram-v2
  [*] --> Nhap
  Nhap --> DaGhiSo: Ghi sổ, cập nhật tồn kho, khóa phiếu
  DaGhiSo --> DaDao: Đảo kèm lý do, không làm tồn kho âm

  state "Nháp" as Nhap
  state "Đã ghi sổ" as DaGhiSo
  state "Đã đảo" as DaDao
```

Tổng xuất đã ghi sổ vượt hạn mức BOQ tạo cảnh báo Xuất vượt BOQ. Nhập chưa đủ cho yêu cầu đã duyệt tạo cảnh báo Thiếu vật tư. Cảnh báo tự đóng và tự mở lại theo dữ liệu nguồn.

## User Scenarios & Testing

### User Story 1 - Giá đầu vào cho báo giá (Priority: P1)

Cung ứng upload BOQ dự thầu hoặc nhập báo giá nhà cung cấp trong nhóm công việc yêu cầu giá đầu vào, gửi duyệt, trưởng nhóm duyệt.

**Why this priority**: không có giá đầu vào đã duyệt thì Kinh doanh không lập được báo giá đầu ra.

**Independent Test**: kiểm tra file, tạo phiên bản Nháp, gửi duyệt thiếu và đủ đơn giá, duyệt bằng người khác.

**Acceptance Scenarios**:

1. **Given** file Excel, **When** Kiểm tra file, **Then** hệ thống chưa lưu gì. Kết quả hiện từng sheet (hạng mục, dòng bỏ qua, thiếu đơn giá hoặc đơn vị, tổng) hoặc lỗi theo sheet, ô và cách sửa.
2. **Given** kiểm tra đạt, **When** Xác nhận, **Then** tạo phiên bản Nháp R1, R2 và giữ bản cũ làm lịch sử. Tải file BOQ trả đúng file đã upload.
3. **Given** bản còn thiếu đơn giá, **When** Gửi duyệt, **Then** server từ chối. Bản đó ở Nháp.
4. **Given** người upload hoặc người gửi, **When** tự Duyệt, **Then** server từ chối. Duyệt hoặc Từ chối cần lý do với từ chối.
5. **Given** BOQ được duyệt, **Then** hiển thị Đã duyệt (dự thầu), các phòng xem được, là nguồn dòng cho báo giá BOQ, và không phải hạn mức vật tư.
6. **Given** báo giá nhà cung cấp, **When** đã được báo giá tham chiếu, **Then** chào giá bị khóa. Giá đầu vào Chờ duyệt khóa sửa. Từ chối sửa và gửi lại được.
7. **Given** số nhập `12,500` hoặc `0.001`, **Then** hệ thống đọc đúng.

---

### User Story 2 - BOQ hợp đồng làm hạn mức (Priority: P1)

Sau khi trúng thầu và ký hợp đồng đầu ra, BOQ dự thầu đã duyệt chuyển thành BOQ hợp đồng. BOQ này là hạn mức cho MR, RFQ và kho.

**Why this priority**: là hạn mức duy nhất của vật tư thi công.

**Independent Test**: chuyển BOQ, thử chuyển lần hai, upload BOQ hợp đồng khác biệt, duyệt bằng PM khác người gửi.

**Acceptance Scenarios**:

1. **Given** hợp đồng đầu ra đã ký, **When** PM hoặc BGĐ Chuyển thành BOQ hợp đồng, **Then** giữ nguyên file và dòng, không tạo file mới.
1a. (FR-002a) **Given** dự án có BOQ dự thầu đã duyệt mới nhất và chưa có BOQ hợp đồng, **When** người có quyền chuyển hợp đồng bán ra của dự án sang Đã ký, **Then** BOQ dự thầu đó thành BOQ hợp đồng gắn hợp đồng vừa ký, giữ nguyên file và dòng, trong cùng một lần lưu với việc ký; nếu bước chuyển lỗi thì hợp đồng vẫn là trạng thái cũ.
1b. (FR-002a) **Given** dự án đã có BOQ hợp đồng, hoặc hợp đồng không có thi công, hoặc dự án đã hoàn thành hoặc hủy, **When** ký hợp đồng bán ra, **Then** hệ thống không chuyển BOQ và hợp đồng vẫn ký được.
2. **Given** dự án đã chuyển một lần, **When** chuyển lại, **Then** server từ chối.
3. **Given** BOQ hợp đồng khác BOQ dự thầu, **When** Cung ứng hoặc QS upload BOQ hợp đồng, **Then** tạo phiên bản Nháp gắn hợp đồng đã ký. PM của dự án hoặc BGĐ duyệt.
4. **Given** người lập hoặc người gửi duyệt BOQ, **Then** server từ chối, kể cả khi là PM.
5. **Given** BOQ dự thầu, **When** dùng làm hạn mức MR, **Then** không được. Chỉ BOQ gắn hợp đồng đã ký.
6. **Given** sửa dòng BOQ trực tiếp trên web, **Then** không có thao tác. Sửa file và upload phiên bản mới.

---

### User Story 3 - RFQ, so sánh giá và trao thầu (Priority: P1)

Cung ứng phát RFQ từ dòng BOQ đã duyệt, nhà cung cấp báo giá qua cổng, Ban giám đốc trao thầu (quyền `proc.rfqs.award`) và hệ thống tạo hợp đồng đầu vào Nháp.

**Why this priority**: chọn nhà cung cấp có căn cứ và truy vết.

**Independent Test**: tạo RFQ, nhà cung cấp gửi báo giá qua đường dẫn có hạn, so sánh, trao thầu thiếu, vượt, đủ.

**Acceptance Scenarios**:

1. **Given** dự án chưa có BOQ đã duyệt, **When** tạo RFQ, **Then** server từ chối.
2. **Given** RFQ gắn gói thầu, **When** gói thầu khác dự án hoặc không còn Đang chuẩn bị, **Then** server từ chối. Xóa gói thầu không xóa RFQ, chỉ bỏ liên kết.
3. **Given** nhà cung cấp ngừng hoạt động, **Then** không được mời và không được đánh dấu giá thấp nhất.
4. **Given** báo giá thiếu dòng, **Then** chỉ tham gia so sánh ở dòng có giá. Thiếu giá khác giá 0.
5. **Given** chọn bên điểm thấp hơn, **When** thiếu lý do, **Then** server từ chối.
6. **Given** phân bổ thiếu hoặc vượt nhu cầu, **When** trao thầu, **Then** server chặn.
7. **Given** khối lượng cung cấp vật tư, **When** không tham chiếu yêu cầu vật tư đã duyệt, **Then** server từ chối. Thầu phụ không cần.
8. **Given** trao thầu thành công, **Then** mỗi nhà cung cấp được chọn có một hợp đồng đầu vào Nháp, giá trị và dòng đã trao bị khóa.
9. **Given** dưới 3 nhà cung cấp có báo giá còn hiệu lực (bản sửa của một nhà cung cấp tính là 1), **When** trao thầu thiếu loại lý do (nhà cung cấp độc quyền hoặc lý do khác), giải trình hoặc tài liệu, **Then** server từ chối với mã `RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED`, kể cả gọi thẳng API. Đủ ba thứ thì trao thầu, tài liệu giải trình không hiện trong gói tệp và cổng nhà cung cấp, lịch sử ghi sự kiện riêng.
10. **Given** màn hình phát hành RFQ mời dưới 3 nhà cung cấp, **Then** màn hình cảnh báo sớm, nêu số nhà cung cấp đang mời và điều sẽ cần khi trao thầu, và vẫn cho phát hành. RFQ mời từ 3 nhà cung cấp thì không có cảnh báo.

---

### User Story 4 - Yêu cầu vật tư và hạn mức A (Priority: P1)

CHT, KS QA/QC hoặc QS công trường lập đề xuất vật tư; sau khi Phòng CM duyệt, hệ thống tạo MR. PM, Cung ứng hoặc Trưởng bộ phận Cung ứng cũng lập MR trực tiếp. PM của dự án hoặc Ban giám đốc duyệt theo hạn mức A.

**Why this priority**: kiểm soát vật tư theo hợp đồng.

**Independent Test**: lập yêu cầu dưới và trên hạn mức A, duyệt bằng đúng vai trò, thử duyệt bằng sai vai trò.

**Acceptance Scenarios**:

1. **Given** ngày cần không ở tương lai, hạng mục trùng trong BOQ hiện hành, hoặc khối lượng vượt hạn mức còn lại, **When** lưu, **Then** server từ chối.
2. **Given** giá trị yêu cầu không vượt hạn mức A, **When** Trình duyệt, **Then** PM của dự án duyệt và PM nhận thông báo. Vượt thì chỉ BGĐ duyệt, mọi thành viên BGĐ nhận thông báo.
3. **Given** hạn mức A để trống, **Then** PM duyệt mọi yêu cầu.
4. **Given** đổi hạn mức A sau khi yêu cầu đã trình, **Then** người duyệt của yêu cầu đó không đổi vì hạn mức đã ghi vào yêu cầu lúc trình.
5. **Given** người yêu cầu, Cung ứng hoặc Admin, **When** duyệt yêu cầu vật tư, **Then** server từ chối.
6. **Given** người ngoài dự án, **Then** không thấy bản ghi.
7. **Given** Hủy, **Then** cần lý do và từ trạng thái chưa kết thúc.

---

### User Story 5 - Kho và cảnh báo vật tư (Priority: P2)

Thủ kho nhập, xuất vật tư. Hệ thống cảnh báo khi xuất vượt BOQ hoặc nhập thiếu so với yêu cầu đã duyệt.

**Why this priority**: bảo vệ hạn mức và phát hiện thiếu hụt sớm.

**Independent Test**: tạo, ghi sổ, đảo phiếu, kiểm tra tồn và cảnh báo tự cập nhật.

**Acceptance Scenarios**:

1. **Given** phiếu nháp, **When** người khác người tạo sửa, **Then** server từ chối.
2. **Given** Ghi sổ, **Then** cập nhật tồn kho và khóa phiếu. Sai thì Đảo giao dịch kèm lý do.
3. **Given** đảo phiếu nhập làm tồn kho âm, **Then** server từ chối.
4. **Given** tổng xuất đã ghi sổ vượt hạn mức BOQ, **Then** tạo cảnh báo Xuất vượt BOQ. Nhập chưa đủ cho yêu cầu đã duyệt tạo Thiếu vật tư.
5. **Given** dữ liệu nguồn được sửa, **Then** cảnh báo tự đóng và tự mở lại nếu tái diễn. Tiếp nhận xử lý chỉ ghi trách nhiệm, không đóng cảnh báo.
6. **Given** sau sự cố, **When** dùng Đối chiếu dữ liệu nguồn, **Then** không sửa kho hay BOQ.

---

### User Story 6 - Quản lý nhà cung cấp và nhận IFC (Priority: P3)

Cung ứng quản lý hồ sơ nhà cung cấp. Người nhận Cung ứng xác nhận IFC.

**Why this priority**: là dữ liệu nền cho RFQ và hợp đồng đầu vào.

**Independent Test**: tạo nhà cung cấp thiếu liên hệ, trùng mã, xóa có và không có hợp đồng, xác nhận IFC.

**Acceptance Scenarios**:

1. **Given** thiếu cả số điện thoại và email hợp lệ, hoặc trùng mã hoặc tên công ty, **Then** server từ chối.
2. **Given** nhà cung cấp còn hợp đồng, đánh giá, đề nghị thanh toán hoặc tệp dùng chung, **When** xóa, **Then** bị chặn trong bảng ảnh hưởng.
3. **Given** người nhận đã được Thiết kế chọn, **When** xác nhận đã nhận IFC, **Then** ghi người và thời điểm. Không tạo RFQ hay đề nghị mua.

### User Story 7 - BOQ theo mẫu bị xoá bớt vẫn upload được (Priority: P2)

Cung ứng hoặc QS upload BOQ làm theo một mẫu cố định, nhưng khách đã xoá bớt sheet, cột hoặc dòng không dùng. Hệ thống vẫn đọc phần còn lại và cho upload, thay vì báo sai tiêu đề, thiếu sheet hay thiếu dòng tổng (issue #576, quyết định của chủ sở hữu ngày 07/12/2026).

**Why this priority**: khách thường xoá phần mẫu không dùng; hiện upload bị chặn và người dùng phải sửa file về đúng mẫu.

**Independent Test**: lấy file mẫu của từng mẫu cố định, xoá một cột không bắt buộc, một sheet hoặc dòng tổng, rồi upload bằng tài khoản QS trong đội dự án.

**Acceptance Scenarios**:

1. **Given** file theo mẫu bị xoá cột đơn vị, **When** QS upload, **Then** các hạng mục vẫn được đọc với đơn vị để trống, số hạng mục và tổng đúng như file.
2. **Given** file theo mẫu bị xoá một sheet hạng mục, **When** QS upload, **Then** các sheet còn lại được đọc và người upload thấy sheet nào không có trong file. QS phải tích xác nhận đã đọc thông báo thì mới lưu được.
3. **Given** file theo mẫu bị xoá dòng tổng của một sheet, **When** QS upload, **Then** sheet vẫn được đọc, không có đối chiếu tổng cho sheet đó.
4. **Given** file theo mẫu bị xoá dòng ở phía trên dòng tiêu đề cột, **When** QS upload, **Then** hệ thống vẫn tìm được dòng tiêu đề và đọc đúng các cột.
5. **Given** file có ô số âm, ô số chứa chữ, công thức lỗi hoặc chưa tính, hoặc ô chữ quá độ dài, **When** QS upload, **Then** upload không bị chặn, mỗi ô được nêu đúng sheet và ô, và QS phải xác nhận trước khi lưu.
6. **Given** file bị xoá đến mức không còn hạng mục nào, **When** QS upload, **Then** upload bị chặn với lỗi file không có hạng mục.

### User Story 8 - Upload BOQ không theo mẫu nào (Priority: P2)

Cung ứng hoặc QS có file BOQ của khách không theo mẫu cố định nào. Họ chọn **Mẫu BOQ khác**, upload file và nhập tổng giá trị nếu muốn. Hệ thống lưu file làm một phiên bản BOQ, không đọc dòng nào trong file (issue #575, quyết định của chủ sở hữu ngày 07/12/2026 và 09/12/2026).

**Why this priority**: NICON xác nhận sẽ có thêm nhiều bố cục BOQ; đọc tự động mọi bố cục quá phức tạp, nên chỉ cần lưu file và không chặn người dùng.

**Independent Test**: upload file BOQ của khách (ví dụ C-hawk, có liên kết ngoài) bằng tài khoản Cung ứng, có và không có tổng giá trị, ở trang Dự án và trong gói giá đầu vào.

**Acceptance Scenarios**:

1. **Given** file .xlsx không theo mẫu nào, **When** Cung ứng chọn Mẫu BOQ khác, nhập tổng giá trị và lưu, **Then** hệ thống tạo phiên bản Nháp không có dòng hạng mục, tổng bằng số đã nhập, và tải lại được đúng file.
2. **Given** người upload không nhập tổng giá trị, **When** bấm lưu, **Then** hệ thống nhắc rằng chưa có tổng và cho chọn quay lại nhập hoặc vẫn lưu; nếu vẫn lưu, tổng hiện **Chưa nhập**.
3. **Given** file có liên kết ngoài hoặc kết nối dữ liệu, **When** upload theo Mẫu BOQ khác, **Then** file được nhận; file có macro vẫn bị từ chối.
4. **Given** BOQ Mẫu khác ở trạng thái Nháp, **When** người lập gửi duyệt và người duyệt duyệt, **Then** hai bước đều được, kể cả khi chưa nhập tổng.
5. **Given** BOQ Mẫu khác đã duyệt thành BOQ hợp đồng, **When** lập yêu cầu vật tư, RFQ hoặc xem cảnh báo vượt BOQ, **Then** không có dòng BOQ nào để chọn hoặc đối chiếu (chủ sở hữu chấp nhận ngày 08/12/2026).
6. **Given** BOQ Mẫu khác là BOQ dự án đã duyệt mới nhất, **When** Sales lập báo giá BOQ, **Then** báo giá không bị chặn; Sales nhập tổng giá trị theo file BOQ và chiết khấu, VAT tính trên số đó (quyết định ngày 09/12/2026, spec 002 FR-009a).

### User Story 9 - Máy móc và thiết bị (Priority: P2)

Công ty biết máy nào đang ở công trường nào, ai đang giữ và khi nào đến hạn bảo trì hoặc hiệu chuẩn. Thủ kho đăng ký máy và lập phiếu điều chuyển (BB-09); vị trí chỉ đổi khi người nhận xác nhận. Công trường lập phiếu sửa chữa hoặc hiệu chuẩn (PH-13), Cung ứng nhận xử lý, người lập xác nhận xong (issue #524, việc M-12).

**Why this priority**: kho hiện chỉ quản lý vật tư theo dự án, nên không ai biết máy ở đâu và hạn bảo trì dễ bị bỏ sót.

**Independent Test**: bằng tài khoản Thủ kho đăng ký một máy thi công và một thiết bị trắc đạc, điều chuyển sang công trường, ghi bảo trì xong; bằng tài khoản Chỉ huy trưởng xác nhận nhận máy và lập phiếu sửa chữa; bằng tài khoản Cung ứng nhận xử lý.

**Acceptance Scenarios**:

1. **Given** người có quyền quản lý máy, **When** đăng ký máy với mã, tên, loại, nơi giữ và người giữ, **Then** máy hiện trong danh sách; mã trùng (không phân biệt hoa thường) bị từ chối với lỗi nêu ô mã.
2. **Given** máy đang dùng ở công trường A, **When** Thủ kho lập phiếu điều chuyển sang công trường B hoặc kho công ty và chọn người xác nhận, **Then** máy vẫn ở A, phiếu ở trạng thái Chờ xác nhận, người được chọn nhận thông báo, và máy không lập thêm được phiếu điều chuyển thứ hai.
3. **Given** phiếu Chờ xác nhận, **When** người được chọn xác nhận và ghi tình trạng máy, **Then** máy chuyển sang nơi mới, người xác nhận thành người giữ máy, tình trạng được cập nhật và người lập phiếu nhận thông báo.
4. **Given** phiếu Chờ xác nhận, **When** người lập hủy phiếu, **Then** máy vẫn ở nơi cũ và có thể lập phiếu mới.
5. **Given** máy đang sửa hoặc hiệu chuẩn, hoặc đã ngừng dùng, **When** lập phiếu điều chuyển, **Then** server từ chối và nêu lý do.
6. **Given** công trường lập phiếu sửa chữa, **When** người có quyền xử lý bấm Nhận xử lý, **Then** phiếu chuyển sang Đang xử lý và máy chuyển sang Đang sửa hoặc hiệu chuẩn; **When** người lập xác nhận xong và ghi tình trạng, **Then** máy về Đang dùng.
7. **Given** phiếu hiệu chuẩn của thiết bị trắc đạc có chu kỳ, **When** người lập xác nhận xong, **Then** hạn hiệu chuẩn kế tiếp bằng ngày xong cộng chu kỳ.
8. **Given** máy có hạn bảo trì hoặc hiệu chuẩn trong số ngày báo trước (cài đặt của ADMIN) hoặc đã quá hạn, **Then** người giữ máy và những người có quyền xử lý nhận một thông báo sắp đến hạn và một thông báo quá hạn cho mỗi hạn, danh sách lọc được máy quá hạn, và thiết bị trắc đạc quá hạn hiệu chuẩn hiện cảnh báo.
9. **Given** máy có chu kỳ, **When** người có quyền quản lý ghi bảo trì xong vào ngày D, **Then** hạn kế tiếp bằng D cộng chu kỳ và lịch sử giữ dòng ghi nhận.
10. **Given** máy không còn dùng, **When** người có quyền quản lý chuyển sang Ngừng dùng, **Then** máy vẫn xem được cùng lịch sử, không bị xóa, không nhận nhắc hạn và không lập được phiếu mới.

---

### User Story 10 - Xem BOQ dài theo từng sheet (Priority: P2)
BOQ dự thầu, BOQ hợp đồng và BOQ dự án thường có nhiều sheet (mỗi hạng mục công trình một sheet) và hàng trăm dòng. Trang chi tiết BOQ chia các dòng thành sub-tab theo sheet ghi trên từng dòng, để người xem chỉ cuộn trong một sheet mỗi lần và thấy ngay sheet nào còn thiếu đơn giá.
**Why this priority**: một bảng duy nhất cho mọi sheet khiến Cung ứng, PM và Kế toán phải kéo rất dài để tìm một hạng mục, và khó so với file Excel gốc.
**Independent Test**: bằng tài khoản Cung ứng, upload BOQ dự thầu có nhiều sheet; mở trang chi tiết BOQ ở màn hình 1440px và 390px; đổi qua từng sub-tab; mở thêm BOQ hợp đồng có thêm dòng từ VO và một BOQ chỉ có một sheet.
**Acceptance Scenarios**:
1. **Given** các dòng của BOQ thuộc từ hai nhóm trở lên (mỗi tên sheet khác nhau là một nhóm, dòng không ghi tên sheet là nhóm Khác), **When** mở trang chi tiết, **Then** hiện một sub-tab mỗi sheet theo thứ tự sheet của revision, rồi tab Khác nếu có, rồi tab Tất cả; trang mở sẵn ở tab sheet đầu tiên.
2. **Given** một sub-tab đang chọn, **When** xem, **Then** bảng chỉ có dòng của nhóm đó, kèm số hạng mục, số dòng thiếu đơn giá và tổng tiền tính từ chính các dòng đó. Nhãn mỗi tab cho thấy số dòng thiếu đơn giá bằng chữ (không chỉ bằng màu), để thấy sheet nào thiếu mà không phải mở từng tab.
3. **Given** các dòng chỉ thuộc một nhóm (một sheet, hoặc không dòng nào ghi tên sheet, như nhập tay hoặc mẫu chỉ lưu file), **When** mở trang, **Then** không hiện sub-tab và bảng dòng như hiện nay.
4. **Given** tab Tất cả, **When** chọn, **Then** hiện mọi dòng của revision theo thứ tự hiện có, và tổng ở đầu trang vẫn là tổng của revision.
5. **Given** nhiều sheet hoặc màn hình 390px, **When** xem, **Then** dải sub-tab cuộn ngang được, tab đang chọn luôn nhìn thấy, và không vỡ bố cục.
6. **Given** bảng của một tab dài ở màn hình rộng, **When** cuộn, **Then** bảng cuộn trong khung riêng với tiêu đề cột cố định, không kéo cả trang. Ở 390px các dòng hiện dạng thẻ cuộn cùng trang.
7. **Given** BOQ hợp đồng từ R2 trở đi tạo từ một VO, **When** mở, **Then** các sheet của file được giữ, và các dòng do VO thêm hiện ở tab mang mã VO, xếp sau các sheet của file.
8. **Given** BOQ đã chia tab, **When** xem phần đầu trang, **Then** tên file gốc và nút tải file vẫn còn, và tóm tắt từng sheet nằm ở các tab, không lặp lại thành một lưới thẻ riêng.

### Edge Cases

- Mẫu BOQ khác: tổng giá trị nhập tay phải lớn hơn 0 khi có nhập; bỏ trống nghĩa là chưa nhập. Tổng sai định dạng hoặc âm bị từ chối với lỗi nêu rõ ô tổng giá trị.

- Khách xoá cột tên hạng mục, khối lượng, một cột đơn giá hoặc cột thành tiền của một sheet: sheet đó không được đọc và được nêu trong thông báo; nếu cả file không còn hạng mục thì lỗi nêu rõ sheet không đọc được, không chỉ báo thiếu khối lượng (quyết định ngày 08/12/2026: cột tiền là bắt buộc, vì xoá cột tiền trong Excel làm hỏng công thức và không còn đối chiếu được thành tiền).
- Khách đổi tên tiêu đề một cột: coi như cột đó bị xoá (quyết định ngày 08/12/2026).
- Tiêu đề lặp lại trong một sheet (hai cột "Vật tư", nhiều cột "AMOUNT"): nếu sau khi khách xoá cột không xác định chắc được cột nào là cột nào, sheet đó không được đọc và được nêu tên, để không đọc sai tiền.
- Khách xoá dòng tổng nằm ngay dưới tiêu đề (GNF, Trọn gói, CSA): hệ thống nhận ra, nêu thiếu dòng tổng và vẫn đọc đủ hạng mục.
- Khách xoá cột ĐVT hoặc cột đo bóc: tên nhóm của dòng BOQ lấy theo tiêu đề nhóm có trong mẫu; một số ít dòng có thể mang tên nhóm khác so với khi còn cột. Số hạng mục và tiền không đổi.
- Khách xoá dòng nằm giữa dòng tiêu đề và hạng mục đầu tiên (dòng trống, khối tóm tắt ở đầu sheet): hệ thống tìm lại dòng bắt đầu theo nội dung các dòng của mẫu, nên không bỏ sót hạng mục. Giới hạn: sheet Trọn gói "10 THOÁT NƯỚC MƯA" có hai dòng giống nhau ở vị trí dòng tổng, nên xoá dòng tổng ở đó không được báo.
- Khách xoá cột STT ở mẫu nhận hạng mục bằng STT: không phân biệt được hạng mục với dòng nhóm hay dòng đo bóc, nên sheet đó không được đọc và được nêu trong thông báo (quyết định ngày 08/12/2026).
- Khách thêm sheet, cột hoặc dòng tiêu đề mới vào mẫu: hệ thống không đọc phần thêm. Sheet lạ bị bỏ qua và được nêu trong thông báo; cột thêm không được đọc (quyết định ngày 08/12/2026).

- Dòng BOQ không có khối lượng không thành dòng BOQ. Dòng diễn giải không có STT không phải hạng mục, điền giá vào dòng đó báo lỗi.
- Báo giá cũ lập từ bảng đơn giá hoặc dòng gõ tay vẫn xem được nhưng phải áp dụng BOQ dự án trước khi lưu hoặc gửi duyệt lại.
- Khối lượng đã yêu cầu trên BOQ cũ vẫn tính cho cùng hạng mục khi có phiên bản BOQ mới từ VO.
- BOQ upload ở nhóm giá đầu vào không gửi duyệt hay duyệt được từ Kiểm soát cung ứng. Kiểm soát cung ứng không có nút upload.
- Tệp bỏ dở của nhà cung cấp tự hết hạn sau 24 giờ. Tệp lỗi giữ lại để thử lại.
- Nhà cung cấp cần giữ cho báo cáo lịch sử chuyển ngừng hoạt động, không xóa.
- Hợp đồng đầu vào chọn nhà cung cấp đúng loại: Nhà cung cấp hoặc Cả hai cho cung cấp, Thầu phụ hoặc Cả hai cho thầu phụ.
- BOQ preliminary Quote BOQ, Tender Estimate, design quantity takeoff, Execution BOQ và Final BOQ là các loại khác nhau. Không đẩy workbook từ loại này sang loại khác theo tên module, tên file hay nhãn sheet.
- Trao thầu dưới 3 báo giá mà người trao thầu không có tài liệu nào để chọn: màn hình nói cần tài liệu nhóm Cung ứng của dự án, đã tải lên và chưa gắn vào RFQ khác, và nói ai có thể tải lên.
- RFQ mời đúng 3 nhà cung cấp, một nhà cung cấp rút báo giá trước khi trao thầu: còn 2, cần lý do.
- Hai người trao thầu cùng lúc: kiểm soát đồng thời của RFQ giữ nguyên, một lần trao thầu thắng.
- Máy: hai người cùng điều chuyển một máy, hoặc cùng xác nhận một phiếu, cùng lúc: kiểm soát đồng thời giữ lại một lần, lần kia nhận lỗi xung đột và tải lại.
- Người được chọn xác nhận mất quyền xác nhận hoặc ngừng hoạt động trước khi xác nhận: server từ chối lúc xác nhận; người lập hủy phiếu và chọn người khác.
- Nơi nhận là dự án đã hoàn thành hoặc đã hủy: không chọn được. Máy đang ở dự án sau đó hoàn thành vẫn ở đó cho tới khi có phiếu điều chuyển.
- Phiếu hiệu chuẩn chỉ lập được cho thiết bị trắc đạc. Máy không có chu kỳ không có hạn và không nhận nhắc.
- Đổi hạn của máy sang ngày chưa nhắc mở lại nhắc cho hạn mới; ngày đã nhắc không nhắc lại. Đổi riêng chu kỳ có hiệu lực từ lần ghi xong kế tiếp.

- Tên sheet khớp đúng từng ký tự, không bỏ qua chữ hoa thường; mỗi tên khác nhau là một tab. Dòng không ghi tên sheet chỉ hiện ở tab Khác và tab Tất cả.
- Sheet có trong danh sách sheet của revision nhưng không có dòng nào: không có tab riêng, và vẫn nằm trong tổng của revision.
- Đổi sub-tab chỉ đổi cách xem: không gọi thêm API, không đổi dữ liệu, không đổi quyền xem hay duyệt. Khi mở revision khác, tab về sheet đầu tiên.

## Clarifications

### Session 2026-12-08 (#576)

- Q: Người upload có phải tích xác nhận thông báo về phần mẫu bị xoá trước khi lưu? → A: Có; server từ chối lưu khi chưa xác nhận.
- Q: Khách thêm sheet, cột hoặc đổi tiêu đề? → A: Không đọc phần thêm; sheet lạ bị bỏ qua và nêu trong thông báo.
- Q: Khách xoá cột STT ở mẫu nhận hạng mục bằng STT? → A: Sheet đó không được đọc và được nêu trong thông báo.
- Q: Khách xoá cột đơn giá hoặc thành tiền? → A: Cột tiền là bắt buộc; sheet thiếu cột tiền không được đọc và được nêu tên.
- Q: Khách đổi tên tiêu đề cột? → A: Coi như cột bị xoá.
- Q: Người duyệt có cần biết file thiếu phần nào và ai đã xác nhận? → A: Ghi thông báo vào nhật ký hệ thống của lần upload; không đổi cơ sở dữ liệu.

### Session 2026-12-09 (#575)

- Q: File của khách có liên kết ngoài thì sao? → A: Mẫu BOQ khác nhận file .xlsx có liên kết ngoài và kết nối dữ liệu, vì hệ thống không đọc file; vẫn từ chối file có macro.
- Q: Mẫu BOQ khác dùng ở đâu? → A: Cả upload BOQ hợp đồng ở trang Dự án và upload BOQ trong gói giá đầu vào.
- Q: Không nhập tổng thì có gửi duyệt và duyệt được không? → A: Được; tổng hiện "Chưa nhập" thay vì 0.
- Q: BOQ dự án mới nhất là Mẫu BOQ khác thì báo giá BOQ đầu ra làm sao? → A: Không chặn; hướng dẫn Sales nhập tay tổng giá trị cho báo giá đầu ra.
- Q: BOQ Mẫu khác chưa nhập tổng rồi có VO được duyệt thì tổng hiện gì? → A: Hiện giá trị phát sinh; không hiện "Chưa nhập".

### Session 2026-12-16 (#524)

- Yêu cầu trắc đạc của PH-13 chạy cùng luồng với sửa chữa: một loại phiếu có hai kiểu, Sửa chữa và Hiệu chuẩn (chỉ cho thiết bị trắc đạc). Chủ sản phẩm quyết định 16/12/2026.
- Người giữ máy là một người dùng trong hệ thống. Khi điều chuyển xong, người xác nhận ở nơi nhận thành người giữ máy. Chủ sản phẩm quyết định 16/12/2026.
- Làm cả issue trong một PR. Chủ sản phẩm quyết định 16/12/2026.
- Số ngày báo trước hạn bảo trì là 7, đề xuất trong issue và NICON không quy định. Nên là cài đặt ADMIN, mặc định 7 (hiến pháp Principle III).

### Session 2026-12-15 (#658 B8)

- Q: Ký hợp đồng bán ra có tự chuyển BOQ dự thầu thành BOQ hợp đồng không? → A: Có, trong cùng lần lưu với việc ký, nếu dự án có BOQ dự thầu đã duyệt mới nhất và chưa có BOQ hợp đồng (chủ sở hữu, 15/12/2026).
- Q: Dự án chưa có BOQ dự thầu đã duyệt lúc ký, hoặc BOQ được duyệt sau khi ký? → A: Vẫn ký được, không chuyển; người có quyền bấm chuyển tay sau.
- Q: Nút Chuyển thành BOQ hợp đồng còn không? → A: Còn, làm đường dự phòng, cùng quyền như hiện nay.
- Q: Ai được ghi nhận và cần quyền gì? → A: Người chuyển hợp đồng sang Đã ký; quyền ký là đủ, không thêm quyền.

## Requirements

### Functional Requirements

- **FR-001** (Implemented): Hệ thống MUST phân biệt năm loại BOQ: BOQ sơ bộ, BOQ dự thầu, khối lượng từ hồ sơ thiết kế, BOQ hợp đồng, BOQ cuối. Chỉ BOQ hợp đồng đã duyệt hiện hành MUST ràng buộc MR, RFQ và kho.
- **FR-002** (Implemented): Mỗi dự án MUST có một BOQ gốc. Khi trúng thầu, BOQ dự thầu MUST chuyển thành BOQ hợp đồng không tạo file mới, một lần mỗi dự án.
- **FR-002a** (Implemented): Khi hợp đồng bán ra có thi công (Thi công, Thiết kế và thi công, Cấp phép và thi công, Thiết kế cấp phép và thi công) của một dự án chuyển sang Đã ký, hệ thống MUST tự chuyển BOQ dự thầu đã duyệt mới nhất của dự án thành BOQ hợp đồng nếu dự án chưa hoàn thành, chưa hủy và chưa có BOQ hợp đồng. Hợp đồng loại khác ký bình thường và không chuyển BOQ; PM hoặc BGĐ chuyển tay khi cần. Bản BOQ dự thầu còn chờ duyệt không ngăn việc chuyển: hệ thống chuyển bản đã duyệt mới nhất. Việc chuyển MUST giữ nguyên file và dòng, MUST gắn hợp đồng vừa ký, MUST nằm trong cùng giao dịch với việc ký, và MUST diễn ra một lần mỗi dự án (issue #658 B8, quyết định của chủ sở hữu ngày 15/12/2026). Máy chủ MUST chỉ dựa vào quyền, không dựa vào mã vai trò hay phòng ban (Nguyên tắc X).
  - Ký khi dự án chưa có BOQ dự thầu đã duyệt, hoặc BOQ dự thầu được duyệt sau khi ký: hợp đồng vẫn ký được và không chuyển gì; người có quyền bấm Chuyển thành BOQ hợp đồng sau. Nút Chuyển thành BOQ hợp đồng ở trang Dự án vẫn giữ, cùng quyền như hiện nay.
  - Người chuyển hợp đồng sang Đã ký là người kích hoạt việc chuyển BOQ và được ghi nhận; quyền ký hợp đồng là đủ, không thêm quyền mới.
  - Mặc định (không hỏi): trạng thái dự án không đổi sau khi ký; nhãn "Chưa có hợp đồng (BOQ dự thầu)" và dòng giải thích BOQ gốc trong `boq-workbook.json` sửa lại cho khớp, đủ bốn ngôn ngữ.
- **FR-003** (Implemented): Upload BOQ MUST kiểm tra trước khi lưu và MUST NOT ghi gì khi chỉ kiểm tra. Mỗi lần upload MUST tạo phiên bản mới và giữ bản cũ.
- **FR-004** (Implemented): Hệ thống MUST chỉ đọc các mẫu BOQ cố định: nhà xưởng GNF, xây dựng và ME và PCCC, trọn gói thiết kế xin phép thi công, CSA 3 Bill, PCCC căn hộ dịch vụ, thiết kế và xin phép. Đơn giá lưu MUST là tổng các cột đơn giá thành phần.
- **FR-004a** (Implemented): Khi đọc BOQ theo một mẫu cố định (FR-004), hệ thống MUST đọc được file mà khách đã xoá sheet, cột hoặc dòng của mẫu; phần bị xoá là tuỳ chọn và MUST NOT chặn upload (issue #576, quyết định của chủ sở hữu ngày 07/12/2026). Áp dụng cho cả sáu mẫu và giữ quy tắc dòng riêng của từng mẫu (dòng đo bóc, hạng mục không STT, nhiều cột đơn giá).
  - Sheet của mẫu không có trong file: bỏ qua sheet đó. Dòng tổng bị xoá: bỏ qua đối chiếu tổng của sheet đó. Cột không bắt buộc bị xoá (STT ở mẫu không dùng STT, đơn vị, quy cách, xuất xứ, kích thước, đo bóc): các ô của cột đó coi như để trống. Dòng bị xoá phía trên tiêu đề cột: hệ thống tìm dòng tiêu đề theo nội dung tiêu đề của mẫu. Hệ thống tìm từng cột theo tiêu đề của chính file mẫu, theo đúng thứ tự cột.
  - Cột bắt buộc: tên hạng mục, khối lượng, mọi cột đơn giá, thành tiền, và STT ở mẫu nhận hạng mục bằng STT. Sheet thiếu hoặc đổi tên một cột bắt buộc không được đọc. Đơn giá, thành tiền và đối chiếu tiền giữ như FR-004.
  - Lỗi ô không chặn upload, chỉ thành thông báo phải xác nhận (quyết định của chủ sở hữu ngày 08/12/2026):
    - Ô khối lượng không đọc được (số âm, chữ, công thức lỗi hoặc chưa tính, số quá lớn): dòng đó không được lưu.
    - Ô đơn giá hoặc thành tiền không đọc được: dòng được lưu là chưa có giá, thành tiền 0, nên BOQ chưa gửi duyệt được.
    - Ô chữ (STT, tên hạng mục, ĐVT, quy cách) có công thức lỗi: để trống. Tên hạng mục, ĐVT hoặc quy cách quá độ dài cũng để trống; quy cách quá dài không làm mất tên.
    - Danh sách thông báo và nhật ký giữ tối đa 200 ô lỗi; màn hình vẫn hiện tổng số.
    - Dòng bị để trống tên vẫn gửi duyệt được; chỉ thiếu đơn giá mới chặn gửi duyệt (quyết định ngày 08/12/2026).
    - Ô tổng sheet không đọc được: không đối chiếu tổng và nêu trong thông báo.
  - Vẫn là lỗi chặn: thành tiền lệch khối lượng nhân đơn giá, tổng lệch, khối lượng trên dòng không có STT, hạng mục thiếu tên hoặc thiếu thành tiền, file không còn hạng mục nào.
  - Hệ thống MUST cho người upload biết phần nào của mẫu không có trong file (sheet, cột mà hệ thống đọc, dòng tổng) và sheet nào không được đọc, trước khi lưu. Người upload MUST tích xác nhận đã đọc thông báo; server MUST từ chối lưu khi file có thông báo mà chưa được xác nhận (quyết định ngày 08/12/2026). File khớp mẫu hoàn toàn không cần xác nhận. Các thông báo đã xác nhận MUST được ghi vào nhật ký hệ thống (audit log) của lần upload, cùng người upload.
  - Dòng hạng mục thêm vào giữa các dòng của mẫu được đọc như mọi dòng hạng mục (họp 12/12/2026, issue #641). Dòng thêm MUST có STT là số nguyên như dòng của mẫu và tổng sheet của file MUST cộng cả dòng đó; nếu không, lỗi tổng lệch chặn upload như trước. Có test (`Parse_ItemRowAddedBetweenTemplateRows_IsReadAndCountedInTheTotal`). `Open decision` (chủ sản phẩm): thêm cột, và STT dạng thập phân như "1.1" ở dòng thêm; hiện cả hai chưa được đọc.
  - Thêm sheet mới vào mẫu không được hỗ trợ (quyết định ngày 07/12/2026): sheet lạ bị bỏ qua và được nêu trong thông báo, cột thêm không được đọc. Mẫu BOQ khác thuộc FR-004b.
- **FR-004b** (Implemented): Hệ thống MUST cho upload BOQ theo **Mẫu BOQ khác** ở cả trang Dự án (BOQ hợp đồng) và gói giá đầu vào (issue #575, quyết định ngày 07/12/2026 và 09/12/2026).
  - File MUST là .xlsx trong giới hạn dung lượng chung. Hệ thống MUST NOT đọc dòng nào trong file; MUST từ chối file có macro, và MUST nhận file có liên kết ngoài hoặc kết nối dữ liệu.
  - Người upload MAY nhập tổng giá trị; khi có nhập, MUST lớn hơn 0. Khi bỏ trống, màn hình MUST nhắc và cho chọn vẫn lưu; MUST NOT chặn.
  - Phiên bản tạo ra MUST không có dòng hạng mục, tổng bằng số đã nhập, và MUST gửi duyệt, duyệt, chuyển thành BOQ hợp đồng như BOQ theo mẫu. Khi chưa nhập tổng, mọi nơi hiện tổng MUST ghi "Chưa nhập" thay vì 0.
  - BOQ Mẫu khác làm BOQ hợp đồng thì Dự án không có dòng BOQ cho yêu cầu vật tư, RFQ và cảnh báo vượt BOQ (chủ sở hữu chấp nhận ngày 08/12/2026). Cảnh báo đang mở MUST được đóng với lý do "BOQ hợp đồng đã duyệt mới nhất là Mẫu BOQ khác, không có dòng để đối chiếu", không ghi là hết vi phạm.
  - Phát sinh (VO) duyệt trên BOQ Mẫu khác MUST giữ file và cộng giá trị phát sinh vào tổng đã nhập, kể cả với nhiều VO liên tiếp. Nếu BOQ chưa nhập tổng, phiên bản sau VO hiện tổng bằng giá trị phát sinh (quyết định ngày 09/12/2026).
  - Báo giá BOQ đầu ra từ BOQ Mẫu khác MUST NOT bị chặn; Sales nhập tay tổng giá trị (spec 002 FR-009a, quyết định ngày 09/12/2026).
  - Gửi lại cùng file với cùng tổng trả về bản Nháp đã có; khác tổng thì tạo bản Nháp mới.
- **FR-005** (Implemented): Người duyệt BOQ và giá đầu vào MUST khác người lập và người gửi. BOQ dự thầu đã duyệt MUST hiển thị Đã duyệt (dự thầu) và MUST NOT là hạn mức.
- **FR-006** (Implemented): Báo giá nhà cung cấp MUST giữ tiền tệ, tỷ giá nhập tay sang VND, cước, chiết khấu, VAT, lịch sử sửa và có trạng thái Nháp, Chờ duyệt, Đã duyệt, Từ chối.
- **FR-007** (Implemented): RFQ MUST chỉ lấy dòng từ BOQ dự án đã duyệt; RFQ gắn gói thầu được lấy thêm bản BOQ dự thầu đã duyệt mới nhất để báo giá, nhưng MUST NOT trao thầu cho tới khi BOQ đó thành BOQ hợp đồng đã duyệt. RFQ MUST chỉ mời nhà cung cấp đang hoạt động, và cổng báo giá nhà cung cấp MUST dùng đường dẫn có hạn.
- **FR-008** (Implemented): Điểm đánh giá nhà cung cấp MUST chỉ để tham khảo. Chọn bên điểm thấp hơn MUST có lý do. Trao thầu MUST chặn phân bổ thiếu hoặc vượt nhu cầu và MUST tạo hợp đồng đầu vào Nháp cho mỗi nhà cung cấp. Khi dưới 3 nhà cung cấp mời, đang hoạt động, có báo giá chưa rút và chưa hết hạn, trao thầu MUST có loại lý do, giải trình tối thiểu 3 ký tự và 1 đến 20 tài liệu Cung ứng chưa gắn; server tự đếm, lý do này tách khỏi lý do chọn bên điểm thấp hơn. Cột mới `FewQuotesReasonType` và `FewQuotesExplanation` có migration `AddRfqFewQuotesJustification`; trao thầu cũ giữ nguyên lịch sử. Thông báo từ chối nêu số nhà cung cấp tính được, số cần có và việc cần làm tiếp, mã `RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED`. Tài liệu giải trình không hợp lệ (dự án khác, đã xóa, đã gắn RFQ khác, trùng hoặc quá 20) trả `RFQ_DOCUMENTS_INVALID`. Từ 3 nhà cung cấp, server bỏ qua ba trường này và không lưu. Ngưỡng 3 và hai loại lý do cố định theo QT-09 và issue #523, không phải giá trị ADMIN cấu hình: đây là ngoại lệ của hiến pháp Principle III, vì chưa có yêu cầu cho ADMIN chỉnh. Mọi chữ mới của tính năng có đủ tiếng Việt, Anh, Trung, Nhật.
- **FR-009** (Implemented): Yêu cầu vật tư MUST có trạng thái Nháp, Đã trình, Đã duyệt, Từ chối, Đáp ứng một phần, Đã đáp ứng, Đã huỷ. Hạn mức A MUST đọc từ **Cài đặt, Hạn mức duyệt yêu cầu vật tư (A)** và MUST ghi vào yêu cầu lúc trình (hiến pháp, Principle III).
- **FR-010** (Implemented): Giá trị yêu cầu MUST bằng khối lượng nhân đơn giá BOQ, cộng các dòng trước VAT. Người duyệt MUST là PM của dự án hoặc BGĐ. Yêu cầu vượt hạn mức A MUST chỉ người có quyền `approval.material-requests.over-limit` duyệt (mặc định BGĐ, `010-platform-admin-site` FR-024).
- **FR-011** (Implemented): Phiếu kho MUST có Nháp, Đã ghi sổ, Đã đảo. Ghi sổ MUST khóa phiếu. Đảo MUST có lý do và MUST NOT làm tồn kho âm. Phiếu xuất MUST giữ người nhận và mã hạng mục.
- **FR-012** (Implemented): Cảnh báo vật tư MUST gồm Xuất vượt BOQ và Thiếu vật tư, tự cập nhật sau duyệt BOQ, duyệt hoặc hủy yêu cầu, ghi sổ hoặc đảo phiếu kho, và tự đóng hoặc mở lại theo dữ liệu nguồn.
- **FR-013** (Implemented): Nhận IFC phía Cung ứng MUST chỉ gồm nhận, xem, xác nhận. Xác nhận MUST NOT tạo mua sắm. Người nhận mất quyền hoặc rời dự án MUST mất quyền xem.
- **FR-014** (Implemented): Xóa nhà cung cấp MUST theo quy trình xóa vĩnh viễn aggregate (hiến pháp, Hard delete) và bị chặn khi còn hợp đồng, đánh giá, đề nghị thanh toán, tệp dùng chung.
- **FR-015** (Implemented): Nhà cung cấp MUST có ít nhất một số điện thoại hoặc email hợp lệ, theo `ContactValidation` dùng chung (hiến pháp, Validation).
- **FR-016** (Target): Hệ thống SHOULD hỗ trợ BOQ kế hoạch do CM lập, BOQ thực tế do BCH lập, và so sánh ba bản. Mỗi sheet là một hạng mục, sheet tổng cộng từ các sheet con.
- **FR-017** (Implemented): BOQ có bố cục tuỳ ý MUST được nhận mà không đoán cột. Chủ sở hữu chọn cách đơn giản ngày 07/12/2026: sáu mẫu cố định đọc dòng (FR-004, FR-004a), mọi file khác lưu theo Mẫu BOQ khác, không đọc dòng (FR-004b). Trình nhập nhiều sheet tự nhận cột nằm ngoài phạm vi.
- **FR-018** (Partial): Chọn nhà cung cấp và hợp đồng mua vào MUST qua Trưởng bộ phận Cung ứng kiểm tra, PM duyệt nếu không quá hạn mức A, Ban giám đốc nếu quá A (PRD v2 mục 4, QT-09 bước 3). Đã giao: hợp đồng mua vào (`002-crm-sales` FR-024). Khoảng trống: trao thầu vẫn chỉ Ban giám đốc.
- **FR-019** (Partial): Mức dùng của mỗi dòng BOQ MUST bằng (khối lượng MR đã duyệt cộng MR đang chờ duyệt) chia BOQ hiện hành; BOQ hiện hành là BOQ hợp đồng cộng VO đã duyệt (câu 9). Từ 85% (Vàng): cảnh báo trên MR và dòng BOQ cho CHT, QS. Từ 95% (Cam): thêm yêu cầu QS ghi dự báo khối lượng còn cần, báo thêm PM, Mua hàng. Trên 100% (Đỏ): chặn phần MR vượt cho đến khi VO được duyệt, phần trong BOQ vẫn duyệt, báo thêm Phòng CM. Hệ thống MUST NOT chặn việc ghi nhận khối lượng thực tế (câu 10). Không mức nào thêm bước duyệt.
  - Đã giao: `BoqLimitRules` xếp mức Vàng từ 85%, Cam từ 95%, Đỏ từ 100%; mức dùng gộp qua các phiên bản BOQ của cùng mục (`BoqLineage`). Màn yêu cầu nguồn lực của BCH hiện mức (`ConstructionOperationsService`, tính MR đã gửi hoặc đã duyệt cộng yêu cầu BCH chờ CM). Phần vượt hạn mức còn lại bị chặn ở yêu cầu BCH và ở MR của Cung ứng.
  - Khoảng trống: Đỏ đặt từ 100% thay vì trên 100%, và chỉ khối lượng vượt phần còn lại mới bị chặn. Kiểm tra chặn ở MR của Cung ứng (`ProcurementService`) chỉ cộng MR đã duyệt, đã nhận một phần, đã nhận đủ, không cộng MR đang chờ duyệt. Chưa hiện mức trên MR của Cung ứng và trên dòng BOQ. Chưa có thông báo theo mức và bước QS ghi dự báo ở mức Cam.
- **FR-020** (Open decision): Ngưỡng 85% và 95% đang là hằng số trong `BoqLimitRules`. Hiến pháp Principle III yêu cầu giá trị ADMIN cấu hình được không viết cứng; câu 9 không nói ngưỡng có cấu hình được hay không. Cần quyết định giữ hằng số hay đưa vào cài đặt. Chủ sở hữu quyết định: chủ sản phẩm.

- **FR-021** (Implemented): Máy MUST có mã duy nhất không phân biệt hoa thường (2 đến 30 ký tự sau khi bỏ khoảng trắng hai đầu), tên (đến 200 ký tự), loại (Máy thi công, Thiết bị trắc đạc, Công cụ dụng cụ), số máy (tùy chọn, đến 100 ký tự), ngày mua (tùy chọn, không ở tương lai), tình trạng (ghi chú, đến 500 ký tự), nơi đang giữ (Kho công ty hoặc một dự án chưa hoàn thành, chưa hủy), người giữ (nhân viên đang hoạt động, không gồm tài khoản website), chu kỳ bảo trì hoặc hiệu chuẩn (số tháng nguyên 1 đến 120, tùy chọn) và hạn kế tiếp. Chu kỳ và hạn MUST có cùng lúc hoặc cùng không có. Thiết bị trắc đạc dùng hiệu chuẩn, hai loại kia dùng bảo trì. Sửa lý lịch MUST NOT đổi nơi giữ (chỉ phiếu điều chuyển đổi), được đổi người giữ, MUST NOT đổi loại khi máy còn phiếu sửa chữa hoặc hiệu chuẩn chưa xong, và MUST NOT áp dụng cho máy đã ngừng dùng.
- **FR-022** (Implemented): Máy MUST có trạng thái Đang dùng, Đang sửa hoặc hiệu chuẩn, Ngừng dùng. Máy ngừng dùng MUST NOT bị xóa, MUST giữ lịch sử, MUST NOT nhận phiếu mới hay nhắc hạn, và MUST được chuyển sang Ngừng dùng chỉ khi không còn phiếu điều chuyển hay phiếu sửa chữa đang mở. Người có quyền quản lý MUST dùng lại được máy đã ngừng.
- **FR-023** (Implemented): Danh sách máy MUST lọc được theo nơi giữ (Kho công ty hoặc dự án), loại, trạng thái, máy quá hạn bảo trì hoặc hiệu chuẩn, và tìm theo mã, tên, số máy. Danh sách MUST hiện nơi giữ, người giữ, hạn kế tiếp và phiếu đang mở. Thiết bị trắc đạc quá hạn hiệu chuẩn MUST hiện cảnh báo nhìn thấy ngay, không chỉ bằng màu.
- **FR-024** (Implemented): Phiếu điều chuyển (BB-09) MUST do người có quyền điều chuyển lập, đi từ nơi máy đang ở sang một nơi khác, kèm người xác nhận chọn từ những người đang hoạt động có quyền xác nhận và quyền xem, không phải người lập (hiến pháp Principle X). Mỗi máy MUST chỉ có một phiếu Chờ xác nhận. Máy đang sửa hoặc hiệu chuẩn, đã ngừng dùng, hoặc còn phiếu sửa chữa hay hiệu chuẩn chưa xong MUST NOT điều chuyển được.
- **FR-025** (Implemented): Vị trí máy MUST chỉ đổi khi người được chọn xác nhận phiếu và ghi tình trạng (bắt buộc, đến 500 ký tự). Khi đó server MUST đổi nơi giữ, đặt người xác nhận làm người giữ, cập nhật tình trạng và báo người lập. Lúc xác nhận server MUST kiểm lại người xác nhận còn hoạt động và còn quyền xác nhận, và nơi nhận còn là kho công ty hoặc dự án chưa hoàn thành, chưa hủy. Người được ủy quyền đang hiệu lực của người được chọn MUST xác nhận thay được (Ủy quyền duyệt); người được chọn vẫn là người giữ máy, lần duyệt thay được ghi lại, và người lập phiếu không được xác nhận thay. Quyền xác nhận nhận máy MUST tính là quyền duyệt khi xét người nhận ủy quyền. Phiếu chờ MUST hiện trong Chờ tôi duyệt. Người lập hoặc người có quyền quản lý MUST hủy được phiếu Chờ xác nhận, và máy ở nguyên chỗ cũ. Thông báo: người được chọn nhận thông báo khi phiếu được lập hoặc bị hủy; người lập nhận thông báo khi phiếu được xác nhận. Hai người cùng lập phiếu cho một máy cùng lúc: chỉ mục duy nhất của phiếu chờ giữ lại một phiếu.
- **FR-026** (Implemented): Phiếu sửa chữa hoặc hiệu chuẩn (PH-13) MUST do người có quyền lập phiếu tạo, có lý do hoặc mô tả (bắt buộc, đến 1,000 ký tự) và trạng thái Mới, Đang xử lý, Đã xong, Đã hủy. Phiếu MUST chỉ lập được cho máy đang dùng, không có phiếu điều chuyển đang chờ và không có phiếu khác chưa xong. Người có quyền xử lý, không phải người lập, MUST nhận xử lý được phiếu Mới; khi đó máy MUST chuyển sang Đang sửa hoặc hiệu chuẩn. Người lập MUST xác nhận xong và ghi tình trạng, khi đó máy về Đang dùng; phiếu hiệu chuẩn xong MUST ghi lần hiệu chuẩn và tính hạn kế tiếp. Người lập hoặc người có quyền quản lý MUST hủy được phiếu chưa xong. Màn hình MUST hỏi lại trước khi hủy phiếu điều chuyển hoặc phiếu sửa chữa; hủy phiếu đang xử lý đưa máy về Đang dùng. Phiếu hiệu chuẩn MUST chỉ lập được cho thiết bị trắc đạc. Thông báo: mọi người có quyền xử lý, trừ người lập, nhận thông báo khi phiếu được lập; người lập nhận thông báo khi phiếu có người nhận xử lý; người xử lý nhận thông báo khi phiếu xong hoặc bị hủy khi đã nhận xử lý. Phiếu sửa chữa xong không ghi lần bảo trì và không đổi hạn; phiếu hiệu chuẩn xong ghi lần hiệu chuẩn vào ngày hôm nay theo giờ hiển thị của hệ thống.
- **FR-027** (Implemented): Người có quyền quản lý MUST ghi được lần bảo trì hoặc hiệu chuẩn xong (ngày không ở tương lai, ghi chú tùy chọn). Với máy có chu kỳ, hạn kế tiếp MUST bằng ngày xong cộng chu kỳ (cộng tháng theo lịch; tháng đích ngắn hơn thì lấy ngày cuối tháng đích, ví dụ 31/01 cộng 1 tháng là 28/02); lần ghi có ngày sớm hơn một lần đã ghi MUST được lưu vào lịch sử nhưng MUST NOT kéo hạn kế tiếp lùi lại. Khi máy chưa có lần ghi nào, hạn kế tiếp MUST là ngày muộn hơn giữa hạn đã nhập lúc đăng ký và ngày xong cộng chu kỳ. Hệ thống MUST giữ mọi lần ghi và mọi phiếu, không sửa lại lịch sử.
- **FR-028** (Implemented): Hệ thống MUST báo người giữ máy và mọi người có quyền xử lý khi máy còn không quá số ngày báo trước tới hạn và khi quá hạn, mỗi loại một thông báo cho mỗi hạn. Khi chưa có ai để báo, hệ thống MUST NOT coi là đã nhắc. Quá hạn nghĩa là sau ngày hạn; đúng ngày hạn máy còn là sắp đến hạn. Việc nhắc chạy trong tiến trình nền mỗi 5 phút. Đổi hạn sang ngày chưa nhắc mở lại nhắc; đổi riêng chu kỳ có hiệu lực từ lần ghi xong kế tiếp. Số ngày báo trước MUST là cài đặt ADMIN ở **Cài đặt**, mặc định 7, số nguyên từ 1 đến 365, không viết cứng (hiến pháp Principle III). Mọi chức năng MUST đi qua quyền `proc.equipment.view`, `.manage`, `.transfer`, `.confirm`, `.request`, `.handle`; không kiểm tra vai trò hay phòng ban. Mặc định: Thủ kho có đủ sáu quyền trừ `.handle`; Cung ứng có `.view`, `.manage`, `.handle`; Chỉ huy trưởng có `.view`, `.confirm`, `.request`; PM có `.view`; Trưởng bộ phận Cung ứng có `.view`, `.manage`, `.handle`. Quản trị viên và Super Admin giữ mọi quyền theo cấu hình mặc định của hệ thống, nên cũng nhận thông báo của người xử lý.
- **FR-029** (Implemented): Lý lịch máy MUST giữ được tài liệu đính kèm như giấy kiểm định, hướng dẫn dùng máy và ảnh máy. Người có quyền xem máy mở và tải được tài liệu; người có quyền quản lý máy thêm và xóa tài liệu. Tệp nhận PDF, Word, Excel, ảnh PNG và JPG, mỗi tệp tối đa 20 MB (giới hạn kỹ thuật của dịch vụ lưu tệp tài liệu nghiệp vụ), tên tệp 1 đến 255 ký tự. Máy đã ngừng dùng vẫn cho xem và tải tài liệu nhưng MUST NOT thêm hoặc xóa tài liệu. Xóa tài liệu MUST xóa tệp trên máy chủ trước; nếu không dọn được thì tài liệu còn nguyên và người dùng được báo thử lại. Giả định chờ chủ sản phẩm xác nhận: không phân loại tài liệu, không giới hạn số tệp mỗi máy.
- **FR-030** (Implemented): Trang chi tiết BOQ MUST chia dòng thành sub-tab khi các dòng thuộc từ hai nhóm trở lên, trong đó mỗi tên sheet ghi trên dòng (khớp đúng từng ký tự) là một nhóm và các dòng không ghi tên sheet là nhóm Khác. Không phụ thuộc có file Excel gốc hay không. Thứ tự tab: các sheet theo thứ tự sheet của revision, sheet chỉ có trên dòng theo lần xuất hiện đầu, rồi Khác, rồi Tất cả; mở sẵn ở tab sheet đầu tiên. Khi mọi dòng thuộc một nhóm, trang MUST giữ bảng đơn như hiện nay. Áp dụng cho BOQ dự thầu, hợp đồng và dự án vì cùng một trang.
- **FR-031** (Implemented): Mỗi tab MUST hiện số hạng mục, số dòng thiếu đơn giá (`priceMissing`) và tổng thành tiền tính từ các dòng của nhóm; nhãn tab MUST nêu số dòng thiếu đơn giá bằng chữ. Dải tab MUST cuộn ngang được ở 390px. Ở màn hình rộng, bảng của một tab MUST cuộn trong khung riêng với tiêu đề cột cố định. Khi đã có tab, trang MUST bỏ lưới thẻ tóm tắt từng sheet (nay nằm ở các tab) và giữ tên file gốc cùng nút tải file.
- **FR-032** (Implemented): Đổi sub-tab MUST chỉ đổi cách xem. Tổng ở đầu trang, quyền xem, duyệt, upload, tải file gốc và mọi quy tắc BOQ khác giữ nguyên; nhãn tab và tiêu đề có bản dịch vi, en, zh, ja. Cùng giao diện xem dòng (tab theo sheet, ô tìm theo mã hoặc mô tả, dòng chưa có đơn giá ghi bằng chữ) cũng mở ngay trong mục BOQ dự án của trang dự án qua nút Các dòng, tải khi bấm. Phiên bản chưa có dòng nào (ví dụ chỉ lưu file BOQ) hiện lời giải thích thay cho ô tìm và bảng rỗng.

### Key Entities

- **Vendor**: nhà cung cấp hoặc thầu phụ, loại, liên hệ, hồ sơ năng lực, đánh giá.
- **ProjectBoqWorkbook, BoqTemplate, BOQ version**: workbook theo phiên bản, mẫu, sheet, dòng, trạng thái duyệt.
- **Input price quote**: báo giá nhà cung cấp làm giá đầu vào, gắn nhóm công việc Cung ứng.
- **Rfq, RfqQuote, Award**: RFQ, báo giá của nhà cung cấp, bảng so sánh, phân bổ trao thầu.
- **MaterialRequest**: yêu cầu vật tư với hạn mức A đã ghi.
- **Warehouse transaction, stock**: phiếu nhập, xuất, tồn kho.
- **MaterialAlert**: cảnh báo vật tư với người được giao, hành động, thời hạn.
- **IFC receipt**: nhận và xác nhận IFC phía Cung ứng.
- **Equipment**: máy hoặc thiết bị với lý lịch, nơi giữ, người giữ, chu kỳ và hạn bảo trì hoặc hiệu chuẩn.
- **EquipmentTransfer, EquipmentServiceRequest, EquipmentServiceLog**: phiếu điều chuyển, phiếu sửa chữa hoặc hiệu chuẩn, và dòng ghi bảo trì xong của máy.

## Success Criteria

### Measurable Outcomes

- **SC-001**: 0 yêu cầu vật tư được duyệt bởi người yêu cầu, Cung ứng hoặc Admin.
- **SC-002**: 0 MR hoặc phiếu kho dùng BOQ dự thầu làm hạn mức, và 0 RFQ trao thầu từ BOQ dự thầu chưa thành BOQ hợp đồng.
- **SC-003**: 0 phiếu kho khiến tồn kho âm.
- **SC-004**: Mỗi cảnh báo vật tư truy được về chứng từ nguồn, người được giao và lịch sử.
- **SC-005**: Mỗi phiên bản BOQ tải lại được đúng file đã upload.
- **SC-006**: Với cả sáu mẫu cố định, file bị xoá một cột không bắt buộc, một sheet hạng mục hoặc dòng tổng đều upload được, và số hạng mục, tổng tiền khớp với phần còn lại của file.
- **SC-007**: 0 số âm, chữ trong ô số hoặc kết quả công thức lỗi trở thành khối lượng, đơn giá hoặc thành tiền được lưu.
- **SC-008**: 0 RFQ trao thầu được với dưới 3 nhà cung cấp mà thiếu loại lý do, giải trình hoặc tài liệu, kể cả qua API. 100% RFQ có từ 3 nhà cung cấp vẫn trao thầu như trước. 0 tài liệu giải trình hiện trên cổng nhà cung cấp. Người phát hành thấy cảnh báo trước khi phát hành trong 100% RFQ mời dưới 3 nhà cung cấp.
- **SC-009**: 0 máy đổi nơi giữ trước khi người nhận xác nhận, 0 máy có hai phiếu điều chuyển cùng chờ, 0 máy đang sửa điều chuyển được, kể cả qua API. 100% máy có chu kỳ có hạn kế tiếp bằng ngày xong cộng chu kỳ sau khi ghi bảo trì.
- **SC-010**: Với BOQ nhiều sheet, người xem tới được một hạng mục bất kỳ bằng một lần chọn tab và cuộn trong khung của nhóm đó; tổng thành tiền của các tab sheet và tab Khác bằng tổng thành tiền các dòng; 0 dòng bị mất khi đổi tab. Ở 390px không có cuộn ngang của cả trang.

## Assumptions

- Hạn mức A do Admin đặt ở Cài đặt. Hạn mức vật tư và hạn mức B của VO (`007-finance`) là hai cấu hình riêng.
- BOQ trên web chỉ đọc. Mọi sửa đổi đi qua file Excel và phiên bản mới.
- Người trao thầu có quyền `proc.rfqs.award`, không đổi. Hai loại lý do dưới 3 báo giá (nhà cung cấp độc quyền, lý do khác) theo issue #523; Phòng Cung ứng chưa xác nhận có cần thêm loại. Tài liệu giải trình chọn từ tài liệu Cung ứng chưa gắn của dự án; người không có quyền tải lên nhờ Cung ứng tải lên trước. "Báo giá còn hiệu lực" dùng định nghĩa hiện có của trao thầu: chưa rút, chưa quá hạn. Danh sách nhà cung cấp được duyệt hiện là các nhà cung cấp đang hoạt động; cách quản lý danh sách này nằm ngoài lượt này.
- **Open decision**: Câu 12 (19/11) xếp vật tư, thiết bị và nhân công vào cùng luồng MR (CHT kiểm tra, PM hoặc Ban giám đốc theo hạn mức A). Code cho máy và nhân công qua Phòng CM duyệt rồi chuyển Cung ứng, không qua hạn mức A (`005-construction` FR-012). Chủ sở hữu quyết định: Ban giám đốc NICON.

## Yêu cầu khách hàng chưa giao (Target)

Nguồn: PRD v2 và `Gop_y_lap_trinh_v2` trong `docs/Nicon/MoMs/2026-11-19/`, họp 31/10/2026. Đây là yêu cầu của khách, không phải hành vi đã giao.

- **Target**: Hỏi giá ít nhất 3 nhà cung cấp trong danh sách được duyệt (M-11, QT-09). Phần đếm báo giá, loại lý do và tài liệu khi dưới 3 đã giao (FR-008). Danh sách nhà cung cấp được duyệt chưa có.
- **Target**: MR nộp trước ít nhất 1 tuần (QT-05 bước 6).
- **Target**: Đánh giá nhà cung cấp mỗi quý và sau mỗi dự án theo 5 nhóm tiêu chí, thang 1 đến 10 (BB-10). Mỗi nhóm hàng chính có ít nhất 3 nhà cung cấp.
- **Target**: Tab Hợp đồng ở Cung ứng cho hợp đồng với nhà cung cấp, từ báo giá đến quản lý hợp đồng (họp 31/10/2026).
- Quy tắc BOQ từ họp 31/10/2026: mỗi dự án một BOQ gốc; dự thầu thì là BOQ dự thầu, trúng thì thành BOQ hợp đồng, không tạo file mới. Phải hiện đủ mọi sheet. Khối lượng và đơn giá phải liên kết được với module khác. Cách nhập (web hay upload) chưa chốt (**Open decision**).
- Hạn mức A do Ban giám đốc chưa chốt (việc N-06); hiện là tham số cấu hình.

## Bằng chứng từ workbook BOQ của khách

Nguồn: sáu workbook trong `docs/Nicon/BOQ/`. Đây là bằng chứng khám phá, không phải một schema được duyệt (hiến pháp, Customer evidence).

- Số sheet và cách đặt tên khác nhau theo công trình: GNF có 23 sheet (bìa, tổng hợp, từng nhà, từng hạng mục hạ tầng, từng hệ cơ điện); trọn gói có 33 sheet (bìa, tổng, tóm tắt, thiết kế và xin phép, chuẩn bị, từng nhà, điện, HVAC, danh mục vật tư); CSA có 17 sheet (3 Bill, bảng đơn giá, vật tư); các file còn lại gồm 1 đến 18 sheet.
- Sheet tổng hợp có chi phí trực tiếp (xây dựng, hạ tầng, cơ điện) và chi phí gián tiếp theo tỷ lệ (bảo hiểm và bảo lãnh 1%, chi phí công trường 3%, quản lý phí 2%, tổng 6%), tiền VND và USD với tỷ giá nhập tay, nhãn song ngữ Anh và Việt, đơn vị "Lot" cho từng hạng mục.
- Ghi chú trên dòng có thể mang điều kiện kỹ thuật (ví dụ cấp xưởng và hạng sản xuất phục vụ PCCC). Công thức, ô gộp và sheet bìa phổ biến.
- Hệ quả: import cố định theo mẫu (user guide 3.0.2) chưa phủ các layout này; trình nhập nhiều sheet tổng quát vẫn là **Target** (xem user guide 3.5). Họp 31/10/2026: phải hiện đủ mọi sheet; khối lượng và đơn giá phải liên kết được với module khác.

## Liên kết

- Module liên quan: `001-projects` (nhóm công việc yêu cầu giá đầu vào), `002-crm-sales` (báo giá), `003-design` (IFC), `005-construction`, `007-finance`, `009-reports-kpi`.
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 10 và 11.
