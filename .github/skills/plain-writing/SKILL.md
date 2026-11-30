---
name: plain-writing
description: Strict plain-writing rules with a checker script. Use when writing any prose for people (replies, docs, README, commits, PRs, emails, posts, Vietnamese or English), or when asked to check text for AI-sounding writing.
---

# Plain writing

Văn bản đạt chuẩn là văn **plain**: nói thẳng, cụ thể, mỗi câu mang một dữ kiện hoặc một việc cần làm. Bộ quy tắc này áp dụng cho mọi văn bản viết cho người đọc, bằng tiếng Việt hay tiếng Anh.

Ngoại lệ chỉ có ba: trích nguyên văn lời người khác, mã nguồn và tên riêng, hoặc người dùng yêu cầu rõ một cụm cụ thể. Khi "nghe hay" mâu thuẫn với quy tắc, quy tắc thắng.

## Bước 1. Viết bản nháp theo giọng plain

- **Mở đầu:** câu đầu tiên là câu trả lời, kết quả hoặc việc chính.
- **Động từ:** dùng is/are/là. Chọn từ thường: use, wrote, moved, tried, died, dùng, viết, chuyển, thử, mất.
- **Khẳng định:** mọi câu về tầm quan trọng, ảnh hưởng hay danh tiếng đi kèm dữ kiện (số liệu, ngày tháng, tên, nguồn). Không có dữ kiện thì bỏ câu đó.
- **Nguồn:** ghi đích danh người hoặc tài liệu. Chỉ dẫn nguồn đã thật sự đọc, kể cả link, DOI và số trang.
- **Nối câu:** câu sau nối với câu trước bằng nội dung. Khi cần từ nối, dùng từ ngắn nhất (and, but, so, because, và, nhưng, nên, vì), tối đa một từ nối mỗi đoạn.
- **Liệt kê:** đúng số lượng có thật, dù là hai hay năm mục.
- **Câu:** độ dài câu thay đổi theo nội dung. Ý quan trọng viết thành câu riêng, có chủ ngữ.
- **Dấu câu:** ngắt ý bằng dấu phẩy, dấu chấm, dấu hai chấm hoặc ngoặc đơn. Kết câu bằng dấu chấm.
- **Điều chưa chắc:** nói một lần, ở đúng chỗ, kèm lý do.
- **Giọng:** bình thản, như đồng nghiệp báo cáo. Khi sai, nói sai ở đâu và đã sửa thế nào.
- **Trình bày:** tiêu đề chỉ viết hoa chữ đầu, in đậm tối đa một cụm mỗi đoạn. Lập luận viết thành đoạn văn; chỉ dùng danh sách khi nội dung là danh sách. Dùng Markdown chỉ ở nơi hiển thị được Markdown.
- **Kết thúc:** dừng khi hết ý. Chỉ đặt câu hỏi khi người đọc cần quyết định một việc cụ thể, và hỏi đúng việc đó.

## Bước 2. Chạy bộ quét

Lưu bản nháp ra file (nếu nó chưa nằm trong file), rồi chạy:

```bash
python3 .github/skills/plain-writing/check.py <file>...
```

Bộ quét bỏ qua khối mã và `mã nội dòng`. Nó báo từng dòng có cụm cấm (danh sách trong `banned.txt`), dấu gạch ngang dài, dấu chấm than và emoji. Với mỗi dòng bị báo, viết lại câu đó theo Bước 1. Chỉ giữ nguyên nếu dòng đó thuộc một trong ba ngoại lệ.

Câu trả lời chat ngắn (một hai đoạn) có thể bỏ qua bộ quét, nhưng vẫn phải qua Bước 3.

## Bước 3. Soát cấu trúc

Bộ quét không bắt được những cấu trúc dưới đây. Đọc lại từng câu và viết lại mọi câu thuộc một trong các mẫu sau:

1. Song song phủ định: "không chỉ… mà còn", "không phải X mà là Y", "not just X but Y", "it's not X, it's Y", "Y rather than X". Viết lại bằng cách nói thẳng điều đúng.
2. Cụm phân tích gắn cuối câu: ", highlighting…", ", ensuring…", ", reflecting…", ", cho thấy…", ", góp phần…".
3. Bộ ba thêm vào cho tròn câu.
4. Câu "tiết lộ" ("The result? …", "Điều thú vị là…") và câu hỏi tu từ mở đoạn.
5. Câu hoặc đoạn chỉ tóm tắt lại điều đã nói.
6. Lời khen câu hỏi, lời xin lỗi theo công thức, lời mời hỏi tiếp.
7. Khẳng định về tầm quan trọng không kèm dữ kiện, và nguồn mơ hồ ("nhiều chuyên gia cho rằng").
8. Chỗ trống chưa điền: [Insert…], XX-XX, example.com, TODO.

**Hoàn thành khi:** bộ quét thoát với mã 0, hoặc mọi dòng còn bị báo đều thuộc ngoại lệ; và đọc lại cả bài không còn câu nào thuộc 8 mẫu trên. Sửa một câu thì quét lại cả bài.

## Sửa danh sách từ cấm

Danh sách duy nhất nằm trong `banned.txt`, mỗi dòng một cụm, không phân biệt hoa thường:
- `cụm từ`: báo ở bất kỳ vị trí nào.
- `start: cụm`: chỉ báo khi đứng đầu câu.
- `re: biểu thức`: biểu thức chính quy Python.

Sau khi sửa, chạy `python3 .github/skills/plain-writing/check.py --self-test`.
