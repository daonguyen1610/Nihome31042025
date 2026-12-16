# UI/UX audit

This audit evaluates the Nihome admin frontend against `DESIGN.md` ("The Site Handover Log"), `senior-designer` criteria, enterprise Construction ERP workflows (Procore, Autodesk Construction Cloud, Buildertrend, Houzz Pro, Odoo patterns adapted to Nicon), accessibility, and responsive behavior.

Note on evidence: all findings below are verified directly in `nihomeweb/src` source files, stylesheets, and unit/a11y tests. Live rendered inspection on Docker Compose at 390px, 768px, 1024px, and 1440px was not available in the sandbox and is required as a gate for every implementation phase.

## Area scorecard (1 to 10)

| Evaluation Area | Score | Summary Evidence |
| --- | --- | --- |
| Visual hierarchy | 6/10 | Reference screens (`Contracts`, `ContractDetail`, `AttentionPanel`) are clean, but `Dashboard` leads with CMS/HR stats, `OperationalProjects` detail dumps 6 open accordions vertically, and legacy CMS pages (`AboutContent`, `LogosManager`) clash visually. |
| Usability | 6/10 | Strong domain workflows and blocked-action notes (`BlockedNote`, `DeletionImpactDialog`), but `ProjectDocumentsPanel` lacks search, folder filtering, and inline preview despite having 16 Drive categories and an existing `AdminFilePreview` component. |
| Navigation | 6/10 | Four-section RBAC sidebar works well when expanded, but collapsed desktop sidebar flattens 40+ items into unlabeled duplicate icons, breadcrumbs break on detail routes and vanish below `md`, and page search disappears when collapsed. |
| Consistency | 5/10 | 67 raw `<table>` tags vs 7 `<Table>` uses; 55 raw `<select>` tags; 32 duplicated status style maps across 28 files; 117 `bg-destructive/10` uses mixing delete hover and status fills; two conflicting tab styles (`PageTabs` vs `TabsList`). |
| Accessibility | 7/10 | Strong baseline (`check:a11y` has 0 failures, `uiSafety.test.mjs` enforces keyboard rows and safe links, `designTokens.test.mjs` guards AA contrast, reduced-motion rule exists). Gaps: mobile sidebar drawer lacks focus trap, icon-only controls in `AdminLayout` / `NotificationBell` miss `focus-visible` rings and 44px touch targets, raw tables lack sticky-header semantics. |
| Responsive behavior | 6/10 | `ProjectBar`, `ListPanel`, and `ConstructionWorkspaceShell` (`construction-touch`) are mobile-aware, but `FinanceControlPage` and `MyWork` use unscrollable `TabsList`, `Dashboard` has a 1/3 dead column void at `xl`, and 60 raw tables vary wildly in narrow-screen handling. |
| Information density | 6/10 | Good compact density on `ContractDetail` and `ListPanel` lists; poor density on `OperationalProjects` detail (very tall vertical stack with nested cards) and `Dashboard` (4 large gradient CMS tiles occupy prime above-the-fold real estate). |
| User workflow | 7/10 | Permission-aware actions, URL-synced filters/project selectors, and recovery banners are solid. Friction comes from jumping between flat lists and monolithic modal/accordion detail views, and dashboard tiles sending non-CMS roles to `/forbidden`. |
| Visual feedback | 7/10 | Clear loading, error, empty, and no-matches primitives in `PageState.tsx`, plus `UploadTray`. Gaps: only 10 files use `ListSkeleton` (most flash full spinners), `ProjectDocumentsPanel` rolls custom error/loading divs, and dual toast libraries exist. |

## Prioritized findings (P0 to P3)

### P0: Critical

#### P0-1. Dashboard exposes unpermissioned CMS/HR tiles and leaves a 1/3 empty layout void
- **Page / route:** `/admin` (`src/pages/admin/Dashboard.tsx`)
- **Affected component:** `Dashboard.tsx` lines 142 to 294, `StatTile.tsx`
- **Problem:** The four headline gradient tiles (`dash.totalPosts`, `dash.activeProjects` from website portfolio `useProjects()`, `dash.openPositions`, `dash.totalApplications`) and three charts (`postsOverTime`, `projectsByStatus`, `applicationsPerPosition`) render unconditionally without checking module permissions. A PM, QS, or Site Manager sees website blog and HR recruitment stats above their work, and clicking any tile routes them straight to `/forbidden`. Lines 256 to 294 also place a single `xl:col-span-2` card inside an `xl:grid-cols-3` grid, creating a permanent empty 1/3 void on desktop.
- **Evidence:** `Dashboard.tsx:142-196` renders `stats` without `has(...)` guards (unlike `AttentionPanel` at line 190 and `SalesFunnelPanel` at line 198). `Dashboard.tsx:256-258` has comment `{/* Two column */}` with only one child.
- **Recommendation:** Gate every dashboard tile, chart, and recent-posts section behind its real module permission (`ADMIN_PERMS.activities`, `ADMIN_PERMS.projects`, `ADMIN_PERMS.recruitment`), remove the dead grid column, and place existing real work panels (`AttentionPanel`, `SalesFunnelPanel`) first. For adding operational project / approval KPIs without inventing metrics, see Cross-Boundary Recommendation CB-1.
- **Priority:** P0
- **Expected benefit:** Stops sending daily construction/CRM users to `/forbidden` from the home screen and eliminates wasted desktop layout space.

#### P0-2. Operational Project Detail violates No Nested Cards and overloads users with 6 open accordions
- **Page / route:** `/admin/operational-projects/:id` (`src/pages/admin/OperationalProjects.tsx`)
- **Affected component:** `OperationalProjects.tsx` lines 172 to 180 and 750 to 1,050
- **Problem:** Opening a project workspace renders a vertical stack of summary blocks, site details, the 2,323-line master schedule, two closure gates, BOQ, Drive alerts, note, and an accordion with all 6 sections (`team`, `documents`, `timeline`, `opportunities`, `quotes`, `contracts`) expanded simultaneously by default. Inside those accordion cards, each milestone and opportunity renders another bordered card (`rounded-md border p-4`), violating `DESIGN.md`'s No Nested Cards Rule and forcing excessive scrolling to reach Documents or Contracts.
- **Evidence:** `OperationalProjects.tsx:172-179` defaults `openSections` to all 6 keys. Lines 835 to 1,046 wrap bordered `<article>` cards inside bordered `AccordionItem` cards.
- **Recommendation:** Refactor the project detail presentation into `DESIGN.md`'s Project Workspace / Overview anatomy: compact project header + key-figure strip + underlined `PageTabs` (at most 6 tabs, e.g., Overview, Schedule & Closure, Team, Documents, Commercial/Linked Records, Timeline) with flat ruled lists instead of nested cards, preserving all existing child components and URL `?tab=` deep links (`schedule`, `closure`, `#project-documents`).
- **Priority:** P0
- **Expected benefit:** Makes the business root (`OperationalProject`) scannable in seconds on desktop and mobile while cutting scroll depth by 70%+.

#### P0-3. Project Document Management lacks search, folder navigation, status filters, and inline preview
- **Page / route:** `/admin/operational-projects/:id` and `/admin/design-projects/:id/coordination?tab=docs`
- **Affected component:** `src/pages/admin/ProjectDocumentsPanel.tsx` (794 lines)
- **Problem:** Nicon manages 16 Drive folder categories per project (`01_CoHoi_BaoGia` through `08_BanGiao_BaoHanh`), yet `ProjectDocumentsPanel` displays all files in one unfiltered flat table with no search box, no folder/category navigation, no sync-status filter (to isolate `Failed`, `Missing`, `Damaged`, `Conflict`, or `Unclassified` files), and no inline file preview. Users must download files or jump out to Google Drive even though `AdminFilePreview.tsx` already supports authenticated `fetchFile` blob preview for PDF, DOCX, images, and text.
- **Evidence:** `ProjectDocumentsPanel.tsx:518-792` renders an upload bar directly over a raw `<table>` with no client-side search/filter controls and no `AdminFilePreview` import.
- **Recommendation:** Add a client-side document workspace layout (folder/category sidebar or pill filter with counts derived from loaded `categories` and `documents`, filename search, sync-status quick views putting problems first, collapsible upload drawer/bar, and inline `AdminFilePreview` using the existing `adminApi.downloadProjectDocument` blob fetcher). Keep all upload, classify, verify, retry, resolve, and delete handlers unchanged.
- **Priority:** P0
- **Expected benefit:** Delivers Autodesk Construction Cloud-style file discovery and Drive health triage using 100% existing backend endpoints.

#### P0-4. Mobile navigation drawer lacks focus trap; collapsed desktop sidebar breaks discoverability
- **Page / route:** All 66 authenticated admin pages
- **Affected component:** `src/components/layout/AdminLayout.tsx` (lines 950 to 1,244)
- **Problem:** Three shell-level defects affect every user:
  1. Below `lg`, the sidebar is a custom fixed `<aside>` that moves focus to the close button on open but does not trap Tab focus or `inert` background content, allowing keyboard users to tab behind the backdrop.
  2. When desktop sidebar is collapsed (`lg:w-20`), lines 1055 to 1062 render every item from every group as a flat list of unlabeled icons with no group separators, no Radix tooltips (only native `title`), and no group flyout. Because `FileText` is reused on 11+ items, collapsed navigation becomes unusable.
  3. The sidebar page search (`nav.findPage`) disappears when collapsed, and topbar breadcrumbs are hidden below `md` and show only the list label (non-clickable) on detail pages like `/admin/contracts/123`.
- **Evidence:** `AdminLayout.tsx:821-833` (manual Escape listener only), `1055-1062` (flat icon dump), `985` (`!effectiveCollapsed && <form>`), `1173-1194` (breadcrumb truncation and non-clickable parent on detail routes).
- **Recommendation:** Replace the mobile drawer shell with Radix `Sheet` (automatic focus trap, scroll lock, Escape, return focus); add a topbar Command Palette trigger (`Ctrl/Cmd+K` using the already-installed `cmdk` primitive) that works in both expanded and collapsed modes; show grouped icon rail with Radix `Tooltip` / `Popover` menus in collapsed desktop mode; make parent list breadcrumbs clickable on detail routes.
- **Priority:** P0
- **Expected benefit:** Fixes keyboard accessibility across the entire app and makes navigation fast for daily ERP users.

### P1: High

#### P1-1. Table styling and responsive behavior are unstandardized across 60 admin files
- **Page / route:** All list and detail pages with tables
- **Affected component:** 60 files using raw `<table>` (67 occurrences) vs 2 files using `src/components/ui/table.tsx` (7 occurrences)
- **Problem:** Almost every admin page hand-codes `<table className="w-full text-sm">` with varying cell padding (`p-2`, `p-3`, `p-4`, `px-3 py-2`), header tones, border styles, row hover states, and horizontal scroll wrappers. Almost none implement `DESIGN.md`'s sticky first column for wide tables inside `ListPanel`.
- **Evidence:** Case-sensitive codebase scan: `Raw <table> = 67 matches / 60 files`; `Shared <Table> = 7 matches / 2 files`.
- **Recommendation:** Standardize `src/components/ui/table.tsx` with compact enterprise density, optional sticky first column helper, numeric right-align / `tabular-nums` cell helper, and responsive card-or-scroll conventions, then migrate modules phase by phase.
- **Priority:** P1
- **Expected benefit:** Uniform data scanning, alignment, and mobile/tablet usability across every ERP register.

#### P1-2. Status pills are fragmented across 5 systems and misuse `destructive` as a status fill
- **Page / route:** CRM, Design, Documents, Procurement, Finance, Construction, Administration
- **Affected component:** 32 local status maps across 28 files; 117 `bg-destructive/10` uses across 57 files
- **Problem:** `DESIGN.md` explicitly states: `One tone map serves every module` and `` `destructive` is for deleting and for error text. It is not a status fill. `` Currently, Rejected/Failed/Lost/Cancelled badges use `border-destructive/20 bg-destructive/10 text-destructive` in `Quotes`, `QuoteDetail`, `Opportunities`, `DesignProjectDetail`, `ProjectDocumentsPanel`, `FinanceControlPage`, and `Procurement`, while Construction uses `ConstructionStatusBadge` (`chip-danger`). List and detail pairs duplicate identical maps verbatim.
- **Evidence:** Scan found 32 local status map declarations in 28 files (`DesignProjects.tsx` + `DesignProjectDetail.tsx`, `Quotes.tsx` + `QuoteDetail.tsx`, `Surveys.tsx` + `SurveyDetail.tsx`, etc.).
- **Recommendation:** Promote a single shared `StatusPill` component (wrapping the `DESIGN.md` 6-tone map: `neutral`, `info`, `warning`, `success`, `danger`, `indigo`) in `src/components/admin/StatusPill.tsx` and retire local duplicated maps as each module is refactored.
- **Priority:** P1
- **Expected benefit:** Guarantees consistent visual status semantics across the whole ERP and enforces AA contrast on every status label.

#### P1-3. Two conflicting tab bar visual systems and unscrollable tabs on mobile
- **Page / route:** `BchOperationsPortal`, `BchQaQcPortal`, `CmAreaPage`, `DesignProjectDetail`, `ProcurementControlPage`, `ContractDetail`, `FinanceControlPage`, `MyWork`
- **Affected component:** `src/components/ui/tabs.tsx`, `src/components/ui/scrollable-tabs-list.tsx`, `src/components/admin/ListLayout.tsx` (`PageTabs`)
- **Problem:** `DESIGN.md` specifies a single underlined tab row (`border-b-2 border-primary text-primary`), implemented in `PageTabs`. However, Construction portals, Design detail, Procurement control, and Contract detail use `ScrollableTabsList` without underline styling, rendering a heavy grey pill container (`bg-muted p-1`) with shadowed white active pills. Meanwhile `FinanceControlPage.tsx` and `MyWork.tsx` use plain `TabsList` without `ScrollableTabsList`, risking horizontal overflow or cramped tabs at 390px.
- **Evidence:** `tabs.tsx:15,30` applies `bg-muted p-1` and `data-[state=active]:shadow-sm`. `FinanceControlPage.tsx:45` and `MyWork.tsx:18` import `TabsList` directly.
- **Recommendation:** Add an `underlined` variant to `ScrollableTabsList` / `Tabs` (matching `PageTabs`) and standardize all workspace pages on underlined scrollable tabs.
- **Priority:** P1
- **Expected benefit:** Unifies workspace navigation visually and eliminates mobile tab overflow.

#### P1-4. 20 admin pages remain unmigrated from legacy layouts and bespoke gradient CSS
- **Page / route:** `/admin/about`, `/admin/clients`, `/admin/partners`, `/admin/suppliers`, `/admin/awards`, `/admin/activities`, `/admin/news`, `/admin/projects`, `/admin/services`, `/admin/recruitment`, `/admin/contacts`, `/admin/categories`, `/admin/processes/*`, `/admin/notifications`, `/admin/employment-types`, `/admin/construction/rfis/queue`
- **Affected component:** `AboutContent.tsx`, `LogosManager.tsx`, `Activities.tsx`, `News.tsx`, `Projects.tsx`, `Services.tsx`, `Recruitment.tsx`, `Contacts.tsx`, `Categories.tsx`, `ProcessList.tsx`, and `src/index.css` lines 457 to 1,212
- **Problem:** `AboutContent.tsx` and `LogosManager.tsx` rely on ~680 lines of legacy page-specific CSS in `index.css` featuring orange-red gradients, `backdrop-filter: blur(10px)`, rounded-full pills, heavy drop shadows, uppercase tracking, `transition: all`, and the lower-contrast `--admin-primary: 354 84% 57%`. Content list pages (`Activities`, `News`, `Projects`, `Services`, `Recruitment`, `Contacts`) use hand-coded headers with italic counts and separate stacked filter cards above tables, breaking `DESIGN.md`'s List anatomy.
- **Evidence:** `index.css:438,534-1212`; `Activities.tsx:133-156`.
- **Recommendation:** Migrate content/company list pages to `PageHeader` + `ListPanel` + `ListPagination`, and restyle `AboutContent` and `LogosManager` with standard `DESIGN.md` surfaces and `Dialog` primitives so the 680 lines of legacy CSS in `index.css` can be retired.
- **Priority:** P1
- **Expected benefit:** Removes the jarring visual split between ERP screens and company admin screens, and cuts `index.css` size by more than half.

#### P1-5. Missing `ProjectBar` on project-scoped workspaces outside Construction and Procurement
- **Page / route:** `/admin/reports/projects`, `/admin/permits`, `/admin/finance-control`
- **Affected component:** `ProjectReports.tsx`, `Permits.tsx`, `FinanceControlPage.tsx`
- **Problem:** `DESIGN.md` ("Project workspace") defines `ProjectBar` as the single bordered project context strip across project-scoped pages. Currently only `ConstructionWorkspaceShell`, `ProcurementControlPage`, and `RfqPage` use `ProjectBar`. `ProjectReports` uses a plain `Select` inside an inline filter bar without showing project status, customer, or PM.
- **Evidence:** Scan shows `ProjectBar` used in only 3 workspace files.
- **Recommendation:** Adopt `ProjectBar` where a page scopes work to a single operational project (preserving "All projects" option where supported by existing API queries).
- **Priority:** P1
- **Expected benefit:** Users keep consistent project context across Reports, Construction, Procurement, and Finance.

### P2: Medium

#### P2-1. 55 raw `<select>` controls across 25 admin files
- **Page / route:** `RfqForms`, `Complaints`, `RoleList`, `WorkPackageList`, `ActivityLog`, `ApprovalEmailQueue`, `RfiQueuePage`, `VariationOrdersPage`, `MaterialSamplesPage`, `SiteSubmittalsPage`, `ScheduleExtensionsPage`, `RfisPage`, and 13 other files
- **Problem:** Native `<select>` controls have inconsistent height, borders, chevron styling, focus states, and touch sizing compared to `Select` and `SearchableSelect`.
- **Recommendation:** Replace with shared `Select` or `SearchableSelect` (preserving `FieldScope` IDs and `onChange` values).
- **Priority:** P2
- **Expected benefit:** Uniform form visuals, keyboard search for long option lists, and consistent 44px mobile touch targets.

#### P2-2. Monolithic 1,500 to 2,723-line page components impede safe UI iteration
- **Page / route:** `Contracts.tsx` (2,723L), `QuoteDetail.tsx` (2,710L), `Customers.tsx` (2,647L), `TenderDetail.tsx` (2,617L), `Opportunities.tsx` (2,601L), `DepartmentWorkPackages.tsx` (2,477L), `OperationalProjects.tsx` (2,055L), `FinanceControlPage.tsx` (1,959L), `MaterialRates.tsx` (1,932L), `RoleList.tsx` (1,726L)
- **Problem:** Mixing tables, filter bars, Kanban views, detail views, and multiple dialogs in single files increases merge-conflict risk with engineering changes and slows visual maintenance.
- **Recommendation:** During each module's UI refactoring phase, split presentation sub-components into module subdirectories (matching `pages/admin/contracts/`), keeping state hooks and API calls untouched.
- **Priority:** P2
- **Expected benefit:** Cleaner diffs, smaller blast radius, and reusable module presentation blocks.

#### P2-3. Chart color tokens are undefined (`--chart-*`) or hardcoded hex/HSL
- **Page / route:** `/admin` (`Dashboard.tsx`), `/admin/tenders` (`TenderStatistics.tsx`), `/admin/construction/cm/schedule` (`CmScheduleWorkspace.tsx`)
- **Problem:** `CmScheduleWorkspace.tsx:575-596` references `var(--chart-1, #2563eb)`, `var(--chart-2, #d97706)`, and `var(--chart-3, #16a34a)`, none of which are defined in `index.css`. `TenderStatistics.tsx:103-106` hardcodes hex colors. `Dashboard.tsx:85-89,134` hardcodes HSL strings.
- **Recommendation:** Define semantic `--chart-1` through `--chart-5` tokens in `src/index.css` (aligned with `DESIGN.md` hues) and reference them across all Recharts visualizations.
- **Priority:** P2
- **Expected benefit:** Consistent, accessible data visualization palette ready for future theme updates.

#### P2-4. Loading state inconsistency (spinner flashes instead of `ListSkeleton`)
- **Page / route:** 78+ admin list pages and panels
- **Problem:** `ListSkeleton` exists in `PageState.tsx` and is recommended by `DESIGN.md` ("Prefer an in-place skeleton when it keeps the layout stable"), yet only 10 files use it while 88 files use centered `PageLoading` spinners, causing vertical layout jumps on filter changes.
- **Recommendation:** Use `ListSkeleton` (plus table-row and card-grid skeleton variants) inside `ListPanel` and dashboard panels.
- **Priority:** P2
- **Expected benefit:** Eliminates layout shift during filtering, searching, and pagination.

#### P2-5. Topbar icon buttons and notification bell miss focus rings, touch target sizing, and semantic colors
- **Page / route:** All admin pages (`AdminLayout.tsx`, `NotificationBell.tsx`)
- **Problem:** `AdminLayout.tsx:1154,1161,1203` and `NotificationBell.tsx:99` use raw `<button>` elements without explicit `focus-visible:ring-2 focus-visible:ring-ring`. `NotificationBell.tsx:100` uses an inline `style={{ color: "hsl(var(--admin-sidebar-text))" }}` and `bg-destructive` for unread count badges. `AdminLayout.tsx:930,969` uses `transition-all` (prohibited by `DESIGN.md` Motion rule).
- **Recommendation:** Replace topbar trigger buttons with `Button` (`variant="ghost" size="icon"`) or standardized focus-visible + 44px touch utilities, replace `transition-all` with explicit property transitions, and use `bg-primary` or `bg-danger-strong` for unread indicator badges.
- **Priority:** P2
- **Expected benefit:** Full keyboard visibility and strict `DESIGN.md` motion compliance in the global shell.

### P3: Low

#### P3-1. Remaining `DESIGN.md` minor token drift (raw palette classes, uppercase eyebrows, duplicate `Sonner` mount)
- **Affected files:**
  - Raw Tailwind palette classes (`dark:text-amber-100`, `dark:text-amber-400`): `BoqWorkbookUploadDialog.tsx:338,346`, `ProjectSiteDetails.tsx:74`.
  - Legacy `uppercase` headings/badges in admin: `IfcApprovalPanel.tsx:224`, `IfcReleaseApproval.tsx:139,176`, `ActivityTimeline.tsx:79`, `ContentBlockEditor.tsx:155`, `FeaturedImageUploader.tsx:61`.
  - Dead `.admin-chip` CSS class in `index.css:465-475`.
  - Unused `Sonner` toaster mounted alongside Radix `Toaster` in `App.tsx:234-235` (verify the 1 other file referencing `sonner` before removing).
- **Recommendation:** Clean up during Phase 0 (Design System foundation) and module sweeps.
- **Priority:** P3
- **Expected benefit:** Zero lint/token drift and smaller CSS/JS bundle.

## Cross-boundary engineering recommendations (out of UI/UX scope)

Per Section 4.2, the following improvements require API, backend, or business-data work owned by the engineering team. UI/UX will NOT implement these silently:

1. **CB-1. Executive Construction/Operations KPI endpoint for Dashboard (`/admin`):**
   - **Affected functionality:** `Dashboard.tsx` currently only fetches CMS activities, website portfolio projects, recruitment positions, `myWorkApi.get()`, and `salesFunnel`. There is no consolidated executive summary endpoint returning Operational Project counts by status, active contracts value, overdue construction tasks/punch/HSE counts, or pending approval totals.
   - **Required engineering change:** Add a permission-scoped read-only `GET /api/admin/dashboard/summary` DTO (or confirm reuse of `myWorkApi.approvals()` plus `listOperationalProjects` summary counts).
   - **Files involved:** Backend dashboard controller/service + `nihomeweb/src/services/adminApi.ts` + `Dashboard.tsx`.
   - **Impact:** Without this, Phase 2 Dashboard redesign will surface only real existing endpoints (`AttentionPanel`, `SalesFunnelPanel`, and permission-gated existing CMS/HR panels) and will not fabricate operational numbers.
2. **CB-2. Project Overview "Open work across all 5 CM areas" (`DESIGN.md` FR-020 dependency):**
   - **Affected functionality:** `OperationalProjects.tsx` detail overview.
   - **Required engineering change:** `DESIGN.md` line 365 notes that project-level open-work aggregation for acceptance records, site diaries, permits, payment requests, as-built files, and drawings depends on backend FR-020.
   - **Impact:** Phase 5 Project Workspace redesign will organize existing loaded data (`detail`, `timeline`, `ProjectMasterSchedule`, `ProjectClosureSection`, `ProjectBoqSection`, `ProjectDocumentsPanel`, team) into clean tabs without inventing unavailable cross-module counters.
3. **CB-3. Global cross-entity search (Projects, Contracts, Customers, RFIs, Documents):**
   - **Affected functionality:** Topbar global search / Command Palette (`AdminLayout.tsx`).
   - **Required engineering change:** Currently no unified search endpoint exists across entities.
   - **Impact:** Phase 1 will implement a fast client-side `Cmd/Ctrl+K` Command Palette over all permitted pages/routes (matching Vietnamese without accents via `matchesAllTerms`). Entity-level quick jump can be plugged in later if engineering adds a search endpoint.
4. **CB-4. Document version history on `ProjectDocumentsPanel`:**
   - **Affected functionality:** `ProjectDocumentsPanel.tsx` (`ProjectDocumentResponse`).
   - **Required engineering change:** `ProjectDocumentResponse` exposes Drive sync status, origin, source module, and `driveModifiedAt`, but not multi-version revision history (unlike `RevisionsPanel` in Design Shop Drawings).
   - **Impact:** Phase 6 Document Management redesign will clearly present Drive sync status, folder category, metadata, conflict resolution, and inline preview for existing fields without fabricating version history.
