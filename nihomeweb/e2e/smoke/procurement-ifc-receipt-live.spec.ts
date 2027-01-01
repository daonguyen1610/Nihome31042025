import { randomUUID } from "node:crypto";
import { expect, test, TEST_USERS } from "../fixtures/auth";
import { createOwnCustomer } from "../fixtures/designProjects";
import {
  createIfcDesignProject,
  releaseIfcThroughApproval,
  submitIfcRelease,
} from "../fixtures/ifcApproval";
import { execSql } from "../fixtures/db";
import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";

const fixtureSql = (sql: string) => execSql(`SET QUOTED_IDENTIFIER ON; ${sql}`);

// Client approval is an isolated fixture; IFC approval chain (architect sends,
// Chủ nhiệm checks, PM chính approves), file verification and receipt use the
// real API. No API interception or altered production seeds.
test("addressed Procurement user views and acknowledges released IFC", async ({
  api,
  page,
  loginAs,
  loginInBrowserAs,
}, testInfo) => {
  test.slow();
  const browserErrors: string[] = [];
  page.on("pageerror", (error) => browserErrors.push(error.message));
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const customerId = await createOwnCustomer(
    api,
    headers,
    "NICON – Bàn giao IFC kết cấu Long Thành",
  );
  let designId: number | undefined;
  let rootId: number | undefined;
  let releaseId: number | undefined;
  let drawingId: number | undefined;
  try {
    designId = await createIfcDesignProject(api, {
      headers,
      customerId,
      name: `NICON – IFC kết cấu ${Date.now()}`,
    });
    rootId = (await (await api.get(`/api/design-projects/${designId}`, { headers })).json())
      .operationalProjectId;
    const users = await (await api.get("/api/users?take=200", { headers })).json();
    const receiver = users.items.find(
      (user: { phoneNumber: string }) => user.phoneNumber === TEST_USERS.procurement.phoneNumber,
    );
    expect(receiver).toBeTruthy();
    const member = await api.post(`/api/operational-projects/${rootId}/team/members`, {
      headers,
      data: {
        userId: receiver.id,
        position: "Tiếp nhận hồ sơ Cung ứng",
        startedAt: new Date().toISOString(),
        roles: [{ roleCode: "Observer", scope: "Project" }],
      },
    });
    expect(member.status(), await member.text()).toBe(201);
    // The architect prepares and sends the packet; he is neither Chủ nhiệm nor PM chính.
    const architect = users.items.find(
      (user: { phoneNumber: string }) => user.phoneNumber === TEST_USERS.architect.phoneNumber,
    );
    expect(architect).toBeTruthy();
    const architectMember = await api.post(`/api/operational-projects/${rootId}/team/members`, {
      headers,
      data: {
        userId: architect.id,
        designProjectId: designId,
        position: "Kiến trúc sư triển khai hồ sơ",
        startedAt: new Date().toISOString(),
        roles: [{ roleCode: "Architect", scope: "Project" }],
      },
    });
    expect(architectMember.status(), await architectMember.text()).toBe(201);
    const architectHeaders = {
      Authorization: `Bearer ${await loginAs(TEST_USERS.architect)}`,
    };
    fixtureSql(`UPDATE design_projects SET CurrentStage=N'ShopDrawing' WHERE Id=${designId};`);
    const createdDrawing = await api.post("/api/shop-drawings", {
      headers,
      data: {
        designProjectId: designId,
        disciplineCode: "structure",
        constructionItem: "Kết cấu nhà xưởng",
        title: "Mặt bằng móng đã phát hành",
      },
    });
    expect(createdDrawing.ok(), await createdDrawing.text()).toBe(true);
    const drawing = await createdDrawing.json();
    drawingId = drawing.id;
    const bytes = Buffer.from(
      "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO5Wl1sAAAAASUVORK5CYII=",
      "base64",
    );
    const uploaded = await api.post(`/api/shop-drawings/${drawing.id}/upload`, {
      headers,
      multipart: {
        file: { name: "NICON-mat-bang-mong.png", mimeType: "image/png", buffer: bytes },
      },
    });
    expect(uploaded.ok(), await uploaded.text()).toBe(true);
    const supplementary = await api.post(`/api/operational-projects/${rootId}/documents`, {
      headers: { ...headers, "Idempotency-Key": randomUUID() },
      multipart: {
        file: {
          name: "NICON-thuyet-minh-bo-sung-B.pdf",
          mimeType: "application/pdf",
          buffer: Buffer.from("%PDF-1.4 NICON supplementary B"),
        },
        category: "DesignShopDrawing",
        sourceModule: "Design",
        sourceEntityType: "ShopDrawing",
        sourceRecordId: String(drawing.id),
      },
    });
    expect(supplementary.ok(), await supplementary.text()).toBe(true);
    const supplementaryId = (await supplementary.json()).id;
    const acceptance = await api.post(`/api/operational-projects/${rootId}/documents`, {
      headers: { ...headers, "Idempotency-Key": randomUUID() },
      multipart: {
        file: { name: "NICON-BB-02.png", mimeType: "image/png", buffer: bytes },
        category: "DesignShopDrawing",
        sourceModule: "Design",
        sourceEntityType: "ShopDrawing",
        sourceRecordId: String(drawing.id),
      },
    });
    expect(acceptance.ok(), await acceptance.text()).toBe(true);
    const acceptanceId = (await acceptance.json()).id;
    fixtureSql(
      `UPDATE project_documents SET SyncStatus=N'Synced', DesiredOperation=N'None', NextSyncAttemptAt=NULL WHERE OperationalProjectId=${rootId} AND SourceEntityType=N'ShopDrawing' AND SourceRecordId=${drawing.id};`,
    );
    const documents = await (
      await api.get(`/api/operational-projects/${rootId}/documents`, { headers })
    ).json();
    const primary = documents.find(
      (doc: { sourceSlot: string; sourceRecordId: number }) =>
        doc.sourceSlot === "file" && doc.sourceRecordId === drawing.id,
    );
    expect(primary).toBeTruthy();
    const reviewer = users.items.find(
      (user: { phoneNumber: string }) => user.phoneNumber === TEST_USERS.sale.phoneNumber,
    );
    expect(reviewer).toBeTruthy();
    const approveFixture = async (projectDocumentIds: number[]) => {
      const createdReview = await api.post(`/api/design-projects/${designId}/reviews`, {
        headers: { ...headers, "Idempotency-Key": randomUUID() },
        data: {
          stage: "ShopDrawing",
          title: "NICON – Hồ sơ kết cấu được khách duyệt",
          recipientUserIds: [reviewer.id],
          projectDocumentIds,
        },
      });
      expect(createdReview.ok(), await createdReview.text()).toBe(true);
      const reviewId = (await createdReview.json()).id;
      fixtureSql(
        `UPDATE design_reviews
          SET Status=N'ClientApproved', ClientSubmittedAt=SYSUTCDATETIME(), ClientDecidedAt=SYSUTCDATETIME(),
              ClientDecisionRecordedByUserId=CreatedByUserId, ClientAcceptanceDocumentId=${acceptanceId},
              ClientAcceptanceSignedBy=N'Đại diện khách hàng kiểm thử', ClientAcceptanceSignedAt=SYSUTCDATETIME()
          WHERE Id=${reviewId} AND DesignProjectId=${designId};`,
      );
    };
    await approveFixture([supplementaryId]);
    fixtureSql(`UPDATE shop_drawings SET Status=N'Approved' WHERE Id=${drawing.id};`);
    const created = await api.post("/api/ifc-releases", {
      headers: architectHeaders,
      data: { designProjectId: designId, title: "IFC – Kết cấu nhà xưởng Long Thành" },
    });
    expect(created.status(), await created.text()).toBe(201);
    releaseId = (await created.json()).id;
    const bundled = await api.post(`/api/ifc-releases/${releaseId}/items`, {
      headers: architectHeaders,
      data: { shopDrawingIds: [drawing.id] },
    });
    expect(bundled.ok(), await bundled.text()).toBe(true);
    const added = await api.post(`/api/ifc-releases/${releaseId}/recipients`, {
      headers: architectHeaders,
      data: {
        recipientUserId: receiver.id,
        name: receiver.fullName,
        recipientTypeCode: "other",
      },
    });
    expect(added.ok(), await added.text()).toBe(true);
    const recipientId = (await added.json()).recipients.find(
      (row: { recipientUserId?: number }) => row.recipientUserId === receiver.id,
    ).id;
    // The primary file does not match the client-approved documents: sending is blocked.
    const blocked = await submitIfcRelease(api, releaseId!);
    expect(blocked.status()).toBe(400);
    expect((await blocked.json()).code).toBe("IFC_PRIMARY_FILE_NOT_APPROVED");
    const kept = await api.get(`/api/ifc-releases/${releaseId}`, { headers });
    expect((await kept.json()).status).toBe("Draft");
    // A new client-approved review includes both B and the actual primary A.
    await approveFixture([supplementaryId, primary.id]);
    await loginInBrowserAs(page, TEST_USERS.procurement);
    await page.goto(`/admin/procurement-control?projectId=${rootId}&tab=ifc`);
    await expect(page.getByTestId("procurement-ifc-inbox")).toContainText(
      "Chưa có hồ sơ IFC đã phát hành",
    );
    await releaseIfcThroughApproval(api, releaseId!);
    await page.reload();
    const packet = page.getByTestId(`procurement-ifc-${recipientId}`);
    await expect(packet).toContainText("IFC – Kết cấu nhà xưởng Long Thành");
    const contentResponse = page.waitForResponse(
      (response) =>
        response.url().includes(`/ifc/${recipientId}/items/`) &&
        response.url().endsWith("/content"),
    );
    await packet.getByRole("button", { name: /Xem trước|Preview/ }).click();
    const downloaded = await contentResponse;
    expect(downloaded.status()).toBe(200);
    expect(await downloaded.body()).toEqual(bytes);
    await expect(page.getByRole("dialog").locator("img")).toBeVisible();
    await page.keyboard.press("Escape");
    const receiptResponse = page.waitForResponse((response) =>
      response.url().endsWith(`/ifc/${recipientId}/acknowledge`),
    );
    await packet.getByRole("button", { name: "Xác nhận đã nhận IFC", exact: true }).click();
    const received = await receiptResponse;
    expect(received.ok(), await received.text()).toBe(true);
    const timestamp = (await received.json()).acknowledgedAt;
    await page.reload();
    await expect(packet).toContainText("Đã nhận");
    await expect(
      packet.getByRole("button", { name: "Xác nhận đã nhận IFC", exact: true }),
    ).toHaveCount(0);
    // Change the fixture checksum, then prove the live UI explains the block.
    fixtureSql(
      `UPDATE ifc_release_items SET ReleasedFileSha256=REPLICATE('0',64) WHERE IfcReleaseId=${releaseId};`,
    );
    for (const scenario of [
      { lang: "vi", width: 390, heading: "Hồ sơ IFC nhận", text: "Liên hệ Thiết kế" },
      { lang: "en", width: 768, heading: "Received IFC dossiers", text: "Ask Design" },
      { lang: "zh", width: 1440, heading: "收到的IFC档案", text: "联系设计" },
      { lang: "ja", width: 390, heading: "受信IFC図書", text: "設計部門" },
    ]) {
      await page.evaluate(
        (language) => localStorage.setItem("nicon_lang", language),
        scenario.lang,
      );
      await page.setViewportSize({ width: scenario.width, height: 900 });
      await page.reload();
      await expect(
        page.getByTestId("procurement-ifc-inbox").getByRole("heading", { name: scenario.heading }),
      ).toBeVisible();
      await expect(packet).toBeVisible();
      await packet.getByRole("button").first().click();
      await expect(page.getByTestId("procurement-ifc-inbox")).toContainText(scenario.text);
      await page.keyboard.press("Escape");
      await expect(page.getByRole("dialog")).not.toBeVisible();
      await expect(
        page.getByTestId("procurement-ifc-inbox").getByText(scenario.text, { exact: false }),
      ).toBeVisible();
      expect(
        await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1),
      ).toBe(true);
      await page.screenshot({ path: testInfo.outputPath(`ifc-receipt-${scenario.lang}.png`) });
    }
    const receipt = await api.get(`/api/operational-projects/${rootId}/procurement/ifc`, {
      headers: { Authorization: `Bearer ${await loginAs(TEST_USERS.procurement)}` },
    });
    expect((await receipt.json()).items[0].acknowledgedAt).toBe(timestamp);
    await loginInBrowserAs(page, TEST_USERS.superAdmin);
    await page.evaluate(() => localStorage.setItem("nicon_lang", "vi"));
    await page.goto(`/admin/design-projects/${designId}?tab=ifc`);
    await page.getByTestId(`ifc-row-${releaseId}`).click();
    await expect(page.getByTestId(`ifc-recipient-${recipientId}`)).toContainText(receiver.fullName);
    await expect(page.getByTestId(`ifc-recipient-${recipientId}`)).toContainText("Đã xác nhận");
    const source = await (await api.get(`/api/ifc-releases/${releaseId}`, { headers })).json();
    const sourceReceipt = source.recipients.find((row: { id: number }) => row.id === recipientId);
    expect(sourceReceipt.acknowledgedByUserId).toBe(receiver.id);
    expect(sourceReceipt.acknowledgedAt).toBe(timestamp);
    await expect(page.getByTestId(`ifc-recipient-ack-${recipientId}`)).toHaveCount(0);
    expect(browserErrors).toEqual([]);
  } finally {
    // Unfreeze only this test's fixture; normal aggregate cleanup stages files.
    if (releaseId)
      fixtureSql(
        `DELETE FROM ifc_release_decisions WHERE IfcReleaseId=${releaseId}; DELETE FROM ifc_release_recipients WHERE IfcReleaseId=${releaseId}; DELETE FROM ifc_release_items WHERE IfcReleaseId=${releaseId}; DELETE FROM ifc_releases WHERE Id=${releaseId};`,
      );
    if (designId) {
      // Remove only this fixture's simulated client-approval records.
      fixtureSql(
        `DELETE FROM design_review_documents WHERE DesignReviewId IN (SELECT Id FROM design_reviews WHERE DesignProjectId=${designId}); DELETE FROM design_review_recipients WHERE DesignReviewId IN (SELECT Id FROM design_reviews WHERE DesignProjectId=${designId}); DELETE FROM design_reviews WHERE DesignProjectId=${designId};`,
      );
      // Shop drawings can no longer be deleted on their own (N-03: cancel with a reason). The fixture
      // file never reached Drive, so drop its path; otherwise the project delete waits on that file.
      fixtureSql(
        `UPDATE shop_drawings SET Status=N'Rejected', FilePath=NULL WHERE DesignProjectId=${designId};`,
      );
      // The isolated released fixture bypasses Drive. Retire only its host-only
      // replica; deleting the project root below removes the drawing and its file.
      if (rootId && drawingId)
        fixtureSql(
          `UPDATE project_documents SET DesiredOperation=N'None', SyncStatus=N'Deleted', DeletedAt=SYSUTCDATETIME(), NextSyncAttemptAt=NULL WHERE OperationalProjectId=${rootId} AND SourceEntityType=N'ShopDrawing' AND SourceRecordId=${drawingId} AND SourceType=N'ExistingManagedFile' AND DriveFileId IS NULL AND DeletedAt IS NULL;`,
        );
      if (rootId) {
        const remaining = await (
          await api.get(`/api/operational-projects/${rootId}/documents`, { headers })
        ).json();
        for (const document of remaining.filter(
          (doc: { sourceType: string }) => doc.sourceType === "ManualUpload",
        )) {
          const deleted = await api.delete(
            `/api/operational-projects/${rootId}/documents/${document.id}`,
            { headers },
          );
          expect(deleted.status(), await deleted.text()).toBe(204);
        }
      }
    }
    if (rootId) await hardDeleteBusinessRoot(api, headers, `/api/operational-projects/${rootId}`);
    await hardDeleteBusinessRoot(api, headers, `/api/customers/${customerId}`);
  }
});
