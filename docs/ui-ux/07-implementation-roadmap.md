# Implementation roadmap

This roadmap tracked the UI/UX refactoring in controlled, reviewable phases ordered by user impact, shared technical dependencies, and low conflict risk with concurrent engineering work. All planned phases have been implemented, live-tested, committed, and pushed on branch `ux/redesign` (PR #677) in isolated worktree `d:\code\Nihome31042025-ux-redesign`.

## Prerequisites before Phase 0 starts

1. **Branch and worktree isolation:** This directory (`d:\code\Nihome31042025`) is currently on `feat/529-closed-readonly-and-approval-email` with active uncommitted engineering edits. Create a separate `git worktree` on branch `ux/redesign` from `main` before editing any frontend file so UI/UX work never collides with engineering changes.
2. **Baseline live stack check:** Confirm Docker Compose (`http://localhost:5043`) is reachable outside sandbox so every phase closes with a live UI walkthrough at 390px, 768px, 1024px, and 1440px.
3. **Engineering alignment on cross-boundary items:** Review CB-1 through CB-4 (`04-ui-ux-audit.md`) with the engineering owner so UI/UX proceeds strictly with existing APIs unless new read endpoints are delivered separately.

## Phased execution order

| Order | Phase | Commit | Status | Scope & Primary Files |
| --- | --- | --- | --- | --- |
| 1 | **Phase 0: Design System Foundation** | `247cab98` | Done | `src/index.css` tokens (`--chart-*`, desk surface, strong status vars), `src/components/admin/StatusPill.tsx`, `RecordHeader.tsx`, `KeyFigureStrip.tsx`, `ui/table.tsx`, `ui/scrollable-tabs-list.tsx` underlined variant, `PageState.tsx` skeletons |
| 2 | **Phase 1: Application Shell** | `a6a46517` | Done | `AdminLayout.tsx`, `CommandJumpDialog.tsx`, `NotificationBell.tsx` (mobile focus trap, collapsed rail tooltips, `Ctrl/Cmd+K` search, clickable breadcrumbs) |
| 3 | **Phase 2: Executive Dashboard & My Work** | `46340352` | Done | `Dashboard.tsx`, `AttentionPanel.tsx`, `MyWork.tsx`, `Notifications.tsx` (permission-gated tiles, `--chart-*` tokens, underlined tabs, `ListSkeleton`) |
| 4 | **Phase 5 + 6: Project Workspace & Document Management** | `bd58c3e5` | Done | `OperationalProjects.tsx`, `ProjectDocumentsPanel.tsx`, `WorkPackageList.tsx` (folder rail, sync status tabs, inline `AdminFilePreview`, flat accordion rows, `KeyFigureStrip`) |
| 5 | **Phase 3: CRM and Sales** | `72cd5e0f` | Done | `src/lib/crmStatusStyles.ts`, `Leads.tsx`, `Customers.tsx`, `Opportunities.tsx`, `Quotes.tsx`, `QuoteDetail.tsx`, `Surveys.tsx`, `SurveyDetail.tsx`, `Tenders.tsx`, `TenderDetail.tsx`, `TenderStatistics.tsx`, `MaterialRates.tsx`, `contractDetailShared.tsx` |
| 6 | **Phase 4: Design Projects** | `77fb3471` | Done | `src/lib/designStatusStyles.ts`, `DesignProjects.tsx`, `DesignProjectDetail.tsx`, `IfcReleaseApproval.tsx`, `design/*` tabs |
| 7 | **Phase 7 + 8: Construction, Completion & Handover** | `c70554ab` | Done | `CmScheduleWorkspace.tsx` (`hsl(var(--chart-*))`), `ConstructionStatTile.tsx`, `RfiQueuePage.tsx`, `MaterialSamplesPage.tsx`, `RfisPage.tsx`, `ScheduleExtensionsPage.tsx`, `SiteSubmittalsPage.tsx`, `VariationOrdersPage.tsx` |
| 8 | **Phase 8B: Procurement & Finance Alignment** | `81c53378` | Done | `FinanceControlPage.tsx`, `procurementValues.ts`, `BoqRevisionDetailPage.tsx`, `MaterialAlertDetailPage.tsx`, `MaterialAlertsWorkspace.tsx`, `MaterialRequestDetailPage.tsx`, `WarehouseTransactionDetailPage.tsx`, `WarehouseWorkspace.tsx` |
| 9 | **Phase 9: Administration, Content & Legacy CSS Cleanup** | `6edf4767` | Done | `ActivityLog.tsx`, `App.tsx` (removed duplicate `Sonner`), `Complaints.tsx`, `SlideshowSettings.tsx`, `QuoteDetail.tsx`, `SurveyDetail.tsx`, `TenderDetail.tsx`, `ConceptDossierPanel.tsx`, `WorkPackageList.tsx`, `LogosManager.tsx`, `AboutContent.tsx`, `src/index.css` (-700 lines) |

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
| `docs/ui-ux/08-component-guidelines.md` | Completed | Shared primitives, status tokens, table/tab rules, and toast unification |
| `docs/ui-ux/09-responsive-guidelines.md` | Completed | Verified breakpoint rules across 1440px, 1024px, 768px, and 390px |
| `docs/ui-ux/10-qa-report.md` | Completed | Automated gate outputs and live browser E2E evidence per phase |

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
