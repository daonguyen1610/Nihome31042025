# Module Specification: Thiết kế (Hồ Sơ Thiết Kế)

**Module**: 003-design (module spec sống, không phải feature spec)

**Cập nhật**: 2027-01-01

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
| Đóng hồ sơ kèm lý do | Implemented | Bản ghi con không xóa được, chỉ Hủy kèm lý do (N-03) |
| Xem 3D trực tiếp, video walkthrough, ghi chú trên bản vẽ, xuất gói IFC, xem DWG trực tiếp | Target | |
| Phát hành IFC qua Chủ nhiệm kiểm tra và PM duyệt (KTS lập, Chủ nhiệm kiểm tra, PM duyệt) | Implemented | Issue #511 (M-05, việc con của #516); xem FR-018, FR-021 đến FR-030 và User Story 7 đến 9. Đã giao ở server: luồng bước, gửi, duyệt, trả lại, rút, khóa gói đang chờ, phiếu trong Chờ tôi duyệt, duyệt thay, tải bản vẽ cho người duyệt, nhắc quá hạn, luật lưu luồng, xóa lịch sử cùng gói. Migration `AddIfcReleaseApproval` (cột `ifc_releases.ApprovalStepsJson`, `ApprovalStepIndex`, `SubmittedByUserId`, `SubmittedAt` và bảng `ifc_release_decisions`) đã chạy; test tích hợp qua HTTP đạt. Không còn đường phát hành một bước. Bảy quyết định đã chốt ngày 05/12/2026 nằm ở mục Clarifications |
| Lập Rev mới cho bản vẽ đã phát hành IFC, bản cũ tự Hết hiệu lực ở công trường | Implemented | Issue #512 (M-05); xem FR-031 đến FR-037 và User Story 10. Đã giao: endpoint lập Rev, một Rev đang làm, bản cũ giữ hiệu lực, tự Hết hiệu lực và thông báo khi Rev phát hành, nhãn và nút chuyển ở công việc thi công, giao diện. Test tích hợp qua HTTP đạt; E2E trình duyệt cần Google Drive nối sẵn nên tự bỏ qua khi thiếu |
| Hủy thay cho xóa hồ sơ (Hủy có lý do khi còn là bản nháp chưa trình nội bộ; đã trình nội bộ thì trả lại và sửa thành Rev mới; đã trình khách chỉ thay bằng Rev mới) | Implemented | Đã trả lời 19/11 (câu 7), việc N-03, issue #615 (K2); xem FR-019 |
| Menu, tải tệp, tạo hồ sơ, Tổng quan và hoàn thành giai đoạn | Implemented | Issue #956, FR-054 đến FR-060. Cần áp dụng migration cho FR-058. |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ User Story 2 đến 9 và FR-010 đến FR-030. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Ba giai đoạn thiết kế đến IFC

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Tạo hồ sơ Ý tưởng"] --> B["Chọn phương án và Rev mới nhất"]
  B -->|"Khách đồng ý, TK-M03 đã ký<br/>và đồng bộ"| C["Chốt một phương án, mở Cơ sở"]
  C -->|"Ba bộ môn có tệp đã duyệt,<br/>khách đồng ý kèm BB-02"| D["Mở Chi tiết"]
  D -->|"Khách đồng ý bộ bản vẽ đủ điều kiện,<br/>BB-02 đã ký và đồng bộ"| P["Gửi gói IFC qua luồng duyệt riêng"]
  B -->|"Yêu cầu sửa hoặc từ chối"| R["Ghi quyết định, lập Rev Ý tưởng mới"]
  R --> B
  C -->|"Yêu cầu sửa hoặc từ chối"| K["Giữ giai đoạn để sửa"]
  D -->|"Yêu cầu sửa hoặc từ chối"| K
  P -->|"PM duyệt, kiểm lại<br/>điều kiện"| E["Phát hành IFC"]
  E --> F["Gửi IFC cho Cung ứng"]
  F --> G["Cung ứng xác nhận đã nhận"]
  E --> H["Thi công chỉ dùng IFC đã<br/>phát hành"]
```

`Implemented` (#956, FR-055, FR-058). Ở mỗi giai đoạn, mở Hoàn thành giai đoạn để kiểm bộ tệp và ghi quyết định khách. Khách đồng ý kèm TK-M03 thì chốt phương án và mở Cơ sở. Khách đồng ý kèm BB-02 cho đủ ba bộ môn Cơ sở thì mở Chi tiết. Ghi khách đồng ý với bộ bản vẽ Chi tiết và BB-02 thì vẫn ở Chi tiết, rồi gửi gói IFC qua luồng duyệt riêng. Khách yêu cầu sửa hoặc từ chối thì ghi lý do và giữ giai đoạn. Ở Ý tưởng, chọn phương án và Rev mới nhất. Khóa Rev đã trình và cho lập Rev mới theo FR-007. Ở Cơ sở và Chi tiết, duyệt bản ghi trên dòng trước khi chốt. Thay tệp sau duyệt có thể đưa bản về Đang thiết kế theo FR-058.

### Hủy bản ghi thiết kế kèm lý do

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  state "Bản nháp, chưa trình nội<br/>bộ" as Open
  state "Đã trình nội bộ" as Internal
  state "Đã trình khách hoặc đã<br/>phát hành" as Sent
  state "Đã hủy kèm lý do" as Cancelled
  [*] --> Open: Lập hồ sơ cơ sở,<br/>phương án ý tưởng, bản<br/>vẽ chi tiết hoặc gói<br/>IFC
  Open --> Cancelled: Người lập hoặc Chủ<br/>nhiệm Hủy kèm lý do
  Open --> Internal: Trình duyệt nội bộ
  Internal --> Open: Trả lại để sửa, không<br/>Hủy được
  Internal --> Sent: Trình khách hoặc phát<br/>hành
  Sent --> [*]: Chỉ thay bằng Rev mới,<br/>không Hủy được
  Cancelled --> [*]
```

Phương án ý tưởng đã hủy hiện trạng thái Loại bỏ. Gói IFC Hủy từ Nháp theo sơ đồ trên.

### Gói IFC: gửi duyệt và phát hành

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  state "Nháp" as Draft
  state "Chờ kiểm tra" as PendingCheck
  state "Chờ duyệt" as PendingApproval
  state "Đã phát hành" as Released
  state "Đã hủy" as Cancelled
  [*] --> Draft: Tạo gói
  Draft --> PendingCheck: Gửi duyệt, luồng còn<br/>bước sau bước đầu
  Draft --> PendingApproval: Gửi duyệt, luồng chỉ<br/>có một bước
  PendingCheck --> PendingCheck: Duyệt một bước, còn<br/>bước sau
  PendingCheck --> PendingApproval: Duyệt bước trước bước<br/>cuối
  PendingApproval --> Released: Người bước cuối duyệt,<br/>quyết định khách mới nhất<br/>vẫn đủ điều kiện
  PendingCheck --> Draft: Trả lại kèm lý do hoặc<br/>người lập rút
  PendingApproval --> Draft: Trả lại kèm lý do hoặc<br/>người lập rút
  Draft --> Cancelled: Hủy kèm lý do
  Released --> [*]
  Cancelled --> [*]
```

Người lập (người tạo gói hoặc người gửi gần nhất) gửi duyệt. Điều kiện phát hành kiểm lúc gửi và kiểm lại lúc duyệt bước cuối. Người lập chọn một người giữ quyền cho từng bước, và các bước duyệt lần lượt. Gói đang chờ khóa bản vẽ, nơi nhận, tên và ghi chú. Người lập không duyệt, và một người chỉ quyết định một bước của mỗi lần gửi. Gói Đã phát hành và Đã hủy không đổi trạng thái nữa. Sơ đồ vẽ hành vi đã giao.

Rev mới của bản vẽ đã phát hành (issue #512, `Implemented`, FR-031 đến FR-037):
```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Bản vẽ Đã phát hành Rev N,<br/>còn hiệu lực ở công trường"] -->|"Lập Rev mới: lý do và<br/>nội dung"| B["Rev N+1 Nháp, tệp riêng"]
  B --> C["Duyệt nội bộ"]
  C --> D["Đợt trình khách Thiết kế<br/>chi tiết mới, BB-02"]
  D --> E["Gói IFC: Chủ nhiệm kiểm<br/>tra, PM duyệt"]
  E -->|"Phát hành"| F["Rev N+1 Đã phát hành"]
  F --> G["Rev N Hết hiệu lực, thông<br/>báo, công việc hiện nhãn<br/>và nút chuyển"]
```
Bản Rev N giữ hiệu lực cho đến lúc Rev N+1 được phát hành. Mỗi bản vẽ chỉ có một Rev đang làm. Hồ sơ cũ ở giai đoạn Hoàn thành vẫn xem được lịch sử Rev. Lập Rev và duyệt bản vẽ chỉ ở Chi tiết. Khi duyệt Rev mới ở Chi tiết, xác nhận với khách theo FR-058 rồi gửi duyệt IFC riêng.

### Trình duyệt nội bộ và quyết định của khách

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Mở tab Trình duyệt khi cần góp ý"] --> B["Gửi đợt cho người nhận góp ý"]
  B --> C["Tổng hợp góp ý"]
  C --> K["Trình khách"]
  C --> H
  B -->|"Chưa trình khách"| H["Trả lại nội bộ kèm lý do"]
  K --> D{"Quyết định của khách"}
  D -->|"Đồng ý, bộ tệp còn khớp"| E["Ghi biên bản đã ký và đồng bộ"]
  D -->|"Yêu cầu sửa hoặc từ chối"| F["Ghi lý do và thông tin khách,<br/>giữ bộ tệp đã trình"]
  E --> G["Mở đợt thu đủ điều kiện"]
  E --> I["Chuyển giai đoạn nếu đủ điều kiện"]
  F --> J["Giữ giai đoạn, lập Rev mới ở Ý tưởng"]
  H --> L["Giữ góp ý, lập Rev mới ở Ý tưởng"]
```

Hồ sơ đã trình khách không Trả lại nội bộ được. Biên bản đã ký không tự lập đề nghị thanh toán.

`Implemented` (#956, FR-058 đến FR-060). Chọn tab Trình duyệt khi cần lấy góp ý nội bộ. Hoàn thành giai đoạn bị chặn nếu còn bất kỳ đợt nào ở Trình nội bộ, Sẵn sàng trình khách hoặc Đã trình khách trong giai đoạn đó. Đợt Nháp không chặn. Nếu đợt mới nhất ngoài Nháp có bộ tệp và biên bản hợp lệ theo FR-058, chỉ chuyển giai đoạn ở Ý tưởng hoặc Cơ sở. Lối cũ dùng cùng ô nhập thông tin khách và lý do. Ý kiến khách cũ và nút Trả lời nằm ở tab Trình duyệt. Ý kiến cũ chưa được trả lời vẫn chặn trình và chốt.

### Công việc thiết kế có người duyệt độc lập

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Giao việc: một người thực<br/>hiện, một người duyệt"] --> B["Người thực hiện bấm Hoàn<br/>thành"]
  B --> C["Chờ duyệt"]
  C -->|"Duyệt"| D["Đã duyệt"]
  C -->|"Trả lại"| E["Sửa rồi gửi lại"]
  E --> B
```

Công việc đang chờ duyệt hoặc đã duyệt không sửa được.

### Đóng hồ sơ

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Hồ sơ đang làm"] -->|"Trưởng bộ phận Thiết<br/>kế hoặc quản trị viên,<br/>kèm lý do"| B["Đã đóng: chỉ xem, không mở<br/>lại"]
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

**Kịch bản `Implemented` (#956, FR-056)**

1. Người có cả `design.projects.manage`, `crm.opportunities.manage` và quyền quản lý đội của Dự án (mặc định là ADMIN) chọn khách, tìm Dự án theo mã hoặc tên rồi tạo hồ sơ thứ hai trước khi có hợp đồng. Tên hồ sơ lấy theo Dự án và mã riêng phân biệt hai hồ sơ. Kinh doanh tạo từ Cơ hội với cùng bộ ô. Nếu Dự án đã có hồ sơ chưa hủy thì từ Cơ hội chỉ mở hồ sơ đó.
2. Chọn một hợp đồng hợp lệ sau Dự án thì Dự án vẫn giữ nguyên. Chọn hợp đồng trước thì form điền khách và Dự án theo hợp đồng.
3. Người quản lý đội của Dự án (Quản lý dự án, Chủ trì thiết kế của Dự án hoặc ADMIN) thêm một kỹ sư kết cấu và một kỹ sư MEP. Người không quản lý đội thì form không cho chọn người và nói ai thêm được ở tab Đội ngũ. Lưu xong, cả hai hiện ở tab Đội ngũ với quyền Xem, Tạo, Sửa và có lịch sử. Nếu một người ngừng hoạt động, xuất hiện hai lần hoặc đã là Chủ nhiệm hay Chủ trì trên form, server nêu tên người đó và từ chối cả lần tạo.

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

**Kịch bản `Implemented` (#956, FR-057).** Trong hồ sơ có 20 đầu việc, kỹ sư A chỉ thấy ba việc được giao cho mình. Việc vừa gửi duyệt hiện Đang làm và Chờ duyệt dù máy chủ đã ghi 100% cho đầu việc. Tiến độ chung lấy từ toàn bộ kế hoạch có trọng số. Kế hoạch thiếu trọng số hiện Chưa tính được và có đường tới tab kế hoạch.

---

### User Story 3 - Thiết kế ý tưởng đến chốt phương án (Priority: P1)

Kinh doanh trình phương án cho khách, Chủ nhiệm ghi ý kiến và quyết định, chốt một phương án khi có biên bản ký.

**Why this priority**: chốt phương án mở các giai đoạn sau.

**Independent Test**: tải đủ hồ sơ, trình, ghi ý kiến, tạo R01, ghi Khách đã duyệt với TK-M03, chốt.

**Acceptance Scenarios**:

1. **Given** thiếu mô hình 3D hoặc phối cảnh thật, **When** trình, **Then** server chặn, kể cả khi các mục khác ghi Không áp dụng.
2. **Given** mục Không áp dụng, **Then** lý do tối thiểu 10 ký tự.
3. **Given** tệp chưa đồng bộ, đồng bộ lỗi, hoặc thuộc phương án hay revision khác, **When** trình, **Then** server chặn.
4. Ý kiến cũ chưa phản hồi chặn trình lại và chốt. Vẫn lập Rev theo FR-007.
5. **Given** chưa có TK-M03 đã ký (tệp đã đồng bộ, người ký phía khách, ngày ký), **When** Chốt phương án, **Then** server từ chối.
6. **Given** chốt một phương án, **Then** các phương án còn lại bị loại. Tài liệu đã trình và lịch sử vẫn giữ.
7. **Given** phiên bản đã trình, **Then** bị khóa.
8. **Given** tạo phiên bản mới, **Then** phải chọn lý do trong danh mục `drawing_revision_reason` do quản trị viên quản lý (seed 7 lý do: yêu cầu khách hàng, sai kỹ thuật, đồng bộ MEP, điều chỉnh vật liệu, khác, cơ quan nhà nước yêu cầu, lỗi nội bộ) và chỉ khi hồ sơ bị trả lại nội bộ hoặc khách yêu cầu sửa hoặc từ chối.

**Kịch bản `Implemented` (#956, FR-055, FR-058, FR-060)**

1. Kỹ sư có quyền Sửa gắn và gỡ tệp, ghi mục Không áp dụng và lập Rev khi đủ điều kiện. Người chỉ có quyền Xem bị server từ chối.
2. Khách đồng ý phương án A. Người có quyền Sửa và quyền chốt chọn Hoàn thành giai đoạn, nộp TK-M03 đã ký rồi lưu. Cơ sở mở, phương án khác bị loại và đợt thu đủ điều kiện được mở.
3. Khách yêu cầu đổi lối vào. Người có quyền Sửa ghi người nói, kênh, ngày và lý do trong quyết định Khách yêu cầu sửa. Hồ sơ vẫn ở Ý tưởng, phiên bản đã trình bị khóa và có thể lập Rev mới theo FR-007.
4. Ý kiến cũ xuất hiện ở tab Trình duyệt. Người có quyền Sửa trả lời tại đó rồi trình lại khi đủ điều kiện. Thẻ phương án chỉ mở phần tệp bằng nút Hồ sơ.

---

### User Story 4 - Thiết kế cơ sở và chi tiết, trình duyệt, quyết định của khách (Priority: P1)

Thành viên đội ngũ thiết kế có quyền cập nhật (Chủ nhiệm và Chủ trì luôn có) tạo đợt trình nội bộ, người nhận góp ý, đội ghi quyết định của khách bằng biên bản đã ký. Cập nhật 12/12/2026 theo yêu cầu của người dùng; việc duyệt từng đầu việc vẫn do người duyệt chỉ định.

**Why this priority**: là cổng giữa thiết kế, pháp lý và phát hành IFC.

**Independent Test**: duyệt ba bộ môn, trình Cơ sở, ghi BB-02, mở Chi tiết, kiểm tra đợt thu M-05 mở.

**Acceptance Scenarios**:

1. Cơ sở chưa có bộ tệp đã duyệt đủ Kiến trúc, Kết cấu, MEP và biên bản đồng bộ thì Chi tiết vẫn khóa. Hoàn thành giai đoạn chỉ bản thiếu và cách duyệt trên dòng.
2. **Given** người không thuộc đội ngũ thiết kế của hồ sơ hoặc không có quyền cập nhật (kể cả người chỉ có quyền xem mọi dự án), **When** tạo đợt trình, **Then** server từ chối. **Given** thành viên có quyền cập nhật, **When** tạo đợt trình rồi Trình nội bộ, **Then** làm được, không cần chờ đầu việc của giai đoạn hoàn thành hay được duyệt.
3. **Given** người nhận được chỉ định, **When** góp ý, **Then** chỉ ghi góp ý, không duyệt.
4. **Given** Khách yêu cầu sửa hoặc Từ chối, **When** thiếu lý do, **Then** server từ chối.
5. **Given** Khách đã duyệt Cơ sở hoặc Chi tiết, **When** thiếu BB-02 đã ký, **Then** server từ chối. Ký BB-02 mở đợt thu M-05 đã chọn Mở khi khách nghiệm thu, dùng ngày ký làm hạn thu nếu chưa có, và báo người phụ trách hợp đồng cùng Kế toán.
6. **Given** tệp đợt trình không còn khớp bản đã trình, **When** tải, **Then** hệ thống chặn và giải thích, không thay tự động.
7. **Given** hồ sơ đã trình khách, **When** Trả lại nội bộ, **Then** server từ chối.
8. **Given** một đợt khác đã trình cùng revision, **Then** bản nháp còn lại bị khóa nút trình.

**Kịch bản `Implemented` (#956, FR-055, FR-058, FR-059)**

1. Kỹ sư chọn `KC-mong.pdf` khi tạo hồ sơ Cơ sở và thấy tên `KC-mong` hiện ở ô Tên còn trống. Nếu đã gõ tên thì thay tệp vẫn giữ tên. Nếu tải lỗi sau khi tạo, kỹ sư tải lại từ bản ghi đã lưu.
2. Chủ trì có quyền Sửa và quyền duyệt Cơ sở ghi khách đồng ý với bộ tệp đã đồng bộ, đủ Kiến trúc, Kết cấu, MEP, kèm BB-02 đã ký. Server mở Chi tiết và ghi đợt thu đủ điều kiện trong cùng giao dịch.
3. Chủ trì có quyền Sửa và quyền duyệt Chi tiết ghi khách đồng ý với bộ bản vẽ hiện hành và BB-02. Hộp thoại báo bản vẽ chưa được đưa vào. Sau khi lưu, hồ sơ vẫn ở Chi tiết và việc phát hành IFC đi qua luồng duyệt riêng.
4. Chủ trì duyệt bản trên dòng. Thay tệp ở trạng thái đã duyệt theo FR-058 đưa bản về Đang thiết kế. Khách yêu cầu sửa thì bản giữ trạng thái.
5. Chủ nhiệm có thể dùng tab Trình duyệt để xin Thi công góp ý. Nếu đã có đợt đang đi luồng cũ, nút Hoàn thành giai đoạn dẫn tới đợt đó. Nếu bộ tệp vừa đổi, server trả 409 và yêu cầu tải lại để kiểm tra.

---

### User Story 5 - Phát hành IFC và gửi Cung ứng (Priority: P1)

Thiết kế phát hành IFC khi revision Chi tiết mới nhất được khách duyệt, rồi gửi cho người nhận Cung ứng xác nhận đã nhận.

**Why this priority**: thi công chỉ dùng IFC đã phát hành.

**Independent Test**: phát hành thiếu bằng chứng, phát hành đủ, gửi Cung ứng, xác nhận.

**Acceptance Scenarios**:

1. **Given** revision Chi tiết mới nhất chưa được khách duyệt, **When** gửi duyệt phát hành, **Then** server chặn và đợt giữ Nháp.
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
2. **Given** gói hồ sơ cơ sở, phương án ý tưởng, bản vẽ chi tiết hoặc gói IFC còn là bản nháp chưa trình duyệt nội bộ, **When** người lập hoặc Chủ nhiệm Hủy kèm lý do, **Then** bản ghi giữ lại ở trạng thái Đã hủy (phương án ý tưởng hiện Loại bỏ), hiện lý do, và không sửa hay tải tệp lên được nữa.
3. **Given** người không phải người lập cũng không phải Chủ nhiệm (kể cả SUPER_ADMIN), **When** Hủy, **Then** server từ chối 403 `DESIGN_CANCEL_NOT_ALLOWED`. Thiếu lý do thì 400 `DESIGN_CANCEL_REASON_REQUIRED`.
4. **Given** bản ghi đã trình duyệt nội bộ, **When** Hủy, **Then** server từ chối 400 `DESIGN_CANCEL_SUBMITTED_INTERNAL`; không đạt thì trả lại, sửa và lập Rev mới. **Given** bản ghi đã trình khách hoặc đã phát hành, **When** Hủy, **Then** server từ chối 400 `DESIGN_CANCEL_ALREADY_SENT`; chỉ thay bằng Rev mới. Bản vẽ đã nằm trong gói IFC chưa hủy thì từ chối `DESIGN_CANCEL_IN_IFC`.
5. **Given** không còn xóa bản ghi con, **When** gọi `DELETE` hoặc `deletion-impact` của bốn loại này, **Then** không có đường dẫn (404 hoặc 405).

### User Story 7 - Phát hành IFC qua Chủ nhiệm kiểm tra và PM duyệt (Priority: P1) (`Implemented`)

Issue #511 (M-05), việc con của #516. Nguồn: `Gop_y_lap_trinh_v2` mục 7 câu 6 ("phát hành IFC cần PM duyệt"), `Bo_quy_trinh_quan_ly_cong_viec` QT-04 bước 6 và ma trận phê duyệt mục 6 (KTS hoặc KS thiết kế lập, Chủ nhiệm thiết kế kiểm tra, PM duyệt). Phát hành IFC dùng luồng "Phát hành bản vẽ thi công (IFC)" trong Cấu hình, Luồng duyệt (bước 1 Chủ nhiệm thiết kế kiểm tra, bước 2 PM xác nhận phát hành). Đã giao.

Người lập gói IFC (KTS hoặc KS thiết kế) bấm **Gửi duyệt phát hành**. Người lập chọn một người giữ quyền cho từng bước của luồng (mặc định kiểm tra thiết kế, rồi xác nhận phát hành), và họ duyệt lần lượt. Người bước cuối duyệt xong thì gói tự phát hành, bản vẽ chuyển Đã phát hành và nơi nhận được thông báo như hôm nay.

**Why this priority**: bản vẽ IFC ảnh hưởng chi phí và tiến độ công trường, nên PM luôn là người duyệt cuối và Chủ nhiệm đồ án kiểm tra trước (chủ sản phẩm chốt 05/12/2026). Trước đây một người có quyền phát hành là phát hành được ngay; nay server không còn đường đó.

**Independent Test**: KTS tạo gói đủ điều kiện và gửi, Chủ nhiệm kiểm tra, PM duyệt, gói Đã phát hành. Thử lại với Chủ nhiệm hoặc PM của dự án khác và với lệnh gọi thẳng API.

**Acceptance Scenarios**:

1. **Given** gói Nháp đủ mọi điều kiện phát hành hiện có, **When** người lập chọn một người giữ quyền cho từng bước rồi bấm Gửi duyệt phát hành, **Then** gói sang Chờ kiểm tra, người được chọn ở bước 1 nhận thông báo và phiếu hiện ở tab Chờ tôi duyệt của người đó.
2. **Given** gói Chờ kiểm tra, **When** người được chọn ở bước 1 duyệt, **Then** gói sang Chờ duyệt, người được chọn ở bước 2 nhận thông báo.
3. **Given** gói Chờ duyệt và điều kiện phát hành vẫn đạt, **When** người được chọn ở bước cuối duyệt, **Then** gói thành Đã phát hành, bản vẽ thành Đã phát hành, nơi nhận nội bộ nhận thông báo và lịch sử ghi từng người duyệt cùng thời điểm.
4. **Given** người lập (người tạo gói hoặc người gửi) cũng giữ quyền của một bước, **When** chọn chính mình cho bước đó, **Then** server từ chối với mã `IFC_AUTHOR_IS_APPROVER` và nêu cần chọn người khác. Server không bỏ qua bước nào.
5. **Given** người lập là người duy nhất giữ quyền của một bước, **When** gửi duyệt, **Then** server từ chối với mã `APPROVAL_NO_HOLDER` và nêu quyền ADMIN cần cấp cho một người khác người lập, người gửi.
6. **Given** cùng một người giữ cả hai quyền và được chọn ở cả hai bước, **When** gửi duyệt, **Then** server từ chối với mã `IFC_APPROVER_TWICE` vì cần hai người xác nhận. Gói giữ Nháp.
7. **Given** người là thành viên đội dự án (kể cả PM chính hoặc Chủ nhiệm) nhưng không giữ quyền của bước và không được ủy quyền, **When** duyệt bước đó, **Then** server từ chối. Vai trò, phòng và chức danh trong dự án không cấp quyền duyệt.
8. **Given** luồng có bước ADMIN thêm hoặc đổi quyền, **When** gửi duyệt, **Then** mọi bước đều do người gửi chọn một người giữ quyền của bước. Thiếu người chọn thì server từ chối với mã `IFC_APPROVER_NOT_CHOSEN` và nêu bước nào cần chọn. Chỉ người được chọn duyệt bước đó.
9. **Given** gói đang chờ, **When** người không được chọn cho bước đó, người giữ quyền khác của bước nhưng không được chọn, hoặc người lập gọi thẳng API để duyệt hay phát hành, **Then** server từ chối và gói không đổi.
10. **Given** gói Nháp, **When** gọi thẳng API phát hành một bước cũ, **Then** đường đó không còn tồn tại (404 hoặc 405) và gói giữ Nháp.
11. **Given** không ai giữ quyền của một bước, **When** gửi duyệt, **Then** server từ chối với mã `APPROVAL_NO_HOLDER`, nêu bước và quyền ADMIN cần cấp.
12. **Given** người gửi chọn một người đã ngừng hoạt động hoặc không còn giữ quyền của bước, **When** gửi duyệt, **Then** server từ chối với mã `IFC_APPROVER_NOT_CHOSEN` và nêu bước cần chọn lại.
13. **Given** gói đã Đã phát hành hoặc Đã hủy trước thay đổi này, **Then** trạng thái, dữ liệu và lịch sử giữ nguyên.
14. **Given** luồng "Phát hành bản vẽ thi công (IFC)" đã lưu sai từ trước (không còn bước hợp lệ), **When** gửi duyệt, **Then** server từ chối với mã `IFC_APPROVAL_FLOW_INVALID`.
15. **Given** người gửi bỏ trống một bước hoặc chọn thừa người, **When** gửi duyệt, **Then** server từ chối với mã `IFC_APPROVER_NOT_CHOSEN` và nêu bước còn thiếu.
16. **Given** người được chọn ở một bước đã ngừng hoạt động hoặc mất quyền của bước đó giữa lúc chọn và lúc gửi, **When** gửi duyệt, **Then** server từ chối với mã `IFC_APPROVER_NOT_CHOSEN`, nêu bước cần chọn lại.
17. **Given** người được chọn ở một bước trùng người được chọn ở bước khác, **When** gửi duyệt, **Then** server từ chối với mã `IFC_APPROVER_TWICE`.
18. **Given** gói thiếu bản vẽ, thiếu nơi nhận, thiếu duyệt của khách, có bản vẽ chưa sẵn sàng hoặc có người nhận mất quyền, **When** gửi duyệt hoặc PM duyệt, **Then** mỗi trường hợp trả mã riêng (`IFC_NO_ITEMS`, `IFC_NO_RECIPIENTS`, `IFC_CLIENT_APPROVAL_MISSING`, `IFC_DRAWING_NOT_READY`, `IFC_RECIPIENT_NOT_ELIGIBLE`) kèm mã bản vẽ hoặc tên người nhận để người dùng biết sửa chỗ nào.

---

### User Story 8 - Trả lại, rút và khóa gói đang chờ (Priority: P1) (`Implemented`)

Người kiểm tra hoặc người duyệt trả gói về Nháp kèm lý do. Người lập rút gói đang chờ về Nháp. Trong lúc chờ, bản vẽ và nơi nhận không đổi để người duyệt xem đúng thứ sẽ phát hành.

**Why this priority**: người duyệt phải xem đúng nội dung mình duyệt, và người lập phải biết vì sao gói bị trả.

**Independent Test**: PM trả gói kèm lý do, người lập nhận thông báo và gói về Nháp. Thử thêm bản vẽ vào gói đang chờ. Thử rút gói.

**Acceptance Scenarios**:

1. **Given** gói Chờ kiểm tra hoặc Chờ duyệt, **When** người của bước đó trả lại không có lý do, **Then** server từ chối.
2. **Given** lý do hợp lệ, **When** trả lại, **Then** gói về Nháp, người lập nhận thông báo kèm lý do, lịch sử ghi người trả, bước và lý do.
3. **Given** gói đã trả về Nháp, **When** người lập gửi lại, **Then** chuỗi duyệt bắt đầu lại từ đầu.
4. **Given** gói Chờ kiểm tra hoặc Chờ duyệt, **When** thêm hoặc bỏ bản vẽ, thêm hoặc bỏ nơi nhận, hoặc sửa tên và ghi chú, **Then** server từ chối, nêu gói đang chờ duyệt và cách rút về Nháp.
5. **Given** gói đang chờ, **When** người lập rút về Nháp, **Then** gói về Nháp, lịch sử ghi việc rút và người đang chờ duyệt thôi thấy phiếu trong Chờ tôi duyệt.
6. **Given** gói đang chờ, **When** người khác không phải người lập rút, **Then** server từ chối.
7. **Given** người duyệt đã tải gói rồi gói bị rút hoặc đổi bước, **When** họ duyệt hoặc trả lại bằng phiên bản dữ liệu cũ, **Then** server từ chối với 409 và họ tải lại để thấy trạng thái mới. Gửi, duyệt, trả lại và rút đều bắt buộc có phiên bản dữ liệu.
8. **Given** gói đang chờ và người được chọn ở bước hiện tại là người tạo gói, người gửi, hoặc đã quyết định một bước của lần gửi này, hoặc đã ngừng hoạt động hay mất quyền của bước, **Then** không ai duyệt được và gói giữ nguyên. Phiếu không hiện ở Chờ tôi duyệt của người đó, còn panel của người lập nêu rõ lý do kèm nút Rút về Nháp.

---

### User Story 9 - Duyệt IFC trong hộp duyệt và duyệt thay (Priority: P2) (`Implemented`)

Phiếu IFC hiện ở tab **Chờ tôi duyệt** của người đến lượt. Người được ủy quyền duyệt (ủy quyền duyệt hiện có) duyệt được và lịch sử ghi "duyệt thay".

**Why this priority**: Người duyệt vắng thì gói IFC không được kẹt, mà phát hành vẫn cần đúng người của mỗi bước xác nhận.

**Independent Test**: PM ủy quyền cho một người cùng vai trò, người đó duyệt gói, lịch sử ghi "duyệt thay".

**Acceptance Scenarios**:

1. **Given** gói Chờ kiểm tra, **Then** phiếu hiện ở Chờ tôi duyệt của người được chọn ở bước 1 và không hiện ở người khác.
2. **Given** gói Chờ duyệt, **Then** phiếu hiện ở Chờ tôi duyệt của người duyệt bước hiện tại, người gửi đã chọn, và không hiện ở người khác.
3. **Given** PM đã ủy quyền duyệt còn hiệu lực cho người B, **When** B duyệt, **Then** gói được duyệt, lịch sử ghi B duyệt thay PM.
4. **Given** B là người lập gói, **When** B duyệt thay, **Then** server từ chối.
5. **Given** ủy quyền hết hạn hoặc bị thu hồi, **When** B duyệt, **Then** server từ chối.
6. **Given** B đã quyết định một bước của gói (trực tiếp hoặc duyệt thay), **When** B quyết định bước còn lại của cùng gói, trực tiếp hoặc duyệt thay, **Then** server từ chối với mã lỗi riêng và gói không đổi.
7. **Given** người được chọn ở bước chờ vắng và chưa ủy quyền, **When** người lập rút gói về Nháp rồi gửi lại và chọn người khác giữ quyền, **Then** người mới thấy phiếu ở Chờ tôi duyệt và duyệt được, người cũ không duyệt được nữa.
8. **Given** người duyệt hiện tại hoặc người duyệt thay không thuộc đội thiết kế của hồ sơ, **When** mở phiếu từ Chờ tôi duyệt, **Then** họ xem được gói và tải được bản vẽ trong gói qua trang duyệt riêng, chỉ trong lúc gói còn chờ họ. Người ngoài, hoặc người hết lượt, nhận 404.

### User Story 10 - Lập Rev mới cho bản vẽ đã phát hành, bản cũ tự Hết hiệu lực (Priority: P1) (`Implemented`)

Issue #512 (M-05). Nguồn: `Gop_y_lap_trinh_v2` mục 7 câu 7 ("chỉ thay bằng Rev mới; bản cũ tự chuyển Hết hiệu lực và bị thu hồi phía công trường"), `PRD_v2` M2 ("chỉ bản IFC hiển thị ở công trường; Rev mới tự thu hồi bản cũ").

Người có quyền Sửa hồ sơ bấm **Lập Rev mới** trên bản vẽ Đã phát hành, chọn lý do và ghi nội dung thay đổi. Rev mới đi lại vẽ, duyệt nội bộ, khách duyệt và phát hành IFC. Khi Rev mới phát hành, công trường chỉ còn thấy Rev mới là bản hiện hành.

**Why this priority**: công trường chỉ được thi công theo bản vẽ mới nhất. Hiện bản đã phát hành bị khóa, muốn sửa phải lập bản vẽ khác với mã khác, và bản cũ vẫn chọn được cho công việc thi công.

**Independent Test**: bản vẽ KT-SD-001 Đã phát hành Rev 0. Chủ trì lập Rev 1 với lý do và nội dung, đưa Rev 1 qua đủ các bước, phát hành. Rev 0 Hết hiệu lực, công việc gắn Rev 0 hiện nhãn và nút chuyển.

**Acceptance Scenarios**:
1. **Given** bản vẽ Đã phát hành trong hồ sơ ở Chi tiết, **When** người có quyền Sửa hồ sơ lập Rev mới kèm lý do từ danh mục và nội dung thay đổi, **Then** Rev mới giữ mã bản vẽ, ở trạng thái đang làm, và bản đang phát hành vẫn còn hiệu lực (FR-031, FR-033).
2. **Given** thiếu lý do hoặc nội dung thay đổi, **When** lập Rev mới, **Then** server từ chối với mã lỗi riêng và không tạo gì.
3. **Given** bản vẽ đã có Rev đang làm, **When** lập Rev thứ hai, **Then** server từ chối với mã lỗi riêng (FR-032).
4. **Given** Rev 1 chưa phát hành, **When** công trường hoặc Cung ứng mở bản vẽ, **Then** vẫn chọn, xem và tải được đúng tệp Rev 0 đã phát hành, và không thấy Rev 1 (FR-033).
5. **Given** Rev 1 đã đi hết các bước và được phát hành, **When** xem công trình, **Then** công trường chỉ chọn được Rev 1, công việc đang gắn Rev 0 hiện nhãn **Hết hiệu lực** và nút chuyển sang Rev 1, liên kết không tự đổi (FR-034).
6. **Given** Rev 1 vừa phát hành, **Then** người nhận gói IFC của Rev 0, Chỉ huy trưởng và người phụ trách các công việc đang gắn Rev 0 nhận thông báo mỗi người một lần, người khác không nhận (FR-035).
7. **Given** Rev 0 đã Hết hiệu lực, **When** xem lịch sử, **Then** tệp Rev 0 không đổi và khớp mã băm lúc phát hành, và không ai xóa hay thay được (FR-036).
8. **Given** công việc gắn Rev 0, **When** người phụ trách bấm chuyển sang Rev 1, **Then** liên kết đổi và hệ thống ghi người và thời điểm.
9. **Given** hai Rev, một do khách yêu cầu và một do lỗi nội bộ, **When** tính KPI thiết kế, **Then** chỉ Rev do lỗi nội bộ tính lỗi, đúng cài đặt ADMIN (FR-037).
10. **Given** người không có quyền Sửa hồ sơ, **When** lập Rev mới, **Then** server từ chối.

---

### User Story 11 - Mở hoàn công và hộp duyệt (Priority: P1) (`Implemented`)

Nhân viên có quyền xem hoàn công mở danh sách Bản vẽ hoàn công từ menu Thiết kế. Người duyệt vào hộp chung từ Việc của tôi, tab Tổng quan, mục Chờ tôi duyệt hoặc dùng liên kết cũ.

**Kiểm riêng (FR-054).** Mở mục hoàn công bằng người có quyền, thử người không có quyền và kiểm dự án ngoài phạm vi. Kiểm hồ sơ cũ ở `Completed` vẫn hiện đúng nhãn trong Tất cả giai đoạn. Mở hộp duyệt qua cả hai lối.

### Edge Cases
- Rev mới đang làm bị hủy hoặc khách không duyệt: bản đang phát hành giữ hiệu lực, lập Rev khác được. Hủy Rev nháp theo FR-019; khi đó Rev bị Từ chối hoặc Đã hủy nhả chỗ và Rev kế tiếp đếm tiếp từ số cao nhất cùng mã. (Implemented, issue #512, N-03)
- Công việc thi công đã hoàn thành hoặc đã nghiệm thu mà gắn bản cũ: giữ nguyên liên kết, không hiện nút chuyển, vì hồ sơ đã chốt theo bản đó. Nhãn Hết hiệu lực vẫn hiện ở phần xem lịch sử. (Partial, giả định ở Assumptions)
- Trong lúc một Rev đang ở đợt trình khách của hồ sơ, bản vẽ khác của hồ sơ chỉ phát hành được khi đợt trình mới nhất cũng phủ bản vẽ đó (cách `IFC_CLIENT_APPROVAL_MISSING` hoạt động hôm nay). Giữ nguyên hành vi này; người trình phải đưa đủ bản vẽ vào đợt. (Target, đã ghi nhận)
- Người phụ trách bản cũ không còn là thành viên hoạt động của hồ sơ: Rev mới nhận người lập Rev làm người phụ trách.
- Hai người cùng lập Rev mới cho một bản vẽ: một thao tác thắng, người kia nhận thông báo xung đột `SHOP_REV_OPEN_EXISTS` và không tạo Rev thứ hai, nhờ chỉ mục duy nhất trên bản thay thế còn mở. (Implemented)
- Tệp của bản đang chờ gói IFC bị thay trong lúc có Rev mới: giữ chặn ở phần "Tệp bản vẽ bị thay trong lúc gói chờ" của FR-025; Rev mới chỉ đổi tệp của chính Rev đó.

- Chọn hợp đồng trong form hồ sơ tự điền Khách hàng và các ngày còn trống. Ngày đã tự nhập giữ nguyên khi đổi hợp đồng.
- Ô Hợp đồng chỉ liệt kê hợp đồng ký với khách hàng đã chọn, không có đơn mua hàng.
- Kết thúc thành viên ở tab Đội ngũ chỉ được khi mọi vai trò của người đó thuộc Thiết kế.
- Người nhận ngoài đội ngũ mở thẳng đợt trình được giao nhưng không vào tab hay tài liệu khác.
- Không xóa và không hủy hàng loạt bản vẽ Thiết kế chi tiết.
- Thành viên lưu xong phải tải lại trang hồ sơ để dùng quyền mới.
- Quyền Xóa trên hồ sơ không cho xóa vĩnh viễn, duyệt hay phát hành IFC.
- Gói IFC đang chờ, người được chọn mất quyền của bước: không ai duyệt được và người lập rút gói về Nháp để chọn lại.
- Người được chọn vắng: gói chờ, không ai khác duyệt thay nếu chưa có ủy quyền duyệt, và quản trị viên không phát hành thay. Người lập nhờ họ ủy quyền cho người giữ cùng quyền, hoặc rút gói rồi chọn người khác. Phiếu quá hạn SLA của bước thì người đến lượt nhận nhắc.
- Một người vừa duyệt bước 1, rồi được ủy quyền duyệt thay PM ở bước 2 của cùng gói: server từ chối quyết định thứ hai.
- Bản vẽ trong gói đang chờ đã được phát hành ở một gói khác: lúc duyệt, kiểm tra lại chặn và nêu đúng bản vẽ.
- Tệp bản vẽ bị thay trong lúc gói chờ: PM duyệt bị chặn, thông báo nêu đúng bản vẽ. Gói giữ Chờ duyệt; PM trả lại hoặc người lập rút để sửa. Việc thay bản vẽ nằm ở issue #512.
- Người nhận nội bộ mất quyền hoặc phân công trong lúc chờ: lúc PM duyệt, kiểm tra lại chặn như hôm nay khi phát hành.
- Một người giữ cả hai quyền của luồng: chỉ được chọn ở một bước, bước còn lại cần người khác (`IFC_APPROVER_TWICE`).
- Dự án có nhiều thành viên vai trò PM: vai trò trong dự án không cấp quyền duyệt. Chỉ người được chọn ở bước và giữ quyền của bước duyệt, hoặc người giữ cùng quyền được họ ủy quyền.
- Chủ nhiệm duyệt hoặc PM duyệt cùng lúc người lập rút: kiểm soát đồng thời hiện có của gói giữ nguyên, một thao tác thắng và người kia nhận thông báo xung đột.
- Gói Nháp đã có trước thay đổi này: giữ Nháp và đi qua luồng mới khi gửi.
- Gói bị trả lại rồi gửi lại: người gửi gần nhất thay người gửi cũ. Người gửi ở lần trước không còn là người lập của lần sau nên duyệt được lần sau (chủ sản phẩm chấp nhận 05/12/2026). Người tạo gói luôn là người lập. Người chỉ sửa gói (thêm bản vẽ, nơi nhận) mà không tạo hay gửi thì duyệt được nếu giữ đúng bước.
- Người duyệt đã duyệt bước 1 của lần gửi trước rồi gói bị trả lại: sang lần gửi sau họ duyệt lại được, vì quy tắc một người một bước chỉ tính trong lần gửi hiện tại.
- Người giữ vai trò hiện tại của bước trở nên không đủ điều kiện giữa chừng (là người lập, đã quyết định một bước, ngừng hoạt động, mất quyền): gói chờ, panel của người lập nêu lý do và có nút Rút về Nháp, người phụ trách gán người khác thì người mới tiếp nhận.

## Requirements

### Functional Requirements

- **FR-001** (Implemented): Hồ sơ thiết kế MUST chỉ tạo bằng thao tác chủ động. Một Dự án MUST có nhiều hồ sơ, đội ngũ và tiến độ riêng cho từng hồ sơ.
- **FR-002** (Implemented): Mỗi hồ sơ MUST có tối đa một Chủ nhiệm (`DESIGN_MANAGER`). Hồ sơ MAY có nhiều Chủ trì với một Chủ trì chính.
- **FR-003** (Implemented): Người phụ trách hồ sơ MUST cấp quyền Xem, Tạo, Sửa, Xóa riêng cho từng thành viên. Quyền ghi MUST giữ quyền Xem. Chủ nhiệm và Chủ trì chính MUST luôn đủ quyền. Thành viên mới thêm vào hồ sơ (trừ vai trò Quan sát) MUST mặc định có Xem, Tạo, Sửa để tạo phương án, đăng hồ sơ và trình duyệt (họp 12/12/2026, issue #642); người phụ trách vẫn chỉnh được từng quyền, và quyền Xóa mặc định chỉ có ở Chủ nhiệm và Chủ trì. Lịch sử MUST ghi quyền đã lưu tại thời điểm đó. **Implemented (#956).** Áp dụng quyền Sửa cho các thao tác Ý tưởng tại FR-055 và FR-060.
- **FR-004** (Implemented): Công việc thiết kế MUST có một người thực hiện nội bộ, một người duyệt độc lập (người thực hiện không tự duyệt, `DetailDesignScheduleService`), CC. Người duyệt MUST là Design Lead của dự án, của mô-đun Thiết kế hoặc của bộ môn đang hiệu lực, hoặc người được gán làm Design Lead của hồ sơ; server từ chối người khác. Danh sách chọn người duyệt MUST chỉ hiện những người server chấp nhận (issue #610), và khi chưa có ai thì giải thích cần thêm Design Lead ở tab Đội ngũ. Công việc thuê ngoài MUST có cả nhà cung cấp và hợp đồng đầu vào cùng dự án.
- **FR-005** (Implemented): Công việc thiết kế MUST chọn được mốc WBS của tiến độ tổng đã phát hành. Ngày bắt đầu và kết thúc so với mốc theo FR-019 và FR-073 của `001-projects`: kết thúc sau mốc thì phải giải trình.
- **FR-006** (Implemented): Giai đoạn Ý tưởng MUST yêu cầu mô hình 3D hoặc phối cảnh thật, tệp thuộc đúng phương án và revision và đã đồng bộ. Phiên bản đã trình MUST bị khóa. Số lần trình nội bộ MUST ghi riêng với số revision. **Implemented (#956).** Kiểm phối cảnh, mặt bằng tổng thể hoặc mái, mặt bằng tầng, mặt cắt và tài liệu thuyết trình. Mục thiếu cần lý do Không áp dụng từ 10 ký tự. Miễn phối cảnh thì phải có mô hình 3D. Tệp thuộc đúng phương án và Rev, đã đồng bộ. Khóa Rev khi ghi quyết định qua FR-058. Ý kiến cũ xử lý theo FR-060.
- **FR-007** (Implemented): Để tạo phiên bản mới từ R01, chọn lý do từ danh mục. Chỉ tạo sau khi đợt trình bị trả lại nội bộ hoặc khách yêu cầu sửa hay từ chối. Nếu khách đã đồng ý nhưng biên bản TK-M03 không còn hợp lệ và hồ sơ vẫn ở Ý tưởng, có thể lập phiên bản mới theo FR-058.
- **FR-008** (Implemented): Chốt phương án MUST cần khách đã duyệt và biên bản TK-M03 đã ký, đã đồng bộ, tách riêng. Chốt một phương án MUST loại các phương án còn lại. **Implemented (#956).** Thao tác Hoàn thành giai đoạn ghi quyết định và chốt trong cùng giao dịch theo FR-058. Có thể dùng biên bản hợp lệ của đợt gần nhất để chuyển giai đoạn.
- **FR-009** (Implemented): Thiết kế chi tiết MUST khóa đến khi lần trình Cơ sở gần nhất phủ Kiến trúc, Kết cấu, MEP. **Implemented (#956).** Cổng mở Chi tiết áp dụng bộ hồ sơ và biên bản khách đồng ý theo FR-058.
- **FR-010** (Implemented): Thành viên đội ngũ thiết kế có quyền cập nhật trên hồ sơ (Chủ nhiệm và Chủ trì luôn có; Admin và Super Admin) MUST tạo đợt trình nội bộ, trình nội bộ, tổng hợp ý kiến, trả lại nội bộ, trình khách và ghi quyết định khách. Người chỉ có quyền xem mọi dự án MUST NOT. Trình nội bộ MUST NOT chờ đầu việc của giai đoạn (cổng đầu việc bỏ ngày 12/12/2026). Người nhận MUST chỉ góp ý. Quyền nhận hồ sơ trình MUST cấu hình được bằng quyền **Nhận hồ sơ trình nội bộ Thiết kế**. **Implemented (#956).** Trình nội bộ là lựa chọn theo FR-059. Hoàn thành giai đoạn theo FR-058 là lối ghi quyết định riêng.
- **FR-011** (Implemented): Khách đã duyệt MUST cần biên bản đã ký: TK-M03 cho Ý tưởng, BB-02 cho Cơ sở và Chi tiết. Khách yêu cầu sửa và Từ chối MUST có lý do. **Implemented (#956).** Cả hai lối ghi quyết định dùng ô, giới hạn và điều kiện đồng bộ theo FR-058.
- **FR-012** (Implemented): Biên bản khách duyệt đã ký (TK-M03 cho Ý tưởng, BB-02 cho Cơ sở và Chi tiết) MUST mở đợt thu gắn giai đoạn đó (M-05), báo người phụ trách hợp đồng và Kế toán phụ trách, và MUST NOT tự lập đề nghị thanh toán (`DesignReviewService`, `DesignAcceptanceMilestoneService`).
- **FR-013** (Partial): Revision MUST có lý do thay đổi, so sánh, đánh dấu bản hiệu lực, thu hồi hoặc khóa bản cũ, và thông báo bộ phận liên quan khi Rev của bản vẽ đã phát hành IFC được phát hành (FR-035). Đã giao: lý do bắt buộc, đánh dấu bản hiệu lực, so sánh siêu dữ liệu hai revision, thông báo theo FR-035. Lập Revision không gửi thông báo riêng, vì lúc đó bản cũ còn hiệu lực và bản vẽ cơ sở không có người nhận xác định (chủ sản phẩm quyết định thay NICON ngày 10/12/2026); mẫu `design.revision.created` đã gỡ khỏi seed và một migration xóa mẫu cùng bản dịch ở dữ liệu cũ, nên ADMIN không còn thấy một mẫu không bao giờ gửi (issue #611). Khoảng trống: chưa so sánh nội dung tệp.
- **FR-014** (Implemented): IFC MUST chỉ phát hành khi revision Thiết kế chi tiết mới nhất đã được khách duyệt. Tệp chính MUST khớp bằng chứng. Bản đã phát hành MUST bị khóa. Thi công MUST chỉ dùng IFC đã phát hành.
- **FR-015** (Implemented): Gửi IFC cho Cung ứng MUST chỉ gồm nhận, xem, xác nhận. Server MUST ghi người và thời điểm xác nhận đầu tiên.
- **FR-016** (Implemented): Hồ sơ đã đóng MUST chỉ xem, không mở lại. Quyền đóng mặc định cấp cho Trưởng bộ phận Thiết kế (`DEPT_HEAD`) và quản trị viên. Bản ghi con không xóa được, chỉ Hủy kèm lý do (FR-019).
- **FR-017** (Target): Hệ thống SHOULD hỗ trợ xem 3D trực tiếp, video walkthrough, ghi chú trên bản vẽ, xuất gói IFC, xem DWG trực tiếp.
- **FR-018** (Implemented): Phát hành IFC MUST đi qua luồng "Phát hành bản vẽ thi công (IFC)" trong Cấu hình: người lập gửi duyệt và chọn một người cho từng bước, các bước duyệt lần lượt, rồi gói tự phát hành (issue #511, #634; câu 6 của 19/11/2026 và QT-04 bước 6). Server không còn đường phát hành một bước và không gắn bước nào với Chủ nhiệm hay PM chính của dự án; mỗi bước nêu vai trò hoặc nhóm vai trò được duyệt (mặc định Chủ nhiệm thiết kế rồi PM; đảo #634 ngày 18/12/2026) và người được chọn MUST giữ quyền `design.ifc.release`. Chi tiết ở FR-021 đến FR-030.
- **FR-019** (Implemented): Hồ sơ thiết kế MUST NOT bị xóa. Gói hồ sơ cơ sở, phương án ý tưởng, bản vẽ chi tiết và gói IFC còn là bản nháp chưa trình duyệt nội bộ thì Hủy kèm lý do bắt buộc (tối đa 1000 ký tự), chỉ người lập hoặc Chủ nhiệm của hồ sơ được Hủy, và bản ghi giữ lại ở trạng thái Đã hủy (phương án ý tưởng dùng trạng thái Loại bỏ) cùng lý do. Trạng thái Hủy được: hồ sơ cơ sở Đang làm; phương án ý tưởng Đang soạn; bản vẽ chi tiết Đang vẽ; gói IFC Nháp. Bản đã trình duyệt nội bộ (Chờ duyệt nội bộ, Đã duyệt nội bộ, Đang duyệt, Đã duyệt) MUST NOT hủy được: không đạt thì trả lại, sửa và lập Rev mới (Góp ý v2 câu 7). Bản đã trình khách hoặc đã phát hành IFC chỉ thay bằng Rev mới, bản cũ chuyển Hết hiệu lực và bị thu hồi phía công trường (câu 7, N-03). Bản vẽ nằm trong gói IFC chưa hủy MUST NOT hủy được. Bản ghi trong một đợt đã gửi khách (kể cả khi chỉ Đã duyệt nội bộ) MUST NOT hủy được. Hủy MUST chỉ làm được khi hồ sơ đang ở giai đoạn của bản ghi (cơ sở ở Cơ sở, phương án ở Ý tưởng, bản vẽ chi tiết ở Chi tiết, gói IFC ở Chi tiết hoặc Hoàn thành), như thao tác sửa. Bản Đã hủy MUST NOT sửa hay tải tệp. Mã lỗi: `DESIGN_CANCEL_REASON_REQUIRED`, `DESIGN_CANCEL_REASON_TOO_LONG`, `DESIGN_CANCEL_NOT_ALLOWED` (403), `DESIGN_CANCEL_ALREADY_SENT`, `DESIGN_CANCEL_SUBMITTED_INTERNAL`, `DESIGN_CANCEL_IN_IFC`, `DESIGN_CANCEL_STAGE_LOCKED`, `DESIGN_CANCEL_ALREADY_CANCELLED`, `DESIGN_CANCEL_CONFLICT` (409). Phần Rev mới của bản đã phát hành IFC nằm ở FR-031 đến FR-037 (issue #512). Đóng cả bộ hồ sơ đã giao ở FR-016. **Implemented (#956).** Khách yêu cầu sửa hoặc từ chối không đổi trạng thái Cơ sở hay Chi tiết. Giữ cấm Hủy bản đã trình khách và cho sửa hoặc Từ chối theo FR-058.
- **FR-020** (Partial): Câu 4 và 6 (19/11): đầu việc thiết kế là công việc; Chủ trì (Design Lead) giao và xác nhận Xong, đó là xác nhận công việc, không phải một bước duyệt riêng. Đã giao: người duyệt đầu việc phải là Design Lead (FR-004), khớp người xác nhận theo câu 6. Khoảng trống: đầu việc vẫn đi luồng gửi duyệt riêng (trạng thái duyệt Chưa gửi, Chờ duyệt) thay cho Chờ xác nhận rồi Xong. Đổi luồng này là Target.
- **FR-021** (Implemented): Gói IFC MUST có năm trạng thái: Nháp, Chờ kiểm tra, Chờ duyệt, Đã phát hành, Đã hủy. Gói đã phát hành hoặc đã hủy trước thay đổi giữ nguyên trạng thái, dữ liệu và lịch sử. Gói Nháp có sẵn đi qua luồng mới khi gửi.
- **FR-022** (Implemented): Gói MUST chỉ thành Đã phát hành sau khi đi hết các bước duyệt của luồng. Server MUST NOT có đường phát hành một bước cho một người, kể cả người có quyền `design.ifc.release` và kể cả khi gọi thẳng API.
- **FR-023** (Implemented): Các bước duyệt MUST đọc từ luồng "Phát hành bản vẽ thi công (IFC)" đang bật trong Cấu hình, Luồng duyệt (mặc định: bước 1 kiểm tra thiết kế, bước 2 xác nhận phát hành). Luồng tối đa 3 bước, người lập không tính. Mỗi bước một người; server từ chối gửi duyệt khi luồng đã lưu sai (`IFC_APPROVAL_FLOW_INVALID`). Chuỗi bước MUST được chốt lúc gửi duyệt, ADMIN đổi luồng sau đó chỉ áp dụng cho lần gửi sau. Giá trị này MUST NOT cố định trong mã. Mọi bước, kể cả bước ADMIN thêm, MUST do người gửi chọn một người thuộc vai trò hoặc nhóm vai trò của bước, và chỉ người đó duyệt bước. ADMIN được bỏ hoặc đổi bất kỳ bước nào.
- **FR-024** (Implemented): Người duyệt mỗi bước MUST là người đang hoạt động thuộc vai trò hoặc nhóm vai trò của bước và được người gửi chọn lúc gửi (hoặc người cùng vai trò được họ ủy quyền, FR-029). Chủ nhiệm của hồ sơ và PM chính của dự án MUST NOT quyết định ai được chọn hay ai duyệt. Người lập là người tạo gói và người gửi gần nhất (không tính mọi người đã sửa gói). Người lập MUST NOT duyệt bất kỳ bước nào và MUST NOT được chọn (`IFC_AUTHOR_IS_APPROVER`). Một người MUST chỉ giữ một bước của chuỗi (`IFC_APPROVER_TWICE`). Một người MUST chỉ quyết định một bước của cùng một lần gửi, dù trực tiếp hay duyệt thay: server MUST từ chối quyết định thứ hai của cùng một người (người duyệt thay và người được duyệt thay đều tính), kèm mã lỗi ổn định riêng. Người được chọn ngoài vai trò của bước hoặc đã ngừng hoạt động bị từ chối với `IFC_APPROVER_NOT_CHOSEN`. Quyết định chốt ngày 05/12/2026, đổi sang theo quyền ngày 13/12/2026 (#634), rồi sang theo vai trò ngày 18/12/2026.
- **FR-025** (Implemented): Mọi điều kiện phát hành hiện có MUST kiểm tra lúc gửi duyệt và kiểm tra lại lúc PM duyệt, trước khi gói thành Đã phát hành: có bản vẽ, có nơi nhận, khách đã duyệt revision Chi tiết mới nhất kèm bằng chứng, tệp chính khớp bằng chứng, bản vẽ ở trạng thái Đã duyệt hoặc Chờ IFC, người nhận nội bộ còn quyền và phân công. Kiểm tra thất bại MUST nêu đúng bản vẽ hoặc người nhận, trả mã lỗi ổn định cho từng điều kiện (`IFC_NO_ITEMS`, `IFC_NO_RECIPIENTS`, `IFC_CLIENT_APPROVAL_MISSING`, `IFC_DRAWING_NOT_READY`, `IFC_RECIPIENT_NOT_ELIGIBLE`, `IFC_PRIMARY_FILE_UNAVAILABLE`, `IFC_PRIMARY_FILE_NOT_APPROVED`), và không đổi trạng thái gói.
- **FR-026** (Implemented): Khi không ai đủ điều kiện ở một bước (thuộc vai trò hoặc nhóm vai trò của bước, mở được hồ sơ, khác người lập, người gửi), server MUST từ chối gửi duyệt với `APPROVAL_NO_HOLDER`. Thông báo MUST nêu tên bước và việc ADMIN cần làm (thêm vai trò cho bước hoặc gán vai trò cho người), kèm mã lỗi ổn định. Luồng thiếu hoặc tắt MUST từ chối gửi với `IFC_APPROVAL_FLOW_MISSING` và hướng dẫn nhờ ADMIN bật luồng, không có chuỗi mặc định ngầm.
- **FR-027** (Implemented): Trả lại ở bất kỳ bước nào MUST có lý do và đưa gói về Nháp. Người lập MUST nhận thông báo kèm lý do. Khi gửi lại, chuỗi duyệt MUST bắt đầu lại từ đầu. Mỗi quyết định MUST ghi người, bước, thời điểm, lý do và việc có phải duyệt thay không. Gói đã hủy giữ lịch sử quyết định.
- **FR-028** (Implemented): Gói Chờ kiểm tra và Chờ duyệt MUST khóa danh sách bản vẽ, nơi nhận, tên và ghi chú. Chỉ người lập MUST rút được gói về Nháp. Hủy gói chỉ từ Nháp và MUST kèm lý do (FR-019); gói Chờ kiểm tra hoặc Chờ duyệt phải rút về Nháp trước. Thao tác sửa trên gói đang chờ MUST bị từ chối với `IFC_PENDING_LOCKED`. Gửi, duyệt, trả lại và rút MUST mang phiên bản dữ liệu của gói: phiên bản cũ nhận 409.
- **FR-029** (Implemented): Phiếu duyệt IFC MUST hiện ở tab Chờ tôi duyệt của người đến lượt. Ủy quyền duyệt hiện có MUST dùng được cho phiếu này, lịch sử MUST ghi "duyệt thay", và người lập MUST NOT duyệt thay. Thông báo MUST gửi cho người đến lượt khi gửi hoặc chuyển bước, cho người lập khi trả lại, và cho nơi nhận khi phát hành. Người duyệt hiện tại và người duyệt thay MUST xem được gói và tải được bản vẽ trong gói dù không thuộc đội thiết kế, chỉ trong lúc gói còn chờ họ; người khác MUST nhận 404. Mọi chữ mới MUST có đủ tiếng Việt, Anh, Trung, Nhật, và trạng thái MUST không chỉ hiện bằng màu. Tên bước do ADMIN gõ chưa có bản dịch (khoảng trống có sẵn của Cấu hình, Luồng duyệt). Đã giao: phiếu, ủy quyền, thông báo, quyền xem và tải, chữ bốn ngôn ngữ ở seed. Màn hình duyệt và nhãn trạng thái đã giao trong nhánh.
- **FR-030** (Implemented): Hạn của mỗi bước MUST bằng thời điểm bước bắt đầu cộng SLA (giờ) của bước trong luồng. Phiếu quá hạn MUST hiện nhãn quá hạn và người đến lượt MUST nhận một thông báo nhắc. Gói chờ khi người được chọn vắng: không có quyền quản trị phát hành thay. Người lập rút gói và chọn người khác. Nhắc chỉ gửi cho người đang đủ điều kiện duyệt, một lần cho mỗi lần một bước bắt đầu: hai bước đến hạn cùng ngày, hoặc gói bị trả rồi gửi lại trong ngày, đều nhắc riêng.
- Đã chốt và đã giao: người nhận trình nội bộ chỉ xem và bình luận, người có quyền Sửa ghi quyết định khách (FR-010). Quyền chốt theo FR-058. Trưởng và phó phòng Thiết kế không nhận thông báo mặc định của mọi dự án, muốn theo dõi thì tự thêm mình vào đội với vai trò I (câu 6, Q-07).
- **FR-031** (Implemented): Bản vẽ Đã phát hành IFC MUST có thao tác **Lập Rev mới** cho người có quyền Sửa trên hồ sơ (FR-003). Thao tác MUST bắt buộc một lý do từ danh mục `drawing_revision_reason` hiện có (Yêu cầu khách hàng, Cơ quan nhà nước yêu cầu, Lỗi nội bộ, Khác và các lý do còn lại của danh mục) và nội dung thay đổi. Thiếu một trong hai, server MUST từ chối với mã lỗi riêng và không tạo gì. Danh mục lý do MUST đọc từ dữ liệu quản lý, không cứng trong code (Principle III). Hồ sơ cũ ở Hoàn thành không lập hoặc duyệt Rev mới. **Implemented (#956).** Rev mới ở Chi tiết lấy quyết định khách theo FR-058 trước khi gửi duyệt IFC.
- **FR-032** (Implemented): Mỗi bản vẽ MUST có tối đa một Rev đang làm. Server MUST từ chối lập Rev thứ hai khi Rev đang làm chưa phát hành hoặc chưa hủy. Rev mới MUST giữ nguyên mã bản vẽ, nhận số Rev bằng số Rev đang hiển thị của bản trước cộng một (R1, R2), có tệp riêng và đi lại các bước: vẽ, duyệt nội bộ, khách duyệt, phát hành IFC qua luồng ở FR-018. Bước khách duyệt MUST dùng cơ chế hiện có của FR-014: Thiết kế mở một đợt trình Thiết kế chi tiết mới của hồ sơ, và Rev chỉ phát hành khi khách duyệt đợt đó kèm biên bản BB-02. Rev do mọi lý do đều qua bước này.
- **FR-033** (Implemented): Trong lúc Rev mới đang làm, bản đang phát hành MUST còn hiệu lực: còn trong danh sách chọn bản vẽ của công việc thi công, và mở, tải được đúng tệp đã phát hành ở công trường và Cung ứng. Rev mới chưa phát hành MUST NOT hiện ở công trường. Rev bị hủy (chuyển Từ chối, trạng thái hiện có của bản vẽ) hoặc không được duyệt MUST giữ bản cũ còn hiệu lực. Rev mới MUST NOT đổi bộ môn của bản vẽ, vì mã bản vẽ phải giữ nguyên.
- **FR-034** (Implemented): Khi Rev mới Đã phát hành, bản cũ MUST tự chuyển Hết hiệu lực trong cùng giao dịch phát hành. Bản Hết hiệu lực MUST NOT còn trong danh sách chọn bản vẽ của công việc thi công. Công việc đang gắn bản cũ MUST vẫn liệt kê bản cũ kèm nhãn **Hết hiệu lực** và nút chuyển sang Rev mới, mở và tải được đúng tệp cũ, và hệ thống MUST NOT tự đổi liên kết. Chuyển là lưu lại danh sách liên kết của công việc (có kiểm soát đồng thời hiện có): server MUST cho giữ bản Hết hiệu lực đã gắn, từ chối thêm mới bản Hết hiệu lực, và từ chối đổi liên kết của công việc đã hoàn thành hoặc đã hủy. Hệ thống MUST ghi người và thời điểm của liên kết mới. Gate khởi công và Thi công theo `005-construction` MUST coi Rev mới đã phát hành là bản hiện hành, bản cũ Hết hiệu lực không làm gate rớt.
- **FR-035** (Implemented): Khi Rev mới Đã phát hành, hệ thống MUST thông báo trong ứng dụng cho người nhận gói IFC của bản cũ, Chỉ huy trưởng của dự án (người ghi trong tiến độ CM đã công bố mới nhất; dự án chưa có thì bỏ qua nhóm này và ghi nhật ký) và người phụ trách các công việc thi công đang gắn bản cũ, mỗi người một lần. Người khác MUST NOT nhận. Thông báo nêu mã bản vẽ, Rev mới và lý do. Việc gửi email cho mọi luồng duyệt do issue #571 quyết định, không thuộc yêu cầu này.
- **FR-036** (Implemented): Bản Hết hiệu lực MUST xem được trong lịch sử với đúng tệp đã phát hành (khớp mã băm lúc phát hành). Server MUST NOT có thao tác xóa, ghi đè hoặc thay tệp của bản Đã phát hành hay Hết hiệu lực, kể cả với quyền Xóa và quản trị viên. Xóa vĩnh viễn cả hồ sơ giữ quy trình xóa aggregate của hiến pháp.
- **FR-037** (Implemented): Lý do của Rev mới MUST ghi vào revision hiện có. KPI thiết kế MUST tiếp tục tính lỗi theo cài đặt ADMIN "lý do sửa bản vẽ tính là lỗi nội bộ" (`009-reports-kpi`): mặc định Rev do Lỗi nội bộ có tính, Rev do Yêu cầu khách hàng không tính. Server MUST NOT cứng mã lý do trong phép tính KPI. Cách tính KPI không đổi: lý do của Rev ghi trên bản vẽ được sửa (bản cũ) và tính theo kỳ KPI đã khóa như revision hiện có; Rev mới là bản ghi riêng, tính khi được duyệt.
- **FR-038** (Implemented): Mỗi công việc tiến độ thiết kế MUST có mức ưu tiên Thấp, Trung bình, Cao hoặc Khẩn cấp, mặc định Trung bình (kể cả công việc đã có). Người giữ quyền `design.schedule.manage` và người phụ trách công việc MUST đổi nhanh được khi công việc chưa hoàn thành (người quản lý vẫn sửa được trong hộp Sửa); server MUST từ chối người khác. Mỗi lần đổi mức theo FR-051 (lý do bắt buộc, không duyệt, có lịch sử). Tiến độ thiết kế MUST hiện mức và lọc được theo mức; công việc Cao hoặc Khẩn cấp vào mục Việc ưu tiên của Việc của tôi (spec 001 FR-049).
- **FR-041** (Implemented): Khi Kinh doanh tạo hồ sơ từ Cơ hội, hệ thống MUST gửi thông báo trong ứng dụng (mẫu `design-project.created`, sửa được ở trang mẫu thông báo) cho những người đã được ghi trên hồ sơ và cho mọi người dùng đang hoạt động giữ quyền `design.projects.receive-new`, trừ người tạo. Quyền này mặc định thuộc Trưởng bộ phận Thiết kế và Design Manager; quản trị viên thêm hoặc bớt ở ma trận vai trò. Thông báo dẫn tới hồ sơ để chỉ định Chủ nhiệm thiết kế. Lỗi gửi thông báo không làm hỏng việc tạo hồ sơ.
- **FR-042** (Implemented): Người giữ quyền `design.records.hard-delete` (và quản lý được hồ sơ) MUST xóa vĩnh viễn được một hồ sơ thiết kế từ danh sách. `GET /api/design-projects/{id}/deletion-impact` cho bảng ảnh hưởng; `DELETE /api/design-projects/{id}` nhận `planToken` và mã xác nhận, tính lại kế hoạch trong lúc xóa; sai mã trả 400, kế hoạch đã đổi trả 409. Quyền mặc định chỉ có Super Admin; cấp thêm ở ma trận vai trò. Hồ sơ đã Hủy MUST vẫn xóa vĩnh viễn được: nút Xóa hiện ở mọi trạng thái của hồ sơ (issue #658, B13). Tệp được quản lý của hồ sơ (tài liệu thiết kế cơ sở, bản vẽ thi công) MUST được dọn ngay trong luồng xóa, không bắt người dùng xóa tay từng tệp: bảng ảnh hưởng ghi nhóm Sẽ xóa, và tệp bị xóa cùng hồ sơ. Chỉ chặn khi đường dẫn tệp không an toàn hoặc tệp còn được bản ghi ngoài hồ sơ dùng chung. Hồ sơ QA/QC của Dự án gắn với đợt phát hành IFC của hồ sơ chỉ bị gỡ liên kết, vẫn giữ nguyên.
- **FR-052** (Implemented): Thẻ đợt trình nội bộ ở tab Duyệt MUST liệt kê Người nhận nội bộ mỗi người một dòng, kèm vai trò. Dòng của Chủ nhiệm hồ sơ MUST nổi bật và mang nhãn Người duyệt, kể cả khi Chủ nhiệm không nằm trong danh sách nhận. Người nhận khác chỉ góp ý, không duyệt (issue #658). **Implemented (#956).** Quy tắc thẻ này áp dụng cho đợt trình nội bộ. Đợt ghi trực tiếp theo FR-058 không có người nhận nội bộ.
- **FR-040** (Implemented): Khi hồ sơ được tạo từ Cơ hội, hệ thống MUST gắn sẵn hợp đồng bán ra đã ký của Cơ hội, cùng Dự án, chưa gắn hồ sơ nào (mới ký nhất nếu có nhiều). Chưa có hợp đồng đã ký thì để trống. Người dùng đổi hoặc gỡ ở hồ sơ; mỗi hợp đồng vẫn chỉ gắn một hồ sơ. Chủ sản phẩm chốt 15/12/2026, issue #658 B11. **Implemented (#956).** Form tạo từ Cơ hội dùng quy tắc chọn hợp đồng ở FR-056. Gợi ý theo quy tắc cũ chỉ điền sẵn trên form Cơ hội. Gửi trống thì không gắn hợp đồng.
- **FR-053** (Implemented; tên và vị trí tab theo #950): Tab tiến độ thiết kế MUST mang tên "Lập kế hoạch công việc", đứng ngay sau Tổng quan, và đường dẫn `?tab=schedule` MUST vẫn mở đúng tab. Tab MUST hiện Gantt nhóm theo giai đoạn, có cây công việc cha con, khung của mốc và kéo thả theo FR-081 của `001-projects`. Gantt này thay dòng thời gian phẳng trước đây.
  - Góp ý: phản hồi NICON 30/12/2026 dòng 59. Kết luận: theo góp ý. Đây là nhãn và thứ tự tab, không đổi quyền, trạng thái, bước duyệt hay dữ liệu.

- **FR-054** (Implemented). Menu Thiết kế bỏ Chờ tôi duyệt và thêm Bản vẽ hoàn công, dẫn tới `/admin/construction/asbuilt` theo quyền `construction.asbuilt.view` và phạm vi dự án của API. Danh sách thiết kế bỏ tab Hoàn thành. Hồ sơ cũ ở giai đoạn Hoàn thành (`Completed`) vẫn hiện đúng nhãn trong Tất cả giai đoạn. Hệ thống không chuyển hồ sơ sang giai đoạn này. Người duyệt vào hộp chung từ Việc của tôi, tab Tổng quan, mục Chờ tôi duyệt. Giữ `/admin/design-approvals`, API hộp duyệt và liên kết email. Hộp chung gồm đầu việc thiết kế, đợt góp ý và gói IFC.
- **FR-055** (Implemented). Ý tưởng dùng phương án, Cơ sở dùng hồ sơ bộ môn, Chi tiết dùng bản vẽ và Rev. Mỗi thẻ hoặc dòng hiện tên tệp, trạng thái và ngày cập nhật. Quyền Sửa trên hồ sơ cho phép gắn, gỡ tệp Ý tưởng, ghi mục Không áp dụng, lập Rev và trả lời ý kiến cũ, theo điều kiện từng thao tác. Quyền Xem không cho ghi. Hộp tạo Cơ sở và Chi tiết cho chọn tệp tùy ý. Chọn tệp điền tên bỏ đuôi nếu ô Tên trống và chưa nhập thủ công. Giữ tên đã gõ khi thay tệp. Mã bản vẽ và số Rev giữ quy tắc hiện có. Nếu tải lỗi sau khi tạo, giữ bản ghi, báo tệp chưa lên và chỉ nút tải lại trên bản ghi. Giữ cách hiện tên tệp trong Ý tưởng. Phương án thuộc toàn hồ sơ nên cần quyền Sửa toàn hồ sơ. Quyền Sửa theo bộ môn chỉ áp dụng cho bản ghi đúng bộ môn. Người xem được hồ sơ nhưng thiếu quyền Sửa nhận 403 khi lập Rev, gắn hoặc gỡ tệp, đặt hoặc gỡ mục Không áp dụng hay trả lời ý kiến.
- **FR-056** (Implemented). Thứ tự ô là Khách hàng, Tên dự án, Hợp đồng, Chủ nhiệm, Chủ trì, Người trực tiếp thực hiện, Ngày bắt đầu, Hạn hoàn thành, Ghi chú. Tên dự án là ô chọn Dự án theo khách và phạm vi truy cập, tìm theo mã hoặc tên. Nguồn tạo, người tạo và phòng tạo không phải điều kiện lọc. Server lấy tên hồ sơ mới từ Dự án. Form Sửa vẫn cho đổi tên. Hợp đồng tùy chọn, thuộc khách, cùng Dự án hoặc chưa gắn Dự án, và chưa gắn hồ sơ khác. Hợp đồng đã gắn trả 409 `DESIGN_CREATE_CONTRACT_IN_USE`. Chọn hợp đồng sau giữ Dự án đã chọn. Chọn trước điền khách và Dự án theo hợp đồng nếu có. Ở form từ Cơ hội, chọn Dự án trước khi chọn hợp đồng. Người trực tiếp thực hiện chọn nhiều, tùy chọn, mặc định trống. Người tạo chọn đúng một vai trò cho từng dòng người thực hiện, gồm Kiến trúc sư, Kỹ sư kết cấu, Kỹ sư MEP hoặc Thiết kế nội thất. Server lưu hồ sơ, đội ngũ và lịch sử trong một giao dịch. Thành viên có phạm vi Thiết kế và quyền Xem, Tạo, Sửa theo FR-003. Nếu người được chọn ngừng hoạt động, bị trùng hoặc đã là Chủ nhiệm hay Chủ trì trên form, server nêu tên người đó và từ chối cả lần tạo. Tạo trực tiếp giữ `design.projects.manage`, `crm.opportunities.manage` và quyền quản lý đội Dự án. Lối Cơ hội giữ `crm.opportunities.manage` và `operations.projects.manage`, kiểm quyền quản lý đội khi gán người. Từ Cơ hội, gắn Dự án đã chọn và tạo hồ sơ trong cùng giao dịch. Nếu đã có hồ sơ chưa hủy và có quyền xem, chỉ hiện nút mở. Nếu thiếu quyền xem, GET trả trạng thái ẩn và POST từ chối với 403 `DESIGN_CREATE_DOSSIER_HIDDEN`. Nếu hồ sơ xuất hiện khi đang nhập, server trả hồ sơ đó với `created = false`, báo hợp đồng và đội ngũ vừa nhập chưa được áp dụng. Tạo trực tiếp bắt buộc `Idempotency-Key`. Gửi lại cùng khóa trả hồ sơ đã tạo. Khác khóa cho phép tạo thêm. Khi chọn Dự án, hiện mã hồ sơ đã có trong phạm vi xem. Cả hai lối gửi trống đều không gắn hợp đồng. Sau khi tạo, đổi người ở tab Đội ngũ. Phân công đội ngũ không cấp quyền duyệt, chốt giai đoạn hoặc phát hành IFC.
- **FR-057** (Implemented). Tổng quan hiện khách hàng, ba giai đoạn, tiến độ và Việc của tôi trong hồ sơ. Tiến trình hồ sơ giữ hướng dẫn bước kế tiếp cùng số việc chờ duyệt, việc quá hạn, đợt trình nội bộ và đợt đã trình khách. Phần trăm dùng `progressPercent` có trọng số của kế hoạch đúng hồ sơ. Thiếu trọng số thì hiện Chưa tính được, nêu lý do và dẫn tới tab kế hoạch theo FR-053. Server chỉ trả việc giao cho người đăng nhập trong hồ sơ đang mở. Việc do mình tạo và giao người khác không tính. `NotStarted` hiện Chưa làm. `Completed` đã được duyệt hiện Đã xong. Các trường hợp còn lại hiện Đang làm, kèm Chờ duyệt, Bị trả lại và lý do, Tạm dừng hoặc Chờ bộ phận khác khi có. Mỗi việc hiện hạn và nhãn Quá hạn khi trễ. Việc chưa xong đứng trước, theo hạn gần nhất. Nếu trống, báo người xem chưa được giao việc trong hồ sơ này. Dùng `operations.projects.view` và quyền xem hồ sơ. Kiểm người thực hiện có quyền xem kế hoạch của hồ sơ. Nếu thiếu quyền phân hệ thì chỉ cách cấp qua ADMIN để họ xem việc được giao.
  - Người được giao nhiều việc có thể xem các trang tiếp theo trong **Việc của tôi**.
- **FR-058** (Implemented). Hoàn thành giai đoạn và ghi quyết định khách. Một migration thêm bốn cột cho phép trống theo mục 3. Giữ dữ liệu cũ.

1. Tab Ý tưởng, Cơ sở, Chi tiết MUST có nút "Hoàn thành giai đoạn", thay nút Trình duyệt, nút chốt phương án và nút mở Thiết kế chi tiết. Hộp thoại hiện tệp sẽ chốt, phần còn thiếu, và ba kết quả: Khách đồng ý, Khách yêu cầu sửa, Khách từ chối.
   - **Chọn phương án (B9):** ở Ý tưởng, ô đầu tiên của hộp thoại là "Phương án khách đã xem", gồm các phương án chưa bị loại, kèm số Rev mới nhất. Chỉ điền sẵn khi còn đúng một phương án. Mỗi lần ghi cho một phương án. Với Khách đồng ý, hộp thoại nêu tên các phương án sẽ bị loại.
2. **Khách đồng ý** MUST có biên bản nghiệm thu đã ký (TK-M03 cho phương án Ý tưởng, BB-02 cho hồ sơ Cơ sở và Chi tiết), người ký và ngày ký, theo FR-011. Chỉ có tệp thiết kế thì chưa đủ.
   - **Đồng bộ (B7):** biên bản MUST đã đồng bộ lên Drive trước khi ghi (FR-008). Chưa đồng bộ thì trả 409 `DESIGN_STAGE_ACCEPTANCE_NOT_SYNCED`, không ghi gì. Hộp thoại hiện trạng thái và nút thử lại. Biên bản đã tải vẫn còn để chọn khi mở lại. Cổng mở Chi tiết và cổng IFC kiểm lại biên bản khi xử lý. Cả hai lối ghi quyết định diễn giải ngày ký theo múi giờ ADMIN đặt.
   - **Lưu bằng chứng.** Kho tài liệu Dự án chặn xóa biên bản khách duyệt đã gắn với đợt trình. Người có quyền xem mở hồ sơ Thiết kế để tra biên bản và lịch sử duyệt.
3. **Yêu cầu sửa** và **Từ chối (B5)** dùng cùng ô nhập ở cả ba giai đoạn. Bắt buộc: lý do (tối đa 4.000 ký tự), người nói (200), kênh (80), ngày nói (không ở tương lai theo múi giờ ADMIN đặt). Không bắt buộc: nguồn bằng chứng (1.000), vì lời nói qua điện thoại không có tài liệu. Thiếu hoặc sai ô nào thì trả 400 `DESIGN_STAGE_DECISION_INVALID` kèm tên ô.
   - Lưu vào bốn cột mới, cho phép trống, trên `DesignReview`: `ClientDecisionSpeaker`, `ClientDecisionChannel`, `ClientDecisionStatedOn`, `ClientDecisionEvidenceSource`. `ClientDecisionNote` chỉ chứa lý do. `ClientDecidedAt` vẫn là lúc ghi.
   - Đường cũ `client-decision` MUST dùng cùng ô và cùng kiểm tra, vì đợt đang mở cũng mất chỗ ghi người nói khi FR-060 có hiệu lực.
   - Tệp chính trong đợt Cơ sở hoặc Chi tiết đang chờ quyết định khách được giữ đến khi ghi quyết định. Nếu tệp đã bị thay từ trước, vẫn ghi được Yêu cầu sửa hoặc Từ chối trên đợt đó và giữ thông tin bộ tệp đã trình. Khách đồng ý vẫn cần bộ tệp còn khớp.
   - Hồ sơ giữ giai đoạn. Rev Ý tưởng đã trình bị khóa và lập được Rev mới theo FR-007.
   - **Cơ sở và Chi tiết sau khi khách yêu cầu sửa hoặc từ chối (B6):** server không đổi trạng thái và không khóa bản ghi. Bản đã trình khách vẫn không hủy được (FR-019); bản không dùng nữa thì chuyển Từ chối bằng thao tác sẵn có. Muốn sửa thì thay tệp hoặc trả về bước đang làm, rồi duyệt nội bộ lại. Trình lại Cơ sở hoặc Chi tiết cần đủ điều kiện ở mục 5 và có thể dùng tệp cũ. Ý tưởng phải lập Rev mới theo FR-007 trước lần trình tiếp theo vì Rev đã trình bị khóa. Trả lại nội bộ giữ quy tắc lập Rev hiện có.
4. Server MUST ghi trong một giao dịch: một đợt trình với bộ tệp và mã băm, thời điểm trình khách, quyết định, người ghi, biên bản; mở đợt thu theo FR-012; rồi chuyển giai đoạn. Lỗi ở bất kỳ phần nào thì không ghi gì. Đợt này không có người nhận nội bộ và để trống thời điểm trình nội bộ.
5. Điều kiện theo giai đoạn:
   - Ý tưởng: phiên bản mới nhất của phương án được chọn, đủ checklist theo FR-006, không còn ý kiến khách chưa trả lời. Chốt một phương án thì loại các phương án khác (FR-008) và mở Cơ sở.
   - Cơ sở: mọi hồ sơ ở Đã duyệt nội bộ, Đang xin phép hoặc Đã được cấp phép, có tệp chính đồng bộ ở slot `file`. Khách đồng ý thì phải phủ Kiến trúc, Kết cấu, MEP (FR-009), rồi mở Chi tiết. Hai kết quả kia cần ít nhất một hồ sơ.
   - Chi tiết: mọi bản vẽ ở Đã duyệt hoặc Chờ IFC có tệp chính đồng bộ ở slot `file`, ít nhất một bản. Hộp thoại nêu bản vẽ chưa đưa vào. Bỏ qua bản đã hủy, bị từ chối hoặc đã phát hành khi lập danh sách. Không đổi giai đoạn và không phát hành IFC; gói IFC vẫn qua FR-014 và FR-018. Có Rev mới thì làm lại được. Bản đủ trạng thái mà thiếu tệp chính đồng bộ bị bỏ khỏi bộ tệp và nêu trong hộp thoại. Chặn nếu không còn bản vẽ đủ điều kiện. Biên bản tách riêng khỏi bộ tệp.
   - Khi duyệt IFC ở bước cuối, server dùng cùng khóa Dự án với hai lối ghi quyết định khách. Giữ khóa từ lúc kiểm quyết định mới nhất đến khi lưu phát hành.
   - **Duyệt nội bộ không cần đợt trình (B1):** hai giai đoạn này vẫn chỉ nhận bản đã duyệt. Người duyệt bấm Gửi duyệt rồi Duyệt ngay trên dòng bản ghi (`POST .../{id}/status`, có sẵn), cần quyền Sửa, là Chủ trì của hồ sơ, và có `design.basic.approve` hoặc `design.shop.approve`. Hộp thoại liệt kê bản chưa duyệt và dẫn tới dòng đó. FR-059 chỉ làm cho đợt lấy góp ý thành tùy chọn.
   - **Tải tệp cho bản đã duyệt (B1, B6):** Tải tệp cho bản ở Đã duyệt nội bộ, Đã duyệt hoặc Chờ IFC MUST đưa bản đó về Đang thiết kế trong cùng giao dịch, và báo cần duyệt lại. Lần duyệt sau ghi ngày duyệt mới. Hai trạng thái xin phép giữ nguyên khi thay tệp. Bản Đã phát hành không nhận tệp thay thế.
6. Đang có đợt ở Trình nội bộ, Sẵn sàng trình khách hoặc Đã trình khách của giai đoạn đó thì từ chối và dẫn tới đợt ấy để đi hết đường cũ. Đợt Nháp không chặn.
   - **Dùng lại lần khách đã đồng ý (B4):** Chỉ ở Ý tưởng và Cơ sở. Ở Ý tưởng, xét đợt ngoài Nháp mới nhất của Rev mới nhất thuộc phương án đang chọn. Ở Cơ sở, xét đợt ngoài Nháp mới nhất của giai đoạn. Đợt đó MUST ở trạng thái Khách đồng ý, có biên bản hợp lệ và mã băm mọi tệp còn khớp. Bộ tệp Cơ sở đã ký MUST phủ đủ ba bộ môn.
   - Khi khớp, nút chỉ còn "Chuyển giai đoạn", cần đủ quyền như Khách đồng ý, không đòi biên bản, không tạo đợt và không mở đợt thu lần nữa. Server từ chối Yêu cầu sửa và Từ chối cho bộ đã ký này (`DESIGN_STAGE_DECISION_INVALID`), và chỉ lối đi: chọn phương án khác ở Ý tưởng, thay tệp ở Cơ sở, hoặc chuyển tiếp rồi ghi yêu cầu ở giai đoạn sau.
   - Không khớp thì ba kết quả hoạt động bình thường và cần biên bản mới.
   - Nếu phiên bản Ý tưởng đã khóa và không dùng lại được TK-M03, lập phiên bản mới để trình lại.
7. Client gửi danh sách tệp đang hiện. Khác danh sách server tính lại thì trả 409. Gửi lại cùng khóa trả kết quả cũ. Hai lần gửi cùng lượt xem trước không tạo hai đợt. Ở Chi tiết, lặp bộ tệp đã ký trả kết quả hiện có nếu biên bản còn hợp lệ. Nếu biên bản cũ mất đồng bộ, người có quyền chốt có thể ghi lần mới với BB-02 đã đồng bộ và giữ nguyên bộ bản vẽ. Sau yêu cầu sửa hoặc từ chối, Cơ sở và Chi tiết có thể dùng tệp cũ ở lần trình lại có chủ ý. Ý tưởng phải dùng Rev mới. Rev hoặc bộ tệp mới có thể tạo đợt mới.
8. Mã lỗi: `DESIGN_STAGE_NOT_CURRENT`, `DESIGN_STAGE_FILES_MISSING`, `DESIGN_STAGE_FILES_CHANGED`, `DESIGN_STAGE_REVIEW_OPEN`, `DESIGN_STAGE_ACCEPTANCE_REQUIRED`, `DESIGN_STAGE_ACCEPTANCE_NOT_SYNCED`, `DESIGN_STAGE_FEEDBACK_OPEN`, `DESIGN_STAGE_DECISION_INVALID`, `DESIGN_STAGE_FORBIDDEN`. Thông báo nêu đúng phần thiếu và bước kế tiếp.

**Quyền theo kết quả (B2, B3)**

| Kết quả | Người ghi được |
|---|---|
| Yêu cầu sửa, Từ chối | Quyền Sửa trên hồ sơ (Chủ nhiệm và Chủ trì luôn có) |
| Khách đồng ý, Chuyển giai đoạn | Quyền Sửa, là Chủ trì của hồ sơ theo `CanApproveDesignProjectAsync`, và có `design.concepts.finalize`, `design.basic.approve` hoặc `design.shop.approve` theo giai đoạn |

- Quyền chỉ xem mọi dự án không thay được quyền Sửa (FR-010). Người thiếu quyền vẫn thấy Khách đồng ý ở dạng khóa, kèm tên Chủ trì cần nhờ.
- Đường cũ giữ URI và điều kiện: ghi quyết định cần quyền Sửa, chốt phương án như hiện tại. Riêng `unlock-shop-drawing` MUST kiểm thêm `design.basic.approve` ở server.
- Không đổi quyền mặc định. ADMIN cấp thêm ở ma trận vai trò.

- **FR-059** (Implemented). Tab Trình duyệt trong nhóm Phối hợp của hồ sơ tiếp tục cho lấy góp ý nội bộ, trả lại và xem lịch sử. Đây là luồng tùy chọn ở cả ba giai đoạn. Giữ đợt cũ, người nhận, góp ý, email, hộp duyệt và quyền tải tệp của người nhận theo FR-010 và FR-052.
- **FR-060** (Implemented). Nút trên thẻ phương án mang tên Hồ sơ và chỉ mở phần tệp. Yêu cầu cần sửa ghi ngay bằng Khách yêu cầu sửa theo FR-058. Lời khách chưa cần sửa ghi trong ô Ghi chú của hồ sơ hoặc bản vẽ và không chặn bước nào. Server ngừng nhận ghi mới qua `POST .../revisions/{revisionId}/feedback` và giữ dữ liệu `ConceptFeedback`. Tab Trình duyệt hiện ý kiến cũ, người nói, kênh, nguồn bằng chứng, phản hồi và kết quả theo quyền xem hồ sơ. Quyền Sửa cho trả lời tại đó. Ý kiến cũ chưa trả lời chỉ chặn trình và chốt. Vẫn lập Rev theo FR-007. Người có quyền tự ghi phản hồi.

### Key Entities

- **DesignProject (Hồ sơ thiết kế)**: gắn Dự án, giai đoạn, Chủ nhiệm, Chủ trì, ngày bắt đầu và hạn.
- **ConceptOption, BasicDesignDoc, DrawingRevision**: phương án ý tưởng, hồ sơ cơ sở theo bộ môn, bản vẽ chi tiết và revision.
- **Design task**: công việc tiến độ thiết kế, người thực hiện, người duyệt, CC, thuê ngoài.
- **Design review (trình duyệt)**: đợt trình nội bộ, người nhận, góp ý, quyết định khách, biên bản.
- **Rev của bản vẽ đã phát hành (Implemented, issue #512)**: cùng mã bản vẽ, số Rev, lý do, nội dung thay đổi, tệp riêng, trạng thái; bản cũ chuyển Hết hiệu lực khi Rev mới Đã phát hành và giữ nguyên tệp đã phát hành.
- **IFC release**: đợt phát hành, bản vẽ, người nhận Cung ứng, xác nhận. Implemented (#511, migration `AddIfcReleaseApproval`): thêm trạng thái Chờ kiểm tra và Chờ duyệt, chuỗi bước duyệt đã chốt lúc gửi, người gửi và thời điểm gửi, lịch sử quyết định từng bước (người, thời điểm, lý do trả lại, duyệt thay).

## Success Criteria

### Measurable Outcomes

- **SC-001**: 0 đợt IFC ở Đã phát hành khi revision Chi tiết mới nhất chưa có quyết định Khách đã duyệt kèm biên bản.
- **SC-002**: 0 công việc thiết kế Đã duyệt mà người duyệt trùng người thực hiện.
- **SC-003**: 100% quyết định Khách đã duyệt có biên bản đã ký, người ký phía khách và ngày ký.
- **SC-004**: Mọi lần đóng hồ sơ có lý do, người đóng và ngày đóng.
- **SC-005** (Implemented): 0 gói IFC ở Đã phát hành khi chưa có quyết định của người được chọn và giữ quyền ở mọi bước trong chuỗi đã chốt (hoặc người giữ cùng quyền được họ ủy quyền), qua mọi đường gọi, kể cả API trực tiếp.
- **SC-006** (Implemented): 100% gói bị trả lại có lý do, người lập nhận thông báo kèm lý do, và lịch sử ghi người trả.
- **SC-007** (Implemented): 100% lần gửi bị chặn vì không ai thuộc vai trò của một bước nêu đúng tên bước cần sửa.
- **SC-008** (Implemented): 0 gói IFC có một người quyết định hai bước, trực tiếp hay duyệt thay.
- **SC-009** (Implemented): 0 bản vẽ Hết hiệu lực còn chọn được cho công việc thi công, và 100% công việc đang gắn bản Hết hiệu lực hiện nhãn cùng nút chuyển sang Rev mới.
- **SC-010** (Implemented): 100% bản Đã phát hành hoặc Hết hiệu lực giữ đúng tệp đã phát hành, mã băm không đổi sau khi Rev mới phát hành.
- **SC-011** (Implemented): 100% Rev mới có lý do từ danh mục và nội dung thay đổi.
- **SC-012** (Implemented, FR-054). Không còn tab Hoàn thành. Hồ sơ `Completed` cũ vẫn hiện ở Tất cả giai đoạn. Kiểm tra mở được hoàn công theo quyền và cả hai lối vào hộp duyệt (Việc của tôi và liên kết cũ).
- **SC-013** (Implemented, FR-055). Người có quyền Sửa xử lý tệp và Rev Ý tưởng theo điều kiện. Người chỉ xem bị chặn khi gọi API ghi. Thử đặt tên thủ công, thay tệp và tải lại sau lỗi ở cả Cơ sở và Chi tiết.
- **SC-014** (Implemented, FR-056). Tạo được hồ sơ thứ hai trước hợp đồng. Cả hai lối tạo lấy tên từ Dự án và lưu đúng đội ngũ. Gửi lặp cùng khóa trả cùng hồ sơ. Từ Cơ hội có sẵn hồ sơ thì trả hồ sơ đó. Một thành viên không hợp lệ làm lần tạo để lại 0 hồ sơ, thành viên và dòng lịch sử mới.
- **SC-015** (Implemented, FR-057). Với hai người và hai hồ sơ cùng Dự án, Việc của tôi trong hồ sơ chỉ hiện việc đúng người và hồ sơ. Việc chưa được duyệt không tính là Đã xong. Phần trăm khớp kế hoạch hoặc hiện Chưa tính được.
- **SC-016** (Implemented, FR-058, FR-059). Kiểm cả ba kết quả, quyền, biên bản thiếu hoặc chưa đồng bộ, bộ tệp đổi, đợt đang mở, đợt đã ký được dùng lại, gửi lặp và lỗi giữa giao dịch. Mỗi lần thành công hợp lệ ghi tối đa một đợt trình và mở mỗi đợt thu đủ điều kiện một lần. Luồng góp ý cũ vẫn dùng được và IFC vẫn đi qua duyệt riêng.
- **SC-017** (Implemented, FR-060). API cũ ghi 0 ý kiến mới. Mọi ý kiến cũ vẫn đọc và trả lời được theo quyền. Ý kiến chưa trả lời chặn trình và chốt. Lập Rev mới theo FR-007 vẫn thực hiện được.

## Clarifications

### Quyết định #956, ngày 01/01/2027

Vấn đề. Kỹ sư có quyền Sửa chưa gắn được tệp Ý tưởng qua cổng cũ. Người ghi quyết định phải đi qua đợt góp ý, kể cả khi không cần góp ý. [Issue #956](https://github.com/daonguyen1610/Nihome31042025/issues/956)

Ngoài phạm vi. Tổng hợp và xuất hoàn công ở phân hệ Thi công. Giữ tab kế hoạch theo FR-053 và luồng xác nhận đầu việc theo FR-020.

Rủi ro còn lại. Tệp thay ở Cơ sở đang xin phép hoặc đã được cấp phép vẫn theo quy tắc duyệt nội bộ hiện có. Mã băm đổi làm mất giá trị của bằng chứng khách đã ký cho tệp cũ.

| Quy tắc | Dòng NICON và kết luận | Lý do, phương án đã bác và nguồn |
|---|---|---|
| FR-054 | Dòng 55, B13. Điều chỉnh. Bỏ mục chờ duyệt trong menu Thiết kế và mở danh sách hoàn công riêng. | Bác đổi tên tab vì hồ sơ IFC chưa phải bản hoàn công. Giữ hộp chung và liên kết cũ để người duyệt còn thấy đầu việc. [Procore My Open Items](https://v2.support.procore.com/product-manuals/home-project/tutorials/about-the-project-home-page), [Autodesk Handover](https://help.autodesk.com/cloudhelp/ENU/Docs-Admin/files/project-administration/handover/use-handover/assemble-package/Handover_Assemble_Package_Build.html) |
| FR-055 | Dòng 56 và 60, B13 và B16. Theo, dùng loại bản ghi hiện có. | Điền tên từ tệp, giữ lịch sử Rev. Bác thêm phương án ở Cơ sở và Chi tiết hoặc suy mã bản vẽ từ tên tệp. [Procore Drawing Revisions](https://support.procore.com/products/online/user-guide/project-level/drawings/tutorials/upload-drawing-revisions), [Aconex Update Documents](https://help.aconex.com/documents/update-document/) |
| FR-056 | Dòng 57, B14. Theo thứ tự ô và chọn nhiều người. B8 giữ một lối mở hồ sơ từ Cơ hội, cho tạo thêm từ danh sách. | Chọn vai trò theo từng người. Bác lọc theo phòng hoặc người tạo Dự án vì dữ liệu không chứng minh nguồn. Bác tạo bản thứ hai từ Cơ hội để tránh trùng do gửi lại. Bác chặn nhiều hồ sơ hợp lệ ở form trực tiếp. [Procore Bulk Add Users](https://v2.support.procore.com/product-manuals/directory-project/tutorials/bulk-add-users-and-companies-to-a-project-directory) |
| FR-057 | Dòng 58 và 59, B15. Theo, dùng kế hoạch đã giao. | Hạn và người được giao xác định việc của người xem. Bác tính việc chờ duyệt là đã xong hoặc hiện 0% khi thiếu trọng số. [Procore My Open Items](https://v2.support.procore.com/product-manuals/home-project/tutorials/about-the-project-home-page), [Procore Tasks](https://support.procore.com/products/online/user-guide/project-level/tasks/tutorials/add-a-task) |
| FR-058 | Dòng 60, B16. Điều chỉnh theo B1 đến B7 và B9. Một thao tác ghi quyết định, giữ chữ ký và quyền chốt. | Giữ kiểm duyệt bản ghi, phạm vi Chủ trì và bằng chứng dùng cho M-05, IFC. Các lựa chọn đã bác ghi dưới bảng. [Procore Close a Submittal](https://support.procore.com/products/online/user-guide/project-level/submittals/tutorials/close-a-submittal), [Procore Submittal Revision](https://support.procore.com/products/online/user-guide/project-level/submittals/tutorials/create-a-submittal-revision), [Procore Respond to a Submittal](https://support.procore.com/products/online/user-guide/project-level/submittals/tutorials/respond-to-a-submittal-as-an-approver), [Autodesk Reviews](https://help.autodesk.com/cloudhelp/ENU/Docs-Reviews/files/getting-started-reviews/Reviews_Create_Edit.html) |
| FR-059 | Dòng 60, B16. Điều chỉnh, giữ góp ý tùy chọn. | Bác xóa đợt trình, hộp duyệt và đường tải bằng chứng. Đợt đang mở cần đi hết đường cũ. [Procore Submittals](https://support.procore.com/products/online/user-guide/project-level/submittals/best-practices-submittals), [Autodesk Reviews](https://help.autodesk.com/cloudhelp/ENU/Docs-Reviews/files/getting-started-reviews/Reviews_Create_Edit.html) |
| FR-060 | Dòng 55 và 60, B13 và B16. Theo việc bỏ mục ý kiến trên thẻ, giữ lịch sử. | Bác xóa ý kiến cũ hoặc tự điền phản hồi vì sẽ mất bằng chứng hoặc bỏ qua việc cần xử lý. [Procore Submittals](https://support.procore.com/products/online/user-guide/project-level/submittals/best-practices-submittals) |

Phương án đã bác cho FR-058.

- B1. Bỏ kiểm duyệt bản ghi hoặc tự duyệt khi Hoàn thành sẽ đưa tệp chưa kiểm vào bộ khách ký và làm mất dấu người duyệt.
- B2 và B3. Chỉ cho Chủ nhiệm ghi quyết định sẽ chặn nhóm có quyền Sửa. Chỉ kiểm quyền ma trận khi chốt sẽ bỏ phạm vi Chủ trì.
- B4. Luôn bắt ký lại gây lặp. Ghi đè quyết định của bộ đã ký làm mất căn cứ đợt thu.
- B5. Ghép dữ liệu khách vào ghi chú làm mất trường riêng. Bắt buộc nguồn bằng chứng gây vướng cho cuộc gọi.
- B6. Khóa hoặc trả mọi bản về Đang thiết kế buộc duyệt lại cả bản khách không góp ý.
- B7. Ghi quyết định trước khi đồng bộ có thể mở đợt thu khi biên bản chưa sẵn sàng.
- B9. Nút trên từng thẻ tạo nhiều thao tác chính trên một màn hình.

Nguồn góp ý. [Biên bản NICON, dòng 53 đến 60](../../docs/Nicon/MoMs/2026-12-30/Phan_hoi_web_Nicon_30-12-2026.md#L53-L60)

### Session 2026-12-06

- Q: Khách duyệt Rev mới của bản vẽ đã phát hành IFC thế nào (issue #512)? → A: Mở một đợt trình Thiết kế chi tiết mới của hồ sơ, Rev phát hành khi khách duyệt đợt đó kèm BB-02, đúng FR-014. Mọi lý do Rev đều qua bước này, không có lý do miễn khách duyệt. (Chủ sản phẩm, 06/12/2026)

### Session 2026-12-05

- Q: Ai duyệt một bước của phát hành IFC? → A: Người đang hoạt động giữ quyền của bước và được người gửi chọn. PM chính của dự án, Chủ nhiệm của hồ sơ, vai trò và phòng không quyết định (13/12/2026, #634). Ủy quyền duyệt hiện có vẫn cho người giữ cùng quyền duyệt, lịch sử ghi "duyệt thay". Áp dụng: FR-024, FR-029, User Story 7 và 9, Edge Cases.
- Q: Một người giữ cả hai quyền của luồng thì sao? → A: Chỉ được chọn ở một bước; bước còn lại cần người khác (`IFC_APPROVER_TWICE`). Áp dụng: FR-024, User Story 7 kịch bản 6, Edge Cases.
- Q: Một người quyết định mấy bước của cùng một gói? → A: Một bước, dù trực tiếp hay qua duyệt thay. Quyết định thứ hai của người đó (hoặc của người duyệt thay cho họ) bị server từ chối với mã lỗi ổn định. Áp dụng: FR-024, User Story 9 kịch bản 6, Edge Cases.
- Q: ADMIN thêm hoặc đổi bước thì ai duyệt? → A: Người gửi chọn một người giữ quyền của bước lúc gửi, chỉ người đó duyệt bước, giống luồng duyệt báo giá. Áp dụng: FR-023, FR-024, User Story 7 kịch bản 8.
- Q: Người được chọn vắng và chưa ủy quyền thì sao? → A: Gói chờ. Người lập rút gói về Nháp và chọn người khác giữ quyền. Không có quyền quản trị phát hành thay. Nhắc quá hạn theo SLA giờ của bước trong luồng. Áp dụng: FR-030, Edge Cases.
- Q: Có bước nào bắt buộc hoặc bỏ qua được không? → A: ADMIN cấu hình số bước và quyền của từng bước (tối đa 3). Server không bỏ qua bước nào; người lập không được chọn chính mình. Áp dụng: FR-023, FR-024, User Story 7, SC-005.
- Q: Ai là "người lập" không được duyệt? → A: Người tạo gói và người bấm gửi gần nhất, không phải mọi người từng sửa gói. Khi gửi lại, người gửi gần nhất ghi đè người gửi cũ, nên người gửi ở lần trước duyệt được lần sau (chủ sản phẩm chấp nhận). Áp dụng: FR-024, Edge Cases.
- Q: Người lập cũng giữ quyền của một bước thì sao? → A: Không được chọn chính mình; phải chọn người khác giữ quyền đó, hoặc không ai thì `APPROVAL_NO_HOLDER`. Chức danh Chủ nhiệm hay Chủ trì của hồ sơ không đổi điều này. Áp dụng: FR-024.
- Q: ADMIN có được bỏ bước kiểm tra khỏi luồng duyệt IFC không? → A: Được. Không bước nào bắt buộc theo vai trò; chỉ cần còn ít nhất một bước.

## Assumptions
- Lập Rev mới (issue #512, `Implemented`): quyền thao tác là quyền Sửa trên hồ sơ (FR-003), vì issue chưa nêu quyền riêng. Chủ sản phẩm đổi được.
- Công việc thi công đã hoàn thành hoặc đã nghiệm thu giữ nguyên liên kết bản cũ và không hiện nút chuyển (giả định, issue chưa nêu). Chủ sản phẩm đổi được.
- Thông báo Hết hiệu lực chỉ gửi trong ứng dụng qua cơ chế thông báo hiện có. Email theo issue #571.

- Khách không đăng nhập hay ký qua cổng. Biên bản ký được tải lên và đồng bộ lên Drive (`008-documents-drive`).
- Tiến độ tổng thể nhập từ MS Project hoặc Excel ở Dự án (CRM lập khung, Thiết kế chi tiết hóa trong khung theo quyết định 31/10/2026), không nhập ở tab Lập kế hoạch công việc của hồ sơ thiết kế.
- Menu gọi là **Hồ Sơ Thiết Kế** theo quyết định 31/10/2026.
- Phát hành IFC qua duyệt (issue #511, #634, `Implemented`): trên bản ghi hồ sơ thiết kế, trường cũ tên "PM" thực chất là Chủ nhiệm (FR-002). Luồng duyệt IFC không dùng trường đó để chọn người duyệt.
- Người lập là người tạo gói và người bấm Gửi duyệt phát hành gần nhất (xem Clarifications). Cả hai đều không duyệt. Người gửi cần quyền sửa gói như hôm nay, không cần quyền phát hành.
- Quyền `design.ifc.release` vẫn là điều kiện cần để duyệt, nhưng không còn đủ để phát hành. Đã kiểm tra quyền mặc định trong `rbac-defaults.json` ngày 05/12/2026: Chủ nhiệm thiết kế (`design.**`), PM (`design.ifc.**`) và Trưởng bộ phận Thiết kế (`design.**`) đều có quyền này, nên luồng mặc định chạy được. Người duyệt thấy và duyệt gói qua Chờ tôi duyệt, không cần thuộc đội thiết kế của hồ sơ.
- Trạng thái theo vị trí bước: Chờ kiểm tra khi còn bước sau bước hiện tại, Chờ duyệt khi bước hiện tại là bước cuối. Luồng mặc định hai bước cho đúng hai trạng thái của issue #511. Luồng một bước đi thẳng vào Chờ duyệt.
- Người duyệt từng bước do người gửi chọn từ những người giữ quyền của bước, và chốt lúc gửi cùng chuỗi bước.
- Gói giữ Chờ duyệt khi kiểm tra lại thất bại. Không tự trả về Nháp.
- Ủy quyền duyệt dùng thêm một loại phiếu mới "Phát hành IFC". Ủy quyền không giới hạn loại phiếu tự bao gồm loại này. Ủy quyền chỉ chọn một số loại thì người ủy quyền cần chọn thêm.
- Gói IFC thêm bốn cột và một bảng quyết định, cần một migration. Trạng thái lưu dạng chuỗi nên hai giá trị mới không đổi cột. Migration là `AddIfcReleaseApproval`.
- Luồng IFC chọn người duyệt theo vai trò hoặc nhóm vai trò của từng bước (chủ sản phẩm quyết ngày 18/12/2026), không theo hồ sơ hay dự án; mỗi bước một người do người gửi chọn.
- Hai gói cùng chứa một bản vẽ và được duyệt đúng cùng lúc có thể cùng phát hành bản vẽ đó: rủi ro còn lại, chấp nhận vì kiểm tra lúc duyệt đã chặn trường hợp thường và code hôm nay đã có khoảng trống này.
- Đã giao (Implemented): migration cho các cột và bảng mới, giao diện gửi duyệt, panel duyệt, trang `/admin/ifc-releases/:id`, test đơn vị và test tích hợp qua HTTP (đường chính, người sai bước, duyệt thay, khóa gói, phiên bản cũ, hủy gói kèm lý do). E2E trình duyệt của luồng này cần Google Drive nối sẵn nên tự bỏ qua khi thiếu.

## Khác biệt với tài liệu khách hàng

Nguồn: `Gop_y_lap_trinh_v2` câu 6 và 7, QT-04 trong `docs/Nicon/MoMs/2026-11-19/`.

- **Implemented**: Khách yêu cầu phát hành IFC qua ba bước: KTS lập, Chủ nhiệm thiết kế kiểm tra, PM phê duyệt. Đã giao đủ ba bước theo FR-018 và FR-021 đến FR-030 (issue #511): migration, server, giao diện và test.
- **Implemented**: Không xóa bản ghi con của hồ sơ thiết kế. Bản nháp chưa trình nội bộ thì Hủy kèm lý do (FR-019, N-03); đã trình khách hoặc phát hành IFC thì chỉ thay bằng Rev mới và bản cũ chuyển "Hết hiệu lực". Đóng cả bộ hồ sơ đã có (FR-016). Phần Rev mới và Hết hiệu lực ở công trường: FR-031 đến FR-037 (issue #512, M-05).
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
