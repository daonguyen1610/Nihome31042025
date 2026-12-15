# Module Specification: Nền tảng dùng chung

**Module**: 010-platform (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-15

**Nguồn**: `docs/user_guide.md` mục 3.9, 4 đến 13; `docs/application_developer.md` mục 2 đến 7, 15, 16

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Xác thực và phiên, vai trò và phân quyền, nhóm phòng ban, luồng duyệt cấu hình được, thông báo, đa ngôn ngữ (Việt, Anh, Trung, Nhật), mẫu email, cài đặt hệ thống, tải tệp, nhật ký thao tác, xóa vĩnh viễn aggregate, xóa mềm và khôi phục (Target), website công khai và quản lý nội dung, tuyển dụng, liên hệ, dữ liệu chuẩn. Các module nghiệp vụ `001` đến `009` dùng các dịch vụ này.

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Đăng nhập, OTP, quên mật khẩu (tài khoản do Quản trị viên tạo) | Implemented | Không có đăng ký tự do |
| Vai trò hệ thống, 17 mã vai trò nghiệp vụ, `DEPT_HEAD` theo phòng | Partial | Khớp 16 vai trò PRD v2 mục 4; vai trò `USER` chưa bỏ |
| Quản lý vai trò, ma trận quyền, xuất Excel | Implemented | |
| Nhóm phòng ban (6 nhóm có sẵn) | Implemented | Cung ứng là nhóm riêng, Pháp lý thuộc nhóm Thi công (câu 5) |
| Luồng duyệt cấu hình được, tối đa 3 bước | Implemented | Trình dựng kéo thả là Target |
| Thông báo trong ứng dụng | Implemented | |
| Đa ngôn ngữ và Dịch nội dung | Implemented | |
| Mẫu email, xem trước, gửi duyệt có xem trước | Implemented | |
| Cài đặt hệ thống (`site_settings`) | Implemented | |
| Tải tệp, tải theo từng phần | Implemented | |
| Xóa vĩnh viễn aggregate | Implemented | |
| Xóa mềm, lưu trữ, khôi phục, thời hạn lưu bản xóa mềm trong cài đặt chung | Target | Nicon cập nhật trong issue #615 (mục 1 và 2) và lần chạy thử issue #658 (H5); xem FR-025 đến FR-032 |
| Nhật ký thao tác | Partial | Chưa ghi mọi lượt tải tệp |
| Dữ liệu chuẩn | Partial | Chưa phủ mọi danh mục |
| Website công khai và quản lý nội dung | Implemented | |
| Tuyển dụng, liên hệ | Implemented | |
| Ma trận duyệt thống nhất, trình dựng luồng duyệt | Target | |
| Tìm kiếm toàn hệ thống, bộ lọc lưu sẵn, mẫu theo dự án | Target | |
| Phạm vi quy ước mã dự án, ủy quyền phát hành điện tử, thời hạn lưu | Open decision | Q-05, mục 18 của quyết định mở |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ User Story 1 đến 6. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Máy chủ kiểm tra mọi yêu cầu

```mermaid
flowchart TD
  A["Yêu cầu API"] --> B{"Server kiểm tra đủ: quyền của vai trò, tư cách thành viên dự án, trạng thái bản ghi, người lập khi quy trình cần kiểm soát chéo"}
  B -->|"Thiếu một điều kiện"| X["Từ chối"]
  B -->|"Đủ"| F["Thực hiện thao tác"]
```

Spec không quy định thứ tự giữa các kiểm tra. Giao diện ẩn nút không thay các kiểm tra này. Quyền xem toàn bộ không có nghĩa được sửa toàn bộ.

### Đăng nhập và quên mật khẩu

```mermaid
flowchart LR
  A["Quản trị viên tạo tài khoản"] --> B["Đăng nhập bằng số điện thoại hoặc email"]
  B -->|"10 lần sai từ cùng mạng"| C["Khóa tài khoản từ mạng đó tối đa 15 phút"]
  B -->|"Đúng"| D["Mã truy cập 7 ngày, mã làm mới 30 ngày"]
  B -->|"Quên mật khẩu"| E["OTP qua email: sai tối đa 5 lần, xin tối đa 5 mã mỗi giờ"]
  E --> F["Đặt lại mật khẩu: phiên cũ không gia hạn được"]
```

### Luồng duyệt cấu hình được

```mermaid
flowchart TD
  A["ADMIN cấu hình luồng cho một nghiệp vụ: tối đa 3 bước, một luồng mỗi nghiệp vụ"] --> B["Người gửi chọn người duyệt cho từng bước"]
  B --> C["Hồ sơ giữ chuỗi duyệt lúc gửi"]
  C --> D["Bước 1"]
  D --> F["Bước 2"]
  F --> G["Bước 3"]
  G --> H["Duyệt xong"]
  A -.->|"Sửa luồng chỉ áp dụng cho lần gửi sau"| B
```

Bước của `DEPT_HEAD` chọn kèm phòng và chỉ trưởng phòng đó duyệt. Luồng Gói thầu mỗi bước chỉ một người duyệt. Việc trả lại hồ sơ đi đâu tùy từng nghiệp vụ, xem spec của nghiệp vụ đó.

### Email có xem trước

```mermaid
flowchart LR
  A["Gửi duyệt"] --> B["Hộp xem trước: To, CC, tiêu đề, nội dung thật"]
  B -->|"Đổi hồ sơ, mẫu hoặc người nhận"| B
  B --> C["Xác nhận: email xếp hàng, giữ nguyên nội dung đã xác nhận"]
  C --> D["Gửi SMTP"]
  D --> E["Trạng thái hiện ở màn hình theo dõi, không tự gửi lại"]
```

### Xóa vĩnh viễn aggregate

```mermaid
flowchart TD
  A["GET deletion-impact: phân loại Xóa, Gỡ liên kết hoặc Chặn"] --> B{"Còn mục Chặn hoặc còn dọn tệp chờ?"}
  B -->|"Còn"| C["Server từ chối"]
  B -->|"Không"| D["DELETE kèm mã gõ đúng và token kế hoạch"]
  D --> E{"Kế hoạch tính lại trong giao dịch có đổi?"}
  E -->|"Đổi, hoặc mã sai"| F["409 Conflict, trạng thái không đổi"]
  E -->|"Không đổi"| G["Một giao dịch: xóa bản ghi sở hữu, gỡ liên kết bản ghi độc lập"]
  G --> H["Nhật ký thao tác vẫn giữ"]
```

### Vòng đời xóa mềm và khôi phục (Target, chưa giao)

Người dùng yêu cầu vẽ vòng đời này trước khi giao. Sơ đồ chỉ gồm điều Nicon đã xác nhận trong issue #615; điều chưa chốt nằm ở phần chữ bên dưới.

```mermaid
stateDiagram-v2
  state "Hoạt động" as active
  state "Đã xóa mềm" as softdeleted
  state "Đã khôi phục" as restored
  state "Đã xóa cứng" as harddeleted
  [*] --> active
  active --> softdeleted: Xóa kèm lý do
  softdeleted --> restored: Khôi phục
  restored --> softdeleted: Xóa kèm lý do
  active --> harddeleted: Xóa cứng, xác nhận như xóa vĩnh viễn
  restored --> harddeleted: Xóa cứng, xác nhận như xóa vĩnh viễn
  softdeleted --> harddeleted: Xóa cứng, xác nhận như xóa vĩnh viễn
  harddeleted --> [*]
```

Bản Đã khôi phục dùng được như bản Hoạt động và giữ lịch sử xóa và khôi phục. Hết thời hạn lưu thì khóa Khôi phục và chờ xóa cứng (FR-027). Xóa mềm hợp đồng đã ký không đổi trạng thái các bản ghi liên quan (FR-029).

## User Scenarios & Testing

### User Story 1 - Đăng nhập an toàn và phiên (Priority: P1)

Nhân viên đăng nhập bằng số điện thoại hoặc email. Quản trị viên tạo tài khoản. Quên mật khẩu dùng mã OTP gửi email.

**Why this priority**: mọi tính năng cần danh tính đã xác thực.

**Independent Test**: đăng nhập đúng, sai 10 lần, quên mật khẩu với mã sai 5 lần, xin mã 6 lần trong một giờ, đổi mật khẩu rồi kiểm tra phiên cũ.

**Acceptance Scenarios**:

1. **Given** trang đăng nhập, **Then** không có đăng ký tự do. Tài khoản do SUPER_ADMIN tạo ở Người dùng.
2. **Given** 10 lần sai mật khẩu cho một tài khoản từ cùng một mạng, **Then** khóa đăng nhập tài khoản đó từ mạng này tối đa 15 phút.
3. **Given** mã OTP, **Then** mỗi mã nhập sai tối đa 5 lần, mỗi giờ xin tối đa 5 mã.
4. **Given** đổi hoặc đặt lại mật khẩu, **Then** phiên trên các thiết bị không gia hạn được và hết hạn trong tối đa 7 ngày.
5. **Given** mã truy cập 7 ngày và mã làm mới 30 ngày, **Then** phiên tự gia hạn trong thời gian đó.
6. **Given** tắt OTP, **Then** chỉ có trên môi trường phát triển.

---

### User Story 2 - Vai trò và phân quyền kiểm tra ở máy chủ (Priority: P1)

Quyền gắn với vai trò. Máy chủ luôn kiểm tra lại, kể cả khi giao diện ẩn nút.

**Why this priority**: bảo vệ dữ liệu và quy trình theo hiến pháp Principle II.

**Independent Test**: gọi API trực tiếp bằng tài khoản thiếu quyền, thiếu thành viên dự án, sai trạng thái, là người lập.

**Acceptance Scenarios**:

1. **Given** người dùng thiếu quyền, thiếu tư cách thành viên dự án, sai trạng thái bản ghi hoặc là người lập khi quy trình cần kiểm soát chéo, **When** gọi API, **Then** server từ chối, không dựa vào giao diện.
2. **Given** quyền xem toàn bộ, **Then** không có nghĩa được sửa toàn bộ.
3. **Given** quyền trên một phân hệ, **Then** không mở rộng sang phân hệ khác (xem hợp đồng không có nghĩa xem Lead nguồn).
4. **Given** bốn quyền xem cả phân hệ (Tài chính, Pháp lý, Mua hàng, Thi công), **Then** cho xem mọi trang phân hệ nhưng không cho tạo, sửa, duyệt, phạm vi dự án giữ như quyền xem từng mục.
5. **Given** SUPER_ADMIN, **Then** tối đa 2 người đang hoạt động, không tự đổi vai trò, tự khóa mình hay gỡ SUPER_ADMIN đang hoạt động cuối cùng. ADMIN không tạo, sửa, khóa người dùng.
6. **Given** vai trò `DEPT_HEAD`, **When** tạo hoặc sửa tài khoản thiếu Phòng, **Then** server từ chối. Đổi phòng thì người đó phải đăng nhập lại.
7. **Given** không ai cấp được quyền mình không có, **Then** server từ chối cấp vượt.
8. **Given** mỗi người dùng, **Then** đúng một vai trò.

---

### User Story 3 - Luồng duyệt cấu hình được (Priority: P1)

Quản trị viên cấu hình chuỗi duyệt tối đa 3 bước cho từng nghiệp vụ. Người gửi chọn người duyệt cho từng bước.

**Why this priority**: hiến pháp Principle III, giá trị ADMIN cấu hình không đặt cứng.

**Independent Test**: tạo luồng 4 bước, luồng thiếu quyền, tắt luồng, sửa luồng khi báo giá đang chờ.

**Acceptance Scenarios**:

1. **Given** luồng đã có 3 bước duyệt (người lập không tính là bước), **When** thêm bước, **Then** nút bị khóa và nêu lý do. Luồng cũ có hơn 3 bước chạy tiếp, nhưng khi sửa phải đưa về tối đa 3 bước.
2. **Given** mỗi nghiệp vụ, **Then** chỉ có một luồng.
3. **Given** luồng Duyệt báo giá, **When** vai trò ở bước không dùng hoặc thiếu quyền Xem báo giá hay Duyệt báo giá, **Then** không lưu được và hệ thống liệt kê một lần mọi bước cần sửa. Luồng đang tắt vẫn lưu được.
4. **Given** sửa luồng, **Then** chỉ áp dụng cho lần gửi duyệt sau. Hồ sơ đang chờ giữ chuỗi lúc gửi.
5. **Given** luồng Gói thầu, duyệt chuyển bước, **Then** mỗi bước chỉ một người duyệt.
6. **Given** bước của `DEPT_HEAD`, **Then** chọn kèm phòng và chỉ trưởng của phòng đó duyệt.
7. **Given** thời hạn xử lý tính bằng giờ, **Then** lưu theo giờ.

---

### User Story 4 - Thông báo và email có xem trước (Priority: P1)

Hệ thống gửi thông báo trong ứng dụng và email. Mọi email có tiêu đề và nội dung sửa được, có xem trước nội dung thật trước khi gửi.

**Why this priority**: hiến pháp (Emails) và người dùng cần biết việc đang chờ mình.

**Independent Test**: sửa mẫu email, xem trước, gửi, kiểm tra nội dung đã xếp hàng không đổi, thử HTML nguy hiểm.

**Acceptance Scenarios**:

1. **Given** mẫu email, **Then** chỉ chấp nhận HTML cơ bản và style nội dòng an toàn. Script và thuộc tính sự kiện bị từ chối. Giá trị biến mã hóa HTML trước khi chèn.
2. **Given** mẫu Báo giá thiếu `{{quoteLines}}` hoặc `{{grandTotal}}`, hoặc mẫu Email duyệt Báo giá thiếu mã báo giá hoặc liên kết `{{quoteUrl}}`, **Then** server từ chối.
3. **Given** gửi duyệt, **Then** hộp xem trước hiện To, CC, tiêu đề và nội dung thật. Đổi hồ sơ, mẫu hoặc người nhận phải xem trước lại.
4. **Given** email đã xếp hàng, **Then** giữ nguyên nội dung đã xác nhận khi mẫu đổi sau.
5. **Given** CC, **Then** tối đa 20 địa chỉ, mỗi địa chỉ tối đa 150 ký tự, trùng thì loại.
6. **Given** SMTP đã nhận hoặc cần kiểm tra, **Then** trạng thái hiện trên màn hình theo dõi. Hệ thống không tự gửi lại để tránh trùng.
7. **Given** thông báo trong ứng dụng, **Then** có trung tâm thông báo, phân theo phân hệ, đánh dấu đã đọc, xóa, mở thẳng bản ghi.

---

### User Story 5 - Đa ngôn ngữ và nội dung dịch (Priority: P1)

Mọi chuỗi giao diện có Việt, Anh, Trung, Nhật. Nội dung người dùng quản lý dịch được mà không cần sửa mã.

**Why this priority**: hiến pháp Principle VI.

**Independent Test**: thêm khóa dịch, nhập hàng loạt, tạo mục có `NameVi` rồi kiểm tra các ngôn ngữ còn lại, đặt lại bản dịch.

**Acceptance Scenarios**:

1. **Given** màn hình quản lý của một loại nội dung, **Then** chỉ nhập tên tiếng Việt. Tên Anh, Trung, Nhật sửa ở Dịch nội dung.
2. **Given** sửa tên tiếng Việt, **Then** giữ bản dịch đã nhập và cập nhật các giá trị tạm chưa dịch.
3. **Given** trường có cấu trúc JSON, **Then** bản dịch giữ đúng khóa, kiểu, số phần tử và thứ tự như bản tiếng Việt.
4. **Given** quyền xem và quản lý dịch nội dung, **Then** xem để mở, quản lý để lưu hoặc đặt lại. Chữ giao diện dùng quyền riêng.
5. **Given** thực thể có `NameVi`, `Name`, `NameZh`, `NameJa`, **Then** mọi đường ghi (tạo, seed, migration, tự tạo kiểu cũ) điền đủ bốn ngôn ngữ, không dựa vào dự phòng khi đọc.

---

### User Story 6 - Xóa vĩnh viễn có xem trước ảnh hưởng (Priority: P1)

Xóa vĩnh viễn gốc nghiệp vụ là thao tác có kế hoạch: xem ảnh hưởng, gõ mã, server tính lại kế hoạch trong giao dịch.

**Why this priority**: hiến pháp Principle IV, không mất hay mồ côi dữ liệu.

**Independent Test**: xem ảnh hưởng, xóa với mã sai, kế hoạch cũ, bị chặn, đang có dọn tệp chờ, xóa thành công.

**Acceptance Scenarios**:

1. **Given** endpoint `GET .../{id}/deletion-impact`, **Then** phân loại mọi nhóm phụ thuộc, kể cả tệp và liên kết ngoài, là Xóa, Gỡ liên kết hoặc Chặn.
2. **Given** `DELETE` với mã gõ sai hoặc token kế hoạch cũ, **Then** trả `409 Conflict` hoặc từ chối, trạng thái không đổi.
3. **Given** còn mục Chặn hoặc còn dọn tệp chờ, **Then** server từ chối.
4. **Given** xóa thành công, **Then** một giao dịch xóa bản ghi sở hữu, gỡ liên kết bản ghi độc lập, giữ gốc không liên quan. Nhật ký thao tác vẫn giữ.
5. **Given** Khách hàng còn Cơ hội, Gói thầu, Hợp đồng, Dự án, hoặc Cơ hội còn Báo giá, **Then** bị chặn, hệ thống không xóa dây chuyền.

---

### User Story 7 - Website công khai, tuyển dụng, liên hệ (Priority: P3)

Khách truy cập xem website, nộp hồ sơ tuyển dụng, gửi liên hệ. Quản trị viên quản lý nội dung.

**Why this priority**: bộ mặt công khai của NICON, độc lập với nghiệp vụ.

**Independent Test**: xem trang theo ngôn ngữ, nộp CV, gửi liên hệ, trả lời liên hệ, đổi trạng thái hồ sơ.

**Acceptance Scenarios**:

1. **Given** vị trí tuyển dụng tắt, **Then** không hiện trên website. Quản trị viên thấy tất cả.
2. **Given** nộp hồ sơ không cần đăng nhập, **Then** cần họ tên, email, điện thoại, số năm kinh nghiệm và CV (PDF, Word, tối đa 20 MB). Chỉ người có quyền xem hồ sơ ứng tuyển mở được CV.
3. **Given** hồ sơ ứng tuyển, **Then** trạng thái `new`, `interview`, `hired`, `rejected`.
4. **Given** trả lời liên hệ, **Then** gửi email tới người liên hệ. Đánh dấu đã trả lời không gửi email.
5. **Given** mục nội dung, **Then** có slug duy nhất, sắp thứ tự, dịch được. Ảnh tối đa 5 MB, ảnh không còn dùng tự dọn định kỳ.
6. **Given** bộ lọc dự án ở trang chủ, **Then** giữ khi tải lại và chia sẻ đường dẫn.

---

### User Story 8 - Xóa mềm, lưu trữ và khôi phục hồ sơ (Priority: P1) (`Target`)

Hồ sơ nghiệp vụ, kể cả hồ sơ đã duyệt hoặc đã ký, vẫn có người được quyền xóa. Xóa thường là xóa mềm: hồ sơ được lưu trữ, hiện màu xám và khôi phục được. Muốn xóa thẳng thì xác nhận xóa cứng như hiện nay (nguồn: Nicon, issue #615, mục 1 và 2).

**Why this priority**: lần chạy thử issue #658 (H5) cho thấy hợp đồng đã ký, báo giá và cơ hội thắng chặn nhau khi xóa nên không dọn được dữ liệu. Nhân viên cũng cần chỗ lùi lại khi xóa nhầm (hiến pháp, Principle IV và V).

**Independent Test**: người giữ quyền xóa mềm một hợp đồng đã ký, thấy bản xám trong mục đã xóa, khôi phục về đúng trạng thái cũ, xóa mềm lần nữa, rồi xóa cứng bằng hộp xác nhận. Người không có quyền bị từ chối ở cả giao diện lẫn API.

**Acceptance Scenarios**:

1. **Given** hồ sơ thuộc phạm vi xóa mềm ở bất kỳ trạng thái nào (kể cả đã duyệt hoặc đã ký), **When** người giữ quyền xóa mềm chọn Xóa và nhập lý do, **Then** hồ sơ chuyển Đã xóa mềm, biến mất khỏi danh sách thường, ô chọn, tìm kiếm và báo cáo, mọi dữ liệu và tệp giữ nguyên.
2. **Given** hồ sơ Đã xóa mềm, **When** người giữ quyền xem mục đã xóa mở màn hình đó, **Then** thấy hồ sơ màu xám kèm người xóa, ngày xóa, lý do và ngày hết hạn lưu.
3. **Given** hồ sơ Đã xóa mềm, **When** người giữ quyền khôi phục bấm Khôi phục, **Then** hồ sơ về đúng trạng thái và dữ liệu trước khi xóa, mọi dữ liệu đã ẩn cùng nó hiện lại, lịch sử ghi lượt xóa và lượt khôi phục.
4. **Given** khôi phục sẽ trùng mã đang dùng hoặc cha của hồ sơ vẫn Đã xóa mềm, **Then** server từ chối và nói rõ hồ sơ nào đang chặn, hồ sơ giữ nguyên Đã xóa mềm.
5. **Given** hồ sơ Hoạt động, Đã khôi phục hoặc Đã xóa mềm, **When** người giữ quyền xóa cứng chọn Xóa vĩnh viễn, **Then** dùng đúng hộp xem ảnh hưởng, mã xác nhận và token kế hoạch của FR-010; xóa mềm không thay đổi quy tắc xóa cứng.
6. **Given** ADMIN đổi số ngày lưu, **Then** chỉ các lượt xóa mềm sau đó dùng số mới; bản đã xóa trước đó giữ hạn cũ.
7. **Given** người không có quyền gọi API xóa mềm, khôi phục, xem mục đã xóa hoặc xóa cứng trực tiếp, **Then** server từ chối, trạng thái không đổi, không ghi nhật ký thành công.
8. **Given** hai người cùng xóa mềm hoặc cùng khôi phục một hồ sơ, **Then** lượt thứ hai nhận `409 Conflict`.

---

### Edge Cases

- Mã truy cập hết hạn khi đổi mật khẩu: phiên không gia hạn, hết hạn tối đa 7 ngày.
- Danh sách người chọn dùng quyền Chọn người từ danh bạ nhân sự, không cần quyền quản lý người dùng, không hiện số điện thoại.
- Xóa nhóm phòng ban bị chặn khi còn vai trò, người dùng, nhóm công việc, công việc hay bộ quyền liên kết. 6 nhóm có sẵn không xóa được.
- Phòng mới có bộ quyền `DEPT_HEAD` trống và trang cảnh báo cho đến khi lưu quyền.
- Sao chép bộ quyền chỉ điền bản nháp. Sau khi lưu, bản chép không còn liên hệ với bộ mẫu.
- Chuyển 16 vai trò (N-05): `SALES_MANAGER`, `DESIGN_LEAD`, `PROCUREMENT_MANAGER` thành `DEPT_HEAD` của phòng tương ứng, ghi từng thay đổi vào nhật ký khởi động.
- Email lỗi tại hàng đợi email duyệt chung (mọi luồng duyệt, kể cả tiến độ tổng): lỗi gửi được thử lại sau 1, 5, 15, 60 phút; lỗi lần thứ 5, hoặc email không rõ đã đi hay chưa, chuyển Cần xử lý (`NeedsAction`) và không tự gửi lại để tránh trùng. ADMIN bấm Gửi lại ở `/admin/email-queue`.
- Tệp lớn hơn 8 MB gửi từng phần, tiếp tục trong 24 giờ.
- Đường dẫn cũ `/admin/posts/*`, `/admin/project-categories`, `/admin/slideshow` tự chuyển sang vị trí mới.
- Xóa mềm (Target): mã hồ sơ, số hợp đồng và mã dự án của bản Đã xóa mềm vẫn được giữ, nên người dùng mới không dùng lại được các mã đó. Danh sách chọn và hộp thoại gắn liên kết MUST NOT đưa bản Đã xóa mềm ra làm lựa chọn.
- Xóa mềm (Target): tệp của hồ sơ Đã xóa mềm không bị dọn. Chỉ xóa cứng mới đi qua dọn tệp ở FR-010.
- Xóa mềm (Target): đổi số ngày lưu không làm hạn của bản đã xóa trước đó đổi theo (FR-027).

## Requirements

### Functional Requirements

- **FR-001** (Implemented): Hệ thống MUST xác thực bằng số điện thoại hoặc email và mật khẩu. MUST NOT có đăng ký tự do. MUST giới hạn nhập sai (10 lần mỗi tài khoản và mạng, khóa tối đa 15 phút), OTP (5 lần sai mỗi mã, 5 mã mỗi giờ).
- **FR-002** (Implemented): Server MUST kiểm tra quyền, tư cách thành viên dự án, trạng thái bản ghi và người lập ở mọi thao tác (hiến pháp, Principle II). Giao diện MUST NOT là cách chặn duy nhất.
- **FR-003** (Partial): Hệ thống MUST có vai trò hệ thống `ADMIN`, `SUPER_ADMIN` và 16 vai trò nghiệp vụ theo PRD v2 mục 4. Đã giao: 17 mã vai trò nghiệp vụ (gồm `BGD`, `DEPT_HEAD`, ba mã thiết kế cho một vị trí). Khoảng trống: vẫn seed vai trò `USER`, PRD v2 mục 4 yêu cầu bỏ. `DEPT_HEAD` MUST giữ bộ quyền riêng cho 6 phòng. Mỗi người dùng MUST có đúng một vai trò.
- **FR-004** (Implemented): Quản lý vai trò MUST cho xem theo nhóm, so sánh ma trận, tạo, sửa, xóa vai trò không phải hệ thống, đổi tên hiển thị, xuất ma trận quyền Excel. MUST NOT cấp quyền mà người cấp không có.
- **FR-005** (Implemented): Luồng duyệt MUST tối đa 3 bước (`WorkflowConfigService.MaxApprovalSteps`), trừ luồng chuyển giai đoạn gói thầu `tenders/advance-stage` có số bước theo số giai đoạn thầu; mỗi nghiệp vụ một luồng, kiểm tra vai trò và quyền khi lưu, áp dụng cho lần gửi sau. Giá trị mặc định MUST chỉ là hạt giống, thay đổi của ADMIN MUST có hiệu lực không cần deploy (hiến pháp, Principle III).
- **FR-006** (Implemented): Mọi giá trị nghiệp vụ ADMIN cấu hình (hạn mức A và B, ngưỡng nhắc việc, chu kỳ nhắc, giới hạn tệp, chu kỳ kiểm tra Drive, hạn khiếu nại KPI, tiêu đề và nội dung email) MUST đọc từ `site_settings`, `KpiSettings` hoặc dữ liệu chuẩn qua backend. Ngưỡng an toàn kỹ thuật MUST tách khỏi cài đặt nghiệp vụ, được tài liệu hóa, hiển thị giới hạn hiệu lực trong giao diện ADMIN và MUST NOT cắt giá trị đã cấu hình một cách im lặng.
- **FR-007** (Implemented): Mọi email ứng dụng MUST có tiêu đề và nội dung sửa được ở `/admin/email-templates`, xem trước nội dung thật, danh sách biến có tài liệu, kết xuất biến ở server có mã hóa HTML, và xác thực mẫu ở server.
- **FR-008** (Implemented): Thông báo trong ứng dụng MUST có trung tâm, phân theo phân hệ, đánh dấu đã đọc, xóa, mở bản ghi.
- **FR-009** (Implemented): Mọi chuỗi giao diện MUST dùng khóa i18n, có bản Việt, Anh, Trung, Nhật. Nội dung người dùng quản lý MUST dịch được ở Dịch nội dung. Tạo hoặc đổi nội dung dịch được MUST đăng ký ở Dịch nội dung trong cùng thay đổi. Mọi vai trò nghiệp vụ MUST có sẵn quyền dịch nội dung (`content.entity-translations`), ADMIN thu hồi được; quyền đó MUST NOT cho sửa chữ giao diện (`content.translations`).
- **FR-010** (Implemented): Xóa vĩnh viễn gốc nghiệp vụ MUST theo "Permanent Aggregate Deletion" của `docs/application_developer.md` (hiến pháp, Hard delete): xem ảnh hưởng, mã xác nhận, token kế hoạch tính lại trong giao dịch, một giao dịch, dọn tệp qua dịch vụ tài liệu.
- **FR-011** (Implemented): Tải tệp MUST theo giới hạn cấu hình cho từng loại (mặc định: hợp đồng, thiết kế, tài liệu dự án 100 MB; thầu, hồ sơ năng lực, báo giá, RFQ, khách hàng, công việc 20 MB; ảnh website 5 MB, CV 20 MB), chỉ nhận định dạng cho phép, và gửi theo từng phần khi lớn hơn 8 MB. BOQ 20 MB và thư viện quy trình (tệp 25 MB, ảnh 10 MB) là ngưỡng cố định.
- **FR-012** (Implemented): Hệ thống MUST ghi nhật ký thao tác có cấu trúc: thao tác, kết quả, mã bản ghi an toàn, lý do hoặc mã lỗi, mã tương quan. MUST NOT ghi thông tin xác thực, mã thông báo, thân yêu cầu đầy đủ hay dữ liệu khách nhạy cảm, và MUST NOT ghi thành công trước khi ghi bền vững xong (hiến pháp, Errors and logs).
- **FR-013** (Implemented): API MUST trả mã lỗi ổn định kèm ngữ cảnh trường hoặc quy trình. Giao diện MUST hiển thị thông điệp bản địa hóa với bước tiếp theo, MUST NOT thay lỗi cụ thể của server bằng thông báo chung chung, và MUST NOT hiện stack trace, SQL, đường dẫn nội bộ, bí mật.
- **FR-014** (Implemented): Xác thực email, số điện thoại MUST dùng `ContactValidation` ở backend và `validation.ts` ở frontend, không thêm regex song song (hiến pháp, Validation).
- **FR-015** (Implemented): Website công khai MUST có các trang ở mục 6 của user guide, chọn ngôn ngữ ở thanh điều hướng, nội dung mỗi loại có slug duy nhất và thứ tự hiển thị. Media MUST lưu theo đường dẫn tương đối với máy chủ, không đặt cứng `localhost` hay máy chủ triển khai.
- **FR-016** (Implemented): Tuyển dụng MUST có vị trí (bật tắt, cấp `junior`, `mid`, `senior`), hồ sơ ứng tuyển và trạng thái `new`, `interview`, `hired`, `rejected`. Liên hệ MUST có trả lời gửi email và đánh dấu đã trả lời không gửi.
- **FR-017** (Partial): Nhật ký thao tác MUST xem được và lọc được. Việc ghi mọi lượt tải tệp chưa có.
- **FR-018** (Partial): Dữ liệu chuẩn MUST gồm các danh mục đang dùng (trạng thái, nguồn lead, `lead_segment`, `business_sector`, loại hợp đồng, loại vật tư, mẫu checklist, `kpi_exclusion_reason`). Chưa phủ mọi danh mục.
- **FR-019** (Target): Hệ thống SHOULD có trình dựng luồng duyệt kéo thả, ma trận duyệt thống nhất, tìm kiếm toàn hệ thống, bộ lọc lưu sẵn, mẫu theo dự án.
- **FR-020** (Implemented): Nhóm phòng ban MUST khớp sơ đồ ở mục 2 của Bộ quy trình ISO lần 2 (câu 5): Cung ứng là nhóm riêng, Pháp lý thuộc nhóm Quản lý dự án và Kỹ thuật thi công (nhóm Construction trong seed).
- **FR-021** (Open decision): Ủy quyền phát hành điện tử, thu hồi phiên bản cũ, thời hạn lưu và thẩm quyền hủy hồ sơ theo quy trình kiểm soát tài liệu ISO. Chủ sở hữu quyết định: Ban giám đốc NICON.
- **FR-022** (Open decision): Khách yêu cầu bỏ xoá cứng, chỉ Huỷ hoặc Lưu trữ có lý do (N-03); hiến pháp và FR-010 cho xoá vĩnh viễn có kế hoạch. Xem `001-projects`. Chủ sở hữu quyết định: Ban giám đốc NICON. Nicon cập nhật trong issue #615 (mục 1): hồ sơ đã duyệt vẫn xóa được theo kiểu xóa mềm có khôi phục, muốn xóa thẳng thì xác nhận xóa cứng (FR-025 đến FR-032). Người dùng chốt 15/12/2026: giữ xóa cứng có xác nhận và thêm xóa mềm; N-03 không còn bỏ xóa cứng. Mục này đóng khi FR-025 đến FR-032 giao (Implemented).
- **FR-023** (Open decision): Bộ quy trình lần 2 mục 6 tính cả bước Lập trong tối đa 3 bước; code cho người lập cộng tối đa 3 bước duyệt (FR-005). Chủ sở hữu quyết định: Ban giám đốc NICON.
- **FR-024** (Implemented): Việc giao, nhắc và thao tác trong nghiệp vụ MUST đi theo quyền, không theo mã vai trò hay phòng ban (hiến pháp, Principle X; #634). Mặc định cấp đúng cho người đang làm việc đó:

  | Quyền | Dùng cho | Mặc định |
  |---|---|---|
  | `approval.material-requests.over-limit` | Duyệt yêu cầu vật tư vượt hạn mức A | BGĐ |
  | `proc.purchasing.be-buyer` | Có tên trong danh sách người mua hàng, chủ dòng hợp đồng, chủ RFQ | Cung ứng |
  | `finance.payments.be-accountant` | Có tên trong danh sách kế toán phụ trách | Kế toán |
  | `operations.all-design-records.manage` | Thao tác hồ sơ thiết kế của dự án mình không phụ trách | chỉ quản trị |
  | `permit.all-checklists.manage` | Thao tác hồ sơ pháp lý của dự án mình không phụ trách | chỉ quản trị |
  | `approval.delegations.manage-all` | Tạo và thu hồi ủy quyền của người khác | chỉ quản trị |
  | `approval.schedule.approve` | Duyệt tiến độ tổng trước khi ký | Trưởng bộ phận Kinh doanh |
  | `work.packages.receive-overdue` | Nhận nhắc việc quá hạn lần hai | Trưởng bộ phận |
  | `work.packages.lead-department` | Phụ trách gói việc của phòng: kế hoạch đấu thầu tự tạo | Trưởng bộ phận |
  | `work.packages.review-finance` | Rà soát tài chính gói thầu | Kế toán, Trưởng bộ phận Tài chính |
  | `work.packages.manage-all` | Thao tác mọi gói việc phòng ban | chỉ quản trị |
  | `construction.rfis.assign` | Phân RFI và việc sửa bản vẽ trong hàng chờ | Trưởng bộ phận Thiết kế |
  | `construction.rfis.answer` | Được giao trả lời RFI | nhóm thiết kế |
  | `analytics.kpi.exclusions.approve-any` | Duyệt loại trừ KPI của mọi dự án | BGĐ |

  Vai trò hệ thống `ADMIN` và `SUPER_ADMIN` giữ mọi quyền. Hàng chờ RFI cần đúng một người nhận, nên không tính hai vai trò này. Gói việc phòng ban vẫn dùng phòng ban làm phạm vi xem và làm việc (chủ sở hữu chốt 13/12/2026).
- **FR-025** (Target): Hệ thống MUST cho xóa mềm hồ sơ nghiệp vụ ở mọi trạng thái, kể cả đã duyệt hoặc đã ký. Xóa mềm MUST có lý do bắt buộc, đưa hồ sơ sang Đã xóa mềm và ẩn khỏi danh sách thường, ô chọn, tìm kiếm và báo cáo; MUST NOT xóa dữ liệu hay tệp nào. Phạm vi gồm mọi hồ sơ nghiệp vụ đang có nút xóa vĩnh viễn (Khách hàng, Lead, Cơ hội, Báo giá, Hợp đồng, Dự án, Gói thầu, Khảo sát, Nhà cung cấp, Hồ sơ năng lực, Nhóm công việc và đầu việc, Phiếu vi phạm HSE, bản ghi thi công) và Hồ sơ thiết kế (người dùng chốt 15/12/2026). Vai trò, nhóm vai trò và danh mục cấu hình không thuộc phạm vi. Bản Đã xóa mềm MUST NOT được tính vào số đếm, báo cáo, KPI và tiến độ, như chưa từng có; khôi phục thì tính lại. Ngoại lệ: chứng từ tài chính và kho vẫn tính (FR-030), và kỳ KPI đã khóa giữ kết quả đã khóa.
- **FR-026** (Target): Hệ thống MUST có màn hình mục đã xóa, chỉ người giữ quyền xem mục đã xóa của gốc đó thấy bản Đã xóa mềm của gốc đó; người không có quyền MUST NOT thấy dấu vết bản xóa mềm. Màn hình hiện bản Đã xóa mềm màu xám kèm người xóa, ngày xóa, lý do và ngày hết hạn lưu. Người giữ quyền khôi phục MUST khôi phục được hồ sơ về đúng trạng thái và dữ liệu trước khi xóa; dữ liệu đã ẩn cùng hồ sơ MUST hiện lại. Server MUST từ chối khôi phục khi trùng mã đang dùng hoặc cha của hồ sơ vẫn Đã xóa mềm, và MUST nói rõ hồ sơ nào đang chặn. Mọi lượt xóa mềm, khôi phục và xóa cứng MUST ghi nhật ký với người thực hiện, thời điểm và lý do. Mục đã xóa MUST áp đúng phạm vi bản ghi của từng gốc (người chỉ xem hồ sơ của mình thì chỉ thấy bản đã xóa của mình). Khôi phục MUST kiểm tra lại các quy tắc duy nhất của gốc (mã, số, một hồ sơ mỗi đối tượng) và từ chối khi vi phạm.
- **FR-027** (Target): Cài đặt chung MUST có số ngày lưu bản xóa mềm, mặc định 30 ngày, ADMIN sửa được không cần deploy (hiến pháp, Principle III). Hạn lưu MUST tính và lưu riêng cho từng bản ghi lúc xóa mềm; đổi cài đặt MUST chỉ áp dụng cho các lượt xóa sau, bản đã xóa trước đó giữ hạn cũ. Server MUST kiểm tra giá trị là số nguyên dương; trần kỹ thuật là 3650 ngày, được tài liệu hóa, hiện trong giao diện ADMIN và giá trị vượt trần bị từ chối, không cắt im lặng (FR-006). Khi bản xóa mềm hết hạn lưu, hệ thống MUST khóa nút Khôi phục, giữ bản trong mục đã xóa và chờ người giữ quyền xóa cứng xác nhận; hệ thống MUST NOT tự xóa cứng (người dùng chốt 15/12/2026, hiến pháp Principle IV).
- **FR-028** (Target): Xóa mềm, khôi phục, xem mục đã xóa và xóa cứng MUST mỗi thao tác nằm sau một quyền riêng trong danh mục quyền, có nhãn tiếng Việt dễ hiểu ở ma trận vai trò và cấp mặc định cho đúng người đang làm việc đó (hiến pháp, Principle X): với mỗi gốc, quyền xóa mềm, khôi phục và xem mục đã xóa mặc định cấp cho người đang giữ quyền xóa của gốc đó hôm nay, cộng `ADMIN` và `SUPER_ADMIN`; ADMIN chỉnh trong ma trận quyền. Server và giao diện MUST kiểm tra theo mã quyền, MUST NOT kiểm theo mã vai trò hay phòng ban. Xóa cứng MUST giữ hộp xác nhận ở FR-010.
- **FR-029** (Target): Xóa mềm MUST NOT bị các chặn của xóa cứng mà Nicon yêu cầu bỏ để dọn dữ liệu: hợp đồng đủ điều kiện cuối cùng của Cơ hội đã Won, báo giá có hợp đồng tham chiếu, khách hàng còn cơ hội hoặc hợp đồng (`002-crm-sales` mục Edge Cases). Mọi chặn của xóa cứng đang bảo vệ một hồ sơ còn Hoạt động MUST giữ nguyên. Khi xóa mềm hợp đồng đã ký, trạng thái Won của cơ hội, CustomerApproved của báo giá và Signed của khách hàng (`002-crm-sales` FR-026) MUST giữ nguyên và chỉ hợp đồng bị ẩn; cơ hội MUST hiện cảnh báo rằng chưa có hợp đồng hợp lệ, và khôi phục hợp đồng MUST NOT cần đặt lại trạng thái nào (người dùng chốt 15/12/2026).
- **FR-030** (Target): Xóa mềm một hồ sơ còn hồ sơ con MUST xóa mềm cả cụm trong một lượt, theo danh sách con cố định dưới đây, mỗi hồ sơ chỉ vào cụm một lần (người dùng chốt 15/12/2026):

  | Hồ sơ xóa | Ẩn theo |
  |---|---|
  | Khách hàng | Liên hệ và tài liệu của khách, Cơ hội, Gói thầu, Hợp đồng, Dự án, Hồ sơ thiết kế |
  | Cơ hội | Hoạt động, Báo giá |
  | Báo giá | Hợp đồng tạo từ báo giá đó |
  | Hợp đồng | Mốc thanh toán, phụ lục, tệp đính kèm, nhật ký chăm sóc |
  | Dự án | Bản ghi dự án sở hữu (nhóm việc, đầu việc, lịch, thi công, HSE, tài liệu), Hồ sơ thiết kế của dự án |
  | Nhóm công việc | Đầu việc |
  | Gói thầu, Khảo sát, Hồ sơ thiết kế, Hồ sơ năng lực | Bản ghi con của chính hồ sơ đó |
  | Lead, Nhà cung cấp, Phiếu vi phạm HSE | Không có hồ sơ con |

  Cụm MUST NOT gồm: Cơ hội cha của một Hợp đồng, quan hệ hợp đồng tiếp nối, Lead đã chuyển đổi, bản ghi chỉ gỡ liên kết khi xóa cứng, và chứng từ tài chính hoặc kho (đề nghị thanh toán, khoản đã trả, phiếu nhập xuất kho, yêu cầu vật tư). Chứng từ tài chính và kho MUST vẫn hiện trong tài chính và kho, giữ nguyên số tiền và số lượng, kèm chữ cho biết hồ sơ gốc đã xóa. Hợp đồng mua và đề nghị thanh toán của Nhà cung cấp đã xóa mềm vẫn Hoạt động.

  Hộp xóa MUST liệt kê mọi hồ sơ sẽ ẩn theo trước khi xác nhận. Người xóa MUST giữ quyền xóa mềm và đúng phạm vi bản ghi của từng hồ sơ trong cụm, thiếu thì server từ chối và nói rõ quyền nào. Khôi phục MUST khôi phục đúng cụm của lượt xóa đó; hồ sơ con đã xóa mềm ở lượt khác vẫn Đã xóa mềm. Hai lượt xóa có cụm chồng nhau: lượt sau nhận `409 Conflict`.
- **FR-031** (Target): Xóa cứng một hồ sơ Đã xóa mềm MUST không còn bị chặn bởi quy tắc bảo vệ một hồ sơ cũng Đã xóa mềm (ví dụ hợp đồng cuối cùng của cơ hội Won, khi cơ hội đó đã xóa mềm), để người giữ quyền dọn được cả cụm từ hồ sơ con lên hồ sơ cha, mỗi bước vẫn qua hộp xác nhận của FR-010 (Nicon, issue #615 mục 1; yêu cầu mọi dữ liệu đều xóa được). Chặn vì còn chứng từ tài chính hoặc kho MUST giữ nguyên.
- **FR-032** (Target): Khi xóa mềm, hệ thống MUST hủy email chưa gửi và nhắc việc của mọi hồ sơ trong cụm, và ẩn việc đang chờ duyệt khỏi hộp duyệt. Khôi phục MUST đưa việc duyệt về đúng bước cũ; email đã hủy không tự gửi lại (người dùng chốt 15/12/2026).

### Key Entities

- **User, Role, Permission, Department group**: tài khoản, vai trò, bộ quyền, nhóm phòng ban, phòng của `DEPT_HEAD`.
- **Workflow, workflow step**: luồng duyệt theo nghiệp vụ, vai trò từng bước, thời hạn xử lý.
- **Notification**: thông báo trong ứng dụng, phân hệ, đã đọc.
- **Translation, content translation**: bản dịch giao diện và nội dung.
- **Email template, outbound email**: mẫu, hàng đợi gửi, trạng thái SMTP.
- **SiteSetting, master data**: cài đặt nghiệp vụ và dữ liệu chuẩn.
- **Upload session, audit log**: phiên tải theo từng phần, nhật ký thao tác.
- **Soft-deleted record** (Target): dấu xóa mềm của một gốc nghiệp vụ, gồm người xóa, thời điểm, lý do, hạn lưu tính lúc xóa, người khôi phục và thời điểm khôi phục.
- **Website content, Job position, Job application, Contact message**: nội dung công khai, tuyển dụng, liên hệ.

## Success Criteria

### Measurable Outcomes

- **SC-001**: Mọi endpoint ghi có kiểm tra quyền phía server, được bảo vệ bởi test kiểm kê endpoint (`ProtectedEndpointInventory`).
- **SC-002**: Đổi một giá trị ADMIN cấu hình có hiệu lực ở thao tác kế tiếp mà không cần deploy.
- **SC-003**: Mọi chuỗi giao diện và mọi bản ghi đa ngôn ngữ có đủ Việt, Anh, Trung, Nhật.
- **SC-004**: 0 lần xóa vĩnh viễn để lại tệp mồ côi hoặc bản ghi phụ thuộc không được phân loại.
- **SC-005**: 0 thông báo lỗi hiển thị stack trace, SQL hay đường dẫn nội bộ.
- **SC-006** (Target): Sau một lần chạy thử đầu cuối (khách hàng đến hợp đồng đã ký), người giữ quyền dọn được toàn bộ dữ liệu thử bằng giao diện, không cần sửa cơ sở dữ liệu.
- **SC-007** (Target): Người xóa mềm nhầm một hồ sơ khôi phục được trong vòng 1 phút, bằng một thao tác từ màn hình mục đã xóa, không mất dữ liệu hay tệp nào.

## Clarifications

### Session 2026-12-15

- Q: Quyền xóa mềm, khôi phục và xem mục đã xóa mặc định cấp cho ai? → A: Người đang giữ quyền xóa của từng gốc, cộng ADMIN và SUPER_ADMIN (FR-028).
- Q: Ai nhìn thấy mục đã xóa? → A: Người có quyền xem mục đã xóa của gốc đó; người khác không thấy dấu vết (FR-026).
- Q: Bản xóa mềm có tính vào số đếm, báo cáo, KPI và tiến độ không? → A: Không, như chưa từng có; khôi phục thì tính lại (FR-025).
- Q: FR-022 có đóng bằng quyết định mới của Nicon không? → A: Đóng: giữ xóa cứng có xác nhận, thêm xóa mềm (FR-022).
- Q: Xóa mềm một hồ sơ cha còn hồ sơ con thì hồ sơ con thế nào? → A: Xóa mềm cả cụm, khôi phục cả cụm (FR-030).
- Q: Hồ sơ thiết kế đang bị cấm xóa thì cho phép tới đâu? → A: Xóa mềm và xóa cứng như mọi hồ sơ (FR-025, `003-design` FR-019).
- Q: Hồ sơ còn chứng từ tiền hoặc kho đã ghi sổ thì xóa mềm thế nào? → A: Xóa mềm, chứng từ vẫn hiện trong tài chính và kho (FR-030).
- Q: Hồ sơ đang chờ duyệt hoặc còn email chờ gửi mà bị xóa mềm thì sao? → A: Hủy email chờ, ẩn việc duyệt, khôi phục thì việc duyệt hiện lại (FR-032).

## Assumptions

- Tài khoản do Quản trị viên tạo theo quy trình QT-11. Số SUPER_ADMIN tối đa 2 theo NICON N-05.
- Khung 11 vị trí KPI là trách nhiệm công việc, không phải vai trò hệ thống (`009-reports-kpi`).
- Xóa mềm (Target): xóa mềm không đổi hiến pháp, vì hiến pháp (Hard delete) chỉ quy định xóa cứng. Hồ sơ đang Đã xóa mềm giữ nguyên dữ liệu nên Principle IV vẫn đúng. Nicon nêu "bôi xám" và "restore" nhưng chưa nêu màn hình cụ thể; spec giả định một màn hình mục đã xóa chung, plan quyết định bố cục.
- Issue #615 còn một bình luận sau cùng nói "vẫn áp dụng quy tắc xóa như hiện tại, không áp dụng theo MoM 19/11". Spec hiểu bình luận này giữ xóa cứng và không theo mục N-03 (bỏ xóa cứng), nên không mâu thuẫn mục 1; đã chốt ở FR-022.

## Yêu cầu khách hàng chưa giao (Target)

Nguồn: `Gop_y_lap_trinh_v2` giai đoạn 1 trong `docs/Nicon/MoMs/2026-11-19/`.

- **Target**: Đăng nhập bằng tài khoản Google Workspace công ty và xác thực 2 lớp cho Admin và Ban giám đốc (N-04). Tắt tự đăng ký đã giao (commit `1b50f277`); code chưa có đăng nhập Google và 2 lớp.
- **Target**: Nhật ký hoạt động lưu không thời hạn, không vai trò nào xóa được, ghi đúng người thực hiện (N-02). Code còn xoá một dòng, xoá theo ngày hoặc thao tác (`DELETE /api/audit-logs`, quyền `system.audit:manage`) và tự xoá theo `AuditLogRetentionMinutes` (mặc định 30 ngày).
- **Target**: Danh mục 35 biểu mẫu có mã, phiên bản, ngày hiệu lực, xuất PDF hoặc Word có mã biểu mẫu và mã PJ ở chân trang (M-14, M-15).
- **Target**: Người dùng nghiệp vụ không thấy menu website; dashboard điều hành tách khỏi số liệu website (N-13).
- Chờ Ban giám đốc chốt: hạn mức A, B, C; tỷ lệ KPI; ngưỡng biên lợi nhuận cổng 2; giờ nhắc báo cáo; ngày khóa KPI.

## Yêu cầu khách hàng chưa giao: nhân sự và kiểm soát tài liệu (Target)

Nguồn: `Bo_quy_trinh_quan_ly_cong_viec_NICON` (QT-11, QT-12, mục 8) trong `docs/Nicon/MoMs/2026-11-19/`.

- Làm rõ phạm vi FR-016: "Tuyển dụng" đã giao là website công khai (vị trí, hồ sơ ứng tuyển). Quy trình nhân sự nội bộ chưa giao.
- **Target**: Phiếu nhân sự PH-14 cho đề nghị tuyển dụng (Ban giám đốc duyệt), nghỉ phép (Trưởng bộ phận duyệt, người duyệt tạo ủy quyền khi nghỉ), nghỉ việc (bàn giao việc đang mở sang người khác, khóa tài khoản và quyền Drive). Hành chính nhân sự kiểm tra.
- **Target**: Kỷ luật theo biên bản BB-13 (QT-11 bước 6); tạo tài khoản và vai trò sau hợp đồng lao động (QT-11 bước 2).
- **Target**: Kiểm soát tài liệu ISO (QT-12): bản hiệu lực chỉ nằm ở thư viện quy trình trên hệ thống; mỗi tài liệu có mã, lần ban hành, ngày hiệu lực; yêu cầu sửa gửi trên hệ thống, Thư ký ISO soạn, Đại diện lãnh đạo xem xét, Giám đốc phê duyệt; phiên bản cũ tự chuyển Hết hiệu lực. Code hiện có thư viện quy trình tĩnh (ảnh và tệp theo nhóm), chưa có vòng đời này.
- **Target**: Ủy quyền khi vắng từ 1 ngày làm việc: người nhận cùng cấp hoặc cấp phó trực tiếp, duyệt thay ghi rõ trong lịch sử. Code đã có ủy quyền duyệt (`ApprovalDelegation`); đối chiếu quy tắc "cùng cấp hoặc cấp phó" là việc còn lại.
- Ban giám đốc cử Đại diện lãnh đạo về chất lượng và Thư ký ISO bằng quyết định; hai vai trò này phụ trách QT-12.

## Liên kết

- Module liên quan: toàn bộ `001` đến `009`.
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 2 đến 7, 15, 16.
