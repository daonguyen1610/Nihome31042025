# Bảng thuật ngữ Nihome

Bảng này ghi cách Nihome gọi từng khái niệm nghiệp vụ. Khi đặt tên issue, test, spec hay đề xuất refactor, dùng đúng từ ở đây và không đổi sang từ đồng nghĩa. Nguồn: constitution (`.specify/memory/constitution.md`), `docs/user_guide.md` và các module spec `specs/001-*` đến `specs/010-*`. Khi nguồn đổi, sửa bảng cùng PR.

## Dự án và vòng đời

- **Dự án (`OperationalProject`)**: gốc nghiệp vụ của hệ thống. HSE, Procurement, Finance và tài liệu dự án gắn với `OperationalProjectId`. Thi công, nhật ký, punchlist, nghiệm thu, hoàn công, bàn giao và giấy phép vẫn dùng `DesignProjectId`. Không xây thêm đối tượng liên module mới trên `DesignProjectId`.
- **Trạng thái dự án**: `Planning`, `Active`, `OnHold`, `Completed`, `Cancelled`. Dự án `Completed` mở lại được với lý do; `Cancelled` không mở lại.
- **Cổng (gate)**: bước kiểm tra phải qua mới được sang giai đoạn sau. Dự án có bảy cổng, ví dụ cổng 1 đi tiếp hoặc dừng, cổng 4 đủ điều kiện thi công, cổng 6 bàn giao và quyết toán, cổng 7 đóng dự án. Máy chủ kiểm cổng và lưu bằng chứng cùng người thực hiện. Hiện cổng 6 và 7 đã giao; các cổng còn lại là `Target` (`specs/001-projects`).
- **Baseline**: phiên bản kế hoạch đã công bố. Sửa thì tạo phiên bản mới, không ghi đè, và giữ lịch sử.
- **Ngân sách cơ sở (Budget Baseline)**: ngân sách đã khóa của dự án. Đổi ngân sách hoặc phạm vi cần VO được duyệt.
- **WBS, Gantt, S-Curve**: cây công việc phân cấp, tiến độ và đường tiến độ kế hoạch. Giữ nguyên cấu trúc phân cấp, thời lượng, ngày bắt đầu và kết thúc, công việc đi trước, mốc và lịch; không biến tiến độ thành danh sách việc.

## Vai trò

- **PM**: Quản lý dự án của dự án.
- **BGĐ**: Ban giám đốc.
- **Phòng CM**: phòng quản lý thi công ở văn phòng. Quản lý danh mục dự án, kiểm soát chéo và duyệt độc lập cấp hai.
- **BCH**: Ban chỉ huy công trường tại hiện trường. Mỗi dự án có BCH riêng; một người có thể tham gia nhiều dự án. BCH lập bằng chứng hiện trường; Phòng CM làm việc trên chính hồ sơ BCH lập.
- **CHT**: Chỉ huy trưởng, kiểm tra hồ sơ ở bước đầu trong BCH.
- **KS**: kỹ sư, ví dụ KS QA/QC lập hồ sơ QA/QC.
- **CĐT**: chủ đầu tư. **TVGS**: tư vấn giám sát.
- **ADMIN**: người cấu hình giá trị nghiệp vụ, vai trò và bước duyệt. **SUPER_ADMIN** và ADMIN không bị gỡ khỏi hệ thống hay bị tước quyền.

## Phân quyền và duyệt

- **Quyền (permission)**: mã quyền trong ma trận vai trò. Mọi màn hình và hành động được cấp bằng quyền. _Tránh_: kiểm tra tên vai trò, mã vai trò hay phòng ban.
- **Bước duyệt (Cấu hình, Luồng duyệt)**: ngoại lệ duy nhất của quy tắc trên. ADMIN chọn các vai trò và nhóm vai trò được duyệt. Người gửi chọn một người đủ điều kiện, và chỉ người đó hoặc người ủy quyền đang hoạt động quyết định. Người gửi và tác giả hồ sơ không bao giờ được chọn.
- **Hạn mức A**: ngưỡng của MR. Trong ngưỡng thì PM duyệt, vượt thì BGĐ duyệt.
- **Hạn mức B**: ngưỡng giá trị VO. Trong ngưỡng thì PM duyệt, vượt thì chỉ người có quyền duyệt vượt hạn mức.

## Thi công và nghiệm thu

- **MR**: yêu cầu vật tư. Yêu cầu nguồn lực kiểu vật tư dùng lại luồng MR và BOQ.
- **VO**: phát sinh. Nguyên nhân (chủ đầu tư đổi, sai sót thiết kế, sai sót BOQ dự thầu, hiện trường) quyết định KPI của người gây ra; việc ghi nguyên nhân vào VO còn là `Target` (`specs/007-finance`).
- **IFC**: bản vẽ phát hành chính thức cho thi công (Issued For Construction). Chỉ bản IFC đã phát hành mới hiện là chỉ dẫn thi công.
- **Hồ sơ QA/QC**: đi qua sáu trạng thái: Nháp, Chờ CHT kiểm tra, Chờ Phòng CM, Đạt nội bộ, Chờ CĐT, CĐT đã nghiệm thu. Nghiệm thu nội bộ xong mới mời CĐT.
- **Bản ghi riêng**: QA/QC, HSE, Punchlist, nhật ký công trường, Upstream QS và Downstream QS là các bản ghi khác nhau, mỗi loại có vòng đời, người chịu trách nhiệm và bằng chứng riêng.
- **Đầu ra (Upstream)**: hợp đồng, nghiệm thu và phải thu với chủ đầu tư hoặc khách hàng. Upstream QS gắn với hợp đồng CĐT và mốc phải thu.
- **Đầu vào (Downstream)**: hợp đồng, nghiệm thu và phải trả với nhà cung cấp, thầu phụ, tổ đội. Downstream QS gắn với hợp đồng thầu phụ và hồ sơ phải trả. _Tránh_: gộp hai chiều hoặc suy ra chiều từ dấu của số tiền.
- **Sẵn sàng thi công (`ReadyToStart`)** và **Đang thi công (`InConstruction`)**: chỉ đặt sau khi máy chủ kiểm đủ điều kiện (IFC đã phát hành, giấy phép hợp lệ, baseline tiến độ, kế hoạch BCH và nguồn lực, ngân sách cơ sở đã khóa).

## BOQ

- **Năm loại BOQ**: Quote BOQ sơ bộ, Tender Estimate, design quantity takeoff, Execution BOQ đã duyệt và Final BOQ. Chỉ Execution BOQ đã duyệt áp dụng mới ràng buộc MR và kho. _Tránh_: nâng một file thành loại khác theo tên module, tên file hay tên sheet.
- **Hạn mức BOQ (mức trần)**: đơn giá và khối lượng cộng dồn của hợp đồng mua vào so với BOQ hợp đồng. ADMIN chọn cảnh báo hoặc chặn.

## Tài liệu và Drive

- **Thư mục Drive**: theo cây PRD v2 mục 7, mỗi thư mục một `ProjectDocumentCategory`. Ví dụ `Survey` nằm dưới `01_CoHoi_BaoGia`, hồ sơ chất lượng đồng bộ về `04_Thi_cong_Nghiem_thu`. Cơ sở dữ liệu là nguồn đúng về siêu dữ liệu, trạng thái, quyền, phiên bản và lịch sử.
- **Bằng chứng khách hàng (`docs/Nicon/`)**: tài liệu gốc của NICON. `MoMs/<ngày>/` là biên bản họp và tài liệu góp ý theo ngày, chỉ là gợi ý. Một điểm trong đó chỉ thành quy tắc khi quyết định đã đối chiếu nguồn bên ngoài xác nhận.

## Trạng thái giao hàng

- **`Implemented`**: lưu trữ, phân quyền API, giao diện và test đều khớp.
- **`Partial`**: ghi rõ phần đã giao và phần còn thiếu.
- **`Target`**: chưa tuyên bố đã giao.
- **`Open decision`**: ghi rõ ai quyết và quyết điều gì.
- **`[NEEDS CLARIFICATION]`**: điểm mơ hồ có thể đổi hành vi hoặc dữ liệu; chốt theo quyết định ủy quyền (hiến pháp, Principle I), không tự đoán.

## Tài liệu spec

- **Module spec**: spec sống của từng module (`specs/001-*` đến `specs/010-*`), mô tả hành vi đã giao. Đọc trước khi sửa module.
- **Thư mục tính năng**: `specs/<NNN>-*` không phải module spec, chỉ tồn tại đến khi PR giao tính năng được merge, rồi gộp vào module spec và bị xóa.
