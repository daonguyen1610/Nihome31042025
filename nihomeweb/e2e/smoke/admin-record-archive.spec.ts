import type { APIRequestContext } from "@playwright/test";
import { test, expect, TEST_USERS, actorId } from "../fixtures/auth";
import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";

interface Context {
  api: APIRequestContext;
  headers: { Authorization: string };
  customerId: number;
  operationalProjectId: number;
  unique: string;
}

interface ArchivableScreen {
  screen: string;
  resource: string;
  /** Creates one record and returns its id and the text its list row shows. */
  create: (context: Context) => Promise<{ id: number; label: string }>;
}

async function created<T>(api: APIRequestContext, url: string, options: object): Promise<T> {
  const response = await api.post(url, options);
  expect(response.ok(), await response.text()).toBe(true);
  return (await response.json()) as T;
}

const SCREENS: ArchivableScreen[] = [
  {
    screen: "/admin/surveys",
    resource: "/api/surveys",
    create: async ({ api, headers, operationalProjectId, unique }) => {
      const survey = await created<{ id: number; code: string }>(api, "/api/surveys", {
        headers,
        data: {
          location: `Lô lưu trữ ${unique}`,
          surveyDate: "2099-03-10T00:00:00.000Z",
          operationalProjectId,
        },
      });
      return { id: survey.id, label: survey.code };
    },
  },
  {
    screen: "/admin/tenders",
    resource: "/api/tenders",
    create: async ({ api, headers, customerId, operationalProjectId, unique }) => {
      const name = `Gói thầu lưu trữ ${unique}`;
      const tender = await created<{ id: number }>(api, "/api/tenders", {
        headers,
        data: {
          preparerUserId: actorId(headers),
          invitationReceivedByUserId: actorId(headers),
          name,
          customerId,
          operationalProjectId,
          invitationReceivedAt: new Date(Date.now() - 86_400_000).toISOString(),
          invitationSource: "Cổng đấu thầu quốc gia",
          submissionDeadline: new Date(Date.now() + 14 * 86_400_000).toISOString(),
        },
      });
      return { id: tender.id, label: name };
    },
  },
  {
    screen: "/admin/capability-documents",
    resource: "/api/capability-documents",
    create: async ({ api, headers, unique }) => {
      const name = `Hồ sơ năng lực lưu trữ ${unique}`;
      const fileName = `iso-${unique}.pdf`;
      const upload = await created<{ filePath: string; fileSize: number }>(
        api,
        "/api/capability-documents/upload",
        {
          headers,
          multipart: {
            file: {
              name: fileName,
              mimeType: "application/pdf",
              buffer: Buffer.from("%PDF-1.4\n%%EOF"),
            },
          },
        },
      );
      const document = await created<{ id: number }>(api, "/api/capability-documents", {
        headers,
        data: {
          name,
          tagCode: "iso",
          filePath: upload.filePath,
          originalFileName: fileName,
          fileSize: upload.fileSize,
          contentType: "application/pdf",
        },
      });
      return { id: document.id, label: name };
    },
  },
];

// 002-crm-sales FR-046: the head of Kinh doanh puts a record aside from its list and brings it back.
for (const { screen, resource, create } of SCREENS) {
  test(`a record is archived from ${screen} and restored`, async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
  }) => {
    const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.salesManager)}` };
    const unique = Date.now().toString();
    const context: Context = { api, headers, customerId: 0, operationalProjectId: 0, unique };
    let recordId = 0;

    try {
      context.customerId = (
        await created<{ id: number }>(api, "/api/customers", {
          headers,
          data: {
            ownerUserId: actorId(headers),
            type: "Individual",
            name: `Khách lưu trữ ${unique}`,
            sourceCode: "marketing",
            primaryContact: {
              fullName: "Chị Hoa",
              phone: `09${unique.slice(-8)}`,
              isPrimary: true,
            },
          },
        })
      ).id;
      context.operationalProjectId = (
        await created<{ id: number }>(api, "/api/operational-projects", {
          headers,
          data: {
            projectManagerUserId: actorId(headers),
            name: `Dự án lưu trữ ${unique}`,
            customerId: context.customerId,
          },
        })
      ).id;
      const record = await create(context);
      recordId = record.id;
      // A list shows either a table row or a card, depending on the width.
      const row = page
        .locator("tbody tr, article")
        .filter({ hasText: record.label, visible: true });

      await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
      await loginInBrowserAs(page, TEST_USERS.salesManager);
      await page.goto(screen, { waitUntil: "networkidle" });
      await row.getByRole("button", { name: "Lưu trữ", exact: true }).click();
      await page.locator("#record-archive-reason").fill("Nhập trùng");
      await page.getByTestId("record-archive-confirm").click();
      await expect(row).toHaveCount(0);

      await page.getByTestId("record-archived-view").click();
      await expect(row).toContainText("Nhập trùng");
      await row.getByRole("button", { name: "Khôi phục", exact: true }).click();
      await page.getByTestId("record-restore-confirm").click();
      await expect(row).toHaveCount(0);

      await page.getByTestId("record-active-view").click();
      await expect(row).toBeVisible();
    } finally {
      if (recordId) await hardDeleteBusinessRoot(api, headers, `${resource}/${recordId}`);
      if (context.operationalProjectId)
        await hardDeleteBusinessRoot(
          api,
          headers,
          `/api/operational-projects/${context.operationalProjectId}`,
        );
      if (context.customerId)
        await hardDeleteBusinessRoot(api, headers, `/api/customers/${context.customerId}`);
    }
  });
}

test("an assigned customer moves between views and can be restored without a deadline", async ({
  page,
  api,
  loginAs,
  loginInBrowserAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.sale)}` };
  const unique = Date.now().toString();
  const name = `Khách ngừng giao dịch ${unique}`;
  const customer = await created<{ id: number }>(api, "/api/customers", {
    headers,
    data: {
      type: "Individual",
      name,
      ownerUserId: actorId(headers),
      sourceCode: "marketing",
      primaryContact: { fullName: "Chị Hoa", phone: `09${unique.slice(-8)}` },
    },
  });
  try {
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "vi"));
    await loginInBrowserAs(page, TEST_USERS.sale);
    await page.goto("/admin/customers");
    const row = page.getByRole("row").filter({ hasText: name });
    await row.getByTestId("record-archive").click();
    await page.locator("#record-archive-reason").fill("Ngừng giao dịch");
    await page.getByTestId("record-archive-confirm").click();
    await expect(row).toHaveCount(0);

    await page.getByTestId("record-archived-view").click();
    await expect(row).toContainText("Khách hàng có thể được khôi phục bất kỳ lúc nào.");
    await row.getByTestId("record-restore").click();
    await page.getByTestId("record-restore-confirm").click();
    await expect(row).toHaveCount(0);

    await page.getByTestId("record-active-view").click();
    await expect(row).toBeVisible();
  } finally {
    await hardDeleteBusinessRoot(api, headers, `/api/customers/${customer.id}`);
  }
});
