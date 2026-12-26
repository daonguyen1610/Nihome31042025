import { test as base, expect, request, APIRequestContext, Page } from "@playwright/test";

/**
 * Known seeded accounts. Must match nihomebackend Data/DbSeeder.cs.
 * The full docker-compose stack runs the production seeder, so these credentials exist.
 */
export const TEST_USERS = {
  superAdmin: { phoneNumber: "0335240370", password: "Admin@123", role: "SUPER_ADMIN" },
  admin: { phoneNumber: "0911111111", password: "Admin@123", role: "ADMIN" },
  // Admins hold every approval permission, so they join "everyone approves" steps (#634).
  admin2: { phoneNumber: "0922222222", password: "Admin@123", role: "ADMIN" },
  sale: { phoneNumber: "0911000003", password: "Admin@123", role: "SALE" },
  // NICON N-05 (PRD v2 section 4): one Trưởng bộ phận role (DEPT_HEAD) tied to a department.
  salesManager: { phoneNumber: "0911000010", password: "Admin@123", role: "DEPT_HEAD" },
  // DESIGN merged into ARCHITECT.
  design: { phoneNumber: "0911000004", password: "Admin@123", role: "ARCHITECT" },
  designManager: {
    phoneNumber: "0911000011",
    password: "Admin@123",
    role: "DESIGN_MANAGER",
  },
  // Head of Thiết kế (chị Yến, MoM 03/10), formerly DESIGN_LEAD.
  designLead: { phoneNumber: "0911000021", password: "Admin@123", role: "DEPT_HEAD" },
  architect: { phoneNumber: "0911000012", password: "Admin@123", role: "ARCHITECT" },
  mepEngineer: { phoneNumber: "0911000013", password: "Admin@123", role: "MEP_ENGINEER" },
  structuralEngineer: { phoneNumber: "0911000014", password: "Admin@123", role: "STRUCT_ENGINEER" },
  pm: { phoneNumber: "0911000005", password: "Admin@123", role: "PM" },
  // A second PM who approves for the first one while that PM is away (Ủy quyền duyệt).
  pm2: { phoneNumber: "0911000027", password: "Admin@123", role: "PM" },
  siteCommander: { phoneNumber: "0911000019", password: "Admin@123", role: "SITE_COMMANDER" },
  siteQaQc: { phoneNumber: "0911000020", password: "Admin@123", role: "SITE_QAQC" },
  legalOfficer: { phoneNumber: "0911000015", password: "Admin@123", role: "LEGAL_OFFICER" },
  // QS split into QS công trường (SITE_QS) and Kỹ sư đấu thầu / QS văn phòng (TENDER_QS).
  qs: { phoneNumber: "0911000006", password: "Admin@123", role: "SITE_QS" },
  tenderQs: { phoneNumber: "0911000026", password: "Admin@123", role: "TENDER_QS" },
  procurement: { phoneNumber: "0911000016", password: "Admin@123", role: "PROCUREMENT" },
  procurementManager: {
    phoneNumber: "0911000022",
    password: "Admin@123",
    role: "DEPT_HEAD",
  },
  cmHead: { phoneNumber: "0911000023", password: "Admin@123", role: "DEPT_HEAD" },
  chiefAccountant: { phoneNumber: "0911000024", password: "Admin@123", role: "DEPT_HEAD" },
  hrHead: { phoneNumber: "0911000025", password: "Admin@123", role: "DEPT_HEAD" },
  procurementOfficer: { phoneNumber: "0911000017", password: "Admin@123", role: "PROCUREMENT" },
  accountant: { phoneNumber: "0911000007", password: "Admin@123", role: "ACCOUNTANT" },
  hr: { phoneNumber: "0911000018", password: "Admin@123", role: "HR" },
  warehouse: { phoneNumber: "0911000008", password: "Admin@123", role: "WAREHOUSE" },
  bgd: { phoneNumber: "0911000009", password: "Admin@123", role: "BGD" },
} as const;

export interface TestUser {
  phoneNumber: string;
  password: string;
  role: string;
}

export interface AuthFixtures {
  api: APIRequestContext;
  loginAs: (user: TestUser) => Promise<string>;
  loginInBrowserAs: (page: Page, user: TestUser) => Promise<void>;
}

/** Logs a seeded account in through the real endpoint and returns its access token. */
export async function loginToken(api: APIRequestContext, user: TestUser): Promise<string> {
  const res = await api.post("/api/auth/login", {
    data: { phoneNumber: user.phoneNumber, password: user.password },
  });
  expect(res.status(), `login as ${user.role}`).toBe(200);
  return passwordOnly(await res.json(), user).accessToken;
}

/** The answer of a password login that needed no second factor. */
function passwordOnly(
  body: { accessToken?: string; refreshToken?: string; twoFactor?: string },
  user: TestUser,
): { accessToken: string; refreshToken: string } {
  expect(
    body.twoFactor,
    `${user.role} was asked for a second factor: set E2E_SQL_CONTAINER (see e2e/README.md)`,
  ).toBeUndefined();
  return { accessToken: body.accessToken!, refreshToken: body.refreshToken! };
}

export const test = base.extend<AuthFixtures>({
  api: async ({ playwright, baseURL }, use) => {
    const ctx = await request.newContext({ baseURL });
    await use(ctx);
    await ctx.dispose();
  },

  loginAs: async ({ api }, use) => {
    await use((user) => loginToken(api, user));
  },

  loginInBrowserAs: async ({ api, baseURL }, use) => {
    await use(async (page, user) => {
      // Leave a loaded app first: it reloads itself once the cookies belong to someone else,
      // and that reload interrupts the next navigation. A static file keeps the origin, so
      // localStorage and init scripts still work.
      if (page.url() !== "about:blank") await page.goto(`${baseURL}/favicon.svg`);
      // Hit the real login endpoint so we get matching access + refresh tokens.
      const res = await api.post("/api/auth/login", {
        data: { phoneNumber: user.phoneNumber, password: user.password },
      });
      expect(res.status(), `browser login as ${user.role}`).toBe(200);
      const body = passwordOnly(await res.json(), user);
      // authSlice reads these cookies on store init (lib/auth + store/authSlice).
      const url = new URL(baseURL!);
      await page.context().addCookies([
        {
          name: "nicon_access_token",
          value: body.accessToken,
          domain: url.hostname,
          path: "/",
          sameSite: "Strict",
        },
        {
          name: "nicon_refresh_token",
          value: body.refreshToken,
          domain: url.hostname,
          path: "/",
          sameSite: "Strict",
        },
      ]);
    });
  },
});

export { expect };

/** The user id inside the bearer token of API headers, for records that need a picked person. */
export function actorId(headers: Record<string, string>): number {
  const token = headers.Authorization.replace(/^Bearer /, "");
  const claims = JSON.parse(Buffer.from(token.split(".")[1], "base64url").toString());
  return Number(
    claims.nameid ?? claims["http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier"],
  );
}
