# Module Specification: Cung ứng và BOQ

**Module**: 006-procurement-boq (module spec sống, không phải feature spec)

**Cập nhật**: 2027-01-01

**Nguồn**: `docs/user_guide.md` mục 2.5.3, 3.0.2, 3.5; `docs/application_developer.md` mục 10, 11

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Nhà cung cấp và thầu phụ, BOQ dự án (dự thầu, hợp đồng), giá đầu vào của báo giá, RFQ và so sánh giá, trao thầu, yêu cầu vật tư (MR), kho, cảnh báo vật tư, máy móc và thiết bị (lý lịch máy, điều chuyển, sửa chữa, bảo trì), nhận IFC phía Cung ứng. Màn hình theo dự án nằm ở **Cung ứng, Quản lý cung ứng**. Báo giá đầu ra ở `002-crm-sales`. Thanh toán ở `007-finance`. Yêu cầu máy và nhân công ở `005-construction`.

Quản lý cung ứng và Mua hàng mặc định mở danh sách trên mọi dự án người dùng được xem. RFQ và so sánh giá là tab đầu của Mua hàng. Máy chủ áp dụng quyền, từ khóa, dự án và trạng thái trước khi đếm và lấy từng trang. Chọn hồ sơ để mở chi tiết hoặc vào nghiệp vụ của dự án (Implemented).

Chi tiết BOQ hiển thị tổng dự toán, trạng thái và số dòng của phiên bản. Tìm theo mã hoặc mô tả giữ nguyên tổng dự toán. Tỷ trọng của dòng có giá tính theo tổng phiên bản, kể cả khi tìm kiếm hoặc đổi sheet. Ẩn tỷ trọng nếu tổng không dương hoặc dòng chưa có giá (Implemented).

Quản lý cung ứng hiển thị mã, dự án, trạng thái và ngày cập nhật trong các danh sách. Danh sách yêu cầu cho phép lọc cả phiếu chờ Chỉ huy trưởng kiểm tra và phiếu bị trả về để sửa. Chi tiết yêu cầu vật tư ưu tiên giá trị, hạn cần và người phụ trách. Tìm theo mã hoặc mô tả trong phiếu giữ nguyên giá trị và số dòng của phiếu. Cảnh báo hiển thị mức chênh lệch và trạng thái xử lý. Người dùng chọn lại trạng thái đang lọc để xem tất cả. Máy và nhân công, hồ sơ IFC hiển thị trạng thái bên cạnh mã hồ sơ (Implemented).

**Implemented**: Danh sách liên dự án ghi rõ mã hoặc tên hồ sơ theo từng loại, dự án vận hành, trạng thái và ngày tương ứng. Điện thoại hiển thị nhãn ngay cạnh dữ liệu. Bảng trên máy tính giữ tiêu đề kể cả khi không có kết quả. Danh sách máy tách nơi đang giữ và người giữ thành hai cột.

Trong một dự án, Quản lý cung ứng mở Tổng quan, Kiểm soát nguồn lực, Dự chi và Yêu cầu vật tư theo quyền. Mua hàng giữ thứ tự tab khi mở dự án. Mỗi tab tải danh sách và dữ liệu hỗ trợ của mình. Khi đổi tab hoặc bộ lọc, trang bỏ qua kết quả cũ đến muộn (Implemented).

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
| Dòng BOQ chia sub-tab theo sheet Excel ở trang chi tiết BOQ, BOQ dự án, nhóm công việc và báo giá; bảng cuộn trong khung riêng (#712) | Implemented | FR-030 đến FR-032a; không đổi quyền hay quy tắc nghiệp vụ |
| Mức trần BOQ cho hợp đồng mua vào loại cung ứng và thầu phụ: đơn giá và khối lượng cộng dồn so với BOQ hợp đồng, ADMIN chọn cảnh báo hay chặn, kiểm lúc gửi duyệt và lúc trao thầu RFQ (#643) | Implemented | FR-033 đến FR-038; chỉ phần mức trần. % khối lượng làm tiến độ, dashboard và BOQ theo mẫu chủ đầu tư vẫn chờ mẫu BOQ của NICON; Dự chi theo FR-066 đến FR-071 |
| Mẫu BOQ thứ bảy theo 18 cột của file mẫu gửi ở #643 (bình luận ngày 17/12/2026) | Implemented | FR-039 đến FR-046, kể cả việc gửi duyệt BOQ còn dòng chưa có giá khi người gửi xác nhận (FR-045). Các câu hỏi mở của mẫu này được chốt ngày 18/12/2026, chủ sở hữu ủy quyền cho đánh giá nghiệp vụ trên bằng chứng NICON; xem từng FR |
| RFQ, cổng báo giá nhà cung cấp, so sánh, chọn nhà cung cấp | Implemented | Trưởng bộ phận Cung ứng kiểm tra, PM dự án hoặc Ban giám đốc duyệt theo hạn mức A (FR-018). Thiếu số báo giá tối thiểu (FR-008a) cần giải trình và tài liệu. |
| Yêu cầu vật tư, hạn mức A | Implemented | MR do PM, Cung ứng, Trưởng bộ phận Cung ứng lập trực tiếp, hoặc tạo từ đề xuất BCH đã được Phòng CM duyệt |
| Kho: phiếu nhập, xuất, ghi sổ, đảo | Implemented | |
| Cảnh báo vật tư: xuất vượt BOQ, thiếu vật tư | Implemented | |
| Nhận IFC và xác nhận | Implemented | |
| Máy móc, thiết bị: lý lịch máy, điều chuyển BB-09, sửa chữa và hiệu chuẩn PH-13, nhắc hạn bảo trì (#524, M-12) | Implemented | FR-021 đến FR-029 |
| BOQ bố cục tuỳ ý (không thuộc sáu mẫu cố định) | Implemented | FR-017: lưu file theo Mẫu BOQ khác, nhập tay tổng giá trị; chủ sở hữu chọn cách đơn giản ngày 07/12/2026 |
| So sánh BOQ gốc, hiện hành và đã làm (#741) | Implemented | FR-048 đến FR-051 |
| Kế hoạch khối lượng của Phòng CM và so sánh ba bản (#741) | Implemented | FR-055 đến FR-063 |
| Ngưỡng BOQ 85/95/trên 100% trên yêu cầu vật tư | Implemented | Hiện mức trên đề xuất BCH, MR và dòng BOQ hiện hành; thông báo ở mức Vàng và Cam. Phần vượt được tách thành phiếu chờ VO và báo mức Đỏ. Từ 95% QS ghi dự báo khối lượng còn cần (FR-019) |
| Duyệt hợp đồng mua vào theo hạn mức (N-06) | Implemented | Chuỗi và quy tắc ở `002-crm-sales` FR-024 |
| Màn Dự chi cho Cung ứng và Phòng CM (#951) | Implemented | FR-066 đến FR-071 |
| Quản lý cung ứng, Mua hàng và Quản lý nguồn lực (#957) | Implemented | FR-072 đến FR-080 |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ User Story 1 đến 9 và FR-001 đến FR-028. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Kế hoạch khối lượng theo tháng (Implemented, #741)

```mermaid
stateDiagram-v2
  [*] --> Nhap: người lập kế hoạch lưu (bản mới chép bản đang công bố)
  Nhap --> ChoDuyet: gửi PM duyệt, kèm lý do
  Nhap --> DaBo: người lập bỏ bản nháp
  ChoDuyet --> Nhap: rút lại, hoặc PM trả lại kèm ghi chú
  ChoDuyet --> CongBo: PM của dự án duyệt, kiểm lại tổng theo BOQ
  DaBo --> [*]
  CongBo --> [*]
```

Bản đã công bố không sửa. Thay đổi tiếp theo là một bản nháp mới, và bản đang công bố vẫn được dùng cho đến khi bản mới được duyệt. Bản công bố mới nhất thay bản trước; bản trước giữ làm lịch sử.

### So sánh khối lượng với BOQ hợp đồng (Implemented, #741)

```mermaid
flowchart LR
  A[BOQ hợp đồng được chốt, 005 FR-025] --> B[Khối lượng gốc theo mã và đơn vị<br/>chưa chốt: BOQ đã duyệt mới nhất]
  B --> C[Cộng VO giảm đã duyệt và VO tăng được chủ đầu tư xác nhận]
  C --> D[Khối lượng hợp đồng hiện hành]
  E[Đợt QS hướng chủ đầu tư được PM duyệt, còn hiệu lực, không phải đợt đảo] --> F[Đã làm trong tháng và lũy kế]
  D --> G{Khối lượng hiện hành lớn hơn 0, và có đợt duyệt đến hết tháng?}
  F --> G
  G -->|Có| H[Tỷ lệ dòng và tỷ lệ tổng]
  G -->|Không| I[Không có tỷ lệ hoặc Chưa có số liệu]
  H --> J[Dòng thiếu đơn giá khi dòng khác có giá:<br/>không vào tỷ lệ tổng]
```

### Dự chi (Implemented, #951)

```mermaid
flowchart LR
  A["Hợp đồng bán ra đã ký"] --> B["BOQ hợp đồng đã duyệt"]
  B --> C["Dự chi gốc"]
  V["VO đã duyệt, gồm VO nội bộ"] --> D["Dự chi hiện hành"]
  C --> D
  H["Hợp đồng mua vào đã ký, hàng nhập kho, QS thầu phụ"] --> M["Đã mua"]
  N["Hợp đồng mua vào chưa ký"] --> P["Đang làm hợp đồng"]
  D --> S["Màn Dự chi: tỷ lệ đã mua, cảnh báo vượt, xuất Excel"]
  M --> S
  P --> S
```

### Quản lý cung ứng và Mua hàng (#957)

```mermaid
flowchart LR
    A["Tổng quan Cung ứng"] --> B["Việc của tôi"]
    A --> C["Kế hoạch cung ứng có bộ lọc bỏ được"]
    A --> D["Tổng quan dự án"]
    D --> E["Ngày cần giao từ phiếu đã duyệt hoặc nhập một phần"]
    D --> P["Hạn và tiến độ từ nhóm công việc Cung ứng"]
    P --> Q["Việc giao cho tôi trong các nhóm này"]
    D --> F["Việc cần xử lý"]
    F --> G["Máy và nhân công, cảnh báo, IFC"]
    G --> D
    D --> H["Kiểm soát nguồn lực và Dự chi"]
    H --> I["Cùng bảng số liệu và hộp thoại hợp đồng"]
    D --> U["Yêu cầu vật tư"]
    U --> V["Hiện nguồn đề xuất công trường hoặc lập trực tiếp"]
    V --> W["Phiếu tách chờ VO giữ nguồn của phiếu gốc"]
    J["Mua hàng"] --> K["RFQ và so sánh giá"]
    K --> R["Tệp báo giá và đơn giá từng dòng"]
    J --> L["Dòng hợp đồng, kho, đánh giá"]
    L --> M["Tạo bản nháp mua vào từ dự án"]
    M --> N["Gửi xem xét sau khi kiểm quyền, chủ hồ sơ, nhà cung cấp và mức trần BOQ"]
    N --> O["Duyệt theo FR-024 rồi ghi đã ký"]
    S["Quản lý nguồn lực"] --> T["Nhà cung cấp và thiết bị theo quyền từng danh mục"]
```

### Máy móc và thiết bị

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
    state "Đang dùng" as Active
    state "Đang sửa hoặc hiệu chuẩn" as InService
    state "Ngừng dùng" as Retired
    [*] --> Active: Đăng ký máy
    Active --> InService: Cung ứng nhận xử lý<br/>phiếu
    InService --> Active: Người lập phiếu xác<br/>nhận xong, hoặc hủy<br/>phiếu
    Active --> Retired: Ngừng dùng (hết phiếu<br/>mở)
    Retired --> Active: Dùng lại
```

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
    A["Thủ kho lập phiếu điều<br/>chuyển, chọn người xác<br/>nhận"] --> B["Chờ xác nhận: máy vẫn ở<br/>nơi cũ"]
    B -->|"Người được chọn hoặc<br/>người được ủy quyền<br/>xác nhận, ghi tình<br/>trạng"| C["Máy sang nơi mới, người<br/>được chọn là người giữ"]
    B -->|"Người lập hoặc người<br/>quản lý hủy"| D["Phiếu hủy, máy ở nơi cũ"]
    E["Công trường lập phiếu sửa<br/>chữa hoặc hiệu chuẩn: Mới"] --> F["Cung ứng nhận xử lý: Đang<br/>xử lý"]
    E -->|"Người lập hoặc người<br/>quản lý hủy"| X["Phiếu hủy"]
    F -->|"Người lập hoặc người<br/>quản lý hủy"| X
    F --> G["Người lập xác nhận xong,<br/>ghi tình trạng"]
    G --> H["Hiệu chuẩn: ghi lần làm,<br/>tính hạn kế tiếp"]
    M["Người quản lý ghi bảo trì<br/>hoặc hiệu chuẩn xong"] --> N["Hạn kế tiếp bằng ngày xong<br/>cộng chu kỳ"]
```

### Từ giá đầu vào đến hạn mức vật tư

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Giá đầu vào Đã duyệt: BOQ<br/>dự thầu hoặc báo giá nhà<br/>cung cấp"] --> B["Nguồn giá cho báo giá đầu<br/>ra"]
  B --> C["Trúng thầu, ký hợp đồng<br/>đầu ra"]
  C --> D["Ký hợp đồng bán ra: BOQ dự<br/>thầu đã duyệt mới nhất tự<br/>chuyển thành BOQ hợp đồng,<br/>một lần mỗi dự án"]
  D --> E["BOQ hợp đồng: hạn mức cho<br/>MR, RFQ và kho"]
```

Khi lúc ký dự án chưa có BOQ dự thầu đã duyệt, hợp đồng vẫn ký được và PM hoặc BGĐ bấm Chuyển thành BOQ hợp đồng sau khi BOQ được duyệt. BOQ hợp đồng khác BOQ dự thầu thì Cung ứng hoặc QS upload phiên bản mới. Chỉ BOQ hợp đồng đã duyệt hiện hành ràng buộc MR, RFQ và kho.

### Giá đầu vào của báo giá

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Cung ứng upload BOQ dự<br/>thầu hoặc nhập báo giá nhà<br/>cung cấp"] --> B["Kiểm tra file: chưa lưu<br/>gì, báo lỗi theo sheet và<br/>ô"]
  B --> B1{"File thiếu sheet, cột hoặc<br/>dòng tổng của mẫu?"}
  B1 -->|"Không"| C["Xác nhận: phiên bản Nháp<br/>R1, R2"]
  B1 -->|"Có"| B2["Người upload đọc thông báo<br/>và tích đã đọc; server từ<br/>chối lưu nếu chưa tích"]
  B2 --> C
  C --> D{"Đủ đơn giá?"}
  D -->|"Thiếu: server từ chối,<br/>bản vẫn Nháp"| C2["Bổ sung đơn giá trong bản<br/>Nháp"]
  C2 --> D
  D -->|"Đủ"| E["Gửi duyệt"]
  E --> F["Trưởng nhóm duyệt, người<br/>upload và người gửi không<br/>tự duyệt"]
  F -->|"Từ chối kèm lý do"| C
  F -->|"Duyệt"| G["Đã duyệt: nguồn dòng cho<br/>báo giá BOQ, chưa là hạn<br/>mức vật tư"]
```

### BOQ hợp đồng khác BOQ dự thầu

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Upload file: Nháp, gắn hợp<br/>đồng đã ký"] --> P{"Còn dòng<br/>chưa có giá?"}
  P -->|"Không, hoặc mẫu 18 cột<br/>và người gửi tích xác nhận"| B["Gửi duyệt"]
  P -->|"Mẫu khác: server từ chối"| A
  B --> C["PM của dự án hoặc Ban giám<br/>đốc duyệt, người lập và<br/>người gửi không duyệt"]
  C -->|"Duyệt"| D["BOQ hợp đồng hiện hành"]
  C -->|"Từ chối"| A
```

Không sửa dòng BOQ trực tiếp trên web. Sửa file rồi upload phiên bản mới.

### Mẫu BOQ khác (chỉ lưu file)

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Cung ứng chọn Mẫu BOQ khác<br/>và file .xlsx"] --> B{"File có macro?"}
  B -->|"Có"| B1["Server từ chối, không lưu<br/>gì"]
  B -->|"Không"| C["Nhập tổng giá trị, không<br/>bắt buộc"]
  C --> D{"Bỏ trống?"}
  D -->|"Có"| D1["Hộp nhắc: người upload<br/>chọn Vẫn lưu, tổng hiện<br/>Chưa nhập"]
  D -->|"Không"| E["Nháp: lưu file, không có<br/>dòng"]
  D1 --> E
  E --> F["Gửi duyệt và duyệt như BOQ<br/>theo mẫu, không kiểm tra<br/>dòng và đơn giá"]
  F --> G["Đã duyệt: không có dòng<br/>cho MR, RFQ, cảnh báo vượt<br/>BOQ"]
  G --> H["VO được duyệt: giữ file,<br/>cộng giá trị phát sinh vào<br/>tổng"]
```

Gửi lại cùng file với cùng tổng thì trả về bản Nháp đã có; tổng khác thì tạo bản Nháp mới.

### RFQ, so sánh giá và trao thầu

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Cung ứng tạo RFQ từ dòng<br/>BOQ đã duyệt"] --> B["Chọn nhà cung cấp đang hoạt động<br/>và đã được duyệt. Mời thiếu thì có cảnh báo"]
  B --> U{"Mọi dòng BOQ có đơn vị?"}
  U -->|"Thiếu"| Rb["Duyệt bản BOQ mới, sửa RFQ<br/>Nháp và chọn lại dòng"]
  Rb --> B
  U -->|"Đủ"| C["Phát hành RFQ. Nhà cung cấp báo giá<br/>qua đường dẫn có hạn"]
  C --> D["So sánh giá: dòng thiếu<br/>giá khác giá 0"]
  D --> E["Cung ứng lập phương án và chọn hai người xử lý"]
  E --> F{"Phân bổ hợp lệ và đủ giải trình nếu thiếu báo giá?"}
  F -->|"Chưa đủ"| E
  F -->|"Đủ"| Ck["Trưởng bộ phận Cung ứng kiểm tra"]
  Ck --> A1{"Tổng giá trị VND trước VAT trong hạn mức A đã chốt lúc trình?"}
  A1 -->|"Có"| PM["PM dự án duyệt"]
  A1 -->|"Vượt hoặc A để trống"| Board["Ban giám đốc duyệt"]
  Ck -->|"Trả, rút, hoặc kiểm lại vướng điều kiện"| R["Trả hoặc rút kèm lý do"]
  PM --> R
  Board --> R
  R --> E
  PM --> V["Máy chủ kiểm lại phân bổ và điều kiện trao thầu"]
  Board --> V
  V -->|"Đạt"| H["Tạo hợp đồng đầu vào Nháp cho từng nhà cung cấp"]
  V -->|"Vướng điều kiện"| R
```

Dự án chưa có BOQ đã duyệt thì không tạo được RFQ. Vật tư cần tham chiếu yêu cầu vật tư đã duyệt, thầu phụ thì không.

### Yêu cầu vật tư và hạn mức A

```mermaid
flowchart TD
  A["MR trực tiếp gửi mới hoặc gửi lại"] --> X{"Có dòng vượt phần còn lại?"}
  X -->|Không| L{"Ngày cần đủ ngày báo trước?"}
  L -->|"Đủ, hoặc đã ghi lý do gửi gấp"| B["Chờ Chỉ huy trưởng kiểm tra"]
  L -->|"Thiếu lý do, hoặc ngày đã qua: từ chối"| A
  X -->|"Có: xác nhận số"| Y["Phần trong BOQ đi tiếp"]
  Y --> L
  V["Đề xuất vật tư BCH được gửi"] --> X
  X -->|"Có: phần vượt"| W["Phiếu chờ VO, báo mức Đỏ"]
  X -->|"Không dòng nào còn hạn mức: giữ nguyên phiếu"| W
  W -->|"VO duyệt, người lập trình lại"| A
  B -->|Trả về có lý do| A
  B -->|Đạt| C["Chờ người đã chọn duyệt chi theo A"]
  D["Đề xuất BCH đã qua Chỉ huy trưởng"] --> C
  E["MR đã gửi theo luồng cũ"] --> F["Duyệt theo quy tắc cũ"]
  C -->|Đạt| G["Đáp ứng theo phiếu nhập kho"]
  F -->|Đạt| G
  B --> H["Tính mức dùng theo mã vật tư trong BOQ hiện hành"]
  C --> H
  F --> H
  H --> I["Hiện cảnh báo từ 85% trên MR và BOQ"]
```

Máy chủ chốt hạn mức A và người xử lý lúc trình. Chỉ huy trưởng và người duyệt không tự duyệt phiếu của mình. Phiếu vượt khối lượng BOQ còn lại được tách khi trình (FR-019).

**FR-010a**. Lần trình mới hoặc trình lại khi A trống dùng nhánh Ban giám đốc. MR tạo từ đề xuất đã qua Chỉ huy trưởng nhận nhánh và người duyệt đã lưu trên đề xuất. MR trình từ phiếu CM cũ đọc A tại lúc trình.

### Dự báo khối lượng còn cần

```mermaid
flowchart TD
  A{"Dự án còn mở, dòng BOQ hiện hành có BOQ lớn hơn 0 và mức dùng từ 95%?"} -->|Không| N["Không yêu cầu và không nhận dự báo mới, lịch sử vẫn xem được"]
  A -->|Có| B{"Có dự báo còn hiệu lực?"}
  B -->|"Không: chưa có thì hiện Cần QS ghi dự báo, hết hiệu lực thì hiện Đã cũ"| C["Người có quyền ghi dự báo nhập khối lượng còn cần"]
  B -->|Có| D{"Đã dùng lúc ghi cộng dự báo vượt BOQ?"}
  C --> D
  D -->|Có| E["Hiện dự báo và cảnh báo lập phát sinh (VO)"]
  D -->|Không| F["Hiện dự báo"]
  E -.->|Ghi lại nếu muốn| C
  F -.->|Ghi lại nếu muốn| C
  E -->|"Đã dùng vượt tổng dự kiến, hoặc BOQ hay đơn vị của hạng mục khác lúc ghi"| A
  F -->|"Đã dùng vượt tổng dự kiến, hoặc BOQ hay đơn vị của hạng mục khác lúc ghi"| A
```

Dự báo chỉ để nhắc: không chặn MR, đề xuất BCH, duyệt, VO hay ghi nhận khối lượng thực tế.

**Implemented (FR-064)**. Với Dự án Đã hủy, giữ đường xem, hủy và từ chối MR. Máy chủ chặn tạo, sửa, gửi, xác nhận đạt và duyệt theo FR-064.

### Phiếu kho và cảnh báo vật tư

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Nhap
  Nhap --> DaGhiSo: Ghi sổ, cập nhật tồn<br/>kho, khóa phiếu
  DaGhiSo --> DaDao: Đảo kèm lý do, không<br/>làm tồn kho âm

  state "Nháp" as Nhap
  state "Đã ghi sổ" as DaGhiSo
  state "Đã đảo" as DaDao
```

Tổng xuất đã ghi sổ vượt hạn mức BOQ tạo cảnh báo Xuất vượt BOQ. Nhập chưa đủ cho yêu cầu đã duyệt tạo cảnh báo Thiếu vật tư. Cảnh báo tự đóng và tự mở lại theo dữ liệu nguồn.

### Duyệt hợp đồng mua vào theo hạn mức A

Xem sơ đồ đã giao ở `002-crm-sales` FR-024. **FR-018a**: Sau bước Trưởng bộ phận Cung ứng kiểm tra, A để trống đi tới Ban giám đốc cùng nhánh với giá trị vượt A.

### Mức trần BOQ của hợp đồng mua vào

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Gửi duyệt hợp đồng Cung<br/>ứng hoặc Thầu phụ của dự<br/>án, hoặc trao thầu RFQ"] --> B{"Có dòng, và BOQ hợp đồng<br/>đã duyệt có dòng?"}
  B -->|"Không"| C["Không kiểm"]
  B -->|"Có"| D{"Có dòng vượt đơn giá hoặc<br/>khối lượng cộng dồn?"}
  D -->|"Không"| C
  D -->|"Có"| E{"Chế độ ADMIN chọn"}
  E -->|"Cảnh báo"| F["Gửi duyệt hoặc trao thầu<br/>được; ghi kết quả vào hợp<br/>đồng lúc gửi duyệt, trao<br/>thầu không ghi"]
  E -->|"Chặn"| G["Server từ chối: hợp đồng ở<br/>Nháp hoặc cả lần trao thầu<br/>bị huỷ"]
  F --> H["Người duyệt thấy đúng bản<br/>đã ghi lúc gửi"]
```

Hợp đồng tạo từ trao thầu RFQ vẫn được kiểm lại lúc gửi duyệt. Gửi lại sau khi bị từ chối kiểm lại và thay bản ghi.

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

Cung ứng phát RFQ từ dòng BOQ đã duyệt và nhận báo giá qua cổng. Cung ứng trình phương án để Trưởng bộ phận Cung ứng kiểm tra. PM của dự án hoặc Ban giám đốc duyệt theo hạn mức A. Hệ thống tạo hợp đồng đầu vào Nháp khi duyệt xong.

**Why this priority**: chọn nhà cung cấp có căn cứ và truy vết.

**Independent Test**: tạo RFQ, nhận báo giá qua đường dẫn có hạn và thử phân bổ thiếu, vượt, đủ. Trình phương án ở mức bằng A, vượt A và khi A để trống. Kiểm tra và duyệt bằng đúng tài khoản của từng bước.

**Acceptance Scenarios**:

1. **Given** dự án chưa có BOQ đã duyệt, **When** tạo RFQ, **Then** server từ chối.
2. **Given** RFQ gắn gói thầu, **When** gói thầu khác dự án hoặc không còn Đang chuẩn bị, **Then** server từ chối. Xóa gói thầu không xóa RFQ, chỉ bỏ liên kết.
3. **Given** nhà cung cấp ngừng hoạt động, **Then** không được mời và không được đánh dấu giá thấp nhất.
4. **Given** báo giá thiếu dòng, **Then** chỉ tham gia so sánh ở dòng có giá. Thiếu giá khác giá 0.
5. **Given** chọn bên điểm thấp hơn, **When** thiếu lý do, **Then** server từ chối.
6. **Given** phân bổ thiếu hoặc vượt nhu cầu, **When** trao thầu, **Then** server chặn.
7. **Given** khối lượng cung cấp vật tư, **When** không tham chiếu yêu cầu vật tư đã duyệt, **Then** server từ chối. Thầu phụ không cần.
8. **Given** trao thầu thành công, **Then** mỗi nhà cung cấp được chọn có một hợp đồng đầu vào Nháp, giá trị và dòng đã trao bị khóa.
9. **Given** ít hơn số báo giá tối thiểu (FR-008a, mặc định 3) nhà cung cấp có báo giá còn hiệu lực (bản sửa của một nhà cung cấp tính là 1), **When** phương án thiếu loại lý do, giải trình hoặc tài liệu, **Then** máy chủ từ chối với mã `RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED`. Đủ ba thứ thì có thể trình. Khi duyệt xong, lịch sử ghi sự kiện riêng. Tài liệu giải trình chỉ hiện trong RFQ nội bộ.
10. **Given** màn hình phát hành RFQ mời ít hơn số báo giá tối thiểu, **Then** màn hình cảnh báo sớm, nêu số nhà cung cấp đang mời và điều sẽ cần khi trao thầu, và vẫn cho phát hành. RFQ mời đủ số tối thiểu thì không có cảnh báo.
11. (#893) **Given** số tối thiểu là 3 và một phương án đang chờ, **When** ADMIN đổi thành 4, **Then** phương án đó vẫn cần 3; lần trình sau cần 4. Phương án trình trước khi có cài đặt dùng 3.
12. (#893) **Given** RFQ mời đủ số tối thiểu nhưng nhận ít báo giá hơn, **When** trình với loại "đã mời đủ nhưng không nhận đủ báo giá", giải trình và tài liệu, **Then** trình, kiểm tra và duyệt được, lịch sử ghi sự kiện riêng của loại này.
13. (#893) **Given** RFQ mời ít hơn số tối thiểu, **When** gọi API với loại "đã mời đủ", **Then** máy chủ từ chối với `RFQ_FEW_QUOTES_REASON_NOT_ALLOWED`.
14. (#893) **Given** ADMIN nhập số tối thiểu 0 hoặc 21, **Then** máy chủ từ chối bằng `RFQ_MIN_QUOTES_INVALID` và giữ giá trị cũ.
15. (#893) **Given** RFQ Nháp có dòng thiếu đơn vị, **When** phát hành, **Then** máy chủ từ chối với `BOQ_LINE_UNIT_MISSING` nêu tên dòng, RFQ vẫn Nháp và không lời mời nào được gửi; lưu Nháp vẫn được.

---

### Kiểm tra yêu cầu vật tư (Implemented, [issue #737](https://github.com/daonguyen1610/Nihome31042025/issues/737))

Phiếu mới hoặc gửi lại MUST có bước Chỉ huy trưởng kiểm tra. Phiếu trực tiếp thực hiện bước này trong MR. Phiếu từ đề xuất BCH thực hiện ở phiếu gốc và ghi liên kết khi tạo MR. Kiểm tra đạt chuyển đến người duyệt chi theo hạn mức A đã ghi lúc gửi. Trả về yêu cầu lý do để người lập sửa và gửi lại. Phiếu đã gửi giữ luồng tại lần gửi đó.

### User Story 4 - Yêu cầu vật tư và hạn mức A (Priority: P1)

Các trường hợp dưới đây mô tả cơ chế duyệt chi và giới hạn BOQ. Phiếu mới phải qua bước kiểm tra ở mục trước. Phiếu cũ còn chờ CM giữ bước CM. MR mới sinh từ bước CM đọc A lúc MR được trình. MR đã trình giữ nhánh và người đã lưu (FR-010a).

CHT, KS QA/QC hoặc QS công trường lập đề xuất vật tư; sau khi Phòng CM duyệt, hệ thống tạo MR. PM, Cung ứng hoặc Trưởng bộ phận Cung ứng cũng lập MR trực tiếp. PM của dự án hoặc Ban giám đốc duyệt theo hạn mức A.

**Why this priority**: kiểm soát vật tư theo hợp đồng.

**Independent Test**: lập yêu cầu dưới và trên hạn mức A, duyệt bằng đúng vai trò, thử duyệt bằng sai vai trò.

**Acceptance Scenarios**:

1. **Given** ngày cần đã qua, hạng mục trùng trong BOQ hiện hành, hoặc dòng BOQ có khối lượng từ 0 trở xuống, **When** lưu, **Then** server từ chối.
2. **Given** giá trị yêu cầu không vượt hạn mức A, **When** Trình duyệt, **Then** PM của dự án duyệt và PM nhận thông báo. Vượt thì chỉ BGĐ duyệt, mọi thành viên BGĐ nhận thông báo.
3. **Given** MR trực tiếp mới hoặc đã được trả lại và A để trống, **When** người lập trình với hai người đủ điều kiện, **Then** máy chủ lưu nhánh Ban giám đốc và Chỉ huy trưởng kiểm tra trước (FR-010a).
4. **Given** đổi hạn mức A sau khi yêu cầu đã trình, **Then** người duyệt của yêu cầu đó không đổi vì hạn mức đã ghi vào yêu cầu lúc trình.
5. **Given** người yêu cầu, Cung ứng hoặc Admin, **When** duyệt yêu cầu vật tư, **Then** server từ chối.
6. **Given** người ngoài dự án, **Then** không thấy bản ghi.
7. **Given** Hủy, **Then** cần lý do và từ trạng thái chưa kết thúc.
8. **Given** yêu cầu có dòng BOQ chưa có đơn giá, **When** mở chi tiết, **Then** thấy số dòng chưa có giá, các dòng đó tính 0 vào giá trị yêu cầu và người duyệt theo hạn mức A không đổi (FR-047).
9. **Given** MR có tổng phần thực gửi bằng A, kể cả cả hai bằng 0, **When** người lập trình với hai người đủ điều kiện, **Then** máy chủ lưu nhánh PM của dự án và chỉ chuyển đến người đã chọn sau bước Chỉ huy trưởng (FR-010a).
10. **Given** MR có dòng chưa có giá và tổng các dòng có giá bằng hoặc dưới A, **When** người lập trình, **Then** máy chủ dùng nhánh PM và người duyệt thấy số dòng chưa có giá cạnh giá trị. Nếu tổng phần có giá vượt A hoặc A trống, máy chủ dùng nhánh Ban giám đốc. Phiếu toàn dòng chưa có giá có giá trị 0 và dùng cùng quy tắc (FR-047).
11. **Given** MR đã trình lúc A trống theo luồng cũ hoặc đã lưu nhánh và người đã chọn, **When** ADMIN đặt hoặc sửa A, **Then** MR tiếp tục ở nhánh đã lưu với người đã lưu. Khi người đó không còn đủ điều kiện, máy chủ từ chối chuyển bước hoặc quyết định. Thông báo hướng dẫn xử lý theo bước hiện tại như FR-010a.
12. **Given** luồng thiếu người được phân công trong dự án hoặc người đủ điều kiện ở một bước, **When** người lập mở danh sách hoặc gửi MR, **Then** thông báo nêu bước, phân công dự án và Luồng duyệt cần kiểm tra. Nếu gửi, máy chủ từ chối và giữ trạng thái cũ (FR-010a).

#### Kịch bản chấp nhận hợp đồng mua vào (FR-018a)

1. **Given** hợp đồng mua vào ở Nháp và A trống hoặc giá trị đổi sang VND vượt A, **When** người gửi chọn người và gửi xem xét, **Then** chuỗi mặc định đi từ kiểm tra Cung ứng tới Ban giám đốc. Nếu giá trị đổi sang VND bằng A, dùng luồng PM ở bước sau. Cấu hình ADMIN của nhánh tương ứng được dùng khi có.
2. **Given** một hợp đồng nhập bằng USD hoặc một hợp đồng đã lưu bằng VND từ trao thầu có VAT, **When** người gửi mở danh sách và gửi xem xét, **Then** máy chủ dùng cùng giá trị theo FR-018a để chọn chuỗi. Hợp đồng từ trao thầu giữ giá trị đã lưu bằng VND.
3. **Given** bước đã cấu hình thiếu ứng viên, **When** người gửi thử gửi xem xét, **Then** máy chủ giữ hợp đồng ở Nháp và nêu bước cần kiểm tra. **Given** người đã chọn mất điều kiện, **When** người đó quyết định, **Then** máy chủ từ chối. Người có quyền rút về Nháp và chọn lại khi gửi lại.
4. **Given** hợp đồng đang xem xét, **When** ADMIN đổi A, **Then** chuỗi và những người đã lưu giữ nguyên. Khi hợp đồng về Nháp và gửi lại, máy chủ đọc A và chuỗi hiện hành.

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
**Independent Test**: bằng tài khoản Cung ứng, upload BOQ dự thầu có nhiều sheet trong nhóm công việc và xem trước các dòng; bằng tài khoản Sales, áp dụng BOQ đó vào báo giá rồi xem ở trang Báo giá và trang Dự án; mở trang chi tiết BOQ ở màn hình 1440px và 390px; đổi qua từng sub-tab; mở thêm BOQ hợp đồng có thêm dòng từ VO và một BOQ chỉ có một sheet.
**Acceptance Scenarios**:
1. **Given** các dòng của BOQ thuộc từ hai nhóm trở lên (mỗi tên sheet khác nhau là một nhóm, dòng không ghi tên sheet là nhóm Khác), **When** mở trang chi tiết, **Then** hiện một sub-tab mỗi sheet theo thứ tự sheet của revision, rồi tab Khác nếu có, rồi tab Tất cả; trang mở sẵn ở tab sheet đầu tiên có dòng.
2. **Given** một sub-tab đang chọn, **When** xem, **Then** bảng chỉ có dòng của nhóm đó, kèm số hạng mục, số dòng thiếu đơn giá và tổng tiền tính từ chính các dòng đó. Nhãn mỗi tab cho thấy số dòng thiếu đơn giá bằng chữ (không chỉ bằng màu), để thấy sheet nào thiếu mà không phải mở từng tab.
3. **Given** các dòng chỉ thuộc một nhóm (một sheet, hoặc không dòng nào ghi tên sheet, như nhập tay hoặc mẫu chỉ lưu file), **When** mở trang, **Then** không hiện sub-tab và bảng dòng như hiện nay.
4. **Given** tab Tất cả, **When** chọn, **Then** hiện mọi dòng của revision theo thứ tự hiện có, và tổng ở đầu trang vẫn là tổng của revision.
5. **Given** nhiều sheet hoặc màn hình 390px, **When** xem, **Then** dải sub-tab cuộn ngang được, tab đang chọn luôn nhìn thấy, và không vỡ bố cục.
6. **Given** bảng của một tab dài ở màn hình rộng, **When** cuộn, **Then** bảng cuộn trong khung riêng với tiêu đề cột cố định, không kéo cả trang. Ở 390px các dòng hiện dạng thẻ cuộn cùng trang.
7. **Given** BOQ hợp đồng từ R2 trở đi tạo từ một VO, **When** mở, **Then** các sheet của file được giữ, và các dòng do VO thêm hiện ở tab mang mã VO, xếp sau các sheet của file.
8. **Given** BOQ đã chia tab, **When** xem phần đầu trang, **Then** tên file gốc và nút tải file vẫn còn, và tóm tắt từng sheet nằm ở các tab, không lặp lại thành một lưới thẻ riêng.
9. **Given** gói giá đầu vào có BOQ vừa upload, **When** mở gói, **Then** phiên bản mới nhất hiện sẵn các dòng theo sheet dưới các nút trình và duyệt; phiên bản chỉ lưu file chỉ có nút tải file.
10. **Given** file có sheet chưa có hạng mục, **When** xem các dòng, **Then** sheet đó vẫn có tab, ghi 0 dòng và tổng là dấu gạch; trang mở sẵn ở sheet đầu tiên có dòng.
11. **Given** báo giá BOQ chép từ BOQ nhiều sheet, **When** Sales mở trang Báo giá hoặc mục Báo giá ở trang Dự án, **Then** các dòng chia theo sheet như trang BOQ, dòng thiếu giá ghi "Chưa có đơn giá".

### User Story 11 - Mức trần BOQ cho hợp đồng cung ứng và thầu phụ (Priority: P1)
BOQ của hợp đồng đã ký (chính là BOQ thực hiện đã duyệt, không có loại BOQ mới) là căn cứ của dự án. Khi Cung ứng gửi duyệt một hợp đồng mua vào loại cung ứng hoặc thầu phụ, hoặc khi trao thầu RFQ, hệ thống so từng dòng hợp đồng với BOQ: đơn giá thỏa thuận không vượt đơn giá ngân sách, và khối lượng cộng dồn trên mọi hợp đồng cung ứng, thầu phụ của dự án (trừ hợp đồng đã hủy) không vượt khối lượng BOQ. ADMIN chọn vượt mức trần thì cảnh báo hay chặn.

**Why this priority**: anh Nguyên (họp 12/12/2026) nhấn mạnh BOQ hợp đồng kiểm soát khối lượng, chi phí và tiến độ; Cung ứng, CM và Tài chính duyệt hợp đồng thầu phụ phải so với đơn giá và khối lượng trong BOQ như mức trần. Hiện hệ thống chỉ bắt dòng hợp đồng tham chiếu BOQ đang duyệt, không so số.
**Independent Test**: dự án có BOQ hợp đồng đã duyệt; bằng tài khoản Cung ứng tạo hợp đồng thầu phụ Nháp có một dòng vượt đơn giá và một dòng vượt khối lượng; mở trang hợp đồng, xem khối Mức trần BOQ, gửi duyệt ở cả hai chế độ do ADMIN chọn; sau đó sửa về trong mức trần rồi gửi duyệt lại.
**Acceptance Scenarios**:
1. **Given** hợp đồng cung ứng hoặc thầu phụ Nháp có dòng với đơn giá thỏa thuận lớn hơn đơn giá ngân sách của dòng BOQ, **When** mở trang hợp đồng, **Then** khối Mức trần BOQ liệt kê dòng đó với mã hạng mục, đơn giá thỏa thuận và đơn giá ngân sách.
2. **Given** tổng khối lượng của một dòng BOQ trên hợp đồng này cộng các hợp đồng cung ứng, thầu phụ khác của dự án (trừ đã hủy) lớn hơn khối lượng BOQ, **When** mở trang hợp đồng, **Then** khối Mức trần BOQ nêu khối lượng hợp đồng này, khối lượng đã ghi ở hợp đồng khác và khối lượng BOQ.
3. **Given** chế độ Cảnh báo (mặc định), **When** gửi duyệt hợp đồng có dòng vượt mức trần, **Then** vẫn gửi được; khối Mức trần BOQ vẫn hiện cho người gửi và người duyệt.
4. **Given** chế độ Chặn, **When** gửi duyệt hợp đồng có dòng vượt mức trần, **Then** server từ chối với mã `CONTRACT_BOQ_CEILING_EXCEEDED`, hợp đồng giữ nguyên Nháp, và trang hợp đồng hiện danh sách dòng vượt bằng ngôn ngữ của người dùng. Gửi lại được sau khi sửa dòng về trong mức trần.
5. **Given** ADMIN đổi chế độ ở Cài đặt, tab Giới hạn và duyệt, **When** có hợp đồng gửi duyệt kế tiếp, **Then** áp dụng chế độ mới ngay, không cần triển khai lại. Hợp đồng đã gửi duyệt giữ chế độ và kết quả đã ghi lúc gửi.
6. **Given** hợp đồng không có dòng, không gắn dự án, hoặc là hợp đồng bán ra, thiết kế, tư vấn, hoặc dự án chưa có BOQ hợp đồng có dòng, **When** gửi duyệt, **Then** không kiểm mức trần và không hiện khối Mức trần BOQ.
7. **Given** chế độ Chặn và một RFQ có dòng thắng thầu vượt mức trần, **When** trao thầu, **Then** server từ chối với mã `CONTRACT_BOQ_CEILING_EXCEEDED` và không tạo hợp đồng; người dùng chỉnh báo giá hoặc khối lượng rồi trao lại. Chế độ Cảnh báo cho trao thầu và hợp đồng tạo ra hiện khối Mức trần BOQ.
8. **Given** hợp đồng đã gửi duyệt, **When** người duyệt mở trang hợp đồng, **Then** khối Mức trần BOQ hiện chế độ và danh sách dòng vượt đã ghi lúc gửi duyệt, không tính lại.

### User Story 12 - Upload BOQ theo mẫu BMA của khách (Priority: P1)
Bên phát triển (tài khoản dungtran1109) gửi file mẫu `BMA_mau_hang_muc_muc_thi_cong.xlsx` ở bình luận ngày 17/12/2026 trên #643 và nói khi đẩy dữ liệu lên hệ thống, NICON sẽ bám theo các trường của file. Họp 12/12/2026 nói chị Kiều Lê sẽ gửi "mẫu BOQ/dự chi" có cột dự chi và khối lượng thực tế; file BMA không có cột khối lượng thực tế nhưng ba cột Dự trù là các cột dự chi, nên file này được coi là mẫu được hứa cho hạng mục, khối lượng, đơn giá và dự chi (quyết định 18/12/2026); khối lượng thực tế vẫn là Target riêng. File có 23 sheet: 19 sheet hạng mục công trình, 3 sheet VO (VO01 đến VO03) và 1 sheet GIẢM GIÁ. Mỗi sheet có hàng 1 là tiêu đề 18 cột (Chỉ mục, Mã số, Tên hạng mục, Đơn vị, Thương hiệu, Khối lượng, Đơn giá, Đơn giá vật liệu, Đơn giá nhân công, Thành tiền, Thành tiền vật liệu, Thành tiền nhân công, Dự trù vật liệu, Dự trù nhân công, Dự trù máy thi công, Mã công tác, Mô tả, Hạng mục là vật liệu). Cung ứng hoặc QS chọn mẫu này, upload file, xem trước những gì đọc được và lưu, để BOQ có dòng hạng mục dùng cho mức trần, yêu cầu vật tư và cảnh báo vượt BOQ.

**Why this priority**: chủ sở hữu đã chốt ngày 07/12/2026 rằng file ngoài sáu mẫu cố định chỉ được lưu file, không đọc dòng; vì vậy BOQ theo file BMA phải thành mẫu cố định thứ bảy thì mới kiểm soát được khối lượng và chi phí (#643).
**Independent Test**: bằng tài khoản QS trong đội dự án, upload file BMA mẫu ở trang Dự án; xem bước xem trước; lưu; mở trang chi tiết BOQ ở 1440px và 390px; đổi sub-tab; mở phần chi tiết của một dòng.
**Acceptance Scenarios**:
1. **Given** file BMA mẫu (23 sheet), **When** QS chọn mẫu BMA và upload, **Then** bước xem trước nêu số sheet đọc được, số hạng mục, tổng tiền, số hạng mục chưa có đơn giá và tên từng sheet, bằng chữ dễ hiểu; sheet nào không đọc được thì nêu tên và lý do.
2. **Given** bước xem trước có cảnh báo (khối lượng âm, khối lượng bằng 0, thành tiền lệch, mã trùng, dòng thiếu Chỉ mục), **When** QS xem, **Then** mỗi cảnh báo nêu đúng sheet và ô, không chặn upload, và QS phải tích xác nhận đã đọc thì mới lưu được (như US7). Hạng mục chưa có đơn giá được đếm ở phần tóm tắt, không có cảnh báo riêng cho từng dòng. Thành tiền vật liệu và nhân công không bị so với Thành tiền. Khi file có hơn ba sheet, bước xem trước nêu tổng của cả file trước và chỉ liệt kê từng sheet khi QS mở danh sách.
3. **Given** BOQ BMA đã lưu, **When** mở trang chi tiết, **Then** các cột chính (Chỉ mục, Tên, Đơn vị, Khối lượng, Đơn giá, Thành tiền) hiện trong bảng; Thương hiệu, đơn giá và thành tiền vật liệu, nhân công, dự trù, mã công tác, mô tả, cờ vật liệu nằm trong phần chi tiết của từng dòng, mặc định đóng.
4. **Given** dòng không có Đơn vị và không có số liệu nào (Khối lượng, Đơn giá, Thành tiền đều trống hoặc 0), **When** đọc, **Then** là dòng nhóm, không phải hạng mục, và tên nhóm gắn cho các hạng mục bên dưới. Dòng không có Đơn vị nhưng có Khối lượng và Đơn giá vẫn là hạng mục (kèm cảnh báo); dòng không có Đơn vị chỉ có một số liệu không đọc được và được nêu.
5. **Given** file BMA đã xoá cột, sheet hoặc dòng, **When** upload, **Then** áp dụng FR-004a như sáu mẫu cũ.
6. **Given** BOQ BMA đã duyệt làm BOQ hợp đồng, **When** lập yêu cầu vật tư, RFQ hoặc hợp đồng mua vào, **Then** các dòng có khối lượng lớn hơn 0 là căn cứ chọn dòng, cảnh báo vượt BOQ và mức trần (US11); dòng có khối lượng 0 hoặc âm không hiện trong danh sách chọn. Dòng chưa có giá chỉ kiểm khối lượng (FR-045).
7. **Given** BOQ BMA ở Nháp còn dòng chưa có đơn giá, **When** người gửi bấm Gửi duyệt, **Then** hộp xác nhận nêu số dòng chưa có giá và nút gửi chỉ bấm được sau khi tích xác nhận; server từ chối lần gửi không có xác nhận bằng `unpricedNotAcknowledged` và BOQ ở lại Nháp; BOQ của sáu mẫu cũ hoặc Mẫu BOQ khác vẫn bị chặn bằng `missingPrices` dù có tích; người duyệt thấy một câu nêu số dòng chưa có giá.

### User Story 13 - So sánh khối lượng đã làm với BOQ hợp đồng (Priority: P1, Implemented, #741)

QS công trường, Phòng CM và người xem BOQ cần biết từng hạng mục đã làm bao nhiêu so với hợp đồng.

**Independent Test**: Dự án có BOQ hợp đồng và đợt QS đã duyệt; mở "So sánh BOQ" bằng tài khoản QS công trường.

**Acceptance Scenarios**:

1. **Given** dòng 1,000 m³ và đợt đã duyệt ghi 500 m³ trong tháng 11, **When** xem tháng 11 rồi tháng 12, **Then** cả hai tháng hiện lũy kế 500 và 50%, tháng 12 hiện trong tháng bằng 0.
2. **Given** BOQ 500 và đợt đã duyệt ghi 500, chờ VO 100, **When** xem, **Then** 100% kèm chữ "Vượt BOQ, chờ VO", số 100 không cộng vào đã làm.
3. **Given** VO giảm đã duyệt 200 và VO tăng nội bộ 50 trên dòng 1,000, **When** xem, **Then** gốc 1,000, hiện hành 800, VO tăng chưa được tính 50.
4. **Given** chưa có đợt duyệt, **When** xem, **Then** các dòng hiện "Chưa có số liệu" và không có tỷ lệ tổng.
5. **Given** người không xem được Dự án, **When** gọi API, **Then** bị từ chối; người không có `proc.boq.view` không nhận số tiền.

### User Story 14 - Kế hoạch khối lượng của Phòng CM theo tháng (Priority: P1, Implemented, #741)

Phòng CM nhập khối lượng dự kiến làm trong từng tháng cho từng dòng BOQ hợp đồng, PM của dự án duyệt, và mọi người xem dự án thấy gốc, kế hoạch, thực tế theo tháng.

**Independent Test**: Dự án có BOQ hợp đồng, một đợt QS đã duyệt và một PM; người có quyền lập kế hoạch nhập số, gửi duyệt; PM duyệt; mở "So sánh BOQ".

**Acceptance Scenarios**:

1. **Given** dòng 1,000 m³, kế hoạch đã công bố ghi 600 m³ cho tháng 11 và đợt QS đã duyệt ghi 500 m³ trong tháng 11, **When** xem tháng 11, **Then** kế hoạch 60%, thực tế 50%, chậm 10 điểm.
2. **Given** dự án chưa có kế hoạch công bố, **When** xem, **Then** cột kế hoạch hiện "Chưa có số liệu", không hiện 0%.
3. **Given** bản 1 đã công bố, **When** người lập sửa tháng sau và gửi duyệt kèm lý do, **Then** bản 1 giữ nguyên và vẫn được dùng cho đến khi PM duyệt bản 2.
4. **Given** bản 1 đã công bố, **When** sửa một tháng trước tháng hiện tại, **Then** server từ chối.
5. **Given** dòng 1,000 m³, **When** gửi duyệt kế hoạch cộng lại 1,100 m³ có số ở tháng còn sửa được, **Then** server từ chối và nêu mã hạng mục; bản nháp vẫn lưu được.
6. **Given** PM của dự án, **When** lưu hoặc gửi kế hoạch của dự án đó, **Then** server từ chối; **Given** người khác đã gửi, **When** PM duyệt, **Then** bản được công bố.
7. **Given** BCH (quyền xem QS, không có quyền lập kế hoạch), **When** gọi API lưu kế hoạch, **Then** bị từ chối; người không xem được Dự án nhận "không tìm thấy"; người không có `proc.boq.view` không nhận số tiền.

### User Story 15 - Dự chi của dự án (Priority: P1, Implemented, #951)

Cung ứng, Phòng CM và PM mở một dự án và thấy từng hạng mục được mua bao nhiêu so với BOQ hợp đồng.

**Independent Test**: Dự án có BOQ hợp đồng đã duyệt, một VO nội bộ đã duyệt, một hợp đồng cung ứng đã ký và một hợp đồng nháp; mở màn Dự chi bằng tài khoản Cung ứng.

**Acceptance Scenarios**:

1. **Given** dòng BOQ 100 tấn thép, hợp đồng đã ký 60 tấn và hợp đồng nháp 20 tấn, **When** mở Dự chi, **Then** đã mua 60, đang làm hợp đồng 20, tỷ lệ 60%.
2. **Given** VO nội bộ đã duyệt tăng 10 tấn, **When** mở Dự chi, **Then** Dự chi hiện hành là 110 tấn, phần chủ đầu tư chưa xác nhận ghi 10 tấn, Dự chi gốc vẫn 100 tấn.
3. **Given** hợp đồng đã quyết toán ký 60 tấn và giao 50 tấn, **Then** đã mua là 50.
4. **Given** mã đã mua không có trong BOQ, **Then** dòng nằm ở nhóm Ngoài Dự chi và không có tỷ lệ.
5. **Given** người không có `proc.contract-lines.view`, **Then** không nhận chi phí dự kiến và tiền của hợp đồng chưa phân bổ; **Given** người không có `crm.contracts.view`, **Then** không nhận số hợp đồng và tên nhà cung cấp.
6. **Given** dự án chưa ký hợp đồng bán ra, **Then** màn hình nói còn thiếu hợp đồng đã ký, không hiện bảng rỗng không lời giải thích.
7. **Given** người không xem được dự án, **When** gọi API, **Then** nhận "không tìm thấy".
8. **Given** Dự chi của một mã bị VO giảm về 0 và đã mua 5, **Then** dòng được cảnh báo và hiện khi lọc "chỉ hiện mục vượt".
9. **Given** dự án đã ký hợp đồng bán ra nhưng BOQ hợp đồng chưa duyệt, hoặc BOQ theo Mẫu BOQ khác, **Then** màn hình nói đúng phần còn thiếu.
10. **Given** BOQ được tải lại với khối lượng khác sau khi bản gốc đã chốt, **Then** màn hình báo hạn mức yêu cầu vật tư đang khác Dự chi; người có `construction.variation-orders.view` được dẫn tới trang Phát sinh.
11. **Given** người không có `proc.contract-lines.view`, **When** xuất Excel, **Then** file không có cột chi phí dự kiến và lần xuất có trong nhật ký.
12. **Given** cùng một dự án, **Then** tiền Dự chi hiện hành và chi phí dự kiến bằng số ở báo cáo chi phí của Tài chính.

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
- BOQ upload ở nhóm giá đầu vào không gửi duyệt hay duyệt được từ Quản lý cung ứng. Quản lý cung ứng không có nút upload.
- Tệp bỏ dở của nhà cung cấp tự hết hạn sau 24 giờ. Tệp lỗi giữ lại để thử lại.
- Nhà cung cấp cần giữ cho báo cáo lịch sử chuyển ngừng hoạt động, không xóa.
- Hợp đồng đầu vào chọn nhà cung cấp đúng loại: Nhà cung cấp hoặc Cả hai cho cung cấp, Thầu phụ hoặc Cả hai cho thầu phụ.
- BOQ preliminary Quote BOQ, Tender Estimate, design quantity takeoff, Execution BOQ và Final BOQ là các loại khác nhau. Không đẩy workbook từ loại này sang loại khác theo tên module, tên file hay nhãn sheet.
- Trao thầu thiếu số báo giá tối thiểu mà người trao thầu không có tài liệu nào để chọn: màn hình nói cần tài liệu nhóm Cung ứng của dự án, đã tải lên và chưa gắn vào RFQ khác, và nói ai có thể tải lên.
- Với số báo giá tối thiểu là 3, RFQ có 3 báo giá còn hiệu lực. Một nhà cung cấp rút báo giá khi RFQ còn Đã phát hành thì còn 2, cần giải trình. Sau đó số này còn giảm khi báo giá hết hạn hoặc nhà cung cấp bị ngừng hay bỏ duyệt.
- Hai người trao thầu cùng lúc: kiểm soát đồng thời của RFQ giữ nguyên, một lần trao thầu thắng.
- Máy: hai người cùng điều chuyển một máy, hoặc cùng xác nhận một phiếu, cùng lúc: kiểm soát đồng thời giữ lại một lần, lần kia nhận lỗi xung đột và tải lại.
- Người được chọn xác nhận mất quyền xác nhận hoặc ngừng hoạt động trước khi xác nhận: server từ chối lúc xác nhận; người lập hủy phiếu và chọn người khác.
- Nơi nhận là dự án đã hoàn thành hoặc đã hủy: không chọn được. Máy đang ở dự án sau đó hoàn thành vẫn ở đó cho tới khi có phiếu điều chuyển.
- Phiếu hiệu chuẩn chỉ lập được cho thiết bị trắc đạc. Máy không có chu kỳ không có hạn và không nhận nhắc.
- Đổi hạn của máy sang ngày chưa nhắc mở lại nhắc cho hạn mới; ngày đã nhắc không nhắc lại. Đổi riêng chu kỳ có hiệu lực từ lần ghi xong kế tiếp.

- Tên sheet khớp đúng từng ký tự, không bỏ qua chữ hoa thường; mỗi tên khác nhau là một tab. Dòng không ghi tên sheet chỉ hiện ở tab Khác và tab Tất cả.
- Sheet có trong danh sách sheet của revision nhưng không có dòng nào: không có tab riêng, và vẫn nằm trong tổng của revision.
- Đổi sub-tab chỉ đổi cách xem: không gọi thêm API, không đổi dữ liệu, không đổi quyền xem hay duyệt. Khi mở revision khác, tab về sheet đầu tiên.
- Mức trần BOQ: dòng BOQ chưa có đơn giá (`priceMissing`) không có mức trần đơn giá; chỉ kiểm khối lượng. Đơn giá bằng đúng đơn giá ngân sách và khối lượng cộng dồn bằng đúng khối lượng BOQ là trong mức trần.
- Mức trần BOQ ghép dòng hợp đồng với dòng BOQ theo mã hạng mục. Khối lượng đã ghi ở mọi phiên bản BOQ của dự án (không phân biệt trạng thái phiên bản) được cộng theo mã hạng mục, nên đổi phiên bản BOQ (ví dụ sau một VO) không đặt lại mức trần. Khối lượng và đơn giá ngân sách so lấy từ phiên bản hiện hành.
- Mức trần BOQ chỉ kiểm lúc gửi duyệt và lúc trao thầu RFQ. Sửa hay thêm dòng hợp đồng Nháp không bị chặn. Hợp đồng đã gửi duyệt hoặc đã duyệt không bị kiểm lại.
- Đơn giá ngân sách của BOQ tính bằng USD được đổi sang VND theo tỷ giá USD/VND của ADMIN trước khi so với đơn giá thỏa thuận (VND), giống cách hạn mức A đổi tiền.
- Hợp đồng sinh ra từ trao thầu RFQ không sửa được dòng, nên chế độ Chặn kiểm ở bước trao thầu chứ không đợi gửi duyệt.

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

### Session 2026-12-17 (#643)
- Q: BOQ của hợp đồng đã ký có phải một loại BOQ khác với BOQ thực hiện đã duyệt không? → A: Không, cùng một loại. Không thêm loại BOQ mới; chỉ nối BOQ đó sang hợp đồng cung ứng, thầu phụ.
- Q: Vượt mức trần khi duyệt hợp đồng cung ứng hoặc thầu phụ thì chặn cứng hay cảnh báo? → A: ADMIN cấu hình được cả hai; mặc định Cảnh báo.
- Q: Khối lượng vượt mức trần tính theo hợp đồng hay cộng dồn? → A: Cộng dồn trên mọi hợp đồng cung ứng, thầu phụ của dự án, trừ hợp đồng đã hủy. Đơn giá so với đơn giá ngân sách của dòng BOQ.
- Q: BOQ có phiên bản mới thì khối lượng cộng dồn tính thế nào? → A: Gộp theo mã hạng mục trên mọi phiên bản BOQ đã duyệt của dự án; mức trần lấy khối lượng và đơn giá của phiên bản hiện hành.
- Q: BOQ tính bằng USD thì so đơn giá thế nào? → A: Đổi đơn giá ngân sách sang VND theo tỷ giá USD/VND ADMIN đã cấu hình.
- Q: Hợp đồng từ trao thầu RFQ không sửa được dòng thì Chặn xử lý thế nào? → A: Chặn ngay lúc trao thầu RFQ.
- Phạm vi phần này của #643: chỉ mức trần. Phần "% khối lượng đã nghiệm thu" và dashboard tiến độ dự án của #644 nằm ở `specs/001-projects/spec.md` (FR-064 đến FR-071), chỉ để xem, không tính chậm hay cảnh báo. BOQ theo mẫu chủ đầu tư chờ mẫu BOQ của NICON, giữ **Target** ở "Yêu cầu khách hàng chưa giao".

### Session 2026-12-15 (#658 B8)

- Q: Ký hợp đồng bán ra có tự chuyển BOQ dự thầu thành BOQ hợp đồng không? → A: Có, trong cùng lần lưu với việc ký, nếu dự án có BOQ dự thầu đã duyệt mới nhất và chưa có BOQ hợp đồng (chủ sở hữu, 15/12/2026).
- Q: Dự án chưa có BOQ dự thầu đã duyệt lúc ký, hoặc BOQ được duyệt sau khi ký? → A: Vẫn ký được, không chuyển; người có quyền bấm chuyển tay sau.
- Q: Nút Chuyển thành BOQ hợp đồng còn không? → A: Còn, làm đường dự phòng, cùng quyền như hiện nay.
- Q: Ai được ghi nhận và cần quyền gì? → A: Người chuyển hợp đồng sang Đã ký; quyền ký là đủ, không thêm quyền.

### Session 2026-12-23 (#741)

Quyết định ủy quyền (NICON đã ủy quyền).

- Q: Khối lượng thực tế lấy từ đâu? → A: Đợt QS hướng chủ đầu tư được PM duyệt: QS công trường ghi, Phòng CM kiểm, PM duyệt (#882). Không có chỗ nhập khối lượng thứ hai.
- Q: So với khối lượng nào? → A: Khối lượng hợp đồng hiện hành theo cách tính của 005 FR-025, kèm số gốc. VO nội bộ hoặc chưa được chủ đầu tư xác nhận không vào mẫu số vì khối lượng đó không bao giờ vào được đợt QS.
- Q: Khối lượng chờ VO có cộng vào đã làm không? → A: Không, vì sau khi VO được xác nhận QS gửi khối lượng đó trong đợt mới còn đợt cũ vẫn giữ số chờ; cộng cả hai sẽ đếm hai lần.
- Q: Chia bảng theo hợp đồng thế nào? → A: Chỉ tách khi từ hai hợp đồng có BOQ riêng; mỗi bảng chỉ tính dữ liệu của hợp đồng đó, đợt của hợp đồng không có BOQ riêng được báo số lượng và không tính.
- Q: Phương án đã loại? → A: Chia đợt QS theo số ngày qua nhiều tháng (không có số đo theo ngày); tính tổng theo trung bình không trọng số (không cộng được đơn vị khác nhau, dòng nhỏ lấn dòng lớn).
- Rủi ro còn lại: số thực tế trễ hơn công trường vì chờ đợt QS qua Phòng CM kiểm và PM duyệt; đợt cũ trước #743 có thể khác đơn vị và hiện thành "Không có trong BOQ"; số ghi chờ VO không tự giảm khi đã gửi lại.
- Q: "Giá trị" là tiền đã chi hay giá trị công việc đã làm? → A: Giá trị công việc đã được duyệt. Chi phí thực tế chờ sổ chi phí (007 FR-013).

### Session 2026-12-23 (#741, kế hoạch khối lượng)

Quyết định ủy quyền (NICON đã ủy quyền).

- Q: Ai lập kế hoạch? → A: Người có quyền `construction.qs.plan.manage` (mặc định Phòng CM: PM và Trưởng bộ phận thi công). BCH không sửa. Nguồn: hiến pháp Module 4, tiêu chí 2 của #741.
- Q: Ai mở lại hoặc đổi kế hoạch đã công bố? → A: Không ai mở lại. Đổi là bản mới, có lý do, PM của dự án duyệt mới công bố; người lập và người gửi không được là PM duyệt. Nguồn: `Gop_y_lap_trinh_v2` mục 11 ("Đổi baseline phải có lý do và PM duyệt"), họp 31/10/2026 ("Bản đã duyệt được phát hành"), 005 FR-004 và FR-063. Nguồn nói về tiến độ; áp sang khối lượng là suy rộng.
- Q: Có điền sẵn kế hoạch từ cột Dự trù của mẫu BMA không? → A: Không. Ba cột Dự trù vật liệu, nhân công, máy thi công là số không đơn vị của dự chi (FR-044, họp 12/12/2026), không phải khối lượng của dòng; file mẫu để trống cả ba. Bản mới chép số của bản đang công bố; bản đầu để trống và hiện khối lượng còn lại để tham khảo.
- Q: Nhập theo tháng hay lũy kế? → A: Nhập khối lượng làm trong từng tháng; tỷ lệ kế hoạch là lũy kế đến hết tháng trên khối lượng hiện hành. Nguồn: FR-051 (thực tế có "trong tháng" và "lũy kế"), cách tính earned value (https://en.wikipedia.org/wiki/Earned_value).
- Q: Bản mới có sửa được tháng đã qua không? → A: Không. Chỉ bản đầu được có tháng đã qua. Nguồn: `Gop_y_lap_trinh_v2` mục 11; thay đổi hồi tố bị hạn chế theo EIA-748 guideline 30 (https://www.irs.gov/pub/irs-procure/tj-attachment13-evmguidev2.0.pdf, trang 19).
- Q: Kế hoạch cộng lại vượt khối lượng hiện hành? → A: Bản nháp lưu được và có cảnh báo; không gửi và không duyệt được khi tháng còn sửa được làm tổng vượt. Nếu riêng tháng đã khóa đã vượt (sau VO giảm) thì gửi được khi các tháng còn lại để trống. Tổng nhỏ hơn khối lượng hiện hành được phép và hiện "Chưa lập đủ".
- Q: Phần kế hoạch chưa làm của tháng đã khóa có lập lại vào tháng sau không? → A: Không. Kế hoạch giữ đúng mốc đã công bố và phần chưa làm hiện thành độ chậm; lập lại sẽ làm tổng vượt khối lượng hiện hành nên server từ chối và nói rõ lý do này. Khối lượng phát sinh thêm cần VO. Nguồn: `Gop_y_lap_trinh_v2` mục 11 (baseline khóa, thực tế so với baseline), họp 31/10/2026 (so sánh ba bản). Nguồn nói về tiến độ; áp sang khối lượng là suy rộng.
- Q: Duyệt kế hoạch có gửi email không? → A: Có. Nguồn: họp 12/12/2026 mục 4 ("Mỗi bước duyệt đều gửi email"), PRD v2 (thông báo qua app và email khi chờ duyệt, bị trả lại), 002 FR-036.
- Q: Dòng không có kế hoạch? → A: Hiện "Chưa lập kế hoạch", không vào tổng kế hoạch và độ lệch; màn hình đếm số dòng này. Độ lệch chỉ tính trên các dòng có kế hoạch; dòng đó chưa có đợt duyệt tính là chưa làm. Tỷ lệ thực tế của toàn BOQ (FR-050) vẫn hiện bên cạnh. Nguồn: 001 FR-066 ("Chưa liên kết" không vào tổng).
- Q: Trước tháng đầu và sau tháng cuối có kế hoạch? → A: Trước là 0%, sau giữ nguyên tổng đã lập.
- Q: Giá trị tính theo giá nào? → A: Gốc, kế hoạch và thực tế cùng nhân đơn giá BOQ để so được; số "Giá trị đã được duyệt (QS)" theo giá hợp đồng vẫn hiện riêng.
- Người duyệt cố định là PM của Dự án là ngoại lệ của Principle X (ADMIN không chọn vai duyệt), theo tiền lệ tiến độ gốc 005 FR-004 và FR-060.
- Rủi ro còn lại: khóa tháng đã qua cũng chặn sửa một kế hoạch cũ ghi sai (chấp nhận, để giữ lịch sử đối chiếu); VO đổi mẫu số nên tỷ lệ kế hoạch tháng cũ đổi theo (số đầu vào vẫn lưu nên tính lại được); bản đầu lập muộn có thể được viết cho khớp thực tế (tháng đã qua được ghi "Lập sau").

### Session 2026-12-30 (#951, Dự chi)

Quyết định theo ủy quyền (Opus 5.6). Góp ý NICON là `docs/Nicon/MoMs/2026-12-30/Phan_hoi_web_Nicon_30-12-2026.md`, B17, B18, B24.

- Q: Dự chi có phải hồ sơ mới cần tạo và duyệt không? → A: Không. Đó là BOQ hợp đồng đã duyệt cộng VO. Một hồ sơ riêng sẽ chép lại BOQ rồi lệch dần khỏi nó, và thêm một bước duyệt cho số đã được duyệt.
- Q: VO nội bộ và VO chủ đầu tư chưa xác nhận có vào Dự chi không? → A: Có, và hiện riêng phần chưa xác nhận. Công trường vẫn phải mua cho phần đó; bỏ ra thì mọi lần mua đúng đều bị báo vượt.
- Q: Có đơn giá dự chi riêng không? → A: Không. Một cột giá riêng cần người nhập cho từng dòng mà NICON chưa giao ai. Giữ đơn giá BOQ hợp đồng, màn hình ghi đây chưa phải giá vốn. Ba cột Dự trù của mẫu BMA (FR-044) không dùng ở đây vì không có đơn vị tiền hay khối lượng và file mẫu để trống.
- Q: Cảnh báo hay chặn? → A: Chỉ cảnh báo. Việc chặn đã có ở FR-019 (yêu cầu vật tư) và FR-033 đến FR-038 (hợp đồng), chặn thêm ở màn xem thì không có thao tác nào để chặn.
- Q: Có cấp thêm quyền xem tiền cho Phòng CM không? → A: Không đổi quyền mặc định. Cảnh báo theo khối lượng đủ cho việc theo dõi; ADMIN cấp `proc.contract-lines.view` khi muốn Phòng CM thấy tiền.

Giới hạn đã biết:

- Một mã có cả hợp đồng cung ứng và thầu phụ có thể được đếm hai lần; màn hình ghi chú dòng đó.
- Dự án có hai hợp đồng bán ra có BOQ riêng: Dự chi cộng cả hai, còn yêu cầu vật tư chỉ theo phiên bản duyệt mới nhất.
- Báo giá chép dòng và giá của BOQ, nên đơn giá BOQ có thể là giá bán. Lãi lỗ xem ở báo cáo của Tài chính (007).
- Hàng trả lại nhà cung cấp chỉ giảm số đã mua khi phiếu nhập được đảo.
- Hợp đồng nháp không vào tỷ lệ, nên dòng sắp vượt khi ký chưa bị cảnh báo; số đang làm hợp đồng vẫn hiện bên cạnh.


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
  - Dòng hạng mục thêm vào giữa các dòng của mẫu được đọc như mọi dòng hạng mục (họp 12/12/2026, issue #641). Dòng thêm MUST có STT là số nguyên như dòng của mẫu, hoặc STT dạng 1.1 kèm đơn vị tính ([#867 mục 10](https://github.com/daonguyen1610/Nihome31042025/issues/867), họp 12/12/2026; dòng đánh số 1.1 không có đơn vị vẫn là tiêu đề) và tổng sheet của file MUST cộng cả dòng đó; nếu không, lỗi tổng lệch chặn upload như trước. Có test (`Parse_ItemRowAddedBetweenTemplateRows_IsReadAndCountedInTheTotal`). `Implemented` (Quyết định ủy quyền 28/12/2026): cột người dùng tự thêm không được đọc và không chặn upload; bản xem trước MUST nêu tên cột thừa, nói rõ dữ liệu cột đó không được lưu và chỉ sang Mẫu BOQ khác; tệp gốc vẫn giữ.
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
- **FR-006** (Implemented): Báo giá nhà cung cấp MUST giữ tiền tệ, tỷ giá nhập tay sang VND, cước, chiết khấu, VAT, lịch sử sửa và có trạng thái Nháp, Chờ duyệt, Đã duyệt, Từ chối. Báo giá của nhà cung cấp và thầu phụ còn hiệu lực đến hết ngày ghi ở hạn hiệu lực (24:00 theo múi giờ cài đặt), từ ngày hôm sau là hết hạn. Quy tắc áp dụng cho báo giá đầu vào và báo giá RFQ; hạn hiệu lực của báo giá RFQ MUST không trước ngày hết hạn nộp của RFQ, còn hạn nộp của RFQ vẫn là ngày và giờ Ngày hết hiệu lực không tự kéo dài khi rơi vào cuối tuần hoặc ngày lễ, và không có số ngày hiệu lực tối thiểu sau hạn nộp RFQ (chốt 28/12/2026 theo ủy quyền; căn cứ cho mốc 24:00: Bộ luật Dân sự 2015 Điều 148 khoản 1 và 6; hệ thống chủ ý chặt hơn khoản 5 về ngày nghỉ).
- **FR-007** (Implemented): RFQ MUST chỉ lấy dòng từ BOQ dự án đã duyệt; RFQ gắn gói thầu được lấy thêm bản BOQ dự thầu đã duyệt mới nhất để báo giá, nhưng MUST NOT trao thầu cho tới khi BOQ đó thành BOQ hợp đồng đã duyệt. RFQ MUST chỉ mời nhà cung cấp đang hoạt động và đã được duyệt (FR-054), và cổng báo giá nhà cung cấp MUST dùng đường dẫn có hạn.
- **FR-008** (Implemented): Điểm đánh giá nhà cung cấp MUST chỉ để tham khảo. Chọn bên điểm thấp hơn MUST có lý do. Trao thầu MUST chặn phân bổ thiếu hoặc vượt nhu cầu và MUST tạo hợp đồng đầu vào Nháp cho mỗi nhà cung cấp. Khi số nhà cung cấp có báo giá còn hiệu lực (chưa rút, chưa hết hạn; chỉ đếm bên được mời, đang hoạt động và đã được duyệt) ít hơn số tối thiểu (FR-008a), phương án chọn MUST có loại lý do, giải trình 3 đến 2,000 ký tự và 1 đến 20 tài liệu Cung ứng chưa gắn; server tự đếm, lý do này tách khỏi lý do chọn bên điểm thấp hơn. Cột mới `FewQuotesReasonType` và `FewQuotesExplanation` có migration `AddRfqFewQuotesJustification`; trao thầu cũ giữ nguyên lịch sử. Thông báo từ chối nêu số nhà cung cấp tính được, số cần có và việc cần làm tiếp, mã `RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED`. Tài liệu giải trình không hợp lệ (dự án khác, đã xóa, đã gắn RFQ khác hoặc trùng) trả `RFQ_DOCUMENTS_INVALID`; quá 20 tài liệu bị từ chối ngay khi nhận yêu cầu (400 kiểm tra dữ liệu, không có mã này). Lúc trình, nếu đã đủ số tối thiểu thì server bỏ qua ba trường này và không lưu. Giải trình đã trình kèm phương án thì được giữ và ghi lại khi duyệt, kể cả khi lúc đó đã đủ số tối thiểu. Mọi chữ mới của tính năng có đủ tiếng Việt, Anh, Trung, Nhật. Bản đánh giá được duyệt tự có PDF BB-10 (`008-documents-drive` FR-023b).
- **FR-008a** (Implemented, [#893](https://github.com/daonguyen1610/Nihome31042025/issues/893)): Số báo giá tối thiểu MUST là cài đặt ADMIN (Cài đặt), số nguyên từ 1 đến 20, giá trị ban đầu 3. Đặt 1 nghĩa là không lúc nào đòi giải trình, và màn hình Cài đặt nói rõ điều đó. Trang Cài đặt cần `system.settings.view` để xem và `system.settings.manage` để sửa. Người xem được RFQ chưa trao thầu thấy số đang áp dụng cho RFQ đó.
  - Chưa trình thì áp dụng số hiện hành. Lúc trình, phương án chốt số này như hạn mức A: đổi cài đặt sau đó không đổi phương án đang chờ, và màn hình, thông báo từ chối của phương án đó dùng số đã chốt. Phương án trình trước khi có cài đặt dùng 3. Lịch sử trao thầu đã lưu giữ nguyên.
  - Mỗi bước duyệt đếm lại báo giá còn hiệu lực. Nếu lúc duyệt còn ít hơn số đã chốt mà phương án không có giải trình thì máy chủ từ chối; người duyệt trả phương án, Cung ứng trình lại và lần trình mới dùng số hiện hành.
  - Loại lý do gồm: nhà cung cấp độc quyền, lý do khác, và "đã mời đủ nhưng không nhận đủ báo giá". Loại thứ ba chỉ chọn được khi số nhà cung cấp đã mời trên RFQ (mọi lời mời, kể cả bên đã ngừng sau đó) đạt số tối thiểu; chưa đạt thì form không cho chọn và nói lý do, máy chủ trả `RFQ_FEW_QUOTES_REASON_NOT_ALLOWED`. Cả ba loại vẫn cần giải trình và tài liệu.
  - Góp ý NICON: Bộ quy trình QT-09 bước 2 (dòng 272: hỏi giá ít nhất 3 nhà cung cấp trong danh sách được duyệt; độc quyền thì ghi lý do, kèm hồ sơ năng lực và giấy chứng nhận). Phần hồ sơ được điều chỉnh thành 1 đến 20 tài liệu Cung ứng, hệ thống không kiểm loại tài liệu.
  - Nguồn: [quy định mua sắm World Bank 9/2025](https://thedocs.worldbank.org/en/doc/c84273d1b230aeb2b0b8134de5dc8cd7-0290012025/original/Procurement-Regulations-7th-Edition-Sep-2025.pdf) phụ lục XII mục 5.1; [Đại học Duke](https://finance.duke.edu/accounting/gap/m200-101/) và [Đại học Brown](https://policy.brown.edu/policy/competitive-bid) (thiếu 3 báo giá thì kèm giải trình; Brown nhận lý do đã mời nhiều bên nhưng không đủ cạnh tranh); [Procore, trao thầu](https://support.procore.com/products/online/user-guide/project-level/bidding/tutorials/award-a-bid-and-convert-it-to-a-subcontract-or-purchase-order) (chỉ cần một hồ sơ chào, không chặn theo số lượng).
  - Quyết định (Opus 5.6, chủ sở hữu ủy quyền ngày 28/12/2026): giữ yêu cầu giải trình của NICON, để ADMIN đặt ngưỡng (nguyên tắc III), thêm loại lý do thứ ba. Không chọn: giữ cứng số 3 (trái nguyên tắc III), bỏ kiểm số lượng như Procore (mất kiểm soát QT-09), chặn hẳn khi thiếu (mua độc quyền sẽ không làm được). Giới hạn 1 đến 20 là chặn kỹ thuật.
- **FR-009** (Implemented): Yêu cầu vật tư MUST có trạng thái Nháp, Đã trình, Đã duyệt, Từ chối, Đáp ứng một phần, Đã đáp ứng, Đã huỷ. Hạn mức A MUST đọc từ **Cài đặt, Hạn mức duyệt yêu cầu vật tư (A)** và MUST ghi vào yêu cầu lúc trình (hiến pháp, Principle III).
- **FR-010** (Implemented): Giá trị yêu cầu MUST bằng khối lượng nhân đơn giá BOQ, cộng các dòng trước VAT. Người duyệt MUST là PM của dự án hoặc BGĐ. Yêu cầu vượt hạn mức A MUST chỉ người có quyền `approval.material-requests.over-limit` duyệt (mặc định BGĐ, `010-platform-admin-site` FR-024). Phiếu Nháp hoặc Trả lại hiện giá trị và cờ cấp BGĐ theo các dòng hiện tại và A hiện hành. Phiếu đã trình giữ giá trị đã lưu lúc trình.
- **FR-010a** (Implemented, [#867 mục 7](https://github.com/daonguyen1610/Nihome31042025/issues/867)). Khi trình mới hoặc trình lại MR trực tiếp, máy chủ MUST so tổng giá trị trước VAT của phần thực gửi với A. Hệ thống lấy tổng khối lượng từng dòng nhân đơn giá BOQ và so trực tiếp, theo cách tính hiện hành trong `ProcurementService.RequestedAmount`. Có A và giá trị bằng hoặc dưới A thì đi nhánh PM. A trống (kể cả chưa có dòng cài đặt) hoặc giá trị vượt A thì đi nhánh Ban giám đốc. Số 0 là hạn mức đã nhập. Máy chủ lưu giá trị, hạn mức, nhánh và người đã chọn. MR từ đề xuất qua Chỉ huy trưởng nhận nhánh và người đã lưu trên đề xuất. MR mới trình từ bước CM của phiếu cũ dùng A tại lúc trình MR và giữ cách xử lý theo nhóm đủ quyền của luồng cũ. MR đã trình giữ nhánh đã lưu, kể cả trường hợp cũ A trống. Nếu phiếu cũ không có người duyệt được lưu, dùng nhóm đủ quyền của nhánh đã lưu. Thông báo và email chờ duyệt MR chỉ gửi người còn đủ điều kiện quyết định bước đó theo cùng phép kiểm, gồm quyền xem phiếu và quyền vào dự án.

  Người lập MR trực tiếp hoặc đề xuất BCH chọn từng người trong danh sách do máy chủ lọc. Chỉ huy trưởng phải là người được phân công của dự án và có quyền xem, kiểm tra. Người duyệt chi phải có quyền xem, duyệt phiếu và truy cập dự án. Nhánh PM chọn PM của dự án. Nhánh Ban giám đốc chọn người có thêm quyền `approval.material-requests.over-limit`. Mỗi người được chọn phải đang hoạt động, thuộc vai trò hoặc nhóm cấu hình cho bước, khác người lập và người gửi. Hai bước chọn hai người khác nhau. Luồng cũ chưa có người được chọn dùng quy tắc người có quyền của nhóm theo nhánh MR. Nếu đã lưu người duyệt, máy chủ kiểm lại điều kiện ở lúc chuyển bước và lúc quyết định. Khi người đó mất điều kiện, giữ phiếu và người đã lưu. Khi còn ở bước Chỉ huy trưởng, trả hoặc rút phiếu để người lập chọn lại khi trình. Với MR đã sang bước duyệt chi, nhờ người có quyền khôi phục điều kiện duyệt hoặc hủy MR và lập lại theo luồng hiện hành. Nếu thiếu ứng viên, giữ nguyên phiếu và nêu tên bước, phân công dự án và cấu hình Luồng duyệt cần kiểm tra.

  Quyết định ủy quyền ngày 28/12/2026 dùng Ban giám đốc khi A trống. Đã loại phương án mặc định dùng PM. Nguồn gồm Góp ý v2 dòng 273, PRD v2 dòng 103 và 384, Bộ quy trình QT-05 bước 6 và `ProcurementService.cs:802–805`.

  **Đối chiếu nguồn ngoài cho A trống (FR-010a, FR-018a và `005-construction` FR-023b), ngày 28/12/2026. Kết luận: giữ.**

  - Tình huống: ADMIN chưa nhập A. Người lập trình MR 300 triệu đồng, đề xuất thuê máy 80 triệu đồng và hợp đồng mua vào 2 tỷ đồng. Cả ba đi nhánh Ban giám đốc.
  - Góp ý của NICON: PM duyệt đến A, Ban giám đốc duyệt khi vượt A (Góp ý v2 dòng 273, PRD v2 dòng 103 và 105, Bộ quy trình dòng 324 và 326). Giá trị A còn chờ chốt (Góp ý v2 dòng 280, PRD v2 dòng 384). Các dòng này không nói phải làm gì khi A trống.
  - Procore rẽ nhánh theo số tiền của hợp đồng, có nhánh khi điều kiện không đạt, và báo bước còn thiếu thông tin bắt buộc. Mẫu luồng đã sửa chỉ áp dụng cho luồng bắt đầu sau đó. Đây là căn cứ để lưu A và nhánh lúc trình. Tài liệu không nêu trường hợp hạn mức trống. [Procore, bước điều kiện theo số tiền](https://v2.support.procore.com/faq-what-are-the-different-types-of-steps-in-a-workflow), [Procore, hướng dẫn luồng duyệt](https://support.procore.com/products/online/user-guide/company-level/workflows/tutorials/workflows-user-guide), [Procore, chỉnh mẫu luồng duyệt](https://v2.support.procore.com/product-manuals/workflows-company/tutorials/edit-a-workflow-template)
  - Odoo có tùy chọn duyệt đơn mua từ một mức tiền. Khi tắt tùy chọn, đơn mua không qua bước duyệt thêm. [Odoo 13, duyệt đơn mua giá trị lớn](https://www.odoo.com/documentation/13.0/applications/inventory_and_mrp/purchase/purchases/rfq/approvals.html), [mã nguồn Odoo 19, hàm `_approval_allowed`](https://github.com/odoo/odoo/blob/19.0/addons/purchase/models/purchase_order.py). Không áp dụng cách này, vì ở đây ô trống nghĩa là chưa ai giao hạn mức cho PM.
  - Business Central chuyển báo cáo chi phí vượt hạn mức lên người có đủ thẩm quyền, cho phép người duyệt không giới hạn làm phương án dự phòng, và chặn gửi khi không tìm được người đủ thẩm quyền. [Business Central, đặt hạn mức duyệt](https://learn.microsoft.com/en-us/dynamics365/business-central/expense-management/expense-management-users-teams#set-approval-limits). FR-010a và FR-018a theo cách này: A trống thì lên cấp duyệt cao nhất, thiếu ứng viên thì chặn gửi và nêu bước thiếu.
  - Cảnh báo hay chặn: A trống không chặn gửi. Trang chi tiết MR hiện lý do "Chưa đặt hạn mức A". MR và đề xuất lưu giá trị, A lúc gửi (kể cả trống), nhánh, người đã chọn và thời điểm. Hợp đồng mua vào lưu chuỗi và người đã chọn theo FR-018a. ADMIN đặt A trong Cài đặt và chọn vai trò duyệt trong Luồng duyệt. Bằng A thì PM duyệt.
  - Rủi ro còn lại: khi A trống lâu ngày, Ban giám đốc nhận mọi hồ sơ chi.
- **FR-011** (Implemented): Phiếu kho MUST có Nháp, Đã ghi sổ, Đã đảo. Ghi sổ MUST khóa phiếu. Đảo MUST có lý do và MUST NOT làm tồn kho âm. Phiếu xuất MUST giữ người nhận và mã hạng mục. Ghi sổ và đảo MUST tạo bản PDF BB-09 trong cùng giao dịch (008-documents-drive FR-023): tạo PDF lỗi thì phiếu không đổi trạng thái.
- **FR-012** (Implemented): Cảnh báo vật tư MUST gồm Xuất vượt BOQ và Thiếu vật tư, tự cập nhật sau duyệt BOQ, duyệt hoặc hủy yêu cầu, ghi sổ hoặc đảo phiếu kho, và tự đóng hoặc mở lại theo dữ liệu nguồn.
- **FR-013** (Implemented): Nhận IFC phía Cung ứng MUST chỉ gồm nhận, xem, xác nhận. Xác nhận MUST NOT tạo mua sắm. Người nhận mất quyền hoặc rời dự án MUST mất quyền xem.
- **FR-014** (Implemented): Xóa nhà cung cấp MUST theo quy trình xóa vĩnh viễn aggregate (hiến pháp, Hard delete) và bị chặn khi còn hợp đồng, đánh giá, đề nghị thanh toán, tệp dùng chung.
- **FR-015** (Implemented): Nhà cung cấp MUST có ít nhất một số điện thoại hoặc email hợp lệ, theo `ContactValidation` dùng chung (hiến pháp, Validation).
- **FR-016** (Implemented): Hệ thống MUST so sánh ba bản theo từng dòng BOQ: gốc (BOQ hợp đồng), kế hoạch (Phòng CM, FR-055 đến FR-063) và thực tế. Quyết định ủy quyền 23/12/2026 (NICON đã ủy quyền, #741): bản thực tế lấy từ đợt QS hướng chủ đầu tư được Phòng CM duyệt (FR-048 đến FR-051), không lập thêm file BOQ thực tế của BCH. Mỗi sheet là một hạng mục, sheet tổng cộng từ các sheet con.
- **FR-017** (Implemented): BOQ có bố cục tuỳ ý MUST được nhận mà không đoán cột. Chủ sở hữu chọn cách đơn giản ngày 07/12/2026: sáu mẫu cố định đọc dòng (FR-004, FR-004a), mọi file khác lưu theo Mẫu BOQ khác, không đọc dòng (FR-004b). Trình nhập nhiều sheet tự nhận cột nằm ngoài phạm vi.
- **FR-018** (Implemented, [#884](https://github.com/daonguyen1610/Nihome31042025/issues/884)): Cung ứng trình phương án chọn nhà cung cấp trên RFQ. Trưởng bộ phận Cung ứng kiểm tra. PM của dự án duyệt khi tổng giá trị phân bổ trước VAT (gồm chiết khấu và vận chuyển), quy đổi sang VND, không quá hạn mức A. Ban giám đốc duyệt nếu vượt A hoặc A để trống. Máy chủ lưu giá trị, hạn mức và hai người được chọn theo quy tắc ADMIN cấu hình lúc trình. Mỗi quyết định lưu người, thời điểm và ghi chú. Người tạo, người gửi và người phụ trách RFQ không được xử lý phương án của mình. Người đã kiểm tra không được duyệt cuối. Người được ủy quyền vẫn phải có quyền xem RFQ và được xem dự án. Người đủ điều kiện ở bước hiện tại có thể trả phương án kèm lý do. Người gửi có thể rút phương án kèm lý do. Khi người được chọn không còn xử lý được, người có quyền quản lý RFQ cũng rút được. Phương án bị trả gửi thông báo cho người gửi và người phụ trách. Khi duyệt cuối, máy chủ kiểm lại điều kiện trao thầu trước khi tạo hợp đồng Nháp. RFQ đang đánh giá trước khi nâng cấp cần trình lần đầu. Phương án đang chờ giữ giá trị, hạn mức và người được chọn lúc trình. Nếu cần đổi người, trả hoặc rút phương án rồi trình lại. RFQ đã trao thầu hoặc đã đóng giữ kết quả và hợp đồng. Hợp đồng mua vào đi theo luồng riêng ở `002-crm-sales` FR-024. Nguồn nghiệp vụ nằm ở PRD v2 mục 4, QT-09 bước 3 và ma trận phê duyệt mục 6 (hạn mức trước VAT). Quyền rút khi người được chọn không còn xử lý được và thông báo trả lại do Opus 5.6 quyết định theo ủy quyền ngày 28/12/2026. Đối chiếu nguồn ngoài ngày 28/12/2026, giữ các quy tắc trên: [điều kiện workflow của Procore](https://v2.support.procore.com/process-guides/company-level-workflow-templates-creators-guide/tool-specific-statements--conditions) (rẽ nhánh duyệt theo giá trị), [Procore, mã thuế](https://support.procore.com/faq/how-can-i-use-tax-codes-on-a-procore-project) và [Microsoft NAV](https://learn.microsoft.com/en-us/previous-versions/dynamicsnav-2013/hh895844(v=nav.70)) (số tiền duyệt không gồm VAT; Odoo 19 so gồm thuế, không theo), [chuẩn kiểm soát nội bộ GAO](https://dof.ca.gov/media/docs/budget/Standards-for-Internal-Control-in-the-Federal-Government.pdf) mục 10.12 (tách người lập, soát, cho phép), [workflow của Business Central](https://learn.microsoft.com/en-us/dynamics365/business-central/across-how-use-approval-workflows) (hủy, sửa, trình lại). Số báo giá tối thiểu theo FR-008a.
- **FR-018a** (Implemented, [#867 mục 7](https://github.com/daonguyen1610/Nihome31042025/issues/867)). Khi gửi xem xét hợp đồng mua vào, máy chủ MUST áp dụng hai chuỗi ở `002-crm-sales` FR-024. Cấu hình mặc định có Trưởng bộ phận Cung ứng kiểm tra trước. Bước sau dùng luồng PM nếu đã đặt A và giá trị bằng hoặc dưới A, hoặc luồng Ban giám đốc khi A trống hay giá trị vượt A. Quy tắc áp dụng khi gửi và gửi lại. Hợp đồng đang xem xét giữ nguyên chuỗi đã lưu.

  Giá trị so với A là `Contract.Value` gốc đã lưu, trước điều chỉnh VO. Hợp đồng nhập tay dùng đúng số đã nhập vì trường này không tách VAT. Hợp đồng từ trao thầu dùng tổng thương mại phân bổ cho phần trao, đã tính VAT theo báo giá và đã đổi sang VND theo tỷ giá báo giá. Giá trị đã lưu bằng VND dùng nguyên số. Giá trị lưu bằng USD đổi theo tỷ giá hệ thống do ADMIN cài, dùng tỷ giá mặc định của hệ thống nếu chưa có tỷ giá hợp lệ, rồi làm tròn đến đồng. Máy chủ dùng cùng cách tính cho danh sách ứng viên và lúc gửi. Căn cứ mã nguồn gồm `ContractReviewService.cs:43–53`, `ContractService.cs:681,954`, `MoneyDisplay.cs:12–20` và `RfqService.cs:664–691,974–990`.

  Người gửi chọn một tài khoản đang hoạt động cho mỗi bước, theo vai trò hoặc nhóm của bước và có quyền `crm.contracts.view`. Mỗi bước dùng một người khác nhau. Người được chọn phải khác người gửi và người phụ trách hợp đồng. Chỉ người được chọn hoặc người được ủy quyền hợp lệ được xử lý đến lượt. Nếu bước thiếu ứng viên, giữ hợp đồng ở Nháp và nêu bước cần kiểm tra. Nếu người đã lưu mất điều kiện, chặn quyết định theo lỗi hiện có và hướng dẫn người có quyền rút về Nháp để chọn lại. Nguồn gồm PRD v2 dòng 105 và 384, Bộ quy trình QT-09 bước 3 và quyết định ủy quyền ngày 28/12/2026 về A trống (FR-010a).
- **FR-019** (Partial): Mức dùng của mỗi dòng BOQ MUST bằng (khối lượng MR đã duyệt cộng MR đang chờ duyệt) chia BOQ hiện hành; BOQ hiện hành là BOQ hợp đồng cộng VO đã duyệt (câu 9). Từ 85% (Vàng): cảnh báo trên MR và dòng BOQ cho CHT, QS. Từ 95% (Cam): thêm yêu cầu QS ghi dự báo khối lượng còn cần, báo thêm PM, Mua hàng. Trên 100% (Đỏ): chặn phần MR vượt cho đến khi VO được duyệt, phần trong BOQ vẫn duyệt, báo thêm Phòng CM. Hệ thống MUST NOT chặn việc ghi nhận khối lượng thực tế (câu 10). Không mức nào thêm bước duyệt.
  - Đơn vị vật tư BCH lấy từ dòng BOQ. Khi đổi sang dòng khác đơn vị, người lập phải nhập lại khối lượng. Máy chủ từ chối tạo, sửa hoặc trình phiếu sai đơn vị, kể cả bản nháp cũ.
  - Đã giao: `BoqLimitRules` xếp mức Vàng từ 85%, Cam từ 95% đến hết 100%, Đỏ khi vượt 100%; mức dùng gộp qua các phiên bản BOQ của cùng mục (`BoqLineage`). Đề xuất BCH, danh sách và chi tiết MR, ô chọn khi tạo hoặc sửa MR và chi tiết BOQ hiện hành dùng chung `ResourceBoqCommitments` ([#740](https://github.com/daonguyen1610/Nihome31042025/issues/740)). Cảnh báo hiện từ 85%. Số còn lại trên màn hình MR chỉ trừ khối lượng đã duyệt; việc tách phần vượt trừ cả khối lượng đang chờ.
  - Cộng MR chờ Chỉ huy trưởng kiểm tra, chờ duyệt, đã duyệt, đã nhận một phần hoặc đã nhận đủ và khối lượng BCH giữ trên cùng dòng. Khi đề xuất vật tư chuyển thành MR, chỉ tính MR. Không tính phiếu nháp, đã trả lại, bị từ chối, đã hủy hoặc thuộc dự án khác.
  - Khi hai MR trực tiếp cùng trình trong một dự án, lượt sau kiểm tra cả phần lượt trước vừa giữ. Nếu đủ hạn mức, cả hai được trình. Phiếu nháp vượt phần còn lại vẫn là nháp. Gửi lại phiếu chờ kiểm tra không giữ thêm khối lượng. VO bị trả lại không tăng hạn mức.
  - Đã giao: thông báo trong ứng dụng khi trình một MR hoặc đề xuất BCH làm dòng BOQ đạt mức. Vàng báo thành viên dự án có quyền `construction.variation-orders.create` (mặc định là Chỉ huy trưởng và QS công trường). Cam báo thêm thành viên có quyền `proc.purchasing.be-buyer` và PM của dự án. Mỗi người nhận một lần cho mỗi dòng và mỗi mức; đã nhận mức cao hơn thì không nhận lại mức thấp. VO được duyệt tạo dòng BOQ mới nên được báo lại. Gửi thông báo hỏng không làm hỏng việc trình phiếu (quyết định ủy quyền 22/12/2026).
  - Đã giao, tách phần vượt (#740; quyết định ủy quyền 22/12/2026). Áp dụng cho MR trực tiếp và đề xuất vật tư của BCH. Trong mục này, "phần còn lại" là BOQ hiện hành trừ khối lượng MR đã duyệt, MR đang chờ và BCH đang giữ, không kể phiếu đang trình; "phiếu chờ VO" là phiếu còn khối lượng chưa được trình vì thiếu hạn mức.
    - Lưu nháp vượt phần còn lại được phép. Đơn vị vật tư vẫn được kiểm khi lưu.
    - Khi bấm trình mà có dòng vượt, hệ thống MUST nêu từng dòng trước khi chọn người duyệt: khối lượng gửi đi và khối lượng chờ VO. Người lập xác nhận đúng các số đó. Nếu phần còn lại đã đổi, kể cả khi không còn dòng vượt, máy chủ MUST từ chối và đưa số mới. Dòng BOQ có khối lượng từ 0 trở xuống vẫn không được chọn khi lưu.
    - Sau khi xác nhận, phiếu gốc giữ phần trong BOQ và đi tiếp luồng cũ. Phần vượt thành một phiếu chờ VO mới ở trạng thái Nháp, cùng người lập. Dòng hết hạn mức chuyển nguyên sang phiếu chờ VO. Lịch sử hai phiếu ghi mã phiếu kia; phiếu chờ hiện nhãn "Chờ VO" và mã phiếu gốc. Trên đề xuất BCH chờ VO, nhãn này thay cho nhãn mức dùng BOQ, vì khối lượng chờ không tính vào mức dùng. MR chờ VO vẫn hiện mức dùng của từng dòng BOQ.
    - Không dòng nào còn hạn mức thì chính phiếu đó là phiếu chờ VO: giữ nguyên trạng thái, không chọn người duyệt, không tạo phiếu mới, và thông báo cho người lập biết phiếu chưa được gửi.
    - Tách phiếu, phiếu mới và lịch sử ghi trong một giao dịch. Trình lại không tạo thêm phiếu.
    - Hạn mức A tính theo giá trị của từng phiếu sau khi tách. Rủi ro đã ghi: một yêu cầu trên hạn mức A có thể thành hai phiếu dưới hạn mức A, BGĐ không duyệt tổng.
    - VO được duyệt: hệ thống chuyển dòng của phiếu gốc còn chờ và của phiếu chờ VO sang BOQ hiện hành cùng hạng mục, rồi báo người lập phiếu chờ VO khi VO làm tăng khối lượng BOQ của ít nhất một dòng trong phiếu. Hạng mục không còn hoặc đổi đơn vị thì dòng giữ nguyên và người lập phải chọn lại. Người lập tự chọn người duyệt và trình; VO chưa đủ thì tách lại. Khối lượng VO mở thêm không giữ chỗ cho phiếu chờ. Phiếu chưa từng tách hay giữ không được chuyển, kể cả khi lý do do người dùng gõ có nhắc tới việc tách: người duyệt trả lại và người lập chọn lại dòng. Người lập không còn mở được dự án thì không nhận báo.
    - VO bị trả lại: phiếu chờ VO không đổi và chưa trình được phần vượt.
    - `Implemented` (Quyết định ủy quyền 28/12/2026): phiếu chờ VO mà sau đó đủ hạn mức lại (phiếu khác bị rút, hủy hoặc trả về) được trình như phiếu thường, không cần VO. Máy chủ tính lại hạn mức lúc trình, gồm khối lượng đã duyệt và đang chờ duyệt, vẫn chặn phần vượt 100% và lưu số liệu tại lúc trình.
    - MR chờ VO được sửa hoặc hủy. Đề xuất BCH chờ VO được sửa, và xóa khi còn Nháp hoặc bị CM từ chối. Ngày cần đã qua thì phải nhập lại trước khi trình. Nhãn "Chờ VO" mất khi phiếu được trình.
    - Đề xuất vật tư BCH ghi ngày cần là hôm nay được trình đến hết ngày theo FR-052.
    - Khối lượng chờ VO không tính vào mức dùng, nên dòng BOQ sau khi tách đứng ở mức Cam. Mức Đỏ ở đây là việc có khối lượng phải chờ VO.
    - Báo mức Đỏ cho thành viên dự án có quyền `construction.variation-orders.create` hoặc quyền mua hàng, PM của dự án và người có quyền `construction.variation-orders.cm-review`. Chỉ người còn mở được dự án mới nhận. Mỗi người nhận một lần cho mỗi phiếu chờ VO; người đã nhận Đỏ không nhận thêm Cam của lần trình đó.
    - Phiếu BCH đi luồng CM cũ, máy và nhân công vẫn bị chặn cả phiếu. Hệ thống không chặn ghi nhận khối lượng thực tế và không sửa dữ liệu cũ.
    - Nghiệm thu: còn 10, xin 12 thì chưa xác nhận là không đổi gì; xác nhận thì phiếu gốc 10 chờ Chỉ huy trưởng kiểm tra và phiếu chờ VO 2. Còn 0 thì phiếu không đổi trạng thái và chỉ báo Đỏ. Phiếu gốc còn chờ vẫn duyệt được sau khi VO được duyệt. VO thêm 2 thì phiếu chờ trình được mà không phải chọn lại dòng; VO thêm 1 thì tách 1 và 1. Hai phiếu 6 trình cùng lúc khi còn 10 không giữ quá 10.
  - `Implemented`, dự báo của QS (#740; quyết định ủy quyền 23/12/2026). Trong mục này:
    - "Hạng mục" là một mã vật tư của dự án; trong một bản BOQ mỗi mã là một dòng.
    - "Đã dùng" là số mà mức dùng đang tính (MR đang chờ hoặc đã duyệt và khối lượng BCH giữ, như đầu FR-019), không phải khối lượng thực tế đã thi công.
    - "BOQ" là khối lượng của hạng mục trong BOQ hiện hành. "Tổng dự kiến" là đã dùng lúc ghi cộng dự báo.
  - Quy tắc dự báo:
    - Mỗi lần ghi một số: khối lượng còn cần để làm xong hạng mục, ngoài đã dùng. Phần đang chờ VO không nằm trong đã dùng nên phải tính vào số này. Đơn vị theo dòng BOQ. Nhận từ 0 đến 999,999,999,999.999999, tối đa 6 số lẻ; ô trống, số âm và số quá lớn bị từ chối. Không có ô ghi chú. Máy chủ lưu kèm đã dùng, BOQ, đơn vị, người ghi và thời điểm.
    - Ghi cần quyền mới `proc.boq.forecast` ("Ghi dự báo khối lượng còn cần", mặc định QS công trường), quyền `proc.boq.view` và mở được dự án. Dự án đã hoàn thành hoặc đã hủy không ghi được, và dòng BOQ chỉ còn nút xem lịch sử (không hiện số, nhãn đã cũ hay cảnh báo vượt). Xem dự báo và lịch sử cần `proc.boq.view`.
    - Ghi và xem trên trang chi tiết BOQ của dự án, ở dòng của bản đã duyệt hiện hành. Trang dự án, màn MR và đề xuất BCH không đổi.
    - Chỉ hạng mục có BOQ lớn hơn 0 và đã dùng từ 95% (cả mức Đỏ) mới yêu cầu và nhận dự báo mới. Hạng mục đã đạt mức từ trước khi phát hành hiện yêu cầu ngay, không gửi thông báo hàng loạt.
    - Cần dự báo mới khi chưa có, khi đã dùng vượt tổng dự kiến, hoặc khi BOQ hay đơn vị của hạng mục khác lúc ghi (đơn vị so không phân biệt hoa thường). Hiệu lực được tính lại mỗi lần xem, nên phiếu bị hủy có thể làm dự báo cũ hiệu lực lại. Không có thời hạn.
    - Dự báo hết hiệu lực vẫn hiện số cũ kèm nhãn đã cũ. Hạng mục xuống dưới 95% chỉ còn lịch sử.
    - Lịch sử chỉ ghi thêm: bản mới nhất có hiệu lực, không sửa, không xóa. Lịch sử theo hạng mục qua các bản BOQ và chỉ mất khi xóa vĩnh viễn dự án, có trong danh sách dữ liệu sẽ mất hiện trước khi xóa. Lịch sử mở từ dòng của BOQ hiện hành, nên hạng mục không còn trong BOQ đó vẫn giữ bản ghi nhưng chưa có màn để xem.
    - Đang từ 95% và dự báo còn hiệu lực mà tổng dự kiến lớn hơn BOQ thì dòng BOQ cảnh báo số vượt và nhắc lập VO, kèm đường dẫn cho người có `construction.variation-orders.view`. Bằng nhau thì không cảnh báo. Hệ thống không tự tạo VO.
    - Thông báo Cam và Đỏ nói QS công trường ghi dự báo ở trang BOQ, và gửi thêm cho thành viên dự án có quyền `proc.boq.forecast` và `proc.boq.view` mà mở được dự án. Số lần gửi giữ như cũ: Cam một lần cho mỗi dòng, Đỏ một lần cho mỗi phiếu chờ VO. Ghi dự báo không gửi thông báo.
    - Lúc bấm ghi mà đã dùng, BOQ hoặc đơn vị đã khác số trang đang hiện (kể cả do VO tạo bản BOQ mới) thì máy chủ từ chối, đưa số mới và giữ số người dùng đã nhập (chênh dưới 0,001 coi là không đổi). Bấm hai lần hoặc gửi lại cùng một yêu cầu chỉ tạo một bản. Hai người ghi lần lượt thì cả hai bản đều vào lịch sử, bản sau có hiệu lực.
  - Rủi ro đã nhận của dự báo: không có gì buộc QS ghi; dự báo hết hiệu lực khi dòng vẫn ở mức Cam thì không báo lại, chỉ trang BOQ hiện; hệ thống không kiểm dự báo có gồm phần đang chờ VO (phiếu đó đã báo Đỏ); lịch sử theo mã vật tư, nên hậu tố "#n" đổi dòng ở file sau (FR-043) thì dự báo đi theo mã, giống mức dùng.
   - `Implemented` (Quyết định ủy quyền 28/12/2026): Chỉ huy trưởng mặc định không ghi dự báo; QS công trường ghi, Chỉ huy trưởng nhận thông báo; ADMIN cấp thêm quyền `proc.boq.forecast` khi cần (Góp ý v2 dòng 240).
  - `Open decision` (NICON): dự báo vượt BOQ, hoặc dự báo hết hiệu lực, có cần báo cho Chỉ huy trưởng, PM, Mua hàng hay QS không. Hiện chỉ hiện trên trang.
  - Nghiệm thu dự báo, BOQ 100: đã dùng 94,99 thì không ghi được, 95 thì ghi được. Đã dùng 96, ghi 10 thì vượt 6; ghi 4 thì không cảnh báo. Sau khi ghi 10, thêm MR 4 thì dự báo còn hiệu lực. Đã dùng 96 ghi 2 rồi thêm MR 3 thì cần ghi lại. Sau khi ghi 10, VO thêm 10 cho hạng mục thì yêu cầu ẩn đi, đã dùng đến 104,5 lại cần ghi. VO đổi hạng mục khác không làm mất hiệu lực. Chỉ huy trưởng, Mua hàng, PM với quyền mặc định không ghi được.
- **FR-020** (Implemented): Ngưỡng 85% và 95% là hằng số trong `BoqLimitRules`, ADMIN không cấu hình. Quyết định ủy quyền 22/12/2026: câu 9 nêu số cố định và danh sách tham số chờ BGĐ trong biên bản 19/11 không có hai ngưỡng này.

- **FR-021** (Implemented): Máy MUST có mã duy nhất không phân biệt hoa thường (2 đến 30 ký tự sau khi bỏ khoảng trắng hai đầu), tên (đến 200 ký tự), loại (Máy thi công, Thiết bị trắc đạc, Công cụ dụng cụ), số máy (tùy chọn, đến 100 ký tự), ngày mua (tùy chọn, không ở tương lai), tình trạng (ghi chú, đến 500 ký tự), nơi đang giữ (Kho công ty hoặc một dự án chưa hoàn thành, chưa hủy), người giữ (nhân viên đang hoạt động, không gồm tài khoản website), chu kỳ bảo trì hoặc hiệu chuẩn (số tháng nguyên 1 đến 120, tùy chọn) và hạn kế tiếp. Chu kỳ và hạn MUST có cùng lúc hoặc cùng không có. Thiết bị trắc đạc dùng hiệu chuẩn, hai loại kia dùng bảo trì. Sửa lý lịch MUST NOT đổi nơi giữ (chỉ phiếu điều chuyển đổi), được đổi người giữ, MUST NOT đổi loại khi máy còn phiếu sửa chữa hoặc hiệu chuẩn chưa xong, và MUST NOT áp dụng cho máy đã ngừng dùng.
- **FR-022** (Implemented): Máy MUST có trạng thái Đang dùng, Đang sửa hoặc hiệu chuẩn, Ngừng dùng. Máy ngừng dùng MUST NOT bị xóa, MUST giữ lịch sử, MUST NOT nhận phiếu mới hay nhắc hạn, và MUST được chuyển sang Ngừng dùng chỉ khi không còn phiếu điều chuyển hay phiếu sửa chữa đang mở. Người có quyền quản lý MUST dùng lại được máy đã ngừng.
- **FR-023** (Implemented): Danh sách và chi tiết máy hiển thị mã máy màu xanh dương. Nhãn riêng cho biết trạng thái và cảnh báo bảo trì. Danh sách máy MUST lọc được theo nơi giữ (Kho công ty hoặc dự án), loại, trạng thái, máy quá hạn bảo trì hoặc hiệu chuẩn, và tìm theo mã, tên, số máy. Danh sách MUST hiện nơi giữ, người giữ, hạn kế tiếp và phiếu đang mở. Thiết bị trắc đạc quá hạn hiệu chuẩn MUST hiện cảnh báo nhìn thấy ngay, không chỉ bằng màu.
- **FR-024** (Implemented): Phiếu điều chuyển (BB-09) MUST do người có quyền điều chuyển lập, đi từ nơi máy đang ở sang một nơi khác, kèm người xác nhận chọn từ những người đang hoạt động có quyền xác nhận và quyền xem, không phải người lập (hiến pháp Principle X). Mỗi máy MUST chỉ có một phiếu Chờ xác nhận. Máy đang sửa hoặc hiệu chuẩn, đã ngừng dùng, hoặc còn phiếu sửa chữa hay hiệu chuẩn chưa xong MUST NOT điều chuyển được.
- **FR-025** (Implemented): Vị trí máy MUST chỉ đổi khi người được chọn xác nhận phiếu và ghi tình trạng (bắt buộc, đến 500 ký tự). Khi đó server MUST đổi nơi giữ, đặt người xác nhận làm người giữ, cập nhật tình trạng và báo người lập. Lúc xác nhận server MUST kiểm lại người xác nhận còn hoạt động và còn quyền xác nhận, và nơi nhận còn là kho công ty hoặc dự án chưa hoàn thành, chưa hủy. Người được ủy quyền đang hiệu lực của người được chọn MUST xác nhận thay được (Ủy quyền duyệt); người được chọn vẫn là người giữ máy, lần duyệt thay được ghi lại, và người lập phiếu không được xác nhận thay. Quyền xác nhận nhận máy MUST tính là quyền duyệt khi xét người nhận ủy quyền. Phiếu chờ MUST hiện trong Chờ tôi duyệt. Người lập hoặc người có quyền quản lý MUST hủy được phiếu Chờ xác nhận, và máy ở nguyên chỗ cũ. Thông báo: người được chọn nhận thông báo khi phiếu được lập hoặc bị hủy; người lập nhận thông báo khi phiếu được xác nhận. Hai người cùng lập phiếu cho một máy cùng lúc: chỉ mục duy nhất của phiếu chờ giữ lại một phiếu. Xác nhận MUST tạo bản PDF BB-09 cho mỗi Dự án ở hai đầu (008-documents-drive FR-023): tạo PDF lỗi thì phiếu vẫn Chờ xác nhận.
- **FR-026** (Implemented): Phiếu sửa chữa hoặc hiệu chuẩn (PH-13) MUST do người có quyền lập phiếu tạo, có lý do hoặc mô tả (bắt buộc, đến 1,000 ký tự) và trạng thái Mới, Đang xử lý, Đã xong, Đã hủy. Phiếu MUST chỉ lập được cho máy đang dùng, không có phiếu điều chuyển đang chờ và không có phiếu khác chưa xong. Người có quyền xử lý, không phải người lập, MUST nhận xử lý được phiếu Mới; khi đó máy MUST chuyển sang Đang sửa hoặc hiệu chuẩn. Người lập MUST xác nhận xong và ghi tình trạng, khi đó máy về Đang dùng; phiếu hiệu chuẩn xong MUST ghi lần hiệu chuẩn và tính hạn kế tiếp. Người lập hoặc người có quyền quản lý MUST hủy được phiếu chưa xong. Màn hình MUST hỏi lại trước khi hủy phiếu điều chuyển hoặc phiếu sửa chữa; hủy phiếu đang xử lý đưa máy về Đang dùng. Phiếu hiệu chuẩn MUST chỉ lập được cho thiết bị trắc đạc. Thông báo: mọi người có quyền xử lý, trừ người lập, nhận thông báo khi phiếu được lập; người lập nhận thông báo khi phiếu có người nhận xử lý; người xử lý nhận thông báo khi phiếu xong hoặc bị hủy khi đã nhận xử lý. Phiếu sửa chữa xong không ghi lần bảo trì và không đổi hạn; phiếu hiệu chuẩn xong ghi lần hiệu chuẩn vào ngày hôm nay theo giờ hiển thị của hệ thống.
- **FR-027** (Implemented): Người có quyền quản lý MUST ghi được lần bảo trì hoặc hiệu chuẩn xong (ngày không ở tương lai, ghi chú tùy chọn). Với máy có chu kỳ, hạn kế tiếp MUST bằng ngày xong cộng chu kỳ (cộng tháng theo lịch; tháng đích ngắn hơn thì lấy ngày cuối tháng đích, ví dụ 31/01 cộng 1 tháng là 28/02); lần ghi có ngày sớm hơn một lần đã ghi MUST được lưu vào lịch sử nhưng MUST NOT kéo hạn kế tiếp lùi lại. Khi máy chưa có lần ghi nào, hạn kế tiếp MUST là ngày muộn hơn giữa hạn đã nhập lúc đăng ký và ngày xong cộng chu kỳ. Hệ thống MUST giữ mọi lần ghi và mọi phiếu, không sửa lại lịch sử.
- **FR-028** (Implemented): Hệ thống MUST báo người giữ máy và mọi người có quyền xử lý khi máy còn không quá số ngày báo trước tới hạn và khi quá hạn, mỗi loại một thông báo cho mỗi hạn. Khi chưa có ai để báo, hệ thống MUST NOT coi là đã nhắc. Quá hạn nghĩa là sau ngày hạn; đúng ngày hạn máy còn là sắp đến hạn. Việc nhắc chạy trong tiến trình nền mỗi 5 phút. Đổi hạn sang ngày chưa nhắc mở lại nhắc; đổi riêng chu kỳ có hiệu lực từ lần ghi xong kế tiếp. Số ngày báo trước MUST là cài đặt ADMIN ở **Cài đặt**, mặc định 7, số nguyên từ 1 đến 365, không viết cứng (hiến pháp Principle III). Mọi chức năng MUST đi qua quyền `proc.equipment.view`, `.manage`, `.transfer`, `.confirm`, `.request`, `.handle`; không kiểm tra vai trò hay phòng ban. Mặc định: Thủ kho có đủ sáu quyền trừ `.handle`; Cung ứng có `.view`, `.manage`, `.handle`; Chỉ huy trưởng có `.view`, `.confirm`, `.request`; PM có `.view`; Trưởng bộ phận Cung ứng có `.view`, `.manage`, `.handle`. Quản trị viên và Super Admin giữ mọi quyền theo cấu hình mặc định của hệ thống, nên cũng nhận thông báo của người xử lý.
- **FR-029** (Implemented): Lý lịch máy MUST giữ được tài liệu đính kèm như giấy kiểm định, hướng dẫn dùng máy và ảnh máy. Người có quyền xem máy mở và tải được tài liệu; người có quyền quản lý máy thêm và xóa tài liệu. Tệp nhận PDF, Word, Excel, ảnh PNG và JPG, mỗi tệp tối đa 20 MB (giới hạn kỹ thuật của dịch vụ lưu tệp tài liệu nghiệp vụ), tên tệp 1 đến 255 ký tự. Máy đã ngừng dùng vẫn cho xem và tải tài liệu nhưng MUST NOT thêm hoặc xóa tài liệu. Xóa tài liệu MUST xóa tệp trên máy chủ trước; nếu không dọn được thì tài liệu còn nguyên và người dùng được báo thử lại. Giả định chờ chủ sản phẩm xác nhận: không phân loại tài liệu, không giới hạn số tệp mỗi máy.
- **FR-030** (Implemented): Trang chi tiết BOQ MUST chia dòng thành sub-tab khi các dòng thuộc từ hai nhóm trở lên, trong đó mỗi tên sheet ghi trên dòng (khớp đúng từng ký tự) là một nhóm và các dòng không ghi tên sheet là nhóm Khác. Không phụ thuộc có file Excel gốc hay không. Thứ tự tab: các sheet theo thứ tự sheet của revision, sheet chỉ có trên dòng theo lần xuất hiện đầu, rồi Khác, rồi Tất cả; mở sẵn ở tab sheet đầu tiên có dòng. Mọi sheet của revision MUST có tab, kể cả sheet chưa có hạng mục (NICON, họp 31/10/2026: hiển thị đủ các sheet, không ẩn; quy tắc này thay cách làm của #712 chỉ lập tab từ dòng). Khi chỉ có một nhóm, trang MUST giữ bảng đơn như hiện nay. Áp dụng cho BOQ dự thầu, hợp đồng và dự án vì cùng một trang.
- **FR-031** (Implemented): Mỗi tab MUST hiện số hạng mục, số dòng thiếu đơn giá (`priceMissing`) và tổng thành tiền tính từ các dòng của nhóm; nhãn tab MUST nêu số dòng thiếu đơn giá bằng chữ. Dải tab MUST cuộn ngang được ở 390px. Ở màn hình rộng, bảng của một tab MUST cuộn trong khung riêng với tiêu đề cột cố định. Khi đã có tab, trang MUST bỏ lưới thẻ tóm tắt từng sheet (nay nằm ở các tab) và giữ tên file gốc cùng nút tải file.
- **FR-032** (Implemented): Đổi sub-tab MUST chỉ đổi cách xem. Tổng ở đầu trang, quyền xem, duyệt, upload, tải file gốc và mọi quy tắc BOQ khác giữ nguyên; nhãn tab và tiêu đề có bản dịch vi, en, zh, ja. Cùng giao diện xem dòng (tab theo sheet, ô tìm theo mã hoặc mô tả, dòng chưa có đơn giá ghi bằng chữ) cũng mở ngay trong mục BOQ dự án của trang dự án qua nút Các dòng, tải khi bấm. Phiên bản chưa có dòng nào (ví dụ chỉ lưu file BOQ) hiện lời giải thích thay cho ô tìm và bảng rỗng.
- **FR-032a** (Implemented): Trang chi tiết BOQ, mục BOQ dự án, phần xem trước trong gói giá đầu vào, trang Báo giá và mục Báo giá ở trang Dự án MUST chia tab theo sheet như nhau và ghi dòng chưa có đơn giá bằng chữ. Excel báo giá gửi khách không chia tab nhưng ghi dòng chưa có giá bằng chữ (spec 002 FR-009c). Màn soạn dòng BOQ và các ô chọn dòng không thuộc quy tắc này. Gói giá đầu vào MUST cho xem trước các dòng của từng BOQ đã upload, mở sẵn phiên bản mới nhất; người xem là người tải được file BOQ đó, và API `GET /api/work-packages/{id}/boq-workbooks/{revisionId}` MUST chỉ trả tiền tệ, sheet và dòng, không trả mức đã dùng, dự báo, giá trị hay dữ liệu duyệt của kiểm soát cung ứng. BOQ chỉ lưu file không có dòng nên chỉ có nút tải file. Trong gói, các nút trình và duyệt MUST đứng trên danh sách dòng. Nhóm chưa có dòng nào có giá MUST hiện tổng là dấu gạch, không hiện 0. Đơn vị tính đứng cạnh khối lượng. Dòng báo giá MUST giữ tên sheet và cờ thiếu đơn giá chép từ dòng BOQ (spec 002 FR-009b).
- **FR-033** (Implemented): Khi gửi duyệt hợp đồng mua vào loại Cung ứng hoặc Thầu phụ, server MUST so từng dòng hợp đồng với BOQ theo mã hạng mục, trước VAT, bằng VND. Đơn giá thỏa thuận lớn hơn đơn giá ngân sách (đổi sang VND theo tỷ giá USD/VND của ADMIN, làm tròn như `MoneyDisplay`) là vượt mức trần. Khối lượng dòng này cộng khối lượng cùng mã hạng mục ở mọi hợp đồng cung ứng, thầu phụ khác của dự án (trừ hợp đồng đã hủy, kể cả hợp đồng Nháp) lớn hơn khối lượng BOQ hiện hành là vượt mức trần. Bằng nhau là trong mức trần. Dòng BOQ chưa có đơn giá chỉ kiểm khối lượng. Dòng BOQ hiện hành có khối lượng không dương (giảm giá, VO giảm) không phải thứ để mua nên bị bỏ qua. Nhiều dòng hợp đồng cùng một hạng mục được gộp trước khi so: cộng khối lượng, lấy đơn giá cao nhất. Mã hạng mục không còn trong BOQ hiện hành (VO đã bỏ) có khối lượng BOQ bằng 0, nên vượt và ghi rõ "không còn trong BOQ hiện hành". Dự án không có BOQ hợp đồng đã duyệt, BOQ hiện hành chỉ là file không có dòng (Mẫu khác), hợp đồng không có dòng hoặc không gắn dự án thì không kiểm và không hiện khối Mức trần BOQ. Dòng hợp đồng lấy đơn vị từ dòng BOQ nên không có chuyện lệch đơn vị.
- **FR-034** (Implemented): ADMIN MUST chọn được chế độ Cảnh báo hoặc Chặn cho mức trần ở Cài đặt, tab Giới hạn và duyệt, mặc định Cảnh báo, cần quyền quản lý cài đặt hệ thống, có hiệu lực ngay cho lần gửi duyệt hoặc trao thầu kế tiếp, và server MUST từ chối giá trị chế độ không hợp lệ. Chế độ Chặn MUST từ chối gửi duyệt hoặc trao thầu bằng mã `CONTRACT_BOQ_CEILING_EXCEEDED` và giữ hợp đồng ở Nháp; màn hình lấy danh sách dòng vượt từ khối Mức trần BOQ để hiện đúng ngôn ngữ. Chế độ Cảnh báo MUST cho gửi và trao thầu.
- **FR-035** (Implemented): Trang hợp đồng mua vào loại Cung ứng, Thầu phụ MUST hiện khối Mức trần BOQ cho người có quyền xem hợp đồng và đọc được hợp đồng đó (gồm người gửi và người duyệt hoặc người được ủy quyền). Hợp đồng Nháp hiện kết quả tính trực tiếp. Lúc gửi duyệt, server MUST ghi chế độ và danh sách dòng vượt (giá đã đổi sang VND) vào hợp đồng; hợp đồng đang xem xét hoặc đã duyệt hiện đúng bản đã ghi. Gửi lại sau khi bị từ chối MUST kiểm lại và thay bản ghi; khi hợp đồng về Nháp (bị từ chối, rút lại hoặc mở lại), bản ghi cũ MUST đi vào nhật ký hệ thống (`contract.boq-ceiling-record-dropped`) kèm người thao tác và thời điểm trước khi bị xóa. Mỗi dòng vượt nêu mã hạng mục, đơn giá thỏa thuận, đơn giá ngân sách (VND), khối lượng hợp đồng này, khối lượng đã ghi ở hợp đồng khác và khối lượng BOQ; phần giá chỉ hiện khi giá vượt, phần khối lượng chỉ hiện khi khối lượng vượt. Số hợp đồng khác chỉ hiện cho người xem được toàn bộ hợp đồng của dự án (quyền xem tất cả, thành viên dự án hoặc quyền danh mục theo chiều hợp đồng); người chỉ là người duyệt hoặc người được ủy quyền của riêng hợp đồng này chỉ thấy số lượng. Người dùng thấy nên hủy hợp đồng Nháp bỏ dở để giải phóng khối lượng.
- **FR-036** (Implemented): Mức trần MUST không đổi quyền, luồng duyệt hay người duyệt, và không kiểm lại hợp đồng đã gửi duyệt. Nhãn, thông báo và tên chế độ có bản dịch vi, en, zh, ja.
- **FR-037** (Implemented): Quy tắc so mức trần MUST nằm ở một chỗ trong server, dùng chung cho khối hiển thị, việc chặn gửi duyệt và việc chặn trao thầu, để các nơi không lệch nhau.
- **FR-038** (Implemented): Khi trao thầu RFQ ở chế độ Chặn, server MUST kiểm các dòng thắng thầu theo FR-033 trong cùng giao dịch trao thầu và từ chối cả lần trao nếu có dòng vượt, vì dòng hợp đồng từ trao thầu không sửa được. Mỗi dòng thắng thầu tương ứng một dòng hợp đồng: cùng dòng BOQ, khối lượng được trao, đơn giá bằng đơn giá báo giá nhân tỷ giá của báo giá (VND). Hợp đồng tạo ra từ trao thầu MUST vẫn được kiểm lại lúc gửi duyệt theo cùng quy tắc (FR-037). Nếu khối lượng đã bị chiếm trong lúc chờ (ví dụ VO giảm khối lượng) và hợp đồng bị chặn, người dùng hủy hợp đồng rồi trao thầu lại; thông báo chặn nói rõ điều này. Ở chế độ Cảnh báo, trao thầu không chạy kiểm; hợp đồng mới ở Nháp hiện kết quả trực tiếp, và bản ghi chỉ được ghi lúc gửi duyệt.
- **FR-039** (Implemented): Hệ thống MUST đọc BOQ theo mẫu BMA như mẫu cố định thứ bảy (mở rộng FR-004 và FR-017 thành bảy mẫu): hàng 1 là tiêu đề cột nêu ở User Story 12, hàng 2 trở đi là dữ liệu. Cột bắt buộc: Chỉ mục, Tên hạng mục, Đơn vị, Khối lượng, Đơn giá, Thành tiền (sheet thiếu một trong các cột này không được đọc và được nêu tên, như quyết định ngày 08/12/2026); các cột còn lại tùy chọn theo FR-004a. Hạng mục là dòng có Đơn vị, hoặc dòng không có Đơn vị nhưng có Khối lượng và Đơn giá (kèm cảnh báo thiếu đơn vị). Dòng không có Đơn vị và không có số liệu là nhóm (ô chỉ hiện 0 hoặc trống do công thức tổng phụ vẫn coi là không có số liệu); tên nhóm gắn cho các hạng mục bên dưới. Dòng không có Đơn vị mà chỉ có một số liệu không đọc được, không lưu và được nêu bằng cảnh báo. Ô Khối lượng không đọc được (lỗi công thức, chữ, số quá lớn) làm dòng không được lưu và có cảnh báo nêu ô. Hạng mục có Đơn vị mà Khối lượng trống hoặc 0 MUST được giữ với khối lượng 0 và nêu cảnh báo. Đơn giá trống hoặc 0 nghĩa là chưa có đơn giá (`priceMissing`, thành tiền 0, Thành tiền của file được phép trống); số dòng này được đếm ở phần tóm tắt từng sheet và cả file, không có cảnh báo riêng cho mỗi dòng. Hạng mục có đơn giá thì lưu Thành tiền của file; nếu Thành tiền khác Khối lượng x Đơn giá quá 1 đồng thì có cảnh báo, và nếu Thành tiền trống hoặc là chữ thì dùng Khối lượng x Đơn giá kèm cảnh báo. Đơn giá lưu là cột Đơn giá, còn Đơn giá vật liệu và nhân công chỉ là thông tin kèm. File BMA không có dòng tổng, nên MUST NOT có cảnh báo thiếu dòng tổng; tổng BOQ là tổng cột Thành tiền của các hạng mục. Cột Hạng mục là vật liệu: ô có giá trị bất kỳ là Có, ô trống là Không. Chỉ mục MUST đọc theo chữ hiển thị trong Excel (1.1 khác 1.10, kể cả khi ô lưu là số). Hạng mục có Đơn vị và Chỉ mục mà Tên hạng mục trống là lỗi và làm cả upload bị từ chối (thông báo nêu sheet và ô). Đơn giá MUST NOT âm: đơn giá âm hoặc không đọc được (chữ, lỗi công thức) có cảnh báo `priceUnreadable` và dòng được tính là chưa có giá; Khối lượng x Đơn giá vượt cột Thành tiền (decimal 18,4) cũng tính như đơn giá không đọc được. Thành tiền âm chỉ được nhận khi khối lượng âm; còn lại dùng Khối lượng x Đơn giá kèm cảnh báo. Dòng không có Đơn vị có hai số liệu mà thiếu Khối lượng hoặc Đơn giá không được lưu và có cảnh báo `rowIncomplete`. Thành tiền bị bỏ qua khi dòng chưa có đơn giá. Ô Hạng mục là vật liệu hiện giá trị Excel nào (chữ, số, ô tích) cũng là Có; ô trống hoặc chỉ có khoảng trắng là Không. FR-004a MUST áp dụng cho mẫu này.
- **FR-040** (Implemented): Mẫu BMA MUST đọc mọi sheet có hàng 1 chứa đủ các tiêu đề bắt buộc của FR-039 theo đúng thứ tự (so khớp bỏ dấu, khoảng trắng và hoa thường; chỉ xét 60 cột đầu của hàng 1), không bắt khớp tên sheet vì tên sheet đổi theo từng dự án; cột tùy chọn bị xoá vẫn đọc được. Sheet không có đủ các tiêu đề đó, có một tiêu đề bắt buộc lặp hai lần, hoặc có các tiêu đề sai thứ tự MUST bị bỏ qua và nêu tên cùng tiêu đề gây lỗi ở bước xem trước; nếu không sheet nào đọc được thì upload bị từ chối với cùng lý do. Tiêu đề tùy chọn lặp lại thì lấy cột đầu tiên. Đây là ngoại lệ của quy tắc "sheet lạ không đọc" ngày 08/12/2026, áp dụng riêng cho mẫu BMA. Quyết định ngày 18/12/2026, chủ sở hữu ủy quyền cho đánh giá nghiệp vụ trên bằng chứng NICON. Mẫu BMA MUST có tên và mô tả bằng chữ thường trong thư viện mẫu BOQ và tải về được dưới dạng file mẫu trống đủ cột.
- **FR-041** (Implemented): Mẫu BMA MUST đọc sheet VO và GIẢM GIÁ như dòng bình thường; mỗi dòng giữ tên sheet để người xem phân biệt. File mẫu có 8 dòng khối lượng âm: 4 dòng Giảm giá (khối lượng -1; Electric X1, Electric X2, GIẢM GIÁ, VO03) và 4 dòng VO giảm khối lượng (VO01, VO03). Mọi dòng âm MUST được đọc và lưu để tổng BOQ khớp file, và bước xem trước MUST nêu số dòng âm. Dòng có khối lượng nhỏ hơn hoặc bằng 0 MUST NOT chọn được vào yêu cầu vật tư, RFQ, nguồn lực thi công hoặc hợp đồng mua vào và MUST NOT tính vào mức trần; quy tắc này áp dụng cho dòng của mọi BOQ chứ không riêng mẫu BMA, vì dòng không có khối lượng không mua được. Server MUST từ chối dòng hợp đồng trỏ tới dòng đó với mã `BOQ_LINE_NOT_SELECTABLE` và nêu mã hạng mục. Dòng âm không trừ vào hạng mục gốc vì file không nối hai dòng. Mọi sheet của file, kể cả VO và GIẢM GIÁ, là một phần của BOQ được gửi và được duyệt; tổng BOQ là tổng Thành tiền của mọi hạng mục, kể cả dòng âm, và người duyệt quyết định giá trị hợp đồng, hệ thống không suy ra từ tên sheet (quyết định 18/12/2026). Một thay đổi đã duyệt về sau đi qua luồng VO của hệ thống hoặc upload lại, không cả hai. Dòng không có khối lượng không thể phát sinh VO; server từ chối bằng thông báo nêu mã hạng mục.
- **FR-042** (Implemented): Hệ thống MUST chỉ lưu Thành tiền vật liệu và Thành tiền nhân công đúng như file, MUST NOT dùng chúng để tính tổng hay cảnh báo, và MUST NOT so tổng hai cột này với Thành tiền (file mẫu có 732 hạng mục lệch vì cột đơn giá vật liệu và nhân công trống). Công thức Thành tiền nhân công trong file mẫu không thống nhất: Đơn giá x Đơn giá nhân công ở hầu hết dòng, Khối lượng x Đơn giá nhân công ở sheet Thiết kế-Xin phép, Công tác tạm, Nghiệm thu, Tháo gạch Inax và GIẢM GIÁ; Quyết định 18/12/2026: hệ thống giữ giá trị của file, không tính lại, vì công thức không thống nhất là lỗi sao chép trong file khách và chưa ai xác nhận công thức đúng; file mẫu để trống cột đơn giá nhân công nên không dòng nào bị ảnh hưởng. Nếu sau này file điền đơn giá nhân công, Thành tiền nhân công chỉ là thông tin và có thể lệch.
- **FR-043** (Implemented): Mã hạng mục của dòng MUST là tên sheet, dấu gạch ngang và Chỉ mục (không dùng số sheet hay số dòng), để mã không đổi khi khách chèn dòng hoặc thêm bớt sheet ở file sau. Mã số của khách (nếu có) lưu ở cột riêng, vì mã định mức có thể lặp giữa các sheet. Hạng mục không có Chỉ mục MUST NOT được đọc, vì không có số dòng làm mã dự phòng; dòng đó được nêu bằng cảnh báo kèm sheet và ô. Mã trùng trong một BOQ (so không phân biệt hoa thường và bỏ khoảng trắng đầu cuối) MUST giữ cả hai dòng, thêm hậu tố "#2", "#3" cho dòng sau theo thứ tự trong file và nêu cảnh báo kèm sheet và ô. Mã dài tối đa 80 ký tự, kể cả hậu tố. Chỉ mục dài hơn 30 ký tự bị cắt còn 30 ký tự. Hậu tố "#n" theo thứ tự trong file; nếu BOQ sau chèn một dòng trùng Chỉ mục phía trên, hậu tố có thể chuyển sang hạng mục khác và số lượng đã yêu cầu theo mã bị lệch (rủi ro đã ghi nhận; file mới nên giữ thứ tự các dòng trùng).
- **FR-044** (Implemented): Hệ thống MUST lưu mọi cột của file BMA vào dòng BOQ (cột trống thì để trống) để các giai đoạn sau (tiến độ theo khối lượng, dự chi) không cần upload lại. Bảng dòng MUST chỉ hiện các cột chính; các cột còn lại MUST nằm trong phần chi tiết của dòng. Chỉ những cột có giá trị mới hiện (giá trị 0 của cột tiền coi như ô trống). Ba cột Dự trù được đọc như số; ô chứa chữ thì để trống và có cảnh báo (quyết định 18/12/2026: là số, thập phân 4 chữ số, được âm, không có đơn vị tiền; file mẫu để trống cả ba cột). Khi VO sao chép BOQ, dòng VO không đổi giữ nguyên Thành tiền và các cột này, còn dòng VO đổi khối lượng được tính lại Khối lượng x Đơn giá và giữ các cột phụ như Thành tiền vật liệu hoặc nhân công của file (chỉ là thông tin, có thể lệch). Không thêm quyền: dùng quyền và quy tắc đội dự án đang có của upload BOQ.
- **FR-045** (Implemented): Quyết định 18/12/2026, chủ sở hữu ủy quyền cho đánh giá nghiệp vụ trên bằng chứng NICON. File BMA mẫu có 124 hạng mục chưa có đơn giá (87 ở sheet Electric X2): đó là phạm vi được tính giá ở sheet khác hoặc không tính phí, nên không thể bắt nhập giá giả; luật chặn ngày 08/12/2026 làm BOQ theo mẫu này không bao giờ thành BOQ hợp đồng. Mẫu có cờ `allowUnpricedSubmit` trong `templates.json` (chỉ mẫu 18 cột) MUST cho gửi duyệt BOQ còn dòng chưa có đơn giá khi người gửi xác nhận. Server MUST từ chối lần gửi không có `acknowledgeUnpricedLines` bằng mã `unpricedNotAcknowledged` và BOQ ở lại Nháp. Sáu mẫu cũ, BOQ của gói công việc và Mẫu BOQ khác giữ luật chặn `missingPrices` dù có xác nhận. Lần gửi có xác nhận MUST ghi nhật ký `proc.boq.unpriced-lines-acknowledged` kèm số dòng. Hộp xác nhận nêu số dòng và chỉ cho gửi sau khi người gửi tích; trang chi tiết BOQ đã gửi và danh sách BOQ (dưới tổng tiền) nêu số dòng chưa có giá cho người duyệt, người duyệt không phải tích gì thêm. Dòng chưa có giá tính 0 vào tổng BOQ, và mức trần chỉ kiểm khối lượng cho các dòng đó (FR-033). Rủi ro đã ghi nhận: dòng chưa có giá lặp một dòng đã có giá ở sheet khác có mã khác, nên khối lượng có thể được tính hai lần; chế độ mặc định là Cảnh báo và người duyệt thấy cả hai dòng.
- **FR-046** (Implemented): Quyết định 18/12/2026: file BMA là mẫu chung của NICON cho mọi dự án, vì bên phát triển ghi ở #643 rằng NICON sẽ bám theo các trường của file khi đẩy dữ liệu, tên file nói về hạng mục thi công nói chung và mẫu được nhận bằng tiêu đề cột chứ không bằng tên sheet (FR-040). Mẫu là một mục dùng chung của thư viện mẫu BOQ, mọi dự án chọn được ở chỗ các mẫu cố định được đưa ra, kèm file mẫu trống tải về. Tên và mô tả MUST theo bộ cột, không theo tên khách hàng hay dự án (ví dụ "Mẫu 18 cột: hạng mục, đơn giá, vật liệu, nhân công"), vì tên dự án hay tên sheet của khách không tự thành quy tắc. Mã nội bộ `BMA-18-COT` được lưu trên phiên bản BOQ và không hiện cho người dùng. Mẫu BOQ của chủ đầu tư khác vẫn là Target riêng.
- **FR-047** (Implemented): Quyết định 18/12/2026, chủ sở hữu ủy quyền cho đánh giá nghiệp vụ trên bằng chứng NICON. Dòng yêu cầu vật tư trỏ tới dòng BOQ chưa có đơn giá (FR-045) MUST được tính 0 vào giá trị yêu cầu và hạn mức A MUST NOT đổi (FR-010). Khi đã đặt A, một yêu cầu chỉ gồm dòng chưa có giá đi nhánh PM của dự án. Khi A trống, yêu cầu đó đi nhánh Ban giám đốc theo FR-010a. Lý do: khối lượng của yêu cầu bị chặn ở khối lượng BOQ hợp đồng còn lại (biên bản 19/11, câu 9), và tiền thật được cam kết ở hợp đồng mua vào, nơi giá trị hợp đồng được so với hạn mức A và vượt A thì đi Ban giám đốc (FR-018). Biên bản 19/11 nói cảnh báo không thêm bước duyệt, nên không thêm bước nào. Server MUST trả `unpricedLineCount` của yêu cầu (dòng BOQ chưa có giá hoặc đơn giá bằng 0) và trang chi tiết yêu cầu MUST nêu số đó cạnh giá trị yêu cầu, bằng câu có bản dịch vi, en, zh, ja. Rủi ro đã ghi nhận: người duyệt yêu cầu không thấy giá trị tiền của các dòng chưa có giá, và hợp đồng mua vào chia nhỏ dưới hạn mức A vẫn tránh được Ban giám đốc như trước.

  **FR-010a**. Giữ cách tính 0 và hiện số dòng chưa có giá cạnh giá trị cho người duyệt. Nếu đã đặt A, tổng của các dòng có giá quyết định nhánh. Nếu A trống, chuyển Ban giám đốc, kể cả khi toàn bộ dòng chưa có giá. Rủi ro còn lại là PM có thể duyệt phiếu có chi phí thực tế cao hơn A. Quyết định ủy quyền ngày 28/12/2026 giữ cách tính của FR-047. Đã loại phương án chặn trình phiếu hoặc chuyển mọi phiếu có dòng chưa có giá sang Ban giám đốc. Nguồn gồm Góp ý v2 dòng 273, PRD v2 dòng 103 và FR-047.

#### So sánh khối lượng theo BOQ hợp đồng (Implemented, #741)

Quyết định ủy quyền 23/12/2026 (NICON đã ủy quyền). Kế hoạch khối lượng của Phòng CM ở FR-055 đến FR-063; gắn mốc tiến độ chưa có trong các yêu cầu này.

- **FR-048** (Implemented): Trang QS MUST có chế độ xem "So sánh BOQ" theo từng Dự án. Mỗi dòng là một mã hạng mục và đơn vị tính, gồm khối lượng gốc, khối lượng hợp đồng hiện hành, VO tăng chưa được tính, đã làm trong tháng, đã làm lũy kế, khối lượng ghi chờ VO, tỷ lệ trên hiện hành và tỷ lệ trên gốc (đã làm lũy kế chia khối lượng gốc; gốc bằng 0 thì không hiện tỷ lệ; không có tỷ lệ tổng trên gốc). Bảng MUST phân trang và tìm được theo mã hoặc tên. Người xem MUST có `construction.qs.view` và xem được Dự án. Phạm vi: xét các hợp đồng bán ra có BOQ riêng (bản đã duyệt, có dòng, không phải mẫu chỉ lưu file, không phải bản do VO tạo). Nếu mức trần của 005 FR-025 cho các hợp đồng đó lấy cùng một BOQ, hoặc không quá một hợp đồng có BOQ riêng, cả Dự án là một bảng gồm mọi đợt QS hướng chủ đầu tư và mọi VO. Nếu lấy từ hai BOQ khác nhau trở lên, mỗi BOQ là một bảng chỉ gồm đợt QS và VO của các hợp đồng tính theo BOQ đó, và màn hình MUST báo số đợt thuộc hợp đồng chưa có BOQ riêng nên chưa được tính; VO của các hợp đồng này cũng không được tính. Bỏ các đợt đó khác 005 FR-025 để một khối lượng không bị đếm hai lần; mức trần của FR-025 không đổi. Tiền MUST chỉ trả cho người có thêm `proc.boq.view`, quy về VND theo tỷ giá USD/VND của ADMIN: "Giá trị theo BOQ" là khối lượng hiện hành nhân đơn giá BOQ (tiền của bản BOQ), cộng trên các dòng có trong BOQ hoặc VO và có đơn giá; "Giá trị đã được duyệt (QS)" là tổng thành tiền mọi dòng đợt QS đã duyệt đến hết tháng (tiền của hợp đồng). Hai số có nguồn giá khác nhau nên màn hình MUST ghi rõ nguồn và không tính chênh lệch. Chi phí thực tế chưa có sổ ghi nên MUST hiện "Chưa có dữ liệu" (007 FR-013).
- **FR-049** (Implemented): Khối lượng gốc MUST là BOQ hợp đồng được chốt theo 005 FR-025; chưa chốt thì là BOQ đã duyệt mới nhất và màn hình MUST nói số gốc còn có thể đổi. Khối lượng hiện hành bằng gốc cộng mọi VO giảm đã duyệt và các VO tăng được chủ đầu tư xác nhận; VO tăng đã duyệt nhưng chưa được xác nhận hoặc là VO nội bộ MUST nằm ở cột riêng. VO khác đơn vị với dòng BOQ thành một dòng riêng theo đơn vị của VO. Gốc, hiện hành và các cột VO tính theo thời điểm xem; đã làm và chờ VO tính đến hết tháng đã chọn. Đã làm MUST lấy các đợt QS hướng chủ đầu tư đã được Phòng CM duyệt, còn hiệu lực, không phải đợt đảo (như `001-projects` FR-068), trong phạm vi của bảng. Khối lượng ghi chờ VO là số đã ghi trên các đợt đó, không bao giờ cộng vào đã làm; màn hình MUST nói số này có thể đã được gửi lại ở đợt sau. Số đợt đang chờ Phòng CM duyệt (mọi kỳ, trong phạm vi bảng) MUST được báo và không được tính.
- **FR-050** (Implemented): Tỷ lệ một dòng bằng đã làm lũy kế chia khối lượng hiện hành; vượt 100% MUST hiện đúng số. Dòng có số chờ VO và đã làm không nhỏ hơn khối lượng hiện hành MUST có chữ "Vượt BOQ, chờ VO" (ví dụ BOQ 500, đo 600: đã làm 500, chờ VO 100, 100%, có chữ báo); dòng vượt 100% cũng MUST có chữ báo, không chỉ đổi màu. Dòng "Không có trong BOQ" chỉ hiện nhãn đó. Đơn giá một dòng là trung bình theo khối lượng của các dòng BOQ có đơn giá lớn hơn 0 cùng mã và đơn vị; không có thì lấy đơn giá VO đầu tiên lớn hơn 0; không có nữa là thiếu đơn giá. Tỷ lệ tổng là trung bình có trọng số theo khối lượng hiện hành nhân đơn giá đã quy về VND, mỗi dòng kẹp từ 0 đến 100%; không dòng nào có đơn giá thì mọi dòng nặng như nhau. Dòng có khối lượng hiện hành không dương, hoặc thiếu đơn giá khi dòng khác có giá, MUST hiện kèm lý do, không vào tổng và được đếm. Khối lượng trong đợt QS có mã hoặc đơn vị không có ở BOQ và VO MUST hiện thành dòng riêng "Không có trong BOQ", không vào tổng; dòng BOQ cùng mã vẫn ở lại trong tổng. Dòng chưa có đợt duyệt đến hết tháng MUST hiện "Chưa có số liệu" và được tính là chưa làm trong tổng. Khi cả bảng chưa có đợt duyệt nào đến hết tháng, hoặc mọi dòng đều bị loại, MUST không hiện tỷ lệ tổng (không hiện 0%). Dự án chưa có BOQ hợp đồng có dòng MUST hiện "Chưa có BOQ hợp đồng" thay cho bảng. Ví dụ 500 trên 1,000 m³ hiện 50%.
- **FR-051** (Implemented): Người xem MUST chọn được tháng, mặc định là tháng của đợt đã duyệt mới nhất, chưa có đợt nào thì tháng hiện tại; tháng của một đợt là tháng của ngày kết thúc kỳ, không chia đợt qua nhiều tháng. Đợt điều chỉnh tính vào kỳ của chính nó, nên số của tháng cũ được tính lại theo đợt còn hiệu lực. Bảng MUST hiện số trong tháng và lũy kế đến hết tháng, và mở được hộp thoại liệt kê các đợt QS nguồn của một dòng, chỉ gồm khối lượng, không gồm tiền. Bấm mã đợt trong hộp thoại MUST mở chi tiết đợt QS tương ứng. Bộ lọc "Chỉ hiện dòng cần xem" MUST chỉ giữ các dòng không có trong BOQ, có khối lượng hiện hành bằng 0 hoặc âm, thiếu đơn giá khi dòng khác có đơn giá, vượt BOQ hoặc có khối lượng chờ VO lớn hơn 0. Nếu có từ khóa, dòng còn phải khớp với từ khóa theo mã hoặc mô tả hạng mục.

#### Kế hoạch khối lượng của Phòng CM (Implemented, #741)

Quyết định ủy quyền 23/12/2026 (NICON đã ủy quyền). Nguồn và lý do ở Session 2026-12-23.

- **FR-055** (Implemented): Người có `construction.qs.view`, `construction.qs.plan.manage` và xem được Dự án MUST nhập được khối lượng kế hoạch theo tháng cho từng dòng (mã và đơn vị) của bảng so sánh, trừ dòng "Không có trong BOQ". Số nhập là khối lượng làm trong tháng, từ 0 đến 999,999,999,999, tối đa 6 chữ số thập phân; 0 hoặc để trống là không có kế hoạch cho tháng đó. Tháng nhập MUST nằm trong khoảng 60 tháng trước đến 60 tháng sau tháng hiện tại. PM của Dự án MUST NOT lưu, gửi hoặc bỏ bản nháp của Dự án đó vì PM là người duyệt. Dự án đã hoàn thành hoặc đã hủy MUST NOT nhận lưu, gửi hay duyệt.
- **FR-056** (Implemented): Mỗi bảng so sánh (FR-048) có kế hoạch riêng, đi theo hợp đồng của bảng. Khi bảng tách hoặc gộp, bản kế hoạch thuộc bảng đang giữ hợp đồng đó; không bảng nào giữ thì thuộc bảng đầu tiên. Số của mã hoặc đơn vị không còn trong BOQ của bảng không được tính, màn hình MUST báo số ô như vậy và cho xóa ở tháng còn sửa được. Mỗi bảng có nhiều nhất một bản đang mở (Nháp hoặc Chờ duyệt). Bản nháp mới MUST chép số của bản đang công bố; bản đã công bố MUST NOT bị sửa. Người lập MUST bỏ được bản nháp; bản bỏ giữ lại trong nhật ký, không xóa vĩnh viễn. Lưu, gửi, rút, bỏ và duyệt MUST kiểm tra đồng thời để hai người không ghi đè nhau.
- **FR-057** (Implemented): Từ bản thứ hai, các tháng đã khóa (trước tháng hiện tại theo múi giờ công ty) MUST giống bản đang công bố. Khi lưu và gửi, server MUST lấy lại số của các tháng đã khóa theo bản đang công bố và từ chối số nhập khác ở các tháng đó. Khi duyệt, tháng khóa là tháng lúc gửi, nên duyệt chậm sang tháng sau không làm mất thay đổi đã gửi.
- **FR-058** (Implemented): Gửi duyệt MUST có lý do từ 3 đến 500 ký tự. Bản đầu MUST có ít nhất một số lớn hơn 0; bản sau MUST khác bản đang công bố. Server MUST từ chối khi PM của Dự án không còn hoạt động, thiếu `construction.qs.view` hoặc `construction.qs.plan.approve`, hoặc đã từng lưu hay gửi bản đó. Server MUST từ chối khi một dòng có tổng các tháng lớn hơn khối lượng hiện hành và còn số ở tháng được sửa; kiểm lại khi duyệt.
- **FR-059** (Implemented): Người duyệt là PM của Dự án tại thời điểm duyệt (đổi PM thì việc chờ chuyển sang PM mới), hoặc người được PM ủy quyền duyệt, có `construction.qs.plan.approve`; người đã lưu hay gửi bản đó MUST NOT duyệt. Trả lại MUST có ghi chú từ 3 đến 500 ký tự và đưa bản về Nháp. Người có `construction.qs.plan.manage` trừ PM của Dự án MUST rút được bản đang chờ. Dự án đã đóng chỉ cho rút và trả lại. Việc chờ duyệt MUST hiện ở "Chờ tôi duyệt" và có thông báo trong ứng dụng; người gửi nhận thông báo kết quả. Gửi duyệt, duyệt, trả lại và rút MUST gửi email qua hàng đợi email duyệt chung theo 002 FR-036, với mẫu sửa được và bốn ngôn ngữ; người gửi MUST xem trước email yêu cầu duyệt trước khi gửi, và PM không có email hợp lệ thì server chặn việc gửi (002 FR-042). Lý do gửi và ghi chú trả lại MUST được ghi vào nhật ký hệ thống.
- **FR-060** (Implemented): "So sánh BOQ" MUST hiện theo tháng cho mỗi dòng: kế hoạch trong tháng, lũy kế, tỷ lệ lũy kế trên khối lượng hiện hành (số thật, vượt 100% có chữ báo), và độ lệch bằng tỷ lệ thực tế lũy kế trừ tỷ lệ kế hoạch lũy kế ("Sớm", "Chậm" hoặc "Đúng kế hoạch", kèm số điểm, không chỉ dùng màu). Dòng không có kế hoạch hiện "Chưa lập kế hoạch"; dòng có tổng kế hoạch nhỏ hơn khối lượng hiện hành hiện "Chưa lập đủ"; chưa có bản công bố hiện "Chưa có kế hoạch được duyệt". Dòng có kế hoạch mà chưa có đợt duyệt tính là chưa làm khi bảng đã có đợt duyệt đến hết tháng. Trước tháng đầu có kế hoạch là 0%, sau tháng cuối giữ tổng đã lập. Độ lệch này chỉ để xem: không phải độ chậm tiến độ của 005 và không báo đỏ. Tháng hiện tại MUST ghi rõ là chưa hết tháng.
- **FR-061** (Implemented): Bảng theo tháng MUST có mọi tháng từ tháng đầu đến tháng cuối có kế hoạch hoặc đợt duyệt, gồm tỷ lệ kế hoạch, thực tế trên các dòng có kế hoạch, độ lệch và thực tế toàn BOQ. Tỷ lệ tổng có trọng số theo FR-050, mỗi dòng kẹp từ 0 đến 100%. Kế hoạch và độ lệch chỉ tính dòng đo được (FR-050) và có kế hoạch; khi chưa có đợt duyệt nào đến hết tháng thì thực tế và độ lệch hiện "Chưa có số liệu". Tháng sau tháng hiện tại không có thực tế và độ lệch. Tháng đã qua lúc gửi bản đầu tiên MUST ghi "Lập sau". Người có thêm `proc.boq.view` MUST thấy giá trị gốc, kế hoạch lũy kế và thực tế lũy kế, cùng nhân đơn giá BOQ quy về VND.
- **FR-062** (Implemented): Mọi người xem được bảng so sánh MUST thấy bản công bố đang dùng (số bản, người duyệt, ngày, lý do), lịch sử các bản đã công bố và mở được số của từng bản. Bản đang mở chỉ hiện cho người có `construction.qs.plan.manage` hoặc `construction.qs.plan.approve`.
- **FR-063** (Implemented): Xóa vĩnh viễn Dự án MUST liệt kê và xóa các bản kế hoạch khối lượng của Dự án.

- **FR-064** (Implemented, [#867 mục 4](https://github.com/daonguyen1610/Nihome31042025/issues/867)). Với Dự án Đã hủy, máy chủ MUST từ chối tạo, sửa, gửi, gửi lại, xác nhận đạt tại công trường và duyệt yêu cầu vật tư (MR), kể cả MR sinh từ đề xuất vật tư. Lỗi nêu mã Dự án, trạng thái Đã hủy và việc hồ sơ chỉ còn xem hoặc kết thúc, theo `001-projects` FR-101. Bản nháp giữ nguyên để tra cứu. Vẫn cho xem, hủy hoặc từ chối MR theo quyền, bước và lý do hiện hành. Dự án Hoàn thành giữ quy tắc hiện hành. Nguồn gồm PRD v2 dòng 347, `001-projects` mục Sơ đồ luồng (dòng 62) và `ProcurementService.cs:764–2168`.

  Đối chiếu nguồn ngoài ngày 28/12/2026 giữ quy tắc này. [ServiceTitan, khóa dự án hoàn thành và đã hủy](https://help.servicetitan.com/commercial/docs/lock-completed-and-canceled-projects) buộc phiếu yêu cầu của dự án phải hoàn tất hoặc hủy trước khi hủy dự án, rồi khóa việc thêm và sửa. Vẫn cho hủy và từ chối MR để dọn hồ sơ của dự án đã hủy trước khi có FR-100. Tình huống và các nguồn khác nằm ở `001-projects` FR-100.

  **Kịch bản chấp nhận.** Gửi lại hoặc xác nhận đạt một MR của Dự án Đã hủy trả lỗi nêu mã Dự án và giữ nguyên phiếu. Cùng Dự án đó, người có quyền vẫn hủy được MR ở trạng thái cho hủy hoặc từ chối MR đã trình kèm lý do. Dự án Hoàn thành vẫn chặn hai thao tác này.

- **FR-065** (Implemented, [#922](https://github.com/daonguyen1610/Nihome31042025/issues/922)). Máy chủ chỉ trả danh sách hợp đồng của Dự án trong yêu cầu vật tư, phiếu nhập kho, phiếu xuất kho và cảnh báo vật tư cho người có `crm.contracts.view`. Quyền này cũng áp dụng cho số hợp đồng trên phiên bản BOQ, số hợp đồng và tên nhà cung cấp trên dòng nhập kho. Khi thiếu quyền, màn hình ẩn thông tin hợp đồng và hướng dẫn liên hệ quản trị viên. Sửa phiếu nhập vẫn giữ liên kết với dòng hợp đồng đã chọn. Tham khảo (đọc ngày 29/12/2026): [Procore – Commitments](https://en-gb.support.procore.com/faq/why-can-i-view-the-commitments-tool-but-cannot-see-any-commitments). Người không được cấp quyền không thấy hợp đồng và được hướng dẫn liên hệ quản trị dự án. NICON không nêu điểm này; theo Nguyên tắc X.

- **FR-066** (Implemented, #951): Tab Dự chi MUST thay tab Phiên bản BOQ của trang Cung ứng. Khi đã chọn một dự án, bảng Dự chi nằm trên, lịch sử phiên bản BOQ nằm dưới; khi chưa chọn dự án, chỉ có danh sách phiên bản như trước. Dự chi gồm khối lượng và đơn giá trước VAT của BOQ hợp đồng được chốt theo 005 FR-025 (chưa chốt thì là bản đã duyệt mới nhất), cộng mọi VO đã duyệt (007 FR-059). Không có đối tượng, trạng thái hay bước duyệt riêng. Khi chưa có, màn hình MUST nói thiếu hợp đồng bán ra đã ký, thiếu BOQ hợp đồng đã duyệt, hay BOQ đang theo Mẫu BOQ khác (FR-017, chỉ có tổng tiền, không có dòng). Màn hình MUST ghi "Theo đơn giá BOQ hợp đồng, trước VAT. Đây chưa phải giá vốn dự kiến." và tỷ giá USD/VND đã dùng (007 FR-058).
  - NICON: B17, B24 và PRD v2 dòng 39, 375 (BOQ hợp đồng là ngân sách gốc). Tham khảo (đọc ngày 30/12/2026): [Procore, Set up a Budget](https://v2.support.procore.com/product-manuals/budget-project/tutorials/set-up-a-budget-in-a-new-procore-project), [Lock a Budget](https://v2.support.procore.com/product-manuals/budget-project/tutorials/lock-a-budget). Kết luận: điều chỉnh, NICON muốn "tạo file", hệ thống dựng bảng từ BOQ và cho tải Excel.
- **FR-067** (Implemented, #951): Mỗi dòng là một mã và đơn vị tính; cùng mã khác đơn vị là hai dòng. Các cột khối lượng: Dự chi gốc, Dự chi hiện hành, phần VO tăng chủ đầu tư chưa xác nhận, đã mua, đang làm hợp đồng, và tỷ lệ đã mua chia Dự chi hiện hành. Các cột tiền (VND, trước VAT): đơn giá BOQ (tiền Dự chi hiện hành chia khối lượng, bình quân khi nhiều dòng khác giá), tiền Dự chi hiện hành, và chi phí dự kiến theo 007 FR-059 (tính theo đơn giá hợp đồng mua vào). Giá của mã do VO thêm, và của VO trên mã đã có, theo FR-050. Chi phí dự kiến không theo đơn giá hợp đồng trước VAT MUST có ghi chú như báo cáo tài chính: tạm tính theo giá BOQ, gồm VAT, hoặc chưa có đơn giá (007 FR-056, FR-057). Dòng thiếu đơn giá BOQ MUST ghi "thiếu đơn giá" và không so tiền. Bấm một dòng mở hộp thoại các hợp đồng: số, đối tác, trạng thái (đã ký, đang làm hợp đồng, đã hủy), khối lượng đặt và đã giao; thiếu `crm.contracts.view` thì hộp thoại chỉ báo không có quyền.
  - Hợp đồng mua vào đã ký còn thực hiện tính số lớn hơn giữa khối lượng ký và khối lượng đã giao; hợp đồng đã quyết toán hoặc thanh lý chỉ tính phần đã giao. Khối lượng đã giao là phiếu nhập đã ghi sổ; hợp đồng đo bằng QS thì lấy các đợt QS mua vào đã duyệt có kỳ kết thúc không sau hôm nay, không cộng phiếu nhập của hợp đồng đó. Hàng nhập không gắn hợp đồng được cộng thêm. Hợp đồng chưa ký và chưa hủy vào cột Đang làm hợp đồng, không vào tỷ lệ. Hợp đồng đã hủy vẫn tính phần đã giao. MR và RFQ không phải đã mua. Dự chi hiện hành bằng 0 hoặc âm thì không có tỷ lệ.
  - Hợp đồng đã ký chưa có dòng khối lượng và phụ lục đã duyệt chưa gắn dòng MUST được liệt kê riêng dưới bảng khi hợp đồng còn thực hiện, với giá trị còn lại sau khi trừ QS đã duyệt (bằng 0 thì không liệt kê). Số này đã gồm VAT, không cộng vào tổng.
  - NICON: B18 ("khối lượng đã mua so với Dự chi của CM, tỷ lệ phần trăm"). Tham khảo: [Procore, Standard Budget View](https://v2.support.procore.com/faq-what-are-procores-standard-budget-views) (cam kết đã duyệt tách khỏi phần đang chờ), [Odoo 19, Budgets](https://www.odoo.com/documentation/19.0/applications/finance/accounting/reporting/budget.html). Kết luận: theo.
- **FR-068** (Implemented, #951): Người xem MUST lọc được theo sheet, nhóm, mã hoặc tên và "chỉ hiện mục vượt". Sheet và nhóm của một dòng lấy từ BOQ đã duyệt mới nhất có mã đó. Mã không có trong file BOQ nào mà chỉ do VO thêm vào nhóm Phát sinh; dòng BOQ có khối lượng 0 vẫn ở sheet của nó (FR-039). Mã đã mua hoặc đang làm hợp đồng mà không có trong Dự chi vào nhóm Ngoài Dự chi. Tổng nhóm chỉ cộng tiền vì đơn vị khác nhau.
  - NICON: B18 ("lọc theo từng đối tượng trong bảng Dự chi"). Tham khảo: [Procore, Standard Budget View](https://v2.support.procore.com/faq-what-are-procores-standard-budget-views) (xem ngân sách theo nhóm mã). Kết luận: theo.
- **FR-069** (Implemented, #951): Mục vượt là dòng có khối lượng đã mua lớn hơn Dự chi hiện hành (kể cả mua khi Dự chi bằng 0 hoặc âm, và mã Ngoài Dự chi), hoặc chi phí dự kiến lớn hơn tiền Dự chi. Khối lượng so trên số chưa làm tròn. Tiền so sau khi làm tròn đến đồng và bỏ qua chênh lệch do làm tròn (một đồng mỗi hợp đồng); dòng giảm trừ có tiền âm được so như 0. Dòng vượt MUST được cảnh báo bằng chữ và màu, màn hình không chặn thao tác. Dòng có cả hợp đồng cung ứng và thầu phụ đã ký MUST có ghi chú rằng khối lượng có thể được đếm hai lần. Khi dự án chỉ có một BOQ hợp đồng mà khối lượng của BOQ đang làm hạn mức yêu cầu vật tư khác Dự chi (tải lại BOQ sau khi bản gốc đã chốt), màn hình MUST nói rõ, và dẫn tới trang Phát sinh (VO) khi người xem có `construction.variation-orders.view`.
  - NICON: B24 ("đánh dấu hạng mục vượt hoặc đúng kế hoạch"). Tham khảo: [Odoo 19, Budgets](https://www.odoo.com/documentation/19.0/applications/finance/accounting/reporting/budget.html) đánh dấu dòng vượt ngân sách. Kết luận: theo, không thêm chỗ chặn.
- **FR-070** (Implemented, #951): Xem Dự chi cần `proc.boq.view` và xem được dự án; quyền này cho thấy mọi khối lượng, đơn giá BOQ, tiền Dự chi và cảnh báo theo khối lượng. Chi phí dự kiến và tiền của hợp đồng chưa phân bổ cần thêm `proc.contract-lines.view`; khi thiếu, cảnh báo và bộ lọc chỉ theo khối lượng và màn hình MUST nói rõ. Số hợp đồng và tên nhà cung cấp cần thêm `crm.contracts.view` (FR-065). Thiếu quyền thì máy chủ không trả trường đó. Không thêm quyền mới.
  - NICON: B17, B18, B24. Tham khảo: [Procore, Commitments](https://en-gb.support.procore.com/faq/why-can-i-view-the-commitments-tool-but-cannot-see-any-commitments) (quyền cấp theo công cụ). Kết luận: điều chỉnh, theo quyền chứ không theo phòng ban.
- **FR-071** (Implemented, #951): Người xem được Dự chi MUST tải được toàn bộ bảng (không theo bộ lọc) ra Excel theo một trong bốn ngôn ngữ, có cột cảnh báo, chỉ gồm các cột họ được xem; tiền chưa phân bổ nằm ở dòng riêng, cột "Số tiền gồm VAT". Mỗi lần xuất ghi nhật ký. Phòng CM MUST mở được cùng màn này từ khu vực Khối lượng và chi phí, không có màn thứ hai.
  - NICON: B24 ("Dự chi của dự án theo mẫu của hệ thống"). Tham khảo: [Procore, Budget](https://v2.support.procore.com/product-manuals/budget-project) (xuất ngân sách ra Excel). Kết luận: theo.


### Key Entities

- **Kế hoạch khối lượng** (Implemented): theo dự án và bảng so sánh, số bản, trạng thái, lý do, người lập, sửa cuối, gửi, duyệt; mỗi dòng là mã hạng mục, đơn vị, tháng, khối lượng.
- **Dự báo khối lượng còn cần** (Implemented): theo dự án và mã vật tư. Số còn cần, đơn vị, đã dùng và BOQ lúc ghi, người ghi, thời điểm. Chỉ ghi thêm.

- **Vendor**: nhà cung cấp hoặc thầu phụ, loại, liên hệ, hồ sơ năng lực, đánh giá.
- **ProjectBoqWorkbook, BoqTemplate, BOQ version**: workbook theo phiên bản, mẫu, sheet, dòng, trạng thái duyệt.
- **Input price quote**: báo giá nhà cung cấp làm giá đầu vào, gắn nhóm công việc Cung ứng.
- **Rfq, RfqQuote, Award**: RFQ, báo giá của nhà cung cấp, bảng so sánh, phân bổ trao thầu.
- **MaterialRequest**: yêu cầu vật tư với hạn mức A đã ghi.
- **Mức trần BOQ**: cài đặt hệ thống chọn Cảnh báo hoặc Chặn; hợp đồng mua vào ghi chế độ và các dòng vượt lúc gửi duyệt.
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
- **SC-007**: 0 số âm, chữ trong ô số hoặc kết quả công thức lỗi trở thành khối lượng, đơn giá hoặc thành tiền được lưu, trừ mẫu BMA, nơi khối lượng âm của mọi dòng được lưu theo FR-041.
- **SC-008**: 0 RFQ trao thầu được khi thiếu số báo giá tối thiểu (FR-008a) mà thiếu loại lý do, giải trình hoặc tài liệu, kể cả qua API. 100% RFQ đủ số tối thiểu vẫn trao thầu như trước. 0 tài liệu giải trình hiện trên cổng nhà cung cấp. Người phát hành thấy cảnh báo trước khi phát hành trong 100% RFQ mời ít hơn số tối thiểu.
- **SC-009**: 0 máy đổi nơi giữ trước khi người nhận xác nhận, 0 máy có hai phiếu điều chuyển cùng chờ, 0 máy đang sửa điều chuyển được, kể cả qua API. 100% máy có chu kỳ có hạn kế tiếp bằng ngày xong cộng chu kỳ sau khi ghi bảo trì.
- **SC-010**: Với BOQ nhiều sheet, người xem tới được một hạng mục bất kỳ bằng một lần chọn tab và cuộn trong khung của nhóm đó; tổng thành tiền của các tab sheet và tab Khác bằng tổng thành tiền các dòng; 0 dòng bị mất khi đổi tab. Ở 390px không có cuộn ngang của cả trang.
- **SC-011**: Hợp đồng thầu phụ có một dòng vượt đơn giá ngân sách và một dòng vượt khối lượng cộng dồn: khối Mức trần BOQ nêu đúng hai dòng; chế độ Chặn không cho gửi duyệt và chế độ Cảnh báo cho gửi, kèm bản ghi lúc gửi; sau khi sửa về trong mức trần, cả hai chế độ gửi được và khối báo trong mức trần. Trao thầu RFQ vượt mức trần bị chặn ở chế độ Chặn và không tạo hợp đồng.
- **SC-012**: Với file BMA mẫu (23 sheet: 19 hạng mục, 3 VO, 1 GIẢM GIÁ; 859 hạng mục, gồm 858 dòng có Đơn vị và một dòng HVAC không có Đơn vị nhưng có khối lượng và đơn giá; 124 hạng mục chưa có đơn giá; 8 dòng khối lượng âm), QS upload xong trong một lần chọn mẫu, chọn file, xác nhận, lưu; số hạng mục, số dòng chưa có đơn giá và số dòng âm khớp với file; tổng BOQ bằng tổng cột Thành tiền của các hạng mục (66,531,755,147.07); mở được tab của bất kỳ sheet nào bằng một lần bấm; BOQ còn 124 dòng chưa có giá gửi duyệt được khi tích xác nhận và bị từ chối khi không tích.

- **SC-013** (Implemented, #951): Với một dự án có BOQ hợp đồng, người xem biết được hạng mục nào đã mua vượt trong một màn hình, không phải mở từng hợp đồng. Số Dự chi hiện hành và chi phí dự kiến trên màn này bằng số ở báo cáo chi phí của Tài chính.

## Assumptions
- Mức trần #643 (rủi ro đã ghi nhận): khối lượng cộng chung hợp đồng Cung ứng và Thầu phụ trên cùng một dòng BOQ (quyết định 17/12/2026). NICON thường mua bê tông tươi (Cung ứng) và thuê thầu phụ nhân công đổ cho cùng hạng mục, nên khối lượng đếm hai lần và báo vượt dù không mua quá. Chế độ mặc định là Cảnh báo; ADMIN chọn bật Chặn khi vận hành (nguyên tắc III), nên chỉ bật sau khi NICON tách các dòng như vậy trong BOQ.
- Mức trần #643: tạo hoặc sửa dòng hợp đồng, gửi duyệt hợp đồng và trao thầu dùng cùng khóa Dự án. Máy chủ giữ khóa từ lúc kiểm đến khi lưu. Tỷ giá USD của dòng BOQ lấy theo ADMIN, còn tỷ giá của dòng trao thầu lấy theo báo giá, nên giá quy đổi có thể lệch nhẹ. Người duyệt thấy bản ghi lúc gửi.

- Hạn mức A do Admin đặt ở Cài đặt. Hạn mức vật tư và hạn mức B của VO (`007-finance`) là hai cấu hình riêng.
- BOQ trên web chỉ đọc. Mọi sửa đổi đi qua file Excel và phiên bản mới.
- Ban giám đốc dùng quyền `proc.rfqs.award` ở bước duyệt khi vượt A hoặc A để trống. Loại lý do khi thiếu báo giá theo FR-008a (issue #523, #893). Cung ứng chọn tài liệu chưa gắn trong nhóm Cung ứng của dự án. Báo giá còn hiệu lực là báo giá chưa rút và chưa quá hạn. Danh sách nhà cung cấp được duyệt theo FR-054.
- **Implemented** (Quyết định ủy quyền 28/12/2026): yêu cầu thiết bị và nhân công đi cùng hạn mức A như vật tư, theo `005-construction` FR-023a.
- Phiếu máy và nhân công gửi mới hoặc gửi lại đi qua Chỉ huy trưởng rồi duyệt chi theo `005-construction` FR-023a và FR-023b.

## Yêu cầu khách hàng chưa giao (Target)

Nguồn: PRD v2 và `Gop_y_lap_trinh_v2` trong `docs/Nicon/MoMs/2026-11-19/`, họp 31/10/2026. Đây là yêu cầu của khách, không phải hành vi đã giao.

- **Target** (#643, họp 12/12/2026): Tiến độ thi công tính theo % khối lượng đã làm trên BOQ hợp đồng (ví dụ 500 trên 1,000 m³ bê tông là 50%). Mẫu BMA đã có cột Dự trù và Mã công tác (User Story 12); so sánh theo từng dòng BOQ ở FR-048 đến FR-051 (#741).
- **Target** (#643, họp 12/12/2026): Dashboard dự án so khối lượng, chi phí và tiến độ với BOQ hợp đồng. Khối lượng và giá trị đã được duyệt ở FR-048 đến FR-051 và kế hoạch khối lượng ở FR-055 đến FR-063 (#741); Dự chi ở FR-066 đến FR-071 (#951), chi phí so với Dự chi ở 007 FR-059.
- **Target** (#643, họp 12/12/2026): Đọc BOQ theo mẫu của chủ đầu tư khác với mẫu BMA. Mẫu BMA đã có (User Story 12); các mẫu khác chờ file thực tế.
- **FR-052** (Implemented): Yêu cầu vật tư, thiết bị và nhân công MUST được gửi trước ngày cần ít nhất số ngày do ADMIN đặt ở **Cài đặt** (mặc định 7, số nguyên từ 7 đến 90 theo QT-05 bước 6). Máy chủ từ chối giá trị ngoài khoảng này và giữ nguyên cài đặt. Số ngày báo trước bằng ngày cần trừ ngày gửi, tính theo ngày lịch ở múi giờ hệ thống. Đủ số ngày là đạt; thiếu một ngày là gửi gấp. Gửi gấp không bị chặn, nhưng người gửi MUST nhập lý do từ 3 đến 2,000 ký tự; thiếu lý do thì máy chủ từ chối, giữ nguyên phiếu và nêu số ngày còn lại cùng số ngày cần có. Lý do (tính sau khi bỏ khoảng trắng đầu cuối), số ngày còn lại, số ngày yêu cầu lúc gửi, người gửi và thời điểm MUST được lưu trong lịch sử phiếu; người duyệt MUST thấy ghi chú gửi gấp trước khi quyết định, kể cả khi quyết định ngay từ danh sách; phiếu trả về được kiểm lại khi gửi lại. Lưu nháp không cần lý do; phiếu chờ VO chỉ kiểm khi được gửi đi; phiếu đã gửi trước quy tắc này không đổi; ngày cần đã qua bị từ chối với cả ba loại phiếu. Ngày cần là một ngày lịch: phiếu cần trong hôm nay gửi được đến hết ngày theo múi giờ hệ thống, tính là gửi gấp và cần lý do (Quyết định ủy quyền 28/12/2026, [#867 mục 11](https://github.com/daonguyen1610/Nihome31042025/issues/867); thay quy tắc giờ của #752). Nguồn: Bộ quy trình dòng 215. Ngày cần chỉ chặn khi lưu và gửi. Ngày cần qua đi trong lúc đề xuất vật tư chờ Chỉ huy trưởng kiểm tra thì Chỉ huy trưởng vẫn duyệt được: MR giữ ngày cần, lý do gửi gấp và lịch sử rồi đi tiếp tới người duyệt chi; phiếu bị trả lại thì người đề xuất chọn ngày từ hôm nay trở đi trước khi gửi lại (Quyết định ủy quyền 30/12/2026; NICON chỉ yêu cầu báo trước khi gửi, không nói bước kiểm tra; Odoo cho đặt hàng RFQ đã quá hạn, Procore chỉ nhắc người duyệt quá hạn).
- **FR-053** (Implemented): Yêu cầu báo giá ở trạng thái nháp MUST hiện số nhà cung cấp đang hoạt động và đã được duyệt trong số được mời, cảnh báo khi ít hơn số báo giá tối thiểu (FR-008a), ghi rõ nhà cung cấp đã ngừng. Trên form, nhà cung cấp đã ngừng đang được chọn MUST bỏ chọn được và không chọn lại được; lưu và phát hành vẫn bị chặn cho đến khi bỏ chọn (#752).
- **FR-054** (Implemented, issue #752): Cung ứng chỉ được hỏi giá và mua từ nhà cung cấp trong danh sách được duyệt (M-11, QT-09 bước 2). Nhà cung cấp dùng được khi vừa đang hoạt động vừa được duyệt. Nhà cung cấp mới chưa được duyệt. Người có quyền `proc.vendors.approve` (mặc định: Trưởng phòng Cung ứng; Admin có sẵn) duyệt hoặc thu hồi; không duyệt được nhà cung cấp đang ngừng; bắt buộc ghi chú từ 3 đến 1,000 ký tự (căn cứ đánh giá khi duyệt, lý do khi thu hồi); mỗi lần duyệt hoặc thu hồi được lưu thành một dòng lịch sử gồm người, thời điểm và ghi chú, cùng giao dịch với việc đổi trạng thái. Máy chủ từ chối nhà cung cấp chưa duyệt khi lưu nháp và phát hành yêu cầu báo giá, nhập báo giá, chấm điểm và trao thầu (mã `RFQ_VENDOR_NOT_APPROVED`, nêu tên; nhà cung cấp đã ngừng thì báo `RFQ_VENDOR_INACTIVE` trước). Cổng báo giá, tải tài liệu và gửi lại thư mời coi nhà cung cấp chưa duyệt như đã ngừng và không cho nhà cung cấp biết lý do nội bộ. Máy chủ cũng từ chối nhà cung cấp chưa duyệt khi tạo hợp đồng mua vào hoặc đổi nhà cung cấp trên hợp đồng; hợp đồng đã lưu nhà cung cấp đó vẫn sửa được. Hợp đồng mua chưa ký thì không gửi xem xét và không chuyển sang Đã ký được khi nhà cung cấp chưa duyệt hoặc đã ngừng (mã `CONTRACT_VENDOR_UNUSABLE`): duyệt lại nhà cung cấp hoặc hủy hợp đồng. Sửa tên công ty hoặc mã số thuế của nhà cung cấp đã duyệt thì bỏ trạng thái duyệt ngay và ghi một dòng lịch sử, vì việc duyệt dành cho đúng pháp nhân đó. Nhà cung cấp độc quyền chỉ được miễn số báo giá tối thiểu (FR-008a), vẫn phải được duyệt. Thu hồi sau khi đã phát hành có tác dụng như ngừng hoạt động: link báo giá dừng, không nhận báo giá mới, báo giá đã có vẫn xem được nhưng không đếm, không chấm, không trao; duyệt lại thì dùng được lại. Hợp đồng đã ký, giao hàng và thanh toán đã có không đổi. Ngừng hoạt động không xoá việc đã duyệt. Khi nâng cấp, nhà cung cấp đang hoạt động được ghi là đã duyệt với ghi chú "Chuyển từ danh sách đang hoạt động, chưa có phiếu BB-10"; nhà cung cấp đã ngừng chưa được duyệt. Phiếu đánh giá BB-10 là việc riêng: khi chưa có, ghi chú duyệt thay cho kết quả hội đồng đánh giá của QT-09 bước 6. Số báo giá tối thiểu ở FR-008 và FR-053 chỉ đếm nhà cung cấp dùng được. Giá đầu vào của gói thầu (nhập giá tham khảo, không mua hàng) không đòi duyệt. Quyết định theo uỷ quyền ngày 24/12/2026; biểu mẫu ISO 2018 để Tổng Giám đốc ký danh sách, còn quy trình 19/11 (mới hơn) giao Trưởng phòng Cung ứng.
- **FR-054a** (Implemented; Quyết định ủy quyền 28/12/2026): người tạo nhà cung cấp MUST NOT duyệt chính nhà cung cấp đó; một người khác giữ `proc.vendors.approve` duyệt. Nhà cung cấp đã duyệt giữ nguyên.
- **FR-054b** (Implemented; Quyết định ủy quyền 28/12/2026): trình yêu cầu vật tư hoặc đề xuất nguồn lực MUST bị chặn khi dòng BOQ được chọn chưa có đơn vị (`400 BOQ_LINE_UNIT_MISSING`, nêu tên dòng), vì không mua được và không so được số lượng không có đơn vị. Phiếu đã trình trước luật này giữ nguyên. Từ #893, phát hành RFQ MUST bị chặn với cùng mã khi có dòng thiếu đơn vị, thông báo nêu tên dòng và cách sửa (duyệt phiên bản BOQ mới có đơn vị, sửa RFQ Nháp và chọn lại dòng), vì nhà cung cấp không báo giá được số lượng không có đơn vị ([Odoo 19 bắt dòng mua có đơn vị](https://github.com/odoo/odoo/blob/19.0/addons/purchase/models/purchase_order_line.py)); lưu Nháp vẫn được, RFQ đã phát hành giữ nguyên.
- **Target**: Đánh giá nhà cung cấp mỗi quý và sau mỗi dự án theo 5 nhóm tiêu chí, thang 1 đến 10 (BB-10). Mỗi nhóm hàng chính có ít nhất 3 nhà cung cấp. Đánh giá do Cung ứng cùng hội đồng (BGĐ, Trưởng bộ phận Cung ứng, PM, Trưởng bộ phận Kinh doanh, Kế toán trưởng) thực hiện (QT-09 bước 7).
- **Target**: Tab Hợp đồng ở Cung ứng cho hợp đồng với nhà cung cấp, từ báo giá đến quản lý hợp đồng (họp 31/10/2026).
- Quy tắc BOQ từ họp 31/10/2026: mỗi dự án một BOQ gốc; dự thầu thì là BOQ dự thầu, trúng thì thành BOQ hợp đồng, không tạo file mới. Phải hiện đủ mọi sheet. Khối lượng và đơn giá phải liên kết được với module khác. BOQ vào hệ thống bằng tệp (theo mẫu, hoặc Mẫu BOQ khác kèm tổng tiền nhập tay), không nhập từng dòng trên web; sửa BOQ thì tải bản mới (Quyết định ủy quyền 28/12/2026; #575, #576).
- ADMIN có thể để trống hạn mức A. Khi để trống, áp dụng FR-010a và FR-018a.

## Bằng chứng từ workbook BOQ của khách

Nguồn: sáu workbook trong `docs/Nicon/BOQ/`. Đây là bằng chứng khám phá, không phải một schema được duyệt (hiến pháp, Customer evidence).

- Số sheet và cách đặt tên khác nhau theo công trình: GNF có 23 sheet (bìa, tổng hợp, từng nhà, từng hạng mục hạ tầng, từng hệ cơ điện); trọn gói có 33 sheet (bìa, tổng, tóm tắt, thiết kế và xin phép, chuẩn bị, từng nhà, điện, HVAC, danh mục vật tư); CSA có 17 sheet (3 Bill, bảng đơn giá, vật tư); các file còn lại gồm 1 đến 18 sheet.
- Sheet tổng hợp có chi phí trực tiếp (xây dựng, hạ tầng, cơ điện) và chi phí gián tiếp theo tỷ lệ (bảo hiểm và bảo lãnh 1%, chi phí công trường 3%, quản lý phí 2%, tổng 6%), tiền VND và USD với tỷ giá nhập tay, nhãn song ngữ Anh và Việt, đơn vị "Lot" cho từng hạng mục.
- Ghi chú trên dòng có thể mang điều kiện kỹ thuật (ví dụ cấp xưởng và hạng sản xuất phục vụ PCCC). Công thức, ô gộp và sheet bìa phổ biến.
- Hệ quả: import cố định theo mẫu (user guide 3.0.2) chưa phủ các layout này; trình nhập nhiều sheet tổng quát vẫn là **Target** (xem user guide 3.5). Họp 31/10/2026: phải hiện đủ mọi sheet; khối lượng và đơn giá phải liên kết được với module khác.

## Liên kết

- Module liên quan: `001-projects` (nhóm công việc yêu cầu giá đầu vào), `002-crm-sales` (báo giá), `003-design` (IFC), `005-construction`, `007-finance`, `009-reports-kpi`.
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 10 và 11.

## Quản lý cung ứng và Mua hàng

### FR-072. Tên mục, Việc của tôi và Kế hoạch cung ứng cho mọi dự án (Implemented, #957)

- Mục menu và tiêu đề trang "Kiểm soát cung ứng" MUST đổi thành "Quản lý cung ứng" ở cả bốn ngôn ngữ. Địa chỉ `/admin/procurement-control` giữ nguyên.
- Nhóm Cung ứng MUST còn đúng bốn mục: Tổng quan, Quản lý cung ứng, Mua hàng, Quản lý nguồn lực. Tổng quan là trang đã giao ở #952, không làm trang mới.
- Trang Tổng quan Cung ứng MUST có hai nút, hiện khi có `work.packages.view`:
  - "Việc của tôi" mở `/admin/my-work`, gồm mọi việc của người dùng, không chỉ việc Cung ứng.
  - "Kế hoạch cung ứng" mở `/admin/work-packages/projects` với bộ lọc phòng ban đặt sẵn là Cung ứng. Người dùng bỏ được bộ lọc. Không tìm thấy nhóm Cung ứng thì mở danh sách không lọc. Bộ lọc này MUST NOT quyết định quyền xem.
- NICON: dòng 64; image4 ghi "Bổ sung mục tổng quan: Giống P.Thiết kế".
- Tham khảo:
  - [Procore, My Open Items](https://v2.support.procore.com/faq-what-is-my-open-items): một danh sách mọi việc giao cho mình từ nhiều công cụ, lọc theo dự án và loại việc.
- Kết luận: điều chỉnh. Người mua hàng có việc ở hai phòng phải thấy đủ tại một nơi; danh sách riêng cho Cung ứng sẽ giấu việc còn lại. Kế hoạch dùng nhóm công việc theo `001-projects` FR-105, không thêm loại bản ghi.
- Quyền: không đổi. Dữ liệu: migration `ProcurementWorkspaceWording` sửa nhãn đã lưu, chỉ khi ADMIN chưa đổi.

### FR-073. Ngày cần vật tư không thay ngày trong kế hoạch (Implemented, #957)

- Tình huống: nhóm công việc có hạn 20/01, yêu cầu vật tư đã duyệt cần hàng ngày 15/01.
- Kế hoạch cung ứng MUST lấy ngày và % từ nhóm công việc. Ngày cần của yêu cầu vật tư MUST hiện thành danh sách riêng, chỉ đọc, cạnh kế hoạch trên tab Tổng quan của dự án (FR-076). Hệ thống MUST NOT tự sửa ngày của bên nào và MUST NOT cộng yêu cầu vật tư vào %.
- NICON: dòng 64 (kế hoạch) và 76 (thời gian cần để Cung ứng theo dõi).
- Tham khảo:
  - [Procore Materials, Overview](https://v2.support.procore.com/en-gb/process-guides/materials-user-guide-with-project-financials/ordering-overview): ngày giao dự kiến nằm trên đơn hàng.
- Kết luận: theo, hiện cả hai và giữ nguồn của từng ngày. FR-105 đã chốt yêu cầu vật tư không có %.
- Quyền: `work.packages.view` cho kế hoạch, `proc.material-requests.view` cho ngày cần. Dữ liệu: không đổi.

### FR-074. Bỏ ba tab nhưng giữ chỗ xử lý (Implemented, #957)

- Thanh tab của Quản lý cung ứng, khi chọn và chưa chọn dự án, MUST NOT còn Máy và nhân công đã duyệt, Cảnh báo vật tư, Hồ sơ IFC nhận.
- Ba màn hình cũ MUST vẫn mở được tại `?tab=resources`, `?tab=alerts`, `?tab=ifc` với quyền, phạm vi và thao tác như hiện nay, có tiêu đề riêng và nút về Tổng quan. Liên kết cũ MUST NOT rơi sang tab khác.
- Lối vào thay thế là ô "Việc cần xử lý" ở hai nơi: tab Tổng quan của dự án, và khối Cung ứng dùng chung của trang chủ với Tổng quan phòng ban. Có ba ô, mỗi ô chỉ hiện khi có quyền xem:
  - Máy và nhân công chờ gắn hợp đồng (`AwaitingContract`), `proc.resource-requests.view`.
  - Cảnh báo vật tư đang mở (`Open`, ô này đã có ở khối dùng chung), `proc.material-alerts.view`.
  - Hồ sơ IFC chờ tôi xác nhận (`pending`), `proc.ifc.view`.
- Số trên ô MUST bằng số dòng của danh sách mở ra (`009-reports-kpi` FR-021). Trong danh sách, người dùng đổi được bộ lọc để thấy hồ sơ đã gắn hợp đồng hoặc đã xác nhận.
- Người chỉ có quyền của một trong ba màn hình này, khi bấm Quản lý cung ứng, MUST vào thẳng màn hình đó, không gặp trang trống.
- NICON: dòng 65; image4 gạch ba tab, ghi "Bỏ".
- Tham khảo:
  - [Procore, My Open Items](https://v2.support.procore.com/faq-what-is-my-open-items): việc chờ xử lý được dẫn từ danh sách việc.
  - Không tìm được trang Procore nào nói về bỏ một công cụ khi còn hồ sơ mở, nên phần giữ màn hình dựa vào mã nguồn.
- Kết luận: điều chỉnh. Ba màn xử lý vẫn mở từ các ô việc trên trang chủ. Thông báo phát hành IFC mở màn Hồ sơ IFC nhận.
- Quyền, API, dữ liệu: không đổi. Số đếm dùng API danh sách có sẵn (`ProcurementRegisterService`).

### FR-075. Nguồn của yêu cầu vật tư (Implemented, #957)

- Tab Yêu cầu vật tư MUST ghi nguồn của từng phiếu: "Từ đề xuất công trường" kèm mã và liên kết khi người xem có `construction.resource-request.view`, hoặc "Lập trực tiếp". Phiếu chờ VO giữ nguồn của phiếu được tách, kể cả sau khi trình lại.
- Phòng CM phát hiện thiếu vật tư thì dùng một trong hai đường đã có: đề xuất nguồn lực (cần `construction.resource-request.create`) hoặc phiếu trực tiếp (cần `proc.material-requests.manage`, PM đang có). Cả hai qua Chỉ huy trưởng kiểm tra rồi người duyệt chi (FR-010a). Không có luồng thứ ba cho Phòng CM.
- Giữ nút lập phiếu trực tiếp cho người có quyền, hiện là nút phụ. Hướng dẫn trên tab MUST nói phiếu thường đến từ công trường và Phòng CM. ADMIN thu quyền trong ma trận vai trò nếu muốn Cung ứng không tự lập phiếu.
- NICON: dòng 65; image4 "Link từ BCH công trường/CM".
- Tham khảo:
  - [Procore Materials, Request and Issue Overview](https://en-gb.support.procore.com/products/online/user-guide/project-level/materials/reuse): yêu cầu vật tư cho công trường được duyệt, lấy từ kho hoặc phải đặt mua.
- Kết luận: điều chỉnh. Nguồn chính đúng như NICON nêu. Đóng đường trực tiếp sẽ khóa phiếu Nháp và phiếu bị trả về, vì sửa và gửi lại dùng cùng quyền đó.
- Dữ liệu: API trả mã và ID đề xuất gốc cho người có quyền xem. Hệ thống tìm đề xuất qua `HandoffEntityType` và `HandoffEntityId`. Với phiếu tách, hệ thống lần theo mã phiếu gốc trong lịch sử.

## Trang của từng dự án

### FR-076. Bốn tab: Tổng quan, Kiểm soát nguồn lực, Dự chi, Yêu cầu vật tư (Implemented, #957)

- Khi đã chọn dự án, Quản lý cung ứng MUST có bốn tab theo thứ tự trên. Mở dự án không kèm `tab` thì vào Tổng quan. `?tab=boq` và `?tab=requests` giữ nghĩa cũ, gồm cả liên kết từ Phòng CM.
- Tổng quan MUST gồm bốn khối, mỗi khối theo quyền riêng:
  - Kế hoạch cung ứng: nhóm công việc của Cung ứng trong dự án, với hạn, %, trễ hạn và nút mở kế hoạch.
  - Việc của tôi: đầu việc giao cho người đăng nhập thuộc các nhóm công việc đó. Việc mình giao cho người khác không hiện.
  - Yêu cầu vật tư cần giao: phiếu Đã duyệt hoặc đã nhập một phần, xếp theo ngày cần, ghi chữ "Quá hạn" khi qua ngày, có lựa chọn "Giao cho tôi".
  - Việc cần xử lý: các ô ở FR-074.
- Khối tải lỗi MUST báo lỗi và cho thử lại riêng, không làm hỏng khối khác. Khách hàng và quản lý dự án đã có trên thanh dự án, không lặp lại.
- Kiểm soát nguồn lực MUST dùng cùng số liệu, API và bộ lọc của Dự chi (sheet, nhóm, mã hoặc tên, chỉ mục vượt), nhưng chỉ hiện mã, tên, đơn vị, Dự chi hiện hành, đã mua, đang làm hợp đồng, tỷ lệ % và cảnh báo vượt. Bấm một dòng mở hộp thoại hợp đồng như FR-067. Tab này không có cột tiền, nút xuất Excel hay lịch sử BOQ.
- Dự chi MUST giữ nguyên bảng đủ cột, xuất Excel và lịch sử BOQ theo FR-066 đến FR-071. Cùng một dòng, hai tab MUST cho cùng khối lượng, tỷ lệ và cờ vượt.
- NICON: dòng 66.
- Tham khảo:
  - [Procore, Standard Budget View](https://v2.support.procore.com/faq-what-are-procores-standard-budget-views): cam kết đã duyệt tách khỏi phần đang chờ; cách xem ngân sách tùy chỉnh được trên cùng ngân sách.
  - [Odoo 19, Budgets](https://www.odoo.com/documentation/19.0/applications/finance/accounting/reporting/budget.html): dòng mua vượt ngân sách được tô đỏ.
- Kết luận: theo. Một phép tính, hai cách xem. Không bỏ cột đã mua khỏi Dự chi vì Phòng CM dùng cùng màn hình để đánh dấu mục vượt (B24).
- Quyền: `proc.boq.view` cho hai tab số liệu, các quyền khác như FR-070. Người không có `proc.boq.view` vẫn mở được Tổng quan với khối mình có quyền. Dữ liệu và API: không đổi.

## Mua hàng và Quản lý nguồn lực

### FR-077. Quản lý nguồn lực (Implemented, #957)

- Hai mục menu Nhà cung cấp / Thầu phụ và Máy móc, thiết bị MUST gộp thành mục "Quản lý nguồn lực" ngang hàng trong nhóm Cung ứng. Trang có hai tab, mỗi tab giữ địa chỉ cũ: `/admin/vendors` và `/admin/equipment`.
- Mỗi tab MUST theo quyền riêng: `proc.vendors.view`, `proc.equipment.view`. Chỉ có một quyền thì mục menu mở thẳng danh mục đó. Không có quyền nào thì mục không hiện. Không cần chọn dự án.
- Liên kết chi tiết nhà cung cấp và `/admin/equipment?id=` MUST mở đúng hồ sơ như trước.
- NICON: dòng 67; image2 gạch hai mục menu, ghi "Bổ sung tab Quản lý nguồn lực".
- Tham khảo:
  - [Procore, Equipment permissions](https://v2.support.procore.com/product-manuals/equipment-company/permissions) và [Directory permissions](https://v2.support.procore.com/product-manuals/directory-company/permissions): hai danh mục cấp công ty, phân quyền tách nhau.
- Kết luận: theo, đặt thành mục menu thay vì tab trong Mua hàng. Chỉ huy trưởng có quyền xem máy nhưng không làm mua hàng, và hai danh mục không thuộc dự án nào (`010-platform` FR-063).
- Dữ liệu: không đổi. Dùng lại cơ chế gộp tab của nhóm Tài chính (`permittedTabs`, `FinanceTabs`).

### FR-078. Mua hàng (Implemented, #957)

- "Thực hiện mua hàng" MUST đổi thành "Mua hàng" ở menu, tiêu đề và đường dẫn trang. Mục menu RFQ và so sánh giá MUST bỏ khỏi menu trong cùng thay đổi.
- Mua hàng MUST có bốn tab: RFQ và so sánh giá, Dòng hợp đồng, Nhập / xuất kho, Đánh giá nhà cung cấp. Tab RFQ mở trang `/admin/procurement-control/rfqs` hiện có và giữ dự án đang chọn. Mọi tham số cũ của trang RFQ giữ nguyên.
- Mục Mua hàng MUST hiện khi người dùng mở được ít nhất một tab, và mở tab đầu tiên họ có quyền. Người chỉ có `proc.rfqs.view` MUST vào được RFQ. Điều kiện của ba tab còn lại giữ như hiện nay.
- Liên kết Thực hiện mua hàng cũ thiếu tham số tab mặc định mở Dòng hợp đồng nếu có quyền. Khi chuyển sang RFQ, bỏ bộ lọc trạng thái và số trang của tab cũ.
- NICON: dòng 64, 67, 68; image1, image2.
- Tham khảo:
  - [Odoo 19, Requests for quotation](https://www.odoo.com/documentation/19.0/applications/inventory_and_mrp/purchase/manage_deals/rfq.html): RFQ và đơn mua nằm trong cùng ứng dụng Purchase; RFQ được xác nhận thành đơn mua.
- Kết luận: theo. Theo quyền mặc định, Design Manager có quyền RFQ nhưng không có `proc.contract-lines.view`, nên đặt RFQ sau điều kiện cũ của trang sẽ khóa người này.
- Quyền và dữ liệu: không đổi.

## Báo giá và hợp đồng nhà cung cấp

### FR-079. Tệp báo giá và so sánh (Implemented, #957)

- Giữ cách nhập hiện có: đính kèm tệp báo giá rồi nhập đơn giá từng dòng. Báo giá chỉ có tệp MUST NOT vào bảng so sánh và MUST NOT được chọn.
- Nhà cung cấp chỉ gửi một tổng tiền: Cung ứng lưu tệp, yêu cầu tách giá theo dòng rồi nhập. Hệ thống MUST NOT tự chia tổng tiền. Biểu mẫu MUST nói rõ điều này cạnh ô tải tệp.
- Bảng so sánh MUST cho mở tệp của báo giá hiện hành ngay tại cột của nhà cung cấp đó.
- Thẻ hợp đồng có nút "Mở RFQ và so sánh báo giá".
- NICON: dòng 68; image1 "Giữ mục này ở đây".
- Tham khảo:
  - [Procore, Submit a Bid on Behalf of a Bidder](https://support.procore.com/products/online/user-guide/project-level/bidding/tutorials/submit-a-bid-on-behalf-of-a-bidder): điền bảng giá, báo giá gốc là tệp đính kèm.
  - [BuildingConnected, Bid Leveling](https://support.buildingconnected.com/hc/en-us/articles/47949854611219-Bid-Leveling-Overview): mỗi nhà thầu một cột, chia theo dòng.
  - [Odoo 19, Calls for tenders](https://www.odoo.com/documentation/19.0/applications/inventory_and_mrp/purchase/manage_deals/calls_for_tenders.html): so sánh theo dòng sản phẩm.
- Kết luận: theo phần tải tệp để đối chiếu, bác phần hiểu là chỉ cần tệp. Trao thầu tạo dòng hợp đồng và kiểm mức trần BOQ theo đơn giá (FR-038), nên phải có giá từng dòng.
- Quyền: `proc.rfqs.view` để xem, `proc.rfqs.manage` để nhập. Dữ liệu: không đổi.

### FR-080. Tạo hợp đồng nhà cung cấp trong Mua hàng (Implemented, #957)

- Thẻ "Hợp đồng nhà cung cấp và thầu phụ" MUST có nút "Tạo hợp đồng nhà cung cấp". Nút mở biểu mẫu hợp đồng hiện có với chiều mua vào, loại Cung ứng, dự án và khách hàng của dự án điền sẵn. Nhà cung cấp và người duyệt không chọn sẵn. "Tạo dòng hợp đồng" là thao tác khác, giữ nguyên.
- Biểu mẫu lấy khách hàng từ dự án và hiện dạng chỉ đọc. Người lập dùng được biểu mẫu khi thiếu `crm.customers.view`.
- Không bắt buộc có RFQ. Hợp đồng lập trực tiếp MUST vẫn qua nhà cung cấp đã duyệt, mức trần BOQ (FR-033 đến FR-038) và chuỗi xem xét của `002-crm-sales` FR-024. Chi tiết hợp đồng MUST ghi "Lập trực tiếp, không qua RFQ" để người xem xét biết.
- Thêm quyền `crm.contracts.manage.downstream`, nhãn "Lập và sửa hợp đồng mua vào". Quyền này cho tạo, sửa, tải tài liệu, gửi xem xét và chuyển trạng thái đến Đã ký, chỉ với hợp đồng mua vào do mình phụ trách.
  - Nút tạo trên thẻ hợp đồng yêu cầu `crm.contracts.view` để mở biểu mẫu trong Sổ hợp đồng.
  - Máy chủ MUST kiểm chiều của hợp đồng đã lưu và chiều trong yêu cầu. Tạo hợp đồng bán ra, hoặc đổi hợp đồng mua vào thành bán ra, MUST bị từ chối.
  - Chỉ được gắn Cơ hội cho hợp đồng mua vào khi người lập có quyền xem Cơ hội đó. Khi gửi lại yêu cầu tạo với cùng khóa, máy chủ kiểm quyền theo người phụ trách hiện tại. Người lập được nhận lại kết quả nếu hợp đồng vẫn thuộc người phụ trách đã lưu trong kết quả tạo.
  - Nếu kết quả tạo có thông tin công trường, máy chủ chỉ trả lại khi người gửi vẫn có quyền mở dự án đã cung cấp thông tin đó.
  - Người chỉ có quyền `crm.contracts.manage.downstream` MUST chỉ sửa được hợp đồng ở trạng thái Nháp. Khi hợp đồng Đang xem xét hoặc Đã duyệt, họ chuyển về Nháp để sửa, rồi gửi xem xét lại từ đầu. Từ Đã ký trở đi, họ không sửa được trường nào, kể cả ghi chú và ngày ký; họ vẫn tải thêm được tài liệu. Bản scan đã ký được tải lên khi hợp đồng Đã duyệt. Ngày ký lấy theo ngày nhập ở bản Nháp; nếu để trống, máy chủ ghi ngày chuyển sang Đã ký.
  - Với mọi hợp đồng mua vào đã qua Nháp, máy chủ MUST từ chối đổi giá trị và đổi nhà cung cấp, kể cả với người có `crm.contracts.manage`, vì chuỗi xem xét đã chọn theo giá trị so với hạn mức A và trần thanh toán đọc giá trị này. Muốn đổi giá trị sau khi ký thì lập phụ lục; muốn đổi nhà cung cấp thì hủy và lập hợp đồng mới. Các trường khác của người có `crm.contracts.manage` giữ quy tắc hiện hành. Hợp đồng bán ra giữ quy tắc của `007-finance` FR-046.
  - Tham khảo cho hai điểm trên: [Procore, Contracts tool settings](https://en-ca.support.procore.com/products/online/user-guide/company-level/admin/tutorials/update-the-tool-settings-for-contracts) (khóa bên ký và dòng giá trị sau khi duyệt), [Procore, change order](https://support.procore.com/faq/why-cant-i-create-a-change-order) (đổi sau duyệt đi qua phát sinh), [Odoo 19, purchase_order.py](https://raw.githubusercontent.com/odoo/odoo/19.0/addons/purchase/models/purchase_order.py) (đơn đã khóa không sửa được). NICON không nêu quy tắc này; kết luận điều chỉnh: luôn khóa, vì bước duyệt phụ thuộc giá trị.
  - `crm.contracts.manage` giữ nguyên nghĩa. Quyết toán, thanh lý, phụ lục, xóa và chăm sóc vẫn cần quyền đó.
  - Cấp mặc định một lần cho vai trò Cung ứng và Trưởng bộ phận Cung ứng. ADMIN cấp cho vai trò khác trong ma trận. Màn hình chỉ xét quyền, không xét vai trò hay phòng ban.
- NICON: dòng 68; image1 "Thêm mục tạo hợp đồng với nhà cung cấp". Dòng 84 (B27) lại giao việc này cho Phòng CM.
- Tham khảo:
  - [Procore, Commitments](https://v2.support.procore.com/process-guides/specialty-contractor-financial-management-user-guide/commitments-tool): hai cách tạo hợp đồng thầu phụ, từ báo giá trúng hoặc tạo thẳng.
  - [Create Purchase Orders](https://v2.support.procore.com/product-manuals/commitments-project/tutorials/create-purchase-orders) và [Create Prime Contracts](https://v2.support.procore.com/product-manuals/prime-contracts-project/tutorials/create-prime-contracts): quyền hợp đồng mua vào và hợp đồng với chủ đầu tư là hai quyền khác nhau.
- Kết luận: quyền `crm.contracts.manage.downstream` cho Cung ứng dùng nút tạo trên thẻ hợp đồng và gửi xem xét bản nháp mua vào do mình phụ trách, gồm cả bản nháp từ trao thầu RFQ.
- Dữ liệu: không đổi bảng hợp đồng. Danh mục quyền thêm một dòng, cấp một lần khi khởi động theo mẫu quyền mới trong `RbacSeeder`; ADMIN thu lại thì không bị cấp lại.
