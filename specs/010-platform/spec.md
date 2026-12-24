# Module Specification: Nền tảng dùng chung

**Module**: 010-platform (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-23

**Nguồn**: `docs/user_guide.md` mục 3.9, 4 đến 13; `docs/application_developer.md` mục 2 đến 7, 15, 16

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Xác thực và phiên, vai trò và phân quyền, nhóm phòng ban, luồng duyệt cấu hình được, thông báo, đa ngôn ngữ (Việt, Anh, Trung, Nhật), mẫu email, cài đặt hệ thống, tải tệp, nhật ký thao tác, xóa vĩnh viễn aggregate, website công khai và quản lý nội dung, tuyển dụng, liên hệ, dữ liệu chuẩn. Các module nghiệp vụ `001` đến `009` dùng các dịch vụ này.

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Đăng nhập, OTP, quên mật khẩu (tài khoản do Quản trị viên tạo) | Implemented | Không có đăng ký tự do |
| Xác thực hai lớp bằng ứng dụng, mã khôi phục, đặt lại | Target | Đăng nhập Google Workspace là giai đoạn 2 (issue #745) |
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
| Nhật ký thao tác | Partial | Chưa ghi mọi lượt tải tệp |
| Dữ liệu chuẩn | Partial | Chưa phủ mọi danh mục |
| Website công khai và quản lý nội dung | Implemented | |
| Tuyển dụng, liên hệ | Implemented | |
| Ma trận duyệt thống nhất, trình dựng luồng duyệt | Target | |
| Tìm kiếm toàn hệ thống, bộ lọc lưu sẵn, mẫu theo dự án | Target | |
| Phạm vi quy ước mã dự án, ủy quyền phát hành điện tử, thời hạn lưu | Open decision | Q-05, mục 18 của quyết định mở |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao, lấy từ User Story 1 đến 6. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Nhật ký hoạt động

```mermaid
flowchart TD
  A["Tải tệp nghiệp vụ"] --> B{"Đã gửi thành công?"}
  B -->|Có| C["Đưa sự kiện vào hàng đợi"]
  B -->|Không| D["Không ghi tải thành công"]
  E["Người dùng yêu cầu xóa nhật ký"] --> F["Từ chối xóa thủ công"]
  G["Tác vụ định kỳ"] --> H{"Thời hạn lưu lớn hơn 0?"}
  H -->|Có| I["Xóa các dòng quá hạn"]
  H -->|Không| J["Giữ toàn bộ nhật ký"]
```

### Máy chủ kiểm tra mọi yêu cầu

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Yêu cầu API"] --> B{"Server kiểm tra đủ: quyền<br/>của vai trò, tư cách thành<br/>viên dự án, trạng thái bản<br/>ghi, người lập khi quy<br/>trình cần kiểm soát chéo"}
  B -->|"Thiếu một điều kiện"| X["Từ chối"]
  B -->|"Đủ"| F["Thực hiện thao tác"]
```

Spec không quy định thứ tự giữa các kiểm tra. Giao diện ẩn nút không thay các kiểm tra này. Quyền xem toàn bộ không có nghĩa được sửa toàn bộ.

### Đăng nhập và quên mật khẩu

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Quản trị viên tạo tài<br/>khoản"] --> B["Đăng nhập bằng số điện<br/>thoại hoặc email"]
  B -->|"10 lần sai từ cùng<br/>mạng"| C["Khóa tài khoản từ mạng đó<br/>tối đa 15 phút"]
  B -->|"Đúng mật khẩu"| G{"Đã cài hai lớp, hoặc có<br/>quyền bắt buộc?"}
  G -->|"Không"| D["Mã truy cập 7 ngày, mã làm<br/>mới 30 ngày"]
  G -->|"Chưa cài"| S["Quét mã QR bằng Microsoft<br/>Authenticator, nhập mã 6<br/>số, lưu 10 mã khôi phục"]
  G -->|"Đã cài"| V["Nhập mã 6 số hoặc mã khôi<br/>phục"]
  S --> D
  V -->|"Đúng"| D
  V -->|"10 lần sai trong 15 phút"| K["Khóa bước nhập mã tối đa<br/>15 phút"]
  M["Người khác có quyền quản<br/>lý người dùng đặt lại"] --> R["Xóa cài đặt, kết thúc mọi<br/>phiên"]
  R --> B
  B -->|"Quên mật khẩu"| E["OTP qua email: sai tối đa<br/>5 lần, xin tối đa 5 mã mỗi<br/>giờ"]
  E --> F["Đặt lại mật khẩu: phiên cũ<br/>không gia hạn được"]
```

### Luồng duyệt cấu hình được

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["ADMIN cấu hình luồng cho<br/>một nghiệp vụ: tối đa 3<br/>bước, một luồng mỗi nghiệp<br/>vụ"] --> B["Người gửi chọn người duyệt<br/>cho từng bước"]
  B --> C["Hồ sơ giữ chuỗi duyệt lúc<br/>gửi"]
  C --> D["Bước 1"]
  D --> F["Bước 2"]
  F --> G["Bước 3"]
  G --> H["Duyệt xong"]
  A -.->|"Sửa luồng chỉ áp dụng<br/>cho lần gửi sau"| B
```

Bước của `DEPT_HEAD` chọn kèm phòng và chỉ trưởng phòng đó duyệt. Luồng Gói thầu mỗi bước chỉ một người duyệt. Việc trả lại hồ sơ đi đâu tùy từng nghiệp vụ, xem spec của nghiệp vụ đó.

### Email có xem trước

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Gửi duyệt"] --> B["Hộp xem trước: To, CC,<br/>tiêu đề, nội dung thật"]
  B -->|"Đổi hồ sơ, mẫu hoặc<br/>người nhận"| B
  B --> C["Xác nhận: email xếp hàng,<br/>giữ nguyên nội dung đã xác<br/>nhận"]
  C --> D["Gửi SMTP"]
  D --> E["Trạng thái hiện ở màn hình<br/>theo dõi, không tự gửi lại"]
```

### Xóa vĩnh viễn aggregate

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["GET deletion-impact: phân<br/>loại Xóa, Gỡ liên kết hoặc<br/>Chặn"] --> B{"Còn mục Chặn hoặc còn dọn<br/>tệp chờ?"}
  B -->|"Còn"| C["Server từ chối"]
  B -->|"Không"| D["DELETE kèm mã gõ đúng và<br/>token kế hoạch"]
  D --> E{"Kế hoạch tính lại trong<br/>giao dịch có đổi?"}
  E -->|"Đổi, hoặc mã sai"| F["409 Conflict, trạng thái<br/>không đổi"]
  E -->|"Không đổi"| G["Một giao dịch: xóa bản ghi<br/>sở hữu, gỡ liên kết bản<br/>ghi độc lập"]
  G --> H["Nhật ký thao tác vẫn giữ"]
```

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
7. **Given** người có quyền Bắt buộc xác thực hai lớp chưa cài, **When** nhập đúng mật khẩu, **Then** chưa có phiên nào. Người đó cài Microsoft Authenticator, nhập mã 6 số, nhận 10 mã khôi phục rồi mới vào hệ thống.
8. **Given** người đã cài hai lớp, **When** đăng nhập bằng mã đúng hoặc một mã khôi phục chưa dùng, **Then** vào hệ thống. Mã đã dùng bị từ chối.
9. **Given** người mất thiết bị, **When** người khác có quyền quản lý người dùng đặt lại, **Then** mọi phiên của người đó kết thúc và lần đăng nhập sau phải cài lại nếu có quyền bắt buộc.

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
- **FR-010** (Implemented): Xóa vĩnh viễn gốc nghiệp vụ MUST theo "Permanent Aggregate Deletion" của `docs/application_developer.md` (hiến pháp, Hard delete): xem ảnh hưởng, mã xác nhận, token kế hoạch tính lại trong giao dịch, một giao dịch, dọn tệp qua dịch vụ tài liệu. Tệp lưu trên máy chủ của bản ghi (tệp phiếu khảo sát, tệp đính kèm đầu việc, tài liệu dự án chưa đồng bộ) MUST bị xóa ngay trong luồng này, không bắt người dùng xóa tay. Chỉ chặn khi đường dẫn không an toàn, tệp còn được bản ghi ngoài phạm vi dùng chung hoặc đang đồng bộ, hoặc là bằng chứng thi công của dự án, hoặc bản sao Drive sẽ bị xóa theo cài đặt xóa tệp Drive cùng bản ghi web. Tệp đã mất trên Drive (`Missing`) MUST NOT chặn, kể cả khi bản ghi nguồn bị khóa: nó đi cùng dự án và bảng ảnh hưởng cảnh báo bản cuối trên máy chủ sẽ bị xóa. Tệp `Damaged` theo cài đặt như tệp đã đồng bộ, và tệp đã đồng bộ mà máy chủ không còn bản sao chỉ xóa dòng dữ liệu (khi cài đặt xóa tệp Drive bật, bản sao đó xử lý ở phân hệ nguồn trước; khi tắt, Drive giữ nguyên). Tệp minh chứng của vi phạm HSE chỉ là liên kết: xóa vi phạm chỉ gỡ liên kết, tệp giữ nguyên ở nơi lưu.
- **FR-011** (Implemented): Tải tệp MUST theo giới hạn cấu hình cho từng loại (mặc định: hợp đồng, thiết kế, tài liệu dự án 100 MB; thầu, hồ sơ năng lực, báo giá, RFQ, khách hàng, công việc 20 MB; ảnh website 5 MB, CV 20 MB), chỉ nhận định dạng cho phép, và gửi theo từng phần khi lớn hơn 8 MB. BOQ 20 MB và thư viện quy trình (tệp 25 MB, ảnh 10 MB) là ngưỡng cố định.
- **FR-012** (Implemented): Hệ thống MUST ghi nhật ký thao tác có cấu trúc: thao tác, kết quả, mã bản ghi an toàn, lý do hoặc mã lỗi, mã tương quan. MUST NOT ghi thông tin xác thực, mã thông báo, thân yêu cầu đầy đủ hay dữ liệu khách nhạy cảm, và MUST NOT ghi thành công trước khi ghi bền vững xong (hiến pháp, Errors and logs).
- **FR-013** (Implemented): API MUST trả mã lỗi ổn định kèm ngữ cảnh trường hoặc quy trình. Giao diện MUST hiển thị thông điệp bản địa hóa với bước tiếp theo, MUST NOT thay lỗi cụ thể của server bằng thông báo chung chung, và MUST NOT hiện stack trace, SQL, đường dẫn nội bộ, bí mật.
- **FR-014** (Implemented): Xác thực email, số điện thoại MUST dùng `ContactValidation` ở backend và `validation.ts` ở frontend, không thêm regex song song (hiến pháp, Validation).
- **FR-015** (Implemented): Website công khai MUST có các trang ở mục 6 của user guide, chọn ngôn ngữ ở thanh điều hướng, nội dung mỗi loại có slug duy nhất và thứ tự hiển thị. Media MUST lưu theo đường dẫn tương đối với máy chủ, không đặt cứng `localhost` hay máy chủ triển khai.
- **FR-016** (Implemented): Tuyển dụng MUST có vị trí (bật tắt, cấp `junior`, `mid`, `senior`), hồ sơ ứng tuyển và trạng thái `new`, `interview`, `hired`, `rejected`. Liên hệ MUST có trả lời gửi email và đánh dấu đã trả lời không gửi.
- **FR-017** (Partial): Nhật ký thao tác MUST xem được và lọc được. Khi API nội dung tài liệu dự án ghi xong tệp vào phản hồi, máy chủ gửi sự kiện `project-document.download` kèm người tải, mã dự án và mã tài liệu vào hàng đợi nhật ký. Yêu cầu bị từ chối hoặc ghi tệp thất bại không tạo sự kiện thành công. Đường tải khác còn cần kiểm tra.
- **FR-017a** (Implemented): Đưa một sự kiện vào hàng đợi sau khi máy chủ ghi xong phản hồi tải tệp nghiệp vụ, gồm mã tệp an toàn, người thao tác và thời điểm. Với HTTP 206 ghi rõ tải một phần. Không ghi nội dung, đường dẫn, tên tệp, mã truy cập hay chuỗi truy vấn. Từ chối, hủy hoặc lỗi ghi không được tính thành công. Phạm vi gồm tệp vật lý, ZIP hồ sơ năng lực, luồng IFC và tài liệu dự án qua thẩm tra thiết kế, gia hạn tiến độ và RFQ. Với ZIP, chỉ ghi mã hồ sơ đã đưa vào tệp nén. Tải qua cổng nhà cung cấp ghi mã thư mời hợp lệ và không gán cho tài khoản nhân viên. Phân biệt tệp cùng hồ sơ bằng mã tệp hoặc dấu vân tay của tên lưu trữ. Hàng đợi trong bộ nhớ có thể mất sự kiện khi đầy hoặc khi tiến trình bị dừng. Báo cáo tạo theo yêu cầu và tệp tĩnh công khai ngoài phạm vi này.
- **FR-018** (Partial): Dữ liệu chuẩn MUST gồm các danh mục đang dùng (trạng thái, nguồn lead, `lead_segment`, `business_sector`, loại hợp đồng, loại vật tư, mẫu checklist, `kpi_exclusion_reason`). Chưa phủ mọi danh mục.
- **FR-019** (Target): Hệ thống SHOULD có trình dựng luồng duyệt kéo thả, ma trận duyệt thống nhất, tìm kiếm toàn hệ thống, bộ lọc lưu sẵn, mẫu theo dự án.
- **FR-020** (Implemented): Nhóm phòng ban MUST khớp sơ đồ ở mục 2 của Bộ quy trình ISO lần 2 (câu 5): Cung ứng là nhóm riêng, Pháp lý thuộc nhóm Quản lý dự án và Kỹ thuật thi công (nhóm Construction trong seed).
- **FR-021** (Open decision): Ủy quyền phát hành điện tử, thu hồi phiên bản cũ, thời hạn lưu và thẩm quyền hủy hồ sơ theo quy trình kiểm soát tài liệu ISO. Chủ sở hữu quyết định: Ban giám đốc NICON.
- **FR-022** (Partial: đã giao đợt 1 và 2, còn các loại hồ sơ khác): Xóa thông thường là lưu trữ: hồ sơ chuyển vào lưu trữ, hiện màu xám có nhãn "Đã lưu trữ" và khôi phục được. Xóa vĩnh viễn vẫn còn, chỉ từ bản đã lưu trữ và theo FR-010. Chủ sản phẩm chốt 13/12/2026 (issue #615 N1): không áp dụng "không xóa cứng" của biên bản 19/11. Áp dụng theo từng đợt. Đợt đầu: nhật ký công trường theo đủ FR-027 và FR-028; công việc phòng ban chỉ dùng số ngày của FR-028, ba quyền riêng và lý do thuộc đợt sau. Đợt 2: phụ lục hợp đồng (`007-finance` FR-040 đến FR-042). Loại hồ sơ chưa tới đợt giữ cách xóa hiện tại.
- **FR-027** (Partial: đã giao cho nhật ký công trường và phụ lục hợp đồng, còn các loại hồ sơ khác): Lưu trữ, khôi phục và xóa vĩnh viễn là ba quyền riêng trong ma trận vai trò. Mặc định, vai trò đang có quyền quản lý loại hồ sơ đó được lưu trữ và khôi phục; chỉ SUPER_ADMIN và ADMIN được xóa vĩnh viễn (quyết định ủy quyền, mở rộng từ biên bản 03/10). Hồ sơ đã khóa có thể cần thêm quyền duyệt của loại hồ sơ đó (nhật ký công trường: `005-construction` FR-070, phụ lục hợp đồng theo `007-finance` FR-040). Lưu trữ bắt buộc ghi lý do (biên bản 19/11). Nhật ký hệ thống ghi người, thời điểm, lý do, hạn khôi phục và trạng thái trước đó cho cả ba thao tác.
- **FR-028** (Implemented cho nhật ký công trường, phụ lục hợp đồng và công việc phòng ban): Cài đặt chung có số ngày được khôi phục, mặc định 30, nhận 1 đến 365. Mỗi bản ghi lưu hạn khôi phục tại lúc lưu trữ, nên đổi cài đặt chỉ áp dụng cho lần lưu trữ sau (issue #615 N2). Hết hạn thì không khôi phục được; bản ghi vẫn nằm trong lưu trữ cho tới khi người có quyền xóa vĩnh viễn xác nhận. Riêng công việc phòng ban giữ cách tự dọn đã giao, theo hạn lưu trên từng bản ghi. Các điểm về quyền mặc định, lý do, hết hạn và khoảng 1 đến 365 là quyết định ủy quyền ngày 22/12/2026, chờ NICON xác nhận.
- **FR-029** (Implemented, phạm vi #739): Lưu trữ áp dụng cho hồ sơ nghiệp vụ đang có thao tác xóa, theo từng đợt. (1) Nhật ký công trường. (2) Phụ lục hợp đồng. (3) Biên bản nghiệm thu, biên bản bàn giao, hồ sơ hoàn công. (4) Công việc thi công, lỗi cần sửa, vi phạm HSE, hồ sơ QA/QC, yêu cầu nguồn lực, đợt QS. (5) Lead, cơ hội, báo giá, khảo sát, gói thầu, hồ sơ năng lực. (6) Khách hàng, nhà cung cấp, hợp đồng, hồ sơ pháp lý, gói việc và công việc phòng ban. Ngoài phạm vi gồm đề nghị thanh toán và phiếu phát sinh vì không có thao tác xóa, hồ sơ thiết kế theo Góp ý v2 mục 7, dự án theo DEC-08, nhật ký hệ thống theo FR-021, nội dung website, dữ liệu chuẩn và tài khoản. Quyết định theo ủy quyền ngày 23/12/2026, chờ NICON xác nhận.
- **FR-023** (Open decision): Bộ quy trình lần 2 mục 6 tính cả bước Lập trong tối đa 3 bước; code cho người lập cộng tối đa 3 bước duyệt (FR-005). Chủ sở hữu quyết định: Ban giám đốc NICON.
- **FR-024** (Implemented): Việc giao, nhắc và thao tác trong nghiệp vụ MUST đi theo quyền, không theo mã vai trò hay phòng ban, trừ bước duyệt của luồng (hiến pháp, Principle X; #634, đảo ngày 18/12/2026). Mặc định cấp đúng cho người đang làm việc đó:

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

- **FR-025** (Implemented): Mỗi bước của luồng duyệt MUST có tên, thời hạn xử lý (giờ) và vai trò hoặc nhóm vai trò được duyệt (chọn nhiều, không chọn ADMIN hay SUPER_ADMIN). Khi gửi duyệt, người gửi MUST chọn một người đang hoạt động thuộc các vai trò đó và mở được hồ sơ; người ấy duyệt xong là bước hoàn tất. Màn sửa luồng MUST có ô tìm kiếm vai trò trong từng bước, hai tab Nhóm vai trò và Vai trò, thẻ bỏ nhanh các mục đã chọn và dòng tên những người đủ điều kiện, không ghi số người. Hệ thống MUST NOT tự chọn người thay người gửi. Không còn quyền cùng duyệt hay tuỳ chọn "mọi người đều duyệt".
- **FR-026** (Implemented): Mỗi mục đang chặn xóa trong hộp xem trước ảnh hưởng MUST có liên kết tới nơi xử lý nó khi có một trang xử lý được; khi mục có trang chi tiết (phiếu kho, báo giá, vai trò, hồ sơ thiết kế), liên kết mở thẳng trang chi tiết của từng bản ghi đang chặn (tối đa ba), còn lại mở trang danh sách (hàng đợi email duyệt, quy trình mua sắm, tài chính, khiếu nại, thiết bị, công trường, nhóm công việc, báo giá, đấu thầu, vai trò, người dùng, hồ sơ thiết kế và chính dự án). Máy chủ chọn liên kết theo mã mục (`DeletionImpactResolutions`), nên mục chặn mới chỉ thêm một dòng. Mục chỉ gỡ được trên chính bản ghi (trạng thái hồ sơ, nhóm vai trò hệ thống) không có liên kết.

- **FR-029** (Target): Ma trận quyền MUST có quyền `security.two-factor.required` (Bắt buộc xác thực hai lớp). Mặc định: `SUPER_ADMIN`, `ADMIN`, `BGD` (Ban Giám đốc; Góp ý v2 N-04, PRD v2 dòng 343). Vai trò hệ thống `SUPER_ADMIN` và `ADMIN` MUST NOT bị gỡ quyền này. ADMIN cấp được cho vai trò khác và gỡ được khỏi `BGD`; lần gỡ giữ nguyên sau khi khởi động lại.
- **FR-030** (Target): Yếu tố thứ hai MUST là Microsoft Authenticator ([yêu cầu của chủ sản phẩm trên issue #745](https://github.com/daonguyen1610/Nihome31042025/issues/745#issuecomment-8000439096)), qua mã TOTP (RFC 6238: SHA-1, 6 số, 30 giây, lệch tối đa một bước, mỗi mã nhận một lần). Màn cài MUST hiện mã QR và khóa nhập tay. Ứng dụng được hướng dẫn và hỗ trợ là Microsoft Authenticator. Phê duyệt đẩy và đăng nhập Microsoft Entra cần tenant Microsoft và đăng ký ứng dụng, chưa thuộc giai đoạn này. OTP qua email không tính, vì email đã đặt lại được mật khẩu (NIST SP 800-63B). Sau khi mật khẩu đúng, người đã cài MUST nhập mã; người có quyền bắt buộc mà chưa cài MUST cài ngay. Máy chủ MUST NOT phát mã truy cập hay mã làm mới trước khi yếu tố thứ hai đúng. Sau mật khẩu đúng, máy chủ chỉ phát một phiếu tạm đã mã hóa, chỉ dùng để nộp mã; phiếu hết hạn sau 10 phút (kể cả khi đang quét mã QR) và hết giá trị khi mật khẩu đổi, khi cài xong hoặc khi bị đặt lại. Người không có quyền bắt buộc không tự bật được trong giai đoạn này.
- **FR-031** (Target): Khi cài xong, hệ thống MUST hiện 10 mã khôi phục đúng một lần. Mỗi mã gồm 10 ký tự ngẫu nhiên, lưu dạng băm có salt, dùng một lần. Trình duyệt chỉ mở phiên sau khi người dùng xác nhận đã lưu mã. Sau khi vào bằng mã khôi phục, hệ thống MUST báo số mã còn lại; khi còn 0 thì bảo người dùng nhờ người quản lý người dùng đặt lại. Không có thao tác tự tạo lại mã.
- **FR-032** (Target): Người đã cài MUST tiếp tục được hỏi mã, kể cả khi không còn quyền bắt buộc, cho tới khi được đặt lại.
- **FR-033** (Target): Máy chủ MUST từ chối mã truy cập và mã làm mới của người có quyền bắt buộc mà chưa cài, và mọi mã truy cập, mã làm mới phát trước lần cài hoặc đặt lại gần nhất. Khi triển khai, phiên đang mở của người bắt buộc kết thúc và họ cài ở lần đăng nhập lại.
- **FR-034** (Target): Người khác có quyền `users.manage` MUST đặt lại được xác thực hai lớp của một tài khoản; không ai tự đặt lại cho mình. Việc đặt lại ghi nhật ký và kết thúc mọi phiên. Mặc định chỉ `SUPER_ADMIN` có `users.manage`, nên cần hai tài khoản `SUPER_ADMIN` đã cài để đặt lại cho nhau. Cách người vận hành đặt lại khi không còn ai làm được ghi ở `docs/application_developer.md`.
- **FR-035** (Target): Mỗi lần nhập sai mã TOTP hoặc mã khôi phục tính vào giới hạn đăng nhập theo tài khoản và mạng (FR-001), và vào giới hạn 10 lần sai trong 15 phút cho mỗi tài khoản từ mọi mạng. Giới hạn theo tài khoản chỉ chặn bước nhập mã và tự mở sau 15 phút. Số lần sai liên tiếp về 0 khi nhập đúng yếu tố thứ hai (mật khẩu đúng không đủ); khi đã chạm 100, mã từ ứng dụng bị tắt cho tới khi được đặt lại, còn mã khôi phục vẫn dùng được (NIST SP 800-63B mục 3.2.2, RFC 4226 mục 7.3). Khóa bí mật MUST được mã hóa bằng DataProtection, mã khôi phục MUST được băm. Mã và khóa MUST NOT vào nhật ký.

Các điểm sau là quyết định ủy quyền (NICON cho phép) ngày 23/12/2026, vì nguồn NICON không nói tới:

| Quyết định | Nguồn tham chiếu |
|---|---|
| Không tự bật khi không có quyền bắt buộc | NICON chỉ yêu cầu Admin và BGĐ (PRD v2 dòng 343); gợi ý bật tự chọn của OWASP để lại sau (https://cheatsheetseries.owasp.org/cheatsheets/Multifactor_Authentication_Cheat_Sheet.html) |
| Đã cài thì vẫn hỏi mã dù mất quyền | Góp ý v2 N-04 là mức tối thiểu; GitLab tách việc bắt buộc và việc gỡ 2FA (https://docs.gitlab.com/security/two_factor_authentication) |
| ADMIN gỡ quyền khỏi `BGD` thì giữ nguyên | Hiến pháp Principle III: seed chỉ đặt giá trị ban đầu |
| Không tự tạo lại mã khôi phục, báo số còn lại | https://pages.nist.gov/800-63-4-Implementation-Resources/account-recovery/index.html |
| Giới hạn theo tài khoản và mốc 100 lần | https://pages.nist.gov/800-63-4/sp800-63b.html, https://www.rfc-editor.org/rfc/rfc4226#section-7.3 |

### Key Entities

- **User, Role, Permission, Department group**: tài khoản, vai trò, bộ quyền, nhóm phòng ban, phòng của `DEPT_HEAD`. Tài khoản giữ khóa TOTP đã mã hóa, mã khôi phục đã băm và số lần nhập mã sai.
- **Workflow, workflow step**: luồng duyệt theo nghiệp vụ, vai trò từng bước, thời hạn xử lý.
- **Notification**: thông báo trong ứng dụng, phân hệ, đã đọc.
- **Translation, content translation**: bản dịch giao diện và nội dung.
- **Email template, outbound email**: mẫu, hàng đợi gửi, trạng thái SMTP.
- **SiteSetting, master data**: cài đặt nghiệp vụ và dữ liệu chuẩn.
- **Upload session, audit log**: phiên tải theo từng phần, nhật ký thao tác.
- **Website content, Job position, Job application, Contact message**: nội dung công khai, tuyển dụng, liên hệ.

## Success Criteria

### Measurable Outcomes

- **SC-001**: Mọi endpoint ghi có kiểm tra quyền phía server, được bảo vệ bởi test kiểm kê endpoint (`ProtectedEndpointInventory`).
- **SC-002**: Đổi một giá trị ADMIN cấu hình có hiệu lực ở thao tác kế tiếp mà không cần deploy.
- **SC-003**: Mọi chuỗi giao diện và mọi bản ghi đa ngôn ngữ có đủ Việt, Anh, Trung, Nhật.
- **SC-004**: 0 lần xóa vĩnh viễn để lại tệp mồ côi hoặc bản ghi phụ thuộc không được phân loại.
- **SC-005**: 0 thông báo lỗi hiển thị stack trace, SQL hay đường dẫn nội bộ.

## Assumptions

- Tài khoản do Quản trị viên tạo theo quy trình QT-11. Số SUPER_ADMIN tối đa 2 theo NICON N-05.
- Khung 11 vị trí KPI là trách nhiệm công việc, không phải vai trò hệ thống (`009-reports-kpi`).

## Yêu cầu khách hàng chưa giao (Target)

Nguồn: `Gop_y_lap_trinh_v2` giai đoạn 1 trong `docs/Nicon/MoMs/2026-11-19/`.

- **Target**: Đăng nhập bằng tài khoản Google Workspace công ty (N-04, giai đoạn 2 của [issue #745](https://github.com/daonguyen1610/Nihome31042025/issues/745)). Cần tên miền công ty và OAuth client của NICON. Tắt tự đăng ký đã giao (commit `1b50f277`); xác thực 2 lớp ở FR-029 đến FR-035.
- **Implemented**: N-02 theo [issue #736](https://github.com/daonguyen1610/Nihome31042025/issues/736), quyết định ngày 21/12/2026. Không người dùng nào được xóa nhật ký thủ công, kể cả quản trị. Chặn cả xóa một dòng lẫn xóa theo bộ lọc. Tác vụ tự động tiếp tục dọn nhật ký theo `AuditLogRetentionMinutes` hiện hành (mặc định 43.200 phút, 0 là không tự xóa). Giữ quyền xem và quyền đặt thời hạn như cũ.
- **Target**: Danh mục 35 biểu mẫu có mã, phiên bản, ngày hiệu lực, xuất PDF hoặc Word có mã biểu mẫu và mã PJ ở chân trang (M-14, M-15).
- **Target**: Người dùng nghiệp vụ không thấy menu website; dashboard điều hành tách khỏi số liệu website (N-13).
- Chờ Ban giám đốc chốt: hạn mức A, B, C; tỷ lệ KPI; ngưỡng biên lợi nhuận cổng 2; giờ nhắc báo cáo; ngày khóa KPI.

## Yêu cầu khách hàng chưa giao: nhân sự và kiểm soát tài liệu (Target)

Nguồn: `Bo_quy_trinh_quan_ly_cong_viec_NICON` (QT-11, QT-12, mục 8) trong `docs/Nicon/MoMs/2026-11-19/`.

- Làm rõ phạm vi FR-016: "Tuyển dụng" đã giao là website công khai (vị trí, hồ sơ ứng tuyển). Quy trình nhân sự nội bộ chưa giao.
- **Target**: Phiếu nhân sự PH-14 cho đề nghị tuyển dụng (Ban giám đốc duyệt), nghỉ phép (Trưởng bộ phận duyệt, người duyệt tạo ủy quyền khi nghỉ), nghỉ việc (bàn giao việc đang mở sang người khác, khóa tài khoản và quyền Drive). Hành chính nhân sự kiểm tra.
- **Target**: Kỷ luật theo biên bản BB-13 (QT-11 bước 6); tạo tài khoản và vai trò sau hợp đồng lao động (QT-11 bước 2).
- **Target**: Kiểm soát tài liệu ISO (QT-12): bản hiệu lực chỉ nằm ở thư viện quy trình trên hệ thống; mỗi tài liệu có mã, lần ban hành, ngày hiệu lực; yêu cầu sửa gửi trên hệ thống, Thư ký ISO soạn, Đại diện lãnh đạo xem xét, Giám đốc phê duyệt; phiên bản cũ tự chuyển Hết hiệu lực. Code hiện có thư viện quy trình tĩnh (ảnh và tệp theo nhóm), chưa có vòng đời này.
- **Implemented**: Danh sách thư viện quy trình MUST yêu cầu đăng nhập và quyền `processes.view` (issue #756). Tệp đính kèm của thư viện vẫn mở được bằng đường dẫn trực tiếp.
- Danh sách 35 biểu mẫu (mã, tên, quy trình, thư mục lưu) đã có trong `docs/Nicon/MoMs/2026-11-19/Bo_quy_trinh_quan_ly_cong_viec_NICON.md`; còn thiếu người chủ quản, người duyệt, phiên bản và ngày hiệu lực của từng mẫu.
- **Target**: Ủy quyền khi vắng từ 1 ngày làm việc: người nhận cùng cấp hoặc cấp phó trực tiếp, duyệt thay ghi rõ trong lịch sử. Code đã có ủy quyền duyệt (`ApprovalDelegation`); đối chiếu quy tắc "cùng cấp hoặc cấp phó" là việc còn lại.
- Ban giám đốc cử Đại diện lãnh đạo về chất lượng và Thư ký ISO bằng quyết định; hai vai trò này phụ trách QT-12.

## Liên kết

- Module liên quan: toàn bộ `001` đến `009`.
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 2 đến 7, 15, 16.
