# Module Specification: Thi công và Nghiệm thu (Module 4)

**Module**: 005-construction (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-09

**Nguồn**: `docs/user_guide.md` mục 2.5.4, 3.4; `docs/application_developer.md` mục 13; hợp đồng Module 4 trong hiến pháp

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Chuẩn bị thi công của Phòng CM, tiến độ và S-Curve, điều kiện khởi công, vận hành công trường của BCH (nhật ký, đề xuất nguồn lực, RFI), chất lượng (QA/QC, nghiệm thu từng phần, punchlist, hoàn công), HSE, QS hai chiều, bàn giao. Hợp đồng kỹ thuật bắt buộc là mục 13 của `docs/application_developer.md` và phần Module 4 của hiến pháp. Nhà cung cấp, hợp đồng đầu vào, thanh toán và VO ở `006` và `007`. Module 4 chỉ tham chiếu bằng mã ổn định, không chép dữ liệu gốc.

### Danh sách Thi công, BCH và CM

- **Implemented**: Các sổ Thi công, BCH và CM hiển thị nhãn trạng thái bằng chữ và màu theo từng nghiệp vụ.
- **Implemented**: Mở danh sách Thi công, BCH và CM trên mọi dự án người dùng có quyền xem. Dự án là bộ lọc tùy chọn. Máy chủ áp dụng quyền truy cập, tìm kiếm và bộ lọc trước khi đếm và phân trang. Mỗi yêu cầu chỉ tải trang đang xem. Mở hồ sơ giữ đúng dự án và quy trình hiện có. Người dùng vào dự án cụ thể khi lập hồ sơ hoặc làm việc với tiến độ chi tiết.
- **Implemented**: Danh sách liên dự án ghi rõ mã hoặc tên hồ sơ theo từng loại, dự án vận hành, trạng thái và ngày tương ứng. Điện thoại hiển thị nhãn ngay cạnh dữ liệu. Bảng trên máy tính giữ tiêu đề kể cả khi không có kết quả.
- **Implemented**: Danh sách mặc định hiển thị **Tất cả dự án**. Chọn **Dự án** cạnh ô tìm kiếm. Máy chủ áp dụng đồng thời dự án, từ khóa và trạng thái. Đề xuất nguồn lực lọc thêm theo loại. Đổi dự án giữ các bộ lọc khác và quay về trang đầu. Thanh thông tin dự án dùng khi mở khu vực làm việc của dự án.
- **Implemented**: Đề xuất nguồn lực mở trang chi tiết từ danh sách BCH và CM. Trang có mã, lý do, tình trạng, dữ liệu cần và lịch sử duyệt của hồ sơ. Người dùng quay lại danh sách theo dự án và thao tác theo quyền hiện hành.

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Phân vai BCH và Phòng CM, tách người lập và người duyệt | Implemented | |
| Đổi hồ sơ chuẩn bị và kiểm tra VO khi đang thi công (FR-004a đến FR-004c) | Implemented | Issue #885. PM hoặc người được ủy quyền duyệt. |
| Chuẩn bị CM: WBS, Gantt, S-Curve kế hoạch, BCH, nguồn lực, Ngân sách cơ sở | Partial | Chưa có rà soát toàn danh mục dự án |
| Điều kiện khởi công, lưu kết quả và người kiểm tra | Implemented | Server là nơi quyết định |
| Tiến độ thi công, cập nhật thực tế, giải trình, S-Curve theo quyết định 09/11/2026 | Implemented | S-Curve tổng hợp toàn công ty chưa có |
| Gantt kéo thả, đổi độ dài, phóng to thu nhỏ | Target | |
| Nhật ký công trường | Implemented | Nhật ký đầu tiên của Dự án cần BB-04 (issue #517). Chưa có tải ảnh từ camera mobile |
| Đề xuất nguồn lực, hạn mức BOQ, Phòng CM duyệt | Implemented | Mức Vàng, Cam, Đỏ hiện trên yêu cầu BCH; chưa có thông báo theo mức (xem `006-procurement-boq` FR-019) |
| Chuyển Cung ứng cho máy và nhân công đã duyệt | Partial | |
| Mẫu nghiệm thu bắt buộc theo dự án, chặn bàn giao khi thiếu (FR-024, issue #881) | Implemented | Chưa có thông báo cho PM khi có mẫu chờ duyệt |
| Hồ sơ QA/QC, bằng chứng tài liệu | Partial | Có sẵn 19 mẫu BB-07; BB-06 thiếu file nguồn nên NICON tự thêm mẫu (FR-061); mẫu ISO theo loại dự án chưa được CM duyệt |
| Nghiệm thu từng phần | Implemented | |
| Punchlist | Partial | CM và BCH lọc theo hạn, xem số ngày trễ trên từng lỗi. Ảnh, video và ghim lỗi trên bản vẽ IFC (FR-072, issue #750) đã dùng được. Ảnh ngoại tuyến theo FR-022a |
| Vi phạm HSE | Implemented | Gửi, xác nhận, khắc phục, đóng và ảnh bằng chứng (FR-024a, #883). Sự cố nghiêm trọng (#896) và phạt thầu phụ (#895) |
| QS hai chiều (đầu ra và đầu vào) | Partial | Chưa có điều kiện thanh toán theo QS hai chiều |
| Khối lượng chờ VO trên đợt QS đầu ra (#743) | Implemented | FR-025, FR-025a, FR-025b |
| Hồ sơ hoàn công | Partial | Chưa tự tổng hợp bản vẽ hoàn công, xuất gói |
| Bàn giao, sẵn sàng bàn giao | Partial | Chưa có hồ sơ ba phần; cổng 6 đã giao ở `001-projects` FR-053 |
| RFI theo TC-M16, hàng chờ phân người | Implemented | |
| Cảnh báo đỏ khi chậm quá 5 điểm có thể tái lập | Implemented | Ngưỡng đọc từ cài đặt, mặc định 5 |
| Sổ trình duyệt shop drawing của công trường (PH-07, TC-M04) | Partial | Issue #513. Xem User Story 7, FR-029 đến FR-035. Đã giao: sổ, các bước trình đến thu hồi, phân phối, xuất TC-M04, xóa cùng dự án. Còn thiếu: bộ lọc bản hiện hành và mã lỗi riêng cho lỗi độ dài và định dạng ngày. Khác bản vẽ thiết kế chi tiết của phòng Thiết kế |
| Trình duyệt mẫu vật tư với chủ đầu tư (PH-06, TC-M06) | Implemented | Issue #522. Xem User Story 8, FR-036 đến FR-043. Phiếu có 1 đến 50 dòng vật tư, nhiều lần trình trên một phiếu, cảnh báo không chặn trên yêu cầu vật tư và đề xuất nguồn lực. Xuất sổ TC-M05 đã giao (FR-043a, issue #751). |
| Phiếu nhiều dòng vật tư và sổ TC-M05 theo từng lần trình | Implemented | Issue #751, giai đoạn 3. Xem User Story 8 và FR-043b đến FR-043g. |
| Duyệt từng phần, tệp mẫu vật tư lên Drive, phiếu TC-M06 bản Word | Implemented | Issue #751, giai đoạn 4 và 5. Xem FR-043h đến FR-043j. |
| Nghiệm thu nội bộ qua Chỉ huy trưởng và Phòng CM rồi mời chủ đầu tư (M-09) | Implemented | Issue #521. Xem User Story 9, FR-044 đến FR-050. Hồ sơ QA/QC đi Nháp, Chờ CHT kiểm tra, Chờ Phòng CM, Đạt nội bộ, Chờ chủ đầu tư, chủ đầu tư đã nghiệm thu; lịch sử lưu từng bước. Chưa làm: bước CHT cho MR và HSE (FR-023). |
| Kế hoạch cuốn chiếu 2 tuần của BCH (M-08) | Implemented | Issue #518. Tab "Kế hoạch 2 tuần" ở trang BCH vận hành. Xem User Story 10, FR-051 đến FR-058. Các điểm nghiệp vụ đã chốt ngày 2026-12-09 (FR-054 đến FR-058). Số thực tế và ngưỡng được chốt bởi tiến trình nền (mỗi phút) hoặc lần mở kế hoạch đầu tiên sau khi hết tuần, nên không đúng từng giây lúc 00:00 Thứ Hai. |
| Phiếu gia hạn tiến độ (PH-09, M-08) | Implemented | Issue #519. Trang "Gia hạn tiến độ" của Chỉ huy trưởng, PM duyệt. Xem User Story 11, FR-027 và FR-064 đến FR-068. Phiếu đã duyệt không tự đổi tiến độ gốc; bản tiến độ CM mới chọn phiếu làm lý do. Xóa Dự án liệt kê phiếu trong bước xem tác động rồi xóa cùng Dự án; công việc đã có phiếu thì không xóa được, chỉ hủy. Ngày kết thúc công việc được chụp lúc gửi. PM ủy quyền được cho người khác duyệt thay. Chưa có email |
| Làm việc ngoại tuyến tại BCH | Partial | Ảnh Punch theo FR-022a. Nhật ký và hồ sơ QA/QC còn cần mạng. |
| Hồ sơ cũ gắn `DesignProjectId` | Implemented | Ba bước đã giao: mỗi dòng có `OperationalProjectId`, một bàn giao mỗi Dự án; nhiệm vụ thi công, nhật ký, Punch, nghiệm thu, hoàn công và bàn giao thuộc Dự án, bộ hồ sơ nguồn tùy chọn; đọc, quyền và xóa theo đội Dự án (`001-projects` FR-025 đến FR-029) |
| Menu Ban chỉ huy công trường và tab RFI (#958, đợt 1) | Implemented | FR-083, FR-085 |
| Hồ sơ hiện trường và Tiến độ của Phòng CM (#958) | Implemented | FR-084, FR-086 đến FR-098 |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao từ User Story 1 đến 6, User Story 10, FR-003 đến FR-017 và FR-051 đến FR-058. Mục có nhãn Target vẽ thay đổi đã chốt cho #958. Khi giao thay đổi, cập nhật sơ đồ và trạng thái cùng PR.

### Mở tab của Ban chỉ huy công trường

```mermaid
flowchart TD
    Menu["Mở một mục Ban chỉ huy"] --> Tab["Mở tab đầu tiên có quyền xem"]
    Link["Mở liên kết cũ có quyền xem"] --> Redirect["Chuyển đến tab tương ứng, giữ dự án và bộ lọc"]
    Redirect --> List["Xem hồ sơ của các dự án được phép"]
    Tab --> List
    List --> Detail["Mở hồ sơ trong dự án"]
    Detail -->|Quay lại| List
```

### Chọn nhà cung cấp theo hạn mức A

```mermaid
flowchart TD
  S["Cung ứng trình phương án RFQ"] --> C["Trưởng bộ phận Cung ứng kiểm tra"]
  C --> A{"Giá trị trong hạn mức A đã đặt?"}
  A -->|"Có"| P["PM của dự án duyệt"]
  A -->|"Vượt hoặc A để trống"| B["Ban giám đốc duyệt"]
  P --> D["Kiểm lại điều kiện rồi tạo hợp đồng Nháp"]
  B --> D
  C --> R["Trả hoặc rút phương án kèm lý do"]
  P --> R
  B --> R
  R --> S
```

Xem điều kiện phân bổ và cách xử lý hồ sơ cũ ở [006 FR-018](../006-procurement-boq/spec.md).

### Tìm và lọc hồ sơ

```mermaid
flowchart LR
  A["Mở danh sách"] --> B["Hiện hồ sơ thuộc các dự án được xem"]
  B --> C["Nhập từ khóa hoặc lọc dự án và trạng thái"]
  C --> D["Máy chủ lọc, đếm rồi trả trang đầu"]
  D --> E["Chuyển trang"]
  D --> F["Mở hồ sơ"]
  F --> G["Chi tiết đề xuất nguồn lực và thao tác theo quyền"]
  G --> D
```

### Hai giai đoạn: chuẩn bị rồi thi công

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Hợp đồng đầu ra Đã ký"] --> B["Phòng CM chuẩn bị: WBS,<br/>Gantt, S-Curve, BCH, nguồn<br/>lực, Ngân sách cơ sở"]
  B --> C{"Server kiểm tra gate khởi<br/>công"}
  C -->|"Thiếu điều kiện"| D["Từ chối, liệt kê điều kiện<br/>thiếu"]
  D --> B
  C -->|"Đạt"| E["ReadyToStart hoặc<br/>InConstruction, lưu bản<br/>chụp bằng chứng và người<br/>kiểm tra"]
  E --> F["BCH vận hành công trường<br/>và Phòng CM giám sát song<br/>song"]
  F --> G["QS, nghiệm thu, hoàn công,<br/>bàn giao"]
```

Gate khởi công cần: IFC đã phát hành cho mốc khởi công, giấy phép bắt buộc đã cấp và còn hạn hoặc được miễn áp dụng ([004 FR-018](../004-permits/spec.md)), tiến độ cơ sở đã công bố, kế hoạch BCH và nguồn lực đã duyệt, Ngân sách cơ sở đã khóa. BB-03 và BB-04 luôn bắt buộc. Biện pháp thi công và kế hoạch HSE bắt buộc khi CM đánh dấu cho phiên bản chuẩn bị.

### Đổi hồ sơ chuẩn bị khi đang thi công

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["CM sửa hồ sơ và ghi lý do"] --> B{"Đổi WBS hoặc ngân sách?"}
  B -->|"Có"| C["Chọn VO đã duyệt<br/>của cùng dự án"]
  B -->|"Không, VO không bắt buộc"| D["Kiểm tra hồ sơ, VO đã chọn và PM<br/>khi xem trước email và gửi"]
  C --> D
  D -->|"Hợp lệ"| E["Chờ duyệt, giữ bản cũ"]
  D -->|"Thiếu hoặc sai"| A
  E -->|"CM rút"| F["Đã rút"]
  E --> G{"PM hoặc người được<br/>ủy quyền độc lập"}
  G -->|"Từ chối, ghi lý do"| H["Đã từ chối"]
  G -->|"Duyệt"| I{"Bản gốc còn hiệu lực,<br/>tài liệu và VO hợp lệ?"}
  I -->|"Không"| E
  I -->|"Có"| J["Đã duyệt, bản cũ bị thay thế<br/>Bản mới giữ ngày khởi công<br/>và bằng chứng ban đầu"]
```

### Baseline, tiến độ thực tế và cảnh báo chậm

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["CM lập baseline: tỷ trọng<br/>công việc lá cộng đúng<br/>100%"] --> B["Gửi PM duyệt, người lập và<br/>người gửi không tự duyệt"]
  B --> C["Baseline đã công bố"]
  C -->|"Tạo phiên bản mới"| H{"Đang thi công và<br/>đổi phạm vi?"}
  H -->|"Có"| I["Kiểm tra VO cùng dự án<br/>khi tạo, gửi và duyệt"]
  I -->|"VO đã duyệt"| B
  I -->|"Thiếu hoặc sai"| C
  H -->|"Không"| B
  B -->|"PM từ chối"| C
  C --> D["Chỉ huy trưởng nhập % thực<br/>tế"]
  D --> E{"Độ chậm = % kế hoạch trừ %<br/>thực tế, so với ngưỡng"}
  E -->|"Bằng hoặc dưới ngưỡng,<br/>mặc định 5 điểm"| F["Bình thường"]
  E -->|"Vượt ngưỡng"| G["Cảnh báo đỏ: bắt buộc giải<br/>trình, kế hoạch khắc phục,<br/>hạn"]
```

Ngày thiếu báo cáo thực tế hiện là chưa có dữ liệu, không tính 0%. Mỗi snapshot lưu đầu vào, phiên bản baseline và ngưỡng để tính lại.

### Kế hoạch cuốn chiếu 2 tuần

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["CHT hoặc KS hiện trường mở<br/>tab Kế hoạch 2 tuần"] --> B{"Dự án có tiến độ CM đã<br/>công bố?"}
  B -->|"Chưa"| X["Chưa lập được: nhờ Phòng<br/>CM công bố tiến độ"]
  B -->|"Có"| C{"Kế hoạch gần nhất còn dòng<br/>chậm thiếu nguyên nhân?"}
  C -->|"Còn"| Y["Từ chối và nêu các dòng<br/>thiếu"]
  C -->|"Không"| D["Lập kế hoạch tuần hiện<br/>tại: điền sẵn việc trong<br/>14 ngày và việc tuần trước<br/>chưa xong"]
  D --> E["Chọn người phụ trách, nhập<br/>% dự kiến tuần 1 và tuần<br/>2, vướng mắc"]
  E --> F["Tuần đang mở: độ lệch = %<br/>thực tế trừ % dự kiến tuần<br/>1, sửa được"]
```

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  state "Đang mở" as open
  state "Đã đóng, chỉ xem" as closed
  [*] --> open: Lập cho tuần hiện tại
  open --> open: Sửa dòng
  open --> closed: Hết tuần, lưu % thực<br/>tế và ngưỡng chậm
  closed --> closed: Ghi bổ sung nguyên<br/>nhân của dòng chậm,<br/>đến khi có kế hoạch<br/>tuần sau
```

Dòng chậm là dòng có độ lệch âm lớn hơn ngưỡng. Công việc chưa có báo cáo thực tế hiện chưa có dữ liệu và công việc đã hủy không bao giờ chậm. Kế hoạch không đổi ngày hay % của tiến độ gốc.

**Implemented, FR-088.** Dùng tên Kế hoạch công việc và kiểm quyền trong phạm vi dự án như sơ đồ dưới đây. Các trạng thái và điều kiện về tuần giữ nguyên.

```mermaid
flowchart TD
  A["Mở Kế hoạch công việc của dự án"] -->|"Có quyền xem"| B["Xem kế hoạch đang mở hoặc đã đóng"]
  A -->|"Có quyền quản lý"| C["Lập nếu đã công bố tiến độ CM và đủ điều kiện FR-051 đến FR-056"]
  A -->|"Có quyền quản lý"| D["Sửa tuần đang mở hoặc bổ sung nguyên nhân theo FR-056"]
```

### Đề xuất nguồn lực

```mermaid
flowchart TD
  A["Gửi mới hoặc gửi lại"] --> X{"Vật tư vượt phần còn lại của BOQ?"}
  X -->|Không| B["Chọn Chỉ huy trưởng và người duyệt theo A"]
  X -->|"Có: xác nhận, phần trong BOQ đi tiếp"| B
  X -->|"Có: phần vượt, hoặc không còn hạn mức"| W["Phiếu chờ VO"]
  W -->|"VO duyệt, người lập trình lại"| A
  B --> C{"Chỉ huy trưởng xác nhận?"}
  C -->|Trả về| A
  C -->|Vật tư đạt| D["Tạo MR chờ duyệt chi"]
  C -->|Máy hoặc nhân công đạt| E["Chờ PM hoặc Ban giám đốc duyệt chi"]
  E -->|Trả về| A
  E -->|Đạt| F["Chuyển Cung ứng để gắn hợp đồng"]
  G["Phiếu đã gửi trước khi đổi luồng"] --> H["Phòng CM duyệt theo luồng cũ"]
  H --> D
  H --> F
  S["Phiếu ở mọi trạng thái"] -->|"Lưu trữ kèm lý do, không khi đã tạo<br/>MR, gắn hợp đồng hoặc chứng từ"| L["Đã lưu trữ"]
  L -->|"Khôi phục đúng trạng thái cũ, kiểm<br/>BOQ nếu phiếu đang giữ hạn mức"| S
  L -->|"Xóa vĩnh viễn"| Z["Đã xóa"]
```

Hệ thống lưu giá trị và hạn mức A lúc gửi. Phiếu đã gửi giữ luồng cũ đến khi kết thúc hoặc được trả về cho lần gửi mới. Một đề xuất máy hoặc nhân công đã duyệt gắn một hợp đồng đầu vào.

**FR-023b**: Ở bước chọn người duyệt, A để trống hoặc giá trị vượt A thì chọn người duyệt thuộc luồng Ban giám đốc. Khi A có giá trị và đề xuất bằng hoặc dưới A, chọn PM của Dự án. Sau bước Chỉ huy trưởng, đề xuất vật tư chuyển nhánh và người duyệt đã chọn sang MR. Phiếu cũ chờ CM giữ bước CM và MR mới lấy A lúc được trình.

**Implemented, FR-094 đến FR-097.** Mẫu vật tư đi theo sơ đồ Trình duyệt mẫu vật tư. Với phiếu Vật tư, phần gửi và chuyển Cung ứng đổi theo sơ đồ dưới đây. Người kiểm tra và người duyệt giữ theo FR-023a và FR-023b.

```mermaid
flowchart TD
  A["Gửi phiếu Vật tư và kiểm tra từng dòng BOQ"] --> B{"Có dòng vượt?"}
  B -->|"Có, chưa xác nhận tách"| J["Hiện phần vượt từng dòng để người lập xác nhận"]
  J -->|"Gửi lại có xác nhận"| A
  B -->|"Có, xác nhận tách"| C["Gom phần vượt và chuyển nguyên dòng vượt hết vào một phiếu chờ VO"]
  C -->|"VO đã mở thêm hạn mức, người lập nhận tin và trình lại"| A
  B -->|"Không"| G["Chọn Chỉ huy trưởng và người duyệt theo A"]
  C -->|"Còn phần trong BOQ"| G
  G --> D["Phần trong BOQ chờ Chỉ huy trưởng kiểm tra"]
  D -->|"Trả về, người lập trình lại"| A
  D -->|"Đạt, mọi dòng hợp lệ"| E["Tạo một yêu cầu vật tư đủ dòng, chuyển nhánh và người duyệt chi đã chọn"]
  D -->|"Có dòng không hợp lệ"| F["Dừng cả lần chuyển, giữ phiếu ở bước kiểm tra"]
```

### Nhật ký công trường

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Nhap
  Nhap --> DaGui: BCH gửi
  DaGui --> DaXacNhan: Người xác nhận khác<br/>người lập và người gửi
  DaGui --> Nhap: Mở lại
  DaXacNhan --> Nhap: Mở lại
  Nhap --> LuuTru: Lưu trữ kèm lý do
  DaGui --> LuuTru: Lưu trữ kèm lý do,<br/>cần quyền xác nhận
  DaXacNhan --> LuuTru: Lưu trữ kèm lý do,<br/>cần quyền xác nhận
  LuuTru --> Nhap: Khôi phục bản Nháp
  LuuTru --> DaGui: Khôi phục bản Đã gửi,<br/>cần quyền xác nhận
  LuuTru --> DaXacNhan: Khôi phục bản Đã xác nhận,<br/>cần quyền xác nhận
  LuuTru --> [*]: Xóa vĩnh viễn, cần quyền xóa vĩnh viễn, xem ảnh hưởng và nhập mã

  note right of LuuTru
    Khôi phục trước hạn khi ngày chưa có nhật ký đang dùng.
    Hết hạn vẫn giữ bản đã lưu trữ.
  end note

  state "Nháp" as Nhap
  state "Đã gửi" as DaGui
  state "Đã xác nhận" as DaXacNhan
  state "Đã lưu trữ" as LuuTru
```

**Implemented, FR-089 đến FR-091 và FR-098.** Thêm, bỏ ảnh trong bước Nháp. Muốn sửa ảnh của nhật ký Đã gửi hoặc Đã xác nhận, đi qua bước Mở lại trong sơ đồ. Phòng CM giữ nơi xác nhận. Báo cáo tuần và tháng đọc nhật ký Đã xác nhận chưa lưu trữ. Dòng “Sẽ ra mắt” nằm trên màn hình nhật ký.

```mermaid
flowchart TD
  A["Nhật ký Nháp chưa lưu trữ"] -->|"Thêm hoặc bỏ ảnh bằng quyền quản lý nhật ký"| A
  A -->|"Gửi, ảnh chuyển sang chỉ xem"| B["Đã gửi"]
  B -->|"Người có quyền xác nhận, khác người lập và người gửi"| C["Đã xác nhận"]
  B -->|"Mở lại theo quyền xác nhận"| A
  C -->|"Mở lại theo quyền xác nhận"| A
  C -->|"Còn hiệu lực, người đọc đủ quyền"| D["Báo cáo tuần hoặc tháng"]
```

### Đề nghị thanh toán từ công trường

**Implemented, FR-092.** Từ màn hình công trường, người có quyền lập đưa đề nghị vào bước kế toán kiểm tra hiện có trong [luồng Tài chính kế toán](../007-finance/spec.md#sơ-đồ-luồng).

```mermaid
flowchart TD
  A["Người có quyền lập tạo hoặc sửa Nháp của mình"] --> B{"Đủ điều kiện hợp đồng, QS, kế toán và chứng từ?"}
  B -->|"Chưa"| C["Giữ Nháp và nêu mục cần bổ sung"]
  C --> A
  B -->|"Đủ, người lập gửi"| D["Đang kiểm tra"]
  D --> E["Kế toán phụ trách kiểm tra theo quy trình Tài chính kế toán"]
  E -->|"Bị từ chối"| F["Chờ kế toán tạo bản sửa"]
  F -->|"Kế toán tạo bản sửa"| A
```

### Biên bản nghiệm thu từng phần

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> BanNhap
  BanNhap --> ChoDuyet: Gửi
  ChoDuyet --> DaDuyet: Duyệt, người duyệt<br/>khác người lập và<br/>người gửi
  ChoDuyet --> BiTuChoi: Từ chối, người gửi<br/>nhận thông báo
  BiTuChoi --> BanNhap: Sửa lại
  ChoDuyet --> BanNhap: Thu hồi
  BanNhap --> DaHuy: Hủy
  ChoDuyet --> DaHuy: Hủy
  BiTuChoi --> DaHuy: Hủy
  DaDuyet --> DaHuy: Hủy
  DaHuy --> LuuTru: Lưu trữ kèm lý do
  BanNhap --> LuuTru: Lưu trữ kèm lý do
  BiTuChoi --> LuuTru: Lưu trữ kèm lý do
  ChoDuyet --> LuuTru: Lưu trữ, cần thêm<br/>quyền duyệt
  DaDuyet --> LuuTru: Lưu trữ, cần quyền duyệt,<br/>không khi đã bàn giao<br/>hoặc cổng 6, 7 đã trình
  LuuTru --> BanNhap: Khôi phục đúng<br/>trạng thái cũ
  LuuTru --> [*]: Xóa vĩnh viễn

  state "Đã lưu trữ" as LuuTru
  state "Bản nháp" as BanNhap
  state "Chờ duyệt" as ChoDuyet
  state "Đã duyệt" as DaDuyet
  state "Bị từ chối" as BiTuChoi
  state "Đã huỷ" as DaHuy
```

Biên bản Đã duyệt hoặc Đã huỷ bị khóa sửa nội dung. Khôi phục trả đúng trạng thái trước khi lưu trữ; sơ đồ chỉ vẽ một mũi tên về Bản nháp làm đại diện (FR-073, FR-074).

### Vi phạm an toàn (FR-024a – HSE)

```mermaid
stateDiagram-v2
    [*] --> Nhap: lập (manage)
    [*] --> DaBaoCao: lưu sự cố nghiêm trọng, cảnh báo ngay (manage)
    Nhap --> DaBaoCao: gửi (manage)
    DaBaoCao --> DaXacNhan: xác nhận (confirm)
    DaBaoCao --> BiTuChoi: từ chối, có lý do (confirm)
    DaXacNhan --> DaKhacPhuc: ghi đã khắc phục (manage)
    DaXacNhan --> DaHuy: hủy, có lý do (confirm)
    note right of DaHuy
        Phải xử lý xong mọi khoản phạt.
        Khoản đã duyệt phải có kết quả tranh chấp là 0,
        kể cả khi đã thu đủ.
    end note
    DaKhacPhuc --> DaXacNhan: khắc phục chưa đạt, có lý do (confirm)
    DaKhacPhuc --> DaDong: đóng, có tệp hoặc lý do (close)
    note right of DaDong
        Sự cố nghiêm trọng còn cần nguyên nhân,
        việc khai báo và biên bản điều tra.
        Đính chính phải giữ đủ điều kiện đóng.
    end note
    BiTuChoi --> [*]
    DaHuy --> [*]
    DaDong --> [*]
```

### Tiền phạt thầu phụ (FR-024a)

```mermaid
stateDiagram-v2
    [*] --> DeXuat: đề xuất, đủ căn cứ (confirm)
    DeXuat --> ChoPMDuyet: gửi, chọn người duyệt
    DeXuat --> DaHuy: hủy, có lý do
    ChoPMDuyet --> DaHuy: hủy, có lý do
    ChoPMDuyet --> DaDuyet: người được chọn duyệt
    ChoPMDuyet --> BiTuChoi: người được chọn từ chối, có lý do
    DaDuyet --> DaDuyet: thông báo, đồng ý, trừ vào thanh toán
    DaDuyet --> DaDuyet: ghi lại thông báo khi không có khoản trừ còn hiệu lực, nêu lý do và bỏ đồng ý cũ
    DaDuyet --> DaDuyet: Kế toán ghi thu riêng ngay cả khi chưa thông báo
    DaDuyet --> DaDuyet: đảo một lần từng khoản thu riêng, có lý do
    DaDuyet --> TranhChap: dừng trừ, thu riêng và đảo khoản thu riêng
    TranhChap --> DaDuyet: người duyệt ghi kết quả kèm văn bản
    DaDuyet --> DaTruHet: không còn số phải thu hoặc phải hoàn
    DaTruHet --> DaDuyet: đảo thanh toán hoặc đảo khoản thu riêng
    DaTruHet --> DaTruHet: ghi lại thông báo hoặc đồng ý
    DaTruHet --> TranhChap: ghi tranh chấp
    DaHuy --> [*]
    BiTuChoi --> [*]
```

### Hồ sơ hoàn công

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> BanNhap
  BanNhap --> ChoDuyet: Gửi
  ChoDuyet --> DaDuyet: Duyệt
  ChoDuyet --> BanNhap: Trả về nháp
  DaDuyet --> BanNhap: Mở lại
  DaDuyet --> DaKhoa: Khóa hồ sơ
  BanNhap --> DaHuy: Hủy
  ChoDuyet --> DaHuy: Hủy
  DaDuyet --> DaHuy: Hủy
  DaHuy --> BanNhap: Mở lại bản nháp
  BanNhap --> LuuTru: Lưu trữ kèm lý do
  DaHuy --> LuuTru: Lưu trữ kèm lý do
  ChoDuyet --> LuuTru: Lưu trữ, cần thêm<br/>quyền duyệt
  DaDuyet --> LuuTru: Lưu trữ, cần quyền duyệt,<br/>không khi đã bàn giao<br/>hoặc cổng 6, 7 đã trình
  LuuTru --> BanNhap: Khôi phục đúng<br/>trạng thái cũ
  LuuTru --> [*]: Xóa vĩnh viễn

  state "Bản nháp" as BanNhap
  state "Chờ duyệt" as ChoDuyet
  state "Đã duyệt" as DaDuyet
  state "Đã khóa" as DaKhoa
  state "Đã huỷ" as DaHuy
  state "Đã lưu trữ" as LuuTru
```

Hồ sơ Đã khóa không sửa, không chuyển trạng thái và không lưu trữ được.

### Punchlist

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Mo
  Mo --> DangXuLy
  DangXuLy --> DaSua
  DaSua --> DaXacNhan: Người có quyền xác<br/>nhận, phải phân loại<br/>nguyên nhân gốc
  DaSua --> Mo: Mở lại, tăng số lần mở<br/>lại
  Mo --> DaHuy: Người có quyền quản lý<br/>và xác nhận lỗi
  DangXuLy --> DaHuy: Người có quyền quản lý<br/>và xác nhận lỗi
  DaSua --> DaHuy: Người có quyền quản lý<br/>và xác nhận lỗi
  Mo --> LuuTru: Lưu trữ kèm lý do
  DangXuLy --> LuuTru: Lưu trữ kèm lý do
  DaSua --> LuuTru: Lưu trữ kèm lý do
  DaXacNhan --> LuuTru: Lưu trữ kèm lý do
  DaHuy --> LuuTru: Lưu trữ kèm lý do
  LuuTru --> Mo: Khôi phục
  LuuTru --> DangXuLy: Khôi phục
  LuuTru --> DaSua: Khôi phục
  LuuTru --> DaXacNhan: Khôi phục
  LuuTru --> DaHuy: Khôi phục
  LuuTru --> [*]: Xóa vĩnh viễn, không khi<br/>có ảnh, video hoặc ghim

  state "Đã lưu trữ" as LuuTru
  state "Mở" as Mo
  state "Đang xử lý" as DangXuLy
  state "Đã sửa" as DaSua
  state "Đã xác nhận" as DaXacNhan
  state "Đã huỷ" as DaHuy

  note right of LuuTru
    Mọi trạng thái đều cần quyền xác nhận lỗi (construction.punch.verify).
    Lưu trữ cần thêm quyền lưu trữ.
    Khôi phục cần thêm quyền khôi phục và đưa lỗi về trạng thái cũ.
  end note
```

Ở cả năm trạng thái Mở, Đang xử lý, Đã sửa, Đã xác nhận và Đã huỷ, người lưu trữ cần quyền lưu trữ và quyền xác nhận lỗi (`construction.punch.verify`). Người khôi phục cần quyền khôi phục và quyền xác nhận lỗi. Khi Dự án đã bàn giao hoặc cổng 6 hay 7 đang chờ hoặc đã duyệt, chỉ lỗi Đã huỷ mới lưu trữ và khôi phục được (FR-078).

Khi nguyên nhân là Thiết kế, Punch phải có bộ hồ sơ thiết kế nguồn của Dự án; Punch chưa có thì người xác nhận chọn bộ hồ sơ ngay lúc xác nhận, một lần (spec 001, Q-16). Punchlist còn có cờ Trễ hạn. Thứ tự Mở, Đang xử lý, Đã sửa theo danh sách trạng thái ở FR-009; spec không liệt kê bảng chuyển trạng thái.

### Ảnh Punch khi mất mạng

```mermaid
flowchart TD
  A["Đăng nhập và chuẩn bị Dự án khi có mạng"] --> B["Chụp hoặc chọn JPG, PNG"]
  B -->|Bấm lưu| C["Lưu ảnh trên máy"]
  C -->|Không lưu được, có mạng và đã chọn lỗi| M["Kiểm tra quyền, lỗi và lần mở trước khi gửi trực tiếp"]
  M -->|Chưa gửi được| O["Giữ ảnh trên màn hình"]
  O -->|Thử lưu lại| C
  M -->|Máy chủ xác nhận| N["Báo đã nhận ảnh"]
  C -->|Đã lưu| D{"Đã chọn lỗi?"}
  D -->|Chưa| E["Ảnh chưa gắn hoặc cần xem lại"]
  D -->|Rồi| F["Chờ gửi"]
  F -->|Rút| E
  F -->|Có mạng và đúng tài khoản| G{"Còn quyền?"}
  G -->|Không| H["Ẩn chi tiết, giữ ảnh"]
  H -->|Thử lại| G
  H -->|Lưu ra máy hoặc xác nhận bỏ| J
  G -->|Có| I{"Đúng lỗi và lần mở, còn nhận ảnh?"}
  I -->|Không| E
  E -->|Chọn lỗi và lần mở| F
  E -->|Lưu ra máy hoặc xác nhận bỏ| J["Giữ bản sao hoặc bỏ ảnh trên máy"]
  I -->|Có| P{"Đọc được ảnh đã lưu?"}
  P -->|Lỗi IndexedDB tạm thời| F
  P -->|Mất dữ liệu hoặc sai định dạng| Q["Báo người chụp bỏ ảnh và chụp lại"]
  Q -->|Xác nhận bỏ| J
  P -->|Có| K["Gửi ảnh"]
  K -->|Mất phản hồi hoặc PUNCH_CHANGED| F
  K -->|Máy chủ xác nhận| L["Bỏ bản chờ, đồng bộ Drive riêng"]
```

### Hồ sơ bàn giao

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Bản nháp"] --> B{"Cả Dự án đủ điều kiện sẵn<br/>sàng?"}
  B -->|"Thiếu nghiệm thu từng<br/>phần đã duyệt, chưa<br/>đủ nhóm hoàn công bắt<br/>buộc đã duyệt,<br/>còn punchlist, chạy<br/>thử hoặc checklist<br/>chưa xong"| C["Server từ chối"]
  C --> A
  B -->|"Đủ"| D["Sẵn sàng bàn giao"]
  D -->|"Chủ đầu tư trả lại,<br/>kèm lý do"| R["Chủ đầu tư trả lại:<br/>sửa được"]
  R -->|"Gửi lại, kiểm lại"| B
  D --> E["Hoàn tất bàn giao: cần<br/>người ký và quyền hoàn tất"]
  E --> F["Đã bàn giao"]
  F --> G["Mở lại"]
  G -->|"Kiểm lại"| B
  D -->|"Trả về nháp"| A
  A -->|"Hủy"| H
  D -->|"Hủy"| H
  R -->|"Hủy"| H
  G -->|"Hủy"| H
  A -->|"Lưu trữ kèm lý do"| X["Đã lưu trữ"]
  H["Đã huỷ"] -->|"Lưu trữ kèm lý do"| X
  X -->|"Khôi phục đúng trạng thái cũ,<br/>khi Dự án chưa có<br/>biên bản khác"| A
  X -->|"Xóa vĩnh viễn"| Z["Đã xóa"]
```

Khôi phục trả đúng trạng thái cũ; sơ đồ chỉ vẽ một mũi tên về Bản nháp làm đại diện. Sau khi đã ký, sai sót xử lý bằng Mở lại. Mỗi Dự án có một bàn giao, nên điều kiện sẵn sàng đếm nghiệm thu, hoàn công và Punch trên mọi hồ sơ của Dự án, kể cả hồ sơ không có bộ hồ sơ thiết kế nguồn (`001-projects` FR-027). Điều kiện sẵn sàng và điều kiện hoàn tất lấy từ User Story 5; Mở lại lấy từ danh sách trạng thái ở FR-015. Lưu bàn giao trên màn hình cũ trả về xung đột đồng thời.

### Sổ shop drawing

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> KeHoach: Lập dòng kế hoạch
  [*] --> DaDuyet: Ghi bản do chủ đầu tư hoặc<br/>tư vấn giám sát phát hành
  KeHoach --> DaTrinh: Trình kèm tệp, ngày<br/>trình, nơi nhận, ngày<br/>yêu cầu xét duyệt
  KeHoach --> DaHuy: Hủy kèm lý do
  DaTrinh --> YeuCauSua: Ghi ý kiến sửa
  YeuCauSua --> DaTrinh: Trình lại, lần trình<br/>mới
  DaTrinh --> DaDuyet: Ghi duyệt kèm bản có<br/>xác nhận
  DaDuyet --> DaPhanPhoi: Phân phối cho người<br/>trong đội
  DaPhanPhoi --> DaPhanPhoi: Thêm người nhận
  DaPhanPhoi --> DaThuHoi: Thu hồi kèm lý do
  DaThuHoi --> DaTrinh: Trình lại, chỉ bản<br/>NICON hoặc thầu phụ

  state "Kế hoạch" as KeHoach
  state "Đã trình" as DaTrinh
  state "Yêu cầu sửa" as YeuCauSua
  state "Đã duyệt" as DaDuyet
  state "Đã phân phối" as DaPhanPhoi
  state "Đã thu hồi" as DaThuHoi
  state "Đã hủy" as DaHuy
```

Dòng Kế hoạch trễ khi quá ngày trình theo kế hoạch; Đã trình và Yêu cầu sửa trễ khi quá ngày yêu cầu xét duyệt; các trạng thái còn lại không tính trễ, và Đã thu hồi chỉ tính lại sau khi trình lại. Bản do chủ đầu tư hoặc tư vấn giám sát phát hành thu hồi được nhưng không trình lại. Đã hủy chỉ đi từ Kế hoạch. Không có thao tác xóa dòng.

### Hồ sơ QA/QC

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Nhap: Lập hồ sơ
  Nhap --> ChoCht: Gửi, hồ sơ do KS QA/QC<br/>lập
  Nhap --> ChoCm: Gửi, hồ sơ do CHT lập
  ChoCht --> ChoCm: CHT kiểm tra đạt
  ChoCht --> Nhap: CHT trả lại kèm lý do
  ChoCm --> DatNoiBo: Phòng CM duyệt kèm ý<br/>kiến
  ChoCm --> ChoCht: Phòng CM trả lại kèm<br/>lý do
  ChoCm --> Nhap: Phòng CM trả lại hồ sơ<br/>do CHT lập
  DatNoiBo --> ChoCdt: CHT ghi ngày mời chủ đầu tư<br/>hoặc tư vấn giám sát
  ChoCdt --> DaNghiemThu: CHT ghi chủ đầu tư đạt kèm<br/>ngày và bản scan biên<br/>bản đã ký
  ChoCdt --> Nhap: CHT ghi chủ đầu tư không đạt<br/>kèm ngày và lý do
  DaNghiemThu --> [*]
  Nhap --> LuuTru: Lưu trữ kèm lý do
  DaNghiemThu --> LuuTru: Lưu trữ, cần quyền duyệt,<br/>không khi đã bàn giao<br/>hoặc cổng 6, 7 đã trình
  LuuTru --> Nhap: Khôi phục đúng<br/>trạng thái cũ
  LuuTru --> [*]: Xóa vĩnh viễn

  state "Đã lưu trữ" as LuuTru
  state "Nháp" as Nhap
  state "Chờ CHT kiểm tra" as ChoCht
  state "Chờ Phòng CM" as ChoCm
  state "Đạt nội bộ" as DatNoiBo
  state "Chờ chủ đầu tư" as ChoCdt
  state "Chủ đầu tư đã nghiệm thu" as DaNghiemThu
```

Người lập, và người chỉnh sửa gần nhất, không tự kiểm tra hay tự duyệt hồ sơ. Chỉ Nháp mới sửa được; chủ đầu tư đã nghiệm thu khóa hồ sơ. Mọi trạng thái lưu trữ được theo FR-076 đến FR-080; sơ đồ chỉ vẽ hai đầu cho dễ đọc. Hồ sơ đã từng gửi, kể cả khi đã về Nháp, cần thêm quyền duyệt để lưu trữ. Từ Đạt nội bộ trở lên, không lưu trữ và không khôi phục được khi Dự án đã bàn giao hoặc cổng 6, 7 đã trình. Mỗi bước ghi người làm, thời điểm, ngày mời hoặc ngày có kết quả, ý kiến và bản scan vào lịch sử, kể cả các lần chủ đầu tư không đạt trước đó.

### Mẫu nghiệm thu bắt buộc (FR-024)

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> ChoDuyet: PM hoặc CHT chọn mẫu
  ChoDuyet --> [*]: Bỏ khỏi danh sách
  ChoDuyet --> BatBuoc: Khởi công, hoặc PM<br/>duyệt
  BatBuoc --> ChoMien: Ghi lý do không áp<br/>dụng
  ChoMien --> KhongApDung: PM duyệt
  ChoMien --> BatBuoc: Yêu cầu lại
  KhongApDung --> BatBuoc: Yêu cầu lại

  state "Chờ duyệt" as ChoDuyet
  state "Bắt buộc" as BatBuoc
  state "Chờ duyệt không áp dụng" as ChoMien
  state "Không áp dụng" as KhongApDung
```

Dòng Bắt buộc hoặc Chờ duyệt không áp dụng mà chưa có hồ sơ QA/QC đạt nội bộ thì chặn chuyển biên bản bàn giao sang Sẵn sàng bàn giao và chặn hoàn tất bàn giao.

### Trình duyệt mẫu vật tư

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Nhap: Lập phiếu có ngày trình<br/>theo kế hoạch
  Nhap --> DaTrinh: Trình kèm 1 đến 10<br/>tệp,<br/>ngày trình, nơi nhận,<br/>ngày cần có ý kiến
  Nhap --> DaHuy: Hủy kèm lý do
  DaTrinh --> Dat: Mọi dòng Đạt, ghi<br/>kèm ngày và bản<br/>xác nhận
  DaTrinh --> DatYKien: Không dòng Không<br/>đạt, có dòng Đạt có<br/>ý kiến
  DaTrinh --> KhongDat: Có dòng Không đạt,<br/>ghi kèm ý kiến
  KhongDat --> DaTrinh: Trình lại các dòng<br/>chưa đạt, lần trình<br/>mới trên cùng phiếu
  KhongDat --> Dat: Bỏ hết dòng chưa đạt,<br/>các dòng còn lại Đạt
  KhongDat --> DatYKien: Bỏ hết dòng chưa đạt,<br/>có dòng Đạt có ý kiến

  state "Nháp" as Nhap
  state "Đã trình chủ đầu tư" as DaTrinh
  state "Đạt" as Dat
  state "Đạt có ý kiến" as DatYKien
  state "Không đạt" as KhongDat
  state "Đã hủy" as DaHuy
```

Phiếu Đã trình chủ đầu tư trễ khi quá ngày cần có ý kiến; các trạng thái khác không tính trễ. Nháp sửa được mọi dòng; Không đạt chỉ sửa được dòng chưa đạt. Đạt và Đạt có ý kiến là kết quả cuối; mẫu khác thì lập phiếu mới. Đã hủy chỉ đi từ Nháp. Không có thao tác xóa phiếu. Yêu cầu vật tư và đề xuất nguồn lực kiểu vật tư chỉ hiện cảnh báo khi dòng BOQ có phiếu mà chưa phiếu nào đạt mọi dòng vật tư gắn với dòng BOQ đó, và không chặn việc gửi hay duyệt.

Danh sách theo dự án và sổ tổng hợp tìm theo số phiếu, mã hoặc tên vật tư. Server xếp phiếu
trễ trước, rồi đến các phiếu chờ trả lời khác, sau đó mới chia trang. Nhóm Trễ lọc phiếu
chờ đã quá hạn. Số đếm theo từ khóa trên mọi trang, mỗi phiếu chỉ tính một lần trong
Tất cả. Phiếu chờ hiện nơi nhận, hạn trả lời và số ngày còn lại hoặc trễ theo múi giờ
hệ thống. Phiếu có kết quả hiện ngày trả lời.

Đầu trang phiếu hiện trạng thái và thao tác tiếp theo nếu có. Phiếu Nháp nêu tệp cần
đính kèm khi trình. Lịch sử xếp lần mới nhất trước và hiện người trình, người ghi kết
quả và các tệp của từng lần. Biểu mẫu đánh dấu trường bắt buộc, hiện lỗi cạnh trường
liên quan và nêu giới hạn 20 MB mỗi tệp trước khi gửi.

**#751, giai đoạn 3 và 4 (Implemented).** Giữ sáu trạng thái trong sơ đồ. Người có quyền quản lý và được truy cập dự án ghi đủ kết quả của từng dòng vật tư trong cùng một lần lưu. Máy chủ tính trạng thái phiếu theo FR-043d. Trên phiếu Không đạt, dòng đã đạt được khóa; người có quyền quản lý chỉ sửa và trình lại các dòng chưa đạt (FR-043c).

**Implemented, FR-094.** Mục Đề xuất nguồn lực mở phiếu mẫu Nháp với dự án đang chọn. Giao người chuẩn bị hoặc đổi ngày cần mẫu gửi thông báo. Chỉ phiếu Nháp quá ngày cần mẫu hiện cảnh báo và gửi nhắc một lần cho ngày đó. Người chuẩn bị mẫu nhận thông báo, người duyệt vẫn theo sơ đồ trên.

### Phiếu gia hạn tiến độ

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
    state "Nháp" as draft
    state "Chờ PM duyệt" as submitted
    state "Đã duyệt" as approved
    state "Trả lại" as returned

    [*] --> draft: lập phiếu
    draft --> submitted: người lập gửi PM
    returned --> submitted: sửa rồi gửi lại
    submitted --> approved: PM duyệt
    submitted --> returned: PM trả lại kèm lý do
    approved --> [*]
```

### Đợt QS đầu ra và khối lượng chờ VO

Implemented (#743; các nhánh rút, nhận lại và chặn lưu trữ sau khi gửi: #894).

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["QS nhập khối lượng đo<br/>được và lưu đợt đầu ra"] --> B{"Trong khối lượng BOQ còn<br/>được gửi chủ đầu tư?"}
  B -->|"Phần trong"| C["Vào đợt, tính giá trị xác<br/>nhận"]
  B -->|"Phần vượt"| D["Khối lượng chờ VO, không<br/>tính tiền"]
  B -->|"Chưa có BOQ hợp đồng có<br/>dòng"| G["Không kiểm, đợt ghi rõ lý<br/>do"]
  C --> E["Gửi Phòng CM, server kiểm<br/>lại"]
  G --> E
  E -->|"Mọi dòng đều chờ VO"| H["Không gửi được"]
  E -->|"Vượt phần còn lại"| I["Lưu lại đợt Nháp"]
  E --> J["Phòng CM kiểm tra, máy chủ kiểm lại"]
  J -->|"Đạt"| P["PM đã chọn duyệt, máy chủ kiểm lại"]
  J -->|"Trả lại kèm lý do"| R["QS sửa đợt rồi gửi lại"]
  P -->|"Trả lại kèm lý do"| R
  R --> E
  J -->|"Rút kèm lý do (người lập, hoặc người quản lý QS khi có người không xử lý được)"| W["Đợt Nháp, chọn lại người"]
  P -->|"Rút kèm lý do"| W
  W --> E
  R -->|"Người lập mất quyền: người khác nhận lại"| R
  W -->|"Người lập mất quyền: người khác nhận lại"| W
  T --> K["Không lưu trữ được, sửa bằng đợt điều chỉnh hoặc đảo"]
  P -->|"Duyệt"| V["Đã duyệt"]
  V -->|"Đợt đầu ra: người có quyền ghi nhận gửi"| T["Đã ghi nhận gửi chủ đầu tư"]
  D --> F["Chủ đầu tư xác nhận VO, QS lập<br/>đợt mới hoặc lưu lại bản<br/>Nháp"]
  S["Đợt ở mọi trạng thái"] -->|"Lưu trữ kèm lý do, không khi đã ghi nhận gửi chủ đầu tư, còn đề<br/>nghị thanh toán, là đợt điều chỉnh, đảo<br/>đã duyệt hoặc còn đợt điều chỉnh, đảo;<br/>đợt đã duyệt không khi đã bàn giao<br/>hoặc cổng 6, 7 đã trình"| L["Đã lưu trữ"]
  L -->|"Khôi phục đúng trạng thái cũ, kiểm<br/>BOQ khi Chờ Phòng CM, Chờ PM hoặc Đã duyệt"| S
  L -->|"Xóa vĩnh viễn, không khi từng có đề<br/>nghị thanh toán, còn đợt điều chỉnh,<br/>đảo trỏ tới, hoặc đợt đầu ra đã từng gửi"| Z["Đã xóa"]
```

## User Scenarios & Testing

### User Story 1 - Chuẩn bị và gate khởi công (Priority: P1)

PM Phòng CM chuẩn bị dự án sau khi ký hợp đồng. Hệ thống chỉ cho `ReadyToStart` hoặc `InConstruction` khi server xác nhận đủ điều kiện.

**Why this priority**: bảo đảm không thi công khi thiếu IFC, giấy phép, tiến độ, nguồn lực hoặc ngân sách.

**Independent Test**: kiểm tra từng điều kiện thiếu riêng lẻ, rồi đủ, và kiểm tra bản lưu kết quả cùng người kiểm tra.

**Acceptance Scenarios**:

1. **Given** hợp đồng ký, **Then** dự án mới đủ điều kiện chuẩn bị, chưa cho thi công.
2. **Given** thiếu một trong IFC đã phát hành cho mốc khởi công, giấy phép đã cấp và còn hạn (hoặc được miễn áp dụng có người duyệt), tiến độ cơ sở đã công bố, kế hoạch BCH và nguồn lực đã duyệt, Ngân sách cơ sở đã khóa, **When** đánh giá khởi công, **Then** server từ chối và liệt kê điều kiện thiếu.
3. **Given** phiên bản chuẩn bị thiếu BB-03 hoặc BB-04, hoặc CM đánh dấu bắt buộc biện pháp thi công hoặc kế hoạch HSE, **When** thiếu tài liệu đó, **Then** server từ chối. BB-03 và BB-04 luôn bắt buộc, CM không bỏ chọn được.
4. **Given** đánh giá đạt, **Then** hệ thống lưu kết quả, bản chụp bằng chứng và người kiểm tra.
5. **Given** màn hình chỉ báo đủ nhưng điều kiện đã đổi, **When** khởi công, **Then** server kiểm tra lại, không tin giao diện.

---

### User Story 2 - Tiến độ, S-Curve và cảnh báo chậm (Priority: P1)

CM lập baseline, Chỉ huy trưởng cập nhật thực tế, hệ thống tính độ chậm so với S-Curve kế hoạch.

**Why this priority**: là căn cứ giám sát chính của Phòng CM.

**Independent Test**: tạo baseline, nhập thực tế vượt và không vượt ngưỡng, nhập thiếu ngày, thay đổi baseline.

**Acceptance Scenarios**:

1. **Given** tỷ trọng các công việc lá WBS không cộng đúng 100%, **When** gửi duyệt, **Then** server từ chối. Mốc và WBS tổng không có tỷ trọng.
2. **Given** kế hoạch 50% và thực tế 45%, **Then** độ chậm 5 điểm chưa vượt ngưỡng. Thực tế 44% vượt ngưỡng, cần giải trình, kế hoạch khắc phục và hạn.
3. **Given** ngày thiếu báo cáo thực tế, **Then** hiển thị chưa có dữ liệu, không tính 0%.
4. **Given** báo cáo tháng hoặc năm, **Then** dùng số cuối kỳ, không nội suy.
5. **Given** baseline đã công bố, **When** sửa, **Then** server tạo phiên bản mới cần PM duyệt, không ghi đè và không mở khóa.
6. **Given** người lập baseline, **When** tự duyệt, **Then** server từ chối.
8. **Given** bản nháp baseline do Phòng CM lập, **When** người khác có quyền chuẩn bị của Phòng CM xem trước email, gửi duyệt hoặc rút lại, **Then** được làm, vì quyền theo vai trò chứ không theo người tạo. **When** người đó chính là PM duyệt, **Then** server từ chối `independentReview`. Cập nhật 12/12/2026.
7. **Given** lịch làm việc, **Then** mặc định Thứ Hai đến Thứ Bảy, Chủ nhật nghỉ, khóa theo phiên bản.
9. **Given** dự án Đang thi công và một VO đã duyệt cho phần thêm mới, **When** lập phiên bản tiến độ có công việc mới hoặc đổi tài liệu ngân sách mà không chọn VO, **Then** server chặn; chọn VO đó thì gửi PM duyệt được (`Implemented`).
10. **Given** dự án Đang thi công, **When** chỉ xếp lại ngày công việc sau mưa hoặc thay tài liệu tổ chức BCH, **Then** phiên bản mới không đòi VO và vẫn cần PM duyệt; dự án vẫn Đang thi công (`Implemented`).
12. **Given** người gửi bản tiến độ được PM ủy quyền, **When** mở việc chờ duyệt hoặc duyệt bản đó, **Then** không thấy và server từ chối (`Implemented`, issue #938).
11. **Given** đề nghị đổi hồ sơ chuẩn bị đang chờ duyệt hoặc bị từ chối, **Then** dự án vẫn Đang thi công theo bản cũ; người lập và người gửi không duyệt được (`Implemented`).
12. **Given** dự án Đang thi công, **When** đề nghị bỏ trống biên bản bàn giao mặt bằng hoặc tắt yêu cầu kế hoạch HSE, **Then** server chặn (`Implemented`).
13. **Given** một công việc được chia nhỏ với tổng tỷ trọng giữ nguyên, **Then** không đòi VO; **When** đổi một công việc thường thành mốc, **Then** đòi VO (`Implemented`).

---

### User Story 3 - Nhật ký, nghiệm thu từng phần và punchlist (Priority: P1)

BCH ghi nhật ký, lập biên bản nghiệm thu từng phần và punchlist. CM xác nhận hoặc duyệt độc lập.

**Why this priority**: là bằng chứng hiện trường cho nghiệm thu, thanh toán và KPI.

**Independent Test**: lập nhật ký, gửi, thử tự xác nhận, xác nhận bằng PM khác. Lập biên bản, từ chối, sửa, duyệt. Đi punchlist qua các trạng thái.

**Acceptance Scenarios**:

1. **Given** người lập hoặc người gửi nhật ký, **When** xác nhận, **Then** server từ chối.
2. **Given** nhật ký Đã gửi hoặc Đã xác nhận, **When** sửa, **Then** phải mở lại về Nháp trước.
3. **Given** biên bản nghiệm thu, **When** người lập hoặc người gửi duyệt hoặc từ chối, **Then** server từ chối. Từ chối thì người gửi nhận thông báo và biên bản sửa rồi gửi lại.
4. **Given** biên bản Đã duyệt hoặc Đã huỷ, **Then** bị khóa.
5. **Given** punchlist Đã sửa, **When** người có quyền `construction.punch.verify` xác nhận, **Then** phải phân loại nguyên nhân gốc. Nguyên nhân Thiết kế cần bộ hồ sơ thiết kế nguồn của Dự án; Punch chưa có thì người xác nhận gắn một bộ khi xác nhận, một lần, và server từ chối bộ của Dự án khác. Mở lại tăng số lần mở lại.
6. **Given** vai trò không có quyền xem tất cả, **Then** chỉ thấy hồ sơ liên quan phân công, công việc mình phụ trách, mình tạo hoặc tham gia duyệt. Công việc thi công, nhật ký, Punch, nghiệm thu, hoàn công và bàn giao theo đội Dự án (`specs/001-projects/spec.md` FR-027): cả đội thấy, người phụ trách hoặc người xử lý phải là người thấy được Dự án. Xem mọi Dự án cần `construction.acceptance.view.all` (nghiệm thu, hoàn công) hoặc `construction.handover.view.all` (bàn giao).
7. **Given** Dự án chưa có BB-04 còn hiệu lực và chưa có nhật ký nào, **When** Chỉ huy trưởng tạo nhật ký (giao diện hoặc API), **Then** server từ chối với `SITE_DIARY_HANDOVER_REQUIRED` và không lưu gì. Có BB-04 thì tạo được dù thiếu các điều kiện khởi công khác. Dự án đã có nhật ký từ trước vẫn tạo tiếp.

---

### User Story 4 - Đề xuất nguồn lực và chuyển Cung ứng (Priority: P1)

Hành vi CM trong mục này mô tả phiếu đã gửi theo luồng cũ. Với lần gửi mới hoặc gửi lại, áp dụng FR-023a.

BCH đề xuất vật tư, máy, nhân công. Vật tư đi qua MR theo BOQ hợp đồng. Máy và nhân công qua CM duyệt, Cung ứng ký hợp đồng, Tài chính thanh toán.

**Why this priority**: kiểm soát chi phí theo ngân sách và hạn mức.

**Independent Test**: đề xuất trong hạn mức, vượt hạn mức, ngoài kế hoạch; duyệt cấp 2; gắn hợp đồng đầu vào; xác nhận cung ứng.

**Acceptance Scenarios**:

1. **Given** đề xuất vượt hạn mức hoặc ngoài kế hoạch, **Then** cần duyệt cấp 2 của CM trước khi chuyển Cung ứng.
2. **Given** người lập đề xuất, **When** tự duyệt độc lập, **Then** server từ chối.
3. **Given** hợp đồng đầu vào chưa ký, tạm dừng, hủy hoặc đóng, **When** xác nhận cung ứng, **Then** server từ chối.
4. **Given** một đề xuất, **Then** gắn đúng một hợp đồng. Nhiều đề xuất dùng chung một hợp đồng được. Đổi hợp đồng chỉ trước khi xác nhận cung ứng.
5. **Given** xác nhận cung ứng, **Then** không tạo duyệt QS hay đề nghị thanh toán. Bằng chứng đang tham chiếu không xóa được.

6. **Given** đề xuất vật tư, máy hoặc nhân công mới hoặc đã trả lại, **When** người lập trình với A trống hoặc giá trị vượt A, **Then** máy chủ yêu cầu chọn Chỉ huy trưởng và người duyệt chi đủ điều kiện ở nhánh Ban giám đốc. A trống áp dụng cả khi chưa có dòng cài đặt hoặc giá trị bằng 0.
7. **Given** giá trị đề xuất bằng A đã cài, kể cả khi cả hai bằng 0, **When** người lập trình, **Then** bước duyệt chi dùng PM dự án đủ điều kiện và lưu nhánh tại thời điểm gửi.
8. **Given** đề xuất vật tư đã lưu người duyệt chi và nhánh, **When** ADMIN đổi A rồi Chỉ huy trưởng xác nhận, **Then** MR nhận nhánh và người đã chọn. Nếu người đó mất điều kiện, máy chủ chặn việc chuyển bước và hướng dẫn trả để chọn lại.
9. **Given** đề xuất vật tư hai giai đoạn đang chờ CM và chưa lưu người duyệt chi, **When** CM duyệt và hệ thống trình MR mới, **Then** MR dùng A lúc trình, đi nhánh Ban giám đốc nếu A trống và giữ bước CM đã hoàn thành. Đề xuất máy và nhân công theo luồng CM cũ vẫn chuyển Cung ứng sau CM.
10. **Given** bước kiểm tra hoặc bước duyệt chi thiếu người đủ điều kiện, **When** người lập mở hộp chọn hoặc gửi hồ sơ, **Then** thông báo nêu bước, phân công dự án và cấu hình Luồng duyệt cần kiểm tra. Máy chủ giữ nguyên phiếu khi từ chối.

---

### User Story 5 - QS hai chiều và bàn giao (Priority: P2)

QS công trường lập đợt nghiệm thu khối lượng đầu ra (với chủ đầu tư) và đầu vào (với thầu phụ). CM duyệt cấp 2. Cuối dự án hoàn tất hoàn công và bàn giao.

**Why this priority**: đầu ra sinh mốc phải thu, đầu vào sinh đề nghị thanh toán.

**Independent Test**: lập QS mỗi chiều, duyệt, thay thế, rồi kiểm tra các điều kiện sẵn sàng bàn giao. Với đợt đầu ra, thử đúng bằng BOQ, vượt một đơn vị, cộng dồn hai đợt, VO trước và sau khi chủ đầu tư xác nhận.

**Acceptance Scenarios**:

1. **Given** QS Upstream, **Then** liên kết hợp đồng chủ đầu tư và mốc phải thu. QS Downstream liên kết hợp đồng thầu phụ và hồ sơ phải trả. Hai chiều không gộp và không suy từ dấu của số tiền.
2. **Given** khối lượng đã duyệt, **When** sửa, **Then** server từ chối. Sửa bằng phiên bản thay thế hoặc đảo.
3. **Given** QS bị thay thế sau khi trình đề nghị thanh toán, **Then** tạo revision của cùng đề nghị, giữ số hóa đơn, duyệt lại. Nếu bị thay thế sau khi duyệt thì không chi tiền đến khi revision mới được duyệt.
4. **Given** thiếu nghiệm thu từng phần đã duyệt, danh mục hoàn công bắt buộc chưa cấu hình hoặc chưa duyệt hết, còn punchlist chưa xử lý, chạy thử chưa đánh dấu hoặc thiếu ghi chú ít nhất 3 ký tự, hoặc checklist chưa xong, **When** chuyển Sẵn sàng bàn giao hoặc hoàn tất bàn giao, **Then** server từ chối.
5. **Given** Hoàn tất bàn giao, **When** không có người ký hoặc không có quyền hoàn tất, **Then** server từ chối.
6. **Given** màn hình cũ, **When** lưu bàn giao, **Then** server trả xung đột đồng thời.
7. **Given** BOQ đã duyệt 500 tấn thép, chưa có đợt nào, **When** QS lưu đợt đầu ra 600 tấn, **Then** đợt gửi 500 tấn, 100 tấn ghi "Khối lượng chờ VO", giá trị xác nhận tính trên 500 tấn.
8. **Given** đợt trước đã gửi 500 trên 500 tấn, **When** đợt mới nhập 1 tấn, **Then** 1 tấn chờ VO và đợt không gửi được khi không còn dòng nào có khối lượng gửi.
9. **Given** VO tăng 100 tấn đã được duyệt nội bộ, chưa có xác nhận của chủ đầu tư, **Then** đợt đầu ra vẫn chỉ gửi được 500 tấn. **When** VO ghi xác nhận của chủ đầu tư, **Then** lưu lại đợt thì gửi được 100 tấn.
10. **Given** đợt bị thay thế hoặc đảo, **Then** khối lượng của đợt cũ không còn tính vào phần đã gửi.
11. **Given** mọi dòng của đợt đều chờ VO, **Then** lưu Nháp được. **When** gửi Phòng CM, **Then** server từ chối và nhắc ghi xác nhận của chủ đầu tư rồi lưu lại đợt.
12. **Given** BOQ 500 tấn được tải lại thành 600 tấn trước khi có đợt đầu ra hay VO nào, **Then** mức gửi là 600. **Given** BOQ được tải lại sau khi đợt đầu tiên đã gửi Phòng CM, **Then** mức gửi vẫn theo BOQ cũ.
13. **Given** BOQ giữ dạng file rồi có VO thêm dòng, chưa có BOQ hợp đồng nào khác có dòng, **Then** không kiểm khối lượng và đợt ghi rõ lý do. **Given** BOQ có dòng rồi tải thêm BOQ dạng file, **Then** vẫn kiểm theo BOQ có dòng.
14. **Given** đợt đã duyệt có một dòng gửi 0 và một dòng gửi 10, **When** lập đợt đảo, **Then** chỉ mang dòng gửi 10 và đảo được.
15. **Given** hồ sơ Sẵn sàng bàn giao, **When** chọn Chủ đầu tư trả lại mà không ghi lý do ít nhất 3 ký tự, **Then** server từ chối; có lý do thì hồ sơ sửa được và gửi lại được sau khi kiểm lại mọi điều kiện.
16. **Given** (#894) đợt đang chờ Phòng CM, **When** người lập rút kèm lý do, **Then** đợt về Nháp, lịch sử giữ lý do, người đã chọn bị xóa và gửi lại phải chọn lại.
17. **Given** (#894) PM đã chọn bị ngừng hoạt động khi đợt còn chờ Phòng CM, **When** người có `construction.qs.manage` rút, **Then** được; khi mọi người đã chọn còn xử lý được thì người đó bị từ chối.
18. **Given** (#894) người lập mất quyền vào dự án và đợt bị trả, **When** QS khác nhận lại kèm lý do, **Then** người mới sửa và gửi được, còn người cũ và người mới đều không kiểm hay duyệt được.
19. **Given** (#894) người lập còn đủ quyền, **When** người khác nhận lại, **Then** máy chủ từ chối.
20. **Given** (#894) đợt đã ghi nhận gửi chủ đầu tư, **When** lưu trữ, **Then** máy chủ từ chối và chỉ cách lập đợt điều chỉnh hoặc đợt đảo.
21. **Given** (#894) đợt chờ PM, **When** người lập rút, **Then** kết quả kiểm bị xóa, Phòng CM đã kiểm được báo, và gửi lại phải kiểm lại.
22. **Given** (#894) người duyệt cuối đã chọn không còn là PM, **When** họ duyệt, **Then** máy chủ từ chối và đợt không nằm trong việc chờ của họ.
23. **Given** (#894) PM của dự án có `construction.qs.create`, **When** nhận lại đợt, **Then** máy chủ từ chối.

---

### User Story 6 - RFI trên công trường (Priority: P3)

BCH lập RFI, người thực hiện (hoặc người giữ quyền phân RFI) trả lời, người có quyền lập RFI đóng hoặc hỏi lại.

**Why this priority**: ghi lại làm rõ giữa công trường và thiết kế theo TC-M16.

**Independent Test**: lập RFI có người thực hiện, lập RFI chờ phân người, phân người, trả lời, đóng.

**Acceptance Scenarios**:

1. **Given** RFI chọn Phòng Thiết kế, **Then** RFI ở Chờ phân người và chưa ai trả lời được.
2. **Given** TBP Thiết kế phân người chưa ở trong đội dự án, **Then** hệ thống thêm người đó vào đội rồi thông báo.
3. **Given** RFI chờ trả lời quá ngày yêu cầu, **Then** hiện Quá hạn.
4. **Given** xuất sổ TC-M16, **Then** hệ thống lưu bản xuất vào tài liệu dự án, nhóm Chuẩn bị thi công.
5. **Given** RFI đã có trả lời, **When** người có quyền lập RFI của dự án (không chỉ người lập) hỏi lại hoặc đóng, **Then** được làm. **When** người chỉ có quyền xem, như người thực hiện, thử đóng hoặc hỏi lại, **Then** server từ chối 403. **Given** RFI giao cho một KTS, **When** TBP Thiết kế trả lời thay, **Then** được trả lời; thành viên khác thì bị từ chối. Cập nhật 12/12/2026.

### User Story 7 - Sổ shop drawing của công trường (Priority: P2)

Ban chỉ huy công trường (BCH) biết shop drawing nào phải trình, đã trình chưa, đã duyệt chưa và trễ bao nhiêu ngày. Sổ lập theo Dự án theo biểu mẫu TC-M04.

**Why this priority**: phiếu PH-07 của Góp ý lập trình v2 (M-05). Hệ thống chỉ quản lý bản vẽ thiết kế chi tiết của phòng Thiết kế, chưa có sổ này.

**Independent Test**: chỉ huy trưởng lập 3 dòng kế hoạch, trình một dòng, bị yêu cầu sửa, trình lại, được duyệt, phân phối cho một người trong đội, rồi xuất sổ.

**Acceptance Scenarios**:

1. **Given** chỉ huy trưởng lập 3 dòng kế hoạch, **When** một dòng quá ngày trình theo kế hoạch mà chưa trình, **Then** dòng đó hiện Trễ và đúng số ngày trễ.
2. **Given** một dòng đã trình rồi bị yêu cầu sửa, **When** BCH trình lại và được duyệt, **Then** lịch sử có đủ hai lần trình, mỗi lần giữ tệp và ý kiến.
3. **Given** bản đã duyệt được phân phối, **When** người nhận mở trên điện thoại, **Then** họ thấy thông báo và mở được tệp. Người không xem được dự án không mở được (quy tắc mở tệp: FR-029).
4. **Given** thành viên dự án không thuộc nhóm lập mà vai trò có quyền xem sổ, **Then** họ chỉ xem. Thành viên có vai trò Cung ứng, Kế toán, Kho hoặc Pháp lý không mở được sổ.
5. **Given** xuất sổ TC-M04, **Then** file Excel có đúng thứ tự cột của TC-M04 và hệ thống lưu một bản vào tài liệu dự án.
6. **Given** một dòng Đã phân phối, **When** người có quyền lập sổ thu hồi kèm lý do, **Then** người đã nhận có thông báo, dòng hiện nhãn Đã thu hồi kèm lý do và ngày, không còn là bản hiện hành và không bị tính trễ. Trình lại thì phân phối lần sau không làm mất người nhận và lý do của lần trước.
7. **Given** một dòng Kế hoạch lập nhầm, **When** người có quyền lập sổ hủy kèm lý do, **Then** dòng hiện Đã hủy, không còn trễ và vẫn nằm trong sổ và file xuất. Dòng đã trình không hủy được.
8. **Given** chủ đầu tư phát hành một bản vẽ, **When** BCH ghi bản đó kèm tệp và ngày nhận, **Then** dòng ghi thẳng Đã duyệt mà không cần ngày kế hoạch.
9. **Given** người nhận không có quyền xem sổ, **When** chọn họ làm người nhận phân phối, **Then** hệ thống từ chối và nói rõ lý do.

### User Story 8 - Trình duyệt mẫu vật tư với chủ đầu tư (Priority: P2)

Công trường theo dõi kết quả duyệt mẫu của chủ đầu tư hoặc tư vấn giám sát trước khi mua vật tư (M-10, QT-05 bước 4). Một phiếu có từ 1 đến 50 dòng vật tư.

**Tình huống nghiệm thu (#751, giai đoạn 3, 4 và 5 Implemented)**

1. Chỉ huy trưởng lưu phiếu Nháp có hai dòng vật tư cùng tên, khác vị trí dùng và chưa có mã. Phiếu trình được khi chưa có mã. Khi ghi kết quả Đạt, người ghi nhập mã bên nhận đã chọn và mã hiện trên phiếu. Hai dòng vật tư có thể cùng mã.
2. Một người khác có quyền quản lý và được truy cập dự án sửa phiếu Nháp trên. Người này bỏ dòng đầu rồi lưu. Dòng còn lại mang số 1, có ID mới và giữ đúng liên kết BOQ. Khi thêm một dòng rồi lưu, máy chủ trả về hai ID mới và đánh số 1, 2. Không thể bỏ hết các dòng.
3. Sau khi dự án đổi phiên bản BOQ, người sửa chuyển một hạng mục BOQ đã gắn từ dòng vật tư này sang dòng vật tư khác trong cùng lần lưu. Máy chủ cho phép chuyển. Nếu người sửa gắn thêm hạng mục BOQ của phiên bản cũ chưa có trên phiếu hoặc của dự án khác, máy chủ từ chối cả lần lưu.
4. Phiếu MV-01 có hai dòng vật tư G01 và G02. Tìm theo mã hoặc tên riêng của G02 trong sổ thi công vẫn thấy MV-01. Lần trình 1, người ghi gửi thiếu kết quả, gửi trùng hoặc chọn nhầm dòng vật tư của lần trình khác. Mỗi lần thử đều giữ phiếu ở Đã trình chủ đầu tư và không để lại tệp xác nhận.
5. Người ghi gửi kết quả theo thứ tự ngược. G01 Đạt, G02 Không đạt vì sai màu. Phiếu Không đạt. Nếu chưa có phiếu đạt cho các hạng mục BOQ này, yêu cầu vật tư và đề xuất nguồn lực cảnh báo dòng vật tư G02; hạng mục chỉ gắn G01 không còn cảnh báo. Người dùng vẫn gửi và duyệt được.
6. Người sửa thay G02 bằng G03 trên dòng vật tư số 2, đổi ngày kế hoạch rồi trình lại. Lần trình 2 chỉ có dòng số 2; dòng số 1 (G01) bị khóa và máy chủ từ chối mọi thay đổi của nó. G03 Đạt có ý kiến thì phiếu Đạt có ý kiến, hết cảnh báo và không thể trình lại. Nếu hai người cùng ghi, chỉ lần lưu hợp lệ đầu tiên thành công.
7. Excel và Word đều có ba hàng sổ theo thứ tự G01, G02, G03 dù G01 gắn hai hạng mục BOQ. Hàng sổ của G02 giữ ngày cũ và lý do sai màu. Hàng sổ của G03 ghi ngày mới và ý kiến mới. Thêm phiếu Nháp có hai dòng vật tư thì có năm hàng sổ. Hủy phiếu Nháp thì còn ba.
8. Một phiếu khác có dòng số 1 Không đạt và dòng số 2 Đạt. Máy chủ từ chối sửa hoặc bỏ dòng số 2, thêm dòng hoặc dùng lại số 1. Người có quyền quản lý bỏ dòng số 1, xác nhận, rồi lưu: phiếu thành Đạt. Lần trình trước vẫn có cả hai dòng với nội dung cũ.
9. Trình phiếu có hai tệp: hai tệp xuất hiện trong tài liệu dự án, thư mục `05_ThiCong/03_ChatLuong_NghiemThu`, và chờ đồng bộ Drive. Ghi kết quả thêm bản xác nhận. Người không có quyền xem phiếu mẫu vật tư không thấy các tệp. Gửi lặp lệnh trình không tạo thêm tệp.
10. Người xem tải phiếu TC-M06 của lần trình 2: chỉ có dòng vật tư của lần đó, mã phiếu có mã PJ và TC-M06, có chỗ ký của người đề nghị, đại diện nhà thầu và đại diện chủ đầu tư. Phiếu Nháp tải được bản chưa trình để in ký trước khi gửi.
11. Phiếu cũ chưa sửa và thiếu mã vẫn trình được. Phiếu cũ đang ở Đã trình chủ đầu tư vẫn nhận được kết quả dù thiếu mã. Phiếu đã trình hai lần có hai hàng sổ, giữ đúng dữ liệu và mở được tệp của từng lần trình.
12. Người chỉ có quyền xem đọc được lịch sử và xuất được sổ trong phạm vi dự án. Máy chủ từ chối khi họ sửa phiếu hoặc ghi kết quả.
13. Người có quyền quản lý lưu được phiếu có 1 hoặc 50 dòng vật tư, mã dài 100 ký tự và ghi chú dài 1.000 ký tự. Giao diện và máy chủ từ chối phiếu có 0 hoặc 51 dòng vật tư, mã dài 101 ký tự hoặc ghi chú dài 1.001 ký tự.

**Cách kiểm tra**. Kiểm thử tích hợp đi từ lập phiếu đến xuất sổ. Kiểm thử chuyển dữ liệu dùng SQL Server riêng với `NICON_SQL_TEST_CONNECTION`. Chỉ huy trưởng (`SITE_COMMANDER`) thực hiện lại quy trình trên giao diện thật ở màn hình máy tính và chiều rộng 390 px.

**Kiểm tra phiếu một vật tư đã giao**. Chỉ huy trưởng lập phiếu gắn hai hạng mục BOQ, trình kèm ba ảnh rồi ghi Không đạt kèm ý kiến và bản xác nhận. Cả hai hạng mục BOQ đều hiện cảnh báo. Hạng mục BOQ chưa có phiếu không hiện cảnh báo. Sau khi trình lại và ghi Đạt, cả hai cảnh báo biến mất.

**Acceptance Scenarios**:

1. **Given** chỉ huy trưởng trình một phiếu, **When** chủ đầu tư trả Không đạt rồi BCH trình lại và được Đạt, **Then** lịch sử có đủ hai lần trình, mỗi lần giữ tệp, ý kiến, ngày và bản xác nhận.
2. **Given** phiếu Đã trình chủ đầu tư, **When** người ghi kết quả bỏ trống ngày hoặc bản xác nhận, **Then** hệ thống từ chối và nêu trường còn thiếu. Với Đạt có ý kiến hoặc Không đạt mà thiếu nội dung ý kiến cũng bị từ chối.
3. **Given** phiếu quá ngày cần có ý kiến mà còn Đã trình chủ đầu tư, **Then** phiếu hiện Trễ và đúng số ngày trễ, và người lập nhận đúng một thông báo vào ngày đầu bị trễ.
4. **Given** dòng BOQ có phiếu chưa đạt (chưa phiếu nào đạt mọi dòng vật tư gắn với dòng BOQ đó, theo FR-043e), **When** người lập hoặc người duyệt mở yêu cầu vật tư có dòng đó, hoặc BCH và CM mở đề xuất nguồn lực kiểu vật tư có dòng đó, **Then** họ thấy cảnh báo mẫu chưa đạt và vẫn gửi hoặc duyệt được.
5. **Given** dòng BOQ chưa từng có phiếu, hoặc đã có một phiếu đạt mọi dòng vật tư gắn với dòng đó, **Then** yêu cầu vật tư không hiện cảnh báo cho dòng đó.
6. **Given** người dùng không thuộc nhóm lập, **Then** họ chỉ xem nếu vai trò có quyền xem; Kế toán, Kho, Pháp lý và các vai trò không có quyền xem không mở được phiếu.
7. **Given** một phiếu Nháp lập nhầm, **When** người có quyền lập hủy kèm lý do, **Then** phiếu hiện Đã hủy, vẫn nằm trong danh sách và không có nút xóa. Phiếu đã trình không hủy được.
8. **Given** dự án có phiếu, **When** quản trị xem tác động khi xóa dự án, **Then** nhóm phiếu hiện ở mức Xóa, kèm số lượng và mã phiếu.
9. **Given** dự án có phiếu trình hai lần, phiếu Nháp và phiếu Đã hủy, **When** người có quyền xem xuất sổ TC-M05, **Then** file Excel có đúng thứ tự 8 cột của biểu mẫu, phiếu một vật tư trình hai lần có hai dòng giữ hai ngày kế hoạch của từng lần, phiếu Nháp có ngày kế hoạch và trống ngày trình, ngày duyệt. Phiếu Đã hủy không có dòng. Chân trang có mã PJ và mã TC-M05.

### User Story 9 - Nghiệm thu nội bộ rồi mới mời chủ đầu tư (Priority: P2)

Chủ đầu tư và tư vấn giám sát chỉ được mời khi hồ sơ QA/QC đã qua hai bước nội bộ: Chỉ huy trưởng (CHT) kiểm tra, rồi Phòng CM duyệt. Kết quả của chủ đầu tư ghi vào hồ sơ bằng bản scan biên bản đã ký.

**Why this priority**: việc M-09 và câu 12 của Góp ý lập trình v2 (19/11/2026): "Đạt thì mới mời chủ đầu tư/tư vấn giám sát; chữ ký chủ đầu tư ghi nhận bằng bản scan biên bản đã ký". Hiện hồ sơ QA/QC chỉ có một bước Phòng CM duyệt (xem FR-023).

**Independent Test**: KS QA/QC lập và gửi hồ sơ, CHT kiểm tra đạt, Phòng CM duyệt, CHT ghi ngày mời chủ đầu tư rồi ghi chủ đầu tư đạt kèm bản scan. Hồ sơ khóa. Lần khác chủ đầu tư không đạt: hồ sơ về Nháp, lịch sử giữ kết quả lần trước, đi lại từ đầu.

**Acceptance Scenarios**:

1. **Given** hồ sơ do KS QA/QC lập, **When** gửi, **Then** hồ sơ chờ CHT của dự án. Phòng CM không duyệt được hồ sơ chưa qua CHT.
2. **Given** hồ sơ chờ CHT, **When** CHT kiểm tra đạt, **Then** hồ sơ chờ Phòng CM. Khi CHT trả lại kèm lý do, hồ sơ về Nháp.
3. **Given** hồ sơ chờ Phòng CM, **When** Phòng CM duyệt, **Then** hồ sơ là Đạt nội bộ. Khi Phòng CM trả lại kèm lý do, hồ sơ về bước chờ CHT kiểm tra, trừ hồ sơ do chính CHT lập thì về Nháp.
4. **Given** CHT tự lập hồ sơ, **When** gửi, **Then** hồ sơ đi thẳng tới Phòng CM. CHT không tự kiểm tra hồ sơ mình lập, và người lập không tự duyệt.
5. **Given** hồ sơ chưa Đạt nội bộ, **When** CHT ghi ngày mời chủ đầu tư hoặc tư vấn giám sát, **Then** hệ thống từ chối. Ngày mời không trước ngày Đạt nội bộ và không sau hôm nay.
6. **Given** hồ sơ Chờ chủ đầu tư, **When** CHT ghi chủ đầu tư đạt mà chưa có bản scan biên bản đã ký, **Then** hệ thống từ chối và nêu thiếu bản scan. Có bản scan thì hồ sơ thành chủ đầu tư đã nghiệm thu và khóa.
7. **Given** hồ sơ Chờ chủ đầu tư, **When** CHT ghi chủ đầu tư không đạt kèm lý do, **Then** hồ sơ về Nháp và đi lại từ đầu. Lịch sử giữ kết quả lần trước, người ghi và thời điểm.
8. **Given** hồ sơ nghiệm thu trước đây đã được Phòng CM duyệt, **When** hệ thống chuyển sang quy trình mới, **Then** hồ sơ là Đạt nội bộ và vẫn là bằng chứng hợp lệ ở nơi đang dùng.
9. **Given** một người đến lượt kiểm tra hoặc duyệt, **When** mở tab Chờ tôi duyệt, **Then** thấy hồ sơ đó.

### User Story 10 - Kế hoạch cuốn chiếu 2 tuần của BCH (Priority: P2)
Mỗi tuần, Chỉ huy trưởng (CHT) hoặc KS hiện trường lập kế hoạch nhìn trước 14 ngày cho Dự án. Buổi họp tuần xem được hai tuần tới làm gì và tuần trước lệch bao nhiêu.
**Why this priority**: việc M-08 của Góp ý lập trình v2 và QT-05 bước 4. Hiện chỉ có tiến độ tổng thể và S-Curve, chưa có kế hoạch ngắn hạn.
**Independent Test**: lập kế hoạch tuần, nhập % dự kiến, cập nhật % thực tế ở tiến độ BCH, xem độ lệch và ghi nguyên nhân, lập kế hoạch tuần sau, rồi thử sửa kế hoạch tuần cũ.
**Acceptance Scenarios**:
1. **Given** Dự án đã có tiến độ CM công bố, **When** CHT hoặc KS hiện trường lập kế hoạch cho tuần hiện tại (bắt đầu Thứ Hai), **Then** kế hoạch có sẵn các công việc của tiến độ CM nằm trong 14 ngày kể từ Thứ Hai đó, cùng công việc tuần trước chưa xong.
2. **Given** một dòng kế hoạch, **Then** dòng có người phụ trách, % dự kiến cuối tuần thứ nhất, % dự kiến cuối tuần thứ hai và vướng mắc nếu có.
3. **Given** % dự kiến cuối tuần thứ nhất là 60% và % thực tế ở tiến độ BCH là 45%, **Then** dòng hiện độ lệch −15 điểm và yêu cầu ghi nguyên nhân.
4. **Given** kế hoạch tuần trước đã đóng có dòng chậm chưa ghi nguyên nhân, **When** lập kế hoạch cho tuần mới, **Then** hệ thống từ chối và nêu các dòng còn thiếu.
5. **Given** đã sang tuần mới, **When** sửa kế hoạch tuần cũ, **Then** hệ thống từ chối. Kế hoạch tuần cũ chỉ xem, và ngày của tiến độ gốc không đổi.
6. **Given** công việc đang nằm trong dòng của một kế hoạch, **When** người dùng lưu trữ công việc đó, **Then** hệ thống từ chối và nêu kế hoạch đang dùng.
7. **Given** người không thuộc Dự án, **When** mở kế hoạch, **Then** hệ thống từ chối. PM và Phòng CM xem được mọi kế hoạch của Dự án.
### User Story 11 - Phiếu gia hạn tiến độ (Priority: P2)
Mỗi lần xin thêm ngày cho một công việc có lý do, bằng chứng và người duyệt. Người lập là Chỉ huy trưởng hoặc KS hiện trường; PM của Dự án duyệt.
**Why this priority**: việc M-08 và mục 7 câu 11 của Góp ý lập trình v2: đổi tiến độ gốc phải có lý do và PM duyệt. QT-05 bước 4, biểu mẫu PH-09. Ma trận phê duyệt không có dòng riêng cho phiếu này.
**Independent Test**: lập phiếu xin 7 ngày, gửi, duyệt bằng PM của Dự án, thử duyệt bằng PM Dự án khác, rồi lập phiên bản tiến độ CM mới chọn phiếu.
**Acceptance Scenarios**:
1. **Given** phiếu xin 7 ngày đã gửi, **Then** PM của Dự án nhận thông báo và thấy phiếu ở tab Chờ tôi duyệt.
2. **Given** PM của Dự án khác hoặc chính người lập, **When** duyệt, **Then** server từ chối.
3. **Given** phiếu đã duyệt, **Then** ngày công việc và tiến độ gốc chưa đổi, và biểu mẫu tạo phiên bản tiến độ CM mới chọn được phiếu này.
4. **Given** ngày mới sau ngày kết thúc hợp đồng, **Then** phiếu hiện cảnh báo cần phụ lục hợp đồng, và vẫn duyệt được.
5. **Given** phiếu đang chờ và Dự án đổi PM, **Then** PM mới thấy nút duyệt, PM cũ không còn duyệt được.
6. **Given** PM đã ủy quyền loại phiếu này, **When** người nhận ủy quyền duyệt, **Then** phiếu được duyệt và lịch sử ghi người duyệt thay.

### Edge Cases

- Nhật ký đã gửi hoặc đã xác nhận chỉ sửa sau khi mở lại về Nháp.
- Nhật ký công trường, nghiệm thu, hoàn công, bàn giao, công việc thi công, lỗi Punch, vi phạm HSE, hồ sơ QA/QC, yêu cầu nguồn lực và đợt QS xóa bằng lưu trữ rồi mới xóa vĩnh viễn (FR-070, FR-073, FR-076). Hồ sơ thi công khác chỉ xóa hẳn bản nháp và bản bị từ chối; hồ sơ đã duyệt hoặc đóng đổi bằng thao tác trạng thái.
- Bản nháp hoặc dữ liệu chưa đồng bộ không tính là bằng chứng duyệt hay KPI.
- CM tạo được hồ sơ thay BCH và sửa, gửi được bản nháp của BCH nếu có quyền duyệt của phân hệ. Riêng đợt QS chỉ người lập sửa và gửi, để người kiểm tra và người duyệt không tự duyệt số mình đã sửa (FR-024a). Yêu cầu nguồn lực chỉ người lập gửi được, và phiếu bị trả về chỉ người lập sửa. Lưu trữ, khôi phục và xóa vĩnh viễn chỉ xét quyền tương ứng (FR-076, FR-077).
- Liên kết trong hồ sơ bàn giao chỉ nhận HTTP(S) hoặc đường dẫn nội bộ bắt đầu bằng `/`. Liên kết khác chỉ hiện dạng chữ.
- Tài liệu bằng chứng QA/QC phải có sẵn trong Tài liệu dự án và chỉ xuất hiện một lần trong một hồ sơ. Hệ thống không đoán loại từ tên tệp.
- Bản vẽ thi công liên kết tối đa 200 bản vẽ IFC đã phát hành cùng dự án. Chưa có tự thay revision: bản IFC Hết hiệu lực khi có Rev mới (`003-design` FR-031 đến FR-037, issue #512, Partial) không còn chọn được, công việc đang gắn hiện nhãn và nút chuyển sang Rev mới.
- Xác nhận cung ứng không thay duyệt QS hay thanh toán.
- Hai người cùng gửi hai đợt đầu ra trên cùng hạng mục: server chỉ cho đợt còn đủ mức, đợt kia phải lưu lại để tách.
- Đợt chờ Phòng CM theo luồng cũ cần gửi lại. Các lần gửi lại giữ mốc gửi lần đầu để tính BOQ.
- Thu hồi xác nhận chủ đầu tư không đổi đợt đã được Phòng CM duyệt; mức còn lại của hạng mục nhỏ nhất là 0.
- Mất kết nối: BCH cần thử lại an toàn, gửi trùng không tạo bản ghi trùng (hiến pháp). Ảnh Punch chờ gửi theo FR-022a.
- Dòng BOQ của phiếu nhận dạng theo mã hạng mục trong dự án, như yêu cầu vật tư (`BoqLineage`). Khi BOQ thi công có phiên bản mới được duyệt, phiếu vẫn tính cho cùng hạng mục.
- Một dòng BOQ có nhiều phiếu thì chỉ cần một phiếu Đạt hoặc Đạt có ý kiến là hết cảnh báo.
- Phiếu Đạt hoặc Đạt có ý kiến không trình lại. Đổi sang mẫu khác thì lập phiếu mới.
- Dòng BOQ chỉ có phiếu Nháp vẫn hiện cảnh báo, vì mẫu đã có nhưng chưa đạt.
- Dự án chưa có tiến độ CM công bố thì chưa lập được kế hoạch cuốn chiếu, và hệ thống nói rõ cần Phòng CM công bố tiến độ trước. Hai người lập cùng lúc một tuần của cùng Dự án chỉ tạo một kế hoạch, người sau nhận thông báo kế hoạch đã có. Công việc bị xóa khỏi tiến độ gốc bằng phiên bản mới không làm mất dòng của kế hoạch đang mở.

## Requirements

### Functional Requirements

- **FR-001** (Implemented): Hệ thống MUST tách người lập và người duyệt cho đề xuất vật tư, QA/QC, QS, vi phạm HSE, VO. Server MUST từ chối duyệt độc lập hồ sơ do chính người đó lập. Nút duyệt MUST chỉ hiện với người duyệt. Quy tắc VO ghi ở `007-finance` FR-006, FR-007.
- **FR-002** (Implemented): Phòng CM MUST làm việc trên chính hồ sơ BCH lập, mỗi khu vực CM hiện mọi trạng thái.
- **FR-003** (Implemented): Server MUST chỉ cho dự án sang `ReadyToStart` hoặc `InConstruction` khi gate đạt: IFC đã phát hành cho mốc khởi công, giấy phép bắt buộc đã cấp và còn hạn hoặc được miễn áp dụng có người duyệt (chỉ xét mục bắt buộc theo [004 FR-011, FR-018](../004-permits/spec.md)), tiến độ cơ sở đã công bố, kế hoạch BCH và nguồn lực đã duyệt, Ngân sách cơ sở đã khóa. BB-03 (kế hoạch chất lượng kèm quyết định thành lập BCH) và BB-04 (giao nhận và định vị mặt bằng) MUST luôn bắt buộc. BB-03 là chứng từ riêng (`QualityPlanDocumentId`), gắn bằng tài liệu dự án còn hiệu lực cùng dự án, theo cùng quy tắc minh chứng với BB-04. Form Điều kiện khởi công nêu BB-03 và BB-04 luôn bắt buộc, không còn ô bỏ chọn BB-04, và mọi chữ mới có đủ tiếng Việt, Anh, Trung, Nhật; giá trị cũ `SiteHandoverRequired` bị bỏ qua và server luôn ghi `true`. Một đánh giá cũ đạt mà thiếu BB-03 giữ nguyên làm lịch sử, lần đánh giá kế tiếp báo thiếu. Biện pháp thi công, kế hoạch HSE MUST bắt buộc khi CM đánh dấu cho phiên bản chuẩn bị. Gate MUST lưu bản chụp bằng chứng và người kiểm tra.
- **FR-004** (Implemented): Baseline đã công bố MUST NOT ghi đè hay mở khóa. Thay đổi MUST tạo phiên bản mới, PM duyệt, có lịch sử. Người lập và người gửi bản tiến độ MUST NOT duyệt, kể cả khi được PM ủy quyền (issue #938). Email yêu cầu và kết quả duyệt theo người gửi (`002-crm-sales` FR-037). Khi đang thi công, áp dụng FR-004a đến FR-004c.
- **FR-004a** (Implemented, issue #885): Khi dự án Đang thi công, thay đổi hồ sơ chuẩn bị (tham chiếu và tài liệu WBS, tiến độ, S-curve, BCH, nguồn lực, ngân sách, BB-03, BB-04, biện pháp thi công, kế hoạch HSE) MUST đi qua một đề nghị. Đề nghị là bản ghi riêng, có lý do 3 đến 500 ký tự, và chỉ khi được duyệt mới sinh phiên bản mới. PM của dự án, hoặc người được PM ủy quyền mà không phải người gửi, duyệt; PM phải đang hoạt động, có quyền xem hồ sơ chuẩn bị và không phải người lập hay người gửi. Người duyệt được chốt lúc gửi: nếu dự án đổi PM hoặc PM đó mất quyền, không ai duyệt hay từ chối được, Phòng CM rút rồi gửi lại. Mỗi dự án có tối đa một đề nghị chờ duyệt; người có quyền chuẩn bị của Phòng CM rút được đề nghị, như bản nháp baseline tiến độ. Đề nghị chờ duyệt, bị từ chối hoặc đã rút MUST NOT đổi trạng thái dự án hay bản đang hiệu lực. Server MUST từ chối duyệt khi bản đang hiệu lực không còn là bản gốc của đề nghị. Khi duyệt, bản cũ thành Superseded, bản mới giữ Đang thi công, thời điểm khởi công, bản chụp gate của lần khởi công và các dấu đã đủ điều kiện; cổng khởi công không chạy lại. Tài liệu trong đề nghị phải còn hiệu lực, cùng dự án và không xóa được khi đề nghị chờ duyệt. Tài liệu bản đang hiệu lực đã có thì thay được nhưng MUST NOT bỏ trống. Yêu cầu bàn giao mặt bằng, biện pháp thi công và kế hoạch HSE MUST NOT chuyển từ có sang không; chuyển từ không sang có phải kèm tài liệu. Server MUST chặn đề nghị không đổi gì, thiếu một trong sáu tham chiếu, dùng một tài liệu cho hai ô, hoặc chọn tài liệu ngoài ba danh mục Nghiệm thu thi công, Chuẩn bị thi công và Bàn giao. Từ chối phải có lý do. Đổi nhân sự BCH làm ở thành viên dự án; chỉ tạo phiên bản khi thay tham chiếu hoặc tài liệu BCH.
- **FR-004b** (Implemented, issue #885): Khi dự án Đang thi công, server MUST tự xác định đổi ngân sách hoặc phạm vi bằng cách so với bản đang hiệu lực. Hồ sơ chuẩn bị: một trong `BudgetBaselineReference`, `BudgetBaselineDocumentId`, `WbsBaselineReference`, `WbsBaselineDocumentId` khác (chuỗi so sau khi cắt khoảng trắng). Tiến độ: so tập công việc lá có tỷ trọng với bản đã công bố mới nhất, khớp theo mã nội bộ của công việc, không theo mã WBS. Thêm hoặc mất công việc, gộp công việc, hoặc đổi một công việc giữa việc thường và mốc là đổi phạm vi. Chia nhỏ một công việc không tính khi công việc cũ vẫn còn, mọi việc mới có WBS nằm dưới nó trong bản mới, không việc cũ nào chuyển vào nhánh (trừ mốc vẫn là mốc) và tổng tỷ trọng các việc lá của nhánh bằng tỷ trọng cũ (sai số 0,0001). Đổi ngày, quan hệ trước sau, lịch làm việc, tên, mã WBS, chỉ huy trưởng hoặc chỉ tỷ trọng không đòi VO. Thêm, bớt hoặc dời một mốc cũng không đòi VO, trừ khi thêm hoặc dời mốc vào làm con của một công việc lá có tỷ trọng, vì công việc đó không còn là việc lá. Trước khi duyệt, PM MUST thấy việc thêm, việc mất và chênh lệch tỷ trọng.
- **FR-004c** (Implemented, issue #885): Khi đổi ngân sách hoặc phạm vi, phiên bản MUST chọn một VO (lệnh phát sinh, `007-finance` FR-006) Đã duyệt của cùng dự án. VO đã chọn luôn được kiểm, kể cả khi không bắt buộc. Thiếu khi bắt buộc hoặc không hợp lệ thì server chặn khi tạo, khi gửi và khi PM duyệt, với mã lỗi ổn định, nêu phần đã đổi và việc cần làm tiếp; bản nháp tiến độ thiếu VO không được lưu và màn hình giữ dữ liệu đã nhập. Màn hình xếp VO mới duyệt lên đầu nhưng không chọn sẵn. Một VO dùng được cho cả tiến độ và hồ sơ chuẩn bị, qua nhiều phiên bản. PM thấy mã, tên, hợp đồng, giá trị, ngày duyệt, xác nhận của chủ đầu tư và các phiên bản đã dùng VO đó. VO đổi giá hợp đồng chưa có xác nhận của chủ đầu tư thì không chặn, người gửi và PM thấy cảnh báo. Với hồ sơ chuẩn bị, đề nghị (gắn với phiên bản mới) lưu VO đã chọn, lý do, người gửi, người duyệt, thời điểm và ghi chú duyệt. Với tiến độ, phiên bản lưu VO đã chọn, người lập, PM duyệt, thời điểm công bố và ghi chú; lượt người được ủy quyền quyết được ghi ở nhật ký ủy quyền; bản cũ chỉ xem, bản chụp tiến độ cũ giữ bản baseline cũ.

  Căn cứ (quyết định ủy quyền 28/12/2026 và 30/12/2026): [P6: About Baselines](https://docs.oracle.com/cd/G48897_01/p6help/en/6630_1.htm) coi baseline là ảnh chụp không đổi; [Procore: Lock a Budget](https://v2.support.procore.com/product-manuals/budget-project/tutorials/lock-a-budget) và [Configure Settings: Budget](https://v2.support.procore.com/product-manuals/budget-project/tutorials/configure-settings-budget) chỉ cho đổi ngân sách đã khóa qua chứng từ thay đổi; [Procore: trạng thái change order](https://support.procore.com/faq/what-are-the-default-statuses-for-change-orders-in-procore) và [so sánh phiên bản tiến độ](https://v2.support.procore.com/product-manuals/scheduling-project/tutorials/compare-and-manage-schedule-versions/). Góp ý NICON `Gop_y_lap_trinh_v2_NICON_Management_System.md` dòng 265 (đổi baseline có lý do, PM duyệt): theo. Dòng 288 (xác nhận trước khi thi công): chỉnh thành cảnh báo ở bước baseline, vì FR-025 đã chặn đưa khối lượng chưa xác nhận vào đợt gửi chủ đầu tư. Dòng 290 (VO duyệt xong tự cập nhật ngân sách): chỉnh; BOQ tự cập nhật, tài liệu ngân sách cơ sở vẫn qua phiên bản mới có PM duyệt. Rủi ro còn lại của cảnh báo: phần việc chưa được chủ đầu tư xác nhận vẫn có thể thi công và phát sinh chi phí. Người duyệt là PM của dự án, giống baseline tiến độ, không phải vai trò cấu hình ở Luồng duyệt. Không theo cách Admin mở khóa ngân sách hoặc khôi phục phiên bản tiến độ cũ, vì baseline đã khóa không mở lại. Ngoại lệ chia nhỏ công việc là suy luận của dự án, không lấy từ nguồn ngoài. Giới hạn: server so mã tài liệu và tham chiếu, không đọc nội dung tệp.
- **FR-005** (Implemented): % thực tế MUST lấy từ báo cáo BCH với người và thời điểm. Tỷ trọng công việc lá MUST cộng đúng 100%, PM duyệt độc lập. Độ chậm MUST bằng % kế hoạch trừ % thực tế bằng điểm phần trăm. Chậm lớn hơn ngưỡng cấu hình MUST bắt buộc giải trình, kế hoạch khắc phục, hạn. Thiếu báo cáo MUST hiện chưa có dữ liệu.
- **FR-005a** (Implemented): Nhiệm vụ thi công gắn mốc tiến độ tổng giữ khung cứng theo FR-019 của `001-projects`; muốn thêm thời gian thì lập phiếu gia hạn (FR-065). Phiếu đã duyệt không đổi ngày nhiệm vụ (FR-067): ngày chỉ nới được khi bản tiến độ tổng mới mở rộng mốc. Khi bản tiến độ mới đẩy nhiệm vụ ra ngoài mốc, chi tiết nhiệm vụ hiện lời nhắc, và lần lưu không đổi mốc và ngày không bị chặn.
- **FR-006** (Implemented): Mỗi snapshot tiến độ MUST lưu đầu vào, phiên bản baseline và ngưỡng để tính lại. Ngưỡng mặc định 5 điểm (quyết định 24/10/2026), ADMIN đổi được ở `SiteSettings.CmScheduleDelayThresholdPercent`; chậm lớn hơn ngưỡng mới cảnh báo đỏ (hiến pháp, Principle III).
- **FR-007** (Implemented): Nhật ký công trường MUST có Nháp, Đã gửi, Đã xác nhận. Người lập hoặc người gửi MUST NOT xác nhận. Server MUST từ chối nhật ký đầu tiên của dự án chưa có BB-04 còn hiệu lực trong Điều kiện khởi công, mã lỗi `SITE_DIARY_HANDOVER_REQUIRED`, kể cả qua API; chỉ cần BB-04, không cần đủ các điều kiện khác. Dự án đã có nhật ký vẫn ghi tiếp. Thông báo từ chối có mã ổn định, nói thiếu BB-04 và dẫn tới mục Điều kiện khởi công; không có bản ghi nhật ký nào được lưu. Tài liệu BB-04 đã xóa hoặc đang chờ xóa không tính. Hai người cùng tạo nhật ký đầu tiên khi chưa có BB-04 đều bị từ chối.
- **FR-070** (Implemented): Nhật ký công trường ở mọi trạng thái được lưu trữ kèm lý do và khôi phục (`010-platform` FR-022, FR-027, FR-028); với bản Đã gửi hoặc Đã xác nhận, người lưu trữ hoặc khôi phục MUST có thêm quyền xác nhận nhật ký (`construction.diary.confirm`), giống thao tác mở lại, và máy chủ MUST từ chối nếu thiếu quyền này (`SITE_DIARY_LOCKED_NEEDS_CONFIRM`; quyết định ủy quyền ngày 22/12/2026). Bản đã lưu trữ không sửa, gửi, duyệt hay mở lại được, không xuất hiện trong danh sách mặc định, và không tính là "dự án đã có nhật ký" khi xét BB-04 (FR-007). Khôi phục đưa về đúng trạng thái cũ và không xét lại BB-04. Cùng dự án và ngày được lập nhật ký mới; khi đó khôi phục bản cũ bị từ chối (`SITE_DIARY_RESTORE_DATE_TAKEN`). Lý do lưu trữ dài 3 đến 500 ký tự. Lưu trữ nhiều bản một lần nhận tối đa 100 bản, lưu trữ các bản được phép và báo lỗi riêng cho từng bản bị từ chối. Xóa riêng một nhật ký chỉ áp dụng cho bản đã lưu trữ, theo xem ảnh hưởng, mã xác nhận và token kế hoạch; xóa vĩnh viễn cả dự án vận hành thì theo `010-platform` FR-010. Quyết định ủy quyền ngày 22/12/2026 cho các điểm BB-04 và trùng ngày.
- **FR-008** (Implemented): Biên bản nghiệm thu từng phần MUST có Bản nháp, Chờ duyệt, Đã duyệt, Bị từ chối, Đã huỷ. Người duyệt MUST là PM, Design Manager, Trưởng bộ phận Thiết kế hoặc Trưởng bộ phận Thi công và khác người lập, người gửi.
- **FR-009** (Implemented): Punchlist MUST có trạng thái Mở, Đang xử lý, Đã sửa, Đã xác nhận, Đã huỷ, cờ Trễ hạn, số lần mở lại. Máy chủ tính số ngày trễ (`overdueDays`) bằng ngày hiện tại theo múi giờ hiển thị (mặc định giờ Việt Nam) trừ ngày đến hạn. Lỗi Đã sửa vẫn tính trễ trong khi chờ xác nhận. Lỗi Đã xác nhận, Đã huỷ, chưa đến hạn, đến hạn hôm nay hoặc không có hạn trả về 0. CM và BCH thấy số ngày trên nhãn Trễ hạn khi giá trị lớn hơn 0.
  - **Huỷ lỗi (Implemented, issue #739).** Người thấy được lỗi, có cả quyền quản lý (`construction.punch.manage`) và quyền xác nhận lỗi (`construction.punch.verify`), được huỷ lỗi chưa lưu trữ ở trạng thái Mở, Đang xử lý hoặc Đã sửa. Lỗi Đã huỷ không huỷ lại được, nên ghi chú và nhật ký của lần huỷ giữ nguyên. Máy chủ chỉ cho chuyển sang Đã xác nhận qua thao tác xác nhận và sang Đã huỷ qua thao tác huỷ. Hai trạng thái này đều không chặn bàn giao. Quyết định theo ủy quyền ngày 28/12/2026; tham khảo [Procore, Punch List Workflow](https://v2.support.procore.com/faq-what-is-the-punch-list-work-flow) (đọc ngày 28/12/2026: người tạo đóng được mục đang Nháp hoặc Đang tranh chấp, người duyệt cuối đóng mục chờ đóng, quản trị punch list đóng ở mọi bước; trang không nói về huỷ).
- **FR-072** (Implemented, issue #750): Người có quyền `construction.punch.manage` và thấy được Dự án MUST gắn được ảnh JPG, PNG hoặc video MP4, MOV (tối đa 100 MB, nội dung đúng định dạng) và ghim lỗi trên một bản vẽ IFC đang hiệu lực của đúng Dự án. Tệp MUST là tài liệu dự án, đồng bộ Drive theo luồng tài liệu hiện có, và MUST NOT xóa được ở trang Tài liệu. Ảnh, video và ghim MUST giữ lại theo từng lần mở lại, không sửa và không xóa. Ghim MUST giữ đúng phiên bản bản vẽ đã ghim, kể cả khi có Rev mới. Lỗi Đã xác nhận hoặc Đã huỷ MUST NOT nhận thêm. Lỗi đã có ảnh, video hoặc ghim lưu trữ được nhưng MUST NOT xóa vĩnh viễn được (FR-080; quyết định ủy quyền 23/12/2026). Hồ sơ thiết kế còn ghim trên bản vẽ MUST NOT xóa được, người dùng đóng hồ sơ kèm lý do; xóa cả Dự án vẫn xóa ghim cùng lỗi (quyết định ủy quyền 23/12/2026). Lỗi chưa có tệp và ghim cũng đi qua lưu trữ trước khi xóa vĩnh viễn (FR-076). Phiên bản cũ mở được khi tệp bản vẽ gốc còn trong kho; hệ thống không chụp bản sao riêng. Ghim không đặt được trên tệp DWG. Danh sách lỗi MUST lọc được theo khoảng hạn (từ ngày, đến ngày) và đếm riêng Đã sửa với Đã xác nhận. Tải lại cùng một tệp trong cùng lần mở MUST NOT tạo bản thứ hai. Màn hình mở trước lần mở lại MUST bị từ chối và yêu cầu tải lại. Bản vẽ dạng ảnh chỉ nhận trang 1. Gửi lại cùng tệp hoặc cùng ghim MUST NOT ghi thêm nhật ký. Ảnh JPG trên 1 MB được thu cạnh dài còn tối đa 2048 px trước khi tải lên, giữ bản gốc nếu không nhỏ hơn. Ảnh chờ gửi theo FR-022a.
- **FR-073** (Implemented, issue #739): Biên bản nghiệm thu, hồ sơ hoàn công và biên bản bàn giao thay thao tác xóa bằng lưu trữ, khôi phục và xóa vĩnh viễn (`010-platform` FR-022, FR-027, FR-028). Mỗi loại có ba quyền riêng; vai trò đang quản lý loại hồ sơ được lưu trữ và khôi phục, chỉ SUPER_ADMIN và ADMIN được xóa vĩnh viễn. Lý do lưu trữ từ 3 đến 500 ký tự. Lưu trữ không đổi trạng thái, không đụng tệp hay Drive; khôi phục trả đúng trạng thái, người duyệt và tệp, không xét lại điều kiện; quá hạn thì từ chối.
- **FR-074** (Implemented, issue #739): Phạm vi lưu trữ theo trạng thái. Nghiệm thu: mọi trạng thái; Đã gửi và Đã duyệt cần thêm `construction.acceptance.approve`. Hoàn công: Nháp, Đã gửi, Đã duyệt, Đã hủy; Đã gửi và Đã duyệt cần thêm `construction.asbuilt.approve`; bản đã khóa (trạng thái `Archived`) không lưu trữ được. Bàn giao: chỉ Nháp và Đã hủy. Quyền duyệt cần cho cả lưu trữ lẫn khôi phục. Server MUST từ chối lưu trữ nghiệm thu hoặc hoàn công Đã duyệt khi Dự án có biên bản Đã bàn giao, hoặc cổng 6 hay cổng 7 đang chờ hay đã duyệt, và nêu lý do. Rời trạng thái Đã duyệt (nghiệm thu: hủy; hoàn công: mở lại hoặc hủy, không tính khóa) MUST đòi cùng quyền duyệt và cùng điều kiện bằng chứng, để việc lưu trữ không bị lách. Server MUST từ chối lưu trữ biên bản bàn giao đã từng bàn giao (số lần mở lại lớn hơn 0) khi cổng 6 hay cổng 7 đang chờ hay đã duyệt, dù trạng thái hiện tại là Nháp hay Đã hủy. Rút hồ sơ Đã gửi về Nháp hoặc hủy chỉ cần quyền quản lý; quyền duyệt chỉ chặn việc lưu trữ và khôi phục khi hồ sơ còn ở Đã gửi. Hồ sơ được khôi phục có thể không còn gắn công việc thi công hoặc bộ hồ sơ đã bị xóa trong thời gian lưu trữ.
- **FR-075** (Implemented, issue #739): Hồ sơ đã lưu trữ MUST NOT được tính để đạt điều kiện bàn giao, tỷ lệ đủ hồ sơ hoàn công, điều kiện và bằng chứng của cổng 6 và 7, hoàn tất Dự án, KPI, danh sách, số đếm và tệp xuất mặc định. Riêng việc xét Dự án đã có thi công hay chưa (để biết cổng 6 có áp dụng) vẫn tính cả bản đã lưu trữ, nên lưu trữ không làm mất cổng. Bản đã lưu trữ vẫn giữ mã, mã đó không cấp cho bản khác. Tiêu đề hoàn công chỉ cần duy nhất giữa bản đang dùng, khôi phục trùng tiêu đề thì từ chối. Lưu trữ biên bản bàn giao giải phóng chỗ một biên bản mỗi Dự án; khôi phục bị từ chối khi Dự án đã có biên bản khác. Nhãn "Đã lưu trữ" chỉ dùng cho xóa-lưu trữ; trạng thái `Archived` cũ của hồ sơ hoàn công hiển thị "Đã khóa", nút "Khóa hồ sơ". Xóa vĩnh viễn bỏ luôn dấu vết thi công của bản đó; nếu đó là dấu vết duy nhất, cổng 6 được xét lại theo dữ liệu còn lại. KPI nghiệm thu đạt lần đầu không tính bản đã lưu trữ. FR-073 đến FR-075 là quyết định được uỷ quyền ngày 24/12/2026; NICON chưa nêu quy tắc theo từng loại.
- **FR-076** (Implemented, issue #739): Công việc thi công, lỗi Punch, vi phạm HSE, hồ sơ QA/QC, yêu cầu nguồn lực và đợt QS MUST dùng lưu trữ, khôi phục và xóa vĩnh viễn theo FR-073, mỗi loại ba quyền riêng. Khác FR-073, khôi phục xét lại các điều kiện ở FR-078 và FR-079. Công việc thi công và lỗi Punch có lưu trữ nhiều bản: tối đa 100 bản một lần, lưu trữ các bản được phép và báo lỗi riêng cho từng bản bị từ chối; hệ thống xử lý việc sau trước, nên chọn cả chuỗi phụ thuộc vẫn lưu trữ được. Bản đã lưu trữ chỉ xem, khôi phục hoặc xóa vĩnh viễn được: máy chủ MUST từ chối sửa, gửi, duyệt, đổi trạng thái và thêm tệp. Mã của bản đã lưu trữ không cấp lại cho bản khác.
- **FR-077** (Implemented, issue #739): Lưu trữ và khôi phục MUST cần thêm quyền duyệt khi hồ sơ ở trạng thái dưới đây. Máy chủ từ chối nếu thiếu (`RECORD_ARCHIVE_NEEDS_APPROVE`).

| Loại hồ sơ | Trạng thái cần thêm quyền | Quyền thêm |
| --- | --- | --- |
| Công việc thi công | Không có | Không có |
| Lỗi Punch | Mọi trạng thái (chốt 28/12/2026 theo ủy quyền: hệ thống bỏ qua lỗi đã lưu trữ khi xét điều kiện bàn giao và khi tạo biên bản BB-12) | `construction.punch.verify` |
| Vi phạm HSE | Đã từng báo cáo (mọi trạng thái sau Nháp) | `construction.hse.confirm` |
| Hồ sơ QA/QC | Đã từng gửi, kể cả khi đã trả về Nháp | `construction.qa-qc.cm-review` |
| Yêu cầu nguồn lực theo luồng cũ | Chờ Phòng CM duyệt, Phòng CM đã duyệt | `construction.resource-request.cm-review` |
| Yêu cầu nguồn lực theo luồng mới | Chờ Chỉ huy trưởng, Chờ duyệt, Đã duyệt, Đã gửi MR | `construction.resource-request.approve` |
| Đợt QS | Chờ Phòng CM duyệt, Chờ PM duyệt, đã duyệt theo luồng cũ | `construction.qs.cm-review` |
| Đợt QS | PM đã duyệt | `construction.qs.approve` |

- **FR-078** (Implemented, issue #739): Máy chủ MUST từ chối lưu trữ và nêu hồ sơ liên quan khi: công việc nằm trong kế hoạch 2 tuần (tuần bất kỳ), có phiếu gia hạn (trạng thái bất kỳ) hoặc là việc trước của công việc đang dùng chưa hủy; yêu cầu nguồn lực đã tạo phiếu yêu cầu vật tư (mọi trạng thái của phiếu), đã gắn hợp đồng hoặc chứng từ cung ứng; đợt QS có đề nghị thanh toán còn hiệu lực (khác Đã hủy, Đã đảo; đề nghị Bị từ chối còn phải tạo revision nên vẫn chặn), là đợt điều chỉnh hoặc đảo đã duyệt, hoặc đang có đợt điều chỉnh, đảo chưa bị từ chối trỏ tới, hoặc đã ghi nhận gửi chủ đầu tư (#894). Đợt bị từ chối chỉ chặn việc xóa vĩnh viễn đợt gốc của nó. Khi Dự án có biên bản bàn giao Đã bàn giao, hoặc cổng 6 hay 7 đang chờ hay đã duyệt, máy chủ MUST từ chối cả lưu trữ lẫn khôi phục công việc chưa Hoàn thành và chưa Hủy, lỗi Punch chưa Hủy, hồ sơ QA/QC từ Đạt nội bộ trở lên và đợt QS đã duyệt. Vi phạm HSE và yêu cầu nguồn lực không phải bằng chứng bàn giao nên không bị chặn bởi điều kiện này. Máy chủ MUST từ chối khôi phục công việc, yêu cầu nguồn lực, hồ sơ QA/QC và đợt QS đang hiệu lực khi hạng mục WBS của hồ sơ không còn trong tiến độ tổng thể đã công bố, vì liên kết đó chặn lần công bố sau. Công việc đã hủy cũng không khôi phục được khi hạng mục WBS của nó đã bị gỡ khỏi tiến độ tổng thể đang công bố, vì công việc đã hủy chạy lại được mà không kiểm lại WBS; bản ghi vẫn xem được trong kho lưu trữ, cần làm tiếp thì tạo công việc mới (chốt 28/12/2026 theo ủy quyền).
- **FR-079** (Implemented, issue #739): Danh sách, số đếm, tiến độ, hàng chờ duyệt, điều kiện bàn giao, khối lượng BOQ, giá trị QS và KPI MUST bỏ qua hồ sơ đã lưu trữ, trừ ba trường hợp. Một, KPI an toàn vẫn tính vi phạm HSE đã xác nhận và không hủy dù đã lưu trữ, để lưu trữ không che được vi phạm (PRD v2, bảng KPI, Chỉ huy trưởng: tránh khuyến khích giấu lỗi). Hai, đợt QS với CĐT đã lưu trữ vẫn tính khi xác định mốc khóa BOQ hợp đồng. Ba, KPI số ngày đóng lỗi Punch và KPI lỗi do thiết kế vẫn tính lỗi Đã xác nhận dù đã lưu trữ, để lưu trữ không làm đẹp điểm. Sáu loại này không phải dấu vết thi công để xét cổng 6. Trước khi khôi phục yêu cầu nguồn lực hoặc đợt QS đang chờ hay đã duyệt, máy chủ MUST kiểm lại khối lượng BOQ còn lại trong cùng giao dịch và từ chối nếu vượt. Công việc chỉ khôi phục được sau khi mọi việc trước của nó đã khôi phục; việc trước đã hết hạn khôi phục thì ADMIN xóa vĩnh viễn để gỡ liên kết. Hộp thoại lưu trữ công việc MUST nhắc: công việc nằm trong baseline đã công bố thì phải công bố phiên bản mới mới chốt tiếp được tiến độ, giống khi hủy công việc.
- **FR-080** (Implemented, issue #739): Xóa vĩnh viễn chỉ áp dụng cho bản đã lưu trữ, theo xem ảnh hưởng, mã xác nhận và token kế hoạch. Hệ thống xóa lịch sử riêng của bản ghi (lịch sử ưu tiên công việc, sự kiện HSE, lịch sử duyệt QA/QC, sự kiện chuyển giao nguồn lực, dòng khối lượng QS) và bản dịch; gỡ liên kết nghiệm thu, bản vẽ, công việc trước và sau, bằng chứng. Tài liệu dự án gắn với bản ghi được giữ, chỉ gỡ liên kết; riêng bản PDF của hồ sơ đã khóa bị xóa cùng hồ sơ (008-documents-drive FR-021), và bản PDF đang đồng bộ hoặc đang là bằng chứng thì chặn việc xóa. Nhật ký hệ thống được giữ. Máy chủ MUST từ chối khi: còn lý do chặn ở FR-078 của công việc hoặc yêu cầu nguồn lực; lỗi Punch có ảnh, video hoặc ghim; đợt QS có đề nghị thanh toán ở bất kỳ trạng thái nào, kể cả chỉ còn trong revision cũ, thuộc cặp điều chỉnh, đảo, hoặc là đợt với CĐT đã từng gửi Phòng CM (mốc khóa BOQ). FR-076 đến FR-080 là quyết định được ủy quyền ngày 26/12/2026 trên nền issue #615 N1, N2 (lưu trữ thay xóa, ba quyền, 30 ngày); NICON chưa nêu quy tắc theo từng loại.

- **FR-081** (Implemented, #950): Phân hệ Tiến độ của Phòng CM MUST tách hai tab. "Kế hoạch tiến độ" là nơi duy nhất ở Phòng CM tạo, sửa, lưu trữ công việc thi công, đặt công việc trước, lập và gửi baseline. "Kiểm soát tiến độ" (tên cũ "Tiến độ Gantt") chỉ theo dõi: danh sách và Gantt chỉ xem, đường S, % kế hoạch và thực tế, độ chậm. Tab này MUST NOT có thao tác đổi công việc, ngày, tỷ trọng hay baseline; người có quyền sửa thấy liên kết mở công việc ở Kế hoạch tiến độ. Báo cáo % của Chỉ huy trưởng, giải trình chậm và việc Phòng CM xem xét giải trình vẫn làm ở đây theo FR-005. Riêng người phụ trách vẫn đổi được mức ưu tiên việc của mình ở tab này như trước (`001-projects` FR-051). Liên kết mở Kế hoạch tiến độ MUST giữ đúng Dự án và công việc. Thay đổi công việc và báo cáo tiến độ MUST hiện ngay ở phần còn lại của cùng tab, không cần tải lại. Thông báo chậm tiến độ MUST mở tab Kiểm soát tiến độ. Tab Nhật ký công trường được giữ để xác nhận nhật ký.
  - Góp ý: phản hồi NICON 30/12/2026 dòng 80. Căn cứ: FR-005 (% thực tế lấy từ báo cáo BCH). Đối chiếu: [Procore, Scheduling permissions](https://v2.support.procore.com/product-manuals/scheduling-project/permissions) liệt kê quản lý công việc và cập nhật tiến độ là hai thao tác, nhưng cấp cả hai cho cùng mức Standard và Admin, nên không phải căn cứ để tách quyền. Người duyệt baseline vẫn là PM theo FR-004.
  - Góp ý: phản hồi NICON 30/12/2026 dòng 80 (bỏ tab Nhật ký công trường ở Tiến độ của Phòng CM). Tham chiếu: [Procore, Approve or Reject Daily Log Entries](https://v2.support.procore.com/product-manuals/daily-log-project/tutorials/approve-or-reject-daily-log-entries) (mục nhật ký do cộng tác viên gửi phải được người có quyền Admin của công cụ Daily Log duyệt hoặc từ chối kèm lý do, ngay trong công cụ đó); [Procore, Mark a Daily Log as Complete](https://v2.support.procore.com/product-manuals/daily-log-project/tutorials/mark-a-daily-log-as-complete) (chỉ Admin chốt ngày sau khi đã duyệt hết mục đang chờ). Kết luận: không theo góp ý, giữ tab. Đây là nơi duy nhất trên giao diện để PM hoặc Phòng CM xác nhận nhật ký Đã gửi; bỏ tab thì nhật ký dừng ở Đã gửi. Người lập và người gửi vẫn không tự xác nhận (User Story 3). Chỉ bỏ tab khi thao tác xác nhận đã có ở màn hình khác.
- **FR-082** (Implemented, #950): Trưởng bộ phận Thi công MUST được cấp mặc định `construction.tasks.manage`, `archive` và `restore` một lần; ADMIN thu hồi thì khởi động lại không cấp lại. Khi đã có baseline công bố, chỉ Chỉ huy trưởng được phân công mới đổi được % thực tế, ngày thực tế, hoặc đưa công việc vào hay ra khỏi trạng thái Hoàn thành; quyền quản lý công việc không thay được. Công việc mới luôn ở trạng thái Đã lên kế hoạch, 0%. Chỉ huy trưởng nhập ngày bắt đầu và ngày hoàn thành thực tế cùng báo cáo %: bỏ trống ngày bắt đầu thì giữ ngày đã ghi hoặc lấy hôm nay, bỏ trống ngày hoàn thành ở 100% thì lấy hôm nay, ngày không được ở tương lai hoặc kết thúc trước bắt đầu. Công việc chuyển sang Hoàn thành MUST tính 100%. Lưu một công việc đã đổi sau khi mở form MUST bị từ chối, và công việc trước MUST được lưu cùng giao dịch với công việc.
  - Góp ý: phản hồi NICON 30/12/2026 dòng 80. Lý do: baseline cần công việc thi công, nên người lập kế hoạch phải tạo, sửa và lưu trữ được công việc. Việc chỉ Chỉ huy trưởng được phân công đổi % thực tế dựa trên FR-005 và chặt hơn Procore: [Procore, Scheduling permissions](https://v2.support.procore.com/product-manuals/scheduling-project/permissions) cho mức Standard và Admin làm cả hai việc. Trạng thái Hoàn thành cũng tính 100% ở tiến độ tổng (`001-projects` FR-065), nên phải theo cùng người báo %.
- **FR-010** (Partial): QA/QC MUST ghi bằng chứng bằng mã tài liệu dự án đang hoạt động, phân loại: biên bản nghiệm thu, mẫu, kết quả thí nghiệm, chứng chỉ vật liệu, nhật ký công trường, khác. Người lưu hồ sơ QA/QC hoặc đợt QS, kể cả người ghi bản scan biên bản chủ đầu tư đã ký, MUST chỉ đính thêm được tài liệu mình được quyền xem (008-documents-drive FR-010, [#947](https://github.com/daonguyen1610/Nihome31042025/issues/947)); tài liệu đã đính được giữ khi lưu lại, kể cả khi người lưu không còn xem được. Checklist bắt buộc theo loại dự án chưa có; mỗi dự án tự chọn mẫu bắt buộc theo FR-024. Hệ thống nạp sẵn 19 mẫu nghiệm thu nội bộ BB-07 (mã `BB07-I010-01` đến `19`, từ biểu mẫu TC-M28 `I010-01` đến `I010-19`) đã phát hành ở mọi môi trường, chọn tự do; Phòng CM sửa bằng phiên bản mới, khởi động lại không ghi đè hay nhân đôi (issue #520). Mẫu lấy từ biểu mẫu TC-M28, mỗi file Excel một mẫu theo loại công việc; nội dung chép đúng biểu mẫu, không tự thêm hạng mục hay tiêu chí đạt. Tên mẫu có đủ tiếng Việt, Anh, Trung, Nhật. Việc nạp chỉ thêm mẫu còn thiếu theo mã. Hồ sơ QA/QC giữ ảnh chụp mẫu (`TemplateSnapshotJson`) nên không đổi khi mẫu đổi.
- **FR-011** (Implemented): QA/QC, HSE, Punchlist, nhật ký, QS Upstream và QS Downstream MUST là các bản ghi riêng, mỗi bản ghi có liên kết dự án và WBS, vòng đời, người chịu trách nhiệm, bằng chứng, thời điểm và kiểm soát đồng thời.
- **FR-012** (Implemented): Đề xuất nguồn lực MUST có loại vật tư, máy, nhân công. Phiếu đã gửi theo luồng cũ MUST qua Phòng CM duyệt (quyền `construction.resource-request.cm-review`), người lập không tự duyệt. Đề xuất vật tư vượt khối lượng BOQ còn lại được tách khi gửi: phần trong BOQ đi tiếp, phần vượt chờ VO được duyệt (#740, `006-procurement-boq` FR-019). Phiếu đã gửi theo luồng cũ không tách. Máy và nhân công vượt hạn mức MUST bị chặn cả phiếu. Phòng CM duyệt đề xuất vật tư thì hệ thống tạo và gửi MR; MR đi luồng PM hoặc Ban giám đốc theo hạn mức A (`006-procurement-boq`). Máy và nhân công sau Phòng CM chuyển thẳng Cung ứng.
- **FR-013** (Implemented): Xác nhận cung ứng máy hoặc nhân công MUST yêu cầu hợp đồng đầu vào đã ký hoặc đang thực hiện và một tài liệu bằng chứng, không tạo duyệt QS hay thanh toán.
- **FR-014** (Implemented): Mọi lần chuyển trạng thái MUST ghi người, thời điểm, ý kiến và phiên bản được xem. Dự án, khu vực và tab MUST giữ trên URL.
- **FR-015** (Implemented): Hồ sơ bàn giao MUST có Bản nháp, Sẵn sàng bàn giao, Đã bàn giao, Mở lại, Đã huỷ, Chủ đầu tư trả lại (issue #742, quyết định ủy quyền 22/12/2026), và điều kiện sẵn sàng như User Story 5. Chạy thử liên động có tải ghi bằng ô đánh dấu cùng ghi chú ít nhất 3 ký tự (hoặc lý do không áp dụng). Nhóm hồ sơ hoàn công bắt buộc mặc định gồm cả tài liệu vận hành bảo trì và hồ sơ pháp lý hoàn công; ADMIN tắt được. Quyền bàn giao MUST tách thành mở màn hình, xem và xuất mọi dự án, tạo sửa trong phạm vi, sửa mọi dự án, hoàn tất, lưu trữ, khôi phục, xóa vĩnh viễn (FR-073).
- **FR-016** (Implemented): Hồ sơ hoàn công MUST có Bản nháp, Chờ duyệt, Đã duyệt, Đã khóa, Đã huỷ. Tên tài liệu MUST NOT trùng giữa các tài liệu đang dùng của một dự án (FR-075).
- **FR-017** (Implemented): RFI MUST đánh số RFI-01 theo dự án, theo TC-M16, có hàng chờ phân người cho người giữ quyền `construction.rfis.assign` (phải đúng một người), và lưu bản xuất sổ vào tài liệu dự án.
- **FR-061** (Implemented): Hỏi lại và đóng RFI MUST theo quyền `construction.rfis.create` (cùng quyền truy cập dự án), không chỉ người lập. Trả lời RFI MUST dành cho người thực hiện hoặc người giữ quyền `construction.rfis.assign`. Người được phân là người giữ quyền `construction.rfis.answer`, không phân biệt phòng. Cập nhật 12/12/2026.
- **FR-018** (Implemented): Bản vẽ thi công MUST chỉ chọn từ bản vẽ thuộc phiếu IFC đã phát hành của cùng dự án, tối đa 200 bản vẽ mỗi công việc.
- **FR-019** (Implemented): Hồ sơ chất lượng MUST đồng bộ vào thư mục Drive `05_ThiCong/03_ChatLuong_NghiemThu` (tên theo cấu hình mặc định ở `008-documents-drive`) qua luồng tài liệu bền vững. Hệ thống là nơi quyết định trạng thái, quyền, lịch sử. Lỗi Drive MUST hiển thị và thử lại được.
- **FR-020** (Implemented): Yêu cầu nguồn lực vật tư của BCH MUST hiện mức dùng BOQ của dòng (Vàng, Cam, Đỏ) và MUST chỉ trình phần trong hạn mức còn lại; phần vượt thành đề xuất Nháp chờ VO. Quy tắc ngưỡng, cách tính, phần đã giao và khoảng trống ghi ở `006-procurement-boq` FR-019.
- **FR-021** (Partial): Điều kiện thanh toán đầu vào (hợp đồng đầu vào đã ký, phiếu nhập kho hợp lệ khi có vật tư, QS đầu vào đã duyệt) SHOULD chuyển hồ sơ cho Kế toán xem xét, không tự thanh toán. Đã giao: đề nghị thanh toán chỉ gắn QS đầu vào đã được Phòng CM duyệt và còn hiệu lực; QS bị thay thế thì đề nghị phải tạo revision. Hợp đồng khác loại Cung cấp mà không gắn QS phải có lý do (`007-finance` FR-052). Khoảng trống: chưa bắt buộc phiếu nhập kho và hợp đồng đã ký (xem `007-finance` FR-012).
- **FR-022** (Target): Màn hình BCH SHOULD ưu tiên mobile cho mạng yếu, có thử lại an toàn và làm việc offline. Màn hình CM ưu tiên desktop.
- **FR-022a** (Implemented, #867, mục 9): BCH cài ứng dụng web, đăng nhập khi có mạng và chuẩn bị từng Dự án có quyền xem. Cần cả `construction.punch.view` và `construction.punch.manage`. Trên iPhone chỉ báo sẵn sàng khi mở từ màn hình chính. Mở lại khi mất mạng chỉ cho dùng phần ảnh Punch đã chuẩn bị.
  - Khi có mạng trở lại, giữ màn hình chụp đến khi người dùng lưu hoặc hủy. Khi bấm lưu, ứng dụng lưu JPG, PNG trên máy trước khi gửi. Nếu không lưu được, chỉ gửi trực tiếp khi có mạng và đã chọn lỗi. Chỉ tự gửi vào đúng Dự án, lỗi và lần mở lúc chụp. Video, ghim, thay đổi lỗi và các bước duyệt cần mạng.
  - Hiện “Chờ gửi” cho ảnh đã gắn lỗi và tuổi ảnh chờ lâu nhất theo phút, giờ hoặc ngày. Khi mất mạng hoặc hết hạn giữ lượt gửi, cho rút ảnh, lưu ra máy hoặc bỏ có xác nhận. Ảnh đã rút và ảnh chưa gắn chờ người chụp chọn lỗi. Nếu lỗi đã mở lại, người chụp phải xem lại trước khi gắn. Không tạo lại lỗi đã xóa.
  - Mất quyền thì dừng gửi và ẩn chi tiết Dự án, lỗi và tên tệp. Chủ ảnh vẫn có thể thử lại, lưu ra máy hoặc xác nhận bỏ ở đầu trang quản trị và trên trang từ chối truy cập, kể cả khi chưa chuẩn bị Dự án. Thử lại phải kiểm tra quyền và phạm vi Dự án.
  - Thử gửi trước khi đăng xuất. Nếu còn ảnh, cho gửi lại, ở lại hoặc đăng xuất và giữ ảnh. Không đặt hạn xóa. Khi đăng nhập, ứng dụng xóa danh sách Dự án mà các tài khoản khác đã chuẩn bị trên máy và giữ ảnh chưa gửi của họ. Người khác chỉ thấy thông báo chung. Sau khi đăng xuất, chủ ảnh phải đăng nhập lại khi có mạng.
  - Giờ máy chỉ để tham khảo. Máy chủ ghi thời điểm nhận, tính trễ và ghi nhật ký. Ảnh chờ chưa là bằng chứng. Gửi lại cùng ảnh trong cùng vòng chỉ ghi một lần (FR-072).
  - Chốt theo ủy quyền ngày 30/12/2026 từ góp ý lập trình v2 dòng 92 và PRD v2 dòng 168, 331. Theo [Procore](https://v2.support.procore.com/faq-can-i-use-procores-mobile-application-offline), chuẩn bị trước khi mất mạng. Giữ ảnh chưa gửi để tránh mất dữ liệu khi [đồng bộ lỗi](https://help.fieldwire.com/hc/en-us/articles/360000567483-How-to-troubleshoot-Sync-issues-on-an-Android-device). [WebKit](https://webkit.org/blog/14403/updates-to-storage-policy/) có thể thu hồi bộ nhớ. Góp ý v2 dòng 92 (Q-03) để ngỏ app cài đặt hay web dạng app: chọn web cài được lên màn hình chính, vì dùng chung một mã nguồn với bản web và [không cần kho ứng dụng](https://developer.mozilla.org/en-US/docs/Web/Progressive_web_apps/Guides/Making_PWAs_installable). Giới hạn là trình duyệt có thể thu hồi bộ nhớ, nên có nút lưu ra máy. Ảnh JPG được nén một lần trước khi lưu.
- **FR-023a** (Implemented, [issue #737](https://github.com/daonguyen1610/Nihome31042025/issues/737) và [issue #738](https://github.com/daonguyen1610/Nihome31042025/issues/738)): Hồ sơ nguồn lực gửi mới hoặc gửi lại MUST qua Chỉ huy trưởng trước bước duyệt theo hạn mức A. Phiếu đã gửi MUST hoàn tất theo luồng tại lúc gửi. Chỉ huy trưởng phải có quyền kiểm tra và còn trong đội dự án. Khi trả về, MUST có lý do, thời điểm và người kiểm tra. Người lập sửa và gửi lại. Người lập hoặc gửi không tự kiểm tra hay duyệt. Với máy và nhân công, tính khối lượng nhân đơn giá ngân sách từ dòng BOQ được duyệt, đúng dự án và đơn vị. Áp dụng ngoại lệ 006 FR-047 chỉ khi dòng được phép thiếu giá và có giới hạn khối lượng BOQ. Hồ sơ chưa có căn cứ tính thì vẫn lưu nháp. Chốt giá trị và hạn mức lúc gửi. PM duyệt trong hạn mức, BGĐ duyệt khi vượt A. Chỉ lần duyệt cuối chuyển cho Cung ứng.
- **FR-023b** (Implemented, [#867 mục 7](https://github.com/daonguyen1610/Nihome31042025/issues/867)). Khi trình mới hoặc trình lại đề xuất vật tư, máy hoặc nhân công, máy chủ MUST đọc A của ADMIN. Giá trị là khối lượng thực gửi nhân đơn giá BOQ trước VAT và làm tròn đến bốn số lẻ. Máy chủ lấy đơn giá BOQ đã lưu và so trực tiếp, không quy đổi tiền tệ trong `ResourceValuationAsync`. Phần vượt BOQ tách sang phiếu chờ VO theo FR-023a. Dòng được phép chưa có giá tính 0 theo `006-procurement-boq` FR-047. Khi có A và giá trị bằng hoặc dưới A, chọn luồng PM của dự án. Khi A trống hoặc giá trị vượt A, chọn luồng Ban giám đốc. Người lập chọn Chỉ huy trưởng và người duyệt chi theo điều kiện ở `006-procurement-boq` FR-010a. Với đề xuất vật tư, bước duyệt chi cần quyền của MR. Máy chủ lưu giá trị, hạn mức, nhánh và hai người lúc gửi. Khi Chỉ huy trưởng xác nhận, MR nhận nhánh và người duyệt đã lưu trên đề xuất.

  Phiếu cũ đang chờ Phòng CM giữ bước CM. Khi CM duyệt đề xuất vật tư và hệ thống trình MR mới, máy chủ đọc A tại lúc trình MR rồi áp dụng FR-010a. Máy và nhân công theo luồng CM cũ tiếp tục chuyển Cung ứng khi CM duyệt. Các đề xuất đã lưu người duyệt chi và MR đã trình giữ nhánh và người đã lưu của lần trình đó. Lần trình lại sau khi trả phiếu đọc A và chọn lại người theo quy tắc mới.

  Quyết định ủy quyền ngày 28/12/2026 giữ bước CM của phiếu cũ và áp dụng A ở lần trình MR mới. Đã loại phương án chuyển các phiếu đang chờ CM sang Chỉ huy trưởng hoặc phân nhánh lại phiếu đã lưu người duyệt. Nguồn gồm Góp ý v2 dòng 273, PRD v2 dòng 103, `ConstructionOperationsService.cs:674,955–975` và `ProcurementService.cs:802–805`. [Procore, chỉnh mẫu luồng duyệt](https://v2.support.procore.com/product-manuals/workflows-company/tutorials/edit-a-workflow-template)

  Đối chiếu nguồn ngoài ngày 28/12/2026 giữ quy tắc A trống đi nhánh Ban giám đốc. Góp ý v2 dòng 273 xếp vật tư, thiết bị và nhân công chung một hạn mức A, dòng 280 ghi A chưa chốt và không nêu cách xử lý khi trống. Procore áp dụng mẫu luồng mới cho luồng bắt đầu sau lúc sửa, nên phiếu đã trình giữ nhánh cũ. [Business Central, đặt hạn mức duyệt](https://learn.microsoft.com/en-us/dynamics365/business-central/expense-management/expense-management-users-teams#set-approval-limits) chuyển khoản vượt thẩm quyền lên người có đủ hạn mức và chặn gửi khi thiếu người đó. Tình huống, các nguồn khác và lý do nằm ở `006-procurement-boq` FR-010a.
- **FR-023** (Partial): Ma trận duyệt câu 12 (Góp ý lập trình v2 (19/11/2026)), tối đa 3 bước: MR do KS hiện trường lập, CHT kiểm tra, PM duyệt nếu không quá hạn mức A, Ban giám đốc nếu quá A; QA/QC do KS QA/QC lập, CHT kiểm tra, Phòng CM duyệt; HSE do CHT hoặc KS hiện trường lập, Phòng CM xác nhận và đóng; đợt QS với chủ đầu tư do QS lập, Phòng CM kiểm tra, PM duyệt rồi gửi chủ đầu tư; QS thầu phụ do QS lập, Phòng CM kiểm tra, PM duyệt; VO do CHT hoặc QS lập, Phòng CM kiểm tra, PM nếu không quá B, Ban giám đốc nếu quá B.
  - Đã giao: VO đúng ba bước (`VariationOrderService`). MR: BCH lập đề xuất, Phòng CM duyệt, rồi PM hoặc Ban giám đốc theo hạn mức A. QA/QC: KS QA/QC lập, CHT kiểm tra, Phòng CM duyệt, rồi mời chủ đầu tư (`QaQcAcceptanceService`, `FR-044` đến `FR-050`).
  - HSE đã giao theo FR-024a – HSE (#883).
  - Khoảng trống: MR chưa có bước CHT kiểm tra.
- ADMIN nhập hạn mức A và B trong Cài đặt. Khi để trống, dùng FR-023b và `007-finance` FR-017.
- **FR-024** (Implemented, [issue #881](https://github.com/daonguyen1610/Nihome31042025/issues/881); Quyết định ủy quyền 28/12/2026 và 29/12/2026): Giá trị hạn mức A và B theo mục 7 của [issue #867](https://github.com/daonguyen1610/Nihome31042025/issues/867). Danh mục QA/QC bắt buộc không cố định theo loại dự án: PM hoặc Chỉ huy trưởng chọn các mẫu bắt buộc khi lập kế hoạch chất lượng BB-03, duyệt cùng bản chuẩn bị thi công. Thiếu hồ sơ đã duyệt của một mẫu bắt buộc thì cảnh báo trong lúc thi công và MUST chặn chuyển biên bản bàn giao sang Sẵn sàng bàn giao. Mẫu không áp dụng MUST có lý do và PM duyệt. Lưu phiên bản mẫu, người chọn, người duyệt và lý do. Dự án cũ chưa có danh sách chỉ cảnh báo.
  - **Danh sách:** thuộc Dự án, không thuộc từng phiên bản chuẩn bị, nên bản chuẩn bị mới không chép lại. Chỉ chọn phiên bản đã phát hành mới nhất của một mã; mỗi mã một dòng. Chọn ở tab QA/QC, khung **Mẫu nghiệm thu bắt buộc**.
  - **Duyệt:** khởi công duyệt mọi dòng đang chờ, người khởi công là người duyệt, và kết quả điều kiện khởi công lưu danh sách. Dòng thêm sau khởi công chờ người có `construction.qa-qc.plan-approve` duyệt. Người đó cũng duyệt trước khởi công được. Dòng chưa duyệt bỏ khỏi danh sách được; dòng đã duyệt chỉ ghi không áp dụng.
  - **Hồ sơ đạt:** một hồ sơ QA/QC chưa lưu trữ, cùng mã mẫu (mọi phiên bản), từ Đạt nội bộ trở lên. Chỉ dòng đã duyệt và chưa được duyệt không áp dụng mới chặn. Máy chủ kiểm khi chuyển sang Sẵn sàng bàn giao và kiểm lại khi hoàn tất.
  - **Không có danh sách đã duyệt:** chỉ cảnh báo, kể cả dự án mới. Hệ thống không thêm điều kiện khởi công cho danh sách này.
  - **Không áp dụng:** người có `construction.qa-qc.plan` ghi lý do 3 đến 2,000 ký tự; dòng vẫn chặn cho tới khi người có `construction.qa-qc.plan-approve` duyệt. PM giữ cả hai quyền thì tự ghi và duyệt được, vì quyết định thuộc PM. Người duyệt từ chối hoặc thu hồi bằng **Yêu cầu lại**; lý do cũ còn trong nhật ký hệ thống.
  - **Quyền:** `construction.qa-qc.plan` mặc định cho PM và Chỉ huy trưởng; `construction.qa-qc.plan-approve` cho PM. Cấp một lần khi quyền xuất hiện, ADMIN thu hồi thì không cấp lại. Người dùng cần thêm quyền xem QA/QC và quyền vào dự án.
  - **Khóa danh sách:** khi Dự án đã có biên bản Đã bàn giao, hoặc cổng 6 hay 7 đang chờ hay đã duyệt, máy chủ MUST từ chối thêm, duyệt, ghi không áp dụng và yêu cầu lại, như FR-078.
  - **Khi khởi công:** mục chuẩn bị liệt kê các mẫu chờ duyệt mà khởi công sẽ duyệt.
  - **Chưa làm:** thông báo cho PM khi có mẫu chờ duyệt.
  - Nguồn NICON: Bộ quy trình dòng 210 và 386, Góp ý v2 dòng 109 (góp ý). Tham khảo: [Procore, mẫu kiểm tra theo dự án](https://support.procore.com/products/online/user-guide/project-level/inspections/tutorials/add-company-level-inspection-templates-to-your-project) (mẫu chọn theo từng dự án). Chưa đọc trang Procore nào nói về duyệt mẫu không áp dụng. [Nghị định 207/2026/NĐ-CP](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/6/207-ndcp.signed.pdf) (hiệu lực 01/07/2026) Điều 22 và Điều 24 khoản 1 điểm b, áp dụng cho quản lý chất lượng công trình xây dựng tại Việt Nam.
- **FR-024a – đợt QS** (Implemented, #882): QS công trường lập đợt rồi chọn người kiểm tra của Phòng CM và PM của dự án; quản trị viên chọn vai trò cho hai bước trong Luồng duyệt. Người lập, người kiểm tra và người duyệt là ba người khác nhau, kể cả khi duyệt thay. Mỗi bước lưu người, thời điểm và ghi chú. Phòng CM hoặc PM trả lại kèm lý do để QS sửa và gửi lại. PM chưa duyệt thì MUST chặn ghi nhận gửi đợt đầu ra cho chủ đầu tư và chặn dùng đợt đầu vào làm căn cứ thanh toán thầu phụ. Đợt đã duyệt theo luồng cũ vẫn dùng được nếu còn hiệu lực và giữ nguyên lịch sử. Đợt đang chờ Phòng CM theo luồng cũ phải chọn lại người kiểm tra và PM rồi gửi lại. Nguồn: `docs/Nicon/MoMs/2026-11-19/Gop_y_lap_trinh_v2_NICON_Management_System.md` dòng 276-277 (QS công trường lập, Phòng CM kiểm, PM duyệt). Người ghi nhận gửi chủ đầu tư và cách xử lý đợt cũ do Opus 5.6 quyết định theo ủy quyền ngày 28/12/2026; chữ ký của chủ đầu tư chưa tự mở mốc thu.
  - Mỗi lần gửi giữ người đã chọn cho đến khi gửi lại hoặc bị rút (#894). Người được chọn phải còn quyền xem dự án. Người nhận ủy quyền chỉ mở được đợt đang chờ họ duyệt thay. Lịch sử ủy quyền cũng theo phạm vi này. PM đã chọn không được kiểm tra thay Phòng CM.
- **FR-024a – đợt QS: rút, nhận lại, khóa lưu trữ** (Implemented, [#894](https://github.com/daonguyen1610/Nihome31042025/issues/894); Quyết định ủy quyền 28/12/2026):
  - **Rút đợt đang chờ:** người lập có `construction.qs.view` và quyền vào dự án rút được đợt đang chờ Phòng CM hoặc chờ PM. Đợt chờ theo luồng cũ chưa chọn người thì không rút: người lập sửa rồi gửi lại. Người có `construction.qs.view`, `construction.qs.manage` và quyền vào dự án cũng rút được, khi một người đã chọn mà chưa quyết định không còn xử lý được, kể cả PM chưa đến lượt. Cả hai phải nêu lý do 1 đến 2,000 ký tự. Đợt về Nháp, giữ lịch sử, xóa hai người đã chọn và kết quả kiểm; gửi lại thì chọn người mới và kiểm lại BOQ. Như đợt bị trả, đợt đã rút nhả khối lượng đang giữ, còn BOQ đã khóa từ lần gửi đầu vẫn khóa. Rút không cho sửa số liệu thay người lập.
  - **Không còn xử lý được:** xét chính người đã chọn: tài khoản ngừng hoạt động, mất `construction.qs.view` hoặc quyền của bước (`construction.qs.cm-review` cho Phòng CM, `construction.qs.approve` cho PM), không còn thuộc vai trò của bước trong Luồng duyệt, mất quyền vào dự án, hoặc (bước cuối) không còn là PM của dự án. Nghỉ phép hay chậm xử lý không tính, vì đã có duyệt thay. Máy chủ MUST từ chối quyết định của người không còn xử lý được, ở cả hai bước, và không xếp đợt đó vào việc chờ của họ.
  - **Nhận lại đợt:** khi người lập ngừng hoạt động, mất `construction.qs.view` hoặc `construction.qs.create`, hoặc mất quyền vào dự án, người khác có `construction.qs.view`, `construction.qs.create` và quyền vào dự án nhận lại đợt Nháp, bị trả, hoặc đợt chờ theo luồng cũ phải chọn lại người, kèm lý do 1 đến 2,000 ký tự. PM của dự án không nhận được, vì khi đó không còn ai duyệt bước cuối. Đợt thuộc người mới, kể cả chỉ số QS, dù người cũ có lại quyền. Mọi người từng là người lập, và người sửa cuối, không được kiểm tra hay duyệt đợt đó, kể cả khi duyệt thay.
  - **Thông báo:** rút đợt báo người ở bước đang chờ, người đã kiểm nếu có, và người lập khi người khác rút. Nhận lại báo người lập cũ. Không gửi cho chính người thao tác, người ngừng hoạt động, đã mất `construction.qs.view` hoặc mất quyền vào dự án. Thông báo có mã đợt, người thao tác và lý do.
  - **Đợt đã ghi nhận gửi chủ đầu tư:** không lưu trữ được, và vẫn không xóa vĩnh viễn được. Muốn sửa thì lập đợt điều chỉnh hoặc đợt đảo.
  - **Quyền mới:** `construction.qs.manage`, mặc định cấp cho Trưởng phòng CM, PM và quản trị hệ thống. Hệ thống đang chạy được cấp một lần khi quyền xuất hiện; ADMIN thu hồi thì không cấp lại.
  - **Thao tác đồng thời:** rút và nhận lại kiểm trạng thái, người và phiên bản trong cùng giao dịch, thao tác đến sau nhận lỗi xung đột. Lưu trữ áp quy tắc lên trạng thái hiện tại của đợt.
  - Góp ý NICON: `Gop_y_lap_trinh_v2` dòng 276-277 (ai lập, kiểm, duyệt); không nói về rút, nhận lại hay lưu trữ.
  - Nguồn: Procore, [chạy lại luồng duyệt](https://support.procore.com/products/online/user-guide/company-level/workflows/tutorials/restart-a-workflow-on-a-project) (cần quyền quản lý luồng riêng), [gán lại người xử lý](https://support.procore.com/products/online/user-guide/company-level/workflows/tutorials/workflow-assignments-troubleshooting-guide) (người bị khóa, mất quyền công cụ hoặc đổi quyền là không hợp lệ), [xóa hóa đơn chủ đầu tư](https://v2.support.procore.com/product-manuals/prime-contracts-project/tutorials/delete-owner-invoices) (đã duyệt thì không xóa); [Primavera Unifier, gán lại việc](https://docs.oracle.com/cd/F37129_01/English/unifier_general/10292895.htm). Không trang nào nêu đúng nguyên văn các điểm trên.
  - Quyết định (Opus 5.6, chủ sở hữu ủy quyền): dùng quyền mới thay vì `cm-review` hay `approve`, để ADMIN giao việc gỡ đợt kẹt tách khỏi việc kiểm và duyệt. Người giữ quyền này chỉ rút được khi có người đã chọn không còn xử lý được. Không chọn: thay người ngay trên đợt đang chờ (người lập không còn chọn người, trái nguyên tắc người trình chọn người duyệt). Rủi ro: đợt đã kiểm phải kiểm lại sau khi rút. Đợt đã rút lưu trữ được như đợt bị trả. Chặn lưu trữ từ lúc ghi nhận gửi là mở rộng của NICON so với Procore.
- **FR-024a – HSE** (Implemented, [#883](https://github.com/daonguyen1610/Nihome31042025/issues/883); Quyết định ủy quyền 28/12/2026): Vi phạm an toàn. Sự cố nằm ở mục "Sự cố nghiêm trọng" bên dưới.
  - Trạng thái và thao tác (quyền `construction.hse.*`):

    | Từ | Thao tác | Quyền | Đến | Bắt buộc |
    |---|---|---|---|---|
    | Nháp | Gửi | `manage` | Đã báo cáo | |
    | Đã báo cáo | Xác nhận | `confirm` | Đã xác nhận | |
    | Đã báo cáo | Từ chối | `confirm` | Bị từ chối (kết thúc) | lý do |
    | Đã xác nhận | Ghi đã khắc phục | `manage` | Đã khắc phục | người khắc phục, ghi chú |
    | Đã xác nhận | Hủy | `confirm` | Đã hủy (kết thúc) | lý do |
    | Đã khắc phục | Khắc phục chưa đạt | `confirm` | Đã xác nhận | lý do |
    | Đã khắc phục | Đóng | `close` | Đã đóng | tệp hoặc lý do |

  1. Người có `construction.hse.manage` MUST lập và gửi được vi phạm. Mặc định: Chỉ huy trưởng, kỹ sư hiện trường (`SITE_QAQC`), PM, Trưởng bộ phận Thi công. Quyền `construction.hse.confirm` chuyển từ PM sang Trưởng bộ phận Thi công (Phòng CM), kèm lưu trữ và khôi phục; `construction.hse.close` cũng thuộc vai trò này. PM không còn xác nhận, từ chối, hủy, đính chính, đóng, hay lưu trữ vi phạm đã gửi. Khi nâng cấp, quyền mặc định cũ của PM bị gỡ một lần, hồ sơ đang chờ chuyển cho người giữ quyền mới. ADMIN đổi được trong ma trận vai trò và thay đổi đó được giữ.
  2. Máy chủ MUST chặn người lập và người gửi xác nhận, từ chối hoặc đóng hồ sơ. Người khắc phục và người ghi "đã khắc phục" ở lần gần nhất MUST NOT đóng, kể cả khi hồ sơ được đính chính đổi người. Người đã xác nhận được đóng. Quy tắc áp cho cả ADMIN và người được ủy quyền; khi không còn ai đủ điều kiện, ADMIN cấp quyền cho người khác.
  3. "Khắc phục chưa đạt" MUST đưa hồ sơ về "Đã xác nhận", giữ người và thời điểm xác nhận ban đầu, xóa ghi chú khắc phục hiện tại (lịch sử vẫn giữ), giữ hạn khắc phục và báo người khắc phục.
  4. Người có `construction.hse.manage` MUST tải được ảnh vi phạm khi hồ sơ là Nháp và tệp chứng minh sau khắc phục khi hồ sơ là Đã xác nhận. Đóng hồ sơ cần người khắc phục, ghi chú và ít nhất một tệp chứng minh của lần khắc phục hiện tại; không có tệp thì người đóng nhập lý do 3 đến 500 ký tự. Tệp của lần trước còn xem được nhưng không tính. Tệp không xóa riêng được. Gửi vi phạm không có ảnh chỉ cảnh báo. Quá hạn khắc phục chỉ hiện nhãn cảnh báo trên danh sách và hồ sơ khi hồ sơ là Đã xác nhận. Tệp là ảnh JPG, PNG hoặc video MP4, MOV, tối đa 100 MB, đúng chữ ký tệp; gửi lại cùng tệp trong một lần khắc phục không tạo thêm. Vi phạm đã có tệp chỉ lưu trữ được, không xóa vĩnh viễn riêng (xóa cả dự án thì xóa theo).
  5. Lập, mỗi lần chuyển trạng thái và mỗi lần đính chính MUST lưu người, thời điểm, trạng thái trước và sau, lý do; lịch sử chỉ thêm. Sửa bản nháp không thêm dòng lịch sử; tệp tự lưu người tải và thời điểm.
  6. Sửa trực tiếp chỉ khi Nháp. Người có `construction.hse.confirm` được đính chính hồ sơ Đã xác nhận, Đã khắc phục hoặc Đã đóng, lý do 3 đến 2000 ký tự, trạng thái giữ nguyên.
  7. Người khắc phục MUST là PM hoặc thành viên đang tham gia dự án. Lý do "Khắc phục chưa đạt" từ 3 đến 2000 ký tự; lý do từ chối và hủy không được để trống. Gửi thông báo lỗi không làm mất bước đã lưu.
  - NICON nêu (góp ý): Góp ý v2 dòng 275, Bộ quy trình dòng 218 và 387. Khác góp ý: thêm "Khắc phục chưa đạt"; đóng không có tệp cần lý do (quyết định ủy quyền).
  - Nguồn đã đọc: Procore [tạo Observation](https://support.procore.com/products/online/user-guide/project-level/observations/tutorials/create-an-observation) (người ở công trường lập; có trạng thái chưa đạt) và [đóng Observation](https://support.procore.com/products/online/user-guide/project-level/observations/tutorials/close-an-observation). Đã cân nhắc giữ PM xác nhận (không chọn vì cần Phòng CM kiểm độc lập) và bắt người đóng khác người xác nhận (không chọn, Procore không yêu cầu). Giới hạn: mặc định chỉ một vai trò xác nhận và đóng.
- **FR-024a – Sự cố nghiêm trọng** (Implemented, [#896](https://github.com/daonguyen1610/Nihome31042025/issues/896); Quyết định ủy quyền 28/12/2026):
  1. Hồ sơ HSE có loại "Vi phạm" hoặc "Sự cố". Sự cố là nghiêm trọng khi chọn ít nhất một mục: có người chết; có người bị thương nặng (Nghị định 39/2016/NĐ-CP Điều 9 khoản 2); sự cố máy, thiết bị thi công; sự cố công trình; cháy, nổ. Mức `Critical` không tự biến hồ sơ thành sự cố nghiêm trọng.
  2. Sự cố nghiêm trọng được lưu và gửi trong một thao tác, không dừng ở Nháp. Chỉ bắt buộc thời điểm, vị trí, loại sự cố, mô tả ngắn và người chịu trách nhiệm tại công trường do người lập chọn; hệ thống không tự chọn người (quyết định ngày 13/12/2026 cho toàn hệ thống). Bỏ trống mức độ thì ghi `Critical`.
  3. Ngay khi lưu, hệ thống gửi thông báo trong ứng dụng và email tới PM, Chỉ huy trưởng của dự án (người được giao trong tiến độ CM đã công bố) và người có quyền "Nhận cảnh báo sự cố nghiêm trọng" được xem dự án (mặc định Ban giám đốc, Trưởng bộ phận Thi công; ADMIN giữ mọi quyền nên cũng nhận). Cảnh báo dùng ngôn ngữ người nhận chọn trong ứng dụng, mặc định là tiếng Việt khi chưa lưu lựa chọn. Gửi lỗi không chặn lưu. Hồ sơ hiện kết quả lần gửi gần nhất và tính cả người chưa nhận email khi mẫu chỉ gửi trong ứng dụng. Nút "Gửi lại cảnh báo" gửi lại cho mọi người nhận. Không có người nhận thì báo để ADMIN cấp quyền. Đính chính thêm loại sự cố mới thì gửi cảnh báo lại. Thông báo không chứa mô tả, tên nạn nhân hay thông tin y tế.
  4. Màn hình nêu rõ thông báo nội bộ không thay khai báo theo pháp luật và hiện việc phải làm: có người chết hoặc từ 2 người bị thương nặng thì người sử dụng lao động khai báo ngay (Luật 84/2015/QH13 Điều 34 khoản 1 điểm b); sự cố máy khác thì chủ đầu tư hoặc nhà thầu thi công báo ngay cơ quan chuyên môn về xây dựng (Nghị định 207/2026/NĐ-CP Điều 50 khoản 1); sự cố công trình thì báo ngay chủ đầu tư để báo UBND cấp xã, và có báo cáo văn bản tới UBND cấp tỉnh trong 24 giờ (Nghị định 207/2026/NĐ-CP Điều 45). Tên cơ quan nhận và căn cứ là nội dung ADMIN sửa được, vì nơi nhận khai báo tai nạn lao động đổi từ 01/03/2027 (Văn bản hợp nhất 204/VBHN-VPQH).
  5. Mỗi việc khai báo lưu bên khai báo, cơ quan nhận, thời điểm, người ghi và tệp (tệp không bắt buộc; nhận PDF, ảnh hoặc video). Chưa ghi thì cảnh báo. Ghi và tải tệp cần `construction.hse.manage`. Đóng sự cố nghiêm trọng bị chặn khi còn việc khai báo chưa ghi, trừ khi PM của dự án ghi lý do không thuộc diện khai báo. Chưa biết số người bị thương nặng thì việc khai báo của người sử dụng lao động vẫn được liệt kê. Đóng cũng cần nguyên nhân và biện pháp khắc phục. Thiếu ảnh hiện trường hoặc tệp chứng minh khắc phục thì người đóng nhập lý do từ 3 đến 500 ký tự. Video không thay được ảnh hiện trường. Thời điểm khai báo phải từ lúc xảy ra sự cố, kể cả sau khi đính chính. Hệ thống từ chối đính chính hồ sơ đã đóng nếu hồ sơ sau khi sửa không còn đủ điều kiện đóng.
  6. Hồ sơ có người chết hoặc người bị thương nặng chỉ đóng được khi đã có tệp biên bản điều tra tai nạn lao động, hoặc PM của dự án ghi lý do không thuộc diện (người bị nạn không phải người lao động, vụ việc điều tra theo pháp luật chuyên ngành, hoặc cơ quan điều tra thụ lý). Các loại sự cố khác không đòi biên bản.
     - Căn cứ: Luật 84/2015/QH13 Điều 35 khoản 1 và 2 (mọi tai nạn làm người lao động bị thương nặng hoặc chết đều phải được Đoàn điều tra điều tra: cấp cơ sở khi một người bị thương nặng, cấp tỉnh khi chết người hoặc từ hai người bị thương nặng), khoản 6 (thời hạn 7 đến 60 ngày) và khoản 8 (biên bản phải công bố). Văn bản đang hiệu lực đến 28/02/2027; bản sửa đổi theo Luật 57/2026/QH16 ([Văn bản hợp nhất 204](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/12/204-vbhn-vpqh.signed.pdf), Điều 35 khoản 1, 2, 4 và 7) từ 01/03/2027 vẫn giữ việc điều tra và công bố biên bản.
     - Procore [đóng Incident](https://support.procore.com/products/online/user-guide/project-level/incidents/tutorials/close-an-incident) coi Đã đóng là hết điều tra và không bắt buộc hồ sơ điều tra.
     - NICON nêu (góp ý): Góp ý v2 dòng 275 và Bộ quy trình dòng 218 nói về ghi nhận và xử lý sự cố; không nêu biên bản điều tra.
     - Quyết định: chỉnh cách của Procore, chặn đóng vì biên bản là bằng chứng pháp luật yêu cầu; có lối ghi lý do để không kẹt hồ sơ ngoài phạm vi Điều 35. Đã cân nhắc chỉ cảnh báo (không chọn, hồ sơ đóng rồi sẽ không ai bổ sung).
  7. Hồ sơ loại Sự cố không tính vào chỉ số KPI số vi phạm, để người báo sự cố không bị trừ điểm.
  - NICON nêu (góp ý): Góp ý v2 dòng 275, Bộ quy trình dòng 218, PRD v2 dòng 106. Chỉnh: báo "ngay khi ghi" thay cho "trong ngày"; người nhận cảnh báo theo quyền.
  - Nguồn đã đọc: Procore [cảnh báo sự cố theo mức độ](https://support.procore.com/products/online/user-guide/company-level/admin/tutorials/configure-alerts-and-severity-for-incidents) và [tạo Incident](https://support.procore.com/products/online/user-guide/project-level/incidents/tutorials/create-an-incident); [Nghị định 207/2026/NĐ-CP](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/6/207-ndcp.signed.pdf); [Văn bản hợp nhất 204](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/12/204-vbhn-vpqh.signed.pdf). Luật 84/2015 và Nghị định 39/2016 đọc từ bản đăng lại. Chưa tra pháp luật phòng cháy chữa cháy.
- **FR-024a: Tiền phạt thầu phụ** (Implemented, [#895](https://github.com/daonguyen1610/Nihome31042025/issues/895), quyết định ủy quyền 28/12/2026)
  1. Tiền phạt là hồ sơ riêng gắn với vi phạm, có trạng thái Đề xuất, Chờ PM duyệt, Đã duyệt, Đang tranh chấp, Đã thu đủ, Đã hủy, Bị từ chối. "Đã thu đủ" là trạng thái suy ra khi khoản đã duyệt không còn số phải thu hoặc phải hoàn. Đóng vi phạm không chờ thu xong.
  2. Người có `construction.hse.confirm` đề xuất sau khi vi phạm đã xác nhận và chọn một người duyệt theo Luồng duyệt (mặc định PM). Người lập, người gửi, người đề xuất không được chọn. Người duyệt xem được số tiền và bằng chứng.
  3. Chặn đề xuất, gửi duyệt và duyệt khi thiếu: hợp đồng đầu vào đã ký cùng dự án, điều khoản phạt, điều khoản khấu trừ vào thanh toán, mức phạt tối đa theo hợp đồng, số tiền lớn hơn 0 và không quá mức đó, bằng chứng. Hệ thống không tự đặt tỷ lệ phạt. Chỉ phạt bên ký hợp đồng, không phạt tiền người lao động.
  4. Sau khi duyệt, ghi việc thông báo cho thầu phụ (ngày gửi, tệp, hạn phản hồi theo hợp đồng). Đủ điều kiện trừ khi thầu phụ đồng ý bằng văn bản hoặc quá hạn mà không phản đối.
  5. Số đã duyệt không sửa bằng "Đính chính". Số phạt đã có trên hồ sơ cũ chỉ là đề xuất, không tự trừ.
  6. Khi Kế toán kiểm tra đề nghị thanh toán của đúng hợp đồng đó, hệ thống tự thêm khoản đủ điều kiện, duyệt trước trừ trước. Đề nghị hiện giá trị hóa đơn, tổng khấu trừ và số thực chi. Trần hợp đồng, trần QS và quyết toán dùng giá trị hóa đơn; đợt chi và dòng tiền dùng số thực chi.
  7. Số thực chi không âm, phần chưa trừ chuyển kỳ sau. Kế toán được giảm số trừ của kỳ khi nhập lý do, không đổi tổng tiền phạt. Đề nghị bị từ chối, hủy, đảo hoặc được tạo phiên bản mới trả khoản trừ về đúng một lần. Muốn đảo khoản chi của vi phạm đã lưu trữ thì phải khôi phục vi phạm trước. Tổng đã trừ không vượt số đã duyệt.
  8. Ghi nhận tranh chấp dừng mọi lần trừ mới và chặn duyệt, chi đề nghị đang có khoản đó cho đến khi Kế toán phụ trách tạo phiên bản mới, kể cả sau khi đã có kết quả. PM ghi kết quả kèm văn bản; số đã trừ vượt kết quả được hoàn ở đề nghị kế tiếp.
  9. Khoản phạt chưa xử lý xong chặn hủy và lưu trữ vi phạm. Hợp đồng có hồ sơ phạt không xóa được và giữ nguyên dự án, chiều, bên ký; vi phạm có hồ sơ phạt không đổi thành sự cố. Khi lưu trữ, hệ thống liệt kê số hợp đồng có khoản phạt chưa xử lý xong. Riêng khi hủy, khoản đã duyệt phải có kết quả tranh chấp là 0, kể cả khi đã thu đủ, vì đảo thanh toán có thể làm phát sinh lại số phải thu. Quyết toán còn tiền phạt chưa thu chỉ cảnh báo và cho ghi khoản thu riêng kèm chứng từ.
  10. Người có `construction.hse.confirm` được ghi lại thông báo cho khoản đã duyệt nếu nêu lý do. Chặn khi khoản phạt có phân bổ trên phiên bản hiện tại của đề nghị chờ duyệt, đã duyệt hoặc đã chi. Ghi lại thông báo xóa hiệu lực đồng ý cũ và giữ lịch sử.
  11. Thầu phụ tự trả tiền nên người có `finance.payments.manage` được ghi thu riêng bất cứ lúc nào sau khi duyệt, kể cả khi chưa thông báo, miễn là không có tranh chấp. HSE tải chứng từ lên. Lần ghi thu nhập ngày thu thực tế, số chứng từ và tỷ giá nếu ngoại tệ, và vào dòng tiền theo [007 FR-050a](../007-finance/spec.md). Chỉ thu số dương trong phần còn lại sau khi trừ số đã giữ. Mỗi chứng từ chỉ có một lần thu chưa đảo trên cùng khoản phạt.
  12. Người có `finance.corrections.reverse` được đảo từng khoản thu riêng đúng một lần, phải chọn ngày đảo từ ngày thu đến hôm nay, trong kỳ chưa đóng, và ghi lý do 3 đến 500 ký tự. Giữ dòng gốc, ghi số âm cùng chứng từ, tính lại số còn phải thu và cho dùng lại chứng từ. Chặn đảo khi vi phạm đã lưu trữ, đã hủy hoặc khoản phạt đang tranh chấp.
  13. Xem tiền phạt cần quyền xem dự án, `construction.hse.view` và một trong bốn quyền xác nhận, duyệt phạt, ghi thu hoặc đảo thu. Khi thêm quyền duyệt phạt, hệ thống cấp `construction.hse.view` một lần cho Kế toán. ADMIN thu hồi thì hệ thống không cấp lại.
  - NICON góp ý PM duyệt và trừ vào đề nghị thanh toán kế tiếp. Chỉ trừ khi hợp đồng cho phép, đã thông báo và không tranh chấp. Góp ý dòng 275 và 301, PRD v2 dòng 200 (`docs/Nicon/MoMs/2026-11-19/Gop_y_lap_trinh_v2_NICON_Management_System.md`, `docs/Nicon/MoMs/2026-11-19/PRD_v2_NICON_Management_System.md`).
  - Nguồn đã đọc: Procore [Change Order từ Commitment](https://support.procore.com/products/online/user-guide/project-level/commitments/tutorials/create-a-commitment-potential-change-order) (lý do Back Charge) và [back charges](https://www.procore.com/library/construction-back-charges); [Oracle JD Edwards, Backcharges](https://docs.oracle.com/cd/E26228_01/doc.93/e21945/ch_enter_backcharg.htm); văn bản chính thức trên vanban.chinhphu.vn, đọc ngày 29/12/2026: [Luật Xây dựng 135/2025/QH15](https://vanban.chinhphu.vn/?pageid=27160&docid=216514&classid=1) (hiệu lực 01/07/2026) Điều 86, 87; [Bộ luật Dân sự 91/2015/QH13](https://vanban.chinhphu.vn/?pageid=27160&docid=183188&classid=1) (hiệu lực 01/01/2017) Điều 378, 379, 418; [Bộ luật Lao động 45/2019/QH14](https://vanban.chinhphu.vn/?pageid=27160&docid=198540&classid=1) (hiệu lực 01/01/2021) Điều 127 khoản 2.
  - Dự án đầu tư công và PPP: mức phạt không quá 12% giá trị phần hợp đồng bị vi phạm (Luật Xây dựng 135/2025 Điều 86 khoản 3). Hệ thống chưa phân loại nguồn vốn nên không tự kiểm trần này; màn hình nhập mức tối đa nhắc người nhập.
- **FR-024a, chọn nhà cung cấp** (Implemented, [#884](https://github.com/daonguyen1610/Nihome31042025/issues/884)): Trưởng bộ phận Cung ứng kiểm tra. PM của dự án duyệt đến hết hạn mức A. Ban giám đốc duyệt khi vượt A hoặc A để trống. Xem luồng và cách xử lý hồ sơ cũ ở [006 FR-018](../006-procurement-boq/spec.md).
- **FR-025** (Implemented, #743): Đợt QS gửi chủ đầu tư MUST NOT đưa khối lượng vượt BOQ khi chưa có VO được chủ đầu tư xác nhận (câu 10). Phạm vi tính là các hợp đồng của Dự án, trừ hợp đồng khác đã có BOQ hợp đồng riêng Đã duyệt (không kể BOQ do VO sinh ra): mốc chốt BOQ gốc, VO và đợt đầu ra của hợp đồng đó tính theo BOQ của nó. Hợp đồng đã hủy mà BOQ được trả lại vẫn tính (Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026). BOQ gốc hợp đồng chỉ chọn trong các bản BOQ gắn đúng hợp đồng của đợt hoặc không gắn hợp đồng nào. Khối lượng được gửi của một mã hạng mục là BOQ gốc hợp đồng, cộng khối lượng của các VO Đã duyệt (phần giảm luôn tính; phần tăng chỉ tính khi VO đổi giá với chủ đầu tư và đã có xác nhận, `007-finance` FR-038), trừ khối lượng đã nằm trong các đợt đầu ra khác trong phạm vi này đang Chờ Phòng CM hoặc Đã duyệt còn hiệu lực; nhỏ nhất là 0 (Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026). Đợt đảo và đợt đã bị thay thế hoặc đảo không tính; đợt thay thế không tính đợt nó đang thay, và đợt thay thế đang chờ không trừ khối lượng của đợt khác. VO không đổi giá với chủ đầu tư không bao giờ mở thêm khối lượng (quyết định ngày 22/12/2026). So khối lượng, không so tiền.
  - BOQ gốc hợp đồng chọn trong các BOQ Đã duyệt có dòng, không phải dạng giữ file, không do duyệt VO sinh ra. Mốc đóng băng là lúc sớm nhất trong hai việc: VO đầu tiên được duyệt, hoặc đợt đầu ra đầu tiên gửi Phòng CM. Lấy BOQ mới nhất được duyệt trước hoặc đúng mốc đó; không có thì lấy BOQ cũ nhất; chưa có mốc thì lấy BOQ mới nhất (Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026).
- **FR-025a** (Implemented, #743): QS nhập khối lượng đo được. Khi lưu, server MUST tách mỗi dòng: phần trong mức là khối lượng gửi, phần vượt là "Khối lượng chờ VO", vẫn được lưu và hiện trên đợt. Giá trị xác nhận chỉ tính khối lượng gửi, làm tròn 2 chữ số thập phân. Đợt mà mọi dòng đều chờ VO vẫn lưu Nháp được nhưng không gửi được; thông báo nhắc ghi xác nhận của chủ đầu tư rồi lưu lại đợt (Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026). Khi gửi Phòng CM và khi Phòng CM duyệt, server MUST kiểm lại; mức còn lại không đủ thì từ chối và nêu mã hạng mục, khối lượng vượt, căn cứ thiếu. Đợt bị Phòng CM hoặc PM trả lại thì QS sửa rồi gửi lại (FR-024a). "Khối lượng chờ VO" là số tại thời điểm của đợt đó: đợt đã duyệt giữ nguyên, sau khi VO được xác nhận QS lập đợt mới cho phần đó. Hệ thống chưa gửi thông báo về khối lượng chờ VO cho QS, PM, Kế toán.
- **FR-025b** (Implemented, #743): Chỉ kiểm đợt đầu ra của hợp đồng có phạm vi thi công (Thi công, Thiết kế và thi công, Xin phép và thi công, Thiết kế, xin phép và thi công). Không có BOQ gốc theo FR-025 thì không kiểm, và đợt MUST ghi rõ là chưa có BOQ hợp đồng có dòng (BOQ giữ dạng file hoặc chưa có) nên không kiểm được khối lượng vượt (Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026). Dòng QS ghép với BOQ theo mã hạng mục; mã và đơn vị so sau khi bỏ khoảng trắng đầu cuối, không phân biệt hoa thường. Mã không có trong BOQ gốc hay VO được tính thì toàn bộ chờ VO; đơn vị khác thì server từ chối lưu và nêu đơn vị đúng theo BOQ. Đợt đảo chỉ mang các dòng có khối lượng gửi lớn hơn 0 của đợt trước, không tách và không kiểm lại mức. Đợt đầu vào (thầu phụ) ghi đúng khối lượng đo được, không kiểm theo quy tắc này. Đợt QS đầu vào vượt hợp đồng mua vào cộng phụ lục đã duyệt vẫn được lưu, gửi và Phòng CM duyệt theo khối lượng thực tế; đợt MUST hiện cảnh báo số tiền vượt và các dòng vượt (lũy kế số lượng theo mã và đơn vị so với dòng hợp đồng, giá trị tính theo đơn giá QS đã gồm VAT). Chỉ bước chi tiền bị chặn (FR-037). Khi giá trị quyết toán thấp hơn và là trần, cảnh báo MUST nói rõ phụ lục không mở thêm được. Nguồn: `Gop_y_lap_trinh_v2` dòng 231, 248 và 250; cảnh báo và cách nêu dòng là Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026.
- **FR-026** (Open decision): Câu 11 (19/11) đặt trọng số mặc định của công việc theo giá trị BOQ đã liên kết (chưa liên kết thì theo thời lượng), Phòng CM chỉnh tay. Quyết định 09/11/2026 và code (`CmScheduleService`) dùng trọng số Phòng CM nhập tay. Chủ sở hữu quyết định: NICON.
- **FR-027** (Implemented): Phiếu gia hạn tiến độ (PH-09, PRD v2 mục 3, issue #519): chi tiết ở FR-064 đến FR-068. Tiến độ cuốn chiếu 2 tuần nằm ở FR-051 đến FR-058.
- **FR-028** (Partial): Danh sách chọn bản vẽ của công việc thi công MUST chỉ gồm bản IFC đã phát hành và còn hiệu lực. Công việc chưa hoàn thành đang gắn bản Hết hiệu lực MUST hiện nhãn **Hết hiệu lực** và nút chuyển sang Rev mới, không tự đổi liên kết, và việc chuyển MUST ghi người và thời điểm. Công việc đã hoàn thành giữ nguyên liên kết. Chi tiết và thông báo ở `003-design` FR-034, FR-035 (issue #512, M-05).
- **FR-029** (Implemented): Sổ shop drawing MUST lập theo Dự án. Chỉ huy trưởng, KS hiện trường (vai trò hệ thống `SITE_QAQC`, như sổ RFI), QS công trường, PM và người thiết kế trong đội dự án lập và cập nhật; thành viên khác của dự án chỉ xem khi vai trò của họ có quyền xem sổ; vai trò Cung ứng, Kế toán, Kho và Pháp lý không có quyền này (Quyết định ủy quyền 28/12/2026). Server MUST kiểm quyền và phạm vi dự án; tệp chỉ mở được qua API đã kiểm quyền, và tệp phải thuộc đúng dòng và đúng dự án. Quyền mở tệp theo quyền xem dự án, gồm người xem được mọi dự án; phân phối chỉ gửi thông báo. Quyết định ủy quyền 28/12/2026: người có quyền xem bản vẽ và xem được dự án thì mở được tệp; phân phối là thông báo kèm ghi nhận, không phải quyền; bản đã thu hồi vẫn xem được để tra cứu, có nhãn không dùng để thi công ([Procore, hồ sơ Private](https://support.procore.com/products/online/user-guide/project-level/submittals/tutorials/mark-a-submittal-as-private)). Dự án đã Hoàn thành hoặc Hủy chỉ cho xem (quy tắc của sổ RFI).
- **FR-030** (Implemented): Mỗi dòng MUST có các cột của TC-M04: số (số thứ tự trong dự án), công tác, ngày khởi công theo tiến độ hợp đồng, ngày trình theo kế hoạch, ngày trình thực tế, ngày yêu cầu xét duyệt, ngày xét duyệt thực tế, ghi chú; thêm nguồn bản vẽ (NICON, chủ đầu tư, tư vấn giám sát, thầu phụ), người phụ trách và tệp. Ngày khởi công theo hợp đồng không bắt buộc. Ngày trình theo kế hoạch bắt buộc với dòng NICON và thầu phụ, và không bị ràng buộc với ngày khởi công vì bản vẽ thường được trình trước khi công tác bắt đầu. Ngày trình và ngày nhận không sau hôm nay; ngày yêu cầu xét duyệt không trước ngày trình; ngày xét duyệt nằm giữa ngày trình và hôm nay. Người phụ trách và người nhận MUST là thành viên đang tham gia dự án. Sổ tổng, sổ dự án và chi tiết dùng cùng nhãn trạng thái có chữ và màu. Đã trình dùng xanh dương, yêu cầu sửa dùng cam, đã duyệt và đã phân phối dùng xanh lá, đã thu hồi dùng đỏ, kế hoạch và đã hủy dùng xám.
- **FR-031** (Partial): Trạng thái MUST là Kế hoạch, Đã trình, Yêu cầu sửa, Đã duyệt, Đã phân phối, Đã thu hồi, Đã hủy. Đã trình cần tệp, ngày trình, nơi nhận và ngày yêu cầu xét duyệt. Yêu cầu sửa cần ý kiến của chủ đầu tư hoặc tư vấn giám sát, rồi trình lại thành lần trình mới; trình lại xóa ngày xét duyệt cũ của dòng. Đã duyệt cần ngày duyệt và bản có xác nhận của chủ đầu tư hoặc tư vấn giám sát. Khi phân phối, chọn người nhận thông báo trong số thành viên đang tham gia dự án có quyền xem sổ. Danh sách phân phối ghi người được chọn để gửi thông báo. Để tải tệp, người dùng phải có quyền xem bản vẽ (`construction.shop-drawings.view`) và quyền xem dự án theo FR-029. Có thể thêm người nhận sau khi phân phối. Chỉ người mới nhận thông báo. Đã thu hồi cần lý do và chỉ đi từ Đã phân phối (chủ sở hữu chọn 06/12/2026): người đã nhận được báo, dòng hiện nhãn Đã thu hồi kèm lý do và ngày, không còn nằm trong bộ lọc bản hiện hành, tệp vẫn mở được để đối chiếu và ghi rõ không dùng thi công. Người có quyền lập và cập nhật sổ được thu hồi. Bản NICON hoặc thầu phụ thu hồi xong thì BCH trình lại thành lần trình mới; người nhận, lý do và ngày thu hồi giữ theo từng lần trình, nên phân phối hay thu hồi lần sau không ghi đè lần trước. Đã hủy cần lý do, chỉ đi từ Kế hoạch, giữ trong sổ và trong file xuất (chủ sở hữu chọn 06/12/2026, theo nguyên tắc không xóa, chỉ hủy kèm lý do của Góp ý lập trình v2). Chưa giao: bộ lọc bản hiện hành. Dòng Đã thu hồi hiện nhãn và lý do trong sổ nhưng chưa có bộ lọc ẩn các dòng này.
- **FR-032** (Implemented): Bản vẽ do chủ đầu tư hoặc tư vấn giám sát phát hành MUST ghi thẳng Đã duyệt, kèm tệp và ngày nhận; dòng này không bắt nhập ngày khởi công hay ngày trình theo kế hoạch, thu hồi được nhưng không trình lại; cần bản mới thì ghi một dòng phát hành mới. Chủ sở hữu chốt 06/12/2026. Số ngày trễ tính ở server: dòng Kế hoạch trễ khi quá ngày trình theo kế hoạch; dòng Đã trình hoặc Yêu cầu sửa trễ khi quá ngày yêu cầu xét duyệt; dòng Đã duyệt, Đã phân phối, Đã hủy không bao giờ trễ; dòng Đã thu hồi không tính trễ cho đến khi trình lại, lúc đó BCH nhập ngày yêu cầu xét duyệt mới. Mỗi lần trình MUST giữ tệp và ý kiến trong lịch sử; dòng đã trình MUST NOT xóa được, và không có thao tác xóa dòng nào.
- **FR-033** (Implemented): Xuất sổ TC-M04 ra Excel MUST đúng thứ tự 8 cột của biểu mẫu TC-M04 (`docs/Nicon/ISO/D.Quy trình chi tiết/D.4. Quy trình thi công lắp đặt/TC-M04-Danh muc tien do trinh duyet shop drawing.doc`), mang tiêu đề của biểu mẫu, mỗi dòng sổ một dòng Excel, các cột nguồn, người phụ trách và trạng thái đứng sau cột 8. Hệ thống lưu một bản vào tài liệu dự án như sổ RFI (FR-017), cùng nhóm Chuẩn bị thi công. Bộ quy trình ghi PH-07 ở thư mục `03_ThietKe` với biểu mẫu TC-SD-M01 đến M06 (kiểm soát bản vẽ của phòng Thiết kế); chủ sở hữu chọn nhóm Chuẩn bị thi công cho sổ này. Duyệt nội bộ trước khi trình và phát hành IFC của phòng Thiết kế nằm ngoài phạm vi.
- **FR-034** (Partial): Mọi lỗi nghiệp vụ của sổ MUST trả mã ổn định, trường liên quan và thông điệp có bản dịch tiếng Việt, Anh, Trung, Nhật, nêu việc người dùng cần làm. Tệp tải lên mà lưu dữ liệu thất bại MUST không để lại tệp mồ côi. Chưa giao: lỗi vượt độ dài tối đa hoặc sai định dạng ngày do khung API trả, chưa có mã riêng; trình duyệt đã chặn độ dài trước khi gửi.
- **FR-035** (Implemented): Dự án đã có dòng sổ shop drawing MUST hiện nhóm phụ thuộc này ở bước xem tác động khi xóa dự án; xóa dự án thì xóa cùng các dòng sổ và tệp của chúng (`001-projects` FR-063), không để cơ sở dữ liệu báo lỗi khóa ngoại.
- **FR-036** (Implemented): Trình duyệt mẫu vật tư MUST lập theo Dự án. Chỉ huy trưởng và KS hiện trường (vai trò hệ thống `SITE_COMMANDER` và `SITE_QAQC`) lập, sửa, trình, ghi kết quả và hủy phiếu. Người xem được: PM, QS công trường, người thiết kế, Cung ứng, trưởng bộ phận Thiết kế, Thi công và Cung ứng, và Ban giám đốc. Các vai trò khác không có quyền xem. Server MUST kiểm quyền và phạm vi dự án. Tệp chỉ mở được qua API đã kiểm quyền, và tệp phải thuộc đúng phiếu và đúng dự án. Quyền mở tệp theo quyền xem dự án như FR-029. Dự án đã Hoàn thành hoặc Hủy chỉ cho xem.
- **FR-037** (Implemented): Mỗi phiếu MUST có số theo dự án (MV-01, MV-02…), ngày cần có ý kiến, người lập và từ 1 đến 50 dòng vật tư như bảng của TC-M06 (FR-043b). Mỗi dòng vật tư giữ tên, quy cách, hãng, xuất xứ, nhà cung cấp (ghi bằng chữ), vị trí dùng và hai ngày kế hoạch. Phiếu có thể gắn tối đa 50 dòng của BOQ thi công đã duyệt của dự án. Dòng BOQ mới gắn MUST thuộc BOQ thi công hiện hành của dự án; dòng đã gắn từ trước giữ nguyên khi sửa phiếu. Dòng BOQ nhận dạng theo mã hạng mục, nên phiên bản BOQ mới không làm mất liên kết. Ngày cần có ý kiến nhập khi trình và không trước ngày trình. Mỗi dòng vật tư MUST có ngày trình theo kế hoạch và có thể có ngày khởi công theo tiến độ hợp đồng, là ngày bắt đầu trên công trường của công tác dùng vật tư đó (cột 3 và 4 của `TC-M05`). Người lập phiếu tự nhập hai ngày; hệ thống không tự điền và không ràng buộc hai ngày với nhau. Mỗi lần trình chụp lại thông tin của từng dòng vật tư. Phiếu lập trước khi có hai trường giữ giá trị trống.
- **FR-038** (Implemented): Trạng thái MUST là Nháp, Đã trình chủ đầu tư, Đạt, Đạt có ý kiến, Không đạt, Đã hủy. Đã trình chủ đầu tư cần ngày trình (không sau hôm nay), nơi nhận (chủ đầu tư hoặc tư vấn giám sát), ngày cần có ý kiến và ít nhất một tệp. Mỗi lần trình tối đa 10 tệp ảnh và chứng chỉ. Thông tin phiếu sửa được khi Nháp hoặc Không đạt, không sửa khi Đã trình chủ đầu tư, Đạt, Đạt có ý kiến hay Đã hủy. Không đạt thì BCH sửa và trình lại các dòng chưa đạt thành lần trình mới trên cùng phiếu, phiếu về Đã trình chủ đầu tư. Đạt và Đạt có ý kiến là kết quả cuối, không trình lại. Đã hủy cần lý do và chỉ đi từ Nháp, giữ trong danh sách. Không có thao tác xóa phiếu.
- **FR-039** (Implemented): Ghi kết quả MUST có ngày (không trước ngày trình, không sau hôm nay) và bản xác nhận của chủ đầu tư hoặc tư vấn giám sát. Đạt có ý kiến và Không đạt MUST có thêm nội dung ý kiến. Mỗi lần trình MUST giữ riêng thông tin vật tư và mã hạng mục BOQ lúc trình, tệp, nơi nhận, ngày trình, kết quả, ngày, ý kiến, bản xác nhận, người ghi và thời điểm ghi trong lịch sử. Lần sau và việc sửa phiếu MUST NOT ghi đè lần trước. Ngoại lệ duy nhất là mã vật tư còn trống được bổ sung khi ghi kết quả theo FR-043d.
- **FR-040** (Implemented): Số ngày trễ MUST tính ở server theo múi giờ cài đặt: phiếu Đã trình chủ đầu tư trễ khi quá ngày cần có ý kiến, các trạng thái khác không bao giờ trễ. Người lập MUST nhận đúng một thông báo cho mỗi lần trình vào ngày đầu phiếu bị trễ, theo cách của nhắc quá hạn IFC (`IfcApprovalReminderService`).
- **FR-041** (Implemented): Yêu cầu vật tư và đề xuất nguồn lực kiểu vật tư MUST cảnh báo, không chặn, khi dòng BOQ có phiếu chưa đạt theo quy tắc của FR-043e. Hủy phiếu Nháp thì phiếu đó không còn tính.
- **FR-042** (Implemented): Mọi lỗi nghiệp vụ của phiếu MUST trả mã ổn định, trường liên quan và thông điệp có bản dịch tiếng Việt, Anh, Trung, Nhật, nêu việc người dùng cần làm. Tệp tải lên mà lưu dữ liệu thất bại MUST không để lại tệp mồ côi. Mọi nhãn, trạng thái và thông báo MUST có đủ bốn ngôn ngữ.
- **FR-043** (Implemented): Dự án đã có phiếu MUST hiện nhóm phiếu mẫu vật tư ở bước xem tác động khi xóa dự án, ở mức Xóa (Delete), kèm số lượng và mã phiếu. Khi người có quyền xác nhận, hệ thống xóa phiếu, các lần trình và tệp cùng Dự án (`001-projects` FR-063).
- **FR-043a** (Implemented, issue #751): Người có `construction.material-samples.view` và xem được Dự án MUST tải được sổ TC-M05 của Dự án ra Excel hoặc Word để ký, kể cả Dự án đã đóng. Sổ mang tiêu đề, công trình, ngày xuất, Số/No và đúng thứ tự 8 cột của `TC-M05` với nhãn hai thứ tiếng Việt, Anh như biểu mẫu; sau cột 8 là Lần trình và Trạng thái. Mỗi dòng vật tư của mỗi lần trình là một hàng, xếp theo FR-043f: số là MV-nn kèm số dòng (ví dụ MV-03/02), công tác là mã và tên vật tư, ngày khởi công theo tiến độ hợp đồng, ngày trình nộp theo kế hoạch, ngày trình thực tế, ngày yêu cầu xét duyệt (ngày cần có ý kiến), ngày xét duyệt thực tế (ngày có kết quả, cả khi Không đạt), ghi chú là nội dung ý kiến. Tên vật tư và hai ngày kế hoạch lấy theo bản chụp lúc trình. Phiếu Nháp có một hàng cho mỗi dòng vật tư, với hai ngày kế hoạch của dòng đó; phiếu Đã hủy không vào sổ. Ngày chưa nhập MUST để trống; hệ thống MUST NOT thay bằng ngày bắt đầu của hợp đồng hay Dự án. Số/No của sổ là mã PJ ghép mã biểu mẫu, ví dụ `PJ-2026-001/TC-M05`. Dưới bảng MUST có nguyên văn câu ghi chú hướng dẫn của biểu mẫu gốc bằng tiếng Việt và tiếng Anh. Chân trang của mọi trang MUST có mã PJ bên trái, số trang ở giữa, mã và tên biểu mẫu bên phải (M-15, MoM 19/11/2026; `QTC-KSTLHS-HD 01`). Trang in là A4 ngang, vừa chiều ngang, lặp dòng tiêu đề bảng. Hệ thống không lưu bản xuất vào tài liệu dự án: sổ là danh sách đang chạy, chứng cứ đã ký là tệp của phiếu (FR-043i, quyết định ủy quyền 28/12/2026). Theo HD 01, cả hai tệp có logo đơn vị góc trên bên trái và ký hiệu `TC-M05` góc trên bên phải.
- **FR-043b** (Implemented, #751). Mỗi phiếu TC-M06 có từ 1 đến 50 dòng vật tư. Phiếu giữ dự án, số MV, người lập, trạng thái và ngày cần có ý kiến (`NeedByDate`). Mỗi dòng vật tư có số thứ tự, mã vật tư tối đa 100 ký tự, ghi chú tùy chọn tối đa 1.000 ký tự và các thông tin vật tư theo FR-037. Chỉ hai ngày kế hoạch chuyển xuống dòng vật tư. Khi lưu, người dùng phải nhập ngày trình nộp theo kế hoạch và có thể để trống ngày khởi công theo tiến độ hợp đồng. Máy chủ và giao diện kiểm tra các giới hạn trên. Cấu hình EF quy định độ dài hai trường và giới hạn số thứ tự từ 1 đến 50.
  - TC-M06 dành phần lựa chọn cho bên nhận, nên mã vật tư không bắt buộc khi lưu Nháp và khi trình. Người lập không tự đặt mã. Nếu đã biết mã thì nhập trước khi trình. Nếu bên nhận chọn mã khi trả lời thì ghi mã đó cùng kết quả theo FR-043d. Mã vật tư có thể trùng. Trước khi lưu tệp mỗi lần trình, máy chủ kiểm tra lại các trường bắt buộc khác của mọi dòng vật tư. Riêng ngày trình nộp theo kế hoạch còn trống trên phiếu cũ chưa sửa không tự chặn việc trình. Khi sửa và lưu phải bổ sung ngày này. Phiếu cũ đã trình vẫn nhận kết quả dù thiếu mã hoặc ngày kế hoạch. Quyết định theo ủy quyền ngày 27/12/2026, căn cứ câu hướng dẫn trên TC-M06.
  - Mỗi phiếu có tối đa 50 liên kết với hạng mục BOQ. Một dòng vật tư không gắn hai lần cùng một dòng BOQ. Máy chủ xét các liên kết đã có trên cả phiếu trước khi sửa. Người sửa có thể chuyển hạng mục BOQ của phiên bản cũ giữa các dòng vật tư trong cùng lần lưu. Hạng mục BOQ mới gắn phải thuộc phiên bản thi công đã duyệt hiện hành của dự án.
- **FR-043c** (Implemented, #751). Bất kỳ ai có quyền `construction.material-samples.manage` và được truy cập dự án đều có thể sửa phiếu Nháp hoặc Không đạt khi dự án còn mở. Người sửa có thể khác người lập. Với phiếu Nháp, người sửa có thể thêm, sửa hoặc bỏ dòng vật tư. Giao diện không có thao tác đổi thứ tự. Mỗi lần lưu bản sửa, máy chủ thay toàn bộ dòng Nháp, đánh số từ 1 theo thứ tự gửi lên và trả về ID mới của từng dòng. Từ lần trình đầu, mỗi dòng giữ nguyên ID và số thứ tự. Không được thêm dòng hoặc dùng lại số đã bỏ.
  - **Dòng đã đạt** là dòng có kết quả gần nhất của đúng số dòng đó là Đạt hoặc Đạt có ý kiến, với mã, tên, quy cách, hãng và xuất xứ còn khớp mẫu đã trình (quy tắc khớp của FR-043e). Khi phiếu Không đạt, dòng đã đạt bị khóa hoàn toàn, kể cả liên kết BOQ, nhà cung cấp, vị trí, hai ngày và ghi chú; máy chủ từ chối lệnh lưu đổi hoặc bỏ dòng đó. Vật tư đã đạt mà đổi thì lập phiếu mới. Dòng chưa đạt sửa được; chỉ được bỏ dòng có kết quả gần nhất là Không đạt và phiếu phải giữ ít nhất một dòng. Trình lại gửi mọi dòng chưa đạt và không gửi dòng đã đạt. Sửa hoặc bỏ dòng đã đạt bị từ chối với mã `MATERIAL_SAMPLE_LINE_LOCKED`. Nếu lệnh lưu chỉ còn dòng đã đạt thì phiếu chuyển Đạt hoặc Đạt có ý kiến ngay trong lệnh đó, sau khi người dùng xác nhận, và nhật ký ghi người lưu, các dòng đã bỏ, trạng thái cũ và mới. Trình một phiếu không còn dòng chưa đạt bị từ chối với mã `MATERIAL_SAMPLE_NOTHING_TO_SUBMIT`; lưu phiếu để hoàn tất. Bỏ một dòng cũng bỏ liên kết BOQ của dòng đó, nên hạng mục không còn phiếu nào gắn thì không còn cảnh báo. Màn hình hiện số dòng đã đạt trên tổng số dòng. (Quyết định ủy quyền 28/12/2026.) Khi phiếu hoàn tất theo cách này, màn hình MUST nêu rằng phiếu hoàn tất khi lưu, không trình lại, và nêu các dòng đã bỏ nếu có.
  - Khi lập hoặc sửa phiếu, người dùng gửi đủ danh sách `lines`. Nếu thiếu danh sách, kể cả khi gửi theo mẫu cũ, máy chủ trả HTTP 400 với `MATERIAL_SAMPLE_FIELD_REQUIRED` tại `lines`. Máy chủ đọc liên kết BOQ theo ID cũ trước khi thay các dòng Nháp. Khi sửa bằng `PATCH`, bỏ qua `boqLineIds` hoặc gửi `null` giữ nguyên liên kết của dòng vật tư đã có. Gửi `[]` bỏ hết liên kết của dòng vật tư đó.
  - Mỗi lần trình giữ riêng nội dung từng dòng vật tư lúc trình, gồm số thứ tự, mã, ghi chú, hai ngày kế hoạch và mã hạng mục BOQ. Các dòng vật tư dùng chung ngày trình, nơi nhận, ngày cần có ý kiến và 1 đến 10 tệp của lần trình. Người dùng phân biệt tệp bằng tên tệp.
  - Danh sách phiếu, tiêu đề trong sổ thi công và thông báo nhắc hạn ghi tên dòng vật tư đầu tiên theo số thứ tự. Nếu còn n dòng vật tư khác thì thêm ` (+n)`, ví dụ `Gạch lát (+2)`. Tìm trong sổ thi công theo tên hoặc mã của bất kỳ dòng vật tư nào cũng thấy phiếu. FR-040 chỉ nhắc một lần cho mỗi lần trình.
  - **Danh sách mẫu vật tư** (Implemented, #842). Danh sách trong dự án và sổ mẫu vật tư (tất cả dự án hoặc lọc theo dự án) hiện số dòng đã đạt trên tổng số dòng cho phiếu Không đạt. API trả `passedCount` trong `MaterialSampleSummaryResponse` của danh sách dự án và trong `materialSample` của sổ. Máy chủ dùng cùng quy tắc đếm ở trên và chỉ nạp chi tiết dòng để đếm cho phiếu Không đạt trên trang đang xem. Mở từng phiếu để xem các dòng vật tư và lịch sử.
- **FR-043d** (Implemented, #751). Người ghi là nhân viên công trường có quyền `construction.material-samples.manage` trong dự án, nhập lại phản hồi của chủ đầu tư hoặc tư vấn giám sát. Máy chủ tự tìm lần trình đang chờ. Yêu cầu ghi kết quả không gửi `roundId`.
  - Người ghi gửi một lần đủ kết quả và ý kiến của từng dòng vật tư theo FR-039. Cả lần trình dùng chung ngày trả lời, bản xác nhận, người ghi và thời điểm ghi. Máy chủ từ chối toàn bộ nếu thiếu, thừa, trùng, sai dòng vật tư, thiếu ý kiến bắt buộc hoặc dữ liệu đã thay đổi. Yêu cầu kiểu cũ thiếu `results` nhận HTTP 400 với `MATERIAL_SAMPLE_FIELD_REQUIRED` tại `results`.
  - Khi dòng vật tư của lần trình chưa có mã và kết quả là Đạt hoặc Đạt có ý kiến, người ghi có thể nhập mã bên nhận đã chọn, tối đa 100 ký tự. Mã không bắt buộc. Máy chủ lưu mã vào dòng của lần trình và dòng cùng số trên phiếu, trong cùng giao dịch với kết quả. Dòng đã có mã lúc trình thì giữ nguyên. Máy chủ từ chối mã gửi cho dòng đã có mã hoặc dòng Không đạt với `MATERIAL_SAMPLE_FIELD_INVALID` tại `results[i].materialCode`. Nếu bên nhận chọn mã khác mã đã trình, ghi mã đó vào ý kiến.
  - Chỉ cần một dòng vật tư Không đạt thì phiếu Không đạt. Nếu không có dòng vật tư Không đạt và có ít nhất một dòng vật tư Đạt có ý kiến thì phiếu Đạt có ý kiến. Nếu tất cả đều Đạt thì phiếu Đạt. Máy chủ lưu kết quả chung ở `MaterialSampleRound.Result` và lưu từng ý kiến trên dòng vật tư của lần trình. Trạng thái phiếu xét mọi dòng còn trên phiếu: còn dòng chưa đạt thì Không đạt; `MaterialSampleRound.Result` giữ kết quả riêng của lần trình. Khi trình lại, các dòng chưa đạt chờ kết quả mới. Lịch sử giữ nguyên.
- **FR-043e** (Implemented, #751). Máy chủ xét từng mã hạng mục BOQ trong dự án: hạng mục hết cảnh báo khi có một phiếu không hủy mà mọi dòng vật tư gắn với hạng mục đó đã đạt, dù phiếu còn Không đạt; nếu chưa thì cảnh báo chỉ nêu các dòng chưa đạt. Mỗi cặp phiếu và dòng vật tư liên quan chỉ hiện một cảnh báo cho mỗi hạng mục BOQ. Cảnh báo ghi số phiếu, trạng thái phiếu, số thứ tự, mã, tên và kết quả gần nhất của dòng vật tư nếu có. Kết quả chỉ tính khi mã, tên, quy cách, hãng và xuất xứ của dòng còn khớp mẫu đã trình; đổi một trong năm trường này thì dòng là vật tư khác, chưa có kết quả; chỉ sửa chữ hoa, chữ thường thì vẫn là vật tư cũ (quyết định ủy quyền 27/12/2026). Nếu dòng đổi lại đúng vật tư đã có kết quả ở lần trình trước của chính dòng đó thì cảnh báo hiện kết quả gần nhất của vật tư này; phiếu vẫn Không đạt cho đến khi trình lại; nếu không còn dòng nào chưa đạt thì đến lệnh lưu sau, có xác nhận theo FR-043c (quyết định ủy quyền 27/12/2026). Quy tắc này có một giới hạn. Nếu một phiếu khác Đạt hoặc Đạt có ý kiến cho cùng hạng mục BOQ, mọi cảnh báo của hạng mục đó đều biến mất dù vật tư có thể khác nhau.
- **FR-043f** (Implemented, #751). Excel và Word xếp theo số phiếu, lần trình rồi số thứ tự dòng vật tư. Mỗi dòng vật tư của mỗi lần trình có đúng một hàng sổ dù gắn nhiều hạng mục BOQ. Giữ cách trình bày theo FR-043a.
  - Cột 1 (Số) ghi số phiếu kèm số thứ tự, ví dụ `MV-01/02`. Cột 2 (Công tác) ghi mã và tên vật tư, ví dụ `G02 – Gạch lát`. Nếu thiếu mã thì chỉ ghi tên.
  - Cột 3 (Ngày khởi công theo tiến độ hợp đồng) và cột 4 (Ngày trình nộp theo kế hoạch) lấy ngày trên dòng vật tư lúc trình. Cột 5 (Ngày trình nộp thực tế), cột 6 (Ngày yêu cầu xét duyệt) và cột 7 (Ngày xét duyệt thực tế) lấy ngày của lần trình. Cột 8 (Ghi chú) ghi ý kiến trả lời cho dòng vật tư.
  - Hai cột cuối ghi Lần trình và Trạng thái của dòng vật tư. Khi chờ trả lời, hàng sổ ghi Đã trình chủ đầu tư. Phiếu Nháp có một hàng sổ cho mỗi dòng vật tư, ghi trạng thái Nháp và hai ngày kế hoạch nếu có. Để trống lần trình, ngày thực tế, hạn trả lời và ý kiến. Bỏ qua phiếu Đã hủy.
- **FR-043g** (Implemented, #751). Mỗi phiếu cũ có một dòng vật tư số 1, kể cả phiếu Đã hủy. Mỗi lần trình cũ có một dòng vật tư số 1 lấy dữ liệu của chính lần trình đó. Giữ nguyên số phiếu, liên kết BOQ, trạng thái, lịch sử, tệp và quyền truy cập. Mã và ngày chưa biết vẫn để trống. Không suy mã vật tư từ mã hạng mục BOQ. Phiếu thiếu mã vẫn xem và xuất được.
  - Toàn bộ quá trình chuyển dữ liệu diễn ra trong một giao dịch. Sau khi thêm các dòng vật tư và chuyển liên kết, máy chủ đối chiếu số lượng và từng giá trị trước khi bỏ cột cũ. Nếu có sai lệch, lệnh `THROW` hủy toàn bộ giao dịch. Không thể quay về cấu trúc cũ nếu phiếu hiện tại hoặc lịch sử có nhiều dòng vật tư, mã vật tư, ghi chú hoặc số thứ tự dòng khác 1.
  - Khi xem tác động của việc xóa dự án, người dùng thấy mã phiếu thay cho tên vật tư.
- **FR-043h** (Implemented, #751 giai đoạn 4). API của phiếu MUST trả cho mỗi dòng vật tư dòng đó đã đạt hay chưa theo định nghĩa ở FR-043c; giao diện không tự so trường.
- **FR-043i** (Implemented, #751 giai đoạn 4). Mỗi tệp đính kèm của lần trình và mỗi bản xác nhận MUST thành một tài liệu Dự án trong cùng giao dịch trình hoặc ghi kết quả, danh mục Thi công và nghiệm thu (mặc định `05_ThiCong/03_ChatLuong_NghiemThu`), tên `{mã Dự án}_PH-06_{MV-nn}_L{lần trình}_{thứ tự tệp}_{tên tệp gốc}`, bản xác nhận dùng `XacNhan` thay thứ tự tệp; tên dài hơn 260 ký tự thì rút ngắn tên gốc, giữ tiền tố và đuôi tệp. Lỗi lưu tài liệu Dự án trả mã `MATERIAL_SAMPLE_FILING_FAILED` và không đổi phiếu. Chỉ người có `construction.material-samples.view` và phạm vi Dự án đọc được. Không xóa hay thay từ màn hình tài liệu; Drive ngắt không chặn trình hay ghi kết quả, tệp chờ trong hàng đợi và gửi lại được. Gửi lặp không tạo thêm tệp; cùng một chứng chỉ đính ở lần trình sau là chứng cứ riêng. Không tạo bù cho tệp tải trước ngày phát hành. Quy tắc đồng bộ ở `008-documents-drive` FR-023c. (Quyết định ủy quyền 28/12/2026.)
- **FR-043j** (Implemented, #751 giai đoạn 5). Người có `construction.material-samples.view` và xem được Dự án MUST tải được phiếu TC-M06 của mỗi lần trình ra Word để ký, kể cả Dự án đã đóng; Phiếu Nháp hoặc Không đạt còn tải được bản chưa trình của các dòng sẽ gửi, để trống ngày trình, hạn duyệt, nơi nhận và người đề nghị, Số/No ghi "(chưa trình)". Phiếu của một lần trình lấy dòng vật tư, nơi nhận, ngày trình, hạn duyệt và tên tệp từ bản chụp của lần trình đó; tên chủ đầu tư, công trình và người đề nghị lấy theo hồ sơ lúc tải, còn bản đã ký được lưu làm bản xác nhận. Phiếu gồm chủ đầu tư, công trình, tư vấn giám sát (để trống nếu chưa biết), nơi nhận, người đề nghị, ngày trình, hạn duyệt, Số/No `{mã PJ}/TC-M06/MV-nn` và lần trình, bảng STT (số dòng vật tư), Cấu kiện (tên và quy cách, kèm vị trí dùng), Mã vật tư, Nơi sản xuất (hãng và xuất xứ), Ghi chú, tên tệp đính kèm, mục Ý kiến khác và bốn hàng ký như biểu mẫu: đơn vị đề nghị, đại diện chủ đầu tư (hai hàng) và đại diện nhà thầu; nhãn hai thứ tiếng và câu đề nghị của biểu mẫu gốc (ô không có dữ liệu để trống để ghi tay), khổ A4 dọc; logo, đầu trang và chân trang như sổ TC-M05. Chủ đầu tư ký trên giấy; bản ký được tải lên làm bản xác nhận khi ghi kết quả. Hệ thống không lưu bản xuất. (Quyết định ủy quyền 28/12/2026.)
- **FR-044** (Implemented): Hồ sơ QA/QC MUST có các trạng thái Nháp, Chờ CHT kiểm tra, Chờ Phòng CM, Đạt nội bộ, Chờ chủ đầu tư, chủ đầu tư đã nghiệm thu. Người lập (KS QA/QC hoặc CHT) gửi từ Nháp. Server MUST chỉ nhận mỗi bước từ đúng trạng thái trước và từ chối bước nhảy.
- **FR-045** (Implemented): CHT của dự án là người quản lý công trường của baseline tiến độ mới nhất do Phòng CM lập, đọc tại thời điểm làm (cùng cách `003-design` và tiến độ thi công đang dùng). Dự án chưa có baseline thì hệ thống chưa cho gửi hồ sơ và nói rõ cần Phòng CM phân công CHT trước. Chỉ người này kiểm tra, ghi ngày mời và ghi kết quả chủ đầu tư của dự án.
- **FR-046** (Implemented): Người lập MUST NOT tự kiểm tra hoặc tự duyệt hồ sơ của mình, và người đã kiểm tra hồ sơ ở vòng này MUST NOT duyệt tiếp ở Phòng CM. CHT lập hồ sơ thì khi gửi, hồ sơ đi thẳng tới Phòng CM. Server MUST thi hành, giữ nguyên quy tắc tách người lập và người duyệt của FR-001.
- **FR-047** (Implemented): Trả lại ở mọi bước MUST có lý do. CHT trả lại thì hồ sơ về Nháp. Phòng CM trả lại thì hồ sơ về Chờ CHT kiểm tra, trừ hồ sơ vòng này không qua bước CHT (do chính CHT lập) thì về Nháp; bước về được quyết theo lịch sử của hồ sơ, không theo CHT hiện tại. Lý do, người và thời điểm MUST nằm trong lịch sử của hồ sơ.
- **FR-048** (Implemented): Ghi ngày mời chủ đầu tư hoặc tư vấn giám sát MUST chỉ làm được ở hồ sơ Đạt nội bộ. Ngày không trước ngày Đạt nội bộ và không sau hôm nay (múi giờ cài đặt). Sau khi ghi, hồ sơ chuyển Chờ chủ đầu tư.
- **FR-049** (Implemented): Ghi kết quả chủ đầu tư MUST có ngày (không trước ngày mời, không sau hôm nay). Chủ đầu tư đạt MUST kèm bản scan biên bản đã ký, chọn từ tài liệu dự án đang hoạt động của cùng dự án; thiếu bản scan thì từ chối. Chủ đầu tư không đạt MUST có lý do và đưa hồ sơ về Nháp để đi lại từ đầu, lịch sử giữ kết quả lần trước. Chủ đầu tư đạt khóa hồ sơ: không sửa. Hồ sơ đã nghiệm thu hoặc đã từng gửi duyệt, kể cả khi đã về Nháp, không xóa thẳng được; chỉ lưu trữ, cần quyền duyệt, rồi xóa vĩnh viễn (FR-076 đến FR-080).
- **FR-050** (Implemented): Hồ sơ đã được Phòng CM duyệt trước khi có quy trình này MUST thành Đạt nội bộ và vẫn là bằng chứng hợp lệ ở mọi nơi đang đọc hồ sơ đã duyệt (tiến độ, KPI, tổng hợp CM). Hồ sơ đang chờ Phòng CM giữ nguyên bước. Hồ sơ bị Phòng CM từ chối trước đây thành Nháp, lý do cũ vào lịch sử. Người đến lượt MUST thấy hồ sơ ở tab Chờ tôi duyệt. Mọi lỗi nghiệp vụ trả mã ổn định, trường liên quan và thông điệp có bản dịch bốn ngôn ngữ.
- **FR-051** (Implemented): Mỗi dự án MUST có tối đa một kế hoạch cho mỗi tuần. Tuần bắt đầu Thứ Hai theo múi giờ cài đặt. Mỗi kế hoạch bao quát 14 ngày. Người có `construction.rolling-plans.manage` trong phạm vi dự án MUST chỉ lập kế hoạch cho tuần hiện tại và sửa theo trạng thái của kế hoạch. Dự án cần có tiến độ CM đã công bố. Kế hoạch giữ phiên bản tiến độ CM dùng lúc lập.
  - **Implemented, #958 (FR-088).** Quyền `construction.rolling-plans.manage` trong phạm vi dự án thay điều kiện theo vai trò khi lập và sửa. Giữ các điều kiện về tuần và tiến độ CM đã công bố.
- **FR-052** (Implemented): Khi lập, hệ thống MUST điền sẵn các công việc của tiến độ CM đã công bố có ngày nằm trong 14 ngày của kế hoạch, và các dòng của kế hoạch tuần trước chưa xong. Dòng kế hoạch MUST tham chiếu công việc thi công đã có, không tạo bảng công việc thứ hai và không sao chép công việc.
- **FR-053** (Implemented): Mỗi dòng MUST có người phụ trách (tài khoản đang hoạt động xem được Dự án, cùng quy tắc giao việc thi công: thành viên đội Dự án hoặc vai xem tất cả), % dự kiến cuối tuần thứ nhất, % dự kiến cuối tuần thứ hai (từ 0 đến 100) và vướng mắc (không bắt buộc).
- **FR-054** (Implemented): Độ lệch MUST bằng % thực tế trừ % dự kiến cuối tuần thứ nhất, tính bằng điểm phần trăm. % thực tế MUST đọc từ tiến độ BCH (FR-005), không nhập lại. Công việc chưa có báo cáo thực tế MUST hiện chưa có dữ liệu, không tính 0% và không bị coi là chậm; báo cáo thực tế là báo cáo của người quản lý công trường của tiến độ CM đã công bố, như `CaptureAsync` của tiến độ thi công. Dòng của công việc đã hủy MUST hiện công việc đã hủy và không bị coi là chậm. Khi kế hoạch chuyển sang chỉ xem (FR-056), hệ thống MUST lưu % thực tế của từng dòng vào lúc đó, và độ lệch của tuần đó dùng số đã lưu, không đổi về sau (quyết định chủ sở hữu 2026-12-09).
- **FR-055** (Implemented): Dòng chậm MUST có nguyên nhân trước khi lập kế hoạch tuần sau; server MUST từ chối lập khi còn dòng chậm thiếu nguyên nhân. Dòng chậm là dòng có độ lệch âm lớn hơn ngưỡng `SiteSettings.CmScheduleDelayThresholdPercent` (mặc định 5 điểm, ADMIN đổi được), cùng ngưỡng với cảnh báo đỏ ở FR-005 (quyết định chủ sở hữu 2026-12-09). Khi kế hoạch đóng, hệ thống MUST lưu cả ngưỡng đã dùng, để ADMIN đổi ngưỡng về sau không làm tuần cũ thành chậm lại. Trong tuần, server MUST từ chối bỏ khỏi kế hoạch một dòng đang chậm hoặc đã có lịch sử thay đổi theo FR-059 (`ROLLING_PLAN_LINE_LOCKED`), để không né được quy tắc nguyên nhân bằng cách xóa dòng hay xóa dấu vết sửa (quyết định chủ sở hữu 2026-12-09).
- **FR-056** (Implemented): Từ Thứ Hai của tuần kế tiếp, kế hoạch tuần cũ MUST chỉ xem; server MUST từ chối sửa. Kế hoạch MUST NOT đổi ngày, tỷ trọng hay % của tiến độ gốc và của công việc thi công; đổi tiến độ gốc vẫn theo FR-004. Riêng nguyên nhân của dòng chậm MUST vẫn ghi bổ sung được sau khi sang tuần mới, cho đến khi có kế hoạch của tuần sau (quyết định chủ sở hữu 2026-12-09). Mỗi lần ghi nguyên nhân MUST lưu người ghi và thời điểm, và giữ lịch sử theo FR-059.
- **FR-057** (Implemented): Đọc kế hoạch MUST có `construction.rolling-plans.view` và cùng phạm vi dự án với tiến độ thi công. Máy chủ từ chối người ngoài phạm vi. Quản trị hệ thống có quyền theo cơ chế chung, ghi nhận như FR-036.
  - **Implemented, #958 (FR-088).** Người có `construction.rolling-plans.view` và quyền xem dự án MUST được xem kế hoạch. Máy chủ MUST từ chối người thiếu một trong hai quyền.
- **FR-064** (Implemented): Phiếu gia hạn gồm công việc bị ảnh hưởng, số ngày xin thêm (số nguyên 1 đến 365, ngày lịch), nguyên nhân (chủ đầu tư thay đổi, thời tiết, thiết kế, vật tư, thầu phụ, khác), giải trình ít nhất 10 ký tự (không tính khoảng trắng đầu và cuối) và tài liệu chứng minh lấy từ Tài liệu dự án. Người có quyền `construction.schedule-extensions.create` lập và sửa phiếu Nháp hoặc Bị trả lại của chính mình. Server MUST từ chối công việc ngoài Dự án hoặc đã hủy, tài liệu không thuộc Dự án và nguyên nhân ngoài danh sách. Tệp đang là bằng chứng của một phiếu, ở bất kỳ trạng thái nào, MUST NOT bị xóa hay thay thế. Người lập chỉ đính kèm được tài liệu Dự án mà chính họ được quyền xem; server MUST từ chối tài liệu khác, vì người đọc phiếu tải được tệp đính kèm.
- **FR-065** (Implemented): Người lập gửi phiếu cho PM của Dự án (`ProjectManagerUserId` đang hoạt động), người này MUST giữ quyền `construction.schedule-extensions.approve`. Khi Dự án không có PM, hoặc PM chưa có quyền, server MUST chặn gửi và nêu quyền ADMIN cần cấp. PM của Dự án khác, và chính người lập, MUST bị server từ chối khi duyệt. PM thấy phiếu ở tab Chờ tôi duyệt và nhận thông báo (quyết định chủ sở hữu 2026-12-13: người duyệt là PM của Dự án giữ quyền duyệt, không chọn người khác). Khi gửi, server MUST kiểm lại công việc chưa hủy và tài liệu còn hiệu lực. Đổi PM khi phiếu đang chờ thì PM hiện tại duyệt. Người được PM ủy quyền (`approval.delegations`, loại Phiếu gia hạn tiến độ) duyệt thay PM, trừ khi chính họ lập phiếu. Phiếu của Dự án đã đóng rời khỏi hàng chờ duyệt.
- **FR-066** (Implemented): PM duyệt, hoặc trả lại kèm lý do ít nhất 3 ký tự. Phiếu bị trả lại về người lập, sửa rồi gửi lại. Người lập nhận thông báo kết quả. Server MUST từ chối duyệt khi công việc đã hủy sau lúc gửi; PM vẫn trả lại được. Người duyệt, kể cả người duyệt thay không thuộc Dự án, MUST xem và tải được tài liệu chứng minh ngay trên phiếu; họ chỉ đọc được tệp của phiếu đó.
- **FR-067** (Implemented): Phiếu đã duyệt MUST NOT đổi ngày công việc hay tiến độ gốc. Khi Phòng CM lập phiên bản tiến độ CM mới, biểu mẫu cho chọn một phiếu đã duyệt của Dự án làm lý do; server MUST từ chối phiếu chưa duyệt hoặc của Dự án khác.
- **FR-068** (Implemented): Ngày mới (ngày kết thúc công việc cộng số ngày xin thêm) MUST được so với ngày kết thúc muộn nhất của hợp đồng đầu vào đã ký. Vượt thì phiếu hiện cảnh báo cần phụ lục hợp đồng; cảnh báo không chặn duyệt.
- **FR-069** (Implemented): Mỗi công việc công trường MUST có mức ưu tiên Thấp, Trung bình, Cao hoặc Khẩn cấp, mặc định Trung bình (kể cả công việc đã có). Người giữ quyền `construction.tasks.manage` và người phụ trách công việc (người có quyền xem) MUST đổi nhanh được khi công việc chưa hoàn thành và chưa hủy (người quản lý vẫn sửa được trong hộp Sửa); server MUST từ chối người khác. Mỗi lần đổi mức theo spec 001 FR-051 (lý do bắt buộc, không duyệt, có lịch sử). Trang công việc công trường MUST hiện mức và lọc được theo mức.
- **FR-058** (Implemented): Server MUST từ chối lưu trữ công việc thi công đang có trong dòng của một kế hoạch cuốn chiếu (FR-078) và nêu kế hoạch nào đang dùng, để số chốt và nguyên nhân không mất (quyết định chủ sở hữu 2026-12-09). Công việc vẫn hủy được. Xóa cả Dự án xóa kế hoạch cùng Dự án, và bước xem tác động khi xóa MUST liệt kê nhóm này.
- **FR-059** (Implemented): Server MUST ghi lịch sử mỗi lần, sau lần lưu đầu của kế hoạch, đổi % dự kiến tuần 1, % dự kiến tuần 2 hoặc nguyên nhân chậm của một dòng: trường đổi, giá trị cũ, giá trị mới, người đổi và thời điểm. Lịch sử không sửa được và hiện dưới dòng, kể cả trong trình soạn, mới nhất trước, cho mọi người xem được kế hoạch. Sửa % dự kiến trong tuần vẫn được phép, nhưng không xóa được dấu vết (quyết định chủ sở hữu 2026-12-09). Máy chủ MUST tự chọn tuần hiện tại theo múi giờ cài đặt khi giao diện không gửi tuần.
- **FR-060** (Implemented): Xem trước email, gửi duyệt và rút lại baseline MUST do người có quyền `construction.cm-preparation.manage` làm được, không chỉ người lập. Người lập và người gửi MUST NOT là PM duyệt (`independentReview`). Cập nhật 12/12/2026.
- **FR-061** (Implemented): Người có quyền quản lý mẫu QA/QC MUST thêm được mẫu mới, tạo phiên bản mới từ một mẫu có sẵn (mã mẫu giữ nguyên, nội dung và tên sửa được, phiên bản là số lớn nhất cộng 1, ở trạng thái Nháp cho tới khi phát hành) và xóa được một phiên bản Nháp. Phiên bản đã phát hành MUST NOT bị xóa hay sửa tại chỗ vì hồ sơ QA/QC đã ghim nó; server MUST từ chối xóa phiên bản đã phát hành. Xóa dùng danh sách ảnh hưởng, mã xác nhận và mã kế hoạch như các bản ghi thi công khác. Khởi động lại hệ thống MUST NOT đổi hay nhân đôi mẫu NICON đã thêm (issue #520).
- **FR-071** (Implemented; issue #756, quyết định ủy quyền 23/12/2026): Khi một mẫu QA/QC có nhiều phiên bản đã phát hành, chỉ phiên bản đã phát hành có số lớn nhất là bản đang hiệu lực; các phiên bản trước tự hết hiệu lực. Hồ sơ QA/QC mới MUST dùng bản đang hiệu lực; server MUST từ chối bản hết hiệu lực và nêu phiên bản cần dùng. Bản nháp MUST NOT làm bản đang hiệu lực hết hiệu lực. Hồ sơ đã lập MUST giữ đúng phiên bản đã ghim và vẫn sửa, trình, duyệt được theo phiên bản đó; đổi sang mẫu khác thì phải chọn bản đang hiệu lực.

### Ban chỉ huy công trường (#958)

Nguồn góp ý cho FR-083 đến FR-098. [Phản hồi NICON ngày 30/12/2026](../../docs/Nicon/MoMs/2026-12-30/Phan_hoi_web_Nicon_30-12-2026.md), [bảng Điều chỉnh web NICON V2](../../docs/Nicon/MoMs/2026-12-30/%C4%90I%E1%BB%80U_CH%E1%BB%88NH_WEB_NICON%20V2.xlsx) (ô C21, C22, E22, C23 và ảnh B21, B23), [Phiếu mẫu](../../docs/Nicon/MoMs/2026-12-30/Mau_phieu_yeu_cau_vat_tu.xlsx) (trang tính đầu) và [Quy trình QT-05](../../docs/Nicon/MoMs/2026-11-19/Bo_quy_trinh_quan_ly_cong_viec_NICON.md). Các quyết định chốt ngày 02/01/2027.

- **FR-083** (Implemented, #958). Menu Ban chỉ huy công trường còn năm mục

  - Nhóm Ban chỉ huy công trường MUST có trang Tổng quan đã giao ở #952 và đúng năm mục, theo thứ tự trong bảng. Các mục menu riêng cho Hồ sơ QA/QC, QS công trường, Phát sinh, Gia hạn tiến độ, RFI, Sổ shop drawing và Trình duyệt mẫu vật tư MUST được bỏ. Các màn hình đó thành tab.

  | Mục | Tab, theo thứ tự |
  | --- | --- |
  | Vận hành công trường | Xem FR-086 |
  | Tiến độ | Kế hoạch tiến độ, Kiểm soát tiến độ, Gia hạn tiến độ |
  | Khối lượng và Chi phí | QS công trường, Phát sinh |
  | Chất lượng (QA/QC) | Hồ sơ QA/QC, Danh mục lỗi, Nghiệm thu, Trình duyệt mẫu vật tư, Shop drawing, RFI |
  | An toàn | Kế hoạch an toàn, Vi phạm an toàn |

  - Đợt 1 mở Vi phạm an toàn. Kế hoạch an toàn thuộc phần còn lại của FR-084.
  - Mục chỉ hiện khi người dùng mở được ít nhất một tab. Bấm mục MUST mở tab đầu tiên họ có quyền. Tab không có quyền MUST NOT hiện.
  - Hai tab tiến độ giữ điều kiện ẩn hiện nay với người đã thấy chúng ở nhóm Phòng CM, để không có hai lối vào cùng màn hình.
  - Mọi địa chỉ cũ, liên kết trong thông báo và ô việc ở trang chủ MUST mở đúng màn hình và đúng hồ sơ như trước. `bch/qa-qc?tab=hse` MUST chuyển sang mục An toàn và giữ nguyên các tham số còn lại.
  - Góp ý NICON. Phản hồi dòng 72. Ảnh image3 gạch bảy mục cũ và ghi năm mục mới.
  - Tham khảo.
    - [Procore for Government](https://en-gb.support.procore.com/products/online/procore-for-government): nhóm Project Management gom Drawings, RFIs, Submittals, Inspections, Snag List, Site Diary và Photos.
  - Quyết định. Theo. Người ở công trường tìm theo loại việc nhanh hơn tìm trong mười mục ngang hàng, và các màn hình đã có sẵn nên chỉ đổi lối vào.
  - Quyền. Không đổi. Mỗi tab dùng đúng quyền xem hiện nay của màn hình đó.
  - Dữ liệu. Không đổi.

- **FR-084** (Implemented, #958). Tổng quan và Chi tiết của từng mục

  - Khi chưa chọn dự án, mỗi tab MUST hiện danh sách của mọi dự án người dùng được xem. Đây là phần Tổng quan của mục. Khi đã chọn dự án, tab MUST hiện phần Chi tiết của dự án đó, có lối quay lại danh sách.
  - Phần Chi tiết MUST cho thấy rõ phần kế hoạch và phần kiểm soát, lấy từ bản ghi đã có:

  | Mục | Kế hoạch công việc | Kiểm soát |
  | --- | --- | --- |
  | Tiến độ | Kế hoạch tiến độ | Kiểm soát tiến độ, Gia hạn tiến độ |
  | Khối lượng và Chi phí | Kế hoạch khối lượng của QS | Đợt QS, Phát sinh |
  | Chất lượng (QA/QC) | Mẫu nghiệm thu bắt buộc (FR-024) | Hồ sơ QA/QC, lỗi, nghiệm thu, mẫu vật tư, shop drawing, RFI |
  | An toàn | Tài liệu kế hoạch an toàn của bước chuẩn bị | Vi phạm an toàn |

  - Tab Kế hoạch an toàn ở Ban chỉ huy MUST chỉ xem: tên tài liệu, trạng thái duyệt và nút mở tệp. Khi chưa có tài liệu, màn hình MUST nói Phòng CM cần tải kế hoạch an toàn ở bước chuẩn bị.
  - Góp ý NICON. Phản hồi dòng 73. Ảnh image3 ghi "Từng tab đều như nhau: 1. Tổng quan, 2. Chi tiết".
  - Tham khảo. Procore for Government ở FR-083. Không có trang nào tả riêng cách chia Kế hoạch và Kiểm soát, nên phần ghép trong bảng là lựa chọn của quyết định này.
  - Quyết định. Điều chỉnh. Giữ cách chia của NICON, không tạo thêm trang Tổng quan hay một loại kế hoạch mới cho từng mục, vì một số liệu nhập ở hai nơi sẽ lệch nhau.
  - Quyền. `construction.hse.view` để xem và mở tài liệu kế hoạch an toàn của dự án mình được xem. Các tab khác không đổi.
  - Dữ liệu. API chỉ đọc cho sơ đồ tổ chức và kế hoạch an toàn lấy bản chuẩn bị có số phiên bản cao nhất trong các bản đã công bố. Khi có Nháp mới, BCH vẫn thấy bản đã công bố gần nhất. Nếu chỉ có Nháp hoặc bản đã công bố thiếu tệp, hiện hướng dẫn bổ sung và ẩn nút mở. Giữ quyền riêng của từng mục.

- **FR-085** (Implemented, #958). RFI nằm trong Chất lượng (QA/QC)

  - RFI MUST là tab cuối của mục Chất lượng (QA/QC), cạnh Shop drawing. Người nhận câu hỏi vẫn vào hàng chờ trả lời RFI bằng liên kết hiện nay.
  - Góp ý NICON. Phản hồi dòng 109 nêu RFI chưa có chỗ. Ảnh image3 gạch RFI khỏi menu cũ mà không ghi chỗ mới. Quy trình dòng 213 xếp shop drawing, mẫu vật tư và RFI vào cùng bước 4.
  - Tham khảo. Procore for Government ở FR-083 xếp RFIs cạnh Drawings và Submittals.
  - Quyết định. RFI ở Chất lượng. Câu hỏi thường phát sinh từ bản vẽ hoặc vật tư đang trình duyệt, nên người dùng cần ba loại hồ sơ này cạnh nhau.
  - Quyền. `construction.rfis.view`, `construction.rfis.create`, không đổi.
  - Dữ liệu. Không đổi.

- **FR-086** (Implemented, #958). Thứ tự tab của Vận hành công trường

  - Tab MUST theo thứ tự: Tổ chức công trường, Kế hoạch công việc, Nhật ký và Báo cáo, Đề xuất nguồn lực, Đề nghị thanh toán.
  - `?tab=rollingPlan`, `?tab=diary` và `?tab=resources` MUST vẫn mở đúng tab. Không có `tab` thì mở tab đầu tiên người dùng có quyền.
  - Góp ý NICON. Phản hồi dòng 74. Ô C21. Ảnh image3.
  - Tham khảo. Không cần nguồn ngoài, đây là thứ tự hiển thị.
  - Quyết định. Theo thứ tự NICON đề xuất để người dùng mở thông tin đội công trường trước, rồi đến các việc cần lập và theo dõi mỗi ngày.
  - Quyền và dữ liệu. Không đổi, trừ tab mới ở FR-087 và FR-092.

- **FR-087** (Implemented, #958). Tổ chức công trường gồm sơ đồ và danh bạ dự án

  - Tab MUST chỉ xem và có hai phần:
    - Sơ đồ tổ chức: tài liệu sơ đồ Ban chỉ huy ở bước chuẩn bị của Phòng CM, kèm nút mở tệp.
    - Danh bạ: thành viên đang hoạt động của dự án, gồm họ tên, vai trò trong dự án, chức vụ, người quản lý trực tiếp, email và số điện thoại. Trên điện thoại, bấm số MUST gọi được.
  - Chỉ người mở được dự án mới thấy danh bạ. Các ô chọn người ở mọi nơi khác MUST vẫn không hiện số điện thoại.
  - Thêm hoặc đổi thành viên vẫn làm ở phần đội dự án. Khi thiếu sơ đồ hoặc chưa có thành viên, màn hình MUST nói nơi cần bổ sung.
  - Góp ý NICON. Phản hồi dòng 74. Quy trình dòng 210 (BB-03, sơ đồ tổ chức).
  - Tham khảo.
    - [Procore, Directory](https://v2.support.procore.com/product-manuals/directory-project): danh bạ dự án giữ thông tin liên hệ của thành viên và nhà cung cấp, gọi hoặc nhắn được từ điện thoại.
  - Quyết định. Điều chỉnh. Danh bạ lấy từ đội dự án đang có. Không làm công cụ vẽ sơ đồ, vì cột người quản lý trực tiếp đã cho biết ai báo cáo ai và tệp sơ đồ đã được duyệt ở bước chuẩn bị. Danh bạ nhà cung cấp vẫn ở phân hệ Cung ứng.
  - Quyền. `operations.projects.view` và quyền xem dự án đó.
  - Dữ liệu. Không đổi bảng. API đội dự án trả thêm số điện thoại. Sơ đồ dùng phiên bản chuẩn bị theo FR-084.

- **FR-088** (Implemented, #958). Kế hoạch công việc là kế hoạch cuốn chiếu 2 tuần

  - Tab "Kế hoạch 2 tuần" MUST đổi tên thành "Kế hoạch công việc" và giữ nguyên quy tắc FR-051 đến FR-060.
  - Người có `construction.rolling-plans.manage` tạo và sửa được. Người chỉ có `construction.rolling-plans.view` MUST chỉ xem. Áp dụng FR-051 và FR-057.
  - QS công trường MUST được cấp `construction.rolling-plans.view` một lần. ADMIN thu lại thì hệ thống MUST NOT cấp lại.
  - Góp ý NICON. Phản hồi dòng 74. Ảnh image3 ghi "Được lập bởi site manager (ai có trách nhiệm thì được tạo, ai k có thì được xem)". Quy trình dòng 214 giao bước này cho cả Chỉ huy trưởng và kỹ sư hiện trường.
  - Tham khảo.
    - [Procore, Create a Lookahead Schedule](https://v2.support.procore.com/product-manuals/schedule-project/tutorials/create-a-lookahead-schedule): kế hoạch nhìn trước lấy công việc từ tiến độ tổng theo ngày bắt đầu và thời lượng đã chọn.
  - Quyết định. Theo, tính bằng quyền. Kỹ sư hiện trường vẫn có quyền lập mặc định vì họ nắm việc hằng ngày. ADMIN thu quyền này nếu chỉ muốn Chỉ huy trưởng lập.
  - Quyền. Dùng hai mã quyền trên.
  - Dữ liệu. Cấp quyền xem cho QS đang có bằng migration dữ liệu theo mẫu `20261230151633_GrantConstructionHeadTaskRights`. Seed chỉ cấp mặc định lúc khởi tạo vai trò QS. Với FR-051 và FR-057, cập nhật văn bản và kiểm thử quyền, phạm vi và tuần. API giữ các điều kiện đang áp dụng.

- **FR-089** (Implemented, #958). Ảnh trong nhật ký công trường

  - Người có `construction.diary.manage` MUST thêm và bỏ được ảnh JPG, PNG khi nhật ký còn Nháp. Nhật ký Đã gửi và Đã xác nhận MUST chỉ xem ảnh. Muốn sửa thì mở lại theo quy tắc hiện có.
  - Mỗi ảnh có chú thích và công việc thi công liên quan, cả hai không bắt buộc. Công việc MUST thuộc cùng dự án.
  - Giới hạn dung lượng mỗi ảnh dùng cài đặt tài liệu dự án của ADMIN. Từng ảnh gửi riêng: ảnh lỗi MUST thử lại được mà không mất ảnh đã gửi hoặc nội dung đã nhập.
  - Ảnh MUST được mở qua API có kiểm quyền nhật ký và phạm vi dự án. Xóa vĩnh viễn nhật ký MUST dọn ảnh qua dịch vụ tài liệu và nêu số ảnh trong phần xem ảnh hưởng.
  - Góp ý NICON. Phản hồi dòng 75 (tải ảnh lên nhật ký).
  - Tham khảo.
    - [Procore, Upload Photos to the Daily Log](https://support.procore.com/products/online/user-guide/project-level/daily-log/tutorials/upload-photos-to-the-daily-log): nhật ký ngày có mục Photos để lưu ảnh tiến độ của ngày đó, kèm vị trí và hạng mục nghề.
    - [Procore, Approve or Reject Daily Log Entries](https://v2.support.procore.com/product-manuals/daily-log-project/tutorials/approve-or-reject-daily-log-entries): người gửi chỉ sửa, xóa được mục của mình cho tới khi mục đó được duyệt.
  - Quyết định. Theo phần tải ảnh. Hiện nhật ký chưa nhận ảnh.
  - Quyền. `construction.diary.view` để xem, `construction.diary.manage` để sửa.
  - Dữ liệu. Thêm bảng ảnh nhật ký, trỏ tới tài liệu dự án, nhật ký và công việc thi công. Chú thích tối đa 500 ký tự. Chặn xóa tài liệu dự án còn liên kết ảnh nhật ký, kể cả ảnh của nhật ký đã lưu trữ.

- **FR-090** (Implemented, #958). Báo cáo ngày, tuần, tháng

  - Tab Nhật ký và Báo cáo MUST cho chọn Ngày, Tuần hoặc Tháng. Ngày là nhật ký hiện có. Tuần (Thứ Hai đến Chủ nhật) và Tháng là báo cáo hệ thống tính khi mở.
  - Báo cáo tuần và tháng MUST chỉ lấy nhật ký Đã xác nhận và chưa lưu trữ. Đầu báo cáo MUST ghi số ngày có nhật ký Đã xác nhận, số ngày chưa xác nhận và số ngày không có nhật ký.
  - Nội dung gồm: % kế hoạch và % thực tế ở ngày cuối kỳ, công việc đã làm, nhân lực theo ngày, máy, vật tư nhận, sự cố và ảnh. Số % chỉ hiện với người xem được tiến độ.
  - Ngày thiếu nhật ký MUST hiện "Chưa có nhật ký" và MUST NOT tính là 0 người. Ngày sau hôm nay MUST NOT bị đếm là thiếu.
  - Báo cáo in được từ trình duyệt. Hệ thống MUST NOT lưu báo cáo thành hồ sơ phải duyệt.
  - Góp ý NICON. Phản hồi dòng 74. Ảnh image3 ghi "tóm tắt công việc 1 ngày/báo cáo tuần/tháng". Biểu mẫu TC-M07 và TC-M08.
  - Tham khảo.
    - [Procore, Export a Daily Log as PDF](https://support.procore.com/products/online/user-guide/project-level/daily-log/tutorials/export-a-daily-log-as-pdf): xuất một ngày hoặc một khoảng ngày từ chính nhật ký.
  - Quyết định. Theo, tính từ nhật ký. Bắt Chỉ huy trưởng viết lại báo cáo tuần sẽ tạo số liệu thứ hai. Các phần tài chính và quan hệ với chủ đầu tư của TC-M07 không đưa vào, vì nhật ký không có dữ liệu này.
  - Quyền. `construction.diary.view`. Phần % cần thêm `construction.tasks.view`.
  - Dữ liệu. Không đổi bảng.

- **FR-091** (Implemented, #958). Ước tính tiến độ từ ảnh có nhãn "Sẽ ra mắt"

  - Màn hình nhật ký MUST có dòng "Ước tính tiến độ từ ảnh bằng AI" kèm nhãn "Sẽ ra mắt", đủ bốn ngôn ngữ.
  - Dòng này MUST NOT bấm được, MUST NOT gửi ảnh hay dữ liệu đi đâu và MUST NOT hiện con số giả.
  - Góp ý NICON. "Nhật ký: tải ảnh lên thì AI ước tính phần trăm tiến độ đã làm" (phản hồi 30/12/2026).
  - Tham khảo. Quyết định của người dùng ngày 02/01/2027 cho [#958](https://github.com/daonguyen1610/Nihome31042025/issues/958). Phạm vi chỉ là nhãn trên màn hình nên không cần nguồn về cách phân tích ảnh.
  - Quyết định. Hiện nhãn "Sẽ ra mắt" để báo trước tính năng. Việc ước tính từ ảnh thuộc lần triển khai sau.
  - Quyền và dữ liệu. Dùng quyền xem nhật ký. Mục này chỉ đọc văn bản từ bộ dịch.

- **FR-092** (Implemented, #958). Đề nghị thanh toán từ công trường

  - Tab MUST liệt kê đề nghị thanh toán của các hợp đồng mua vào thuộc dự án: mã, hợp đồng, nhà cung cấp, đợt QS, số tiền, kế toán phụ trách, trạng thái và lý do trả lại. Chi tiết mở trong hộp thoại.
  - Người có quyền mới `finance.payments.request` MUST tạo được đề nghị Nháp, sửa Nháp do mình tạo và gửi kế toán kiểm tra:
    - Hợp đồng khác loại Cung cấp MUST chọn một đợt QS đầu vào đã duyệt và còn hiệu lực. Trường hợp không gắn QS theo `007-finance` FR-052 vẫn do kế toán lập.
    - Hợp đồng Cung cấp không cần QS, như hiện nay.
    - Người lập MUST chọn kế toán phụ trách từ danh sách. Hệ thống để trống ô chọn ban đầu. Người lập MUST NOT chọn chính mình. Kế toán phải có quyền vào dự án, `finance.payments.be-accountant` và `finance.payments.manage`. Máy chủ kiểm tra lại khi lưu và khi gửi.
    - Số hóa đơn, ngày hóa đơn, ngày nhận và số tiền theo đúng kiểm tra hiện có của `007-finance`.
    - Người lập MUST lưu được Nháp chưa có chứng từ. Khi gửi, đề nghị MUST có ít nhất một chứng từ tải qua API. Chỉ người lập có quyền lập được tải lên hoặc bỏ chứng từ khỏi Nháp của mình. Khi bỏ, máy chủ MUST kiểm phiên bản của đề nghị.
    - Tệp thuộc nhóm Tài chính của dự án. Trong phạm vi dự án, người lập còn quyền lập, kế toán phụ trách còn quyền làm kế toán và người có `finance.payments.view` MUST mở được chứng từ qua API kiểm quyền. Màn hình Finance và lịch sử các bản sửa MUST dùng cùng API cho tệp tải lên. Quyền mở thư mục Tài chính của dự án không tự cấp quyền mở chứng từ.
  - Kế toán kiểm tra, duyệt trong đợt chi tuần, ghi đã chi và đảo khoản chi theo luồng hiện có. API các bước đó giữ quyền Finance tương ứng.
  - Khi bị từ chối, tab MUST hiện bước “Chờ kế toán tạo bản sửa” và lý do. Kế toán có quyền `finance.payments.manage` dùng thao tác tạo bản sửa hiện có của Finance. Đề nghị trở về Nháp và giữ người lập ban đầu để người đó sửa, gửi lại.
  - Khi dự án chưa có đợt QS đủ điều kiện, tab MUST nói rõ đợt nào đang chờ duyệt và ở bước nào.
  - Góp ý NICON. Phản hồi dòng 74. Ô C21. Ảnh image3. Quy trình dòng 220: QS duyệt khối lượng thầu phụ rồi chuyển Kế toán. TC-M29 tính lũy kế đến kỳ trước, kỳ này và số đề nghị.
  - Tham khảo.
    - [Procore, Create a Subcontractor Invoice on Behalf of an Invoice Contact](https://support.procore.com/products/online/user-guide/project-level/invoicing/tutorials/create-an-invoice-on-behalf-of-an-invoice-contact): đội dự án nhập hóa đơn thay thầu phụ trên hợp đồng đã duyệt, rồi hóa đơn qua bước xem xét.
    - [Procore, Invoicing permissions](https://v2.support.procore.com/product-manuals/invoicing-project/permissions): quyền trên hóa đơn đi theo quyền trên hợp đồng của dự án.
  - Quyết định. Theo, kèm quyền riêng. Cấp `finance.payments.manage` cho công trường sẽ mở luôn phần việc của kế toán.
  - Quyền. Thêm `finance.payments.request`, nhãn "Lập đề nghị thanh toán từ công trường", cấp mặc định một lần cho QS công trường và Chỉ huy trưởng. Trong phạm vi dự án, người có quyền lập xem được đề nghị của mình. Người có `finance.payments.view` xem được các đề nghị thuộc hợp đồng trong phạm vi họ được phép đọc.
  - Dữ liệu. Thêm FK `ProjectDocumentId` cho phép trống trên `payment_request_attachments`, dùng `Restrict`. Chỉ API tải tệp ghi FK. Máy chủ từ chối ID tài liệu, đường dẫn nội bộ hoặc đường dẫn API chứng từ do người dùng nhập. Chặn xóa tài liệu còn làm chứng từ trong đề nghị hoặc lịch sử. Xem [Thanh toán đầu vào](../007-finance/spec.md#functional-requirements), FR-012 và FR-052.

- **FR-093** (Implemented, #958). Tổng quan đề xuất nguồn lực của mọi dự án

  - Khi chưa chọn dự án, tab MUST hiện đề xuất của mọi dự án người dùng được xem: mã, dự án, loại, số dòng, ngày cần, trạng thái, người mua phụ trách. Danh sách lọc được theo dự án, loại và trạng thái, sắp theo ngày cần gần nhất trước.
  - Đề xuất quá ngày cần mà chưa nhận đủ MUST có nhãn "Quá ngày cần" bằng chữ. Nhãn MUST NOT hiện với đề xuất đã hủy, bị từ chối hoặc đã lưu trữ.
  - Trên danh sách có số đếm theo trạng thái. Bấm vào số MUST ra đúng số dòng đó.
  - Góp ý NICON. Phản hồi dòng 76. Ô C22.
  - Tham khảo.
    - [Procore, Create materials requirements](https://v2.support.procore.com/en-gb/product-manuals/materials-project/tutorials/create-materials-requirements): yêu cầu vật tư có ngày cần ở công trường.
  - Quyết định. Theo. Danh sách nhiều dự án đã có, thiếu loại, ngày cần và nhãn quá hạn.
  - Quyền. `construction.resource-request.view`.
  - Dữ liệu. Không đổi bảng. API danh sách trả thêm các cột trên.

- **FR-094** (Implemented, #958). Đề xuất mẫu vật tư dùng phiếu trình mẫu đang có

  - Nút tạo đề xuất MUST có bốn lựa chọn: Vật tư, Thiết bị, Nhân công, Mẫu vật tư. Chọn Mẫu vật tư MUST mở phiếu trình mẫu hiện có (FR-036 đến FR-043j) với dự án đang chọn.
  - Bộ lọc loại ở FR-093 MUST có Mẫu vật tư. Dòng mẫu chỉ hiện khi người dùng có quyền xem mẫu, và mở phiếu mẫu khi bấm.
  - Phiếu mẫu MUST thêm hai ô không bắt buộc: "Người cung ứng chuẩn bị mẫu" và "Ngày cần mẫu tại công trường". Nhập một ô thì MUST nhập ô kia. Người cung ứng chọn từ danh sách người được xem dự án, có `construction.material-samples.view` và quyền làm người mua hàng, không chọn sẵn.
  - Người được chọn MUST nhận thông báo khi được giao và khi ngày đổi. Phiếu còn Nháp mà quá ngày cần mẫu MUST hiện "Quá ngày cần mẫu" và nhắc người đó một lần cho mỗi ngày cần.
  - "Ngày cần mẫu tại công trường" khác "Ngày cần có ý kiến" đang có. Hai ô MUST có nhãn và chú thích riêng. Ngày cần mẫu MUST NOT sau ngày cần có ý kiến khi cả hai đã nhập.
  - Góp ý NICON. Phản hồi dòng 76. Ô C22 ghi thêm "đề xuất mẫu vật tư" và nhập thời gian để Cung ứng theo dõi.
  - Tham khảo.
    - [Procore, Create a Submittal](https://v2.support.procore.com/product-manuals/submittals-project/tutorials/create-a-submittal): mẫu vật tư là một loại Submittal, có bên chịu trách nhiệm, hạn cuối và ngày giao.
  - Quyết định. Điều chỉnh. Mẫu vật tư không trừ hạn mức BOQ và không đi chuỗi duyệt của yêu cầu mua, nên là lối vào và hai ô mới, không thành loại nguồn lực thứ tư.
  - Quyền. `construction.material-samples.manage` để tạo, `.view` để theo dõi.
  - Dữ liệu. Bảng phiếu mẫu thêm hai cột cho phép trống.

- **FR-095** (Implemented, #958). Yêu cầu vật tư có nhiều dòng theo phiếu mẫu

  - Đề xuất Vật tư MUST có từ 1 đến 50 dòng và mỗi hạng mục BOQ xuất hiện tối đa một lần. Thiết bị và Nhân công MUST có đúng một dòng. Khi gửi, mọi loại MUST có dòng BOQ đã duyệt đang hiệu lực, đúng loại và đơn vị.
  - Mỗi dòng có khối lượng dương, đơn vị tối đa 50 ký tự, hạng mục hoặc vị trí tối đa 300 ký tự và ghi chú tối đa 2,000 ký tự. Vị trí và ghi chú có thể trống.
  - Khi chọn vật tư, dòng MUST hiện mã, tên và quy cách, nhãn hiệu, đơn vị, khối lượng dự toán và khối lượng đã cấp. Dự toán là khối lượng của bản BOQ thi công đã duyệt đang hiệu lực. Đã cấp là khối lượng nhập đã ghi sổ trừ khối lượng đảo đã ghi sổ của cùng hạng mục qua các phiên bản BOQ đã duyệt.
  - Các quy tắc hiện có MUST áp dụng như sau:
    - Giá trị để so với hạn mức duyệt là tổng giá trị các dòng.
    - Phần vượt BOQ được tách theo từng dòng vào cùng một phiếu chờ VO. Nếu một dòng vượt toàn bộ trong phiếu hỗn hợp, chuyển nguyên dòng sang phiếu chờ. Giữ vị trí và ghi chú. Nếu cả phiếu vượt, dùng chính phiếu đó để chờ VO.
    - Khi VO duyệt, liên kết lại các dòng khớp mã và đơn vị ở cả phiếu chờ và phần trong BOQ của lần tách, khi phiếu còn ở bước cho phép sửa hoặc duyệt và chưa chuyển Cung ứng hay lưu trữ. Báo người lập một lần mỗi phiếu chờ sau khi lưu thành công nếu phiếu đã về bước cho sửa và ít nhất một dòng được tăng hạn mức. Khi gửi lại, máy chủ tính lại phần vượt.
    - Mọi lần thêm, sửa, bỏ, đổi thứ tự hoặc đổi liên kết dòng MUST cập nhật ngày sửa và phiên bản của đầu phiếu. Khi khôi phục phiếu, kiểm tra mọi dòng và kiểm lại hạn mức cho trạng thái có giữ BOQ. Một dòng sai MUST dừng khôi phục cả phiếu.
    - Cảnh báo mẫu chưa đạt (FR-041, FR-043e) nêu rõ từng dòng.
    - Duyệt xong tạo một yêu cầu vật tư với đủ dòng. Cung ứng đọc vị trí và ghi chú từng dòng từ đề xuất nguồn. Một dòng sai MUST dừng cả lần duyệt.
  - Mỗi đề xuất có một ngày cần. Vật tư cần ở ngày khác thì lập đề xuất khác.
  - Góp ý NICON. Phản hồi dòng 76. Phiếu mẫu hàng 7 và 8 có các cột trên, khoảng 35 dòng vật tư chia theo khu vực. Cột Ngày cấp để trống ở mọi dòng.
  - Tham khảo.
    - Procore, Create materials requirements (liên kết ở FR-093): một yêu cầu gồm nhiều dòng với tên, khối lượng và đơn vị.
    - [Procore Materials, Ordering overview](https://v2.support.procore.com/en-gb/process-guides/materials-user-guide-with-project-financials/ordering-overview): đơn hàng có một ngày giao dự kiến và nhiều dòng vật tư.
  - Quyết định. Theo. Hiện mỗi đề xuất chỉ có một vật tư, nên phiếu như mẫu phải lập và duyệt khoảng 35 lần.
  - Quyền. Không đổi.
  - Dữ liệu. Bảng dòng đề xuất giữ `ProjectBoqLineId` cho cả ba loại. API tạo và sửa nhận toàn bộ `lines[]`, và API đọc trả dòng theo thứ tự. Chuyển mỗi phiếu cũ thành đúng một dòng và giữ liên kết BOQ, khối lượng, đơn vị. Sau chuyển đổi, đề xuất thiết bị đã duyệt MUST tiếp tục trừ khối lượng BOQ còn lại.

- **FR-096** (Implemented, #958). Đề xuất khớp với kế hoạch

  - Ngày cần tiếp tục bắt buộc và theo quy tắc báo trước của ADMIN. Biểu mẫu MUST hiện ngày bắt đầu và ngày kết thúc theo kế hoạch của hạng mục đã chọn cạnh ô ngày cần.
  - Ngày cần sau ngày kết thúc của hạng mục MUST hiện cảnh báo khi lập và cho người duyệt thấy, nhưng MUST NOT chặn gửi.
  - Khối lượng vật tư vẫn bị giới hạn theo BOQ như hiện nay. Thiết bị và nhân công không có hạn mức khối lượng mới.
  - Góp ý NICON. Phản hồi dòng 76 ("vật tư, nhân công, thiết bị theo đúng kế hoạch"). Quy trình dòng 215 (gửi trước ít nhất một tuần, vượt BOQ thì chờ phát sinh).
  - Tham khảo. Procore, Create materials requirements (liên kết ở FR-093) có ngày cần ở công trường. Trang này không nêu quy tắc chặn theo tiến độ.
  - Quyết định. Điều chỉnh, cảnh báo thay cho chặn. Công việc trễ vẫn cần vật tư sau ngày kết thúc đã lập, nên chặn sẽ làm công trường phải nhập ngày sai.
  - Quyền. Không đổi.
  - Dữ liệu. Không đổi.

- **FR-097** (Implemented, #958). Tải phiếu yêu cầu vật tư theo mẫu NICON

  - Đề xuất loại Vật tư MUST tải được tệp Excel theo bố cục Phiếu mẫu: dự án, ngày, mã đề xuất. Các dòng của FR-095 chia theo nhóm BOQ. Cột Ngày cấp ghi ngày cần của đề xuất. Ghi chú hồ sơ CO, CQ, kiểm tra và hợp quy. Bốn ô ký để trống.
  - Dưới phần ký MUST có bảng người đã kiểm tra, người đã duyệt trên hệ thống và thời điểm. Đề xuất chưa duyệt xong MUST ghi rõ trạng thái trên phiếu. Phiếu MUST ghi thời điểm lấy số Dự toán và Đã cấp.
  - Số phiếu là mã đề xuất của hệ thống. Hệ thống MUST NOT bắt buộc cách đánh số khác.
  - Kế toán trưởng và Tổng Giám đốc MUST NOT thành bước duyệt mới vì có ô ký trên phiếu. Chuỗi duyệt giữ FR-023a.
  - Góp ý NICON. Phản hồi dòng 76. Phiếu mẫu hàng 55 và 58 đến 60. Quy trình dòng 215 ghi chuỗi kỹ sư hiện trường, Chỉ huy trưởng, PM hoặc Ban giám đốc.
  - Tham khảo. Không có nguồn ngoài cho bố cục phiếu. Bố cục lấy từ Phiếu mẫu.
  - Quyết định. Điều chỉnh. Giữ hình thức phiếu để ký giấy khi cần. Thêm hai bước duyệt cho mọi lần gọi vật tư sẽ vượt mức ba bước của FR-023 và trái quy trình của chính NICON.
  - Quyền. `construction.resource-request.view`.
  - Dữ liệu. Không đổi.

- **FR-098** (Implemented, #958). Phần đã giao ở #950 được giữ nguyên

  - Kế hoạch tiến độ và Kiểm soát tiến độ theo FR-081, FR-082 đã đáp ứng việc tự lập kế hoạch và chỉ theo dõi ở phần kiểm soát. Khi chưa chọn dự án, Tiến độ của Phòng CM MUST mở ở danh sách mọi dự án. Chọn dự án thì vào chi tiết.
  - Tab Nhật ký công trường của Phòng CM MUST được giữ cho tới khi có chỗ khác để PM và Phòng CM xác nhận nhật ký.
  - Góp ý NICON. Phản hồi dòng 80. Ô C23. Ảnh image16 gạch tab Nhật ký công trường.
  - Tham khảo. Procore, Approve or Reject Daily Log Entries (liên kết ở FR-089): duyệt hoặc trả lại nhật ký ngay trong công cụ nhật ký.
  - Quyết định. Theo phần cấu trúc, bác phần bỏ tab nhật ký. Báo cáo tuần và tháng của FR-090 chỉ lấy nhật ký Đã xác nhận, nên bỏ nơi xác nhận sẽ làm báo cáo trống.
  - Quyền và dữ liệu. Không đổi.

### Key Entities
- **Dòng sổ shop drawing và lần trình**: một bản vẽ phải trình tại công trường, có trạng thái, nguồn bản vẽ (NICON, chủ đầu tư, tư vấn giám sát, thầu phụ), người phụ trách và các lần trình. Mỗi lần trình giữ tệp, ý kiến, bản có xác nhận, danh sách người nhận phân phối và dữ liệu thu hồi (người, ngày, lý do) của riêng lần đó. Tên trong code phải khác `ShopDrawing`, là bản vẽ thiết kế chi tiết của phòng Thiết kế.

- **Phiếu trình duyệt mẫu vật tư và lần trình**: từ 1 đến 50 vật tư phải được chủ đầu tư hoặc tư vấn giám sát duyệt mẫu, có trạng thái, người lập, các dòng BOQ gắn vào và các lần trình. Mỗi lần trình giữ tệp, nơi nhận, ngày, kết quả, ý kiến, bản xác nhận và người ghi. Tên trong code là `MaterialSample`.
- **Dòng vật tư trên phiếu và trong từng lần trình (Implemented, #751)**. `MaterialSampleLine` giữ nội dung hiện tại. `MaterialSampleRoundLine` giữ số thứ tự `LineNumber`, nội dung lúc trình, kết quả và ý kiến của dòng vật tư. Cặp `(RoundId, LineNumber)` là duy nhất. Bản ghi này không có khóa ngoại tới dòng vật tư hiện tại nên lịch sử vẫn còn khi người sửa bỏ vật tư bị từ chối.

- **Construction preparation**: phiên bản chuẩn bị CM, tổ chức BCH, kế hoạch nguồn lực, Ngân sách cơ sở, gate khởi công và bản chụp bằng chứng.
- **ConstructionTask, CM schedule version**: công việc WBS, tỷ trọng, baseline theo phiên bản, thực tế và giải trình.
- **Kế hoạch cuốn chiếu tuần và dòng kế hoạch** (Implemented): kế hoạch của một Dự án cho một tuần, mỗi dòng tham chiếu một công việc thi công và giữ người phụ trách, % dự kiến hai tuần, vướng mắc và nguyên nhân chậm. % thực tế đọc từ tiến độ BCH khi kế hoạch còn mở, và được lưu một lần cùng ngưỡng chậm khi kế hoạch chuyển sang chỉ xem.
- **SiteDiary, PunchItem, AcceptanceRecord, AsBuiltDocument, HandoverRecord**: hồ sơ hiện trường và chất lượng.
- **Resource request**: đề xuất vật tư, máy, nhân công với duyệt cấp 2 và chuyển Cung ứng.
- **QS batch (Upstream, Downstream)**: đợt nghiệm thu khối lượng theo chiều hợp đồng.
- **HseViolation**: vi phạm HSE với hành động khắc phục.
- **Rfi**: yêu cầu thông tin công trường.

## Success Criteria

### Measurable Outcomes

- **SC-001**: 0 dự án sang `InConstruction` khi thiếu một điều kiện gate. Mỗi lần chuyển có bản chụp bằng chứng và người.
- **SC-002**: 0 hồ sơ MR, QA/QC, QS, HSE hoặc VO được duyệt bởi chính người lập (test tích hợp chạy dưới vai trò thật).
- **SC-003**: Với cùng đầu vào và phiên bản baseline, độ chậm tính lại cho kết quả giống nhau.
- **SC-004**: 0 bản nháp hoặc dữ liệu chưa đồng bộ được tính vào bằng chứng duyệt hay KPI.
- **SC-005**: Gửi trùng một bản ghi sau khi mất kết nối không tạo bản ghi trùng.
- **SC-006**: 0 phiếu trình duyệt mẫu vật tư có kết quả mà thiếu ngày hoặc bản xác nhận; 0 yêu cầu vật tư bị chặn vì mẫu chưa đạt.
- **SC-007**: 0 kế hoạch cuốn chiếu tuần cũ sửa được. 0 người ngoài Dự án xem được kế hoạch. Độ lệch của mỗi dòng bằng % thực tế trừ % dự kiến cuối tuần thứ nhất, tính lại cho cùng kết quả với cùng số liệu.
- **SC-008**: 0 nhật ký mới cho Dự án chưa có BB-04 và chưa có nhật ký, qua giao diện lẫn API.
- **SC-009**: Dự án thiếu BB-03 hoặc BB-04 không bao giờ đạt điều kiện khởi công.
- **SC-010**: Trên cơ sở dữ liệu mới, KS QA/QC lập được hồ sơ đầu tiên chỉ bằng mẫu có sẵn. Khởi động lại hai lần không đổi số mẫu và không đổi mẫu nào Phòng CM đã sửa. Mỗi hạng mục truy ngược được tới một dòng của biểu mẫu nguồn.

## Assumptions

- Mỗi dự án có BCH riêng. Một người tham gia nhiều BCH, quyền theo từng dự án (NICON 18/10/2026).
- Kế hoạch cuốn chiếu chỉ lập cho tuần hiện tại (FR-051). Dòng của kế hoạch là công việc lá, không phải mốc, của tiến độ CM đã công bố. Người ghi nguyên nhân và nội dung vướng mắc là văn bản tự do của từng kế hoạch, không dịch, như phiếu mẫu vật tư. Việc xin gia hạn tiến độ (PH-09, issue #519) nằm ở User Story 11.
- Cách tính S-Curve theo quyết định NICON ủy quyền ngày 09/11/2026. Quyết định ủy quyền 28/12/2026: độ trễ bằng % kế hoạch trừ % thực tế tại ngày chốt theo múi giờ công ty; tháng và năm lấy giá trị cuối kỳ; trễ hơn ngưỡng thì cảnh báo đỏ, đúng ngưỡng thì không; ngưỡng ADMIN đổi được, ban đầu 5 điểm phần trăm ([Oracle P6, % kế hoạch theo ngày dữ liệu](https://docs.oracle.com/en/industries/construction-engineering/primavera-p6-project/26/p6-help/percentcompletecolumnsoftheactivitytable-47228a.html)). Baseline đã khóa không mở lại được. Khi thay đổi, lập phiên bản mới, ghi lý do và gửi PM duyệt. Theo FR-004b và FR-004c, khi đang thi công, đổi ngân sách hoặc phạm vi mà chưa chọn VO đã duyệt thì bị chặn khi tạo, khi gửi và khi PM duyệt. ([Procore, khóa ngân sách](https://support.procore.com/products/online/user-guide/project-level/budget/tutorials/lock-a-budget)).
- Mẫu ISO NICON (`docs/Nicon/ISO/`) chưa được CM duyệt thành checklist bắt buộc theo loại dự án.
- Mẫu QA/QC nạp sẵn lấy từ biểu mẫu TC-M28 (`docs/Nicon/ISO/D.Quy trình chi tiết/D.4. Quy trình thi công lắp đặt/TC-M28-Biên bản nghiệm thu nội bộ/`). Chữ trong file dùng font VNI cũ và đã chuyển sang Unicode đúng dấu. Chủ sở hữu chọn nguồn này ngày 04/12/2026. Biểu mẫu không có cột tiêu chí đạt nên mẫu không có tiêu chí; trình sửa mẫu bắt nhập tiêu chí cho từng hạng mục, nên Phòng CM phải nhập lại khi tạo phiên bản mới. Tên Anh, Trung, Nhật do người làm dịch, NICON cần rà soát, sửa được trong Dịch nội dung. Mẫu nạp sẵn thuộc về hệ thống, không thuộc một người dùng. Không đổi cấu trúc `QaQcTemplate`, không có migration.
- BB-03 và BB-04 là tài liệu dự án thuộc nhóm biên bản nghiệm thu thi công, chuẩn bị thi công hoặc bàn giao. BB-04 được kiểm trên bản chuẩn bị mới nhất của Dự án vận hành; nếu bản mới không còn BB-04 còn hiệu lực, Dự án chưa có nhật ký bị chặn trở lại. "Đã có nhật ký" tính theo Dự án (`OperationalProjectId`), kể cả nhật ký nháp. Quyết định thành lập BCH nằm trong chứng từ BB-03 theo QT-05 bước 1. Thay đổi model đi kèm: migration `LinkConstructionQualityPlanDocument`.
- Tên thư mục Drive theo cấu hình mặc định mô tả ở `008-documents-drive`: hồ sơ chất lượng ở `05_ThiCong/03_ChatLuong_NghiemThu`, sổ RFI xuất ở `05_ThiCong/01_ChuanBi`. Tên này khớp PRD v2 mục 7; tên `04_Thi_cong_Nghiem_thu` ở hiến pháp là tên cũ.
- Biểu mẫu của trình duyệt mẫu vật tư là `TC-M06` (phiếu) và `TC-M05` (sổ theo dõi) trong `docs/Nicon/ISO/D.Quy trình chi tiết/D.4. Quy trình thi công lắp đặt/`. Issue #522 ghi `TC-DM-M01` đến `M04`, nhưng thư mục ISO không có các tệp đó. Ngày 07/12/2026, chủ sở hữu chọn mỗi phiếu một vật tư và chưa xuất sổ. Ngày 23/12/2026, nhóm dự án quyết định theo ủy quyền cho tải sổ Word để ký theo M-15 và giữ bản Excel (FR-043a). Bản này dùng hai ngày kế hoạch như sổ TC-M04, ghép mã PJ với `TC-M05` làm Số/No và giữ câu dẫn chiếu F002. Ngày 28/12/2026 chốt theo ủy quyền: Số/No của sổ, logo và ký hiệu theo HD 01 giữ như đã làm; F002 trong câu dẫn chiếu được hiểu là TC-M04 (cùng cột và có phần hướng dẫn điền), câu in giữ nguyên văn. Quy tắc lập hàng sổ của giai đoạn 3 theo FR-043f.
- Tệp của phiếu nằm trong kho tệp riêng của phiếu, mở qua API có kiểm quyền. Tệp của lần trình và bản xác nhận còn có trong tài liệu Dự án và đồng bộ Drive (FR-043i).
- Nhiệm vụ thi công, Nhật ký, Punch, Nghiệm thu, Hoàn công và Bàn giao thuộc Dự án, bộ hồ sơ thiết kế nguồn tùy chọn (`001-projects` FR-027). `DesignProjectId` chỉ còn là liên kết bộ hồ sơ nguồn; không xây aggregate mới trên khóa này.

## Yêu cầu khách hàng chưa giao (Target)

Nguồn: `Bo_quy_trinh_quan_ly_cong_viec_NICON` (QT-05, QT-06), `Gop_y_lap_trinh_v2` (M-07 đến M-10) và biên bản họp 31/10/2026. Đây là yêu cầu của khách, không phải hành vi đã giao.

- **Implemented · #751, giai đoạn 3**. FR-043b đến FR-043g thay phần mô tả một vật tư của FR-037 đến FR-041 và FR-043a. Bảng TC-M06 có số thứ tự, cấu kiện, mã vật tư, nơi sản xuất và ghi chú. TC-M05 có tám cột gốc. [Issue #751](https://github.com/daonguyen1610/Nihome31042025/issues/751) yêu cầu đối chiếu từng dòng, mã và lần trình.
- **Nguồn tham khảo**. [Procore, Create a new submittal in a submittal package](https://v2.support.procore.com/en-gb/product-manuals/submittals-project/tutorials/create-a-new-submittal-in-a-submittal-package) mô tả cách nhóm hồ sơ và theo dõi các lần sửa.
- **Quyết định của dự án theo ủy quyền (24/12/2026)**. Nhóm dự án chọn các quy tắc FR-043b đến FR-043g cho giai đoạn 3. Kết quả riêng của dòng vật tư dùng để đối chiếu. Giai đoạn 4 (quyết định ủy quyền 28/12/2026) cho dùng riêng vật tư đã đạt khi phiếu còn vật tư chưa đạt, chỉ trình lại phần chưa đạt và đồng bộ tệp lên Drive. Đã loại: thêm trạng thái "Đạt một phần" (cùng một việc tiếp theo như Không đạt), để dòng đã đạt sửa được (một lần sửa nhầm làm mất phê duyệt của chủ đầu tư), lặp dòng đã đạt vào sổ ở lần trình sau (ghi một lần trình không xảy ra). Giới hạn: kết quả ghi nhầm của dòng đã đạt không sửa được bằng cách trình lại; lập phiếu mới, và lần đạt ghi nhầm vẫn làm hết cảnh báo BOQ của hạng mục đó.
- **Nguồn tham khảo cho giai đoạn 4 và 5** (đọc ngày 28/12/2026): [Procore, distribution and revision](https://v2.support.procore.com/es-419/process-guides/best-practices-submittals/distribution-and-revision), [Procore, Create a submittal revision](https://support.procore.com/products/online/user-guide/project-level/submittals/tutorials/create-a-submittal-revision), [Procore, default submittal responses](https://support.procore.com/faq/what-are-the-default-submittal-responses-in-procore), [Autodesk, item review](https://help.autodesk.com/cloudhelp/ENU/BIM360D-Project-Management/files/About-Submittals/GUID-F3D09353-349D-4EB5-810B-D3672D6BF802.html), [Autodesk, Submittals permissions](https://help.autodesk.com/cloudhelp/ENU/Build-Submittals/files/admin-submittals/Submittals_Permissions.html). Quyết định đã chốt 28/12/2026 theo ủy quyền.
- **Đã loại khỏi giai đoạn 3**
  - Bắt buộc lập một phiếu cho mỗi vật tư.
  - Quản lý trạng thái và trình lại độc lập từng dòng vật tư.
  - Bắt buộc mã vật tư duy nhất.
- **Target**: Mẫu QA/QC BB-06 (lấy mẫu, thí nghiệm, nghiệm thu vật liệu) và các mẫu BB-07 nghiệm thu với chủ đầu tư, theo giai đoạn, chạy thử, hoàn thành: `docs/Nicon/ISO/` không có file nguồn (`TC-TCNTBG-M01` đến `M07`, `TC-NTCV`, `TC-NTGD`, `TC-NTBG`, `M11`), nên bỏ qua; NICON tự thêm mẫu còn thiếu bằng chức năng quản lý mẫu (quyết định 16/12/2026, issue #520, `FR-061`). Chạy thử thiết bị đơn lẻ và liên động có tải (M-09). Nghiệm thu hai bước nội bộ rồi chủ đầu tư đã chuyển thành `FR-044` đến `FR-050`.
- **Implemented**: Quản lý thiết bị thi công và trắc đạc, điều chuyển giữa công trường, phiếu kho BB-09, PH-13 (M-12, QT-05 bước 7). Đã giao ở `006-procurement-boq` User Story 9, FR-021 đến FR-029 (issue #524).
- **Implemented**: Phạt thầu phụ do PM duyệt, khấu trừ theo FR-024a (#895).
- **Implemented**: Sự cố nghiêm trọng báo ngay khi ghi theo FR-024a – Sự cố nghiêm trọng (#896).
- **Target**: Ba tầng so sánh BOQ và tiến độ: bản gốc, bản kế hoạch (CM lập, phiên bản 1), bản thực tế (BCH lập, phiên bản 2), để đo vượt hoặc đạt về tiến độ, khối lượng, chi phí (họp 31/10/2026). Phòng CM có 5 đầu mục: tiến độ, khối lượng và chi phí, chất lượng, an toàn, hợp đồng.
- **Implemented**: Cổng 6: bàn giao BB-12 và quyết toán HD-04, ở `001-projects` FR-053. Chạy thử liên động có tải (QT-06) ghi bằng ô đánh dấu và ghi chú trên biên bản bàn giao (quyết định ủy quyền 22/12/2026).
- Q-03 (#867) đã chốt ứng dụng web cài được. Phạm vi ngoại tuyến theo FR-022a.
- Ngưỡng chậm tiến độ: giá trị mặc định 5 điểm phần trăm trong `SiteSettings.CmScheduleDelayThresholdPercent`, cấu hình được; tính toán dừng với lỗi `policyRequired` khi chưa có giá trị. Khớp hiến pháp.

## Liên kết

- Module liên quan: `001-projects`, `003-design` (IFC), `004-permits` (giấy phép), `006-procurement-boq` (MR, BOQ, hợp đồng đầu vào), `007-finance` (phải thu, phải trả, VO), `008-documents-drive`, `009-reports-kpi`.
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 13.
