# Hợp đồng API: nhật ký và điều kiện khởi công

## POST `/api/site-diaries` (và `/api/v1/site-diaries`)

Quyền: `construction.diary.manage` (không đổi).

Thêm một đường lỗi. Khi dự án chưa có nhật ký nào và chưa có BB-04 còn hiệu lực:

```json
{
  "message": "Dự án chưa có biên bản giao nhận mặt bằng (BB-04) nên chưa mở được nhật ký công trường. Gắn BB-04 trong mục Điều kiện khởi công của dự án. Dự án thiết kế chưa gắn dự án vận hành thì gắn dự án vận hành trước.",
  "code": "SITE_DIARY_HANDOVER_REQUIRED"
}
```

Trạng thái HTTP 400. Không có bản ghi nhật ký nào được lưu. Các lỗi khác của endpoint không đổi.

## Điều kiện khởi công (chuẩn bị thi công)

Request (`UpsertConstructionPreparationRequest`) và response (`ConstructionPreparationResponse`) thêm:

- `qualityPlanDocumentId`: `long?`, `[Range(1, long.MaxValue)]` ở request. Chứng từ BB-03.

Không đổi tên trường nào. `siteHandoverRequired` vẫn có trong request và response; máy chủ bỏ qua giá trị gửi lên và luôn trả `true`.

`MissingConditions` của response có thể chứa thêm "quality plan evidence". "site handover evidence" nay xuất hiện bất kể ô cũ.
