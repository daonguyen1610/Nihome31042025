# Module Specification: Nền tảng dùng chung

**Module**: 010-platform (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-24

**Nguồn**: `docs/user_guide.md` mục 3.9, 4 đến 13; `docs/application_developer.md` mục 2 đến 7, 15, 16

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Xác thực và phiên, vai trò và phân quyền, nhóm phòng ban, luồng duyệt cấu hình được, thông báo, đa ngôn ngữ (Việt, Anh, Trung, Nhật), mẫu email, cài đặt hệ thống, tải tệp, nhật ký thao tác, xóa vĩnh viễn aggregate, website công khai và quản lý nội dung, tuyển dụng trên website, liên hệ, phiếu nhân sự nội bộ, dữ liệu chuẩn. Các module nghiệp vụ `001` đến `009` dùng các dịch vụ này.

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Đăng nhập, OTP, quên mật khẩu (tài khoản do Quản trị viên tạo) | Implemented | Không có đăng ký tự do |
| Xác thực hai lớp, công tắc từng tài khoản và đặt lại | Implemented | FR-030 đến FR-036 |
| Duy trì phiên trên trình duyệt | Implemented | FR-038 đến FR-040, [issue #805](https://github.com/daonguyen1610/Nihome31042025/issues/805) |
| Giới hạn email theo tên miền công ty | Implemented | FR-037 |
| Đăng nhập Google Workspace | Target | Chờ OAuth client của NICON (issue #745) |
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
| Lưu trữ Khách hàng ([#739](https://github.com/daonguyen1610/Nihome31042025/issues/739), PR đầu của đợt 6) | Partial | FR-029a và `002-crm-sales` FR-053 đến FR-057. Còn kiểm tra trên hệ thống chạy. |
| Nhật ký thao tác | Partial | Chưa ghi mọi lượt tải tệp |
| Dữ liệu chuẩn | Partial | Chưa phủ mọi danh mục |
| Website công khai và quản lý nội dung | Implemented | |
| Tuyển dụng trên website, liên hệ | Implemented | FR-016 |
| Phiếu nhân sự nội bộ PH-14 | Implemented | Đề nghị tuyển dụng, nghỉ phép, nghỉ việc (FR-041 đến FR-055, [issue #757](https://github.com/daonguyen1610/Nihome31042025/issues/757)) |
| Ma trận duyệt thống nhất, trình dựng luồng duyệt | Target | |
| Khung menu phòng ban: Tổng quan đầu mỗi nhóm | Implemented | FR-060 đến FR-064, [#952](https://github.com/daonguyen1610/Nihome31042025/issues/952) |
| Tìm kiếm toàn hệ thống, bộ lọc lưu sẵn, mẫu theo dự án | Target | |
| Phạm vi quy ước mã dự án, ủy quyền phát hành điện tử, thời hạn lưu | Target | Mã dự án và thời hạn lưu đã chốt (FR-021, Quyết định ủy quyền 28/12/2026); ủy quyền phát hành điện tử theo #867 |

## Sơ đồ luồng

Các sơ đồ của User Story 1 đến 6 mô tả luồng đã giao. Các sơ đồ của User Story 8 mô tả luồng đã giao cho PH-14. Sơ đồ của User Story 9 mô tả luồng đã giao (#952).

### Nhật ký hoạt động

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Tải tệp nghiệp vụ"] --> B{"Đã gửi thành công?"}
  B -->|Có| C["Đưa sự kiện vào hàng đợi"]
  B -->|Không| D["Không ghi tải thành công"]
  E["Người dùng yêu cầu xóa nhật ký"] --> F["Từ chối xóa thủ công"]
  G["Tác vụ định kỳ"] --> H{"Thời hạn lưu lớn hơn 0?"}
  H -->|Có| I["Xóa các dòng quá hạn"]
  H -->|Không| J["Giữ toàn bộ nhật ký"]
  K["Chọn hành động hoặc loại đối tượng theo tên"] --> L["Lọc nhật ký theo mã"]
  L --> M["Xem tên hành động và nội dung gốc"]
  M --> N["Mở chi tiết để tra mã"]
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
  A["Người có quyền quản lý tạo tài khoản"] --> B["Đăng nhập bằng số điện thoại hoặc email"]
  B -->|"10 lần sai từ cùng mạng"| C["Khóa từ mạng đó tối đa 15 phút"]
  B -->|"Đúng mật khẩu, tài khoản hoạt động"| E{"Email đáp ứng cài đặt tên miền?"}
  E -->|"Không"| X["Từ chối đăng nhập và báo lý do"]
  E -->|"Có hoặc cài đặt đang tắt"| R{"Công tắc bật, hoặc chưa đặt và vai trò bắt buộc?"}
  R -->|"Không"| D["Mở phiên"]
  R -->|"Có"| G{"Đã cài ứng dụng?"}
  G -->|"Chưa"| S["Cài Microsoft Authenticator, nhập mã 6 số và lưu 10 mã khôi phục"]
  G -->|"Rồi"| V["Nhập mã 6 số hoặc mã khôi phục"]
  S --> K{"Mã hợp lệ và email vẫn đáp ứng cài đặt?"}
  V --> K
  K -->|"Có"| D
  K -->|"Không"| F["Từ chối mở phiên"]
  B -->|"Quên mật khẩu"| O["Dùng OTP qua email để đặt lại mật khẩu"]
```

### Duy trì phiên đăng nhập

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Mở trang cần đăng nhập hoặc /login"] --> B{"Còn cookie mã truy cập?"}
  B -->|"Không"| R{"Chưa đăng xuất và cookie máy chủ còn gia hạn được?"}
  R -->|"Không"| C["Đăng nhập rồi trở lại trang cần mở"]
  R -->|"Có"| D
  B -->|"Có"| D["Kiểm tra tài khoản"]
  D -->|"Hợp lệ"| E["Mở trang"]
  D -->|"401"| F{"Thẻ khác đã gia hạn cùng phiên?"}
  E -->|"Yêu cầu API trả 401"| F
  F -->|"Có"| G["Gửi lại một lần nếu chưa hủy"]
  F -->|"Chưa"| H{"Máy chủ cho gia hạn?"}
  H -->|"Có"| I["Lưu mã truy cập mới, máy chủ đặt lại cookie"] --> G
  H -->|"Từ chối"| J["Xóa phiên và nhớ trang cần mở"] --> C
  H -->|"Lỗi mạng hoặc 5xx"| K["Giữ phiên để thử lại"]
  D -->|"Lỗi mạng hoặc 5xx"| K
```

### Công tắc và đặt lại xác thực hai lớp

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Người có quyền quản lý mở một tài khoản, gồm của mình"] --> B{"Thao tác ở mục xác thực hai lớp"}
  B -->|"Bật công tắc"| C["Yêu cầu mã ở lần đăng nhập sau"]
  B -->|"Tắt công tắc"| F{"Xác nhận tắt?"}
  F -->|"Có"| G["Xóa cài đặt ứng dụng và mã khôi phục"]
  B -->|"Đặt lại khi mất điện thoại"| R["Xóa cài đặt, kết thúc mọi phiên và giữ công tắc"]
```

### Giới hạn email công ty

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Người có quyền sửa cài đặt nhập tên miền"] --> B["Xem danh sách tài khoản sẽ bị chặn"]
  B --> C{"Bật giới hạn hoặc đổi tên miền khi đang bật?"}
  C -->|"Có"| D{"Xác nhận lưu?"}
  D -->|"Có"| E{"Email của người lưu và ít nhất một người đang hoạt động có quyền quản lý người dùng đều khớp?"}
  E -->|"Có"| F["Lưu tên miền và áp dụng giới hạn"]
  E -->|"Không"| X["Từ chối và giữ cài đặt cũ"]
  C -->|"Không, lưu với giới hạn tắt"| G["Lưu tên miền khi giới hạn tắt"]
```

### Luồng duyệt cấu hình được

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["ADMIN cấu hình một luồng<br/>cho mỗi nghiệp vụ"] --> B["Người gửi chọn người duyệt<br/>cho từng bước"]
  B --> C["Hồ sơ giữ chuỗi duyệt lúc<br/>gửi"]
  C --> D["Duyệt theo thứ tự<br/>các bước đã cấu hình"]
  D --> H["Duyệt xong"]
  A -.->|"Sửa luồng chỉ áp dụng<br/>cho lần gửi sau"| B
```

Bước của `DEPT_HEAD` chọn kèm phòng và chỉ trưởng phòng đó duyệt. Ngoại lệ cho nghỉ phép ở FR-043. Mỗi luồng tối đa 3 bước duyệt. Riêng luồng chuyển giai đoạn gói thầu có một bước cho mỗi giai đoạn và một người duyệt mỗi bước (FR-005, FR-023). Việc trả lại hồ sơ đi đâu tùy từng nghiệp vụ, xem spec của nghiệp vụ đó.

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

### Đề nghị tuyển dụng và nghỉ phép

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Người lập chọn người duyệt<br/>từng bước và gửi phiếu"] --> B{"Loại phiếu?"}
  B -->|"Tuyển dụng"| C["HCNS kiểm tra"]
  C --> D["Ban Giám đốc duyệt"]
  B -->|"Nghỉ phép"| E{"Có người đủ điều kiện<br/>nhận ủy quyền khi cần?"}
  E -->|"Không"| W["Báo không có người nhận"]
  W --> G
  E -->|"Có"| V{"Đủ ngày ủy quyền?"}
  V -->|"Thiếu"| F["Bổ sung ủy quyền rồi gửi lại"]
  F --> A
  V -->|"Đủ"| G["HCNS kiểm tra"]
  G --> H{"Người nghỉ thuộc diện<br/>duyệt bước cuối?"}
  H -->|"Có"| I["Ban Giám đốc duyệt"]
  H -->|"Không"| J["Trưởng bộ phận hoặc<br/>Ban Giám đốc duyệt"]
  I --> K{"Ủy quyền vẫn đủ nếu cần?"}
  J --> K
  K -->|"Thiếu"| L["Giữ bước chờ duyệt<br/>đến khi đủ ủy quyền"]
  L --> K
  K -->|"Đủ"| N["Đơn nghỉ phép đã duyệt"]
  N -->|"Có quyền, ghi lý do hủy"| X["Đã rút, lưu lịch sử và báo người lập"]
  N -->|"Có quyền, ghi lý do trả lại"| R["Người lập sửa và gửi lại"]
  R --> A
  D --> M["Đề nghị tuyển dụng đã duyệt"]
```

Ở cả ba loại phiếu, người xử lý có thể trả lại hoặc từ chối ở từng bước. Người lập có thể sửa phiếu bị trả lại rồi gửi từ đầu. Điều kiện rút phiếu ở FR-048.

### Danh sách phiếu nhân sự

```mermaid
flowchart TD
  A["Mở thẻ Phiếu"] --> B["Tìm theo mã hoặc tên người lập, lọc theo loại và trạng thái"]
  B --> C["Máy chủ áp dụng phạm vi xem và trả số đếm theo trạng thái"]
  C --> D["Xem một trang kết quả"]
  D --> E["Đổi trang hoặc mở chi tiết phiếu"]
  D --> F["Xóa bộ lọc nếu không có kết quả"]
```

### Lịch nghỉ

```mermaid
flowchart TD
  A["Mở Lịch nghỉ"] --> B["Chọn tháng và ngày"]
  B --> C["Xem ngày lễ và phiếu được phép xem"]
  C --> D["Mở chi tiết phiếu"]
  E["Mở mẫu đơn nghỉ phép"] --> F["Nhập hoặc chọn ngày đầu và ngày cuối"]
  F --> G["Xem số ngày làm việc"]
```

### Nghỉ việc và bàn giao

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Nhân viên gửi đơn nghỉ việc"] --> B["HCNS kiểm tra và chọn<br/>người nhận bàn giao"]
  B --> C["Ban Giám đốc duyệt"]
  C --> D["Bàn giao việc và hồ sơ"]
  C -->|"HCNS hủy trước khi ghi nhận khóa"| X["Đã rút, lưu lý do và dừng tác vụ"]
  D --> E{"Đã hết việc được giao<br/>hoặc đến ngày làm cuối?"}
  E -->|"Chưa"| D
  E -->|"Rồi"| F["HCNS ghi số và ngày<br/>quyết định nghỉ việc"]
  C --> G["Từ ngày làm cuối, tác vụ<br/>chuyển việc đủ điều kiện"]
  G -->|"Đã chuyển việc"| H["Cố định người nhận<br/>Việc còn lại chờ giao lại"]
  G --> I{"Đã qua ngày làm cuối?"}
  I -->|"Chưa"| G
  I -->|"Rồi"| J{"Có thể khóa tài khoản?"}
  J -->|"Người nghỉ là Super Admin<br/>hoạt động cuối cùng"| K["Ghi nhật ký và bỏ qua"]
  J -->|"Có"| L["Khóa và thu hồi mã làm mới"]
  J -->|"Đã khóa thủ công"| M["Ghi thời điểm khóa"]
  L --> M
  M --> N["Người có quyền xác nhận<br/>đã gỡ quyền Drive"]
```

### Khung menu phòng ban (#952)

```mermaid
flowchart TD
  A["Mở menu quản trị"] --> B{"Menu có mục trang chi tiết<br/>nào trong nhóm?"}
  B -- "Không" --> C["Nhóm không hiện"]
  B -- "Có" --> T{"Có quyền một ô đếm<br/>hoặc operations.projects.view?"}
  T -- "Không" --> N["Nhóm hiện, không có Tổng quan"]
  T -- "Có" --> D["Tổng quan đứng đầu"]
  D --> E["Ô đếm theo quyền từng số"]
  D --> P{"Có operations.projects.view?"}
  P -- "Không" --> Q["Không có danh sách dự án"]
  P -- "Có" --> F{"Có operations.projects.view.all?"}
  F -- "Có" --> G["Danh sách mọi dự án"]
  F -- "Không" --> H["Dự án mình là PM, người tạo<br/>hoặc thành viên đội đang hoạt động"]
  E --> I["Danh sách đã lọc"]
  G --> J["Trang chi tiết của nhóm<br/>hoặc trang Dự án"]
  H --> J
```

## User Scenarios & Testing

### User Story 1 - Đăng nhập an toàn và phiên (Priority: P1)

Nhân viên đăng nhập bằng số điện thoại hoặc email. Người có quyền quản lý người dùng tạo tài khoản và bật xác thực hai lớp cho từng người. Người có quyền sửa cài đặt có thể giới hạn đăng nhập theo tên miền email công ty.

**Kiểm tra riêng.** Đăng nhập bằng tài khoản bắt buộc và tài khoản đã cài ứng dụng nhưng đã bỏ yêu cầu. Bật giới hạn tên miền và thử đăng nhập, gia hạn phiên, tạo tài khoản và đổi email.

**Tình huống chấp nhận**

1. Người có quyền quản lý tạo tài khoản tại **Người dùng** (FR-001).
2. Sau 10 lần sai mật khẩu cho một tài khoản từ cùng một mạng, hệ thống khóa đăng nhập tài khoản đó từ mạng này tối đa 15 phút (FR-001).
3. OTP đặt lại mật khẩu cho nhập sai tối đa 5 lần mỗi mã và xin tối đa 5 mã mỗi giờ. Chỉ môi trường phát triển cho tắt OTP (FR-001).
4. Sau khi đổi hoặc đặt lại mật khẩu, phiên cũ không gia hạn được. Mã truy cập đã cấp giữ nguyên hạn (FR-038).
5. Mở hai thẻ khi mã truy cập hết hạn. Nếu trình duyệt hỗ trợ Web Locks, chỉ một thẻ gia hạn. Cả hai thẻ tiếp tục làm việc. Mở lại trang đăng nhập khi phiên còn hiệu lực sẽ bỏ qua biểu mẫu (FR-038 đến FR-040).
6. Khi vai trò hoặc công tắc yêu cầu xác thực hai lớp, người chưa cài phải cài Microsoft Authenticator sau khi nhập đúng mật khẩu. Hệ thống cấp 10 mã khôi phục khi cài xong (FR-030 đến FR-032).
7. Tài khoản bắt buộc đã cài dùng mã ứng dụng hoặc mã khôi phục chưa dùng. Tài khoản đã cài và hết yêu cầu đăng nhập bằng mật khẩu (FR-031).
8. Người có quyền quản lý bật hoặc tắt công tắc cho mọi tài khoản, gồm tài khoản của mình. Phiên chỉ dùng mật khẩu bị từ chối ở yêu cầu kế tiếp. Công tắc đã đặt được ưu tiên hơn quyền của vai trò. Khi công tắc được tắt, ứng dụng và mã khôi phục đã đăng ký bị xóa, phiên đang mở vẫn dùng được (FR-033 và FR-034).
9. Khi mất điện thoại, người khác có quyền quản lý đặt lại xác thực hai lớp. Mọi phiên kết thúc. Lần đăng nhập kế tiếp yêu cầu cài lại nếu vai trò hoặc công tắc còn bắt buộc (FR-035).
10. Người có quyền sửa cài đặt xem danh sách tài khoản sẽ bị chặn trước khi xác nhận bật giới hạn hoặc đổi tên miền khi đang bật. Máy chủ từ chối nếu email người lưu sai tên miền hoặc thiếu một người đang hoạt động có quyền quản lý người dùng với email đúng tên miền (FR-037).
11. Khi giới hạn đang bật, tài khoản sai tên miền bị chặn ở lần đăng nhập bằng số điện thoại hoặc email, bước nhập mã hai lớp và lần gia hạn. Phiên đang mở bị từ chối ở yêu cầu kế tiếp. Máy chủ từ chối tạo tài khoản và đổi email sang địa chỉ sai tên miền. Lý do chặn đăng nhập chỉ hiện sau khi mật khẩu đúng và tài khoản đang hoạt động (FR-037).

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
6. **Given** bước của `DEPT_HEAD`, **Then** chọn kèm phòng và chỉ trưởng của phòng đó duyệt. Ngoại lệ cho nghỉ phép ở FR-043.
7. **Given** thời hạn xử lý tính bằng giờ, **Then** lưu theo giờ.
8. Luồng duyệt đợt QS đang bật có đúng hai bước theo thứ tự Phòng CM kiểm tra, PM duyệt.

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

1. **Given** vị trí tuyển dụng tắt, **Then** không hiện trên website. Người có quyền xem vị trí hoặc xem hồ sơ ứng tuyển thấy tất cả.
2. **Given** nộp hồ sơ không cần đăng nhập, **Then** cần họ tên, email, điện thoại, số năm kinh nghiệm và CV (PDF, Word, tối đa 20 MB). Chỉ người có quyền xem hồ sơ ứng tuyển mở được CV.
3. **Given** hồ sơ ứng tuyển, **Then** trạng thái `new`, `interview`, `hired`, `rejected`.
4. **Given** trả lời liên hệ, **Then** gửi email tới người liên hệ. Đánh dấu đã trả lời không gửi email.
5. **Given** mục nội dung, **Then** có slug duy nhất, sắp thứ tự, dịch được. Ảnh tối đa 5 MB, ảnh không còn dùng tự dọn định kỳ.
6. **Given** bộ lọc dự án ở trang chủ, **Then** giữ khi tải lại và chia sẻ đường dẫn.

---

### User Story 8 - Phiếu nhân sự nội bộ PH-14 (Priority: P2)

Trưởng bộ phận đề nghị tuyển người. Nhân viên xin nghỉ phép hoặc nghỉ việc. Hành chính nhân sự (HCNS) kiểm tra phiếu, theo dõi bàn giao và ghi quyết định nghỉ việc.

**Kiểm tra riêng.** Dùng tài khoản của từng người trong luồng mặc định. Gửi cả ba loại phiếu, duyệt thay, thử mở phiếu của người khác và kiểm tra việc bàn giao trước, trong và sau ngày làm việc cuối cùng.

**Tình huống chấp nhận**

1. **Given** HCNS trả lại đề nghị tuyển dụng vì thiếu mô tả công việc, **When** người lập bổ sung và gửi lại, **Then** HCNS kiểm tra lại trước khi Ban Giám đốc (BGĐ) duyệt. Website không có thêm tin tuyển dụng.
2. **Given** trưởng bộ phận có người đủ điều kiện nhận ủy quyền và xin nghỉ từ thứ Bảy đến thứ Hai, **When** mới ủy quyền cho thứ Hai, **Then** máy chủ chặn gửi. Khi đủ cả hai ngày làm việc, người lập chọn BGĐ ở bước cuối.
3. **Given** HCNS đã kiểm tra đơn nghỉ phép, **When** người duyệt cuối bấm Duyệt sau khi một ủy quyền cần thiết bị thu hồi, **Then** máy chủ chặn duyệt và hiện đường dẫn bổ sung ủy quyền.
4. **Given** người lập được ủy quyền duyệt chính phiếu của mình hoặc người duyệt bước đầu được ủy quyền duyệt bước sau, **When** họ duyệt thay, **Then** máy chủ từ chối và giữ nguyên bước.
5. **Given** hai đơn nghỉ phép của một người trùng một ngày, **When** gửi đồng thời, **Then** máy chủ chỉ nhận một đơn.
6. **Given** đơn nghỉ việc đã duyệt còn việc đang mở, **When** HCNS ghi quyết định trước ngày làm cuối, **Then** máy chủ chặn. Đến ngày làm cuối, HCNS được ghi quyết định dù còn việc chờ giao lại.
7. **Given** người nhận chưa tham gia dự án thiết kế, **When** đã qua ngày làm cuối mà HCNS chưa ghi quyết định, **Then** việc thiết kế vẫn hiện để giao lại. Tác vụ vẫn khóa tài khoản nếu được phép. Quản trị viên gỡ quyền Drive rồi xác nhận trên đơn.
8. **Given** người quản lý đã khóa tài khoản tại Người dùng, **When** tác vụ ghi nhận lần khóa đó rồi người quản lý mở lại, **Then** lần chạy sau không khóa lại tài khoản.

### User Story 9 - Tổng quan phòng ban (Priority: P1)

Nhân viên mở một nhóm menu, xem việc cần làm và dự án mình được giao (FR-060 đến FR-064).

**Acceptance Scenarios**:

1. **Given** người dùng không mở được trang chi tiết nào của một nhóm, **When** xem menu, **Then** nhóm đó không hiện, kể cả khi người đó có quyền của một ô đếm.
2. **Given** người dùng thuộc đội dự án A, không thuộc đội, không là PM hay người tạo dự án B và không có `operations.projects.view.all`, **When** mở Tổng quan, **Then** chỉ thấy A.
3. **Given** một ô đếm ghi 3, **When** bấm ô, **Then** danh sách mở ra có đúng 3 dòng.
4. **Given** người dùng không có `operations.projects.view.all` và không có dự án nào mình là PM, người tạo hay thành viên đội, **When** mở Tổng quan, **Then** trang nói chưa có dự án trong phạm vi của họ và cần nhờ quản lý dự án thêm vào đội.
5. **Given** thành viên đội không ở trường Quản lý dự án và không có `finance.cashflow.view.all`, **When** bấm dự án trên Tổng quan Tài chính, **Then** trang Dự án mở ra thay cho Thu chi.

### Edge Cases

- Sau khi đổi mật khẩu, máy chủ từ chối gia hạn phiên cũ. Đăng xuất hoặc đổi tài khoản ở thẻ khác trong lúc gia hạn không được khôi phục phiên cũ.
- Danh sách người chọn dùng quyền Chọn người từ danh bạ nhân sự, không cần quyền quản lý người dùng, không hiện số điện thoại.
- Xóa nhóm phòng ban bị chặn khi còn vai trò, người dùng, nhóm công việc, công việc hay bộ quyền liên kết. 6 nhóm có sẵn không xóa được.
- Phòng mới có bộ quyền `DEPT_HEAD` trống và trang cảnh báo cho đến khi lưu quyền.
- Sao chép bộ quyền chỉ điền bản nháp. Sau khi lưu, bản chép không còn liên hệ với bộ mẫu.
- Chuyển 16 vai trò (N-05): `SALES_MANAGER`, `DESIGN_LEAD`, `PROCUREMENT_MANAGER` thành `DEPT_HEAD` của phòng tương ứng, ghi từng thay đổi vào nhật ký khởi động.
- Email lỗi tại hàng đợi email duyệt chung (mọi luồng duyệt, kể cả tiến độ tổng): lỗi gửi được thử lại sau 1, 5, 15, 60 phút; lỗi lần thứ 5, hoặc email không rõ đã đi hay chưa, chuyển Cần xử lý (`NeedsAction`) và không tự gửi lại để tránh trùng. ADMIN bấm Gửi lại ở `/admin/email-queue`.
- Tệp lớn hơn 8 MB gửi từng phần, tiếp tục trong 24 giờ.
- Lần gửi đã lưu nhưng mất phản hồi: gửi lại đúng tệp, các ô và phiên bản bản ghi trong 10 phút thì nhận lại kết quả cũ nếu quyền truy cập vẫn còn. Phiên bản mới hoặc phiên tải đã hết hạn tạo lần gửi mới. Sau một lần gửi có phản hồi, trình duyệt bỏ phiên tải, nên sửa hoặc xóa bản ghi rồi chọn lại đúng tệp sẽ lưu nội dung mới. Riêng khi phản hồi bị mất, lần gửi lại nhận kết quả đã lưu dù sau đó người khác sửa hoặc xóa bản ghi: máy chủ không tự chạy lại lệnh ghi vì sẽ tạo bản ghi trùng.
- Máy chủ chỉ trả lại kết quả đã lưu khi người gửi còn xem được dự án trên đường dẫn, hoặc còn qua được kiểm tra riêng của thao tác đó. Nếu không, trả 404 hoặc 403 và không ghi thêm.
- Đứt kết nối sau khi máy chủ đã nhận đủ yêu cầu có khóa chống trùng hoặc phiên tải tệp: máy chủ vẫn làm xong và giữ kết quả cho lần gửi lại.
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
- **FR-010** (Implemented): Xóa vĩnh viễn gốc nghiệp vụ MUST theo "Permanent Aggregate Deletion" của `docs/application_developer.md` (hiến pháp, Hard delete): xem ảnh hưởng, mã xác nhận, token kế hoạch tính lại trong giao dịch, một giao dịch, dọn tệp qua dịch vụ tài liệu. Tệp lưu trên máy chủ của bản ghi (tệp phiếu khảo sát, tệp đính kèm đầu việc, tài liệu dự án chưa đồng bộ) MUST bị xóa ngay trong luồng này, không bắt người dùng xóa tay. Chỉ chặn khi đường dẫn không an toàn, tệp còn được bản ghi ngoài phạm vi dùng chung hoặc đang đồng bộ, hoặc là bằng chứng thi công của dự án, hoặc bản sao Drive sẽ bị xóa theo cài đặt xóa tệp Drive cùng bản ghi web. Tệp đã mất trên Drive (`Missing`) MUST NOT chặn, kể cả khi bản ghi nguồn bị khóa: nó đi cùng dự án và bảng ảnh hưởng cảnh báo bản cuối trên máy chủ sẽ bị xóa. Tệp `Damaged` theo cài đặt như tệp đã đồng bộ, và tệp đã đồng bộ mà máy chủ không còn bản sao chỉ xóa dòng dữ liệu (khi cài đặt xóa tệp Drive bật, bản sao đó xử lý ở phân hệ nguồn trước; khi tắt, Drive giữ nguyên). Tệp minh chứng của vi phạm HSE chỉ là liên kết: xóa vi phạm chỉ gỡ liên kết, tệp giữ nguyên ở nơi lưu. Xóa vĩnh viễn một công việc thi công, lỗi, HSE, QA/QC, yêu cầu nguồn lực hay đợt QS cũng chỉ gỡ liên kết tài liệu dự án (`005-construction` FR-080, Target).
- **FR-011** (Implemented): Tải tệp MUST theo giới hạn cấu hình cho từng loại (mặc định: hợp đồng, thiết kế, tài liệu dự án 100 MB; thầu, hồ sơ năng lực, báo giá, RFQ, khách hàng, công việc 20 MB; ảnh website 5 MB, CV 20 MB), chỉ nhận định dạng cho phép, và gửi theo từng phần khi lớn hơn 8 MB. BOQ 20 MB và thư viện quy trình (tệp 25 MB, ảnh 10 MB) là ngưỡng cố định.
- **FR-011a** (Implemented, #842). Máy chủ chỉ trả lại phản hồi đã lưu cho chính người đã gửi và không ghi thêm gì. Với khóa chống trùng, nội dung gửi lại phải giống lần đầu, phản hồi được giữ 24 giờ. Với phiên tải tệp, phiên và đường dẫn phải giống lần đầu, phản hồi được giữ 10 phút.
  - Trước khi trả, máy chủ kiểm lại quyền khai báo trên thao tác, nếu có.
  - Khi đường dẫn nêu một dự án, người gửi còn phải xem được dự án đó, nếu không thì nhận `404`. Có hai ngoại lệ. Người duyệt hoặc người được ủy quyền nhận lại phản hồi của chính quyết định mình đã lưu, vì quyền xem dự án có thể hết ngay khi họ quyết định. Mở lại dự án chỉ xét quyền khai báo trên thao tác.
  - Các thao tác sau dùng kiểm tra riêng: tạo hợp đồng và cơ hội nối tiếp, ghi chăm sóc hợp đồng, sửa khách hàng, tải tài liệu khách hàng, tải tệp đầu việc, tải tài liệu dự án, nhận xét bản duyệt thiết kế, đổi thành viên và phân công trong dự án.
  - Các thao tác còn lại không kiểm lại phạm vi từng bản ghi. Người vừa mất phạm vi vẫn có thể nhận lại phản hồi của chính mình trong thời hạn trên. Lần gửi bằng khóa mới luôn qua đủ kiểm tra của thao tác.
  - Khi đã nhận đủ yêu cầu, máy chủ hoàn tất lần ghi và đọc lại bản ghi dù trình duyệt ngắt kết nối. Trình duyệt mở phiên tải mới khi tệp, dữ liệu biểu mẫu hoặc phiên bản bản ghi đổi, hoặc khi phiên cũ đã hết hạn.
- **Kiểm thử SQL Server** (Implemented, #842). Job integration của CI cấp SQL Server qua `NICON_SQL_TEST_CONNECTION` và kiểm tra kết quả chạy các bài kiểm thử chuyển dữ liệu phiếu mẫu vật tư.
- **FR-012** (Implemented): Hệ thống MUST ghi nhật ký thao tác có cấu trúc: thao tác, kết quả, mã bản ghi an toàn, lý do hoặc mã lỗi, mã tương quan. MUST NOT ghi thông tin xác thực, mã thông báo, thân yêu cầu đầy đủ hay dữ liệu khách nhạy cảm, và MUST NOT ghi thành công trước khi ghi bền vững xong (hiến pháp, Errors and logs).
- **FR-012a** (Target, [#925](https://github.com/daonguyen1610/Nihome31042025/issues/925)). Nhật ký hiển thị tên hành động, loại đối tượng, vai trò, loại người thực hiện, kênh và hệ thống theo ngôn ngữ giao diện. Nếu thiếu tên, hiển thị mã. Bộ lọc sắp xếp theo tên và gửi mã. Mỗi dòng ghi tên hành động trước nội dung gốc nếu có. Chi tiết giữ mã bên dưới tên để tra cứu.
- **FR-012b** (Implemented, [#927](https://github.com/daonguyen1610/Nihome31042025/issues/927)). Bảng điều khiển hiện khối Nhật ký hoạt động cho người có `system.audit.view`. Biểu đồ vành khuyên chia số sự kiện theo hành động trong 7 ngày (mặc định) hoặc 30 ngày, giữ 5 hành động nhiều nhất và gộp phần còn lại vào "Khác". Người xem lọc được nhiều hành động. Chú giải ghi tên, số lượng và tỷ lệ; bấm một hành động thì mở Nhật ký đã lọc theo hành động và ngày bắt đầu đó. Ngày được tính như bộ lọc ngày của trang Nhật ký. Máy chủ đếm và kiểm quyền. NICON input: không nêu, theo yêu cầu người dùng ngày 29/12/2026. Tham khảo bên ngoài: không cần, đây chỉ là cách trình bày số đếm.
- **FR-013** (Implemented): API MUST trả mã lỗi ổn định kèm ngữ cảnh trường hoặc quy trình. Giao diện MUST hiển thị thông điệp bản địa hóa với bước tiếp theo, MUST NOT thay lỗi cụ thể của server bằng thông báo chung chung, và MUST NOT hiện stack trace, SQL, đường dẫn nội bộ, bí mật.
- **FR-014** (Implemented): Xác thực email, số điện thoại MUST dùng `ContactValidation` ở backend và `validation.ts` ở frontend, không thêm regex song song (hiến pháp, Validation).
- **FR-015** (Implemented): Website công khai MUST có các trang ở mục 6 của user guide, chọn ngôn ngữ ở thanh điều hướng, nội dung mỗi loại có slug duy nhất và thứ tự hiển thị. Media MUST lưu theo đường dẫn tương đối với máy chủ, không đặt cứng `localhost` hay máy chủ triển khai.
- **FR-016** (Implemented): Tuyển dụng MUST có vị trí (bật tắt, cấp `junior`, `mid`, `senior`), hồ sơ ứng tuyển và trạng thái `new`, `interview`, `hired`, `rejected`. Số đơn ứng tuyển theo vị trí chỉ trả cho người có `recruitment.applications.view`. API `/api/job-positions` chỉ trả vị trí đã tắt cho người có `recruitment.positions.view` hoặc `recruitment.applications.view` (màn hình Dịch nội dung vẫn theo quyền dịch) (quyết định ủy quyền ngày 28/12/2026, issue #859). API này MUST trả `401` khi request gửi token đã hết hạn hoặc sai, để phiên nhân viên không rơi về cách xem của khách. Liên hệ MUST có trả lời gửi email và đánh dấu đã trả lời không gửi.
- **FR-017** (Partial): Nhật ký thao tác MUST xem được và lọc được. Khi API nội dung tài liệu dự án ghi xong tệp vào phản hồi, máy chủ gửi sự kiện `project-document.download` kèm người tải, mã dự án và mã tài liệu vào hàng đợi nhật ký. Yêu cầu bị từ chối hoặc ghi tệp thất bại không tạo sự kiện thành công. Đường tải khác còn cần kiểm tra.
- **FR-017a** (Implemented): Đưa một sự kiện vào hàng đợi sau khi máy chủ ghi xong phản hồi tải tệp nghiệp vụ, gồm mã tệp an toàn, người thao tác và thời điểm. Với HTTP 206 ghi rõ tải một phần. Không ghi nội dung, đường dẫn, tên tệp, mã truy cập hay chuỗi truy vấn. Từ chối, hủy hoặc lỗi ghi không được tính thành công. Phạm vi gồm tệp vật lý, ZIP hồ sơ năng lực, luồng IFC và tài liệu dự án qua thẩm tra thiết kế, gia hạn tiến độ và RFQ. Với ZIP, chỉ ghi mã hồ sơ đã đưa vào tệp nén. Tải qua cổng nhà cung cấp ghi mã thư mời hợp lệ và không gán cho tài khoản nhân viên. Phân biệt tệp cùng hồ sơ bằng mã tệp hoặc dấu vân tay của tên lưu trữ. Hàng đợi trong bộ nhớ có thể mất sự kiện khi đầy hoặc khi tiến trình bị dừng. Báo cáo tạo theo yêu cầu và tệp tĩnh công khai ngoài phạm vi này.
- **FR-018** (Partial): Dữ liệu chuẩn MUST gồm các danh mục đang dùng (trạng thái, nguồn lead, `lead_segment`, `business_sector`, loại hợp đồng, loại vật tư, mẫu checklist, `kpi_exclusion_reason`). Chưa phủ mọi danh mục.
- **FR-019** (Target): Hệ thống SHOULD có trình dựng luồng duyệt kéo thả, ma trận duyệt thống nhất, tìm kiếm toàn hệ thống, bộ lọc lưu sẵn, mẫu theo dự án.
- **FR-020** (Implemented): Nhóm phòng ban MUST khớp sơ đồ ở mục 2 của Bộ quy trình ISO lần 2 (câu 5): Cung ứng là nhóm riêng, Pháp lý thuộc nhóm Quản lý dự án và Kỹ thuật thi công (nhóm Construction trong seed).
- **FR-021** (Target; Quyết định ủy quyền 28/12/2026): Mã dự án MUST NOT bị ép theo một dạng cố định, vì quy ước mã của NICON có thể đổi; mã nhập tay chỉ cần an toàn (2–40 ký tự) và không trùng (chủ sở hữu quyết định ngày 28/12/2026). Hệ thống không tự xóa hồ sơ dự án; phiên bản tài liệu cũ chuyển Hết hiệu lực; xóa vĩnh viễn theo quyết định 13/12/2026. Ủy quyền phát hành điện tử theo #867. Nguồn: Góp ý v2 dòng 150 đến 158, Bộ quy trình dòng 338 và 348; Nghị định 207/2026/NĐ-CP Điều 28 khoản 4 (các bên lưu hồ sơ phần việc của mình, không nêu số năm); Luật Xây dựng 135/2025/QH15 Điều 42, hiệu lực 01/7/2026, đọc ở văn bản hợp nhất ngày 23/12/2026: nhà thầu lưu hồ sơ công việc do mình thực hiện (khoản 1), còn thời hạn tối thiểu bằng thời hạn sử dụng công trình áp cho hồ sơ quản lý, sử dụng do chủ quản lý, sử dụng công trình lưu (khoản 2).
- **FR-022** (Partial: đã giao đợt 1 đến 5, khách hàng ở FR-029a): Xóa thông thường là lưu trữ: hồ sơ chuyển vào lưu trữ, hiện màu xám có nhãn "Đã lưu trữ" và khôi phục được. Xóa vĩnh viễn vẫn còn, chỉ từ bản đã lưu trữ và theo FR-010. Chủ sản phẩm chốt 13/12/2026 (issue #615 N1): không áp dụng "không xóa cứng" của biên bản 19/11, gồm câu "hồ sơ dự án không xóa trong suốt vòng đời công trình" (`Bo_quy_trinh_quan_ly_cong_viec_NICON.md` dòng 348). Hệ thống không tự xóa hồ sơ dự án và chuyển phiên bản tài liệu cũ sang Hết hiệu lực theo FR-021. Hạn khôi phục hồ sơ lưu trữ theo FR-028. Người có quyền xóa vĩnh viễn xác nhận theo FR-010 và FR-027. Luồng duyệt trước khi xóa vĩnh viễn còn `Target` (#867, mục 20). Áp dụng theo từng đợt. Đợt đầu: nhật ký công trường theo đủ FR-027 và FR-028; công việc phòng ban chỉ dùng số ngày của FR-028, ba quyền riêng và lý do thuộc đợt sau. Đợt 2: phụ lục hợp đồng (`007-finance` FR-040 đến FR-042). Đợt 3: biên bản nghiệm thu, hồ sơ hoàn công, biên bản bàn giao (`005-construction` FR-073 đến FR-075). Đợt 4: công việc thi công, lỗi cần sửa, vi phạm HSE, hồ sơ QA/QC, yêu cầu nguồn lực, đợt QS (`005-construction` FR-076 đến FR-080). Đợt 5 (`002-crm-sales` FR-046 đến FR-052): Lead, cơ hội, báo giá, khảo sát, gói thầu, hồ sơ năng lực. Loại hồ sơ chưa tới đợt giữ cách xóa hiện tại.
- **FR-027** (Partial: đã giao cho nhật ký công trường, phụ lục hợp đồng, nghiệm thu, hoàn công, bàn giao, sáu loại hồ sơ công trường, lead, cơ hội, báo giá, khảo sát, gói thầu và hồ sơ năng lực, còn các loại hồ sơ khác): Lưu trữ, khôi phục và xóa vĩnh viễn là ba quyền riêng trong ma trận vai trò. Mặc định, vai trò đang có quyền quản lý loại hồ sơ đó được lưu trữ và khôi phục; chỉ SUPER_ADMIN và ADMIN được xóa vĩnh viễn (quyết định ủy quyền, mở rộng từ biên bản 03/10). Hồ sơ đã khóa có thể cần thêm quyền duyệt của loại hồ sơ đó (nhật ký công trường: `005-construction` FR-070, phụ lục hợp đồng theo `007-finance` FR-040, nghiệm thu và hoàn công theo `005-construction` FR-074; lỗi, HSE, QA/QC, nguồn lực và QS theo `005-construction` FR-077). Lưu trữ bắt buộc ghi lý do (biên bản 19/11). Nhật ký hệ thống ghi người, thời điểm, lý do, hạn khôi phục và trạng thái trước đó cho cả ba thao tác. Đầu việc phòng ban (`001-projects` FR-097) có ba quyền riêng `work.packages.archive`, `.restore` và `.purge`; lý do lưu trữ chưa có.
- **FR-028** (Implemented cho nhật ký công trường, phụ lục hợp đồng, nghiệm thu, hoàn công, bàn giao, công việc phòng ban, lead, cơ hội, báo giá, khảo sát, gói thầu và hồ sơ năng lực): Cài đặt chung có số ngày được khôi phục, mặc định 30, nhận 1 đến 365. Mỗi bản ghi lưu hạn khôi phục tại lúc lưu trữ, nên đổi cài đặt chỉ áp dụng cho lần lưu trữ sau (issue #615 N2). Hết hạn thì không khôi phục được; bản ghi vẫn nằm trong lưu trữ cho tới khi người có quyền xóa vĩnh viễn xác nhận. Riêng công việc phòng ban giữ cách tự dọn đã giao, theo hạn lưu trên từng bản ghi. Các điểm về quyền mặc định, lý do, hết hạn và khoảng 1 đến 365 là quyết định ủy quyền ngày 22/12/2026. **Partial** ([#739](https://github.com/daonguyen1610/Nihome31042025/issues/739), đã viết API và giao diện): Khách hàng là ngoại lệ, không có hạn khôi phục. Nguồn đối chiếu và lý do ở `002-crm-sales` FR-056. Các loại đã giao giữ nguyên quy tắc trên.
- **FR-029** (Partial: đã giao nhóm 1 đến 5): Lưu trữ áp dụng cho hồ sơ nghiệp vụ đang có thao tác xóa, theo từng đợt. (1) Nhật ký công trường. (2) Phụ lục hợp đồng. (3) Biên bản nghiệm thu, biên bản bàn giao, hồ sơ hoàn công. (4) Công việc thi công, lỗi cần sửa, vi phạm HSE, hồ sơ QA/QC, yêu cầu nguồn lực, đợt QS. (5) Lead, cơ hội, báo giá, khảo sát, gói thầu, hồ sơ năng lực (`Implemented`; `002-crm-sales` FR-046 đến FR-052). (6) Khách hàng, nhà cung cấp, hợp đồng, hồ sơ pháp lý, gói việc và công việc phòng ban. Ngoài phạm vi gồm đề nghị thanh toán và phiếu phát sinh vì không có thao tác xóa, hồ sơ thiết kế theo Góp ý v2 mục 7, dự án theo DEC-08, nhật ký hệ thống theo FR-021, nội dung website, dữ liệu chuẩn và tài khoản. Quyết định theo ủy quyền ngày 23/12/2026.
- **FR-029a** (Partial, còn kiểm tra trên hệ thống chạy): PR đầu đợt 6 của [#739](https://github.com/daonguyen1610/Nihome31042025/issues/739) áp dụng FR-010, FR-022 và FR-027 cho Khách hàng. Lưu trữ và khôi phục giữ trạng thái quan hệ. Khách hàng không có hạn khôi phục (ngoại lệ của FR-028) và không vào tác vụ tự dọn. Bảng ảnh hưởng và xác nhận xóa vĩnh viễn chỉ dùng cho bản đã lưu trữ. Điều kiện, phạm vi và nguồn đối chiếu ở `002-crm-sales` FR-053 đến FR-057.
- **FR-023** (Implemented; Quyết định ủy quyền 28/12/2026): Mỗi luồng có tối đa 3 bước duyệt sau khi người lập gửi (`MaxApprovalSteps = 3`, Góp ý v2 dòng 269). Bước Lập không tính vào giới hạn. Riêng luồng chuyển giai đoạn gói thầu `tenders/advance-stage` có số bước bằng số giai đoạn thầu (FR-005).
- **FR-024** (Implemented): Việc giao, nhắc và thao tác trong nghiệp vụ MUST đi theo quyền, không theo mã vai trò hay phòng ban, trừ bước duyệt của luồng (hiến pháp, Principle X; #634, đảo ngày 18/12/2026). Mặc định cấp đúng cho người đang làm việc đó:

  | Quyền | Dùng cho | Mặc định |
  |---|---|---|
  | `approval.material-requests.over-limit` | Duyệt yêu cầu vật tư vượt hạn mức A | BGĐ |
  | `proc.purchasing.be-buyer` | Có tên trong danh sách người mua hàng, chủ dòng hợp đồng, chủ RFQ | Cung ứng |
  | `finance.cashflow.view` | Xem và xuất dòng tiền dự án mình quản lý | PM, Kế toán, Trưởng bộ phận Tài chính, BGĐ |
  | `finance.cashflow.view.all` | Mở rộng phạm vi ra mọi dự án, vẫn cần quyền xem. Cả hai quyền chỉ cấp mặc định một lần (#753, quyết định theo ủy quyền của NICON, 24/12/2026) | Kế toán, Trưởng bộ phận Tài chính, BGĐ |
  | `finance.profit.view` | Xem lãi lỗ và chi phí so với BOQ của dự án mình quản lý | PM, Kế toán, Trưởng bộ phận Tài chính, BGĐ |
  | `finance.profit.view.all` | Mở rộng phạm vi ra mọi dự án, vẫn cần quyền xem. Cả hai quyền chỉ cấp mặc định một lần (#753, 29/12/2026) | Kế toán, Trưởng bộ phận Tài chính, BGĐ |
  | `finance.payments.be-accountant` | Có tên trong danh sách kế toán phụ trách | Kế toán |
  | `operations.all-design-records.manage` | Thao tác hồ sơ thiết kế của dự án mình không phụ trách | chỉ quản trị |
  | `permit.all-checklists.manage` | Thao tác hồ sơ pháp lý của dự án mình không phụ trách | chỉ quản trị |
  | `approval.delegations.manage-all` | Tạo và thu hồi ủy quyền của người khác | chỉ quản trị |
  | `approval.schedule.approve` | Duyệt tiến độ tổng trước khi ký | Trưởng bộ phận Kinh doanh |
  | `work.packages.receive-overdue` | Nhận nhắc việc quá hạn lần hai | Trưởng bộ phận |
  | `work.packages.lead-department` | Phụ trách gói việc của phòng: kế hoạch đấu thầu tự tạo | Trưởng bộ phận |
  | `work.packages.review-finance` | Rà soát tài chính gói thầu | Kế toán, Trưởng bộ phận Tài chính |
  | `work.packages.manage-all` | Thao tác mọi gói việc phòng ban | chỉ quản trị |
  | `work.packages.approve-price` | Duyệt báo giá đầu vào và BOQ dự thầu (`001-projects` FR-099) | Trưởng bộ phận Cung ứng, PM |
  | `work.packages.archive`, `work.packages.restore` | Lưu trữ, khôi phục đầu việc phòng ban (`001-projects` FR-097) | Vai trò đang giữ `work.packages.manage` lúc nâng cấp |
  | `work.packages.purge` | Xóa vĩnh viễn đầu việc phòng ban (`001-projects` FR-097) | chỉ quản trị |
  | `construction.rfis.assign` | Phân RFI và việc sửa bản vẽ trong hàng chờ | Trưởng bộ phận Thiết kế |
  | `construction.rfis.answer` | Được giao trả lời RFI | nhóm thiết kế |
  | `analytics.kpi.exclusions.approve-any` | Duyệt loại trừ KPI của mọi dự án | BGĐ |

  Vai trò hệ thống `ADMIN` và `SUPER_ADMIN` giữ mọi quyền. Hàng chờ RFI cần đúng một người nhận, nên không tính hai vai trò này. Gói việc phòng ban vẫn dùng phòng ban làm phạm vi xem và làm việc (chủ sở hữu chốt 13/12/2026). Theo `001-projects` FR-097 (quyết định ngày 28/12/2026), cùng phòng ban không còn đủ để thao tác một đầu việc, và nhóm gắn Dự án không mở quyền xem theo phòng của đầu việc.

- **FR-025** (Implemented): Mỗi bước của luồng duyệt MUST có tên, thời hạn xử lý (giờ) và vai trò hoặc nhóm vai trò được duyệt (chọn nhiều, không chọn ADMIN hay SUPER_ADMIN). Khi gửi duyệt, người gửi MUST chọn một người đang hoạt động thuộc các vai trò đó và mở được hồ sơ; người ấy duyệt xong là bước hoàn tất. Màn sửa luồng MUST có ô tìm kiếm vai trò trong từng bước, hai tab Nhóm vai trò và Vai trò, thẻ bỏ nhanh các mục đã chọn và dòng tên những người đủ điều kiện, không ghi số người. Hệ thống MUST NOT tự chọn người thay người gửi. Không còn quyền cùng duyệt hay tuỳ chọn "mọi người đều duyệt".
- **FR-026** (Implemented): Mỗi mục đang chặn xóa trong hộp xem trước ảnh hưởng MUST có liên kết tới nơi xử lý nó khi có một trang xử lý được; khi mục có trang chi tiết (phiếu kho, báo giá, vai trò, hồ sơ thiết kế), liên kết mở thẳng trang chi tiết của từng bản ghi đang chặn (tối đa ba), còn lại mở trang danh sách (hàng đợi email duyệt, quy trình mua sắm, tài chính, khiếu nại, thiết bị, công trường, nhóm công việc, báo giá, đấu thầu, vai trò, người dùng, hồ sơ thiết kế và chính dự án). Máy chủ chọn liên kết theo mã mục (`DeletionImpactResolutions`), nên mục chặn mới chỉ thêm một dòng. Mục chỉ gỡ được trên chính bản ghi (trạng thái hồ sơ, nhóm vai trò hệ thống) không có liên kết.

- **FR-030** (Implemented). Ma trận có quyền `security.two-factor.required` (Bắt buộc xác thực hai lớp). Cấp mặc định cho `SUPER_ADMIN`, `ADMIN` và `BGD`. Hai vai trò hệ thống giữ quyền này. Người có quyền quản lý vai trò có thể cấp cho vai trò khác hoặc gỡ khỏi `BGD`. Khởi động lại vẫn giữ lần gỡ.
- **FR-031** (Implemented). Công tắc ở FR-033 nếu đã đặt thì quyết định tài khoản có bắt buộc xác thực hai lớp hay không. Công tắc chưa đặt thì theo quyền ở FR-030 của vai trò. Sau khi mật khẩu đúng, tài khoản bắt buộc đã cài nhập mã, tài khoản bắt buộc chưa cài thiết lập Microsoft Authenticator. Tài khoản hết yêu cầu đăng nhập bằng mật khẩu dù đã cài ứng dụng. Ứng dụng dùng mã TOTP 6 số theo RFC 6238 (SHA-1, 30 giây, cho lệch một bước). Mỗi mã dùng một lần. Màn cài hiện mã QR và khóa nhập tay. Máy chủ cấp mã truy cập và mã làm mới sau khi mã xác thực hợp lệ. Phiếu nộp mã được mã hóa, hết hạn sau 10 phút, mất hiệu lực khi đổi mật khẩu, cài xong hoặc đặt lại. Chủ sản phẩm chọn Microsoft Authenticator trong [issue #745](https://github.com/daonguyen1610/Nihome31042025/issues/745#issuecomment-8000439096).
- **FR-032** (Implemented). Khi cài xong, màn hình hiện 10 mã khôi phục một lần. Mỗi mã có 10 ký tự ngẫu nhiên, được băm kèm salt và dùng một lần. Trình duyệt mở phiên sau khi người dùng xác nhận đã lưu mã. Sau lần đăng nhập bằng mã khôi phục, hệ thống báo số mã còn lại. Khi hết mã, người dùng nhờ người có quyền quản lý người dùng đặt lại.
- **FR-033** (Implemented). Người có quyền `users.manage` được bật hoặc tắt công tắc xác thực hai lớp trên mọi tài khoản, gồm tài khoản của chính mình và tài khoản Super Admin, Admin, Ban Giám đốc. Công tắc chưa đặt thì hiển thị theo quyền của vai trò, nên tài khoản đặc quyền mặc định bật. Tự bật cho mình thì phải xác nhận vì phiên đang dùng kết thúc. Bật chỉ đổi cờ của tài khoản. Tắt cần xác nhận và xóa khóa, bước mã cuối, số lần sai và mã khôi phục. Các phiên đang mở vẫn dùng được. Ghi thay đổi vào nhật ký `users.two-factor.setting`.
- **FR-034** (Implemented). Máy chủ từ chối mã truy cập và mã làm mới có dấu phiên sai. Khi tài khoản bắt buộc xác thực hai lớp, máy chủ còn kiểm tra đã cài ứng dụng và phiên đã qua bước nhập mã. Mã truy cập lưu claim `amr=mfa`, mã làm mới lưu cờ `SecondFactorPassed`. Phiên chỉ dùng mật khẩu bị từ chối ở yêu cầu kế tiếp nếu tài khoản vừa được bật công tắc, đổi vai trò hoặc cấp quyền bắt buộc.
- **FR-035** (Implemented). Khi mất điện thoại hoặc hết mã khôi phục, người khác có quyền `users.manage` đặt lại xác thực hai lớp. Thao tác xóa cài đặt ứng dụng và mã khôi phục, kết thúc mọi phiên, giữ nguyên cờ bắt buộc riêng của tài khoản và ghi nhật ký `users.two-factor.reset`. Người vận hành có thể khôi phục quyền truy cập theo hướng dẫn ở `docs/application_developer.md` khi không còn ai đặt lại được.
- **FR-036** (Implemented). Mỗi lần nhập sai mã TOTP hoặc mã khôi phục tính vào giới hạn ở FR-001 và giới hạn 10 lần sai trong 15 phút cho mỗi tài khoản từ mọi mạng. Giới hạn thứ hai chỉ chặn bước nhập mã và tự mở sau 15 phút. Mã đúng đặt lại số lần sai liên tiếp khi bộ đếm dưới 100. Từ 100 lần, hệ thống chỉ nhận mã khôi phục cho tới khi có người đặt lại xác thực hai lớp. Máy chủ mã hóa khóa bằng DataProtection, băm mã khôi phục và giữ cả hai ngoài nhật ký.
- **FR-037** (Implemented). Tên miền email mặc định là `nicon.vn`, giới hạn mặc định tắt. Khi bật, phần sau dấu `@` cuối cùng phải trùng tên miền, không phân biệt hoa thường. Email trống hoặc dùng tên miền con bị từ chối. Quy tắc áp dụng cho mọi tài khoản khi tạo, đổi địa chỉ email, đăng nhập, nộp mã hai lớp, gia hạn và dùng mã truy cập. Chỉ báo lý do từ chối đăng nhập sau khi kiểm tra mật khẩu đúng và tài khoản hoạt động. Luồng đặt lại mật khẩu vẫn gửi OTP như FR-001 vì bước này chưa mở phiên. Người có quyền `system.settings.view` xem cài đặt. Người có quyền `system.settings.manage` xem trước danh sách tài khoản đang hoạt động sẽ bị chặn theo tên miền đã nhập và lưu sau khi xác nhận nếu bật giới hạn hoặc đổi tên miền khi đang bật. Máy chủ bỏ khoảng trắng hai đầu, đổi về chữ thường và chỉ nhận tên máy chủ có dấu chấm, tối đa 253 ký tự và không có `@`. Để lưu với giới hạn bật, email của người lưu và của ít nhất một tài khoản đang hoạt động có quyền `users.manage` phải khớp tên miền. Khi kiểm tra tài khoản Super Admin cuối cùng, máy chủ chỉ tính tài khoản đáp ứng quy tắc email nếu giới hạn đang bật. Nhật ký `settings.company-email-domain` ghi giá trị cũ và mới.
- **FR-038** (Implemented). Máy chủ cấp mã truy cập có hạn 60 phút và mã làm mới dùng một lần có hạn 30 ngày theo cấu hình mặc định. Khi mở hoặc gia hạn phiên, máy chủ đặt mã làm mới vào cookie `nicon_refresh` loại HttpOnly, `SameSite=Strict`, đường dẫn `/api/auth`, nên mã này không bị Safari cắt còn 7 ngày và JavaScript không đọc được. Trình duyệt chỉ giữ mã truy cập. Máy chủ vẫn kiểm tra FR-034 và FR-037.
- **FR-039** (Implemented). Khi API trả `401`, các yêu cầu cùng phiên dùng chung một lần gia hạn. Các thẻ dùng Web Locks nếu có và đọc lại cookie để dùng mã mới nhất. Mỗi yêu cầu chỉ gửi lại một lần, giữ các phần tệp đã tải và bỏ qua yêu cầu đã hủy. Quy tắc này không áp dụng cho đăng nhập, xác thực hai lớp, gia hạn, đăng xuất hoặc đặt lại mật khẩu. Lỗi mạng và lỗi máy chủ giữ nguyên phiên.
- **FR-040** (Implemented). Khi máy chủ từ chối gia hạn, trình duyệt xóa phiên và nhớ trang cần mở khi chuyển đến `/login`. Trang này kiểm tra phiên trước khi hiện biểu mẫu. Nếu phiên còn hiệu lực, người dùng trở lại trang cần mở hoặc vào `/admin` hay `/profile` như khi đăng nhập. Mỗi yêu cầu lấy mã truy cập từ cookie. Máy chủ đặt thêm cookie đánh dấu `nicon_session` (không chứa bí mật). Khi cookie mã truy cập mất mà còn cookie đánh dấu, trang cần đăng nhập và `/login` thử gia hạn một lần. Người chưa đăng nhập không phát sinh yêu cầu gia hạn. Web và API chạy cùng một địa chỉ. Thẻ đang mở kiểm tra lại khi người dùng quay lại để nhận biết việc đăng xuất hoặc đổi tài khoản ở thẻ khác.

Theo Nguyên tắc I của hiến pháp, [ý kiến mới của chủ sản phẩm trong issue #745](https://github.com/daonguyen1610/Nihome31042025/issues/745#issuecomment-8000830443) quyết định phạm vi giao. Góp ý v2 mục N-04 yêu cầu đăng nhập Google Workspace và xác thực hai lớp cho Admin và Ban Giám đốc. Đăng nhập Google Workspace chuyển sang mục `Target`. Quyền bắt buộc ở N-04 được giữ và chủ sản phẩm bổ sung công tắc từng tài khoản. Quy tắc cũ yêu cầu nhập mã sau khi đã cài dù vai trò bị gỡ quyền. FR-031 thay quy tắc đó bằng yêu cầu hiện tại của vai trò hoặc công tắc. Danh sách việc ở cuối Góp ý v2 yêu cầu chuyển email cá nhân sang email công ty. FR-037 cho phép bật giới hạn sau khi chuyển email.

Phê duyệt đẩy và đăng nhập Microsoft Entra cần tenant Microsoft và đăng ký ứng dụng, chưa thuộc phạm vi giao. OTP qua email không tính là yếu tố thứ hai, vì email đã đặt lại được mật khẩu (NIST SP 800-63B).

Quyết định ủy quyền (NICON cho phép), ngày 23 và 24/12/2026:

| Quyết định | Nguồn tham chiếu |
|---|---|
| Người có quyền quản lý người dùng tắt được cho mọi tài khoản, kể cả của mình | Yêu cầu của chủ sản phẩm ngày 24/12/2026 ([issue #745](https://github.com/daonguyen1610/Nihome31042025/issues/745)). Thay đề xuất khóa bật theo Góp ý v2 N-04: tài khoản đặc quyền vẫn bật mặc định |
| Giới hạn tên miền mặc định tắt | Góp ý v2 dòng 107: nhân viên còn dùng email cá nhân |
| Lý do chặn tên miền chỉ hiện sau mật khẩu đúng | https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html |
| Không tự tạo lại mã khôi phục, báo số còn lại | https://pages.nist.gov/800-63-4-Implementation-Resources/account-recovery/index.html |
| Giới hạn theo tài khoản và mốc 100 lần | https://pages.nist.gov/800-63-4/sp800-63b.html, https://www.rfc-editor.org/rfc/rfc4226#section-7.3 |
| Phiên đang mở bị từ chối ngay khi tài khoản không còn đủ điều kiện | Máy chủ kiểm tra điều kiện của phiên ở từng yêu cầu theo FR-034 và FR-037 |

#### Phiếu nhân sự nội bộ PH-14 (#757)

QT-11 và ma trận duyệt trong Bộ quy trình ngày 19/11/2026 (dòng 300 đến 306 và 333) quy định người lập, người kiểm tra và người duyệt. Khi luồng trong mẫu ISO cũ khác với Bộ quy trình, áp dụng Bộ quy trình. Ba loại phiếu dùng chung mẫu PH-14 (PRD v2, dòng 54 và 306). Trình tạo loại phiếu theo cấu hình (N-10) nằm ngoài phạm vi #757.

- **FR-041** (Implemented). Ma trận quyền có các quyền sau. Máy chủ cấp quyền mặc định một lần cho cả cơ sở dữ liệu mới và đang dùng. Khi quản trị viên thu hồi quyền, khởi động lại không cấp lại. Vai trò HCNS được cấp một lần quyền `work.packages.view` để mở Việc của tôi và Ủy quyền duyệt, và `work.packages.progress` để tự lập việc cho mình (`009-reports-kpi` FR-032); thu hồi rồi thì khởi động lại không cấp lại. Hai vai trò hệ thống giữ mọi quyền. Ngoài cấu hình bước duyệt, máy chủ và giao diện chỉ xét quyền, không xét mã hay tên vai trò hoặc phòng ban.

  | Quyền | Dùng cho | Mặc định |
  |---|---|---|
  | `hr.requests.view` | Xem phiếu của mình và phiếu mình tham gia | Mọi vai trò nghiệp vụ |
  | `hr.requests.create` | Lập đơn nghỉ phép, nghỉ việc | Mọi vai trò nghiệp vụ |
  | `hr.recruitment.create` | Lập đề nghị tuyển dụng | Trưởng bộ phận (`DEPT_HEAD`) |
  | `hr.requests.view.all` | Xem mọi phiếu nhân sự | HCNS (`HR`), trưởng phòng HCNS, BGĐ (`BGD`) |
  | `hr.leave.manage-approved` | Hủy hoặc trả lại đơn nghỉ phép đã duyệt | HCNS (`HR`) |
  | `hr.resignations.manage` | Đổi người nhận bàn giao, ghi quyết định, hủy đơn nghỉ việc đã duyệt | HCNS và trưởng phòng HCNS |
  | `hr.resignations.confirm-access` | Xem đơn nghỉ việc đã duyệt, xác nhận đã gỡ quyền Drive | Chỉ quản trị |

- **FR-042** (Implemented). Mở trang và xem phiếu cần quyền `hr.requests.view`. Quyền `hr.requests.view.all` mở mọi phiếu. Quyền `hr.leave.manage-approved` mở đơn nghỉ phép đã duyệt. Quyền `hr.resignations.manage` và `hr.resignations.confirm-access` mở đơn nghỉ việc đã duyệt. Ngoài các phạm vi này, chỉ người lập, người được chọn ở bước hiện tại hoặc bước đã qua, người được ủy quyền ở bước hiện tại và người nhận bàn giao của đơn nghỉ việc đã duyệt được xem phiếu tương ứng. Danh sách, chi tiết và lịch sử duyệt thay cùng phạm vi. Máy chủ trả `403` khi thiếu quyền thao tác, `404` khi mở phiếu ngoài phạm vi (Bộ quy trình, dòng 346).
- **FR-043** (Implemented). Ba luồng `approve` theo FR-005 mặc định bắt đầu bằng bước Hành chính nhân sự kiểm tra (`HR`, `DEPT_HEAD:HR`). Cả ba luồng yêu cầu người duyệt có `hr.requests.view`. Bước hai của `hr.recruitment` và `hr.resignation` là Ban Giám đốc phê duyệt (`BGD`). Bước hai của `hr.leave` là Trưởng bộ phận hoặc Ban Giám đốc duyệt (`DEPT_HEAD`, `BGD`). Màn sửa luồng và máy chủ chấp nhận `DEPT_HEAD` không kèm phòng ở luồng này. Nếu người xin nghỉ phép là trưởng bộ phận hoặc thuộc diện duyệt theo cấu hình bước cuối, bước đó loại vai trò trưởng bộ phận khỏi danh sách người duyệt.
- **FR-044** (Implemented). Tạo phiếu là gửi ngay. Mỗi lần gửi, người lập chọn một người cho từng bước theo FR-025, có `hr.requests.view`, khác người lập và không trùng giữa các bước. Máy chủ chặn gửi khi thiếu luồng hoặc luồng đang tắt. Nếu có bước không ai đủ điều kiện, máy chủ chặn gửi và nêu tên bước. Phiếu có mã tăng dần `NS-YYYY-NNNN` và bắt buộc ghi lý do tối đa 2.000 ký tự. Máy chủ kiểm tra mọi quy tắc theo FR-002 và FR-013, lấy ngày hôm nay theo giờ công ty (`DisplaySettings.TodayAsync`).
- **FR-045** (Implemented). Đề nghị tuyển dụng ghi phòng ban (chỉ để hiển thị), vị trí tối đa 200 ký tự, số lượng từ 1 đến 999, lý do tuyển (dự phòng, thay thế, thời vụ, cộng tác viên), thời gian làm việc (toàn thời gian, bán thời gian, thời vụ), ngày cần người từ hôm nay và yêu cầu ứng viên bắt buộc, tối đa 4.000 ký tự. Phiếu không tạo hay sửa vị trí và hồ sơ ứng tuyển trên website (`JobPosition`, `JobApplication`, FR-016).
- **FR-046** (Implemented). Ngày bắt đầu nghỉ phép không trước hôm nay. Ngày kết thúc không trước ngày bắt đầu. Khoảng nghỉ tối đa 366 ngày tính cả hai đầu. Người làm thay là một người khác đang hoạt động. Máy chủ từ chối nếu trùng dù một ngày với đơn nghỉ phép khác của cùng người đang chờ, bị trả lại hoặc đã duyệt. Trên cơ sở dữ liệu quan hệ, máy chủ kiểm tra trùng và ghi đơn trong cùng giao dịch `Serializable`. Quy tắc giao dịch này cũng áp dụng cho giới hạn một đơn nghỉ việc ở FR-049.
- **FR-047** (Implemented). Ngày làm việc từ thứ Hai đến thứ Bảy, trừ ngày lễ đang bật trong Danh mục ngày nghỉ lễ Việt Nam. ADMIN thêm ngày, đổi ngày hoặc tắt mục trong Dữ liệu chuẩn. Chi tiết đơn đếm ngày làm việc trong toàn bộ khoảng nghỉ, tính cả ngày đầu và ngày cuối. Kiểm tra ủy quyền dùng cùng lịch và chỉ xét từ hôm nay. Người có quyền duyệt theo `ApprovalDelegationRules.IsApprovalRight` hoặc có vai trò ở một bước của luồng đang bật phải ủy quyền khi nghỉ phép từ một ngày làm việc nếu có người đủ điều kiện nhận. Người nhận phải là người khác đang hoạt động, có vai trò ngoài hệ thống và đủ mọi quyền duyệt của người nghỉ. Nếu không có ai đủ điều kiện, máy chủ cho gửi và duyệt. Chi tiết phiếu báo tình trạng này cho người lập và người duyệt. Máy chủ kiểm tra ủy quyền khi gửi, gửi lại và duyệt bước cuối. Mỗi ngày phải có ít nhất một ủy quyền của người nghỉ chưa bị thu hồi, có hiệu lực hôm đó, người nhận vẫn hoạt động và phạm vi bao gồm ít nhất một loại hồ sơ cần duyệt. Chỉ ủy quyền xử lý khiếu nại thì không đủ. Thiếu ngày nào thì chặn thao tác với mã `HR_LEAVE_DELEGATION_REQUIRED` và dẫn tới `/admin/approval-delegations`.
- **FR-048** (Implemented). Phiếu chờ kiểm tra hoặc chờ duyệt (`Pending`) giữ chuỗi đã chọn và bước hiện tại. Chỉ người được chọn ở bước hiện tại hoặc người được ủy quyền hợp lệ cho `HrRequest` được quyết định. Máy chủ kiểm tra lại điều kiện của bước và quyền `hr.requests.view` của người được chọn cả khi có người duyệt thay. Người thực hiện không được quyết định phiếu mình lập hoặc duyệt hai bước trong cùng lần gửi, kể cả khi duyệt thay. Người được chọn ở bước khác cũng không được duyệt thay bước hiện tại. Duyệt chuyển bước, hết bước thì phiếu thành `Approved`. Trả lại (`Returned`) và từ chối (`Rejected`) đều cần lý do. Chỉ người lập được sửa phiếu trả lại, chọn lại cả chuỗi và gửi từ bước đầu. Người lập chỉ được rút (`Withdrawn`) khi phiếu ở `Pending` hoặc `Returned`. Nếu `RowVersion` đã đổi, máy chủ trả `409` và giữ kết quả đã lưu. Người có `hr.leave.manage-approved` được hủy hoặc trả lại đơn nghỉ phép đã duyệt của người khác. Cả hai thao tác cần lý do dài tối đa 1.000 ký tự. Hủy chuyển đơn sang `Withdrawn` và ghi sự kiện `cancel`. Trả lại chuyển đơn sang `Returned` và ghi sự kiện `return`. Ứng dụng lưu thông báo cho người lập cùng lần lưu trạng thái và lịch sử. Người lập kiểm tra các ủy quyền còn hiệu lực và thu hồi những ủy quyền không còn cần dùng.
- **FR-049** (Implemented). Mỗi người chỉ có một đơn nghỉ việc đang mở (chờ duyệt, bị trả lại hoặc đã duyệt nhưng chưa ghi `AccessLockedAt`). Ngày làm việc cuối cùng từ hôm nay trở đi. Màn hình hiện số ngày báo trước để HCNS kiểm tra. Máy chủ không áp mức tối thiểu. Khi duyệt bước đầu, người kiểm tra phải chọn người nhận bàn giao đang hoạt động, khác người nghỉ và có `work.packages.lead-department`. Người có `hr.resignations.manage` được đổi người nhận trước khi tác vụ chuyển việc lần đầu và trước khi ghi nhận khóa tài khoản. Họ có thể hủy đơn đã duyệt trước khi ghi nhận khóa nếu ghi lý do. Đơn chuyển thành `Withdrawn` và lưu sự kiện `cancel`. Người nghỉ không được đổi người nhận, ghi quyết định, hủy đơn đã duyệt hoặc xác nhận gỡ quyền Drive trên đơn của mình. Máy chủ cũng loại các thao tác này khỏi danh sách được phép.
- **FR-050** (Implemented). Sau khi duyệt đơn nghỉ việc, chi tiết hiện các việc đang mở mà người nghỉ được giao trong Việc của tôi (quan hệ `Assigned`). Danh sách còn hiện hồ sơ chờ người nghỉ duyệt và gói việc đang hoạt động do họ phụ trách; nhóm việc cá nhân (`009-reports-kpi` FR-032) chỉ hiện khi còn việc đang mở giao cho người khác. Người nghỉ thấy mã, tên và liên kết của mọi mục. Người nhận bàn giao và người có `hr.resignations.manage` thấy mã, tên và liên kết của việc và gói việc (danh sách bàn giao BB-13). Hồ sơ chờ duyệt được đọc theo quyền của người nghỉ nên người khác chỉ thấy số lượng. Hai nhóm hồ sơ chờ duyệt và gói việc chỉ để theo dõi, không tự chuyển và không cản ghi quyết định. Người có `hr.resignations.manage` ghi số và ngày quyết định. Ngày quyết định từ ngày gửi đơn đến hôm nay. Nếu còn việc được giao đang mở và chưa đến ngày làm việc cuối cùng, máy chủ từ chối ghi. Phiếu lưu người ghi quyết định.
- **FR-051** (Implemented). Mỗi giờ, tác vụ xử lý đơn nghỉ việc đã duyệt, chưa ghi nhận khóa tài khoản và đã đến hoặc qua ngày làm việc cuối cùng. Trong giao dịch, tác vụ kiểm tra lại trạng thái và phiên bản đơn. Nếu người nhận không còn hoạt động hoặc mất quyền phụ trách gói việc của phòng, tác vụ báo cho người có `hr.resignations.manage`, bỏ qua chuyển việc và vẫn xử lý khóa. Chỉ chuyển việc phòng ban không gắn KPI, ở trạng thái `Planned` hoặc `InProgress`, khi người nhận khác người duyệt việc, đáp ứng điều kiện của phòng và điều kiện tham gia dự án đối với việc pháp lý. Chỉ chuyển việc thiết kế đang mở khi người nhận là thành viên đang hoạt động của dự án và việc chưa chờ duyệt hoặc được duyệt. Lịch sử việc ghi người duyệt cuối của đơn. Sự kiện trên đơn ghi hệ thống thực hiện. Việc còn lại vẫn hiện để giao lại. Khi đơn được duyệt, người nhận bàn giao và người có `hr.resignations.manage` được báo. Sau khi khóa, nếu còn việc mở thì người có quyền đó được báo số việc cần giao lại.
  - (Implemented, #950) Công việc thi công chưa xong đứng tên người nghỉ cũng được chuyển, theo điều kiện ở `001-projects` FR-106.
- **FR-052** (Implemented). Khi đã qua ngày làm việc cuối cùng, tác vụ khóa tài khoản (`IsActive=false`), thu hồi mã làm mới và ghi `AccessLockedAt`, không chờ quyết định. Tác vụ báo cho người nhận bàn giao, người có `hr.resignations.manage` và người có `hr.resignations.confirm-access`. Áp dụng cùng quy tắc bảo vệ như ở Người dùng. Nếu là Super Admin hoạt động cuối cùng, ghi nhật ký và bỏ qua. Phiếu không cản thao tác khóa tại Người dùng. Nếu tài khoản đã bị khóa thủ công, khi qua ngày làm việc cuối cùng tác vụ chỉ ghi `AccessLockedAt`. Các lần chạy sau bỏ qua đơn đã ghi mốc này kể cả khi tài khoản được mở lại. Sau khi khóa, người có `hr.resignations.confirm-access` xác nhận thủ công đã gỡ quyền Drive trong khi chờ #744. Phiếu lưu người và thời điểm xác nhận.
- **FR-053** (Implemented). Phiếu nhân sự là nguồn `HrRequest` trong Chờ tôi duyệt và Ủy quyền duyệt. Ứng dụng báo cho người được chọn khi đến lượt và cho người lập sau mỗi quyết định. Nhật ký thao tác theo FR-012. Lịch sử phiếu ghi lần gửi, gửi lại, duyệt, trả lại, từ chối, rút, hủy, đổi người nhận, ghi quyết định, chuyển việc, khóa tài khoản và xác nhận gỡ quyền Drive. Mỗi lần ghi có thời điểm, người thực hiện hoặc hệ thống, ghi chú và tên người được duyệt thay nếu có. Thay đổi nhiều bản ghi nằm trong một giao dịch. Chạy lại không ghi trùng. Phiếu không có thao tác xóa hay lưu trữ. Không được xóa người dùng còn được phiếu hoặc lịch sử tham chiếu.
- **FR-054** (Implemented). Mục Phiếu nhân sự (`/admin/hr-requests`) nằm cạnh Việc của tôi. Danh sách tìm theo mã phiếu hoặc tên người lập. Mỗi thẻ trạng thái hiện số phiếu được phép xem theo từ khóa và loại đã chọn. Máy chủ tính số đếm, lọc và trả từng trang. URL lưu từ khóa, loại, trạng thái và trang. Danh sách dùng bảng trên màn hình từ 640 px và thẻ trên điện thoại. Người dùng có thể xóa bộ lọc khi không có kết quả. Nút chính Tạo phiếu chỉ liệt kê loại được lập. Hộp tạo và sửa theo từng loại dùng bộ chọn người duyệt chung. Chi tiết (`?id=`) hiện trạng thái và thao tác tiếp theo ngay đầu trang, rồi đến nội dung, chuỗi duyệt, lịch sử có nhãn “duyệt thay” và phần bàn giao, quyết định, xác nhận Drive nếu có. Chọn người làm thay từ danh bạ nhân viên. `GET /hr-requests/people` chỉ trả người đủ điều kiện nhận bàn giao. Máy chủ trả các thao tác được phép. Nút xác nhận ghi rõ thao tác. Dùng định dạng ngày chung, không hiện ngày dạng ISO. Trang dùng được ở chiều rộng 390 px. FR-009 áp dụng cả cho tên nguồn ở Việc của tôi và Ủy quyền duyệt, tên luồng và nhãn quyền.

- **FR-055** (Implemented). Mục Phiếu nhân sự có hai thẻ Phiếu và Lịch nghỉ. URL lưu thẻ đang mở. Lịch tháng bắt đầu từ thứ Hai, tô vàng ngày lễ đang bật và ngày làm việc nằm trong đơn nghỉ phép chờ duyệt hoặc đã duyệt. Hai trạng thái có nhãn và kiểu viền riêng. Chọn một ngày để xem tên người nghỉ và mở phiếu được phép xem. Mẫu đơn giữ hai ô ngày, cho chọn ngày đầu và ngày cuối trên lịch, và hiện số ngày làm việc trong kỳ đã chọn. Lịch dùng được bằng bàn phím và ở chiều rộng 390 px. `GET /api/hr-requests/calendar` cần `hr.requests.view` và dùng phạm vi xem phiếu ở FR-042. Khoảng ngày gồm cả hai đầu, tối đa 62 ngày, định dạng `yyyy-MM-dd`. Khoảng sai trả `HR_CALENDAR_RANGE`. Máy chủ trả tên ngày lễ theo ngôn ngữ, đơn giao với khoảng ngày và danh sách ngày làm việc theo FR-047.
- **FR-056** (Implemented). Ngày nghiệp vụ tính theo múi giờ công ty trong Cài đặt: năm trong mã dự án, hợp đồng, báo giá, gói thầu, khảo sát, nhóm công việc và phiếu phát hành IFC; kỳ nộp của tỷ lệ trúng thầu; ngày ký hợp đồng do hệ thống tự ghi; ngày nhắc hợp đồng; ranh giới kỳ kế toán; ngày nhận hóa đơn; bộ lọc ngày của đề xuất vật tư và phiếu kho.
- **FR-057** (Implemented, issue #846). Trường chỉ có ngày (ngày ký, hạn nội bộ của hồ sơ thầu, hạn đợt thu, ngày cần, hạn hoàn thành và ngày hết hiệu lực của giấy phép) MUST được tính theo đúng ngày ghi trên đó ở mọi múi giờ. KPI của tháng đếm các trường này theo ngày lịch. Giấy phép đến hạn hôm nay là sắp đến hạn, từ ngày mai mới là quá hạn; giấy phép hết hiệu lực hôm nay vẫn còn hiệu lực đến hết ngày và nằm trong nhóm sắp hết hiệu lực (chốt 28/12/2026 theo ủy quyền). Báo cáo dự án lọc khoảng ngày đã chọn theo ngày công ty của thời điểm ghi báo giá, hợp đồng chưa có ngày ký và phụ lục được duyệt.
- **FR-058** (Implemented, issue #846). Trang cần đăng nhập MUST đợi tải xong múi giờ công ty rồi mới mở. Giá trị hiển thị kèm giờ MUST tính theo múi giờ công ty, kể cả khi đúng 00:00 UTC. Giờ bị bỏ khi chuyển sang giờ mùa hè MUST được báo lỗi, không được dời sang giờ khác. Nếu sau 10 giây vẫn không tải được Cài đặt, trang mở với múi giờ Việt Nam.
- **FR-059** (Implemented, issue #846). Mã dự án gợi ý mà người dùng không sửa MUST do máy chủ cấp lại lúc lưu, theo năm lúc lưu.

**Quyết định ủy quyền (NICON cho phép)** cho PH-14 theo kế hoạch #757

| Quyết định | Nguồn tham chiếu |
|---|---|
| Tính từ thứ Hai đến thứ Bảy và trừ ngày nghỉ lễ Việt Nam do ADMIN quản lý | Chủ sản phẩm xác nhận trên PR #811. Bộ quy trình dòng 290 có lịch duyệt sáng thứ Bảy |
| Không xin nghỉ cho ngày đã qua, không tính số ngày phép còn lại | Mẫu ISO NS3-M06 ghi khoảng nghỉ, lý do và người làm thay |
| Người lập không được rút phiếu đã duyệt. Người có quyền riêng được hủy hoặc trả lại đơn nghỉ phép đã duyệt của người khác. | Chủ sản phẩm xác nhận trên PR #811 |
| Bỏ hai trường giới tính và tình trạng hôn nhân | Mẫu ISO NS1-M01, phiếu yêu cầu tuyển dụng |
| Chọn trưởng bộ phận theo quyền để nhận bàn giao | NS3-M01 cho bàn giao cho trưởng phòng hoặc người được chỉ định. NS3-M02 ghi người giao và người nhận |
| Khóa tài khoản khi hết ngày làm việc cuối cùng | QT-11 bước 7 yêu cầu khóa tài khoản. NS3-M05 ghi ngày bắt đầu nghỉ việc |
| Không tải tệp quyết định, chưa lập biên bản thanh lý hợp đồng và bản cam kết sau nghỉ việc | QT-11 bước 7 và các mẫu ISO NS3-M05, NS3-M03, NS3-M04 |
| Chỉ thông báo trong ứng dụng, không thêm mẫu email | Kế hoạch #757, mục thông báo. FR-008 quy định cách mở phiếu từ thông báo |
| Hai vai trò hệ thống xem được mọi phiếu, dù Bộ quy trình chỉ nêu HCNS và BGĐ, đã chốt 28/12/2026 theo ủy quyền | Bộ quy trình dòng 346. Hiến pháp Principle X giữ quyền của vai trò hệ thống |
| Danh sách bàn giao trên màn hình thay biên bản BB-13 của bước nghỉ việc, đã chốt 28/12/2026 theo ủy quyền | QT-11 bước 7 ghi PH-14 và BB-13 |

#### Khung menu phòng ban (#952)

- **FR-060** (Implemented, #952): Bảy nhóm CRM, Thiết kế, Cung ứng, Tài chính, Pháp lý, Ban chỉ huy công trường và Phòng CM MUST có mục Tổng quan đứng đầu khi mục này được hiện theo FR-061. Các mục sau là trang chi tiết. Menu MUST giữ hai cấp: nhóm rồi trang. Bấm tên nhóm chỉ mở hoặc đóng nhóm, không tự chuyển trang. Sau đăng nhập, hệ thống vẫn mở trang chủ, không tự chọn Tổng quan theo phòng ban của tài khoản (trừ khi quay lại trang đang mở trước khi đăng nhập).
  - Implemented, #954. Nhóm CRM bỏ ba mục Lead, Cơ hội và Mẫu báo giá. Các tab thay thế được xét theo từng quyền khi tính mục chi tiết Khách hàng và Báo giá trong FR-061. Dự án đứng ngay sau Đấu thầu, mục Sổ hợp đồng mang tên Hợp đồng. Xem `002-crm-sales` FR-058 đến FR-060 và FR-065.
  - Góp ý: MoM dòng 17 (B4, B23), mỗi phòng ban mở ra là Tổng quan. Tham chiếu: [Procore Home](https://v2.support.procore.com/product-manuals/procore-home/) (tổng quan mọi dự án, bấm để mở trang chi tiết hơn). Kết luận: điều chỉnh. Giữ Tổng quan đứng đầu. Không thêm cấp menu Chi tiết vì `DESIGN.md` (Menu depth) chỉ cho hai cấp. Không tự chuyển trang để người dùng không mất dữ liệu đang nhập.
- **FR-061** (Implemented, #952): Một nhóm chỉ hiện khi menu có ít nhất một mục trang chi tiết người dùng được thấy; riêng mục Tổng quan MUST NOT làm nhóm hiện ra. Trong nhóm đang hiện, mục Tổng quan hiện khi người dùng có quyền xem ít nhất một ô số của nhóm, hoặc có `operations.projects.view` (quyền mở trang Dự án). Mở thẳng địa chỉ Tổng quan mà không đạt đúng điều kiện này thì trang MUST báo không có quyền và không gọi API số đếm hay dự án. Không tải được quyền thì trang cũng báo không có quyền. Địa chỉ Tổng quan của nhóm không tồn tại thì mở trang chủ. Menu, trang và API MUST NOT xét mã vai trò, phòng ban hay nhóm phòng ban của tài khoản. Không thêm quyền mới.
  - Góp ý: MoM dòng 17 và 106 (B4), người được phân quyền và có việc liên quan mới xem chi tiết, phạm vi theo phòng ban. Tham chiếu: [Procore, Permissions](https://v2.support.procore.com/en-gb/faq-what-are-permissions-in-procore-and-how-do-they-work) (mức None thì công cụ không hiện trong menu); [Odoo 19, Access rights](https://www.odoo.com/documentation/19.0/applications/general/users/access_rights.html) (quyền đặt theo ứng dụng và nhóm quyền). Kết luận: giữ phần "được phân quyền", từ chối phạm vi theo phòng ban vì trái Nguyên tắc X.
- **FR-062** (Implemented, #952): Tổng quan MUST gồm hai phần. (a) Ô đếm việc cần làm của nhóm, dùng chung nguồn với trang chủ (`009-reports-kpi` FR-021 đến FR-023). Người dùng chỉ thấy ô mình có quyền, số trên ô bằng số dòng của danh sách mở ra, và phạm vi dữ liệu của ô là phạm vi của chính danh sách đó. Khối không có ô nào thì không hiện. (b) Danh sách dự án người dùng được xem theo FR-063, gồm tên, mã, khách hàng, PM và trạng thái, mọi trạng thái, phân trang ở máy chủ. Người không có `operations.projects.view` không thấy phần (b) và trang không gọi API dự án. Mỗi phần có riêng trạng thái đang tải, lỗi tải kèm nút thử lại, và riêng phần (b) có trạng thái chưa có dự án. Tổng giá trị hợp đồng, phải thu và phải trả trên Tổng quan tài chính chưa thuộc #952; việc đó ở #961.
  - (Implemented, #961) Riêng Tổng quan của nhóm Tài chính kế toán (tên mới của nhóm Tài chính, `007-finance` FR-063) còn có phần tình hình hợp đồng, thu chi các dự án, khoản vay và việc thuế quá hạn theo `007-finance` FR-066 đến FR-069, FR-074 và FR-077. Người có quyền xem ít nhất một số trong các phần đó mở được trang và thấy mục Tổng quan của nhóm (bổ sung FR-061).
  - (Implemented, #957) Tổng quan Cung ứng có nút **Việc của tôi** và **Kế hoạch cung ứng** cho người có `work.packages.view`. Bộ lọc Cung ứng trong kế hoạch có thể bỏ. Trang chủ và Tổng quan dùng chung hai ô mới cho máy và nhân công chờ gắn hợp đồng và IFC chờ tôi xác nhận. Mỗi ô dùng quyền, phạm vi và trạng thái của danh sách mở ra. Xem `006-procurement-boq` FR-072 và FR-074.

| Nhóm | Ô đếm (khối của trang chủ) | Bấm một dự án thì mở |
|---|---|---|
| CRM | Dự án, Kinh doanh | Trang Dự án |
| Thiết kế | Hồ sơ thiết kế Đang chạy, Tạm dừng | Trang Dự án |
| Cung ứng | Cung ứng | Quản lý cung ứng của dự án đó |
| Tài chính | Tài chính | Thu chi của dự án đó, khi người dùng được ghi ở trường Quản lý dự án hoặc có `finance.cashflow.view.all` |
| Pháp lý | Giấy phép | Danh sách giấy phép của dự án đó |
| Ban chỉ huy công trường | Thi công, Nghiệm thu | Vận hành công trường của dự án đó |
| Phòng CM | Thi công, Nghiệm thu | Kế hoạch tiến độ của dự án đó |

Khi người dùng không có quyền mở trang đích, dòng mở trang Dự án (`/admin/operational-projects/:id`).

  - Góp ý: MoM dòng 17, 64, 73, 80, 83, mỗi mảng có Tổng quan mọi dự án và trang chi tiết từng dự án. Tham chiếu: [Procore, Project Overview](https://support.procore.com/products/online/user-guide/project-level/project-overview/tutorials/about-the-project-overview) (chỉ thấy mục đang mở của công cụ mình có quyền). Kết luận: điều chỉnh. Trang Procore này ghi số đếm gồm mọi mục, còn danh sách chỉ hiện mục người xem được vào. Nihome giữ hai số bằng nhau theo `009-reports-kpi` FR-021.
- **FR-063** (Implemented, #952): Người dùng MUST chỉ thấy dự án mình là PM, người tạo hoặc thành viên đội đang hoạt động, trừ khi có `operations.projects.view.all` (`001-projects` FR-004). Danh sách dự án trên Tổng quan MUST dùng đúng phạm vi này ở máy chủ. Trang đích và ô đếm theo phạm vi của phân hệ sở hữu, gồm quyền xem tất cả riêng và quyền xem khi được ủy quyền duyệt. ADMIN cấp quyền xem tất cả trong ma trận vai trò. Danh mục dùng chung (nhà cung cấp, thiết bị, định mức, hồ sơ năng lực) không thuộc dự án nào. Gói thầu có trước khi có dự án nên theo quyền xem riêng của phân hệ.
  - Góp ý: MoM dòng 18 (B17), ai được phân công dự án nào mới thấy dự án đó. Tham chiếu: [Procore, Portfolio permissions](https://support.procore.com/products/online/user-guide/company-level/portfolio-company) (mức Standard và Read Only chỉ thấy dự án mình thuộc về); [Odoo 19, Project visibility](https://www.odoo.com/documentation/19.0/applications/services/project/project_management.html) (dự án riêng tư chỉ mở cho người theo dõi và quản trị dự án). Kết luận: theo góp ý, kèm ngoại lệ theo quyền cho người giám sát nhiều dự án. Giới hạn của nguồn: trang Portfolio là tài liệu bản cũ; trang Procore Home bản mới không ghi ai thấy dự án nào.
- **FR-064** (Implemented, #952): Biểu mẫu nhập cả khách hàng và dự án MUST đặt Khách hàng trước, Dự án ngay sau, rồi mới tới tên hồ sơ. Danh sách dự án chỉ gồm dự án của khách đã chọn; đổi khách thì bỏ dự án không thuộc khách mới, và máy chủ MUST từ chối cặp khách hàng, dự án không khớp. Biểu mẫu tạo và sửa Dự án đặt Khách hàng trước mã và tên. Ở biểu mẫu Hồ sơ thiết kế, Hợp đồng đứng giữa Khách hàng và Dự án vì hợp đồng quyết định dự án. Biểu mẫu tiếp nhận chỉ cần dự án (Khảo sát, Khiếu nại) MUST hiện khách hàng lấy từ dự án, không bắt nhập lại. Dự án bắt buộc hay không do spec của từng phân hệ quy định.
  - Góp ý: MoM dòng 19 và 104 (B7), nhập khách hàng rồi dự án, dự án không bắt buộc. Tham chiếu: [Odoo 19, Create quotations](https://www.odoo.com/documentation/19.0/applications/sales/sales/sales_quotations/create_quotations.html) (bắt đầu bằng trường Customer ở đầu biểu mẫu, bắt buộc). Kết luận: giữ thứ tự; từ chối quy định chung rằng mọi biểu mẫu không bắt buộc dự án, vì `OperationalProject` là gốc nghiệp vụ.

### Key Entities

- **User, Role, Permission, Department group**: tài khoản, vai trò, bộ quyền, nhóm phòng ban, phòng của `DEPT_HEAD`. Tài khoản giữ cờ bắt buộc riêng, khóa TOTP đã mã hóa, mã khôi phục đã băm và số lần nhập mã sai.
- **Workflow, workflow step**: luồng duyệt theo nghiệp vụ, vai trò từng bước, thời hạn xử lý.
- **HrRequest, HrRequestEvent**. Phiếu PH-14 lưu loại, người lập, dữ liệu từng loại, trạng thái, chuỗi duyệt, bước hiện tại, phiên bản, thời điểm gửi và quyết định. Mỗi sự kiện thuộc một phiếu và giữ lịch sử theo FR-053.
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

- **Target**: Đăng nhập bằng tài khoản Google Workspace công ty (N-04, giai đoạn 2 của [issue #745](https://github.com/daonguyen1610/Nihome31042025/issues/745)). Dùng tên miền `nicon.vn`. OAuth client do đội dự án tự tạo ([#804](https://github.com/daonguyen1610/Nihome31042025/issues/804)); tài khoản NICON cấp chỉ dùng khi đã chốt toàn bộ. Xác thực hai lớp ở FR-030 đến FR-036 và giới hạn tên miền ở FR-037.
- **Implemented**: N-02 theo [issue #736](https://github.com/daonguyen1610/Nihome31042025/issues/736), quyết định ngày 21/12/2026. Không người dùng nào được xóa nhật ký thủ công, kể cả quản trị. Chặn cả xóa một dòng lẫn xóa theo bộ lọc. Tác vụ tự động tiếp tục dọn nhật ký theo `AuditLogRetentionMinutes` hiện hành (mặc định 0, không tự xóa; Quyết định ủy quyền 28/12/2026, [#867 mục 21](https://github.com/daonguyen1610/Nihome31042025/issues/867), đảo mặc định 30 ngày; Góp ý v2 dòng 48). Giữ quyền xem và quyền đặt thời hạn như cũ.
- **Target**: Danh mục 35 biểu mẫu có mã, phiên bản, ngày hiệu lực, xuất PDF hoặc Word có mã biểu mẫu và mã PJ ở chân trang (M-14, M-15).
- **Partial** (N-13). Trang chủ điều hành đã bỏ số liệu website. Tách menu và cài đặt website vẫn thuộc đợt sau.
- Chờ Ban giám đốc chốt: hạn mức A, B, C; ngưỡng biên lợi nhuận cổng 2; giờ nhắc báo cáo; ngày khóa KPI.

## Yêu cầu khách hàng chưa giao: nhân sự và kiểm soát tài liệu (Target)

Nguồn: `Bo_quy_trinh_quan_ly_cong_viec_NICON` (QT-11, QT-12, mục 8) trong `docs/Nicon/MoMs/2026-11-19/`.

- **Implemented**. PH-14 trong #757 gồm đề nghị tuyển dụng nội bộ, nghỉ phép và nghỉ việc theo FR-041 đến FR-055. Phần tuyển dụng đã giao ở FR-016 chỉ dành cho website.
- **Target**. Các việc ngoài phạm vi #757 gồm tự động kiểm tra thời hạn báo trước khi nghỉ việc, lập biên bản thanh lý hợp đồng (NS3-M03), xử lý kỷ luật theo BB-13 (QT-11 bước 6) và tạo tài khoản, cấp vai trò sau khi ký hợp đồng lao động (QT-11 bước 2).
- **Target**: Kiểm soát tài liệu ISO (QT-12): bản hiệu lực chỉ nằm ở thư viện quy trình trên hệ thống; mỗi tài liệu có mã, lần ban hành, ngày hiệu lực; yêu cầu sửa gửi trên hệ thống, Thư ký ISO soạn, Đại diện lãnh đạo xem xét, Giám đốc phê duyệt; phiên bản cũ tự chuyển Hết hiệu lực. Code hiện có thư viện quy trình tĩnh (ảnh và tệp theo nhóm), chưa có vòng đời này.
- **Implemented**: Danh sách thư viện quy trình MUST yêu cầu đăng nhập và quyền `processes.view` (issue #756). Tệp đính kèm của thư viện vẫn mở được bằng đường dẫn trực tiếp.
- Danh sách 35 biểu mẫu (mã, tên, quy trình, thư mục lưu) đã có trong `docs/Nicon/MoMs/2026-11-19/Bo_quy_trinh_quan_ly_cong_viec_NICON.md`; còn thiếu người chủ quản, người duyệt, phiên bản và ngày hiệu lực của từng mẫu.
- **Implemented**. FR-047 kiểm tra ủy quyền theo từng ngày nghỉ phép. FR-053 ghi rõ người duyệt thay. Quy tắc “cùng cấp hoặc cấp phó trực tiếp” áp dụng theo quyền duyệt hiện có của `ApprovalDelegation`. Người nhận phải có đủ quyền duyệt của người ủy quyền, kể cả khi là cấp phó. Thiếu quyền thì máy chủ trả `DELEGATION_PERMISSION_MISMATCH`.
- Ban giám đốc cử Đại diện lãnh đạo về chất lượng và Thư ký ISO bằng quyết định; hai vai trò này phụ trách QT-12.

## Liên kết

- Module liên quan: toàn bộ `001` đến `009`.
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 2 đến 7, 15, 16.
