# Quickstart: kiểm tra trao thầu dưới 3 báo giá

## Điều kiện

Docker Compose chạy. Dự án có BOQ hợp đồng đã duyệt, một yêu cầu vật tư đã duyệt, ba nhà cung cấp đang hoạt động. Tài khoản: Cung ứng (lập RFQ, tải tài liệu), Ban giám đốc (trao thầu).

## Kịch bản 1: cảnh báo khi phát hành

1. Cung ứng tạo RFQ mời 2 nhà cung cấp, mở chi tiết RFQ nháp.
2. Kết quả mong đợi: thấy cảnh báo nêu 2 nhà cung cấp và điều sẽ cần khi trao thầu. Bấm phát hành vẫn thành công.
3. Sửa RFQ mời 3 nhà cung cấp: cảnh báo mất.

## Kịch bản 2: dưới 3 báo giá không có lý do

1. Hai nhà cung cấp báo giá, RFQ chuyển sang đang đánh giá, chấm điểm.
2. Ban giám đốc trao thầu không chọn loại lý do. Kết quả mong đợi: bị từ chối, thông báo nêu "chỉ có 2 nhà cung cấp, cần ít nhất 3". Gọi thẳng API cho `400` với mã `RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED`. RFQ vẫn đang đánh giá.

## Kịch bản 3: có lý do và tài liệu

1. Cung ứng tải hồ sơ năng lực lên nhóm Cung ứng của dự án.
2. Ban giám đốc trao thầu, chọn "Nhà cung cấp độc quyền", ghi giải trình, chọn tài liệu. Kết quả mong đợi: trao thầu thành công, lịch sử RFQ có sự kiện lý do dưới 3 báo giá.

## Kịch bản 4: ba bản sửa của một nhà cung cấp

Một nhà cung cấp gửi 3 bản sửa, nhà cung cấp khác không báo giá. Kết quả mong đợi: tính 1 nhà cung cấp, trao thầu cần lý do.

## Kịch bản 5: nhà cung cấp không thấy tài liệu giải trình

Sau kịch bản 3, mở cổng báo giá bằng đường dẫn nhà cung cấp. Kết quả mong đợi: cổng không còn phục vụ RFQ đã trao thầu, nên không có tài liệu nào hiện, kể cả tài liệu giải trình.

## Kịch bản 6: bốn ngôn ngữ

Đổi giao diện sang vi, en, zh, ja và đọc khối lý do, cảnh báo, thông báo lỗi.

## Lệnh kiểm thử

```bash
docker exec <backend-container> dotnet test nihomebackend.tests/nihomebackend.tests.csproj --filter "Rfq"
docker exec <backend-container> dotnet test nihomebackend.integration.tests/nihomebackend.integration.tests.csproj --filter "Rfq"
docker exec <backend-container> dotnet format --no-restore --verify-no-changes
```
