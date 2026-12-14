# Tóm tắt cuộc họp dự án Nicon

**Ngày họp:** 12/12/2026

**Người tham dự:** Trần Anh Dũng (bên phát triển, người demo), anh Võ Trí Nguyên, Huỳnh Anh, Kiều Lê, Trinh, chị Yến (phía Nicon), và Nam.

## 1. Những gì đã demo và thay đổi so với lần trước

1. **Cơ hội / Dự án:** Đã áp dụng dần góp ý từ 3 file anh Nguyên gửi. Trước khi gửi duyệt, hệ thống kiểm tra đủ điều kiện và báo phần còn thiếu, ví dụ chưa có địa chỉ công trình hoặc chưa có phiếu khảo sát.
2. **Phiếu khảo sát:** Chọn người đi cùng từ danh sách khoảng 41 user. File được đẩy lên Google Drive, có chụp ảnh và lấy tọa độ GPS. Điều kiện khảo sát nhập tay được hoặc nhập bằng Excel. Hiện vẫn còn lỗi: chức năng chụp ảnh chưa ổn, một nút bấm bị lỗi, và phần nhập Excel cần rõ hơn và chuyển sang tiếng Việt.
3. **Báo giá đầu vào (BOQ):**
   - Trước đây file phải đúng mẫu mới upload được. Giờ đã cho xóa dòng, cột hoặc sheet mà vẫn tự đọc được dữ liệu, nhưng chưa cho thêm dòng hay cột.
   - Có thể upload BOQ theo mẫu khác, nhưng hệ thống không tự đọc chi tiết, người dùng phải nhập tổng giá trị bằng tay.
   - Huỳnh Anh lưu ý: báo giá thực tế thường phát sinh thêm hạng mục, nên cần cho upload tự do hơn.
4. **Email duyệt:** Mỗi bước duyệt đều gửi email. Mẫu email chỉnh được trong mục Cấu hình → Email, hiện đang dùng một template HTML chung.
5. **Luồng báo giá:** Cung ứng duyệt báo giá đầu vào → Kinh doanh lập báo giá đầu ra → duyệt nội bộ (Trưởng phòng Kinh doanh, rồi Ban Giám đốc) → Tài chính rà soát → tạo hợp đồng.
6. **Hợp đồng:** Khoảng 7 bước, bắt đầu từ bản nháp. Có review nội bộ (chị Oanh) và review pháp lý (chị Mai), có lịch phải thu, và liên kết với báo giá, cơ hội và hồ sơ thiết kế. Phần pháp lý chưa xong.
7. **Đấu thầu và Hồ sơ thiết kế:** Đấu thầu chưa hoàn thiện. Thiết kế đi qua 4 bước: Ý tưởng → Cơ sở → Chi tiết → Phát hành AFC.

## 2. Các thay đổi và quyết định quan trọng

1. **Rút gọn luồng duyệt của báo giá và hợp đồng.** Anh Nguyên thấy hiện tại quá nhiều bước, làm chậm việc chào giá cho khách. Nguyên tắc là vẫn chặt chẽ nhưng càng gọn càng tốt. Anh Nguyên sẽ xem lại toàn bộ và ghi chú những bước cần cắt vào file Excel.
2. **Giấy phép / pháp lý không bắt buộc trong hợp đồng.** Phần này chỉ là một thành phần hồ sơ, sẽ thành tùy chọn. Giấy phép chỉ bắt buộc khi khởi công.
3. **BOQ hợp đồng là trọng tâm (anh Nguyên nhấn mạnh nhất):**
   - BOQ của hợp đồng đã ký, không phải BOQ ở giai đoạn báo giá, là căn cứ xuyên suốt cả dự án. Nó dùng để kiểm soát 3 chỉ tiêu: khối lượng, chi phí và tiến độ.
   - Mọi số liệu đều phải liên kết sang các module khác, không chỉ số tổng: khối lượng, đơn giá từng công việc, tổng theo hạng mục. Ví dụ: Cung ứng, CM và Tài chính duyệt hợp đồng thầu phụ thì so với đơn giá và khối lượng trong BOQ (đây là mức trần). Tiến độ được tính theo % khối lượng đã làm (1.000 m³ bê tông, đã đổ 500 m³ thì đạt 50%).
   - Phải xử lý được trường hợp BOQ theo mẫu của chủ đầu tư.
   - Đội phát triển thừa nhận phần này khó và chưa làm. Chị Kiều Lê sẽ gửi mẫu BOQ/dự chi có các cột hạng mục, khối lượng, đơn giá, tổng, dự chi và khối lượng thực tế để IT dựa vào đó làm liên kết.
4. **Quyền ở Hồ sơ thiết kế:** Mọi thành viên trong đội đều được tạo phương án, đăng hồ sơ và trình duyệt. Chủ nhiệm thiết kế chỉ có quyền phê duyệt.
5. **Tiến độ liên thông giữa các phòng ban:**
   - Hiện mỗi phòng tự lập tiến độ riêng, gây trùng lặp, lệch nhau, không kế thừa được và không đánh giá được.
   - Yêu cầu: dùng một tiến độ tổng (Kinh doanh hoặc CM lập), các phòng thêm công việc con liên kết vào đó, có so sánh kế hoạch với thực tế, cảnh báo trễ hạn, và từ đó tính KPI.
   - Dashboard của từng dự án phải hiển thị % khối lượng, % tiến độ và mức sớm hay trễ so với hợp đồng.
   - Phần này chưa làm. Dũng đề xuất cách làm trước mắt là giữ tiến độ tổng hiện tại, để các phòng chọn hạng mục và liên kết vào.

## 3. Việc cần làm tiếp

| Ai | Việc |
|---|---|
| Đội phát triển (Dũng) | Sửa lỗi khảo sát và nút bấm; cho thêm dòng trong BOQ; làm giấy phép thành tùy chọn; sửa quyền thiết kế; nghiên cứu liên kết BOQ hợp đồng và tiến độ liên thông |
| Anh Nguyên | Xem lại các luồng duyệt và comment phần đấu thầu, ghi chú vào file Excel |
| Chị Kiều Lê | Gửi mẫu BOQ/dự chi |
| Phía Nicon | Đưa lên vài dự án có đủ thông tin để test toàn bộ rồi comment một lần |
| Phòng thiết kế (chị Yến) | Bắt đầu dùng thử từ tuần sau (upload, duyệt, tiến độ); có thắc mắc thì hỏi Dũng qua nhóm chat |

**Ghi chú:** Bản tóm tắt được lập từ transcript tự động của buổi họp; một số thuật ngữ có thể bị nhận dạng sai.
