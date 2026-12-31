# Module Specification: Dự án và nhóm công việc

**Module**: 001-projects (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-22

**Nguồn**: `docs/user_guide.md` mục 2.2, 2.5, 3.0; `docs/application_developer.md` mục 8 đến 9, mục 13.1; `docs/Nicon_BreakTask_v1.xlsx`

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision` (hiến pháp, Principle I)

## Phạm vi

Module này mô tả `OperationalProject`, gốc nghiệp vụ dùng chung cho mọi phân hệ, và các công cụ điều phối giữa phòng ban: nhóm công việc, Việc của tôi, ủy quyền duyệt, báo cáo ngày. Báo giá, BOQ, hợp đồng thuộc `002-crm-sales` và `006-procurement-boq`. Thiết kế, pháp lý, thi công thuộc `003`, `004`, `005`.

Cấu trúc chung: một Khách hàng có nhiều Dự án, một Dự án có nhiều Hợp đồng. Mã dự án là khóa truy vết từ bán hàng đến bàn giao. Dự án hiển thị trên website và Hồ sơ thiết kế là hai thứ khác, không thay mã dự án.

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Dự án dùng chung: tạo, sửa, trạng thái, xóa, đổi khách hàng | Implemented | Trạng thái dự án dùng cùng màu trong danh sách và thanh thông tin dự án. |
| Đổi mã dự án có lý do, lịch sử, đổi tên thư mục Drive | Implemented | Chỉ Quản trị hệ thống, chỉ trước khi ký hợp đồng đầu ra |
| Phân công, đội ngũ dự án, lịch sử bàn giao | Implemented | |
| Timeline thanh toán theo dự án | Implemented | |
| Tài liệu dự án (danh mục tệp) | Implemented | Đồng bộ Drive mô tả ở `008-documents-drive` |
| Nhóm công việc phòng ban, công việc con nhiều cấp, xác nhận độc lập | Implemented | |
| Việc của tôi, Ưu tiên, Kế hoạch, Bảng, Liên quan | Implemented | |
| Nhắc việc quá hạn | Implemented | Chu kỳ lấy từ Cài đặt |
| Ủy quyền duyệt | Implemented | |
| Báo cáo ngày (QLNS-M05) | Implemented | |
| Biên bản họp BB-13, giao việc từ kết luận và tổng hợp thứ Hai (QT-08 bước 5) | Partial | Issue #749; User Story 12; FR-086 đến FR-094. Đã giao: biên bản theo Dự án, giao việc liên kết hai chiều, việc hoàn thành tuần trước, việc quá hạn, phiếu chờ duyệt, thông báo sáng thứ Hai. Chưa giao: tổng hợp báo cáo ngày theo tuần (CV-02), lệch tiến độ trong bản tổng hợp, biên bản họp phòng ban không thuộc Dự án, đưa biên bản lên Drive. Quyết định ủy quyền 23/12/2026 |
| Tiến độ tổng dự án: phiên bản, duyệt, nhập MS Project XML và Excel | Implemented | Kinh doanh lập ở Dự án (chủ sở hữu chốt 18/12/2026, issue #644) |
| Tiến độ liên phòng: % kế hoạch, % thực tế, % khối lượng, sớm hoặc trễ so với hợp đồng, cảnh báo trễ và KPI | Implemented | Issue #644; User Story 11; FR-064 đến FR-071. Công thức FR-067 (so với hợp đồng) và FR-068 (% khối lượng) do chủ sở hữu ủy quyền quyết định (21/12/2026); không chờ NICON xác nhận thêm |
| Hồ sơ Thiết kế gắn Dự án qua `DesignProject.OperationalProjectId`; một Dự án có nhiều bộ hồ sơ thiết kế | Implemented | Nhiều bộ mỗi Dự án, bộ môn và hạng mục là bản ghi riêng, không có trường loại. Bộ hồ sơ chưa gắn Dự án gắn được một lần ở màn hình sửa; đổi sang Dự án khác bị chặn. Cột được phép rỗng với bộ hồ sơ không có hồ sơ Thi công (chủ sở hữu chốt 09/12/2026, FR-028) |
| Sáu loại hồ sơ Thi công cũ (nhiệm vụ, nhật ký, Punch, nghiệm thu, bàn giao, hoàn công) chuyển sang Dự án | Implemented | Giấy phép đã dùng `OperationalProjectId`. Đã giao (bước 1, #589): mỗi dòng có `OperationalProjectId` bắt buộc, backfill có kiểm tra trước, tạo mới ghi cả hai khóa, bộ hồ sơ chưa gắn Dự án bị từ chối, một bàn giao mỗi Dự án. Đã giao (bước 2): nhiệm vụ thi công, nhật ký và Punch thuộc hẳn Dự án; bộ hồ sơ nguồn tùy chọn và phải cùng Dự án; mã và ngày nhật ký duy nhất theo Dự án; quyền theo đội Dự án; xóa bộ hồ sơ gỡ liên kết, xóa Dự án xóa chúng. Đã giao (bước 3): nghiệm thu, hoàn công và bàn giao theo cùng quy tắc; mã nghiệm thu và hoàn công duy nhất theo Dự án; điều kiện sẵn sàng bàn giao tính trên cả Dự án; chỉ xóa bản chưa gửi hoặc đã hủy. Kiểm tra toàn vẹn, `Down` và các bài kiểm thử migration đã chạy đạt (FR-029). Không gồm Pháp lý |
| Phiếu khiếu nại và bảo hành PH-12 (Q-06): lập, phân công, xử lý, đóng, mở lại, công việc cải tiến | Partial | Issue #528; User Story 9. Đã giao: lập, phân công, giải đáp, đóng, mở lại, công việc cải tiến có nguyên nhân, cách phòng ngừa, hạn và kiểm tra hiệu quả. Phương án sửa và công việc cải tiến là công việc CV-01 (hiện trong Việc của tôi); tệp của phiếu vào hàng đợi Drive `08_BanGiao_BaoHanh`. Ủy quyền xử lý, hạn xử lý theo loại và nhắc quá hạn đã giao (issue #748, FR-082 đến FR-085). ADMIN đặt từ 0 đến 365 ngày lịch cho từng loại phiếu. Đặt 0 ngày là không đặt hạn. Chưa có xóa phiếu; đóng dự án theo Q-06 ở issue #529 |
| Nhãn ghi trễ và mặc định 5 ngày lịch cho phiếu PH-12 | Implemented | Issue #867, mục 1 và 2. FR-095 và FR-096 |
| Hạn riêng từng phiếu PH-12 | Target | Issue #867, phát hành ở PR riêng. FR-098 |
| Quyền công việc cho công trường, quyền thao tác đầu việc, ba quyền lưu trữ, khôi phục, xóa | Implemented | Issue #867, mục 3. FR-097 |
| Quyền duyệt giá đầu vào và BOQ dự thầu | Implemented | Issue #867. FR-099, sửa FR-032 |
| Số tháng bảo hành trên hợp đồng bán ra và cổng 6: bàn giao và quyết toán (PM trình, người giữ quyền duyệt) | Implemented | Issue #529 và #742; User Story 10; FR-052 đến FR-056. Gồm quyết toán hoặc thanh lý hợp đồng mua vào (FR-053) và bản chụp bằng chứng lúc duyệt (FR-055). Gồm thêm: kiểm lại hồ sơ hoàn công và Punch, hồ sơ chủ đầu tư trả lại, trường hợp không áp dụng cổng 6 (quyết định ủy quyền 22/12/2026) |
| Cổng 7: đóng dự án theo hạn bảo hành, công nợ và khiếu nại; mở lại dự án; nhắc trước khi hết bảo hành | Implemented | Issue #529 và #742; User Story 10; FR-057 đến FR-061. Công nợ hai chiều và hợp đồng đã thanh lý (quyết định ủy quyền 22/12/2026) |
| Tab Chờ tôi duyệt cho biên bản nghiệm thu, nhật ký, giấy phép, đề nghị thanh toán, hoàn công, bản vẽ thi công | Target | |
| Tiến độ con trong khung tiến độ tổng: Gantt của nhóm công việc và tab Lập kế hoạch công việc, giải trình khi vượt khung | Implemented | User Story 7; FR-073 đến FR-081. Quyết định ủy quyền 21/12/2026. |
| Tóm tắt kế hoạch con và công việc thi công trong Việc của tôi (#950) | Implemented | FR-104 đến FR-106. |
| Gantt kéo thả | Partial | Nhóm công việc và thiết kế đã giao (FR-081). Nhiệm vụ thi công và tiến độ tổng chưa kéo được. |
| Trình dựng luồng duyệt kéo thả | Target | Cần ước lượng riêng |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ FR-003, FR-009, FR-010 và User Story 7. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Trạng thái Dự án

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Planning: Tạo Dự án
  Planning --> Active
  Planning --> Cancelled: Có lý do và đủ điều kiện hủy
  Active --> OnHold: Tạm dừng
  OnHold --> Active
  Active --> Completed: Duyệt cổng 7
  Active --> Cancelled: Có lý do và đủ điều kiện hủy
  OnHold --> Cancelled: Có lý do và đủ điều kiện hủy
  Completed --> Active: Mở lại, cần lý do và khách hàng đang dùng
  Cancelled --> [*]: Không mở lại
```

**Implemented (FR-100)**. Ba nhánh sang Đã hủy kiểm tra hợp đồng, yêu cầu vật tư, đề nghị thanh toán và phát sinh trước khi đổi trạng thái. Khi bị chặn, dự án giữ trạng thái cũ. Thông báo nêu việc cần làm và chỉ hiện số hoặc mã hồ sơ trong phạm vi xem của người sửa. Biểu mẫu hiện cảnh báo và ô nhập lý do trước khi lưu.

**Implemented (FR-101)**. Sau khi Dự án chuyển sang Đã hủy, các luồng MR, đề nghị thanh toán và VO chỉ cho xem hoặc kết thúc theo quyền và trạng thái của từng hồ sơ.

**Partial** ([#739](https://github.com/daonguyen1610/Nihome31042025/issues/739)): máy chủ kiểm tra trạng thái lưu trữ của khách hàng khi mở lại Dự án Hoàn thành. Còn kiểm tra luồng trên hệ thống chạy. Xem FR-058.

### Công việc và xác nhận độc lập

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Chưa bắt đầu"] -->|"Bắt đầu, tiền nhiệm đã<br/>xong"| B["Đang thực hiện"]
  B -->|"Người thực hiện báo<br/>xong"| C["Chờ xác nhận"]
  C -->|"Người xác nhận chọn<br/>Xác nhận"| D["Đã xác nhận"]
  C -->|"Trả về kèm lý do"| B
  D --> E["Tính KPI, không mở lại"]
```

Công việc còn có trạng thái Đã hủy. Người giao việc chọn người xác nhận trong danh sách, hệ thống không điền sẵn ai, và người đó phải khác người thực hiện. Đây là bước người giao bấm Xong, không phải luồng duyệt (Góp ý v2 câu 4). Việc nội bộ tự giao cho chính mình thì hoàn thành là xong.

**FR-097.** Quyền mặc định cho phép Chỉ huy trưởng nhận và xác nhận việc, QA/QC công trường nhận và cập nhật việc. Chỉ người được giao, trưởng nhóm, PM Dự án hoặc người giữ quyền quản lý nhóm thao tác được đầu việc. Khi phân công từ biên bản họp, áp dụng thêm điều kiện của FR-089.

### Phiếu khiếu nại và bảo hành

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  state "Mới" as New
  state "Đã giao" as Assigned
  state "Đang xử lý" as InProgress
  state "Đã đóng" as Closed
  [*] --> New: Nhân viên lập phiếu
  note left of New
    FR-095: Lập sau ngày nhận
    thì lưu phiếu và hiện nhãn ghi trễ.
    FR-096: Mặc định 5 ngày lịch.
    Target FR-098: Phiếu còn mở đặt được hạn riêng.
  end note
  New --> Assigned: Người giữ quyền phân<br/>công chọn người xử lý
  Assigned --> Assigned: Giao lại
  note right of Assigned
    Người xử lý hoặc người được ủy quyền
    có thể thêm tệp trước khi đóng phiếu.
  end note
  Assigned --> InProgress: Người xử lý hoặc người<br/>được ủy quyền ghi cách xử lý
  InProgress --> InProgress: Ghi lại cách xử lý,<br/>giao lại
  InProgress --> Closed: Có xác nhận của khách<br/>và kết luận
  Closed --> Assigned: Khách báo lại, mở lại<br/>kèm lý do
```

Khiếu nại kết luận hợp lý tạo một công việc cải tiến cho người xử lý (nguyên nhân, cách phòng ngừa, hạn, kiểm tra hiệu quả theo QT-12). Phiếu bảo hành không tạo công việc cải tiến. Phương án sửa và công việc cải tiến cũng là một việc CV-01 trong nhóm công việc "Xử lý khiếu nại và bảo hành" của dự án, nên người làm thấy chúng trong Việc của tôi. Ảnh và tệp xác nhận của phiếu vào hàng đợi đồng bộ thư mục Drive `08_BanGiao_BaoHanh` của dự án.

Hạn xử lý, nhắc quá hạn và ủy quyền không đổi trạng thái nào ở sơ đồ trên. Mỗi vòng (từ lúc lập hoặc mở lại đến lúc đóng) có một hạn theo số ngày ADMIN đặt cho loại phiếu và nhắc quá hạn một lần. Người được ủy quyền làm thay người xử lý các bước ghi cách xử lý, thêm tệp khi phiếu chưa đóng, đóng và mở lại. Ủy quyền này không cho phép giao phiếu hay sửa công việc cải tiến.

**Target (FR-098).** Đổi hạn của một phiếu còn mở không đổi trạng thái. Mở lại thì hạn về mặc định của loại phiếu.

### Cổng 6: bàn giao và quyết toán

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
    A["PM mở phần Bàn giao, quyết<br/>toán và bảo hành"] --> S{"Có hợp đồng bán ra<br/>chưa hủy?"}
    S -- "Không" --> K["Báo thiếu hợp đồng bán ra<br/>có thi công, chặn trình"]
    K --> C
    S -- "Có" --> N{"Tất cả đều thuộc loại<br/>không có thi công?"}
    N -- "Có" --> M["Ghi Không áp dụng,<br/>không có nút trình"]
    N -- "Không" --> B{"Đủ điều kiện?"}
    B -- "Không" --> C["Hiện từng mục thiếu kèm<br/>đường dẫn"]
    B -- "Có" --> D["PM chọn một người giữ<br/>quyền duyệt và trình"]
    D --> E["Đề nghị chờ người được<br/>chọn hoặc người được ủy<br/>quyền"]
    E --> F{"Quyết định"}
    F -- "Trả lại kèm lý do" --> G["PM sửa rồi trình lại"]
    G --> D
    F -- "Duyệt" --> I{"Kiểm lại điều kiện"}
    I -- "Không còn đủ" --> J["Đề nghị vẫn chờ, hiện mục<br/>thiếu, khóa nút Duyệt"]
    J --> E
    I -- "Đủ" --> H["Lưu người, thời điểm, bản<br/>chụp bằng chứng lúc duyệt<br/>và hạn bảo hành"]
```

Điều kiện: dự án Đang thực hiện; có biên bản bàn giao Đã bàn giao và không còn biên bản chưa hoàn tất hoặc bị chủ đầu tư trả lại; đủ nhóm hồ sơ hoàn công bắt buộc đã duyệt và không còn Punch chưa xác minh (kiểm lại tại cổng); mọi hợp đồng bán ra có thi công còn hiệu lực đã quyết toán hoặc thanh lý và có số tháng bảo hành; mọi hợp đồng mua vào chưa hủy của dự án phải đã quyết toán hoặc thanh lý. Cổng 6 chỉ không áp dụng khi có ít nhất một hợp đồng bán ra chưa hủy và tất cả các hợp đồng đó đều thuộc nhóm không có thi công, và dự án chưa khởi công, chưa có biên bản bàn giao chưa hủy, biên bản nghiệm thu đã duyệt hay nhật ký công trường đã xác nhận (FR-053). Người trình và người lập dự án không có trong danh sách người duyệt.

### Cổng 7: đóng dự án

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
    A["PM mở phần Cổng 7: đóng dự<br/>án"] --> B{"Đủ điều kiện?"}
    B -- "Không" --> C["Hiện từng mục thiếu kèm<br/>đường dẫn"]
    B -- "Có" --> D["PM ghi bài học kinh<br/>nghiệm, chọn người duyệt<br/>và trình"]
    D --> E["Đề nghị chờ người được<br/>chọn hoặc người được ủy<br/>quyền"]
    E --> F{"Quyết định"}
    F -- "Trả lại kèm lý do" --> G["PM sửa rồi trình lại"]
    G --> D
    F -- "Duyệt" --> J{"Kiểm lại điều kiện"}
    J -- "Không còn đủ" --> K["Đề nghị vẫn chờ, hiện mục<br/>thiếu, khóa nút Duyệt"]
    K --> E
    J -- "Đủ" --> H["Dự án chuyển Hoàn thành<br/>cùng giao dịch"]
    H --> I["Người giữ quyền duyệt cổng<br/>mở lại kèm lý do"]
    I --> A
```

Điều kiện: cổng 6 đã duyệt và đã quá hạn bảo hành (dự án không áp dụng cổng 6 thì bỏ qua hai điều kiện này); dự án Đang thực hiện; mọi đợt thanh toán của hợp đồng chưa hủy, cả bán ra và mua vào, đã trả; mọi đề nghị thanh toán đã chi, từ chối hoặc huỷ; mọi hợp đồng chưa hủy đã thanh lý; không còn phiếu khiếu nại mở; các điều kiện hoàn thành sẵn có của dự án (công việc, vật tư, thiết kế) đã xong. Duyệt xong thì dự án Hoàn thành; mở lại đưa dự án về Đang thực hiện và cho trình cổng 7 lần nữa. Từ ngày còn không quá số ngày nhắc trong Cài đặt đến hạn bảo hành, PM và người sở hữu hợp đồng bán ra có thi công chưa hủy nhận thông báo một lần (FR-059).

### Tiến độ tổng dự án theo phiên bản

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Người giữ quyền lập (mặc định Kinh doanh) lập bản nháp: nhập tay,<br/>MS Project XML hoặc Excel"] --> B["Gửi duyệt: xem trước email"]
  B --> C{"Dự án đã có hợp đồng đầu<br/>ra ngoài Bản nháp và Đã<br/>huỷ?"}
  C -->|"Chưa"| D["Người có quyền duyệt tiến<br/>độ trước hợp đồng"]
  C -->|"Rồi"| E["PM của dự án duyệt"]
  D --> F{"Kết quả"}
  E --> F
  F -->|"Trả lại kèm lý do"| A
  F -->|"Duyệt"| G["Phát hành phiên bản mới"]
  G --> H["Thông báo người thực hiện<br/>bị ảnh hưởng"]
  G --> I["Bản phát hành trước hết<br/>hiệu lực"]
```

### Tiến độ liên phòng (Implemented, issue #644)

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Các phòng gắn công việc<br/>vào mốc WBS đã phát hành"] --> B["Hạng mục lá: % kế hoạch theo ngày,<br/>% thực tế = trung bình công việc liên kết"]
  B --> C["Toàn dự án: trung bình có trọng số<br/>theo số ngày kế hoạch"]
  B --> R["Lọc hạng mục theo khoảng ngày và trạng thái<br/>Xem số ngày và trục Gantt"]
  R --> H["Thu gọn hoặc mở rộng một nhánh<br/>hoặc toàn bộ cây WBS"]
  R --> S["Mở toàn màn hình hoặc thu nhỏ<br/>Giữ bộ lọc và công việc đang mở"]
  B --> W["Mở rộng một dòng để xem công việc nguồn của hạng mục<br/>theo quyền xem từng hồ sơ"]
  Q["Đợt QS hướng chủ đầu tư đã duyệt<br/>so với khối lượng hợp đồng hiện hành"] --> D["% khối lượng (chỉ hiển thị,<br/>cần quyền xem QS)"]
  C --> E{"Độ trễ lớn hơn<br/>ngưỡng trong Cài đặt?"}
  E -->|"Không"| F["Bảng điều khiển Dự án<br/>hiện tình trạng bình thường"]
  E -->|"Có"| G["Màn hình Dự án hiện cảnh báo đỏ; nếu Dự án<br/>Đang thực hiện, PM và người gửi duyệt bản phát hành<br/>nhận thông báo khi vừa chuyển sang trễ"]
  C --> H["Mỗi ngày lưu một bản chụp<br/>của Dự án đang thực hiện"]
  H --> I["KPI Độ trễ tiến độ liên phòng<br/>của PM lấy bản chụp cuối tháng"]
  D --> F
```

### Tiến độ con trong khung tiến độ tổng (Implemented)

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Phòng mở Gantt của nhóm công việc<br/>hoặc tab Lập kế hoạch công việc"] --> B["Thêm công việc vào mục WBS<br/>đã phát hành, hoặc sửa ngày, kéo thanh"]
  B --> C{"Ngày mới so với khung của mục"}
  C -->|"Trong khung"| S["Lưu"]
  C -->|"Tạo mới, đổi mục hoặc dời ngày bắt đầu sớm hơn,<br/>mà ngày đó trước khung"| R["Server từ chối, thanh về chỗ cũ"]
  C -->|"Ngoài khung nhưng không đổi mục,<br/>không dời ngày ra xa khung hơn"| S
  C -->|"Tạo mới, đổi mục hoặc kết thúc muộn hơn,<br/>mà sau khung và chưa được giải trình phủ"| D["Hộp giải trình: mục, ngày, số ngày vượt,<br/>vượt hạn hợp đồng"]
  D -->|"Huỷ"| K["Không lưu, thanh về chỗ cũ"]
  D -->|"Nhập lý do"| E["Lưu ngày và dòng giải trình,<br/>thông báo PM, người lập tiến độ, trưởng nhóm hoặc Design Lead"]
  P["Bản tiến độ mới thu ngắn hoặc dời mục"] --> W["Cảnh báo khi gửi duyệt và khi duyệt,<br/>lưu danh sách lúc phát hành"]
  W --> N["Công việc đang mở hiện nhãn<br/>cần sửa ngày hoặc giải trình"]
  P -->|"Mục có công việc bị gỡ"| X["Chặn phát hành"]
```

### Biên bản họp tuần và giao việc (Implemented, issue #749)

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  M["Sáng thứ Hai, từ giờ ADMIN cài:<br/>thông báo số việc hoàn thành tuần trước,<br/>việc quá hạn, phiếu chờ duyệt"] --> A["Người có quyền ghi trong đội ngũ<br/>ghi biên bản BB-13 ở mục Họp tuần"]
  A --> B["Mỗi kết luận: Giao việc,<br/>chọn người nhận, người xác nhận, hạn"]
  B --> C{"Kết luận đã có việc?"}
  B -.- Q["FR-097: thêm quyền mặc định<br/>cho Chỉ huy trưởng và QA/QC công trường"]
  C -->|"Có"| D["Trả lại việc đã có,<br/>không tạo việc thứ hai"]
  C -->|"Chưa"| E["Tạo việc CV-01 liên kết hai chiều,<br/>báo người nhận, khóa nội dung kết luận"]
```

## User Scenarios & Testing

### User Story 1 - Tạo và quản lý Dự án dùng chung (Priority: P1)

Nhân viên Kinh doanh hoặc PM tạo Dự án cho một Khách hàng, rồi các phòng ban cùng làm trên Dự án đó.

**Why this priority**: mọi phân hệ khác neo vào Dự án. Thiếu Dự án thì không có khóa truy vết.

**Independent Test**: tạo Dự án với bốn trường công trình, sửa, đổi trạng thái, rồi xóa một Dự án trống. Kiểm tra từng bước với tài khoản có và không có quyền quản lý dự án.

**Acceptance Scenarios**:

1. **Given** người dùng có quyền quản lý dự án, **When** tạo Dự án bằng hộp thoại đầy đủ mà thiếu Địa chỉ, Loại hình, Ngành nghề hoặc Diện tích, **Then** form chặn lưu và nêu trường thiếu.
2. **Given** Dự án tạo nhanh từ Cơ hội chỉ có tên, **When** mở trang chi tiết, **Then** mục Thông tin công trình báo còn thiếu gì và có nút Sửa.
3. **Given** Dự án ở Lập kế hoạch có Cơ hội hoặc Báo giá, **When** người dùng xóa, **Then** server từ chối và gợi ý chuyển Đã hủy.
4. **Given** Dự án chưa có Cơ hội, Báo giá, gói thầu, Hợp đồng hay Hồ sơ thiết kế, **When** đổi Khách hàng, **Then** tài liệu chuyển theo Khách hàng mới. Nếu đã có các bản ghi đó, hệ thống báo số lượng từng loại.
5. **Given** người dùng không có quyền xem mọi dự án, **When** mở danh sách, **Then** chỉ thấy Dự án mình tạo hoặc quản lý.

---

### User Story 2 - Đổi mã dự án có kiểm soát (Priority: P1)

Quản trị hệ thống sửa mã dự án sai trước khi hợp đồng đầu ra được ký.

**Why this priority**: mã in trên hợp đồng và hồ sơ. Đổi sai thời điểm làm hỏng truy vết.

**Independent Test**: đổi mã một Dự án chưa có hợp đồng ký, rồi thử lại sau khi hợp đồng đầu ra chuyển Đã ký.

**Acceptance Scenarios**:

1. **Given** Dự án chưa có hợp đồng đầu ra đã ký, **When** Quản trị hệ thống nhập mã mới 2 đến 40 ký tự và lý do, **Then** mã đổi, Lịch sử thay đổi ghi mã cũ, mã mới, lý do, người đổi, thời điểm, và tìm theo mã cũ vẫn ra Dự án.
2. **Given** Dự án có hợp đồng với khách hàng ở trạng thái Đã ký, Đang thực hiện, Tạm dừng, Đã quyết toán hoặc Đã thanh lý, **When** mở chi tiết, **Then** nút Đổi mã dự án mờ kèm lý do. Server cũng từ chối.
3. **Given** màn hình cũ (người khác vừa sửa), **When** lưu mã mới, **Then** server trả xung đột đồng thời, không ghi đè.
4. **Given** Dự án đã có thư mục Drive, **When** đổi mã, **Then** trang chi tiết hiện trạng thái đổi tên thư mục. Lần đổi lỗi xếp hàng chạy lại mà không tạo thư mục mới.

---

### User Story 3 - Giao việc liên phòng bằng nhóm công việc (Priority: P1)

Người phụ trách Cơ hội, PM, người lập Gói thầu hoặc người có quyền phân công nhóm công việc giao nhóm công việc cho một phòng ban. Trưởng nhóm của phòng nhận việc chia việc, người thực hiện báo xong, người xác nhận độc lập chốt.

**Why this priority**: báo giá, đấu thầu, pháp lý và KPI dựa vào nhóm công việc. Xác nhận độc lập là điều kiện để KPI được tính.

**Independent Test**: tạo nhóm, tạo công việc có KPI, hoàn thành bằng người thực hiện, xác nhận bằng người khác, đóng nhóm.

**Acceptance Scenarios**:

1. **Given** công việc theo dự án hoặc có KPI, **When** không chọn người xác nhận, **Then** server từ chối ("Hãy chọn người xác nhận đầu việc."), và cũng từ chối nếu người xác nhận trùng người thực hiện.
2. **Given** công việc giao cho người khác, **When** người thực hiện hoàn thành, **Then** trạng thái là Chờ xác nhận. Người xác nhận chọn Xác nhận hoặc trả về Đang thực hiện kèm lý do.
3. **Given** công việc có tiền nhiệm chưa xong, **When** người dùng bắt đầu công việc, **Then** server từ chối.
4. **Given** chọn tiền nhiệm tạo vòng phụ thuộc, hoặc cha và con chọn nhau làm tiền nhiệm, **Then** ô chọn loại sẵn các công việc đó và server từ chối nếu vẫn gửi.
5. **Given** công việc cha có việc con, **When** hoàn thành việc cha, **Then** hộp thoại liệt kê việc con đang thực hiện sẽ chuyển Hoàn thành. Việc đã hủy giữ nguyên.
6. **Given** nhóm Hoàn thành, **When** người quản lý chọn Mở lại: Đang thực hiện, **Then** kết quả đã xác nhận, KPI đã xác nhận và checklist tài chính đã duyệt giữ nguyên. Nhóm Đã hủy không mở lại được.
7. **Given** gói Pháp lý có giấy phép chưa cấp hoặc thiếu ngày cấp hoặc tệp, **Then** nút Hoàn thành bị khóa.
8. **Given** gói do PM giao cho phòng Cung ứng, **When** người có quyền quản lý nhóm công việc của chính phòng Cung ứng (không phải người tạo, trưởng nhóm hay PM) bấm Sửa, **Then** được lưu. **When** người có quyền đó ở phòng khác, hoặc nhân viên cùng phòng không có quyền, bấm Sửa, **Then** server từ chối. Cập nhật 12/12/2026.
9. **Given** Trưởng bộ phận Kinh doanh không phải người lập Gói thầu, PM hay chủ Cơ hội, nhưng có quyền `work.packages.assign` và xem được Dự án, **When** bấm Yêu cầu Tài chính rà soát và lưu, **Then** tạo được nhóm. **When** người có quyền phân công không xem được Dự án, hoặc người không có quyền phân công, **Then** server từ chối. Cập nhật 12/12/2026.
10. **Given** hồ sơ Tài chính rà soát hồ sơ thầu hoặc rà soát thương mại sắp gửi duyệt, **When** người gửi mở danh sách người duyệt, **Then** chỉ có người đang hoạt động của phòng Tài chính có quyền duyệt nhóm công việc, không có chính người gửi. **When** người gửi chọn người ngoài phòng Tài chính qua API, **Then** server từ chối `WORK_PACKAGE_FINANCE_APPROVER_NOT_ELIGIBLE`. Cập nhật 12/12/2026.
11. **FR-097.** **Given** đầu việc không thuộc gói Pháp lý, **When** đồng nghiệp cùng phòng không phải người được giao, trưởng nhóm, PM Dự án hay người giữ quyền quản lý nhóm cập nhật tiến độ, **Then** server từ chối `WORK_TASK_OPERATE_FORBIDDEN`.
12. **FR-099.** **Given** gói giá đầu vào, **When** người gửi mở danh sách người duyệt báo giá đầu vào hoặc BOQ, **Then** chỉ có người đang hoạt động giữ quyền xác nhận công việc và quyền duyệt giá, không có tác giả hồ sơ. Chỉ huy trưởng với quyền mặc định không có trong danh sách. **When** gửi một người không giữ quyền duyệt giá qua API, **Then** server từ chối `WORK_PACKAGE_PRICE_APPROVER_NOT_ELIGIBLE`.

---

### User Story 4 - Việc của tôi và nhắc việc quá hạn (Priority: P2)

Mỗi nhân viên thấy việc cần làm, việc chờ mình duyệt, và nhận nhắc khi quá hạn.

**Why this priority**: giảm việc bị bỏ sót. Phụ thuộc User Story 3.

**Independent Test**: tạo việc quá hạn và kiểm tra thông báo ngày đầu, ngày lặp theo chu kỳ N, và lần nhắc thứ hai gửi thêm người giao việc và người giữ quyền nhận nhắc quá hạn.

**Acceptance Scenarios**:

1. **Given** việc chưa xong qua ngày kết thúc kế hoạch, **When** đến ngày quá hạn đầu tiên, **Then** người làm nhận thông báo. Lần thứ n gửi vào ngày quá hạn 1 + (n - 1) x N, N lấy từ Cài đặt (1 đến 30, mặc định 1).
2. **Given** hệ thống tạm ngừng và lỡ lần nhắc, **When** chạy lại, **Then** lần nhắc bị lỡ gửi bù, tối đa một lần mỗi ngày.
3. **Given** người giao lùi ngày kết thúc, **Then** việc đếm lần nhắc bắt đầu lại.
4. **Given** việc cha có việc con, **Then** chỉ việc con được nhắc.
5. **Given** hồ sơ do chính người dùng lập, **When** mở Chờ tôi duyệt, **Then** hồ sơ không xuất hiện.

---

### User Story 5 - Ủy quyền duyệt khi vắng mặt (Priority: P2)

Người duyệt giao quyền duyệt cho người cùng vai trò (cùng phòng nếu vai trò theo phòng) trong một khoảng ngày.

**Why this priority**: tránh tắc luồng duyệt, mà vẫn giữ hạn mức và tách nhiệm vụ.

**Independent Test**: tạo ủy quyền, duyệt thay, kiểm tra giới hạn hạn mức, thu hồi.

**Acceptance Scenarios**:

1. **Given** ngày bắt đầu đã qua, hoặc khoảng ngày trùng ủy quyền khác cùng loại hồ sơ, hoặc người nhận đang ủy quyền cho người khác, **Then** server từ chối.
2. **Given** ủy quyền còn hiệu lực, **When** người nhận duyệt yêu cầu vật tư vượt hạn mức của người ủy quyền, **Then** vẫn chỉ BGĐ duyệt được.
3. **Given** ủy quyền bị thu hồi, **Then** hiệu lực dừng ngay và người nhận không mở được hồ sơ của người ủy quyền.
4. **Given** hồ sơ duyệt thay, **Then** lịch sử ghi "người nhận duyệt thay người ủy quyền", hành động và thời điểm.

---

### User Story 6 - Báo cáo ngày của nhân viên (Priority: P3)

Nhân viên gửi báo cáo ngày theo mẫu QLNS-M05, trưởng bộ phận xem và nhận xét.

**Why this priority**: hỗ trợ giám sát phòng, không đổi tiến độ công việc.

**Independent Test**: gửi báo cáo thiếu kế hoạch ngày mai, gửi đủ, gửi lại, rồi nhận xét bằng trưởng bộ phận.

**Acceptance Scenarios**:

1. **Given** báo cáo thiếu kế hoạch ngày mai, **Then** server từ chối.
2. **Given** trưởng bộ phận chưa nhận xét, **When** nhân viên gửi lại trong ngày, **Then** báo cáo mới thay báo cáo cũ.
3. **Given** người dùng tự nhận xét báo cáo của mình, **Then** server từ chối.
4. **Given** báo cáo được gửi, **Then** tiến độ công việc không đổi.

---

### User Story 7 - Tiến độ tổng dự án theo phiên bản (Priority: P2)

Người giữ quyền lập tiến độ (mặc định Kinh doanh) lập tiến độ tổng dạng WBS các mốc có ngày ở Dự án, gửi duyệt và phát hành (chủ sở hữu chốt 18/12/2026; trước đây spec ghi PM lập). Quyền lập gồm `operations.projects.manage` và `crm.opportunities.manage`; PM không giữ quyền thứ hai nên chỉ duyệt sau khi có hợp đồng đầu ra. Các phòng chọn mốc WBS cho công việc của mình. Từ khi tiến độ phát hành, bảng điều khiển Dự án đối chiếu kế hoạch với thực tế (User Story 11).

**Why this priority**: là khung ngày chung cho công việc phòng ban, thiết kế và thi công.

**Independent Test**: lập nháp, nhập từ MS Project XML và Excel, gửi duyệt, phát hành. Sau đó kéo một công việc phòng ban kết thúc sau mốc và nhập lý do.

**Acceptance Scenarios**:

1. **Given** trước khi ký hợp đồng đầu ra, **When** chọn người duyệt, **Then** người đó phải giữ quyền `approval.schedule.approve` (mặc định Trưởng bộ phận Kinh doanh và Admin). Khi dự án đã có hợp đồng đầu ra ở trạng thái khác Bản nháp và Đã huỷ (từ Đang xem xét trở đi), chỉ PM của dự án duyệt (`ProjectScheduleService`).
2. **Given** phiên bản phát hành trước, **Then** vẫn hiệu lực đến khi bản mới được duyệt. Trả lại cần lý do.
3. **Given** tệp MS Project XML quá 10 MB hoặc quá 500 công việc, hoặc dòng Excel sai, **When** nhập, **Then** server từ chối và chưa lưu gì. Lỗi Excel báo theo số dòng.
4. **Given** mã WBS trùng trong cùng phiên bản (không phân biệt hoa thường) hoặc quá 80 ký tự, **Then** server từ chối.
5. **Given** công việc liên kết bị lệch ra ngoài ngày WBS mới, **When** phát hành, **Then** bản vẫn phát hành, màn hình gửi duyệt và duyệt liệt kê công việc đó và server lưu danh sách (FR-077). **Given** mốc đang được công việc tham chiếu bị xóa, **Then** server từ chối.
6. **Given** phát hành bản mới, **Then** người thực hiện bị ảnh hưởng nhận thông báo kèm ngày mới. Lịch phòng ban không tự đổi ngày.
7. **Given** gửi duyệt hoặc phát hành, **Then** có xem trước email thực tế sẽ gửi; phát hành chỉ có một email, người gửi duyệt ở To, người phát hành và người theo dõi ở CC. Đổi người nhận, nội dung, hoặc quá 15 phút thì xem trước lại.
8. **Given** email lỗi, **Then** gửi lại tự động qua hàng đợi email duyệt chung. Lỗi lần thứ 5 chuyển Cần xử lý (`NeedsAction`), người có quyền cài đặt hệ thống nhận cảnh báo và bấm Gửi lại ở Hàng đợi email (`/admin/email-queue`) (issue #571 giai đoạn 5).

### User Story 11 - Tiến độ liên phòng và bảng điều khiển Dự án (Priority: P2)

Mỗi Dự án có một tiến độ tổng đã phát hành. Các phòng gắn công việc vào mốc WBS (User Story 7). Hệ thống đối chiếu kế hoạch với thực tế trên chính các công việc đó, cảnh báo khi trễ, đưa độ trễ vào KPI của PM và cho người xem Dự án thấy % khối lượng, % tiến độ và mức sớm hoặc trễ so với hợp đồng (issue #644, biên bản họp 12/12/2026 mục 5). Trạng thái: **Implemented**. Thuật ngữ: mục WBS, mốc và hạng mục lá theo FR-064. PM là quản lý dự án; QS là đợt khối lượng nghiệm thu; Upstream là hợp đồng bán ra cho chủ đầu tư; Phòng CM là phòng quản lý thi công (xem `GLOSSARY.md`; nếu thiếu mục nào thì giữ nghĩa ở đây).

**Why this priority**: khách nói mỗi phòng đang lập tiến độ riêng nên trùng, lệch và không đánh giá được; khung chung đã có (User Story 7), còn thiếu phần so sánh và cảnh báo.

**Independent Test**: dùng Dự án có tiến độ đã phát hành và công việc của ba phòng gắn vào ba hạng mục; cập nhật % hoàn thành; mở Dự án và kiểm bảng điều khiển; đổi ngày hệ thống hoặc dữ liệu để vượt ngưỡng và kiểm cảnh báo, thông báo và bản chụp; kiểm KPI của PM.

**Acceptance Scenarios**:

1. **Given** hạng mục lá 01/12 đến 10/12/2026, hôm nay 05/12 và một đầu việc phòng ban liên kết ở 40%, **When** mở bảng điều khiển, **Then** hạng mục hiện kế hoạch 50%, thực tế 40%, trễ 10 điểm (vượt ngưỡng mặc định 5, hiện đỏ kèm chữ "Trễ").
2. **Given** hạng mục lá không có công việc liên kết, **Then** dòng hiện "Chưa liên kết" thay cho 0%, số hạng mục chưa liên kết trên tổng số hiện ở đầu bảng, và hạng mục đó không vào phần trăm toàn dự án; Dự án chưa có hạng mục lá nào liên kết hiện "Chưa có công việc liên kết" và không có cảnh báo trễ.
3. **Given** công việc liên kết ở trạng thái Đã hủy hoặc Vô hiệu, hoặc thuộc nhóm công việc hay bộ hồ sơ thiết kế đã Hủy, **Then** công việc đó không vào trung bình. **Given** công việc gắn vào mốc hoặc mục cha, **Then** nó không vào trung bình và được đếm vào số "chưa tính".
4. **Given** thực tế lớn hơn kế hoạch, **Then** độ trễ âm và dòng hiện "Sớm" kèm số điểm.
5. **Given** Dự án có hợp đồng bán ra đã ký kết thúc 15/02/2027 và tiến độ tổng kết thúc 28/02/2027, **Then** bảng hiện "Trễ 13 ngày so với hợp đồng"; Dự án chưa có khung hợp đồng hiện "Chưa có hạn hợp đồng" thay cho số.
6. **Given** BOQ hợp đồng có 1,000 m³ bê tông và đợt QS hướng chủ đầu tư đã duyệt ghi 500 m³ cùng mã hạng mục, **Then** dòng khối lượng hiện 50%; đợt QS đảo hoặc đã bị thay không được cộng; Dự án chưa có BOQ hợp đồng hiện "Chưa có BOQ hợp đồng", chưa có đợt duyệt nào hiện "Chưa có số liệu"; người không giữ `construction.qs.view` không thấy ô khối lượng.
7. **Given** Dự án Đang thực hiện vừa chuyển từ không trễ sang trễ, **When** bộ chạy nền lưu bản chụp của ngày, **Then** PM và người gửi duyệt bản tiến độ đang phát hành nhận một thông báo; chạy lại trong ngày hoặc ngày sau vẫn trễ thì không nhận thêm; hết trễ rồi trễ lại thì nhận lại.
8. **Given** người không xem được tiến độ tổng của Dự án, **When** gọi API tiến độ liên phòng, **Then** server trả 404 như với tiến độ tổng. **Given** người xem được nhưng Dự án chưa có bản đã phát hành, **Then** server trả 200 với trạng thái `NotPublished` và giao diện báo chưa có tiến độ tổng đã phát hành.
9. **Given** ADMIN gắn chỉ tiêu "Độ trễ tiến độ liên phòng" vào vị trí PM, **When** tính KPI tháng, **Then** điểm lấy độ trễ của bản chụp cuối cùng trong tháng của từng Dự án mà người đó là PM lúc chụp; Dự án sớm tính 0; Dự án không có bản chụp trong tháng không tạo bản ghi.

### User Story 8 - Hồ sơ Thi công thuộc Dự án (Priority: P2)

Phòng CM, BCH và PM làm việc với hồ sơ Thi công theo Dự án, không theo một bộ hồ sơ thiết kế cụ thể. Khách hàng xác nhận (07/12/2026) rằng một Dự án có nhiều loại hồ sơ thiết kế: bản vẽ basic, bản vẽ thiết kế kỹ thuật (kết cấu, ME, kiến trúc), bản vẽ shopdrawing cho từng hạng mục thi công và bản vẽ hoàn công.

**Why this priority**: hiến pháp cấm xây thêm aggregate liên phân hệ trên `DesignProjectId`; một Dự án có nhiều bộ hồ sơ thiết kế thì hồ sơ Thi công không thể thuộc riêng một bộ.

**Independent Test**: chạy backfill trên bản sao dữ liệu có hồ sơ mồ côi và Dự án có hai bộ hồ sơ thiết kế, rồi kiểm số dòng, Dự án và bộ hồ sơ nguồn của từng dòng.

**Acceptance Scenarios**:

1. **Given** Dự án có hai bộ hồ sơ thiết kế, **When** tạo nhiệm vụ thi công, nhật ký, Punch, nghiệm thu, bàn giao hoặc hoàn công, **Then** hồ sơ thuộc Dự án và bộ hồ sơ thiết kế nguồn là tùy chọn.
2. **Given** hồ sơ Thi công chọn bộ hồ sơ thiết kế nguồn của Dự án khác, **When** lưu, **Then** server từ chối.
3. **Given** bộ hồ sơ thiết kế chưa gắn Dự án nhưng hợp đồng của nó có Dự án, **When** chạy chuyển, **Then** bộ hồ sơ được gắn vào Dự án đó trước khi chuyển hồ sơ Thi công.
4. **Given** còn bộ hồ sơ thiết kế có hồ sơ Thi công mà không gắn được Dự án (không có hợp đồng, hợp đồng chưa có Dự án, hoặc Dự án của hợp đồng khác Dự án của bộ hồ sơ), **When** chạy kiểm tra trước migration, **Then** migration dừng, danh sách các bộ hồ sơ đó được in ra để xử lý tay, và hệ thống không tự tạo Dự án.
5. **Given** chuyển xong, **Then** số dòng mỗi loại không đổi, 0 dòng thiếu Dự án, và mỗi dòng có bộ hồ sơ nguồn thì bộ đó cùng Dự án với dòng.
6. **Given** Dự án có hai bộ hồ sơ thiết kế, mỗi bộ có biên bản nghiệm thu đã duyệt và tài liệu hoàn công đã duyệt, **When** mở điều kiện sẵn sàng của bàn giao Dự án, **Then** số nghiệm thu đã duyệt và các hạng mục hoàn công bắt buộc đã đủ được tính trên mọi hồ sơ của Dự án, không theo riêng một bộ.
7. **Given** thành viên đang hoạt động của đội Dự án không phải PM hay trưởng nhóm thiết kế của bộ hồ sơ, **When** mở danh sách nghiệm thu, hoàn công hoặc bàn giao của Dự án, **Then** người đó thấy mọi hồ sơ của Dự án; người ngoài đội không có vai trò xem mọi Dự án thì không thấy.
8. **Given** Dự án có nghiệm thu, hoàn công và bàn giao gắn một bộ hồ sơ thiết kế, **When** xóa bộ hồ sơ đó, **Then** ba loại hồ sơ này còn dưới Dự án, bỏ bộ hồ sơ nguồn, kể cả tệp hoàn công; xóa Dự án thì xóa chúng.

### User Story 9 - Phiếu khiếu nại và bảo hành PH-12 (Priority: P2)

Mọi ý kiến khiếu nại hoặc yêu cầu bảo hành của khách có một phiếu, một người xử lý và chỉ đóng khi khách xác nhận (Q-06, `Gop_y_lap_trinh_v2`; QT-07 bước 1 đến 3 trong `Bo_quy_trinh_quan_ly_cong_viec`; biểu mẫu ISO `KH-M04`). Trạng thái: **Partial**, issue #528. Xem bảng trạng thái đầu tài liệu và FR-095, FR-096, FR-098.

**Why this priority**: Q-06 chỉ cho đóng dự án khi không còn khiếu nại mở (xem FR-057).

**Independent Test**: một nhân viên ngoài đội dự án lập phiếu; người giữ quyền phân công giao cho một người giữ quyền xử lý; người đó trả lời, đóng phiếu có xác nhận của khách; kiểm trạng thái, lịch sử và công việc cải tiến.

**Acceptance Scenarios**:

1. **Given** nhân viên không thuộc đội dự án, **When** lập phiếu có khách hàng, dự án, loại, nội dung, ngày nhận và ảnh, **Then** phiếu được lưu ở trạng thái Mới, người lập thấy phiếu này. Các phiếu khác hiện theo FR-040.
2. **Given** phiếu Mới, **When** phiếu được lập, **Then** mọi người đang hoạt động có quyền phân công, trừ người lập, nhận thông báo kèm đường dẫn tới phiếu.
3. **Given** phiếu Mới, **When** người giữ quyền phân công chọn một người đang giữ quyền xử lý, **Then** phiếu chuyển sang Đã giao cho người đó; người lập phiếu không có trong danh sách chọn, và không ai giữ quyền xử lý thì màn hình nêu quyền ADMIN phải cấp.
4. **Given** phiếu Đã giao, **When** người được giao hoặc người được ủy quyền theo FR-084 chọn giải đáp bằng văn bản hoặc nhập phương án sửa, **Then** phiếu chuyển sang Đang xử lý và lưu cách xử lý đã chọn; người khác không làm được.
5. **Given** phiếu Đang xử lý, **When** người được giao đóng phiếu mà chưa có xác nhận của khách (tệp hoặc ghi chú kèm ngày) hoặc chưa kết luận hợp lý hay không, **Then** server từ chối và nêu mục còn thiếu.
6. **Given** đủ xác nhận và kết luận, **When** người được giao đóng phiếu, **Then** phiếu Đã đóng và có lịch sử người, thời điểm; nếu kết luận hợp lý thì có đúng một công việc cải tiến liên kết với phiếu để ghi nguyên nhân và cách phòng ngừa.
7. **Given** phiếu Đã đóng, **When** khách báo lại và người được giao, người được ủy quyền theo FR-084 hoặc người giữ quyền phân công mở lại kèm lý do, **Then** phiếu về Đã giao, lý do và lịch sử được giữ (cách xử lý và xác nhận của lần đóng trước nằm trong lịch sử), công việc cải tiến cũ không bị xóa; muốn đóng lại phải có tệp hoặc ghi chú xác nhận mới của khách, tệp xác nhận cũ không tính.
8. **Given** người giữ quyền xem phiếu của dự án (mặc định mọi vai trò giữ quyền xem dự án, nên cả đội dự án) hoặc quyền xem mọi phiếu (Trưởng bộ phận Kinh doanh, Ban giám đốc), **When** mở danh sách phiếu, **Then** người thứ nhất thấy mọi phiếu của dự án mình xem được, người thứ hai thấy tất cả; nhân viên khác thấy phiếu mình lập, phiếu giao cho mình và phiếu giao cho người mình đang xử lý thay theo FR-084.

9. **Given** ADMIN đặt số ngày xử lý cho loại phiếu, **When** lập phiếu, **Then** phiếu có hạn bằng ngày nhận cộng số ngày đó và hiện nhãn Quá hạn sau ngày hạn; số ngày là 0 thì phiếu không có hạn và không nhắc.
10. **Given** phiếu chưa đóng đã quá hạn, **When** hệ thống chạy nhắc nhiều lần, **Then** người nhận được đúng một thông báo trong vòng đó; phiếu đóng thì không nhắc; mở lại thì tính hạn mới từ ngày mở lại và có lần nhắc mới.
11. **Given** người xử lý ủy quyền "Xử lý phiếu khiếu nại, bảo hành" cho người cũng giữ quyền xử lý, **When** người được ủy quyền ghi cách xử lý và đóng phiếu trong khoảng ngày, **Then** phiếu lưu người thực hiện thao tác và người được thay; việc cải tiến vẫn thuộc người xử lý.
12. **Given** ủy quyền đã hết hạn, đã thu hồi, hoặc chỉ chọn "Tất cả loại phiếu", **When** người được ủy quyền mở phiếu, **Then** không thấy và không thao tác được phiếu nhờ ủy quyền đó.
13. **Given** người lập phiếu là người được ủy quyền của người xử lý, **When** thao tác thay trên phiếu đó, **Then** server từ chối.
14. **FR-095.** Nhân viên lập phiếu ngày 06/01 cho yêu cầu nhận ngày 03/01. Phiếu được lưu và hiện “Ghi trễ 3 ngày” ở danh sách và chi tiết. Phiếu lập trong ngày nhận không có nhãn. Ngày nhận ở tương lai vẫn bị từ chối.
15. **FR-096.** Khi dùng mặc định, phiếu nhận thứ Sáu có hạn vào thứ Tư. Khi ADMIN đặt 0 cho bảo hành và 8 cho khiếu nại, phiếu bảo hành mới không có hạn và phiếu khiếu nại mới có hạn sau ngày nhận 8 ngày. Phiếu đã lưu giữ hạn đã ghi đến khi mở lại.
16. **Target (FR-098).** **Given** phiếu còn mở có hạn ngày 10/01, **When** người xử lý rút hạn về 08/01 kèm lý do, **Then** phiếu nhận hạn mới và lịch sử ghi 10/01 và 08/01. **When** người đó đẩy hạn sang 12/01 mà không giữ quyền phân công, hoặc ai đó đặt ngày trước ngày nhận hay bỏ trống lý do, **Then** server từ chối.
17. **Target (FR-098).** **Given** phiếu đã đóng, **When** mở lại, **Then** hạn tính lại theo số ngày mặc định từ ngày mở lại; hạn riêng cũ còn trong lịch sử.

### User Story 10 - Bảo hành và đóng dự án: cổng 6 và cổng 7 (Priority: P2)

Dự án chỉ đóng khi đã bàn giao và quyết toán, hết hạn bảo hành, hết công nợ và không còn khiếu nại mở (Q-06 trong `Gop_y_lap_trinh_v2`; QT-06 bước 6 và QT-07 bước 6 trong `Bo_quy_trinh_quan_ly_cong_viec`). Trạng thái: cổng 6 và số tháng bảo hành **Implemented** (issue #529, #742), cổng 7 **Implemented** (issue #529, #742), dự án đã đóng chỉ xem và email duyệt cổng **Implemented**, issue #529. Dự án đã hoàn thành trước thay đổi này giữ nguyên trạng thái.

**Why this priority**: PH-12 đã có (User Story 9), nên đã đếm được khiếu nại mở; còn thiếu hạn bảo hành và cổng đóng dự án.

**Independent Test**: nhập số tháng bảo hành vào hợp đồng bán ra; duyệt đủ nhóm hồ sơ hoàn công và hoàn tất bàn giao; quyết toán hợp đồng bán ra và mua vào; PM trình cổng 6 và chọn người duyệt; người đó duyệt; kiểm hạn bảo hành; thu và trả hết, thanh lý mọi hợp đồng; sau hạn, PM trình cổng 7 và người duyệt đóng dự án; kiểm các mục thiếu ở mỗi bước.

**Acceptance Scenarios**:

1. **Given** hợp đồng bán ra có thi công, **When** nhập số tháng bảo hành từ 0 đến 120, **Then** server lưu; số ngoài khoảng hoặc không phải số nguyên bị từ chối kèm ví dụ.
2. **Given** dự án chưa đủ hồ sơ bàn giao hoặc còn hợp đồng bán ra có thi công chưa quyết toán hoặc thiếu số tháng bảo hành, **When** người giữ quyền trình mở cổng 6, **Then** màn hình liệt kê từng mục thiếu kèm đường dẫn và không cho trình.
3. **Given** đủ điều kiện, **When** người giữ quyền trình chọn một người trong danh sách người giữ quyền duyệt, **Then** đề nghị chờ người đó; người trình và người lập dự án không có trong danh sách; không ai giữ quyền thì màn hình nêu quyền ADMIN phải cấp.
4. **Given** đề nghị chờ duyệt, **When** người được chọn (hoặc người được ủy quyền) duyệt, **Then** cổng 6 đã duyệt ngày 01/03/2027 với bảo hành 12 tháng cho hạn bảo hành 01/03/2028, có lịch sử và bản chụp bằng chứng; trả lại thì phải có lý do và PM trình lại được.
5. **Given** cổng 6 đã duyệt, **When** còn một đợt thu, một đề nghị thanh toán chưa chi, một phiếu khiếu nại mở, chưa hết hạn bảo hành hoặc chưa ghi bài học kinh nghiệm, **Then** cổng 7 không trình được và liệt kê các mục còn thiếu kèm đường dẫn.
6. **Given** đủ điều kiện cổng 7, **When** người được chọn duyệt, **Then** dự án chuyển Hoàn thành trong cùng giao dịch và có lịch sử; người giữ quyền duyệt cổng mở lại được kèm lý do, rồi cổng 7 trình lại được. Dự án Hoàn thành chỉ xem: mọi trường bị từ chối khi sửa cho tới khi mở lại.
7. **Given** cổng 6 đã duyệt, **When** đến trước hạn bảo hành đúng số ngày nhắc trong Cài đặt (mặc định 30), **Then** PM và người sở hữu hợp đồng bán ra có thi công chưa hủy nhận thông báo một lần (FR-059).
8. **Given** dự án có hợp đồng mua vào chưa quyết toán hoặc thanh lý và chưa hủy, **When** người giữ quyền trình mở cổng 6, **Then** màn hình liệt kê từng hợp đồng đó kèm số hợp đồng, lý do và đường dẫn, và server từ chối trình.
9. **Given** đề nghị cổng 6 đang chờ, **When** một hợp đồng mua vào chưa quyết toán xuất hiện trước khi duyệt, **Then** người duyệt thấy số hợp đồng, lý do và đường dẫn ngay trên đề nghị đang chờ, nút Duyệt bị khóa, server từ chối duyệt, đề nghị vẫn chờ và người duyệt trả lại được.
10. **Given** biên bản Sẵn sàng bàn giao, **When** người giữ quyền quản lý bàn giao chọn Chủ đầu tư trả lại và ghi lý do, **Then** biên bản sửa được, cổng 6 nêu mã biên bản kèm đường dẫn, và sau khi gửi lại rồi hoàn tất thì cổng 6 trình được.
11. **Given** dự án đã bàn giao, **When** thêm một nhóm hồ sơ bắt buộc chưa có tài liệu được duyệt hoặc mở một Punch mới, **Then** cổng 6 liệt kê mục thiếu và không cho trình hay duyệt.
12. **Given** mọi hợp đồng bán ra còn hiệu lực chỉ là thiết kế, xin phép hoặc tư vấn và chưa có dấu vết thi công, **When** PM mở cổng 6, **Then** màn hình ghi Không áp dụng, không có nút trình, và cổng 7 không đòi cổng 6 hay hạn bảo hành.
13. **Given** còn một đợt chưa trả ở hợp đồng bán ra hoặc mua vào, hoặc một hợp đồng mới Quyết toán, **When** PM mở cổng 7, **Then** màn hình nêu từng đợt và từng hợp đồng kèm đường dẫn; thanh lý xong cả hai chiều thì trình được.
14. **Given** mọi hợp đồng mua vào đã quyết toán, thanh lý hoặc hủy (hoặc dự án không có hợp đồng mua vào), **When** người được chọn duyệt, **Then** đề nghị lưu người duyệt (người được chọn, cả khi người được ủy quyền bấm; nhật ký ủy quyền giữ người được ủy quyền), thời điểm, bản chụp bằng chứng lúc duyệt và giữ bản chụp lúc trình.

### User Story 12 - Biên bản họp tuần và giao việc từ kết luận (Priority: P2)

PM và trưởng bộ phận tổng hợp đầu tuần, ghi biên bản họp BB-13 và giao việc ngay trên biên bản (QT-08 bước 5, issue #749).

**Why this priority**: kết luận họp không thành công việc thì không theo dõi được. Phụ thuộc User Story 3 và 4.

**Independent Test**: PM ghi biên bản hai kết luận, giao một kết luận cho kiến trúc sư, giao lại lần nữa, sửa biên bản, mở bằng người ngoài dự án, rồi chạy tổng hợp thứ Hai cho một tuần trống và một tuần có việc quá hạn.

**Acceptance Scenarios**:

1. **Given** PM của Dự án, **When** ghi biên bản và giao một kết luận với người nhận, người xác nhận và hạn, **Then** công việc được tạo trong nhóm "Công việc từ biên bản họp", biên bản hiện trạng thái việc và chi tiết việc dẫn về biên bản.
2. **Given** kết luận đã có việc, **When** gửi giao việc lần nữa, kể cả đồng thời, **Then** không có việc thứ hai.
3. **Given** kết luận đã có việc, **When** sửa hoặc xóa kết luận đó, **Then** server từ chối `MEETING_CONCLUSION_LOCKED`. Phần khác sửa được và bản cũ nằm trong lịch sử.
4. **Given** hai người sửa cùng biên bản, **Then** người lưu sau nhận `MEETING_CHANGED`.
5. **Given** người không xem được Dự án, **Then** không đọc được biên bản và tổng hợp. **Given** người xem được Dự án và có quyền ghi nhưng không thuộc đội ngũ, **Then** server từ chối `MEETING_NOT_ON_TEAM`.
6. **Given** tuần không có việc hoàn thành, việc quá hạn hay phiếu chờ, **Then** phần tổng hợp nói tuần chưa có dữ liệu và không gửi thông báo.
7. **FR-097.** PM chọn QA/QC công trường đang hoạt động trong đội và có nhóm phòng ban làm người nhận. PM chọn Chỉ huy trưởng đủ điều kiện trong đội làm người xác nhận. Sau khi QA/QC báo xong, Chỉ huy trưởng xác nhận việc đó. Với quyền mặc định, QA/QC không có trong danh sách người xác nhận.

---

### Edge Cases

- Hai người sửa cùng Dự án hoặc cùng nhóm công việc: server trả xung đột, người dùng tải lại bản mới.
- Hồ sơ Thi công không có bộ hồ sơ nguồn (tạo theo Dự án, hoặc bộ hồ sơ đã bị xóa): vẫn thuộc Dự án, xem và sửa được; Punch nguyên nhân Thiết kế phải chọn bộ hồ sơ.
- Cổng 6 đã duyệt trước khi có các điều kiện mới của issue #742 giữ nguyên, không xét lại; đề nghị còn chờ thì xét theo điều kiện mới khi duyệt. Biên bản đã bàn giao trước đó không bị hỏi lại ghi chú chạy thử, nhưng cổng 6 chưa duyệt thì vẫn đòi đủ nhóm hồ sơ mới. Dự án đã Hoàn thành giữ nguyên. Đề nghị đã duyệt trước đó chỉ có bản chụp lúc trình, không dựng lại được.
- Dự án Hoàn thành hoặc Đã hủy: vẫn xem được hợp đồng, giao dịch, tệp, lịch sử. Dự án Hoàn thành phải mở lại trước khi đổi mã; Dự án Đã hủy không mở lại và không đổi mã được.
- Gắn hợp đồng sau cho nhóm công việc: nhóm tự chuyển sang tab Theo hợp đồng, Dự án giữ nguyên.
- Tải tệp công việc: tối đa 10 tệp mỗi lần, dung lượng theo Cài đặt (mặc định 20 MB). Công việc lưu trước, tệp tải sau, tệp lỗi giữ để thử lại.
- Tải tài liệu dự án: tối đa 20 tệp mỗi lần, dung lượng theo Cài đặt (mặc định 100 MB).
- Xóa nhóm công việc có bằng chứng giá hoặc tài chính đã dùng, kích hoạt pháp lý, hoặc tệp còn lại: bị chặn trong bảng xem trước ảnh hưởng.
- Xóa Dự án xóa cả nhóm công việc của Dự án. Xóa Hợp đồng hoặc Cơ hội nguồn chỉ gỡ liên kết.
- Trưởng bộ phận chưa được gán phòng: không ủy quyền được.

## Clarifications

### Session 2026-12-23 (biên bản họp tuần, issue #749)

Các quy tắc dưới đây do Opus quyết định theo ủy quyền của chủ sở hữu, theo cách hiểu thận trọng nhất của QT-08 bước 5.

- D1: biên bản thuộc một Dự án. Họp phòng ban không gắn Dự án (QT-08 bước 1 cho mã phòng ban) chưa giao.
- D2: ghi biên bản và giao việc cần quyền `operations.meetings.manage` và là PM hoặc thành viên đội ngũ đang hoạt động của Dự án. Mặc định PM, Chủ nhiệm thiết kế và Trưởng bộ phận có quyền này.
- D3: người nhận và người xác nhận chọn trong đội ngũ Dự án và PM, không chọn sẵn ai, không cùng một người.
- D4: một kết luận một việc, kể cả việc đã hủy; muốn giao lại thì thêm kết luận mới. Việc bị xóa vĩnh viễn thì kết luận được giao lại. Biên bản không xóa riêng được.
- D5: chưa có tổng hợp báo cáo ngày theo tuần (CV-02), nên phần này gọi là "Việc hoàn thành tuần trước".
- **FR-097.** Với quyền mặc định, PM chọn được Chỉ huy trưởng hoặc QA/QC công trường đủ điều kiện làm người nhận việc. Chỉ huy trưởng đủ điều kiện có thể xác nhận việc của người khác. QA/QC công trường cần được ADMIN cấp thêm quyền xác nhận để được chọn ở bước đó.
- D6: giờ gửi mặc định 07:00 thứ Hai theo múi giờ hiển thị, ADMIN đổi được. QT-08 ghi "sáng thứ 2" là giá trị đề xuất. Chỉ gửi trong ứng dụng, chỉ Dự án đang thực hiện.

### Session 2026-12-21 (tiến độ con trong khung tiến độ tổng)

Yêu cầu của chủ sở hữu: phòng ban chọn mục trong tiến độ tổng, tạo công việc chi tiết hơn, không được quá thời gian của mục, nếu quá thì cảnh báo và phải giải trình. Chủ sở hữu giao cho Opus quyết định các câu còn lại. Mọi dòng dưới đây là **quyết định ủy quyền 21/12/2026**.

- D1: đầu việc phòng ban và công việc thiết kế được kết thúc sau mốc khi có lý do, không cần duyệt. Quyết định này đảo lời "không được vượt" trong biên bản 31/10/2026; yêu cầu ngày 21/12/2026 mới hơn.
- D2, D9: bản tiến độ mới thu ngắn mục vẫn phát hành; server cảnh báo và lưu danh sách công việc nằm ngoài khung.
- D3: chỉ chặn ngày bắt đầu khi lần lưu đưa nó sớm hơn, đổi mục hoặc tạo mới.
- D3b (Partial, Quyết định ủy quyền 28/12/2026): KPI đúng hạn tính theo ngày kết thúc kế hoạch của chính đầu việc. Công việc phòng ban và thiết kế được kết thúc sau hạn của hạng mục WBS nếu có lý do. Hệ thống cảnh báo, báo PM và lưu lịch sử giải trình. `Target` cho công việc thi công là chỉ lùi hạn qua phiếu gia hạn PH-09. Hiện tại, máy chủ cho phép lùi ngày kết thúc kế hoạch khi sửa công việc trong khung WBS. Số việc phòng ban chỉ là căn cứ cho phần 30% do quản lý đánh giá. Nguồn: Góp ý v2 dòng 178, Bộ quy trình dòng 374 (`docs/Nicon/MoMs/2026-11-19/`).
- D4: lần lưu không đổi mục và không đổi ngày không bị chặn vì khung.
- D5: việc tính trùng công việc cha và con trong % của hạng mục (FR-065) làm ở issue riêng.
- D6. Khi sửa ngày kế hoạch của nhiệm vụ thi công, ngày mới phải nằm trong khung WBS. Quy tắc chỉ lùi hạn qua PH-09 còn `Target` theo D3b.
- D7, D12, D14: Gantt nhóm công việc và Gantt thiết kế xếp công việc dưới mục WBS của tiến độ tổng (chưa có bản phát hành thì Gantt thiết kế nhóm theo giai đoạn); Gantt tiến độ tổng hiện thanh chỉ xem của mọi phòng.
- D8, D13, D15: dòng giải trình ghi cùng giao dịch với công việc; giao diện gửi lưu trước, chỉ hỏi lý do khi server yêu cầu.
- D10: chưa thêm dữ liệu seed cho tiến độ tổng.
- D11: công việc bị bản mới đẩy ra ngoài chỉ hiện nhãn, không chặn.

### Session 2026-12-20 (issue #644)

Chủ sở hữu đã trả lời một câu trong issue (18/12/2026): Kinh doanh lập tiến độ tổng ở Dự án. Ngày 20/12/2026 chủ sở hữu giao cho Opus quyết định thay các câu còn lại và làm không hỏi lại. Các quyết định dưới đây là quyết định ủy quyền đó, và PR ghi rõ để NICON xem lại.

- Q: Ai lập tiến độ tổng, Kinh doanh hay CM? → A: Kinh doanh, ở Dự án (chủ sở hữu, comment ngày 18/12/2026). Code đã đòi hai quyền mà chỉ Kinh doanh giữ; chỉ sửa lời spec.
- Q: Dùng số liệu nào làm "thực tế"? → A (ủy quyền): % hoàn thành của chính công việc các phòng đã gắn vào hạng mục lá, không nhập thêm và không tạo bảng công việc thứ hai. Phương án bị bỏ: ô nhập % riêng trên tiến độ tổng (trùng việc, các phòng lệch nhau, đúng điều khách phàn nàn).
- Q: Hạng mục lá không có công việc liên kết tính thế nào? → A (ủy quyền): hiện "Chưa liên kết" và không vào phần trăm toàn dự án (DESIGN.md: thiếu số thực không phải 0%), kèm số hạng mục chưa liên kết. Phương án bị bỏ: tính 0%, vì tiến độ mới phát hành sẽ báo trễ và phạt KPI của PM ngay khi các phòng chưa kịp liên kết.
- Q: Tính theo ngày lịch hay ngày làm việc, trung bình thường hay có trọng số? → A (ủy quyền): ngày lịch vì tiến độ tổng chưa có lịch làm việc; trọng số bằng số ngày kế hoạch của hạng mục lá để việc dài nặng hơn việc ngắn; mỗi công việc liên kết một phần như nhau trong hạng mục lá.
- Q: Ngưỡng trễ lấy ở đâu? → A (ủy quyền): dùng lại `CmScheduleDelayThresholdPercent` đã có (mặc định 5); không thêm cài đặt, nhãn Cài đặt nói rõ dùng chung.
- Q: % tiến độ theo công việc hay theo % khối lượng như biên bản 12/12 ("Tiến độ được tính theo % khối lượng đã làm")? → A (ủy quyền): hai số hiện cạnh nhau. Độ trễ, cảnh báo và KPI dùng % theo công việc vì nguồn khối lượng chưa được chốt khi đó và `specs/006-procurement-boq` (phiên 17/12/2026) giữ phần này là Target. Đã chốt theo ủy quyền (21/12/2026) ở FR-068; NICON có thể đổi sau.
- Q: % khối lượng lấy từ đâu? → A (ủy quyền; #643 đã chốt BOQ hợp đồng là BOQ thực hiện đã duyệt): đợt QS hướng chủ đầu tư đã duyệt, vì chưa có chỗ nhập khối lượng riêng. Chỉ người giữ quyền xem QS thấy.
- Q: "Sớm hay trễ so với hợp đồng" nghĩa là gì? → A (ủy quyền): hiện độ trễ thực tế so với kế hoạch và số ngày lệch giữa ngày kết thúc tiến độ tổng với hạn hợp đồng; chưa dự báo ngày hoàn thành. Đã chốt theo ủy quyền (21/12/2026) ở FR-067; NICON có thể đổi sau.
- Q: Cảnh báo trễ gửi cho ai và khi nào? → A (ủy quyền): thông báo trong ứng dụng cho PM và người gửi duyệt bản đang phát hành, một lần khi chuyển từ không trễ sang trễ; không email (mọi email phải có mẫu ADMIN chỉnh). Người phụ trách hạng mục trễ chưa được báo riêng.
- Q: KPI nào dùng độ trễ liên phòng? → A (ủy quyền): chỉ tiêu mới `ProjectScheduleDelay` cho PM trong danh mục; không tự đổi trọng số KPI đang có. Phương án bị bỏ: KPI cho từng phòng, vì cần quyết định ai chịu trách nhiệm hạng mục chưa có người phụ trách.
- Q: Lưu lịch sử thế nào? → A (ủy quyền): bản chụp hằng ngày chỉ giữ các số tổng; chi tiết từng hạng mục lá chỉ tính trực tiếp. Phương án bị bỏ: lưu JSON đầu vào mỗi ngày (tăng dữ liệu nhanh, chưa ai cần tính lại).

### Session 2026-12-22 (issue #742)

- Q: Trước khi qua cổng 6, hợp đồng mua vào nào phải quyết toán? A: Mọi hợp đồng mua vào chưa hủy của dự án (thầu phụ, nhà cung cấp, tổ đội) phải đã quyết toán hoặc thanh lý. Chủ sản phẩm chốt 22/12/2026; nguồn QT-06 bước 5 (`Bo_quy_trinh_quan_ly_cong_viec_NICON`). Hợp đồng nháp, đang xem xét, đã duyệt, đã ký, đang thực hiện và tạm dừng đều chặn.
- Q: Cổng 6 giờ đòi quyết toán hợp đồng mua vào, có đổi quyền mặc định để Kế toán hoặc QS ghi quyết toán không? A: Không. Giữ nguyên quyền mặc định (chủ sản phẩm chốt 22/12/2026). Người ghi quyết toán cần quyền `crm.contracts.manage`, cùng quyền `crm.contracts.view.all` hoặc là người phụ trách hợp đồng.
- Q: "Hồ sơ hoàn công đủ" còn đòi gì? → A (quyết định ủy quyền 22/12/2026): thêm hai nhóm bắt buộc "Tài liệu vận hành và bảo trì" (`OperationManual`) và "Hồ sơ pháp lý hoàn công" (`LegalCompletion`). ADMIN tắt được cờ bắt buộc. Không có hồ sơ pháp lý phải nộp thì tải văn bản ghi "không áp dụng" vào nhóm đó và duyệt. Cổng 6 kiểm lại nhóm hồ sơ và Punch tại lúc trình và lúc duyệt.
- Q: Chạy thử liên động có tải ghi thế nào? → A (quyết định ủy quyền 22/12/2026): giữ ô đánh dấu, đổi nhãn "Đã chạy thử liên động có tải, hoặc không áp dụng"; bắt buộc ghi chú ít nhất 3 ký tự khi chuyển Sẵn sàng hoặc Đã bàn giao. Biên bản đã bàn giao không bị hỏi lại.
- Q: Giải tỏa bảo lưu HD-05 kiểm thế nào? → A (quyết định ủy quyền 22/12/2026): không tính số tiền. Hợp đồng Đã thanh lý là bằng chứng, vì thanh lý đã đòi tệp HD-05, ngày thanh lý và mọi đợt đã trả.
- Q: "Công nợ hai chiều bằng 0" tính thế nào? → A (quyết định ủy quyền 22/12/2026): với mọi hợp đồng chưa hủy ở cả hai chiều, mọi đợt đã trả, không còn đề nghị thanh toán mở và hợp đồng Đã thanh lý. Không chặn theo giá trị quyết toán trừ tiền đã trả; bằng chứng lưu giá trị quyết toán và tổng đề nghị đã chi của từng hợp đồng.
- Q: Chủ đầu tư trả lại hồ sơ bàn giao ghi thế nào? → A (quyết định ủy quyền 22/12/2026): trạng thái "Chủ đầu tư trả lại". Từ Sẵn sàng sang trạng thái này (bắt buộc lý do, quyền quản lý bàn giao), sửa được như Nháp, gửi lại thì kiểm lại mọi điều kiện, hoặc Hủy. Sau khi đã ký thì dùng Mở lại.
- Q: Dự án không có thi công thì qua cổng 6 thế nào? → A (quyết định ủy quyền 22/12/2026): mọi hợp đồng bán ra còn hiệu lực là thiết kế, xin phép, thiết kế và xin phép hoặc tư vấn thì cổng 6 không áp dụng (hợp đồng bán ra loại Cung cấp không tạo mới được; dòng cũ loại này được tính như trên); cổng 7 không đòi cổng 6 và hạn bảo hành. Dự án chưa có hợp đồng bán ra, hoặc có hợp đồng Thầu phụ hay Chưa phân loại mà không có hợp đồng thi công, vẫn bị chặn vì thiếu hợp đồng thi công. Cổng 6 chỉ không áp dụng khi dự án cũng không có dấu vết thi công: chưa khởi công (chuẩn bị thi công chưa chuyển Đang thi công), không có biên bản bàn giao chưa hủy, biên bản nghiệm thu đã duyệt hoặc nhật ký công trường đã xác nhận. Có một trong các dấu vết đó mà không còn hợp đồng bán ra có thi công (đã hủy, chuyển dự án khác hoặc xóa) thì cổng 6 vẫn áp dụng và báo thiếu hợp đồng thi công; cổng 7 vẫn đòi cổng 6 và hạn bảo hành (quyết định ủy quyền 23/12/2026).
- Q: Đổi loại hợp đồng bán ra có thi công sau khi ký thì sao? → A (quyết định ủy quyền 22/12/2026): không được. Hợp đồng đã qua Nháp giữ loại có thi công; phạm vi đổi thì lập hợp đồng hoặc phụ lục mới.
- Q: "Hồ sơ ba phần" (công trường, CM, kế toán) có là điều kiện cổng không? → A (quyết định ủy quyền 22/12/2026): không. Biên bản họp 03/10/2026 mô tả đây là hồ sơ thanh toán theo tiến độ, không phải điều kiện cổng; quy tắc kế toán liên quan theo dõi ở issue #527.

### Session 2026-12-23 (issue #748)

Mọi mục dưới đây là quyết định ủy quyền 23/12/2026. Tài liệu NICON không nêu số ngày xử lý, người nhận nhắc hay ủy quyền xử lý khiếu nại; `KH-M04` chỉ có ô "Thời hạn hoàn thành từ ngày đến ngày" cho từng phiếu. Mặc định hạn xử lý và cách ghi trễ được chốt ngày 28/12/2026 tại issue #867.

- Q: Hạn xử lý một phiếu đặt thế nào? A: ADMIN đặt số ngày lịch riêng cho khiếu nại và bảo hành theo FR-082. FR-096 đặt mặc định mới, tính theo ngày lịch.
- Q: Có ô hạn riêng từng phiếu như `KH-M04` không? A: Có, theo FR-098 (quyết định ngày 28/12/2026). Bản đang chạy chưa có ô này. Khi FR-098 giao, nó thay câu "Không nhập hạn riêng từng phiếu" của ngày 23/12/2026.
- Q: Nhắc ai? A: Phiếu Mới: mọi người giữ quyền phân công đang hoạt động. Đã giao hoặc Đang xử lý: người xử lý và người được ủy quyền đang hiệu lực (trừ người lập phiếu). Người xử lý đã nghỉ hoặc mất quyền xử lý: người giữ quyền phân công. Không nhắc cấp trên. Không có ai nhận thì ghi log và chưa đánh dấu đã nhắc.
- Q: Một chu kỳ nhắc là gì? A: Một vòng xử lý, từ lúc lập hoặc mở lại đến lúc đóng; mỗi vòng nhắc một lần, không lặp. Giao lại không mở vòng mới. Mở lại thì hạn bằng ngày mở lại cộng số ngày hiện hành; hạn cũ còn trong lịch sử.
- Q: Ủy quyền xử lý dùng cơ chế nào? A: Ủy quyền duyệt hiện có, thêm loại "Xử lý phiếu khiếu nại, bảo hành". Phải chọn đích danh: "Tất cả loại phiếu" không bao gồm nó, kể cả ủy quyền đã tạo trước đây. Người được ủy quyền phải giữ quyền xử lý lúc tạo và lúc thao tác; người ủy quyền vẫn phải là người xử lý và còn quyền.
- Q: Người được ủy quyền làm được gì? A: Ghi cách xử lý (gồm giao việc sửa), thêm tệp, đóng, mở lại. Không giao phiếu (trừ khi tự có quyền phân công) và không sửa công việc cải tiến. Người lập phiếu không được làm thay trên phiếu của mình.
- **FR-095.** Nhân viên vẫn lập được phiếu sau ngày nhận. Nhãn cho biết phiếu được lập muộn bao nhiêu ngày.

### Session 2026-12-16 (issue #529)

- Q: Dự án có nhiều hợp đồng bán ra có thi công, hạn bảo hành tính theo hợp đồng nào? A: Hợp đồng có hạn muộn nhất: ngày duyệt cổng 6 cộng số tháng lớn nhất.
- Q: Số ngày nhắc trước khi hết bảo hành có cố định không? A: ADMIN chỉnh được, mặc định 30.
- Q: Đề nghị thanh toán nào chặn đóng dự án? A: Mọi đề nghị chưa Đã chi, trừ Từ chối, Huỷ và Đã đảo. Đợt thu: mọi mốc chưa Đã thu.

### Session 2026-12-15

- Q: Việc đang đánh dấu ưu tiên chuyển thành mức nào? A: Cao. Việc còn lại và việc mới là Trung bình.
- Q: Mức nào vào mục Việc ưu tiên? A: Cao và Khẩn cấp.
- Q: Ai đặt và đổi mức? A: Người giao việc và cả người phụ trách.
- Q: Áp dụng cho việc nào? A: Đầu việc phòng ban, công việc tiến độ thiết kế và công việc công trường.

### Session 2026-12-09

- Q: Bộ hồ sơ thiết kế không có hồ sơ Thi công có bắt buộc phải thuộc một Dự án không? → A: Không; cột `OperationalProjectId` giữ cho phép rỗng, gắn được một lần, và chỉ bị chặn khi tạo hồ sơ Thi công trên bộ hồ sơ đó.
- Q: Có cần diễn tập migration Q-16 trên bản sao dữ liệu thật và runbook không? → A: Không; chỉ cần các bài kiểm thử migration và kiểm tra tính năng chạy đúng. FR-029 là Implemented.

### Session 2026-12-08

- Q: Sau bước 3, ai được đổi người phụ trách bàn giao? → A: PM của Dự án và vai trò xem mọi Dự án.
- Q: Khi nghiệm thu thuộc Dự án, ai được tạo biên bản nghiệm thu? → A: Mọi thành viên đang hoạt động của đội Dự án có quyền quản lý nghiệm thu, và vai trò xem mọi Dự án.
- Q: Khi ba loại theo đội Dự án, ai thấy mọi Dự án? → A: Giữ quyền xem tất cả riêng của module: `construction.acceptance.view.all` cho nghiệm thu và hoàn công, `construction.handover.view.all` cho bàn giao. Ở bước 3, "vai trò xem mọi Dự án" nghĩa là quyền này.
- Q: Tiêu đề tài liệu hoàn công không được trùng trong phạm vi nào? → A: Trong Dự án; chỉ kiểm khi tạo hoặc đổi tiêu đề.
- Q: Bản đã duyệt có được xóa không? → A: Không. Chỉ xóa bản chưa duyệt (nghiệm thu Nháp, Bị từ chối, Đã hủy; hoàn công Nháp, Đã hủy theo câu trả lời bên dưới; bàn giao Nháp, Đã hủy); xóa Dự án vẫn xóa hết.
- Q: Bộ lọc "Người phụ trách" của nghiệm thu khớp với ai? → A: Người tạo, người gửi duyệt, người phụ trách nhiệm vụ thi công được gắn, PM của Dự án.
- Q: Tài liệu hoàn công Đã hủy có xóa vĩnh viễn được không? → A: Có, như nghiệm thu và bàn giao: hoàn công xóa được ở Nháp và Đã hủy.
- Q: Vai trò mẫu PM, Quản lý thiết kế và Trưởng bộ phận Thiết kế có giữ quyền xem tất cả và quản lý tất cả nghiệm thu, bàn giao không? → A: Không. Ba vai trò này chỉ thấy và sửa ba loại hồ sơ của Dự án mình ở trong đội, như nhật ký và Punch. Trưởng bộ phận Thi công (Phòng CM) được thêm `construction.handover.view.all`. Migration `ScopeCompletionRecordGrantsToTeam` đổi quyền của dữ liệu đang chạy một lần; ADMIN vẫn cấp lại được trong Vai trò.

## Requirements

### Functional Requirements

- **FR-001** (Partial): Hệ thống MUST yêu cầu Địa chỉ, Loại hình (Xây mới hoặc Cải tạo), Ngành nghề kinh doanh và Diện tích khi tạo hoặc sửa Dự án bằng hộp thoại đầy đủ. Dự án tạo nhanh chỉ cần tên và trang chi tiết báo phần thiếu. Đã giao: form bắt buộc bốn trường. Khoảng trống: server chưa kiểm tra bốn trường này (`OperationalProjectService.ValidateAsync`), trái hiến pháp Principle II.
- **FR-002** (Implemented): Hệ thống MUST đề xuất mã Dự án kế tiếp dạng `PJ-yyyy-nnnn`. Mã nhập tay MUST gồm 2 đến 40 ký tự A-Z, 0-9, `-`, `_`, bắt đầu bằng chữ hoặc số, và không trùng.
- **FR-003** (Implemented): Dự án MUST có năm trạng thái: Planning, Active, OnHold, Completed, Cancelled. Dự án đã có lịch sử nghiệp vụ chỉ chuyển Đã hủy, không xóa. Số dư đầu kỳ, khoản thu kể cả đã đảo và đề nghị đã đảo đều chặn xóa vĩnh viễn (#753, quyết định theo ủy quyền của NICON, 24/12/2026).
- **FR-004** (Implemented): Server MUST giới hạn danh sách theo quyền: mặc định Dự án mình tạo, mình là PM, hoặc mình đang là thành viên đội dự án; toàn bộ khi có quyền xem mọi dự án. Tạo và sửa MUST cần quyền quản lý dự án.
- **FR-005** (Implemented): Đổi mã MUST chỉ dành cho Quản trị hệ thống, trước khi hợp đồng đầu ra ký, có lý do, có kiểm tra xung đột đồng thời, và ghi lịch sử. Hợp đồng nháp, đã hủy và hợp đồng mua vào MUST NOT khóa mã.
- **FR-006** (Implemented): Phân công MUST chọn người phụ trách từ đội dự án. Đổi người phụ trách đánh dấu phân công cũ đã bàn giao, giữ lịch sử, và tạo phân công mới.
- **FR-007** (Implemented): Timeline thanh toán MUST gom đợt thanh toán của mọi hợp đồng trong Dự án. Ngày thực tế là ngày xác nhận trên đợt thanh toán. Chuyển đợt về Chờ hoặc Đã yêu cầu MUST xóa ngày thực tế.
- **FR-008** (Implemented): Nhóm công việc MUST có ba tab: Theo dự án, Theo hợp đồng, Công việc nội bộ. Dự án và phòng nhận việc MUST NOT đổi sau khi tạo.
- **FR-009** (Implemented): Mọi công việc theo dự án và mọi công việc có KPI MUST có người xác nhận khác người thực hiện. Người xác nhận do người giao việc chọn trong danh sách, không điền sẵn (chủ sản phẩm chốt 13/12/2026, thay mặc định trưởng nhóm của 11/12/2026); đó là bước người giao bấm Xong, không phải luồng duyệt (Góp ý v2 câu 4). Người thực hiện MUST NOT tự xác nhận. Việc nội bộ tự giao cho chính mình hoàn thành là xong.
- **FR-010** (Implemented): Công việc MUST có trạng thái Chưa bắt đầu, Đang thực hiện, Chờ xác nhận (`Completed`), Đã xác nhận (`Verified`), Đã hủy. Chỉ công việc Đã xác nhận và có chỉ số KPI được tính KPI. Công việc đã xác nhận MUST NOT mở lại.
- **FR-011** (Implemented): Công việc cha MUST tự tổng hợp tiến độ và trạng thái từ việc con, nhiều cấp. Chỉ việc lá nhận cập nhật tiến độ. Công việc đang gắn KPI MUST bỏ KPI trước khi thêm việc con.
- **FR-012** (Implemented): Nhóm công việc MUST chỉ Hoàn thành khi mọi công việc đã kết thúc và mọi công việc theo dự án đã xác nhận. Nhóm chỉ đóng khi mọi công việc đã xác nhận, trừ việc người phụ trách tự giao cho mình.
- **FR-043** (Implemented): Danh sách Nhóm công việc MUST mở ở dạng Kanban, mỗi cột một trạng thái nhóm (Dự kiến, Đang thực hiện, Hoàn thành, và Đã hủy chỉ khi có nhóm bị hủy), trong mỗi cột nhóm trễ hạn trước. Lọc theo trạng thái thì chỉ còn cột đó. Người dùng MUST đổi được sang dạng lưới thẻ và quay lại; dạng chọn MUST nằm trên địa chỉ (`view=cards`) và giữ nguyên khi quay lại từ chi tiết. Thẻ trên bảng chỉ mở nhóm: đổi trạng thái vẫn qua các bước có kiểm tra của trang chi tiết. Tìm kiếm, bộ lọc và quyền xem MUST giống nhau ở hai dạng; dạng Kanban tải tối đa 100 nhóm mỗi trang; cột, số đếm và thứ tự trễ hạn tính trong trang đang xem.
- **FR-044** (Implemented): Khi đầu việc Đã hoàn thành hoặc Đã hủy được mở lại, hoặc bị người xác nhận trả lại, hệ thống MUST trả tiến độ về đúng phần trăm trước lần hoàn thành gần nhất (trong khoảng 1 đến 99%). Đầu việc hoàn thành khi chưa từng báo tiến độ, hoặc không còn ghi nhận phần trăm cũ, về 1% (chủ sản phẩm chốt 14/12/2026). Máy chủ quyết định phần trăm này, không theo số client gửi.
- **FR-045** (Implemented): Bấm tên đầu việc MUST mở hộp chi tiết ngay trên trang nhóm, không chuyển sang trang khác (chủ sản phẩm chốt 15/12/2026). Mọi liên kết tới đầu việc (Việc của tôi, thông báo, email, việc chờ duyệt) mở cùng hộp đó qua địa chỉ `?taskId=`. Hộp MUST hiện mã, tên, trạng thái, tiến độ, người phụ trách, người xác nhận, thời hạn, mô tả, KPI, việc cha, việc con, việc tiền nhiệm, người theo dõi và tệp đính kèm, kèm đúng các thao tác mà người xem được làm ở danh sách.
- **FR-046** (Implemented): Hộp tạo và sửa đầu việc MUST có công tắc "Tính KPI". Công tắc tắt: không hiện thông tin KPI, đầu việc không ghi nhận KPI, và nhãn người xác nhận cùng trạng thái đã xác nhận không ghi chữ KPI. Công tắc bật: MUST chọn một chỉ số KPI đầu việc đang áp dụng thuộc vị trí KPI của người phụ trách mới lưu được, và người xác nhận là bắt buộc (FR-009); không có chỉ số để chọn thì nói rõ vì sao và ai xử lý được. Công việc cha không bật được (FR-011). Đầu việc đang giữ chỉ số đã tắt hoặc không còn hợp vị trí vẫn lưu được khi không đổi người phụ trách và chỉ số, và form nói rõ; đổi người phụ trách thì phải chọn lại hoặc tắt công tắc (chủ sản phẩm chốt 14/12/2026). Nhóm Công việc nội bộ MUST NOT có công tắc, và máy chủ MUST từ chối chỉ số KPI cho đầu việc nội bộ (spec 009 FR-017).
- **FR-047** (Implemented): Mỗi đầu việc phòng ban MUST có đúng một mức ưu tiên: Thấp, Trung bình, Cao hoặc Khẩn cấp (chủ sản phẩm chốt 15/12/2026), thay ô tích Việc ưu tiên. Việc mới mặc định Trung bình. Khi chuyển đổi, việc đang được đánh dấu ưu tiên thành Cao, việc còn lại thành Trung bình.
- **FR-048** (Implemented): Người được sửa đầu việc theo quy tắc hiện hành và người phụ trách đầu việc (giữ quyền `work.packages.progress`) MUST đổi được mức ưu tiên khi đầu việc Chưa bắt đầu hoặc Đang thực hiện; server MUST từ chối người khác và đầu việc đã kết thúc. Mỗi lần đổi MUST ghi vào lịch sử nhóm công việc.
- **FR-049** (Implemented): Mục Việc ưu tiên của Việc của tôi MUST gồm việc chưa xong mức Cao hoặc Khẩn cấp và công việc thiết kế trên đường găng; việc Khẩn cấp đứng trước việc Cao khi cùng tình trạng hạn.
- **FR-051** (Implemented): Mỗi lần đổi mức ưu tiên của đầu việc phòng ban, công việc thiết kế hoặc công việc công trường MUST kèm lý do (không để trống, tối đa 500 ký tự) và MUST NOT cần duyệt. Server MUST từ chối lần đổi thiếu lý do mà không đổi mức, và ghi một dòng lịch sử gồm mức cũ, mức mới, lý do, người đổi và thời điểm. Lịch sử MUST còn khi việc hoặc người đổi bị xóa, và hộp chi tiết của việc MUST hiện lịch sử, mới nhất ở trên. Tạo việc mới không cần lý do.
- **FR-062** (Implemented): Nút Xóa của Dự án (hàng trong danh sách và trang chi tiết) và của hồ sơ thiết kế MUST luôn hiện, không ẩn theo quyền. Người không có quyền bấm vào thì MUST thấy lý do và người cần nhờ; máy chủ vẫn là nơi kiểm quyền và từ chối. Xóa dự án MUST dùng một quyền riêng `operations.projects.delete`, đủ cho mọi dự án và không xét người quản lý, người tạo hay quyền xem tất cả; mặc định chỉ SUPER_ADMIN và ADMIN giữ, ADMIN cấp thêm ở ma trận quyền. Ngoại lệ có chủ đích: dự án còn hồ sơ Thiết kế (phương án, thiết kế cơ sở, shop drawing, IFC) MUST cần thêm `design.records.hard-delete`, vì xóa cha không được vượt qua cổng của hồ sơ con; xem trước ảnh hưởng MUST báo mục chặn "chưa có quyền xóa hồ sơ thiết kế" ngay từ đầu, và máy chủ từ chối ngay khi bấm xóa (403, mã `DESIGN_RECORDS_DELETE_PERMISSION_REQUIRED`) chứ không đợi tác vụ nền. Xem trước ảnh hưởng chỉ cần quyền xóa, nên người giữ quyền xóa đọc được danh sách ảnh hưởng của mọi dự án. Quyết định 2026-12-20: ADMIN giữ cả hai quyền mặc định, nên ADMIN và SUPER_ADMIN xóa được dự án còn hồ sơ thiết kế.
- **FR-063** (Implemented): Dự án là bản ghi quản lý tập trung nên MUST xóa được từ trang Dự án, không bắt người dùng sang bản ghi khác để gỡ chặn. Xóa dự án cũng xóa yêu cầu cổng đóng dự án, yêu cầu nguồn lực thi công, RFQ (kèm báo giá nhà cung cấp, kết quả chọn thầu và liên kết tài liệu), mọi phiên bản BOQ kể cả đã duyệt, dòng hợp đồng gắn với BOQ đó, yêu cầu vật tư và đánh giá nhà cung cấp ở mọi trạng thái, hồ sơ QA/QC, RFI, đợt QS thi công, lệnh thay đổi (VO), phiếu khiếu nại, hồ sơ trình duyệt công trường và phiếu mẫu vật liệu cùng tệp của chúng trên máy chủ, cùng email duyệt của các bản ghi đó. Báo giá bán dùng BOQ đó vẫn giữ nguyên, chỉ mất liên kết tới BOQ. Thiết bị đang đặt ở dự án trở về kho công ty; lần điều chuyển đang chờ bị huỷ và người nhận được báo; lần đã xong giữ lịch sử nhưng bỏ tham chiếu tới dự án. Mỗi hợp đồng mất dòng (một dòng nhật ký liệt kê các dòng bị gỡ), liên kết báo giá bị xóa, máy trả về kho, lần điều chuyển mất liên kết, nhóm việc mất phiếu khiếu nại gốc và phiếu thanh toán mất đợt QS MUST có một dòng nhật ký hệ thống kèm mã dự án. Còn chặn theo quyết định 2026-12-20: sổ tài chính (thanh toán đã chốt, bút toán điều chỉnh), phiếu kho đã ghi sổ (kể cả của dự án khác trỏ tới dòng của dự án này) và tệp chưa dọn được; còn chặn vì dữ liệu của mô-đun khác: báo giá đang dùng giá đầu vào của gói việc thuộc dự án. Khi cơ sở dữ liệu vẫn từ chối, hộp xóa MUST nói nhóm dữ liệu còn tham chiếu mà không lộ tên bảng. Quyết định 2026-12-20: thẻ máy MUST có một lần điều chuyển đã xác nhận “trả về kho” (ghi chú nêu mã dự án đã xóa) cho mỗi máy trả về.
- **FR-050** (Implemented): Danh sách đầu việc của Nhóm công việc và Việc của tôi (danh sách và bảng) MUST hiện mức ưu tiên bằng chữ và lọc được theo mức. Nhãn chỉ hiện cho Khẩn cấp, Cao và Thấp; hộp chi tiết MUST ghi mức của mọi đầu việc. Lọc trong nhóm công việc MUST giữ các việc cha của việc khớp để không mất cấu trúc.
- **FR-013** (Implemented): Xóa nhóm công việc MUST theo quy trình xóa vĩnh viễn aggregate (hiến pháp, Hard delete): xem trước ảnh hưởng, mã xác nhận, chặn bằng chứng đã dùng. Tệp đính kèm của đầu việc MUST bị xóa khỏi máy chủ ngay trong luồng xóa nhóm hoặc xóa vĩnh viễn đầu việc, không bắt người dùng xóa tay từng tệp trước. Nếu một tệp không xóa được khỏi máy chủ, thao tác MUST dừng và không xóa bản ghi nào, để không còn tệp mồ côi.
- **FR-014** (Implemented): Mục đích nghiệp vụ của nhóm (Cung ứng báo giá đầu vào, Tài chính rà soát thương mại, Tài chính rà soát hồ sơ thầu, Kế hoạch đấu thầu, Pháp lý và xin phép, Công việc chung) MUST quyết định bản ghi gắn kèm và thao tác hiển thị.
- **FR-015** (Implemented): Việc của tôi MUST có hai tab Tổng quan và Tạo và quản lý công việc theo `009-reports-kpi` FR-031 (từ #953), và bộ lọc Liên quan. Ngưỡng sắp đến hạn (1 đến 90 ngày, mặc định 3) và chu kỳ nhắc (1 đến 30 ngày, mặc định 1) MUST đọc từ Cài đặt, không đặt cứng (hiến pháp, Principle III). Lần nhắc quá hạn thứ hai MUST gửi thêm cho người giao việc và mọi người giữ quyền `work.packages.receive-overdue`, không phân biệt phòng (`WorkTaskOverdueReminderService`). Riêng việc thuế (`007-finance` FR-074): lần hai chỉ gửi người giao việc và người giữ cả `work.packages.receive-overdue` và `finance.tax.view`.
- **FR-016** (Implemented): Chờ tôi duyệt MUST liệt kê các loại hồ sơ: báo giá, đánh giá Cổng 1, xác nhận công việc, xem xét hợp đồng, phụ lục, chuyển bước gói thầu, giá đầu vào, rà soát Tài chính và Kế toán, BOQ, yêu cầu vật tư, phát sinh, tiến độ thi công và tổng thể, kế hoạch khối lượng (006 FR-059), đầu việc thiết kế, hồ sơ thiết kế cần góp ý, miễn giấy phép khi khởi công (`004-permits` FR-018). Hồ sơ do chính người dùng lập MUST NOT hiện.
- **FR-017** (Implemented): Ủy quyền duyệt MUST theo các ràng buộc ở User Story 5. Server MUST giữ hạn mức của người ủy quyền khi người nhận duyệt. Ủy quyền bị thu hồi trong lúc người nhận đang quyết định MUST làm quyết định đó thất bại, với mọi quyết định duyệt thay (issue #938).
- **FR-018** (Implemented): Báo cáo ngày MUST bắt buộc kế hoạch ngày mai, chỉ cho ngày hôm nay, và MUST NOT đổi tiến độ công việc. Người gửi MUST thuộc một phòng ban. Quyền nhận xét MUST là quyền riêng (`work.daily-reports.review`), mặc định cấp cho Trưởng bộ phận của mọi phòng, Chủ nhiệm thiết kế, PM và Admin; Trưởng bộ phận chỉ xem báo cáo của phòng mình.
- **FR-019** (Implemented): Tiến độ tổng dự án MUST theo phiên bản, duyệt rồi phát hành, không ghi đè bản đã phát hành. Công việc phòng ban, công việc thiết kế, nhiệm vụ thi công, đề xuất nguồn lực, QA/QC và đợt QS do người dùng tạo hoặc sửa qua biểu mẫu MUST chọn mốc WBS đã phát hành khi Dự án có bản đã phát hành. Đầu việc hệ thống tự tạo (khiếu nại, giấy phép, pháp lý, kế hoạch thầu) chưa có mốc cho tới lần sửa đầu tiên. Lần lưu tạo mới, đổi mốc hoặc đưa ngày bắt đầu sớm hơn MUST có ngày bắt đầu không trước mốc. Ngày kết thúc của đầu việc phòng ban và công việc thiết kế theo FR-073; của nhiệm vụ thi công MUST nằm trong mốc khi lần lưu tạo mới, đổi mốc hoặc đổi ngày. Đề xuất nguồn lực, QA/QC và đợt QS MUST có ngày nằm trong mốc. Lần lưu không đổi mốc và không đổi ngày MUST NOT bị chặn vì khung. Mã WBS MUST bắt buộc, tối đa 80 ký tự, không trùng trong phiên bản. Người lập bản nháp MUST là người giữ cả hai quyền `operations.projects.manage` và `crm.opportunities.manage` (mặc định Kinh doanh), không phải PM (chủ sở hữu chốt 18/12/2026, issue #644; đã giao từ trước, chỉ sửa lời mô tả).
- **FR-020** (Target): Chờ tôi duyệt MUST mở rộng cho biên bản nghiệm thu, nhật ký công trường, giấy phép, đề nghị thanh toán, hồ sơ hoàn công, bản vẽ thi công.
- **FR-021** (Implemented): Mã do hệ thống cấp theo dạng `PJ-yyyy-nnnn`: `nnnn` đặt lại từ 0001 mỗi năm, không chứa loại hợp đồng; chỉ Quản trị hệ thống đổi mã, chỉ trước cổng 3, bắt buộc ghi lý do (câu 2, `docs/Nicon/MoMs/2026-11-19/Gop_y_lap_trinh_v2_NICON_Management_System.md`). Đã giao: mã đề xuất theo dạng này và quy tắc đổi mã (`OperationalProjectCodeAllocator`, `OperationalProjectService`). Mã cấp khi cơ hội qua cổng 1 (câu 1; quyết định 09/12/2026): chuyển Lead thành Cơ hội cấp mã tạm `TMP-yyyy-nnnn` (`LeadService`), bước duyệt cuối của Cổng 1 đổi sang `PJ-yyyy-nnnn` của năm duyệt và ghi lý do vào lịch sử đổi mã (`OperationalProjectCodeAllocator.IssueGateOneCodeAsync`). Mã nhập tay MUST NOT bị ép theo dạng này, vì quy ước mã của NICON có thể đổi; chỉ cần an toàn và không trùng (FR-002; chủ sở hữu quyết định ngày 28/12/2026).
- **FR-022** (Implemented): Tiến độ tổng dự án MUST nhập được từ tệp XML của MS Project hoặc mẫu Excel của hệ thống: cấp công việc, mã WBS, tên, ngày, mốc, quan hệ FS/SS/FF/SF kèm lag và baseline. Hệ thống MUST NOT nhập tài nguyên và chi phí và không đọc trực tiếp tệp `.mpp` (câu 11; `MsProjectXmlImporter`, `MasterScheduleExcelImporter`, tối đa 10 MB và 500 công việc mỗi lần nhập).
- **FR-023** (Partial): Công việc trước hợp đồng MUST nằm ở Dự án, gắn mã dự án và giai đoạn; chỉ mốc thu chi, VO, đợt QS, đề nghị thanh toán và quyết toán mang thêm số hợp đồng (câu 1). Đã giao: nhóm công việc theo dự án khi chưa có hợp đồng; VO luôn thuộc một hợp đồng. Khoảng trống: nhóm công việc vẫn gắn được vào hợp đồng (`DepartmentWorkPackage.ContractId`), trái với câu trả lời "công việc không gắn vào hợp đồng".
- **FR-024** (Partial): Chủ dự án của giai đoạn MUST là người giao việc cho phòng khác: Kinh doanh phụ trách cơ hội ở giai đoạn 1 và 2, PM từ cổng 3. Trưởng bộ phận giao việc trong phòng mình, CHT giao trong BCH. Người nhận chưa có trong đội thì việc vào hàng chờ của trưởng bộ phận phòng nhận (câu 3). Đã giao: PM dự án, Kinh doanh phụ trách cơ hội và người lập gói thầu giao được việc cho phòng ban (`DepartmentWorkPackageService`); hàng chờ trưởng bộ phận có cho RFI và kế hoạch đấu thầu. Khoảng trống: Kinh doanh vẫn giao được việc sau cổng 3; chưa có hàng chờ chung cho mọi việc giao sang phòng khác.
- **FR-025** (Implemented: ba bước đã giao, kiểm thử migration theo FR-029): Hồ sơ Thi công cũ MUST chuyển sang Dự án (Q-16; quyết định của chủ sở hữu 07/12/2026 theo phản hồi khách hàng). Gồm sáu loại: nhiệm vụ thi công, nhật ký công trường, Punch, nghiệm thu, bàn giao và hoàn công. Giấy phép đã chuyển (`PermitChecklistItem.OperationalProjectId`). Hồ sơ Pháp lý đã gắn theo Dự án (`PermitChecklistItem.OperationalProjectId` bắt buộc), không cần chuyển thêm (Quyết định ủy quyền 28/12/2026). Hệ thống MUST NOT thêm trường loại vào bộ hồ sơ thiết kế: bản vẽ basic và kỹ thuật theo bộ môn, shopdrawing theo hạng mục, hoàn công đã là bản ghi riêng, và một Dự án đã có nhiều bộ hồ sơ thiết kế.
- **FR-027** (Implemented: bước 2 cho nhiệm vụ thi công, nhật ký và Punch; bước 3 cho nghiệm thu, hoàn công và bàn giao): Mỗi hồ sơ trong sáu loại trên MUST có `OperationalProjectId` bắt buộc. `DesignProjectId` MUST thành tùy chọn và chỉ nghĩa là bộ hồ sơ thiết kế nguồn; khi có giá trị, bộ đó MUST thuộc cùng Dự án, server từ chối nếu khác. Quyền xem và ghi MUST theo Dự án. Người xử lý Punch và người phụ trách nhiệm vụ thi công MUST thấy được Dự án (đội Dự án hoặc vai trò xem mọi Dự án), nếu không server từ chối với mã `CONSTRUCTION_ASSIGNEE_OUTSIDE_PROJECT`; chỉ kiểm khi đổi người. Hệ thống MUST NOT cho gắn bộ hồ sơ thiết kế nguồn mà người gắn không xem được (mã `DESIGN_PROJECT_NOT_VIEWABLE`), khi tạo và khi xác nhận Punch. Chủ sở hữu chốt hai quy tắc này ngày 07/12/2026 (Implemented ở bước 2). Chủ sở hữu chốt ngày 07/12/2026 (Implemented ở bước 2): nhật ký công trường và Punch chỉ hiện cho đội Dự án (PM, người tạo, thành viên đang hoạt động) và vai trò xem mọi Dự án, thay cho việc ai có quyền cũng thấy mọi Dự án; mọi thành viên đang hoạt động của đội Dự án thấy mọi nhiệm vụ thi công của Dự án, giới hạn theo bộ hồ sơ chỉ còn cho hồ sơ thiết kế; xóa bộ hồ sơ thiết kế MUST gỡ liên kết nhiệm vụ thi công, nhật ký và Punch (giữ lại dưới Dự án, bỏ bộ hồ sơ nguồn) thay vì xóa chúng; xóa Dự án xóa chúng; Punch có nguyên nhân Thiết kế MUST có bộ hồ sơ nguồn để chọn người thiết kế chịu trách nhiệm; nhiệm vụ thi công gắn được bản vẽ IFC đã phát hành của mọi bộ hồ sơ cùng Dự án mà người thao tác xem được. Thiếu Dự án khi tạo trả mã `CONSTRUCTION_PROJECT_REQUIRED`; Punch Thiết kế không có bộ hồ sơ nguồn trả mã `DESIGN_PUNCH_REQUIRES_DOSSIER`. Bước 3 (Implemented): nghiệm thu, hoàn công và bàn giao theo cùng các quy tắc trên. Tạo theo Dự án, bộ hồ sơ nguồn tùy chọn, cùng Dự án và người tạo xem được; danh sách, chi tiết, sửa, chuyển trạng thái và xóa theo đội Dự án cộng quyền xem tất cả của module (`construction.acceptance.view.all` cho nghiệm thu và hoàn công, `construction.handover.view.all` cho bàn giao; ADMIN cấu hình trong Vai trò, chủ sở hữu chốt 08/12/2026). Người ngoài đội chỉ ghi bàn giao (tạo, sửa, chuyển trạng thái, hoàn tất, xóa) khi có thêm `construction.handover.manage.all`; nghiệm thu và hoàn công dùng chính quyền xem tất cả. Xóa bộ hồ sơ thiết kế gỡ liên kết, xóa Dự án xóa chúng. Mọi thành viên đang hoạt động của đội Dự án có quyền quản lý nghiệm thu và vai trò xem mọi Dự án MUST tạo được biên bản nghiệm thu, thay cho giới hạn PM, trưởng nhóm thiết kế của bộ hồ sơ hoặc người phụ trách nhiệm vụ (chủ sở hữu chốt 08/12/2026). Nghiệm thu gắn nhiệm vụ thi công thì nhiệm vụ đó MUST cùng Dự án. Bộ lọc "Người phụ trách" của nghiệm thu khớp người tạo, người gửi duyệt, người phụ trách nhiệm vụ thi công được gắn và PM của Dự án. Chỉ bản chưa duyệt MUST xóa được: nghiệm thu ở Nháp, Bị từ chối, Đã hủy; hoàn công ở Nháp, Đã hủy (chủ sở hữu xác nhận Đã hủy ngày 08/12/2026); bàn giao ở Nháp, Đã hủy. Bản khác trả mã `CONSTRUCTION_RECORD_LOCKED` và UI không hiện nút xóa. Bản đã gửi, đã duyệt, đã lưu trữ, đã bàn giao hoặc mở lại là bằng chứng cho cổng bàn giao: muốn bỏ thì hủy (chủ sở hữu chốt 08/12/2026). Xóa Dự án vẫn xóa hết. Điều kiện sẵn sàng bàn giao (nghiệm thu đã duyệt, hạng mục hoàn công bắt buộc đã duyệt, Punch chưa đóng) MUST tính trên mọi hồ sơ của Dự án, vì mỗi Dự án chỉ có một bàn giao. Tiêu đề tài liệu hoàn công MUST không trùng trong một Dự án (chủ sở hữu chốt 08/12/2026); server chỉ kiểm khi tạo hoặc khi tiêu đề đổi, nên hai tài liệu cùng tiêu đề từ hai bộ hồ sơ trước khi gộp vẫn sửa được các trường khác. Người phụ trách bàn giao MUST thấy được Dự án (`CONSTRUCTION_ASSIGNEE_OUTSIDE_PROJECT`, như người xử lý Punch). Chỉ PM của Dự án và người có `construction.handover.view.all` MUST được đổi người phụ trách bàn giao (mã `HANDOVER_RESPONSIBLE_CHANGE_FORBIDDEN`); trưởng nhóm thiết kế của bộ hồ sơ không còn quyền này, vì bàn giao là việc của Phòng CM và PM (chủ sở hữu chốt 08/12/2026).
- **FR-028** (Implemented: cột `DesignProject.OperationalProjectId` được phép rỗng với bộ hồ sơ không có hồ sơ Thi công; backfill, gắn theo hợp đồng, kiểm tra trước, gắn một lần, từ chối tạo mới, chặn bàn giao thứ hai và quy tắc trùng khóa khi gộp cho cả sáu loại): Migration MUST tự điền Dự án cho hồ sơ Thi công từ Dự án của bộ hồ sơ thiết kế. Bộ hồ sơ chưa gắn Dự án MUST được gắn theo hợp đồng khi hợp đồng có Dự án (không đồng bộ vai trò đội, `Down` không hoàn tác việc gắn). Bộ hồ sơ có hồ sơ Thi công mà không gắn được (không có hợp đồng, hợp đồng chưa có Dự án, hoặc Dự án của hợp đồng khác Dự án của bộ) MUST làm bước kiểm tra trước, chỉ đọc, dừng migration và MUST được liệt kê để xử lý tay; hệ thống MUST NOT tự tạo Dự án. Bộ hồ sơ chưa gắn Dự án mà không có hồ sơ Thi công MUST NOT chặn migration, và cột MUST giữ cho phép rỗng với chúng (chủ sở hữu chốt 09/12/2026: không bắt buộc Dự án cho bộ hồ sơ này; lỗi chỉ phát sinh khi tạo hồ sơ Thi công trên bộ hồ sơ đó). Bộ hồ sơ chưa gắn Dự án MUST gắn được vào một Dự án một lần, bởi người sửa được bộ hồ sơ và xem được Dự án đích (chủ sở hữu chốt 07/12/2026); đổi từ Dự án này sang Dự án khác vẫn bị chặn. Trong lúc chuyển, server MUST từ chối tạo hồ sơ Thi công trên bộ hồ sơ chưa gắn Dự án (mã `DESIGN_PROJECT_WITHOUT_PROJECT`) và từ chối bàn giao thứ hai cho một Dự án. Khi gộp các bộ hồ sơ của một Dự án làm hai hồ sơ cùng loại trùng khóa duy nhất theo Dự án (cùng mã, hai nhật ký cùng ngày, hai bàn giao), migration đặt khóa đó MUST dừng và liệt kê từng cặp; hệ thống MUST NOT tự đổi mã hay tự gộp. Bước 2 dừng với lỗi SQL `51035` và liệt kê từng cặp theo dạng `task <Dự án>/<mã>`, `diary <Dự án>/<ngày>`, `punch <Dự án>/<mã>`. Bước 3 dừng với lỗi SQL `51037` và liệt kê theo dạng `acceptance <Dự án>/<mã>`, `asbuilt <Dự án>/<mã>`, `handover <Dự án>`; người vận hành đổi mã một bản, hoặc xóa một bàn giao hay chuyển nó sang Dự án khác (hủy không đủ vì kiểm tra tính mọi trạng thái), rồi chạy lại. Hai người cùng lấy mã tiếp theo trong một Dự án thì người sau nhận mã `CONSTRUCTION_CODE_CONFLICT` và gửi lại.
- **FR-029** (Implemented: kiểm tra toàn vẹn, `Down` và kiểm thử migration trên dữ liệu dựng sẵn đã giao cho cả ba bước; `Down` của bước 2 và bước 3 dừng với lỗi SQL `51036` và `51038` khi còn hồ sơ không có bộ hồ sơ nguồn): Migration MUST có kiểm đếm trước và sau (số dòng mỗi loại không đổi, 0 dòng thiếu Dự án, bộ hồ sơ nguồn cùng Dự án), diễn tập trên bản sao dữ liệu thật, bản sao lưu và cách quay lại. Đường dẫn cũ theo bộ hồ sơ thiết kế MUST tiếp tục chạy trong thời gian chuyển cho hồ sơ còn bộ hồ sơ nguồn (hiến pháp, Domain guardrails).
- **FR-030** (Implemented): Sửa nhóm công việc MUST mở cho người giữ quyền `work.packages.manage` thuộc phòng đang sở hữu nhóm, ngoài các đường theo quan hệ hiện có (người tạo kiêm trưởng nhóm của gói nội bộ, PM của dự án, người phụ trách Cơ hội, người lập thầu) và Admin. Quyền ở phòng khác MUST NOT mở đường này. Nút Sửa và Bắt đầu/Hoàn thành MUST theo cùng điều kiện (cờ `canManagePackage` từ server). Cập nhật 12/12/2026.
- **FR-031** (Implemented): Tạo nhóm công việc theo Dự án MUST mở cho người giữ quyền `work.packages.assign` xem được Dự án đó, ngoài PM Dự án, người phụ trách Cơ hội và người lập Gói thầu; người khác MUST bị từ chối. Cập nhật 12/12/2026.
- **FR-032** (Implemented): Người duyệt hồ sơ Tài chính rà soát hồ sơ thầu và rà soát thương mại MUST là thành viên đang hoạt động của phòng Tài chính có quyền duyệt nhóm công việc, khác người gửi. Danh sách chọn người duyệt và server (lúc xem trước và lúc gửi duyệt) MUST áp dụng cùng quy tắc, mã lỗi ổn định `WORK_PACKAGE_FINANCE_APPROVER_NOT_ELIGIBLE`. Giá đầu vào của Cung ứng và BOQ giữ nguyên danh sách theo quyền duyệt nhóm công việc và đòi thêm quyền duyệt giá theo FR-099. Cập nhật 12/12/2026 theo kết quả chạy thử luồng đấu thầu (trước đó mọi người có quyền duyệt đều chọn được, kể cả kỹ sư thiết kế).
- **FR-026** (Implemented): Khung ngày của Dự án (M-04) MUST là ngày bắt đầu sớm nhất và ngày kết thúc muộn nhất của các hợp đồng bán ra đã ký (hợp đồng thiếu ngày không đóng góp cho ngày đó). Khi có khung, ngày Dự án MUST lấy từ khung và MUST NOT nhận ngày nhập tay; Dự án chưa có khung giữ ngày nhập tay. Khung MUST cập nhật khi hợp đồng bán ra được tạo ở trạng thái Đã ký, ký, sửa, đổi dự án, huỷ hoặc xoá. Mốc tiến độ tổng thể và hồ sơ thiết kế nằm ngoài khung MUST chỉ hiện cảnh báo kèm số ngày lệch; việc gửi và duyệt vẫn mở.
- **FR-033** (Implemented): Mọi nhân viên đăng nhập có quyền lập phiếu MUST lập được phiếu PH-12 gồm khách hàng, dự án, loại (khiếu nại hoặc bảo hành), nội dung, ngày nhận và ảnh. Khách hàng lấy từ dự án đã chọn, không nhập riêng. Server MUST kiểm từng trường (có mặt, độ dài, ngày nhận không ở tương lai, dự án chưa huỷ) và cấp mã phiếu theo dự án (`PJ-…/KN-01`). Dự án đã hoàn thành vẫn nhận phiếu bảo hành.
- **FR-034** (Implemented): Vòng đời phiếu MUST là Mới, Đã giao, Đang xử lý, Đã đóng; chỉ mở lại từ Đã đóng về Đã giao. Mọi chuyển trạng thái MUST ghi người, thời điểm và lý do khi có, dùng khóa phiên bản để chặn ghi đè.
- **FR-035** (Implemented): Quyền MUST đi qua permission (Nguyên tắc X): lập phiếu, xem phiếu của dự án mình thấy, xem mọi phiếu, phân công và xử lý là năm quyền riêng, có trong ma trận vai trò với nhãn tiếng Việt, cấp mặc định theo bảng phê duyệt của QT-07 (Ban giám đốc phân công; PM xử lý; Trưởng bộ phận Kinh doanh và Ban giám đốc xem mọi phiếu; đội dự án xem phiếu của dự án mình). Server MUST NOT kiểm mã vai trò hay phòng ban.
- **FR-036** (Implemented): Khi phiếu được lập, mọi người đang hoạt động có quyền phân công, trừ người lập phiếu, MUST nhận thông báo. Phân công MUST chọn một người đang hoạt động giữ quyền xử lý, khác người lập phiếu; không ai thỏa thì chặn và nêu quyền ADMIN phải cấp (mã lỗi ổn định).
- **FR-037** (Implemented): Hệ thống MUST chỉ cho người được giao còn quyền xử lý hoặc người được ủy quyền theo FR-084 ghi cách xử lý và đóng phiếu. Khi khách báo lại, cả hai đều được mở lại phiếu kèm lý do. Người giữ quyền phân công MUST được giao hoặc giao lại phiếu chưa đóng và mở lại phiếu đã đóng kèm lý do, kể cả khi người xử lý đã nghỉ hoặc mất quyền. Người lập phiếu MUST NOT xử lý phiếu của chính mình.
- **FR-038** (Implemented): Đóng phiếu MUST có xác nhận của khách (tệp, hoặc ghi chú kèm ngày không ở tương lai) và kết luận khiếu nại hợp lý hay không; thiếu một trong hai thì server từ chối và nêu mục thiếu. Phiếu loại bảo hành MUST giữ kết luận nhưng không bắt công việc cải tiến.
- **FR-039** (Implemented): Khi đóng phiếu khiếu nại kết luận hợp lý, hệ thống MUST tạo đúng một công việc cải tiến liên kết với phiếu, giao cho người đã xử lý; người đóng phiếu MUST chọn hạn hoàn thành (không trước ngày nhận), và đổi hạn được ở công việc cải tiến; người đó ghi nguyên nhân, cách phòng ngừa, rồi đánh dấu xong; đánh dấu xong MUST có cả nguyên nhân, cách phòng ngừa và kết quả kiểm tra hiệu quả (QT-12: "nguyên nhân, hành động khắc phục, người làm, hạn, kiểm tra hiệu quả"). Đóng lại sau khi mở lại MUST NOT tạo trùng. Khi kết luận vẫn hợp lý và công việc cải tiến chưa xong, công việc đó MUST chuyển sang người đang được giao xử lý phiếu ở lần đóng sau, kể cả khi người được ủy quyền đóng thay (FR-085; quyết định ủy quyền 23/12/2026); nếu lần sau kết luận không hợp lý hoặc công việc cải tiến đã xong thì giữ nguyên chủ cũ. Đã đánh dấu xong thì lưu lại không bỏ dấu xong. Ngày khách xác nhận MUST NOT trước ngày nhận. Công việc cải tiến MUST đồng thời là một việc CV-01 giao cho chủ việc (hiện trong Việc của tôi, đổi chủ khi chủ việc đổi); đánh dấu xong MUST hoàn thành việc CV-01 đó. Hoàn thành việc CV-01 ở màn hình Công việc không đánh dấu xong công việc cải tiến: người làm vẫn ghi ba mục chữ ở phiếu.
- **FR-041** (Implemented): Khi người xử lý chọn Lập phương án sửa, hệ thống MUST bắt chọn một người thực hiện trong đội dự án đang hoạt động (hoặc chính người xử lý) và một hạn hoàn thành không trước ngày nhận; không ai được chọn sẵn. Hệ thống MUST tạo một việc CV-01 giao cho người đó, người xử lý là người xác nhận (tự giao cho mình thì không cần xác nhận), thông báo cho người nhận việc, và ghi lại phương án ở lần ghi sau MUST cập nhật việc đang mở thay vì tạo thêm (chỉ báo người nhận khi đổi người). Hạn MUST không trước ngày nhận và không ở quá khứ. Chọn lại Giải đáp bằng văn bản MUST hủy việc đang mở; giao lại phiếu MUST đổi người xác nhận việc đang mở sang người xử lý mới. Việc cải tiến chỉ có một việc CV-01 trong suốt đời phiếu, kể cả khi đã hoàn thành ở màn hình Công việc. Việc nằm trong nhóm công việc "Xử lý khiếu nại và bảo hành" của dự án, tạo khi chưa có; nhóm lấy nhóm phòng ban của người xử lý, không kiểm phòng ban.
- **FR-042** (Implemented): Ảnh và tệp xác nhận của phiếu MUST vào hàng đợi tài liệu dự án, loại thư mục Bàn giao và bảo hành, để quy trình bền vững hiện có đồng bộ lên thư mục Drive `08_BanGiao_BaoHanh`. Cơ sở dữ liệu là bản gốc; lỗi Drive hiện ở tài liệu dự án và thử lại được.
- **FR-040** (Implemented): Danh sách và chi tiết MUST giới hạn theo FR-035: mỗi người thấy phiếu mình lập, phiếu giao cho mình và phiếu giao cho người mình đang xử lý thay theo FR-084. Người có quyền xem phiếu dự án còn thấy phiếu của dự án mình xem được. Người có quyền xem mọi phiếu thấy tất cả. Chữ hiển thị MUST có đủ bốn ngôn ngữ.
- **FR-082** (Implemented): ADMIN MUST đặt được số ngày xử lý cho phiếu khiếu nại và phiếu bảo hành (số nguyên 0 đến 365; 0 là không đặt hạn). Server MUST lưu hạn trên phiếu khi lập (ngày nhận cộng số ngày) và khi mở lại (ngày mở lại cộng số ngày, theo múi giờ công ty), ghi hạn hiện hành vào lịch sử, và đánh dấu Quá hạn khi phiếu chưa đóng và hôm nay sau hạn. Phiếu lập trước khi có quy tắc này không có hạn cho đến khi được mở lại.
- **FR-083** (Implemented): Phiếu chưa đóng, dự án chưa hủy, đã quá hạn MUST được nhắc đúng một lần mỗi vòng: người xử lý và người được ủy quyền đang hiệu lực; phiếu Mới hoặc người xử lý không còn quyền thì người giữ quyền phân công. Thông báo và dấu đã nhắc MUST lưu cùng một lần ghi. Đóng phiếu dừng nhắc; mở lại xóa dấu đã nhắc và đặt hạn mới.
- **FR-084** (Implemented): Ủy quyền loại "Xử lý phiếu khiếu nại, bảo hành" MUST chọn đích danh, người nhận MUST giữ quyền xử lý, và chỉ có hiệu lực trong khoảng ngày, chưa thu hồi, khi cả hai người còn hoạt động và còn quyền xử lý. Trong thời gian đó người nhận MUST thấy phiếu đang giao cho người ủy quyền và được ghi cách xử lý, thêm tệp, đóng, mở lại; MUST NOT giao phiếu hay sửa công việc cải tiến; MUST NOT làm thay trên phiếu do chính mình lập (`COMPLAINT_DELEGATE_IS_AUTHOR`).
- **FR-085** (Implemented): Mỗi thao tác làm thay MUST lưu cả người làm và người được thay cùng lần ghi với thay đổi. Lịch sử phiếu ghi người thực hiện sự kiện. Mục “Xử lý thay” dưới lịch sử trong chi tiết phiếu và trang Ủy quyền duyệt hiển thị cả hai người. Người xem được phiếu theo FR-040 thấy mọi lần xử lý thay trên phiếu. Hai bên ủy quyền vẫn xem được các lần làm thay của mình. Việc sửa và công việc cải tiến vẫn tính cho người xử lý, không cho người được ủy quyền.

- **FR-052** (Implemented): Hợp đồng bán ra MUST có trường số tháng bảo hành, số nguyên từ 0 đến 120, để trống khi chưa nhập; hợp đồng mua vào không có trường này. Server MUST kiểm khoảng và kiểu (issue #529).
- **FR-053** (Implemented; (c) đến (f) từ issue #742, quyết định ủy quyền 22/12/2026): Cổng 6 chỉ trình và duyệt được khi dự án ở trạng thái Đang thực hiện, (a) có ít nhất một biên bản bàn giao đã bàn giao và không còn biên bản chưa bàn giao, và (b) có ít nhất một hợp đồng bán ra có thi công còn hiệu lực, mọi hợp đồng như vậy đã quyết toán hoặc thanh lý và đều có số tháng bảo hành. Hợp đồng có thi công là: Thi công, Thiết kế và thi công, Cấp phép và thi công, Thiết kế cấp phép và thi công. Thêm (c): mọi hợp đồng mua vào chưa hủy của dự án phải đã quyết toán hoặc thanh lý; dự án không có hợp đồng mua vào thì (c) đạt. (d) Mọi nhóm hồ sơ hoàn công bắt buộc có tài liệu Đã duyệt hoặc Lưu trữ, và không còn Punch chưa xác minh (trừ Đã hủy); cả hai đọc lại tại cổng. Không có nhóm bắt buộc nào thì cổng 6 cũng chặn, như khi hoàn tất bàn giao. (e) Không còn biên bản bàn giao ở trạng thái Chủ đầu tư trả lại. (f) Khi dự án có hợp đồng bán ra còn hiệu lực và mọi hợp đồng đó là Thiết kế, Xin phép, Thiết kế và xin phép hoặc Tư vấn (kể cả dòng cũ loại Cung cấp), cổng 6 không áp dụng: server chỉ trả mục "không áp dụng" và không nhận trình. Cổng 6 chỉ không áp dụng khi dự án cũng không có dấu vết thi công: chưa khởi công (chuẩn bị thi công chưa chuyển Đang thi công), không có biên bản bàn giao chưa hủy, biên bản nghiệm thu đã duyệt hoặc nhật ký công trường đã xác nhận. Có một trong các dấu vết đó mà không còn hợp đồng bán ra có thi công (đã hủy, chuyển dự án khác hoặc xóa) thì cổng 6 vẫn áp dụng và báo thiếu hợp đồng thi công; cổng 7 vẫn đòi cổng 6 và hạn bảo hành (quyết định ủy quyền 23/12/2026). Biên bản bàn giao chỉ sang Sẵn sàng hoặc Đã bàn giao khi có ghi chú chạy thử ít nhất 3 ký tự; bộ lọc và số đếm Sẵn sàng dùng cùng điều kiện đó. Hợp đồng bán ra có thi công đã qua Nháp MUST NOT đổi sang loại không có thi công hay đổi chiều (mã `CONTRACT_SCOPE_LOCKED`; quyết định ủy quyền 22/12/2026), để không bỏ qua được cổng 6 và hạn bảo hành. Server MUST liệt kê mọi mục thiếu, mỗi lý do của mỗi hợp đồng chưa đạt là một dòng có số hợp đồng, kèm đường dẫn khi có bản ghi để mở (dự án không Đang thực hiện thì không có); kiểm khi trình và kiểm lại khi duyệt. Việc kiểm lại, quyết định và bản chụp nằm trong cùng một giao dịch. Hợp đồng mua vào mở sau khi cổng 6 đã duyệt không mở lại cổng 6, nhưng chặn cổng 7 (FR-057, điều kiện hoàn thành về hợp đồng).
- **FR-054** (Implemented): Người giữ quyền trình cổng MUST chọn một người đang hoạt động và giữ quyền duyệt cổng; người trình và người lập dự án không được chọn; không ai đủ điều kiện thì MUST chặn trình và nêu quyền ADMIN phải cấp (Nguyên tắc X). Mỗi dự án chỉ có một đề nghị đang chờ cho mỗi cổng.
- **FR-055** (Implemented; bản chụp lúc duyệt từ issue #742): Chỉ người được chọn hoặc người được ủy quyền đang hiệu lực MUST duyệt hoặc trả lại. Trả lại MUST có lý do. Khi người được ủy quyền quyết định, đề nghị ghi người quyết định là người được chọn (người ủy quyền), còn nhật ký ủy quyền giữ người được ủy quyền. Duyệt MUST ghi người, thời điểm và bản chụp bằng chứng tại lúc duyệt (cổng 6: biên bản bàn giao, số nhóm hồ sơ hoàn công và Punch, hợp đồng bán ra và mua vào kèm số tháng bảo hành, giá trị quyết toán và, với hợp đồng mua vào, tổng đề nghị đã chi; cổng 7: hạn bảo hành, đợt thu, đợt trả, hợp đồng, đề nghị thanh toán, khiếu nại; cả hai cổng: các mục đã kiểm), và MUST giữ bản chụp lúc trình; khi đề nghị đang chờ mà còn mục thiếu, màn hình MUST hiện từng mục, kèm đường dẫn khi có bản ghi để mở (dự án không Đang thực hiện, cổng 6 chưa duyệt và chưa hết hạn bảo hành không có), khóa nút Duyệt và vẫn cho trả lại; đề nghị MUST xuất hiện trong Chờ tôi duyệt của người duyệt.
- **FR-056** (Implemented): Hạn bảo hành của dự án MUST bằng ngày duyệt cổng 6 cộng số tháng bảo hành lớn nhất trong các hợp đồng bán ra có thi công (chủ sở hữu chốt 16/12/2026). Hạn MUST tính bằng tháng lịch, cuối tháng thì lấy ngày cuối của tháng đích.
- **FR-057** (Implemented; công nợ hai chiều và thanh lý từ issue #742, quyết định ủy quyền 22/12/2026): Cổng 7 chỉ trình được khi cổng 6 đã duyệt và đã quá hạn bảo hành (dự án không áp dụng cổng 6 thì bỏ qua hai điều kiện này), mọi đợt thanh toán của hợp đồng chưa hủy ở cả hai chiều đã trả, mọi hợp đồng chưa hủy đã thanh lý (Quyết toán chưa đủ), mọi đề nghị thanh toán của dự án đã chi (trừ Từ chối và Huỷ; chủ sở hữu chốt 16/12/2026), không còn phiếu PH-12 mở và đã ghi bài học kinh nghiệm (ghi trong hộp thoại trình cổng 7, bắt buộc, tối thiểu 3 ký tự). Server MUST liệt kê mọi mục thiếu, kèm đường dẫn khi có bản ghi để mở, kể cả từng điều kiện hoàn thành sẵn có của dự án (hợp đồng, phân công, BOQ, vật tư, kho, tiến độ và dự án thiết kế, thi công, bàn giao), và kiểm lại khi trình và khi duyệt.
- **FR-058** (Implemented): Dự án MUST chỉ chuyển Hoàn thành qua cổng 7; sửa trạng thái trực tiếp sang Hoàn thành bị từ chối với mã `PROJECT_COMPLETE_VIA_GATE_7` kèm hướng dẫn (Implemented). Người giữ quyền duyệt cổng mở lại kèm lý do và giữ lịch sử; mở lại dùng quyền duyệt cổng thay cho quyền quản lý dự án (Implemented). Dự án Hoàn thành chỉ xem (Implemented): server từ chối sửa mọi trường của dự án (tên, khách hàng, quản lý, ngày, ghi chú, trạng thái) và đổi mã, với mã `PROJECT_CLOSED_READ_ONLY`; màn hình ẩn nút Sửa và Đổi mã và nói cách mở lại. Quy tắc chỉ áp cho bản ghi dự án; đội ngũ, tài liệu và hợp đồng của dự án là bản ghi riêng và theo quy tắc riêng. **Partial** ([#739](https://github.com/daonguyen1610/Nihome31042025/issues/739), đã viết kiểm tra trên máy chủ): Dự án Hoàn thành của khách hàng đã lưu trữ chỉ mở lại được sau khi khôi phục khách hàng (`002-crm-sales` FR-055). Khách hàng khôi phục được bất kỳ lúc nào (`002-crm-sales` FR-056). Phiếu PH-12 vẫn lập và mở lại theo FR-033 và FR-037.
  - Đối chiếu nguồn cho phần khách hàng đã lưu trữ, 28/12/2026: **giữ**. Tình huống: Ban giám đốc mở lại một Dự án Hoàn thành mà khách hàng đã lưu trữ. [Procore, ngừng dùng công ty](https://v2.support.procore.com/product-manuals/directory-company/tutorials/inactivate-a-company-in-the-company-directory) không cho chọn công ty đã ngừng dùng cho đến khi dùng lại, nên khôi phục khách trước là phù hợp. Lý do bỏ hạn khôi phục cho Khách hàng ghi tại `002-crm-sales` FR-056.
- **FR-059** (Implemented): PM và người sở hữu hợp đồng bán ra có thi công chưa hủy MUST nhận thông báo một lần cho mỗi lần duyệt cổng 6, từ ngày còn không quá số ngày nhắc đến hạn bảo hành (bộ nhắc chạy mỗi 5 phút nên bù được khi lỡ một lần). Nếu không có người nhận, hệ thống MUST ghi cảnh báo, giữ cổng ở trạng thái chưa nhắc và thử lại trong thời gian nhắc, kể cả ngày hết hạn. Hệ thống MUST NOT nhắc khi dự án đã hủy hoặc hoàn thành. Bảo hành 0 tháng hết hạn ngay ngày duyệt nên không nhắc. Số ngày nhắc là giá trị ADMIN chỉnh trong Cài đặt, mặc định 30, có hiệu lực ngay, không cần triển khai lại (Nguyên tắc III; chủ sở hữu chốt 16/12/2026).
- **FR-060** (Implemented): Quyền MUST là hai quyền trong danh mục: trình cổng và duyệt cổng. Mặc định PM giữ quyền trình, Ban giám đốc giữ quyền duyệt. Không kiểm mã vai trò hay phòng ban (Nguyên tắc X).
- **FR-061** (Implemented): Cổng 6 và cổng 7 MUST gửi email duyệt qua hàng đợi chung của issue #571, như các luồng duyệt khác: email yêu cầu gửi người duyệt đã chọn và người được ủy quyền, CC người trình; email kết quả (duyệt hoặc trả lại kèm lý do) gửi người trình, CC người quyết định và người duyệt thay. Mỗi email có công tắc ADMIN ở `/admin/email-templates`, mặc định bật. Người duyệt thiếu email hợp lệ bị chặn ở danh sách chọn và ở server (`400 APPROVAL_EMAIL_MISSING`, nêu tên) khi email yêu cầu đang bật. Bài học kinh nghiệm hiện trong email yêu cầu cổng 7 và trong trạng thái đã đóng của dự án. Email nhắc bảo hành (FR-059) vẫn chỉ gửi trong ứng dụng.
- **FR-064** (Implemented): Thuật ngữ: "mục WBS" là một dòng của bản tiến độ tổng; "mốc" là mục WBS đánh dấu mốc; "hạng mục lá" là mục WBS không phải mốc và không có mục con. Với Dự án có bản tiến độ tổng đã phát hành, hệ thống MUST chỉ tính trên hạng mục lá của bản đó. % kế hoạch của hạng mục lá bằng (hôm nay trừ ngày bắt đầu cộng 1) chia (ngày kết thúc trừ ngày bắt đầu cộng 1), nhân 100, kẹp từ 0 đến 100, tính theo ngày lịch vì tiến độ tổng chưa có lịch làm việc (dùng lại `CmScheduleMath.Planned` với mọi ngày là ngày làm việc). "Hôm nay" MUST theo múi giờ hiển thị ADMIN cấu hình (`DisplaySettings.TodayAsync`), không đặt cứng. Hệ thống MUST NOT đổi ngày của tiến độ gốc (issue #644).
- **FR-065** (Implemented): % thực tế của hạng mục lá MUST là trung bình % hoàn thành của mọi công việc gắn đúng vào hạng mục đó và còn hiệu lực, mỗi công việc một phần như nhau: đầu việc phòng ban (trừ Đã hủy, Vô hiệu, và trừ khi nhóm công việc đã Hủy), công việc tiến độ thiết kế (trừ khi bộ hồ sơ thiết kế đã Hủy), nhiệm vụ thi công (trừ Đã hủy). Công việc đã Xong hoặc Đã xác nhận tính 100%. Công việc gắn vào mốc hoặc mục cha MUST NOT vào phép tính; màn hình MUST hiện số công việc đó là "gắn vào mục cha hoặc mốc, chưa tính". Hạng mục lá không có công việc MUST hiện "Chưa liên kết" thay cho 0%, MUST NOT vào trung bình toàn dự án, và màn hình MUST hiện số hạng mục chưa liên kết trên tổng số hạng mục lá. Đề xuất nguồn lực, hồ sơ QA/QC và đợt QS cũng chọn mục WBS nhưng không có % hoàn thành, nên không vào phép tính.
- **FR-066** (Implemented): % kế hoạch và % thực tế toàn dự án MUST là trung bình có trọng số của các hạng mục lá đã liên kết, trọng số bằng số ngày kế hoạch (kết thúc trừ bắt đầu cộng 1). Dự án chưa có hạng mục lá nào đã liên kết MUST hiện "Chưa có công việc liên kết" thay cho số. Độ trễ MUST bằng % kế hoạch trừ % thực tế, tính bằng điểm phần trăm, như tiến độ thi công (`specs/005-construction` FR-005); âm nghĩa là sớm. Trễ MUST là độ trễ lớn hơn ngưỡng `SiteSettings.CmScheduleDelayThresholdPercent` (mặc định 5, ADMIN chỉnh ở Cài đặt; một giá trị dùng chung cho thi công và tiến độ liên phòng nên nhãn và hướng dẫn ở Cài đặt MUST nói cả hai nơi dùng). Hạng mục lá cũng áp cùng quy tắc. Độ trễ MUST được làm tròn một chữ số thập phân, như màn hình hiển thị, trước khi so với ngưỡng, để số thấy trên màn hình và trạng thái không mâu thuẫn. Màn hình MUST hiện ngưỡng đang dùng. Trọng số bằng số ngày là quyết định ủy quyền (xem Clarifications), không phải số do khách đưa.
- **FR-067** (Implemented): Dự án MUST hiện hai thông tin so với hợp đồng. (a) Độ trễ của FR-066, là mức sớm hoặc trễ thực tế so với kế hoạch. (b) Số ngày lệch giữa ngày kết thúc muộn nhất của bản tiến độ tổng đã phát hành và ngày kết thúc khung hợp đồng của Dự án (FR-026, `ContractFrameAsync`); Dự án chưa có khung hợp đồng MUST hiện "Chưa có hạn hợp đồng" thay cho số, MUST NOT lấy ngày nhập tay làm hạn hợp đồng. Hệ thống không dự báo ngày hoàn thành (quyết định ủy quyền của chủ sở hữu, 21/12/2026: hai thông tin trên là câu trả lời cho "sớm hay trễ so với hợp đồng"). Số ngày lệch bằng ngày kết thúc muộn nhất của mọi mục trong bản đã phát hành trừ ngày kết thúc khung; dương hiện "Trễ N ngày", âm hiện "Sớm N ngày", bằng 0 hiện "Đúng hạn hợp đồng".
- **FR-068** (Implemented): % khối lượng MUST lấy từ dòng của đợt QS hướng Upstream (hợp đồng bán ra cho chủ đầu tư) đã được PM duyệt, hoặc Phòng CM duyệt theo luồng cũ (`CmApproved`), còn hiệu lực (`RecordState` Đang hiệu lực, `IsActiveLineage`) và không phải đợt đảo (`AdjustmentKind` khác Reversal, như `ContractExecutionProgressService`). Khối lượng đã làm của một mã hạng mục là tổng `Quantity` các dòng đó (không cộng Khối lượng chờ VO), khớp với dòng BOQ hợp đồng theo mã không phân biệt hoa thường (cùng cách SQL Server nhóm mã) và cùng đơn vị tính (bỏ qua hoa thường và khoảng trắng hai đầu; hệ thống không quy đổi đơn vị, nên dòng QS khác đơn vị không được cộng vào và bị báo là không khớp) (`QsBoqAllowance.LoadContractBoqAsync`, cùng nguồn với hạn mức thu tiền). Mỗi hạng mục theo mã và đơn vị có khối lượng hợp đồng hiện hành theo `006-procurement-boq` FR-049; tỷ lệ bằng khối lượng đã làm chia khối lượng hiện hành, kẹp tối đa 100%; hạng mục có khối lượng hiện hành không dương bị bỏ qua. Toàn dự án là trung bình có trọng số theo khối lượng hiện hành nhân đơn giá BOQ, tính trên mọi dòng của mọi bảng so sánh (`006-procurement-boq` FR-048); khi bảng tách theo hợp đồng thì đợt của hợp đồng không có BOQ riêng không được tính; đơn giá lấy theo `006-procurement-boq` FR-050 và dòng không có đơn giá bị bỏ khỏi trọng số, và nếu không dòng nào có đơn giá thì mỗi dòng nặng như nhau. Ví dụ: dòng A 1,000 m³ giá 2 và đã làm 500 m³ (50%), dòng B 100 m² giá 10 và đã làm 100 m² (100%): trọng số 2,000 và 1,000, kết quả (2,000×50% + 1,000×100%) chia 3,000 bằng 66.7%. Mã trong đợt QS không có ở BOQ và VO, hoặc có nhưng khác đơn vị tính, MUST không được tính và MUST hiện số mã không khớp. Dự án chưa có BOQ hợp đồng MUST hiện "Chưa có BOQ hợp đồng"; chưa có đợt QS nào được duyệt MUST hiện "Chưa có số liệu", không hiện 0%. Phần này MUST chỉ trả cho người giữ `construction.qs.view` và xem được Dự án theo quy tắc xem Dự án (`CanViewOperationalProjectAsync`), như các màn hình QS; người khác không thấy ô khối lượng và API trả trạng thái `Hidden`, không kèm số. API MUST chỉ trả phần trăm, không trả số tiền. % khối lượng chỉ để hiển thị, không tham gia độ trễ, cảnh báo hay KPI (quyết định ủy quyền của chủ sở hữu, 21/12/2026: đợt QS hướng chủ đầu tư là nơi ghi khối lượng đã làm; khi NICON gửi mẫu BOQ/dự chi có cột khối lượng thực tế thì xem lại, xem `specs/006-procurement-boq`). Khi người xem có `construction.qs.view` và Dự án đã có BOQ hợp đồng, ô khối lượng MUST có liên kết mở So sánh BOQ.
- **FR-069** (Implemented): Bộ chạy nền mỗi giờ MUST lưu mỗi ngày một bản chụp cho mỗi Dự án đang thực hiện có bản tiến độ đã phát hành, ghi đè bản chụp cùng ngày: Dự án, PM lúc chụp, bản phát hành, ngày, % kế hoạch, % thực tế, độ trễ, ngưỡng, số hạng mục lá và số đã liên kết. Chi tiết từng hạng mục lá chỉ có ở bảng điều khiển tính trực tiếp, không lưu. Bản chụp chỉ ghi khi có ít nhất một hạng mục lá đã liên kết. Khi bản chụp mới trễ và bản chụp đã lưu gần nhất (kể cả bản của hôm nay) không trễ hoặc chưa có, hệ thống MUST gửi một thông báo trong ứng dụng cho PM và người gửi duyệt (`SubmittedByUserId`) bản đang phát hành, bỏ người trống, trùng hoặc không hoạt động. Không gửi email. Xóa Dự án MUST xóa các bản chụp theo quy trình xóa vĩnh viễn (xem trước ảnh hưởng, bốn ngôn ngữ).
- **FR-070** (Implemented): Danh mục KPI MUST có chỉ tiêu `ProjectScheduleDelay` (phần trăm, lấy trung bình, module M4) cho PM: với mỗi Dự án có bản chụp trong tháng, lấy bản chụp cuối cùng và ghi lớn hơn giữa độ trễ và 0, tính cho PM ghi trong bản chụp cuối đó (đổi PM giữa tháng thì chỉ PM mới nhận bản ghi; PM cũ không nhận bản ghi nào của Dự án trong tháng đó). Dự án không có bản chụp trong tháng không tạo bản ghi. Người duyệt loại trừ cần quyền `analytics.kpi.exclusions.approve` và phải là PM hiện tại của Dự án hoặc có quyền `analytics.kpi.exclusions.approve-any`. Người đề nghị và người được chấm không được tự duyệt, kể cả khi là PM hiện tại. Người chấm nhân viên trong kỳ hoặc người có quyền khóa kỳ xử lý khiếu nại, theo spec 009. Bằng chứng KPI lưu ngày chụp, phiên bản và các số tổng đã dùng để tính kỳ (spec 009 FR-020). ADMIN gắn chỉ tiêu vào vị trí và đặt trọng số; hệ thống MUST NOT tự thêm vào cấu hình KPI hiện có, nên điểm đang có không đổi. Chỉ tiêu này và `SiteProgressVariance` đều đọc tiến độ nhưng từ hai nguồn (công việc phòng ban cộng thiết kế cộng thi công theo tiến độ tổng; tiến độ thi công CM); ADMIN nên gắn một trong hai cho cùng một vị trí hoặc chấp nhận tính trùng.
- **FR-071** (Implemented): Kế hoạch so với thực tế MUST hiện ngay trong thẻ "Tiến độ tổng thể" của màn hình Dự án (không thêm trang hay phần riêng), khi đang xem bản đã phát hành. Phía trên bảng hiện một dải số: % kế hoạch, % thực tế, độ trễ kèm chữ Sớm hoặc Trễ, % khối lượng (chỉ người có `construction.qs.view`), cảnh báo đỏ khi trễ vượt ngưỡng, và các ghi chú (ngày so với hợp đồng, số hạng mục đã liên kết, số công việc chưa tính, ngưỡng đang dùng). Bảng tiến độ tổng có thêm cột "Thực tế" (% thực tế và chữ trạng thái Chậm, Đúng tiến độ, Sớm hoặc Chưa liên kết; hạng mục cha và mốc hiện gạch ngang), và thanh Gantt của hạng mục lá được tô phần % thực tế (đỏ khi Chậm). Cột "Thực tế" hiện % thực tế trên % kế hoạch của hạng mục. Khi trễ, cảnh báo đỏ nêu số điểm phần trăm, phạm vi tính (số hạng mục đã liên kết trên tổng, số còn lại chưa tính) và có nút "Xem hạng mục chậm" để lọc các hạng mục chậm. Trên bảng có bộ lọc Tất cả, Chậm, Chưa liên kết (kèm số lượng) và công tắc Danh sách hoặc Gantt; điện thoại mở bằng Danh sách, màn hình rộng mở bằng Gantt. Danh sách hiện mỗi hạng mục thành một dòng gồm tên, chữ trạng thái, thanh tiến độ, kế hoạch, thực tế, độ lệch (điểm), số công việc và ngày, nên không phải kéo ngang. Gantt cố định tiêu đề bảng và cột tên hạng mục khi cuộn. Thu gọn hạng mục cha ẩn mọi cấp con và công việc đang mở bên dưới. Mở lại giữ trạng thái từng nhánh con. Khi xem cây, có thể thu gọn hoặc mở rộng tất cả hạng mục trong khoảng ngày. Nút thu gọn đủ lớn để bấm trên màn hình cảm ứng. Phần tô chỉ minh họa; ý nghĩa vẫn nằm ở số và chữ trạng thái bên cạnh. Bản chưa phát hành hoặc bản cũ chỉ hiện cây WBS. Bộ lọc về Tất cả khi đổi Dự án hoặc phiên bản. Khi tải số liệu tiến độ lỗi, cây WBS vẫn hiện. API `GET /api/operational-projects/{projectId}/master-schedule/progress` MUST dùng cùng quy tắc xem với tiến độ tổng (`CanReadAsync`) và đòi thêm quyền `operations.projects.view` (thiếu quyền thì 403, kể cả người còn liên quan đến Dự án), không thêm quyền mới ngoài `construction.qs.view` cho phần khối lượng, và trả 404 khi người gọi không xem được, hoặc 200 với trạng thái `NotPublished` khi Dự án chưa có bản đã phát hành (để trang không ghi lỗi 404 cho trạng thái bình thường). Mọi chữ MUST có đủ bốn ngôn ngữ (Việt, Anh, Trung, Nhật), số theo hiến pháp (1,000 và 1,500.5), dùng được ở 390 px.
- **FR-071a** (Implemented): Lọc theo ngày kế hoạch, tính cả hai đầu khoảng. Giữ hạng mục giao với khoảng chọn, kết hợp bộ lọc trạng thái và đặt lại khi đổi dự án hoặc phiên bản. Gantt hiển thị vạch ngày cho khoảng tối đa 62 ngày, theo tháng cho khoảng dài hơn và theo năm khi vượt 3.660 ngày. Giữ ngày gốc, thời lượng và số liệu tổng dự án. Màu thanh thực tế đi kèm chữ trạng thái. Người xem có thể mở toàn màn hình và thu nhỏ bằng nút hoặc phím Escape. Giữ kiểu xem, bộ lọc và dòng công việc đang mở.
- **FR-072** (Implemented): Khi chọn số công việc liên kết của một hạng mục lá đang phát hành, người xem MUST thấy tên, người phụ trách, trạng thái và % hoàn thành của các công việc được phép xem. Danh sách mở ngay dưới hạng mục. Mở hạng mục khác sẽ thu gọn danh sách trước. Bấm vào dòng công việc để mở đúng chi tiết đầu việc phòng ban, thiết kế hoặc thi công. Khi mở một công việc thiết kế từ tiến độ tổng, trang chọn đúng công việc và có link trở về tiến độ tổng hoặc mở danh sách công việc thiết kế. Server kiểm tra quyền xem và phạm vi của từng hồ sơ nguồn. Bản cũ và bản nháp chỉ hiện WBS. Bản chụp KPI chỉ lưu số tổng theo FR-069.
- **FR-073** (Implemented): Với đầu việc phòng ban và công việc thiết kế, server MUST đòi lý do (không trống, tối đa 500 ký tự) khi cả hai điều đúng: (a) sau lần lưu, công việc kết thúc sau mục và không có giải trình phủ; (b) lần lưu là tạo mới, đổi mục, hoặc đưa ngày kết thúc muộn hơn. Giải trình phủ là một dòng đã ghi cho đúng công việc và mục đó, với ngày kết thúc mục không muộn hơn hiện tại và ngày kết thúc công việc không sớm hơn. Thiếu lý do thì server trả 400 mã `SCHEDULE_OVERRUN_REASON_REQUIRED` và không lưu gì. Lý do gửi kèm khi (a) đúng MUST được ghi thành một dòng; khi (a) sai thì bỏ qua.
- **FR-074** (Implemented): Mỗi dòng giải trình mới MUST gửi thông báo trong ứng dụng cho PM của Dự án, người gửi duyệt bản tiến độ đang phát hành (trống thì người tạo) và trưởng nhóm (đầu việc phòng ban) hoặc Design Lead (công việc thiết kế), bỏ người làm và người không hoạt động. Không gửi email. Lý do trong thông báo cắt ở 300 ký tự.
- **FR-075** (Implemented): Chi tiết công việc MUST hiện lịch sử giải trình, mới nhất ở trên: mục, ngày kết thúc của mục lúc đó, ngày mới, số ngày vượt, lý do, người ghi, thời điểm. Lịch sử MUST còn khi công việc bị xóa. Xóa vĩnh viễn Dự án MUST liệt kê và xóa lịch sử này.
- **FR-076** (Implemented): Ngày kết thúc mới sau khung hợp đồng (FR-026) thì hộp giải trình MUST hiện số ngày vượt hạn hợp đồng. Không chặn.
- **FR-077** (Implemented): Khi phát hành, server MUST lưu vào bản tiến độ, trong cùng giao dịch, danh sách công việc đang mở nằm ngoài khung mới. Trước khi phát hành, màn hình gửi duyệt và duyệt MUST hiện danh sách đó tính trực tiếp. Danh sách nêu công việc của mọi phòng, nên server MUST chỉ trả nó cho người lập tiến độ, người duyệt và người được ủy quyền duyệt. Mục có công việc bị gỡ vẫn chặn phát hành (409). Hộp xác nhận phát hành MUST hiện danh sách này; danh sách đổi sau khi xem thì server từ chối (409) để người duyệt xem lại. Phát hành và lưu công việc của cùng Dự án MUST chạy lần lượt, không xen nhau.
- **FR-078** (Implemented): Công việc đang mở kết thúc sau mục hoặc bắt đầu trước mục MUST hiện nhãn ở danh sách, Gantt và chi tiết; chi tiết MUST nói khung hiện tại, có nút "Giải trình vượt tiến độ" cho người có quyền sửa (lưu lý do mà không đổi ngày; nhiệm vụ thiết kế ẩn nút khi biểu mẫu còn thay đổi chưa lưu, vì bước Lưu sẽ hỏi lý do) và nói việc cần làm (sửa ngày, giải trình, với nhiệm vụ thi công thì lập phiếu gia hạn PH-09 để xin thêm thời gian, ngày chỉ nới được khi bản tiến độ tổng mới mở rộng mục). Tiến độ tổng MUST hiện số công việc kết thúc sau mục và số cần xử lý. Công việc bắt đầu trước mục chỉ tính vào số cần xử lý.
- **FR-079** (Implemented): Chi tiết nhóm công việc và tab Lập kế hoạch công việc MUST có Gantt cùng bố cục với bảng tiến độ tổng: cột Mã WBS, hạng mục, thời lượng, bắt đầu, kết thúc và trục thời gian (khung dưới 1000 px thì mã và ngày nằm dưới tên), thanh, màu và chú giải giống nhau. Khi có bản phát hành, công việc nằm dưới mục WBS của tiến độ tổng; Gantt thiết kế ghi thêm tên giai đoạn dưới tên nhiệm vụ. Công việc không gắn mục nằm ở cấp gốc. Mặc định chỉ hiện mục WBS có đầu việc của nhóm cùng mục cha; bật công tắc "Hiện toàn bộ tiến độ tổng" thì hiện cả cây và ô tìm. Hạng mục lá có nút thêm công việc hoặc nhiệm vụ thiết kế, mục và ngày điền sẵn. Biểu mẫu thêm đầu việc con MUST điền sẵn mục của cha. Người không xem được tiến độ tổng vẫn thấy đầu việc. Gantt quá 500 dòng MUST có ô tìm để thu hẹp; kết quả giữ dòng cha.
- **FR-080** (Implemented): Ở chế độ Gantt của tiến độ tổng, mở một hạng mục lá MUST hiện công việc gắn vào của cả ba nguồn thành thanh chỉ xem, theo quyền xem của FR-072. Không kéo thả trong tiến độ tổng.
- **FR-081** (Implemented): Kéo thả chỉ có ở Gantt của nhóm công việc và tab Lập kế hoạch công việc, màn hình từ 768 px có con trỏ chính là chuột hoặc bút (không phải cảm ứng), cho người có quyền sửa. Điện thoại và cảm ứng chỉ xem, chạm thanh để mở công việc. Thanh khớp theo ngày; server từ chối thì thanh về chỗ cũ và hiện lời của server. Công việc đã xong, đang chờ duyệt hoặc đã duyệt không kéo được.
- **FR-086** (Implemented): Biên bản BB-13 thuộc một Dự án, gồm ngày họp (không sau hôm nay), tiêu đề (tối đa 200 ký tự), người tham dự (1,000), nội dung (4,000) và tối đa 50 kết luận, mỗi kết luận 1 đến 300 ký tự. Xem cần `operations.meetings.view` và xem được Dự án.
- **FR-087** (Implemented): Ghi, sửa biên bản và giao việc cần `operations.meetings.manage` và là PM hoặc thành viên đang hoạt động của đội ngũ chung của Dự án (không tính thành viên chỉ thuộc một hồ sơ thiết kế). Dự án Hoàn thành hoặc Đã hủy chỉ còn xem.
- **FR-088** (Implemented): Mỗi lần sửa MUST lưu người sửa, thời điểm và nội dung trước khi sửa. Sửa dùng phiên bản dữ liệu; bản cũ bị từ chối. Không có chức năng xóa biên bản; xóa vĩnh viễn Dự án thì biên bản và lịch sử bị xóa theo.
- **FR-089** (Implemented): Giao việc từ kết luận MUST có người nhận, người xác nhận khác người nhận, hạn không trước hôm nay, không chọn sẵn ai. Người nhận thuộc đội ngũ Dự án hoặc là PM, có nhóm phòng ban và `work.packages.progress`; người xác nhận có `work.packages.verify`, đang hoạt động và thuộc đội ngũ Dự án hoặc là PM. Khi email yêu cầu xác nhận đang bật, màn hình chỉ cho chọn người xác nhận có email hợp lệ; không còn ai thì không lưu được. Việc nằm trong nhóm "Công việc từ biên bản họp" của Dự án theo nhóm phòng ban của người nhận, tiêu đề là nội dung kết luận. Dự án có tiến độ đã phát hành thì MUST chọn mốc WBS theo FR-019; ngày bắt đầu là hôm nay nên mốc chưa bắt đầu bị từ chối; hạn sau mốc theo FR-073. Người phân công của nhóm là PM Dự án lúc lập nhóm (Dự án chưa có PM thì là người giao việc đầu tiên), nên người này sửa, hủy được mọi việc trong nhóm; đổi PM sau đó thì người phân công của nhóm không đổi theo: khi đổi tay người phân công, nhóm chỉ nhận người thuộc phòng của nhóm và có `work.packages.assign`. Sửa việc mà đổi người xác nhận thì người mới MUST thuộc đội ngũ Dự án và có `work.packages.verify`. Lịch sử nhóm và đầu việc được ghi như khi lập thủ công.
- **FR-090** (Implemented): Một kết luận MUST có nhiều nhất một công việc, do ràng buộc duy nhất ở cơ sở dữ liệu. Gửi lặp trả lại việc đã có. Kết luận đã có việc không sửa, không xóa được. Khi công việc bị xóa vĩnh viễn (người dùng ngưng rồi xóa, hoặc dọn theo thời hạn lưu giữ), kết luận mở lại và giao việc mới được.
- **FR-091** (Implemented): Biên bản hiện người nhận, người xác nhận, hạn, trạng thái, % của việc; chi tiết việc dẫn về biên bản.
- **FR-092** (Implemented): Tổng hợp tuần của một Dự án gồm việc CV-01 hoàn thành từ thứ Hai đến Chủ nhật tuần trước, việc CV-01 chưa xong đã quá ngày kết thúc kế hoạch (không tính việc trong nhóm đã hủy hoặc đã hoàn thành), và phiếu của Dự án đang chờ chính người xem duyệt, kể cả phiếu duyệt thay. Việc có việc con chỉ tính các việc con. Phiếu thuộc Dự án theo liên kết của hồ sơ, không theo mã hiển thị; đợt thanh toán thuộc mọi Dự án còn dòng chờ. Chỉ tính việc người xem được xem. Ngày và tuần theo múi giờ ADMIN cài.
- **FR-093** (Implemented): Từ giờ ADMIN cài của thứ Hai (mặc định 07:00), mỗi người trong đội ngũ có `operations.meetings.manage` của Dự án đang thực hiện nhận một thông báo trong ứng dụng với ba con số tính theo quyền của chính họ. Tối đa một lần mỗi người, mỗi Dự án, mỗi tuần; lỡ thứ Hai thì gửi bù trong tuần. Ba số đều bằng 0 thì không gửi, và tuần đó không xét lại người này. Mẫu thông báo tắt hoặc thiếu thì tuần đó cũng không gửi lại. Thông báo không lưu được thì lượt chạy sau thử lại trong tuần; lỗi của một người hoặc một Dự án không chặn người khác.
- **FR-094** (Target): Tổng hợp báo cáo ngày (CV-02) theo tuần và lệch tiến độ (PRD v2) cho buổi họp. Lệch tiến độ hiện xem ở phần tiến độ của Dự án.
- **FR-100** (Implemented, [#867 mục 4](https://github.com/daonguyen1610/Nihome31042025/issues/867)). Máy chủ MUST kiểm tra hồ sơ chặn và lưu trạng thái Đã hủy trong một giao dịch. Việc hủy dự án và việc tạo hoặc đổi liên kết dự án của hợp đồng MUST chạy tuần tự đối với cùng dự án. Dự án đủ điều kiện hủy khi mọi hợp đồng đã hủy hoặc chưa có hợp đồng, các hồ sơ trong bảng dưới đây đã được xử lý và lần chuyển hợp lệ theo FR-003.

| Hồ sơ chặn | Trạng thái | Hướng xử lý |
| --- | --- | --- |
| Hợp đồng bán ra hoặc mua vào | Nháp, Đang xem xét, Đã duyệt, Đã ký, Đang thực hiện, Tạm dừng | Hủy hợp đồng theo quyền và quy tắc hiện hành. |
| Hợp đồng bán ra hoặc mua vào | Đã quyết toán (`Settled`), Đã thanh lý (`Liquidated`) | Đóng dự án qua cổng 6 nếu áp dụng và cổng 7 (FR-053, FR-057), hoặc để dự án ở Tạm dừng (`OnHold`) đến khi đủ điều kiện đóng. Thao tác đổi sang Tạm dừng theo quy tắc chuyển trạng thái hiện hành. |
| Yêu cầu vật tư (MR) | Chờ Chỉ huy trưởng (`PendingSiteCheck`), Đã trình (`Submitted`), Đã duyệt (`Approved`), Đáp ứng một phần (`PartiallyFulfilled`) | Hủy yêu cầu vật tư kèm lý do. |
| Đề nghị thanh toán | Đang kiểm tra (`UnderValidation`), Sẵn sàng duyệt (`ReadyForApproval`), Đã duyệt và chưa chi (`Approved`) | Từ chối phiếu đang kiểm tra hoặc sẵn sàng duyệt theo quy tắc đợt chi. Chi hoặc hủy phiếu đã duyệt. |
| Phát sinh (VO) | Chờ Phòng CM (`Submitted`), Chờ duyệt (`Checked`) | Trả lại phát sinh kèm lý do ở bước hiện tại. |

Máy chủ MUST xét toàn bộ hồ sơ thuộc các trạng thái trong bảng. MR ở Nháp, đã trả lại, từ chối, hủy hoặc đã đáp ứng không chặn. Đề nghị thanh toán ở Nháp, đã từ chối, đã hủy, đã thanh toán hoặc đã đảo không chặn. VO ở Nháp, đã trả lại hoặc đã duyệt không chặn. Phản hồi API và thông báo MUST chỉ liệt kê số hợp đồng hoặc mã hồ sơ người gọi được xem theo quyền và phạm vi đọc của chính hồ sơ. Với phần còn lại, chỉ trả số lượng theo loại hồ sơ và nhờ người có quyền xem hồ sơ của dự án kiểm tra. Với hợp đồng, nhờ người xem được hợp đồng của dự án. Không trả số, mã hay đường dẫn của hồ sơ bị giới hạn quyền, kể cả trong nội dung dự phòng của API. Điều kiện tạo và chuyển hợp đồng vào dự án đã hủy nằm ở `002-crm-sales` FR-024a.

Lần chuyển sang Đã hủy MUST có lý do từ 3 ký tự, cùng quy tắc với mở lại dự án. Máy chủ lưu trạng thái cũ, trạng thái mới, lý do, người hủy và thời điểm vào lịch sử dự án trong cùng giao dịch. Khi người sửa chọn Đã hủy, màn hình MUST hiện ô lý do và một cảnh báo trước khi lưu. Cảnh báo nói dự án Đã hủy không mở lại được, bản nháp và hồ sơ đã trả lại sẽ chỉ còn xem, và khoản còn phải trả cần được đề nghị và chi trước khi hủy. Nếu còn khoản chưa xử lý, cảnh báo hướng dẫn để dự án ở Tạm dừng. Cảnh báo không chặn lưu.

#### Quyết định ủy quyền ngày 28/12/2026 cho FR-100

- Hợp đồng Đã quyết toán hoặc Đã thanh lý chặn hủy dự án và đi theo luồng đóng dự án. Đã loại phương án hướng dẫn hủy mọi hợp đồng. Nguồn gồm Góp ý v2 dòng 49 (N-03), Bộ quy trình dòng 134–135, `ContractService.cs:1741–1760`, FR-053 và FR-057. [Procore, trạng thái hợp đồng mua vào và thầu phụ](https://v2.support.procore.com/faq-what-are-the-default-commitment-statuses-in-procore)
- API và thông báo lọc theo quyền xem từng hồ sơ rồi đếm phần bị giới hạn quyền. Đã loại phương án hiện mọi số hợp đồng cho người sửa dự án. Nguồn gồm `006-procurement-boq` FR-035, `ContractsController.cs:202–204` và `docs/application_developer.md:1602–1607`.
- MR, đề nghị thanh toán và VO còn các bước xử lý trong bảng cũng chặn hủy dự án. Đã loại phương án chỉ xét hợp đồng và phương án chặn vì có bất kỳ hồ sơ liên kết nào. Nguồn gồm PRD v2 dòng 347, Góp ý v2 dòng 49, `ProcurementService.cs:1086,2168`, `VariationOrderService.cs:508`, `ProjectClosureConditions.cs:77` và `FinanceService.cs:205–313`.

**Đối chiếu nguồn ngoài cho FR-100 và FR-101, ngày 28/12/2026. Kết luận: điều chỉnh.**

- Tình huống: chủ đầu tư dừng dự án giữa chừng. Dự án còn một hợp đồng thầu phụ Đang thực hiện, một MR Đã duyệt, một đề nghị thanh toán đã duyệt chưa chi và một đề nghị thanh toán Nháp cho khối lượng đã làm. Ba hồ sơ đầu chặn hủy. Đề nghị Nháp không chặn, nhưng sau khi hủy thì không gửi được nữa, nên người hủy phải thấy cảnh báo trước.
- Góp ý của NICON: đổi xóa thành hủy có lý do, chặn hủy khi có dữ liệu liên kết, dự án đã có hợp đồng thì không hủy được (Góp ý v2 dòng 49, PRD v2 dòng 347).
- ServiceTitan có khóa cho dự án đã hủy. Khi bật, dự án chỉ hủy được sau khi đơn mua đã nhận hoặc hủy, phiếu yêu cầu đã hoàn tất hoặc hủy, đề nghị thanh toán đã đóng. Thông báo nêu tên từng hồ sơ còn mở. Sau khi hủy, hệ thống chặn thêm và sửa giao dịch nhưng vẫn cho xem. [ServiceTitan, khóa dự án hoàn thành và đã hủy](https://help.servicetitan.com/commercial/docs/lock-completed-and-canceled-projects)
- Infor LN và JD Edwards không cho đóng dự án khi đơn mua còn mở. [Infor LN, đóng dự án](https://docs.infor.com/ln/10.8/en-us/lnolh/timanufactug/tiom000793.html), [JD Edwards, Project Close Analyzer](https://docs.oracle.com/en/applications/jd-edwards/supply-chain-manufacturing/9.2/eoaeo/running-the-project-close-analyzer-program.html). Hai tài liệu này nói về đóng dự án, dùng để xác định loại hồ sơ chặn.
- Unifier không cho tạo hồ sơ khi shell ở On-Hold và không cho sửa dữ liệu khi ở View-Only. [Oracle Primavera Unifier, trạng thái shell](https://docs.oracle.com/en/industries/construction-engineering/primavera-unifier/26/user-help/usingshells-10282260a.html)
- Procore chỉ đổi dự án sang Inactive. Người có quyền vẫn tạo được hồ sơ và tài liệu không nêu điều kiện về hợp đồng. [Procore, đổi trạng thái dự án](https://v2.support.procore.com/product-manuals/admin-project/tutorials/change-a-projects-status-to-active-or-inactive). Không áp dụng cách này vì hồ sơ mới vẫn có thể phát sinh tiền trên dự án đã dừng. Procore chỉ dùng trạng thái Terminated của hợp đồng thầu phụ khi chưa làm khối lượng nào. [Procore, trạng thái hợp đồng mua vào và thầu phụ](https://v2.support.procore.com/faq-what-are-the-default-commitment-statuses-in-procore). Cảnh báo nhắc chi khoản còn phải trả trước khi hủy là từ điểm này.
- Điều chỉnh so với góp ý: chỉ hồ sơ đang xử lý mới chặn. Hợp đồng đã hủy, hồ sơ đã kết thúc và bản nháp không chặn, vì chặn theo mọi dữ liệu liên kết thì dự án có lịch sử không bao giờ hủy được, trái với FR-003. Yêu cầu có lý do được giữ và áp dụng cho dự án.
- Điều chỉnh do dự án Đã hủy không mở lại được: ServiceTitan và Unifier cho người có quyền chuyển ngược trạng thái, còn FR-003 thì không. Cảnh báo trước khi lưu bù cho khác biệt này.
- Ai được hủy: người có quyền sửa dự án theo FR-004. Không thêm bước duyệt, vì từng hợp đồng, MR, đề nghị và VO đã qua người có thẩm quyền của nó trước khi dự án hủy được.
- Rủi ro còn lại: hệ thống không biết khoản nợ chưa có đề nghị thanh toán, nên cảnh báo dựa vào người hủy kiểm tra. Dự án có hợp đồng Đã quyết toán ở lại Tạm dừng đến khi đủ điều kiện cổng 7.

#### Kịch bản chấp nhận FR-100 (Implemented)

1. **Given** dự án ở Lập kế hoạch, Đang thực hiện hoặc Tạm dừng có hợp đồng chưa hủy mà trạng thái còn cho hủy, **When** người quản lý lưu Đã hủy, **Then** máy chủ từ chối, giữ nguyên cả dữ liệu sửa kèm và hướng dẫn hủy hợp đồng theo thẩm quyền.
2. **Given** dự án có hợp đồng Đã quyết toán hoặc Đã thanh lý, **When** người quản lý chọn Đã hủy, **Then** thông báo hướng dẫn đóng qua cổng 6 nếu áp dụng và cổng 7, hoặc để Tạm dừng đến khi đủ điều kiện. Với hợp đồng còn hủy được trong cùng dự án, chỉ nhóm đó nhận hướng dẫn hủy hợp đồng.
3. **Given** dự án chỉ có hợp đồng đã hủy hoặc chưa có hợp đồng và có một hồ sơ ở bất kỳ trạng thái chặn nào trong bảng, **When** người quản lý chọn Đã hủy, **Then** máy chủ giữ trạng thái dự án và nêu hướng xử lý theo đúng trạng thái hồ sơ. **Given** chỉ còn hồ sơ thuộc các trạng thái được loại, **When** người quản lý lưu lần chuyển hợp lệ, **Then** dự án chuyển sang Đã hủy.
4. **Given** người sửa chỉ xem được một phần hồ sơ chặn, **When** API từ chối hủy, **Then** cả phản hồi và màn hình chỉ nêu số hoặc mã được phép xem, số hồ sơ còn lại và lời nhờ người có quyền xem. Người xem được tất cả nhận đủ số và mã. Người không được sửa dự án nhận phản hồi quyền hiện hành.
5. **Given** yêu cầu hủy chạy đồng thời với tạo hợp đồng hoặc chuyển hợp đồng chưa hủy vào cùng dự án, **When** một giao dịch hoàn tất trước, **Then** giao dịch kia kiểm lại trạng thái mới và bị từ chối nếu vi phạm FR-100 hoặc FR-024a của `002-crm-sales`.
6. **Given** dự án đủ điều kiện hủy, **When** người quản lý lưu Đã hủy mà lý do trống hoặc dưới 3 ký tự, **Then** máy chủ từ chối, giữ trạng thái cũ và nêu độ dài cần nhập. Khi có lý do hợp lệ, lịch sử dự án ghi trạng thái cũ, trạng thái mới, lý do, người hủy và thời điểm.
7. **Given** dự án còn đề nghị thanh toán Nháp, **When** người quản lý chọn Đã hủy trong biểu mẫu, **Then** màn hình hiện cảnh báo không mở lại được và hướng dẫn xử lý khoản còn phải trả trước. Người quản lý vẫn lưu được nếu không còn hồ sơ chặn.

- **FR-101** (Implemented, [#867 mục 4](https://github.com/daonguyen1610/Nihome31042025/issues/867)). Khi Dự án Đã hủy, máy chủ MUST từ chối tạo, sửa, gửi, gửi lại, kiểm tra đạt và duyệt MR, đề nghị thanh toán và VO, kể cả duyệt đề nghị trong đợt chi. Thông báo nêu mã Dự án, nói Dự án đã hủy và hồ sơ chỉ còn xem hoặc kết thúc. Bản nháp còn lại giữ nguyên để tra cứu. Máy chủ MUST kiểm trạng thái trong giao dịch ghi hồ sơ và chạy tuần tự với việc hủy cùng Dự án. Quyền, phạm vi, lý do và trạng thái hồ sơ tiếp tục áp dụng cho thao tác xem hoặc kết thúc. Xem `006-procurement-boq` FR-064 và `007-finance` FR-053 cho từng ngoại lệ. Quy tắc mở hủy hoặc từ chối MR và trả lại VO chỉ áp dụng cho Dự án Đã hủy. Dự án Hoàn thành giữ quy tắc hiện hành.

  Quyết định theo ủy quyền ngày 28/12/2026. Nguồn gồm PRD v2 dòng 347, sơ đồ trạng thái ở mục Sơ đồ luồng của spec này (dòng 62), `FinanceService.cs:499–553`, `PaymentBatchService.cs:118,181`, `ProcurementService.cs:764–2168` và `VariationOrderService.cs:97–510`.

  Đối chiếu nguồn ngoài ngày 28/12/2026 giữ quy tắc FR-101. Tình huống, liên kết và lý do nằm ở phần đối chiếu của FR-100.

  **Kịch bản chấp nhận.** Khi hủy Dự án và ghi hồ sơ cạnh tranh, lần ghi vào trạng thái chặn thành công trước thì lần hủy bị từ chối. Nếu hủy thành công trước, lần tạo, sửa hoặc chuyển bước bị chặn phải trả lỗi FR-101 và giữ nguyên hồ sơ. Bản nháp có trước khi hủy vẫn xem được theo quyền.

- **FR-102** (Implemented, [#908](https://github.com/daonguyen1610/Nihome31042025/issues/908)). Chi tiết Dự án và mốc thanh toán của Dự án MUST chỉ trả hợp đồng, giá trị, tổng hợp và mốc thanh toán cho người có `crm.contracts.view`. Người mở được Dự án và có quyền này xem hợp đồng cả hai chiều của Dự án đó, giống danh sách hợp đồng lọc theo Dự án. Quyền xem theo chiều (`crm.contracts.view.upstream.all`, `crm.contracts.view.downstream.all`) chỉ mở rộng danh sách hợp đồng của nhiều Dự án. Người thiếu quyền vẫn thấy số lượng hợp đồng, và màn hình hướng dẫn nhờ người có quyền xem. Khóa mã và ngày của Dự án vẫn tính trên mọi hợp đồng. Danh sách còn thiếu của cổng 6 và cổng 7 giữ đủ số mục và lý do, nhưng bỏ mã và liên kết của hồ sơ người xem không đọc được: hợp đồng và đợt thu, đợt trả theo `crm.contracts.view`; đề nghị thanh toán theo `finance.payments.view`; khiếu nại theo quyền xem phiếu; biên bản bàn giao theo quyền xem biên bản. Người được ủy quyền chỉ nhận mã theo quyền của chính mình.

  **Kịch bản chấp nhận.** Dự án có một hợp đồng bán ra và một hợp đồng mua vào. Kiến trúc sư trong đội Dự án mở chi tiết thì không nhận số, giá trị hay mốc thanh toán của hợp đồng nào, chỉ thấy có 2 hợp đồng ngoài phạm vi xem. PM của Dự án thấy cả hai.

- **FR-103** (Implemented, [#917](https://github.com/daonguyen1610/Nihome31042025/issues/917)). Khi trả chi tiết Dự án, máy chủ chỉ trả cơ hội cho người có `crm.opportunities.view` và báo giá cho người có `crm.quotes.view`. Người thiếu quyền vẫn thấy số lượng. Báo cáo Dự án và tệp xuất chỉ hiện số tiền báo giá khi có `crm.quotes.view`. Giá trị hợp đồng, phát sinh và số tiền theo lịch thanh toán cần `crm.contracts.view`. Màn hình nêu phần bị ẩn và hướng dẫn liên hệ quản trị viên. Tham khảo (đọc ngày 29/12/2026): [Procore – Commitments](https://en-gb.support.procore.com/faq/why-can-i-view-the-commitments-tool-but-cannot-see-any-commitments). Người không được cấp quyền không thấy hợp đồng và được hướng dẫn liên hệ quản trị dự án. NICON không nêu điểm này; theo Nguyên tắc X.

- **FR-104** (Implemented, #950): Khi Dự án có bản tiến độ tổng đã phát hành, phần tiến độ MUST hiện tóm tắt "Kế hoạch con": một dòng cho tiến độ thiết kế, một dòng cho công việc thi công của Ban chỉ huy công trường, và một dòng cho mỗi phòng ban sở hữu một nhóm công việc chưa hủy của Dự án. Mỗi dòng gồm: (a) số công việc gắn đúng vào hạng mục lá; (b) % thực tế, tính như FR-065 và FR-066 nhưng chỉ trên công việc của kế hoạch con đó; (c) số công việc gắn vào mốc, hạng mục cha hoặc hạng mục ngoài bản đã phát hành, ghi là chưa được tính; (d) số công việc chưa xong có hạn trước hôm nay, gồm cả việc chưa gắn; (e) số công việc chưa xong chưa gắn mục WBS. Kế hoạch con không có công việc nào ở (a) MUST hiện "Chưa liên kết", không hiện 0%. Người xem MUST lọc được bảng và Gantt theo một kế hoạch con; bộ lọc giữ hạng mục lá có công việc của kế hoạch con đó cùng các hạng mục cha, và MUST NOT đổi số tổng của Dự án. Phòng ban ở đây chỉ là nhãn nhóm, không quyết định quyền xem; tên công việc vẫn theo quyền ở FR-072. Công việc chưa gắn chỉ cảnh báo, không chặn. Tiến độ tổng MUST NOT sửa công việc của kế hoạch con.
  - Góp ý: phản hồi NICON 30/12/2026 dòng 13. Tham chiếu: [Microsoft Project, master project](https://support.microsoft.com/en-us/project/link-projects-to-create-a-master-project-in-project-desktop) (chèn chỉ đọc), [Primavera P6, Activity Codes](https://docs.oracle.com/cd/G18294_01/p6help/en/6589.htm) (mã phòng ban để nhóm và lọc). Áp dụng có điều chỉnh: tóm tắt và bộ lọc trên cùng một tiến độ, không tách tệp.
- **FR-105** (Implemented, #950): Kế hoạch công việc của phòng ban MUST dùng bản ghi đã có, không tạo loại bản ghi mới: Thiết kế dùng tiến độ thiết kế; Cung ứng và các phòng khác dùng nhóm công việc theo Dự án; phía công trường dùng công việc thi công và kế hoạch cuốn chiếu 2 tuần (`005-construction` FR-051). Công việc thi công do người giữ quyền `construction.tasks.manage` tạo ở Kế hoạch tiến độ (`005-construction` FR-081); Chỉ huy trưởng lập kế hoạch 2 tuần và báo %. Mỗi đầu việc có tên, người được giao, ngày bắt đầu, hạn, % hoàn thành, trạng thái và công việc trước. Tạo và sửa đầu việc theo quyền quản lý của từng loại; cập nhật % theo FR-097, quy tắc tiến độ thiết kế và `005-construction` FR-005. Yêu cầu vật tư, RFQ và đơn mua không có % nên MUST NOT vào phép tính tiến độ.
  - Góp ý: phản hồi NICON 30/12/2026 dòng 59 và 74. Tham chiếu: [Procore, Lookahead subtasks](https://v2.support.procore.com/product-manuals/schedule-project/tutorials/add-and-manage-subtasks-for-a-lookahead-schedule) (kế hoạch ngắn hạn không sửa tiến độ tổng), [Procore, Tasks permissions](https://v2.support.procore.com/product-manuals/tasks-project/permissions) (quyền tạo tách khỏi quyền người được giao). Không cấp `work.packages.assign` cho Chỉ huy trưởng (giữ quyết định FR-097); ADMIN cấp được. Dòng 74 (Chỉ huy trưởng lập kế hoạch công việc): theo một phần, vì baseline do Phòng CM lập (`005-construction` FR-004); Chỉ huy trưởng lập kế hoạch 2 tuần, và ADMIN cấp được quyền tạo công việc thi công.
- **FR-106** (Implemented, #950; bổ sung FR-015): Việc của tôi MUST gồm công việc thi công đang đứng tên người dùng, với Dự án, trạng thái, %, hạn, mức ưu tiên, và nhãn sắp đến hạn hoặc quá hạn theo cùng cài đặt. Công việc đã lưu trữ, đã hủy, hoặc thuộc Dự án Hoàn thành hay Đã hủy MUST NOT hiện. Công việc thi công do người dùng tạo nhưng giao cho người khác MUST NOT hiện. Như công việc thiết kế, người đã rời đội vẫn thấy việc còn đứng tên mình. Ở dạng Bảng, thẻ này chỉ xem; bấm vào mở đúng công việc. Người được giao mới MUST thuộc danh sách giao được như hiện nay (đội Dự án hoặc người xem mọi Dự án) và giữ quyền `construction.tasks.view`; ô chọn MUST chỉ liệt kê người đạt cả hai, và thiếu thì server từ chối, nêu quyền ADMIN cần cấp. Khi nhân viên nghỉ việc, công việc thi công chưa xong MUST được tính là việc chưa bàn giao, và chuyển cho người nhận bàn giao khi người đó đạt điều kiện giao trên; không đạt thì giữ nguyên, vẫn trong danh sách chưa bàn giao, và đơn nghỉ vẫn được xử lý. Mỗi lần chuyển MUST ghi nhật ký với mã đơn, người cũ và người mới.
  - Góp ý: phản hồi NICON 30/12/2026 dòng 58. Tham chiếu: [Procore, My Open Items](https://v2.support.procore.com/faq-what-is-my-open-items) (chỉ việc được giao cho mình).

- **FR-095** (Implemented): Phiếu khiếu nại hoặc bảo hành lập sau ngày nhận MUST hiện “Ghi trễ N ngày” ở danh sách và chi tiết. N là số ngày lịch từ ngày nhận đến ngày lập theo múi giờ công ty tại lúc lập, và MUST được cố định khi lập phiếu: đổi múi giờ, đóng hay mở lại phiếu không đổi N. Phiếu đã có trước bản này được điền N một lần lúc nâng cấp. Ghi trễ vẫn lưu được phiếu. Hạn xử lý vẫn tính từ ngày nhận (FR-082), nên phiếu ghi trễ có thể quá hạn ngay khi lập. Hệ thống MUST NOT đòi lý do ghi trễ. Quyết định ủy quyền 28/12/2026, điều chỉnh góp ý NICON. Góp ý: `Bo_quy_trinh_quan_ly_cong_viec_NICON.md` dòng 241 (ghi phiếu trong ngày). Đối chiếu: [Procore, nhập nhật ký cho ngày đã qua](https://v2.support.procore.com/product-manuals/daily-log-project/tutorials/enter-logs-for-a-previous-day/) (cho nhập, không nêu bước chặn); [Odoo 19, SLA](https://www.odoo.com/documentation/19.0/applications/services/helpdesk/overview/sla.html) (nhãn trễ giữ nguyên trên phiếu). Lý do: chặn thì mất khiếu nại của khách; nhãn cho quản lý biết phiếu vào hệ thống muộn. Nhãn là phần Nihome thêm, Procore không có.
- **FR-096** (Implemented): Lúc nâng cấp, nếu số ngày xử lý của cả khiếu nại và bảo hành đều là 0 thì hệ thống MUST đặt cả hai thành 5 ngày lịch, chỉ một lần; nếu một trong hai khác 0 thì MUST giữ cả hai. Cơ sở dữ liệu mới cũng nhận 5. Sau đó, số 0 do ADMIN lưu nghĩa là không đặt hạn và khởi động lại không đổi nó. Phiếu đã có giữ hạn đã ghi. Ghi chú phát hành MUST báo ADMIN thay đổi này. Cách tính hạn, nhắc và mở lại theo FR-082 và FR-083. Số 5 là mục tiêu nội bộ do ADMIN đổi được; pháp luật không ấn định số này. Hợp đồng ghi hạn khác thì theo hợp đồng, đặt bằng hạn riêng của phiếu (FR-098, Target). Quá hạn chỉ cảnh báo, không chặn. Quyết định ủy quyền 28/12/2026, điều chỉnh góp ý NICON. Góp ý: Điều 8 của `Hợp đồng.doc` trong bộ ISO `KH-M03`, một hợp đồng năm 2015 (sửa sai sót bảo hành trong 05 ngày từ khi nhận thông báo); NICON không nêu số ngày cho khiếu nại. Đối chiếu: [Procore, hạn mặc định Punch List](https://v2.support.procore.com/product-manuals/punch-list-project/tutorials/configure-advanced-settings-punch-list) (Admin đặt số ngày, từng mục sửa được hạn); [Odoo 19, SLA](https://www.odoo.com/documentation/19.0/applications/services/helpdesk/overview/sla.html). Pháp lý: Luật Xây dựng 135/2025/QH15 Điều 64 và Nghị định 207/2026/NĐ-CP Điều 32, 33 không nêu số ngày sửa chữa; Nghị định 210/2026/NĐ-CP khoản 2 Điều 20 theo thời hạn hai bên thỏa thuận; khoản 4 Điều 21 đòi trả lời khiếu nại bằng văn bản trong tối đa 07 ngày kể từ ngày nhận, chỉ với hợp đồng thuộc dự án đầu tư công và PPP (đều có hiệu lực từ 01/07/2026). Dùng cùng số 5 cho khiếu nại vì số này nằm trong mức 07 ngày. Dùng ngày lịch, khác Procore và Odoo, vì hợp đồng năm 2015 nêu trên và Nghị định 210 không ghi "ngày làm việc". Khách là người tiêu dùng (mua không vì mục đích thương mại) phải được báo đã tiếp nhận trong 03 ngày làm việc (Luật 19/2023/QH15 khoản 2 Điều 31); hệ thống không tính mốc này.
- **FR-097** (Implemented): Quyền công việc ở công trường và quyền thao tác đầu việc.
  - Chỉ huy trưởng MUST được cấp mặc định `work.packages.view`, `work.packages.progress` và `work.packages.verify`; QA/QC công trường MUST được cấp `work.packages.view` và `work.packages.progress`. Hai vai trò này không được cấp `work.packages.assign`. ADMIN đổi được trên ma trận vai trò.
  - Chỉ người được giao, trưởng nhóm công việc, PM của Dự án hoặc người giữ quyền quản lý nhóm (`work.packages.manage` ở phòng sở hữu nhóm, hoặc `work.packages.manage-all`) MUST thao tác được đầu việc: cập nhật tiến độ, tệp đính kèm theo quyền cập nhật, lưu trữ, khôi phục, xóa. Cùng phòng ban là chưa đủ; server từ chối `WORK_TASK_OPERATE_FORBIDDEN`. Đầu việc Pháp lý giữ quy tắc của `004-permits` FR-007.
  - Nhóm gắn Dự án MUST NOT mở quyền xem chỉ vì người xem cùng phòng với một đầu việc. Người giữ `work.packages.manage` ở phòng sở hữu nhóm MUST vẫn xem được nhóm, vì họ được sửa nhóm đó. Nhóm nội bộ không gắn Dự án và nhóm giá đầu vào của Cung ứng giữ nhánh phòng ban.
  - Lưu trữ (Vô hiệu hóa), khôi phục và xóa vĩnh viễn đầu việc MUST là ba quyền riêng `work.packages.archive`, `work.packages.restore`, `work.packages.purge`, đi cùng điều kiện thao tác ở trên. Lúc nâng cấp, vai trò đang giữ `work.packages.manage` nhận archive và restore, trừ quyền `manage` mà ADMIN đã gỡ rồi máy chủ cấp lại khi khởi động; vai trò chỉ có `work.packages.progress` không nhận, vì đầu việc bị vô hiệu hóa không vào số liệu KPI và bị xóa hẳn khi hết hạn khôi phục. Purge mặc định chỉ ADMIN và SUPER_ADMIN.
  - Quyền mặc định mới được cấp một lần, ở bản đưa `work.packages.purge` vào danh mục. Cặp vai trò và quyền mà lần sửa quyền gần nhất trong nhật ký đã gỡ thì không cấp lại; mỗi vai trò được cấp có một dòng nhật ký. Lần gỡ cũ hơn thời hạn lưu nhật ký (chỉ có khi ADMIN đặt thời hạn; mặc định không tự xóa) thì không phát hiện được.
  - Quyết định ủy quyền 28/12/2026. Góp ý NICON: `Bo_quy_trinh_quan_ly_cong_viec_NICON.md` dòng 259 và 328, `PRD_v2` dòng 94, 107 và 216, `NICON_Meeting_2026-10-03_Tom-tat-yeu-cau-moi.md` dòng 89. Giữ: QA/QC báo xong, Chỉ huy trưởng xác nhận; quyền theo dự án; không xóa cứng ngoài quản trị. Chưa nhận: Chỉ huy trưởng giao việc (`Gop_y_lap_trinh_v2` dòng 166), vì `work.packages.assign` rộng hơn BCH. Đối chiếu: [Procore, quyền Tasks](https://v2.support.procore.com/product-manuals/tasks-project/permissions) (người được giao không tự chuyển việc sang Closed hoặc Void nếu thiếu quyền riêng; xóa cần quyền riêng); [Procore, quyền Punch List](https://v2.support.procore.com/product-manuals/punch-list-project/permissions) (Final Approver hoặc Punch Item Manager đóng; chỉ Admin xóa và khôi phục); [Autodesk Build, Issue Permissions](https://help.autodesk.com/cloudhelp/ENU/Build-Issues/files/configure-issues/Issues_Permissions.html) (người tạo hoặc người được giao mới sửa được, trừ mức quản lý); [Fieldwire, các mức quyền](https://help.fieldwire.com/hc/en-us/articles/205654334-Introduction-to-Project-Permission-Levels-Administrators-Members-and-Followers) (chỉ Admin xác nhận). Procore không có mẫu quyền cho QA/QC. Liên quan: `010-platform` FR-027, `004-permits` FR-007.
- **FR-098** (Target, PR riêng của issue #867; bổ sung FR-082 và FR-083): Phiếu nhận hạn mặc định của loại phiếu và MUST đặt được hạn riêng khi còn mở. Người xử lý, hoặc người được ủy quyền theo FR-084, được đặt hạn cho phiếu chưa có hạn hoặc rút ngắn hạn. Chỉ người giữ quyền phân công được đẩy hạn muộn hơn; người này cũng đặt và rút ngắn được. Ngày hạn MUST không trước ngày nhận, lý do MUST có ít nhất 3 ký tự, và lịch sử MUST giữ hạn cũ và hạn mới. Đổi hạn sang ngày chưa quá thì phiếu được nhắc lại một lần khi quá ngày đó. Mở lại thì hạn về mặc định. Thao tác làm thay được ghi theo FR-085. Nguồn: `KH-M04` và `KH-M05` (cột Thời hạn hoàn thành từ ngày đến ngày của từng phiếu); `Bo_quy_trinh_quan_ly_cong_viec_NICON.md` dòng 242; [Procore, hạn mặc định và hạn từng mục Punch List](https://v2.support.procore.com/product-manuals/punch-list-project/tutorials/configure-advanced-settings-punch-list).
- **FR-099** (Implemented, sửa FR-032): Báo giá đầu vào và BOQ dự thầu MUST chỉ được duyệt bởi người giữ cả `work.packages.verify` và `work.packages.approve-price`. Mặc định `approve-price` cấp cho Trưởng bộ phận Cung ứng và PM, cấp một lần như FR-097. Tác giả hồ sơ MUST NOT tự duyệt; quyền xác nhận công việc không đủ để duyệt giá. Server MUST kiểm lúc xem trước, lúc gửi duyệt và trong danh sách chọn người, mã `WORK_PACKAGE_PRICE_APPROVER_NOT_ELIGIBLE`. Hồ sơ đã gửi giữ người duyệt đã chọn. Server MUST kiểm lại quyền duyệt giá lúc duyệt: người đã bị thu quyền không duyệt được (`WORK_PACKAGE_PRICE_APPROVAL_REVOKED`) nhưng vẫn từ chối được, để hồ sơ không bị kẹt. Người được ủy quyền duyệt thay người được chọn theo FR-017, giống rà soát Tài chính. Quyết định ủy quyền 28/12/2026, giữ góp ý NICON. Góp ý: `Tom_tat_hop_Nicon_12-12-2026.md` dòng 16 (Cung ứng duyệt báo giá đầu vào); `NICON_Meeting_2026-10-31_Tom-tat-yeu-cau-moi.md` dòng 43; `PRD_v2` dòng 105. Đối chiếu: [Procore, quyền Bidding](https://v2.support.procore.com/product-manuals/bidding-project/permissions) (chọn thầu cần Admin của Bidding, trao thầu thành hợp đồng cần thêm Admin của Commitments). Duyệt giá đầu vào chưa tạo cam kết chi, nên hạn mức A của `PRD_v2` dòng 105 áp dụng ở bước chọn nhà cung cấp và ký mua. Tác giả không tự duyệt theo Nguyên tắc X.

### Key Entities

- **OperationalProject**: gốc nghiệp vụ. Có Khách hàng, mã, tên, trạng thái, quản lý dự án, bốn thông tin công trình. Hồ sơ HSE, Cung ứng, Tài chính và tài liệu dự án dùng `OperationalProjectId`. Nhiệm vụ thi công, Nhật ký và Punch thuộc Dự án, với bộ hồ sơ thiết kế nguồn tùy chọn (bước 2). Nghiệm thu, Hoàn công và Bàn giao cũng thuộc Dự án với bộ hồ sơ nguồn tùy chọn (bước 3, FR-025 đến FR-029); Giấy phép đã dùng `OperationalProjectId`. Một Dự án có nhiều bộ hồ sơ thiết kế (`DesignProject`).
- **Đội ngũ dự án và phân công**: thành viên theo vai trò trong dự án, phân công có lịch sử bàn giao.
- **Nhóm công việc phòng ban (Department work package)**: thuộc Dự án, phòng nhận việc, trưởng nhóm, mục đích nghiệp vụ, tùy chọn gắn hợp đồng.
- **Công việc**: mã WBS, người thực hiện, người xác nhận, tiền nhiệm, người theo dõi CC, KPI, tệp đính kèm, cây cha con.
- **Bản chụp tiến độ liên phòng** (`ProjectScheduleProgressSnapshot`, Implemented): một dòng mỗi Dự án mỗi ngày, giữ các số tổng và PM lúc chụp của FR-069; không lưu chi tiết hạng mục lá.
- **Ủy quyền duyệt**: người ủy quyền, người nhận, khoảng ngày, loại hồ sơ, lý do, trạng thái thu hồi.
- **Biên bản họp (BB-13)** (`ProjectMeetingMinute`): thuộc Dự án, ngày họp, tiêu đề, người tham dự, nội dung, các kết luận, lịch sử sửa. Công việc giữ liên kết tới kết luận sinh ra nó.
- **Báo cáo ngày**: người gửi, ngày, dòng công việc, đề xuất, kế hoạch ngày mai, nhận xét.
- **Phiếu khiếu nại và bảo hành (PH-12)**: thuộc Dự án và Khách hàng, mã theo dự án, loại, nội dung, ngày nhận, ảnh, người lập, người được giao, cách xử lý, xác nhận của khách, kết luận hợp lý, công việc cải tiến liên kết, lịch sử chuyển trạng thái, hạn xử lý của vòng hiện tại và dấu đã nhắc quá hạn.

## Success Criteria

### Measurable Outcomes

- **SC-001**: Mọi bản ghi nghiệp vụ mới của các phân hệ 002, 005, 006, 007, 008 truy được về một mã Dự án.
- **SC-002**: 0 công việc có KPI ở trạng thái Verified mà người xác nhận trùng người thực hiện (kiểm tra bằng test tích hợp).
- **SC-003**: Mọi lần đổi mã dự án có đủ năm trường lịch sử: mã cũ, mã mới, lý do, người đổi, thời điểm.
- **SC-004**: Mỗi yêu cầu ghi trùng phiên bản trả xung đột đồng thời, không ghi đè dữ liệu.
- **SC-005**: Thay đổi chu kỳ nhắc hoặc ngưỡng sắp đến hạn trong Cài đặt có hiệu lực mà không cần deploy.
- **SC-006** (Implemented: đạt trên kiểm thử migration với dữ liệu dựng sẵn): Sau khi chuyển, 100% hồ sơ trong sáu loại hồ sơ Thi công có Dự án, 0 hồ sơ thiết kế mồ côi có hồ sơ Thi công, và số dòng mỗi loại bằng số trước khi chuyển (kiểm bằng diễn tập trên bản sao cơ sở dữ liệu SQL Server và test chuỗi SQL của migration; test tích hợp dùng InMemory nên không chạy SQL này).

## Assumptions

- Bước 3 của FR-025 (nghiệm thu, bàn giao và hoàn công) dùng lại các quyết định chủ sở hữu ngày 07/12/2026 của bước 2 (quyền theo đội Dự án, gỡ liên kết khi xóa bộ hồ sơ, bộ hồ sơ nguồn người tạo xem được, người được giao hồ sơ thấy được Dự án). Điều kiện sẵn sàng bàn giao tính theo Dự án suy ra từ quy tắc một bàn giao mỗi Dự án.
- Bộ hồ sơ nguồn của nhiệm vụ thi công, nhật ký và Punch không đổi sau khi tạo (giữ như bước 1). Ngoại lệ (chủ sở hữu chốt 07/12/2026): Punch chưa có bộ hồ sơ nguồn được người xác nhận (quyền `construction.punch.verify`: Trưởng phòng CM, PM) gắn một bộ hồ sơ của cùng Dự án khi xác nhận với nguyên nhân Thiết kế, một lần; đổi sang bộ khác trả mã `PUNCH_SOURCE_DOSSIER_FIXED`, gắn khi nguyên nhân khác Thiết kế trả `PUNCH_SOURCE_DOSSIER_DESIGN_ONLY`. Punch lỗi Thiết kế mất bộ hồ sơ nguồn vì bộ hồ sơ bị xóa vẫn sửa được các trường khác; chỉ khi đổi nguyên nhân hoặc người chịu trách nhiệm thì server kiểm lại. Lỗi đã xác nhận không xác nhận lại được; muốn đổi nguyên nhân thì mở lại lỗi. Lý do: nguyên nhân gốc chỉ rõ khi xác nhận, và ghi nhận lại lỗi làm mất số lần mở lại và thời gian đóng dùng cho KPI. Không xây aggregate liên phân hệ mới trên `DesignProjectId`.
- Mã WBS của nhiệm vụ thi công là duy nhất trong một Dự án (chủ sở hữu chốt 07/12/2026), vì tiến độ CM lập theo Dự án và tìm công việc cha theo mã WBS. Server kiểm khi lập bản nháp tiến độ CM và trả mã `wbsDuplicate` kèm hướng dẫn sửa; kiểm tra trước của migration (51035) không xét WBS, nên buổi diễn tập trên bản sao dữ liệu thật liệt kê thêm các mã WBS trùng trong một Dự án.
- FR-028 thu hẹp "dừng khi còn hồ sơ mồ côi" thành "dừng khi hồ sơ mồ côi có hồ sơ Thi công", vì ứng dụng chạy migration lúc khởi động và vẫn tạo được bộ hồ sơ chưa gắn Dự án; chủ sở hữu xác nhận ngày 07/12/2026.
- Ba bước chuyển hồ sơ Thi công sang Dự án phát hành cùng nhau (chủ sở hữu chốt 07/12/2026): bước 1 vào `main` nhưng chỉ triển khai sau khi bước 2 và 3 vào `main`, vì riêng bước 1 thì điều kiện sẵn sàng bàn giao chưa xét Punch và nghiệm thu của bộ hồ sơ khác cùng Dự án.
- Hai quy tắc xung đột ở FR-028 (Dự án của hợp đồng khác Dự án của bộ hồ sơ; trùng khóa duy nhất khi gộp) suy ra từ yêu cầu hiến pháp về quy tắc xung đột; chủ sở hữu chưa nêu riêng. Chuyển theo ba PR nối tiếp: cột mới và backfill, rồi nhóm nhiệm vụ, nhật ký, Punch, rồi nhóm nghiệm thu, bàn giao, hoàn công.
- Danh sách người chọn lấy từ danh bạ nhân sự, không cần quyền quản lý người dùng và không hiện số điện thoại.
- Tệp công việc lưu trên máy chủ, không vào danh mục Drive.
- PH-12 (issue #528): ảnh và tệp xác nhận của khách lưu trên máy chủ và đồng thời vào hàng đợi tài liệu dự án (FR-042). Người lập phiếu nhập khách hàng và dự án từ danh sách, không gõ tay. "Giao việc" khi lập phương án sửa tạo một việc CV-01 (FR-041). QT-12 (`Bo_quy_trinh_quan_ly_cong_viec`) đòi công việc cải tiến có nguyên nhân, hành động khắc phục, người làm, hạn và kiểm tra hiệu quả; bản này đã có đủ năm mục. Công việc cải tiến (FR-039) giữ nội dung ở bản ghi gắn phiếu và có một việc CV-01 đi kèm (cột `SourceComplaintId` và `SourceComplaintStep` của việc). Nhóm công việc đòi một nhóm phòng ban và người dẫn nhóm: lấy của người xử lý lần đầu giao việc, và việc lấy nhóm của người làm; người xử lý chưa có nhóm phòng ban thì bị chặn kèm câu bảo quản trị viên gán nhóm. FR-095 quy định cách hiện nhãn khi lập phiếu sau ngày nhận, FR-098 thêm hạn riêng từng phiếu. Đã có ủy quyền xử lý và nhắc quá hạn (issue #748, FR-082 đến FR-085). Chưa có xóa vĩnh viễn phiếu. Quyền xem: "đội dự án xem phiếu của dự án" (issue #528) và "quyền xem theo RACI đội dự án" (QT-12) được làm bằng quyền `operations.complaints.view`, cấp mặc định cho mọi vai trò đang giữ quyền xem dự án; máy chủ trả phiếu của dự án mà người đó ở trong đội, và mọi phiếu cho người có quyền xem mọi dự án (theo PRD v2 mục 3: người ngoài đội không xem dự án, trừ BGĐ và trưởng bộ phận liên quan; mặc định gồm Kế toán và các trưởng bộ phận). Quản trị viên thu hồi hoặc cấp thêm ở ma trận vai trò. Ngày "hôm nay" khi kiểm ngày nhận và ngày khách xác nhận lấy theo múi giờ hiển thị ADMIN cấu hình. Đóng dự án theo Q-06 thuộc issue #529.

## Yêu cầu khách hàng chưa giao (Target)

Nguồn: `Bo_quy_trinh_quan_ly_cong_viec_NICON` (QT-00, QT-06, QT-07, QT-08) và `Gop_y_lap_trinh_v2` trong `docs/Nicon/MoMs/2026-11-19/`. Đây là yêu cầu của khách, không phải hành vi đã giao.

- **Target**: Bảy giai đoạn và bảy cổng; chưa qua cổng thì hệ thống khóa chức năng của giai đoạn sau (N-11). Code hiện có trạng thái dự án Planning, Active, OnHold, Completed, Cancelled (FR-003) và Cổng 1 ở `002-crm-sales`; chưa có cơ chế khóa chung giữa các giai đoạn. Cổng 6 và 7 đã có điều kiện chặn và bước duyệt riêng (User Story 10); cả hai đã giao.
  - Cổng 1: đi tiếp hoặc dừng. Phiếu đánh giá cơ hội đã giao ở `002-crm-sales` FR-004; chưa có khóa theo giai đoạn dự án. Cổng 2: duyệt giá hoặc nộp thầu, Trưởng bộ phận Kinh doanh rồi Ban giám đốc, kèm biên lợi nhuận tối thiểu.
  - Cổng 3: ký hợp đồng và mở dự án, Pháp lý, Trưởng bộ phận Kinh doanh rồi Giám đốc; cần PM, đội dự án, tiến độ tổng thể, BOQ hợp đồng và lịch mốc thu.
  - Cổng 4: đủ điều kiện thi công, Chủ nhiệm thiết kế rồi PM (xem `005-construction`). Cổng 5: nghiệm thu đợt, CHT, Phòng CM, PM.
  - Cổng 6: bàn giao và quyết toán, PM rồi Ban giám đốc. Cổng 7: đóng dự án, PM rồi Ban giám đốc (xem User Story 10, issue #529).
- **Target**: Giai đoạn 6 và 7 chưa giao hết: đánh giá thầu phụ sau thi công, chăm sóc khách hàng định kỳ. Lịch chăm sóc định kỳ không tạo việc mới cho khách hàng đã lưu trữ (`002-crm-sales` FR-055). Đã giao: số tháng bảo hành, hạn bảo hành, nhắc trước hạn, bài học kinh nghiệm và cổng 7 đóng dự án (FR-052 đến FR-060).
- **Implemented**: Phiếu khiếu nại và bảo hành PH-12 (Ban giám đốc phân công, PM đóng phiếu), xem User Story 9 và FR-033 đến FR-040; phương án sửa và công việc cải tiến là việc CV-01 (FR-039, FR-041), tệp vào hàng đợi Drive (FR-042). Hạn xử lý, nhắc quá hạn và ủy quyền xử lý ở FR-082 đến FR-085 (issue #748). Nhãn ghi trễ và mặc định 5 ngày lịch đã giao theo FR-095 và FR-096. Hạn riêng từng phiếu là **Target** theo FR-098. Đóng dự án theo Q-06 đã giao ở cổng 7 (FR-057 đến FR-061, issue #529).
- **Implemented**: Biên bản họp BB-13 theo Dự án, giao việc từ biên bản, tổng hợp sáng thứ Hai, xem User Story 12 (issue #749).
- **Target**: Góp ý v2 dòng 166 ghi Chỉ huy trưởng giao việc trong BCH. Chỉ huy trưởng chưa được cấp `work.packages.assign`, nên phần này chưa giao.
- **Target**: Tổng hợp báo cáo ngày theo tuần (CV-02) cho buổi họp, biên bản họp phòng ban không thuộc Dự án, đưa biên bản vào thư mục Drive của giai đoạn (QT-08 bước 1 và 5, BB-13).
- **Implemented**: Phiếu gia hạn tiến độ PH-09 và tiến độ cuốn chiếu 2 tuần do BCH cập nhật (M-08), xem `005-construction` User Story 10 và 11.
- **Target**: Mã việc ngắn dạng `PJ-yyyy-nnnn-WPnn` thay mã `WP-yyyy-` kèm chuỗi ngẫu nhiên (N-08).
- **Target**. Quyết định ngày 13/12/2026 về lưu trữ và xóa vĩnh viễn nằm ở `010-platform` FR-022.
- **Target**: Câu 1 (19/11): dự án của cơ hội trượt đóng với trạng thái Trượt kèm lý do. Code không có trạng thái Trượt (FR-003).
- **Target**: Câu 4 (19/11): công việc đi Mới, Đang làm, Chờ xác nhận, Xong. Luồng đã giao và người bấm Xong là trưởng nhóm công việc (FR-009); chủ sản phẩm giữ cách này ngày 11/12/2026. Còn lại nhãn: giao diện đang ghi "Đã xác nhận KPI" cho trạng thái `Verified`, cần đổi thành "Xong" ở bốn ngôn ngữ kèm migration cho bản dịch chưa bị ADMIN sửa, vì `TranslationSeeder` không ghi đè bản dịch đã có.

## Liên kết

- Module liên quan: `002-crm-sales` (Cơ hội, Báo giá, Hợp đồng), `006-procurement-boq` (BOQ), `008-documents-drive` (tài liệu dự án), `009-reports-kpi` (KPI từ công việc xác nhận).
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 9.
- [Issue #867, mục 1 đến 3](https://github.com/daonguyen1610/Nihome31042025/issues/867).
