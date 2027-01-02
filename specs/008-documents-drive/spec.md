# Module Specification: Tài liệu dự án và Google Drive

**Module**: 008-documents-drive (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-04

**Nguồn**: `docs/user_guide.md` mục 3.0 (Tài liệu dự án), 3.7, 13; `docs/application_developer.md` mục 18.3; hiến pháp (Drive và `ProjectDocumentCategory`)

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Danh mục Tài liệu dự án, cây 8 thư mục theo PRD v2 mục 7 trên Google Drive, kết nối OAuth 2.0, đồng bộ hai chiều có kiểm soát, quy tắc xóa, kiểm tra tệp định kỳ, tải tệp lớn theo từng phần. Cơ sở dữ liệu là nơi quyết định siêu dữ liệu, trạng thái, quyền, phiên bản và lịch sử. Drive là nơi lưu bản sao. Lỗi Drive phải hiển thị và thử lại được.

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Danh mục Tài liệu dự án, tải lên, phân loại tệp lạ, giữ cả hai | Implemented | |
| Kết nối OAuth 2.0, đổi tài khoản, ngắt kết nối, kiểm tra kết nối | Implemented | Cần quản trị viên kết nối tài khoản |
| Cây 8 thư mục, 16 đường dẫn sửa được trong Cài đặt Drive | Implemented | |
| Đồng bộ lên Drive, hàng đợi, thử lại, trạng thái | Implemented | |
| Nhập tệp thêm hoặc sửa trên Drive về hệ thống | Implemented | |
| Hai công tắc hướng xóa | Implemented | |
| Kiểm tra tệp định kỳ, trạng thái Không tìm thấy trên Drive và Không khớp | Implemented | |
| Tạo lại thư mục dự án bị xóa trên Drive | Implemented | |
| Tải lên theo từng phần, tiếp tục, không tạo bản trùng | Implemented | |
| Quyền thư mục Drive theo đội dự án và quyền hệ thống | Partial | FR-014, FR-025 đến FR-031 có trong hệ thống; chưa thử trên Shared Drive thật và chưa đo tải theo SC-006 (issue #744) |
| Tự xuất PDF vào thư mục dự án khi khóa hồ sơ | Partial | Sáu loại hồ sơ ở FR-017, phiếu kho, phiếu điều chuyển thiết bị (FR-023) và đánh giá nhà cung cấp, thầu phụ (FR-023b) đã có; bố cục đúng biểu mẫu ISO (FR-024) còn Target (issue #754) |
| Giữ liên kết khi đổi cấu trúc thư mục Drive | Target | Hệ thống hiện xóa liên kết thư mục khi lưu cấu trúc mới. Tệp trên Drive không tự chuyển (FR-015). |
| Tên thư mục chất lượng thi công | Implemented | `05_ThiCong/03_ChatLuong_NghiemThu`, khớp PRD v2 mục 7 |

## Clarifications

### Session 2026-12-27

Quyết định của issue #744 đã chốt 28/12/2026 theo ủy quyền.

- Q: Người chỉ có quyền xem mọi dự án (BGĐ) có được cấp quyền trên từng thư mục không? → A: Không. Thêm họ làm thành viên Shared Drive.
- Q: Tên miền email công ty lấy ở đâu? → A: Cài đặt tên miền email công ty đã có, áp dụng cả khi công tắc chặn đăng nhập theo tên miền đang tắt.
- Q: Khi có nhiều Dự án, một lượt đối chiếu chạy bao lâu? → A: Lượt đối chiếu có quỹ khoảng 1 phút. Hệ thống xử lý thu hồi trước và chạy song song với việc đẩy tệp.
- Q: Thay đổi phải có hiệu lực trên Drive trong bao lâu? → A: Ở lượt đối chiếu kế tiếp, không quá 10 phút khi Drive đang kết nối.
- Q: Dự án đã đóng thì quyền thư mục ra sao? → A: Giữ như trên web. Quyền chỉ mất khi thành viên bị kết thúc, tài khoản bị khóa hoặc quyền xem bị gỡ.
- Q: Thư mục dự án chưa tạo, hoặc bị tạo lại, thì sao? → A: Cấp sau khi có thư mục; thư mục tạo lại được cấp lại.
- Q: Cấp quyền ở cấp thư mục nào? → A: Chỉ thư mục danh mục (16 đường dẫn). Không cấp ở thư mục gốc Dự án và các thư mục trung gian như `03_ThietKe`, `05_ThiCong`, vì quyền Drive truyền xuống thư mục con.
- Q: Kế toán không thuộc đội dự án xem `02_HopDong`, `07_TaiChinh` bằng cách nào? → A: Được thêm vào đội dự án, hoặc xem trên web. Không cấp theo vai trò hay phòng ban.

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ User Story 2 đến 4 và 6. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Tải tệp và đồng bộ lên Drive

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Tải tệp lên một danh mục"] --> B["Lưu trên máy chủ: Pending"]
  B --> C{"Drive đang kết nối?"}
  C -->|"Không"| D["Giữ Pending, chờ nối lại"]
  D --> C
  C -->|"Có"| E["Processing: đẩy lên đúng<br/>thư mục Drive của dự án"]
  E --> F{"Kết quả"}
  F -->|"Thành công"| G["Synced, có liên kết Drive,<br/>kiểm tra nội dung, xóa bản<br/>tạm"]
  F -->|"Lỗi tạm thời: hết thời<br/>gian chờ, mất mạng,<br/>giới hạn tần suất"| H["Giữ Pending, thử lại sau 1<br/>phút, không tính lượt thử"]
  F -->|"Lỗi cấu hình, đăng<br/>nhập hoặc hết dung<br/>lượng"| I["Giữ Pending, thử lại sau 5<br/>phút, không tính lượt thử"]
  F -->|"Lỗi riêng của tệp"| J{"Đã thử 3 lần?"}
  H --> E
  I --> E
  J -->|"Chưa"| E
  J -->|"Rồi"| K["Failed, thông báo Admin<br/>một lần, vẫn gửi lại thủ<br/>công được"]
```

Tệp lớn hơn 8 MB tải theo từng phần và tiếp tục được trong 24 giờ, không tạo bản trùng.

### Đồng bộ ngược và hướng xóa

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Tệp thay đổi trên Drive"] --> B{"Loại thay đổi"}
  B -->|"Thêm vào thư mục được<br/>quản lý"| C["Hiện trong danh mục như<br/>tệp nhập từ Drive"]
  B -->|"Hai bên cùng sửa"| D["Giữ cả hai, người có quyền<br/>chọn Giữ cả hai hoặc xác<br/>nhận"]
  B -->|"Xóa hoặc vào thùng rác"| E{"Công tắc Xóa trên Drive<br/>xóa trên web"}
  E -->|"Bật, mặc định"| F["Đánh dấu đã xóa trên web"]
  E -->|"Tắt"| G["Giữ bản ghi, chuyển Không<br/>tìm thấy trên Drive"]
  H["Xóa tài liệu trên hệ thống"] --> I{"Công tắc Xóa trên web xóa<br/>trên Drive"}
  I -->|"Tắt, mặc định"| J["Giữ tệp và thư mục Drive,<br/>chỉ gỡ liên kết"]
  I -->|"Bật"| K["Tệp Drive vào thùng rác,<br/>xóa dự án xóa cây thư mục<br/>rỗng đã kiểm"]
```

Tệp đang được QA/QC hoặc QS tham chiếu không xóa được ở mọi nơi. Tệp thuộc Báo giá, Hợp đồng, Khảo sát, Thiết kế, Giấy phép, Nghiệm thu, Hoàn công, Bàn giao chỉ xóa hoặc thay ở màn hình gốc.

### Bản PDF của hồ sơ đã khóa

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Xác nhận, duyệt, đóng, ghi sổ<br/>hoặc hoàn tất hồ sơ"] --> B["Dựng PDF từ nội dung<br/>tại lúc khóa"]
  B --> C{"Tạo và lưu được?"}
  C -->|"Không"| D["Không khóa, báo lỗi,<br/>không để lại tệp"]
  C -->|"Có"| E["Lưu hồ sơ và dòng tài<br/>liệu trong một lần ghi"]
  E --> K{"Ghi được?"}
  K -->|"Không"| D
  K -->|"Có"| F["Tài liệu dự án, đúng<br/>thư mục, chờ lên Drive"]
  F --> G{"Mở lại rồi khóa lại,<br/>hoặc đính chính?"}
  G -->|"Có"| H["Thêm bản v tiếp theo,<br/>giữ bản cũ"]
  G -->|"Không"| L["Giữ bản đã có"]
  I["Xóa vĩnh viễn hồ sơ"] --> J["Xóa các bản PDF, Drive<br/>theo công tắc FR-007"]
```

### Kết nối Google Drive

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Quản trị viên lưu OAuth<br/>client"] --> B["Kết nối tài khoản Drive"]
  B --> C["Kiểm tra kết nối: tài<br/>khoản, thư mục gốc, quyền<br/>thêm tệp"]
  C --> D["Connected: bật đồng bộ"]
  D -->|"Lỗi cấu hình hoặc đăng<br/>nhập"| E["Admin nhận cảnh báo ngừng<br/>đồng bộ, tối đa một lần<br/>mỗi 24 giờ"]
  D -->|"Ngắt kết nối hoặc đổi<br/>Client ID, Client<br/>Secret"| F["Gỡ kết nối"]
```

Đổi thư mục gốc, định danh triển khai hoặc đường dẫn: tắt đồng bộ, chờ xử lý xong, lưu cấu trúc mới, kiểm tra, bật lại.

### Quyền thư mục Drive (issue #744)

```mermaid
flowchart TD
  A["Drive đang kết nối:<br/>mỗi 5 phút một vòng"] --> R["Thu hồi trước: mọi Dự án<br/>có quyền đã cấp,<br/>lần lượt từng Dự án"]
  R --> S{"Công tắc bật?"}
  S -->|"Không: không ai<br/>đủ điều kiện"| C
  S -->|"Có"| B["Tính ai được xem thư mục<br/>nào theo đội dự án và quyền,<br/>email tên miền công ty"]
  B --> C{"So với quyền hệ<br/>thống đã cấp"}
  C -->|"Đủ điều kiện nhưng<br/>chưa cấp được"| K
  C -->|"Không còn đủ điều kiện"| D["Thu hồi đúng quyền<br/>đã ghi lại"]
  C -->|"Đủ điều kiện, chưa có"| E{"Email đó đã có quyền<br/>trên thư mục?"}
  E -->|"Có"| F["Ghi nhận quyền có sẵn,<br/>không cấp, không thu hồi"]
  E -->|"Không"| G["Cấp quyền Người xem<br/>và ghi lại"]
  D --> H{"Vẫn mở được?"}
  H -->|"Không"| I["Đã thu hồi"]
  H -->|"Có"| J["Quyền còn hiệu lực,<br/>báo Admin"]
  D -->|"Lỗi"| K["Vào danh sách cần xử lý,<br/>thu hồi thử lại đến khi xong"]
  A -.->|"Hết quỹ thời gian"| P["Nhớ Dự án và việc thử lại<br/>còn dở, rồi làm tiếp"]
  P -.-> A
  G -.->|"Đến hạn thu hồi"| R
  G -->|"Lỗi"| K
  U["Sắp đẩy hoặc chuyển một<br/>tệp vào thư mục"] --> Y{"Xác minh được các thư mục<br/>cha trên Drive?"}
  Y -->|"Có"| V["Thu hồi quyền của người<br/>không đọc được tệp"]
  Y -->|"Không"| X
  V -->|"Xong"| W["Đẩy tệp"]
  V -->|"Chưa thu hồi được"| X["Tệp chờ"]
  W -.->|"Đang truyền tệp"| R
```

## User Scenarios & Testing

### User Story 1 - Quản trị viên kết nối Google Drive (Priority: P1)

Quản trị viên được ủy quyền cấu hình OAuth và kết nối tài khoản Drive đã duyệt.

**Why this priority**: không kết nối thì đồng bộ tắt, tệp chỉ nằm trên máy chủ.

**Independent Test**: lưu cấu hình, kết nối, kiểm tra kết nối, tải một ảnh thử, đổi tài khoản thất bại, ngắt kết nối.

**Acceptance Scenarios**:

1. **Given** quản trị viên có quyền quản lý cài đặt hệ thống, **When** lưu client secret, **Then** giá trị chỉ ghi, không đọc lại được.
2. **Given** kết nối thành công, **When** Kiểm tra kết nối, **Then** hiển thị tài khoản, thư mục gốc, Shared Drive và quyền thêm tệp, và trạng thái Connected.
3. **Given** Đổi tài khoản Google bị hủy, hoặc tài khoản mới không thêm được tệp vào thư mục gốc, **Then** kết nối cũ không đổi.
4. **Given** lỗi đồng bộ, **Then** kết nối không bị gỡ và không xóa gì trên Drive. Kết nối chỉ gỡ khi Ngắt kết nối hoặc khi lưu cấu hình đổi Client ID hay Client Secret.
5. **Given** lỗi cấu hình hoặc đăng nhập chỉ người sửa được, **Then** Admin nhận thông báo Google Drive đã ngừng đồng bộ, tối đa một lần trong 24 giờ. Lỗi tạm thời và Ngắt kết nối chủ động không gửi cảnh báo.
6. **Given** đổi thư mục gốc, định danh triển khai hoặc đường dẫn khi đồng bộ bật hoặc đang xử lý, **Then** server từ chối. Thứ tự đúng là tắt đồng bộ, chờ xử lý xong, lưu cấu trúc mới, kiểm tra, bật lại.

---

### User Story 2 - Tải tài liệu dự án và đồng bộ lên Drive (Priority: P1)

Người có quyền quản lý tải tệp lên một danh mục. Hệ thống đồng bộ lên đúng thư mục Drive của dự án.

**Why this priority**: là kho bằng chứng của mọi phân hệ.

**Independent Test**: tải tệp khi Drive nối, khi Drive ngắt, rồi nối lại. Kiểm tra trạng thái Pending, Processing, Synced, Failed.

**Acceptance Scenarios**:

1. **Given** Drive đang kết nối, **When** tải tệp, **Then** tệp qua Pending hoặc Processing tới Synced và có liên kết Drive.
2. **Given** Drive ngắt kết nối, **When** tải tệp, **Then** tệp lưu tạm trên máy chủ ở Pending. Khi nối lại, tệp được đẩy lên, kiểm tra nội dung rồi xóa bản tạm.
3. **Given** lỗi tạm thời (hết thời gian chờ, mất mạng, giới hạn tần suất), **Then** giữ Pending, thử lại sau 1 phút, không tính lượt thử.
4. **Given** lỗi cấu hình, đăng nhập hoặc hết dung lượng, **Then** giữ Pending, thử lại sau 5 phút, không tính lượt thử.
5. **Given** lỗi riêng của tệp (mất tệp nguồn, không có quyền, nội dung không khớp), **Then** thử tối đa 3 lần rồi Failed và thông báo Admin một lần. Gửi lại lên Drive vẫn dùng được khi đã hết lượt tự động.
6. **Given** tệp đang đồng bộ, **When** thử lại hoặc xóa, **Then** server từ chối.
7. **Given** tệp lớn hơn 8 MB, **When** mất mạng giữa chừng, **Then** hệ thống tự gửi lại phần đang dở. Chọn lại đúng tệp trong 24 giờ và giữ nguyên nội dung các ô thì gửi tiếp phần còn thiếu. Tệp đã lưu xong thì trả đúng tài liệu đã lưu, không tạo bản trùng. Đã sửa một ô hoặc đổi một tệp đính kèm thì tải lại từ đầu và lưu thành lần gửi mới.
8. **Given** tệp thuộc Báo giá, Hợp đồng, Khảo sát, Thiết kế, Giấy phép, Nghiệm thu, Hoàn công, Bàn giao, **When** xóa ở Tài liệu dự án, **Then** server từ chối. Phải xóa hoặc thay ở màn hình gốc.
9. **Given** dự án có nhiều tệp và thư mục, **When** mở Tài liệu dự án, **Then** mỗi trang hiện tối đa 6 tệp. Tìm kiếm và bộ lọc áp dụng cho toàn bộ danh sách rồi đưa người xem về trang đầu. Số tệp gặp sự cố và số tệp chờ hoặc đang đồng bộ tính trên mọi thư mục người xem được phép đọc ([#921](https://github.com/daonguyen1610/Nihome31042025/issues/921)).

---

### User Story 3 - Đồng bộ ngược và xóa có kiểm soát (Priority: P2)

Tệp thêm hoặc sửa trực tiếp trên Drive hiện trong danh mục. Hai công tắc quyết định hướng xóa.

**Why this priority**: tránh mất dữ liệu khi hai bên cùng sửa hoặc xóa.

**Independent Test**: thêm, sửa, xóa tệp trên Drive với từng giá trị công tắc. Sửa cùng lúc hai bên.

**Acceptance Scenarios**:

1. **Given** tệp thêm trực tiếp vào thư mục được quản lý, **Then** hiện trong danh mục như tệp nhập từ Drive.
2. **Given** hai bên cùng sửa, **Then** giữ cả hai để người có quyền chọn Giữ cả hai hoặc xác nhận.
3. **Given** công tắc Xóa trên web xóa trên Drive tắt (mặc định), **When** xóa tài liệu trên hệ thống, **Then** tệp và thư mục Drive được giữ, chỉ gỡ liên kết. Khi bật, tệp Drive chuyển vào thùng rác và xóa dự án xóa cây thư mục Drive rỗng đã kiểm.
4. **Given** công tắc Xóa trên Drive xóa trên web bật (mặc định), **When** tệp bị xóa hoặc vào thùng rác trong thư mục đang liên kết, **Then** đánh dấu đã xóa trên web. Khi tắt, bản ghi giữ và chuyển Không tìm thấy trên Drive.
5. **Given** tệp đang được hồ sơ QA/QC hoặc QS tham chiếu, **When** xóa, **Then** server từ chối ở mọi nơi. Hồ sơ đã duyệt giữ bằng chứng.
6. **Given** tệp chưa liên kết chỉ có trên máy chủ, **When** xóa, **Then** xóa ngay.

---

### User Story 4 - Kiểm tra tệp định kỳ và khôi phục thư mục (Priority: P2)

Hệ thống kiểm tra lại tệp đã đồng bộ và báo khi tệp mất hoặc hỏng. Admin khôi phục thư mục dự án bị xóa.

**Why this priority**: phát hiện mất bằng chứng sớm. Google xóa vĩnh viễn thùng rác sau 30 ngày.

**Independent Test**: xóa tệp, làm rỗng tệp, đổi nội dung ở thư mục không liên kết, rồi kiểm tra trạng thái. Xóa thư mục dự án trên Drive.

**Acceptance Scenarios**:

1. **Given** chu kỳ kiểm tra tệp (mặc định 6 giờ, từ 1 đến 168) lấy từ Cài đặt Drive, **Then** hệ thống kiểm tra mọi tệp đã đồng bộ, kể cả tệp ở thư mục không còn liên kết.
2. **Given** tệp ở thùng rác hoặc không còn thấy, **Then** trạng thái Không tìm thấy trên Drive. Tệp rỗng 0 byte hoặc nội dung khác bản đã tải, ở thư mục không còn liên kết, thì Tệp trên Drive không khớp.
3. **Given** lỗi mạng, hết thời gian chờ, thiếu quyền hoặc mất kết nối, **Then** trạng thái tệp không đổi. Kiểm tra không gỡ hồ sơ và không đụng tới Drive.
4. **Given** có tệp mất hoặc hỏng, **Then** Admin nhận thông báo Google Drive: có tệp bị mất hoặc hỏng, tối đa một lần trong 24 giờ. Mỗi lần đổi trạng thái ghi nhật ký.
5. **Given** thư mục dự án bị xóa trên Drive, **Then** hệ thống không tải tệp vào thư mục trong thùng rác, tệp chờ trên máy chủ và Admin được báo. Tạo lại thư mục hoặc khôi phục trên Drive thì tệp đồng bộ tiếp.
6. **Given** hai bước cần tệp Đã đồng bộ (trình duyệt thiết kế, phát hành IFC), **When** tệp đang lỗi, **Then** server từ chối.

---

### User Story 5 - Quyền đọc và danh mục theo vai trò (Priority: P1)

Thành viên dự án chỉ thấy tài liệu thuộc loại hồ sơ mình có quyền xem.

**Why this priority**: tài liệu Tài chính và hợp đồng nhạy cảm.

**Independent Test**: kiểm tra với thành viên không có quyền Tài chính, thành viên đã kết thúc, chủ dự án.

**Acceptance Scenarios**:

1. **Given** thành viên dự án đang hoạt động, **Then** đọc được tài liệu của phân hệ hoặc danh mục mình có quyền xem. Là thành viên không tự thấy tài liệu Tài chính và không có quyền tải lên, xóa hay gửi lại.
2. **Given** kết thúc thành viên, **Then** mất quyền đọc. Chủ hoặc quản lý dự án và người có quyền xem tất cả giữ phạm vi của mình.
3. **Given** tải tệp, **Then** luôn qua hệ thống để kiểm quyền. Google Docs, Sheets, Slides gốc chỉ mở qua liên kết Drive.
4. **Given** tải lên, **Then** giao diện cho chọn tối đa 20 tệp mỗi lần, dung lượng theo Cài đặt (mặc định 100 MB); server nhận từng tệp và chặn .exe, .dll, .com, .bat, .cmd, .sh, .ps1, .js, .html, .htm, .svg.

### User Story 6 - Hồ sơ đã khóa tự có bản PDF trong thư mục dự án (Priority: P2)

Người phụ trách hồ sơ mở đúng thư mục dự án và thấy bản PDF của biên bản, phiếu đã khóa, không phải tự xuất.

**Why this priority**: PRD v2 mục 1.4 (dòng 55) kết thúc hồ sơ bằng "khóa, xuất PDF, lưu Drive" (issue #754).

**Independent Test**: xác nhận một nhật ký công trường, tải PDF từ tài liệu dự án, mở lại, sửa, xác nhận lại rồi kiểm tra có hai bản.

**Acceptance Scenarios**:

1. **Given** hồ sơ còn nháp hoặc đang chờ duyệt, **Then** không có bản PDF nào.
2. **Given** người có quyền khóa hoặc duyệt lần cuối, **Then** bản PDF xuất hiện trong tài liệu dự án, đúng thư mục, đúng mã Dự án, nội dung tại lúc khóa.
3. **Given** hồ sơ được mở lại rồi khóa lại, **Then** có thêm bản mới, bản cũ còn nguyên.
4. **Given** Drive đang ngắt, **Then** hồ sơ vẫn khóa được; bản PDF chờ đồng bộ, hiện trạng thái và gửi lại được.
5. **Given** bấm khóa hai lần hoặc hai người khóa cùng lúc, **Then** chỉ có một bản cho lần khóa đó.
6. **Given** người không có quyền xem loại hồ sơ đó, **Then** không thấy và không tải được bản PDF.
7. **Given** phiếu kho được ghi sổ hoặc đảo, hoặc người nhận xác nhận phiếu điều chuyển, **Then** bản PDF BB-09 xuất hiện trong `06_CungUng` của Dự án liên quan (FR-023).
8. **Given** bản đánh giá nhà cung cấp đã gửi, **When** quản lý dự án duyệt, **Then** bản PDF BB-10 xuất hiện trong `06_CungUng`; từ chối thì không có (FR-023b).

### User Story 7 - Đội dự án mở thư mục Drive đúng quyền (Priority: P1, Partial, issue #744)

Thành viên dự án mở thẳng trên Drive các thư mục danh mục của dự án mà họ xem được trên web (từ liên kết của từng tệp trong Tài liệu dự án, hoặc mục "Được chia sẻ với tôi"). Người rời dự án hoặc nghỉ việc mất quyền mà không cần ai gỡ tay.

**Why this priority**: PRD v2 mục 7 yêu cầu quyền theo đội dự án và vai trò, thành viên rời dự án tự mất quyền; bộ quy trình bước nghỉ việc yêu cầu khóa quyền Drive.

**Independent Test**: bật công tắc, thêm một thành viên, đổi quyền, kết thúc thành viên, rồi đối chiếu quyền của từng thư mục sau mỗi bước.

**Acceptance Scenarios**:

1. **Given** công tắc bật, **When** thêm thành viên toàn dự án có email công ty, **Then** người đó được xem đúng các thư mục mà quyền của họ đọc được hết, và không được thư mục khác.
2. **Given** thành viên đang có quyền, **When** kết thúc thành viên hoặc khóa tài khoản, **Then** mọi quyền hệ thống đã cấp cho người đó trên dự án bị thu hồi.
3. **Given** quản trị viên đã tự chia sẻ một thư mục cho một người, **When** người đó rời dự án, **Then** quyền cấp tay còn nguyên và màn hình ghi "Quyền còn hiệu lực".
4. **Given** Drive trả lỗi, **Then** dòng đó vào danh sách cần xử lý kèm lý do và việc cần làm; bấm Thử lại hoặc lượt sau chạy tiếp, không cấp hai lần.
5. **Given** công tắc đang bật, **When** tắt, **Then** mọi quyền hệ thống đã cấp bị thu hồi.
6. **Given** thành viên không có quyền tài chính, **Then** họ không được `02_HopDong` và `07_TaiChinh`, cũng không được thư mục gốc của Dự án.
7. **Given** thành viên có email ngoài tên miền công ty, **Then** không được cấp và hiện trong danh sách cần xử lý kèm việc cần làm.

### Edge Cases

- Hai loại hồ sơ dùng chung một đường dẫn: server từ chối cấu hình.
- Đổi thư mục gốc, định danh hoặc đường dẫn chỉ áp dụng cho thư mục tạo sau. Tệp và thư mục cũ không bị chuyển hay xóa.
- Đường dẫn mặc định cũ tự chuyển sang cây mới khi nâng cấp. Thư mục cũ và tệp trên Drive giữ nguyên, vẫn tải về được, nhưng thay đổi sau này ở thư mục cũ không còn cập nhật về.
- Tệp Đã đồng bộ nhưng chưa từng lên Drive: đưa lại vào hàng chờ nếu máy chủ còn tệp, nếu không thì chuyển Không tìm thấy trên Drive.
- Ứng dụng OAuth loại External ở trạng thái Testing: mã đăng nhập hết hạn sau 7 ngày. Chuyển In production rồi kết nối lại một lần.
- Tải xuống dùng bản gốc trên máy chủ nếu còn. Không còn bản nào thì nút ẩn.
- Minh chứng chuẩn bị thi công, QA/QC và QS chưa bị chặn vì tệp lỗi đồng bộ.
- Khảo sát hiện lỗi đồng bộ kèm lý do.

## Requirements

### Functional Requirements

- **FR-001** (Implemented): Đồng bộ Drive MUST tắt cho đến khi quản trị viên kết nối bằng OAuth 2.0. Hệ thống MUST NOT lưu mật khẩu tài khoản Google. Client secret MUST chỉ ghi.
- **FR-002** (Implemented): Trạng thái kết nối MUST gồm Disabled, Connected, ReadOnly, InvalidRoot (thư mục gốc không hợp lệ), ReconnectRequired, ConfigurationError, Unavailable. Thiếu thư mục dự án là lỗi kết nối: tệp giữ Pending, thử lại mỗi 5 phút, không tính lượt. Unavailable MUST tự kiểm tra lại mỗi 30 giây.
- **FR-003** (Implemented): Mỗi dự án MUST có cây thư mục theo PRD v2 mục 7, tạo tự động khi Drive kết nối, với một `ProjectDocumentCategory` cho mỗi thư mục. Cả 16 đường dẫn MUST sửa được trong Cài đặt Drive, không hai loại hồ sơ dùng chung một đường dẫn.
- **FR-004** (Implemented): Đổi cấu trúc thư mục MUST bị từ chối khi đang xử lý hoặc đồng bộ đang bật, và MUST chỉ áp dụng cho thư mục tạo sau.
- **FR-005** (Implemented): Tệp MUST được lưu tạm trên máy chủ khi Drive ngắt, đẩy lên khi nối lại, kiểm tra nội dung rồi xóa bản tạm. Tải lên MUST NOT thất bại chỉ vì Drive ngắt.
- **FR-006** (Implemented): Hệ thống MUST phân ba loại lỗi đồng bộ (tạm thời thử lại sau 1 phút, cấu hình hoặc đăng nhập hoặc dung lượng thử lại sau 5 phút, lỗi riêng của tệp thử tối đa 3 lần rồi Failed). Chỉ lỗi riêng của tệp MUST tính vào giới hạn 3 lần.
- **FR-007** (Implemented): Hai công tắc hướng xóa MUST đọc từ Cài đặt Drive, mặc định Xóa trên web xóa trên Drive tắt, Xóa trên Drive xóa trên web bật (hiến pháp, Principle III).
- **FR-008** (Implemented): Kiểm tra tệp MUST chạy theo chu kỳ cấu hình, chỉ đổi trạng thái, và MUST NOT gỡ hồ sơ hoặc đụng tới Drive. Lỗi mạng, thời gian chờ, thiếu quyền hoặc mất kết nối MUST NOT đổi trạng thái tệp.
- **FR-009** (Implemented): Tệp phát sinh từ phân hệ khác MUST xóa hoặc thay ở phân hệ đó. Tệp đang được QA/QC, QS, hồ sơ Ý tưởng, bằng chứng RFQ hoặc bằng chứng cung ứng của đề xuất nguồn lực tham chiếu MUST NOT xóa. Thông báo chặn xoá hiện là tiếng Anh, trái hiến pháp Principle VI.
- **FR-010** (Implemented): Tải xuống MUST luôn qua hệ thống để kiểm quyền. Quyền đọc MUST theo phân hệ hoặc danh mục. Đọc, tải, xóa, phân loại, thử lại và xử lý xung đột tài liệu trong `02_HopDong` và `07_TaiChinh` MUST cần quyền xem thanh toán; ngoại lệ duy nhất là người đang là PM ghi trên Dự án. Người tạo Dự án và quyền xem mọi Dự án không mở hai thư mục này (Quyết định ủy quyền 30/12/2026, [#942](https://github.com/daonguyen1610/Nihome31042025/issues/942); PRD v2 dòng 275 ghi `07_TaiChinh` chỉ Kế toán, PM, BGĐ: điều chỉnh thành quyền và phạm vi PM, mở rộng cho `02_HopDong`; [Procore, quyền tệp riêng tư](https://support.procore.com/products/online/user-guide/project-level/documents/tutorials/manage-permissions-for-files-and-folders-in-the-project-level-documents-tool) không nêu ngoại lệ cho người tạo). Tệp gắn vào một hồ sơ (xác nhận phát sinh, xin gia hạn tiến độ) vẫn tải được qua hồ sơ đó theo quyền của hồ sơ. Tải tệp trực tiếp từ Tài liệu dự án vào `02_HopDong` hoặc `07_TaiChinh` MUST cần quyền xem thanh toán hoặc là PM ghi trên Dự án, như khi đọc và phân loại. Người không có quyền MUST NOT thấy hai thư mục này trong ô chọn khi tải lên và phân loại; máy chủ MUST từ chối trước khi lưu tệp và hướng dẫn họ đính tệp ở màn hình Hợp đồng hoặc hồ sơ nguồn. Tệp do hồ sơ nguồn lưu vào hai thư mục này không đổi ([Procore, tải tệp](https://v2.support.procore.com/product-manuals/documents-project/tutorials/upload-files-or-folders-to-the-project-level-documents-tool): người dùng mở thư mục đích rồi mới tải lên; suy ra người không mở được thư mục thì không tải vào đó; Bộ quy trình dòng 182-184: Sales đính hợp đồng đã ký ở bước hợp đồng). Quyền riêng của PDF đã khóa (FR-022) không đổi. Tệp trong hai thư mục này và biên bản tiền phạt HSE không chọn được làm chứng từ giao hàng ở màn Cung ứng cho thiết bị, nhân công. Tệp đã đính vào đơn gia hạn tiến độ được giữ khi người đề nghị lưu lại, kể cả khi họ không còn xem được thư mục của tệp.
- **FR-011** (Implemented): Tải tệp lớn hơn 8 MB MUST gửi từng phần, tiếp tục được trong 24 giờ, và MUST NOT tạo bản trùng khi gửi lại đúng nội dung đã lưu xong. Nội dung đã sửa (ô nhập hoặc tệp đính kèm) MUST được lưu như một lần gửi mới, không trả lại kết quả cũ (quyết định ủy quyền 27/12/2026: một bản thừa nhìn thấy và xóa được tốt hơn một lần sửa bị mất mà màn hình báo đã lưu).
- **FR-012** (Implemented): Mọi lần đổi trạng thái đồng bộ MUST ghi nhật ký. Admin MUST nhận cảnh báo ngừng đồng bộ và cảnh báo tệp mất hoặc hỏng, mỗi loại tối đa một lần trong 24 giờ.
- **FR-013** (Implemented): Đổi mã dự án MUST đổi tên thư mục Drive qua hàng đợi chạy lại được, không tạo thư mục mới (xem `001-projects`).
- **FR-014** (Implemented, issue #744): Khi quản trị viên bật công tắc "Cấp quyền thư mục Drive cho đội dự án" (mặc định tắt), hệ thống MUST cấp quyền Người xem trên thư mục dự án cho người đủ điều kiện ở FR-025 và FR-026. Hệ thống MUST NOT cấp quyền cao hơn Người xem, vì xóa trên Drive có thể xóa hồ sơ trên web (FR-007).
- **FR-015** (Target, Quyết định ủy quyền 28/12/2026): Cây thư mục mới chỉ áp dụng cho thư mục tạo sau. Thư mục cũ giữ liên kết. Hiện tại, khi đổi thư mục gốc, mã định danh hệ thống hoặc đường dẫn danh mục, hệ thống xóa các liên kết thư mục dự án đã lưu. Nếu đã có liên kết, phải tắt đồng bộ trước khi lưu cấu trúc mới. Hệ thống chặn lưu khi còn tệp đang xử lý. Tệp trên Drive không tự chuyển. Nếu sau này cần chuyển, MUST có bản xem trước, người giữ quyền cấu hình Drive duyệt, nhật ký từng tệp, đối chiếu sau khi chuyển và cách hoàn tác (PRD v2 mục 7; [Google Drive, chuyển tệp bằng cách đổi thư mục cha](https://developers.google.com/workspace/drive/api/guides/folder)).
- **FR-016** (Implemented): Mọi nơi liệt kê tệp đồng bộ lên Drive (tài liệu dự án, bằng chứng hồ sơ QA/QC, hồ sơ ý tưởng thiết kế) MUST dùng chung một bộ nút (`SyncedFileActions`): xem trước, tải xuống, mở Drive, kiểm tra lại, gửi lại, giữ cả hai và xóa. Nút xóa chỉ hiện với tệp tải lên tay hoặc nhập từ Drive; tệp thuộc bản ghi khác hiện giải thích "xóa tại bản ghi đó" và máy chủ vẫn từ chối xóa ở đây. Máy chủ là nơi quyết định quyền, giao diện chỉ ẩn nút. Tệp do bản ghi khác sở hữu (nghiệm thu, hồ sơ hoàn công, biên bản bàn giao, tài liệu và phụ lục hợp đồng, bản vẽ thiết kế cơ sở và thi công, giấy phép, tài liệu báo giá, tệp khiếu nại, ảnh khảo sát) MUST hiện trạng thái đồng bộ, liên kết Drive, Kiểm tra lại và Gửi lại ngay trên dòng tệp của bản ghi đó (`OwnedFileDriveActions`). Máy chủ trả `managedPath` của tệp đó trong danh sách tài liệu dự án để màn hình của bản ghi khớp đúng tệp; tệp tải lên không có `managedPath`. Người không có quyền xem danh sách tài liệu dự án thì không thấy trạng thái này.

- **FR-017** (Implemented): Hệ thống MUST tạo một bản PDF khi hồ sơ đạt đúng sự kiện ở bảng dưới, và MUST NOT tạo PDF cho bản nháp hay đang chờ duyệt. Hồ sơ đã khóa trước khi tính năng phát hành không được tạo bù. BB là mã biên bản trong bộ quy trình NICON (dòng 380-392).

  | Mã | Hồ sơ | Sự kiện | Thư mục (đường dẫn mặc định, sửa được theo FR-003) | Quyền xem |
  |---|---|---|---|---|
  | BB-05 | Nhật ký công trường | Xác nhận | `05_ThiCong/02_NhatKy_BaoCao` | `construction.diary.view` |
  | BB-07, hoặc mã đầu của biểu mẫu kiểm tra đã chụp trong hồ sơ | Hồ sơ QA/QC | Chủ đầu tư chấp nhận | `05_ThiCong/03_ChatLuong_NghiemThu` | `construction.qa-qc.view` |
  | BB-07 | Biên bản nghiệm thu | Duyệt | `05_ThiCong/03_ChatLuong_NghiemThu` | `construction.acceptance.view` |
  | BB-08 | Vi phạm ATLĐ | Đóng, và mỗi lần đính chính khi đang đóng | `05_ThiCong/04_ATLD_HSE` | `construction.hse.view` |
  | BB-11 | Đợt khối lượng, cả chủ đầu tư và thầu phụ; đợt thay thế và đợt đảo là hồ sơ riêng | Phòng CM duyệt | `05_ThiCong/05_QS_KhoiLuong` | `construction.qs.view` |
  | BB-12 | Biên bản bàn giao công trình | Hoàn tất bàn giao | `08_BanGiao_BaoHanh` | `construction.handover.view` |
  | BB-09 | Phiếu nhập kho, phiếu xuất kho và phiếu đảo | Ghi sổ, đảo | `06_CungUng` | `proc.warehouse.view` |
  | BB-09 | Phiếu điều chuyển, bàn giao thiết bị | Xác nhận nhận máy | `06_CungUng` | `proc.equipment.view` |
  | BB-10 | Đánh giá nhà cung cấp, thầu phụ | Quản lý dự án duyệt | `06_CungUng` | `proc.vendor-ratings.view` |

  Không thuộc phạm vi: BB-01 (đã có nút xuất riêng); BB-02, BB-03, BB-04 và hồ sơ hoàn công (bản thân là tệp tải lên); BB-13 (biên bản họp không có bước khóa); báo cáo ngày CV-02 (báo cáo công việc của nhân viên, không phải hồ sơ Dự án); mẫu vật tư PH-06 (tệp phản hồi đã ký là hồ sơ); phiếu đề xuất, hợp đồng và phê duyệt.
- **FR-018** (Implemented): Bản PDF MUST ghi nội dung tại lúc khóa bằng tiếng Việt (ngoại lệ có chủ đích của Nguyên tắc VI: đây là một bản lưu, không phải màn hình; chữ người dùng nhập giữ nguyên ngôn ngữ, và song ngữ được xét cùng biểu mẫu ở FR-024): tên và mã Dự án, mã hồ sơ, các trường nghiệp vụ, danh sách kiểm hoặc các dòng, tên tệp đính kèm, người khóa hoặc duyệt và thời điểm theo múi giờ hiển thị của hệ thống. Hồ sơ QA/QC in mọi bước trình, kiểm tra, duyệt và trả lời của chủ đầu tư, kèm người làm, thời điểm và ý kiến. Đợt khối lượng in khối lượng chờ VO, khối lượng được duyệt lũy kế của từng mã hạng mục theo hợp đồng và mã đợt được thay hoặc đảo. Bản PDF vi phạm an toàn MUST NOT in tiền phạt và số quyết định phạt, vì người chỉ có quyền xem không thấy hai trường này. Tên tệp đính kèm của biên bản nghiệm thu, bàn giao và vi phạm an toàn là tên lưu trên máy chủ, vì hệ thống chưa giữ tên gốc. Biên bản bàn giao in danh sách khiếm khuyết của Dự án. Chân trang MUST có mã biểu mẫu, mã Dự án, số phiên bản PDF và số trang. Hồ sơ QA/QC in thêm mã và phiên bản mẫu kiểm tra đã chụp. Dòng dài phải xuống dòng, không bị cắt. Đợt khối lượng MUST ghi rõ đây là bản Phòng CM duyệt: đầu ra chưa phải bản chủ đầu tư ký, đầu vào chưa có bước PM duyệt trên hệ thống.
- **FR-019** (Implemented): Tên tệp MUST là `{mã Dự án}_{mã biểu mẫu}_{mã hồ sơ}_v{n}.pdf` (mã biểu mẫu dạng `BB-05`), n bằng số bản đã từng tạo của chính hồ sơ đó cộng 1, kể cả bản đã đánh dấu xóa và khi mã Dự án đã đổi. Mã hồ sơ của nhật ký là `NK-{ngày}-{số hồ sơ}`. Mở lại, đính chính hoặc hủy hồ sơ MUST NOT thay hay xóa bản cũ; trạng thái hiện hành xem ở hồ sơ trong hệ thống.
- **FR-020** (Implemented): Một lần khóa MUST chỉ tạo một bản, kể cả khi yêu cầu gửi lặp hoặc hai người cùng làm. Hai yêu cầu cùng lúc thì yêu cầu thua nhận thông báo hồ sơ vừa được người khác cập nhật; yêu cầu gửi lại sau khi đã khóa nhận thông báo sai trạng thái, riêng đóng vi phạm an toàn, ghi sổ hoặc đảo phiếu kho (FR-023) và duyệt đánh giá nhà cung cấp (FR-023b) lần nữa trả kết quả thành công mà không tạo thêm bản. Nếu không tạo được PDF thì việc khóa MUST không thành công, nói rõ lý do, và không để lại tệp hay dòng tài liệu: hồ sơ khóa mà thiếu PDF không được NICON chấp nhận là đã lưu. Drive ngắt hoặc chưa kết nối MUST NOT chặn việc khóa: bản PDF chờ trong hàng đợi (FR-002, FR-005, FR-006, FR-012).
- **FR-021** (Implemented): Bản PDF MUST NOT xóa hay thay từ màn hình tài liệu (FR-009), và MUST NOT dùng làm bằng chứng cung ứng. Tải xuống MUST trả bản gốc lưu trên máy chủ. Xóa hoặc sửa tệp đó trên Drive MUST NOT làm bản PDF bị đánh dấu xóa, đổi nội dung trên máy chủ, hay được nhập thành một tài liệu khác. Tệp bị xóa trên Drive chuyển Không tìm thấy trên Drive và gửi lại được. Tệp bị sửa trên Drive chuyển Không khớp; xóa tệp đã sửa trên Drive thì gửi lại được bản gốc. Cả sáu loại xóa vĩnh viễn được riêng từng hồ sơ từ kho lưu trữ (005-construction FR-073, FR-080; nhật ký theo FR-023a), hoặc mất cùng Dự án. Xóa vĩnh viễn hồ sơ gốc hoặc Dự án MUST liệt kê các bản PDF trong màn hình xem trước và xóa chúng cùng hồ sơ; bản trên Drive theo công tắc ở FR-007. Việc xóa hồ sơ bị từ chối khi bản PDF đang đồng bộ hoặc đang được dùng làm bằng chứng ở hồ sơ khác. Xóa vĩnh viễn theo quyết định của chủ sản phẩm ngày 13/12/2026 ở `specs/010-platform/spec.md` FR-022, thay cho Bộ quy trình dòng 348 và PRD dòng 216. Hệ thống không tự xóa hồ sơ dự án và chuyển phiên bản tài liệu cũ sang Hết hiệu lực (010 FR-021). Hạn khôi phục theo 010 FR-028. Người có quyền xóa vĩnh viễn xác nhận theo 010 FR-010 và FR-027.
- **FR-022** (Implemented): Xem, xem trước và tải bản PDF MUST đòi đúng quyền xem ở bảng FR-017 của loại hồ sơ đó, cộng phạm vi Dự án như tài liệu khác (FR-010). Quyền xem loại hồ sơ khác MUST NOT mở được. Không thêm quyền mới. Trạng thái đồng bộ và gửi lại dùng màn hình tài liệu dự án đã có.
- **FR-023** (Implemented, issue #754 phase 2): Phiếu nhập kho và phiếu xuất kho đã ghi sổ, kể cả phiếu đảo của cả hai, và phiếu điều chuyển, bàn giao thiết bị đã xác nhận (BB-09) MUST tự xuất một PDF vào `06_CungUng`, trong cùng giao dịch ghi sổ hoặc xác nhận: tạo PDF lỗi thì thao tác không thành công (FR-020). Ba loại này thêm vào bảng ở FR-017. Quyết định được uỷ quyền ngày 28/12/2026:
  - **Dự án nhận bản PDF:** phiếu kho theo Dự án của phiếu. Phiếu điều chuyển giữa hai Dự án cho mỗi Dự án một bản cùng nội dung, chân trang mang mã Dự án đó; một đầu là kho công ty thì chỉ Dự án ở đầu kia nhận; không đầu nào là Dự án thì không tạo PDF. Phiếu trả máy tự sinh khi xóa Dự án không tạo PDF. Dự án giao đã đóng vẫn nhận bản khi máy rời đi.
  - **Tên tệp:** `{mã Dự án}_BB-09_{mã hồ sơ}_v{n}.pdf`. Mã hồ sơ là mã phiếu nhập hoặc phiếu xuất (phiếu đảo có mã riêng); phiếu điều chuyển dùng `DC-{yyyyMMdd ngày xác nhận, giờ hiển thị}-{số phiếu}`. n đếm riêng từng Dự án.
  - **Nội dung:** phiếu đảo ghi mã phiếu gốc và lý do đảo, bản PDF của phiếu gốc giữ nguyên. Phiếu nhập in số hợp đồng và nhà cung cấp khi dòng nhận có ghi hợp đồng; phiếu xuất không gắn hợp đồng nên không in. Phiếu kho không in đơn giá và thành tiền. Phiếu điều chuyển in mã máy, người được chọn xác nhận và người xác nhận thay (006 FR-025).
  - **Quyền đọc:** phiếu nhập, xuất theo quyền xem kho; phiếu điều chuyển theo quyền xem thiết bị; cộng phạm vi Dự án như FR-022. Người có quyền đó đọc được đúng bản PDF mà không cần quyền xem tài liệu cung ứng khác. Quyền thư mục Drive theo FR-026, nên thành viên thiếu một trong hai quyền không còn được cấp thư mục `06_CungUng` khi thư mục có bản PDF đó.
  - **Lặp, hủy, xóa, phiếu cũ:** gửi lại lệnh ghi sổ hoặc đảo không thêm PDF. Phiếu nháp, chờ xác nhận hoặc đã hủy không có PDF. Ba loại này không xóa riêng được bản PDF hay từng phiếu đã khóa; phiếu kho đã ghi sổ chặn xóa Dự án như trước. Xóa Dự án có phiếu điều chuyển thì bản PDF của Dự án đó được liệt kê và xóa theo FR-021, bản ở Dự án kia giữ nguyên. Không tạo bù cho phiếu ghi sổ trước ngày phát hành; đảo một phiếu cũ vẫn tạo PDF cho phiếu đảo.
  - Ngoài phạm vi: kiểm kê kho (BB-09, chưa có chức năng).
- **FR-023b** (Implemented, issue #754 phase 3): Đánh giá nhà cung cấp, thầu phụ được duyệt (BB-10, bộ quy trình dòng 389) MUST tự xuất một PDF vào `06_CungUng` của Dự án, trong cùng giao dịch duyệt: tạo PDF lỗi thì duyệt không thành công (FR-020). Bản bị từ chối, nháp hay chờ duyệt không có PDF. Quyết định được uỷ quyền ngày 28/12/2026:
  - **Nội dung:** nhà cung cấp, số hợp đồng, lần đánh giá, bốn điểm và điểm tổng (thang 100) như bản đang lưu, nhận xét, ghi chú khi duyệt, người phụ trách cung ứng, người lập, người duyệt và thời điểm. Bản PDF ghi rõ đây là đánh giá do quản lý dự án duyệt: bộ tiêu chí 5 nhóm thang 1 đến 10 và hội đồng đánh giá (QT-09 bước 7) còn Target ở `006-procurement-boq`.
  - **Tên tệp:** `{mã Dự án}_BB-10_DG-{yyyyMMdd ngày duyệt, giờ hiển thị}-{số bản đánh giá}_v1.pdf`.
  - **Quyền đọc:** quyền xem đánh giá nhà cung cấp, cộng phạm vi Dự án như FR-022. Quyền thư mục Drive theo FR-026, nên thành viên thiếu quyền này không còn được cấp thư mục `06_CungUng` khi thư mục có bản PDF đó.
  - **Bản thay thế, bản cũ:** duyệt lần đánh giá mới tạo PDF mới, PDF của lần trước giữ nguyên. Không tạo bù cho bản duyệt trước ngày phát hành.
  - **Lặp, từ chối, xóa:** duyệt lại bản đã duyệt không thêm PDF. Bản bị từ chối không có PDF. Không xóa riêng được bản đánh giá hay PDF của nó; xóa Dự án thì PDF được liệt kê và xóa theo FR-021.
  - Báo cáo ngày CV-02 không thuộc loại này: PRD dòng 55 liệt kê nó, nhưng Bộ quy trình dòng 365 giữ CV-02 trên hệ thống.
- **FR-023c** (Implemented, issue #751): Tệp đính kèm của mỗi lần trình duyệt mẫu vật tư (PH-06) và mỗi bản xác nhận của chủ đầu tư hoặc tư vấn giám sát MUST vào tài liệu Dự án như bản khóa ở FR-019 đến FR-022: cùng giao dịch với lệnh trình hoặc ghi kết quả, danh mục Thi công và nghiệm thu, quyền đọc `construction.material-samples.view` cộng phạm vi Dự án, không xóa từ màn hình tài liệu, xóa cùng Dự án. Đây là tệp người dùng tải lên, không phải PDF do hệ thống dựng; tên theo `005-construction` FR-043i. Hệ thống vẫn không dựng PDF cho phiếu PH-06. Đồng bộ, hàng đợi, gửi lại và quyền trên Drive theo FR-005, FR-006, FR-022 và FR-026: thành viên không đọc được tệp này thì không được cấp thư mục chứa tệp. (Quyết định ủy quyền 28/12/2026.)
- **FR-024** (Target, issue #754): Bản PDF SHOULD dùng bố cục của biểu mẫu ISO tương ứng, có chỗ ký, để in ra ký được. Bộ mẫu 2018 trong `docs/Nicon/ISO/` đã hết hiệu lực và chưa thấy tệp theo mã mới của bộ quy trình (TC-TD-M03 và tương tự), nên bản PDF hiện là bản lưu nội dung, không phải mẫu ISO. Chân trang cũng cần mã biểu mẫu cũ để tra cứu (PRD v2 dòng 287). Đợt khối lượng hiện xuất khi Phòng CM duyệt; bộ quy trình dòng 327 còn bước PM và chủ đầu tư, khi có các bước đó thì dời sự kiện xuất theo.

  Nguồn: PRD v2 mục 1.4 dòng 55 và mục 7 dòng 277; bộ quy trình dòng 342 và 370-395; góp ý lập trình v2 dòng 82. FR-017 đến FR-022 là quyết định được uỷ quyền ngày 24/12/2026 (FR-023 và FR-023b theo ngày ghi tại mục đó), ở những chỗ NICON chưa nêu (loại hồ sơ, tên tệp, phiên bản, ngôn ngữ, chân trang, khóa không thành công khi lỗi PDF). Đã loại: xuất sau khi khóa bằng hàng đợi riêng (cần lưu ảnh chụp nội dung và thêm bảng), chỉ xuất khi người dùng bấm (không đạt PRD), ghi đè bản cũ (mất dấu vết).

Quyền thư mục Drive (issue #744). "Quyền do hệ thống cấp" là quyền trên Drive do chính hệ thống tạo và ghi lại. "Thành viên toàn dự án" là thành viên đội dự án không bị giới hạn vào một hồ sơ thiết kế. "Vòng đối chiếu" là việc so quyền cần có với quyền đã cấp cho mọi Dự án, bắt đầu mỗi 5 phút khi đồng bộ Drive đang bật. "Lượt đối chiếu" là một đoạn của vòng, xử lý được đến đâu trong quỹ thời gian thì làm đến đó (FR-032).

- **FR-025** (Implemented): Người được xét là quản lý dự án ghi trên Dự án và thành viên toàn dự án đang hiệu lực (đã đến ngày bắt đầu, chưa kết thúc, tài khoản đang hoạt động). Người chỉ là người tạo dự án, người chỉ có quyền xem mọi dự án và thành viên chỉ thuộc hồ sơ thiết kế không được cấp; họ xem qua hệ thống.
- **FR-026** (Implemented): Drive MUST NOT cho thấy nhiều hơn web. Quyền chỉ cấp trên thư mục danh mục, không cấp ở thư mục gốc Dự án hay thư mục trung gian. Một người chỉ được một thư mục khi:
  1. mở được Tài liệu dự án trên web (quyền xem Dự án), kể cả quản lý dự án, và có quyền xem danh mục của thư mục đó và của mọi danh mục nằm trong nó theo cấu hình (quản lý dự án, và người tạo dự án khi họ cũng là thành viên, được xét như trên web, FR-010);
  2. đọc được trên web, theo luật của FR-010 và FR-022, mọi tài liệu của các danh mục đó, kể cả tài liệu đã xóa trên web, vì tệp có thể còn trên Drive (FR-007); tài liệu thiết kế đã xóa được coi là đọc được với người mở được mọi hồ sơ thiết kế của Dự án, vì hồ sơ gốc có thể không còn;
  3. thư mục không chứa thư mục con nào ngoài thư mục danh mục hiện hành nằm trong nó (thư mục cũ sau khi đổi đường dẫn, hoặc thư mục tạo tay, làm thư mục không được cấp và hiện trong danh sách cần xử lý).

  Danh sách và đường tải tệp trên web kiểm quyền bộ môn cho từng hồ sơ thiết kế. Để đọc tệp đã xóa khi hồ sơ nguồn không còn, người xem cần quyền xem toàn bộ từng hồ sơ thiết kế của Dự án. Điều kiện tính theo mã quyền, MUST NOT theo vai trò hay phòng ban.
- **FR-027** (Implemented): Hệ thống MUST chỉ cấp cho email cá nhân thuộc tên miền công ty trong Cài đặt và MUST NOT để Google gửi thư mời. Nếu Drive trả về quyền của một nhóm Google, hệ thống thu hồi ngay theo mã quyền, báo lỗi và chỉ coi là đã gỡ khi Drive không còn liệt kê mã đó như quyền cấp trực tiếp (quyền chỉ còn kế thừa là của người khác đặt, giữ nguyên theo FR-029). Hệ thống giữ địa chỉ bị từ chối khi tắt công tắc hoặc khi người dùng tạm mất điều kiện, và bỏ ghi nhận đó ở lượt đối chiếu sau khi người dùng đổi email hoặc bị xóa vĩnh viễn. Khi còn ghi nhận, địa chỉ bị chặn ở mọi thư mục. Dòng này không có nút Thử lại. Khi người dùng đổi sang email cá nhân đủ điều kiện, hệ thống cấp ở lượt kế tiếp. Người đủ điều kiện mà không cấp được MUST hiện trong danh sách cần xử lý kèm lý do.
- **FR-028** (Implemented): Khi thành viên, quản lý dự án, vai trò, quyền, email, trạng thái tài khoản, tên miền công ty, hồ sơ thiết kế, đường dẫn thư mục hoặc tài liệu trong thư mục thay đổi, hệ thống MUST cập nhật quyền ở lượt đối chiếu kế tiếp, thu hồi trước, cấp sau. Trước khi đẩy hoặc chuyển một tệp vào thư mục, hệ thống MUST thu hồi quyền của người không đọc được tệp đó, và quyền của địa chỉ không còn hợp lệ (tài khoản đã khóa, email đã đổi hoặc ngoài tên miền công ty), trên thư mục đích và các thư mục cha thực tế do Drive trả về, kể cả thư mục cha từng gắn với một danh mục. Tệp chờ và thao tác phân loại bị từ chối nếu chưa thu hồi được quyền, chưa xác minh được đường dẫn đến thư mục gốc, hoặc đường dẫn đi qua thư mục của Dự án khác. Hai trường hợp sau có thông báo riêng, nêu việc đưa thư mục về đúng chỗ, và Admin được báo tối đa một lần trong 24 giờ cho mỗi Dự án. Khi công tắc tắt và không còn quyền nào do hệ thống cấp chưa thu hồi, hệ thống không kiểm quyền và đường dẫn trước khi đẩy hoặc chuyển tệp. Quyền cấp tay, kế thừa hoặc đã bị đổi vai trò không giữ tệp lại; chúng hiện trong danh sách cần xử lý khi người đó không còn đủ điều kiện. Lệnh cấp chưa rõ kết quả của người không còn đủ điều kiện, trong khi thư mục có quyền Người xem không rõ của ai (Drive có thể ghi dưới địa chỉ khác của tài khoản đó), thì bản ghi giữ chờ thu hồi, tệp chờ, và Admin được báo để kiểm tra trên Drive. Chỉ một bản ghi khác có cùng mã quyền mới xác nhận được quyền chưa rõ thuộc về ai. Thư mục còn gắn với Dự án mà tài khoản đang kết nối không mở được thì bản ghi giữ chờ thu hồi, nêu lý do và báo Admin. Ngoại lệ: thư mục mà tài khoản đang kết nối không mở được và không còn gắn với Dự án (thư mục gốc cũ, hoặc Dự án đã xóa nhưng thư mục được giữ trên Drive) thì bản ghi được đóng, ghi nhật ký và báo Admin gỡ tay. Chỉ không báo khi chính hệ thống đã xóa thư mục đó trên Drive và Drive tìm thấy thư mục lúc xóa; lệnh xóa mà Drive trả "không tìm thấy" không được coi là bằng chứng. Tắt công tắc, thư mục không còn gắn với Dự án, xóa vĩnh viễn Dự án hoặc người dùng đều MUST thu hồi quyền liên quan; bản ghi quyền còn đến khi Drive đã gỡ, và màn xem trước khi xóa MUST nêu các quyền này.
- **FR-029** (Implemented): Hệ thống MUST chỉ thu hồi quyền do hệ thống cấp, bằng tài khoản đang kết nối. Quyền thừa kế, quyền cấp tay và quyền đã bị đổi vai trò trên Drive MUST được giữ nguyên. Khi xác nhận thu hồi hoặc kiểm tra lại, hệ thống đối chiếu mã quyền đã lưu kể cả khi Drive liệt kê quyền dưới email khác hoặc chỉ còn quyền thừa kế (quyền nhóm xử lý theo FR-027). Khi người không còn đủ điều kiện vẫn mở được thư mục, hệ thống MUST ghi "Quyền còn hiệu lực" và báo Admin tối đa một lần trong 24 giờ.
- **FR-030** (Implemented): Lỗi cấp và thu hồi theo ba loại và thời gian chờ ở FR-006 (chỉ lỗi riêng của lần cấp mới dừng sau 3 lần); lệnh thu hồi MUST thử lại đến khi xong. Hệ thống MUST ghi nhận quyền trước khi gọi Drive, chỉ nhận một quyền có sẵn là của mình khi lần cấp trước không rõ kết quả, và chạy lại MUST NOT tạo quyền trùng. Trước lần cấp đầu, hệ thống MUST ghi lại các quyền đang có trên thư mục và không bao giờ nhận một quyền trong số đó là của mình. Thư mục không liệt kê được thì thử lại sau 1 phút (lỗi tạm thời) hoặc 5 phút (lỗi khác). Nếu lệnh cấp đã hết 3 lượt thử, hệ thống ghi lý do không liệt kê được thư mục và chờ Admin bấm Thử lại. Mỗi lần cấp, thu hồi, lỗi hoặc chuyển sang "Quyền còn hiệu lực" MUST ghi nhật ký.
- **FR-031** (Implemented): Công tắc và danh sách "Quyền thư mục cần xử lý" (Dự án, người, thư mục, lý do, việc cần làm, Thử lại) nằm ở Cài đặt, Google Drive. Xem cần quyền xem cài đặt hệ thống; bật, tắt và thử lại cần quyền quản lý cài đặt hệ thống. Khi công tắc tắt hoặc Drive không dùng được, danh sách MUST nêu cả các quyền do hệ thống cấp chưa thu hồi. Khi Drive không dùng được, dòng cấp bị từ chối không hiển thị (không có quyền nào để thu hồi và không thử lại được) và không dòng nào có nút Thử lại. Mỗi lần bật hoặc tắt công tắc MUST ghi nhật ký. Màn hình MUST nói rõ tắt đồng bộ, ngắt kết nối hoặc đổi tài khoản Drive làm quyền đã cấp không thu hồi được cho tới khi nối lại, và nên tắt công tắc trước.
- **FR-032** (Implemented): Mỗi lượt đối chiếu MUST xử lý từng Dự án một trong quỹ khoảng 1 phút. Lượt sau làm tiếp phần còn dở, kể cả các lần thử lại ở Dự án đã đi qua. Dòng quá hạn đánh thức lượt kế tiếp. Cấp mới, cấp lại và các lần kiểm tra đến hạn tính vào quỹ. Thu hồi quyền đã biết đến hạn, kể cả gỡ quyền nhóm, chạy hết dù quá quỹ. Lệnh cấp chưa rõ kết quả của người đã rời đội chỉ được kiểm tra khi đến hạn và còn quỹ. Lượt thử lại ưu tiên việc chờ lâu nhất. Mỗi vòng MUST xử lý thu hồi trên mọi Dự án trước khi cấp mới. Hệ thống kiểm tra lại các lượt thu hồi đã đến hạn trước khi cấp và nhường lượt khi đến hạn thu hồi tiếp theo. Vòng thu hồi mới MUST bắt đầu sau 5 phút dù vòng cấp trước còn dở. Đối chiếu chạy song song với việc đẩy tệp. Bước kiểm quyền và chuyển tệp dùng cùng khóa theo Dự án với lượt đối chiếu, rồi nhả khóa trước khi truyền nội dung tệp. Một Dự án gặp lỗi MUST NOT chặn các Dự án còn lại.

FR-014 và FR-025 đến FR-031 dựa trên PRD v2 mục 7 (quyền theo đội dự án và vai trò, `07_TaiChinh` chỉ Kế toán, PM, BGĐ, rời dự án mất quyền), Góp ý v2 N-12 và bộ quy trình, bước nghỉ việc (khóa quyền Drive). Phần NICON chưa nêu là quyết định được ủy quyền ngày 27/12/2026 và đã chốt 28/12/2026 theo ủy quyền: chỉ cấp quyền Người xem; công tắc mặc định tắt; thành viên chỉ thuộc hồ sơ thiết kế, người tạo dự án và người chỉ có quyền xem mọi dự án không được cấp; điều kiện xét theo mọi tài liệu của thư mục; BGĐ xem toàn bộ bằng cách được thêm làm thành viên Shared Drive với vai trò Người xem, và được gỡ tay khi nghỉ việc. Đã loại: nhóm Google cho từng thư mục của từng Dự án (cần Admin SDK và thêm phạm vi OAuth), chỉ dùng thành viên Shared Drive (không phân được quyền theo thư mục), cấp ở thư mục gốc Dự án (lộ hợp đồng và tài chính).

### Key Entities

- **ProjectDocument**: tệp thuộc dự án, danh mục, nguồn (tải trực tiếp, phân hệ, nhập từ Drive), trạng thái đồng bộ, liên kết Drive, người tải.
- **ProjectDocumentCategory**: loại hồ sơ, một thư mục Drive, quyền xem tương ứng.
- **Drive connection and settings**: OAuth client, thư mục gốc, định danh triển khai, đường dẫn, công tắc, chu kỳ kiểm tra.
- **Upload session**: phiên tải theo từng phần, hết hạn sau 24 giờ.
- **Drive sync job**: hàng đợi đồng bộ, thử lại, kết quả.

## Success Criteria

### Measurable Outcomes

- **SC-001**: 0 tệp tải lên bị mất khi Drive ngắt kết nối. Tệp ở Pending đến khi nối lại.
- **SC-002**: 0 lần kiểm tra định kỳ gỡ hồ sơ hoặc sửa Drive.
- **SC-003**: Chọn lại đúng tệp đã lưu xong sau lỗi mạng trả đúng tài liệu cũ, 0 bản trùng.
- **SC-004**: Mọi tệp Failed hoặc không tìm thấy có thông báo cho Admin trong vòng 24 giờ.
- **SC-005**: 0 tài liệu Tài chính hiện với thành viên dự án thiếu quyền xem thanh toán.
- **SC-006** (Target, chưa đo tải): Khi đồng bộ Drive đang bật và kết nối, quyền do hệ thống cấp (chưa bị sửa tay) của người vừa rời dự án được thu hồi trong 10 phút, với quy mô tới 100 Dự án và 200 người.
- **SC-007** (Implemented): 0 quyền không do hệ thống cấp bị hệ thống gỡ.

## Assumptions

- Quản trị viên được ủy quyền chịu trách nhiệm chuyển ứng dụng OAuth sang In production hoặc dùng loại Internal để tránh hết hạn mã sau 7 ngày.
- Cây thư mục mặc định theo `docs/user_guide.md` mục 3.7.2: `01_CoHoi_BaoGia`, `01_CoHoi_BaoGia/01_KhaoSat`, `02_HopDong`, `03_ThietKe/01_Concept`, `03_ThietKe/02_CoSo`, `03_ThietKe/03_ChiTiet_IFC`, `03_ThietKe/04_ShopDrawing`, `04_PhapLy`, `05_ThiCong/01_ChuanBi`, `05_ThiCong/02_NhatKy_BaoCao`, `05_ThiCong/03_ChatLuong_NghiemThu`, `05_ThiCong/04_ATLD_HSE`, `05_ThiCong/05_QS_KhoiLuong`, `06_CungUng`, `07_TaiChinh`, `08_BanGiao_BaoHanh`.
- Cây 8 thư mục trên khớp PRD v2 mục 7 (`docs/Nicon/MoMs/2026-11-19/`). Tên `04_Thi_cong_Nghiem_thu` trong hiến pháp và `docs/user_guide.md` mục 3.4.0 là tên cũ, đã lỗi thời; cần sửa hai văn bản đó trong PR riêng.
- Quyết định 31/10/2026 của anh Nguyên: xóa trên web không xóa trên Drive; cấu hình chọn đồng bộ xóa một chiều hoặc hai chiều. Hành vi này đã giao ở FR-007 (hai công tắc hướng xóa, mặc định xóa trên web không xóa trên Drive).
- Chuyển đổi cây thư mục ngày 2026-11-26 bỏ binding cũ mà không di chuyển tệp vì chưa có dữ liệu sản xuất (hiến pháp).
- Tệp công việc (`001-projects`) lưu trên máy chủ, không vào danh mục Drive.
- Cấp quyền thư mục (FR-014) cần tài khoản kết nối được phép chia sẻ thư mục (trên Shared Drive là Người quản lý, hoặc Người quản lý nội dung khi Shared Drive cho phép), và Shared Drive không giới hạn chỉ thành viên. Email được cấp phải là tài khoản Google. Nếu không, lỗi hiện trong danh sách cần xử lý.
- Rủi ro còn lại của FR-014: người xem tải được tệp thẳng từ Drive, ngoài nhật ký của hệ thống; quyền có qua nhóm Google không quy về từng người được; khi Drive ngắt thì chưa thu hồi được; tệp thả thẳng vào thư mục xem được trước khi được phân loại; tệp đã xóa trên web mà còn trên Drive vẫn nằm trong thư mục, và người được cấp thư mục (đọc được loại tài liệu đó) vẫn thấy; quyền hệ thống bị gỡ tay trên Drive không được cấp lại cho tới khi tắt rồi bật công tắc; nếu ai đó gỡ quyền hệ thống cấp rồi cấp tay lại cho cùng người với vai trò Người xem, hệ thống không phân biệt được và sẽ thu hồi; Drive có thể trả về địa chỉ chính của tài khoản thay cho bí danh, việc này cần thử trên Shared Drive thật; người dùng tự đổi email sang một địa chỉ công ty khác thì quyền đi theo địa chỉ đó. Khóa theo Dự án chỉ dùng trong một tiến trình. Drive có thể đổi cây thư mục hoặc quyền sau khi hệ thống kiểm tra và trong lúc truyền tệp.

## Yêu cầu khách hàng chưa giao (Target)

Nguồn: PRD v2 mục 7 (`docs/Nicon/MoMs/2026-11-19/PRD_v2_NICON_Management_System.md`).

- **Target**: Bản PDF dùng bố cục biểu mẫu ISO (FR-024, issue #754).
- **Target**: Xem trước trong ứng dụng tệp PDF, ảnh và Office.
- **Target**: Thư mục dùng chung ngoài dự án.

## Liên kết

- Module liên quan: `001-projects` (tài liệu dự án, đổi mã), `002-crm-sales` (khảo sát, báo giá, hợp đồng), `003-design`, `004-permits`, `005-construction`, `006-procurement-boq` (RFQ), `010-platform` (cài đặt, thông báo, nhật ký).
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 18.3.
