import { defineConfig, devices } from "@playwright/test";

/**
 * E2E test config for the Nihome frontend.
 *
 * Scope: real-browser checks that integration tests cannot cover —
 *   - SPA renders cleanly across public routes (no JS errors, React mounted)
 *   - public detail pages render with seeded entities
 *   - deployment-only contracts (CORS, brute-force tolerance)
 *
 * Pure API behavior (CRUD, auth, validation, contracts) lives in
 * `nihomebackend.integration.tests` and is intentionally NOT duplicated here.
 *
 * BASE_URL points to the running stack. Locally:
 *   docker compose up -d        →  http://localhost:5043
 *   npm run dev (FE only)       →  http://localhost:8080  (with VITE_API_URL set)
 *
 * To watch a headed test in slow motion, set the delay per action in milliseconds:
 *   PLAYWRIGHT_SLOW_MO=800 npm run test:e2e -- <spec> --headed --workers=1
 */
const baseURL = process.env.BASE_URL ?? "http://localhost:5043";
// Shards that run side by side on one runner each write their own report.
const reportDir = process.env.PLAYWRIGHT_REPORT_DIR ?? "playwright-report";

export default defineConfig({
  testDir: "./e2e",
  globalSetup: "./e2e/global-setup.ts",
  outputDir: process.env.PLAYWRIGHT_OUTPUT_DIR ?? "test-results",
  testMatch: "smoke/**/*.spec.ts",
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  // CI exercises one shared SQL database and several specs intentionally
  // mutate seeded RBAC/configuration records. Keep that deployed-stack run
  // serial until every mutable fixture has an isolated database namespace.
  workers: process.env.CI ? 1 : undefined,
  reporter: process.env.CI
    ? [
        ["list"],
        ["html", { open: "never", outputFolder: reportDir }],
        ["junit", { outputFile: `${reportDir}/junit.xml` }],
      ]
    : "list",
  timeout: 30_000,
  expect: { timeout: 5_000 },
  use: {
    baseURL,
    launchOptions: { slowMo: Number(process.env.PLAYWRIGHT_SLOW_MO ?? 0) },
    trace: "retain-on-failure",
    video: "retain-on-failure",
    screenshot: "only-on-failure",
    locale: "en-US",
    actionTimeout: 10_000,
    navigationTimeout: 20_000,
  },
  projects: [{ name: "e2e", use: { ...devices["Desktop Chrome"] } }],
});
