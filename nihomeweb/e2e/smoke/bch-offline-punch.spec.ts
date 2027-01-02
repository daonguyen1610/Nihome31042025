import { crc32, deflateSync } from "node:zlib";
import { test, expect, TEST_USERS } from "../fixtures/auth";
import {
  createDesignProject,
  createOwnCustomer,
  getOperationalProjectId,
} from "../fixtures/designProjects";
import { addProjectMember, seededUserId, endAddedProjectMembers } from "../fixtures/seededUsers";

// An uncompressed RGB image crosses the chunk boundary without trailing junk.
function png(side: number) {
  const chunk = (type: string, bytes: Buffer) => {
    const block = Buffer.alloc(bytes.length + 12);
    block.writeUInt32BE(bytes.length);
    block.write(type, 4);
    bytes.copy(block, 8);
    block.writeUInt32BE(crc32(block.subarray(4, -4)), block.length - 4);
    return block;
  };
  const header = Buffer.alloc(13);
  header.writeUInt32BE(side);
  header.writeUInt32BE(side, 4);
  header[8] = 8;
  header[9] = 2;
  const pixels = Buffer.alloc(side * (side * 3 + 1));
  return Buffer.concat([
    Buffer.from("89504e470d0a1a0a", "hex"),
    chunk("IHDR", header),
    chunk("IDAT", deflateSync(pixels, { level: 0 })),
    chunk("IEND", Buffer.alloc(0)),
  ]);
}

test.afterEach(endAddedProjectMembers);

const uploadInterruptions = ["multipart", "second chunk", "lost receipt"];
const detailChanges = [
  "a status change in the same cycle",
  "a failed evidence reload after a status change",
  "reopening the item",
];
const scenarios = [
  ...uploadInterruptions,
  "reopen",
  "account switch",
  "session expiry",
  "switch project before save",
  "second photo before save",
  "loss of project access",
  "reconnect before save",
  "reconnect with refused refresh",
  "reconnect with camera open",
  ...detailChanges,
];
for (const interruption of scenarios) {
  const detailChange = detailChanges.includes(interruption);
  const testName = detailChange
    ? `An unsaved Punch photo survives ${interruption}`
    : `Punch photo survives offline reload after ${interruption}`;
  test(testName, async ({ api, loginAs, loginInBrowserAs, page, context }) => {
    test.slow();
    const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
    const customerId = await createOwnCustomer(api, headers, "Punch");
    const projectManagerUserId = await seededUserId(api, headers, TEST_USERS.pm);
    const createProject = async (name: string) => {
      const design = await createDesignProject(api, {
        headers,
        customerId,
        projectManagerUserId,
        name,
      });
      const project = await getOperationalProjectId(api, headers, design);
      await addProjectMember(
        api,
        headers,
        project,
        TEST_USERS.siteQaQc,
        "SiteEngineer",
        "KS QA/QC",
      );
      return project;
    };
    const projectId = await createProject(`Punch offline ${Date.now()}`);
    const actor = { Authorization: `Bearer ${await loginAs(TEST_USERS.siteQaQc)}` };
    const title = `Wall crack ${Date.now()}`;
    const created = await api.post("/api/punch-items", {
      headers: actor,
      data: { operationalProjectId: projectId, title },
    });
    expect(created.status()).toBe(201);
    const { id } = await created.json();
    const evidence = `/api/punch-items/${id}/evidence`;
    const waitForUpload = () =>
      page.waitForResponse(
        (r) => r.url().endsWith(evidence) && r.request().method() === "POST" && r.status() === 204,
      );
    await loginInBrowserAs(page, TEST_USERS.siteQaQc);
    if (detailChange) {
      await page.goto(`/admin/construction/punchlist?projectId=${projectId}`);
      await page.locator(`[data-testid="punch-view-${id}"]:visible`).click();
      await page.locator('input[capture="environment"]').setInputFiles({
        name: "wall.png",
        mimeType: "image/png",
        buffer: png(8),
      });
      const save = page.getByTestId("save-photo");
      await expect(save).toBeEnabled();
      const failedReload = interruption === "a failed evidence reload after a status change";
      if (failedReload)
        await page.route(`**${evidence}`, (route) => route.fulfill({ status: 503 }), { times: 1 });
      const refreshed = page.waitForResponse(
        (r) => r.url().endsWith(evidence) && r.request().method() === "GET",
      );
      await page.getByTestId("punch-start").click();
      await expect(page.getByTestId("punch-fix")).toBeVisible();
      expect((await refreshed).status()).toBe(failedReload ? 503 : 200);
      if (failedReload) await expect(page.getByRole("dialog").getByRole("alert")).toBeVisible();
      if (interruption === "reopening the item") {
        await page.getByTestId("punch-reopen").click();
        await page.getByTestId("punch-action-confirm").click();
        await expect(page.getByTestId("punch-start")).toBeVisible();
        await expect(page.getByText("wall.png", { exact: true })).toBeVisible();
        await save.click();
        // The page behind the dialog lists the same waiting photo.
        await expect(page.getByRole("dialog").getByTestId("pending-photo")).toContainText(
          /đã mở lại|reopened/i,
        );
        expect((await (await api.get(evidence, { headers: actor })).json()).files).toHaveLength(0);
        return;
      }
      await expect(page.getByText("wall.png", { exact: true })).toBeVisible();
      const received = waitForUpload();
      await save.click();
      await received;
      const result = await api.get(evidence, { headers: actor });
      expect((await result.json()).files).toMatchObject([{ fileName: "wall.png", reopenCycle: 0 }]);
      return;
    }
    const punchList = "/admin/construction/bch/qa-qc?tab=punchlist";
    const url = `${punchList}&projectId=${projectId}`;
    const switchProject = interruption === "switch project before save";
    if (switchProject) {
      const otherId = await createProject(`Other site ${Date.now()}`);
      await page.goto(`${punchList}&projectId=${otherId}`);
      await page.getByTestId("prepare-punch").click();
      await expect(page.getByTestId("punch-prepared")).toContainText("Other site");
    }
    await page.goto(url);
    await expect(page).toHaveURL(new RegExp(`/bch/qa-qc\\?tab=punchlist&projectId=${projectId}$`));
    await page.waitForFunction(() => Boolean(navigator.serviceWorker.controller));
    await page.getByTestId("prepare-punch").click();
    await expect(page.getByTestId("punch-prepared")).toBeVisible();

    const reconnect = interruption.startsWith("reconnect");
    const refused = interruption === "reconnect with refused refresh";
    const accessLost = interruption === "loss of project access";
    const expired = interruption === "session expiry";
    const secondPhoto = interruption === "second photo before save";
    if (!uploadInterruptions.includes(interruption)) {
      await context.setOffline(true);
      await page.reload({ waitUntil: "domcontentloaded" });
      // An unassigned photo stays on the device after sign-in.
      if (!refused) {
        await page.locator("#capture-punch").click();
        await page.getByRole("option").filter({ hasText: title }).click();
      }
      const photo = {
        name: "private.png",
        mimeType: "image/png",
        buffer: png(8),
      };
      if (reconnect) {
        const chooser = page.waitForEvent("filechooser");
        await page.getByRole("button", { name: /chụp ảnh|take photo/i }).click();
        const camera = await chooser;
        const save = page.getByTestId("save-photo");
        if (interruption !== "reconnect with camera open") {
          await camera.setFiles(photo);
          await expect(save).toBeVisible();
        }
        if (refused) {
          await page.route("**/api/users/me", (route) => route.fulfill({ status: 401 }), {
            times: 1,
          });
          await page.route("**/api/auth/refresh", (route) => route.fulfill({ status: 401 }));
        }
        const probe = page.waitForResponse("**/api/system/health");
        await context.setOffline(false);
        expect((await probe).ok()).toBe(true);
        if (interruption === "reconnect with camera open") await camera.setFiles(photo);
        await expect(page.getByText(photo.name, { exact: true })).toBeVisible();
        if (refused) {
          const rejection = page.waitForResponse("**/api/auth/refresh");
          await save.click();
          expect((await rejection).status()).toBe(401);
          await page.waitForURL(/\/login/);
          await loginInBrowserAs(page, TEST_USERS.siteQaQc);
          await page.goto(url);
          await expect(page.getByTestId("pending-photo")).toContainText(photo.name);
          return;
        }
        const received = waitForUpload();
        await save.click();
        await received;
        const result = await api.get(evidence, { headers: actor });
        expect((await result.json()).files).toMatchObject([
          { fileName: photo.name, reopenCycle: 0 },
        ]);
        return;
      }
      const camera = page.locator('input[capture="environment"]');
      await camera.setInputFiles(photo);
      const otherProject = page.getByRole("button", { name: /Other site/ });
      const take = page.getByRole("button", { name: /chụp ảnh|take photo/i });
      const pick = page.getByRole("button", { name: /chọn ảnh|choose photo/i });
      await expect(page.getByTestId("save-photo")).toBeVisible();
      if (switchProject) await expect(otherProject).toBeDisabled();
      if (secondPhoto) {
        await expect(take).toBeDisabled();
        await expect(pick).toBeDisabled();
        await camera.setInputFiles({ ...photo, name: "second.png" });
        await page.locator('input[type="file"]:not([capture])').setInputFiles({
          ...photo,
          buffer: Buffer.from("invalid"),
        });
        await expect(page.getByText(photo.name, { exact: true })).toBeVisible();
      }
      if (interruption === "account switch") {
        await page.evaluate(() => {
          navigator.storage.estimate = async () => ({ quota: 100, usage: 100 });
        });
        await page.getByTestId("save-photo").click();
        await expect(page.getByRole("alert")).toContainText(/dung lượng|available space/i);
        await expect(page.getByTestId("pending-photo")).toHaveCount(0);
        await page.evaluate(() => Reflect.deleteProperty(navigator.storage, "estimate"));
      }
      await page.getByTestId("save-photo").click();
      const pending = page.getByTestId("pending-photo");
      await expect(pending).toContainText("private.png");
      if (switchProject) {
        await otherProject.click();
        await expect(page.getByTestId("punch-prepared")).toContainText("Other site");
        await page.getByRole("button", { name: /Punch offline/ }).click();
        await expect(pending).toContainText(title);
        return;
      }
      if (secondPhoto) {
        await expect(take).toBeEnabled();
        await expect(pick).toBeEnabled();
        await expect(pending).toHaveCount(1);
        return;
      }
      if (accessLost) {
        await endAddedProjectMembers();
        await context.setOffline(false);
        await page.getByTestId("blocked-photos").click();
        await expect(pending).toContainText(/không truy cập được|access unavailable/i);
        await expect(pending).not.toContainText(title);
        await expect(pending).not.toContainText(photo.name);
        await pending.getByRole("button", { name: /thử gửi lại|retry upload/i }).click();
        await expect(pending.getByRole("alert")).toBeVisible();
        const download = page.waitForEvent("download");
        await pending.getByRole("button", { name: /lưu ra máy|save a copy/i }).click();
        expect((await download).suggestedFilename()).toBe(photo.name);
        const discard = /bỏ ảnh|discard photo/i;
        await pending.getByRole("button", { name: discard }).click();
        await page.getByRole("alertdialog").getByRole("button", { name: discard }).click();
        await expect(pending).toHaveCount(0);
        return;
      }
      if (interruption === "reopen") {
        for (const status of ["InProgress", "Open"]) {
          const response = await api.post(`/api/punch-items/${id}/status`, {
            headers: actor,
            data: { status },
          });
          expect(response.ok()).toBe(true);
        }
        await context.setOffline(false);
        await expect(pending).toContainText(/đã mở lại|reopened/i);
        expect((await (await api.get(evidence, { headers: actor })).json()).files).toHaveLength(0);
      } else {
        if (expired) {
          // Expiry while the app is closed bypasses the logout handler.
          await page.goto("about:blank");
          await context.clearCookies();
          await page.goto(url, { waitUntil: "domcontentloaded" });
          await expect(
            page.getByText(/đăng nhập lại bằng tài khoản đã lưu|sign in again/i),
          ).toBeVisible();
          await expect(page.getByTestId("punch-prepared")).toHaveCount(0);
        } else {
          await page.getByTestId("offline-logout").click();
          await page.getByTestId("keep-photos").click();
        }
        await expect(pending).toHaveCount(0);
        await context.setOffline(false);
        await page.waitForURL(/\/login/);
        const posts: string[] = [];
        page.on("request", (request) => {
          if (request.method() === "POST" && request.url().endsWith(evidence))
            posts.push(request.url());
        });
        await loginInBrowserAs(page, TEST_USERS.pm);
        await page.goto(punchList);
        await expect(page.getByTestId("other-work")).toBeVisible();
        await expect(page.getByText("private.png", { exact: false })).toHaveCount(0);
        await expect(pending).toHaveCount(0);
        await loginInBrowserAs(page, TEST_USERS.siteQaQc);
        expect(posts).toEqual([]);
        const received = waitForUpload();
        if (expired) {
          await context.setOffline(true);
          await page.goto(url, { waitUntil: "domcontentloaded" });
          await expect(pending).toContainText(photo.name);
          await expect(page.getByTestId("punch-prepared")).toHaveCount(0);
          const actions = [/rút ảnh|withdraw/i, /lưu ra máy|save a copy/i, /bỏ ảnh|discard photo/i];
          for (const name of actions)
            await expect(pending.getByRole("button", { name })).toBeEnabled();
          await context.setOffline(false);
        } else {
          await page.goto(url);
        }
        await received;
        await expect(pending).toHaveCount(0);
        await expect(page.getByTestId("punch-prepared")).toHaveCount(0);
      }
      return;
    }

    const large = interruption === "second chunk";
    const offsets: string[] = [];
    let interrupted = false;
    await page.route(large ? "**/upload-sessions/*/chunks?*" : `**${evidence}`, async (route) => {
      const request = route.request();
      const offset = new URL(request.url()).searchParams.get("offset");
      if (offset !== null) offsets.push(offset);
      if (interrupted || (large ? offset === "0" : request.method() !== "POST"))
        return route.continue();
      if (interruption === "lost receipt") expect((await route.fetch()).status()).toBe(204);
      await context.setOffline(true);
      await route.abort("connectionfailed");
      interrupted = true;
    });

    await page.locator("#capture-punch").click();
    await page.getByRole("option").filter({ hasText: title }).click();
    await page.locator('input[capture="environment"]').setInputFiles({
      name: "wall.png",
      mimeType: "image/png",
      buffer: png(large ? 1800 : 8),
    });
    await page.getByTestId("save-photo").click();
    await expect.poll(() => interrupted, { timeout: 20000 }).toBe(true);
    await page.reload({ waitUntil: "domcontentloaded" });
    await expect(page.getByTestId("pending-photo")).toContainText("wall.png");
    await expect(
      page.getByTestId("pending-photo").getByRole("button", { name: /rút ảnh|withdraw/i }),
    ).toBeVisible();
    const received = waitForUpload();
    await context.setOffline(false);
    await received;
    await expect(page.getByTestId("punch-prepared")).toBeVisible();
    await expect(page.getByTestId("pending-photo")).toHaveCount(0);
    if (large) expect(offsets).toEqual(["0", "8388608", "8388608"]);
    const result = await api.get(evidence, { headers: actor });
    expect((await result.json()).files).toMatchObject([{ fileName: "wall.png", reopenCycle: 0 }]);
    await expect
      .poll(async () => {
        const audit = await api.get("/api/audit-logs", {
          headers,
          params: { action: "punch-item.evidence.add", resourceId: id },
        });
        return (await audit.json()).total;
      })
      .toBe(1);
  });
}
