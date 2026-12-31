# Phản hồi của NICON về web, ngày 30/12/2026

Nguồn: bảng "Điều chỉnh web NICON v2" do đại diện NICON gửi trong nhóm trao đổi ngày 30/12/2026, gồm 19 ảnh chụp màn hình có ghi chú và hai file mẫu (kế hoạch đấu thầu, phiếu yêu cầu vật tư). NICON đề nghị họp trực tiếp sau khi đội phát triển xem xong.

File đính kèm:

- [ĐIỀU_CHỈNH_WEB_NICON V2.xlsx](%C4%90I%E1%BB%80U_CH%E1%BB%88NH_WEB_NICON%20V2.xlsx): bảng góp ý kèm ảnh chụp, đã căn lại cột, dòng và ảnh cho dễ đọc; chữ, ảnh và vị trí ô giữ nguyên, thêm số thứ tự. Bản gốc ở commit `00297d792`.
- [Mau_ke_hoach_dau_thau.xlsx](Mau_ke_hoach_dau_thau.xlsx): mẫu kế hoạch đấu thầu.
- [Mau_phieu_yeu_cau_vat_tu.xlsx](Mau_phieu_yeu_cau_vat_tu.xlsx): mẫu phiếu yêu cầu vật tư.

Tài liệu này là góp ý, chưa phải quy tắc (hiến chương, nguyên tắc I). Mỗi quy tắc được chốt theo mục Delegated business decisions trong `CLAUDE.md` trước khi làm. Số dòng dạng B3, B29 là ô trong bảng gốc.

Đội dự án đề nghị ưu tiên hai phần đã bàn ở cuộc họp trước: tiến độ dự án tổng cùng tiến độ con của các phòng ban, và BOQ dự án.

## Cấu trúc chung

- Mỗi phòng ban mở ra là mục Tổng quan. Người được phân quyền và có công việc liên quan mới xem được chi tiết (B4, B23).
- Ai được phân công dự án nào mới thấy dự án đó (B17).
- Thứ tự nhập chung cho mọi biểu mẫu: tên khách hàng (bắt buộc), rồi dự án (không bắt buộc) (B7).

## Bảng điều khiển và Việc của tôi (B3)

- Đổi tên "Tổng quan hệ thống NICON" thành "Tổng quan công việc".
- Ba nhóm, mỗi nhóm bốn biểu đồ tròn: Dự án và hợp đồng đang chạy; Tiến độ thực tế so với hợp đồng (xanh là đã làm, đỏ là chưa làm); Khối lượng đã làm so với kế hoạch; Chi phí đã làm so với kế hoạch.
- Nhóm 1: toàn công ty. Nhóm 2: việc của phòng ban. Nhóm 3: việc của tôi.
- Việc của tôi có hai mục: Tổng quan (việc liên quan đến tôi, việc nào sớm, việc nào trễ) và Tạo và quản lý công việc (lập kế hoạch cho mình, giao việc cho người khác, báo cáo ngày).
- Bỏ các mục menu Báo cáo ngày, Nhóm công việc, Phiếu khiếu nại, và các nút Ủy quyền duyệt, Viết báo cáo ngày trên trang Việc của tôi. Ảnh chụp còn gạch bốn tab Cần chú ý, Chờ tôi duyệt, Kế hoạch và Bảng.

## CRM

- Menu: bỏ Quản lý Lead, Cơ hội, Mẫu báo giá; đưa Dự án xuống dưới Đấu thầu; đổi "Sổ hợp đồng" thành "Hợp đồng" (B5).
- Khách hàng chia nhóm: không có cơ hội; có cơ hội; đã làm việc và có báo giá; đã ký hợp đồng; hoàn thành dự án (B6).
- Khảo sát: thêm tên khách hàng và dự án (B8).
- Hợp đồng: mọi hồ sơ của hợp đồng tải lên tại đây, không theo mẫu chung. Tiến trình: đang thương thảo, đang thực hiện, hoàn thành và bảo hành, thanh lý (B11).
- Hồ sơ năng lực: không giới hạn tệp tải lên. Ảnh cho thấy tệp 30.3 MB bị chặn ở giới hạn 20 MB (B12).

### Báo giá (B9)

- Bỏ tab "Khách đã duyệt" và mọi mục về khách hàng duyệt: báo giá chỉ duyệt nội bộ.
- Nút "Báo giá mới" đổi thành "Update báo giá". Nhân viên tự tải file báo giá lên, không theo mẫu chung.
- Trường nhập: khách hàng chọn từ Quản lý khách hàng; dự án chọn từ danh sách, tự nhập hoặc để trống.
- Không bắt buộc bước yêu cầu Cung ứng gửi giá.
- Bấm Gửi thì hệ thống tự chuyển duyệt: người tạo, Trưởng phòng Kinh doanh, Giám đốc; không phải chọn người duyệt.

### Đấu thầu (B10)

- Chỉ cần khách hàng và tên gói thầu là chuyển bước được.
- Thứ tự trường: tên khách hàng (thay nhãn "Chủ đầu tư"), dự án (không bắt buộc, bỏ chữ "dùng chung"), tên gói thầu.
- Ngày nhận HSMT không bắt buộc.
- Bỏ: mã tham chiếu HSMT, nguồn nhận HSMT, URL cổng đấu thầu, nhắc trước hạn. Khung đỏ trong ảnh còn bao cả người phụ trách, người tiếp nhận HSMT và nguồn thông tin, cần hỏi lại có bỏ ba trường này không.
- Sau khi tạo gói thầu: tự nhập kế hoạch đấu thầu, theo dõi tiến trình, gán người làm, tải hồ sơ vào từng mục và tải về xem. Mẫu kế hoạch có các cột công việc, trạng thái, phụ trách, hạn, ghi chú, chia ba phần: tiếp nhận và làm rõ HSMT; chuẩn bị hồ sơ kỹ thuật và tài chính; tổng hợp, kiểm tra, nộp thầu.

## Thiết kế

- Bỏ tab "Chờ tôi duyệt"; đổi "Hoàn thành" thành "Bản vẽ hoàn công"; bỏ mục ý kiến (B13).
- Ý tưởng, cơ sở, chi tiết: tải phương án lên và theo dõi tình trạng hồ sơ.
- Tạo hồ sơ theo thứ tự: khách hàng, tên dự án (chọn từ danh sách Kinh doanh đã tạo), hợp đồng, chủ nhiệm, chủ trì, và nhiều người trực tiếp thực hiện. Bỏ ô "Dự án" riêng (B14).
- Tổng quan dự án gồm: kế hoạch thiết kế do chủ trì lập; tiến trình chung và phần trăm hoàn thành lấy từ kế hoạch đó; khách hàng; Việc của tôi (đổi từ "Việc tiếp theo"), mỗi người chỉ thấy việc của mình, có nhãn chưa làm, đang làm, đã xong và hạn (B15).
- Thêm tab "Lập kế hoạch công việc" cạnh Tổng quan: chủ trì nhập đầu mục, tiến độ, người được giao, hạn hoàn thành, công tác liên quan.
- Bỏ Trình duyệt, ý kiến khách hàng và phản hồi. Bấm Hoàn thành và đã tải hồ sơ thì mới sang bước sau. Ô tải hồ sơ tự điền tên tệp (B16).

## Cung ứng

- Bỏ mục menu RFQ và so sánh giá; đổi "Kiểm soát cung ứng" thành "Quản lý cung ứng", có Tổng quan mọi dự án, Việc của tôi và Kế hoạch cung ứng như phòng Thiết kế (B17).
- Đổi "Phiên bản BOQ" thành "Dự chi", liên kết với Khối lượng và Chi phí của phòng CM. Yêu cầu vật tư lấy từ Ban chỉ huy và phòng CM. Bỏ các tab máy và nhân công đã duyệt, cảnh báo vật tư, hồ sơ IFC nhập.
- Trang của từng dự án: Tổng quan; Kiểm soát nguồn lực (lọc theo từng đối tượng trong bảng Dự chi, khối lượng đã mua so với Dự chi của CM, tỷ lệ phần trăm); Dự chi; Yêu cầu vật tư (B18).
- Đổi "Thực hiện mua hàng" thành "Mua hàng"; gộp Nhà cung cấp, thầu phụ và Máy móc thiết bị thành tab "Quản lý nguồn lực" (B19).
- Trong Mua hàng: giữ RFQ và so sánh giá, tải tệp báo giá vào để so sánh; có mục tạo hợp đồng với nhà cung cấp (B20).

## Ban chỉ huy công trường

- Menu năm mục: Vận hành công trường; Tiến độ (tiến độ, gia hạn); Khối lượng và Chi phí (phát sinh, QS công trường); Chất lượng (QA/QC, trình duyệt mẫu vật tư, shop drawing); An toàn (B21).
- Mỗi mục có Tổng quan và Chi tiết, Chi tiết gồm Kế hoạch công việc và Kiểm soát.
- Tab của Vận hành công trường theo thứ tự: Tổ chức công trường (sơ đồ tổ chức, danh bạ dự án); Kế hoạch công việc (Chỉ huy trưởng lập, người không có trách nhiệm chỉ xem); Nhật ký và Báo cáo (ngày, tuần, tháng); Đề xuất nguồn lực; Đề nghị thanh toán.
- Nhật ký: tải ảnh lên thì AI ước tính phần trăm tiến độ đã làm.
- Đề xuất nguồn lực: Tổng quan mọi dự án; thêm loại đề xuất mẫu vật tư; nhập thời gian cần để Cung ứng theo dõi; vật tư, nhân công, thiết bị theo đúng kế hoạch (B22). Mẫu phiếu yêu cầu vật tư có: công trình, ngày, số phiếu; tên vật tư theo mã và quy cách đã duyệt, nhãn hiệu, đơn vị; khối lượng dự toán, đã cấp, yêu cầu đợt này; ngày cấp, hạng mục hoặc vị trí thi công, ghi chú; ô ký của người đề nghị, Trưởng bộ phận, Kế toán trưởng, Tổng Giám đốc.

## Phòng CM

- Tiến độ: Tổng quan và chi tiết từng dự án. Kế hoạch tiến độ tự tạo được; "Tiến độ Gantt" đổi thành "Kiểm soát tiến độ", chỉ theo dõi; bỏ tab Nhật ký công trường (B23).
- Khối lượng và Chi phí có ba tab: Dự chi của dự án (theo mẫu của hệ thống, tạo khi chốt hợp đồng và có BOQ final, là cơ sở liên kết với Tài chính và Cung ứng); Đề xuất nguồn lực; Kiểm soát khối lượng và chi phí (lập dự toán báo giá cho chủ đầu tư, kiểm tra dự toán của thầu phụ, đánh dấu hạng mục vượt hoặc đúng kế hoạch) (B24).
- Đổi "Chất lượng" thành "Kiểm soát Chất lượng (QA-QC)", có Tổng quan và Chi tiết. Hồ sơ QA/QC chia năm nhóm: thiết kế và shop drawing; vật liệu (biên bản trình mẫu, catalog); biện pháp thi công; thí nghiệm mẫu; biên bản nghiệm thu từng lần và toàn dự án. Đổi "Danh mục lỗi (Punchlist)" thành "Danh mục lỗi và Bảo hành", tạo được phiếu yêu cầu bảo hành. Đổi "Nghiệm thu từng phần" thành "Nghiệm thu công việc". Bỏ tab Bàn giao dự án (B25).
- An toàn: Tổng quan mọi dự án của công ty; Chi tiết gồm Kế hoạch an toàn và Kiểm soát an toàn (B26).
- Hợp đồng đầu vào với chủ đầu tư do Kinh doanh tạo ở CRM, phòng CM chỉ xem. Hợp đồng đầu ra với thầu phụ, nhà cung cấp do phòng CM tạo, rồi chuyển cùng lúc cho Tài chính kế toán, Cung ứng và Giám đốc xem xét (B27).

## Pháp lý (B28)

- Ba tab: Giấy phép xây dựng (tổng quan dự án cần xin và chi tiết từng dự án); Giấy phép thi công (tương tự); Pháp lý NICON.

## Tài chính kế toán (B29 đến C32)

- Đổi "Tài chính" thành "Tài chính kế toán"; bốn tab: Quản lý hợp đồng, Quản lý thu chi, Quản lý thuế, Quản lý tài chính ngân hàng.
- Hợp đồng lấy từ CRM, CM, Cung ứng; ở đây chỉ quản lý. Chia quyền nhỏ để cấp quyền xem từng mục.
- Tổng quan: số hợp đồng đầu vào và đầu ra, giá trị đã ký, đã thực hiện, phải thu, phải trả; báo cáo thu chi tổng hợp lấy từ tab thu chi.
- Thu chi: liên kết Dự chi của phòng CM; tạo phiếu thu chi cho từng hợp đồng.
- Thuế: tạo và theo dõi công việc.
- Ngân hàng: hợp đồng vay, mỗi hợp đồng có nhiều khế ước; theo dõi tiến độ từng hợp đồng và từng khế ước.

## Điểm phải chốt trước khi làm

Các góp ý dưới đây trái với hiến chương hoặc quyết định đang ghi trong spec, nên phải chốt trước:

1. Gửi báo giá không chọn người duyệt (B9). Nguyên tắc X yêu cầu người gửi chọn người duyệt trong danh sách, không chọn sẵn cho ai.
2. Dự án không bắt buộc ở báo giá và đấu thầu (B7, B9, B10). `OperationalProject` đang là gốc nghiệp vụ.
3. Bỏ Lead, Cơ hội, Mẫu báo giá, duyệt của khách hàng (B5, B9) và trình duyệt thiết kế (B16). Đây là luồng đã giao; cần quyết định với dữ liệu đang có, ẩn hay gỡ.
4. Nhóm "việc của phòng ban" và phạm vi theo phòng ban (B3, B4). Nguyên tắc X: quyền đi theo phân quyền và phân công, không theo phòng ban.
5. "Không giới hạn" tệp tải lên (B12). Cần giữ một trần kỹ thuật và để ADMIN cấu hình giới hạn.
6. AI ước tính tiến độ từ ảnh (B21). Cần chọn dịch vụ, chi phí, việc ảnh công trường rời hệ thống, và ai xác nhận con số.
7. Menu Ban chỉ huy không nhắc tới Yêu cầu thông tin (RFI) (B21). Cần biết RFI nằm ở mục nào.
8. Bỏ Bàn giao dự án và Hồ sơ IFC nhập (B17, B25). Hai phần này đang là điều kiện của các bước khác.

## Issue theo dõi

- #950 tiến độ tổng, tiến độ con, kế hoạch công việc (ưu tiên khẩn).
- #951 Dự chi từ BOQ chốt (ưu tiên khẩn).
- #952 khung menu chung và phạm vi xem.
- #953 Tổng quan công việc, Việc của tôi.
- #954 CRM. #955 báo giá và đấu thầu.
- #956 thiết kế. #957 cung ứng.
- #958 Ban chỉ huy công trường. #959 phòng CM.
- #960 pháp lý. #961 tài chính kế toán.
