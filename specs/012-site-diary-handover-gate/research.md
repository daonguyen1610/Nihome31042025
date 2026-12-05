# Research: Chưa có BB-04 thì chưa mở nhật ký công trường

## Chỗ lưu BB-03

**Quyết định**: thêm cột `ConstructionPreparation.QualityPlanDocumentId`, cùng kiểu và khóa ngoại như `SiteHandoverDocumentId`.

**Lý do**: BB-03 là phiếu "Kế hoạch chất lượng & điều kiện khởi công" (`Bo_quy_trinh_quan_ly_cong_viec`, bảng biểu mẫu). Hiện không có trường nào lưu nó. `BchOrganizationDocumentId` là chứng từ tổ chức BCH đã luôn bắt buộc và là phần khác của điều kiện khởi công, nên không dùng lại để khỏi đổi nghĩa dữ liệu cũ. Quyết định thành lập BCH nằm trong chính chứng từ BB-03 theo QT-05 bước 1.

**Phương án đã bỏ**: dùng lại `BchOrganizationDocumentId` làm BB-03 (đổi nghĩa dữ liệu đang dùng); tạo bảng chứng từ riêng (quá lớn cho một chứng từ).

**Hệ quả**: có thay đổi model. Migration `LinkConstructionQualityPlanDocument` đi cùng PR này.

## Bỏ ô "bắt buộc" của BB-04

**Quyết định**: giữ cột `SiteHandoverRequired` và trường request, nhưng `Apply` luôn ghi `true` và cổng bỏ qua giá trị cũ. Giao diện bỏ ô chọn.

**Lý do**: xoá cột cần migration và đổi hợp đồng API; ép true cho cùng kết quả nghiệp vụ với thay đổi nhỏ nhất. Response vẫn trả `siteHandoverRequired: true` nên client cũ không hỏng. `SiteHandoverComplete` tính trực tiếp từ việc thiếu BB-04.

## Cổng tạo nhật ký

**Quyết định**: trong `SiteDiaryService.CreateAsync`, sau khi tìm thấy dự án thiết kế, từ chối khi cả hai điều kiện đúng: (a) dự án chưa có nhật ký nào (`SiteDiaries.AnyAsync` theo `DesignProjectId`, kể cả nháp); (b) dự án vận hành gắn với dự án thiết kế không có BB-04 còn hiệu lực. Mã lỗi `SITE_DIARY_HANDOVER_REQUIRED`.

**BB-04 còn hiệu lực** nghĩa là: bản chuẩn bị thi công mới nhất (phiên bản cao nhất) của dự án vận hành có `SiteHandoverDocumentId`, và tài liệu đó là tài liệu dự án cùng dự án, đúng nhóm, chưa xoá, chưa chờ xoá (cùng quy tắc `ActiveConstructionDocumentIdsAsync` đang dùng). Không đòi bản chuẩn bị đã công bố: issue chỉ cần "tải BB-04 xong thì tạo được nhật ký".

**Dự án thiết kế chưa gắn dự án vận hành**: coi như chưa có BB-04, trừ khi đã có nhật ký. Thông báo vẫn dẫn tới Điều kiện khởi công. Giả định chưa được Phòng CM xác nhận (ghi trong spec).

**Đua tranh**: hai yêu cầu cùng lúc khi chưa có BB-04 đều bị từ chối. Sau khi có BB-04, quy tắc một nhật ký mỗi ngày mỗi dự án vẫn do chỉ mục duy nhất giữ.

**Cách dùng chung quy tắc**: thêm hàm tĩnh `HasActiveSiteHandoverAsync(db, operationalProjectId, ct)` trong `ConstructionOperationsService`. Hàm lọc tài liệu hiện đang là phương thức thể hiện; thêm một bản tĩnh nhận `db` và để phương thức cũ gọi bản tĩnh. Không thêm phụ thuộc vào hàm dựng của `SiteDiaryService` nên test dựng service hiện có không phải đổi chữ ký.

## Gate khởi công

**Quyết định**: `MissingReadinessAsync` luôn đòi BB-03 ("quality plan evidence") và BB-04 ("site handover evidence"); biện pháp thi công và kế hoạch HSE giữ theo ô chọn. `QualityPlanDocumentId` vào `PreparationDocumentIds` (kiểm trùng và còn hiệu lực), vào bản chụp điều kiện, request, response và `Map`.

**Dự án đã khởi công**: `InConstruction` trả về sớm, không đánh giá lại, nên dự án đang thi công không bị chặn ngược. Dự án `ReadyToStart` chưa có BB-03 sẽ báo thiếu ở lần đánh giá kế tiếp (đúng spec).

## Mã lỗi và thông báo

**Quyết định**: thêm `SITE_DIARY_HANDOVER_REQUIRED` vào `CODED_ERRORS` của `apiError.ts` với khoá `siteDiary.error.handoverRequired`, và seed bản dịch bốn ngôn ngữ. Nhãn BB-03 và hướng dẫn form cũng có đủ bốn ngôn ngữ trong seed `construction-operations.json`.

**Lý do**: `SiteDiariesController` đã trả `{ message, code }`; `getUiError` dịch mã có trong bản đồ, nên không cần mã giao diện mới.

## Fixture và test hiện có

Mọi test tạo nhật ký (`SiteDiaryServiceTests`, `SiteDiariesControllerTests`, `ConstructionHandoverPipelineTests`, các spec E2E `admin-site-diary`, `admin-rbac-matrix`, `construction-handover-pipeline`, `systemic-form-accessibility`) phải có BB-04 hoặc đã có nhật ký trước khi tạo. Test đã có `SiteHandoverRequired = false` trong `ConstructionOperationsServiceTests` phải đổi vì BB-03 và BB-04 nay luôn bắt buộc.
