# Module Specification: Tài chính

**Module**: 007-finance (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-29

**Nguồn**: `docs/user_guide.md` mục 2.5.2 bước 4 và 11, mục 3.6; `docs/application_developer.md` mục 8.5, 8.6

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Theo dõi phải thu (hợp đồng đầu ra), phải trả (hợp đồng đầu vào), đề nghị thanh toán đầu vào, phát sinh (VO) và phụ lục, rà soát thương mại của Tài chính, kỳ kế toán. Hợp đồng chỉ có một bản ghi trong Sổ hợp đồng (`002-crm-sales`). Màn hình Tài chính lọc và theo dõi, không tạo bản hợp đồng thứ hai.

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Theo dõi phải thu (lọc hợp đồng đầu ra) | Implemented | |
| Theo dõi phải trả (lọc hợp đồng đầu vào) | Implemented | |
| Đề nghị thanh toán đầu vào, tạo phiên bản mới khi QS bị thay thế hoặc khoản phạt cần kiểm tra lại | Implemented | FR-005 |
| Đợt chi tuần: khóa đợt, duyệt từng khoản, ghi chi từ ngày chi, xuất Excel (HD-03) | Implemented | FR-026 đến FR-034. Chưa đối soát 3 bên |
| VO ở hợp đồng (phụ lục thương mại) | Implemented | |
| VO từ công trường PH-05, hạn mức B, phiên bản BOQ mới | Implemented | Chính sách VO chính thức còn mở |
| Rà soát thương mại của báo giá và hồ sơ thầu | Implemented | Mô tả ở `002-crm-sales` |
| Kỳ kế toán, bút toán điều chỉnh và đảo | Implemented | |
| Hồ sơ thanh toán hai chiều, điều kiện thanh toán theo QS hai chiều | Partial | Chưa có chứng từ cho 4 loại gói |
| Thông báo và công văn thanh toán khi đợt thu quá hạn (HD-06) | Implemented | FR-019 đến FR-025 |
| Thu, chi thực tế và dòng tiền dự án (#753) | Implemented | FR-043 đến FR-051 |
| Lãi lỗ dự án, so chi phí với Dự chi và phần đã ký (#753) | Implemented | FR-055 đến FR-061 |
| Xuất phiếu thu, phiếu chi cho phần mềm kế toán (#753) | Implemented | FR-062 |
| Tạm ứng và trả trước | Open decision | Kế toán (chị K) và Ban giám đốc chốt (FR-016) |
| Chặn thanh toán vượt giá trị hợp đồng mua vào và vượt giá trị QS đầu vào (#743) | Implemented | FR-035 đến FR-037, FR-039 |
| Chủ đầu tư xác nhận VO, mở khối lượng cho đợt QS đầu ra (#743) | Implemented | FR-038; quy tắc đợt QS ở `005-construction` FR-025 |
| Lưu trữ, khôi phục, xóa vĩnh viễn phụ lục hợp đồng (#739) | Implemented | FR-040 đến FR-042 |
| Thanh toán đầu vào không gắn đợt QS (#888) | Implemented | FR-052 |
| Nhóm Tài chính kế toán: menu, tổng quan hợp đồng, phiếu thu chi, thuế, hợp đồng vay và khế ước (#961) | Implemented | FR-063 đến FR-078 |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ User Story 2 đến 4, FR-003, FR-006, FR-011, FR-040 đến FR-042 và FR-052. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Trạng thái của phụ lục hợp đồng

```mermaid
stateDiagram-v2
  [*] --> Nhap
  Nhap --> DaGui: Gửi duyệt
  DaGui --> DaDuyet: Duyệt
  DaGui --> TuChoi: Từ chối
  TuChoi --> Nhap: Sửa lại
  Nhap --> LuuTru: Lưu trữ kèm lý do
  TuChoi --> LuuTru: Lưu trữ kèm lý do
  DaGui --> LuuTru: Lưu trữ kèm lý do, cần quyền duyệt
  DaDuyet --> LuuTru: Lưu trữ kèm lý do, cần quyền duyệt
  LuuTru --> TrangThaiCu: Khôi phục trước hạn
  LuuTru --> [*]: Xóa vĩnh viễn sau khi xem ảnh hưởng và nhập mã
  state "Nháp" as Nhap
  state "Đã gửi duyệt" as DaGui
  state "Đã duyệt" as DaDuyet
  state "Từ chối" as TuChoi
  state "Đã lưu trữ" as LuuTru
  state "Trạng thái trước khi lưu trữ" as TrangThaiCu
```

### Hai chiều tiền: phải thu và phải trả

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Sổ hợp đồng: một bản ghi<br/>cho mỗi hợp đồng"] --> B["Hợp đồng đầu ra, Upstream,<br/>với khách hàng"]
  A --> C["Hợp đồng đầu vào,<br/>Downstream, với nhà cung<br/>cấp hoặc thầu phụ"]
  B --> D["Kế toán ghi từng khoản thu<br/>theo đợt"]
  D --> G{"Đủ phần của đợt hoặc<br/>đủ giá trị quyết toán?"}
  G -->|"Chưa"| H["Theo dõi phần còn phải thu"]
  G -->|"Đủ"| I["Đã thanh toán"]
  I -->|"Đảo thu hoặc quyết toán<br/>làm thiếu tiền"| J["Đã yêu cầu"]
  J --> H
  H --> D
  C --> E["Theo dõi phải trả"]
  C --> F["Đề nghị thanh toán đầu vào"]
```

Hai chiều không gộp. Màn hình Tài chính lọc và theo dõi, không tạo bản hợp đồng thứ hai.

### Nhắc nợ đợt thu quá hạn

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Đợt thu đã ký, quá hạn<br/>và còn nợ"] --> B["Quá 1 ngày: thông báo<br/>số tiền còn thiếu"]
  B --> C["Quá 15 ngày: tạo thêm công<br/>văn thanh toán"]
  B --> D["Sales và Kế toán nhận<br/>thông báo"]
  C --> D
  D --> E["Kế toán tải về, kiểm tra,<br/>gửi khách ngoài hệ thống"]
  E --> F["Kế toán ghi ngày gửi"]
```

Số ngày 1 và 15 là mặc định, ADMIN đổi được.

### Đề nghị thanh toán đầu vào

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Nhap
  Nhap --> DangKiemTra: Hợp đồng khác Cung ứng,<br/>không gắn QS: phải có<br/>lý do
  DangKiemTra --> SanSang: Kế toán phụ trách xác<br/>nhận, cần ít nhất một<br/>chứng từ; hợp đồng khác<br/>Cung ứng không gắn QS:<br/>kiểm lại lý do
  DangKiemTra --> DaTuChoi: Từ chối
  DaTuChoi --> Nhap: Tạo revision, kèm lý do
  DangKiemTra --> Nhap: Revision khi QS đã gắn<br/>không còn hợp lệ
  SanSang --> Nhap: QS không còn hợp lệ hoặc<br/>khoản phạt cần kiểm tra lại
  DaPheDuyet --> Nhap: QS không còn hợp lệ hoặc<br/>khoản phạt cần kiểm tra lại
  SanSang --> DaPheDuyet: Người được chọn duyệt<br/>khoản này trong đợt<br/>chi
  SanSang --> DaTuChoi: Trả lại trong đợt chi,<br/>hoặc từ chối khi chưa<br/>vào đợt
  DaPheDuyet --> DaThanhToan: Ghi số thực chi vào dòng tiền
  DaPheDuyet --> DaHuy: Ban giám đốc huỷ, kèm<br/>lý do
  DaThanhToan --> DaDao: Đảo trong kỳ chưa đóng
  DaDao --> [*]
  state "Đã đảo" as DaDao

  note right of Nhap
    Dự án Đã hủy khóa tạo, sửa, gửi và lập revision.
    Khoản đã duyệt vẫn xử lý chi theo FR-053.
  end note
  state "Nháp" as Nhap
  state "Đang kiểm tra" as DangKiemTra
  state "Sẵn sàng phê duyệt" as SanSang
  state "Đã phê duyệt" as DaPheDuyet
  state "Đã từ chối" as DaTuChoi
  state "Đã thanh toán" as DaThanhToan
  state "Đã hủy" as DaHuy
```

Implemented (#743): bước chuyển sang Sẵn sàng phê duyệt, bước duyệt trong đợt và bước ghi đã chi còn kiểm trần giá trị hợp đồng và giá trị QS đầu vào:

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Kiểm tra, duyệt hoặc ghi<br/>đã chi một đề nghị"] --> B{"Cộng khoản này thì vượt<br/>trần hợp đồng, hoặc vượt<br/>giá trị QS đầu vào?"}
  B -->|"Không"| C["Chuyển bước"]
  B -->|"Có"| D["Dừng, nêu phần vượt và<br/>căn cứ còn thiếu"]
  D --> E{"Thêm được căn cứ? Phụ lục<br/>(khi trần không phải giá trị<br/>quyết toán) hoặc đợt QS<br/>được duyệt"}
  E -->|"Được"| A
  E -->|"Không"| F["Từ chối đề nghị, đề nghị<br/>đã duyệt thì hủy"]
```

Đề nghị chỉ được duyệt trong đợt chi tuần. Khi QS đã gắn bị thay thế, hệ thống dừng kiểm tra, duyệt và chi. Nếu khoản phạt trên đề nghị có tranh chấp hoặc số dư thay đổi khiến đề nghị cần kiểm tra lại, hệ thống chặn duyệt và chi. Kế toán phụ trách tạo phiên bản mới theo FR-005, gửi kiểm tra rồi trình duyệt lại.

**Implemented (FR-053)**. Với Dự án Đã hủy, dừng tạo, sửa, chuyển kiểm tra, xác nhận đạt và duyệt đề nghị. Giữ thao tác xử lý cuối theo FR-053, gồm ghi đã chi cho đề nghị đã duyệt trước khi Dự án hủy.

### Đợt chi tuần

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Kế toán kiểm tra đề nghị"] --> B{"Trước giờ chốt thứ 6?"}
  B -->|Có| C["Đợt của tuần này"]
  B -->|Không| D["Đợt tuần sau"]
  C --> E["Sau giờ chốt: Kế toán khóa<br/>đợt, chọn người duyệt"]
  D --> E
  E --> K{"Khoản phạt cần kiểm tra<br/>lại trước khi duyệt?"}
  K -->|Có| H["Kế toán phụ trách tạo phiên bản<br/>mới, ghi lý do và gửi lại"]
  K -->|Không| F{"Người được chọn quyết từng<br/>khoản theo số thực chi"}
  F -->|Duyệt| L{"Khoản phạt cần kiểm tra<br/>lại trước khi chi?"}
  L -->|Có| H
  L -->|Không| G["Từ ngày chi, kế toán xác nhận<br/>và nhập tỷ giá nếu là ngoại tệ"]
  G --> I["Lưu ngày công ty và tỷ giá.<br/>Ghi số thực chi vào dòng tiền"]
  F -->|"Trả lại, kèm lý do"| H
  H --> A
```

Giờ chốt, ngày chốt và ngày chi đọc từ Cấu hình KPI, mặc định 17:00 thứ 6 và thứ 3. Chỉ tiêu KPI chi đúng đợt dùng cùng giờ chốt.

### Phát sinh (VO) từ công trường

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["CHT hoặc QS lập VO"] --> B["Chờ Phòng CM kiểm tra"]
  B --> C["Đã kiểm tra: cộng trị tuyệt đối<br/>từng dòng trước VAT (số lớn hơn giữa<br/>tiền VO và tiền vào BOQ), so với B"]
  C --> D{"Vượt hạn mức B? B chưa<br/>nhập thì coi là vượt"}
  D -->|"Không"| E["PM của dự án duyệt"]
  D -->|"Có"| F["Ban giám đốc duyệt"]
  E --> G{"Kết quả"}
  F --> G
  G -->|"Trả lại kèm lý do"| A
  G -->|"Duyệt"| H["Đã duyệt: tạo phiên bản<br/>BOQ mới, BOQ cũ cộng phát<br/>sinh"]
  H --> I{"VO đổi giá với chủ đầu tư?"}
  I -->|"Có"| J["Tạo phụ lục hợp đồng Đã<br/>gửi duyệt, chỉ cộng vào<br/>giá trị hiện tại khi được<br/>duyệt"]
  I -->|"Không, VO nội bộ"| K["Không có phụ lục, không<br/>mở khối lượng cho đợt QS<br/>đầu ra"]
  J --> N["Chưa có xác nhận của chủ đầu tư"]
  N --> L["ghi ngày chủ đầu tư xác<br/>nhận và bản ký lên VO"]
  L --> M["khối lượng tăng<br/>được vào đợt QS đầu ra"]
  L -->|"thu hồi, kèm lý<br/>do"| N
```

Người lập, người kiểm tra và PM của dự án khác không duyệt VO. Người lập VO không duyệt phụ lục.

**FR-017, FR-054**. Ở bước Phòng CM xác nhận, cộng trị tuyệt đối của thành tiền từng dòng trước VAT rồi so với B. Mỗi dòng lấy số lớn hơn giữa thành tiền theo VO và giá trị vào BOQ. Bằng hoặc dưới B đã đặt thì dùng nhánh trong hạn mức. Vượt B hoặc B trống thì dùng nhánh Ban giám đốc.

**Implemented (FR-053)**. Với Dự án Đã hủy, giữ đường xem và trả lại VO. Tạo, sửa, gửi, gửi lại, xác nhận đạt và duyệt bị chặn.

### Kỳ kế toán

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> DangMo
  DangMo --> DangDong
  DangDong --> DaDong
  DaDong --> BuTru: Sửa số đã khóa chỉ qua<br/>bút toán điều chỉnh<br/>hoặc đảo

  state "Đang mở" as DangMo
  state "Đang đóng" as DangDong
  state "Đã đóng" as DaDong
  state "Bút toán điều chỉnh: người<br/>lập, người gửi, kế toán<br/>phụ trách không tự duyệt" as BuTru
```

Đóng kỳ chưa khóa số liệu hợp đồng, đợt thanh toán và đề nghị thuộc kỳ đó (khoảng trống của FR-011).

### Dòng tiền dự án

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Chọn dự án và năm"] --> B{"Tháng trước ngày<br/>chốt số dư đầu kỳ?"}
  B -->|"Có"| C["Chỉ liệt kê chứng từ"]
  B -->|"Không"| D["Lấy số dư đã nhập hoặc<br/>cuối tháng trước"]
  D --> E["Cộng thu, trừ chi<br/>theo tỷ giá từng chứng từ"]
  E --> F["Trừ khoản đảo khỏi thu<br/>hoặc chi vào ngày đảo"]
  F --> G["Xem số dư cuối tháng<br/>và xuất Excel"]
```

### Lãi lỗ dự án và chi phí so với BOQ

**Implemented (FR-055 đến FR-061)**.

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["QS đầu ra đã duyệt"] --> B["Doanh thu trước VAT"]
  C["QS đầu vào đã duyệt"] --> D{"Hợp đồng có dòng<br/>cùng mã và đơn vị?"}
  D -->|"Có"| E["Khối lượng nhân<br/>đơn giá hợp đồng"]
  D -->|"Không"| F["Số tiền QS gồm VAT,<br/>có đánh dấu"]
  G["Phiếu xuất kho đã ghi sổ"] --> H["Giá bình quân<br/>sau mỗi lần nhập"]
  E --> I["Chi phí trực tiếp"]
  F --> I
  H --> I
  B --> J["Lãi gộp theo tháng,<br/>năm và lũy kế"]
  I --> J
  I --> K["So với Dự chi,<br/>phần đã ký và chi phí dự kiến"]
```

### Thu chi theo hợp đồng (Implemented, #961)

```mermaid
flowchart TD
    A[Tab Phiếu thu chi] --> B{Loại}
    B -->|Tạo phiếu thu| C[Chọn hợp đồng với khách hàng]
    C --> D[Ghi thu theo đợt]
    D --> E{Trong trần và kỳ còn mở?}
    E -->|Không| F[Chặn, nêu lý do]
    E -->|Có| G[Phiếu thu]
    B -->|Tạo đề nghị chi| H[Chọn hợp đồng với thầu phụ hoặc nhà cung cấp]
    H --> I[Xem Dự chi của hợp đồng, chỉ cảnh báo]
    I --> J[Đề nghị thanh toán]
    J --> K[Đợt chi tuần được duyệt]
    K --> L[Ghi Đã chi]
    G --> M[Danh sách phiếu và dòng tiền]
    L --> M
    M --> N[Xuất sang phần mềm kế toán]
```

### Khoản vay (Implemented, #961)

```mermaid
flowchart TD
    A[Ghi hợp đồng vay đã ký] --> B[Đang hiệu lực]
    B --> C[Thêm khế ước]
    C --> D{Trong số tiền vay hoặc hạn mức?}
    D -->|Không| E[Chặn, ghi phần còn dùng được]
    D -->|Có| F[Nhập lịch trả gốc và lãi]
    F --> G[Ghi khoản trả]
    G --> H{Còn dư nợ gốc?}
    H -->|Có| G
    H -->|Không| I[Khế ước đã trả hết gốc]
    I --> J{Mọi khế ước đã trả hết gốc và đủ lãi trên lịch?}
    J -->|Không| B
    J -->|Có| K[Người quản lý tất toán hợp đồng]
    K --> M[Đã tất toán]
    M -->|Đảo một khoản trả| B
    B -->|Chưa có khế ước còn hiệu lực| L[Hủy kèm lý do]
```

## User Scenarios & Testing

### User Story 1 - Theo dõi phải thu và phải trả (Priority: P1)

Kế toán và Tài chính lọc hợp đồng đầu ra và đầu vào, thấy giá trị hiện tại, khoản kế tiếp, rủi ro, đợt quá hạn.

**Why this priority**: là màn hình làm việc hằng ngày của Kế toán.

**Independent Test**: lọc theo từng tiêu chí, xuất CSV, mở một dòng và quay lại danh sách đã lọc.

**Acceptance Scenarios**:

1. **Given** Theo dõi phải thu, **Then** chỉ hợp đồng đầu ra (Upstream, với khách hàng). Theo dõi phải trả chỉ hợp đồng đầu vào (Downstream, với nhà cung cấp, thầu phụ). Hai chiều không gộp.
2. **Given** VO đã duyệt, **Then** giá trị hiện tại cộng VO đã duyệt. VO Nháp, Từ chối không cộng.
3. **Given** xuất CSV, **Then** gồm toàn bộ kết quả lọc, không chỉ trang hiện tại.
4. **Given** Kế toán, **When** sửa hợp đồng đầu vào, **Then** chỉ sửa được lịch, kế toán phụ trách, trạng thái thanh toán. Thông tin chính, trạng thái pháp lý, tệp, phụ lục và xóa cần quyền CRM tương ứng.
5. **Given** Tài chính toàn danh mục, **When** thiếu quyền xem mọi dự án, **Then** chỉ chọn được hợp đồng trong phạm vi dự án của mình.

---

### User Story 2 - Đề nghị thanh toán đầu vào (Priority: P1)

Kế toán lập đề nghị thanh toán cho hợp đồng đầu vào và kiểm tra. Đề nghị đã kiểm tra được gom vào đợt chi tuần, người được chọn (khác người chuẩn bị) duyệt hoặc trả lại từng khoản.

**Why this priority**: là điểm chi tiền, cần tách nhiệm vụ.

**Independent Test**: đi hết trạng thái bằng các vai trò khác nhau, thử tự duyệt, thay QS giữa chừng.

**Acceptance Scenarios**:

1. **Given** đề nghị Nháp, **When** chọn đợt QS đầu vào đã duyệt của đúng hợp đồng, **Then** lưu. Bỏ trống theo FR-052.
2. **Given** người lập, sửa, gửi hoặc kiểm tra, **When** duyệt chính đề nghị đó, **Then** server từ chối.
3. **Given** QS đã gắn bị thay thế, **Then** kiểm tra, duyệt và chi dừng lại. Tạo revision kèm lý do giữ bản trước, tài liệu và số hóa đơn.
4. **Given** đề nghị Đang kiểm tra, Sẵn sàng phê duyệt hoặc Đã phê duyệt, **When** QS đã gắn không còn hợp lệ, **Then** người có quyền được tạo phiên bản mới. Với đề nghị Đã từ chối, người có quyền được tạo phiên bản mới cả khi không gắn QS.
5. **Given** liên kết QS, **Then** chỉ ghi nguồn gốc, không thay kiểm tra hóa đơn, chứng từ, hợp đồng.
6. **Given** đợt thanh toán đã có đề nghị, **Then** không xóa được đợt đó.
7. **Given** đề nghị được kiểm tra lúc 16:00 thứ 6, **Then** vào đợt tuần đó; kiểm tra lúc 18:00 thì vào đợt sau.
8. **Given** đợt có 5 khoản, **When** người được chọn duyệt 4 và trả lại 1 kèm lý do, **Then** chỉ 4 khoản ghi chi được, từ ngày chi.
9. **Given** đề nghị chưa kiểm tra, **Then** không vào được đợt; không có đường duyệt đề nghị ngoài đợt.
10. **Given** hợp đồng đầu vào 1,000,000,000 không có phụ lục, đã có đề nghị 700,000,000 Đã thanh toán, **When** kế toán kiểm tra đề nghị 300,000,000, **Then** được. **When** đề nghị là 300,000,001, **Then** server từ chối, nêu mã đề nghị, số hợp đồng, phần vượt 1 đồng và phụ lục đã duyệt còn thiếu.
11. **Given** đề nghị bị chặn ở kịch bản 10, **When** phụ lục tăng giá trị hợp đồng được duyệt, **Then** kiểm tra lại được. Phụ lục Nháp hoặc Đã gửi duyệt không mở được.
12. **Given** đề nghị Đã phê duyệt được tạo revision vì QS bị thay thế, **Then** số tiền của nó chỉ được tính một lần khi kiểm tra lại.
13. **Given** QS đầu vào xác nhận 100,000,000, đã có đề nghị 100,000,000 Đã thanh toán, rồi đợt QS thay thế xác nhận 120,000,000, **When** kế toán kiểm tra đề nghị mới gắn đợt thay thế, **Then** 20,000,000 được, 20,000,001 bị từ chối, nêu mã đợt QS và phần vượt, dù hợp đồng còn đủ giá trị.
14. **Given** đợt QS A 100 đã chi 100, A bị đảo rồi lập lại A' 100, **When** kiểm tra đề nghị 1 đồng gắn A', **Then** từ chối và nói tiền đã chi trên đợt bị đảo vẫn được tính. **When** hợp đồng có thêm đợt B 50, **Then** đề nghị 50 được, 51 bị từ chối.
15. **Given** hợp đồng 1,000 đã quyết toán 900, **Then** đề nghị vượt 900 bị từ chối, thông báo nói trần là giá trị quyết toán. **Given** quyết toán 1,100 không có phụ lục, **Then** trần vẫn là 1,000.
16. **Given** đề nghị Nháp của hợp đồng thầu phụ không gắn QS, **When** gửi kiểm tra không có lý do hoặc lý do dưới 3 ký tự, **Then** server từ chối (`PAYMENT_QS_REASON_REQUIRED`). **When** gửi kèm lý do "Tạm ứng theo điều 5 hợp đồng", **Then** được; sau khi kế toán phụ trách xác nhận, dòng đợt chi ghi "Không gắn QS" kèm lý do đó.
17. **Given** hợp đồng thầu phụ đang có đợt QS đầu vào chờ Phòng CM hoặc PM, **When** gửi và kiểm tra đề nghị không gắn QS có lý do, **Then** được, và kế toán, người duyệt đợt chi thấy mã đợt đang chờ.
18. **Given** hợp đồng loại Cung ứng, **When** gửi đề nghị không gắn QS không lý do, **Then** được, không có cảnh báo.
19. **Given** đề nghị Đang kiểm tra gửi trước quy tắc này, không có lý do, **When** kế toán phụ trách xác nhận, **Then** từ chối cho đến khi kế toán nhập lý do.
20. **Given** hợp đồng thầu phụ đã có đề nghị không gắn QS 100,000,000 Đã thanh toán, **When** người duyệt xem dòng đề nghị gắn QS của hợp đồng đó, **Then** thấy "Đã tính 100,000,000 ₫ vào các đề nghị khác không gắn QS."
21. **Given** đề nghị Sẵn sàng phê duyệt có khoản phạt bị tranh chấp, **When** người được chọn duyệt đề nghị trong đợt chi, **Then** hệ thống từ chối, kể cả khi đã có kết quả tranh chấp. Kế toán phụ trách tạo được phiên bản mới dù QS vẫn hợp lệ.
22. **Given** đề nghị Đã phê duyệt không gắn QS, **When** số dư khoản phạt thay đổi khiến số đã tính không còn đúng, **Then** hệ thống chặn ghi chi. Kế toán phụ trách tạo được phiên bản mới để kiểm tra và trình duyệt lại. Kế toán khác không được tạo phiên bản mới vì lý do này.
23. **Given** hóa đơn 1.000.000 đồng và khoản khấu trừ 300.000 đồng, **When** kế toán khóa đợt rồi ghi chi sau khi duyệt, **Then** đợt chi và dòng tiền đều ghi 700.000 đồng. Trần hợp đồng và trần QS vẫn tính 1.000.000 đồng.

---

### User Story 3 - Phát sinh (VO) từ công trường (Priority: P1)

CHT hoặc QS lập VO, Phòng CM kiểm tra, PM hoặc BGĐ phê duyệt theo hạn mức B, BOQ có phiên bản mới.

**Why this priority**: VO không được sửa ngầm baseline hay BOQ gốc.

**Independent Test**: lập VO dưới và trên hạn mức B, thay đổi giá với chủ đầu tư, duyệt, kiểm tra BOQ mới và phụ lục.

**Acceptance Scenarios**:

1. **Given** giảm khối lượng dưới mức đã yêu cầu vật tư, **When** lưu, **Then** server từ chối.
2. **Given** VO chờ Phòng CM kiểm tra, **When** Phòng CM xác nhận, **Then** máy chủ so tổng trị tuyệt đối từng dòng trước VAT với B (FR-017).
3. **Given** PM của dự án khác, người lập hoặc người kiểm tra, **When** duyệt, **Then** server từ chối.
4. **Given** VO bị trả lại, **Then** người lập sửa và gửi lại. Trả lại cần lý do.
5. **Given** VO được duyệt, **Then** tạo phiên bản BOQ mới đã duyệt bằng BOQ cũ cộng phát sinh. Khối lượng đã yêu cầu trên BOQ cũ vẫn tính cho cùng hạng mục.
6. **Given** VO đổi giá với chủ đầu tư, **Then** tạo phụ lục hợp đồng ở trạng thái Đã gửi duyệt. Phụ lục chỉ cộng vào giá trị hiện tại sau khi được duyệt. Phụ lục do người có quyền xem mọi hợp đồng (`crm.contracts.view.all`: Ban giám đốc, Trưởng bộ phận Kinh doanh) duyệt; người lập VO không duyệt phụ lục này.
7. **Given** BOQ có phiên bản mới sau khi lập VO, **Then** người duyệt trả lại để người lập cập nhật.
8. **Given** VO nội bộ, **Then** không có phụ lục.
9. **Given** VO Đã duyệt có đổi giá với chủ đầu tư, **When** người có quyền lập VO ghi ngày chủ đầu tư xác nhận kèm bản đã ký, **Then** VO hiện ngày, tệp và người ghi.
10. **Given** VO chưa Đã duyệt, VO nội bộ, ngày sau hôm nay hoặc thiếu tệp, **Then** server từ chối và nêu lý do.
11. **Given** VO đã ghi xác nhận của chủ đầu tư, **When** người có quyền lập VO thu hồi kèm lý do, **Then** VO trở lại chưa xác nhận, đợt QS đầu ra Nháp hoặc đang chờ Phòng CM, chờ PM bị kiểm lại, đợt đã được duyệt giữ nguyên.
12. **Given** VO có hai dòng +600 triệu và −500 triệu đồng với B là 1 tỷ đồng, **When** Phòng CM xác nhận, **Then** máy chủ lưu nhánh Ban giám đốc. Chi tiết hiện tổng trị tuyệt đối 1,1 tỷ đồng và số ròng +100 triệu đồng. PM thiếu quyền vượt B không được duyệt. Khi duyệt, BOQ và phụ lục dùng số có dấu (FR-017).
13. **Given** tổng trị tuyệt đối bằng B đã đặt, **When** Phòng CM xác nhận, **Then** máy chủ chốt nhánh trong hạn mức. Khi B trống, máy chủ chốt nhánh Ban giám đốc với mọi giá trị VO (FR-017).
14. **Given** VO đã xác nhận theo cách tính cũ hoặc ADMIN sửa B sau khi Phòng CM xác nhận, **When** người duyệt mở và quyết định, **Then** hệ thống dùng nhánh đã lưu. Khi VO đó được trả về, gửi lại và xác nhận lại, máy chủ dùng B hiện hành và tổng trị tuyệt đối từng dòng (FR-017).
15. **Given** B là 30 triệu đồng và VO có đổi giá với chủ đầu tư tăng 2 tấn thép có đơn giá BOQ 20 triệu đồng, **When** người lập nhập đơn giá 0 và Phòng CM xác nhận, **Then** máy chủ so 40 triệu đồng với B và chốt nhánh Ban giám đốc. Phụ lục ghi 0 đồng, BOQ mới tăng 40 triệu đồng (FR-054).
16. **Given** VO nội bộ, **When** người lập gửi đơn giá khác đơn giá BOQ cho dòng có sẵn, **Then** server từ chối và nêu mã hạng mục. **Given** hạng mục mới hoặc dòng chưa có đơn giá BOQ, **When** đơn giá trống, bằng 0 hoặc làm tròn bốn số lẻ còn 0, **Then** biểu mẫu và server từ chối, nêu mã hạng mục (FR-054).
17. **Given** B là 10 triệu đồng và file BOQ ghi thành tiền 4 triệu đồng cho 10 m3 có đơn giá 1 triệu đồng, **When** VO tăng 5 m3 và Phòng CM xác nhận, **Then** máy chủ so 11 triệu đồng với B và chốt nhánh Ban giám đốc, vì BOQ mới ghi 15 triệu đồng (FR-054).
18. **Given** VO lưu trước khi có FR-054 còn hạng mục mới đơn giá 0, **When** người lập gửi, Phòng CM xác nhận hoặc người duyệt phê duyệt, **Then** server từ chối bước đó. Phòng CM và người duyệt vẫn trả lại được (FR-054).

---

### User Story 4 - Kỳ kế toán (Priority: P3)

Kỳ kế toán đi Đang mở, Đang đóng, Đã đóng. Sửa số sau khi đóng bằng bút toán điều chỉnh hoặc đảo.

**Why this priority**: bảo toàn số đã khóa.

**Independent Test**: đóng kỳ, thử sửa trực tiếp, tạo bút toán điều chỉnh, thử tự duyệt.

**Acceptance Scenarios**:

1. **Given** kỳ Đã đóng, **When** sửa trực tiếp số đã khóa, **Then** server từ chối.
2. **Given** bút toán điều chỉnh, **When** người lập, người gửi hoặc kế toán chịu trách nhiệm duyệt hoặc từ chối, **Then** server từ chối.

### User Story 5 - Nhắc nợ đợt thu quá hạn (Priority: P2)

Kế toán phụ trách nhận thông báo khi đợt thu của hợp đồng đầu ra quá hạn, tải văn bản đã điền sẵn, kiểm tra, tự gửi cho khách rồi ghi ngày gửi.

**Why this priority**: nhắc nợ đúng lúc ảnh hưởng trực tiếp tới dòng tiền (QT-10 bước 2, M-13).

**Independent Test**: đặt hạn một đợt thu lùi 1 ngày và 15 ngày, chạy tiến trình hai lần, kiểm tra số văn bản, nội dung và người nhận thông báo.

**Acceptance Scenarios**:

1. **Given** đợt thu chưa thu tiền quá hạn 1 ngày, **When** tiến trình chạy, **Then** có một thông báo thanh toán tải về được với đúng khách hàng, hợp đồng, đợt, số tiền, hạn và số ngày quá hạn.
2. **Given** đợt đó quá hạn 15 ngày, **Then** có thêm một công văn thanh toán; chạy lại không tạo trùng.
3. **Given** đợt đã ghi Đã thanh toán trước ngày thứ 15, **Then** không có công văn.
4. **Given** đợt quá hạn còn "Chưa yêu cầu", **Then** danh sách phải thu và lịch thu của hợp đồng đánh dấu đỏ kèm chữ giải thích.

### User Story 6 - Đối chiếu dòng tiền dự án (Priority: P1)

Kế toán ghi tiền khách chuyển nhiều lần cho một đợt và đối chiếu số dư từng tháng với chứng từ. PM xem dòng tiền dự án mình quản lý.

**Independent Test**: Nhập số dư đầu tháng 3 là 10 triệu đồng. Thu 6 triệu, chi 4 triệu trong tháng 3. Đảo khoản thu vào tháng 4.

**Acceptance Scenarios**:

1. **Given** đợt thu 8 triệu đồng, **When** thu 6 triệu, **Then** thông báo đòi 2 triệu. Cuối tháng 3 còn 12 triệu.
2. **When** đảo thu vào tháng 4, **Then** tháng 3 giữ nguyên, tháng 4 mở đầu với 12 triệu và kết thúc với 6 triệu nếu không có khoản khác.
3. **Given** chứng từ tháng 2, **Then** tệp Excel liệt kê chứng từ đó nhưng không cộng lần nữa vào số dư. PM dự án khác không tải được tệp.

### User Story 7 - Xem lãi lỗ và chi phí so với BOQ (Priority: P1)

PM và Kế toán xem dự án đang lãi hay lỗ, và hạng mục nào sẽ vượt Dự chi trước khi tiền chi ra.

**Independent Test**: Duyệt một đợt QS đầu ra 80 triệu đồng và một đợt QS đầu vào 4 m3 có đơn giá hợp đồng 5 triệu. Xuất kho vật tư 3 triệu.

**Acceptance Scenarios**:

1. **Then** doanh thu 80 triệu, chi phí 23 triệu, lãi gộp 57 triệu, dù đơn giá QS đầu vào gồm VAT.
2. **Given** Dự chi một mã là 2.5 triệu và đã ký hai hợp đồng tổng 3.5 triệu, **Then** báo cáo hiện vượt 1 triệu khi mới dùng 1.5 triệu.
3. **Given** hợp đồng đã quyết toán, **Then** chi phí dự kiến chỉ còn phần đã giao.
4. **Given** đề nghị đã chi không gắn QS, **Then** báo cáo nêu tên đề nghị và không tính vào chi phí.
5. **Given** PM của dự án khác, **Then** máy chủ trả không tìm thấy.

### User Story 8 - Xem tình hình tài chính toàn công ty (Priority: P1, #961)

Kế toán mở Tổng quan của nhóm Tài chính kế toán.

1. Hợp đồng nhà cung cấp 1.000, phụ lục Đã duyệt 200, phụ lục Nháp 50, đã chi 300: giá trị đã ký 1.200, còn phải trả 900. Đảo khoản chi: còn phải trả 1.200.
2. Hợp đồng với khách hàng 1.000, phụ lục Đã duyệt 200, chưa thu: danh sách và Tổng quan cùng ghi còn phải thu 1.200, trong đó chưa có trong lịch thu 200.
3. Hợp đồng nhà cung cấp có cả đợt QS và phiếu nhập: chỉ QS vào số đã thực hiện.
4. Người thiếu `finance.cashflow.view.all` không thấy ô thu chi các dự án, máy chủ trả 403.

### User Story 9 - Lập phiếu thu, đề nghị chi từ một chỗ (Priority: P1, #961)

1. Kế toán bấm "Tạo đề nghị chi", chọn hợp đồng, biểu mẫu đề nghị mở với hợp đồng đó; không tạo được khoản Đã thanh toán khi chưa qua đợt chi tuần, kể cả khi gọi thẳng API.
2. Đề nghị của hợp đồng có mã hàng vượt Dự chi hiện cảnh báo và vẫn gửi được.

### User Story 10 - Theo dõi việc thuế (Priority: P2, #961)

1. Người cùng phòng không có `finance.tax.view` và không tham gia việc thì không thấy việc thuế, kể cả khi mở thẳng nhóm công việc.
2. Người làm thấy đúng việc của mình ở Việc của tôi.

### User Story 11 - Theo dõi hợp đồng vay và khế ước (Priority: P2, #961)

1. Hạn mức 1.000, dư nợ 800: khế ước 200 được, 201 bị chặn. Trả gốc 300 thì thêm được khế ước 300.
2. Hợp đồng từng lần 1.000 đã nhận đủ và đã trả 300 vẫn không thêm được khế ước.
3. Hai người cùng thêm khế ước cuối của một hạn mức: chỉ một người thành công.
4. Khoản trả có ngày trong kỳ đã đóng bị chặn. Ban giám đốc đảo khoản trả thì dư nợ tăng lại đúng số gốc.

### Edge Cases

- VO chỉ làm đổi giá trị hiện tại khi ở Đã duyệt. Lưu trữ phụ lục Đã duyệt loại khoản điều chỉnh khỏi giá trị hợp đồng. Khôi phục tính lại khoản điều chỉnh (FR-041).
- Một dự án có nhiều hợp đồng đầu vào. Nhà cung cấp chọn đúng loại (Nhà cung cấp hoặc Cả hai cho cung cấp, Thầu phụ hoặc Cả hai cho thầu phụ).
- Đề nghị đang chờ duyệt trong đợt mà được tạo revision thì dòng đó chuyển "Rút để lập lại"; bản mới kiểm tra xong vào đợt kế tiếp.
- QS của một đề nghị không còn hợp lệ lúc khóa đợt: đề nghị không vào đợt, màn hình nêu mã đề nghị.
- Người được chọn không duyệt được nữa (nghỉ, mất quyền): người khóa đợt đổi người duyệt cho các khoản còn chờ.
- QS bị thay thế sau khi trình đề nghị thanh toán: revision của cùng đề nghị, giữ số hóa đơn, duyệt lại. Bị thay thế sau khi duyệt: không chi tiền đến khi revision mới được duyệt (NICON 20/10/2026).
- Con số 5% trong mẫu thanh toán ISO là khoản giữ lại bảo hành, không phải ngưỡng chậm tiến độ.
- Đợt thu quyết toán vẫn theo dõi tiếp sau khi hợp đồng Đã quyết toán.
- Giá trị hợp đồng hoặc phụ lục bị giảm sau khi đề nghị đã qua kiểm tra: bước duyệt và bước ghi đã chi kiểm lại, khoản đã chi trước giữ nguyên.
- Đề nghị đã vượt trần từ trước khi có quy tắc: không sửa dữ liệu cũ, chỉ chặn bước tiếp theo.
- Đề nghị Đã phê duyệt vượt trần: bổ sung phụ lục đã duyệt, hoặc duyệt đợt QS thay thế rồi tạo revision, hoặc hủy đề nghị.
- Đề nghị không gắn được đợt QS đảo giá trị; danh sách chọn QS không hiện đợt đảo.
- Hai người cùng kiểm tra hoặc duyệt trên một hợp đồng: một thao tác thành công, thao tác kia kiểm lại hoặc nhận thông báo thử lại.
- Tệp hợp đồng và phụ lục giới hạn dung lượng theo **Cài đặt, Tệp hợp đồng** (mặc định 100 MB, nâng tới 5 GB).
- Hợp đồng Hoàn thành cũ đã chuyển thành Đã quyết toán, chưa có ngày và giá trị quyết toán.

## Requirements

### Functional Requirements

- **FR-001** (Implemented): Theo dõi phải thu MUST chỉ hiển thị hợp đồng đầu ra, theo dõi phải trả MUST chỉ hiển thị hợp đồng đầu vào. Hệ thống MUST NOT suy chiều từ dấu của số tiền.
- **FR-002** (Implemented): Hai màn hình MUST lọc, tổng hợp (giá trị hiện tại sau VO đã duyệt, khoản kế tiếp, rủi ro thu, đợt quá hạn, đợt đến hạn trong 30 ngày) và xuất CSV toàn bộ kết quả lọc. Bấm một dòng MUST mở đúng hợp đồng và cho quay lại danh sách đã lọc.
- **FR-003** (Implemented): Đề nghị thanh toán đầu vào MUST có trạng thái Nháp, Đang kiểm tra, Sẵn sàng phê duyệt, Đã phê duyệt, Đã từ chối, Đã thanh toán, Đã hủy. Chỉ kế toán phụ trách được kiểm tra, và cần ít nhất một chứng từ. Người có quyền duyệt thanh toán từ chối được đề nghị chưa vào đợt chi (kèm lý do) và huỷ được đề nghị Đã phê duyệt (kèm lý do). Đề nghị đã đảo (FR-047) hiện trạng thái Đã đảo.
- **FR-004** (Implemented): Người lập, người tạo revision, người gửi, người kiểm tra và kế toán phụ trách MUST NOT duyệt đề nghị đó, kể cả qua người được ủy quyền. Người khóa đợt MUST NOT duyệt đợt đó. Server MUST thực thi.
- **FR-005** (Implemented). Người có quyền được tạo phiên bản mới khi đề nghị bị từ chối hoặc QS đã gắn không còn hợp lệ. Khi QS bị thay thế, hệ thống MUST dừng kiểm tra, duyệt và chi. Mỗi lần tạo phiên bản mới MUST có lý do và giữ bản trước, tài liệu và số hóa đơn.
  - Nếu khoản phạt trên đề nghị cần kiểm tra lại do tranh chấp hoặc thay đổi số dư, hệ thống MUST chặn duyệt và chi cho đến khi kế toán phụ trách tạo phiên bản mới. Chỉ kế toán phụ trách được tạo phiên bản mới vì lý do này, kể cả khi đề nghị không gắn QS. Bản mới phải qua kiểm tra và duyệt lại.
  - Đợt chi và dòng tiền MUST dùng số thực chi sau khi trừ hoặc hoàn tiền phạt. Trần hợp đồng và trần QS tính theo giá trị hóa đơn. Xem [005 FR-024a, tiền phạt thầu phụ](../005-construction/spec.md#tiền-phạt-thầu-phụ-fr-024a).
- **FR-006** (Implemented): VO MUST thuộc đúng một hợp đồng. VO công trường MUST có Nháp, Chờ Phòng CM, Đã kiểm tra, Đã duyệt, Bị trả lại. Phụ lục hợp đồng có Nháp, Đã gửi duyệt, Đã duyệt, Từ chối và Đã lưu trữ (FR-040). Chỉ VO và phụ lục Đã duyệt MUST làm đổi giá trị hiện tại.
- **FR-007** (Implemented). VO từ công trường do CHT hoặc QS lập, Phòng CM kiểm tra. Hạn mức B tính bằng VND trước VAT, do ADMIN nhập trong Cài đặt. Số đem so với B là tổng trị tuyệt đối từng dòng (FR-017, FR-054). Khi B có giá trị và số đem so bằng hoặc dưới B, PM dự án hoặc người có quyền duyệt vượt B có thể duyệt. Khi vượt B hoặc B trống, chỉ người có quyền duyệt vượt B được duyệt.
- **FR-008** (Implemented): Duyệt VO MUST tạo phiên bản BOQ mới đã duyệt. VO đổi giá với chủ đầu tư MUST tạo phụ lục Đã gửi duyệt. Phụ lục MUST chỉ cộng vào giá trị hiện tại sau khi được duyệt. VO MUST NOT sửa ngầm baseline hay BOQ gốc.
- **FR-009** (Implemented): Người gửi một phụ lục MUST NOT duyệt hoặc từ chối phụ lục đó.
- **FR-010** (Implemented): Kế toán MUST chỉnh được lịch, kế toán phụ trách và trạng thái yêu cầu. Ngày thu thực tế và trạng thái Đã thanh toán đầu ra do hệ thống xác định theo FR-044. Đầu vào vẫn ghi tay trên lịch chi. Kế toán MUST NOT sửa thông tin chính, trạng thái pháp lý, tài liệu, VO nếu thiếu quyền CRM tương ứng.
- **FR-011** (Partial): Kỳ kế toán MUST có Đang mở, Đang đóng, Đã đóng. Số đã khóa MUST sửa bằng bút toán điều chỉnh hoặc đảo, không sửa trực tiếp. Đã giao: ba trạng thái kỳ; bút toán điều chỉnh chỉ lập cho kỳ Đã đóng; người lập, người gửi và kế toán phụ trách không tự duyệt; đảo bút toán đã duyệt. Khoảng trống: đóng kỳ chưa khóa số liệu hợp đồng, đợt thanh toán và đề nghị thuộc kỳ đó.
- **FR-012** (Partial): Điều kiện thanh toán đầu vào SHOULD là hợp đồng đầu vào đã ký, phiếu nhập kho hợp lệ khi có vật tư, QS đầu vào đã duyệt. Đủ điều kiện MUST NOT tự thanh toán. Đã giao: hợp đồng đầu vào khác Bản nháp và Đã huỷ, đúng nhà cung cấp; số hoá đơn không trùng theo nhà cung cấp; QS đầu vào, nếu gắn, phải được Phòng CM duyệt và còn hiệu lực khi lưu, khi chuyển Đang kiểm tra sang Sẵn sàng phê duyệt, khi duyệt và khi ghi đã chi. Khoảng trống: chưa yêu cầu hợp đồng đã ký, chưa kiểm phiếu nhập kho và đối soát 3 bên. Khi nào phải gắn QS theo FR-052. Bộ chứng từ 4 loại gói ở FR-015.
- **FR-013** (Implemented, #753): Hệ thống MUST ghi thu chi thực tế và báo cáo dòng tiền theo dự án và tháng (FR-043 đến FR-051).
  - **Target** (giai đoạn 2): Lãi lỗ theo doanh thu QS chủ đầu tư ký và chi phí nhà cung cấp, thầu phụ đã duyệt, Kế toán nhập số trước thuế. So chi phí thực tế với BOQ và dự chi. Xuất phiếu thu, chi cho phần mềm kế toán với tên và thứ tự cột do ADMIN đặt.
- **FR-014** (Open decision): Chính sách VO chính thức: phân loại theo nguyên nhân (chủ đầu tư thay đổi, sai sót thiết kế, sai sót BOQ đấu thầu, điều kiện hiện trường), không thi công trước khi VO được duyệt trừ khẩn cấp phải lập VO trong 48 giờ, VO tính tiền chủ đầu tư cần văn bản xác nhận trước khi thi công. Đây là đề xuất ở câu 12. Chủ sở hữu quyết định: Ban giám đốc NICON.
- **FR-015** (Open decision): Bộ chứng từ thanh toán cho 4 loại gói đầu vào (chỉ vật tư, chỉ nhân công, thuê máy, hỗn hợp) và đợt quyết toán. Câu 13 là bản nháp. Chủ sở hữu quyết định: Kế toán (chị K).
- **FR-016** (Open decision): Điều kiện và hạn mức tạm ứng, trả trước, tỷ lệ giữ bảo lưu. Chủ sở hữu quyết định: Kế toán, Ban giám đốc NICON.
- **FR-017** (Implemented, [#867 mục 16](https://github.com/daonguyen1610/Nihome31042025/issues/867)). Khi Phòng CM xác nhận, máy chủ MUST cộng trị tuyệt đối của thành tiền từng dòng VO trước VAT rồi so với B. Mỗi thành tiền là khối lượng thay đổi nhân đơn giá, làm tròn đến hai số lẻ trước khi cộng; dòng có giá trị vào BOQ lớn hơn thì lấy giá trị đó theo FR-054. Chi tiết VO hiện tổng trị tuyệt đối và giá trị ròng có dấu. Số ròng tiếp tục dùng cho BOQ, phụ lục và các nơi đang đọc `TotalAmount`. Bằng hoặc dưới B đã đặt thì dùng nhánh trong hạn mức. Vượt B hoặc B trống thì chỉ người giữ quyền `construction.variation-orders.approve-over-limit` được duyệt. Luồng giữ cách xác định người duyệt theo quyền và phạm vi dự án hiện hành, gồm quyền `construction.variation-orders.approve` và loại người lập, người kiểm tra. Máy chủ lưu hạn mức và nhánh ở lần CM xác nhận. VO đã qua bước này giữ nhánh đã lưu. Khi VO bị trả về, gửi và xác nhận lại, máy chủ áp dụng quy tắc mới.

  Góp ý v2 dòng 278, PRD v2 dòng 104 và Bộ quy trình QT-05 bước 10 quy định các bước duyệt. Nguồn NICON không nêu cách cộng các dòng VO. Quyết định ủy quyền ngày 28/12/2026 chọn cộng trị tuyệt đối từng dòng. Đã loại phương án lấy trị tuyệt đối của số ròng vì dòng tăng và giảm có thể bù nhau. Issue #867 dẫn FAR để tham khảo cách tính cả phần tăng và phần giảm. [FAR 15.403-4(a)(1)(iii)](https://www.acquisition.gov/far/15.403-4)

  **Đối chiếu nguồn ngoài cho hạn mức B, ngày 28/12/2026. Kết luận: giữ.**

  - Tình huống: một VO đổi vật liệu có dòng tăng 600 triệu và dòng giảm 500 triệu đồng, B là 1 tỷ đồng. Tổng trị tuyệt đối là 1,1 tỷ đồng nên Ban giám đốc duyệt. Nếu so số ròng 100 triệu đồng thì PM tự duyệt được cả hai thay đổi.
  - Góp ý của NICON: PM duyệt đến B, Ban giám đốc duyệt khi vượt B, tính trước VAT (Góp ý v2 dòng 278, PRD v2 dòng 104, Bộ quy trình dòng 310 và 325). Giá trị B còn chờ chốt (Góp ý v2 dòng 280).
  - Procore có hai cách tính. Với phát sinh hợp đồng, điều kiện so tổng giá trị SOV của phát sinh. Với điều chỉnh ngân sách, điều kiện lấy số lớn hơn giữa tổng tăng và trị tuyệt đối của tổng giảm. [Procore, bước điều kiện theo số tiền](https://v2.support.procore.com/faq-what-are-the-different-types-of-steps-in-a-workflow). Cách thứ hai không để tăng và giảm bù nhau, nhưng cho 600 triệu đồng ở ví dụ trên và bỏ qua dòng giảm 500 triệu đồng.
  - Caltrans phân quyền duyệt phát sinh thi công theo tổng trị tuyệt đối. Ví dụ trong sổ tay cộng dòng giảm 150.000, dòng tăng 120.000 và phần làm thêm 250.000 USD thành 520.000 USD, rồi chuyển cấp trên. [Caltrans Construction Manual, mục 5-311A](https://dot.ca.gov/programs/construction/construction-manual/section-5-3-change-orders). FAR cũng cộng cả phần giảm và phần tăng khi xét ngưỡng giá điều chỉnh. [FAR 15.403-4(a)(1)(iii)](https://www.acquisition.gov/far/15.403-4). Hai nguồn Mỹ này chỉ dùng để chọn cách cộng, không lấy số tiền và không phải căn cứ pháp lý cho Việt Nam.
  - Chọn tổng trị tuyệt đối vì người duyệt chịu trách nhiệm cho cả phần thêm và phần cắt. B trống đi Ban giám đốc theo cùng lý do với A trống ở `006-procurement-boq` FR-010a.
  - Cảnh báo hay chặn: vượt B hoặc B trống không chặn gửi, chỉ đổi người duyệt. Máy chủ chặn PM thiếu quyền vượt B và nêu lý do. Bằng chứng lưu gồm các dòng VO, B lúc xác nhận, nhánh, người kiểm tra, người duyệt và thời điểm. ADMIN đặt B trong Cài đặt.
  - Rủi ro còn lại: B xét từng VO. Caltrans cộng cả các bản bổ sung của cùng một phát sinh, còn ở đây một thay đổi chia thành nhiều VO nhỏ vẫn có thể do PM duyệt. Phòng CM xem điểm này khi kiểm tra.
- **FR-018** (Target): VO MUST ghi nguyên nhân (chủ đầu tư thay đổi, sai sót thiết kế, sai sót BOQ đấu thầu, điều kiện hiện trường) để tính KPI đúng người (câu 10). Model VO chưa có trường này.

- **FR-019** (Implemented): Hệ thống MUST tạo **thông báo thanh toán** (mẫu TQT-M08) cho đợt thu chưa thanh toán của hợp đồng đầu ra khi quá hạn từ N1 ngày, và **công văn thanh toán** (mẫu TQT-M09) khi quá hạn từ N2 ngày. Chỉ hợp đồng đã ký còn hiệu lực (Đã ký, Đang thực hiện, Tạm dừng, Đã quyết toán); hợp đồng chưa ký, Đã hủy, Đã thanh lý không tính. Đợt gắn giai đoạn thiết kế mà chưa được mở cũng không tính (QT-10 bước 1). Đợt "Chưa yêu cầu" vẫn tính. Đợt không còn gì phải thu theo FR-045 không tính là quá hạn. Bộ lọc **Quá hạn** và số hợp đồng quá hạn trên danh sách hợp đồng và trang chủ dùng cùng điều kiện này cho hợp đồng đầu ra. Số **Sắp đến hạn** (30 ngày tới) và **Quá hạn** của hợp đồng đầu vào cũng chỉ tính hợp đồng ở bốn trạng thái nêu trên; số Sắp đến hạn của hợp đồng đầu ra dùng cùng điều kiện với Quá hạn (quyết định ủy quyền ngày 28/12/2026, issue #860).
- **FR-020** (Implemented): ADMIN MUST đặt được N1 và N2 (mặc định 1 và 15; số nguyên từ 1 đến 365, N1 không lớn hơn N2).
- **FR-021** (Implemented): Mỗi đợt thu MUST chỉ có một văn bản mỗi loại. Văn bản lưu khách hàng, hợp đồng, đợt, số còn phải thu theo FR-045, hạn và số ngày quá hạn lúc tạo. Công văn liệt kê số còn thiếu của từng đợt quá hạn. Kế toán điền số công văn, mục "Căn cứ" khác và các chỗ trống. Khi ghi thu, đảo thu, đổi giá trị, số, khách hàng, ngày ký, tỷ lệ, hạn hoặc xóa đợt, hệ thống bỏ văn bản chưa gửi của cả hợp đồng để tạo lại. Văn bản đã gửi giữ nguyên.
- **FR-022** (Implemented): Hệ thống MUST NOT gửi văn bản cho khách. Khi tạo văn bản, kế toán phụ trách đợt và người phụ trách hợp đồng (Sales) MUST nhận thông báo trong hệ thống. Đợt chưa gán kế toán thì mọi người có `finance.payments.manage` nhận.
- **FR-023** (Implemented): Người có quyền `finance.payment-demands.view` (mặc định Kế toán, PM, BGĐ, Sales; PRD v2 mục thư mục `07_TaiChinh`) và xem được hợp đồng MUST tải được văn bản. Chỉ người có quyền quản lý thanh toán (`finance.payments.manage`) ghi được ngày gửi; ngày gửi không trước ngày tạo và không sau hôm nay.
- **FR-024** (Implemented): Đợt thu quá hạn còn "Chưa yêu cầu" MUST được đánh dấu đỏ kèm chữ, không chỉ bằng màu.
- **FR-025** (Implemented): ADMIN MUST thay được tệp mẫu Word của từng loại văn bản và trở về mẫu NICON mặc định. Văn bản đã tạo không đổi khi mẫu đổi.
- **FR-026** (Implemented): Đề nghị Sẵn sàng phê duyệt MUST vào đợt chi theo lúc kiểm tra: trước giờ chốt thì vào đợt đó, từ giờ chốt trở đi vào đợt sau (giờ công ty). Ngày chốt, giờ chốt (1 đến 23) và ngày chi MUST đọc từ Cấu hình KPI do ADMIN đặt; mặc định thứ 6, 17:00, thứ 3. Đề nghị lỡ một đợt MUST vào đợt khóa kế tiếp.
- **FR-027** (Implemented): Người có quyền `finance.payments.submit-batch` MUST chỉ khóa được đợt sau giờ chốt, và MUST chọn một người duyệt trong danh sách người có quyền `finance.payments.approve` không tham gia chuẩn bị khoản nào trong đợt. Mỗi giờ chốt có tối đa một đợt. Người khóa đợt đổi được người duyệt khi còn khoản chờ.
- **FR-028** (Implemented): Đợt đã khóa MUST giữ bản chụp của từng khoản (nhà cung cấp, dự án, hợp đồng, số hóa đơn, số thực chi, revision) và hiện tổng đợt, tổng theo dự án, theo từng loại tiền.
- **FR-029** (Implemented): Người được chọn (hoặc người được ủy quyền) MUST duyệt hoặc trả lại từng khoản; trả lại cần lý do ít nhất 3 ký tự và đề nghị chuyển Đã từ chối. Khoản trả lại MUST NOT chặn khoản khác.
- **FR-030** (Implemented): Hệ thống MUST NOT có đường duyệt đề nghị thanh toán ngoài đợt chi.
- **FR-031** (Implemented): Khoản đã duyệt trong đợt MUST chỉ ghi đã chi được từ ngày chi của đợt. Đề nghị đã duyệt trước khi có đợt chi ghi chi như cũ.
- **FR-032** (Implemented): Người xem được đợt MUST xuất được bảng tổng hợp đợt ra Excel: từng khoản, tổng theo dự án và tổng đợt.
- **FR-033** (Implemented): Khi khóa đợt hoặc đổi người duyệt, người duyệt MUST nhận thông báo và email; đợt hiện ở Chờ tôi duyệt. Khi mọi khoản đã quyết, người khóa đợt MUST nhận một thông báo và một email kết quả, kèm lý do các khoản trả lại. Hai mẫu email sửa được ở `/admin/email-templates`.
- **FR-034** (Implemented): Người khóa đợt và người duyệt đợt thấy mọi khoản của đợt; người khác có quyền xem thanh toán chỉ thấy khoản của dự án họ được xem.
- **FR-035** (Implemented, #743): Tổng đề nghị thanh toán của một hợp đồng đầu vào MUST NOT vượt trần. Giá trị kế hoạch là giá trị hợp đồng cộng các phụ lục Đã duyệt; phụ lục Nháp, Đã gửi duyệt, Từ chối không cộng. Trần là giá trị kế hoạch. Hợp đồng đã ghi giá trị quyết toán thấp hơn thì trần là giá trị quyết toán; quyết toán cao hơn vẫn ghi được nhưng không nâng trần (Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026). Bằng đúng trần thì được. Mọi số cùng tiền tệ hợp đồng thì so trực tiếp; có tiền tệ khác thì quy tất cả ra VND theo tỷ giá ADMIN đặt.
- **FR-036** (Implemented, #743): Trần chỉ cộng đề nghị thanh toán; khoản ghi đã thu chi trên lịch thanh toán không cộng (Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026). Server MUST kiểm ở ba bước và cộng theo hợp đồng, qua mọi đợt chi: kiểm tra hồ sơ (cộng các đề nghị khác đang Sẵn sàng phê duyệt, Đã phê duyệt, Đã thanh toán), duyệt trong đợt (cộng Đã phê duyệt, Đã thanh toán) và ghi đã chi (cộng Đã thanh toán). Nháp, Đang kiểm tra, Đã từ chối, Đã hủy không cộng. Mỗi đề nghị cộng một lần theo bản hiện tại, bản cũ trong lịch sử revision không cộng. Khoản đã chi gắn QS đã bị thay thế hoặc đảo vẫn cộng, vì tiền đã ra. Bước kiểm và đổi trạng thái MUST là một thao tác trọn vẹn theo hợp đồng; khi hai thao tác khóa nhau, server trả lỗi 409 kèm lời nhắc thử lại.
- **FR-037** (Implemented, #743): Khi vượt trần, server MUST từ chối cả khoản đó (không chi một phần), giữ nguyên trạng thái, và nêu mã đề nghị, số hợp đồng, phần vượt, trần, số đã tính và căn cứ. Khi trần là giá trị kế hoạch, căn cứ còn thiếu là phụ lục hợp đồng đã duyệt. Khi trần là giá trị quyết toán, thông báo nói hợp đồng đã quyết toán ở giá trị đó, thêm phụ lục không mở được (Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026). Đề nghị vượt giá trị hợp đồng, gắn đợt QS mà chính đợt đó làm QS vượt hợp đồng, MUST nêu thêm đợt QS và tối đa ba dòng vượt (không nêu được dòng thì nêu số tiền vượt). Phụ lục không có dòng nên khối lượng dòng được so với hợp đồng gốc; thẻ đợt QS ghi rõ điều đó.
  - Đề nghị Đã phê duyệt mà vượt trần thì không ghi đã chi được và không có bước chuyển mới. Lối ra là các bước đã có: duyệt thêm phụ lục hợp đồng (khi trần là giá trị kế hoạch); duyệt đợt QS đầu vào thay thế, khi đó đề nghị tạo được revision (khi đề nghị gắn QS); hoặc hủy đề nghị. Thông báo lỗi MUST nêu các lối ra này.
- **FR-038** (Implemented, #743): VO Đã duyệt có đổi giá với chủ đầu tư MUST ghi được xác nhận của chủ đầu tư: ngày xác nhận (bắt buộc, không sau hôm nay theo giờ công ty) và một tệp bản đã ký (bắt buộc, theo giới hạn dung lượng và loại tệp bị chặn của tài liệu dự án), lưu thành tài liệu dự án trong thư mục `02_HopDong`, cùng chỗ với tệp phụ lục hợp đồng. Người xem được VO (`construction.variation-orders.view` và xem được dự án) tải được tệp này. Người có quyền lập VO (`construction.variation-orders.create`) ghi, ghi lại và thu hồi được; đây là quyền có sẵn, không thêm quyền riêng (quyết định ngày 22/12/2026). Thu hồi MUST cần lý do ít nhất 3 ký tự (Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026). Mỗi lần ghi, ghi lại, thu hồi vào nhật ký kiểm toán kèm ngày, mã tài liệu trước đó và người thao tác. Dự án đã đóng hoặc đã hủy thì không ghi và không thu hồi được. Tệp đang gắn với VO không xóa được. Duyệt nội bộ và phụ lục được duyệt không thay xác nhận này. VO nội bộ không có xác nhận. Hộp thoại thu hồi MUST nói: đợt đang chờ sẽ bị kiểm lại, đợt đã được Phòng CM duyệt giữ nguyên. Quy tắc khối lượng ở `005-construction` FR-025.
- **FR-039** (Implemented, #743): Server kiểm hai trần QS đầu vào ở cùng ba bước và cùng trạng thái đếm như FR-036, cho đề nghị có gắn QS, quy đổi như FR-035 (số của QS theo tiền tệ hợp đồng, số của đề nghị theo tiền tệ của chính nó) (Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026).
- **FR-040** (Implemented, #739): Phụ lục hợp đồng ở mọi trạng thái được lưu trữ kèm lý do và khôi phục theo `010-platform` FR-022, FR-027 và FR-028. Lưu trữ và khôi phục phụ lục Đã gửi duyệt hoặc Đã duyệt MUST cần thêm quyền `crm.contracts.view.all`. Thiếu quyền trả `CONTRACT_APPENDIX_LOCKED_NEEDS_APPROVER`. Phiếu phát sinh, đợt QS hoặc phiên bản BOQ tham chiếu phụ lục MUST chặn lưu trữ (`CONTRACT_APPENDIX_IN_USE`). Thông báo nêu hồ sơ đang dùng. Phụ lục đã lưu trữ không được sửa, gửi, duyệt hoặc từ chối và không xuất hiện trong Chờ tôi duyệt. Dòng lưu trữ có nền xám, nhãn Đã lưu trữ, lý do và hạn khôi phục. Quyết định theo ủy quyền ngày 23/12/2026.
- **FR-041** (Implemented, #739): Phụ lục đã lưu trữ MUST NOT tính vào giá trị hiện tại của hợp đồng, trần thanh toán, trần QS, báo cáo dự án và sổ theo dõi. Khôi phục MUST giữ trạng thái trước khi lưu trữ, người duyệt, ngày duyệt và tệp. Khoản điều chỉnh của phụ lục Đã duyệt được tính lại đúng một lần. Khoản đã chi giữ nguyên. Đề nghị chưa chi được kiểm lại trần khi duyệt và ghi đã chi (FR-035, FR-037). Lần khôi phục thứ hai MUST bị từ chối và giữ nguyên số liệu.
- **FR-042** (Implemented, #739): Xóa vĩnh viễn chỉ áp dụng cho phụ lục đã lưu trữ và cần quyền `crm.contracts.appendix-purge`. Mặc định chỉ ADMIN và SUPER_ADMIN có quyền này. Người thực hiện xem ảnh hưởng và nhập mã gồm số hợp đồng và số phụ lục. Máy chủ kiểm token kế hoạch theo `010-platform` FR-010. Tệp trên máy chủ bị xóa, trừ tệp mà hồ sơ khác còn dùng. Bản đã đồng bộ lên Drive MUST theo cài đặt ADMIN Xóa trên web → xóa trên Drive: bật thì chuyển vào thùng rác Drive, tắt (mặc định) thì giữ (chủ sản phẩm chốt 24/12/2026).
  - Chuỗi (quyết định ngày 22/12/2026): tổng đề nghị gắn đợt đang xét và mọi đợt nó thay thế MUST NOT vượt giá trị xác nhận của đợt hợp lệ, đã duyệt mới nhất trong chuỗi. Đợt thay thế còn chờ hoặc bị từ chối chưa đổi trần này.
  - Toàn hợp đồng: tổng đề nghị có gắn QS của hợp đồng MUST NOT vượt tổng giá trị xác nhận các đợt đầu vào hợp lệ (Phòng CM duyệt, còn hiệu lực, không phải đợt đảo). Tiền đã chi trên đợt bị đảo vẫn được tính, và thông báo nói điều đó (Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026).
  - Đề nghị MUST NOT gắn đợt đảo (Opus 5.6 quyết định, chủ sở hữu ủy quyền ngày 22/12/2026).
  - Đề nghị không gắn QS theo FR-052 chỉ chịu trần hợp đồng (quyết định ngày 28/12/2026, thay quyết định ngày 22/12/2026).
  - Cả hai trần này và trần ở FR-035 áp dụng cùng lúc. Khi vượt, server từ chối cả khoản và nêu mã đề nghị, mã đợt QS hoặc số hợp đồng, phần vượt, trần QS, số đã tính và căn cứ còn thiếu là đợt QS đầu vào được duyệt cho phần đó.

Các quy tắc FR-043 đến FR-051 áp dụng cho #753, giai đoạn 1 (quyết định theo ủy quyền của NICON, 24/12/2026).

- **FR-043** (Implemented): Người xem được hợp đồng thấy số đã thu và còn phải thu của từng đợt, vì Sales cùng theo dõi công nợ (QT-10 bước 2). Trong phạm vi được xem hợp đồng, người có quyền xem thanh toán hoặc dòng tiền được xem chứng từ thu. Tỷ lệ các đợt tính trên giá trị đã ký; phần tăng theo phụ lục đã duyệt ghi thu được trong trần hợp đồng và vào số còn phải thu của đợt cuối khi quyết toán (**Delegated decision, NICON authorised**). Đợt chi đánh dấu tay không qua đề nghị thanh toán không vào dòng tiền. Người quản lý thanh toán ghi và xác minh khoản thu theo đợt của hợp đồng đầu ra đã ký. Máy chủ kiểm tra phạm vi hợp đồng trong lần ghi. Gửi lại cùng yêu cầu ghi thu trong hộp thoại dùng cùng khóa chống ghi trùng. Hợp đồng đã hủy từng có khoản thu vẫn cho ghi và đảo. Ngày thu không sau hôm nay theo giờ công ty và không thuộc kỳ Đã đóng. Mỗi lần ghi cần số chứng từ và số tiền dương theo tiền hợp đồng. Tổng chưa đảo MUST không vượt giá trị quyết toán, nếu chưa quyết toán thì lấy giá trị ký cộng phụ lục đã duyệt chưa lưu trữ. Một đợt có thể thu nhiều lần hoặc vượt phần của mình. Khi vượt trần phải báo số còn được thu.
- **FR-044** (Implemented): Sau mỗi lần thu, đảo thu hoặc quyết toán, hệ thống MUST tính lại các đợt. Phần của đợt bằng giá trị ký nhân tỷ lệ, làm tròn đến đồng với VND hoặc hai chữ số thập phân với ngoại tệ. Đợt có phần dương và đã thu đủ chuyển Đã thanh toán theo ngày thu gần nhất. Khi tổng thu đạt trần của FR-043 (giá trị quyết toán, hoặc giá trị ký cộng phụ lục đã duyệt), mọi đợt còn lại cũng chuyển Đã thanh toán, không sinh thêm khoản thu. Ghi lịch sử chuyển trạng thái. Nếu chưa có kế toán phụ trách khi ghi thu, dùng người ghi khi đủ quyền làm kế toán. Thiếu tiền sau đảo hoặc sau quyết toán thì chuyển về Đã yêu cầu và bỏ ngày thu, kể cả khi hợp đồng vẫn Đã thanh lý. Không cho tự đặt Đã thanh toán đầu ra.
- **FR-045** (Implemented): Số còn phải thu của mỗi đợt chưa đủ bằng phần của đợt trừ các khoản thu chưa đảo, thấp nhất bằng 0. Tổng số còn phải thu của hợp đồng không vượt trần của FR-043 trừ tổng đã thu; phần này chia cho các đợt theo thứ tự. Nếu quyết toán còn tiền sau khi chia, cộng phần còn lại vào đợt cuối. Đổi thứ tự đợt thì bỏ văn bản nhắc nợ chưa gửi. Danh sách, tổng phải thu, khoản kế tiếp và văn bản nhắc nợ dùng số này. Tiến độ ghi số thực thu.
  - (Implemented, #961) Số còn phải thu trên danh sách và trên Tổng quan lấy theo FR-067; số theo từng đợt, khoản kế tiếp, quá hạn và văn bản nhắc nợ giữ nguyên.
- **FR-046** (Implemented): Còn khoản thu chưa đảo thì không đổi giá trị ký hoặc tỷ lệ đợt đã thu. Dùng phụ lục để điều chỉnh giá trị. Dù đã đảo, khoản thu vẫn chặn xóa đợt, đổi dự án, tiền tệ, chiều hợp đồng và xóa vĩnh viễn hợp đồng hay dự án. Đề nghị đã đảo cũng chặn xóa hợp đồng và dự án. Số dư đầu kỳ chặn xóa dự án.
- **FR-047** (Implemented): Lưu ngày công ty tại thời điểm ghi Đã thanh toán. Báo cáo và thao tác đảo dùng ngày đã lưu. Với dữ liệu cũ, lần chạy đầu lưu ngày theo múi giờ công ty tại lúc chuyển dữ liệu. Kỳ Đã đóng chặn ghi chi. Người có quyền đảo được đảo thu hoặc chi một lần với lý do từ 3 ký tự và ngày từ ngày gốc tới hôm nay trong kỳ chưa đóng. Giữ chứng từ gốc. Đề nghị Đã đảo kết thúc xử lý, không sửa lại, không tính vào trần, cho dùng lại số hóa đơn và không chặn đóng dự án. Giữ thời gian xử lý trong KPI.
- **FR-048** (Implemented): Thu chi gồm VAT. Mỗi chứng từ lưu tỷ giá riêng, VND luôn là 1, ngoại tệ lấy mặc định của ADMIN và cho nhập số dương, kể cả khi chi từ đợt chi tuần. Làm tròn từng khoản quy đổi đến đồng, đúng nửa đồng thì làm tròn ra xa 0. Khi chuyển dữ liệu một lần, lưu tỷ giá cho đề nghị đã chi và tạo khoản thu chưa xác minh cho đợt đầu ra đã thanh toán có phần dương chưa có chứng từ, kể cả hợp đồng đã hủy. Dùng ngày thu hoặc ngày cập nhật đợt. Tính cả khoản chưa xác minh và ghi riêng tổng này cạnh tiền thu. Xác minh bằng số chứng từ. Sai ngày hay tiền thì đảo và ghi lại trong kỳ chưa đóng.
- **FR-049** (Implemented): Người có quyền xem dòng tiền và quản lý thanh toán được nhập một số dư VND có giải thích cho dự án, kể cả 0 hoặc âm. Ngày phải là đầu tháng, không sau hôm nay. Cả tháng cũ và mới đều chưa đóng. Chứng từ trước ngày này được liệt kê, đánh dấu đã nằm trong số dư và không cộng lại. Tháng trước đó không hiện số dư.
- **FR-050** (Implemented): Dòng tiền lấy dự án trên hợp đồng. Báo cáo nêu rõ hợp đồng chưa gắn dự án và bút toán điều chỉnh kể cả đã duyệt không tham gia. Đảo ghi âm ở đúng cột thu hoặc chi trong tháng đảo. Cuối kỳ bằng đầu kỳ cộng thu trừ chi. Đầu kỳ lấy số đã nhập tại tháng bắt đầu hoặc cuối kỳ trước, khởi điểm là 0 nếu chưa có dữ liệu. Xem theo năm và từng tháng tới tháng hiện tại. Kỳ không có chứng từ ghi “Không phát sinh”.
- **FR-050a** (Implemented, [#936](https://github.com/daonguyen1610/Nihome31042025/issues/936)): Khoản thu riêng tiền phạt thầu phụ (005 FR-024a) MUST vào dòng tiền của dự án trên hợp đồng thầu phụ, ở cột thu, dòng "Thu tiền phạt thầu phụ".
  1. Khi ghi thu, Kế toán MUST nhập ngày thu thực tế, số chứng từ (1 đến 100 ký tự), số tiền và tệp chứng từ; ngoại tệ thêm tỷ giá theo FR-048. Số tiền phải dương và không quá số còn lại sau khi trừ số đã giữ; tệp chứng từ phải là chứng từ tiền phạt của chính vi phạm và chưa gắn với lần thu nào chưa đảo (005 FR-024a mục 11). Máy chủ chặn ngày thu sau hôm nay hoặc thuộc kỳ Đã đóng; không chặn ngày thu trước ngày duyệt phạt. Số chứng từ không bắt buộc duy nhất: giao diện nhắc dùng số mới khi ghi lại sau lúc đảo. Báo cáo dùng ngày thu, không dùng ngày nhập.
  2. Khi đảo, MUST nhập ngày đảo từ ngày thu đến hôm nay, trong kỳ chưa đóng, và lý do 3 đến 500 ký tự. Dòng "Đảo thu tiền phạt thầu phụ" ghi số âm ở cột thu, trong tháng đảo, theo tỷ giá gốc. Ví dụ: thu 5 triệu đồng tháng 3, đảo tháng 4 thì tháng 3 là +5 triệu, tháng 4 là -5 triệu.
  3. Khoản đã khấu trừ vào đề nghị thanh toán MUST NOT có dòng thu, vì cột chi đã dùng số thực chi.
  4. Thu riêng và khấu trừ MUST NOT đổi doanh thu, chi phí hoặc lãi gộp (FR-055). Trang lãi lỗ ghi rõ lãi gộp chưa tính tiền phạt thầu phụ.
  5. Nihome không lập hay in phiếu thu. Lần ghi thu kèm số và tệp chứng từ là bằng chứng; phiếu thu hoặc báo có do Kế toán lập ngoài hệ thống.
  6. File kế toán (FR-062) MUST có khoản thu và khoản đảo ở sheet Phiếu thu, với tên và mã số thuế của thầu phụ. Số chứng từ đảo thêm "-DAO".
  7. Khoản ghi trước quy tắc này dùng ngày nhập theo múi giờ công ty, hiện "Chưa xác minh", vẫn tính vào dòng tiền và không xuất file. Khoản ngoại tệ loại này không có tỷ giá lưu nên quy đổi theo tỷ giá USD hiện hành của ADMIN, giống đề nghị đã chi thiếu tỷ giá; mã trên dòng tiền là mã vi phạm. Muốn xuất thì đảo rồi ghi lại.
  8. Phạm vi xem theo FR-051; ghi bằng `finance.payments.manage`; đảo bằng `finance.corrections.reverse`. Cả hai việc còn cần `construction.hse.view` và quyền xem dự án. Liên kết về vi phạm chỉ hiện khi có `construction.hse.view`. Lưu trữ vi phạm không làm mất dòng tiền.
  - Quyết định ủy quyền ngày 30/12/2026. Góp ý NICON (`docs/Nicon/MoMs/`, Góp ý v2 dòng 93 và 94: thực thu, thực chi, xuất kế toán) theo; dòng 275 (phạt trừ vào đề nghị kế tiếp) giữ; chưa góp ý nào nói về thu riêng nên đây là phần bổ sung. Tham khảo [Procore, Payment Received](https://v2.support.procore.com/product-manuals/prime-contracts-project/tutorials/create-a-payment-received-for-a-prime-contract) (ngày nhận, số, số tiền, tệp), [Procore, Back charges](https://www.procore.com/library/construction-back-charges), [JD Edwards, Backcharges](https://docs.oracle.com/cd/E26228_01/doc.93/e21945/ch_enter_backcharg.htm), [Thông tư 99/2025/TT-BTC](https://congbaocdn.chinhphu.vn/CongBaoCP/VanBan/2025/10/46529/59646-1-20251573-157499-2025-tt-btc.pdf) (hiệu lực 01/01/2026, tài khoản 711 mục 1.b: tiền phạt thu ngoài giá trị hợp đồng ghi thu nhập khác). Lý do: tiền đã nhận phải vào dòng tiền, còn thu nhập khác nằm ngoài lãi gộp.
- **FR-051** (Implemented): Quyền `finance.cashflow.view` cho xem và xuất Excel gồm dòng tiền và chứng từ. Chỉ thấy dự án mình làm PM trực tiếp hoặc qua phân công PM còn hiệu lực. Quyền `finance.cashflow.view.all` mở rộng ra mọi dự án. Mặc định cấp một lần theo 010-platform FR-024. Máy chủ ghi nhật ký thay đổi và chống ghi trùng.
- **FR-052** (Implemented, #888): Áp dụng cho đề nghị thanh toán đầu vào của hợp đồng khác loại Cung ứng (thầu phụ và loại cũ chưa phân loại). Hợp đồng Cung cấp không đổi.
  - Đề nghị không gắn đợt QS chỉ chuyển Nháp sang Đang kiểm tra khi có lý do ít nhất 3 ký tự. Lý do dùng cho tạm ứng, giải tỏa bảo lưu hoặc công việc không đo khối lượng; "chưa kịp lập QS" không phải lý do hợp lệ. Server chỉ kiểm độ dài, kế toán và người duyệt xét nội dung.
  - Bước Đang kiểm tra sang Sẵn sàng phê duyệt kiểm lại lý do. Đề nghị đã gửi trước quy tắc này mà thiếu lý do thì kế toán phụ trách nhập ở bước đó.
  - Lưu Nháp luôn được, form chỉ cảnh báo. Lý do, người và thời điểm nằm trong lịch sử đề nghị. Khi gửi lại phiên bản mới, phải nhập lý do mới. Đề nghị không gắn QS được tạo phiên bản mới khi bị từ chối hoặc khi khoản phạt cần kiểm tra lại theo FR-005.
  - Đợt QS đầu vào của hợp đồng đang chờ Phòng CM hoặc PM duyệt (còn hiệu lực, đúng dự án của hợp đồng, chưa lưu trữ, không phải đợt đảo) không chặn bước nào. Đề nghị không gắn QS đang Nháp, Đang kiểm tra, Sẵn sàng phê duyệt hoặc Đã phê duyệt, kể cả dòng đợt chi còn chờ duyệt của nó, MUST hiện mã các đợt đó.
  - Chống trả trùng: dòng đợt chi còn chờ duyệt hiện tổng tiền các đề nghị khác của hợp đồng đang Sẵn sàng phê duyệt, Đã phê duyệt hoặc Đã thanh toán, cộng riêng theo từng loại tiền và hiển thị theo tiền tệ hiển thị của hệ thống như mọi số tiền khác. Dòng gắn QS hiện tổng không gắn QS; dòng không gắn QS hiện tổng có gắn QS. Chỉ cảnh báo vì tạm ứng được thu hồi dần.
  - Danh sách đề nghị và dòng đợt chi hiện mã QS, hoặc "Không gắn QS" kèm lý do nếu có (đề nghị Nháp, và đề nghị đã qua bước kiểm tra trước quy tắc này, chưa có lý do). Dòng cũ của đề nghị đã tạo revision không hiện hai thông tin này. File Excel của đợt chi không đổi. Bước duyệt và ghi đã chi không thêm điều kiện. Hợp đồng thầu phụ đã có đề nghị thanh toán MUST NOT đổi sang loại Cung ứng, vì đổi loại sẽ bỏ được kiểm soát này.
  - Góp ý NICON: PRD v2 dòng 198, 200 (đối soát ba bên trước đợt chi; tạm ứng, bảo lưu); Góp ý v2 dòng 80 (M-13: "Đề nghị không khớp 3 bên không vào được đợt chi"), được điều chỉnh: đề nghị không gắn QS vẫn vào đợt chi khi có lý do; dòng 231 (chỉ chặn bước phát sinh tiền).
  - Nguồn: [Procore, hóa đơn thầu phụ](https://support.procore.com/products/online/user-guide/project-level/invoicing/tutorials/about-subcontractor-invoices) và [trạng thái](https://support.procore.com/faq/what-are-the-default-statuses-for-procore-invoices); [Odoo 19, Control policies](https://www.odoo.com/documentation/19.0/applications/inventory_and_mrp/purchase/manage_deals/control_bills.html); [Nghị định 210/2026/NĐ-CP](https://xdcs.cdnchinhphu.vn/446259493575335936/2026/6/17/210-ndcp-signed-1781658143053141213883.pdf), hiệu lực từ 01/7/2026, áp cho các bên hợp đồng xây dựng gồm thầu phụ: Điều 12 khoản 2 (tạm ứng do hai bên thỏa thuận), Điều 29 khoản 1 (hồ sơ thanh toán có xác nhận hai bên). Không đặt mốc theo ngày ký hợp đồng vì yêu cầu gắn QS là kiểm soát nội bộ. Miễn cho hợp đồng Cung ứng cũng là quy tắc nội bộ, không phải miễn trừ pháp lý.
  - Quyết định (Opus 5.6, chủ sở hữu ủy quyền ngày 28/12/2026): giữ phần QS của đối soát ba bên, có ngoại lệ kèm lý do vì tạm ứng và bảo lưu không có khối lượng mới. Không chặn theo đợt đang chờ vì máy chủ không phân biệt được tạm ứng với khối lượng. FR-052 không chốt chính sách tạm ứng của FR-016.

- **FR-053** (Implemented, [#867 mục 4](https://github.com/daonguyen1610/Nihome31042025/issues/867)). Với Dự án Đã hủy, máy chủ MUST từ chối tạo, sửa, gửi, gửi lại, xác nhận đạt và duyệt đề nghị thanh toán hoặc VO theo `001-projects` FR-101. Với đề nghị thanh toán, máy chủ cũng từ chối lập revision, đưa vào đợt chi và duyệt từng đề nghị trong đợt. Lỗi nêu mã Dự án, trạng thái Đã hủy và việc hồ sơ chỉ còn xem hoặc kết thúc. Bản nháp giữ nguyên để tra cứu. Đợt chi đang mở không gồm đề nghị của Dự án đã hủy và nêu mã đề nghị bị loại, nên đề nghị của các Dự án khác vẫn khóa đợt được.
  - Vẫn cho xem, từ chối hoặc hủy đề nghị, trả lại đề nghị trong đợt chi và đảo khoản đã chi theo quyền và điều kiện hiện hành. Đề nghị đã duyệt trước khi Dự án hủy vẫn được ghi đã chi theo điều kiện hiện hành.
  - Vẫn cho xem và trả lại VO ở bước kiểm tra hoặc bước duyệt theo quyền và điều kiện hiện hành. Chỉ nới thao tác trả lại cho Dự án Đã hủy. Dự án Hoàn thành giữ quy tắc hiện hành.

  Nguồn gồm PRD v2 dòng 347, `001-projects` mục Sơ đồ luồng (dòng 62), `FinanceService.cs:499–553`, `PaymentBatchService.cs:118,181` và `VariationOrderService.cs:97–510`.

  Đối chiếu nguồn ngoài ngày 28/12/2026 giữ quy tắc này. [ServiceTitan, khóa dự án hoàn thành và đã hủy](https://help.servicetitan.com/commercial/docs/lock-completed-and-canceled-projects) chặn thêm và sửa hóa đơn, đơn mua, phiếu yêu cầu và đề nghị thanh toán của dự án đã hủy nhưng vẫn cho xem. [Oracle Primavera Unifier, trạng thái shell](https://docs.oracle.com/en/industries/construction-engineering/primavera-unifier/26/user-help/usingshells-10282260a.html) không cho sửa dữ liệu ở trạng thái chỉ xem. Khác hai nguồn này, FR-053 vẫn cho ghi đã chi và đảo khoản đã chi để sổ ghi đúng dòng tiền thật. Ghi thu từ khách hàng theo FR-043 đến FR-046 và không bị FR-053 chặn. Tình huống và các nguồn khác nằm ở `001-projects` FR-100.

  **Kịch bản chấp nhận.** Người được chọn duyệt gặp lỗi FR-053 khi duyệt khoản trong đợt chi của Dự án Đã hủy, nhưng vẫn trả lại được khoản đó kèm lý do. Kế toán đủ quyền ghi đã chi cho đề nghị duyệt trước ngày hủy và đảo khoản đã chi theo quy tắc kỳ kế toán. Người có quyền ở bước hiện tại trả lại được VO của Dự án Đã hủy. Dự án Hoàn thành vẫn chặn trả lại VO.

- **FR-054** (Implemented, [#909](https://github.com/daonguyen1610/Nihome31042025/issues/909)). Đơn giá VO trên dòng BOQ có sẵn là giá tính với chủ đầu tư và chỉ đi vào phụ lục hợp đồng. Phiên bản BOQ mới MUST giữ đơn giá BOQ của dòng đó.
  - Máy chủ MUST chỉ nhận đơn giá khác đơn giá BOQ khi VO thay đổi giá với chủ đầu tư. VO nội bộ dùng đơn giá BOQ, và biểu mẫu khóa ô đơn giá kèm lý do.
  - Dòng BOQ chưa có đơn giá và hạng mục mới MUST có đơn giá VO lớn hơn 0, để hồ sơ có giá trị so với B. Đơn giá này không được ghi vào dòng BOQ có sẵn. Máy chủ làm tròn đơn giá đến bốn số lẻ trước khi kiểm tra.
  - Máy chủ MUST kiểm tra lại đơn giá đã lưu khi gửi, khi Phòng CM xác nhận và khi phê duyệt. VO lập trước quy tắc này mà có đơn giá sai thì phải trả lại để người lập sửa.
  - Khi so với B, mỗi dòng MUST lấy số lớn hơn giữa trị tuyệt đối của thành tiền theo VO và trị tuyệt đối của giá trị vào BOQ. Giá trị vào BOQ là thành tiền của dòng ở phiên bản BOQ mới trừ thành tiền đang ghi. Khi duyệt, cả dòng được tính lại theo khối lượng mới nhân đơn giá BOQ. Số này khác khối lượng thay đổi nhân đơn giá khi thành tiền trong file lệch với khối lượng nhân đơn giá. Chi tiết VO hiện giá trị vào BOQ ở dòng có hai số khác nhau.

  Quyết định (Opus 5.6, chủ sở hữu ủy quyền ngày 28/12/2026). Tình huống: B là 30 triệu đồng, người lập tăng 2 tấn thép có đơn giá BOQ 20 triệu đồng và nhập đơn giá 0. Trước đây VO có giá trị 0 nên PM duyệt được, còn BOQ tăng 40 triệu đồng.
  - Góp ý NICON: Góp ý v2 dòng 278 (PM duyệt đến B, Ban giám đốc duyệt trên B; đổi giá với chủ đầu tư thì thêm phụ lục), dòng 284 (sai sót thiết kế, sai BOQ đấu thầu và điều kiện hiện trường là chi phí nội bộ) và dòng 290 (VO duyệt xong cập nhật BOQ và ngân sách); QT-05 bước 10. Các tài liệu này không nói về hai đơn giá. Kết luận: điều chỉnh.
  - Nguồn: [Procore, Change Events Line Items View](https://support.procore.com/products/online/user-guide/project-level/change-events/tutorials/view-the-change-events-line-items-view) tách đơn giá doanh thu, đơn giá chi phí và đơn giá ngân sách của cùng một dòng, và hiện riêng Latest Price, Latest Cost, Latest Budget Impact. [Procore, Create Budget Changes](https://v2.support.procore.com/product-manuals/budget-project/tutorials/create-budget-changes) tính số tiền thay đổi ngân sách từ khối lượng và đơn giá của chính dòng ngân sách.
  - Lý do: phụ lục và BOQ là hai số tiền khác nhau, nên người duyệt phải đủ thẩm quyền với số lớn hơn. Đã loại phương án chỉ so giá trị vào BOQ, vì đơn giá với chủ đầu tư cao hơn cũng tạo cam kết vượt B. Đã loại phương án cấm nhập đơn giá khác, vì phụ lục cần giá thỏa thuận với chủ đầu tư. FR-047 của `006-procurement-boq` vẫn tính 0 cho yêu cầu vật tư chưa có giá, vì yêu cầu đó bị chặn ở khối lượng BOQ; VO thì nâng chính khối lượng này.

Các quy tắc FR-055 đến FR-061 áp dụng cho #753, giai đoạn 2 (quyết định theo ủy quyền của NICON, 29/12/2026).

- **FR-055** (Implemented): Báo cáo lãi lỗ theo dự án MUST tính lãi gộp bằng doanh thu trừ chi phí trực tiếp, theo tháng, theo năm và lũy kế đến hết năm chọn. Tiền thu, tiền chi và giá trị hợp đồng không phải doanh thu hay chi phí.
  - Doanh thu là số tiền các đợt QS đầu ra Phòng CM đã duyệt và còn hiệu lực, ghi vào tháng của ngày cuối kỳ QS.
  - Chi phí thầu phụ là khối lượng các đợt QS đầu vào đã duyệt và còn hiệu lực, cùng cách ghi tháng. Chi phí vật tư ghi vào ngày ghi sổ phiếu xuất kho, theo múi giờ công ty. Vật tư còn trong kho chưa phải chi phí.
  - Đợt QS bị thay thế hoặc đảo và phiếu kho đã đảo không được tính. Số của tháng cũ đổi theo.
  - Biên lãi gộp để trống khi chưa có doanh thu.
  - Góp ý NICON: `Gop_y_lap_trinh_v2` dòng 93 (Q-04) muốn thấy thực thu, thực chi và biên lãi gộp. Giữ biên lãi gộp. Tách thu chi sang FR-046 vì tiền tạm ứng không phải lãi.
  - Căn cứ: Chuẩn mực kế toán số 15, ban hành theo Quyết định 165/2002/QĐ-BTC, đoạn 22(b) ghi doanh thu và chi phí theo phần việc khách hàng xác nhận trong kỳ; đoạn 31 loại vật tư chưa lắp đặt và tiền ứng trước cho thầu phụ ([bản đọc](https://luatminhkhue.vn/chuan-muc-ke-toan-so-15-ve-hop-dong-xay-dung.aspx)). Phụ lục II của [Thông tư 99/2025/TT-BTC](https://congbao.chinhphu.vn/thuoc-tinh-van-ban-so-99-2025-tt-btc-46529?cbid=59649), hiệu lực từ 01/01/2026, tài khoản 131 mục 3.6.b, có cùng cách ghi. [Procore, các cột ngân sách chuẩn](https://v2.support.procore.com/faq-what-are-procores-standard-budget-views) cũng lấy chi phí thầu phụ từ khối lượng nghiệm thu.
- **FR-056** (Implemented): Lãi lỗ và chi phí MUST tính trước VAT.
  - Số tiền QS đầu ra được hiểu là trước VAT vì theo đơn giá BOQ hợp đồng. Hệ thống không lưu thuế suất nên không kiểm được giả định này. Màn hình phải ghi rõ giả định này và các số còn gồm VAT.
  - Đơn giá QS đầu vào gồm VAT (mục Assumptions), nên chi phí lấy khối lượng QS nhân đơn giá đã chốt trên dòng hợp đồng, là giá trước VAT. Nhiều dòng cùng mã và đơn vị thì lấy bình quân theo khối lượng, kể cả dòng đơn giá 0.
  - Hợp đồng không có dòng tương ứng thì lấy số tiền QS gồm VAT và đánh dấu. Cách này không làm lãi cao hơn thực tế.
  - Căn cứ: Thông tư 99/2025/TT-BTC, Phụ lục II, tài khoản 333 mục 1.c và tài khoản 152: thuế GTGT thu hộ không nằm trong doanh thu, vật tư ghi theo giá chưa có thuế được khấu trừ. NICON chưa góp ý về thuế.
- **FR-057** (Implemented): Vật tư xuất kho MUST tính theo giá bình quân sau mỗi lần nhập, riêng từng dự án và từng mã hàng.
  - Giá nhập là đơn giá trên dòng hợp đồng mua, đơn giá 0 cũng là giá. Phiếu nhập không gắn hợp đồng dùng đơn giá BOQ và đánh dấu tạm tính. Không có giá nào thì tính 0 và đánh dấu chưa có đơn giá.
  - Giá trị còn trong kho lấy từ sổ bình quân, nên bằng 0 khi đã xuất hết. Số này thuộc đơn vị của lần nhập cuối của mã hàng.
  - Hợp đồng đã có đợt QS đầu vào hợp lệ thì chi phí lấy từ QS. Hàng nhập kho của hợp đồng đó vào kho với giá 0 để không tính hai lần.
  - Căn cứ: Thông tư 99/2025/TT-BTC, Phụ lục II, phần nguyên tắc kế toán hàng tồn kho, mục 9.b cho phép tính giá trung bình sau từng lô hàng nhập về. NICON chưa góp ý về cách tính giá xuất.
- **FR-058** (Implemented): Ngoại tệ MUST quy đổi theo tỷ giá USD/VND do ADMIN nhập trong Cài đặt chung, vì đợt QS và dòng hợp đồng không lưu tỷ giá. Đề nghị đã chi dùng tỷ giá lưu trên chứng từ. Từng số tiền làm tròn đến đồng, sau khi nhân khối lượng với đơn giá. Màn hình ghi tỷ giá máy chủ đã dùng cho báo cáo.
- **FR-059** (Implemented): Báo cáo chi phí so với Dự chi MUST liệt kê từng mã hàng và đơn vị, lũy kế đến hiện tại, trước VAT. Đợt QS có kỳ kết thúc sau hôm nay (theo múi giờ công ty) chưa được tính.
  - Dự chi là tên hiển thị của ngân sách BOQ hợp đồng. Dự chi gốc là khối lượng BOQ hợp đồng nhân đơn giá BOQ, trước VAT. Dự chi hiện hành cộng mọi VO đã duyệt, gồm VO nội bộ và VO chủ đầu tư chưa xác nhận. Phần chưa xác nhận hiện riêng dưới dạng "trong đó". Bảng so sánh QS và trần QS đầu ra vẫn tính theo `006-procurement-boq` FR-048, FR-049, vì đó là số để thu tiền.
  - Đã ký là khối lượng nhân đơn giá của các dòng hợp đồng đầu vào đã ký. Đã dùng là chi phí theo FR-055. Vật tư còn trong kho hiện riêng.
  - Chi phí dự kiến của hợp đồng đang thực hiện là số lớn hơn giữa đã ký và đã giao. Hợp đồng đã quyết toán hoặc thanh lý chỉ tính phần đã giao. Hàng nhập không gắn hợp đồng được cộng thêm.
  - Còn lại là Dự chi hiện hành trừ chi phí dự kiến. Số âm là vượt Dự chi. Báo cáo chỉ cảnh báo, không chặn thao tác nào.
  - Mã ngoài BOQ và mã BOQ chưa có đơn giá được đánh dấu. Một mã có ở nhiều BOQ mà có BOQ chưa có đơn giá thì Dự chi chỉ gồm phần có giá và được đánh dấu là thiếu. Hợp đồng không có dòng khối lượng và phụ lục đã duyệt nằm ở danh sách riêng, gồm VAT, không cộng vào tổng.
  - Góp ý NICON: dòng 93 (Q-04) và PRD v2 dòng 236 so chi phí với BOQ hợp đồng cộng VO đã duyệt. Giữ nguyên. Thêm phần đã ký theo Procore: ngân sách so với chi phí dự kiến gồm cả cam kết, để thấy vượt trước khi tiền chi ra.
  - Quyết định theo ủy quyền ngày 30/12/2026 (issue #951): góp ý NICON 30/12 (`Phan_hoi_web_Nicon_30-12-2026.md`, B17, B18) gọi ngân sách từ BOQ đã chốt là "Dự chi"; PRD v2 dòng 236 và 375 lấy BOQ hợp đồng cộng VO đã duyệt làm ngân sách. Theo [Procore, Lock a Budget](https://v2.support.procore.com/product-manuals/budget-project/tutorials/lock-a-budget) (sau khi khóa, ngân sách chỉ đổi qua change order hoặc budget change) và [Standard Budget View](https://v2.support.procore.com/faq-what-are-procores-standard-budget-views) (thay đổi ngân sách đã duyệt được cộng cả khi chưa có change order với chủ đầu tư). Không tạo bảng dữ liệu hay bước duyệt riêng.
- **FR-060** (Implemented): Báo cáo MUST chỉ tính chi phí trực tiếp gắn được vào dự án. Lương, chi phí quản lý chung và bút toán điều chỉnh không được phân bổ (Chuẩn mực kế toán số 15, đoạn 20). Báo cáo nêu tên hồ sơ chưa vào số, tính đến hết năm đã chọn (hợp đồng theo ngày ký, QS theo kỳ, đề nghị theo ngày chi, phiếu nhập theo ngày ghi sổ):
  - hợp đồng đầu ra đã ký mà chưa có đợt QS được duyệt;
  - đề nghị đã chi không gắn QS của hợp đồng khác loại Cung ứng (có thể là tạm ứng, bảo lưu hoặc khối lượng chưa duyệt);
  - chứng từ chưa có đơn giá, gồm phiếu nhập kho không có dòng hợp đồng mua và BOQ chưa có đơn giá.
- **FR-061** (Implemented): Quyền `finance.profit.view` cho xem hai báo cáo của dự án mình làm PM, cùng phạm vi FR-051. Quyền `finance.profit.view.all` mở rộng ra mọi dự án. Tách khỏi quyền dòng tiền vì lãi lỗ nhạy cảm hơn. Mặc định cấp một lần theo 010-platform FR-024.
- **FR-062** (Implemented): Hệ thống MUST xuất phiếu thu và phiếu chi cho phần mềm kế toán theo bố cục cột do ADMIN cấu hình: tên cột, thứ tự cột và trường dữ liệu. Không cố định mẫu của một phần mềm.
  - Góp ý NICON: dòng 94 (Q-05) muốn xuất theo định dạng phần mềm kế toán. Giữ yêu cầu, đổi thành bố cục cấu hình được.
  - Căn cứ: Thông tư 99/2025/TT-BTC, Điều 9 khoản 2 cho doanh nghiệp tự thiết kế mẫu chứng từ.
  - Phiếu lấy từ sổ dòng tiền (FR-049 đến FR-052): khoản thu đã xác minh, đề nghị thanh toán đã chi, và dòng đảo mang số âm theo ngày đảo. Dòng đảo có số chứng từ riêng (số gốc thêm "-DAO") và ghi số gốc trong diễn giải, vì phần mềm kế toán từ chối số đã có. Chứng từ của hợp đồng chưa gắn dự án không xuất.
  - Nguồn đã đọc (Opus 5.6 quyết định theo ủy quyền, 29/12/2026): [MISA, nhập khẩu sao kê](https://helpact.misa.vn/kb/lam-the-nao-de-nhap-khau-sao-ke-ngan-hang-vao-phan-mem/) và [lỗi nhập trùng số](https://helpact.misa.vn/kb/lam-the-nao-khi-nhap-khau-chung-tu-tu-file-excel-vao-phan-mem-bao-loi-khong-hop-le/); [Procore, xuất hóa đơn sang ERP](https://support.procore.com/products/online/user-guide/company-level/erp-integrations/tutorials/export-owner-invoices-from-procore-to-erp) (chỉ xuất chứng từ đã duyệt); [Odoo 19, nhập dữ liệu](https://www.odoo.com/documentation/19.0/applications/essentials/export_import_data.html). Khoản thu chuyển đổi chưa xác minh không xuất, vì đó là số ước tính.
  - Người có `finance.cashflow.view` tải tệp Excel cho khoảng ngày trong cùng một năm, hai sheet Phiếu thu và Phiếu chi, đúng phạm vi dự án được xem (FR-051). Người có `system.settings.manage` đặt tên, thứ tự và dữ liệu từng cột cho mỗi sheet (1 đến 40 cột, tên không trùng). Cột "Để trống" dành cho trường phần mềm yêu cầu mà Nihome không có, như tài khoản hạch toán. Lưu cấu hình ghi nhật ký giá trị cũ và mới.

Trạng thái lúc ghi vào spec là `Target`. Đổi sang `Implemented` trong cùng PR giao.

#### Tên nhóm, trang và quyền

Góp ý của nhóm này: `docs/Nicon/MoMs/2026-12-30/Phan_hoi_web_Nicon_30-12-2026.md`, mục "Tài chính kế toán". "Ô C29" đến "ô C32" là các ô của bảng tính mà mục đó chép lại; "dòng 106" là dòng trong cùng tệp.

- **FR-063** (Implemented, #961): Nhóm menu Tài chính MUST đổi tên thành "Tài chính kế toán". Sau mục Tổng quan của `010-platform` FR-060, nhóm có bốn trang theo thứ tự dưới đây.

| Trang | Tab trong trang | Nguồn |
|---|---|---|
| Quản lý hợp đồng | Phải thu, Phải trả | Hai trang đang có |
| Quản lý thu chi | Phiếu thu chi, Dòng tiền, Lãi lỗ và Dự chi, Thanh toán và kỳ kế toán | Tab đầu là mới; ba tab sau là ba trang đang có |
| Quản lý thuế | Không có tab | Mới |
| Tài chính ngân hàng | Không có tab | Mới |

  - Menu giữ hai cấp. Mỗi tab giữ địa chỉ riêng. Địa chỉ cũ, liên kết trong email và thông báo MUST vẫn mở đúng chỗ.
  - Trang chỉ hiện tab người dùng có quyền. Bấm tên trang thì mở tab đầu tiên được xem. Không có tab nào thì trang không hiện trên menu.
  - Góp ý: ô C29, đổi tên và chia bốn tab.
  - Tham chiếu: [Procore, Permissions](https://v2.support.procore.com/faq-what-are-permissions-in-procore-and-how-do-they-work): mức None thì công cụ không hiện trên menu. [Odoo 19, Reporting](https://www.odoo.com/documentation/19.0/applications/finance/accounting/reporting.html): báo cáo công nợ và dòng tiền là các báo cáo riêng trong phân hệ kế toán. `DESIGN.md` giới hạn menu hai cấp và sáu tab.
  - Kết luận: **điều chỉnh**. Bốn mục của NICON thành bốn trang. Trang đang có được gom vào, không viết lại.

- **FR-064** (Implemented, #961): Trang Quản lý hợp đồng MUST chỉ theo dõi, không tạo và không sửa nội dung hợp đồng. Mỗi dòng mở được bản ghi trong Sổ hợp đồng nếu người dùng có quyền.
  - Nhãn dùng "Hợp đồng với khách hàng (phải thu)" và "Hợp đồng với thầu phụ, nhà cung cấp (phải trả)". Không dùng riêng chữ "đầu vào" hay "đầu ra" trên các trang của nhóm này. Chiều lưu trong dữ liệu giữ nguyên.
  - Kế toán vẫn sửa được lịch thanh toán theo FR-010.
  - Góp ý: ô C29, "Ở đây chỉ quản lý k tạo hợp đồng", lấy từ CRM, CM và Cung ứng.
  - Tham chiếu: [Procore, Switch Between Financial Views](https://support.procore.com/products/online/user-guide/company-level/portfolio-company/tutorials/switch-between-financial-views): cấp công ty chỉ tổng hợp Prime Contract và Commitment của các dự án, thành hai bảng riêng.
  - Kết luận: **giữ**. Phần không tạo hợp đồng đã giao; phần mới là nhãn theo đối tác.

- **FR-065** (Implemented, #961): Mỗi trang, tab, ô số và thao tác MUST có quyền riêng trong ma trận vai trò. Máy chủ MUST kiểm mã quyền, không xét vai trò hay phòng ban.

| Phần | Quyền xem | Quyền thao tác |
|---|---|---|
| Hợp đồng phải thu | `crm.contracts.view` cùng `crm.contracts.view.all` hoặc `crm.contracts.view.upstream.all` | Như hiện nay |
| Hợp đồng phải trả | `crm.contracts.view` cùng `crm.contracts.view.all` hoặc `crm.contracts.view.downstream.all` | Như hiện nay |
| Phiếu thu chi, Dòng tiền | `finance.cashflow.view` | Ghi thu và lập đề nghị: `finance.payments.manage`; đảo: `finance.corrections.reverse` |
| Lãi lỗ và Dự chi | `finance.profit.view` | Không có |
| Thanh toán và kỳ kế toán | `finance.payments.view`, `finance.periods.view` hoặc `finance.corrections.view` | Như hiện nay |
| Thuế | `finance.tax.view` (mới) | `finance.tax.manage` (mới) |
| Khoản vay | `finance.loans.view` (mới) | `finance.loans.manage` (mới) |

  - Bốn quyền mới cấp một lần lúc khởi tạo cho vai trò Kế toán và Trưởng bộ phận Tài chính. Ban giám đốc nhận hai quyền xem qua `**.view`. ADMIN đổi được sau đó và lần khởi động sau không ghi đè.
  - Bốn quyền mới có nhãn dễ hiểu trong ma trận vai trò, đủ bốn ngôn ngữ.
  - Thiếu quyền của một ô số thì ô đó không hiện, trình duyệt không gọi, máy chủ trả 403.
  - "Quyền hợp đồng toàn công ty" của một chiều là `crm.contracts.view`, cùng `crm.contracts.view.all` hoặc cặp quyền xem mọi hợp đồng của chiều đó (`crm.contracts.view.upstream.all`, `crm.contracts.view.downstream.all`) và `operations.projects.view.all`. Đây là điều kiện của danh sách hợp đồng, nên số trên ô bằng tổng danh sách. Quyền của từng số trên Tổng quan:

| Số | Quyền |
|---|---|
| Số hợp đồng đã ký, chưa ký; Giá trị đã ký | Quyền hợp đồng toàn công ty của chiều đó |
| Đã thực hiện; Chưa có số thực hiện | Như trên. Mở đợt QS cần thêm `construction.qs.view`, mở phiếu nhập cần thêm `proc.warehouse.view` |
| Còn phải thu và các dòng phụ | Quyền hợp đồng toàn công ty chiều phải thu |
| Còn phải trả; đã thanh lý còn tiền | Quyền hợp đồng toàn công ty chiều phải trả |
| Đề nghị chờ chi; hợp đồng đánh dấu đã thanh toán bằng tay | Như dòng trên, thêm `finance.payments.view` và `operations.projects.view.all` |
| Thu chi các dự án (FR-068) | `finance.cashflow.view` và `finance.cashflow.view.all` |
| Ba số khoản vay (FR-077) | `finance.loans.view` |
| Việc thuế quá hạn (FR-074) | `finance.tax.view` |

  - Trang Tổng quan của nhóm và mục menu của nó mở cho người có ít nhất một số ở trên (`010-platform` FR-061, FR-062 đổi theo).
  - Góp ý: ô C29, "phân quyền, chia nhỏ vai trò để xem từng mục nhỏ bất kỳ"; dòng 106 nêu xung đột giữa quyền và phòng ban.
  - Tham chiếu: [Procore, Permissions](https://v2.support.procore.com/faq-what-are-permissions-in-procore-and-how-do-they-work): quyền đặt theo từng công cụ, thêm quyền chi tiết khi cần.
  - Kết luận: **điều chỉnh**. Thực hiện bằng quyền theo mục, không bằng phòng ban; số trên ô dùng cùng điều kiện với danh sách. Tham chiếu thêm: [Procore, quyền Commitments](https://v2.support.procore.com/product-manuals/commitments-project/permissions): hợp đồng riêng tư chỉ mở cho người trong danh sách.

#### Tổng quan toàn công ty

- **FR-066** (Implemented, #961): Trang Tổng quan của nhóm (`/admin/overview/finance`, `010-platform` FR-062) MUST thêm phần "Tình hình hợp đồng toàn công ty", mỗi chiều hợp đồng một cột. Không lập trang tổng quan thứ hai.

| Số | Hợp đồng với khách hàng | Hợp đồng với thầu phụ, nhà cung cấp |
|---|---|---|
| Số hợp đồng đã ký | Trạng thái Đã ký, Đang thực hiện, Tạm dừng, Đã quyết toán, Đã thanh lý | Như bên trái |
| Số hợp đồng chưa ký | Trạng thái Nháp, Đang xem xét, Đã duyệt | Như bên trái |
| Giá trị đã ký | Tổng giá trị hợp đồng đã ký cộng phụ lục Đã duyệt | Như bên trái |
| Đã thực hiện | Tổng giá trị xác nhận của các đợt QS hợp lệ theo FR-055 | Hai dòng: QS hợp lệ của thầu phụ; hàng đã nhập kho của hợp đồng không có QS |
| Phải thu, phải trả | Còn phải thu (FR-067) | Còn phải trả (FR-067) |

  - Hàng đã nhập kho bằng số lượng trên phiếu nhập đã ghi sổ nhân đơn giá của dòng hợp đồng. Phiếu đã đảo không tính. Hợp đồng đã có QS thì không cộng hàng nhập kho, để không tính hai lần.
  - Mỗi số ghi cơ sở VAT. Giá trị đã ký và QS thầu phụ được hiểu là gồm VAT. QS với khách hàng và hàng nhập kho là trước VAT.
  - Màn hình MUST NOT tính tỷ lệ phần trăm đã thực hiện trên đã ký, vì hai số khác cơ sở VAT.
  - Hợp đồng đã ký chưa có đợt QS hay phiếu nhập được đếm riêng ở dòng "Chưa có số thực hiện". Không hiểu là bằng 0.
  - Mọi số quy ra VND theo tỷ giá ADMIN đặt, như FR-058, và ghi tỷ giá đã dùng. Phụ lục đã lưu trữ không tính.
  - Bấm vào một số thì mở danh sách đã lọc. Tổng của danh sách bằng số trên ô.
  - Góp ý: ô C29, số lượng hợp đồng, giá trị Đã ký và Đã thực hiện, khoản phải thu và phải trả.
  - Tham chiếu: [Procore, Switch Between Financial Views](https://support.procore.com/products/online/user-guide/company-level/portfolio-company/tutorials/switch-between-financial-views). [Procore, cột mặc định của Commitments](https://v2.support.procore.com/faq-what-are-the-default-columns-in-the-contracts-tab-of-the-commitments-tool/): giá trị hợp đồng sau điều chỉnh bằng giá trị gốc cộng thay đổi đã duyệt; phần chờ duyệt đứng cột riêng.
  - Kết luận: **điều chỉnh**. Lấy đủ các số NICON nêu, tách cơ sở VAT và nêu rõ hợp đồng chưa có số.

- **FR-067** (Implemented, #961): Công nợ theo hợp đồng MUST dùng hai công thức sau. Hai công thức chỉ áp dụng cho hợp đồng Đã ký, Đang thực hiện, Tạm dừng và Đã quyết toán.
  - Còn phải thu theo hợp đồng bằng trần của FR-043 trừ các khoản thu chưa đảo, thấp nhất bằng 0. Trần là giá trị quyết toán; chưa quyết toán thì là giá trị ký cộng phụ lục Đã duyệt chưa lưu trữ. Ví dụ: ký 1.000, phụ lục 200, chưa thu thì còn phải thu 1.200.
  - Số này khác tổng còn phải thu của các đợt (FR-045) khi phụ lục đã duyệt chưa vào lịch thu. Danh sách hợp đồng phải thu MUST đổi cột còn phải thu sang số theo hợp đồng và ghi dòng phụ "Chưa có trong lịch thu" bằng phần chênh. Tổng của danh sách bằng số trên Tổng quan.
  - Dòng phụ ghi phần đã quá hạn và phần đến hạn trong 30 ngày, tính trên các đợt theo FR-019 và FR-045. Phần chưa có trong lịch thu không có hạn nên không tính quá hạn.
  - Còn phải trả theo hợp đồng bằng trần của FR-035 trừ tổng giá trị hóa đơn của các đề nghị Đã thanh toán, thấp nhất bằng 0. Đề nghị đã đảo không trừ. Tiền phạt đã trừ vào đề nghị được coi là đã thanh toán.
  - "Đề nghị chờ chi" là tổng thực chi (giá trị hóa đơn trừ tiền phạt) của đề nghị Sẵn sàng phê duyệt và Đã phê duyệt, hiện tách hai số. Nháp, Đang kiểm tra, Đã từ chối, Đã thanh toán, Đã hủy và Đã đảo không tính. Số này nằm trong phần còn phải trả, không cộng thêm. Dòng giải thích ghi "sau khi trừ tiền phạt".
  - Hợp đồng Đã thanh lý chỉ được tính vào còn phải thu, còn phải trả khi có ít nhất một khoản thu hoặc đề nghị thanh toán đã đảo và công thức cho số lớn hơn 0. Phần này nằm trong tổng, có dòng phụ "Trong đó hợp đồng đã thanh lý, còn tiền sau khi đảo" gồm số hợp đồng và số tiền. Hợp đồng giữ trạng thái Đã thanh lý, không tính quá hạn và không sinh văn bản nhắc nợ. Chỉ cảnh báo, không chặn.
  - Danh sách hợp đồng phải trả MUST đổi cột số còn phải trả sang cùng công thức. Cột hiện nay cộng các đợt chưa thanh toán, nên bỏ sót phụ lục và phần đã chi một phần.
  - Hợp đồng có đợt đánh dấu đã thanh toán bằng tay nhưng không có đề nghị Đã thanh toán được đếm và cảnh báo, vì phần đó vẫn nằm trong số còn phải trả. Cảnh báo gồm cả hợp đồng đã thanh lý thuộc dòng trên. Bấm vào thì mở danh sách các hợp đồng đó.
  - Nhãn là "Còn phải thu theo hợp đồng" và "Còn phải trả theo hợp đồng". Dòng giải thích ghi: "Đây là phần hợp đồng chưa thanh toán, không phải số dư công nợ trong sổ kế toán."
  - Góp ý: ô C29, giá trị phải thu và phải trả.
  - Tham chiếu: [Procore, cột mặc định của Commitments](https://v2.support.procore.com/faq-what-are-the-default-columns-in-the-contracts-tab-of-the-commitments-tool/): Remaining Balance Outstanding bằng giá trị hợp đồng sau điều chỉnh trừ các khoản đã chi. [Odoo 19, Reporting](https://www.odoo.com/documentation/19.0/applications/finance/accounting/reporting.html): báo cáo tuổi nợ của Odoo tính trên hóa đơn, không tính trên hợp đồng. Thông tư 99/2025/TT-BTC, hiệu lực 01/01/2026, Phụ lục II: nợ phải trả theo dõi theo từng đối tượng, kỳ hạn và nguyên tệ.
  - Kết luận: **điều chỉnh**. Dùng số còn lại theo hợp đồng như Procore; không gọi đó là công nợ kế toán. Phụ lục đã duyệt tính ngay vào số còn lại, nếu không thu đủ 1.000 thì cột cũ ghi 0 trong khi còn nợ 200. Tham chiếu thêm: [Procore, cột của Prime Contracts](https://support.procore.com/faq/what-are-the-default-columns-in-the-prime-contracts-tool), [Procore, trạng thái hóa đơn](https://v2.support.procore.com/faq-what-are-the-default-statuses-for-procore-invoices), [Nghị định 210/2026/NĐ-CP](https://xdcs.cdnchinhphu.vn/446259493575335936/2026/6/17/210-ndcp-signed-1781658143053141213883.pdf), hiệu lực 01/7/2026, Điều 31 khoản 2 (thanh lý khi đã hoàn thành nghĩa vụ hoặc khi chấm dứt hợp đồng xây dựng).

- **FR-068** (Implemented, #961): Tổng quan MUST có báo cáo thu chi toàn công ty theo tháng: thu, chi và chênh lệch, cộng từ dòng tiền các dự án theo FR-050 và FR-050a.
  - Báo cáo cần `finance.cashflow.view` và `finance.cashflow.view.all`. Người chỉ xem được dự án của mình dùng tab Dòng tiền.
  - Hợp đồng chưa gắn dự án có phiếu thu hoặc chi được nêu tên và số tiền ở dòng riêng, không cộng vào tổng.
  - Không cộng tiền đầu kỳ của các dự án thành số dư tiền của công ty.
  - Số thu, chi bằng đúng tổng của báo cáo từng dự án (FR-050), nên không gồm chứng từ trước ngày số dư đầu kỳ của dự án. Tháng có các chứng từ này hiện dòng "Không cộng: chứng từ trước số dư đầu kỳ" gồm thu, chi và số dự án.
  - Góp ý: ô C29, "Lấy thông tin từ tab thu chi ⇒ báo cáo thu chi tổng hợp".
  - Tham chiếu: [Odoo 19, Reporting](https://www.odoo.com/documentation/19.0/applications/finance/accounting/reporting.html): báo cáo lưu chuyển tiền tệ chia ba loại hoạt động và lấy từ sổ kế toán. Nihome không có sổ này.
  - Kết luận: **điều chỉnh**. Tên là "Thu chi các dự án", không gọi là báo cáo lưu chuyển tiền tệ.

- **FR-069** (Implemented, #961): Tổng quan MUST ghi rõ các số chưa có nguồn dữ liệu và MUST NOT hiện số 0 thay cho chúng.

| Số | Lý do |
|---|---|
| Số dư tài khoản 131, 331 | Nihome không có sổ kế toán |
| Hóa đơn đã xuất cho khách hàng | Nihome không lưu hóa đơn đầu ra |
| Số dư tạm ứng và tiền giữ lại | Chưa giao (FR-016) |
| Lương, chi phí chung, thuế đã nộp, tiền gửi ngân hàng | Không có nơi nhập |

  - Các dòng này nằm trong một ghi chú "Báo cáo chưa gồm", đóng sẵn, mở bằng một lần bấm.
  - Góp ý: ô C29 muốn tình trạng toàn công ty.
  - Tham chiếu: Nghị định 254/2026/NĐ-CP, hiệu lực 01/7/2026, Điều 9 khoản 4 điểm c: hóa đơn xây dựng, lắp đặt lập lúc nghiệm thu, bàn giao, không phụ thuộc đã thu tiền hay chưa. Phiếu thu không thay được số hóa đơn đã xuất.
  - Kết luận: **điều chỉnh**. Không suy số hóa đơn từ số đã thu.

#### Thu chi và Dự chi

- **FR-070** (Implemented, #961): Tab Phiếu thu chi MUST liệt kê phiếu thu, khoản thu tiền phạt thầu phụ, đề nghị đã chi và các bút toán đảo. Mỗi dòng có ngày, loại, đối tác, hợp đồng, dự án, số tiền, tiền tệ và số VND.
  - Danh sách lọc theo loại, khoảng ngày, dự án và hợp đồng. Mỗi dòng mở bản ghi gốc.
  - Khoản thu "Chưa xác minh" vẫn hiện và có nhãn. Tổng tách riêng khoản này.
  - Chứng từ trước số dư đầu kỳ của dự án có nhãn "Đã nằm trong số dư đầu kỳ". Tổng tách thành: tính vào thu chi, trước số dư đầu kỳ, hợp đồng chưa gắn dự án. Ba phần cộng lại bằng tổng danh sách.
  - Phạm vi dự án theo quyền của tab Dòng tiền. Hợp đồng chưa gắn dự án chỉ hiện với người có `finance.cashflow.view.all`.
  - Danh sách và tệp xuất của FR-062 dùng chung một nguồn dữ liệu. Tệp xuất không đổi: nó vẫn bỏ khoản Chưa xác minh và hợp đồng chưa gắn dự án, còn danh sách hiện cả hai.
  - Góp ý: ô C30, tạo phiếu thu chi cho từng hợp đồng.
  - Tham chiếu: [Procore, Create a Payment Received](https://v2.support.procore.com/product-manuals/prime-contracts-project/tutorials/create-a-payment-received-for-a-prime-contract) và [Procore, Payments Issued](https://support.procore.com/products/online/user-guide/project-level/invoicing/tutorials/add-a-new-payment-to-the-payments-issued-tab-of-a-commitment): khoản thu và khoản chi đều ghi trên từng hợp đồng, có ngày, số tiền, số hóa đơn và tệp.
  - Kết luận: **giữ**. Dùng bản ghi đang có, không thêm bảng phiếu.

- **FR-071** (Implemented, #961): Tab Phiếu thu chi MUST có hai nút, mỗi nút bắt đầu bằng việc chọn một hợp đồng đã ký.
  - "Tạo phiếu thu" chọn hợp đồng với khách hàng rồi mở lịch thu của hợp đồng đó; người ghi chọn đợt và mở biểu mẫu ghi thu đang có. Hệ thống không chọn sẵn đợt. Các điều kiện của FR-043 giữ nguyên.
  - "Tạo đề nghị chi" chọn hợp đồng với thầu phụ hoặc nhà cung cấp rồi mở biểu mẫu đề nghị thanh toán đang có. Phiếu chi chỉ xuất hiện khi đề nghị đã qua đợt chi tuần và được ghi Đã chi (FR-026 đến FR-034).
  - Hệ thống MUST NOT cho lập phiếu chi bỏ qua đợt chi tuần.
  - Nút chỉ hiện khi người dùng có `finance.payments.manage`. Biểu mẫu không chọn sẵn hợp đồng.
  - "Hợp đồng đã ký" là hợp đồng Đã ký, Đang thực hiện, Tạm dừng, Đã quyết toán, và hợp đồng Đã thanh lý còn tiền sau khi đảo (FR-067). Hợp đồng đã hủy còn khoản thu vẫn ghi được từ trang hợp đồng như FR-043.
  - Nihome không in phiếu thu, phiếu chi và không cấp số chứng từ kế toán. Màn hình ghi "Chứng từ kế toán lập trên phần mềm kế toán". FR-050a điểm 5 và FR-062 giữ nguyên.
  - Góp ý: ô C30, "Tạo phiếu thu chi cho từng HĐ".
  - Tham chiếu: hai trang Procore ở FR-070. Luật Kế toán 88/2015/QH13 (sửa đổi bởi Luật 56/2024/QH15, hiệu lực 01/01/2025), Điều 18 khoản 1: mỗi nghiệp vụ chỉ lập chứng từ một lần; Điều 16 khoản 1: chứng từ phải có chữ ký người lập, người duyệt và số tiền bằng chữ. Thông tư 99/2025/TT-BTC, Điều 10 khoản 1 cũng quy định lập một lần.
  - Kết luận: **điều chỉnh**. Giữ phiếu theo hợp đồng. Bác phiếu chi độc lập và bản in thứ hai.

- **FR-072** (Implemented, #961): Khi lập đề nghị chi và khi xem một dòng của đợt chi tuần, màn hình MUST hiện phần "Dự chi của hợp đồng này".
  - Mỗi mã hàng và đơn vị trên hợp đồng có một dòng: Dự chi hiện hành, chi phí dự kiến, còn lại và nhãn "Vượt Dự chi". Cách tính theo FR-059, nên các số là của cả dự án theo mã hàng, không riêng hợp đồng này; màn hình ghi rõ điều đó. Có liên kết sang báo cáo chi phí của dự án.
  - Liên kết đi từ phiếu sang hợp đồng, rồi từ dòng hợp đồng sang Dự chi. Kế toán không phải chọn lại mã Dự chi trên phiếu.
  - Hợp đồng không có dòng BOQ, hoặc dự án chưa có Dự chi, thì ghi "Hợp đồng này chưa nối với Dự chi" và lý do.
  - Phần này chỉ cảnh báo, không chặn. Trần thanh toán của FR-035 vẫn chặn như hiện nay.
  - MUST NOT lấy Dự chi trừ số tiền của phiếu, vì phiếu gồm VAT còn Dự chi thì không.
  - Phạm vi theo FR-061: `finance.profit.view` cho dự án mình làm PM, thêm `finance.profit.view.all` cho mọi dự án. Được chọn duyệt đợt chi không mở thêm quyền này. Thiếu quyền thì chỉ hiện một dòng "Bạn chưa có quyền xem Dự chi của dự án này. Liên hệ quản trị viên nếu cần để duyệt.", không hiện số nào. Việc lập và duyệt đề nghị vẫn làm được.
  - Góp ý: ô C30, "Link từ Dự chi của dự án của phòng CM".
  - Tham chiếu: [Procore, Standard Budget Views](https://v2.support.procore.com/faq-what-are-procores-standard-budget-views): chi phí dự kiến bằng chi phí đã cam kết cộng chi phí trực tiếp và thay đổi chờ duyệt, so trên từng dòng ngân sách; phần chênh lệch âm nghĩa là vượt.
  - Kết luận: **điều chỉnh**. Nối qua hợp đồng, để một khoản không bị tính hai lần; người duyệt được biết khi phần kiểm Dự chi không hiện cho mình. Tham chiếu thêm: [Procore, quyền Budget](https://v2.support.procore.com/product-manuals/budget-project/permissions).

#### Thuế

- **FR-073** (Implemented, #961): Trang Quản lý thuế MUST cho tạo, giao và theo dõi việc thuế bằng công việc nội bộ đang có.
  - Hệ thống giữ một nhóm công việc nội bộ có mục đích Thuế, tự tạo khi có việc thuế đầu tiên. Nhóm này không đóng và không xóa được trên màn hình.
  - Người có `finance.tax.manage` tạo việc, chọn người làm, người duyệt, hạn, mức ưu tiên, mô tả và tệp. Không chọn sẵn ai.
  - Người có `finance.tax.view` xem mọi việc thuế; `finance.tax.manage` mới được tạo, sửa, giao lại và lưu trữ. Người làm, người duyệt và người nhận bản sao xem và cập nhật việc của mình ở Việc của tôi, không thấy việc thuế khác. Người cùng phòng ban, người tạo nhóm và người phụ trách nhóm không có thêm quyền nào, kể cả khi mở thẳng nhóm công việc hay lịch sử của nó. Công việc nội bộ là loại công việc của `001-projects` và Việc của tôi (`010-platform`). Công việc nội bộ lưu phòng ban, lấy theo người làm; người chưa thuộc phòng ban nào thì máy chủ chặn và ghi rõ để ADMIN gán. Người duyệt là bắt buộc. Người làm, người duyệt và người nhận bản sao phải đang có quyền xem công việc; người làm và người duyệt có thêm quyền cập nhật, xác nhận; máy chủ kiểm ở cả trang Quản lý thuế lẫn nhóm công việc.
  - Việc thuế dùng trạng thái, tiến độ, bước duyệt, lịch sử và nhắc quá hạn của công việc nội bộ.
  - Bàn giao khi nghỉ việc (`001-projects`) không tự chuyển việc thuế; người có `finance.tax.manage` giao lại ở trang Quản lý thuế. Tên việc thuế trong danh sách bàn giao chỉ hiện cho người làm và người có `finance.tax.view`.
  - Góp ý: ô C31, "Tạo công việc, Theo dõi công việc".
  - Tham chiếu: chưa tìm thấy trang Procore về thuế của công ty. [Odoo 19, Tax returns](https://www.odoo.com/documentation/19.0/applications/finance/accounting/reporting/tax_returns.html): mỗi tờ khai là một mục có kỳ, hạn và các bước kiểm tra, nộp, trả tiền; quá hạn hiện màu đỏ.
  - Kết luận: **giữ**. NICON chỉ xin tạo và theo dõi việc, nên không làm tờ khai hay tính thuế.

- **FR-074** (Implemented, #961): Danh sách việc thuế MUST hiện tên việc, người làm, hạn, trạng thái và nhãn "Quá hạn" hoặc "Đến hạn trong N ngày". Danh sách lọc theo người làm, trạng thái và khoảng hạn. Việc quá hạn đứng đầu.
  - Người tạo nhập hạn. Hệ thống MUST NOT tự tính hạn hay số thuế, và không ghi cứng hạn theo luật trong mã nguồn.
  - Biểu mẫu nhắc đính kèm thông báo tiếp nhận hồ sơ và chứng từ nộp tiền. Thiếu tệp không chặn hoàn thành.
  - Ô "Việc thuế quá hạn" hiện ở Tổng quan nhóm với người có `finance.tax.view`.
  - Nhắc quá hạn lần đầu gửi người làm. Lần hai gửi người giao việc (khi còn quyền `finance.tax.view`) và những người có cả `work.packages.receive-overdue` và `finance.tax.view`, trừ người làm; không ai đủ hai quyền thì chỉ người giao việc nhận, nếu còn quyền xem thuế. Lý do: tên việc thuế không được tới người không mở được việc. Tham chiếu: [Procore, Add a Task](https://support.procore.com/products/online/user-guide/project-level/tasks/tutorials/add-a-task) (thư quá hạn chỉ gửi người được giao; việc riêng tư chỉ người liên quan xem). Việc khác giữ như `001-projects` FR-015.
  - `docs/user_guide.md` ghi bảng tham khảo dưới đây, kèm câu nhắc kiểm tra loại khai và gia hạn đang áp dụng.

| Loại khai | Hạn nộp hồ sơ | Căn cứ |
|---|---|---|
| Từng lần phát sinh | Ngày thứ 10 kể từ ngày tiếp theo ngày phát sinh | Nghị định 252/2026/NĐ-CP, Điều 10 khoản 1 |
| Theo tháng | Ngày 20 của tháng tiếp theo | Điều 10 khoản 2 |
| Theo quý | Ngày cuối của tháng đầu quý tiếp theo | Điều 10 khoản 3 |
| Theo năm | Ngày cuối của tháng đầu năm tiếp theo | Điều 10 khoản 4 |
| Quyết toán | Ngày cuối của tháng thứ 3 kể từ ngày kết thúc kỳ quyết toán | Điều 10 khoản 5 điểm a |
| Nộp tiền thuế tự tính | Chậm nhất ngày cuối của hạn nộp hồ sơ | Luật Quản lý thuế 108/2025/QH15, Điều 14 khoản 1 điểm a |

  - Góp ý: ô C31.
  - Tham chiếu: [Luật 108/2025/QH15](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/01/108-qh15.signed.pdf), hiệu lực 01/7/2026 theo Điều 52. [Nghị định 252/2026/NĐ-CP](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/7/252-ndcp.signed.pdf), hiệu lực 01/7/2026 theo Điều 74, thay Nghị định 126/2020/NĐ-CP. Trang Odoo ở FR-073.
  - Kết luận: **điều chỉnh**. Thêm hạn và cảnh báo để việc theo dõi có tác dụng; hạn do người dùng nhập.

#### Hợp đồng vay và khế ước

- **FR-075** (Implemented, #961): Trang Tài chính ngân hàng MUST quản lý hợp đồng vay của công ty.
  - Bắt buộc: số hợp đồng, bên cho vay, ngày ký, phương thức (Từng lần hoặc Hạn mức), số tiền vay hoặc hạn mức, tiền tệ, mục đích vay, ngày hết hạn. Với phương thức Hạn mức, ngày này là ngày hết thời hạn duy trì hạn mức.
  - Không bắt buộc: thỏa thuận lãi suất, tài sản bảo đảm, ghi chú, người theo dõi và tệp. Tệp cần `finance.loans.view` mới tải được.
  - Trạng thái: Đang hiệu lực, Đã tất toán, Đã hủy. Chỉ hủy được khi chưa có khế ước còn hiệu lực. Khế ước còn hiệu lực là khế ước chưa hủy, kể cả khi đã trả hết.
  - Chỉ tất toán khi mọi khế ước còn hiệu lực có dư nợ gốc bằng 0 và tổng lãi đã trả không thấp hơn tổng lãi trên lịch. Máy chủ chặn, nêu số khế ước và số lãi còn thiếu, và chỉ hai cách: ghi khoản trả lãi, hoặc sửa lịch theo thông báo tất toán của ngân hàng kèm lý do. Ngày tất toán không sau hôm nay và không trước khoản trả cuối. Biểu mẫu nhắc đính kèm xác nhận tất toán; thiếu tệp không chặn. Khế ước hết gốc còn lãi hiện "Đã trả hết gốc, còn lãi". Căn cứ: [86/VBHN-NHNN](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/7/86-vbhn-nhnn.pdf), Điều 24 khoản 1 và Điều 21 khoản 4; [Odoo 19, Loans](https://www.odoo.com/documentation/19.0/applications/finance/accounting/bank/loans.html); [MISA, Khế ước đi vay](https://helpact.misa.vn/kb/khai-bao-khe-uoc-vay-hop-dong-tin-dung/) mục 3.2.5.
  - Tiền tệ chỉ VND hoặc USD, vì ADMIN chỉ đặt tỷ giá USD/VND. Khoản trả dùng tiền tệ của hợp đồng vay.
  - Số tiền vay, hạn mức và số tiền khế ước phải lớn hơn 0, tối đa hai số lẻ. Ngày ký không sau ngày hết hạn. Đã có khế ước, kể cả đã hủy, thì không đổi tiền tệ và phương thức.
  - Người có `finance.loans.manage` gỡ được tệp đính nhầm kèm lý do khi hợp đồng vay Đang hiệu lực. Tệp đã gỡ rời danh sách chính, vẫn lưu trong lịch sử với tên tệp, người gỡ và thời điểm.
  - Người có `finance.loans.manage` ghi dữ liệu theo hợp đồng đã ký với ngân hàng. Nihome không có bước duyệt vay.
  - Số hợp đồng là chữ tự do, không ép định dạng. Trùng số của cùng bên cho vay thì chặn, so sánh sau khi bỏ khoảng trắng đầu, cuối và không phân biệt hoa thường; bản ghi đã hủy không tính.
  - Góp ý: ô C32, "tạo thông tin các Hợp đồng vay".
  - Tham chiếu: chưa tìm thấy trang Procore về khoản vay. [MISA AMIS, Khế ước đi vay](https://helpact.misa.vn/kb/khai-bao-khe-uoc-vay-hop-dong-tin-dung/): hợp đồng tín dụng có số, ngày ký, bên cho vay và tài sản bảo đảm; khế ước khai riêng với thông tin giải ngân. Thông tư 39/2016/TT-NHNN, bản hợp nhất [86/VBHN-NHNN năm 2026](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/7/86-vbhn-nhnn.pdf), hiệu lực từ 15/3/2017, sửa đổi gần nhất hiệu lực 15/8/2026: Điều 23 khoản 1 nêu nội dung tối thiểu của thỏa thuận cho vay.
  - Kết luận: **giữ**.

- **FR-076** (Implemented, #961): Một hợp đồng vay MUST chứa được nhiều khế ước. Khế ước là một lần nhận tiền theo hợp đồng vay. Khế ước có số, ngày nhận tiền, số tiền, ngày đáo hạn, lãi suất ghi dạng chữ và tệp. Tiền tệ theo hợp đồng vay.
  - Từng lần: tổng số tiền các khế ước còn hiệu lực không vượt số tiền vay.
  - Hạn mức: dư nợ gốc cộng khế ước mới không vượt hạn mức. Gốc đã trả thì dùng lại được phần hạn mức đó. Ngày nhận tiền nằm từ ngày ký đến ngày hết thời hạn duy trì hạn mức.
  - Bằng đúng giới hạn thì được. Vượt thì máy chủ chặn, ghi phần còn dùng được và chỉ cách sửa: cập nhật hợp đồng vay kèm lý do và tệp phụ lục.
  - Không cho giảm số tiền vay hoặc hạn mức xuống dưới phần đang dùng. Hai người ghi cùng lúc không được làm vượt giới hạn.
  - Số khế ước không trùng trong cùng hợp đồng vay (bản đã hủy không tính). Ngày ký ≤ ngày nhận tiền ≤ ngày đáo hạn; ngày nhận tiền không sau hôm nay. Từng lần: ngày đáo hạn không sau ngày hết hạn hợp đồng. Hạn mức: ngày đáo hạn được sau ngày hết thời hạn duy trì hạn mức.
  - Không giảm số tiền khế ước xuống dưới gốc đã trả hoặc tổng gốc trên lịch; tăng thì kiểm lại giới hạn. Sửa ngày ký hoặc ngày hết hạn của hợp đồng phải giữ đúng thứ tự ngày với các khế ước đã có.
  - Khế ước có từ trước khi dùng Nihome nhập được "Gốc đã trả trước khi theo dõi", từ 0 đến dưới số tiền khế ước, kèm ghi chú. Dư nợ gốc trừ số này và lịch chỉ nhập các kỳ còn lại. Số này khóa khi khế ước đã có khoản trả. Lý do: FR-078 chặn khoản trả trong kỳ đã đóng, nên khoản vay cũ không nhập lại được.
  - Khế ước nhập sai và không còn khoản trả chưa đảo thì hủy kèm lý do. Khế ước đã hủy và các khoản đã đảo vẫn hiện, không tính vào tổng. Tham chiếu thêm: [86/VBHN-NHNN](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/7/86-vbhn-nhnn.pdf), Điều 11 khoản 2; [MISA, khế ước](https://helpact.misa.vn/kb/mot-so-cau-hoi-thuong-gap-lien-quan-den-khe-uoc-di-vay/).
  - Góp ý: ô C32, "trong HĐ vay có nhiều khế ước".
  - Tham chiếu: 86/VBHN-NHNN, Điều 23 khoản 3 (thỏa thuận khung và thỏa thuận cụ thể), Điều 27 khoản 1 (cho vay từng lần) và khoản 4 (hạn mức là mức dư nợ tối đa trong một khoảng thời gian). Trang MISA ở FR-075.
  - Kết luận: **giữ**, thêm kiểm tra giới hạn theo hai phương thức.

- **FR-077** (Implemented, #961): Mỗi khế ước MUST có lịch trả nợ và sổ trả nợ. Tiến độ tính từ hai phần này.
  - Mỗi dòng lịch có ngày đến hạn, gốc và lãi. Người dùng nhập theo thông báo của ngân hàng. Hệ thống không tự tính lãi.
  - Gốc và lãi của một dòng lịch không âm và tổng lớn hơn 0; ngày trên lịch không trước ngày nhận tiền và không sau ngày đáo hạn. Tổng gốc trên lịch không vượt số tiền khế ước trừ gốc đã trả trước khi theo dõi. Phần thiếu hiện là "Gốc chưa xếp lịch" kèm cảnh báo.
  - "Gốc chưa xếp lịch" được coi là đến hạn vào ngày đáo hạn của khế ước: quá ngày đó thì gốc quá hạn bằng toàn bộ dư nợ gốc; khoản đến hạn trong 30 ngày và kỳ trả kế tiếp cũng tính phần này. Đến hạn đúng hôm nay chưa là quá hạn. Ngân hàng gia hạn thì sửa ngày đáo hạn kèm lý do; hệ thống không tự dời ngày nghỉ. Căn cứ: [86/VBHN-NHNN](https://datafiles.chinhphu.vn/cpp/files/vbpq/2026/7/86-vbhn-nhnn.pdf), Điều 2 khoản 8 và Điều 20; [Odoo 19, Loans](https://www.odoo.com/documentation/19.0/applications/finance/accounting/bank/loans.html).
  - Dư nợ gốc bằng số tiền khế ước trừ gốc đã trả, gồm cả gốc đã trả trước khi theo dõi. Tiến độ bằng gốc đã trả chia số tiền khế ước. Khế ước hết dư nợ gốc hiện "Đã trả hết gốc".
  - Quá hạn bằng gốc và lãi đến hạn trước hôm nay trừ gốc và lãi đã trả, tính riêng từng loại, thấp nhất bằng 0. Khoản trả được trừ vào dòng lịch đến hạn sớm nhất.
  - Hợp đồng vay hiện tổng đã nhận, gốc đã trả, dư nợ gốc, hạn mức còn dùng được, kỳ trả kế tiếp và số quá hạn của các khế ước.
  - Đầu trang hiện tổng dư nợ, khoản đến hạn trong 30 ngày và khoản quá hạn, quy ra VND theo tỷ giá ADMIN đặt. Tổng quan nhóm hiện ba số này với người có `finance.loans.view`.
  - Góp ý: ô C32, theo dõi tiến độ từng hợp đồng vay, từng khế ước.
  - Tham chiếu: [Odoo 19, Loans](https://www.odoo.com/documentation/19.0/applications/finance/accounting/bank/loans.html): danh sách khoản vay có ngày đến hạn kế tiếp; lịch trả có ngày, gốc và lãi; tổng không khớp thì báo đỏ. Trang MISA ở FR-075: theo dõi hạn và nợ gốc, lãi đến hạn của từng khế ước. Thông tư 99/2025/TT-BTC, Phụ lục II, tài khoản 341: theo dõi theo từng bên cho vay, từng khế ước và kỳ hạn.
  - Kết luận: **điều chỉnh**. Lấy tiến độ theo gốc đã trả; không tính lãi thay ngân hàng.

- **FR-078** (Implemented, #961): Khoản trả nợ MUST có ngày trả, gốc, lãi và số chứng từ ngân hàng. Ngày trả không trước ngày nhận tiền, không sau hôm nay và không nằm trong kỳ kế toán đã đóng. Gốc và lãi không âm, tổng lớn hơn 0. Gốc trả không vượt dư nợ gốc. Lãi trả cao hơn lịch thì cảnh báo, không chặn.
  - Khoản trả đã ghi không sửa và không xóa. Ghi sai thì đảo, lý do 3 đến 500 ký tự, ngày đảo từ ngày trả đến hôm nay trong kỳ chưa đóng (như FR-047). Mỗi khoản đảo một lần, cả gốc lẫn lãi. Khoản đã đảo vẫn hiện.
  - Đảo cần `finance.loans.view` và `finance.corrections.reverse`, không cần `finance.loans.manage`. Theo mặc định Ban giám đốc đảo được, còn người ghi khoản trả không đảo; ADMIN đổi được. Sau khi đảo, trang ghi "Người quản lý khoản vay cần ghi lại khoản trả đúng".
  - Đảo không bị chặn dù làm dư nợ vượt hạn mức. Hộp thoại báo trước số dư nợ và phần vượt. Hợp đồng hiện nhãn "Vượt hạn mức", và máy chủ chặn khế ước mới cho đến khi dư nợ cộng khế ước mới không vượt hạn mức.
  - Đảo khoản trả của hợp đồng Đã tất toán đưa hợp đồng về Đang hiệu lực trong cùng thao tác, hộp thoại báo trước; lịch sử giữ ngày tất toán cũ, người đảo và lý do.
  - Mọi lần ghi trên một hợp đồng vay (khế ước, lịch, khoản trả, đảo, hủy, tất toán, sửa) đều kiểm phiên bản của hợp đồng vay, nên hai người ghi cùng lúc thì người sau nhận thông báo tải lại.
  - Sửa số tiền vay, hạn mức, ngày hết hạn, ngày đáo hạn hoặc lịch trả đã có MUST ghi lý do. Lịch sử giữ giá trị trước và sau, người sửa và thời điểm.
  - Khoản vay và khoản trả nợ không vào dòng tiền dự án, thu chi các dự án hay lãi lỗ dự án. Trang ghi rõ điều này.
  - Không có thao tác xóa vĩnh viễn hợp đồng vay hay khế ước.
  - Góp ý: ô C32, theo dõi tiến độ.
  - Tham chiếu: [Odoo 19, Loans](https://www.odoo.com/documentation/19.0/applications/finance/accounting/bank/loans.html): khoản vay đóng khi khoản trả cuối được ghi sổ hoặc khi đóng sớm. 86/VBHN-NHNN, Điều 24 khoản 1: khách hàng trả gốc và lãi đúng hạn, cung cấp tài liệu chứng minh việc dùng vốn. FR-047 quy định cách đảo khoản thu.
  - Kết luận: **điều chỉnh**. Dùng cùng cách đảo và khóa kỳ của phiếu thu; chặn đảo sẽ để lại bản ghi sai không sửa được. Không theo Odoo ở việc xóa bút toán khi hủy vì lịch sử phải giữ. Tham chiếu thêm: [Odoo 19, Year-end](https://www.odoo.com/documentation/19.0/applications/finance/accounting/reporting/year_end.html).

### Key Entities

- **Contract (đầu ra, đầu vào), PaymentMilestone**: dùng chung với Sổ hợp đồng, đợt thanh toán theo chiều.
- **PaymentRequest, revision**: đề nghị thanh toán đầu vào, trạng thái, liên kết QS, tài liệu, số hóa đơn.
- **VariationOrder, ContractAppendix**: VO và phụ lục thương mại. VO giữ ngày chủ đầu tư xác nhận và tài liệu bản ký.
- **Accounting period, adjustment entry**: kỳ kế toán và bút toán điều chỉnh hoặc đảo.
- **Hợp đồng vay, khế ước, dòng lịch trả, khoản trả, tệp, lịch sử khoản vay** (Implemented, #961): FR-075 đến FR-078.
- **Việc thuế** (Implemented, #961): công việc nội bộ trong nhóm có mục đích Thuế, FR-073.
- **Payment reminder document**: thông báo hoặc công văn thanh toán của một đợt thu, bản chụp Word, ngày tạo, ngày gửi và người ghi.
- **Finance review**: rà soát thương mại của Tài chính gắn báo giá hoặc gói thầu.

## Success Criteria

### Measurable Outcomes

- **SC-001**: 0 đề nghị thanh toán được duyệt bởi người đã lập, sửa, gửi hoặc kiểm tra nó, và 0 đề nghị được duyệt ngoài đợt chi.
- **SC-002**: 0 VO Đã duyệt thiếu phiên bản BOQ mới tương ứng.
- **SC-003**: 0 khoản chi cho đề nghị có QS đã bị thay thế mà revision chưa được duyệt.
- **SC-004**: Giá trị hiện tại của hợp đồng luôn bằng giá trị gốc cộng VO và phụ lục Đã duyệt, tính lại cho cùng kết quả.
- **SC-005** (Implemented): 0 đề nghị thanh toán được kiểm tra, duyệt hoặc ghi đã chi làm tổng đề nghị vượt trần hợp đồng hoặc trần QS đầu vào, kể từ khi giao FR-035 và FR-039.
- **SC-006** (Implemented, #961): 0 tên việc thuế tới người không có `finance.tax.view` và không phải người làm, người duyệt hay người nhận bản sao.
- **SC-007** (Implemented, #961): 0 khế ước hay lần tăng khế ước làm dư nợ hoặc số đã nhận vượt hạn mức, số tiền vay.
- **SC-008** (Implemented, #961): 0 khoản vay hay khoản trả nợ xuất hiện trong dòng tiền, thu chi và lãi lỗ dự án.

## Assumptions

- Số liệu đổi (giá trị, tỷ lệ, hạn, đợt đã thu) mà văn bản chưa gửi: hệ thống bỏ văn bản cũ và tạo lại theo số liệu mới, kèm thông báo mới. Văn bản đã gửi được giữ, và đợt đó không tạo thêm văn bản cùng loại. Đợt có văn bản đã gửi thì không xóa được khỏi lịch thu, và hợp đồng đó không xóa cứng được (ISO TQT giữ thông báo 3 năm, công văn 10 năm).
- Ngày gửi ghi sai thì người có quyền quản lý thanh toán ghi lại được; mỗi lần ghi vào nhật ký kiểm toán. Đợt đã thu tiền vẫn ghi được ngày gửi.
- Lưu văn bản lên Drive (`07_TaiChinh`) chưa thuộc thay đổi này.
- Hạn mức B do BGĐ quyết định, ADMIN nhập. Chưa nhập thì mọi VO do BGĐ duyệt.
- Rà soát thương mại của Tài chính dùng lại hồ sơ đã duyệt của báo giá nguồn khi ký hợp đồng đầu ra.
- Đơn giá QS đầu vào gồm VAT (chủ sở hữu quyết định ngày 22/12/2026). Ô đơn giá QS đầu vào hiện tiền tệ hợp đồng và ghi "gồm VAT".
- Giả định: giá trị hợp đồng và phụ lục nhập tay cũng là số gồm VAT, như số trên hóa đơn. Hệ thống so đúng số đã nhập, không tách VAT, và không lưu VAT của các số này nên không kiểm được giả định đó.
- QT-05 và QT-06 là quy trình NICON cho VO, quyết toán. Hệ thống ghi nhận và kiểm tra điều kiện, không thay quy trình ngoài hệ thống.

## Yêu cầu khách hàng chưa giao (Target)

Nguồn: `Gop_y_lap_trinh_v2`, `Bo_quy_trinh_quan_ly_cong_viec_NICON` và PRD v2 trong `docs/Nicon/MoMs/2026-11-19/`. Đây là yêu cầu của khách, không phải hành vi đã giao.

- **Target**: Lịch ISO có bước Ban giám đốc duyệt sáng thứ 7 (QT-10, M-13). Hệ thống chưa nhắc hay chặn theo ngày duyệt.
- **Target**: Đối soát 3 bên (hợp đồng, phiếu nhập kho hoặc nghiệm thu khối lượng, hóa đơn). Đề nghị không khớp bị trả lại kèm lý do và không vào đợt chi.
- **Target**: Bộ chứng từ theo loại gói (vật tư, nhân công, thuê máy, hỗn hợp, quyết toán). Bảng trong câu 13 là bản nháp, chờ Kế toán xác nhận (**Open decision**).
- **Target**: Tạm ứng chỉ khi hợp đồng có điều khoản; Kế toán trưởng duyệt nếu không quá hạn mức C, Ban giám đốc nếu quá C; tạm ứng trên một mức riêng cần bảo lãnh; hệ thống tự tính số còn phải thu hồi qua các đợt; nhân viên hoàn ứng trước khi ứng lần mới. Các con số ở FR-016.
- **Target**: Giữ bảo lưu mỗi đợt và giải tỏa khi hết bảo hành (HD-05).
- **Target**: Xuất tệp báo cáo tài chính tổng hợp từ Tổng quan (`docs/Nicon_BreakTask_v1.xlsx`, sheet Nicon, A332). Hiện chỉ có xuất phiếu thu chi và dữ liệu cho phần mềm kế toán (FR-062).
- **Implemented**: Khấu trừ và hoàn tiền phạt thầu phụ theo FR-005.
- **Implemented**: Xuất dữ liệu cho phần mềm kế toán (Q-05, FR-062). Lãi lỗ dự án (Q-04) ở FR-055 đến FR-061.
- **Target**: Đề nghị thanh toán do Mua hàng hoặc QS lập, Kế toán kiểm tra (đối soát 3 bên); quyết toán do QS lập, Kế toán kiểm tra, Ban giám đốc duyệt (Bộ quy trình lần 2, mục 6). Hiện chỉ Kế toán và Trưởng bộ phận Tài chính lập đề nghị (`finance.payments.manage`).

## Liên kết

- Module liên quan: `002-crm-sales` (hợp đồng, báo giá), `005-construction` (QS, VO từ công trường), `006-procurement-boq` (nhà cung cấp, phiếu kho, BOQ), `009-reports-kpi`.
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 8.5, 8.6.
