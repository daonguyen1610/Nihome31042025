# Quickstart: kiểm tra cổng nhật ký và BB-03, BB-04

## Điều kiện

Docker Compose chạy, có dự án vận hành có Chỉ huy trưởng và dự án thiết kế gắn với nó, chưa có nhật ký nào.

## Kịch bản 1: chưa có BB-04 thì không tạo được nhật ký

1. Đăng nhập Chỉ huy trưởng, mở **Nhật ký công trường**, tạo nhật ký cho dự án.
2. Kết quả mong đợi: bị từ chối, thông báo nêu thiếu BB-04 và dẫn tới Điều kiện khởi công; không có nhật ký nào được lưu. Gọi thẳng `POST /api/site-diaries` cho kết quả `400` với mã `SITE_DIARY_HANDOVER_REQUIRED`.

## Kịch bản 2: có BB-04 là tạo được

1. Phòng CM gắn tài liệu BB-04 vào Điều kiện khởi công (chưa cần đủ các điều kiện khác) và lưu.
2. Chỉ huy trưởng tạo lại nhật ký. Kết quả mong đợi: tạo được.

## Kịch bản 3: dự án đã có nhật ký không bị chặn

Dự án đã có một nhật ký từ trước, chưa có BB-04: tạo nhật ký ngày khác vẫn được.

## Kịch bản 4: BB-03 và BB-04 luôn bắt buộc

1. Mở form Điều kiện khởi công: BB-03 và BB-04 hiện là chứng từ bắt buộc, không có ô bỏ chọn. Biện pháp thi công và kế hoạch HSE vẫn có ô chọn.
2. Chuẩn bị dự án đủ mọi điều kiện trừ BB-03, đánh giá sẵn sàng khởi công. Kết quả mong đợi: không đạt, danh sách thiếu nêu BB-03.

## Kịch bản 5: bốn ngôn ngữ

Đổi ngôn ngữ giao diện sang vi, en, zh, ja và đọc nhãn BB-03, hướng dẫn form và thông báo chặn nhật ký.

## Lệnh kiểm thử

Theo `CLAUDE.md`, trong container backend (dự án này kiểm thử bằng CI):

```bash
docker exec <backend-container> dotnet test nihomebackend.tests/nihomebackend.tests.csproj --filter "SiteDiaryService|ConstructionOperationsService"
docker exec <backend-container> dotnet test nihomebackend.integration.tests/nihomebackend.integration.tests.csproj --filter "SiteDiaries|ConstructionHandoverPipeline"
docker exec <backend-container> dotnet format --no-restore --verify-no-changes
```
