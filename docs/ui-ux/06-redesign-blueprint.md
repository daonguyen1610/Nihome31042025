# Redesign blueprint

This blueprint defines the presentation architecture for Phases 0 through 9 (plus Procurement and Finance, which exist in the repository). Every proposal operates strictly inside UI/UX ownership: existing API calls, DTOs, RBAC permission checks, route paths, form validation, and business rules remain unchanged.

## Design direction summary

Combine `DESIGN.md`'s "Site Handover Log" foundation (calm grey desk `hsl(230 25% 97%)`, flat white 1px-ruled surfaces, Nicon red reserved for the one main action and active location, Vietnamese-first `Be Vietnam Pro`) with enterprise Construction ERP patterns:

- **Procore:** clear project bar at the top of project workspaces, urgency-first open work, disciplined 5-area CM navigation, clean inspection/punch/acceptance rows.
- **Autodesk Construction Cloud:** structured folder-category navigation, Drive sync-health triage, and modal inline preview inside Document Management.
- **Buildertrend:** readable milestone timelines, schedule progress strips, and client/team visibility without visual clutter.
- **Houzz Pro:** scannable lead-to-contract CRM pipeline, compact customer dossiers, clear quote pricing tables.
- **Odoo:** predictable enterprise shell, `Cmd/Ctrl+K` quick jump, standardized `ListPanel` tables with column toggles and consistent form density.

---

## Phase 0: Design system foundation (prerequisite)

- **Current problems:** Missing `--chart-*` and `--status-*-strong` CSS vars; `.admin-scope` desk tint (`bg-muted/15`) too faint; 5 status pill implementations; raw `<table>` in 60 files; grey pill tabs vs underlined tabs; dual toasts.
- **Proposed changes:**
  - Align `src/index.css` tokens: add `--chart-1`..`--chart-5`, move `--admin-success-strong`, `--admin-warning-strong`, `--admin-danger-strong`, `--admin-info-strong` to CSS variables, align `.admin-scope` desk background to `hsl(var(--admin-bg))` (`workspace`), remove dead `.admin-chip` and `transition-all`.
  - Add shared `src/components/admin/StatusPill.tsx` (`neutral`, `info`, `warning`, `success`, `danger`, `indigo` tones with explicit labels, never using `destructive` fill).
  - Add shared `src/components/admin/RecordHeader.tsx` and `KeyFigureStrip.tsx` (extracted from `ContractHeader.tsx` reference anatomy) for consistent detail pages.
  - Upgrade `src/components/ui/table.tsx` with compact ERP spacing, header tone (`bg-muted/40`), sticky-first-column helper class, and numeric right-aligned cell helper.
  - Add an `underlined` variant to `ScrollableTabsList` matching `PageTabs`.
  - Add `TableSkeleton` to `src/components/PageState.tsx`.
- **Acceptance criteria:** `npm run test:unit` (including `designTokens.test.mjs`), `npm run check:a11y`, `npm run lint`, and `npm run build` pass with zero regressions; existing screens render cleanly.

---

## Phase 1: Application shell (`AdminLayout`, `NotificationBell`, `LanguageToggle`)

- **Current problems:** Mobile drawer lacks focus trap; collapsed desktop sidebar dumps 40+ unlabeled icons (many duplicate `FileText`); sidebar search disappears when collapsed; breadcrumbs vanish below `md` and have non-clickable list parents on detail routes; topbar icon triggers lack `focus-visible` rings; `transition-all` used in nav items.
- **Proposed layout:**
  - **Desktop sidebar (288px expanded / 72px collapsed):** Keep the four `DESIGN.md` section headings (`My work`, `Projects`, `Company`, `Administration`) and RBAC filtering. In collapsed mode, render module group icons with section dividers, Radix `Tooltip` labels, and a `Popover` flyout showing the group's permitted links on click.
  - **Mobile drawer (< 1024px):** Replace custom fixed `<aside>` with Radix `Sheet` (`side="left"`) for native focus trapping, backdrop lock, Escape dismissal, and focus return.
  - **Sticky topbar (64px, opaque white `bg-background`):** Left side: sidebar toggle (`Button` with 44px touch target + focus ring) and clickable breadcrumbs (showing compact parent back-link on `< md`, full trail with clickable list route on detail pages). Right side: compact `Cmd/Ctrl+K` quick-jump button opening a `cmdk` Command Dialog over permitted pages (matching Vietnamese without accents), `LanguageToggle`, `NotificationBell` (with focus ring and semantic `bg-primary` unread badge), and user menu (with focus ring).
  - **Main desk (`<main id="admin-content">`):** Use `bg-[hsl(var(--admin-bg))]` so flat white `bg-card` surfaces sit cleanly on the light grey desk.
- **Component & interaction changes:** Extract `SidebarNav.tsx`, `AdminTopbar.tsx`, and `CommandJumpDialog.tsx` under `src/components/layout/` to break down the 1,259-line `AdminLayout.tsx`. Preserve `SIDEBAR_STORAGE_KEY`, `matchesNavRoute`, permission logic, and `UploadTray`.
- **Responsive behavior:** 1440/1366/1280px sticky collapsible sidebar + full breadcrumbs + `Cmd+K`; 1024px collapsible sidebar; 768/430/390px Radix `Sheet` drawer, compact mobile breadcrumb/title, 44px touch targets, zero horizontal overflow.
- **Acceptance criteria:** Keyboard Tab stays trapped inside mobile drawer; collapsed sidebar allows reaching every permitted page with 1 click; `Cmd/Ctrl+K` navigates without Vietnamese accents; zero `transition-all` in layout; all existing `admin-navigation.spec.ts` E2E behaviors preserved.

---

## Phase 2: Executive dashboard and personal workspace (`/admin`, `/admin/my-work`, `/admin/notifications`)

- **Current problems:** `Dashboard.tsx` displays unpermissioned CMS/HR gradient tiles and charts to all roles (clicking leads to `/forbidden`); dead 1/3 right column at `xl`; hardcoded chart colors; `MyWork.tsx` uses unscrollable `TabsList`; `Notifications.tsx` lacks `PageHeader`.
- **Proposed layout:**
  - **Dashboard (`/admin`):**
    1. `PageHeader` with user greeting (`user?.name`) and permission-gated quick action.
    2. **Urgency first:** `AttentionPanel` (overdue, due soon, open tasks from `myWorkApi.get()`), refined with compact visual spacing and clear status pills.
    3. **Role-relevant overview:** `SalesFunnelPanel` (when permitted `opportunities`), followed by a permission-gated company strip (`StatTile`s only for modules the user holds `activities`, `projects`, or `recruitment` permissions for; never render tiles that route to `/forbidden`).
    4. **Charts grid:** Balanced 2-column or 3-column layout (removing the empty 1/3 void), using semantic `--chart-*` tokens and `ListSkeleton` loading states.
  - **My Work (`/admin/my-work`):** Upgrade top tabs (`attention`, `approvals`, `plan`, `board`) to underlined `PageTabs` / `ScrollableTabsList`; refine `MyWorkBoard` card density and priority badges.
  - **Notifications (`/admin/notifications`):** Adopt `PageHeader`, `ListTabs` (All / Unread), and `ListPanel` anatomy.
- **Responsive behavior:** 3-column attention counters stay legible at 390px; tiles stack 1 -> 2 -> 4 columns; charts adjust margins cleanly with no clipped labels.
- **Acceptance criteria:** Non-CMS users see zero broken `/forbidden` links on `/admin`; no empty grid column at 1440px; all existing queries and click targets work identically.

---

## Phase 3: CRM and sales (`Customers`, `Leads`, `Opportunities`, `Surveys`, `Quotes`, `Tenders`, `Contracts`, `MaterialRates`, `CapabilityDocuments`)

- **Current problems:** Monolithic 1,500 to 2,723-line files; raw `<table>` in every list; duplicated `STATUS_STYLES` maps using `bg-destructive/10`; `QuoteDetail`, `TenderDetail`, and `SurveyDetail` do not match `ContractDetail`'s 2-column detail anatomy; `MaterialRates` uses custom filter bars.
- **Proposed layout:**
  - **Lists (`Customers`, `Leads`, `Opportunities`, `Surveys`, `Quotes`, `Tenders`, `Contracts`, `MaterialRates`, `CapabilityDocuments`):** Standardize every list on `PageHeader` -> `ListTabs` -> `ListPanel` (search, collapsible filters, `ColumnMenu`, `AdminExportButton`, upgraded `<Table>` with sticky first column + responsive cards below `xl`, `ListPagination`, `ListSkeleton`).
  - **Opportunity Pipeline (`Opportunities.tsx`):** Refine Kanban column headers (stage name, count, total value in `tabular-nums`), card hierarchy (opportunity title, customer, value, close date, overdue badge, quick stage move), and smooth horizontal column scroll on tablet/mobile.
  - **Detail screens (`QuoteDetail`, `TenderDetail`, `SurveyDetail`, `ContractDetail`):** Align headers and key-figure strips to shared `RecordHeader` + `KeyFigureStrip` + underlined `ScrollableTabsList` + right-hand status/next-step rail at `xl` (moving above tabs below `xl`), matching `DESIGN.md` Record Detail anatomy.
  - **Refactoring split:** Extract table/card views and detail dialogs from `Customers.tsx`, `Opportunities.tsx`, `Quotes.tsx`, `QuoteDetail.tsx`, and `TenderDetail.tsx` into module subfolders while preserving state and API handlers.
- **Responsive behavior:** Tables switch to scannable stacked cards below `xl` (or horizontal scroll with sticky name column for pricing/BOQ matrices); Kanban scrolls smoothly with snap points on tablet/mobile.
- **Acceptance criteria:** All CRM status badges use `StatusPill`; zero raw `<table>` in refactored CRM pages; all pricing math, approval chains, and hard-delete dialogs work identically.

---

## Phase 4: Design projects (`DesignProjects`, `DesignProjectDetail`, `DesignApprovals`, `IfcReleaseApproval`)

- **Current problems:** `DesignProjectDetail` uses grey pill `ScrollableTabsList`, uses `bg-destructive/10` for Cancelled status, and separates `design` vs `coordination` groups via an outline button without clear visual continuity; `IfcApprovalPanel` and `IfcReleaseApproval` have legacy `uppercase` headings; `DesignProjectTeamTab` is 2,463 lines.
- **Proposed layout:**
  - **List (`DesignProjects.tsx`):** Standardize on `ListPanel`, upgraded `<Table>`, `StatusPill`, and `ListSkeleton`.
  - **Workspace (`DesignProjectDetail.tsx`):** Keep the 6-tab limit and two routes (`design` and `coordination`) per `DESIGN.md`, refine header with compact project code/customer/contract metadata strip, clearer 3-stage progress bar (`Concept -> BasicDesign -> ShopDrawing`), and underlined `ScrollableTabsList`. Keep `DesignNextStepPanel` prominent at top of Overview.
  - **Deliverable tabs (`Concept`, `Basic`, `Shop`, `IFC`, `Schedule`, `Reviews`):** Standardize revision tables, approval badges (`StatusPill`), and file actions using shared `<Table>` and flat ruled lists.
  - **Approvals (`DesignApprovals.tsx`, `IfcReleaseApproval.tsx`):** Remove legacy uppercase headings, align action bars with One Red Voice Rule.
- **Responsive behavior:** 3-stage stepper wraps gracefully at 390px; revision tables render compact cards on mobile; tabs scroll cleanly with arrows.
- **Acceptance criteria:** Stage/status badges unified; all `?tab=` redirects between design and coordination routes preserved; file uploads and approval chains unchanged.

---

## Phase 5: Project management (`OperationalProjects`, `DepartmentWorkPackages`, `ProjectReports`, `Permits`, `KPI`)

- **Current problems:** `OperationalProjects.tsx` detail dumps 6 open accordions + nested cards in a 2,055-line file; `DepartmentWorkPackages.tsx` (2,477 lines) has a custom header and raw tables/selects; `ProjectReports.tsx` does not use `ProjectBar`.
- **Proposed layout:**
  - **Operational Project Workspace (`/admin/operational-projects/:id`):**
    - Extract detail view from `OperationalProjects.tsx` into `src/pages/admin/projects/` presentation components.
    - Frame: Back link -> `RecordHeader` (code, name, status `StatusPill`, Edit / Rename / Reopen / Delete actions) -> `KeyFigureStrip` (Customer, PM, Start/End dates, Construction Kind / Area) -> Drive folder/rename warning banners (only when present).
    - **Underlined `PageTabs` (6 tabs, URL-synced via `?tab=`):**
      1. `overview`: `ProjectSiteDetails`, `ProjectClosureSection` (Handover & Close gates), Project Note, and quick links to key sections.
      2. `schedule`: `ProjectMasterSchedule` (preserving `#project-master-schedule` and `?tab=schedule` deep links).
      3. `team`: `OperationalProjectTeamPanel` & `ProjectTeamHistory`.
      4. `documents`: `ProjectDocumentsPanel` (preserving `#project-documents` deep links).
      5. `commercial`: `ProjectBoqSection` + flat ruled lists for linked Opportunities, Quotes, and Contracts (eliminating nested cards).
      6. `timeline`: Payment milestone timeline rendered as a clean ruled table/list instead of nested cards.
  - **Work Packages (`DepartmentWorkPackages.tsx`):** Adopt `PageHeader`, underlined view tabs, upgraded `<Table>` for list mode, refined `WorkPackageBoard` cards, and replace 4 raw `<select>` controls in `WorkPackageList.tsx`.
  - **Project Reports (`ProjectReports.tsx`) & Permits (`Permits.tsx`):** Adopt `ProjectBar` (with "All projects" support where applicable), underlined `PageTabs`, and standardized `<Table>`.
- **Responsive behavior:** Tabbed project detail eliminates multi-screen scrolling on 390px phones; commercial/timeline tables adapt to stacked rows below `lg`.
- **Acceptance criteria:** Zero nested bordered cards on Operational Project detail; all existing deep links (`?tab=schedule`, `?tab=closure`, `#project-documents`) and gate controls work unchanged.

---

## Phase 6: Document management (`ProjectDocumentsPanel`, `AdminFilePreview`, `DesignProjectDocumentsTab`, `CapabilityDocuments`)

- **Current problems:** `ProjectDocumentsPanel` shows an unfiltered flat raw table with no folder navigation, no search, no sync-status filter, no inline preview, and custom loading/error markup.
- **Proposed layout (Autodesk Construction Cloud inspired, 100% existing data):**
  - **Toolbar & Upload:** Compact search input (client-side accent-insensitive match on filename/source via `matchesAllTerms`), Sync Status quick tabs (`All`, `Problems` urgent badge when `Failed`/`Missing`/`Damaged`/`Conflict` > 0, `Unclassified`, `Pending`, `Synced`), and a collapsible/inline Upload bar (`MultiFilePicker` + Category + Upload).
  - **Folder Navigation:** Left folder tree rail on `xl` (or horizontal category filter select/chips below `xl`) listing the configured Drive categories (`categories` from API) with real document counts per folder plus `All folders` and `Unclassified`.
  - **Document Register:** Shared `<Table>` on `xl+` and structured mobile cards below `xl`, showing file icon by extension, filename + compact metadata line (size, source module, origin, modified timestamp), folder badge, Drive sync `StatusPill`, full-width recovery notice row (`Verify`, `Retry`, `Keep both`) directly under affected files, and **inline `AdminFilePreview`** button wired to existing `adminApi.downloadProjectDocument` blob fetcher alongside Download, Open in Drive, and ghost destructive Delete.
  - **States:** Replace custom loading/error/empty divs with shared `ListSkeleton`, `PageError`, `PageEmpty`, and `PageNoMatches`.
- **Responsive behavior:** Folder rail collapses into a searchable category dropdown below `xl`; mobile cards keep recovery notices and primary preview/download actions reachable with 44px touch targets.
- **Acceptance criteria:** Users can filter by any of the 16 Drive categories, isolate Drive sync issues in 1 click, search filenames without accents, and preview PDF/DOCX/images in-app without leaving the project.

---

## Phase 7 and Phase 8: Construction management, completion, and handover (`BCH` portals, `CM` 5 areas, `As-Built`, `Handover`, plus `Procurement` & `Finance`)

- **Current problems:** `ScrollableTabsList` renders grey pill boxes instead of underlined tabs; 10 construction files use raw `<select>` and raw `<table>`; `RfiQueuePage` misses `PageHeader`; `HandoverRecordsPage` (1,653L), `AcceptanceRecordsPage` (1,631L), `PunchListPage` (1,570L), and `ConstructionTasksPage` (1,817L) are large monoliths; `FinanceControlPage` uses unscrollable `TabsList`.
- **Proposed layout:**
  - **Workspace Shell (`ConstructionWorkspaceShell`, `BchOperationsPortal`, `BchQaQcPortal`, `CmAreaPage`):** Keep `ProjectBar` + `touchFriendly` (`construction-touch` 44px phone targets). Switch all portal/area tabs to underlined `ScrollableTabsList`. Keep BCH phone-first order: open work + primary create action above the fold.
  - **Site Operations & Quality (`Tasks`, `Diary`, `RollingPlan`, `QA/QC`, `PunchList`, `HSE`, `RFI`, `VO`, `ScheduleExtensions`, `MaterialSamples`, `SiteSubmittals`):** Standardize tables on `<Table>`, replace raw `<select>` controls with `Select`/`SearchableSelect`, align KPI summary strips using shared quiet `KeyFigureStrip` (consolidating `ConstructionStatTile`), and ensure `CmScheduleWorkspace` S-curve uses semantic `--chart-*` tokens with accessible data table fallback.
  - **Completion & Handover (`AsBuiltDocumentsPage`, `HandoverRecordsPage`, `AsBuiltDocumentCategoriesPage`, `ProjectClosureSection`):** Emphasize completion progress bar, outstanding blocker/checklist items at top, clean document status rows with inline `AdminFilePreview`, and clear Handover / Close gate status indicators.
  - **Procurement & Finance alignment (`ProcurementControlPage`, `RfqPage`, `FinanceControlPage`, `VendorPage`, `VendorDetail`):** Upgrade to underlined `ScrollableTabsList` (fixing mobile overflow in `FinanceControlPage`), replace raw `<select>` in `RfqForms` (8 selects) and `RfqPage`, standardize side-by-side RFQ vendor quote comparison per `DESIGN.md` ("Side-by-side quote comparison"), and unify status badges on `StatusPill`.
- **Responsive behavior:** Verified at 390px (BCH phone field use: 44px touch targets, stacked cards, no sideways page scroll) and 1280/1440px (CM desktop review and bid/schedule comparison).
- **Acceptance criteria:** Every construction/procurement/finance screen uses underlined tabs, shared `<Table>`, `StatusPill`, and `Select`; no mobile tab clipping; all review gates and server-enforced independence rules preserved.

---

## Phase 9: Administration, company content, branding, and processes

- **Current problems:** `RoleList.tsx` (1,726L) uses raw `<select>` and raw `<table>`; `ActivityLog` and `ApprovalEmailQueue` use raw `<select>`; 14 legacy content/branding/process pages (`Activities`, `News`, `Projects`, `Services`, `Recruitment`, `EmploymentTypes`, `Contacts`, `Categories`, `LogosManager`, `AboutContent`, `ProcessList`) do not follow `ListLayout` and carry 680 lines of legacy gradient/blur CSS in `index.css`.
- **Proposed layout:**
  - **Core Admin (`UserList`, `RoleList`, `SettingsCenter`, `Translations`, `MasterData`, `Workflows`, `EmailTemplateConfig`, `ApprovalEmailQueue`, `ActivityLog`):** Standardize on `PageHeader` + `PageTabs` + `ListPanel` + `<Table>` + `Select`. Improve `RoleList` permission matrix readability (sticky module column, clear row hover, compact checkboxes).
  - **Company Content & Processes (`Activities`, `News`, `Projects`, `Services`, `Recruitment`, `EmploymentTypes`, `Contacts`, `Categories`, `ProcessList`):** Migrate from stacked filter cards and italic counts to standard `PageHeader` + `ListPanel` + `<Table>`.
  - **Branding (`AboutContent`, `LogosManager`):** Replace gradient/glass/pill-button bespoke styles with clean `DESIGN.md` white cards, standard `Button`/`Dialog`/`PageTabs` primitives, and remove the 680 lines of legacy `.admin-about-*` and `.logo-modal` CSS from `src/index.css`.
- **Responsive behavior:** Permission matrix scrolls cleanly inside its own table wrapper with sticky first column; settings forms stay single-column on phones and balanced two-column on desktop.
- **Acceptance criteria:** Zero remaining legacy `.admin-about-*` / `.logo-modal` / `.admin-card` CSS in `index.css`; all 66 admin pages share one cohesive visual system.
