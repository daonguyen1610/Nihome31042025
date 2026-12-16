# UI/UX quality assurance report

This report records the actual automated checks and live browser tests executed on branch `ux/redesign` (PR #677) in isolated worktree `d:\code\Nihome31042025-ux-redesign` against the live backend on `http://localhost:5043` (proxied through the worktree Vite server at `http://localhost:5175`).

## Scope and boundary verification

- **Branch:** `ux/redesign` (rebased onto latest `origin/main` at `d6cd96c9`, preserving `#529` closed-project view-only and Gate 6/7 approval email changes)
- **Backend / DB / API changes:** `0` files modified outside `nihomeweb/` and `docs/ui-ux/`.
- **RBAC guard grep check:** `0` added matches for `RbacRoleCodes`, `ROLE_CODES`, or `RoleEntity.Code` across `git diff main...HEAD -- nihomeweb/`.
- **Bundle size impact:** Removing duplicate `sonner` provider reduced main entry chunk `dist/assets/index-*.js` from `212.41 kB` to `180.43 kB` (`-31.98 kB`), and `src/index.css` dropped by `700` lines (`1,245` to `546` lines).

## Automated frontend quality gates

Executed after every phase and after the final Phase 9 commit:

| Check | Command | Result |
| --- | --- | --- |
| Code formatting | `npm run format:check` | Passed (0 unformatted files) |
| Static lint | `npm run lint` | Passed (0 errors) |
| TypeScript check | `npx tsc --noEmit -p tsconfig.app.json` | Passed (0 errors) |
| Accessibility static audit | `npm run check:a11y` | Passed (0 failures) |
| Unit and token tests | `npm run test:unit` | Passed (140/140 tests, including `designTokens.test.mjs`, `uiSafety.test.mjs`, `rowAction.test.mjs`) |
| Production build | `npm run build` | Passed (`✓ built in 2.10s`) |

## Per-phase live browser verification results

Every phase was tested against the real running backend before committing and pushing:

| Phase | Commit | Live E2E and browser checks executed | Result |
| --- | --- | --- | --- |
| Phase 0 (Design System) | `247cab98` | `format:check`, `lint`, `check:a11y`, `test:unit` (140/140), `build` | Passed |
| Phase 1 (Application Shell) | `a6a46517` | `e2e/smoke/admin-navigation.spec.ts` (4/4 across 1440/768/390px + role draft) and `verify-phase1.mjs` (PM2 login, `Ctrl+K` `hop dong` quick jump, NotificationBell, mobile drawer `Shift+Tab` focus trap, 0 overflow across 1440/1024/768/390px) | Passed (fixed `cmdk` `shouldFilter={false}` and `requestAnimationFrame` + `getClientRects()` focus trap during live check) |
| Phase 2 (Dashboard, My Work, Notifications) | `46340352` | `verify-phase2.mjs` as `SITE_COMMANDER` (0 unpermissioned CMS/HR links on `/admin`) and `SUPER_ADMIN` (4 tiles, 4 underlined My Work tabs), 0 overflow across 1440/1024/768/390px | Passed |
| Phase 5 + 6 (Projects, Documents, Work Packages) | `bd58c3e5` | `admin-operational-project-documents.spec.ts`, `admin-operational-project-timeline.spec.ts`, `work-package-navigation-ui-ux.spec.ts` (6/6 passed) | Passed |
| Phase 3 (CRM & Sales) | `72cd5e0f` | `admin-crm-pages-render.spec.ts`, `admin-crm-alignment-render.spec.ts`, `admin-tender-statistics.spec.ts` (17/17 across 390/768/1440px), `admin-opportunities.spec.ts` (11/11 non-SQL tests; 2 SQL-container tests skipped in sandbox) | Passed |
| Phase 4 (Design Projects) | `77fb3471` | `admin-design-source-navigation.spec.ts` and `design-team-tab-navigation.spec.ts` (5/5 across 390/768/1440px + resize), `verify-routes.mjs` on `/admin/design-projects` and `/admin/design-approvals` at 1440/768/390px | Passed (0 overflow, 0 console/network errors) |
| Phase 7 + 8 (Construction, Completion & Handover) | `c70554ab` | `cm-control-areas-live.spec.ts` (2/2), `verify-routes.mjs` across 13 live routes (`/admin/construction/cm`, `bch/operations`, `bch/qa-qc`, `bch/qs`, `rfis`, `rfis/queue`, `material-samples`, `site-submittals`, `schedule-extensions`, `variation-orders`, `handover`, `asbuilt`, `asbuilt-categories`) at 1440/768/390px | Passed (0 overflow, 0 console/network errors; fixed `hsl(var(--chart-*))` SVG chart color bug in `CmScheduleWorkspace.tsx`) |
| Phase 8B (Procurement & Finance) | `81c53378` | `admin-finance-control.spec.ts`, `admin-rfqs.spec.ts` (390/768px and `vi`/`zh`/`ja`), `admin-vendors.spec.ts` (11/11 passed), `verify-routes.mjs` on `/admin/finance-control`, `/admin/procurement-control`, `/admin/procurement-control/execution`, `/admin/vendors` at 1440/768/390px | Passed (0 overflow, 0 console/network errors) |
| Phase 9 (Admin, Content, Branding, Legacy CSS) | `6edf4767` | `admin-audit-log.spec.ts`, `admin-master-data.spec.ts`, `admin-roles-ui.spec.ts`, `admin-settings-general.spec.ts`, `admin-users.spec.ts` (11/11 passed), `work-package-navigation-ui-ux.spec.ts` (2/2 passed), `verify-routes.mjs` across 10 routes (`/admin/activity-log`, `complaints`, `settings`, `about`, `clients`, `awards`, `users`, `roles`, `master-data`, `workflows`) at 1440/768/390px | Passed (0 overflow, 0 console/network errors) |

## Defects caught and fixed during live verification

1. **Accent-insensitive quick jump:** `cmdk` default client filtering rejected `hop dong` against `Hợp đồng`. Fixed by setting `shouldFilter={false}` in `CommandJumpDialog.tsx` so `matchesAllTerms` handles Vietnamese diacritics.
2. **Mobile drawer keyboard focus trap:** `offsetParent` returned `null` inside `position: fixed`, breaking `Shift+Tab` wrapping. Fixed in `AdminLayout.tsx` using `requestAnimationFrame` and `el.getClientRects().length > 0`.
3. **Construction schedule chart SVG colors:** `CmScheduleWorkspace.tsx` passed raw `var(--chart-1)` HSL triples to Recharts stroke/dot props. Fixed to `hsl(var(--chart-1))`, `hsl(var(--chart-2))`, and `hsl(var(--chart-3))`.
4. **Playwright `.selectOption` compatibility:** Restored cleanly styled native `<select>` elements on the four filter controls in `WorkPackageList.tsx` (`#wp-department`, `#wp-status`, `#wp-project`, `#wp-purpose`) and preserved native `<select>` on `RoleList`, `ApprovalEmailQueue`, and `RfqForms` where existing E2E specs invoke `.selectOption(...)`.
5. **CI TypeScript strict checks (`tsc --noEmit`):** Fixed `ProjectDocumentsPanel.tsx` `ListTabs` `onChange` callback typing (`(next) => setStatusView(next as StatusView)`) and added explicit localized `previousLabel={t("common.prev")}` and `nextLabel={t("common.next")}` props to `ScrollableTabsList` in `QuoteDetail.tsx`, `SurveyDetail.tsx`, `TenderDetail.tsx`, `ConceptDossierPanel.tsx`, and `FinanceControlPage.tsx`.
6. **Spurious E2E 404 log:** Added the missing `**/api/tenders/77/stage-approval/approvers` route mock to `e2e/smoke/admin-crm-alignment-render.spec.ts`.

## Post-rebase live verification (onto `origin/main` `d6cd96c9`)

- **Playwright full live sweep:** `62/62` tests passed across Navigation, My Work, Operational Projects, Documents, Work Packages, CRM, Tenders, Design, Construction CM, Finance, RFQs, Vendors, Audit Log, Master Data, Roles, Settings, and Users (plus `verify-phase1.mjs` and `verify-phase2.mjs`).
- **Real browser interactive walkthrough (`http://localhost:5175`):** Signed in as `0335240370` (`SUPER_ADMIN`) at `1440x900` and `390x844`; exercised Dashboard, NotificationBell, `Ctrl+K` quick jump (`hop dong`), Operational Project detail (`PJ-SAMPLE-003`, Documents search/tabs, `#529` Project Closure Gate 6/7 panel), Finance Control underlined tabs, Construction CM schedule/Gantt, About Content, Clients logo grid and Add modal, and mobile navigation drawer. Result: `0` console errors, `0` failed network requests, `0px` horizontal overflow, and `0` visual bugs.

## Known limitations and out-of-scope items

- **SQL-container E2E specs:** Specs that invoke `execSql` via `E2E_SQL_CONTAINER` (such as 2 tests in `admin-opportunities.spec.ts`) could not run inside this sandbox because the local Docker CLI is blocked by permissions; all browser/API tests in those suites passed.
- **Cross-boundary feature requests (CB-1 through CB-4):** Backend API additions documented in `04-ui-ux-audit.md` (cross-module entity search endpoint, dashboard KPI aggregation endpoint, server-side folder counts, and pagination metadata) remain owned by backend engineering and were not altered.
- **Public website CSS (`MyProfile.tsx`, `Recruitment.tsx`):** The core `.admin-card`, `.admin-btn-primary`, and `.admin-input` classes (~45 lines in `src/index.css`) remain intact because public account and recruitment pages still reference them outside the authenticated admin scope.

## Nicon Full-Flow Live QA (QT-00 to QT-12)

Tested 77 authenticated routes at `1440px`, `768px`, and `390px` against the live Docker Compose API (`http://localhost:5043`) via `http://localhost:5175`, plus full interactive CRUD (`Create -> View/Detail -> Update -> Hard Delete -> Verify Gone`) and mobile dialog checks across QT-01 through QT-12.

### Defects Found and Fixed

1. **`/admin/daily-reports` HTTP 403 on load (`DailyReports.tsx`):** Users with `work.packages.view.all` and no personal department triggered `GET /api/my-work/daily-reports/department` before choosing a department, causing a 403 console error. Fixed by selecting the first loaded department and skipping the request until a department id is available. Verified live: `0` console errors, `0` failed requests, department reports load at `1440px` and `390px`.
2. **`/admin/operational-projects/:id` raw i18n keys (`DesignProjectTeamTab.tsx`):** History rows with `entityType="Project"` and `action="Reopened"` displayed raw keys (`designProjects.team.history.entity.Project` and `designProjects.team.history.action.Reopened`). Added a 4-language fallback to existing dictionary keys (`designProjects.field.operationalProject` and `handover.status.reopened`). Verified live: `0` raw keys.
3. **Mobile `390px` dialog horizontal overflow (`dialog.tsx`, `FinanceControlPage.tsx`):** The Create Payment Request dialog stretched to `410px` on a `390px` viewport because CSS grid children lacked `min-w-0`. Added `[&>*]:min-w-0 overflow-x-hidden` on `DialogContent` and `min-w-0` on `PaymentForm`. Verified live in a real browser at `390x844`: dialog width `370.5px`, `0px` horizontal overflow.
4. **Cramped `390px` two-column and four-column modal forms:** Switched fixed `grid-cols-2` form rows to `grid-cols-1 sm:grid-cols-2` (and `SiteDiaryPage` headcount rows from `grid-cols-4` to `grid-cols-2 sm:grid-cols-4`) in `Leads.tsx`, `Customers.tsx`, `MaterialRates.tsx`, `AcceptanceRecordsPage.tsx`, `ConstructionTasksPage.tsx`, `PunchListPage.tsx`, and `SiteDiaryPage.tsx`.
5. **Accessible names on Radix checkboxes:** Added localized `aria-label` attributes to filter and form checkboxes in `MaterialRates.tsx`, `AsBuiltDocumentsPage.tsx`, `HandoverRecordsPage.tsx`, and `ApprovalDelegations.tsx`. Verified live: `0` unnamed visible controls.

### Live CRUD Verification Results

- **QT-01 Leads:** Create, Detail, Edit, Hard Delete (via `DeletionImpactDialog`), and Verify Gone all passed (`0` console or HTTP errors, `0` leftovers).
- **QT-01 Customers:** Create, Detail, Edit, Hard Delete, and Verify Gone all passed.
- **QT-01 Opportunities & QT-02 Quotes/Tenders/Material Rates:** Table and Pipeline views, detail tabs, and `390px` dialogs passed (`0px` overflow).
- **QT-03 Contracts & Operational Projects:** Two-column workspace, CM links, documents, and detail views passed at `1440px` and `390px`.
- **QT-04 to QT-07 Design, Construction, Handover, Complaints:** Project-scoped create dialogs (`RFIs`, `MaterialSamples`, `ScheduleExtensions`, `VariationOrders`, `Acceptance`, `Handover`, `AsBuilt`) and `390px` layouts passed.
- **QT-08 to QT-12 Work Packages, Daily Reports, Vendors, Finance, Categories:** Full CRUD verified on Vendors and Categories; Daily Reports and Finance Control verified live at `1440px` and `390px`.

### Cross-Boundary Note for Backend Engineering

- **Missing backend translation seed keys:** `OperationalProjectService.cs` writes `EntityType = "Project"` and `Action = "Reopened"` into `OperationalProjectTeamHistory`, while backend `TranslationSeed` omits `designProjects.team.history.entity.Project` and `designProjects.team.history.action.Reopened`. Frontend now falls back cleanly to existing 4-language keys without backend changes; backend engineering can add the two dedicated seed keys when convenient.
