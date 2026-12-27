import { confirmAction } from "../fixtures/confirmation";
import { expect, test, TEST_USERS } from "../fixtures/auth";

const configuration = {
  enabled: true,
  clientId: "123.apps.googleusercontent.com",
  hasClientSecret: true,
  hasRefreshToken: true,
  oAuthRedirectUri: "https://nicon.example.com/api/site-settings/google-drive/oauth/callback",
  frontendReturnUrl: "/admin/settings?tab=drive",
  rootFolderId: "1234567890root",
  instanceId: "nicon-e2e",
  applicationName: "Nicon Google Drive Integration",
  folders: {
    surveyMedia: "01_Khao_sat",
    crmPreDesign: "01_CRM_PreDesign",
    designConcept: "02_Thiet_ke/01_So_bo_Concept",
    designBasic: "02_Thiet_ke/02_Co_so",
    designShopDrawing: "02_Thiet_ke/03_Chi_tiet_ShopDrawing",
    legalPermits: "03_Xin_phep_Phap_ly",
    constructionAcceptance: "04_Thi_cong_Nghiem_thu",
    procurement: "05_Cung_ung_Vat_tu",
    financeContracts: "06_Tai_chinh_Hop_dong",
    designIfc: "07_IFC",
    constructionPreparation: "08_Chuan_bi",
    constructionDiary: "09_Nhat_ky",
    hse: "10_ATLD",
    quantitySurvey: "11_Khoi_luong",
    finance: "12_Tai_chinh",
    handover: "13_Ban_giao",
  },
  supportsAllDrives: true,
  deleteDriveFilesOnWebDelete: false,
  deleteWebRecordsOnDriveDelete: true,
  pollIntervalSeconds: 15,
  fileCheckIntervalHours: 6,
  accountEmail: "current@nicon.test",
  connectedAt: "2026-08-31T10:00:00Z",
  rowVersion: "AAAAAAAAB9Q=",
};

test("deletion policy toggles save both synchronization directions", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  let savedRequest: Record<string, unknown> | null = null;
  await page.route(/\/api\/(?:v1\/)?site-settings\/google-drive\/configuration$/, async (route) => {
    if (route.request().method() === "PUT") {
      savedRequest = route.request().postDataJSON();
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({ ...configuration, ...savedRequest }),
      });
      return;
    }
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify(configuration),
    });
  });
  await page.route(/\/api\/(?:v1\/)?site-settings\/google-drive\/status$/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify(connectedStatus("current@nicon.test")),
    }),
  );
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto("/admin/settings?tab=drive");

  const webToDrive = page.getByLabel(
    /Delete on web → delete on Drive|Xóa trên web → xóa trên Drive|网页删除 → Drive 删除|Web で削除 → Drive でも削除/i,
  );
  const driveToWeb = page.getByLabel(
    /Delete on Drive → delete on web|Xóa trên Drive → xóa trên web|Drive 删除 → 网页删除|Drive で削除 → Web でも削除/i,
  );
  await expect(webToDrive).not.toBeChecked();
  await expect(driveToWeb).toBeChecked();

  await webToDrive.click();
  await driveToWeb.click();
  await page
    .getByRole("button", { name: /Save configuration|Lưu cấu hình|保存配置|設定を保存/i })
    .click();

  await expect.poll(() => savedRequest).not.toBeNull();
  expect(savedRequest).toMatchObject({
    deleteDriveFilesOnWebDelete: true,
    deleteWebRecordsOnDriveDelete: false,
  });
});

test("live settings API renders persisted deletion policy defaults", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto("/admin/settings?tab=drive", { waitUntil: "networkidle" });

  await expect(
    page.getByLabel(
      /Delete on web → delete on Drive|Xóa trên web → xóa trên Drive|网页删除 → Drive 删除|Web で削除 → Drive でも削除/i,
    ),
  ).not.toBeChecked();
  await expect(
    page.getByLabel(
      /Delete on Drive → delete on web|Xóa trên Drive → xóa trên web|Drive 删除 → 网页删除|Drive で削除 → Web でも削除/i,
    ),
  ).toBeChecked();
});

test("folder access switch is saved and lists permissions that need attention", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto("/admin/settings?tab=drive", { waitUntil: "networkidle" });
  const switchControl = page.getByLabel(/Cấp quyền thư mục Drive cho đội dự án/i);
  const listTitle = page.getByRole("heading", {
    name: /Quyền thư mục cần xử lý|Folder access to sort out/i,
  });
  await expect(switchControl).not.toBeChecked();
  await expect(listTitle).toBeVisible();

  // Reloading while the save is in flight would abort it, so wait for the answer.
  const toggleAndSave = async () => {
    await switchControl.click();
    const saved = page.waitForResponse((response) => response.request().method() === "PUT");
    await page.getByRole("button", { name: /Save configuration|Lưu cấu hình/i }).click();
    expect((await saved).ok()).toBe(true);
  };
  try {
    await toggleAndSave();
    await page.reload({ waitUntil: "networkidle" });
    await expect(switchControl).toBeChecked();
  } finally {
    // Leave the stack as it was: the switch gives access to real folders.
    if (await switchControl.isChecked()) await toggleAndSave();
  }
  await expect(switchControl).not.toBeChecked();
});

const connectedStatus = (accountEmail: string) => ({
  status: "Connected",
  oauthConfigured: true,
  hasStoredCredential: true,
  accountEmail,
  connectedAt: "2026-08-31T10:00:00Z",
  rootFolderName: "Nicon Projects",
  rootFolderLink: "https://drive.google.com/drive/folders/root",
  error: null,
});

test("disabled Drive configuration rejects an external return URL before saving", async ({
  page,
  loginInBrowserAs,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  let saveRequests = 0;
  await page.route(/\/api\/(?:v1\/)?site-settings\/google-drive\/configuration$/, async (route) => {
    if (route.request().method() === "PUT") saveRequests++;
    await route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ ...configuration, enabled: false }),
    });
  });
  await page.route(/\/api\/(?:v1\/)?site-settings\/google-drive\/status$/, (route) =>
    route.fulfill({
      status: 200,
      contentType: "application/json",
      body: JSON.stringify({ ...connectedStatus(""), status: "Disabled" }),
    }),
  );
  await page.goto("/admin/settings?tab=drive");
  await page.locator("#drive-return").fill("https://external.example/phishing");
  await page
    .getByRole("button", { name: /Save configuration|Lưu cấu hình|保存配置|設定を保存/i })
    .click();
  await expect(
    page.getByRole("region", { name: "Notifications (F8)", exact: true }).getByText(/\/admin\//),
  ).toBeVisible();
  expect(saveRequests).toBe(0);
});

test("first-time setup enables and saves configuration before connection", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  let saved = false;

  await page
    .context()
    .route(new RegExp("/api/(?:v1/)?site-settings/google-drive/configuration$"), async (route) => {
      if (route.request().method() === "PUT") {
        const request = route.request().postDataJSON();
        saved = request.enabled === true;
        await route.fulfill({
          status: 200,
          contentType: "application/json",
          body: JSON.stringify({
            ...configuration,
            enabled: saved,
            hasRefreshToken: false,
            accountEmail: null,
          }),
        });
        return;
      }
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          ...configuration,
          enabled: false,
          hasRefreshToken: false,
          accountEmail: null,
        }),
      });
    });
  await page
    .context()
    .route(new RegExp("/api/(?:v1/)?site-settings/google-drive/status$"), (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          ...connectedStatus(""),
          status: "ReconnectRequired",
          oauthConfigured: saved,
          hasStoredCredential: false,
          accountEmail: null,
        }),
      }),
    );

  await page.goto(`${baseURL}/admin/settings?tab=drive`, { waitUntil: "networkidle" });
  const connectButton = page.getByRole("button", {
    name: /Connect Google Drive|Kết nối Google Drive|连接 Google Drive|Google Drive に接続/i,
  });
  await expect(connectButton).toBeDisabled();

  await page.getByLabel(/Enable integration|Bật tích hợp|启用集成|連携を有効化/i).click();
  await page
    .getByRole("button", { name: /Save configuration|Lưu cấu hình|保存配置|設定を保存/i })
    .click();

  await expect.poll(() => saved).toBe(true);
  await expect(connectButton).toBeEnabled();
});

test("switching Google Drive account authorizes without disconnecting first", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  const operations: string[] = [];
  let accountEmail = "current@nicon.test";

  await page
    .context()
    .route(new RegExp("/api/(?:v1/)?site-settings/google-drive/configuration$"), (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          ...configuration,
          hasRefreshToken: accountEmail !== "",
          accountEmail: accountEmail || null,
        }),
      }),
    );
  await page
    .context()
    .route(new RegExp("/api/(?:v1/)?site-settings/google-drive/status$"), (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(
          accountEmail
            ? connectedStatus(accountEmail)
            : {
                ...connectedStatus(""),
                status: "ReconnectRequired",
                hasStoredCredential: false,
                accountEmail: null,
              },
        ),
      }),
    );
  await page
    .context()
    .route(
      new RegExp("/api/(?:v1/)?site-settings/google-drive/oauth/disconnect$"),
      async (route) => {
        operations.push("disconnect");
        accountEmail = "";
        await route.fulfill({
          status: 200,
          contentType: "application/json",
          body: JSON.stringify({ hadStoredCredential: true, providerRevoked: true }),
        });
      },
    );
  await page
    .context()
    .route(new RegExp("/api/(?:v1/)?site-settings/google-drive/oauth/start$"), async (route) => {
      operations.push("start");
      await route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          authorizationUrl: "https://accounts.google.com/o/oauth2/v2/auth?state=e2e",
        }),
      });
    });
  await page.context().route("https://accounts.google.com/**", (route) => {
    operations.push("google");
    accountEmail = "replacement@nicon.test";
    return route.fulfill({
      status: 200,
      contentType: "text/html",
      body: `<script>location.replace(${JSON.stringify(`${baseURL}/admin/settings?tab=drive&driveOAuth=success`)})</script>`,
    });
  });

  await page.goto(`${baseURL}/admin/settings?tab=drive`, { waitUntil: "networkidle" });
  await expect(page.getByText("current@nicon.test")).toBeVisible();
  const setupGuide = page.getByRole("button", {
    name: /Step-by-step configuration guide|Hướng dẫn lấy thông tin cấu hình từng bước|分步配置指南|設定情報の取得手順/i,
  });
  await expect(setupGuide).toBeVisible();
  await setupGuide.click();
  await expect(
    page.getByText(
      /enable Google Drive API|bật Google Drive API|启用 Google Drive API|Google Drive API を有効/i,
    ),
  ).toBeVisible();
  await expect(page.getByText(/\.apps\.googleusercontent\.com/)).toBeVisible();

  await page
    .getByRole("button", {
      name: /Switch Google account|Đổi tài khoản Google|切换 Google 帐户|Google アカウントを切り替え/i,
    })
    .click();
  await confirmAction(page, false);

  await expect(page.getByText("replacement@nicon.test")).toBeVisible();
  await expect.poll(() => operations).toEqual(["start", "google"]);
  await expect.poll(() => page.context().pages().length).toBe(1);
});

test("closing replacement popup keeps the current account connected", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  const accountEmail = "current@nicon.test";
  let disconnectRequests = 0;

  await page
    .context()
    .route(new RegExp("/api/(?:v1/)?site-settings/google-drive/configuration$"), (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          ...configuration,
          hasRefreshToken: accountEmail !== "",
          accountEmail: accountEmail || null,
        }),
      }),
    );
  await page
    .context()
    .route(new RegExp("/api/(?:v1/)?site-settings/google-drive/status$"), (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(
          accountEmail
            ? connectedStatus(accountEmail)
            : {
                ...connectedStatus(""),
                status: "ReconnectRequired",
                hasStoredCredential: false,
                accountEmail: null,
              },
        ),
      }),
    );
  await page
    .context()
    .route(
      new RegExp("/api/(?:v1/)?site-settings/google-drive/oauth/disconnect$"),
      async (route) => {
        disconnectRequests++;
        await route.fulfill({
          status: 200,
          contentType: "application/json",
          body: JSON.stringify({ hadStoredCredential: true, providerRevoked: true }),
        });
      },
    );
  await page
    .context()
    .route(new RegExp("/api/(?:v1/)?site-settings/google-drive/oauth/start$"), (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          authorizationUrl: "https://accounts.google.com/o/oauth2/v2/auth?state=closed",
        }),
      }),
    );
  await page.context().route("https://accounts.google.com/**", (route) =>
    route.fulfill({
      status: 200,
      contentType: "text/html",
      body: "<script>window.close()</script>",
    }),
  );

  await page.goto(`${baseURL}/admin/settings?tab=drive`, { waitUntil: "networkidle" });
  await expect(page.getByText("current@nicon.test")).toBeVisible();

  await page
    .getByRole("button", {
      name: /Switch Google account|Đổi tài khoản Google|切换 Google 帐户|Google アカウントを切り替え/i,
    })
    .click();
  await confirmAction(page, false);

  await expect.poll(() => page.context().pages().length).toBe(1);
  await expect(page.getByText("current@nicon.test")).toBeVisible();
  await expect(
    page.getByRole("button", {
      name: /Switch Google account|Đổi tài khoản Google|切换 Google 帐户|Google アカウントを切り替え/i,
    }),
  ).toBeEnabled();
  expect(disconnectRequests).toBe(0);
});

test("manual disconnect warns when Google does not confirm revocation", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  let accountEmail = "current@nicon.test";

  await page
    .context()
    .route(new RegExp("/api/(?:v1/)?site-settings/google-drive/configuration$"), (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          ...configuration,
          hasRefreshToken: accountEmail !== "",
          accountEmail: accountEmail || null,
        }),
      }),
    );
  await page
    .context()
    .route(new RegExp("/api/(?:v1/)?site-settings/google-drive/status$"), (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(
          accountEmail
            ? connectedStatus(accountEmail)
            : {
                ...connectedStatus(""),
                status: "ReconnectRequired",
                hasStoredCredential: false,
                accountEmail: null,
              },
        ),
      }),
    );
  await page
    .context()
    .route(
      new RegExp("/api/(?:v1/)?site-settings/google-drive/oauth/disconnect$"),
      async (route) => {
        accountEmail = "";
        await route.fulfill({
          status: 200,
          contentType: "application/json",
          body: JSON.stringify({ hadStoredCredential: true, providerRevoked: false }),
        });
      },
    );

  await page.goto(`${baseURL}/admin/settings?tab=drive`, { waitUntil: "networkidle" });
  await page.getByRole("button", { name: /Disconnect|Ngắt kết nối|断开连接|接続解除/i }).click();
  await confirmAction(page, false);

  await expect(
    page
      .getByLabel("Notifications (F8)")
      .getByText(
        /Google did not confirm revocation|Google chưa xác nhận thu hồi quyền|Google 未确认撤销授权|Google は取り消しを確認していません/i,
      ),
  ).toBeVisible();
  await expect(page.getByText("current@nicon.test")).not.toBeVisible();
  await expect(
    page.getByRole("button", {
      name: /Connect Google Drive|Kết nối Google Drive|连接 Google Drive|Google Drive に接続/i,
    }),
  ).toBeVisible();
});

test("manual disconnect error reloads authoritative disconnected status", async ({
  page,
  loginInBrowserAs,
  baseURL,
}) => {
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  let accountEmail = "current@nicon.test";

  await page
    .context()
    .route(new RegExp("/api/(?:v1/)?site-settings/google-drive/configuration$"), (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify({
          ...configuration,
          hasRefreshToken: accountEmail !== "",
          accountEmail: accountEmail || null,
        }),
      }),
    );
  await page
    .context()
    .route(new RegExp("/api/(?:v1/)?site-settings/google-drive/status$"), (route) =>
      route.fulfill({
        status: 200,
        contentType: "application/json",
        body: JSON.stringify(
          accountEmail
            ? connectedStatus(accountEmail)
            : {
                ...connectedStatus(""),
                status: "ReconnectRequired",
                hasStoredCredential: false,
                accountEmail: null,
              },
        ),
      }),
    );
  await page
    .context()
    .route(
      new RegExp("/api/(?:v1/)?site-settings/google-drive/oauth/disconnect$"),
      async (route) => {
        accountEmail = "";
        await route.fulfill({ status: 500, contentType: "application/json", body: "{}" });
      },
    );

  await page.goto(`${baseURL}/admin/settings?tab=drive`, { waitUntil: "networkidle" });
  await page.getByRole("button", { name: /Disconnect|Ngắt kết nối|断开连接|接続解除/i }).click();
  await confirmAction(page, false);

  await expect(page.getByText("current@nicon.test")).not.toBeVisible();
  await expect(
    page.getByRole("button", {
      name: /Connect Google Drive|Kết nối Google Drive|连接 Google Drive|Google Drive に接続/i,
    }),
  ).toBeVisible();
});
