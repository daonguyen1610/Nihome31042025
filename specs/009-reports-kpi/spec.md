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
| Tổng quan công việc ba nhóm, Việc của tôi hai tab, gọn menu (issue #953, User Story 7) | Implemented | FR-025 đến FR-033. |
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
  B --> N{"Được xem nhóm nào<br/>của Tổng quan công việc"}
  N -->|"Toàn công ty, Theo phòng ban, Của tôi"| R["Bốn mục đo của nhóm đang chọn:<br/>vành theo quyền, hoặc dòng chữ<br/>khi nhóm chưa có nguồn số liệu"]
  R -->|"Xem số liệu"| S["Bảng từng dự án,<br/>mở dự án hoặc báo cáo nguồn"]
  N -->|"Không nhóm nào"| C
  N -->|"Chỉ có quyền việc"| T["Dòng Việc được giao cho tôi"]
  C -->|"Có hồ sơ chờ duyệt"| D["Bấm hồ sơ để xem và xử lý"]
  C -->|"Có số liệu mới"| E["Bấm số để mở danh sách đã lọc"]
  C -->|"Việc của tôi, phễu, tuyển dụng"| H["Mở mục hoặc màn hình của phân hệ"]
  C -->|"Lỗi tải"| F["Thử tải lại phần bị lỗi"]
  F --> C
  C -->|"Không có hồ sơ chờ duyệt và không có khối khác"| G["Mở Thông báo hoặc dùng thanh menu"]
```

### Việc của tôi

```mermaid
flowchart TD
  A["Mở Việc của tôi"] --> B["Tổng quan: chờ tôi duyệt,<br/>rồi việc liên quan đến tôi"]
  A --> C["Tạo và quản lý công việc"]
  C --> D["Kế hoạch của tôi:<br/>danh sách hoặc bảng"]
  C --> E["Giao việc: việc đã giao,<br/>mở Nhóm công việc"]
  C --> F["Báo cáo ngày"]
  D -->|"Có quyền cập nhật tiến độ"| G["Thêm việc cá nhân,<br/>máy chủ từ chối khi<br/>chưa thuộc phòng"]
  G --> H["Sửa, cập nhật %,<br/>đánh dấu xong hoặc hủy"]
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
  D -->|"Thiếu đánh giá, không<br/>có số liệu định lượng,<br/>khiếu nại còn mở, loại<br/>trừ chưa duyệt, thiếu<br/>mục tiêu, dữ liệu nguồn<br/>lỗi, tháng chưa kết thúc<br/>hoặc điểm cần tính lại"| E["Server từ chối khóa"]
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

Đợt 1 gồm các khối trong FR-022. Nếu có quyền `work.packages.view`, người xem thấy tối đa 5 hồ sơ chờ duyệt, theo thứ tự cũ nhất trước, và có thể mở tab **Tổng quan** của Việc của tôi để xem đủ. Người không có quyền này xem đủ hồ sơ chờ duyệt ngay trên trang chủ. NICON chưa xác nhận nội dung các khối đã chọn theo ủy quyền.

**Why this priority**: issue #848 (trang chủ trắng) cùng Q-02 và N-13 trong `docs/Nicon/MoMs/2026-11-19/Gop_y_lap_trinh_v2_NICON_Management_System.md`. PRD v2 mục M8 yêu cầu dashboard điều hành không dùng số liệu website.

**Independent Test**: đăng nhập bằng tài khoản của Trưởng phòng Kinh doanh, Chỉ huy trưởng, Kế toán và nhân viên Cung ứng. So từng số trên trang chủ với tổng bản ghi trong danh sách mở ra.

**Acceptance Scenarios**:

1. **Given** người dùng có quyền của một phân hệ, **When** mở trang chủ, **Then** khối của phân hệ đó hiện số trong phạm vi bản ghi người đó được xem.
2. **Given** người dùng không có quyền của một số, **Then** số đó không hiện, trình duyệt không yêu cầu số đó và máy chủ từ chối nếu bị gọi trực tiếp (trừ số vị trí đang mở, vì trang tuyển dụng công khai đã hiện). Khối không còn số nào thì ẩn cả khối.
3. **Given** một số mới trên trang chủ (không gồm Việc của tôi, phễu và tuyển dụng), **When** bấm vào, **Then** màn hình đích mở sẵn bộ lọc và có tổng số bản ghi bằng số đã bấm.
4. **Given** một số không tải được, **Then** khối đó báo lỗi kèm nút thử lại, không hiện 0.
5. **Given** người dùng không được hiện khối nào ngoài Chờ tôi duyệt và không có mục nào chờ duyệt, **Then** trang chủ nói rõ, có nút tới Thông báo và chỉ người dùng tới thanh menu.

### User Story 7 - Một trang tổng quan công việc và một trang Việc của tôi (Priority: P1)

Ban giám đốc xem tình hình toàn công ty bằng bốn biểu đồ. Trưởng phòng lọc theo phòng ban. Mỗi người xem phần của mình, duyệt hồ sơ, tự lập việc và viết báo cáo ngày mà không phải tìm qua nhiều mục menu.

**Why this priority**: NICON đặt trang này làm chỗ xem việc hằng ngày của mọi người; hiện phải mở nhiều mục menu.

**Independent Test**: đăng nhập lần lượt bằng Ban giám đốc, PM, kiến trúc sư và Chỉ huy trưởng; mỗi người thấy đúng các nhóm và biểu đồ theo quyền, mở được bảng số liệu, và làm được việc hằng ngày từ Việc của tôi.

**Acceptance Scenarios**:

1. **Given** người có `operations.projects.view` và `operations.projects.view.all`, **When** mở trang chủ, **Then** nhóm Toàn công ty mở đầu tiên với bốn mục đo.
2. **Given** dự án chưa có tiến độ phát hành, **When** xem mục tiến độ, **Then** dự án được đếm vào "chưa có số liệu", không tính 0%.
3. **Given** kiến trúc sư thuộc một phòng ban, **When** thêm việc ở Kế hoạch của tôi, **Then** việc giao cho chính họ và hiện trong danh sách.
4. **Given** người duyệt vắng mặt, **When** mở phần Chờ tôi duyệt, **Then** vẫn có liên kết ủy quyền duyệt.
5. **Given** người thiếu `construction.qs.view`, **When** mở nhóm Toàn công ty hoặc Của tôi, **Then** không có mục khối lượng và API trả 403.
6. **Given** chi phí vượt Dự chi, **When** xem mục chi phí, **Then** vành ghi số thật trên 100% và chữ "Vượt Dự chi".
7. **Given** một mục đo tải lỗi, **When** xem nhóm, **Then** chỉ mục đó báo lỗi kèm nút thử lại.
8. **Given** đường dẫn cũ `/admin/daily-reports` hoặc `?tab=board`, **When** mở, **Then** đến đúng phần mới của Việc của tôi.

**Ngoài phạm vi (#953)**: khối lượng và chi phí theo phòng ban (chưa có nguồn), đổi công thức của các báo cáo đang có, xóa trang hoặc dữ liệu.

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
- **FR-022** (Implemented): Đợt 1 có Chờ tôi duyệt, Việc của tôi, hợp đồng chủ đầu tư có đợt thu quá hạn, đề nghị chi chờ duyệt (ReadyForApproval) và đã duyệt chưa chi, báo giá chờ duyệt và đã gửi khách, phễu bán hàng, pháp lý, việc thi công, nghiệm thu và tuyển dụng. Khối pháp lý dùng cách tính và nhãn của sổ pháp lý: quá hạn (chưa được cấp), sắp đến hạn trong 7 ngày (theo ngày kết thúc của công việc liên kết, nếu không có thì theo hạn mục tiêu), và sắp hết hiệu lực trong 30 ngày. Khối thi công đếm công việc và lỗi tồn đọng quá hạn. Khối nghiệm thu đếm biên bản quá hạn. Ô đếm việc quá hạn có số lớn hơn 0 dùng màu cảnh báo, nhãn vẫn ghi chữ quá hạn. Số được đếm lại mỗi lần mở trang chủ. Trang chủ ẩn Chờ tôi duyệt khi danh sách đã tải và không có hồ sơ. Khối tuyển dụng giữ số liệu và danh sách theo vị trí, kiểm tra quyền trước khi tải và báo lỗi khi tải thất bại. Đổi theo #953 (Implemented): trang chủ bỏ hai ô đếm Dự án, vì FR-026 đã có cùng số. Từ #953, hai ô đếm Dự án đang chạy và Tạm dừng chỉ còn ở Tổng quan CRM; trang chủ có ba nhóm của FR-025.

Giới hạn: tổng đơn ứng tuyển chỉ đếm đơn của vị trí đang mở và danh sách theo vị trí dừng ở 8 dòng. `GET /api/job-positions` là endpoint công khai; máy chủ chỉ trả số đơn cho người có `recruitment.applications.view` (issue #859).
- **FR-023** (Implemented): Trang chủ thêm sáu ô đếm. Mỗi ô cần quyền xem của sổ tương ứng và đếm trên mọi dự án người dùng được xem. Các ô đếm yêu cầu vật tư đã trình chờ duyệt (`Submitted`), cảnh báo vật tư chưa xử lý (`Open`), hỏi giá đang đánh giá (`UnderEvaluation`), vi phạm HSE chờ khắc phục (`Confirmed`), RFI đang mở (`Open`, gồm cả phiếu còn chờ phân người trả lời) và hồ sơ QA/QC chờ chủ đầu tư (`PendingOwner`). Yêu cầu vật tư còn chờ Chỉ huy trưởng kiểm tra nằm ngoài số đếm. Khi bấm vào một ô, danh sách mở ra với cùng trạng thái. Khi đổi tab, bộ lọc trạng thái được xóa.
- **FR-023c** (Implemented, [#952](https://github.com/daonguyen1610/Nihome31042025/issues/952)): Trang chủ và Tổng quan phòng Thiết kế (`010-platform` FR-062) thêm hai ô đếm hồ sơ thiết kế người dùng được xem: Đang chạy (`Active`) và Tạm dừng (`OnHold`). Khi bấm vào một ô, danh sách hồ sơ mở ra với cùng trạng thái.
- **FR-023b** (Target; phần dự án chậm tiến độ kèm ngày chụp giao qua FR-027, #953): Các PR sau MUST thêm dự án chậm tiến độ so với baseline đã công bố (kèm ngày chụp) và dự án chậm chưa có kế hoạch khắc phục; hồ sơ thiết kế quá hạn; dự án có số dư dòng tiền âm trong năm; và từng dự án với % khối lượng, % tiến độ, sớm hay trễ so với hợp đồng (họp 12/12/2026). Công thức của các số này chốt trong plan của PR đó. Các PR này cũng thêm gói thầu sắp đến hạn nộp, thiết bị đến hạn bảo trì hoặc hiệu chuẩn, bản vẽ shop và mẫu vật liệu chờ trả lời, phát sinh (VO) đang xử lý; kiểm tra rằng khảo sát, hồ sơ QS và gia hạn tiến độ đều có trong Chờ tôi duyệt; và ghi rõ "hợp đồng tôi phụ trách" trên số thu quá hạn của người không có quyền xem mọi hợp đồng. RFI giao cho người xem trả lời và vi phạm HSE giao cho người xem khắc phục MUST vào khối Việc của tôi.
- **FR-024** (Target): PR sau FR-023b MUST thêm khiếu nại chưa phân công và quá hạn; phiếu nhân sự chờ duyệt và bị trả lại; điểm KPI của chính người xem trong tháng và chỉ số thiếu dữ liệu.

Ngoài phạm vi: doanh thu, lãi lỗ, tồn kho, hiệu quả nhà cung cấp, biểu đồ xu hướng và số đếm tổng bản ghi.

#### Tổng quan công việc và Việc của tôi (issue #953)

- **FR-025** (Implemented, #953): Tiêu đề trang chủ và mục menu tương ứng MUST cùng tên "Tổng quan công việc". Trang MUST có ba nhóm: Toàn công ty, Theo phòng ban, Của tôi. Mỗi lần hiện một nhóm, chọn bằng hàng tab. Nhóm mở đầu là Toàn công ty với người được xem nhóm đó, và là Của tôi với những người còn lại. Mỗi nhóm có bốn mục đo ở FR-026 đến FR-029.

| Nhóm | Quyền để thấy nhóm | Phạm vi dữ liệu |
|---|---|---|
| Toàn công ty | `operations.projects.view` và `operations.projects.view.all` | Mọi dự án |
| Theo phòng ban | `operations.projects.view` | Dự án người dùng được xem, lọc theo kế hoạch con |
| Của tôi | `operations.projects.view` hoặc `work.packages.view` | Dự án mà người dùng là PM, người tạo hoặc thành viên còn hiệu lực, và việc giao cho người dùng |

  - Mỗi mục đo cần thêm quyền của nguồn, ghi ở từng FR. Thiếu quyền thì mục đó không hiện, trình duyệt không gọi, máy chủ trả 403.
  - Máy chủ MUST NOT xét mã vai trò, phòng ban hay nhóm phòng ban của tài khoản để cho xem. Không thêm quyền mới.
  - Ở nhóm Theo phòng ban, phòng ban là nhãn của công việc, dùng làm bộ lọc. Bộ lọc mở đầu là "Tất cả phòng ban", không tự chọn phòng của tài khoản. Các lựa chọn là các kế hoạch con của `001-projects` FR-104: Thiết kế, Ban chỉ huy công trường và từng phòng sở hữu nhóm công việc.
  - Người không có `operations.projects.view.all` không thấy nhóm Toàn công ty. Họ xem dự án được phép ở nhóm Theo phòng ban và dự án của mình ở nhóm Của tôi.
  - Bốn mục đo là: dự án và hợp đồng đang chạy (FR-026), tiến độ (FR-027), khối lượng (FR-028), chi phí (FR-029). Ở nhóm Theo phòng ban, hai mục sau là dòng chữ giải thích, ai thấy nhóm đều đọc được.
  - Trong nhóm Của tôi, cả bốn vành cần `operations.projects.view`; khối lượng cần thêm `construction.qs.view`, chi phí cần thêm `finance.profit.view`. Dòng "Việc của tôi" cần `work.packages.view`. Người chỉ có `work.packages.view` thấy nhóm này với riêng dòng đó.
  - Nhóm Theo phòng ban không bao giờ tự mở. Nhóm đang chọn nằm trên địa chỉ trang; địa chỉ chỉ tới nhóm người dùng không được xem thì mở nhóm mở đầu.
  - Người có `dashboard.view` nhưng không xem được nhóm nào thì không thấy hàng tab và không thấy vành; các khối khác giữ nguyên. Khi cũng không có khối nào khác và không có hồ sơ chờ duyệt, trang hiện thông báo hướng dẫn của User Story 6, kịch bản 5.
  - Người xem được nhóm Của tôi nhưng chưa có dự án hay việc nào MUST thấy câu "Bạn chưa có dự án hoặc việc được giao". Trang không tự chuyển sang nhóm khác.
  - Các khối đang có của trang chủ:

| Khối hiện có | Quyết định |
|---|---|
| Chờ tôi duyệt, Việc của tôi | Giữ, ở trên cùng |
| Ba nhóm của FR-025 | Mới, ngay sau hai khối trên |
| Dự án (Đang chạy, Tạm dừng) | Bỏ khỏi trang chủ, giữ ở Tổng quan CRM |
| Thiết kế, Tài chính, Kinh doanh và phễu, Pháp lý, Cung ứng, Thi công, Nghiệm thu | Giữ nguyên, sau ba nhóm |
| Tuyển dụng, Hoạt động hệ thống, nút Dự án ở đầu trang | Giữ nguyên |

  - Góp ý: "MoM" trong các dòng Góp ý của FR-025 đến FR-033 là `docs/Nicon/MoMs/2026-12-30/Phan_hoi_web_Nicon_30-12-2026.md`, "ảnh" là ảnh ở dòng 3 của bảng Excel cùng thư mục, "Nguyên tắc X" là quy tắc phân quyền của hiến pháp. MoM dòng 23 đến 25; dòng 106 nêu xung đột với phạm vi theo phòng ban.
  - Tham chiếu: [Procore, Executive Dashboard](https://support.procore.com/products/online/user-guide/company-level/portfolio/tutorials/view-the-executive-dashboard-in-the-portfolio-tool) có biểu đồ tròn đếm dự án theo giai đoạn và theo phòng ban; phòng ban là thuộc tính của dự án. [Procore, Health Dashboard](https://v2.support.procore.com/product-manuals/portfolio-company/tutorials/view-the-health-dashboard-in-the-portfolio-tool): số tài chính người xem thấy tùy quyền ở công cụ Budget. [Procore, Permissions](https://v2.support.procore.com/faq-what-are-permissions-in-procore-and-how-do-they-work): mức None thì công cụ không hiện trong menu.
  - Kết luận: **giữ** tên và ba nhóm. **Điều chỉnh** nhóm 2: phòng ban là bộ lọc, ai có quyền đều lọc được phòng bất kỳ trong dự án mình xem được. **Từ chối** mở hay chặn dữ liệu theo phòng ban của tài khoản, vì trái Nguyên tắc X.

- **FR-026** (Implemented, #953): Mục này MUST là biểu đồ vành khuyên đếm bản ghi theo trạng thái. Giữa vành là số đang chạy.

| Nhóm | Nguồn và cách đếm | Quyền thêm |
|---|---|---|
| Toàn công ty | `OperationalProject` theo trạng thái Chuẩn bị, Đang chạy, Tạm dừng, Hoàn thành. Bỏ Đã hủy | Không |
| Theo phòng ban | Công việc của kế hoạch con trong dự án Đang chạy, chỉ đếm đầu việc không có đầu việc con, bỏ việc đã hủy, vô hiệu hoặc lưu trữ: Chưa bắt đầu, Đang làm, Quá hạn, Xong. Mỗi việc vào đúng một phần; việc chưa xong đã quá hạn vào Quá hạn. Số ở giữa vành là số việc chưa xong. Vành mang tên "Công việc trong dự án" vì đếm việc | Không |
| Của tôi | Như Toàn công ty, trong phạm vi dự án của tôi | Không |

  - Hợp đồng là một dòng số dưới vành, không trộn với dự án trong cùng vành. Số này là hợp đồng với chủ đầu tư (`Direction = Upstream`) có trạng thái Đang thực hiện (`InProgress`).
  - Ở nhóm Toàn công ty, dòng hợp đồng cần `crm.contracts.view` cùng `crm.contracts.view.all` hoặc `crm.contracts.view.upstream.all`. Ở nhóm Của tôi, dòng này cần `crm.contracts.view` và chỉ đếm hợp đồng người dùng phụ trách (`OwnerUserId`). Nhóm Theo phòng ban không có dòng hợp đồng, vì hợp đồng không gắn phòng ban.
  - Trang chủ bỏ hai ô đếm Dự án đang chạy và Tạm dừng của FR-022, vì vành này đã có cùng số. Tổng quan CRM vẫn giữ hai ô đó.
  - Góp ý: MoM dòng 24, mục 1.
  - Tham chiếu: Procore Executive Dashboard ở FR-025 (biểu đồ tròn đếm dự án theo giai đoạn). [Power BI, dashboard tips](https://learn.microsoft.com/en-us/power-bi/create-reports/service-dashboards-design-tips): biểu đồ tròn hợp để xem phần trên tổng khi có ít hơn tám loại.
  - Kết luận: **giữ**. Biểu đồ tròn hợp với mục này vì các phần cộng lại đúng bằng tổng và chỉ có bốn loại.

- **FR-027** (Implemented, #953): Mục này MUST là vành khuyên tổng 100%, giữa vành là % đã làm.

  Nguồn ở nhóm Toàn công ty và Của tôi:
  - Lấy `ProjectScheduleProgressSnapshot` mới nhất của từng dự án Đang chạy trong phạm vi (`001-projects` FR-066, FR-069). Chỉ nhận bản chụp của hôm nay hoặc hôm qua.
  - % đã làm là trung bình cộng `ActualPercent`; % kế hoạch là trung bình cộng `PlanPercent`. Mỗi dự án một phần như nhau.
  - Ví dụ: hai dự án đã làm 50% và 90% thì vành ghi 70%.

  Nguồn ở nhóm Theo phòng ban:
  - Với từng dự án Đang chạy, % đã làm của kế hoạch con tính đúng như `001-projects` FR-104 (b): chỉ công việc gắn vào hạng mục lá của bản tiến độ tổng đã phát hành. % kế hoạch tính trên cùng các hạng mục đó.
  - Vành lấy trung bình cộng giữa các dự án, mỗi dự án một phần. "Tất cả phòng ban" tính trên toàn bộ công việc gắn của dự án, theo FR-065 và FR-066.
  - Dự án có kế hoạch con chưa liên kết công việc nào được đếm vào "chưa liên kết". Dưới vành ghi số dự án trễ và "tính trên N trong M dự án"; nhóm này tính trực tiếp nên không ghi ngày chụp.

  Nhóm Của tôi có thêm một dòng "Việc của tôi": số việc trễ, đúng hạn và sớm theo FR-030. Dòng này MUST chỉ đếm việc đang mở có `Relation = Assigned`; việc tôi tạo cho người khác và việc tôi chỉ theo dõi không được đếm.

  Cách vẽ:
  - Phần xanh là đã làm.
  - Phần đỏ là trung bình cộng phần chậm của từng dự án, chia cho mọi dự án có số liệu. Dự án trễ (`001-projects` FR-066, `IsDelayed`) góp đúng phần chậm của nó; dự án sớm, đúng tiến độ hoặc chậm trong ngưỡng `SiteSettings.CmScheduleDelayThresholdPercent` góp 0. Dự án sớm MUST NOT bù cho dự án trễ. Khi không có dự án trễ, vành không có phần đỏ và ghi "Không có dự án trễ quá ngưỡng".
  - Phần xám là còn lại.
  - Ví dụ: dự án A kế hoạch 60%, đã làm 40%; dự án B kế hoạch 40%, đã làm 60%. Vành ghi xanh 50, đỏ 10, xám 40 và "1 dự án trễ".
  - Dưới vành ghi số dự án trễ (`IsDelayed`), "tính trên N trong M dự án" và ngày chụp cũ nhất. Dự án chưa có tiến độ phát hành, chưa có việc liên kết, hoặc bản chụp cũ hơn hôm qua được đếm vào "chưa có số liệu" kèm lý do (và ngày bản chụp cuối), không tính 0%. Ngày chụp và cách lấy từ bản chụp chỉ áp dụng cho nhóm Toàn công ty và Của tôi. Dự án đã phát hành và liên kết nhưng chưa có bản chụp nào được ghi "chưa chụp số liệu tiến độ". Số dự án của mỗi lý do hiện dưới vành.
  - Số ngày lệch so với hạn hợp đồng (`001-projects` FR-067) vẫn xem ở trang từng dự án. Mục này không cộng số ngày của nhiều dự án.
  - Góp ý: MoM dòng 24, mục 2 (xanh là đã làm, đỏ là chưa làm).
  - Tham chiếu: Procore Health Dashboard ở FR-025 hiện lịch của từng dự án kèm số ngày quá hạn, và không nêu một % gộp. [Primavera P6, Percent Complete](https://docs.oracle.com/cd/G18294_01/p6help/en/47228.htm): Schedule % Complete là phần đáng ra phải xong tại ngày dữ liệu, theo ngày của baseline.
  - Kết luận: **điều chỉnh**. Giữ biểu đồ tròn và màu xanh cho phần đã làm. Màu đỏ chỉ dành cho phần chậm, vì dự án mới bắt đầu đúng kế hoạch mà vành gần như đỏ hết thì báo sai. Dùng trung bình cộng theo tiền lệ chủ sở hữu đã chốt ở #593. Không lấy giá trị hợp đồng làm trọng số, vì làm vậy cần quyền xem tiền và quy đổi tiền tệ.

- **FR-028** (Implemented, #953): Mục này MUST là vành khuyên hai phần, đã làm và còn lại.
  - Quyền: `construction.qs.view`, cùng quyền xem dự án.
  - Nguồn ở nhóm Toàn công ty và Của tôi: % khối lượng của từng dự án Đang chạy đúng như `001-projects` FR-068 (`BoqComparisonService.QuantityAsync`), không tính công thức thứ hai.
  - Con số chung là trung bình cộng % của các dự án có số liệu. Dưới vành ghi "tính trên N trong M dự án", tách số dự án chưa có BOQ hợp đồng và số dự án chưa có đợt QS được duyệt.
  - "Kế hoạch" ở mục này là toàn bộ khối lượng theo hợp đồng. Kế hoạch từng tháng và độ lệch đã có ở So sánh BOQ (`006-procurement-boq` FR-060, FR-061); mỗi dòng dự án trong bảng số liệu có liên kết sang đó.
  - Mục này không tô đỏ, vì `006-procurement-boq` FR-060 ghi độ lệch khối lượng chỉ để xem.
  - **Nhóm Theo phòng ban: chưa có nguồn số liệu.** Đợt QS và dòng BOQ không ghi phòng ban. Mục này MUST hiện một dòng chữ "Khối lượng được ghi theo dự án, chưa ghi theo phòng ban", không vẽ vành và không hiện 0%.
  - Dự án đã có BOQ hợp đồng nhưng chưa có đợt QS nào được duyệt MUST NOT vào trung bình và MUST NOT tính 0%; dự án được đếm ở "chưa có đợt QS được duyệt" và có trong bảng số liệu với lý do đó. Dự án có đợt QS được duyệt nhưng không dòng nào tính được ghi "chưa có dòng khối lượng tính được". Số mã QS không có trong BOQ hiện dưới vành.
  - Góp ý: MoM dòng 24, mục 3.
  - Tham chiếu: tài liệu Procore đã đọc không có biểu đồ khối lượng gộp nhiều dự án. [FastCons, Sản lượng giao thầu](https://helpfastcons.fastwork.vn/huong-dan-chi-tiet/bao-cao-du-an/khoi-luong/san-luong-giao-thau): báo cáo so khối lượng kế hoạch với khối lượng đã làm, theo tháng và lũy kế.
  - Kết luận: **điều chỉnh**. Biểu đồ tròn hợp vì % đã kẹp ở 100. Giữ cho hai nhóm có nguồn, nói rõ chưa có nguồn ở nhóm phòng ban.

- **FR-029** (Implemented, #953): Mục này MUST là vành khuyên, giữa vành là tổng chi phí đã dùng chia tổng Dự chi hiện hành.
  - Quyền: nhóm Toàn công ty cần `finance.profit.view.all`. Nhóm Của tôi cần `finance.profit.view` và chỉ gồm dự án người dùng làm PM, cùng phạm vi `007-finance` FR-061.
  - Nguồn: `ProjectProfitService.CostAsync` của từng dự án Đang chạy. Tử số là `Totals.Actual`, mẫu số là `Totals.CurrentBudget` (`007-finance` FR-055, FR-059), VND trước VAT.
  - Chỉ cộng dự án có BOQ hợp đồng được duyệt và Dự chi lớn hơn 0; tử số và mẫu số lấy cùng một tập dự án. Số dự án bị loại và số dự án có mã BOQ chưa có đơn giá MUST hiện dưới vành. Ở nhóm Của tôi, chi phí chỉ tính dự án người xem làm quản lý dự án (`007-finance` FR-061), và dưới vành ghi rõ điều đó.
  - Ví dụ: đã dùng 4.2 tỷ trên Dự chi 6 tỷ thì vành ghi 70%.
  - Vượt 100%: vành đầy, tô đỏ, giữa vành ghi số thật (ví dụ 112%) và chữ "Vượt Dự chi 12%". MUST NOT kẹp số về 100.
  - API chi phí MUST trả chi phí đã dùng và Dự chi hiện hành của từng dự án (VND trước VAT) cùng hai số tổng, để bảng "Xem số liệu" tính lại được vành. API chỉ trả dự án trong phạm vi quyền chi phí của người gọi; người thiếu quyền nhận 403. API của ba mục đo còn lại MUST NOT trả số tiền. Mỗi dòng dự án có liên kết sang báo cáo chi phí của Tài chính.
  - **Nhóm Theo phòng ban: chưa có nguồn số liệu.** Chi phí ghi theo dự án, hợp đồng và mã hàng. Hiện một dòng chữ như FR-028.
  - Góp ý: MoM dòng 24, mục 4.
  - Tham chiếu: [Procore, Standard Budget Views](https://v2.support.procore.com/faq-what-are-procores-standard-budget-views): Job to Date Costs bằng chi phí trực tiếp cộng khối lượng thầu phụ đã nghiệm thu; Revised Budget bằng ngân sách gốc cộng thay đổi đã duyệt. Power BI dashboard tips ở FR-026: biểu đồ dạng đồng hồ hợp để xem hiện trạng so với một mục tiêu.
  - Kết luận: **điều chỉnh**. Biểu đồ tròn thuần không hợp vì chi phí có thể vượt 100%, nên thêm trạng thái vượt bằng chữ và số thật. Cộng tiền rồi mới chia, vì tiền cộng được giữa các dự án, còn % thì không.

- **FR-030** (Implemented, #953): Mỗi vành MUST có nút "Xem số liệu" mở hộp thoại ngay trên trang, liệt kê từng dự án (hoặc từng kế hoạch con) với số đã dùng để tính và lý do nếu chưa có số liệu. Số trên vành MUST tính lại được từ bảng này. Bấm một dòng thì mở dự án.
  - Mỗi vành tải bằng yêu cầu riêng và chỉ khi mở nhóm của nó. Một vành lỗi thì chỉ vành đó báo lỗi kèm nút thử lại.
  - Phân biệt: đang tải, lỗi, chưa có dự án trong phạm vi (vành Tiến độ, Khối lượng, Chi phí ghi "chưa có dự án đang chạy"), chưa có số liệu, có số. MUST NOT hiện 0% thay cho chưa có số liệu.
  - Mọi phần của vành có chữ và số trong chú giải; màu không phải dấu hiệu duy nhất. Ở 390 px các vành xếp một cột.
  - "Sớm" của một việc: việc chưa xong, chưa quá hạn, và % hoàn thành lớn hơn % kế hoạch hôm nay (`CmScheduleMath.Planned`, làm tròn một chữ số thập phân). "Trễ" là quá hạn như hiện nay. Các việc còn lại là đúng hạn. Ở nhóm Của tôi, số trễ và sớm mở đúng danh sách đó trong Việc của tôi; số đúng hạn chỉ hiển thị.
  - Chỉ việc chưa xong được xếp sớm, đúng hạn hoặc trễ.
  - Góp ý: MoM dòng 24 và 26.
  - Tham chiếu: [Power BI, Drillthrough](https://learn.microsoft.com/en-us/power-bi/create-reports/desktop-drillthrough) (từ một điểm trên biểu đồ mở trang chi tiết đã lọc, có nút quay lại). Power BI dashboard tips: để chi tiết ở báo cáo bên dưới, và dùng ít ô hơn cho màn hình nhỏ.
  - Kết luận: phần do chúng ta thêm, để người dùng kiểm được số trung bình.

- **FR-031** (Implemented, #953; thay phần tab của `001-projects` FR-015): Việc của tôi MUST có hai tab.
  - **Tổng quan**: phần Chờ tôi duyệt ở trên cùng, rồi danh sách việc liên quan đến tôi. Danh sách lọc được theo Tất cả, Trễ, Hôm nay, Sắp đến hạn, Sớm, Ưu tiên, cùng bộ lọc Liên quan và mức ưu tiên hiện có. Việc trễ đứng đầu. "Hôm nay" là việc chưa xong có hạn hôm nay; "Sắp đến hạn" dùng ngưỡng ADMIN cấu hình của `001-projects` FR-015; "Ưu tiên" là mức Cao và Khẩn cấp, hoặc việc thiết kế trên đường găng (`001-projects` FR-015); "Trễ" và "Sớm" theo FR-030.
  - **Tạo và quản lý công việc**: ba phần Kế hoạch của tôi, Giao việc, Báo cáo ngày.
    - Kế hoạch của tôi giữ danh sách theo ngày, tuần, tháng, năm và dạng Bảng đang có.
    - Giao việc hiện các việc đang mở tôi đã tạo cho người khác và nút "Giao việc cho người khác" mở Nhóm công việc. Nút chỉ hiện khi có `work.packages.manage` hoặc `work.packages.assign`. Người thiếu quyền thấy câu giải thích và hướng dẫn liên hệ quản trị viên. Người có `work.packages.view` MUST thấy liên kết "Xem nhóm công việc", kể cả khi không được giao việc.
    - Báo cáo ngày hiện nội dung trang báo cáo ngày hiện tại, gồm phần nhận xét cho người có quyền. Quy tắc của `001-projects` FR-018 không đổi.
  - Địa chỉ cũ MUST vẫn dùng được: `?tab=attention` và `?tab=approvals` mở Tổng quan; `?tab=plan` và `?tab=board` mở phần Kế hoạch; `/admin/daily-reports` chuyển sang phần Báo cáo ngày.
  - Góp ý: MoM dòng 26 và chữ ghi trên ảnh. Ảnh gạch cả bốn tab cũ.
  - Tham chiếu: [Procore, My Open Items](https://v2.support.procore.com/faq-what-is-my-open-items) (mọi việc được giao cho mình ở một danh sách, có cột cho biết Quá hạn, Đến hạn hôm nay, Còn bao nhiêu ngày). [Procore, quyền của Tasks](https://v2.support.procore.com/product-manuals/tasks-project/permissions) (tạo và giao việc là quyền riêng).
  - Kết luận: **giữ** hai mục. **Điều chỉnh** tab Chờ tôi duyệt: chuyển vào Tổng quan, không bỏ, vì mọi luồng duyệt đang dùng.

- **FR-032** (Implemented, #953): Người có `work.packages.progress` và thuộc một phòng ban MUST thêm được việc cho chính mình ở phần Kế hoạch của tôi, gồm tên việc, ngày bắt đầu, hạn, mức ưu tiên và ghi chú.
  - Điều kiện "thuộc một phòng ban" là ràng buộc dữ liệu: mọi nhóm công việc bắt buộc ghi một phòng. Ai được thêm việc do quyền `work.packages.progress` quyết định, không xét phòng nào. Người chưa thuộc phòng nào thấy câu giải thích và lời nhắc nhờ quản trị viên gán phòng.
  - Máy chủ MUST đặt người thực hiện là người gọi và bỏ qua mọi người thực hiện khác gửi lên. Ngày kết thúc không được trước ngày bắt đầu.
  - Việc này là công việc nội bộ (`WorkPackageKind.Internal`), nằm trong một nhóm công việc nội bộ riêng của người đó, do hệ thống tạo ở lần đầu. Việc không tính KPI định lượng (FR-017) và không cần người xác nhận, như việc nội bộ tự giao hiện nay. Khi người đó nghỉ việc, việc cá nhân còn mở được liệt kê và phải xong, hủy hoặc giao lại như việc khác; nhóm việc cá nhân chỉ được liệt kê trong danh sách bàn giao khi còn việc đang mở giao cho người khác (`010-platform` FR-050).
  - Người xem được việc theo quy tắc đang giao cho nhóm công việc không gắn dự án: đồng nghiệp cùng phòng xem được (quy tắc này giữ nguyên, FR-025 chỉ nói về trang tổng quan). Hộp thêm việc MUST nói rõ điều này.
  - Giao việc cho người khác vẫn cần `work.packages.assign`.
  - Tên việc 2 đến 300 ký tự, ghi chú tối đa 4,000 ký tự, ngày bắt đầu và hạn bắt buộc, mức ưu tiên mặc định Trung bình.
  - Người tạo MUST sửa được tên, ngày, mức ưu tiên và ghi chú, cập nhật %, đánh dấu xong và hủy việc cá nhân của mình với `work.packages.progress`, không cần `work.packages.assign` hay `work.packages.archive`. Phạm vi này chỉ gồm việc do chính người đó tạo, giao cho chính mình, trong nhóm riêng của mình; người thực hiện MUST NOT đổi được qua đường này. Hủy giữ bản ghi và lịch sử; xóa vĩnh viễn vẫn cần `work.packages.purge`.
  - Mỗi người có một nhóm riêng cho mỗi phòng. Khi đổi phòng, việc mới vào nhóm riêng của phòng mới; việc cũ ở lại nhóm cũ và người tạo vẫn sửa, làm xong hoặc hủy được. Người không còn thuộc phòng nào không thêm được việc mới nhưng vẫn xử lý được việc cũ.
  - Máy chủ MUST chặn đóng hoặc hủy nhóm riêng khi còn việc chưa xong và nêu số việc đó. Khi nhóm riêng đã đóng hoặc hủy, việc trong nhóm chỉ xem được, và lần thêm việc kế tiếp MUST tạo nhóm riêng mới.
  - Vai trò HCNS MUST được cấp mặc định một lần quyền `work.packages.progress` để tự lập việc cho mình; ADMIN thu hồi thì khởi động lại không cấp lại. Ban giám đốc không được cấp mặc định, ADMIN gán phòng ban và cấp quyền này khi cần. Vai trò nào được cấp là giá trị ban đầu, ADMIN đổi trong ma trận quyền. Lý do: tham chiếu khuyến nghị mọi người dùng tự tạo được việc ([Procore, quyền Tasks](https://v2.support.procore.com/product-manuals/tasks-project/permissions), [Procore, cách dùng Tasks](https://v2.support.procore.com/product-manuals/tasks-project/tutorials/best-practices-for-using-the-tasks-tool), [Odoo 19, To-do](https://www.odoo.com/documentation/19.0/applications/productivity/to_do.html)); Ban giám đốc chưa có phòng ban mặc định và giữ quyền xem toàn bộ.
  - Góp ý: MoM dòng 26 ("lập kế hoạch cho mình"). Hiện chỉ người có `work.packages.manage` và `work.packages.assign` tạo được việc nội bộ, nên kiến trúc sư, kỹ sư, thủ kho và QS theo quyền mặc định chưa tự lập được.
  - Tham chiếu: Procore, quyền của Tasks ở FR-031 (tạo việc cần quyền Create Tasks). [Odoo 19, To-do](https://www.odoo.com/documentation/19.0/applications/productivity/to_do.html) (việc cá nhân tách khỏi dự án, chuyển thành việc dự án được).
  - Kết luận: **giữ**, theo cách của Odoo: việc cá nhân tách khỏi việc dự án. Khác Procore ở chỗ không đòi quyền tạo riêng, vì việc chỉ giao cho chính mình.

- **FR-033** (Implemented, #953): Nhóm menu Việc của tôi MUST chỉ còn Tổng quan công việc, Thông báo, Việc của tôi, Phiếu nhân sự.

| Mục | Kết luận | Chỗ mở sau khi đổi |
|---|---|---|
| Báo cáo ngày | Giữ góp ý, bỏ mục menu | Việc của tôi, phần Báo cáo ngày |
| Nhóm công việc | Giữ góp ý, bỏ mục menu | Việc của tôi, phần Giao việc; ô Tìm trang; liên kết từ Dự án, Cơ hội, thông báo và email |
| Phiếu khiếu nại | Điều chỉnh: chuyển chỗ, không gỡ | Nhóm CRM, sau Sổ hợp đồng; ô Tìm trang |
| Nút Ủy quyền duyệt | Điều chỉnh: bỏ nút ở đầu trang | Liên kết "Vắng mặt? Ủy quyền duyệt" trong phần Chờ tôi duyệt, hiện cả khi không có hồ sơ chờ |
| Nút Viết báo cáo ngày | Giữ góp ý, bỏ nút | Phần Báo cáo ngày |

  - Không xóa trang, dữ liệu, API hay quyền nào. Người có quyền vẫn mở được địa chỉ cũ.
  - Phiếu khiếu nại giữ lại vì là luồng đã giao: có hạn xử lý, ủy quyền và điều kiện đóng dự án (`001-projects` FR-035 đến FR-039, FR-095, FR-096).
  - Ủy quyền duyệt giữ lại vì Nguyên tắc X cho người được ủy quyền quyết định thay. Không còn lối vào thì hồ sơ sẽ kẹt khi người duyệt vắng.
  - Người đang mở được một địa chỉ cũ MUST vẫn mở được nội dung đó bằng cùng quyền; không đổi quyền của trang hay API nào. Báo cáo ngày cần `work.packages.view`, trùng quyền của Việc của tôi. Ủy quyền duyệt giữ địa chỉ `/admin/approval-delegations`.
  - Phiếu khiếu nại giữ điều kiện hiện có (ít nhất một trong năm quyền khiếu nại) và MUST NOT đòi thêm quyền `crm.*`. Người không có quyền CRM nào thấy nhóm CRM với riêng mục này, theo `010-platform` FR-061.
  - Góp ý: MoM dòng 27 và ảnh.
  - Tham chiếu: Procore, Permissions ở FR-025 (menu theo quyền ở từng công cụ). Không tìm thấy trang Procore nào nói về chỗ đặt ủy quyền hoặc khiếu nại trong menu; phần này dựa trên luồng đã giao của Nihome.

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
- **SC-007**: Mỗi số trên biểu đồ của Tổng quan công việc tính lại được từ bảng "Xem số liệu" của chính biểu đồ đó.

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
