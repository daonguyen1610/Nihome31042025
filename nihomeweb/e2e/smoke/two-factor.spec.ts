import { createHmac } from "node:crypto";
import type { Page } from "@playwright/test";
import { test, expect, TEST_USERS } from "../fixtures/auth";

/** RFC 6238 code for the base32 key shown on the setup screen. */
function totp(secret: string): string {
  const bits = [...secret.replace(/\s/g, "")]
    .map((c) => "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".indexOf(c).toString(2).padStart(5, "0"))
    .join("");
  const key = Buffer.from(bits.match(/.{8}/g)!.map((byte) => parseInt(byte, 2)));
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30_000)));
  const hash = createHmac("sha1", key).update(counter).digest();
  const offset = hash[hash.length - 1] & 0x0f;
  return String((hash.readUInt32BE(offset) & 0x7fffffff) % 1_000_000).padStart(6, "0");
}

async function signIn(page: Page, phone: string, password: string): Promise<void> {
  await page.goto("/login");
  await page.locator("#login-identifier").fill(phone);
  await page.locator("#login-password").fill(password);
  await page.locator("#login-password").press("Enter");
}

test("a switched-on account sets up the authenticator, then uses a recovery code", async ({
  page,
  api,
  loginAs,
}) => {
  const headers = { Authorization: `Bearer ${await loginAs(TEST_USERS.superAdmin)}` };
  const stamp = String(Date.now()).slice(-8);
  const phone = `09${stamp}`;
  const password = "Admin@123";
  const created = await api.post("/api/users", {
    headers,
    data: {
      phoneNumber: phone,
      fullName: "Lê Minh Anh",
      email: `two-factor.${stamp}@nihome.vn`,
      password,
      role: "SALE",
    },
  });
  expect(created.status()).toBe(201);
  const { id } = await created.json();

  try {
    const on = await api.put(`/api/users/${id}/two-factor`, { headers, data: { required: true } });
    expect(on.status()).toBe(204);

    await signIn(page, phone, password);
    await expect(page.locator("img[src^='data:image/png']")).toBeVisible();
    // The key sits in a closed <details>, so innerText would be empty.
    const secret = (await page.locator("p.font-mono").textContent()) ?? "";
    await page.locator("#two-factor-code").fill(totp(secret));
    await page.locator("#two-factor-code").press("Enter");
    const codes = page.locator("ul.font-mono li");
    await expect(codes).toHaveCount(10);
    const recovery = await codes.first().innerText();
    await page.locator("ul.font-mono ~ button").click();
    await expect(page).not.toHaveURL(/\/login/);

    await page.context().clearCookies();
    await signIn(page, phone, password);
    await page.locator("#two-factor-code").fill(recovery);
    await page.locator("#two-factor-code").press("Enter");
    await expect(page).not.toHaveURL(/\/login/);
  } finally {
    await api.patch(`/api/users/${id}/toggle-active`, { headers });
  }
});
