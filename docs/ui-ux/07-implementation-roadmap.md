# Implementation roadmap

This roadmap sequences the UI/UX refactoring into controlled, reviewable phases ordered by user impact, shared technical dependencies, and low conflict risk with concurrent engineering work. No source code is modified until the user approves this plan and confirms the Git branch setup (`ux/redesign`).

## Prerequisites before Phase 0 starts

1. **Branch and worktree isolation:** This directory (`d:\code\Nihome31042025`) is currently on `feat/529-closed-readonly-and-approval-email` with active uncommitted engineering edits. Create a separate `git worktree` on branch `ux/redesign` from `main` before editing any frontend file so UI/UX work never collides with engineering changes.
2. **Baseline live stack check:** Confirm Docker Compose (`http://localhost:5043`) is reachable outside sandbox so every phase closes with a live UI walkthrough at 390px, 768px, 1024px, and 1440px.
3. **Engineering alignment on cross-boundary items:** Review CB-1 through CB-4 (`04-ui-ux-audit.md`) with the engineering owner so UI/UX proceeds strictly with existing APIs unless new read endpoints are delivered separately.

## Phased execution order

| Order | Phase | Scope & Primary Files | Why This Order | Conflict Risk with Engineering |
| --- | --- | --- | --- | --- |
| 1 | **Phase 0: Design System Foundation** | `src/index.css` tokens (`--chart-*`, desk surface, strong status vars), `src/components/admin/StatusPill.tsx`, `RecordHeader.tsx`, `KeyFigureStrip.tsx`, `ui/table.tsx`, `ui/scrollable-tabs-list.tsx` underlined variant, `PageState.tsx` `TableSkeleton` | Every downstream phase depends on these shared primitives. Additive changes keep all existing screens working immediately. | Low (new shared primitives and additive token updates) |
| 2 | **Phase 1: Application Shell** | `src/components/layout/AdminLayout.tsx` (split into `SidebarNav`, `AdminTopbar`, `CommandJumpDialog`), `NotificationBell.tsx` | Fixes P0-4 (mobile drawer focus trap, collapsed sidebar usability, `Cmd+K` search, clickable breadcrumbs) across all 66 admin pages at once. | Low (self-contained shell) |
| 3 | **Phase 2: Executive Dashboard & My Work** | `Dashboard.tsx`, `AttentionPanel.tsx`, `SalesFunnelPanel.tsx`, `MyWork.tsx`, `MyWorkBoard.tsx`, `Notifications.tsx` | Fixes P0-1 (unpermissioned tiles sending users to `/forbidden`, empty `xl` grid void) on the landing screen every user opens first. | Low (read-only views) |
| 4 | **Phase 5 + 6: Project Workspace & Document Management** | `OperationalProjects.tsx` (extract detail workspace tabs), `ProjectDocumentsPanel.tsx` (folder rail, search, sync filters, inline `AdminFilePreview`), `ProjectReports.tsx`, `DepartmentWorkPackages.tsx`, `Permits.tsx` | Fixes P0-2 and P0-3 on `OperationalProject` (the ERP business root) and delivers Autodesk-grade Document Management reused by Design and Projects. | Medium (coordinate if engineering is touching `OperationalProjects.tsx` or `ProjectClosureSection.tsx`) |
| 5 | **Phase 3: CRM and Sales** | `Customers.tsx`, `Leads.tsx`, `Opportunities.tsx`, `Surveys.tsx`, `SurveyDetail.tsx`, `Quotes.tsx`, `QuoteDetail.tsx`, `Tenders.tsx`, `TenderDetail.tsx`, `Contracts.tsx`, `MaterialRates.tsx`, `CapabilityDocuments.tsx` | Highest daily sales volume; decomposes 5 massive 1,500 to 2,723-line files into maintainable sub-components while standardizing tables, Kanban, and detail headers. | Medium (large files; split into sub-PRs: Lists -> Pipeline -> Details) |
| 6 | **Phase 4: Design Projects** | `DesignProjects.tsx`, `DesignProjectDetail.tsx`, `DesignApprovals.tsx`, `IfcReleaseApproval.tsx`, `design/*` tabs | Standardizes stage stepper, underlined tabs, revision tables, and removes legacy uppercase headings while preserving the 2-group tab architecture. | Low to Medium |
| 7 | **Phase 7 + 8: Construction, Completion & Handover** | `ConstructionWorkspaceShell.tsx`, `BchOperationsPortal.tsx`, `BchQaQcPortal.tsx`, `BchQsPage.tsx`, `CmAreaPage.tsx`, `CmScheduleWorkspace.tsx`, `AsBuiltDocumentsPage.tsx`, `HandoverRecordsPage.tsx`, `AcceptanceRecordsPage.tsx`, `PunchListPage.tsx`, `SiteDiaryPage.tsx`, `RfiQueuePage.tsx`, plus sub-pages | Unifies BCH mobile-first field portals and CM 5-area desktop review workspaces, replaces raw `<select>`/`<table>`, and polishes Completion/Handover checklists. | Medium (active construction modules; work shell/tabs first, then panels) |
| 8 | **Phase 8B: Procurement & Finance Alignment** | `ProcurementControlPage.tsx`, `RfqPage.tsx`, `RfqForms.tsx`, `VendorPage.tsx`, `VendorDetail.tsx`, `BoqRevisionDetailPage.tsx`, `MaterialRequestDetailPage.tsx`, `FinanceControlPage.tsx` | Brings existing ERP Procurement and Finance modules to the exact same Design System standard (fixes unscrollable `TabsList` in Finance and 8 raw selects in RFQ). | Low to Medium |
| 9 | **Phase 9: Administration, Content & Legacy CSS Cleanup** | `UserList.tsx`, `RoleList.tsx`, `SettingsCenter.tsx`, `Translations.tsx`, `MasterData.tsx`, `Workflows.tsx`, `ActivityLog.tsx`, `ApprovalEmailQueue.tsx`, plus legacy CMS/Branding pages (`Activities`, `News`, `Projects`, `Services`, `Recruitment`, `Contacts`, `Categories`, `ProcessList`, `LogosManager`, `AboutContent`) and removal of 680 lines of legacy CSS from `src/index.css` | Completes 100% visual consistency across all 66 admin pages and deletes legacy CSS debt once `AboutContent` and `LogosManager` are migrated. | Low |

## Documentation deliverables schedule

| Document | Status | When Updated |
| --- | --- | --- |
| `docs/ui-ux/01-repository-audit.md` | Completed | Updated if frontend dependencies change |
| `docs/ui-ux/02-route-inventory.md` | Completed | Updated if new routes appear on `main` |
| `docs/ui-ux/03-component-inventory.md` | Completed | Updated after Phase 0 and major decompositions |
| `docs/ui-ux/04-ui-ux-audit.md` | Completed | Findings marked resolved as each phase ships |
| `docs/ui-ux/05-design-system-audit.md` | Completed | Updated after Phase 0 and Phase 9 CSS cleanup |
| `docs/ui-ux/06-redesign-blueprint.md` | Completed | Refined before each phase starts |
| `docs/ui-ux/07-implementation-roadmap.md` | Completed | Status tracked per phase |
| `docs/ui-ux/08-component-guidelines.md` | Pending Phase 0 | Authored once Phase 0 primitives (`StatusPill`, `Table`, `RecordHeader`, underlined tabs) land |
| `docs/ui-ux/09-responsive-guidelines.md` | Pending Phase 1 | Authored alongside Phase 1 shell and Phase 5/7 mobile verification |
| `docs/ui-ux/10-qa-report.md` | Pending Phase 1+ | Updated after each phase with real build, lint, unit, a11y, and live browser results |

## Quality gate per phase (Definition of Done)

Every phase must pass all checks before moving to the next:

1. `cd nihomeweb && npm run format:check`
2. `cd nihomeweb && npm run lint`
3. `cd nihomeweb && npm run check:a11y`
4. `cd nihomeweb && npm run test:unit` (including `designTokens.test.mjs` and `uiSafety.test.mjs`)
5. `cd nihomeweb && npm run build`
6. RBAC grep check on changed diff (`RbacRoleCodes`, `ROLE_CODES`, `RoleEntity.Code`, `Department`).
7. Four-language i18n check: zero new inline hardcoded display strings (reuse existing i18n keys or document any needed new keys).
8. Live UI walkthrough on Docker Compose (`http://localhost:5043`) as seeded real actors at 390px, 768px, 1024px, and 1440px, checking console errors, failed network requests, keyboard navigation, and zero horizontal overflow.
9. Plain-writing check (`python3 .claude/skills/plain-writing/check.py`) on any updated `docs/ui-ux/*.md` files.
