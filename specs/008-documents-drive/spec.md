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
| Chia sẻ nhóm trên Drive đồng bộ theo quyền hệ thống | Target | Chưa đồng bộ |
| Di chuyển tệp khi đổi cấu trúc thư mục khi đã có dữ liệu sản xuất | Open decision | Cần di chuyển có duyệt và hoàn tác được |
| Tên thư mục chất lượng thi công | Implemented | `05_ThiCong/03_ChatLuong_NghiemThu`, khớp PRD v2 mục 7 |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ User Story 2 đến 4. Khi hành vi đổi, sửa sơ đồ cùng PR.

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
7. **Given** tệp lớn hơn 8 MB, **When** mất mạng giữa chừng, **Then** hệ thống tự gửi lại phần đang dở. Chọn lại đúng tệp trong 24 giờ thì gửi tiếp phần còn thiếu. Tệp đã lưu xong thì trả đúng tài liệu đã lưu, không tạo bản trùng.
8. **Given** tệp thuộc Báo giá, Hợp đồng, Khảo sát, Thiết kế, Giấy phép, Nghiệm thu, Hoàn công, Bàn giao, **When** xóa ở Tài liệu dự án, **Then** server từ chối. Phải xóa hoặc thay ở màn hình gốc.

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
- **FR-010** (Implemented): Tải xuống MUST luôn qua hệ thống để kiểm quyền. Quyền đọc MUST theo phân hệ hoặc danh mục. Tài liệu `02_HopDong` và `07_TaiChinh` MUST cần quyền xem thanh toán, trừ PM, người tạo dự án và người có quyền xem tất cả (PRD v2 mục 7).
- **FR-011** (Implemented): Tải tệp lớn hơn 8 MB MUST gửi từng phần, tiếp tục được trong 24 giờ, và MUST NOT tạo bản trùng khi tệp đã lưu xong.
- **FR-012** (Implemented): Mọi lần đổi trạng thái đồng bộ MUST ghi nhật ký. Admin MUST nhận cảnh báo ngừng đồng bộ và cảnh báo tệp mất hoặc hỏng, mỗi loại tối đa một lần trong 24 giờ.
- **FR-013** (Implemented): Đổi mã dự án MUST đổi tên thư mục Drive qua hàng đợi chạy lại được, không tạo thư mục mới (xem `001-projects`).
- **FR-014** (Target): Hệ thống SHOULD đồng bộ chia sẻ nhóm trên Drive theo quyền của hệ thống.
- **FR-015** (Open decision): Khi khách hàng dùng Drive ở sản xuất, đổi cấu trúc cây MUST theo di chuyển có duyệt, hoàn tác được, kiểm chứng tệp cũ (hiến pháp). Chủ sở hữu quyết định: chủ sản phẩm.
- **FR-016** (Implemented): Mọi nơi liệt kê tệp đồng bộ lên Drive (tài liệu dự án, bằng chứng hồ sơ QA/QC, hồ sơ ý tưởng thiết kế) MUST dùng chung một bộ nút (`SyncedFileActions`): xem trước, tải xuống, mở Drive, kiểm tra lại, gửi lại, giữ cả hai và xóa. Nút xóa chỉ hiện với tệp tải lên tay hoặc nhập từ Drive; tệp thuộc bản ghi khác hiện giải thích "xóa tại bản ghi đó" và máy chủ vẫn từ chối xóa ở đây. Máy chủ là nơi quyết định quyền, giao diện chỉ ẩn nút. Tệp do bản ghi khác sở hữu (nghiệm thu, hồ sơ hoàn công, biên bản bàn giao, tài liệu và phụ lục hợp đồng, bản vẽ thiết kế cơ sở và thi công, giấy phép, tài liệu báo giá, tệp khiếu nại, ảnh khảo sát) MUST hiện trạng thái đồng bộ, liên kết Drive, Kiểm tra lại và Gửi lại ngay trên dòng tệp của bản ghi đó (`OwnedFileDriveActions`). Máy chủ trả `managedPath` của tệp đó trong danh sách tài liệu dự án để màn hình của bản ghi khớp đúng tệp; tệp tải lên không có `managedPath`. Người không có quyền xem danh sách tài liệu dự án thì không thấy trạng thái này.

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

## Assumptions

- Quản trị viên được ủy quyền chịu trách nhiệm chuyển ứng dụng OAuth sang In production hoặc dùng loại Internal để tránh hết hạn mã sau 7 ngày.
- Cây thư mục mặc định theo `docs/user_guide.md` mục 3.7.2: `01_CoHoi_BaoGia`, `01_CoHoi_BaoGia/01_KhaoSat`, `02_HopDong`, `03_ThietKe/01_Concept`, `03_ThietKe/02_CoSo`, `03_ThietKe/03_ChiTiet_IFC`, `03_ThietKe/04_ShopDrawing`, `04_PhapLy`, `05_ThiCong/01_ChuanBi`, `05_ThiCong/02_NhatKy_BaoCao`, `05_ThiCong/03_ChatLuong_NghiemThu`, `05_ThiCong/04_ATLD_HSE`, `05_ThiCong/05_QS_KhoiLuong`, `06_CungUng`, `07_TaiChinh`, `08_BanGiao_BaoHanh`.
- Cây 8 thư mục trên khớp PRD v2 mục 7 (`docs/Nicon/MoMs/2026-11-19/`). Tên `04_Thi_cong_Nghiem_thu` trong hiến pháp và `docs/user_guide.md` mục 3.4.0 là tên cũ, đã lỗi thời; cần sửa hai văn bản đó trong PR riêng.
- Quyết định 31/10/2026 của anh Nguyên: xóa trên web không xóa trên Drive; cấu hình chọn đồng bộ xóa một chiều hoặc hai chiều. Hành vi này đã giao ở FR-007 (hai công tắc hướng xóa, mặc định xóa trên web không xóa trên Drive).
- Chuyển đổi cây thư mục ngày 2026-11-26 bỏ binding cũ mà không di chuyển tệp vì chưa có dữ liệu sản xuất (hiến pháp).
- Tệp công việc (`001-projects`) lưu trên máy chủ, không vào danh mục Drive.

## Yêu cầu khách hàng chưa giao (Target)

Nguồn: PRD v2 mục 7 (`docs/Nicon/MoMs/2026-11-19/PRD_v2_NICON_Management_System.md`).

- **Target**: Biên bản và phiếu đã khóa tự xuất PDF vào đúng thư mục.
- **Target**: Xem trước trong ứng dụng tệp PDF, ảnh và Office.
- **Target**: Thư mục dùng chung ngoài dự án.

## Liên kết

- Module liên quan: `001-projects` (tài liệu dự án, đổi mã), `002-crm-sales` (khảo sát, báo giá, hợp đồng), `003-design`, `004-permits`, `005-construction`, `006-procurement-boq` (RFQ), `010-platform` (cài đặt, thông báo, nhật ký).
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 18.3.
