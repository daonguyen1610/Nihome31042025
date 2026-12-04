# Quickstart: kiểm tra mẫu QA/QC có sẵn

## Điều kiện

Docker Compose chạy (`docker compose up -d --build`), cơ sở dữ liệu mới hoặc đã có dữ liệu.

## Kịch bản 1: cơ sở dữ liệu mới có 19 mẫu BB-07 đã phát hành

1. Khởi động backend trên cơ sở dữ liệu trống.
2. Đăng nhập bằng tài khoản KS QA/QC của một dự án và mở danh sách mẫu QA/QC.
3. Kết quả mong đợi: 19 mẫu mã `BB07-I010-01` đến `BB07-I010-19`, đều đã phát hành, mỗi mẫu có bốn tên khác rỗng.
4. Tạo hồ sơ từ mẫu `BB07-I010-02`: hồ sơ có đúng 10 hạng mục của biểu mẫu "Đổ bêtông lót".

## Kịch bản 2: khởi động lại không trùng, không ghi đè

1. Khởi động lại backend hai lần. Số mẫu vẫn là 19.
2. Đăng nhập bằng Phòng CM, tạo phiên bản 2 cho `BB07-I010-03` (điền tiêu chí cho từng hạng mục) và phát hành.
3. Khởi động lại backend. Kết quả mong đợi: `BB07-I010-03` còn đúng hai phiên bản, phiên bản 2 giữ nội dung, vẫn đã phát hành; tổng số dòng là 20.

## Kịch bản 3: nội dung khớp biểu mẫu

So sánh một mẫu với file ISO tương ứng (ví dụ `05-Do betong.xls`): đủ 15 hạng mục, hai phần I và II, không thừa, không thiếu.

## Lệnh kiểm thử

Các lệnh dưới đây theo `CLAUDE.md` (chạy trong container backend; dự án này kiểm thử bằng CI):

```bash
docker exec <backend-container> dotnet test nihomebackend.tests/nihomebackend.tests.csproj --filter QaQcTemplateSeeder
docker exec <backend-container> dotnet test nihomebackend.integration.tests/nihomebackend.integration.tests.csproj --filter QaQcTemplateSeed
docker exec <backend-container> dotnet format --no-restore --verify-no-changes
```
