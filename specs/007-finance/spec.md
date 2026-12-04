# Module Specification: Tài chính

**Module**: 007-finance (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-04

**Nguồn**: `docs/user_guide.md` mục 2.5.2 bước 4 và 11, mục 3.6; `docs/application_developer.md` mục 8.5, 8.6

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Theo dõi phải thu (hợp đồng đầu ra), phải trả (hợp đồng đầu vào), đề nghị thanh toán đầu vào, phát sinh (VO) và phụ lục, rà soát thương mại của Tài chính, kỳ kế toán. Hợp đồng chỉ có một bản ghi trong Sổ hợp đồng (`002-crm-sales`). Màn hình Tài chính lọc và theo dõi, không tạo bản hợp đồng thứ hai.

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Theo dõi phải thu (lọc hợp đồng đầu ra) | Implemented | |
| Theo dõi phải trả (lọc hợp đồng đầu vào) | Implemented | |
| Đề nghị thanh toán đầu vào, revision khi QS bị thay thế | Implemented | |
| VO ở hợp đồng (phụ lục thương mại) | Implemented | |
| VO từ công trường PH-05, hạn mức B, phiên bản BOQ mới | Implemented | Chính sách VO chính thức còn mở |
| Rà soát thương mại của báo giá và hồ sơ thầu | Implemented | Mô tả ở `002-crm-sales` |
| Kỳ kế toán, bút toán điều chỉnh và đảo | Implemented | |
| Hồ sơ thanh toán hai chiều, điều kiện thanh toán theo QS hai chiều | Partial | Chưa có chứng từ cho 4 loại gói |
| Dòng tiền, lãi lỗ theo dự án, so chi phí thực tế với dự toán | Target | |
| Tạm ứng và trả trước | Open decision | Điều kiện chờ FA chốt |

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

Kế toán lập đề nghị thanh toán cho hợp đồng đầu vào, kiểm tra, rồi người khác duyệt độc lập.

**Why this priority**: là điểm chi tiền, cần tách nhiệm vụ.

**Independent Test**: đi hết trạng thái bằng các vai trò khác nhau, thử tự duyệt, thay QS giữa chừng.

**Acceptance Scenarios**:

1. **Given** đề nghị Nháp, **When** chọn đợt QS đầu vào đã duyệt của đúng hợp đồng, **Then** lưu. Bỏ trống cho tạm ứng hoặc chưa có khối lượng.
2. **Given** người lập, sửa, gửi hoặc kiểm tra, **When** duyệt chính đề nghị đó, **Then** server từ chối.
3. **Given** QS đã gắn bị thay thế, **Then** kiểm tra, duyệt và chi dừng lại. Tạo revision kèm lý do giữ bản trước, tài liệu và số hóa đơn.
4. **Given** đề nghị Đã gửi hoặc Đã duyệt, **When** QS không còn hợp lệ, **Then** revision được. Đề nghị bị từ chối cũng revision được.
5. **Given** liên kết QS, **Then** chỉ ghi nguồn gốc, không thay kiểm tra hóa đơn, chứng từ, hợp đồng.
6. **Given** đợt thanh toán đã có đề nghị, **Then** không xóa được đợt đó.

---

### User Story 3 - Phát sinh (VO) từ công trường (Priority: P1)

CHT hoặc QS lập VO, Phòng CM kiểm tra, PM hoặc BGĐ phê duyệt theo hạn mức B, BOQ có phiên bản mới.

**Why this priority**: VO không được sửa ngầm baseline hay BOQ gốc.

**Independent Test**: lập VO dưới và trên hạn mức B, thay đổi giá với CĐT, duyệt, kiểm tra BOQ mới và phụ lục.

**Acceptance Scenarios**:

1. **Given** giảm khối lượng dưới mức đã yêu cầu vật tư, **When** lưu, **Then** server từ chối.
2. **Given** Phòng CM chuyển, **Then** hệ thống so giá trị VO trước VAT với hạn mức B. Không vượt thì PM của dự án duyệt, vượt thì BGĐ. Hạn mức B chưa nhập thì mọi VO do BGĐ duyệt.
3. **Given** PM của dự án khác, người lập hoặc người kiểm tra, **When** duyệt, **Then** server từ chối.
4. **Given** VO bị trả lại, **Then** người lập sửa và gửi lại. Trả lại cần lý do.
5. **Given** VO được duyệt, **Then** tạo phiên bản BOQ mới đã duyệt bằng BOQ cũ cộng phát sinh. Khối lượng đã yêu cầu trên BOQ cũ vẫn tính cho cùng hạng mục.
6. **Given** VO đổi giá với CĐT, **Then** tạo phụ lục hợp đồng ở trạng thái Đã gửi duyệt. Phụ lục chỉ cộng vào giá trị hiện tại sau khi được duyệt. Người lập VO không duyệt phụ lục này, PM hoặc BGĐ đã duyệt VO vẫn duyệt được.
7. **Given** BOQ có phiên bản mới sau khi lập VO, **Then** người duyệt trả lại để người lập cập nhật.
8. **Given** VO nội bộ, **Then** không có phụ lục.

---

### User Story 4 - Kỳ kế toán (Priority: P3)

Kỳ kế toán đi Đang mở, Đang đóng, Đã đóng. Sửa số sau khi đóng bằng bút toán điều chỉnh hoặc đảo.

**Why this priority**: bảo toàn số đã khóa.

**Independent Test**: đóng kỳ, thử sửa trực tiếp, tạo bút toán điều chỉnh, thử tự duyệt.

**Acceptance Scenarios**:

1. **Given** kỳ Đã đóng, **When** sửa trực tiếp số đã khóa, **Then** server từ chối.
2. **Given** bút toán điều chỉnh, **When** người lập, người gửi hoặc kế toán chịu trách nhiệm duyệt hoặc từ chối, **Then** server từ chối.

### Edge Cases

- VO chỉ làm đổi giá trị hiện tại khi ở Đã duyệt. Xóa VO Đã duyệt trừ khoản điều chỉnh khỏi giá trị hợp đồng.
- Một dự án có nhiều hợp đồng đầu vào. Nhà cung cấp chọn đúng loại (Nhà cung cấp hoặc Cả hai cho cung cấp, Thầu phụ hoặc Cả hai cho thầu phụ).
- QS bị thay thế sau khi trình đề nghị thanh toán: revision của cùng đề nghị, giữ số hóa đơn, duyệt lại. Bị thay thế sau khi duyệt: không chi tiền đến khi revision mới được duyệt (NICON 20/10/2026).
- Con số 5% trong mẫu thanh toán ISO là khoản giữ lại bảo hành, không phải ngưỡng chậm tiến độ.
- Đợt thu quyết toán vẫn theo dõi tiếp sau khi hợp đồng Đã quyết toán.
- Tệp hợp đồng và phụ lục giới hạn dung lượng theo **Cài đặt, Tệp hợp đồng** (mặc định 100 MB, nâng tới 5 GB).
- Hợp đồng Hoàn thành cũ đã chuyển thành Đã quyết toán, chưa có ngày và giá trị quyết toán.

## Requirements

### Functional Requirements

- **FR-001** (Implemented): Theo dõi phải thu MUST chỉ hiển thị hợp đồng đầu ra, theo dõi phải trả MUST chỉ hiển thị hợp đồng đầu vào. Hệ thống MUST NOT suy chiều từ dấu của số tiền.
- **FR-002** (Implemented): Hai màn hình MUST lọc, tổng hợp (giá trị hiện tại sau VO đã duyệt, khoản kế tiếp, rủi ro thu, đợt quá hạn, đợt đến hạn trong 30 ngày) và xuất CSV toàn bộ kết quả lọc. Bấm một dòng MUST mở đúng hợp đồng và cho quay lại danh sách đã lọc.
- **FR-003** (Implemented): Đề nghị thanh toán đầu vào MUST có trạng thái Nháp, Đang kiểm tra, Sẵn sàng phê duyệt, Đã phê duyệt, Đã từ chối, Đã thanh toán, Đã hủy.
- **FR-004** (Implemented): Người lập, sửa, gửi hoặc kiểm tra đề nghị MUST NOT duyệt chính đề nghị đó. Server MUST thực thi.
- **FR-005** (Implemented): Khi QS đã gắn bị thay thế, hệ thống MUST dừng kiểm tra, duyệt và chi. Revision MUST giữ bản trước, tài liệu và số hóa đơn, và MUST cần lý do.
- **FR-006** (Implemented): VO MUST thuộc đúng một hợp đồng. VO MUST có Nháp, gửi duyệt, Đã duyệt, Từ chối. Chỉ VO Đã duyệt MUST làm đổi giá trị hiện tại.
- **FR-007** (Implemented): VO từ công trường MUST theo ma trận: CHT hoặc QS lập, Phòng CM kiểm tra, PM của dự án (trong hạn mức B) hoặc BGĐ (mọi VO) phê duyệt. Hạn mức B MUST đọc từ **Cấu hình, Hạn mức duyệt phát sinh (B)** (VND, trước VAT), do ADMIN nhập (hiến pháp, Principle III).
- **FR-008** (Implemented): Duyệt VO MUST tạo phiên bản BOQ mới đã duyệt. VO đổi giá với CĐT MUST tạo phụ lục Đã gửi duyệt. Phụ lục MUST chỉ cộng vào giá trị hiện tại sau khi được duyệt. VO MUST NOT sửa ngầm baseline hay BOQ gốc.
- **FR-009** (Implemented): Người gửi một phụ lục MUST NOT duyệt hoặc từ chối phụ lục đó.
- **FR-010** (Implemented): Kế toán MUST chỉnh lịch thu và chi, kế toán phụ trách, trạng thái đề nghị, ngày thu hoặc chi thực tế. Kế toán MUST NOT sửa thông tin chính, trạng thái pháp lý, tài liệu, VO nếu thiếu quyền CRM tương ứng.
- **FR-011** (Implemented): Kỳ kế toán MUST có Đang mở, Đang đóng, Đã đóng. Số đã khóa MUST sửa bằng bút toán điều chỉnh hoặc đảo, không sửa trực tiếp.
- **FR-012** (Partial): Điều kiện thanh toán đầu vào SHOULD là hợp đồng đầu vào đã ký, phiếu nhập kho hợp lệ khi có vật tư, QS đầu vào đã duyệt. Đủ điều kiện MUST NOT tự thanh toán. Bằng chứng thiếu, lệch, bị đảo hoặc thay thế MUST chặn. Ma trận chứng từ 4 loại gói (chỉ vật tư, chỉ nhân công, thuê máy, hỗn hợp) chưa chốt.
- **FR-013** (Target): Hệ thống SHOULD hỗ trợ ghi thu chi thực tế, dòng tiền, lãi lỗ theo dự án và kỳ, so chi phí thực tế với dự toán.
- **FR-014** (Partial, đã có trả lời Góp ý lập trình v2 (19/11/2026)): chính sách VO là đề xuất chờ Ban giám đốc ban hành (câu 12); bảng chứng từ 4 loại gói đầu vào là bản nháp chờ Kế toán xác nhận (câu 13). Vẫn mở (**Open decision**): điều kiện và hạn mức tạm ứng (C), tỷ lệ giữ bảo lưu, nguồn số liệu KPI chi phí thực tế so với ngân sách. Chủ sở hữu quyết định: NICON, Kế toán bổ sung mục thiếu.

### Key Entities

- **Contract (đầu ra, đầu vào), PaymentMilestone**: dùng chung với Sổ hợp đồng, đợt thanh toán theo chiều.
- **PaymentRequest, revision**: đề nghị thanh toán đầu vào, trạng thái, liên kết QS, tài liệu, số hóa đơn.
- **VariationOrder, ContractAppendix**: VO và phụ lục thương mại.
- **Accounting period, adjustment entry**: kỳ kế toán và bút toán điều chỉnh hoặc đảo.
- **Finance review**: rà soát thương mại của Tài chính gắn báo giá hoặc gói thầu.

## Success Criteria

### Measurable Outcomes

- **SC-001**: 0 đề nghị thanh toán được duyệt bởi người đã lập, sửa, gửi hoặc kiểm tra nó.
- **SC-002**: 0 VO Đã duyệt thiếu phiên bản BOQ mới tương ứng.
- **SC-003**: 0 khoản chi cho đề nghị có QS đã bị thay thế mà revision chưa được duyệt.
- **SC-004**: Giá trị hiện tại của hợp đồng luôn bằng giá trị gốc cộng VO và phụ lục Đã duyệt, tính lại cho cùng kết quả.

## Assumptions

- Hạn mức B do BGĐ quyết định, ADMIN nhập. Chưa nhập thì mọi VO do BGĐ duyệt.
- Rà soát thương mại của Tài chính dùng lại hồ sơ đã duyệt của báo giá nguồn khi ký hợp đồng đầu ra.
- QT-05 và QT-06 là quy trình NICON cho VO, quyết toán. Hệ thống ghi nhận và kiểm tra điều kiện, không thay quy trình ngoài hệ thống.

## Yêu cầu khách hàng chưa giao (Target)

Nguồn: `Gop_y_lap_trinh_v2`, `Bo_quy_trinh_quan_ly_cong_viec_NICON` và PRD v2 trong `docs/Nicon/MoMs/2026-11-19/`. Đây là yêu cầu của khách, không phải hành vi đã giao.

- **Target**: Đợt chi tuần: bộ phận nộp trước chiều thứ 6, Ban giám đốc duyệt sáng thứ 7, chi sáng thứ 3 (QT-10, M-13).
- **Target**: Đối soát 3 bên (hợp đồng, phiếu nhập kho hoặc nghiệm thu khối lượng, hóa đơn). Đề nghị không khớp bị trả lại kèm lý do và không vào đợt chi.
- **Target**: Bộ chứng từ theo loại gói (vật tư, nhân công, thuê máy, hỗn hợp, quyết toán). Bảng trong câu 13 là bản nháp, chờ Kế toán xác nhận (**Open decision**).
- **Target**: Tạm ứng chỉ khi hợp đồng có điều khoản; hoàn ứng trước khi tạm ứng mới; tạm ứng trên hạn mức C có bảo lãnh. Giá trị C và tỷ lệ tối đa chưa chốt (**Open decision**).
- **Target**: Giữ bảo lưu mỗi đợt và giải tỏa khi hết bảo hành (HD-05). Phạt thầu phụ do PM duyệt và tự vào khoản khấu trừ của đề nghị thanh toán kế tiếp.
- **Target**: Chặn thanh toán phần vượt hợp đồng mua vào khi chưa có phụ lục; chặn đưa khối lượng vượt BOQ vào đợt gửi chủ đầu tư khi VO chưa được chủ đầu tư xác nhận.
- **Target**: Nhắc nợ tự động, P&L và dòng tiền dự án, xuất dữ liệu theo định dạng phần mềm kế toán (Q-04, Q-05).
- Ma trận duyệt: đề nghị thanh toán do Kế toán kiểm tra, Ban giám đốc duyệt trong đợt chi; quyết toán do QS lập, Kế toán kiểm tra, Ban giám đốc duyệt.

## Liên kết

- Module liên quan: `002-crm-sales` (hợp đồng, báo giá), `005-construction` (QS, VO từ công trường), `006-procurement-boq` (nhà cung cấp, phiếu kho, BOQ), `009-reports-kpi`.
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 8.5, 8.6.
