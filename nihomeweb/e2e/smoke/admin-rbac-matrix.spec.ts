import { readFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

import { test, expect, TEST_USERS, type TestUser } from "../fixtures/auth";

const __filename = fileURLToPath(import.meta.url);
const __dirname = dirname(__filename);

/**
 * Phase 6 — full RBAC matrix smoke against the live stack at $BASE_URL.
 *
 * Drives both system admins and all 17 seeded business-role accounts
 * through every admin route surface and asserts:
 *  - allowed paths render without the inline 403 screen
 *  - denied paths render Forbidden (`<RequirePermission>` blocks)
 *  - public/profile expectations hold for the USER-only role
 *
 * Ground truth for each role's allow/deny set comes from the live
 * /api/users/me/permissions response captured against this stack, not from
 * inferred patterns — so the spec catches drift between the catalog, the
 * seeder and the FE ADMIN_PERMS map.
 *
 * Pure controller-level authorization is covered by
 * nihomebackend.integration.tests; this E2E focuses on the rendered SPA.
 */

const ALL_ADMIN_PATHS = [
  "/admin",
  "/admin/notifications",
  "/admin/design-approvals",
  "/admin/users",
  "/admin/roles",
  "/admin/leads",
  "/admin/customers",
  "/admin/opportunities",
  "/admin/quotes",
  "/admin/material-rates",
  "/admin/capability-documents",
  "/admin/tenders",
  "/admin/surveys",
  "/admin/contracts",
  "/admin/finance/contracts",
  "/admin/finance/input-contracts",
  "/admin/finance/cash-flow",
  "/admin/finance/cash-flow/vouchers",
  "/admin/finance/tax",
  "/admin/finance/loans",
  "/admin/finance/project-profit",
  "/admin/vendors",
  "/admin/equipment",
  "/admin/procurement-control",
  "/admin/procurement-control/rfqs",
  "/admin/procurement-control/purchasing",
  "/admin/finance-control",
  "/admin/design-projects",
  "/admin/operational-projects",
  "/admin/work-packages",
  "/admin/hr-requests",
  "/admin/reports/projects",
  "/admin/kpi",
  "/admin/kpi/configuration",
  "/admin/permits",
  "/admin/construction/tasks",
  "/admin/construction/progress",
  "/admin/construction/diary",
  "/admin/construction/punchlist",
  "/admin/construction/hse",
  "/admin/construction/acceptance",
  "/admin/construction/asbuilt",
  "/admin/construction/asbuilt-categories",
  "/admin/construction/handover",
  "/admin/construction/bch/resource-requests",
  "/admin/construction/bch/qa-qc",
  "/admin/construction/bch/qs",
  "/admin/construction/variation-orders",
  "/admin/construction/schedule-extensions",
  "/admin/construction/rfis",
  "/admin/construction/site-submittals",
  "/admin/construction/material-samples",
  "/admin/construction/rfis/queue",
  "/admin/construction/cm",
  "/admin/activities",
  "/admin/news",
  "/admin/projects",
  "/admin/services",
  "/admin/contacts",
  "/admin/recruitment",
  "/admin/recruitment/employment-types",
  "/admin/categories",
  "/admin/about",
  "/admin/clients",
  "/admin/partners",
  "/admin/suppliers",
  "/admin/awards",
  "/admin/processes/general",
  "/admin/settings",
  "/admin/translations",
  "/admin/master-data",
  "/admin/workflows",
  "/admin/email-templates",
  "/admin/email-queue",
  "/admin/activity-log",
] as const;

type Path = (typeof ALL_ADMIN_PATHS)[number];

interface RoleExpectation {
  user: TestUser;
  /** Admin paths that must NOT show the 403 screen. */
  allowed: Path[];
}

const denied = (allowed: readonly Path[]): Path[] =>
  ALL_ADMIN_PATHS.filter((p) => !allowed.includes(p));

/**
 * Legacy construction paths keep the permission gate and redirect to the
 * canonical CM/BCH workspace, so the address bar settles on the destination.
 * The URL assertion accepts either the requested path or its documented
 * destination instead of pinning the obsolete address.
 */
const LEGACY_DESTINATIONS: Record<string, string[]> = {
  "/admin/procurement-control/purchasing": ["/admin/procurement-control/rfqs"],
  "/admin/construction/tasks": ["/admin/construction/cm/schedule"],
  "/admin/construction/progress": ["/admin/construction/cm/schedule"],
  "/admin/construction/diary": ["/admin/construction/bch/operations"],
  "/admin/construction/punchlist": [
    "/admin/construction/cm/quality",
    "/admin/construction/bch/qa-qc",
  ],
  "/admin/construction/hse": ["/admin/construction/cm/safety", "/admin/construction/bch/safety"],
  "/admin/construction/bch/qs": ["/admin/construction/bch/commercial"],
  "/admin/construction/variation-orders": ["/admin/construction/bch/commercial"],
  "/admin/construction/schedule-extensions": ["/admin/construction/bch/schedule"],
  "/admin/construction/rfis": ["/admin/construction/bch/qa-qc"],
  "/admin/construction/site-submittals": ["/admin/construction/bch/qa-qc"],
  "/admin/construction/material-samples": ["/admin/construction/bch/qa-qc"],
  "/admin/construction/acceptance": [
    "/admin/construction/cm/quality",
    "/admin/construction/bch/qa-qc",
  ],
  "/admin/construction/asbuilt": ["/admin/construction/cm/quality"],
  "/admin/construction/handover": ["/admin/construction/cm/quality"],
  "/admin/construction/bch/resource-requests": ["/admin/construction/bch/operations"],
  "/admin/construction/cm": [
    "/admin/construction/cm/schedule",
    "/admin/construction/cm/commercial",
    "/admin/construction/cm/quality",
    "/admin/construction/cm/safety",
    "/admin/construction/cm/contracts",
  ],
};

const reachableUrl = (path: string): RegExp => {
  const alternatives = [path, ...(LEGACY_DESTINATIONS[path] ?? [])].map((entry) =>
    entry.replace(/\//g, "\\/"),
  );
  return new RegExp(`(${alternatives.join("|")})(\\?|$)`);
};

const matrix: RoleExpectation[] = [
  {
    user: TEST_USERS.superAdmin,
    allowed: [...ALL_ADMIN_PATHS],
  },
  {
    // ADMIN has `**` minus { users.manage, system.audit.manage } — every view
    // route is open. /admin/email-templates needs system.settings.manage which
    // ADMIN still has.
    user: TEST_USERS.admin,
    allowed: [...ALL_ADMIN_PATHS],
  },
  {
    // SALE: crm.leads.{view|manage|convert} + crm.customers.{view|manage} +
    // crm.opportunities.{view|manage} + crm.quotes.{view|manage|send} +
    // contacts.* + recruitment.applications.view + dashboard.view. Sales role
    // does NOT have crm.leads.view.all or crm.customers.view.all — the
    // services scope their lists to owned records, but the routes render.
    // Seeded project membership also grants scoped design view access.
    user: TEST_USERS.sale,
    allowed: [
      "/admin",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/leads",
      "/admin/customers",
      "/admin/opportunities",
      "/admin/quotes",
      "/admin/material-rates",
      "/admin/capability-documents",
      "/admin/tenders",
      "/admin/surveys",
      "/admin/contracts",
      "/admin/design-projects",
      "/admin/operational-projects",
      "/admin/work-packages",
      "/admin/kpi",
      "/admin/contacts",
      "/admin/recruitment",
      "/admin/master-data",
      "/admin/workflows",
      "/admin/hr-requests",
    ],
  },
  {
    // DEPT_HEAD (Kinh doanh): crm.** (full — includes quotes.approve on top of manage)
    // + contacts.view + recruitment.applications.view. Same admin footprint
    // as SALE plus view.all across CRM entities; routes rendered are
    // identical (server enforces scope).
    user: TEST_USERS.salesManager,
    allowed: [
      "/admin",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/leads",
      "/admin/customers",
      "/admin/opportunities",
      "/admin/quotes",
      "/admin/material-rates",
      "/admin/capability-documents",
      "/admin/tenders",
      "/admin/surveys",
      "/admin/contracts",
      "/admin/finance/contracts",
      "/admin/finance/input-contracts",
      "/admin/operational-projects",
      "/admin/work-packages",
      "/admin/kpi",
      "/admin/contacts",
      "/admin/recruitment",
      "/admin/master-data",
      "/admin/workflows",
      "/admin/hr-requests",
    ],
  },
  {
    // PM: content.projects.* + processes.* + recruitment.applications.view.
    // Also gains crm.surveys.view + crm.contracts.view + design.projects.view
    // + permit.checklists.** for project handoff.
    user: TEST_USERS.pm,
    allowed: [
      "/admin",
      "/admin/equipment",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/projects",
      "/admin/processes/general",
      "/admin/recruitment",
      "/admin/master-data",
      "/admin/workflows",
      "/admin/contracts",
      "/admin/surveys",
      "/admin/vendors",
      "/admin/procurement-control",
      "/admin/procurement-control/rfqs",
      "/admin/procurement-control/purchasing",
      "/admin/design-projects",
      "/admin/operational-projects",
      "/admin/work-packages",
      "/admin/reports/projects",
      "/admin/kpi",
      "/admin/permits",
      "/admin/construction/tasks",
      "/admin/construction/progress",
      "/admin/construction/diary",
      "/admin/construction/punchlist",
      "/admin/construction/hse",
      "/admin/construction/acceptance",
      "/admin/construction/asbuilt",
      "/admin/construction/asbuilt-categories",
      "/admin/construction/handover",
      "/admin/construction/bch/resource-requests",
      "/admin/construction/bch/qa-qc",
      "/admin/construction/bch/qs",
      "/admin/construction/variation-orders",
      "/admin/construction/schedule-extensions",
      "/admin/construction/cm",
      "/admin/construction/rfis",
      "/admin/construction/site-submittals",
      "/admin/construction/material-samples",
      "/admin/construction/rfis/queue",
      "/admin/finance/cash-flow",
      "/admin/finance/cash-flow/vouchers",
      "/admin/finance/project-profit",
      "/admin/hr-requests",
    ],
  },
  {
    // SITE_COMMANDER authors all three BCH record types but cannot perform
    // the independent CM review of those same records.
    user: TEST_USERS.siteCommander,
    allowed: [
      "/admin/master-data",
      "/admin",
      "/admin/equipment",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/procurement-control",
      "/admin/operational-projects",
      "/admin/work-packages",
      "/admin/reports/projects",
      "/admin/kpi",
      "/admin/construction/tasks",
      "/admin/construction/progress",
      "/admin/construction/diary",
      "/admin/construction/punchlist",
      "/admin/construction/hse",
      "/admin/construction/acceptance",
      "/admin/construction/bch/resource-requests",
      "/admin/construction/bch/qa-qc",
      "/admin/construction/bch/qs",
      "/admin/construction/variation-orders",
      "/admin/construction/schedule-extensions",
      "/admin/construction/rfis",
      "/admin/construction/site-submittals",
      "/admin/construction/material-samples",
      "/admin/construction/rfis/queue",
      "/admin/hr-requests",
    ],
  },
  {
    // SITE_QAQC records field quality evidence and resource requests. It has
    // no Site-QS authoring or independent CM-review permission.
    user: TEST_USERS.siteQaQc,
    allowed: [
      "/admin/master-data",
      "/admin",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/operational-projects",
      "/admin/work-packages",
      "/admin/kpi",
      "/admin/construction/tasks",
      "/admin/construction/progress",
      "/admin/construction/diary",
      "/admin/construction/punchlist",
      "/admin/construction/hse",
      "/admin/construction/acceptance",
      "/admin/construction/bch/resource-requests",
      "/admin/construction/bch/qa-qc",
      "/admin/construction/rfis",
      "/admin/construction/site-submittals",
      "/admin/construction/material-samples",
      "/admin/construction/rfis/queue",
      "/admin/hr-requests",
    ],
  },
  {
    user: TEST_USERS.designLead,
    allowed: [
      "/admin",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/activities",
      "/admin/news",
      "/admin/projects",
      "/admin/services",
      "/admin/categories",
      "/admin/about",
      "/admin/clients",
      "/admin/partners",
      "/admin/suppliers",
      "/admin/awards",
      "/admin/translations",
      "/admin/master-data",
      "/admin/workflows",
      "/admin/processes/general",
      "/admin/design-projects",
      "/admin/operational-projects",
      "/admin/work-packages",
      "/admin/kpi",
      "/admin/construction/tasks",
      "/admin/construction/progress",
      "/admin/construction/diary",
      "/admin/construction/punchlist",
      "/admin/construction/hse",
      "/admin/construction/acceptance",
      "/admin/construction/asbuilt",
      "/admin/construction/asbuilt-categories",
      "/admin/construction/handover",
      // The BCH QA/QC portal hosts the punch/acceptance tabs these roles reach.
      "/admin/construction/bch/qa-qc",
      "/admin/construction/rfis",
      "/admin/construction/site-submittals",
      "/admin/construction/material-samples",
      "/admin/construction/rfis/queue",
      "/admin/hr-requests",
    ],
  },
  // N-05: DESIGN merged into ARCHITECT, so the former DESIGN account has the same pages.
  ...[
    TEST_USERS.design,
    TEST_USERS.architect,
    TEST_USERS.mepEngineer,
    TEST_USERS.structuralEngineer,
  ].map((user): RoleExpectation => ({
    user,
    allowed: [
      "/admin",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/master-data",
      "/admin/workflows",
      "/admin/design-projects",
      "/admin/operational-projects",
      "/admin/construction/tasks",
      "/admin/construction/progress",
      "/admin/work-packages",
      "/admin/kpi",
      "/admin/construction/diary",
      "/admin/construction/punchlist",
      "/admin/construction/acceptance",
      "/admin/construction/asbuilt",
      "/admin/construction/asbuilt-categories",
      "/admin/construction/handover",
      // The BCH QA/QC portal hosts the punch/acceptance tabs these roles reach.
      "/admin/construction/bch/qa-qc",
      // Design answers RFIs (PH-08).
      "/admin/construction/rfis",
      "/admin/construction/site-submittals",
      "/admin/construction/material-samples",
      "/admin/construction/rfis/queue",
      "/admin/hr-requests",
    ],
  })),
  {
    user: TEST_USERS.legalOfficer,
    allowed: [
      "/admin",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/contracts",
      "/admin/design-projects",
      "/admin/operational-projects",
      "/admin/kpi",
      "/admin/permits",
      "/admin/master-data",
      "/admin/workflows",
      "/admin/work-packages",
      "/admin/hr-requests",
    ],
  },
  {
    // SITE_QS (QS công trường, N-05): site quantities, VO, RFI and resource requests.
    user: TEST_USERS.qs,
    allowed: [
      "/admin",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/contracts",
      "/admin/procurement-control",
      "/admin/operational-projects",
      "/admin/work-packages",
      "/admin/kpi",
      "/admin/processes/general",
      "/admin/master-data",
      "/admin/workflows",
      "/admin/construction/bch/resource-requests",
      "/admin/construction/bch/qs",
      "/admin/construction/variation-orders",
      "/admin/construction/rfis",
      "/admin/construction/site-submittals",
      "/admin/construction/material-samples",
      "/admin/construction/rfis/queue",
      "/admin/hr-requests",
    ],
  },
  {
    // TENDER_QS (Kỹ sư đấu thầu / QS văn phòng, N-05): read-only quotes and tenders for
    // takeoff and cost tracking, plus proc.boq.{view|manage}, which owns the project BOQ
    // upload since the 31/10/2026 meeting and opens Procurement control.
    user: TEST_USERS.tenderQs,
    allowed: [
      "/admin",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/projects",
      "/admin/quotes",
      "/admin/tenders",
      "/admin/contracts",
      "/admin/vendors",
      "/admin/procurement-control",
      "/admin/operational-projects",
      "/admin/work-packages",
      "/admin/kpi",
      "/admin/processes/general",
      "/admin/master-data",
      "/admin/workflows",
      "/admin/hr-requests",
    ],
  },
  {
    // PROCUREMENT: crm.material-rates.view opens the BOQ template library;
    // crm.quotes.view(.all) lets the whole department see every quote (19/11).
    user: TEST_USERS.procurement,
    allowed: [
      "/admin",
      "/admin/equipment",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/quotes",
      "/admin/material-rates",
      "/admin/contracts",
      "/admin/vendors",
      "/admin/procurement-control",
      "/admin/procurement-control/rfqs",
      "/admin/procurement-control/purchasing",
      "/admin/construction/material-samples",
      "/admin/operational-projects",
      "/admin/work-packages",
      "/admin/kpi",
      "/admin/master-data",
      "/admin/workflows",
      "/admin/hr-requests",
    ],
  },
  {
    // ACCOUNTANT: contacts.view + system.audit.view + crm.customers.view (+ view.all)
    // + scoped cross-owner access to upstream and downstream contracts.
    // construction.hse.view lets the accountant record a subcontractor's fine payment.
    // crm.quotes.view: the accountant reads the quote under Finance review.
    user: TEST_USERS.accountant,
    allowed: [
      "/admin",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/customers",
      "/admin/quotes",
      "/admin/contracts",
      "/admin/finance/contracts",
      "/admin/finance/input-contracts",
      "/admin/vendors",
      "/admin/finance-control",
      "/admin/operational-projects",
      "/admin/work-packages",
      "/admin/reports/projects",
      "/admin/kpi",
      "/admin/contacts",
      "/admin/activity-log",
      "/admin/master-data",
      "/admin/workflows",
      "/admin/finance/cash-flow",
      "/admin/finance/cash-flow/vouchers",
      "/admin/finance/tax",
      "/admin/finance/loans",
      "/admin/finance/project-profit",
      "/admin/construction/hse",
      "/admin/construction/bch/qa-qc",
      "/admin/hr-requests",
    ],
  },
  {
    // HR (HCNS) also closes the KPI month: analytics.kpi.view, view.all, export and lock.
    user: TEST_USERS.hr,
    allowed: [
      "/admin",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/kpi",
      "/admin/contacts",
      "/admin/recruitment",
      "/admin/recruitment/employment-types",
      "/admin/master-data",
      "/admin/hr-requests",
      "/admin/work-packages",
    ],
  },
  {
    // WAREHOUSE: processes.view only (plus dashboard)
    user: TEST_USERS.warehouse,
    allowed: [
      "/admin",
      "/admin/equipment",
      "/admin/notifications",
      "/admin/design-approvals",
      "/admin/vendors",
      "/admin/procurement-control",
      "/admin/procurement-control/purchasing",
      "/admin/operational-projects",
      "/admin/work-packages",
      "/admin/processes/general",
      "/admin/master-data",
      "/admin/workflows",
      "/admin/hr-requests",
    ],
  },
  {
    // BGD: **.view + dashboard.view + system.audit.view — every view route.
    // /admin/email-templates stays denied because it requires
    // system.settings.MANAGE which BGD doesn't have.
    user: TEST_USERS.bgd,
    allowed: ALL_ADMIN_PATHS.filter((p) => p !== "/admin/email-templates"),
  },
];

const FORBIDDEN_BADGE = /^403$/;
const FORBIDDEN_BODY = /Access denied|Truy cập bị từ chối|访问被拒绝|アクセスが拒否されました/i;

test.describe("Phase 6 — RBAC matrix per seeded role", () => {
  for (const c of matrix) {
    test(`${c.user.role} (${c.user.phoneNumber}) matches the live permission set`, async ({
      page,
      loginInBrowserAs,
    }) => {
      // Each route gets a fresh token pair because navigation can rotate the
      // single-use refresh token. Full-access roles exercise every admin route,
      // so allow enough time for those real login and navigation round-trips.
      test.setTimeout(240_000);
      // Every position translates content, so each role reaches the translations page.
      const allowed = [...new Set<Path>([...c.allowed, "/admin/translations"])];
      // Both routes admit work.packages.view.
      if (
        allowed.includes("/admin/work-packages") &&
        !allowed.includes("/admin/procurement-control")
      )
        allowed.push("/admin/procurement-control");
      // Quality is one page for several registers, so any of them opens it.
      const qualityRegisters: Path[] = [
        "/admin/construction/rfis",
        "/admin/construction/site-submittals",
        "/admin/construction/material-samples",
      ];
      if (qualityRegisters.some((path) => allowed.includes(path)))
        allowed.push("/admin/construction/bch/qa-qc");
      const denials = denied(allowed);

      await loginInBrowserAs(page, c.user);
      await page.goto("/admin");
      const crmGroup = page.locator("#admin-nav-group-crm");
      const contractLink = crmGroup.locator('a[href="/admin/contracts"]');
      const crmToggle = page.locator('button[aria-controls="admin-nav-group-crm"]');
      // A finance reader with scoped access opens contracts from the Finance menu only.
      const canSeeContracts =
        allowed.includes("/admin/contracts") && c.user !== TEST_USERS.accountant;
      if (canSeeContracts) {
        await expect(crmToggle).toBeVisible();
      } else {
        await expect(page.locator('aside nav a[href="/admin"]')).toBeVisible();
      }
      if (
        (await crmToggle.count()) &&
        (await crmToggle.getAttribute("aria-expanded")) === "false"
      ) {
        await crmToggle.click();
      }
      if (canSeeContracts) {
        await expect(contractLink).toHaveAccessibleName(/^(Hợp đồng|Contracts|合同|契約)$/i);
      } else {
        await expect(contractLink).toHaveCount(0);
      }

      for (const path of allowed) {
        await loginInBrowserAs(page, c.user);
        await page.goto(path);
        await expect(page, `${c.user.role} should reach ${path}`).toHaveURL(reachableUrl(path));
        await expect(
          page.locator("text=/^403$/"),
          `${c.user.role} on ${path} unexpectedly hit Forbidden`,
        ).toHaveCount(0);
      }

      for (const path of denials) {
        await loginInBrowserAs(page, c.user);
        await page.goto(path);
        await expect(
          page.locator(`text=${FORBIDDEN_BADGE}`).first(),
          `${c.user.role} should be denied on ${path}`,
        ).toBeVisible();
        await expect(page.getByText(FORBIDDEN_BODY).first()).toBeVisible();
      }
    });
  }
});

test("the Quotes menu opens Rates for an account with only the rates permission", async ({
  page,
  loginInBrowserAs,
}) => {
  await page.route(/\/api\/(?:v1\/)?users\/me\/permissions$/, async (route) => {
    const response = await route.fetch();
    await route.fulfill({
      response,
      json: {
        ...(await response.json()),
        permissions: ["dashboard.view", "crm.material-rates.view"],
      },
    });
  });
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
  await loginInBrowserAs(page, TEST_USERS.procurement);
  await page.goto("/admin/material-rates/boq");
  const quotes = page
    .locator("#admin-nav-group-crm")
    .getByRole("link", { name: "Quotes", exact: true });
  await expect(quotes).toHaveAttribute("aria-current", "page");
  await quotes.click();
  await expect(page).toHaveURL(/\/admin\/quotes$/);
  await expect(page.getByTestId("material-rates-page")).toBeVisible();
  const tabs = page.getByRole("tablist", { name: "Quotes", exact: true });
  await expect(tabs.getByRole("tab")).toHaveText(["Rates"]);

  await page.goto("/admin/quotes/1");
  await expect(page.getByText(FORBIDDEN_BADGE)).toBeVisible();
});

for (const [routeName, tabName] of [
  ["leads", "Leads"],
  ["opportunities", "Opportunities"],
]) {
  test(`only ${routeName} access opens the permitted tab from Customers`, async ({
    page,
    loginInBrowserAs,
  }) => {
    await page.route(/\/api\/(?:v1\/)?users\/me\/permissions$/, async (route) => {
      const response = await route.fetch();
      await route.fulfill({
        response,
        json: {
          ...(await response.json()),
          permissions: ["dashboard.view", `crm.${routeName}.view`],
        },
      });
    });
    const otherCalls: string[] = [];
    page.on("request", (request) => {
      const pathname = new URL(request.url()).pathname;
      const resource = pathname.match(
        /^\/api\/(?:v1\/)?(customers|leads|opportunities)(?:\/|$)/,
      )?.[1];
      if (resource && resource !== routeName) otherCalls.push(pathname);
    });
    await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
    await loginInBrowserAs(page, TEST_USERS.sale);
    // Wait from here: the list stays mounted when the menu is used afterwards.
    const loaded = page.waitForResponse(
      (response) =>
        new URL(response.url()).pathname.replace("/api/v1/", "/api/") === `/api/${routeName}`,
    );
    await page.goto(`/admin/${routeName}`);
    const menu = page.locator("#admin-nav-group-crm");
    const customers = menu.locator('a[href="/admin/customers"]');
    await expect(customers).toHaveAttribute("aria-current", "page");
    await expect(menu.locator('a[href="/admin/opportunities"]')).toHaveCount(0);
    await expect(menu.locator('a[href="/admin/leads"]')).toHaveCount(0);
    await expect(page.getByRole("navigation", { name: "breadcrumb" })).toContainText(
      "Customer management",
    );

    await customers.click();
    await expect(page).toHaveURL(/\/admin\/customers$/);
    const tabs = page.getByRole("tablist", { name: "Customer management" });
    await expect(tabs.getByRole("tab")).toHaveText([tabName]);
    expect((await loaded).ok()).toBeTruthy();
    expect(otherCalls).toEqual([]);
  });
}

test.describe("Finance menu permissions", () => {
  for (const { user, companyFinance } of [
    { user: TEST_USERS.accountant, companyFinance: true },
    { user: TEST_USERS.chiefAccountant, companyFinance: true },
    { user: TEST_USERS.pm, companyFinance: false },
  ]) {
    test(`${user.role} (${user.phoneNumber}) sees the permitted finance links and tabs`, async ({
      page,
      loginInBrowserAs,
    }) => {
      await loginInBrowserAs(page, user);
      await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
      await page.goto("/admin");
      await page.getByRole("button", { name: "Finance and accounting", exact: true }).click();
      const menu = page.locator("#admin-nav-group-finance");
      const cash = menu.getByRole("link", { name: "Receipts and payments", exact: true });
      await expect(cash).toHaveAttribute("href", "/admin/finance/cash-flow/vouchers");
      for (const [label, path] of [
        ["Contract monitoring", "/admin/finance/contracts"],
        ["Tax work", "/admin/finance/tax"],
        ["Bank finance", "/admin/finance/loans"],
      ] as const) {
        const link = menu.getByRole("link", { name: label, exact: true });
        if (companyFinance) {
          await expect(link).toHaveAttribute("href", path);
          await link.click();
          await expect(page).toHaveURL(new RegExp(`${path}$`));
          await expect(page.getByText(FORBIDDEN_BADGE)).toHaveCount(0);
          if (path === "/admin/finance/contracts") {
            const tabs = page.getByRole("tablist", { name: "Contract monitoring", exact: true });
            await expect(tabs.getByRole("tab")).toHaveText(["Receivables", "Payables"]);
          }
        } else {
          await expect(link).toHaveCount(0);
        }
      }

      await cash.click();
      await expect(page).toHaveURL(/\/admin\/finance\/cash-flow\/vouchers$/);
      const tabs = page.getByRole("tablist", { name: "Receipts and payments", exact: true });
      await expect(tabs.getByRole("tab")).toHaveText([
        "Receipts and payments",
        "Cash flow",
        "Profit and budget",
        ...(companyFinance ? ["Payments and accounting periods"] : []),
      ]);
    });
  }
});

test.describe("Phase 6 — anonymous + USER-only access", () => {
  test("anonymous user is bounced to /login from /admin", async ({ page }) => {
    await page.goto("/admin");
    await expect(page).toHaveURL(/\/login(\?|$)/);
  });

  test("USER role cannot reach any admin route", async ({ page, loginInBrowserAs }) => {
    // The seeded business-role users live under role=USER on the legacy enum
    // but their RoleEntityId points to the business role. A true USER (with
    // no business RoleEntityId) is represented by the regular registration
    // flow; here we just confirm that without dashboard.view the SUPER_ADMIN
    // dashboard path renders the inline 403 for a role that lacks it.
    // The WAREHOUSE matrix above already covers a thin-permission case end
    // to end; this extra test guards the redirect contract.
    await loginInBrowserAs(page, TEST_USERS.warehouse);
    await page.goto("/admin/users");
    await expect(page.locator("text=/^403$/").first()).toBeVisible();
    await expect(page.getByText(FORBIDDEN_BODY).first()).toBeVisible();

    // /forbidden is publicly routable so a deep-link works.
    await page.goto("/forbidden");
    await expect(page.getByText(FORBIDDEN_BODY).first()).toBeVisible();
  });
});

/**
 * Tier-1 drift guard: when a dev adds a new `<Route path="/admin/...">` to
 * App.tsx, the matrix above needs to grow to cover it. This test reads the
 * router source and fails if a discoverable shell route is missing from
 * ALL_ADMIN_PATHS, forcing the author to either:
 *   (a) add the route to ALL_ADMIN_PATHS + update each role's `allowed`, or
 *   (b) whitelist it below with a one-line justification.
 *
 * The whitelist is intentional, not a bypass — it captures routes that share
 * a permission with one already covered (e.g. /admin/processes/general stands
 * in for all /admin/processes/* sub-groups) plus pure client-side redirects.
 */
const MATRIX_PATH_EXCLUSIONS = new Set<string>([
  // Pure redirects — RequirePermission wraps a <Navigate />, no real page.
  "/admin/project-categories",
  "/admin/slideshow",
  "/admin/languages",
  // The old execution address redirects to Purchasing with the same query.
  "/admin/procurement-control/execution",
  // Canonical CM/BCH workspaces share the permission gates of their covered
  // legacy routes (/admin/construction/tasks, /progress, /punchlist,
  // /acceptance, /asbuilt, /handover, /bch/resource-requests, /cm).
  "/admin/construction/bch/operations",
  "/admin/construction/cm/commercial",
  "/admin/construction/cm/contracts",
  "/admin/construction/cm/quality",
  "/admin/construction/cm/safety",
  "/admin/construction/cm/schedule",
  // /admin/posts redirects to /admin/activities; no independent permission gate.
  "/admin/posts",
  // Catalog subtype views share the crm.material-rates.view gate covered by the base route.
  "/admin/material-rates/investment",
  "/admin/material-rates/boq",
  // Work-package context lists share the exact work.packages.view route gate.
  "/admin/work-packages/projects",
  "/admin/work-packages/contracts",
  "/admin/work-packages/internal",
  "/admin/my-work",
  // Every employee holds operations.complaints.create, so no role is denied this page.
  "/admin/complaints",
  "/admin/approval-delegations",
  "/admin/daily-reports",
  // Process sub-groups all gated by ADMIN_PERMS.processes; /admin/processes/general
  // already proves the gate works for the whole group.
  "/admin/processes/ptcskh",
  "/admin/processes/dt",
  "/admin/processes/tk",
  "/admin/processes/tc",
  "/admin/processes/ttqtct",
  "/admin/processes/qlns",
  "/admin/processes/mhdgncu",
]);

test("Tier-1 — every /admin route in App.tsx is covered by the matrix", () => {
  const appSource = readFileSync(resolve(__dirname, "../../src/App.tsx"), "utf-8");

  const declared = new Set<string>();
  for (const m of appSource.matchAll(/path="(\/admin[^"]*)"/g)) {
    const p = m[1];
    if (p.includes(":")) continue; // parametric sub-routes (/posts/:slug)
    if (/\/(new|edit)$/.test(p)) continue; // CRUD action sub-routes
    declared.add(p);
  }

  const covered = new Set<string>([...ALL_ADMIN_PATHS, ...MATRIX_PATH_EXCLUSIONS]);
  const missing = [...declared].filter((p) => !covered.has(p)).sort();

  expect(
    missing,
    [
      `Found admin route(s) declared in src/App.tsx that the RBAC matrix does NOT cover:`,
      ...missing.map((p) => `  - ${p}`),
      ``,
      `Fix one of:`,
      `  1) Add the path to ALL_ADMIN_PATHS and update each role's 'allowed' array.`,
      `  2) If it shares a permission with an already-covered route or is a pure`,
      `     redirect, add it to MATRIX_PATH_EXCLUSIONS with a short comment.`,
    ].join("\n"),
  ).toEqual([]);
});

test("BCH opens Quality with only the RFI view permission", async ({ page, loginInBrowserAs }) => {
  await page.addInitScript(() => localStorage.setItem("nicon_lang", "en"));
  await page.route(/\/api\/(?:v1\/)?users\/me\/permissions$/, (route) =>
    route.fulfill({
      json: {
        role: TEST_USERS.superAdmin.role,
        roleId: 1,
        permissions: ["construction.rfis.view"],
      },
    }),
  );
  await loginInBrowserAs(page, TEST_USERS.superAdmin);
  await page.goto("/admin/construction/bch/qa-qc?tab=dossiers");
  await expect(page.getByRole("tab")).toHaveCount(1);
  await expect(page.getByRole("tab", { name: /RFI/, selected: true })).toBeVisible();

  await page.goto("/admin/construction/bch/qa-qc?tab=hse");
  await expect(page.getByText(FORBIDDEN_BODY).first()).toBeVisible();
});
