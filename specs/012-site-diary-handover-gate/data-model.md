# Data model: Chưa có BB-04 thì chưa mở nhật ký công trường

Có một thay đổi model: thêm một cột vào `construction_preparations` (`ConstructionPreparation`). Migration `LinkConstructionQualityPlanDocument` đi cùng PR này.

## ConstructionPreparation

| Cột | Giá trị |
|-----|---------|
| `QualityPlanDocumentId` | mới: `long?`, null, khóa ngoại tới `ProjectDocuments` với `OnDelete(Restrict)`, cùng quy tắc với `SiteHandoverDocumentId`. Chứng từ BB-03. |
| `SiteHandoverDocumentId` | có sẵn. Chứng từ BB-04. |
| `SiteHandoverRequired` | có sẵn, giữ để tương thích. `Apply` luôn ghi true; cổng không đọc giá trị cũ. |
| `SiteHandoverComplete` | có sẵn. Tính từ việc có BB-04 còn hiệu lực. |

## Quy tắc

- `QualityPlanDocumentId` và `SiteHandoverDocumentId` phải là tài liệu dự án còn hiệu lực cùng dự án, đúng nhóm (nghiệm thu thi công, chuẩn bị thi công, bàn giao), và khác nhau giữa mọi chứng từ chuẩn bị (`ValidatePreparationDocumentsAsync`).
- Gate khởi công báo thiếu "quality plan evidence" khi không có BB-03 còn hiệu lực, và "site handover evidence" khi không có BB-04 còn hiệu lực.
- Bản chụp điều kiện (`ReadinessSnapshotJson`) ghi `qualityPlanDocumentId` cùng `siteHandoverDocumentId`.
- Dữ liệu cũ: cột mới null, nên bản chuẩn bị cũ chưa có BB-03 báo thiếu ở lần đánh giá kế tiếp. Bản đã `InConstruction` không đánh giá lại.

## SiteDiary

Không đổi cột. Cổng tạo chỉ đọc: `SiteDiaries` theo `DesignProjectId` (đã có nhật ký chưa) và `ConstructionPreparations` mới nhất của dự án vận hành.
