import { test, expect, TEST_USERS, actorId } from "../fixtures/auth";
import { approveDesignStage, isGoogleDriveConnected } from "../fixtures/designProjects";
import { createIfcDesignProject, releaseIfcThroughApproval } from "../fixtures/ifcApproval";

/**
 * NIH-118 / #511 IFC release end-to-end flow. Real-user path through the
 * `docker compose` stack: the API is not mocked. Verifies:
 *
 *   1. SUPER_ADMIN only sets up the fixture: a project with an approved shop
 *      drawing, the design manager (Chủ nhiệm) and the project's PM chính.
 *   2. The architect (the preparer) builds the packet and sends it for approval.
 *   3. The preparer cannot approve his own packet; the Chủ nhiệm checks (step 1)
 *      and the PM chính approves last (step 2).
 *   4. Only the last approval flips the bundled Shop Drawing to Released
 *      (the only writer for that state), and the IFC tab shows the packet as
 *      released.
 */

const uid = () => Math.random().toString(36).slice(2, 8);

test.describe("NIH-118 — IFC Release (real-user flow)", () => {
  test("An IFC packet is released after Chủ nhiệm check and PM approval", async ({
    page,
    api,
    loginAs,
    loginInBrowserAs,
    baseURL,
  }) => {
    test.slow();

    // ---------- 1. Set up a project + approved shop drawing via the API ----------
    const token = await loginAs(TEST_USERS.superAdmin);
    const authHeader = { Authorization: `Bearer ${token}` };
    test.skip(
      !(await isGoogleDriveConnected(api, authHeader)),
      "Requires a connected Google Drive because approved design evidence must be durably synced.",
    );

    // Own customer, never the newest one from the list. Customers are ordered
    // newest first, so borrowing index 0 picks up whatever another spec just
    // created — and when that spec deletes it on the way out, the cascade takes
    // this project with it and the release fails with "project does not exist".
    const unique = uid();
    const created = await api.post("/api/customers", {
      headers: authHeader,
      data: {
        ownerUserId: actorId(authHeader),
        name: `E2E IFC customer ${unique}`,
        type: "Company",
        sourceCode: "referral",
        relationshipStatus: "InProgress",
        taxId: `03${Date.now().toString().slice(-8)}`,
        address: "56 Trần Hưng Đạo, Hà Nội",
        representativeName: `IFC Rep ${unique}`,
        primaryContact: {
          fullName: `IFC Rep ${unique}`,
          phone: `097${Math.floor(1000000 + Math.random() * 8999999)}`,
          email: `ifc-${unique}@nihome.test`,
          isPrimary: true,
        },
      },
    });
    expect(created.ok(), await created.text()).toBeTruthy();
    const customerId: number = (await created.json()).id;

    const projectId = await createIfcDesignProject(api, {
      headers: authHeader,
      name: `E2E-IFC ${uid()}`,
      customerId,
    });

    // Concept → BasicDesign → ShopDrawing
    const optCreate = await api.post("/api/concept-options", {
      headers: authHeader,
      data: { designProjectId: projectId, name: "E2E finalized" },
    });
    const optId = (await optCreate.json()).id as number;
    await approveDesignStage(api, {
      headers: authHeader,
      projectId,
      stage: "Concept",
      category: "DesignConcept",
      sourceEntityType: "ConceptOption",
      sourceRecordIds: [optId],
    });
    const finalized = await api.post(`/api/concept-options/${optId}/status`, {
      headers: authHeader,
      data: { status: "Finalized" },
    });
    expect(finalized.ok(), await finalized.text()).toBeTruthy();
    const basicDocumentIds: number[] = [];
    for (const disciplineCode of ["architecture", "structure", "mep"]) {
      const doc = await api.post("/api/basic-design-docs", {
        headers: authHeader,
        data: {
          designProjectId: projectId,
          disciplineCode,
          title: `${disciplineCode} — E2E BD ${uid()}`,
        },
      });
      expect(doc.ok(), await doc.text()).toBeTruthy();
      const docId = (await doc.json()).id as number;
      basicDocumentIds.push(docId);
      for (const status of ["SubmittedForReview", "InternallyApproved"]) {
        const transition = await api.post(`/api/basic-design-docs/${docId}/status`, {
          headers: authHeader,
          data: { status },
        });
        expect(transition.ok(), await transition.text()).toBeTruthy();
      }
    }
    await approveDesignStage(api, {
      headers: authHeader,
      projectId,
      stage: "BasicDesign",
      category: "DesignBasic",
      sourceEntityType: "BasicDesignDoc",
      sourceRecordIds: basicDocumentIds,
    });
    // Client approval of the Basic Design review already moves the project to Detail Design.
    const advanced = await api.get(`/api/design-projects/${projectId}`, { headers: authHeader });
    expect((await advanced.json()).currentStage).toBe("ShopDrawing");

    // Approved shop drawing to bundle.
    const shopCreate = await api.post("/api/shop-drawings", {
      headers: authHeader,
      data: {
        designProjectId: projectId,
        disciplineCode: "architecture",
        constructionItem: "Móng cọc E2E",
        title: `E2E IFC drawing ${uid()}`,
      },
    });
    expect(shopCreate.ok(), await shopCreate.text()).toBeTruthy();
    const shopId = (await shopCreate.json()).id as number;
    for (const status of ["InReview", "Approved"]) {
      const transition = await api.post(`/api/shop-drawings/${shopId}/status`, {
        headers: authHeader,
        data: { status },
      });
      expect(transition.ok(), await transition.text()).toBeTruthy();
    }
    await approveDesignStage(api, {
      headers: authHeader,
      projectId,
      stage: "ShopDrawing",
      category: "DesignShopDrawing",
      sourceEntityType: "ShopDrawing",
      sourceRecordIds: [shopId],
    });

    // ---------- 2. The architect builds the packet ----------
    const architectHeader = { Authorization: `Bearer ${await loginAs(TEST_USERS.architect)}` };
    const releaseTitle = `E2E release ${uid()}`;
    const createRelease = await api.post("/api/ifc-releases", {
      headers: architectHeader,
      data: { designProjectId: projectId, title: releaseTitle },
    });
    expect(createRelease.status(), await createRelease.text()).toBe(201);
    const releaseId = ((await createRelease.json()) as { id: number }).id;
    const addItems = await api.post(`/api/ifc-releases/${releaseId}/items`, {
      headers: architectHeader,
      data: { shopDrawingIds: [shopId] },
    });
    expect(addItems.ok(), await addItems.text()).toBeTruthy();
    const addRecipient = await api.post(`/api/ifc-releases/${releaseId}/recipients`, {
      headers: architectHeader,
      data: { name: "E2E ABC Corp", recipientTypeCode: "main-contractor" },
    });
    expect(addRecipient.ok(), await addRecipient.text()).toBeTruthy();

    // ---------- 3. Send, check, approve: no one-click release ----------
    const released = await releaseIfcThroughApproval(api, releaseId);
    expect(released.status).toBe("Released");

    // ---------- 4. The browser shows the released packet ----------
    await loginInBrowserAs(page, TEST_USERS.architect);
    await page.goto(`${baseURL}/admin/design-projects/${projectId}?tab=ifc`, {
      waitUntil: "networkidle",
    });
    await page.getByTestId(`ifc-row-${releaseId}`).click();
    await expect(page.getByTestId("ifc-detail")).toContainText(
      /\u0110\u00e3 ph\u00e1t h\u00e0nh|Released/i,
    );

    // The shop drawing is Released via the API (deterministic).
    await expect
      .poll(
        async () => {
          const drawing = await api.get(`/api/shop-drawings/${shopId}`, { headers: authHeader });
          if (!drawing.ok()) return "err";
          return (await drawing.json()).status as string;
        },
        { timeout: 5_000 },
      )
      .toBe("Released");
  });

  // HTTP membership boundaries are exercised by DesignDossierPermissionsControllerTests.
});
