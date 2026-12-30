# Module Specification: Báo cáo và KPI

**Module**: 009-reports-kpi (module spec sống, không phải feature spec)

**Cập nhật**: 2026-12-27

**Nguồn**: `docs/user_guide.md` mục 2.5.4, 3.1.5 (tỷ lệ trúng thầu), 3.8; `docs/application_developer.md` mục 14

**Mã hóa trạng thái**: `Implemented`, `Partial`, `Target`, `Open decision`

## Phạm vi

Báo cáo dự án (xem và xuất XLSX hoặc PDF), tỷ lệ trúng thầu (mô tả ở `002-crm-sales`), đánh giá KPI tháng cho 11 vị trí với bằng chứng nguồn, loại trừ có duyệt, khiếu nại, khóa kỳ. KPI chỉ tính từ bản ghi nguồn đã xác nhận độc lập (`001-projects`). Trang chủ hiển thị hồ sơ chờ duyệt và số liệu công việc theo quyền.

## Trạng thái giao hàng

| Thành phần | Trạng thái | Ghi chú |
|---|---|---|
| Báo cáo dự án: tiến độ thiết kế có trọng số, thi công, nghiệm thu, việc quá hạn, giấy phép, giá trị theo hợp đồng | Implemented | Dự án có nhiều Hồ sơ thiết kế (issue #593, quyết định của chủ sở hữu 08/12/2026): tiến độ thiết kế là trung bình cộng tiến độ các hồ sơ chưa huỷ; một hồ sơ chưa đủ baseline thì báo chưa đủ kèm mã hồ sơ đó, trên màn hình, XLSX và PDF; chỉ còn hồ sơ đã huỷ thì chưa có nguồn. Giấy phép đếm theo Dự án (PRD v2 M3); Dự án chưa có giấy phép nào thì chưa có nguồn. |
| Xuất báo cáo dự án XLSX và PDF | Implemented | Theo ngôn ngữ giao diện |
| S-Curve lịch sử, tỷ lệ nghiệm thu, tài chính theo sổ thực tế, tồn kho, mức dùng BOQ, hiệu quả nhà cung cấp | Target | Hiện hiển thị chưa có dữ liệu theo từng nguồn |
| Bảng tổng hợp cho Ban giám đốc, phễu lead, cảnh báo tiến độ toàn công ty | Target | |
| Trang chủ tổng hợp việc cần làm của mọi phân hệ theo quyền (issue #848, User Story 6) | Partial | Đã giao FR-021, FR-022 và FR-023. FR-023b và FR-024 thuộc các PR sau. |
| Bộ lọc nâng cao lưu sẵn | Target | |
| KPI: 11 vị trí, 33 chỉ số mặc định, 5 tiêu chí | Partial | 29 chỉ số có nguồn số liệu, 4 chưa có nguồn |
| Loại trừ có duyệt, khiếu nại, khóa kỳ | Implemented | |
| Cấu hình KPI trong giao diện, dịch nội dung | Implemented | |
| Nguồn cho 4 chỉ số KPI còn thiếu | Open decision | Q-17 |
| Tỷ lệ 70/30, mục tiêu từng chỉ số | Partial | Tỷ lệ 70/30 đã chốt làm giá trị ban đầu, cấu hình được (Quyết định ủy quyền 28/12/2026); 14 chỉ số có mục tiêu khởi đầu; mục tiêu còn lại và nguồn số liệu theo #867 |

## Sơ đồ luồng

Các sơ đồ dưới đây vẽ luồng đã giao. Khi hành vi đổi, sửa sơ đồ cùng PR.

### Từ trang chủ đến danh sách công việc

```mermaid
flowchart TD
  A["Mở trang chủ"] --> B["Kiểm tra quyền của từng khối và từng số liệu"]
  B --> C["Tải hồ sơ chờ duyệt và số liệu được phép xem"]
  C -->|"Có hồ sơ chờ duyệt"| D["Bấm hồ sơ để xem và xử lý"]
  C -->|"Có số liệu mới"| E["Bấm số để mở danh sách đã lọc"]
  C -->|"Việc của tôi, phễu, tuyển dụng"| H["Mở mục hoặc màn hình của phân hệ"]
  C -->|"Lỗi tải"| F["Thử tải lại phần bị lỗi"]
  F --> C
  C -->|"Không có hồ sơ chờ duyệt và không có khối khác"| G["Mở Thông báo hoặc dùng thanh menu"]
```

### Từ bản ghi nguồn đến khóa kỳ KPI

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart TD
  A["Bản ghi nguồn: công việc<br/>Đã xác nhận KPI, hồ sơ<br/>nguồn đã duyệt"] --> B["Tính phần định lượng, mặc<br/>định 70%: điểm từ 0 đến<br/>120"]
  B --> S["Độ trễ tiến độ liên phòng:<br/>xem bản chụp đã dùng để tính kỳ"]
  S -->|"Có quyền và thuộc phạm vi Dự án"| T["Xem tiến độ hiện tại"]
  B --> C["Người có quyền chấm KPI<br/>chấm 5 tiêu chí, mặc định<br/>30%"]
  C --> D{"Điều kiện khóa kỳ"}
  D -->|"Thiếu đánh giá, không<br/>có số liệu định lượng,<br/>khiếu nại còn mở, loại<br/>trừ chưa duyệt, thiếu<br/>mục tiêu hoặc dữ liệu<br/>nguồn lỗi"| E["Server từ chối khóa"]
  E --> B
  D -->|"Đủ"| F["HCNS khóa kỳ: giữ nguyên<br/>kết quả, mục tiêu, tỷ lệ,<br/>tên chỉ số"]
  F --> G["Không mở khóa lại"]
```

Chỉ số thiếu dữ liệu nguồn hoặc chưa có nguồn bị bỏ qua, trọng số chia cho chỉ số còn lại. Người được chấm không tự chấm KPI của mình.

### Loại trừ bản ghi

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

Người đề nghị và người được chấm không tự duyệt.

### Khiếu nại KPI tháng

```mermaid
%%{init: {"htmlLabels": false, "flowchart": {"htmlLabels": false}}}%%
flowchart LR
  A["Nhân viên khiếu nại KPI<br/>tháng của mình"] --> B{"Trong hạn? Mặc định 2 ngày<br/>sau khi tháng kết thúc"}
  B -->|"Quá hạn"| C["Server từ chối"]
  B -->|"Trong hạn"| D["Người chấm và người khóa<br/>kỳ nhận thông báo"]
  D --> E["Chỉ họ đóng khiếu nại kèm<br/>câu trả lời"]
  E --> F["Cho phép khóa kỳ"]
```

### Mở danh sách từ sáu ô đếm của FR-023

```mermaid
flowchart LR
  A["Mở trang chủ"] --> B["Hiện ô đếm theo quyền xem từng sổ"]
  B --> C["Đếm theo trạng thái trên các dự án được xem"]
  C --> D["Bấm vào ô để mở danh sách cùng trạng thái"]
  D --> E["Đổi tab thì bỏ bộ lọc trạng thái"]
```

## User Scenarios & Testing

### User Story 1 - Báo cáo dự án cho người có quyền xem (Priority: P1)

Người có quyền xem báo cáo dự án mở báo cáo theo danh mục hoặc từng dự án, lọc theo dự án và khoảng ngày, và xuất file.

**Why this priority**: là báo cáo vận hành chính hiện có.

**Independent Test**: mở báo cáo với tài khoản có và thiếu quyền phân hệ nguồn, xuất XLSX và PDF, chia sẻ URL.

**Acceptance Scenarios**:

1. **Given** bộ lọc dự án và ngày, **Then** lưu trên URL để tải lại hoặc chia sẻ.
2. **Given** người dùng thiếu quyền xem phân hệ nguồn, **Then** số của nguồn đó không hiện.
3. **Given** nguồn chưa có dữ liệu (S-Curve lịch sử, nghiệm thu, tài chính thực tế, tồn kho, BOQ, nhà cung cấp), **Then** hiển thị chưa có dữ liệu theo từng nguồn, không tính số thay thế.
4. **Given** số tiền đợt thanh toán, **Then** hiển thị là giá trị theo lịch hợp đồng, không phải tiền mặt, doanh thu hay công nợ.
5. **Given** người có quyền xuất, **Then** tải XLSX hoặc PDF theo bộ lọc bằng ngôn ngữ giao diện.

---

### User Story 2 - Tính điểm KPI tháng (Priority: P1)

Hệ thống tính điểm tháng gồm phần định lượng (mặc định 70%) và phần quản lý chấm (mặc định 30%), kèm bằng chứng từng chỉ số.

**Why this priority**: là kết quả đánh giá nhân sự của NICON.

**Independent Test**: tính KPI với đủ, thiếu số liệu, thiếu mục tiêu và dữ liệu lỗi. Kiểm tra điểm 0 đến 120.

**Acceptance Scenarios**:

1. **Given** chỉ số cao hơn là tốt, mục tiêu 25%, thực tế 20%, **Then** điểm 80.
2. **Given** chỉ số thấp hơn là tốt, mục tiêu 72 giờ, mức 0 điểm 144 giờ, thực tế 108 giờ, **Then** điểm 50. Mức 0 điểm để trống thì lấy gấp đôi mục tiêu. Mục tiêu bằng 0 thì phải nhập mức 0 điểm.
3. **Given** điểm vượt mục tiêu, **Then** điểm tối đa 120 và tối thiểu 0.
4. **Given** chỉ số thiếu dữ liệu nguồn hoặc chưa có nguồn, **Then** bỏ qua và chia trọng số cho chỉ số còn lại. Thiếu cấu hình mục tiêu hoặc dữ liệu nguồn lỗi chặn khóa kỳ.
5. **Given** chỉ công việc ở trạng thái Đã xác nhận KPI, **Then** mới được tính KPI. Bản nháp hoặc dữ liệu chưa đồng bộ không tính.
6. **Given** nhân viên đổi vị trí giữa tháng đang chạy, **Then** kỳ theo vai trò hiện tại. Tháng đã kết thúc hoặc nhân viên đã nghỉ thì kỳ giữ vị trí đã lưu lúc tính.
7. **Given** mỗi chỉ số, **Then** liệt kê các bản ghi nguồn theo mã và tên kèm giá trị đóng góp.

---

### User Story 3 - Quản lý chấm và khóa kỳ (Priority: P1)

Người có quyền `analytics.kpi.review` chấm 5 tiêu chí (0 đến 100), không phân biệt phòng. HCNS khóa kỳ.

**Why this priority**: kết quả cuối cùng cần chốt và bất biến.

**Independent Test**: chấm, thử tự chấm, thử khóa thiếu đánh giá, khiếu nại còn mở, đề nghị loại trừ chưa duyệt, khóa thành công, thử mở khóa.

**Acceptance Scenarios**:

1. **Given** người được chấm, **When** tự chấm KPI của mình, **Then** server từ chối.
2. **Given** thiếu đánh giá của quản lý, không có chỉ số định lượng nào có số liệu, khiếu nại còn mở, hoặc đề nghị loại trừ chưa duyệt, **When** khóa kỳ, **Then** server từ chối.
3. **Given** kỳ đã khóa, **Then** giữ nguyên kết quả, mục tiêu, tỷ lệ và tên chỉ số, kể cả khi cấu hình đổi sau. Không mở khóa lại được.
4. **Given** khi tính hoặc khóa tháng đã qua, **Then** hệ thống chỉ lấy người có kỳ KPI trong tháng đó.
5. **Given** người đánh giá đang chấm, **Then** thấy số công việc phòng ban của nhân viên đến hạn trong tháng: đúng hạn, trễ hạn, chưa đến hạn.
6. **Given** nhân viên, **Then** thấy KPI của mình. Người có quyền chấm KPI thấy thêm người mình được chấm. Người có quyền xem toàn bộ thấy mọi người.

---

### User Story 4 - Loại trừ bản ghi và khiếu nại (Priority: P2)

Bản ghi trễ không do lỗi của nhân viên được đề nghị loại trừ và được duyệt. Nhân viên khiếu nại KPI tháng của mình.

**Why this priority**: bảo đảm công bằng khi nguyên nhân nằm ngoài nhân viên.

**Independent Test**: đề nghị loại trừ, duyệt bằng BGĐ, duyệt bằng PM của dự án, thử tự duyệt, khiếu nại trong và sau hạn.

**Acceptance Scenarios**:

1. **Given** đề nghị loại trừ, **Then** có chỉ số, bản ghi, lý do từ danh mục `kpi_exclusion_reason` và ghi giải thích.
2. **Given** người có quyền `analytics.kpi.exclusions.approve-any` (mặc định BGĐ), **Then** duyệt hoặc từ chối mọi bản ghi. PM chỉ duyệt bản ghi thuộc dự án mình quản lý. Cả hai cần quyền `analytics.kpi.exclusions.approve` và ghi chú.
3. **Given** người đề nghị hoặc chính người được chấm, **When** tự duyệt, **Then** server từ chối.
4. **Given** duyệt, **Then** duyệt và tính lại kỳ cùng thành công hoặc cùng không lưu. Bản ghi chuyển sang phần đã loại trừ của bằng chứng. Bản ghi dữ liệu lỗi được loại trừ thì chỉ số hết lỗi.
5. **Given** khiếu nại sau hạn (mặc định 2 ngày sau khi tháng kết thúc, cấu hình được), **Then** server từ chối.
6. **Given** khiếu nại hợp lệ, **Then** người chấm và người khóa kỳ nhận thông báo. Chỉ họ đóng được khiếu nại kèm câu trả lời.

---

### User Story 5 - Cấu hình khung KPI (Priority: P2)

Chỉ quản trị viên và BGĐ cấu hình vị trí, chỉ số, tiêu chí, mục tiêu, trọng số.

**Why this priority**: không ai tự sửa mục tiêu của chính mình.

**Independent Test**: sửa trọng số tổng khác 100%, để trống ô số, thêm chỉ số mới, đổi tên, dịch.

**Acceptance Scenarios**:

1. **Given** Kế toán, Trưởng phòng Kinh doanh hoặc Tài chính, **When** sửa cấu hình KPI, **Then** server từ chối. Họ vẫn xem và xuất được.
2. **Given** tổng trọng số của một vị trí khác 100%, **Then** server từ chối.
3. **Given** ô số để trống, **Then** từ chối ngay tại ô, không lưu thành 0.
4. **Given** thêm chỉ số mới, **Then** bắt đầu ở trạng thái tắt, trọng số 0, chọn một cách tính từ danh mục cách tính. Mục đã có lịch sử thì tắt, không xóa.
5. **Given** hộp thoại thêm hoặc sửa, **Then** chỉ nhập tên tiếng Việt. Tên Anh, Trung, Nhật dịch ở Dịch nội dung, mục mới hiện là chưa dịch. Đổi tên tiếng Việt giữ bản dịch đã có.
6. **Given** người khác vừa lưu mục đó, **Then** hệ thống báo tải lại trước khi lưu.
7. **Given** thay đổi cấu hình, **Then** áp dụng cho kỳ chưa khóa ở lần tính tiếp theo.

### User Story 6 - Trang chủ cho biết việc cần làm ở mọi phân hệ (Priority: P1)

Người đăng nhập mở trang chủ và thấy ngay số việc đang chờ, đang quá hạn ở các phân hệ mình có quyền, trên toàn bộ dự án mình được xem. Bấm vào một số mới thì tới màn hình liệt kê đúng các bản ghi đó.

Đợt 1 gồm các khối trong FR-022. Nếu có quyền `work.packages.view`, người xem thấy tối đa 5 hồ sơ chờ duyệt, theo thứ tự cũ nhất trước, và có thể mở tab **Chờ tôi duyệt** để xem đủ. Người không có quyền này xem đủ hồ sơ chờ duyệt ngay trên trang chủ. NICON chưa xác nhận nội dung các khối đã chọn theo ủy quyền.

**Why this priority**: issue #848 (trang chủ trắng) cùng Q-02 và N-13 trong `docs/Nicon/MoMs/2026-11-19/Gop_y_lap_trinh_v2_NICON_Management_System.md`. PRD v2 mục M8 yêu cầu dashboard điều hành không dùng số liệu website.

**Independent Test**: đăng nhập bằng tài khoản của Trưởng phòng Kinh doanh, Chỉ huy trưởng, Kế toán và nhân viên Cung ứng. So từng số trên trang chủ với tổng bản ghi trong danh sách mở ra.

**Acceptance Scenarios**:

1. **Given** người dùng có quyền của một phân hệ, **When** mở trang chủ, **Then** khối của phân hệ đó hiện số trong phạm vi bản ghi người đó được xem.
2. **Given** người dùng không có quyền của một số, **Then** số đó không hiện, trình duyệt không yêu cầu số đó và máy chủ từ chối nếu bị gọi trực tiếp (trừ số vị trí đang mở, vì trang tuyển dụng công khai đã hiện). Khối không còn số nào thì ẩn cả khối.
3. **Given** một số mới trên trang chủ (không gồm Việc của tôi, phễu và tuyển dụng), **When** bấm vào, **Then** màn hình đích mở sẵn bộ lọc và có tổng số bản ghi bằng số đã bấm.
4. **Given** một số không tải được, **Then** khối đó báo lỗi kèm nút thử lại, không hiện 0.
5. **Given** người dùng không được hiện khối nào ngoài Chờ tôi duyệt và không có mục nào chờ duyệt, **Then** trang chủ nói rõ, có nút tới Thông báo và chỉ người dùng tới thanh menu.

### Edge Cases

- Kỳ KPI vị trí HCNS chỉ có 1 trên 3 chỉ số có nguồn.
- `DEPT_HEAD`, `DESIGN_MANAGER`, `WAREHOUSE` chưa thuộc vị trí KPI nào. Quản trị viên gắn thêm được.
- Mẫu ISO `NS2-M01` có 11 tiêu chí đánh giá cá nhân khác với khung 11 vị trí KPI trong PRD.
- Tỷ lệ trúng thầu: kỳ không có gói nộp hiện trạng thái trống, khác 0% (`002-crm-sales`).
- Phần kiểm tra ATLĐ định kỳ của chỉ số an toàn và tỷ lệ khiếu nại của chỉ số QS thầu phụ chưa có nguồn.
- Ban Giám đốc và PM nhận thông báo khi có đề nghị loại trừ mới. PM không xem được KPI của người đó thì không nhận lại nội dung KPI sau khi duyệt.
- Tính tự động hằng đêm mặc định tắt. Đổi số ngày khiếu nại hay bật tắt tự tính không bắt phải tính lại.

## Requirements

### Functional Requirements

- **FR-001** (Partial): Báo cáo dự án MUST lấy số liệu theo quyền xem phân hệ nguồn. Nguồn thiếu quyền MUST NOT hiện số. Nguồn chưa có dữ liệu MUST hiện chưa có dữ liệu. Đã giao: lọc theo dự án người xem truy cập được; phần CM chỉ hiện số QS khi có quyền nguồn. Báo giá và hợp đồng theo quyền xem từng nguồn như `001-projects` FR-103. Phần thiết kế, thi công, nghiệm thu và giấy phép vẫn hiện với mọi người có `reports.projects.view`.
- **FR-002** (Implemented): Xuất báo cáo dự án MUST cần quyền xuất riêng, theo định dạng XLSX hoặc PDF, theo bộ lọc và ngôn ngữ giao diện.
- **FR-003** (Implemented): Điểm KPI tháng MUST gồm phần định lượng và phần quản lý chấm 5 tiêu chí (0 đến 100). Tỷ lệ mặc định 70 và 30 MUST cấu hình được, kể cả riêng từng vị trí (hiến pháp, Principle III).
- **FR-004** (Implemented): Điểm từng chỉ số MUST là 100 khi đạt mục tiêu, sàn và trần theo cài đặt KPI (mặc định 0 và 120), theo hai công thức cao hơn là tốt và thấp hơn là tốt.
- **FR-005** (Implemented): Trạng thái chỉ số MUST gồm Đã tính, Thiếu dữ liệu nguồn, Chưa có nguồn dữ liệu, Thiếu cấu hình mục tiêu, Dữ liệu nguồn lỗi. Hai trạng thái sau MUST chặn khóa kỳ.
- **FR-006** (Implemented): Chỉ công việc Đã xác nhận KPI MUST được tính KPI. Hệ thống MUST NOT tính bản nháp hoặc dữ liệu chưa đồng bộ. Chỉ số bản vẽ đạt lần duyệt đầu MUST tính mỗi bản vẽ một lần, vào tháng được duyệt lần đầu; đổi trạng thái hay tải tệp sau đó MUST NOT đếm lại.
- **FR-007** (Implemented): Mỗi chỉ số MUST liệt kê bản ghi nguồn theo mã, tên và giá trị đóng góp, và MUST tính lại cho cùng kết quả với cùng đầu vào.
- **FR-008** (Implemented): Không ai MUST tự chấm KPI của mình. Người chấm MUST có quyền `analytics.kpi.review`; vai trò và phòng không quyết định ai chấm, nên vị trí KPI không còn vai trò chấm riêng.
- **FR-009** (Implemented): Khóa kỳ MUST chỉ thành công khi đủ đánh giá quản lý, có ít nhất một chỉ số định lượng có số liệu (khi bật cài đặt này, mặc định bật), tháng đã kết thúc, điểm đã tính lại sau ngày cuối tháng, sau lần đổi cấu hình và sau loại trừ đã duyệt, lý do khóa từ 3 ký tự, không còn khiếu nại mở, không còn đề nghị loại trừ chưa duyệt, không còn chỉ số thiếu mục tiêu hoặc dữ liệu lỗi. Kỳ đã khóa MUST bất biến và MUST NOT mở khóa lại. Ngày khóa (mặc định ngày 5 tháng sau) là hạn hiển thị, không chặn khóa trễ.
- **FR-010** (Implemented): Loại trừ MUST dùng lý do từ danh mục `kpi_exclusion_reason` trong Danh mục dùng chung. Người đề nghị và người được chấm MUST NOT duyệt. Duyệt và tính lại MUST cùng thành công hoặc cùng không lưu.
- **FR-011** (Implemented): Khiếu nại MUST nhận đến hết số ngày cấu hình sau khi tháng kết thúc. Khiếu nại mở MUST chặn khóa kỳ của nhân viên đó.
- **FR-012** (Implemented): Chỉ quản trị viên và BGĐ MUST cấu hình KPI. Tổng trọng số của một vị trí MUST bằng 100%. Ô số trống MUST bị từ chối.
- **FR-013** (Implemented): Tên vị trí, chỉ số, tiêu chí MUST dịch qua Dịch nội dung và giữ bản dịch khi đổi tên tiếng Việt (hiến pháp, Frontend và backend contract).
- **FR-014** (Implemented): Mọi bước tính, chấm, loại trừ, khiếu nại, khóa MUST ghi nhật ký thao tác.
- **FR-015** (Partial): KPI MUST có 11 vị trí và 33 chỉ số mặc định. Chỉ số chưa có nguồn MUST hiện Chưa có nguồn dữ liệu và MUST NOT tính vào điểm. 4 chỉ số chưa có nguồn: chi phí thực tế so với ngân sách, giá trị VO được chủ đầu tư duyệt, tuyển dụng đúng hạn, thời gian xử lý yêu cầu hành chính.
- **FR-015, kiểm tra dữ liệu** ([#755](https://github.com/daonguyen1610/Nihome31042025/issues/755)). Khi chưa kết nối nguồn, hệ thống ghi `SourceUnavailable`. Với tỷ lệ và trung bình, kỳ không có bản ghi nhận `MissingData`. Cả hai trường hợp đều để trống giá trị và loại khỏi điểm định lượng. Giá trị đo bằng 0 vẫn được chấm theo mục tiêu. Kỳ đã khóa giữ tỷ trọng tại thời điểm khóa.
- **Nguồn cần đối chiếu trước khi bật**. M6 phụ trách dữ liệu chi phí và ngân sách, M4 cung cấp dữ liệu VO được chủ đầu tư duyệt, M0 cung cấp dữ liệu tuyển dụng và yêu cầu hành chính. BGĐ cần xác nhận công thức, người phụ trách dữ liệu và kỳ mẫu cho từng chỉ số. Không dùng VO đang chờ duyệt làm bằng chứng đã duyệt.
- **FR-016** (Target): Hệ thống SHOULD có bảng tổng hợp cho Ban giám đốc (lead, cơ hội, hợp đồng, dự án, tiến độ thi công, tài chính, cung ứng, phễu lead, cảnh báo tiến độ), S-Curve toàn công ty, bộ lọc lưu sẵn.
- **FR-017** (Implemented): Phần định lượng của KPI MUST NOT đếm công việc nội bộ; việc nội bộ chỉ vào phần 30% do quản lý chấm (câu 4). Không chỉ số mặc định nào dùng số công việc (`Data/Seeds/kpi/defaults.json`); số liệu `VerifiedWorkTaskCount` chỉ dùng khi quản trị viên tự thêm chỉ số.
- **FR-019** (Implemented): Hệ thống MUST có chỉ số `ProjectScheduleDelay` (đơn vị phần trăm, trung bình) cho PM: độ chậm của tiến độ tổng liên phòng ở bản chụp cuối tháng của từng dự án, PM là người ghi trên bản chụp, tiến độ vượt kế hoạch tính 0, tháng không có bản chụp thì không có bản ghi nguồn. Chỉ số này MUST NOT tự thêm vào cấu hình KPI mặc định; ADMIN hoặc BGĐ gắn vào vị trí khi muốn dùng. Chỉ số này đo khác `SiteProgressVariance` (tiến độ S-curve của CM), nên không gắn cả hai vào cùng vị trí. Chi tiết tính: `specs/001-projects/spec.md` FR-070 (#644).
- **FR-020** (Implemented): Bằng chứng của `ProjectScheduleDelay` MUST lưu mã bản chụp dùng để loại trừ, dự án, phiên bản, ngày chụp, % kế hoạch, % thực tế và độ trễ của kỳ tính. Kỳ cũ thiếu chi tiết vẫn hiện bằng chứng đã lưu. Hệ thống chỉ cấp link “Xem tiến độ hiện tại” cho người có quyền xem mọi Dự án hoặc là PM, người tạo hay thành viên hiện tại của Dự án, và có quyền `operations.projects.view`. Link mở bản đang phát hành.
- **FR-018** (Partial): Tỷ lệ 70% định lượng, 30% quản lý đánh giá là giá trị ban đầu, người có quyền cấu hình KPI đổi được theo vị trí (đã giao; Quyết định ủy quyền 28/12/2026; Góp ý v2 dòng 178 và 190 đến 192). Đã giao mục tiêu khởi đầu cho 14 chỉ số (100% cho `PM_COST_VS_BUDGET` và 12 chỉ số đúng hạn hoặc đầy đủ, gồm `CHT_HSE_COMPLIANCE`; 5% cho `SITE_PROGRESS`; mức do chúng ta chọn, sửa được, không ghi đè chỉ số đã sửa). Còn lại theo #867: nguồn số liệu cho 4 chỉ số còn thiếu (Q-17); KPI cho trưởng bộ phận, Chủ nhiệm thiết kế, Thủ kho là đề xuất ở câu 5.

#### Trang chủ (issue #848)

Phạm vi và cách đo dưới đây là quyết định ủy quyền ngày 27/12/2026 (Opus 5.6), chốt ngày 28/12/2026. Sáu ô cung ứng và thi công đếm mọi hồ sơ trong các dự án người dùng được xem; việc của riêng từng người nằm ở khối Chờ tôi duyệt và Việc của tôi.

- **FR-021** (Implemented): Trang chủ cần quyền `dashboard.view` và MUST chọn khối theo quyền của từng số; cả phễu bán hàng theo một quyền `crm.opportunities.view`. Mỗi số mới MUST dùng cùng phạm vi bản ghi và cách lọc với danh sách đích. Khi dữ liệu chưa đổi, tổng của danh sách bằng số trên trang chủ. Việc của tôi, phễu bán hàng và tuyển dụng dùng cách hiển thị riêng. Số bằng 0 hiện 0. Khi tải lỗi, trang chủ MUST hiện lỗi và nút thử lại ở phần bị ảnh hưởng. Trang chủ MUST NOT hiện số liệu bài đăng, dự án website hoặc nút tạo bài đăng.
- **FR-022** (Implemented): Đợt 1 có Chờ tôi duyệt, Việc của tôi, dự án đang chạy (Active) và tạm dừng (OnHold), hợp đồng chủ đầu tư có đợt thu quá hạn, đề nghị chi chờ duyệt (ReadyForApproval) và đã duyệt chưa chi, báo giá chờ duyệt và đã gửi khách, phễu bán hàng, pháp lý, việc thi công, nghiệm thu và tuyển dụng. Khối pháp lý dùng cách tính và nhãn của sổ pháp lý: quá hạn (chưa được cấp), sắp đến hạn trong 7 ngày (theo ngày kết thúc của công việc liên kết, nếu không có thì theo hạn mục tiêu), và sắp hết hiệu lực trong 30 ngày. Khối thi công đếm công việc và lỗi tồn đọng quá hạn. Khối nghiệm thu đếm biên bản quá hạn. Ô đếm việc quá hạn có số lớn hơn 0 dùng màu cảnh báo, nhãn vẫn ghi chữ quá hạn. Số được đếm lại mỗi lần mở trang chủ. Trang chủ ẩn Chờ tôi duyệt khi danh sách đã tải và không có hồ sơ. Khối tuyển dụng giữ số liệu và danh sách theo vị trí, kiểm tra quyền trước khi tải và báo lỗi khi tải thất bại.

Giới hạn: tổng đơn ứng tuyển chỉ đếm đơn của vị trí đang mở và danh sách theo vị trí dừng ở 8 dòng. `GET /api/job-positions` là endpoint công khai; máy chủ chỉ trả số đơn cho người có `recruitment.applications.view` (issue #859).
- **FR-023** (Implemented): Trang chủ thêm sáu ô đếm. Mỗi ô cần quyền xem của sổ tương ứng và đếm trên mọi dự án người dùng được xem. Các ô đếm yêu cầu vật tư đã trình chờ duyệt (`Submitted`), cảnh báo vật tư chưa xử lý (`Open`), hỏi giá đang đánh giá (`UnderEvaluation`), vi phạm HSE chờ khắc phục (`Confirmed`), RFI đang mở (`Open`, gồm cả phiếu còn chờ phân người trả lời) và hồ sơ QA/QC chờ chủ đầu tư (`PendingOwner`). Yêu cầu vật tư còn chờ Chỉ huy trưởng kiểm tra nằm ngoài số đếm. Khi bấm vào một ô, danh sách mở ra với cùng trạng thái. Khi đổi tab, bộ lọc trạng thái được xóa.
- **FR-023c** (Implemented, [#952](https://github.com/daonguyen1610/Nihome31042025/issues/952)): Trang chủ và Tổng quan phòng Thiết kế (`010-platform` FR-062) thêm hai ô đếm hồ sơ thiết kế người dùng được xem: Đang chạy (`Active`) và Tạm dừng (`OnHold`). Khi bấm vào một ô, danh sách hồ sơ mở ra với cùng trạng thái.
- **FR-023b** (Target): Các PR sau MUST thêm dự án chậm tiến độ so với baseline đã công bố (kèm ngày chụp) và dự án chậm chưa có kế hoạch khắc phục; hồ sơ thiết kế quá hạn; dự án có số dư dòng tiền âm trong năm; và từng dự án với % khối lượng, % tiến độ, sớm hay trễ so với hợp đồng (họp 12/12/2026). Công thức của các số này chốt trong plan của PR đó. Các PR này cũng thêm gói thầu sắp đến hạn nộp, thiết bị đến hạn bảo trì hoặc hiệu chuẩn, bản vẽ shop và mẫu vật liệu chờ trả lời, phát sinh (VO) đang xử lý; kiểm tra rằng khảo sát, hồ sơ QS và gia hạn tiến độ đều có trong Chờ tôi duyệt; và ghi rõ "hợp đồng tôi phụ trách" trên số thu quá hạn của người không có quyền xem mọi hợp đồng. RFI giao cho người xem trả lời và vi phạm HSE giao cho người xem khắc phục MUST vào khối Việc của tôi.
- **FR-024** (Target): PR sau FR-023b MUST thêm khiếu nại chưa phân công và quá hạn; phiếu nhân sự chờ duyệt và bị trả lại; điểm KPI của chính người xem trong tháng và chỉ số thiếu dữ liệu.

Ngoài phạm vi: doanh thu, lãi lỗ, tồn kho, hiệu quả nhà cung cấp, biểu đồ xu hướng và số đếm tổng bản ghi.

### Key Entities

- **KPI position, indicator, criterion**: vị trí, chỉ số (cách tính, trọng số, mục tiêu, điểm sàn, trần), tiêu chí quản lý chấm.
- **KPI period (kỳ tháng)**: kỳ của một nhân viên, vị trí đã lưu, kết quả từng chỉ số, trạng thái khóa.
- **KPI evidence**: bản ghi nguồn đóng góp cho chỉ số, kèm giá trị.
- **KPI exclusion**: đề nghị loại trừ, lý do, người duyệt, ghi chú.
- **KPI complaint**: khiếu nại, người đóng, câu trả lời.
- **Project report**: báo cáo dự án tổng hợp từ nhiều phân hệ nguồn.

## Success Criteria

### Measurable Outcomes

- **SC-001**: 0 kỳ KPI đã khóa bị thay đổi kết quả sau khi khóa.
- **SC-002**: 0 chỉ số có số liệu mà không liệt kê được bản ghi nguồn đóng góp.
- **SC-003**: Tính lại một kỳ chưa khóa với cùng dữ liệu cho cùng điểm.
- **SC-004**: 0 điểm KPI do chính người được chấm nhập hoặc duyệt.
- **SC-005**: Báo cáo dự án không hiện số tiền hay tỷ lệ cho nguồn mà người xem thiếu quyền (hiện chỉ đạt ở phần CM, xem FR-001).
- **SC-006**: Với cùng dữ liệu, mỗi số ở ô đếm trên trang chủ bằng tổng bản ghi của màn hình mở ra khi bấm vào nó. Việc của tôi, phễu bán hàng và tuyển dụng theo cách hiển thị riêng ở FR-021.

## Assumptions

- 11 vị trí KPI là trách nhiệm công việc theo PRD, không phải tên khác của vai trò hệ thống.
- Mặc định 70% định lượng, 30% quản lý chấm; PRD v2 mục 6 ghi đây là đề xuất, Ban giám đốc chốt. Hạn khiếu nại 2 ngày và hạn khóa ngày 5 tháng sau là mặc định hệ thống, Ban giám đốc chốt khi ký ban hành (QT-08, QT-11).
- Điểm trần 120 và công thức thấp hơn là tốt là cách tính hiện có của hệ thống.

## Yêu cầu khách hàng chưa giao (Target)

Nguồn: PRD v2 mục 6, `Gop_y_lap_trinh_v2` và Bộ quy trình QT-11 trong `docs/Nicon/MoMs/2026-11-19/`. Đây là yêu cầu của khách, không phải hành vi đã giao.

- Quản lý trực tiếp chấm 30% theo 5 tiêu chí: hoàn thành, tuân thủ quy trình, chính xác, phối hợp, thái độ. Phần 70% định lượng gồm 3 chỉ số theo vị trí.
- Công việc nội bộ không có trọng số KPI riêng; đi vào phần 30%. Hệ thống hiển thị cho trưởng bộ phận số việc đúng hạn và quá hạn của từng người trong kỳ.
- Vai trò chưa có chỉ số trong PRD (đề xuất, Ban giám đốc chốt): Trưởng bộ phận 70% là điểm trung bình của phòng, 30% do Ban giám đốc chấm; Chủ nhiệm thiết kế dùng KPI thiết kế trên các dự án phụ trách; Thủ kho theo chênh lệch kiểm kê và phiếu nhập đúng ngày. Ban giám đốc và Quản trị hệ thống không tính KPI tự động. Xem FR-018.
- Chỉ Rev do lỗi nội bộ tính vào KPI thiết kế. Nguyên nhân VO (chủ đầu tư đổi, sai sót thiết kế, sai sót BOQ dự thầu, hiện trường) quyết định KPI của người gây ra. Vật tư xuất kho vượt khối lượng nghiệm thu tính hao hụt vào KPI Chỉ huy trưởng.
- Dashboard theo vai trò: Ban giám đốc xem dòng tiền, phải thu quá hạn, tiến độ các dự án và cảnh báo đỏ; PM, BCH và cá nhân xem việc, phiếu, mốc của mình (Q-02, **Partial**: xem FR-021 đến FR-024).
- Khóa kỳ ngày 5 hằng tháng, khiếu nại trong 2 ngày: là mức đề xuất, Ban giám đốc chốt khi ký ban hành (QT-08, QT-11).

## Khoảng trống so với tài liệu khách hàng

Nguồn: `docs/Nicon_BreakTask_v1.xlsx` (sheet "Yêu cầu mới 2005", dòng 91 đến 97), PRD 8 module và `Kế hoạch Kinh Doanh Nicon Group.jpg`; code đã đối chiếu ngày 04/12/2026.

- **Partial**: Xuất KPI hiện là tệp CSV cho một nhân viên và một kỳ (`KpiController.Export`, quyền `analytics.kpi:export`, có ghi nhật ký `kpi.export`). Khách yêu cầu xuất tức thì ra Google Sheets hoặc PDF, cho cá nhân và toàn công ty, theo thời điểm bất kỳ, tự lưu vào thư mục quản trị trên Drive (**Target**).
- **Partial**: Màn KPI có bằng chứng từng chỉ số và lọc theo năm, tháng, nhân viên (dòng 94). Chưa lọc theo phòng ban và vị trí.
- Trọng số chỉ số 40/30/30 (riêng Kinh doanh 40/40/20) của PRD 8 module giữ nguyên trong PRD v2 mục 6 và nằm trong phần định lượng. PRD v2 thêm tỷ lệ 70/30 (đề xuất) và 5 tiêu chí quản lý.
- Mục tiêu kinh doanh ghi ở `Kế hoạch Kinh Doanh Nicon Group.jpg` (không ghi ngày): doanh thu 300 tỷ, lợi nhuận gộp 18%, lợi nhuận ròng 12%; kiểm soát an toàn, dòng tiền, công nợ, pháp lý. Đây là bối cảnh, không phải quy tắc hệ thống; ngưỡng biên lợi nhuận cổng 2 do Ban giám đốc chốt.
- HR và Trưởng bộ phận Hành chính nhân sự có quyền xem toàn bộ, xuất và khóa kỳ KPI theo seed (BreakTask dòng 96).

## Liên kết

- Module liên quan: `001-projects` (công việc xác nhận), `002-crm-sales` (tỷ lệ trúng thầu), `005-construction`, `006-procurement-boq`, `007-finance`, `010-platform` (quyền, dịch).
- Hợp đồng kỹ thuật: `docs/application_developer.md` mục 14.
