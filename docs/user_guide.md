# NICON Platform — Hướng dẫn sử dụng

Phiên bản 1.1

Cập nhật lần cuối: 17/11/2026

---

## Mục lục

1. [Giới thiệu](#1-giới-thiệu)
2. [Tổng quan nghiệp vụ](#2-tổng-quan-nghiệp-vụ)
   - [2.5 Nghiệp vụ chính: quy trình, vai trò, quyết định](#25-nghiệp-vụ-chính)
3. [Nghiệp vụ theo phân hệ](#3-nghiệp-vụ-theo-phân-hệ)
   - [3.0 Dự án và Nhóm công việc](#30-dự-án)
   - [3.1 CRM, Báo giá, Đấu thầu, Hợp đồng](#31-crm-báo-giá-đấu-thầu-hợp-đồng)
   - [3.2 Thiết kế](#32-thiết-kế)
   - [3.3 Pháp lý](#33-pháp-lý)
   - [3.4 Thi công và Nghiệm thu](#34-thi-công-và-nghiệm-thu)
   - [3.5 Cung ứng](#35-cung-ứng)
   - [3.6 Tài chính](#36-tài-chính)
   - [3.7 Tài liệu dự án và Google Drive](#37-tài-liệu-dự-án-và-google-drive)
   - [3.8 Báo cáo và KPI](#38-báo-cáo-và-kpi)
   - [3.9 Thông báo và tính năng dùng chung](#39-thông-báo-và-tính-năng-dùng-chung)
4. [Vai trò và phân quyền](#4-vai-trò-và-phân-quyền)
5. [Đăng nhập, mật khẩu](#5-đăng-nhập-mật-khẩu)
6. [Website công khai](#6-website-công-khai)
7. [Trang quản trị](#7-trang-quản-trị)
8. [Quản lý nội dung website](#8-quản-lý-nội-dung-website)
9. [Tuyển dụng](#9-tuyển-dụng)
10. [Liên hệ](#10-liên-hệ)
11. [Đa ngôn ngữ](#11-đa-ngôn-ngữ)
12. [Email](#12-email)
13. [Tải tệp lên](#13-tải-tệp-lên)
14. [Tài liệu kỹ thuật](#14-tài-liệu-kỹ-thuật)

---

## 1. Giới thiệu

NICON là công ty Design & Build. Hệ thống này quản lý toàn bộ vòng đời một công trình: tìm khách, báo giá, đấu thầu, ký hợp đồng, thiết kế, xin phép, thi công, nghiệm thu, cung ứng, tài chính, hoàn công và bàn giao. Ngoài ra còn có website công ty (dịch vụ, dự án, tin tức, hoạt động, tuyển dụng, liên hệ) và trang quản trị.

Tài liệu này dành cho nhân viên NICON. Mỗi phần nói phòng ban làm gì, bấm ở đâu, trạng thái nghĩa là gì, thao tác nào bị chặn và cần làm gì tiếp.

| Bộ phận | Việc chính trên hệ thống |
|---|---|
| Kinh doanh | Lead, Cơ hội, Khảo sát, Báo giá, Đấu thầu, Hợp đồng khách hàng |
| Thiết kế | Hồ sơ thiết kế 3 giai đoạn (Ý tưởng, Cơ sở, Chi tiết), revision, phát hành IFC |
| Pháp lý | Checklist pháp lý, theo dõi giấy phép |
| Phòng CM và Ban chỉ huy công trường (BCH) | Tiến độ, nhật ký công trường, QA/QC, nghiệm thu, punchlist, HSE, hoàn công, bàn giao |
| Cung ứng | Nhà cung cấp/thầu phụ, báo giá đầu vào, BOQ, RFQ, yêu cầu vật tư, kho, cảnh báo vật tư |
| Tài chính – Kế toán | Rà soát thương mại, phải thu, phải trả, đề nghị thanh toán, VO |
| Ban giám đốc | Duyệt, theo dõi danh mục dự án, báo cáo, KPI |
| Quản trị / Hành chính nhân sự | Nội dung website, liên hệ, tuyển dụng, email, bản dịch, người dùng và phân quyền |

**Cách đọc nhãn tình trạng trong tài liệu:**

- **Đã triển khai**: dùng được đầy đủ như mô tả.
- **Một phần**: dùng được phần đã nêu; phần còn thiếu được ghi rõ.
- **Mục tiêu**: NICON đã yêu cầu nhưng chưa có trên hệ thống. Không hướng dẫn người dùng dùng các phần này.

Căn cứ nghiệp vụ là biên bản họp `docs/Nicon/MoMs/2026-10-06/NICON_Meeting_2026-10-03_Tom-tat-yeu-cau-moi.md`. Bộ tài liệu gốc của NICON (PRD, quy trình, tiến độ mẫu, BOQ mẫu, biên bản họp) nằm trong `docs/Nicon/`. Khi các tài liệu gốc mâu thuẫn, quyết định trong biên bản họp mới nhất được áp dụng; ví dụ mỗi công việc thiết kế có một người duyệt và CC, thay cho chuỗi duyệt nhiều cấp trong PRD cũ. Tiến độ và BOQ mẫu chỉ minh họa dạng dữ liệu; tên sheet, màu, ngày, tên khách không phải quy tắc của hệ thống.

Hướng dẫn cài đặt, build, triển khai, API và mô hình dữ liệu nằm trong `application_developer.md`.

---

## 2. Tổng quan nghiệp vụ

### 2.1 Thông tin công ty

NICON có trụ sở tại TP. Hồ Chí Minh.

- Tên hiển thị: NICON
- Điện thoại: 028 7300 1976
- Email: info@nihome.vn
- Địa chỉ: 92 Đường 56, Phường Bình Trưng, TP. Hồ Chí Minh

### 2.2 Phạm vi và nguyên tắc chung

Mọi phân hệ dùng chung một cấu trúc: **một Khách hàng (công ty hoặc cá nhân) có nhiều Dự án, một Dự án có nhiều Hợp đồng**. Mã dự án là khóa truy vết xuyên suốt từ bán hàng đến bàn giao. Dự án hiển thị trên website và Hồ sơ thiết kế là hai thứ khác, không dùng thay mã dự án.

Khi tạo Dự án, hệ thống đề xuất mã tiếp theo. Dự án sinh ra từ việc chuyển Lead thành Cơ hội mang mã tạm `TMP-yyyy-nnnn`; khi bước duyệt cuối của Cổng 1 qua, hệ thống đổi sang mã `PJ-yyyy-nnnn` và ghi lý do vào lịch sử đổi mã. Người có quyền có thể sửa mã trước khi lưu. Hệ thống không ép mã gõ tay theo dạng `PJ-yyyy-nnnn`, vì quy ước mã có thể đổi: mã chỉ cần dài 2 đến 40 ký tự gồm chữ A-Z không dấu, số, `-`, `_`, bắt đầu bằng chữ hoặc số, và không trùng. Sau khi tạo, mã chỉ đổi được qua thao tác **Đổi mã dự án** (xem [3.0](#30-dự-án)).

Menu CRM có Quản lý Khách hàng, Khảo sát, Báo giá, Đấu thầu, Dự án, Hợp đồng, Phiếu khiếu nại, Báo cáo dự án và Hồ sơ năng lực. Mục Quản lý Khách hàng mở tab đầu tiên bạn có quyền xem theo thứ tự Khách hàng, Lead, Cơ hội. Mục Báo giá mở tab đầu tiên theo thứ tự Báo giá, Đơn giá.

| Phân hệ | Phạm vi |
|---|---|
| 1. CRM / Bán hàng / Hợp đồng | Khách hàng, Lead, Cơ hội, Báo giá, Đấu thầu, Khảo sát, Hợp đồng khách hàng |
| 2. Thiết kế | Ba giai đoạn thiết kế, revision, phát hành IFC |
| 3. Pháp lý | Checklist pháp lý, theo dõi giấy phép |
| 4. Thi công và Nghiệm thu | Tiến độ, nhật ký, QA/QC, nghiệm thu, hoàn công, punchlist, bàn giao |
| 5. Cung ứng | Nhà cung cấp/thầu phụ, RFQ và so sánh giá, BOQ, yêu cầu vật tư, kho, cảnh báo |
| 6. Tài chính | Phải thu, phải trả, VO, dòng tiền, lãi lỗ |
| 7. Tài liệu số | Thư mục dự án, đồng bộ Google Drive, số hóa tài liệu |
| 8. Báo cáo | Báo cáo dự án, tỷ lệ trúng thầu, KPI |

### 2.3 Thao tác chung trên giao diện

- Ô tìm kiếm tự lọc sau khi bạn ngừng gõ một chút. Danh sách có nút Trước/Sau và tổng số bản ghi. Đổi bộ lọc thì quay về trang 1.
- Nếu một danh sách chọn không tải đủ, tải lại trang trước khi làm tiếp; đừng chọn trên danh sách thiếu.
- Hủy hộp xác nhận thì bản ghi giữ nguyên. Khi đang lưu, để hộp thoại mở đến khi có kết quả. Form lỗi sẽ báo lỗi và đưa con trỏ tới ô cần sửa; dữ liệu đã nhập không mất.
- Ô chọn người lấy từ danh bạ nhân sự (quyền **Chọn người từ danh bạ nhân sự**, mặc định có ở mọi vai trò nghiệp vụ; không cần quyền quản lý người dùng, không hiện số điện thoại). Ô chọn người hiển thị tên, vai trò và phòng ban. Dùng **Phòng ban / Nhóm** để thu hẹp, rồi tìm theo tên, vai trò hoặc email. Lọc không cấp quyền giao việc và không bỏ người đã chọn; người đã chọn vẫn hiện dạng thẻ có nút xóa. Ô chọn thành viên dự án hiển thị thêm vai trò trong dự án và chức vụ. Trong **Người dùng**, bộ lọc phòng ban và vai trò áp dụng cùng lúc.
- Khi gặp lỗi "dữ liệu đã thay đổi" (người khác vừa sửa), tải lại bản mới rồi làm lại. Hệ thống không cho ghi đè.
- Mọi số hiện theo một kiểu ở cả bốn ngôn ngữ: dấu phẩy ngăn hàng nghìn, dấu chấm là dấu thập phân (1500000 hiện là 1,500,000; 1500.5 hiện là 1,500.5). Ô nhập số tiền tự thêm dấu phẩy khi bạn gõ.
- Hộp thoại tự cuộn trên màn hình thấp.

### 2.4 Tình trạng triển khai

| Thành phần | Tình trạng |
|---|---|
| Đăng nhập, OTP, quên mật khẩu (tài khoản do Quản trị viên tạo, không tự đăng ký) | Đã triển khai |
| Website: tin tức, hoạt động, dự án, dịch vụ, slideshow, logo, quy trình | Đã triển khai |
| Tuyển dụng, liên hệ, email, tải tệp, cài đặt, thông báo trong ứng dụng | Đã triển khai |
| Đa ngôn ngữ (Việt, Anh, Trung, Nhật) | Đã triển khai |
| Phiếu nhân sự: nghỉ phép, nghỉ việc, đề nghị tuyển dụng ([9.1](#91-phiếu-nhân-sự-nội-bộ)) | Đã triển khai. Chưa có số ngày phép còn lại, tải tệp quyết định và biên bản thanh lý hợp đồng |
| CRM: Khách hàng, Lead (có phân khúc), Cơ hội (5 bước) | Đã triển khai |
| Dự án dùng chung | Đã triển khai. Một số hồ sơ thi công và hoàn công cũ vẫn gắn với Hồ sơ thiết kế, chờ chuyển đổi |
| Báo giá, hồ sơ năng lực, đấu thầu | Đã triển khai |
| Khảo sát | Đã triển khai |
| Hợp đồng, phụ lục, tệp đính kèm, VO | Đã triển khai |
| Thiết kế | Một phần. Chưa có: xem 3D trực tiếp, ghi chú trên bản vẽ. Tiến độ tổng thể nhập từ MS Project XML hoặc mẫu Excel ở trang Dự án ([3.1.8](#318-tiến-độ-tổng-dự-án)) |
| Pháp lý | Một phần. Chưa có: nội dung danh mục và mẫu checklist do bộ phận Pháp lý lập |
| Thi công (tiến độ, nhật ký, chuẩn bị CM, QA/QC, QS, HSE) | Một phần. Chụp được ảnh Punch ngoại tuyến. Nhật ký và hồ sơ QA/QC cần mạng. Chưa rà soát được toàn danh mục dự án. Cách tính S-Curve theo quyết định NICON ủy quyền ngày 09/11/2026 |
| Nghiệm thu và bàn giao | Một phần. Chưa có: điều kiện thanh toán theo QS hai chiều, hồ sơ ba phần |
| Punchlist | Một phần. Gắn được ảnh, video và ghim lỗi trên bản vẽ. Chưa có: cảnh báo quá hạn tự động |
| Vi phạm HSE | Phòng CM xác nhận và đóng vi phạm. Hệ thống cảnh báo sự cố nghiêm trọng và theo dõi tiền phạt thầu phụ (#895). |
| Nhà cung cấp/thầu phụ, BOQ, yêu cầu vật tư, kho | Đã triển khai (cần kết nối mạng) |
| Tài chính | Đã có dòng tiền, lãi lỗ và so chi phí với Dự chi. Còn thiếu hồ sơ thanh toán hai chiều và xuất dữ liệu cho phần mềm kế toán. |
| Google Drive | Đã triển khai; cần quản trị viên kết nối tài khoản |
| Báo cáo | Một phần. Chưa có báo cáo tổng hợp toàn phân hệ cho Ban giám đốc |
| KPI | Một phần: 11 vị trí, 33 chỉ số mặc định; 29 chỉ số có nguồn số liệu, 4 chỉ số chưa có nguồn. Có loại trừ có duyệt và khiếu nại |
| Luồng duyệt chung, nhật ký thao tác, tìm kiếm toàn hệ thống, dữ liệu chuẩn | Một phần. Chưa có: ma trận duyệt thống nhất, ghi nhật ký mọi lượt tải tệp, tìm kiếm liên phân hệ, bộ lọc lưu sẵn, mẫu theo dự án |

**Về file `Nicon_BreakTask_v1.xlsx`.** File này là bằng chứng kế hoạch của khách hàng, không phải ước lượng giao hàng hiện tại. Lần rà soát ngày 20/10/2026 (revision `d884b3c6`) phân loại các dòng thành `Implemented`, `Partial`, `Target`, `Open decision`, kèm ghi chú phần đã có và phần còn thiếu. Các con số tổng task và công frontend công bố trước đây đã rút lại vì không khớp với file. Không dùng số task hay tổng công cho kế hoạch thương mại nếu chưa ghi rõ phiên bản file, dòng tính, công thức, phạm vi backend/QA/triển khai, giả định và ngày duyệt. Gantt kéo thả, trình dựng luồng duyệt, mobile offline, nhập BOQ nhiều sheet tổng quát và ghim lỗi trên mặt bằng cần ước lượng riêng sau khi chốt nghiệp vụ.

### 2.5 Nghiệp vụ chính

Mỗi giao dịch được ghi một lần, có người chịu trách nhiệm, trạng thái và bằng chứng, và truy được về cùng một Dự án. Các phòng ban dùng chung Dự án đó, không tạo dự án riêng cho phòng mình.

```text
Khách hàng
  └─ Lead / Cơ hội
       └─ Dự án (dùng chung)
            ├─ Báo giá / hồ sơ thầu
            ├─ Hợp đồng đầu ra với chủ đầu tư/khách hàng
            ├─ Hồ sơ thiết kế và hồ sơ pháp lý
            ├─ Thi công, QA/QC, HSE, QS, nghiệm thu
            ├─ BOQ, RFQ, hợp đồng đầu vào, kho
            ├─ Thu/chi, hồ sơ thanh toán, lãi lỗ
            └─ Tài liệu, nhật ký thao tác, báo cáo, KPI
```

**Thuật ngữ.** *Đầu ra (Upstream)*: hợp đồng, nghiệm thu, phải thu với chủ đầu tư/khách hàng. *Đầu vào (Downstream)*: hợp đồng, nghiệm thu, phải trả với nhà cung cấp, thầu phụ, tổ đội. *BCH*: Ban chỉ huy công trường tại hiện trường. *Phòng CM*: phòng quản lý thi công ở văn phòng, quản lý danh mục dự án và kiểm soát chéo. *IFC*: bản vẽ được phát hành chính thức cho thi công. *Baseline*: phiên bản kế hoạch đã công bố; sửa thì tạo phiên bản mới, không ghi đè.

#### 2.5.1 Các đường vào dự án

Không phải dự án nào cũng đi đủ một chuỗi.

| Luồng | Trình tự | Điều kiện chính |
|---|---|---|
| Design & Build | Lead → Cơ hội + Dự án → khảo sát, thiết kế, giá đầu vào → báo giá hoặc thống nhất giá trực tiếp → hợp đồng D&B → thiết kế, pháp lý, thi công | Có báo giá thì chỉ dùng báo giá đã duyệt; thi công chỉ dùng IFC đã phát hành |
| Thiết kế trước hợp đồng | Cơ hội + Dự án → Ý tưởng, Cơ sở, Chi tiết → BOQ/báo giá → hợp đồng thiết kế, D&B hoặc thi công | Thiết kế bắt đầu khi chưa có hợp đồng nhưng luôn thuộc một Dự án |
| Đấu thầu | Dự án → gói thầu → kế hoạch, checklist, dự toán → nộp → kết quả → thương thảo → hợp đồng | Kết quả, hạn nộp và phiên bản dự toán có lịch sử |
| Tư vấn / báo giá sơ bộ | Dự án → khảo sát/Ý tưởng → suất đầu tư hoặc BOQ sơ bộ → báo giá → chuyển tiếp nếu thành công | BOQ sơ bộ không dùng làm hạn mức cấp vật tư thi công |

#### 2.5.2 Quy trình từ Lead đến Bàn giao

| Bước | Phụ trách | Trạng thái chính | Điều kiện để qua bước |
|---|---|---|---|
| 1. Lead | Kinh doanh | Lead bị khóa sau khi chuyển đổi | Chuyển Lead tạo hoặc nối Khách hàng, Cơ hội và Dự án (Lập kế hoạch) |
| 2. Cơ hội | Kinh doanh | Tiếp cận → Khảo sát → Báo giá/Đấu thầu → Thương thảo → Ký hợp đồng; hoặc Thua | Ký hợp đồng cần hợp đồng liên kết có ngày ký, không Nháp/Đã hủy |
| 3. Dự án | Kinh doanh hoặc PM | Lập kế hoạch → Đang thực hiện / Tạm dừng / Hoàn thành / Đã hủy | Có khách hàng, mã, tên, người phụ trách. Mã đổi được sau khi tạo, có lý do và lịch sử |
| 4a. Báo giá | Kinh doanh, Cung ứng, người duyệt theo luồng báo giá và Tài chính | Nháp → Chờ duyệt nội bộ → Đã duyệt → Đã chốt khi ký hợp đồng | Suất đầu tư và BOQ có thể gửi khách sau khi Tài chính rà soát đúng phiên bản |
| 4b. Đấu thầu | Kinh doanh/QS văn phòng; các phòng theo kế hoạch thầu; Tài chính | Đang chuẩn bị → Đã nộp → Trúng/Trượt | Nộp cần kế hoạch đã xong, checklist đủ, dự toán đã duyệt, Tài chính rà soát hồ sơ thầu đã duyệt |
| 5. Hợp đồng | Kinh doanh; Kế toán theo dõi thu/chi | Bản nháp → Đang xem xét → Đã duyệt → Đã ký → Đang thực hiện → Đã quyết toán → Đã thanh lý (Tạm dừng, Đã huỷ) | Từ báo giá đã duyệt hoặc tạo trực tiếp khi khách đã đồng ý giá trị. Đã ký cần bản scan hợp đồng đã ký |
| 6. Tiến độ tổng dự án | Kinh doanh lập; Trưởng phòng Kinh doanh (trước ký) hoặc PM (sau ký) duyệt | Nháp → chờ duyệt → phát hành | Ngày công việc phòng ban, thiết kế, thi công nằm trong mốc WBS; sau phát hành, thẻ Tiến độ tổng thể so kế hoạch với thực tế |
| 7. Thiết kế | Chủ nhiệm thiết kế, Chủ trì thiết kế, thành viên thiết kế | Ý tưởng → Cơ sở → Chi tiết → IFC | Mỗi giai đoạn cần revision mới nhất được khách duyệt. IFC chỉ phát hành khi bản vẽ Thiết kế chi tiết được khách duyệt |
| 8. Pháp lý | Người có quyền quản lý giấy phép gắn hồ sơ; trưởng nhóm Pháp lý; người thực hiện và người duyệt từng giấy phép | Chưa chuẩn bị → Đang chuẩn bị → Đã nộp → Đang thẩm định → Đã cấp (Bổ sung hồ sơ, Bị từ chối, Hết hạn) | Hồ sơ pháp lý không bắt buộc, gắn khi đã có. Giấy phép có hạn phải còn hiệu lực khi dùng |
| 9. Chuẩn bị thi công | PM Phòng CM | Chuẩn bị CM → đủ điều kiện khởi công | Hợp đồng còn hiệu lực, IFC cần cho mốc khởi công đã phát hành, giấy phép cần kiểm tra đã cấp và còn hạn hoặc đã được duyệt miễn, tiến độ cơ sở đã công bố, BCH và kế hoạch nguồn lực đã duyệt, Ngân sách cơ sở đã khóa |
| 10. Thi công | BCH thực hiện; Phòng CM kiểm soát chéo; Cung ứng; Thủ kho | Nhật ký, QA/QC, punchlist, HSE, đề xuất nguồn lực | Người lập không tự duyệt. Vật tư đi qua yêu cầu vật tư theo BOQ hợp đồng; máy/nhân công qua CM → Cung ứng ký hợp đồng và cấp → Tài chính thanh toán |
| 11. Nghiệm thu và thanh toán | QS công trường lập; Phòng CM kiểm tra, PM duyệt; Kế toán | QS đầu ra → mốc phải thu; QS đầu vào → đề nghị thanh toán | Khối lượng đã duyệt không sửa; sửa bằng phiên bản thay thế hoặc đảo |
| 12. Hoàn công và Bàn giao | Phòng CM, người phụ trách bàn giao | Bản nháp → Sẵn sàng bàn giao → Đã bàn giao | Có nghiệm thu đã duyệt, đủ danh mục hoàn công bắt buộc, chạy thử xong và có ghi chú, hết punchlist chặn, checklist xong, ít nhất một người ký. Bàn giao kỹ thuật không có nghĩa đã thu/chi xong |

Chi tiết từng bước ở các mục 3.0 đến 3.8.

#### 2.5.3 Các loại BOQ

| Loại | Dùng để | Phụ trách | Là hạn mức vật tư/kho? |
|---|---|---|---|
| BOQ sơ bộ | Báo giá sớm, suất đầu tư | Kinh doanh/Đấu thầu | Không |
| BOQ dự thầu (**Đã duyệt (dự thầu)**) | Lập và so sánh giá dự thầu, nguồn dòng cho báo giá BOQ | Cung ứng upload, trưởng nhóm duyệt | Không |
| Khối lượng từ hồ sơ thiết kế | Đối chiếu | Thiết kế/QS | Chỉ để đối chiếu |
| BOQ hợp đồng | Hạn mức thực hiện sau khi ký | PM, Cung ứng/QS | Có, phiên bản đã duyệt hiện hành |
| BOQ cuối | Bản cuối khi dự án xong, gồm VO đã duyệt | PM CM/Tài chính | Dùng quyết toán, báo cáo, KPI |

Theo quyết định họp 31/10/2026, mỗi Dự án có một BOQ gốc; khi hợp đồng bán ra được ký, BOQ dự thầu đã duyệt mới nhất tự thành BOQ hợp đồng mà không tạo file mới. Phòng CM lập bản kế hoạch, BCH lập bản thực tế, hệ thống so sánh ba bản. Mỗi sheet là một hạng mục, sheet tổng cộng từ các sheet con. Phần bản kế hoạch, bản thực tế và so sánh ba bản chưa có.

#### 2.5.4 Tiến độ S-Curve

- **Độ chậm** = % kế hoạch − % thực tế, tính bằng điểm phần trăm, không chia cho % kế hoạch (xác nhận 24/10/2026). Chậm **lớn hơn 5 điểm** mới là cảnh báo đỏ, cần giải trình và kế hoạch khắc phục. Ví dụ: kế hoạch 50%, thực tế 46% là chậm 4 điểm; 50% và 45% chưa vượt ngưỡng; 50% và 44% vượt ngưỡng. Kỳ xem linh hoạt ngày/tháng/năm. Trên hệ thống hiện tại, ngưỡng bắt buộc giải trình theo cấu hình ([3.4.1](#341-tiến-độ-thi-công)).
- **Cách tính** (người đại diện chủ sản phẩm chốt theo ủy quyền của NICON ngày 09/11/2026): % thực tế lấy từ báo cáo của BCH, có người và thời điểm. CM chia tỷ trọng cho các công việc lá của WBS, tổng đúng 100%, PM duyệt độc lập; mốc và WBS tổng không có tỷ trọng. Tỷ trọng giải thích theo phạm vi, khối lượng hoặc độ phức tạp, không cần BOQ. Lịch làm việc mặc định Thứ Hai–Thứ Bảy, Chủ nhật nghỉ, khóa theo phiên bản. Báo cáo tháng/năm lấy số cuối kỳ, không nội suy. Thiếu báo cáo là "chưa có dữ liệu", không phải 0%. Baseline đã công bố không mở khóa; thay đổi tạo phiên bản mới và PM duyệt. Người lập và người gửi bản tiến độ không duyệt được bản đó, kể cả khi được PM ủy quyền. Tổng hợp S-Curve toàn công ty chưa có.

#### 2.5.5 Quyết định đã xác nhận

| Ngày | Quyết định | Nguồn |
|---|---|---|
| 03/10/2026 | Biên bản họp làm căn cứ nghiệp vụ. Năm nhóm phòng: Kinh doanh/CRM, Hành chính nhân sự, Thiết kế, Quản lý thi công, Tài chính kế toán. Mỗi công việc thiết kế có đúng một người duyệt, người khác theo dõi qua CC. Người nhận trình nội bộ thiết kế xem và góp ý khi được chỉ định | NICON |
| 16/10/2026 | Hợp đồng đầu ra có hai cách tạo: từ báo giá đã duyệt, hoặc trực tiếp khi khách đã đồng ý giá trị | NICON |
| 18/10/2026 | Mỗi dự án có BCH riêng; một người tham gia BCH nhiều dự án được, quyền vẫn theo từng dự án. Máy/nhân công: CM duyệt → Cung ứng ký hợp đồng và cấp cho công trường → Tài chính thanh toán. Danh mục CM theo dõi: tiến độ, khối lượng (đầu ra/đầu vào tách riêng), giá trị thực hiện so dự toán, QA/QC, an toàn | Phản hồi NICON do người dùng chuyển |
| 20/10/2026 | Đã có lịch sử chăm sóc khách hàng thì không đổi chiều hợp đồng. Email nhắc gia hạn/kết thúc gửi tự động theo ngày đặt riêng cho từng hợp đồng, chỉ để thông báo. QS bị thay thế sau khi trình đề nghị thanh toán: tạo revision của cùng đề nghị, giữ số hóa đơn, duyệt lại; nếu bị thay thế sau khi duyệt thì không chi tiền đến khi revision mới được duyệt. Bộ ISO NICON đã nhận | Người dùng; NICON (QS/thanh toán) |
| 21/10/2026 | Từ lần đầu bắt đầu gửi email nhắc, khóa chiều hợp đồng, kể cả khi chưa rõ kết quả gửi | Người dùng |
| 22/10/2026 | Quy tắc tái ký/phát triển hợp đồng ([3.1.7](#317-hợp-đồng)) | Chỉ đạo của người dùng, chưa phải biên bản NICON |
| 23/10/2026 | Nhóm công việc Hoàn thành được mở lại để thêm việc; giữ nguyên kết quả đã xác nhận | Người dùng |
| 24/10/2026 | Công thức độ chậm S-Curve và ngưỡng 5 điểm | Người dùng |
| 25/10/2026 | Tạo báo giá mới chỉ cần Cơ hội thuộc Dự án và ghi chú; giá đến sau khi có giá đầu vào đã duyệt. Khi gửi duyệt giá đầu vào/rà soát Tài chính: xem trước email, sửa được To, thêm CC | Người dùng |
| 29–31/10/2026 | Người duyệt báo giá đầu ra là Trưởng phòng Cung ứng (chốt 29/10, đổi 30/10, bổ sung 31/10 về vai trò và phạm vi CC). Nhóm công việc chung giao được cho mọi phòng (29/10). Vai trò mới ở tab Đội ngũ tự thuộc Thiết kế (29/10) | Chủ sản phẩm / người dùng |
| 30/10/2026 | Một Dự án có nhiều luồng thiết kế, mỗi luồng có đội ngũ và tiến độ riêng. Tài chính trên hợp đồng dùng lại hồ sơ rà soát của báo giá nguồn | Chủ sản phẩm |
| 31/10/2026 | Nhóm công việc xếp tab theo việc đã gắn hợp đồng hay chưa. Công việc cha tự tổng hợp từ công việc con, nhiều cấp. Một BOQ gốc mỗi dự án. Menu Thiết kế gọi là **Hồ Sơ Thiết Kế** | Người dùng; biên bản họp |
| 08/11/2026 | Gửi IFC cho Cung ứng chỉ gồm nhận, xem, xác nhận; không phải duyệt thiết kế, không tự tạo mua sắm. Báo giá BOQ lấy dòng từ BOQ dự án đã duyệt | Chủ sản phẩm |
| 09/11/2026 | NICON ủy quyền người đại diện chủ sản phẩm chốt quy tắc S-Curve (2.5.4) | NICON ủy quyền |
| 13/11/2026 | Cung ứng tải BOQ trong gói giá đầu vào. Thư viện BOQ chuyển sang chế độ chỉ đọc. | Triển khai |
| 14/11/2026 | Chuyển BOQ dự thầu thành BOQ hợp đồng; hai nguồn giá đầu vào chung khung **Báo giá đầu vào**; thêm 4 mẫu BOQ | Triển khai |
| 19/11/2026 | Cả phòng Cung ứng (trưởng phòng và nhân viên) xem được mọi báo giá của NICON; chỉ người được chọn duyệt mới duyệt được và nhận thông báo kèm link tới báo giá | Người dùng |
| 05/12/2026 | Báo giá đầu ra đi qua hai bước: một thành viên phòng Kinh doanh kiểm tra (24 giờ), rồi một thành viên Ban Giám đốc phê duyệt (48 giờ); người gửi chọn từng người. Người lập, người gửi và người phụ trách báo giá không tự duyệt. Trả lại báo giá phải có lý do và người gửi nhận thông báo. Quyền Duyệt báo giá cũng cho gia hạn hiệu lực mọi báo giá. Báo giá đang chờ giữ chuỗi cũ. Thay quyết định 29–31/10/2026 về Trưởng phòng Cung ứng | Chủ sản phẩm |
| 02/12/2026 | Hợp đồng bán ra phải được xem xét và duyệt trước khi ký (sheet dòng 8). Căn cứ: ma trận phê duyệt PRD v2 mục 4 và Bộ quy trình mục 6 có bước Kiểm tra (Pháp lý + Kế toán) cho "Ký hợp đồng bán ra" | Chủ sản phẩm, theo tài liệu NICON |

Mục tiêu đã ghi nhận ngày 07/11/2026 (chưa có): bản dịch cập nhật của mẫu checklist pháp lý và QA/QC áp dụng cả cho hồ sơ đã tạo; file BOQ tải trước khi đổi nhãn vẫn nhập được.

#### 2.5.6 Quyết định của NICON

Ngày 19/11/2026 NICON trả lời phần lớn câu hỏi của đội lập trình (Góp ý lập trình v2, mục 7, câu 1 đến 13). Mã Q-xx dưới đây là mã câu hỏi ban đầu, không phải số câu trả lời. Đã đối chiếu từng mục với code ngày 04/12/2026.

**Đã trả lời và đã giao:**

1. Q-01: công việc trước hợp đồng nằm ở Dự án, gắn mã dự án và giai đoạn. Chỉ mốc thu chi, VO, đợt QS, đề nghị thanh toán và quyết toán mang thêm số hợp đồng.
2. Q-05: mã hệ thống tự cấp theo dạng `PJ-yyyy-nnnn`, số thứ tự đặt lại mỗi năm, còn mã gõ tay không bị ép dạng; chỉ Quản trị hệ thống đổi mã, chỉ trước cổng 3, bắt buộc ghi lý do.
3. Q-06: người nhận trình nội bộ chỉ xem và bình luận; chỉ Chủ nhiệm thiết kế ghi nhận quyết định của khách. Nguồn là họp 03/10/2026 (QĐ-17), không phải câu trả lời 19/11.
4. Q-11: nhập tiến độ từ XML của MS Project hoặc mẫu Excel, gồm cấp công việc, mốc, quan hệ FS/SS/FF/SF kèm lag và baseline; không nhập tài nguyên và chi phí, không đọc trực tiếp `.mpp`.
5. Ngưỡng BOQ trên dòng BOQ là Vàng từ 85%, Cam từ 95% đến hết 100%, Đỏ khi vượt 100%.

**Đã trả lời, chưa giao hết:**

6. Q-02. Công việc nội bộ chỉ dùng để theo dõi và làm căn cứ cho phần quản lý đánh giá. Công việc này không qua bước duyệt và không có trọng số KPI riêng. Tỷ lệ mặc định là 70% định lượng và 30% quản lý đánh giá. Người có quyền cấu hình KPI đổi được tỷ lệ theo vị trí (`009-reports-kpi` FR-018). Mục tiêu và nguồn số liệu còn thiếu, cùng KPI cho Trưởng bộ phận, Chủ nhiệm thiết kế và Thủ kho, theo issue #867.
7. Q-03: chủ dự án giao việc liên phòng (Sales ở giai đoạn 1 và 2, PM từ cổng 3). Người nhận chưa có trong đội thì việc vào hàng chờ của trưởng bộ phận phòng nhận. Hàng chờ đã có cho RFI và kế hoạch đấu thầu; quy tắc chung chưa kiểm chứng.
8. Q-04: sơ đồ phòng ban chính thức là mục 2 của Bộ quy trình ISO lần 2, 6 khối; Pháp lý thuộc khối Quản lý dự án. Cơ cấu vai trò đã theo 16 vai trò của PRD v2.
9. Q-07, Q-08, Q-10: trưởng và phó phòng Thiết kế tự thêm mình vào đội dự án với vai trò I nếu muốn theo dõi. Hồ sơ thiết kế không bị xóa, chỉ Hủy hoặc thay bằng Rev mới; đã có Đóng hồ sơ, nhưng xóa cứng hồ sơ chưa trình khách vẫn còn. Phát hành IFC đi qua hai bước duyệt, người gửi chọn người giữ quyền từng bước (mục 3.2.7).
10. Q-09: cơ chế danh mục, mẫu, checklist dự án đã có. Nội dung danh mục và mẫu do Pháp lý lập; chưa có mẫu NICON đã duyệt.
11. Ma trận duyệt. Đợt QS do Phòng CM kiểm tra rồi PM duyệt. Phạt HSE do PM duyệt. Quản trị viên nhập hạn mức A và B. Nếu A để trống, yêu cầu vật tư, yêu cầu nguồn lực và hợp đồng mua vào chuyển Ban giám đốc duyệt. Nếu B để trống, phiếu phát sinh (VO) chuyển Ban giám đốc duyệt. Với RFQ, Trưởng bộ phận Cung ứng kiểm tra. PM của dự án duyệt khi giá trị đến hết hạn mức A. Ban giám đốc duyệt khi vượt A hoặc quản trị viên để trống A.
12. Chứng từ thanh toán: bộ chứng từ cho 4 loại gói đầu vào và điều kiện tạm ứng, trả trước theo issue #867.

**Còn mở:**

13. đối chiếu bộ ISO vào checklist QA/QC và điều kiện khởi công theo loại công trình; NICON xác minh các mẫu được dẫn chiếu nhưng chưa thấy file (`TC-M02`, `TC-M23`, `TQT-M00`, `TC-M00`) và các mã trùng.
14. Hồ sơ Thiết kế và Thi công cũ chuyển sang Dự án theo `001-projects` FR-025; hồ sơ Pháp lý đã gắn theo Dự án.
15. Nguồn số liệu cho 4 chỉ số KPI còn thiếu (chi phí thực tế so với ngân sách, giá trị VO được chủ đầu tư duyệt, tuyển dụng đúng hạn, thời gian xử lý yêu cầu hành chính).
16. Thời hạn lưu: hệ thống không tự xóa hồ sơ dự án, phiên bản cũ chuyển Hết hiệu lực. Ủy quyền phát hành điện tử theo issue #867.

Lưu ý: 11 tiêu chí đánh giá cá nhân trong mẫu ISO `NS2-M01` khác với khung 11 vị trí KPI trong PRD. Con số 5% trong mẫu thanh toán ISO là khoản giữ lại bảo hành, không phải ngưỡng chậm tiến độ.

---

## 3. Nghiệp vụ theo phân hệ

### 3.0 Dự án

**Sơ đồ luồng chính.** Chỉ vẽ phần đã có trong hệ thống. Quy tắc chi tiết nằm ở `specs/001-projects/spec.md`.

*Trạng thái Dự án*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Planning: Tạo Dự án
  Planning --> Active
  Planning --> Cancelled
  Active --> OnHold: Tạm dừng
  OnHold --> Active
  Active --> Completed: Duyệt cổng 7
  Active --> Cancelled
  OnHold --> Cancelled
  Completed --> Active: Mở lại, cần lý do
  Cancelled --> [*]: Không mở lại
```

*Cổng 6: bàn giao và quyết toán*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
    A["PM mở phần Bàn giao, quyết<br/>toán và bảo hành"] --> N{"Có hợp đồng bán ra<br/>cần thi công?"}
    N -- "Không" --> M["Ghi Không áp dụng,<br/>không có nút trình"]
    N -- "Có" --> B{"Đủ điều kiện?"}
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

*Công việc và xác nhận độc lập*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Chưa bắt đầu"] -->|"Bắt đầu, tiền nhiệm đã<br/>xong"| B["Đang thực hiện"]
  B -->|"Người thực hiện báo<br/>xong"| C["Chờ xác nhận"]
  C -->|"Người xác nhận chọn<br/>Xác nhận"| D["Đã xác nhận"]
  C -->|"Trả về kèm lý do"| B
  D --> E["Tính KPI, không mở lại"]
```

*Phiếu khiếu nại và bảo hành*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  state "Mới" as New
  state "Đã giao" as Assigned
  state "Đang xử lý" as InProgress
  state "Đã đóng" as Closed
  [*] --> New: Nhân viên lập phiếu
  New --> Assigned: Người giữ quyền phân<br/>công chọn người xử lý
  Assigned --> Assigned: Giao lại
  Assigned --> InProgress: Người xử lý ghi cách<br/>xử lý
  InProgress --> InProgress: Ghi lại cách xử lý,<br/>giao lại
  InProgress --> Closed: Có xác nhận của khách<br/>và kết luận
  Closed --> Assigned: Khách báo lại, mở lại<br/>kèm lý do
```

*Cổng 7: đóng dự án*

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

*Tiến độ tổng dự án theo phiên bản*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["PM lập bản nháp: nhập tay,<br/>MS Project XML hoặc Excel"] --> B["Gửi duyệt: xem trước email"]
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

Mở **CRM → Dự án** để tạo hoặc tìm dự án trước khi làm việc ở các phân hệ khác. Danh sách là một bảng, mỗi dòng một dự án đọc từ trên xuống: mã, tên và khách hàng, trạng thái, quản lý dự án, thời gian thực hiện, số Cơ hội, Báo giá, Hợp đồng liên kết và ngày cập nhật gần nhất (màn hình máy tính từ 1280px hiện đủ cột; máy tính bảng ẩn quản lý dự án, thời gian và ngày cập nhật; điện thoại giữ tên, khách hàng, trạng thái và các con số). Bấm vào tên dự án để mở; giữ Ctrl/Cmd hoặc bấm chuột giữa để mở ở thẻ mới. Các ô khác bôi đen và sao chép được. Trang chi tiết có liên kết tới các bản ghi đó và tới Hồ sơ thiết kế. Tìm theo mã hoặc tên dự án; bộ lọc trạng thái vẫn dùng được khi tìm không ra kết quả.

**Thông tin công trình.** Hộp **Tạo dự án** và **Chỉnh sửa dự án** bắt buộc nhập **Địa chỉ dự án**, **Loại hình** (Xây mới hoặc Cải tạo), **Ngành nghề kinh doanh** (danh mục lĩnh vực của NICON, tự điền theo khách hàng, sửa được) và **Diện tích (m²)**. Dự án tạo nhanh từ Cơ hội, Hợp đồng hoặc khi chuyển Lead chỉ cần tên; trang chi tiết dự án hiện mục **Thông tin công trình** và báo còn thiếu gì, bấm **Sửa** để bổ sung. **Xuất Excel** danh sách dự án có cả bốn cột này.

**Cơ hội và báo giá trong chi tiết dự án.** Bạn cần quyền xem từng loại hồ sơ để đọc nội dung và số tiền. Nếu chỉ thấy số lượng, hãy liên hệ quản trị viên để xin quyền xem.

**Hợp đồng trong chi tiết dự án.** Mục **Hợp đồng** và mục mốc thanh toán chỉ hiện số hợp đồng, giá trị và mốc thanh toán cho người có quyền xem hợp đồng. Người thiếu quyền thấy số lượng hợp đồng kèm hướng dẫn nhờ người có quyền xem. Danh sách còn thiếu ở cổng 6 và cổng 7 vẫn đủ từng mục; mã hồ sơ bạn không được xem hiện là **(bạn không có quyền xem)**.

**Ngày của dự án.** Ngày bắt đầu và ngày kết thúc của dự án lấy từ các hợp đồng bán ra đã ký (đã ký, đang thực hiện, tạm dừng, đã quyết toán hoặc đã thanh lý): ngày bắt đầu sớm nhất và ngày kết thúc muộn nhất. Hợp đồng thiếu ngày nào thì bỏ qua ngày đó. Hệ thống ghi lại hai ngày này mỗi khi một hợp đồng bán ra được ký, đổi ngày, đổi dự án hoặc đổi trạng thái (kể cả Hủy). Khi đã có ngày từ hợp đồng, hai ô ngày trong **Chỉnh sửa dự án** chỉ xem và ghi "Theo hợp đồng"; muốn đổi thì sửa ngày ở hợp đồng. Dự án chưa có hợp đồng đã ký vẫn nhập tay. Dự án cũ nhận ngày từ hợp đồng ở lần ký hoặc lần sửa hợp đồng kế tiếp. Hai ngày này là khung để cảnh báo ở [3.1.8](#318-tiến-độ-tổng-dự-án) và [3.2.1](#321-hồ-sơ-thiết-kế-đội-ngũ-và-tiến-độ).

**Trạng thái dự án**

| Trạng thái | Ý nghĩa |
|---|---|
| Lập kế hoạch (`Planning`) | Trạng thái khi mới tạo |
| Đang thực hiện (`Active`) | Dự án đang chạy |
| Tạm dừng (`OnHold`) | Tạm ngưng |
| Hoàn thành (`Completed`) | Đã xong; vẫn xem được toàn bộ hợp đồng, giao dịch, tệp, lịch sử |
| Đã hủy (`Cancelled`) | Ngừng; vẫn xem được như trên |

- Chỉ xóa được dự án đang **Lập kế hoạch** và chưa có dữ liệu. Dự án đã có lịch sử nghiệp vụ thì chuyển **Đã hủy**.
- **Hủy dự án:** trong biểu mẫu sửa dự án, chọn **Đã hủy**, ghi lý do (ít nhất 3 ký tự) rồi lưu. Dự án Đã hủy không mở lại được. Lý do, người hủy và thời điểm nằm trong **Lịch sử thay đổi**. Nếu còn khoản phải trả, hãy lập đề nghị và ghi đã chi trước khi hủy hoặc giữ dự án ở **Tạm dừng**.

Hệ thống chỉ cho hủy khi không còn hồ sơ đang xử lý:

| Hồ sơ còn lại | Việc cần làm |
|---|---|
| Hợp đồng chưa hủy | Hủy hợp đồng theo quyền của bạn |
| Hợp đồng đã quyết toán hoặc thanh lý | Đóng dự án qua cổng 6 nếu áp dụng và cổng 7, hoặc để **Tạm dừng** |
| Yêu cầu vật tư chờ Chỉ huy trưởng, đã trình, đã duyệt hoặc đáp ứng một phần | Hủy yêu cầu và ghi lý do |
| Đề nghị thanh toán đang kiểm tra hoặc sẵn sàng duyệt | Từ chối; khoản đã vào đợt chi thì trả lại trong đợt |
| Đề nghị thanh toán đã duyệt, chưa chi | Ghi đã chi hoặc hủy đề nghị |
| Phát sinh chờ Phòng CM hoặc chờ duyệt | Trả lại và ghi lý do |

Thông báo chỉ nêu số hợp đồng và mã hồ sơ bạn được xem. Phần còn lại chỉ có số lượng, hãy nhờ người có quyền xem kiểm tra.

Sau khi hủy, không tạo hoặc chuyển được hợp đồng vào dự án. Không tạo, sửa, gửi, kiểm tra đạt hay duyệt được yêu cầu vật tư, đề nghị thanh toán và phát sinh. Không khóa được đợt chi có khoản của dự án, không ghi sổ hay đảo phiếu nhập kho, không chọn được nhà cung cấp cho yêu cầu báo giá. Bạn vẫn xem được hồ sơ theo quyền, hủy hoặc từ chối yêu cầu vật tư, trả lại phát sinh, từ chối đề nghị thanh toán, ghi đã chi và đảo khoản đã chi.
- Đổi được khách hàng (ví dụ tạo nhầm khách hàng) khi dự án chưa có cơ hội, báo giá, gói thầu, hợp đồng hay hồ sơ thiết kế; đội ngũ, phân công và tài liệu không chặn việc này, tài liệu chuyển theo khách hàng mới. Khi đã có các bản ghi đó, hệ thống báo số lượng từng loại. Nếu chỉ nhập sai tên khách hàng, sửa tên tại **Quản lý Khách hàng**.
- Dự án không lưu trữ (archive) theo khối. Thao tác lưu trữ trong một luồng tài liệu chỉ áp dụng cho tài liệu đó.

**Quyền xem và sửa.** Mặc định bạn thấy dự án mình tạo hoặc quản lý. Vai trò xem được tất cả dự án thì thấy toàn bộ danh mục. Tạo và sửa cần quyền quản lý dự án. Ô **Quản lý dự án** cho chọn bất kỳ nhân viên nào (gõ tên để tìm) khi bạn xem được mọi dự án, ví dụ Trưởng phòng Kinh doanh; nếu không, dự án do chính bạn phụ trách và form ghi rõ cần nhờ ai đổi. Dự án bạn tạo mà đã được giao cho người khác thì bạn vẫn sửa được, miễn giữ nguyên người quản lý đó.

**Đổi mã dự án** (chỉ Quản trị hệ thống, và chỉ trước khi ký hợp đồng, theo quyết định của NICON):

1. Mở chi tiết dự án, chọn **Đổi mã dự án**.
2. Nhập mã mới (2–40 ký tự, không bắt buộc theo dạng `PJ-`) và lý do, rồi lưu.
3. Nếu màn hình đã cũ (người khác vừa sửa), hệ thống từ chối; tải lại rồi làm lại.

Nếu dự án đã có thư mục Drive, trang chi tiết hiển thị trạng thái đổi tên thư mục; lần đổi tên lỗi có thể xếp hàng chạy lại mà không tạo thư mục mới. Tìm theo mã cũ vẫn ra dự án. Dự án Hoàn thành hoặc Đã hủy phải mở lại trước khi đổi mã. Khi dự án đã có hợp đồng với khách hàng được ký (đã ký, đang thực hiện, tạm dừng, đã quyết toán hoặc đã thanh lý), nút **Đổi mã dự án** mờ đi kèm lý do: mã đã in trên hợp đồng và hồ sơ nên không đổi nữa. Hợp đồng nháp, hợp đồng đã hủy và hợp đồng mua vào (nhà cung cấp, thầu phụ) không khoá mã. Mục **Lịch sử thay đổi** cuối trang ghi mã cũ → mã mới, lý do, người đổi và thời điểm, cùng các thay đổi thành viên và phân công, mới nhất ở trên.

**Phân công.** Người phụ trách chọn từ thành viên đang có trong đội dự án (theo NICON 19/11: người trong đội thì giao thẳng, người ngoài đội thì thêm vào đội trước hoặc nhờ trưởng bộ phận của họ phân người). Hộp thoại ghi rõ quy tắc này và có lối **Thêm thành viên** (gõ tên để tìm mọi nhân viên); thêm xong hoặc hủy thì hộp thoại phân công mở lại với nội dung đang nhập. Khi quản lý đổi người phụ trách một phân công đang chạy, phân công cũ được đánh dấu đã bàn giao và giữ trong lịch sử; hệ thống tạo phân công mới cho người được chọn.

**Timeline thanh toán.** Gom các đợt thanh toán của mọi hợp đồng thuộc dự án, kèm số hợp đồng để phân biệt. Ngày kế hoạch lấy từ hạn của đợt; ngày thực tế là ngày đã xác nhận trên đợt thanh toán của hợp đồng, không suy ra từ thời điểm cập nhật. Đợt của hợp đồng đầu ra lấy ngày của khoản thu gần nhất khi đã thu đủ ([3.6.4](#364-ghi-tiền-thu-và-xem-dòng-tiền-dự-án)). Đợt của hợp đồng đầu vào vẫn chuyển **Đã thanh toán** bằng tay: hệ thống đề xuất ngày hôm nay, người có quyền sửa hợp đồng chọn được ngày khác, chuyển về Chờ hoặc Đã yêu cầu thì ngày thực tế bị xóa. Đợt cũ có thể để trống ngày thực tế đến khi có người xác nhận.

**Tài liệu dự án** là danh mục tệp chung của dự án:

- Mỗi trang hiện tối đa 6 tệp. Bấm **Trước** hoặc **Sau** để chuyển trang. Bạn có thể tìm theo tên tệp hoặc lọc theo thư mục và trạng thái. Chọn **Đồng bộ lỗi** để xem các tệp gặp sự cố hoặc **Đang chờ** để xem các tệp chờ hoặc đang đồng bộ. Số bên cạnh mỗi trạng thái tính trên tất cả thư mục bạn được xem.
- Người có quyền xem: xem trạng thái đồng bộ, tải tệp, mở bản trên Drive.
- Người có quyền quản lý: tải lên tối đa 20 tệp mỗi lần, dung lượng mỗi tệp theo **Cài đặt → Tài liệu dự án** (mặc định 100 MB), cho một danh mục. Thư mục `02_HopDong` và `07_TaiChinh` chỉ có trong ô chọn của người có quyền xem thanh toán và PM của dự án; người khác đính hợp đồng ở màn hình Hợp đồng. Tệp lỗi vẫn được giữ để thử lại. Có thể **Gửi lại lên Drive**, phân loại tệp lạ nhập từ Drive, chọn **Giữ cả hai** khi hai bên cùng sửa, và xóa tệp tải tay hoặc tệp nhập từ Drive. Tệp thuộc bản ghi khác (ví dụ hợp đồng đã ký) chỉ xóa được ở bản ghi đó; trạng thái đồng bộ, **Mở Drive**, **Kiểm tra lại** và **Gửi lại lên Drive** của tệp đó hiện ngay trên dòng tệp (tệp trong thư mục hợp đồng và tài chính chỉ hiện các nút này cho người có quyền xem thanh toán và PM của dự án) ở bản ghi gốc (nghiệm thu, hồ sơ hoàn công, bàn giao, hợp đồng, bản vẽ, giấy phép, báo giá, khiếu nại, khảo sát). Các nút này có ở mọi nơi liệt kê tệp Drive, kể cả bằng chứng hồ sơ QA/QC, hồ sơ ý tưởng và danh sách tệp đính kèm của phiếu duyệt thiết kế.
- Tệp thuộc Báo giá, Hợp đồng, Khảo sát, Thiết kế, Giấy phép, Nghiệm thu, Hoàn công, Bàn giao phải thay hoặc xóa ở màn hình gốc của nó.

Chi tiết đồng bộ Drive xem [3.7](#37-tài-liệu-dự-án-và-google-drive).

#### 3.0.1 Nhóm công việc

Nhóm công việc dùng để giao việc giữa các phòng ban. Mở **Nhóm công việc** (mục riêng trên menu quản trị, ngay dưới **Thông báo**). Có ba tab:

| Tab | Dùng khi |
|---|---|
| **Theo dự án** | Việc của dự án khi chưa có hợp đồng |
| **Theo hợp đồng** | Việc gắn với một hợp đồng của dự án |
| **Công việc nội bộ** | Việc không có khách, dự án hay hợp đồng, ví dụ đào tạo nội bộ |

Nhóm nằm ở tab nào là do nó đã gắn hợp đồng hay chưa. Gắn hợp đồng sau thì nhóm tự chuyển sang tab Theo hợp đồng, dự án giữ nguyên.

Danh sách mở ở dạng **Kanban**: mỗi cột là một trạng thái (Dự kiến, Đang thực hiện, Hoàn thành; cột Đã hủy chỉ hiện khi có nhóm bị hủy), trong mỗi cột nhóm trễ hạn nằm trên cùng. Lọc theo trạng thái thì chỉ còn cột đó. Bấm một thẻ để mở nhóm. Chuyển trạng thái vẫn làm trong trang chi tiết của nhóm, không kéo thẻ. Bấm **Thẻ** ở góc phải thanh tìm kiếm để xem dạng lưới thẻ, bấm **Kanban** để quay lại. Dạng đã chọn nằm trên địa chỉ trang, nên bấm Quay lại từ một nhóm vẫn về đúng dạng đó. Tìm kiếm và **Bộ lọc** (phòng ban, trạng thái, dự án, mục đích) dùng chung cho cả hai dạng. Dạng Kanban tải tối đa 100 nhóm mỗi trang, dạng thẻ tải 20. Khi nhiều hơn một trang, cột, số đếm và thứ tự trễ hạn chỉ tính trong trang đang xem.

**Tạo nhóm công việc**

1. Người phụ trách Cơ hội hoặc PM dự án chọn dự án, phòng ban nhận việc, trưởng nhóm và ngày kế hoạch. Có lối tắt **Giao việc cho phòng ban** trên trang Dự án và Cơ hội.
2. Nhóm theo hợp đồng phải chọn thêm một hợp đồng của dự án đó.
3. Nhóm nội bộ: chọn phòng ban chủ trì và các phòng ban tham gia. Mỗi công việc chọn phòng phụ trách; người thực hiện chỉ lấy từ thành viên đang hoạt động của phòng đó.
4. Chọn **Mục đích nghiệp vụ** nếu nhóm phục vụ báo giá, đấu thầu hoặc pháp lý (xem [3.0.2](#302-công-việc-phòng-ban-trước-hợp-đồng)).

Hồ sơ chuyên môn của Thiết kế và Thi công vẫn làm ở màn hình riêng; nhóm công việc chung chỉ để điều phối. Trên trang chi tiết, **Sửa** (người tạo kiêm trưởng nhóm, PM, người phụ trách Cơ hội, người lập thầu, hoặc người có quyền quản lý nhóm công việc của chính phòng nhận việc) đổi được tên, mô tả, ngày kế hoạch; nhóm chung theo dự án đổi được hợp đồng (cùng dự án). Dự án và phòng nhận việc không đổi được. Nút **Quay lại** giữ đúng tab, từ khóa và bộ lọc trước đó.

**Tạo công việc trong nhóm.** Trưởng nhóm phòng nhận việc mở nhóm và tạo công việc: mã WBS, người thực hiện cùng phòng, ngày, công việc tiền nhiệm (tùy chọn), người theo dõi CC. Nếu công việc tính KPI, bật công tắc **Tính KPI cho đầu việc này** rồi chọn chỉ số KPI thuộc vị trí của người phụ trách; công tắc tắt thì công việc không tính KPI. Công việc nội bộ không có công tắc và không tính KPI. Nếu không có chỉ số để chọn, form nói rõ lý do và ai thêm được ở Cấu hình KPI. Mọi công việc theo dự án và mọi công việc có KPI phải có người xác nhận khác người thực hiện; chọn trong danh sách, hệ thống không điền sẵn ai. Ô chọn tiền nhiệm tự loại các công việc có thể tạo vòng lặp phụ thuộc.

- Đính kèm tối đa 10 tệp mỗi lần (PDF, Word, Excel, JPG, PNG); dung lượng mỗi tệp theo **Cài đặt → Tệp công việc** (mặc định 20 MB). Công việc được lưu trước, tệp tải sau; tệp lỗi được giữ để thử lại.
- Bấm tên công việc để mở hộp **Chi tiết đầu việc** ngay trên trang nhóm: người phụ trách, người xác nhận, thời hạn, mô tả, KPI, việc cha, con, tiền nhiệm, người theo dõi, tệp đính kèm và các nút thao tác. Liên kết trong thông báo, email và Việc của tôi mở đúng hộp này.
- Công việc đã báo xong mà được mở lại, hoặc bị người xác nhận trả về, quay lại đúng phần trăm trước khi báo xong. Công việc chưa từng báo tiến độ quay về 1%.
- Nút **Tệp đính kèm** trên mỗi công việc để xem trước, tải và xóa. Xem trước hỗ trợ PDF, Word và ảnh; Excel tải về để mở. Người được giao, trưởng nhóm, PM dự án và người quản lý nhóm công việc của phòng sở hữu nhóm, nếu có quyền cập nhật tiến độ, thêm/xóa tệp khi nhóm còn mở (việc Pháp lý: quyền quản lý nhóm của phòng chưa đủ); trưởng nhóm vẫn xóa được sau khi đóng nhóm. Không thêm tệp vào đầu việc đã vô hiệu hóa; người có quyền vẫn xóa được tệp còn lại trước khi xóa vĩnh viễn. Tệp công việc hiện lưu trên máy chủ, không vào danh mục Drive.
- **Thêm công việc con** trên công việc chưa xong để chia nhỏ. Công việc cha tự cộng tiến độ và trạng thái từ các việc con; chỉ cập nhật tiến độ ở việc lá. Có thể nhiều cấp. Công việc đang gắn KPI phải bỏ KPI trước khi thêm việc con. Khi hoàn thành công việc cha, hộp thoại liệt kê các công việc con đang thực hiện sẽ chuyển sang hoàn thành; công việc đã hủy giữ nguyên. Công việc con chưa bắt đầu phải được bắt đầu hoặc hủy trước. Hủy công việc cha sẽ chuyển toàn bộ cây công việc sang trạng thái Hủy, kể cả công việc đã xác nhận KPI; lịch sử xác nhận trước đó vẫn được giữ; cây đã Vô hiệu hóa giữ nguyên để khôi phục hoặc xóa vĩnh viễn. Xóa công việc cha sẽ xóa cả cây công việc sau bước xem ảnh hưởng, nhập mã xác nhận và dọn các tệp đính kèm. Công việc con có thể hoàn thành hoặc hủy độc lập; công việc con ở trạng thái Hoàn thành hoặc Đã hủy có thể được mở lại về Đang thực hiện theo yêu cầu. Công việc đã xác nhận KPI không thể mở lại. Công việc cha/con không được chọn làm tiền nhiệm của nhau. Hoàn thành việc cha cũng kiểm tra công tác tiền nhiệm của chính việc cha. Đầu việc đã vô hiệu hóa không chặn việc phụ thuộc và không còn trong ô chọn tiền nhiệm; vô hiệu hóa hoặc xóa vĩnh viễn toàn bộ việc con không đổi trạng thái và tiến độ của việc cha.

**Đường hoàn tất.** Trang chi tiết hiển thị các bước **Giấy phép → Hoàn thành → Xác nhận → Đóng nhóm**, tóm tắt số đầu việc đã xác nhận/đang thực hiện/đã vô hiệu hóa, và việc cần làm tiếp theo. Với gói Pháp lý, mỗi đầu việc hiển thị trạng thái giấy phép liên kết; bấm vào giấy phép để cập nhật trạng thái, ngày cấp và tệp trước khi hoàn thành. Nút **Hoàn thành** bị khóa khi giấy phép chưa được cấp hoặc còn thiếu ngày cấp/tệp giấy phép. Đầu việc đã vô hiệu hóa được ghi riêng để khôi phục hoặc xóa vĩnh viễn.

**Thực hiện và xác nhận**

1. Bắt đầu nhóm (chuyển **Đang thực hiện**) trước khi giao người cập nhật tiến độ.
2. Người được giao nhận thông báo có liên kết tới công việc. Trưởng nhóm, PM dự án và người có quyền quản lý nhóm công việc trong phòng sở hữu nhóm cũng cập nhật được tiến độ 1–99%, hoàn thành, hủy và mở lại. Cùng phòng với đầu việc thôi thì chưa đủ. Với việc Pháp lý, chỉ người được giao, PM dự án và người quản lý mọi nhóm công việc thao tác được. Công việc có tiền nhiệm chỉ bắt đầu được khi mọi tiền nhiệm đã xong.
3. Công việc giao cho người khác chuyển **Chờ xác nhận** khi hoàn thành, dù là việc dự án hay việc nội bộ. Người giao (người duyệt của công việc, nếu không có thì người phụ trách nhóm) xác nhận, hoặc trả về **Đang thực hiện** kèm lý do. Người được giao không tự xác nhận việc của mình. Việc nội bộ mà người phụ trách tự giao cho chính mình thì hoàn thành là xong. Việc nội bộ đã hoàn thành trước khi có luật này được tính là đã xác nhận.
4. Chỉ công việc bật **Tính KPI** và đã được người khác xác nhận mới được tính KPI.
5. Đóng nhóm khi mọi công việc đã được xác nhận, trừ việc người phụ trách tự giao cho mình.

| Trạng thái công việc | Ý nghĩa |
|---|---|
| Chưa bắt đầu | Mới tạo |
| Đang thực hiện | Đang làm, tiến độ 1–99% |
| Chờ xác nhận (`Completed`) | Người thực hiện báo xong, chờ người xác nhận |
| Đã xác nhận (`Verified`) | Đã được xác nhận độc lập. Công việc tính KPI có thêm nhãn **KPI** |
| Đã hủy | Ngừng |

Nhóm công việc đi theo **Dự kiến → Đang thực hiện → Hoàn thành**, hoặc **Đã hủy**. Nhóm chỉ hoàn thành khi mọi công việc đã kết thúc và mọi công việc theo dự án đã được xác nhận.

**Mở lại và xóa nhóm**

- Người quản lý có quyền chọn **Mở lại: Đang thực hiện** trên nhóm Hoàn thành để thêm việc. Kết quả đã xác nhận, KPI đã xác nhận, checklist tài chính đã duyệt vẫn giữ nguyên. Nhóm Đã hủy không mở lại được.
- **Xóa** mở bảng xem trước ảnh hưởng gồm ba nhóm: sẽ xóa, sẽ gỡ liên kết, đang chặn. Gõ đúng mã nhóm để xác nhận. Dự án và hợp đồng cha được giữ; checklist pháp lý/đấu thầu độc lập chỉ bị gỡ liên kết. Phải xử lý trước: bằng chứng giá/tài chính đã dùng, kích hoạt pháp lý, tệp còn lại (xóa tệp công việc trước). Xóa công việc đã xác nhận sẽ làm mất phần đóng góp của nó vào KPI.
- Xóa Dự án thì xóa luôn các nhóm công việc của dự án (có trong bảng xem trước). Xóa Hợp đồng hoặc Cơ hội nguồn chỉ gỡ liên kết; nhóm vẫn thuộc dự án.

**Mức ưu tiên.** Đầu việc phòng ban, công việc tiến độ thiết kế và công việc công trường có một trong bốn mức: **Thấp**, **Trung bình**, **Cao**, **Khẩn cấp**. Việc mới là Trung bình.

- Đặt mức trong ô **Mức ưu tiên** khi tạo hoặc sửa việc.
- Mỗi lần đổi mức phải nhập lý do. Việc đổi mức không cần ai duyệt, nhưng được ghi lại: mức cũ, mức mới, lý do, người đổi và giờ đổi, hiện ở mục **Lịch sử đổi mức ưu tiên** trong hộp chi tiết của việc. Tạo việc mới thì không cần lý do.
- Người phụ trách đổi mức của việc mình ngay trên việc đó, không cần sửa các trường khác: trong hộp chi tiết đầu việc phòng ban, trên thẻ công việc thiết kế, hoặc trong hộp công việc công trường. Việc đã kết thúc thì không đổi nhanh được.
- Danh sách chỉ gắn nhãn cho Khẩn cấp, Cao và Thấp. Mỗi danh sách có bộ lọc **Mức ưu tiên**; lọc trong nhóm công việc vẫn giữ việc cha của việc khớp.
- Việc Cao và Khẩn cấp, cùng việc thiết kế trên đường găng, vào mục **Việc ưu tiên** của trang Việc của tôi.

**Việc của tôi** (menu quản trị, cần quyền xem nhóm công việc) gom các công việc trong nhóm công việc, các đầu việc tiến độ thiết kế mà bạn được giao hoặc đã giao cho người khác, và công việc thi công đang đứng tên bạn; bộ lọc **Hiển thị** tách hai loại này. Trên chế độ bảng, việc đang ở cột **Chờ xác nhận** chỉ người xác nhận (người duyệt được chọn hoặc người phân công của nhóm) mới đưa sang **Xong** được, và sẽ được hỏi xác nhận trước; người đó chọn **Trả lại** trong menu của thẻ để trả về **Đang làm** kèm lý do bắt buộc. Người làm việc chỉ mở lại được việc của mình. Mỗi dòng ghi tên việc, nơi việc nằm (tên nhóm công việc hoặc hồ sơ thiết kế, không phải mã), hạn, trạng thái và thanh tiến độ khi tiến độ trên 0%, và mở thẳng hồ sơ của việc.

Trang có hai tab, **Tổng quan** và **Tạo và quản lý công việc**.

- Tab **Tổng quan** (kèm số việc chưa xong): phần **Chờ tôi duyệt** ở trên cùng, rồi **Việc liên quan đến tôi**. Danh sách xếp việc gấp nhất lên trên: quá hạn, rồi đến hạn hôm nay, sắp đến hạn, việc ưu tiên; trong cùng tình trạng hạn thì mức cao hơn đứng trước, sau cùng theo ngày hạn. Các nút lọc nhanh **Quá hạn**, **Hôm nay** (có hạn hôm nay), **Sắp đến hạn**, **Sớm** (chưa quá hạn và đang vượt kế hoạch) và **Việc ưu tiên** chỉ hiện khi có việc. Sắp đến hạn là trong số ngày tới do Quản trị viên đặt ở **Cài đặt** (`/admin/settings`), mục "Báo sắp đến hạn trong Việc của tôi" (từ 1 đến 90 ngày, mặc định 3). Việc ưu tiên là việc mức Cao hoặc Khẩn cấp, hoặc việc thiết kế trên đường găng. Ngày "hôm nay" theo múi giờ hiển thị trong Cài đặt.
- Phần **Chờ tôi duyệt** (kèm số hồ sơ): mọi hồ sơ đang chờ chính bạn quyết định ngay lúc này, gom theo loại: báo giá, đánh giá cơ hội (Cổng 1), xem xét hợp đồng, phụ lục hợp đồng, chuyển bước gói thầu, giá đầu vào, rà soát của Tài chính và Kế toán, BOQ, yêu cầu vật tư, phát sinh (kiểm tra và phê duyệt), tiến độ thi công và tiến độ tổng thể, đầu việc thiết kế, hồ sơ thiết kế cần góp ý và gói phát hành IFC. Việc đã hoàn thành chờ bạn xác nhận cũng nằm ở đây, dưới nhóm **Chờ tôi xác nhận**. Mỗi dòng cho biết mã, dự án, bước đang chờ, người gửi và ngày gửi; bấm vào dòng để mở hồ sơ rồi quyết định ở đó. Hồ sơ do chính bạn lập không hiện ở đây, và hồ sơ biến mất khỏi danh sách ngay khi đã có quyết định. Chưa có ở phần này: biên bản nghiệm thu, nhật ký công trường, giấy phép, đề nghị thanh toán, hồ sơ hoàn công, bản vẽ thi công. Liên kết **Vắng mặt? Ủy quyền duyệt** nằm ngay dưới phần này.
 Bấm một cơ hội Cổng 1 sẽ mở thẳng tab **Đánh giá (Cổng 1)**, nơi có nút Duyệt.
- **Nhắc việc quá hạn.** Đầu việc chưa xong mà đã qua ngày kết thúc kế hoạch thì người làm nhận thông báo ngay ngày quá hạn đầu tiên, rồi nhận lại theo lịch cố định tính từ ngày đó: lần thứ n vào ngày quá hạn 1 + (n − 1) × N, với N là số ngày Quản trị viên đặt ở **Cài đặt**, mục "Nhắc việc quá hạn" (từ 1 đến 30 ngày, mặc định 1, tức nhắc mỗi ngày). Nếu hệ thống tạm ngừng, lần nhắc bị lỡ được gửi bù, mỗi ngày tối đa một lần. Lần nhắc thứ hai còn gửi người giao việc và mọi người có quyền **Nhận nhắc việc quá hạn của nhân viên** (mặc định là Trưởng bộ phận), không phân biệt phòng. Khi người giao việc lùi ngày kết thúc, việc đếm lần nhắc bắt đầu lại từ đầu. Việc cha có việc con thì chỉ nhắc việc con.
- Tab **Tạo và quản lý công việc**, phần **Kế hoạch của tôi**, dạng **Danh sách**: chọn Ngày/Tuần (thứ Hai–Chủ nhật)/Tháng/Năm, rồi bấm mũi tên để sang kỳ trước hoặc kỳ sau; **Về kỳ này** quay lại kỳ có hôm nay, còn **Đi tới ngày** mở thẳng kỳ chứa ngày bạn chọn. Danh sách gồm mọi việc có thời gian kế hoạch giao với kỳ đó, kể cả việc đã xong.
- Cùng phần đó, dạng **Bảng**: cùng cách chọn kỳ, mặc định là tháng hiện tại; cách chuyển cột nằm sau dòng **Cách chuyển việc giữa các cột**, bấm để mở. Việc chia bốn cột **Mới**, **Đang làm**, **Chờ xác nhận** và **Xong**. Để chuyển thẻ, bấm nút chuyển cột trên thẻ (dùng được bằng bàn phím) hoặc kéo thẻ sang cột khác. Người làm đưa việc sang Đang làm rồi báo xong. Việc cần xác nhận không kéo thẳng từ Mới hay Đang làm sang Xong được: phải qua Chờ xác nhận. Việc giao cho người khác nằm ở Chờ xác nhận đến khi người giao chuyển sang Xong. Việc bạn tự giao cho mình không cần xác nhận nên báo xong là vào cột Xong. Không chuyển được thẻ về Mới. Khi máy chủ từ chối, lý do hiện ngay trên bảng và thẻ giữ nguyên cột. Đầu việc tiến độ thiết kế và công việc thi công chỉ để xem: cập nhật tại hồ sơ thiết kế hoặc ở Tiến độ thi công.
- **Thêm việc** (cần quyền cập nhật tiến độ công việc và thuộc một phòng): nhập tên, ngày bắt đầu, hạn, mức ưu tiên và ghi chú. Việc này giao cho chính bạn, đồng nghiệp cùng phòng xem được. Bấm vào việc đó để sửa, cập nhật %, **Đánh dấu xong** hoặc **Hủy việc** (bấm hai lần để xác nhận). Việc đã hủy vẫn còn trong lịch sử.
- Phần **Giao việc**: các việc chưa xong bạn đã giao cho người khác, liên kết **Xem nhóm công việc**, và nút **Giao việc cho người khác** khi bạn có quyền quản lý hoặc giao việc.
- Phần **Báo cáo ngày**: báo cáo ngày của bạn, xem mục **Báo cáo ngày** bên dưới. Địa chỉ cũ `/admin/daily-reports` mở phần này.

- **Liên quan.** Bộ lọc **Hiển thị** có thêm mục **Liên quan**: công việc bạn được CC, và công việc đứng ngay trước hoặc ngay sau việc của bạn. Bạn chỉ theo dõi, không đổi được trạng thái. Khi trạng thái việc đó đổi, bạn nhận thông báo.

**Ủy quyền duyệt.** Khi vắng mặt, bạn mở **Việc của tôi** rồi bấm **Vắng mặt? Ủy quyền duyệt** (`/admin/approval-delegations`) để giao việc duyệt cho một người có đủ các quyền duyệt của bạn; vai trò và phòng không xét. Chọn người nhận, ngày bắt đầu, ngày kết thúc (tính cả hai ngày), loại hồ sơ (hoặc tất cả) và lý do. Không ủy quyền được: ngày đã qua, khoảng ngày trùng với ủy quyền khác của bạn cho cùng loại hồ sơ, người nhận đang ủy quyền cho người khác cùng loại hồ sơ trong cùng thời gian, hoặc bạn đang duyệt thay người khác cùng loại hồ sơ. Bạn có thể giao từng loại cho một người khác nhau trong cùng ngày, ví dụ yêu cầu vật tư cho A và phát sinh cho B. Góp ý hồ sơ thiết kế không ủy quyền được, vì người nhận chỉ góp ý. Phụ lục hợp đồng và bước Phòng CM kiểm tra phát sinh đã đi tới mọi người cùng quyền, nên người cùng quyền duyệt như chính họ. Người nhận nhận thông báo khi ủy quyền được tạo và khi bị thu hồi.

Trong thời gian ủy quyền, hồ sơ chờ bạn hiện ở phần **Chờ tôi duyệt** của người nhận, kèm dòng "Duyệt thay <tên bạn>". Người nhận mở được hồ sơ đó và thấy nút duyệt kèm nhãn "Duyệt thay <tên bạn>", kể cả khi không thuộc dự án. Người nhận chỉ xem và quyết định hồ sơ đang chờ bạn; quyết định xong thì không mở được dự án của bạn nữa. Người nhận duyệt theo đúng giới hạn của bạn: yêu cầu vật tư vượt hạn mức A vẫn chỉ BGĐ duyệt, phát sinh vượt hạn mức B cũng vậy. Hồ sơ ghi "<người nhận> duyệt thay <bạn> · duyệt" (hoặc từ chối, trả lại, xác nhận) và thời điểm; trang Ủy quyền duyệt liệt kê mã hồ sơ đã duyệt thay, bấm vào để mở. Bạn hoặc Quản trị viên thu hồi được ủy quyền chưa hết hạn; thu hồi có hiệu lực ngay. Chỉ Quản trị viên xem mọi ủy quyền và tạo ủy quyền thay cho người khác.

**Ủy quyền xử lý khiếu nại, bảo hành.** Trong cùng trang, loại **Xử lý phiếu khiếu nại, bảo hành** phải đánh dấu riêng: **Tất cả loại phiếu** không bao gồm nó. Nếu chỉ ủy quyền xử lý phiếu, bỏ chọn **Tất cả loại phiếu**. Khi có người xử lý nhưng không ai đủ quyền duyệt thay, ô này mặc định bỏ chọn. Người nhận phải có quyền **Xử lý phiếu khiếu nại**. Thông báo khi được ủy quyền hoặc khi bị thu hồi mở trang **Phiếu khiếu nại và bảo hành**. Nếu được ủy quyền cả hai việc, bạn duyệt ở **Việc của tôi → Chờ tôi duyệt**. Xem mục *Phiếu khiếu nại và bảo hành (PH-12)*.

**Báo cáo ngày** (CV-02, theo mẫu QLNS-M05). Mỗi người mở **Việc của tôi → Tạo và quản lý công việc → Báo cáo ngày**, hệ thống điền sẵn việc được giao đang thực hiện, đang trong kế hoạch hôm nay hoặc quá hạn, kèm % hiện tại. Sửa %, ghi chú, thêm/xóa dòng, nhập đề xuất và **kế hoạch ngày mai** (bắt buộc) rồi **Gửi báo cáo**. Chỉ báo cáo cho ngày hôm nay; gửi lại sẽ thay báo cáo cũ cho đến khi trưởng bộ phận nhận xét. Báo cáo không tự thay đổi tiến độ công việc; cập nhật tiến độ vẫn làm trên công việc. Trưởng bộ phận (thành viên của phòng có quyền **Xem và nhận xét báo cáo ngày của phòng**; mặc định cấp cho Sales Manager, Design Manager, Design Lead, PM và Head of Procurement, quản trị viên đổi được trong phân quyền vai trò) thấy mục **Báo cáo của phòng**: chọn ngày, xem báo cáo, danh sách người chưa gửi và gửi nhận xét. Người có quyền xem mọi nhóm công việc chọn được phòng ban bất kỳ. Không ai tự nhận xét báo cáo của chính mình.

**Họp tuần và biên bản họp** (BB-13). Mở dự án, tới mục **Họp tuần**. Chỉ huy trưởng và QA/QC công trường hiện chưa chọn được làm người nhận hay người xác nhận vì chưa có quyền công việc.

- Trong mục **Họp tuần** trên trang Dự án, phần Tổng hợp tuần liệt kê việc hoàn thành tuần trước (thứ Hai đến Chủ nhật), việc quá hạn và phiếu chờ bạn duyệt. Bạn chỉ thấy việc mình được xem.
- Danh sách **Biên bản họp** mặc định hiện 5 biên bản mới nhất theo ngày họp. Bấm **Xem tất cả** để xem các biên bản cũ hơn.
- **Ghi biên bản**: ngày họp, tiêu đề, người tham dự, nội dung và từng kết luận. Người ghi phải là PM hoặc thành viên đang hoạt động của đội ngũ chung của dự án và có quyền **Ghi biên bản họp và giao việc**. Dự án đã hoàn thành hoặc đã hủy chỉ còn xem.
- **Giao việc** từ một kết luận: chọn người nhận, người xác nhận (khác người nhận) và hạn. Bạn có thể chọn PM hoặc thành viên đội ngũ chung của dự án có đủ quyền. Người nhận phải có nhóm phòng ban. Khi bật email yêu cầu xác nhận, bạn chỉ chọn được người xác nhận có địa chỉ email hợp lệ. Người chỉ thuộc hồ sơ thiết kế không có trong hai danh sách này. Hệ thống không chọn sẵn ai. Dự án đã phát hành tiến độ tổng thể thì phải chọn mốc WBS; hạn sau ngày kết thúc mốc cần ghi lý do; chưa giao được việc cho mốc chưa đến ngày bắt đầu. Việc hiện trong **Việc của tôi** của người nhận, và chi tiết việc dẫn về biên bản. PM dự án là người phân công nên sửa, hủy được các việc này. Khi đổi người xác nhận, chọn người trong đội ngũ dự án có quyền xác nhận.
- Mỗi kết luận có tối đa một việc. Khi còn việc gắn với kết luận, bạn không thể sửa hoặc xóa kết luận đó. Sau khi công việc bị xóa vĩnh viễn, bạn có thể giao việc mới từ chính kết luận đó. Các phần khác sửa được, bản cũ nằm trong **Lịch sử sửa**. Biên bản không xóa được.
- Sáng thứ Hai, người điều hành họp trong đội ngũ của dự án đang thực hiện nhận thông báo với số việc hoàn thành tuần trước, việc quá hạn và phiếu chờ duyệt. Quản trị viên đổi giờ gửi (mặc định 07:00) trong phần cài đặt. Không có gì để báo thì không gửi.

#### 3.0.2 Công việc phòng ban trước hợp đồng

Trước khi gửi báo giá hoặc nộp thầu, các phòng ban làm phần việc của mình trong một nhóm công việc của dự án. **Mục đích nghiệp vụ** của nhóm quyết định nó gắn với báo giá hay gói thầu nào và trang hiển thị thao tác gì.

| Mục đích nghiệp vụ | Phòng | Gắn với |
|---|---|---|
| Cung ứng báo giá đầu vào | Cung ứng | Báo giá |
| Tài chính rà soát thương mại | Tài chính – Kế toán | Báo giá đã duyệt |
| Tài chính rà soát hồ sơ thầu | Tài chính – Kế toán | Gói thầu |
| Kế hoạch đấu thầu | Các phòng tham gia gói thầu | Gói thầu |
| Pháp lý và xin phép | Pháp lý | Dự án (xem [3.3](#33-pháp-lý)) |
| Công việc chung | Bất kỳ | Dự án/Hợp đồng |

**Luồng báo giá cho khách**

1. Kinh doanh tạo Báo giá từ một Cơ hội đã gắn Dự án. Hệ thống tạo bản nháp chưa có giá.
2. Trên trang báo giá, chọn **Yêu cầu giá đầu vào** để giao nhóm công việc cho Cung ứng. **Xem yêu cầu giá đầu vào** mở lại nhóm đó.
3. Cung ứng nhập giá đầu vào trong khung **Báo giá đầu vào** (BOQ Excel và/hoặc báo giá nhà cung cấp, thầu phụ) và gửi duyệt.
4. Khi đã có giá đầu vào được duyệt và còn hiệu lực, Kinh doanh chọn **Lập báo giá đầu ra**, chọn phương thức **Suất đầu tư** hoặc **BOQ**, gắn nguồn giá đầu vào, nhập diện tích/đơn giá hoặc áp BOQ rồi lưu.
5. **Gửi duyệt** nội bộ (chỉ bản nháp có giá trị hợp lệ). Chọn người duyệt cho từng bước của Luồng duyệt báo giá (mặc định hai bước: một người có quyền kiểm tra Kinh doanh, rồi một người có quyền phê duyệt cấp Giám đốc), xem trước To/CC. Người gửi và người phụ trách báo giá không có trong danh sách và không tự duyệt báo giá của mình. Hệ thống chỉ CC thành viên dự án có quyền xem báo giá; chỉ người của bước đang chờ mới duyệt hoặc từ chối được.
6. Sau khi báo giá được duyệt, chọn **Yêu cầu Tài chính rà soát**.
7. Khi Tài chính rà soát đã duyệt, chọn **Gửi khách**.

**Báo giá đầu vào (Cung ứng).** Từ 14/11/2026 khung **Báo giá đầu vào** có hai phần, mỗi phần có nút và danh sách riêng; cách gửi duyệt và duyệt giống nhau.

*Phần trên: BOQ dự án (file Excel)* cho cả công trình.

1. Chọn và tải mẫu ngay trong hộp tải BOQ của Dự án hoặc gói giá đầu vào. Người có quyền xem đơn giá cũng có thể tải từ **CRM → Báo giá → Đơn giá → BOQ**. Điền khối lượng và đơn giá trong Excel, giữ tên sheet và tiêu đề cột. Dòng thiếu khối lượng không thành dòng BOQ. Khi chọn **Mẫu BOQ khác**, đọc hướng dẫn dưới ô chọn và dùng tệp của bạn. Lựa chọn này không có mẫu để tải.
   - Được xoá sheet, dòng tổng, các dòng phía trên tiêu đề, và cột không bắt buộc: đơn vị, quy cách, xuất xứ, kích thước, đo bóc, STT ở mẫu không đánh số hạng mục.
   - Không được xoá hay đổi tên cột tên hạng mục, khối lượng, đơn giá, thành tiền, và STT ở mẫu đánh số hạng mục. Sheet thiếu một trong các cột này không được đọc.
   - Được thêm dòng hạng mục vào giữa các dòng của mẫu (họp 12/12/2026). Dòng thêm cần STT là số nguyên như các dòng khác, hoặc dạng 1.1 kèm đơn vị tính, và công thức tổng của sheet phải cộng cả dòng đó; nếu tổng lệch với các dòng, file bị chặn như thường.
   - Sheet hay cột thêm vào không được đọc. Bước xem trước nêu tên cột thêm vào.
2. Chọn **Upload BOQ từ Excel**, chọn mẫu, chọn hợp đồng hoặc giữ **Chưa có hợp đồng (BOQ dự thầu)**.
3. Chọn **Kiểm tra file**. Bước này chưa lưu gì. Kết quả hiển thị từng sheet: số hạng mục, dòng bỏ qua, thiếu đơn giá/đơn vị, tổng; hoặc liệt kê lỗi theo sheet, ô và cách sửa. Nếu file thiếu phần nào của mẫu (sheet, cột, dòng tổng) hoặc có sheet không đọc được, khung vàng liệt kê từng phần. Đọc kỹ rồi tích **Tôi đã đọc các thông báo trên và vẫn muốn lưu BOQ này**; chưa tích thì không lưu được. Hệ thống ghi các thông báo này và người xác nhận vào nhật ký.
4. Chọn **Xác nhận tạo phiên bản Nháp**. Mỗi lần upload tạo một phiên bản R1, R2…; bản cũ giữ làm lịch sử. **Tải file BOQ** tải lại đúng file đã upload.
 Khi kết quả có thông báo cảnh báo, nút này chỉ bật sau khi bạn tích ô "Tôi đã đọc các thông báo trên…"; cạnh nút có dòng nhắc việc đó.
5. Khi đủ đơn giá, chọn **Gửi duyệt**, chọn người duyệt, xem trước email rồi xác nhận. Bản còn thiếu đơn giá chỉ ở trạng thái Nháp.
6. Người được chọn (hoặc quản trị viên), khác người upload, chọn **Duyệt** hoặc **Từ chối** kèm lý do.

BOQ được duyệt hiển thị **Đã duyệt (dự thầu)**: các phòng xem được, là nguồn dòng cho báo giá BOQ và cũng tính là giá đầu vào đã duyệt. BOQ dự thầu không phải hạn mức vật tư. Không sửa dòng BOQ trên web; muốn đổi thì sửa file và upload phiên bản mới. BOQ upload ở đây không gửi duyệt hay duyệt được từ **Quản lý cung ứng**. Nhân viên thấy nhóm công việc khi được giao việc trong nhóm hoặc là thành viên dự án.

**Xem BOQ dài theo từng sheet.** Khi các dòng của một BOQ (dự thầu, hợp đồng hoặc dự án) thuộc từ hai sheet trở lên, trang chi tiết chia thành các tab, mỗi sheet một tab theo thứ tự trong file, rồi tab **Khác** (dòng không ghi sheet, nếu có) và tab **Tất cả** ở cuối. Trang mở sẵn ở sheet đầu tiên có dòng. Nhãn mỗi tab ghi số dòng và số dòng thiếu đơn giá; phía trên bảng có số hạng mục, số dòng thiếu đơn giá và tổng tiền của tab đó. Bảng dài cuộn trong khung riêng, tiêu đề cột đứng yên. Dòng do VO thêm vào BOQ hợp đồng nằm ở tab mang mã VO. Tên file gốc và nút tải file vẫn ở phần đầu. BOQ chỉ có một sheet hoặc không ghi sheet hiển thị như một bảng duy nhất. Ô **Tìm kiếm** phía trên lọc dòng của tab đang mở theo mã vật tư hoặc mô tả. Dòng chưa có đơn giá ghi "Chưa có đơn giá" và tổng tiền hiện dấu gạch. Trên trang dự án, mục **BOQ dự án** có nút **Các dòng** ở mỗi phiên bản để mở cùng bảng này ngay tại chỗ. Trong **Nhóm công việc** giá đầu vào, phiên bản BOQ mới nhất mở sẵn các dòng; bấm **Các dòng** để đóng hoặc mở phiên bản khác. Trang **Báo giá** và mục **Báo giá** của trang dự án cũng chia bảng khối lượng theo sheet. Phiên bản chỉ lưu file không có dòng, nên chỉ tải được file. Ở các màn xem BOQ, sheet chưa có hạng mục vẫn có tab riêng ghi 0 dòng; báo giá chỉ có tab cho sheet có dòng. Báo giá lập trước đây chỉ chia tab khi mọi dòng còn khớp BOQ. Khi báo giá còn dòng chưa có đơn giá, trang hiện cảnh báo nêu số dòng, file Excel và email gửi khách ghi "chưa có đơn giá". Việc thiếu đơn giá không chặn thao tác nào; quy tắc tổng báo giá phải lớn hơn 0 khi gửi duyệt vẫn áp dụng.

*Phần dưới: Báo giá nhà cung cấp / thầu phụ*, nhập tay theo từng nhà cung cấp: nhà cung cấp/thầu phụ, số tham chiếu, tiền tệ, ngày hết hiệu lực (còn dùng được đến hết ngày đó) và các dòng giá (hạng mục, mã, mô tả, đơn vị, khối lượng, đơn giá, VAT; thành tiền trước VAT tự tính). Nhập số với dấu phẩy ngăn hàng nghìn và dấu chấm thập phân, ví dụ `12,500` và `0.001`.

| Trạng thái | Ý nghĩa |
|---|---|
| Nháp | Đang soạn; sửa hoặc xóa được |
| Chờ duyệt (`Submitted`) | Đã gửi; khóa sửa |
| Đã duyệt (`Approved`) | Dùng được làm giá đầu vào |
| Từ chối (`Rejected`) | Sửa và gửi lại được |

Người duyệt phải khác người lập. Chào giá đã được báo giá tham chiếu thì bị khóa. Báo giá chỉ chọn được giá đầu vào **Đã duyệt**, còn hiệu lực, cùng dự án và cùng nhóm công việc Cung ứng. Khi đã chọn, tổng tiền được chụp lại vào báo giá; sửa giá đầu vào sau đó không đổi giá đã báo.

**Các mẫu BOQ báo giá.** Chỉ điền vào ô cho phép; không sửa công thức và dòng tổng. Ô lỗi (công thức lỗi, số âm, chữ trong ô số, chữ quá dài) không chặn upload: màn hình nêu sheet và ô, bạn đọc rồi tích xác nhận. Khối lượng lỗi thì dòng không được lưu; đơn giá hoặc thành tiền lỗi thì dòng chưa có giá và phải sửa file trước khi gửi duyệt.

| Mẫu | Cần điền | Hệ thống đọc | Tổng BOQ |
|---|---|---|---|
| Báo giá xây dựng nhà xưởng (23 sheet, theo file GNF) | Khối lượng (cột E), đơn giá vật liệu, nhân công, thiết bị (cột F, G, H). Không sửa cột I, J | 20 sheet hạng mục; bỏ qua trang bìa và **00.Tổng Hợp**. Đối chiếu tổng từng sheet với ô tổng đầu sheet | Tổng dòng hạng mục (chi phí trực tiếp); không gồm chi phí gián tiếp và làm tròn |
| Báo giá xây dựng, cơ điện (ME) & PCCC (18 sheet, có khối lượng mẫu) | Sửa khối lượng, điền đơn giá **Vật tư** và **NC&MTC** | Dòng diễn giải không có STT (F1, M1, "Trừ ô cửa"…) không phải hạng mục; điền giá vào dòng không STT sẽ báo lỗi. Sheet **PCCC** ghép quy cách vào tên. Không đọc **TỔNG HỢP** | Tổng các dòng, chưa VAT |
| Báo giá trọn gói thiết kế, xin phép & thi công (21 sheet, có khối lượng mẫu) | Đơn giá **Vật tư**, **Nhân công**, **MMTB** (MEP: Vật tư, Nhân công; Design and permit, Prelim: một cột đơn giá) | 18 sheet; bỏ qua **Cover**, **Total**, **Summary**. Hạng mục không cần STT; dòng kích thước (SL, dài, rộng, cao, KL) không phải hạng mục | Tổng các dòng, chưa VAT |
| Báo giá phần xây dựng (CSA), 3 Bill | Đơn giá **Material** và **Labour & Equipment** (Bill 1 một cột **Price**). Khối lượng Bill 2, 3 tự cộng từ dòng diễn giải ẩn; hạng mục chưa có diễn giải và dòng trọn gói Bill 1 tự nhập | Không đọc bìa, **Total Amount**, **Cost Summary** | Tổng các dòng, chưa VAT 8% |
| Báo giá PCCC căn hộ dịch vụ | Khối lượng, đơn giá | Các sheet chi tiết | Tổng các dòng |
| Báo giá thiết kế và xin phép | Khối lượng, đơn giá (hạng mục miễn phí nhập 0) | Chỉ bảng phí (khảo sát/thiết kế, xin phép) thành dòng BOQ, đặt tên theo dòng đầu của mô tả. Bảng quy mô công trình và dòng VAT giữ trong file | Tổng các dòng |

Với mọi mẫu, đơn giá lưu là tổng các cột đơn giá thành phần; thành tiền lấy theo cột tổng/thành tiền của mẫu.

**Mẫu BOQ khác.** Khi file của khách không theo mẫu nào ở trên, chọn **Mẫu BOQ khác (chỉ lưu file)**, chọn file .xlsx rồi **Kiểm tra file**. Hệ thống chỉ lưu file, không đọc hạng mục; file có liên kết ngoài vẫn được nhận, file có macro bị từ chối. Nhập **Tổng giá trị BOQ** nếu có (ví dụ 1,250,000,000). Nếu bỏ trống, khi lưu hệ thống nhắc và cho chọn **Vẫn lưu**; tổng hiện **Chưa nhập**. BOQ này gửi duyệt, duyệt và chuyển thành BOQ hợp đồng như BOQ theo mẫu, nhưng không có dòng hạng mục cho yêu cầu vật tư, RFQ và cảnh báo vượt BOQ. Để sửa tổng, upload lại cùng file với tổng mới; hệ thống tạo phiên bản mới. Phát sinh (VO) duyệt trên BOQ này giữ file và cộng giá trị phát sinh vào tổng; nếu BOQ chưa nhập tổng, phiên bản sau VO chỉ hiện giá trị phát sinh.

**Mẫu 18 cột: hạng mục, đơn giá, vật liệu, nhân công.** Dùng cho file nhiều sheet có chung một hàng tiêu đề 18 cột. Hệ thống đọc mọi sheet có hàng 1 chứa đủ sáu cột Chỉ mục, Tên hạng mục, Đơn vị, Khối lượng, Đơn giá và Thành tiền theo đúng thứ tự, bất kể tên sheet; sheet khác bị bỏ qua và được nêu tên. Mã hạng mục là tên sheet, dấu gạch ngang và Chỉ mục (ví dụ Thiết kế-Xin phép-1.2.1); dòng không có Chỉ mục không được đọc. Dòng có đơn vị là hạng mục; dòng không có đơn vị và không có số liệu là tên nhóm. Hạng mục chưa có đơn giá hiện "Chưa có đơn giá" và được đếm ở phần tóm tắt, không có cảnh báo riêng cho từng dòng. Dòng khối lượng âm (giảm giá, VO giảm) và dòng khối lượng 0 vẫn được lưu và tính vào tổng, nhưng không chọn được vào yêu cầu vật tư, RFQ, nguồn lực thi công hay hợp đồng mua vào; quy tắc này áp dụng cho mọi BOQ. Với file nhiều sheet, bước xem trước nêu số sheet đã đọc, số hạng mục, số dòng chưa có đơn giá, số dòng khối lượng âm và tổng tiền, rồi gộp từng sheet vào danh sách **Xem từng sheet**. Các cột phụ (thương hiệu, đơn giá và thành tiền vật liệu và nhân công, dự trù, mã công tác, mô tả, cờ vật liệu) nằm trong phần **Chi tiết** của từng dòng ở trang BOQ, mặc định đóng. BOQ có dòng chưa có đơn giá lưu được ở trạng thái Nháp. Khi bấm **Trình duyệt**, hộp xác nhận nêu số dòng chưa có đơn giá và chỉ cho trình sau khi bạn tích xác nhận. Những dòng này tính 0 đồng vào tổng BOQ và chỉ kiểm khối lượng khi so mức trần; người duyệt thấy số dòng ở trang BOQ và ngay dưới tổng tiền trong danh sách BOQ. Các mẫu khác, và BOQ của gói công việc (kể cả khi dùng mẫu 18 cột), vẫn phải nhập đủ đơn giá rồi upload lại. Mọi sheet của file, kể cả VO và GIẢM GIÁ, nằm trong BOQ được gửi; một thay đổi đã duyệt về sau đi qua VO của hệ thống hoặc upload lại, không làm cả hai.

**BOQ hợp đồng.** Khi hợp đồng bán ra của dự án chuyển sang **Đã ký**, hệ thống tự chuyển BOQ dự thầu đã duyệt mới nhất thành BOQ hợp đồng, gắn hợp đồng vừa ký. Việc này chỉ xảy ra với hợp đồng có thi công (Thi công, Thiết kế và thi công, Cấp phép và thi công, Thiết kế cấp phép và thi công) của dự án chưa hoàn thành hoặc hủy. Với loại hợp đồng khác, hoặc nếu lúc ký dự án chưa có BOQ dự thầu đã duyệt, hợp đồng vẫn ký được và BOQ không đổi; khi BOQ đã duyệt, PM (hoặc BGĐ) mở BOQ dự thầu đã duyệt mới nhất, chọn **Chuyển thành BOQ hợp đồng**, chọn hợp đồng đã ký rồi xác nhận. Bản được chuyển giữ nguyên file và dòng, không tạo file mới, và từ đó là hạn mức cho yêu cầu vật tư, RFQ và kho. Mỗi dự án chỉ chuyển một lần. Khi BOQ hợp đồng khác BOQ dự thầu, hoặc có thay đổi sau hợp đồng, Cung ứng/QS chọn **Upload BOQ hợp đồng** ở mục BOQ của trang Dự án, chọn hợp đồng đã ký và file đã điền. Hệ thống tạo phiên bản Nháp; Cung ứng/QS **Gửi duyệt** ở trang chi tiết BOQ, PM của dự án hoặc BGĐ **Duyệt**. Người lập và người gửi duyệt BOQ không tự duyệt, kể cả khi người đó là PM. Việc Cung ứng kiểm soát BOQ đã ký sau hợp đồng là bước riêng, không thay cho báo giá đầu vào.

**Tài chính rà soát thương mại.** Sau khi Kinh doanh duyệt báo giá, Tài chính rà soát điều kiện hợp đồng, bảo lãnh và điều khoản thanh toán: đánh dấu checklist, ghi nhận xét, rồi một người khác duyệt độc lập.

- **Gửi khách** chỉ mở khi báo giá thuộc một Dự án và có rà soát thương mại **Đã duyệt** trong nhóm công việc chưa hủy. Báo giá chưa có dự án sẽ được yêu cầu gắn dự án trước.
- Rà soát gắn với đúng phiên bản báo giá. Sửa giá sau khi duyệt đưa báo giá về **Nháp**; Kinh doanh phải duyệt lại và Tài chính phải rà soát lại.
- **Yêu cầu Tài chính rà soát** tạo nhóm công việc mới nếu chưa có nhóm dùng được, hoặc mở nhóm hiện có. Bản rà soát của phiên bản cũ giữ làm lịch sử.
- Khi ký hợp đồng đầu ra từ báo giá, dùng lại hồ sơ Tài chính đã duyệt của đúng phiên bản báo giá đó.

**Tài chính rà soát hồ sơ thầu.** Tài chính rà soát hồ sơ tài chính của gói thầu trước khi nộp. Gói thầu chỉ chuyển **Đang chuẩn bị → Đã nộp** khi có rà soát này **Đã duyệt** (cùng các điều kiện ở [3.1.5](#315-đấu-thầu)).

Khi gửi duyệt giá đầu vào hoặc rà soát Tài chính, xem kỹ email xem trước trước khi xác nhận (chi tiết ở [12.2](#122-mẫu-email-và-email-gửi-duyệt)).

#### Bàn giao, quyết toán và bảo hành (cổng 6)

Khi đã bàn giao và quyết toán xong cả hợp đồng bán ra lẫn hợp đồng mua vào, quản lý dự án mở **Dự án**, chọn dự án và tìm phần **Bàn giao, quyết toán và bảo hành**. Cổng 6 là bước kiểm tra cuối của công trình; rê chuột (hoặc chạm) vào dấu **(i)** cạnh tiêu đề để đọc giải thích. Các phần khác của trang dự án cũng giữ phần giải thích sau dấu **(i)** để trang gọn.

1. Trước hết, mở hợp đồng bán ra có thi công, bấm **Sửa** và nhập **Số tháng bảo hành** (từ 0 đến 120).
2. Nếu còn thiếu điều kiện, phần này liệt kê từng mục kèm nút **Mở**:
   - Dự án phải Đang thực hiện.
   - Có biên bản bàn giao **Đã bàn giao**, không còn biên bản chưa hoàn tất hoặc đang **Chủ đầu tư trả lại**.
   - Mọi nhóm hồ sơ hoàn công bắt buộc đã duyệt và không còn lỗi tồn đọng (Punch) chưa xác minh. Cổng 6 đọc lại hai điều này, nên nhóm mới thêm hoặc lỗi mở sau bàn giao vẫn chặn. Nếu không nhóm nào được đánh dấu bắt buộc, cổng 6 cũng chặn cho đến khi quản trị viên đánh dấu lại.
   - Mọi hợp đồng bán ra có thi công đã quyết toán hoặc thanh lý và đã có số tháng bảo hành. Hợp đồng loại này đã qua Nháp thì không đổi được sang loại không có thi công.
   - Mọi hợp đồng mua vào chưa hủy của dự án (nhà cung cấp, thầu phụ, tổ đội) đã quyết toán hoặc thanh lý.

   Mỗi hợp đồng chưa đạt hiện một dòng có số hợp đồng.

   Ghi nhận quyết toán trên trang hợp đồng cần quyền **Quản lý hợp đồng**, cùng quyền **Xem toàn bộ hợp đồng** hoặc là người phụ trách hợp đồng đó. Theo quyền mặc định, Cung ứng, QS và Kế toán không ghi được: nhờ người phụ trách có quyền, trưởng bộ phận Kinh doanh hoặc quản trị viên. Điều kiện ghi: hợp đồng đang **Đang thực hiện** (hợp đồng **Tạm dừng** thì bấm **Tiếp tục thực hiện** trước), đã tải **Biên bản quyết toán (HD-04)** ở tab **Tài liệu**, nhập ngày quyết toán và giá trị quyết toán lớn hơn 0. Chi tiết các bước ở phần hợp đồng bên dưới.
3. Khi đủ, bấm **Trình duyệt cổng 6**, chọn một người duyệt (mỗi người hiện kèm vai trò và phòng) trong danh sách người giữ quyền **Duyệt cổng dự án (bàn giao, đóng dự án, mở lại)** (không có chính bạn và người lập dự án) và gửi. Nếu danh sách trống, nhờ quản trị viên cấp quyền đó cho một vai trò.
4. Người được chọn (hoặc người được ủy quyền) nhận thông báo, thấy đề nghị trong **Chờ tôi duyệt** và bấm **Duyệt cổng 6** hoặc **Trả lại** kèm lý do. Quản lý dự án thấy lý do trả lại và trình lại được. Nếu trong lúc chờ có điều kiện không còn đạt (ví dụ một hợp đồng mua vào mới chưa quyết toán), đề nghị hiện **Chưa duyệt được cổng 6 vì còn:** kèm từng mục và nút **Mở**, nút **Duyệt cổng 6** bị khóa, vẫn **Trả lại** được.
5. Sau khi duyệt, màn hình hiện **Hạn bảo hành**: ngày duyệt cộng số tháng lớn nhất trong các hợp đồng bán ra có thi công.

Dự án mà mọi hợp đồng bán ra chỉ là thiết kế, xin phép hoặc tư vấn, và dự án chưa khởi công, chưa có biên bản bàn giao chưa hủy, biên bản nghiệm thu đã duyệt hay nhật ký công trường đã xác nhận, thì phần này ghi **Không áp dụng cổng 6** và không có nút trình. Cổng 7 của dự án đó không đòi cổng 6 và hạn bảo hành (quyết định ủy quyền 22/12/2026). Nếu dự án đã khởi công hoặc có một trong các bản ghi thi công trên mà hợp đồng thi công bị hủy, chuyển sang dự án khác hoặc xóa, cổng 6 vẫn áp dụng và báo thiếu hợp đồng thi công.

#### Đóng dự án (cổng 7)

Sau khi cổng 6 được duyệt và hết hạn bảo hành (dự án không áp dụng cổng 6 thì không cần), quản lý dự án mở **Dự án**, chọn dự án và tìm phần **Cổng 7: đóng dự án** (ngay dưới cổng 6).

1. Nếu còn thiếu điều kiện, phần này liệt kê từng mục kèm nút **Mở**: cổng 6 chưa duyệt, chưa hết hạn bảo hành, đợt thu chưa thu đủ, đợt trả của hợp đồng mua vào chưa thanh toán, đề nghị thanh toán chưa chi, hợp đồng chưa **Thanh lý** (Quyết toán chưa đủ; thanh lý cần tệp HD-05, ngày thanh lý và mọi đợt đã trả, nên cũng là bằng chứng đã giải tỏa bảo lưu), phiếu khiếu nại còn mở, và từng điều kiện hoàn thành của dự án chưa xong (hợp đồng, công việc, vật tư, kho, tiến độ thiết kế, thi công, bàn giao). Chưa cần làm xong theo thứ tự: mỗi mục có nút **Mở** đến nơi xử lý.
2. Khi đủ, bấm **Trình duyệt cổng 7**, ghi **Bài học kinh nghiệm** (bắt buộc), chọn một người duyệt trong danh sách người giữ quyền **Duyệt cổng dự án (bàn giao, đóng dự án, mở lại)** và gửi.
3. Người được chọn bấm **Duyệt đóng dự án** hoặc **Trả lại** kèm lý do. Nếu trong lúc chờ còn mục chưa đạt, đề nghị hiện **Chưa duyệt được cổng 7 vì còn:** kèm từng mục, nút duyệt bị khóa, vẫn trả lại được. Duyệt xong, dự án chuyển **Hoàn thành**. Không đổi trạng thái sang Hoàn thành bằng cách sửa dự án.
4. Muốn làm tiếp sau khi đóng: người giữ quyền duyệt cổng bấm **Mở lại dự án** trên trang dự án, ghi lý do. Nếu khách hàng đã lưu trữ, khôi phục khách hàng trước. Dự án về **Đang thực hiện** và cổng 7 trình lại được. Dự án đã đóng trước khi có cổng 7 hiện dòng "đã đóng trước khi có cổng 7" thay cho danh sách điều kiện.

Người được chọn và người trình cũng nhận email duyệt (xem [12.1](#121-các-loại-email)); người chưa có email hợp lệ không hiện trong danh sách chọn, nên cần bổ sung email trong hồ sơ người dùng trước. Sau khi đóng, trang dự án chỉ xem: nút **Sửa** và **Đổi mã dự án** bị tắt cho tới khi mở lại. Bài học kinh nghiệm hiện trong phần cổng 7 của dự án đã đóng.

Trong thời gian nhắc bảo hành, quản lý dự án và người sở hữu hợp đồng bán ra có thi công chưa hủy nhận một thông báo. Nếu chưa có ai nhận, hệ thống thử lại đến hết ngày hết hạn bảo hành. Dự án đã hủy hoặc hoàn thành không nhận nhắc. Quản trị viên chỉnh số ngày nhắc (mặc định 30) ở **Cài đặt**, thẻ **Hạn mức**, mục **Nhắc trước khi hết bảo hành**.

#### Phiếu khiếu nại và bảo hành (PH-12)

Mọi ý kiến khiếu nại hoặc yêu cầu bảo hành của khách phải có một phiếu. Mở **Phiếu khiếu nại** trong **CRM**, ngay sau mục **Hợp đồng**, hoặc tìm qua ô **Tìm trang**. Danh sách có các tab trạng thái kèm số phiếu và tab **Chờ tôi** cho phiếu đang chờ bạn. Mỗi dòng hiện nội dung phản ánh, dự án và trạng thái. Chấm đỏ báo phiếu cần bạn xử lý. Bấm một dòng để mở phiếu và xem bước tiếp theo.

1. Mọi nhân viên bấm **Lập phiếu mới**: chọn dự án (khách hàng hiện theo dự án), loại **Khiếu nại** hoặc **Bảo hành**, ngày nhận, nội dung và ảnh PNG hoặc JPG. Người lập chỉ thấy phiếu mình lập. Thành viên đội dự án (người được cấp quyền xem phiếu của dự án, mặc định là mọi vai trò xem được dự án) thấy phiếu của dự án mình; Trưởng bộ phận Kinh doanh và Ban giám đốc thấy mọi phiếu. Quản trị viên cấp thêm quyền này ở **Phân quyền**.
2. Ban giám đốc nhận thông báo, chọn phiếu rồi bấm **Giao người xử lý**. Danh sách chỉ có người giữ quyền **Xử lý phiếu khiếu nại**, không có người lập phiếu. Nếu danh sách trống, báo quản trị viên cấp quyền đó cho một vai trò.
3. Người được giao (thường là PM) bấm **Ghi cách xử lý**: giải đáp bằng văn bản, hoặc lập phương án sửa. Với phương án sửa, chọn **người thực hiện** trong đội dự án và **hạn hoàn thành**: người đó nhận thông báo và thấy việc trong **Việc của tôi**. Phiếu liệt kê các việc đã giao, bấm **Mở công việc** để xem.
4. Khi khách xác nhận, người được giao bấm **Đóng phiếu**: tải tệp xác nhận, hoặc ghi chú kèm ngày khách xác nhận, rồi chọn kết luận khiếu nại hợp lý hay không. Thiếu một trong hai thì hệ thống không đóng và nói rõ còn thiếu gì.
5. Khiếu nại kết luận hợp lý cần chọn **Hạn hoàn thành việc cải tiến** khi đóng phiếu, và tạo **Công việc cải tiến** ngay trong phiếu (cũng hiện trong **Việc của tôi**). Người được giao ghi nguyên nhân, cách phòng ngừa, rồi ghi kết quả **Kiểm tra hiệu quả** (ví dụ: không có khiếu nại mới sau 2 mùa mưa) và bấm **Đánh dấu đã xong**; thiếu một trong ba mục chữ thì chưa đánh dấu xong được. Phiếu bảo hành không có công việc này.
6. Khách báo lại: người được giao, hoặc người phân công, bấm **Mở lại phiếu** kèm lý do. Phiếu về **Đã giao**, lịch sử được giữ.

**Ghi trễ.** Phiếu lập sau ngày nhận hiện nhãn **Ghi trễ {số} ngày** cạnh ngày nhận, ở danh sách và trong khung chi tiết. Bản cập nhật tính nhãn này cho cả phiếu đã có.

**Hạn xử lý và nhắc quá hạn.** Quản trị viên đặt số ngày xử lý cho khiếu nại và cho bảo hành ở **Cài đặt → Giới hạn và duyệt** (0 đến 365 ngày lịch, mặc định 5; 0 là không đặt hạn và không nhắc). Bản cập nhật đặt 5 ngày cho cả hai loại nếu trước đó cả hai đang là 0. Phiếu lập sau đó có hạn bằng ngày nhận cộng số ngày, hiện **Quá hạn** khi đã qua hạn. Phiếu quá hạn được nhắc một lần: người xử lý và người được ủy quyền; phiếu chưa giao, hoặc người xử lý không còn quyền, thì nhắc người phân công. Đóng phiếu thì không nhắc nữa; mở lại thì hạn tính từ ngày mở lại và được nhắc lại một lần. Đổi số ngày không đổi hạn của phiếu đang mở. Số ngày này là mục tiêu nội bộ. Hợp đồng ghi hạn khác thì làm theo hợp đồng. Với dự án đầu tư công hoặc PPP, phải trả lời khiếu nại bằng văn bản trong 7 ngày kể từ ngày nhận, nên đừng đặt số ngày khiếu nại lớn hơn 7 nếu công ty có dự án loại này. Với khách mua để tiêu dùng, sinh hoạt, hãy báo đã tiếp nhận trong 3 ngày làm việc. Hệ thống không nhắc hai mốc này.

**Làm thay khi vắng mặt.** Người xử lý tạo ủy quyền loại **Xử lý phiếu khiếu nại, bảo hành** ở **Việc của tôi → Ủy quyền duyệt**. Trong khoảng ngày đó, người nhận thấy các phiếu đang giao cho người ủy quyền, kèm nhãn **Xử lý thay**, và được ghi cách xử lý, thêm tệp, đóng, mở lại. Người nhận không giao phiếu, không sửa công việc cải tiến và không làm thay trên phiếu do mình lập. Người xem được phiếu thấy tên cả hai người trong mục **Xử lý thay** dưới lịch sử phiếu. Hai bên vẫn xem được những lần làm thay của mình ở trang **Ủy quyền duyệt**. Hết hạn hoặc thu hồi thì mất quyền ngay.

Xóa dự án cần quyền riêng **Xóa vĩnh viễn dự án**, đủ cho mọi dự án dù bạn không phải người quản lý hay người tạo; mặc định chỉ Quản trị cấp cao và Quản trị viên có, ADMIN cấp thêm cho vai trò khác ở **Quản lý vai trò**. Xóa dự án xóa luôn phiếu khiếu nại và tệp của phiếu. Chưa đóng dự án theo số phiếu mở (cổng 7, xem [issue #529](https://github.com/daonguyen1610/Nihome31042025/issues/529)).

### 3.1 CRM, Báo giá, Đấu thầu, Hợp đồng

**Sơ đồ luồng chính.** Chỉ vẽ phần đã có trong hệ thống. Quy tắc chi tiết nằm ở `specs/002-crm-sales/spec.md`.

*Đường bán hàng tổng thể*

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

*Vòng đời Báo giá*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Nhap: Tạo báo giá
  Nhap --> ChoKD: Gửi duyệt, chọn một<br/>người mỗi bước
  ChoKD --> ChoBGD: Người Kinh doanh được<br/>chọn duyệt
  ChoKD --> Nhap: Trả lại, bắt buộc có<br/>lý do
  ChoKD --> Nhap: Người phụ trách hoặc<br/>người xem mọi báo giá<br/>rút về Nháp
  ChoBGD --> DaDuyet: Người Ban Giám đốc<br/>được chọn duyệt
  ChoBGD --> Nhap: Trả lại, bắt buộc có<br/>lý do
  ChoBGD --> Nhap: Người phụ trách hoặc<br/>người xem mọi báo giá<br/>rút về Nháp
  DaDuyet --> Nhap: Sửa giá sau duyệt
  DaDuyet --> DaGui: Gửi khách, cần rà soát<br/>Tài chính đúng phiên<br/>bản
  DaDuyet --> DaChot: Ký hợp đồng nguồn
  DaGui --> DaChot: Ký hợp đồng nguồn
  DaDuyet --> KhongThanhCong: Ghi lý do
  DaGui --> KhongThanhCong: Ghi lý do
  HetHan --> KhongThanhCong: Ghi lý do
  DaGui --> HetHan

  state "Nháp" as Nhap
  state "Chờ Kinh doanh kiểm tra" as ChoKD
  state "Chờ Ban Giám đốc phê duyệt" as ChoBGD
  state "Đã duyệt" as DaDuyet
  state "Đã gửi khách" as DaGui
  state "Đã chốt" as DaChot
  state "Không thành công" as KhongThanhCong
  state "Hết hạn" as HetHan
```

*Vòng đời Hợp đồng bán ra*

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
  QuyetToan --> ThanhLy: Mọi đợt thanh toán đã<br/>thanh toán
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

*Duyệt Hợp đồng mua vào theo hạn mức A*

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

*Cổng 1: đánh giá cơ hội*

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
  E -->|"Duyệt"| F["Qua Cổng 1: mở Tạo báo<br/>giá, chuyển Báo giá/Đấu<br/>thầu, tạo hợp đồng"]
  F --> F1["Mã tạm TMP đổi thành mã<br/>PJ, ghi lịch sử đổi mã"]
  E -->|"Dừng, cần lý do thua"| G["Cơ hội Thua"]
```

*Giá báo giá theo phương thức BOQ*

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

*Đấu thầu: sáu bước*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  S1["1. Nhận thông tin"] --> S2["2. Lập kế hoạch đấu thầu"]
  S2 --> S3["3. Triển khai lập hồ sơ<br/>thầu"]
  S3 --> S4["4. Đánh giá hồ sơ thầu"]
  S4 --> G2{"Cổng 2: TBP Kinh doanh<br/>kiểm tra, rồi BGĐ duyệt"}
  G2 --> S5["5. Nộp thầu"]
  G2 -->|"Trả lại"| G2
  S5 --> S6["6. Kết quả đấu thầu"]
  S6 -->|"Trúng"| W["Tạo cơ hội: về Thương thảo"]
  S6 -->|"Trượt"| X["Trượt"]
```

#### 3.1.1 Khách hàng

Lưu khách hàng cá nhân và doanh nghiệp, nhiều người liên hệ cho mỗi khách, thông tin pháp lý (mã số thuế, địa chỉ, người đại diện). Khách hàng liên kết với Lead, Cơ hội, Báo giá, Hợp đồng và Dự án. Trạng thái: tiềm năng, đang giao dịch, đã ký, ngừng giao dịch. Trang chi tiết có tổng quan, người liên hệ, lịch sử chăm sóc (nhắc gọi lại, nhắc thăm) và các bản ghi liên quan.

Chọn một trong năm **Nhóm khách hàng** để lọc nhanh. Số cạnh mỗi nhóm đếm khách bạn được xem sau khi áp dụng tìm kiếm và các bộ lọc khác. Khách tạm ngưng có nhãn **Ngưng** cạnh tên nhóm. Trong mục **Đang dùng**, **Xuất Excel** thêm cột nhóm và lấy mọi trang khớp bộ lọc.

Hệ thống xếp khách theo điều kiện đầu tiên thỏa mãn trên các hồ sơ chưa lưu trữ, kể cả hồ sơ bạn cần quyền riêng để mở.

1. **Đã ký hợp đồng** nếu có hợp đồng đầu ra Đã ký, Đang thực hiện hoặc Tạm dừng.
2. **Hoàn thành dự án** nếu có dự án Hoàn thành.
3. **Đã ký hợp đồng** nếu có hợp đồng đầu ra Đã quyết toán hoặc Đã thanh lý.
4. **Có báo giá** nếu có báo giá Đã duyệt, Đã gửi khách, Đã chốt, Không thành công hoặc Hết hạn.
5. **Có cơ hội** nếu có ít nhất một Cơ hội, kể cả đã Thua.
6. **Chưa có cơ hội** trong các trường hợp còn lại.

Để ngừng dùng một khách hàng, mở hồ sơ, bấm **Lưu trữ** và nhập lý do.
Nếu khách còn việc đang mở hoặc còn hạn bảo hành, màn hình liệt kê các mục
cần xử lý. Khách hàng đã lưu trữ rời danh sách Đang dùng, bản xuất, ô chọn
khi lập hồ sơ mới và danh sách nhắc chăm sóc. Lịch sử và tệp vẫn xem được
theo quyền hiện có. Nhân viên vẫn có thể lập và xử lý phiếu khiếu nại hoặc
bảo hành của dự án theo quyền được cấp.

Mở mục **Đã lưu trữ** để xem lý do hoặc bấm **Khôi phục**. Khách hàng có thể
được khôi phục bất kỳ lúc nào nếu tác vụ xóa vĩnh viễn không chặn. Khôi phục
giữ trạng thái quan hệ và người phụ trách. Khi mã số thuế hoặc số điện thoại
trùng với khách đã lưu trữ, đề nghị người có quyền khôi phục khách đó. Nếu
tác vụ xóa vĩnh viễn đang chặn, chờ tác vụ xong hoặc ghi lý do để tạo khách trùng.

Khi bạn sửa số điện thoại, đổi hoặc xóa người liên hệ chính của khách hàng cá nhân,
hệ thống chỉ kiểm tra trùng nếu số chính thay đổi. Khi bạn xóa người liên hệ chính,
hệ thống chọn người được thêm sớm nhất trong số còn lại. Nếu số mới trùng với
khách khác, nhập lý do và xác nhận để tiếp tục hoặc bấm **Hủy** để giữ nguyên hồ sơ.

Người có quyền **Xóa vĩnh viễn khách hàng** mở bảng ảnh hưởng từ mục **Đã lưu trữ**.
Xử lý các mục chặn, rồi nhập mã `CUSTOMER-{id}` hiển thị trên màn hình để xác nhận.
Cơ hội, Gói thầu, Hợp đồng và Dự án còn liên kết vẫn chặn xóa sau khi đã đóng.
Nếu hệ thống trả mã tác vụ, mở mã đó để theo dõi.

Khi thêm khách hàng doanh nghiệp, **Người liên hệ chính** là người sales làm việc trực tiếp (tên, SĐT, email), tách khỏi người đại diện theo pháp luật. Các ô không bắt buộc, nhập sau được: tên tiếng Anh (tên khách hàng là tên tiếng Việt), năm sinh và địa chỉ người đại diện; năm sinh không được sau năm hiện tại. Khách hàng cá nhân không có các ô này. Khi ghi lịch sử chăm sóc, chọn **Ngày chăm sóc** (mặc định hôm nay, không chọn được ngày tương lai) để ghi lại cuộc gọi hoặc buổi thăm đã diễn ra trước đó.

**Lĩnh vực kinh doanh** (không bắt buộc): chọn từ danh mục 35 lĩnh vực của NICON (dữ liệu chuẩn `business_sector`, quản trị viên chỉnh tập trung), gõ vài chữ để tìm. **Chi tiết ngành nghề** tự nhập, ví dụ "Sản xuất bao bì giấy cho ngành thực phẩm". Danh sách lọc được theo lĩnh vực; **Xuất Excel** có cả hai cột này. Lĩnh vực bị tắt trong danh mục vẫn giữ trên khách hàng đã chọn nó.

Tab **Tài liệu** của khách hàng tải được nhiều tệp một lần. Tệp nào lỗi thì ô chọn giữ lại đúng tệp đó cùng nhãn; bấm **Tải lên** để gửi lại. Không chọn lại cả lô, vì các tệp đã tải được sẽ bị tạo thêm lần nữa. Máy chủ có thể đã lưu tệp dù màn hình báo lỗi: danh sách bên dưới tải lại ngay, và gửi lại tệp đó với nhãn cũ không tạo bản trùng.

Không xóa được khách hàng còn Cơ hội (tính cả cơ hội đã lưu trữ), Gói thầu, Hợp đồng hoặc Dự án độc lập; xử lý từng bản ghi đó trước (xem [3.4.7](#347-xóa-vĩnh-viễn)).

#### 3.1.2 Lead

Mở **CRM → Quản lý Khách hàng → Lead** để xem Lead trong phạm vi của bạn, gồm cả Lead chưa gắn khách hàng. Liên kết Lead từ danh bạ hoặc thông báo vẫn mở hồ sơ trong tab này.

Ghi nhận lead theo nguồn (marketing, giới thiệu…), chọn nhân viên kinh doanh phụ trách trong danh sách (không chọn sẵn ai, kể cả khi tạo Lead từ liên hệ), lưu lịch sử tư vấn. Danh sách lọc theo nguồn, trạng thái, người phụ trách, phân khúc.

Mỗi Lead có một phân khúc lấy từ dữ liệu chuẩn `lead_segment`: mặc định Chưa phân loại, Nhà ở, Thương mại, Khách sạn – nghỉ dưỡng. Quản trị viên chỉnh danh mục này tập trung.

**Chuyển Lead thành Cơ hội:** hệ thống tạo (hoặc dùng lại) khách hàng, đồng thời tạo Cơ hội mới và một Dự án ở trạng thái **Lập kế hoạch**. Khảo sát, báo giá, hợp đồng tạo sau đó tự mang dự án này. Chuyển vào một Cơ hội có sẵn thì không tạo dự án. Hoàn tác một lần chuyển đổi vừa làm chỉ xóa dự án tự tạo khi dự án chưa có gì gắn vào. Cơ hội tự tạo đã có ghi chú hoặc phiếu đánh giá thì được giữ lại, chỉ gỡ liên kết với Lead.

#### 3.1.3 Cơ hội

Theo dõi giá trị dự kiến (VND), xác suất và giai đoạn. Có màn hình danh sách và bảng Kanban theo giai đoạn.

| Giai đoạn | Giá trị lưu |
|---|---|
| Tiếp cận | `Prospecting` |
| Khảo sát | `Qualification` |
| Báo giá / Đấu thầu | `Proposal` |
| Thương thảo | `Negotiation` |
| Ký hợp đồng | `Won` |
| Thua | `Lost` |

- Cơ hội mới luôn bắt đầu ở **Tiếp cận** và đi lần lượt; không nhảy cóc, không lùi.
- **Thua** chọn được từ bất kỳ giai đoạn đang mở, bắt buộc lý do và ghi chú.
- **Ký hợp đồng** cần một hợp đồng liên kết có ngày ký và không ở trạng thái Nháp hoặc Đã hủy. Nếu bị chặn, kiểm tra hợp đồng, nhờ người phụ trách hợp đồng xem lại rồi thử lại.
- Hợp đồng đủ điều kiện cuối cùng của một Cơ hội đã ký không được hủy hay gỡ liên kết, trừ khi còn hợp đồng đủ điều kiện khác. Xóa vĩnh viễn thì được, nhưng chỉ người có quyền “Huỷ hợp đồng đã ký” mới xóa được hợp đồng này: bảng ảnh hưởng báo Cơ hội đã thắng sẽ không còn hợp đồng hợp lệ, và sau khi xóa Cơ hội trở về **Đàm phán** (bỏ báo giá thắng, có dòng lịch sử). Quy tắc hủy và gỡ liên kết có hiệu lực ngay khi hợp đồng bán ra được đánh dấu Đã ký, vì lúc đó Cơ hội tự sang Ký hợp đồng (xem [3.1.7](#317-hợp-đồng)).
- Cơ hội đang Thua không đổi khi hợp đồng liên kết được ký. Trang hợp đồng hiện cảnh báo để người phụ trách kiểm tra.
- Dữ liệu cũ đã được chuyển một lần khi triển khai: Won có hợp đồng giữ Ký hợp đồng, Won không có hợp đồng thành Thương thảo, Lost được bổ sung lý do.

Trang chi tiết liệt kê các hợp đồng liên kết (với người có quyền xem); bấm số hợp đồng để mở, tải bản scan đã ký hoặc đổi trạng thái.

**Cổng 1: phiếu đánh giá cơ hội (PH-01).** Cơ hội ở Tiếp cận hoặc Khảo sát phải qua Cổng 1 trước khi tạo báo giá, chuyển sang Báo giá / Đấu thầu hoặc tạo hợp đồng. Cơ hội đã ở Báo giá / Đấu thầu trở đi coi là đã qua cổng; hệ thống không chuyển dữ liệu cũ. Báo giá cũ của cơ hội chưa qua cổng vẫn còn, nhưng tạo hợp đồng từ cơ hội đó bị chặn.

- Mở trang chi tiết cơ hội, bấm **Mở phiếu đánh giá**. Phần **Đọc từ hồ sơ** tự lấy người liên hệ, dự án và địa chỉ công trình, diện tích và các phiếu khảo sát (BB-01). Phần **Nội dung đánh giá** do người phụ trách cơ hội nhập, hoặc do người được xem mọi cơ hội (mặc định là Trưởng bộ phận Kinh doanh, Admin) nhập thay; nhân viên Kinh doanh khác chỉ xem được cơ hội của mình nên không nhập hộ: loại hợp đồng dự kiến (Thiết kế, Thiết kế và thi công riêng, D&B chào giá, D&B đấu thầu), yêu cầu chính của khách và bốn mức rủi ro (pháp lý, tài chính khách hàng, kỹ thuật, năng lực công ty). Rủi ro mức Cao phải ghi chú lý do.
- Bấm **Gửi duyệt** khi phiếu đã lưu và không còn mục thiếu. Nếu còn thiếu, phiếu liệt kê từng mục kèm nút **Bổ sung** dẫn tới nơi sửa (khách hàng, dự án, khảo sát). Phiếu cần ít nhất một phiếu khảo sát đã hoàn thành.
- Luồng duyệt là luồng **Cổng 1 đánh giá cơ hội** trong Cài đặt → Luồng duyệt. Khi chưa cấu hình, mặc định là Trưởng bộ phận Kinh doanh kiểm tra rồi Ban Giám đốc duyệt. Người gửi chọn người duyệt cho từng bước. Người gửi và người phụ trách cơ hội không tự duyệt, và một người chỉ duyệt một bước.
- Người duyệt ở bước hiện tại thấy phiếu trong **Việc của tôi → Chờ tôi duyệt**, mở được cơ hội để xem và chọn **Duyệt**, **Trả lại** hoặc, ở bước cuối, **Dừng**. **Trả lại** cần lý do; phiếu về Nháp để người phụ trách sửa và gửi lại. **Dừng** cần lý do thua và ghi chú; cơ hội chuyển sang Thua.
- Bước cuối được duyệt thì phiếu thành **Đã qua Cổng 1** và nút **Tạo Báo giá**, **Tạo hợp đồng** dùng được. Phiếu đang chờ duyệt hoặc đã duyệt chỉ để xem.

Mở **Quản lý Khách hàng → Cơ hội** để tìm và thao tác trên các Cơ hội bạn có quyền xem. Trong chi tiết khách hàng, tab **Cơ hội** chỉ hiện Cơ hội của khách đó. Tab **Dự án / Báo giá / Hợp đồng** hiện ba loại hồ sơ theo quyền xem của bạn. Bạn vẫn có thể mở Cơ hội hoặc phiếu Cổng 1 từ liên kết đã nhận.

**Báo giá từ Cơ hội.** Nút **Tạo Báo giá** điền khách hàng, dự án và Cơ hội đủ điều kiện. Tab **Báo giá** của Cơ hội liệt kê trạng thái, phiên bản, tổng tiền và báo giá thắng.

**Báo giá từ danh sách Báo giá.** Chọn khách hàng trước. Để trống Dự án nếu muốn xem Cơ hội ở mọi dự án của khách. Form điền sẵn khi có đúng một Cơ hội đủ điều kiện. Nếu có nhiều, bạn tự chọn.

Khi danh sách trống, mở phiếu Cổng 1 hoặc mở Cơ hội để gắn Dự án nếu form có liên kết. Nếu khách chưa có Cơ hội, bấm **Tạo Cơ hội mới** hoặc xin quyền Quản lý Cơ hội. Nếu form báo ngoài phạm vi, hãy đổi bộ lọc hoặc chọn khách hàng khác.

**Thiết kế trước hợp đồng.** Kinh doanh có thể gắn Dự án của cùng khách hàng khi tạo/sửa Cơ hội.

- **Liên kết Dự án** mở ô chọn dự án. **Tạo Dự án mới** mở form Dự án với khách hàng đã chọn sẵn; tạo xong quay lại Cơ hội và lưu để xác nhận liên kết. Tạo dự án ở đây cần cả quyền quản lý Cơ hội và quyền quản lý Dự án; PM quản lý được dự án được giao nhưng không tạo được bản ghi bán hàng này.
- **Tạo hồ sơ thiết kế** (cạnh **Tạo Báo giá**, khi Cơ hội chưa Thua) mở hộp thoại ngay trên Cơ hội. Chọn Dự án, rồi chọn hợp đồng nếu cần. Có thể gán Chủ nhiệm, Chủ trì và người trực tiếp thực hiện theo từng vai trò. Khi lưu, hệ thống gắn Dự án vào Cơ hội và mở hồ sơ ở giai đoạn Ý tưởng. Nếu đã có hồ sơ chưa hủy, người có quyền xem dùng **Mở hồ sơ thiết kế**.
- Tạo trực tiếp từ danh sách Hồ sơ thiết kế cần quyền quản lý Hồ sơ thiết kế, quản lý Cơ hội và quản lý đội ngũ Dự án; vai trò chỉ có quyền Thiết kế không khởi tạo được.

**Tạo hợp đồng từ Cơ hội.** Với Cơ hội chưa Thua, **Tạo hợp đồng** mở hợp đồng nháp kèm khách hàng và dự án. Không bắt buộc báo giá khi khách đã đồng ý giá trị. Nếu có báo giá đã duyệt còn dùng được, form điền sẵn báo giá và giá. Dự toán gói thầu không phải là báo giá CRM.

#### 3.1.4 Báo giá

| Trạng thái | Ý nghĩa |
|---|---|
| Nháp | Đang soạn |
| Chờ duyệt nội bộ | Đã gửi người duyệt |
| Đã duyệt | Đã duyệt nội bộ |
| Đã gửi khách | Đã gửi email cho khách |
| Đã chốt | Hợp đồng nguồn đã ký hoặc báo giá cũ đã ghi khách duyệt |
| Không thành công | Kinh doanh ghi lý do báo giá không thành công |
| Hết hạn | Quá ngày hiệu lực |
| Đã huỷ | Ngừng |

Luồng tạo và duyệt xem [3.0.2](#302-công-việc-phòng-ban-trước-hợp-đồng). Trang chi tiết có lịch sử phiên bản, so sánh phiên bản, duyệt nội bộ và **Tải Excel báo giá**. File Excel báo giá có bản Việt, Anh, Trung, Nhật; giữ thông tin khách hàng, Cơ hội, dòng giá (BOQ hoặc suất đầu tư), chiết khấu, VAT và tổng cuối dưới dạng số. Bấm lưu lại khi mạng lỗi không tạo báo giá trùng.

**Tải báo giá lên.** Chọn khách hàng đang dùng và tải một tệp chính. Dự án có thể chọn trong danh sách, nhập tên hoặc để trống. Cơ hội là tùy chọn. Nếu chọn Cơ hội, hồ sơ đó phải qua Cổng 1 và thuộc cùng khách hàng. Chọn **Lập từ suất đầu tư hoặc BOQ** để dùng cách tính giá trong hệ thống.

Trước khi gửi duyệt báo giá tệp, chọn loại báo giá, nhập giá sau chiết khấu và trước VAT, chi phí dự kiến và hạn hiệu lực. VAT mặc định là 0%. Khi gửi, chọn một người cho mỗi bước duyệt. Hệ thống khóa tệp trong lúc chờ và giữ tệp đã gửi trong lịch sử. Khi đổi giá hoặc phạm vi, tải tệp chính mới trước khi gửi lại. Tệp đính kèm bổ sung sau duyệt có nhãn riêng.

Báo giá tệp duyệt nội bộ. Sau duyệt, tải tệp để gửi cho khách bên ngoài hệ thống. Muốn dùng báo giá làm nguồn hợp đồng, gắn Dự án và yêu cầu Tài chính rà soát đúng phiên bản trước khi ký. Có thể ghi **Không thành công** kèm lý do khi báo giá đã duyệt, đã gửi khách hoặc hết hạn và không còn gắn với hợp đồng chưa hủy.

**Loại báo giá, chi phí dự kiến và biên lợi nhuận.** Báo giá có thêm ba thông tin cho người duyệt:

- **Loại báo giá:** Thiết kế, Thi công hoặc Thiết kế và Thi công. Chọn ngay khi bấm **Tạo báo giá**, nên đến bước Gửi duyệt không phải chọn lại; ô này nằm ở khối **Điều kiện báo giá** đầu tab Nội dung, đổi được khi sửa. Khi tạo hợp đồng từ báo giá, form hợp đồng điền sẵn loại này; người lập vẫn đổi được.
- **Chi phí dự kiến** (trước VAT, cùng loại tiền với báo giá). Khi chọn báo giá đầu vào đã duyệt, hệ thống điền sẵn tổng khối lượng nhân đơn giá của báo giá đó. Người lập sửa được, vì báo giá đầu vào có thể chỉ gồm một phần công việc.
- **Biên lợi nhuận dự kiến** = (giá trước VAT sau chiết khấu − chi phí dự kiến) / giá trước VAT sau chiết khấu × 100, làm tròn một chữ số thập phân. Ví dụ: giá 1,000,000,000, chiết khấu 10%, chi phí 720,000,000 cho biên 20,0%. Giá bằng 0 thì hiện "Chưa có". Số này hiện ở cột tóm tắt bên phải và ở tab **Phiên bản**.

Loại và chi phí là bắt buộc khi **Gửi duyệt**; thiếu một trong hai thì hệ thống không cho gửi. Báo giá cũ giữ nguyên trạng thái, chỉ cần bổ sung hai ô này ở lần gửi duyệt sau.

Admin đặt biên tối thiểu ở **Cài đặt → Ngưỡng biên lợi nhuận báo giá** (0 đến 100, tối đa một chữ số thập phân). Để trống thì không chặn. Có ngưỡng mà biên thấp hơn thì báo giá không gửi duyệt được; thông báo ghi biên hiện tại và ngưỡng.

Đổi loại hoặc chi phí của báo giá đã duyệt tạo phiên bản mới ở trạng thái Nháp và phải duyệt lại, như khi đổi giá; tab **Phiên bản** giữ số cũ. Chi phí và biên lợi nhuận chỉ dành cho nội bộ: email gửi khách và file Excel báo giá không có hai số này.

**Phương thức Suất đầu tư**

1. Tạo báo giá theo phương thức **Suất đầu tư**, nhập diện tích, chọn bảng đơn giá đang áp dụng và một ngày nằm trong phiên bản đã duyệt.
2. Hệ thống tự tính tổng đơn giá trên m². Chỉ bảng loại Suất đầu tư dùng được cho phương thức này.
3. Muốn ghi đè giá phải có quyền và nhập lý do bằng tiếng Việt; lý do hiện trong các phiên bản và file Excel.

Nếu chưa có bảng đơn giá nào đang áp dụng, form hiển thị ba bước thiết lập và liên kết tới **Báo giá → Đơn giá → Suất đầu tư**. Nút quay lại mở đúng báo giá đang làm. Người thiếu quyền được hướng dẫn liên hệ QS hoặc trưởng phòng kinh doanh.

**Lập bảng Suất đầu tư** từ **Báo giá → Đơn giá → Suất đầu tư**.

1. Tạo phiên bản Nháp.
2. **Tải biểu mẫu Excel**, điền sheet **Entry**, giữ tên và thứ tự cột: mã/tên vật tư, đơn vị, định mức/m², đơn giá, % hao hụt. File có sẵn định dạng số, công thức thành tiền và sheet hướng dẫn; không cần xóa ví dụ hay đổi sang CSV.
3. Nhập lại chính file `.xlsx` đó vào phiên bản Nháp. Nhập theo kiểu tất cả hoặc không: lỗi một dòng thì không dòng nào được lưu. CSV UTF-8 vẫn dùng được.
4. Thành tiền = định mức/m² × đơn giá × (1 + % hao hụt / 100).
5. Trong phiên bản Nháp có thể thêm, sửa, xóa từng dòng; tổng tự tính lại.
6. Duyệt phiên bản. Các phiên bản đã duyệt không được chồng thời gian hiệu lực. Phiên bản Đã duyệt, Từ chối, Ngừng áp dụng chỉ xem.
7. **Xuất Excel** trên bảng dòng của phiên bản đang xem tải các dòng định mức và đơn giá (mã, tên, đơn vị, định mức/m², đơn giá, % hao hụt, thành tiền/m²) ở mọi trạng thái.

Bảng đơn giá cũ (chưa cấu hình trường) có thể chọn nhiều bảng để xóa vĩnh viễn, mất mọi phiên bản và dòng. Bảng đã được báo giá dùng thì không xóa được; bảng không xóa được vẫn được chọn và có lý do kèm theo.

**Phương thức BOQ.** Báo giá BOQ lấy dòng và tạm tính từ BOQ dự án (Cung ứng upload, trưởng nhóm duyệt, xem 3.0.2).

1. Trong khung **BOQ dự án** của báo giá, xem phiên bản đã duyệt mới nhất (dự thầu hoặc hợp đồng), số dòng và tổng trước VAT.
2. Chọn **Áp dụng BOQ này**; lưu sẽ chép mọi dòng. Nếu BOQ là **Mẫu BOQ khác** (chỉ có file, không có dòng), màn hình hiện ô **Tổng giá trị báo giá theo file BOQ**: mở file BOQ, nhập tổng trước chiết khấu và VAT (ví dụ 1,250,000,000) rồi lưu. Báo giá có một dòng mang tên file BOQ; chiết khấu và VAT tính trên số này.
3. Chiết khấu, VAT và hạn hiệu lực nhập trên báo giá.

- Không thêm, sửa hay gõ dòng trên báo giá. Muốn đổi khối lượng hoặc giá, QS upload phiên bản BOQ mới; sau khi duyệt, Kinh doanh áp dụng lại. Nếu báo giá đã duyệt hoặc đã gửi, việc này tạo phiên bản báo giá mới.
- Không gửi duyệt được khi dự án có BOQ đã duyệt mới hơn bản báo giá đang dùng; khung BOQ hiện cảnh báo.
- Dự án chưa có BOQ đã duyệt: khung hiện liên kết tới trang dự án.
- Báo giá cũ lập từ bảng đơn giá hoặc dòng gõ tay vẫn xem được, nhưng phải áp dụng BOQ dự án trước khi lưu hoặc gửi duyệt lại.

**Báo giá → Đơn giá → BOQ** là thư viện chỉ đọc các mẫu BOQ theo định dạng của khách. Người có quyền xem đơn giá có thể mở từng mẫu và chọn sheet để xem nhóm, hạng mục và dòng tổng. **Tải mẫu Excel** tải tệp của mẫu đang chọn.

**Gửi khách.** Chọn **Gửi khách**, kiểm tra hoặc nhập email khách, xem tiêu đề và nội dung, rồi gửi. Email có dòng giá, tổng tiền và đính kèm file Excel báo giá. Sửa tiêu đề/nội dung cần quyền quản lý báo giá; gửi cần quyền gửi báo giá. Báo giá còn hiệu lực đến hết ngày ghi ở **Hạn hiệu lực** (24:00 theo múi giờ cài đặt); từ ngày hôm sau, báo giá chưa được khách duyệt không gửi khách và không gắn vào hợp đồng được.

Trên trang chi tiết, người có quyền **Duyệt báo giá** chọn **Gia hạn hiệu lực** khi báo giá ở trạng thái **Đã duyệt**, **Đã gửi khách** hoặc **Hết hạn**. Hạn mới phải muộn hơn hạn hiện tại và sớm nhất là ngày mai theo múi giờ cài đặt; muốn rút ngắn hạn thì sửa báo giá và duyệt lại phiên bản mới. Thêm ghi chú nếu cần rồi bấm **Gia hạn hiệu lực**. Báo giá quá hạn thường vẫn giữ trạng thái **Đã duyệt** hoặc **Đã gửi khách** kèm nhãn **Hết hạn**; gia hạn làm mất nhãn đó, còn báo giá có trạng thái **Hết hạn** trở về **Đã duyệt**. Lịch sử ghi hạn cũ, hạn mới và ghi chú. Email đã gửi khách vẫn ghi hạn cũ, nên Kinh doanh báo hạn mới cho khách.

Báo giá không xóa thẳng được: xem [Lưu trữ hồ sơ Kinh doanh](#319-lưu-trữ-hồ-sơ-kinh-doanh).

#### 3.1.5 Đấu thầu

**Tạo gói thầu.** Chọn **Tên khách hàng** và nhập **Tên gói thầu**. Có thể chọn Dự án, nhập ngày nhận hồ sơ mời thầu (HSMT), ngày mở thầu, hạn nộp và ghi chú. Bổ sung Dự án và hạn nộp trước khi gửi duyệt Cổng 2. Vào tab **Thông tin** để xem và tải tệp HSMT, chọn người phụ trách hoặc đổi số ngày nhắc hạn. Nếu chưa có người phụ trách, hệ thống nhắc người tạo khi có hạn nộp. Dữ liệu thư mời từ gói cũ vẫn đọc được.

| Trạng thái | Ý nghĩa |
|---|---|
| Đang chuẩn bị | Đang làm hồ sơ |
| Đã nộp | Đã nộp hồ sơ; chờ kết quả |
| Trúng / Trượt | Kết quả; chỉ ghi được từ Đã nộp |
| Đã huỷ | Ngừng |

**Các bước đấu thầu.** Đầu trang chi tiết gói thầu hiện 6 bước: Nhận thông tin → Lập kế hoạch đấu thầu → Triển khai lập hồ sơ thầu → Đánh giá hồ sơ thầu → Nộp thầu → Kết quả đấu thầu. Xong một trong 4 bước đầu, người có quyền quản lý đấu thầu chọn một người duyệt có quyền cấu hình cho bước đó (xem **Luồng duyệt** "Gói thầu – duyệt chuyển bước") rồi bấm **Gửi duyệt chuyển bước**. Người duyệt phải khác người gửi và người phụ trách gói thầu, và có quyền xem gói thầu. Người duyệt nhận thông báo; **Duyệt** thì gói thầu tự chuyển sang bước kế tiếp và người phụ trách được báo, **Trả lại** bắt buộc ghi lý do và gói thầu giữ nguyên bước. Tới bước Nộp thầu, gói thầu còn phải qua **Cổng 2**: người phụ trách chọn một Trưởng bộ phận Kinh doanh kiểm tra, rồi chọn một thành viên Ban giám đốc phê duyệt (luồng **Nộp hồ sơ dự thầu** ở Cấu hình, Luồng duyệt). Chỉ gửi duyệt Cổng 2 được khi hồ sơ đã đủ các điều kiện nộp khác. Một trong hai người trả lại thì ghi lý do và Cổng 2 quay về bước kiểm tra. Qua Cổng 2 mới nộp được hồ sơ; nộp xong gói thầu sang Kết quả đấu thầu và không còn cảnh báo sát hạn hay quá hạn nộp. Trúng thầu thì khung này có nút tạo hợp đồng. Gói thầu có trước khi có các bước được xếp: đã nộp/có kết quả → Kết quả đấu thầu; đã đủ điều kiện nộp → Nộp thầu; còn lại → Triển khai lập hồ sơ thầu.

**Việc tiếp theo.** Dưới sáu bước, màn hình chỉ tới phần còn chờ, như hoàn thiện hồ sơ bắt buộc, duyệt dự toán hoặc hoàn tất Cổng 2. Lập từng dòng hồ sơ trong **Kế hoạch đấu thầu** và theo dõi nhóm đã giao trong **Phân công phòng ban**.

**Checklist hồ sơ thầu**

- Đầu tab có dòng tóm tắt **Còn N hồ sơ bắt buộc chưa xong** và hai nút lọc **Tất cả** và **Còn thiếu**; lọc Còn thiếu chỉ ẩn bớt dòng, không đổi thứ tự.
- Mặc định có 7 dòng chuẩn; bản vẽ dự thầu là tùy chọn. Có thể thêm dòng riêng cho gói thầu, đặt dòng nào bắt buộc theo thư mời, hoặc đánh dấu dòng tùy chọn **Không áp dụng** kèm lý do. Chỉ xóa được dòng riêng còn trống; dòng chuẩn giữ lại để đối chiếu.
- Chọn phần kế hoạch cho dòng mới. Người quản lý giao việc cho người đang hoạt động có quyền xem gói và cập nhật tiến độ. Có thể đặt hạn nội bộ, ghi chú và tải tệp cho từng dòng. Người được giao có thể cập nhật việc của mình và tải tệp.
- Dòng **Hồ sơ năng lực** phải chọn tài liệu có sẵn trong thư viện **Hồ sơ năng lực** dùng chung. Dòng riêng của dự án (BOQ, biện pháp thi công, bản vẽ dự thầu) thì tải tệp trực tiếp.
- Khi tạo hồ sơ năng lực, tải nhanh hoặc thay tệp, hệ thống kiểm tra giới hạn hiện hành cho từng tệp. Quản trị viên đặt mức từ 1 đến 100 MB trong **Cài đặt**. Nếu tệp quá lớn, hãy nén hoặc tách tệp rồi thử lại sau khi giảm dung lượng, hoặc nhờ quản trị viên tăng giới hạn.
- Dòng tùy chọn có thể hoàn thành khi chưa có tệp. Dòng bắt buộc cần tệp và xác nhận của người khác người hoàn thành và người tải tệp hiện tại. Thay tệp đưa dòng đã xác nhận về **Hoàn thành** và giữ ngày hoàn thành cùng tệp cũ.
- Khung **Mức độ sẵn sàng** liệt kê từng điều kiện còn chặn và cách xử lý.

**Giao việc cho phòng ban.** Khi gói đang chuẩn bị và có dự án, người có quyền có thể giao từng nhóm công việc. Nhóm đã giao phải hoàn thành trước khi nộp. Gói chưa giao nhóm nào vẫn qua điều kiện này. Mốc kế hoạch sẵn sàng còn theo dõi người làm và hạn của từng dòng bắt buộc.

Từ khi gửi bước đầu của Cổng 2, dòng bắt buộc bị khóa cả khi chờ bước tiếp theo. Nếu sửa dòng bắt buộc sau duyệt và trước nộp, hệ thống hỏi xác nhận và đưa Cổng 2 về bước kiểm tra. Dòng tùy chọn còn dở hiện cảnh báo khi nộp.

**Hỏi giá NCC / thầu phụ.** Cuối tab Kế hoạch có danh sách RFQ lập cho gói thầu. Người có quyền xem gói thầu và RFQ bấm **Tạo RFQ cho gói thầu** để mở trang RFQ đã chọn dự án và gói thầu. Cung ứng (không cần quyền xem gói thầu) chọn **Gói thầu nguồn** ngay trong form RFQ: danh sách gồm các gói thầu đang chuẩn bị của dự án. RFQ vẫn cần BOQ dự án đã duyệt, và chỉ gắn được với gói thầu cùng dự án đang chuẩn bị. Xoá gói thầu không xoá RFQ, chỉ bỏ liên kết.

**Dự toán dự thầu.** Tab có mẫu CSV UTF-8: mã hạng mục, mô tả, đơn vị, khối lượng, đơn giá nội bộ, đơn giá dự thầu, VAT, ghi chú. Mỗi lần nhập hợp lệ tạo một phiên bản Nháp, tính tạm tính chi phí, tạm tính dự thầu, VAT và tổng giá dự thầu. Gửi duyệt; người có quyền duyệt hoặc từ chối kèm lý do.

**Nộp thầu (Đang chuẩn bị → Đã nộp)** cần đủ:

1. Có hạn nộp. Mọi nhóm Kế hoạch đấu thầu đã giao và chưa hủy đều đã **Hoàn thành**.
2. Có ít nhất một dòng bắt buộc. Mọi dòng bắt buộc đều có tệp hợp lệ và đã xác nhận.
3. Có dự toán đã duyệt, với biên lợi nhuận dự kiến (tổng giá dự thầu trừ tổng chi phí, chia tổng giá dự thầu) không thấp hơn ngưỡng ở Cấu hình; ngưỡng này dùng chung với báo giá và để trống thì không chặn.
4. Gói thầu thuộc một Dự án và có **Tài chính rà soát hồ sơ thầu** đã duyệt.
5. Người nộp có quyền nộp thầu riêng (ghi kết quả Trúng/Trượt là quyền khác).
6. Gói thầu đã được duyệt tới bước Nộp thầu và đã qua **Cổng 2**: Trưởng bộ phận Kinh doanh kiểm tra, rồi Ban giám đốc phê duyệt (xem **Các bước đấu thầu**). Gói thầu đang ở bước Nộp thầu từ trước cũng phải qua Cổng 2.

Khi nộp, ghi kênh nộp và số biên nhận (nếu có). Hệ thống lưu một bản chụp không sửa được gồm đúng các phiên bản bằng chứng, dự toán, kế hoạch, rà soát Tài chính, người nộp và thời điểm. Nếu bên mời thầu yêu cầu bổ sung, thêm phiên bản bằng chứng mới và tạo lần nộp bổ sung; các bản chụp và thời điểm nộp đầu không đổi. Sau Trúng, Trượt hoặc Đã huỷ, checklist bị khóa.

**Ghi Trúng thầu.** Chọn **Tạo cơ hội từ gói thầu này** (mặc định) hoặc một Cơ hội đang mở của cùng khách hàng và dự án. Cả hai cách đưa Cơ hội về **Thương thảo**. Cơ hội tạo mới mang tên gói thầu, giá trị bằng dự toán đã duyệt mới nhất và dùng dự án của gói thầu. Khung kết quả có liên kết tới Cơ hội và nút tiếp tục thương thảo và tạo hợp đồng; tạo hợp đồng vẫn là thao tác riêng sau thương thảo.

Mã gói thầu `TD-YYYY-NNNN` tiếp nối mã lớn nhất đang dùng, tính cả gói thầu đã lưu trữ, nên lưu trữ hay xóa gói thầu không ảnh hưởng việc tạo mới.

**Tỷ lệ trúng thầu.** Trang Đấu thầu có hai tab, **Danh sách gói thầu** và **Tỷ lệ trúng thầu**. Tab tỷ lệ tính số gói trúng chia cho số gói nộp lần đầu trong kỳ. Chọn khoảng ngày nộp (theo múi giờ công ty, tính cả hai đầu), Khách hàng, Người lập, rồi **Áp dụng**; mặc định là năm hiện tại. Lần nộp bổ sung chỉ tính một lần; gói chờ kết quả hoặc hủy sau khi nộp vẫn nằm trong mẫu số. Ví dụ 3 trúng / 10 nộp = 30%, dù 5 gói còn chờ kết quả. Kỳ không có gói nộp hiện trạng thái trống, khác với 0%.

- **Xem các gói được tính** chuyển sang tab danh sách và lọc theo kỳ. **Bỏ lọc đối chiếu** bỏ lọc kỳ và người lập. **Làm mới** tải lại báo cáo đã áp dụng.
- Kết quả dùng kết quả hiện tại, nên kỳ cũ có thể thay đổi khi có kết quả mới.
- Thông báo màu vàng cho biết các gói thiếu bằng chứng nộp lần đầu; các gói này bị loại đến khi được xác minh.

#### 3.1.6 Khảo sát

Danh sách, chi tiết, tệp PDF và bản xuất hiện tên dự án và tên khách hàng của phiếu. Ai xem được phiếu đều thấy hai tên. Tên khách hàng là đường dẫn khi bạn mở được hồ sơ khách đó.

Ghi khảo sát gắn với Cơ hội hoặc Dự án: chụp ảnh, quay video ngay trong ứng dụng, tải tệp, ghi chú kỹ thuật, thời điểm và tọa độ. Ghi nhận **Đã khảo sát** cần ít nhất một ảnh hoặc video hiện trường trên phiếu (tệp PDF không đủ); ảnh hoặc video cuối cùng của phiếu đã khảo sát không xóa được, hãy mở lại phiếu trước. Khi Cổng 1 của Cơ hội đã duyệt, phiếu đã khảo sát không mở lại và không đổi sang Cơ hội khác được. Tab **Điều kiện** ghi lộ giới, cao độ, tình trạng hạ tầng bằng form hoặc nhập file (tất cả hoặc không). Mỗi điều kiện hiện thành một thẻ gọn ghi tên, tình trạng và giá trị; bấm vào thẻ để xem mô tả và ghi chú, bấm nút bút chì để sửa thẻ đó (có Lưu, Hủy và Xoá), và **Thêm điều kiện** mở một thẻ trống. Bề rộng lối vào và Cao độ nền luôn có trên phiếu: lưu một điều kiện khác thì hai dòng này tự thêm ở trạng thái Chưa biết để bạn điền sau. Bấm **Tải mẫu Excel**: mẫu có sáu cột (Điều kiện, Tình trạng, Giá trị, Đơn vị, Mô tả, Ghi chú) và sẵn các dòng cần ghi; Điều kiện, Tình trạng và Đơn vị chọn từ danh sách, danh sách hạ tầng theo cấu hình của quản trị. Điền xong bấm **Nhập từ Excel**, các điều kiện đang có của khảo sát được thay bằng nội dung tệp. Lỗi được chỉ rõ dòng và cột của tệp Excel. File CSV UTF-8 vẫn nhập được. Bề rộng lối vào và cao độ nền tính bằng mét. File PDF khảo sát gồm mọi điều kiện đã ghi.

- Quyền: có quyền xem khảo sát và quyền quản lý khảo sát riêng. Mặc định Kinh doanh có cả hai, PM chỉ xem.
- Chọn **Người phụ trách khảo sát**, **Người đi cùng** (gõ tên để tìm) và **Giờ khảo sát**. Người được thêm vào phiếu nhận thông báo kèm ngày giờ; khi đổi ngày hoặc giờ, mọi người đã có trên phiếu nhận thông báo lịch mới (người sửa phiếu không tự nhận). Sửa ghi chú hay địa điểm không gửi thông báo đổi lịch.
- Tệp tải lên sau khảo sát: ảnh JPG, JPEG, PNG, HEIC; video MP4, MOV; tài liệu PDF, Word (DOC, DOCX), Excel (XLS, XLSX); bản vẽ DWG, RVT; tối đa 100 MiB mỗi tệp. Hệ thống kiểm nội dung tệp đúng với đuôi tệp.
- Mỗi khảo sát thuộc một Dự án; Cơ hội, Dự án và Khách hàng phải khớp nhau. Tệp lưu ở thư mục `01_CoHoi_BaoGia/01_KhaoSat` của dự án. Đổi dự án thì tệp được chuyển sang dự án mới.
- Trạng thái đồng bộ Drive hiển thị trên từng tệp (xem [3.7](#37-tài-liệu-dự-án-và-google-drive)).
- Khảo sát không xóa thẳng được: xem [Lưu trữ hồ sơ Kinh doanh](#319-lưu-trữ-hồ-sơ-kinh-doanh).

#### 3.1.7 Hợp đồng

Mở **CRM → Hợp đồng** để tạo, sửa, chuyển trạng thái, thêm tài liệu và phụ lục hoặc xóa hợp đồng. Trong Tài chính, **Theo dõi phải thu** lọc hợp đồng đầu ra với khách hàng, còn **Theo dõi phải trả** lọc hợp đồng đầu vào với nhà cung cấp hoặc thầu phụ.

**Tạo hợp đồng**

1. Chọn **Tạo hợp đồng** từ Cơ hội, từ báo giá đã duyệt hoặc từ danh sách hợp đồng.
2. Số hợp đồng được đề xuất theo dạng `HD-YYYY-NNNN`. Có thể sửa theo quy ước bên ngoài (duy nhất, tối đa 40 ký tự). Nếu giữ số đề xuất, số chính thức được cấp khi lưu nên có thể nhảy nếu có người vừa tạo hợp đồng khác.
3. Chọn Dự án của cùng khách hàng. Hợp đồng tạo từ Cơ hội hoặc báo giá dùng dự án của nguồn. Khách chỉ có một dự án thì hệ thống tự chọn; không có hoặc có nhiều dự án thì phải chọn. Chưa có dự án phù hợp thì chọn **Tạo dự án mới** dưới ô dự án (cần quyền quản lý dự án). Chọn xong, form hiện **Thông tin công trình** mới nhất của dự án (địa chỉ, loại hình Xây mới/Cải tạo, ngành nghề kinh doanh, diện tích; cần quyền xem Dự án), không phải nhập lại. Còn thiếu gì thì bấm **Bổ sung ở trang Dự án**: trang Dự án mở ở tab mới, bản nháp hợp đồng vẫn giữ nguyên. Lĩnh vực đã bị tắt trong danh mục vẫn hiện đúng tên. Tab **Thông tin** của hợp đồng cũng hiện mục này.
   Loại hợp đồng có: Thiết kế, Thi công, Thiết kế và Thi công, Tư vấn, Xin phép, Thiết kế - Xin phép, Thi công - Xin phép, Thiết kế - Xin phép - Thi công, Cung ứng, Thầu phụ.
4. Hợp đồng khách hàng có 7 phạm vi: Thiết kế, Xin phép, Thi công và 4 tổ hợp của chúng.
5. Lưu. Mọi hợp đồng mới bắt đầu ở **Bản nháp**.

**Gắn báo giá.** Hợp đồng đầu ra có thể dùng báo giá cùng khách hàng, Cơ hội nếu có, và Dự án. Báo giá Tệp phải **Đã duyệt** và còn hạn. Suất đầu tư hoặc BOQ có thể ở **Đã duyệt**, **Đã gửi khách** còn hạn, hoặc **Đã chốt** từ hồ sơ cũ. Một báo giá chỉ dùng cho một hợp đồng chưa hủy. Hợp đồng đã có dùng **Gắn báo giá đã duyệt** ở mục Nguồn. Khi ký hợp đồng từ báo giá Tệp, cần bản scan đã ký và rà soát Tài chính đã duyệt đúng phiên bản báo giá.

**Trạng thái hợp đồng**

| Trạng thái | Chuyển bằng | Điều kiện |
|---|---|---|
| Bản nháp | — / **Chuyển về Nháp để sửa** | Trạng thái khi tạo; từ Đang xem xét hoặc Đã duyệt khi cần sửa (phải gửi xem xét lại) |
| Đang xem xét | **Gửi xem xét** | Hợp đồng đã phân loại. Chỉ đọc trong lúc xem xét |
| Đã duyệt | Người xem xét cuối bấm **Duyệt bước này** | Mọi bước xem xét đã duyệt. Chỉ đọc |
| Đã ký | **Đánh dấu Đã ký** | Cả hợp đồng bán ra và mua vào: chỉ từ Đã duyệt. Đã tải **Bản scan hợp đồng đã ký** ở tab **Tài liệu**; có ngày ký |
| Đang thực hiện | **Chuyển Đang thực hiện** | Có ngày ký và bản scan đã ký. Hồ sơ pháp lý không bắt buộc, gắn khi đã có ([3.3](#33-pháp-lý)) |
| Tạm dừng | **Tạm dừng** / **Tiếp tục thực hiện** | — |
| Đã quyết toán | **Ghi nhận quyết toán** | Từ Đang thực hiện. Đã tải **Biên bản quyết toán (HD-04)** ở tab **Tài liệu**; nhập ngày (từ ngày ký tới hôm nay) và giá trị quyết toán đã được BGĐ duyệt. Đợt thu quyết toán vẫn theo dõi tiếp |
| Đã thanh lý | **Ghi nhận thanh lý** | Từ Đã quyết toán. Đã tải **Biên bản thanh lý (HD-05)**; mọi đợt thanh toán đã Đã thanh toán; ngày không trước ngày quyết toán. Trạng thái cuối: không sửa, không huỷ được |
| Đã huỷ | **Huỷ hợp đồng** | — |

**Huỷ hợp đồng đã ký.** Người có quyền **Huỷ hợp đồng đã ký** (mặc định chỉ Admin) bấm **Huỷ hợp đồng** trên hợp đồng đã ký, đang thực hiện hoặc tạm dừng, rồi ghi lý do từ 10 ký tự. Dùng khi hợp đồng có sai sót. Hợp đồng sang Đã huỷ và lý do được ghi vào ghi chú. Cơ hội đã thắng chỉ dựa vào hợp đồng này quay về giai đoạn Đàm phán; nếu còn hợp đồng đã ký khác thì cơ hội giữ nguyên. Báo giá và khách hàng không đổi. BOQ hợp đồng của hợp đồng này (nếu có) quay về BOQ thầu đã duyệt, để hợp đồng được lập lại cho đúng có thể dùng lại. Mọi lần bấm **Huỷ hợp đồng** đều mở hộp thoại; với người không có quyền trên, lý do không bắt buộc, và hệ thống vẫn chặn khi đó là hợp đồng đã ký cuối cùng của cơ hội đã thắng.

**Khi hợp đồng bán ra được ký.** **Đánh dấu Đã ký** mở hộp xác nhận liệt kê các bản ghi sẽ đổi. Sau khi xác nhận, các thay đổi sau lưu cùng lúc với hợp đồng; một bước lỗi thì hợp đồng cũng chưa chuyển trạng thái:

- **Cơ hội liên kết, đang mở** (cùng khách hàng): chuyển sang **Ký hợp đồng** từ bất kỳ giai đoạn nào, xác suất 100%, **Chốt lúc** là ngày ký của hợp đồng, có dòng trong lịch sử cơ hội và người phụ trách được báo. Cơ hội đã ở Ký hợp đồng giữ nguyên; nếu chưa có báo giá thắng thì gắn báo giá của hợp đồng. Cơ hội Thua giữ nguyên.
- **Báo giá của hợp đồng** chuyển sang **Đã chốt**. Nếu có Cơ hội, hệ thống ghi báo giá thắng cho Cơ hội đó.
- **Khách hàng** Tiềm năng hoặc Đang giao dịch: chuyển sang **Đã ký**. Khách đang Ngưng giữ nguyên.

Hợp đồng không có Cơ hội hoặc báo giá vẫn ký được, chỉ khách hàng đổi trạng thái. Ký hợp đồng thứ hai của cùng Cơ hội không đổi ngày chốt và báo giá thắng. Hợp đồng mua vào không đổi dữ liệu CRM. Vì Cơ hội đã ở Ký hợp đồng ngay khi ký, hệ thống không cho hủy hợp đồng hợp lệ cuối cùng của Cơ hội đó ([3.1.3](#313-cơ-hội)); hộp xác nhận nói rõ điều này. Hợp đồng tạo từ Cơ hội lấy người phụ trách của Cơ hội; người có quyền đổi người phụ trách vẫn chọn người khác được.

**Mức trần BOQ của hợp đồng mua vào.** Hợp đồng Cung ứng hoặc Thầu phụ của dự án có khối **Mức trần BOQ** trên trang hợp đồng. Khối này nêu từng dòng có đơn giá cao hơn đơn giá ngân sách của BOQ hợp đồng, hoặc có khối lượng cộng với khối lượng đã ghi ở các hợp đồng khác của dự án lớn hơn khối lượng BOQ. Hợp đồng Nháp được tính, hợp đồng đã hủy thì không, nên hãy hủy hợp đồng Nháp bỏ dở để giải phóng khối lượng. Đơn giá so trước VAT; BOQ tính bằng USD được đổi sang VND theo tỷ giá quản trị viên đặt. Hạng mục bị VO bỏ khỏi BOQ hiện hành không còn khối lượng để mua. Quản trị viên chọn chế độ ở **Cài đặt → Giới hạn và duyệt**: **Cảnh báo** (mặc định) vẫn cho gửi duyệt, còn **Chặn** không cho gửi duyệt hay trao thầu RFQ khi còn dòng vượt. Lúc gửi duyệt hệ thống ghi lại kết quả, người duyệt thấy đúng bản đó. Hợp đồng không có dòng hạng mục thì không có khối này.

**Xem xét nội bộ.** Hợp đồng bán ra phải qua xem xét và được duyệt trước khi ký, theo ma trận phê duyệt của NICON (Lập: Kinh doanh; Kiểm tra: Pháp lý + Kế toán; Phê duyệt: Trưởng bộ phận Kinh doanh → Giám đốc). Khách hàng là công ty cần đủ mã số thuế và người đại diện theo pháp luật ngay khi **Gửi xem xét**, nếu thiếu hệ thống báo và chỉ cho gửi sau khi bổ sung. Khi hợp đồng được ký, Cơ hội đang ghi 0 ₫ tự lấy giá trị hợp đồng; giá trị đã nhập tay được giữ. Hợp đồng bán ra ở Bản nháp không có nút **Đánh dấu Đã ký**. Luồng **Ký hợp đồng** tạo sẵn có ba bước: bước 1 "Pháp chế hoặc Kế toán soát xét" (vai trò Phụ trách pháp lý và Kế toán; người gửi chọn một người trong hai vai trò, người đó duyệt xong là sang bước sau), bước 2 Trưởng bộ phận Kinh doanh, bước 3 Ban Giám đốc ký. Cách này khác ma trận cũ (Pháp chế và Kế toán cùng duyệt) do chủ sản phẩm đổi ngày 18/12/2026. Quản trị viên đổi vai trò của từng bước ở **Cấu hình → Luồng duyệt**. Hợp đồng mua vào cũng phải được duyệt trước khi ký, theo hạn mức A của Cung ứng: Trưởng bộ phận Cung ứng kiểm tra, rồi PM nếu giá trị không vượt hạn mức, Ban Giám đốc nếu vượt (hạn mức để trống thì Ban Giám đốc duyệt mọi hợp đồng; giá trị ngoại tệ đổi sang VND theo tỷ giá đã cấu hình). Quản trị viên sửa hai chuỗi này ở **Cấu hình → Luồng duyệt**, hai mục *Hợp đồng mua vào* (một cho mức trong hạn mức Cung ứng, một cho mức vượt hạn mức). Khung **Quy trình hợp đồng** trên trang chi tiết hiện các bước Nháp → Đang xem xét → Đã duyệt → Đã ký → Đang thực hiện → Đã quyết toán → Đã thanh lý và việc cần làm tiếp. Bấm **Gửi xem xét**, tag người review nội bộ (không bắt buộc, xem xét trước và lần lượt) và chọn người duyệt cho từng bước của luồng **Ký hợp đồng** trong **Cấu hình → Luồng duyệt**. Mỗi người chỉ ở một bước; người gửi và người phụ trách hợp đồng không duyệt. Người đến lượt nhận thông báo, mở hợp đồng và bấm **Duyệt bước này** (hợp đồng tự chuyển sang người kế tiếp, bước cuối thì sang **Đã duyệt** và báo người gửi) hoặc **Trả lại** kèm lý do bắt buộc (hợp đồng về Nháp, người gửi nhận lý do). Người khác bấm trước lượt bị từ chối. Người gửi có thể **Chuyển về Nháp để sửa** bất cứ lúc nào; khi đó chuỗi xem xét bị hủy.

- Bản scan phải có loại tài liệu là bản scan hợp đồng đã ký và thuộc đúng hợp đồng này; tài liệu hỗ trợ không thay được. Thiếu bản scan thì ứng dụng mở tab Tài liệu và hợp đồng giữ Bản nháp. Hợp đồng đã ký trước đây mà chưa có bản scan vẫn giữ trạng thái; hãy bổ sung trước khi triển khai.
- Ngày phải theo thứ tự ký → bắt đầu → kết thúc. Sửa thông tin chung không bỏ qua được các kiểm tra trạng thái.
- Tệp hợp đồng và phụ lục có giới hạn dung lượng ở **Cài đặt → Tệp hợp đồng** (mặc định 100 MB, quản trị viên nâng được tới 5 GB).
- Quyết toán và thanh lý ghi nhận kết quả đã được duyệt ngoài hệ thống (QS lập, Kế toán xác nhận, BGĐ duyệt theo QT-06); hộp thoại liệt kê điều kiện còn thiếu kèm nút mở tab cần bổ sung. Biên bản quyết toán/thanh lý duy nhất của hợp đồng đã ở trạng thái đó không xóa được; tải bản thay thế trước. Hợp đồng trước đây ở trạng thái Hoàn thành được chuyển thành Đã quyết toán, chưa có ngày và giá trị quyết toán.
- Tab lịch sử hợp đồng nằm sau các tab làm việc.

**Lưu trữ phụ lục hợp đồng.** Mở tab **Phụ lục**, bấm **Lưu trữ phụ lục** và nhập lý do từ 3 đến 500 ký tự. Để lưu trữ nhiều phụ lục, chọn các dòng rồi bấm **Lưu trữ mục đã chọn** và nhập một lý do chung. Phụ lục đã gửi duyệt hoặc đã duyệt cần người có thêm quyền duyệt thực hiện. Nếu một phiếu phát sinh, đợt QS hoặc phiên bản BOQ đang dùng phụ lục, thông báo nêu hồ sơ liên quan.

Dòng **Đã lưu trữ** có nền xám, lý do và hạn khôi phục. Bấm **Khôi phục phụ lục** trước hạn để lấy lại trạng thái, người duyệt, ngày duyệt và các tệp. Phụ lục đã gửi duyệt trở lại **Chờ tôi duyệt** sau khi khôi phục. Hệ thống lấy số ngày khôi phục từ **Cài đặt chung** ở lần lưu trữ, mặc định 30 ngày. Phụ lục hết hạn vẫn nằm trong lưu trữ.

Khi lưu trữ phụ lục đã duyệt, giá trị hợp đồng, báo cáo, sổ theo dõi và các mức trần liên quan bỏ khoản điều chỉnh của phụ lục. Khôi phục tính lại khoản điều chỉnh đúng một lần. Khoản đã chi giữ nguyên. Khi duyệt hoặc ghi đã chi cho đề nghị còn lại, hệ thống dùng mức trần hiện tại.

Người có quyền **Xóa vĩnh viễn phụ lục hợp đồng** mở dòng đã lưu trữ, xem ảnh hưởng và nhập đúng số hợp đồng kèm số phụ lục hiển thị trong hộp thoại. Mặc định quản trị viên và quản trị viên cấp cao có quyền này. Tệp của phụ lục trên máy chủ bị xóa, trừ tệp mà hồ sơ khác còn dùng. Bản đã đồng bộ lên Drive làm theo công tắc **Xóa trên web → xóa trên Drive**, như hồ sơ thiết kế: bật thì chuyển vào thùng rác Drive, tắt (mặc định) thì giữ lại.

**Đợt thanh toán.** Lập các đợt tạm ứng, theo giai đoạn, quyết toán. Với hợp đồng với khách, mỗi đợt có thể chọn **Mở khi khách nghiệm thu (BB-02)** một giai đoạn thiết kế (mỗi giai đoạn tối đa một đợt); lịch hiện "Chờ khách nghiệm thu …" hoặc "Đã mở theo BB-02 …". Đợt đã mở không đổi giai đoạn được. Đổi trạng thái đợt và kế toán phụ trách bằng thao tác trên đợt; sửa lịch vẫn giữ đợt và lịch sử. Đợt đã xử lý hoặc đã có đề nghị thanh toán không xóa được. Khi đợt thu của hợp đồng đầu ra chưa thu tới hạn, người phụ trách hợp đồng và kế toán được giao nhận một thông báo; đổi hạn thì có nhắc mới.

**Tiến độ thực hiện hợp đồng** (tab **Tiến độ**, ngay sau tab Thông tin) có ba phần riêng, không gộp thành một % hoàn thành:

- **Công việc**: nhóm công việc và công việc gắn trực tiếp, trong phạm vi bạn được xem. Hoàn thành và đã xác nhận đếm riêng; nhóm đã hủy không tính.
- **Nghiệm thu / QS**: hồ sơ QS theo chiều của hợp đồng, gồm lịch sử, chờ CM duyệt, đã duyệt hiệu lực. Bản bị thay thế hoặc đảo không tính.
- **Thanh toán**: trạng thái lịch và đợt theo giá trị hợp đồng gốc, không phải tiền thực thu/chi. **Xem lịch thanh toán** mở tab thanh toán.

Phần xem trước hiện tối đa 10 nguồn gần nhất; tổng tính mọi bản ghi bạn xem được. Nguồn bị giới hạn quyền hiển thị thông báo thay vì số 0. Dùng **Làm mới** hoặc **Thử lại** khi lỗi.

**Lead nguồn** (hợp đồng đầu ra) hiển thị các Lead đã chuyển thành Cơ hội nguồn, ngày chuyển theo múi giờ công ty, chỉ trong phạm vi bạn được xem Lead. Hợp đồng tạo thẳng không có Cơ hội thì không truy được nguồn; hệ thống không đoán Lead từ khách hàng hay dự án.

**Chăm sóc khách hàng** (hợp đồng đầu ra, tab **Chăm sóc khách hàng**)

- Ghi cuộc gọi, email, cuộc họp, ghi chú (1–4,000 ký tự). Cần quyền quản lý hợp đồng và là người phụ trách hoặc quản lý CRM. Mới nhất ở trên. Lưu lỗi thì nội dung được giữ.
- Ghi chú này tách khỏi Timeline và lịch sử khách hàng; không đổi điều khoản, không duyệt VO, không đánh dấu thanh toán. Tài chính đọc được trong phạm vi hợp đồng của mình.
- Sau ghi chú đầu tiên, hoặc sau khi email nhắc đầu tiên bắt đầu gửi (kể cả khi chưa rõ kết quả), không đổi được chiều Upstream/Downstream của hợp đồng.

**Email nhắc gia hạn / kết thúc tự động**

1. Trong tab Chăm sóc khách hàng, chọn Nhắc gia hạn hoặc Thông báo kết thúc, chọn ngày gửi (từ hôm nay, theo múi giờ công ty).
2. **Xem trước email**, chọn người liên hệ có email hợp lệ (người liên hệ chính được gợi ý trước).
3. Xác nhận để lên lịch.

Điều kiện: hợp đồng đầu ra, có ngày kết thúc, ở trạng thái Đã ký, Đang thực hiện hoặc Tạm dừng. Mỗi loại chỉ có một lịch chờ; muốn thay thì hủy lịch cũ trước. Hệ thống kiểm tra mỗi 5 phút. Email không tự gia hạn hay chấm dứt hợp đồng. Mẫu email sửa ở `/admin/email-templates`, áp dụng cho lịch mới. Nếu thông tin hợp đồng, ngày kết thúc, người nhận hoặc quyền thay đổi, phải xem trước lại. Gửi thành công qua SMTP thêm một mục Email vào lịch sử chăm sóc, nhưng không chứng minh khách đã nhận. Hệ thống không tự gửi lại; nếu không chắc đã gửi, hỏi quản trị mail trước khi lên lịch email khác. Mục kẹt ở Đang gửi sau sự cố cần kiểm tra vận hành. Màn hình liệt kê 100 lịch gần nhất.

**Tái ký / phát triển hợp đồng.** Trong tab Chăm sóc khách hàng của hợp đồng đầu ra đủ điều kiện:

- **Lập hợp đồng tiếp nối** khi đã thỏa thuận giá trị mới.
- **Theo dõi cơ hội tái ký / phát triển** khi cần thương thảo trong CRM.

Hợp đồng nguồn phải là hợp đồng đầu ra có ngày ký, ở Đã ký, Đang thực hiện, Tạm dừng, Đã quyết toán hoặc Đã thanh lý; không cần chờ hết hạn, và một hợp đồng có thể có nhiều lần tiếp nối. Chọn Tái ký hoặc Kinh doanh mới, nhập lý do (1–2,000 ký tự). Cơ hội tiếp nối bắt đầu ở Tiếp cận. Hợp đồng mới không chép ngày ký, thanh toán, VO, QS, tệp đã ký, email nhắc hay lịch sử chăm sóc của hợp đồng cũ, và không dùng lại ngầm báo giá cũ. Hợp đồng mới giữ khách hàng của hợp đồng nguồn. Nếu khách đã lưu trữ, khôi phục khách trước. Chọn dự án của khách đó hoặc tạo mới. Hợp đồng mới là Bản nháp riêng; hợp đồng nguồn không đổi. Nếu nguồn thay đổi trước khi lưu, dùng **Cập nhật hợp đồng nguồn** rồi lưu lại; dữ liệu đã nhập vẫn giữ. Cơ hội Thua không tạo được hợp đồng; khách quay lại thì tạo Cơ hội mới. Hợp đồng và Cơ hội tiếp nối không xóa vĩnh viễn được. Đổi điều khoản của hợp đồng đang có thì dùng phụ lục. Nếu Cơ hội đến từ gói thầu trúng, mục Nguồn của hợp đồng hiện mã và tên gói thầu.

**Giai đoạn và bộ lọc.** Danh sách và chi tiết hiện giai đoạn cạnh trạng thái. Chọn giai đoạn trên danh sách hoặc dùng mục **Đã hủy**. Mở bộ lọc để chọn trạng thái chi tiết. Hợp đồng đã quyết toán hiện **Hoàn thành và bảo hành** với hợp đồng đầu ra, **Hoàn thành** với hợp đồng đầu vào. Ngày hết bảo hành chỉ hiện trên hợp đồng đầu ra có thi công, đã quyết toán hoặc thanh lý, mà Cổng 6 của dự án đã nghiệm thu. Hợp đồng thi công đã quyết toán chưa qua cổng hiện **Chưa bắt đầu bảo hành**. Hợp đồng không thi công (thiết kế, xin phép, tư vấn, cung ứng) đã quyết toán hiện **Không áp dụng**.

**Tài liệu.** Người có quyền quản lý hợp đồng trong phạm vi được giao có thể chọn nhiều tệp ở mọi trạng thái. Mỗi lượt tải dùng chung một loại tệp, mặc định **Tài liệu bổ sung**. Nếu bạn bấm **Đánh dấu Đã ký** khi chưa có bản scan đã ký, tab **Tài liệu** mở với loại **Bản scan hợp đồng đã ký** được chọn sẵn. Chọn đúng loại cho bản scan đã ký, HD-04 hoặc HD-05. Hệ thống nhận PDF, DOC, DOCX, XLS, XLSX, PNG, JPG và JPEG theo dung lượng tối đa trong Cài đặt. Nếu một tệp lỗi, bấm **Thử lại** cạnh tên tệp. Danh sách phụ lục hiện trạng thái và mở đúng hồ sơ trong tab **Phụ lục**.

**Xuất và tổng hợp.** Danh sách còn lọc theo dự án, khách hàng, chiều, loại, khoảng ngày ký và khoảng giá trị. Có thể sắp theo số hợp đồng, ngày ký, ngày kết thúc, giá trị hoặc lần cập nhật cuối. **Xuất Excel** gồm mọi dòng khớp bộ lọc trên tất cả các trang. Bản xuất có ngày dạng dd/mm/yyyy và bốn cột thông tin công trình (địa chỉ, loại hình, ngành nghề, diện tích) nếu bạn được xem dự án. Trang Dự án hiện giá trị theo chiều hợp đồng, cộng phần điều chỉnh của phụ lục đã duyệt và bỏ hợp đồng đã hủy. Tiến độ thanh toán là số tiền đã thanh toán chia cho tổng tiền các đợt. Để mở hồ sơ từ trang Dự án, cần quyền xem hợp đồng.

**Kế toán** chỉnh lịch thu/chi, kế toán phụ trách, trạng thái đề nghị và ngày thu/chi thực tế. Không sửa được thông tin chính, trạng thái pháp lý, tài liệu, VO, trừ khi có thêm quyền CRM tương ứng.

#### 3.1.8 Tiến độ tổng dự án

Trong chi tiết Dự án, Kinh doanh lập tiến độ tổng dạng WBS các mốc có ngày (người giữ cả quyền quản lý dự án và quyền quản lý cơ hội CRM; ADMIN đổi người lập ở ma trận quyền).

1. Lưu tạo một phiên bản nháp.
2. Chọn người duyệt và gửi. Trước khi ký hợp đồng đầu ra, người duyệt phải có quyền **Duyệt tiến độ tổng thể trước hợp đồng** (mặc định là Trưởng bộ phận Kinh doanh và Admin). Sau khi ký, chỉ PM của dự án được duyệt.
3. Người duyệt **Duyệt và phát hành** hoặc trả lại kèm lý do. Phiên bản đã phát hành trước đó vẫn hiệu lực đến khi bản mới được duyệt.

- **Nhập từ MS Project.** Trong MS Project chọn **File → Save As → XML**, rồi trong phần chỉnh sửa tiến độ bấm **Nhập từ MS Project (.xml)** và chọn tệp đó (tối đa 10 MB, 500 công việc). Hệ thống lấy cấp công việc, mã WBS, tên, ngày bắt đầu/kết thúc, mốc, liên kết (FS, SS, FF, SF và số ngày lệch) và baseline; không lấy tài nguyên, chi phí. Các hạng mục đang soạn được thay bằng nội dung tệp và chưa có gì được lưu: kiểm tra lại, sửa nếu cần, rồi **Lưu thay đổi** và gửi duyệt như thường lệ. Mỗi lần nhập rồi lưu là một phiên bản; người duyệt phát hành thì phiên bản đó thành kế hoạch gốc. Tệp `.mpp` không đọc trực tiếp được, phải lưu thành XML trước.
- **Nhập từ Excel.** Không dùng MS Project thì bấm **Tải mẫu Excel tiến độ** (tiêu đề cột theo ngôn ngữ đang dùng), điền sheet đầu tiên từ dòng 3, mỗi dòng một hạng mục: Mã WBS, Hạng mục/công việc, WBS cha (để trống thì theo mã WBS, 1.2 thuộc 1), Bắt đầu và Kết thúc (ô ngày hoặc chữ dd/mm/yyyy; số trơn như 2026 bị báo sai, không bị hiểu thành ngày), Mốc (ghi x), Công việc trước (ví dụ `1.1 FS+2; 1.2 SS`), Baseline bắt đầu/kết thúc (cả hai hoặc không). Bấm **Nhập từ Excel (.xlsx)**. Dòng nào sai hệ thống báo theo số dòng, bằng ngôn ngữ đang dùng, và chưa có gì thay đổi; đúng hết thì các hạng mục đang soạn được thay như khi nhập XML, kiểm tra rồi lưu và gửi duyệt. Sheet Hướng dẫn trong tệp có giải thích và ví dụ.
- **Cảnh báo ngoài khung hợp đồng.** Nếu hạng mục bắt đầu trước ngày bắt đầu sớm nhất hoặc kết thúc sau ngày kết thúc muộn nhất của các hợp đồng đã ký (xem [3.0](#30-dự-án)), trang tiến độ hiện khung màu vàng liệt kê hạng mục và số ngày vượt. Người lập và người duyệt cùng thấy. Đây chỉ là cảnh báo: vẫn lưu, gửi duyệt và phát hành được. Dự án chưa có hợp đồng đã ký không có cảnh báo. Cảnh báo cập nhật sau khi bấm **Lưu thay đổi**.
- Khi thêm hạng mục, hệ thống gợi ý mã WBS theo thứ tự trong cây; người lập sửa được trước khi gửi duyệt. Mã bắt buộc, tối đa 80 ký tự, không trùng trong cùng phiên bản (không phân biệt hoa thường). Đổi mã không tạo hạng mục mới; lịch sử giữ mã cũ. Hệ thống gợi ý mã theo vị trí trong cây (ví dụ 1.2.3), người lập sửa được; mã tối đa 80 ký tự và không trùng trong một phiên bản. Mã nhập từ MS Project giữ nguyên.
- Sau khi phát hành, công việc phòng ban, công việc thiết kế và nhiệm vụ thi công chọn một mốc WBS. Ngày bắt đầu không được trước mốc. Nhiệm vụ thi công, đề xuất nguồn lực, hồ sơ QA/QC và đợt QS phải nằm trong ngày của mốc. Đầu việc phòng ban và công việc thiết kế được kết thúc sau mốc nếu có lý do (xem [Tiến độ con trong khung](#3181-tiến-độ-con-trong-khung)). Lịch phòng ban không tự đổi ngày khi tiến độ tổng đổi.
- Không phát hành được nếu mốc đang được công việc tham chiếu bị xóa. Nếu bản mới thu ngắn hoặc dời mốc làm công việc đang mở nằm ngoài khung, bản vẫn phát hành được: khối **công việc đang mở nằm ngoài khung** liệt kê chúng khi gửi duyệt và khi duyệt, và bản đã phát hành giữ danh sách ghi lại lúc đó.
- Khi phiên bản phát hành thay đổi, người thực hiện bị ảnh hưởng nhận thông báo kèm ngày mới; quản lý dự án và phòng ban rà lại ngày công việc. Email thay đổi có đủ phần chênh lệch WBS.
- **Tiến độ liên phòng.** Sau khi phát hành, thẻ **Tiến độ tổng thể** trong chi tiết Dự án so kế hoạch với thực tế: một dải số phía trên bảng, cột **Thực tế** trong bảng và phần tô trên thanh Gantt. Khi dự án chậm, bấm **Xem hạng mục chậm** để chỉ xem các hạng mục chậm; dùng nút **Tất cả / Chậm / Chưa liên kết** để lọc và **Danh sách / Gantt** để đổi kiểu xem. Trên điện thoại, danh sách mở sẵn và mỗi hạng mục hiện đủ kế hoạch, thực tế và độ lệch mà không phải kéo ngang. Kế hoạch là phần việc lẽ ra đã xong tới hôm nay, tính theo ngày của từng hạng mục lá. Thực tế là trung bình tiến độ công việc mà phòng ban, thiết kế và thi công đã liên kết vào hạng mục đó; công việc Hủy hoặc Vô hiệu không tính, công việc Xong tính 100%. Hạng mục chưa có công việc liên kết hiện **Chưa liên kết** và không vào tổng, nên phòng ban cần chọn hạng mục tiến độ tổng khi tạo công việc. Công việc gắn vào mốc hoặc hạng mục cha chưa được tính; hệ thống nhắc số lượng để chuyển sang hạng mục lá.
  - Bảng **Kế hoạch con** tóm tắt thiết kế, thi công và từng phòng ban có nhóm công việc: số việc đã liên kết, % thực tế, việc chưa được tính, việc quá hạn và việc chưa xong mà chưa liên kết. Bấm tên một kế hoạch để chỉ xem hạng mục có công việc của kế hoạch đó, bấm lần nữa hoặc **Xem tất cả kế hoạch** để bỏ lọc. Số tổng của Dự án không đổi khi lọc.
  - Chọn **Từ ngày** và **Đến ngày** để xem các hạng mục có ít nhất một ngày trong khoảng đã chọn. Số ngày tính cả hai đầu. Chọn tối đa 62 ngày để xem vạch từng ngày trên Gantt. Ngày và thời lượng trên từng dòng vẫn theo kế hoạch gốc.
  - Bấm mũi tên cạnh tên hạng mục để ẩn hoặc hiện cả nhánh. Với dự án nhiều hạng mục, chọn **Thu gọn tất cả** rồi mở riêng nhánh cần xem. Chọn **Mở rộng tất cả** để xem lại toàn bộ cây.
  - Chọn **Toàn màn hình** để xem rộng hơn. Bấm **Thu nhỏ** hoặc nhấn **Esc** để trở lại dự án. Các bộ lọc và dòng công việc đang mở được giữ nguyên.
  - Bấm số công việc ở hạng mục WBS để xem người phụ trách, trạng thái và % hoàn thành ngay bên dưới. Bấm lại để thu gọn hoặc chọn hạng mục khác. Bấm vào dòng công việc để mở chi tiết. Từ chi tiết thiết kế, chọn **Về tiến độ tổng thể** hoặc **Xem tất cả công việc thiết kế**.
  - Khung đỏ **Chậm** hiện khi tiến độ chậm hơn ngưỡng cảnh báo ADMIN đặt ở Cài đặt (cùng ngưỡng với đối chiếu tiến độ CM). Hệ thống chụp một lần mỗi ngày; khi dự án đang thực hiện vừa chuyển sang chậm, PM và người gửi duyệt bản phát hành nhận thông báo.
  - Dòng so với hạn hợp đồng cho biết tiến độ tổng kết thúc sớm hay trễ bao nhiêu ngày so với ngày kết thúc muộn nhất của các hợp đồng đã ký. Đây là chênh lệch ngày kế hoạch, không phải dự báo.
  - Ô **Khối lượng đã nghiệm thu** chỉ hiện cho người có quyền xem QS của dự án. Số này so khối lượng đã duyệt trong các đợt QS thu tiền với khối lượng hợp đồng hiện hành (BOQ hợp đồng cộng phát sinh đã duyệt), khớp theo mã và đơn vị; cách tính giống thẻ So sánh BOQ. Chưa có đợt QS nào được duyệt thì ô ghi **Chưa có số liệu**. Ví dụ, QS duyệt 300 trong 1,000 m³ thì ô nghiệm thu hiện 30%. Công việc liên kết đạt 60% với kế hoạch 80% thì tiến độ chậm 20 điểm phần trăm. Cảnh báo và KPI dùng độ trễ theo công việc.
  - Trong kỳ KPI, mở **Bằng chứng** của chỉ tiêu độ trễ tiến độ liên phòng để xem ngày chụp, phiên bản và số liệu đã dùng để tính kỳ. **Xem tiến độ hiện tại** mở bản đang phát hành nếu bạn có quyền và thuộc phạm vi Dự án.
- Trước khi gửi duyệt hoặc phát hành, xem email thực tế sẽ gửi rồi chọn **Tiếp tục**. Mỗi lần phát hành chỉ có một email: người gửi duyệt ở To, người phát hành và người theo dõi ở CC. Đổi người nhận/nội dung, hoặc quá 15 phút, phải xem trước lại.
- Email đi qua hàng đợi email duyệt chung. Email lỗi được gửi lại tự động; lỗi lần thứ 5 chuyển **Cần xử lý**, quản trị viên nhận cảnh báo và bấm **Gửi lại** ở **Hàng đợi email** (`/admin/email-queue`), xem [12.2](#122-mẫu-email-và-email-gửi-duyệt). Danh sách người duyệt chỉ cho chọn người có email hợp lệ; người thiếu email được nêu tên bên dưới để nhờ quản trị viên bổ sung. Mẫu email sửa ở `/admin/email-templates`, mục **Tiến độ tổng thể**: chọn từng email (gửi duyệt, phát hành, trả lại, đổi người duyệt).

##### 3.1.8.1 Tiến độ con trong khung

Phòng ban làm chi tiết tiến độ bên trong khung của tiến độ tổng.

1. Mở nhóm công việc của dự án, chọn **Gantt** ở phần công việc. Gantt hiện các mốc WBS đã có đầu việc của nhóm. Bật **Hiện toàn bộ tiến độ tổng** để tìm mốc khác.
2. Bấm **+** ở mốc lá để thêm công việc; mốc và ngày được điền sẵn. Công việc con nhận mốc của công việc cha.
3. Kéo thanh để dời ngày, kéo mép phải để đổi ngày kết thúc. Kéo thả cần chuột hoặc bút trên màn hình từ 768 px. Trên điện thoại, chạm vào thanh để mở công việc và sửa ngày.
4. Nếu ngày kết thúc vượt mốc, hệ thống hỏi **Vì sao cần thêm thời gian?** (tối đa 500 ký tự). Huỷ thì không lưu gì. Ví dụ lý do: "Nhà máy cọc giao chậm, chờ kiểm định lô mới".
5. PM, người lập tiến độ và trưởng nhóm hoặc Design Lead nhận thông báo trong ứng dụng. Chi tiết công việc giữ **Lịch sử giải trình tiến độ**.

Gantt quá 500 dòng hiện ô tìm theo mã hoặc tên; gõ để thu hẹp. Khi phát hành tiến độ tổng, hộp xem trước email liệt kê công việc ngoài khung. Nếu danh sách đổi trước khi bạn bấm tiếp tục, hệ thống yêu cầu xem lại.

Trong tab **Lập kế hoạch công việc** của hồ sơ (ngay sau Tổng quan), Gantt cũng xếp nhiệm vụ dưới mốc WBS của tiến độ tổng và làm việc theo cách tương tự; tên giai đoạn nằm dưới tên nhiệm vụ. Dự án chưa phát hành tiến độ tổng thì nhóm theo giai đoạn. Hai Gantt này dùng cùng cột (Mã WBS, hạng mục, thời lượng, bắt đầu, kết thúc), màu và chú giải với tiến độ tổng, nên đọc như một bảng. Ở tiến độ tổng, chọn **Gantt** rồi bấm số công việc của một mốc để xem thanh của mọi phòng (chỉ xem). Nhãn **Vượt … ngày, cần giải trình** hoặc **Bắt đầu trước khung** nghĩa là bản tiến độ mới đã đổi khung: hãy sửa ngày, hoặc mở chi tiết công việc và bấm **Giải trình vượt tiến độ**; với nhiệm vụ thi công thì lập phiếu gia hạn tiến độ để xin thêm thời gian. Ngày nhiệm vụ chỉ nới được khi phòng kinh doanh phát hành bản tiến độ tổng mới mở rộng mốc.

#### 3.1.9 Lưu trữ hồ sơ Kinh doanh

Lead, Cơ hội, Báo giá, Khảo sát, Gói thầu và Hồ sơ năng lực không xóa thẳng được. Bấm **Lưu trữ** ở dòng trong danh sách hoặc trong trang chi tiết, rồi nhập lý do từ 3 đến 500 ký tự. Hồ sơ chuyển sang tab **Đã lưu trữ**, có nhãn, lý do và hạn khôi phục.

Hồ sơ đã lưu trữ chỉ xem được. Muốn thử lại đồng bộ Drive hoặc xử lý xung đột tệp của Khảo sát, hãy khôi phục phiếu trước. Hồ sơ rời danh sách đang dùng, Kanban, ô chọn liên kết, nhắc việc và hàng chờ duyệt. Báo cáo theo kỳ (Lead tạo và chuyển đổi, Cơ hội thắng và thua, Báo giá có kết quả) vẫn tính hồ sơ đã lưu trữ.

| Hồ sơ | Chưa lưu trữ được khi | Cần thêm quyền duyệt khi |
|---|---|---|
| Lead | Không có điều kiện riêng | Không |
| Cơ hội | Còn Báo giá, Khảo sát hoặc Gói thầu trúng chưa lưu trữ, còn Hợp đồng, công việc phòng ban đang mở, hoặc đang chờ duyệt | Không |
| Báo giá | Đang chờ duyệt, email duyệt chưa gửi xong, email báo giá đang gửi cho khách, có Hợp đồng tham chiếu, hoặc còn công việc phòng ban đang mở | Đã duyệt, đã gửi khách, khách đã duyệt hoặc từ chối, hết hạn |
| Khảo sát | Tệp đang được đồng bộ, hoặc Cổng 1 của Cơ hội liên kết đang chờ duyệt | Không |
| Gói thầu | Đang chờ duyệt cổng, email duyệt chưa gửi xong, hoặc còn công việc phòng ban đang mở | Đã rời **Đang chuẩn bị**, gồm cả Đã hủy (quyền ghi kết quả gói thầu) |
| Hồ sơ năng lực | Một gói thầu **Đang chuẩn bị** chưa lưu trữ đã chọn hồ sơ đó | Không |

Thông báo nêu mã hồ sơ đang chặn. Lưu trữ hồ sơ con trước, rồi đến hồ sơ cha: Báo giá trước, Cơ hội sau. Danh sách Gói thầu mở từ báo cáo vẫn gồm bản đã lưu trữ để khớp tổng số. Khi phiếu Cổng 1 còn Nháp hoặc đang chờ duyệt, chỉ Khảo sát đã hoàn thành và chưa lưu trữ mới được tính. Trong lúc chờ duyệt, không thể mở lại hoặc đổi cơ hội của khảo sát đã hoàn thành. Nếu cần sửa, nhờ người đang duyệt trả lại phiếu đánh giá. Người duyệt cuối chỉ duyệt được khi còn ít nhất một khảo sát đạt điều kiện.

Gói thầu đã lưu trữ vẫn cho Dự án lấy dự toán đã duyệt làm nguồn BOQ. Nếu Cơ hội trúng thầu đang lưu trữ thì Gói thầu vẫn khôi phục được.

**Khôi phục** đưa hồ sơ về trạng thái, người phụ trách và liên kết cũ. Quá hạn thì không khôi phục được. Báo giá và Khảo sát của một Cơ hội đang lưu trữ chỉ khôi phục được sau khi khôi phục Cơ hội đó. Số ngày được khôi phục đặt ở **Cài đặt → Giới hạn và duyệt → Thời hạn khôi phục**.

**Xóa vĩnh viễn** chỉ làm được trên tab **Đã lưu trữ**: xem dữ liệu bị ảnh hưởng rồi nhập đúng mã xác nhận (xem [3.4.7](#347-xóa-vĩnh-viễn)). Khi tác vụ bắt đầu, hệ thống kiểm tra lại quyền xem, quyền xóa vĩnh viễn và phạm vi hồ sơ của người yêu cầu. Theo mặc định chỉ Quản trị viên và Quản trị cấp cao có quyền này. Trưởng bộ phận Kinh doanh lưu trữ và khôi phục được, không xóa vĩnh viễn được. Gói thầu đã rời **Đang chuẩn bị** không xóa vĩnh viễn được và ở lại trong lưu trữ. Khảo sát đã hoàn thành làm căn cứ cho phiếu Cổng 1 đã duyệt cũng không xóa vĩnh viễn được, trừ khi Cơ hội đó bị xóa trước.

Với Lead, Cơ hội và Báo giá, người không có quyền xem tất cả chỉ thao tác được trên hồ sơ mình phụ trách. Khảo sát theo phạm vi của phiếu (người khảo sát, người tạo phiếu, PM hoặc người tạo dự án, hoặc quyền quản lý mọi khảo sát). Người chỉ đi cùng xem được phiếu. Nút lưu trữ, khôi phục và xóa vĩnh viễn hiện theo quyền và phạm vi của người đang xem. Gói thầu và Hồ sơ năng lực không giới hạn theo người phụ trách.

### 3.2 Thiết kế

**Sơ đồ luồng chính.** Chỉ vẽ phần đã có trong hệ thống. Quy tắc chi tiết nằm ở `specs/003-design/spec.md`.

*Ba giai đoạn thiết kế đến IFC*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Tạo hồ sơ: mở ở Ý tưởng"] --> B["Ý tưởng: trình phương án,<br/>ghi ý kiến khách"]
  B -->|"Khách duyệt, có TK-M03<br/>đã ký: chốt một phương<br/>án"| C["Cơ sở"]
  C -->|"Đã trình đủ Kiến trúc,<br/>Kết cấu, MEP"| D["Chi tiết, rà soát chéo"]
  D -->|"Khách duyệt revision<br/>Chi tiết mới nhất, có<br/>BB-02"| P["Gửi duyệt phát hành: người<br/>được chọn ở từng bước<br/>duyệt lần lượt"]
  P -->|"PM duyệt, kiểm lại<br/>điều kiện"| E["Phát hành IFC"]
  E --> F["Gửi IFC cho Cung ứng"]
  F --> G["Cung ứng xác nhận đã nhận"]
  E --> H["Thi công chỉ dùng IFC đã<br/>phát hành"]
```

*Gói IFC: gửi duyệt và phát hành*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  state "Nháp" as Draft
  state "Chờ kiểm tra" as PendingCheck
  state "Chờ duyệt" as PendingApproval
  state "Đã phát hành" as Released
  state "Đã hủy" as Cancelled
  [*] --> Draft: Tạo gói
  Draft --> PendingCheck: Gửi duyệt, luồng còn<br/>bước sau bước đầu
  Draft --> PendingApproval: Gửi duyệt, luồng chỉ<br/>có một bước
  PendingCheck --> PendingCheck: Duyệt một bước, còn<br/>bước sau
  PendingCheck --> PendingApproval: Duyệt bước trước bước<br/>cuối
  PendingApproval --> Released: Người bước cuối duyệt,<br/>kiểm lại điều kiện
  PendingCheck --> Draft: Trả lại kèm lý do hoặc<br/>người lập rút
  PendingApproval --> Draft: Trả lại kèm lý do hoặc<br/>người lập rút
  Draft --> Cancelled: Hủy kèm lý do
  Released --> [*]
  Cancelled --> [*]
```

*Hủy bản ghi thiết kế kèm lý do*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  state "Bản nháp, chưa trình nội<br/>bộ" as Open
  state "Đã trình nội bộ" as Internal
  state "Đã trình khách hoặc đã<br/>phát hành" as Sent
  state "Đã hủy kèm lý do" as Cancelled
  [*] --> Open: Lập hồ sơ cơ sở,<br/>phương án ý tưởng, bản<br/>vẽ chi tiết hoặc gói<br/>IFC
  Open --> Cancelled: Người lập hoặc Chủ<br/>nhiệm Hủy kèm lý do
  Open --> Internal: Trình duyệt nội bộ
  Internal --> Open: Trả lại để sửa, không<br/>Hủy được
  Internal --> Sent: Trình khách hoặc phát<br/>hành
  Sent --> [*]: Chỉ thay bằng Rev mới,<br/>không Hủy được
  Cancelled --> [*]
```

*Trình duyệt nội bộ và quyết định của khách*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Chủ nhiệm tạo đợt trình<br/>nội bộ"] --> B["Người nhận chỉ góp ý,<br/>không duyệt"]
  B --> C["Chủ nhiệm trình khách,<br/>phiên bản bị khóa"]
  C --> D{"Quyết định của khách"}
  D -->|"Duyệt, cần biên bản đã<br/>ký"| E["Ký TK-M03 hoặc BB-02"]
  D -->|"Yêu cầu sửa hoặc Từ<br/>chối, cần lý do"| F["Tạo revision mới kèm lý do<br/>chuẩn"]
  F --> A
  E --> G["Mở đợt thu M-05, báo người<br/>phụ trách hợp đồng và Kế<br/>toán"]
```

*Công việc thiết kế có người duyệt độc lập*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Giao việc: một người thực<br/>hiện, một người duyệt"] --> B["Người thực hiện bấm Hoàn<br/>thành"]
  B --> C["Chờ duyệt"]
  C -->|"Duyệt"| D["Đã duyệt"]
  C -->|"Trả lại"| E["Sửa rồi gửi lại"]
  E --> B
```

*Đóng hồ sơ*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Hồ sơ đang làm"] -->|"Trưởng bộ phận Thiết<br/>kế hoặc quản trị viên,<br/>kèm lý do"| B["Đã đóng: chỉ xem, không mở<br/>lại"]
```

Mở **Thiết kế → Hồ sơ thiết kế** để xem hồ sơ kỹ thuật trước khi thi công. Trang **Giai đoạn thiết kế** có các tab Tổng quan, Lập kế hoạch công việc, Thiết kế ý tưởng, Thiết kế cơ sở, Thiết kế chi tiết và Phát hành IFC. Trang **Phối hợp và hồ sơ** có các tab Đội ngũ, Trình duyệt và Tài liệu. Nút ở đầu hồ sơ chuyển giữa hai trang. URL giữ tab đang mở khi tải lại trang hay bấm quay lại.

Mở **Thiết kế → Bản vẽ hoàn công** để xem danh sách bản vẽ hoàn công của các dự án bạn được xem. Mục này cần quyền Xem bản vẽ hoàn công (`construction.asbuilt.view`).

#### 3.2.1 Hồ sơ thiết kế, đội ngũ và tiến độ

**Tạo hồ sơ.** Mở **Tạo hồ sơ thiết kế** từ danh sách hoặc Cơ hội. Có thể lưu hồ sơ trước khi ký hợp đồng. Nếu cần gắn hợp đồng, chọn hợp đồng bán ra của khách hàng và Dự án trong phạm vi bạn được xem. Từ Cơ hội, chọn Dự án trước. Khi tạo từ danh sách, có thể chọn hợp đồng trước để điền khách hàng và Dự án. Form ở danh sách cũng điền ngày bắt đầu và hạn hoàn thành còn trống theo hợp đồng. Nếu đổi hợp đồng, ngày lấy từ hợp đồng cũ cập nhật theo hợp đồng mới và hệ thống giữ ngày đã nhập tay. Sau khi lưu, có thể đổi người trực tiếp thực hiện ở tab **Đội ngũ**.

**Cảnh báo hạn hoàn thành.** Nếu Hạn hoàn thành của hồ sơ nằm sau ngày kết thúc muộn nhất của các hợp đồng đã ký trong dự án (xem [3.0](#30-dự-án)), trang hồ sơ hiện cảnh báo kèm số ngày vượt. Ngày bắt đầu không bị cảnh báo vì thiết kế được làm trước khi ký hợp đồng. Cảnh báo không chặn việc lưu.

**Nhiều luồng thiết kế trong một dự án.** Một Dự án có thể có nhiều Hồ sơ thiết kế. Mở đúng hồ sơ trước khi sửa Đội ngũ hoặc Lập kế hoạch công việc. Thành viên, quan hệ báo cáo, người thực hiện, người duyệt và CC thuộc riêng hồ sơ đó. Là thành viên một hồ sơ không có quyền vào hồ sơ khác.

**Tổng quan.** Mục **Việc của tôi trong hồ sơ** hiện việc giao cho bạn trong hồ sơ đang mở, kèm hạn và trạng thái. Việc chưa xong đứng trước theo hạn gần nhất. Việc quá hạn có nhãn Quá hạn, và việc chờ duyệt hiện ở nhóm Đang làm. Mục Tiến trình hồ sơ hiện phần trăm theo trọng số trong kế hoạch của hồ sơ. Khi thiếu trọng số, mục này hiện Chưa tính được và dẫn tới **Lập kế hoạch công việc**.

**Vai trò**

| Vai trò | Việc |
|---|---|
| Chủ nhiệm thiết kế (`DESIGN_MANAGER`) | Chịu trách nhiệm hồ sơ cấp phòng; tạo đợt trình duyệt nội bộ, tổng hợp ý kiến, ghi nhận trình khách và quyết định của khách. Mỗi hồ sơ có một người |
| Chủ trì thiết kế (Design Lead) | Phụ trách nhóm; thường là người duyệt công việc. Có thể nhiều người, trong đó một Chủ trì chính |
| Thành viên thiết kế | Thực hiện công việc được giao |
| PM dự án | Quản lý Dự án chung; khác Chủ nhiệm thiết kế |

Chủ nhiệm và Chủ trì được giao mở được hồ sơ kể cả khi không phải PM dự án. Gán hoặc gỡ hai vai trò này ở **Đội ngũ** sẽ cập nhật tên trên Tổng quan và form hồ sơ, và ngược lại; vai trò cũ còn trong lịch sử. Hệ thống chặn thêm Chủ nhiệm thứ hai. Gỡ Chủ trì chính thì hệ thống tự chọn một Chủ trì khác còn hiệu lực, hoặc để trống nếu không còn ai.

**Tab Đội ngũ**

- Thêm nhân sự trước khi giao việc. Vai trò mới tự thuộc phân hệ Thiết kế. Vai trò của dự án chung vẫn hiển thị và không bị đổi ở đây.
- Kết thúc thành viên tại đây chỉ được khi mọi vai trò của người đó thuộc Thiết kế. Nếu người đó còn vai trò dự án chung, dùng **Chỉnh sửa thành viên** để gỡ vai trò thiết kế; muốn kết thúc hẳn thì làm ở màn hình đội ngũ của Dự án.
- Số thành viên đếm phân công hiện tại; phân công đã kết thúc đếm riêng bên dưới.
- Ô chọn người phụ trách ở Ý tưởng, Cơ sở, Chi tiết chỉ hiện thành viên đang hoạt động.
- **Quyền trên hồ sơ:** thành viên mới thêm vào hồ sơ tự có quyền Xem, Tạo, Sửa, nên tạo được phương án, đăng hồ sơ và trình duyệt ngay; vai trò Quan sát chỉ có Xem. Người phụ trách hồ sơ mở hộp quyền của thành viên để cấp hoặc thu Xem, Tạo, Sửa, Xóa riêng từng quyền. Cấp quyền ghi thì giữ quyền Xem. Thành viên lưu xong phải tải lại trang hồ sơ để dùng quyền mới. Chủ nhiệm và Chủ trì chính luôn đủ quyền (khóa, có giải thích). Quyền Xóa không cho xóa vĩnh viễn hồ sơ lỗi, không cho duyệt hay phát hành IFC. Lịch sử quyền ghi quyền đã lưu tại thời điểm đó, không phải so sánh cũ/mới.
- Bình luận phân công giữ nội dung chưa gửi khi gửi lỗi. Xóa bình luận có hộp xác nhận.

**Tab Lập kế hoạch công việc**

- Mỗi công việc có một người thực hiện nội bộ NICON, một người duyệt độc lập và CC. Người duyệt phải là Chủ trì (Design Lead) của dự án, của mô-đun Thiết kế hoặc của bộ môn, hoặc người được gán Design Lead của hồ sơ; danh sách chọn chỉ hiện những người này. Chưa có ai thì thêm Design Lead ở tab Đội ngũ. CC chỉ được biết, không quyết định.
- Việc thuê ngoài: chọn cả nhà cung cấp và hợp đồng đầu vào loại Thiết kế/Thầu phụ của nhà cung cấp đó, cùng dự án. Thiếu một trong hai sẽ bị từ chối.
- **Hoàn thành** tự gửi công việc cho người duyệt. Sửa thông thường không đánh dấu xong được. Công việc chờ duyệt hoặc đã duyệt không sửa được; công việc bị trả lại thì sửa và gửi lại. Người thực hiện và người duyệt phải còn phân công trong dự án khi gửi hoặc duyệt.
- CC đã ngừng hoạt động vẫn hiện kèm nhãn và nút gỡ; gỡ trước khi lưu. Không thêm được người ngừng hoạt động vào việc mới.
- Công việc có thể gắn mốc WBS của tiến độ tổng dự án ([3.1.8](#318-tiến-độ-tổng-dự-án)).

#### 3.2.2 Thiết kế ý tưởng

1. Mở **Hồ sơ** trên thẻ phương án. Gắn tệp vào từng mục của phiên bản. Nếu một mục không áp dụng, ghi lý do ít nhất 10 ký tự. Khi miễn phối cảnh, vẫn cần mô hình 3D. Chờ đồng bộ trước khi trình.
2. Mở **Hoàn thành giai đoạn**. Chọn phương án, kiểm tra phiên bản mới nhất và các phương án sẽ bị loại. Khi khách đồng ý, chọn TK-M03 đã ký và đồng bộ, rồi nhập người ký và ngày ký.
3. Nếu khách yêu cầu sửa hoặc từ chối, ghi lý do, người nêu quyết định, kênh và ngày trao đổi. Có thể ghi thêm nguồn bằng chứng. Lập phiên bản mới trước khi trình lại.
4. Mở **Trình duyệt** để xem và trả lời ý kiến đã lưu. Ý kiến chưa được trả lời sẽ chặn việc trình hoặc chốt.

Nếu hồ sơ vẫn ở Ý tưởng và TK-M03 của phiên bản đã khóa không còn dùng được, lập phiên bản mới để trình lại.

Kinh doanh trình khách theo ISO; Chủ nhiệm ghi nhận việc trình và quyết định. Biên bản TK-M02 không thay TK-M03. Khách không cần đăng nhập hay ký qua cổng, và không cần trình xem 3D chuyên dụng để chốt. Chốt một phương án thì các phương án còn lại bị loại. Bỏ một phương án cần xác nhận; tài liệu đã trình và lịch sử vẫn giữ. Số lần trình nội bộ được ghi riêng với số revision của phương án.

#### 3.2.3 Thiết kế cơ sở

Bản vẽ phục vụ xin phép xây dựng, thuyết minh kỹ thuật, phân theo bộ môn Kiến trúc, Kết cấu, MEP; có phiên bản, tài liệu pháp lý liên quan, tải lên và xem trước tệp.

Gửi duyệt và duyệt trên từng dòng. Để mở Chi tiết, mỗi bộ môn Kiến trúc, Kết cấu và MEP cần có ít nhất một bản đủ điều kiện và tệp chính đã đồng bộ. Mở **Hoàn thành giai đoạn**, kiểm bộ tệp và ghi khách đồng ý kèm BB-02 đã ký. Nếu đã có đợt khách duyệt hợp lệ phủ ba bộ môn, chọn **Chuyển giai đoạn** để dùng lại.

Thay tệp của bản đã duyệt nội bộ đưa bản về Đang thiết kế. Gửi duyệt và duyệt lại tệp mới.

#### 3.2.4 Thiết kế chi tiết

Bản vẽ thi công chi tiết theo bộ môn (Kiến trúc, Kết cấu, MEP, Nội thất), theo hạng mục công trình, có phiên bản, trình duyệt và rà soát chéo. Hệ thống quản lý thông tin bản vẽ, trạng thái, lý do revision và hồ sơ phát hành IFC; tệp tải lên, xem trước, tải về được và hiện ở tab **Tài liệu**. Bản vẽ được liên kết tới công việc thi công ở bước thi công ([3.4.1](#341-tiến-độ-thi-công)).

Ở Chi tiết, **Hoàn thành giai đoạn** liệt kê bản vẽ chưa đủ điều kiện và ghi quyết định cho bộ tệp đủ điều kiện. Thay tệp của bản đã duyệt hoặc chờ IFC đưa bản về Đang thiết kế. Nếu BB-02 cũ mất đồng bộ, thử đồng bộ lại hoặc ghi lần duyệt mới với BB-02 thay thế. Khi BB-02 đã đồng bộ, gửi gói IFC qua luồng duyệt riêng.

#### 3.2.5 Trình duyệt và quyết định của khách

Dùng **Trình duyệt** khi cần lấy góp ý nội bộ. Đợt đã mở cần được xử lý trước khi dùng **Hoàn thành giai đoạn**. Nếu tệp chính của Cơ sở hoặc Chi tiết đã trình khách qua đợt này, ghi quyết định của khách trước khi thay tệp.

1. Trong **Lập kế hoạch công việc**, người thực hiện hoàn thành việc. Người duyệt của công việc (một Chủ trì) duyệt hoặc trả lại.
2. **Trình duyệt**: thành viên đội ngũ thiết kế có quyền cập nhật (Chủ nhiệm và Chủ trì luôn có) tạo đợt trình nội bộ, trình nội bộ, tổng hợp ý kiến, trình khách và ghi quyết định khách; không cần chờ các đầu việc của giai đoạn được duyệt. Người nhận được chỉ định xem bằng chứng và góp ý, không duyệt.
3. Chủ nhiệm ghi nhận đã trình khách và quyết định của khách. Đây không phải duyệt lại từng công việc.

- Trong tab Trình duyệt, chọn revision mới nhất; đợt trình dùng đúng tệp của revision đó.
- Người nhận góp ý chung cho cả hồ sơ, hoặc chọn một tài liệu dự án đính kèm trong đợt trình; không gắn được tệp khác của dự án.
- Thông báo trình duyệt mở thẳng đợt trình được giao, kể cả với người ngoài đội ngũ. Trang này không cho vào tab hay tài liệu khác của dự án.
- Chủ nhiệm chọn người nhận theo từng người, theo phòng ban, hoặc cả hai. Chọn phòng ban thì hệ thống thêm các thành viên đang hoạt động được phép nhận hồ sơ trình (trừ chính Chủ nhiệm); phòng không còn ai đủ điều kiện sẽ bị từ chối. Mặc định Kinh doanh, Trưởng phòng Kinh doanh, PM, BGĐ và các vai trò thiết kế được nhận. Quản trị viên có thể cho một vai trò tùy chỉnh nhận hồ sơ trình bằng quyền **Nhận hồ sơ trình nội bộ Thiết kế**; quyền này không mở các hồ sơ khác.
- **Trả lại nội bộ:** khi hồ sơ đang trình nội bộ hoặc sẵn sàng trình khách mà không đạt, Chủ nhiệm ghi lý do rồi chọn **Trả lại nội bộ**. Đợt trình đó không gửi khách được nữa; phần sửa làm ở phiên bản mới. Hồ sơ đã trình khách thì không trả lại được.
- Quyết định của khách: Khách đã duyệt, Khách yêu cầu sửa, hoặc Từ chối; hai quyết định sau cần lý do, người nêu quyết định, kênh và ngày trao đổi.
- Ghi **Khách đã duyệt** cần biên bản nghiệm thu khách đã ký: TK-M03 cho Thiết kế ý tưởng, **BB-02** cho Thiết kế cơ sở và Thiết kế chi tiết. Tải biên bản ở ô Biên bản của đợt trình (PDF hoặc ảnh, tách riêng khỏi tệp đã trình, gắn cùng hồ sơ nguồn), chờ đồng bộ Drive, chọn tệp, nhập người ký phía khách và ngày ký.
- Ký BB-02 mở đợt thu tiền thiết kế (M-05): đợt thu của hợp đồng với khách thuộc cùng dự án, đã chọn **Mở khi khách nghiệm thu (BB-02)** đúng giai đoạn ở lịch thanh toán, được đánh dấu đã mở, lấy ngày ký làm hạn thu nếu chưa có, và người phụ trách hợp đồng cùng Kế toán phụ trách nhận thông báo. Trạng thái đợt vẫn Chưa yêu cầu; Kế toán lập đề nghị thanh toán như thường lệ.
- Tải tệp từ đợt trình sẽ kiểm tra tệp còn khớp với bản đã trình. Nếu đã đổi, hệ thống chặn và giải thích; liên hệ Chủ nhiệm để kiểm tra phiên bản. Bản đã trình không bị thay tự động.
- Bản nháp chưa trình không thay được quyết định của khách đã ghi. Nếu một đợt khác đã trình cùng revision, bản nháp còn lại chỉ để tham khảo, nút trình bị khóa.
- Ngày ký hiển thị theo lịch của trình duyệt.

**Khi Trình duyệt báo lỗi quyền:** kiểm tra bạn có tên trong đội ngũ thiết kế của hồ sơ với quyền Cập nhật (Chủ nhiệm hoặc Chủ trì cấp ở tab Đội ngũ), rồi tải lại dự án. Người không có tên trong đợt trình phải nhờ Chủ nhiệm thêm vào; thử lại không tự cấp quyền.

#### 3.2.6 Quản lý revision

Theo dõi lịch sử revision bản vẽ, tạo revision mới kèm lý do thay đổi, so sánh các phiên bản, đánh dấu bản đang hiệu lực, thu hồi hoặc khóa bản cũ, thông báo cho các bộ phận liên quan.

#### 3.2.7 Phát hành IFC

Trình duyệt bản vẽ trước khi phát hành, khóa bản vẽ đã phát hành, phân phối cho đội thi công và giám sát, lưu lịch sử phát hành. Không ai phát hành IFC chỉ bằng một cú bấm: người gửi chọn một người có quyền kiểm tra thiết kế, rồi một người có quyền xác nhận phát hành (mặc định Chủ nhiệm thiết kế và PM).

- Chỉ phát hành IFC khi revision Thiết kế chi tiết mới nhất đã được khách duyệt. Thi công chỉ dùng IFC đã phát hành. Hủy đợt phát hành không làm mất lịch sử.
- Bản vẽ có tệp chính thì đúng tệp đó phải khớp bằng chứng khách đã duyệt. Tệp phụ được duyệt không thay cho tệp chính. Nếu bị chặn, thông báo chỉ rõ bản vẽ; khôi phục hoặc tải lại tệp chính, hoàn tất duyệt của khách rồi thử lại. Đợt phát hành vẫn ở Nháp.
- Hệ thống kiểm các điều kiện này hai lần: lúc gửi duyệt và lúc PM duyệt. Nếu điều kiện đổi giữa hai lần, lần duyệt cuối bị chặn và gói giữ nguyên.

**Gửi duyệt và phát hành:**

1. Người lập chọn **Gửi duyệt phát hành** trên gói Nháp. Hộp thoại hiện các bước và người duyệt từng bước. Nếu còn thiếu điều kiện hoặc thiếu người, hộp thoại nêu thiếu gì và ai bổ sung được.
2. Bước 1, gói **Chờ kiểm tra**: Chủ nhiệm thiết kế của hồ sơ kiểm tra. Nếu Chủ nhiệm là người lập thì bỏ bước này.
3. Bước cuối, gói **Chờ duyệt**: PM chính của dự án duyệt. Bước này luôn bắt buộc. Duyệt xong, gói tự thành **Đã phát hành** và các bản vẽ chuyển sang Đã phát hành.
4. Người đến lượt nhận thông báo và thấy phiếu ở **Việc của tôi → Chờ tôi duyệt**. Bấm vào phiếu để xem gói, tải bản vẽ rồi chọn **Duyệt** hoặc **Trả lại**.
5. **Trả lại** cần lý do. Gói về Nháp và người lập nhận thông báo kèm lý do. Khi gửi lại, chuỗi duyệt bắt đầu từ bước đầu.

Quy tắc cần nhớ:

- Người lập (người tạo gói hoặc người gửi gần nhất) không duyệt gói của mình. Một người chỉ duyệt một bước trong mỗi lần gửi, kể cả khi duyệt thay.
- Khi gói đang chờ, danh sách bản vẽ, nơi nhận, tên và ghi chú bị khóa. Người lập chọn **Rút về Nháp** để sửa. Chỉ gói Nháp mới hủy được.
- Chủ nhiệm hoặc PM vắng thì dùng Ủy quyền duyệt. Người được ủy quyền mở và duyệt gói đang chờ người ủy quyền, lịch sử ghi "duyệt thay". Người lập không duyệt thay.
- Mỗi bước có hạn bằng thời điểm bước bắt đầu cộng số giờ SLA của bước trong luồng. Quá hạn thì phiếu hiện nhãn quá hạn và người đến lượt nhận một thông báo nhắc cho mỗi lần bước mở.
- Nếu không ai quyết định được bước đang chờ (ví dụ người đến lượt mất quyền), gói nêu lý do. Người lập chọn **Rút về Nháp**, nhờ người phụ trách bổ sung rồi gửi lại.
- Gói phát hành trước khi có luồng này giữ nguyên, lịch sử duyệt để trống.

Admin đặt các bước ở **Cài đặt → Luồng duyệt**, luồng "Phát hành bản vẽ thi công (IFC)". Mỗi bước có tên và các vai trò hoặc nhóm vai trò được duyệt (mặc định Chủ nhiệm thiết kế rồi PM). Hệ thống từ chối lưu luồng sai, kể cả luồng đang tắt.

**Lập Rev mới cho bản vẽ đã phát hành:**
1. Ở tab **Thiết kế chi tiết**, bản vẽ Đã phát hành có nút **Lập Rev mới**. Chọn lý do từ danh mục (yêu cầu khách hàng, cơ quan nhà nước yêu cầu, lỗi nội bộ, khác...) và ghi nội dung thay đổi. Cần quyền Sửa trên hồ sơ.
2. Rev mới giữ mã bản vẽ, có số Rev kế tiếp (R1, R2) và trạng thái Nháp. Tải tệp mới lên, rồi đi lại các bước: duyệt nội bộ, đợt trình khách Thiết kế chi tiết mới kèm biên bản BB-02, và gói IFC qua hai người duyệt do người gửi chọn.
3. Trong lúc làm, bản đang phát hành vẫn có hiệu lực: công trường vẫn chọn, mở và tải được tệp cũ. Mỗi bản vẽ chỉ có một Rev đang làm.
4. Khi gói IFC của Rev mới phát hành, bản cũ tự **Hết hiệu lực**: không còn trong danh sách chọn bản vẽ của công việc thi công. Công việc đang gắn bản cũ vẫn liệt kê bản đó kèm nhãn **Hết hiệu lực** và nút **Chuyển sang Rev mới**. Hệ thống không tự đổi liên kết. Công việc đã hoàn thành hoặc đã hủy giữ nguyên liên kết.
5. Người nhận gói IFC cũ, Chỉ huy trưởng (theo tiến độ CM đã công bố mới nhất) và người phụ trách các công việc đang gắn bản cũ nhận một thông báo trong ứng dụng.
6. Bản Hết hiệu lực vẫn xem được với đúng tệp đã phát hành và không xóa được. KPI thiết kế tính Rev theo cài đặt "lý do tính là lỗi nội bộ" của ADMIN.

**Gửi IFC cho Cung ứng** (đã triển khai):

1. Khi đợt IFC còn Nháp, Thiết kế chọn người nhận Cung ứng trong số thành viên dự án đang hoạt động có quyền xem IFC của Cung ứng.
2. Sau khi phát hành, người đó mở **Cung ứng → Hồ sơ IFC nhận** của dự án, xem bản vẽ và chọn **Xác nhận đã nhận IFC** (cần quyền xác nhận IFC). Hệ thống ghi người và thời điểm xác nhận đầu tiên; Thiết kế không xác nhận thay được.

Xác nhận này không phải duyệt thiết kế và không tạo RFQ hay đề nghị mua. Chỉ đợt đã phát hành gửi cho mình mới hiện. Rời dự án hoặc mất quyền thì mất quyền xem. Bản vẽ khác với bản đã phát hành sẽ bị chặn tải; liên hệ Thiết kế kiểm tra. Người nhận bên ngoài (ghi tên) vẫn theo cách theo dõi cũ.

#### 3.2.8 Đóng hồ sơ và hủy bản ghi thiết kế

- **Không ai xóa bộ hồ sơ thiết kế.** Hồ sơ không tiếp tục (khách dừng, trượt thầu) được **đóng**: ở danh sách Hồ sơ thiết kế chọn **Đóng hồ sơ** và ghi lý do. Quyền này mặc định cấp cho Trưởng bộ phận (`DEPT_HEAD`) phòng Thiết kế và quản trị viên.
- Hồ sơ đã đóng giữ nguyên dữ liệu, chỉ xem được, không mở lại. Trang hồ sơ hiện lý do và ngày đóng.
- **Bản ghi con không xóa được, chỉ hủy.** Gói hồ sơ cơ sở, phương án ý tưởng, bản vẽ chi tiết và gói IFC có nút **Hủy** khi còn là bản nháp, chưa trình duyệt nội bộ. Bản đã trình nội bộ không hủy được: nếu chưa đạt, trả lại để sửa rồi lập Rev mới. Bấm **Hủy**, ghi lý do (bắt buộc, tối đa 1,000 ký tự) rồi xác nhận. Bản ghi vẫn nằm trong danh sách với nhãn **Đã hủy** (phương án ý tưởng hiện **Loại bỏ**) và lý do, không sửa hay tải tệp lên được nữa.
- Chỉ **người lập** hoặc **Chủ nhiệm** của hồ sơ được hủy; quản trị viên không hủy thay. Hủy được khi: hồ sơ cơ sở đang làm hoặc đang duyệt nội bộ; phương án đang soạn hoặc chờ duyệt nội bộ; bản vẽ chi tiết đang vẽ, đang duyệt hoặc đã duyệt; gói IFC ở Nháp (gói đang chờ kiểm tra hoặc chờ duyệt thì rút về Nháp trước).
- Đã trình khách hoặc đã phát hành thì không hủy được (kể cả bản đã duyệt nội bộ nhưng nằm trong đợt đã gửi khách): lập Rev mới để thay. Hồ sơ sang giai đoạn khác thì bản ghi của giai đoạn trước chỉ xem. Bản vẽ đã nằm trong gói IFC chưa hủy cũng không hủy được; hủy hoặc gỡ khỏi gói IFC trước.
- Không hủy hàng loạt bản vẽ Thiết kế chi tiết; mỗi bản vẽ hủy riêng kèm lý do.

**Chưa có:** xem 3D trực tiếp, video walkthrough, ghi chú trên bản vẽ, xuất gói IFC, xem DWG trực tiếp (xem trước tùy loại tệp hỗ trợ). Tiến độ nhập từ MS Project hoặc Excel ở tiến độ tổng thể của Dự án (CRM lập khung, Thiết kế chi tiết hóa trong khung theo quyết định 31/10/2026), không nhập ở tab Lập kế hoạch công việc của hồ sơ thiết kế.

### 3.3 Pháp lý

**Sơ đồ luồng chính.** Chỉ vẽ phần đã có trong hệ thống. Quy tắc chi tiết nằm ở `specs/004-permits/spec.md`.

*Trạng thái giấy phép với cơ quan cấp*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> ChuaChuanBi
  ChuaChuanBi --> DangChuanBi
  DangChuanBi --> DaNop: Cần bộ hồ sơ nộp và<br/>ngày nộp
  DaNop --> DangThamDinh
  DaNop --> BoSung
  DaNop --> DaCap
  DaNop --> BiTuChoi
  DangThamDinh --> BoSung
  DangThamDinh --> DaCap: Cần giấy phép đã cấp<br/>và ngày cấp
  DangThamDinh --> BiTuChoi
  BoSung --> DangChuanBi
  BoSung --> DaNop
  DaCap --> HetHan
  BiTuChoi --> DangChuanBi
  HetHan --> DangChuanBi

  state "Chưa chuẩn bị" as ChuaChuanBi
  state "Đang chuẩn bị" as DangChuanBi
  state "Đã nộp" as DaNop
  state "Đang thẩm định" as DangThamDinh
  state "Bổ sung hồ sơ" as BoSung
  state "Đã cấp" as DaCap
  state "Bị từ chối" as BiTuChoi
  state "Hết hạn" as HetHan
```

*Gắn hồ sơ pháp lý vào hợp đồng*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Hợp đồng đầu ra Đã ký,<br/>Đang thực hiện hoặc Tạm<br/>dừng"] --> B["Bấm Gắn hồ sơ pháp lý"]
  B --> C["Bước 1: chọn loại, quy<br/>mô, mẫu gợi ý và giấy<br/>phép"]
  C --> D["Bước 2: phân công từng<br/>giấy phép"]
  D --> E["Bước 3: xem lại, ghi lý<br/>do nếu thêm hoặc bớt, xác<br/>nhận"]
  E --> F["Tạo nhóm công việc Pháp<br/>lý, hợp đồng sau dùng lại<br/>nhóm"]
  F --> G["Hợp đồng giữ nguyên trạng<br/>thái"]
```

*Mẫu checklist pháp lý*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Pháp lý soạn mẫu bằng<br/>tiếng Việt"] --> B["Người duyệt độc lập<br/>duyệt và xuất bản"]
  B --> D["Mẫu đã xuất bản, không sửa<br/>trực tiếp"]
  D -->|"Soạn phiên bản mới"| A
  D --> E["Ngừng áp dụng: dự án đã<br/>dùng giữ nguyên"]
```

*Cơ quan yêu cầu sửa bản vẽ*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Pháp lý chuyển giấy phép<br/>sang Bổ sung hồ sơ"] --> B["Ghi nội dung cơ quan yêu<br/>cầu"]
  B --> C{"Cần sửa bản vẽ?"}
  C -- "Không" --> D["Chỉ đổi trạng thái"]
  C -- "Có" --> E{"Chọn người thiết kế trong<br/>đội dự án?"}
  E -- "Có" --> F["Việc giao thẳng cho người<br/>thiết kế"]
  E -- "Không" --> G["Việc vào hàng chờ của TBP<br/>Thiết kế"]
  G --> H["TBP Thiết kế phân người"]
  H --> F
  F --> I["Người thiết kế sửa, lập<br/>Rev với lý do cơ quan nhà<br/>nước"]
  I --> J["Người phụ trách giấy phép<br/>xác nhận việc xong"]
```

Menu **Pháp lý** (`/admin/permits`). Trang có hai tab: **Giấy phép** và **Mẫu checklist pháp lý**. Nút **Thiết lập Pháp lý** ở đầu trang luôn bấm được; khi chưa lọc theo dự án, hộp thoại hỏi dự án trước.

#### 3.3.1 Gắn hồ sơ pháp lý và checklist

Hồ sơ pháp lý không bắt buộc: hợp đồng vẫn chuyển trạng thái bình thường khi chưa có. Khi đã có giấy tờ, người có quyền **Quản lý checklist pháp lý** và xem được hợp đồng mở hợp đồng đầu ra loại Thiết kế, Thi công hoặc Design & Build (**Đã ký**, **Đang thực hiện** hoặc **Tạm dừng**) và bấm **Gắn hồ sơ pháp lý**:

1. Chọn **Loại công trình** và **Quy mô công trình**, rồi kiểm tra mẫu checklist và các giấy phép. Bạn không thể bỏ chọn mục bắt buộc.
   - Nếu dự án chưa có nhóm Pháp lý, hãy chọn mẫu đã xuất bản. Mẫu khớp nhất được ghi **(Gợi ý)**: mẫu đúng cả loại và quy mô đứng trước mẫu chỉ đúng loại, rồi đến mẫu chung; cùng mức thì số ưu tiên cao hơn đứng trước. Một mẫu gợi ý duy nhất được chọn sẵn; nhiều mẫu ngang nhau thì bạn tự chọn. Nếu chưa có mẫu, hãy nhờ Pháp lý soạn và người khác duyệt một mẫu trước khi tiếp tục.
   - Nếu dự án đã có nhóm Pháp lý, hệ thống khóa mẫu đã áp dụng hoặc giữ **Chưa áp dụng mẫu** nếu nhóm chưa dùng mẫu. Bạn có thể giữ nguyên checklist hoặc chọn thêm giấy phép. Hệ thống không tự đánh dấu các mục tùy chọn còn thiếu.
   - Khi bạn tự chọn mẫu trên dự án chưa có nhóm Pháp lý, hệ thống đánh dấu tất cả các mục trong mẫu; bỏ chọn mục tùy chọn nếu không cần. Trên dự án đã có nhóm Pháp lý, chỉ mục bắt buộc và mục đã có được đánh dấu; chọn thêm mục tùy chọn nếu cần.
2. Kiểm tra trưởng nhóm Pháp lý, người thực hiện, người duyệt độc lập, ngày và giấy phép tiền nhiệm cho từng giấy phép. Trưởng nhóm Pháp lý, người thực hiện và người duyệt chưa chọn sẵn ai: chọn từng người trong danh sách. Người thực hiện và người duyệt phải là thành viên đang hoạt động của dự án, có thể khác phòng.
3. Xem lại. Nếu bạn thêm giấy phép ngoài mẫu, bỏ mục tùy chọn của mẫu, hoặc bổ sung giấy phép vào nhóm đã có, trang liệt kê các thay đổi và bắt buộc nhập lý do. Bấm **Gắn hồ sơ**. Trạng thái hợp đồng không đổi.

Lần xác nhận đầu tạo một nhóm công việc Pháp lý cho Dự án. Hợp đồng sau của cùng dự án dùng lại nhóm này, không tạo trùng giấy phép. Người có quyền **Quản lý checklist pháp lý** và xem được dự án có thể dùng **Thiết lập Pháp lý** trong màn hình Pháp lý. Dự án chưa có thành viên giữ vai trò Pháp lý thì trình hướng dẫn báo ngay và dẫn tới đội dự án.

- Giấy phép đã có vẫn chọn được làm tiền nhiệm khi thêm giấy phép mới. Thiết lập phải dựa trên phiên bản mới nhất của nhóm. Đổi ngày hoặc trưởng nhóm được ghi lịch sử.
- Nhóm Hoàn thành hoặc Đã hủy không nhận thay đổi thiết lập. Hợp đồng khác có thể dùng lại nhóm Hoàn thành đã áp mẫu mà không đổi mẫu, trưởng nhóm, ngày, công việc; nhóm Đã hủy không dùng lại được.
- Dòng giấy phép thuộc nhóm Pháp lý không tạo hay tạo lại riêng được. Đổi phân công và lịch qua nhóm công việc.
- **Bỏ giấy phép khỏi danh mục** (chi tiết giấy phép, người có quyền **Quản lý checklist pháp lý**): chỉ bỏ được mục tùy chọn chưa chuẩn bị, chưa có tệp trên giấy phép hoặc công việc liên kết, chưa từng xin miễn và công việc chưa bắt đầu. Nhập lý do rồi xác nhận; lịch sử được giữ, công việc liên kết chuyển Đã hủy. Giấy phép đang chặn khởi công không bỏ được, chỉ xin miễn (mục 3.3.3).

**Mẫu checklist pháp lý** (tab cùng tên trong màn hình Pháp lý):

1. Pháp lý/Admin soạn mã, tên và phạm vi bằng tiếng Việt, chọn **Loại công trình**, **Quy mô công trình** (để trống là áp cho mọi giá trị) và **Mức ưu tiên**, chọn loại giấy phép và đánh dấu mục bắt buộc. ADMIN sửa danh sách loại và quy mô ở **Danh mục**. Hệ thống có sẵn bốn bản nháp (nhà xưởng trong khu công nghiệp, nhà xưởng ngoài khu công nghiệp, nhà ở, công trình công cộng) với mọi giấy phép là tùy chọn để Pháp lý sửa. Bản tiếng Anh, Trung, Nhật nhập ở **Quản trị → Dịch nội dung → Mẫu checklist pháp lý**; khi chưa dịch, các ngôn ngữ đó hiển thị tiếng Việt.
2. Người duyệt kiểm từng mục và phạm vi rồi chọn **Duyệt và xuất bản**. Thao tác này ghi người duyệt và thời điểm. Người soạn/sửa không tự xuất bản được, kể cả Admin.
3. Mẫu đã xuất bản không sửa được. **Soạn phiên bản mới** để sửa, bản dịch đã lưu đi theo phiên bản mới; **Ngừng áp dụng mới** giữ nguyên các dự án đã dùng. Chỉ phiên bản xuất bản mới nhất được chọn cho dự án mới; ngừng áp dụng phiên bản đó thì bản cũ hơn không tự dùng lại, cần xuất bản phiên bản mới. Nếu một loại giấy phép bắt buộc bị tắt trong Danh mục, Pháp lý soạn phiên bản mới với các loại còn dùng được.

Mẫu ví dụ trong môi trường phát triển vẫn là Nháp, không phải ma trận pháp lý NICON đã duyệt. Người thiết lập tự chọn loại và quy mô công trình; hệ thống không tự suy từ dự án. Dự án cũ chưa có mẫu vẫn dùng được; PM/Admin có thể áp mẫu qua **Thiết lập Pháp lý**: tệp, tiến độ, lịch cũ và các giấy phép đã thuộc diện chặn khởi công được giữ lại. Mục còn thiếu được tạo hoặc liên kết. Bạn không thể đổi mẫu đã áp. Bạn có thể yêu cầu miễn từng giấy phép khi khởi công (mục 3.3.3). Mục bắt buộc trong checklist chỉ chặn mốc khởi công (xem **Giấy phép chặn khởi công**), không tự động là điều kiện cho mọi giai đoạn thi công.

**Danh mục giấy phép** (cuối tab Mẫu checklist pháp lý): mỗi loại giấy phép có hồ sơ cần nộp và thời gian xử lý chuẩn. Người có quyền **Soạn mẫu checklist pháp lý** bấm **Sửa** để điền. Nếu người khác vừa cập nhật, tải lại trang và kiểm tra nội dung mới trước khi sửa. Bản dịch nhập ở **Quản trị → Dịch nội dung**. Trình hướng dẫn gắn hồ sơ hiện hai thông tin này dưới từng giấy phép.

Khi gặp lỗi dữ liệu cũ, làm mới để xem bản mới nhất (dữ liệu đã nhập được giữ). Trong trình soạn mẫu, xem định nghĩa hiện tại và xác nhận phiên bản mới nhất trước khi lưu lại.

#### 3.3.2 Theo dõi giấy phép

Theo dõi giấy phép xây dựng (GPXD), PCCC, cấp điện, cấp nước, vỉa hè, môi trường, an toàn, hoàn công và các loại đã cấu hình: trạng thái, cơ quan cấp, người phụ trách, ngày nộp, ngày cấp, hạn, hạn mục tiêu, ghi chú. Các tab **Quá hạn**, **Sắp đến hạn**, **Sắp hết hạn** hiện kèm số lượng (tab không có giấy phép nào thì ẩn; đang lọc theo dự án thì chỉ đếm dự án đó). **Bộ lọc** có dự án, loại, trạng thái, người thực hiện, người duyệt.

Mỗi dòng ghi việc cần làm tiếp theo trạng thái: gia hạn, bổ sung hồ sơ, nộp hồ sơ, chờ cơ quan thẩm định, hoặc còn hiệu lực đến ngày nào. Bấm tên giấy phép để xem chi tiết: cảnh báo hạn, tệp hồ sơ và giấy phép đã cấp, công việc nội bộ, lịch sử. Người có quyền cập nhật tải tệp ngay tại đây, ở bất kỳ trạng thái nào; tải giấy phép đã cấp cần thêm quyền đánh dấu đã cấp.

**Cập nhật** mở hộp thoại cập nhật giấy phép. Ô **Trạng thái** chỉ có các trạng thái chuyển được từ trạng thái hiện tại; hộp thoại chỉ hiện các trường trạng thái đó cần và ghi rõ còn thiếu gì. Người thực hiện và hạn nộp của giấy phép có công việc liên kết được đổi ở nhóm công việc Pháp lý.

| Trạng thái với cơ quan | Điều kiện |
|---|---|
| Chưa chuẩn bị, Đang chuẩn bị | — |
| Đã nộp, Đang thẩm định, Bổ sung hồ sơ, Bị từ chối | Đã tải bộ hồ sơ nộp và ghi ngày nộp |
| Đã cấp | Đã tải giấy phép và ghi ngày cấp |
| Hết hạn | — |

Trạng thái với cơ quan và trạng thái công việc nội bộ tách nhau. Chỉ khi giấy phép **Đã cấp**, người thực hiện mới gửi công việc liên kết là Hoàn thành. Người duyệt xác nhận hoặc trả lại kèm lý do bắt buộc; trả lại công việc không đổi trạng thái với cơ quan.

**Cơ quan yêu cầu bổ sung hồ sơ.** Khi chuyển giấy phép sang **Bổ sung hồ sơ**, Pháp lý ghi nội dung cơ quan yêu cầu và chọn có cần sửa bản vẽ hay không.
- Chọn không: chỉ đổi trạng thái, không tạo việc.
- Chọn có: nhập hạn sửa bản vẽ và chọn người thiết kế trong đội dự án. Hệ thống tạo một việc cho phòng Thiết kế, gắn dự án và giấy phép. Người thiết kế thấy việc trong **Việc của tôi**. Khi lập Rev mới cho bản vẽ, họ chọn lý do "cơ quan nhà nước yêu cầu".
- Đội dự án chưa có người thiết kế: để trống ô người thiết kế. Việc vào **Hàng chờ phân người của Thiết kế** (mở từ trang RFI) của Trưởng bộ phận Thiết kế, để chọn người.
- Người phụ trách giấy phép xác nhận việc xong và nhận thông báo khi người thiết kế báo xong. Giấy phép cần có người phụ trách, và người đó không thể là người thiết kế của việc.
- Trạng thái giấy phép không tự đổi khi việc xong: Pháp lý nộp lại rồi mới cập nhật. Nếu hệ thống không tạo được việc thì trạng thái giấy phép cũng không đổi.

Mỗi giấy phép hiện **Số lần bị trả**: số lần chuyển sang Bổ sung hồ sơ hoặc Bị từ chối. Bị từ chối là trả lời của cơ quan nên chỉ chọn được sau khi đã nộp. Giấy phép đã bị trả không tính là đạt lần nộp đầu trong KPI Pháp lý; bằng chứng KPI hiện số lần bị trả của từng giấy phép.

#### 3.3.3 Miễn áp dụng giấy phép khi khởi công

Bạn có thể yêu cầu miễn khi giấy phép chưa được cấp hoặc đã hết hạn và đang chặn khởi công. Việc miễn chỉ áp dụng cho mốc khởi công. Trạng thái giấy phép với cơ quan cấp vẫn giữ nguyên.

1. Người có quyền quản lý giấy phép và xem được dự án mở **Pháp lý → Giấy phép**, bấm tên giấy phép rồi tìm mục **Miễn áp dụng khi khởi công**. Ghi rõ căn cứ miễn hoặc lý do giấy phép không áp dụng cho công trình. Bấm **Gửi yêu cầu miễn**. Mỗi lý do hoặc ghi chú dài tối đa 1.000 ký tự.
2. Người có quyền duyệt miễn và xem được dự án mở yêu cầu từ email hoặc **Chờ tôi duyệt**. Theo phân quyền mặc định, Ban Giám đốc duyệt miễn. Người gửi và người phụ trách giấy phép không được duyệt hoặc từ chối. Nếu giấy phép có công việc Pháp lý liên kết, người thực hiện công việc đó là người phụ trách.
3. Nếu đồng ý, bấm **Duyệt** và xác nhận. Giấy phép này không còn chặn khởi công. Nếu không đồng ý, ghi lý do rồi bấm **Từ chối**. Người gửi nhận kết quả qua email.

Mỗi giấy phép chỉ có một yêu cầu đang chờ hoặc đã được duyệt. Trong lúc chờ, giấy phép vẫn chặn khởi công. Nếu hệ thống báo chưa có người đủ điều kiện duyệt, hãy nhờ quản trị viên kiểm tra quyền và phạm vi dự án.

- Khi yêu cầu còn chờ, người có quyền quản lý giấy phép bấm **Rút yêu cầu** rồi xác nhận. Không cần ghi lý do.
- Khi yêu cầu đã được duyệt, người có quyền quản lý giấy phép hoặc duyệt miễn nhập lý do, bấm **Thu hồi miễn** rồi xác nhận. Hệ thống kiểm tra lại giấy phép khi khởi công.

Người gửi nhận email khi có người rút yêu cầu hoặc thu hồi miễn. Nếu ngày hết hạn thay đổi hoặc giấy phép chuyển sang trạng thái khác **Hết hạn**, yêu cầu đang chờ hoặc đã duyệt hết hiệu lực. Hệ thống ghi lịch sử và không gửi email cho thay đổi này. Bạn có thể gửi lại nếu giấy phép vẫn chặn khởi công.

Sau khi dự án khởi công, bạn chỉ xem được yêu cầu. Bạn không thể gửi mới, duyệt, từ chối, rút hoặc thu hồi. Hệ thống giữ lại lý do, người gửi, người duyệt và thời điểm của từng yêu cầu miễn đã duyệt lúc khởi công.

### 3.4 Thi công và Nghiệm thu

**Bản PDF của hồ sơ đã khóa.** Khi nhật ký công trường được xác nhận, biên bản nghiệm thu được duyệt, hồ sơ QA/QC được chủ đầu tư chấp nhận, vi phạm ATLĐ được đóng, đợt khối lượng được Phòng CM duyệt hoặc biên bản bàn giao được hoàn tất, hệ thống tự tạo một bản PDF tiếng Việt trong **Tài liệu dự án**, đúng thư mục và chờ lên Drive. Không phải bấm xuất.

- Tên tệp có mã Dự án, mã biểu mẫu, mã hồ sơ và số phiên bản, ví dụ `PJ-001_BB-05_NK-20261224-12_v1.pdf`.
- Mở lại rồi khóa lại, hoặc đính chính vi phạm đã đóng, thêm bản mới. Bản cũ còn nguyên.
- Chỉ người có quyền xem loại hồ sơ đó mới thấy và tải được bản PDF.
- Bản PDF là bản lưu nội dung lúc khóa. Đây chưa phải mẫu ISO để ký. Bản PDF đợt khối lượng ghi rõ Phòng CM đã duyệt: đây chưa phải bản chủ đầu tư ký, và đợt với thầu phụ chưa có bước PM duyệt trên hệ thống.
- Bản PDF vi phạm ATLĐ không in số tiền phạt và số quyết định phạt. Nếu chỉ sửa hai mục này, bản mới chỉ khác ở lý do sửa.
- Bản PDF không xóa hay thay được ở màn hình tài liệu. Xóa vĩnh viễn hồ sơ thì các bản PDF bị xóa theo.
- Nếu không tạo được PDF thì hồ sơ chưa được khóa. Thử lại, hoặc báo quản trị viên kiểm tra nơi lưu tệp trên máy chủ.
- Phiếu nhập kho, phiếu xuất kho (khi ghi sổ và khi đảo) và phiếu điều chuyển thiết bị (khi người nhận xác nhận) cũng tự có bản PDF mã BB-09 trong thư mục `06_CungUng`. Phiếu điều chuyển giữa hai Dự án cho mỗi Dự án một bản; máy đi hoặc về kho công ty thì chỉ Dự án ở đầu kia có bản. Phiếu kho không in đơn giá. Người thấy được tệp phải thuộc đội Dự án (hoặc được xem mọi Dự án) và có quyền xem kho (phiếu kho) hoặc xem thiết bị (phiếu điều chuyển). Nếu không tạo được PDF thì phiếu chưa được ghi sổ, đảo hay xác nhận.
- Đánh giá nhà cung cấp, thầu phụ được quản lý dự án duyệt tự có bản PDF mã BB-10 trong thư mục `06_CungUng`; người đọc cần quyền xem đánh giá nhà cung cấp và thuộc đội Dự án (hoặc được xem mọi Dự án). Bản bị từ chối không có PDF. Không tạo được PDF thì bản đánh giá vẫn ở trạng thái đã gửi. Duyệt lần đánh giá mới tạo thêm PDF, PDF cũ giữ nguyên; bản duyệt trước khi có tính năng này không được tạo bù. Khi quản trị viên bật quyền thư mục Drive, thành viên không có quyền xem đánh giá nhà cung cấp không còn được cấp thư mục `06_CungUng` có tệp này.
- Phiếu ghi sổ hoặc xác nhận trước khi có tính năng này không được tạo bù.

**Sơ đồ luồng chính.** Chỉ vẽ phần đã có trong hệ thống. Quy tắc chi tiết nằm ở `specs/005-construction/spec.md`.

*Hai giai đoạn: chuẩn bị rồi thi công*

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

*Biên bản nghiệm thu từng phần*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> BanNhap
  BanNhap --> ChoDuyet: Gửi
  ChoDuyet --> DaDuyet: Duyệt, người duyệt<br/>khác người lập và<br/>người gửi
  ChoDuyet --> BiTuChoi: Từ chối, người gửi<br/>nhận thông báo
  BiTuChoi --> ChoDuyet: Sửa rồi gửi lại
  DaDuyet --> [*]: Khóa

  state "Bản nháp" as BanNhap
  state "Chờ duyệt" as ChoDuyet
  state "Đã duyệt" as DaDuyet
  state "Bị từ chối" as BiTuChoi
```

*Baseline, tiến độ thực tế và cảnh báo chậm*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["CM lập baseline: tỷ trọng<br/>công việc lá cộng đúng<br/>100%"] --> B["Gửi PM duyệt, người lập<br/>không tự duyệt"]
  B --> C["Baseline đã công bố"]
  C -->|"Sửa: tạo phiên bản<br/>mới, PM duyệt lại"| B
  C --> D["Chỉ huy trưởng nhập % thực<br/>tế"]
  D --> E{"Độ chậm = % kế hoạch trừ %<br/>thực tế, so với ngưỡng"}
  E -->|"Bằng hoặc dưới ngưỡng,<br/>mặc định 5 điểm"| F["Bình thường"]
  E -->|"Vượt ngưỡng"| G["Cảnh báo đỏ: bắt buộc giải<br/>trình, kế hoạch khắc phục,<br/>hạn"]
```

*Kế hoạch cuốn chiếu 2 tuần*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Người có quyền quản lý mở<br/>tab Kế hoạch công việc"] --> B{"Dự án có tiến độ CM đã<br/>công bố?"}
  B -->|"Chưa"| X["Chưa lập được: nhờ Phòng<br/>CM công bố tiến độ"]
  B -->|"Có"| C{"Kế hoạch gần nhất còn dòng<br/>chậm thiếu nguyên nhân?"}
  C -->|"Còn"| Y["Từ chối và nêu các dòng<br/>thiếu"]
  C -->|"Không"| D["Lập kế hoạch tuần hiện<br/>tại: điền sẵn việc trong<br/>14 ngày và việc tuần trước<br/>chưa xong"]
  D --> E["Chọn người phụ trách, nhập<br/>% dự kiến tuần 1 và tuần<br/>2, vướng mắc"]
  E --> F["Tuần đang mở: độ lệch = %<br/>thực tế trừ % dự kiến tuần<br/>1, sửa được"]
```

*Đề xuất nguồn lực*

Bấm mã phiếu để mở trang phiếu. Đầu trang ghi trạng thái, đang chờ ai và lý do đề nghị. Dải bên dưới ghi khối lượng, ngày cần (còn hoặc trễ bao nhiêu ngày), hạng mục tiến độ và bàn giao. **Lịch sử trạng thái** ghi từng bước kèm người làm, thời điểm và ý kiến. Cột bên cạnh ghi dòng BOQ, người lập và người phụ trách. Chỉ người lập phiếu mới trình được phiếu.

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Gửi mới hoặc gửi lại"] --> B["Chọn Chỉ huy trưởng và người duyệt theo A"]
  B --> C{"Chỉ huy trưởng xác nhận?"}
  C -->|Trả về| A
  C -->|Vật tư đạt| D["Tạo MR chờ duyệt chi"]
  C -->|Máy hoặc nhân công đạt| E["Chờ PM hoặc Ban giám đốc duyệt chi"]
  E -->|Trả về| A
  E -->|Đạt| F["Chuyển Cung ứng để gắn hợp đồng"]
  G["Phiếu đã gửi trước khi đổi luồng"] --> H["Phòng CM duyệt theo luồng cũ"]
  H --> D
  H --> F
```

Hệ thống lưu giá trị và hạn mức A lúc gửi. Phiếu đã gửi giữ luồng cũ đến khi kết thúc hoặc được trả về cho lần gửi mới. Một đề xuất máy hoặc nhân công đã duyệt gắn một hợp đồng đầu vào.

*Nhật ký công trường*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Nhap
  Nhap --> DaGui: BCH gửi
  DaGui --> DaXacNhan: Người xác nhận khác<br/>người lập và người gửi
  DaGui --> Nhap: Mở lại
  DaXacNhan --> Nhap: Mở lại

  state "Nháp" as Nhap
  state "Đã gửi" as DaGui
  state "Đã xác nhận" as DaXacNhan
```

**Ảnh, video và ghim lỗi trên bản vẽ**: mở một lỗi trong danh sách.

- Thêm ảnh JPG, PNG hoặc video MP4, MOV, tối đa 100 MB mỗi tệp. Ảnh JPG lớn hơn 1 MB được thu nhỏ trước khi tải lên. Mất mạng khi tải thì chọn tải lại; tệp không bị nhân đôi. Nếu lỗi đã được mở lại sau khi bạn mở màn hình, hệ thống yêu cầu tải lại trang.
- Ghim lỗi: chọn bản vẽ IFC đang hiệu lực của Dự án, bấm vào vị trí lỗi rồi lưu. Bản vẽ có Rev mới thì ghim cũ vẫn mở trên đúng bản đã ghim.
- Ảnh, video và ghim được giữ theo từng lần mở lại, không sửa và không xóa. Lỗi đã có ảnh, video hoặc ghim thì không xóa vĩnh viễn được. Với lỗi ghi nhầm, người có quyền quản lý và xác nhận lỗi có thể bấm **Huỷ lỗi** theo mục 3.4.6 để giữ lỗi trong danh sách và biên bản BB-12. Muốn lưu trữ thì xem mục 3.4.13. Khi tạo biên bản BB-12, hệ thống bỏ qua lỗi đã lưu trữ. Bản PDF đã khóa giữ nguyên nội dung. Hồ sơ thiết kế còn ghim trên bản vẽ thì không xóa được, hãy đóng hồ sơ kèm lý do. Không ghim được trên tệp DWG.
- Lỗi Đã xác nhận hoặc Đã huỷ không nhận thêm. Lỗi Đã xác nhận thì mở lại trước khi bổ sung; lỗi Đã huỷ không mở lại được, hãy tạo lỗi mới.

*Punchlist*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Mo
  Mo --> DangXuLy
  DangXuLy --> DaSua
  DaSua --> DaXacNhan: Người có quyền xác<br/>nhận, phải phân loại<br/>nguyên nhân gốc
  DaSua --> Mo: Mở lại, tăng số lần mở<br/>lại
  Mo --> DaHuy: Người có quyền xác nhận lỗi
  DangXuLy --> DaHuy: Người có quyền xác nhận lỗi
  DaSua --> DaHuy: Người có quyền xác nhận lỗi

  state "Mở" as Mo
  state "Đang xử lý" as DangXuLy
  state "Đã sửa" as DaSua
  state "Đã xác nhận" as DaXacNhan
  state "Đã huỷ" as DaHuy
```

*Hồ sơ bàn giao*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Bản nháp"] --> B{"Cả Dự án đủ điều kiện sẵn<br/>sàng?"}
  B -->|"Thiếu nghiệm thu từng<br/>phần đã duyệt, hoàn<br/>công chưa duyệt hết,<br/>còn punchlist, chạy<br/>thử hoặc checklist<br/>chưa xong"| C["Server từ chối"]
  C --> A
  B -->|"Đủ"| D["Sẵn sàng bàn giao"]
  D -->|"Chủ đầu tư trả lại,<br/>kèm lý do"| R["Chủ đầu tư trả lại:<br/>sửa được"]
  R -->|"Gửi lại, kiểm lại"| B
  D --> E["Hoàn tất bàn giao: cần<br/>người ký và quyền hoàn tất"]
  E --> F["Đã bàn giao"]
  F --> G["Mở lại"]
```

*Sổ shop drawing*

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

*Hồ sơ QA/QC*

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

  state "Nháp" as Nhap
  state "Chờ CHT kiểm tra" as ChoCht
  state "Chờ Phòng CM" as ChoCm
  state "Đạt nội bộ" as DatNoiBo
  state "Chờ chủ đầu tư" as ChoCdt
  state "Chủ đầu tư đã nghiệm thu" as DaNghiemThu
```

*Trình duyệt mẫu vật tư*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Nhap: Lập phiếu
  Nhap --> DaTrinh: Trình kèm 1 đến 10<br/>tệp, ngày trình, nơi<br/>nhận, ngày cần có ý<br/>kiến
  Nhap --> DaHuy: Hủy kèm lý do
  DaTrinh --> Dat: Ghi Đạt kèm ngày và<br/>bản xác nhận
  DaTrinh --> DatYKien: Ghi Đạt có ý kiến kèm<br/>ngày, bản xác nhận và<br/>ý kiến
  DaTrinh --> KhongDat: Ghi Không đạt kèm<br/>ngày, bản xác nhận và<br/>ý kiến
  KhongDat --> DaTrinh: Trình lại, lần trình<br/>mới trên cùng phiếu

  state "Nháp" as Nhap
  state "Đã trình chủ đầu tư" as DaTrinh
  state "Đạt" as Dat
  state "Đạt có ý kiến" as DatYKien
  state "Không đạt" as KhongDat
  state "Đã hủy" as DaHuy
```

*Phiếu gia hạn tiến độ*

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

Mục tiêu: quản lý công trường, kiểm soát chất lượng, tiến độ và an toàn từng giai đoạn.

#### 3.4.0 Phân vai Phòng CM và Ban chỉ huy công trường

NICON tách việc giữa **Phòng CM** ở văn phòng và **Ban chỉ huy công trường (BCH)** tại công trình. Mỗi dự án có BCH riêng; một người có thể tham gia nhiều dự án.

**Menu Thi công**

| Khu vực | Mục |
|---|---|
| **Ban chỉ huy công trường** | **Vận hành công trường**, **Tiến độ**, **Khối lượng và chi phí**, **Chất lượng (QA/QC)**, **An toàn** |
| **Phòng CM** | **Tiến độ**; **Khối lượng và chi phí**; **Chất lượng**; **An toàn**; **Hợp đồng** |

Mỗi mục mở tab đầu tiên bạn có quyền xem. **Vận hành công trường** mở Tổ chức công trường, Kế hoạch công việc, Nhật ký công trường và Đề xuất nguồn lực theo thứ tự đó. **An toàn** mở Kế hoạch an toàn và Vi phạm an toàn. Mở một dự án từ danh sách để xem chi tiết. Bấm **Tất cả dự án** để quay lại.

Trong **Tổ chức công trường**, tải sơ đồ và xem danh bạ của đội dự án. Bấm số điện thoại để gọi. Cập nhật thành viên ở **Đội dự án**. Tab **Kế hoạch an toàn** cho biết tệp và trạng thái duyệt. Hai tab lấy tệp từ bản chuẩn bị đã công bố gần nhất, kể cả khi Phòng CM đang sửa bản nháp mới. Nếu thiếu tệp, nhờ Phòng CM bổ sung và công bố bản chuẩn bị.

Trong **Phòng CM → Tiến độ**, chọn dự án để mở Kế hoạch tiến độ hoặc Kiểm soát tiến độ. Người có quyền xác nhận nhật ký vẫn dùng tab Nhật ký công trường ở đây. Phiếu gia hạn nằm ở tab Gia hạn tiến độ của Ban chỉ huy.

Trong sổ có nhiều dự án, lọc theo dự án rồi mở hồ sơ hoặc chọn **Mở trang làm việc của dự án**. Dùng nút quay lại để xem danh sách của dự án. Mở **Phòng CM → Tiến độ** để xác nhận nhật ký theo quyền đã cấp.

| BCH tại công trường | Phòng CM |
|---|---|
| Đề xuất vật tư, máy móc, nhân công; so với hạn mức BOQ | Duyệt mọi đề xuất trước khi chuyển Cung ứng; đề xuất vật tư được duyệt tự tạo yêu cầu vật tư (MR) |
| Nhật ký hằng ngày: thời tiết, nhân lực, thiết bị, tiến độ, sự cố, ảnh | Đối chiếu tiến độ với S-Curve kế hoạch; yêu cầu giải trình khi chậm |
| Hồ sơ QA/QC theo bản vẽ IFC; xử lý punchlist | Kiểm tra bằng chứng QA/QC, kiểm tra đột xuất, giám sát punchlist quá hạn |
| Ghi nhận HSE và vi phạm | Rà soát tuân thủ HSE, xử lý vi phạm |
| Đo khối lượng đầu ra (nghiệm thu với chủ đầu tư/tư vấn giám sát) và đầu vào (thanh toán thầu phụ/tổ đội) | Duyệt cấp 2 cả hai chiều QS, thẩm định VO |

**Quy tắc chung**

- Phòng CM làm việc trên chính hồ sơ BCH lập, không giữ bộ hồ sơ thứ hai. Mỗi khu vực CM hiện mọi trạng thái, không chỉ hàng chờ duyệt.
- CM tạo được hồ sơ thay BCH, và sửa, gửi được bản nháp do BCH lập nếu có quyền duyệt của phân hệ. Yêu cầu nguồn lực chỉ người lập gửi được, và phiếu bị trả về chỉ người lập sửa. Đợt QS chỉ người lập sửa và gửi. BCH chỉ làm trên bản nháp của mình.
- **Tách người lập và người duyệt:** người lập đề xuất vật tư, QS, hồ sơ QA/QC, vi phạm HSE hoặc VO không được tự duyệt độc lập hồ sơ đó. Nút Duyệt, Từ chối, Xác nhận, Đóng, Hoàn thành chỉ hiện với người duyệt, kể cả khi người lập là người của CM.
- Công việc thi công, lỗi Punch, vi phạm HSE, hồ sơ QA/QC, yêu cầu nguồn lực và đợt QS xóa bằng lưu trữ rồi mới xóa vĩnh viễn (mục 3.4.13). Hồ sơ thi công khác chỉ xóa hẳn bản nháp và bản bị từ chối; hồ sơ đã duyệt hoặc đóng thay đổi bằng thao tác trạng thái.
- Bản nháp hoặc dữ liệu chưa đồng bộ không được tính là bằng chứng duyệt hay KPI.

| Vai trò | Làm | Không được |
|---|---|---|
| PM Phòng CM | Công bố baseline; duyệt QA/QC, tiến độ, HSE, yêu cầu vật tư, QS, VO trên các dự án được giao | Tự duyệt hồ sơ mình lập |
| Chỉ huy trưởng | Điều hành công trường được giao; gửi và duyệt việc nội bộ BCH | Duyệt cấp 2 thay CM; xem toàn danh mục |
| Kỹ sư hiện trường / QA-QC | Nhật ký, bằng chứng chất lượng, kiểm tra theo IFC, xử lý punchlist | Duyệt QS, mở khóa ngân sách, duyệt thay CM |
| QS công trường | Lập đợt nghiệm thu khối lượng đầu ra/đầu vào; upload và gửi BOQ gốc của dự án | Duyệt thanh toán cuối, tự duyệt đợt QS của mình, duyệt BOQ |
| Cán bộ HSE | Ghi kiểm tra và vi phạm của công trường | Lưu trữ vi phạm đã báo cáo khi chưa có quyền xác nhận HSE, đóng vi phạm do chính mình lập hoặc khắc phục |
| Thủ kho | Nhập, xuất, cấp phát vật tư đã duyệt | Duyệt đề xuất nguồn lực, đổi hạn mức BOQ |
| Cung ứng / Kế toán | Xử lý phần đã duyệt chuyển sang phân hệ mình | Sửa bằng chứng thi công, bỏ qua bước duyệt của CM |
- Mọi lần chuyển trạng thái ghi người, thời điểm, ý kiến và phiên bản được xem.
- Dự án, khu vực và tab đang chọn được giữ trên URL.
- Hồ sơ chất lượng đồng bộ vào thư mục Drive `04_Thi_cong_Nghiem_thu`; hệ thống vẫn là nơi quyết định trạng thái, quyền và lịch sử.

**Giai đoạn chuẩn bị (sau khi ký hợp đồng D&B/thi công)**

1. Lập WBS, Gantt thi công, S-Curve kế hoạch, mốc và đường găng. Mỗi nhiệm vụ thi công trong một Dự án dùng một mã WBS riêng, kể cả khi nhiệm vụ đến từ các hồ sơ thiết kế khác nhau. Hai nhiệm vụ trùng mã thì hệ thống chưa cho lập tiến độ CM và nhắc sửa mã trong Nhiệm vụ thi công.
2. Lập tổ chức BCH: Chỉ huy trưởng, Kỹ sư hiện trường/QA-QC, QS công trường, Cán bộ HSE, Thủ kho.
3. Lập kế hoạch vật tư, máy móc, nhân công theo mốc; phối hợp Cung ứng chọn nhà cung cấp/thầu phụ.
4. Lập và khóa Ngân sách cơ sở (vật tư, nhân công, máy, chi phí BCH). Thay đổi sau đó cần duyệt, có lịch sử, và có VO nếu đổi phạm vi hoặc giá trị hợp đồng.

Ký hợp đồng mới chỉ bắt đầu giai đoạn chuẩn bị, chưa cho phép thi công. Hệ thống kiểm tra **Điều kiện khởi công** và lưu kết quả kèm người kiểm tra: IFC đã phát hành, giấy phép cần kiểm tra đã cấp và còn hạn hoặc đã được duyệt miễn, tiến độ cơ sở đã phát hành, kế hoạch BCH/nguồn lực đã duyệt, Ngân sách cơ sở đã khóa. Hai chứng từ luôn bắt buộc, CM không bỏ chọn được: BB-03 (kế hoạch chất lượng kèm quyết định thành lập BCH) và BB-04 (biên bản giao nhận và định vị mặt bằng). Biện pháp thi công và kế hoạch HSE chỉ bắt buộc khi CM đánh dấu bắt buộc cho phiên bản chuẩn bị đó (danh mục ISO của NICON chưa duyệt). Chưa có BB-04 thì Chỉ huy trưởng chưa tạo được nhật ký công trường đầu tiên của dự án: thông báo dẫn tới mục Điều kiện khởi công. Chỉ cần gắn BB-04, không cần đủ các điều kiện khác. Dự án đã có nhật ký vẫn ghi tiếp.

**Giấy phép chặn khởi công.** Nếu có giấy phép bắt buộc, hệ thống chỉ kiểm tra các giấy phép đó. Nếu không có mục bắt buộc, dự án cần ít nhất một giấy phép và hệ thống kiểm tra tất cả giấy phép. Mỗi giấy phép được kiểm tra phải đã cấp và còn hạn hoặc đã được duyệt miễn (mục 3.3.3). Giấy phép còn hiệu lực đến hết ngày hết hạn. Mục **Điều kiện chưa đạt** nêu tên giấy phép, lý do chưa đạt và cho biết yêu cầu miễn có đang chờ duyệt hay không. Người có quyền xem giấy phép bấm vào tên để mở hồ sơ.

**Mẫu QA/QC.** Mở **Phòng CM**, **Chất lượng**, mục **Mẫu kiểm tra QA/QC** (cần quyền quản lý mẫu QA/QC, thường là Phòng CM). Mỗi mã mẫu là một dòng, kèm trạng thái và phiên bản đang dùng, ví dụ **Đã phát hành · Phiên bản 2**; ô tìm kiếm lọc theo mã hoặc tên. **Tạo mẫu kiểm tra** thêm một biểu mẫu còn thiếu, ví dụ biểu mẫu lấy mẫu và thí nghiệm vật liệu (BB-06). **Tạo phiên bản mới** mở sẵn nội dung mẫu để sửa; mã mẫu giữ nguyên. Bản mới nằm trong khung **Bản nháp** ngay dưới dòng và chưa dùng được cho hồ sơ mới cho tới khi bấm **Phát hành mẫu**. Mẫu gốc chưa có tiêu chí đạt thì hộp thoại báo còn thiếu bao nhiêu hạng mục. Bản nháp có nút **Xoá**, cần nhập mã xác nhận. Phiên bản đã phát hành không sửa tại chỗ và không xóa được vì hồ sơ đã lập vẫn dùng nó; các phiên bản cũ nằm trong mục **Các phiên bản cũ**, mỗi bản có **Tạo từ bản này**. Phiên bản đã phát hành mới nhất là bản đang hiệu lực: hồ sơ mới chỉ chọn được bản này, hồ sơ đã lập giữ phiên bản cũ của nó.

**Bằng chứng QA/QC.** Nhập mã từng tài liệu dự án đang hoạt động và phân loại: biên bản nghiệm thu, mẫu, kết quả thí nghiệm, chứng chỉ vật liệu, nhật ký công trường, khác. Mỗi tài liệu chỉ xuất hiện một lần trong một hồ sơ. Bạn chỉ đính thêm được tài liệu mình được quyền xem, ở cả hồ sơ QA/QC, bản scan biên bản chủ đầu tư ký và đợt QS. Hệ thống không đoán loại từ tên tệp. Tài liệu phải có sẵn trong Tài liệu dự án. Mẫu QA/QC của dự án đã xuất bản và IFC đã phát hành vẫn áp dụng. Hệ thống có sẵn 19 mẫu nghiệm thu nội bộ (BB-07) đã phát hành, lấy từ biểu mẫu ISO I010-01 đến I010-19: đào đất, đổ bêtông, cốp pha, cốt thép, kết cấu thép, xây, tô trát, sơn, ốp lát. Mẫu nào dự án bắt buộc phải có thì chọn ở khung **Mẫu nghiệm thu bắt buộc** (đoạn dưới). Phòng CM sửa mẫu bằng cách tạo phiên bản mới; khởi động lại hoặc nâng cấp phần mềm không ghi đè hay nhân đôi mẫu. Mẫu lấy mẫu, thí nghiệm, nghiệm thu vật liệu (BB-06) và mẫu nghiệm thu với chủ đầu tư, theo giai đoạn, chạy thử chưa có vì NICON chưa gửi biểu mẫu nguồn. Mẫu ISO NICON mới gửi chưa được CM duyệt thành checklist bắt buộc theo loại dự án.

**Mẫu nghiệm thu bắt buộc.** Khi lập kế hoạch chất lượng (BB-03), PM hoặc Chỉ huy trưởng mở tab QA/QC, khung **Mẫu nghiệm thu bắt buộc**, bấm **Thêm mẫu bắt buộc** và đánh dấu các mẫu đã phát hành. Danh sách được duyệt cùng bản chuẩn bị khi dự án khởi công. Mẫu thêm sau khởi công chờ PM bấm **Duyệt mẫu**. Mẫu chưa duyệt bỏ khỏi danh sách được. Mẫu đã duyệt mà không áp dụng thì bấm **Ghi không áp dụng**, nhập lý do, rồi PM bấm **Duyệt không áp dụng**; PM không đồng ý thì bấm **Yêu cầu lại**. Khung này cảnh báo mẫu chưa có hồ sơ QA/QC đạt nội bộ. Khi còn mẫu thiếu, biên bản bàn giao không chuyển sang **Sẵn sàng bàn giao** được. Dự án không có danh sách đã duyệt chỉ nhận cảnh báo. Trước khi khởi công, mục chuẩn bị liệt kê các mẫu chờ duyệt. Sau khi bàn giao hoặc đã trình cổng 6, 7, danh sách không đổi được. Người chọn cần quyền **Chọn mẫu nghiệm thu bắt buộc**, người duyệt cần quyền **Duyệt mẫu nghiệm thu bắt buộc**.

**Nghiệm thu nội bộ rồi mời chủ đầu tư (hồ sơ QA/QC).** Hồ sơ đi qua sáu trạng thái: Nháp, Chờ CHT kiểm tra, Chờ Phòng CM, Đạt nội bộ, Chờ chủ đầu tư, chủ đầu tư đã nghiệm thu. KS QA/QC lập và gửi. Chỉ huy trưởng (CHT) của dự án, tức người quản lý công trường trong tiến độ kế hoạch mới nhất mà Phòng CM đã phát hành, kiểm tra đạt hoặc trả lại. Phòng CM duyệt hoặc trả lại. Dự án chưa có tiến độ kế hoạch phát hành thì chưa gửi được hồ sơ; hệ thống báo nhờ Phòng CM chọn CHT trước. Hồ sơ do chính CHT lập đi thẳng tới Phòng CM. Người lập hoặc người sửa gần nhất không tự kiểm tra hay duyệt hồ sơ của mình, và người đã kiểm tra hồ sơ ở vòng này không duyệt tiếp ở Phòng CM. Trả lại ở bước nào cũng phải ghi lý do, và hồ sơ lùi một bước: CHT trả thì về Nháp, Phòng CM trả thì về Chờ CHT kiểm tra (hồ sơ CHT lập thì về Nháp). Khi hồ sơ Đạt nội bộ, CHT bấm **Ghi ngày mời chủ đầu tư** và chọn ngày, không trước ngày Đạt nội bộ và không sau hôm nay. Khi chủ đầu tư trả lời, CHT bấm **Ghi kết quả chủ đầu tư**, chọn ngày và kết quả. Chủ đầu tư đạt cần bản scan biên bản đã ký, chọn từ Tài liệu dự án nên phải tải lên trước. Chủ đầu tư không đạt cần lý do, hồ sơ về Nháp để làm lại, và lịch sử giữ kết quả lần trước. Chủ đầu tư đã nghiệm thu thì hồ sơ khóa. Người đến lượt thấy hồ sơ ở tab **Chờ tôi duyệt**. Hồ sơ đã được Phòng CM duyệt trước đây nay là Đạt nội bộ; hồ sơ bị từ chối nay là Nháp, lý do cũ nằm trong lịch sử. Chỉ xóa được hồ sơ Nháp chưa từng gửi duyệt; hồ sơ đã có lịch sử xử lý thì giữ lại.
**Chuyển Cung ứng (một phần).** Mở ô **Máy và nhân công chờ gắn hợp đồng** từ Tổng quan. Chọn hồ sơ hoặc đổi bộ lọc trạng thái.

1. Ở **Dòng hợp đồng**, người có quyền xem hợp đồng mở **Sổ hợp đồng** của dự án (lối tắt này không cấp thêm quyền).
2. Cung ứng soạn hợp đồng đầu vào: chọn nhà cung cấp, loại, giá trị. Bản nháp không tự gắn hay tự ký.
3. Gắn hợp đồng vào đề xuất đã duyệt và lưu. Người quản lý hợp đồng có quyền hoàn tất ký. Nhiều đề xuất dùng chung một hợp đồng được; mỗi đề xuất một hợp đồng. Đổi hợp đồng chỉ trước khi xác nhận cung ứng.
4. Chọn một tài liệu dự án làm bằng chứng để xác nhận cung ứng. Hợp đồng chưa ký, tạm dừng, hủy hoặc đóng không cho xác nhận mới.

Xác nhận cung ứng không duyệt QS hay thanh toán, không tạo đề nghị thanh toán. Bằng chứng đang được tham chiếu không xóa được.

**Vi phạm an toàn (HSE).** Mở **Ban chỉ huy công trường → An toàn → Vi phạm an toàn HSE**.

1. Chỉ huy trưởng hoặc Kỹ sư hiện trường lập vi phạm, thêm ảnh hoặc video rồi **Gửi**. Gửi khi chưa có ảnh vẫn được, hệ thống chỉ nhắc.
2. Trưởng bộ phận Thi công (Phòng CM) **Xác nhận** hoặc **Từ chối** kèm lý do. Người lập và người gửi không tự xác nhận được.
3. Người khắc phục xong: thêm chứng minh khắc phục rồi **Ghi đã khắc phục**.
4. Phòng CM **Đóng** hồ sơ, hoặc bấm **Khắc phục chưa đạt** kèm lý do. Hồ sơ trở lại Đã xác nhận, giữ hạn cũ, người khắc phục nhận thông báo. Ảnh của lần trước còn xem được nhưng không tính.
5. Đóng khi lần khắc phục này chưa có ảnh: nhập lý do 3 đến 500 ký tự. Người lập, người gửi, người khắc phục và người ghi đã khắc phục không tự đóng được.

Ảnh, video đã thêm không xóa được. Vi phạm có ảnh chỉ lưu trữ, không xóa vĩnh viễn. Quá hạn khắc phục thì hồ sơ có nhãn cảnh báo.

**Tiền phạt thầu phụ.**

Nhân viên Phòng CM

1. Mở vi phạm đã xác nhận, chọn **Đề xuất phạt**. Chọn hợp đồng đầu vào đã ký. Nhập điều khoản phạt, điều khoản khấu trừ, mức phạt tối đa và số tiền theo tiền tệ của hợp đồng. Đính kèm bằng chứng.
2. Chọn **Gửi duyệt**, chọn người duyệt rồi gửi.
3. Sau khi duyệt, chọn **Ghi đã thông báo**. Nhập ngày gửi, hạn phản hồi và đính kèm thông báo đã gửi cho thầu phụ.
4. Nếu thầu phụ đồng ý bằng văn bản, chọn **Ghi thầu phụ đồng ý** và đính kèm văn bản đó. Nếu thầu phụ phản đối, chọn **Ghi tranh chấp** và nhập lý do.
5. Nếu ghi sai thông báo, chọn **Ghi lại thông báo** và nhập lý do. Ghi lại sẽ bỏ đồng ý cũ. Nếu đề nghị chờ duyệt, đã duyệt hoặc đã chi còn phân bổ khoản phạt, bạn không thể ghi lại.
6. Khi thầu phụ tự trả tiền, chọn **Tải tệp mới** trong mục tiền phạt để Kế toán có chứng từ ghi thu.

Người duyệt

1. Kiểm tra hợp đồng, số tiền và bằng chứng rồi chọn **Duyệt**.
2. Khi có kết quả tranh chấp, chọn **Ghi kết quả tranh chấp**. Nhập số tiền theo kết quả và đính kèm văn bản.

Kế toán phụ trách

1. Mở đề nghị thanh toán, kiểm tra khoản trừ hoặc hoàn và số thực chi.
2. Nếu cần giảm số trừ, chọn **Trừ ít hơn trong kỳ này**. Nhập mức trừ tối đa theo tiền tệ của đề nghị và lý do giảm trừ. Chọn **Xác nhận hợp lệ** khi số tiền đã đúng.
3. Nếu đề nghị báo khoản phạt cần kiểm tra lại, chọn **Tạo revision** và nhập lý do. Gửi lại phiên bản mới để kiểm tra và trình duyệt trước khi chi.
4. Mở vi phạm và chọn **Ghi khoản thu riêng**. Sau khi duyệt phạt, bạn có thể ghi thu ngay cả khi chưa thông báo nếu không có tranh chấp. Nhập số tiền, ngày thu thực tế và số chứng từ (1 đến 100 ký tự). Ngày thu phải thuộc kỳ chưa đóng và không sau hôm nay. Với ngoại tệ, kiểm tra tỷ giá sang VND. Chọn tệp chứng từ HSE đã tải lên. Chỉ ghi số đã thu trong phần còn lại sau khi trừ số các đề nghị chờ duyệt hoặc chờ chi đã giữ. Kế toán lập phiếu thu hoặc lấy giấy báo có bên ngoài Nihome.

Người có quyền đảo khoản thu

Mở **Điều khoản và lịch sử**, chọn **Đảo khoản thu riêng** ở dòng ghi sai. Chọn ngày đảo từ ngày thu đến hôm nay, trong kỳ chưa đóng. Nhập lý do từ 3 đến 500 ký tự. Mỗi lần thu chỉ đảo được một lần. Lịch sử giữ dòng gốc và thêm dòng số âm. Kế toán có thể dùng lại chứng từ. Không thể đảo khi vi phạm đã lưu trữ, đã hủy hoặc khoản phạt đang tranh chấp.

Muốn hủy vi phạm có khoản phạt đã duyệt, chọn **Ghi tranh chấp** kể cả khi đã thu đủ. Người duyệt ghi kết quả là 0 và đính kèm văn bản. Nếu đã thu tiền, cần hoàn hết số thu thừa trước khi hủy vi phạm.

**Sự cố và sự cố nghiêm trọng.** Khi lập hồ sơ, chọn Loại hồ sơ là **Sự cố**. Tích ít nhất một mục (có người chết, người bị thương nặng, sự cố máy, sự cố công trình, cháy nổ) thì đó là sự cố nghiêm trọng.

1. Chỉ cần thời điểm, vị trí, loại sự cố và mô tả ngắn. Bấm Lưu là hồ sơ được gửi ngay, PM, Chỉ huy trưởng, Ban giám đốc và Trưởng bộ phận Thi công nhận thông báo và email. Cảnh báo viết bằng ngôn ngữ người nhận đang dùng trong ứng dụng. Email lỗi thì bấm **Gửi lại cảnh báo** trên hồ sơ.
2. Cảnh báo nội bộ không thay khai báo theo pháp luật. Hồ sơ liệt kê việc phải khai báo, căn cứ và cơ quan nhận. Bấm **Ghi đã khai báo**, thêm tệp nếu có. Việc không thuộc diện thì PM của dự án ghi lý do. Quản trị viên sửa tên cơ quan nhận và căn cứ ở trang Bản dịch.
3. Thêm ảnh hiện trường bằng **Thêm ảnh hiện trường**.
4. Phòng CM xác nhận, người khắc phục ghi đã khắc phục và nguyên nhân, rồi Phòng CM đóng. Muốn đóng phải có nguyên nhân, biện pháp khắc phục và đủ việc khai báo. Có người chết hoặc bị thương nặng thì phải tải biên bản điều tra tai nạn lao động, hoặc PM ghi lý do không thuộc diện. Thiếu ảnh hiện trường (video không thay được) hoặc tệp chứng minh khắc phục thì nhập lý do. Đính chính hồ sơ đã đóng bị từ chối nếu làm hồ sơ hết đủ điều kiện đóng; loại sự cố phát sinh thêm thì lập hồ sơ sự cố mới.

**Kiểm soát CM theo hồ sơ nguồn.** Mở từ khu vực CM hoặc báo cáo dự án. Tách các hồ sơ QS đầu ra/đầu vào, QA/QC, HSE đã duyệt đang hiệu lực, có xem chi tiết theo quyền. Đây là tình trạng hiện tại, không phải ảnh chụp lịch sử hay tổng khối lượng; mỗi QS đã duyệt hiện số tiền và kỳ riêng. So sánh ngân sách chưa có.

**So sánh BOQ (khối lượng theo hợp đồng và khối lượng đã làm).** Mở QS công trường hoặc Phòng CM, mục Khối lượng và chi phí, chọn dự án rồi mở thẻ **So sánh BOQ**. Mỗi hạng mục (theo mã và đơn vị) hiện:

- **Khối lượng gốc**: theo BOQ hợp đồng đã chốt.
- **Khối lượng hiện hành**: khối lượng gốc cộng các phát sinh (VO) đã duyệt. Phần giảm luôn được tính, phần tăng chỉ được tính khi chủ đầu tư đã xác nhận. Phần tăng chưa xác nhận hiện ở cột riêng.
- **Đã làm**: theo các đợt QS đầu ra đã được PM duyệt (đợt theo luồng cũ: đã được Phòng CM duyệt), trong tháng chọn và lũy kế đến hết tháng đó. Cột **Chờ VO** không được cộng vào.
- **Tỷ lệ** trên khối lượng hiện hành và trên khối lượng gốc.

Tỷ lệ tổng tính theo trọng số khối lượng hiện hành nhân đơn giá, mỗi dòng tối đa 100%. Dòng không tính được (không có trong BOQ, không có khối lượng hoặc chưa có đơn giá) ghi rõ lý do. Khi chưa có đợt QS nào được duyệt, màn hình ghi **Chưa có số liệu**. Hai giá trị tiền chỉ hiện cho người có quyền xem BOQ. Khi các hợp đồng bán ra của dự án được tính theo BOQ hợp đồng khác nhau, chọn hợp đồng để xem từng bảng.

Bật **Chỉ hiện dòng cần xem** để giữ lại các dòng không có trong BOQ, có khối lượng hiện hành bằng 0 hoặc âm, thiếu đơn giá khi dòng khác có đơn giá, vượt BOQ hoặc có khối lượng chờ VO lớn hơn 0. Nếu bạn nhập từ khóa, các dòng còn phải khớp với từ khóa theo mã hoặc mô tả hạng mục.

Bấm **Đợt QS nguồn** trên dòng có số liệu để xem khối lượng từ từng đợt. Trong hộp thoại, bấm mã đợt để mở chi tiết đợt QS đó.

**Kế hoạch khối lượng (Phòng CM).** Cùng chỗ đó, mở thẻ **Kế hoạch khối lượng**. Người có quyền lập kế hoạch (mặc định PM và Trưởng bộ phận thi công) làm như sau:

1. Chọn tháng, nhập khối lượng dự kiến **làm trong tháng đó** cho từng hạng mục. Đổi tháng để nhập tiếp, số đã gõ được giữ lại.
2. Bấm **Lưu bản nháp**.
3. Bấm **Gửi PM duyệt**, ghi lý do, xem email sẽ gửi rồi gửi.

PM của dự án bấm **Duyệt kế hoạch** hoặc **Trả lại** kèm việc cần sửa. PM không lập kế hoạch của dự án mình duyệt, và người đã lập hay gửi không được duyệt. Người được PM ủy quyền cũng duyệt được. Đang chờ duyệt mà muốn sửa thì bấm **Rút lại**. Không dùng bản nháp nữa thì bấm **Bỏ bản nháp**.

Bản đã công bố không sửa được. Muốn đổi thì nhập số mới, lưu thành bản nháp và gửi duyệt lại; bản cũ vẫn dùng cho đến khi bản mới được duyệt và vẫn xem được ở **Các bản đã công bố**. Từ bản thứ hai, không sửa được các tháng đã qua. Tổng các tháng của một hạng mục không được vượt khối lượng hiện hành. Phần chưa làm của tháng đã qua hiện thành độ chậm, không lập lại vào tháng sau; khối lượng phát sinh cần VO.

Thẻ **So sánh BOQ** hiện thêm kế hoạch trong tháng, lũy kế, tỷ lệ và mức **Sớm** hoặc **Chậm** bằng tỷ lệ thực tế trừ tỷ lệ kế hoạch. Bảng theo tháng cho thấy gốc, kế hoạch và thực tế của cả BOQ; dòng chưa lập kế hoạch không vào tỷ lệ kế hoạch. Số so sánh này chỉ để theo dõi, không báo đỏ tiến độ. Giá trị tính theo đơn giá BOQ và chỉ hiện cho người có quyền xem BOQ.

**Duyệt đợt QS.** Đợt đầu vào và đầu ra đều qua hai bước, do ba người khác nhau: QS công trường lập, Phòng CM kiểm tra, PM của dự án duyệt.

1. QS công trường bấm **Trình Phòng CM**, chọn người kiểm tra của Phòng CM và PM của dự án, rồi bấm **Trình duyệt**.
2. Người kiểm tra mở **Việc của tôi → Chờ tôi duyệt**, bấm vào đợt rồi **Xác nhận đã kiểm tra** hoặc **Trả lại** kèm ý kiến.
3. PM mở đợt theo cùng cách và bấm **Duyệt đợt QS** hoặc **Trả lại**.

Đợt bị trả lại hiện **Trả lại để sửa** cùng lý do; người lập sửa rồi **Gửi lại**. Trước khi PM duyệt, hệ thống không cho ghi nhận đã gửi đợt đầu ra cho chủ đầu tư và không cho dùng đợt đầu vào làm căn cứ thanh toán thầu phụ. Đợt đã duyệt theo luồng cũ vẫn dùng được. Đợt đang chờ Phòng CM theo luồng cũ phải gửi lại; người lập sửa được đợt trước khi gửi. Người được ủy quyền duyệt thay được, trừ khi việc đó làm một người thực hiện cả hai bước.

- **Rút đợt**. Khi đợt chờ Phòng CM hoặc PM, người lập có thể bấm **Rút đợt** và nhập lý do. Người có quyền **Quản lý đợt QS** cũng có thể rút nếu người đã chọn chưa quyết định và không còn đủ điều kiện xử lý, kể cả PM chưa đến lượt. Nếu người đó chỉ nghỉ phép, hãy dùng duyệt thay.
- Đợt về **Nháp** và giữ lịch sử. Hệ thống xóa người đã chọn và kết quả kiểm, đồng thời giải phóng khối lượng đang giữ. Khi gửi lại, người lập chọn lại người kiểm tra và PM. Hệ thống kiểm lại BOQ.
- **Nhận lại đợt**. Nếu người lập bị khóa tài khoản, mất quyền xem hoặc lập đợt QS hay mất quyền vào dự án, QS khác có quyền lập đợt trong dự án có thể bấm **Nhận lại đợt** và nhập lý do. Áp dụng cho đợt nháp, đợt bị trả lại và đợt theo luồng cũ cần gửi lại. PM dự án không thể nhận lại. Người mới có thể sửa và gửi đợt. Mọi người từng lập đợt và người sửa cuối đều không được kiểm tra hoặc duyệt đợt, kể cả khi duyệt thay.
- Sau khi ghi nhận đã gửi chủ đầu tư, bạn không thể lưu trữ đợt. Muốn sửa, hãy lập đợt điều chỉnh hoặc đợt đảo.

Với hợp đồng thầu phụ hoặc hợp đồng cũ chưa phân loại, gắn đợt QS đầu vào đã duyệt khi đề nghị thanh toán theo khối lượng nghiệm thu. Xem cách gửi đề nghị không gắn QS ở mục 3.6.2.

Quản trị viên chọn vai trò cho hai bước ở **Cấu hình → Luồng duyệt**, luồng **Kiểm tra và duyệt đợt QS**. Luồng đang bật phải có đúng hai bước.

**Dự báo khối lượng còn cần (QS công trường).** Khi một hạng mục đã dùng từ 95% BOQ, mở trang chi tiết BOQ đã duyệt của dự án. Dòng đó ghi **Cần QS ghi dự báo**. Bấm **Ghi dự báo** và nhập khối lượng còn cần để làm xong hạng mục, gồm cả phần đang chờ VO. Đã dùng là số yêu cầu vật tư đang chờ hoặc đã duyệt và khối lượng BCH giữ, không phải khối lượng đã thi công. Nếu đã dùng cộng dự báo lớn hơn BOQ, dòng hiện số vượt để lập phát sinh (VO). Cần ghi lại khi đã dùng vượt tổng dự kiến hoặc BOQ của hạng mục đổi; lúc đó không có thông báo mới, chỉ trang BOQ hiện. **Lịch sử dự báo** xem được các lần ghi trước; không sửa hay xóa. Dự báo chỉ nhắc, không chặn yêu cầu vật tư. Khi dự báo hết hiệu lực, dòng ghi **Đã cũ**. PM và Mua hàng xem được nhưng mặc định không ghi được. Chỉ huy trưởng mặc định không xem được. ADMIN cấp quyền ở ma trận phân quyền; muốn ghi cần cả quyền xem BOQ và quyền ghi dự báo.

**Chưa triển khai (mục tiêu):**

- Cảnh báo đỏ khi chậm quá 5% so với S-Curve, có thể tái lập.
- Điều kiện thanh toán đầu vào: hợp đồng đầu vào đã ký + phiếu nhập kho hợp lệ (khi có vật tư) + QS đầu vào đã duyệt = đủ điều kiện để Kế toán xem xét. Đủ điều kiện không có nghĩa tự thanh toán; bằng chứng thiếu, lệch, bị đảo hoặc thay thế sẽ chặn. Ma trận chứng từ cho 4 loại gói và các khoản tạm ứng/đề nghị trước nhận hàng chờ FA/CM chốt.
- Ba cổng mobile cho BCH, nhật ký và hồ sơ QA/QC ngoại tuyến, mẫu ISO theo loại dự án, tự chuẩn bị khi ký hợp đồng.
- Theo làm rõ của NICON ngày 18/10/2026: danh mục CM gồm tiến độ, khối lượng (đầu ra/đầu vào tách riêng), giá trị thực hiện so dự toán, hồ sơ QA/QC và an toàn; sau khi CM duyệt máy/nhân công, Cung ứng ký và cấp cho công trường, FA thanh toán. Mẫu lấy từ bộ ISO NICON đã gửi (`docs/Nicon/ISO/`); chứng từ thanh toán còn thiếu chuyển FA. Các yêu cầu này đã xác nhận nhưng chưa có đầy đủ trên hệ thống.

Công việc thi công, nhật ký công trường, punchlist, nghiệm thu từng phần, hồ sơ hoàn công và bàn giao thuộc Dự án. Danh sách Thi công, BCH và CM mở sẵn trên mọi Dự án bạn có quyền xem. Nhập mã hoặc nội dung hồ sơ vào ô tìm kiếm. Chọn **Dự án** cạnh ô tìm kiếm để thu hẹp danh sách. Trên điện thoại, ô **Dự án** có thể nằm bên dưới. Trong các sổ có nút **Bộ lọc**, mở nút đó để chọn trạng thái. Đề xuất nguồn lực lọc thêm theo loại. Bấm mã đề xuất để mở trang chi tiết, xem khối lượng, bàn giao và lịch sử duyệt. Nút quay lại đưa bạn về danh sách đã mở. Dùng nút trang kế tiếp để xem thêm. Bấm vào hồ sơ để mở đúng Dự án. Khi lập hồ sơ mới hoặc làm việc với tiến độ chi tiết, chọn Dự án trước. Khi tạo các hồ sơ này, ô **Hồ sơ thiết kế nguồn** không bắt buộc và chỉ liệt kê Hồ sơ thiết kế của Dự án đó; Hồ sơ thiết kế nguồn không đổi được sau khi tạo; riêng lỗi punchlist chưa có thì người xác nhận gắn được một lần. Chỉ gắn được Hồ sơ thiết kế mà bạn xem được. Ô **Người phụ trách** của công việc và bàn giao, và **Người xử lý** của lỗi, chỉ liệt kê người thấy được Dự án; muốn giao cho người khác thì thêm họ vào đội Dự án trước. Người đã được giao rồi rời đội vẫn còn tên trên hồ sơ. Lỗi đã xác nhận muốn đổi nguyên nhân thì mở lại lỗi. Chỉ đội Dự án (PM, người tạo, thành viên đang hoạt động) và vai trò xem mọi Dự án thấy các hồ sơ này; người ngoài đội không còn thấy chúng. Xóa một Hồ sơ thiết kế chỉ gỡ liên kết: các hồ sơ thi công, kể cả tệp hoàn công, vẫn ở lại Dự án; xóa Dự án thì xóa chúng.

Hồ sơ thiết kế chưa gắn Dự án không lập được hồ sơ thi công mới: hệ thống báo "Hồ sơ thiết kế này chưa gắn Dự án". Mở Hồ sơ thiết kế, chọn **Sửa**, chọn Dự án (chỉ gắn được một lần, không đổi sang Dự án khác), rồi lập lại hồ sơ thi công.

#### 3.4.1 Tiến độ thi công

Mở **Phòng CM → Tiến độ**. Chọn Dự án (tìm theo mã hoặc tên; lựa chọn giữ trên URL).

Trang có hai tab công việc:

- **Kế hoạch tiến độ:** nơi duy nhất ở Phòng CM tạo, sửa, lưu trữ công việc thi công, đặt công việc trước, lập và gửi kế hoạch CM.
- **Kiểm soát tiến độ:** chỉ theo dõi danh sách, Gantt, S-Curve và độ chậm. Chỉ huy trưởng vẫn cập nhật % thực tế và giải trình chậm ở đây, người phụ trách vẫn đổi được mức ưu tiên việc của mình. Người có quyền quản lý công việc có nút **Mở trong Kế hoạch tiến độ** ở chi tiết công việc.

Người được chọn phụ trách công việc thi công phải có quyền xem công việc thi công. Sau khi có kế hoạch đã công bố, chỉ Chỉ huy trưởng được phân công mới đổi được % thực tế, ngày thực tế và trạng thái Hoàn thành. Chỉ huy trưởng nhập ngày bắt đầu và ngày hoàn thành thực tế cùng lúc với %; bỏ trống thì hệ thống lấy ngày đã ghi hoặc hôm nay. Công việc Hoàn thành tính 100%. Nếu người khác đã sửa công việc sau khi bạn mở, hệ thống không lưu đè: tải lại rồi sửa.

- **Trước khi có kế hoạch CM:** danh sách các bước chuẩn bị chỉ ra điều kiện CRM/WBS còn thiếu (phát hành tiến độ tổng, liên kết công việc với WBS, trách nhiệm CM/PM/công trường) và liên kết tới tiến độ tổng và các công việc chưa liên kết. Tiến độ tổng còn nháp chưa phải kế hoạch đã phát hành.
- **Lập kế hoạch CM:** người có quyền quản lý chuẩn bị CM tạo phiên bản, giao Chỉ huy trưởng cập nhật thực tế, xem trước email duyệt và gửi PM duyệt độc lập. PM được giao, hoặc người được PM ủy quyền, duyệt hoặc từ chối. Người lập và người gửi không duyệt được, kể cả khi được ủy quyền. Các phiên bản đã phát hành trước giữ trong lịch sử. Ô chọn phiên bản hiện khi đã có phiên bản lưu.
- **Cập nhật thực tế BCH:** Chỉ huy trưởng được giao cập nhật % của công việc lá WBS. Khi chênh lệch kế hoạch–thực tế vượt ngưỡng cấu hình, Chỉ huy trưởng phải nhập giải trình, kế hoạch khắc phục và hạn; CM ghi đánh giá riêng. Lưu lỗi thì số đã nhập vẫn còn để thử lại.
- **S-Curve:** dùng trọng số WBS (theo phạm vi, khối lượng hoặc độ phức tạp; không cần BOQ) và lịch làm việc đã khóa theo phiên bản. Ngày thiếu báo cáo hiện "chưa có", không tính là 0%. Biểu đồ tháng/năm dùng số cuối kỳ. **Xem số liệu biểu đồ** hiện dạng bảng. **Cách tính tiến độ và cảnh báo** giải thích cách tính và ngưỡng. **Chi tiết kế hoạch và lịch làm việc** hiện lý do kế hoạch và lịch đã khóa.
- **Điều kiện khởi công:** mở rộng trong Tiến độ. Mỗi mốc cơ sở đi kèm tài liệu chứng minh; yêu cầu bổ sung và kết quả kiểm tra (chỉ đọc) tách riêng. Lưu bằng thanh thao tác phía trên, rồi đánh giá. Việc khởi công vẫn do máy chủ kiểm tra.
- **Đổi hồ sơ khi đang thi công.** Trong Điều kiện khởi công, sửa tham chiếu hoặc chọn tệp thay thế. Giữ đủ các tệp đã có và các yêu cầu đã bật. Khi bật thêm yêu cầu, hãy gắn tài liệu tương ứng. Đổi nhân sự BCH ở Thành viên dự án. Chỉ đề nghị đổi hồ sơ BCH khi thay tài liệu.
- **Chọn lệnh phát sinh (VO).** Đổi tham chiếu hoặc tệp WBS hay ngân sách cần VO đã duyệt của dự án. Tiến độ cũng cần VO khi thêm, bỏ, gộp công việc có tỷ trọng hoặc đổi giữa công việc thường và mốc. Đổi ngày hoặc chia nhỏ việc dưới cùng nhánh mà giữ tổng tỷ trọng thì không cần VO. Có thể dùng lại VO cho nhiều bản. Khi VO đổi giá hợp đồng mà chủ đầu tư chưa xác nhận, bạn vẫn gửi và duyệt được.
- **Gửi PM duyệt.** Ghi lý do từ 3 đến 500 ký tự, bấm **Xem trước email gửi PM**, kiểm tra rồi bấm **Gửi PM duyệt thay đổi**. Mỗi dự án chỉ có một đề nghị chờ duyệt. Người có quyền quản lý chuẩn bị có thể bấm **Rút đề nghị thay đổi**. Tệp trong đề nghị được giữ trong thời gian chờ.
- **Duyệt thay đổi.** PM hoặc người được ủy quyền mở **Chờ tôi duyệt**, so sánh bản gốc với đề nghị và kiểm tra VO. Người gửi không tự duyệt được. Khi từ chối, hãy ghi lý do. Nếu dự án đổi PM khi đề nghị đang chờ, rút đề nghị rồi gửi lại. Bản mới có hiệu lực sau khi duyệt, giữ nguyên ngày khởi công và kết quả kiểm tra ban đầu. Xem lại các quyết định trong **Lịch sử thay đổi hồ sơ chuẩn bị**.
- Danh sách công việc thi công gồm WBS, giai đoạn, người phụ trách, ngày, % thực tế, phụ thuộc, cảnh báo quá hạn.

Thay đổi tiến độ cần có mạng. Gantt kéo thả, đổi độ dài và phóng to/thu nhỏ là mục tiêu.

**Bản vẽ thi công.** Mở một công việc ở **Phòng CM → Tiến độ → Kế hoạch tiến độ**, tìm mục **Bản vẽ thi công**. Người có quyền quản lý công việc chọn tối đa 200 bản vẽ IFC đã phát hành của cùng dự án rồi **Lưu liên kết bản vẽ** (lưu riêng, không đụng ngày/tiến độ). Bỏ chọn chỉ gỡ liên kết. Danh sách hiện mã, tên bản vẽ, đợt IFC và revision lúc phát hành; xem trước được nếu có tệp. Không có bản vẽ để chọn nghĩa là Thiết kế chưa phát hành IFC. Khi xung đột, làm mới mục bản vẽ và chọn lại. Chưa có tự thay revision.

#### 3.4.2 Nhật ký công trường

Mở **Ban chỉ huy công trường → Vận hành công trường → Nhật ký công trường**. Ghi thời tiết, nhân lực, thiết bị, vật tư, khối lượng hoàn thành, sự cố, ghi chú nội bộ.

| Trạng thái | Ý nghĩa |
|---|---|
| Nháp | Sửa được |
| Đã gửi | Chờ xác nhận |
| Đã xác nhận | Đã xác nhận |
| Đã lưu trữ | Chỉ xem. Có thể khôi phục trước hạn. |

Người lập hoặc người gửi nhật ký không tự xác nhận được. PM khác hoặc Phòng CM
xác nhận ở **Phòng CM → Tiến độ → Nhật ký**. Muốn sửa nhật ký Đã gửi hoặc Đã xác nhận,
mở lại về Nháp. Tải ảnh từ camera trên mobile chưa có.

Người có quyền lưu trữ có thể chọn **Lưu trữ nhật ký** hoặc chọn
nhiều dòng và bấm **Lưu trữ nhật ký đã chọn**. Nhập lý do từ 3 đến 500 ký tự.
Dòng chuyển từ **Đang dùng** sang **Lưu trữ**, có nhãn **Đã lưu trữ**, lý do và hạn khôi phục.

Nhật ký Nháp chỉ cần quyền lưu trữ hoặc khôi phục. Nhật ký Đã gửi hoặc Đã xác nhận
cần thêm quyền xác nhận nhật ký. Theo mặc định, vai trò quản lý nhật ký được lưu trữ và
khôi phục; chỉ Quản trị viên và Quản trị cấp cao được xóa vĩnh viễn.

Mở chi tiết trong **Lưu trữ** để khôi phục hoặc xóa vĩnh viễn nếu có quyền tương ứng.
**Khôi phục nhật ký** đưa bản ghi về trạng thái cũ. Nếu dự án đã có nhật ký đang dùng
cho cùng ngày, hãy lưu trữ bản đó trước. Hết hạn thì nhật ký chỉ còn để xem hoặc xóa
vĩnh viễn. Chọn **Xoá vĩnh viễn**, xem các dữ liệu bị ảnh hưởng rồi nhập đúng mã xác nhận.

Trong **Cài đặt → Giới hạn và duyệt**, người có quyền quản lý cài đặt có thể đổi
**Thời hạn khôi phục** từ 1 đến 365 ngày, mặc định 30 ngày. Thay đổi áp dụng cho
nhật ký, phụ lục, biên bản nghiệm thu, hoàn công, bàn giao lưu trữ và đầu việc phòng ban bị vô hiệu hóa sau khi lưu cài đặt. Nhật ký
hết hạn vẫn nằm trong danh sách lưu trữ.

#### 3.4.3 Nghiệm thu từng phần

Mở **Ban chỉ huy công trường → Chất lượng (QA/QC) → Nghiệm thu từng phần**. Tìm, lọc, sắp xếp theo dự án, công việc thi công, người phụ trách, ngày nghiệm thu, trạng thái. Hồ sơ gồm thành phần tham gia, kết quả, đường dẫn tài liệu/ảnh.

Trạng thái: Bản nháp → Chờ duyệt → Đã duyệt / Bị từ chối, hoặc Đã huỷ. Bị từ chối thì sửa và gửi lại; Đã duyệt và Đã huỷ bị khóa. Duyệt và từ chối làm ở **Phòng CM → Chất lượng → Nghiệm thu từng phần**, do PM, Design Manager, Trưởng bộ phận Thiết kế hoặc Trưởng bộ phận Thi công. PM, Design Manager và Trưởng bộ phận Thiết kế chỉ duyệt biên bản của Dự án mà họ ở trong đội. Người lập hoặc người gửi biên bản không tự duyệt hay tự từ chối được; khi bị từ chối, người gửi nhận thông báo. Trưởng bộ phận Thi công thấy mọi biên bản để duyệt nhưng không lập hay sửa biên bản. Mọi thành viên đội Dự án lập được biên bản. Không có quyền xem tất cả thì chỉ thấy biên bản của Dự án mình thuộc đội. Biên bản không xóa thẳng được mà lưu trữ (xem [Lưu trữ hồ sơ nghiệm thu, hoàn công và bàn giao](#3412-lưu-trữ-hồ-sơ-nghiệm-thu-hoàn-công-và-bàn-giao)).

#### 3.4.4 Bàn giao

Mở **Phòng CM → Chất lượng → Bàn giao dự án**. Mỗi Dự án có một hồ sơ bàn giao, dù Dự án có nhiều Hồ sơ thiết kế; không tạo hồ sơ thứ hai cho cùng một Dự án. Danh sách lọc theo dự án, người phụ trách, ngày dự kiến, trạng thái, mức độ sẵn sàng; xuất CSV.

Tạo/sửa hồ sơ ở trạng thái Nháp, Mở lại hoặc Chủ đầu tư trả lại: ngày dự kiến, người phụ trách, kết quả chạy thử, checklist, liên kết tài liệu và người ký. Liên kết phải là HTTP(S) hoặc đường dẫn nội bộ bắt đầu bằng một `/`; liên kết không an toàn chỉ hiện dạng chữ.

**Sẵn sàng bàn giao** được tính trên mọi hồ sơ của Dự án, từ mọi Hồ sơ thiết kế và cả hồ sơ không gắn Hồ sơ thiết kế, cần đủ:

1. Ít nhất một nghiệm thu từng phần đã duyệt.
2. Ít nhất một danh mục hoàn công bắt buộc đã cấu hình, và mọi danh mục bắt buộc đã duyệt. Chưa cấu hình danh mục bắt buộc thì luôn chưa sẵn sàng; quản trị viên phải cấu hình.
3. Không còn punchlist chưa xử lý.
4. Đã đánh dấu **Đã chạy thử liên động có tải, hoặc không áp dụng** và có ghi chú ít nhất 3 ký tự (kết quả chạy thử, hoặc lý do không áp dụng). Hồ sơ đã bàn giao trước đó không bị hỏi lại.
5. Mọi mục checklist bàn giao đã xong.

| Trạng thái | Ý nghĩa |
|---|---|
| Bản nháp | Đang chuẩn bị |
| Sẵn sàng bàn giao | Đủ điều kiện; quản lý có thể trả về Nháp, ghi Chủ đầu tư trả lại hoặc hủy |
| Chủ đầu tư trả lại | Chủ đầu tư chưa nhận; bắt buộc ghi lý do; sửa rồi gửi lại (kiểm lại mọi điều kiện) hoặc hủy |
| Đã bàn giao | Hoàn tất; khóa đến khi mở lại |
| Mở lại | Mở để sửa có kiểm soát |
| Đã huỷ | Ngừng |

Khi chủ đầu tư không nhận hồ sơ, mở hồ sơ đang Sẵn sàng bàn giao, bấm **Chủ đầu tư trả lại**, ghi lý do (ít nhất 3 ký tự). Sau khi đã ký thì dùng **Mở lại**.

Hoàn tất bàn giao cần quyền hoàn tất bàn giao và ít nhất một người ký; hệ thống ghi ngày bàn giao thực tế, người thao tác và lịch sử. Nếu người khác vừa sửa, tải lại rồi làm lại.

Quyền bàn giao tách thành: quyền mở màn hình bàn giao; quyền xem và xuất mọi dự án; quyền tạo và sửa trong phạm vi dự án của mình; quyền sửa mọi dự án; quyền hoàn tất. Xem tất cả không có nghĩa sửa tất cả. Chỉ PM của Dự án hoặc người có quyền xem mọi dự án đổi được người phụ trách. Không có quyền xem tất cả thì chỉ thấy hồ sơ bàn giao của Dự án mình thuộc đội. Chỉ lưu trữ được hồ sơ Bản nháp hoặc Đã huỷ; hồ sơ đã gửi, đã bàn giao hoặc đang mở lại phải huỷ trước.

#### 3.4.5 Hồ sơ hoàn công

Mở **Phòng CM → Chất lượng → Hồ sơ hoàn công**. Tìm, lọc, sắp xếp theo dự án, danh mục, trạng thái; xuất CSV toàn bộ danh sách đã lọc. Dòng tổng hợp trên danh sách hiện mức đủ danh mục bắt buộc của dự án.

Nhóm bắt buộc mặc định: bản vẽ hoàn công, biên bản nghiệm thu, báo cáo thí nghiệm, chứng chỉ bảo hành, tài liệu vận hành và bảo trì, hồ sơ pháp lý hoàn công (quyết định ủy quyền 22/12/2026). Dự án không có hồ sơ pháp lý phải nộp thì tải văn bản ghi "không áp dụng" vào nhóm đó và duyệt. Quản trị viên tắt được cờ bắt buộc ở trang danh mục hoàn công.

Trạng thái: Bản nháp → Chờ duyệt → Đã duyệt → Đã khóa, hoặc Đã huỷ. Đã duyệt và Đã khóa không sửa được. Mã không được trùng; tên tài liệu không được trùng giữa các hồ sơ đang dùng của một Dự án. Bấm **Khóa hồ sơ** để khóa bản đã duyệt. Bản đã khóa không lưu trữ được. Tự tổng hợp bản vẽ hoàn công và xuất gói hồ sơ là mục tiêu.

#### 3.4.6 Punchlist

Ghi lỗi tại công trường: mã, mô tả, vị trí (gõ chữ), mức độ, nguyên nhân, người thiết kế liên quan, người xử lý, hạn, cách xử lý, xác nhận, số lần mở lại.

Trạng thái: **Mở → Đang xử lý → Đã sửa → Đã xác nhận**. Có thể mở lại lỗi Đang xử lý, Đã sửa hoặc Đã xác nhận. **Trễ hạn** hiện khi quá hạn. Lỗi có nguyên nhân **Thiết kế** cần Hồ sơ thiết kế nguồn để chọn người thiết kế chịu trách nhiệm. Lỗi ghi nhận không có Hồ sơ thiết kế nguồn thì người xác nhận (Trưởng phòng CM hoặc PM) chọn Hồ sơ thiết kế nguồn của Dự án ngay khi xác nhận với nguyên nhân Thiết kế; chọn được một lần và không đổi sau đó. Lọc được theo khoảng hạn; Đã sửa và Đã xác nhận đếm riêng.

Người thấy được lỗi, có quyền quản lý (`construction.punch.manage`) và quyền **Xác nhận lỗi đã khắc phục** (`construction.punch.verify`), có thể bấm **Huỷ lỗi** khi lỗi đang Mở, Đang xử lý hoặc Đã sửa và chưa lưu trữ. Lỗi đã huỷ không chặn bàn giao. Quyết định theo ủy quyền ngày 28/12/2026.

**Chụp ảnh Punch khi mất mạng**

1. Khi có mạng, mở Nicon qua HTTPS. Đăng nhập bằng tài khoản có quyền xem và quản lý lỗi. Vào trang quản trị và cài ứng dụng từ trình đơn trình duyệt. Trên iPhone, chọn **Chia sẻ → Thêm vào MH chính**, rồi mở Nicon từ màn hình chính.
2. Mở **Ban chỉ huy công trường → Chất lượng (QA/QC) → Danh mục lỗi (Punchlist)**, chọn Dự án rồi bấm **Chuẩn bị Dự án để chụp ảnh** (trên điện thoại ở đầu tab, trên máy tính ở dưới bảng lỗi). Kiểm tra tên Dự án, giờ cập nhật và dòng **Sẵn sàng ngoại tuyến** trước khi đi đến nơi mất sóng.
3. Mở lại ứng dụng khi mất mạng. Chọn đúng Dự án, lỗi và lần mở. Nếu chưa có lỗi, để **Chưa gắn lỗi**. Bấm **Chụp ảnh** hoặc **Chọn ảnh**, rồi **Lưu ảnh và gửi khi có mạng**. Dùng JPG hoặc PNG tối đa 100 MB. Video, ghim bản vẽ và đổi trạng thái lỗi cần mạng.
4. Nếu có mạng trở lại khi đang chụp hoặc đã chọn ảnh, bạn vẫn cần bấm lưu. Đợi ảnh hiện **Chờ gửi**, **Chờ chọn lỗi để gắn ảnh** hoặc thông báo máy chủ đã nhận. Đầu trang cho biết ảnh cũ nhất đã chờ bao nhiêu phút, giờ hoặc ngày. **Rút ảnh khỏi hàng gửi** giữ ảnh trên máy để chọn lỗi sau.
5. Khi có mạng, mở Nicon và để ứng dụng chạy đến khi máy chủ nhận ảnh. Giờ chụp trên máy chỉ để tham khảo. Hệ thống ghi nhận theo giờ máy chủ. Tệp có thể vẫn đang đồng bộ lên Drive.

Trên trình duyệt cũ, nếu màn hình ngoại tuyến vẫn hiện sau khi bạn hủy chụp, các nút chọn Dự án cũng bị khóa cho đến khi bạn bấm **Thử lại**. Bạn không mất ảnh đã lưu.

**Ảnh chưa gắn hoặc lỗi đã mở lại.** Kiểm tra ảnh đã nhận để tránh gắn nhầm lần mở. Tạo lỗi khi có mạng nếu cần. Chuẩn bị Dự án hoặc bấm **Cập nhật danh sách lỗi**, chọn lỗi dưới ảnh chờ rồi **Gắn vào lỗi đã chọn**. Bạn cũng có thể **Lưu ra máy** hoặc xác nhận **Bỏ ảnh**.

**Mất quyền hoặc Dự án đã bị xóa.** Tìm ảnh theo giờ lưu ở đầu trang quản trị hoặc trên trang từ chối truy cập. Ứng dụng ẩn tên tệp, Dự án và lỗi. Bạn vẫn có thể **Lưu ra máy** hoặc xác nhận **Bỏ ảnh**. Khi có quyền trở lại, kiểm tra ảnh đã nhận rồi bấm **Thử gửi lại**.

**Máy không lưu được ảnh.** Khi có mạng và đã chọn lỗi, ứng dụng thử gửi trực tiếp. Giữ nguyên màn hình đến khi máy chủ nhận ảnh. Nếu chưa gửi được, kiểm tra mạng và dung lượng máy rồi thử lại trước khi đóng trang.

**Máy dùng chung.** Khi đăng xuất, ứng dụng thử gửi trước. Nếu còn ảnh, chọn **Thử gửi lại**, **Ở lại** hoặc **Đăng xuất và giữ ảnh**. Tài khoản khác chỉ thấy thông báo chung. Đăng nhập lại bằng tài khoản cũ khi có mạng để gửi tiếp. Chuẩn bị lại Dự án trước lần mất mạng sau. Ứng dụng không đặt hạn xóa ảnh chờ. Xóa dữ liệu trình duyệt hoặc hết dung lượng có thể làm mất ảnh. Nên lưu bản sao ảnh quan trọng.

#### 3.4.7 Xóa vĩnh viễn

Áp dụng cho mọi bản ghi gốc (dự án, khách hàng, hợp đồng, hồ sơ…). Nút **Xóa** của Dự án (ở từng hàng danh sách và ở trang chi tiết) và của hồ sơ thiết kế luôn hiện; nếu bạn chưa có quyền, bấm vào sẽ báo lý do và người cần nhờ thay vì mở hộp xóa.

Mục nào đang chặn xóa có liên kết tới nơi xử lý, mở ở tab mới: với phiếu kho, báo giá và vai trò, liên kết mở thẳng bản ghi đang chặn (tối đa ba); các mục khác mở trang danh sách (**Đi tới nơi xử lý**). Xóa dự án cũng xóa yêu cầu cổng đóng dự án, yêu cầu nguồn lực thi công, RFQ, mọi phiên bản BOQ (kể cả đã duyệt), dòng hợp đồng gắn với BOQ, yêu cầu vật tư, đánh giá nhà cung cấp, hồ sơ QA/QC, RFI, đợt QS và lệnh thay đổi (VO), và trả thiết bị của dự án về kho. Khiếu nại, hồ sơ trình duyệt công trường và mẫu vật liệu cũng bị xóa cùng tệp của chúng. Lần điều chuyển thiết bị đang chờ bị huỷ và người nhận được báo. Hợp đồng giữ giá trị nhưng mất dòng BOQ, báo giá giữ lại nhưng mất liên kết BOQ; Nhật ký hệ thống ghi lại từng việc kèm mã dự án. Chỉ sổ tài chính (thanh toán đã chốt, bút toán đã ghi), phiếu kho đã ghi sổ (kể cả của dự án khác dùng dòng của dự án này) và tệp chưa dọn được vẫn chặn xóa. Nếu cơ sở dữ liệu vẫn từ chối, hộp xóa nói nhóm dữ liệu còn tham chiếu. Xử lý xong, mở lại hộp xóa để kiểm tra lại. Mục chỉ gỡ được trên chính bản ghi, như trạng thái hồ sơ, không có liên kết.

1. Cần quyền và phạm vi phù hợp.
2. Mở bảng ảnh hưởng mới nhất. Bảng chia ba nhóm: sẽ xóa, sẽ gỡ liên kết và giữ lại, đang chặn (phải xử lý trước).
3. Gõ đúng mã bản ghi để xác nhận.

- Khách hàng bị chặn xóa khi còn Cơ hội, Gói thầu, Hợp đồng, Dự án; Cơ hội bị chặn khi còn Báo giá. Khách hàng, Lead, Cơ hội, Báo giá, Khảo sát, Gói thầu và Hồ sơ năng lực phải được lưu trữ trước ([3.1.9](#319-lưu-trữ-hồ-sơ-kinh-doanh)). Dự án còn Khảo sát chưa lưu trữ thì không xóa được; Khảo sát đã lưu trữ bị xóa cùng Dự án, trừ phiếu đã hoàn thành làm bằng chứng cho Cổng 1 đã duyệt: phiếu đó chặn xóa Dự án. Xử lý từng bản ghi qua luồng riêng của nó; hệ thống không xóa dây chuyền.
- Khi xóa dự án hoặc hồ sơ thiết kế, hệ thống tự xóa các tệp lưu trên máy chủ của nó, kể cả tài liệu dự án chưa từng đồng bộ lên Google Drive; không cần xóa tay trước. Tệp phiếu khảo sát cũng bị xóa cùng dự án hoặc cùng phiếu. Khi cài đặt "xóa tệp Drive cùng bản ghi web" đang tắt (mặc định), tài liệu đã đồng bộ cũng đi theo dự án và bản sao trên Drive được giữ nguyên. Khi cài đặt đó bật, tài liệu đã đồng bộ, tài liệu đang đồng bộ và thư mục Drive của phiếu khảo sát phải xử lý ở phân hệ sở hữu trước. Tệp đã mất trên Drive không chặn việc xóa: nó đi cùng dự án và hộp xác nhận ghi rõ bản cuối trên máy chủ sẽ bị xóa. Muốn giữ, hãy tải tệp về hoặc gửi lại lên Drive trước khi xóa. Xóa vi phạm HSE chỉ gỡ liên kết tệp minh chứng; tệp giữ nguyên ở nơi lưu. Khi xóa nhóm công việc hoặc đầu việc, tệp đính kèm cũng bị xóa cùng. Dọn tệp có thể chạy nền; chờ trạng thái Hoàn thành rồi mới coi là đã xóa. Lỗi sở hữu hoặc dọn tệp lỗi cần xử lý rồi thử lại.
- Hồ sơ QA/QC của dự án vận hành chỉ bị gỡ liên kết với đợt phát hành IFC của hồ sơ thiết kế bị xóa; hồ sơ vẫn còn.
- Nhật ký thao tác vẫn giữ.

Chi tiết kỹ thuật: [Permanent Aggregate Deletion](application_developer.md#77-permanent-aggregate-deletion).

#### 3.4.8 Yêu cầu cung cấp thông tin (RFI)

Mở **Ban chỉ huy công trường → Chất lượng (QA/QC) → Yêu cầu thông tin (RFI)**, chọn dự án. Trang là sổ RFI theo biểu mẫu TC-M16 (PH-08): số TT NICON, đơn vị phát hành và số của đơn vị, hạng mục, người thực hiện, ngày phát hành, ngày yêu cầu, ngày cung cấp thông tin.

1. CHT, KS hiện trường, QS hoặc PM bấm **Lập RFI**: ghi đơn vị phát hành (mặc định NICON; RFI của thầu phụ hay chủ đầu tư thì ghi tên và số của họ), hạng mục, tiêu đề, nội dung cần làm rõ, ngày cần thông tin, và chọn người thực hiện trong đội dự án (thường là Thiết kế hoặc PM). Nếu dự án chưa có người thiết kế, chọn **Phòng Thiết kế (TBP … phân người)**: RFI vào hàng chờ của Trưởng bộ phận Thiết kế. Hệ thống đánh số RFI-01, RFI-02… theo dự án và báo cho người thực hiện (hoặc TBP).
   - Người phân RFI (mặc định Trưởng bộ phận Thiết kế) nhận thông báo, mở **Hàng chờ phân người của TBP Thiết kế** (link trên trang RFI), chọn một người của phòng Thiết kế rồi bấm **Phân người**. Người được chọn mà chưa ở trong đội dự án sẽ được thêm vào đội, rồi nhận thông báo như bước 1. Khi RFI còn **Chờ phân người** thì chưa ai trả lời được.
2. Người thực hiện mở RFI và **Gửi trả lời**; người phân RFI trả lời thay được khi người thực hiện vắng. Người lập nhận thông báo.
3. Người có quyền lập RFI (không chỉ người lập) **Đóng RFI**, hoặc **Gửi câu hỏi lại** nếu chưa đủ thông tin; RFI quay về chờ trả lời và người thực hiện được báo lại.

Các lần hỏi và trả lời được giữ theo thứ tự. RFI chờ trả lời hiện **Còn … ngày** hoặc **Trễ … ngày** so với ngày yêu cầu.

Người lập RFI bấm **Xuất sổ TC-M16** để tải sổ RFI của dự án theo biểu mẫu TC-CB-M16 (Excel, 8 cột như trên). Mỗi lần xuất, hệ thống lưu một bản vào tài liệu dự án, nhóm Chuẩn bị thi công. Khi bật đồng bộ Google Drive, bản này lên thư mục `05_ThiCong/01_ChuanBi` cùng các biểu mẫu TC-CB khác.

#### 3.4.9 Sổ shop drawing

Mở **Ban chỉ huy công trường → Chất lượng (QA/QC) → Sổ shop drawing**, chọn dự án. Trang là sổ theo dõi trình duyệt shop drawing theo biểu mẫu TC-M04 (PH-07): số, công tác, ngày khởi công theo tiến độ hợp đồng, ngày trình theo kế hoạch, ngày trình thực tế, ngày yêu cầu xét duyệt, ngày xét duyệt thực tế và ghi chú. Mọi người trong dự án có quyền xem đều đọc được sổ; chỉ PM, CHT, QA/QC, QS công trường và các kỹ sư thiết kế mới ghi được.

1. Bấm **Thêm dòng kế hoạch**: ghi công tác, nguồn (NICON hoặc thầu phụ), ngày trình theo kế hoạch, người phụ trách. Ngày khởi công theo hợp đồng có thể để trống. Dòng quá ngày trình kế hoạch mà chưa trình hiện **Trễ … ngày**.
2. Bấm **Trình duyệt**: ghi ngày trình, nơi nhận (chủ đầu tư hoặc tư vấn giám sát), ngày yêu cầu xét duyệt và đính kèm tệp bản vẽ. Dòng chuyển sang **Đã trình**; quá ngày yêu cầu xét duyệt mà chưa có kết quả thì hiện **Trễ … ngày**.
3. Khi chủ đầu tư hoặc tư vấn giám sát góp ý, bấm **Ghi ý kiến sửa** (dòng sang **Yêu cầu sửa**) rồi **Trình lại** bản đã sửa. Khi được duyệt, bấm **Ghi duyệt** và đính kèm bản có xác nhận. Mỗi lần trình giữ tệp, ý kiến và ngày của riêng nó.
4. Bản đã duyệt: bấm **Phân phối bản vẽ** và chọn người nhận. Chỉ thành viên dự án có quyền xem sổ mới chọn được, vì họ phải mở được tệp; người khác hiện lý do ngay trong hộp chọn. Người nhận được thông báo. Bấm **Thêm người nhận** để gửi tiếp cho người khác, và chỉ người mới được báo.
5. Khi bản bị thay thế, bấm **Thu hồi** và ghi lý do. Dòng hiện **Đã thu hồi - không dùng thi công**, những người đã nhận được thông báo, tệp cũ vẫn xem được. Trình lại bản mới ở bước 2.
6. Bản do chủ đầu tư hoặc tư vấn giám sát phát hành: bấm **Ghi bản phát hành**, ghi bên phát hành, ngày nhận và đính kèm tệp. Dòng vào thẳng **Đã duyệt**, rồi phân phối như bước 4. Cần bản mới thì ghi một dòng phát hành mới.
7. Dòng kế hoạch lập nhầm: bấm **Hủy dòng** và ghi lý do. Dòng đã trình thì không hủy được; sổ giữ lại toàn bộ lịch sử và không có nút xóa.

Bấm **Xuất sổ TC-M04** để tải sổ của dự án theo biểu mẫu TC-M04 (Excel). Mỗi lần xuất, hệ thống lưu một bản vào tài liệu dự án, nhóm Chuẩn bị thi công. Dự án đã đóng chỉ xem được. Dự án còn dòng trong sổ thì không xóa vĩnh viễn được; hộp xác nhận xóa nêu rõ số dòng.

#### 3.4.10 Trình duyệt mẫu vật tư

Mở **Ban chỉ huy công trường → Chất lượng (QA/QC) → Trình duyệt mẫu vật tư**, chọn dự án. Một phiếu trình mẫu (PH-06) có từ 1 đến 50 dòng vật tư, cùng đi một lượt duyệt. Phiếu có số MV-01, MV-02… theo dự án và ngày cần có ý kiến. Mỗi dòng ghi mã vật tư, tên, quy cách, hãng, xuất xứ, nhà cung cấp, vị trí dùng và ghi chú. Chỉ huy trưởng và kỹ sư QA/QC hiện trường lập phiếu và ghi kết quả. PM, QS công trường, bộ phận Thiết kế, Cung ứng, trưởng bộ phận Thiết kế, Thi công, Cung ứng và BGĐ chỉ xem.

1. Bấm **Lập phiếu mẫu**, điền dòng vật tư đầu và **Ngày trình theo kế hoạch**; bấm **Thêm dòng vật tư** cho vật tư tiếp theo. Mã vật tư không bắt buộc vì mẫu TC-M06 để bên nhận chọn; đã biết mã thì nhập. Bên nhận chọn mã khi trả lời thì nhập mã đó lúc ghi kết quả đạt cho dòng chưa có mã. Nếu biết ngày bắt đầu công tác dùng vật tư, nhập thêm **Ngày khởi công theo tiến độ hợp đồng**. Mỗi dòng vật tư gắn được một hoặc nhiều dòng của BOQ thi công đã duyệt (cả phiếu tối đa 50 liên kết) để yêu cầu vật tư biết vật tư nào còn chờ duyệt mẫu. Phiếu mới ở trạng thái **Nháp**; còn Nháp thì sửa được.
2. Bấm **Trình mẫu**: ghi ngày trình, nơi nhận (chủ đầu tư hoặc tư vấn giám sát), ngày cần có ý kiến và đính kèm từ 1 đến 10 tệp ảnh mẫu và chứng chỉ. Phiếu sang **Đã trình chủ đầu tư**. Quá ngày cần có ý kiến mà chưa có kết quả thì phiếu hiện **Trễ … ngày**, và người lập nhận đúng một thông báo vào ngày đầu bị trễ.
3. Khi chủ đầu tư hoặc tư vấn giám sát trả lời, bấm **Ghi kết quả**: chọn **Đạt**, **Đạt có ý kiến** hoặc **Không đạt** cho từng dòng, ghi ngày có ý kiến và đính kèm tệp xác nhận của chủ đầu tư hoặc tư vấn giám sát. **Đạt có ý kiến** và **Không đạt** cần ghi thêm nội dung ý kiến.
4. Một dòng **Không đạt** thì cả phiếu **Không đạt**, và phiếu hiện **Đạt n/m dòng**. Dòng đã đạt được khóa: không sửa, không bỏ được; đổi sang vật tư khác thì lập phiếu mới. Sửa dòng chưa đạt nếu cần (chỉ dòng không đạt mới bỏ được, không thêm dòng mới) rồi bấm **Trình lại**. Lần trình mới chỉ gửi các dòng chưa đạt. Nếu bỏ hết dòng chưa đạt rồi lưu thì sau khi xác nhận, phiếu chuyển **Đạt** hoặc **Đạt có ý kiến**. Khi đó phiếu ghi rõ là hoàn tất khi lưu, không trình lại, kèm các dòng đã bỏ. Mỗi lần trình giữ riêng thông tin vật tư, hai ngày kế hoạch, tệp, ngày trình, kết quả và tệp xác nhận.
5. Phiếu Nháp lập nhầm: bấm **Hủy phiếu** và ghi lý do. Phiếu đã trình thì không hủy được. Không có nút xóa; phiếu **Đạt**, **Đạt có ý kiến** và **Đã hủy** chỉ xem.

Tìm theo số phiếu, mã hoặc tên vật tư. Chọn **Tất cả**, **Chờ trả lời**, **Không đạt**, **Đạt**, **Đạt có ý kiến**, **Nháp** hoặc **Đã hủy** để lọc theo trạng thái. Số cạnh mỗi nhóm đếm cả các trang khớp với ô tìm kiếm. Phiếu đang chờ hiện nơi nhận, hạn trả lời và số ngày còn lại hoặc số ngày trễ.

Mở phiếu để xem ngay nơi đang chờ, kết quả và việc cần làm tiếp. Nếu đã có kết quả, bấm tệp xác nhận ở lần trình tương ứng để tải xuống. Phiếu **Không đạt** hiện ý kiến cạnh nút **Trình lại**. Các lần trình xếp từ mới đến cũ, mỗi lần có ngày, trạng thái và tệp riêng. Khung **Thông tin phiếu** nhóm vật tư, nguồn cung, kế hoạch và BOQ.

Danh sách xếp phiếu trễ lên đầu, rồi đến phiếu chờ trả lời, không đạt và nháp. Tab **Trễ** chỉ hiện khi có phiếu quá ngày cần có ý kiến. Ô tìm nhận số phiếu, mã hoặc tên vật tư.
Danh sách của dự án và sổ mẫu vật tư liên dự án đều hiện **Đạt n/m dòng** cho phiếu **Không đạt**. Bấm vào phiếu để xem từng dòng và lịch sử trình (Implemented, #842).

Ở danh sách, bấm **Xuất sổ** rồi chọn **Xuất sổ TC-M05** để tải danh mục tiến độ trình duyệt vật liệu của dự án (Excel), hoặc **Xuất sổ TC-M05 (Word)** để in ký. Ai xem được phiếu thì xuất được, kể cả khi dự án đã đóng. Trong mỗi lần trình, mỗi dòng vật tư có một hàng sổ với hai ngày kế hoạch đã lưu lúc trình. Phiếu Nháp có một hàng cho mỗi dòng vật tư, lấy hai ngày trên phiếu. Phiếu Đã hủy không vào sổ. Ngày chưa nhập để trống. Có thể bổ sung hai ngày trên phiếu Nháp hoặc Không đạt.

Ô **Số/No** ghép mã dự án và mã biểu mẫu, ví dụ `PJ-2026-001/TC-M05`. Hướng dẫn điền mẫu nằm dưới bảng. Bản in khổ A4 ngang lặp tiêu đề bảng và in mã dự án, số trang, mã và tên biểu mẫu ở chân trang. Hệ thống không lưu bản xuất vào tài liệu dự án.

Ở mỗi lần trình, bấm **Tải phiếu TC-M06 (Word)** để có phiếu in ký đúng các dòng đã gửi lần đó. Phiếu Nháp hoặc Không đạt còn tải được bản chưa trình của các dòng sẽ gửi, để in ký trước khi gửi. Ô hệ thống không có dữ liệu để chấm lửng cho ghi tay. Chủ đầu tư ký trên giấy; tải bản ký lên làm tệp xác nhận khi ghi kết quả.

Tệp đính kèm của mỗi lần trình và tệp xác nhận tự vào tài liệu dự án, thư mục `05_ThiCong/03_ChatLuong_NghiemThu`, rồi đồng bộ Google Drive; tên tệp ghi mã dự án, `PH-06`, số phiếu và lần trình. Chỉ người xem được phiếu mới thấy các tệp này, và thành viên không xem được phiếu thì không được cấp thư mục đó. Không xóa hay thay từ màn hình tài liệu. Drive ngắt thì tệp chờ đồng bộ và gửi lại được. Tệp tải lên trước bản phát hành này chỉ mở từ phiếu.

Khi yêu cầu vật tư hoặc yêu cầu nguồn lực loại vật tư dùng dòng BOQ có phiếu mà chưa phiếu nào đạt mọi dòng vật tư gắn với dòng BOQ đó, màn hình hiện cảnh báo **Mẫu vật tư chưa được duyệt** kèm số phiếu và trạng thái. Phiếu Nháp cũng tính, phiếu Đã hủy không tính, dòng BOQ chưa có phiếu nào thì không cảnh báo. Cảnh báo chỉ nhắc; yêu cầu vẫn gửi và duyệt như thường. Liên kết **Xem phiếu** chỉ hiện cho người có quyền xem phiếu. Dự án đã đóng chỉ xem được. Xóa vĩnh viễn Dự án thì xóa luôn phiếu, các lần trình và tệp của phiếu; hộp xác nhận xóa nêu rõ số phiếu.

#### 3.4.11 Kế hoạch cuốn chiếu 2 tuần

Mở **Ban chỉ huy công trường → Vận hành công trường → Kế hoạch công việc** và chọn dự án. Người có quyền quản lý lập hoặc sửa kế hoạch cho tuần hiện tại, dựa trên tiến độ Phòng CM đã công bố. Kế hoạch bao quát 14 ngày. Người có quyền xem, gồm QS công trường theo mặc định, đọc được kế hoạch trong phạm vi dự án. ADMIN có thể thu quyền xem của QS.

1. Bấm **Lập kế hoạch tuần này**. Bảng có sẵn các công việc của tiến độ CM nằm trong 14 ngày kể từ Thứ Hai tuần này, cùng công việc tuần trước chưa xong (có nhãn **Còn dở từ tuần trước**). Dự án chưa có tiến độ CM đã công bố thì chưa lập được: nhờ Phòng CM công bố trước. Chỉ lập được cho tuần hiện tại, mỗi dự án một kế hoạch mỗi tuần.
2. Mỗi dòng chọn **Người phụ trách** (thành viên đội dự án), nhập **% dự kiến cuối tuần 1** và **cuối tuần 2** (từ 0 đến 100) và **Vướng mắc** nếu có. Bấm **Bỏ dòng** hoặc **Thêm công việc** để chỉnh danh sách, rồi **Lưu kế hoạch**. Dòng đang chậm, hoặc dòng đã có lịch sử thay đổi, giữ lại đến hết tuần và không bỏ được: hãy ghi nguyên nhân.
3. Trong tuần, kế hoạch còn mở: bấm **Sửa kế hoạch** để đổi. % thực tế lấy từ tiến độ công việc mà người quản lý công trường báo, bạn không nhập lại. **Độ lệch** là % thực tế trừ % dự kiến cuối tuần 1; ví dụ dự kiến 60% và thực tế 45% là lệch −15 điểm. Công việc chưa có báo cáo thực tế hiện **Chưa có số liệu**, không tính 0%. Mỗi lần đổi % dự kiến hoặc nguyên nhân sau lần lưu đầu đều được ghi lại: mở **Lịch sử thay đổi** dưới dòng để xem ai đổi gì, từ giá trị nào sang giá trị nào, lúc nào.
4. Dòng có độ lệch âm lớn hơn ngưỡng chậm (mặc định 5 điểm, ADMIN đổi trong cài đặt) hiện chữ **Chậm** và ô **Nguyên nhân chậm**. Công việc đã hủy không bao giờ chậm.
5. Hết tuần, kế hoạch chuyển sang **Đã đóng, chỉ xem**: hệ thống lưu % thực tế và ngưỡng chậm của lúc đó, nên đổi tiến độ hay đổi ngưỡng về sau không làm tuần cũ lệch khác đi. Kế hoạch không đổi ngày hay % của tiến độ gốc. Nguyên nhân của dòng chậm vẫn ghi bổ sung được cho đến khi kế hoạch tuần sau được lập.
6. Muốn lập kế hoạch tuần mới, mọi dòng chậm của kế hoạch trước phải có nguyên nhân. Nếu còn thiếu, hệ thống từ chối và nêu tên các công việc cần ghi.

Công việc đang nằm trong một kế hoạch thì không lưu trữ được, kể cả khi lưu trữ nhiều công việc cùng lúc; thông báo nêu tuần của kế hoạch. Hãy hủy công việc. Xóa vĩnh viễn cả dự án xóa luôn các kế hoạch của dự án; hộp xác nhận nêu số kế hoạch.

#### 3.4.12 Lưu trữ hồ sơ nghiệm thu, hoàn công và bàn giao

Ở ba màn hình này, hồ sơ không xóa thẳng được. Người có quyền lưu trữ bấm **Lưu trữ** và nhập lý do từ 3 đến 500 ký tự. Biên bản nghiệm thu và hồ sơ hoàn công chọn được nhiều dòng để lưu trữ cùng lúc; bàn giao lưu trữ từng hồ sơ. Hồ sơ chuyển sang tab **Đã lưu trữ**, có lý do và hạn khôi phục. Lưu trữ không đổi trạng thái và không đụng tệp.

| Loại hồ sơ | Lưu trữ được khi | Cần thêm quyền duyệt |
|---|---|---|
| Nghiệm thu từng phần | Mọi trạng thái | Chờ duyệt, Đã duyệt |
| Hoàn công | Bản nháp, Chờ duyệt, Đã duyệt, Đã huỷ | Chờ duyệt, Đã duyệt |
| Bàn giao | Bản nháp, Đã huỷ | Không |

Biên bản nghiệm thu hoặc hồ sơ hoàn công Đã duyệt không lưu trữ được khi Dự án đã bàn giao, hoặc khi cổng 6 hay cổng 7 đang chờ hay đã duyệt. Hủy biên bản nghiệm thu Đã duyệt, hoặc mở lại và hủy hồ sơ hoàn công Đã duyệt, cũng cần quyền duyệt và bị chặn trong cùng các trường hợp đó. Hồ sơ đã lưu trữ không được tính vào điều kiện bàn giao, tỷ lệ đủ hồ sơ hoàn công, cổng 6 và 7, KPI, số đếm và tệp xuất.

**Khôi phục** đưa hồ sơ về trạng thái cũ. Quá hạn thì không khôi phục được. Hồ sơ hoàn công không khôi phục được khi tên đã dùng cho hồ sơ khác; bàn giao không khôi phục được khi Dự án đã có hồ sơ bàn giao khác. **Xoá vĩnh viễn** làm trên bản đã lưu trữ: xem dữ liệu bị ảnh hưởng rồi nhập đúng mã xác nhận. Tệp bị xóa theo; file trên Google Drive xóa hay giữ theo cài đặt Drive.

Theo mặc định, vai trò quản lý loại hồ sơ được lưu trữ và khôi phục; chỉ Quản trị viên và Quản trị cấp cao được xóa vĩnh viễn. Số ngày được khôi phục đặt ở **Cài đặt → Giới hạn và duyệt → Thời hạn khôi phục**.

#### 3.4.13 Lưu trữ công việc, lỗi Punch, HSE, QA/QC, yêu cầu nguồn lực và đợt QS

Sáu loại hồ sơ công trường này không xóa thẳng. Bấm **Lưu trữ** trong chi tiết hồ sơ (đợt QS: ngay trên dòng của đợt) và nhập lý do từ 3 đến 500 ký tự. Công việc và lỗi Punch chọn được nhiều dòng rồi bấm **Lưu trữ** trên thanh chọn, tối đa 100 dòng một lần; dòng bị từ chối được báo riêng. Hồ sơ chuyển sang tab **Đã lưu trữ**, chỉ xem được: không sửa, gửi, duyệt, đổi trạng thái hay thêm tệp.

| Loại hồ sơ | Cần thêm quyền duyệt khi | Không lưu trữ được khi |
|---|---|---|
| Công việc thi công | Không | Nằm trong kế hoạch 2 tuần, có phiếu gia hạn, hoặc còn công việc sau đang dùng |
| Lỗi Punch | Mọi trạng thái (quyền xác nhận lỗi) | Theo điều kiện bàn giao bên dưới |
| Vi phạm HSE | Đã từng báo cáo | Không có điều kiện riêng |
| Hồ sơ QA/QC | Đã từng gửi | Theo điều kiện bàn giao bên dưới |
| Yêu cầu nguồn lực | Đang chờ hoặc đã duyệt | Đã tạo phiếu yêu cầu vật tư, đã gắn hợp đồng hoặc chứng từ cung ứng |
| Đợt QS | Chờ Phòng CM duyệt, chờ PM duyệt hoặc đã duyệt | Còn đề nghị thanh toán chưa hủy và chưa đảo (kể cả bị từ chối, vì còn phải tạo revision); là đợt điều chỉnh, đảo đã duyệt; hoặc còn đợt điều chỉnh, đảo chưa bị từ chối trỏ tới; hoặc đã ghi nhận gửi chủ đầu tư |

Khi Dự án đã bàn giao, hoặc cổng 6 hay 7 đang chờ hay đã duyệt, không lưu trữ và không khôi phục được: công việc chưa Hoàn thành và chưa Hủy, lỗi Punch chưa Hủy, hồ sơ QA/QC từ Đạt nội bộ trở lên, đợt QS đã duyệt.

Hồ sơ đã lưu trữ không còn tính vào danh sách, tiến độ, hàng chờ duyệt, khối lượng BOQ, giá trị QS và KPI. Có ba ngoại lệ: KPI an toàn vẫn tính vi phạm HSE đã xác nhận; KPI ngày đóng lỗi Punch và lỗi do thiết kế vẫn tính lỗi Đã xác nhận; đợt QS với CĐT vẫn giữ mốc khóa BOQ hợp đồng. Công việc nằm trong đường cơ sở đã công bố thì phải công bố phiên bản mới rồi mới chốt tiếp được tiến độ.

**Khôi phục** đưa hồ sơ về trạng thái cũ trong thời hạn khôi phục. Yêu cầu nguồn lực hoặc đợt QS không khôi phục được khi khối lượng BOQ còn lại không đủ. Công việc chỉ khôi phục được sau khi mọi công việc trước của nó đã khôi phục. Công việc, yêu cầu nguồn lực, hồ sơ QA/QC và đợt QS đang hiệu lực không khôi phục được khi hạng mục WBS của hồ sơ đã gỡ khỏi tiến độ tổng thể; khi đó hãy lập hồ sơ mới.

**Xoá vĩnh viễn** làm trên bản đã lưu trữ: xem dữ liệu bị ảnh hưởng rồi nhập đúng mã xác nhận. Tài liệu dự án gắn với hồ sơ được giữ lại, riêng bản PDF đã khoá của hồ sơ bị xoá theo. Chưa xoá được khi bản PDF còn đang đồng bộ hoặc đang là bằng chứng sẵn sàng thi công hay hồ sơ đã ký. Lỗi Punch có ảnh, video hoặc ghim, đợt QS đã có đề nghị thanh toán và đợt QS với CĐT đã từng gửi Phòng CM không xóa vĩnh viễn được.

Theo mặc định, người được tạo hoặc quản lý loại hồ sơ, và người duyệt của Phòng CM, được lưu trữ và khôi phục; chỉ Quản trị viên và Quản trị cấp cao được xóa vĩnh viễn.

### 3.5 Cung ứng

Bạn cần quyền xem hợp đồng để thấy thông tin hợp đồng trên phiên bản BOQ, yêu cầu vật tư, phiếu nhập, phiếu xuất và cảnh báo vật tư. Hãy liên hệ quản trị viên nếu cần quyền này.

**Sơ đồ luồng chính.** Chỉ vẽ phần đã có trong hệ thống. Quy tắc chi tiết nằm ở `specs/006-procurement-boq/spec.md`.

*RFQ, so sánh giá và trao thầu*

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
  Ck --> A1{"Tổng giá trị VND trước VAT trong hạn mức A đã đặt?"}
  A1 -->|"Có"| PM["PM dự án duyệt"]
  A1 -->|"Vượt hoặc A để trống"| Board["Ban giám đốc duyệt"]
  Ck --> R["Trả hoặc rút kèm lý do"]
  PM --> R
  Board --> R
  R --> E
  PM --> V["Máy chủ kiểm lại phân bổ và điều kiện trao thầu"]
  Board --> V
  V -->|"Đạt"| H["Tạo hợp đồng đầu vào Nháp cho từng nhà cung cấp"]
  V -->|"Vướng điều kiện"| R
```

*Yêu cầu vật tư và hạn mức A*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Lập MR: PM, Cung ứng,<br/>Trưởng bộ phận Cung ứng,<br/>hoặc tạo từ đề xuất BCH đã<br/>được Phòng CM duyệt"] --> B{"Khi trình: khối lượng vượt<br/>hạn mức BOQ còn lại?"}
  B -->|"Có: xác nhận số"| C["Phần vượt thành phiếu<br/>Chờ VO"]
  B -->|"Có: phần trong BOQ"| D
  B -->|"Không"| D["Trình duyệt: hạn mức A ghi<br/>vào yêu cầu lúc trình"]
  D --> E{"Giá trị so với hạn mức A"}
  E -->|"Bằng hoặc dưới A"| F["PM của dự án duyệt"]
  E -->|"Vượt hoặc A trống"| G["Chỉ Ban giám đốc duyệt"]
  F --> H["Đã duyệt"]
  G --> H
  H --> I["Đáp ứng một phần hoặc Đã<br/>đáp ứng"]
  D --> J["Từ chối hoặc Đã huỷ, cần<br/>lý do"]
```

*Máy móc và thiết bị*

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

*Từ giá đầu vào đến hạn mức vật tư*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Giá đầu vào Đã duyệt: BOQ<br/>dự thầu hoặc báo giá nhà<br/>cung cấp"] --> B["Nguồn giá cho báo giá đầu<br/>ra"]
  B --> C["Trúng thầu, ký hợp đồng<br/>đầu ra"]
  C --> D["Ký hợp đồng bán ra: BOQ dự<br/>thầu đã duyệt mới nhất tự<br/>chuyển thành BOQ hợp đồng,<br/>một lần mỗi dự án"]
  D --> E["BOQ hợp đồng: hạn mức cho<br/>MR, RFQ và kho"]
```

*Giá đầu vào của báo giá*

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

*BOQ hợp đồng khác BOQ dự thầu*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Upload file: Nháp, gắn hợp<br/>đồng đã ký"] --> B["Gửi duyệt"]
  B --> C["PM của dự án hoặc Ban giám<br/>đốc duyệt, người lập và<br/>người gửi không duyệt"]
  C -->|"Duyệt"| D["BOQ hợp đồng hiện hành"]
  C -->|"Từ chối"| A
```

*Mẫu BOQ khác (chỉ lưu file)*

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

*Phiếu kho và cảnh báo vật tư*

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

*Mức trần BOQ của hợp đồng mua vào*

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

Nhóm **Cung ứng** có bốn mục. Mỗi người chỉ thấy các mục và tab mình có quyền mở.

- **Tổng quan** liệt kê dự án bạn được xem và việc đang chờ xử lý. **Việc của tôi** mở mọi việc của bạn. **Kế hoạch cung ứng** mở danh sách nhóm công việc với bộ lọc Cung ứng. Bạn có thể bỏ bộ lọc.
- **Quản lý cung ứng** mở Tổng quan khi chọn dự án. Kế hoạch lấy hạn và phần trăm từ nhóm công việc. Danh sách vật tư cần giao có ngày cần riêng và bộ lọc **Giao cho tôi**. Mở máy và nhân công, cảnh báo hoặc IFC từ các ô việc. Đổi trạng thái trong danh sách để xem hồ sơ đã xử lý. Tab Kiểm soát nguồn lực xem số lượng, tỷ lệ và cảnh báo vượt. Tab Dự chi có thêm số tiền, Excel và lịch sử BOQ.
- **Mua hàng** có RFQ và so sánh giá, Dòng hợp đồng, Nhập / xuất kho và Đánh giá nhà cung cấp. Dự án đang chọn được giữ khi chuyển sang RFQ.
- **Quản lý nguồn lực** có danh mục Nhà cung cấp / Thầu phụ và Máy móc, thiết bị. Hai danh mục dùng chung cho mọi dự án.

Mỗi yêu cầu vật tư ghi nguồn. Phiếu từ đề xuất công trường có liên kết cho người được xem đề xuất. Phiếu lập trực tiếp và đề xuất từ công trường hoặc Phòng CM đều qua Chỉ huy trưởng kiểm tra và người duyệt chi.

Khi báo giá chỉ có tổng tiền, lưu tệp và xin đơn giá từng dòng. Nhập đơn giá để so sánh và chọn. Mở tệp của báo giá hiện hành ở cột nhà cung cấp.

Trong **Mua hàng**, chọn dự án và mở Dòng hợp đồng. Bấm **Tạo hợp đồng nhà cung cấp** trên thẻ hợp đồng. Biểu mẫu điền dự án, khách hàng và loại Cung ứng. Chọn nhà cung cấp đã duyệt. Gửi bản nháp để chọn người xem xét. Chi tiết ghi nguồn lập trực tiếp. Khi được duyệt, người phụ trách có quyền ghi hợp đồng đã ký.

Bạn sửa được hợp đồng mua vào khi nó còn Nháp. Khi đang xem xét hoặc đã duyệt, chuyển về Nháp để sửa rồi gửi xem xét lại. Sau khi ký, giá trị và nhà cung cấp không đổi trực tiếp được: người có quyền quản lý hợp đồng lập phụ lục để đổi giá trị, còn đổi nhà cung cấp thì lập hợp đồng mới.

#### 3.5.1 Nhà cung cấp / Thầu phụ

Mở **Cung ứng → Quản lý nguồn lực → Nhà cung cấp / Thầu phụ** (`/admin/vendors`). Tìm theo mã, tên công ty, mã số thuế, người liên hệ, điện thoại, email hoặc ngành nghề. Lọc theo loại và trạng thái hoạt động. Bạn có thể xuất toàn bộ kết quả đã lọc. Người có quyền quản lý tạo, sửa và xóa hồ sơ.

- Cần ít nhất một số điện thoại hoặc email hợp lệ. Mã và tên công ty không trùng.
- Trang chi tiết hiện thông tin công ty, liên hệ, tài liệu, trạng thái, người tạo/sửa cuối, hợp đồng và dự án liên kết, đánh giá nhà cung cấp, lịch sử thay đổi. Hồ sơ năng lực tải lên và xem trước được; hủy form thì bỏ tệp vừa tải, tệp bỏ dở tự hết hạn sau 24 giờ.
- Nhà cung cấp cần giữ cho báo cáo lịch sử thì chuyển **ngừng hoạt động**. Chỉ xóa bản ghi lỗi thời, trùng hoặc thử nghiệm.
- **Danh sách được duyệt.** Nhà cung cấp mới ở trạng thái **Chưa duyệt**. Trưởng bộ phận Cung ứng (hoặc người có quyền **Duyệt nhà cung cấp**) xem hồ sơ rồi bấm **Duyệt nhà cung cấp** và ghi căn cứ (3–1000 ký tự). Người tạo nhà cung cấp không duyệt được nhà cung cấp đó; nút duyệt ẩn và trang nói lý do. Chỉ nhà cung cấp đã duyệt và đang hoạt động mới được mời báo giá, chấm điểm, trao thầu hoặc chọn cho hợp đồng mua mới. **Thu hồi duyệt** cũng cần ghi căn cứ; hợp đồng đã ký vẫn giữ nguyên và sửa được, nhà cung cấp không còn báo giá được. Hợp đồng mua chưa ký của họ không gửi xem xét và không ký được cho đến khi duyệt lại. Sửa **tên công ty** hoặc **mã số thuế** của nhà cung cấp đã duyệt sẽ bỏ trạng thái duyệt, phải duyệt lại. Mọi quyết định nằm ở mục **Lịch sử duyệt**. Trang danh sách lọc được theo trạng thái duyệt. Nhà cung cấp đang hoạt động trước ngày áp dụng được ghi sẵn là đã duyệt, kèm ghi chú chưa có phiếu BB-10.
- Xóa cần xem bảng ảnh hưởng và gõ đúng mã. Bị chặn khi còn hợp đồng, đánh giá, đề nghị thanh toán, tệp dùng chung.

#### 3.5.2 RFQ và so sánh giá

Mở **Cung ứng → Mua hàng → RFQ và so sánh giá**. Trong **Dòng hợp đồng** của dự án, bấm **Mở RFQ và so sánh báo giá** hoặc **Sổ hợp đồng**. Sổ hợp đồng mở với bộ lọc hợp đồng mua vào của dự án. Mỗi lối tắt yêu cầu quyền của màn hình đích.

Người có quyền quản lý cài đặt mở **Cài đặt → Giới hạn và duyệt → Số báo giá tối thiểu cho RFQ**. Mặc định là 3, có thể nhập số nguyên từ 1 đến 20. Đặt 1 để bỏ yêu cầu giải trình thiếu báo giá. Chi tiết RFQ hiển thị số tối thiểu đang áp dụng.

1. Cung ứng chọn dòng và khối lượng từ BOQ dự án đã duyệt, mời nhà cung cấp đang hoạt động đã được duyệt và phát hành RFQ. RFQ nháp cảnh báo khi chưa mời đủ số nhà cung cấp đang hoạt động và đã được duyệt. Cảnh báo thiếu lời mời vẫn cho phép phát hành. Khi một dòng BOQ thiếu đơn vị, hệ thống nêu tên dòng, giữ RFQ ở Nháp và chưa gửi lời mời. Duyệt phiên bản BOQ mới có đơn vị, sửa RFQ Nháp, chọn lại dòng từ phiên bản mới rồi phát hành. Nếu danh sách có nhà cung cấp **Đã ngừng** hoặc **Chưa duyệt**, mở sửa và bỏ chọn trước khi lưu hoặc phát hành.
2. Nhà cung cấp có email nhận đường dẫn cổng báo giá có hạn, gửi báo giá (và bản sửa) đến hạn chót; tải được tài liệu đính kèm RFQ. Cung ứng có thể nhập báo giá thay nhà cung cấp. Báo giá giữ tiền tệ, tỷ giá nhập tay sang VND, cước, chiết khấu, VAT và lịch sử sửa. Hạn hiệu lực chỉ chọn ngày: báo giá của nhà cung cấp và thầu phụ còn hiệu lực đến hết ngày ghi ở hạn hiệu lực (24:00 theo múi giờ cài đặt), từ ngày hôm sau là hết hạn, và ngày đó không được trước ngày hết hạn nộp của RFQ. Ngày hết hiệu lực không tự kéo dài khi rơi vào cuối tuần hoặc ngày lễ; cần thêm thời gian thì nhà cung cấp gửi bản sửa trước hạn nộp. Thiếu giá khác với giá 0; báo giá thiếu dòng chỉ tham gia ở dòng có giá; nhà cung cấp ngừng hoạt động không được đánh dấu giá thấp nhất.
3. Khi đánh giá, Cung ứng ghi điểm thương mại và bằng chứng. Bảng so sánh kết hợp giá, thời gian giao và trọng số đánh giá nhà cung cấp. Điểm chỉ để tham khảo; chọn bên điểm thấp hơn phải ghi lý do.
4. Cung ứng bấm **Lập phương án chọn nhà cung cấp** và phân bổ khối lượng từng dòng. Dòng cung ứng cần yêu cầu vật tư đã duyệt. Dòng thầu phụ có thể phân bổ trực tiếp.
5. Khi thiếu số báo giá còn hiệu lực, chọn **Nhà cung cấp độc quyền**, **Lý do khác** hoặc **Đã mời đủ nhưng không nhận đủ báo giá**. Chỉ chọn được lý do thứ ba khi tổng số nhà cung cấp đã mời đạt số tối thiểu, kể cả nhà cung cấp đã ngừng sau đó. Ghi giải trình và đính kèm từ 1 đến 20 tài liệu chưa gắn RFQ trong nhóm Cung ứng của dự án. Mỗi nhà cung cấp chỉ được tính một báo giá còn hiệu lực dù đã gửi nhiều bản. Giải trình và tài liệu chỉ hiển thị trong RFQ nội bộ.
6. Bấm **Chọn người xử lý** để xem tổng tiền VND, hạn mức và danh sách người có thể xử lý. Chọn một người kiểm tra và một người duyệt rồi trình.
7. Người được giao mở RFQ từ **Việc của tôi** hoặc thông báo. Trưởng bộ phận Cung ứng kiểm tra trước. PM dự án duyệt khi tổng giá trị đến hết A. Ban giám đốc duyệt nếu vượt A hoặc A để trống. RFQ hiển thị tên người đang xử lý, lý do nếu bị chặn và nhãn xử lý thay nếu có ủy quyền.
8. Người được giao có thể **Trả phương án**. Người gửi có thể **Rút phương án**. Cả hai thao tác cần lý do. Khi người được chọn không còn xử lý được, người có quyền quản lý RFQ cũng rút được. Người gửi và người phụ trách RFQ nhận thông báo khi phương án bị trả. Phương án bị trả hiện người trả và lý do ngay dưới đầu trang RFQ cho tới khi trình lại. Sau khi sửa, Cung ứng chọn người xử lý và trình lại. Báo giá chưa chấm điểm không hiện trong danh sách nhà cung cấp khi RFQ có trọng số điều kiện thương mại. Khi duyệt cuối, hệ thống kiểm lại điều kiện rồi tạo một hợp đồng đầu vào Nháp cho mỗi nhà cung cấp.
9. RFQ cũ đang đánh giá cần trình phương án lần đầu. Phương án đã trình giữ hạn mức, người xử lý và số báo giá tối thiểu của lần trình đó. Phương án trình trước khi có cài đặt dùng số tối thiểu là 3. Hệ thống đếm lại báo giá còn hiệu lực ở mỗi bước duyệt. Nếu còn thiếu báo giá và phương án chưa có giải trình, người xử lý trả phương án để Cung ứng bổ sung và trình lại theo số tối thiểu hiện hành. RFQ đã trao thầu hoặc đã đóng giữ kết quả và hợp đồng đã lập.

**RFQ cho gói thầu.** RFQ tạo từ trang đang lọc theo gói thầu luôn gắn với gói thầu đó. Nếu gói thầu đã lưu trữ hoặc không còn ở bước **Đang chuẩn bị**, bấm **Xem tất cả RFQ của dự án** để bỏ lọc trước khi tạo RFQ riêng của dự án. Khi chọn **Gói thầu nguồn**, danh sách BOQ có thêm BOQ dự thầu mới nhất đã duyệt, ghi "(dự thầu)". Bỏ chọn gói thầu thì BOQ dự thầu đang chọn bị xóa. RFQ gắn gói thầu lưu, phát hành, nhận báo giá và so sánh được trên BOQ này. Trao thầu bị chặn, nút tắt kèm lý do, cho đến khi BOQ thành BOQ hợp đồng (**Đã duyệt**). RFQ không gắn gói thầu vẫn chỉ dùng BOQ hợp đồng.

Ô tải tệp hiện giới hạn số tệp và dung lượng; tệp lỗi giữ lại để **Thử lại** hoặc bỏ, tệp đã tải không tải lại. Quy tắc chi tiết: [RFQ and Supplier Comparison](application_developer.md#718-rfq-and-supplier-comparison).

#### 3.5.3 BOQ dự án

Từ 13/11/2026, Cung ứng upload BOQ trong nhóm công việc yêu cầu giá đầu vào và trưởng nhóm duyệt ở đó (các bước ở [3.0.2](#302-công-việc-phòng-ban-trước-hợp-đồng)). Mục **BOQ dự án** dưới tiến độ tổng của trang Dự án chỉ liệt kê các phiên bản và trạng thái; phòng có quyền mở được từng phiên bản. **Quản lý cung ứng** không có nút upload.

- Trang phiên bản liệt kê các sheet và tổng; **Tải file BOQ** để xem chi tiết.
- BOQ dự thầu đã duyệt (**Đã duyệt (dự thầu)**) chỉ để đọc, không phải hạn mức vật tư. Chỉ BOQ gắn với hợp đồng đã ký mới là hạn mức cho yêu cầu vật tư, RFQ và kho (xem BOQ hợp đồng ở 3.0.2).
- BOQ liên kết với tiến độ thi công và lưu lịch sử thay đổi.

**Chưa có:** trình nhập BOQ nhiều sheet tổng quát (tự nhận sheet, ghép cột, đối chiếu tổng). Hiện chỉ dùng các mẫu cố định ở 3.0.2.

#### 3.5.3a Dự chi

Dự chi là khối lượng và đơn giá trước VAT của BOQ hợp đồng, cộng mọi VO đã duyệt. Cung ứng và Phòng CM dùng màn này để xem mỗi mã đã mua được bao nhiêu.

Mở **Quản lý cung ứng**, chọn dự án, tab **Dự chi**. Phòng CM mở cùng màn này bằng liên kết **Dự chi** ở khu vực **Khối lượng và chi phí**. Lịch sử phiên bản BOQ nằm dưới bảng.

- Mỗi dòng có Dự chi gốc, Dự chi hiện hành, phần VO chủ đầu tư chưa xác nhận, khối lượng đã mua và đang làm hợp đồng. Bấm một dòng để xem hợp đồng mua vào.
- Mã chỉ do VO thêm nằm ở nhóm **Phát sinh**. Mã đã mua mà Dự chi không có nằm ở nhóm **Ngoài Dự chi**.
- Lọc theo sheet, nhóm, mã hoặc tên, và **chỉ hiện mục vượt**. Mục vượt chỉ được cảnh báo, không chặn thao tác.
- Dòng ghi **thiếu đơn giá** khi BOQ không có đủ giá, và không được so tiền. Chi phí dự kiến không tính theo giá hợp đồng trước VAT có ghi chú ngay dưới số.
- Dòng mua cả qua hợp đồng cung ứng và thầu phụ có ghi chú rằng khối lượng có thể được đếm hai lần.
- Khi BOQ dùng cho yêu cầu vật tư khác Dự chi, màn hình báo cần một VO.
- **Tải Excel** xuất toàn bộ bảng theo ngôn ngữ đang dùng.
- Chi phí dự kiến và tiền hợp đồng chưa phân bổ cần quyền xem dòng hợp đồng mua vào. Số hợp đồng và tên nhà cung cấp cần quyền xem hợp đồng.

Khi chưa có hợp đồng bán ra đã ký, BOQ hợp đồng chưa duyệt, hoặc BOQ theo **Mẫu BOQ khác** (chỉ có tổng tiền), màn hình nói rõ đang thiếu gì.

#### 3.5.4 Yêu cầu vật tư

Kỹ sư công trường lập yêu cầu theo BOQ, ghi khối lượng và ngày cần; văn phòng duyệt.

Mở **Quản lý cung ứng**, chọn dự án, tab **Yêu cầu vật tư**. Danh sách luôn giới hạn trong dự án đã chọn. Tìm theo mã, ghi chú, người được giao, hạng mục BOQ; lọc trạng thái, người phụ trách cung ứng, ngày cần (bấm để đổi chiều sắp xếp); xuất CSV theo cùng bộ lọc. Mỗi dòng hiện người yêu cầu, người phụ trách công trường, người phụ trách cung ứng, ngày cần, khối lượng yêu cầu, khối lượng đã nhận qua phiếu nhập đã ghi sổ, hạn mức BOQ còn lại.

Xem cảnh báo trên danh sách và chi tiết yêu cầu vật tư, trong ô chọn vật tư khi tạo hoặc sửa phiếu và trên từng dòng BOQ hiện hành. Cảnh báo tính cả yêu cầu chờ Chỉ huy trưởng kiểm tra, yêu cầu chờ duyệt và khối lượng máy hoặc nhân công đã giữ chỗ trên cùng dòng BOQ. Số còn lại chỉ trừ khối lượng đã duyệt. Ví dụ, nếu BOQ là 100, đã duyệt 50 và đang chờ 45, danh sách hiển thị còn 50 và mức dùng từ 95%. Bản nháp chưa tính vào mức dùng.

Khi trình phiếu làm một dòng BOQ đạt từ 85%, Chỉ huy trưởng và QS công trường của dự án nhận thông báo. Từ 95%, PM, người mua hàng và thành viên dự án được xem BOQ và ghi dự báo cũng nhận. Mỗi người chỉ nhận một lần cho mỗi dòng và mỗi mức, và nhận lại sau khi phát sinh (VO) được duyệt. Khi một phần phiếu phải chờ VO, Chỉ huy trưởng, QS, PM, người mua hàng, Phòng CM và thành viên dự án được xem BOQ và ghi dự báo nhận thông báo mức Đỏ, một lần cho mỗi phiếu chờ.

Nếu nhiều người cùng trình phiếu, hệ thống kiểm tra lại phần còn dùng được khi đến lượt từng phiếu. Ví dụ, còn 10 kg thì hai phiếu xin 5 kg đều trình được. Nếu mỗi phiếu xin 10 kg, phiếu trình sau vẫn là bản nháp. Hãy xem lại số lượng và hạn mức trước khi trình lại.

**Xem chi tiết** ghi ngay dưới mã yêu cầu bước tiếp theo (đang chờ ai làm gì), rồi người phụ trách, giá trị theo BOQ, ghi chú nếu có, bảng vật tư với hạn mức BOQ và phần còn lại, các hợp đồng bạn được xem và lịch sử trạng thái.

| Trạng thái | Ý nghĩa |
|---|---|
| Nháp | Người yêu cầu sửa được; lỗi không làm mất dữ liệu đã nhập |
| Chờ Chỉ huy trưởng kiểm tra | Chỉ huy trưởng đã chọn xác nhận hoặc trả phiếu kèm lý do |
| Trả về chỉnh sửa | Người lập xem lý do, sửa và chọn lại người xử lý khi gửi |
| Đã trình | Chờ người đã chọn duyệt chi. Phiếu cũ giữ quy tắc tại lúc gửi |
| Đã duyệt / Từ chối | Đã quyết định; khóa sửa |
| Đáp ứng một phần / Đã đáp ứng | Theo hàng đã nhận |

**Dòng BOQ thiếu đơn vị.** Phiếu vật tư và đề xuất nguồn lực có dòng BOQ chưa có đơn vị thì không trình được, và thông báo nêu tên dòng. Bổ sung đơn vị trong một bản BOQ mới, duyệt bản đó, rồi sửa phiếu, chọn lại dòng từ bản mới và trình lại.

**Trình duyệt.** Chọn Chỉ huy trưởng và người duyệt chi. PM duyệt trong hoặc bằng hạn mức A. Ban giám đốc duyệt khi giá trị vượt A hoặc khi A để trống. Chỉ huy trưởng nhận yêu cầu kiểm tra trước. Khi xác nhận đạt, hệ thống thông báo người duyệt chi đã chọn. Người lập có thể rút phiếu đang chờ kiểm tra bằng cách nhập lý do.

**Hạn mức A.** Hệ thống tính số lượng nhân đơn giá BOQ rồi cộng các dòng trước VAT. Dòng được phép thiếu giá tính 0 và được đánh dấu trên màn hình. Hạn mức Admin cài trong **Cài đặt → Hạn mức duyệt yêu cầu vật tư (A)** được lưu cùng giá trị phiếu lúc trình. Nếu để trống hạn mức, chọn người duyệt của Ban giám đốc. Với máy và nhân công, chọn dòng BOQ được duyệt và đúng đơn vị. Hồ sơ thiếu căn cứ định giá có thể lưu nháp.

| Đã huỷ | Hủy kèm lý do (từ trạng thái chưa kết thúc) |

Khi tạo: chọn người trong dự án, ngày cần từ hôm nay trở đi, hạng mục không trùng trong BOQ hiện hành, dòng BOQ có khối lượng lớn hơn 0. Khối lượng vượt hạn mức còn lại vẫn lưu được.

**Vượt BOQ.** Khi bấm trình một phiếu vật tư có dòng vượt phần còn lại, hệ thống liệt kê từng dòng: khối lượng gửi ngay và khối lượng chờ VO. Bấm xác nhận thì phần trong BOQ đi tiếp luồng duyệt, phần vượt thành một phiếu Nháp mang nhãn **Chờ VO**. Nếu không dòng nào còn hạn mức, phiếu chưa được gửi và mang nhãn Chờ VO. Khi VO được duyệt và làm tăng khối lượng, người lập nhận thông báo; mở phiếu, chọn người duyệt và trình lại. Máy và nhân công vượt hạn mức vẫn bị chặn cả phiếu. Người phụ trách cung ứng và người yêu cầu nhận thông báo khi trách nhiệm thay đổi. Người ngoài dự án không thấy bản ghi; nút tạo/gửi/duyệt chỉ hiện khi có quyền.

Đề xuất vật tư BCH trình được khi ngày cần là hôm nay hoặc sau đó. Phiếu cần trong hôm nay gửi được đến hết ngày (giờ Việt Nam) và phải nhập lý do gửi gấp. Ngày cần đã qua thì bị từ chối: sửa ngày rồi gửi lại. Phiếu đã gửi mà ngày cần qua đi trong lúc chờ Chỉ huy trưởng kiểm tra thì Chỉ huy trưởng vẫn duyệt được, yêu cầu vật tư giữ nguyên ngày cần và lý do gửi gấp.

**Gửi gấp.** Phiếu vật tư, thiết bị hoặc nhân công gửi khi ngày cần còn ít hơn số ngày báo trước (mặc định 7) thì hộp **chọn người duyệt** hiện thêm ô **Lý do gửi gấp**. Nhập ít nhất 3 ký tự rồi gửi. Người duyệt thấy số ngày còn lại, số ngày quy định và lý do ngay trên phiếu và trong hộp duyệt; lịch sử phiếu giữ lại. Phiếu có ngày cần đã qua thì không gửi được. ADMIN đổi số ngày ở **Cài đặt → Thời hạn báo trước cho yêu cầu vật tư, thiết bị và nhân công**. Nhập số nguyên từ 7 đến 90.

#### 3.5.5 Kho và cấp phát vật tư

Mở **Mua hàng**, chọn dự án, tab **Nhập / xuất kho**. Phần tồn kho hiện số đã nhập, đã xuất, tồn sau khi trừ các giao dịch đảo. Lọc theo mã, vật tư, người phụ trách, hạng mục, loại, trạng thái, ngày; xuất CSV.

- Thủ kho tạo phiếu nhập và phiếu xuất ở trạng thái Nháp. Chỉ người tạo sửa được bản nháp.
- **Ghi sổ** cập nhật tồn kho và khóa phiếu (**Đã ghi sổ**). Sai thì dùng **Đảo giao dịch** kèm lý do (**Đã đảo**).
- Không đảo được phiếu nhập nếu làm tồn kho âm.
- Phiếu xuất giữ người nhận ở công trường và mã hạng mục để truy được vật tư cấp cho tổ đội nào.

#### 3.5.5a Máy móc, thiết bị

Mở **Cung ứng → Quản lý nguồn lực → Máy móc, thiết bị**. Trang liệt kê máy thi công, thiết bị trắc đạc và công cụ của công ty cùng nơi giữ, người giữ và hạn bảo trì hoặc hiệu chuẩn kế tiếp. Tìm theo mã, tên hoặc số máy. Dùng **Bộ lọc** để chọn nơi giữ, loại và trạng thái, hoặc mở **Quá hạn** để xem máy đã quá hạn. Khi có thiết bị trắc đạc quá hạn hiệu chuẩn, đầu trang hiện thông báo kèm nút **Xem danh sách**. Bấm một máy để mở lý lịch, phiếu và lịch sử.

- **Đăng ký máy** (quyền quản lý máy móc): nhập mã máy (không trùng), tên, loại, số máy, ngày mua, nơi đang giữ (kho công ty hoặc một dự án), người giữ và tình trạng. Chu kỳ (số tháng) và hạn kế tiếp nhập cùng nhau, hoặc để trống cả hai.
- **Điều chuyển máy** (quyền lập phiếu điều chuyển): chọn nơi nhận và người xác nhận nhận máy (không phải chính bạn). Máy vẫn ở nơi cũ cho tới khi người đó mở máy, bấm **Xác nhận đã nhận máy** và ghi tình trạng khi nhận; lúc đó máy sang nơi mới và người được chọn thành người giữ. Khi người được chọn đã **Ủy quyền duyệt**, người được ủy quyền mở máy đó và xác nhận thay; phiếu cũng hiện ở **Chờ tôi duyệt** nếu người đó mở được **Việc của tôi**. Người giữ máy vẫn là người được chọn. Người nhận ủy quyền phải có quyền xác nhận nhận máy. Ai không mở được trang **Ủy quyền duyệt** thì nhờ quản trị viên tạo ủy quyền. Mỗi máy chỉ có một phiếu chờ; người lập phiếu hoặc người quản lý có thể **Hủy phiếu** (màn hình hỏi lại trước khi hủy, phiếu sửa chữa cũng vậy). Máy đang sửa, đã ngừng dùng hoặc còn phiếu sửa chữa chưa xong thì không điều chuyển được.
- **Lập phiếu sửa chữa** (quyền lập phiếu sửa chữa): mô tả sự cố. Thiết bị trắc đạc còn chọn được phiếu **Hiệu chuẩn**. Người có quyền xử lý (Cung ứng) bấm **Nhận xử lý**, máy chuyển sang **Đang sửa hoặc hiệu chuẩn**. Xong việc, chính người lập phiếu bấm **Xác nhận đã xong** và ghi tình trạng; máy dùng lại được. Phiếu hiệu chuẩn xong thì hạn kế tiếp tự tính lại.
- **Ghi bảo trì xong** hoặc **Ghi hiệu chuẩn xong**: nhập ngày làm xong (không ở tương lai). Với máy có chu kỳ, hạn kế tiếp bằng ngày xong cộng số tháng của chu kỳ. Nếu máy chưa có lần ghi nào và bạn ghi một lần làm cũ, hạn đã nhập lúc đăng ký được giữ khi nó muộn hơn.
- **Tài liệu** (xem: quyền xem máy; thêm và xóa: quyền quản lý máy móc): mục **Tài liệu** trên lý lịch giữ giấy kiểm định, hướng dẫn dùng máy và ảnh máy. Bấm **Thêm tài liệu**, chọn tệp PDF, Word, Excel hoặc ảnh PNG, JPG, tối đa 20 MB. Xóa tài liệu có hỏi lại, và tệp bị xóa khỏi máy chủ. Máy đã ngừng dùng vẫn mở được tài liệu nhưng không thêm hoặc xóa được; dùng lại máy để thay đổi.
- **Ngừng dùng**: máy vẫn xem được cùng lịch sử, không bị xóa và không nhận nhắc hạn; **Dùng lại máy** đưa máy về Đang dùng.
- **Nhắc hạn**: người giữ máy và những người xử lý phiếu nhận thông báo trước hạn và một thông báo khi quá hạn. Số ngày báo trước do quản trị viên đặt ở **Cài đặt**, mục **Nhắc hạn bảo trì máy** (mặc định 7 ngày).

#### 3.5.6 Cảnh báo vật tư

Mở ô **Cảnh báo vật tư đang mở** trên trang chủ, Tổng quan Cung ứng hoặc Tổng quan dự án. Chọn hồ sơ để xử lý. Đổi bộ lọc trạng thái để xem lịch sử. Trong dự án, bạn có thể lọc theo loại, mức độ hoặc người được giao và xuất CSV.

| Loại | Nghĩa |
|---|---|
| **Xuất vượt BOQ** | Tổng xuất kho đã ghi sổ vượt hạn mức BOQ đã duyệt hiện hành |
| **Thiếu vật tư** | Nhập kho đã ghi sổ chưa đủ cho yêu cầu vật tư đã duyệt |

Cảnh báo tự cập nhật sau khi duyệt BOQ, duyệt/hủy yêu cầu vật tư, ghi sổ hoặc đảo phiếu kho. Sau sự cố hệ thống, người có quyền dùng **Đối chiếu dữ liệu nguồn** (không sửa kho hay BOQ).

Mở cảnh báo để so nhu cầu/hạn mức với số đã nhận, đã xuất, tồn và chênh lệch, kèm khách hàng, dự án, hợp đồng bạn được xem (không có giá trị tiền), chứng từ nguồn, người được giao, lịch sử. Người được giao hoặc PM chọn **Tiếp nhận xử lý**, ghi người xử lý, hành động và thời hạn. Việc này chỉ ghi trách nhiệm, không đóng cảnh báo. Hệ thống tự đóng khi dữ liệu nguồn được sửa và tự mở lại nếu tình trạng tái diễn.

### 3.6 Tài chính

Menu **Tài chính kế toán** có bốn mục. Bạn chỉ thấy mục mình được cấp quyền.

| Mục | Dùng để |
|---|---|
| Quản lý hợp đồng | Theo dõi phải thu và phải trả trên hợp đồng đã tạo ở CRM, CM và Cung ứng. Ở đây không tạo hợp đồng. |
| Quản lý thu chi | Phiếu thu chi, dòng tiền, lãi lỗ và Dự chi, thanh toán và kỳ kế toán. |
| Quản lý thuế | Giao và theo dõi việc thuế (mục 3.6.6). |
| Tài chính ngân hàng | Hợp đồng vay, khế ước và lịch trả nợ (mục 3.6.7). |

Trang **Tổng quan** của nhóm Tài chính kế toán hiện số liệu hợp đồng toàn công ty, thu chi các dự án và ba số về khoản vay, mỗi khối theo quyền của bạn. Bấm một số trong hai bảng **Hợp đồng với khách hàng** và **Hợp đồng với thầu phụ, nhà cung cấp** để xem danh sách hợp đồng tương ứng. Các số về khoản vay mở danh sách hợp đồng vay. Mục **Báo cáo chưa gồm** ghi rõ nguồn nào chưa có trong báo cáo.

**Sơ đồ luồng chính.** Chỉ vẽ phần đã có trong hệ thống. Quy tắc chi tiết nằm ở `specs/007-finance/spec.md`.

*Hai chiều tiền: phải thu và phải trả*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Sổ hợp đồng: một bản ghi<br/>cho mỗi hợp đồng"] --> B["Hợp đồng đầu ra, Upstream,<br/>với khách hàng"]
  A --> C["Hợp đồng đầu vào,<br/>Downstream, với nhà cung<br/>cấp hoặc thầu phụ"]
  B --> D["Theo dõi phải thu"]
  C --> E["Theo dõi phải trả"]
  C --> F["Đề nghị thanh toán đầu vào"]
```

*Đề nghị thanh toán đầu vào*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
stateDiagram-v2
  [*] --> Nhap
  Nhap --> DangKiemTra: Kế toán phụ trách kiểm<br/>tra, cần ít nhất một<br/>chứng từ
  DangKiemTra --> SanSang
  SanSang --> DaPheDuyet: Người được chọn duyệt<br/>khoản này trong đợt<br/>chi
  SanSang --> DaTuChoi: Trả lại trong đợt chi,<br/>hoặc từ chối khi chưa<br/>vào đợt
  DaPheDuyet --> DaThanhToan
  DaPheDuyet --> DaHuy: Ban giám đốc huỷ, kèm<br/>lý do
  DaThanhToan --> [*]

  state "Nháp" as Nhap
  state "Đang kiểm tra" as DangKiemTra
  state "Sẵn sàng phê duyệt" as SanSang
  state "Đã phê duyệt" as DaPheDuyet
  state "Đã từ chối" as DaTuChoi
  state "Đã thanh toán" as DaThanhToan
  state "Đã hủy" as DaHuy
```

*Phát sinh (VO) từ công trường*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["CHT hoặc QS lập VO"] --> B["Chờ Phòng CM kiểm tra"]
  B --> C["Đã kiểm tra: cộng trị tuyệt đối<br/>từng dòng trước VAT rồi so với B"]
  C --> D{"Vượt hạn mức B? B chưa<br/>nhập thì coi là vượt"}
  D -->|"Không"| E["PM của dự án duyệt"]
  D -->|"Có"| F["Ban giám đốc duyệt"]
  E --> G{"Kết quả"}
  F --> G
  G -->|"Trả lại kèm lý do"| A
  G -->|"Duyệt"| H["Đã duyệt: tạo phiên bản<br/>BOQ mới, BOQ cũ cộng phát<br/>sinh"]
  H --> I{"VO đổi giá với chủ đầu tư?"}
  I -->|"Có"| J["Tạo phụ lục hợp đồng Đã<br/>gửi duyệt, chỉ cộng vào<br/>giá trị hiện tại khi được<br/>duyệt"]
  I -->|"Không, VO nội bộ"| K["Không có phụ lục"]
```

*Nhắc nợ đợt thu quá hạn*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Đợt thu của hợp đồng đã<br/>ký, chưa thu, quá hạn"] --> B["Quá 1 ngày: tạo thông báo<br/>thanh toán"]
  B --> C["Quá 15 ngày: tạo thêm công<br/>văn thanh toán"]
  B --> D["Sales và Kế toán nhận<br/>thông báo"]
  C --> D
  D --> E["Kế toán tải về, kiểm tra,<br/>gửi khách ngoài hệ thống"]
  E --> F["Kế toán ghi ngày gửi"]
```

*Đợt chi tuần*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Kế toán kiểm tra đề nghị"] --> B{"Trước giờ chốt thứ 6?"}
  B -->|Có| C["Đợt của tuần này"]
  B -->|Không| D["Đợt tuần sau"]
  C --> E["Sau giờ chốt: Kế toán khóa<br/>đợt, chọn người duyệt"]
  D --> E
  E --> F{"Người được chọn quyết từng<br/>khoản"}
  F -->|Duyệt| G["Kế toán ghi đã chi từ ngày<br/>chi"]
  F -->|"Trả lại, kèm lý do"| H["Kế toán tạo revision, kiểm<br/>tra lại"]
  H --> A
```

*Kỳ kế toán*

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

Hồ sơ gốc nằm ở **CRM → Hợp đồng** ([3.1.7](#317-hợp-đồng)). Bấm một dòng trong Tài chính để mở hồ sơ. Nút quay lại mở danh sách đã lọc.

#### 3.6.1 Theo dõi phải thu

**Tài chính kế toán → Quản lý hợp đồng**, tab **Phải thu**, liệt kê hợp đồng với khách hàng: lọc theo người phụ trách, dự án, trạng thái, ngày kết thúc; hiện giá trị hiện tại sau VO đã duyệt, tổng hợp rủi ro thu, khoản phải thu kế tiếp; xuất CSV toàn bộ kết quả lọc. Số quá hạn và đến hạn trong 30 ngày chỉ tính hợp đồng Đã ký, Đang thực hiện, Tạm dừng hoặc Đã quyết toán; đợt thu gắn mốc thiết kế chưa mở thì không tính.

Kinh doanh tạo hợp đồng đầu ra theo một trong hai cách: tạo thẳng từ Cơ hội khi khách đã đồng ý giá trị, hoặc từ báo giá đã duyệt, còn hiệu lực, chưa dùng. Với cách thứ hai, Tài chính phải duyệt rà soát thương mại trước ([3.0.2](#302-công-việc-phòng-ban-trước-hợp-đồng)); báo giá phải khớp khách hàng, dự án và Cơ hội của hợp đồng. Đợt thanh toán gắn với tiến độ nghiệm thu; quy tắc đợt thanh toán và nhắc hạn ở [3.1.7](#317-hợp-đồng).

#### Thông báo và công văn khi đợt thu quá hạn

Đợt thu của hợp đồng đầu ra đã ký, chưa thu tiền, quá hạn thì hệ thống tự tạo văn bản theo mẫu NICON:

- quá hạn 1 ngày: **Thông báo thanh toán** (TQT-M08);
- quá hạn 15 ngày: **Công văn thanh toán** (TQT-M09), liệt kê mọi đợt đang quá hạn của hợp đồng.

Sales phụ trách hợp đồng và kế toán phụ trách đợt nhận thông báo. Đợt chưa gán kế toán thì mọi người có quyền quản lý thanh toán nhận thông báo. Hệ thống **không gửi cho khách**.

1. Mở hợp đồng, tab **Lịch thu**. Văn bản nằm dưới đợt thu.
2. Bấm **Tải về**, kiểm tra và điền các chỗ trống (số công văn, căn cứ), trình ký theo quy định.
3. Sau khi gửi khách, bấm **Ghi ngày gửi**. Cần quyền quản lý đề nghị thanh toán. Ghi sai thì ghi lại.

Kế toán, PM, BGĐ và Sales của hợp đồng xem và tải được văn bản (quyền **Xem thông báo, công văn đòi nợ**). Đợt quá hạn còn "Chưa yêu cầu" có chữ đỏ **Quá hạn, chưa yêu cầu**. Khi giá trị hợp đồng, tỷ lệ hay hạn của một đợt đổi, hoặc có khoản thu mới, khoản thu bị đảo, văn bản chưa gửi được tạo lại theo số còn phải thu. Văn bản đã gửi được giữ; đợt đó không xóa được khỏi lịch thu và hợp đồng không xóa được.

ADMIN đổi số ngày và thay tệp mẫu Word ở **Cài đặt, Hạn mức, Nhắc nợ đợt thu quá hạn**. Chỗ cần điền tự động viết dạng `{{tên}}`: `customerName`, `contractNumber`, `signedDate`, `contractEndDate`, `contractValue`, `currency`, `projectName`, `milestoneOrder`, `milestoneName`, `amount`, `dueDate`, `daysOverdue`, `issueDate`, `overdueList`, `overdueListEn`.

#### 3.6.2 Theo dõi phải trả và đề nghị thanh toán

**Tài chính kế toán → Quản lý hợp đồng**, tab **Phải trả**, cố định ở hợp đồng với thầu phụ và nhà cung cấp: lọc theo nhà cung cấp, dự án, người phụ trách, trạng thái, ngày, giá trị; tổng hợp nghĩa vụ thanh toán, đợt chưa trả kế tiếp, số đợt quá hạn của từng hợp đồng và số hợp đồng có đợt đến hạn trong 30 ngày; xuất CSV. Số quá hạn và đến hạn chỉ tính hợp đồng Đã ký, Đang thực hiện, Tạm dừng hoặc Đã quyết toán.

- Một dự án có thể có nhiều hợp đồng đầu vào. Chọn nhà cung cấp đang hoạt động đúng loại: Nhà cung cấp hoặc Cả hai cho hợp đồng cung cấp; Thầu phụ hoặc Cả hai cho hợp đồng thầu phụ.
- Kế toán xem được hợp đồng đầu vào trên toàn bộ dự án mình được xem, cập nhật lịch, kế toán phụ trách, trạng thái thanh toán. Không tạo hợp đồng, không sửa thông tin chính, trạng thái pháp lý, tệp, phụ lục, không xóa.
- Đề nghị thanh toán chỉ chọn được hợp đồng trong phạm vi dự án của mình. Tài chính toàn danh mục cần thêm quyền xem mọi dự án.

**Đề nghị thanh toán đầu vào**

| Trạng thái | Ý nghĩa |
|---|---|
| Nháp | Đang soạn; sửa hợp đồng, QS, tài liệu được |
| Đang kiểm tra | Kế toán kiểm tra |
| Sẵn sàng phê duyệt | Đã kiểm tra, chờ vào đợt chi và được duyệt |
| Đã phê duyệt / Đã từ chối | Đã quyết định |
| Đã thanh toán | Đã chi |
| Đã hủy | Ngừng |

1. Tạo đề nghị và chọn hợp đồng. Nếu thanh toán theo khối lượng nghiệm thu của hợp đồng thầu phụ hoặc hợp đồng cũ chưa phân loại, chọn đợt QS đầu vào đã duyệt và còn hiệu lực của hợp đồng đó. Quy tắc này miễn cho hợp đồng loại Cung ứng. Hợp đồng thầu phụ đã có đề nghị thanh toán không đổi được sang loại Cung ứng.
2. Bạn có thể lưu nháp khi ô QS còn trống. Với hợp đồng thầu phụ hoặc hợp đồng cũ chưa phân loại, khi gửi đề nghị không gắn QS, nhập lý do ít nhất 3 ký tự. Chỉ dùng cách này cho khoản tạm ứng, giải tỏa bảo lưu hoặc công việc không đo khối lượng. Lý do “chưa lập QS” không hợp lệ. Mở lại bản nháp từ danh sách để sửa hoặc chọn đợt QS thay thế khi ô chọn đánh dấu đợt cũ không còn hiệu lực.
3. Kế toán kiểm tra lý do và nhập bổ sung nếu một đề nghị đã gửi trước đây còn thiếu. Danh sách hiện **Không gắn QS** kèm lý do đã nhập và cảnh báo nếu có đợt QS đang chờ Phòng CM hoặc PM duyệt. Các cảnh báo này không chặn thao tác. Đề nghị đã kiểm tra được gom vào đợt chi tuần để duyệt.

Lịch sử đề nghị lưu lý do, người nhập và thời điểm. Khi gửi lại bản revision thuộc diện cần gắn QS, nhập lý do mới nếu vẫn để trống ô QS.

Nếu QS đã gắn bị thay thế, việc kiểm tra, duyệt và chi dừng lại. Dùng **Tạo revision** kèm lý do: bản trước và tài liệu vẫn xem được trong lịch sử, số hóa đơn giữ với đề nghị; sửa bản Nháp mới (chọn QS đúng, cập nhật tài liệu) rồi gửi lại. Đề nghị đã gửi hoặc đã duyệt revision được khi QS không còn hợp lệ; đề nghị bị từ chối revision được để sửa hồ sơ. Liên kết QS chỉ ghi nguồn gốc, không thay kiểm tra hóa đơn, chứng từ, hợp đồng. Người lập, sửa, gửi hoặc kiểm tra một đề nghị không được duyệt chính đề nghị đó.

**Đợt chi tuần** (tab **Đợt chi** ở **Thanh toán và kỳ kế toán**)

Đề nghị kiểm tra trước 17:00 thứ 6 vào đợt tuần đó; từ 17:00 trở đi vào đợt tuần sau. Ngày chốt, giờ chốt và ngày chi (mặc định thứ 3) do quản trị viên đặt ở Cấu hình KPI.

1. Sau giờ chốt, Kế toán xem danh sách khoản, tổng theo dự án và tổng đợt, bấm **Khóa đợt và trình duyệt**, chọn một người duyệt. Người đã lập, gửi hoặc kiểm tra một khoản trong đợt không có trong danh sách.
2. Người được chọn nhận thông báo và email, mở đợt từ **Chờ tôi duyệt** hoặc tab **Đợt chi**, bấm **Duyệt** hoặc **Trả lại** cho từng khoản. Trả lại cần lý do; khoản khác vẫn duyệt được. Vắng mặt thì ủy quyền loại **Đợt chi tuần**.
3. Từ ngày chi, Kế toán bấm **Xác nhận thanh toán** cho từng khoản đã duyệt. Trước ngày đó hệ thống không cho ghi.
4. Khoản bị trả lại: tạo revision, sửa, gửi và kiểm tra lại; bản mới vào đợt kế tiếp.

Mỗi dòng của hợp đồng thầu phụ hoặc hợp đồng cũ chưa phân loại hiện mã đợt QS hoặc **Không gắn QS** kèm lý do đã nhập. Dòng của bản cũ sẽ ẩn thông tin QS sau khi đề nghị có revision mới.

Dòng chờ duyệt không gắn QS hiện mã các đợt QS đang chờ Phòng CM hoặc PM duyệt. Để người duyệt đối chiếu tiền trên cùng hợp đồng, dòng có QS hiện tổng các đề nghị khác không gắn QS. Dòng không gắn QS hiện tổng các đề nghị khác có gắn QS. Hệ thống tính riêng theo tiền tệ và chỉ cộng đề nghị **Sẵn sàng phê duyệt**, **Đã phê duyệt** hoặc **Đã thanh toán**. Đây là cảnh báo để kiểm tra trước khi duyệt.

**Xuất Excel** tải bảng tổng hợp đợt. Người được chọn không duyệt được nữa thì người có quyền khóa đợt bấm **Đổi người duyệt**. Đề nghị đã duyệt trước khi có đợt chi vẫn ghi chi như cũ.

**Đợt QS đầu vào vượt hợp đồng mua vào.** Đợt vẫn lưu, gửi và được duyệt theo khối lượng thực
tế. Thẻ đợt hiện số tiền vượt và các dòng vượt. Phần vượt chỉ được chi khi phụ lục hợp đồng được duyệt.
Hợp đồng đã quyết toán ở giá trị thấp hơn thì phụ lục không mở thêm được và phần vượt không chi được.

**Trần thanh toán.** Hệ thống từ chối đề nghị làm tổng thanh toán vượt trần, và kiểm ở ba lúc: kế toán
kiểm tra, người duyệt chi duyệt trong đợt, kế toán ghi đã chi. Trần là giá trị hợp đồng cộng phụ lục đã
duyệt; giá trị quyết toán thấp hơn số đó thì trần là giá trị quyết toán. Đề nghị có gắn đợt QS đầu vào còn không được
vượt giá trị QS đã xác nhận. Thông báo nêu số vượt và cách đi tiếp:

- Vượt giá trị hợp đồng: làm phụ lục và chờ duyệt, hoặc từ chối, hủy đề nghị.
- Vượt giá trị QS: QS lập đợt thay thế, Phòng CM kiểm và PM duyệt, rồi tạo revision của đề nghị; hoặc từ chối, hủy.
- Vượt giá trị quyết toán: từ chối hoặc hủy đề nghị.

#### 3.6.3 Phát sinh (VO)

Ghi thay đổi thiết kế hoặc phạm vi, tính tăng/giảm chi phí, gắn với hợp đồng, đính kèm phụ lục.

- Mỗi VO thuộc đúng một hợp đồng và theo dự án của hợp đồng đó.
- Luồng: **Nháp** → gửi duyệt → **Đã duyệt** hoặc **Từ chối**. VO bị từ chối sửa và gửi lại được.
- Chỉ VO **Đã duyệt** làm đổi giá trị hiện tại của hợp đồng.
- Người có quyền sửa VO xóa vĩnh viễn được VO ở mọi trạng thái (có xác nhận). Xóa VO đã duyệt sẽ trừ khoản điều chỉnh khỏi giá trị hợp đồng.

VO lập ở hợp đồng là phụ lục thương mại; VO phát sinh từ công trường lập ở **Thi công → Phát sinh (VO)** như dưới đây. VO không sửa ngầm baseline hay BOQ gốc.

**Phát sinh từ công trường (PH-05).** Mở **Thi công → Phát sinh (VO)**, chọn dự án. Theo ma trận phê duyệt NICON:

1. CHT hoặc QS bấm **Lập phát sinh**, chọn hợp đồng khách hàng đã ký, ghi tiêu đề, lý do và các dòng: tăng/giảm khối lượng của dòng BOQ đang duyệt (đơn giá mặc định là đơn giá BOQ) hoặc thêm hạng mục mới (mã, mô tả, đơn vị, đơn giá lớn hơn 0). Dòng BOQ có sẵn chỉ nhập được đơn giá khác khi VO thay đổi giá với chủ đầu tư; giá này đi vào phụ lục hợp đồng, còn BOQ giữ đơn giá BOQ. Dòng BOQ chưa có đơn giá thì phải nhập đơn giá lớn hơn 0. Không giảm được một hạng mục xuống dưới khối lượng đã yêu cầu vật tư. Giữ ô **Thay đổi giá với chủ đầu tư** khi chủ đầu tư trả tiền phần phát sinh; bỏ chọn khi phát sinh do sai sót thiết kế, sai BOQ đấu thầu hay điều kiện hiện trường. Bấm **Gửi Phòng CM**.
2. Phòng CM bấm **Đạt, chuyển phê duyệt** hoặc **Trả lại** (bắt buộc ghi lý do). Khi Phòng CM chuyển, hệ thống cộng trị tuyệt đối của thành tiền từng dòng trước VAT rồi so với **hạn mức B**. Mỗi dòng lấy số lớn hơn giữa thành tiền theo VO và giá trị vào BOQ, tức phần thành tiền của dòng BOQ thay đổi sau khi duyệt. Nếu hệ thống báo một hạng mục thiếu đơn giá hoặc sai đơn giá BOQ, trả lại để người lập sửa. Chi tiết VO hiện cả tổng này và giá trị ròng.
3. PM của dự án (VO trong hạn mức B) hoặc BGĐ (mọi VO) bấm **Phê duyệt** hoặc **Trả lại** (có lý do). PM của dự án khác không duyệt được. Người lập và người kiểm tra không tự duyệt được. VO bị trả lại được người lập sửa rồi gửi lại.
4. Khi duyệt, hệ thống tạo một phiên bản BOQ mới đã duyệt = BOQ cũ + phát sinh. Nếu VO đổi giá với chủ đầu tư, hệ thống tạo thêm phụ lục hợp đồng ở trạng thái **Đã gửi duyệt** (QT-05 bước 10). Người duyệt hợp đồng duyệt phụ lục ở trang hợp đồng, và chỉ khi đó phụ lục mới cộng vào giá trị hiện tại. Phụ lục sinh từ VO ghi người lập VO là người gửi, nên người lập VO không duyệt phụ lục này; PM hoặc BGĐ đã duyệt VO vẫn duyệt được phụ lục. Người gửi một phụ lục bất kỳ không tự duyệt hoặc từ chối phụ lục đó. VO nội bộ không có phụ lục. Yêu cầu vật tư từ đó dùng hạn mức của BOQ mới, nên phần vượt BOQ đang bị chặn được mở. Khối lượng đã yêu cầu trên BOQ cũ vẫn được tính cho cùng hạng mục.

**Xác nhận của chủ đầu tư.** VO đã duyệt và làm đổi giá với chủ đầu tư cần ghi lại việc chủ đầu tư đồng ý. Mở VO,
chọn **Ghi xác nhận của chủ đầu tư**, nhập ngày chủ đầu tư xác nhận và đính kèm bản đã ký. Người có quyền lập VO (Chỉ huy
trưởng, QS công trường) làm bước này. Ghi nhầm thì **Ghi lại xác nhận** hoặc **Thu hồi xác nhận** kèm lý do.
VO không đổi giá với chủ đầu tư thì khối lượng tăng không bao giờ được tính tiền cho chủ đầu tư.

**Khối lượng chờ VO.** QS công trường cứ nhập khối lượng đo được vào đợt đầu ra. Khi lưu, phần trong BOQ và
VO đã được chủ đầu tư xác nhận được tính tiền; phần vượt ghi **chờ VO** và chưa có tiền. Sau khi ghi xác nhận của
Chủ đầu tư, mở lại đợt còn Nháp và lưu để phần đó được tính; đợt đã gửi thì đưa phần còn lại vào đợt mới. Đơn vị của
dòng phải giống đơn vị trong BOQ. Đơn giá QS đầu vào nhập gồm VAT.

Hạn mức B do BGĐ quyết định và ADMIN nhập ở **Cấu hình → Hạn mức duyệt phát sinh (B)** (VND, trước VAT). Chưa nhập thì mọi VO do BGĐ duyệt. Nếu BOQ đã có phiên bản mới sau khi lập VO, người duyệt trả lại để người lập cập nhật.

**Hạn mức duyệt A và B: tóm tắt.**

- Hạn mức quyết định ai duyệt theo giá trị. Quy trình duyệt không đổi. Giá trị tính bằng VND, trước VAT.
- Ban giám đốc chốt số; ADMIN nhập ở **Cài đặt**, tab Giới hạn và duyệt. Hệ thống không có số mặc định.
- **Hạn mức A** áp cho các loại hồ sơ sau.
  - Yêu cầu vật tư và yêu cầu nguồn lực cho máy, nhân công. Giá trị là khối lượng yêu cầu nhân đơn giá BOQ.
  - Hợp đồng mua vào: giá trị là giá trị hợp đồng, USD đổi sang VND theo tỷ giá ADMIN.
- **Hạn mức B** áp cho tổng trị tuyệt đối của thành tiền từng dòng VO trước VAT. Mỗi dòng lấy số lớn hơn giữa thành tiền theo VO và giá trị vào BOQ.
- Không vượt hạn mức: PM của dự án duyệt. Vượt: Ban giám đốc duyệt.
- Hạn mức để trống thì hồ sơ đi theo luồng Ban giám đốc.
- Luồng người dùng:
  - Người lập bấm **Trình duyệt** (hoặc **Gửi xem xét** với hợp đồng). Với VO, Phòng CM bấm **Đạt, chuyển phê duyệt**.
  - Hệ thống so giá trị với hạn mức và chọn người duyệt. Khi hồ sơ vượt hạn mức A, hệ thống hiện "Hồ sơ vượt hạn mức A và cần Ban giám đốc duyệt." Nếu chưa đặt hạn mức A, hệ thống hiện "Chưa đặt hạn mức A. Hồ sơ cần Ban giám đốc duyệt."
  - Người đủ quyền bấm **Phê duyệt** hoặc **Trả lại**. Người lập không tự duyệt.
  - Người lập nhận kết quả.
- Hạn mức đọc lúc trình. Đổi hạn mức sau đó không làm đổi người duyệt của hồ sơ đã trình.

**Kỳ kế toán** đi theo Đang mở → Đang đóng → Đã đóng. Sửa số liệu sau khi đóng kỳ dùng bút toán điều chỉnh hoặc đảo, không sửa trực tiếp số đã khóa. Người lập, người gửi và kế toán chịu trách nhiệm không được tự duyệt hoặc từ chối bút toán điều chỉnh.

#### Phiếu gia hạn tiến độ (PH-09)

Mở **Thi công → Gia hạn tiến độ**, chọn dự án.

1. Chỉ huy trưởng hoặc KS hiện trường bấm **Lập phiếu gia hạn**, chọn công việc bị ảnh hưởng, số ngày xin thêm, nguyên nhân, viết giải trình (ít nhất 10 ký tự) và tick tài liệu chứng minh đã có ở Tài liệu dự án. Tệp đã gắn vào phiếu thì không xóa hay thay được. Hệ thống cho xem ngày kết thúc mới của công việc. Bấm **Gửi PM duyệt**.
2. PM của dự án nhận thông báo và thấy phiếu ở phần **Chờ tôi duyệt**. PM bấm **Duyệt phiếu** hoặc **Trả lại** (bắt buộc ghi lý do). PM của dự án khác và người lập không duyệt được. PM bấm biểu tượng xem cạnh từng tệp để mở tài liệu chứng minh. Vắng mặt thì PM ủy quyền loại **Phiếu gia hạn tiến độ** ở **Việc của tôi → Ủy quyền duyệt**. Dự án đổi PM khi phiếu đang chờ thì PM mới duyệt. Dự án chưa có PM, hoặc PM chưa có quyền duyệt, thì không gửi được: hệ thống nêu ADMIN cần cấp quyền nào.
3. Phiếu đã duyệt **không tự đổi tiến độ gốc**. Phòng CM tạo phiên bản tiến độ CM mới và chọn phiếu làm lý do ở ô **Phiếu gia hạn làm lý do**.
4. Nếu ngày mới sau ngày kết thúc hợp đồng, phiếu hiện cảnh báo cần lập phụ lục hợp đồng. Cảnh báo không chặn việc duyệt.

#### 3.6.4 Ghi tiền thu và xem dòng tiền dự án

**Ghi tiền thu.** Kế toán mở hợp đồng đầu ra, tab **Lịch thu**, bấm **Ghi nhận tiền thu** ở đợt nhận tiền, nhập số tiền, ngày, số chứng từ và bấm **Ghi nhận tiền thu**. Một đợt thu được nhiều lần. Đủ phần của đợt thì đợt tự chuyển **Đã thanh toán**; không chọn tay trạng thái này. Tổng thu của hợp đồng không vượt giá trị hợp đồng cộng phụ lục đã duyệt, hoặc giá trị quyết toán. Hợp đồng đã quyết toán và đã thu đủ giá trị quyết toán thì mọi đợt còn lại cũng đóng.

Đợt đã đánh dấu thanh toán trước khi có chức năng này có một khoản thu **Chưa xác minh**. Kế toán đối chiếu sổ, bấm **Xác minh** và nhập số chứng từ. Sai ngày hoặc sai tiền thì đảo khoản thu rồi ghi lại.

**Đảo khoản thu hoặc khoản đã chi.** Người có quyền đảo (mặc định Ban giám đốc) bấm **Đảo khoản thu** ở lịch thu, hoặc **Đảo khoản đã chi** ở đề nghị thanh toán, chọn ngày đảo và ghi lý do. Chứng từ gốc được giữ, khoản đảo tính vào tháng của ngày đảo. Kỳ kế toán đã đóng thì không ghi và không đảo được.

**Xem dòng tiền.** Mở **Tài chính kế toán → Quản lý thu chi → Dòng tiền**, chọn năm rồi mở dự án để xem số dư đầu kỳ, thu, chi, cuối kỳ từng tháng và danh sách chứng từ. PM chỉ thấy dự án mình quản lý. Kế toán, Trưởng bộ phận Tài chính và Ban giám đốc thấy mọi dự án. **Xuất Excel** gồm bảng tháng và chứng từ. Số tiền gồm VAT; ngoại tệ quy đổi theo tỷ giá lưu trên từng chứng từ. Hợp đồng chưa gắn dự án và bút toán điều chỉnh không nằm trong báo cáo. Đợt chi nhà cung cấp chỉ đánh dấu Đã thanh toán trên hợp đồng, không qua đề nghị thanh toán, cũng không vào cột Chi. Ai xem được hợp đồng đều thấy số đã thu và còn phải thu; chứng từ thu chỉ người có quyền tài chính xem. Giá trị tăng theo phụ lục ghi thu được ngay, và chỉ hiện trong số còn phải thu của đợt khi hợp đồng quyết toán.

**Tiền phạt thầu phụ.** Khoản thu riêng vào cột Thu của dự án theo ngày thu. Khi đảo, cột Thu ghi số âm trong tháng đảo theo tỷ giá gốc. Nếu có quyền xem vi phạm HSE, bạn có thể bấm số chứng từ để mở vi phạm. Khoản phạt đã khấu trừ chỉ làm giảm số thực chi. Khoản thu cũ thiếu ngày thu hiện **Chưa xác minh** và vẫn tính vào dòng tiền theo ngày nhập. Để xuất khoản này cho kế toán, hãy đảo rồi ghi lại với ngày thu và số chứng từ.

**Xuất cho phần mềm kế toán.** Ở trang Dòng tiền dự án, bấm **Xuất cho phần mềm kế toán**, chọn từ ngày và đến ngày trong cùng một năm rồi **Tải tệp Excel**. Tệp có hai sheet Phiếu thu và Phiếu chi. Sheet Phiếu thu gồm cả khoản thu riêng tiền phạt và khoản đảo, kèm tên và mã số thuế của thầu phụ. Khoản thu chưa xác minh không được xuất; khoản đảo hiện thành dòng số âm. Quản trị viên bấm **Cấu hình cột** để đặt tên, thứ tự và dữ liệu từng cột cho khớp mẫu nhập của phần mềm kế toán, rồi **Lưu cấu hình cột**. Chọn **Để trống** cho cột mà Nihome không có dữ liệu; phần mềm kế toán để trống ô đó, nên điền tiếp bên phần mềm nếu cột bắt buộc. Dòng đảo có số chứng từ riêng, là số gốc thêm "-DAO". Tệp chỉ gồm dự án bạn được xem và không gồm chứng từ của hợp đồng chưa gắn dự án. Tải lại khoảng ngày đã nhập sẽ có các phiếu cũ, nên chọn khoảng ngày không chồng nhau.

**Số dư đầu kỳ.** Với dự án đang chạy, Kế toán bấm **Số dư đầu kỳ**, chọn ngày đầu tháng, nhập số tiền (có thể âm) và giải thích. Chứng từ trước ngày này đã nằm trong số dư nên không cộng lại.

**Xem lãi lỗ.** Mở **Tài chính kế toán → Quản lý thu chi → Lãi lỗ và Dự chi**, chọn năm rồi chọn dự án. PM xem dự án mình quản lý. Người có quyền xem tất cả dự án có thể đối chiếu lãi gộp giữa các dự án. Cột **Lãi gộp lũy kế** tính từ đầu dự án đến hết năm đã chọn.

Trong tab **Lãi lỗ**, bấm một tháng để lọc chứng từ. Bấm **Tất cả các tháng** để xem lại cả năm. Doanh thu lấy từ QS đầu ra đã duyệt, chi phí trực tiếp gồm QS đầu vào đã duyệt và vật tư đã xuất kho. Lãi gộp bằng doanh thu trừ chi phí trực tiếp, không tính tiền phạt thầu phụ. Khi chưa có doanh thu, biên lãi gộp hiện dấu gạch ngang. Xem **Chưa tính vào lãi lỗ** để đối chiếu hợp đồng chưa có QS đầu ra, khoản đã chi chưa gắn QS và phiếu nhập kho chưa có đơn giá.

Nhập đơn giá QS đầu ra trước VAT theo BOQ hợp đồng. Báo cáo dùng tỷ giá trong **Cài đặt chung** và ghi rõ khoản nào gồm VAT, tạm tính theo BOQ hoặc tính bằng 0 vì thiếu đơn giá.

**So chi phí với Dự chi.** Dự chi là khối lượng và đơn giá trước VAT của BOQ hợp đồng, cộng mọi VO đã duyệt. Mở tab **Chi phí so với Dự chi** để xem số lũy kế đến hiện tại, bất kể năm đã chọn. Tìm theo mã, tên hoặc đơn vị. Chọn **Chỉ hiện mục vượt Dự chi** để xem dòng có chi phí dự kiến cao hơn Dự chi hiện hành. Phần VO chủ đầu tư chưa xác nhận được ghi riêng dưới Dự chi hiện hành. Cảnh báo không chặn thao tác. Khi chưa có BOQ được duyệt, bạn vẫn xem được phần đã ký và đã dùng. Cam kết chưa phân về hạng mục hiện riêng, gồm VAT và không cộng vào bảng.

#### 3.6.5 Phiếu thu chi

Mở **Quản lý thu chi → Phiếu thu chi**, chọn khoảng ngày để xem chung phiếu thu và khoản chi. Bảng tổng tách số tính vào thu chi, số trước số dư đầu kỳ và số của hợp đồng chưa gắn dự án. **Tạo phiếu thu** và **Tạo đề nghị chi** yêu cầu chọn một hợp đồng đã ký trước. Với phiếu thu, hệ thống mở lịch thu của hợp đồng; bấm ghi thu ở đợt cần thu.

#### 3.6.6 Quản lý thuế

Mở **Tài chính kế toán → Quản lý thuế**. Kế toán và Trưởng bộ phận Tài chính tạo việc thuế: tên việc, người làm, người duyệt, hạn và mức ưu tiên. Người duyệt phải khác người làm. Hệ thống không chọn sẵn người nào và không tự tính hạn hay số thuế. Hộp thoại tạo và sửa cho đính kèm tối đa 10 tệp, ví dụ thông báo tiếp nhận hồ sơ và chứng từ nộp tiền. Mở việc để cập nhật tiến độ, gửi duyệt hoặc đính kèm thêm.

Danh sách đặt việc quá hạn lên đầu và lọc theo người làm, trạng thái, khoảng hạn. Người có quyền xem thuế thấy mọi việc. Người làm, người duyệt và người nhận bản sao chỉ thấy việc của mình. Trưởng nhóm, người tạo gói hoặc người cùng phòng không vì thế mà thấy được việc thuế. Khi người làm nghỉ việc, hệ thống không tự chuyển việc thuế cho người nhận bàn giao; giao lại ở trang này. Nhắc quá hạn lần đầu gửi người làm; lần hai gửi người giao việc và những người có cả quyền nhận việc quá hạn và quyền xem thuế.

Bảng tham khảo hạn nộp dưới đây theo văn bản hiệu lực từ 01/7/2026. Trước khi nhập hạn, hãy kiểm tra loại khai của công ty và quyết định gia hạn đang áp dụng.

| Loại khai | Hạn nộp hồ sơ | Căn cứ |
|---|---|---|
| Từng lần phát sinh | Ngày thứ 10 kể từ ngày tiếp theo ngày phát sinh | Nghị định 252/2026/NĐ-CP, Điều 10 khoản 1 |
| Theo tháng | Ngày 20 của tháng tiếp theo | Điều 10 khoản 2 |
| Theo quý | Ngày cuối của tháng đầu quý tiếp theo | Điều 10 khoản 3 |
| Theo năm | Ngày cuối của tháng đầu năm tiếp theo | Điều 10 khoản 4 |
| Quyết toán | Ngày cuối của tháng thứ 3 kể từ ngày kết thúc kỳ quyết toán | Điều 10 khoản 5 điểm a |
| Nộp tiền thuế tự tính | Chậm nhất ngày cuối của hạn nộp hồ sơ | Luật Quản lý thuế 108/2025/QH15, Điều 14 khoản 1 điểm a |

#### 3.6.7 Tài chính ngân hàng

Mở **Tài chính kế toán → Tài chính ngân hàng**. Đầu trang hiện tổng dư nợ, khoản đến hạn trong 30 ngày và khoản quá hạn, quy ra VND theo tỷ giá trong **Cài đặt chung**. Khoản vay không vào dòng tiền dự án, thu chi các dự án hay lãi lỗ dự án.

1. **Tạo hợp đồng vay** theo hợp đồng đã ký: số, bên cho vay, ngày ký, ngày hết hạn, phương thức (**Từng lần** hoặc **Hạn mức**), số tiền, tiền tệ (VND hoặc USD) và mục đích. Nihome không có bước duyệt vay.
2. Mở hợp đồng, bấm **Thêm khế ước** cho mỗi lần nhận tiền. Từng lần: tổng các khế ước không vượt số tiền vay. Hạn mức: dư nợ cộng khế ước mới không vượt hạn mức. Khế ước có từ trước khi dùng Nihome thì nhập số gốc đã trả và chỉ xếp lịch các kỳ còn lại.
3. Bấm **Sửa lịch trả nợ** và nhập từng kỳ theo thông báo của ngân hàng. Hệ thống không tính lãi. Gốc chưa xếp lịch được coi là đến hạn vào ngày đáo hạn khế ước.
4. Bấm **Ghi khoản trả**, nhập ngày, số chứng từ ngân hàng, gốc và lãi. Ngày trả không nằm trong kỳ kế toán đã đóng.
5. Khi mọi khế ước đã trả hết gốc và đủ lãi trên lịch, bấm **Tất toán** và đính kèm xác nhận của ngân hàng.

Khoản trả đã ghi không sửa được. Ghi sai thì người có quyền đảo (mặc định Ban giám đốc) bấm **Đảo khoản trả**, chọn ngày và ghi lý do, rồi người quản lý khoản vay ghi lại khoản đúng. Đảo khoản trả của hợp đồng đã tất toán đưa hợp đồng về **Đang hiệu lực**. Hai người cùng sửa một hợp đồng vay thì người lưu sau được báo tải lại. Sửa số tiền vay, hạn mức, ngày hết hạn, ngày đáo hạn hoặc lịch đã có phải ghi lý do; phần **Lịch sử thay đổi** giữ giá trị trước và sau.

### 3.7 Tài liệu dự án và Google Drive

**Sơ đồ luồng chính.** Chỉ vẽ phần đã có trong hệ thống. Quy tắc chi tiết nằm ở `specs/008-documents-drive/spec.md`.

*Tải tệp và đồng bộ lên Drive*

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

*Đồng bộ ngược và hướng xóa*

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

*Kết nối Google Drive*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Quản trị viên lưu OAuth<br/>client"] --> B["Kết nối tài khoản Drive"]
  B --> C["Kiểm tra kết nối: tài<br/>khoản, thư mục gốc, quyền<br/>thêm tệp"]
  C --> D["Connected: bật đồng bộ"]
  D -->|"Lỗi cấu hình hoặc đăng<br/>nhập"| E["Admin nhận cảnh báo ngừng<br/>đồng bộ, tối đa một lần<br/>mỗi 24 giờ"]
  D -->|"Ngắt kết nối hoặc đổi<br/>Client ID, Client<br/>Secret"| F["Gỡ kết nối"]
```

Danh mục **Tài liệu dự án** ([3.0](#30-dự-án)) gom tệp của Báo giá, Hợp đồng, Khảo sát, Thiết kế cơ sở, Thiết kế chi tiết, Giấy phép, Nghiệm thu, Hoàn công, Bàn giao và tệp tải trực tiếp lên dự án. Dữ liệu cũ không tự nhập vào.

**Quyền đọc.** Thành viên dự án đang hoạt động đọc được tài liệu của các phân hệ/danh mục mình có quyền xem. Là thành viên không tự thấy tài liệu Tài chính và không có quyền tải lên, xóa hay gửi lại. Kết thúc thành viên thì mất quyền đọc; chủ/quản lý dự án và người có quyền xem tất cả giữ phạm vi của mình.

#### 3.7.1 Kết nối Google Drive

Đồng bộ Drive tắt cho đến khi quản trị viên kết nối.

1. Quản trị viên được ủy quyền tài khoản Google Drive đã duyệt qua OAuth 2.0. Không đưa hay lưu mật khẩu tài khoản vào hệ thống.
2. Đăng nhập tài khoản đó, tạo thư mục gốc trong **My Drive** hoặc Shared Drive đã duyệt, gửi đường dẫn cho quản trị viên. Mã thư mục là phần sau `/folders/` trong đường dẫn.
3. Người có quyền quản lý cài đặt hệ thống mở **Cài đặt → Google Drive**, nhập và lưu thông tin OAuth client, client secret (chỉ ghi), callback URL, thư mục gốc, định danh triển khai, đường dẫn thư mục, thiết lập đồng bộ và hai công tắc hướng xóa.
4. Chọn **Kết nối Google Drive**. Cửa sổ đăng nhập Google mở ra; chọn tài khoản đã duyệt và cấp quyền.
5. Kiểm tra tài khoản và trạng thái **Connected**. Bấm **Kiểm tra kết nối** để xem tài khoản, thư mục gốc, Shared Drive và quyền thêm tệp. Tải thử một ảnh nhỏ: thẻ tệp chuyển từ Pending/Processing sang Synced và có liên kết Drive.

Đổi tài khoản: bấm **Đổi tài khoản Google**. Tài khoản hiện tại vẫn được giữ cho đến khi đăng nhập mới thành công; nếu bạn đóng cửa sổ, đăng nhập lỗi hoặc tài khoản mới không thêm được tệp vào thư mục gốc, kết nối cũ không đổi. **Ngắt kết nối** là cách duy nhất để đăng xuất Drive khỏi hệ thống; thao tác này không đăng xuất Google trên trình duyệt.

**Kết nối được giữ lâu dài.** Kết nối chỉ bị gỡ khi bạn bấm **Ngắt kết nối**, hoặc khi lưu cấu hình đổi Client ID hay Client Secret. Lỗi không gỡ kết nối và không xóa gì trên Drive. Nếu ứng dụng OAuth trên Google Cloud thuộc loại **External** và đang ở trạng thái **Testing**, mã đăng nhập hết hạn sau 7 ngày ([quy định của Google](https://developers.google.com/identity/protocols/oauth2#expiration)). Vào Google Cloud Console, chuyển ứng dụng sang **In production** (hoặc chọn loại **Internal** nếu dùng Google Workspace), rồi quay lại hệ thống **kết nối lại một lần** để Google cấp mã mới: bấm **Đổi tài khoản Google** và chọn đúng tài khoản đang dùng.

| Loại lỗi đồng bộ | Hệ thống làm gì | Quản trị viên cần làm |
|---|---|---|
| Tạm thời: hết thời gian chờ, mất mạng, Google đang lỗi, vượt giới hạn tần suất | Giữ tệp ở **Pending**, thử lại sau 1 phút, không tính lượt thử | Không cần làm gì. Nếu kéo dài, kiểm tra mạng của máy chủ |
| Cấu hình, đăng nhập hoặc hết dung lượng: mã đăng nhập hết hạn hay bị thu hồi, Client ID/Secret sai, chính sách Google Workspace chặn, Drive đã đầy | Giữ tệp ở **Pending**, thử lại sau 5 phút, không tính lượt thử | Client ID/Secret sai thì nhập lại, lưu rồi kết nối lại; bị chính sách chặn thì nhờ quản trị Google Workspace cho phép ứng dụng; Drive đầy thì giải phóng hoặc mua thêm dung lượng; còn lại bấm **Đổi tài khoản Google** để đăng nhập lại. Tệp tự đồng bộ tiếp trong vòng 5 phút |
| Lỗi của riêng tệp: mất tệp nguồn trên máy chủ, không có quyền với tệp trên Drive, không tìm thấy thư mục, nội dung không khớp | Thử tối đa 3 lần rồi chuyển **Failed** và thông báo Admin một lần | Mở dự án trong thông báo, sửa nguyên nhân rồi bấm **Gửi lại lên Drive**. Kết nối lại tài khoản cũng đưa mọi tệp **Failed** về hàng đợi |

| Trạng thái kết nối | Nghĩa |
|---|---|
| `Connected` | Đang đồng bộ |
| `Read only` | Tài khoản thấy thư mục nhưng không thêm tệp được |
| `Invalid folder` | Mã thư mục không phải thư mục đang tồn tại, hoặc tài khoản không thấy thư mục đó |
| `Reconnect required` | Cần quản trị viên đăng nhập lại: mã đăng nhập thiếu, hết hạn, bị thu hồi hoặc bị chính sách Google Workspace chặn |
| `Configuration error` | Cần quản trị viên: kiểm tra Client ID, Client Secret, việc bật Google Drive API trong Google Cloud và quyền đã cấp, rồi kết nối lại |
| `Unavailable` | Lỗi tạm thời; trang tự kiểm tra lại mỗi 30 giây, không cần kết nối lại |

**Cảnh báo cho Admin.** Khi đồng bộ dừng vì lỗi chỉ người mới sửa được (cấu hình, đăng nhập, thư mục gốc không ghi được, Drive đầy), Admin nhận thông báo **Google Drive đã ngừng đồng bộ**, tối đa một lần trong 24 giờ. Hệ thống kiểm tra khi có việc cần đồng bộ. Không cảnh báo khi bạn đã **Ngắt kết nối** hoặc khi lỗi chỉ tạm thời.

**Đổi thư mục gốc, định danh triển khai hoặc đường dẫn** chỉ áp dụng cho thư mục tạo sau đó; tệp và thư mục cũ không bị chuyển hay xóa. Với thư mục đã liên kết: lưu đồng bộ ở trạng thái tắt, chờ các tệp đang xử lý xong, lưu cấu trúc mới khi vẫn tắt, kiểm tra đường dẫn rồi mới bật lại. Hệ thống từ chối đổi cấu trúc khi đang xử lý hoặc đồng bộ đang bật.

#### 3.7.2 Cấu trúc thư mục

Mỗi dự án có cây 8 thư mục theo PRD v2, tạo tự động khi Drive đang kết nối:

| Thư mục | Loại hồ sơ trên hệ thống | Tệp tự đưa vào từ |
|---|---|---|
| `01_CoHoi_BaoGia` | Hồ sơ cơ hội, báo giá | Báo giá |
| `01_CoHoi_BaoGia/01_KhaoSat` | Khảo sát | Khảo sát |
| `02_HopDong` | Hợp đồng | Hợp đồng, phụ lục (mọi loại hợp đồng) |
| `03_ThietKe/01_Concept` | Concept | Chỉ tải trực tiếp |
| `03_ThietKe/02_CoSo` | Thiết kế cơ sở | Hồ sơ thiết kế cơ sở |
| `03_ThietKe/03_ChiTiet_IFC` | Bản vẽ IFC | Chỉ tải trực tiếp |
| `03_ThietKe/04_ShopDrawing` | Shop drawing | Shop drawing |
| `04_PhapLy` | Pháp lý | Hồ sơ nộp và giấy phép |
| `05_ThiCong/01_ChuanBi` | Chuẩn bị thi công | Màn hình chuẩn bị thi công |
| `05_ThiCong/02_NhatKy_BaoCao` | Nhật ký và báo cáo công trường | PDF nhật ký đã xác nhận; còn lại tải trực tiếp |
| `05_ThiCong/03_ChatLuong_NghiemThu` | Thi công và nghiệm thu | Nghiệm thu; tệp trình mẫu vật tư và xác nhận (PH-06) |
| `05_ThiCong/04_ATLD_HSE` | An toàn lao động | PDF vi phạm đã đóng; còn lại tải trực tiếp |
| `05_ThiCong/05_QS_KhoiLuong` | Khối lượng | PDF đợt khối lượng PM duyệt (hoặc Phòng CM duyệt theo luồng cũ); còn lại tải trực tiếp |
| `06_CungUng` | Cung ứng và vật tư | RFQ, PDF phiếu kho, điều chuyển thiết bị và đánh giá nhà cung cấp; còn lại tải trực tiếp |
| `07_TaiChinh` | Tài chính | Chỉ tải trực tiếp |
| `08_BanGiao_BaoHanh` | Bàn giao và bảo hành | Hoàn công, bàn giao |

"Tải trực tiếp" là tải ở trang chi tiết dự án và chọn đúng loại hồ sơ. Bảng trên là đường dẫn mặc định; **cả 16 đường dẫn đều sửa được** trong Cài đặt Drive, miễn không có hai loại hồ sơ dùng chung một đường dẫn. Cách đổi xem mục 3.7.1: tắt đồng bộ rồi mới lưu; thư mục ở đường dẫn mới được tạo ở lần đồng bộ sau, thư mục đã có trên Drive không bị đổi tên, chuyển hay xoá. Người không phải quản lý dự án chỉ thấy loại hồ sơ thuộc quyền xem của mình (ví dụ Tài chính cần quyền xem thanh toán). Quyền truy cập do hệ thống kiểm soát; chia sẻ nhóm trên Drive chưa đồng bộ.

Hệ thống còn dùng đường dẫn mặc định cũ được tự chuyển sang cây này khi nâng cấp. Trên Drive không có gì bị chuyển hay xoá: thư mục cũ và tệp trong đó giữ nguyên, vẫn tải về được từ hệ thống, nhưng thay đổi sau này trong thư mục cũ trên Drive không còn được cập nhật về. Đường dẫn tự đặt thì giữ nguyên.

#### 3.7.3 Đồng bộ và xóa tệp

- Khi Drive ngắt kết nối vẫn tải lên được: tệp lưu tạm trên máy chủ, hiện **Pending**. Khi kết nối lại, tệp được đẩy lên, kiểm tra nội dung rồi xóa bản tạm. Chỉ lỗi của riêng tệp mới tính vào giới hạn 3 lần thử tự động ([3.7.1](#371-kết-nối-google-drive)); tệp lỗi dùng **Gửi lại lên Drive** (vẫn dùng được khi đã hết lượt tự động). Không thử lại hay xóa được tệp đang đồng bộ.
- Tài liệu trong `02_HopDong` và `07_TaiChinh` chỉ người có quyền xem thanh toán và PM của Dự án mở được, trên web lẫn trên Drive. Trên web, cũng chỉ họ tải lên trực tiếp, xóa và phân loại được. Người tạo Dự án và người xem được mọi Dự án không tự có quyền này. Tệp đính kèm một hồ sơ phát sinh hoặc xin gia hạn vẫn tải được từ hồ sơ đó.
- Tải tệp luôn qua hệ thống để kiểm quyền. Google Docs/Sheets/Slides gốc chỉ mở qua liên kết Drive, không tải nhị phân được.
- Tệp thêm hoặc sửa trực tiếp trong thư mục Drive được quản lý sẽ hiện trong danh mục. Hai bên cùng sửa thì giữ cả hai để xác nhận.
- Tệp thuộc phân hệ khác phải xóa ở phân hệ đó. Tệp đang được hồ sơ QA/QC hoặc QS tham chiếu không xóa được ở đâu cả; xử lý ở hồ sơ nguồn trước. Hồ sơ đã duyệt giữ bằng chứng của nó.

| Công tắc | Bật | Tắt |
|---|---|---|
| **Xóa trên web → xóa trên Drive** (mặc định tắt) | Xóa tài liệu trên hệ thống thì chuyển tệp Drive vào thùng rác; xóa dự án thì xóa cây thư mục Drive rỗng đã kiểm | Tệp và thư mục Drive được giữ, chỉ gỡ liên kết |
| **Xóa trên Drive → xóa trên web** (mặc định bật) | Trong thư mục đang liên kết, tệp bị xóa hoặc chuyển vào thùng rác trên Drive được đánh dấu đã xóa trên web | Bản ghi trên web được giữ, chuyển sang **Không tìm thấy trên Drive** |

Tệp tải lên chưa liên kết và chỉ có trên máy chủ bị xóa ngay. Tệp lạ, tệp dùng chung và tài liệu CRM độc lập được bảng ảnh hưởng bảo vệ khi xóa dự án.

**Kiểm tra tệp trên Drive.** Hệ thống kiểm tra lại từng tệp đã đồng bộ theo **Chu kỳ kiểm tra tệp** trong Cài đặt Drive (mặc định 6 giờ, từ 1 đến 168), kể cả tệp nằm ở thư mục không còn liên kết. Việc kiểm tra chỉ đổi trạng thái, **không gỡ hồ sơ và không đụng tới Drive**; người vận hành quyết định bước tiếp theo. Lỗi mạng, hết thời gian chờ, thiếu quyền hay mất kết nối không làm đổi trạng thái. Riêng với thư mục đang liên kết, công tắc **Xóa trên Drive → xóa trên web** vẫn áp dụng như bảng trên (đối soát thư mục, thường trong vài phút).

| Trạng thái | Khi nào | Cách xử lý |
|---|---|---|
| **Không tìm thấy trên Drive** | Tệp ở thùng rác, hoặc không còn thấy (đã xóa vĩnh viễn hay tài khoản đang kết nối không có quyền) | Khôi phục trên Drive rồi **Kiểm tra lại**; nếu máy chủ còn bản gốc thì **Gửi lại lên Drive** (tạo tệp mới; nếu sau đó khôi phục cả tệp cũ trong thư mục đang liên kết, nó có thể hiện thêm như tệp nhập từ Drive) |
| **Tệp trên Drive không khớp** | Tệp rỗng (0 byte); hoặc nội dung khác bản đã tải lên, ở thư mục không còn liên kết | Khôi phục phiên bản đúng trên Drive rồi **Kiểm tra lại** |

- Sửa nội dung tệp trong thư mục đang liên kết vẫn được cập nhật về như trước, không bị coi là lỗi.
- **Tải xuống** dùng bản gốc trên máy chủ nếu còn. Không còn bản nào thì nút này ẩn; tệp tải trực tiếp thường không còn bản trên máy chủ sau khi đã đồng bộ.
- Tệp có thể xóa theo quyền hiện có; tệp sinh từ phân hệ khác vẫn phải xóa hoặc thay ở phân hệ đó.
- Bản ghi "Đã đồng bộ" nhưng chưa từng lên Drive được đưa lại vào hàng chờ khi máy chủ còn tệp; không còn tệp thì chuyển **Không tìm thấy trên Drive** và phải tải lên lại.
- Trạng thái khảo sát tương ứng hiện **lỗi đồng bộ** kèm lý do. Hai bước yêu cầu tệp "Đã đồng bộ" (ví dụ trình duyệt thiết kế, phát hành IFC) không nhận tệp đang lỗi. Minh chứng chuẩn bị thi công, QA/QC và QS **chưa** bị chặn vì tệp lỗi.
- Admin nhận thông báo **Google Drive: có tệp bị mất hoặc hỏng**, tối đa một lần trong 24 giờ. Mỗi lần đổi trạng thái được ghi nhật ký.

**Thư mục dự án bị xóa trên Drive.** Hệ thống không tải tệp vào thư mục trong thùng rác: tệp chờ trên máy chủ và Admin được báo. Khôi phục thư mục trên Drive (tệp tự đồng bộ tiếp), hoặc bấm **Tạo lại thư mục** ở đầu trang dự án. Thư mục trong thùng rác không bị đụng tới.

Tệp và thư mục trong thùng rác Drive [bị Google xóa vĩnh viễn sau 30 ngày](https://support.google.com/drive/answer/2375102), nên cần xử lý sớm.

#### 3.7.4 Quyền thư mục Drive theo đội dự án

Công tắc **Cấp quyền thư mục Drive cho đội dự án** trong **Cài đặt > Google Drive** mặc định tắt. Khi bật (nhớ bấm **Lưu**):

- Quản lý dự án và thành viên toàn dự án đang hiệu lực có quyền xem Dự án được quyền **Người xem** trên các thư mục danh mục mà họ xem được trên web. Họ mở thư mục từ mục "Được chia sẻ với tôi", hoặc mở tệp bằng liên kết trong Tài liệu dự án. Tên thư mục trên Drive không kèm mã dự án, nên xem đường dẫn của thư mục để biết dự án. Thư mục gốc của dự án không được chia sẻ.
- Thư mục chỉ được cấp khi người đó đọc được mọi tài liệu trong đó, kể cả tài liệu đã xóa trên web mà tệp còn trên Drive.
- Chỉ email thuộc tên miền công ty được cấp. Email phải là tài khoản Google. Google không gửi thư mời.
- Rời đội, mất quyền, đổi email, khóa tài khoản hoặc tắt công tắc: hệ thống thu hồi quyền đã cấp kể cả khi đang truyền tệp. Tệp chờ khi còn quyền cần thu hồi. Tệp cũng chờ, và Admin nhận thông báo, khi hệ thống chưa xác minh được thư mục nằm trong thư mục gốc và ngoài thư mục dự án khác: đưa thư mục về đúng chỗ trên Drive để đồng bộ tiếp.
- Hệ thống xử lý lần lượt từng dự án và thu hồi quyền trước khi cấp. Khi bật lần đầu với nhiều dự án, quyền được cấp dần trong lúc tệp mới vẫn được đẩy lên.
- Xóa dự án mà giữ thư mục trên Drive: nếu hệ thống không còn mở được thư mục đó, Admin nhận thông báo để gỡ quyền bằng tay.
- Quyền cấp tay trên Drive không bị hệ thống gỡ. Quyền do hệ thống cấp mà bị gỡ tay trên Drive không tự cấp lại; tắt rồi bật công tắc để cấp lại.
- Khi bạn phân loại một tệp chưa phân loại, thành viên bị tạm thu hồi quyền thư mục đích và được cấp lại ở lượt đối chiếu kế tiếp. Nếu hệ thống báo đang thu hồi quyền, hãy phân loại lại sau ít phút.

Danh sách **Quyền thư mục cần xử lý** ở cùng trang nêu người, thư mục, lý do, việc cần làm và nút **Thử lại**. Khi công tắc tắt hoặc Drive không dùng được, danh sách nêu cả những quyền chưa thu hồi; khi Drive không dùng được thì không có nút Thử lại. Dòng "Email là địa chỉ nhóm" cũng không có nút Thử lại: đổi người đó sang email riêng ở màn **Người dùng**, hệ thống cấp ở lượt đối chiếu kế tiếp. Admin nhận thông báo khi có quyền chưa thu hồi được, tối đa một lần trong 24 giờ.

Điều kiện và lưu ý:

- Tài khoản đang kết nối phải được phép chia sẻ thư mục (trên Shared Drive là Người quản lý, hoặc Người quản lý nội dung khi Shared Drive cho phép) và Shared Drive không giới hạn chỉ thành viên.
- Ban giám đốc xem toàn bộ bằng cách được thêm làm thành viên Shared Drive với vai trò Người xem. Khi người đó nghỉ việc, gỡ tay trong Shared Drive.
- Thành viên Shared Drive thấy mọi thư mục, hệ thống không liệt kê và không gỡ họ. Chỉ để tài khoản đang kết nối và ban giám đốc là thành viên. Khi một người nghỉ việc, gỡ thêm quyền cấp tay và tư cách thành viên Shared Drive của họ.
- Muốn tắt đồng bộ, ngắt kết nối hoặc đổi tài khoản Drive: tắt công tắc này trước và chờ danh sách quyền được thu hồi. Khi Drive không kết nối, hệ thống không thu hồi được.

### 3.8 Báo cáo và KPI

**Sơ đồ luồng chính.** Chỉ vẽ phần đã có trong hệ thống. Quy tắc chi tiết nằm ở `specs/009-reports-kpi/spec.md`.

*Từ bản ghi nguồn đến khóa kỳ KPI*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Bản ghi nguồn: công việc<br/>Đã xác nhận KPI, hồ sơ<br/>nguồn đã duyệt"] --> B["Tính phần định lượng, mặc<br/>định 70%: điểm từ 0 đến<br/>120"]
  B --> C["Người có quyền chấm KPI<br/>chấm 5 tiêu chí, mặc định<br/>30%"]
  C --> D{"Điều kiện khóa kỳ"}
  D -->|"Thiếu đánh giá, không<br/>có số liệu định lượng,<br/>khiếu nại còn mở, loại<br/>trừ chưa duyệt, thiếu<br/>mục tiêu hoặc dữ liệu<br/>nguồn lỗi"| E["Server từ chối khóa"]
  E --> B
  D -->|"Đủ"| F["HCNS khóa kỳ: giữ nguyên<br/>kết quả, mục tiêu, tỷ lệ,<br/>tên chỉ số"]
  F --> G["Không mở khóa lại"]
```

*Loại trừ bản ghi*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Đề nghị loại trừ: chỉ số,<br/>bản ghi, lý do trong danh<br/>mục, giải thích"] --> B{"Người duyệt"}
  B -->|"Ban giám đốc: mọi bản<br/>ghi"| C["Duyệt hoặc từ chối, cần<br/>ghi chú và quyền duyệt<br/>loại trừ"]
  B -->|"PM: chỉ bản ghi của dự<br/>án mình quản lý"| C
  C -->|"Duyệt"| D["Duyệt và tính lại kỳ cùng<br/>thành công hoặc cùng không<br/>lưu"]
  C -->|"Từ chối, cần ghi chú"| E["Đề nghị bị từ chối"]
  D --> F["Bản ghi chuyển sang phần<br/>đã loại trừ của bằng chứng"]
```

*Khiếu nại KPI tháng*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Nhân viên khiếu nại KPI<br/>tháng của mình"] --> B{"Trong hạn? Mặc định 2 ngày<br/>sau khi tháng kết thúc"}
  B -->|"Quá hạn"| C["Server từ chối"]
  B -->|"Trong hạn"| D["Người chấm và người khóa<br/>kỳ nhận thông báo"]
  D --> E["Chỉ họ đóng khiếu nại kèm<br/>câu trả lời"]
  E --> F["Cho phép khóa kỳ"]
```

#### 3.8.1 Bảng điều khiển

**Tổng quan công việc** là trang chủ quản trị, hiện hồ sơ chờ duyệt, việc của bạn, ba nhóm số liệu và số việc cần theo dõi theo quyền (xem đoạn **Trang chủ** ở [mục 7](#7-trang-quản-trị)).

Ba nhóm là **Toàn công ty** (cần xem mọi dự án), **Theo phòng ban** và **Của tôi**. Mỗi lần hiện một nhóm, chọn bằng hàng nút phía trên. Mỗi nhóm có bốn mục:

- **Dự án và hợp đồng**: số dự án theo trạng thái. Ở nhóm phòng ban vành này tên **Công việc trong dự án** và đếm công việc Chưa bắt đầu, Đang làm, Quá hạn, Xong. Dưới vành là số hợp đồng chủ đầu tư đang thực hiện, khi bạn có quyền xem hợp đồng.
- **Tiến độ**: trung bình % đã làm của các dự án đang chạy, phần đỏ là mức chậm của các dự án trễ quá ngưỡng.
- **Khối lượng** (cần quyền xem QS): % khối lượng đã làm so với BOQ hợp đồng. Phòng ban chưa có số liệu này.
- **Chi phí** (cần quyền xem lợi nhuận dự án): chi phí đã dùng trên Dự chi, vượt 100% thì tô đỏ. Phòng ban chưa có số liệu này.

Mỗi vành có nút **Xem số liệu** liệt kê từng dự án, số dùng để tính và lý do khi dự án chưa có số liệu. Nhóm **Của tôi** còn đếm việc của bạn đang trễ, đúng hạn và sớm. Số liệu dòng tiền trên trang chủ là mục tiêu. Tỷ lệ trúng thầu có ở trang **Đấu thầu** ([3.1.5](#315-đấu-thầu)).

#### 3.8.2 Báo cáo dự án

Người có quyền xem báo cáo dự án mở **CRM → Báo cáo dự án** (`/admin/reports/projects`) để xem các dự án được phép. Danh sách một dòng mỗi dự án, gồm trạng thái, quản lý dự án, thời gian thực hiện và số hạng mục quá hạn (thi công, nghiệm thu, giấy phép cộng lại). Bấm vào một dự án để mở trang riêng của dự án đó: phần đầu nêu tiến độ thiết kế, số quá hạn và giá trị hợp đồng hiện tại; bên dưới là các tab Công việc thi công, Nghiệm thu, Giấy phép, Tài chính theo hợp đồng, Kiểm soát CM theo hồ sơ nguồn và Chỉ số chưa khả dụng. Bộ lọc dự án, khoảng ngày và tab đang xem lưu trên URL để tải lại hoặc gửi cho người khác.

Báo cáo hiện: tiến độ thiết kế có trọng số (khi kế hoạch cơ sở đủ; Dự án có nhiều Hồ sơ thiết kế lấy trung bình các hồ sơ chưa huỷ, và nêu mã hồ sơ còn thiếu kế hoạch cơ sở trên màn hình lẫn bản xuất), số lượng theo trạng thái thi công và nghiệm thu, việc quá hạn, cảnh báo giấy phép (giấy phép gắn theo Dự án; Dự án chưa có giấy phép nào thì ghi chưa có dữ liệu), giá trị báo giá/hợp đồng/đợt thanh toán theo hợp đồng. Người có quyền xuất báo cáo dự án tải XLSX hoặc PDF theo bộ lọc, bằng ngôn ngữ giao diện.

Báo cáo và tệp xuất chỉ hiện số tiền báo giá khi bạn có quyền xem báo giá. Bạn cần quyền xem hợp đồng để thấy giá trị hợp đồng, phát sinh và số tiền từng đợt thanh toán.

Số tiền đợt thanh toán là giá trị theo lịch hợp đồng, không phải tiền mặt, doanh thu hay công nợ. S-Curve lịch sử, tỷ lệ nghiệm thu, tài chính theo sổ thực tế, tồn kho, mức dùng BOQ, hiệu quả nhà cung cấp hiện ghi rõ "chưa có dữ liệu" theo từng nguồn, không tính số thay thế. Bộ lọc nâng cao lưu sẵn là mục tiêu.

#### 3.8.3 Đánh giá KPI

Điểm tháng gồm phần định lượng (mặc định 70%) và phần quản lý trực tiếp chấm (mặc định 30%).

| Bước | Ai làm | Làm ở đâu |
|---|---|---|
| 1. Cấu hình mục tiêu, trọng số, vai trò | Quản trị viên | `/admin/kpi/configuration` |
| 2. Tính điểm tháng | Nhân viên, quản lý hoặc HCNS | `/admin/kpi`, nút **Tính KPI** |
| 3. Chấm 5 tiêu chí, mỗi tiêu chí 0-100 | Người có quyền chấm KPI (mặc định là Trưởng bộ phận và Ban Giám đốc), không tự chấm mình | `/admin/kpi`, mục **Quản lý trực tiếp đánh giá** |
| 4. Khóa kỳ, hạn mặc định là ngày 5 tháng sau | HCNS | `/admin/kpi`, thẻ **Việc tiếp theo** (một người) hoặc mục **Khóa kỳ KPI tháng** (cả tháng) |

Người khóa kỳ mở `/admin/kpi` sẽ thấy ngay tháng vừa kết thúc; người khác thấy tháng hiện tại. Đổi tháng bằng hai nút mũi tên hoặc chọn tháng và năm.

**Việc tiếp theo.** Với kỳ đang mở, thẻ đầu trang ghi ba bước Tính KPI, Quản lý chấm điểm, Khóa kỳ, bước đang làm, việc cần làm và lý do chưa khóa được. Trong danh sách khóa kỳ cả tháng, người sẵn sàng đứng đầu; bấm vào tên để mở KPI của người đó.

**Xem KPI.** Nhân viên thấy KPI của mình. Người có quyền chấm KPI thấy thêm người mình được chấm, ở mọi phòng. Người có quyền xem toàn bộ thấy mọi người. Không ai tự chấm KPI của mình. Khi chấm, người đánh giá thấy số công việc phòng ban của nhân viên đến hạn trong tháng: đúng hạn, trễ hạn và chưa đến hạn.

**Đổi vị trí giữa tháng.** Trong tháng đang chạy, kỳ KPI theo vai trò hiện tại của nhân viên. Khi tháng đã kết thúc, hoặc nhân viên đã nghỉ, kỳ giữ vị trí đã lưu lúc tính.

**Bằng chứng.** Mỗi chỉ số liệt kê các bản ghi nguồn theo mã và tên, kèm giá trị từng bản ghi đóng góp.

**Cách tính điểm từng chỉ số.** Đạt mục tiêu được 100 điểm. Điểm thấp nhất là 0 và cao nhất là 120.

- Cao hơn là tốt: điểm = giá trị thực / mục tiêu × 100. Ví dụ mục tiêu 25%, đạt 20% thì được 80 điểm.
- Thấp hơn là tốt: điểm giảm dần từ mục tiêu (100 điểm) đến mức 0 điểm. Ví dụ mục tiêu 72 giờ, mức 0 điểm 144 giờ, thực tế 108 giờ thì được 50 điểm. Để trống mức 0 điểm thì hệ thống lấy gấp đôi mục tiêu. Mục tiêu bằng 0 thì phải nhập mức 0 điểm.

| Trạng thái chỉ số | Cách xử lý | Chặn khóa kỳ |
|---|---|---|
| Đã tính | Có số liệu và mục tiêu | Không |
| Thiếu dữ liệu nguồn | Trong tháng không có bản ghi; bỏ qua và chia trọng số cho chỉ số còn lại | Không |
| Chưa có nguồn dữ liệu | Phân hệ cung cấp số liệu chưa có; bỏ qua như trên | Không |
| Thiếu cấu hình mục tiêu | Quản trị viên nhập mục tiêu rồi tính lại | Có |
| Dữ liệu nguồn lỗi | Sửa bản ghi nguồn rồi tính lại | Có |

Hệ thống đặt sẵn mục tiêu khởi đầu cho 14 chỉ số: 100% cho chi phí so với ngân sách và 12 chỉ số đúng hạn hoặc đầy đủ, 5% cho độ lệch S-Curve. Người có quyền cấu hình KPI sửa được. Chỉ số còn lại cần nhập mục tiêu trước khi khóa kỳ.

Kỳ cũng chưa khóa được khi thiếu đánh giá của quản lý, khi không có chỉ số định lượng nào có số liệu, khi nhân viên còn khiếu nại chưa xử lý, hoặc khi còn đề nghị loại trừ chưa được duyệt. Kỳ đã khóa giữ nguyên kết quả, mục tiêu, tỷ lệ và tên chỉ số, kể cả khi cấu hình đổi sau đó. Không mở khóa lại được. Đổi số ngày khiếu nại hay bật tắt tự tính không bắt phải tính lại. Khi tính hoặc khóa cả tháng đã qua, hệ thống chỉ lấy người có kỳ KPI trong tháng đó, tức người đã đi làm tháng đó.

**Loại trừ có duyệt.** Khi một bản ghi trễ không do lỗi của nhân viên (ví dụ chủ đầu tư giao mặt bằng trễ), người xem được KPI của nhân viên đó chọn chỉ số, bản ghi, lý do và ghi giải thích trong mục **Loại trừ bản ghi**. Lý do lấy từ danh mục `kpi_exclusion_reason` trong Danh mục dùng chung, quản trị viên thêm hoặc tắt được. Ban Giám đốc duyệt hoặc từ chối mọi bản ghi; PM chỉ duyệt bản ghi thuộc dự án mình quản lý (cả hai cần quyền `analytics.kpi.exclusions.approve`), kèm ghi chú. Người đề nghị và chính người được chấm không tự duyệt được. Khi có đề nghị mới, Ban Giám đốc và PM của dự án có bản ghi nhận thông báo. Bấm thông báo mở trang KPI kèm thẻ đề nghị để duyệt hoặc từ chối; thẻ chỉ có đề nghị, nên PM duyệt được cả khi không xem được KPI của người đó. PM không xem được KPI của người đó thì sau khi duyệt không nhận lại nội dung KPI. Duyệt và tính lại kỳ cùng thành công hoặc cùng không lưu; bản ghi chuyển sang phần đã loại trừ của bằng chứng. Bản ghi có dữ liệu lỗi được loại trừ thì chỉ số hết lỗi. Mọi bước đều có trong nhật ký thao tác.

**Khiếu nại.** Nhân viên gửi khiếu nại về KPI tháng của mình trong mục **Khiếu nại kết quả KPI**, đến hết số ngày sau khi tháng kết thúc do quản trị viên đặt (mặc định 2 ngày). Người chấm và người khóa kỳ nhận thông báo. Chỉ họ đóng được khiếu nại, kèm câu trả lời. Khiếu nại còn mở thì kỳ của nhân viên đó không khóa được.

**Cấu hình.** Chỉ quản trị viên và Ban Giám đốc cấu hình KPI. Kế toán và Trưởng phòng Kinh doanh, Tài chính vẫn xem và xuất KPI nhưng không sửa cấu hình, nên không ai tự sửa mục tiêu của mình. Hệ thống có sẵn 11 vị trí, 33 chỉ số và 5 tiêu chí; 14 chỉ số có mục tiêu khởi đầu, chỉ số còn lại do người cấu hình KPI nhập. Quản trị viên sửa được vai trò thuộc vị trí, người đánh giá, tỷ lệ định lượng riêng, trọng số, mục tiêu, điểm sàn, điểm trần, ngày khóa, số ngày khiếu nại và tự tính hằng đêm (mặc định tắt). Ô số để trống bị từ chối ngay tại ô đó, không lưu thành 0. Tổng trọng số của một vị trí phải bằng 100%. Thay đổi áp dụng cho kỳ chưa khóa ở lần tính tiếp theo.

Quản trị viên thêm, đổi tên và đổi thứ tự vị trí, chỉ số và tiêu chí bằng nút **Thêm** và **Sửa**. Hộp thoại chỉ nhập tên tiếng Việt. Tên Anh, Trung, Nhật dịch trong **Dịch nội dung** (`/admin/translations`), nơi mục mới hiện là chưa dịch; đổi tên tiếng Việt giữ nguyên bản dịch đã có. Người khác vừa lưu mục đó thì hệ thống báo tải lại trước khi lưu. Chỉ số mới chọn một cách tính có sẵn trong danh mục cách tính. Mục mới bắt đầu ở trạng thái tắt với trọng số 0, để quản trị viên chỉnh trọng số rồi bật. Mục đã có lịch sử thì tắt, không xóa.

| Vị trí | Vai trò mặc định | Chỉ số có số liệu |
|---|---|---|
| Quản lý dự án | `PM` | 2/3 |
| Chỉ huy trưởng | `SITE_COMMANDER` | 3/3 |
| QA/QC công trường | `SITE_QAQC` | 3/3 |
| QS công trường | `SITE_QS` | 2/3 |
| Cung ứng | `PROCUREMENT` | 3/3 |
| Kinh doanh | `SALE` | 3/3 |
| Đấu thầu | `TENDER_QS` | 3/3 |
| Thiết kế | `ARCHITECT`, `STRUCT_ENGINEER`, `MEP_ENGINEER` | 3/3 |
| Pháp lý | `LEGAL_OFFICER` | 3/3 |
| Kế toán dự án | `ACCOUNTANT` | 3/3 |
| Hành chính nhân sự | `HR` | 1/3 |

Chỉ số chưa có nguồn hiện "Chưa có nguồn dữ liệu" và không tính vào điểm. Phần kiểm tra ATLĐ định kỳ của chỉ số an toàn và tỷ lệ khiếu nại của chỉ số QS thầu phụ cũng chưa có nguồn. `DEPT_HEAD`, `DESIGN_MANAGER` và `WAREHOUSE` chưa thuộc vị trí KPI nào; quản trị viên gắn thêm được. Nguồn và cách tính từng chỉ số: [KPI Framework and Source Evidence](application_developer.md#719-kpi-framework-and-source-evidence).

### 3.9 Thông báo và tính năng dùng chung

**Sơ đồ luồng chính.** Chỉ vẽ phần đã có trong hệ thống. Quy tắc chi tiết nằm ở `specs/010-platform/spec.md`.

*Luồng duyệt cấu hình được*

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

- Ở **Cài đặt → Luồng duyệt → Sửa**, mỗi bước có **Tên bước**, **Thời hạn xử lý (giờ)** và **Vai trò duyệt**. Ô **Vai trò duyệt** có ô tìm kiếm riêng của bước và hai tab **Nhóm vai trò** và **Vai trò**; vai trò hoặc nhóm đã tích hiện thành thẻ bỏ được ngay. Dòng "Người có thể được chọn duyệt" bên dưới liệt kê tên những người đủ điều kiện.
- Khi gửi duyệt, người gửi chọn một người trong số đó; người ấy duyệt xong là bước hoàn tất. Hệ thống không tự chọn người thay người gửi.
- Muốn thêm hoặc bớt người duyệt được bước này, đổi vai trò của người đó ở **Người dùng** hoặc đổi vai trò của bước ở đây.

*Xóa vĩnh viễn aggregate*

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

| Tính năng | Tình trạng |
|---|---|
| Trung tâm thông báo: bảng kéo xuống, trang danh sách, phân theo phân hệ, đánh dấu đã đọc, xóa, mở bản ghi | Đã triển khai |
| Đăng nhập, quên mật khẩu, hồ sơ cá nhân | Đã triển khai (xem [5](#5-đăng-nhập-mật-khẩu)) |
| Thanh bên thu gọn/mở rộng, menu trên mobile, trang lỗi 403 | Đã triển khai |
| Vai trò và phân quyền | Đã triển khai (xem [4](#4-vai-trò-và-phân-quyền)) |
| Trình dựng luồng duyệt kéo thả | Mục tiêu |
| Tìm kiếm toàn hệ thống, bộ lọc lưu sẵn | Mục tiêu |
| Xem nhật ký thao tác đầy đủ | Một phần |
| Dữ liệu chuẩn (trạng thái, nguồn lead, loại hợp đồng, loại vật tư, mẫu checklist) | Một phần |

---

## 4. Vai trò và phân quyền

**Sơ đồ luồng chính.** Chỉ vẽ phần đã có trong hệ thống. Quy tắc chi tiết nằm ở `specs/010-platform/spec.md`.

*Máy chủ kiểm tra mọi yêu cầu*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Yêu cầu API"] --> B{"Server kiểm tra đủ: quyền<br/>của vai trò, tư cách thành<br/>viên dự án, trạng thái bản<br/>ghi, người lập khi quy<br/>trình cần kiểm soát chéo"}
  B -->|"Thiếu một điều kiện"| X["Từ chối"]
  B -->|"Đủ"| F["Thực hiện thao tác"]
```

Quyền gắn với vai trò; mỗi vai trò là một bộ quyền quản trị viên chỉnh được. Menu và nút chỉ hiện khi bạn có quyền, nhưng hệ thống luôn kiểm tra lại ở máy chủ: ẩn nút không phải là cách chặn duy nhất. Ngoài quyền, hệ thống còn xét bạn có thuộc dự án không, bản ghi đang ở trạng thái nào và bạn có phải người lập không.

**Nguyên tắc chung**

- Xem toàn bộ không có nghĩa được sửa toàn bộ.
- Người lập không được thẩm định độc lập chính chứng từ của mình khi quy trình cần kiểm soát chéo.
- Quyền theo từng Dự án và từng luồng thiết kế; vào được dự án hay luồng này không mở dự án hay luồng khác.
- Quyền trên một phân hệ không mở rộng sang phân hệ khác. Ví dụ xem được Hợp đồng không có nghĩa xem được Lead nguồn của nó.
- Bốn quyền xem cả phân hệ (Tài chính, Pháp lý, Mua hàng, Thi công) cho xem mọi trang của phân hệ đó mà không cần tích từng quyền xem. Chúng không cho tạo, sửa, duyệt, và phạm vi dự án vẫn như quyền xem từng mục.

### 4.1 Vai trò hệ thống

| Vai trò | Quyền |
|---|---|
| `USER` | Vai trò mặc định khi Quản trị viên chưa gán vai trò nghiệp vụ; chỉ xem và sửa hồ sơ của mình |
| `ADMIN` | Gần như mọi quyền. Xem được người dùng và nhật ký nhưng không tạo/sửa/khóa người dùng, không đổi cấu hình lưu nhật ký, không xóa vĩnh viễn hồ sơ thiết kế không đạt |
| `SUPER_ADMIN` | Toàn bộ quyền. Không tự đổi vai trò, tự khóa mình, hay gỡ SUPER_ADMIN đang hoạt động cuối cùng. Hệ thống có tối đa 2 SUPER_ADMIN đang hoạt động (NICON N-05); muốn thêm người thì đổi vai trò hoặc khóa một SUPER_ADMIN khác trước |

### 4.2 Vai trò nghiệp vụ

Vai trò nghiệp vụ được tạo sẵn và chỉnh ở **Quản lý vai trò** (`/admin/roles`); chỉnh sửa được giữ khi khởi động lại.

| Vai trò | Làm gì trên hệ thống |
|---|---|
| Kinh doanh (`SALE`) | Lead, Cơ hội, Khảo sát, Báo giá, Đấu thầu, Hợp đồng trong phạm vi khách/cơ hội của mình. Tạo Dự án và khởi tạo hồ sơ thiết kế từ Cơ hội |
| Trưởng bộ phận (`DEPT_HEAD`) | Một vai trò cho trưởng của cả 6 phòng; quyền theo phòng của người đó (xem dưới bảng) |
| Cung ứng (`PROCUREMENT`) | Giá đầu vào, BOQ, nhà cung cấp, RFQ, yêu cầu vật tư; nhận máy/nhân công CM đã duyệt, soạn và gắn hợp đồng đầu vào, xác nhận cung ứng. Không ký hợp đồng, không duyệt CM, không duyệt/chi thanh toán |
| Thủ kho (`WAREHOUSE`) | Nhập, xuất, cấp phát vật tư |
| Chủ nhiệm thiết kế (`DESIGN_MANAGER`) | Mọi việc thiết kế của Trưởng bộ phận Thiết kế trừ đóng cả hồ sơ, thêm phối hợp nhà cung cấp/RFQ và xem hợp đồng thầu phụ. Chốt phương án Concept và kiểm tra trước khi phát hành IFC theo luồng mặc định. Không xóa vĩnh viễn hồ sơ thiết kế không đạt (chờ Q-08) |
| Kiến trúc sư, Kỹ sư kết cấu, Kỹ sư MEP (`ARCHITECT`, `STRUCT_ENGINEER`, `MEP_ENGINEER`) | Hồ sơ thiết kế, công việc và bản vẽ theo bộ môn. Không duyệt, không chốt phương án, không phát hành IFC. Không tự tạo Dự án hay khởi tạo luồng từ Cơ hội |
| PM (`PM`) | Quản lý dự án được giao (không tạo được bản ghi bán hàng). Đại diện Phòng CM: chuẩn bị thi công, duyệt độc lập, xuất bản mẫu checklist pháp lý, gắn hồ sơ pháp lý. Được chọn duyệt giá đầu vào và BOQ dự thầu |
| Chỉ huy trưởng (`SITE_COMMANDER`), QA/QC (`SITE_QAQC`) | Việc tại công trường: đề xuất nguồn lực, nhật ký, QA/QC, punchlist, HSE. Nhận và cập nhật đầu việc trong nhóm công việc; Chỉ huy trưởng còn xác nhận đầu việc. Xem danh mục dùng chung (thời tiết, lĩnh vực) |
| Pháp lý (`LEGAL_OFFICER`) | Soạn mẫu checklist pháp lý, quản lý giấy phép |
| QS công trường (`SITE_QS`) | Đo bóc, nghiệm thu khối lượng, VO và đề xuất nguồn lực tại công trường |
| QS đấu thầu (`TENDER_QS`) | Dự toán, BOQ và hồ sơ thầu; soát chi phí khi nộp thầu |
| Kế toán (`ACCOUNTANT`) | Xem hợp đồng đầu ra và đầu vào trên toàn danh mục dự án; cập nhật lịch thu/chi, kế toán phụ trách, ngày thu/chi thực tế; đề nghị thanh toán. Không tạo/sửa thông tin chính, ký, đính kèm, phụ lục, VO hay xóa hợp đồng |
| Hành chính nhân sự (`HR`) | Tuyển dụng, vị trí, tùy chọn tuyển dụng, liên hệ, dữ liệu chuẩn. Không có quyền thanh toán, kỳ kế toán, hợp đồng, duyệt hay đổi mã dự án |
| Ban giám đốc (`BGD`) | Xem rộng toàn công ty, duyệt chọn nhà cung cấp khi vượt A hoặc A để trống, xóa vĩnh viễn hồ sơ thiết kế không đạt |

Có 16 vai trò theo PRD v2 mục 4: 15 vai trò nghiệp vụ trong bảng trên (Kiến trúc sư, Kỹ sư kết cấu và Kỹ sư MEP tính là một) và `ADMIN`.

**Trưởng bộ phận theo phòng.** `DEPT_HEAD` giữ 6 bộ quyền, mỗi phòng một bộ. Người mang vai trò này phải được chọn phòng khi tạo hoặc sửa tài khoản và chỉ nhận bộ quyền của phòng đó:

| Phòng | Bộ quyền mặc định |
|---|---|
| Kinh doanh | Như Trưởng phòng Kinh doanh cũ: duyệt báo giá (bước 1 của luồng mặc định), kích hoạt hợp đồng, kết quả thầu, duyệt tiến độ tổng trước khi ký. Không đổi mã dự án |
| Thiết kế | Như Chủ trì thiết kế cũ: chốt phương án, duyệt thiết kế cơ sở và shop, phát hành IFC, đóng cả hồ sơ, trả lời RFI chờ trưởng thiết kế. Hủy bản nháp chưa trình nội bộ kèm lý do |
| Cung ứng | Như Trưởng phòng Cung ứng cũ: xem báo giá, tải mẫu BOQ. Được chọn duyệt giá đầu vào và BOQ dự thầu. Không còn nằm trong luồng duyệt báo giá mặc định; quyền duyệt giữ lại để báo giá gửi từ trước hoàn tất |
| Thi công (Phòng CM) | Xem toàn bộ thi công, chuẩn bị CM, duyệt cấp CM cho nguồn lực, QA/QC, QS và VO, duyệt nghiệm thu, hoàn công, đóng HSE, xác nhận punchlist. Không duyệt VO cuối (PM vẫn giữ quyền duyệt CM) |
| Tài chính | Như Kế toán, thêm duyệt điều chỉnh tài chính |
| Hành chính nhân sự | Như Hành chính nhân sự |

Trưởng bộ phận của mọi phòng còn xem được mọi dự án, duyệt báo cáo ngày và giao việc trong nhóm công việc. Chỉ Trưởng bộ phận Kinh doanh sửa và xóa được dự án (như Trưởng phòng Kinh doanh trước đây); trưởng các phòng khác chỉ xem. Trong luồng duyệt (`/admin/workflows`), bước của Trưởng bộ phận chọn kèm phòng, ví dụ "Trưởng bộ phận · Cung ứng"; chỉ trưởng của phòng đó duyệt được bước ấy.

**Sửa bộ quyền của từng phòng.** Ở **Quản lý vai trò** (`/admin/roles`), mỗi phòng có một bộ quyền riêng tên "Trưởng bộ phận · {phòng}", ví dụ "Trưởng bộ phận · Tài chính". Trong khung chỉnh sửa, bộ này nằm dưới tên phòng; trong ma trận, mỗi phòng là một cột; trong khung nhóm, chọn phòng rồi bấm khối **Trưởng bộ phận của phòng**. Số người dùng của bộ là số trưởng bộ phận thuộc phòng đó. Mỗi bộ lưu riêng: tick ở phòng Tài chính không đổi phòng Hành chính nhân sự, và thay đổi chưa lưu của phòng này vẫn giữ khi bạn mở phòng khác. Bộ quyền theo phòng không có ô **Nhóm vai trò** và không xóa được từ đây, vì vai trò Trưởng bộ phận dùng chung cho mọi phòng. Thông báo khi một bộ được lưu mở thẳng bộ của phòng đó.

**Bộ quyền ban đầu.** Khi tạo vai trò mới, tạo phòng mới, hoặc mở bộ quyền đang trống của một phòng, bạn chọn **Bắt đầu trống** (mặc định) để tự tick từng quyền, hoặc **Sao chép từ…** rồi chọn một vai trò hay bộ quyền có sẵn. Phòng mới có bộ quyền trưởng bộ phận trống và trang hiện cảnh báo cho đến khi bạn lưu quyền. Sao chép chỉ điền vào bản nháp; bạn thêm, bớt rồi bấm **Lưu**. Sau khi lưu, bản chép không còn liên hệ với bộ mẫu: sửa bộ mẫu sau đó không đổi bản chép. Khi tạo vai trò trong một nhóm mà chọn sao chép, hệ thống không chép thêm quyền chung của nhóm.

**Chuyển sang 16 vai trò.** Lần khởi động đầu tiên sau bản cập nhật N-05, hệ thống tự chuyển người dùng và ghi từng thay đổi vào nhật ký khởi động:

- `SALES_MANAGER`, `DESIGN_LEAD`, `PROCUREMENT_MANAGER` thành `DEPT_HEAD` của Kinh doanh, Thiết kế, Cung ứng. Các quyền quản trị viên đã thêm cho vai trò cũ được chép sang bộ quyền của phòng tương ứng. `CM_MANAGER` và `V_DESIGN_MANAGER`, nếu quản trị viên đã tạo, cũng được chuyển (Thi công, Thiết kế). PRD v2 coi phó phòng là người được ủy quyền. Ủy quyền duyệt có thời hạn chỉ giao cho người cùng vai trò và không có cờ phó phòng, nên phó phòng nhận đủ quyền của Trưởng bộ phận Thiết kế; nếu không muốn vậy, quản trị viên đổi lại vai trò của người đó.
- `DESIGN` thành `ARCHITECT` và nhận quyền của Kiến trúc sư; `CIVIL_ENGINEER`, nếu có, thành `SITE_QAQC`.
- `QS` thành `SITE_QS` nếu người đó đang là QS trong đội một dự án, còn lại thành `TENDER_QS`.
- Bước duyệt đang lưu (luồng duyệt, báo giá và hợp đồng đang duyệt) đổi sang vai trò mới. Bước ghi `QS` thành `TENDER_QS`; nhật ký khởi động ghi rõ từng bước này để quản trị viên đổi sang `SITE_QS` nếu bước đó dành cho QS công trường.

Sau khi chuyển, quản trị viên nên kiểm tra: người nào cần đổi giữa `SITE_QS` và `TENDER_QS`, ai là trưởng Thi công, Tài chính, Hành chính nhân sự (chưa ai được chuyển tự động vào ba phòng này), và các vai trò tự tạo khác vẫn giữ nguyên.

Mỗi người dùng có đúng một vai trò; cần thêm quyền thì sửa bộ quyền của vai trò đó (với `DEPT_HEAD` là bộ quyền của phòng) trong **Quản lý vai trò**. Các vai trò này là bộ quyền, không phải khung 11 vị trí KPI; không gộp hay suy nghĩa vai trò từ nhóm KPI.

### 4.3 Nhóm phòng ban và quản lý vai trò

Vai trò được xếp vào 6 nhóm: CRM (Kinh doanh), Cung ứng (Cung ứng, Thủ kho), Thi công (PM, công trường, Pháp lý, QS công trường, QS đấu thầu), Thiết kế, Tài chính (Kế toán), Hành chính nhân sự. BGĐ và Trưởng bộ phận không thuộc nhóm nào. Đây là đề xuất triển khai; NICON mới nêu 5 phòng và chưa chốt vị trí của Cung ứng và Pháp lý. Nhóm phòng ban cũng là danh sách phòng ban dùng trong tiến độ thiết kế và vị trí tuyển dụng.

Trong **Quản lý vai trò**, quản trị viên:

- Xem vai trò theo nhóm, tìm vai trò và quyền, so sánh nhiều vai trò trên ma trận. Vai trò hệ thống chỉ xem.
- Tạo, sửa, xóa vai trò không phải hệ thống. Khi tạo có thể chép bộ quyền mẫu của nhóm làm điểm bắt đầu; sửa bộ quyền mẫu sau đó không đổi các vai trò đã tạo. Không ai cấp được quyền mình không có.
- Đổi tên hiển thị của vai trò; mã vai trò và quyền giữ nguyên.
- Bấm **Xuất ma trận quyền** để tải file Excel: mỗi quyền một dòng, mỗi vai trò một cột, kèm sheet danh sách vai trò, phòng ban và số người dùng.
- Vai trò giữ bộ quyền theo từng phòng (Trưởng bộ phận) hiện thêm ô **Phòng của Trưởng bộ phận**: chọn phòng để xem và sửa bộ quyền của phòng đó. Người mang vai trò này chỉ nhận bộ quyền của phòng mình.
- Tạo nhóm phòng ban với mã cố định và tên 4 ngôn ngữ. Xóa nhóm phải xem trước ảnh hưởng và gõ mã; bị chặn khi còn vai trò, người dùng thuộc phòng, nhóm công việc, công việc hay bộ quyền liên kết. 6 nhóm có sẵn không xóa được.

Mỗi người dùng có một phòng ban. Vai trò thuộc một nhóm thì phòng ban tự theo nhóm đó (đổi vai trò hoặc chuyển vai trò sang nhóm khác thì phòng ban đổi theo). Trưởng bộ phận thì quản trị viên chọn phòng ở ô **Phòng** trên form người dùng; ô này bắt buộc với vai trò đó, và đổi phòng thì người đó phải đăng nhập lại. Vai trò khác không thuộc nhóm nào thì người dùng không thuộc phòng ban nào.

**Người dùng** (`/admin/users`): tìm, lọc theo vai trò và phòng ban, tạo/sửa, khóa/mở, xóa vĩnh viễn. Xóa vĩnh viễn mở hộp liệt kê dữ liệu gắn tên người đó (hồ sơ họ tạo hoặc phụ trách) và bắt gõ lại email của tài khoản để xác nhận. Tài khoản còn hồ sơ gắn tên thì không xóa được: khóa tài khoản thay vì xóa. Chỉ SUPER_ADMIN được thay đổi người dùng.

### 4.4 Quyền theo nghiệp vụ

| Nghiệp vụ | Ai được làm |
|---|---|
| Dự án | Tạo Dự án: người có cả quyền quản lý Cơ hội và quản lý Dự án. Sửa, chuyển trạng thái: người tạo/quản lý dự án. Đổi mã: chỉ Quản trị hệ thống, trước khi ký hợp đồng. Người chuyển Lead thành Cơ hội là người tạo dự án tự sinh |
| Nhóm công việc | Tạo nhóm theo dự án: người phụ trách Cơ hội, người lập gói thầu, PM dự án, người có quyền phân công nhóm công việc và xem được dự án, hoặc quản trị viên. Giao việc: trưởng phòng nhận việc. Cập nhật tiến độ: người được giao, trưởng nhóm, PM dự án hoặc người quản lý nhóm công việc của phòng sở hữu nhóm, khi nhóm đang thực hiện (việc Pháp lý: người được giao, PM dự án hoặc người quản lý mọi nhóm). Xác nhận: người xác nhận độc lập. Vô hiệu hóa, khôi phục, xóa vĩnh viễn: người thao tác được đầu việc và có thêm quyền **Lưu trữ đầu việc**, **Khôi phục đầu việc** hoặc **Xóa vĩnh viễn đầu việc**. Khi cập nhật, vai trò đang có quyền quản lý nhóm công việc nhận hai quyền đầu; Chỉ huy trưởng và QA/QC không nhận. Quyền xóa vĩnh viễn mặc định chỉ quản trị viên có |

**Vô hiệu hóa đầu việc.** Chọn **Vô hiệu hóa** để chuyển đầu việc và các công việc con
sang trạng thái Disabled. Người có quyền khôi phục đầu việc có thể khôi phục trạng thái trước đó cho cả
nhóm đầu việc trước hạn, nếu nhóm công việc và gói thầu nguồn (nếu có) chưa kết thúc.
Hệ thống lấy số ngày từ **Thời hạn khôi phục** tại lúc vô hiệu hóa. Vô hiệu hóa giữ nguyên
trạng thái và tiến độ của công việc cha. Đầu việc đã vô hiệu hóa không còn chặn phát hành
tiến độ tổng và không nhận email thay đổi tiến độ. Hết hạn, hệ thống dọn tệp đính kèm và
tự xóa vĩnh viễn đầu việc cùng các công việc con. Nếu dọn tệp chưa xong, hệ thống giữ
đầu việc để thử lại. Muốn xóa sớm, mở đầu việc đã vô hiệu hóa, xem ảnh hưởng và xác nhận
**Xóa vĩnh viễn**. Tệp đính kèm cũng bị xóa.
| Báo giá | Kinh doanh tạo/sửa trong phạm vi cơ hội của mình; duyệt và gửi khách là quyền riêng |
| Hợp đồng | Xem theo người phụ trách hoặc theo quyền xem toàn bộ. Chăm sóc khách hàng, email nhắc, tái ký: người quản lý hợp đồng và là người phụ trách (hoặc xem toàn bộ). Quyền Tài chính hay thành viên dự án không cho ghi chăm sóc hay gửi email nhắc |
| Thiết kế | Đội ngũ: người phụ trách hồ sơ. Duyệt công việc: đúng người duyệt được giao. Trình nội bộ: người được chỉ định chỉ xem và góp ý. Chốt phương án, phát hành IFC, quyết định khách: không suy ra từ quyền Xem/Tạo/Sửa/Xóa trên hồ sơ |
| Pháp lý | Gắn hồ sơ, thiết lập: người có quyền quản lý giấy phép. Trưởng nhóm Pháp lý cấu hình gói. Người thực hiện cập nhật và gửi hoàn thành; người duyệt (hoặc Admin) xác nhận/trả lại; người thực hiện không tự duyệt. Chuyển giấy phép sang Đã cấp cần quyền riêng. Soạn mẫu: Pháp lý; xuất bản mẫu: PM/Admin chưa từng soạn/sửa phiên bản đó |
| Thi công | PM: chuẩn bị CM và duyệt cấp 2, không lập hồ sơ BCH. Chỉ huy trưởng, QA/QC, QS: lập hồ sơ công trường. Người lập không duyệt chính hồ sơ đó dù có vai trò khác cho phép |
| Bàn giao | Quyền xem, quyền sửa, quyền hoàn tất tách riêng; có thể giới hạn theo dự án hoặc mở cho mọi dự án ([3.4.4](#344-bàn-giao)) |
| Tài chính | Đề nghị thanh toán chỉ trong dự án mình là thành viên, quản lý hoặc người tạo; xem toàn danh mục cần thêm quyền xem mọi dự án. Đề nghị chỉ được duyệt trong đợt chi tuần, bởi người được chọn lúc khóa đợt; người lập, sửa, gửi, kiểm tra không duyệt đề nghị đó |
| Báo cáo | Báo cáo dự án, tỷ lệ trúng thầu, KPI: theo quyền xem phân hệ nguồn; thiếu quyền thì không hiện số |

Chủ nhiệm thiết kế là người phụ trách thiết kế cấp phòng; Chủ trì thiết kế là vai trò cấp nhóm. Mỗi công việc một người duyệt, người khác theo dõi qua CC; không áp chuỗi duyệt hai cấp của PRD cũ nếu chưa có quyết định mới.

**11 vị trí nghiệp vụ trong PRD của NICON** là trách nhiệm công việc, không phải tên khác của vai trò:

| Vị trí | Trách nhiệm | Trên hệ thống |
|---|---|---|
| PM Phòng CM | Tiến độ, ngân sách, QA/QC, HSE, QS, VO toàn danh mục | `PM`; phần chuẩn bị/duyệt CM đã có, toàn danh mục còn thiếu |
| Chỉ huy trưởng BCH | Điều hành một công trường | `SITE_COMMANDER`; offline/toàn bộ công trường còn thiếu |
| Kỹ sư hiện trường / QA-QC | Bằng chứng hằng ngày, QA/QC, punchlist | Cấp theo quyền thi công cụ thể, không chỉ theo tên vai trò |
| Kỹ sư QS hiện trường | Nghiệm thu khối lượng đầu ra và đầu vào | `SITE_QS` |
| Nhân viên Cung ứng | RFQ, trình phương án chọn nhà cung cấp, mua hàng, đánh giá nhà cung cấp | `PROCUREMENT`, tách với giữ kho |
| Nhân viên Kinh doanh / CRM | Lead, cơ hội, báo giá, doanh thu đầu ra | `SALE`; trưởng phòng là `DEPT_HEAD` Kinh doanh |
| Kỹ sư Đấu thầu / QS văn phòng | Kế hoạch thầu, nộp thầu, dự toán | `TENDER_QS` |
| Kỹ sư / Kiến trúc sư Thiết kế | Công việc thiết kế, revision, bản vẽ bộ môn | Các vai trò thiết kế |
| Kỹ sư Pháp lý & Xin phép | Checklist pháp lý, nộp hồ sơ cơ quan | `LEGAL_OFFICER` |
| Kế toán Dự án | Phải thu, phải trả, dòng tiền, lãi lỗ | `ACCOUNTANT` |
| Hành chính Nhân sự | Tuyển dụng, chốt/xuất KPI, yêu cầu nội bộ | `HR` cho tuyển dụng, khóa và xuất KPI; yêu cầu nội bộ chưa có |

---

## 5. Đăng nhập, mật khẩu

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

**Tạo tài khoản.** Người có quyền quản lý người dùng tạo tài khoản và gán vai trò ở **Người dùng** (`/admin/users`). Nhân viên nhận số điện thoại và mật khẩu từ người tạo (quy trình QT-11, bước 2).

**Đăng nhập** (`/login`) bằng số điện thoại hoặc email và mật khẩu. Trình duyệt giữ phiên khi bạn đóng rồi mở lại. Nếu phiên còn hiệu lực, trang đăng nhập đưa bạn đến trang cần mở hoặc trang mặc định của tài khoản.

Mặc định, sau 60 phút, hệ thống tự gia hạn khi bạn tiếp tục làm việc. Mỗi lần gia hạn thành công, bạn có thêm 30 ngày để dùng lại phiên. Nếu mất mạng hoặc máy chủ tạm lỗi, hãy thử lại khi kết nối ổn định. Nếu phiên hết hạn hoặc tài khoản không còn đủ điều kiện, bạn cần đăng nhập lại để trở về trang đang mở.

Bấm **Đăng xuất** để kết thúc phiên trên các thẻ của cùng trình duyệt. Nếu bạn đổi tài khoản ở thẻ khác, trang sẽ tải lại khi bạn quay lại. Hãy lưu công việc trước khi đổi tài khoản.

**Xác thực hai lớp bằng Microsoft Authenticator.** Hệ thống hỏi mã khi vai trò có quyền **Bắt buộc xác thực hai lớp** hoặc công tắc của tài khoản đang bật. Hai vai trò quản trị hệ thống và Ban Giám đốc có quyền này mặc định. Người quản lý vai trò có thể cấp thêm cho vai trò khác hoặc gỡ khỏi Ban Giám đốc. Tài khoản hết yêu cầu đăng nhập chỉ bằng mật khẩu dù đã cài ứng dụng.

Cài lần đầu, ngay sau khi nhập đúng mật khẩu:

1. Cài Microsoft Authenticator trên điện thoại.
2. Trong ứng dụng, thêm tài khoản, chọn **Tài khoản khác**, rồi quét mã QR trên màn hình. Không quét được thì chọn nhập mã thủ công và nhập khóa hiện cạnh mã QR.
3. Nhập mã 6 số ứng dụng đang hiện rồi bấm **Bật xác thực hai lớp**.
4. Lưu 10 mã khôi phục. Chúng chỉ hiện một lần. Bấm **Tôi đã lưu mã, tiếp tục** để vào hệ thống.

Khi hệ thống hỏi mã, mở Microsoft Authenticator và nhập mã 6 số. Nếu chưa có điện thoại, dùng một mã khôi phục. Mỗi mã khôi phục dùng một lần. Hệ thống báo số mã còn lại.

**Nhập sai mã.** Mỗi mã từ ứng dụng chỉ dùng một lần, nên nếu vừa dùng thì đợi mã kế tiếp. Sau 10 lần sai trong 15 phút, bước nhập mã bị khóa tối đa 15 phút. Từ lần sai thứ 100 liên tiếp, hệ thống chỉ nhận mã khôi phục cho tới khi có người đặt lại xác thực hai lớp.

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

Người có quyền quản lý người dùng mở **Người dùng**, tìm tài khoản và dùng công tắc **Xác thực hai lớp**, kể cả trên tài khoản của mình. Super Admin, Admin và Ban Giám đốc được bật sẵn theo vai trò. Người có quyền vẫn tắt được. Khi tự bật cho mình, bạn bị đăng xuất và cài ứng dụng ở lần đăng nhập lại. Nhãn **Đã cài ứng dụng** cho biết tài khoản đã liên kết với Microsoft Authenticator.

Bật công tắc để yêu cầu mã ở lần đăng nhập sau. Nếu tài khoản đang mở phiên chỉ bằng mật khẩu, yêu cầu kế tiếp sẽ bị từ chối. Khi xác nhận tắt, hệ thống xóa liên kết với ứng dụng và mã khôi phục. Phiên đang mở vẫn dùng được. Lần sau tài khoản đăng nhập chỉ bằng mật khẩu.

**Mất điện thoại hoặc hết mã khôi phục.** Nhờ người có quyền quản lý người dùng bấm **Đặt lại xác thực hai lớp** ở dòng của bạn. Việc đặt lại kết thúc mọi phiên và giữ công tắc. Nếu tài khoản vẫn bắt buộc xác thực hai lớp, hãy cài lại ứng dụng ở lần đăng nhập kế tiếp. Nếu vừa nhập sai nhiều lần, có thể phải đợi 15 phút rồi cài lại.

### Tên miền email công ty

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

Mở **Cài đặt → Chung → Tên miền email công ty**. Tên miền ban đầu là `nicon.vn` và giới hạn đang tắt. Người có quyền sửa cài đặt nhập tên miền như `nicon.vn`, xem danh sách tài khoản đang hoạt động sẽ bị chặn, rồi bật **Bắt buộc email công ty** và bấm **Lưu**. Xác nhận khi bật hoặc khi đổi tên miền trong lúc giới hạn đang bật. Những người chỉ có quyền xem cài đặt thấy tên miền và trạng thái.

Khi giới hạn bật, email phải có đúng tên miền sau dấu `@`. Ví dụ, `NICON.VN` khớp với `nicon.vn`. Tài khoản thiếu email hoặc có tên miền khác sẽ bị chặn dù dùng số điện thoại để đăng nhập. Phiên đang mở sẽ bị từ chối ở yêu cầu kế tiếp. Tạo tài khoản và đổi email cũng phải dùng địa chỉ hợp lệ. Người bị chặn liên hệ quản trị viên để đổi email.

Email của người lưu và của ít nhất một tài khoản đang hoạt động có quyền quản lý người dùng phải cùng thuộc tên miền đã nhập. Nếu hệ thống từ chối lưu, kiểm tra lại email của các tài khoản này trước khi thử lại.

### Đặt lại mật khẩu

Tại **Quên mật khẩu** (`/forgot-password`), mã vẫn gửi đến email đã đăng ký theo các bước sau.

1. Nhập số điện thoại đã đăng ký.
2. Nhập mã gửi về email. Mỗi mã cho nhập sai tối đa 5 lần, mỗi giờ xin được tối đa 5 mã.
3. Đặt mật khẩu mới.

Mục Bảo mật để tắt OTP chỉ có trên môi trường phát triển. Sau khi đổi hoặc đặt lại mật khẩu, các thiết bị không thể gia hạn phiên cũ. Bạn cần đăng nhập lại khi mã truy cập hết hạn. Đặt lại mật khẩu không tắt xác thực hai lớp.

**Nhập sai mật khẩu.** Sau 10 lần sai cho một tài khoản từ cùng một mạng, hệ thống khóa đăng nhập tài khoản đó từ mạng này trong tối đa 15 phút.

---

## 6. Website công khai

**Sơ đồ luồng.** Chỉ vẽ phần đã có trong hệ thống.

*Khách thăm website*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Khách mở website"] --> L["Chọn ngôn ngữ: Việt, Anh,<br/>Trung, Nhật"]
  L --> H["Trang chủ: slideshow và<br/>khối nổi bật"]
  H --> F["Lọc dự án theo loại, quy<br/>mô, địa điểm"]
  F --> P["Trang Dự án có bộ lọc, giữ<br/>khi tải lại và khi chia sẻ<br/>đường dẫn"]
  P --> D["Chi tiết dự án: ảnh, thách<br/>thức, giải pháp"]
  H --> C["Liên hệ: gửi form, không<br/>cần đăng nhập"]
  H --> R["Tuyển dụng: nộp hồ sơ,<br/>không cần đăng nhập"]
  H --> LG["Đăng nhập"]
  LG --> AD["Trang quản trị /admin,<br/>theo quyền được cấp"]
```

| Trang | Đường dẫn | Nội dung |
|---|---|---|
| Trang chủ | `/` | Slideshow, các khối nội dung nổi bật |
| Dịch vụ | `/services`, `/services/:slug` | Danh sách và chi tiết dịch vụ |
| Dự án | `/projects`, `/projects/:slug` | Danh mục công trình; chi tiết có thư viện ảnh, thách thức, giải pháp |
| Tin tức | `/news`, `/news/:slug` | Tin công ty |
| Hoạt động | `/activities`, `/activities/:slug` | Sự kiện, hoạt động |
| Khách hàng | `/clients` | Logo khách hàng, đối tác, nhà cung cấp |
| Tuyển dụng | `/recruitment` | Vị trí đang tuyển, nộp hồ sơ |
| Liên hệ | `/contact` | Form liên hệ |
| Giới thiệu công ty | `/profile` | Thông tin công ty |
| Đăng nhập / Quên mật khẩu | `/login`, `/forgot-password` | Tài khoản |
| Hồ sơ của tôi | `/my-profile` | Hồ sơ, mật khẩu, tài liệu cá nhân |
| Không có quyền | `/forbidden` | Thông báo từ chối truy cập |

- Tìm dự án ở trang chủ theo loại, quy mô và địa điểm; kết quả mở trang Dự án với bộ lọc, kết hợp được với trạng thái và từ khóa. Bỏ từng bộ lọc bằng thẻ của nó. Bộ lọc giữ khi tải lại và khi chia sẻ đường dẫn.
- Chân trang liên kết tới Liên hệ; không có đăng ký nhận bản tin.
- Chọn ngôn ngữ ở thanh điều hướng (Việt, Anh, Trung, Nhật); áp dụng cho giao diện và nội dung đã dịch.
- Form liên hệ và nộp hồ sơ tuyển dụng không cần đăng nhập (xem [9](#9-tuyển-dụng), [10](#10-liên-hệ)).

---

## 7. Trang quản trị

Trang quản trị ở `/admin`, dành cho người đã đăng nhập và có quyền. Mỗi vai trò chỉ thấy menu và nút được cấp.

**Trang chủ (Tổng quan công việc).** Mở `/admin` để xem hồ sơ chờ bạn duyệt, việc của bạn, ba nhóm số liệu công việc ([mục 3.8.1](#381-bảng-điều-khiển)) và số việc cần theo dõi trong các phân hệ bạn có quyền. Hai ô đếm dự án đang chạy và tạm dừng nằm ở Tổng quan CRM. Nếu có quyền mở **Việc của tôi**, trang chủ hiện tối đa 5 hồ sơ chờ duyệt, cũ nhất trước. Bấm **Xem tất cả** để mở danh sách đầy đủ. Nếu bạn không có quyền này, trang chủ hiện mọi hồ sơ đang chờ bạn duyệt. Ô việc quá hạn có số lớn hơn 0 được tô màu cảnh báo. Đợt thu không còn gì phải thu thì không tính là quá hạn.

Bấm vào một số ở khối dự án, hồ sơ thiết kế, thu và chi, kinh doanh, pháp lý, cung ứng, thi công hoặc nghiệm thu để mở danh sách với bộ lọc tương ứng. Khi không tải được số liệu, bấm **Thử lại**. Nếu trang chủ không có việc cần theo dõi, mở thanh menu để vào phân hệ của bạn hoặc bấm **Xem thông báo**.

| Nhóm | Đường dẫn | Dùng cho |
|---|---|---|
| Bảng điều khiển | `/admin`, `/admin/notifications` | Tổng quan, thông báo cá nhân |
| CRM | `/admin/leads`, `/admin/customers`, `/admin/opportunities`, `/admin/quotes`, `/admin/capability-documents`, `/admin/tenders`, `/admin/surveys`, `/admin/contracts` | Bán hàng và hợp đồng |
| Thiết kế và Pháp lý | `/admin/design-projects`, `/admin/permits` | Hồ sơ thiết kế, IFC, giấy phép |
| Ban chỉ huy công trường | `/admin/construction/bch/operations`, `/admin/construction/bch/schedule`, `/admin/construction/bch/commercial`, `/admin/construction/bch/qa-qc`, `/admin/construction/bch/safety` | Thực hiện tại công trường |
| Phòng CM | `/admin/construction/cm/schedule`, `/admin/construction/cm/commercial`, `/admin/construction/cm/quality`, `/admin/construction/cm/safety`, `/admin/construction/cm/contracts` | Kế hoạch, giám sát, duyệt độc lập, xem hợp đồng dự án |
| Nội dung | `/admin/activities`, `/admin/news`, `/admin/projects`, `/admin/services`, `/admin/about`, `/admin/categories` | Nội dung website |
| Tuyển dụng và liên hệ | `/admin/recruitment`, `/admin/recruitment/employment-types`, `/admin/contacts` | Vị trí, hồ sơ ứng tuyển, liên hệ |
| Thương hiệu và quy trình | `/admin/clients`, `/admin/partners`, `/admin/suppliers`, `/admin/awards`, `/admin/processes/*` | Logo, quy trình nội bộ |
| Cấu hình | `/admin/settings`, `/admin/email-templates`, `/admin/translations`, `/admin/master-data`, `/admin/workflows` | Cài đặt, email, bản dịch, dữ liệu chuẩn, luồng duyệt |
| Bảo mật | `/admin/users`, `/admin/roles`, `/admin/activity-log` | Người dùng, vai trò, nhật ký hoạt động |

Đường dẫn cũ `/admin/posts/*`, `/admin/project-categories`, `/admin/slideshow` tự chuyển sang vị trí mới.

**Nhật ký hoạt động.** Mở `/admin/activity-log` để tra cứu thao tác. Chọn **Bộ lọc** rồi chọn hành động hoặc loại đối tượng theo tên. Danh sách sắp xếp theo tên trong ngôn ngữ bạn đang dùng.

Người có quyền xem nhật ký còn thấy khối **Nhật ký hoạt động** trên Bảng điều khiển. Chọn **7 ngày** hoặc **30 ngày**, chọn thêm hành động ở ô **Lọc theo hành động**, rồi bấm một dòng chú giải để mở danh sách tương ứng.

Mỗi dòng hiển thị tên hành động và nội dung gốc bên dưới nếu có. Nội dung gốc có thể bằng tiếng Anh. Để tìm bằng từ khóa, nhập nội dung gốc hoặc mã. Mở chi tiết để xem mã bên dưới tên khi cần báo cho bộ phận hỗ trợ. Nếu chưa có bản dịch, bạn sẽ thấy mã.

Không tài khoản nào được xóa nhật ký thủ công. Nếu có quyền quản lý nhật ký, bạn có thể đặt thời hạn lưu. Hệ thống tự xóa các dòng quá hạn trong lần quét tiếp theo. Mặc định là 0, tức không tự xóa. Đặt thời hạn lớn hơn 0 (phút, giờ hoặc ngày) để hệ thống tự dọn; khi để 0, theo dõi dung lượng cơ sở dữ liệu.

**Luồng duyệt.** Trang **Cấu hình → Luồng duyệt** liệt kê từng nghiệp vụ cùng chuỗi người duyệt theo thứ tự (ví dụ "1 Phụ trách Pháp lý › 2 Trưởng phòng Kinh doanh"), tìm được theo tên luồng hoặc vai trò duyệt. Mỗi luồng có tối đa 3 bước (Lập → Kiểm tra → Phê duyệt); người lập không tính là một bước. Khi luồng đã có 3 bước, nút **Thêm bước** bị khóa và trang nói rõ lý do; muốn thêm bước thì bỏ hoặc gộp một bước hiện có. Luồng **Gói thầu – duyệt chuyển bước** là ngoại lệ vì mỗi bước ứng với một bước của gói thầu. Luồng đang có hơn 3 bước từ trước vẫn chạy, nhưng khi sửa phải đưa về tối đa 3 bước mới lưu được. Luồng **Nộp hồ sơ dự thầu** mặc định là Trưởng phòng Kinh doanh kiểm tra, rồi Ban Giám đốc phê duyệt.

- Thêm hoặc sửa luồng: chọn **Nghiệp vụ cần duyệt** (nghiệp vụ đã có luồng sẽ mờ, vì mỗi nghiệp vụ chỉ có một luồng), đặt tên, rồi với mỗi bước đặt **Tên bước**, **Thời hạn xử lý** (tính bằng giờ) và **Vai trò duyệt** (chọn nhiều vai trò hoặc nhóm vai trò). Khi gửi duyệt, người gửi chọn một người thuộc các vai trò đó. Người ấy duyệt xong là bước hoàn tất. **Thời hạn xử lý** tính bằng giờ (24 giờ = 1 ngày). Tắt **Đang áp dụng** để tạm ngưng luồng mà không xoá.
- Mã kỹ thuật chỉ cần nhập khi chọn **Nghiệp vụ khác**.
- Luồng **Duyệt báo giá** được áp dụng thật: khi gửi duyệt, người gửi chọn người cho từng bước theo đúng thứ tự ở đây (xem mục **Gửi duyệt báo giá nội bộ** ở [12.2](#122-mẫu-email-và-email-gửi-duyệt)). Luồng mặc định có hai bước: **Phòng Kinh doanh kiểm tra** (24 giờ) và **Ban Giám đốc phê duyệt** (48 giờ). Bước 1 là Trưởng bộ phận Kinh doanh, bước 2 là Ban Giám đốc; bước nhận những người đang hoạt động thuộc vai trò đó, có quyền "Xem báo giá" và "Duyệt báo giá" và có email hợp lệ, ở bất kỳ phòng nào (vai trò Trưởng bộ phận được chọn theo từng phòng hoặc mọi phòng). Người gửi và người phụ trách báo giá không có trong danh sách của bất kỳ bước nào. Quyền "Duyệt báo giá" cũng cho gia hạn hiệu lực mọi báo giá. Mỗi bước phải có tên và ít nhất một vai trò hoặc nhóm vai trò; sai thì không lưu được. Luồng đang tắt thì vẫn lưu được, nên có thể tắt một luồng đang lỗi trước rồi sửa sau. Nếu một bước đã lưu mà nay không ai duyệt được (vai trò đã bị xoá, hoặc chưa có ai đang hoạt động có email), danh sách đánh dấu bước đó và ghi cách xử lý. Sửa luồng chỉ áp dụng cho lần gửi duyệt sau; báo giá đang chờ giữ chuỗi lúc gửi.
- Luồng **Gói thầu – duyệt chuyển bước** được áp dụng thật: bước 1–4 theo thứ tự là duyệt hoàn tất Nhận thông tin, Lập kế hoạch đấu thầu, Triển khai lập hồ sơ thầu, Đánh giá hồ sơ thầu; mỗi bước chọn vai trò duyệt riêng. Mỗi bước gói thầu chỉ cần một người duyệt. Thiếu bước hoặc tắt luồng thì trang gói thầu báo cần cấu hình.
- Luồng **Nộp hồ sơ dự thầu** là Cổng 2: bước 1 kiểm tra (mặc định vai trò Trưởng bộ phận Kinh doanh), bước 2 phê duyệt (mặc định Ban Giám đốc). Mỗi bước một người.
- Các luồng khác (hợp đồng, gói thầu, thiết kế) hiện là quy trình chung để mọi người làm theo; người duyệt trên từng phiếu do màn hình của nghiệp vụ đó áp dụng.

**Xuất Excel.** Các danh sách liên hệ, hồ sơ ứng tuyển, bài đăng, dự án, bản dịch, danh mục hoạt động, hình thức làm việc, logo (khách hàng, đối tác, nhà cung cấp, giải thưởng) có nút **Xuất Excel**, tải dữ liệu đang lọc dưới dạng CSV UTF-8 mở được bằng Excel. Nút bị khóa khi danh sách trống.

---

### Tổng quan phòng ban

Bảy nhóm menu CRM, Thiết kế, Cung ứng, Tài chính, Pháp lý, Ban chỉ huy công trường và Phòng CM mở đầu bằng mục **Tổng quan**. Mục này chỉ hiện khi bạn mở được ít nhất một trang khác trong nhóm và có quyền xem một số liệu của nhóm hoặc quyền xem Dự án.

Trang gồm hai phần:

- **Ô đếm việc cần làm.** Bấm vào ô để mở danh sách đã lọc; số trên ô bằng số dòng của danh sách đó.
- **Danh sách dự án.** Gồm dự án bạn là quản lý dự án, người tạo hoặc thành viên đội. Người có quyền xem mọi dự án thấy tất cả. Bấm tên dự án để mở trang của phòng cho dự án đó; khi bạn không có quyền mở trang ấy, trang Dự án mở ra. Riêng Thu chi chỉ mở cho quản lý dự án đó hoặc người xem được thu chi mọi dự án.

Nếu danh sách trống, nhờ quản lý dự án thêm bạn vào đội dự án. Các biểu mẫu nhập khách hàng và dự án hỏi khách hàng trước, rồi dự án, rồi tên hồ sơ. Khảo sát và Khiếu nại lấy khách hàng từ dự án đã chọn.

## 8. Quản lý nội dung website

**Sơ đồ luồng.** Chỉ vẽ phần đã có trong hệ thống.

*Quản lý nội dung website*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Người có quyền mở loại nội<br/>dung"] --> B["Tìm, tạo, sửa hoặc xóa một<br/>mục hay nhiều mục"]
  B --> S["Mỗi mục có slug duy nhất"]
  S --> O["Sắp thứ tự hiển thị"]
  O --> T["Nhập bản dịch ở Dịch nội<br/>dung"]
  T --> W["Website hiện nội dung theo<br/>ngôn ngữ khách chọn"]
```

Mọi loại nội dung đều tạo, xem, sửa, xóa, sắp thứ tự hiển thị và dịch được. Mỗi mục có slug (đường dẫn) duy nhất.

| Loại | Thông tin chính |
|---|---|
| Hoạt động | Ngày, ảnh bìa, danh mục, tác giả, tiêu đề, tóm tắt, các đoạn nội dung, thứ tự. Danh mục bật/tắt riêng |
| Tin tức | Cùng cấu trúc với Hoạt động |
| Dự án (website) | Ảnh chính, thư viện ảnh, tên, khách hàng, địa điểm, quy mô, phạm vi, trạng thái (`ongoing`/`completed`), năm, loại, mô tả, thách thức, giải pháp, điểm nổi bật |
| Dịch vụ | Tiêu đề, tiêu đề ngắn (menu), khẩu hiệu, giới thiệu, các phần (tiêu đề + nội dung), điểm nổi bật |
| Slideshow | Ảnh nền, tiêu đề, tiêu đề phụ, liên kết và chữ nút (tùy chọn), bật/tắt hiển thị |
| Logo | Tên, ảnh, liên kết, loại: Khách hàng, Đối tác, Nhà cung cấp (và Giải thưởng) |
| Quy trình | Nhóm, mã, tiêu đề, thứ tự, ảnh và tệp đính kèm |

**Quy trình quản lý công việc.** Người có quyền tìm, tạo, sửa, xóa từng mục hoặc nhiều mục. Mục có ảnh hiện lưới ảnh nhỏ; bấm để xem toàn màn hình, có nút trước/sau; nút chuyển sang xem dọc toàn bộ ảnh. Mục có tệp hiện danh sách tải về. Nội dung ban đầu lấy từ dữ liệu khởi tạo; người vận hành cần kiểm tra cơ chế khởi tạo trước khi đổi tệp dữ liệu này.

---

## 9. Tuyển dụng

**Sơ đồ luồng.** Chỉ vẽ phần đã có trong hệ thống.

*Hồ sơ ứng tuyển*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Ứng viên nộp hồ sơ và CV<br/>trên website, không cần<br/>đăng nhập"] --> N["Hồ sơ ở trạng thái new"]
  N --> M["Có thể gửi email tới địa<br/>chỉ nhận thông báo đã cấu<br/>hình"]
  N --> V["Quản trị viên xem, lọc<br/>theo vị trí và trạng thái"]
  V --> ST["Đổi trạng thái: interview,<br/>hired, rejected"]
  V --> X["Xóa hồ sơ"]
```

**Vị trí tuyển dụng:** tiêu đề, phòng ban, nơi làm việc, hình thức làm việc (quản lý ở **Hình thức làm việc**), cấp kinh nghiệm (`junior`, `mid`, `senior`), mô tả, yêu cầu, bật/tắt, thứ tự. Chỉ vị trí đang bật hiện trên website. Người có quyền xem vị trí tuyển dụng hoặc hồ sơ ứng tuyển thấy cả vị trí đã tắt; chỉ người có quyền xem hồ sơ ứng tuyển thấy số hồ sơ của từng vị trí.

**Hồ sơ ứng tuyển:** ứng viên nộp trên website không cần đăng nhập, gồm họ tên, email, điện thoại, số năm kinh nghiệm, thư giới thiệu, tệp CV.

| Trạng thái | Ý nghĩa |
|---|---|
| `new` | Mới nộp, chờ xem |
| `interview` | Được mời phỏng vấn |
| `hired` | Đã tuyển |
| `rejected` | Từ chối |

Quản trị viên xem (lọc theo vị trí, trạng thái), đổi trạng thái, xóa hồ sơ. Khi có hồ sơ mới, hệ thống có thể gửi email tới địa chỉ nhận thông báo đã cấu hình.

### 9.1 Phiếu nhân sự nội bộ

Mục **Phiếu nhân sự** (`/admin/hr-requests`) dành cho đơn nghỉ phép, đơn xin nghỉ việc và đề nghị tuyển dụng của nhân viên công ty. Phiếu này tách khỏi hồ sơ ứng tuyển trên website và không tự tạo vị trí tuyển dụng.

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Người lập chọn người duyệt<br/>từng bước và gửi"] --> B["HCNS kiểm tra"]
  B --> C["Phê duyệt: BGĐ, hoặc trưởng<br/>bộ phận với đơn nghỉ phép"]
  B -->|"Trả lại"| R["Người lập sửa và gửi lại"]
  R --> A
  C -->|"Đơn nghỉ phép đã duyệt"| L["Người có quyền hủy hoặc trả lại, ghi lý do"]
  L -->|"Trả lại"| R
  L -->|"Hủy"| X["Đã rút hoặc hủy"]
  C -->|"Đơn nghỉ việc"| D["Bàn giao việc"]
  D --> E["HCNS ghi quyết định"]
  E --> F["Hết ngày làm việc cuối:<br/>hệ thống khóa tài khoản"]
  F --> G["Quản trị viên gỡ quyền<br/>Drive rồi xác nhận"]
```

**Tìm phiếu.** Mở thẻ **Phiếu**, nhập mã phiếu hoặc tên người lập vào ô tìm kiếm. Chọn thẻ trạng thái để xem số phiếu của từng trạng thái theo kết quả tìm kiếm và loại phiếu đã chọn. Mở **Bộ lọc** để chọn loại phiếu. Dùng nút chuyển trang dưới danh sách hoặc bấm mã phiếu để mở chi tiết. Nếu danh sách trống sau khi lọc, bấm **Bỏ bộ lọc**. Khi sao chép đường dẫn, người nhận mở cùng trang và bộ lọc trong phạm vi họ được phép xem.

**Lịch nghỉ.** Trong **Phiếu nhân sự**, mở thẻ **Lịch nghỉ** để xem theo tháng. Ô vàng là ngày lễ hoặc ngày làm việc có người nghỉ phép. Viền nét đứt ghi **Chờ duyệt**, viền nét liền ghi **Đã duyệt**. Chọn một ngày để xem tên người nghỉ và mở phiếu bạn có quyền xem. Bấm **Hôm nay** để về tháng hiện tại.

**Lập phiếu.** Bấm **Tạo phiếu**, chọn loại, điền lý do và các trường của loại đó, chọn một người cho từng bước rồi bấm **Gửi duyệt**.

- **Nghỉ phép:** ngày đầu, ngày cuối (từ hôm nay trở đi) và người làm thay. Nhập hai ngày hoặc chọn trên lịch bên dưới. Nếu nghỉ một ngày, chọn cùng ngày hai lần. Số ngày làm việc bỏ qua Chủ Nhật và ngày lễ đang bật. Hai đơn của một người không được trùng ngày. Trưởng bộ phận và BGĐ xin nghỉ thì bước cuối không chọn được trưởng bộ phận khác.
- **Nghỉ việc:** ngày làm việc cuối cùng. Mỗi người chỉ có một đơn đang mở. HCNS tự kiểm tra thời hạn báo trước; màn hình hiện số ngày báo trước.
- **Tuyển dụng** (trưởng bộ phận): vị trí, số lượng, lý do tuyển, thời gian làm việc, ngày cần người và yêu cầu ứng viên.

**Ủy quyền khi nghỉ.** Chi tiết đơn đếm ngày làm việc từ thứ Hai đến thứ Bảy và bỏ qua các ngày lễ đang bật. Người có quyền duyệt tạo ủy quyền trong mục **Ủy quyền duyệt** cho các ngày làm việc được nghỉ từ hôm nay trở đi. Thiếu ngày nào thì hệ thống không nhận đơn. Nếu không ai đủ quyền nhận ủy quyền, đơn vẫn đi tiếp và chi tiết phiếu ghi rõ điều đó.

**Duyệt.** Người được chọn thấy phiếu trong **Việc của tôi → Chờ tôi duyệt**, mở phiếu rồi bấm **Duyệt phiếu**, **Trả lại** hoặc **Từ chối phiếu** (hai nút sau phải ghi lý do). Người lập rút được phiếu đang chờ duyệt hoặc bị trả lại.

**Hủy hoặc trả lại đơn nghỉ phép đã duyệt.** Người có quyền **Hủy hoặc trả lại đơn nghỉ phép đã duyệt** mở đơn của người khác và ghi lý do. HCNS có quyền này theo mặc định. Người lập nhận thông báo và xem lý do trong lịch sử. Với đơn bị trả lại, người lập sửa, chọn lại người duyệt rồi gửi từ bước đầu. Hủy hoặc trả lại đơn giữ nguyên các ủy quyền đã lập. Người lập mở **Ủy quyền duyệt** để kiểm tra và thu hồi các ủy quyền không còn cần dùng.

**Sửa lịch nghỉ lễ.** Quản trị viên mở **Dữ liệu chuẩn** (`/admin/master-data`), chọn **Ngày nghỉ lễ Việt Nam**, rồi thêm ngày, sửa ngày hoặc tắt mục. Hệ thống dùng lịch mới khi đếm ngày hoặc kiểm tra ủy quyền lần kế tiếp.

**Bàn giao khi nghỉ việc.**

1. HCNS duyệt bước đầu và chọn **Người nhận bàn giao** (một trưởng bộ phận).
2. Sau khi đơn được duyệt, người nghỉ thấy việc, hồ sơ chờ duyệt và gói việc mình còn giữ. Người nhận bàn giao và HCNS thấy mã và tên việc, gói việc; hồ sơ chờ duyệt chỉ hiện số lượng. Người xem khác thấy số lượng từng nhóm.
3. HCNS ghi **số quyết định** và **ngày ký**. Trước ngày làm việc cuối, còn việc được giao thì chưa ghi được.
4. Đến ngày làm việc cuối, hệ thống chuyển các việc còn đủ điều kiện cho người nhận, gồm cả công việc thi công chưa xong. Công việc thi công chỉ chuyển khi người nhận được phép phụ trách việc của Dự án đó; việc còn lại giao lại bằng tay. Sau lần chuyển đầu tiên, giao lại từng việc ở trang quản lý việc nếu cần. Hết ngày đó, hệ thống khóa tài khoản, kể cả khi chưa có quyết định. Khóa khẩn cấp ở **Người dùng** lúc nào cũng làm được.
5. Quản trị viên gỡ quyền Google Drive bằng tay rồi bấm **Xác nhận đã gỡ quyền Drive**.

HCNS hủy được đơn đã duyệt (ghi lý do) khi tài khoản chưa khóa. Không ai tự xử lý đơn nghỉ việc của mình.

**Ai xem được.** Người lập, người được chọn duyệt và người nhận bàn giao xem phiếu của mình. HCNS và BGĐ xem mọi phiếu theo quyền mặc định. Người có quyền hủy hoặc trả lại xem được đơn nghỉ phép đã duyệt.

---

## 10. Liên hệ

**Sơ đồ luồng.** Chỉ vẽ phần đã có trong hệ thống.

*Tin nhắn liên hệ*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Khách gửi form liên hệ,<br/>không cần đăng nhập"] --> B["Tin nằm ở /admin/contacts,<br/>chưa trả lời"]
  B --> C{"Quản trị viên xử lý"}
  C -->|"Trả lời"| D["Nội dung gửi tới email<br/>người liên hệ"]
  C -->|"Đánh dấu đã trả lời"| E["Không gửi email, dùng khi<br/>đã xử lý qua kênh khác"]
  C -->|"Xóa"| F["Tin bị xóa"]
  D --> G["Lưu trạng thái, nội dung<br/>và thời điểm trả lời"]
  E --> G
```

Khách gửi form liên hệ trên website (không cần đăng nhập): họ tên, email, điện thoại, tiêu đề, nội dung.

Ở **Liên hệ** (`/admin/contacts`), quản trị viên:

- Xem danh sách, lọc đã trả lời/chưa trả lời, xem chi tiết.
- **Trả lời**: nội dung gửi tới email người liên hệ.
- Đánh dấu đã trả lời mà không gửi email (khi đã xử lý qua kênh khác).
- Xóa tin nhắn.

Mỗi tin lưu trạng thái trả lời, nội dung và thời điểm trả lời.

---

## 11. Đa ngôn ngữ

**Sơ đồ luồng.** Chỉ vẽ phần đã có trong hệ thống.

*Dịch giao diện và nội dung*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Quản trị viên mở<br/>/admin/translations"] --> B{"Chọn tab"}
  B -->|"Dịch giao diện"| C["Sửa giá trị theo khóa và<br/>ngôn ngữ, cần quyền Quản<br/>lý chữ giao diện"]
  B -->|"Dịch nội dung"| D["Sửa bản dịch từng trường,<br/>cần quyền Dịch nội dung"]
  D --> E["Danh sách hiện tiến độ<br/>dịch của ba ngôn ngữ"]
  D --> F["Đặt lại: xóa bản dịch của<br/>mục, quay về nội dung gốc"]
  G["Sửa tên tiếng Việt ở màn<br/>hình quản lý"] --> H["Giữ nguyên bản dịch đã<br/>nhập, cập nhật giá trị tạm<br/>chưa dịch"]
```

Hệ thống hỗ trợ tiếng Việt (`vi`, ngôn ngữ gốc), tiếng Anh (`en`), tiếng Trung (`zh`), tiếng Nhật (`ja`).

**Bản dịch giao diện** (`/admin/translations`): mỗi mục gồm khóa (ví dụ `nav.home`), mã ngôn ngữ, giá trị, nhóm. Quản trị viên xem mọi khóa theo các ngôn ngữ, lọc theo nhóm và từ khóa, tạo/sửa, nhập hàng loạt, xóa khóa. Danh sách có nút Trước/Sau và cửa sổ trang di chuyển (kể cả sau trang 10).

**Dịch nội dung** (tab **Dịch nội dung**) gom bản dịch theo trường cho: hoạt động, tin tức, dự án, dịch vụ, slideshow, vị trí tuyển dụng, phần giới thiệu, nhóm vai trò, hình thức làm việc, tùy chọn tuyển dụng (cấp kinh nghiệm, phúc lợi), dữ liệu chuẩn, logo, và danh mục hoạt động/tin tức/dự án/hồ sơ hoàn công.

- Màn hình quản lý của từng loại chỉ giữ tên tiếng Việt; tên Anh, Trung, Nhật sửa ở đây. Sửa tên tiếng Việt giữ nguyên bản dịch đã nhập và cập nhật các giá trị tạm chưa dịch.
- Danh sách hiện tiến độ dịch cho ba ngôn ngữ. **Đặt lại** xóa bản dịch của mục và quay về nội dung gốc.
- Trường có cấu trúc (JSON) phải giữ đúng khóa, kiểu, số phần tử và thứ tự như bản tiếng Việt.
- Quyền: **Xem bản dịch nội dung** để mở, **Dịch nội dung** để lưu hoặc đặt lại (kể cả khi gửi tên dịch kèm danh mục hay nhóm vai trò). Mọi vai trò nghiệp vụ có sẵn hai quyền này; quản trị viên thu hồi được ở **Quản lý vai trò**. Tab **Dịch giao diện** cần quyền riêng **Xem chữ giao diện**, và **Quản lý chữ giao diện** để thêm, sửa, xóa khóa.

---

## 12. Email

**Sơ đồ luồng chính.** Chỉ vẽ phần đã có trong hệ thống. Quy tắc chi tiết nằm ở `specs/010-platform/spec.md`.

*Email có xem trước*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Gửi duyệt"] --> B["Hộp xem trước: To, CC,<br/>tiêu đề, nội dung thật"]
  B -->|"Đổi hồ sơ, mẫu hoặc<br/>người nhận"| B
  B --> C["Xác nhận: email xếp hàng,<br/>giữ nguyên nội dung đã xác<br/>nhận"]
  C --> D["Gửi SMTP"]
  D --> E["Trạng thái hiện ở màn hình<br/>theo dõi, không tự gửi lại"]
```

### 12.1 Các loại email

| Email | Người nhận | Khi nào |
|---|---|---|
| OTP quên mật khẩu | Chủ tài khoản | Bắt đầu đặt lại mật khẩu (bật OTP) |
| Thông báo hồ sơ ứng tuyển | Địa chỉ nhận thông báo | Ứng viên nộp hồ sơ |
| Trả lời liên hệ | Người gửi liên hệ | Quản trị viên trả lời |
| Duyệt báo giá | Người duyệt được chọn ở bước đang chờ (bước 1 phòng Kinh doanh, bước 2 Ban Giám đốc) và người được ủy quyền cho họ; CC người gửi và nhóm dự án | Kinh doanh gửi duyệt báo giá nháp, và khi báo giá chuyển sang bước sau; người gửi nhận kết quả duyệt hoặc từ chối, CC người quyết định và nhóm dự án. Rút về Nháp không có email |
| Duyệt nhóm công việc | Người duyệt chọn lúc gửi (mặc định trưởng nhóm) và người được ủy quyền; CC người gửi và người nhận CC đã chọn | Gửi duyệt giá đầu vào, rà soát Tài chính, BOQ nhóm công việc; người gửi nhận kết quả duyệt hoặc trả lại |
| Báo giá cho khách | Email khách được chọn | Gửi báo giá đã duyệt, còn hiệu lực |
| Nhắc gia hạn / kết thúc hợp đồng | Người liên hệ của khách | Theo lịch đã đặt ([3.1.7](#317-hợp-đồng)) |
| Tiến độ tổng dự án | Người duyệt đã chọn và người được ủy quyền, CC người gửi; email phát hành và thay đổi gửi người theo dõi tiến độ của dự án | Gửi duyệt, phát hành, thay đổi tiến độ; người gửi nhận email khi bị trả lại; người duyệt cũ và người được ủy quyền đã nhận yêu cầu nhận email khi người gửi đổi sang người duyệt khác ([3.1.8](#318-tiến-độ-tổng-dự-án)) |
| Duyệt kế hoạch CM | Người duyệt là Quản lý dự án (PM) của dự án và người được ủy quyền; CC người gửi | Người có quyền chuẩn bị của Phòng CM gửi duyệt một phiên bản kế hoạch CM (không chỉ người lập; người gửi không được là PM duyệt). Hộp thoại gửi duyệt cho xem trước đúng email; email nêu dự án, phiên bản, lý do và từng hạng mục (WBS, ngày bắt đầu và kết thúc, tỷ trọng). Người gửi nhận kết quả duyệt hoặc trả lại; PM và người được ủy quyền đã nhận yêu cầu nhận email rút khi người lập hủy kế hoạch đang chờ |
| Xem xét hợp đồng | Người xem xét ở bước đang chờ, và người được ủy quyền cho họ (người xem xét gốc vẫn nhận). Người gửi nhận kết quả duyệt hoặc trả lại, CC người đã quyết định | Gửi xem xét, bước trước duyệt xong, duyệt xong toàn bộ, trả lại. Cả 18 luồng duyệt dùng cùng hàng đợi email |
| Duyệt đầu việc thiết kế | Người duyệt của đầu việc và người được ủy quyền cho họ; CC người gửi và các thành viên CC của đầu việc | Gửi duyệt đầu việc; người gửi nhận kết quả duyệt hoặc từ chối |
| Hồ sơ thiết kế trình nội bộ | Một email gửi chủ nhiệm thiết kế (người trình), CC mọi người nhận được chọn (kể cả người trong phòng ban đã chọn) | Trình nội bộ; khi hồ sơ bị trả lại nội bộ cũng gửi một email như vậy |
| Phát hành IFC | Người được chọn ở bước và người được ủy quyền; CC người gửi duyệt và người tạo gói | Gửi duyệt và mỗi khi mở bước kế tiếp; bước quá hạn (một lần mỗi lần mở bước); người gửi duyệt nhận kết quả phát hành, trả lại hoặc rút |
| Duyệt cổng dự án (cổng 6 và 7) | Người duyệt PM đã chọn và người được ủy quyền cho họ; CC người trình | Trình cổng 6 hoặc cổng 7; người trình nhận kết quả duyệt hoặc trả lại kèm lý do, CC người quyết định |
| Xác nhận đầu việc | Người xác nhận của đầu việc (để trống thì trưởng nhóm) và người được ủy quyền; CC người thực hiện | Người thực hiện báo xong; người thực hiện nhận kết quả xác nhận hoặc trả lại. Đầu việc đang chờ xác nhận mà bị mở lại, hủy hoặc vô hiệu thì người xác nhận nhận email báo không cần xác nhận nữa; khôi phục đầu việc thì người xác nhận nhận lại email yêu cầu. Đầu việc cha không có email yêu cầu, vì nó được xác nhận theo các đầu việc con |
| Duyệt BOQ dự án | Một email gửi người gửi, CC PM dự án và thành viên Ban Giám đốc có quyền duyệt BOQ, trừ người lập và người gửi | Gửi duyệt; người gửi nhận kết quả duyệt hoặc từ chối, CC người lập |
| Duyệt yêu cầu vật tư | Một email gửi người yêu cầu, CC người duyệt. Trong hạn mức A: PM dự án và thành viên Ban Giám đốc có quyền duyệt; vượt hạn mức A hoặc A để trống: chỉ Ban giám đốc | Gửi duyệt; người yêu cầu nhận kết quả duyệt, từ chối hoặc hủy. Người yêu cầu tự hủy phiếu đang chờ duyệt thì người duyệt cũng nhận email hủy; phiếu Nháp tự hủy thì không gửi email |
| Kiểm tra phát sinh (VO) | Một email gửi người lập, CC mọi người có quyền Phòng CM kiểm tra phát sinh, trừ người lập | Gửi VO; người lập nhận kết quả đạt hoặc trả lại |
| Duyệt phát sinh (VO) | Một email gửi người lập, CC người duyệt. Trong hạn mức B: PM dự án và người có quyền duyệt vượt hạn mức; vượt hạn mức B: chỉ người có quyền đó; trừ người lập và người kiểm tra | VO đạt kiểm tra; người lập nhận kết quả duyệt hoặc trả lại, CC người kiểm tra. VO đổi giá hợp đồng được duyệt thì phụ lục sinh ra gửi email duyệt như phụ lục thường |

### 12.2 Mẫu email và email gửi duyệt

Mỗi lần gửi duyệt chỉ có một email. Khi nhiều người cùng được quyền duyệt hoặc cùng nhận hồ sơ, người duyệt đầu tiên nằm ở ô Đến, các người duyệt còn lại và người gửi nằm ở CC. Người được ủy quyền cũng nằm ở CC của email gửi người duyệt gốc, không nhận email riêng.
**Email của luồng duyệt (mọi luồng duyệt: báo giá, nhóm công việc, tiến độ tổng thể, kế hoạch CM, xem xét hợp đồng, phụ lục hợp đồng, Cổng 1, bước gói thầu, đầu việc thiết kế, hồ sơ thiết kế trình nội bộ, phát hành IFC, xác nhận đầu việc, BOQ dự án, yêu cầu vật tư, phát sinh và cổng 6, cổng 7 của dự án).** Các mục **Email duyệt Báo giá**, **Kết quả duyệt Báo giá**, **Tiến độ tổng thể**, **Email duyệt kế hoạch CM** và **Duyệt nhóm công việc** trong **Mẫu email** mở cùng một trình soạn, chỉ gồm các email của luồng đó; mục **Email luồng duyệt** gồm email của các luồng còn lại. Mỗi mục có hai phần. Một: công tắc **Gửi email này** cho từng email; mặc định bật, tắt thì hệ thống không gửi email đó và thông báo trong ứng dụng vẫn gửi. Hai: mẫu tiêu đề và nội dung kèm bản xem trước dựng ở server bằng dữ liệu mẫu. Hàng đợi gửi nằm ở trang riêng **Hàng đợi email** (nhóm Cài đặt, `/admin/email-queue`; tab có liên kết sang trang này). Trang liệt kê mọi email đã xếp và đã gửi (thời gian, người nhận chính kèm dòng CC liệt kê những người được CC, loại email, bản ghi, trạng thái, số lần gửi, mã lỗi), 20 email một trang, lọc theo trạng thái và loại email. **Số lần gửi** đếm mọi lần hệ thống thử gửi, kể cả lần thành công, nên email gửi được ngay lần đầu ghi 1. Trạng thái gồm **Đang chờ gửi**, **Đang gửi**, **Đã gửi**, **Cần xử lý** và **Đã hủy** (chỉ có ở email cũ của báo giá, nhóm công việc và tiến độ chuyển sang hàng đợi chung; không gửi lại được). Email lỗi tự gửi lại sau 1, 5, 15 và 60 phút, tối đa 5 lần; sau đó chuyển **Cần xử lý**, quản trị viên nhận thông báo và bấm **Gửi lại** khi đã khắc phục. Email ở trạng thái **Đang gửi** quá 10 phút chuyển **Cần xử lý** với mã `EMAIL_OUTCOME_UNKNOWN`: hệ thống không rõ thư đã đến chưa, nên hỏi người nhận trước khi gửi lại để tránh gửi hai lần. Người xem hàng đợi cần quyền xem cài đặt hệ thống; xem nội dung thật và gửi lại cần quyền quản lý. Email đến sau khi hồ sơ đã sang bước khác vẫn được gửi nếu người nhận và ủy quyền còn hiệu lực. Người được chọn xem xét phải có email hợp lệ: người chưa có email không chọn được, và bước "mọi người đều duyệt" bị chặn cho tới khi quản trị viên bổ sung email. Khi bước trước duyệt xong mà người kế tiếp chưa có email, việc duyệt bị chặn và báo tên người đó. Với thiết kế: người duyệt đầu việc và người nhận cá nhân khi trình nội bộ chưa có email không hiện trong danh sách chọn, kèm dòng nêu tên; người duyệt đang chọn mà thiếu email bị bỏ chọn để chọn người khác; gửi duyệt đầu việc bị chặn nếu người duyệt chưa có email; trình nội bộ hồ sơ thiết kế bị chặn nếu một người nhận chưa có email, kể cả người trong phòng ban đã chọn; gửi duyệt gói IFC hoặc duyệt bước trước bị chặn nếu người giữ bước chưa có email. Email của đầu việc thiết kế CC thêm các thành viên CC của đầu việc. Với báo giá, nhóm công việc và tiến độ tổng thể: người chưa có email không hiện trong danh sách chọn người duyệt, kèm dòng nêu tên; gửi duyệt bị chặn nếu người duyệt chưa có email, và với báo giá, duyệt bước trước bị chặn nếu người duyệt bước sau chưa có email. Kế hoạch CM bị chặn khi PM dự án chưa có email, hoặc khi dự án chưa có PM. Khi quản trị viên tắt email yêu cầu duyệt của một luồng, người chưa có email không chặn bước duyệt của luồng đó, vì email không gửi: họ hiện lại trong danh sách chọn người duyệt; bước chưa có ai được duyệt vẫn bị chặn. Với xác nhận đầu việc: người chưa có email không hiện trong danh sách chọn người xác nhận, kèm dòng nêu tên; báo xong bị chặn nếu người xác nhận chưa có email, kể cả người xác nhận của từng đầu việc con khi báo xong đầu việc cha. Với BOQ, yêu cầu vật tư và phát sinh: gửi duyệt (hoặc kiểm tra đạt, với VO) bị chặn nếu một người duyệt chưa có email, hoặc nếu chưa ai được duyệt bước đó; thông báo nêu vai trò cần phân quyền. Người nhận được tính lúc bước mở; đổi quyền hay đổi PM sau đó không gửi lại email. Email phát hành IFC gồm yêu cầu duyệt, đã phát hành, trả lại và rút; email rút gửi người đã gửi duyệt và CC người đang giữ bước. Khi bước duyệt gói IFC quá hạn, người giữ bước nhận thông báo trong ứng dụng và email nhắc (một lần cho mỗi lần mở bước; người gửi duyệt và người tạo gói nhận CC). Email nhắc theo công tắc riêng của nó, kể cả khi email yêu cầu duyệt đang tắt. Bước được mở trước khi có tính năng này chỉ nhận thông báo trong ứng dụng cho tới lần gửi duyệt hoặc duyệt bước kế tiếp. Xóa vĩnh viễn dự án chứa hồ sơ thiết kế bị chặn khi còn email duyệt của đầu việc, hồ sơ trình hoặc gói IFC đang chờ gửi; chờ gửi xong rồi xóa lại. Nếu người duyệt bạn chọn vừa bị khoá tài khoản, hệ thống không gửi và báo "tài khoản đã bị khoá"; hãy chọn người khác.

Mở **Mẫu email** (`/admin/email-templates`, cần quyền quản lý cài đặt hệ thống). Mỗi mục có trình soạn HTML, nút chèn biến, xem trước tiêu đề/nội dung và xem toàn màn hình (Esc để đóng). **Khôi phục** tải lại cấu hình đã lưu; **Lưu thay đổi** ở đầu trang. Đổi mục không mất nội dung chưa lưu. Mọi email tự động dùng chung bố cục NICON; mỗi loại giữ tiêu đề, nội dung và biến riêng. Email đã xếp hàng giữ nguyên nội dung đã xác nhận.

- Chỉ chấp nhận HTML cơ bản và style nội dòng an toàn; script, thuộc tính sự kiện bị từ chối. Giá trị biến được mã hóa HTML trước khi chèn.
- Bản xem trước ở trang mẫu giữ nguyên tên biến; nội dung thật chỉ hiện trong hộp gửi/lên lịch ở nghiệp vụ tương ứng.

| Tab | Biến | Lưu ý |
|---|---|---|
| OTP | `{{siteName}}`, `{{otpCode}}` | |
| Hồ sơ ứng tuyển | `{{siteName}}`, `{{candidateName}}`, `{{positionTitle}}` | Địa chỉ nhận đặt trong cài đặt |
| **Báo giá** | `{{customerName}}`, `{{quoteCode}}`, `{{opportunityName}}`, `{{quoteLines}}`, `{{discountPercent}}`, `{{vatPercent}}`, `{{grandTotal}}`, `{{validUntil}}` | Nội dung phải giữ `{{quoteLines}}` và `{{grandTotal}}`; không chấp nhận nội dung chỉ có chữ thuần |
| Hợp đồng (**Nhắc gia hạn** / **Thông báo kết thúc**) | Tên khách, số hợp đồng, ngày kết thúc… | Lưu sẽ cập nhật cả hai mẫu |
| **Email duyệt Báo giá**, **Kết quả duyệt Báo giá** | `{{recipientName}}`, `{{senderName}}`, `{{quoteCode}}`, `{{quoteVersion}}`, `{{grandTotal}}`, `{{currency}}`, `{{validUntil}}`, `{{link}}`; email kết quả thêm `{{approverName}}`, `{{decisionLabel}}`, `{{decisionNote}}` | Liên kết là `{{link}}`; mẫu đã sửa trước đây dùng `{{quoteUrl}}` được đổi tự động |
| **Duyệt phụ lục hợp đồng**, **Duyệt Cổng 1**, **Duyệt bước gói thầu** | `{{recipientName}}`, `{{senderName}}`, tên phụ lục, cơ hội hoặc gói thầu, `{{reason}}` (khi trả lại, từ chối, dừng), `{{link}}` | Mỗi luồng có mẫu yêu cầu và mẫu kết quả; người duyệt thiếu email bị chặn ở bước gửi duyệt |
| **Xác nhận đầu việc**, **Duyệt BOQ dự án**, **Duyệt yêu cầu vật tư**, **Kiểm tra phát sinh**, **Duyệt phát sinh** | `{{recipientName}}`, `{{senderName}}`, `{{taskTitle}}` và `{{packageName}}`, `{{revisionNumber}}`, `{{requestCode}}` hoặc `{{voTitle}}`, `{{projectName}}`, `{{reason}}` (khi trả lại, từ chối, hủy), `{{link}}` | Mỗi luồng có mẫu yêu cầu và mẫu kết quả; liên kết mở đúng đầu việc, BOQ, phiếu hoặc VO |
| **Duyệt nhóm công việc** | `{{recipientName}}`, `{{senderName}}`, `{{workPackageCode}}`, `{{workPackageName}}`, `{{recordType}}`, `{{recordReference}}`, `{{link}}` | Chín email: yêu cầu, duyệt và trả lại cho giá đầu vào, rà soát Tài chính và BOQ nhóm công việc. Mẫu đã sửa trước đây dùng `{{workPackageUrl}}` được đổi tự động |
| **Tiến độ tổng thể**, **Email duyệt kế hoạch CM** | `{{recipientName}}`, `{{senderName}}`, `{{eventName}}`, `{{projectCode}}`, `{{projectName}}`, `{{version}}`, `{{changeReason}}`, `{{changeSummary}}`, `{{link}}` | Bốn email mỗi mục. Email lỗi xử lý ở **Hàng đợi email** |

**Gửi duyệt báo giá nội bộ**

1. Ở báo giá Nháp, chọn **Gửi duyệt**. Hộp thoại hiện các bước của luồng **Duyệt báo giá** (Cấu hình → Luồng duyệt, mặc định hai bước: một thành viên phòng Kinh doanh, rồi một thành viên Ban Giám đốc). Với mỗi bước, chọn một người thuộc vai trò hoặc phòng của bước đó, đang hoạt động, có quyền xem và duyệt báo giá, khác người lập, người gửi và người phụ trách báo giá; mỗi người chỉ duyệt một bước. Cài đặt đã chạy trước đợt này vẫn giữ luồng một bước Trưởng phòng Cung ứng cho đến khi nhận bản cập nhật cơ sở dữ liệu; muốn dùng hai bước ngay, quản trị sửa luồng ở Cấu hình → Luồng duyệt. Bước nào chưa có ai đủ điều kiện thì hộp thoại nói rõ bước đó và cách xử lý. Bước "mọi người có vai trò này đều phải duyệt" không cần chọn: tất cả lần lượt duyệt. CC chỉ gồm thành viên dự án đang hoạt động có quyền xem báo giá đó. Nếu người duyệt bị đổi vai trò hoặc mất quyền sau khi gửi, email duyệt đang chờ sẽ không được gửi.
2. Xem bản xem trước thật (To là người duyệt bước 1, tiêu đề, nội dung) rồi xác nhận.
3. Trang báo giá hiện từng bước: người duyệt, đã duyệt lúc nào, bước đang chờ và hạn xử lý, cùng trạng thái gửi email.
4. Người của bước đang chờ bấm **Duyệt** (xác nhận) hoặc **Từ chối duyệt** (bắt buộc ghi lý do). Duyệt một bước thì báo giá chuyển cho người bước sau, kèm email và thông báo; duyệt bước cuối thì báo giá thành Đã duyệt. Từ chối ở bất kỳ bước nào thì báo giá về Nháp để Kinh doanh sửa và gửi lại.
5. Khi trả lại báo giá, người duyệt phải nhập lý do, ví dụ "Thiếu điều khoản thanh toán." Để trống thì hệ thống không trả lại và báo cần nhập lý do. Lý do vào lịch sử duyệt, và người đã gửi duyệt nhận một thông báo trong ứng dụng kèm lý do và link tới báo giá. Rút báo giá về Nháp thì không có thông báo này.
6. Báo giá đang chờ duyệt không sửa được. Muốn sửa hoặc đổi người duyệt, người phụ trách bấm **Rút về Nháp** (có xác nhận) ở bất kỳ bước nào, sửa, rồi gửi duyệt lại từ bước 1. Lịch sử ghi việc rút. Tài liệu đính kèm vẫn tải lên và xóa được trong lúc chờ.

Chỉ người của bước đang chờ duyệt hoặc từ chối được; người bước sau phải chờ tới lượt (hệ thống báo đang chờ ai, ở bước mấy). Người trong chuỗi xem được báo giá cả trước và sau lượt của mình.

Người trong chuỗi xem được cả các phiên bản và tài liệu của báo giá để quyết định.

Khi một người duyệt nghỉ việc, đổi vai trò hoặc mất quyền xem, duyệt báo giá:
- Trang báo giá ghi "Không còn đủ điều kiện duyệt" ở bước của họ, trước khi ai bấm gì.
- Người bước sau không còn đủ điều kiện: người đang duyệt không chuyển tiếp được. Họ **Từ chối duyệt** để Kinh doanh gửi lại với người khác, hoặc nhờ quản trị khôi phục tài khoản, quyền.
- Nút xám nghĩa là bạn có quyền nhưng chưa dùng được với hồ sơ này; dòng chữ bên cạnh hoặc khi rê chuột nói vì sao. Không thấy nút nghĩa là tài khoản chưa được cấp quyền.
- Người đang giữ báo giá không còn đủ điều kiện: không ai bấm được nút Duyệt. Người phụ trách **Rút về Nháp** để chọn người khác; người khác trong chuỗi thấy ai rút được.
- Nếu trang đang mở đã cũ (báo giá vừa được duyệt, rút lại hoặc trả về), hệ thống báo tải lại trang thay vì làm theo trạng thái cũ. Việc duyệt làm trên hệ thống; email chỉ chứa liên kết. Báo giá đã gửi giữ nguyên chuỗi lúc gửi, kể cả khi quản trị đổi luồng sau đó; báo giá đang chờ từ trước khi có chuỗi, hoặc gửi theo luồng một bước Trưởng phòng Cung ứng cũ, vẫn do người đã chọn quyết định và hoàn tất theo chuỗi cũ. Email ở **Cần xử lý** chưa chắc là chưa gửi được: quản trị viên kiểm tra SMTP, hỏi người duyệt, rồi bấm **Gửi lại** ở **Hàng đợi email**. Báo giá Chờ duyệt cũ chưa có người duyệt cần xử lý nghiệp vụ trước khi quyết định.

**Gửi duyệt giá đầu vào và rà soát Tài chính**

1. Chọn **Gửi duyệt**; hộp xem trước mở ra với ô **Người duyệt** để trống. Chọn một người trong danh sách thì email sẽ gửi hiện ra, và nút gửi chỉ bật sau khi đã chọn; email đi tới địa chỉ trong tài khoản của người được chọn, không nhập tay địa chỉ.
2. CC tùy chọn: tìm và đánh dấu người dùng NICON đang hoạt động, có email và xem được nhóm công việc này (tối đa 20 người). Người không mở được nhóm không có trong danh sách, và hệ thống từ chối nếu họ vẫn được gửi lên. Người duyệt không có trong danh sách CC. Mỗi lần đổi người duyệt hoặc CC, bản xem trước tự dựng lại.
3. Kiểm tra tiêu đề và nội dung, rồi chọn **Gửi duyệt và thông báo**. Hủy thì hồ sơ giữ nguyên. Khi quản trị viên tắt email này, hộp thoại báo email đang tắt và chỉ gửi duyệt.

Người duyệt phải đang hoạt động, có quyền duyệt, có email hợp lệ và khác người lập. Với báo giá đầu vào và BOQ dự thầu, người duyệt cần thêm quyền **Duyệt giá đầu vào và BOQ dự thầu**; mặc định Trưởng bộ phận Cung ứng và PM giữ quyền này. Danh sách trống thì nhờ quản trị viên cấp quyền. Hồ sơ đã gửi vẫn do người đã chọn quyết định. Người đó không còn quyền duyệt giá thì chỉ từ chối được, để người gửi chọn người duyệt khác. Với hồ sơ Tài chính rà soát hồ sơ thầu hoặc rà soát thương mại, danh sách chỉ gồm người được cấp quyền duyệt phần tài chính (**Duyệt phần tài chính của gói việc** ở Phân quyền). Người duyệt và người CC nhận cùng một liên kết tới nhóm công việc.

Sau khi gửi, màn hình theo dõi tối đa 2 phút và báo đã gửi hay cần xử lý. Mục **Email thông báo gửi duyệt** lưu người nhận, CC và trạng thái; bấm Làm mới để xem. Email lỗi được gửi lại tự động; email ở **Cần xử lý** do quản trị viên gửi lại ở **Hàng đợi email**. Duyệt hay trả lại vẫn làm trên hệ thống.

### 12.3 Cài đặt email

Trang **Cài đặt** có năm tab: Cài đặt chung, Giới hạn và duyệt, Tệp tải lên, Bản đồ và trình chiếu, Google Drive. Các mục dung lượng tệp nêu trong hướng dẫn này (ví dụ Tài liệu dự án, Tệp công việc) nằm trong tab Tệp tải lên.

Trong **Cài đặt** (`/admin/settings`): tiêu đề và nội dung email OTP, tiêu đề và nội dung email hồ sơ ứng tuyển, địa chỉ nhận thông báo ứng tuyển, tiêu đề và nội dung điền sẵn khi gửi báo giá.

---

## 13. Tải tệp lên

**Sơ đồ luồng.** Chỉ vẽ phần đã có trong hệ thống.

*Tải tệp lên*

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Chọn tệp và bấm tải lên"] --> B{"Tệp lớn hơn 8 MB?"}
  B -->|"Không"| C["Gửi một lần"]
  B -->|"Có"| D["Gửi từng phần, tiến độ<br/>hiện ở khay tải lên"]
  D --> E{"Mất mạng giữa chừng?"}
  E -->|"Có"| F["Tự gửi lại phần đang dở,<br/>không tải lại từ đầu"]
  E -->|"Không"| G["Lưu tệp"]
  F --> G
  C --> G
  D --> H["Tải lại trang hoặc lỗi:<br/>chọn lại đúng tệp đó, giữ<br/>nguyên các ô khác, gửi tiếp<br/>phần còn thiếu trong 24 giờ"]
  D --> I["Bấm X trên khay: hủy, phần<br/>đã gửi bị xóa khỏi máy chủ"]
  G --> J{"Gửi lại trong 10 phút,<br/>cùng tệp, các ô và phiên bản?"}
  J -->|"Có, còn được nhận"| K["Trả kết quả đã lưu"]
  J -->|"Có, mất quyền chức năng<br/>hoặc không còn xem dự án"| L["Từ chối"]
  J -->|"Không"| M["Xử lý lần tải mới"]
```

| Loại | Giới hạn |
|---|---|
| Ảnh nội dung website | Tối đa 5 MB; JPG, JPEG, PNG, GIF, WebP, SVG. Ảnh không còn được dùng sẽ tự dọn định kỳ |
| CV ứng tuyển | Tối đa 20 MB; PDF, Word. Chỉ người có quyền xem hồ sơ ứng tuyển mở được |
| Tài liệu dự án, hồ sơ chuẩn bị thi công (CM) | 20 tệp/lần; mỗi tệp theo **Cài đặt → Tài liệu dự án** (mặc định 100 MB, tối đa 100 MB); chỉ chặn tệp chạy được ([3.0](#30-dự-án)) |
| Tệp công việc | 10 tệp/lần; mỗi tệp theo **Cài đặt → Tệp công việc** (mặc định 20 MB, tối đa 100 MB); PDF, Word, Excel, JPG, PNG ([3.0.1](#301-nhóm-công-việc)) |
| Tệp hợp đồng, phụ lục | Theo **Cài đặt → Tệp hợp đồng** (mặc định 100 MB, tối đa 5 GB) |
| Tài liệu báo giá | Theo **Cài đặt → Tệp báo giá** (mặc định 20 MB, tối đa 100 MB); PDF, Word, Excel, JPG, PNG |
| Tệp minh chứng RFQ | Theo **Cài đặt → Tệp RFQ** (mặc định 20 MB, tối đa 100 MB); nhận cả bản vẽ CAD, chỉ chặn tệp chạy được |
| Tài liệu khách hàng | Theo **Cài đặt → Tệp khách hàng** (mặc định 20 MB, tối đa 100 MB); PDF, Word, Excel, JPG, PNG |
| BOQ Excel | Tối đa 20 MB |

Tệp lớn hơn 8 MB ở mọi màn hình được gửi từng phần, tiến độ hiện ở khay tải lên góc dưới:

- Mất mạng giữa chừng thì hệ thống tự gửi lại phần đang dở, không tải lại từ đầu.
- Nếu tải lại trang hoặc lần tải trước báo lỗi, hãy chọn lại **đúng tệp đó**, giữ nguyên các ô khác rồi bấm tải lên: hệ thống gửi tiếp phần còn thiếu (trong vòng 24 giờ).
- Nếu máy chủ đã nhận đủ yêu cầu, việc lưu vẫn tiếp tục khi mất mạng. Trong 10 phút, gửi lại đúng tệp và các ô trên cùng phiên bản bản ghi để nhận kết quả đã lưu. Bạn không nhận được nếu đã mất quyền của chức năng, hoặc với tệp dự án là không còn xem được dự án (Implemented, #842).
- Nếu bạn mở lại hồ sơ đã đổi, sửa một ô, đổi tệp hoặc gửi lại sau 10 phút, hệ thống xử lý như một lần tải mới. Nếu hồ sơ đã bị xóa, hãy mở hồ sơ mới trước khi tải tệp lên.
- Bấm ✕ trên khay để huỷ; phần đã gửi được xoá khỏi máy chủ.
- Trên màn hình hẹp hơn 1024px, khay nằm sát đáy; hộp thoại, trang và menu tự chừa chỗ phía trên khay nên nút bấm không bị che. Trên màn hình thấp hơn 640px (ví dụ điện thoại xoay ngang hoặc điện thoại nhỏ cầm dọc), hộp thoại và menu giữ nguyên chiều cao; thu gọn khay để bấm các nút ở cuối.

---

## 14. Tài liệu kỹ thuật

Phần tham chiếu API (endpoint, ví dụ request/response) và mô hình dữ liệu dành cho lập trình viên, nằm trong `application_developer.md`. Khi chạy môi trường phát triển, tài liệu API tương tác ở Swagger (`/swagger`). Quyền trên API kiểm tra theo mã quyền, giống như trên giao diện.

Trong mục Nhật ký và Báo cáo, mở bản nháp để thêm hoặc bỏ từng ảnh JPG hoặc PNG. Chọn Tuần hoặc Tháng để xem và in báo cáo từ nhật ký đã xác nhận. Trong chi tiết đề xuất vật tư, chọn Tải phiếu Excel để tải mẫu NICON.
