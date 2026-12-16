# Component inventory

This inventory catalogs the shared UI primitives, layouts, admin components, hooks, duplicated patterns, and monolithic files in `nihomeweb/src`.

## Layout components (`src/components/layout/`)

| Component | Purpose | Usage & Notes |
| --- | --- | --- |
| `AdminLayout.tsx` (1,259 lines) | Authenticated ERP shell: sidebar, sticky topbar, breadcrumbs, page search, user menu, `UploadTray` | Imported by 66 admin pages. Owns `.admin-scope` and `<main id="admin-content">`. |
| `NotificationBell.tsx` (212 lines) | Topbar notification popover with 60s unread polling | Uses raw `<button>` with inline `style={{ color: "hsl(var(--admin-sidebar-text))" }}` and `bg-destructive` unread count badge. |
| `Layout.tsx`, `Header.tsx`, `Footer.tsx` | Public NICON corporate website shell | Separate visual language from admin UI (`DESIGN.md` excludes public site). |

## UI primitives (`src/components/ui/`, 35 files)

| Category | Primitives | Adoption Notes |
| --- | --- | --- |
| Actions | `button.tsx` (`default`, `destructive`, `destructiveOutline`, `outline`, `secondary`, `ghost`, `link`; `pointer-coarse:min-h-11`) | Widely adopted (`1,376` uses in 189 admin files), but `121` raw `<button>` elements remain across 45 admin files. |
| Form controls | `input.tsx`, `textarea.tsx`, `label.tsx`, `select.tsx`, `searchable-select.tsx`, `checkbox.tsx`, `radio-group.tsx`, `switch.tsx`, `slider.tsx`, `money-input.tsx`, `number-input.tsx`, `localized-inputs.tsx`, `multi-file-picker.tsx`, `field-scope.tsx` | Strong custom form utilities (`FieldScope`: 932 matches; `SearchableSelect`: 179; `MoneyInput`: 52). Gap: `55` raw `<select>` tags in 25 files and `77` raw `<input>` tags in 25 files. |
| Overlays | `dialog.tsx`, `alert-dialog.tsx`, `sheet.tsx`, `popover.tsx`, `dropdown-menu.tsx`, `tooltip.tsx`, `confirmation.tsx`, `info-tip.tsx`, `useReturnFocus.tsx` | `DialogContent` includes `useReturnFocus` and `UploadTray` outside-click protection. |
| Navigation & Disclosure | `tabs.tsx`, `scrollable-tabs-list.tsx`, `accordion.tsx`, `command.tsx` | `command.tsx` (`cmdk`) is installed and ready, but unused for global shell search. `TabsList` defaults to grey pill-box style while `PageTabs` overrides it to underlined style. |
| Data display | `table.tsx`, `badge.tsx`, `progress.tsx`, `chart.tsx` | **Major gap:** `table.tsx` is used only 7 times in 2 admin files, while raw `<table>` appears 67 times across 60 admin files. **Missing primitive:** no `card.tsx` exists; cards are hand-coded divs with inconsistent padding (`p-3`, `p-4`, `p-6`) and radius (`rounded-lg`, `rounded-xl`, `rounded-md`). |
| Feedback | `toast.tsx`, `toaster.tsx`, `sonner.tsx` | **Duplicated:** both `<Toaster />` and `<Sonner />` are mounted in `App.tsx`, though 135 files use Radix `use-toast` and only 3 files reference `sonner`. |

## Shared admin components (`src/components/admin/` and `src/components/`)

| Component | Responsibility | Adoption Across Admin |
| --- | --- | --- |
| `components/admin/ListLayout.tsx` | Exports `PageHeader`, `HelpButton`, `ListTabs`, `PageTabs`, `statusTabs`, `ListPanel`, `useHiddenColumns`, `ColumnMenu` | `PageHeader`: 46 of 66 admin pages; `ListPanel`: 15 pages; `ListTabs`: 11 pages; `PageTabs`: 9 pages. |
| `components/PageState.tsx` | `PageLoading`, `PageError`, `ListSkeleton`, `InlineWarning`, `PageEmpty`, `PageNoMatches`, `PageLoadFailed` | High adoption (`PageError`: 96 files, `PageLoading`: 88 files, `PageEmpty`: 47 files), but `ListSkeleton` is only used in 10 files (most lists show a spinner). |
| `components/admin/ProjectBar.tsx` | Bordered project selector with status badge, customer, PM, and actions | Only 3 workspace shells use it (`ConstructionWorkspaceShell`, `ProcurementControlPage`, `RfqPage`). |
| `components/admin/StatTile.tsx` | 4 gradient headline tiles (`.tile-indigo`, `.tile-coral`, `.tile-green`, `.tile-sky`) | Used only on `Dashboard.tsx`. |
| `components/admin/AttentionPanel.tsx` | Urgent personal tasks widget (`myWorkApi.get()`) | Used on `Dashboard.tsx`. |
| `components/admin/SalesFunnelPanel.tsx` | Lead-to-contract conversion funnel | Used on `Dashboard.tsx`. |
| `components/admin/AdminFilePreview.tsx` | Modal preview for PDF (`pdfjs-dist`), DOCX (`docx-preview`), images, and text with `fetchFile` support | Used in Contracts, Customers, Handover, Work Packages, etc., but **not wired into `ProjectDocumentsPanel`**. |
| `components/admin/DeletionImpactDialog.tsx` | Server-driven hard-delete impact preview and code confirmation | Used in 18 files. |
| `components/admin/ListPagination.tsx` | Standardized pagination bar | Used in 24 files. |
| `components/admin/BulkActionBar.tsx` | Toolbar replacement for bulk row selection | Used in content/contract bulk flows. |
| `components/admin/BlockedNote.tsx`, `ReasonDialog.tsx`, `AdminExportButton.tsx`, `UploadTray.tsx`, `ActivityTimeline.tsx`, `TaskPriority.tsx` | Cross-cutting enterprise workflow widgets | Well-structured, reusable. |
| Domain-specific admin components (34 files) | Contract care/reminders/continuations, Quote pricing/progress, BOQ upload, Opportunity assessment, Legal wizard, Email templates | Kept under `src/components/admin/` rather than module folders. |

## Duplicated and fragmented components

1. **Duplicate `PageHeader` naming collision:**
   - `src/components/PageHeader.tsx` renders the large marketing hero header (`text-5xl md:text-6xl lg:text-7xl`, `fade-in-up`, uppercase eyebrow) for public pages.
   - `src/components/admin/ListLayout.tsx` exports `PageHeader` for admin pages.
   - Risk: easy accidental wrong import; confusing during maintenance.
2. **Five parallel status badge systems and 32 local status style maps:**
   - `ConstructionStatusBadge` (`pages/admin/construction/constructionUi.tsx`) using `constructionStatus.ts` + CSS `.status-pill .chip-*`.
   - `AttentionPanel.tsx` using raw `<span className="status-pill chip-danger">`.
   - `SurveyStatus.tsx` custom component.
   - `operationalProjectStatusClass` in `src/lib/operationalProjectStatus.ts`.
   - **32 hand-copied `STATUS_STYLES` / `STATUS_BADGE` / `statusClass` maps across 28 admin files**, including exact duplicates between list and detail pages (`Quotes.tsx` vs `QuoteDetail.tsx`, `DesignProjects.tsx` vs `DesignProjectDetail.tsx`, `Surveys.tsx` vs `SurveyDetail.tsx`, `MaterialAlertsWorkspace.tsx` vs `MaterialAlertDetailPage.tsx`, `WarehouseWorkspace.tsx` vs `WarehouseTransactionDetailPage.tsx`).
3. **Two stat tile implementations:**
   - `src/components/admin/StatTile.tsx` (gradient headline tiles for Dashboard).
   - `src/pages/admin/construction/ConstructionStatTile.tsx` (quiet flat `rounded-xl border bg-card p-4` KPI card for construction panels).
   - Plus ad-hoc `<dl>` stat strips in `ContractHeader.tsx`, `OperationalProjects.tsx`, `SalesFunnelPanel.tsx`, and `AttentionPanel.tsx`.
4. **Two tab bar styles:**
   - `PageTabs` (`ListLayout.tsx`): flat underlined tabs matching `DESIGN.md`.
   - `ScrollableTabsList` / `TabsList` (`tabs.tsx`): grey pill-box tabs (`bg-muted p-1`, white active pill with `shadow-sm`) used in `BchOperationsPortal`, `BchQaQcPortal`, `CmAreaPage`, `DesignProjectDetail`, `ProcurementControlPage`, `ContractDetail`, `FinanceControlPage`, and `MyWork`.
5. **Dual toast libraries:**
   - Radix `Toaster` (`use-toast`, 135 files) and `Sonner` (mounted in `App.tsx`, 3 references).

## Monolithic presentation files (refactoring candidates)

The top 15 admin files exceed 1,500 lines and mix state orchestration, list tables, detail views, and multiple modals in one file. Presentation refactoring should extract sub-components (following the `pages/admin/contracts/` decomposition model) while keeping existing hooks and API calls intact.

| File | Lines | Mixed Responsibilities |
| --- | --- | --- |
| `src/pages/admin/Contracts.tsx` | 2,723 | List, filters, column visibility, create/edit dialogs, delete impact |
| `src/pages/admin/QuoteDetail.tsx` | 2,710 | Header, pricing/BOQ table, approval workflow, finance link, email, docs |
| `src/pages/admin/Customers.tsx` | 2,647 | List, filters, customer detail modal (tabs: info, contacts, care, docs, linked records) |
| `src/pages/admin/TenderDetail.tsx` | 2,617 | Header, stage progression, checklist, estimate, linked quote/RFQ |
| `src/pages/admin/Opportunities.tsx` | 2,601 | List table, Kanban pipeline, detail dialog, activities, Gate 1 assessment |
| `src/pages/admin/DepartmentWorkPackages.tsx` | 2,477 | Package list/board, task drawer, approval modals, BOQ, price offers |
| `src/pages/admin/design/DesignProjectTeamTab.tsx` | 2,463 | Team roster, member assignment, history, role handoff |
| `src/pages/admin/AboutContent.tsx` | 2,396 | Multi-tab CMS editor using 440 lines of custom CSS in `index.css` |
| `src/pages/admin/ProjectMasterSchedule.tsx` | 2,323 | Schedule WBS tree, MS Project import, timeline, approval modals |
| `src/pages/admin/OperationalProjects.tsx` | 2,055 | Both list view and full detail view + 4 dialogs |
| `src/pages/admin/finance/FinanceControlPage.tsx` | 1,959 | Payments, accounting periods, corrections, and 9 action modals |
| `src/pages/admin/MaterialRates.tsx` | 1,932 | Rate catalog, revisions, approval workflow, import |
| `src/pages/admin/construction/ConstructionTasksPage.tsx` | 1,817 | Task register, progress updates, drawings, dialogs |
| `src/pages/admin/users/RoleList.tsx` | 1,726 | Role editor, role groups, permission matrix |
| `src/pages/admin/procurement/ProcurementControlPage.tsx` | 1,688 | BOQ, material requests, resources, IFC inbox, warehouse, alerts |
