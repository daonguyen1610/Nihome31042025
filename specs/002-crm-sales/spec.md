# Module Specification: CRM, Báo giá, Đấu thầu, Khảo sát, Hợp đồng

**Module**: 002-crm-sales (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-12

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
| Cổng 1, phiếu đánh giá cơ hội PH-01 | Implemented | Chủ sản phẩm xác nhận người duyệt mặc định thay NICON ngày 10/12/2026 (xem User Story 2) |
| Báo giá: Suất đầu tư, BOQ, phiên bản, Excel 4 ngôn ngữ, gửi khách | Implemented | |
| Báo giá BOQ khi BOQ dự án mới nhất là Mẫu BOQ khác: nhập tay tổng giá trị (#575) | Implemented | FR-009a; spec 006 FR-004b |
| Luồng duyệt báo giá, Tài chính rà soát thương mại | Implemented | |
| Duyệt báo giá hai bước theo ma trận 19/11: một người phòng Kinh doanh có quyền duyệt, rồi một người Ban Giám đốc | Implemented | Issue #515 (epic #516), quyết định 05/12/2026. Người gửi chọn từng người; FR-027, FR-028 |
| Duyệt báo giá: người lập, người gửi và người phụ trách không duyệt, trả lại bắt buộc lý do và báo người gửi, mã lỗi ổn định | Implemented | Issue #515. FR-029, FR-030 |
| Đích duyệt "thành viên phòng ban" ở Cấu hình, Luồng duyệt (chỉ luồng báo giá) | Implemented | Issue #515. FR-032 |
| Báo giá chờ giữ chuỗi cũ, chuỗi dự phòng hai bước, Chờ tôi duyệt và duyệt thay cho cả hai bước | Implemented | Issue #515. FR-031 (phần chuỗi), FR-033 |
| Chuyển luồng duyệt báo giá của cài đặt hiện có sang luồng hai bước | Implemented | Migration `ConvertQuoteApprovalFlowToTwoSteps` chuyển luồng mặc định cũ chưa sửa; luồng ADMIN đã sửa giữ nguyên; FR-031 |
| Đấu thầu: 6 bước, checklist, kế hoạch, dự toán, nộp, kết quả, tỷ lệ trúng | Implemented | Cổng 2 (Trưởng bộ phận Kinh doanh kiểm tra, rồi BGĐ duyệt) và ngưỡng biên lợi nhuận chặn nộp thầu: FR-012, issue #615 (K3) |
| Khảo sát: ảnh, video, điều kiện, PDF, thông báo lịch | Implemented | |
| Hợp đồng: vòng đời đầy đủ, phụ lục, đợt thanh toán, nhắc gia hạn, tái ký | Implemented | CRM, CM và Cung ứng dùng cùng màu cho từng trạng thái hợp đồng. |
| Xem xét hợp đồng bán ra trước khi ký (Pháp chế và Kế toán, TBP Kinh doanh, BGĐ) | Implemented | Quyết định 02/12/2026 |
| Bước duyệt hợp đồng mua vào theo hạn mức (TBP Cung ứng, PM hoặc BGĐ) | Implemented | Quyết định 09/12/2026 |
| Tiến độ tổng dự án: phiên bản, duyệt, nhập MS Project XML và Excel | Implemented | Mô tả ở `001-projects` |
| Email cho mọi bước của mọi luồng duyệt: bền vững, có công tắc bật tắt từng mẫu, người ủy quyền, CC, chặn người không có email, nhắc quá hạn | Implemented | Issue #571. Giai đoạn 1 đã giao: hàng đợi chung, worker, công tắc, ủy quyền, CC, chặn người thiếu email, cùng luồng ContractReview. Giai đoạn 2 đã giao ContractAppendix, OpportunityAssessment (Cổng 1) và TenderStage. Giai đoạn 3 đã giao TaskConfirmation, BoqRevision, MaterialRequest, VariationOrderCheck và VariationOrder. Giai đoạn 4 đã giao DesignTask, DesignReview, IfcRelease và nhắc quá hạn IfcRelease. Giai đoạn 5 (issue #613) đã giao Quote, InputPriceOffer, FinanceReview, WorkPackageBoq, CmSchedule và ProjectSchedule trên hàng đợi chung, nên cả 18 luồng có email; issue #529 thêm luồng thứ 19, ProjectClosure (cổng 6 và 7 của dự án). Không còn mục Target: cảnh báo riêng cho người CC hoặc người gửi thiếu email không làm (FR-042, quyết định 16/12/2026). Xem FR-036 đến FR-043 |
| Gợi ý mẫu checklist theo loại và quy mô công trình | Implemented | Xem `004-permits` FR-012, FR-016 và FR-017 (#746). Pháp lý quyết định nội dung theo FR-013. |
| Lưu trữ, khôi phục, xóa vĩnh viễn Lead, Cơ hội, Báo giá, Khảo sát, Gói thầu, Hồ sơ năng lực (#739 đợt 5) | Implemented | User Story 8, FR-046 đến FR-052; `010-platform` FR-022 |
| Lưu trữ, khôi phục và xóa vĩnh viễn Khách hàng ([#739](https://github.com/daonguyen1610/Nihome31042025/issues/739), PR đầu của đợt 6) | Partial | User Story 9, FR-053 đến FR-057. Còn kiểm tra trên hệ thống chạy. |
| Thứ tự Dự án và nhãn Hợp đồng trong menu CRM (#954) | Implemented | Phần menu độc lập của FR-060. |
| Tab Đơn giá và mẫu BOQ trong Báo giá (#954) | Implemented | FR-065 và phần Báo giá của FR-060. |
| Tab Cơ hội trong Khách hàng và lập báo giá theo khách (#954) | Implemented | FR-059 và phần Cơ hội của FR-060. |
| Menu CRM, lập Báo giá từ Khách hàng, nhóm khách hàng, Khảo sát, Hợp đồng và hồ sơ năng lực (#954) | Implemented | FR-058 đến FR-067, User Story 10. |
| Giai đoạn, bộ lọc và tài liệu hợp đồng (#954) | Implemented | FR-063 và FR-064, User Story 10. |
| Báo giá từ tệp, duyệt nội bộ và ghi kết quả (#955) | Implemented | User Story 3 và 5, FR-006, FR-007, FR-026, FR-035, FR-068 đến FR-070 |
| Tạo gói thầu với hai trường và lập kế hoạch ngay trên gói (#955) | Implemented | User Story 4 và 11, FR-011, FR-012, FR-071 đến FR-074 |

## Sơ đồ luồng

Các sơ đồ mô tả những luồng bán hàng, lưu trữ và điều hướng CRM đã giao.

### Đường bán hàng tổng thể

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  L["Lead"] -->|"Chuyển thành Cơ hội:<br/>Dự án có mã tạm TMP"| O1["Cơ hội: Tiếp cận"]
  O1 --> O2["Khảo sát"]
  O2 --> G{"Cổng 1 đã qua?"}
  G -->|"Chưa"| P["Phiếu đánh giá PH-01"]
  P --> G
  G -->|"Rồi"| O3["Báo giá hoặc Đấu thầu"]
  O3 --> O4["Thương thảo"]
  O4 --> C["Hợp đồng đầu ra Đã ký"]
  C --> W["Cơ hội Won"]
  O1 -.->|"Thua, cần lý do và ghi<br/>chú"| LOST["Cơ hội Thua"]
  O2 -.-> LOST
  O3 -.-> LOST
  O4 -.-> LOST
```

Cơ hội chỉ đi lần lượt, không nhảy cóc và không lùi. Cơ hội từ Báo giá trở đi coi như đã qua Cổng 1.

### Cổng 1: đánh giá cơ hội

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Người phụ trách hoặc người<br/>xem mọi cơ hội lập phiếu<br/>PH-01"] --> B{"Đủ khảo sát và lý do cho<br/>rủi ro Cao?"}
  B -->|"Thiếu"| B1["Liệt kê mục thiếu, nút Bổ<br/>sung"]
  B1 --> A
  B -->|"Đủ"| C["Gửi duyệt"]
  C --> D["Bước 1 theo luồng cấu<br/>hình: kiểm tra"]
  D -->|"Trả lại kèm lý do"| A
  D --> E["Bước cuối theo luồng cấu<br/>hình: quyết định"]
  E -->|"Duyệt"| S{"Còn ít nhất một khảo sát<br/>đã hoàn thành, chưa lưu trữ?"}
  S -->|"Không"| E
  S -->|"Có"| F["Qua Cổng 1: mở Tạo báo<br/>giá, chuyển Báo giá/Đấu<br/>thầu, tạo hợp đồng"]
  F --> F1["Mã tạm TMP đổi thành mã<br/>PJ, ghi lịch sử đổi mã"]
  E -->|"Dừng, cần lý do thua"| G["Cơ hội Thua"]
```

Chủ sản phẩm xác nhận người duyệt mặc định thay NICON ngày 10/12/2026. Khi chưa cấu hình luồng, code dùng Trưởng bộ phận Kinh doanh kiểm tra rồi Ban Giám đốc duyệt; ADMIN đổi được ở Cài đặt, Luồng duyệt. Người gửi và người phụ trách Cơ hội không được duyệt.

### Giá báo giá theo phương thức BOQ

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Sales chọn phương thức BOQ"] --> B["Lấy BOQ dự án Đã duyệt mới<br/>nhất"]
  B --> C{"BOQ là Mẫu BOQ khác?"}
  C -->|"Không"| D["Chép dòng và đơn giá từ<br/>BOQ, không cho sửa dòng"]
  C -->|"Có"| E["Sales nhập tổng giá trị<br/>theo file BOQ, lớn hơn 0"]
  E -->|"Bỏ trống, bằng 0, âm<br/>hoặc quá lớn"| E1["Server từ chối:<br/>QUOTE_BOQ_MANUAL_SUBTOTAL_REQUIRED"]
  E1 --> E
  E -->|"Hợp lệ"| F["Một dòng mang tên file;<br/>chiết khấu và VAT tính<br/>trên số đã nhập"]
  D --> G["Gửi duyệt: BOQ phải còn là<br/>bản mới nhất"]
  F --> G
```

### Vòng đời Báo giá

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Nhap: Tải tệp hoặc lập giá
  Nhap --> ChoKD: Gửi duyệt, chọn một<br/>người mỗi bước
  ChoKD --> ChoBGD: Người Kinh doanh được<br/>chọn duyệt
  ChoKD --> Nhap: Trả lại, bắt buộc có<br/>lý do
  ChoKD --> Nhap: Người phụ trách hoặc<br/>người xem mọi báo giá<br/>rút về Nháp
  ChoBGD --> DaDuyet: Người Ban Giám đốc<br/>được chọn duyệt
  ChoBGD --> Nhap: Trả lại, bắt buộc có<br/>lý do
  ChoBGD --> Nhap: Người phụ trách hoặc<br/>người xem mọi báo giá<br/>rút về Nháp
  DaDuyet --> Nhap: Sửa giá sau duyệt
  DaDuyet --> DaGui: Suất đầu tư hoặc BOQ<br/>sau rà soát Tài chính
  DaDuyet --> DaChot: Ký hợp đồng nguồn
  DaGui --> DaChot: Ký hợp đồng nguồn
  HetHan --> DaChot: Ký hợp đồng nguồn<br/>Suất đầu tư hoặc BOQ
  DaDuyet --> KhongThanhCong: Ghi lý do
  DaGui --> KhongThanhCong: Ghi lý do
  HetHan --> KhongThanhCong: Ghi lý do
  DaGui --> HetHan
  HetHan --> DaDuyet: Gia hạn hiệu lực
  DaChot --> DaDuyet: Mở lại theo FR-045

  state "Nháp" as Nhap
  state "Chờ Kinh doanh kiểm tra" as ChoKD
  state "Chờ Ban Giám đốc phê duyệt" as ChoBGD
  state "Đã duyệt" as DaDuyet
  state "Đã gửi khách" as DaGui
  state "Đã chốt" as DaChot
  state "Không thành công" as KhongThanhCong
  state "Hết hạn" as HetHan
```

Báo giá còn có trạng thái Đã huỷ. Khi mở lại theo FR-045, trạng thái có thể là Đã duyệt, Đã gửi khách hoặc Hết hạn.

**Gia hạn hiệu lực (Implemented).** Trên trang chi tiết, người có quyền Duyệt báo giá có thể gia hạn báo giá Đã duyệt, Đã gửi khách hoặc Hết hạn. Hạn mới phải muộn hơn hạn hiện tại và sớm nhất là ngày mai theo múi giờ cài đặt (quyết định ủy quyền 27/12/2026). Lịch sử ghi hạn cũ, hạn mới và ghi chú của người gia hạn. Báo giá Hết hạn trở về Đã duyệt, hai trạng thái còn lại giữ nguyên.

Sơ đồ vẽ luồng mặc định hai bước (FR-027 đến FR-030). Mỗi bước do người gửi chọn một người khi Gửi duyệt; người lập, người gửi và người phụ trách báo giá không duyệt hay trả lại báo giá đó. Báo giá đang chờ không sửa được. Người ở bước nào trả lại cũng phải ghi lý do; báo giá về Nháp và người gửi nhận thông báo kèm lý do. ADMIN đổi được các bước ở Cấu hình, Luồng duyệt (tối đa 3 bước). Rút về Nháp không đòi lý do, làm được ở bất kỳ bước nào đang chờ, và lần gửi sau bắt đầu lại từ bước 1. Báo giá gửi trước thay đổi đi hết chuỗi cũ một bước (Trưởng phòng Cung ứng). Migration chuyển luồng một bước mặc định cũ chưa bị ADMIN sửa sang luồng hai bước; luồng ADMIN đã sửa giữ nguyên (FR-031).

Form mặc định tạo Nháp từ tệp. Báo giá tệp chỉ gửi duyệt nội bộ. Suất đầu tư và BOQ vẫn gửi khách sau khi Tài chính rà soát đúng phiên bản. Sau khi ký hợp đồng, báo giá sang Đã chốt. Hủy hoặc xóa vĩnh viễn hợp đồng đã ký cuối cùng áp dụng FR-045. Đã duyệt, Đã gửi khách và Hết hạn có thể chuyển sang Không thành công theo FR-070. Trạng thái và phiên bản khi sửa tệp theo FR-035 và FR-069.

### Đấu thầu: sáu bước

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  S1["1. Nhận thông tin"] --> S2["2. Lập kế hoạch đấu thầu"]
  S2 --> S3["3. Triển khai lập hồ sơ<br/>thầu"]
  S3 --> S4["4. Đánh giá hồ sơ thầu"]
  S4 --> G2{"Cổng 2: TBP Kinh doanh<br/>kiểm tra, rồi BGĐ duyệt"}
  G2 -->|"Đủ hồ sơ, dự án và hạn"| S5["5. Nộp thầu"]
  G2 -->|"Trả lại"| G2
  S5 -->|"Sửa dòng bắt buộc trước khi nộp"| G2
  S5 --> S6["6. Kết quả đấu thầu"]
  S6 -->|"Trúng"| W["Tạo cơ hội: về Thương thảo"]
  S6 -->|"Trượt"| X["Trượt"]
```

Trong luồng đã giao, bốn bước đầu cần duyệt chuyển bước. Người duyệt khác người gửi và người phụ trách gói thầu. Nộp thầu mở đầu bằng Cổng 2 (QT-00): Trưởng bộ phận Kinh doanh kiểm tra, rồi Ban giám đốc phê duyệt, mỗi bước một người do người gửi chọn. Nộp thầu cần đủ sáu điều kiện: nhóm kế hoạch hoàn thành, checklist bắt buộc, dự toán duyệt với biên lợi nhuận không thấp hơn ngưỡng, Dự án cùng Tài chính rà soát hồ sơ thầu, quyền nộp, qua Cổng 2 (đã duyệt tới bước Nộp thầu, rồi hai bước Cổng 2). Cổng 2 chỉ gửi duyệt được khi năm điều kiện còn lại đã đủ. Một bước trả lại (bắt buộc lý do) đưa Cổng 2 về bước kiểm tra của Trưởng bộ phận Kinh doanh. Sau khi nộp, hệ thống lưu bản chụp không sửa được.

Khách hàng và tên gói đủ để lưu và gửi duyệt chuyển bốn bước chuẩn bị. Người quản lý lập kế hoạch ngay trên gói và có thể giao nhóm công việc phòng ban sau khi có dự án. Cổng 2 và nộp cần ít nhất một dòng hồ sơ bắt buộc đã có tệp và xác nhận. Các điều kiện khác theo FR-012. Việc tùy chọn còn dở chỉ hiện cảnh báo. Khóa dòng bắt buộc trong lúc chờ Cổng 2. Mọi thay đổi dòng bắt buộc sau duyệt và trước nộp đưa Cổng 2 về bước đầu theo FR-074.

### Vòng đời Hợp đồng bán ra

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> BanNhap
  BanNhap --> XemXet: Gửi xem xét
  XemXet --> BanNhap: Một người trả lại, kèm<br/>lý do
  XemXet --> DaDuyet: Pháp chế, Kế toán,<br/>Trưởng bộ phận Kinh<br/>doanh, Ban Giám đốc<br/>đều duyệt
  DaDuyet --> DaKy: Có bản scan hợp đồng<br/>đã ký
  DaKy --> ThucHien: Có bản scan đã ký
  ThucHien --> TamDung
  TamDung --> ThucHien
  ThucHien --> QuyetToan: Có HD-04 và giá trị<br/>được Ban Giám đốc<br/>duyệt
  QuyetToan --> ThanhLy: Có HD-05, mọi đợt đã<br/>thanh toán và thu đủ<br/>giá trị quyết toán
  DaKy --> DaHuy: Huỷ kèm lý do, cần<br/>quyền huỷ hợp đồng đã<br/>ký
  ThucHien --> DaHuy: Huỷ kèm lý do, cần<br/>quyền huỷ hợp đồng đã<br/>ký
  TamDung --> DaHuy: Huỷ kèm lý do, cần<br/>quyền huỷ hợp đồng đã<br/>ký
  ThanhLy --> [*]

  state "Bản nháp" as BanNhap
  state "Đang xem xét" as XemXet
  state "Đã duyệt" as DaDuyet
  state "Đã ký" as DaKy
  state "Đang thực hiện" as ThucHien
  state "Tạm dừng" as TamDung
  state "Đã quyết toán" as QuyetToan
  state "Đã thanh lý" as ThanhLy
  state "Đã huỷ" as DaHuy
```

Khi đánh dấu Đã ký, Cơ hội sang Won, báo giá sang Đã chốt và Khách hàng sang Signed trong cùng lần lưu (FR-026). Cơ hội đã Thua giữ nguyên Thua. Gắn báo giá nguồn cho hợp đồng đã ký cũng chốt báo giá. Khi gỡ, thay nguồn, hủy hoặc xóa hợp đồng đã ký cuối cùng dùng báo giá, máy chủ mở lại báo giá theo FR-045. Hủy hợp đồng đã ký cần quyền riêng và lý do, và Cơ hội Won chỉ dựa vào hợp đồng đó quay về Đàm phán. Cạnh Đang thực hiện với Tạm dừng lấy từ danh sách trạng thái ở FR-015.

### Duyệt Hợp đồng mua vào theo hạn mức A

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Hợp đồng mua vào ở Bản<br/>nháp"] --> B["Gửi xem xét"]
  B --> C["Bước 1: Trưởng bộ phận<br/>Cung ứng kiểm tra"]
  C -->|"Trả lại kèm lý do"| A
  C --> D{"Giá trị đã đổi sang VND<br/>lớn hơn A, hoặc A trống?"}
  D -->|"Không"| E["Bước 2: PM duyệt"]
  D -->|"Có"| F["Bước 2: Ban Giám đốc duyệt"]
  E --> G["Đã duyệt: mới được đánh<br/>dấu Đã ký"]
  F --> G
```

Hạn mức A lấy từ Cài đặt (`ProcurementApprovalLimit`). Khi A trống, sơ đồ đi nhánh Ban giám đốc (`006-procurement-boq` FR-018a). Máy chủ chốt chuỗi lúc gửi xem xét. ADMIN sửa hai chuỗi trong Luồng duyệt. Bản nháp cần qua xem xét trước khi ký (`CONTRACT_REVIEW_REQUIRED`).

Hàng đợi email duyệt (giai đoạn 1 của FR-043, dùng cho ContractReview; giai đoạn 2 đến 5 thêm các luồng còn lại, nên cả 21 luồng dùng chung hàng đợi này). Email được ghi cùng giao dịch với bước duyệt.

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Pending: Bước duyệt lưu, email<br/>xếp hàng
  Pending --> Sending: Worker nhận dòng
  Sending --> Sent: Gửi thành công
  Sending --> Pending: Lỗi: thử lại sau 1, 5,<br/>15, 60 phút
  Sending --> NeedsAction: Lỗi lần thứ 5, người<br/>nhận đổi, địa chỉ sai,<br/>hoặc kẹt quá 10 phút
  NeedsAction --> Pending: ADMIN bấm Gửi lại
  Sent --> [*]
```

Người nhận hết hoạt động hoặc đổi email, và ủy quyền bị thu hồi, được kiểm lại ngay trước khi gửi. Người ở CC không còn đạt thì bị loại khỏi email và ghi vào danh sách bị bỏ qua; người ở To không đạt thì email chuyển Cần xử lý. Trạng thái Đã hủy (`Cancelled`) chỉ có ở email chép từ ba hàng đợi cũ khi chuyển dữ liệu (giai đoạn 5); worker không gửi và không gửi lại email này.

Bước 1 của xem xét có hai người: Pháp chế duyệt trước, rồi Kế toán, cả hai phải duyệt. Hợp đồng mua vào có chuỗi riêng theo hạn mức A (FR-024).

### Lưu trữ hồ sơ bán hàng (Implemented)

Áp dụng cho Lead, Cơ hội, Báo giá, Khảo sát, Gói thầu và Hồ sơ năng lực.

```mermaid
flowchart LR
  A[Đang dùng] -->|Lưu trữ kèm lý do| C{Còn hồ sơ đang dùng phụ thuộc<br/>hoặc đang chờ duyệt?}
  C -->|Có| A
  C -->|Không| B[Đã lưu trữ, chỉ xem]
  B -->|Chọn Khôi phục| R{"Còn hạn, không vướng tác vụ xóa<br/>và hồ sơ cha cần thiết còn hoạt động?"}
  R -->|Không, báo lý do| B
  R -->|Có, trả đúng trạng thái cũ| A
  B -->|Người có quyền xóa vĩnh viễn| E{Gói thầu đã rời Đang chuẩn bị<br/>hoặc còn hồ sơ chặn?}
  E -->|Có| B
  E -->|Không, nhập mã xác nhận| D[Xóa vĩnh viễn]
  P[Xóa vĩnh viễn Dự án] -->|Còn Khảo sát chưa lưu trữ: bị chặn| A
  P -->|Khảo sát là bằng chứng Cổng 1,<br/>còn tệp hoặc thư mục Drive chặn| B
  P -->|Khảo sát đã lưu trữ khác đi cùng| D
```

### Đổi số điện thoại chính của khách hàng cá nhân (FR-055a)

```mermaid
flowchart TD
  A["Thêm, sửa hoặc xóa người liên hệ"] --> B{"Số điện thoại chính có đổi?"}
  B -->|Không| S[Lưu thay đổi]
  B -->|Có| C{"Trùng số chính của khách cá nhân khác, kể cả khách đã lưu trữ?"}
  C -->|Không| S
  C -->|Có| D[Hiện hộp thoại báo trùng]
  D -->|Nhập lý do và xác nhận| S
  D -->|Hủy| E[Giữ nguyên hồ sơ]
```

### Lưu trữ Khách hàng (Partial)

Đã viết thao tác, giao diện và migration `AddCustomerArchive`. Còn kiểm tra luồng trên hệ thống chạy.

```mermaid
flowchart TD
  A[Đang dùng] -->|Lưu trữ kèm lý do| C{Còn việc mở, bảo hành hoặc tác vụ xóa liên quan?}
  C -->|Có, báo mục chặn| A
  C -->|Không| B[Đã lưu trữ, chỉ xem]
  B -->|Chọn Khôi phục| R{Tác vụ xóa đang chặn?}
  R -->|Có, báo lý do| B
  R -->|Không, giữ trạng thái quan hệ| A
  B -->|Xem ảnh hưởng| P{Còn hồ sơ hoặc tệp chặn?}
  P -->|Có, xử lý mục chặn| B
  P -->|Không, nhập mã xác nhận| D[Xóa vĩnh viễn]
```

### Mở tab Báo giá theo quyền (Implemented, #954, phần Báo giá của FR-060 và FR-065)

```mermaid
flowchart TD
  Menu["Mở menu CRM"] --> Quotes{"Có quyền xem Báo giá?"}
  Quotes -->|Có| QuoteTab["Hiện mục Báo giá và mở tab Báo giá"]
  Quotes -->|Không| Rates{"Có quyền xem Đơn giá?"}
  Rates -->|Có| RateTab["Hiện mục Báo giá và mở tab Đơn giá"]
  Rates -->|Không| Hide["Ẩn mục Báo giá"]
  QuoteTab --> Both{"Có quyền xem Đơn giá?"}
  Both -->|Có, chọn tab Đơn giá| RateTab
  Link["Mở URL Đơn giá cũ"] --> Legacy{"Có quyền xem Đơn giá?"}
  Legacy -->|Có| RateTab
  Legacy -->|Không| Deny["Từ chối truy cập"]
  RateTab --> Sections["Mở Suất đầu tư hoặc thư viện mẫu BOQ"]
```

### Mở tab Khách hàng, Lead và Cơ hội theo quyền (Implemented, #954, FR-058 và FR-060)

```mermaid
flowchart TD
  Menu["Mở menu CRM"] --> Customers["Xét quyền xem Khách hàng, Lead và Cơ hội"]
  Customers --> Perm{"Có quyền xem ít nhất một tab?"}
  Perm -->|Có| Tab["Mở tab được xem đầu tiên theo thứ tự Khách hàng, Lead, Cơ hội"]
  Perm -->|Không| Hide["Ẩn mục menu"]
  Link["Mở đường dẫn Cơ hội cũ hoặc đường dẫn duyệt"] --> Scope["Kiểm tra quyền và phạm vi của Cơ hội"]
  LeadLink["Mở đường dẫn Lead cũ"] --> LeadScope["Kiểm tra quyền xem Lead"]
  LeadScope --> LeadTab["Mở tab Lead và hồ sơ được chỉ định trong phạm vi xem"]
```

### Lập báo giá từ Khách hàng (Implemented, #954, FR-059)
```mermaid
flowchart TD
  Customer["Chọn Khách hàng chưa lưu trữ, có thể chọn Dự án để lọc"] --> Query["Máy chủ xét Cơ hội của khách trong phạm vi đã chọn"]
  Query --> Count{"Có bao nhiêu Cơ hội đủ điều kiện?"}
  Count -->|Một| Fill["Điền Cơ hội, hiện tên và dự án, cho đổi"]
  Count -->|Nhiều| Pick["Người dùng chọn Cơ hội"]
  Count -->|Không| Why{"Lý do đầu tiên"}
  Why -->|Chờ Cổng 1| Gate["Dẫn tới phiếu Cổng 1"]
  Why -->|Thiếu Dự án| Attach["Dẫn tới Cơ hội để gắn Dự án"]
  Why -->|Chưa có Cơ hội| Create["Tạo Cơ hội hoặc nêu quyền cần xin"]
  Why -->|Ngoài phạm vi hoặc đã đóng| Scope["Đổi bộ lọc hoặc chọn khách hàng khác"]
  Fill --> Save{"Khóa ghi, đọc lại: khách, dự án, lưu trữ, phạm vi"}
  Pick --> Save
  Save -->|Cổng 1 đạt, giai đoạn hợp lệ| Draft["Lưu Báo giá gắn với Cơ hội"]
  Save -->|Thắng, chưa có báo giá thắng| Draft
  Save -->|Thiếu điều kiện| Deny["Từ chối và nêu bước tiếp theo"]
```
### Xếp nhóm khách hàng (Implemented, #954, FR-061)

```mermaid
flowchart TD
  Visible["Lọc khách theo phạm vi xem, lưu trữ và các bộ lọc khác"] --> Running{"Có hợp đồng đầu ra đang chạy?"}
  Running -->|Có| Signed["Đã ký hợp đồng"]
  Running -->|Không| Done{"Có dự án Hoàn thành?"}
  Done -->|Có| Project["Hoàn thành dự án"]
  Done -->|Không| Closed{"Có hợp đồng đầu ra Đã quyết toán hoặc Đã thanh lý?"}
  Closed -->|Có| Signed
  Closed -->|Không| Quoted{"Có báo giá được tính?"}
  Quoted -->|Có| Quote["Có báo giá"]
  Quoted -->|Không| HasOpp{"Có Cơ hội?"}
  HasOpp -->|Có| Opp["Có cơ hội"]
  HasOpp -->|Không| None["Chưa có cơ hội"]
  Signed & Project & Quote & Opp & None --> Counts["Đếm khách theo nhóm"]
  Counts --> Filter["Lọc nhóm đã chọn rồi phân trang cho danh sách và bản xuất"]
```

### Xem tên khách trên Khảo sát (Implemented, #954, FR-062)

```mermaid
flowchart LR
  Read{"Được xem phiếu?"} -->|Có| Names["Lấy tên dự án và mã, tên khách của dự án"]
  Read -->|Không| Deny["Từ chối"]
  Names --> Link{"Mở được hồ sơ khách?"}
  Link -->|Có| Anchor["Hiện tên khách có đường dẫn"]
  Link -->|Không| Text["Hiện tên khách dạng chữ"]
  Names --> Export["Đưa hai tên vào bản xuất hiện có"]
```

### Xem giai đoạn và hồ sơ hợp đồng (Implemented, #954, FR-063, FR-064)

```mermaid
flowchart TD
  Open["Mở hợp đồng theo quyền xem"] --> Phase["Máy chủ tính giai đoạn từ trạng thái chi tiết"]
  Phase --> Warranty{"Hợp đồng đầu ra?"}
  Warranty -->|Có| Works{"Loại có thi công?"}
  Works -->|Có| Gate{"Đã quyết toán hoặc thanh lý, lập trước khi Cổng 6 duyệt, cổng có ngày?"}
  Gate -->|Có| Date["Hiện ngày hết bảo hành"]
  Gate -->|Không, đã quyết toán| Pending["Chưa bắt đầu bảo hành"]
  Works -->|Không, đã quyết toán| Exempt["Không áp dụng"]
  Open --> Docs["Tab Tài liệu: tệp và đường dẫn phụ lục"]
  Open -->|"Đánh dấu Đã ký, thiếu bản scan"| Scan["Mở tab Tài liệu và chọn sẵn loại bản scan đã ký"]
  Docs --> Manage{"Có quyền quản lý hợp đồng?"}
  Manage -->|Có| Kind["Chọn nhiều tệp, mặc định là tài liệu hỗ trợ"]
  Scan --> Validate
  Kind --> Validate["Máy chủ kiểm định dạng và dung lượng"]
  Validate -->|Hợp lệ| Store["Lưu tệp theo loại đã chọn"]
  Validate -->|Lỗi| Retry["Thử lại riêng tệp lỗi với loại đã chọn"]
  Store --> Evidence["Bước ký, quyết toán và thanh lý kiểm đúng loại bằng chứng"]
```

### Tải mẫu BOQ (Implemented, #954, FR-065)

```mermaid
flowchart TD
  Boq["Chọn mẫu trong hộp tải BOQ"] --> Other{"Mẫu BOQ khác?"}
  Other -->|Có| Disable["Tắt nút tải mẫu và hiện lý do dưới ô chọn"]
  Other -->|Không, trong Dự án| Project["Tải mẫu đang chọn từ API Dự án"]
  Other -->|Không, trong gói giá đầu vào| Library["Tải mẫu đang chọn từ API thư viện"]
```

### Tải hồ sơ năng lực (Implemented, #954, FR-066)

```mermaid
flowchart TD
  Limit["ADMIN lưu giới hạn mỗi tệp từ 1 đến 100 MB"] --> Read["Đọc giới hạn khi tạo, tải nhanh hoặc thay tệp"]
  Read --> Check{"Tệp hồ sơ năng lực vượt giới hạn hiện hành?"}
  Check -->|Có| Reject["Nêu giới hạn và cách xử lý"]
  Check -->|Không| Upload["Tải lên hoặc thay tệp theo quyền"]
```

## Clarifications

### Session 2026-12-27

Quyết định theo ủy quyền.

- Q: Cơ hội chỉ còn Hợp đồng đã hủy có lưu trữ được không? → A: Không. Mọi Hợp đồng đều chặn, vì Hợp đồng chỉ lưu trữ được ở đợt 6.
- Q: Gói việc phòng ban nào của Gói thầu hoặc Cơ hội tính là đang mở? → A: Gói việc chưa hoàn thành và chưa hủy.
- Q: Cơ hội với Báo giá thắng, hoặc với Gói thầu đã trúng, lưu trữ cái nào trước? → A: Báo giá và Gói thầu trước, Cơ hội sau. Khôi phục theo thứ tự ngược lại đối với Báo giá.
- Q: Mã đã cấp cho bản đã lưu trữ có được cấp lại không? → A: Không. Mã tiếp nối tính cả bản đã lưu trữ.
- Q: Khách hàng chỉ còn Cơ hội hoặc Gói thầu đã lưu trữ có xóa được không? → A: Không, như hiện tại; phải xóa vĩnh viễn hồ sơ đó trước.
- Q: Lead đã chuyển đổi có lưu trữ được không? → A: Được. Cơ hội và Khách hàng đã tạo giữ nguyên; không hoàn tác chuyển đổi khi Lead đang lưu trữ.
- Q: Báo giá còn gói việc phòng ban đang mở (hỏi giá đầu vào, rà soát Tài chính) có lưu trữ được không? → A: Không. Hoàn thành hoặc hủy gói việc trước, giống Cơ hội.
- Q: Báo giá đã gửi rồi bị hủy hoặc quay về Nháp thì ai lưu trữ được? → A: Quyền thêm tính theo trạng thái hiện tại.
- Q: Hoàn tác chuyển Lead khi Cơ hội tự tạo đã có ghi chú hoặc phiếu đánh giá Cổng 1? → A: Giữ Cơ hội, chỉ gỡ liên kết.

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

**Đã chốt (10/12/2026)**: câu M-01 (Góp ý lập trình v2, 19/11/2026) ghi Ban giám đốc duyệt Cổng 1. Chủ sản phẩm xác nhận thay NICON rằng mặc định hiện tại đúng: Trưởng bộ phận Kinh doanh kiểm tra, rồi Ban giám đốc duyệt. ADMIN đổi được ở Cài đặt, Luồng duyệt.

**Quyết định 12/12/2026** (theo yêu cầu của người dùng): bộ quy trình ISO ghi Sales lập PH-01 và Sales cùng Trưởng bộ phận Kinh doanh đánh giá rủi ro (QT-01 bước 2 và 4, ma trận duyệt "Đi tiếp / dừng cơ hội"), không ghi "chỉ người phụ trách". Nên phiếu được lập và gửi duyệt bởi người phụ trách Cơ hội hoặc người có quyền xem mọi cơ hội (mặc định: Trưởng bộ phận Kinh doanh, Admin, Super Admin). ADMIN đổi theo vai trò ở phân quyền. Một nhân viên Kinh doanh khác chỉ thấy cơ hội của mình nên không nhập hộ được.

Cơ hội ở Tiếp cận hoặc Khảo sát phải qua Cổng 1 trước khi tạo báo giá, chuyển Báo giá/Đấu thầu hoặc tạo hợp đồng.

**Why this priority**: chặn báo giá và hợp đồng cho cơ hội chưa được đánh giá rủi ro.

**Independent Test**: gửi phiếu thiếu mục, bổ sung, gửi duyệt, duyệt hai bước, kiểm tra nút Tạo Báo giá mở ra.

**Acceptance Scenarios**:

1. **Given** phiếu thiếu khảo sát hoàn thành hoặc có rủi ro Cao không ghi lý do, **When** Gửi duyệt, **Then** phiếu liệt kê từng mục thiếu kèm nút Bổ sung.
2. **Given** luồng chưa cấu hình, **Then** mặc định Trưởng bộ phận Kinh doanh kiểm tra rồi Ban Giám đốc duyệt.
3. **Given** người gửi hoặc người phụ trách cơ hội, **When** duyệt phiếu, **Then** server từ chối. Một người chỉ duyệt một bước.
4. **Given** bước cuối chọn Dừng, **Then** cần lý do thua và ghi chú, Cơ hội chuyển Thua.
5. **Given** Cơ hội chưa qua Cổng 1, **When** tạo hợp đồng, **Then** server chặn. Báo giá cũ vẫn xem được.
6. **Given** phiếu Cổng 1 ở Nháp của một Cơ hội do Sales A phụ trách, **When** Trưởng bộ phận Kinh doanh (có quyền xem mọi cơ hội) lưu hoặc gửi duyệt phiếu, **Then** được lưu và gửi. **When** Sales B, không phải người phụ trách và không xem được mọi cơ hội, lưu hoặc gửi duyệt, **Then** server từ chối `OPPORTUNITY_ASSESSMENT_OWNER_ONLY`. Người gửi vẫn không duyệt phiếu mình gửi (FR-005).

---

### User Story 3 - Tải, lập và duyệt báo giá (P1, Implemented #955)

Kinh doanh tải báo giá đã làm hoặc lập từ Suất đầu tư hay BOQ. Người gửi chọn người duyệt nội bộ. Báo giá đã duyệt có thể làm căn cứ cho hợp đồng.

**Why this priority**: báo giá là căn cứ giá của hợp đồng đầu ra.

**Kiểm thử độc lập.** Tải báo giá cho khách chưa có dự án, đi hết luồng duyệt rồi thay tệp chính. Làm lại với Suất đầu tư và BOQ để kiểm tra đường gửi khách qua Tài chính.

**Acceptance Scenarios**:

1. **Given** Cơ hội thuộc Dự án, **When** tạo báo giá, **Then** có bản nháp chưa có giá.
2. **Given** giá đầu vào Đã duyệt, còn hiệu lực, cùng dự án và cùng nhóm công việc Cung ứng, **When** chọn làm nguồn, **Then** tổng tiền được chụp lại. Sửa giá đầu vào sau đó không đổi giá đã báo.
3. **Given** phương thức Suất đầu tư, **When** chưa có bảng đơn giá áp dụng, **Then** form hiện ba bước thiết lập và liên kết tới Suất đầu tư trong tab Đơn giá theo FR-065.
4. **Given** phương thức BOQ và dự án có BOQ đã duyệt mới hơn bản đang dùng, **When** Gửi duyệt, **Then** server chặn.
5. **Given** chưa có rà soát thương mại Đã duyệt đúng phiên bản, **When** Gửi khách, **Then** server từ chối.
6. Báo giá tệp có thể duyệt khi chưa có Dự án. Báo giá lập từ Suất đầu tư hoặc BOQ vẫn cần Cơ hội đủ điều kiện đã gắn Dự án.
7. **Given** mạng lỗi và người dùng lưu lại, **Then** không tạo báo giá trùng.

Duyệt nội bộ theo ma trận phê duyệt 19/11/2026 (Implemented, issue #515; kịch bản 15 và việc chuyển luồng cũ đã giao):

8. **Given** cài đặt mới, hoặc luồng Duyệt báo giá còn là luồng mặc định mới, **When** Kinh doanh bấm Gửi duyệt, **Then** hộp thoại hiện đúng hai bước: "Phòng Kinh doanh kiểm tra" và "Ban Giám đốc phê duyệt". Người gửi chọn một người cho mỗi bước. Danh sách bước 1 là người đang hoạt động thuộc phòng Kinh doanh, có quyền xem và duyệt báo giá và email hợp lệ, không giới hạn ở Trưởng bộ phận. Danh sách bước 2 là người Ban Giám đốc đủ điều kiện tương tự. Người lập, người gửi và người phụ trách báo giá không có trong cả hai danh sách. Luồng không ghi tên người.
9. **Given** nhân viên phòng Kinh doanh không phải Trưởng bộ phận và ADMIN đã cấp quyền Duyệt báo giá cho vai trò của họ ở Phân quyền, **When** Kinh doanh mở Gửi duyệt, **Then** người đó có trong danh sách bước 1 mà không sửa luồng. Người chuyển phòng, nghỉ việc hoặc mất quyền rời danh sách mà không sửa luồng.
10. **Given** người gửi là Trưởng bộ phận Kinh doanh hoặc người duy nhất của phòng có quyền duyệt, **When** không còn ai khác, **Then** hộp thoại nói bước nào thiếu người, vì sao, và nhờ quản trị cấp quyền Duyệt báo giá cho vai trò của người phòng Kinh doanh ở Phân quyền hoặc kiểm tra Luồng duyệt. Không có người thay thế tự động.
11. **Given** báo giá chờ bước 1, **When** người Ban Giám đốc được chọn bấm Duyệt (kể cả gọi thẳng API), **Then** server từ chối `QUOTE_APPROVAL_NOT_YOUR_TURN`. Khi người bước 1 duyệt, báo giá sang bước 2, người Ban Giám đốc được chọn nhận email và thông báo kèm link. Khi người bước 2 duyệt, báo giá sang Đã duyệt, lịch sử ghi hai quyết định, người gửi nhận thông báo.
12. **Given** báo giá chờ duyệt, **When** người không được chọn cho bước hiện tại (Trưởng phòng Cung ứng, người Ban Giám đốc khác, nhân viên Kinh doanh khác) duyệt hoặc trả lại, **Then** server từ chối `QUOTE_APPROVAL_NOT_CHOSEN` và không lộ chi tiết ngoài quyền xem của họ. Một người ở hai bước bị từ chối `QUOTE_APPROVAL_PERSON_TWICE` lúc gửi. Người không đủ điều kiện, kể cả người phụ trách, bị chọn qua API lúc gửi thì bị `QUOTE_APPROVAL_STEP_INVALID_APPROVER`. Người lập báo giá cũng không có trong danh sách. Người được chọn mà là người lập, người gửi hoặc người phụ trách (báo giá chờ từ trước đợt này) bị `QUOTE_APPROVAL_AUTHOR` lúc duyệt hoặc trả lại, và báo giá không đổi. Người có quyền Duyệt báo giá nhưng không được xem báo giá đó nhận "không tìm thấy" như khi mở báo giá.
13. **Given** người của bước hiện tại trả lại báo giá, **When** không có lý do hoặc lý do chỉ có khoảng trắng, **Then** server từ chối `QUOTE_RETURN_REASON_REQUIRED` (kể cả gọi thẳng API), báo giá không đổi, thông báo nêu cần nhập lý do và cho ví dụ. Khi có lý do, báo giá về Nháp, chuỗi duyệt kết thúc, lịch sử ghi người trả lại, bước, thời điểm và lý do, người gửi nhận email và thông báo trong ứng dụng kèm lý do, mã báo giá và link. Rút lại báo giá không đòi lý do và không gửi thông báo.
14. **Given** báo giá đã bị trả lại, **When** người gửi sửa và gửi duyệt lại, **Then** hộp thoại Gửi duyệt dùng luồng Duyệt báo giá tại thời điểm gửi lại.
15. **Given** báo giá đã gửi duyệt trước thay đổi, **When** thay đổi được áp dụng, **Then** người duyệt, chuỗi và hạn của báo giá không đổi, và Trưởng phòng Cung ứng được chọn duyệt hoặc trả lại xong như trước. Báo giá chờ không có danh sách bước (gửi từ thời chưa có chuỗi) vẫn do Trưởng phòng Cung ứng duyệt. Trưởng phòng Cung ứng vẫn xem mọi báo giá nhưng không duyệt báo giá không chờ họ. Cài đặt hiện có còn là luồng mặc định cũ chưa sửa được migration chuyển sang hai bước; luồng ADMIN đã sửa giữ nguyên.
16. **Given** luồng Duyệt báo giá bị tắt, bị xóa hoặc không còn bước hợp lệ, **When** Kinh doanh bấm Gửi duyệt, **Then** hộp thoại hiện chuỗi dự phòng hai bước như luồng mới.
17. **Given** ADMIN mở Cấu hình, Luồng duyệt, **When** xem hoặc sửa luồng Duyệt báo giá, **Then** thấy hai bước mặc định mới, chọn được "Thành viên · Kinh doanh" cho một bước, và lưu được. Thêm bước thứ 4 bị `WORKFLOW_TOO_MANY_STEPS`; gán bước cho vai trò chưa có quyền xem và duyệt báo giá bị từ chối kèm danh sách bước cần sửa; đích "thành viên phòng ban" ở luồng khác bị `WORKFLOW_STEP_ANY_MEMBER_NOT_ALLOWED`. Sửa luồng chỉ áp dụng cho lần gửi duyệt sau; báo giá đang chờ giữ chuỗi lúc gửi.
18. **Given** người của bước 1 hoặc bước 2 vắng mặt và đã ủy quyền có thời hạn cho đồng nghiệp cùng vai trò (và cùng phòng với vai trò theo phòng), **When** người nhận mở báo giá đến lượt, **Then** thấy nút Duyệt và Trả lại, quyết định ghi là duyệt thay, và khung lịch sử duyệt thay hiện người nhận, người ủy quyền, hành động, ngày cho cả hai bước. Người nhận là người lập, người gửi hoặc người phụ trách báo giá không thấy báo giá trong Chờ tôi duyệt và bị từ chối khi gọi thẳng API (`QUOTE_APPROVAL_NOT_CHOSEN`, không có bản ghi duyệt thay). Ủy quyền hết hạn hoặc bị thu hồi thì không còn nút duyệt.
19. **Given** báo giá đang chờ duyệt ở bất kỳ bước nào, **When** ai đó sửa nội dung, **Then** server từ chối `QUOTE_PENDING_LOCKED` và trang không có nút Sửa. **When** người phụ trách bấm Rút về Nháp và xác nhận, **Then** báo giá về Nháp, chuỗi duyệt kết thúc, lịch sử ghi việc rút, không ai nhận thông báo trả lại; sửa xong, gửi duyệt lại từ bước 1. Trang đang mở đã cũ nhận 409 để tải lại.

Kịch bản #955 (**Implemented**)

- **US3.1.** Kinh doanh chọn khách đang dùng, tải một tệp và lưu Nháp. Dự án có thể chọn trong danh sách của khách, ghi tên hoặc để trống. Tên nhập chỉ hiện trên báo giá. Báo giá tệp chưa chọn Cơ hội có thể lưu và gửi duyệt mà không qua Cổng 1. Khách có Cơ hội mở thì form cảnh báo. Người duyệt thấy “Chưa gắn cơ hội”. Chọn Cơ hội khác khách hoặc chưa qua Cổng 1 thì bị từ chối.
- **US3.2.** Gửi duyệt báo giá tệp thiếu tệp chính, loại, giá trước thuế dương, chi phí dự kiến hoặc hạn hiệu lực thì máy chủ nêu trường cần sửa. Báo giá tệp đủ điều kiện và đạt ngưỡng biên đang áp dụng gửi được khi chưa có giá Cung ứng. Suất đầu tư lưu được khi chưa chọn giá Cung ứng. BOQ thiếu BOQ dự án đã duyệt bị máy chủ từ chối gửi duyệt.
- **US3.3.** Hộp thoại gửi duyệt yêu cầu chọn một người ở mỗi bước, kể cả khi chỉ còn một người. Nếu chỉ có người lập, người gửi hoặc người phụ trách, hệ thống chặn và nêu bước thiếu người. Người được chọn ở bước sau nhận lượt khi bước trước duyệt. API từ chối người chưa tới lượt và người bị loại.
- **US3.4.** Trong lúc chờ, API từ chối thêm, thay hoặc xóa mọi tệp của cả ba phương thức. Thay tệp chính của báo giá Đã duyệt hoặc Hết hạn tạo phiên bản Nháp mới. Thêm tệp đính kèm sau duyệt giữ trạng thái và phiên bản, có nhãn, người tải và thời điểm. Tệp được tạo đúng lúc hoặc trước lần gửi gần nhất vẫn tải được theo quyền và bị khóa xóa riêng. Bản chụp giữ tệp chính, mọi tệp đính kèm, giá, chi phí, người gửi, người được chọn, người thực tế quyết định và thời điểm.
- **US3.5.** Tab Tất cả vẫn có hồ sơ đã gửi hoặc đã chốt từ trước. API từ chối gửi báo giá tệp cho khách. Từ Đã duyệt, Đã gửi khách hoặc Hết hạn, ghi Không thành công với lý do tạo kết quả thua trong tháng ghi nhận. Máy chủ từ chối lý do chỉ có khoảng trắng hoặc báo giá đang gắn với hợp đồng chưa hủy. Bản ghi Từ chối cũ đổi nhãn và giữ kết quả thua.


---

### User Story 4 - Mở gói thầu và nộp qua Cổng 2 (P1, Implemented #955)

Kinh doanh hoặc QS lập gói thầu và theo dõi hồ sơ mời thầu (HSMT). Các phòng làm theo kế hoạch. Tài chính rà soát trước khi nộp. Quyền nộp và quyền ghi kết quả được cấp riêng.

**Why this priority**: là đường vào thứ hai của hợp đồng.

**Kiểm thử độc lập.** Tạo gói chỉ với khách và tên gói. Đi qua các bước chuẩn bị bằng đúng tài khoản gửi và duyệt, bổ sung dữ liệu ở Cổng 2, nộp rồi ghi kết quả.

**Kịch bản nghiệm thu**

1. **US4.1 (Implemented).** Form tạo theo thứ tự Tên khách hàng, Dự án, Tên gói thầu, Ngày nhận HSMT, Ngày mở thầu, Hạn nộp và Ghi chú. Chỉ khách hàng và tên gói có dấu bắt buộc. Khách chưa có dự án vẫn tạo được. Dự án hiện theo khách, hạn nộp có ghi “Cần trước Cổng 2”.
2. **US4.2 (Implemented).** Gói có hai trường đủ gửi và duyệt từng bước chuẩn bị. Người tạo, gửi và phụ trách bị loại khỏi danh sách và bị từ chối nếu gọi API phê duyệt. Nếu gói cũ đang chờ chính người tạo, người đó chỉ có thể trả lại kèm lý do để người gửi chọn lại. Khi thiếu dự án hoặc hạn nộp, màn hình cảnh báo trong bước chuẩn bị và máy chủ chặn lúc gửi Cổng 2. Hạn đã nhập có thể sửa, yêu cầu xóa về trống bị từ chối.
3. **US4.3 (Implemented).** Gói cũ có nguồn nhận, người tiếp nhận, mã tham chiếu, URL, nguồn thông tin, người phụ trách và lịch nhắc riêng vẫn giữ các giá trị khi lưu form bỏ qua chúng. Người dùng quản lý gói có thể chọn hoặc gỡ người phụ trách tại tab Thông tin. Gói chưa phân công có cảnh báo KPI và nhắc cho người tạo nếu có hạn. Gói chưa có hạn không phát lượt nhắc nộp.
4. **US4.4 (Implemented).** Người có quyền nộp gửi được Cổng 2 khi có hạn, dự án, dự toán và rà soát hợp lệ. Kế hoạch có ít nhất một dòng bắt buộc. Mọi dòng bắt buộc đều có tệp và xác nhận. Các nhóm công việc phòng ban còn hiệu lực đều Hoàn thành. Gói chưa giao nhóm nào vẫn qua điều kiện nhóm. Người gửi chọn người ở từng bước theo luồng đang dùng. Trả lại có lý do đưa Cổng 2 về bước đầu. API gửi Cổng 2 và nộp đều trả `DOSSIER_REQUIRED` nếu không có dòng bắt buộc, kể cả khi màn hình đã tải dữ liệu cũ.
5. Khi nộp thành công, bản chụp giữ phiên bản hồ sơ, dự toán, kế hoạch, rà soát, người nộp và thời điểm. Khi ghi Trúng rồi chọn Tạo cơ hội, Cơ hội về Thương thảo với giá trị từ dự toán đã duyệt mới nhất. Quyền ghi kết quả tách khỏi quyền nộp. Kỳ không có gói nộp hiện tỷ lệ trống.

---

### User Story 5 - Hợp đồng đầu ra: xem xét, ký, thực hiện, quyết toán (Priority: P1)

Hợp đồng bán ra qua xem xét nội bộ, ký có bản scan, thực hiện, quyết toán, thanh lý.

**Why this priority**: hợp đồng ký mở khóa pháp lý, thi công và phải thu.

**Independent Test**: đi qua mọi trạng thái bằng đúng vai trò, rồi thử từng bước vi phạm điều kiện.

**Acceptance Scenarios**:

1. **Given** hợp đồng bán ra ở Bản nháp, **Then** không có nút Đánh dấu Đã ký. Phải qua Đang xem xét và Đã duyệt.
2. **Given** bước 1 có Pháp chế và Kế toán, **When** chỉ một người duyệt, **Then** hợp đồng chưa sang Trưởng bộ phận Kinh doanh. Một người trả lại thì hợp đồng về Nháp, kèm lý do.
3. **Given** thiếu bản scan hợp đồng đã ký, **When** Đánh dấu Đã ký, **Then** hợp đồng giữ Bản nháp và ứng dụng mở tab Tài liệu.
4. **Given** hợp đồng thiết kế, thi công hoặc D&B chưa có hồ sơ pháp lý, **When** Chuyển Đang thực hiện, **Then** chuyển được.
5. **Given** thiếu HD-04 hoặc giá trị quyết toán chưa được BGĐ duyệt, **When** Ghi nhận quyết toán, **Then** server từ chối.
6. **Given** còn đợt thanh toán chưa Đã thanh toán, **When** Ghi nhận thanh lý, **Then** server từ chối. Đã thanh lý không sửa, không hủy được.
7. **Given** ngày không theo thứ tự ký, bắt đầu, kết thúc, **Then** server từ chối.
8. **Given** báo giá nguồn đã dùng cho một hợp đồng đang hiệu lực, **When** gắn vào hợp đồng khác, **Then** server từ chối.
9. **US5.1 (Implemented #955).** Người có quyền Gắn dự án gắn báo giá tệp Đã duyệt và còn hạn vào dự án đang dùng của cùng khách khi báo giá chưa liên kết bản ghi Dự án. Lịch sử ghi thao tác, phiên bản thương mại và kết quả duyệt giữ nguyên. Máy chủ từ chối dự án khác khách, Hoàn thành, Đã hủy hoặc ngoài phạm vi, báo giá đã có dự án hoặc người gọi thiếu quyền. Hợp đồng chọn được báo giá đủ điều kiện trước khi có rà soát. Máy chủ từ chối ký nếu báo giá tệp đã về Nháp, rà soát Tài chính thuộc bản trước hoặc chưa có scan hợp đồng đã ký. Khi ký đủ điều kiện, báo giá sang Đã chốt cùng lần lưu.
10. **US5.2 (Implemented #955).** Khi hủy hoặc xóa vĩnh viễn hợp đồng đã ký cuối cùng dùng báo giá, máy chủ trả báo giá về trạng thái trước khi chốt, hoặc Hết hạn nếu đã quá hạn. Ngày chốt được xóa và lịch sử ghi số hợp đồng và lý do. Báo giá tệp chưa gắn Cơ hội theo cùng quy tắc. Khi còn hợp đồng đã ký khác, báo giá vẫn Đã chốt.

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
   Hai điều kiện đo `access-width` (Bề rộng lối vào) và `site-elevation` (Cao độ nền), đơn vị mét, luôn có trên phiếu. Khi lưu từ form, một dòng mới đủ: server thêm điều kiện đo còn thiếu ở trạng thái Chưa biết, như mẫu Excel. File nhập vẫn phải có đủ hai dòng.
5. **Given** file Excel (.xlsx) theo mẫu tiếng Việt, **Then** nhân viên chỉ chọn Điều kiện, Tình trạng và Đơn vị từ danh sách; nhóm, mã và mã hạ tầng suy ra từ điều kiện đã chọn (danh sách hạ tầng lấy từ dữ liệu ADMIN), rồi hệ thống kiểm bằng đúng quy tắc của CSV. Lỗi nêu dòng và cột của tệp Excel bằng tên cột tiếng Việt (họp 12/12/2026, issue #640; `Implemented` khi PR giao). Cột đọc theo vị trí. `Open decision`: nhãn và tiêu đề mẫu bằng cả bốn ngôn ngữ (Principle VI).
5. **Given** PM, **Then** chỉ xem khảo sát. Kinh doanh có cả xem và quản lý.
6. **Given** phiếu chưa có ảnh hoặc video hiện trường (tệp PDF không tính), **When** bấm Ghi nhận đã khảo sát, **Then** server từ chối và nói cần tải ít nhất một ảnh hoặc video (QT-01 bước 3, issue #658 B2). Ảnh hoặc video cuối cùng của phiếu đã khảo sát không xóa được; mở lại phiếu trước. Phiếu đã ghi nhận trước thay đổi này giữ nguyên.

### User Story 8 - Lưu trữ thay cho xóa hồ sơ bán hàng (Priority: P2)

Nhân viên Kinh doanh xóa nhầm một Lead hay Báo giá thì lấy lại được. Danh sách, ô chọn và nhắc việc không còn hiện hồ sơ đã bỏ.

**Why this priority**: xóa cứng hiện làm mất hồ sơ và lịch sử bán hàng, không lấy lại được (#615 N1, #739).

**Independent Test**: bằng tài khoản Kinh doanh, lưu trữ một Báo giá nháp kèm lý do, kiểm tra nó rời danh sách và ô chọn, khôi phục, rồi bằng tài khoản quản trị xóa vĩnh viễn một bản đã lưu trữ.

**Acceptance Scenarios**:

1. **Given** Báo giá Nháp, **When** người có quyền lưu trữ nhập lý do và xác nhận, **Then** Báo giá rời danh sách đang dùng, hiện ở khung nhìn Đã lưu trữ kèm lý do và hạn khôi phục, và mọi thao tác ghi bị từ chối.
2. **Given** Cơ hội còn Báo giá đang dùng, **When** lưu trữ Cơ hội, **Then** server từ chối và nêu mã Báo giá cần lưu trữ trước.
3. **Given** Báo giá đang chờ duyệt, **When** lưu trữ, **Then** server từ chối và nói cần rút duyệt trước.
4. **Given** bản đã lưu trữ còn trong hạn, **When** khôi phục, **Then** hồ sơ trở lại đúng trạng thái, người phụ trách và liên kết trước khi lưu trữ.
5. **Given** Báo giá đã lưu trữ có Cơ hội cũng đã lưu trữ, **When** khôi phục Báo giá, **Then** server từ chối và nói cần khôi phục Cơ hội trước.
6. **Given** người chỉ có quyền quản lý, **When** xóa vĩnh viễn, **Then** server từ chối; người có quyền xóa vĩnh viễn xem được bảng ảnh hưởng và phải nhập mã.
7. **Given** Lead đã lưu trữ, **When** tới hạn phản hồi, **Then** không có email hay thông báo nhắc.
8. **Given** Gói thầu đã trúng và Cơ hội tạo từ nó, **When** người có đủ quyền lưu trữ Gói thầu rồi lưu trữ Cơ hội, **Then** cả hai vào lưu trữ; làm ngược thứ tự thì Cơ hội bị từ chối và nêu mã Gói thầu.
9. **Given** Cơ hội đã lưu trữ, **When** tạo Báo giá cho nó bằng API, **Then** server từ chối với `RECORD_ARCHIVED`.
10. **Given** Gói thầu Đang chuẩn bị còn gói việc phòng ban đang mở, **When** lưu trữ, **Then** server từ chối và nêu mã gói việc.
11. **Given** Dự án còn Khảo sát chưa lưu trữ, **When** xóa vĩnh viễn Dự án, **Then** bảng ảnh hưởng chặn và chỉ tới màn Khảo sát; Khảo sát đã lưu trữ thì bị xóa cùng Dự án và có dòng nhật ký riêng.

### User Story 9 - Lưu trữ Khách hàng đã ngừng dùng (Priority: P1, Partial)

Nhân viên Kinh doanh lưu trữ khách hàng của mình để bỏ khỏi danh sách đang dùng. Đồng nghiệp có quyền vẫn mở được hồ sơ cũ. Người có quyền xóa vĩnh viễn xem ảnh hưởng trước khi xác nhận.

1. Khách hàng chỉ còn hồ sơ đã đóng và một lịch gọi lại. Sau khi lưu trữ kèm lý do, khách hàng biến mất khỏi danh sách đang dùng, số đếm, bản xuất và ô chọn cho hồ sơ mới; hệ thống ngừng nhắc gọi và nhắc báo giá sắp hết hạn. Trang chi tiết vẫn mở được theo quyền xem và các hồ sơ liên quan hiện nhãn Đã lưu trữ.
2. Một hợp đồng đang xem xét, một phiếu bảo hành chưa đóng, một dự án còn hạn bảo hành hoặc một nhóm công việc chưa xong của Cơ hội đã Thua đều đủ để chặn lưu trữ. Máy chủ báo loại việc cần xử lý và chỉ nêu mã hồ sơ nếu người thao tác có quyền xem hồ sơ đó.
3. Người có quyền khôi phục khách hàng bất kỳ lúc nào và nhận lại đúng trạng thái, người phụ trách. Khách hàng ở trạng thái Ngưng vẫn giữ trạng thái đó và quy tắc nhắc cũ. Người ngoài phạm vi không thấy hồ sơ.
4. Hồ sơ nằm trong mục Đã lưu trữ cho đến khi được khôi phục hoặc xóa vĩnh viễn, không có hạn. Người có quyền xóa vĩnh viễn chỉ xóa được khi bảng ảnh hưởng hết mục chặn. Cơ hội đã đóng hoặc đã lưu trữ vẫn chặn xóa vĩnh viễn.
5. Nếu khách báo khiếu nại mới về dự án đã hoàn thành và khách hàng đã lưu trữ, nhân viên vẫn lập và xử lý phiếu theo QT-07. Khách hàng giữ trạng thái lưu trữ.
6. Doanh nghiệp đã lưu trữ hai năm trước quay lại với công trình mới. Khi nhân viên nhập mã số thuế cũ, thông báo đề nghị khôi phục khách cũ. Sau khi khôi phục, nhân viên lập Cơ hội mới trên cùng hồ sơ, và Ban giám đốc mở lại được Dự án Hoàn thành của khách khi cần.

7. Khách chỉ còn một báo giá Đã duyệt, còn hiệu lực và không gắn Cơ hội thì chưa lưu trữ được. Thông báo nêu các cách xử lý ở FR-054. Khi báo giá hết hạn, riêng báo giá này hết chặn lưu trữ. Báo giá đã lưu trữ vẫn chặn xóa vĩnh viễn khách và xuất hiện trong bảng ảnh hưởng theo quyền.

### User Story 10 - Làm việc theo menu và hồ sơ CRM mới (Implemented, #954)

**Acceptance Scenarios**:

1. **Given** hai Lead trùng số điện thoại, một đã chuyển đổi và một còn lịch sử chăm sóc, **When** mở tab Lead trong Khách hàng, **Then** cả hai còn nguyên ID, lịch sử và thao tác theo quyền. Lead chưa gắn khách cũng hiện theo phạm vi. Số Lead và KPI chuyển đổi bằng trước khi phát hành.
2. **Given** khách có Cơ hội đã qua Cổng 1 ở dự án A và Cơ hội của dự án B đang chờ duyệt, **When** chọn khách rồi chọn dự án B trong form Báo giá, **Then** form nêu tên và dẫn tới Cổng 1 của B. Khi bỏ lọc dự án, nếu A là lựa chọn duy nhất đủ điều kiện, form điền A, hiện tên và dự án, cho đổi. Khi có hai lựa chọn đủ điều kiện, ô Cơ hội để trống.
3. **Given** danh sách Cơ hội đủ điều kiện trống, **When** có Cơ hội chưa gắn Dự án, **Then** form dẫn tới Cơ hội để gắn. Nếu khách chưa có Cơ hội, form cho tạo khi có quyền quản lý hoặc nêu quyền cần xin. Mọi ô chọn người để trống cho đến khi người dùng chọn.
4. **Given** Cơ hội đủ điều kiện khi mở form, **When** gửi một khách hoặc dự án lệch, Cơ hội vừa lưu trữ, đổi giai đoạn hoặc mất quyền, **Then** máy chủ từ chối. Cơ hội Thắng chưa có báo giá thắng vẫn lập được một báo giá nếu đủ điều kiện.
5. **Given** người chỉ có quyền xem Lead, Cơ hội hoặc Đơn giá, **When** mở menu, **Then** thấy Khách hàng hoặc Báo giá và vào thẳng tab được xem. Tab thiếu quyền không hiện và không gọi API. Người được giao duyệt Cổng 1 mở được phiếu từ thông báo, email và Chờ tôi duyệt bằng quyền hiện hành. Các đường dẫn cũ trong FR-058, FR-059 và FR-065 mở được theo quyền.
6. **Given** khách có dự án Hoàn thành, báo giá mới và hợp đồng đầu ra đang chạy ngoài phạm vi đọc của một người xem khách, **When** hai người có phạm vi đọc hợp đồng khác nhau xem khách đó, **Then** cả hai thấy Đã ký hợp đồng. Khi hợp đồng đóng, cả hai thấy Hoàn thành dự án. Tên nhóm xuất hiện cùng nhãn Tạm ngưng nếu có. Tổng năm nhóm, danh sách và bản xuất khớp sau các bộ lọc khác.
7. **Given** một kỹ sư xem được phiếu Khảo sát nhưng thiếu quyền mở hồ sơ Khách hàng, **When** xem danh sách, thẻ điện thoại, chi tiết hoặc bản xuất, **Then** thấy tên khách và dự án từ chính Dự án của phiếu. Tên khách hiện dạng chữ, API chỉ thêm mã định danh và tên khách.
8. **Given** một hợp đồng vừa ký và một hợp đồng đầu ra đã quyết toán đang chờ Cổng 6, **When** xem danh sách hoặc chi tiết, **Then** hợp đồng trước hiện Đang thực hiện kèm Đã ký, hợp đồng sau hiện Hoàn thành và bảo hành kèm Chưa bắt đầu bảo hành. Ngày hết bảo hành chỉ hiện sau khi Cổng 6 đã duyệt và có ngày. Hợp đồng đầu vào đã quyết toán hiện Hoàn thành. Lọc Đã hủy đứng riêng và lọc theo trạng thái chi tiết vẫn dùng được.
9. **Given** người có quyền quản lý hợp đồng đã quyết toán, **When** tải nhiều tệp đúng định dạng và dung lượng cùng lúc, **Then** các tệp mặc định là tài liệu hỗ trợ, phụ lục đã lập hiện trạng thái và đường dẫn tới hồ sơ gốc. Máy chủ từ chối chuyển trạng thái nếu thiếu loại bằng chứng tương ứng và từ chối xóa biên bản cuối cùng đang bắt buộc.
10. **Given** hộp tải BOQ ở Dự án hoặc gói giá đầu vào, **When** chọn mẫu có sẵn rồi chọn Mẫu BOQ khác, **Then** nút tải lần lượt trả mẫu đã chọn rồi tắt và hiện lời giải thích ngay dưới ô chọn.
11. **Given** hồ sơ năng lực 30,3 MB và giới hạn 20 MB, **When** tải tệp, **Then** lời báo nêu giới hạn và cách xử lý. Sau khi ADMIN lưu giới hạn từ 31 MB, người đang mở form có thể thử lại. Tệp tải lên, thay và tải về được trên môi trường triển khai. Lưu ngoài khoảng 1 đến 100 MB bị từ chối và báo khoảng cho phép.

### User Story 11 - Lập kế hoạch ngay trên gói thầu (P1, Implemented #955)

Người quản lý gói thêm việc, giao người, đặt hạn và theo dõi hồ sơ ở tab **Kế hoạch đấu thầu**, kể cả khi chưa có dự án. Người được giao cập nhật việc của mình và tải hồ sơ ở dòng đó.

**Kiểm thử độc lập.** Tạo gói bằng hai trường, giao một việc tùy chọn và một việc cần hồ sơ. Dùng tài khoản người làm để cập nhật và tài khoản quản lý để xác nhận. Đối chiếu trạng thái, cảnh báo và tệp ở Cổng 2 và bản chụp nộp.

**Kịch bản nghiệm thu**

1. **US11.1.** Quản lý tạo dòng với tên việc, phần, trạng thái, người làm, hạn, ghi chú và tệp. Người làm và hạn có thể nhập sau. Quản lý đọc được dòng cũ theo phần đã chuyển và thấy nhãn phần do ADMIN chỉnh. Người được giao có quyền xem gói và cập nhật tiến độ. Người ngoài việc gọi thẳng API sửa tiến độ hoặc tải tệp thì bị từ chối.
2. **US11.2.** Dòng tự thêm mặc định tùy chọn, đánh dấu Hoàn thành được khi chưa có tệp. Dòng bắt buộc cần tệp và xác nhận độc lập. Dòng tùy chọn còn dở chỉ cảnh báo khi nộp. Thiếu dòng bắt buộc, thiếu tệp, thiếu xác nhận hoặc nhóm công việc phòng ban đã giao còn dở thì chặn. Gói mới không có nhóm tự tạo. Khi đã có dự án và đang chuẩn bị, người có quyền vẫn giao nhóm bằng tay được.
3. **US11.3.** Khi chờ Cổng 2, kể cả giữa hai bước, API từ chối thêm, sửa, xóa dòng bắt buộc và đổi cờ bắt buộc theo cả hai chiều. Áp dụng cả tải tệp và lấy tệp từ thư viện. Sau duyệt và trước nộp, màn hình cảnh báo trước mỗi thay đổi thuộc diện trên. Lưu thành công xóa kết quả của cả hai bước và phải gửi duyệt lại từ đầu. Lần nộp giữ phần, tên việc, trạng thái, người làm, hạn, ghi chú và tệp tại thời điểm nộp.
4. **US11.4.** Mốc Kế hoạch sẵn sàng đạt khi mọi dòng bắt buộc có người làm và hạn, còn mọi nhóm công việc phòng ban đã giao còn hiệu lực đều Hoàn thành. Mốc chưa đạt chỉ dùng để theo dõi.
5. **US11.5.** A đánh dấu Hoàn thành, B xác nhận rồi B thay tệp. Dòng về Hoàn thành, mất xác nhận và giữ ngày hoàn thành cùng tệp cũ trong lịch sử. API từ chối B xác nhận tệp do B tải và từ chối A xác nhận dòng do A hoàn thành. Người quản lý khác cả A và B xác nhận được.

### Edge Cases

- Không xóa được Khách hàng còn Cơ hội, Gói thầu, Hợp đồng hoặc Dự án độc lập.
- Hợp đồng đủ điều kiện cuối cùng của Cơ hội đã ký không được hủy hay gỡ liên kết. Xóa vĩnh viễn thì được, nhưng chỉ người có quyền `crm.contracts.cancel-signed` xóa được hợp đồng này (cùng quyền với hủy hợp đồng đã ký), và máy chủ từ chối người khác kèm lời nhắn nêu quyền cần cấp: bảng ảnh hưởng ghi rõ Cơ hội đã thắng sẽ không còn hợp đồng hợp lệ (Gỡ liên kết), và khi xóa xong Cơ hội trở về giai đoạn Đàm phán, bỏ báo giá thắng và ghi một dòng lịch sử. Tệp quét hợp đồng chưa từng lên Drive (chờ đồng bộ, chưa có mã tệp Drive) không chặn việc xóa. (Implemented)
- Báo giá có hợp đồng tham chiếu không xóa được. Bảng ảnh hưởng chỉ ra hợp đồng.
- Số hợp đồng đề xuất `HD-YYYY-NNNN` có thể nhảy khi có người vừa tạo hợp đồng khác.
- Báo giá cũ lập từ bảng đơn giá hoặc dòng gõ tay vẫn xem được nhưng phải áp dụng BOQ dự án trước khi lưu hoặc gửi duyệt lại.
- Biên bản quyết toán hoặc thanh lý duy nhất của hợp đồng đã ở trạng thái đó không xóa được.
- Email nhắc kẹt ở Đang gửi sau sự cố cần kiểm tra vận hành. Hệ thống không tự gửi lại.
- Mã gói thầu `TD-YYYY-NNNN` tiếp nối mã lớn nhất đang dùng, xóa gói thầu không ảnh hưởng mã mới.
- Lưu trữ (Implemented): mã đã cấp cho bản đã lưu trữ không cấp lại. Khách hàng còn hồ sơ đã lưu trữ vẫn chưa xóa được. Lead đã chuyển đổi lưu trữ được, Cơ hội và Khách hàng đã tạo giữ nguyên.
- Duyệt báo giá hai bước (Implemented, issue #515): người được chọn nghỉ việc, đổi vai trò hoặc mất quyền sau khi gửi giữ cách xử lý hiện có (báo giá không chuyển sang bước sau khi người đó không còn đủ điều kiện, người phụ trách rút về Nháp để chọn người khác).
- Duyệt báo giá hai bước (Implemented): hai người cùng bấm quyết định một bước thì kiểm soát đồng thời hiện có của báo giá giữ nguyên, một quyết định thắng.
- Duyệt báo giá hai bước (Implemented): báo giá dưới ngưỡng biên lợi nhuận tối thiểu hoặc thiếu loại, chi phí dự kiến vẫn bị chặn ở Gửi duyệt, trước khi vào luồng. Luồng có một bước dùng vai trò "mọi người đều duyệt" giữ hành vi hiện có.

## Requirements

### Functional Requirements

- **FR-001** (Implemented): Khách hàng MUST phân biệt cá nhân và doanh nghiệp. Khách doanh nghiệp MUST có Người liên hệ chính tách khỏi người đại diện theo pháp luật. Năm sinh người đại diện MUST NOT sau năm hiện tại. Ngày chăm sóc MUST NOT là ngày tương lai.
- **FR-002** (Implemented): Lĩnh vực kinh doanh MUST lấy từ dữ liệu chuẩn `business_sector` và phân khúc Lead từ `lead_segment`, do Quản trị viên chỉnh tập trung (hiến pháp, Principle III). Lĩnh vực bị tắt MUST giữ trên khách hàng đã chọn.
- **FR-003** (Implemented): Cơ hội MUST có giai đoạn Prospecting, Qualification, Proposal, Negotiation, Won, Lost. Giai đoạn đi lần lượt, không nhảy cóc, không lùi. Won MUST cần hợp đồng liên kết có ngày ký, không Nháp hoặc Đã hủy.
- **FR-004** (Implemented): Cổng 1 MUST chặn tạo báo giá, chuyển Proposal và tạo hợp đồng với Cơ hội ở Prospecting hoặc Qualification chưa qua cổng. Cơ hội ở Proposal trở đi MUST coi là đã qua cổng.
- **FR-005** (Implemented): Người gửi và người phụ trách Cơ hội MUST NOT duyệt phiếu Cổng 1. Luồng duyệt MUST đọc từ Cài đặt, Luồng duyệt.
- **FR-044** (Implemented): Server MUST chỉ cho người phụ trách Cơ hội hoặc người có quyền `crm.opportunities.view.all` (cùng quyền quản lý Cơ hội) lưu và gửi duyệt phiếu Cổng 1; người khác bị `OPPORTUNITY_ASSESSMENT_OWNER_ONLY`. Giao diện MUST mở form nhập đúng cho những người này và để chỉ xem với người còn lại. Quyết định 12/12/2026.
- **FR-006** (Implemented): Báo giá MUST có trạng thái Nháp, Chờ duyệt nội bộ, Đã duyệt, Đã gửi khách, Đã chốt, Không thành công, Hết hạn, Đã huỷ. Mọi lần lưu MUST tạo lịch sử phiên bản và hỗ trợ so sánh. Gửi duyệt MUST cần loại báo giá (Thiết kế, Thi công, Thiết kế và thi công) và chi phí dự kiến trước VAT. Báo giá tệp còn phải đủ các trường theo FR-069. Biên lợi nhuận dự kiến là (giá sau chiết khấu, trước VAT trừ chi phí) chia giá đó, làm tròn 1 chữ số thập phân. Gửi duyệt MUST bị chặn khi biên thấp hơn ngưỡng tối thiểu ADMIN đặt ở Cài đặt (mã lỗi `QUOTE_MARGIN_BELOW_THRESHOLD`). Ngưỡng trống không chặn. Chi phí dự kiến là số nội bộ và MUST NOT vào file Excel hay email gửi khách. Báo giá MUST còn hiệu lực đến hết ngày ghi ở Hạn hiệu lực (24:00 theo múi giờ cài đặt). Từ ngày hôm sau, báo giá chưa Đã chốt MUST NOT được gửi khách hay gắn vào hợp đồng (quyết định ủy quyền 27/12/2026; lý do: thời hạn tính theo ngày kết thúc lúc 24:00 theo Bộ luật Dân sự, đọc qua nguồn thứ cấp).
- **FR-007** (Implemented): Giá đầu vào Cung ứng là tùy chọn với báo giá tệp và Suất đầu tư. Khi chọn, máy chủ MUST kiểm giá Đã duyệt, còn hiệu lực, đúng dự án và đúng nhóm Cung ứng. Cả form và máy chủ MUST cho chuẩn bị giá khi để trống nguồn này. BOQ vẫn theo FR-009. Báo giá của nhà cung cấp và thầu phụ còn hiệu lực đến hết ngày ghi ở hạn hiệu lực (24:00 theo múi giờ cài đặt), từ ngày hôm sau là hết hạn (xem `006-procurement-boq` FR-006). Người duyệt MUST khác người lập, người gửi và người phụ trách báo giá (FR-029). Báo giá đang chờ duyệt MUST NOT sửa được (FR-035). Sửa giá sau duyệt MUST đưa báo giá về Nháp. Người duyệt, số bước và lý do trả lại theo FR-027 đến FR-033.
- **FR-008** (Implemented): Phương thức Suất đầu tư MUST dùng bảng đơn giá loại Suất đầu tư đang áp dụng. Ghi đè giá MUST cần quyền và lý do tiếng Việt. Thành tiền MUST bằng định mức/m2 nhân đơn giá nhân (1 cộng % hao hụt chia 100). Nhập Excel MUST theo kiểu tất cả hoặc không. Phiên bản đã duyệt MUST NOT chồng thời gian hiệu lực.
- **FR-009** (Implemented): Phương thức BOQ MUST chép dòng từ BOQ dự án đã duyệt mới nhất. Báo giá MUST NOT cho gõ hay sửa dòng.
- **FR-009b** (Implemented): Khi chép dòng từ BOQ dự án, server MUST giữ tên sheet và cờ thiếu đơn giá của từng dòng; request tạo và sửa báo giá không nhận hai giá trị này. Trang báo giá và mục Báo giá ở trang Dự án MUST chia dòng thành tab theo sheet khi có từ hai nhóm (spec 006 FR-030 đến FR-032a), theo thứ tự dòng chép từ file, và ghi "Chưa có đơn giá" thay cho 0; khi không dòng nào có giá, tổng là dấu gạch. Sheet chưa có hạng mục không có dòng để chép nên không hiện ở báo giá. Khi không chia tab, danh sách dài hơn 8 dòng hiện 8 dòng đầu kèm nút xem tất cả. Báo giá lập trước thay đổi này được điền lại một lần bằng migration, chỉ khi vị trí, mã và tên của mọi dòng còn khớp BOQ; nếu có một dòng lệch thì cả báo giá giữ một danh sách. Bản chụp phiên bản cũ giữ nguyên.
- **FR-009c** (Implemented): Báo giá BOQ còn dòng chưa có đơn giá MUST hiện cảnh báo nêu số dòng trên trang báo giá, Excel gửi khách MUST ghi "Chưa có đơn giá" ở ô đơn giá và để trống thành tiền, danh sách dòng trong email gửi khách MUST ghi "chưa có đơn giá" thay cho 0. Hệ thống MUST NOT chặn gửi duyệt, gửi khách hay thao tác nào khác vì thiếu đơn giá (quyết định của chủ sở hữu ngày 26/12/2026); quy tắc tổng báo giá phải lớn hơn 0 khi gửi duyệt giữ nguyên.
- **FR-009a** (Implemented): Khi BOQ dự án đã duyệt mới nhất là Mẫu BOQ khác (chỉ lưu file; spec 006 FR-004b; kể cả khi phát sinh đã thêm dòng vào nó), báo giá BOQ MUST NOT bị chặn. Sales MUST nhập tổng giá trị báo giá trước chiết khấu và VAT theo file BOQ (lớn hơn 0); màn hình MUST hướng dẫn mở file BOQ và nhập số này. Báo giá lưu một dòng mang tên file BOQ, chiết khấu và VAT tính trên số đã nhập. Giá trị chỉ được áp lại khi nó đổi và BOQ đó vẫn là bản duyệt mới nhất. Nếu bỏ trống, bằng 0, âm hoặc quá lớn, server MUST trả mã `QUOTE_BOQ_MANUAL_SUBTOTAL_REQUIRED` (quyết định của chủ sở hữu ngày 09/12/2026, issue #575).
- **FR-010** (Implemented): File Excel báo giá tính từ Suất đầu tư hoặc BOQ MUST có bản Việt, Anh, Trung, Nhật, giữ số dưới dạng số. Email gửi khách của hai phương thức này MUST đính kèm file và dùng mẫu sửa được ở `/admin/email-templates` (hiến pháp, Emails).
- **FR-011** (Implemented): Gói thầu MUST có các trạng thái Đang chuẩn bị, Đã nộp, Trúng, Trượt, Đã huỷ, và sáu bước từ Nhận thông tin tới Kết quả đấu thầu. Bốn bước đầu MUST có duyệt chuyển bước. Người tạo, người gửi và người phụ trách gói MUST bị loại khi chọn và khi phê duyệt, kể cả duyệt thay. Hai trường ở FR-071 đủ qua các bước chuẩn bị, theo quyền và luồng duyệt. Cảnh báo sát hạn và quá hạn nộp MUST chỉ hiện khi gói thầu Đang chuẩn bị và đã nhập hạn nộp (issue #846).
- **FR-012** (Implemented, #955): Cổng 2 và nộp MUST kiểm dự án, hạn nộp, hồ sơ bắt buộc, nhóm công việc phòng ban đã giao, dự toán đã duyệt và rà soát hồ sơ thầu đã duyệt của Tài chính trên cùng dự án. Máy chủ MUST kiểm ngưỡng biên lợi nhuận theo FR-006 từ giá dự thầu và chi phí của dự toán đã duyệt mới nhất. Ngưỡng trống không chặn. Mã dưới ngưỡng là `TENDER_MARGIN_BELOW_THRESHOLD`. Máy chủ MUST trả `DOSSIER_REQUIRED` khi kế hoạch không có dòng bắt buộc nào. Thông báo hướng dẫn đánh dấu bắt buộc ít nhất một hồ sơ sẽ nộp, tải tệp và nhờ người khác xác nhận. Máy chủ cũng MUST chặn khi dòng bắt buộc thiếu tệp hoặc xác nhận, hoặc còn nhóm công việc phòng ban đã giao chưa Hoàn thành hay Đã hủy. Gói chưa giao nhóm nào vẫn qua điều kiện nhóm. Bỏ chốt `INVITATION_METADATA_REQUIRED`. Thiếu hạn nộp chặn gửi duyệt Cổng 2 và nộp với mã `TENDER_SUBMISSION_DEADLINE_REQUIRED`. Trước Cổng 2, thiếu dự án hoặc hạn chỉ cảnh báo. Hạn đã nhập MUST sửa được và MUST NOT xóa về trống. Luồng `tenders / submit` giữ mặc định Trưởng bộ phận Kinh doanh kiểm tra rồi Ban Giám đốc phê duyệt, mỗi bước một người do người gửi chọn. Giữ thông báo, email, ủy quyền và Chờ tôi duyệt. Trả lại kèm lý do đưa Cổng 2 về bước kiểm tra. Nộp MUST cần quyền nộp và Cổng 2 hoàn tất, kể cả gói đã đến bước Nộp từ trước. Quyền ghi Trúng hoặc Trượt tách riêng. Máy chủ MUST giữ bản chụp nộp bất biến và khóa checklist sau Trúng, Trượt hoặc Đã hủy. Xem FR-074.
- **FR-013** (Implemented): Tỷ lệ trúng thầu MUST bằng số gói trúng chia số gói nộp lần đầu trong kỳ. Lần nộp bổ sung MUST chỉ tính một lần. Gói thiếu bằng chứng nộp lần đầu MUST bị loại đến khi được xác minh.
- **FR-014** (Implemented): Khảo sát MUST thuộc một Dự án, lưu tệp ở `01_CoHoi_BaoGia/01_KhaoSat`, kiểm nội dung theo đuôi tệp, kích thước tối đa 100 MiB.
- **FR-015** (Implemented): Hợp đồng bán ra MUST có 8 loại (7 tổ hợp của Thiết kế, Xin phép, Thi công, và Tư vấn); hợp đồng mua vào có Cung ứng, Thầu phụ; và vòng đời Bản nháp, Đang xem xét, Đã duyệt, Đã ký, Đang thực hiện, Tạm dừng, Đã quyết toán, Đã thanh lý, Đã huỷ.
- **FR-016** (Implemented): Hợp đồng bán ra MUST qua xem xét: bước 1 Pháp chế hoặc Kế toán (người gửi chọn một người trong hai vai trò, người đó duyệt xong là sang bước sau; chủ sản phẩm đổi ngày 18/12/2026, thay cho quy định cũ cả hai cùng duyệt, NICON D1), Trưởng bộ phận Kinh doanh, Ban Giám đốc. Khách hàng là công ty MUST đủ mã số thuế và người đại diện theo pháp luật ngay khi Gửi xem xét (lỗi `CONTRACT_CUSTOMER_NOT_READY`), không đợi đến lúc đánh dấu Đã ký (issue #658 B5). Bước PM xem hợp đồng MUST vẫn là thẻ review không bắt buộc: bộ quy trình liệt kê PM là người xem HD-01, nhưng NICON chưa xác nhận đây là bước duyệt bắt buộc (15/12/2026, B10). Quản trị viên và Super Admin MUST vẫn hiện trong danh sách chọn người duyệt vì họ giữ mọi quyền, dù bộ quy trình ghi Quản trị hệ thống không duyệt nghiệp vụ (quyết định 13/12/2026, B1). Bước Ban Giám đốc ký MUST nhận đúng một người do người gửi chọn trong số người thuộc vai trò của bước, như bước Trưởng bộ phận Kinh doanh; mặc định MUST NOT bắt mọi người giữ quyền, kể cả quản trị viên, duyệt lần lượt (issue #658, H2). Người gửi và người phụ trách MUST NOT duyệt. Người bấm sai lượt MUST bị từ chối.
- **FR-017** (Implemented): Đánh dấu Đã ký MUST cần bản scan loại hợp đồng đã ký, thuộc đúng hợp đồng, và ngày ký. Đang thực hiện MUST NOT cần hồ sơ pháp lý (xem `004-permits` FR-001).
- **FR-018** (Implemented): Quyết toán MUST chỉ từ Đang thực hiện, cần HD-04 đã tải lên, giá trị lớn hơn 0 và ngày không trước ngày ký; việc Ban giám đốc duyệt quyết toán diễn ra ngoài hệ thống. Thanh lý MUST cần HD-05, mọi đợt thanh toán Đã thanh toán, ngày không trước ngày quyết toán. Với hợp đồng đầu ra, hệ thống tự xác định Đã thanh toán theo khoản thu (007-finance FR-044). Tổng khoản thu chưa đảo phải đủ giá trị quyết toán trước khi thanh lý. Đảo thu có thể mở lại đợt mà vẫn giữ trạng thái Đã thanh lý. Có khoản thu hoặc đề nghị đã đảo thì không xóa vĩnh viễn hợp đồng (#753, quyết định theo ủy quyền của NICON, 24/12/2026).
- **FR-019** (Implemented): Đợt thanh toán MUST chọn được mở khi khách nghiệm thu BB-02 theo một giai đoạn thiết kế, tối đa một đợt mỗi giai đoạn. Đợt đã xử lý hoặc đã có đề nghị thanh toán MUST NOT xóa.
- **FR-020** (Implemented): Tiến độ thực hiện hợp đồng MUST hiển thị ba phần riêng (Công việc, Nghiệm thu/QS, Thanh toán), không gộp thành một phần trăm. Phần bị giới hạn quyền MUST hiện thông báo thay vì số 0. Ba phần MUST nằm ở tab riêng Tiến độ của trang hợp đồng, không nằm trong tab Thông tin.
- **FR-021** (Implemented): Email nhắc gia hạn và kết thúc MUST chỉ cho hợp đồng đầu ra có ngày kết thúc ở Đã ký, Đang thực hiện hoặc Tạm dừng, mỗi loại một lịch chờ, yêu cầu xem trước, kiểm tra mỗi 5 phút. Email MUST NOT tự gia hạn hay chấm dứt hợp đồng.
- **FR-022** (Implemented): Hợp đồng tiếp nối MUST chỉ từ hợp đồng đầu ra có ngày ký ở Đã ký tới Đã thanh lý, lý do 1 đến 2,000 ký tự, không chép dữ liệu giao dịch của hợp đồng cũ.
- **FR-023** (Implemented): Xuất Excel Sổ hợp đồng MUST gồm mọi dòng khớp bộ lọc trên mọi trang, ngày dd/mm/yyyy, bốn cột thông tin công trình theo quyền xem Dự án.
- **FR-024** (Implemented). Hợp đồng mua vào MUST được xem xét trước khi ký (`CONTRACT_REVIEW_REQUIRED`). Bước mặc định đầu tiên là Trưởng bộ phận Cung ứng kiểm tra. Bước sau dùng luồng PM khi giá trị bằng hoặc dưới A và luồng Ban giám đốc khi vượt A. Khi A trống, bước sau dùng luồng Ban giám đốc. Máy chủ đọc A lúc gửi và lưu chuỗi đã chọn. ADMIN cấu hình hai chuỗi trong Cấu hình → Luồng duyệt. Email, ủy quyền và thông báo theo FR-036 đến FR-042. `006-procurement-boq` FR-018a nêu cách tính giá trị và điều kiện chọn người duyệt.

- **FR-024a** (Implemented, [#867 mục 4](https://github.com/daonguyen1610/Nihome31042025/issues/867)). Máy chủ MUST từ chối tạo hợp đồng hoặc chuyển hợp đồng vào dự án Đã hủy, kể cả khi dự án được lấy từ Cơ hội, Báo giá hoặc dự án duy nhất của Khách hàng. Kiểm tra dự án đã xác định trong cùng giao dịch với việc tạo hoặc đổi liên kết, theo `001-projects` FR-100. Hợp đồng đã gắn với dự án Đã hủy từ trước tiếp tục theo quy tắc sửa và chuyển trạng thái của chính nó nếu vẫn giữ dự án đó. Thông báo hướng dẫn chọn dự án hợp lệ.

  Xem phần đối chiếu nguồn ngoài cho FR-100 trong `001-projects`.

  Quyết định ủy quyền ngày 28/12/2026 áp dụng điều kiện cho mọi cách xác định dự án. Đã loại phương án chỉ kiểm tra trường dự án nhập trực tiếp. Nguồn gồm Góp ý v2 dòng 49, PRD v2 dòng 347 và `ContractService.cs:2107–2184`.

  1. **Given** dự án đích đã hủy, **When** người có quyền tạo hoặc chuyển hợp đồng vào đó, chọn dự án trực tiếp hoặc để máy chủ lấy dự án từ cơ hội, báo giá hay khách hàng, **Then** máy chủ từ chối và giữ nguyên liên kết cũ. Tạo hợp đồng từ trao thầu cũng bị từ chối.
  2. **Given** hợp đồng cũ đã gắn với dự án Đã hủy, **When** người có quyền sửa hoặc chuyển trạng thái mà vẫn giữ dự án, **Then** máy chủ áp dụng các quy tắc hiện hành của hợp đồng.
- **FR-024b** (Implemented, #957). Quyền `crm.contracts.manage.downstream` cho lập hợp đồng mua vào. Người phụ trách được sửa, tải tài liệu, gửi xem xét và chuyển đến Đã ký. Máy chủ kiểm chiều đã lưu, chiều gửi lên và người phụ trách. Người chỉ có quyền này sửa được khi hợp đồng ở Nháp; hợp đồng mua vào đã qua Nháp không ai đổi được giá trị hoặc nhà cung cấp bằng thao tác sửa. Chi tiết ghi nguồn lập trực tiếp nếu hợp đồng chưa qua RFQ. Luồng xem xét theo FR-024. Quyết toán, thanh lý, phụ lục, xóa và chăm sóc vẫn cần `crm.contracts.manage`. Xem `006-procurement-boq` FR-080.
- **FR-025** (Implemented): Chuyển Lead thành Cơ hội MUST tạo một Dự án ở trạng thái Lập kế hoạch với mã tạm `TMP-yyyy-nnnn` (quyết định 09/12/2026). Mã `PJ-yyyy-nnnn` được cấp khi bước duyệt cuối của Cổng 1 qua, cùng giao dịch với quyết định, và lịch sử đổi mã ghi lý do. Dự án đã có mã `PJ-` (nhập tay hoặc dự án cũ) giữ nguyên. Quy tắc đổi mã ở `001-projects` FR-021.
- **FR-026** (Implemented): Đánh dấu hợp đồng bán ra Đã ký MUST cập nhật CRM trong cùng lần lưu (QT-03 bước 4, M-04). Cơ hội của hợp đồng, nếu có, sang Won với ngày đóng là ngày ký và liên kết báo giá thắng. Báo giá Đã duyệt, Đã gửi khách hoặc Hết hạn sang Đã chốt kèm dòng nhật ký. Áp dụng cùng quy tắc khi gắn báo giá nguồn cho hợp đồng đã ký. Riêng báo giá tệp cần ở Đã duyệt và còn hạn khi ký theo FR-070, kể cả khi không có Cơ hội. Khách hàng Prospect hoặc InProgress sang Signed. Cơ hội đã Thua giữ nguyên Thua. Người phụ trách hợp đồng tạo từ Cơ hội là người phụ trách Cơ hội. Người phụ trách Cơ hội nhận thông báo chuyển giai đoạn. Khi ký, nếu giá trị dự kiến của Cơ hội bằng 0 thì MUST lấy theo giá trị hợp đồng cùng đơn vị tiền và ghi một dòng nhật ký. Giá trị Kinh doanh đã nhập MUST NOT bị ghi đè (issue #658 B7). Cơ hội đã ký trước thay đổi này giữ nguyên.
- **FR-027** (Implemented): Luồng mặc định Duyệt báo giá MUST gồm hai bước theo ma trận 19/11/2026 (PRD v2 mục 4: Lập: Sales / KS đấu thầu, Kiểm tra: TP Kinh doanh, Phê duyệt: BGĐ). Chủ sản phẩm chỉnh ma trận ngày 05/12/2026: bước Kiểm tra chọn một người trong phòng Kinh doanh có quyền duyệt, không cố định Trưởng bộ phận. Hai bước là bước 1 "Phòng Kinh doanh kiểm tra" (hạn 24 giờ), bước 2 "Ban Giám đốc phê duyệt" (hạn 48 giờ). Hạn lấy theo Cổng 1, nguồn chưa nêu hạn riêng cho báo giá; ADMIN đổi được. Cài đặt mới MUST có luồng này từ lần khởi tạo đầu, và mô tả luồng MUST nói đúng người duyệt mới. Người gửi MUST chọn đúng một người ở mỗi bước; chỉ người đó quyết định, các thành viên Ban Giám đốc khác MUST NOT duyệt nếu không có ủy quyền.
- **FR-028** (Implemented): Danh sách người chọn MUST được tính lúc gửi duyệt từ nhân sự hiện tại. Mỗi bước: người đang hoạt động, thuộc vai trò hoặc nhóm vai trò của bước đó, giữ quyền xem và duyệt báo giá, có email hợp lệ. Cấu hình luồng MUST NOT ghi tên người, nên đổi nhân sự, phòng hoặc quyền không đòi sửa luồng. Vai trò Ban Giám đốc MUST có quyền xem và duyệt báo giá theo cấu hình mặc định, trên cài đặt mới và hiện có. ADMIN đổi vai trò của bước ở Luồng duyệt để đổi danh sách bước đó. Quyền Duyệt báo giá cũng cho gia hạn hiệu lực mọi báo giá (`POST /api/quotes/{id}/extend-validity`, không giới hạn theo phạm vi bản ghi); giữ nguyên và `docs/user_guide.md` MUST nói rõ khi cấp quyền.
- **FR-029** (Implemented): Server MUST giữ các quy tắc duyệt hiện có và kiểm lại cho luồng mới: chỉ người được chọn cho bước hiện tại mới duyệt hoặc trả lại; chưa tới lượt bị `QUOTE_APPROVAL_NOT_YOUR_TURN`; người ngoài chuỗi bị `QUOTE_APPROVAL_NOT_CHOSEN`; mỗi người chỉ ở một bước (`QUOTE_APPROVAL_PERSON_TWICE`); người được chọn phải còn đúng vai trò và quyền khi quyết định (`QUOTE_APPROVAL_ROLE_LOST`). Người lập, người gửi và người phụ trách báo giá MUST NOT có trong danh sách và MUST NOT duyệt hay trả lại báo giá đó, kể cả khi duyệt thay (quyết định 05/12/2026). Lúc gửi, người chọn không đủ điều kiện bị `QUOTE_APPROVAL_STEP_INVALID_APPROVER`. Lúc quyết định, việc từ chối này có mã `QUOTE_APPROVAL_AUTHOR` (HTTP 400, nội dung bốn ngôn ngữ). Báo giá đang chờ không đổi được người phụ trách (FR-035). Báo giá chờ từ trước đợt này mà người được chọn là người lập, người gửi hoặc người phụ trách thì không chuyển sang bước của người đó, và người phụ trách rút về Nháp để chọn người khác. Người không được xem báo giá đó MUST nhận "không tìm thấy" khi duyệt hoặc trả lại, không lộ tên người duyệt hay bước.
- **FR-030** (Implemented): Trả lại báo giá MUST có lý do không rỗng sau khi cắt khoảng trắng, kiểm tra ở server cho mọi bước, mã `QUOTE_RETURN_REASON_REQUIRED` (HTTP 400) với nội dung nêu thiếu gì và cần làm gì; giới hạn độ dài giữ 2000 ký tự hiện có của ghi chú. Khi trả lại, báo giá MUST về Nháp, chuỗi duyệt MUST kết thúc, lý do MUST vào lịch sử cùng người trả lại, bước và thời điểm. Người gửi MUST nhận email (đã có) và thông báo trong ứng dụng (mẫu `quote.returned`) kèm lý do, mã báo giá và link, gửi sau khi việc trả lại đã lưu. Rút lại báo giá MUST NOT đòi lý do hay gửi thông báo trả lại. Thông báo trong ứng dụng cắt nội dung quá 1000 ký tự và thêm dấu …; lịch sử giữ nguyên lý do đầy đủ.
- **FR-031** (Implemented): Báo giá đã gửi duyệt trước thay đổi MUST giữ chuỗi lúc gửi và đi hết chuỗi đó; thay đổi MUST NOT thu hồi quyền xem và duyệt báo giá của Trưởng phòng Cung ứng (cần để báo giá đang chờ hoàn tất). Khi luồng bị tắt, xóa hoặc không còn bước hợp lệ, chuỗi dự phòng MUST là luồng hai bước mới; báo giá chờ không có danh sách bước MUST giữ Trưởng phòng Cung ứng làm người duyệt. Báo giá bị trả lại rồi gửi lại dùng chuỗi hiện hành lúc gửi lại. Cài đặt hiện có MUST chỉ chuyển sang luồng mới khi luồng còn đúng là mặc định cũ chưa bị ADMIN sửa (một bước Trưởng bộ phận Cung ứng, hạn 24 giờ, không bắt mọi người cùng duyệt, mô tả còn là mô tả mặc định cũ; tên luồng, trạng thái bật tắt và thứ tự hiển thị không xét); luồng ADMIN đã sửa MUST giữ nguyên. Việc chuyển chạy trong migration `ConvertQuoteApprovalFlowToTwoSteps`.
- **FR-032** (Implemented): Luồng Duyệt báo giá MUST còn sửa được ở Cấu hình, Luồng duyệt, tối đa 3 bước không kể người lập; mỗi bước nêu vai trò hoặc nhóm vai trò được duyệt (mặc định Trưởng bộ phận Kinh doanh rồi Ban Giám đốc); người duyệt là người đang hoạt động thuộc các vai trò đó, giữ quyền xem và duyệt báo giá, và người gửi chọn một người trong số họ. Vai trò không dùng để duyệt bị `WORKFLOW_STEP_ROLE_INVALID`. Sửa luồng MUST chỉ áp dụng cho lần gửi duyệt sau. Server MUST NOT cố định người duyệt ở nơi khác ngoài luồng này; chuỗi dự phòng của FR-031 là ngoại lệ đã quyết định (hiến pháp, Principle III).
- **FR-033** (Implemented): Báo giá chờ ở bước nào MUST hiện trong "Chờ tôi duyệt" của đúng người được chọn ở bước đó, kèm tên bước; người chưa tới lượt MUST NOT duyệt được: nút Duyệt bị xám kèm lý do nếu họ có quyền duyệt, và trang nói báo giá đang chờ ai. Người không có quyền MUST NOT thấy nút. Người có quyền nhưng hồ sơ không cho dùng (ngoài phạm vi, chưa tới lượt, hồ sơ do mình lập hoặc gửi) MUST thấy nút xám kèm lý do; quy tắc này áp dụng cho báo giá, cơ hội, hợp đồng và phụ lục. Ủy quyền duyệt (duyệt thay) MUST dùng được cho cả hai bước, theo quy tắc hiện có (người nhận cùng vai trò và, với vai trò theo phòng, cùng phòng; không phải người lập, người gửi hay người phụ trách, cả ở danh sách Chờ tôi duyệt lẫn lúc duyệt thay); quyết định MUST ghi là duyệt thay và khung lịch sử duyệt thay dùng chung MUST hiện cả hai bước.
- **FR-034** (Implemented): Đợt thay đổi duyệt báo giá #515 MUST NOT đổi bước Cung ứng báo giá đầu vào, quyền xem mọi báo giá của phòng Cung ứng (quyết định 19/11/2026), chặn Gửi duyệt khi biên lợi nhuận dưới ngưỡng, rà soát thương mại của Tài chính trước khi gửi khách, luồng Cổng 1, luồng nộp thầu và xem xét hợp đồng bán ra. Mọi chữ mới hiện cho người dùng (tên bước, lỗi, nhãn và thông báo) MUST có đủ tiếng Việt, Anh, Trung, Nhật; mọi chữ cũ nhắc Trưởng phòng Cung ứng là người duyệt báo giá MUST được sửa theo cả bốn ngôn ngữ. Ngoại lệ đã biết, không sửa ở đây: thông báo trong ứng dụng `quote.returned` hiện bằng tiếng Việt cho mọi người nhận, vì hệ thống dựng mọi thông báo trong ứng dụng theo tiếng Việt lúc gửi. Ngoại lệ thứ hai, có sẵn cho mọi luồng: tên bước là chữ ADMIN nhập, chưa dịch, hiện nguyên tiếng Việt trong Chờ tôi duyệt và Cấu hình, Luồng duyệt. Chủ sản phẩm chấp nhận ngày 05/12/2026 hai ngoại lệ nữa: mô tả luồng duyệt do ADMIN nhập, và email kết quả duyệt kèm lý do trả lại.

- **FR-035** (Implemented): Báo giá đang chờ duyệt MUST NOT sửa được nội dung (`QUOTE_PENDING_LOCKED`, HTTP 400, nội dung bốn ngôn ngữ). Người có quyền quản lý báo giá, là người phụ trách hoặc được xem mọi báo giá, MUST rút được về Nháp bất cứ lúc nào khi đang chờ, sau khi xác nhận và kèm phiên bản trang đang xem (cũ thì 409). Rút MUST kết thúc chuỗi duyệt, ghi lịch sử, không đòi lý do và không gửi thông báo trả lại. Lần gửi sau bắt đầu từ bước 1 (quyết định 05/12/2026). Máy chủ MUST khóa thêm, thay và xóa tệp chính lẫn tệp đính kèm của mọi phương thức khi chờ duyệt. Xem FR-069 về giữ tệp đã gửi.

**Email của 21 luồng duyệt (Implemented, issue #571; PaymentBatch thêm ở issue #526).** Bảng lập từ code ngày 06/12/2026 (nguồn `PendingApprovalSources`), cập nhật ngày 11/12/2026 khi giao giai đoạn 5 và ngày 16/12/2026 khi thêm đợt chi tuần. Cả 21 luồng gửi email qua hàng đợi chung (ProjectClosure thêm ngày 16/12/2026, issue #529; PermitExemption thêm ngày 24/12/2026, issue #747).

| Luồng | Người duyệt | Email hôm nay | Cần thêm |
|---|---|---|---|
| Quote | Mỗi bước do người gửi chọn (chuỗi duyệt) | Có (giai đoạn 5): yêu cầu từng bước, duyệt, trả lại, có xem trước lúc gửi | Không (rút báo giá vẫn không có email, FR-035) |
| ContractReview | Người được gắn và các bước của chuỗi | Có (giai đoạn 1): yêu cầu, kết quả | Không |
| OpportunityAssessment | Người duyệt từng bước của chuỗi | Có (giai đoạn 2): yêu cầu, qua Cổng 1, trả lại, Dừng (BGĐ) | Không (luồng không có hạn duyệt nên không có nhắc quá hạn, FR-036) |
| ContractAppendix | Mọi người có quyền xem mọi hợp đồng, trừ người gửi | Có (giai đoạn 2): yêu cầu cho từng người duyệt, duyệt, từ chối | Không (không có hạn duyệt) |
| TenderStage | `StageApproverUserId` do người gửi chọn | Có (giai đoạn 2): yêu cầu, duyệt, trả lại | Không (không có hạn duyệt) |
| InputPriceOffer, FinanceReview, WorkPackageBoq | Người duyệt chọn lúc xem trước, không chọn sẵn ai | Có (giai đoạn 5): yêu cầu, duyệt, trả lại; CC chọn từ người dùng NICON lúc xem trước | Không |
| TaskConfirmation | Người duyệt của đầu việc, nếu trống thì trưởng nhóm; trừ người thực hiện | Có (giai đoạn 3): yêu cầu khi người thực hiện báo xong, xác nhận, trả lại, rút lại khi đầu việc bị mở lại, hủy hoặc vô hiệu, gửi lại yêu cầu khi đầu việc được khôi phục. Chỉ đầu việc lá nhận yêu cầu, vì đầu việc cha được xác nhận theo đầu việc con | Không (đã thêm mẫu thông báo trong ứng dụng `work-task.project-awaiting-verification`, `work-task.project-verified`, `work-task.review-returned`) |
| BoqRevision | PM dự án hoặc thành viên BGĐ, có quyền duyệt BOQ; trừ người lập và người gửi | Có (giai đoạn 3): yêu cầu cho PM và mọi thành viên BGĐ có quyền, duyệt, từ chối | Không (thông báo trong ứng dụng vẫn chỉ báo PM) |
| MaterialRequest | Trong hạn mức A: PM hoặc thành viên BGĐ; vượt hạn mức A: chỉ BGĐ; có quyền duyệt; trừ người yêu cầu | Có (giai đoạn 3): yêu cầu, duyệt, từ chối, hủy | Không |
| VariationOrderCheck | Mọi người có quyền CM review VO, trừ người lập | Có (giai đoạn 3): yêu cầu, đạt, trả lại | Không |
| VariationOrder | Trong hạn mức B: PM hoặc người có quyền duyệt vượt hạn mức; vượt hạn mức B: chỉ người có quyền đó; trừ người lập và người kiểm tra | Có (giai đoạn 3): yêu cầu, duyệt, trả lại; duyệt VO có đổi giá thì phụ lục hợp đồng sinh ra gửi email yêu cầu như ContractAppendix | Không |
| DesignTask | Người duyệt của đầu việc, kèm CC | Có (giai đoạn 4): yêu cầu, duyệt, từ chối | Không (danh sách chọn người duyệt đã ẩn người thiếu email và nêu tên) |
| DesignReview | Người nhận trình duyệt chỉ góp ý | Có (giai đoạn 4): trình nội bộ, trả lại nội bộ | Không (danh sách người nhận cá nhân đã ẩn người thiếu email và nêu tên; người thiếu email trong một phòng ban bị chặn khi trình nội bộ) |
| CmSchedule | PM dự án | Có (giai đoạn 5): yêu cầu, duyệt, trả lại, rút khi người lập hủy kế hoạch đang chờ | Không |
| ProjectSchedule | Người duyệt do người gửi chọn | Có (giai đoạn 5): yêu cầu, phát hành, trả lại, đổi người duyệt (gửi người duyệt cũ) | Không |
| IfcRelease | Người giữ bước (Chủ nhiệm, PM) | Có (giai đoạn 4): yêu cầu, phát hành, trả lại, rút, nhắc quá hạn | Không |
| ProjectClosure | Người duyệt do PM chọn trong những người giữ quyền duyệt cổng dự án (cổng 6 bàn giao, quyết toán, bảo hành; cổng 7 đóng dự án); trừ người trình và người lập dự án | Có (issue #529): yêu cầu, duyệt, trả lại kèm lý do; một mẫu cho cả hai cổng | Không (nhắc bảo hành vẫn chỉ trong ứng dụng, FR-059 của `specs/001-projects`) |
| PaymentBatch | Người được chọn lúc khóa đợt chi, trong những người có quyền duyệt thanh toán; trừ người khóa đợt và người đã chuẩn bị đề nghị (`007-finance` FR-027) | Có (issue #526): yêu cầu khi khóa đợt hoặc đổi người duyệt, kết quả khi mọi khoản đã quyết | Không (không có hạn duyệt) |
| PermitExemption | Mọi người có quyền duyệt miễn giấy phép và mở được dự án; trừ người gửi và người phụ trách giấy phép (`004-permits` FR-018) | Có (issue #747): yêu cầu, duyệt, từ chối, rút hoặc thu hồi (`004-permits` FR-020) | Không (không có hạn duyệt, không ủy quyền) |

Chỉ IfcRelease có nhắc quá hạn duyệt (thông báo `design-ifc.approval-overdue` trong ứng dụng và email `ifc-release.approval-overdue`, worker chạy mỗi 15 phút). Nhắc của công việc (`work-task.overdue`) gửi cho người thực hiện, không phải nhắc duyệt.

- **FR-036** (Implemented): Mỗi bước của mọi luồng duyệt có người duyệt (21 nguồn trong bảng trên, không loại luồng nào, kể cả TaskConfirmation) MUST gửi email khi: (a) việc chuyển tới người xử lý, kể cả bước kế tiếp và khi gói được gửi lại sau khi bị trả lại; (b) có kết quả duyệt, trả lại, từ chối, rút hoặc hủy, gửi người gửi; (c) bước quá hạn, với luồng đã có nhắc quá hạn trong ứng dụng (hiện là IfcRelease), gửi người giữ bước một lần cho mỗi lần mở bước, cùng lúc với thông báo trong ứng dụng. Hệ thống MUST NOT thêm hạn duyệt cho luồng chưa có. Giai đoạn 1: ContractReview làm được (a) và (b). Giai đoạn 2: ContractAppendix, OpportunityAssessment và TenderStage làm được (a) và (b). Giai đoạn 4: DesignTask, DesignReview và IfcRelease làm được (a) và (b); DesignReview chỉ có (a) và trả lại nội bộ vì người nhận chỉ góp ý, không quyết định. Nhắc quá hạn IfcRelease (c) làm được. Worker nền không có yêu cầu HTTP, nên khi một bước mở (gửi duyệt hoặc duyệt bước trước), hệ thống lưu địa chỉ site của yêu cầu đó vào gói (`LinkOrigin`) và email nhắc dùng địa chỉ này. Email nhắc chỉ theo công tắc của chính nó, không phụ thuộc công tắc hay nội dung email yêu cầu. Bước mở trước khi có tính năng (chưa lưu địa chỉ) chỉ nhận thông báo trong ứng dụng cho tới lần mở bước sau (quyết định 10/12/2026). Giai đoạn 3 (Implemented): TaskConfirmation, BoqRevision, MaterialRequest, VariationOrderCheck và VariationOrder làm (a) và (b); MaterialRequest thêm email hủy. Năm luồng này không có hạn duyệt nên không có (c). Bước kế tiếp gồm: CM kiểm tra đạt thì gửi yêu cầu duyệt VO; duyệt VO đổi giá hợp đồng thì phụ lục hợp đồng tạo ra được gửi yêu cầu duyệt như ContractAppendix; báo xong một đầu việc cha thì mỗi đầu việc con cần xác nhận được gửi yêu cầu. Đầu việc đang chờ xác nhận bị mở lại, hủy hoặc vô hiệu thì người xác nhận nhận email (quyết định 10/12/2026). Tập người nhận yêu cầu tính lúc bước mở; người được thêm quyền hay đổi PM sau đó không nhận email nhưng vẫn thấy phiếu ở Chờ tôi duyệt (quyết định 10/12/2026). Link email VO mở đúng VO (`voId` trên trang VO, cả ở Chờ tôi duyệt). Giai đoạn 5 (Implemented): Quote giữ (a) và (b) đang có; InputPriceOffer, FinanceReview và WorkPackageBoq thêm (b) duyệt và trả lại; CmSchedule thêm (b) khi PM duyệt hoặc trả lại, và email rút khi người lập hủy kế hoạch đang chờ PM; ProjectSchedule thêm (b) khi người duyệt từ chối, email cho người duyệt cũ khi người lập gửi lại bản đang chờ cho người duyệt khác, và giữ email phát hành, thay đổi gửi người theo dõi tiến độ (quyết định 10/12/2026). Mỗi lần phát hành chỉ có một email: người gửi duyệt ở To, người phát hành và người theo dõi ở CC (quyết định 21/12/2026). Rút báo giá vẫn không có email (FR-035). Bốn luồng này không có hạn duyệt nên không có (c).
- **FR-037** (Implemented): Người nhận MUST theo mô hình thư thông thường. Email yêu cầu duyệt gửi cho người xử lý, CC người gửi và danh sách CC của luồng (nhóm dự án với báo giá, CC của đầu việc thiết kế). Email kết quả gửi người gửi, CC người quyết định và danh sách CC của luồng. Email nhắc quá hạn IfcRelease gửi người giữ bước như email yêu cầu: CC người gửi duyệt và người tạo gói nếu khác người gửi. Khi người được ủy quyền bấm duyệt thay, CC cả người ủy quyền (người duyệt gốc) và người đã bấm (quyết định 06/12/2026). Luồng mà người duyệt là mọi người có một quyền (ContractAppendix, VariationOrderCheck, BoqRevision, MaterialRequest, VariationOrder) MUST gửi cho đúng tập người đang thấy phiếu ở Chờ tôi duyệt. Mỗi việc MUST là một email, người nhận chính ở ô Đến và người nhận phụ ở CC (quyết định 21/12/2026). Với các luồng này và DesignReview, người duyệt đầu tiên có email ở ô Đến; các người duyệt còn lại, người được ủy quyền và người gửi ở CC; hệ thống MUST NOT gửi mỗi người một email (quyết định 18/12/2026). Không người duyệt nào có email thì người gửi nhận ô Đến. Giai đoạn 1: ContractReview làm được. Giai đoạn 2: ContractAppendix gửi đúng tập người có quyền xem mọi hợp đồng trừ người gửi, CC người gửi. Giai đoạn 4: DesignTask gửi người duyệt của đầu việc, CC người gửi và các thành viên CC của đầu việc; kết quả gửi người thực hiện, CC người duyệt, người duyệt thay và các thành viên CC. IfcRelease gửi người giữ bước, CC người gửi và người tạo; kết quả (phát hành, trả lại) gửi người gửi, CC người quyết định, người duyệt thay và người tạo; rút gửi người gửi, CC người giữ bước và người tạo. DesignReview gửi mọi người nhận (người được chọn và người thuộc phòng ban được chọn), CC chủ nhiệm thiết kế (người trình); trả lại nội bộ cũng gửi chủ nhiệm thiết kế, CC mọi người nhận (quyết định 18/12/2026). Giai đoạn 3 (Implemented): TaskConfirmation gửi người duyệt của đầu việc (trống thì trưởng nhóm), CC người báo xong và người thực hiện nếu khác; kết quả gửi người thực hiện, CC người quyết định; đầu việc bị mở lại, hủy hoặc vô hiệu khi đang chờ xác nhận thì gửi người xác nhận, CC người thao tác. BoqRevision gửi PM và mọi thành viên BGĐ có quyền duyệt BOQ (trừ người lập và người gửi), CC người gửi; kết quả gửi người gửi, CC người quyết định và người lập nếu khác người gửi. MaterialRequest gửi đúng tập người có thể quyết định (PM và mọi thành viên BGĐ có quyền trong hạn mức A, chỉ BGĐ khi vượt), CC người yêu cầu; kết quả gửi người yêu cầu, CC người quyết định. VariationOrderCheck gửi mọi người có quyền CM review trừ người lập, CC người lập; kết quả kiểm tra đạt (`variation-order.checked`) hoặc trả lại gửi người lập, CC người kiểm tra. VariationOrder gửi đúng tập người có thể quyết định theo hạn mức B (trừ người lập và người kiểm tra), không CC người lập vì người lập đã nhận email kiểm tra đạt; kết quả gửi người lập, CC người quyết định và người kiểm tra. Email hủy yêu cầu vật tư gửi người yêu cầu, CC người hủy; nếu chính người yêu cầu hủy khi phiếu còn chờ duyệt, cùng email đó CC thêm tập người có thể quyết định để họ biết phiếu không cần duyệt nữa. Người yêu cầu tự hủy phiếu Nháp thì không có email (quyết định 10/12/2026). Giai đoạn 5 (Implemented): Quote gửi người duyệt của từng bước, CC người gửi và nhóm dự án của báo giá; kết quả gửi người gửi, CC người quyết định và nhóm dự án. InputPriceOffer, FinanceReview và WorkPackageBoq gửi email tài khoản của người duyệt đã chọn, CC người gửi và những người nhận CC đã chọn lúc gửi; người nhận CC chọn trong danh sách người dùng NICON đang hoạt động, không nhập tay địa chỉ To hay CC (quyết định 10/12/2026); danh sách chỉ gồm người xem được nhóm công việc đó và server từ chối người khác (quyết định 11/12/2026). Kết quả gửi người gửi, CC người quyết định và những người nhận CC đó; hồ sơ gửi trước giai đoạn 5 không lưu người gửi nên kết quả gửi người lập hồ sơ. CmSchedule gửi PM dự án, CC người gửi; kết quả gửi người gửi, CC PM; email rút gửi PM, CC người lập. ProjectSchedule gửi người duyệt đã chọn, CC người gửi; từ chối gửi người gửi, CC người duyệt; đổi người duyệt gửi người duyệt cũ, không CC người gửi vì người gửi đã ở CC của yêu cầu gửi người duyệt mới; phát hành gửi người gửi duyệt, CC người phát hành và người theo dõi tiến độ.
- **FR-038** (Implemented): Người được ủy quyền duyệt (`ApprovalDelegation` còn hiệu lực) MUST nhận email yêu cầu duyệt cùng lúc với người duyệt gốc, ở CC của email gửi người duyệt gốc (không có email riêng, quyết định 18/12/2026); người duyệt gốc MUST vẫn nhận. Ủy quyền hết hạn hoặc bị thu hồi MUST NOT còn nhận. DesignReview không ủy quyền được nên không có người ủy quyền. Giai đoạn 1, 2 và 4: làm được cho các luồng đã giao. Giai đoạn 3 (Implemented): cả năm luồng nằm trong danh sách luồng được ủy quyền, nên người được ủy quyền của từng người nhận yêu cầu cũng nhận; khi người được ủy quyền bấm quyết định, email kết quả CC cả người duyệt gốc và người đã bấm. Giai đoạn 5 (Implemented): Quote, InputPriceOffer, FinanceReview, WorkPackageBoq, CmSchedule và ProjectSchedule (đã nằm trong danh sách luồng được ủy quyền) gửi yêu cầu cho cả người được ủy quyền theo cùng quy tắc. Email rút kế hoạch CM (`cm-schedule.withdrawn`) và email đổi người duyệt tiến độ (`project-schedule.reassigned`) CC cả người được ủy quyền đã được CC trong email yêu cầu, để mọi người được hỏi đều biết không cần quyết định nữa (quyết định 11/12/2026).
- **FR-039** (Implemented): Email MUST mặc định bật. Mỗi loại email (luồng và sự kiện) MUST có công tắc bật tắt do ADMIN đặt ở `/admin/email-templates`; tắt thì hệ thống không xếp email vào hàng đợi, thông báo trong ứng dụng vẫn gửi, và thay đổi có hiệu lực không cần cập nhật mã. Server MUST kiểm quyền sửa công tắc. Giai đoạn 1, 2 và 4: làm được cho các email của ContractReview, ContractAppendix, OpportunityAssessment, TenderStage, DesignTask, DesignReview và IfcRelease; công tắc thứ hai ở `NotificationTemplate.Channel` bị từ chối cho mã này. Giai đoạn 3 (Implemented): mỗi email mới của TaskConfirmation, BoqRevision, MaterialRequest, VariationOrderCheck và VariationOrder có công tắc riêng. Giai đoạn 5 (Implemented): mỗi email của Quote, InputPriceOffer, FinanceReview, WorkPackageBoq, CmSchedule và ProjectSchedule có công tắc riêng.
- **FR-040** (Implemented): Email MUST bền vững: ghi vào hàng đợi chung trong cùng giao dịch với bước duyệt, gửi lại tự động khi lỗi với giãn cách tăng dần, sau số lần tối đa chuyển trạng thái Cần xử lý và báo người có quyền, và có màn xem trạng thái, lỗi, gửi lại như luồng báo giá. Hệ thống MUST dùng một cơ chế chung cho mọi luồng. Giai đoạn 1: làm được; màn hàng đợi và Gửi lại ở trang riêng Hàng đợi email (`/admin/email-queue`). Giai đoạn 5 (Implemented): bốn dịch vụ cũ (email duyệt báo giá, email duyệt nhóm công việc, email tiến độ dự án và email kế hoạch CM) gộp về hàng đợi chung, mỗi dịch vụ bỏ hàng đợi và worker riêng. Một lần chuyển dữ liệu chép mọi email đã có trong ba hàng đợi cũ (trạng thái, người nhận, CC, nội dung, số lần thử, thời điểm gửi, lỗi) sang hàng đợi chung, để lịch sử và Gửi lại còn ở `/admin/email-queue`, rồi xóa ba bảng cũ (quyết định 10/12/2026). Email đang chờ gửi lúc chuyển vẫn được worker chung gửi đúng một lần. Danh sách ảnh hưởng khi xóa báo giá, nhóm công việc và Dự án dùng nhóm email của hàng đợi chung thay cho nhóm cũ. Màn Cần xem lại email của tiến độ dự án (từng Dự án, chọn gửi lại hoặc bỏ email lỗi) bị bỏ: email lỗi của tiến độ hiện trạng thái Cần xử lý và Gửi lại ở `/admin/email-queue` như các luồng khác (quyết định 10/12/2026).
- **FR-041** (Implemented): Mỗi email MUST có tiêu đề và nội dung sửa được ở `/admin/email-templates`, danh sách biến, xem trước bằng dữ liệu mẫu ở `/admin/email-templates` và màn hàng đợi hiện đúng nội dung đã xếp hàng (chủ sản phẩm chọn cách này ngày 06/12/2026 thay cho bước xem trước khi gửi duyệt của báo giá), biến mã hóa HTML ở server, kiểm tra mẫu ở server, quyền sửa và quyền gửi. Giai đoạn 1: sửa mẫu, biến, xem trước dữ liệu mẫu do server dựng, mã hóa và kiểm tra ở server, quyền làm được. Giai đoạn 5 (Implemented): mẫu của bốn dịch vụ cũ (mẫu báo giá, mẫu nhóm công việc, mẫu tiến độ dự án và mẫu kế hoạch CM ở Cấu hình công trường) chuyển sang `/admin/email-templates`; tiêu đề và nội dung ADMIN đã sửa được giữ nguyên khi chuyển, biến cũ giữ tên, trừ biến đường dẫn `{{quoteUrl}}` và `{{workPackageUrl}}` đổi thành `{{link}}` như các luồng khác (lần chuyển dữ liệu tự đổi trong mẫu đã sửa). Bước xem trước email lúc gửi duyệt của Quote, nhóm công việc, CmSchedule và ProjectSchedule được giữ: người gửi vẫn xem đúng email sẽ đi và chọn người duyệt, CC ở đó trước khi gửi; email sau đó đi qua hàng đợi chung với đúng nội dung đã xem (quyết định 10/12/2026, quyết định 06/12/2026 chỉ áp dụng cho các luồng giai đoạn 1 đến 4).
- **FR-042** (Implemented): Người không có email hợp lệ MUST bị chặn ở bước chọn người duyệt và ở server khi gửi duyệt: danh sách chọn ghi rõ người thiếu email, server từ chối với mã lỗi ổn định nêu ai thiếu email và ai bổ sung được. Bước "mọi người đều duyệt" tự lấy mọi người có quyền: nếu một người thiếu email thì chặn gửi duyệt và nêu tên, không tự đổi chuỗi duyệt. Khi bước trước duyệt xong mà người duyệt kế tiếp thiếu email, server chặn việc duyệt bước trước với cùng mã lỗi và nêu tên người kế tiếp (quyết định 06/12/2026). Người nhận CC hoặc người gửi thiếu email không chặn bước duyệt và hệ thống không hiện cảnh báo riêng cho họ (chủ sản phẩm coi như hoàn thành, 16/12/2026). Giai đoạn 1: ContractReview làm được cả ba chỗ chặn. Giai đoạn 2: ContractAppendix chặn khi gửi duyệt; OpportunityAssessment và TenderStage chặn ở danh sách chọn (người thiếu email không hiện, có thông báo nêu tên) và ở server khi gửi hoặc khi duyệt bước trước. Giai đoạn 4: DesignTask chặn ở danh sách chọn người duyệt (người thiếu email không hiện, có thông báo nêu tên) và khi gửi duyệt đầu việc; DesignReview chặn ở danh sách người nhận cá nhân (cùng cách) và khi trình nội bộ nếu một người nhận thiếu email, kể cả người nằm trong phòng ban đã chọn, vì server mở rộng phòng ban thành từng người; IfcRelease chặn khi gửi duyệt nếu một người giữ bước thiếu email và khi duyệt bước trước nếu người giữ bước kế tiếp thiếu email. Server trả mã `APPROVAL_EMAIL_MISSING` kèm danh sách người thiếu; trang hiện câu dịch bốn ngôn ngữ. Giai đoạn 3 (Implemented): TaskConfirmation chặn ở danh sách chọn người duyệt của đầu việc (người thiếu email không hiện, có thông báo nêu tên) và khi báo xong nếu người xác nhận thiếu email, kể cả từng đầu việc con khi báo xong đầu việc cha. BoqRevision, MaterialRequest, VariationOrderCheck và VariationOrder không có danh sách chọn: server chặn gửi (với VariationOrder chặn cả lúc CM kiểm tra đạt) nếu một người trong tập thiếu email và nêu tên. Tập rỗng (không ai được quyết định) cũng chặn gửi với mã `APPROVAL_NO_DECIDER` (HTTP 400) nêu vai trò còn thiếu, câu dịch bốn ngôn ngữ (quyết định 10/12/2026). Mã `APPROVAL_EMAIL_MISSING` trả HTTP 400 ở mọi điểm chặn này. Cảnh báo riêng cho người nhận CC hoặc người gửi thiếu email không làm (quyết định 16/12/2026). Giai đoạn 5 (Implemented): Quote, InputPriceOffer, FinanceReview, WorkPackageBoq và ProjectSchedule ẩn người thiếu email ở danh sách chọn người duyệt (có thông báo nêu tên) và server chặn gửi với `APPROVAL_EMAIL_MISSING`; Quote chặn cả khi duyệt bước trước nếu người duyệt kế tiếp thiếu email. CmSchedule chặn gửi nếu PM dự án thiếu email, và chặn với `APPROVAL_NO_DECIDER` nếu Dự án chưa có PM. Khi ADMIN tắt email yêu cầu duyệt của một luồng, người thiếu email không chặn bước đó ở mọi luồng, vì email không gửi: danh sách chọn người duyệt hiện cả họ, cảnh báo thiếu ứng viên ở Cấu hình, Luồng duyệt báo giá không tính email, và server không từ chối; tập người quyết định rỗng vẫn chặn với `APPROVAL_NO_DECIDER` (quyết định 11/12/2026). Người nhận chính (To) của email yêu cầu duyệt đã bị khoá tài khoản thì server MUST chặn thao tác, không gửi email và trả `400 APPROVAL_RECIPIENT_LOCKED` nêu tên, để hộp thoại báo tài khoản đã khoá và người gửi chọn người khác (quyết định 21/12/2026). Áp dụng cho mọi thao tác gửi chọn người duyệt hoặc người xem xét, và cho người duyệt đã lưu sẵn khi email yêu cầu của bước đó đang bật.
- **FR-043** (Implemented): Giao hàng theo giai đoạn, mỗi giai đoạn một PR: (1) hạ tầng chung (hàng đợi, worker, công tắc, ủy quyền, CC, kiểm tra email) cùng một luồng mẫu; (2) nhóm CRM (ContractReview, OpportunityAssessment, ContractAppendix, TenderStage); (3) nhóm Cung ứng và Xây dựng (BoqRevision, MaterialRequest, VariationOrderCheck, VariationOrder, TaskConfirmation); (4) nhóm Thiết kế (DesignTask, DesignReview, IfcRelease và nhắc quá hạn IfcRelease); (5) gộp Quote, gói công việc, CmSchedule, ProjectSchedule về cơ chế chung, giao trong một PR (quyết định 10/12/2026). Mỗi PR cập nhật spec module của luồng, hướng dẫn người dùng mục 12.1 và hướng dẫn dev.
- **FR-045** (Implemented): Người giữ quyền `crm.contracts.cancel-signed` MUST huỷ được hợp đồng đã ký, đang thực hiện hoặc tạm dừng, kèm lý do từ 10 đến 1.000 ký tự (#658). Việc huỷ ghi lý do vào ghi chú hợp đồng. Cơ hội Won chỉ dựa vào hợp đồng đó MUST quay về Đàm phán (xác suất 50%, bỏ ngày chốt, báo giá thắng và gói thầu thắng, có dòng lịch sử); khi còn hợp đồng đã ký khác, cơ hội giữ nguyên. Trạng thái khách hàng giữ nguyên. Việc huỷ MUST trả BOQ hợp đồng gắn với hợp đồng đó (không tính BOQ của VO) về BOQ thầu đã duyệt, để hợp đồng lập lại đúng nhận lại được; cách huỷ thường cũng làm vậy và nhận lý do không bắt buộc. Quyền này chỉ ADMIN và Super Admin giữ theo mặc định, và Trưởng bộ phận Kinh doanh bị chặn rõ ràng dù có `crm.**`.
  - Gỡ, thay nguồn, hủy hoặc xóa vĩnh viễn hợp đồng đã ký cuối cùng dùng báo giá MUST đưa báo giá Đã chốt về trạng thái ngay trước khi chốt theo nhật ký, hoặc Hết hạn nếu đã quá hạn. Báo giá cũ từng được khách duyệt rồi mới ký trở về Đã gửi khách nếu còn hạn. Nếu nhật ký thiếu trạng thái trước khi chốt dùng được, báo giá Tệp trở về Đã duyệt, Suất đầu tư và BOQ trở về Đã gửi khách. Hạn đã qua luôn đưa báo giá về Hết hạn. Máy chủ xóa ngày chốt, ghi số hợp đồng và lý do trong lịch sử, và thực hiện cùng giao dịch. Quy tắc áp dụng cả khi báo giá chưa gắn Cơ hội. Còn hợp đồng đã ký khác thì giữ Đã chốt. Bảng ảnh hưởng xóa hợp đồng nêu thay đổi của báo giá. Báo giá rời tỷ lệ trúng cho tới khi có kết quả mới theo FR-070. Kỳ KPI đã khóa giữ số đã chốt.

#### Lưu trữ, khôi phục và xóa vĩnh viễn (#739 đợt 5)

- **FR-046** (Implemented): Lead, Cơ hội, Báo giá, Khảo sát, Gói thầu và Hồ sơ năng lực MUST dùng lưu trữ thay cho xóa theo `010-platform` FR-022, FR-027 và FR-028: bắt buộc lý do 3 đến 500 ký tự, ba quyền riêng lưu trữ, khôi phục, xóa vĩnh viễn cho từng loại, hạn khôi phục chụp lúc lưu trữ. Phạm vi dữ liệu (người phụ trách hoặc xem tất cả) giữ như thao tác xóa hiện có. Thao tác xóa hàng loạt, nếu có, thành lưu trữ hàng loạt. Quyết định theo ủy quyền ngày 27/12/2026, đã chốt 28/12/2026: Khảo sát giữ phạm vi của thao tác xóa hiện có: người khảo sát, người tạo phiếu, PM dự án, người tạo dự án hoặc người có quyền `crm.surveys.manage.all`. Người chỉ đi cùng có thể xem Khảo sát. Danh sách và chi tiết chỉ hiện thao tác lưu trữ, khôi phục, xóa vĩnh viễn khi người xem có quyền và thuộc phạm vi thao tác. Gói thầu và Hồ sơ năng lực không giới hạn theo người phụ trách. Vai trò đang có quyền quản lý một trong ba loại này được lưu trữ và khôi phục; quyền xóa vĩnh viễn mặc định chỉ SUPER_ADMIN và ADMIN giữ.
- **FR-047** (Implemented): Bản đã lưu trữ MUST chỉ xem: mọi thao tác ghi (sửa, chuyển giai đoạn, chuyển Lead, hoàn tác chuyển, gửi duyệt, quyết định duyệt, gửi khách, đính tệp, hủy) bị từ chối với mã lỗi ổn định `RECORD_ARCHIVED` và lời nhắn nói cần khôi phục. Tạo mới hoặc đổi một liên kết trỏ tới bản đã lưu trữ (Báo giá, Khảo sát, Hợp đồng trên Cơ hội; Hợp đồng trên Báo giá; RFQ, gói việc trên Gói thầu; gắn Hồ sơ năng lực vào checklist) cũng bị từ chối. Liên kết có sẵn giữ nguyên và hiển thị nhãn Đã lưu trữ. Ngoại lệ: khi Cơ hội đổi Dự án, Báo giá đã lưu trữ của Cơ hội đó chuyển theo cùng Dự án. Quyết định theo ủy quyền ngày 27/12/2026, đã chốt 28/12/2026: Mở lại gói việc phòng ban của Gói thầu đã lưu trữ bị từ chối. Mở xem Gói thầu đã lưu trữ không ghi thêm mốc sẵn sàng. Thử lại và xử lý xung đột Drive bằng tay bị từ chối nếu Khảo sát đã lưu trữ. Nếu gói thầu không còn cho phép tạo RFQ, trang đang lọc theo gói thầu chặn tạo mới. Người dùng bỏ lọc trước khi tạo RFQ riêng của dự án. Hai việc hệ thống vẫn chạy trên bản đã lưu trữ: đồng bộ Drive cập nhật trạng thái tệp của Khảo sát, và việc dọn đầu việc gỡ liên kết đầu việc khỏi dòng checklist. Ngoại lệ: BOQ dự án vẫn được lấy dự toán đã duyệt của Gói thầu đã lưu trữ làm nguồn.
- **FR-048** (Implemented): Bản đã lưu trữ MUST rời danh sách đang dùng, Kanban, pipeline, số đếm việc đang mở, ô chọn liên kết, nhắc việc, email nhắc và hàng chờ duyệt. KPI và phễu theo kỳ (Lead tạo và chuyển đổi, phản hồi Lead đầu tiên, Cơ hội tạo, thắng, thua, Gói thầu và Báo giá có kết quả, hạng mục gói thầu đúng hạn) MUST vẫn tính mọi bản chưa bị xóa vĩnh viễn, kể cả bản đã lưu trữ. Lưu trữ không đổi được tỷ lệ của kỳ đã qua. Tổng tiền Báo giá trong báo cáo dự án không tính Báo giá đã lưu trữ, khớp với danh sách của dự án. Quyết định theo ủy quyền ngày 27/12/2026, đã chốt 28/12/2026: Danh sách Gói thầu mở từ báo cáo (theo hồ sơ đã nộp hoặc khoảng ngày) gồm cả bản đã lưu trữ, để khớp với tổng số. Khi phiếu Cổng 1 còn Nháp hoặc đang chờ duyệt, điều kiện khảo sát hoàn thành chỉ tính Khảo sát chưa lưu trữ. Khi đang chờ duyệt, không mở lại hoặc đổi cơ hội của Khảo sát đã hoàn thành. Bước duyệt cuối kiểm tra lại rằng còn ít nhất một Khảo sát đã hoàn thành và chưa lưu trữ trong cùng giao dịch duyệt. Phiếu đã duyệt giữ nguyên khi một Khảo sát của nó được lưu trữ. Danh sách khảo sát trên phiếu vẫn hiện bản đã lưu trữ kèm nhãn Đã lưu trữ.
- **FR-049** (Implemented): Lưu trữ đi từ hồ sơ con lên hồ sơ cha và MUST bị từ chối, kèm tên hồ sơ liên quan, khi: Cơ hội còn Báo giá, Khảo sát hoặc Gói thầu đã trúng chưa lưu trữ, còn gói việc phòng ban đang mở (chưa hoàn thành, chưa hủy), còn bất kỳ Hợp đồng nào, hoặc đang chờ duyệt Cổng 1; Báo giá đang chờ duyệt, email duyệt chưa gửi xong, email báo giá đang gửi cho khách, được Hợp đồng tham chiếu hoặc còn gói việc phòng ban đang mở; Khảo sát gắn Cơ hội đang chờ duyệt Cổng 1 hoặc còn tệp đang xử lý; Gói thầu đang chờ duyệt một bước hoặc còn gói việc phòng ban đang mở; Hồ sơ năng lực được checklist của gói thầu Đang chuẩn bị dùng. Email duyệt đang chờ gửi hoặc đang gửi cũng chặn. Lời nhắn nói cách gỡ: Báo giá thì rút duyệt; Cơ hội, Khảo sát, Gói thầu thì người duyệt hiện tại phải duyệt hoặc trả lại trước. Việc kiểm tra và ghi MUST nằm trong cùng một giao dịch. Quyết định theo ủy quyền ngày 27/12/2026, đã chốt 28/12/2026: Tệp Khảo sát đang chờ đẩy lên Drive không chặn; chỉ tệp đang được xử lý mới chặn. Dự toán gói thầu ở trạng thái Đã gửi duyệt không chặn lưu trữ Gói thầu và giữ nguyên trạng thái khi khôi phục. Hồ sơ năng lực bị chặn khi một dòng checklist của gói thầu Đang chuẩn bị, chưa lưu trữ, đã chọn chính hồ sơ đó.
- **FR-050** (Implemented): Hồ sơ đã qua duyệt hoặc đã ra ngoài công ty MUST cần thêm quyền của bước đó để lưu trữ và khôi phục: Báo giá Đã duyệt, Đã gửi khách, Đã chốt, Không thành công hoặc Hết hạn cần `crm.quotes.approve`; Gói thầu đã rời Đang chuẩn bị cần `crm.tenders.mark-result`. Quyền thêm tính theo trạng thái hiện tại của hồ sơ. Quyết định theo ủy quyền ngày 27/12/2026, đã chốt 28/12/2026: Gói thầu Đã hủy được tính là đã rời Đang chuẩn bị. Khảo sát và Hồ sơ năng lực không cần quyền thêm.
- **FR-051** (Implemented): Khôi phục MUST trả đúng trạng thái, người phụ trách và liên kết trước đó, và MUST bị từ chối khi quá hạn, khi tác vụ xóa vĩnh viễn đang chạy hoặc đã gỡ một tệp trên Drive, hoặc hồ sơ cha đang lưu trữ (Báo giá, Khảo sát có Cơ hội đã lưu trữ; Cơ hội tạo từ Gói thầu khôi phục được độc lập). Gói thầu khôi phục được dù checklist trỏ tới Hồ sơ năng lực đã lưu trữ; dòng đó hiện nhãn Đã lưu trữ. Quyết định theo ủy quyền ngày 27/12/2026, đã chốt 28/12/2026: Gói thầu khôi phục được khi Cơ hội trúng thầu của nó đang lưu trữ, dù việc này để một Gói thầu đã trúng đang dùng nằm dưới Cơ hội đã lưu trữ. Gói thầu được khôi phục vẫn dùng liên kết Hồ sơ năng lực đã có làm bằng chứng. Khảo sát không khôi phục được khi tác vụ xóa vĩnh viễn Dự án của nó đang chạy hoặc đã gỡ tệp.
  - Khôi phục báo giá MUST kiểm khách hàng trực tiếp chưa lưu trữ, kể cả khi không có Cơ hội. Nếu có Cơ hội, giữ kiểm tra hồ sơ cha.
- **FR-052** (Implemented): Xóa vĩnh viễn MUST chỉ chạy trên bản đã lưu trữ, giữ bảng ảnh hưởng, mã xác nhận và các điều kiện chặn hiện có của từng loại (`010-platform` FR-010). Khi bắt đầu xử lý, tác vụ kiểm tra lại quyền xem, quyền xóa vĩnh viễn và phạm vi hồ sơ của người yêu cầu. Xóa vĩnh viễn Dự án gỡ liên kết và giữ lại Cơ hội, Báo giá, kể cả bản đã lưu trữ. Quyết định theo ủy quyền ngày 27/12/2026, đã chốt 28/12/2026: Gói thầu đã rời Đang chuẩn bị không xóa vĩnh viễn được và ở lại trong lưu trữ. Xóa vĩnh viễn Gói thầu giữ lại RFQ và gói việc phòng ban, chỉ gỡ liên kết, và bảng ảnh hưởng nêu cả hai. Hồ sơ năng lực không xóa vĩnh viễn được khi checklist, lịch sử bằng chứng hoặc hồ sơ đã nộp của một gói thầu còn dùng nó. Xóa vĩnh viễn Dự án bị chặn khi Dự án còn Khảo sát chưa lưu trữ, hoặc còn Khảo sát có tệp đang đồng bộ hay đang được nơi khác dùng. Khi bật cài đặt xóa tệp Drive, Khảo sát còn thư mục Drive cũng chặn. Khảo sát đã lưu trữ không vướng các điều kiện đó bị xóa cùng Dự án, kể cả khi còn trong hạn khôi phục; người xóa chỉ cần quyền `operations.projects.delete`. Quyết định theo ủy quyền ngày 27/12/2026, đã chốt 28/12/2026: Khảo sát đã hoàn thành không xóa vĩnh viễn được khi Cơ hội liên kết có phiếu Cổng 1 đã duyệt, kể cả qua xóa vĩnh viễn Dự án. Xóa vĩnh viễn Cơ hội đó sẽ xóa phiếu và gỡ liên kết, khi đó khảo sát xóa được. Quyết định theo ủy quyền ngày 28/12/2026, đã chốt 28/12/2026: khảo sát là bằng chứng như trên thì không mở lại và không đổi sang cơ hội khác được, vì làm vậy sẽ gỡ được điều kiện chặn xóa.

#### Lưu trữ, khôi phục và xóa vĩnh viễn Khách hàng (#739 đợt 6, PR đầu)

- **FR-053** (Partial): Mỗi khách hàng lưu trữ riêng. Lưu trữ cần lý do từ 3 đến 500 ký tự sau khi bỏ khoảng trắng ở hai đầu. Máy chủ lưu người thực hiện và thời điểm UTC, không đặt hạn khôi phục (FR-056). Lưu trữ giữ nguyên trạng thái quan hệ, người phụ trách, người liên hệ, lịch sử chăm sóc, tài liệu, bản dịch và liên kết. Nhật ký lưu trữ và khôi phục ghi cùng giao dịch với thao tác. Lưu trữ, khôi phục, xem ảnh hưởng và xóa vĩnh viễn cần `crm.customers.view` và quyền riêng `crm.customers.archive`, `crm.customers.restore` hoặc `crm.customers.purge` theo thao tác. Phạm vi là khách hàng do mình phụ trách hoặc có `crm.customers.view.all`. Cấp quyền mặc định theo `010-platform` FR-027.
- **FR-054** (Implemented, #955): Máy chủ kiểm tra khi lưu trữ, báo loại việc đang chặn và chỉ kèm mã hoặc liên kết mà người thao tác được xem. Các việc sau chặn lưu trữ:
  - Tác vụ xóa vĩnh viễn hồ sơ liên quan đang chờ, đang chạy hoặc chưa xử lý xong tệp.
  - Cơ hội chưa lưu trữ ở Tiếp cận, Khảo sát, Báo giá / Đấu thầu hoặc Thương thảo. Gói thầu chưa lưu trữ đang chuẩn bị, đã nộp hay còn chờ duyệt bước.
  - Báo giá chưa lưu trữ đang chờ duyệt, hoặc Báo giá thắng còn ở Nháp, Đã duyệt hay Đã gửi khách. Tra theo khách hàng lưu trực tiếp trên báo giá. Báo giá chưa lưu trữ, không gắn Cơ hội, Đã duyệt và còn hiệu lực đến hết ngày theo múi giờ cài đặt cũng chặn. Riêng với điều kiện mới, Nháp, Hết hạn, Không thành công và Đã hủy không chặn. Thông báo hướng dẫn ghi Không thành công, hủy hoặc lưu trữ báo giá. Báo giá có Cơ hội giữ điều kiện hiện hành.
  - Hợp đồng ở trạng thái khác Đã hủy hoặc Đã thanh lý. Dự án nghiệp vụ hoặc Dự án thiết kế ở trạng thái khác Hoàn thành hoặc Đã hủy. Phiếu Khiếu nại hoặc Bảo hành chưa đóng của dự án thuộc khách hàng.
  - Nhóm công việc phòng ban đang lên kế hoạch hoặc đang thực hiện gắn với Cơ hội, Báo giá hoặc Gói thầu của khách hàng, kể cả gói rà soát của Tài chính và kể cả khi Cơ hội đã Thua. Thông báo nêu mã nhóm người thao tác được xem, đếm số còn lại và đề nghị người phụ trách nhóm hoàn thành hoặc hủy. Nguồn: FR-049; `SalesRecordArchiveService.cs:167, 200, 262`; `PendingApprovalService.cs:547`; PRD v2 dòng 347.
    - Đối chiếu nguồn, 28/12/2026: **giữ**. Tình huống: Cơ hội đã Thua nhưng nhóm công việc của phòng Thiết kế còn đang thực hiện. Góp ý của NICON: `docs/Nicon/MoMs/2026-11-19/PRD_v2_NICON_Management_System.md` dòng 347, chặn hủy khi còn dữ liệu liên kết. [Procore, ngừng dùng công ty](https://v2.support.procore.com/product-manuals/directory-company/tutorials/inactivate-a-company-in-the-company-directory) chặn khi công ty còn người dùng đang hoạt động gắn với dự án đang chạy, và yêu cầu chuyển hoặc gỡ người trước. [Procore, gộp công ty trùng trước khi nối ERP](https://v2.support.procore.com/product-manuals/erp-integrations-company/tutorials/consolidate-duplicate-companies-in-the-company-directory) chặn khi công ty còn nằm trên một cam kết. [Odoo 19, mã nguồn `res_partner.py`](https://github.com/odoo/odoo/blob/19.0/odoo/addons/base/models/res_partner.py) chỉ chặn lưu trữ liên hệ gắn với tài khoản đang hoạt động, không xét việc còn mở. Chọn cách của Procore: máy chủ từ chối tạo hoặc mở lại nhóm công việc của khách đã lưu trữ (FR-055), nên việc dở phải xong hoặc hủy trước.
  - Dự án còn hạn bảo hành, tính cả ngày hết hạn theo múi giờ của hệ thống; thông báo nêu ngày đó. Dự án có cổng 6 đã duyệt dùng hạn ghi ở cổng đó. Dự án Hoàn thành không có cổng 6 thì máy chủ tính cho từng hợp đồng bán ra có thi công, chưa hủy và có số tháng bảo hành: lấy ngày muộn hơn giữa ngày bàn giao thực tế cuối cùng của dự án và ngày quyết toán hợp đồng, rồi cộng số tháng theo tháng lịch. Thiếu một ngày thì dùng ngày còn lại, thiếu cả hai thì dùng ngày thanh lý; hạn muộn nhất là hạn của dự án. Hợp đồng đã thanh lý không ghi số tháng bảo hành thì không chặn. Nguồn: Bộ quy trình dòng 134, 233, 244; Góp ý v2 dòng 312; `ProjectClosureConditions.cs:190`; `ProjectClosureService.cs:229`; `ContractService.cs:731, 1825-1850`; migration `20261130021740_ContractSettlementLiquidation`.
    - Đối chiếu nguồn, 28/12/2026: **giữ**. Tình huống: Dự án Hoàn thành từ trước khi có cổng 6, bàn giao 10/03, quyết toán 20/05, bảo hành 12 tháng; khách hàng bị chặn lưu trữ đến hết 20/05 năm sau. Góp ý của NICON: `docs/Nicon/MoMs/2026-11-19/Bo_quy_trinh_quan_ly_cong_viec_NICON.md` dòng 233 bắt đầu tính bảo hành khi duyệt cổng 6; dòng 134 đòi cả bàn giao và quyết toán để qua cổng 6. Ngày muộn hơn trong hai ngày là ngày sớm nhất cổng 6 có thể được duyệt, nên hạn thay thế theo cùng cách tính với FR-056 của `001-projects`.
    - Căn cứ pháp lý: [Nghị định 207/2026/NĐ-CP](https://vanban.chinhphu.vn/?pageid=27160&docid=218450&classid=1&typegroupid=4), Điều 32 khoản 5, tính thời hạn bảo hành công trình từ khi chủ đầu tư nghiệm thu; hiệu lực từ 01/07/2026 (Điều 52 khoản 1). Mức tối thiểu tại điểm a và b áp dụng cho công trình dùng vốn nhà nước; vốn khác có thể tham khảo (điểm c). Nhà ở theo pháp luật về nhà ở (Điều 33 khoản 6). [Procore, kết thúc công trình](https://www.procore.com/library/construction-closeout) cũng nêu bảo hành tay nghề thường bắt đầu khi công trình cơ bản hoàn thành; [Procore, thông tin chung của dự án](https://v2.support.procore.com/product-manuals/admin-project/tutorials/update-general-project-information) để người dùng tự nhập ngày bắt đầu và ngày kết thúc bảo hành.
    - Hai mốc bàn giao và quyết toán thường sau nghiệm thu, nên hạn này có thể dài hơn hạn theo luật. Hạn chỉ dùng để chặn lưu trữ, không thay thời hạn bảo hành trong hợp đồng hoặc theo luật. Số tháng lấy từ từng hợp đồng; hệ thống không tự điền số khi hợp đồng bỏ trống. Bảo hành riêng của thiết bị (Điều 32 khoản 6) chưa có trường dữ liệu nên không được tính.

  Việc chăm sóc khách hàng sau bàn giao (CV-01) không chặn: đầu việc giữ người làm, hạn và nhắc quá hạn cho đến khi hoàn thành hoặc hủy. Nguồn: Bộ quy trình dòng 245, 258; `001-projects` mục Yêu cầu khách hàng chưa giao; `DepartmentWorkPackage.cs:149-179`.

  Đối chiếu nguồn, 28/12/2026: **giữ**. Tình huống: Dự án đã hết bảo hành, nhân viên Kinh doanh còn một việc thăm khách tuần sau. Góp ý của NICON: `docs/Nicon/MoMs/2026-11-19/Bo_quy_trinh_quan_ly_cong_viec_NICON.md` dòng 245 (chăm sóc định kỳ sau bàn giao) và dòng 258 (việc có người làm và hạn). [Odoo 19, mã nguồn `res_users.py`](https://github.com/odoo/odoo/blob/19.0/addons/mail/models/res_users.py) vẫn đếm hoạt động của bản ghi đã lưu trữ cho người được giao. [Procore, chuyển dự án sang không hoạt động](https://v2.support.procore.com/product-manuals/admin-project/tutorials/change-a-projects-status-to-active-or-inactive) thì ngừng email quá hạn của phần lớn công cụ, trong đó có Tasks. Chọn cách của Odoo vì việc đã giao có người làm và hạn riêng, hoàn thành được mà không cần sửa hồ sơ khách. Việc này lặp theo lịch, nên nếu chặn thì khách đã xong bảo hành có thể không bao giờ lưu trữ được.
- **FR-055** (Implemented, #955): Danh sách Đang dùng, số đếm theo trạng thái, bản xuất khách hàng, ô chọn khách hàng khi lập hoặc sửa hồ sơ, nhắc chăm sóc và nhắc báo giá sắp hết hạn chỉ lấy khách hàng chưa lưu trữ. Nhắc gọi hoặc thăm khách đang mở rời danh sách nhắc và giữ trong lịch sử; lượt gửi đã nhận trước khi lưu trữ có thể hoàn tất. Báo giá giữ trạng thái và vẫn hết hạn theo FR-048; lượt nhắc bị bỏ qua không ghi là đã nhắc, nên sau khi khôi phục quy tắc cũ áp dụng lại (nguồn: `CrmDueReminderService.cs:172`; `QuoteService.cs:1398-1413`; FR-048). Lịch chăm sóc định kỳ giao sau này không tạo việc mới cho khách đã lưu trữ. Ô lọc theo khách hàng, gồm lịch sử hợp đồng, vẫn giữ khách đã lưu trữ. Mục Đã lưu trữ và trang chi tiết theo quyền xem có nhãn, lý do và dòng cho biết khách hàng khôi phục được bất kỳ lúc nào. Lead, Cơ hội, Báo giá, Gói thầu, Hợp đồng, Dự án thiết kế, Dự án, Tài liệu dự án và Khiếu nại (kể cả ô chọn dự án khi lập phiếu) hiện tên khách kèm nhãn Đã lưu trữ. Báo cáo, hồ sơ cung ứng, thư và bản xuất lịch sử giữ tên đã ghi. Máy chủ từ chối sửa khách hàng và dữ liệu thuộc hồ sơ đó, gắn mới hoặc đổi sang khách đã lưu trữ, tạo hoặc mở lại nhóm công việc gắn Cơ hội, Báo giá, Gói thầu của khách đó, và mở lại công việc cần khách đó, gồm Dự án Hoàn thành (`001-projects` FR-058). Hồ sơ độc lập vẫn đọc và xử lý theo quyền của nó, gồm ghi nhận, mở lại và xử lý Khiếu nại hoặc Bảo hành theo QT-07, và hoàn tác chuyển Lead khi thao tác chỉ gỡ liên kết và giữ hồ sơ khách hàng.
  - Đối chiếu nguồn cho nhắc báo giá, 28/12/2026: **giữ**. Tình huống: Cơ hội đã Thua, Báo giá Đã gửi khách còn 5 ngày hiệu lực, khách hàng được lưu trữ hôm nay. Tài liệu của NICON trong `docs/Nicon/MoMs/` không nói về nhắc báo giá. [Procore, chuyển dự án sang không hoạt động](https://v2.support.procore.com/product-manuals/admin-project/tutorials/change-a-projects-status-to-active-or-inactive) ngừng email quá hạn của RFQ và nhiều công cụ khác. [Odoo 19, hạn báo giá](https://github.com/odoo/documentation/blob/19.0/content/applications/sales/sales/sales_quotations/deadline.rst) chỉ mô tả ngày hết hạn, và [tác vụ định kỳ của phân hệ bán hàng](https://github.com/odoo/odoo/blob/19.0/addons/sale/data/ir_cron.xml) không có lượt nhắc báo giá sắp hết hạn. Khách đã lưu trữ thì không còn bước bán hàng nào cần nhắc; Báo giá vẫn tự hết hạn nên dữ liệu không sai. Số ngày nhắc vẫn đặt trên từng Báo giá.
  - Đối chiếu nguồn cho ô chọn, nhắc gọi và khiếu nại, 28/12/2026: **giữ**. [Procore, ngừng dùng công ty](https://v2.support.procore.com/product-manuals/directory-company/tutorials/inactivate-a-company-in-the-company-directory) bỏ công ty khỏi ô chọn và giữ lịch sử; [Odoo 19, danh bạ](https://github.com/odoo/documentation/blob/19.0/content/applications/essentials/contacts.rst) bỏ liên hệ khỏi danh sách chính và cho tìm bằng bộ lọc Đã lưu trữ. Odoo vẫn nhắc hoạt động trên bản ghi đã lưu trữ; ở đây nhắc gọi thuộc chính hồ sơ khách nên dừng theo cách Procore làm với dự án không hoạt động. Ghi khiếu nại sau lưu trữ dựa trên `docs/Nicon/MoMs/2026-11-19/Bo_quy_trinh_quan_ly_cong_viec_NICON.md` dòng 241; Procore cũng cho người có quyền tạo mục mới trong dự án không hoạt động.
- **FR-055a** (Partial): Máy chủ kiểm tra trùng mã số thuế của doanh nghiệp và số điện thoại chính của khách hàng cá nhân, kể cả với khách đã lưu trữ.
  - Khi thêm, sửa, đổi hoặc xóa người liên hệ chính của khách cá nhân, máy chủ chỉ kiểm tra trùng nếu số điện thoại chính thay đổi. Khi xóa, máy chủ kiểm tra số của người liên hệ còn lại có mã nhỏ nhất trước khi chuyển người đó thành liên hệ chính. Nếu trùng với khách cá nhân khác, máy chủ giữ nguyên danh sách liên hệ cho đến khi người dùng nhập lý do và xác nhận trong hộp thoại báo trùng của màn hình Khách hàng.
  - Nếu khách trùng đã lưu trữ và còn khôi phục được theo FR-056, thông báo nói rõ và đề nghị người có quyền khôi phục. Nếu FR-056 đang chặn khôi phục vì tác vụ xóa vĩnh viễn, thông báo hướng dẫn chờ tác vụ xong hoặc ghi lý do để tiếp tục. Cả hai thông báo chỉ nêu mã, tên khi người thao tác được xem khách đó. Thông báo trùng với khách đang dùng giữ như hiện nay. Có cả hồ sơ đang dùng và đã lưu trữ thì thông báo chỉ đến hồ sơ đang dùng.
  - Đối chiếu nguồn, 28/12/2026: **điều chỉnh**. Tình huống: một doanh nghiệp đã lưu trữ hai năm trước quay lại với công trình mới, nhân viên nhập đúng mã số thuế cũ. Tài liệu của NICON trong `docs/Nicon/MoMs/` không nói về khách trùng. [Odoo 19, mã nguồn `res_partner.py`](https://github.com/odoo/odoo/blob/19.0/odoo/addons/base/models/res_partner.py) cảnh báo trùng mã số thuế cả với liên hệ đã lưu trữ, để người dùng dùng lại hồ sơ cũ và giữ lịch sử. [Odoo 19, gộp Lead tương tự](https://github.com/odoo/documentation/blob/19.0/content/applications/sales/crm/pipeline/merge_similar.rst) so khớp số điện thoại. [Procore, gộp công ty](https://v2.support.procore.com/product-manuals/directory-company/tutorials/merge-companies) gộp các hồ sơ trùng và không hoàn tác được. Quy tắc giữ việc tính cả khách đã lưu trữ và cách ghi lý do để tạo trùng.
  - Phần điều chỉnh: bản trước luôn đề nghị khôi phục, kể cả khi FR-056 từ chối, nên nhân viên không có bước tiếp theo. Thông báo nay tách hai trường hợp. Không làm chức năng gộp khách hàng trong đợt này.
- **FR-056** (Partial): Khách hàng đã lưu trữ khôi phục được bất kỳ lúc nào; số ngày ở `010-platform` FR-028 không áp dụng cho Khách hàng. Khôi phục chỉ bị từ chối khi còn tác vụ xóa vĩnh viễn đang chờ, đang chạy hoặc giữ tệp. Nếu tác vụ đã xóa dữ liệu không thể hoàn tác thì không khôi phục được. Tác vụ đã hủy và trả đủ tệp không chặn khôi phục. Khi hủy tác vụ, máy chủ trả cả tệp đã vào khu cách ly mà chưa kịp ghi trạng thái. Khôi phục đưa khách hàng trở lại phạm vi đang dùng theo quy tắc của trạng thái quan hệ cũ. Khôi phục Khách hàng trước Cơ hội, Gói thầu hoặc hồ sơ khác cần dùng lại khách hàng đó. Hồ sơ ở trong mục Đã lưu trữ cho đến khi được khôi phục hoặc người có quyền xác nhận xóa vĩnh viễn. Mỗi lần lưu trữ mới làm bản xem ảnh hưởng cũ mất hiệu lực.
  - Đối chiếu nguồn, 28/12/2026: **giữ**. Tình huống: Khách hàng và một Cơ hội của khách cùng đã lưu trữ, nhân viên muốn làm tiếp Cơ hội đó. [Procore, dùng lại công ty](https://v2.support.procore.com/product-manuals/directory-company/tutorials/reactivate-a-company-in-the-company-directory) đưa công ty trở lại danh bạ công ty và các danh bạ dự án đã có trước đó, nên khôi phục khách trước rồi tới hồ sơ con là phù hợp.
  - Đối chiếu nguồn cho hạn khôi phục, 28/12/2026: **điều chỉnh**, bỏ hạn cho riêng Khách hàng. Tình huống: khách có Dự án Hoàn thành đã lưu trữ quá số ngày khôi phục, rồi quay lại với công trình mới. Theo bản trước, khách này không khôi phục được, không xóa vĩnh viễn được vì còn hồ sơ liên kết, và Dự án cũ không mở lại được. Góp ý của NICON: `docs/Nicon/MoMs/2026-11-19/Bo_quy_trinh_quan_ly_cong_viec_NICON.md` dòng 237 muốn giữ quan hệ để khách quay lại; `docs/Nicon/MoMs/2026-11-19/Gop_y_lap_trinh_v2_NICON_Management_System.md` dòng 49 yêu cầu lưu trữ có lý do và không nêu hạn khôi phục.
  - Nguồn ngoài: [Procore, ngừng dùng công ty trong dự án](https://v2.support.procore.com/product-manuals/directory-project/tutorials/deactivate-a-company-in-the-project-directory) cho khôi phục bất kỳ lúc nào; [Procore, dùng lại công ty](https://v2.support.procore.com/product-manuals/directory-company/tutorials/reactivate-a-company-in-the-company-directory) không nêu hạn. [Odoo 19, danh bạ](https://github.com/odoo/documentation/blob/19.0/content/applications/essentials/contacts.rst) cho bỏ lưu trữ khi muốn làm việc lại với liên hệ, cũng không nêu hạn.
  - Lý do chỉ đổi cho Khách hàng: đây là dữ liệu gốc mà Cơ hội, Hợp đồng và Dự án cùng trỏ tới, nên tạo hồ sơ thay thế sẽ tách lịch sử của một khách thành hai. Hết hạn cũng không làm hệ thống tự xóa khách, nên hạn không bảo vệ dữ liệu nào. Các loại đã giao theo FR-028 là hồ sơ của từng việc, lập bản mới được, và giữ nguyên hạn. Không chọn cách thêm quyền gia hạn hoặc khôi phục quá hạn, vì cách đó cần thêm quyền và màn hình mà vẫn để lại hạn.
- **FR-057** (Implemented, #955): Chỉ xem ảnh hưởng và xóa vĩnh viễn Khách hàng đã lưu trữ. Mọi Cơ hội, Báo giá, Gói thầu, Hợp đồng, Dự án thiết kế, Dự án nghiệp vụ còn liên kết đều chặn, kể cả hồ sơ đã đóng hoặc đã lưu trữ. Tra báo giá theo khách hàng lưu trực tiếp, kể cả báo giá chưa gắn Cơ hội. Tệp dùng chung hoặc chưa xác định được cách dọn an toàn cũng chặn. Bảng ảnh hưởng liệt kê dữ liệu sẽ xóa, gồm cả lượt nhắc chăm sóc đã ghi, các liên kết sẽ gỡ trên Lead đã chuyển đổi và tài liệu dự án, và các mục đang chặn. Xóa cần mã `CUSTOMER-{id}`, phiên bản hồ sơ và kế hoạch còn hiệu lực. Tác vụ kiểm tra lại quyền và phạm vi của người yêu cầu trước khi xử lý, giữ nhật ký và dùng quy trình dọn tệp hiện có. Nếu máy chủ từ chối trước khi tạo tác vụ, hồ sơ và tệp giữ nguyên. Tác vụ đã tạo mà chưa xong thì máy chủ trả mã tác vụ để theo dõi. Tác vụ tạo trước bản này cho khách chưa lưu trữ bị hủy và trả tệp; tác vụ đã xóa dữ liệu khách thì được hoàn tất phần dọn tệp và nhật ký. Máy chủ chặn xóa Hợp đồng nếu việc xóa làm Cơ hội Thắng của khách đã lưu trữ mở lại: khôi phục khách hàng trước.
  - Đối chiếu nguồn, 28/12/2026: **giữ**. Tình huống: một khách nhập nhầm, chưa có Cơ hội hay Hợp đồng, được xóa; khách có một Cơ hội đã Thua thì không. Góp ý của NICON: `docs/Nicon/MoMs/2026-11-19/PRD_v2_NICON_Management_System.md` dòng 216, 347 và `docs/Nicon/MoMs/2026-11-19/Gop_y_lap_trinh_v2_NICON_Management_System.md` dòng 49 muốn bỏ hẳn xóa vĩnh viễn. [Procore, ngừng dùng công ty](https://v2.support.procore.com/product-manuals/directory-company/tutorials/inactivate-a-company-in-the-company-directory) cũng không cho xóa công ty, để giữ dữ liệu lịch sử. [Odoo 19, mã nguồn `res_partner.py`](https://github.com/odoo/odoo/blob/19.0/odoo/addons/base/models/res_partner.py) cho xóa liên hệ khi không gắn tài khoản đang hoạt động, và khuyên lưu trữ khi còn gắn. Giữ xóa vĩnh viễn theo quyết định ngày 13/12/2026 tại `010-platform` FR-022, nhưng chỉ cho khách không còn hồ sơ nghiệp vụ liên kết, nên lịch sử mà NICON và Procore muốn bảo vệ vẫn còn.

Tài liệu của NICON trong `docs/Nicon/MoMs/` là góp ý đầu vào, không tự thành quy tắc. Mỗi quy tắc riêng của Khách hàng ở trên ghi góp ý đó, nguồn bên ngoài đã đọc ngày 28/12/2026 và lý do giữ hoặc điều chỉnh.

#### Phản hồi CRM ngày 30/12/2026 (#954)

Các quyết định chốt ngày 31/12/2026. Số ô và số dòng dưới đây trỏ tới [phản hồi của NICON ngày 30/12](../../docs/Nicon/MoMs/2026-12-30/Phan_hoi_web_Nicon_30-12-2026.md).

- **FR-058** (Implemented, #954): Mục Lead MUST rời menu. Tab Lead trong trang Khách hàng MUST gồm cả Lead chưa gắn khách và giữ thao tác tạo, sửa, chuyển đổi, hoàn tác, lưu trữ và khôi phục theo quyền và phạm vi hiện hành. Hai đường dẫn `/admin/leads` và `/admin/leads/:id` MUST tiếp tục mở theo `crm.leads.view` và phạm vi hiện hành. Việc đổi menu MUST giữ nguyên từng Lead, lịch sử, số Lead và KPI chuyển đổi. Việc gộp, xóa hoặc chuyển đổi hàng loạt nằm ngoài đợt đổi menu.
  - Góp ý B5 dòng 31, bỏ Quản lý Lead khỏi menu. Kết luận **điều chỉnh**. Chuyển lối vào và giữ dữ liệu, vì gộp làm mất khả năng hoàn tác, còn Nihome cho hoàn tác chuyển đổi. [Procore, Merge Companies](https://v2.support.procore.com/product-manuals/directory-company/tutorials/merge-companies), [Odoo 19, Merge similar leads and opportunities](https://raw.githubusercontent.com/odoo/documentation/19.0/content/applications/sales/crm/pipeline/merge_similar.rst), [Odoo 19, Convert leads into opportunities](https://www.odoo.com/documentation/19.0/applications/sales/crm/acquire_leads/convert.html).
- **FR-059** (Implemented, #954): Mục Cơ hội MUST rời menu. Trang Khách hàng và chi tiết từng khách MUST có tab Cơ hội, giữ thao tác và phạm vi hiện hành, với tab chi tiết lọc theo khách đó. Các đường dẫn `/admin/opportunities`, `/admin/opportunities/:id` và tham số `?tab=assessment` MUST tiếp tục dùng được.
  - Trong chi tiết khách hàng, danh sách Cơ hội MUST chỉ có trong tab **Cơ hội**. Tab **Dự án / Báo giá / Hợp đồng** MUST hiện các hồ sơ theo quyền xem của từng loại.
  - Form lập báo giá MUST hỏi Khách hàng bắt buộc, tiếp đến Dự án tùy chọn để lọc, rồi Cơ hội bắt buộc. Bỏ trống bộ lọc Dự án cho phép xét Cơ hội của khách ở mọi dự án. Danh sách MUST chỉ gồm Cơ hội đã gắn Dự án, đủ điều kiện lập báo giá trên máy chủ, thuộc khách đã chọn và khớp dự án nếu đã chọn. Một kết quả MUST được điền sẵn kèm tên Cơ hội và dự án, người dùng được đổi. Từ hai kết quả, người dùng MUST tự chọn.
  - Nếu rỗng vì Cơ hội phù hợp chưa qua Cổng 1, form MUST nêu tên Cơ hội và dẫn tới phiếu Cổng 1. Nếu Cơ hội chưa gắn Dự án, form MUST dẫn tới Cơ hội để gắn. Nếu chưa có Cơ hội, form MUST cho tạo khi có `crm.opportunities.manage`, hoặc nêu quyền cần xin. Lý do và đường dẫn chỉ nêu hồ sơ người dùng được phép mở. Khi nhiều lý do cùng có, form MUST nêu theo thứ tự chờ Cổng 1, thiếu Dự án, chưa có Cơ hội, và liệt kê mọi hồ sơ được mở của lý do đầu tiên. Đường dẫn tới Cơ hội hoặc Cổng 1 MUST cần `crm.opportunities.view` và phạm vi của hồ sơ đó.
  - Máy chủ MUST kiểm tra lại khi lưu, gồm phạm vi, lưu trữ, giai đoạn, Cổng 1 và khách, dự án khớp với Cơ hội. Cơ hội Thắng chưa có báo giá thắng MUST vẫn lập được một báo giá theo điều kiện hiện hành. Mọi ô chọn người MUST để trống đến khi người dùng chọn. Tra cứu và ghi MUST cần `crm.quotes.manage`, với phạm vi ngoài hồ sơ của mình lấy từ `crm.quotes.view.all`. Khách hàng đã lưu trữ MUST không có trong ô chọn. API tạo nhận mã khách tùy chọn: khi có, máy chủ MUST từ chối nếu khách hoặc dự án không khớp Cơ hội; bên gọi cũ không gửi mã khách vẫn dùng được. Lối tạo từ Cơ hội (`?create=1&opportunityId=`) MUST điền khách và dự án từ Cơ hội đó khi Cơ hội còn đủ điều kiện.
  - Quy tắc của form lập theo Cơ hội áp dụng cho Suất đầu tư và BOQ. Thao tác tạo mặc định mở form Tệp theo FR-068. Báo giá tệp đã liên kết khách xuất hiện trong tab chi tiết của khách theo quyền xem, kể cả khi chưa gắn Cơ hội.
  - Góp ý B5 dòng 31 và B7 dòng 19, bỏ mục Cơ hội, nhập khách trước và cho để trống Dự án. Kết luận **điều chỉnh**. Dự án là bộ lọc tùy chọn. Liên kết Cơ hội giữ bắt buộc vì Cổng 1, mã dự án và BOQ đi theo Cơ hội. Quyết định chưa tìm thấy tài liệu tương ứng của Procore. [Odoo 19, Create and send quotations](https://www.odoo.com/documentation/19.0/applications/sales/crm/acquire_leads/send_quotes.html), [Odoo 19, Create quotations](https://raw.githubusercontent.com/odoo/documentation/19.0/content/applications/sales/sales_quotations/create_quotations.rst).
- **FR-060** (Implemented, #954): Menu Khách hàng MUST hiện khi có ít nhất một trong `crm.customers.view`, `crm.leads.view`, `crm.opportunities.view`. Menu Báo giá MUST hiện khi có `crm.quotes.view` hoặc `crm.material-rates.view`. Mỗi mục MUST mở tab đầu tiên được phép xem theo thứ tự Khách hàng, Lead, Cơ hội hoặc Báo giá, Đơn giá. Mỗi tab MUST chỉ hiện và gọi API khi có đúng quyền của tab đó. Máy chủ MUST giữ phạm vi riêng của từng hồ sơ. Thông báo, email và Chờ tôi duyệt MUST mở được hồ sơ theo quyền hiện hành, kể cả khi người nhận không thấy trang Khách hàng. Đợt phát hành MUST giữ nguyên các quyền đã cấp. Trong nhóm CRM, mục Dự án MUST đứng ngay sau Đấu thầu và mục Sổ hợp đồng đổi nhãn thành Hợp đồng.
  - Góp ý B5 dòng 31, bỏ ba mục, dời Dự án và đổi nhãn hợp đồng. Kết luận **điều chỉnh** phần lối vào theo từng quyền để người chỉ có một quyền vẫn làm được việc, **giữ** thứ tự và nhãn NICON yêu cầu. [Procore, What does each permission level mean?](https://support.procore.com/faq/what-does-each-permission-level-mean), [Odoo 19, Access rights](https://www.odoo.com/documentation/19.0/applications/general/users/access_rights.html).
- **FR-061** (Implemented, #954): Máy chủ MUST xếp mỗi khách vào đúng một nhóm theo điều kiện đầu tiên thỏa mãn trên toàn bộ hồ sơ của khách, kể cả hồ sơ người xem khách không có quyền đọc riêng. Nhóm giống nhau với mọi người được xem khách đó.
  1. Đã ký hợp đồng, nếu có hợp đồng đầu ra Đã ký, Đang thực hiện hoặc Tạm dừng.
  2. Hoàn thành dự án, nếu có dự án Hoàn thành.
  3. Đã ký hợp đồng, nếu có hợp đồng đầu ra Đã quyết toán hoặc Đã thanh lý.
  4. Có báo giá, nếu có báo giá Đã duyệt, Đã gửi khách, Đã chốt, Không thành công hoặc Hết hạn. Nhóm này đọc khách hàng trực tiếp từ báo giá, kể cả khi chưa gắn Cơ hội.
  5. Có cơ hội, nếu có ít nhất một Cơ hội, kể cả đã Thua.
  6. Chưa có cơ hội, nếu không thỏa điều kiện nào trên.
  - Hồ sơ đã lưu trữ, báo giá Nháp, Chờ duyệt hoặc Đã hủy, hợp đồng chưa ký hoặc Đã hủy MUST NOT được tính. Giao diện MUST chỉ hiện tên nhóm. Mã, giá trị, số lượng và đường dẫn của hồ sơ liên quan MUST cần quyền riêng. Danh sách, bộ lọc, số đếm và bản xuất MUST dùng cùng điều kiện và chỉ tính khách được xem. Tổng năm nhóm MUST bằng tổng khách sau các bộ lọc khác. Bộ lọc nhanh MUST dùng năm nhóm. Trạng thái quan hệ và tham số lọc trạng thái cũ của API MUST được giữ. Khách Tạm ngưng có nhãn riêng cạnh nhóm.
  - Góp ý B6 dòng 32, chia năm nhóm. Kết luận **điều chỉnh**. Hợp đồng đang chạy được ưu tiên hơn dự án cũ đã xong. Tính từ toàn bộ hồ sơ để người chỉ có quyền xem khách vẫn nhận đúng nhóm. [Procore, default project stages](https://v2.support.procore.com/faq-what-are-the-default-project-stages-in-procore), [Odoo 19, CRM `res_partner.py`](https://raw.githubusercontent.com/odoo/odoo/19.0/addons/crm/models/res_partner.py), [Odoo 19, Sales `res_partner.py`](https://raw.githubusercontent.com/odoo/odoo/19.0/addons/sale/models/res_partner.py).
- **FR-062** (Implemented, #954): Danh sách, thẻ điện thoại và chi tiết Khảo sát MUST hiện tên dự án và tên khách hàng từ Dự án mà phiếu thuộc về (FR-014). Bản xuất hiện có MUST có hai trường này. Mọi người được xem phiếu MUST thấy hai tên. API Khảo sát MUST chỉ trả thêm mã định danh và tên khách hàng, giới hạn dữ liệu khách ở hai trường đó. Tên khách có đường dẫn chỉ khi người xem mở được đúng hồ sơ khách đó.
  - Góp ý B8 dòng 33, thêm tên khách hàng và dự án. Kết luận **giữ**. Người đi hiện trường được xem phiếu cần hai tên để nhận ra công việc. [Procore, Project Inspections permissions](https://support.procore.com/products/online/user-guide/project-level/inspections/permissions), [Odoo 19, tên hiển thị của bản ghi liên kết](https://raw.githubusercontent.com/odoo/odoo/19.0/addons/web/models/models.py).
- **FR-063** (Implemented, #954): Danh sách và chi tiết hợp đồng MUST hiện trạng thái chi tiết cạnh giai đoạn do máy chủ tính theo bảng dưới. Đã hủy đứng ngoài bốn giai đoạn và có bộ lọc riêng. Máy chủ MUST lọc và đếm theo giai đoạn trong phạm vi xem hợp đồng hiện hành. Bộ lọc trạng thái cũ MUST vẫn dùng được. Giai đoạn chỉ đọc. Giữ vòng đời, điều kiện chuyển trạng thái, luồng thu và luồng đóng dự án.

  | Giai đoạn | Trạng thái chi tiết |
  |---|---|
  | Đang thương thảo | Nháp, Đang xem xét, Đã duyệt |
  | Đang thực hiện | Đã ký, Đang thực hiện, Tạm dừng |
  | Hoàn thành và bảo hành (đầu ra), Hoàn thành (đầu vào) | Đã quyết toán |
  | Thanh lý | Đã thanh lý |

  - Ngày hết bảo hành của dự án (`001-projects` FR-056) MUST chỉ hiện trên hợp đồng đầu ra có thi công, Đã quyết toán hoặc Đã thanh lý, được lập trước khi Cổng 6 được duyệt. Hợp đồng đầu ra có thi công đã quyết toán mà chưa đạt điều kiện đó MUST hiện “Chưa bắt đầu bảo hành”. Hợp đồng đầu ra không thi công đã quyết toán MUST hiện “Không áp dụng”. Mọi trường hợp khác MUST NOT hiện chữ về bảo hành. Lý do: Cổng 6 chỉ nghiệm thu các hợp đồng thi công đã có lúc duyệt (`001-projects` FR-053), nên hợp đồng lập sau không mang hạn của cổng đó. Tham khảo: [Procore, General Project Information](https://v2.support.procore.com/en-au/product-manuals/admin-project/tutorials/update-general-project-information), [Procore, Defects Liability Period](https://www.procore.com/en-au/library/defect-liability-period).
  - Góp ý B11 dòng 34, hiện bốn giai đoạn. Kết luận **điều chỉnh**. Bốn giai đoạn tóm tắt trạng thái hiện có. Bảo hành đầu ra tính từ Cổng 6 của Dự án theo `001-projects`. [Procore, Edit Prime Contracts](https://v2.support.procore.com/product-manuals/prime-contracts-project/tutorials/edit-prime-contracts), [Procore, default project stages](https://v2.support.procore.com/faq-what-are-the-default-project-stages-in-procore).
- **FR-064** (Implemented, #954): Tab Tài liệu MUST cho người có `crm.contracts.manage` trong phạm vi hiện hành tải nhiều tệp một lần ở mọi trạng thái. Loại mặc định là tài liệu hỗ trợ. Khi người dùng chọn **Đánh dấu Đã ký** mà hợp đồng chưa có bản scan đã ký, tab Tài liệu mở với loại **Bản scan hợp đồng đã ký** được chọn sẵn. Người dùng MUST chọn đúng loại khi tải bản scan đã ký, HD-04 hoặc HD-05. Máy chủ MUST kiểm định dạng PDF, DOC, DOCX, XLS, XLSX, PNG, JPG (gồm `.jpg` và `.jpeg`) và giới hạn dung lượng do ADMIN cấu hình. Tệp được nhận theo định dạng và dung lượng, nội dung không cần theo mẫu chung.
  - Tab MUST liệt kê phụ lục đã lập kèm trạng thái và đường dẫn tới bản gốc theo quyền hiện hành. Phụ lục giữ vòng đời riêng và không sinh bản sao dưới dạng tệp đính kèm. Khi chuyển sang Đã ký, Đã quyết toán hoặc Đã thanh lý, máy chủ MUST kiểm đúng loại bằng chứng theo FR-017 và FR-018. Tài liệu hỗ trợ không đáp ứng điều kiện đó. Máy chủ MUST chặn xóa biên bản cuối cùng đang bắt buộc của hợp đồng đã đóng.
  - Góp ý B11 dòng 34, tải mọi hồ sơ hợp đồng tại đây, không theo mẫu chung. Kết luận **giữ**. Phân loại giúp máy chủ nhận đúng bằng chứng và đường dẫn giữ một bản phụ lục theo `007-finance` FR-040. [Procore, Edit Prime Contracts](https://v2.support.procore.com/product-manuals/prime-contracts-project/tutorials/edit-prime-contracts).
- **FR-065** (Implemented, #954): Mục Mẫu báo giá MUST rời menu. Tab Đơn giá trong trang Báo giá MUST mở danh mục đơn giá và thư viện mẫu BOQ theo quyền `crm.material-rates.*` hiện hành. Các đường dẫn `/admin/material-rates/*` MUST vẫn dùng được. Hộp tải BOQ của Dự án và gói giá đầu vào MUST giữ nút tải mẫu đang chọn. Khi chọn Mẫu BOQ khác, nút MUST tắt và lời giải thích MUST hiện ngay dưới ô chọn.
  - Góp ý B5 dòng 31, bỏ Mẫu báo giá khỏi menu. Kết luận **giữ**. Tải mẫu tại bước nhập giúp dùng đúng mẫu đã chọn. [Procore, Import a Budget](https://support.procore.com/products/online/user-guide/project-level/budget/tutorials/import-a-budget).
- **FR-066** (Implemented, #954): Giới hạn mỗi tệp hồ sơ năng lực MUST lấy từ cài đặt ADMIN, từ 1 đến 100 MB, có hiệu lực ngay sau khi lưu. Màn hình cài đặt MUST hiện trần 100 MB và từ chối giá trị ngoài khoảng kèm khoảng hợp lệ. Khi tệp vượt giới hạn đang áp dụng, thông báo MUST nêu giới hạn và cách xử lý, giảm dung lượng hoặc nhờ ADMIN tăng giới hạn. Khi ADMIN đặt từ 31 MB, tệp 30,3 MB MUST tải lên, thay và tải về được trên môi trường triển khai.
- **FR-067** (Implemented, #954, góp ý NICON ngày 30/12/2026, dòng 7 và 8 trong bảng Excel). Hộp tạo và sửa Dự án đặt Khách hàng bắt buộc ở đầu, sau đó là Tên dự án. Danh sách, chi tiết và tệp Excel của Dự án và Khảo sát hiện tên khách hàng trước dự án. Hộp tạo và sửa Khảo sát đặt Khách hàng trước Dự án và bắt buộc chọn cả hai. Ô Dự án chỉ liệt kê dự án của khách hàng đã chọn. Khi đổi sang khách hàng khác, hộp thoại bỏ dự án và cơ hội đã chọn. Khi sửa phiếu hoặc mở hộp tạo với dự án hoặc cơ hội chọn sẵn, hộp thoại điền khách hàng tương ứng. Phiếu mới để trống người phụ trách và người đi cùng. Máy chủ lấy khách hàng từ dự án khi lưu phiếu.
  - Góp ý B12 dòng 35, bỏ giới hạn vì tệp 30,3 MB bị chặn ở 20 MB. Kết luận **điều chỉnh**. Giữ trần kỹ thuật 100 MB và để ADMIN đặt giới hạn trong khoảng đó, đủ cho tệp NICON đã báo. [Procore, How can I upload large files](https://v2.support.procore.com/faq-how-can-i-upload-large-files-to-the-procore-web-app).

- **FR-068** (Implemented, #955). Nút chính MUST là **Tải báo giá lên**. Hộp thoại mở phương thức Tệp mặc định và có lựa chọn **Lập từ suất đầu tư hoặc BOQ** theo FR-059. Máy chủ MUST lưu Nháp tệp khi có một tệp chính và khách hàng đang dùng mà người lập được xem. Không yêu cầu mẫu chung. Áp dụng quy tắc tệp ở FR-069. Người lập chọn dự án của khách trong phạm vi, nhập tên để hiển thị, hoặc để trống. Cơ hội là tùy chọn. Khi chọn, máy chủ MUST kiểm cùng khách, Cổng 1 và dự án khớp nếu cả hai cùng liên kết bản ghi Dự án. Khi để trống, báo giá tệp bỏ qua Cổng 1. Form cảnh báo khi khách có Cơ hội mở chưa chọn, và người duyệt thấy “Chưa gắn cơ hội”. Quyết định 2 chấp nhận duyệt giá trước khi mở Cơ hội.
  - Tạo, sửa, quản lý tệp và gửi duyệt cần `crm.quotes.manage` trong phạm vi. Xem và tải tệp cần `crm.quotes.view` trong phạm vi hiện hành, gồm quyền xem của người duyệt. Duyệt cần `crm.quotes.approve`, quyền xem và đến lượt theo FR-028 đến FR-033.
  - Mọi báo giá MUST lưu khách hàng trực tiếp. Dữ liệu cũ lấy khách từ Cơ hội. Nhóm khách, lưu trữ, Chờ tôi duyệt, nhắc hạn và KPI MUST dùng khách hàng trực tiếp. Khi đổi khách của Cơ hội, máy chủ MUST đồng bộ khách trên báo giá liên kết trong cùng giao dịch, kể cả bản lưu trữ. Khi Cơ hội có dự án, báo giá liên kết theo dự án đó. Máy chủ chuyển tệp từ dự án cũ của từng báo giá. Khi Cơ hội chưa có dự án, giữ dự án riêng của báo giá. Nếu đổi khách khiến dự án giữ lại thuộc khách khác, từ chối cả lần sửa với mã `OPPORTUNITY_QUOTE_PROJECT_CUSTOMER_MISMATCH`.
  - Gửi duyệt, mở phiên bản Nháp, gia hạn và khôi phục báo giá tệp MUST kiểm khách trực tiếp chưa lưu trữ ngay cả khi Cơ hội trống. Các điều kiện phụ thuộc Cơ hội chỉ áp dụng khi có liên kết. Lưu trữ và khôi phục dùng quyền, phạm vi và điều kiện ở FR-049 đến FR-051.
- **FR-069** (Implemented, #955). Tệp chính của báo giá tệp là bản dùng để duyệt giá và phạm vi của phiên bản. Tệp đính kèm là tài liệu bổ sung. Nội dung đổi giá hoặc phạm vi phải đưa vào tệp chính mới. Để gửi duyệt báo giá tệp, máy chủ MUST kiểm có đúng một tệp chính, có loại báo giá, **Giá báo giá trước thuế** lớn hơn 0, có chi phí dự kiến từ 0 trở lên và có hạn hiệu lực chưa qua. Giá nhập là số sau chiết khấu trên tệp và trước VAT, lưu vào `Subtotal`. VAT tùy chọn, mặc định 0% cho Tệp. Tổng sau VAT (`GrandTotal`) dùng trong email duyệt nội bộ và điền sẵn giá trị hợp đồng. Giữ ngưỡng biên theo FR-006. Nháp tệp cho sửa hoặc để trống loại, giá trước thuế, chi phí dự kiến, hạn và tên dự án nhập tay khi chưa gắn Dự án. VAT có thể sửa hoặc đặt về 0%. Nguồn giá Cung ứng có thể chọn hoặc gỡ theo FR-007. API sửa giữ khách, Cơ hội và Dự án. Gắn Dự án dùng thao tác ở FR-070. Khi đang Đã duyệt, Đã gửi khách hoặc Hết hạn, một thay đổi nội dung thương mại qua API sửa mở phiên bản Nháp theo FR-007. Khi chờ duyệt, đã chốt, không thành công, đã hủy hoặc lưu trữ, API khóa sửa. Gia hạn dùng thao tác riêng. Sau khi trả lại, sửa giá hoặc loại báo giá, kể cả sửa số nhập sai, vẫn cần tải tệp chính mới vì máy chủ không phân biệt được hai trường hợp.
  - Máy chủ MUST chỉ nhận PDF, DOC, DOCX, XLS, XLSX, PNG, JPG hoặc JPEG, tệp có dữ liệu và trong giới hạn Báo giá do ADMIN cài đặt. Kiểm giới hạn lưu trữ, tên và nhãn theo `QuoteDocumentService`. Kiểm định dạng và dung lượng áp dụng theo `BusinessFileRules` và `QuotesController`.
  - Nháp cho thêm, thay và xóa riêng tệp chính chưa từng gửi. Ở Đã duyệt, Đã gửi khách hoặc Hết hạn, thêm hoặc thay tệp chính mở phiên bản Nháp mới. Muốn thay tệp chính đã gửi, tải bản mới và giữ bản cũ. Chốt xóa riêng vẫn áp dụng. Ở Đã chốt, Không thành công, Đã huỷ hoặc đã lưu trữ, API MUST từ chối thêm, thay và xóa tệp chính. Chờ duyệt khóa mọi tệp theo FR-035.
  - Sau khi duyệt, người có quyền sửa trong phạm vi được thêm tệp đính kèm và giữ trạng thái, phiên bản. Tệp đính kèm hiện nhãn **Thêm sau khi duyệt** khi lượt gửi gần nhất đã được duyệt ở bước cuối và tệp được tạo sau quyết định đó. Hiện người tải và thời điểm. Tệp có thời điểm tạo bằng hoặc trước lần Gửi duyệt gần nhất MUST NOT bị xóa riêng hoặc ghi đè. Tệp tạo sau lần gửi gần nhất, hoặc khi chưa từng gửi, được xóa nếu trạng thái và quyền cho phép. Thay tệp đã gửi nghĩa là tải bản mới và giữ bản cũ. Áp dụng quy tắc tệp đính kèm cho cả ba phương thức.
  - Bản chụp mỗi lần gửi MUST ghi phiên bản, tệp chính nếu có, mọi tệp đính kèm, giá, chi phí, người gửi, người được chọn và thời điểm. Lịch sử quyết định ghi người thực tế duyệt và thời điểm theo lần gửi. Tệp đã gửi vẫn tải được theo quyền. Gửi, xem trước, chọn người, chuyển bước, rút và trả lại theo FR-027 đến FR-033 và FR-035.
- **FR-070** (Implemented, #955). Bỏ tab **Khách đã duyệt**, **Đã gửi khách** và thao tác cùng API ghi khách duyệt. Hồ sơ cũ vẫn hiện ở **Tất cả** và xem được lịch sử. Nhãn Khách đã duyệt đổi sang **Đã chốt**. Báo giá sang Đã chốt khi hợp đồng nguồn được ký hoặc khi được gắn vào hợp đồng đã ký, theo FR-026. Mở lại theo FR-045. Trang Dự án và báo cáo dự án không liệt kê báo giá cho người chỉ rà soát tài chính (có `work.packages.review-finance`, không có `crm.quotes.manage` và `crm.quotes.view.all`); họ chỉ đọc báo giá đang rà soát.
  - Người có `crm.quotes.manage` trong phạm vi MUST ghi được **Không thành công** từ Đã duyệt, Đã gửi khách hoặc Hết hạn, kèm lý do sau khi bỏ khoảng trắng. Máy chủ MUST từ chối nếu còn hợp đồng chưa hủy dùng báo giá và hướng dẫn gỡ liên kết hoặc hủy hợp đồng. Bản ghi Từ chối cũ chỉ đổi nhãn. Giữ lý do, ngày và cách tính thua. KPI tính kết quả thua trong tháng ghi nhận và bỏ qua báo giá Hết hạn chưa có kết quả.
  - Người có `crm.quotes.link-project` và `crm.quotes.manage` trong phạm vi người phụ trách hoặc `crm.quotes.view.all` được **Gắn dự án** cho báo giá tệp Nháp hoặc Đã duyệt khi chưa liên kết bản ghi Dự án. Ở Đã duyệt, báo giá phải còn hiệu lực. Máy chủ MUST kiểm quyền xem và phạm vi dự án, cùng khách, từ chối Dự án Hoàn thành hoặc Đã hủy, và từ chối nếu Cơ hội đã gắn dự án khác. Thao tác ghi lịch sử, đồng bộ tệp, giữ phiên bản và duyệt đã có. Tên nhập tay chỉ để hiển thị cho đến khi gắn.
  - Báo giá tệp đủ điều kiện làm nguồn hợp đồng bán ra khi đã duyệt, còn hạn theo FR-006, chưa lưu trữ, cùng khách và bản ghi Dự án với hợp đồng, người thao tác được xem báo giá trong phạm vi và có quyền ghi hợp đồng, và chưa dùng cho hợp đồng chưa hủy khác. Điều kiện được xem báo giá áp cho mọi báo giá, kể cả báo giá lập từ BOQ: máy chủ MUST từ chối với mã `CONTRACT_QUOTE_OUT_OF_SCOPE`. Khi hợp đồng đã gắn Cơ hội, báo giá nguồn phải thuộc đúng Cơ hội đó. Báo giá tệp không gắn Cơ hội dùng được cho hợp đồng cũng chưa gắn Cơ hội. Kiểm khi tra cứu, tạo hoặc đổi nguồn.
  - Tại chi tiết báo giá tệp Đã duyệt đã gắn dự án, người có quyền `work.packages.manage` trong phạm vi dùng **Yêu cầu rà soát Tài chính** để mở form nhóm công việc phòng ban với mục đích Rà soát thương mại, dự án và báo giá nguồn. Cơ hội chỉ truyền khi có. Khi báo giá chưa gắn Cơ hội, người phụ trách báo giá dùng đường tạo và quản lý của người phụ trách Cơ hội. Người có `work.packages.manage` trong phạm vi báo giá và dự án được tạo và quản lý, kể cả người phụ trách báo giá. Nếu đã có hồ sơ rà soát phù hợp, mở hồ sơ đó theo quyền. Có thể gắn nguồn hợp đồng trước khi Tài chính duyệt. Khi ký, máy chủ MUST kiểm lại trạng thái và hiệu lực của báo giá tệp, bản scan hợp đồng đã ký và rà soát Tài chính Đã duyệt đúng phiên bản, cùng báo giá và dự án, thuộc nhóm chưa hủy. Người có `work.packages.review-finance` và `crm.quotes.view` đọc được báo giá và tệp của nó khi còn một nhóm Rà soát thương mại chưa hủy trỏ tới báo giá đó. Quyền này chỉ để đọc. Vai trò Kế toán và trưởng phòng Tài chính được cấp `crm.quotes.view` mặc định.
  - Báo giá tệp chỉ gửi duyệt nội bộ. API gửi khách và xem trước email khách MUST từ chối phương thức Tệp. Kinh doanh có thể tải báo giá đã duyệt theo quyền để xử lý bên ngoài. Suất đầu tư và BOQ giữ gửi khách theo quyền `crm.quotes.send` và rà soát Tài chính.
- **FR-071** (Implemented, #955): Form tạo gói MUST chỉ hiện theo thứ tự **Tên khách hàng**, **Dự án**, **Tên gói thầu**, **Ngày nhận HSMT**, **Ngày mở thầu**, **Hạn nộp**, **Ghi chú**. Ô khách và gợi ý bên trong dùng tên khách hàng. Ô dự án bỏ chữ “dùng chung”, cho chọn dự án của khách. Tạo gói chỉ bắt buộc khách hàng và tên gói. Ngày nhận HSMT và hạn nộp đều tùy chọn khi tạo. Hạn nộp có lời nhắc cần trước Cổng 2. Form tạo bỏ ô chọn người phụ trách từng phòng. Tạo gói MUST NOT tự tạo nhóm công việc phòng ban. Xem FR-011, FR-012 và FR-073.
- **FR-072** (Implemented, #955): Bỏ khỏi form tạo mã hoặc tham chiếu HSMT, nguồn nhận HSMT, URL cổng, số ngày nhắc, người phụ trách, người tiếp nhận HSMT và nguồn thông tin. Nguồn nhận và nguồn thông tin mới ghi trong Ghi chú. Người tiếp nhận có thể trống, không tự gán người tạo. Người tạo, giờ tạo và tệp HSMT là bằng chứng. Giá trị cũ của người tiếp nhận, nguồn nhận, nguồn thông tin, mã tham chiếu và URL được giữ và hiện chỉ đọc khi có. Khi sửa gói, máy chủ giữ giá trị của trường vắng mặt, gồm Nguồn thông tin và Người phụ trách. Tab Thông tin cho chọn người phụ trách hoặc gửi null để gỡ. Null xóa giá trị tùy chọn còn sửa được. Hạn nộp đã nhập và các trường bắt buộc phải giữ giá trị hợp lệ. Trường lịch sử chỉ đọc. Để trống thì cảnh báo gói chưa tính KPI cho ai và gửi nhắc hạn cho người tạo. Hệ thống mặc định nhắc trước 3 ngày, số ngày sửa ở tab Thông tin. Chưa có hạn nộp thì chưa nhắc.
- **FR-073** (Implemented, #955). Tab **Kế hoạch đấu thầu** dùng checklist hiện có và MUST có STT, công việc, trạng thái, người làm, hạn, ghi chú và tệp tải lên hoặc tải về. ADMIN quản lý các phần ban đầu gồm tiếp nhận và làm rõ, hồ sơ kỹ thuật, hồ sơ tài chính, tổng hợp, kiểm tra và nộp. Chuyển dòng cũ về tài chính nếu loại hồ sơ là bảo lãnh hoặc BOQ, các dòng còn lại về kỹ thuật. Dòng mới phải chọn một phần đang bật. Dòng mới mặc định tùy chọn và có thể đánh dấu Hoàn thành khi chưa có tệp.
  - Người được giao MUST có quyền xem gói và `work.packages.progress` để cập nhật tới Hoàn thành và tải tệp cho dòng của mình. Thêm, xóa, giao và xác nhận cần `crm.tenders.manage` trong phạm vi. Dòng bắt buộc MUST có tệp hợp lệ và xác nhận trước Cổng 2 và nộp theo FR-012. Người xác nhận MUST khác người đánh dấu hoàn thành và khác người tải tệp hiện tại. Khi thay tệp của dòng đã xác nhận, kể cả lấy từ thư viện, máy chủ MUST xóa xác nhận, đưa dòng về Hoàn thành, giữ ngày hoàn thành và tệp cũ trong lịch sử.
  - Khi gói đang chuẩn bị và đã có dự án, người có `crm.tenders.manage` và `work.packages.manage` trong phạm vi dùng **Giao việc cho phòng ban** trên tab Kế hoạch đấu thầu. Giữ các nhóm đã giao trước đây. Nhóm Hoàn thành đáp ứng điều kiện nộp. Nhóm Đã hủy rời điều kiện kiểm. Nhóm Đang lên kế hoạch hoặc Đang thực hiện vẫn chặn. Danh sách người làm chỉ gồm người có quyền xem gói và `work.packages.progress`; ADMIN cấp quyền này nếu phòng khác cần nhận dòng kế hoạch. Màn hình ghi điều đó cạnh kế hoạch.
  - Mốc Kế hoạch sẵn sàng đạt khi mọi dòng bắt buộc có người làm và hạn, và mọi nhóm công việc phòng ban đã giao còn hiệu lực đều Hoàn thành. Mốc chỉ để theo dõi.
- **FR-074** (Implemented, #955). Từ khi gửi bước đầu Cổng 2 đến khi duyệt bước cuối hoặc trả lại, kể cả giữa hai bước, máy chủ MUST chặn thêm, sửa, xóa dòng bắt buộc và đổi cờ bắt buộc theo cả hai chiều. Áp dụng cả đổi trạng thái, tải tệp và lấy tệp từ thư viện. Sau duyệt và trước nộp, màn hình MUST cảnh báo trước khi lưu mọi thay đổi thuộc diện trên. Khi lưu thành công, máy chủ MUST đưa Cổng 2 về bước đầu, xóa người và thời điểm kiểm tra lẫn phê duyệt, kết thúc lượt duyệt cũ và ghi lịch sử trong cùng giao dịch. Việc nộp MUST kiểm lại Cổng 2 và các điều kiện FR-012, cảnh báo theo dòng tùy chọn còn dở. Bản chụp nộp MUST giữ phần, người làm, hạn và ghi chú cùng tên việc, trạng thái, tệp và phiên bản bằng chứng trên từng dòng, kể cả dòng tùy chọn. Bản chụp nộp cũ giữ nguyên.

### Đối chiếu quyết định #955

Các quyết định dưới đây chốt ngày 31/12/2026. B9 và B10 là góp ý NICON ngày 30/12/2026, cùng ảnh D9 và D10 của issue #955. [B9 Báo giá](../../docs/Nicon/MoMs/2026-12-30/Phan_hoi_web_Nicon_30-12-2026.md#báo-giá-b9), [B10 Đấu thầu](../../docs/Nicon/MoMs/2026-12-30/Phan_hoi_web_Nicon_30-12-2026.md#đấu-thầu-b10). Lời ghi trên ảnh được đối chiếu với nội dung ô Excel trong góp ý.

| Quyết định và FR | NICON đề nghị | Kết luận và căn cứ đọc |
|---|---|---|
| 1 · FR-068 | B9 dòng 40, D9 đổi nút thành “Update báo giá” và tải tệp không theo mẫu. | **Điều chỉnh.** Dùng “Tải báo giá lên” để phân biệt với sửa báo giá. Giữ hai cách lập giá cho người cần dùng BOQ hoặc Suất đầu tư. Odoo cho dùng mẫu tùy chọn. BuildingConnected cho ghi nội bộ báo giá đã làm ngoài hệ thống. [Odoo tạo báo giá][955-1], [BuildingConnected ghi và gửi giá][955-2]. |
| 2 · FR-059, FR-068, FR-054, FR-055, FR-057, FR-061 | B9 dòng 41, D9 chọn khách có sẵn, dự án có thể chọn, gõ hoặc bỏ qua. | **Theo.** Cho lập báo giá tệp trước khi có dự án. Lưu trực tiếp khách để vẫn tra được hồ sơ. Chấp nhận bỏ qua Cổng 1 khi chưa gắn Cơ hội để Kinh doanh kịp báo giá. Form cảnh báo nếu khách có Cơ hội mở và người duyệt thấy liên kết đang trống. Odoo lấy khách làm trường bắt buộc. Procore tách hồ sơ ở Bid Board khỏi danh mục dự án. [Odoo tạo báo giá][955-1], [Procore Bid Board][955-3]. |
| 3 · FR-006, FR-035, FR-069 | B9 dòng 40, D9 tự tải tệp báo giá. | **Điều chỉnh.** Gửi duyệt cần số tiền và chi phí để kiểm biên, cần bằng chứng cố định để người duyệt biết đã xem bản nào. Procore hạn chế sửa một số trường sau duyệt. BuildingConnected dùng giá chào kèm tệp khi ghi báo giá. [Procore sửa hợp đồng][955-4], [BuildingConnected gửi báo giá ngoài hệ thống][955-5]. |
| 4 · FR-007, FR-009 | B9 dòng 42, D9 có dự án không cần Cung ứng cung cấp giá. | **Theo.** Gỡ chặn giá Cung ứng ở cả form và máy chủ cho Tệp và Suất đầu tư. BOQ vẫn lấy từ BOQ dự án đã duyệt. Odoo cho lập báo giá mà không yêu cầu hỏi giá nhà cung cấp trong form. [Odoo tạo báo giá][955-1]. |
| 5 · FR-027 đến FR-033, FR-069 | B9 dòng 43, D9 người tạo → Trưởng phòng Kinh doanh → Giám đốc, bấm Gửi khỏi chọn người. | **Theo** chuỗi hai bước và tự chuyển lượt. **Từ chối** tự chọn thay người gửi theo Nguyên tắc X. Giữ luồng cấu hình đang dùng, người gửi chọn tất cả các bước một lần. Procore phân người xử lý theo bước và yêu cầu phân công khi thiếu. [Procore luồng duyệt][955-6], [Procore phân công][955-7]. |
| 6 · FR-006, FR-010, FR-026, FR-045, FR-050, FR-070 | B9 dòng 39, D9 bỏ mục khách duyệt, chỉ duyệt nội bộ. | **Theo** bỏ ghi nhận khách duyệt và hai tab. **Điều chỉnh** để hợp đồng đã ký là bằng chứng chốt, giữ ghi không thành công để KPI có cả kết quả thua, giữ gửi khách cho hai cách tính giá. Báo giá tệp còn hạn và đủ điều kiện được gắn hợp đồng, Tài chính rà soát trước ký theo FR-070. BuildingConnected tách nội bộ khỏi gửi khách. Odoo ghi thắng hoặc thua và lý do ở Cơ hội. [BuildingConnected ghi và gửi giá][955-2], [Odoo gửi báo giá][955-8]. |
| 7 · FR-011, FR-012, FR-071 | B10 dòng 47–49, D10 đổi nhãn và thứ tự ba ô đầu, bỏ bắt buộc dự án và ngày nhận. Ảnh còn dấu sao ở hạn nộp, ô Excel ghi chỉ cần hai trường. | **Theo** ô Excel ở bước tạo và chuẩn bị. **Điều chỉnh** tại Cổng 2 vì rà soát Tài chính và bảo lãnh cần dự án, nộp cần hạn. Giữ ngày mở thầu và ghi chú. Procore cho để hạn chưa xác định. BuildingConnected cho nhập gói từ email chỉ với tên dự án. [Procore tạo gói][955-9], [BuildingConnected chuyển tiếp gói][955-10]. |
| 8 · FR-072 | B10 dòng 50, khung ngoài D10 bỏ người phụ trách khỏi form tạo. | **Theo** ở form tạo, **điều chỉnh** tại Thông tin để giao sau và giữ nơi nhận nhắc hạn. BuildingConnected cho giao và bỏ giao sau khi có gói. [BuildingConnected giao người][955-11]. |
| 9 · FR-012, FR-072 | B10 dòng 50, khung ngoài D10 bỏ người tiếp nhận. | **Theo.** Bỏ khỏi form và điều kiện nộp, giữ giá trị cũ để tra. Hai form tham khảo không yêu cầu người tiếp nhận HSMT. [Procore Bid Board][955-3], [Procore tạo gói][955-9]. |
| 10 · FR-012, FR-072 | B10 dòng 49–50, D10 bỏ nguồn nhận và nguồn thông tin. | **Theo.** Dùng Ghi chú cho bối cảnh mới, giữ hai trường lịch sử chỉ đọc. Procore cho ghi bối cảnh ở phần ghi chú. [Procore Bid Board][955-3]. |
| 11 · FR-072 | B10 dòng 49–50, D10 bỏ tham chiếu, nguồn nhận, URL và nhắc trước hạn khỏi form tạo. | **Theo** ở form tạo. Giữ lịch nhắc cũ và chỉnh ở Thông tin như thiết lập của gói. Procore đặt thời điểm nhắc theo gói. [Procore tạo gói][955-9]. |
| 12 · FR-012, FR-073, FR-074 | B10 dòng 51 và mẫu NICON hàng 6–31, nhập kế hoạch, giao người, cập nhật và tải hồ sơ. | **Theo.** Dùng checklist ngay trên gói, tách kỹ thuật và tài chính thành hai phần. Dòng tổng hợp và nộp trong mẫu chỉ xong khi tới bước tương ứng nên việc tùy chọn còn dở chỉ cảnh báo. Procore có người làm, hạn, tệp và quyền xác nhận tách riêng. [Mẫu NICON](../../docs/Nicon/MoMs/2026-12-30/Mau_ke_hoach_dau_thau.xlsx), [Procore thêm việc][955-12], [Procore quyền công việc][955-13], [Procore Bid Board][955-3]. |
| D1 · FR-012, FR-073 | B10 dòng 47 yêu cầu hai trường để chuyển bước chuẩn bị. | **Điều chỉnh.** Cổng 2 và nộp vẫn chặn khi không có dòng bắt buộc. Mẫu đã có dòng bắt buộc. Mức tối thiểu giữ bước xác nhận độc lập và tệp trong bản chụp. Hai nguồn tham khảo chỉ mô tả tải tệp khi mời hoặc chào thầu. [Procore tạo gói][955-D1], [BuildingConnected gửi giá ngoài hệ thống][955-5]. |
| D2 · FR-071, FR-073 | B10 dòng 51 giao người và tải hồ sơ trên kế hoạch của gói. QT-02 yêu cầu phân công. | **Theo.** Giữ các dòng kế hoạch và giao nhóm bằng tay khi có dự án. Bỏ tự tạo nhóm để tránh hai danh sách cho cùng việc và tránh chặn nộp vì nhóm chưa được người dùng giao. [Procore Bid Board][955-3]. |
| D3 · FR-035, FR-069 | B9 dòng 40 cho tự tải tệp. Góp ý chưa nêu tệp đính kèm sau duyệt. | **Điều chỉnh.** Cho thêm tệp đính kèm sau duyệt và ghi nhãn để người đọc biết tệp chưa vào lần duyệt. Giữ tệp đã gửi làm bằng chứng. Dùng tệp chính mới khi đổi giá hoặc phạm vi. [Procore Bid Board][955-3], [Procore khóa phát sinh đã duyệt][955-D4]. |
| D4 · FR-026, FR-045 | NICON chưa nêu cách xử lý báo giá khi hủy hợp đồng. | **Đổi hành vi đã giao.** Khi mất hợp đồng đã ký cuối cùng, mở lại báo giá để kết quả báo giá và Cơ hội cùng dựa vào bằng chứng ký. Giữ phiên bản và rà soát để lập lại hợp đồng khi còn hạn. Giữ kỳ KPI đã khóa. [Procore trạng thái hợp đồng][955-4], [BuildingConnected đổi kết quả][955-D6], [BuildingConnected tỷ lệ trúng][955-D7], [Odoo mã đơn bán][955-D8]. |
| D5 · FR-070 | B9 dòng 39 bỏ khách duyệt. Góp ý chưa nêu báo giá Hết hạn. | **Điều chỉnh.** Cho ghi thua cả khi đã hết hạn để kỳ ghi nhận có đủ kết quả. Chặn khi hợp đồng chưa hủy còn dùng báo giá. Giữ kết quả thua cũ khi đổi nhãn. [Procore xem Bid Board][955-D9], [Odoo mã tính hạn][955-D8], [Odoo ghi Cơ hội thua][955-D10]. |
| D6 · FR-054 | NICON chưa nêu trường hợp lưu trữ khách còn báo giá không gắn Cơ hội. | **Theo cách của Procore.** Báo giá Đã duyệt còn hạn vẫn có thể dùng. Chặn lưu trữ để khách còn hoạt động cho các bước tiếp theo. Hết hạn thì điều kiện mới thôi chặn. [Procore ngừng dùng công ty][955-D11], [Odoo mã danh bạ][955-D12]. |
| D7 · FR-073 | Mẫu NICON có trạng thái và người phụ trách. Mẫu chưa nêu xác nhận lại. | **Giữ việc xóa xác nhận khi thay tệp và bổ sung kiểm người tải.** Mỗi bản tệp cần xác nhận riêng. Giữ ngày hoàn thành để tính đúng hạn và giữ tệp cũ làm bằng chứng. [Procore bản sửa đổi trình duyệt][955-D13], [Procore thêm việc][955-12]. |

[955-1]: https://raw.githubusercontent.com/odoo/documentation/19.0/content/applications/sales/sales/sales_quotations/create_quotations.rst
[955-2]: https://support.buildingconnected.com/hc/en-us/articles/42026245615379-Logging-vs-Sending-Proposals
[955-3]: https://support.procore.com/products/online/user-guide/company-level/bid-board/tutorials/create-a-project-in-the-bid-board
[955-4]: https://support.procore.com/products/online/user-guide/project-level/prime-contracts/tutorials/edit-a-prime-contract
[955-5]: https://support.buildingconnected.com/hc/en-us/articles/360021134273-How-to-send-proposals-to-clients-outside-of-BuildingConnected-Bid-Board-Pro
[955-6]: https://support.procore.com/products/online/user-guide/company-level/workflows/tutorials/create-and-configure-project-level-linear-workflows
[955-7]: https://support.procore.com/products/online/user-guide/company-level/workflows/tutorials/workflow-assignments-troubleshooting-guide
[955-8]: https://raw.githubusercontent.com/odoo/documentation/19.0/content/applications/sales/crm/acquire_leads/send_quotes.rst
[955-9]: https://v2.support.procore.com/ja-jp/product-manuals/bidding-project/tutorials/create-a-bid-package-with-bid-management-enhanced-experience
[955-10]: https://support.buildingconnected.com/hc/en-us/articles/360047668673-How-to-write-an-email-to-forward-a-bid-into-BuildingConnected-Bid-Board-Pro
[955-11]: https://support.buildingconnected.com/hc/en-us/articles/360010100254-How-subcontractors-can-assign-and-unassign-coworkers-to-bids-Bid-Board-Pro
[955-12]: https://support.procore.com/products/online/user-guide/project-level/tasks/tutorials/add-a-task
[955-13]: https://v2.support.procore.com/product-manuals/tasks-project/permissions

[955-D1]: https://support.procore.com/products/online/user-guide/project-level/bidding/tutorials/create-a-bid-package
[955-D4]: https://support.procore.com/faq/why-cant-i-edit-or-delete-an-approved-change-order
[955-D6]: https://support.buildingconnected.com/hc/en-us/articles/360010455213-How-subcontractors-can-change-the-status-of-bids
[955-D7]: https://support.buildingconnected.com/hc/en-us/articles/360021790594-How-Bid-Board-Pro-Subscribers-can-adjust-Hit-Rate-calculations
[955-D8]: https://raw.githubusercontent.com/odoo/odoo/19.0/addons/sale/models/sale_order.py
[955-D9]: https://support.procore.com/products/online/user-guide/company-level/bid-board/tutorials/view-the-bid-board
[955-D10]: https://raw.githubusercontent.com/odoo/documentation/19.0/content/applications/sales/crm/pipeline/lost_opportunities.rst
[955-D11]: https://v2.support.procore.com/product-manuals/directory-company/tutorials/inactivate-a-company-in-the-company-directory
[955-D12]: https://raw.githubusercontent.com/odoo/odoo/19.0/odoo/addons/base/models/res_partner.py
[955-D13]: https://support.procore.com/products/online/user-guide/project-level/submittals/tutorials/create-a-submittal-revision

### Key Entities

- **Customer, Contact**: khách hàng cá nhân hoặc doanh nghiệp, nhiều người liên hệ, lịch sử chăm sóc.
- **Lead, Opportunity**: lead theo nguồn và phân khúc, cơ hội theo giai đoạn, lý do Thua, phiếu Cổng 1.
- **Quote, QuoteVersion**: báo giá theo phương thức, phiên bản, nguồn giá đầu vào đã chụp, rà soát Tài chính.
- **Chuỗi duyệt báo giá, QuoteApprovalLog, ủy quyền duyệt**: danh sách người duyệt theo bước, cố định lúc gửi duyệt và kết thúc khi duyệt xong, trả lại hoặc rút lại; lịch sử từng quyết định kèm lý do; người vắng giao quyền duyệt cho đồng nghiệp cùng vai trò trong khoảng ngày. Không đổi lược đồ.
- **Tender, TenderChecklistItem, TenderEstimate, TenderSubmissionSnapshot**: gói thầu, checklist, dự toán theo phiên bản, bản chụp nộp.
- **Survey**: khảo sát, điều kiện, tệp, người đi cùng.
- **Contract, ContractAppendix, PaymentMilestone, ContractReviewStep**: hợp đồng, phụ lục, đợt thanh toán, chuỗi xem xét.
- **Contract reminder, Contract continuation**: lịch email nhắc, hợp đồng tiếp nối.

## Success Criteria

### Measurable Outcomes

- **SC-001**: 100% hợp đồng bán ra ở trạng thái Đã ký có bản scan loại hợp đồng đã ký và có ít nhất một chuỗi xem xét đã duyệt (kiểm tra bằng test tích hợp chạy dưới vai trò thật).
- **SC-002** (Implemented, #955): 0 gói chuyển Đã nộp khi còn điều kiện chặn ở FR-012 hoặc FR-074. Gói chỉ còn cảnh báo vẫn nộp được khi đủ quyền và qua Cổng 2.
- **SC-003**: 0 báo giá chuyển Đã gửi khách khi thiếu rà soát Tài chính Đã duyệt đúng phiên bản.
- **SC-004**: Mỗi bản chụp nộp thầu giữ đủ phiên bản bằng chứng, dự toán, kế hoạch, rà soát, người nộp, thời điểm.
- **SC-005**: Lưu lại báo giá, hợp đồng sau lỗi mạng không tạo bản ghi trùng.
- **SC-006** (Implemented): 100% báo giá gửi duyệt trên luồng mặc định mới đi qua một người phòng Kinh doanh có quyền duyệt rồi Ban Giám đốc; 0 báo giá do Trưởng phòng Cung ứng duyệt khi họ không được chọn.
- **SC-007** (Implemented): 100% báo giá đang chờ lúc thay đổi hoàn tất theo chuỗi cũ; 0 báo giá bị đổi người duyệt hoặc mắc kẹt.
- **SC-008** (Implemented): 0 lần trả lại báo giá thành công thiếu lý do, kể cả gọi thẳng API; 100% lần trả lại có lý do trong lịch sử và thông báo gửi người gửi.
- **SC-009** (Implemented): 0 báo giá được duyệt bởi người lập, người gửi, người phụ trách, người chưa tới lượt hoặc người ngoài chuỗi.
- **SC-010** (Implemented): ADMIN đổi luồng ở Cấu hình, Luồng duyệt và lần gửi sau dùng luồng đã đổi, không cần sửa mã hay triển khai lại. Người duyệt mới tìm và duyệt báo giá đến lượt trong Chờ tôi duyệt bằng cả bốn ngôn ngữ.

- **SC-011** (Implemented): 0 hồ sơ thuộc sáu loại ở FR-046 bị xóa cứng khi chưa lưu trữ, kể cả gọi thẳng API hoặc xóa vĩnh viễn Dự án; ngoại lệ duy nhất là hoàn tác chuyển Lead, gỡ Cơ hội vừa tự tạo trong 24 giờ, còn ở Tiếp cận và chưa có Báo giá, Khảo sát, Hợp đồng, Gói thầu, ghi chú hay phiếu đánh giá.
- **SC-012** (Implemented): 100% bản đã lưu trữ không xuất hiện trong danh sách đang dùng, ô chọn, nhắc việc và hàng chờ duyệt; khôi phục trong hạn trả đúng trạng thái trước đó.
- **SC-013** (Target): Không có Khách hàng đã lưu trữ trong danh sách đang dùng, số đếm, bản xuất, ô chọn cho hồ sơ mới, lượt nhắc chăm sóc mới hoặc lượt nhắc báo giá sắp hết hạn mới. Kiểm tra cả truy cập bằng API, và khôi phục khách hàng sau khi đã qua số ngày ở `010-platform` FR-028.
- **SC-014** (Target): Không có lần xóa vĩnh viễn Khách hàng chưa lưu trữ, sai quyền, sai phạm vi, còn mục chặn hoặc dùng bản xem ảnh hưởng cũ. Kiểm tra cả hai lần lưu trữ cách nhau một lần khôi phục.

- **SC-015** (Implemented, #955): 100% lần gửi duyệt báo giá tệp lưu đúng một tệp chính và dữ liệu thương mại đã gửi. 0 lần thêm, thay hoặc xóa tệp thành công khi báo giá đang chờ duyệt. 0 lần gửi khách thành công từ báo giá tệp.
- **SC-016** (Implemented, #955): 100% gói hợp lệ tạo bằng hai trường và mở được Kế hoạch đấu thầu. 0 lần mở Cổng 2 khi thiếu dự án, hạn hoặc không có dòng bắt buộc. Sau mỗi thay đổi dòng bắt buộc thuộc FR-074, 0 lần nộp được dựa vào Cổng 2 đã duyệt trước đó.

## Assumptions
- Email duyệt (issue #571, `Target`), chủ sản phẩm trả lời 06/12/2026: mặc định bật và có công tắc từng mẫu; người nhận, người gửi và CC đều nhận; người được ủy quyền nhận thay và người duyệt gốc vẫn nhận; người không có email hợp lệ bị chặn ở giao diện lẫn server; nhắc quá hạn thuộc yêu cầu này; không loại luồng nào. Cách hiểu "người nhận, người gửi, CC" thành To và CC của FR-037 là suy luận từ mô hình thư thông thường, chủ sản phẩm đổi được.
- Địa chỉ site trong email nhắc quá hạn (issue #571), quyết định 10/12/2026 thay chủ sản phẩm theo yêu cầu của người dùng: lưu địa chỉ của yêu cầu mở bước vào gói IFC, không thêm cài đặt ADMIN. Lý do: địa chỉ là thông tin của bản triển khai, không phải giá trị nghiệp vụ, và cấu hình `Frontend:PublicBaseUrl` đã bỏ ngày 19/11/2026 vì bản IIS không đặt nên email trỏ về localhost. Email nhắc gửi khi công tắc của nó bật, kể cả khi email yêu cầu đang tắt (công tắc độc lập, FR-039).
- Email hủy yêu cầu vật tư (issue #571, giai đoạn 3), người dùng chọn ngày 10/12/2026: gửi người yêu cầu, CC người hủy; khi người yêu cầu tự hủy phiếu đang chờ duyệt, gửi thêm tập người có thể quyết định. Phiếu Nháp do chính người yêu cầu hủy thì không có email.
- Giai đoạn 3 của issue #571, người dùng chọn ngày 10/12/2026: đầu việc đang chờ xác nhận bị mở lại, hủy hoặc vô hiệu thì gửi email cho người xác nhận; tập người nhận yêu cầu tính lúc bước mở, không gửi lại khi quyền hay PM đổi sau đó; tập rỗng chặn gửi duyệt với lỗi nêu vai trò còn thiếu.
- Giai đoạn 5 (issue #613), người dùng chọn ngày 11/12/2026: rút yêu cầu duyệt báo giá không gửi email, giữ như hiện tại; email rút kế hoạch CM và email đổi người duyệt tiến độ gửi cả người được ủy quyền đã nhận yêu cầu; email đã tắt thì người thiếu email không chặn bước duyệt; CC của email duyệt nhóm công việc chỉ gồm người xem được nhóm đó (danh sách gợi ý chỉ hiện họ, server từ chối người khác).
- Phát hiện khi đọc code cho issue #571: `WorkPackageApprovalEmailService` chỉ gửi khi người nhận là trưởng nhóm (người duyệt khác trưởng nhóm rơi vào Cần xử lý); mã thông báo `work-task.project-*` và `work-task.review-returned` được gọi nhưng chưa có mẫu nên `NotificationService` bỏ qua; thông báo BOQ chỉ gửi PM, chưa gửi Ban Giám đốc. Cả ba nằm trong phạm vi giai đoạn tương ứng của FR-043.

- Luồng duyệt báo giá, chuyển bước gói thầu, Ký hợp đồng cấu hình ở Cài đặt, Luồng duyệt, với mặc định ghi ở user guide.
- Ma trận phê duyệt PRD v2 mục 4 là căn cứ cho vai trò Lập, Kiểm tra, Phê duyệt. Quyết định 02/12/2026 chốt bước xem xét hợp đồng bán ra.
- Quyết toán và thanh lý ghi nhận kết quả đã duyệt ngoài hệ thống (QT-06). Hệ thống kiểm tra tài liệu và điều kiện, không thay quy trình đó.
- Duyệt báo giá (Implemented, issue #515, epic #516). Chủ sản phẩm chốt "Chốt theo PRD_v2": ma trận 19/11/2026 (`docs/Nicon/MoMs/2026-11-19/PRD_v2_NICON_Management_System.md` mục 4; bộ quy trình mục 6, QT-00 cổng 2, QT-02 bước 5) thắng quyết định 29 đến 31/10/2026 (`docs/user_guide.md` mục 2.5.5, Trưởng phòng Cung ứng duyệt báo giá đầu ra) về người duyệt. Quyết định 19/11/2026 về việc cả phòng Cung ứng xem mọi báo giá vẫn còn hiệu lực. Thu hồi quyền duyệt báo giá của Trưởng phòng Cung ứng cần một quyết định riêng sau khi hết báo giá đang chờ theo luồng cũ, ngoài phạm vi.
- Quyết định 05/12/2026 (bình luận của NICON trên issue #515, chủ sản phẩm xác nhận): chọn người duyệt trên danh sách phòng Kinh doanh và Ban Giám đốc, để đổi nhân sự không phải cấu hình lại. Bước 1 là thành viên đang hoạt động của phòng Kinh doanh có quyền duyệt báo giá; bước 2 là một người Ban Giám đốc do người gửi chọn. Nhãn đích "Thành viên · Kinh doanh" ở Cấu hình, Luồng duyệt được chấp nhận. Cấp quyền theo vai trò được chấp nhận. Người lập, người gửi và người phụ trách không bao giờ được chọn hay duyệt, kể cả duyệt thay. Chuỗi dự phòng là luồng hai bước mới. Gửi lại sau khi trả lại dùng chuỗi hiện hành. Quyền Duyệt báo giá cũng cho gia hạn hiệu lực báo giá, giữ nguyên.
- Quyền Duyệt báo giá của Ban Giám đốc đến cài đặt hiện có qua việc đồng bộ quyền mặc định lúc khởi động (chỉ thêm quyền thiếu, đã kiểm trong mã), không cần migration; bộ đồng bộ cấp lại quyền này nếu ADMIN gỡ, như mọi vai trò kinh doanh.
- Lịch sử báo giá có hai nơi: tab lịch sử quy trình (người quyết định, ghi chú; duyệt thay ghi tên người ủy quyền, chưa có nhãn "duyệt thay") và khung lịch sử duyệt thay dùng chung. Thêm nhãn vào tab lịch sử quy trình cần liên kết bản ghi ủy quyền với dòng lịch sử, ngoài phạm vi.
- Kiểm thử và dữ liệu mẫu đã đổi từ Trưởng phòng Cung ứng sang luồng mới trong cùng PR của #515, với đúng vai trò (Kinh doanh gửi, người phòng Kinh doanh có quyền duyệt, Ban Giám đốc phê duyệt, người ngoài luồng bị từ chối; không dùng Super Admin hoặc Admin cho bước nghiệp vụ). `docs/user_guide.md` và `docs/application_developer.md` cập nhật cùng PR.

- Đợt 5 của #739, quyết định theo ủy quyền ngày 27/12/2026, đã chốt 28/12/2026: (a) Báo giá, gói thầu đã duyệt hoặc đã nộp vẫn lưu trữ được khi có thêm quyền của bước đó, vì tiêu chí #739 nói lưu trữ cả bản đã duyệt; (b) KPI và phễu theo kỳ vẫn tính mọi bản chưa xóa vĩnh viễn, để lưu trữ không làm đẹp số (cùng cách với `005-construction` FR-079); chỉ quản trị viên đưa được một bản nhập nhầm ra khỏi số liệu bằng xóa vĩnh viễn; (c) hồ sơ đang chờ duyệt phải được rút hoặc quyết định xong trước; (d) hồ sơ cha chỉ lưu trữ được sau hồ sơ con, không tự lưu trữ dây chuyền.
- Đợt 5b của #739, quyết định theo ủy quyền ngày 27/12/2026, đã chốt 28/12/2026. Căn cứ: PRD v2 dòng 347 và Góp ý lập trình v2 N-03 (không xóa cứng, chặn khi có dữ liệu liên kết) cho việc giữ Gói thầu đã rời Đang chuẩn bị; Bộ quy trình dòng 129 (Cổng 1 cần BB-01) cho việc phiếu Nháp chỉ tính Khảo sát chưa lưu trữ. Chủ sản phẩm đã cho phép xóa vĩnh viễn từ bản lưu trữ (`010-platform` FR-022).
- Đợt 5b, quyết định theo ủy quyền ngày 27/12/2026, đã chốt 28/12/2026: khảo sát đã hoàn thành làm căn cứ cho phiếu Cổng 1 đã duyệt không xóa vĩnh viễn được, vì hiến chương yêu cầu giữ bằng chứng của cổng.

## Liên kết

- Module liên quan: `001-projects`, `003-design`, `004-permits`, `006-procurement-boq`, `007-finance`, `008-documents-drive`.
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 8.
