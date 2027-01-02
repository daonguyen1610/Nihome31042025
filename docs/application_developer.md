# NICON Platform — Hướng dẫn phát triển ứng dụng

Version 1.1

Last Updated: 17/11/2026

---

## Mục lục

1. [Tổng quan](#1-tổng-quan)
2. [Kiến trúc](#2-kiến-trúc)
3. [Khởi chạy môi trường](#3-khởi-chạy-môi-trường)
4. [Cấu hình](#4-cấu-hình)
5. [Cơ sở dữ liệu](#5-cơ-sở-dữ-liệu)
6. [Quy ước backend](#6-quy-ước-backend)
7. [Xoá vĩnh viễn aggregate (Permanent Aggregate Deletion)](#7-xoá-vĩnh-viễn-aggregate-permanent-aggregate-deletion)
8. [CRM, báo giá, đấu thầu và hợp đồng](#8-crm-báo-giá-đấu-thầu-và-hợp-đồng)
9. [Dự án và gói công việc](#9-dự-án-vận-hành-và-gói-công-việc)
10. [BOQ](#10-boq)
11. [Cung ứng: nhà cung cấp, MR, kho, cảnh báo, RFQ, IFC](#11-cung-ứng-nhà-cung-cấp-mr-kho-cảnh-báo-rfq-ifc)
12. [Thiết kế và pháp lý](#12-thiết-kế-và-pháp-lý)
13. [Thi công và Module 4](#13-thi-công-và-module-4)
14. [Báo cáo và KPI](#14-báo-cáo-và-kpi)
15. [Dữ liệu tham chiếu của NICON](#15-dữ-liệu-tham-chiếu-của-nicon)
16. [Frontend](#16-frontend)
17. [Kiểm thử](#17-kiểm-thử)
18. [Triển khai](#18-triển-khai)
19. [Xử lý sự cố](#19-xử-lý-sự-cố)
20. [Kế hoạch hoàn thiện theo yêu cầu NICON](#20-kế-hoạch-hoàn-thiện-theo-yêu-cầu-nicon)

---

## 1. Tổng quan

Đây là nền tảng quản lý vận hành Design & Build của NICON. Ngoài website công
khai và tuyển dụng, ứng dụng có xác thực, RBAC động, CRM, báo giá/đấu thầu/hợp
đồng, thiết kế ba giai đoạn, pháp lý, thi công, nghiệm thu, hồ sơ hoàn công,
punch list và bàn giao công trình.

Tài liệu dành cho developer: cài đặt, cấu hình, database, quy ước code, hợp
đồng API theo module, kiểm thử, triển khai và kế hoạch hoàn thiện. Hướng dẫn
người dùng nằm ở `docs/user_guide.md`; hiện vật gốc của khách hàng (biên bản
họp, PRD, ISO, BOQ, tiến độ) ở `docs/Nicon/` (xem [mục 15](#15-dữ-liệu-tham-chiếu-của-nicon)).
Khi tài liệu và code khác nhau, controller/DTO và test là nguồn xác định hành vi thực tế.

| Thành phần | Công nghệ | Phiên bản |
|---|---|---|
| Backend | .NET SDK, ASP.NET Core, EF Core | 8.0 |
| Frontend | Node.js; React 18 + TypeScript + Vite | Node 22.12 trở lên (CI và image dev dùng Node 22) |
| Database | SQL Server | 2022 |
| Container | Docker, Docker Compose | bản hiện hành |
| Font PDF | Noto Sans, Noto Sans CJK | gói OS hoặc đường dẫn cấu hình |

Gói backend chính: `Microsoft.EntityFrameworkCore.SqlServer` và `.Design`
8.0.4, `Microsoft.AspNetCore.Authentication.JwtBearer` 8.0.0, `AutoMapper`
15.1.4, `MailKit` 4.16.0, `Swashbuckle.AspNetCore` 6.5.0. Frontend dùng
Tailwind CSS, shadcn/ui (Radix), React Router, Redux (trạng thái đăng nhập) và
Playwright cho E2E.

---

## 2. Kiến trúc

```
React (Vite + TS) --HTTP/API--> ASP.NET Core 8 Web API --EF Core--> SQL Server 2022
                                         |
                                         +--SMTP--> Mail server
                                         +--OAuth/Drive API v3--> Google Drive
```

```
Nihome31042025/
  docker-compose.yaml          -- runtime stack
  docker-compose-dev.yaml      -- dev stack có watch/HMR
  docker-compose-e2e.yaml      -- overlay E2E kèm hộp thư giả lập
  docker-compose-e2e-shards.yaml -- overlay CI: ba backend, ba database, ba hộp thư trên một SQL Server
  nihomebackend/               -- ASP.NET Core 8 Web API
    Controllers/ Services/ Models/ Mappings/ Extensions/
    Data/ (DbContext, seeder; Seeds/ là JSON nhúng; BoqTemplates/)
    Migrations/ Constants/ Localization/ wwwroot/
  nihomebackend.tests/         -- unit test (Controllers, Services, Mappings, Helpers)
  nihomebackend.integration.tests/
  nihomeweb/src/               -- pages, components (admin, layout, ui), services, hooks, lib, store
  nihomeweb/e2e/smoke/         -- Playwright spec
  tools/                       -- script SQL, kiểm tra translation key
  docs/
```

Nguyên tắc thiết kế:

- Controller mỏng: nhận request, kiểm tra đầu vào, gọi service, trả DTO. Logic
  nghiệp vụ nằm trong service, đăng ký qua DI. Không bao giờ trả entity.
- Content entity public định tuyến bằng slug. Dữ liệu lồng nhau (đoạn nội dung,
  gallery, requirements) lưu cột JSON dạng string (`ContentJson`,
  `SectionsJson`).
- Dịch nội dung: chỉ field đã đăng ký trong metadata registry của
  `TranslationsController` và ngôn ngữ đích `en`, `zh`, `ja` mới được ghi.
  Registry gồm cả catalog chỉ có `Name` (loại hình việc làm, dropdown tuyển
  dụng, master data, logo khách hàng): bản dịch lưu cho `Name`, còn màn CRUD
  vẫn sửa bản tiếng Việt gốc. Bản dịch có cấu trúc được validate đệ quy theo
  shape JSON của bản tiếng Việt trước khi lưu.
- Quyền dịch: `/api/translations/entity/*` và tên dịch gửi kèm danh mục hay
  nhóm vai trò dùng `content.entity-translations` (`view`, `manage`). Khóa giao
  diện (`/api/translations/admin`, `pair`, `bulk`, `key/*`) dùng
  `content.translations`. `RbacSeeder` cấp quyền nội dung một lần cho mọi vai trò
  nghiệp vụ và bộ quyền phòng khi quyền mới xuất hiện trong catalog.
- Category đã bản địa hoá giữ cột ngôn ngữ riêng để tương thích truy vấn public.
  Giá trị fallback copy từ nguồn không chứng minh đã dịch; marker trong
  `entity_translations` ghi nhận bản dịch cố ý giống nguồn.
- Nhãn role group giữ translation key cũ. Placeholder copy từ nguồn được đánh
  dấu trong `entity_translations`, nên khi sửa nguồn chỉ placeholder đã đánh dấu
  bị cập nhật, bản dịch thật (kể cả trùng nguồn) được giữ. Ghi group kèm tên
  ngôn ngữ đích qua API cũ cần thêm quyền quản lý bản dịch. Group key không nằm
  trong danh sách UI translation; API pair, bulk và key-delete từ chối bằng
  `role_group_translation_use_content`.

---

## 3. Khởi chạy môi trường

### 3.1 Runtime stack (Docker Compose)

```bash
docker compose up -d                          # khởi động
docker compose down                           # dừng
docker compose up --build                     # build lại sau khi đổi source/dependency
docker compose down -v && docker compose up --build -d   # xoá volume, làm lại từ đầu
```

| Service | Container | Port |
|---|---|---|
| Backend API + SPA | `nihome31042025-backend` | 5043 |
| SQL Server | `nihome31042025-sqlserver` | 1433 |

Image build Vite và bản release ASP.NET ở các stage riêng rồi chạy binary đã
publish trên image runtime. Không có service frontend riêng: port 5043 phục vụ
cả SPA và API, port 8080 chỉ dùng khi chạy Vite trên host. Mọi thay đổi source
cần rebuild image. `.dockerignore` loại `test-results` và `TestResults` (kể cả
thư mục lồng nhau); để output chạy test ngoài build context.

Image backend cài và kiểm tra font Noto Latin/CJK cho xuất PDF. Môi trường
không dùng container có thể chỉ định font bằng `NIHOME_PDF_FONT_LATIN_PATH`,
`NIHOME_PDF_FONT_JA_PATH`, `NIHOME_PDF_FONT_ZH_PATH`; với file TTC đặt thêm biến
`_INDEX` tương ứng (số nguyên không âm). Mặc định đã bao Docker, Windows IIS và
macOS. Backend dừng khởi động nếu thiếu hoặc cấu hình sai font của bất kỳ ngôn
ngữ bắt buộc nào.

### 3.2 Lệnh backend và dev stack

Image runtime không có SDK hay file watcher. Biên dịch qua build stage:

```bash
docker compose build nihomeBackend
```

Format, test và EF tooling chạy trong một container .NET SDK riêng, mount repo
ở gốc solution, gồm cả project unit và integration khi verify format toàn
solution. Test SQL dùng mạng Compose và database test cô lập.

Để sửa code có watch, dùng `docker-compose-dev.yaml` (không dùng chung với
runtime stack):

```bash
docker compose -f docker-compose-dev.yaml up -d --build
```

- Backend: image có .NET SDK 8 và font PDF, chạy `dotnet watch --no-hot-reload`
  từ `/app` (restart khi đổi file để tránh lỗi Roslyn Hot Reload trên Linux).
- Frontend: Node 22 chạy Vite HMR, proxy `/api`, `/files`, `/images` về backend.
  Ứng dụng vẫn ở `http://localhost:5043`; backend và Swagger truy cập trực tiếp
  qua `http://localhost:5044`. Sửa frontend không kích hoạt rebuild ASP.NET.
- Cache build, managed files, ảnh upload/process và quarantine nằm trong named
  volume. Volume managed-file mới được khởi tạo bằng các PDF mẫu thiết kế/hoàn
  công có trong image backend.
- SQL Server dev bị giới hạn 1 GiB để compiler và Vite đủ RAM trong Docker
  Desktop; production không áp giới hạn này.
- Mặc định dùng native file events. Nếu bind mount không phát event, đặt
  `DOTNET_USE_POLLING_FILE_WATCHER=1` và `CHOKIDAR_USEPOLLING=true` trước khi
  khởi động.
- Lúc khởi động, dev backend chỉ xoá các file NuGet import viết hoa/thường lẫn
  lộn còn sót từ tên cũ `NihomeBackend.csproj` trong volume `obj`, tránh lỗi
  trùng import `MSB4011`.
- Connection string và `MSSQL_SA_PASSWORD` dùng cùng mật khẩu local cố định với
  runtime stack. Volume SQL có sẵn phải đang dùng mật khẩu đó; đổi biến môi
  trường không reset login đã lưu.
- Hai stack cùng publish port 5043 và mặc định dùng chung volume SQL/key: dừng
  runtime stack trước khi bật dev stack. Image dev có tag riêng.
- Database và volume file phải thuộc cùng một bộ dữ liệu. Khi dùng lại database
  có upload, backup và copy file/ảnh tương ứng vào volume dev trước khi khởi
  động. Database mới phải đi với volume file mới; không để worker dọn dẹp nhìn
  thấy upload của bộ dữ liệu khác.

### 3.3 Swagger

Chỉ bật khi backend chạy môi trường `Development`:

- Swagger UI: `http://localhost:5043/swagger` (dev stack: port 5044)
- OpenAPI JSON: `http://localhost:5043/swagger/v1/swagger.json`
- API base: `http://localhost:5043/api`

### 3.4 Chạy frontend trên host

```bash
cd nihomeweb
npm install
npm run dev     # http://localhost:8080
```

Khi chạy Vite trực tiếp trên host và backend ở origin khác, đặt `VITE_API_URL`.

### 3.5 Build production

```bash
docker compose build nihomeBackend   # backend (image runtime không có SDK)
cd nihomeweb && npm run build        # frontend, output ở nihomeweb/dist/
```

Khi triển khai, backend phục vụ SPA đã build như static file. Gói release cho
IIS được tạo bằng `auto-deployment.sh` (xem [18.2](#182-checklist-production)).

---

## 4. Cấu hình

Cấu hình backend (kể cả logging cho cả hai runtime) nằm trong
`nihomebackend/appsettings.json` và `appsettings.Development.json`.

### 4.1 Database

```
Server=<host>,1433;Database=NihomeDB;User Id=sa;Password=<development-password>;TrustServerCertificate=True;
```

| Chạy từ | `<host>` |
|---|---|
| Công cụ trên máy host | `localhost` |
| Service trong mạng Compose | `sqlserver` |
| Container riêng, không gắn mạng Compose | `host.docker.internal` (nếu nền tảng hỗ trợ) |

Key cấu hình: `ConnectionStrings:DefaultConnection`.

### 4.2 JWT, SMTP, CORS

```json
{
  "Jwt": {
    "Issuer": "nihome-api",
    "Audience": "nihome-client",
    "AccessTokenMinutes": 60,
    "RefreshTokenDays": 30,
    "ActiveKeyId": "key2",
    "Keys": { "key1": "<base64-encoded-key>", "key2": "<base64-encoded-key>" }
  },
  "Smtp": {
    "Host": "mail9005.maychuemail.com", "Port": 465, "UseSsl": true, "UseStartTls": false,
    "Username": "<email-username>", "Password": "<email-password>",
    "FromName": "Nihome", "FromEmail": "noreply@nihome.vn"
  },
  "Frontend": {
    "AllowedOrigins": ["http://localhost:8080", "http://127.0.0.1:8080"]
  }
}
```

- Mặc định, mã truy cập có hạn 60 phút và mã làm mới có hạn 30 ngày.
  `ActiveKeyId` chọn khoá ký mã truy cập mới. Khi đăng nhập, xác thực hai lớp
  hoặc gia hạn thành công, `AuthResponse` trả `expiresAt` cho mã truy cập và
  `refreshTokenExpiresAt` cho mã làm mới (UTC). Máy chủ đặt mã làm mới vào cookie
  `nicon_refresh` (HttpOnly, `SameSite=Strict`, đường dẫn `/api/auth`, `Secure` khi
  chạy HTTPS), nên web và API phải cùng một địa chỉ. `POST /api/auth/refresh` và
  `logout` lấy mã từ thân yêu cầu nếu có, nếu không thì từ cookie. Gia hạn kiểm tra trạng thái tài khoản,
  dấu phiên, xác thực hai lớp và tên miền email. Máy chủ thu hồi mã cũ trước
  khi cấp cặp mã mới. Dùng lại mã cũ trả `401`.
- `Frontend:AllowedOrigins` phải khớp chính xác origin (giao thức và port).
- Không có tự đăng ký (NICON N-04): `AuthController` không có `register/*`, trang `/register` đã bỏ, và `POST /api/auth/register/*` trả 404. Quản trị viên tạo tài khoản qua `/api/users`. Cột `site_settings.EnableOtpForRegistration` còn trong database và API cài đặt OTP nhưng không luồng nào dùng, màn Cài đặt không hiện nút của nó. OTP chỉ còn dùng cho quên mật khẩu.
- Link trong email (duyệt báo giá, nhóm công việc, mời báo giá RFQ) lấy địa chỉ từ
  chính request đang xử lý (`PublicOrigin.FromRequest`), không đọc cấu hình: header
  `Origin` của trình duyệt khi trùng host (hoặc localhost khi dev), nếu không thì
  `scheme://host` của request. Nên đặt `AllowedHosts` đúng tên miền để host lạ không
  lọt vào link.

**Xác thực hai lớp** (FR-030 đến FR-036, `TwoFactorService`). Tài khoản bắt buộc khi vai trò có quyền `security.two-factor.required` hoặc cờ `users.TwoFactorRequiredByAdmin` bật. Microsoft Authenticator dùng TOTP theo RFC 6238 (SHA-1, 6 số, 30 giây, lệch một bước).

- `POST /api/auth/login` cấp phiên sau mật khẩu đúng nếu tài khoản không bắt buộc. Nếu bắt buộc, API trả `200 { twoFactor: "verify" | "setup", challenge, secret?, qrCode? }`. Máy chủ cấp token sau bước nhập mã. DataProtection mã hóa phiếu `challenge`. Phiếu hết hạn sau 10 phút hoặc mất hiệu lực khi đổi mật khẩu, cài xong hay đặt lại.
- `POST /api/auth/two-factor` nhận `{ challenge, code }` và trả thông tin phiên. Lần cài trả thêm `recoveryCodes`. Lần dùng mã khôi phục trả thêm `recoveryCodesLeft`. Lỗi theo dạng `{ code, message }` gồm `TWO_FACTOR_EXPIRED` (400), `TWO_FACTOR_CODE_INVALID` (400), `TWO_FACTOR_THROTTLED` (429) và `TWO_FACTOR_LOCKED` (403).
- Danh sách và chi tiết người dùng trả `twoFactorEnabled` (đã cài), `twoFactorRequired` (đang bắt buộc, theo công tắc đã đặt hoặc quyền của vai trò).
- `PUT /api/users/{id}/two-factor` nhận `{ required: boolean }` và trả 204 khi lưu. Quyền `users.manage` cho đổi mọi tài khoản, gồm tài khoản của mình. Cột `TwoFactorRequiredByAdmin` để trống thì theo quyền `security.two-factor.required`, còn đã đặt thì được ưu tiên. Bật chỉ đổi cờ. Tắt xóa cài đặt ứng dụng và mã khôi phục, phiên đang mở vẫn dùng được. Nhật ký `users.two-factor.setting` ghi giá trị cũ và mới.
- `POST /api/users/{id}/two-factor/reset` yêu cầu `users.manage` và chỉ áp dụng cho tài khoản khác. Thao tác xóa cài đặt, thu hồi mọi phiên, giữ cờ bắt buộc và ghi nhật ký `users.two-factor.reset`.
- Mã truy cập và mã làm mới phải mang dấu phiên khớp `users.SecurityStamp`. Nếu tài khoản bắt buộc, máy chủ còn kiểm tra đã cài và phiên đã qua bước nhập mã. Mã truy cập có claim `amr=mfa`, mã làm mới lưu `SecondFactorPassed` và giữ cờ này khi gia hạn. Phiên chỉ dùng mật khẩu bị từ chối ở yêu cầu kế tiếp sau khi tài khoản được bật công tắc hoặc nhận quyền bắt buộc.
- DataProtection mã hóa khóa ứng dụng và `PasswordHasher` băm mã khôi phục. Nếu lưu khóa DataProtection trong database, bản sao database chứa cả khóa lẫn dữ liệu mã hóa. Muốn lưu khóa ở thư mục riêng, đặt `DataProtection:KeysPath` trước lần cài đầu tiên. Mất khóa thì người dùng đăng nhập bằng mã khôi phục hoặc nhờ người có quyền đặt lại.

**Trước khi triển khai lần đầu.**

1. Chốt nơi lưu khóa DataProtection và sao lưu nó.
2. Đổi mật khẩu mặc định của các tài khoản SUPER_ADMIN, ADMIN và BGĐ do seeder tạo, hoặc khóa tài khoản không dùng. Người đăng nhập đầu tiên bằng mật khẩu là người cài được ứng dụng xác thực.
3. Cho từng người bắt buộc đăng nhập và cài, rồi đối chiếu nhật ký `auth.two-factor.enroll`.
4. Giữ hai tài khoản đã cài và có quyền `users.manage` để họ đặt lại cho nhau.
5. Đồng bộ giờ máy chủ (NTP). Máy chủ chỉ chấp nhận lệch một bước 30 giây.

**Khi không còn ai đặt lại được** (người quản lý người dùng duy nhất mất thiết bị và mã khôi phục), người vận hành chạy trên database, thay số điện thoại của tài khoản. Lần đăng nhập sau người đó cài lại.

```sql
UPDATE users SET TotpSecret = NULL, TotpLastStep = NULL, TotpFailedCount = 0, RecoveryCodeHashes = NULL,
    SecurityStamp = LOWER(REPLACE(CONVERT(varchar(36), NEWID()), '-', ''))
WHERE PhoneNumber = '<số điện thoại>';

UPDATE refresh_tokens SET IsRevoked = 1
WHERE UserId = (SELECT Id FROM users WHERE PhoneNumber = '<số điện thoại>');
```

Ghi lại người chạy, thời điểm và lý do ngoài hệ thống, vì câu lệnh không đi qua nhật ký thao tác.

Trần an toàn kỹ thuật, cố định trong code và không phải cấu hình nghiệp vụ:

- Quên mật khẩu (`OtpService`): 5 lần nhập sai cho một mã, 5 mã mỗi giờ cho một tài khoản. `EnableOtpForForgotPassword` chỉ có tác dụng khi môi trường là Development.
- Đăng nhập (`LoginThrottle`): 10 lần sai trong 15 phút cho một tài khoản từ một địa chỉ IP, sau đó trả 429. Số đếm nằm trong bộ nhớ của tiến trình.
- Nhập mã hai lớp: tính vào giới hạn trên, thêm 10 lần sai trong 15 phút cho một tài khoản từ mọi địa chỉ. Sau 100 lần sai liên tiếp (`users.TotpFailedCount`), mã TOTP bị tắt cho tới khi đặt lại.
- CV ứng tuyển (`POST /api/system/upload-cv`): 20 MB, lưu ở `/files/business-documents/job-applications`. Tài liệu công khai của website dùng `POST /api/system/upload-document` (quyền `system.uploads.manage`).

`PrivateFiles` liệt kê các thư mục trong `wwwroot` không mở được bằng URL. Thư mục riêng tư mới phải thêm vào đó.

### 4.3 Logging JSON

Section `Logging` trong hai file appsettings là nguồn duy nhất cho log level và
định danh log của backend lẫn frontend: ASP.NET đọc lúc chạy, Vite đọc
`Logging:Frontend` lúc build. Mỗi log là một object JSON trên một dòng:

```json
{
  "logger": "nihomebackend/Services/ExampleService.cs",
  "message": "date=\"2026-10-13T08:30:00.0000000+00:00\", process_id=\"314\", Example message",
  "properties": {
    "api_name": "Example.Get", "app_name": "NihomeBackend",
    "correlation_id": "request-123", "message_type": "api_request"
  },
  "severity": "INFO",
  "thread": ".NET TP Worker"
}
```

- Với category `ILogger<T>`, `logger` là đường dẫn source suy từ category. Class
  nằm trong file khác tên phải khai báo ở `Logging:Json:SourcePathOverrides`.
  Category framework không có file source giữ nguyên tên category.
- Giá trị của message template nằm trong `properties` với key snake_case, ngoài
  bốn field định danh bắt buộc.
- Code browser phải dùng `createLogger(source)` trong
  `nihomeweb/src/lib/logger.ts`. Browser không có process/thread id thật nên dùng
  id phiên browser và `browser-main`.
- Frontend gắn `X-Correlation-Id` riêng cho mỗi request. Backend validate, tự
  tạo id an toàn nếu thiếu/sai, trả lại trong response header và đưa vào logging
  scope. `HttpContext.TraceIdentifier` vẫn là request id, không bị thay. Log lỗi
  API ở frontend dùng lại correlation id để truy vết chung với backend. Log nền
  không có request dùng correlation id theo process.

### 4.4 Biến môi trường và volume Compose

| Biến | Giá trị | Mục đích |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Development` | Profile môi trường |
| `ASPNETCORE_URLS` | `http://0.0.0.0:5043` | Địa chỉ Kestrel |
| `ConnectionStrings__DefaultConnection` | chuỗi kết nối tới `sqlserver` | Database |
| `BUILD_SHA` | `$(git rev-parse HEAD)` | Ghi vào `buildSha` của health |

Health (`/api/system/health`) trả `buildSha`; CI chỉ coi stack đã sẵn sàng khi
giá trị này khớp commit đang checkout, tránh để process cũ vượt qua bước
readiness E2E. `docker-compose-e2e.yaml` thêm service `smtpSink` (không relay)
và ghi đè `EmailSettings__*`.

| Volume | Mount | Mục đích |
|---|---|---|
| `data_protection_keys` | `/root/.aspnet/DataProtection-Keys` | Key ring ASP.NET Data Protection |
| `sqlserver_data` | `/var/opt/mssql` | Dữ liệu SQL Server |
| `work_task_files` | `wwwroot/files/business-documents/work-tasks` | File đính kèm của task |

Không xoá `sqlserver_data` để làm mới code: volume này chứa dữ liệu nghiệp vụ.

### 4.5 Cấu hình nghiệp vụ trong `site_settings`

`/admin/settings` chia thành năm tab: `general`, `limits`, `files`, `content`, `drive`. `?section=<mục>` mở tab chứa mục đó và cuộn tới mục; link cũ `?tab=<mục>` tự chuyển sang đúng tab.

**Tên miền email công ty** (FR-037). Hai cột `site_settings.CompanyEmailDomain` và `RestrictToCompanyEmailDomain` mặc định là `nicon.vn` và tắt. `CompanyEmailRule` so phần sau dấu `@` cuối cùng với tên miền đã lưu, không phân biệt hoa thường. Email trống, thiếu dấu `@` hoặc thuộc tên miền con đều không khớp.

- `GET /api/site-settings/company-email-domain` cần `system.settings.view` và trả `{ domain, restrict }`.
- `GET /api/site-settings/company-email-domain/blocked-accounts?domain=nicon.vn` cần `system.settings.manage` và trả mảng `{ id, fullName, email }` của các tài khoản đang hoạt động sẽ bị chặn.
- `PUT /api/site-settings/company-email-domain` cần `system.settings.manage`, nhận và trả `{ domain, restrict }`. Máy chủ bỏ khoảng trắng hai đầu và chuyển sang chữ thường. Tên máy chủ phải có dấu chấm, tối đa 253 ký tự và không có `@`. Dữ liệu sai trả 400 `EMAIL_DOMAIN_INVALID`. Khi lưu với giới hạn bật, email của người lưu và của ít nhất một tài khoản đang hoạt động có quyền `users.manage` phải khớp tên miền. Nếu không đủ, API trả 400 `EMAIL_DOMAIN_WOULD_LOCK_OUT`. Nhật ký `settings.company-email-domain` ghi giá trị cũ và mới.
- Khi bật, quy tắc áp dụng với mọi tài khoản. Tạo tài khoản và đổi email (gồm đổi email hồ sơ của chính mình) trả 400 khi địa chỉ sai tên miền. Đăng nhập bằng email hoặc số điện thoại chỉ báo lỗi tên miền sau khi kiểm tra mật khẩu và trạng thái hoạt động. Đăng nhập và bước nộp mã trả 403 `EMAIL_DOMAIN_NOT_ALLOWED`, gia hạn trả 401. Máy chủ cũng kiểm tra ở bước nộp mã hai lớp và khi dùng mã truy cập đang có. Đặt lại mật khẩu vẫn gửi OTP và không mở phiên.
- Mở `/admin/settings?section=company-email-domain` để xem cài đặt. Xem danh sách tài khoản sẽ bị chặn và xác nhận trước khi bật giới hạn hoặc đổi tên miền khi đang bật.

**Khôi phục khi không còn ai vào được để sửa tên miền.** Người vận hành tắt giới hạn trên đúng cơ sở dữ liệu của môi trường bị ảnh hưởng.

```sql
UPDATE site_settings SET RestrictToCompanyEmailDomain = 0;
```

Ghi người chạy, thời điểm và lý do ngoài nhật ký hệ thống. Sau khi vào lại, sửa email hoặc tên miền trong Cài đặt và xem lại danh sách tài khoản sẽ bị chặn trước khi bật lại.

- `ContractMaxFileSizeMb`: dung lượng tối đa mỗi file hợp đồng/phụ lục, sửa tại
  `/admin/settings?tab=files` (mục `section=contracts`). Mặc định 100 MiB, nhận số nguyên 1–5,120 MiB
  (5 GiB). Mỗi lần upload đọc giá trị hiện hành; transport và bước kiểm tra
  file hợp đồng cho phép tối đa 5 GiB. Multipart cần thêm dung lượng đĩa tạm.
  Reverse proxy phải cho body ít nhất 5,126 MiB và đủ thời gian upload. API:
  `GET/PUT /api/site-settings/upload-limits/contracts`: mọi người đã đăng nhập đọc
  được để form upload kiểm tra trước, sửa cần `system.settings.manage`.
  Các endpoint upload khác giữ giới hạn riêng.
- Upload tiếp tục được (chunked) cho **mọi** upload multipart của người đã đăng nhập,
  với file > 8 MiB. Interceptor trong `src/lib/api.ts` tự chia phần 8 MiB (dưới giới
  hạn ~28,6 MB mặc định của IIS), thử lại khi mất mạng và nhớ phiên trong
  `localStorage` để chọn lại đúng file sau khi tải lại trang thì gửi tiếp. Khoá nhớ phiên
  gồm đích, file, các field chữ và mọi file trong form (trừ `rowVersion`), nên form đã sửa
  mở phiên mới và được ghi như một lần gửi mới; phiên cũ chưa dùng bị xoá sau 24 giờ. Màn hình và
  endpoint của từng phân hệ không phải sửa gì:
  1. `POST /api/upload-sessions` `{targetPath, fileName, fileSize}`: `targetPath` là
     đường dẫn API của request upload (ví dụ `/api/quotes/5/documents`). Từ chối
     trước khi gửi byte nào nếu tên file sai, file lớn hơn mọi giới hạn trong Cài đặt
     (`UPLOAD_TOO_LARGE`; khi đó frontend gửi thẳng file như trước để phân hệ có giới
     hạn cố định riêng tự quyết) hoặc người dùng đã có 50 phiên mở
     (`UPLOAD_TOO_MANY_SESSIONS`).
  2. `PUT /api/upload-sessions/{id}/chunks?offset=` (thân là byte thô). Gửi lại phần đã
     nhận vẫn `200`; sai offset → `409 UPLOAD_OFFSET_MISMATCH` kèm `receivedBytes`.
  3. Request upload gốc gửi các field nhỏ như cũ, còn file lớn thay bằng header
     `X-Upload-Sessions: field=sessionId,…`. `UploadSessionFormFilter` (resource filter
     toàn cục) giữ khoá phiên, gắn file đã nhận đủ vào form dưới đúng field rồi mới
     model binding, nên controller kiểm tra quyền, loại file và giới hạn như upload
     thường. Phiên sai người, sai `targetPath` hoặc chưa đủ byte → `400 UPLOAD_NOT_READY`.
     Request thành công: xoá byte tạm nhưng giữ phản hồi (`UsedAt`, `ResultStatus`,
     `ResultBody` ≤ 64 KB) trong 10 phút (`UploadSessionService.ReplayWindow`). Gửi lại đúng
     request đó trong khoảng này (mất phản hồi, bấm hai lần) nhận lại phản hồi cũ. Điều kiện trả
     lại phản hồi, dùng cho cả khóa `Idempotency-Key`, nằm ở
     `specs/010-platform/spec.md` FR-011a. Trình duyệt mở phiên mới khi tệp, các ô,
     `rowVersion` hoặc đường dẫn đích đổi, khi đã nhận phản hồi thành công hoặc khi phiên hết
     hạn. Khi đã nhận đủ yêu cầu có khóa chống trùng hoặc phiên tải tệp, máy chủ hoàn tất ghi
     và đọc lại bản ghi dù trình duyệt ngắt kết nối (Implemented, #842). Bị từ
     chối hẳn (4xx như sai loại file, quá giới hạn) thì xoá phiên. Lỗi đáng thử lại (401,
     408, 409, 429, 5xx, mất mạng) giữ phiên để gửi lại mà không tải lại file. Phiên đã
     dùng không tính vào giới hạn 50 phiên mở.
  `GET`/`DELETE /api/upload-sessions/{id}` để hỏi tiến độ/huỷ; chỉ chủ phiên thấy phiên.
  Byte tạm nằm ở `App_Data/upload-sessions/` (ngoài wwwroot, cùng ổ với `wwwroot`),
  bảng `upload_sessions`; phiên rảnh quá 24 giờ bị `UploadSessionCleanupWorker` xoá
  mỗi giờ (bỏ qua phiên đang dùng; xoá cả file `.part` không còn phiên). Huỷ phiên chờ
  phần đang ghi xong rồi mới xoá file. Upload ẩn danh (CV ứng tuyển) vẫn gửi một request.
- `MyWorkDueSoonDays`: số ngày một việc được xếp vào "Sắp đến hạn" ở Việc của tôi, sửa tại `/admin/settings` (mục "Báo sắp đến hạn trong Việc của tôi"). Mặc định 3 (`ReminderDefaults.DaysBefore`), nhận số nguyên 1–90 (`SiteSettings.MinMyWorkDueSoonDays`, `MaxMyWorkDueSoonDays`); ngoài khoảng đó thì `400 MY_WORK_DUE_SOON_DAYS_INVALID` và giá trị cũ giữ nguyên. API: `GET/PUT /api/site-settings/my-work-due-soon` (`system.settings.view/manage`, cùng quyền với ngưỡng chậm tiến độ CM; GET trả thêm `min`, `max`). `MyWorkService` đọc giá trị này mỗi lần và trả trong `MyWorkResponse.DueSoonDays`; không còn hằng số trong code.
- `WorkTaskOverdueReminderIntervalDays`: số ngày giữa hai lần nhắc một đầu việc quá hạn (QT-08 bước 6), mặc định 1, nhận 1–30; ngoài khoảng thì `400 WORK_TASK_OVERDUE_INTERVAL_INVALID`. API: `GET/PUT /api/site-settings/work-task-overdue-reminder`. `WorkTaskOverdueReminderWorker` (5 phút một lần) gọi `WorkTaskOverdueReminderService.SendDueAsync(today)`: đầu việc `Planned`/`InProgress`, `PlannedEnd` trước hôm nay, gói chưa xong hay hủy, không còn việc con đang mở. Lần nhắc n đến hạn vào ngày `PlannedEnd + 1 + (n − 1) × interval` (`IsDue`), và không quá một lần mỗi ngày, nên sau thời gian ngừng chạy thì gửi bù từng ngày một. Mỗi lần nhắc ghi một dòng `work_task_overdue_reminders` (khóa duy nhất `WorkTaskId, PlannedEnd, Sequence`), nên không gửi trùng và đổi `PlannedEnd` thì đếm lại. Template `work-task.overdue` gửi người làm; lần thứ hai thêm `work-task.overdue-escalated` cho người tạo đầu việc và mọi người đang hoạt động giữ `work.packages.receive-overdue`, không phân biệt phòng.
- Cài đặt khác dưới `/api/site-settings/` (mọi cài đặt sửa được cần `system.settings.manage`):
  - `quote-margin-threshold`: `GET/PUT` `{ percent }`, quyền xem `system.settings.view`. Ngưỡng biên lợi nhuận tối thiểu của báo giá (`QuoteMinMarginPercent`), 0 đến 100, tối đa 1 chữ số thập phân, `null` là chưa đặt. Ngoài khoảng thì `400 QUOTE_MARGIN_THRESHOLD_INVALID`.
  - `display`: `GET` công khai, `PUT` sửa `{ timeZoneId, currency, usdVndRate }`. Mọi client dùng chung múi giờ, tiền tệ hiển thị và tỷ giá. `currency` chỉ nhận `VND` hoặc `USD`; tỷ giá lớn hơn 0, tối đa 4 chữ số thập phân. Lỗi: `DISPLAY_TIMEZONE_INVALID`, `DISPLAY_CURRENCY_INVALID`, `DISPLAY_RATE_INVALID`. `GET time-zones` (`system.settings.view`) trả danh sách múi giờ. Tỷ giá này cũng đổi USD sang VND khi so giá trị hợp đồng mua vào với hạn mức A.
  - `otp-settings`: `GET` công khai, `PUT` sửa `{ enableOtpForRegistration, enableOtpForForgotPassword }`. Chưa khởi tạo thì cả hai mặc định bật.
  - `map-embed`: `GET` công khai, `PUT` sửa `{ mapEmbedUrl }`, bản đồ nhúng ở trang Liên hệ.
  - `procurement-limit` (hạn mức A) và `variation-order-limit` (hạn mức B): xem đoạn "Hạn mức duyệt A và B: tóm tắt" trong tài liệu này.
  - `GET /api/site-settings/rfq-minimum-quotes` cần quyền `system.settings.view`. `PUT /api/site-settings/rfq-minimum-quotes`
    cần quyền `system.settings.manage` và nhận `{ days }`. Cả hai trả `{ days, min, max }`.
    `days` là số báo giá tối thiểu cho RFQ, mặc định 3. PUT chỉ nhận số nguyên từ 1 đến 20.
    Giá trị 1 bỏ yêu cầu giải trình thiếu báo giá. Giá trị ngoài khoảng trả
    `400 RFQ_MIN_QUOTES_INVALID` với `params: { min, max }` và giữ cài đặt cũ.
- Template email: xem [6.3](#63-email-ứng-dụng).
- Google Drive: cấu hình trong database, xem [18.3](#183-google-drive-trên-iis).

---

## 5. Cơ sở dữ liệu

### 5.1 Tổng quan và schema

Database `NihomeDB`, EF Core 8 dùng split query và command timeout 60 giây.
`AppDbContext` và model snapshot là nguồn chuẩn của schema.

| Miền | Aggregate/bảng chính |
|---|---|
| Định danh và kiểm soát | users, refresh/OTP, RBAC roles/permissions, notifications/templates, audit, idempotency, hard-delete operations |
| Nội dung public | activities/categories, news/categories, public projects/categories, services, slideshow, logos, about, recruitment, contacts, settings, translations |
| CRM/tiền thiết kế | leads, customers/contacts/documents, opportunities, quotes/items/versions/approvals/documents, material-rate catalogs/revisions/lines, tenders/checklists/estimates, surveys/media |
| Dự án chung | operational projects, members/roles/assignments/history, project documents/folders, project reports, processes |
| Hợp đồng | contracts, payment milestones/events, appendices/VO, attachments, contract lines |
| Thiết kế/pháp lý | design projects, concept options, basic documents, shop drawings, drawing revisions, IFC releases/items/recipients, design schedule, permit checklist items |
| Thi công | construction tasks/dependencies, site diaries, punch items, HSE, acceptance, as-built, handover |
| Cung ứng | vendors, BOQ revisions/lines, material requests, RFQ (lines/invitations/bids/events/awards), receipts/issues, vendor ratings, material alerts |
| Tài chính/KPI | payment requests, accounting periods/corrections, KPI definitions/periods/snapshots |
| Drive | Google Drive credential, project document catalog, folder bindings, trạng thái đồng bộ |

Quy tắc dữ liệu cần nhớ:

- `projects` (website public), `operational_projects` (dự án nội bộ trung tâm)
  và `design_projects` (luồng thiết kế) cùng tồn tại có chủ đích. Không join theo
  tên/mã, không dùng bảng này thay bảng kia; chỉ đi theo foreign key.
- Bàn giao assignment giữ định danh KPI gốc và ghi ID assignment trước đó lên
  bản thay thế; bàn giao lặp lại cho cùng người tạo định danh riêng. Migration
  `AllowAssignmentHandover` đổi unique index; rollback không tạo lại được index
  cũ nếu đã có cặp member/work-key trùng, phải có kế hoạch bảo toàn dữ liệu được
  duyệt trước.

Index đáng chú ý: unique `users.Phone`, `refresh_tokens.Token`; `Slug` unique
trên `activities`, `news_articles`, `projects`, `service_items`,
`slideshow_items`; unique `activity_categories.Name`; unique (`Key`,
`LanguageCode`) của `translations`; unique (`EntityType`, `EntityId`,
`FieldName`, `LanguageCode`) của `entity_translations`; `handover_records`
unique theo `DesignProjectId` và `HandoverCode`. Sáu bảng hồ sơ Thi công còn có
`OperationalProjectId` (bắt buộc, khoá ngoại `Restrict`, chỉ mục thường, chưa có chỉ mục duy nhất);
`HandoverRecordService` chặn bàn giao thứ hai cho một Dự án.

### 5.2 Migration

Mọi thay đổi schema đi qua EF Core migration, không sửa schema trực tiếp. Không
viết tay metadata migration hay model snapshot: sinh bằng EF trong container
.NET 8 SDK có `dotnet-ef` 8.x (image dev hiện chưa cài, nên
`docker exec ... dotnet ef` chưa chạy được), đọc lại migration và snapshot rồi
mới áp dụng.

```bash
dotnet ef migrations add <MigrationName>
dotnet ef database update
dotnet ef migrations remove        # chỉ migration cuối chưa áp dụng
dotnet ef migrations script        # sinh SQL để review (thêm --idempotent khi deploy)
dotnet ef migrations list
```

Quy tắc chung cho mọi migration có dữ liệu:

- Rehearse script trên bản restore của backup giống production trước cửa sổ
  bảo trì; backup ngay trước khi áp dụng.
- Không backfill bằng suy đoán (tên, khách hàng, ngày). Dữ liệu cũ không đủ
  bằng chứng giữ null/chưa phân loại.
- Nếu `Down` xoá dữ liệu mới (lịch sử, snapshot, link), export trước khi
  rollback; nhiều migration chủ động từ chối rollback khi đã có dữ liệu thật.
- Không gỡ một migration đã chạy ở môi trường nào đó. Không rollback bằng cách
  xoá volume.

Startup tự chạy `Database.Migrate()` và seed (trừ môi trường `IntegrationTests`).
`AddHandoverRecords` và `AddHandoverConcurrency` (thêm `rowversion` chống mất
cập nhật) phải có trước bản build NIH-144.

### 5.3 Seed dữ liệu

Startup áp dụng migration rồi chạy pipeline seed nền: users/settings, nội dung,
UI và entity translations, RBAC catalog/roles, master data, workflow,
notification templates và tài khoản theo vai trò nghiệp vụ. Dữ liệu mẫu CRM/
thiết kế/thi công chỉ seed ở môi trường `Development`
(`includeDevelopmentSamples`); integration test tự tạo fixture.

- Activities, news, projects backfill theo slug, giữ chỉnh sửa của admin.
  Process documents và logos đối soát cộng dồn: khôi phục dòng chuẩn bị thiếu,
  không xoá dòng tự tạo, không ghi đè giá trị admin.
- Luồng duyệt mặc định (`Seeds/workflows/defaults.json`) chỉ điền dòng còn trống; admin
  sửa tại `/admin/workflows`. Luồng `quotes|approve` được áp dụng khi gửi duyệt báo giá
  ([8.2](#82-báo-giá)); luồng `contracts|sign` là các bước xem xét hợp đồng
  (`ContractReviewService`: người được tag trước, rồi các bước của luồng, cố định trong
  `contracts.ReviewStepsJson` khi gửi; Draft → UnderReview → Approved; API
  `GET /contracts/{id}/review-chain`, `POST /contracts/{id}/review/{submit|approve|reject}`;
  người duyệt cần `crm.contracts.view` và quyền duyệt của bước; migration
  `AddContractReview`, `Down` đưa UnderReview/Approved về Draft); các luồng khác là cấu hình tham chiếu. Mặc định
  `quotes|approve` (seed cho cài đặt mới, theo ma trận phê duyệt ngày 19/11/2026 và xác nhận
05/12/2026) có hai bước: "Phòng Kinh doanh kiểm tra" (Trưởng bộ phận Kinh doanh, 24 giờ), rồi
  "Ban Giám đốc phê duyệt" (Ban Giám đốc, 48 giờ). Migration `AlignQuoteApprovalWorkflow` từng sửa chuỗi cũ
  (Sales Manager → BGĐ) và ghi chú mẫu thông báo, chỉ khi admin chưa sửa; cách nhận "chưa sửa"
  của nó (mô tả khớp, từng bước đọc bằng `OPENJSON ... EXCEPT`) là mẫu cho bước chuyển luồng
  mặc định cũ sang mới. Việc chuyển dòng `quotes|approve` còn đúng bản một bước
  `DEPT_HEAD:PROCUREMENT` cũ (giữ `Name`, `IsActive`, `SortOrder`) được để dành cho migration
  EF gộp. PR #515 không có migration, nên DB đang chạy giữ luồng cũ cho đến lúc đó, và admin
  tự sửa được ở `/admin/workflows`. Điều kiện nhận "bản cũ chưa bị sửa" nằm ở mục "Điều kiện
  luồng mặc định cũ chưa bị sửa" của `data-model.md` trong gói kế hoạch #515. Trang Luồng duyệt hiện chuỗi quyền
  duyệt và tìm theo tên luồng hoặc quyền. Hộp thoại chọn nghiệp vụ theo tên
  (`BUSINESS_ACTIONS` trong `Workflows.tsx`, nghiệp vụ đã có luồng bị khoá); mã
  module/action chỉ nhập khi chọn "Nghiệp vụ khác". Bước không đặt tên được lưu là
  tên quyền duyệt bằng tiếng Việt (`tSource` trong `i18n.tsx`), dù admin dùng ngôn ngữ nào;
  tên tự điền theo nghiệp vụ cũng vậy và đổi theo khi chọn nghiệp vụ khác. Đổi vai trò của
  bước thì tên đang nêu vai trò cũ bị xoá. Báo giá đang chờ giữ chuỗi lúc gửi
  (`QuotesControllerTests.QuoteApproval_*`).
- Process document chuẩn có `SeedKey` nullable (filtered unique index), suy từ
  process group và URL asset chuẩn đầu tiên nên đổi tiêu đề/thứ tự không đổi
  định danh. Dòng không có `SeedKey` thuộc về admin. Metadata ảnh/file chỉ được
  backfill khi tiêu đề chuẩn chưa đổi.
- Dữ liệu mẫu theo đúng luật nghiệp vụ mà service áp dụng, để mở rồi lưu lại không bị
  từ chối:
  - Báo giá mẫu do Ban Giám đốc (người duyệt được chọn) duyệt, không phải
    người gửi hay người phụ trách; VO do Trưởng phòng Kinh doanh quyết định; nghiệm thu và hoàn công do
    Chỉ huy trưởng lập, PM duyệt. Không bản ghi mẫu nào để người lập tự duyệt.
  - Hợp đồng mẫu Đang thực hiện/Tạm dừng/Hoàn thành thuộc loại cần Pháp lý có bản ghi
    kích hoạt trên gói Pháp lý của dự án. Đơn mua hàng mẫu (`HD-SAMPLE-NCC-001`) không
    gắn cơ hội, báo giá khách, hồ sơ thiết kế hay VO.
  - Mốc thanh toán đã yêu cầu/đã thu có kế toán phụ trách và ngày tương ứng.
  - DB Development đã seed trước đó được sửa khi khởi động (chỉ bản ghi có dấu mẫu).
    Toàn bộ phần này nằm trong seeder mẫu nên production không bị ảnh hưởng.
- Workflow manifest được validate trước khi lưu; định nghĩa lỗi, thứ tự bước
  trùng/sai hoặc role duyệt không tồn tại làm startup thất bại thay vì âm thầm
  nới lỏng chuỗi duyệt.
- Asset process nằm ngoài git ở `nihomebackend/wwwroot/process-assets/`
  (`images/`, `files/`), nguồn chuẩn là bản backup; phải có trên server thì URL
  trong `processes.json` mới mở được.
- UI translation mặc định nằm ở `nihomebackend/Data/Seeds/i18n/` (bốn ngôn ngữ,
  embedded). `TranslationSeeder` chỉ thêm key thiếu, điền category trống và giữ
  bản sửa của admin. Muốn đổi câu chữ của key đã seed: thêm giá trị `old` cạnh
  bản mới trong entry i18n và viết data migration chỉ cập nhật khi giá trị DB
  còn đúng giá trị cũ (ví dụ `SyncConstructionGuidanceTranslations`).
  `GET /api/translations/{lang}` có cache theo process nên cần restart backend
  sau migration.
- Tài khoản `SUPER_ADMIN`, `ADMIN` và các role nghiệp vụ được tạo cố định trong
  `DbSeeder`, `BusinessRoleUserSeeder`, `TestDataSeeder` (integration) và
  fixture Playwright. Không chép credential vào tài liệu vận hành. Production
  phải đổi mật khẩu hoặc vô hiệu các tài khoản này trước khi mở truy cập.

Xoá dữ liệu nghiệp vụ bằng SQL (CRM, Thiết kế, Cung ứng, Tài chính, Pháp lý, Thi
công, Analytics): mở `tools/sqlserver_business_data_purge.sql` trong SQL editor
và chạy cả script.

1. Đặt `@ExpectedDatabase` đúng tên database (`NihomeDB` ở local) và
   `@ExpectedSchema` (`dbo` ở local; schema thấy được trên deployment là
   `niconNew`).
2. Lần đầu giữ `@Execute = 0` để xem phạm vi bảng, số dòng và phụ thuộc FK.
   Bảng ở schema khác chỉ được đếm.
3. Dừng ghi từ backend, backup đã kiểm tra, rồi chạy lại với `@Execute = 1`.

Script giữ users, permissions, settings, translations, nội dung website, audit
và lịch sử EF migration. File managed và object trên Drive không bị xoá. Bảng
mới chưa phân loại làm script dừng cho tới khi được review. Host Development
seed lại dữ liệu mẫu khi khởi động, nên giữ backend tắt sau khi reset nếu không
muốn có dữ liệu mẫu.

### 5.4 Kiểm tra database

```bash
docker run --platform linux/amd64 -it --rm \
  --network container:nihome31042025-sqlserver \
  mcr.microsoft.com/mssql-tools \
  /opt/mssql-tools/bin/sqlcmd -S localhost -U sa -P "<development-password>"
```

```sql
SELECT name FROM sys.databases;
SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE';
SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, CHARACTER_MAXIMUM_LENGTH
  FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'YourTableName';
EXEC sp_helpindex 'YourTableName';
GO
```

### 5.5 Migration lịch sử về Operational Project (NIH-465)

<a id="67-operational-project-historical-migration"></a>

Migration `20260907021500_ReconcileOperationalProjectBackfill` gắn các dòng
`DesignProject`, `Contract`, `Opportunity`, `Quote` cũ vào aggregate
`OperationalProject`. `Project` của website không thuộc phạm vi. Migration giữ
nguyên dòng nguồn và lịch sử, chỉ điền `OperationalProjectId` còn thiếu, chỉ
tạo project mới khi không kế thừa được từ cùng chuỗi nghiệp vụ, không gộp hay
xoá project có sẵn.

Thứ tự ưu tiên:

1. Design Project kế thừa project của Contract.
2. Design Project chưa có project → tạo `PJ-MIG-DP-{id}`; Contract kế thừa.
3. Opportunity kế thừa project duy nhất mà Contract/Quote của nó đang dùng.
4. Opportunity chưa có → tạo `PJ-MIG-OP-{id}`; Quote/Contract kế thừa.
5. Contract trực tiếp không có nguồn → tạo `PJ-MIG-CT-{id}`.

Project kế thừa phải cùng Customer. Nhiều ứng viên, map chéo khách hàng, FK
hỏng, chuỗi không khớp hoặc trùng mã đều làm migration dừng (`THROW 51020` đến
`51029`) và rollback trong transaction; sửa dữ liệu nguồn, không tắt kiểm tra
hay sửa migration để bỏ qua dòng lỗi. Mã cố định và guard `NOT EXISTS` cho phép
chạy lại.

Triển khai: rehearse trên bản restore, lưu output và số dòng trước/sau làm bằng
chứng, dừng ghi của ứng dụng khi chạy production, rồi backup lần hai ngay sau
khi kiểm tra đạt. Nếu đã cho ghi lại, ưu tiên sửa tiến (forward correction) vì
restore backup cũ sẽ mất giao dịch mới.

```bash
docker exec <backend-container> dotnet ef migrations script \
  20260906150351_AddFinanceControlWorkflows \
  20260907021500_ReconcileOperationalProjectBackfill --idempotent
docker exec <backend-container> dotnet ef database update
```

```sql
SELECT 'DesignProject' EntityType, COUNT(*) TotalRows, COUNT(OperationalProjectId) MappedRows FROM design_projects
UNION ALL SELECT 'Contract', COUNT(*), COUNT(OperationalProjectId) FROM contracts
UNION ALL SELECT 'Opportunity', COUNT(*), COUNT(OperationalProjectId) FROM opportunities
UNION ALL SELECT 'Quote', COUNT(*), COUNT(OperationalProjectId) FROM quotes;
```

`TotalRows` phải bằng `MappedRows` ở cả bốn nhóm. Sau khi deploy thành công mà
cần rollback: dừng ghi và restore backup trước deploy; không tự null project ID
hay xoá project đã sinh. Route và DTO không đổi; field project nullable vẫn
tương thích. Ràng buộc runtime "mỗi Contract mới thuộc đúng một Operational
Project" thuộc NIH-466.

---

## 6. Quy ước backend

### 6.1 Tổ chức code

```
Controller (mỏng) --> Service (nghiệp vụ) --> AppDbContext (dữ liệu)
```

- Models chia entity và DTO request/response; Mappings là profile AutoMapper;
  Extensions đăng ký DI, CORS, middleware.
- Dùng `async/await` cho mọi I/O, `AsNoTracking()` cho truy vấn chỉ đọc.
- Status code: 200, 201, 204, 400, 401, 403, 404, 409, 500. Action controller
  nên dưới 20 dòng.

Service hạ tầng đáng chú ý:

| Service | Vai trò |
|---|---|
| `JwtService`, `RefreshTokenService`, `PasswordService`, `OtpService` | Token, refresh token, hash mật khẩu (Identity), OTP |
| `EmailService`, `EmailTemplateFormatter`, `EmailTemplateBaseline` | Gửi SMTP qua MailKit, thay placeholder, khung HTML NICON chung |
| `TimeService` | Nguồn thời gian UTC tập trung |
| `OrphanedManagedFileCleanupService` | Dọn file managed không còn tham chiếu (xem [6.4](#64-file-managed-và-tài-liệu-nghiệp-vụ)) |
| `OperationalProjectService` | CRUD, vòng đời, rollup, cấp mã và concurrency của dự án trung tâm |
| `HandoverRecordService` | Scope, validate, readiness, vòng đời và optimistic concurrency của bàn giao |
| `TranslationService`, `EntityTranslationService` | UI translation tĩnh và bản dịch nội dung động |

Thêm một entity nội dung mới:

1. Entity và DTO trong `Models/`.
2. `DbSet` trong `Data/AppDbContext.cs`, cấu hình bảng trong `OnModelCreating`.
3. Sinh và review migration ([5.2](#52-migration)).
4. Service trong `Services/`, controller trong `Controllers/`, mapping trong
   `Mappings/AutoMapperProfile.cs`.
5. Đăng ký service ở `Extensions/ServiceCollectionExtensions.cs`.
6. Unit test cho logic tách biệt, integration test cho HTTP, phân quyền và
   persistence.

### 6.2 Quy tắc ghi dùng chung

Các module bên dưới chỉ ghi phần khác biệt; mặc định áp dụng:

- **Idempotency.** Thao tác tạo và chuyển trạng thái nhận header
  `Idempotency-Key` (1–120 ký tự; thiếu, rỗng hoặc dài hơn trả `400`). Gửi lại
  cùng key và cùng payload trả response đã lưu; cùng key khác payload trả `409`.
  Khi replay, server kiểm lại quyền khai báo trên thao tác và quyền xem dự án
  nêu trong đường dẫn. Ngoại lệ và các thao tác có kiểm tra riêng:
  `specs/010-platform/spec.md` FR-011a. Client giữ key khi thử lại cùng payload sau lỗi không
  chắc chắn, đổi key khi payload đổi.
- **Concurrency.** Cập nhật và chuyển trạng thái gửi `rowVersion` trong body
  hoặc header `If-Match`; response chi tiết trả ETag. Thiếu hoặc sai định dạng
  trả `400`, body và header mâu thuẫn trả `400`, bản cũ trả `409` (thường là
  `crm_concurrency_conflict` qua global handler). Client tải lại dữ liệu và giữ
  bản nháp người dùng đang nhập.
- **Phạm vi truy cập.** Ngoài permission toàn cục, service kiểm scope bản ghi
  (owner, thành viên dự án qua `IProjectAccessService`, phòng ban). Bản ghi
  ngoài scope hoặc không tồn tại trả `404` để không lộ sự tồn tại; thiếu đăng
  nhập `401`; thiếu permission `403`. Permission `*.view.all` chỉ mở rộng phạm vi
  đọc, không cấp quyền ghi.
  `finance.view`, `permit.view`, `proc.view`, `construction.view` được
  `PermissionService.GetForUserAsync` mở thành mọi `{module}.*.view` đang hoạt
  động của phân hệ (không gồm `view.all`, không quyền ghi). Bộ lọc chỉ theo vai
  trò `FilterByRolePermission(s)Async` không mở rộng các mã này.
- **Quyền theo phòng ban (N-05).** Vai trò có `roles.GrantsByDepartment` (Trưởng
  bộ phận, PRD v2 mục 4) giữ một bộ quyền cho mỗi phòng: dòng `role_permissions`
  có `RoleGroupId`. Dòng có `RoleGroupId` chỉ áp cho người dùng có
  `DepartmentRoleGroupId` trùng; dòng `RoleGroupId = null` áp cho mọi người mang
  vai trò. `PermissionService.GetForUserAsync`, `FilterByRolePermission(s)Async`
  và mọi truy vấn tìm người duyệt dạng `user.RoleEntity.RolePermissions.Any(...)`
  phải giữ điều kiện này. Index unique `(RoleId, PermissionId, RoleGroupId)` dùng
  `HasFilter(null)`; khoá ngoại sang `role_groups` không cascade, nên xoá phòng ban
  tự xoá các dòng này trong `RoleService`. API ma trận:
  `GET/PUT /api/admin/rbac/roles/{id}/permissions?roleGroupId=` (bắt buộc với vai
  trò theo phòng, bị từ chối với vai trò khác). Seed khai báo
  `"grantsByDepartment": true` ở `businessRoles` và
  `rolePermissions.<ROLE>.departments.<GROUP_CODE>` gồm `patterns`/`deny`.
  `RoleResponse.DepartmentUserCounts` (id phòng → số người) đếm người mang vai trò
  theo `DepartmentRoleGroupId` bằng một truy vấn group-by trong `ListRolesAsync`.
  `PUT /roles/{id}/group` trả `400` mã `RBAC_ROLE_GROUP_BY_DEPARTMENT` cho vai trò theo
  phòng, vì gán nhóm sẽ đổi phòng của mọi trưởng bộ phận. Audit
  `rbac.role.permissions.update` ghi `departmentCode` trong message và metadata;
  thông báo dẫn tới `/admin/roles/{id}?department={CODE}`.
- **Bộ quyền trên `/admin/roles`.** `src/lib/rbacPermissionSets.ts` dựng danh sách bộ
  quyền: vai trò thường có khóa `"{roleId}"`, vai trò theo phòng có một bộ mỗi phòng,
  khóa `"{roleId}:{groupId}"`, xếp theo `sortOrder`. Cả 3 khung (chỉnh sửa, nhóm, ma
  trận) dùng chung `draft` theo khóa này; query
  `["rbac","rolePermissions",roleId,groupId|null]`; lưu bằng
  `updateRolePermissions(roleId, …, groupId|null)`. `reconcileDrafts` chỉ thay bản nháp
  chưa sửa, giữ bản nháp của bộ đang tải và bỏ bản nháp của phòng đã xóa. Nhãn checkbox
  là `"{mã bộ} {mã quyền}"`, ví dụ `DEPT_HEAD:FINANCE crm.leads.view`. Lưu vẫn theo kiểu
  ghi sau thắng: hai quản trị viên sửa cùng một bộ thì lần lưu sau ghi đè.
  `PermissionSetSourcePicker` cho chọn "Bắt đầu trống" hoặc "Sao chép từ…" khi tạo vai
  trò, tạo phòng hoặc mở bộ trống. `copyIntoDraft` chép phía trình duyệt vào bản nháp,
  không gọi backend và không lưu liên kết với bộ mẫu. Migration
  `RemoveDeptHeadDepartmentSelectorText` xóa 2 nhãn của ô chọn phòng cũ, vì
  `TranslationSeeder` chỉ thêm khóa.
- **Vai trò duyệt của bước (đảo #634, 18/12/2026).** Mỗi bước của luồng duyệt có tên, thời hạn
  và danh sách vai trò hoặc nhóm vai trò được duyệt (`ApproverRule` trong `Models/Rbac`). `StepsJson` lưu
  `approverRoles` (mã vai trò; vai trò theo phòng như Trưởng bộ phận ghi `ROLE:NHÓM`) và
  `approverRoleGroups`. Bước vẫn lưu khoá quy tắc `ROLES#GROUPS` trong trường `roleCode` của chuỗi đã
  ghim lúc gửi. Khi gửi duyệt, người gửi chọn một người; người đó duyệt xong là bước hoàn tất. Ứng viên
  là người đang hoạt động thuộc vai trò hoặc nhóm vai trò của bước và giữ các quyền mở hồ sơ
  (`ApprovalRecordPermissions`); bộ lọc nằm ở `PermissionService.FilterByApproverRuleAsync`. ADMIN và
  SUPER_ADMIN không chọn được. `GET /api/workflows/approver-options?module=&action=` trả các vai trò, nhóm
  vai trò và người đủ điều kiện cho màn hình cấu hình. Quy tắc phân quyền "duyệt theo quyền" của Nguyên tắc X chỉ
  còn áp cho nơi khác; bước duyệt là ngoại lệ do chủ sản phẩm quyết định. Không giữ tương thích với định dạng
  cũ: `WorkflowConfigSeeder` dựng lại luồng không có bước hợp lệ từ `defaults.json`, và các quyền `approval.*`
  của bước đã bị xoá khi khởi động (`RbacSeeder.RemoveRetiredApprovalPermissions`).
  Luồng lưu không hợp lệ trả `WORKFLOW_STEP_NAME_REQUIRED`, `WORKFLOW_STEP_ROLES_REQUIRED` hoặc
  `WORKFLOW_STEP_ROLE_INVALID`. Danh sách luồng đang bật trả `stepIssues` (`RoleMissing`, `NoHolder`).
- **Quyền thay cho mã vai trò và phòng trong nghiệp vụ (#634, giai đoạn 2).** Dịch vụ không còn so
  `RbacRoleCodes` hay `Department` để quyết định ai được làm, nhận hay duyệt; mỗi chỗ đó nay hỏi
  `IPermissionService` (`HasAsync`, `FilterByRolePermissionAsync`). Quyền mới trong danh mục, mặc định
  giữ hành vi cũ nhờ bộ quyền seed: `approval.material-requests.over-limit` (BGĐ),
  `operations.all-design-records.manage` (Admin; hằng `DesignProjectGrants.ManageAll`),
  `approval.delegations.manage-all`, `approval.schedule.approve` (duyệt tiến độ trước hợp đồng),
  `work.packages.receive-overdue` (nhận nhắc lần 2), `work.packages.lead-department` (phụ trách kế hoạch
  dự thầu của phòng), `work.packages.review-finance`, `work.packages.manage-all`,
  `construction.rfis.assign` và `construction.rfis.answer`, `analytics.kpi.exclusions.approve-any`.
  Issue #867 thêm `work.packages.archive`, `work.packages.restore`, `work.packages.purge` và
  `work.packages.approve-price` (mục đầu việc và duyệt giá của `001-projects`).
  Người mua hàng là người giữ `proc.purchasing.be-buyer` (`GET .../procurement/buyers` trả danh
  sách cho ô chọn); kế toán là người giữ `finance.payments.be-accountant`; người thuộc nhóm KPI chấm là người
  giữ `analytics.kpi.review`; cột `KpiPositions.EvaluatorRoleCode` đã bỏ. `GET .../material-alerts` trả thêm
  `projectManagerUserId` để màn hình quyết định ai ghi nhận cảnh báo.
- **Tham chiếu vai trò kèm phòng (`RoleReference`, chỉ còn đọc dữ liệu cũ).** Nơi lưu mã vai trò của một bước
  duyệt (`WorkflowConfigs.StepsJson`, `Quotes.ApprovalStepsJson`,
  `Contracts.ReviewStepsJson`) ghi Trưởng bộ phận dạng `CODE:GROUP`, ví dụ
  `DEPT_HEAD:PROCUREMENT`; mã không có dấu hai chấm giữ nghĩa cũ. Dùng
  `RoleReference.Parse(...).Matches(roleCode, departmentCode)` khi so người dùng với bước,
  và lọc ứng viên theo cả `RoleEntity.Code` lẫn `Department.Code`. `WorkflowConfigService`
  từ chối bước có phòng khi vai trò không theo phòng, bước Trưởng bộ phận thiếu phòng hoặc
  phòng không tồn tại (`WORKFLOW_STEP_DEPARTMENT_INVALID`). `UserService` bắt buộc
  `departmentId` khi vai trò theo phòng (`USER_DEPARTMENT_REQUIRED`), giữ phòng hiện tại
  khi sửa mà không chọn phòng mới, và đánh dấu `DepartmentRoleGroupId` là modified để
  `AppDbContext` không xoá phòng (vai trò không có nhóm). Đổi phòng thu hồi refresh token
  như đổi vai trò.
- **Chuyển sang 16 vai trò (`RbacRoleConsolidation`).** `RbacSeeder.Seed` gọi
  `RbacRoleConsolidation.Apply` mỗi lần khởi động, sau khi seed nhóm vai trò; không còn vai
  trò cũ thì không làm gì. Trưởng phòng cũ (`SALES_MANAGER`, `DESIGN_LEAD`,
  `PROCUREMENT_MANAGER`, và `CM_MANAGER`, `V_DESIGN_MANAGER` nếu có) được chép các dòng
  `role_permissions` không gắn phòng sang `DEPT_HEAD` với `RoleGroupId` của phòng đó, rồi
  người dùng được chuyển (vai trò và phòng). `DESIGN` thành `ARCHITECT`,
  `CIVIL_ENGINEER` thành `SITE_QAQC`. `QS` thành `SITE_QS` khi người đó có vai trò đội
  `QuantitySurveyor` đang hiệu lực trong một dự án, còn lại `TENDER_QS`. `StepRoleMap`
  đổi mã trong ba cột bước duyệt nêu trên (thuộc tính `approverRoleCode` hoặc `roleCode`).
  Vai trò cũ bị xoá; mỗi thay đổi ghi một dòng log `NihomeBackend.Data.RbacSeeder`. Mã cũ
  nằm trong `LegacyRbacRoleCodes`, chỉ dùng cho bước chuyển này.
- **Xuất ma trận quyền (N-05).** `GET /api/admin/rbac/permission-matrix/export`
  (`rbac.roles.view`, `RbacMatrixExporter`) trả Excel: sheet 1 mỗi quyền một dòng,
  đánh số theo phân hệ như trang Quản lý vai trò, mỗi vai trò một cột, vai trò theo
  phòng một cột cho mỗi phòng; sheet 2 liệt kê vai trò, phòng và số người dùng đang
  hoạt động. Nhãn theo ngôn ngữ `X-Nihome-Lang`.
- **Tối đa 2 Super Admin (N-05).** `UserService` từ chối (`TooManySuperAdmins`,
  `400`) khi tạo, đổi vai trò hoặc mở khoá làm số `SUPER_ADMIN` đang hoạt động vượt
  `UserService.MaxActiveSuperAdmins` (2). Đây là chính sách an toàn theo Góp ý v2,
  không phải cấu hình nghiệp vụ.
- **Tách người làm và người duyệt.** Người tạo/trình không tự duyệt bản ghi của
  mình; server kiểm, UI chỉ ẩn nút.
- **Từ chối không để lại dấu vết.** Thao tác bị từ chối không đổi bản ghi gốc,
  phụ thuộc, lịch sử, file hay notification (trừ audit/record từ chối được phép).
- **Audit.** Mọi chuyển trạng thái ghi audit chuẩn với actor, đối tượng và kết
  quả. Notification gửi sau commit, best effort, không rollback giao dịch đã lưu.
- **Khoá SQL.** Kiểm tra phụ thuộc chạy trong transaction serializable; luồng có
  tranh chấp dùng SQL Server application lock thuộc transaction (RFQ, kho, cấp
  mã, hồ sơ Concept, đại diện pháp luật của Customer). Timeout khoá trả conflict;
  client tải lại rồi thử lại.

### 6.3 Email ứng dụng

**Hàng đợi email duyệt chung (issue #571, `specs/002-crm-sales` FR-036 đến FR-043; cả 22 luồng: `QuantityPlan` (kế hoạch khối lượng, issue #741), `PermitExemption` (miễn giấy phép khi khởi công, issue #747), `PaymentBatch` (đợt chi tuần, issue #526), `ProjectClosure` (cổng 6 và 7, issue #529) và 18 luồng: `ContractReview`, `ContractAppendix`, `OpportunityAssessment`, `TenderStage`, `DesignTask`, `DesignReview`, `IfcRelease` (kể cả email nhắc quá hạn), `TaskConfirmation`, `BoqRevision`, `MaterialRequest`, `VariationOrderCheck`, `VariationOrder`, `Quote`, `InputPriceOffer`, `FinanceReview`, `WorkPackageBoq`, `CmSchedule` và `ProjectSchedule`).**
Mỗi luồng có một lớp thông báo riêng (`ContractAppendixEmails`, `OpportunityAssessmentEmails`, `TenderStageEmails`, `DesignTaskEmails`, `IfcReleaseEmails`, `DesignReviewEmails`, `WorkTaskEmails`, `ProcurementEmails` cho BOQ và yêu cầu vật tư, `VariationOrderEmails`, `QuoteApprovalEmailService`, `WorkPackageApprovalEmailService`, `CmScheduleNotifier`, `ProjectScheduleNotifier`) kế thừa `ApprovalEmailNotifier` (liên kết tuyệt đối, email kết quả CC người quyết định và người ủy quyền); luồng gọi `ApprovalEmailService.EnsureReachableAsync` trước khi đổi trạng thái để chặn người thiếu email (`400 APPROVAL_EMAIL_MISSING`). Xóa cứng hợp đồng, cơ hội và gói thầu liệt kê email đã xếp, chặn khi còn email đang chờ gửi và xóa phần còn lại. Xóa dự án thiết kế (`AggregateDeletionService`) xóa luôn email đã xếp của đầu việc, hồ sơ trình và gói IFC thuộc dự án, vì bảng email chỉ trỏ tới bản ghi bằng loại và id, không có khóa ngoại. Bản xem trước xóa (`DeletionImpactPlanner`, dùng chung cho dự án thiết kế và dự án vận hành) liệt kê nhóm `design.approvalEmails` (xóa) và `design.approvalEmailsPending` (chặn khi còn `Pending` hoặc `Sending`). Giai đoạn 3: BOQ, yêu cầu vật tư và VO có tập người duyệt tính từ quyền (`proc.boq.approve`, `proc.material-requests.approve`, `construction.variation-orders.cm-review`, `construction.variation-orders.approve`) lọc bằng cùng quy tắc server dùng khi duyệt (`ApprovalDecisionRules`); tập tính lúc bước mở. `ApprovalEmailService.EnsureDecidersAsync` chặn tập rỗng bằng `400 APPROVAL_NO_DECIDER` (`params.roleLabelKey` là khóa dịch của vai trò cần phân quyền, client dịch qua `approvalEmail.error.noDecider`), rồi kiểm tra email như `EnsureReachableAsync`. `ApprovalEmailErrors.BodyOf` dựng thân lỗi chung cho hai mã, dùng ở `ProcurementController`, `VariationOrdersController` và `DepartmentWorkPackagesController`. Bước duyệt thay truyền `actedByUserId` (người bấm nút) vào `DecideBoqRevisionAsync`, `DecideMaterialRequestAsync`, `CheckAsync`/`DecideAsync` của VO và `VerifyTaskAsync`. Duyệt VO đổi giá xếp email yêu cầu của phụ lục sinh ra (`ContractAppendixEmails`) sau lần lưu VO, trong cùng giao dịch. Xóa cứng đầu việc, nhóm công việc và dự án vận hành liệt kê email của đầu việc (`workTasks.approvalEmails`, `workPackages.taskApprovalEmails`) và của BOQ chưa duyệt, yêu cầu vật tư Nháp, bị từ chối hoặc đã hủy (`operations.approvalEmails`); nhóm có hậu tố `Pending` chặn khi còn `Pending` hoặc `Sending`. Worker xóa đầu việc khi quá hạn khôi phục. Nếu còn email đang chờ gửi, worker giữ đầu việc và thử lại lần sau. `ApprovalEmailService.EnqueueRequestAsync` và `EnqueueResultAsync` nhận thêm `flowCcIds`, danh sách CC riêng của luồng (thành viên CC của đầu việc thiết kế, người tạo gói IFC). `IfcReleaseService` và `DesignReviewService` nhận notifier là tham số tùy chọn, nên test dựng service không cần nó. `IfcApprovalReminderService` nhận `IfcReleaseEmails` bắt buộc. Mã lỗi `APPROVAL_EMAIL_MISSING` có thêm `people` và client dịch qua `approvalEmail.error.missing`. Email nhắc quá hạn IFC (`ifc-release.approval-overdue`) do `IfcApprovalReminderService` xếp trong cùng lần `SaveChanges` với bản ghi `CrmDueReminder` giữ chỗ nhắc, nên worker thua lượt giữ chỗ không để lại email. Worker nền không có yêu cầu HTTP nên `PublicOrigin` không dựng được liên kết: mỗi lần một bước mở, `IfcReleaseService` lưu `ApprovalEmailNotifier.RequestOrigin` vào cột `ifc_releases.LinkOrigin` (kể cả khi email yêu cầu bị tắt), và worker truyền giá trị này cho `IfcReleaseEmails.EnqueueOverdueAsync`. Cột rỗng (bước mở trước migration `AddIfcReleaseLinkOrigin`) thì chỉ gửi thông báo trong ứng dụng và ghi log `outcome=no-origin`. Nếu lưu email lỗi mà không phải do lượt chạy khác đã giữ chỗ, worker lưu riêng bản ghi giữ chỗ để thông báo trong ứng dụng vẫn đi một lần. Tài khoản bị khoá: `LockedApproverFilter` (bộ lọc toàn cục, chỉ POST) đọc `ApproverUserId`, `ApproverUserIds`, `ReviewerUserIds` trong thân yêu cầu và trả `400 APPROVAL_RECIPIENT_LOCKED` kèm `people` trước khi vào service; `EnsureReachableAsync` trả cùng mã cho người duyệt đã lưu sẵn. Luồng mới nhận người duyệt nên dùng đúng ba tên thuộc tính trên.
Luồng gọi `ApprovalEmailService.EnqueueRequestAsync` hoặc `EnqueueResultAsync` ngay trước
`SaveChanges` của bước duyệt; hai hàm chỉ `Add` vào context nên bước duyệt và email lưu cùng một lần.
Mã mẫu bằng mã thông báo (`contract.review-requested|approved|rejected`) và khai báo trong
`ApprovalEmailCatalog` (biến, dữ liệu mẫu, nguồn, mặc định tiếng Việt). Bảng `approval_email_templates`
giữ công tắc `Enabled` và `SubjectVi`/`BodyVi` (`RowVersion` chống ghi đè); `approval_emails` là hàng đợi
(`Pending`, `Sending`, `Sent`, `NeedsAction`; `Cancelled` chỉ có ở dòng chép từ hàng đợi cũ, worker không gửi và `resend` không nhận), tham chiếu hồ sơ bằng `RefEntityType` và `RefEntityId`, không có khóa ngoại.
`ApprovalEmailRecipients` chọn người nhận, luôn một email cho mỗi lần gửi duyệt. `ForRequest` (một người duyệt): người duyệt ở ô Đến;
CC người gửi, CC của luồng và mọi người được ủy quyền còn hiệu lực (không phải tác giả hồ sơ, có email hợp lệ). `ForGroupRequest` (nhiều người duyệt:
BOQ, yêu cầu vật tư, VO, phụ lục hợp đồng, hồ sơ thiết kế trình nội bộ; gọi qua `ApprovalEmailService.EnqueueGroupRequestAsync`): người duyệt đầu tiên
có email ở ô Đến; CC các người duyệt còn lại, người được ủy quyền và người gửi (`copySubmitter: false` khi người gửi đã nhận email
khác cho cùng việc), lời chào `recipientName` là tên các người duyệt.
Email kết quả gửi người gửi, CC người quyết định và người đã bấm duyệt thay.
`ApprovalEmailWorker` quét mỗi 15 giây (50 dòng): nhận dòng như hàng đợi báo giá (giao dịch Serializable, nạp lại), kiểm lại người nhận
và ủy quyền trước khi gửi (địa chỉ CC không còn thuộc người dùng đang hoạt động bị loại và ghi vào `SkippedCcJson`), thử lại sau 1, 5, 15, 60 phút (tối đa 5 lần) rồi `NeedsAction` kèm thông báo cho quản trị viên.
`Sending` quá 10 phút thành `NeedsAction` với `EMAIL_OUTCOME_UNKNOWN`; lỗi sau khi máy chủ mail đã nhận thư có thể gửi hai lần vì
`EmailService` không phân biệt. Mã lỗi: `RECIPIENT_EMAIL_MISSING`, `EMAIL_RECIPIENT_CHANGED`, `EMAIL_ADDRESS_INVALID`,
`EMAIL_OUTCOME_UNKNOWN`, `EMAIL_SEND_FAILED`. Người duyệt thiếu email bị chặn lúc gửi duyệt và lúc chuyển bước
(`400 APPROVAL_EMAIL_MISSING`, kèm `people`); lỗi email không bao giờ chặn quyết định duyệt nào khác.
`ApprovalEmailService.EnsureReachableAsync(code, ids)` và `EnsureDecidersAsync(code, ...)` nhận mã email yêu cầu của luồng:
mẫu đó tắt (hoặc không có) thì bỏ qua kiểm tra email, vì không gửi gì; `APPROVAL_NO_DECIDER` vẫn chặn khi tập rỗng
(quyết định 11/12/2026). Danh sách chọn ở frontend đọc `GET /api/approval-emails/enabled` (mọi người đã đăng nhập; trả mã các email
đang bật) qua `useApprovalEmailSwitches` và `reachableWhen` (`src/lib/people.ts`), nên chỉ ẩn người thiếu email khi email
yêu cầu của luồng đang bật; `QuoteApprovalEmailService.CandidatesAsync` và cảnh báo `NoHolder` của luồng duyệt báo
giá theo cùng công tắc. Email `cm-schedule.withdrawn` và `project-schedule.reassigned` CC thêm người được ủy quyền
đã được CC trong email yêu cầu của bản ghi đó (`RequestDelegatesAsync` khớp địa chỉ trong `approval_emails.CcEmailsJson` với người được ủy quyền của người duyệt). Cột `DelegationId` không còn được ghi cho email mới; dòng cũ còn trong hàng đợi vẫn được kiểm lại ủy quyền trước khi gửi.
API (`system.settings` view/manage): `GET|PUT /api/approval-emails/templates[/{code}]`, `POST .../templates/{code}/preview`,
`GET /api/approval-emails` (`skip`, `take`; trả `total`; `attemptCount` đếm mọi lần thử gửi, lần thành công cũng tính), `GET /api/approval-emails/{id}` (manage), `POST /api/approval-emails/{id}/resend` (manage; `409 APPROVAL_EMAIL_NOT_RESENDABLE`). Hàng đợi hiện ở trang riêng `/admin/email-queue` (cần `system.settings` xem; nút **Gửi lại** cần quản lý), lọc `status` và `code`; tab **Email luồng duyệt** chỉ còn mẫu email và liên kết sang trang đó. Thông báo "Cần xử lý" dẫn tới trang này.
Giai đoạn 5 (Quote, nhóm công việc, kế hoạch CM, tiến độ tổng) giữ bước xem trước lúc gửi: endpoint preview dựng mẫu chung bằng dữ liệu thật và trả `previewToken` (Data Protection, 15 phút) gắn người gửi, bản ghi, người duyệt, CC và hash nội dung; gửi duyệt dựng lại, từ chối khi khác, rồi xếp đúng nội dung đó vào `approval_emails`. Preview trả `emailEnabled`; `false` thì người nhận và nội dung rỗng, gửi duyệt vẫn chạy và không xếp email. Mã mẫu: `quote.approval-requested|approved|rejected`; `input-price-offer.*`, `finance-review.*`, `work-package-boq.*` (`requested`, `approved`, `rejected`); `cm-schedule.approval-requested|approved|rejected|withdrawn`; `project-schedule.approval-requested|published|reassigned|rejected`. Biến liên kết là `{{link}}` cho mọi mã. Nhóm công việc nhận `{ approverUserId, ccUserIds }` (tối đa 20) thay cho `toEmail`/`ccEmails` (gửi hai trường cũ bị `400`); `GET /api/work-packages/{id}/email-contacts` liệt kê người dùng đang hoạt động có email hợp lệ để chọn CC, còn `GET .../approvers`, `approverOptions` của tiến độ tổng và `GET /api/quotes/{id}/approval-chain` liệt kê cả người thiếu email để giao diện nêu tên; xem trước và gửi duyệt từ chối họ bằng `400 APPROVAL_EMAIL_MISSING` (kèm `people`). Báo giá kiểm mọi người duyệt của chuỗi ngay khi gửi, vì từng người lần lượt nhận email. Màn `/admin/email-templates` mở cùng trình soạn `ApprovalEmailTemplateConfig` cho mỗi mục (lọc theo tiền tố mã); mục **Email luồng duyệt** giữ các mã còn lại.
Migration `20261210160804_MergeLegacyApprovalEmails` chép mọi dòng `quote_approval_emails`, `work_package_approval_emails` và `project_schedule_emails` sang `approval_emails`: `Sending` và `NeedsReview` thành `NeedsAction` (`EMAIL_OUTCOME_UNKNOWN`), `ConfirmedReceived` thành `Sent`, dòng `Pending` của nhóm công việc có người duyệt đổi email thành `NeedsAction` (`EMAIL_RECIPIENT_CHANGED`), `Cancelled` giữ nguyên. Mẫu ADMIN đã sửa trong `SiteSettings` (khác mặc định cũ) được chép sang `approval_email_templates`, đổi `{{quoteUrl}}`/`{{workPackageUrl}}` thành `{{link}}`; rồi xóa ba bảng và các cột mẫu cũ, cùng thông báo `project.schedule.email-needs-review`. `Down` dựng lại bảng và dòng cũ; dòng nhóm công việc khôi phục có `PreviewHash` `restored-<id>` (cột cũ có chỉ mục duy nhất), mẫu tiến độ, mẫu CM và mẫu kết quả báo giá khôi phục là `NULL`, nên mã cũ dùng mẫu mặc định (mẫu cũ không có `{{link}}`, và mẫu kết quả cũ dùng chung cho duyệt và từ chối), và bản chép còn `Pending` ở hàng đợi chung chuyển `Cancelled` để hai worker không gửi trùng. Diễn tập trên bản sao cơ sở dữ liệu dev trước khi chạy ở môi trường thật; nên xả hàng đợi trước khi deploy. `TranslationSeeder` chỉ thêm khóa mới, nên câu đã đổi (mô tả mục mẫu email) chỉ tới cơ sở dữ liệu mới; ADMIN sửa được ở `/admin/translations`.
`PUT /api/notifications/templates/{code}` từ chối kênh `Email` hoặc `Both` cho mã thuộc danh mục này (`APPROVAL_EMAIL_CHANNEL_MANAGED`).
Xóa cứng hợp đồng liệt kê nhóm `contract.approvalEmails` (xóa) và `contract.approvalEmailsPending` (chặn khi còn `Pending` hoặc `Sending`); báo giá dùng `quote.approvalEmails`/`quote.pendingApprovalEmails`, nhóm công việc `workPackages.approvalEmails`/`workPackages.sendingEmails`, dự án vận hành thêm `operations.scheduleEmails`/`operations.scheduleEmailsInFlight` (tên khóa giữ như trước khi gộp);
mỗi luồng thêm sau phải thêm nhóm tương ứng cho hồ sơ gốc của nó.

Mọi email ứng dụng mới hoặc thay đổi phải có template sửa được tại
`/admin/email-templates`, hợp đồng biến rõ ràng, preview thật trước khi gửi,
render và HTML-encode ở server, permission gửi và sửa template tách riêng.
Notification nội bộ không tự động cần email.

Quy tắc template (GET/PUT cần `system.settings.view` / `system.settings.manage`):

- Subject 1–200 ký tự, một dòng. Body HTML 1–8,000 ký tự, chỉ thẻ cấu trúc cơ
  bản và inline style an toàn theo allowlist dùng chung. Biến viết
  `{{variableName}}`; biến lạ hoặc sai cú pháp bị từ chối. Sau render: subject
  tối đa 200, body tối đa 16,000 ký tự. Giá trị động được HTML-encode ở server.
- `EmailTemplateBaseline` định nghĩa khung HTML NICON trong code (card 600px,
  đầu thư nền trắng, chữ NICON đỏ và vạch đỏ) và áp khi render email/preview
  mới, kể cả body đã lưu theo khung cũ; liên kết `{{link}}` của email duyệt
  hiển thị thành nút đỏ; snapshot đã xếp hàng không bị viết lại. `DbSeeder` lưu default cho settings mới và nâng cấp từng body còn
  thiếu hoặc còn đúng bản cũ; body đã tuỳ chỉnh được giữ. Revert code không
  revert body đã lưu; muốn khôi phục thì PUT lại HTML cũ qua API template.

| Template | API | Biến | Body bắt buộc chứa |
|---|---|---|---|
| Gửi báo giá cho khách | `/api/site-settings/email-templates` | `customerName`, `quoteCode`, `opportunityName`, `quoteLines`, `discountPercent`, `vatPercent`, `grandTotal`, `validUntil` | `quoteLines`, `grandTotal` |
| Email của mọi luồng duyệt (báo giá, nhóm công việc, tiến độ tổng, kế hoạch CM và các luồng khác) | `/api/approval-emails/templates` (xem trên) | theo `ApprovalEmailCatalog` | biến liên kết `{{link}}` |
| Nhắc gia hạn/kết thúc HĐ (`renewalSubject`, `renewalBody`, `endSubject`, `endBody`) | `/api/site-settings/contract-reminder-templates` | `customerName`, `contractNumber`, `endDate` (`dd/MM/yyyy`) | `{{contractNumber}}`, `{{endDate}}` |

Luồng gửi:

1. Client gọi endpoint preview; server render đúng nội dung sẽ gửi và trả
   `previewToken` được bảo vệ, hết hạn sau 15 phút, gắn với người gọi, ngữ cảnh,
   bản ghi/phiên bản, người nhận (To/CC) và nội dung đã render.
2. Thao tác gửi/trình kèm `previewToken`. Server render lại; token thiếu, hết hạn
   hoặc nội dung đã đổi thì từ chối trước khi đổi trạng thái, người dùng phải
   preview lại.
3. Dòng email xếp hàng commit cùng chuyển trạng thái nghiệp vụ trong một
   transaction. Worker claim (`Sending`) trước khi gọi SMTP.
4. `Sent` nghĩa là SMTP đã nhận, không phải đã vào hộp thư. Với email duyệt,
   lỗi SMTP được thử lại theo hàng đợi chung; ngữ cảnh đổi (người nhận, quyền)
   hoặc kẹt `Sending` chuyển `NeedsAction` mà không gửi. Email nhắc hợp đồng giữ
   hàng đợi riêng (`NeedsReview`, không tự thử lại). Kiểm log SMTP trước mọi
   khôi phục thủ công, không reset mù.

### 6.4 File managed và tài liệu nghiệp vụ

Form permit, nhà cung cấp, nghiệm thu từng phần, hoàn công và bàn giao cho phép
chọn file local ngoài field URL ngoài. File lưu ở
`wwwroot/files/business-documents/{area}/` với tên sinh tự động, tối đa 20 MB
(riêng `work-tasks`: trần 100 MB, giới hạn thực theo `upload-limits/workTasks`),
đuôi `.pdf`, `.doc`, `.docx`, `.xls`, `.xlsx`, `.png`, `.jpg`, `.jpeg`.

| Method | Route | Permission | Mục đích |
|---|---|---|---|
| `POST` | `/api/business-documents/vendors` | `proc.vendors.manage` | Upload hồ sơ năng lực nhà cung cấp |
| `DELETE` | `/api/business-documents/vendors` | `proc.vendors.manage` | Huỷ file đã upload khi chưa Vendor nào tham chiếu |
| `POST` | `/api/business-documents/acceptance` | `construction.acceptance.manage` | Upload tài liệu nghiệm thu từng phần |
| `POST` | `/api/business-documents/as-built` | `construction.asbuilt.manage` | Upload hồ sơ hoàn công |
| `POST` | `/api/business-documents/handover` | `construction.handover.manage` | Upload tài liệu bàn giao |
| `POST` | `/api/permits/{id}/documents/{kind}` | `permit.checklists.view` + scope dự án | Upload `SubmittedPackage` hoặc `IssuedPermit` |
| `GET` | `/api/vendors/{id}/capability-file/content` | `proc.vendors.view` | Đọc file của vendor đã lưu |
| `GET` | `/api/acceptance-records/{id}/documents/{fileName}/content` | `construction.acceptance.view` | Đọc trong scope dự án |
| `POST` | `/api/acceptance-records/{id}/reject` | `construction.acceptance.approve` | Người duyệt trả biên bản Submitted về Rejected. Route `/status` (quyền `manage`) từ chối `Rejected` với `400` `ACCEPTANCE_REJECT_NEEDS_REVIEWER` |
| `GET` | `/api/as-built-documents/{id}/content` | `construction.asbuilt.view` | Đọc file hồ sơ hoàn công |
| `GET` | `/api/handover-records/{id}/documents/{fileName}/content` | `construction.handover.view` | Đọc trong scope dự án |
| `GET` | `/api/permits/{id}/documents/{fileName}/content` | `permit.checklists.view` | Đọc file hồ sơ nộp/giấy phép |

Quy tắc:

- Số lượng file theo field hiện có: vendor và hoàn công một đường dẫn, nghiệm
  thu và bàn giao tối đa 20, permit một file hồ sơ nộp và một file giấy phép.
- Không có endpoint đọc chung theo area + tên file. Request đọc phải chỉ ra một
  bản ghi đã lưu mà metadata tham chiếu đúng đường dẫn host-relative đó, rồi áp
  scope của module. URL HTTP(S) ngoài vẫn được hỗ trợ và không bị coi là file
  managed.
- Request static trực tiếp vào `/files/quotes`, `/files/customers`,
  `/files/contracts`, `/files/capability`, `/files/tenders`,
  `/files/business-documents`, `/files/design` trả `404` trước static-file
  middleware. React lấy byte qua route có xác thực dưới dạng Blob, nên upload
  hai bước chưa xem trước được cho tới khi metadata được lưu.
- Thay hoặc gỡ tham chiếu file của Contract, Design, Vendor, Acceptance,
  As-Built, Handover, Permit chỉ xoá file cũ sau khi database lưu thành công.
  Upload Basic Design và Detail Design kiểm giai đoạn đang hoạt động của dự án ở
  service.
- Chỉ kiểm đuôi file và giới hạn 20 MB; quét malware và kiểm chữ ký file đầy đủ
  vẫn là việc hardening khi triển khai.
- Customer, quote, contract có luồng tài liệu riêng; site diary và punch list
  chưa có hợp đồng tài liệu đầy đủ nên chưa hỗ trợ.

Worker `OrphanedManagedFileCleanupService` chạy mỗi 6 giờ trên `/images/upload`,
`/images/processes` và mọi thư mục con của `/files` (trừ quarantine của
hard-delete). File không còn tham chiếu và đã quá 24 giờ được chuyển nguyên tử
vào `.managed-file-quarantine` (ngoài `wwwroot`). Worker đọc lại tham chiếu
ngay trước và sau khi chuyển; file được tham chiếu lại thì trả về chỗ cũ. File
trong quarantine chỉ bị xoá hẳn sau thêm 24 giờ và một lần kiểm tham chiếu nữa.
JSON tham chiếu lỗi, validate thất bại hoặc đường dẫn symlink/reparse-point làm
worker dừng phần xoá.

File đính kèm assignment của dự án còn được coi là đang tham chiếu cho tới khi có
`StorageDeletedAt`, kể cả metadata đã soft-delete chờ dọn. Xoá Design/Operational
Project đưa metadata và đường dẫn của chúng vào impact token và quarantine qua
durable operation; đường dẫn sai hoặc dùng chung chặn kế hoạch xoá.

---

<a id="77-permanent-aggregate-deletion"></a>

## 7. Xoá vĩnh viễn aggregate (Permanent Aggregate Deletion)

Hard delete là thao tác nghiệp vụ, không phải `DbSet.Remove`. Mọi root có nút xoá
cho người dùng phải theo hợp đồng dưới đây, kể cả bản ghi seed/demo, để không
xoá dở dang hoặc che giấu dữ liệu phụ thuộc.

### 7.1 Hợp đồng API

1. `GET /api/{resource}/{id}/deletion-impact` trả nhãn root, mã xác nhận, plan
   token tất định, tổng số ảnh hưởng, có được xoá hay không và các nhóm phụ thuộc:
   - `Delete`: dữ liệu thuộc aggregate, xoá cùng root.
   - `Unlink`: bản ghi độc lập hoặc tài nguyên ngoài, chỉ gỡ liên kết.
   - `Block`: phải xử lý sạch trước khi xoá root. Chỉ dùng cho dữ liệu sổ cái (thanh toán đã chốt, bút toán đã ghi, phiếu kho đã ghi sổ, kể cả của dự án khác trỏ tới dòng của dự án này), tệp chưa dọn được và dữ liệu của phân hệ khác.
     Mục `Block` mang `resolutionUrl` (đường dẫn `/admin/...`) tới trang xử lý nó; hộp
     thoại hiện liên kết "Đi tới nơi xử lý". Bảng khoá-tới-trang nằm ở
     `DeletionImpactResolutions`: thêm blocker mới thì thêm một dòng ở đó. Blocker
     chỉ gỡ được trên chính bản ghi thì không có liên kết.
     Khi cơ sở dữ liệu vẫn từ chối một lần xoá, thao tác bị huỷ với mã
     `hard_delete_blocked_by.{nhóm}` (nhóm đọc từ bảng trong lỗi khoá ngoại qua
     `UserRecordGroup`; chỉ nhóm này ra client, tên bảng chỉ nằm trong log).
     Xoá dự án ghi `AuditLog` cho dòng hợp đồng bị gỡ cùng BOQ
     (`contract.boq_lines_removed`), liên kết báo giá bị xoá (`quote.boq_revision_unlinked`),
     máy trả về kho (`equipment.returned_to_warehouse`, kèm một lần điều chuyển đã xác nhận trên thẻ máy) và lần điều chuyển mất liên kết
     (`equipment_transfer.project_unlinked`), kèm mã dự án; lần điều chuyển đang chờ bị huỷ và người nhận được báo.
2. `DELETE /api/{resource}/{id}` (body `ConfirmDeletionRequest`) gửi
   `planToken`, `confirmation` và `rowVersion` (bắt buộc khi root có optimistic
   concurrency).

Plan gồm mọi ID phụ thuộc có ý nghĩa nghiệp vụ, trực tiếp lẫn lồng nhau; thêm
hoặc bớt một con sau khi preview làm token cũ mất hiệu lực. Server tính lại
impact và tạo durable operation trong cùng một transaction serializable, commit,
rồi mới xử lý.

| Tình huống | Kết quả |
|---|---|
| Opportunity/Quote/Contract thiếu hoặc sai định dạng `rowVersion` | `400` |
| `rowVersion` cũ hoặc plan đã đổi | `409` |
| Sai mã xác nhận hoặc còn blocker | `400` |
| Hoàn tất cleanup ngoài, finalizer DB và purge quarantine | `204` |
| Durable operation còn pending/retry/cần xử lý tay | `202` kèm operation ID và trạng thái |

Request bị từ chối giữ nguyên root và phụ thuộc, không ghi audit. Client có thể
poll kết quả an toàn; operation chỉ chứng minh root đã xoá khi ở `Completed`.

### 7.2 Quy tắc thực thi

- Controller phân quyền và dịch kết quả sang HTTP. Service kiểm plan, xác nhận,
  concurrency và blocker. Service xoá của từng aggregate chịu thứ tự phụ thuộc
  và staging file.
- Khi có file local managed hoặc item Drive do NICON sở hữu, endpoint tạo
  durable operation (định danh GUID, không có FK tới root). Mỗi resource type +
  ID chỉ có một operation chưa xong.
- File local phải là đường dẫn host-relative dưới storage root riêng; được
  chuyển nguyên tử vào quarantine cùng volume trước mọi bước không đảo ngược.
- Chỉ xoá vĩnh viễn item Drive khi metadata chứng minh thuộc `InstanceId` NICON
  hiện tại, mọi app property kỳ vọng khớp, parent khớp (nếu có) và Drive xác
  nhận tài khoản đang kết nối sở hữu và được xoá. Item import, chia sẻ, không
  khớp hoặc không rõ nguồn là blocker. Item đã mất trên Drive coi như xoá thành
  công (idempotent).
- Đúng một audit thành công, do processor ghi trong cùng lần lưu đánh dấu
  `Completed`, sau finalizer và purge. Không audit lúc nhận request, lúc lỗi
  validate hay trước khi hoàn tất. Với hồ sơ đã lưu trữ (Lead, cơ hội, báo giá),
  `OldValue` của audit này ghi lý do, người và lúc lưu trữ, hạn khôi phục và trạng
  thái trước khi xoá.
- Root seed bị xoá ghi tombstone để seed không tạo lại: Opportunity theo đúng tên
  seed, Contract theo số `HD-SAMPLE-`, Survey theo mã `SV-SAMPLE-`, Tender theo mã
  `TD-SAMPLE-`, Capability Document theo đường dẫn managed khi mô tả bắt đầu
  `[SAMPLE_CAP]`. Seed lọc root và phụ thuộc trước khi chèn và bỏ qua tự phục hồi
  file Capability đã tombstone.
- Chính sách đồng bộ xoá Drive (hai chiều) nằm trong plan; đổi cấu hình làm plan
  cũ mất hiệu lực (xem [18.3](#183-google-drive-trên-iis)).

### 7.3 Quy tắc theo aggregate

| Root | Xoá cùng root | Gỡ liên kết, giữ lại | Chặn xoá |
|---|---|---|---|
| Operational Project | Dữ liệu sở hữu (gói công việc, cảnh báo vật tư, lịch thiết kế, link bản vẽ của task...) | CRM độc lập (Opportunity, Quote, Contract) cùng file local/Drive của chúng; chỉ metadata đồng bộ gắn dự án bị xoá | File Drive còn lại và file local không an toàn hoặc dùng chung ngoài dự án, có link tới trang chi tiết nguồn; RFQ |
| Tender | Upload checklist dưới `/files/tenders` (quarantine + purge) | Tham chiếu tới Capability Document | File checklist ngoài thư viện nằm ngoài `/files/tenders` |
| Quote | File dưới `/files/quotes`; replica Drive đủ điều kiện | Opportunity tham chiếu | Bất kỳ Contract nào tham chiếu |
| Opportunity | Activities, translations | Contract, Survey, Lead đã convert, Tender thắng | Quote; continuation opportunity |
| Contract | Milestones, attachments, appendices, file dưới `/files/contracts/`, care history, replica Drive đủ điều kiện | Design Project liên kết | Đường dẫn không an toàn/dùng chung; Contract là hợp đồng đủ điều kiện cuối cùng của Opportunity Won; quan hệ continuation hai chiều; reminder đang `Sending` |
| Survey | Checklist results, site conditions | Binding thư mục Drive ngoài | Survey Media chưa xoá qua luồng file riêng |
| Capability Document | Versions, file dưới `/files/capability/` | — | Đường dẫn không an toàn/dùng chung; tham chiếu từ checklist Tender (kể cả lịch sử evidence) |
| Customer | Contacts, activities, documents, translations, file dưới `/files/customers/{customerId}/` | Link metadata của Lead đã convert và Project Document | Opportunity, Tender, Contract, Design Project, Operational Project |
| Vendor | File hồ sơ năng lực managed | — | Contract, Vendor Rating, Payment Request, công việc thiết kế đang giao, giá đầu vào của nhà cung cấp, file dùng chung/không an toàn, RFQ |
| Work package | Xem [9.2](#92-gói-công-việc-phòng-ban-department-work-package) | | |
| User (tài khoản) | Thông báo, phiên đăng nhập, tài liệu cá nhân, vị trí người duyệt trong chuỗi báo giá | Dữ liệu chỉ ghi tên người đó (khóa ngoại `SetNull`) | Mọi bản ghi có khóa ngoại tới người dùng (người tạo, phụ trách, duyệt), gom theo nhóm nghiệp vụ; tài khoản của chính mình và Super Admin cuối cùng |

Chi tiết thêm:

- Xoá User đọc các khóa ngoại tới `users` từ mô hình EF (`UserReferenceScanner`), nên bảng mới
  được tính mà không sửa mã. `GET /api/users/{id}/deletion-impact` và
  `DELETE /api/users/{id}/hard` (body `ConfirmDeletionRequest`, mã xác nhận là email) theo hợp đồng ở 7.1.
  Lỗi: `USER_DELETE_CONFIRMATION_MISMATCH` (400), `USER_DELETE_PLAN_CHANGED` và
  `USER_DELETE_BLOCKED` (409). Không có xoá hàng loạt.
- Design/Operational Project dọn file local được quản lý ngay trong operation:
  mỗi đường dẫn hợp lệ thành item `LocalFile` (quarantine, finalizer, purge; lỗi
  thì khôi phục). Tài liệu dự án `Pending` hoặc `Failed` chưa có `DriveFileId` cũng đi
  theo cách này; khi `DeleteDriveFilesOnWebDelete` tắt, tài liệu `Synced` và tài liệu
  `Pending` hoặc `Failed` có `DriveFileId` cũng vậy (Drive không bị chạm). Khi cài đặt
  bật, tài liệu có bản sao Drive vẫn chặn; tài liệu đang xử lý hoặc xung đột luôn chặn.
  Tài liệu `Missing` (không còn trên Drive) luôn đi cùng dự án, kể cả khi bản ghi nguồn bị khóa; bảng ảnh hưởng
  có mục `operations.missingDriveDocuments` cảnh báo bản cuối trên máy chủ sẽ bị xóa. Tài liệu `Damaged` theo
  cài đặt như `Synced`. Tài liệu đã đồng bộ và không còn `LocalPath` (máy chủ đã dọn bản sao) chỉ xóa dòng dữ liệu.
  Tệp `SurveyMedia` của dự án (nguồn `ProjectDocumentSourceModule.Survey` không còn tính là
  tài liệu CRM độc lập) thành item `LocalFile`; tệp đang đồng bộ, là bằng chứng thi công (QA/QC, nghiệm thu khối lượng, gia hạn tiến độ, nguồn yêu cầu vật tư) hoặc có `DriveFileId`
  khi cài đặt bật thì chặn. `operations.surveyDriveFolders` thành `Unlink` khi cài đặt tắt.
  Xóa phiếu khảo sát (`SurveyHardDeleteHandler`) lập item `LocalFile` cho từng tệp và
  xếp hàng xóa tài liệu dự án nguồn qua `StageExistingManagedFileDeleteAsync`, như khi xóa
  một tệp. `construction.hseEvidenceLinks` là `Unlink`: bằng chứng HSE chỉ là đường dẫn. Đường dẫn không an toàn hoặc còn bản ghi ngoài phạm vi dùng
  chung vẫn chặn xoá. Replica Drive vẫn do service đồng bộ của module nguồn xoá
  qua luồng có quyền riêng. Sidecar xoá Drive thất bại vẫn
  là blocker; quản lý Operational Project có quyền có thể thử lại thủ công kể cả
  khi đã hết lượt tự động.
- Xoá Operational Project đưa cây thư mục dự án đã xác minh vào plan sau khi dọn
  file nguồn, kiểm kê cả item trong thùng rác. Replica trong thùng rác khớp
  instance, replica key và generation của tài liệu đã xoá được đưa vào plan
  trước thư mục cha; replica đã khôi phục khỏi thùng rác bị từ chối. Thư mục rỗng
  xoá trước root (kiểm lại rỗng khi thực thi). Nội dung không rõ, import, chia sẻ
  hoặc thư mục có file CRM độc lập chặn xoá. Drive lỗi thì root DB còn nguyên tới
  khi dọn xong. Operation xoá Design Project còn dang dở từ trước (không tạo mới được
  nữa, xem [12.4](#124-xoá-và-đóng-hồ-sơ-thiết-kế)) vẫn giữ thư mục dùng chung của
  Operational Project; binding Survey chưa migrate giữ hành vi unlink cũ.
- Sidecar project-document của Quote, `ContractAttachment`, `ContractAppendix`
  chỉ đủ điều kiện khi là binding CRM chính xác tới đường dẫn đã chuẩn hoá, sở
  hữu NICON ổn định, không conflict/processing lease, và hoặc đã sync đủ metadata
  sở hữu Drive, hoặc đã xoá xong không còn Drive file ID. Operation xoá replica
  bằng app property đã xác minh rồi giữ và kết thúc sidecar; finalizer không xếp
  hàng xoá Drive nền. Sidecar import, chia sẻ, mơ hồ, thiếu, không khớp, đang
  pending hoặc trùng định danh Drive chặn xoá.
- Scope quản lý Survey: `crm.surveys.manage.all`, người khảo sát được giao, người
  tạo survey, quản lý hoặc người tạo Operational Project.
- Huỷ convert Lead luôn giữ Customer, và chỉ xoá project mà lần convert đó mở
  khi impact plan của project chỉ còn đúng opportunity đó.
- Chỉ xóa vĩnh viễn Customer đã lưu trữ. Kế hoạch chặn Cơ hội, Gói thầu, Hợp đồng,
  Dự án thiết kế và Dự án nghiệp vụ còn liên kết, kể cả hồ sơ đã đóng. Hồ sơ đã
  chuyển từ Lead và tài liệu dự án giữ nguyên bản ghi sau khi gỡ liên kết.
  Tệp dùng chung hoặc chưa xác định được cách dọn an toàn chặn xóa.
  Nếu xóa Hợp đồng làm Cơ hội Thắng mở lại, hãy khôi phục Khách hàng trước.
- Resource có owner kiểm lại scope ở bước finalize.

### 7.4 Vòng đời durable operation

Trạng thái: `Preparing`, `Ready`, `Processing`, `Completed`, `Failed`,
`ManualActionRequired`, `Cancelled`.

1. Domain service kiểm quyền, xác nhận, concurrency, blocker và plan hiện tại
   rồi mới tạo operation.
2. Processor quarantine file local, rồi xoá vĩnh viễn các item Drive đã xác minh.
3. Resource handler đăng ký theo resource type chạy finalizer DB idempotent.
   Không dùng finalizer kiểu delegate vì không sống sót qua restart.
4. Processor purge quarantine, rồi ghi audit hoàn tất và đánh dấu `Completed`
   trong cùng một lần lưu.

Lỗi trước lần xoá Drive đầu tiên khôi phục file quarantine và có thể thử lại với
backoff thận trọng. Từ khi đã xoá Drive hoặc chạy finalizer, không rollback được
nữa: operation chỉ đi tiếp tới khi các bước idempotent còn lại xong. Sai sở hữu
hoặc hết lượt thử chuyển `ManualActionRequired`; operator xử lý blocker rồi chủ
động retry. Handler dùng operation ID làm idempotency key vì restart có thể xảy
ra sau commit DB nhưng trước khi item được đánh dấu xong.

Khi finalizer DB lỗi vì còn dòng tham chiếu tới root (lỗi khoá ngoại), hoặc plan
đã đổi, và chưa xoá item Drive hay dữ liệu nào, thử lại không sửa được vì token
plan cố định: processor khôi phục file, chuyển operation sang `Cancelled` với mã
`hard_delete_blocked_by_dependency`, `hard_delete_blocked_by.{nhóm}` hoặc `deletion_plan_changed` và không thử
lại. Một yêu cầu xoá mới cho cùng root cũng chuyển operation `Failed` hoặc
`ManualActionRequired` chưa xoá gì sang `Cancelled` (mã `superseded`). `Cancelled` không chặn yêu cầu xoá mới, nên người dùng mở lại hộp
xoá, xử lý phụ thuộc rồi xoá lại.

#### Triển khai lưu trữ Khách hàng

Dừng backend để API và worker cùng chuyển phiên bản. Sao lưu cơ sở dữ liệu
và `/files`. Ghi lại các tác vụ `Customer` chưa ở `Completed` hoặc `Cancelled`
và diễn tập trên bản sao trước khi triển khai.

Migration thêm `ArchivedAt` và `RestoreUntil` (`datetime2`), `ArchivedByUserId`
(`int`) và `ArchiveReason` (`nvarchar(500)`) vào `customers`. Cả bốn cột cho
phép `NULL`. Tạo chỉ mục trên `ArchivedByUserId` và khóa ngoại đến `users.Id`.
`ArchivedAt` là concurrency token trong EF. Bản ghi cũ giữ trong danh sách
Đang dùng.

Migration đưa mọi tác vụ xóa Khách hàng đang chờ xử lý thủ công về hàng đợi:

```sql
UPDATE dbo.hard_delete_operations
SET Status = N'Failed', NextAttemptAt = SYSUTCDATETIME(), AttemptCount = 0
WHERE ResourceType = N'Customer'
  AND Status = N'ManualActionRequired';
```

Worker quyết định từng tác vụ. Nếu dòng khách hàng không còn, worker hoàn tất
phần dọn tệp và nhật ký. Nếu khách hàng còn và chưa xóa gì, worker hủy tác vụ
và trả tệp về chỗ cũ. Nếu đã xóa một phần, tác vụ quay lại chờ xử lý thủ công.
Sau khi khởi động, kiểm tra các mã tác vụ đã ghi. Nếu tác vụ cần xử lý thủ công,
người yêu cầu dùng chức năng thử lại sau khi xử lý nguyên nhân.

Khi hạ phiên bản, dừng backend. Migration phải từ chối hạ phiên bản nếu còn
khách hàng đã lưu trữ hoặc tác vụ xóa Khách hàng chưa kết thúc. Nếu bị từ chối,
giữ phiên bản mới hoặc khôi phục cơ sở dữ liệu và tệp từ cùng bản sao lưu.
Khôi phục bản sao lưu sẽ bỏ các thay đổi phát sinh sau thời điểm sao lưu.

### 7.5 Frontend

- Dùng dialog dùng chung `DeletionImpactDialog`: tải preview, hiển thị số lượng
  và ví dụ theo nhóm, khoá nút xoá khi còn blocker, bắt gõ đúng mã xác nhận,
  poll operation và làm mới list/detail sau khi xong. Không xoá aggregate bằng
  nhiều lệnh API song song theo từng dòng.
- Blocker nghiệp vụ nên kèm URL danh sách ADMIN đã lọc (khi có) và link chi tiết
  cho các ví dụ; dialog mở ở tab mới để giữ preview. Link danh sách chỉ hiện khi
  còn blocker không có link chi tiết. Link chỉ để điều hướng; quyền ở trang đích
  theo RBAC của module đó.
- Nhãn hiển thị và nhãn phụ thuộc là content translation do backend seed đủ bốn
  ngôn ngữ.
- Xoá hàng loạt bị tắt trên các trang root cho tới khi có hợp đồng preview-and-
  confirm theo lô ở server.

### 7.6 Kiểm thử và phạm vi hiện tại

Integration test bao phủ phân quyền HTTP, model binding, độ chính xác preview,
plan cũ, xung đột row version, blocker, persistence, unlink và trạng thái không
đổi khi bị từ chối. Browser test chỉ cho render dialog, gõ xác nhận, hiển thị
blocker và làm mới UI.

Đã dùng luồng durable và dialog polling: Operational Project,
Lead, Customer, Tender, Quote, Opportunity, Contract, Survey, Vendor, Capability
Document. Các trang root khác phải được chuyển riêng trước khi coi hard delete
toàn repo hoàn tất. Quy tắc riêng cho hồ sơ thiết kế ở
[12.4](#124-xoá-và-đóng-hồ-sơ-thiết-kế), cho bản ghi con thi công ở
[13.1](#131-bố-cục-workspace-thi-công-frontend).

---

## 8. CRM, báo giá, đấu thầu và hợp đồng

Hầu hết controller có alias `/api/v1/...` cùng hành vi với `/api/...`.

### 8.1 Customer và Lead

`GET /api/contracts/{id}` trả thêm `projectSiteAddress`, `projectConstructionKind`, `projectBusinessSectorCode`, `projectSiteAreaM2` đọc từ dự án (không lưu bản sao); component `ProjectSiteDetails` dùng chung cho trang Dự án, form và tab Thông tin hợp đồng.

OperationalProject có `SiteAddress`, `ConstructionKind` (`NewBuild`/`Renovation`), `BusinessSectorCode` (cùng danh mục, mặc định lấy của khách hàng khi tạo) và `SiteAreaM2` (> 0); API không bắt buộc để tạo nhanh và chuyển Lead vẫn chạy, form Dự án bắt buộc cả bốn. Kiểm tra lĩnh vực dùng chung `BusinessSectors.CheckAsync`.

Customer có `BusinessSectorCode` (tuỳ chọn, mã master data `business_sector`, seed 35 lĩnh vực NICON trong `Seeds/master-data/defaults.json`) và `BusinessDetail` (tự nhập, tối đa 500 ký tự). Tạo hoặc đổi sang lĩnh vực phải đang bật; giữ nguyên lĩnh vực đã tắt vẫn lưu được. `GET /api/customers?businessSectorCode=` lọc theo lĩnh vực.

Customer doanh nghiệp có thêm `EnglishName` (≤ 200), `RepresentativeBirthYear` (từ 1900 đến năm nay theo múi giờ hiển thị) và `RepresentativeAddress` (≤ 500), đều tuỳ chọn (NICON dòng 23). Khách cá nhân luôn lưu null. Đổi người đại diện sẽ xoá năm sinh và địa chỉ: qua upsert contact thì luôn xoá; qua form sửa (đổi tên người đại diện) thì xoá giá trị được gửi lại y nguyên, giữ giá trị người dùng nhập mới. Năm sinh sai bị từ chối trước khi kiểm tra trùng và trước khi sửa liên hệ.

#### Nhóm khách hàng

`GET /api/customers` trả mã `group` trên từng dòng. Tham số `group` nhận
`NoOpportunity`, `Opportunity`, `Quoted`, `Signed` hoặc `ProjectCompleted`.
Máy chủ áp dụng phép kiểm tra tồn tại theo thứ tự FR-061 trong truy vấn
khách hàng. Phạm vi khách vẫn theo `crm.customers.view` và
`crm.customers.view.all`. Nhóm dùng toàn bộ hồ sơ chưa lưu trữ của khách
và chỉ trả mã nhóm.

`groupCounts` đếm đủ năm nhóm sau các bộ lọc khác, gồm cả `status`, trước
khi lọc `group`. `total` và phân trang áp dụng cả bộ lọc nhóm. API giữ
`relationshipStatus`, tham số `status` và cách đếm cũ của `statusCounts`.
Trang Khách hàng gọi cùng API và bộ lọc cho danh sách và từng trang xuất.

#### Lưu trữ và khôi phục Khách hàng

- `GET /api/customers` mặc định lấy khách hàng đang dùng. `archived=true` lấy
  khách hàng đã lưu trữ. Số đếm theo trạng thái theo cùng bộ lọc.
  `includeArchived=true` lấy cả hai nhóm để lọc hồ sơ liên quan.
- `POST /api/customers/{id}/archive` nhận `{ "reason": "Ngừng giao dịch" }`.
  Lý do dài 3 đến 500 ký tự sau khi bỏ khoảng trắng ở hai đầu.
  `POST /api/customers/{id}/restore` đưa khách hàng về danh sách Đang dùng.
  Cả hai trả `204` và ghi nhật ký trong cùng giao dịch. `restoreUntil` của
  Khách hàng là `null`. Khi đang có tác vụ xóa vĩnh viễn, yêu cầu khôi phục
  có thể trả `RECORD_PURGE_IN_PROGRESS`.
- Cả hai thao tác cần `crm.customers.view` và quyền `crm.customers.archive`
  hoặc `crm.customers.restore`. Quyền `crm.customers.purge` dùng cho bảng
  ảnh hưởng và lần xác nhận xóa. Phạm vi là người phụ trách hoặc người có
  `crm.customers.view.all`.
- Khi xác nhận xóa, gửi `rowVersion` từ bảng ảnh hưởng, `planToken` và mã
  `CUSTOMER-{id}`. Lưu trữ lại sau khi khôi phục làm kế hoạch cũ hết hiệu lực.
  Tác vụ đang xử lý trả `202` cùng mã tác vụ.
- `POST /api/customers/{id}/contacts` và `DELETE /api/customers/{id}/contacts/{contactId}`
  kiểm tra trùng khi số điện thoại chính của khách cá nhân thay đổi. Khi xóa liên hệ
  chính, máy chủ xét số của liên hệ còn lại có `id` nhỏ nhất. Nếu số mới trùng với
  khách cá nhân khác, kể cả khách đã lưu trữ, máy chủ trả `409` với
  `CustomerDuplicateResponse` (`field` là `Phone`) và giữ nguyên dữ liệu.
  Để tiếp tục, gửi lại yêu cầu với `duplicateOverrideReason` trong thân JSON
  (không để trống, tối đa 500 ký tự). `DELETE` vẫn nhận yêu cầu không có thân.
- Phản hồi trùng trả `existingCustomerArchived` và `existingCustomerPurgeBlocking`.
  Nếu người gọi không được xem khách hàng đã lưu trữ, phản hồi để mã và tên là
  `null`. Khi có cả khách đang dùng và đã lưu trữ cùng trùng, ưu tiên khách đang dùng.

`POST /api/customers/{id}/activities` nhận `occurredOn` (`DateOnly`, từ 01/01/2000 đến hôm nay) hoặc `occurredAt` (thời điểm; không kèm offset thì hiểu là UTC; không sau hiện tại, không trước 2000). `occurredOn` là hôm nay thì ghi thời điểm hiện tại; ngày trước đó lưu nguyên ngày ở cột `OccurredOn` (migration `AddCustomerActivityDateOnly`) và `OccurredAt` = 12:00 ngày đó theo múi giờ hiển thị trong Cài đặt để sắp xếp. Response trả `occurredOn`; timeline hiện đúng ngày đó, không có giờ, kể cả khi múi giờ hiển thị đổi sau này.

| Method | Route | Permission | Ghi chú |
|---|---|---|---|
| `GET` | `/api/customers/{id}/documents` | `crm.customers.view` | Customer trong scope owner |
| `GET` | `/api/customers/{id}/documents/{documentId}/content` | `crm.customers.view` | Xem hoặc tải, kể cả khi Khách hàng đã lưu trữ |
| `POST` | `/api/customers/{id}/documents` | `crm.customers.manage` | Chỉ tải lên cho Khách hàng đang dùng. PDF, Word, Excel, ảnh. Mỗi tệp tối đa theo `GET /api/site-settings/upload-limits/customers` (mặc định 20 MB, 1–100 MB); nhận `Idempotency-Key`, màn hình dùng một khoá cho mỗi cặp tệp và nhãn nên gửi lại sau khi mất phản hồi không tạo bản trùng |
| `DELETE` | `/api/customers/{id}/documents/{documentId}` | `crm.customers.manage` | Xóa metadata và tệp của Khách hàng đang dùng |

Metadata lưu ở `customer_documents`, file ở thư mục riêng của Customer.

Gán người đại diện pháp luật qua upsert contact được tuần tự hoá theo từng
Customer: gate trong process cho một instance, SQL application lock thuộc
transaction cho nhiều instance. Nhờ đó filtered unique index và bất biến "Company
luôn có đúng một contact đại diện pháp luật" giữ đúng khi hai người cùng thay.

`GET /api/contracts/{id}/source-leads` cần cả `crm.contracts.view` và
`crm.leads.view`, cộng scope đọc Contract (Contract không truy cập được trả
`404`). Scope Lead kiểm riêng: không có `crm.leads.view.all` thì chỉ trả Lead
giao cho người gọi; quyền Contract/dự án không mở rộng quyền Lead. Response là
mảng `{ id, name, convertedAt, archived }`: với Contract Upstream, lấy mọi Lead đã convert
có `ConvertedOpportunityId` = `Contract.OpportunityId`, `ConvertedCustomerId`
khớp và có `ConvertedAt`, sắp theo thời điểm convert rồi ID. Không chọn bừa một
Lead, không suy từ customer/project chung. Contract Downstream hoặc không có
Opportunity trả mảng rỗng. DTO không có thông tin liên hệ hay ghi chú nội bộ. Tab
thông tin Contract chỉ hiện mục này cho người có quyền xem Lead. Test:
`ContractSourceLeadsTests`, `admin-contract-source-leads.spec.ts`.

**Lưu trữ Lead, Cơ hội, Báo giá** (`002-crm-sales` FR-046 đến FR-052, #739). Ba resource `/api/leads`, `/api/opportunities`, `/api/quotes` dùng chung hợp đồng sau. Mọi thao tác cần thêm quyền `view` của module; ngoài phạm vi (không phụ trách và không có `view.all`) trả `404`.

| Request | Permission | Kết quả |
|---|---|---|
| `GET {resource}?archived=true\|false` | `view` | Mặc định `false`. Response có `archivedAt`, `archiveReason`, `restoreUntil` |
| `POST {resource}/{id}/archive` `{ reason }` | `archive` | `204`. Lý do 3 đến 500 ký tự (`400 RECORD_ARCHIVE_REASON_INVALID`); đã lưu trữ trả `409 RECORD_ALREADY_ARCHIVED`; còn hồ sơ liên quan (Báo giá: Hợp đồng hoặc gói việc phòng ban đang mở) trả `409 RECORD_ARCHIVE_BLOCKED` với `params.records`; đang chờ duyệt trả `409 RECORD_ARCHIVE_IN_APPROVAL`, email duyệt chưa gửi xong trả `409 RECORD_ARCHIVE_EMAIL_PENDING`, báo giá đang được gửi cho khách trả `409 RECORD_ARCHIVE_SENDING` |
| `POST {resource}/{id}/restore` | `restore` | `204`. `409 RECORD_RESTORE_EXPIRED`, `409 RECORD_PARENT_ARCHIVED`, `409 RECORD_PURGE_IN_PROGRESS` |
| `GET {resource}/{id}/deletion-impact`, `DELETE {resource}/{id}` | `purge` | Chỉ trên bản đã lưu trữ (`400 RECORD_NOT_ARCHIVED`). Body và kết quả `200`/`202` như [mục 7](#7-xoá-vĩnh-viễn-aggregate-permanent-aggregate-deletion) |

Lưu trữ và khôi phục Báo giá đã duyệt, đã gửi, khách đã duyệt hoặc từ chối, hoặc hết hạn cần thêm `crm.quotes.approve`. Mọi thao tác ghi trên bản đã lưu trữ, hoặc liên kết mới tới nó, trả `409 RECORD_ARCHIVED`. Giao diện gắn nhãn lên liên kết theo `LeadResponse.convertedOpportunityArchived`, `OpportunityResponse.wonQuoteArchived`, `DepartmentWorkPackageResponse.sourceQuoteArchived`, `ContractSourceLeadResponse.archived` và `ContactMessageResponse.leadArchived`. Mở lại gói việc có Cơ hội hoặc Báo giá nguồn đã lưu trữ cũng trả `409 RECORD_ARCHIVED`. Hạn khôi phục chụp lúc lưu trữ từ `SiteSettingsService.GetArchiveRetentionDaysAsync`. `LeadUnconvert` là ngoại lệ duy nhất xoá Cơ hội chưa lưu trữ: Cơ hội vừa tự tạo còn chưa có dữ liệu con (kể cả ghi chú và phiếu đánh giá). Báo cáo dự án không tính Báo giá đã lưu trữ. Migration `AddSalesRecordArchive` thêm cột lưu trữ cho ba bảng.

**Lưu trữ Khảo sát, Gói thầu, Hồ sơ năng lực.** `/api/surveys`, `/api/tenders` và `/api/capability-documents` dùng cùng bốn request ở bảng trên với quyền `crm.surveys.*`, `crm.tenders.*`, `crm.capability-docs.*` (`archive`, `restore`, `purge`). Vai trò đang có `manage` được cấp một lần `archive` và `restore`; `purge` mặc định chỉ SUPER_ADMIN và ADMIN, `DEPT_HEAD:CRM` bị từ chối trong `rbac-defaults.json`. Khảo sát giữ phạm vi của thao tác xóa; Gói thầu và Hồ sơ năng lực không giới hạn theo người phụ trách.

Mục Khách hàng mở tab được phép xem đầu tiên theo thứ tự `crm.customers.view`, `crm.leads.view`, `crm.opportunities.view`. Hai URL `/admin/leads` và `/admin/leads/:id` mở tab Lead; URL có ID mở thêm hồ sơ tương ứng. Các API `/api/leads` giữ quyền và phạm vi hiện hành.

Tạo hồ sơ năng lực, tải nhanh và thay tệp đều đọc `GET /api/site-settings/upload-limits/capability` khi gửi. `POST /api/capability-documents/upload` cần `crm.capability-docs.manage` và kiểm lại giới hạn đã lưu. Nếu tệp quá lớn, API trả `400` với mã `BUSINESS_FILE_TOO_LARGE`, thông báo dự phòng và `params` gồm `name`, `size`, `max` tính theo MB cho các giá trị dung lượng. Giao diện dịch thông báo bằng khóa `designFiles.tooLargeAskAdmin`.

- Chặn lưu trữ: Khảo sát khi có tệp đang đồng bộ (`Processing`) hoặc Cổng 1 liên kết đang chờ duyệt; Gói thầu khi đang chờ duyệt cổng, email duyệt chưa gửi xong hoặc còn gói việc phòng ban mở; Hồ sơ năng lực khi một Gói thầu `Preparing` chưa lưu trữ đã chọn nó. Gói thầu đã rời `Preparing` cần thêm `crm.tenders.mark-result`.
- Liên kết tới Cơ hội đã lưu trữ mang nhãn: danh sách và chi tiết Khảo sát trả `linkedOpportunityArchived`, chi tiết Gói thầu trả `wonOpportunityArchived`.
- Danh sách và chi tiết Khảo sát trả `archiveActions` với `canArchive`, `canRestore` và `canPurge` theo trạng thái lưu trữ, quyền và phạm vi. Endpoint thao tác vẫn kiểm tra lại. Worker xóa vĩnh viễn CRM kiểm tra lại quyền `view`, quyền `purge` và phạm vi trước khi xử lý.
- Cổng 1 chờ duyệt hoặc đã duyệt chặn mở lại và đổi cơ hội của Khảo sát đã hoàn thành với `400 SURVEY_GATE1_EVIDENCE` và `params.surveyCode`. Bước duyệt cuối trả `400 OPPORTUNITY_ASSESSMENT_SURVEY_REQUIRED` nếu thiếu Khảo sát đã hoàn thành và chưa lưu trữ. Kiểm tra dùng cùng giao dịch với bước duyệt.
- Đọc: `GET /api/tenders` mở từ báo cáo (đã nộp hoặc khoảng ngày) gồm cả bản lưu trữ. `GetReadinessAsync` không ghi mốc cho Gói thầu đã lưu trữ. Thử lại và xử lý xung đột Drive bằng tay kiểm tra Khảo sát nguồn trong cùng giao dịch ghi tệp.
- Xóa cứng dự án: khóa `operations.activeSurveys` và `operations.gateEvidenceSurveys` là `Block`, `operations.surveys` là `Delete`; mỗi Khảo sát đi cùng dự án có một dòng `survey.delete` mang ảnh chụp lưu trữ. Khảo sát đã hoàn thành của Cơ hội có Cổng 1 `Approved` không xóa cứng được. Đồng bộ Drive không nhận tệp Khảo sát khi việc xóa khảo sát hoặc dự án đó đang `Processing`.
- Migration `AddPreContractRecordArchive` thêm cột lưu trữ cho `Surveys`, `Tenders`, `CapabilityDocuments`.

### 8.2 Báo giá

Tài liệu báo giá lưu ở `quote_documents`, file ở
`nihomebackend/wwwroot/files/quotes/{quoteId}/`. API kiểm giới hạn tải của Báo giá
trong Cài đặt và quyền xem hồ sơ hiện tại, kể cả người được chọn duyệt.

| Method | Route | Permission | Mục đích |
|---|---|---|---|
| `GET` | `/api/quotes/{id}/documents` | `crm.quotes.view` | Danh sách tài liệu |
| `GET` | `/api/quotes/{id}/documents/{documentId}/content` | `crm.quotes.view` | Xem/tải |
| `POST` | `/api/quotes/{id}/documents` | `crm.quotes.manage` | Upload; mỗi tệp tối đa theo `GET /api/site-settings/upload-limits/quotes` (mặc định 20 MB, 1–100 MB) |
| `DELETE` | `/api/quotes/{id}/documents/{documentId}` | `crm.quotes.manage` | Xoá |
| `GET` | `/api/quotes/creation-options` | `crm.quotes.manage` | Khách hàng, bộ lọc dự án và Cơ hội đủ điều kiện |
| `POST` | `/api/quotes` | `crm.quotes.manage` | JSON để lập giá hoặc multipart để tạo báo giá Tệp |
| `POST` | `/api/quotes/{id}/link-project` | `crm.quotes.manage`, `crm.quotes.link-project` | Gắn Dự án cho báo giá Tệp Nháp hoặc Đã duyệt còn hạn |
| `POST` | `/api/quotes/{id}/customer-reject` | `crm.quotes.manage` | Ghi Không thành công từ Đã duyệt, Đã gửi khách hoặc Hết hạn |
| `GET` | `/api/opportunities?quoteEligibleOnly=true&search=...` | `crm.opportunities.view` | Bộ lọc Cơ hội cho bên gọi cũ |
| `GET` | `/api/quotes/{id}/email-preview` | `crm.quotes.send` | Xem trước email Suất đầu tư hoặc BOQ |
| `POST` | `/api/quotes/{id}/send` | `crm.quotes.send` | Gửi Suất đầu tư hoặc BOQ kèm tệp `.xlsx` |
| `GET` | `/api/quotes/{id}/export.xlsx?lang=vi` | `crm.quotes.view` | Workbook báo giá `vi`/`en`/`zh`/`ja` |
| `GET` | `/api/quotes/{id}/approval-chain` | `crm.quotes.manage` | Các bước của luồng `quotes|approve` kèm người duyệt hợp lệ mỗi bước |
| `POST` | `/api/quotes/{id}/withdraw-approval` | `crm.quotes.manage` | PendingApproval → Draft, kèm phiên bản báo giá |
| `GET` | `/api/quotes/{id}/approval-candidates` | — | Người duyệt hợp lệ của bước 1 (client một bước) |
| `POST` | `/api/quotes/{id}/approval-email-preview` | `crm.quotes.manage` | Xem trước email duyệt |
| `POST` | `/api/quotes/{id}/submit` | `crm.quotes.manage` | Draft → PendingApproval |
| `POST` | `/api/quotes/{id}/approve`, `/reject-internal` | `crm.quotes.approve` | Chỉ người duyệt được chọn; người lập, người gửi và người phụ trách bị `QUOTE_APPROVAL_AUTHOR`. `reject-internal` bắt buộc `note` (lý do) |
| `GET` | `/api/quotes/{id}/project-boq` | `crm.quotes.view` + scope | BOQ dự án đã duyệt mới nhất cho Sales |

### Chọn Cơ hội và tạo báo giá

Gọi `/api/quotes/creation-options` để lấy `customers` theo phạm vi lập Báo giá và
phạm vi đọc Khách hàng. Danh sách chỉ gồm khách chưa lưu trữ, tối đa 50 khách xếp theo tên; truyền `search` để tìm theo tên. Truyền `customerId`
để lấy `projects` và mọi `opportunities` đủ điều kiện của khách. Truyền thêm `projectId`
để lọc theo dự án. `opportunityId` cho phép lấy khách và dự án từ Cơ hội đủ điều kiện
khi mở liên kết tạo từ Cơ hội.

Máy chủ dùng `crm.quotes.view.all` để xét Cơ hội ngoài phạm vi phụ trách.
Khi danh sách trống, `emptyReason` có thể là `gateRequired`, `projectRequired`, `noOpportunity` hoặc `scope`. `blockers` chỉ nêu hồ sơ
mở được theo `crm.opportunities.view` và phạm vi chi tiết Cơ hội.

Với JSON, `POST /api/quotes` nhận `customerId` và `operationalProjectId` tùy chọn. Máy chủ khóa ghi
và đọc lại phạm vi, khách, dự án, lưu trữ, giai đoạn và Cổng 1 trong cùng giao dịch.
Cơ hội phải thuộc một dự án của khách. Máy chủ từ chối nếu mã khách hoặc mã dự án
đã gửi khác hồ sơ hiện tại. Cơ hội Thắng được lập một báo giá khi chưa có báo giá thắng.
Bên gọi cũ có thể bỏ qua hai trường mới.

Form gửi `draftOnly: true` để tạo bản nháp giá trị 0 và bỏ qua `method`.
Lần cập nhật giá đầu tiên qua
`PUT /api/quotes/{id}` bắt buộc chọn `method` và một input price offer đã duyệt,
còn hạn, cùng dự án (riêng phương thức BOQ xem [10.6](#106-báo-giá-boq)). Hợp đồng
tạo kèm giá cũ vẫn dùng được. Gửi lại `Idempotency-Key` trả kết quả tạo ban đầu.

Với multipart, gửi `Idempotency-Key`, `customerId` và `file`. `operationalProjectId`,
`projectNameText` và `opportunityId` tùy chọn. `GET /api/quotes/creation-options?method=File`
trả lựa chọn theo phạm vi và cảnh báo cơ hội đang mở chưa chọn. `PUT` báo giá Tệp giữ
giá trị khi trường vắng mặt. Null xóa trường tùy chọn, đặt VAT và giá trước thuế về 0.
Gửi duyệt cần một tệp chính, loại báo giá, giá trước VAT dương, chi phí dự kiến và hạn còn hiệu lực.

Khi chờ duyệt, mọi thay đổi tệp bị khóa. Mỗi lượt gửi lưu phiên bản báo giá, danh sách tệp,
số tiền và người duyệt trong `EvidenceJson`. Tệp đã vào lượt gửi được giữ để tải lại.
Thay tệp chính sau duyệt mở Nháp mới. Phiên bản đổi giá hoặc loại phải có tệp chính mới
trước khi gửi lại. Thêm tệp đính kèm sau duyệt giữ trạng thái và phiên bản.

Hợp đồng có thể dùng báo giá Tệp đã duyệt còn hạn trên cùng khách hàng, dự án và Cơ hội
nếu có. Khi ký, máy chủ kiểm lại báo giá, bản scan hợp đồng và rà soát Tài chính đúng phiên bản.
Ký hợp đồng ghi trạng thái Đã chốt. Hủy hoặc xóa hợp đồng đã ký cuối cùng mở lại theo FR-045.

Duyệt nội bộ theo luồng `quotes|approve` ở `/admin/workflows` (`QuoteApprovalChain`; không
có luồng đang bật thì chuỗi dự phòng `QuoteApprovalChain.Default` gồm hai bước Trưởng bộ phận Kinh doanh (24 giờ) và Ban Giám đốc (48 giờ), bằng
luồng seed; báo giá cũ không có `ApprovalStepsJson` vẫn dùng `QuoteApprovalChain.DefaultApproverRole`
= `DEPT_HEAD:PROCUREMENT`, theo xác nhận 05/12/2026):

- Người của một bước là người đang hoạt động thuộc vai trò hoặc nhóm vai trò của bước đó, cùng
  `crm.quotes.view` + `crm.quotes.approve`; vai trò theo phòng (Trưởng bộ phận) chỉ tính cho
  người thuộc phòng đó. Quyền `crm.quotes.approve` cũng cho
  `extend-validity` mọi báo giá (không giới hạn theo phạm vi bản ghi).
- Người lập (`CreatedByUserId`), người gửi duyệt và người phụ trách báo giá (`Quote.OwnerUserId`) bị loại khỏi ứng viên mọi
  bước (`ChainAsync`, `CandidatesAsync`) và không quyết định được: `approve`, `reject-internal`
  và `QuoteApproverMayDecide` từ chối với `400 QUOTE_APPROVAL_AUTHOR`, kể cả khi họ được chọn từ
  trước (báo giá chờ từ trước đợt này). Báo giá chờ không đổi được người phụ trách. Mục Chờ tôi duyệt
  (`PendingApprovalService.QuotesAsync`) đặt `OtherAuthors = [OwnerUserId, CreatedByUserId]` nên không liệt kê, và duyệt thay không áp cho họ.

- `approval-chain` trả từng bước với user đang hoạt động thuộc vai trò hoặc nhóm vai trò của bước, có
  `crm.quotes.approve`, `crm.quotes.view`, email hợp lệ, khác người gọi và khác người phụ trách báo giá. Mỗi bước
  một người, do người gửi chọn.
- `approval-email-preview` và `submit` nhận `approverUserIds` (một người cho mỗi bước cần
  chọn, theo thứ tự; `approverUserId` vẫn nhận cho chuỗi một bước). Server dựng chuỗi, từ
  chối khi bước không có ai hợp lệ, thiếu/thừa người hay một người ở hai bước, rồi ghim
  chuỗi vào `Quote.ApprovalStepsJson` + `ApprovalStepIndex` (tên, role, hạn giờ, người
  duyệt, lúc bắt đầu/quyết định). Đổi luồng sau đó không đổi chuỗi đã ghim. Báo giá chờ
  duyệt trước migration `AddQuoteApprovalChain` có cột rỗng: một bước, mã
  `DEPT_HEAD:PROCUREMENT` (tham chiếu vai trò cũ, chỉ người đã được chọn quyết định).
- `approve` của bước chưa cuối giữ `PendingApproval`, ghi `DecidedAt`, chuyển
  `ApprovalApproverUserId` sang người bước sau và xếp hàng email yêu cầu cho họ trong cùng
  lần lưu (thông báo in-app qua `quote.approval-requested`), nhật ký ghi `ApproveStep`;
  bước cuối chuyển `Approved`, ghi `Approve` và gửi email quyết định cho người trình.
  Một quy tắc "còn duyệt được" (`IQuoteApprovalEmailService.CanDecideAsync`, kiểm nhiều người
  trong số truy vấn cố định qua `IPermissionService.FilterByRolePermissionsAsync`): đang hoạt
  động, đúng role đang bật, có grant role `crm.quotes.view` + `crm.quotes.approve`. Cờ của người
  đang giữ dùng role của bước hiện tại, hoặc Trưởng phòng Cung ứng khi không có bước hợp lệ,
  như khi duyệt và rút lại. Quy tắc này dùng cho quyền quyết định, chuyển bước,
  cờ `available` và kiểm tra hàng chờ email; danh sách ứng viên lúc gửi cần thêm email
  hợp lệ. Trước khi chuyển, người bước sau phải còn duyệt được; không thì 400
  `QUOTE_NEXT_APPROVER_UNAVAILABLE` và báo giá ở nguyên bước hiện tại. `reject-internal` ở
  bước nào cũng về `Draft` và xoá chuỗi; `note` bắt buộc sau khi cắt khoảng trắng (thiếu thì
  `400 QUOTE_RETURN_REASON_REQUIRED`, báo giá, chuỗi và lịch sử không đổi; tối đa 2000 ký tự). Lý
  do vào `QuoteApprovalLog`. Sau khi lưu, server tạo một thông báo InApp `quote.returned` cho
  người gửi duyệt (đọc `SubmittedByUserId` trước khi bị xoá; biến mã báo giá, người trả lại, lý
  do, link; ADMIN sửa ở `/admin/notifications`); `withdraw-approval` không gửi thông báo này. Người gọi phải là người của bước hiện tại, còn giữ
  role của bước; người bước sau gọi sớm nhận `QUOTE_APPROVAL_NOT_YOUR_TURN`.
- `GET /api/quotes/{id}` của báo giá đang chờ trả `approvalSteps[].available` cho các bước chưa
  duyệt và `approvalApproverAvailable` cho người đang giữ báo giá. Khi người đang giữ không
  còn đủ điều kiện, nút duyệt bị khóa.
- Báo giá `PendingApproval` không sửa được: `PUT /api/quotes/{id}` trả `400
  QUOTE_PENDING_LOCKED`. Người có `crm.quotes.manage` (chủ báo giá, hoặc `view.all`) gọi
  `withdraw-approval` kèm `rowVersion` (bắt buộc) bất cứ lúc nào để về `Draft` (xoá chuỗi,
  nhật ký `WithdrawApproval`, ghi chú tuỳ chọn). Phiên bản được so trước
  (`CrmConcurrency.EnsureMatches`): trang cũ nhận 409 để tải lại.
- Người lập (`CreatedByUserId`), người gửi và người phụ trách không có trong danh sách ứng
  viên và không quyết định được. `approve`, `reject-internal` của người không đọc được báo giá
  trả 404 như khi mở báo giá.
- Duyệt hoặc từ chối một báo giá không còn `PendingApproval` (trang cũ) trả
  `QUOTE_APPROVAL_NOT_PENDING`, trước khi xét vai trò.
- Người có tên trong chuỗi (trước, đúng hoặc sau lượt) đọc được báo giá, `project-boq`,
  `versions`, danh sách và nội dung tài liệu, và thấy nó trong danh sách dù không có
  `crm.quotes.view.all`. Người trong chuỗi nằm ở bảng `quote_chain_approvers` (QuoteId,
  UserId; unique, index theo UserId): ghi khi gửi duyệt (`QuoteApprovalChain.SetApproversAsync`),
  xoá cùng lúc chuỗi kết thúc (từ chối, rút lại, phiên bản mới; `ClearApproversAsync`), giữ sau
  khi Đã duyệt. Đọc qua `QuoteApprovalChain.CanReadAsync`; danh sách lọc bằng
  `ChainApprovers.Any(...)`, có index. Migration `AddQuoteChainApprovers` điền bảng từ
  `ApprovalStepsJson` của báo giá đã gửi (bỏ người dùng không còn). Xoá cứng người dùng xoá các
  dòng của họ. Sửa, gửi khách, xoá và tải lên/xoá tài liệu vẫn chỉ dành cho chủ báo giá.
- Lưu luồng đang bật (`WorkflowConfigService.ValidateAsync`) bị từ chối khi bước thiếu tên
  (`WORKFLOW_STEP_NAME_REQUIRED`), không có vai trò hay nhóm vai trò nào (`WORKFLOW_STEP_ROLES_REQUIRED`) hoặc
  chọn vai trò không dùng để duyệt (`WORKFLOW_STEP_ROLE_INVALID`). Bước nào chưa có ai đủ điều kiện hiện ở `stepIssues` và
  chặn lúc gửi duyệt (`QUOTE_APPROVAL_STEP_NO_APPROVER`, `params.step` và `params.stepName`).
- Mọi luồng lưu qua `WorkflowConfigService.ValidateAsync` có tối đa `MaxApprovalSteps` = 3 bước
  (Lập → Kiểm tra → Phê duyệt, người lập không tính); vượt thì `400 WORKFLOW_TOO_MANY_STEPS`
  (`params.max`, `params.count`). Ngoại lệ: `tenders|advance-stage` (`TenderStageFlow`), mỗi bước ứng
  với một bước gói thầu. Luồng đã lưu với hơn 3 bước không bị đổi; giới hạn chỉ áp khi lưu.
  Seed `tenders|submit` là Trưởng bộ phận Kinh doanh → Ban Giám đốc.
- Seed `contracts|sign`: bước 1 "Pháp chế hoặc Kế toán soát xét" (vai trò Phụ trách pháp lý và Kế toán; người
  gửi chọn một người, người đó duyệt xong là hết bước), bước 2 Trưởng phòng Kinh doanh, bước 3 Ban Giám đốc.
  Điều này khác quy định cũ NICON D1 (Pháp chế và Kế toán cùng duyệt); chủ sản phẩm đã đổi (18/12/2026), xem
  `specs/002-crm-sales/spec.md` FR-016.
- Tắt luồng thì không bị kiểm, để admin tắt được luồng đang hỏng. Danh sách và chi tiết luồng
  đang bật trả `stepIssues` (`RoleMissing` khi vai trò đã chọn không còn, `NoHolder` khi chưa ai
  thuộc các vai trò của bước và mở được hồ sơ).
- Lỗi chặn của chuỗi duyệt trả `{ message, code, params }`: `message` tiếng Việt cho log và
  audit; frontend dịch theo `code` qua bảng duy nhất `CODED_ERRORS` trong `src/lib/apiError.ts`
  (cả `extractApiError` lẫn `getUiError`), vai trò lấy từ `params.roleLabelKey`. Các mã:
  `QUOTE_APPROVAL_NOT_PENDING`, `QUOTE_APPROVAL_STEP_NO_APPROVER`, `_STEP_UNCHOSEN`,
  `_STEP_INVALID_APPROVER`, `_CHAIN_CHANGED`, `_PERSON_TWICE`, `_NOT_YOUR_TURN`,
  `_NOT_CHOSEN`, `_ROLE_LOST`, `QUOTE_NEXT_APPROVER_UNAVAILABLE`,
  `QUOTE_PENDING_LOCKED`, `QUOTE_APPROVAL_AUTHOR` (người lập, người gửi hoặc người phụ trách
  quyết định, HTTP 400, `quotes.error.author`), `QUOTE_RETURN_REASON_REQUIRED` (trả lại thiếu lý
  do, HTTP 400, `quotes.error.returnReasonRequired`), `WORKFLOW_STEP_ANY_MEMBER_NOT_ALLOWED`
  (`*:PHÒNG` ngoài luồng báo giá, `workflow.error.anyMemberNotAllowed`) và hai mã
  `QUOTE_WORKFLOW_*` ở trên. Lỗi theo bước của đích `*:PHÒNG` kèm `params.departmentLabelKey`
  để thông báo nêu tên phòng. Thân lỗi dựng chung
  ở `Infrastructure/CodedErrorBody`.
- `approval-email-preview` trả To (người duyệt bước 1),
  subject/HTML đã render, các CC hợp lệ, `emailEnabled` và `previewToken` 15 phút. CC là thành
  viên đang hoạt động của dự án có quyền xem báo giá (owner hoặc
  `crm.quotes.view.all`).
- `submit` cần cùng approver, row version và token; server render và kiểm lại báo
  giá, người nhận, CC, template, token rồi đổi trạng thái và xếp hàng dòng
  `approval_emails` (`quote.approval-requested`) trong một lần lưu. Chỉ người duyệt đó (không phải người
  trình hay người phụ trách) gọi `approve`/`reject-internal`.
- Email quyết định (`quote.approved`, `quote.rejected`) gửi người trình, CC người
  quyết định và nhóm dự án; worker chung kiểm lại người nhận ngay trước khi gửi,
  đổi thì `NeedsAction` (`EMAIL_RECIPIENT_CHANGED`).
- Báo giá đang chờ duyệt mà chưa có approver cần đối soát nghiệp vụ thủ công.

Gửi cho khách: `send` cần `toEmail`, `subject`, `body`, `languageCode`,
`rowVersion`. Chỉ `crm.quotes.manage` được sửa subject/body; người gửi có quyền
được đổi sang địa chỉ hợp lệ khác (hệ thống không xác minh chủ hộp thư). Body
phải là HTML an toàn; dialog preview trong iframe cô lập. Gửi thành công mới ghi
`SentToCustomer`; SMTP lỗi giữ `Approved`. Request chỉ đổi trạng thái không gửi
email. Chưa có outbox bền cho luồng này: gửi xong mà gặp xung đột trạng thái thì
phải đối soát tay. Điều kiện Finance trước khi gửi ở
[9.3](#93-kiểm-soát-liên-phòng-trước-hợp-đồng). Workbook xuất có ô ngày/số đúng
kiểu; báo giá Draft hoặc Pending ghi là sơ bộ.

### 8.3 Đấu thầu

`POST /api/tenders` yêu cầu `customerId` và `name`. Dự án, ngày nhận hồ sơ mời thầu,
ngày mở thầu, hạn nộp và ghi chú là tùy chọn khi tạo. `PUT` giữ trường vắng mặt.
Null xóa trường tùy chọn còn sửa được, gồm người phụ trách. Hạn đã nhập không được xóa.
Tham chiếu, nguồn, người tiếp nhận và URL từ gói cũ chỉ đọc. Tệp tải lên lưu kích thước,
loại nội dung và SHA-256. Khi có hạn, nhắc người phụ trách hoặc người tạo nếu chưa giao.

Checklist hồ sơ:

- Bảy dòng chuẩn (bản vẽ thầu mặc định là tuỳ chọn), không xoá được. Có thể thêm
  dòng riêng của gói, đánh dấu bắt buộc theo thư mời, hoặc đặt dòng tuỳ chọn là
  `NotApplicable` kèm lý do.
- Chỉ dòng `TemplateCode=capability` gắn Capability Document có sẵn (bắt buộc
  `CapabilityDocumentId`, từ chối upload trực tiếp); dòng khác chỉ nhận upload
  trực tiếp vào `wwwroot/files/tenders/`. Lúc nộp kiểm lại bất biến này.
- Mỗi dòng trỏ tới revision bằng chứng hiện tại và giữ mọi revision cũ. Thêm bằng
  chứng mới reset xác minh của dòng.
- Dòng mới chọn `sectionCode` đang bật trong `tender_plan_section`. `crm.tenders.manage`
  giao cho người đang hoạt động có `crm.tenders.view` và `work.packages.progress`.
  Người được giao dùng hai quyền đó để cập nhật tới `Done` và tải tệp của dòng mình.
- Dòng bắt buộc cần tệp hợp lệ và xác nhận. Người xác nhận khác người hoàn thành và
  người tải tệp hiện tại. Thay tệp giữ lịch sử và ngày hoàn thành, đưa dòng về `Done`.
- Capability Document hoặc version còn được dòng hiện tại hay lịch sử bằng chứng
  tham chiếu thì không xoá được.
- Upload trực tiếp thất bại (Tender/dòng không còn, terminal, lỗi lưu, copy dở)
  thì xoá file vừa ghi.
- Sau `Submitted` vẫn làm tiếp checklist cho lần nộp bổ sung; `Won`, `Lost`,
  `Cancelled` khoá hoàn toàn.

Kế hoạch dự thầu dùng `DepartmentWorkPackage` với `SourceTenderId`,
`Purpose=TenderPlanning`, mỗi phòng chủ trì một gói (quy tắc ở
[9.3](#93-kiểm-soát-liên-phòng-trước-hợp-đồng)). Gói chỉ `Completed` khi mọi task
`Verified`. Cổng 2 và nộp thầu kiểm tất cả nhóm đã giao và chưa hủy đều đã hoàn thành.
Gói chưa giao nhóm nào qua điều kiện nhóm. Mốc kế hoạch sẵn sàng theo dõi thêm
người làm và hạn của dòng bắt buộc. Cập nhật kế hoạch giữ
ngày bắt đầu/kết thúc, hạn nộp và khoảng ngày của task không huỷ. Kết quả `Won`,
`Lost`, `Cancelled` khoá sửa/mở lại gói, giao task, tiến độ và xác minh qua API
work-package chung; capability flag trả read-only. Dữ liệu cũ `Purpose=General`
có `SourceTenderId` vẫn đọc và qua gate được, ghi mới phải dùng `TenderPlanning`.

Khi gói đang chuẩn bị và có dự án, người có `crm.tenders.manage` và `work.packages.manage`
trong phạm vi có thể tạo nhóm `TenderPlanning`. Nếu gói có hạn nộp, ngày kết thúc
nhóm phải nằm trong hạn đó.

Năm API ghi checklist nhận `If-Match` chứa `Tender.RowVersion` và trả `ETag` mới.
Token thiếu hoặc sai định dạng trả 400. Token cũ trả 409. Cổng 2 khóa thay đổi dòng
bắt buộc từ lúc gửi bước đầu đến khi duyệt cuối hoặc trả lại, kể cả giữa hai bước.
Nếu dòng bắt buộc đổi sau duyệt và trước nộp, giao dịch xóa cả hai quyết định Cổng 2
và ghi `tender.gate-two.reset`. Quy tắc xét cờ bắt buộc cả trước và sau thay đổi.

Nộp thầu tạo snapshot `TenderSubmission` đánh số, bất biến: revision và checksum
bằng chứng, nội dung dự toán đã duyệt, kế hoạch đã hoàn thành (metadata, task
WBS/nội dung/người/ngày/tiến độ/xác minh/CC/phụ thuộc; snapshot kế hoạch
`SchemaVersion` 1 còn có nguồn lực, từ 2 thì không vì trường đã bị xoá), Finance review
đã duyệt (checklist, phát hiện, quyết định, người, phiên bản concurrency), kênh
nộp, mã biên nhận, người và thời điểm. Field snapshot chỉ cộng thêm, trừ khi trường
nguồn bị xoá hẳn thì tăng `SchemaVersion`; snapshot cũ
thưa không backfill từ dữ liệu hiện tại. `SubmittedAt` đầu tiên bất biến. Backfill
chỉ tạo snapshot `LegacyUnknown` khi có audit `tender.transition` thành công
chứng minh lần Submitted (dùng thời điểm audit); không suy từ `UpdatedAt`.
Lần nộp mới lưu cả dòng tùy chọn, kèm phần, người làm, hạn và ghi chú ở từng dòng.

Migration `CrmQuoteFileAndTenderPlan` từ chối hạ phiên bản nếu còn báo giá Tệp,
báo giá chưa gắn Cơ hội hoặc gói thầu chưa có hạn nộp. Trước khi hạ phiên bản,
sao lưu cơ sở dữ liệu và xử lý các bản ghi đó theo quyết định nghiệp vụ.

| Method | Route | Permission | Mục đích |
|---|---|---|---|
| `GET` | `/api/tenders/assignee-options` | `crm.tenders.manage` | User có thể nhận việc checklist |
| `POST` | `/api/tenders/{id}/checklist` | `crm.tenders.manage` | Thêm dòng riêng khi Preparing |
| `DELETE` | `/api/tenders/{id}/checklist/{itemId}` | `crm.tenders.manage` | Xoá dòng riêng còn trống |
| `PATCH` | `/api/tenders/{id}/checklist/{itemId}` | Quản lý gói hoặc người được giao có quyền tiến độ | Sửa dòng hoặc cập nhật tiến độ theo quyền |
| `POST` | `/api/tenders/{id}/checklist/{itemId}/upload` | Quản lý gói hoặc người được giao có quyền tiến độ | Tải tệp mới |
| `POST` | `/api/tenders/{id}/checklist/attach-from-library` | Quyền ghi dòng và `crm.capability-docs.view` | Gắn tài liệu năng lực đang dùng |
| `GET` | `/api/tenders/{id}/checklist/{itemId}/content` | `crm.tenders.view` | Xem/tải file của dòng |
| `POST` | `/api/tenders/{id}/invitation-documents` | `crm.tenders.manage` | Upload tài liệu mời thầu có checksum |
| `GET` | `/api/tenders/{id}/readiness` | `crm.tenders.view` | Blocker kế hoạch, hồ sơ, dự toán, Finance; ghi mốc đạt lần đầu |
| `POST` | `/api/tenders/{id}/submit` | `crm.tenders.submit` | Bắt buộc idempotency key, kênh, concurrency token, mọi gate |
| `POST` | `/api/tenders/{id}/transition` (`Submitted`) | `crm.tenders.submit` | Trả `400`; mọi client phải dùng `/submit` |
| `POST` | `/api/tenders/{id}/mark-won` | `crm.tenders.mark-result` | Xem dưới |

`mark-won` nhận hoặc `opportunityId` (của cùng Customer) hoặc
`createOpportunity: true`, không được cả hai (`400`). Tạo mới thì trong cùng
transaction mở Opportunity ở `Negotiation`, giá trị bằng `GrandBidTotal` của
revision dự toán đã duyệt mới nhất, trên Operational Project sẵn có của Tender;
không tạo root dự án thứ hai. Tạo hợp đồng vẫn là thao tác riêng sau đàm phán.

Thống kê tỷ lệ trúng thầu: `GET /api/tenders/statistics`,
`/api/tenders/report-customers`, `/api/tenders/report-preparers`
(`crm.tenders.view`; hai route sau trả lựa chọn đã dùng, kể cả người chuẩn bị cũ,
không cần quyền quản lý user).

- `fromDate`/`toDate` tuỳ chọn nhưng phải đi cặp, đúng thứ tự, ISO date, tính trọn
  ngày theo múi giờ công ty; `fromDate` sau `0001-01-01`. `customerId`,
  `preparerUserId` là số nguyên dương. Sai thì `400`. List nhận cùng bộ lọc và
  `submittedOnly=true` để đối soát.
- Cohort: `TenderReporting.FirstSubmissions` chọn `TenderSubmission.Sequence == 1`
  trong kỳ (UTC half-open), mỗi Tender một lần, kể cả `LegacyUnknown`.
  `winRate = 100 * Won / cohort`, làm tròn 2 chữ số, null khi rỗng. Đang chờ kết
  quả và huỷ sau khi nộp vẫn ở mẫu số; huỷ trước khi nộp thì không. Bộ lọc
  status/search/phân trang của list không đổi mẫu số. Dùng trạng thái hiện tại nên
  cohort cũ có thể đổi khi có kết quả; KPI dùng cùng selector, snapshot đã khoá
  không đổi.
- Response: `submittedCount`, `wonCount`, `lostCount`, `pendingCount`,
  `cancelledCount`, `winRate`, `calculatedAt` (UTC), `missingSubmissionCount`
  (bản ghi Submitted/Won/Lost hoặc huỷ có `SubmittedAt` nhưng thiếu sự kiện nộp
  đầu, không gán kỳ được; loại ra và công bố, không bịa ngày).
- Test: `TenderStatisticsControllerTests`, `SampleCrmDataSeederTests`,
  `admin-tender-statistics.spec.ts`.

### 8.4 Hợp đồng: tạo, nguồn và trạng thái

- Hợp đồng mới luôn `Draft`; create/update từ chối mọi cách vượt state machine.
  Đổi trạng thái chỉ qua `POST /api/contracts/{id}/transition`, trừ hai bước đóng hợp
  đồng bên dưới.
- Hợp đồng bán ra (`Upstream`) và mua vào (`Downstream`) chỉ sang Signed từ Approved (ma trận
  phê duyệt PRD v2 mục 4, sheet dòng 8); Draft → Signed trả `400` `CONTRACT_REVIEW_REQUIRED`
  và không đổi gì. Chuỗi duyệt hợp đồng mua vào: workflow `contracts` + `purchase-within-limit`
  hoặc `purchase-over-limit`, chọn lúc gửi theo `SiteSettings.ProcurementApprovalLimit`
(đổi sang VND bằng `UsdVndRate`); chưa cấu hình thì mặc định bước đầu là Trưởng bộ phận Cung ứng, rồi PM của dự án
(có hạn mức và trong hạn mức) hoặc Ban Giám đốc (vượt hạn mức hoặc hạn mức trống) (`ContractReviewService`).
  Mức trần BOQ (#643): khi gửi duyệt hợp đồng mua vào loại `Supply` hoặc `Subcontract` có `OperationalProjectId`,
  `IContractBoqCeilingService` so từng dòng với BOQ thực hiện đã duyệt hiện hành của dự án (khớp theo `ItemCode` qua
  `BoqLineage`). Vượt là đơn giá lớn hơn `BudgetUnitPrice` (đổi sang VND bằng `UsdVndRate`) hoặc khối lượng dòng này cộng
  khối lượng cùng mã ở mọi hợp đồng mua vào khác của dự án (trừ `Cancelled`, kể cả Draft) lớn hơn khối lượng BOQ. Mã đã
  bị bỏ khỏi BOQ hiện hành tính khối lượng bằng 0 (`RemovedFromBoq`); dòng BOQ có khối lượng nhỏ hơn hoặc bằng 0 và dự án
  chưa có BOQ đã duyệt thì không kiểm. Chế độ ở `SiteSettings.ContractBoqCeilingMode` (`Warn` mặc định, `Block`;
  `GET/PUT /api/site-settings/contract-boq-ceiling`, `system.settings.view/manage`, lỗi `CONTRACT_BOQ_CEILING_MODE_INVALID`).
  `Block` làm `ContractReviewService.SubmitAsync` trả `400 CONTRACT_BOQ_CEILING_EXCEEDED` (hợp đồng ở Draft) và làm
  `RfqService.ValidateAwardAsync` chặn phương án với cùng mã khi xem trước, trình hoặc xử lý bước duyệt. Lúc gửi duyệt server ghi `Contract.BoqCeilingMode` và
  `BoqCeilingSnapshotJson`; gửi lại thay bản ghi, `ClearReview` xoá. `GET /api/contracts/{id}/boq-ceiling`
  (`crm.contracts.view` và quyền đọc hợp đồng như `Get`) trả `{ applies, mode, recorded, violations[] }`: hợp đồng Draft
  tính trực tiếp, hợp đồng đã gửi trả bản đã ghi; số hợp đồng khác chỉ hiện cho người xem được mọi chủ sở hữu.
  Hợp đồng mua vào đã qua Draft không đổi `Direction` thành `Upstream` (`400`
  `CONTRACT_DIRECTION_LOCKED`), vì như vậy sẽ có hợp đồng bán đã ký mà chưa review.
  Hợp đồng mua vào (`Downstream`) vẫn Draft → Signed; duyệt theo hạn mức A cho
  đơn hàng/HĐ mua vào thuộc N-06, chưa làm. Luồng `contracts|sign` seed sẵn chưa có
  bước `ACCOUNTANT` dù ma trận ghi Kiểm tra: Pháp lý + Kế toán.
  Test tích hợp dùng `ApproveContractReviewAsync`, E2E dùng `approveContractReview`.
- Signed cần attachment `SignedScan` của chính hợp đồng đó; thiếu trả
  `400` `CONTRACT_SIGNED_SCAN_REQUIRED` và không đổi gì. Attachment Supporting hoặc
  scan của hợp đồng khác không tính. Hợp đồng Signed cũ không có scan không bị hạ
  cấp. Signed trở đi cần ngày ký, ngày bắt đầu không trước ngày ký, ngày kết thúc
  không trước ngày bắt đầu.
- Đóng hợp đồng (PRD v2, QT-06): `POST /api/contracts/{id}/settlement`
  `{settledDate, settlementValue, rowVersion}` chuyển `InProgress` → `Settled`;
  `POST /api/contracts/{id}/liquidation` `{liquidatedDate, rowVersion}` chuyển
  `Settled` → `Liquidated` (cuối). Cả hai cần `crm.contracts.manage`, header
  `Idempotency-Key`, row version (sai trả `409`) và attachment
  `SettlementMinutes` (HD-04) / `LiquidationMinutes` (HD-05). Lỗi `400` có `code`:
  `CONTRACT_CLOSING_STATUS_INVALID`, `CONTRACT_CLOSING_DATE_REQUIRED`,
  `CONTRACT_CLOSING_DATE_INVALID` (tương lai, trước ngày ký hoặc trước ngày quyết
  toán), `CONTRACT_SETTLEMENT_VALUE_REQUIRED`, `CONTRACT_CLOSING_MINUTES_REQUIRED`,
  `CONTRACT_UNPAID_MILESTONES` (thanh lý khi còn đợt chưa `Paid`). Quyết toán
  không chặn đợt chưa thu vì đợt quyết toán thu sau. `/transition` không đi tới
  hai trạng thái này. Xóa biên bản cuối cùng của hợp đồng đã ở trạng thái tương ứng
  trả `400` `CONTRACT_CLOSING_MINUTES_REQUIRED`; sửa hợp đồng `Liquidated` trả
  `CONTRACT_LIQUIDATED_LOCKED`. Migration `ContractSettlementLiquidation` đổi
  `Completed` cũ thành `Settled` (ngày/giá trị quyết toán để trống, không suy
  diễn); Down gộp `Settled`/`Liquidated` về `Completed`. Nhắc đợt thu chạy tới khi
  thanh lý; nhắc hạn hợp đồng dừng từ khi quyết toán. Hoàn thành dự án và đánh giá
  nhà cung cấp nhận hợp đồng `Settled` hoặc `Liquidated` (`ContractStatuses.Closed`).
  Test: `ContractClosingTests`, `ContractServiceTests`.
- Huỷ hợp đồng đã ký (#658): `POST /api/contracts/{id}/cancel-signed` `{reason, rowVersion}`, quyền `crm.contracts.cancel-signed`, header `Idempotency-Key` bắt buộc, row version (sai trả `409`). Chỉ nhận hợp đồng có ngày ký ở trạng thái `Signed`, `InProgress` hoặc `OnHold` (khác trả `400` `CONTRACT_NOT_SIGNED`); lý do ngoài 10 đến 1.000 ký tự trả `400` `CONTRACT_CANCEL_REASON_INVALID`. Một giao dịch: đặt `Cancelled`, thêm dòng `[Huỷ hợp đồng dd/MM/yyyy] <lý do>` vào `Note`, đưa BOQ hợp đồng gắn với hợp đồng này (`Approved`, không phải BOQ của VO) về `TenderApproved` và bỏ `UpstreamContractId` (audit `proc.boq.contract-released`), và nếu cơ hội `Won` của cùng khách hàng không còn hợp đồng đủ điều kiện nào khác thì đưa cơ hội về `Negotiation` (xác suất 50%, `ClosedAt` và `WonQuoteId` để trống, thêm `OpportunityActivity`). `POST .../transition` sang `Cancelled` giữ luật cũ, kể cả chặn hợp đồng ký cuối cùng của cơ hội Won, nhận thêm `reason` không bắt buộc (tối đa 1.000 ký tự, ghi vào `Note` như trên) và cũng trả BOQ hợp đồng về BOQ thầu. Quyền mặc định chỉ ADMIN và SUPER_ADMIN; `DEPT_HEAD` phòng CRM bị `deny` dù có `crm.**`. Test: `ContractsControllerTests.CancelSigned_*`.
- Hồ sơ pháp lý không gắn với trạng thái hợp đồng; xem
  [12.5](#125-kích-hoạt-pháp-lý-và-permit).
- `OwnerUserId` lấy từ `OwnerUserId` của Cơ hội, rồi của Customer; owner chỉ định rõ (có quyền)
  được ưu tiên; không còn gì để kế thừa thì request phải mang `ownerUserId`, thiếu thì từ chối
  (`Hãy chọn người phụ trách hợp đồng.`). Sales không tạo hoặc chuyển hợp đồng sang scope khách
  hàng của người khác.
- Người phụ trách không bao giờ mặc định là người tạo: tạo Customer, Lead, Opportunity,
  Tender (người chuẩn bị và người tiếp nhận HSMT) và Dự án (Quản lý dự án) thiếu người được chọn
  thì server từ chối. Lead tạo từ liên hệ (`POST /api/contacts/{id}/lead`) mang `ownerUserId` trong
  body. `GET /api/leads/owner-options` (`crm.leads manage`) liệt kê người có thể nhận Lead; không
  có `crm.leads.view.all` thì chỉ trả chính người gọi. Báo giá và Lead chuyển đổi vẫn thừa kế
  người phụ trách từ bản ghi gốc.
- Opportunity và Quote phải cùng Customer; Quote phải thuộc Opportunity đã chọn.
  Request có Quote mà thiếu `OpportunityId` thì suy Opportunity từ Quote trước khi
  validate; Opportunity mâu thuẫn bị từ chối. Bỏ Opportunity mà giữ Quote thì
  Opportunity của Quote vẫn được giữ; muốn gỡ cả hai phải xoá cả hai tham chiếu.
  Không gỡ được hợp đồng đủ điều kiện cuối cùng của Opportunity đã ký.
- Hai đường tạo hợp đồng Upstream đều hợp lệ (xác nhận 16/10): từ Quote đã duyệt,
  hoặc từ Opportunity có giá trị đã thoả thuận, không cần Quote. Dự toán của Tender
  thắng không thay cho báo giá CRM. Hợp đồng Downstream không tham chiếu báo giá
  CRM.
- `POST /api/contracts/{id}/link-quote` (`crm.contracts.manage`, idempotent, có
  concurrency) gắn Quote `Approved`, `SentToCustomer` hoặc `CustomerApproved` vào
  hợp đồng Upstream chưa huỷ/hoàn thành, chưa có Quote nguồn. Quote phải khớp
  Customer, Opportunity, dự án và chưa được hợp đồng còn hiệu lực nào dùng;
  Opportunity trống của hợp đồng được điền từ Quote. Tạo hoặc đổi Quote cũng theo
  quy tắc này; `Approved`/`SentToCustomer` còn phải trong thời hạn hiệu lực.
- Hợp đồng Upstream có Quote nguồn chỉ được ký khi có Finance commercial review đã
  duyệt cho đúng phiên bản Quote hiện tại ([9.3](#93-kiểm-soát-liên-phòng-trước-hợp-đồng)).
- Kiểm dữ liệu cũ (chỉ đọc, chạy trong container backend/database đúng môi trường,
  review trước khi sửa; không suy quan hệ theo tên):

```sql
SELECT c.Id AS ContractId, c.QuoteId, c.OpportunityId AS ContractOpportunityId,
       q.OpportunityId AS QuoteOpportunityId
FROM contracts AS c JOIN quotes AS q ON q.Id = c.QuoteId
WHERE c.OpportunityId IS NULL OR c.OpportunityId <> q.OpportunityId;
```

### 8.5 Hợp đồng: danh sách, phạm vi đọc và Finance

`GET /api/contracts` (`crm.contracts.view`) nhận `status`, `phase`, `direction`, `type`,
`vendorId`, `ownerUserId`, `customerId`, `operationalProjectId`, `search`,
`signedFrom`, `signedTo`, `endFrom`, `endTo`, `valueMin`, `valueMax`, `page`,
`pageSize`, `sortBy` (`signedDate` mặc định, `endDate`, `value`,
`contractNumber`, `updatedAt`; giá trị lạ quay về signedDate), `sortDirection`
(mặc định giảm dần). Lọc và sắp theo giá trị hiện tại (`Value` + delta VO đã
duyệt). Response có tổng danh mục, số mốc quá hạn/sắp đến hạn, mốc chưa thanh toán
kế tiếp và số tiền còn lại theo lịch của từng dòng; Upstream là phải thu,
Downstream là phải trả. List/detail có `sourceTenderId`, `sourceTenderCode`,
`sourceTenderName` suy từ `WonOpportunityId` của Tender thắng (nhiều Tender thì
lấy cái đóng gần nhất). `GET /api/contracts/filter-options` trả đủ lựa chọn owner/
customer/dự án trong scope; `GET /api/contracts/export-data` dùng cùng bộ lọc,
sắp xếp, scope trong một truy vấn cho CSV, rồi gắn `projectSite` (địa chỉ, loại
hình, ngành nghề kèm tên theo ngôn ngữ, diện tích) cho dự án người gọi mở được
(`IContractService.IncludeProjectSitesAsync`, cùng luật với trang chi tiết; còn lại
null). Frontend ghi ngày trong file dạng dd/mm/yyyy.

`phase` nhận `Negotiation`, `Execution`, `Completion` hoặc `Liquidation`. Danh sách, chi tiết và bản xuất trả `phase` do máy chủ tính. Hợp đồng `Cancelled` có `phase: null` và lọc bằng `status=Cancelled`. `statusCounts` và `phaseCounts` đếm sau khi áp dụng phạm vi, chiều và các bộ lọc thông tin hợp đồng, trước khi áp dụng `phase`, `status`, `overdueOnly` và phân trang. Khi gửi cả `status` và `phase`, dòng trả về phải khớp cả hai.

`warrantyEndsOn` là ngày trên phiếu Cổng 6 đã duyệt gần nhất của dự án, chỉ trả cho hợp đồng đầu ra có thi công ở `Settled` hoặc `Liquidated` và được tạo trước lúc duyệt phiếu. `gateSixNotApplicable` đánh dấu hợp đồng đầu ra không thi công ở `Settled`. Giai đoạn, ngày bảo hành và điều kiện áp dụng đều là trường chỉ đọc.

Phạm vi đọc: không có `crm.contracts.view.all` thì theo owner. Kế toán có
`crm.contracts.view.upstream.all` và `crm.contracts.view.downstream.all` (chỉ đọc)
để đối soát phải thu/phải trả trên cùng danh mục dự án của
`operations.projects.view.all`. Cần cả quyền dự án và quyền theo hướng tương ứng,
và chỉ có hiệu lực khi list lọc rõ `direction=Upstream`/`Downstream` hoặc detail
đúng hướng đó; list không lọc hướng vẫn theo owner. Các quyền này không cho sửa.

Mục **Hợp đồng** trong CRM mở `/admin/contracts`. Finance có hai màn chỉ
đọc trên cùng ID: `/admin/finance/contracts` (Upstream) và
`/admin/finance/input-contracts` (Downstream); chọn dòng mở
`/admin/contracts/{id}` kèm `returnTo` đã validate. URL Finance `/{id}` cũ
redirect. Header, trạng thái pháp lý, attachment, VO do `crm.contracts.manage`.

`POST /api/contracts/{id}/attachments` nhận từng tệp multipart. Bỏ trường `kind` thì máy chủ lưu `Supporting`. Nêu rõ `SignedScan`, `SettlementMinutes` hoặc `LiquidationMinutes` để gửi bằng chứng. Quyền `crm.contracts.manage` và phạm vi ghi áp dụng ở mọi trạng thái, với định dạng và giới hạn dung lượng do máy chủ kiểm tra. Tab Tài liệu dùng `GET /api/contracts/{id}/appendices` để hiện và mở phụ lục gốc, theo phạm vi đọc hợp đồng.

`PUT /api/contracts/{id}/milestones` (chỉ field lịch) và
`PATCH /api/contracts/{id}/milestones/{milestoneId}/status` (kế toán phụ trách,
trạng thái yêu cầu, ngày thu/chi thực tế) nhận `crm.contracts.manage` hoặc
`finance.payments.manage`, server kiểm lại hướng và scope dự án; quyền Finance
không nâng quyền header.

Mốc thanh toán:

- Cập nhật lịch giữ ID mốc, sửa tại chỗ để giữ tham chiếu tài chính và lịch sử.
  Mốc đã xử lý hoặc đã có payment request không xoá được qua sửa lịch.
- `ActualPaymentDate` là ngày nghiệp vụ người dùng xác nhận (trả về `actualDate`).
  Ghi `Paid` bắt buộc ngày này; về `Pending`/`Requested` thì xoá. Dòng cũ để null,
  không backfill.
- Worker 5 phút phát `crm.contract.milestone-due` một lần khi mốc thu Upstream
  chưa thanh toán đến hạn, gửi owner và kế toán phụ trách, lưu
  `DueNotificationSentAt` nguyên tử và xoá dấu này khi đổi ngày đến hạn.

Payment Request (`GET /api/finance/payment-references`,
`GET /api/finance/payment-requests` và các thao tác create, update, submit,
validate, decide, pay, cancel) theo scope Operational Project qua
`IProjectAccessService`; mọi thao tác ghi kiểm lại dự án thật của Contract. Quyền
finance có scope cần là thành viên dự án (hoặc PM/người tạo);
`operations.projects.view.all` mở toàn danh mục.

- Có thể gắn một QS batch Downstream đã CM duyệt, còn hiệu lực, cùng Contract và
  dự án qua `ConstructionQsBatchId`. Máy chủ kiểm lại ở create/update, validate
  và approve.
- Theo FR-052 (#888), `payment-references.contracts[]` và mỗi payment request trả
  `requiresQs: boolean`. Giá trị là `true` cho hợp đồng đầu vào khác loại Cung ứng.
  Cập nhật hợp đồng từ Thầu phụ sang Cung ứng bị từ chối (400) khi đã có payment request.
  Payment request còn trả `noQsReason: string | null` và `pendingQsCodes: string[]`.
  Mã chờ duyệt thuộc các đợt QS đầu vào của hợp đồng đang chờ Phòng CM hoặc PM.
- Lưu Draft được khi thiếu QS. Với `requiresQs: true` và chưa gắn QS, `submit`
  yêu cầu `reason` có ít nhất 3 ký tự sau khi bỏ khoảng trắng ở hai đầu.
  `validate` dùng lý do đã lưu hoặc yêu cầu `reason` nếu chưa có.
  Nếu thiếu lý do hợp lệ, máy chủ trả HTTP 400, mã `PAYMENT_QS_REASON_REQUIRED`.
  Lý do nằm trong lịch sử trạng thái của revision hiện tại. Kế toán và người duyệt
  xét nội dung cho các khoản tạm ứng, giải tỏa bảo lưu hoặc công việc không đo khối lượng.
- Mỗi dòng đợt chi trả `qs: null` nếu hợp đồng thuộc loại Cung ứng hoặc đề nghị
  đã có revision mới. Các dòng còn lại trả `qs` gồm `code: string | null`,
  `noQsReason: string | null`, `pendingCodes: string[]` và
  `otherBasisTotals: { currency: string, amount: number }[]`. `code: null` nghĩa
  là chưa gắn QS. Với dòng chờ duyệt, `pendingCodes` cảnh báo QS chờ duyệt khi dòng
  chưa gắn QS. `otherBasisTotals` cộng riêng từng tiền tệ của các đề nghị khác trên
  cùng hợp đồng ở trạng thái `ReadyForApproval`, `Approved` hoặc `Paid`.
  Dòng có QS hiện tổng không gắn QS. Dòng không gắn QS hiện tổng có gắn QS.
  Hai cảnh báo này chỉ để đối chiếu.
- Sửa Draft qua `PUT /finance/payment-requests/{id}` với row version hiện tại.
  So ngày hoá đơn với ngày của `ReceivedAt` theo múi giờ công ty.
- `POST /finance/payment-requests/{id}/revise` (`finance.payments.manage`, lý do,
  idempotency key, row version) cho yêu cầu submitted, rejected hoặc approved chưa
  chi. Snapshot revision cũ và attachment, tăng số revision trên cùng request, giữ
  hoá đơn, xoá người review/duyệt cũ, về Draft; phải qua lại submit, kiểm kế toán và
  duyệt độc lập. Endpoint pay kiểm QS trong transaction serializable và chặn khi QS
  đã bị thay thế. Ràng buộc unique vendor/hoá đơn vẫn toàn cục. Migration
  `AddPaymentRequestRevisions` backfill revision 1 và từ chối rollback khi đã có
  lịch sử revision.
- Người tạo, trình, kiểm tra hoặc được giao làm kế toán của request không được
  duyệt, kể cả có `finance.payments.approve` (theo ISO `TQT` 5.1 và các vị trí ký
  riêng trên MH-M04). Chưa chốt ma trận chứng từ bốn loại gói.
- `POST /finance/payment-requests/{id}/decision` chỉ còn từ chối request chưa nằm
  chờ trong đợt chi. `approved: true` trả `PAYMENT_APPROVE_IN_BATCH_ONLY`; request
  đang chờ trong đợt trả `PAYMENT_IN_BATCH`. `pay` trước ngày chi của đợt trả
  `PAYMENT_BEFORE_PAY_DAY`; request đã duyệt không có dòng đợt chi trả như cũ.
  Lỗi finance trả `{ code, message, params? }`.
- **Trần thanh toán (issue #743, `specs/007-finance` FR-035 đến FR-039).** `PaymentCeilings.EnsureAsync`
  chạy trong transaction serializable ở ba bước, mỗi bước đếm một tập trạng thái của các request khác cùng
  hợp đồng cộng chính request đang xét: `validate` đếm `ReadyForApproval`, `Approved`, `Paid`; duyệt trong đợt
  đếm `Approved`, `Paid`; `pay` đếm `Paid`. Trần hợp đồng là `Value` cộng `ValueDelta` của các phụ lục
  `Approved`; `SettlementValue` thấp hơn tổng đó thì trần là `SettlementValue`. Request có `ConstructionQsBatchId` còn bị giới hạn bởi `CertifiedAmount` của đợt QS cộng các
  đợt nó thay thế, và bởi tổng QS đầu vào đã duyệt còn hiệu lực của hợp đồng. Tiền khác loại được cộng theo từng
  loại rồi đổi một lần theo tỷ giá ADMIN. Mã lỗi: `PAYMENT_OVER_CONTRACT`, `PAYMENT_OVER_SETTLEMENT`,
  `PAYMENT_OVER_QS`, `PAYMENT_OVER_QS_CONTRACT`, với `params` `request`, `contract` (hoặc `batch`), `excess`,
  `ceiling`, `counted`, `currency`. Bị từ chối thì trạng thái không đổi. Deadlock trả `409`
  `CONCURRENT_UPDATE_RETRY`.
  Request vượt giá trị hợp đồng, gắn đợt QS mà chính đợt đó vượt hợp đồng, trả `PAYMENT_OVER_CONTRACT_QS`, thêm `batch` và `lines` (tối đa ba dòng
  vượt, không có dòng thì là số tiền vượt). Response đợt QS đầu vào có `contractExcess` (`amount`, `currency`,
  `lines`, `settled`) khi tổng QS đã duyệt cộng đợt đó vượt trần hợp đồng; chỉ là cảnh báo, không chặn gửi hay duyệt.

#### Đợt chi tuần (HD-03, issue #526)

`PaymentRunSchedule` tính giờ chốt và ngày chi từ `KpiSettings`
(`PaymentRunCutoffDay`, `PaymentRunCutoffHour` 1 đến 23, `PaymentRunPayDay`) theo
múi giờ công ty; chỉ tiêu KPI chi đúng đợt dùng cùng lớp này. Request
`ReadyForApproval` có `ValidatedAt` trước giờ chốt vào đợt; kiểm tra đúng giờ chốt
vào đợt sau. `payment_batches` có một dòng cho mỗi `CutoffDate`,
`payment_batch_items` chụp khoản theo `(PaymentRequestId, RevisionNumber)`. Khóa
đợt, đổi người duyệt và quyết từng khoản chạy trong transaction serializable.

| Endpoint | Quyền |
|---|---|
| `GET /api/finance/payment-batches` (đợt đang gom và các đợt đã trình), `GET .../{id}`, `GET .../{id}/export` | `finance.payments.view` |
| `GET .../approvers?batchId=`, `POST /api/finance/payment-batches` `{ cutoffDate, approverUserId }`, `POST .../{id}/approver` `{ approverUserId, rowVersion }` | `finance.payments.submit-batch` |
| `POST .../{id}/items/{itemId}/decision` `{ approved, reason, rowVersion }` | người được chọn (có `finance.payments.approve`) hoặc người được ủy quyền; `rowVersion` là của payment request |

Mã lỗi: `PAYMENT_BATCH_RUN_CHANGED`, `PAYMENT_BATCH_CUTOFF_NOT_PASSED`,
`PAYMENT_BATCH_EMPTY`, `PAYMENT_BATCH_NO_APPROVER`,
`PAYMENT_BATCH_APPROVER_INVALID`, `PAYMENT_BATCH_NOT_APPROVER`,
`PAYMENT_BATCH_SELF_APPROVAL`, `PAYMENT_BATCH_ITEM_DECIDED`,
`PAYMENT_BATCH_REASON_REQUIRED`, `PAYMENT_BATCH_QS_INVALID`,
`PAYMENT_BATCH_DECIDED`. Mẫu email: `payment-batch.approval-requested`,
`payment-batch.decided`.

#### Thông báo và công văn thanh toán đợt quá hạn (HD-06)

`ContractMilestoneDueWorker` (5 phút) gọi `IPaymentDemandService.GenerateDueAsync`. Ứng viên: hợp đồng
đầu ra `Signed`, `InProgress`, `OnHold`, `Settled`; đợt chưa `Paid`, đã mở nếu gắn giai đoạn thiết kế.
Mỗi đợt tối đa một `payment_demand_documents` cho mỗi loại `Notice`, `Letter`, lưu bytes `.docx` tại
lúc tạo. Mẫu mặc định nhúng từ `Data/Seeds/documents/payment-demands/`; `payment_demand_templates`
ghi đè.

| Endpoint | Quyền |
|---|---|
| `GET /api/contracts/{id}/payment-demands` và `/{demandId}/file` | `finance.payment-demands.view` và xem được hợp đồng |
| `PUT /api/contracts/{id}/payment-demands/{demandId}/sent` `{ sentDate }` | thêm `finance.payments.manage` |
| `GET`, `PUT /api/site-settings/payment-demands` `{ noticeDays, letterDays }` | `system.settings` |
| `GET`, `PUT` (multipart `file`), `DELETE .../templates/{Notice\|Letter}` | `system.settings` |

Mã lỗi: `PAYMENT_DEMAND_SENT_DATE_INVALID`, `PAYMENT_DEMAND_DAYS_INVALID`,
`PAYMENT_DEMAND_TEMPLATE_INVALID`. Danh sách hợp đồng trả thêm `overdueUnrequestedCount`. Xóa hợp đồng:
văn bản chưa gửi xóa theo (`contract.paymentDemands`), văn bản đã gửi chặn xóa
(`contract.sentPaymentDemands`).

#### Khoản thu và dòng tiền dự án (#753)

Bảng mới `contract_receipts` (theo đợt thu) và `project_cash_openings` (mỗi dự án một dòng).
`payment_requests` thêm `ExchangeRateToVnd`, `ReversedOn`, `ReversedByUserId`, `ReversedAt`,
`ReversalReason` và trạng thái `Reversed`; index duy nhất của số hóa đơn bỏ qua dòng `Reversed`.
`SiteSettings.CashReceiptsBackfilledAt` đánh dấu `CashReceiptBackfill.RunOnce` đã chạy.

Khoản thu riêng tiền phạt thầu phụ vào cột Thu của dự án trên hợp đồng theo `bookedOn`.
`ReceiptFineReversal` ghi số âm theo ngày đảo và tỷ giá gốc của `ReceiptFine`. Cả hai dùng
`sourceId` là ID vi phạm HSE và `sourceCode` là số chứng từ. Chỉ hiện liên kết đến vi phạm
khi có `construction.hse.view`. Khoản khấu trừ chỉ giảm số thực chi. Cả hai cách thu đều
không đổi lãi gộp.

File kế toán ghi khoản thu và khoản đảo vào sheet Phiếu thu với tên và mã số thuế của thầu phụ.
Số chứng từ đảo thêm `-DAO`. Khoản thu cũ có `bookedOn = null` dùng ngày nhập theo múi giờ
công ty và mã vi phạm thay số chứng từ. Báo cáo vẫn tính khoản này với `unverified = true`.
File kế toán bỏ qua cả khoản thu chưa xác minh và dòng đảo tương ứng.

Đợt thu của hợp đồng đầu ra chỉ chuyển `Paid` qua khoản thu hoặc quyết toán
(`ContractReceiptService.RecomputeAsync`). API đặt tay trả `MILESTONE_PAID_NEEDS_RECEIPT`.
Phần của đợt tính bằng `CashRules.Share`.

| Endpoint | Quyền |
|---|---|
| `GET /api/contracts/{id}/receipts` | `crm.contracts.view`, thêm `finance.payments.view` hoặc `finance.cashflow.view` |
| `POST /api/contracts/{id}/receipts` `{ contractPaymentMilestoneId, amount, receivedOn, reference, exchangeRateToVnd?, note? }` | `finance.payments.manage`, header `Idempotency-Key` |
| `POST .../receipts/{receiptId}/verify` `{ reference, rowVersion }` | `finance.payments.manage`, `Idempotency-Key` |
| `POST .../receipts/{receiptId}/reverse` `{ reversedOn, reason, rowVersion }` | `finance.corrections.reverse`, `Idempotency-Key` |
| `POST /api/finance/payment-requests/{id}/reverse` `{ reversedOn, reason, rowVersion }` | `finance.corrections.reverse`, `Idempotency-Key` |
| `POST /api/finance/payment-requests/{id}/pay` | nhận thêm `exchangeRateToVnd` khi không phải VND |
| `GET /api/finance/cash-flow?year=` | `finance.cashflow.view`; `finance.cashflow.view.all` để thấy mọi dự án |
| `GET /api/finance/cash-flow/{projectId}?year=` và `/export?year=` | như trên |
| `PUT /api/finance/cash-flow/{projectId}/opening` `{ balanceDate, amountVnd, note, rowVersion? }` | thêm `finance.payments.manage` |
| `GET /api/finance/cash-flow/vouchers/export?from=&to=` (xlsx, FR-062; `ACCOUNTING_RANGE_INVALID`) | `finance.cashflow.view` |
| `GET /api/finance/cash-flow/vouchers/layout` `{ receipt: [{ name, field }], payment: [...] }` | `finance.cashflow.view` |
| `PUT /api/finance/cash-flow/vouchers/layout` (`ACCOUNTING_LAYOUT_INVALID`) | thêm `system.settings.manage` |

Mã lỗi: `RECEIPT_CONTRACT_INVALID`, `RECEIPT_AMOUNT_INVALID`, `RECEIPT_DATE_INVALID`,
`RECEIPT_NOTE_INVALID`, `RECEIPT_REFERENCE_INVALID`, `RECEIPT_EXCEEDS_CONTRACT` (`params.remaining`,
`params.currency`), `RECEIPT_ACCOUNTANT_REQUIRED`, `RECEIPT_ALREADY_REVERSED`,
`RECEIPT_NOT_VERIFIABLE`, `RECEIPT_CONTRACT_LOCKED`, `RECEIPT_VALUE_LOCKED`,
`RECEIPT_PERCENT_LOCKED`, `RECEIPT_MILESTONE_LOCKED`, `PAYMENT_NOT_REVERSIBLE`,
`CASH_RATE_INVALID`, `CASH_PERIOD_CLOSED`, `CASH_REVERSAL_REASON_INVALID`,
`CASH_REVERSAL_DATE_INVALID`, `CASH_YEAR_INVALID`, `CASH_OPENING_DATE_INVALID`,
`CASH_OPENING_AMOUNT_INVALID`, `CASH_OPENING_NOTE_INVALID`, `CASH_OPENING_EXISTS` (409).

Xóa vĩnh viễn: `contract.receipts`, `operations.financeReceipts`, `operations.financeCashOpening`
và đề nghị `Reversed` chặn xóa.

#### Lãi lỗ dự án và chi phí so với BOQ (#753)

Chỉ đọc, không có bảng mới. Quy tắc ở `specs/007-finance` FR-055 đến FR-061. Cần quyền
`finance.profit.view`; `finance.profit.view.all` để thấy mọi dự án. Dự án ngoài phạm vi trả 404.
Năm sau năm hiện tại trả `CASH_YEAR_INVALID`.

| Endpoint | Trả về |
|---|---|
| `GET /api/finance/project-profit?year=` | Danh sách dự án với số của năm và lũy kế |
| `GET /api/finance/project-profit/{projectId}?year=` | Tháng, chứng từ trong năm và hồ sơ chưa tính vào số |
| `GET /api/finance/project-profit/{projectId}/cost` | Từng mã BOQ: ngân sách, đã ký, đã dùng, còn trong kho, dự chi, còn lại |

`ProjectProfitService` lấy ngân sách qua `IBoqComparisonService.BudgetRowsAsync`. Giá xuất kho tính ở
`ProjectCostMath.CostIssues`. `CashRules.VisibleProjectsAsync` giữ phạm vi dự án chung với dòng tiền.

#### Tổng quan tài chính, phiếu thu chi, thuế và khoản vay (#961)

Quyền nằm trên từng endpoint; không endpoint nào xét vai trò hay phòng ban.

| Endpoint | Quyền | Ghi chú |
|---|---|---|
| `GET /api/finance/overview/contracts` | quyền xem hợp đồng toàn công ty (FR-065) | dòng hợp đồng theo hai chiều, kèm tỷ giá |
| `GET /api/finance/overview/cash?year=` | `finance.cashflow.view` và `.view.all` | 12 tháng, phần bị loại và hợp đồng chưa gắn dự án |
| `GET /api/finance/cash-flow/vouchers?from=&to=` | `finance.cashflow.view` | khoảng ngày trong một năm |
| `GET /api/finance/cash-flow/entry-contracts?direction=` | quyền ghi của chiều đó | hợp đồng đã ký chọn được khi lập phiếu |
| `GET /api/finance/contracts/{id}/budget-position` | quyền xem đề nghị thanh toán | so đề nghị chi với Dự chi |
| `GET /api/finance/tax-tasks`, `GET .../people` | `finance.tax.view`; `people` cần `.manage` | lọc `assigneeId`, `status`, `dueFrom`, `dueTo` |
| `POST`, `PUT /{taskId}`, `DELETE /{taskId}` | `finance.tax.manage` | `DELETE` là lưu trữ; `PUT` và `DELETE` gửi `If-Match` |
| `GET /api/finance/loans`, `/{id}`, `/{id}/history`, `/{id}/files/{fileId}` | `finance.loans.view` | danh sách kèm ba tổng VND |
| `GET /api/finance/loans/people` | `finance.loans.manage` | người theo dõi chọn được |
| `POST /`, `PUT /{id}`, `POST /{id}/cancel`, `/{id}/settle` | `finance.loans.manage` | |
| `POST /{id}/drawdowns`, `PUT /{id}/drawdowns/{d}`, `POST .../{d}/cancel`, `PUT .../{d}/schedule`, `POST .../{d}/repayments` | `finance.loans.manage` | trả `warning: LOAN_INTEREST_ABOVE_SCHEDULE` khi lãi vượt lịch |
| `POST /api/finance/loans/repayments/{r}/reverse` | `finance.loans.view` và `finance.corrections.reverse` | |
| `POST /{id}/files`, `POST /{id}/files/{fileId}/remove` | `finance.loans.manage` | multipart `file`, `rowVersion`, `drawdownId`; tệp 20 MB |

Ghi thuế và ghi khoản vay cần cả quyền `.view` tương ứng, vì câu trả lời chứa bản ghi. Mọi lần ghi khoản vay gửi `rowVersion` của hợp đồng vay; dữ liệu cũ trả `409` mã `LOAN_STALE`. Lỗi nghiệp vụ trả `400` với mã `LOAN_*` và `params` đã định dạng sẵn. Tạo hợp đồng, khế ước, khoản trả, đảo và tạo việc thuế yêu cầu `Idempotency-Key`. Tệp khoản vay nằm ở `files/business-documents/loans`, không phục vụ tĩnh.

Việc thuế là việc nội bộ trong một gói duy nhất `Purpose = Tax`. Gói và lịch sử gói chỉ mở cho người có `finance.tax.view` hoặc `.manage`, hoặc người có việc trong đó, và khi đó chỉ thấy việc của mình. Màn hình không đóng và không xóa được gói này.

### 8.6 Hợp đồng: tiến độ thực hiện, nhắc hạn, chăm sóc, nối tiếp

**Tiến độ thực hiện.** `GET /api/contracts/{id}/execution-progress`
(`crm.contracts.view` + scope đọc Contract; không truy cập được trả `404`) trả ba
thước đo độc lập `work`, `qs`, `payment` và `calculatedAt`; cố ý không có phần
trăm tổng. Giao diện hiện ba thẻ này ở tab `progress` (`?tab=progress`) của trang hợp đồng,
tách khỏi tab thông tin.

- `work`: null nếu thiếu `work.packages.view`; dùng quy tắc hiển thị của list gói
  công việc, chỉ gói có `ContractId` = hợp đồng. Đếm gói (huỷ tách riêng), task
  (loại gói huỷ; Completed, Verified, Cancelled tách riêng và không chồng nhau),
  xem trước 10 gói cập nhật gần nhất. Không phải tiến độ có trọng số WBS.
- `qs`: null nếu thiếu `construction.qs.view` hoặc quyền vào dự án. Chỉ hồ sơ
  khớp Contract, dự án và hướng. Tổng lịch sử, số chờ CM duyệt và số đang duyệt
  hiệu lực (CmApproved, Active, lineage còn hiệu lực, không phải Reversal) tách
  riêng; không cộng số tiền, không suy tỷ lệ hoàn thành. Link mở workspace QS đã
  lọc theo Contract và neo hồ sơ nguồn.
- `payment`: theo lịch mốc như trang chi tiết; mỗi dòng
  `Contract.Value * PercentValue / 100` làm tròn. Không phải sổ tiền mặt, không
  gồm điều chỉnh VO.
- Null (bị giới hạn quyền) khác số 0 có quyền. Test:
  `ContractExecutionProgressTests`, `admin-contract-execution-progress.spec.ts`.

**Nhắc gia hạn/kết thúc** (lịch riêng, khác notification mốc thanh toán):

| Method | Route | Điều kiện |
|---|---|---|
| `GET` | `/api/contracts/{id}/reminders` | Scope xem Contract; 100 bản ghi mới nhất |
| `POST` | `/api/contracts/{id}/reminders/preview` | Quản lý Contract + owner/view-all; `{kind: "Renewal"|"End", reminderDate: "yyyy-MM-dd", contactId?}` |
| `POST` | `/api/contracts/{id}/reminders` | Như trên; `{previewToken}` |
| `POST` | `/api/contracts/{id}/reminders/{reminderId}/cancel` | Như trên; chỉ huỷ được `Scheduled` |
| `GET/PUT` | `/api/site-settings/contract-reminder-templates` | `system.settings.view/manage` |

- Ngày nhắc tính theo múi giờ công ty trong Cài đặt, từ hôm nay trở đi. Preview cần hợp đồng Upstream ở
  Signed/InProgress/OnHold, có ngày kết thúc và email contact khách hợp lệ (tối đa
  254 ký tự); gợi ý contact chính trước. Token gắn actor/hợp đồng/người nhận/ngày/
  nội dung, 15 phút.
- Gửi lại token đã chấp nhận trả bản ghi có sẵn; mỗi hợp đồng/loại chỉ một nhắc
  `Scheduled`/`Sending`. Đặt lịch, huỷ và claim dùng transaction serializable.
  Lịch đã lưu giữ nội dung đã duyệt khi template đổi.
- `ContractReminderWorker` chạy 5 phút một lần, kể cả nhắc quá hạn sau downtime.
  Trước SMTP kiểm lại điều kiện hợp đồng, khách, số HĐ/ngày kết thúc/email, tài
  khoản và quyền người đặt lịch, xoá aggregate đang chờ. Đổi thì `NeedsReview`.
  Ghi `Sending` trước SMTP; sau khi SMTP nhận thì lưu `Sent` cùng một mục chăm sóc
  khách hàng loại Email. Lỗi SMTP: `NeedsReview`/`DELIVERY_UNCERTAIN`. Khi đối soát
  tay, dừng sender, giữ snapshot, thời điểm thử và audit. Huỷ không thu hồi email đã
  giao cho SMTP.
- `ContractReminder.AttemptedAt` khác null thì khoá vĩnh viễn hướng hợp đồng
  (`CONTRACT_REMINDER_DIRECTION_LOCKED`). Xoá vĩnh viễn công bố lịch/lịch sử và
  chặn khi có `Sending`.
- Migration `20261020162316_AddContractReminderEmails` thêm `contract_reminders` và
  bốn cột template; rollback bị chặn khi đã có lịch/lịch sử hoặc template đã sửa.
- Test: `ContractReminderServiceTests`, `ContractRemindersTests`,
  `e2e/smoke/contract-reminder-email.spec.ts` (cần `MAIL_SINK_URL`, xem
  [17.3](#173-e2e-gửi-email-qua-hộp-thư-giả-lập)).

**Lịch sử chăm sóc khách hàng** (`Nicon_BreakTask_v1.xlsx`, `Nicon!A62:D62`):
thuộc đúng một hợp đồng Upstream, khác audit hợp đồng và lịch sử hoạt động của
Customer.

- `GET /api/contracts/{id}/care-activities?page=1&pageSize=20`
  (`crm.contracts.view` + scope đọc) trả `total`, `page`, `pageSize`, `items`, mới
  nhất trước; pageSize kẹp 1–100. Scope đọc của dự án/Finance không cho ghi.
- `POST /api/contracts/{id}/care-activities` cần `crm.contracts.manage`, owner hoặc
  `crm.contracts.view.all`, và `Idempotency-Key`. Body: `type` (`Call`, `Email`,
  `Meeting`, `Note`), `content` (1–4,000 ký tự, trim), `occurredAt` tuỳ chọn (chuẩn
  hoá UTC, mặc định giờ server). Downstream trả `400`. Chỉ thêm, không đổi điều
  khoản/VO/mốc/thanh toán, không đặt lịch nhắc.
- Theo xác nhận của người dùng ngày 20/10/2026: đã có lịch sử chăm sóc thì không
  đổi hướng hợp đồng (`400` `CONTRACT_CARE_DIRECTION_LOCKED`).
- Migration `AddContractCareActivities` không backfill (ghi chú cấp Customer không
  gán được cho một hợp đồng); rollback bị chặn khi bảng có dữ liệu. Xoá hợp đồng
  công bố và xoá các mục này; thêm mục làm plan cũ mất hiệu lực. Mẫu:
  `HD-SAMPLE-003`. Test: `ContractCareActivitiesTests`,
  `admin-contract-care.spec.ts`.

**Hợp đồng nối tiếp (gia hạn/mở rộng).** Chính sách do người dùng uỷ quyền ngày
22/10/2026 (quyết định triển khai, không phải xác nhận trong họp NICON): Renewal và Expansion từ hợp đồng Upstream có ngày ký và trạng
thái Signed/InProgress/OnHold/Completed.

- Migration `20261021171128_AddContractContinuations` thêm `SourceContractId`,
  `ContinuationKind` (20), `ContinuationReason` (2000) cho Contract và Opportunity;
  FK chặn xoá nguồn. Không suy quan hệ cho dữ liệu cũ. Rollback từ chối khi đã có
  quan hệ.
- Route tạo có sẵn nhận thêm field nối tiếp và `sourceContractRowVersion`. Cần quyền
  xem hợp đồng + owner/view-all trên nguồn (độc lập quyền Opportunity); tạo từ
  Opportunity còn cần quyền xem Opportunity. Kind bắt buộc, lý do 1–2,000 ký tự,
  nguồn cùng Customer. Hợp đồng mới luôn Draft, kế thừa nguồn từ Opportunity nối
  tiếp; Opportunity Lost không sinh hợp đồng. Không copy bằng chứng ký, thanh toán,
  VO, QS, chăm sóc, nhắc hạn. Không đổi nguồn qua update/link-quote; quan hệ chặn
  đổi Customer/hướng của hợp đồng và Customer của Opportunity nối tiếp.
- Tạo nối tiếp bắt buộc `Idempotency-Key`, transaction serializable; replay kiểm
  lại quyền xem nguồn.
- `GET /api/contracts/{id}/continuations` trả hợp đồng nguồn/kế tiếp và Opportunity
  kế tiếp mà người gọi xem được (kiểm quyền từng module, mỗi nhóm tối đa 100), không
  lộ tên hay tổng số bị ẩn.
- Xoá: quan hệ nối tiếp hai chiều và Opportunity nối tiếp là Block; không cascade.
- Demo `HD-SAMPLE-CONT-001` (định danh theo số hợp đồng, không theo tên pursuit).
  Test: `ContractContinuationsTests`, `ContractsControllerTests`,
  `ContractQuoteLinkTests`, `OpportunitiesControllerTests`,
  `contract-continuations.spec.ts`.

---

## 9. Dự án và gói công việc

### 9.1 API dự án

`OperationalProject` là root nghiệp vụ dùng chung cho mọi module; không nhầm với dự án
website hay `DesignProject`. Route `/api/operational-projects` (và `/api/v1`):

| Method | Path (tương đối) | Permission | Mục đích |
|---|---|---|---|
| `GET` | `/`, `/{id}`, `/{id}/timeline` | `operations.projects.view` | List theo scope; chi tiết (ETag); mốc thanh toán của các hợp đồng (chỉ đọc). Thiếu `crm.contracts.view` thì `contracts` và timeline rỗng, `contractSummary` bằng 0; `contractCount` vẫn là tổng số |
| `GET`/`POST`/`PUT` | `/code-suggestion`, `/`, `/{id}` | `operations.projects.manage` | Mã đề xuất; tạo dự án Planning (`PJ-YYYY-NNNN` hoặc `code` tuỳ chọn); sửa metadata/vòng đời (không sửa mã). Đổi `customerId` bị chặn `OPERATIONAL_PROJECT_CUSTOMER_IN_USE` (tham số `opportunities`, `quotes`, `tenders`, `contracts`, `designs`) khi dự án đã có các bản ghi đó |
| `PATCH`/`POST` | `/{id}/code`, `/{id}/code/drive-retry` | `operations.projects.rename` | Đổi mã kèm lý do và lịch sử; thử lại đổi tên thư mục Drive |
| `GET` | `/{id}/deletion-impact` | `operations.projects.delete` | Xem trước ảnh hưởng của lần xóa |
| `DELETE` | `/{id}` | `operations.projects.delete` | Theo [mục 7](#7-xoá-vĩnh-viễn-aggregate-permanent-aggregate-deletion). Quyền này đứng riêng và đủ cho mọi dự án, không xét người quản lý, người tạo hay `view.all`; mặc định chỉ `SUPER_ADMIN` và `ADMIN` giữ, ADMIN cấp thêm cho vai trò khác ở ma trận quyền. Dự án có hồ sơ thiết kế vẫn cần thêm `design.records.hard-delete`; thiếu quyền này máy chủ trả 403 mã `DESIGN_RECORDS_DELETE_PERMISSION_REQUIRED` ngay khi gọi xóa. Xem trước ảnh hưởng cũng chỉ cần quyền xóa và thêm mục chặn `operations.designRecordsRight` khi người xem thiếu quyền xóa hồ sơ thiết kế. Các lần gỡ liên kết ghi `AuditLog`: `task.complaint_unlinked`, `payment_request.qs_batch_unlinked`. Máy chủ kiểm lại quyền khi xử lý tác vụ nền |
| `GET` | `/{id}/team/history` | xem dự án | Sự kiện đội ngũ và lịch sử đổi mã |
| `GET`/`POST`/`PUT` | `/{id}/master-schedule`, `.../revisions[/{revisionId}]`, `/submit`, `/review`, `/email-preview` | thành viên xem; `operations.projects.manage` soạn/trình; người duyệt được giao duyệt | Tiến độ tổng (WBS) |
| `GET` | `/{id}/master-schedule/progress` | cùng điều kiện đọc tiến độ tổng; `quantity` chỉ trả số khi có `construction.qs.view` và xem được dự án | Tiến độ liên phòng (#644, hiện trong thẻ Tiến độ tổng thể của trang Dự án; thông báo trễ mở `?tab=schedule&view=progress`, chọn bản đã phát hành dù đang có bản nháp mới): `ProjectScheduleProgressService.GetAsync` tính trực tiếp kế hoạch, thực tế, chênh lệch, so hạn hợp đồng, % khối lượng và từng hạng mục lá của bản đã phát hành. 404 khi không đọc được; 200 với `status` = `NotPublished` khi chưa phát hành. Phản hồi: `asOfDate`, `revisionVersion`, `thresholdPercent` (`SiteSettings.CmScheduleDelayThresholdPercent`, dùng chung với CM), `leafCount`, `linkedLeafCount`, `uncountedWorkCount`, `planPercent`, `actualPercent`, `delayPercent`, `status` (`NotPublished`/`NoData`/`Early`/`OnTrack`/`Delayed`), `quantity{state(Hidden/NoApprovedBoq/NoData/Ready),percent,unmatchedCodeCount}`, `contract{projectEndDate,scheduleEndDate,daysDifference}`, `rows[]` (`Unlinked`/`Early`/`OnTrack`/`Delayed`), mỗi dòng có `subPlanKeys`. `subPlans[]` (#950) là `{key, kind (Design/Construction/Department), departmentLabelKey, linkedCount, actualPercent, uncountedCount, overdueCount, unlinkedOpenCount}`; giao diện lọc theo `?subPlan=<key>` và bỏ qua khóa lạ. `ProjectScheduleProgressWorker` (mỗi giờ, bỏ qua môi trường `IntegrationTests`) gọi `CaptureAsync` cho dự án Đang thực hiện có bản phát hành và ít nhất một hạng mục lá có công việc liên kết: ghi một dòng `project_schedule_progress_snapshots` mỗi ngày (khóa duy nhất `OperationalProjectId`+`AsOfDate`, PM tại lúc ghi) và gửi thông báo mẫu `project.schedule.delayed` cho PM và người gửi duyệt khi bản chụp mới chậm mà bản chụp gần nhất chưa chậm. KPI `ProjectScheduleDelay` dùng bản chụp cuối tháng. `EvidenceJson.Records[].ScheduleSnapshot` lưu dự án, phiên bản, ngày chụp, kế hoạch, thực tế và độ trễ của kỳ tính. `Records[].Id` giữ ID bản chụp để loại trừ. API dashboard KPI trả `openableScheduleProjectIds` theo quyền xem Dự án và phạm vi hiện tại của người gọi. Xóa dự án xóa các bản chụp (mục `operations.projectScheduleProgressSnapshots`) |
| `GET` | `/{id}/master-schedule/progress/{version}/items/{nodeId}/work` | `operations.projects.view`, phạm vi tiến độ tổng và quyền xem từng hồ sơ nguồn | Trả danh sách công việc của hạng mục lá trong bản đang phát hành. Mỗi mục có `source`, `id`, `title`, `ownerName`, `progressPercent`, `status`, `href`. Link thiết kế dùng `?tab=schedule&taskId={taskId}`. API `design-schedule` lọc theo `taskId` trong hồ sơ đang mở. |
| `GET` | `/{id}/master-schedule/import-template?language=` | `operations.projects.manage`, người được lập tiến độ | Mẫu Excel tiến độ tổng (`MasterScheduleExcelImporter.CreateTemplate`, tiêu đề theo bản dịch `scheduleUx.excel.*`, sheet Hướng dẫn) |
| `POST` | `/{id}/master-schedule/import` (multipart `file`) | `operations.projects.manage`, người được lập tiến độ | Đọc XML MS Project (MSPDI, `MsProjectXmlImporter`, chặn DTD/XXE, ≤ 10 MB, ≤ 500 công việc), hoặc `.xlsx` theo mẫu (`MasterScheduleExcelImporter`: 9 cột từ dòng 3, báo lỗi theo dòng bằng bản dịch `scheduleUx.excel.error.*` theo ngôn ngữ người dùng, ô số không phải ngày và năm ngoài 2000–2100 bị từ chối, tất cả hoặc không; cha theo cột WBS cha hoặc tiền tố mã) thành hạng mục nháp; không ghi DB. Hạng mục lưu thêm `IsMilestone`, `BaselineStart/End`, `PredecessorsJson` (FS/SS/FF/SF + lag ngày) |
| `GET` | `/document-categories`, `/{id}/documents`, `.../{documentId}/content` | `operations.projects.view` | Danh mục (với `?projectId=`, `canUpload=false` cho thư mục người gọi không được đưa tệp vào), catalog, tải file riêng tư. Tải trực tiếp hoặc phân loại vào thư mục hợp đồng, tài chính khi không có quyền xem thanh toán và không phải PM trả `400 PROJECT_DOCUMENT_FINANCE_FOLDER`. Đính tài liệu người gọi không đọc được vào hồ sơ QA/QC, đợt QS hoặc đơn gia hạn tiến độ trả `400 PROJECT_DOCUMENT_NOT_READABLE` |
| `POST`/`DELETE` | `/{id}/documents` (mỗi tệp ≤ `upload-limits/projectDocuments`, mặc định 100 MB, 1–100 MB), `.../retry`, `/verify`, `/classify`, `/resolve-conflict`, `/{documentId}` | `operations.projects.manage` | Upload, thử lại đồng bộ, phân loại file từ Drive, giữ cả hai phiên bản, xoá |

Mọi phản hồi `OperationalProjectResponse` giữ `opportunityCount` và `quoteCount`.
Thiếu `crm.opportunities.view` thì `opportunities` rỗng. Thiếu `crm.quotes.view` thì `quotes` rỗng.

**Mã dự án.** Mã `PJ-`, `TD-`, `SV-` lấy số lớn nhất đang dùng cộng một
(`SequentialCodes`), không đếm dòng; cấp mã dự án dùng SQL application lock theo năm
(`OperationalProjectCodeAllocator`). Chuyển Lead thành Cơ hội cấp mã tạm `TMP-yyyy-nnnn`
(`NextTemporaryCodeAsync`); bước duyệt cuối Cổng 1 gọi `IssueGateOneCodeAsync` trong cùng giao dịch,
đổi sang `PJ-` của năm duyệt và ghi `OperationalProjectCodeChange`; mã không phải `TMP-` giữ nguyên. `code` khi tạo được viết hoa, dài 2–40 ký tự an toàn (không ép theo một quy ước mã, vì quy ước có thể đổi; chỉ mã hệ thống tự cấp dùng `PJ-`),
không trùng. Đổi mã sau đó cần lý do và row version, ghi lịch sử cũ/mới bất biến, và bị
chặn (`OPERATIONAL_PROJECT_CODE_LOCKED`, tham số `contract`) khi dự án có hợp đồng khách
hàng (`Upstream`) ở `ContractStatuses.Signed` (`Signed`/`InProgress`/`OnHold`/`Settled`/`Liquidated`): cổng
3, NICON Góp ý lập trình v2 câu 2. Hợp đồng mua vào (`Downstream`) và hợp đồng đã hủy không
khoá mã (không có lịch sử trạng thái để biết hợp đồng hủy từng ký hay chưa; bản nháp có thể
đã ghi ngày ký dự kiến). Khoá tính theo hợp đồng đang gắn với dự án lúc đổi mã. Chi tiết dự án trả `codeLocked` để giao diện làm mờ
nút. Quyền `operations.projects.rename` mặc định chỉ có `SUPER_ADMIN` và `ADMIN`; migration
`RestrictProjectCodeRenameToAdmins` gỡ quyền này khỏi mọi vai trò khác và mọi baseline nhóm vai trò trên DB đã seed (Down
chỉ trả lại cho `SALES_MANAGER` và `BGD`). Liên kết
giữa module không đổi vì dùng `OperationalProjectId`; thư mục Drive gốc được đổi tên (giữ
Drive ID), trạng thái ở `latestCodeChange`. Lịch sử mã có `entityType=ProjectCode`,
`action=Renamed`; client định danh mục lịch sử bằng cả entity type và ID. Migration
`AddProjectCodeAuditAndDesignVendors` (rollback mất lịch sử đổi mã) cũng gỡ các quyền nhạy
cảm mặc định khỏi baseline nhóm `FINANCE`.

**Vòng đời.** Không có archive/restore dự án (DEC-08); `Completed`/`Cancelled` giữ lịch sử,
gỡ dự án chỉ qua xoá vĩnh viễn. Archive cấp tài liệu (như As-Built) không archive dự án.

**Hủy dự án và khóa ghi** (001 FR-100, FR-101). `PUT /{id}` bắt buộc `rowVersion` (thiếu trả
`400`, cũ trả `409`). Chuyển sang `Cancelled` cần `reason` từ 3 đến 1.000 ký tự
(`PROJECT_CANCEL_REASON_REQUIRED`) và ghi lịch sử dự án `action=Cancelled`. Còn hồ sơ chặn thì
trả `400` `PROJECT_CANCEL_BLOCKED` với `params` gồm `projectCode`,
`contracts{cancellable,settled,hiddenCount}`, `materialRequests{visible,hiddenCount}`,
`paymentRequests{toReject,approved,hiddenCount}` và `variationOrders{visible,hiddenCount}`; mã
chỉ liệt kê hồ sơ người gọi được xem. Thao tác ghi bị chặn trên dự án đã hủy trả `400`
`PROJECT_CANCELLED_CONTRACT` (tạo hoặc chuyển hợp đồng) hoặc `PROJECT_CANCELLED_RECORD_ACTION`
(yêu cầu vật tư, đề nghị thanh toán, đợt chi, phiếu nhập kho, phát sinh), kèm `params.projectCode`.

Việc hủy và các đường ghi đó lấy cùng application lock
`operational-project:mutation:{projectId}` (`ProjectMutationLock`) ở đầu giao dịch, trước mọi
khóa khác, và đọc trạng thái sau khi có khóa. Nhiều dự án thì khóa theo ID tăng dần. Chờ quá
15 giây trả `409`. Đường ghi mới vào hợp đồng, yêu cầu vật tư, đề nghị thanh toán hoặc phát sinh
phải dùng cùng khóa. Lịch sử dùng bảng `operational_project_team_history` và JSON hiện có.

**WBS và tiến độ tổng.** `NodeId` là khoá ổn định qua các revision; `WbsCode` là mã hiển
thị (bắt buộc, ≤ 80 ký tự, không trùng trong revision). UI gợi ý mã theo vị trí cây; mã task
gói công việc cũng duy nhất trong gói. NICON chưa có mẫu đánh số WBS chung (D-03): không áp
regex hay template cố định. Resource request, QA/QC, QS lưu `projectScheduleNodeId` thuộc
revision đã ban hành mới nhất; server lấy mã từ revision, bỏ mã client gửi; không ban hành
revision bỏ node đang được dùng. Dữ liệu cũ chỉ được link khi mã khớp đúng một node.

**Công việc trong khung tiến độ tổng.** `ProjectScheduleFrame` là nơi duy nhất quyết định:
ngày bắt đầu mới sớm hơn mốc bị từ chối; kết thúc sau mốc của đầu việc phòng ban và công việc
thiết kế cần `scheduleOverrunReason` (≤ 500) trong `POST`/`PUT` công việc; nhiệm vụ thi công,
đề xuất nguồn lực, QA/QC và QS giữ khung cứng. Thiếu lý do trả `400` với
`code = SCHEDULE_OVERRUN_REASON_REQUIRED` và
`params = { wbsCode, itemEnd, taskEnd, daysOver, contractDaysOver }`; client gửi lại cùng thân
kèm lý do. Lịch sử ở bảng `project_schedule_overruns`, đọc qua
`GET /api/work-packages/{id}/tasks/{taskId}/schedule-overruns` và
`GET /api/operational-projects/{id}/design-schedule/tasks/{taskId}/schedule-overruns`.
Công việc trả `scheduleFrame` (`Inside`, `OverrunExplained`, `OverrunUnexplained`,
`OutsideFrame`, `startsBeforeItem`). Revision trả `linkedTaskWarnings`: tính trực tiếp khi
Nháp hoặc Chờ duyệt, lấy từ `PublishedFrameWarningsJson` sau khi phát hành. Thông báo trong
ứng dụng dùng mẫu `project.schedule.overrun`. Preview `action=Publish` cũng trả
`linkedTaskWarnings` và token gắn với danh sách đó; danh sách đổi thì duyệt trả `409`.
Lưu công việc (phòng ban, thiết kế, thi công) và phát hành cùng giữ khóa
`project-schedule-frame-{projectId}` (`ProjectScheduleFrame.LockAsync`) trong giao dịch.

Email trình, ban hành, trả lại và đổi người duyệt của tiến độ tổng xếp hàng ở
`approval_emails` theo [6.3](#63-email-ứng-dụng) (preview `action=Submit&recipientUserId=...`
hoặc `action=Publish`; `Reject` không cần), mã `project-schedule.*`. Mỗi lần phát hành chỉ xếp một email: người gửi duyệt ở To, người
phát hành và người theo dõi ở CC. Email lỗi theo hàng
đợi chung: thử lại sau 1, 5, 15, 60 phút, rồi `NeedsAction` và **Gửi lại** ở
`/admin/email-queue`. Màn kiểm tra email tiến độ của từng dự án và API
`emails/needs-review`, `resolve` đã bỏ.

**Chuyển sang Thiết kế trước hợp đồng.** `POST /api/opportunities/{id}/design-project`
cần quyền `crm.opportunities.manage`, `operations.projects.manage` và quyền xem Dự án.
Nếu Cơ hội chưa gắn Dự án, gửi `operationalProjectId` của Dự án cùng khách hàng.
Server gắn Dự án và tạo hồ sơ giai đoạn Ý tưởng trong cùng giao dịch. Tên hồ sơ lấy từ Dự án.
Có thể gửi `contractId`, `startDate`, `deadline` và `note` (tối đa 4.000 ký tự).
Các trường `designManagerUserId`, `designLeadUserId` và `directMembers` cần quyền
quản lý đội Dự án. API từ chối Cơ hội đã Thua và chặn liên kết mới cho khách đã lưu trữ.
Nếu Dự án đã có hồ sơ còn hiệu lực và người gọi có quyền xem, API trả hồ sơ đó
với `created: false`. Gửi lại cùng `Idempotency-Key` trả kết quả ban đầu.

**Nhiều luồng thiết kế.** Một dự án có nhiều Design Project; một hợp đồng có tối đa một.
Field số ít cũ trả luồng cũ nhất; đọc hợp đồng không mượn luồng của hợp đồng khác.

- Đội ngũ tách theo luồng (thành viên gốc có `DesignProjectId = null`). Mỗi luồng có một
  Design Manager và một Design Lead, đồng bộ với `ProjectManagerUserId` và
  `DesignLeadUserId`; PM của dự án là role gốc riêng.
- Quyền hồ sơ từng thành viên: `PUT .../team/members/{memberId}/design-permissions`
  (`canView`, `canCreate`, `canUpdate`, `canDelete`; chỉ quản lý đội đổi được; không hạn
  chế được Design Manager/Lead chính). Duyệt, phát hành và xoá vẫn là gate riêng.
- Pháp lý chỉ giao cho thành viên gốc (`LEGAL_MEMBER_INVALID`); trách nhiệm thiết kế của
  Punch thuộc luồng của Punch (`PUNCH_DESIGN_MEMBER_INVALID`).
- Giao việc, duyệt, CC mới cần cả membership (`isActive`) và tài khoản (`isUserActive`)
  đang hoạt động. Picker user phân trang tối đa 100; `departmentId` âm trả `400`
  `PEOPLE_DEPARTMENT_FILTER_INVALID`.

**Ranh giới `DesignProjectId`.** Task thi công, nhật ký, Punch, nghiệm thu, hoàn công và bàn
giao còn lưu `DesignProjectId` (permit đã lưu `OperationalProjectId`); HSE, Cung ứng, RFQ, Tài chính, tài liệu dự án lưu
`OperationalProjectId`. Aggregate liên module mới phải dùng `OperationalProjectId`; API cũ
phải xác định đúng một dự án trước khi phát sự kiện liên module. Không thêm khoá dự án thứ
hai khi chưa có backfill, quy tắc unique, chính sách xung đột, rehearsal và rollback.

**Chuyển hồ sơ Thi công sang Dự án (Q-16, bước 1).** Migration `AddOperationalProjectToConstructionRecords`
thêm `OperationalProjectId` cho `construction_tasks`, `site_diaries`, `punch_items`,
`acceptance_records`, `as_built_documents`, `handover_records`. Kiểm tra trước chỉ đọc và chỉ
xét bộ hồ sơ có dòng trong sáu bảng: `THROW 51032` khi Dự án của bộ hồ sơ khác Dự án của hợp
đồng, `THROW 51033` khi bộ hồ sơ không có Dự án và hợp đồng cũng không cho Dự án; thông báo
liệt kê mã bộ hồ sơ để xử lý tay. Bộ hồ sơ còn lại chưa gắn Dự án được gắn theo hợp đồng
(`Down` không hoàn tác việc gắn và không đồng bộ vai trò đội).
Sau backfill, migration kiểm tra toàn vẹn (`THROW 51034`) trước khi đặt NOT NULL. Danh sách bộ
hồ sơ được gắn và số nhóm đã trùng khoá trong cùng một Dự án (không chặn) chỉ hiện qua
`PRINT`, mà `dotnet ef` không hiển thị; trước khi chạy, lấy danh sách bằng truy vấn chỉ đọc
dưới đây và lưu cùng bản sao lưu. Không dùng `dotnet ef migrations script`
để thử vì `THROW` không dừng các lô sau; chạy `dotnet ef database update` trên bản sao có
sao lưu. API tạo của sáu loại trả `400 {code:"DESIGN_PROJECT_WITHOUT_PROJECT", field:"designProjectId"}`
khi bộ hồ sơ chưa gắn Dự án; `PUT /api/design-projects/{id}` cho gắn Dự án một lần, chỉ vào Dự án
người gọi xem được (không thì `404`), vì việc gắn thêm đội của bộ hồ sơ vào Dự án; đổi sang
Dự án khác vẫn bị chặn. Bước 2 (dưới) chuyển nhiệm vụ thi công, nhật ký và Punch; bước 3
chuyển nghiệm thu, hoàn công và bàn giao.

```sql
-- Bộ hồ sơ có hồ sơ Thi công: chặn (51032, 51033) hoặc sẽ gắn theo hợp đồng
WITH used AS (
  SELECT DesignProjectId FROM construction_tasks UNION SELECT DesignProjectId FROM site_diaries
  UNION SELECT DesignProjectId FROM punch_items UNION SELECT DesignProjectId FROM acceptance_records
  UNION SELECT DesignProjectId FROM as_built_documents UNION SELECT DesignProjectId FROM handover_records)
SELECT dp.ProjectCode, dp.OperationalProjectId, c.OperationalProjectId AS ContractProjectId,
  CASE WHEN dp.OperationalProjectId IS NOT NULL AND c.OperationalProjectId IS NOT NULL
         AND dp.OperationalProjectId <> c.OperationalProjectId THEN '51032'
       WHEN dp.OperationalProjectId IS NULL AND c.OperationalProjectId IS NULL THEN '51033'
       WHEN dp.OperationalProjectId IS NULL THEN 'attach' END AS Outcome
FROM design_projects dp LEFT JOIN contracts c ON c.Id = dp.ContractId
WHERE dp.Id IN (SELECT DesignProjectId FROM used)
  AND (dp.OperationalProjectId IS NULL OR dp.OperationalProjectId <> c.OperationalProjectId);
```

**Q-16 bước 2: nhiệm vụ thi công, nhật ký và Punch thuộc Dự án.** Migration
`MoveConstructionWorkKeysToProject` cho `DesignProjectId` của `construction_tasks`, `site_diaries`
và `punch_items` nhận null (bộ hồ sơ thiết kế nguồn), đổi khoá ngoại sang `Restrict` và chuyển
chỉ mục duy nhất sang `(OperationalProjectId, TaskCode)`, `(OperationalProjectId, DiaryDate)`,
`(OperationalProjectId, PunchCode)`. Trước khi đổi chỉ mục, kiểm tra chỉ đọc `THROW 51035` liệt kê
từng cặp trùng (`task <Dự án>/<mã>`, `diary <Dự án>/<ngày>`, `punch <Dự án>/<mã>`); đổi mã hoặc
ngày của một bản trong mỗi cặp bằng tay rồi chạy lại. `Down` dừng với `THROW 51036` khi còn dòng
không có bộ hồ sơ nguồn, hoặc tiến độ CM đã lưu có mục không có bộ hồ sơ; gắn bộ hồ sơ cho các
dòng đó hoặc giữ migration.

- `GET /api/construction-tasks`, `/api/site-diaries`, `/api/punch-items` nhận `operationalProjectId`;
  `designProjectId` vẫn lọc theo bộ hồ sơ nguồn. Phản hồi thêm `operationalProjectId`,
  `operationalProjectCode`, `operationalProjectName`; `designProjectId` có thể là `null`.
- `POST` của ba loại nhận `operationalProjectId` và `designProjectId` tùy chọn. Thiếu cả hai trả
  `400 CONSTRUCTION_PROJECT_REQUIRED`; bộ hồ sơ thuộc Dự án khác trả
  `400 DESIGN_PROJECT_OTHER_PROJECT` (`field: designProjectId`). `PUT` không đổi Dự án và bộ hồ sơ
  nguồn. Mã nhiệm vụ, mã Punch và ngày nhật ký đang dùng duy nhất theo Dự án; hai người lấy cùng mã tiếp
  theo thì người sau nhận `409 CONSTRUCTION_CODE_CONFLICT` và gửi lại. Ngày đã có nhật ký của Dự
  án trả `400 SITE_DIARY_DATE_TAKEN`, kể cả khi hai người lưu cùng ngày cùng lúc. Tiến độ CM
  tìm công việc cha theo WBS trên cả Dự án, nên hai nhiệm vụ trùng WBS trả `CM_SCHEDULE_wbsDuplicate`.

**Lưu trữ phụ lục hợp đồng (FR-040 đến FR-042, #739).** Danh sách cần `crm.contracts.view` và giữ phạm vi đọc hợp đồng. Danh sách trả cả bản lưu trữ, kèm `archivedFromStatus`, `archivedAt`, `archivedByName`, `archiveReason` và `restoreUntil`. Các thao tác bên dưới áp dụng cho hợp đồng mình phụ trách hoặc khi có `crm.contracts.view.all`. Ngoài phạm vi trả `404`.

| Yêu cầu | Quyền | Kết quả |
|---|---|---|
| `POST /api/contracts/{id}/appendices/{voId}/archive` với `{ reason }` | `crm.contracts.appendix-archive` | `204`. Lý do sau khi cắt khoảng trắng cần từ 3 đến 500 ký tự (`400 CONTRACT_APPENDIX_ARCHIVE_REASON_INVALID`). Đã lưu trữ trả `409 CONTRACT_APPENDIX_ALREADY_ARCHIVED`. Phiếu phát sinh, đợt QS hoặc phiên bản BOQ đang dùng phụ lục trả `409 CONTRACT_APPENDIX_IN_USE` với tên hồ sơ trong `params.records`. |
| `POST /api/contracts/{id}/appendices/{voId}/restore` | `crm.contracts.appendix-restore` | `200` kèm phụ lục. Bản còn dùng trả `400 CONTRACT_APPENDIX_NOT_ARCHIVED`. Quá hạn trả `409 CONTRACT_APPENDIX_RESTORE_EXPIRED`. |
| `GET /api/contracts/{id}/appendices/{voId}/deletion-impact` | `crm.contracts.appendix-purge` | `DeletionImpactResponse` cho bản đã lưu trữ. Bản còn dùng trả `400 CONTRACT_APPENDIX_NOT_ARCHIVED`. |
| `DELETE /api/contracts/{id}/appendices/{voId}` với `{ planToken, confirmation }` | `crm.contracts.appendix-purge` | `204`. Nhập số hợp đồng và số phụ lục theo dạng `HD-001 #2`. Mã sai trả `400 CONTRACT_APPENDIX_CONFIRMATION_MISMATCH`. Kế hoạch cũ trả `409 CONTRACT_APPENDIX_DELETION_PLAN_CHANGED`. Mục chặn trả `409 CONTRACT_APPENDIX_DELETION_BLOCKED`. |

Lưu trữ và khôi phục phụ lục Đã gửi duyệt hoặc Đã duyệt cần thêm `crm.contracts.view.all`. Thiếu quyền trả `403 CONTRACT_APPENDIX_LOCKED_NEEDS_APPROVER`. Lưu trữ chụp hạn từ `SiteSettingsService.GetArchiveRetentionDaysAsync`. Khôi phục trả trạng thái trước khi lưu trữ, giữ nguyên dữ liệu duyệt và tệp, và không gửi lại email yêu cầu duyệt. Các phép tính giá trị dùng phụ lục `Approved`. Số phụ lục của hợp đồng bỏ các dòng `Archived`.

Ba thao tác chạy trong giao dịch Serializable. Xóa vĩnh viễn tính lại ảnh hưởng trong giao dịch và dùng dịch vụ tài liệu để xếp dọn bản đồng bộ. Nhật ký ghi `contract.vo.archive`, `contract.vo.restore` hoặc `contract.vo.purge` cùng lý do, hạn và trạng thái trước khi lưu trữ.

Migration cho `contract_appendices` thêm năm cột cho phép null gồm `ArchivedFromStatus` (`nvarchar(20)`), `ArchivedAt` và `RestoreUntil` (`datetime2`), `ArchivedByUserId` (`int`, chỉ mục và khóa ngoại `NoAction` tới `users.Id`), và `ArchiveReason` (`nvarchar(500)`). `Status` giữ `nvarchar(20)`, nhận giá trị `Archived` và được EF dùng để kiểm tra cập nhật đồng thời. Dữ liệu cũ giữ các cột mới là null. `Down` cần dừng bằng `THROW` khi còn dòng `Status = 'Archived'`.

**Lưu trữ nhật ký công trường (FR-070).** `GET /api/site-diaries` nhận `archived=true|false`
(mặc định `false`). `statusCounts` dùng cùng bộ lọc lưu trữ. Mỗi dòng và
`GET /api/site-diaries/{id}` trả `archivedAt`, `archivedByName`, `archiveReason`,
`restoreUntil`. Các trường này là `null` khi nhật ký còn dùng. Bản đã lưu trữ từ chối
`PUT`, `submit`, `confirm` và `reopen` với `400 SITE_DIARY_ALREADY_ARCHIVED`. Mọi thao tác
vẫn kiểm tra quyền truy cập Dự án.

- `POST /api/site-diaries/{id}/archive` cần quyền `construction.diary.archive`.
  Thân `{ reason }` dài từ 3 đến 500 ký tự sau khi cắt khoảng trắng. Trả `204`,
  `400 SITE_DIARY_ARCHIVE_REASON_INVALID` hoặc `409 SITE_DIARY_ALREADY_ARCHIVED`.
- `POST /api/site-diaries/bulk-archive` cần cùng quyền và thay cho `/bulk-delete`.
  Thân `{ ids, reason }` nhận tối đa 100 ID. Trả `{ requested, archivedIds, failures }`.
  Mỗi mục trong `failures` gồm `id`, `message` và `code` (nếu có).
- Lưu trữ hoặc khôi phục nhật ký Đã gửi hay Đã xác nhận cần thêm quyền
  `construction.diary.confirm`. Thiếu quyền trả `403 SITE_DIARY_LOCKED_NEEDS_CONFIRM`; lưu trữ
  hàng loạt ghi mã này vào `failures`.
- `POST /api/site-diaries/{id}/restore` cần quyền `construction.diary.restore`.
  Trả nhật ký ở trạng thái cũ và bỏ qua kiểm tra BB-04. Lỗi có thể trả về là
  `409 SITE_DIARY_RESTORE_DATE_TAKEN`, `409 SITE_DIARY_RESTORE_EXPIRED` hoặc
  `400 SITE_DIARY_NOT_ARCHIVED`.
- `GET /api/site-diaries/{id}/deletion-impact` và `DELETE /api/site-diaries/{id}`
  cần quyền `construction.diary.purge` và bản đã lưu trữ. `GET` trả `DeletionImpactResponse`.
  `DELETE` nhận `{ planToken, confirmation }` và trả `204`, hoặc
  `409 SITE_DIARY_DELETION_PLAN_CHANGED` khi kế hoạch đã đổi.

**Lưu trữ nghiệm thu, hoàn công và bàn giao (FR-073 đến FR-075).** Ba route `/api/acceptance-records`,
`/api/as-built-documents` và `/api/handover-records` không còn `DELETE` thẳng và `/bulk-delete`.
Danh sách và `/export` nhận `archived=true|false` (mặc định `false`). Nghiệm thu và bàn giao trả
`archivedAt`, `archivedByName`, `archiveReason`, `restoreUntil`. Hoàn công trả `removedAt`,
`removedByName`, `removeReason`, `restoreUntil`, vì `archivedAt` ở đó là mốc khóa hồ sơ cũ.

- `POST /{id}/archive` (`{ reason }`, 3 đến 500 ký tự) và `POST /bulk-archive` (`{ ids, reason }`,
  tối đa 100 ID, không có cho bàn giao) cần `construction.<loại>.archive`. Loại là `acceptance`,
  `asbuilt` hoặc `handover`.
- `POST /{id}/restore` cần `construction.<loại>.restore`.
- `GET /{id}/deletion-impact` và `DELETE /{id}` (`{ planToken, confirmation }`) cần
  `construction.<loại>.purge` và bản đã lưu trữ.
- Nghiệm thu và hoàn công Submitted hoặc Approved cần thêm quyền `approve`
  (`403 RECORD_ARCHIVE_NEEDS_APPROVE`). Bản Approved khi Dự án đã bàn giao, hoặc cổng 6, 7 đang
  chờ hay đã duyệt, trả `409 RECORD_IS_GATE_EVIDENCE`.
- `POST /{id}/status` đưa bản Approved sang trạng thái khác (trừ khóa hồ sơ hoàn công) cũng áp hai
  điều kiện trên.
- Mã lỗi khác: `RECORD_ARCHIVE_REASON_INVALID`, `RECORD_ALREADY_ARCHIVED`, `RECORD_NOT_ARCHIVED`,
  `409 RECORD_ARCHIVED`, `RECORD_RESTORE_EXPIRED`, `RECORD_DELETION_PLAN_CHANGED`,
  `RECORD_CONFIRMATION_MISMATCH`, `RECORD_TITLE_TAKEN`, `RECORD_HANDOVER_EXISTS`,
  `409 RECORD_PURGE_BLOCKED` (tệp đang đồng bộ hoặc là bằng chứng của hồ sơ khác) và
  `RECORD_ARCHIVE_CONFLICT` (một dòng lưu trữ hàng loạt vừa bị thay đổi).

Migration `AddConstructionRecordArchive` thêm cột lưu trữ cho ba bảng và đổi chỉ mục một bàn giao
mỗi Dự án thành chỉ tính bản chưa lưu trữ. `Down` tạo lại chỉ mục cũ nên sẽ lỗi nếu một Dự án có
bản lưu trữ kèm một bản bàn giao khác; xóa vĩnh viễn hoặc gộp dữ liệu đó trước khi hạ cấp.

**Lưu trữ sáu loại hồ sơ công trường (FR-076 đến FR-080).** Gốc route: `/api/construction-tasks`,
`/api/punch-items`, `/api/operational-projects/{projectId}/hse-violations`, và
`.../construction/{resource-requests|qa-qc/dossiers|qs-batches}`. Sáu loại không còn `DELETE` thẳng;
công việc và Punch không còn `/bulk-delete`. Danh sách nhận `archived=true|false` (mặc định `false`).

- `POST /{id}/archive` (`{ reason }`) và `POST /{id}/restore` trả `200 { id }`.
- `POST /bulk-archive` (`{ ids, reason }`, 1 đến 100 ID) chỉ có cho công việc và Punch. Máy chủ thử
  lại các dòng bị `RECORD_SITE_ARCHIVE_BLOCKED` sau mỗi lượt còn lưu trữ được, nên cả chuỗi phụ
  thuộc lưu trữ được trong một lần.
- `GET /{id}/deletion-impact` và `DELETE /{id}` (`{ planToken, confirmation }`) cần bản đã lưu trữ.
  Bản PDF của hồ sơ đã khóa bị xóa cùng hồ sơ; PDF đang đồng bộ hoặc đang là bằng chứng thì trả
  `409 RECORD_PURGE_BLOCKED`.
- Quyền là `construction.<loại>.archive|restore|purge`, kèm `view`. Quyền duyệt cần thêm theo trạng
  thái nằm ở bảng FR-077 (`403 RECORD_ARCHIVE_NEEDS_APPROVE`).
- Mã lỗi riêng: `409 RECORD_SITE_ARCHIVE_BLOCKED` (`params.records`),
  `409 RECORD_SITE_PREDECESSOR_ARCHIVED`, `409 RECORD_RESTORE_BOQ_CHANGED`,
  `409 RECORD_RESTORE_BOQ_EXCEEDED`, `409 RECORD_RESTORE_WBS_REMOVED` (hạng mục WBS đã gỡ khỏi tiến độ công bố), `409 RECORD_IS_GATE_EVIDENCE`, `409 RECORD_ARCHIVED` khi ghi vào
  bản đã lưu trữ, `400 RECORD_ARCHIVE_BULK_LIMIT`. Tạo revision cho đề nghị thanh toán có đợt QS đã
  lưu trữ trả `409 RECORD_QS_BATCH_ARCHIVED` (`params.records` là mã đợt). Lưu trữ đợt QS đã ghi nhận
  gửi chủ đầu tư trả `409 RECORD_QS_BATCH_DISPATCHED` (`params.records` là mã đợt).

Khác biệt giữa sáu loại nằm trong `Services/SiteArchivePolicies.cs` (mỗi loại một
`ISiteArchivePolicy`); luồng chung ở `SiteRecordArchiveService`. Thêm loại mới thì thêm một policy và
đăng ký trong `ServiceCollectionExtensions`. Migration `AddSiteRecordArchive` thêm bốn cột lưu trữ cho
sáu bảng; `Down` dừng bằng `THROW` khi còn bản đã lưu trữ.

`GET /api/site-settings/archive-retention` (`system.settings.view`) trả `{ days, max }`.
`PUT` (`system.settings.manage`) nhận `{ days }` và trả số ngày đã lưu cùng giới hạn.
Mặc định 30 ngày, nhận số nguyên từ 1 đến 365. Giá trị ngoài khoảng trả
`400 ARCHIVE_RETENTION_DAYS_INVALID`. Máy chủ ghi hạn lúc lưu trữ nhật ký hoặc vô hiệu hóa
đầu việc phòng ban. Worker chỉ tự xóa đầu việc phòng ban đã hết hạn.
- Punch nguyên nhân `Design` không có bộ hồ sơ nguồn trả `400 DESIGN_PUNCH_REQUIRES_DOSSIER` khi
  tạo, sửa hoặc xác nhận. `POST /api/punch-items/{id}/verify` nhận `designProjectId` để gắn bộ hồ sơ
  nguồn một lần khi Punch chưa có (cùng Dự án, không thì `400 DESIGN_PROJECT_OTHER_PROJECT`); đổi bộ đã
  có trả `400 PUNCH_SOURCE_DOSSIER_FIXED`; gắn khi nguyên nhân khác `Design` trả
  `400 PUNCH_SOURCE_DOSSIER_DESIGN_ONLY`. Sửa Punch không đổi nguyên nhân hay người chịu trách nhiệm
  thì không kiểm lại phân loại, nên Punch mất bộ hồ sơ nguồn vẫn sửa được. Ghi chú nguyên nhân chỉ
  được kiểm lại khi nguyên nhân khác `Design`. Xác nhận lại lỗi đã `Verified` trả `400`. Hai người
  cùng sửa một Punch khi trạng thái hoặc bộ hồ sơ nguồn vừa đổi thì người sau nhận
  `409 PUNCH_CHANGED`.
- `POST /api/punch-items/{id}/cancel` cần `construction.punch.view`, `construction.punch.manage`
  và `construction.punch.verify`, cùng phạm vi Dự án như `/verify`. Có thể gửi `resolutionNote`. Máy chủ đặt trạng thái `Cancelled` và ghi nhật ký
  `punch-item.status`. `POST /api/punch-items/{id}/status` từ chối `Verified` và `Cancelled`, kể cả
  giá trị số dạng chuỗi (`"3"`, `"4"`), với mã `400 PUNCH_STATUS_REQUIRES_ACTION`.
- Chuyển trạng thái không hợp lệ (gồm huỷ lại lỗi `Cancelled` và xác nhận lại lỗi `Verified`) trả
  `400 PUNCH_TRANSITION_REFUSED`. `resolutionNote` dài tối đa 2,000 ký tự ở `PUT` và mọi endpoint đổi trạng thái.
- Người xử lý Punch và người phụ trách nhiệm vụ phải là tài khoản đang hoạt động và thấy được Dự án
  (đội Dự án hoặc `operations.projects.view.all`), nếu không trả `400 CONSTRUCTION_ASSIGNEE_OUTSIDE_PROJECT`
  (`field: assigneeUserId` hoặc `ownerUserId`). `PUT` chỉ kiểm khi đổi người. Ô chọn người lấy id từ
  `GET /api/punch-items/assignable-users` và `GET /api/construction-tasks/assignable-users` (cần quyền
  `manage`, nhận `operationalProjectId` hoặc `designProjectId`).
- **Công việc thi công (#950).** Người phụ trách mới còn phải có `construction.tasks.view` (hoặc quyền đọc cả
  phân hệ `construction.view`), nếu không trả `400 CONSTRUCTION_ASSIGNEE_NO_TASK_VIEW`. `GET /api/my-work` có
  nguồn `ConstructionTask`; báo cáo ngày nhận cùng các nguồn đó. Khi đơn nghỉ việc đến ngày làm việc cuối,
  `HrRequestService` chuyển công việc thi công chưa xong sang người nhận đủ điều kiện và ghi nhật ký
  `construction-task.update`. Khi đã có kế hoạch CM công bố, đổi % thực tế, ngày thực tế hoặc trạng thái
  Hoàn thành đòi đúng Chỉ huy trưởng được phân công, nếu không trả `400 CONSTRUCTION_PROGRESS_REPORTER_ONLY`;
  `GET /api/construction-tasks/{id}` trả `progressReporterUserId` (null khi chưa có kế hoạch công bố). Công việc
  mới luôn là `Planned` 0%, chuyển sang `Completed` thì tính 100%. `PUT /api/construction-tasks/{id}` nhận
  `expectedUpdatedAt` (cũ thì `409`) và `predecessorTaskIds` (lưu cùng giao dịch). Báo cáo thực tế ở kế hoạch CM
  nhận thêm `actualStart`, `actualEnd` tùy chọn (sai thì `400 CM_SCHEDULE_actualDateInvalid`).
- Migration `GrantConstructionHeadTaskRights` cấp một lần `construction.tasks.manage/archive/restore` cho
  Trưởng bộ phận Thi công; `CmScheduleTabWording` đổi nhãn tab trên DB đã có.
- Gắn bộ hồ sơ nguồn mà người gọi không xem được trả `400 DESIGN_PROJECT_NOT_VIEWABLE`: khi tạo cả
  ba loại và khi xác nhận Punch.
- Quyền đọc và ghi theo Dự án (`ProjectAccessService.CanAccessConstructionRecordsAsync`): đội Dự
  án (PM, người tạo, thành viên đang hoạt động) và `operations.projects.view.all`. Người ngoài đội
  nhận `404`.
- Nhật ký đầu tiên của Dự án (không còn theo bộ hồ sơ) cần BB-04 còn hiệu lực. Bản vẽ của nhiệm
  vụ lấy từ IFC đã phát hành của mọi bộ hồ sơ cùng Dự án mà người gọi xem được. Báo cáo dự án mở
  nhiệm vụ bằng `projectId=<Dự án>&taskId=<id>`.
- Xóa bộ hồ sơ thiết kế gỡ `DesignProjectId` của ba loại (nhóm `Unlink` trong bảng ảnh hưởng) và
  giữ chúng dưới Dự án; xóa Dự án xóa chúng (nhóm `Delete`).

**Q-16 bước 3: nghiệm thu, hoàn công và bàn giao thuộc Dự án.** Migration
`MoveAcceptanceHandoverKeysToProject` cho `DesignProjectId` của `acceptance_records`,
`as_built_documents` và `handover_records` nhận null, đổi khoá ngoại hoàn công sang `Restrict`
(trước là `Cascade`) và chuyển chỉ mục duy nhất sang `(OperationalProjectId, AcceptanceCode)`,
`(OperationalProjectId, DocumentCode)` và `OperationalProjectId` (một bàn giao mỗi Dự án). Kiểm
tra trước chỉ đọc `THROW 51037` liệt kê từng cặp trùng (`acceptance <Dự án>/<mã>`,
`asbuilt <Dự án>/<mã>`, `handover <Dự án>`); đổi mã một bản trong mỗi cặp, hoặc xoá một bàn
giao hay chuyển nó sang Dự án khác (huỷ không đủ vì kiểm tra tính mọi trạng thái), bằng tay
rồi chạy lại. `Down` dừng với `THROW 51038` khi còn dòng không có bộ hồ sơ
nguồn.

- `GET /api/acceptance-records`, `/api/as-built-documents`, `/api/handover-records` và hai
  `/export` nhận `operationalProjectId`; `designProjectId` vẫn lọc theo bộ hồ sơ nguồn. Phản hồi
  thêm `operationalProjectId`, `operationalProjectCode`, `operationalProjectName`;
  `designProjectId` có thể là `null`. CSV có cột Dự án trước cột bộ hồ sơ.
- `POST` của ba loại nhận `operationalProjectId` và `designProjectId` tùy chọn, với các mã lỗi
  của bước 2 (`CONSTRUCTION_PROJECT_REQUIRED`, `DESIGN_PROJECT_OTHER_PROJECT`,
  `DESIGN_PROJECT_NOT_VIEWABLE`, `409 CONSTRUCTION_CODE_CONFLICT`), cùng `DESIGN_PROJECT_NOT_FOUND`
  khi bộ hồ sơ nguồn không còn và `CONSTRUCTION_PROJECT_NOT_ON_TEAM` khi người tạo nghiệm thu
  hoặc bàn giao không ở trong đội Dự án. `DESIGN_PROJECT_NOT_FOUND` áp cho cả sáu loại hồ sơ thi
  công. Mã `A-nnn` và `AB-nnn` cấp
  theo Dự án; tiêu đề hoàn công không trùng trong Dự án (không phân biệt hoa thường). `PUT` không
  đổi Dự án và bộ hồ sơ nguồn.
- Mọi thành viên đội Dự án tạo được nghiệm thu; hạng mục gắn kèm phải cùng Dự án. Người phụ
  trách bàn giao phải thấy được Dự án (`400 CONSTRUCTION_ASSIGNEE_OUTSIDE_PROJECT`); ô chọn lấy
  id từ `GET /api/handover-records/assignable-users`. Chỉ PM của Dự án và người có
  `construction.handover.view.all` đổi được người phụ trách, người khác nhận
  `400 HANDOVER_RESPONSIBLE_CHANGE_FORBIDDEN`.
- Quyền đọc và ghi theo đội Dự án như bước 2. Xem mọi Dự án giữ quyền riêng của module:
  `construction.acceptance.view.all` cho nghiệm thu và hoàn công, `construction.handover.view.all`
  cho bàn giao. Người ngoài đội nhận `404`. Ghi bàn giao (tạo, sửa, chuyển trạng thái, hoàn tất,
  lưu trữ) ngoài đội cần thêm `construction.handover.manage.all`. Trưởng phòng Thi công (`DEPT_HEAD:CONSTRUCTION`) có
  cả hai quyền này: duyệt nghiệm thu và hoàn công, xem bàn giao của mọi Dự án. PM, Quản lý thiết
  kế và Trưởng bộ phận Thiết kế không có (seed `construction.acceptance.*`, `construction.handover.*`,
  dấu `*` chỉ khớp một đoạn). Migration `ScopeCompletionRecordGrantsToTeam` thu các quyền đó của ba
  vai trò trên dữ liệu đang chạy một lần và ghi một dòng `audit_logs`; ADMIN cấp lại được trong Vai trò.
- `DELETE` (và xoá nhiều) chỉ cho bản chưa gửi hoặc đã huỷ: nghiệm thu `Draft`, `Rejected`,
  `Cancelled`; hoàn công `Draft`, `Cancelled`; bàn giao `Draft`, `Cancelled`. Bản khác trả
  `400 CONSTRUCTION_RECORD_LOCKED`; xoá nhiều từ chối cả lô khi có một bản bị khoá. UI ẩn nút
  xoá của bản bị khoá.
- Điều kiện sẵn sàng bàn giao đếm nghiệm thu đã duyệt, hạng mục hoàn công bắt buộc và Punch
  chưa xử lý trên mọi hồ sơ của Dự án, kể cả hồ sơ không có bộ hồ sơ nguồn.
- Xóa bộ hồ sơ thiết kế gỡ `DesignProjectId` của ba loại (nhóm `Unlink`), kể cả hoàn công và
  tệp của nó. Xóa Dự án xóa chúng (nhóm `Delete`); tệp còn lại của chúng chặn việc xóa và bảng
  ảnh hưởng dẫn tới `/admin/construction/{acceptance|asbuilt|handover}?projectId=<Dự án>`.

**Tài liệu dự án và Drive.** `ProjectDocument` là catalog và sidecar đồng bộ; SQL quyết
định catalog, quyền và trạng thái.

- Upload tay lưu bản host riêng tư và bản ghi `Pending` (kể cả khi Drive tắt); worker đẩy
  lên Drive, đọc lại so byte và SHA-256 rồi mới xoá bản host. Lệch thì giữ bản host.
- File của module nguồn (báo giá, hợp đồng, Basic Design, Shop Drawing, permit, nghiệm thu,
  hoàn công, bàn giao, khảo sát) stage sidecar cùng transaction với bản ghi gốc và chỉ gỡ
  được ở module nguồn. File lịch sử chưa có sidecar không được tự tìm.
  `ProjectDocumentResponse.managedPath` là đường dẫn lưu của file do module nguồn sở hữu (rỗng với file
  upload tay). Màn hình của bản ghi nguồn khớp file của mình với sidecar theo `sourceEntityType`,
  `sourceRecordId` và `managedPath` (`OwnedFileDriveActions`, dùng chung `SyncedFileActions`
  và `useProjectDocumentActions`), rồi hiện trạng thái, Mở Drive, Kiểm tra lại, Gửi lại.
  Các thao tác gọi lại `verify` và `retry` của dự án, nên vẫn cần `operations.projects.manage`.
- Đổi dự án của Opportunity, Contract, Design Project, Survey chuyển file sang dự án mới và
  xếp hàng xoá replica cũ. Survey luôn phải có dự án.
- Quyền đọc theo category của module sở hữu (thiết kế `design.*.view`, pháp lý
  `permit.checklists.view`, khảo sát `crm.surveys.view`, tiền thiết kế
  `crm.opportunities.view`, tài chính `finance.payments.view`...) cộng quyền module nguồn;
  file chưa phân loại không mở cho thành viên.
- Drive là nguồn chuẩn cho file đã đồng bộ và file tạo thẳng trong thư mục managed: sửa từ
  xa được phản ánh, file vào thùng rác thì đánh dấu xoá. Sửa đồng thời trên sidecar nguồn cũ
  tạo mục xung đột tới khi người có quyền chọn **Keep both**.
- Thư mục Concept/Basic/Shop được khởi tạo nền sau khi chuyển giao, không gọi Drive trong
  transaction nghiệp vụ.
- Đây là tập con, chưa hoàn tất hợp đồng Drive toàn khách hàng; phải kiểm trên môi trường
  thật, mock không đủ.

### 9.2 Gói công việc phòng ban (Department work-package)

`DepartmentWorkPackage` là aggregate giao việc liên phòng, route `/api/work-packages`
(và `/api/v1`).

- Gói Project cần `OperationalProjectId`. `kind` trả về là `Contract` khi có
  `ContractId`, ngược lại `Project` (không cần migration). Request `Contract` mới cần
  hợp đồng cùng dự án; request `Project` cũ có `ContractId` vẫn nhận và trả
  `Contract`; filter `kind=Project` loại gói có liên kết. Gói General nhắm mọi phòng
  đang hoạt động (product owner, 29/10/2026); không tạo vỏ dự án trùng. Gói Internal
  từ chối mọi tham chiếu root nghiệp vụ; tạo gói Internal cần cả
  `work.packages.manage` và `work.packages.assign`, người gọi phải là lead được chọn
  trong cùng role group. Gói Internal lưu mọi role group tham gia; mỗi task có một role
  group phụ trách và kiểm assignee/approver theo nhóm đó.
- Subtask (`department_work_tasks.ParentTaskId`, migration `AddWorkTaskSubtasks`):
  cha chưa kết thúc, cùng gói, không đổi cha sau khi tạo. Trạng thái và tiến độ cha
  được rollup từ con trực tiếp; tiến độ gói chỉ tính task lá. Task cha không nhận cập
  nhật tiến độ hoặc xác minh trực tiếp, không có KPI; lệnh hoàn thành cha yêu cầu xác
  nhận và hoàn tất mọi hậu duệ chưa được xác minh trong cùng transaction. Task lá có
  thể hoàn thành hoặc hủy độc lập với trạng thái cha. Không cho phép liên kết tiền
  nhiệm giữa task với tổ tiên/hậu duệ; các liên kết loại này đã tồn tại không chặn
  cập nhật tiến độ. Request cũ bỏ `parentTaskId` không gỡ liên kết.
- Phụ thuộc trong cùng gói, không vòng; bắt đầu tiến độ cần gói Active và task trước đã
  xong. Tiến độ người được giao đơn điệu tăng; hủy là trạng thái kết thúc. Gói và lịch
  sử snapshot commit cùng transaction. Hoàn thành task cha kiểm tra cả tiền nhiệm của
  chính task cha, không chỉ của các task con được hoàn thành cùng. Task `Disabled`
  không chặn tiền nhiệm và không có trong danh sách chọn tiền nhiệm.
- Xóa task là vô hiệu hóa mềm: cả cây chuyển sang `Disabled`, lưu trạng thái
  trước đó và người/thời điểm thao tác. Chỉ gốc cây mở được thao tác khôi phục;
  khôi phục trước `restoreUntil` trả từng task về trạng thái cũ. Worker chạy mỗi giờ,
  xóa cứng cây đã hết hạn sau khi dọn tệp; lỗi dọn tệp giữ nguyên cây để thử lại.
  Xóa vĩnh viễn sớm (cây hoặc cả nhóm) không còn chặn vì tệp đính kèm: bản ghi và
  tệp cùng bị xóa. Cả thao tác thủ công và worker dọn tệp trước khi lưu thay đổi.
  Nếu dọn tệp lỗi, hệ thống giữ bản ghi để thử lại và bỏ qua tệp đã mất.
  Có thể yêu cầu xóa vĩnh viễn sớm ở cây `Disabled` sau khi xem ảnh hưởng và
  xác nhận mã, plan token, rowVersion. Không cho vô hiệu hóa một cây chứa cây
  `Disabled` lồng bên trong; cần xử lý cây bên dưới trước để tránh nhập nhằng
  thời hạn và khôi phục. Hủy task cha bỏ qua cây `Disabled` (giữ metadata
  khôi phục/xóa); vô hiệu hóa hoặc xóa cứng toàn bộ việc con không đổi trạng
  thái/tiến độ task cha. Task `Disabled` không tham gia kiểm tra phát hành tiến
  độ tổng và không nhận email thay đổi tiến độ.
- Gói Completed về `Active` qua PUT: xoá `CompletedAt`, ghi snapshot `Reopened`, giữ
  tiến độ/xác minh. Cancelled là trạng thái cuối.
- Trang chi tiết gói hiển thị đường hoàn tất và trạng thái giấy phép liên kết
  của từng task Pháp lý. UI tải permit theo `operationalProjectId` để khóa nút
  Hoàn thành khi permit chưa `Issued`, thiếu `IssuedAt` hoặc `IssuedFilePath`;
  liên kết mở `/admin/permits?operationalProjectId=...&permitId=...`. Lỗi quyền
  hoặc tải permit không chặn trang; server vẫn kiểm tra khi hoàn thành.
- File đính kèm task (`AddWorkTaskAttachments`): kiểm 20 MB và đuôi như tài liệu
  nghiệp vụ, API không trả đường dẫn public. UI tải nội dung riêng tư và xem trước
  PDF, Word, ảnh qua `AdminFilePreview`; Excel tải về. Xoá dọn file host trước rồi mới
  ẩn bản ghi; dọn thất bại thì thử lại được và chặn plan xoá gói. Chưa stage lên Drive.
  Backup thư mục `wwwroot/files/business-documents/work-tasks` cùng database.
- KPI `VerifiedWorkTaskCount` chỉ đếm task được xác minh độc lập, giao cho người được
  đánh giá, trong kỳ. Định nghĩa seed mặc định inactive.

| Method | Path | Permission | Mục đích |
|---|---|---|---|
| `GET` | `/api/work-packages` | `work.packages.view` | List có scope, lọc ở server |
| `GET` | `/api/work-packages/options` | `view` + `manage` hoặc `assign` | Phòng, user, KPI công việc |
| `GET` | `/api/work-packages/{id}`, `/{id}/history` | `work.packages.view` | Chi tiết, access flags, ETag; lịch sử bất biến |
| `POST`/`PUT` | `/api/work-packages`, `/{id}` | `work.packages.manage` | Tạo/sửa gói, hợp đồng tuỳ chọn, vòng đời |
| `GET`/`DELETE` | `/{id}/deletion-impact`, `/{id}` | `manage` + scope quản lý | Xoá cứng với mã, planToken, rowVersion, idempotency key |
| `POST`/`PUT` | `/{id}/tasks`, `/{id}/tasks/{taskId}` | `work.packages.assign` | Thêm/sửa task (WBS, phụ thuộc, CC, KPI) chưa kết thúc |
| `PUT` | `/{id}/tasks/{taskId}/priority` | `work.packages.view`; người phụ trách có `progress`, hoặc `assign` + lead | Đổi mức ưu tiên đầu việc chưa bắt đầu hoặc đang làm; yêu cầu rowVersion, idempotency key |
| `DELETE` | `/{id}/tasks/{taskId}` | `work.packages.archive` + task scope | Vô hiệu hóa task và toàn cây con; yêu cầu rowVersion, idempotency key |
| `POST` | `/{id}/tasks/{taskId}/restore` | `work.packages.restore` + task scope | Khôi phục trước `restoreUntil` khi nhóm và gói thầu nguồn chưa kết thúc. Cần rowVersion và idempotency key. |
| `GET`/`DELETE` | `/{id}/tasks/{taskId}/deletion-impact`, `/{id}/tasks/{taskId}/permanent` | `work.packages.purge` + task scope | Xem ảnh hưởng và xóa cứng cây Disabled; xác nhận mã, plan token, rowVersion, idempotency key; chặn nếu tệp chưa dọn |
| `GET`/`POST`/`DELETE` | `/{id}/tasks/{taskId}/attachments[/{attachmentId}[/content]]` | `view` + scope gói; tải lên và xóa cần `progress` (upload: lead hoặc người thao tác được task, không áp dụng task `Cancelled`/`Disabled`; xóa: cùng quyền đó, cộng quyền dọn cây `Disabled`; lead vẫn dọn được gói đã đóng) | Một file multipart `file` mỗi request kèm `Idempotency-Key`; mỗi tệp tối đa theo `GET /api/site-settings/upload-limits/workTasks` (mặc định 20 MB, 1–100 MB) |
| `PUT` | `/{id}/tasks/{taskId}/progress` | `work.packages.progress` + task scope | Người được giao, trưởng nhóm, PM dự án hoặc người giữ `manage` trong phòng sở hữu nhóm cập nhật task (task Pháp lý: người được giao, PM dự án, người giữ `manage-all`); hoàn thành cha xác nhận các task con đang thực hiện, giữ nguyên task đã hủy; hủy cha cascade trạng thái xuống toàn cây con; task lá Completed/Cancelled có thể mở lại InProgress, không áp dụng cho Verified. Khi mở lại (và khi `verify` trả về), server bỏ qua `progressPercent` của client và khôi phục cột `ProgressBeforeCompletion` (1–99, không có thì 1); đầu việc đã hủy khi đang dưới 100% giữ nguyên phần trăm đó |
| `POST` | `/{id}/tasks/{taskId}/verify` | `work.packages.verify` | Xác minh độc lập đầu việc đã xong (`confirm: false` kèm `reason` để trả về) |
| `POST`/`PUT` | `/{id}/input-price-offers[/{offerId}]` | `work.packages.progress` | Thêm/sửa offer giá đầu vào (Draft/Rejected) |
| `POST` | `/{id}/input-price-offers/{offerId}/approval-email-preview`, `/{id}/finance-review/approval-email-preview` | `progress` + scope phòng | Preview email duyệt, token 15 phút |
| `POST` | `/{id}/input-price-offers/{offerId}/submit`, `/{id}/finance-review/submit` | `work.packages.progress` | Trình duyệt độc lập |
| `POST` | `/{id}/input-price-offers/{offerId}/decision`, `/{id}/finance-review/decision` | `work.packages.verify` | Duyệt/từ chối; người duyệt được chọn lúc gửi |
| `PUT` | `/{id}/finance-review` | `work.packages.progress` | Lưu checklist Tài chính – Kế toán |
| (xem [10.4](#104-boq-trong-gói-giá-đầu-vào)) | `/{id}/boq-workbooks` | | BOQ trong gói giá đầu vào |

**Ai thao tác đầu việc (spec 001 FR-097).** Task scope: người được giao, PM dự án, người giữ `manage-all`, và với gói không phải Pháp lý thêm trưởng nhóm hoặc người giữ `manage` thuộc phòng sở hữu nhóm. Cùng phòng với đầu việc không đủ. Người ngoài task scope gọi `progress` nhận `400 WORK_TASK_OPERATE_FORBIDDEN` (gói Pháp lý trả 404). `archive`, `restore`, `purge` là quyền riêng. `RbacSeeder` cấp một lần lúc thêm quyền: `archive` và `restore` cho nơi đang giữ `manage`; `view`, `progress` cho `SITE_QAQC`, thêm `verify` cho `SITE_COMMANDER`; `approve-price` cho PM và Trưởng bộ phận Cung ứng. Cặp mà quản trị viên đã gỡ theo nhật ký không được cấp lại. Với gói dự án, phòng của đầu việc không còn mở quyền xem; người giữ `manage` thuộc phòng sở hữu nhóm vẫn xem được.

**Duyệt giá (FR-099).** Gói `ProcurementInputPricing`: người duyệt báo giá đầu vào và BOQ phải giữ `work.packages.verify` và `work.packages.approve-price`. `GET /{id}/approvers` chỉ trả người đủ cả hai; xem trước và gửi trả `400 WORK_PACKAGE_PRICE_APPROVER_NOT_ELIGIBLE` (`field` = `approverUserId`). Endpoint quyết định không đổi.

Mức ưu tiên (spec 001 FR-047 đến FR-050, 003 FR-038, 005 FR-069): `priority` là `Low`, `Medium`, `High` hoặc
`Urgent` trên đầu việc phòng ban, công việc tiến độ thiết kế và công việc công trường; request tạo/sửa bỏ trống
nghĩa là `Medium` khi tạo và giữ nguyên khi sửa. Đổi riêng mức ưu tiên:
`PUT /api/work-packages/{id}/tasks/{taskId}/priority`,
`PUT /api/operational-projects/{projectId}/design-schedule/tasks/{taskId}/priority` (người phụ trách hoặc người quản lý
tiến độ; rowVersion, idempotency key) và `PUT /api/construction-tasks/{id}/priority` (người phụ trách hoặc
`construction.tasks.manage`). `GET /api/construction-tasks` nhận `priority=High,Urgent`, tiến độ thiết kế nhận
`priority=High`. Đổi mức phải kèm `reason` (1 đến 500 ký tự) ở ba endpoint trên, hoặc `priorityReason` khi sửa việc
bằng request Sửa; thiếu lý do thì trả lỗi và giữ nguyên mức. Mỗi lần đổi ghi một dòng `task_priority_changes`
(`Source` là `WorkTask`, `DesignTask` hoặc `ConstructionTask`, `TaskId`, mức cũ và mới, lý do, người đổi và tên lúc đổi,
giờ đổi; không có khóa ngoại nên còn khi việc bị xóa). Đọc lịch sử, mới nhất trước:
`GET /api/work-packages/{id}/tasks/{taskId}/priority-history`,
`GET /api/operational-projects/{projectId}/design-schedule/tasks/{taskId}/priority-history` và
`GET /api/construction-tasks/{id}/priority-history`. Logic chung ở `Services/TaskPriorityHistory.cs`. Ở `GET /api/my-work`, `isPriority` nghĩa là thuộc mục Việc ưu tiên.

KPI trên đầu việc (spec 001 FR-046): `GET /api/work-packages/options` trả thêm `kpiPositionId` cho chỉ số và người dùng (vị trí của
tháng hiện tại) để form chỉ hiện chỉ số của người phụ trách. Đầu việc trả thêm `kpiDefinitionNameKey` và `ccUserNames`. Server
từ chối `kpiDefinitionId` ở nhóm `Internal`, giữ liên kết cũ khi chỉ số và người phụ trách không đổi, và không đếm việc nội bộ
vào `VerifiedWorkTaskCount`. Hộp chi tiết đầu việc ở frontend mở bằng `/admin/work-packages/{id}?taskId={taskId}`.

Email duyệt (quyết định của người dùng 25/10/2026; quy tắc chung ở
[6.3](#63-email-ứng-dụng)):

- Trình offer giá đầu vào hoặc Finance review bắt buộc preview; client cũ phải thêm
  bước này. Trình lại bản ghi đã Submitted trả bản ghi, không xếp email mới.
- Lead phòng được giao phải đang hoạt động, khác tác giả, có `work.packages.verify`
  và email hợp lệ theo `ContactValidation`; nếu không thì chặn trình.
- Preview nhận `{ approverUserId, ccUserIds }` tuỳ chọn; rỗng thì người duyệt là
  lead, CC rỗng. CC là người dùng đang hoạt động, tối đa 20, bỏ trùng và bỏ người
  duyệt; danh sách gợi ý (`GET .../email-contacts`) chỉ có người có email hợp lệ và
  xem được nhóm công việc (có `work.packages.view` và qua cùng quy tắc với mở nhóm,
  `work.packages.view.all` tính là xem được); preview từ chối CC không xem được nhóm (`400`). Người CC thiếu email bị bỏ qua
  khi gửi (cảnh báo CC thuộc FR-042, chưa làm); `toEmail`/`ccEmails` bị `400`. Người duyệt và CC được gắn vào
  token; submit không ghi đè được.
- Email đi qua hàng đợi chung (`input-price-offer.*`, `finance-review.*`,
  `work-package-boq.*`), gồm cả email kết quả duyệt và trả lại. Detail trả
  `approvalEmails` (50 dòng mới nhất) và `ccEmails`; UI poll trạng thái tối đa 2 phút.
  Email `Pending` hoặc `Sending` chặn xoá vĩnh viễn.

Xoá gói: tính lại plan trong transaction serializable, xoá task, CC/phụ thuộc, người
tham gia, lịch sử, offer/dòng, Finance review, translations. Checklist permit/tender
độc lập được giữ và gỡ link task; Project, Contract, Opportunity, Quote, Tender giữ
nguyên; BOQ của gói được giữ và gỡ link. Chặn khi: giá đầu vào đã dùng (kể cả snapshot
phiên bản báo giá), báo giá đã gửi dùng commercial review, lần nộp thầu dùng Finance/
kế hoạch, kích hoạt pháp lý của hợp đồng, file nguồn còn lại. API này không xoá file
local hay Drive. Thành công trả `204`. Xoá Operational Project coi gói là `Delete`;
xoá Contract/Opportunity coi tham chiếu là `Unlink`.

#### Tổng quan công việc

`GET /api/work-overview/{projects|progress|quantity|cost}?scope=Company|Department|Mine&department=<key>` và
`GET /api/work-overview/departments` (`WorkOverviewController`, cần `operations.projects.view`; `scope=Company` cần
thêm `.view.all`; `quantity` cần `construction.qs.view`, `cost` cần `finance.profit.view`, cùng `.view.all` ở nhóm công ty).
Máy chủ trả 403 khi người gọi không được xem nhóm hoặc vành; `quantity` và `cost` với `scope=Department` trả 400
`WORK_OVERVIEW_NO_DEPARTMENT_SOURCE`.

Mỗi vành trả `state` (`Ready`, `NoProjects`, `NoData`), `percent`, `segments`, `includedCount`/`totalCount` và `rows`
(một dòng mỗi dự án, kèm `reason` khi chưa có số liệu). Chỉ vành chi phí trả số tiền. Công thức ở
`Services/WorkOverviewMath.cs`, truy vấn ở `Services/WorkOverviewService.cs`; số liệu tiến độ lấy từ bản chụp của hôm
nay hoặc hôm qua.

#### Việc cá nhân trong Việc của tôi

`POST /api/my-work/tasks` (`work.packages.progress`, bắt buộc `Idempotency-Key`) và `PUT /api/my-work/tasks/{id}`
nhận `{ name, plannedStart, plannedEnd, priority?, note? }` (PUT thêm `rowVersion`) và trả
`{ id, workPackageId, code, rowVersion }`. Máy chủ đặt người thực hiện là người gọi và đưa việc vào nhóm nội bộ
riêng `PERSONAL-{userId}-{phòng}-{n}`. Mã lỗi: `PERSONAL_TASK_NO_DEPARTMENT`, `PERSONAL_TASK_DATES`,
`PERSONAL_TASK_CLOSED`. Cập nhật %, đánh dấu xong và hủy dùng
`PUT /api/work-packages/{packageId}/tasks/{taskId}/progress`. `GET /api/my-work` trả thêm `isDueToday`, `isEarly`,
`isPersonal` và `note` (chỉ cho việc cá nhân). Giao diện: `components/admin/mywork/PersonalTaskDialog.tsx`.

Địa chỉ tab cũ của Việc của tôi (`?tab=attention|approvals|plan|board`) và `/admin/daily-reports` chuyển hướng
sang `?tab=overview` hoặc `?tab=manage&section=...`.

#### Chờ tôi duyệt trong Việc của tôi

`GET /api/my-work/approvals` (chỉ cần đăng nhập; mỗi nguồn tự kiểm quyền) trả `{ items: PendingApprovalItemResponse[] }`
(`source`, `id`, `code`, `title`, `projectCode`, `submittedAt`, `submittedByName`, `stepName`, `isConfirmation`,
`linkUrl`), xếp theo `submittedAt` cũ nhất trước. `PendingApprovalService` chạy lần lượt từng nguồn
(`PendingApprovalSources`), mỗi nguồn một truy vấn thu hẹp rồi áp đúng quy tắc mà hành động quyết định của nguồn đó dùng.
Quy tắc nằm một chỗ trong `ApprovalDecisionRules`; hành động quyết định và danh sách cùng gọi nó, nên không lệch nhau:

| Nguồn | Ai thấy | Quy tắc dùng chung |
|---|---|---|
| `Quote` | người duyệt bước hiện tại, còn đúng vai trò và quyền | `QuoteApproverMayDecide` + `IQuoteApprovalEmailService.CanDecideAsync` |
| `ContractReview` | người của bước hiện tại, không phải người gửi hay chủ hợp đồng | `ContractReviewTurnOf` + `QuoteApprovalChain.CanDecideAsync` |
| `TenderStage` | `StageApproverUserId`, còn đúng vai trò của bước và quyền xem gói thầu, không phải người gửi hay người phụ trách | `TenderStageApproverMayApprove`, `TenderService.StageApproverCandidates` |
| `ContractAppendix` | người có `crm.contracts.view.all`, trừ người gửi | `ContractAppendixMayBeDecidedBy` |
| `InputPriceOffer`, `FinanceReview`, `WorkPackageBoq` | người duyệt đã chọn, hoặc trưởng gói với hồ sơ cũ, có `work.packages.verify`; không phải người lập | `IsNamedApprover`, `WorkPackageRecordMayBeDecidedBy` |
| `TaskConfirmation` | `ApproverUserId ?? LeadUserId` của việc `Completed`, gói `Active`, không phải người thực hiện | `IsNamedApprover` (người xác nhận khác người thực hiện nên việc luôn cần xác nhận, xem `RequiresConfirmation`) |
| `BoqRevision`, `MaterialRequest` | PM của dự án hoặc BGĐ (vai trò `BGD`), có `proc.boq.approve` / `proc.material-requests.approve`, không phải người lập hay người gửi duyệt BOQ | `ProjectRecordDecisionBlockOf`, `IsBoardMemberAsync` |
| `VariationOrderCheck`, `VariationOrder` | quyền `cm-review` (trừ người lập); PM trong hạn mức B hoặc người có `approve-over-limit` | `VariationOrderMayBeChecked`, `VariationOrderDecisionBlockOf` |
| `ScheduleExtension` | PM hiện tại của dự án có `construction.schedule-extensions.approve`, không phải người lập; dự án còn mở | `ScheduleExtensionService.DecideAsync` |
| `IfcRelease` | người giữ bước hiện tại của gói `PendingCheck` / `PendingApproval` (Chủ nhiệm hoặc PM chính, tra live), còn `design.ifc.release`, không phải người lập, chưa quyết định bước nào của lần gửi này | `ApprovalDecisionRules.IfcDecisionBlockOf`, `IfcPersonAlreadyDecided` |
| `DesignTask`, `DesignReview` | `DesignApprovalInboxService.PendingTasks` / `PendingReviews` | cùng truy vấn với trang duyệt thiết kế |
| `QuantityPlan` | PM hiện tại của dự án, có `construction.qs.plan.approve`, không phải người đã lưu hay gửi bản đó | `QuantityPlanApproverMayDecide` |
| `CmSchedule`, `ProjectSchedule` | PM ghi trên mốc CM; người duyệt ghi trên bản tiến độ tổng thể | `CmBaselineApproverMayDecide`, `ProjectScheduleService.IsEligibleApproverAsync` |

Khác với hành động quyết định: quản trị viên (`IsAdministratorAsync`) vẫn quyết định được hồ sơ gói công việc nhưng không
thấy chúng ở danh sách này. Yêu cầu vật tư, BOQ dự án và phụ lục hợp đồng dùng cùng quy tắc ở cả hai nơi. Hành động quyết
định trả lỗi có mã: `PROJECT_RECORD_AUTHOR_CANNOT_DECIDE` khi người lập hoặc người gửi duyệt tự quyết, `PROJECT_RECORD_PM_OR_BOARD_ONLY` khi người
quyết không phải PM của dự án hay BGĐ (kể cả Cung ứng và Admin), `MATERIAL_REQUEST_BOARD_ONLY` khi yêu cầu vật tư vượt hạn
mức A mà người quyết không thuộc BGĐ, `CONTRACT_APPENDIX_SUBMITTER_CANNOT_DECIDE` khi người gửi
phụ lục tự duyệt hoặc từ chối. Trang chi tiết yêu cầu vật tư và BOQ đọc `canDecide` (`IProcurementService.MayDecideProjectRecordAsync`,
cùng quy tắc) để chỉ hiện Phê duyệt / Từ chối cho người được quyết định.
Chưa nối: biên bản nghiệm thu, nhật ký công trường, giấy phép, đề nghị thanh toán, hồ sơ hoàn công, bản vẽ thi công.
Test: `PendingApprovalsControllerTests` (mỗi nguồn: người duyệt thấy, người lập và người ngoài không thấy, hồ sơ rời danh sách
khi đã quyết định qua endpoint thật; người lập đồng thời là người duyệt cũng không thấy).

#### Liên quan trong Việc của tôi

`MyWorkService` trả thêm công việc có `relation = "Related"` khi người dùng được CC trên việc đó, hoặc là người thực hiện việc đứng trước hay đứng sau nó. Việc `Disabled` bị bỏ qua; người thực hiện chính của việc vẫn thấy nó là `Assigned`. Người liên quan không kéo được thẻ trên bảng. Khi trạng thái việc đổi (cập nhật tiến độ hoặc xác nhận), `DepartmentWorkPackageService.NotifyRelatedAsync` gửi mẫu `work-task.related-status-changed` cho người được CC và người thực hiện việc trước, việc sau, trừ người thực hiện việc đó, người vừa thao tác và người đã ngừng hoạt động.

#### Ủy quyền duyệt

Bảng `approval_delegations` (người ủy quyền, người nhận, `StartDate`, `EndDate` kiểu `date` tính cả hai ngày, `Sources` là danh sách nguồn cách nhau bằng dấu phẩy hoặc `null` cho mọi nguồn duyệt, lý do, người tạo, người thu hồi). Mỗi lần duyệt thay ghi một dòng `approval_delegation_uses`: nguồn, id hồ sơ, hành động (`approve`, `reject`, `return`, `confirm`; phiếu khiếu nại: `resolve`, `close`, `reopen`, `upload`), thời điểm, và ảnh chụp mã, tiêu đề, đường dẫn của hồ sơ lúc quyết định (`RecordCode`, `RecordTitle`, `LinkUrl`, có từ migration `AddApprovalDelegationUseRecord`; dòng cũ để trống).

Nguồn ủy quyền được nằm ở `ApprovalDelegationRules.DelegableSources`: `QuantityPlan`, `Quote`, `ContractReview`, `ContractAppendix`, `TenderStage`, `InputPriceOffer`, `FinanceReview`, `WorkPackageBoq`, `TaskConfirmation`, `BoqRevision`, `MaterialRequest`, `VariationOrderCheck`, `VariationOrder`, `DesignTask`, `CmSchedule`, `ProjectSchedule`, `ScheduleExtension`. `DesignReview` không ủy quyền được vì người nhận hồ sơ thiết kế chỉ góp ý, không quyết định. `ContractAppendix` và `VariationOrderCheck` đi tới mọi người có quyền tương ứng, nên người cùng vai trò tự quyết như chính mình và không ghi dòng duyệt thay. Mỗi nguồn có một quyền xem (`ApprovalDelegationRules.ViewPermissionOf`) dùng cho lịch sử duyệt thay. Nguồn `Complaint` (xử lý phiếu PH-12, #748) không phải duyệt: `null` không bao gồm nó (`ApprovalDelegationRules.ApprovalSources`), phải nêu đích danh; chọn đủ mọi nguồn duyệt thì lưu `null`. Ủy quyền chỉ có `Complaint` không xét quyền duyệt; có `Complaint` thì người nhận phải giữ `operations.complaints.handle`. Danh sách `candidates` gồm thêm người giữ quyền này khi người ủy quyền giữ nó.

API `api/approval-delegations`. Các endpoint quản lý cần quyền `work.packages.view`, giống trang Việc của tôi: `GET` danh sách (500 ủy quyền mới nhất, `hasMore` báo còn bản cũ hơn), `GET candidates` (mỗi người có `canApprove`, `canHandleComplaints`), `GET delegators` (mỗi người có `canHandleComplaints`), `POST` tạo, `POST {id}/revoke`. Hai endpoint phục vụ các trang quyết định chỉ cần đăng nhập: `GET on-behalf` trả các hồ sơ người gọi duyệt thay hôm nay (nguồn, id mà endpoint quyết định dùng, tên người ủy quyền); `GET uses?source=&recordId=` trả lịch sử duyệt thay của một hồ sơ cho người có quyền xem của nguồn đó (riêng `Complaint`: người xem được đúng phiếu đó), hoặc cho chính hai người của ủy quyền. Chỉ ADMIN và SUPER_ADMIN (vai trò hệ thống) xem mọi ủy quyền, tạo ủy quyền cho người khác và thu hồi bất kỳ ủy quyền nào. Lỗi trả `{ code, message }`:

| Mã | Khi nào |
|---|---|
| `DELEGATION_DELEGATOR_INVALID`, `DELEGATION_DELEGATE_INVALID` | người không tồn tại, đã ngừng hoạt động, hoặc tự ủy quyền cho mình |
| `DELEGATION_PERMISSION_MISMATCH` | người nhận thiếu một trong các quyền duyệt của người ủy quyền (vai trò và phòng không xét) |
| `DELEGATION_DELEGATOR_NOT_HANDLER` | nguồn có `Complaint` mà người ủy quyền không giữ `operations.complaints.handle` |
| `DELEGATION_HANDLE_PERMISSION_MISSING` | nguồn có `Complaint` mà người nhận không giữ `operations.complaints.handle` |
| `DELEGATION_START_IN_PAST`, `DELEGATION_END_BEFORE_START` | ngày không hợp lệ (theo múi giờ hiển thị) |
| `DELEGATION_SCOPE_INVALID` | nguồn không ủy quyền được, ví dụ `DesignReview` |
| `DELEGATION_REASON_REQUIRED` | thiếu lý do |
| `DELEGATION_OVERLAP` | người ủy quyền đã có ủy quyền trùng ngày và trùng ít nhất một nguồn |
| `DELEGATION_REDELEGATION` | trong cùng khoảng ngày và cùng nguồn, người nhận đang ủy quyền cho người khác, hoặc người ủy quyền đang duyệt thay người khác |
| `DELEGATION_NOT_ALLOWED` (403) | tạo hộ, xem danh sách người ủy quyền, hoặc thu hồi khi không phải người ủy quyền hay ADMIN |
| `DELEGATION_NOT_REVOCABLE` | ủy quyền đã hết hạn hoặc đã thu hồi |
| `DELEGATION_BUSY` | khóa ứng dụng đang bị giữ quá 15 giây |

Trùng lặp tính theo từng nguồn: một người có thể ủy quyền phiếu yêu cầu vật tư cho A và phát sinh cho B trong cùng ngày. Tạo và thu hồi chạy trong một giao dịch giữ `sp_getapplock` trên khóa `approval-delegations`, nên hai lần tạo cùng lúc không cùng vượt qua kiểm tra trùng (`ApprovalDelegationConcurrencyTests`, cần `NICON_SQL_TEST_CONNECTION`).

Mọi endpoint quyết định đi qua `IApprovalDelegationService.DecideAsync` và có `[DelegableDecision(nguồn)]`. Nếu người gọi không tự quyết được hồ sơ, `PendingApprovalService.OnBehalfAsync` tìm hồ sơ đó trong danh sách chờ của người ủy quyền, trong phạm vi ủy quyền, và người gọi không phải người lập. Quyết định chạy dưới mã người ủy quyền, nên hạn mức A và B của người đó vẫn áp dụng. Lần lưu của quyết định kiểm lại `RevokedAt`: ủy quyền bị thu hồi trong lúc đang quyết thì quyết định thất bại với `409`. Dòng `approval_delegation_uses` lưu bằng lần lưu của chính quyết định, trong cùng giao dịch; quyết định lỗi hoặc không tìm thấy hồ sơ thì bỏ dòng đó. Nhật ký kiểm toán ghi sau khi thành công. `PendingApprovalItemResponse.OnBehalfOfUserName` đánh dấu hồ sơ chờ người khác trong Chờ tôi duyệt.

Quyền xem của người nhận nằm ở `IProjectAccessService.ReachesDelegatedRecordAsync`. Người nhận chỉ chạm tới hồ sơ đang chờ người ủy quyền: đọc (`GET`, `HEAD`) và gọi endpoint quyết định có `[DelegableDecision]` của đúng nguồn, không gọi được thao tác ghi khác. Dự án mở cho người nhận khi có hồ sơ của dự án đó đang chờ (`Entry.ProjectId`); hợp đồng mở khi hợp đồng chờ người ủy quyền kiểm tra; nhóm công việc mở khi có hồ sơ của nhóm đang chờ (`Entry.WorkPackageId`). Trang tổng quan và dòng thời gian của dự án cũng mở theo quy tắc này, nhưng người nhận không thuộc dự án không thấy danh sách hồ sơ thiết kế trên trang đó. Bản tiến độ tổng thể đang chờ cũng hiện cho người nhận. Danh sách tài liệu của dự án vẫn chỉ dành cho thành viên; khung tài liệu ghi rõ điều đó. Hồ sơ thiết kế mở khi có đầu việc của hồ sơ đang chờ (`Entry.DesignProjectId`), người nhận chỉ đọc. Quyết định xong thì quyền này hết. Người nhận nhận thông báo `approval-delegation.created` và `approval-delegation.revoked`.

Giao diện dùng `useOnBehalfDecisions` để hiện nút quyết định và nhãn "Duyệt thay" trên trang của từng nguồn, và `DelegatedDecisionHistory` để hiện "A duyệt thay B". Xác nhận đầu việc chỉ hiện lịch sử trên trang Ủy quyền duyệt, để danh sách đầu việc không gọi API cho từng dòng. Tài khoản PM thứ hai (`0911000027`) chỉ được tạo khi seed dữ liệu mẫu (môi trường Development), dùng cho E2E.

#### Bảng (Kanban) trong Việc của tôi

Dạng **Bảng** (`pages/admin/MyWorkBoard.tsx`) đọc `GET /api/my-work?from&to`, mặc định tháng hiện tại. Với công việc trong nhóm,
mỗi dòng trả thêm `containerId`, `rowVersion` và `requiresVerification`
(`DepartmentWorkPackageService.RequiresConfirmation`: mọi việc giao cho người khác đều cần người giao xác nhận, theo Góp ý v2
mục 4; chỉ việc nội bộ mà `ApproverUserId ?? LeadUserId` trùng người thực hiện mới xong khi hoàn thành. Việc dự án, việc có
KPI, lập hồ sơ thầu và pháp lý vẫn cần người xác nhận độc lập ngay từ lúc tạo, `RequiresIndependentVerification`). Migration
`ConfirmEarlierInternalTaskCompletions` chuyển việc nội bộ đã `Completed` theo luật cũ sang `Verified` với
`VerifiedAt = CompletedAt` để chúng không quay lại hàng chờ xác nhận. Cột: `Planned`/`NotStarted` là Mới; `Completed` cần xác nhận
là Chờ xác nhận; `Completed` không cần xác nhận và `Verified` là Xong; trạng thái còn lại là Đang làm. Chuyển thẻ gọi
`PUT /api/work-packages/{id}/tasks/{taskId}/progress` (`InProgress` hoặc `Completed`) hoặc `POST .../verify`. Việc cần xác nhận
chỉ nhận đích Xong khi đang ở Chờ xác nhận, vì xác nhận việc chưa hoàn thành luôn bị từ chối. Luật quyền nằm
ở máy chủ và lỗi trả về được hiện nguyên văn. Đầu việc thiết kế chỉ đọc. Test: `MyWorkBoardTests`,
`e2e/smoke/admin-my-work-board.spec.ts`.

### 9.3 Kiểm soát liên phòng trước hợp đồng

`DepartmentWorkPackage.Purpose` chọn luồng; mỗi purpose gắn một phòng nhận và một
bản ghi nguồn (migration `AddPrecontractDepartmentControls`, `Purpose` mặc định
`General`). Mọi purpose trước hợp đồng từ chối `ContractId`.

| Purpose | Phòng | Nguồn | Ghi chú |
|---|---|---|---|
| `ProcurementInputPricing` | `PROCUREMENT` | `SourceOpportunityId` | Chứa `ProcurementInputPriceOffer` (dòng, vendor, mã tham chiếu NCC, tiền tệ, hiệu lực) và BOQ upload |
| `FinanceCommercialReview` | `FINANCE` | `SourceQuoteId` | Ghim `ReviewedQuoteVersion` khi lưu |
| `FinanceTenderReview` | `FINANCE` | `SourceTenderId` | |
| `TenderPlanning` | role group phụ trách đang hoạt động | `SourceTenderId` + dự án của Tender | Ngày gói không quá hạn nộp; mỗi Tender/phòng một gói không huỷ; mọi task cần người xác minh độc lập, KPI tuỳ chọn |

Offer và Finance review dùng chung vòng đời `Draft → Submitted → Approved | Rejected`;
chỉ sửa ở Draft/Rejected, từ chối cần lý do, tác giả không tự quyết
(`CreatedByUserId == callerUserId` bị từ chối), offer đã được báo giá tham chiếu là
bất biến.

Gate ở server:

- Gửi báo giá cho khách (`QuoteService`) cần `FinanceCommercialReview` `Approved`
  trong gói không huỷ có `SourceQuoteId`, và báo giá phải có `OperationalProjectId`.
  Báo giá lên phiên bản mới sau khi sửa trọng yếu cần review mới. Response Finance
  review (kể cả lồng trong `GET /api/work-packages`) có `reviewedQuoteVersion`;
  package có `sourceQuoteVersion`. UI hợp đồng chọn hồ sơ theo phiên bản
  (`selectQuoteFinanceReview`), không theo thời gian cập nhật.
- Ký hợp đồng Upstream có Quote (`ContractService`): cùng điều kiện review cho phiên
  bản hiện tại, áp ở tạo đã ký, update, transition và gắn Quote vào hợp đồng đã ký.
- Gắn `inputPriceOfferId` vào báo giá chỉ khi offer `Approved`, còn hạn, thuộc gói
  `ProcurementInputPricing` cùng dự án; báo giá lưu `InputPriceSnapshotJson`.
- Nộp thầu (`TenderService`): có `OperationalProjectId`, ít nhất một gói
  `TenderPlanning` đã xong và `FinanceTenderReview` `Approved`. Cổng 2 (`Tender.GateTwoCheckedAt`,
  `GateTwoApprovedAt`): ở `Stage = Submission` các endpoint `stage-approval/*` chạy luồng
  `tenders/submit` (bước 1 kiểm tra, bước 2 phê duyệt, mỗi bước một người). `GetReadinessAsync` trả
  `GATE2_APPROVAL_REQUIRED` khi chưa qua Cổng 2 và `TENDER_MARGIN_BELOW_THRESHOLD` khi biên
  `(BidSubtotal - CostSubtotal) / BidSubtotal` của dự toán đã duyệt mới nhất thấp hơn
  `QuoteMinMarginPercent`. Gửi duyệt Cổng 2 bị từ chối khi còn blocker khác. Trả lại xóa
  `GateTwoCheckedAt`; `TenderResponse` có thêm `gateTwoCheckedAt` và `gateTwoApprovedAt`.
- Tạo/sửa BOQ thi công (`ProcurementService`) cần hợp đồng Upstream cùng dự án đã ký,
  không Draft/Cancelled.

Editor giá đầu vào: nhãn gắn với field, desktop 5 cột, mobile xếp dọc, thân dialog
cuộn riêng; thành tiền chỉ để xem (server làm tròn và tính thuế). Khoảng giá trị theo
`InputPriceLineRequest`. `MoneyInput` nhận formatter tuỳ chọn và dấu phẩy thập phân.
Test: `quote-pricing-responsive-live.spec.ts` (320/390/768/1440px).

---

### 9.4 Biên bản họp và tổng hợp tuần (BB-13)

Route `/api/operational-projects/{projectId}/meetings` (và `/api/v1`). Người không xem được Dự án nhận `404`.

| Method | Route | Quyền | Ghi chú |
|---|---|---|---|
| GET | `/` | `operations.meetings.view` | `{canManage, assignees, confirmers, meetings}`; mỗi biên bản có `conclusions[].task` và `history` |
| GET | `/weekly-summary` | `operations.meetings.view` | `{from, to, completed, overdue, pendingApprovals}` theo quyền người gọi |
| POST | `/` | `operations.meetings.manage` | Bắt buộc `Idempotency-Key` |
| PUT | `/{minuteId}` | `operations.meetings.manage` | Bắt buộc `rowVersion`; kết luận giữ `id`, dòng mới `id = null` |
| POST | `/{minuteId}/conclusions/{conclusionId}/task` | `operations.meetings.manage` | `{assigneeUserId, confirmerUserId, dueOn, projectScheduleNodeId?, scheduleOverrunReason?}`; gọi lại trả việc đã có. Dự án có tiến độ đã phát hành thì bắt buộc `projectScheduleNodeId` (`MEETING_SCHEDULE_ITEM_INVALID`); hạn sau mốc cần lý do (`SCHEDULE_OVERRUN_REASON_REQUIRED`) |

Ghi còn đòi người gọi là PM hoặc thành viên đội ngũ (`403 MEETING_NOT_ON_TEAM`). Lỗi khác: `409 MEETING_PROJECT_CLOSED`, `409 MEETING_CONCLUSION_LOCKED`, `409 MEETING_CHANGED`, và `400` cho `MEETING_DATE_INVALID`, `MEETING_TITLE_INVALID`, `MEETING_ATTENDEES_TOO_LONG`, `MEETING_CONTENT_TOO_LONG`, `MEETING_TOO_MANY_CONCLUSIONS`, `MEETING_CONCLUSION_INVALID`, `MEETING_DUE_INVALID`, `MEETING_SAME_PERSON`, `MEETING_ASSIGNEE_INVALID`, `MEETING_CONFIRMER_INVALID`.

- Công việc giữ `SourceMeetingConclusionId`, có chỉ mục duy nhất: gửi lặp, kể cả đồng thời, không sinh việc thứ hai. Response công việc trả `meetingSource`.
- Việc nằm trong gói Project "Công việc từ biên bản họp" theo nhóm phòng ban của người nhận, nên luật công việc hiện có vẫn đúng. Người xác nhận được phép khác nhóm. Khi sửa việc, người xác nhận mới phải thuộc đội ngũ Dự án và có `work.packages.verify`. Người phân công (`LeadUserId`) của gói là PM Dự án lúc tạo gói. Gói và việc có dòng lịch sử như khi tạo thủ công, ghi trong cùng giao dịch.
- `ContractMilestoneDueWorker` gọi `IWeeklySummaryService.SendDueAsync` mỗi 5 phút. Bảng `project_weekly_summary_sends` (duy nhất theo Dự án, người, tuần) giữ mỗi người một lần. Dòng được ghi trước khi gửi và bị xóa nếu lưu thông báo lỗi, nên lượt sau thử lại. Mẫu thông báo `project-meeting.weekly-summary`.
- Phiếu chờ duyệt lọc theo `PendingApprovalService.ListAsync(..., projectId)`. Nguồn phiếu mới phải đặt `ProjectId` hoặc `RecordProjectIds`, nếu không phiếu không vào tổng hợp tuần.
- Giờ gửi: `GET/PUT /api/site-settings/weekly-summary-time`, thân `{ "time": "07:00" }`, quyền `system.settings.view` và `manage`; sai dạng trả `WEEKLY_SUMMARY_TIME_INVALID`.
- Xóa vĩnh viễn Dự án xóa biên bản, lịch sử và dòng đã gửi (nhóm `operations.meetingMinutes`).

## 10. BOQ

Năm loại BOQ không thay thế nhau:

| Hiện vật | Aggregate | Giới hạn được MR/kho? |
|---|---|---|
| BOQ báo giá sơ bộ | `Quote`/`QuoteItem` hoặc nguồn material-rate đã duyệt | Không |
| Dự toán thầu | `TenderEstimateRevision` | Không |
| Khối lượng thiết kế | Bằng chứng Design (aggregate riêng còn là Target) | Không, trừ khi được nâng thành revision thi công đã duyệt |
| BOQ thi công | `ProjectBoqRevision`/`ProjectBoqLine` trạng thái `Approved` | Có |
| BOQ quyết toán | Revision thi công đã duyệt cuối cùng sau khi dự án hoàn thành và VO đã duyệt | Báo cáo, quyết toán, KPI |

Mọi import hay nâng cấp ghi dự án, hiện vật/phiên bản nguồn, hash file, người import,
thời điểm, kết quả preview và người duyệt. Không suy ra hạn mức tài chính/kho chỉ vì
file Excel có chữ `BOQ` hay đến từ Module 2.

### 10.1 BOQ dự án (Procurement BOQ)

Revision thuộc một Operational Project, mã vật tư duy nhất không phân biệt hoa thường,
vòng đời `Draft → Submitted → Approved | Rejected`; chỉ Draft/Rejected sửa được (sửa
Rejected đưa về Draft). Approved bất biến vì MR và dòng hợp đồng dùng làm bằng chứng
hạn mức. Thành tiền dòng = khối lượng duyệt × đơn giá dự toán, làm tròn 4 chữ số
(away from zero); tổng lưu ở revision. Trình báo PM; quyết định báo người lập.

Route `/api/operational-projects/{projectId}/procurement/` (quyền `proc.boq.*` tương
ứng, kiểm scope dự án trước):

| Method | Route | Permission | Mục đích |
|---|---|---|---|
| `GET` | `boq-revisions`, `boq-revisions/{id}`, `boq-revisions/export` | `proc.boq.view` | List, chi tiết, CSV |
| `POST`/`PUT` | `boq-revisions`, `boq-revisions/{id}` | `proc.boq.manage` | Tạo Draft kế tiếp; thay nội dung Draft/Rejected (dòng từ workbook: `workbookReadOnly`) |
| `POST` | `boq-revisions/{id}/submit`, `/decision` | `proc.boq.manage` / quyết định | Trình (thiếu giá: `missingPrices`; mẫu 18 cột nhận `acknowledgeUnpricedLines`, thiếu cờ thì `unpricedNotAcknowledged`); duyệt/từ chối |
| `GET` | `boq-templates`, `boq-templates/{code}/file` | `proc.boq.view` | Danh sách mẫu, file mẫu |
| `POST` | `boq-workbooks/preview` | `proc.boq.manage` | Multipart `templateCode`, `file`; tóm tắt theo sheet, `sourceHash`, `warningCount` và `warnings` (`code`, `sheet`, `limit`); không lưu |
| `POST` | `boq-workbooks` | `proc.boq.manage` | `templateCode`, `file`, `sourceHash`, `upstreamContractId` tuỳ chọn, `acceptWarnings`; tạo Draft. Có thông báo mà `acceptWarnings` khác `true`: 400 `warningsNotAccepted`, không lưu |
| `GET` | `boq-revisions/{id}/workbook` | `proc.boq.view` | File đã upload |
| `POST` | `boq-revisions/{id}/contract` | `proc.boq.approve` | `upstreamContractId`, `rowVersion`; chuyển BOQ thầu đã duyệt thành BOQ hợp đồng |

**Dự chi (#951).** Cùng tiền tố route, quyền `proc.boq.view`, phải xem được dự án (không thì `404`):

| Method | Route | Nội dung |
|---|---|---|
| `GET` | `cost-plan` | `CostPlanReport`: `state` (`Ready`, `NoContract`, `NoApprovedBoq`, `OtherTemplate`), tổng, dòng theo mã và đơn vị, hợp đồng chưa phân bổ |
| `GET` | `cost-plan/export?language=vi\|en\|zh\|ja` | File `.xlsx` toàn bộ bảng; ghi nhật ký `proc.boq.export` |

`CostPlanService` lấy số từ `ProjectProfitService.CostAsync` (cùng nguồn với báo cáo tài chính). Thiếu
`proc.contract-lines.view` thì `projectedAmount` và `amount` của dòng chưa phân bổ là null. Thiếu
`crm.contracts.view` thì `contracts`, số hợp đồng và đối tác là null. Tiền chưa phân bổ đã gồm VAT, trong
file Excel nằm ở cột riêng.

UI: `/admin/procurement-control` (tab ifc, resources, alerts, boq, requests) và
`/admin/procurement-control/execution` (tab contracts, warehouse, ratings; một trang tối đa sáu tab theo DESIGN.md).
`?tab=` của trang kia tự chuyển hướng giữ nguyên query. Chi tiết
`/admin/procurement-control/projects/{projectId}/boq/{boqId}`. Từ 13/11/2026 upload
trên UI chỉ ở gói giá đầu vào (10.4); `ProjectBoqSection` (`#project-boq`) trên trang
dự án chỉ đọc, ngoại trừ nút **Upload contract BOQ** cho người có `proc.boq.manage` +
`crm.contracts.view` khi dự án có hợp đồng Upstream đã ký. QS có `proc.boq.view` và
`proc.boq.manage` (`20261108100000_GrantQsProjectBoqPermissions`).

Đọc file theo mẫu bị khách cắt bớt (FR-004a, #576), trong `ProjectBoqWorkbookParser`:

- Khi ô tiêu đề của một sheet khớp `headers` trong `templates.json`, sheet được đọc như cũ.
- Khi không khớp, `Relocate` tìm lại từng cột theo tiêu đề của chính file mẫu (`ProjectBoqTemplateCatalog.Shapes`, đọc một lần mỗi mẫu; `WarmUp()` đọc trước tất cả mẫu khi ứng dụng khởi động, lỗi chỉ ghi cảnh báo và yêu cầu đầu tiên đọc thay). Tiêu đề gồm các dòng tiêu đề; ô gộp tính cho mọi cột nó phủ. Cột được ghép theo thứ tự (dãy con chung dài nhất), khớp đủ các dòng được 2 điểm, chỉ khớp dòng dưới cùng được 1 điểm. Dòng tiêu đề được dò lên trên khi khách xoá dòng phía trên; không dò xuống.
- Dòng bị xoá dưới tiêu đề: dòng bắt đầu đọc và dòng tổng cố định (`totalCell`: GNF, Trọn gói, CSA) được tìm lại theo `STT|tên` của các dòng mẫu (`ProjectBoqTemplateCatalog.Shapes`, chỉ so tên khi mất cột STT). Dòng tổng coi là đã xoá khi một dòng phía sau của mẫu đã dời lên đúng vị trí của nó.
- Mất cột ĐVT hoặc đo bóc: tiêu đề nhóm phải có trong `Outline` của mẫu.
- Không đọc được hạng mục nào: 400 nêu `sheetNotRead` (và `sheetMissing` khi không sheet nào đọc được), kèm `noRows` nếu vẫn có sheet đọc được.
- Cột không tìm thấy đọc là trống (cột `XFD`). Thiếu tên hạng mục, khối lượng, cột đơn giá, thành tiền, hoặc STT ở mẫu nhận hạng mục bằng STT: sheet không được đọc. Ghép từ trái và từ phải cho kết quả khác nhau ở một cột được đọc (tiêu đề lặp): sheet cũng không được đọc.
- Thông báo (`BoqWorkbookParseResult.Warnings`): `sheetMissing`, `unknownSheet`, `totalRowMissing`, `columnMissing` (`limit` là tiêu đề cột của mẫu), `sheetNotRead`, cùng các thông báo theo ô (mục 10.2). `headerMismatch` không còn được trả. Lệch thành tiền và tổng, `noRows` vẫn chặn.
- Import của cả BOQ dự án và gói giá đầu vào (`work-packages/{id}/boq-workbooks`) nhận `acceptWarnings`. Audit `proc.boq.workbook.import` và `work.packages.boq-workbook.import` ghi `Warnings` (mã, sheet, ô, cột) trong `NewValue`.

BOQ thầu và BOQ hợp đồng:

- Revision upload không có `upstreamContractId` là BOQ thầu; duyệt đặt
  `TenderApproved`, nằm ngoài mọi truy vấn `Approved`, nên không bao giờ thành hạn mức
  MR, RFQ, kho hay QS. Revision gắn hợp đồng đã ký đi theo `Approved` bình thường.
- Từ 15/12/2026 (#658 B8), `ContractService.TransitionStatusAsync` chuyển revision `TenderApproved`
  mới nhất của dự án thành `Approved` gắn hợp đồng vừa ký, trong cùng giao dịch với việc ký hợp đồng
  Upstream có thi công (`ContractTypes.WithConstructionScope`); bỏ qua im lặng khi loại hợp đồng khác,
  dự án `Completed` hoặc `Cancelled`, không có revision đó hoặc dự án đã có BOQ `Approved`. Audit
  `proc.boq.contract` (có giá trị cũ và mới), quyền ký hợp đồng là đủ. Xung đột `RowVersion` với
  một lần chuyển tay cùng lúc làm lần ký trả 409 và hoàn tác cả lần ký.
- Từ 14/11/2026 (MoM 31/10: "trúng thầu thì chuyển thành BOQ hợp đồng, không tạo file
  mới") `ConvertTenderBoqToContractAsync` gắn revision `TenderApproved` mới nhất với
  hợp đồng Upstream đã ký và đặt `Approved` tại chỗ, giữ số revision, file, dòng và
  thông tin duyệt thầu; audit `proc.boq.contract`. Lỗi `boqWorkbook.error.{code}`:
  `notTender`, `notLatestTender`, `contractBoqExists` (dự án đã có BOQ `Approved`;
  thay đổi sau là revision upload mới), `contract`. Gọi lại cùng hợp đồng trả revision.
  Cảnh báo vật tư được đánh giá lại. Nút **Make it the contract BOQ** trên
  `BoqRevisionDetailPage` cho người có `proc.boq.approve` (PM, BGD). Revision có
  `sourceWorkPackageId` ẩn nút trình/quyết định vì được review trong gói.
- Migration `AddProjectBoqWorkbooks` thêm cột nullable, `project_boq_lines.PriceMissing`
  và bảng `project_boq_sheets`; `Down` làm revision mất danh sách sheet và link file
  (export file trước).

### 10.2 Workbook mẫu và parser

Mỗi mẫu là bản đã làm sạch của một workbook khách hàng trong `Data/BoqTemplates/`
(embedded, liệt kê ở `templates.json`). Download trả đúng từng byte, giữ sheet, cột,
merge, style và công thức. File gốc trong `docs/Nicon/BOQ/` chỉ là bằng chứng, không
được đọc lúc chạy.

| Mã | Nội dung | Sheet đọc |
|---|---|---|
| `PCCC-CAN-HO` | PCCC căn hộ | `ptct` |
| `THIET-KE-XIN-PHEP` | Khảo sát/thiết kế và phí xin phép | `Bao gia` từ dòng 29 tới `Tổng cộng trước VAT (B+C)` |
| `NHA-XUONG` | BOQ nhà xưởng GNF, 23 sheet | 20 sheet hạng mục; bỏ cover, `Cover 1`, `00.Tổng Hợp` |
| `XAY-DUNG-ME` | Xây dựng, M&E, PCCC nhà xưởng, 18 sheet | 17 sheet; bỏ `TỔNG HỢP` |
| `TRON-GOI` | Trọn gói thiết kế, xin phép, thi công, 21 sheet | 18 sheet; bỏ `Cover `, `Total `, `Summary ` |
| `CSA-WORK` | Civil/structural/architectural, 6 sheet | 3 bill; bỏ `01.BÌA`, `Total Amount `, ` COST SUMMARY` |

Profile mẫu khai báo sheet, ô header kỳ vọng, dòng đầu, cột STT/mô tả/đơn vị/khối
lượng/đơn giá/thành tiền, tiền tố dòng cộng phụ, nhãn tổng, tiền tệ và dung sai. Tuỳ
chọn: `ignoredSheets`; `descriptionFirstLine` (chỉ lấy dòng đầu làm tên);
`totalCell` (tổng nằm trên các dòng) với `totalDecimals` (số chữ số ROUND, ví dụ GNF
C4 là -5); `itemsWithoutStt` (dòng là hạng mục khi có đơn giá hoặc thành tiền và có
đơn vị hoặc khối lượng); `extraPriceColumns` (đơn giá = tổng các cột vật tư, nhân
công, máy); `measurementRows` và `measurementColumn` (dòng diễn giải kích thước dưới
hạng mục không phải hạng mục, khối lượng không đọc, có giá thì báo `sttRequired`);
`specColumn` (nối cột quy cách vào tên). Nhãn tổng cũng được tìm ở cột STT.

`ProjectBoqWorkbookParser` đọc từ dòng đầu tới dòng tổng: STT số nguyên là hạng mục (mẫu đánh số nhận thêm STT dạng 1.1 kèm đơn vị tính),
dòng bắt đầu bằng tiền tố cộng phụ là subtotal, dòng chữ khác là nhóm. Hạng mục không
có khối lượng bị bỏ qua (đếm riêng). Dòng giữ thành tiền workbook đã lưu khi khớp
khối lượng × đơn giá. Mã hạng mục `S{sheet:00}-R{row:0000}`, đổi khi chèn dòng nên
không ổn định giữa các revision. Chỉ đọc kết quả công thức Excel đã lưu, không tính
lại. Từ chối trả `boqWorkbook.error.invalidRows` với `issueCount` và tối đa 200
`issues` (`code`, `messageKey`, `sheet`, `cell`, `limit`): khối lượng trên dòng không
có STT, thiếu tên hoặc thành tiền, thành tiền lệch khối lượng × đơn giá (ô "-" tính là
0), tổng lệch tổng hạng mục (theo dung sai). Ô lỗi (lỗi Excel, công thức chưa tính, số
âm hoặc quá lớn, chữ trong ô số, chữ quá dài) không chặn mà vào `warnings` có `cell`:
`rowSkipped` (khối lượng: bỏ dòng), `priceUnreadable` (đơn giá hoặc thành tiền: dòng
chưa có giá, tiền 0), `textBlanked` (để trống), `totalNotChecked` (ô tổng). Tổng file
được so với dòng lưu cộng thành tiền trong file của các dòng bị bỏ hoặc mất giá. Danh
sách giới hạn 200 thông báo theo ô; thông báo sheet và cột luôn đủ. Đơn vị trống đếm cảnh báo khi
tải tệp. Gửi yêu cầu vật tư, gửi đề xuất vật tư và phát hành RFQ chặn dòng thiếu đơn vị
(`400 BOQ_LINE_UNIT_MISSING`, tham số `line`). Giới hạn upload:
20 MB, 500 phần ZIP, 200 MB giải nén; từ chối macro, external link, data connection.
File lưu `BusinessDocumentArea.Boq`, `SourceWorkbookPath` nằm trong
`ReferencedManagedFiles`; xác nhận lại cùng file cho cùng Draft trả revision có sẵn.
Test: `ProjectBoqWorkbookParserTests`, `ProjectBoqWorkbooksControllerTests`,
`boq-workbook-upload.spec.ts`, `contract-boq.spec.ts`. Workbook ME quá nặng cho
ClosedXML tính lại, nên test ghi kết quả thẳng vào XML (`BoqWorkbookPatch`).

Mẫu BOQ khác (FR-004b, #575): `templateCode = "KHAC"` (`ProjectBoqTemplateCatalog.OtherCode`, không có trong `templates.json` hay thư viện mẫu; dialog upload tự thêm lựa chọn này). Preview và import dùng `ProjectBoqWorkbookParser.Keep`: chỉ kiểm tra .xlsx, giới hạn dung lượng và ZIP, `xl/workbook.xml`, và từ chối `vbaProject.bin` (`unsafeFile`); liên kết ngoài và `connections.xml` được giữ vì file không được đọc. Import nhận thêm `manualTotal` (form, tuỳ chọn, `> 0` và tối đa 99,999,999,999,999, sai trả `boqWorkbook.error.manualTotal`); revision lưu `CostTotal = manualTotal ?? 0`, không có dòng và sheet. Gửi duyệt ở Quản lý cung ứng và ở gói giá đầu vào bỏ qua điều kiện "ít nhất một dòng" cho mã `KHAC`. Cùng file gửi lại trả bản Nháp cũ chỉ khi tổng không đổi. Frontend hiện "Chưa nhập" khi revision không có dòng và tổng bằng 0 (`boqTotalMissing`). `manualTotal` được nhận dạng chuỗi và đọc theo `InvariantCulture` (chỉ chữ số và dấu chấm), nên giá trị sai định dạng cũng trả `manualTotal`. Hệ quả ở module khác: VO duyệt trên BOQ `KHAC` giữ file nguồn và lấy `CostTotal` cũ cộng phát sinh; `MaterialAlertService` đóng cảnh báo đang mở với lý do riêng khi BOQ hợp đồng mới nhất là `KHAC`; báo giá BOQ (`QuoteService.ApplyProjectBoq`) nhận `boqManualSubtotal` cho BOQ `KHAC` và lưu một dòng tên file, thiếu số trả `QUOTE_BOQ_MANUAL_SUBTOTAL_REQUIRED`; `QuoteProjectBoqResponse` có thêm `templateCode`.

Mẫu 18 cột (`BMA-18-COT`, #643 giai đoạn B, FR-039 đến FR-046): mẫu thứ bảy, đọc theo tiêu đề thay vì theo toạ độ ô. Trong `templates.json` mẫu có `headerColumns` và `requiredHeaders` (`ProjectBoqTemplateCatalog.IsHeaderDriven`); `ProjectBoqWorkbookParser.Parse` rẽ sang `ReadByHeaders` (`ProjectBoqWorkbookParser.Header.cs`), đọc mọi sheet có hàng 1 chứa đủ sáu tiêu đề bắt buộc đúng thứ tự (so không dấu, không hoa thường). Mã hạng mục là `{sheet}-{Chỉ mục}` (hậu tố `#2`, `#3` khi trùng, tối đa 80 ký tự). Hạng mục chưa có đơn giá chỉ được đếm ở tóm tắt (`MissingPriceCount`), không có mã cảnh báo. Mã cảnh báo: `priceUnreadable`, `quantityZero`, `quantityNegative`, `quantityUnreadable`, `amountMismatch`, `codeDuplicated`, `itemNumberMissing`, `unitMissing`, `rowIncomplete`, `textBlanked`; sheet bị bỏ qua mang `headerSheetSkipped`, `headerSheetRepeated` hoặc `headerSheetOrder`. Hợp đồng `GET boq-templates` trả thêm `descriptionKey`. Cờ `allowUnpricedSubmit` trong `templates.json` (FR-045, chỉ mẫu 18 cột) cho gửi duyệt BOQ còn dòng chưa có giá: `POST boq-revisions/{id}/submit` nhận `acknowledgeUnpricedLines`; thiếu xác nhận thì trả `unpricedNotAcknowledged`, mẫu không có cờ thì trả `missingPrices` dù có xác nhận; lần gửi có xác nhận ghi audit `proc.boq.unpriced-lines-acknowledged`; phản hồi BOQ có `allowsUnpricedSubmit`. Dòng danh sách BOQ có `missingPriceCount`, và yêu cầu vật tư trả `unpricedLineCount` (số dòng BOQ chưa có giá hoặc giá 0, FR-047; chúng tính 0 vào `requestedAmount` và hạn mức A không đổi). Preview trả thêm `negativeQuantityCount` (cả mỗi sheet có `negativeQuantityCount`). Dòng BOQ trả thêm `detail` (`customerCode`, `brand`, `note`, `workCode`, `isMaterial`, `materialUnitPrice`, `labourUnitPrice`, `materialAmount`, `labourAmount`, `plannedMaterial`, `plannedLabour`, `plannedMachine`; null khi trống), lưu ở 12 cột nullable của `ProjectBoqLines` (migration `20261218072325_BoqLineBmaColumns`). Dòng khối lượng nhỏ hơn hoặc bằng 0 bị loại khỏi danh sách chọn của yêu cầu vật tư, nguồn lực thi công, RFQ và dòng hợp đồng (`BoqLimitRules.IsSelectable`); gắn dòng đó vào hợp đồng trả 400 `BOQ_LINE_NOT_SELECTABLE` kèm `params.itemCode`. Khi VO sao chép BOQ, dòng không đổi giữ nguyên `Amount` của file, dòng đổi khối lượng tính lại. Không thêm quyền: dùng `proc.boq.view` và `proc.boq.manage`.

### 10.3 Thư viện mẫu

`/admin/quotes` mở tab Báo giá với `crm.quotes.view` hoặc tab Đơn giá khi chỉ có
`crm.material-rates.view`. Trang chỉ gắn nội dung của tab đang mở. Chi tiết
`/admin/quotes/:id` vẫn cần `crm.quotes.view`. Các URL `/admin/material-rates` và
`/admin/material-rates/investment` mở Suất đầu tư trong tab Đơn giá và giữ tham số
`returnTo` cho đường quay lại báo giá. `/admin/material-rates/boq` mở thư viện mẫu
chỉ đọc trong cùng tab. Cả ba URL Đơn giá cần `crm.material-rates.view`.

`GET /api/material-rate-catalogs` và các lối tải `csv-template`, `excel-template`
và `template-package` giữ tham số hiện có và quyền `crm.material-rates.view`.
`BoqTemplatesController` (`/api/boq-templates`, `crm.material-rates.view`, không theo
dự án) trả danh sách mẫu kèm sheet và số hạng mục, file, và outline một sheet
(`ProjectBoqWorkbookParser.Outline`, cùng quy tắc với `Parse`, bỏ header lặp; cache
trong `ProjectBoqTemplateCatalog.Outline`). Migration
`20261113100000_GrantProcurementBoqTemplateLibrary` cấp `crm.material-rates.view` cho
role Cung ứng và Trưởng phòng Cung ứng còn thiếu.

Hộp tải BOQ của Dự án tải mẫu từ
`GET /api/operational-projects/{projectId}/procurement/boq-templates/{code}/file`
với `proc.boq.view` và quyền xem dự án. Hộp tải trong gói giá đầu vào tải mẫu từ
`GET /api/boq-templates/{code}/file` với `crm.material-rates.view`. Lựa chọn
`KHAC` tắt nút tải mẫu trong cả hai hộp.

### 10.4 BOQ trong gói giá đầu vào

`WorkPackageBoqWorkbooksController` (`/api/work-packages/{id}/boq-workbooks`) preview,
import, xem dòng, download, trình và quyết định BOQ trong gói `ProcurementInputPricing`. Upload
và trình cần `work.packages.progress` + thuộc phòng của gói; download và
`GET /{revisionId}` (xem trước; chỉ `currency`, `sheets`, `lines` như trong file, không có mức đã dùng,
dự báo, giá trị hay dữ liệu duyệt) cần `work.packages.view` + thấy gói; quyết định cần `work.packages.verify`, do người duyệt được
chọn lúc gửi (người này cần thêm `work.packages.approve-price`) hoặc admin khác người upload. Import dùng lại `ProjectBoqWorkbookService`, lưu
`ProjectBoqRevision.SourceWorkPackageId` (`AddWorkPackageBoqSource`). Trình dùng
`WorkPackageApprovalEmailService` (mã `work-package-boq.*`) với record type `ProjectBoqRevision`; duyệt đặt
`TenderApproved`. Procurement control từ chối trình/quyết định các revision này
(`boqWorkbook.error.workPackageReview`). Detail gói trả `boqWorkbooks`.

`items[]` của báo giá (và `quotes[].items[]` ở detail dự án) có thêm `sheetName` và
`priceMissing`, chép từ dòng BOQ khi áp dụng BOQ dự án (`AddQuoteItemSheet`, migration
điền lại báo giá cũ khi mọi dòng còn khớp).

### 10.5 Material-rate catalog (API còn giữ)

Catalog phân biệt `InvestmentRate` và `Boq` (dữ liệu cũ là `InvestmentRate`). Báo giá
theo đơn giá chỉ nhận revision Investment-rate `Approved` đang hiệu lực.

- Từ 14/11/2026 không màn nào gọi API nhập workbook catalog
  (`/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/boq-workbook`
  preview/import, `/api/material-rate-catalogs/boq-import-templates`) và nhập theo
  category cấu hình (`PUT {id}/boq-configuration`,
  `GET {id}/configured-boq-template?language=vi`, `POST {id}/configured-boq-preview`,
  `PUT {id}/revisions/{revisionId}/configured-boq-rows`,
  `POST {id}/revisions/{revisionId}/configured-boq-import`). API và bảng giữ tới khi
  có migration gỡ. Các API này cần `crm.material-rates.manage` (template download cần
  `.view`), chỉ sửa revision `Draft`, so `sourceHash`/`configurationHash`/
  `expectedUpdatedAt` (cũ trả `409`). Category cấu hình (`BoqConfigurationJson`,
  `BoqRowsJson`, migration `AddConfiguredBoqEntries`) không dùng được đường xoá cũ
  (deactivate thay thế); `Down` xoá cấu hình và dữ liệu tham chiếu, export trước.
  Giới hạn schema và workbook do `BoqConfigurationRules` và `MaterialRateService`
  thực thi.
- Người có `crm.material-rates:manage` tạo/sửa/xoá dòng trong revision `Boq` Draft
  (trim, mã không trùng, khối lượng 4 chữ số, đơn giá 2 chữ số, thành tiền làm tròn 4
  chữ số away from zero); mỗi thao tác trả revision đã tính lại. Field thập phân trả
  dạng chuỗi JSON; client giữ chuỗi khi sửa, chỉ đổi số tại ranh giới rõ ràng.
- Quyền đó gồm cả xoá vĩnh viễn catalog (revision và dòng là một aggregate). Bị
  `409` `materialRates.catalog.deleteBlocked` khi báo giá hoặc snapshot phiên bản báo
  giá tham chiếu revision. Xoá hàng loạt best effort: ID lỗi vẫn được chọn kèm lý do.
- `NormalizeBoqCatalogReferenceSource` chuẩn hoá scale và đối soát tổng báo giá cũ;
  `Down` không khôi phục được độ chính xác đã bỏ.

### 10.6 Báo giá BOQ

Từ 08/11/2026 báo giá BOQ copy dòng từ `ProjectBoqRevision` đã duyệt mới nhất của dự
án (`Approved` hoặc `TenderApproved`, số revision cao nhất). Create/update nhận
`projectBoqRevisionId`, từ chối `materialRateCatalogId` và `items`; mỗi
`ProjectBoqLine` copy mô tả, đơn vị, khối lượng, đơn giá, thành tiền làm tròn 2 chữ
số; lưu `Quote.ProjectBoqRevisionId` (snapshot cũng giữ). Đổi revision là thay đổi
trọng yếu (phiên bản mới nếu đã duyệt). Trình bị từ chối (trước khi xếp email) khi
chưa có BOQ dự án hoặc đã có revision duyệt mới hơn. Draft chưa có offer đã duyệt vẫn
chọn được phương thức BOQ khi trỏ tới BOQ dự án đã duyệt mới nhất (`hasApprovedInput`).
Migration `AddQuoteProjectBoqSource` mở rộng `quote_items` (mã 80, tên 500, đơn vị
50, khối lượng 18,6, đơn giá 18,4). Báo giá trước thay đổi này dùng
`MaterialRateRevisionId`, `PricingEffectiveDate`, `CatalogReference`.

Công thức (server tạo và cập nhật, `src/lib/quoteTotals.ts` mô phỏng để preview): thành
tiền = khối lượng × đơn giá; subtotal = tổng thành tiền đã làm tròn; chiết khấu trước
VAT; tổng làm tròn 2 chữ số away from zero. Server từ chối dòng thiếu, tên/đơn vị
trống, khối lượng ≤ 0, giá âm, phần trăm ngoài 0–100, giá trị vượt `decimal(18,*)`.
Snapshot phiên bản giữ bộ dòng nguồn sau khi sửa.

Máy chủ dùng `BoqLimitRules.Classify` để xếp mức theo khối lượng của dòng BOQ
hiện hành. Vàng từ 85%, Cam từ 95% đến hết 100%, Đỏ khi vượt 100%. Dòng có
hạn mức không dương cũng thuộc mức Đỏ và không được chọn khi lập phiếu.
`ResourceBoqCommitments` gộp khối lượng đã giữ qua các phiên bản theo dự án
và mã vật tư. Đề xuất BCH nháp chỉ cộng thêm số lượng của chính nó khi xem
mức trên đề xuất đó. Cảnh báo xuất hiện khi chọn dòng BOQ, trên phiếu đã lưu và trên BOQ hiện hành.
Xem cách tính số còn lại ở mục 11. Hai ngưỡng 85% và 95% chưa cấu hình được
qua ADMIN.

Dự báo của QS (#740): từ 95% của hạng mục, người có `proc.boq.forecast` ghi khối
lượng còn cần. `BoqLimitRules.ForecastApplies/ForecastStands/ForecastOver` quyết
định khi nào cần ghi và khi nào vượt BOQ. Bảng `project_boq_forecasts` chỉ ghi
thêm, khóa theo dự án và mã vật tư, chỉ mất khi xóa vĩnh viễn dự án. Dòng của bản
BOQ đã duyệt hiện hành trong `GET boq-revisions/{id}` có thêm `forecast
{ applies, due, used, over, latest }`.

| Method | Route | Permission | Ghi chú |
|---|---|---|---|
| `GET` | `boq-forecasts?itemCode=` | `proc.boq.view` | Lịch sử, mới nhất trước |
| `POST` | `boq-forecasts` | `proc.boq.view` và `proc.boq.forecast` | `Idempotency-Key`; `itemCode`, `quantity`, `seenUsed`, `seenApproved`, `seenUnit`; 201 |

Mã lỗi (400): `BOQ_FORECAST_QUANTITY_INVALID`, `BOQ_FORECAST_LINE_NOT_CURRENT`,
`BOQ_FORECAST_STALE` (`params { used, approved, unit, revisionId }`, chênh dưới
0,001 coi là không đổi), `BOQ_FORECAST_NOT_APPLICABLE`, `PROCUREMENT_PROJECT_CLOSED`.
Thông báo Cam và Đỏ gửi thêm cho thành viên dự án có quyền ghi dự báo.

Phiếu vật tư vượt phần còn lại được lưu; khi trình, `BoqExcess` tách phiếu (#740).
`GET .../material-requests/{id}/boq-excess` và `GET .../resource-requests/{id}/boq-excess`
trả các dòng vượt `{ boqLineId, itemCode, unit, requested, sent, waiting }`. Lệnh trình
gửi `confirmedBoqSplit: [{ boqLineId, sent }]` (mỗi dòng một lần; phần tử thiếu `sent`
bị trả 400 lỗi dữ liệu). Thiếu xác nhận, lặp dòng hoặc khác số máy chủ tính thì
trả `400 BOQ_EXCESS_CONFIRM_REQUIRED` kèm `params.rows`. Phiếu trả về có
`waitingForVariation` và `waitingSourceCode`; lịch sử duyệt có `BoqExcessSplit` và
`BoqExcessWaiting`. Duyệt VO gọi `BoqExcess.RelinkAsync` trong cùng giao dịch và khóa
`procurement:mr-submit:{projectId}`. Máy và nhân công không tách.


---

### 10.7 So sánh khối lượng BOQ

`GET /api/operational-projects/{projectId}/construction/boq-comparison?contractId=&month=yyyy-MM` cần `construction.qs.view` và quyền xem dự án; các trường tiền chỉ có khi người gọi có thêm `proc.boq.view`, đã quy đổi sang VND theo `SiteSettings.UsdVndRate`. Lỗi 400: `BOQ_COMPARISON_CONTRACT_INVALID`, `BOQ_COMPARISON_MONTH_INVALID`. Phản hồi: `groups`, `contractId`, `month`, `state` (`NoApprovedBoq`/`NoData`/`Ready`), `baselineFrozen`, `percent`, `excludedLineCount`, `pendingCmBatchCount`, `unassignedBatchCount`, `showMoney`, `currentValue`, `certifiedValue`, `lines[]` (kèm `issue` = `NotInBoq`/`NoQuantity`/`NoPrice` và `batches[]`).

`BoqComparisonService` đọc BOQ hợp đồng qua `QsBoqAllowance.LoadContractBoqAsync`, cùng nguồn với hạn mức thu tiền (005 FR-025), và tính ở `BoqComparisonMath`. BOQ gốc của mỗi hợp đồng lấy bằng `BaselineIdAsync`. Một dự án có một bảng; khi các hợp đồng có BOQ riêng cho ra từ hai BOQ gốc khác nhau thì mỗi BOQ một bảng, chỉ lấy đợt QS và VO của các hợp đồng đó. `quantity` của tiến độ tổng dự án (001 FR-068) dùng cùng cách tính, gộp mọi bảng và không cắt theo tháng.

### 10.8 Kế hoạch khối lượng của Phòng CM (006 FR-055 đến FR-063)

Đường dẫn gốc `/api/operational-projects/{projectId}/construction/quantity-plan`. Mọi lệnh cần `construction.qs.view` và quyền xem dự án.

| Lệnh | Quyền thêm | Nội dung |
|---|---|---|
| `GET ?contractId=&versionId=` | | Bản đang công bố (hoặc `versionId`), bản đang mở (chỉ người có `plan.manage` hoặc `plan.approve`), lịch sử, `canManage`, `canDecide`, `lockedBeforeMonth` |
| `PUT` | `construction.qs.plan.manage` | `contractId`, `rowVersion` (khi đã có bản nháp), `entries[]` = `itemCode`, `unit`, `month` `yyyy-MM`, `quantity` (0 hoặc null là xóa ô) |
| `GET /{id}/email-preview` | `plan.manage` | Email yêu cầu duyệt và `previewToken` |
| `POST /{id}/submit` | `plan.manage` | `rowVersion`, `reason`, `previewToken` |
| `POST /{id}/withdraw`, `/discard` | `plan.manage` | `rowVersion` |
| `POST /{id}/decision` | `construction.qs.plan.approve` | `rowVersion`, `approve`, `note`; PM của dự án hoặc người được ủy quyền (nguồn `QuantityPlan`) |

Trạng thái: `Draft`, `PendingApproval`, `Published`, `Discarded`. Bảng `construction_quantity_plans` và `construction_quantity_plan_lines`; `ContractId` là khóa của bảng so sánh (0 khi dự án có một bảng không gắn hợp đồng). Lỗi 400 có mã `QUANTITY_PLAN_*`; sai `rowVersion` trả 409. `boq-comparison` trả thêm `planVersion`, `planPercent`, `planDonePercent`, `planVariance`, `unplannedLineCount`, `originalValue`, `months[]` và trên mỗi dòng `planInMonth`, `planToDate`, `planTotal`, `planPercent`, `variance`. Phần tính ở `QuantityPlanRules` và `BoqComparisonMath`.

## 11. Cung ứng: nhà cung cấp, MR, kho, cảnh báo, RFQ, IFC

`GET /api/procurement/registers/{register}` trả về một trang danh sách liên dự án cho
`rfqs`, `boq`, `requests`, `alerts`, `resources`, `ifc`, `contracts`, `warehouse`
và `ratings`. Bộ lọc gồm `projectId`, `search`, `status`, `page` và `pageSize`.
Máy chủ áp dụng quyền và bộ lọc trước khi đếm bản ghi, sắp theo thời điểm cập nhật
và lấy trang. Danh sách IFC chỉ trả bản phát hành gửi đến người dùng còn trong
nhóm dự án. Các API nghiệp vụ theo dự án tiếp tục phục vụ chi tiết và thao tác.

Quản lý cung ứng giữ `/admin/procurement-control`. Liên kết `tab=resources`, `tab=alerts` và `tab=ifc` mở màn xử lý riêng. Ô đếm dùng cùng API danh sách với trạng thái `AwaitingContract`, `Open` hoặc `pending`. Tham số `scope` trên liên kết từ dự án đặt phạm vi danh sách. Màn IFC theo dự án nhận `status=pending|received` và lọc trước khi phân trang.

Hai tab Dự chi và Kiểm soát nguồn lực dùng chung API cost plan. Ngày cần giao dùng `pendingDelivery=true` trên API danh sách yêu cầu vật tư để lấy phiếu đã duyệt hoặc nhập một phần. Cả hai danh sách yêu cầu vật tư trả `fromSiteProposal`. `siteProposalId` và `siteProposalCode` chỉ có giá trị khi người gọi có `construction.resource-request.view`. Máy chủ tìm hồ sơ gốc qua liên kết bàn giao đã lưu trong cùng dự án.

`/admin/procurement-control/purchasing` chuyển vào tab đầu tiên theo quyền. Địa chỉ cũ `/admin/procurement-control/execution` chuyển tiếp cả chuỗi truy vấn. RFQ giữ `/admin/procurement-control/rfqs` và các tham số hiện có. Hai danh mục Quản lý nguồn lực giữ `/admin/vendors` và `/admin/equipment`.

Quyền `crm.contracts.manage.downstream` được cấp mặc định một lần cho Cung ứng và Trưởng bộ phận Cung ứng. Quyền mở thao tác tạo, sửa, tải tài liệu, gửi xem xét và chuyển trạng thái đến Đã ký. Máy chủ kiểm chiều đã lưu, chiều gửi lên và người phụ trách. Quyền này chỉ sửa được hợp đồng Nháp (`CONTRACT_DOWNSTREAM_DRAFT_ONLY`). Hợp đồng mua vào đã qua Nháp không đổi được giá trị hoặc nhà cung cấp (`CONTRACT_REVIEWED_TERMS_LOCKED`), kể cả với `crm.contracts.manage`. API chi tiết trả `createdDirectlyWithoutRfq` cho hợp đồng mua vào không có liên kết trao thầu. Biểu mẫu từ Mua hàng gửi `fromPurchasing` và lấy khách hàng từ dự án. Máy chủ kiểm quyền xem dự án, khớp khách hàng với dự án và giao hợp đồng cho người lập. Quyền xem danh mục khách hàng đi theo ma trận hiện hành.

API tạo và sửa hợp đồng trả `403` với `code` và `message` khi người dùng không có quyền với dự án (`CONTRACT_PROJECT_ACCESS_DENIED`) hoặc cơ hội (`CONTRACT_OPPORTUNITY_ACCESS_DENIED`).

Khi gửi lại `POST /api/contracts` với cùng `Idempotency-Key`, máy chủ trả `404` nếu kết quả cũ có thông tin công trường và người gửi đã mất quyền mở dự án chứa thông tin đó.

Migration `20270101120000_ProcurementWorkspaceWording` đổi ba nhãn dùng lại khóa cũ ở bốn ngôn ngữ khi dữ liệu còn khớp bản mặc định cũ. Bộ nạp bản dịch thêm khóa mới khi khởi động.

Migration `20270101121000_ProcurementContractCreateHint` cập nhật hướng dẫn tạo hợp đồng mua vào ở bốn ngôn ngữ. Migration giữ lại nội dung do ADMIN sửa.

### 11.1 Nhà cung cấp

Bảng `procurement_vendors` lưu nhà cung cấp và thầu phụ. Mã vendor được trim và viết
hoa; mã và tên công ty đã chuẩn hoá là duy nhất (trùng trả `409`). Cần ít nhất một số
điện thoại hoặc email hợp lệ. `IsActive=false` giữ vendor cho báo cáo lịch sử nhưng
chặn tạo hợp đồng mới. Chi tiết trả hợp đồng, dự án, đánh giá vendor, người cập nhật
và audit (`vendor.create`, `vendor.update`).

| Method | Route | Permission | Mục đích |
|---|---|---|---|
| `GET` | `/api/vendors`, `/api/vendors/{id}` | `proc.vendors.view` | Tìm, lọc, sắp, phân trang (tối đa 100/trang); chi tiết |
| `POST`/`PUT` | `/api/vendors`, `/api/vendors/{id}` | `proc.vendors.manage` | Tạo (active), sửa hồ sơ hoặc trạng thái |
| `POST` | `/api/vendors/{id}/approve`, `/revoke` | `proc.vendors.approve` | Danh sách được duyệt: `{ note (3–1000), rowVersion }`; `400 VENDOR_APPROVAL_NOTE_INVALID`, `403 VENDOR_SELF_APPROVAL` (người tạo tự duyệt), `409 VENDOR_ALREADY_APPROVED`, `VENDOR_NOT_APPROVED`, `VENDOR_INACTIVE` hoặc khi `rowVersion` cũ |
| `GET`/`DELETE` | `/api/vendors/{id}/deletion-impact`, `/api/vendors/{id}` | `proc.vendors.manage` | Xoá vĩnh viễn theo [mục 7](#7-xoá-vĩnh-viễn-aggregate-permanent-aggregate-deletion) |

`proc.vendors.export` chỉ điều khiển nút xuất ở frontend, không tự cấp quyền đọc API.
Upload hồ sơ năng lực trả claim token mờ; create/update dùng file đó phải gửi đúng
token và server claim file trong cùng lần ghi Vendor. Form huỷ thì bỏ token; worker
xoá upload chưa claim quá 24 giờ. Upload đã claim không huỷ được và không vendor khác
claim được. UI: `/admin/vendors`, `/admin/vendors/:id`; CSV lấy mọi trang khớp bộ lọc
(chưa có endpoint export riêng).

### 11.2 Material Request (MR)

`GET /api/operational-projects/{projectId}/procurement/material-requests`
(`proc.material-requests.view`; ngoài scope dự án trả `404`) nhận `search`, `status`,
`siteRequesterUserId`, `responsibleSiteUserId`, `assignedProcurementUserId`,
`requiredFrom`, `requiredTo`, `sortBy`, `sortDirection`, `page`, `pageSize` (≤100);
`requiredFrom`/`requiredTo` là ngày theo múi giờ công ty, tính trọn ngày;
khoảng ngày ngược bị từ chối. Mỗi dòng có khối lượng yêu cầu, đã nhận ròng (phiếu
nhập posted và hoàn), khối lượng BOQ duyệt và còn lại (tính theo các trạng thái đã
cam kết Approved, PartiallyFulfilled, Fulfilled). `currentApprovedBoq.lines[].boqUsageLevel`
trả Normal, Yellow, Orange hoặc Red theo FR-019. Mức dùng theo `ResourceBoqCommitments`,
gồm MR đã duyệt, MR `PendingSiteCheck`, `Submitted` và khối lượng BCH đã giữ
trên cùng dòng BOQ trong dự án qua các phiên bản. Khi đề xuất vật tư chuyển
thành MR, chỉ tính MR. Cùng mã ở dự án khác không ảnh hưởng đến mức dùng.
Danh sách và chi tiết MR trả `lines[].boqUsageLevel` theo cùng mã vật tư trên BOQ
hiện hành, kể cả phiếu lập trước VO. Nếu mã đã bỏ,
phiếu cũ giữ hạn mức gốc, số còn lại bằng 0 và mức dùng để trống.
Nếu hạn mức giảm về 0 và còn cam kết, MR và BOQ hiện hành báo Đỏ.
Ô chọn vật tư chỉ liệt kê dòng có hạn mức dương.
Bộ lọc danh sách MR không thay đổi mức dùng. `remainingQuantity` vẫn chỉ trừ phần
đã duyệt. Người có quyền MR chọn được hạng mục mà không cần `proc.boq.view`.
Phản hồi không thêm đơn giá hay tổng tiền. Chi
tiết `/{id}` trả dấu thời gian/người theo vòng đời, bằng chứng hạn mức và ngữ cảnh
Customer/Project/Contract tối thiểu (không có giá trị hợp đồng).
Thiếu `crm.contracts.view` thì `contracts` rỗng trên MR, phiếu nhập, phiếu xuất và cảnh báo vật tư.
Phiên bản BOQ trả `upstreamContractNumber` bằng `null`. Dòng nhập kho giữ `contractLineId`
và trả `null` cho `contractNumber` và `vendorName`.

- Với MR trực tiếp, `GET /{id}/approval-candidates` trả hai bước và danh sách người có
  thể xử lý. `POST /{id}/submit` nhận hai `approverUserIds` theo thứ tự kiểm tra rồi duyệt chi
  cùng mã phiên bản. Máy chủ lưu giá trị, hạn mức A và người được chọn lúc gửi.
- Khi trình MR trên SQL Server, giao dịch lấy khóa `procurement:mr-submit:{projectId}`
  trước khi đọc phiếu. Trình và duyệt đề xuất BCH lấy cùng khóa này. Các lượt trong một dự án lần lượt kiểm tra lượng đã giữ.
  Khóa tự nhả khi giao dịch kết thúc. Nếu hết thời gian chờ 15 giây, API trả 409.
- Sau khi trình MR hoặc đề xuất BCH, `BoqLimitNotices` gửi thông báo trong ứng dụng cho dòng
  BOQ từ 85% (`procurement.boq-limit.yellow`) và từ 95% (`procurement.boq-limit.orange`). Người
  nhận lọc theo quyền trong thành viên dự án. Bảng `notifications` (`ProjectBoqLine`) chống lặp. Mức Đỏ (`procurement.boq-limit.red`) và báo VO đã duyệt (`procurement.boq-limit.released`) gắn với phiếu chờ VO.
- `PendingSiteCheck` chỉ chuyển `Submitted` khi Chỉ huy trưởng đã chọn xác nhận qua
  `POST /{id}/site-check`. Người có quyền trả hoặc người lập rút phiếu phải ghi lý do.
  Cả hai đường chuyển sang `ReturnedForRevision`. Mở chi tiết để đọc các lần gửi,
  quyết định và lý do trước đó. Phiếu đã trình trước khi nâng cấp giữ quy tắc duyệt cũ.
- Đề xuất BCH có các tuyến `approval-candidates`, `submit`, `site-check` và `decision`
  dưới `/construction/resource-requests/{id}`. Danh sách (kể cả khi lọc `recordId`) trả thêm
  `record`: ngày lập, ngày trình, ngày CM duyệt, tên người lập, người trình, người duyệt,
  người phụ trách và dòng BOQ. Mỗi mục `approvalHistory` có `userName`. Vật tư đã kiểm tra tạo MR một lần trong
  giao dịch của phiếu gốc. Máy và nhân công đã duyệt xuất hiện ở Cung ứng để gắn hợp đồng.
- Các tuyến ghi dùng mã phiên bản và khóa idempotency. Máy chủ kiểm tra quyền dự án, quyền
  của từng bước và khối lượng BOQ trước khi chuyển. Phiếu vật tư đã duyệt chỉ chuyển
  `PartiallyFulfilled` hoặc `Fulfilled` qua phiếu nhập đã ghi sổ.
- Migration thêm trường có thể để trống cho dữ liệu hiện có. Sao lưu trước khi triển khai.
  Sau khi có phiếu theo luồng mới, migration chặn downgrade để giữ người duyệt và lịch sử.
  Dùng bản sửa tiến hoặc khôi phục bản sao trước triển khai theo quy trình dữ liệu.

### 11.3 Nhập/xuất kho

Tồn kho là sổ suy ra trong một Operational Project. `WarehouseReceipt` ghi vật tư đã
kiểm theo dòng MR đã duyệt; `WarehouseIssue` cấp cho người phụ trách công trường kèm mã
hạng mục tuỳ chọn. Phiếu posted bất biến; sửa bằng phiếu hoàn trỏ về phiếu gốc.

- `GET .../procurement/warehouse-transactions` (`proc.warehouse.view`): tìm, loại
  nhập/xuất, trạng thái, người phụ trách, khoảng ngày, sắp, phân trang; kèm tồn theo
  BOQ duyệt hiện tại (đã nhập, đã xuất, tồn sau hoàn).
- Draft sửa bằng `PUT` idempotent có row version; `POST .../post` tác động tồn;
  `POST .../reverse` cần lý do ≥ 3 ký tự. Audit ghi ID phiếu thật.
- Ghi kho tuần tự hoá bằng SQL application lock thuộc transaction (đánh đổi: ghi kho
  tuần tự giữa các dự án), giữ kiểm tồn Serializable; list đọc với ReadCommitted.
- Luồng kho đang online-first. Ghi nhận offline và tự đồng bộ cần app shell cache,
  hàng đợi client bền, ID offline ổn định, chính sách xung đột và quan sát được; chưa
  có. Không coi browser storage thông thường là hỗ trợ offline.

### 11.3a Máy móc, thiết bị (M-12)

`Equipment` (`equipment_items`) giữ lý lịch máy; nơi giữ là `CurrentProjectId` hoặc kho công ty khi rỗng.
`EquipmentTransfer` (BB-09), `EquipmentServiceRequest` (PH-13) và `EquipmentServiceLog` giữ lịch sử, không xóa.
Mỗi máy có tối đa một phiếu điều chuyển `Pending` và một phiếu sửa chữa `Open` hoặc `InProgress` (chỉ mục duy nhất có lọc).
Quyền `proc.equipment.{view, manage, transfer, confirm, request, handle}`; người xác nhận điều chuyển do người lập chọn từ
những người giữ cả `confirm` và `view`, không phải người lập (Principle X). Phiếu chờ hiện trong Chờ tôi duyệt. Mọi lệnh ghi dùng `Idempotency-Key`; lệnh sửa một phiếu hoặc một máy có sẵn dùng thêm `rowVersion`. Người giữ máy chỉ là nhân viên đang hoạt động (không gồm tài khoản website).

- `GET /api/equipment` (`view`): `search`, `projectId`, `atCompany`, `kind`, `status`, `overdue`, `page`, `pageSize`;
  trả thêm `overdueCount` và `overdueCalibrationCount` của cả sổ. `GET /api/equipment/{id}` trả lý lịch, phiếu và lịch sử.
- `GET /api/equipment/places` (`view`), `/holders` (`manage`), `/confirmers` (`transfer`): danh sách chọn.
- `POST /api/equipment` và `PUT /api/equipment/{id}` (`manage`); `POST .../{id}/retire`, `.../reactivate`, `.../service-logs` (`manage`).
- Tài liệu lý lịch (bảng `equipment_attachments`, vùng lưu `equipment`): `POST /api/equipment/{id}/documents` (`manage`, multipart `file`, khóa idempotency bắt buộc, trả lại lý lịch mới), `GET .../{id}/documents/{documentId}/content` (`view`), `DELETE .../{id}/documents/{documentId}` (`manage`, trả lại lý lịch mới). Lý lịch trả thêm `documents`. Máy đã ngừng dùng trả `EQUIPMENT_RETIRED` (409) khi thêm hoặc xóa; tệp sai loại hoặc quá 20 MB trả `EQUIPMENT_ATTACHMENT_INVALID` (400); không dọn được tệp khi xóa trả `EQUIPMENT_ATTACHMENT_CLEANUP_FAILED` (409). Tệp đã xóa không còn được `ReferencedManagedFiles` giữ lại.
- `POST .../{id}/transfers` (`transfer`); `POST .../transfers/{id}/confirm` (endpoint cần `view`; người được chọn, hoặc người được ủy quyền duyệt thay, nguồn `EquipmentTransfer`; service kiểm `confirm` của người được chọn; `proc.equipment.confirm` tính là quyền duyệt khi xét người nhận ủy quyền); `.../cancel` (người lập hoặc `manage`).
- `POST .../{id}/requests` (`request`); `.../requests/{id}/accept` (`handle`, không phải người lập); `.../complete` (người lập); `.../cancel` (người lập hoặc `manage`).
- Mã lỗi `EQUIPMENT_*`: 403 `NOT_CONFIRMER`, `NOT_OWNER`, `NOT_REQUESTER`, `HANDLER_IS_REQUESTER`; 409 `CODE_DUPLICATE`,
  `STATE_INVALID`, `RETIRED`, `IN_SERVICE`, `TRANSFER_PENDING`, `REQUEST_OPEN`, `HAS_OPEN_DOCUMENT`; còn lại 400.
- Nhắc hạn: `EquipmentReminderService` chạy trong `ContractMilestoneDueWorker`; số ngày ở `site_settings.EquipmentReminderDays`
  (`GET/PUT /api/site-settings/equipment-reminder`, 1 đến 365, mặc định 7). Mỗi hạn nhắc một lần cho "sắp đến" và một lần cho "quá hạn"
  (bảng `equipment_reminders`, duy nhất theo máy, ngày hạn và loại, nên job nhắc không đổi `rowVersion` của máy); đổi hạn thì nhắc lại cho hạn mới.
- Chỉ mục duy nhất có lọc giữ một phiếu điều chuyển chờ và một phiếu sửa chữa mở cho mỗi máy; va chạm chỉ mục được đổi thành `EQUIPMENT_TRANSFER_PENDING`, `EQUIPMENT_REQUEST_OPEN` hoặc `EQUIPMENT_CODE_DUPLICATE`.
- Xóa dự án bị chặn khi còn máy ở dự án hoặc phiếu điều chuyển nhắc tới dự án (`DeletionImpactPlanner`).

### 11.4 Cảnh báo vật tư

Projection bền từ BOQ duyệt, nhu cầu MR đã duyệt và sổ kho posted; người dùng không
tạo hay tự đóng cảnh báo. So theo mã vật tư (không phân biệt hoa thường):

- `OverBoq`: xuất ròng vượt hạn mức BOQ; chênh = xuất − hạn mức; mức Critical.
- `Shortage`: nhu cầu đã duyệt chưa xuất vượt tồn; chênh = nhu cầu − đã nhận; Critical
  khi tồn ≤ 0, còn lại Warning.

Vòng đời `Open → Acknowledged → Resolved`. Người cung ứng được giao hoặc PM xác nhận
cảnh báo Open với ghi chú 3–2,000 ký tự (không xoá chênh lệch). Resolved tự động khi
dữ liệu hết vi phạm, tự mở lại khi vi phạm quay lại. Mỗi sự kiện ghi
`MaterialAlertEvent`. Duyệt BOQ, duyệt/huỷ MR, post/hoàn phiếu kho đánh giá lại sau
commit (best effort).

| Method | Route (dưới `.../procurement/material-alerts`) | Permission |
|---|---|---|
| `GET` | `/`, `/{id}` | `proc.material-alerts.view` |
| `POST` | `/evaluate` (đối soát idempotent), `/{id}/acknowledge` | `proc.material-alerts.manage` |

PM và Cung ứng xem và quản lý; Kho xem; BGD xem qua pattern view. Response không có
đơn giá BOQ, giá thương lượng hay giá trị hợp đồng. Báo người được giao và PM (không
trùng nếu là một người). Xoá dự án xoá cảnh báo và lịch sử.

<a id="718-rfq-and-supplier-comparison"></a>

### 11.5 RFQ và so sánh báo giá nhà cung cấp

Nguồn: NIH-166, NIH-174/175/176 (kèm ghi chú nghiệm thu 7/9) và
`Nicon_BreakTask_v1.xlsx` (danh sách, tạo/sửa và so sánh RFQ).

Hợp đồng nghiệp vụ:

- RFQ thuộc một Operational Project và giữ Customer của dự án. Cung ứng chọn dòng và
  khối lượng từ Project BOQ VND đã duyệt (không vượt dòng nguồn). Mời một hoặc nhiều
  vendor đang hoạt động; danh mục vendor là master data dùng chung, lời mời và báo giá
  thuộc RFQ.
- Giá thấp nhất hợp lệ (quy VND) được tô sáng, kể cả đồng hạng; vendor inactive vẫn
  hiện giá như bằng chứng nhưng không được tô. Trọng số giá, thời gian giao, điểm
  đánh giá vendor đã duyệt và điểm thương mại chấm tay cộng đúng 100%. Điểm chỉ để
  tham khảo; chọn dưới điểm cao nhất cần lý do.
- `Rfq.SourceTenderId` (M-03, tuỳ chọn): RFQ hỏi giá cho gói thầu. Khi gán mới phải là
  Tender cùng dự án đang `Preparing`, nếu không trả `400 RFQ_TENDER_UNAVAILABLE`; Tender đã
  lưu trữ trả `409 RECORD_ARCHIVED`.
  Liên kết cũ giữ được khi sửa nháp. List lọc `?sourceTenderId=`. Header trả
  `SourceTenderId` và `SourceTenderCode`. `/references` trả `Tenders`
  (Tender `Preparing` chưa lưu trữ của dự án, chỉ mã và tên) để Cung ứng chọn mà không cần `crm.tenders.view`. FK `SetNull`:
  xoá Tender giữ RFQ (deletion impact `tender.rfqs`, hành động Unlink).
- Award theo lô là nguyên tử: phân bổ từng dòng và khối lượng cho một hoặc nhiều báo
  giá hợp lệ, mỗi khối lượng RFQ phải được phủ chính xác. Với Supply, phân bổ thủ công
  vào nhu cầu MR đã duyệt chưa đáp ứng của cùng dòng BOQ (không vượt); Subcontract
  không dùng MR. Mỗi vendor được chọn sinh một hợp đồng **Draft Downstream
  Supply/Subcontract**; award không ký hợp đồng. Phân bổ RFQ-MR là giữ chỗ mua hàng,
  không đổi trạng thái MR (chỉ phiếu nhập posted mới làm vậy).
- Giá trị, khách hàng, dự án, vendor, phân loại của hợp đồng sinh từ award không sửa
  qua editor hợp đồng chung; dòng đã award không sửa/thêm/chuyển qua endpoint cung ứng,
  kể cả khi Draft. Ghi chú Draft, ký và thanh toán vẫn dùng luồng có sẵn.
- Bid ghi tiền tệ 3 chữ cái và tỷ giá sang VND nhập tay, bất biến (VND = 1). Tổng
  thương mại: chiết khấu (phần trăm hoặc số tiền, không cả hai) → cộng vận chuyển →
  VAT. Giữ cả tổng gốc và tổng quy đổi. Đơn giá và thành tiền 4 chữ số, khối lượng 6;
  giá trị hợp đồng quy đổi làm tròn 2 chữ số, đơn giá dòng hợp đồng giữ 4. Dòng hợp
  đồng giữ đơn giá gốc quy đổi; header gồm thêm vận chuyển, chiết khấu, VAT phân bổ.
  Đối soát chênh lệch qua snapshot thương mại bất biến của award, không sửa dòng.

| Quyền | Cấp mặc định |
|---|---|
| `proc.rfqs.view` | Cung ứng, Trưởng bộ phận Cung ứng, PM, BGD, ADMIN, SUPER_ADMIN |
| `proc.rfqs.manage` | Cung ứng, Trưởng bộ phận Cung ứng, ADMIN, SUPER_ADMIN |
| `proc.rfqs.export` | Procurement, BGD, ADMIN, SUPER_ADMIN |
| `approval.rfq-selection.check` | Trưởng bộ phận Cung ứng, ADMIN, SUPER_ADMIN |
| `approval.rfq-selection.approve` | PM, ADMIN, SUPER_ADMIN |
| `proc.rfqs.award` | BGD, ADMIN, SUPER_ADMIN. Dùng khi vượt A hoặc A để trống. |

Mỗi bước cần `proc.rfqs.view`, quyền xem dự án và người được giao đúng bước. ADMIN chọn
vai trò hoặc nhóm vai trò của hai bước trong `proc.rfqs / approve-within-limit` và
`proc.rfqs / approve-over-limit`. Với nhánh trong A, người duyệt là PM của dự án.
Người tạo, người gửi và người phụ trách RFQ không được kiểm tra hoặc duyệt. Người đã
kiểm tra không được duyệt cuối. Ủy quyền dùng nguồn `RfqSelection`, áp dụng cùng quy
tắc loại trừ và kiểm quyền xem dự án, RFQ của người xử lý thay.

Owner RFQ phải là user Cung ứng đang hoạt động và là thành viên dự án (kiểm khi tạo,
phát hành, award). Dự án Completed/Cancelled từ chối ghi. Award kiểm lại vendor active,
revision/hạn bid, trạng thái dự án, owner và BOQ duyệt hiện tại trong transaction; có
BOQ duyệt mới hơn thì huỷ RFQ cũ và lập RFQ mới.

| Trạng thái | Được phép |
|---|---|
| Draft | Sửa phạm vi, gắn file gói, phát hành, huỷ (có lý do) |
| Issued | Nộp revision báo giá tới hạn, rút báo giá hiện tại (có lý do), bắt đầu đánh giá, huỷ |
| UnderEvaluation | Chấm điểm, lập và trình phương án, hoặc hủy RFQ khi chưa có phương án đang chờ. Người được giao kiểm tra, duyệt hoặc trả phương án. Người gửi có quyền quản lý có thể rút. |
| Awarded | Xem bằng chứng và hợp đồng sinh ra; đóng RFQ |
| Closed / Cancelled | Đọc/xuất bằng chứng |

- Phát hành kiểm đơn vị của từng dòng BOQ. Dòng thiếu đơn vị trả `400 BOQ_LINE_UNIT_MISSING`
  với `params: { line }`. RFQ vẫn ở `Draft`, chưa có lời mời nào được gửi. Vẫn có thể
  lưu Nháp để sửa. Duyệt bản BOQ mới có đơn vị, sau đó sửa RFQ và chọn lại dòng.
  Phát hành thành công đóng băng mô tả, khối lượng, đơn vị dòng BOQ và lời mời, tạo token cổng
  và gửi email cho nhà cung cấp sau commit. Bắt đầu đánh giá dừng nhận báo giá, kể cả trước hạn.
- Revision báo giá không ghi đè bản cũ; bản mới nhất là hiện tại kể cả đã rút, rút
  không làm sống lại bản cũ. Ô giá trống là thiếu, 0 là miễn phí. Báo giá thiếu dòng
  chỉ được chọn cho dòng đã báo; chọn trọn gói cần báo giá đầy đủ. Báo giá hết hạn,
  đã rút, vendor inactive hoặc bị thay thế không award được. Hiệu lực báo giá phải phủ
  hạn RFQ.
- Danh sách nhà cung cấp được duyệt (FR-054): nhà cung cấp dùng được khi `IsActive` và
  `ApprovedAt` có giá trị (`Vendor.IsUsable`). Mỗi quyết định ghi một dòng
  `procurement_vendor_approval_events` cùng transaction. RFQ chặn ở lưu nháp, phát hành, nhập báo giá,
  chấm điểm, trao thầu (`RFQ_VENDOR_NOT_APPROVED`, `params.vendors`; nhà cung cấp đã ngừng báo
  `RFQ_VENDOR_INACTIVE` trước); cổng và gửi lại link coi như nhà cung cấp đã ngừng, không lộ lý do.
  Số báo giá còn hiệu lực chỉ tính nhà cung cấp dùng được. Hợp đồng Downstream đòi duyệt khi
  tạo hoặc đổi nhà cung cấp (`CONTRACT_VENDOR_NOT_APPROVED`); giữ nguyên nhà cung cấp đã lưu thì không. Gửi xem xét và chuyển
  sang `Signed` cũng đòi nhà cung cấp dùng được (`CONTRACT_VENDOR_UNUSABLE`). `VendorService.UpdateAsync` bỏ
  `ApprovedAt` và ghi một dòng thu hồi khi đổi `CompanyName` hoặc `TaxCode`.
  `GET /api/vendors?isApproved=` lọc theo trạng thái.
- Chi tiết RFQ trả `minimumQuotedVendors` đang áp dụng và `quotedVendorCount`. Máy chủ
  đếm mỗi nhà cung cấp một lần nếu được mời, đang hoạt động, đã được duyệt và có báo giá
  hiện tại chưa rút, chưa hết hạn. Khi trình, phương án lưu số tối thiểu hiện hành. Phương án
  đang chờ dùng số đã lưu, hoặc dùng 3 nếu đã trình trước khi có cài đặt. Mỗi bước duyệt
  đếm lại báo giá còn hiệu lực. Nếu số báo giá giảm xuống dưới mức đã lưu và thiếu giải trình,
  máy chủ từ chối. Người xử lý trả phương án để Cung ứng trình lại theo cài đặt hiện hành.
- Khi thiếu báo giá, xem trước và trình cần `fewQuotesReasonType` (`ExclusiveSupplier`, `Other`
  hoặc `InsufficientResponses`), `fewQuotesExplanation` (3 đến 2000 ký tự) và
  `fewQuotesDocumentIds` (1 đến 20 tài liệu `Procurement` chưa gắn). Máy chủ bỏ qua ba trường
  này khi trình với đủ báo giá. Thiếu thông tin giải trình trả `400 RFQ_FEW_QUOTES_JUSTIFICATION_REQUIRED`
  với `params: { count, required }`. `InsufficientResponses` chỉ hợp lệ khi tổng số lời mời
  đạt số tối thiểu, kể cả lời mời cho nhà cung cấp đã ngừng sau đó. Mời thiếu trả
  `400 RFQ_FEW_QUOTES_REASON_NOT_ALLOWED` với `params: { count, required }`. Tài liệu không
  dùng được trả `400 RFQ_DOCUMENTS_INVALID`.
- Nếu có giải trình khi duyệt cuối, máy chủ lưu `Rfq.FewQuotesReasonType` và `Rfq.FewQuotesExplanation`,
  gắn tài liệu với `SourceSlot = award-evidence` và lưu `fewQuotes` vào `AwardSnapshotJson`.
  Lịch sử ghi `few-quotes-exclusive-supplier`, `few-quotes-other` hoặc
  `few-quotes-insufficient-responses` theo loại lý do. Chi tiết RFQ trả `fewQuotesReasonType`,
  `fewQuotesExplanation` và `awardEvidence`. Tài liệu giải trình chỉ hiển thị trong RFQ nội bộ.
- Xem trước trả `amountVnd`, `limitVnd` và `steps` kèm người có thể được chọn. Trình
  nhận cùng nội dung phân bổ và `approverUserIds` gồm người kiểm tra rồi người duyệt.
  Máy chủ tính lại số tiền và quyền lúc trình. Số tiền là tổng giá trị phân bổ quy đổi
  sang VND, gồm chiết khấu và vận chuyển phân bổ, không gồm VAT. Hợp đồng Nháp vẫn
  ghi giá trị gồm VAT. Phương án vẫn ở
  `UnderEvaluation` và được lưu trong `Rfq.AwardSnapshotJson` cùng hạn mức, người
  được chọn và quy tắc của hai bước. Duyệt cuối tạo hợp đồng Nháp trong cùng giao dịch
  với kết quả RFQ.
- Chi tiết trả `selection` khi có phương án đang chờ, gồm người xử lý, thao tác và
  mã lý do chặn. `selection-decision` nhận `Check`, `Approve`, `Return` hoặc
  `Withdraw`, cùng `note`. Trả và rút cần lý do từ 3 ký tự. Người gửi rút được; khi người
  được giao không còn xử lý được, mọi người có `proc.rfqs.manage` cũng rút được. `Return`
  gửi thông báo `procurement.rfq.selection-returned` cho người gửi và người phụ trách. Lịch sử lưu người,
  thời điểm, ghi chú và phương án cũ. RFQ cũ đang đánh giá cần trình lần đầu. RFQ
  đã trao thầu hoặc đã đóng giữ snapshot và hợp đồng cũ. Phần này dùng cột hiện có
  và không cần migration hoặc backfill.
- Xem trước, trình và quyết định cần `rowVersion` hoặc `If-Match`. Các thao tác
  ghi cần `Idempotency-Key`. Máy chủ trả `409` khi phiên bản đã đổi.
- SQL Server: update lock trên root RFQ và các collection con theo thứ tự cố định;
  application lock thuộc transaction tách tạo RFQ khỏi các thao tác RFQ khác (tạo
  tuần tự giữa các dự án). Cấp mã BOQ revision, MR, phiếu nhập/xuất, payment request
  giữ range trước khi đọc số kế tiếp. Lock RFQ và phân bổ MR có timeout 15 giây; hết
  giờ trả conflict, client tải lại số khả dụng rồi mới thử lại.
- File dùng validate và vòng đời Drive của ProjectDocument, category `Procurement`:
  upload thành tài liệu dự án trước, rồi gắn vào gói RFQ Draft hoặc revision báo giá.
  Form bỏ dở không xoá tài liệu. File khác dự án, đã gắn, hoặc đang chờ xoá không gắn
  được; tải file kiểm lại scope; bằng chứng đã gắn không xoá qua endpoint chung. Cần
  Drive đã cấu hình để upload.
- Phát hành và trao thầu báo người phụ trách và PM. Mỗi bước đang chờ báo người được giao.
  Worker 5 phút đánh dấu
  RFQ quá hạn (Issued/UnderEvaluation) và báo một lần (dấu và notification cùng
  transaction).
- RFQ không có hard delete; giữ bằng chứng qua huỷ. Xoá dự án, vendor được mời hoặc hợp
  đồng đã award coi RFQ là blocker.

Route `/api/operational-projects/{projectId}/procurement/rfqs` (và `/api/v1`):

| Thao tác | Method / suffix |
|---|---|
| List / tham chiếu / CSV | GET `/`, `/references`, `/export` |
| Chi tiết / gói bằng chứng JSON | GET `/{id}`, `/{id}/export` |
| Tạo / sửa | POST `/`, PUT `/{id}` |
| Vòng đời | POST `/{id}/issue`, `/evaluate`, `/cancel`, `/close` |
| Nộp / rút báo giá | POST `/{id}/bids`, `/{id}/bids/{bidId}/withdraw` |
| Chấm điểm | POST `/{id}/bids/evaluate` |
| Xem trước và trình phương án | POST `/{id}/selection-preview`, `/{id}/award-batch` |
| Kiểm tra, duyệt, trả hoặc rút phương án | POST `/{id}/selection-decision` |
| Gửi lại lời mời | POST `/{id}/invitations/resend` |
| Upload / gắn file | POST `/documents/upload`, `/{id}/documents`; mỗi tệp tối đa theo `GET /api/site-settings/upload-limits/rfqs` (mặc định 20 MB, 1–100 MB), loại tệp theo danh sách chặn của tài liệu dự án |
| Tải file | GET `/{id}/documents/{documentId}/download` |

`POST /{id}/award` là đường dẫn trao thầu trọn gói đã ngừng dùng và trả `410`.

Cổng vendor công khai: `GET /api/vendor-rfqs`, `POST /api/vendor-rfqs/bids`,
`GET /api/vendor-rfqs/documents/{documentId}/download`. Token ngẫu nhiên nằm trong
fragment URL email, SPA gửi qua header `X-RFQ-Portal-Token`; chỉ lưu SHA-256 của token.
Token hết hạn ở hạn RFQ (`LastPortalAccessAt` chỉ là telemetry, không gia hạn);
response `Cache-Control: no-store`, không chứa Customer, ngân sách BOQ, báo giá đối thủ,
user hay lịch sử nội bộ. Nộp qua cổng cần idempotency key và kiểm lại trạng thái, hạn,
vendor active, field thương mại. Gửi email lỗi được ghi lại; người có quyền xoay token
và gửi lại. Ghi từ cổng dùng owner RFQ làm FK kỹ thuật, nhưng read model và sự kiện
`portal-bid-submitted` ghi nhận vendor.

Hạn hiệu lực của báo giá nhà cung cấp (`validUntil` của bid và của giá đầu vào) là một ngày, gửi dạng
`<ngày>T23:59:59Z`. Phần ngày UTC chính là ngày nghiệp vụ, không đổi múi giờ; hết hạn khi ngày đó
trước ngày hôm nay theo múi giờ công ty. Bid phải có ngày này không trước ngày (theo múi giờ công ty)
của hạn nộp RFQ.

Validate (`RfqRequests.cs` cho shape, `RfqService.cs` cho quan hệ):

| Field | Quy tắc |
|---|---|
| Mã, tiền tệ, dự án/khách, tổng | Server sinh/suy, không ghi được |
| Tiêu đề | Bắt buộc sau trim, ≤ 200 |
| Revision BOQ | VND, Approved, cùng dự án; award cần revision hiện tại |
| Hạn | Thời điểm tương lai có timezone; phát hành vẫn phải ở tương lai |
| Vendor | 1–100 ID duy nhất, active, loại Supplier/SubContractor/Both |
| Dòng BOQ / dòng báo giá | 1–500 dòng nguồn duy nhất; dòng bỏ qua là thiếu |
| Khối lượng | > 0, ≤ khối lượng duyệt, ≤ 6 chữ số thập phân |
| Ghi chú RFQ/báo giá | ≤ 2,000 sau trim |
| Đơn giá | 0–999999999999.9999, ≤ 4 chữ số |
| Thành tiền / tổng báo giá | ≤ 99999999999999.9999 VND |
| Thời gian giao | Số ngày 0–3,650 |
| Điều khoản thanh toán | Bắt buộc, ≤ 1,000 |
| File báo giá | 0–20 file Procurement cùng dự án, chưa gắn |
| Trọng số | Bốn giá trị 0–100, tổng đúng 100 |
| Điểm thương mại | 0–100 kèm ghi chú 3–2,000 ký tự |
| Lý do award/huỷ/rút | 3–2,000 sau trim |
| Loại hợp đồng | Supply/Subcontract khớp loại vendor |
| Row version | Token 8 byte bắt buộc khi thay đổi |
| List | Search ≤ 200; sort trong whitelist; page 1–1000000; pageSize 1–100 |

Hạn lưu và trả UTC; filter ngày ở UI quy đổi đầu/cuối ngày local sang UTC. Ô CSV vô
hiệu hoá tiền tố công thức. UI `/admin/procurement-control/rfqs?projectId=...&rfqId=...`.

Migration `20260908134224_AddRfqBidComparison` (7 bảng, FK hạn chế, quyền RFQ; `Down`
xoá bằng chứng RFQ) và `20260909050114_CompleteRfqWorkflow` (chấm điểm, giao lời mời,
snapshot thương mại, award tách, phân bổ MR; RFQ cũ backfill trọng số 50/20/20/10, bid
cũ thành VND tỷ giá 1). Demo RFQ chỉ có ở `Development`; production không tạo
`PJ-SAMPLE-RFQ`.

### 11.6 Nhận IFC phía Cung ứng

- `GET /api/operational-projects/{projectId}/procurement/ifc?page=1`: hộp 20 packet
  `Released` gửi tới thành viên đang hoạt động hiện tại.
- `POST .../ifc/{recipientId}/acknowledge` cần View + Acknowledge và `rowVersion`.
  Lần nhận đầu lưu người/thời điểm (UTC có `Z`); gọi lại giữ giá trị đầu, không audit
  lần hai.
- `GET .../ifc/{recipientId}/items/{itemId}/content` chỉ phục vụ bản vẽ đã phát hành
  sau khi đối chiếu SHA-256 với bằng chứng khách đã duyệt; thiếu/lệch trả `409`
  `IFC_RELEASED_FILE_CHANGED`. Cung ứng không nhận đường dẫn file hay quyền Design rộng.
- Gửi duyệt và bước PM duyệt cuối (mục 12.6) đọc đúng file chính của bản vẽ và yêu cầu
  SHA-256 khớp snapshot khách đã duyệt; file phụ không thay được. Thiếu/không đọc được: `400`
  `IFC_PRIMARY_FILE_UNAVAILABLE`; chưa duyệt: `400` `IFC_PRIMARY_FILE_NOT_APPROVED`
  (kèm `drawingCode`). Hash chỉ áp khi mọi file hợp lệ. Bản vẽ không có file giữ hành
  vi phát hành chỉ metadata.
- `GET /api/ifc-releases/procurement-recipients?designProjectId=...` trả thành viên dự án
  hợp lệ; thêm người nhận nhận `recipientUserId` tuỳ chọn. Packet đã phát hành không
  thêm người nhận.
- Migration `20261108150000_AddProcurementIfcReceipt`: ID người nhận/người xác nhận,
  SHA-256 item, rowversion; filtered unique index chống trùng người nhận nội bộ; chỉ cấp
  hai quyền mặc định cho Cung ứng. Export dữ liệu nhận/hash trước khi `Down`; quyền
  được giữ khi `Down`. Rehearse Up/Down/Up.
- Test: `IfcReleasesControllerTests`, `ProcurementIfcConcurrencyTests` (cần
  `NICON_SQL_TEST_CONNECTION`), `PermissionServiceTests`, `tests/apiError.test.mjs`,
  `procurement-ifc-receipt-live.spec.ts`. Fixture SQL E2E dùng `sqlcmd -I` để bật
  `QUOTED_IDENTIFIER`. Tab IFC mở bằng `tab=ifc` hoặc mặc định cho user chỉ có quyền IFC.

---

## 12. Thiết kế và pháp lý

Hồ sơ thiết kế chỉ gắn với hợp đồng ký với khách hàng (`ContractDirection.Upstream`):

- `DesignProjectService` từ chối hợp đồng Downstream (đơn mua hàng với nhà cung cấp) khi
  hồ sơ được gắn hoặc đổi sang hợp đồng đó, kèm số hợp đồng trong thông báo. Hồ sơ đã gắn
  từ trước vẫn sửa được các thông tin khác.
- `POST /api/contracts/{id}/design-project` trả `400` với hợp đồng Downstream; trang hợp
  đồng chỉ hiện nút **Tạo hồ sơ thiết kế** với hợp đồng Upstream.
- Hợp đồng đang gắn hồ sơ thiết kế không đổi được sang Downstream
  (`400 CONTRACT_DESIGN_DIRECTION_LOCKED`).
- Form **Tạo hồ sơ thiết kế** chỉ liệt kê hợp đồng Upstream của khách hàng đã chọn; chọn
  hợp đồng sẽ điền khách hàng, đổi khách hàng sẽ bỏ hợp đồng và dự án của khách cũ.

### 12.1 Lịch thiết kế chi tiết (Module 2)

Lịch theo từng luồng Design cho ba giai đoạn, bảng `design_schedule_*` riêng, không
đụng `construction_tasks` hay API của nó. Route
`/api/operational-projects/{projectId}/design-schedule` (và `/api/v1`):

| Method | Route | Permission | Mục đích |
|---|---|---|---|
| `GET` | `/` | `operations.projects.view` | Giai đoạn, nguồn rollup, task phân trang |
| `POST` | `/initialize` | `design.schedule.manage` + lãnh đạo dự án | Tạo baseline ba giai đoạn |
| `PUT` | `/phases/{phaseId}` | như trên | Ngày, trạng thái, tiến độ, trọng số giai đoạn |
| `POST` | `/phases/{phaseId}/tasks` | như trên | Tạo task hoặc milestone |
| `PUT` | `/tasks/{taskId}` | như trên | Sửa task, thay link predecessor |
| `POST` | `/tasks/{id}/complete` | người được giao | Ghi hoàn thành, chuyển `Pending` chờ duyệt |
| `POST` | `/tasks/{id}/review` | người duyệt được giao | Duyệt; từ chối cần lý do, về `InProgress` |
| `GET` | `/outsource-options` | `design.schedule.manage` + scope dự án | Cặp vendor/hợp đồng hợp lệ cho task thuê ngoài |

- Gửi `designProjectId` khi đọc và khởi tạo; chỉ được bỏ khi dự án có một luồng.
  Cha, predecessor, assignee, approver, CC phải cùng luồng.
- Quyền sửa: `CanManageDesignScheduleAsync` xác nhận người gọi là PM của Operational
  hoặc Design Project, Design Lead, hoặc có assignment PM/Design Lead toàn dự án hoặc
  module Design đang hiệu lực. Assignment chỉ theo bộ môn là chỉ đọc. Admin có cả
  `design.schedule.manage` và `operations.projects.view.all` chỉ quản lý mọi dự án
  khi system role là `ADMIN`/`SUPER_ADMIN`; role tuỳ chỉnh hay quyền xem toàn danh mục
  không mở quyền sửa.
- Khởi tạo tường minh, idempotent: Design Project cần ngày bắt đầu và hạn cách nhau ít
  nhất 3 ngày, đúng ba giai đoạn `Concept`, `BasicDesign`, `ShopDrawing`, trọng số
  tổng 100; chia khoảng ngày thành ba đoạn liên tiếp không chồng. Baseline thiếu hoặc
  không chuẩn bị từ chối. Migration không tự tạo lịch cho dự án cũ.
- Mỗi task có đúng một `ApproverMemberId` đang hoạt động khác người được giao, CC tuỳ
  chọn, mô tả, task cha, tóm tắt nguồn lực/thầu phụ, cờ critical path. Update chung
  không ghi được `Completed`.
- Task thuê ngoài có cả `VendorId` và `DownstreamContractId` (không có một trong
  hai). Hợp đồng phải cùng dự án, khớp vendor, hướng `Downstream`, loại `Design` hoặc
  `Subcontract`, không huỷ. Người được giao nội bộ và Design Lead duyệt vẫn bắt buộc.

| Từ | Được sang |
|---|---|
| `NotStarted` | `InProgress`, `OnHold`, `WaitingForDepartment` |
| `InProgress` | `Completed`, `OnHold`, `WaitingForDepartment` |
| `OnHold` | `InProgress`, `WaitingForDepartment` |
| `WaitingForDepartment` | `InProgress`, `OnHold` |
| `Completed` | — |

Giữ nguyên trạng thái hiện tại thì hợp lệ. `NotStarted`: tiến độ 0, không có ngày thực
tế. `InProgress`: có ngày bắt đầu thực tế. `Completed`: đủ hai ngày thực tế và 100%.
Trạng thái khác không có ngày kết thúc thực tế. Ngày kết thúc không trước ngày bắt đầu.
Trọng số 1–100, tiến độ 0–100; sửa một giai đoạn làm tổng ba trọng số khác 100 bị từ
chối. Milestone có `IsMilestone = true` và ngày bắt đầu = kết thúc. Quá hạn tính lúc
đọc (kết thúc kế hoạch trước ngày UTC hiện tại và chưa `Completed`), không lưu. Bộ môn
phải là option đang hoạt động trong category master-data `project-department` (Design,
Architecture, Structural, MEP, Interior; bốn ngôn ngữ). Assignee là user đang hoạt
động có `OperationalProjectMember` chưa kết thúc trong dự án. Predecessor cùng dự án;
tự phụ thuộc và vòng bị từ chối.

Tiến độ theo chính sách `design-schedule-weighted-v1`: giai đoạn sẵn sàng khi có ít
nhất một task và trọng số task tổng 100, `P_phase = Σ(w_i·p_i)/100`; dự án sẵn sàng khi
đủ ba giai đoạn, trọng số giai đoạn tổng 100 và mọi giai đoạn sẵn sàng,
`P_project = Σ(W_j·P_j)/100`. Chưa sẵn sàng thì null. Response trả ID, trọng số, tiến
độ nguồn và giá trị có trọng số để kiểm toán. Bộ lọc (`phase`, `assigneeMemberId`,
`departmentCode`, `status`, `plannedFrom`, `plannedTo` theo giao khoảng, `overdueOnly`,
`page`, `pageSize`) chỉ áp cho list; rollup luôn dùng toàn lịch.

Mỗi thao tác ghi tạo audit và snapshot lịch sử. Migration `AddDetailDesignSchedule` chỉ thêm bảng.
`AddDesignApprovalWorkflow`: trước khi áp cho môi trường đã có task, mỗi Design Project
cần Design Lead hoặc Design Manager đang hoạt động, là thành viên dự án và khác từng
assignee; migration dừng thay vì bịa người duyệt; rollback xoá dữ liệu duyệt/CC.

### 12.2 Rà soát hồ sơ thiết kế

Route `/api/design-projects/{projectId}/reviews`. Design Manager tạo revision với người
nhận nội bộ được chỉ định và các Project Document ID thuộc category Design tương ứng.
Đủ điều kiện nhận: user/role đang hoạt động có `design.reviews.receive` (kể cả role tuỳ
chỉnh); việc được giao từng review vẫn quyết định quyền truy cập.

- Người nhận chỉ thấy review của mình và bình luận khi review còn nội bộ.
  Notification mở `/admin/design-reviews/{projectId}?reviewId={reviewId}`, chỉ tải API
  review và file của review đó; link cũ `?tab=reviews` rơi về cùng view khi không có
  quyền dự án. Review không cấp thêm quyền dự án.
- Trang hồ sơ thiết kế `/admin/design-projects/{id}` giữ các tab overview, concept, basic, shop, ifc; trang
  `/admin/design-projects/{id}/coordination` giữ team, schedule, reviews, docs (mỗi trang tối đa sáu tab theo
  DESIGN.md). `?tab=` của trang kia tự chuyển hướng giữ nguyên query; quyền `?tab=reviews` giữ nguyên.
- Tải file của review kiểm byte thật với `Sha256Snapshot` trước khi gửi header (đệm
  64 KiB trong RAM, lớn hơn thì ra thư mục tạm ASP.NET, giới hạn 100 MiB). Lệch byte:
  `409`; hash thiếu/sai, nội dung rỗng hoặc không xác minh được cũng thất bại. Người
  không được giao nhận `404` trước khi đọc storage. Lệch không bao giờ ghi lại snapshot
  hay trạng thái duyệt. Đây là bảo vệ Partial: chưa lưu trữ/khôi phục byte lịch sử,
  hệ thống không tự xóa hồ sơ dự án (`010-platform` FR-021).
- `POST .../{reviewId}/comments` nhận `projectDocumentId` tuỳ chọn (phải thuộc tài
  liệu đã trình của review đó); null là bình luận cấp hồ sơ
  (`LinkDesignReviewCommentsToDocuments`).
- Trả lại nội bộ (Góp ý lập trình v2, mục 7: đã trình nội bộ nhưng không đạt thì trả
  lại rồi sửa thành Rev mới). `POST .../{reviewId}/return-internal` với `reason` (bắt
  buộc) và row version; chỉ nhận review `InternalReview` hoặc `ReadyForClient`, do người
  quản lý review thực hiện. Review chuyển `ReturnedInternally`, giữ nguyên bình luận;
  option Concept đang chờ duyệt về `Drafting`; revision đã trình vẫn đóng băng. Người
  nhận được thông báo `design-review.internal-returned`.
- Design Manager tổng hợp ý kiến, ghi trình khách và quyết định của khách. Chốt
  Concept, mở Basic sang Shop và phát hành IFC cần review khớp gần nhất ở
  `ClientApproved`.
- `ClientApproved` ở mọi giai đoạn cần `clientAcceptanceDocumentId`, `clientAcceptanceSignedBy`
  (≤200 ký tự), `clientAcceptanceSignedAt` (không ở tương lai): TK-M03 trên `ConceptOption`
  cho Concept; BB-02 cho Basic/Shop là Project Document cùng category giai đoạn, cùng
  `SourceEntityType`/`SourceRecordId` với một tệp đã trình, đã `Synced`, PDF/JPEG/PNG và
  không phải tệp đã trình. Cùng transaction, `DesignAcceptanceMilestoneService` mở các
  `ContractPaymentMilestone` chưa mở, chưa `Paid`, có `OpensOnDesignStage` = giai đoạn, thuộc
  hợp đồng `Upstream` của cùng Dự án không ở Draft/Cancelled/Liquidated: ghi `OpenedAt`,
  `OpenedByDesignReviewId`, `DueDate` = ngày ký nếu trống (đã đến hạn thì đánh dấu đã nhắc).
  Sau commit gửi template `crm.contract.milestone-opened-by-design` cho người phụ trách
  hợp đồng và kế toán phụ trách; lỗi gửi chỉ ghi log. `PUT /api/contracts/{id}/milestones`
  nhận `opensOnDesignStage` (chỉ `Upstream`, mỗi giai đoạn một đợt: `MILESTONE_DESIGN_STAGE_INVALID`,
  `MILESTONE_DESIGN_STAGE_DUPLICATE`; đợt đã mở không đổi: `MILESTONE_DESIGN_STAGE_LOCKED`) và trả
  `opensOnDesignStage`, `openedAt`. Migration `DesignAcceptanceOpensMilestone`. Test:
  `DesignReviewServiceTests`, `ContractMilestoneDesignStageTests`.
- `EnsureDesignReviewEvidenceSnapshot` là sửa tương thích chỉ đi tiếp: thêm cột/index
  snapshot còn thiếu, backfill từ Project Document liên kết, dừng nếu có bằng chứng
  không xác định được; `Down` không xoá gì.

#### Hoàn thành giai đoạn

- `GET /api/design-projects/{projectId}/reviews/complete-stage` trả bộ tệp dự kiến gồm ID và SHA-256, ID đợt mới nhất ngoài Nháp, đợt đang mở, mục thiếu, bản vẽ bị bỏ qua, quyền ghi và đợt có thể dùng lại. Mục thiếu có thể kèm `documentId` để thử đồng bộ lại. Ý tưởng nhận thêm `conceptOptionId` và lấy ID đợt ngoài Nháp mới nhất của Rev mới nhất trên phương án đã chọn. Người có phạm vi một hoặc nhiều bộ môn nhận 403 vì thao tác cần xem toàn bộ hồ sơ.
- `POST` cùng tuyến nhận giai đoạn, ID phiên bản Ý tưởng hoặc null, ID đợt mới nhất ngoài Nháp hoặc null, bộ tệp và quyết định. Tuyến này và `client-decision` yêu cầu `Idempotency-Key`. Các tuyến ghi quyết định và tạo hồ sơ thiết kế dùng Read Committed và khóa ghi theo Dự án. Lấy khóa Dự án trước khóa phương án hoặc khóa cấp mã. Ghi quyết định và mở đợt thu trong cùng giao dịch. Ghi nhật ký và gửi thông báo sau commit. Gửi lại cùng khóa không ghi lại nhật ký.
- `AdvanceOnly` ở Ý tưởng hoặc Cơ sở dùng bộ tệp đã ký từ GET. Nếu có đợt đang mở trong cùng giai đoạn, từ chối hoàn thành dù đã có đợt mới hơn. Khách đồng ý ở Chi tiết vẫn ở Chi tiết. IFC giữ tuyến duyệt riêng.
- Cả hai lối ghi quyết định nhận ngày ký qua `clientAcceptanceSignedOn` theo định dạng `YYYY-MM-DD`. Server đổi đầu ngày từ múi giờ ADMIN đặt sang UTC. Client cũ có thể gửi `clientAcceptanceSignedAt`. Mỗi yêu cầu chỉ gửi một trong hai trường.
- Để lấy biên bản trong hộp thoại, dùng `GET /api/operational-projects/{id}/documents?designProjectId={designProjectId}`. Danh sách cấp Dự án và đường tải tệp cũng kiểm tra bộ môn được giao. Khi tải danh sách lỗi, người có quyền sửa vẫn ghi được Yêu cầu sửa hoặc Từ chối từ dữ liệu xem trước.
- `DELETE /api/operational-projects/{id}/documents/{documentId}` trả 400
  `DESIGN_ACCEPTANCE_DOCUMENT_LINKED` nếu đợt trình ở bất kỳ giai đoạn nào đang giữ tệp làm biên bản khách duyệt.
- Lỗi 409 gồm `DESIGN_STAGE_NOT_CURRENT`, `DESIGN_STAGE_FILES_CHANGED`, `DESIGN_STAGE_REVIEW_OPEN` và `DESIGN_STAGE_ACCEPTANCE_NOT_SYNCED`. Lỗi 422 gồm `DESIGN_STAGE_FILES_MISSING`, `DESIGN_STAGE_ACCEPTANCE_REQUIRED` và `DESIGN_STAGE_FEEDBACK_OPEN`. Quyết định không hợp lệ hoặc ghi chú dài hơn 4.000 ký tự trả 400 `DESIGN_STAGE_DECISION_INVALID`. Nếu chỉ được chuyển giai đoạn từ bộ đã ký, lỗi này có `details.reuseOnly: true`. Thiếu quyền ghi trả 403 `DESIGN_STAGE_FORBIDDEN`. Hồ sơ ngoài phạm vi xem trả 404.
- Lối tạo từ Cơ hội cần chọn Dự án trước hợp đồng. Nếu hồ sơ đã có nằm ngoài phạm vi xem, GET trả trạng thái `hidden` và POST trả 403 `DESIGN_CREATE_DOSSIER_HIDDEN`.
- Bốn cột nullable trên `design_reviews` gồm `ClientDecisionSpeaker` (200), `ClientDecisionChannel` (80), `ClientDecisionStatedOn` (date) và `ClientDecisionEvidenceSource` (1000). Migration `AddDesignReviewClientDecisionDetails` cần giữ nguyên bản ghi cũ.

### 12.3 Hồ sơ Concept

- `GET/POST /api/concept-options/{id}/revisions` giữ các tuyến phiên bản, tệp và miễn checklist. R00 tạo cùng phương án. Gỡ liên kết giữ nguyên tài liệu gốc.
- `POST .../revisions/{revisionId}/feedback` trả 410. Ý kiến đã lưu vẫn đọc được trong Trình duyệt. Người có quyền Sửa có thể trả lời với kết quả xử lý. Kiểm ý kiến còn mở trên phiên bản chọn và các phiên bản trước khi trình hoặc chốt.
- Revision thay thế đi sau khi hồ sơ bị trả lại nội bộ, hoặc khách yêu cầu sửa hay từ
  chối. Từ R01, body `reasonCode` bắt buộc và phải là mã đang hoạt động của master data
  `drawing_revision_reason` (PRD v2, M2: bắt buộc chọn lý do Rev; có `client-request`,
  `authority-request`, `internal-error`). R00 và dữ liệu cũ để null.
- Response của revision mới nhất chưa đóng băng có `readiness` (mục còn thiếu, thiếu
  phối cảnh/mô hình 3D, số file đang chờ và đang lỗi đồng bộ, ý kiến cũ chưa phản hồi),
  tính bằng chính hàm mà bước trình dùng; `requiredKinds` là danh sách mục bắt buộc. Web
  không chép lại quy tắc này. `ClientApproved` cần
  Project Document TK-M03 đã ký và sync, người ký, ngày ký; chốt kiểm bằng chứng đó trên
  revision mới nhất. Filtered unique index cho phép một option được chốt mỗi Design
  Project; trạng thái option là concurrency token. `AddConceptDossierRevisions` backfill
  R00.
- Mọi thao tác ghi hồ sơ Concept (sửa, trình, quyết định khách, chuyển trạng thái option,
  xoá tài liệu tay) lấy SQL application lock `concept-dossier-{optionId}` trước khi đọc
  guard; đường ghi mới phải dùng cùng lock. Bằng chứng đã đóng băng/đã trình và file
  nghiệm thu không xoá được qua Project Documents. Response có `canCreateRevision`.
  R00 dùng chung kiểu cũ không biến thành phê duyệt option; revision mới vẫn qua gate
  trình và TK-M03.
- Test `ConceptDossierConcurrencyTests` cần `NICON_SQL_TEST_CONNECTION`, mỗi case tạo/xoá
  database `NiconConceptTest_<guid>` riêng. Spec browser Concept dùng
  `E2E_BACKEND_CONTAINER` (mặc định `nihome31042025-backend`) và `E2E_SQL_CONTAINER`.

### 12.4 Xoá và đóng hồ sơ thiết kế

**Bộ hồ sơ thiết kế không xoá được** (Góp ý lập trình v2, mục 7 và N-03). Hồ sơ không
tiếp tục (khách dừng, trượt thầu) được đóng bằng `POST /api/design-projects/{id}/close`
với `reason` (bắt buộc, tối đa 1,000 ký tự), quyền `design.projects.close`. Mặc định cấp
cho `DEPT_HEAD` phòng Thiết kế (PRD v2, mục 4) và quản trị viên;
`DESIGN_MANAGER` không có. Đây là ngoại lệ duy nhất của quy tắc `DESIGN_MANAGER` bao gồm
mọi quyền thiết kế của bộ quyền `DEPT_HEAD` phòng Thiết kế. Hồ sơ đóng có `Status=Cancelled`, lưu lý do, người và thời
điểm đóng; chỉ xem được với mọi người kể cả quản trị viên, không mở lại. Form sửa không
đặt được `Cancelled`. Phạm vi này chưa gồm các nút xoá khác trong N-03 (báo giá, cơ hội,
dự án). Xoá vĩnh viễn Operational Project vẫn theo mục 7. Hồ sơ thiết kế cũng xoá vĩnh viễn theo mục 7:
`GET /api/design-projects/{id}/deletion-impact` và `DELETE /api/design-projects/{id}` (body
`planToken`, `confirmation`), cùng quyền `design.projects.manage` và `design.records.hard-delete`;
sai mã xác nhận trả 400, kế hoạch đã đổi trả 409, hàng đợi xoá trả 202. Khi Kinh doanh tạo hồ sơ từ Cơ hội,
thông báo `design-project.created` đi tới người đã ghi trên hồ sơ và mọi người giữ quyền
`design.projects.receive-new` (trừ người tạo).

Concept, Basic Design, Shop Drawing và IFC không còn `DELETE`, `deletion-impact` hay xoá
hàng loạt (N-03). Mỗi loại dùng `POST /api/<resource>/{id}/cancel` với body
`{ "reason": "..." }` (`CancelDesignRecordRequest`). Server trả bản ghi sau khi hủy, kèm
`cancelReason`. Quy tắc nằm trong `DesignRecordCancellationService`: `reason` bắt buộc, tối
đa 1,000 ký tự; chỉ người lập (`CreatedByUserId`) hoặc Chủ nhiệm
(`DesignProject.ProjectManagerUserId`) được hủy, SUPER_ADMIN không hủy thay. Hủy được:
Basic `InProgress` (sang `Cancelled`); Concept `Drafting` (sang `Discarded`); Shop `Drafting`
(sang `Cancelled`); IFC `Draft` (sang `Cancelled`). Bản đã trình duyệt nội bộ (Basic
`SubmittedForReview`, `InternallyApproved`; Concept `PendingInternalReview`; Shop `InReview`,
`Approved`) bị từ chối `DESIGN_CANCEL_SUBMITTED_INTERNAL`. Bản ghi giữ mã và lịch sử,
Basic và Shop không sửa hay tải tệp được khi `Cancelled`. Mã lỗi: `DESIGN_CANCEL_REASON_REQUIRED`
và `DESIGN_CANCEL_REASON_TOO_LONG` (400), `DESIGN_CANCEL_NOT_ALLOWED` (403),
`DESIGN_CANCEL_ALREADY_SENT`, `DESIGN_CANCEL_SUBMITTED_INTERNAL`, `DESIGN_CANCEL_ALREADY_CANCELLED`, `DESIGN_CANCEL_IN_IFC` và `DESIGN_CANCEL_STAGE_LOCKED` (400), `DESIGN_CANCEL_CONFLICT` (409). Bản ghi nằm trong đợt review đã gửi khách (`ClientSubmittedAt`) bị từ chối `DESIGN_CANCEL_ALREADY_SENT` dù status còn cho hủy; hủy chỉ làm được ở giai đoạn của bản ghi, như sửa.
Cột `CancelReason` nằm ở bốn bảng; chỉ mục duy nhất của Rev đang làm trên `shop_drawings`
loại cả `Rejected` và `Cancelled`. Quyền `design.records.hard-delete` còn để xoá cả hồ sơ
theo kế hoạch xoá Operational Project. Upload Shop Drawing từ chối khi
`Released` hoặc thuộc packet IFC đã phát hành; trạng thái và đường dẫn file là
concurrency token nên upload chạy đua với phát hành IFC trả `409` và giữ file gốc.

### 12.5 Kích hoạt pháp lý và permit

Tạo permit là luồng tường minh của Operational Project. Hồ sơ pháp lý không bắt buộc và
không chặn trạng thái hợp đồng. Contract Upstream `Design`, `Construction` hoặc
`DesignAndBuild` ở `Signed`, `InProgress` hoặc `OnHold` được gắn hồ sơ bất cứ lúc nào;
`ContractResponse.hasLegalSetup` cho biết đã gắn chưa. Tạo `DesignProject` không tự sinh
permit.

Transaction gắn hồ sơ tạo hoặc dùng lại gói `LegalPermitting` duy nhất của dự án, tạo một
task cho mỗi permit được chọn, ghi phụ thuộc và lịch sử rồi tạo bản ghi gắn hợp đồng; lỗi
validate hoặc concurrency rollback toàn bộ. Unique:
`ContractLegalActivation.ContractId`; gói theo (`OperationalProjectId`,
`LegalPermitting`); loại permit theo dự án; `WorkTaskId` (tuỳ chọn). `DesignProjectId`
nullable cho đọc dữ liệu cũ.

| Method | Route | Permission + scope | Mục đích |
|---|---|---|---|
| `GET` | `/api/contracts/{id}/legal-activation-preview` | `crm.contracts.view`, `permit.checklists.manage` và xem được hợp đồng (không xem được trả `404`) | Điều kiện, loại permit, gói hiện có, thành viên |
| `POST` | `/api/contracts/{id}/activate-with-legal` | như trên; idempotency key, row version | Gắn hồ sơ Legal nguyên tử, không đổi trạng thái hợp đồng |
| `GET`/`POST` | `/api/operational-projects/{id}/legal-setup` | `permit.checklists.manage` và xem được dự án | Thiết lập theo dự án. Trường `contract` trong kết quả là đối tượng mặc định. |
| `GET` | `/api/legal-checklist-templates/options?lang=` | `permit.templates.view` | Loại công trình, quy mô, danh mục giấy phép và `editVersion` của từng loại |
| `PUT` | `/api/legal-checklist-templates/permit-types/{code}` | `permit.templates.manage` | `requiredDocuments` (tối đa 2,000), `processingDays` (1 đến 3,650), `editVersion` từ lúc mở biểu mẫu. Phiên bản cũ trả `409 CONCURRENCY_CONFLICT`. |
| `GET` | `/api/legal-checklist-templates?publishedOnly=true`, `/{id}` | `permit.templates.view` | `publishedOnly=true` chỉ trả phiên bản đang hiệu lực; bỏ filter để xem mọi version. Chi tiết |
| `POST`/`PUT` | `/api/legal-checklist-templates`, `/{id}` | `permit.templates.manage` | Tạo Draft (idempotency key), sửa Draft (row version) |
| `POST` | `/api/legal-checklist-templates/{id}/versions` | `permit.templates.manage` | Clone bản Published/Retired thành Draft mới |
| `POST` | `/api/legal-checklist-templates/{id}/publish`, `/retire` | `permit.templates.publish` | Duyệt độc lập và xuất bản, hoặc ngừng áp dụng mới |

Template: `Code` ASCII bất biến (1–60 chữ/số/`-`/`_`, bắt đầu bằng chữ hoặc số);
`NameVi` (200) và `ScopeVi` (2,000) bắt buộc. Request chỉ nhận tiếng Việt; bản tiếng
Anh, Trung, Nhật nhập ở Dịch nội dung (`/api/translations/entity/LegalChecklistTemplate/{id}`,
trường `Name` và `Scope`), sửa được cả sau khi xuất bản. Ngôn ngữ chưa dịch giữ nguyên
văn tiếng Việt và đổi theo khi tiếng Việt đổi. Response vẫn trả đủ
`NameVi/Name/NameZh/NameJa` và `ScopeVi/Scope/ScopeZh/ScopeJa`.
`Items` có thứ tự, 1–100 mã `permit_type` đang hoạt động, không trùng, có `IsRequired`,
ít nhất một mục bắt buộc. Khi xuất bản, server ghi người duyệt và thời điểm. Người tạo
và mọi người sửa phiên bản đó không được xuất bản. `ApprovalReference` là trường tùy chọn
cho ứng dụng khách cũ (tối đa 1,000 ký tự). `Draft → Published → Retired` do server thực
thi; nội dung tiếng Việt và danh sách giấy phép đã publish là bất biến; không có hard
delete template.

Template còn có `ProjectTypeCode` (danh mục `legal_project_type`), `ScaleBandCode`
(`legal_scale_band`, cần loại) và `Priority` (0 đến 999). Lỗi:
`LEGAL_TEMPLATE_TYPE_REQUIRED`, `LEGAL_TEMPLATE_MATCH_INVALID`,
`LEGAL_TEMPLATE_PRIORITY_INVALID`. Việc gợi ý mẫu chạy ở client (`matchTemplates`);
server kiểm mẫu được chọn còn hiệu lực và các loại giấy phép bắt buộc còn hoạt động khi áp lần đầu. `LegalChecklistTemplateSeeder` tạo bốn bản
Nháp theo loại công trình nếu mã chưa có. Danh mục giấy phép lưu ở
`MasterDataOption.RequiredDocuments` và `ProcessingDays`; bản dịch dùng entity type
`PermitType`, trường `RequiredDocuments`.

Setup và kích hoạt nhận `ChangeReason`. Thiếu lý do khi thêm ngoài mẫu, bỏ mục tùy
chọn của mẫu hoặc bổ sung vào nhóm đã có thì trả `LEGAL_CHANGE_REASON_REQUIRED`; lịch
sử nhóm ghi `LegalChecklistItemsChanged`. Cả hai preview nhận `?lang=`.

Áp template khi setup/kích hoạt: preview trả `Templates`, `AppliedTemplate`,
`WorkPackageRowVersion`, lead/ngày của gói, người/thời điểm áp template. Write nhận
`TemplateId`, `TemplateRowVersion`, `WorkPackageRowVersion`. Gói mới cần template
Published đúng version; dùng lại gói có sẵn luôn cần row version của gói. Bản cũ trả
`409` (`CONCURRENCY_CONFLICT` cho kích hoạt, `crm_concurrency_conflict` cho setup).
Dự án đã có snapshot tiếp tục dùng nó kể cả khi template retire; template khác bị từ
chối. Mục bắt buộc phải đã có task hoặc được đưa vào request, nếu không trả
`LEGAL_REQUIRED_PERMITS_MISSING` trước mọi ghi. Gói Completed/Cancelled không setup được
(`LEGAL_PACKAGE_CLOSED`); hợp đồng thứ hai được dùng lại gói Completed chỉ đọc khi
snapshot đã áp, mục bắt buộc đã link và request không đổi gì. Task mới được phụ thuộc
permit đã cấu hình của cùng dự án; predecessor lạ, chưa link hoặc khác dự án bị từ chối.
Đổi lịch/lead ghi `UpdatedByLegalSetup` kèm giá trị trước/sau. `/api/work-packages`
chung từ chối tạo `LegalPermitting`. Cờ `IsRequired` xác định các giấy phép cần kiểm tra
khi khởi công. CM/NICON vẫn quyết định Q-09/D-04. Mẫu demo vẫn ở trạng thái Draft.
Migration `20261022111459_AddLegalChecklistTemplates` chỉ thêm (permit
cũ `IsRequired=false`, không backfill); không rollback sau khi đã dùng thật nếu chưa có
kế hoạch bảo toàn.

Response template có thêm `CreatedByName`, `UpdatedByName`, `PublishedByName` để UI hiện tên
người thay vì ID.

Route `/api/permits` (và `/api/v1/permits`):

| Method | Route | Permission | Mục đích |
|---|---|---|---|
| `GET` | `/api/permits`, `/{id}`, `/{id}/history` | `permit.checklists.view` | Lọc, phân trang, tóm tắt rủi ro; chi tiết; lịch sử trạng thái cơ quan/tài liệu |
| `PATCH` | `/api/permits/{id}` | `permit.checklists.view` + scope actor dự án | Trạng thái cơ quan, cơ quan, ngày, ghi chú. Chuyển sang `NeedMoreDocs` cần `agencyRequest` (≤ 3,000) và `needsDrawingRevision`; nếu `true` cần thêm `designDeadline` và tuỳ chọn `designerUserId` |
| `GET` | `/api/permits/{id}/design-team` | `permit.checklists.view` + scope dự án | Người thiết kế đang trong đội dự án, cho ô chọn người |
| `GET` | `/api/permit-design-queue` | `work.packages.view` | Việc sửa bản vẽ chờ người phân việc (người đang giữ việc) phân người |
| `POST` | `/api/permit-design-queue/{taskId}/assign` | như trên; idempotency key, row version | Người phân việc chọn người thiết kế; người ngoài đội được thêm vào đội |
| `POST` | `/api/permits/{id}/documents/{kind}` | như trên | Upload bằng chứng nộp/cấp, nguồn module `Legal` |

Việc sửa bản vẽ theo yêu cầu cơ quan (QT-04 bước 4): trong cùng `SaveChanges` với đổi
trạng thái sang `NeedMoreDocs`, `PermitDesignTaskService` tạo một `DepartmentWorkTask`
(`SourcePermitId` trỏ về permit, `ApproverUserId` là người phụ trách permit) trong gói
`General` "Sửa hồ sơ theo yêu cầu cơ quan nhà nước" của dự án; gói được tạo khi chưa có,
người dẫn là người duy nhất giữ `construction.rfis.assign` (`RfiService.DesignHeadAsync`). Có `designerUserId` thì
người đó phải đang trong đội dự án và giữ `construction.rfis.answer`; không có thì việc giao cho TBP
Thiết kế với `AwaitingAssignment = true` cho tới khi `permit-design-queue/{id}/assign`. Lỗi
(thiếu người phụ trách permit, người phụ trách trùng người thiết kế, không xác định được
người phân việc) trả `400` và không đổi trạng thái. FK `SourcePermitId` là `NoAction`, vì
`PermitChecklistItem.WorkTaskId` đã là `SetNull` và SQL Server không cho vòng; xoá permit
gỡ `SourcePermitId` của các việc đó trong cùng giao dịch. `ReturnCount` của permit và
`KpiRecord.ReturnCount` đếm dòng lịch sử có `FromStatus != ToStatus` và `ToStatus` là
`NeedMoreDocs` hoặc `Rejected`.

Permit response có `AllowedStatuses`: trạng thái hiện tại cùng các trạng thái server chấp
nhận chuyển tới (cùng bảng chuyển mà `PATCH` dùng để kiểm). UI chỉ đưa các giá trị này vào ô
chọn. `risk` của `GET /api/permits` đếm theo `operationalProjectId` khi có tham số này, nếu
không thì theo mọi dự án người gọi được xem.

UI workspace Pháp lý: tab giấy phép và tab mẫu checklist; bảng từ `xl` trở lên, thẻ ở màn
hình nhỏ. Việc tiếp theo suy từ trạng thái và cờ rủi ro; đây là hướng dẫn UI, không thay điều
kiện server. Chi tiết tải tài liệu qua API riêng tư, không hiện đường dẫn lưu trữ.

| Method | Route | Permission | Mục đích |
|---|---|---|---|
| `POST` | `/api/permits`, `/api/permits/design-project/{projectId}/ensure` | `permit.checklists.manage` | Đã ngừng: `410 LEGAL_SETUP_REQUIRED` |
| `DELETE` | `/api/permits/{id}` | `permit.checklists.manage` | Bị chặn `409`; dùng luồng cấu hình/xoá an toàn theo aggregate |
| `POST` | `/api/permits/{id}/removal` | `permit.checklists.manage` + xem được dự án | `{reason}`; trả `204`. Lỗi `LEGAL_REASON_REQUIRED` (400), `LEGAL_PERMIT_REMOVE_BLOCKS_START`, `LEGAL_PERMIT_REMOVE_STARTED`, `LEGAL_PACKAGE_CLOSED` (409) |

Permit response có `canRemove`. Bỏ giấy phép chạy trong một transaction Serializable:
lưu bản chụp (giấy phép, lịch sử, liên kết, lý do) vào `DepartmentWorkPackageHistory`
(`LegalPermitRemoved`), xóa giấy phép, chuyển công việc sang `Cancelled` và xóa liên kết
tiền nhiệm. Công việc `Cancelled` không còn giấy phép trong gói Pháp lý bị bỏ qua khi
đóng gói và không mở lại được. Audit log chỉ giữ ID và lý do vì bị dọn theo thời hạn.

`Submitted`, `UnderReview`, `NeedMoreDocs` cần ngày nộp và file hồ sơ nộp; `Issued` cần
ngày cấp, file giấy phép và `permit.checklists.mark-issued`. File nằm trong catalog
`LegalPermits` dưới `03_Xin_phep_Phap_ly` (`ProjectDocumentSourceModule.Legal`).
`DepartmentWorkTask` liên kết sở hữu assignee, approver, kế hoạch, tiến độ, phụ thuộc.
Assignee chỉ trình `Completed` khi permit đã `Issued` đủ bằng chứng; xác minh chuyển
`Completed → Verified`; trả về cần lý do và chuyển `Completed → InProgress` mà không
đổi trạng thái cơ quan.

#### Miễn áp dụng giấy phép khi khởi công

Bốn API dưới đây cũng nhận tiền tố `/api/v1/permits`. Người gọi phải xem được dự án
của giấy phép. API trả `404` nếu không tìm thấy giấy phép hoặc dự án nằm ngoài phạm vi
người gọi được xem.

| Method | Route | Permission | Mục đích |
|---|---|---|---|
| `GET` | `/api/permits/{id}/exemption` | `permit.checklists.view` | Xem yêu cầu gần nhất, các thao tác được phép và cờ `gatesStart` |
| `POST` | `/api/permits/{id}/exemptions` | `permit.checklists.manage` | Gửi yêu cầu kèm `reason` bắt buộc |
| `POST` | `/api/permits/{id}/exemptions/{exemptionId}/decision` | `permit.exemptions.approve` | Duyệt (`approve=true`) hoặc từ chối (`approve=false`). Từ chối cần `note` |
| `POST` | `/api/permits/{id}/exemptions/{exemptionId}/revoke` | `permit.checklists.view` và quyền theo trạng thái | Rút yêu cầu `Pending` cần `permit.checklists.manage`. Thu hồi miễn `Approved` cần quyền đó hoặc `permit.exemptions.approve` và phải có `note` |

Nếu dự án có mục bắt buộc, server chỉ xét các mục đó khi khởi công. Nếu không có mục
bắt buộc, dự án cần ít nhất một giấy phép và server xét tất cả giấy phép. Mỗi mục được
xét phải ở trạng thái `Issued` và còn hạn đến hết ngày hết hạn hoặc có yêu cầu miễn đã duyệt (`Approved`).
Chỉ được yêu cầu miễn khi mục đó chưa đạt. Yêu cầu `Pending` vẫn chặn khởi công.

Người duyệt phải có tài khoản đang hoạt động, quyền duyệt miễn và `operations.projects.view`.
Họ cũng cần `permit.checklists.view`. Họ phải có thêm `operations.projects.view.all` hoặc thuộc đội dự án (PM, người tạo hoặc
thành viên còn hiệu lực). Người gửi và người phụ trách giấy phép không được duyệt hay từ chối. Server lấy người
phụ trách từ `WorkTask.AssigneeUserId`, nếu không có công việc thì lấy `OwnerUserId`.
Mỗi lý do và ghi chú dài tối đa 1.000 ký tự.

Bảng `permit_exemptions` (migration `AddPermitExemptions`) lưu từng yêu cầu, lý do,
người thực hiện, thời điểm và `RowVersion`. Chỉ mục duy nhất có điều kiện cho phép mỗi
giấy phép có một dòng đang mở (`Pending` hoặc `Approved`). Đổi `ExpiresAt` hoặc đổi
trạng thái sang bất kỳ giá trị nào khác `Expired` sẽ đóng dòng đang mở thành `Superseded`
và ghi lịch sử. Rút và thu hồi đều ghi `Revoked`. Server cập nhật bản chuẩn bị thi công
mới nhất trong cùng lần lưu để lệnh khởi công dùng phiên bản cũ không thể ghi đè.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| `400` | `PERMIT_EXEMPTION_REASON_REQUIRED` | Thiếu lý do bắt buộc hoặc vượt giới hạn ký tự |
| `400` | `PERMIT_EXEMPTION_NOT_GATING`, `PERMIT_EXEMPTION_NOT_NEEDED` | Giấy phép không chặn khởi công hoặc đã cấp và còn hạn |
| `400` | `PERMIT_EXEMPTION_NOT_PENDING`, `PERMIT_EXEMPTION_NOT_OPEN` | Yêu cầu không còn chờ duyệt hoặc đã đóng |
| `400` | `APPROVAL_NO_DECIDER` | Không có người đủ điều kiện duyệt. `params.roleLabelKey` chỉ ra quyền cần cấp |
| `400` | `APPROVAL_EMAIL_MISSING`, `APPROVAL_RECIPIENT_LOCKED` | Người nhận thiếu email hợp lệ hoặc tài khoản đã bị khóa |
| `403` | `PERMIT_EXEMPTION_FORBIDDEN`, `PERMIT_EXEMPTION_SELF_APPROVAL` | Thiếu quyền hoặc người quyết định là người gửi hay người phụ trách |
| `409` | `PERMIT_EXEMPTION_ALREADY_OPEN`, `PERMIT_EXEMPTION_STARTED` | Đã có yêu cầu đang mở hoặc dự án đã khởi công |
| `409` | `crm_concurrency_conflict` | Dữ liệu đã đổi khi lưu. Tải lại trước khi thử lại |

Quản trị viên sửa bốn mẫu tại `/admin/email-templates`. Server lưu yêu cầu và email
`permit-exemption.approval-requested` trong cùng giao dịch. Hàng đợi gửi một thư chung
cho những người đủ điều kiện duyệt. Người gửi nhận `permit-exemption.approved` khi được
duyệt, `permit-exemption.rejected` kèm lý do khi bị từ chối hoặc `permit-exemption.closed`
khi rút hay thu hồi, kèm lý do nếu có. Liên kết mở `/admin/permits?permitId={permitId}`.
Server không xếp thư khi thiếu địa chỉ gốc của yêu cầu HTTP hoặc khi chuyển sang `Superseded`.

### 12.6 Phát hành IFC qua duyệt

Không còn đường phát hành một bước: `POST /api/ifc-releases/{id}/release` đã bị xoá. Gói chỉ
thành `Released` khi người đúng bước duyệt xong bước cuối. Trạng thái gói
(`IfcReleaseStatus`): `Draft`, `PendingCheck`, `PendingApproval`, `Released`, `Cancelled`.

Luồng duyệt là luồng `design.shop / issue-for-construction` (Cài đặt → Luồng duyệt). Mỗi bước
nêu các vai trò hoặc nhóm vai trò được duyệt (mặc định Chủ nhiệm thiết kế rồi PM); người gửi
chọn một người thuộc các vai trò đó cho từng bước. Chuỗi và người đã chọn chốt lúc gửi, nằm ở
`IfcRelease.ApprovalStepsJson`. Người lập (`CreatedByUserId` và `SubmittedByUserId`) không
được chọn và không duyệt gói của mình; một người chỉ duyệt một bước của mỗi lần gửi, trực
tiếp hay duyệt thay.

Mọi lệnh dưới đây cần `design.ifc.view`. `submit`, `approve`, `return`, `withdraw` bắt buộc
mang `rowVersion` trong body hoặc header `If-Match`: thiếu hay sai định dạng trả
`400 INVALID_ROW_VERSION`, token cũ trả `409 CONCURRENCY_CONFLICT`.

| Method | Route | Ai | Việc |
|---|---|---|---|
| `GET` | `/api/ifc-releases/{id}/approval-chain` | người lập có quyền Sửa hồ sơ | Các bước, người duyệt từng bước, `blockers`; dùng cho hộp thoại Gửi duyệt |
| `POST` | `/api/ifc-releases/{id}/submit` | như trên | `Draft` sang `PendingCheck` hoặc `PendingApproval`; body `rowVersion`, `approverUserIds` (một id cho mỗi bước thêm) |
| `POST` | `/api/ifc-releases/{id}/approve` | người đến lượt hoặc người duyệt thay | Bước không cuối: sang bước sau. Bước cuối: kiểm lại điều kiện rồi phát hành trong cùng giao dịch |
| `POST` | `/api/ifc-releases/{id}/return` | như `approve` | Về `Draft`; `reason` bắt buộc, tối đa 1,000 ký tự |
| `POST` | `/api/ifc-releases/{id}/withdraw` | người tạo hoặc người gửi gần nhất | Về `Draft` |
| `GET` | `/api/ifc-releases/{id}/items/{itemId}/content` | người xem được gói, gồm người đang đến lượt duyệt và người duyệt thay | Tệp chính của bản vẽ trong gói; trang duyệt dùng route này |

**Rev mới của bản vẽ đã phát hành (issue #512).** Mỗi Rev là một dòng `shop_drawings` mới, cùng
`DrawingCode`, vì tệp và mã băm phát hành gắn theo dòng (`ProcurementIfcController.Content`
so với `IfcReleaseItem.ReleasedFileSha256`). Cột mới: `RevisionNumber` (0 là bản gốc; Rev mới =
số đang hiển thị của bản trước + 1), `SupersedesShopDrawingId`, `RevisionRecordId` (bản ghi
`drawing_revisions` giữ lý do và ghi chú, gắn vào **dòng cũ** để KPI tính lỗi cho người vẽ bản
gốc), `SupersededAt`. Chỉ mục duy nhất `(DesignProjectId, DrawingCode, RevisionNumber)` thay
cho `(DesignProjectId, DrawingCode)`, và chỉ mục lọc duy nhất trên `SupersedesShopDrawingId`
(`Status` khác `Rejected`) bảo đảm mỗi bản vẽ chỉ có một Rev sống: đang làm hoặc đã phát hành; Rev bị từ chối nhả chỗ, và Rev kế tiếp đếm tiếp từ số cao nhất cùng mã. Các cột và chỉ mục
do hai migration `AddShopDrawingRevisions` và `ReviseShopDrawingRevisionKeys` tạo.
| Method | Route | Ai | Việc |
|---|---|---|---|
| `POST` | `/api/shop-drawings/{id}/revisions` | quyền Sửa trên bản vẽ (như `PUT`) | Body `reasonCode`, `note`; `201` trả dòng Rev mới. Lỗi `SHOP_REV_NOT_RELEASED`, `SHOP_REV_SUPERSEDED`, `SHOP_REV_OPEN_EXISTS` (409), `SHOP_REV_REASON_INVALID`, `SHOP_REV_NOTE_REQUIRED` (400) |
Khi gói chứa Rev phát hành, `IfcReleaseService` đặt `SupersededAt` cho dòng cũ trong cùng giao
dịch phát hành (dòng giữ `Status = Released`, không đổi `UpdatedAt` và tệp) rồi gửi mẫu thông
báo `design-ifc.revision-released` cho người nhận gói cũ, Chỉ huy trưởng
(`CmScheduleBaseline.SiteManagerUserId` của tiến độ CM `Published` mới nhất; thiếu thì ghi nhật
ký) và `ConstructionTask.OwnerUserId` của công việc gắn bản cũ, mỗi người một lần.
`GET /api/construction-tasks/{id}/drawings`: `available` bỏ bản đã `SupersededAt`; `linked`
dựng từ liên kết của công việc nên vẫn có bản Hết hiệu lực kèm `expired`,
`replacementIfcReleaseItemId`, `canSwitch`. `PUT` cùng route cho giữ liên kết cũ tới bản Hết
hiệu lực, từ chối thêm mới và từ chối đổi khi công việc đã hoàn thành hoặc đã hủy. Chuyển sang
Rev mới là một lần `PUT`.
Phản hồi `IfcReleaseResponse` có thêm `rowVersion`, khối `approval` (người gửi, bước hiện
tại, `dueAt`, `isOverdue`, `canSubmit`, `canDecide`, `canWithdraw`, `waitingBlock`) và
`decisions` (người, người được duyệt thay, bước, lý do, thời điểm). Gói phát hành trước thay
đổi có `steps` và `decisions` rỗng. Người không có quyền xem gói nhận `404`.

Lỗi nghiệp vụ trả `400` với `{ code, message, params }`. Mã mới, ghép với khóa i18n
`ifcRelease.error.<mã>`:

| Nhóm | Mã |
|---|---|
| Luồng | `IFC_APPROVAL_FLOW_MISSING`, `IFC_APPROVAL_FLOW_INVALID` |
| Người trong chuỗi | `APPROVAL_NO_HOLDER` (chưa ai thuộc vai trò của bước và mở được hồ sơ; `params.stepName` là tên bước ADMIN cần sửa), `IFC_AUTHOR_IS_APPROVER`, `IFC_APPROVER_NOT_CHOSEN`, `IFC_APPROVER_TWICE` |
| Quyết định | `IFC_NOT_YOUR_TURN`, `IFC_NOT_ALLOWED`, `IFC_APPROVER_ALREADY_DECIDED`, `IFC_RETURN_REASON_REQUIRED`, `IFC_WITHDRAW_NOT_AUTHOR` |
| Trạng thái | `IFC_NOT_DRAFT`, `IFC_NOT_PENDING`, `IFC_PENDING_LOCKED` |
| Điều kiện phát hành (kiểm lúc gửi và kiểm lại lúc duyệt cuối) | `IFC_NO_ITEMS`, `IFC_NO_RECIPIENTS`, `IFC_CLIENT_APPROVAL_MISSING`, `IFC_DRAWING_NOT_READY`, `IFC_RECIPIENT_NOT_ELIGIBLE`, `IFC_PRIMARY_FILE_UNAVAILABLE`, `IFC_PRIMARY_FILE_NOT_APPROVED` |

`apiError.ts` nội suy `stepName`, `personName`, `drawingCode` vào thông báo. Gói chờ khoá tên,
ghi chú, bản vẽ, nơi nhận và việc hủy (`IFC_PENDING_LOCKED`); người lập rút về `Draft` để sửa.

Lưu luồng `design.shop / issue-for-construction` kiểm như mọi luồng: mỗi bước có tên và ít nhất một
vai trò hoặc nhóm vai trò. Người gửi chọn một người trong số đó cho từng bước; không còn bước nào gắn
với Chủ nhiệm hay PM chính của dự án. Luồng đã lưu sai từ trước làm `submit` trả `IFC_APPROVAL_FLOW_INVALID`.

Hộp duyệt và duyệt thay: `GET /api/my-work/approvals` có nguồn `IfcRelease`
(`linkUrl=/admin/ifc-releases/{id}`); danh sách ủy quyền thêm nguồn này, xem lịch sử cần
`design.ifc.view`. Quyết định ghi `ifc_release_decisions` (người bấm, người được duyệt thay).

Nhắc hạn: `IfcApprovalReminderWorker` chạy lúc khởi động rồi mỗi 15 phút
(`IfcApprovalReminderService.SendOverdueAsync`). Bước quá hạn khi `StartedAt` cộng
`slaHours` đã qua; chỉ nhắc người còn quyết định được, gửi mẫu `design-ifc.approval-overdue`
một lần cho mỗi lần bước mở. Dấu đã nhắc nằm ở `crm_due_reminders` (loại
`ifc.approval-overdue`, `EntityId` là `Id` của dòng quyết định đã mở bước); khoá duy nhất
`(Kind, EntityId, DueDate)` có sẵn, không cần migration. Hai mẫu khác:
`design-ifc.approval-requested`, `design-ifc.returned`; sửa ở `/admin/email-templates` như
mọi mẫu thông báo. Audit: `ifc-release.submit|approve|return|withdraw|release`.

Xoá cứng cả hồ sơ thiết kế có thêm nhóm `design.ifcReleaseDecisions` (xoá cùng gói) trong
bảng ảnh hưởng.

Cột của migration `AddIfcReleaseApproval` (đã có trong `Migrations`;
mọi cột mới nullable nên dữ liệu cũ đọc đúng, không backfill):

- `ifc_releases`: `ApprovalStepsJson` nvarchar(max), `ApprovalStepIndex` int,
  `SubmittedByUserId` int (FK `users`, không cascade), `SubmittedAt` datetime2.
- Bảng mới `ifc_release_decisions`: `Id`, `IfcReleaseId` (FK cascade, chỉ mục), `Action`
  nvarchar(20), `StepOrder`, `StepName` nvarchar(200), `ActorUserId`, `OnBehalfOfUserId`
  (FK `users`, không cascade), `Reason` nvarchar(1000), `CreatedAt`.
- `Status` đã là chuỗi: thêm `PendingCheck`, `PendingApproval` không đổi cột.

Đến khi migration này chạy, các endpoint trên và test cần SQL thật chưa chạy được trên DB đã
có; test đơn vị chạy trên InMemory. Test: `IfcApprovalRulesTests`, `IfcReleaseServiceTests`,
`WorkflowConfigServiceTests`, `admin-ifc-release.spec.ts`, `procurement-ifc-receipt-live.spec.ts`.

---

## 13. Thi công và Module 4

### 13.1 Bố cục workspace thi công (frontend)

Menu Thi công chia theo vai trò; mỗi màn thuộc đúng một mục menu.

| Nhóm | Route | Nội dung |
|---|---|---|
| Ban chỉ huy công trường (BCH) | `/admin/construction/bch/operations` | Tab `resources` (yêu cầu nguồn lực), `diary` (nhật ký) |
| | `/admin/construction/bch/qa-qc` | Tab `dossiers`, `punchlist`, `acceptance`, `hse` (ẩn khi thiếu quyền xem) |
| | `/admin/construction/bch/qs` | QS batch |
| Phòng CM | `/admin/construction/cm/schedule` | Tab `plan` (tiến độ CM + chuẩn bị), `tasks`, `diary` (scope review) |
| | `/admin/construction/cm/commercial` | Tab `resources`, `qs` |
| | `/admin/construction/cm/quality` | Tab `dossiers` (kèm quản lý template QA/QC), `punchlist`, `acceptance`, `asbuilt`, `handover` |
| | `/admin/construction/cm/safety` | HSE |
| | `/admin/construction/cm/contracts` | Hợp đồng |

- `ConstructionWorkspaceShell` mặc định hiện danh sách trên mọi dự án người dùng được xem.
  Bộ chọn cạnh ô tìm kiếm dùng trang đầu của `GET /api/operational-projects` theo từ khóa.
  URL có `projectId` và `browse=1` giữ chế độ danh sách. Sổ tiến độ CM gửi `projectId`
  tùy chọn đến `GET /api/operational-projects`. Máy chủ lọc theo mã định danh, quyền
  truy cập và các điều kiện tìm kiếm trước khi đếm và lấy trang. Liên kết từ một dòng
  mở màn hình xử lý của hồ sơ. Danh sách nhận `status` từ URL, ghi lại khi người dùng đổi
  bộ lọc, và đổi tab thì bỏ `status`.
- `GET /api/construction/registers/{register}` trả `items`, `total`, `page`, `pageSize` và `statusOptions`.
  Hỗ trợ `projectId`, `search`, `status`, `page` và `pageSize` tối đa 100. Sổ nguồn lực
  nhận thêm `resourceType`. Tổng giá trị cam kết của hợp đồng dùng phạm vi dự án. Server kiểm quyền xem
  phân hệ và phạm vi dự án trước khi đếm và lấy trang. Nhiệm vụ, nhật ký, punchlist,
  nghiệm thu, hoàn công và bàn giao dùng API danh sách riêng đã có phân trang.
- API sổ theo dự án giữ dạng mảng cho các lời gọi cũ. Gửi `page` để lấy 20 dòng và
  đọc tổng từ `X-Total-Count`. Danh sách nguồn lực trong dự án nhận thêm `search`, `status`
  và `resourceType`. Với liên kết hồ sơ, gửi `recordId` để lấy bản ghi cần mở
  trong đúng dự án. API tạo và duyệt vẫn dùng ngữ cảnh và quyền hiện có.
- Panel nhận `scope: "execute" | "review"` (`constructionScope.ts`). Scope là ngữ cảnh
  portal, không phải gate quản lý: `useConstructionActions` cho `canManage` khi có quyền
  `manage`/`create` của module hoặc, ở scope review, quyền giám sát `cm-review`;
  `canApprove` chỉ ở scope review nên BCH không bao giờ thấy nút duyệt, từ chối, xác
  nhận, xác minh, đóng, hoàn thành. Sửa/xoá dòng cần `canManage` và là giám sát hoặc
  tác giả.
- CM tạo, sửa, trình, xoá và giám sát bản ghi BCH thực hiện. Người giám sát CM sửa bản
  nháp của BCH không trở thành tác giả, nên `createdByUserId ≠ approverUserId` vẫn giữ.
  Server luôn kiểm review độc lập: người lập hoặc người gửi biên bản nghiệm thu không
  `/approve` hay từ chối được (`400`), người lập hoặc người gửi nhật ký không `/confirm`
  được. UI ẩn các nút đó theo `createdByUserId`/`submittedByUserId` của dòng.
- `DEPT_HEAD:CONSTRUCTION` có `construction.acceptance.view.all`, `construction.handover.view.all`
  và `approve`, không có `manage`: thấy mọi biên bản để duyệt hoặc từ chối (`/reject`), không
  lập hay sửa.
- Resource request, hồ sơ QA/QC, QS batch, HSE, công việc thi công và Punch xoá bằng lưu trữ rồi
  xoá vĩnh viễn (xem "Lưu trữ sáu loại hồ sơ công trường" bên dưới). Quyền `construction.hse.delete`
  đã bỏ; `RbacSeeder` gỡ nó khỏi cơ sở dữ liệu cũ.
- Tab lưu ở `?tab=` (replace), bỏ qua tab bị ẩn khi chọn mặc định. URL cũ đi qua
  `ConstructionRedirect.tsx`, giữ query và hash.
- Trường người dùng mới khó đoán có placeholder ví dụ và một dòng gợi ý gắn
  `aria-describedby`.
- Dữ liệu mẫu (`ConstructionSampleSeeder`, chỉ Development): dự án `PJ-SAMPLE-003` có
  đủ trạng thái cho mọi màn CM/BCH (`QA-SAMPLE-*`, `QS-SAMPLE-*`, `HSE-SAMPLE-*`,
  `WBS-BASELINE-ANPHU-R1`, `RR-SAMPLE-ANPHU-*`). Không dùng các mã này trong logic
  production.

### 13.2 Phần đã triển khai

**RFI (PH-08, sổ TC-M16).** Route `/api/operational-projects/{projectId}/construction/rfis`
(và `/api/v1`), dịch vụ `IRfiService`:

| Method/path | Permission | Mục đích |
|---|---|---|
| `GET /`, `GET /{id}`, `GET /responders` | `construction.rfis.view` | Sổ RFI (cờ `Overdue` khi `Open` và `RequiredBy` trước hôm nay theo múi giờ ADMIN); người trả lời được chọn = thành viên dự án đang hoạt động và PM |
| `POST /` | `…create` (PM, CHT, QA/QC công trường, QS) | Lập RFI, `Number` kế tiếp theo dự án, người thực hiện khác người lập |
| `POST /{id}/answer` | `…view` và đúng `AssignedToUserId` | `Open → Answered`, ghi `AnsweredAt` |
| `POST /{id}/follow-up`, `/close` | `…create` và đúng người lập | Hỏi lại (`Answered → Open`) hoặc đóng (`Answered → Closed`) |
| `POST /export` | `…create` | `IRfiRegisterExportService`: sổ TC-CB-M16 (xlsx, 8 cột TC-M16, ngày theo múi giờ ADMIN), lưu qua `IProjectDocumentService.UploadAsync` với category `ConstructionPreparation` (Drive `05_ThiCong/01_ChuanBi`) rồi trả file |

`POST /` với `RouteToDesignHead = true` (Góp ý v2 §7 câu 3) giao RFI cho người phân RFI, tức người dùng
duy nhất đang hoạt động giữ `construction.rfis.assign`, không tính role hệ thống (`/responders` trả `DesignHead`,
`null` khi không có hoặc có nhiều hơn một người), và đặt `AwaitingAssignment`. Khi cờ này bật thì không
trả lời được. Hàng chờ ở route `/api/rfi-queue` (`construction.rfis.view`, lọc theo người được giao):
`GET /` danh sách, `GET /designers` người giữ `construction.rfis.answer`, `POST /{id}/assign` (idempotency, rowVersion)
chuyển cho một người giữ `construction.rfis.answer`. Người đó chưa xem được dự án thì được thêm vào đội với vai trò theo
chức danh (KTS, kết cấu, MEP; còn lại là Observer) qua `AddMemberAsync(..., callerAuthorized: true)`.
Thông báo `construction.rfi.queued` báo cho người phân RFI, link tới `/admin/construction/rfis/queue`.

Thiết kế (`DEPT_HEAD` phòng Thiết kế, DESIGN_MANAGER, KTS, kỹ sư MEP/kết cấu) có `view` để trả lời.
Mỗi lần hỏi/đáp là một `RfiEntry` (`Question`, `Answer`, `FollowUp`). Thông báo InApp
`construction.rfi.assigned` (lập, hỏi lại → người thực hiện) và `construction.rfi.answered`
(trả lời → người lập); lỗi gửi thông báo chỉ ghi log, không huỷ thao tác.

**Sổ shop drawing (PH-07, sổ TC-M04).** Tên trong code là `SiteSubmittal`, vì `ShopDrawing` đã là bản vẽ chi tiết
của Thiết kế. Route `/api/operational-projects/{projectId}/construction/site-submittals` (và `/api/v1`), dịch vụ
`ISiteSubmittalService`, bảng `site_submittals`, `site_submittal_submissions` (mỗi lần trình hoặc mỗi bản phát hành
là một lượt, có tệp riêng) và `site_submittal_recipients`. Mọi lệnh cần quyền xem dự án (`IProjectAccessService`),
không thì trả 404; dự án `Completed` hoặc `Cancelled` chỉ đọc (`SITE_SUBMITTAL_PROJECT_CLOSED`).

| Method/path | Permission | Mục đích |
|---|---|---|
| `GET /`, `GET /{id}`, `GET /members` | `construction.shop-drawings.view` | Sổ, kèm `LateDays`; `/members` là thành viên dự án đang hoạt động, cờ `CanReceive` cho biết vai trò có `view` hay không |
| `GET /{id}/submissions/{sid}/content`, `/approved-content` | `…view` | Tải tệp của một lượt. Dòng phải thuộc dự án và lượt phải thuộc dòng, không thì 404. Quyền mở tệp là quyền xem dự án (đội dự án, người tạo, người có quyền xem mọi dự án như BGĐ và trưởng bộ phận); phân phối chỉ gửi thông báo, không giới hạn tệp |
| `POST /` | `…manage` | Dòng kế hoạch (nguồn `Nicon` hoặc `Subcontractor`), `Number` kế tiếp theo dự án, thử lại một lần khi trùng rồi `409 SITE_SUBMITTAL_NUMBER_CONFLICT` |
| `POST /issued` (multipart) | `…manage` | Bản chủ đầu tư hoặc tư vấn giám sát phát hành (`Owner`, `Consultant`): vào thẳng `Approved`, ngày nhận ghi vào `ActualApprovalDate`, bên phát hành ghi vào `Recipient` |
| `PATCH /{id}` | `…manage` | Khi `Planned` sửa cả kế hoạch; sau đó chỉ sửa ghi chú và người phụ trách |
| `POST /{id}/submit` (multipart) | `…manage` | `Planned`, `ChangesRequested` hoặc `Recalled` → `Submitted`, mở một lượt mới; xóa `ActualApprovalDate` |
| `POST /{id}/request-changes`, `/approve` (multipart) | `…manage` | `Submitted` → `ChangesRequested`, hoặc → `Approved` kèm bản có xác nhận của chủ đầu tư hoặc tư vấn giám sát |
| `POST /{id}/distribute` | `…manage` | `Approved` hoặc `Distributed` → `Distributed`; chỉ thành viên dự án có `…view` theo vai trò nhận được; thêm người sau thì chỉ người mới được báo |
| `POST /{id}/recall`, `/cancel` | `…manage` | Thu hồi (từ `Distributed`, cần lý do, lưu trên lượt) hoặc hủy (từ `Planned`, cần lý do) |
| `POST /export` | `…manage` | `ISiteSubmittalRegisterExportService`: sổ TC-M04 (xlsx, 8 cột của biểu mẫu rồi nguồn, người phụ trách, trạng thái); dự án đã đóng bị từ chối; lưu qua `IProjectDocumentService.UploadAsync` với category `ConstructionPreparation` rồi trả file |

Không có endpoint xóa: lịch sử giữ nguyên. Mọi lệnh ghi đổi trạng thái (trừ `POST /export`) cần `Idempotency-Key`; lệnh sửa, trình, ghi ý kiến, duyệt,
phân phối, thu hồi và hủy cần thêm `RowVersion` (`CrmConcurrency`), một bản cũ trả 409. Lỗi nghiệp vụ trả 400 với `{ code, field, message }`, mã
`SITE_SUBMITTAL_*` (`FIELD_REQUIRED`, `FILE_REQUIRED`, `FILE_INVALID`, `DATE_INVALID`, `SOURCE_INVALID`,
`STATUS_INVALID`, `MEMBER_INVALID`, `RECIPIENT_NO_ACCESS`, `RECIPIENT_ALREADY_RECEIVED`,
`ISSUED_NOT_RESUBMITTABLE`, `PROJECT_CLOSED`); trình duyệt dịch theo
`siteSubmittals.error.*`. Tệp lưu ở `/files/business-documents/site-submittals` (thuộc `PrivateFiles`);
tệp đã lưu mà lưu cơ sở dữ liệu lỗi thì bị xóa.

`LateDays` tính theo múi giờ ADMIN: dòng `Planned` trễ sau `PlannedSubmitDate`; `Submitted` và `ChangesRequested`
trễ sau `ApprovalRequiredDate`; `Approved`, `Distributed`, `Cancelled` không trễ; `Recalled` không tính cho đến
khi trình lại. Ngày trình, nhận và duyệt không được sau hôm nay; ngày yêu cầu xét duyệt bắt buộc khi trình và
không trước ngày trình. `ContractStartDate` không bắt buộc và không bị ràng với ngày trình kế hoạch.

Thông báo InApp `construction.siteSubmittal.distributed` (người nhận bản vẽ) và `…recalled` (mọi người đã nhận
lượt đó); lỗi gửi chỉ ghi log. Quyền `construction.shop-drawings.view` và `.manage` nằm trong
`rbac-defaults.json`: PM, CHT, QA/QC và QS công trường, KTS, kỹ sư kết cấu, kỹ sư MEP, quản lý thiết kế có `manage`;
trưởng bộ phận Thiết kế, trưởng bộ phận Thi công và BGĐ (qua mẫu `**.view`) có `view`; Cung ứng, Kế toán, Kho và Pháp lý không có. Xóa dự án xóa các dòng
trong sổ (`operations.siteSubmittals` ở mức `Delete`) cùng tệp trình và tệp đã duyệt trên máy chủ; tệp nằm ngoài thư mục riêng hoặc dùng chung với dự án khác thì chặn (`site-submittal-file`).

**Trình duyệt mẫu vật tư (PH-06, biểu mẫu TC-M05 và TC-M06).** Tên trong code là `MaterialSample`. Route
`/api/operational-projects/{projectId}/construction/material-samples` (và `/api/v1`), dịch vụ `IMaterialSampleService`,
bảng `material_samples` (phiếu, `Number` theo dự án, hiển thị `MV-nn`), `material_sample_lines` (1 đến 50 dòng vật tư, đánh số
theo phiếu), `material_sample_boq_lines` (gắn tùy chọn theo dòng vật tư, tối đa 50 liên kết mỗi phiếu), `material_sample_rounds`
(mỗi lần trình giữ ngày, kết quả chung và tệp xác nhận), `material_sample_round_lines` (bản chụp từng dòng vật tư lúc trình,
kết quả và ý kiến của dòng) và `material_sample_files` (tối đa 10 tệp mỗi lần trình). Các cột trạng thái và kết quả lưu dạng chuỗi.
Mọi lệnh cần quyền xem dự án (`IProjectAccessService`), không thì 404; dự án `Completed` hoặc `Cancelled` chỉ đọc
(`MATERIAL_SAMPLE_PROJECT_CLOSED`).

| Method/path | Permission | Mục đích |
|---|---|---|
| `GET /` | `construction.material-samples.view` | Danh sách tóm tắt kèm `LateDays`, lấy hãng và xuất xứ của dòng có số thứ tự nhỏ nhất, nơi nhận và ngày có kết quả của lần trình có số lớn nhất. Nhận `page`, `search` (số phiếu, mã hoặc tên vật tư) và `status` (một trạng thái, hoặc `Late`), xếp phiếu trễ, chờ trả lời, không đạt, nháp lên trước |
| `GET /{id}`, `GET /boq-lines` | `construction.material-samples.view` | Chi tiết phiếu kèm `LateDays`. `/boq-lines` trả các dòng của BOQ thi công đã duyệt hiện hành (`BoqLineage.CurrentApprovedRevisionIdAsync`) |
| `GET /{id}/rounds/{roundId}/files/{fileId}`, `/confirmation` | `…view` | Tải tệp. Dòng phải thuộc dự án, lượt thuộc dòng và tệp thuộc lượt, không thì 404 |
| `GET /export` | `…view` | `IMaterialSampleRegisterExportService` tải sổ TC-M05 (`?format=xlsx` mặc định hoặc `docx`, giá trị khác trả `400`; 8 cột biểu mẫu rồi lần trình và trạng thái). Mỗi lần trình dùng hai ngày đã chụp, phiếu `Draft` dùng ngày trên phiếu, phiếu `Cancelled` không vào sổ. Số/No là `{mã PJ}/TC-M05`. Bản in A4 ngang có hướng dẫn dưới bảng, tiêu đề bảng lặp lại, chân trang có mã PJ, số trang, mã và tên biểu mẫu. Dự án đã đóng vẫn xuất được. Hệ thống không lưu bản xuất vào tài liệu dự án |
| `GET /{id}/slip` | `…view` | Phiếu TC-M06 bản Word. `?roundId=` in bản chụp của lượt đó; không có `roundId` in các dòng sẽ gửi (chỉ `Draft` hoặc `Failed`, không thì `STATUS_INVALID` hoặc `NOTHING_TO_SUBMIT`). Lượt hoặc phiếu không thuộc dự án trả `404`. Không lưu bản xuất |
| `POST /` | `…manage` | Tạo phiếu `Draft`; `Number` kế tiếp theo dự án, thử lại một lần khi trùng rồi `409 MATERIAL_SAMPLE_NUMBER_CONFLICT` |
| `PATCH /{id}` | `…manage` | Sửa khi `Draft` hoặc `Failed`, gửi đủ danh sách dòng. `Draft` thêm, sửa, bỏ dòng và máy chủ đánh số lại. `Failed` khóa dòng đã đạt (`MATERIAL_SAMPLE_LINE_LOCKED`), sửa dòng còn lại, chỉ bỏ được dòng có kết quả gần nhất `Failed`; mọi dòng còn lại đã đạt từ trước lệnh lưu thì phiếu chuyển trạng thái đạt ngay và ghi audit `material-sample.close`; không thêm dòng và không đánh số lại. Liên kết BOQ đã gắn được giữ; liên kết mới phải thuộc BOQ đã duyệt hiện hành |
| `POST /{id}/submit` (multipart) | `…manage` | `Draft` hoặc `Failed` → `Submitted`, mở lượt mới chỉ gồm các dòng chưa đạt (không còn dòng nào thì `MATERIAL_SAMPLE_NOTHING_TO_SUBMIT`) với 1 đến 10 tệp, chụp `ContractStartDate` và `PlannedSubmitDate` vào lượt, sao chép `NeedByDate` vào phiếu |
| `POST /{id}/result` (multipart) | `…manage` | `results[i].roundLineId`, `.result`, `.comment` cho đúng mọi dòng của lần trình đang chờ; `.materialCode` tùy chọn, chỉ cho dòng đạt chưa có mã. Kết quả lượt tính trên các dòng của lượt; trạng thái phiếu tính trên mọi dòng còn trên phiếu (`MaterialSampleApproval`): còn dòng chưa đạt thì `Failed`, rồi `PassedWithComments`, còn lại `Passed`. Bắt buộc ngày (từ ngày trình đến hôm nay) và một tệp xác nhận; ý kiến bắt buộc trừ dòng `Passed` |
| `POST /{id}/cancel` | `…manage` | Chỉ từ `Draft`, cần lý do |

Danh sách theo dự án nhận `page`, `search` (số MV, mã hoặc tên vật tư) và `status` (tên trạng thái).
Phản hồi là mảng `MaterialSampleSummaryResponse` (Implemented, #842). Máy chủ dùng
`MaterialSampleApproval` để tính `passedCount` chỉ cho các phiếu Không đạt trong kết quả.
Các trạng thái khác trả `passedCount: null`. Lấy dòng vật tư và lịch sử qua `GET /{id}`.
`X-Total-Count` đếm sau khi lọc trạng thái. `X-Status-Counts` đếm theo trạng thái sau khi tìm
và trước khi lọc trạng thái hoặc chia trang.
Danh sách liên dự án dùng `GET /api/construction/registers/materialSamples` với phạm vi dự án của người xem.
Phản hồi trả `statusCounts` và thông tin gọn về hãng, xuất xứ (của dòng đầu), số dòng, nơi nhận và hạn trả lời.
Trường `materialSample.passedCount` là số dòng đạt của phiếu Không đạt. Các trạng thái khác trả `null`.
`daysUntilReply` tính theo múi giờ hệ thống. Số âm là trễ, 0 là đến hạn hôm nay và `null` là không chờ trả lời.

`POST /` và `PATCH /{id}` nhận `lines[]`: `id` (chỉ khi sửa), `materialCode`, `name`, `specification`, `brand`, `origin`,
`supplier`, `usageLocation`, `note`, `plannedSubmitDate` (bắt buộc), `contractStartDate` (tùy chọn) và `boqLineIds`. Ngày theo dạng
`yyyy-MM-dd`, quá khứ hoặc tương lai đều được. Mã vật tư không bắt buộc khi trình. Cột ngày trong `material_sample_lines` và
`material_sample_round_lines` cho phép `null` để giữ ô trống của dữ liệu cũ. Migration `AddMaterialSampleLines` chuyển mỗi phiếu và
mỗi lần trình cũ thành dòng số 1, đối chiếu từng giá trị và liên kết BOQ rồi mới xóa cột cũ; `Down` từ chối khi có phiếu nhiều dòng, có mã, ghi chú hoặc số dòng khác 1. Chạy script SQL bằng `sqlcmd -b` để dừng ngay khi có lỗi.
Sao lưu cơ sở dữ liệu trước khi áp dụng.

Không có endpoint xóa. Mọi lệnh ghi cần `Idempotency-Key`; lệnh sửa, trình, ghi kết quả và hủy cần thêm `RowVersion`
(`CrmConcurrency`), một bản cũ trả 409. Ngày và enum nhận dạng chuỗi và dịch vụ tự phân tích, nên giá trị sai trả 400 với
`{ code, field, message }`, mã `MATERIAL_SAMPLE_*` (`FIELD_REQUIRED`, `FIELD_INVALID`, `DATE_INVALID`, `FILE_REQUIRED`,
`FILE_INVALID`, `FILE_LIMIT`, `RECIPIENT_INVALID`, `RESULT_INVALID`, `STATUS_INVALID`, `BOQ_LINE_INVALID`, `PROJECT_CLOSED`,
`NUMBER_CONFLICT`, `LINE_LOCKED`, `NOTHING_TO_SUBMIT`, `FILING_FAILED`); trình duyệt dịch theo `materialSamples.error.*`. Tệp lưu ở `/files/business-documents/material-samples`
(thuộc `PrivateFiles`); tệp đã lưu mà lưu cơ sở dữ liệu lỗi thì bị xóa.

Lệnh trình và ghi kết quả đưa tệp của lượt và tệp xác nhận vào `ProjectDocument` trong cùng giao dịch: module `Construction`, danh mục `ConstructionAcceptance`, slot `locked-pdf`, entity `MaterialSampleFile` hoặc `MaterialSampleRound`, đọc bằng `construction.material-samples.view` (`LockedRecordPdfs.ViewPermissions`). Tên `{mã PJ}_PH-06_{MV-nn}_L{lượt}_{thứ tự|XacNhan}_{tên gốc}`, tối đa 260 ký tự. Không tạo bù cho tệp cũ. Phản hồi của dòng vật tư có `passed`.

`LateDays` tính theo múi giờ ADMIN và chỉ cho phiếu `Submitted` quá `NeedByDate`. `MaterialSampleReminderService` chạy qua
`MaterialSampleReminderWorker` mỗi 15 phút: với mỗi lượt đang chờ ý kiến và quá hạn, gửi một thông báo InApp
`construction.materialSample.overdue` cho người lập, ghi `CrmDueReminder` (`Kind` `material-sample.overdue`, `EntityId` là
lượt, `DueDate` là ngày cần có ý kiến) nên mỗi lượt chỉ nhắc một lần. Người lập đã nghỉ hoặc mất quyền xem phiếu hay dự án thì
không nhắc; lỗi gửi chỉ ghi log.

Cảnh báo trên yêu cầu: `MaterialSampleWarnings.ForItemsAsync` nhận một lô (dự án, mã hàng) và chạy hai truy vấn. Mã hàng có phiếu
mà chưa phiếu nào đạt mọi dòng gắn với mã đó thì cảnh báo các dòng chưa đạt; phiếu `Draft` tính, phiếu `Cancelled` không tính, mã hàng chưa
có phiếu thì không. Kết quả nằm ở `MaterialRequestLineResponse.MaterialSampleWarnings` (danh sách, chi tiết và workspace của
yêu cầu vật tư) và `ConstructionResourceRequestResponse.MaterialSampleWarnings` (yêu cầu nguồn lực loại vật tư có dòng BOQ, ở mọi trạng thái, danh
sách và chi tiết). Cảnh báo không chặn gửi hay duyệt. Người chỉ có quyền xem yêu cầu vẫn thấy cảnh báo; liên kết tới phiếu chỉ hiện khi
có `construction.material-samples.view`.

Quyền `construction.material-samples.view` và `.manage` nằm trong `rbac-defaults.json`: CHT và QA/QC hiện trường có `manage`;
PM, QS công trường, quản lý thiết kế, KTS, kỹ sư MEP và kết cấu, Cung ứng và trưởng bộ phận Thiết kế, Thi công, Cung ứng có `view`;
BGĐ có `view` qua mẫu `**.view`; Kế toán, Kho và Pháp lý không có. Xóa dự án xóa các phiếu
(`operations.materialSamples` ở mức `Delete`) cùng tệp xác nhận và tệp từng vòng; tệp ngoài thư mục riêng hoặc dùng chung với dự án khác thì chặn (`material-sample-file`). Đồng bộ Google Drive là việc để sau.

**Tổ chức công trường và Kế hoạch an toàn (#958).** `GET /api/operational-projects/{projectId}/construction/site-organization` cần `operations.projects.view`. `GET /api/operational-projects/{projectId}/construction/safety-plan` cần `construction.hse.view`. Cả hai kiểm tra phạm vi dự án và đọc phiên bản có `PublishedAt` với `Version` cao nhất. Đường dẫn `/content` trên từng mục mở đúng tệp qua dịch vụ tài liệu. Khi thiếu tệp, API trả `canOpen: false`. `GET /api/operational-projects/safety-directory` trả dữ liệu danh sách tối thiểu cho người có quyền xem an toàn.

`GET /api/operational-projects/{projectId}/team` trả `phoneNumber` cho thành viên đang hoạt động khi người gọi mở được trang dự án. DTO ứng viên và nhánh đội hồ sơ thiết kế giữ số điện thoại ngoài dữ liệu trả về.

**Kế hoạch công việc (M-08, QT-05 bước 4, issue #518).** Tên trong code là `RollingPlan` và `RollingPlanLine`. Route
`/api/operational-projects/{projectId}/construction/rolling-plans` (và `/api/v1`), dịch vụ `IRollingPlanService`
(`RollingPlanService`, luật thuần ở `RollingPlanMath`), bảng `construction_rolling_plans` (duy nhất `(OperationalProjectId, WeekStart)`,
`BaselineId` là tiến độ CM đã công bố dùng lúc lập, `FrozenAt` và `ThresholdPercent` đặt một lần khi đóng, `RowVersion`) và
`construction_rolling_plan_lines` (duy nhất `(RollingPlanId, TaskId)`; chỉ tham chiếu `ConstructionTask`, không sao chép tên hay ngày; mỗi lần sau lần lưu đầu đổi % dự kiến hoặc nguyên nhân thì thêm một dòng vào `construction_rolling_plan_line_changes`: trường, giá trị cũ và mới, người đổi, giờ đổi;
`ActualPercentFrozen`, `LateCause` kèm `LateCauseByUserId` và `LateCauseAt`). Mọi lệnh cần quyền xem dự án (`IProjectAccessService`), không thì 404.

| Method/path | Permission | Mục đích |
|---|---|---|
| `GET /`, `GET /{id}` | `construction.rolling-plans.view` | Danh sách (kèm số dòng chậm) và chi tiết với `actualPercent`, `deviation`, `isLate`, `needsCause`, `isCancelledTask` |
| `GET /prefill?weekStart=` | `…manage` | `weekStart` không bắt buộc: bỏ trống thì máy chủ lấy Thứ Hai của tuần hiện tại. Dòng gợi ý (việc lá của baseline trong 14 ngày, cộng dòng tuần trước chưa xong), thành viên chọn được làm người phụ trách và các dòng chậm tuần trước còn thiếu nguyên nhân. Không ghi gì |
| `POST /` | `…manage` | Lập kế hoạch cho Thứ Hai của tuần hiện tại (múi giờ `SiteSettings.DisplayTimeZoneId`). Chỉ số duy nhất chặn lập trùng tuần: người sau nhận `409 ROLLING_PLAN_EXISTS` kèm `params.existingId`. Create bỏ qua `lateCause` |
| `PUT /{id}` | `…manage` | Cập nhật, thêm, bớt dòng theo `taskId` (giữ `id` dòng); chỉ khi kế hoạch còn mở. Cần `RowVersion`. Chỉ đổi được `lateCause` của dòng đang chậm, không thì `ROLLING_PLAN_CAUSE_NOT_ALLOWED`. Bỏ dòng đang chậm, hoặc dòng đã có lịch sử thay đổi, bị từ chối `ROLLING_PLAN_LINE_LOCKED` (400, `params.names`). Mỗi đổi % dự kiến hoặc nguyên nhân được ghi vào lịch sử dòng và trả trong `changes` |
| `PATCH /{id}/lines/{lineId}/late-cause` | `…manage` | Ghi nguyên nhân của dòng đang chậm, kể cả kế hoạch đã đóng, đến khi có kế hoạch của tuần sau |

Mọi lệnh ghi cần `Idempotency-Key`. Lỗi trả `{ code, field, message, params }`: 400 `ROLLING_PLAN_WEEK_INVALID`, `ROLLING_PLAN_NO_BASELINE`,
`ROLLING_PLAN_LINE_INVALID`, `ROLLING_PLAN_CAUSE_REQUIRED`, `CONSTRUCTION_ASSIGNEE_OUTSIDE_PROJECT` (người phụ trách phải là tài khoản
đang hoạt động xem được dự án, như giao việc thi công), `ROLLING_PLAN_LINE_LOCKED`, `CM_SCHEDULE_policyRequired` (chưa cấu hình ngưỡng chậm); 409 `ROLLING_PLAN_EXISTS`
(`params.existingId`), `ROLLING_PLAN_CLOSED`, `ROLLING_PLAN_CAUSE_NOT_ALLOWED` và token xung đột. Trình duyệt dịch theo `rollingPlans.error.*`
qua bảng `CODED_ERRORS`.

Độ lệch là `Actual - ExpectedWeek1Percent` (điểm phần trăm); dòng chậm khi độ lệch nhỏ hơn `-ngưỡng`. Ngưỡng là
`SiteSettings.CmScheduleDelayThresholdPercent`, đọc qua `CmScheduleService.ReadDelayThresholdAsync` (cùng nguồn với cảnh báo đỏ của tiến độ CM). Số
thực tế chỉ tính khi `ProgressReportedByUserId` là người quản lý công trường của baseline đã công bố, như `CaptureAsync`; không thì chưa có số liệu. Công việc
`Cancelled` không bao giờ chậm. Một kế hoạch đóng khi hết tuần: `FreezeDueAsync` ghi `ActualPercentFrozen`, `ThresholdPercent`, `FrozenAt` một lần. Nó chạy ở
`RollingPlanWorker` (thăm dò mỗi phút, tắt trong môi trường `IntegrationTests`) và ở đầu mọi lệnh đọc hoặc ghi của dự án; va chạm giữa hai nơi gọi được bắt
(`DbUpdateConcurrencyException`, số của bên chốt trước được giữ). shortcut: số chốt là số đọc lúc chạy việc chốt, không phải đúng 00:00 Thứ Hai, vì chưa có
lịch sử % thực tế theo ngày; khi NICON cần số chính xác theo giờ thì thêm lịch sử đó.

Quyền `construction.rolling-plans.view` và `.manage` nằm trong `rbac-defaults.json`: CHT và QA/QC hiện trường có `manage`; PM có `view`; trưởng bộ phận Thi công
nhận `view` qua mẫu `construction.*.view`, BGĐ qua `**.view`. ADMIN và SUPER_ADMIN theo cơ chế chung. Migration `20270101122000_SiteWorkPlan` cấp quyền xem cho QS công trường đang có và đổi nhãn mặc định cũ. `RbacSeeder` cấp mặc định khi khởi tạo vai trò QS và giữ nguyên quyết định thu quyền của ADMIN ở các lần khởi động sau. Công việc có trong `construction_rolling_plan_lines` không lưu trữ được
(`409 RECORD_SITE_ARCHIVE_BLOCKED`, kèm tuần của kế hoạch trong `params.records`). Xóa dự án: `DeletionImpactPlanner` báo nhóm `operations.rollingPlans` ở mức `Delete`
và `AggregateDeletionService` xóa kế hoạch cùng dự án. Giao diện là tab "Kế hoạch công việc" của `BchOperationsPortal` (`RollingPlanPanel`). Seed dev chưa có kế hoạch mẫu vì
chưa có seeder nào tạo tiến độ CM đã công bố.

**Nghiệm thu nội bộ hồ sơ QA/QC (M-09, issue #521).** `QaQcDossier.Status` là enum `QaQcDossierStatus` (lưu chuỗi):
`Draft`, `PendingSiteCheck`, `PendingCm`, `InternallyAccepted`, `PendingOwner`, `OwnerAccepted`. Mỗi bước ghi một dòng
`QaQcDossierReview` (bảng `qa_qc_dossier_reviews`: hành động, người, thời điểm, ngày mời hoặc ngày có kết quả, ý kiến,
`SignedDocumentId`); lịch sử không bị xóa khi hồ sơ quay về Nháp. Dịch vụ `IQaQcAcceptanceService` (`QaQcAcceptanceService`) chạy mỗi
bước trong một giao dịch Serializable với `RowVersion`. Route con của `/construction/qa-qc/dossiers/{id}`:
| Method/path | Permission | Mục đích |
|---|---|---|
| `POST /submit` | `construction.qa-qc.create` | Nháp tới `PendingSiteCheck`; hồ sơ do CHT lập tới `PendingCm` |
| `POST /site-check` | `construction.qa-qc.site-check` | CHT kiểm tra đạt (`approved`) hoặc trả lại (cần `reason`), về `Draft` |
| `POST /cm-decision` | `construction.qa-qc.cm-review` | Phòng CM duyệt tới `InternallyAccepted` hoặc trả lại kèm lý do |
| `POST /owner-invite` | `construction.qa-qc.site-check` | `invitedDate` (yyyy-MM-dd) tới `PendingOwner` |
| `POST /owner-result` | `construction.qa-qc.site-check` | `accepted`, `resultDate`, `comment`, `signedDocumentId`; đạt tới `OwnerAccepted`, không đạt về `Draft` |
CHT là `SiteManagerUserId` của `CmScheduleBaseline` Published mới nhất, đọc lúc làm và phải còn là thành viên dự án
(`QaQcAcceptanceService.SiteManagerOfAsync`); quyền `site-check` chỉ cho vào endpoint, server vẫn so với người này. Người lập và
người sửa gần nhất không kiểm tra hay duyệt hồ sơ. Ngày mời nằm giữa ngày `CmReviewedAt` và hôm nay, ngày kết quả giữa ngày mời và hôm nay
(múi giờ ADMIN). Bản scan phải là `ProjectDocument` còn hiệu lực của cùng dự án và được thêm vào bằng chứng hồ sơ, nên không xóa được tệp.
Lỗi nghiệp vụ trả `400 {code, field, message}` với mã `QAQC_*` (`NOT_IN_STEP`, `NO_SITE_MANAGER`, `NOT_SITE_MANAGER`, `SELF_REVIEW`,
`REASON_REQUIRED`, `NOT_PREPARER`, `DATE_INVALID`, `DATE_OUT_OF_RANGE`, `SIGNED_SCAN_REQUIRED`, `SIGNED_SCAN_INVALID`); trình duyệt dịch theo
`construction.qaQc.error.*`. Chờ tôi duyệt có hai nguồn `QaQcSiteCheck` và `QaQcCmReview`, không ủy quyền được. Chỉ xóa được hồ sơ `Draft`.
Migration `AddQaQcAcceptanceChain` đổi `CmApproved` thành `InternallyAccepted`, `PendingCmReview` thành `PendingCm`, `CmRejected` thành `Draft`
(lý do cũ chép vào lịch sử).

**Duyệt đợt QS (005 FR-024a).** Route `/api/operational-projects/{projectId}/construction/qs-batches/{id}`.
`POST /submit` nhận `rowVersion` và `approverUserIds` (người kiểm tra Phòng CM, rồi PM của dự án).
`POST /cm-decision` (quyền `construction.qs.cm-review`) chuyển tới `PendingQsPmApproval`; `POST /pm-decision`
(`construction.qs.approve`) chuyển tới `CmApproved`, trạng thái cuối. Cả hai nhận `approved`, `reason`, `rowVersion`; trả lại về `CmRejected`.
`POST /owner-dispatch` (`construction.qs.owner-dispatch`) ghi nhận gửi đợt đầu ra. Người lập, người kiểm tra và người duyệt phải khác nhau,
kể cả khi duyệt thay (nguồn ủy quyền `QsBatch`). Vai trò của hai bước lấy từ luồng `construction.qs` / `approve`,
đúng hai bước. Bước đã chọn và lịch sử lưu ở `ApprovalStepsJson` và `ApprovalHistoryJson` (migration `QsBatchPmApproval`).
Đợt `CmApproved` không có `ApprovalStepsJson` là duyệt theo luồng cũ; đợt `PendingCmReview` không có bước phải gửi lại.
Thông báo dùng mẫu `construction.qs-batch.changed`.

`POST /withdraw` và `POST /take-over` nhận `reason` (1 đến 2.000 ký tự) và `rowVersion`, dùng header
`Idempotency-Key` và trả về đợt đã cập nhật. Giao diện hiện nút theo `canWithdraw` và `canTakeOver`
của người đang đăng nhập. Cả hai thao tác cần quyền xem dự án và `construction.qs.view`.

- `POST /withdraw` cho người lập rút đợt chờ Phòng CM hoặc PM về `Draft`. Người có `construction.qs.manage`
  cũng rút được nếu người đã chọn chưa quyết định và không còn đủ điều kiện xử lý. Lịch sử ghi
  `QsWithdrawn`. Thông báo dùng mẫu `construction.qs-batch.withdrawn`.
- `POST /take-over` cho người có `construction.qs.create`, trừ PM dự án, nhận lại đợt nháp, bị trả hoặc
  cần gửi lại theo luồng cũ khi người lập mất quyền hoặc tài khoản ngừng hoạt động. `createdByUserId`
  chuyển sang người mới. Lịch sử ghi `QsTakenOver`. Thông báo dùng mẫu `construction.qs-batch.taken-over`.
- Máy chủ trả `QS_WITHDRAW_NOT_ALLOWED` khi không thể rút, `QS_TAKEOVER_NOT_ALLOWED` khi không thể nhận lại
  và `QS_NOTE_REQUIRED` khi lý do thiếu hoặc quá dài. Lưu trữ đợt đã gửi chủ đầu tư trả
  `RECORD_QS_BATCH_DISPATCHED`. Hãy lập đợt điều chỉnh hoặc đợt đảo.

**Phát sinh công trường (VO, PH-05 / M-10).** Route
`/api/operational-projects/{projectId}/construction/variation-orders` (và `/api/v1`), dịch vụ
`IVariationOrderService`:

| Method/path | Permission | Mục đích |
|---|---|---|
| `GET /`, `GET /{id}`, `GET /references` | `construction.variation-orders.view` | Danh sách, chi tiết; hợp đồng đầu ra đã ký, BOQ hiện hành (kèm khối lượng đã yêu cầu), hạn mức B |
| `POST /`, `PUT /{id}`, `POST /{id}/submit` | `…create` (CHT, QS) | Lập/sửa (chỉ người lập, Draft/Returned), gửi Phòng CM |
| `POST /{id}/cm-check` | `…cm-review` (PM = Phòng CM) | Đạt → `Checked`, chốt `RequiresBoardApproval = B null hoặc GrossAbsoluteAmount > B`; trả lại cần lý do ≥ 3 ký tự |
| `POST /{id}/decision` | `…approve` (PM, BGĐ); trong B chỉ `ProjectManagerUserId` của dự án hoặc người có `…approve-over-limit`; vượt B chỉ `…approve-over-limit` (BGĐ) | Duyệt hoặc trả lại; `/references` trả `ProjectManagerUserId` để UI ẩn nút |

Trạng thái `Draft → Submitted → Checked → Approved`, trả lại ở bước kiểm tra/duyệt về `Returned`.
Người lập không kiểm tra/duyệt; người kiểm tra không duyệt. Duyệt chạy trong một transaction:
khi `ChangesContractPrice` (QT-05 bước 10: chỉ VO đổi giá với chủ đầu tư có phụ lục) tạo `ContractAppendix`
`Submitted` (`ValueDelta = TotalAmount`, `VoNumber` kế tiếp của hợp đồng) để người duyệt hợp đồng
duyệt như mọi phụ lục, chỉ `Approved` mới cộng vào giá trị hiện tại; luôn tạo `ProjectBoqRevision` `Approved` mới (copy dòng của bản nguồn + delta, hạng mục mới vào sheet
`VO-nn`, `SourceContractAppendixId`, `UpstreamContractId`). Bản nguồn phải còn là BOQ hiện hành
(Approved mới nhất theo `ApprovedAt`, cùng quy tắc MR), nếu không thì từ chối. Hạn mức B ở
`SiteSettings.VariationOrderApprovalLimit` (`GET/PUT /api/site-settings/variation-order-limit`,
`system.settings.view/manage`, null chuyển mọi VO lên Ban giám đốc). Khi Phòng CM xác nhận,
`GrossAbsoluteAmount` cộng số lớn hơn giữa `|amount|` và `|boqAmount|` của từng dòng, đã làm tròn, trước VAT
(`specs/007-finance` FR-054). `boqAmount` là thành tiền dòng ở phiên bản BOQ mới (khối lượng mới nhân
`BudgetUnitPrice`) trừ `Amount` đang ghi; hạng mục mới thì bằng `amount`. `unitPrice` của dòng BOQ có sẵn chỉ được khác `BudgetUnitPrice` khi `changesContractPrice = true` hoặc
dòng chưa có đơn giá BOQ. Hạng mục mới và dòng chưa có đơn giá BOQ cần `unitPrice` lớn hơn 0 sau khi
làm tròn bốn số lẻ. `submit`, `cm-check` và `decision` (khi đạt) kiểm tra lại đơn giá đã lưu. Mã lỗi 400, kèm
`params.itemCode`: `VO_NEW_ITEM_PRICE_REQUIRED`, `VO_BOQ_PRICE_MISSING`, `VO_NEGATIVE_PRICE`, `VO_BOQ_PRICE_LOCKED`. Phản hồi VO
trả `grossAbsoluteAmount` và `totalAmount`. BOQ và phụ lục vẫn dùng các số có dấu.

**Xác nhận của chủ đầu tư trên VO (issue #743, `specs/007-finance` FR-038).** Chỉ cho VO `Approved` có
`ChangesContractPrice`; dịch vụ `IVariationOrderConfirmationService`.

| Method/path | Permission | Mục đích |
|---|---|---|
| `POST /{id}/client-confirmation` | `construction.variation-orders.create` | `multipart/form-data`: `file`, `confirmedOn` (không sau hôm nay theo giờ công ty), `rowVersion`; bắt buộc `Idempotency-Key`. Ghi lại lần nữa thay bản ghi cũ |
| `DELETE /{id}/client-confirmation` | `…create` | Body `{ reason, rowVersion }`, lý do ≥ 3 ký tự |
| `GET /{id}/client-confirmation/file` | `…view` | Tải bản đã ký |

Tệp là `ProjectDocument` trong thư mục hợp đồng (`02_HopDong`), không xóa được khi VO còn trỏ tới. VO trả thêm
`clientConfirmedOn`, `clientConfirmationFileName`, `clientConfirmedByName`. Mã lỗi `VO_CONFIRMATION_*`
(`NOT_ALLOWED`, `DATE_INVALID`, `FILE_REQUIRED`, `FILE_TOO_LARGE`, `FILE_TYPE`, `REASON_REQUIRED`,
`PROJECT_CLOSED`). Ghi, ghi lại và thu hồi đều vào audit log.

**Khối lượng chờ VO trên QS đầu ra (issue #743, `specs/005-construction` FR-025 đến FR-025b).** Áp cho đợt
`Upstream` (không phải đợt đảo) của hợp đồng có phạm vi thi công. `QsBoqAllowance` tính mức còn gửi theo mã
hạng mục: BOQ hợp đồng gốc (chốt ở VO đầu tiên được duyệt hoặc đợt đầu ra đầu tiên gửi Phòng CM) cộng VO đã
có xác nhận chủ đầu tư, cộng mọi delta âm của VO đã duyệt, trừ khối lượng gửi của các đợt đầu ra đang chờ hoặc đã
duyệt còn hiệu lực. Đợt thay thế đang chờ không trừ, vì đợt bị thay vẫn giữ khối lượng. Hợp đồng khác đã có
BOQ hợp đồng riêng Đã duyệt thì VO và đợt đầu ra của nó không tính vào đây. Khi lưu, server tách mỗi dòng thành `quantity` (tính tiền) và `pendingVoQuantity`;
`certifiedAmount` bằng tổng phần tính tiền, còn request gửi lên vẫn là khối lượng đo được. Gửi và duyệt kiểm
lại. Response có `boqCheckAvailable` (`false` khi không có BOQ hợp đồng có dòng, `null` khi quy tắc không áp
dụng). Mã lỗi: `QS_OVER_BOQ`, `QS_ALL_PENDING_VO`, `QS_UNIT_MISMATCH`. Tiến độ dự án chỉ tính `quantity`.

**Phiếu gia hạn tiến độ (PH-09 / M-08).** Route
`/api/operational-projects/{projectId}/construction/schedule-extensions` (và `/api/v1`), dịch vụ
`IScheduleExtensionService`, bảng `schedule_extension_requests`:

| Method/path | Permission | Mục đích |
|---|---|---|
| `GET /`, `GET /{id}`, `GET /references` | `construction.schedule-extensions.view` | Danh sách, chi tiết; công việc chọn được, PM nhận phiếu và PM đó đã có quyền duyệt chưa, ngày kết thúc hợp đồng |
| `GET /{id}/evidence/{documentId}` | `…view` | Tải một tệp chứng minh của đúng phiếu đó, kể cả người duyệt thay; tệp khác trả 404 |
| `POST /`, `PUT /{id}`, `POST /{id}/submit` | `…create` (CHT, KS hiện trường) | Lập, sửa (chỉ người lập, `Draft`/`Returned`), gửi PM |
| `POST /{id}/decision` | `…approve` và là `ProjectManagerUserId` đang hoạt động của dự án, hoặc người PM ủy quyền | Duyệt hoặc trả lại (lý do ≥ 3 ký tự); người lập không duyệt |

Body lập/sửa: `constructionTaskId`, `extraDays` (1 đến 365, ngày lịch), `cause` (`ClientChange`, `Weather`, `Design`, `Material`,
`Subcontractor`, `Other`), `explanation` (≥ 10 ký tự, không tính khoảng trắng hai đầu), `evidenceDocumentIds` (tối đa 20 `ProjectDocument` còn hiệu lực của dự án mà người lập đọc được; tài liệu ngoài quyền bị trả `400`).
Trạng thái `Draft → Submitted → Approved`, trả lại về `Returned`. Gửi ghi `ApproverUserId` = PM của dự án và bị chặn (400, nêu quyền
cần cấp) khi dự án không có PM đang hoạt động hoặc PM chưa có `…approve`. Phản hồi có `newEnd` (ngày kết thúc công việc cộng `extraDays`),
`contractEndDate` (ngày kết thúc muộn nhất của hợp đồng đầu vào đã ký) và `exceedsContractEnd` (chỉ cảnh báo, không chặn). Duyệt không đổi
`ConstructionTask` hay tiến độ CM. `POST …/schedule/baselines` nhận `scheduleExtensionRequestId` tùy chọn, lưu ở
`CmScheduleBaseline.ScheduleExtensionRequestId`; server chỉ nhận phiếu `Approved` của cùng dự án (mã lỗi `extensionRequestInvalid`), và
`GET …/schedule` trả `extensionRequests` (các phiếu đã duyệt) cho biểu mẫu. Chờ tôi duyệt có nguồn `ScheduleExtension`. Thông báo
trong ứng dụng dùng khóa `scheduleExtension.notice.*`; chưa có email cho nhóm này.
Phản hồi có `evidenceFiles` (mã và tên tệp). Gửi và duyệt kiểm lại công việc chưa hủy và tệp còn hiệu lực; trả lại thì không kiểm.
Tệp đang gắn vào phiếu không xóa hay thay được. Khi phiếu đang chờ, `approverUserId` là PM hiện tại của dự án.
Người duyệt thay không thuộc dự án mở trang từ hàng chờ: khung trang thi công lấy mã dự án từ
`GET /api/my-work/approvals` và không đọc chi tiết dự án.

**Cổng 6 của dự án: bàn giao và quyết toán (#529).** Route `/api/operational-projects/{projectId}/closure` (và `/api/v1`), dịch vụ `IProjectClosureService`,
bảng `project_closure_gates` (mỗi lần trình là một dòng, giữ lịch sử và bản chụp bằng chứng `EvidenceJson`; chỉ mục duy nhất có điều kiện cho một dòng `Pending` mỗi dự án và cổng),
cột `contracts.WarrantyMonths` (0 đến 120, chỉ hợp đồng đầu ra). Cổng 6 cũng đòi mọi hợp đồng đầu vào chưa `Cancelled` của dự án ở `Settled` hoặc `Liquidated` (mã `purchaseContractNotSettled`, #742). Theo quyết định ủy quyền 22/12/2026 (#742), cổng 6 đọc lại nhóm hồ sơ hoàn công và Punch qua `IHandoverRecordService.GetProjectReadinessAsync` (mã `asBuiltIncomplete` với `reference` dạng `4/6`, `punchOpen` với số lỗi) và chặn hồ sơ `ReturnedByClient` (`handoverReturned`). Cổng 6 trả duy nhất `gateSixNotApplicable` khi dự án chưa ghi nhận thi công, có ít nhất một hợp đồng đầu ra chưa `Cancelled` và mọi hợp đồng đầu ra chưa `Cancelled` đều thuộc `ContractTypes.WithoutConstructionScope`. Máy chủ ghi nhận đã thi công nếu có hồ sơ chuẩn bị ở trạng thái `InConstruction`, biên bản bàn giao chưa hủy, biên bản nghiệm thu đã duyệt hoặc nhật ký công trường đã xác nhận. `GET` trả điều kiện còn thiếu (`missing[]` gồm `code`, `reference`, `linkUrl`; trả cả khi đề nghị đang chờ, màn hình hiện danh sách và khóa nút duyệt), người trình được chưa, người quyết định được chưa, đề nghị đang chờ và lịch sử.
`GET approvers` liệt kê người giữ quyền duyệt trừ người trình và người lập dự án; mỗi người có `roleLabelKey`, `roleName`, `departmentId`, `departmentLabelKey` để màn hình chọn người hiện vai trò và phòng (cùng bốn trường có ở danh sách người duyệt của tiến độ tổng thể, của hồ sơ IFC và của Ủy quyền duyệt). `POST submit` nhận `approverUserId` và `note`. `POST {gateId}/decision` nhận `approve`, `note` (bắt buộc khi trả lại) và `rowVersion`;
người ủy quyền quyết định qua `[DelegableDecision(ProjectClosure)]`. Mã lỗi `CLOSURE_*`: `GATE_ALREADY_OPEN`, `CONDITIONS_NOT_MET`, `NO_APPROVER`, `APPROVER_INVALID`, `STATE_INVALID`, `NOT_APPROVER`, `REASON_REQUIRED`.
Quyền `operations.closure.submit` (mặc định PM) và `operations.closure.approve` (mặc định Ban giám đốc). Hạn bảo hành: ngày duyệt cộng số tháng lớn nhất của hợp đồng đầu ra có thi công, theo tháng lịch.
Đề nghị chờ hiện trong Chờ tôi duyệt (nguồn `ProjectClosure`) và trong Ủy quyền duyệt. `EvidenceJson` giữ bản chụp lúc trình ở cấp trên cùng (cổng 6: `readiness`, `handovers`, `contracts` cả hai chiều kèm `direction`, `SettlementValue`, và `paidRequestTotal` chỉ ở hợp đồng mua vào; cổng 7: `warrantyEndsOn`, `receivables`, `payables`, `contracts`, `payments`, `complaints`); khi duyệt, cùng giao dịch, server thêm đối tượng `approval` gồm bản chụp lúc đó và `checkedItems` (mã các điều kiện đã kiểm; dự án không áp dụng cổng 6 thì cổng 7 ghi `gateSixNotApplicable` thay cho `gateSixNotApproved` và `warrantyNotOver`). `PUT /contracts/{id}` trả `CONTRACT_SCOPE_LOCKED` khi một hợp đồng bán ra có thi công đã qua Nháp bị đổi sang loại không có thi công hoặc đổi chiều. Đề nghị bị trả lại không có `approval`; đề nghị duyệt trước #742 chỉ có bản chụp lúc trình. Xóa dự án xóa luôn đề nghị cổng (`operations.projectClosureGates` ở mức `Delete`) và email duyệt của cổng.

**Cổng 7: đóng dự án (#529).** Cổng 6 và 7 gửi email duyệt qua `ProjectClosureEmails` (kế thừa `ApprovalEmailNotifier`; mã `project-closure.approval-requested|approved|returned`, một mẫu cho cả hai cổng, biến `gateName`, `projectCode`, `projectName`, `detail`, `reason`): trình cổng gọi `EnsureReachableAsync` (`400 APPROVAL_EMAIL_MISSING` kèm `people` khi người duyệt thiếu email và mẫu yêu cầu đang bật), `ClosureApproverResponse` có thêm `email` để danh sách chọn ẩn người thiếu email, và `DecideAsync` nhận `actedByUserId` (người duyệt thay) để CC. Lỗi từ chối của cổng trả `403` cho `CLOSURE_NOT_APPROVER`, `409` cho `CLOSURE_STATE_INVALID` và `CLOSURE_GATE_ALREADY_OPEN`, còn lại `400`. Thân lỗi có `code`, `message` và `missing`: với `CLOSURE_CONDITIONS_NOT_MET`, `missing` liệt kê từng điều kiện chưa đạt (`code`, `reference`, `linkUrl`, cùng dạng với `GET`); lỗi khác trả mảng rỗng, trừ `APPROVAL_EMAIL_MISSING` không có `missing` (xem dưới). Dự án `Completed` chỉ xem: `OperationalProjectService.UpdateAsync` từ chối mọi trường với `PROJECT_CLOSED_READ_ONLY` (đổi mã đã bị chặn từ trước); mở lại qua `POST .../reopen`. Cùng route và bảng với cổng 6, chọn cổng bằng `GET ...?gate=ProjectClose` và trường `gate` (`HandoverSettlement` mặc định, hoặc `ProjectClose`) trong `POST submit`. `POST submit` của cổng 7 nhận thêm `lessonsLearned` (bắt buộc, 3 đến 4000 ký tự, lưu ở `project_closure_gates.LessonsLearned`); thiếu thì `CLOSURE_LESSONS_REQUIRED`. Điều kiện còn thiếu thêm các mã `gateSixNotApproved`, `warrantyNotOver`, `receivableOpen`, `payableOpen`, `paymentRequestOpen`, `complaintOpen`, `contractNotLiquidated` (mọi hợp đồng chưa hủy phải `Liquidated`, quyết định ủy quyền 22/12/2026; khi có mã này server bỏ dòng `completionContractsOpen` trùng ý); dự án không áp dụng cổng 6 bỏ qua `gateSixNotApproved` và `warrantyNotOver`; server kiểm cả `IOperationalProjectService.CompletionBlockersAsync`: khi lấy trạng thái, khi trình và khi duyệt, mỗi điều kiện hoàn thành còn mở hiện thành một mục thiếu có mã riêng (`completionContractsOpen`, `completionAssignmentsOpen`, `completionBoqNotApproved`, `completionMaterialRequestsOpen`, `completionWarehouseDraft`, `completionDesignScheduleOpen`, `completionConstructionTasksOpen`, `completionHandoverOpen`, `completionDesignProjectOpen`) kèm `linkUrl` đến màn hình xử lý. Khi duyệt mà còn thiếu, server trả `CLOSURE_CONDITIONS_NOT_MET`; `CLOSURE_COMPLETION_BLOCKED` chỉ trả khi chính `CompleteAsync` từ chối. Cả hai trường hợp đề nghị vẫn chờ. Duyệt cổng 7 gọi `CompleteAsync` trong cùng giao dịch: dự án sang `Completed`, ghi `CompletedAt` và `FinalProjectBoqRevisionId`. Cổng 7 chỉ coi là đã qua khi dự án đang `Completed`, nên dự án mở lại trình được lần nữa.
`PUT /api/operational-projects/{id}` với `status = Completed` trả `400` mã `PROJECT_COMPLETE_VIA_GATE_7`. `POST /api/operational-projects/{id}/reopen` cần quyền `operations.closure.approve` (trước đây `operations.projects.manage`) và thấy mọi dự án.
Nhắc hết bảo hành: `WarrantyReminderService` chạy trong `ContractMilestoneDueWorker` (5 phút một lần), gửi một thông báo `projectClosure.notice.warrantyEnding` cho PM và người sở hữu hợp đồng đầu ra có thi công khi cổng 6 đã duyệt, hạn bảo hành còn không quá `site_settings.WarrantyReminderDays` ngày và chưa nhắc (`WarrantyReminderSentAt`). Không có người nhận thì ghi cảnh báo vào log, chưa đánh dấu đã nhắc và thử lại ở lần chạy sau. `GET` và `PUT /api/site-settings/warranty-reminder` (`system.settings` xem và quản lý, body `{ days }`, 1 đến 365, mặc định 30, lỗi `WARRANTY_REMINDER_DAYS_INVALID`) chỉnh số ngày; màn hình ở Cài đặt, thẻ Hạn mức.
**Phiếu khiếu nại và bảo hành (PH-12 / Q-06).** Route `/api/complaints` (và `/api/v1`), dịch vụ `IProjectComplaintService`,
bảng `project_complaints`, `project_complaint_files`, `project_complaint_events`, `project_complaint_improvements`.
Không nằm dưới dự án vì người lập có thể ngoài đội dự án. Quyền (`operations.complaints.*`): `create` (mọi vai trò nghiệp vụ),
`view` (mọi vai trò giữ `operations.projects.view`; phiếu của dự án mà người đó ở trong đội, hoặc mọi phiếu nếu giữ `operations.projects.view.all`), `view.all` (BGĐ, Trưởng bộ phận Kinh doanh), `assign` (BGĐ), `handle` (PM).

| Method/path | Quyền | Mục đích |
|---|---|---|
| `GET /`, `GET /{id}`, `GET /references`, `GET /{id}/files/{fileId}` | đăng nhập; dịch vụ thu hẹp | Người lập thấy phiếu mình lập, người được giao thấy phiếu của mình, `view` thêm phiếu dự án mình xem được, `view.all` thấy tất cả. Phiếu ngoài phạm vi trả 404. `references` trả dự án cho người giữ `create` và danh sách người giữ `handle` cho người giữ `assign`; người không giữ quyền nào nhận danh sách rỗng |
| `POST /` | `create` | Lập phiếu (`operationalProjectId`, `kind`, `content` ≥ 10 ký tự, `receivedOn` không ở tương lai theo múi giờ hiển thị ADMIN cấu hình) |
| `POST /{id}/files` (`kind`: `Photo`, `CustomerConfirmation`) | đăng nhập; dịch vụ kiểm | Ảnh do người lập thêm khi phiếu còn Mới, tệp do người được giao (giữ `handle`) thêm khi chưa đóng; tối đa 20 tệp, PDF, Word, Excel, PNG, JPG ≤ 20 MB; tệp sai loại hoặc quá lớn trả `COMPLAINT_FILE_INVALID` |
| `POST /{id}/assign` | `assign` | Chọn một người giữ `handle`, khác người lập; không ai thỏa thì `COMPLAINT_NO_HANDLER` nêu quyền cần cấp |
| `GET /{id}/task-people` | `handle` và là người được giao | Thành viên đội dự án đang hoạt động và chính người xử lý, để chọn người làm phương án sửa |
| `POST /{id}/resolution`, `POST /{id}/close`, `PUT /{id}/improvement` | `handle` và là người được giao (công việc cải tiến: chủ việc) | Ghi `WrittenReply` hoặc `FixPlan` (ghi chú ≤ 2000 ký tự); `FixPlan` cần `taskAssigneeUserId` (người trong `task-people`) và `taskDueOn` không trước ngày nhận, lỗi `COMPLAINT_FIX_TASK_MISSING`, `COMPLAINT_FIX_TASK_PERSON_INVALID`, `COMPLAINT_FIX_TASK_DUE_INVALID`; đóng cần tệp hoặc ghi chú kèm ngày, `isJustified`, và `improvementDueOn` khi khiếu nại hợp lý (`COMPLAINT_IMPROVEMENT_DUE_INVALID`); ghi công việc cải tiến (`cause`, `prevention`, `dueOn` không trước ngày nhận, `effectivenessNote`; `done` cần ba mục chữ, lỗi `COMPLAINT_IMPROVEMENT_INCOMPLETE`) |
| `POST /{id}/reopen` | đăng nhập; người được giao giữ `handle`, người được ủy quyền, hoặc người giữ `assign` | Mở lại kèm lý do; người giữ `assign` mở lại được khi người xử lý đã rời hoặc mất quyền, rồi giao lại |

**Hạn xử lý, nhắc quá hạn và ủy quyền (#748).** `SiteSettings.ComplaintHandlingDays` và `WarrantyHandlingDays` (ngày lịch; 0 là không đặt hạn; `ComplaintBackfill` đặt 5 cho cả hai một lần khi cả hai đang là 0, đánh dấu ở cột `ComplaintDaysBackfilledAt`), đọc và ghi ở `GET/PUT /api/site-settings/complaint-handling-days/{Complaint|Warranty}` (`system.settings.view/manage`, body `{ days }`, trả `{ days, min, max }`, lỗi `COMPLAINT_HANDLING_DAYS_INVALID`). `project_complaints.DueOn` đặt khi lập (`ReceivedOn` + N) và khi mở lại (hôm nay + N); mỗi dòng `project_complaint_events` lưu `DueOn` hiện hành. Response phiếu có `dueOn`, `isOverdue`, `onBehalfOfName` và `lateEntryDays` (số ngày lập sau ngày nhận, tính theo múi giờ hiển thị lúc lập, lưu ở `project_complaints.LateEntryDays`; `ComplaintBackfill` tính một lần cho phiếu cũ); sự kiện có `dueOn`. `ComplaintOverdueReminderService` chạy cùng `ContractMilestoneDueWorker` (5 phút), gửi thông báo `complaint.notice.overdue` và đặt `OverdueReminderSentAt` trong một lần lưu; `RowVersion` chặn hai tiến trình gửi trùng, và người đang mở phiếu đúng lúc đó nhận 409 rồi tải lại. Mở lại xóa dấu này.

Người được ủy quyền (nguồn `Complaint`, đang hiệu lực, cả hai giữ `handle`) thấy phiếu đang giao cho người ủy quyền và được gọi `resolution`, `close`, `files`, `reopen`, `task-people` như người xử lý; `assign` và `improvement` thì không. Người lập phiếu làm thay trên phiếu của mình trả `COMPLAINT_DELEGATE_IS_AUTHOR`; phiếu trả về khi đó có `ownTicketHandlerName` để giao diện giải thích. Mỗi thao tác thay ghi `approval_delegation_uses` cùng lần lưu; người xác nhận việc sửa và chủ công việc cải tiến vẫn là người được giao. Lịch sử đọc qua `GET /api/approval-delegations/uses?source=Complaint`, chỉ cho người xem được phiếu (người lập, người được giao, người làm thay, người thấy Dự án hoặc có `view.all`) và hai người của ủy quyền.

Trạng thái `New → Assigned → InProgress → Closed`; mở lại về `Assigned` và xóa cách xử lý, xác nhận và kết luận của lần trước (nội dung các ghi chú đó nằm lại trong `project_complaint_events`); tệp xác nhận tải lên trước lần mở lại không tính khi đóng lại. Câu lỗi hiển thị lấy từ khóa `complaints.error.*` theo mã `COMPLAINT_*`. Mã lỗi ổn định (`COMPLAINT_*`) nằm trong `ProjectComplaintService`; ghi đồng thời dùng `RowVersion` (409). Đóng phiếu `Complaint` kết luận hợp lý tạo một `ProjectComplaintImprovement` (chủ việc là người được giao xử lý phiếu, kể cả khi người được ủy quyền đóng thay; chỉ một bản ghi; đóng lại sau khi giao người khác thì chủ việc chưa xong đổi sang người được giao mới). Thông báo dùng khóa `complaint.notice.created` (người giữ `assign`) và `complaint.notice.assigned` (người được giao). Xóa dự án xóa luôn phiếu cùng tệp của phiếu (`operations.projectComplaints` ở mức `Delete`); công việc ở nhóm khác sinh từ phiếu chỉ mất liên kết `SourceComplaintId`. Phương án sửa và công việc cải tiến là hàng `department_work_tasks` (`SourceComplaintId`, `SourceComplaintStep` = `FixPlan` hoặc `Improvement`) của nhóm công việc "Xử lý khiếu nại và bảo hành" mỗi dự án, do `IComplaintWorkTaskService` tạo trong cùng giao dịch với phiếu; response phiếu có `tasks` (bước, việc, nhóm, người làm, hạn, trạng thái). Người xử lý chưa có nhóm phòng ban thì `COMPLAINT_TASK_NO_GROUP`. Tệp lưu ở vùng `Complaints` của `IBusinessDocumentStorageService` và đồng thời vào `project_documents` (`SourceModule = Complaint`, `Category = Handover`, khe `files`), nên hàng đợi Drive đồng bộ lên `08_BanGiao_BaoHanh`; lỗi Drive hiện ở tài liệu dự án và thử lại được. Thông báo thêm `complaint.notice.task` cho người nhận việc.

Hạn mức A cho yêu cầu vật tư ở `SiteSettings.ProcurementApprovalLimit` (`GET/PUT /api/site-settings/procurement-limit`,
`system.settings.view/manage`, lỗi `PROCUREMENT_LIMIT_INVALID`). Khi trình,
`SubmitMaterialRequestAsync` ghi số tiền, hạn mức và nhánh duyệt. Số tiền là tổng
`RequestedQuantity × ProjectBoqLine.BudgetUnitPrice` của phần gửi, làm tròn bốn số lẻ.
`RequiresBoardApproval` bật khi chưa có hạn mức hoặc số tiền vượt hạn mức. `ProjectRecordDecisionBlockOf(..., boardOnly, ...)` trả
`BoardOnly` cho người không thuộc BGĐ; danh sách Chờ tôi duyệt và `canDecide` dùng cùng cờ. Response có `requestedAmount`,
`approvalLimit`, `requiresBoardApproval`. Khi trình, ngoài Cung ứng được giao, template `procurement.material-request.submitted`
còn gửi người duyệt: PM của dự án, hoặc mọi người dùng `BGD` đang hoạt động khi `RequiresBoardApproval`.
Mã quá hạn mức của cài đặt (`PROCUREMENT_LIMIT_INVALID`, `MY_WORK_DUE_SOON_DAYS_INVALID`,
`WORK_TASK_OVERDUE_INTERVAL_INVALID`) do `SiteSettingsService` kiểm tra và ném `SiteSettingsValidationException`.

**Báo trước khi yêu cầu nguồn lực (FR-052).** `SiteSettings.ResourceRequestLeadDays` nhận số nguyên từ 7 đến 90, mặc định 7. `GET/PUT /api/site-settings/resource-request-lead` trả `days`, `min`, `max` và cần `system.settings.view/manage`. PUT ngoài khoảng trả 400 `RESOURCE_REQUEST_LEAD_DAYS_INVALID` với `params.min` và `params.max`. Hai đường trình (`.../material-requests/{id}/submit`, `.../construction/resource-requests/{id}/submit`) nhận `reason`. Ngày cần cách hôm nay (múi giờ hệ thống) ít hơn số ngày cài đặt mà `reason` ngắn hơn 3 ký tự thì trả 400 `RESOURCE_REQUEST_LATE_REASON_REQUIRED` với `params.days`, `params.required`, trước khi tách phần vượt BOQ. Lịch sử duyệt thêm mục `LateNotice` (`reason`, `daysLeft`, `requiredDays`); phiếu vật tư sinh từ đề xuất BCH giữ mục này. `approvalHistory` có cả ở danh sách yêu cầu vật tư.

**Hạn mức duyệt A và B: tóm tắt.**

- Cài đặt nằm ở `SiteSettings`, kiểu `decimal?`, đơn vị VND trước VAT. `null` nghĩa là chưa cấu hình.
- Hạn mức A: `ProcurementApprovalLimit`, `GET/PUT /api/site-settings/procurement-limit`. Hạn mức B: `VariationOrderApprovalLimit`, `GET/PUT /api/site-settings/variation-order-limit`. Cả hai cần `system.settings.view/manage`.
- Nơi dùng A:
  - Chọn nhà cung cấp. `RfqService` lưu hạn mức cùng phương án lúc trình. `null` hoặc vượt A thì Ban giám đốc duyệt sau bước kiểm tra của Trưởng bộ phận Cung ứng.
  - Yêu cầu vật tư và đề xuất nguồn lực lưu `SubmittedAmount`, `ApprovalLimit` và `RequiresBoardApproval` lúc trình. Yêu cầu vật tư sinh từ đề xuất đã qua kiểm tra hiện trường giữ nhánh và người duyệt đã chọn.
  - Hợp đồng mua vào: `ContractReviewService.WorkflowStepsAsync` đổi giá trị sang VND bằng `UsdVndRate`. Hạn mức trống hoặc giá trị vượt A dùng `purchase-over-limit`. Giá trị bằng hoặc dưới A dùng `purchase-within-limit`.
- B dùng ở VO công trường: `VariationOrderService` cho người có `construction.variation-orders.approve-over-limit` duyệt mọi VO. PM của dự án chỉ duyệt VO trong B. `null` thì mọi VO lên người có quyền vượt hạn mức.
- Người lập không tự duyệt; với VO, người kiểm tra cũng không duyệt. `ApprovalDecisionRules` giữ các quy tắc này.
- `ApprovalDecisionRules.RequiresBoardApproval` dùng chung phép so cho A và B. Nhánh đã lưu giữ nguyên khi ADMIN đổi hạn mức. Lần trình lại hợp lệ đọc hạn mức hiện hành.

Khi nâng cấp hạn mức A (#867), cột `construction_resource_requests.RequiresBoardApproval` cần
kiểu `bit NOT NULL` với mặc định `0`. Sau khi thêm cột, điền nhánh của hồ sơ lịch sử bằng SQL sau.

```sql
UPDATE [construction_resource_requests]
SET [RequiresBoardApproval] = 1
WHERE [SubmittedAmount] IS NOT NULL
  AND [ApprovalLimit] IS NOT NULL
  AND [SubmittedAmount] > [ApprovalLimit];
```

Đồng bộ mặc định đã đổi trong `translations` cho vi, en, zh và ja. Với mỗi cặp `Key` và
`LanguageCode`, chỉ cập nhật `Value` và `UpdatedAt` nếu `Value` còn khớp chính xác với câu mặc
định cũ, theo cách của `SyncDriftedTranslationLabels`. Các khóa cần cập nhật gồm
`contracts.review.noCandidates`, `contracts.review.error.stepUnchosen`, `procurement.limit.hint`,
`procurement.request.noApprover` và `procurement.error.resourceCandidateRequired`.
Các khóa mới, gồm cảnh báo hủy dự án, do `TranslationSeeder` thêm.

Cam kết BOQ theo hạng mục (`BoqLineage`): MR/yêu cầu vật tư BCH tính theo (dự án, `ItemCode`)
qua mọi revision, nên bản BOQ mới từ VO không "xoá" khối lượng đã yêu cầu trên bản cũ. Áp dụng
cho kiểm tra hạn mức MR của Cung ứng và BCH, và cho giảm khối lượng trong VO.

**Tiến độ CM và so sánh với thực tế (Partial).** Route
`/api/operational-projects/{projectId}/construction/schedule`:

| Method/path | Permission | Mục đích |
|---|---|---|
| `GET /` | `construction.tasks.view` | Revision CRM, task, phiên bản CM, snapshot, số liệu thực tế, thành viên BCH hợp lệ |
| `POST /baselines` | `construction.cm-preparation.manage` | Tạo bản nháp đánh số, giới hạn bởi revision CRM đã ban hành |
| `GET /baselines/{id}/email-preview`, `POST /baselines/{id}/submit` | như trên | Preview rồi trình PM duyệt độc lập |
| `POST /baselines/{id}/decision` | `construction.cm-preparation.view` | PM được giao (hoặc người được ủy quyền) duyệt/từ chối; người lập và người gửi không được duyệt |
| `POST /tasks/{taskId}/actual` | `construction.tasks.view` | Chỉ huy trưởng được giao cập nhật tiến độ thực tế |
| `POST /snapshots` | `construction.tasks.view` | Chụp tiến độ; báo cáo BCH thiếu thì không tạo |
| `GET /baselines/{baselineId}/report?period=day|month|year&throughDate=...` | `construction.tasks.view` | Đường cong CRM/CM và snapshot cuối kỳ |
| `POST /snapshots/{id}/recovery` | `construction.tasks.view` | Giải trình và kế hoạch khắc phục khi chậm quá ngưỡng |
| `POST /snapshots/{id}/review` | `construction.cm-preparation.manage` | CM rà soát kế hoạch khắc phục |

Quy tắc S-Curve (NICON uỷ quyền cho chủ sản phẩm ngày 09/11/2026; đây là quyết định được
uỷ quyền, không phải phê duyệt trực tiếp mới của NICON):

- CM gán tỷ trọng 0–100 cho các hạng mục WBS lá, tổng 100%, ghi cơ sở (phạm vi/khối
  lượng/độ phức tạp; không bắt buộc BOQ); PM duyệt độc lập. Dòng tổng hợp và milestone
  có tỷ trọng 0.
- Baseline mới đóng băng lịch làm việc (mặc định Thứ Hai–Thứ Bảy, nghỉ Chủ nhật, kèm
  ngày nghỉ riêng); baseline cũ dùng đủ 7 ngày. Kế hoạch tăng theo ngày làm việc.
- Thực tế lấy từ `ConstructionTask.ProgressPercent` do BCH báo, lưu người và thời điểm
  báo. Khi đã có baseline CM ban hành, chỉ chỉ huy trưởng được giao, tài khoản đang hoạt
  động và còn là thành viên dự án mới được báo.
- Worker mỗi phút chụp snapshot khi dữ liệu đủ, bỏ trùng trong ngày. Thiếu báo cáo là
  không có dữ liệu (null), không phải 0%, không nội suy. Tháng/năm dùng giá trị cuối kỳ.
- Baseline đã ban hành bất biến; thay đổi tạo phiên bản mới, PM duyệt lại.
- Chậm = kế hoạch − thực tế (điểm phần trăm, chủ sản phẩm xác nhận 24/10/2026). Chỉ khi
  vượt **hơn** 5 điểm (5 điểm thì không) mới tạo một cảnh báo đỏ cho mỗi baseline/ngày
  và buộc chỉ huy trưởng giải trình, lập kế hoạch khắc phục kèm hạn.
- Tổng hợp S-Curve toàn danh mục dự án chưa thuộc phạm vi.

**Liên kết bản vẽ cho task thi công.** `GET /api/construction-tasks/{id}/drawings`
(`construction.tasks.view` + quyền dự án) trả `version`, `linked`, `available`: chỉ Shop
Drawing cùng dự án đã `Released` trong packet IFC đã phát hành. `PUT` cùng route
(`construction.tasks.manage`) nhận `{ "version": "<GUID>", "ifcReleaseItemIds": [...] }`
(bắt buộc, có thể rỗng, tối đa 200 ID dương không trùng); ID sai trả `400`, version cũ
trả `409`, gửi lại đúng tập đã lưu trả `200`. `GET .../drawings/{itemId}/content` chỉ phục
vụ bản vẽ đã link và phát hành. Gỡ link không xoá bản vẽ hay file. Số R hiển thị là
metadata revision cuối cùng trước ngày phát hành IFC (R0 nếu không có). Migration
`AddConstructionTaskDrawingLinks`. Test SQL `ConstructionDrawingConcurrencyTests`:

```bash
dotnet test nihomebackend.integration.tests/nihomebackend.integration.tests.csproj --filter FullyQualifiedName~ConstructionDrawingConcurrencyTests
```

**Đổi phiên bản khi đang thi công (005 FR-004a đến FR-004c)**

Các đường dẫn dưới đây nối vào `/api/operational-projects/{projectId}/construction/preparation-changes`.
Quyền trong bảng có tiền tố `construction.cm-preparation.`. Mọi lệnh ghi cần `Idempotency-Key`.

| Phương thức và đường dẫn | Quyền | Dữ liệu |
| --- | --- | --- |
| `GET /` | `view` | Đề nghị mới nhất trước, gồm `baseVersion`, `diff[]` (trường, giá trị trước và sau), VO, người gửi, PM, quyết định và `rowVersion` |
| `GET /options` | `manage` | `approver` và `variationOrders[]` đã duyệt của dự án, mới nhất trước |
| `POST /email-preview` | `manage` | Nhận `{ preparation, reason, variationOrderId }`, trả email và `previewToken` |
| `POST /` | `manage` | Gửi lại cùng nội dung kèm `previewToken`, tạo một đề nghị `PendingApproval` |
| `POST /{id}/decision` | `view` | PM đang hoạt động hoặc người được ủy quyền gửi `{ rowVersion, approve, note }`. Từ chối cần lý do, ghi chú tối đa 2,000 ký tự |
| `POST /{id}/withdraw` | `manage` | Gửi `{ rowVersion }` để rút đề nghị đang chờ |

`preparation` có cấu trúc của `PUT .../construction/preparation` và phải có `rowVersion` của bản đang thi công.
Người lập cũng là người gửi vì hệ thống tạo đề nghị ngay khi gửi. Người này không thể duyệt thay PM.
`reason` dài 3 đến 500 ký tự sau khi cắt khoảng trắng. Máy chủ kiểm tra tài liệu, PM và VO khi xem trước,
khi gửi và khi duyệt. `409 CM_PREPARATION_CHANGE_EXISTS` báo đã có đề nghị chờ duyệt.
`409 CM_PREPARATION_CHANGE_STALE` yêu cầu tải lại bản hiện hành. Chỉ khi duyệt, giao dịch
`Serializable` mới chuyển bản cũ sang `Superseded` và tạo bản kế tiếp `InConstruction` trỏ về bản cũ.
Bản mới giữ người và thời điểm khởi công, thông tin công bố, các dấu đủ điều kiện và bản chụp ban đầu.
Không chạy lại bước kiểm tra khởi công. Từ chối hoặc rút chỉ cập nhật đề nghị.

Thay tham chiếu hoặc tệp WBS hay ngân sách cần `variationOrderId`. Lỗi `400 CM_PREPARATION_CHANGE_VO_REQUIRED`
hoặc `CM_PREPARATION_CHANGE_VO_INVALID` trả các trường liên quan trong `values.changedFields`.
Tiến độ CM cũng nhận `variationOrderId` khi tạo bản nháp. Máy chủ so công việc lá theo mã nội bộ
với bản công bố gần nhất khi tạo, gửi và duyệt. Lỗi `CM_SCHEDULE_variationOrderRequired` trả
`values.addedTasks` và `values.removedTasks`. VO không hợp lệ trả `CM_SCHEDULE_variationOrderInvalid`.
Hai màn hình dùng chung `BaselineVariationOrder` để lấy ngày xác nhận của chủ đầu tư,
cảnh báo thiếu xác nhận khi đổi giá và các bản đã dùng VO (`scheduleVersions`, `preparationVersions`).

Nguồn chờ duyệt và ủy quyền là `CmPreparationChange`. Mẫu email `cm-preparation.approval-requested`,
`cm-preparation.approved`, `cm-preparation.rejected` và `cm-preparation.withdrawn` dùng
`recipientName`, `senderName`, `projectCode`, `projectName`, `version`, `changeReason` và `link`.
Mẫu từ chối có thêm `reason`.

**Chuẩn bị CM, yêu cầu nguồn lực, QA/QC, QS.** Route
`/api/operational-projects/{projectId}/construction` có phiên bản chuẩn bị/readiness của
CM, yêu cầu nguồn lực có loại, template và hồ sơ QA/QC, QS batch có hướng rõ ràng.

- Readiness kiểm hợp đồng Upstream thi công đã ký, IFC đã phát hành, giấy phép (xem dưới),
  tham chiếu chuẩn bị, Budget Baseline đã khoá, BB-03 (`QualityPlanDocumentId`) và
  BB-04 (`SiteHandoverDocumentId`) luôn bắt buộc, cùng các cờ biện pháp thi công, kế hoạch
  HSE; lưu snapshot bằng chứng và người đánh giá. `SiteHandoverRequired` giữ để tương thích,
  server luôn ghi `true`. BB-03 nằm ở `QualityPlanDocumentId` (`long?`, `Range(1, long.MaxValue)` ở request, tài liệu dự án còn hiệu lực);
  `MissingConditions` có thể thêm "quality plan evidence".
- Giấy phép chỉ chặn khởi công theo mục 12.5. Mỗi giấy phép cần kiểm tra phải còn hiệu
  lực hoặc đã được duyệt miễn. Server tính hạn theo múi giờ hệ thống.
  `GET .../construction/preparation` và bước đánh giá trả `blockingPermits[]` với
  `id`, `permitTypeCode`, `status`, `expiresAt`, `reason` (`NotIssued` hoặc `Expired`) và
  `exemptionPending`. Server chỉ trả ngày hết hạn đã qua. Dự án đã `InConstruction` trả
  danh sách rỗng. `POST .../readiness/start` kiểm tra lại và trả `400` nếu chưa đủ điều kiện
  (`CONSTRUCTION_START_BLOCKED`, `params.count`) hoặc chưa đánh giá (`CONSTRUCTION_READINESS_NOT_EVALUATED`).
  Bản chụp lúc khởi công lưu từng giấy phép và cờ bắt buộc. Trường `exemptions` lưu
  lý do, người gửi, người duyệt và thời điểm của từng yêu cầu miễn đã duyệt.
- `POST /api/site-diaries` từ chối nhật ký đầu tiên của Dự án khi bản chuẩn bị mới nhất
  của dự án vận hành chưa có BB-04 còn hiệu lực (`400`, mã `SITE_DIARY_HANDOVER_REQUIRED`).
  Dự án đã có nhật ký đang dùng thì không bị chặn.
- Duyệt vật tư dùng lại `IProcurementService` trong cùng transaction để tạo và trình MR;
  thiết bị/nhân công dừng ở trạng thái sẵn sàng chuyển Cung ứng.
- Hồ sơ QA/QC cần template đa ngôn ngữ đã publish, packet IFC đã phát hành cùng dự án,
  checklist hợp lệ và Project Document đang hoạt động cùng dự án; mỗi tài liệu giữ phân
  loại rõ ràng. QS kiểm hướng hợp đồng, ngày, tổng dòng, tham chiếu mốc/phụ lục/BOQ duyệt
  và chuỗi thay thế/hoàn. Bản đã trình bất biến, chỉ sửa qua vòng review/điều chỉnh.
  Tạo hồ sơ, hoặc đổi mẫu khi sửa, chỉ nhận phiên bản đã publish mới nhất của mã; hồ sơ
  đang giữ phiên bản cũ vẫn lưu được.
- Mẫu QA/QC (`qa-qc/templates`, quyền `construction.qa-qc.template-manage`): `POST` tạo mẫu hoặc phiên bản mới cùng mã (phiên bản = `MAX(Version)+1`), `POST .../{id}/publish`, `GET .../{id}/deletion-impact` và `DELETE .../{id}` (khóa idempotency, thân `ConfirmDeletionRequest`). Chỉ xóa được phiên bản chưa phát hành; phiên bản đã phát hành bị chặn (`canDelete=false`, `400`). Kế hoạch xóa đổi giữa hai lần gọi trả `409`.
- Mẫu nghiệm thu bắt buộc (005 FR-024), dưới `.../construction/qa-qc/required-templates`: `GET` (quyền `construction.qa-qc.view`); `POST` thân `{ "templateIds": [1] }` (`construction.qa-qc.plan`) trả cả danh sách; `POST .../{id}/remove` và `.../{id}/not-applicable` (`plan`); `POST .../{id}/approve` và `.../{id}/require` (`plan-approve`). Mọi `POST` cần `Idempotency-Key`; thao tác trên một dòng gửi `rowVersion` (và `reason` cho `not-applicable`). Mã lỗi: `REQUIRED_TEMPLATE_NOT_PUBLISHED`, `_LISTED`, `_APPROVED`, `_REASON`, `_STATE`, `_LOCKED` (đã bàn giao hoặc đã trình cổng 6, 7: thêm, duyệt, ghi không áp dụng, yêu cầu lại đều bị từ chối). `readiness` của biên bản bàn giao thêm `hasRequiredTemplateList` và `missingRequiredTemplates[]`; chuyển sang Sẵn sàng bàn giao hoặc hoàn tất khi còn thiếu trả `400` với `HANDOVER_REQUIRED_TEMPLATES_MISSING`. `readiness/start` duyệt các dòng đang chờ.
- `QaQcTemplateSeeder` nạp `Data/Seeds/qaqc/iso-templates.json` ở mọi môi trường (gọi từ
  `DbSeeder` sau `KpiCatalogSeeder`): 19 mẫu BB-07 mã `BB07-I010-01` đến `19`, phiên bản 1, đã
  phát hành. Chỉ thêm mẫu khi chưa có dòng nào cùng mã ở bất kỳ phiên bản nào, nên khởi động lại
  không nhân đôi và không đổi mẫu hay phiên bản Phòng CM đã tạo (phiên bản mới là `MAX(Version)+1`
  theo mã). Hạng mục chép từ biểu mẫu TC-M28, không có `acceptanceCriteria`; `SchemaJson` ghi
  `sourceForm`. JSON do script một lần đổi font VNI sang Unicode; sửa nội dung seed thì không
  cập nhật mẫu đã nạp.
- Tài liệu là bằng chứng QA/QC hoặc QS (kể cả nháp) không xoá được; tạo/sửa hồ sơ ghim
  row version của tài liệu nên lệnh xoá chạy đua sẽ lỗi concurrency.
- Người tạo MR, hồ sơ QA/QC, QS batch, HSE hoặc VO không được tự duyệt. Với HSE, cả người
  tạo và người báo cáo đều không được xác nhận/từ chối: trả `400`
  `HSE_INDEPENDENT_REVIEW_REQUIRED` kèm `operation`, `projectId`, `violationId`.

**Luồng vi phạm HSE (FR-024a, #883).** Gốc route
`/api/operational-projects/{projectId}/hse-violations`.

- `POST /{id}/reopen` (`construction.hse.confirm`, `Idempotency-Key`, `{ reason, rowVersion }`): chỉ
  khi Đã khắc phục. Hồ sơ về Đã xác nhận, giữ `confirmedBy/At`, xóa ghi chú khắc phục, tăng
  `remediationRound`, gửi thông báo `construction.hse.remediation-rejected`.
- `POST /{id}/evidence` (`manage`, multipart `file`, `round`): Nháp nhận ảnh vi phạm, Đã xác nhận
  nhận chứng minh khắc phục; `round` phải bằng `remediationRound`. Gửi lại cùng tệp không tạo thêm.
  `GET /{id}/evidence/{documentId}/content` (`view`). Không có route xóa. Luật tệp dùng chung với
  Punch (`SiteEvidenceFiles`).
- `POST /{id}/close` cần người khắc phục, ghi chú và một tệp `Remediation` của lần hiện tại; không
  có tệp thì cần `noEvidenceReason` (3 đến 500 ký tự), lưu làm lý do của dòng lịch sử.
- Người không được đóng (`closeExcludedUserIds`): người lập, người gửi, người khắc phục hiện tại,
  người ghi và người khắc phục của lần "đã khắc phục" gần nhất.
- Mã lỗi: `HSE_EVIDENCE_INVALID`, `HSE_EVIDENCE_STATUS`, `HSE_EVIDENCE_ROUND_CHANGED`,
  `HSE_REMEDIATION_INCOMPLETE`, `HSE_CLOSE_EVIDENCE_REQUIRED`, `HSE_REOPEN_STATUS`,
  `HSE_EVIDENCE_MISSING`.
- Vi phạm có tệp không xóa vĩnh viễn được; xóa dự án xóa cả liên kết tệp.
- Migration `HseEvidenceAndReopen` thêm bảng `hse_violation_evidence`, cột `RemediationRound` và
  chuyển quyền mặc định một lần (PM mất `confirm`, `close`). Quyền `construction.hse.*` chỉ được
  seed một lần nên quyền ADMIN đã gỡ không quay lại.

**Tiền phạt thầu phụ (FR-024a, #895).** Gốc API là
`/api/operational-projects/{projectId}/hse-violations/{violationId}/fines`. Có thể dùng tiền tố
`/api/v1`. Cần quyền xem dự án và `construction.hse.view`. Quyền viết tắt có tiền tố
`construction.hse.`. Mọi lệnh POST dưới gốc này cần `Idempotency-Key`. Máy chủ kiểm tra lại
quyền xem dự án trước khi trả kết quả đã lưu. Khi đổi trạng thái,
gửi thêm `rowVersion` hoặc `If-Match`. Nếu nhận lỗi đồng thời, đọc lại hồ sơ trước khi thử lại.

| Phương thức và đường dẫn | Quyền | Dữ liệu và kết quả |
|---|---|---|
| `GET /` | `confirm`, `fine.approve`, `finance.payments.manage` hoặc `finance.corrections.reverse` | Danh sách khoản phạt của vi phạm |
| `GET /contracts` | `confirm` | Hợp đồng đầu vào đã ký trong dự án, gồm `id, contractNumber, vendorName, currency` |
| `POST /` | `confirm` | Gửi `contractId, penaltyClause, deductionClause, maximumAmount, amount, evidenceDocumentId`. Ghi điều khoản theo hợp đồng. Mỗi điều khoản tối đa 2000 ký tự. Số tiền dương, tối đa hai chữ số thập phân và không vượt mức tối đa |
| `GET /{id}/approval-candidates` | `confirm` | Người đề xuất nhận một bước gồm `order, name, slaHours, candidates`. Dùng `id` và `name` của từng người, không chọn sẵn |
| `POST /{id}/submit` | `confirm` | Người đề xuất chọn một `approverUserId`. Luồng `construction.hse / fine.approve` có một bước, mặc định PM. Loại người lập, người gửi vi phạm và người đề xuất |
| `POST /{id}/decision` | `fine.approve` | Người được chọn hoặc người được ủy quyền gửi `approved`. Từ chối cần `reason`. Nguồn ủy quyền là `HseFine` |
| `POST /{id}/cancel` | `confirm` | Gửi `reason` khi còn đề xuất hoặc chờ duyệt |
| `POST /{id}/notify` | `confirm` | Gửi `notifiedOn, replyDueOn, documentId`. Ngày theo múi giờ công ty, dạng `YYYY-MM-DD`. Ngày gửi từ ngày duyệt đến hôm nay. Hạn phản hồi từ ngày gửi trở đi. Ghi lại cần `reason`, xóa `consentDocumentId` và chỉ cho phép khi khoản phạt đã duyệt, không có phân bổ trên phiên bản hiện tại ở trạng thái `ReadyForApproval`, `Approved` hoặc `Paid` |
| `POST /{id}/consent` | `confirm` | Gửi `documentId` của văn bản đồng ý, khác tệp thông báo. Nếu chưa có đồng ý, phải qua ngày hết hạn mới được trừ |
| `POST /{id}/dispute` | `confirm` | Gửi `reason`. Dừng khấu trừ, chặn duyệt và chi các đề nghị còn giữ khoản này |
| `POST /{id}/resolve` | `fine.approve` | Người duyệt hoặc người được ủy quyền gửi `documentId, amount`. Kết quả từ 0 đến số đã duyệt. Hoàn phần thu thừa vào đề nghị kế tiếp |
| `POST /{id}/collect` | `finance.payments.manage` | Gửi `documentId, amount, bookedOn, reference` sau khi duyệt nếu không tranh chấp. Ngày thu (`yyyy-MM-dd`) thuộc kỳ chưa đóng và không sau hôm nay. Số chứng từ dài 1 đến 100 ký tự sau khi bỏ khoảng trắng hai đầu. Có thể gửi `exchangeRateToVnd` cho ngoại tệ. Không cần thông báo. Số thu dương và không vượt phần chưa giữ cho đề nghị khác. Mỗi chứng từ chỉ có một lần thu chưa đảo trên khoản phạt |
| `POST /{id}/reverse` | `finance.corrections.reverse` | Gửi `collectionId` là `id` của dòng `Collect`, `bookedOn` là ngày đảo (`yyyy-MM-dd`) và `reason` dài 3 đến 500 ký tự. Ngày đảo thuộc kỳ chưa đóng, từ ngày thu đến hôm nay. Chỉ đảo một lần, giữ dòng gốc và thêm dòng `Reverse` cùng chứng từ với số âm. Chặn khi vi phạm đã lưu trữ, đã hủy hoặc khoản phạt đang tranh chấp |

Khi phát hiện `construction.hse.fine.approve` lần đầu, `RbacSeeder` cấp `construction.hse.view` cho
`ACCOUNTANT`. Sau đó ADMIN có thể thu hồi quyền này. Nihome không lập hay in phiếu thu.

Tải chứng từ qua `POST /{violationId}/evidence` dưới gốc vi phạm, cần `manage` và quyền xem tiền phạt.
Gửi multipart `file, round, kind=FineDocument` với `round` bằng `remediationRound`. Dùng `evidence[].documentId`
để tham chiếu và mở tệp theo đường dẫn bằng chứng HSE. Khi đề xuất có thể dùng cả tệp loại
`Violation`. Các tệp phải thuộc cùng vi phạm. Thử lại đồng bộ tệp `FineDocument` cũng cần
quyền xem tiền phạt. Ngoài thao tác đảo, lý do bắt buộc dài 3 đến 2000 ký tự.

Mỗi POST trả về khoản phạt gồm `id, hseViolationId, contractId, contractNumber, vendorId, currency,
penaltyClause, deductionClause, maximumAmount, amount, evidenceDocumentId, proposedByUserId, status,
approverUserId, approvedAt, notifiedOn, replyDueOn, consentDocumentId, resolvedAmount, received,
outstanding, available, eligible, hasLiveAllocation, rowVersion, events`. Mỗi dòng lịch sử có `id, action, reversed, userId, userName, createdAt,
reason, documentId, amount, paymentRequestId, revisionNumber, paymentStatus, bookedOn, reference, exchangeRateToVnd`.
Trạng thái gồm `Proposed, PendingApproval, Approved, Disputed, Collected, Cancelled, Rejected`.
`received` gồm số đã trừ trên đề nghị đã chi và các khoản thu riêng sau khi trừ số đã đảo. `outstanding` là số còn thiếu.
`available` đã loại phần giữ cho đề nghị khác. Số âm là khoản cần hoàn. `eligible` cho biết đã đủ
điều kiện thông báo và không tranh chấp, hoặc đang có khoản cần hoàn. Trường `penaltyAmount` cũ không tạo khoản trừ.

**Đề nghị thanh toán.** Kế toán phụ trách có `finance.payments.manage` gọi
`POST /api/finance/payment-requests/{id}/validate`. Máy chủ trừ theo thứ tự duyệt, chỉ trong cùng
hợp đồng và bên ký. Có thể gửi `fineDeductionLimit` từ 0 đến giá trị hóa đơn và
`fineReductionReason` khi giảm mức trừ. Nếu khác tiền tệ, máy chủ dùng tỷ giá cấu hình tại lúc
kiểm tra và lưu cả hai số tiền. Đề nghị trả về `invoiceAmount, fineDeduction, netAmount,
fineReductionReason, fineRecheckRequired`. `eligibleFineAmount` và `eligibleRefundAmount` chỉ
có giá trị khi đề nghị đang kiểm tra. `validate` và `revise` cần `Idempotency-Key`. Trần hợp đồng, trần QS và quyết toán dùng `invoiceAmount`.
Đợt chi và dòng tiền dùng `netAmount`. Từ chối, hủy, đảo hoặc tạo phiên bản mới giải phóng khoản giữ.
Khi `fineRecheckRequired` là đúng, kế toán gọi `POST /api/finance/payment-requests/{id}/revise` với
`reason, rowVersion`, rồi gửi kiểm tra và duyệt lại. Chi tiết hợp đồng trả `hasOutstandingHseFines`
để cảnh báo khi quyết toán. Khoản chưa xử lý chặn hủy và lưu trữ vi phạm, vẫn cho đóng vi phạm.
Muốn hủy vi phạm, phải giải quyết tranh chấp về 0 cho cả khoản đã thu đủ (`Collected`).
Đề nghị có lịch sử khấu trừ chặn xóa hợp đồng hiện tại, kể cả khi khoản phạt thuộc hợp đồng cũ.

Ghi thu và đảo có thể trả `CASH_PERIOD_CLOSED` (`params.period`), `CASH_RATE_INVALID`,
`CASH_REVERSAL_REASON_INVALID` hoặc `CASH_REVERSAL_DATE_INVALID` (`params.from`).
Lỗi nghiệp vụ trả `code` và `message`. Với tiền tố `HSE_FINE_`, các mã gồm
`VIOLATION, CONTRACT, CLAUSES, AMOUNT, DOCUMENT, STATE, REASON, WORKFLOW, NO_APPROVER, APPROVER,
DECISION, NOTICE, NOTICE_LOCKED, CONSENT, RECEIPT_USED, RECEIPT_DATE, RECEIPT_REFERENCE, REVERSAL_DATE,
COLLECTION_INVALID, OPEN, LINKED, LIMIT_INVALID, RECHECK_REQUIRED,
RESTORE_REQUIRED, OVERFLOW`. `HSE_FINE_CONTRACT_LOCKED` xảy ra khi xóa hợp đồng có hồ sơ phạt, đổi dự
án, chiều hoặc bên ký của hợp đồng đó. Đổi vi phạm có hồ sơ phạt thành sự cố trả về
`HSE_FINE_LINKED`. Thiếu quyền trả 403, gồm `FORBIDDEN` và `NOT_APPROVER`.
Hồ sơ ngoài phạm vi trả 404. Migration `AddHseFines` đã tạo bảng và cột cho tiền phạt.
Cột `Action` lưu tên thao tác dạng chuỗi nên `Reverse` không cần migration mới.
Nhật ký lưu ngày gửi, hạn phản hồi và mã văn bản đồng ý trước và sau khi ghi lại thông báo.

**Sự cố nghiêm trọng (FR-024a, #896).** Cùng gốc route.

- Thân tạo, sửa và đính chính thêm `recordType` (`Violation`, `Incident`), `incidentKinds`
  (`Fatality`, `SeriousInjury`, `MachineryIncident`, `StructureIncident`, `FireExplosion`),
  `seriouslyInjuredCount`, `incidentCause`. Có `incidentKinds` thì hồ sơ lưu thẳng ở `Reported`;
  `category`, `severity` không bắt buộc; `responsibleSiteUserId` vẫn bắt buộc, máy chủ không tự chọn người.
- Trả về thêm `requiredDuties`, `pendingDuties`, `declarations`, `alertSentAt`,
  `alertRecipientCount`, `alertFailedCount`. `alertSentAt` rỗng là chưa gửi được.
- `POST /{id}/declarations` (`manage`, `Idempotency-Key`, `{ duty, declaredBy, receivingAgency,
  declaredAt }` hoặc `{ duty, exemptionReason }`). Lý do chỉ PM của dự án ghi được.
- `POST /{id}/alert` (`manage`, `Idempotency-Key`): gửi lại cảnh báo, mẫu
  `construction.hse.serious-incident`, người nhận theo `construction.hse.receive-serious-alert`.
- `POST /{id}/evidence` nhận thêm `kind`: `Violation` (ảnh hiện trường) hoặc tên việc khai báo,
  gồm `InvestigationMinutes`. Tệp của việc khai báo nhận thêm PDF.
- `close` nhận thêm `incidentCause`. Mã lỗi: `HSE_INCIDENT_KIND`, `HSE_INCIDENT_CAUSE_REQUIRED`,
  `HSE_DECLARATIONS_PENDING`, `HSE_DECLARATION_INVALID`, `HSE_EXEMPTION_PM_ONLY`.
- Cảnh báo dùng `users.Language` của người nhận (rỗng là tiếng Việt). `GET /api/notifications/unread-count`
  lưu giá trị này từ header `X-Nihome-Lang`. `alertFailedCount` đếm người chưa được gửi email, gồm cả
  trường hợp mẫu chỉ gửi trong ứng dụng.
- Đính chính hồ sơ `Closed` phải giữ đủ điều kiện đóng, nếu không trả `HSE_REMEDIATION_INCOMPLETE`,
  `HSE_INCIDENT_CAUSE_REQUIRED` hoặc `HSE_DECLARATIONS_PENDING`.
- Migration `AddHseSeriousIncidents` thêm bảng `hse_incident_declarations`, các cột sự cố (dòng cũ là
  `Violation`) và `users.Language`.

**Chuyển nguồn lực sang Cung ứng (Partial).** Route
`/api/operational-projects/{projectId}/procurement/construction-resources`:

| Method/path | Permission | Ý chính |
|---|---|---|
| `GET /` | `proc.resource-requests.view` | Thiết bị/nhân công CM đã duyệt; lọc `type`, `state=AwaitingContract|ContractLinked|Supplied` |
| `GET /contracts` | như trên | Hợp đồng Downstream Supply/Subcontract cùng dự án ở Draft/Signed/InProgress |
| `GET /documents` | `proc.resource-requests.manage` | Tài liệu cùng dự án (trừ đang chờ xoá) |
| `POST /contracts` | như trên | Tạo hợp đồng Downstream Draft từ yêu cầu đã duyệt (vendor, loại, giá trị, phạm vi) |
| `POST /{id}/contract` | như trên | Gắn hợp đồng: một hợp đồng mỗi yêu cầu, nhiều yêu cầu mỗi hợp đồng; khoá sau khi cung cấp |
| `POST /{id}/supply` | như trên | Xác nhận đã cung cấp kèm tài liệu; hợp đồng phải Signed/InProgress |

Giá trị Draft 0–9,007,199,254,740,991, phạm vi tối đa 20,000 ký tự. Không nhận thời
điểm, người, khách, dự án hay hướng từ body. Sự kiện chuyển giao chỉ thêm, ghi cùng
transaction serializable; tài liệu bằng chứng đã dùng không xoá được. Migration
`20261018063226_AddConstructionProcurementHandoff` không backfill trạng thái đã cung cấp.
`GET /reports/projects` thêm `cmControl` theo dự án (QS hai hướng, QA/QC, HSE đếm theo bản
ghi, `periodPolicy=CurrentState`); không suy công thức tài chính mới.

**Bản PDF của hồ sơ đã khóa (spec 008, FR-017..FR-022).** `ILockedRecordPdfService` dựng PDF và
thêm dòng `ProjectDocument` (slot `locked-pdf`) vào cùng `SaveChanges` khóa hồ sơ; gọi `Keep()` sau
khi ghi xong, nếu không tệp vừa lưu bị xóa. Lỗi tạo PDF trả `409` với code `LOCKED_PDF_FAILED` và
hồ sơ không đổi. Quyền đọc theo `LockedRecordPdfs.ViewPermissions`, không theo danh mục tài liệu.
FR-023 thêm ba loại BB-09: ghi sổ và đảo phiếu nhập, xuất kho (`ProcurementService`) và xác nhận
điều chuyển thiết bị (`EquipmentTransferService`, một bản cho mỗi Dự án ở hai đầu). Sau khi đã dựng
PDF, lệnh lưu và commit dùng `CancellationToken.None` để tệp và dòng không lệch nhau. Không có migration.
FR-023b thêm BB-10: `DecideVendorRatingAsync` dựng PDF khi duyệt bản đánh giá, quyền đọc
`proc.vendor-ratings.view`.

<a id="720-module-4-target-integration-contract"></a>

### 13.3 Module 4 Target Integration Contract

Đây là hợp đồng mục tiêu cho Thi công và Nghiệm thu, bắt buộc tham chiếu khi làm phần thi
công. Baseline 03/10 xác nhận việc tách CM/BCH, yêu cầu nguồn lực, QA/QC và QS; gate,
ma trận và template chi tiết vẫn chờ quyết định. Không có nghĩa mọi mục dưới đây đã có
trong API.

**Ranh giới nghiệp vụ** (phản hồi khách 18/10/2026,
[NICON CM/ISO response](Nicon/MoMs/2026-10-18/NICON_Phan-hoi_CM_ISO.md)):

- Hai giai đoạn: Phòng CM chuẩn bị dự án sau khi hợp đồng Upstream D&B/thi công được ký;
  trong thi công, BCH và Phòng CM chạy song song.
- Mỗi dự án có BCH riêng; một người có thể thuộc nhiều BCH, nhưng quyền ở dự án này không
  mở quyền dự án khác.
- Sau khi CM duyệt yêu cầu thiết bị/nhân công, Cung ứng lập hợp đồng và cung cấp cho công
  trường, rồi Tài chính – Kế toán (FA) thanh toán theo hồ sơ áp dụng.
- Hợp đồng đã ký mở bước chuẩn bị trên Operational Project sẵn có, không tạo dự án trùng.
  Kế hoạch chuẩn bị của CM sở hữu WBS baseline, critical path, Baseline S-Curve, tổ chức
  BCH, kế hoạch nguồn lực và Budget Baseline có phiên bản.
- Bản ghi hiện trường thuộc dự án và ghi hạng mục WBS, ngày báo cáo, tác giả, vai trò
  BCH, trạng thái, row version. QA/QC, Punchlist, HSE, yêu cầu nguồn lực, QS và VO là các
  aggregate riêng nối bằng ID ổn định, không nối bằng đường dẫn Drive, nhãn hay text.
  Module 4 tham chiếu nhà cung cấp/báo giá của Cung ứng và hợp đồng, mốc, hồ sơ thanh
  toán, VO của Module 6, không sao chép master.
- Bộ ISO của NICON là nguồn template cho mọi quy trình và bước (xem
  [mục 15](#15-dữ-liệu-tham-chiếu-của-nicon)); không tự đặt chứng từ bắt buộc hay ngoại
  lệ thanh toán chỉ dựa vào tên file.

**Luồng và kiểm soát:**

1. CM chỉ ban hành baseline khi WBS, mốc, vai trò BCH, kế hoạch nguồn lực và Budget
   Baseline qua validate ở server.
2. Hợp đồng đã ký chỉ cho phép chuẩn bị, chưa cho khởi công. Gate khởi công còn cần IFC
   áp dụng đã phát hành, giấy phép còn hiệu lực hoặc đã được duyệt miễn theo mục 12.5,
   baseline tiến độ đã ban hành, kế hoạch BCH/nguồn lực đã duyệt và Budget Baseline đã khoá.
   BB-03 và BB-04 luôn bắt buộc.
   Biện pháp thi công, kế hoạch HSE theo lựa chọn của CM (checklist ISO khi NICON duyệt).
3. BCH nộp bằng chứng hiện trường từ mobile. Dữ liệu nháp/offline không phải bằng chứng
   đã duyệt, không kích hoạt Cung ứng, thanh toán hay KPI.
4. Mọi yêu cầu nguồn lực cần CM duyệt độc lập trước khi
   sang Cung ứng; từ chối không đổi cam kết BOQ.
5. QS Upstream và Downstream tách hướng và liên kết hợp đồng. Khối lượng đã duyệt bất
   biến; sửa bằng phiên bản thay thế hoặc bút toán hoàn có lịch sử.
6. CM so tiến độ BCH báo với Baseline S-Curve theo quy tắc ở 13.2.
7. Người tạo không tự duyệt bản ghi của mình (server thực thi).
8. Hoàn thành/bàn giao dùng trạng thái nghiệm thu, QA/QC, hoàn công, chạy thử và Punchlist
   chặn đã duyệt; không tin cờ sẵn sàng từ client.

**Ảnh Punch ngoại tuyến (FR-022a, #867)**

Bản phát hành Vite tạo `/sw.js` và danh sách tệp tĩnh cho ứng dụng. Phục vụ qua HTTPS ở gốc miền. Chỉ khi người dùng đã đăng nhập vào khu vực quản trị, ứng dụng mới gắn manifest và đăng ký worker. Manifest mở `/admin/construction/bch/qa-qc?tab=punchlist`. Chỉ đường dẫn này dùng trang dự phòng khi mất mạng hoặc sau 5 giây chưa nhận phản hồi. Nếu `getMe` hết hạn sau 20 giây, trang này mở phần ảnh ngoại tuyến. Worker không lưu phản hồi API, phiên đăng nhập, tệp Dự án hay trang quản trị khác. Đóng các thẻ cũ để kích hoạt phiên bản mới. Phiên bản bộ nhớ đệm tách khỏi phiên bản IndexedDB. Khi nâng cấp, giữ ảnh và thao tác chưa gửi.

- `GET /api/punch-items?operationalProjectId=…&openOnly=true` kiểm tra phạm vi và trả danh sách theo trang. Khi có quyền `construction.punch.view` và `construction.punch.manage`, người dùng có thể lưu tên Dự án, giờ cập nhật, mã, tên, ID và lần mở của lỗi. Bản lưu chỉ dùng cho màn hình ảnh. Đăng xuất xóa danh sách đã chuẩn bị. Khi đăng nhập, ứng dụng xóa danh sách Dự án đã chuẩn bị của các tài khoản khác trên máy và giữ ảnh chưa gửi của họ.
- IndexedDB `nicon-punch` phiên bản 1 có `projects` theo tài khoản và Dự án. `photos` và `bytes` dùng chung khóa tài khoản và mã thao tác, ghi trong một giao dịch. Không lưu token trong hàng đợi. Ảnh JPG chỉ qua `compressJpeg` một lần. Lần gửi lại dùng nguyên dữ liệu, tên, loại và thời gian sửa tệp. Giờ trên máy không thay đổi thời điểm ghi nhật ký hoặc hạn xử lý.
- Ứng dụng gửi khi đăng nhập, mở lại, trở về màn hình, có mạng hoặc người dùng thử lại. Web Locks giới hạn một bên gửi cho mỗi tài khoản. Khi thiếu Web Locks, IndexedDB cấp quyền gửi tạm thời và thu hồi sau khi bên gửi ngừng gia hạn. Kiểm tra lại quyền và lỗi trước khi gửi. Kiểm tra tài khoản cho từng yêu cầu tải lên, kể cả từng phần qua `/api/upload-sessions`. Khóa tiếp tục gồm tài khoản và mã thao tác.
- `POST /api/punch-items/{id}/evidence` nhận `file` và `reopenCycle` qua multipart. Chỉ bỏ bản chờ sau HTTP 204 hoặc khi chủ ảnh xác nhận bỏ. Khóa duy nhất theo lỗi, lần mở và SHA-256 ngăn tạo thêm tài liệu và ghi thêm nhật ký khi mất phản hồi. Đồng bộ Drive theo luồng tài liệu hiện có.
- Màn hình ngoại tuyến gọi ngầm `GET /api/system/health` khi có mạng trở lại, khi người dùng quay lại trang và mỗi 60 giây. Yêu cầu này không cần đăng nhập và chờ tối đa 20 giây. Ứng dụng bỏ qua lần kiểm tra nếu trang đang ẩn, trình duyệt báo mất mạng hoặc lần trước chưa xong. Nếu kiểm tra thất bại, người dùng vẫn chụp ảnh được. Khi kiểm tra thành công, ứng dụng gọi `refreshThunk` để khôi phục phiên. Nếu người dùng đang mở máy ảnh, chọn tệp hoặc chưa lưu ảnh, ứng dụng đợi họ lưu hoặc hủy rồi mới khôi phục phiên.
- Tệp chỉ vào IndexedDB khi người dùng bấm lưu. Nếu ghi thất bại và có mạng, ứng dụng gửi trực tiếp ảnh đã gắn lỗi, giữ tệp trên màn hình nếu gửi thất bại. Nếu IndexedDB tạm thời không truy cập được hoặc quá thời gian chờ, ứng dụng thử đọc lại khi gửi lần sau. Nếu dữ liệu ảnh bị mất hoặc sai định dạng, ứng dụng ngừng tự gửi và chuyển ảnh sang diện cần xem lại. Cả hàng đợi và nút **Lưu ra máy** đều báo người dùng bỏ ảnh đó và chụp lại.
- Mất mạng, 408, 409 `PUNCH_CHANGED`, 429 và 5xx giữ ảnh để thử lại với thời gian chờ tăng dần và tôn trọng `Retry-After`. Mỗi lần thử đọc lại lỗi và lần mở. Yêu cầu gửi ảnh chỉ hết hạn sau 90 giây không có tiến triển. Khi mất mạng hoặc hết hạn giữ lượt gửi, chủ ảnh có thể rút, lưu ra máy hoặc xác nhận bỏ. Phiên tải hết hạn bắt đầu lại từ ảnh đã lưu.
- Khi lỗi trả 404, kiểm tra danh sách theo Dự án để phân biệt mất quyền với lỗi đã xóa. Nếu mất quyền, xóa danh sách đã chuẩn bị và giữ ảnh theo tài khoản. Đầu trang quản trị và trang từ chối truy cập cho chủ ảnh thử lại, lưu ra máy hoặc xác nhận bỏ mà không hiện chi tiết Dự án, lỗi hay tên tệp. Thử lại phải kiểm tra quyền và Dự án. Lỗi khóa hoặc đổi vòng cần người dùng xem lại. Không tự chọn vòng mới, tạo lại lỗi hoặc tự xóa theo tuổi ảnh.
- Phiên đăng nhập hết hạn dùng luồng gia hạn hiện có. Nếu bị từ chối, đăng nhập lại bằng cùng tài khoản. Khi đăng xuất, mỗi lần đọc hàng đợi và lần thử gửi chờ tối đa 2 giây. Chỉ cảnh báo khi biết còn ảnh. Đăng xuất trên trang công khai giữ nguyên trang.
- Trình duyệt có thể thu hồi bộ nhớ. Không bảo đảm gửi khi ứng dụng đóng. Trên iPhone, chuẩn bị trong ứng dụng đã thêm vào màn hình chính. Kịch bản `e2e/smoke/bch-offline-punch.spec.ts` mô phỏng mất mạng giữa lần gửi và mất phản hồi sau khi máy chủ ghi thành công.

Phạm vi báo cáo CM đã xác nhận: tiến độ, khối lượng hoàn thành với nghiệm thu Upstream/
Downstream riêng, giá trị thực hiện so dự toán, hồ sơ nghiệm thu QA/QC và an toàn. Kỳ báo
cáo, định nghĩa giá trị thực hiện và nguồn tính còn phải thống nhất; không gộp giá trị
nghiệm thu, cam kết và đã chi thành một chỉ số.

Ba khu vực BCH (Vận hành, QA/QC, QS công trường) dùng chung dự án, WBS/baseline, đội ngũ,
dịch vụ tài liệu, audit và kiểm soát truy cập; tách route không được nhân bản master dự
án, nhà cung cấp, hợp đồng, BOQ hay user.

| Sự kiện nguồn | Tác động bắt buộc |
|---|---|
| Hợp đồng Upstream đã ký | Mở chuẩn bị CM một lần, idempotent |
| IFC phát hành | Chỉ revision đã phát hành hiện cho người thi công |
| CM duyệt yêu cầu nguồn lực | Chuyển yêu cầu sang Cung ứng, không copy BOQ |
| QS Upstream duyệt | Bằng chứng cho mốc phải thu tương ứng |
| QS Downstream duyệt | Bằng chứng cho hồ sơ phải trả tương ứng |
| VO duyệt | Tạo phiên bản ngân sách/BOQ bị ảnh hưởng, không sửa ngầm baseline gốc |
| Tài liệu QA/QC được chấp nhận | Đồng bộ file vào `04_Thi_cong_Nghiem_thu`, giữ metadata |
| Chậm tiến độ quá 5% | Một cảnh báo đỏ cho mỗi dự án/baseline/kỳ tới khi xử lý hoặc bị thay |

Thanh toán Downstream theo khối lượng nghiệm thu (mục tiêu) đối chiếu cùng vendor, hợp
đồng, dự án, cơ sở tiền tệ/số tiền và khối lượng/kỳ: (1) hợp đồng Downstream đã ký hoặc
phụ lục được duyệt; (2) phiếu nhập kho posted (trừ hoàn) khi là vật tư; (3) QS Downstream
đã duyệt cho khối lượng đã thực hiện. Ma trận áp dụng cho gói chỉ cung cấp, chỉ nhân công,
thiết bị và thầu phụ hỗn hợp còn là quyết định sản phẩm. Quy trình mua hàng cho phép đề
nghị thanh toán trước khi nhận hàng, quy trình thanh toán và `TQT-M07` có tạm ứng; tạm ứng
có vào Tài chính hay không, khi nào, với uỷ quyền và chứng từ gì vẫn là quyết định mở của
FA/CM. Không áp gate khối lượng cho tạm ứng mặc định, không coi thiếu phiếu nhập/QS là miễn
trừ, không tạo phiếu nhập hay QS giả để khớp. Đối chiếu thất bại trả chênh lệch cụ thể và
không đổi Payment Request, sổ, notification, audit (trừ bản ghi từ chối).

Ghi file ra ngoài dùng mẫu thao tác tài liệu bền: transaction lưu metadata và thao tác
chờ; Drive lỗi không được đánh dấu hồ sơ đã đồng bộ.

Còn mở: bộ ISO đã nhận ngày 20/10/2026, nhưng ánh xạ quy trình/bước được duyệt, ngoại lệ
thanh toán theo gói, công thức giá trị thực hiện và kỳ báo cáo vẫn thiếu. Không publish
template ISO production hay bật tính toán tài chính/baseline giai đoạn 3–4 cho tới khi
có quyết định ủy quyền (phần chưa chốt ở issue #867); không seed danh sách chứng từ hay công thức tạm. Ngoài phạm vi hiện
tại: tổng hợp S-Curve danh mục, điều kiện Tài chính cho thiết bị/nhân công, nội dung
template ISO đã duyệt, aggregate thi công cũ theo Design Project và offline/kết nối lại.
Kế hoạch hoàn thiện ở [mục 20](#20-kế-hoạch-hoàn-thiện-theo-yêu-cầu-nicon).

Kiểm thử bắt buộc: unit cho chênh S-Curve, biên ngưỡng (5 điểm không phải > 5 điểm),
rollup ngân sách, khối lượng BOQ còn lại, tổng QS, chọn phiên bản baseline; integration
cho scope dự án/hợp đồng, quyền BCH và CM, tách người làm/duyệt, vòng đời, row version cũ,
idempotency, từ chối không đổi trạng thái downstream, liên kết thanh toán Upstream/
Downstream, và trạng thái Drive pending/retry/conflict/failure; browser cho luồng mobile
BCH và review/cảnh báo desktop CM (loading, rỗng, lỗi, offline/retry, responsive).

### 13.4 Bàn giao công trình

Route `/api/handover-records` (và `/api/v1`); UI `/admin/construction/handover`
(`HandoverRecordsPage.tsx`).

| Method | Route | Permission | Mục đích |
|---|---|---|---|
| `GET` | `/api/handover-records`, `/export`, `/{id}` | `construction.handover.view` | List có lọc/sắp/phân trang và tổng hợp; CSV đầy đủ; chi tiết, readiness, lịch sử |
| `POST` | `/api/handover-records` | `construction.handover.manage` | Tạo bản bàn giao duy nhất của dự án |
| `PUT` | `/api/handover-records/{id}` | `construction.handover.manage` | Sửa khi Draft/Reopened/ReturnedByClient |
| `POST` | `/api/handover-records/{id}/status` | `construction.handover.manage` | Chuyển trạng thái chưa kết thúc |
| `POST` | `/api/handover-records/{id}/complete` | `construction.handover.complete` | Hoàn thành khi sẵn sàng và đã ký |
| `POST` | `/api/handover-records/{id}/archive`, `/restore` | `construction.handover.archive`, `.restore` | Lưu trữ (Draft hoặc Cancelled) và khôi phục |
| `GET`, `DELETE` | `/api/handover-records/{id}/deletion-impact`, `/{id}` | `construction.handover.purge` | Xoá vĩnh viễn bản đã lưu trữ |

`view.all` mở đọc mọi Dự án, `manage.all` mở ghi mọi Dự án (độc lập nhau); chỉ có quyền cơ bản
thì giới hạn ở Dự án mình thuộc đội (PM, người tạo, thành viên đang hoạt động).
Lỗi nghiệp vụ `400`, ẩn/không có `404`, trùng hoặc ghi đồng thời `409`. Readiness tính ở
server từ nghiệm thu từng phần đã duyệt, các hạng mục hoàn công bắt buộc đã duyệt, punch
chưa xử lý, chạy thử và checklist trên cả Dự án; client chỉ hiển thị. Sang `ReadyForHandover`
hoặc `HandedOver` cần `commissioningCompleted` (`HANDOVER_TRIAL_RUN_REQUIRED`) và `commissioningNotes` ít nhất 3 ký tự (`HANDOVER_TRIAL_RUN_NOTE_REQUIRED`).
Trạng thái `ReturnedByClient` (chủ đầu tư trả lại): từ `ReadyForHandover` qua `POST .../status` kèm
`note` ít nhất 3 ký tự (`HANDOVER_RETURN_REASON_REQUIRED`), rồi sang `ReadyForHandover` hoặc `Cancelled`.
Nhóm hoàn công bắt buộc mặc định có thêm `OperationManual` và `LegalCompletion`
(migration `20261222100000`, chỉ chèn khi chưa có; ADMIN tắt được cờ bắt buộc; nhãn ghi chú chạy thử đổi ở `20261222110000`). Khoá duy nhất bàn giao
là `OperationalProjectId` (Q-16 bước 3); bộ hồ sơ thiết kế nguồn tùy chọn.

---

## 14. Báo cáo và KPI

### 14.1 Báo cáo vận hành dự án

Báo cáo tóm tắt theo `OperationalProjectId`, không tính điểm KPI, chỉ trả dự án người gọi
được truy cập qua `IProjectAccessService`.

- `GET /api/reports/projects`: danh mục khi bỏ `projectId`; `?projectId={id}` trả một
  dự án hoặc `404`.
- Trong `contractualFinance`, số tiền báo giá cần `crm.quotes.view`. Giá trị hợp đồng, phát sinh
  và mốc thanh toán cần `crm.contracts.view`. Thiếu quyền nào thì số tiền của nguồn đó là `null`
  và bảng theo trạng thái rỗng. Tệp xuất áp dụng cùng quyền.
- `GET /api/reports/projects/export?format=xlsx|pdf&language=vi|en|zh|ja`: cùng bộ lọc,
  render đủ kết quả ở server, ghi audit kèm bộ lọc và số dự án.
- `from`/`to` là `DateOnly` tuỳ chọn, tính trọn ngày; ngược thứ tự trả `400`. Khoảng
  ngày áp riêng cho từng ngày nguồn: hạn kế hoạch task thi công, ngày nghiệm thu, hạn
  hoặc ngày hết hạn permit, ngày tạo báo giá, ngày ký hợp đồng (chưa ký thì ngày tạo),
  ngày quyết định VO, hạn mốc thanh toán. Tiến độ thiết kế là hiện tại vì chưa có snapshot
  lịch sử. Response có `generatedAtUtc`, `asOfUtc`; drill-down chỉ là route tương đối.

| Role | Xem | Xuất |
|---|---|---|
| `SUPER_ADMIN`, `ADMIN` | Có (wildcard) | Có |
| `BGD`, `ACCOUNTANT` | Có (`reports.projects.view`) | Có (`reports.projects.export`) |
| `PM` | Có, theo dự án | Không |
| Role khác | Không mặc định | Không mặc định |

Chỉ số có: định danh dự án, PM/khách; tiến độ thiết kế theo
`design-schedule-weighted-v1` (chưa đủ baseline thì `DESIGN_BASELINE_INCOMPLETE`). Mỗi
Hồ sơ thiết kế có lịch 3 giai đoạn riêng; Dự án có nhiều hồ sơ lấy trung bình cộng tiến độ
của các hồ sơ chưa huỷ. Một hồ sơ chưa đủ baseline thì cả Dự án `DESIGN_BASELINE_INCOMPLETE`,
và `design.incompleteDossierCodes` liệt kê mã các hồ sơ đó (màn hình, XLSX và PDF đều nêu mã); số
task thi công theo trạng thái và quá hạn (không tính % trung bình); số nghiệm thu theo
trạng thái, số lần sửa, quá hạn (không tính tỷ lệ đạt lần đầu); permit quá hạn, sắp đến hạn,
sắp hết hạn (cửa sổ 30 ngày), đếm theo `OperationalProjectId` vì giấy phép gắn theo Dự án,
không theo Hồ sơ thiết kế (PRD v2 M3); tổng báo giá, giá trị hợp đồng gốc, delta VO duyệt, giá trị
hiện tại, giá trị mốc theo trạng thái (ghi nhãn **Contractual schedule**, không phải tiền
mặt, doanh thu hay phải thu).

Chỉ số chưa có trả mã lý do thay vì số 0 giả: `HISTORICAL_SNAPSHOTS_UNAVAILABLE`
(S-curve lịch sử), `CONSTRUCTION_WEIGHTS_UNAVAILABLE`,
`ACCEPTANCE_OUTCOME_DATA_UNAVAILABLE`, `ACTUAL_FINANCE_LEDGER_UNAVAILABLE` (dòng tiền,
doanh thu, chi phí, P&L, phải thu thực tế), `INVENTORY_LEDGER_UNAVAILABLE`,
`BOQ_USAGE_DATA_UNAVAILABLE`, `VENDOR_PERFORMANCE_DATA_UNAVAILABLE`. `SOURCE_NOT_CONFIGURED`
(phần đó `Unavailable`) chỉ có ở hai phần: thiết kế, khi Dự án chưa có lịch thiết kế hoặc
chỉ còn hồ sơ đã huỷ; giấy phép, khi Dự án chưa có giấy phép nào.

<a id="719-kpi-framework-and-source-evidence"></a>

### 14.2 KPI và bằng chứng nguồn

Catalog có 11 vị trí, 33 chỉ số và 5 tiêu chí quản lý chấm. `KpiCatalogSeeder` nạp
`Data/Seeds/kpi/defaults.json` ở mọi môi trường: chỉ thêm dòng thiếu theo mã, không ghi đè
giá trị admin đã sửa, và để trống mục tiêu. `KpiSampleSeeder` chỉ chạy ở Development: mục
tiêu mẫu, lead mẫu, bản ghi nguồn tháng trước cho chỉ huy trưởng, QA/QC, pháp lý và QS đấu
thầu (mã bắt đầu `KPI-MAU-`), một kỳ đã khoá và một kỳ đang mở.

Admin thêm, đổi tên, đổi thứ tự vị trí, chỉ số và tiêu chí qua `PUT /api/kpi/catalogue`.
Tên lưu bằng `TranslationService` theo `NameKey` cho vi/en/zh/ja; mã mới có dạng
`CUSTOM_xxxxxxxxxxxx`. Chỉ số mới chọn một `MetricCode` có hàm tính trong `KpiMetrics.All`.
Mục mới bắt đầu ở trạng thái tắt với trọng số 0; mục có lịch sử chỉ tắt, không xoá.

| Thành phần | Trách nhiệm |
|---|---|
| `KpiScoring` | Hàm thuần: quy đổi điểm, chia lại trọng số, tổng hai phần |
| `KpiMetrics` | `All` khai báo đơn vị, cách gộp (`Rate`, `Average`, `Sum`), phân hệ nguồn và hàm đọc bản ghi theo `MetricCode` |
| `KpiCalculator` | Gọi hàm đọc, bỏ bản ghi đã được duyệt loại trừ, ghi snapshot |
| `KpiService` | Cấu hình, danh mục, quyền xem, đánh giá, loại trừ, khiếu nại, khoá kỳ |
| `KpiErrorCodes` | Mã lỗi `KPI_*`; API trả `{code, field, message}` |

- Một kỳ cho mỗi nhân viên/năm/tháng, ranh giới theo múi giờ hiển thị trong cài đặt
  website, lưu UTC. Tháng đang chạy theo vị trí của vai trò hiện tại; tháng đã kết thúc,
  hoặc nhân viên đã nghỉ, giữ vị trí lưu trong kỳ.
- `kpi_position_roles` gắn vai trò với vị trí; mỗi vai trò thuộc tối đa một vị trí. Không
  có ánh xạ vai trò trong mã.
- Tổng trọng số chỉ số đang hoạt động của một vị trí phải bằng 100%.
- `MissingData` và `SourceUnavailable` bị bỏ qua, trọng số chia cho chỉ số còn lại.
  `MissingConfiguration`, `DataError`, thiếu đánh giá của quản lý, không có chỉ số định
  lượng nào có số liệu, còn khiếu nại mở hoặc còn đề nghị loại trừ chờ duyệt thì chặn khoá
  kỳ. Phải tính lại khi snapshot cũ hơn cuối tháng, `ScoringUpdatedAt` (chỉ đổi khi sửa cài
  đặt ảnh hưởng điểm), vị trí, hoặc lần duyệt loại trừ gần nhất.
- Tính cả tháng và danh sách khoá của tháng đã qua chỉ lấy người có `kpi_periods` tháng đó
  (job hằng ngày tạo kỳ cho người đang làm).
- Gửi khiếu nại cập nhật kỳ nên `RowVersion` đổi; `lock-all` đã đọc kỳ trước đó sẽ lỗi 409
  thay vì khoá qua khiếu nại.
- Bằng chứng (`EvidenceJson`) là `{ReasonCode, Records, Excluded}`; mỗi bản ghi có `Type`,
  `Id`, `Code`, `Name`, `Value`, `Basis`, `ErrorCode`. Lỗi dữ liệu gắn theo bản ghi, nên loại
  trừ bản ghi lỗi thì chỉ số hết `DataError`.
- Loại trừ (`kpi_exclusions`): đề nghị bỏ một bản ghi khỏi một chỉ số của một kỳ, lý do từ
  master data `kpi_exclusion_reason`. Người giữ `exclusions.approve` duyệt hoặc từ chối:
  `BGD` mọi bản ghi, người khác chỉ khi là quản lý dự án của bản ghi
  (`KPI_EXCLUSION_NOT_ALLOWED`). Người đề nghị và chủ kỳ không tự quyết
  (`KPI_EXCLUSION_SELF_DECISION`). Quyết định và tính lại chạy trong một transaction.
  Người quyết định không xem được KPI đó thì nhận `204`, không có dashboard.
- Khiếu nại (`kpi_complaints`): nhân viên gửi đến hết `ComplaintDays` ngày sau khi tháng kết
  thúc (mặc định 2). Người chấm và người giữ `lock` nhận notification `kpi.complaint.filed`
  và đóng khiếu nại kèm câu trả lời.
- Ô số bỏ trống gửi `null` và bị từ chối với `field` đúng ô, ví dụ
  `indicators[DESIGN_ON_TIME].weight`; không lưu thành 0.
- Tổng = tỷ lệ định lượng × điểm định lượng + phần còn lại × điểm quản lý. Tỷ lệ lấy từ vị
  trí, trống thì lấy `kpi_settings`; kỳ đã khoá giữ tỷ lệ lúc khoá.
- Snapshot đóng băng mã, phiên bản, trọng số, mục tiêu, mức 0 điểm, chiều tính điểm,
  ngưỡng, kết quả và bằng chứng nguồn. Khi khoá, tên chỉ số theo từng ngôn ngữ lưu vào
  `DefinitionNamesJson`. Kỳ đã khoá bất biến.
- `PUT /catalogue` nhận tên tiếng Việt, từ chối mã ngôn ngữ ngoài `vi`, `en`, `zh`, `ja`, và
  bắt buộc `rowVersion` khi sửa mục có sẵn. Mục mới không chép tên Việt sang ngôn ngữ khác.
- Tự tính lúc 01:00 theo múi giờ trên khi `AutoCalculationEnabled` bật (mặc định tắt).
  Ngưỡng điểm thấp phát tối đa một notification mỗi nhân viên/kỳ.
- Người chấm là người giữ `analytics.kpi.review`, thuộc phòng nào cũng được. Không ai tự chấm.

| Method | Route (`/api/kpi`) | Quyền `analytics.kpi.*` |
|---|---|---|
| `GET` | `/configuration` | `manage` |
| `PUT` | `/settings`, `/positions/{id}`, `/manager-criteria`, `/catalogue` | `manage` |
| `GET` | `/eligible-users`, `/dashboard` | `view`; người khác cần `view.all` hoặc được chấm người đó |
| `POST` | `/calculate` | `view`, như trên; cần `Idempotency-Key` |
| `PUT` | `/periods/{year}/{month}/review` | `review` |
| `POST` | `/periods/{year}/{month}/exclusions` | `view`, xem được người đó |
| `GET` | `/exclusions/{id}` | `exclusions.approve` |
| `POST` | `/exclusions/{id}/decide` | `exclusions.approve` |
| `POST` | `/periods/{year}/{month}/complaints` | `view`, kỳ của chính mình |
| `POST` | `/complaints/{id}/resolve` | `view`, và là người chấm hoặc giữ `lock` |
| `GET` | `/periods/{year}/{month}/lock-readiness` | `lock` |
| `POST` | `/periods/{year}/{month}/lock`, `/lock-all` | `lock` |
| `GET` | `/export` | `export` |

Quyền mặc định: `review` cho `DEPT_HEAD` mọi phòng và `BGD`; `lock` cho `HR` và `DEPT_HEAD`
phòng HCNS; `exclusions.approve` cho `PM` và `BGD`; `manage` cho `ADMIN` và `BGD`. Migration
`KpiManageRevoke` thu hồi `manage` của `ACCOUNTANT` và `DEPT_HEAD` phòng Kinh doanh, Tài chính
trên database đang chạy (F-11) và ghi audit `rbac.kpi-manage.revoke`. Lịch sử migration giữ cho
việc này chạy đúng một lần, kể cả khi nhật ký bị xóa theo hạn lưu, nên quyền admin cấp lại sau đó
được giữ.

Gửi đề nghị loại trừ làm kỳ đổi phiên bản, như khiếu nại, rồi báo người có quyền duyệt: BGĐ và PM
của dự án có bản ghi, trừ người đề nghị và người được chấm (mẫu `kpi.exclusion.requested`). Link
`/admin/kpi?...&exclusionId=` mở thẻ đề nghị qua `GET /exclusions/{id}`. Endpoint này trả riêng
đề nghị, tên người và kỳ, không trả điểm, nên PM duyệt được mà không cần quyền xem KPI của người
đó. Đề nghị loại trừ chưa có trong "Chờ tôi duyệt".

| Vị trí | Chỉ số có nguồn (trọng số) | Nguồn |
|---|---|---|
| Kinh doanh | Tỷ lệ Lead → hợp đồng (40%); doanh thu hợp đồng mới ký (40%); thời gian tương tác đầu tiên (20%) | Lead, hợp đồng Upstream, activity đầu tiên không phải ghi chú |
| Đấu thầu | Tỷ lệ trúng (40%); chuẩn bị đúng hạn (30%); độ chính xác dự toán (30%) | Lần nộp đầu, checklist, dự toán duyệt so BOQ thi công cuối |
| Thiết kế | Giao bản vẽ đúng hạn (40%); duyệt lần đầu (30%); lỗi thiết kế công trường báo (30%) | Lịch thiết kế, revision bản vẽ (tính vào tháng có `ApprovedAt`, ngày duyệt lần đầu, ghi một lần), Punch đã xác minh có nguyên nhân Design |
| PM | Độ lệch tiến độ; ngày đóng punch | Snapshot đường cong S cuối tháng, punch đã xác minh của dự án mình quản lý |
| Chỉ huy trưởng | Mốc WBS đúng hạn; hao hụt vật tư; an toàn | Task thi công đến hạn trong tháng, xuất kho so BOQ cuối, vi phạm HSE đóng đúng hạn |
| QA/QC công trường | Nghiệm thu đạt lần đầu; ngày xử lý punch; hồ sơ chất lượng đúng hạn | Biên bản nghiệm thu, punch được giao đã xác minh, hồ sơ theo hạn WBS |
| QS công trường | Hồ sơ khối lượng chủ đầu tư đúng hạn; ngày kiểm khối lượng thầu phụ | Mốc thanh toán hợp đồng, đợt QS thầu phụ |
| Pháp lý | Giấy phép đúng hạn; nộp lần đầu đạt; bản gốc đã scan | Checklist giấy phép theo người phụ trách |
| HCNS | Khoá KPI đúng hạn | Kỳ KPI tháng trước khoá trước ngày khoá |
| Cung ứng | Tối ưu chi phí mua (40%); thời gian giao (30%); đánh giá chất lượng NCC (30%) | Đơn giá BOQ cuối so dòng hợp đồng Downstream, MR duyệt → phiếu nhập cuối, Vendor Rating PM duyệt |
| Kế toán dự án | Thu đúng hạn; chi trong đợt chi tuần; độ chính xác số liệu | Mốc Upstream theo kế toán phụ trách, Payment Request kiểm trước giờ chốt và chi vào ngày chi (cài đặt KPI), điều chỉnh sau khoá sổ |

Bốn chỉ số là `SourceUnavailable` vì chưa có dữ liệu nguồn: chi phí thực tế so ngân sách
(PM), giá trị VO được chủ đầu tư duyệt (QS công trường), tuyển dụng đúng hạn và thời gian xử
lý yêu cầu hành chính (HCNS). Phần kiểm tra ATLĐ định kỳ và tỷ lệ khiếu nại thầu phụ cũng
chưa có nguồn.

Quy tắc nguồn KPI:

1. Lưu rõ `OperationalProjectId`, nhân viên chịu trách nhiệm, thời điểm sự kiện, trạng
   thái, người tạo/sửa, row version. Trách nhiệm ghi tại sự kiện; không suy từ role hay
   đội ngũ hiện tại, cũng không từ người tình cờ ghi nhận thanh toán.
2. Chỉ đếm sự kiện kết thúc (`Approved`, `Confirmed`, `Posted`, `Paid`); nháp, từ chối,
   huỷ, xoá không phải bằng chứng. Khoảng half-open giờ Việt Nam.
3. Bản ghi tài chính/kho đã duyệt hoặc posted bất biến; sửa bằng hoàn hoặc phiên bản mới.
4. Áp quy tắc ghi chung ([6.2](#62-quy-tắc-ghi-dùng-chung)) và audit; JSON bằng chứng lưu
   loại thực thể, ID, phiên bản nguồn, người chịu trách nhiệm, thời điểm.
5. Không có bản ghi duyệt trong kỳ thì `MissingData`; mẫu số sai (ngân sách bằng 0) thì
   `DataError`.

Giả định triển khai hiện tại (chưa phải quyết định NICON khi baseline 03/10 không nêu hoặc
mâu thuẫn):

| Mã | Giả định |
|---|---|
| D-01 | Seed sáu nhóm quyền chức năng CRM, HR, Procurement, Construction, Design, Finance; Pháp lý dùng nhóm Construction. Không phải sơ đồ tổ chức đã duyệt; cơ cấu năm phòng và vị trí Cung ứng/Pháp lý là Q-04 |
| D-02 | BOQ thi công duyệt mới nhất thành BOQ cuối khi dự án hoàn thành; VO chỉ ảnh hưởng qua revision BOQ được duyệt |
| D-03 | Punch đã xác minh có nguyên nhân Design tính đều cho người thiết kế chịu trách nhiệm; người sửa không tự động là người chịu trách nhiệm |
| D-04 | Số vi phạm HSE không còn là chỉ số mặc định (PRD v2 mục 6); dòng `SITE_HSE` cũ được giữ ở trạng thái tắt |
| D-05 | Hao hụt = `100 * max(xuất ròng − hạn mức BOQ cuối, 0) / hạn mức`; hạn mức thiếu hoặc 0 không cho điểm giả |
| D-06 | Thời gian giao tính giờ lịch từ duyệt MR tới phiếu nhập cuối đáp ứng đủ |
| D-07 | Mỗi hợp đồng Downstream hoàn thành một phiếu đánh giá; chất lượng, tiến độ, chi phí, HSE bằng trọng số; Cung ứng lập, PM dự án duyệt |
| D-08 | Thu đúng hạn: mốc Upstream đến hạn trong tháng, chỉ `Paid` đủ vào/trước hạn mới đạt |
| D-09 | Xử lý thanh toán tính giờ lịch từ `ValidatedAt` tới `PaidAt` theo kế toán được giao |
| D-10 | Mỗi điều chỉnh sau khoá sổ được duyệt tính một lần cho kế toán của bút toán gốc; hoàn không tính thêm |
| D-11 | Mục tiêu số do admin cấu hình; chỉ số thiếu mục tiêu chặn khoá kỳ, chỉ số thiếu nguồn thì không |

Migration nguồn: `AddPunchRootCauseAttribution`, `AddReceivableAccountability`,
`AddHseViolations`, `AddProcurementControlChain`, `AddFinanceControlWorkflows`. Punch và
mốc cũ chưa phân loại/gán bị loại tới khi được xử lý; không tạo sự kiện duyệt giả hay chia
giá trị hợp đồng cũ thành dòng. Import số dư đầu kỳ cần hash nguồn, người import, thời
điểm, preview, validate và xác nhận. KPI không có hard delete; tắt định nghĩa vẫn giữ bằng
chứng đã khoá.

### 14.3 Phễu bán hàng

`GET /api/reports/sales-funnel?from=&to=` (cần `crm.opportunities:view`; `SalesFunnelService`).
Đếm theo ngày nghiệp vụ của múi giờ cấu hình, mặc định 90 ngày gần nhất, tối đa 3 năm
(vượt thì `400` kèm thông báo). Lead và cơ hội tính theo ngày tạo; hợp đồng đầu ra (Upstream)
tính theo ngày ký, bỏ hợp đồng đã hủy. Phản hồi gồm số lead tạo và đã chuyển, cơ hội tạo, mở,
thắng, thua, hợp đồng đã ký, tỷ lệ chuyển đổi lead và tỷ lệ thắng (làm tròn 1 chữ số, `null`
khi mẫu số 0). Người không có `crm.opportunities.view.all` chỉ thấy bản ghi mình sở hữu;
`includesAllOwners` cho client biết phạm vi.

### 14.4 Nhật ký hoạt động

`AuditLogsController` (`/api/audit-logs`, cần `system.audit:view`): `GET` lọc theo thời
gian, hành động, số điện thoại người làm, IP, trạng thái, loại và mã bản ghi, mã tương quan
và từ khóa. Mỗi trang có tối đa 200 dòng. `actions` và `resourceTypes` liệt kê các mã có
trong toàn bộ nhật ký để lọc theo mã. Mỗi dòng giữ mã vai trò lúc thao tác trong `actorRole`.
Nếu vai trò còn tồn tại, `actorRoleName` và `actorRoleLabelKey` lấy theo cấu hình hiện tại.
`GET/PUT /config` đọc và đặt thời gian lưu
(`SiteSettings.AuditLogRetentionMinutes`, mặc định 0, không tự xóa).
Giá trị 0 tắt tự động xóa. Tác vụ nền quét mỗi 30 phút và xóa dòng quá hạn.
`system.audit:manage` cho phép đặt thời hạn. Cả `DELETE /{id}` và `DELETE` theo bộ lọc
trả 403 cho mọi tài khoản đã đăng nhập, kể cả quản trị viên. Quy tắc này cũng áp dụng cho API v1.

`GET /api/audit-logs/summary?from=yyyy-MM-dd` (cùng quyền) trả `{ total, items: [{ action, count }] }`, sắp theo `count` giảm dần, dùng cho khối trên Bảng điều khiển.

Sau khi gửi tệp vật lý hoặc luồng IFC thành công, máy chủ đưa `file.download` vào hàng đợi.
HTTP 206 là tải một phần. Nhật ký dùng mã mục IFC hoặc SHA-256 của tên tệp lưu trữ.
Với ZIP hồ sơ năng lực, `capability-doc.download-zip` chỉ liệt kê mã hồ sơ có trong tệp nén.
Các luồng ghi trực tiếp dùng sự kiện riêng theo nghiệp vụ. Cổng RFQ ghi mã thư mời
đã xác thực, không gán cho nhân viên đang đăng nhập. Hàng đợi trong bộ nhớ có thể mất
sự kiện khi quá tải hoặc tiến trình bị dừng đột ngột.

---

## 15. Dữ liệu tham chiếu của NICON

`docs/Nicon/` lưu hiện vật của khách, chỉ đọc: không đổi tên, chuẩn hoá, dịch hay xuất lại.

- Biên bản `MoMs/2026-10-06/NICON_Meeting_2026-10-03_Tom-tat-yeu-cau-moi.md` là baseline
  nghiệp vụ hiện hành; các file khác cùng thư mục là tổng hợp hỗ trợ, không tự đóng câu
  hỏi mở của baseline.
- PRD đầy đủ mô tả tám module, các bước chuyển giao giữa phòng, 11 vị trí mục tiêu, trọng
  số KPI, cây Drive và kỳ vọng UI. File workflow DOCX là bối cảnh lịch sử.
- PDF tiến độ cho thấy WBS thật (phân cấp, thời lượng, phụ thuộc, việc pháp lý/thiết kế
  song song, mốc, baseline). `BOQ/` gồm workbook một và nhiều sheet.
- `ISO/` (nhận 20/10/2026, 170 file đã mở hoặc phân loại: 108 Word, 40 workbook, 3 PDF,
  2 RAR, 17 file khoá/tạm) gồm quy trình kiểm soát tài liệu, đánh giá nội bộ, cải tiến và
  các quy trình khách hàng, đấu thầu, thiết kế, thi công, thanh toán, mua hàng, thiết bị,
  nhân sự. Không có thư mục `D.5`; hỏi NICON trước khi coi bộ quy trình là đủ.

Nhận file không có nghĩa đã có chứng nhận ISO, phê duyệt phát hành hay nghiệm thu nghiệp
vụ. Nhiều file là hồ sơ dự án đã điền hoặc có sheet ví dụ, không phải mẫu trắng; một số mã
form trùng, thiếu hoặc lệch tên (ví dụ `TC-M02`, `TC-M23`, `TQT-M00`, `TC-M00`, `DT-M03`
không tìm thấy; `TC-M15`, `TC-M24`, `KH-M01` có hai nghĩa; `NS1-M01` thực là phiếu tuyển
dụng; `TQT-M04` có lỗi `=#REF!+C13`). Quy trình `TC` (2016) và `TQT` (2020) mang vai trò,
lịch nộp và thời hạn lưu trữ cũ, không tự thành quy tắc hiện hành; quy trình mua hàng cũ
giao đặt hàng cho Kế toán, còn luồng đã xác nhận giao cho Cung ứng. Giữ workflow hiện tại
cho tới khi chủ nghiệp vụ xác nhận ánh xạ. Hỏi NICON về form thiếu và FA (chị K/Kiara) về
chứng từ thanh toán.

Ứng viên chứng từ cho bốn loại gói Downstream (chưa phải ma trận bắt buộc):

| Gói | Ứng viên | FA/CM còn phải quyết |
|---|---|---|
| Cung cấp vật tư | `MH-M01`–`MH-M04`, đơn hàng, biên bản nhận hàng, hoá đơn; phiếu nhập kho cho hàng thực nhận | Bộ chứng từ theo đợt, nguồn khối lượng duyệt, tạm ứng/giữ lại, ngoại lệ |
| Nhân công | `TC-M27`, `TC-M29`, `TQT-M05`/`TQT-M06`, khối lượng công trường duyệt | Phân biệt tổ đội và thầu phụ; chứng từ hợp đồng/chấm công/nghiệm thu cần thiết |
| Thiết bị | `LK-M01`–`LK-M08` (bàn giao, tồn, bảo dưỡng) | Mua hay thuê, bằng chứng thời gian sử dụng, sở hữu |
| Thầu phụ hỗn hợp | Biểu mẫu nghiệm thu và quyết toán thầu phụ trong TC/TQT | Bằng chứng theo dòng vật tư/nhân công/thiết bị, phân bổ, gate thanh toán không cần phiếu nhập giả |

Kiểm soát tài liệu (`C.1`, `QTC-KSTLHS`): PTBP → ĐDCL → GĐ duyệt; TKISO phát hành và thu
hồi; GĐ duyệt huỷ hồ sơ. Uỷ quyền điện tử cho CM/Admin, phát hành/thay thế và lưu trữ/huỷ
vẫn là quyết định mở; việc publish checklist pháp lý trong sản phẩm không chứng nhận toàn
bộ quy trình QTC. 11 tiêu chí chấm điểm cá nhân trong `NS2-M01` khác 11 vị trí KPI của PRD;
mức giữ lại 5% trong hợp đồng mẫu không phải công thức cảnh báo tiến độ.

Thư mục Drive theo PRD v2 mục 7. Mỗi `ProjectDocumentCategory` (trừ `Unclassified`) có một
thư mục. Các đường dẫn dưới đây chỉ là mặc định (`GoogleDriveFolderOptions` và cột trong
`google_drive_credentials`); quản trị viên sửa được tất cả trong Cài đặt Drive, không nơi nào
trong mã được phụ thuộc vào giá trị đường dẫn:

| Category | Đường dẫn |
|---|---|
| Survey | `01_CoHoi_BaoGia/01_KhaoSat` |
| CrmPreDesign | `01_CoHoi_BaoGia` |
| DesignConcept | `03_ThietKe/01_Concept` |
| DesignBasic | `03_ThietKe/02_CoSo` |
| DesignShopDrawing | `03_ThietKe/04_ShopDrawing` |
| LegalPermits | `04_PhapLy` |
| ConstructionAcceptance | `05_ThiCong/03_ChatLuong_NghiemThu` |
| Procurement | `06_CungUng` |
| FinanceContracts | `02_HopDong` |
| DesignIfc | `03_ThietKe/03_ChiTiet_IFC` |
| ConstructionPreparation | `05_ThiCong/01_ChuanBi` |
| ConstructionDiary | `05_ThiCong/02_NhatKy_BaoCao` |
| Hse | `05_ThiCong/04_ATLD_HSE` |
| QuantitySurvey | `05_ThiCong/05_QS_KhoiLuong` |
| Finance | `07_TaiChinh` |
| Handover | `08_BanGiao_BaoHanh` |

Migration `SwitchDriveFoldersToPrdV2` bỏ binding cũ mà không di chuyển tệp vì chưa có dữ liệu
production. Sau khi khách dùng Drive thật, đổi topology phải có migration đảo ngược được (tắt
sync, xả claim, kiểm kê binding, xử lý xung đột, di chuyển/rebind, kiểm checksum); đổi cấu
hình không di chuyển file cũ.

Ranh giới import:

- **Tiến độ:** profile parser có phiên bản và preview trước khi lưu; giữ hash file, ID
  dòng/task nguồn, tên, cấp, thời lượng, ngày kế hoạch, milestone, predecessor (quan hệ,
  lag), lịch, ràng buộc, baseline. Từ chối cha/predecessor thiếu, vòng, ngày/thời lượng
  sai, ID trùng, kết thúc trước bắt đầu. Import tạo phiên bản Draft; ban hành là bước
  riêng; import lại cùng file idempotent; file đổi tạo phiên bản mới, không ghi đè tiến độ
  thực tế.
- **Workbook BOQ:** nhận diện mọi sheet (kể cả ẩn) theo thứ tự; phân loại sheet bằng
  mapping người dùng duyệt; chỉ đọc kết quả công thức đã lưu và báo thiếu/cũ thay vì tính
  lại; chuẩn hoá sau preview; validate theo ô; đối chiếu tổng chi tiết với tổng hợp; lưu
  hash, người import, thời điểm, phiên bản mapping và kết quả từng dòng; chỉ tạo Draft sau
  khi xác nhận, BOQ đã duyệt không đổi khi import lỗi hay dở dang. Giới hạn dung lượng,
  số sheet/dòng, công thức, macro và thời gian xử lý phải cấu hình rõ, có thông báo bốn
  ngôn ngữ.

---

## 16. Frontend

- API gọi qua module có kiểu trong `src/services/`: `authApi.ts`, `contentApi.ts`;
  `adminApi.ts` là facade tương thích phía trên các client `services/admin/*Api.ts` và
  kiểu trong `services/admin/types/`. Mở rộng client của tính năng, không phình facade;
  client chuyên biệt như `rbacApi.ts` vẫn là nguồn chuẩn.
- Vị trí: tab chi tiết hợp đồng `pages/admin/contracts/`; gói công việc
  `pages/admin/work-packages/`; form và panel cung ứng
  `pages/admin/procurement/components/`. Nghiệp vụ nằm trong hook/client, trình bày ở
  view.
- Giao diện chính thức là **light** (chủ sản phẩm xác nhận). Dùng token ngữ nghĩa
  (foreground, surface, border, primary), không dùng class slate/white cố định; khung
  dark token không phải theme đã giao.
- Nhãn: một control dùng `FieldScope` với `Label` và Input/Textarea/SelectTrigger/
  SearchableSelect; có sẵn id thì dùng `htmlFor`/`id`. `FieldControl` chỉ để bọc control
  native/tuỳ chỉnh. Mỗi dòng lặp có scope riêng; không lấy placeholder làm tên truy cập;
  hint của picker không đè nhãn. `npm run check:a11y` kiểm liên kết nhãn.
- `useConfirm` cho xác nhận đơn giản; xoá aggregate dùng `DeletionImpactDialog`.
  `useUiError` giữ lý do validate/xung đột an toàn từ server, dịch lỗi mạng, ẩn lỗi nội bộ.
  403 hoặc 404 không kèm lý do hiện thành câu nói rõ là thiếu quyền hoặc ngoài phạm vi xem.
- Màn hình không gọi API mà người xem chắc chắn bị từ chối. Quyền cấp toàn cục thì kiểm
  bằng `has(...)`. Quyền theo từng bản ghi do server trả trong lượt đọc chi tiết:
  `canManage`, `canAssignWork` (Dự án), `canReadProject` (gói công việc),
  `canSubmitReviews`, `seesWholeDossier` (hồ sơ thiết kế), `hasSignedContract` (tiến độ CM).
  Cờ chỉ để vẽ giao diện; server vẫn kiểm quyền ở từng API.
  Tải file lỗi đọc JSON Blob có giới hạn qua helper dùng chung.
- Danh sách hiển thị phân trang theo tổng thật (`ListPagination`, `useListPage`,
  `useDebouncedValue`, `useRequestGuard` bỏ response cũ). `collectLookupPages` chỉ dùng
  cho option tham chiếu: đi hết trang server, nhận `total`/`totalCount`, từ chối kết quả
  thiếu.
- Ô chọn người lấy danh bạ qua `adminApi.getPeopleDirectory()` →
  `GET /api/users/directory?role=&skip=&take=` (tối đa 100/trang, sắp theo tên), quyền
  `people.directory.view`, không dùng `GET /api/users` (`users.view` là quyền quản trị
  người dùng). Kết quả có tên, email, vai trò, phòng ban, `isActive`; không có số điện
  thoại; không gồm tài khoản website (`USER`). Người đã nghỉ vẫn có trong danh bạ với
  `isActive = false` để hiện tên ở phân công cũ; API ghi từng màn vẫn từ chối giao mới.
  Quyền được cấp một lần (`RbacSeeder.GrantPeopleDirectoryToBusinessRoles`) cho mọi vai
  trò nghiệp vụ và mẫu quyền nhóm phòng ban; quản trị viên thu hồi thì giữ nguyên.
- Link tài liệu không chèn thẳng vào anchor: qua `src/lib/url.ts` (chỉ nhận đường dẫn
  bắt đầu một `/` hoặc URL HTTP(S)).
- Xuất CSV qua `src/lib/exportCsv.ts` và `AdminExportButton.tsx` (UTF-8 BOM, vô hiệu hoá
  tiền tố công thức). Xuất phải giữ bộ lọc và thứ tự, đủ toàn bộ kết quả, tắt khi không có
  dòng. Danh sách nhỏ xuất dữ liệu đã tải; danh sách vừa có thể lấy hết trang; dữ liệu lớn
  hoặc cần phân quyền/audit dùng endpoint backend (ví dụ
  `GET /api/as-built-documents/export`, `GET /api/handover-records/export`).
- Khi mở lại trang cần đăng nhập hoặc `/login`, SPA gọi `GET /api/users/me` trước khi hiện
  biểu mẫu. Phiên còn hiệu lực đưa người dùng về địa chỉ đã lưu, gồm cả chuỗi truy vấn
  và phần sau dấu `#`. Nếu không có địa chỉ, SPA mở `/admin` hoặc `/profile`.
- `src/lib/api.ts` lấy mã từ cookie mỗi lần gửi, kể cả sau khi tải các phần tệp.
  Khi nhận `401`, Axios gia hạn và gửi lại yêu cầu một lần. Các bước đăng nhập,
  xác thực hai lớp, gia hạn, đăng xuất và quên mật khẩu không chạy lại.
  Yêu cầu gửi lại giữ khóa chống trùng và mã phiên tải tệp. Yêu cầu đã hủy dừng hẳn.
- Các yêu cầu trong một thẻ chờ cùng một lần gia hạn. `src/lib/session.ts` dùng
  `navigator.locks` để các thẻ lần lượt đọc lại cookie và dùng cặp mã đã đổi.
  Nếu thiếu Web Locks, mỗi thẻ vẫn kiểm tra cookie trước và sau khi gọi API,
  nhưng hai thẻ có thể cùng gửi mã cũ. Lỗi mạng hoặc `5xx` giữ phiên để thử lại.
  Khi máy chủ từ chối gia hạn, SPA xóa phiên và chuyển về `/login`.
  Khi thẻ hiện lại, SPA kiểm tra cookie để nhận biết đăng xuất hoặc đổi tài khoản.
- SPA không lưu mã làm mới trong JavaScript. Phiên tạo trước thay đổi này gửi mã cũ
  một lần rồi xóa cookie cũ. Máy chủ đặt thêm
  cookie đánh dấu `nicon_session`; SPA chỉ gia hạn ngầm khi có cookie này, và xóa nó khi
  đăng xuất.
- Nút theo một quy tắc: không có quyền thì không vẽ; có quyền nhưng bản ghi không cho dùng thì vẽ xám kèm lý do (`components/admin/BlockedNote.tsx`, khóa `common.blocked.*`). Áp dụng cho báo giá (`lib/quoteActions.ts`), cơ hội, hợp đồng, phụ lục, dự án, phiếu đánh giá thiết kế, VO, gia hạn tiến độ, nghiệm thu, nhật ký, phiếu BCH, QA/QC và QS. Các màn duyệt theo chuỗi khác chỉ vẽ nút cho người được chọn và ghi tên người đang giữ bước.

| Lệnh | Mục đích |
|---|---|
| `npm run dev` / `build` / `build:dev` / `preview` | Dev server, build production/dev, xem bản build |
| `npm run lint`, `npm run check:a11y` | ESLint, kiểm nhãn |
| `npm run format`, `format:check` | Định dạng |
| `npm run test:unit` | Kiểm thử helper |
| `npm run test:e2e` | Playwright |

---

## 17. Kiểm thử

### 17.1 Phân tầng

| Tầng | Chứng minh | Không chứng minh |
|---|---|---|
| Unit (`nihomebackend.tests`) | Logic, validate, công thức, ngưỡng, mapping | HTTP, quyền, persistence |
| Integration (`nihomebackend.integration.tests/Controllers`) | Status code, model binding, phân quyền, middleware, persistence, trạng thái không đổi khi từ chối | Ràng buộc SQL, khoá, rollback (EF InMemory) |
| SQL Server (`NICON_SQL_TEST_CONNECTION`) | Chỉ mục duy nhất, ghi đồng thời, rollback và chuyển dữ liệu. Mỗi bài chạy trên cơ sở dữ liệu riêng (`Nicon*Test_<GUID>`). | |
| Browser E2E (`nihomeweb/e2e/smoke`) | Render, luồng người dùng, wiring trên stack Compose | Request API thuần trong Playwright không phải bằng chứng thao tác UI |

Job integration của CI kiểm tra báo cáo TRX để xác nhận các bài `MaterialSampleLinesMigrationTests`
đã chạy và đạt trên SQL Server (Implemented, #842).

Drive, email và quyền sở hữu ngoài chỉ chứng minh được trên dịch vụ đã cấu hình; mock
không chứng minh truyền tải. Ghi kết quả chạy và blocker ở task/PR hoặc artifact, không
thêm báo cáo có ngày vào `docs/`. Mỗi luồng cần thử sai role/dự án/owner, field sai, nhảy
trạng thái, thiếu lý do, version cũ, replay idempotent, payload xung đột, và đổi phụ thuộc
sau khi form đã tải; browser kiểm lỗi/rỗng/đang tải/thử lại, giữ dữ liệu form, bàn phím,
mobile/tablet, bản dịch và dữ liệu sau reload.

```bash
dotnet test nihomebackend.tests/nihomebackend.tests.csproj
dotnet test nihomebackend.integration.tests/nihomebackend.integration.tests.csproj
```

Chạy trong container .NET 8 SDK (backend Compose chỉ mount `nihomebackend/`). Cả hai
project test loại `**/TestResults/**` khỏi MSBuild; giữ regression trong thư mục test được
track.

### 17.2 Browser E2E

```bash
docker compose up -d --build
cd nihomeweb
E2E_SQL_CONTAINER=nihome31042025-sqlserver BASE_URL=http://localhost:5043 npx playwright test
CI=1 BASE_URL=http://localhost:5043 npx playwright test --shard=1/3   # tái hiện shard CI
```

- CI chạy cho mọi pull request (kể cả PR chồng) và push lên `main`; chia ba shard (`--shard=n/3`) chạy song song
  trong một job trên một stack Compose (`docker-compose-e2e-shards.yaml`): một SQL Server, ba
  backend (cổng 5043 đến 5045), mỗi backend một database `NihomeDB1..3` và một hộp thư (cổng 8025
  đến 8027). Mỗi shard một worker vì spec thay đổi dữ liệu seed và RBAC/cấu hình, nên ba shard
  không dùng chung database. Đặt `PLAYWRIGHT_REPORT_DIR` và `PLAYWRIGHT_OUTPUT_DIR` riêng cho
  từng shard chạy cùng lúc.
- Spec có fixture SQL bắt buộc `E2E_SQL_CONTAINER` (không có mặc định, tránh ghi nhầm vào
  database dev dùng chung).
- Luồng Design duyệt bằng chứng cần Google Drive đã kết nối; nếu chưa, spec báo skip.
  Skip không phải bằng chứng Drive chạy đúng.
- Kiểm điều hướng phải xem nội dung trang đích, không chỉ URL. Test lịch sử BOQ trên mobile
  có timeout 90 giây vì chờ hai lượt worker email.
- Output Playwright để ngoài thư mục frontend (ví dụ `--output=/tmp/...`) để watcher không
  restart backend. Spec tiêu biểu: `admin-asbuilt.spec.ts`, `admin-handover.spec.ts`,
  `crm-business-pipeline.spec.ts`, `construction-handover-pipeline.spec.ts`,
  `rfq-business-pipeline.spec.ts`.

### 17.3 E2E gửi email qua hộp thư giả lập

```bash
BUILD_SHA=$(git rev-parse HEAD) docker compose \
  -f docker-compose.yaml -f docker-compose-e2e.yaml up -d --build
cd nihomeweb
BASE_URL=http://localhost:5043 MAIL_SINK_URL=http://127.0.0.1:8025 \
  E2E_SQL_CONTAINER=nihome31042025-sqlserver \
  npx playwright test e2e/smoke/direct-contract-from-opportunity.spec.ts \
  e2e/smoke/quote-email-delivery.spec.ts
```

Dùng người nhận `example.test`, không bao giờ dùng SMTP production. Xem chậm:
`PLAYWRIGHT_SLOW_MO=1500` với `--headed --workers=1`. Xong thì khôi phục backend bằng
`docker compose up -d --force-recreate nihomeBackend`, rồi
`docker compose -f docker-compose.yaml -f docker-compose-e2e.yaml stop smtpSink` và
`... rm -f smtpSink`. Job CI `e2e` đặt
`COMPOSE_FILE=docker-compose.yaml:docker-compose-e2e.yaml` và `MAIL_SINK_URL`.

### 17.4 Kiểm tra tĩnh và thủ công

```bash
docker exec nihome31042025-backend dotnet format --no-restore --verify-no-changes   # container có SDK
cd nihomeweb && npm run lint
python tools/translation_keys/check_translation_keys.py
python -m unittest discover -s tools/translation_keys -p "test_*.py"
```

- Container chạy `dotnet format` cần `shm_size` 1 GB (mặc định 64 MB làm Roslyn crash
  `AccessViolationException`); đổi `shm_size` phải recreate bằng
  `docker compose up -d --no-deps nihomeBackend`.
- Script translation quét key ở frontend/backend và key từ seed notification, master data,
  RBAC, kiểm đủ bốn ngôn ngữ và kiểm key khai báo trùng trong các file seed (mỗi key chỉ một lần). Thiếu key hoặc
  trùng key trả exit `1`, lỗi đọc trả `2`; job CI `translations (missing keys)` đăng bảng lên
  GitHub Job Summary. Key dựng từ giá trị lúc chạy, như `t(`prefix.${item.action}`)` với `action` do server ghi,
  chỉ kiểm được tiền tố; muốn kiểm từng giá trị, đặt dòng `// translation-keys: prefix.` ngay trên enum hoặc
  `static class` các `const string` của backend (xem `ProjectHistoryEntity`) và để mã ghi dùng đúng các hằng đó.
  Tool kiểm mọi `prefix + giá trị` có đủ bốn ngôn ngữ. Không viết test .NET để kiểm key thiếu: tool và CI lo.
- Smoke thủ công: đăng nhập `SUPER_ADMIN` tại `http://localhost:5043/login`, đi qua
  `/admin/construction/asbuilt` (tạo, lọc, xuất `as-built-documents-YYYY-MM-DD.csv`, trình,
  duyệt, khóa, lưu trữ) và `/admin/construction/handover` (tạo, readiness, hoàn thành cần người
  ký, mở lại, `409` khi sửa đồng thời, xuất CSV đủ dòng). Tài khoản `SALE` phải bị chặn;
  nếu không, kiểm role được gán trong database lâu năm trước khi báo lỗi.
- Sau sửa cuối, chỉ chạy nhóm test liên quan, không mặc định full suite. Thiếu môi trường
  thì ghi Not Run, không lấy kết quả cũ thay thế. Thay đổi chỉ tài liệu không cần khởi động
  Docker hay chạy test code.

---

## 18. Triển khai

### 18.1 Môi trường dev

`docker compose up --build -d`; backend 5043, SQL 1433 (`sqlserver_data`). Kiểm
`/api/system/health` có `buildSha` đúng revision.

### 18.2 Checklist production

1. Đổi mọi mật khẩu mặc định; đổi hoặc tắt tài khoản seed.
2. Xoay khoá ký JWT.
3. `ASPNETCORE_ENVIRONMENT=Production`; không bật Swagger bằng cách chuyển sang
   Development.
4. CORS chỉ cho domain frontend production; đặt `AllowedHosts` là tên miền production.
5. Dùng secrets manager cho credential database, SMTP, JWT. Bật HTTPS.
6. Không dùng `sa`; tạo user SQL riêng quyền hạn chế.
7. Thu thập log JSON (mỗi dòng một object) và giám sát.
8. Review script migration; startup tự chạy `Database.Migrate()` và seed.
9. Build bằng `auto-deployment.sh` → `deployment-config/output/publish-release.zip`
   (backend + SPA cho IIS, kèm `web.config`). `NIHOMEWEB_DIST_PATH` ghi đè thư mục SPA;
   thư mục không tồn tại thì startup lỗi.
10. Job publish trên CI hiện chưa khai báo phụ thuộc vào build, test, E2E và security;
    kiểm các job đó đã qua trước khi dùng artifact.
11. Kiểm font PDF: trên IIS cài Arial, Microsoft YaHei, Meiryo cho tài khoản application
    pool hoặc đặt các biến `NIHOME_PDF_FONT_*` (và `_INDEX` cho TTC).
12. Ghi revision/`buildSha` và phiên bản migration khi deploy; smoke rồi UAT với NICON.
13. Giới hạn body của IIS: request filtering mặc định chặn body trên 30,000,000 byte
    (~28,6 MB) trước khi tới ứng dụng. `nihomebackend/web.config` (được `dotnet publish`
    giữ lại) và `auto-deployment.sh` (chèn vào `deployment-config/web.config` nếu thiếu)
    đặt `requestLimits maxAllowedContentLength="4294967295"` (~4 GB, mức tối đa của IIS);
    giới hạn thật theo từng module nằm ở **Cài đặt**. Nếu Plesk/IIS đặt Request Filtering
    ở cấp server thấp hơn thì phải nâng ở đó. Tệp trên ~4 GB cần tải theo phần.
14. Cài đặt hiệu năng cho khoảng 100 người dùng cùng lúc (Plesk/IIS):
    - Application pool: `Idle Time-out` = 0, `Start Mode` = `AlwaysRunning`; site: `Preload Enabled` = bật
      (cần tính năng Application Initialization). Nếu không, pool tắt sau 20 phút không có request và các
      worker nền (nhắc việc, email duyệt, KPI, đồng bộ Drive) dừng theo.
    - `Maximum Worker Processes` = 1 (in-process chỉ chạy một tiến trình). Không đặt giới hạn bộ nhớ riêng thấp
      để pool không recycle liên tục.
    - SQL Server: đặt `max server memory` để chừa RAM cho `w3wp`. Bản Express chỉ dùng tối đa 1 GB bộ nhớ đệm.
    - Bật Static Content Compression và Dynamic Content Compression; thêm `application/json` vào dynamic types.
      `web.config` đã bật `urlCompression`.
    - `logs\stdout` không tự xoay vòng; xoá tệp cũ định kỳ. `web.config` không còn ghi log TRACE của module;
      cần đọc lỗi khởi động thì thêm lại `debugFile` và `debugLevel` cho đúng một lần chạy lỗi.
    - Quyền của từng người dùng được lưu đệm trong bộ nhớ tối đa 60 giây (`CachedPermissionService`). Mọi lần lưu
      đổi vai trò, quyền, trạng thái người dùng hoặc thành viên dự án xoá bộ đệm ngay. Hai tiến trình chồng nhau
      lúc recycle có thể lệch tối đa 60 giây.

### 18.3 Google Drive trên IIS

**Sức khoẻ tệp.** `ProjectDriveSyncProcessor.VerifyDriveFilesAsync` (`ProjectDriveFileHealth.cs`) chạy trong vòng worker,
mỗi lượt tối đa 10 tài liệu đến hạn theo `DriveCheckedAt` và cài đặt `FileCheckIntervalHours` (ADMIN, 1–168, mặc định 6).
Nó chỉ đổi `SyncStatus` sang `Missing` hoặc `Damaged` (lý do là khoá dịch `operationalProjects.documents.driveProblem.*`
trong `SyncError`) và trả về `Synced` khi tệp lành lại; **không** xoá bản ghi và không ghi gì lên Drive. Chỉ chạy khi thư
mục gốc ghi được; lỗi tạm thời/kết nối dừng lượt, lỗi như 403 giữ nguyên trạng thái. So checksum (`sha256Checksum`) chỉ áp
dụng cho tệp ngoài thư mục đang liên kết (trong thư mục liên kết, đối soát hai chiều quyết định); tệp 0 byte luôn là
`Damaged`. Bản tạm trên host chỉ bị xoá sau khi Drive xác nhận tệp còn và không ở thùng rác. `ProjectDriveFolderService.EnsureAsync`
từ chối thư mục đã liên kết nhưng bị xoá (`MissingSince`); `RepairTreeAsync` (nút trên trang dự án) bỏ binding hỏng rồi tạo
lại. API: `POST .../documents/{id}/verify` (503 `DRIVE_CHECK_UNAVAILABLE`), tải nội dung trả 409 `DRIVE_FILE_MISSING`.
Mọi chỗ coi `Synced` là bằng chứng hợp lệ tự loại `Missing`/`Damaged`; xoá cứng xử lý hai trạng thái này như `Synced`.

Đồng bộ tài liệu dùng Google Drive API v3 với OAuth user. Toàn bộ cấu hình nghiệp vụ ở
**Settings > Google Drive**, lưu trong dòng `google_drive_credentials`; client secret và
refresh token được mã hoá bằng Data Protection, chỉ ghi, không bao giờ trả qua API.
Không đưa giá trị OAuth vào config trong git, log hay ảnh chụp. Không có cấu hình thì coi
như tắt, worker không gọi Drive. Drive settings cố ý không đọc từ `appsettings.json` hay
`GoogleDrive__*`; chỉ đường dẫn key ring nằm ở hạ tầng.

Tạo OAuth credential: trong Google Cloud Console bật **Google Drive API**; Auth Platform
audience External (khi Testing, thêm tài khoản sở hữu thư mục làm test user); chỉ scope
`https://www.googleapis.com/auth/drive`; tạo client **Web application** (Desktop không
dùng được); đăng ký đúng callback, ví dụ
`https://nicon.example.com/api/site-settings/google-drive/oauth/callback`; lấy
`<FOLDER_ID>` của thư mục gốc. Không tạo refresh token thủ công. Trước khi dùng thật, đưa
app sang Production rồi kết nối lại một lần: app External ở trạng thái Testing nhận refresh
token [hết hạn sau 7 ngày](https://developers.google.com/identity/protocols/oauth2#expiration)
khi xin scope Drive (hoặc dùng loại Internal với Google Workspace).

Sau khi giải nén gói trên IIS:

1. Đặt `DataProtection:KeysPath` (hoặc `DataProtection__KeysPath`) tới thư mục bền, ví dụ
   `D:\NiconSecrets\DataProtection-Keys`, chỉ application pool và admin có quyền Modify.
   Mất key ring thì secret trong SQL không giải mã được, phải nhập lại secret và kết nối
   lại.
2. Người có `system.settings.manage` nhập OAuth client, callback, đường dẫn trả về nội bộ,
   thư mục gốc, `InstanceId` (ổn định, duy nhất mỗi môi trường), tên ứng dụng, đường dẫn
   các thư mục nghiệp vụ, chế độ tương thích, chu kỳ polling, chính sách đồng bộ xoá và
   trạng thái bật. Để trống secret thì giữ secret cũ; đổi client ID/secret xoá kết nối hiện
   có.
3. Bấm **Connect Google Drive** (popup; callback kiểm state, PKCE, quyền admin và quyền ghi
   thư mục gốc). Kiểm trạng thái `Connected`, upload thử. Cấu hình có hiệu lực ngay, không
   cần recycle. `POST /api/site-settings/google-drive/test` (quyền `system.settings.manage`)
   trả tài khoản, thư mục gốc, `isSharedDrive`, `canAddChildren`; lỗi cấu hình hoặc quyền
   trả `400` với mã `DRIVE_NOT_CONNECTED`, `DRIVE_INVALID_ROOT`,
   `DRIVE_RECONNECT_REQUIRED` hoặc `DRIVE_TEST_FAILED`, không trả secret.

| Trạng thái | Nghĩa |
|---|---|
| `Connected` | Đã xác thực, thư mục gốc tồn tại và được thêm file |
| `ReadOnly` | Thấy thư mục nhưng không được thêm |
| `InvalidRoot` | `RootFolderId` không phải thư mục, nằm trong thùng rác hoặc Google trả 404 |
| `ReconnectRequired` | Cần admin: refresh token thiếu, hết hạn, bị thu hồi hoặc không giải mã được; chính sách Workspace, 401 |
| `ConfigurationError` | Cần admin: `invalid_client`/`unauthorized_client`, hoặc lỗi kiểm tra không tự hết (Drive API chưa bật, thiếu scope, lỗi chưa phân loại) |
| `Unavailable` | Chỉ lỗi `Transient`; trang tự kiểm tra lại mỗi 30 giây |

`GoogleDriveFailure.Classify` chia lỗi thành ba loại, dùng chung cho trạng thái và worker:
`Transient` (timeout, mạng, 408/429/5xx, giới hạn tần suất) thử lại sau 1 phút;
`Connection` (cấu hình, credential hoặc `storageQuotaExceeded`) thử lại sau 5 phút; cả hai
không tính lượt. `Permanent` (còn lại, gồm mất tệp nguồn) tính lượt, quá ba lần thì
`Failed` và báo Admin một lần. Khi kiểm tra kết nối gặp lỗi `Connection`/`Permanent`, thư
mục gốc không ghi được, hoặc một tệp lỗi `Connection`, worker báo Admin "Google Drive đã
ngừng đồng bộ" tối đa một lần mỗi 24 giờ (dò theo thông báo đã lưu); không báo khi không
còn refresh token hoặc lỗi `Transient`.

- `FrontendReturnUrl` phải là đường dẫn nội bộ `/admin/` (không backslash, fragment, ký tự
  điều khiển), mặc định quay về `/admin/settings?tab=drive`.
- Chỉ **Disconnect** hoặc lưu cấu hình đổi Client ID/Secret mới xoá refresh token. Đổi tài
  khoản dùng **Switch Google account**: token cũ chỉ được thay khi đăng nhập mới thành công
  và chỉ bị thu hồi (best effort) khi hai email đã biết và khác nhau. **Disconnect** xoá
  credential local trước khi yêu cầu Google thu hồi; thu hồi lỗi thì admin nhận hướng dẫn
  thu hồi tay. Kết nối thành công đưa mọi tài liệu `Failed` về `Pending`.
- Đổi topology khi đã có binding: lưu tắt đồng bộ, chờ hết `Processing`, lưu thư mục gốc/
  định danh/đường dẫn mới khi vẫn tắt, rồi bật lại ở lần lưu riêng. Server từ chối đổi
  topology khi đang xử lý hoặc binding đang bật. File cũ trên Drive không tự di chuyển.
  Bản nâng cấp từ cấu hình cũ khởi động ở trạng thái tắt; admin nhập lại và kết nối lại
  trong cửa sổ bảo trì.
- Chính sách xoá: **Web → Drive** mặc định tắt (xoá trên web giữ file và thư mục Drive);
  bật thì xoá tài liệu đưa replica đã xác minh vào thùng rác Drive, xoá aggregate chỉ xoá
  item qua kiểm sở hữu. **Drive → Web** mặc định bật (file Drive mất thì đánh dấu bản ghi
  đã xoá). Cả hai nằm trong plan xoá aggregate. Chia sẻ/đồng bộ quyền Drive tắt cho tới khi
  IT cung cấp mapping nhóm được duyệt.
- Upload tay bắt buộc `Idempotency-Key`; fingerprint tính trên field và byte file (không
  theo boundary), nên retry cùng ý định tạo tối đa một dòng catalog và một file Drive.
  Form giữ key khi lỗi, đổi key khi đổi file, category hoặc dự án. Scope dự án kiểm trước.
- Mỗi tài liệu tối đa ba lần claim lỗi `Permanent` mỗi vòng; **Retry** (kể cả sau lần ba)
  reset vòng. Đang `Processing` thì không retry hay xoá được. Đồng bộ tắt hoặc thư mục gốc không
  ghi được thì không claim, không tốn lượt. Ứng dụng dừng giữa chừng thì lease hết hạn tiếp
  tục đúng lần thử đó. Upload sidecar cũ có heartbeat 5 phút; mất claim thì huỷ request
  Drive, generation fencing chặn hoàn tất cũ; file trùng replica key và generation do race
  được đưa vào thùng rác, giữ bản SQL đang trỏ.
- Docker dev: lưu cấu hình qua UI với callback loopback, key ring nằm ở volume
  `data_protection_keys`; áp dụng bằng
  `docker compose up -d --build --force-recreate nihomeBackend`.

**Quyền thư mục theo đội dự án.** `ProjectDriveSyncService` chạy hai vòng riêng cho tệp và quyền, mỗi vòng dùng phạm vi DI riêng.
`ProjectDriveAccessSync` bắt đầu đối chiếu mỗi 5 phút hoặc khi có dòng đến hạn. Mỗi lượt có quỹ khoảng 1 phút,
xử lý từng Dự án và xóa change tracker sau mỗi Dự án. `DriveAccessPosition` giữ vị trí và việc thử lại còn dở trong bộ nhớ.
Thu hồi đã có mã quyền và đến hạn chạy trước khi cấp, kể cả khi hết quỹ. Hệ thống kiểm tra lại hạn thu hồi trước khi cấp.
Kiểm tra lệnh cấp chưa rõ kết quả của người đã rời đội chờ đến hạn và dừng khi hết quỹ.
Dự án gặp lỗi có thể thử lại sau 5 phút. `ProjectDriveAccessLock` giữ khóa theo Dự án trong một tiến trình
khi đối chiếu quyền, kiểm quyền trước khi đẩy tệp hoặc chuyển tệp. Bước truyền nội dung diễn ra sau khi nhả khóa.
Lượt cấp xét cả tài liệu còn chờ đồng bộ. Khóa này không chặn thao tác trực tiếp trên Drive hoặc trên tiến trình khác.
Công tắc `SyncFolderAccess` nằm trong
`google_drive_credentials` (ADMIN, mặc định tắt). Lượt đối chiếu chỉ chạy khi thư mục gốc ghi được. Người đủ điều kiện:
quản lý dự án và thành viên toàn dự án đang hiệu lực, có quyền `operations.projects.view`; một thư mục chỉ cấp khi
`ProjectDocumentService.ReadScopeAsync` cho phép mọi danh mục và mọi tài liệu (kể cả đã xóa) của cây thư mục đó, không có thư mục con lạ, và email thuộc tên miền
công ty. Trạng thái dòng: `Granting` (ghi trước khi gọi Drive), `Granted`, `External` (quyền có sẵn, không phải của hệ
thống), `Revoking`, `StillEffective`, `Failed`. Lỗi theo `GoogleDriveFailure`: tạm thời chờ 1 phút, kết nối 5 phút, lỗi
vĩnh viễn khi cấp dừng sau 3 lần, thu hồi thử mãi. Lỗi liệt kê thư mục không mở lại lệnh cấp đã hết lượt.
Trước khi đẩy hoặc chuyển tệp, hệ thống đọc các thư mục cha từ metadata trên Drive và kiểm tra quyền hệ thống đã cấp.
Bước này bỏ qua khi công tắc tắt và không còn dòng `Granting`, `Granted` hoặc `Revoking`. Tệp chờ nếu chưa thu hồi được
quyền cần gỡ: tài liệu ở `Pending` với `operationalProjects.documents.driveProblem.waitingAccessRevoke`. Chưa xác minh
được cây thư mục hoặc gặp thư mục thuộc dự án khác thì tài liệu ở `Pending` với `...driveProblem.folderMisplaced`, thử
lại sau 5 phút, phân loại trả 409 `DRIVE_FOLDER_MISPLACED`, và Admin được báo mỗi ngày một lần cho mỗi dự án. Cả hai
trường hợp không tốn lượt. Lỗi Drive tạm thời hoặc lỗi kết nối được báo đúng loại của nó. Nhật ký:
`drive.folder-access.grant`, `.revoke`, `.failed`, `.still-shared`, `.switch`. Cột `IdsBeforeGrant` giữ mã các quyền
có trên thư mục trước lần cấp đầu, để một quyền cấp tay không bao giờ bị nhận là của hệ thống.
Lệnh cấp chưa rõ kết quả của người đã mất quyền giữ dòng ở `Granting` với lý do `stillShared` nếu còn quyền Người xem chưa đối chiếu được mã, rồi thử lại sau 5 phút.
Hệ thống giữ dòng `Failed` với lý do `emailIsGroup` sau khi xác nhận quyền trực tiếp của nhóm đã mất và dùng dòng đó để chặn cấp lại cùng địa chỉ. Lượt đối chiếu xóa dòng này khi người dùng không còn hoặc đã đổi email.
Thư mục con được liệt kê một truy vấn cho cả dự án
(`ListSubfoldersAsync`). Gặp 404 khi thu hồi trên thư mục còn gắn với dự án thì dòng giữ chờ thu hồi với lý do `folderMissing`, thử lại theo
backoff và Admin được báo, vì Drive cũng trả 404 khi tài khoản mất quyền xem. Thư mục không còn gắn với dự án (đổi thư
mục gốc, hoặc dự án đã xóa) thì dòng được đóng; nếu không có `HardDeleteItem` loại `DriveFolder` đã hoàn tất cho nó (và không mang `drive_not_found`, mã ghi khi
Drive không tìm thấy mục lúc xóa), nhật
ký ghi ID thư mục và Admin được báo để gỡ tay.

API (dưới `/api/site-settings/google-drive`): `GET configuration` và `PUT configuration` có thêm `syncFolderAccess`;
`GET folder-access` (`system.settings.view`) trả các dòng cần xử lý với `reason` là một trong `emailDomain`,
`emailIsGroup`, `unknownSubfolder`, `permissionDenied`, `notFound`, `folderMissing`, `configuration`, `transient`,
`stillShared`, `revokePending`, `driveOff` (hai lý do cuối xuất hiện khi công tắc tắt hoặc Drive không dùng được; dòng
có `canRetry=false` thì không thử lại được, gồm mọi dòng `emailIsGroup`);
`POST folder-access/{id}/retry` (`system.settings.manage`) đưa dòng về hàng chờ, trả 204 hoặc 404.
"Drive không dùng được" gồm: tắt tích hợp, chưa kết nối, hoặc kiểm tra kết nối lỗi hay thư mục gốc không ghi được
(danh sách gọi Drive để kiểm tra khi có dòng quyền). Bảng xem trước khi xóa người dùng và Dự án liệt kê các quyền này,
nhưng không tính chúng vào plan token: worker tự thu hồi và xóa dòng, nên một lượt xóa đang chạy không bị dừng vì
"kế hoạch đã đổi".

| Danh mục thư mục | Quyền xem cần có (thành viên) |
|---|---|
| CrmPreDesign / Survey | `crm.opportunities.view` / `crm.surveys.view` |
| DesignConcept, DesignBasic, DesignShopDrawing, DesignIfc | `design.concepts.view`, `design.basic.view`, `design.shop.view`, `design.ifc.view` |
| LegalPermits | `permit.checklists.view` |
| ConstructionAcceptance | `construction.acceptance.view`, `construction.qa-qc.view` hoặc `construction.qs.view` |
| ConstructionPreparation | như ConstructionAcceptance, hoặc `construction.cm-preparation.view` |
| Handover | như ConstructionAcceptance, hoặc `construction.handover.view`, `construction.asbuilt.view`, `operations.complaints.view`, `operations.complaints.view.all` |
| ConstructionDiary / Hse / QuantitySurvey | `construction.diary.view` / `construction.hse.view` / `construction.qs.view` |
| Procurement | `proc.material-requests.view` hoặc `proc.resource-requests.view` |
| FinanceContracts, Finance | `finance.payments.view` |

Quản lý dự án được xét như trên web (thấy mọi danh mục), trừ bản PDF khóa vẫn cần quyền xem hồ sơ.

### 18.4 Dữ liệu demo

Seeder chỉ chạy ở Development: hai lead, năm khách hàng/dự án, sáu cơ hội, tám báo giá, sáu
hợp đồng, ba dự án thiết kế, hai khảo sát, hai gói thầu, đi từ concept trước hợp đồng tới
bàn giao. Chuỗi chính là Nhà máy may An Phú (KCN Quế Võ, hư cấu); Nhà máy cơ khí Hòa Bình
có hai RFQ, BOQ điện đã duyệt, vendor và báo giá cạnh tranh. Tên hiển thị không có tiền tố
`[SAMPLE]`; dữ liệu demo nhận diện bằng mã ổn định và marker nội bộ (`[SAMPLE_CONTRACT]`,
`[SAMPLE_DP]`), bản ghi con chỉ gắn vào dự án mẫu có marker. KPI mẫu có mục tiêu,
một kỳ đã khoá và một kỳ đang mở. Seed idempotent: chạy lại giữ số dòng và nội dung/trạng thái/quan hệ
admin đã sửa; thu nhỏ manifest không xoá dòng đã seed; backfill chỉ điền quan hệ còn thiếu
(Sales thuộc user SALE, dự án và thi công ưu tiên PM, tài liệu thiết kế ưu tiên `DEPT_HEAD` phòng Thiết kế
rồi ARCHITECT, pháp lý ưu tiên LEGAL_OFFICER). Khi có web root, seed tạo PDF giữ chỗ dưới
`wwwroot/files/capability/`, `files/contracts/`, `files/asbuilt/`. Mọi tên, số điện thoại,
email trong dữ liệu mẫu là giả.

---

## 19. Xử lý sự cố

| Triệu chứng | Kiểm tra |
|---|---|
| Backend không kết nối database | `docker ps | grep sqlserver`; connection string theo [4.1](#41-database). Health check Compose chỉ kiểm process SQL tồn tại, cần thử kết nối thật |
| Migration lỗi | Dùng SDK có `dotnet-ef` 8.x; `dotnet ef migrations list`; chỉ `remove` migration cuối chưa áp; sinh `script` để review |
| Lỗi CORS | `Frontend:AllowedOrigins` khớp chính xác giao thức và port; restart backend |
| Email không gửi | Cấu hình SMTP, mạng từ container tới SMTP, log MailKit; trạng thái `NeedsAction` ở `/admin/email-queue` (email nhắc hợp đồng: `NeedsReview` của hàng chờ riêng) |
| `401` khi đã đăng nhập | Token hết hạn → refresh; `Issuer`/`Audience` khớp; `ActiveKeyId` trỏ tới khoá có thật |
| Sửa code không có tác dụng / E2E chạy binary cũ | `BUILD_SHA=$(git rev-parse HEAD) docker compose up -d --build --force-recreate nihomeBackend`, kiểm `buildSha` trước khi chạy Playwright. Không xoá `sqlserver_data` |
| Đổi bản dịch không hiện | Cần data migration có guard giá trị cũ và restart backend (cache) |

---

## 20. Kế hoạch hoàn thiện theo yêu cầu NICON

### 20.1 Phạm vi và nguyên tắc

Kế hoạch phủ đủ 14 mục của
[baseline họp 03/10/2026](Nicon/MoMs/2026-10-06/NICON_Meeting_2026-10-03_Tom-tat-yeu-cau-moi.md),
đọc cùng `Nicon_BreakTask_v1.xlsx` và hiện vật khách hàng. Các xác nhận mới hơn được giữ:
hai đường tạo hợp đồng Upstream (16/10), BOQ cấu hình (17/10), phản hồi CM (18/10), bộ ISO
(20/10), uỷ quyền quyết định S-Curve (09/11). Không quay lại quy tắc đã bị thay, không coi
code hiện tại là quyết định mới.

- Mọi gói là **Target**; chỉ ghi **Partial** khi có bằng chứng một phần, nhánh chưa có
  người có thẩm quyền quyết giữ **Open decision**. Không đánh dấu **Implemented** từ kế
  hoạch, endpoint, menu hay file test chưa chạy.
- Đích bàn giao là luồng nghiệp vụ đầy đủ: dữ liệu, API có phân quyền, UI, tài liệu, seed
  và kiểm thử. Ưu tiên CRM + Thiết kế; sửa quyền và bảo toàn bằng chứng liên module trước.
- Không tự mở rộng sang ERP, tái tạo Excel tuỳ ý, import `.mpp` đầy đủ hay ACL Drive ngoài
  phạm vi NICON đã xác nhận. Đầu việc Target trong BreakTask (báo cáo tài chính/kho, chức
  năng chung) vẫn phải được map và xếp đợt, không âm thầm bỏ.
- Không tự đặt ngày hoàn thành hay effort khi chưa chốt đầu vào; đội phát triển và Product
  Owner phân bổ theo năng lực thực tế. Cột estimate/status của workbook không phải lịch cam
  kết.

### 20.2 Quyết định còn mở

Bảng dưới là câu hỏi đã từng nêu. Theo hiến pháp, Principle I, câu còn mở chốt theo quyết
định ủy quyền và ghi vào spec; phần chưa chốt nằm ở issue #867. Huỳnh Anh là đầu mối khách hàng;
CM/FA/Thiết kế xác nhận nội dung chuyên môn; IT xác nhận triển khai, Drive và lưu trữ. Mỗi
quyết định ghi người quyết, ngày/nguồn, phương án, tác động dữ liệu cũ và tiêu chí nghiệm
thu.

| Mã | Nội dung | Gói bị ảnh hưởng |
|---|---|---|
| Q-01 | Tiền hợp đồng theo nhóm việc; phân bổ khi một dự án có nhiều hợp đồng | ROOT-01, WORK-01, COMM-01 |
| Q-02 | Việc nội bộ không qua bước duyệt và là căn cứ cho phần quản lý đánh giá. Mặc định KPI gồm 70% định lượng và 30% quản lý đánh giá. Người có quyền cấu hình KPI đổi được tỷ lệ theo vị trí (`009-reports-kpi` FR-018). Mục tiêu và nguồn số liệu còn thiếu, cùng KPI cho các vị trí còn lại, theo issue #867. | WORK-01, REPORT-01 |
| Q-03 / Q-04 | Ai giao việc liên phòng; cơ cấu năm phòng, vị trí Cung ứng/Pháp lý; bộ quyền mẫu | RBAC-01, ROOT-01, WORK-01 |
| Q-05 | Quy ước mã dự án, chuẩn hoá, thời điểm được đổi/khoá | CRM-01 |
| Q-06 / Q-07 / Q-10 | Người nhận chỉ góp ý hay phải đồng thuận; CC mặc định; ranh giới Lead duyệt việc và Manager chốt giai đoạn | DESIGN-01, DESIGN-02 |
| Q-08 | Ai được xoá hồ sơ không đạt; hồ sơ đã trình khách; lưu giữ bằng chứng | SAFE-02, RBAC-01, DRIVE-03 |
| Q-09 | Permit áp dụng theo loại/quy mô, bắt buộc/miễn, phiên bản mẫu | LEGAL-01 |
| Q-11 | Màn Đội ngũ/Tiến độ; phạm vi WBS/lịch/baseline/import | DESIGN-03 |
| ISO / CM / FA | Ánh xạ quy trình → bước → form; mã thiếu/trùng; chứng từ theo gói Supply/Labour/Equipment/Mixed, tạm ứng | ISO-01, CM-01, FIELD-01/02, QS-01, FIN-01 |
| Duyệt / công thức | Ma trận duyệt MR/QA-QC/HSE/QS/VO; giá trị thực hiện; hạn mức BOQ; KPI còn thiếu (S-Curve dự án đã chốt theo uỷ quyền 09/11) | CM-01, SUPPLY-01, REPORT-01 |
| Hiệu lực duyệt | Huỷ/rút gói Finance có thu hồi duyệt không; thay đổi nào buộc duyệt lại | COMM-01, TENDER-01 |
| Nguồn báo cáo | Thu/chi thực tế, chi phí, P&L, kho theo kỳ; tìm kiếm toàn cục, lưu bộ lọc | FIN-02, REPORT-01, COMMON-01 |
| Chính sách tài liệu | Ai làm gì với tài liệu nào; lưu byte lịch sử; import vào hồ sơ; upload riêng IFC; migration Survey. Chia sẻ/ACL Drive giữ tắt | SAFE-01/02, DRIVE-02/03 |

Quy tắc đã rõ làm trước, không chờ cả bảng. Phần chưa chốt không được publish thành mẫu bắt
buộc hay âm thầm chọn mặc định. Không yêu cầu NICON gửi lại ISO/BOQ/MS Project đã nhận; chỉ
hỏi phần còn thiếu.

### 20.3 Thứ tự bàn giao

| Đợt | Gói | Điều kiện chuyển đợt |
|---|---|---|
| 0 | PLAN-01, ISO-01 (khảo sát) | Truy vết từng yêu cầu; tách lỗi, khoảng trống và quyết định mở; mỗi quyết định có người chịu trách nhiệm |
| 1 | SAFE-01/02/03, DRIVE-01, chặn của TENDER-01, QA-01 | Hết lỗ hổng đã biết về quyền, xoá bằng chứng, duyệt cũ, sửa kế hoạch đã kết thúc |
| 2 | RBAC-01, ROOT-01, WORK-01, CRM-01, COMMON-01 (khảo sát) | Một root dự án; phòng/role đúng quyết định; giao việc và notification đúng scope |
| 3 | DESIGN-01/02/03/04, DRIVE-02/03 | Luồng Cơ hội → Concept/Basic/Shop/IFC có bằng chứng, tài liệu đúng phiên bản |
| 4 | COMM-01, BOQ-01, TENDER-01 | Giá đầu vào → báo giá/Finance → hợp đồng; thầu có snapshot bất biến |
| 5 | LEGAL-01, ISO-01 (publish) | Permit/task/kích hoạt không trùng; form có nguồn và phiên bản được duyệt |
| 6 | CM-01, FIELD-01/02, SUPPLY-01, QS-01 | Gate khởi công, baseline, chuyển nguồn lực, QA/QC/HSE/QS duyệt độc lập |
| 7 | FIN-01/02, REPORT-01, COMMON-01 | Hồ sơ thanh toán hai chiều đủ ba phần; báo cáo có nguồn |
| 8 | MIG-01, RELEASE-01 | Rehearsal/rollback, tài liệu, demo, UAT NICON trên bản deploy xác định; không còn lỗi High/Critical |

Khảo sát đợt sau có thể chạy song song. Hợp đồng QS/Finance và template phải thiết kế thống
nhất trước. Phần Tài chính – Kế toán trước hợp đồng thuộc COMM-01. LEGAL-01 và IFC cấp bằng
chứng cho CM-01; baseline ban hành và BOQ thi công đã duyệt cấp hạn mức cho SUPPLY-01.
SAFE và DRIVE áp dụng xuyên suốt.

### 20.4 Các gói và tiêu chí hoàn thành

| Gói | Nội dung chính | Hoàn thành khi |
|---|---|---|
| PLAN-01 | Map từng mục MoM/BreakTask → vai trò, quy tắc, vòng đời, dữ liệu/API/UI → tiêu chí và test | Mỗi khoảng trống có gói xử lý, mỗi quyết định có người chịu trách nhiệm; BA duyệt cơ sở test trước QA |
| SAFE-01 | Phân quyền thống nhất: quyền + thành viên dự án + quyền nguồn cho tài liệu, Design, permit, task | Người được giao làm được; người ngoài dự án, đã hết hạn tham gia hoặc chỉ CC bị chặn; list/đếm/tải không lộ dữ liệu |
| SAFE-02 | Bảo toàn bằng chứng khi xoá, thay file, sửa/xoá từ Drive | Từ chối không đổi dữ liệu/file/lịch sử; hồ sơ đã duyệt không trỏ sang byte mới; mọi hard delete theo mục 7 |
| SAFE-03 | Duyệt gắn đúng nội dung: không lách `Pending`, duyệt cũ mất hiệu lực khi phạm vi/người/lịch đổi | Đúng một người duyệt độc lập; CC không duyệt; trả về có lý do; gate không nhận duyệt cũ |
| QA-01 | Đưa probe tái hiện vào regression; sửa test lỗi thời và fixture | Test hiện có pass trên source cuối; không sửa câu chữ để test xanh |
| RBAC-01 | Role/nhóm theo phòng, nhãn sửa được, phạm vi duyệt và xoá | Role mới nhận bộ quyền đúng; không nâng quyền hay reset role người dùng; DESIGN_LEAD không vô tình có quyền xoá cao nhất |
| ROOT-01 | Operational Project là root; Kinh doanh tạo, các phòng nhận workspace liên kết bằng ID | Không tạo lại khách/dự án theo phòng; không tự gắn việc vào hợp đồng đầu tiên |
| WORK-01 | Giao việc phòng ban/nội bộ: đúng người/phòng, lịch, WBS, phụ thuộc, tiến độ, KPI theo Q-02 | Không tạo trùng việc/notification; kết thúc assignment chặn thao tác cũ; notification có retry và link đúng |
| CRM-01 | Thứ tự Dự án/Cơ hội/Hợp đồng; Lead riêng, khoá sau convert; cá nhân không bắt mã số thuế; đổi mã có lịch sử | Validate ở FE và server; đổi mã đồng thời không mất liên kết; cả hai đường tạo hợp đồng Upstream hợp lệ |
| DESIGN-01 | Kinh doanh chuyển sang Concept trước hợp đồng; Manager điều phối, Lead chia và duyệt, người khác CC | Chuyển giao idempotent; tác giả không tự duyệt; người mất scope không xử lý được |
| DESIGN-02 | Trình nội bộ/khách: người nhận được chỉ định, tổng hợp, ghi quyết định khách, gate giai đoạn | Người nhận ngoài dự án chỉ mở đúng review; góp ý không thành duyệt; file đúng revision/hash |
| DESIGN-03 | Tiến độ và đội ngũ: WBS, ngày, người, phụ thuộc, lịch, critical path | Không làm phẳng PDF/MPP thành checklist; phân trang đủ dữ liệu trên 100 bản ghi; giao diện mobile/tablet |
| DESIGN-04 | Thầu phụ thiết kế, nhiều file mỗi giai đoạn, IFC tới Thi công | IFC chưa phát hành không dùng thi công; không mở dữ liệu NCC ngoài scope |
| DRIVE-01 | Độ tin cậy cấu hình: health khi giải mã lỗi, URL trả về an toàn, thứ tự đổi tên, chặn đổi topology khi đang xử lý | Phân biệt đúng các trạng thái kết nối; secret chỉ ghi; không log token |
| DRIVE-02 | Khởi tạo thư mục bền khi chuyển giao, upload mọi giai đoạn có kiểm checksum | Drive lỗi không rollback nghiệp vụ; retry không tạo trùng; kiểm thật trên Drive, không chỉ upload General |
| DRIVE-03 | Phủ tài liệu cho Tender, Finance, nhật ký/Punch, QA/QS | Module nguồn sở hữu vòng đời file; import Drive không tự thành bằng chứng Design đã duyệt |
| COMM-01 | Giá đầu vào, Finance đúng phiên bản báo giá/thầu, gate gửi/nộp | Sai mục đích, offer hết hạn/chưa duyệt, tự duyệt, nội dung cũ đều bị chặn; giá đầu vào không thành hạn mức BOQ thi công |
| BOQ-01 | Báo giá đơn giá/BOQ, phiên bản, tổng/VAT/chiết khấu; import workbook có preview, mapping, hash | Import lỗi không ghi dở; giữ file gốc; không hứa tính lại Excel tuỳ ý |
| TENDER-01 | Thư mời → kế hoạch phòng → hồ sơ/dự toán/Finance → nộp → kết quả | Snapshot tái dựng được lần nộp; khoá sau kết quả; nộp lại tạo lần mới, retry không trùng |
| ISO-01 | Map ISO thực tế thành form/checklist được duyệt, publish độc lập | CM/FA/NICON duyệt mapping; phiên bản đã publish bất biến; mẫu mới không sửa hồ sơ cũ |
| LEGAL-01 | Permit theo áp dụng (sau Q-09), PM phân công, chủ trì giao từng permit | Kích hoạt nguyên tử, không trùng permit/task; bằng chứng thiếu/hết hạn chặn gate |
| CM-01 | WBS/Gantt/lịch/S-Curve, tổ chức BCH, kế hoạch nguồn lực, Budget Baseline có phiên bản | Gate khởi công đủ điều kiện ở [13.3](#133-module-4-target-integration-contract); không ghi đè baseline đã ban hành |
| FIELD-01 | BCH thực hiện, CM review độc lập; form ISO theo áp dụng | Tác giả không tự review; nháp/offline không tạo trùng hay tự gộp dữ liệu đã duyệt |
| FIELD-02 | QA/QC, HSE, Punch, nhật ký, nghiệm thu, hoàn công, bàn giao giữ vòng đời riêng | Hoàn thành không bỏ qua nghiệm thu/hoàn công bắt buộc hay Punch chặn |
| SUPPLY-01 | Vật tư/thiết bị/nhân công: CM cấp 2 cho vượt mức, Cung ứng lập hợp đồng/cung cấp, FA thanh toán | CM duyệt không đồng nghĩa đã mua/chi; retry không tạo hợp đồng/thanh toán trùng; phi vật tư không ép phiếu nhập kho |
| QS-01 | Khối lượng hai hướng gắn hợp đồng, mốc, hồ sơ phải thu/phải trả | Không suy hướng từ dấu tiền; không đếm trùng bản bị thay/hoàn |
| FIN-01 | Hồ sơ thanh toán hai chiều, ba phần Công trường/CM/Kế toán | Đủ ba phần và chứng từ mới gửi khách/chi; không phiếu nhập giả; giữ unique hoá đơn và duyệt độc lập |
| FIN-02 | Nguồn thu/chi thực tế, chi phí, P&L, kho theo dự án/kỳ (không dựng sổ kế toán) | Hồ sơ duyệt không đồng nghĩa đã thu/chi; thiếu nguồn không báo số 0 |
| REPORT-01 | Tiến độ danh mục, QS hai hướng, giá trị thực hiện so ngân sách, QA/QC/HSE, KPI | S-Curve dự án theo 13.2; tổng hợp danh mục chưa thuộc slice; KPI khác cần chốt nguồn |
| COMMON-01 | Master data, bản dịch, notification/audit, xuất, tìm kiếm/lọc | Không trả bản ghi hay số đếm ngoài scope; giữ bộ lọc khi reload/back |
| MIG-01 | Kiểm kê ID, phiên bản, binding, quyền tuỳ chỉnh, tài liệu cũ; migration chỉ thêm | Dry-run, checkpoint, rollback, rehearsal; dữ liệu cũ thiếu bằng chứng ghi rõ chưa đủ |
| RELEASE-01 | Cập nhật hướng dẫn, RBAC, seed, bản dịch; deploy xác định; UAT; bàn giao PDF quy trình kịch bản A có ảnh, nhận phản hồi qua Sheet | `buildSha`/migration khớp; đóng hết High/Critical; có bằng chứng UAT và bàn giao riêng |

Role tuỳ chỉnh hợp lệ phải tham gia workflow theo permission và assignment, không hardcode
role mẫu SALE/PM/DESIGN. Test âm phải chứng minh role tuỳ chỉnh không nâng quyền, nhảy phòng,
đọc nguồn ngoài scope hay tự duyệt.

### 20.5 Nguyên tắc kỹ thuật cho các gói

- Giữ ASP.NET/EF/React và workflow bền hiện có; không thêm broker, microservice hay
  dependency khi intent/outbox trong database đủ dùng. Ghi nghiệp vụ và intent nguyên tử;
  worker gọi Google ngoài transaction dài, có idempotency, fencing, retry và lỗi quan sát
  được.
- Mở rộng tối thiểu: thêm liên kết root dùng chung thay vì viết lại module thành task chung;
  giữ snapshot JSON có schema version khi đủ; cần cấu trúc mới thì migration chỉ thêm.
- Duyệt và nộp là bằng chứng của đúng revision. Chưa có chính sách lưu byte lịch sử thì phát
  hiện và chặn khi lệch, không phục vụ byte mới dưới danh nghĩa bằng chứng cũ.
- Retry tài liệu/notification không được chạy lại chuyển trạng thái hay gửi trùng.
- Form có trạng thái đang tải/rỗng/lỗi/thành công/xung đột, responsive, số nhập dễ đọc (như
  `100,000`: dấu phẩy ngăn hàng nghìn, dấu chấm là dấu thập phân, ở cả bốn ngôn ngữ). Dữ liệu chọn lấy từ master data API; bản dịch qua `/admin/translations` đủ
  vi/en/zh/ja, ghi đủ ở mọi đường tạo/import/seed/migration, không fallback lúc đọc.
- Email mới theo [6.3](#63-email-ứng-dụng).

### 20.6 Kiểm thử và nghiệm thu

| Rủi ro | Tầng thấp nhất | Bằng chứng |
|---|---|---|
| Validate, version/hash, công thức đã chốt | Unit | Biên, thiếu, sai, trùng; ngưỡng chính xác |
| Role × dự án/nguồn × thao tác; mất assignment; người duyệt/CC/tác giả | Integration HTTP | Không lộ list/đếm/nội dung; từ chối giữ nguyên dữ liệu, file, lịch sử, notification |
| Rowversion, mã/hoá đơn unique, race gate–snapshot, xoá–duyệt bằng chứng | SQL cô lập | Hai thao tác cạnh tranh, một kết quả hợp lệ; không thay bằng InMemory |
| Import BOQ/tiến độ/ISO, migration | Fixture từ nguồn + integration | Mapping/tổng/cấp/độ chính xác đúng; lỗi không ghi dở; file gốc nguyên vẹn |
| Lead → Cơ hội/Dự án → Thiết kế/giá đầu vào → Báo giá/Finance → Hợp đồng | Integration + browser | Liên kết nguồn và gate âm ở API; đúng role và deep link trên UI |
| Thư mời → kế hoạch/hồ sơ → nộp → trúng → hợp đồng | Integration/SQL + browser | Snapshot cũ bất biến; khoá sau kết quả |
| Thiết kế hoàn thành → Lead duyệt → người nhận → khách → IFC → Thi công | Integration + browser | Một người duyệt; người nhận ngoài dự án chỉ đọc review được giao |
| Kích hoạt hợp đồng → permit → readiness; BCH → CM → Cung ứng/FA → bàn giao | Integration/SQL + browser | Review độc lập; sai hướng/dự án/nguồn bị chặn an toàn |
| Hồ sơ Upstream gửi khách, Downstream chi | Unit + integration + browser | Đủ ba phần; email preview khi gửi thật; không phiếu nhập giả |
| Drive upload/thay/import/sửa/xoá/retry | Fake-provider và Drive thật tách riêng | Checksum, sở hữu, dọn host; mock không tính là OAuth/Drive thật |
| BCH mobile, CM desktop/tablet, bốn ngôn ngữ | E2E Compose | 390/768/1440px không tràn, không lỗi JS; nộp trùng/mất response/kết nối lại không mất nháp |

Mỗi gói qua `.claude/skills/senior-business-analyst/SKILL.md` rồi
`.claude/skills/business-functional-qa/SKILL.md`, ưu tiên reviewer độc lập. BA duyệt là cơ sở
test, chưa phải tính năng sẵn sàng; rủi ro yêu cầu chỉ chủ nghiệp vụ được chấp nhận.

### 20.7 Migration, rollout và tài liệu

1. Kiểm kê và dry-run trước khi đổi schema, quyền, ID hay topology; backup dữ liệu, key
   ring, manifest file/binding/checksum (không đưa secret vào Git); rehearsal trên bản SQL
   sao chép.
2. Triển khai schema/backend tương thích trước, backfill có checkpoint, kiểm rồi mới bật
   UI/worker/gate. Không bật gate còn thiếu quyết định, không tự đánh dấu dữ liệu cũ là đủ
   hồ sơ.
3. Đổi root/instance/đường dẫn Drive cần cửa sổ bảo trì, dừng phát sinh intent và xả
   `Processing`.
4. Rollback tắt tính năng/worker mới, giữ bằng chứng và lịch sử. Email đã gửi, thanh toán đã
   ghi, file đã xoá vĩnh viễn không hoàn tác được.
5. Seed/demo dùng tình huống NICON có tên có nghĩa, đủ bốn ngôn ngữ, không giả duyệt; seed
   bổ sung idempotent, không reset nội dung/quyền/bản dịch admin đã sửa.
6. Cập nhật `user_guide.md` và tài liệu này khi hành vi, API hay vận hành đổi; không sửa hiện
   vật khách thành lịch sử triển khai; báo cáo chạy và ảnh chụp để ở artifact/PR, không thêm
   vào `docs/Nicon/`. Không tự xoá hiện vật khách để qua kiểm tra layout.
7. Mỗi gói một nhánh và commit tập trung; PR nêu vấn đề, hành vi, tiêu chí, test, migration,
   rủi ro còn lại. Deploy ghi revision/`buildSha` và migration, smoke rồi UAT với NICON qua
   đầu mối được chỉ định; trạng thái host không suy từ nhánh local.

Kế hoạch chỉ đóng khi mọi tiêu chí trong phạm vi đã xác nhận có bằng chứng, quyết định mở
được xử lý đúng thẩm quyền và NICON hoàn tất UAT; số test pass hay trạng thái Drive
`Connected` không thay được điều kiện này.

| Mục MoM 03/10 | Gói chịu trách nhiệm |
|---|---|
| 1 Quyền/vai trò | RBAC-01, SAFE-01/02 |
| 2 CRM | CRM-01, ROOT-01 |
| 3 Dự án/việc chung | ROOT-01, WORK-01, REPORT-01 |
| 4 Thiết kế trước hợp đồng | DESIGN-01, DRIVE-02 |
| 5 Liên phòng trước hợp đồng | COMM-01, SUPPLY-01 |
| 6 Báo giá/BOQ | BOQ-01 |
| 7 Đấu thầu | TENDER-01, COMM-01, WORK-01 |
| 8 Thiết kế | DESIGN-01/02/03/04, SAFE, DRIVE |
| 9 Pháp lý | LEGAL-01, ISO-01, SAFE-01 |
| 10 Thi công | CM-01, FIELD-01/02, SUPPLY-01, QS-01 |
| 11 Tài chính | COMM-01, FIN-01/02, QS-01, REPORT-01 |
| 12 Giao hàng/Drive | DRIVE-01/02/03, RELEASE-01 |
| 13 Hiện vật NICON | PLAN-01, ISO-01, BOQ-01, DESIGN-03, LEGAL-01 |
| 14 Điểm chưa rõ | Bảng 20.2 và gói bị ảnh hưởng |

## Punch list evidence and drawing pins (issue #750)

Routes under `/api/punch-items/{id}`. Every route first checks that the caller may see the punch item and answers `404` otherwise.

| Route | Permission | Notes |
|---|---|---|
| `GET /evidence` | `construction.punch.view` | `locked`, `files`, `pins` (newest first), `drawings` (released IFC items that accept a new pin) |
| `POST /evidence` | `construction.punch.manage` | multipart `file` and `reopenCycle`; JPG, PNG, MP4, MOV up to 100 MB; `204`; the same bytes in the same reopen cycle are not added twice |
| `GET /evidence/{evidenceId}/content` | `construction.punch.view` | file bytes |
| `POST /pins` | `construction.punch.manage` | `{ ifcReleaseItemId, reopenCycle, lastPinId?, page, x, y }`, `lastPinId` is the newest pin the screen showed, `reopenCycle` is the item's `reopenCount` the screen showed, `x` and `y` are page fractions from 0 to 1; `204` |
| `GET /plans/{ifcReleaseItemId}/content` | `construction.punch.view` | released drawing bytes, checked against the release SHA-256 |

Error codes: `PUNCH_EVIDENCE_INVALID`, `PUNCH_PIN_INVALID`, `PUNCH_LOCKED`, `PUNCH_CYCLE_CHANGED` (the item was reopened after the screen was opened; reload and send again), `PUNCH_CHANGED` (`409`), `PUNCH_EVIDENCE_MISSING` (`409`), `DRIVE_FILE_MISSING` (`409`), `IFC_RELEASED_FILE_CHANGED` (`409`).

`drawings` lists only current released items that have a file other than DWG and a release checksum; `POST /pins` accepts no other item, and `page`, `x` and `y` are required. A retried upload or pin changes nothing and writes no audit entry. A drawing stored as an image takes page 1 only. `GET /api/punch-items` also takes `dueFrom` and `dueTo` (deadline range, both ends included).

Evidence files are project documents (category `ConstructionAcceptance`, source module `Construction`). Tables `punch_evidence` and `punch_pins` are append-only while the item exists; a punch item with any of those rows can be archived but not purged (`deletion-impact` reports them as `Block`); deleting a Project removes the rows together with its documents; a design dossier whose drawings carry pins cannot be deleted, it is closed with a reason.

## Phiếu nhân sự nội bộ PH-14 (issue #757)

Quy tắc nghiệp vụ nằm ở `specs/010-platform/spec.md`, FR-041 đến FR-055. Mã nguồn chính là `HrRequestService`, `HrRequestsController` và `HrResignationWorker`. Hai bảng `hr_requests` và `hr_request_events` do migration `AddHrRequests` tạo.

| Lệnh | Đường dẫn dưới `/api/hr-requests` | Quyền ngoài `hr.requests.view` |
|---|---|---|
| Danh sách (`type`, `status`, `search`, `skip`, `take`), chi tiết | `GET /`, `GET /{id}` | |
| Lịch nghỉ | `GET /calendar?from=yyyy-MM-dd&to=yyyy-MM-dd&lang=vi` | |
| Chuỗi duyệt cho loại phiếu | `GET /approval-chain?type=` | theo loại, xét trong service |
| Người nhận bàn giao | `GET /people?leaverUserId=` | |
| Lập và gửi, gửi lại | `POST /`, `PUT /{id}` | `hr.requests.create` hoặc `hr.recruitment.create` |
| Duyệt, trả lại, từ chối | `POST /{id}/decision` | người được chọn hoặc người được ủy quyền |
| Rút | `POST /{id}/withdraw` | người lập |
| Hủy hoặc trả lại đơn nghỉ phép đã duyệt | `POST /{id}/cancel-approved-leave`, `POST /{id}/return-approved-leave` | `hr.leave.manage-approved` |
| Hủy đơn nghỉ việc, đổi người nhận, ghi quyết định | `POST /{id}/cancel`, `PUT /{id}/receiver`, `POST /{id}/resignation-decision` | `hr.resignations.manage` |
| Xác nhận gỡ quyền Drive | `POST /{id}/drive-access-removed` | `hr.resignations.confirm-access` |

Danh sách áp dụng `VisibleAsync` trước khi lọc. Máy chủ cắt khoảng trắng ở hai đầu của `search`, lấy tối đa 200 ký tự và tìm chuỗi con trong mã phiếu hoặc tên hiển thị của người lập. `statusCounts` đếm theo trạng thái trong phạm vi xem, từ khóa và loại phiếu. Trạng thái được chọn chỉ giới hạn `items` và `total`. Trạng thái có số đếm 0 không có khóa trong `statusCounts`.

Máy chủ sắp xếp theo `SubmittedAt` và `Id` giảm dần. `skip` có giá trị tối thiểu 0. `take` mặc định 20 nếu bỏ trống hoặc không dương, và tối đa 100. `items` trả mã, loại, trạng thái, tên người lập, người đang duyệt và dữ liệu tóm tắt theo loại phiếu. Đọc `GET /{id}` để lấy `requesterUserId`, `submittedAt`, `currentStepName`, `decisionNumber`, `accessLockedAt` và `driveRemovedAt`.

URL của thẻ **Phiếu** lưu `search`, `type`, `status` và `page`. Giao diện đổi `page` sang `skip` và `take` trước khi gọi API.

Lịch nghỉ dùng `VisibleAsync` như danh sách và chi tiết. Khoảng ngày tính cả hai đầu và tối đa 62 ngày. Ngày thiếu, sai định dạng, đảo thứ tự hoặc vượt giới hạn trả `400` với mã `HR_CALENDAR_RANGE`. `holidays` trả `date` và `name` cho các ngày lễ đang bật. `MasterDataNames.LocalizeAsync` chọn tên theo `lang`. `leaves` trả `id`, `code`, `requesterName`, `from`, `to`, `status` và `mine` cho các đơn `Pending` hoặc `Approved` giao với khoảng ngày. `workingDays` dùng quy tắc ở FR-047 để trả các ngày làm việc trong khoảng hỏi.

Giao diện lưu thẻ lịch ở `?view=calendar` và mở chi tiết bằng `id` trên cùng URL. `LeaveCalendar` dùng chung cho trang danh sách và mẫu đơn. Nếu kỳ nghỉ vượt tháng đang xem, giao diện đọc số ngày làm việc theo từng đoạn tối đa 62 ngày.

Mọi lệnh sửa gửi `rowVersion`. Lệnh duyệt gửi thêm `action` (`Approve`, `Return` hoặc `Reject`).
Quyền `hr.leave.manage-approved` cho phép xem đơn nghỉ phép đã duyệt và xử lý đơn của người khác. Ma trận cấp quyền này một lần cho HCNS. Hai lệnh gửi `note` với tối đa 1.000 ký tự và `rowVersion`. Hủy chuyển sang `Withdrawn` và ghi `cancel`. Trả lại chuyển sang `Returned` và ghi `return`. Máy chủ lưu sự kiện và thông báo cùng giao dịch với phiếu. Người lập gửi lại bằng `PUT /{id}`. Ủy quyền có vòng đời riêng.

Chi tiết đơn nghỉ phép trả `leaveWorkingDays` và `actions.canCorrectApprovedLeave`. Danh mục `vietnam_public_holiday` dùng ngày `yyyy-MM-dd` làm `code` và `isActive` để bật hoặc tắt. Quyền `master-data.manage` cho phép thêm hoặc sửa ngày. Máy chủ từ chối trùng ngày và xóa mục. Mục có sẵn giữ khóa nhãn gốc để khởi động lại không phục hồi ngày ADMIN đã đổi. Lịch tính từ thứ Hai đến thứ Bảy, trừ các mục đang bật. Chi tiết đếm toàn bộ kỳ nghỉ. Kiểm tra ủy quyền khi gửi, gửi lại và duyệt cuối chỉ xét các ngày từ hôm nay. Lịch dùng bảng danh mục hiện có.

Chi tiết đơn nghỉ việc trả mọi mục trong `openWork` cho người nghỉ. Người nhận bàn giao và người có `hr.resignations.manage` nhận việc và gói việc trong `openWork`, còn hồ sơ chờ duyệt trong `openWorkCounts`. Người xem khác chỉ nhận `openWorkCounts`.
Lỗi nghiệp vụ trả `{ code, message }` với mã bắt đầu bằng `HR_`; giao diện dịch mã thành khóa `hrRequests.error.*`. Trạng thái là `Pending`, `Returned`, `Rejected`, `Withdrawn`, `Approved`. Tiến độ sau khi duyệt đơn nghỉ việc suy ra từ `DecisionNumber`, `AccessLockedAt` và `DriveRemovedAt`.

Ba luồng `hr.leave|approve`, `hr.resignation|approve` và `hr.recruitment|approve` được gieo từ `Data/Seeds/workflows/defaults.json` và sửa ở **Cấu hình → Luồng duyệt**. `HrResignationWorker` chạy mỗi giờ và ngay khi khởi động, không chạy trong môi trường `IntegrationTests`.

Lịch khởi tạo dùng lịch Tết và Quốc khánh do Bộ Nội vụ công bố, cùng các ngày lễ theo luật. ADMIN đối chiếu lịch nghỉ của công ty và có thể cập nhật ngày nghỉ bù. [Lịch 2026 của Bộ Nội vụ](https://baochinhphu.vn/bo-noi-vu-thong-bao-lich-nghi-tet-am-lich-va-nghi-le-quoc-khanh-nam-2026-102251017095507785.htm), [lịch 2027 trên Cổng Thông tin điện tử Chính phủ](https://xaydungchinhsach.chinhphu.vn/lich-nghi-tet-nghi-le-2027-119261115134738791.htm).

**Trước khi dùng thật.** Cần ít nhất một tài khoản `HR` hoặc trưởng phòng HCNS khác người lập cho bước kiểm tra. Nếu công ty chỉ có một người HCNS, đơn của chính người đó bị chặn cho tới khi quản trị viên thêm vai trò khác vào bước này.

## Vị trí tuyển dụng công khai (issue #859)

`GET /api/job-positions` và `GET /api/job-positions/{id}` không cần đăng nhập. `applicationCount` chỉ có giá trị với người có `recruitment.applications.view`, người khác nhận `null`. Vị trí đã tắt chỉ trả cho người có `recruitment.positions.view` hoặc `recruitment.applications.view`: danh sách `includeInactive=true` của người khác chỉ gồm vị trí đang mở, và `GET /{id}` trả `404`. Request gửi token đã hết hạn hoặc sai nhận `401` ở cả hai API, để client làm mới phiên; không gửi token thì vẫn là khách.

API thi công trả XLSX ở `GET /api/operational-projects/{projectId}/construction/resource-requests/{id}/slip`. Gửi ảnh multipart ở `POST /api/site-diaries/{id}/photos`. Lấy báo cáo ở `GET /api/site-diaries/report?operationalProjectId={id}&period=week&anchor=YYYY-MM-DD`.
