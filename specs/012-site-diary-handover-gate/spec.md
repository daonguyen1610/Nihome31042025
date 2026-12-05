# Feature Specification: Chưa có biên bản giao mặt bằng thì chưa mở nhật ký công trường

**Feature Branch**: `feat/517-site-diary-gate`
**Created**: 2026-12-04
**Status**: Draft
**Module spec**: `005-construction` (FR-003, FR-011 và mục Target "Checklist cổng 4") · **Issue**: #517 (M-07, `Gop_y_lap_trinh_v2`)
**Input**: "Thiếu BB-04 thì không mở được nhật ký công trường. Điều kiện khởi công luôn cần BB-03 và BB-04."

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Chỉ huy trưởng chỉ ghi nhật ký sau khi chủ đầu tư giao mặt bằng (Priority: P1)

Hiện nhật ký tạo được bất cứ lúc nào, và biên bản giao nhận mặt bằng chỉ bắt buộc khi Phòng CM đánh dấu. Sau thay đổi này, một dự án chưa có biên bản giao nhận và định vị mặt bằng (BB-04) thì Chỉ huy trưởng không tạo được nhật ký công trường, kể cả khi gọi thẳng API. Tải BB-04 lên xong là tạo được ngay, không cần chờ đủ mọi điều kiện khởi công khác.

**Why this priority**: nhật ký là sự thật công trường, và quy trình QT-05 bước 1 và 2 đặt giao mặt bằng trước khi ghi nhật ký.

**Independent Test**: tạo dự án mới có Chỉ huy trưởng, thử tạo nhật ký (bị chặn), gắn BB-04 vào Điều kiện khởi công, thử lại (tạo được).

**Acceptance Scenarios**:

1. **Given** dự án chưa có BB-04 và chưa có nhật ký nào, **When** Chỉ huy trưởng tạo nhật ký (giao diện hoặc API), **Then** bị từ chối, và thông báo dẫn tới mục Điều kiện khởi công.
2. **Given** dự án đã gắn BB-04 còn hiệu lực, nhưng chưa đủ các điều kiện khởi công khác, **When** Chỉ huy trưởng tạo nhật ký, **Then** tạo được.
3. **Given** dự án đã có ít nhất một nhật ký từ trước thay đổi này, **When** Chỉ huy trưởng tạo nhật ký mới dù chưa có BB-04, **Then** vẫn tạo được.
4. **Given** nhật ký bị từ chối, **Then** không có bản ghi nhật ký nào được lưu.

---

### User Story 2 - Phòng CM không bỏ được BB-03 và BB-04 khỏi điều kiện khởi công (Priority: P1)

Điều kiện khởi công luôn cần hai chứng từ: BB-03 (kế hoạch chất lượng kèm quyết định thành lập BCH) và BB-04. Phòng CM không bỏ chọn được. Biện pháp thi công và kế hoạch HSE vẫn tuỳ Phòng CM chọn như hiện nay.

**Why this priority**: gate khởi công chỉ có ý nghĩa nếu hai chứng từ nền tảng luôn được kiểm.

**Independent Test**: chuẩn bị một dự án đủ mọi điều kiện trừ BB-03, thử đánh dấu sẵn sàng khởi công.

**Acceptance Scenarios**:

1. **Given** dự án thiếu BB-03, **When** Phòng CM đánh giá điều kiện khởi công, **Then** dự án không đạt, và danh sách thiếu nêu BB-03.
2. **Given** dự án thiếu BB-04, **Then** dự án không đạt, và danh sách thiếu nêu BB-04, bất kể trước đó có đánh dấu "bắt buộc giao nhận mặt bằng" hay không.
3. **Given** Phòng CM mở form Điều kiện khởi công, **Then** BB-03 và BB-04 hiện là chứng từ bắt buộc, không có ô để bỏ chọn; biện pháp thi công và kế hoạch HSE vẫn có ô chọn.

---

### Edge Cases

- BB-04 là tài liệu dự án đã bị xoá hoặc đang chờ xoá: không tính là có BB-04.
- Dự án thiết kế chưa gắn Dự án vận hành thì không thể có BB-04: bị chặn như dự án chưa có BB-04, trừ khi đã có nhật ký (rule 5). Thông báo nói rõ cần gắn dự án vận hành.
- Hai người cùng tạo nhật ký lần đầu khi chưa có BB-04: cả hai bị từ chối; hành vi một nhật ký mỗi ngày mỗi dự án không đổi.
- Điều kiện khởi công đã đánh giá "đạt" trước thay đổi mà thiếu BB-03: lần đánh giá kế tiếp báo thiếu; bản ghi đánh giá cũ giữ nguyên làm lịch sử.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Máy chủ MUST từ chối tạo nhật ký công trường khi dự án chưa có BB-04 còn hiệu lực trong Điều kiện khởi công và chưa có nhật ký nào, cho mọi đường vào (giao diện, API).
- **FR-002**: Lời từ chối MUST có mã lỗi ổn định và thông báo nói rõ thiếu BB-04, dẫn tới mục Điều kiện khởi công, theo Principle V.
- **FR-003**: Chỉ BB-04 là đủ để mở nhật ký. Hệ thống MUST NOT đòi các điều kiện khởi công khác (kể cả BB-03) để tạo nhật ký.
- **FR-004**: Dự án đã có ít nhất một nhật ký MUST tiếp tục tạo nhật ký mới như trước.
- **FR-005**: Điều kiện khởi công MUST luôn kiểm BB-03 và BB-04. Phòng CM MUST NOT bỏ được hai mục này; giá trị "bắt buộc giao nhận mặt bằng" cũ MUST NOT còn ảnh hưởng.
- **FR-006**: BB-03 MUST là một chứng từ riêng trong Điều kiện khởi công, gắn bằng tài liệu dự án còn hiệu lực cùng dự án, theo cùng quy tắc minh chứng với BB-04.
- **FR-007**: Biện pháp thi công và kế hoạch HSE MUST vẫn tuỳ Phòng CM chọn.
- **FR-008**: Form Điều kiện khởi công MUST thêm chỗ gắn BB-03, bỏ ô chọn "bắt buộc" của BB-04, và hướng dẫn nêu hai chứng từ luôn bắt buộc. Mọi chữ mới có đủ tiếng Việt, Anh, Trung, Nhật.
- **FR-009**: Kết quả đánh giá điều kiện khởi công MUST lưu bản chụp có cả BB-03 và BB-04 để truy lại căn cứ.

### Key Entities

- **Chuẩn bị thi công (`ConstructionPreparation`)**: bản ghi theo dự án vận hành, đã có BB-04 (`SiteHandoverDocumentId`); thêm chứng từ BB-03.
- **Nhật ký công trường (`SiteDiary`)**: theo dự án thiết kế; chỉ tạo khi qua cổng BB-04.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 0 nhật ký mới được tạo cho dự án chưa có BB-04 và chưa có nhật ký, qua giao diện lẫn API.
- **SC-002**: Sau khi tải BB-04, Chỉ huy trưởng tạo được nhật ký ngay trong lần thử kế tiếp.
- **SC-003**: 100% dự án đang có nhật ký vẫn tạo được nhật ký mới.
- **SC-004**: Dự án thiếu BB-03 hoặc BB-04 không bao giờ đạt điều kiện khởi công.

## Assumptions

- BB-03 cần một trường chứng từ mới cạnh BB-04, vì hiện chưa có chỗ lưu "kế hoạch chất lượng". Đây là thay đổi model, migration `LinkConstructionQualityPlanDocument` đi cùng PR.
- Quyết định thành lập BCH nằm trong chứng từ BB-03 theo quy trình (QT-05 bước 1). Chứng từ "tổ chức BCH" đã có sẵn trong điều kiện khởi công không đổi.
- BB-04 được kiểm trên bản chuẩn bị thi công mới nhất của Dự án vận hành. Nếu một phiên bản chuẩn bị mới không còn BB-04 còn hiệu lực, dự án chưa có nhật ký bị chặn trở lại.
- "Đã có nhật ký" tính theo dự án thiết kế của nhật ký đang tạo, kể cả nhật ký ở trạng thái nháp.
- Dự án thiết kế chưa gắn Dự án vận hành bị chặn như chưa có BB-04, trừ khi đã có nhật ký. Cách này chưa được Phòng CM xác nhận; ghi vào PR.
- Chứng từ BB-03 và BB-04 là tài liệu dự án đã có sẵn thuộc nhóm biên bản nghiệm thu thi công, chuẩn bị thi công hoặc bàn giao (quy tắc hiện hành của minh chứng chuẩn bị).
